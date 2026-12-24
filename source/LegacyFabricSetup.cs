using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace OriginsPackInstaller
{
    internal static class LegacyFabricSetup
    {
        // The name players see in the launcher's version list.
        public const string VersionName = "Exemplar Origins";
        // The pack gets its own folder, so it never mixes with other modpacks in the launcher's game folder.
        public static string GameFolder(string root) { return Path.Combine(root, "exemplar-origins"); }

        private static readonly HttpClient Client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        private static readonly HashSet<string> Hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "meta.fabricmc.net", "maven.fabricmc.net", "repo.maven.apache.org", "libraries.minecraft.net",
            "piston-meta.mojang.com", "launchermeta.mojang.com" };
        static LegacyFabricSetup() { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }

        private static byte[] Fetch(string url, CancellationToken token)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != "https" || !Hosts.Contains(uri.IdnHost) || !uri.IsDefaultPort || !String.IsNullOrEmpty(uri.UserInfo))
                throw new IOException("Untrusted Fabric or Minecraft metadata URL.");
            using (var response = Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token).GetAwaiter().GetResult())
            {
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength > 16 * 1024 * 1024) throw new IOException("Metadata download is too large.");
                using (var input = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                using (var output = new MemoryStream())
                {
                    var buffer = new byte[81920]; int count;
                    while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                    {
                        token.ThrowIfCancellationRequested();
                        if (output.Length + count > 16 * 1024 * 1024) throw new IOException("Metadata download is too large.");
                        output.Write(buffer, 0, count);
                    }
                    return output.ToArray();
                }
            }
        }

        private static Dictionary<string, object> Parse(byte[] bytes)
        { return new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(bytes)); }
        private static string Field(Dictionary<string, object> obj, string key)
        { object value; return obj != null && obj.TryGetValue(key, out value) ? value as string : null; }
        private static IEnumerable<Dictionary<string, object>> Items(Dictionary<string, object> obj, string key)
        {
            object value;
            if (obj == null || !obj.TryGetValue(key, out value) || !(value is System.Collections.IEnumerable)) return Enumerable.Empty<Dictionary<string, object>>();
            return ((System.Collections.IEnumerable)value).Cast<object>().OfType<Dictionary<string, object>>();
        }
        private static string Version(string value)
        {
            if (String.IsNullOrEmpty(value) || !System.Text.RegularExpressions.Regex.IsMatch(value, @"^[a-zA-Z0-9][a-zA-Z0-9._+-]*$"))
                throw new IOException("Invalid Fabric version information.");
            return value;
        }
        private static void WriteNew(string path, byte[] bytes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (File.Exists(path)) return;
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try { File.WriteAllBytes(temp, bytes); File.Move(temp, path); }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        private static string Hash(byte[] bytes)
        { using (var sha = SHA1.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }

        public static void Install(Pack pack, string root, CancellationToken token)
        {
            string mc = Version(pack.Manifest.dependencies["minecraft"]);
            string loader = Version(pack.Manifest.dependencies["fabric-loader"]);
            string id = "fabric-loader-" + loader + "-" + mc;
            byte[] profileBytes = Fetch("https://meta.fabricmc.net/v2/versions/loader/" + mc + "/" + loader + "/profile/json", token);
            var profile = Parse(profileBytes);
            if (Field(profile, "id") != id || Field(profile, "inheritsFrom") != mc || String.IsNullOrEmpty(Field(profile, "mainClass")))
                throw new IOException("Fabric returned an unexpected client profile.");
            var libraries = Items(profile, "libraries").ToList();
            if (libraries.Count == 0) throw new IOException("Fabric returned no client libraries.");
            foreach (var library in libraries)
            {
                token.ThrowIfCancellationRequested();
                string[] parts = (Field(library, "name") ?? "").Split(':');
                if (parts.Length != 3 || !System.Text.RegularExpressions.Regex.IsMatch(parts[0], @"^[a-zA-Z0-9_]+(?:\.[a-zA-Z0-9_]+)*$"))
                    throw new IOException("Unsupported Fabric library coordinate.");
                string group = parts[0].Replace('.', '/'), artifact = Version(parts[1]), version = Version(parts[2]);
                string relative = group + "/" + artifact + "/" + version + "/" + artifact + "-" + version + ".jar";
                string path = Path.Combine(root, "libraries", relative.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(path)) continue;
                string baseUrl = Field(library, "url");
                if (String.IsNullOrEmpty(baseUrl)) baseUrl = "https://libraries.minecraft.net/";
                string url = baseUrl.TrimEnd('/') + "/" + relative;
                string expected = Encoding.ASCII.GetString(Fetch(url + ".sha1", token)).Trim().Split(' ')[0].ToLowerInvariant();
                byte[] data = Fetch(url, token);
                if (expected.Length != 40 || Hash(data) != expected) throw new IOException("Fabric library checksum failed: " + artifact);
                WriteNew(path, data);
            }
            string vanillaPath = Path.Combine(root, "versions", mc, mc + ".json");
            if (!File.Exists(vanillaPath))
            {
                var manifest = Parse(Fetch("https://piston-meta.mojang.com/mc/game/version_manifest_v2.json", token));
                var version = Items(manifest, "versions").FirstOrDefault(item => Field(item, "id") == mc);
                if (version == null) throw new IOException("Minecraft version was not found in Mojang's manifest.");
                byte[] vanilla = Fetch(Field(version, "url"), token);
                string sha = Field(version, "sha1");
                if (sha == null || Hash(vanilla) != sha.ToLowerInvariant() || Field(Parse(vanilla), "id") != mc)
                    throw new IOException("Minecraft version metadata failed verification.");
                WriteNew(vanillaPath, vanilla);
            }
            token.ThrowIfCancellationRequested();
            string profilePath = Path.Combine(root, "versions", id, id + ".json");
            if (File.Exists(profilePath))
            {
                var existing = Parse(File.ReadAllBytes(profilePath));
                if (Field(existing, "id") != id || Field(existing, "inheritsFrom") != mc)
                    throw new IOException("An incompatible Fabric version already exists. It was left unchanged.");
            }
            WriteNew(profilePath, profileBytes);
            WriteNamedVersion(profile, root);
        }

        // The same Fabric version under a clear name. Fabric uses the last --gameDir, so this one opens the pack's own folder.
        internal static void WriteNamedVersion(Dictionary<string, object> profile, string root)
        {
            object value;
            var arguments = profile.TryGetValue("arguments", out value) ? value as Dictionary<string, object> : null;
            if (arguments == null) throw new IOException("Fabric returned a client profile without launch arguments.");
            var game = arguments.TryGetValue("game", out value) && value is System.Collections.IEnumerable
                ? ((System.Collections.IEnumerable)value).Cast<object>().ToList() : new List<object>();
            game.Add("--gameDir");
            game.Add(GameFolder(root));
            arguments["game"] = game;
            profile["id"] = VersionName;
            string path = Path.Combine(root, "versions", VersionName, VersionName + ".json");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.Serialize(profile), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}

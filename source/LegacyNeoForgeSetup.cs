using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace OriginsPackInstaller
{
    // Installs NeoForge into Legacy Launcher by running NeoForge's own installer without a window.
    // NeoForge changes the game's files on the player's PC, so (unlike Fabric) copying a few files is not enough.
    internal static class LegacyNeoForgeSetup
    {
        // A new name and a new folder, so the old 1.20.1 version stays untouched next to it.
        public const string VersionName = "Exemplar Origins 1.21.1";
        public static string GameFolder(string root) { return Path.Combine(root, "exemplar-origins-1.21.1"); }

        private const string Maven = "https://maven.neoforged.net/releases/net/neoforged/neoforge/";
        private static readonly HttpClient Client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        static LegacyNeoForgeSetup() { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }

        private static byte[] Fetch(string url, int limit, CancellationToken token)
        {
            using (var response = Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).GetAwaiter().GetResult())
            {
                response.EnsureSuccessStatusCode();
                using (var input = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                using (var output = new MemoryStream())
                {
                    var buffer = new byte[81920]; int count;
                    while ((count = input.ReadAsync(buffer, 0, buffer.Length, token).GetAwaiter().GetResult()) != 0)
                    {
                        if (output.Length + count > limit) throw new IOException("The NeoForge download is too large.");
                        output.Write(buffer, 0, count);
                    }
                    return output.ToArray();
                }
            }
        }

        // The launcher brings its own Java. Any Java 17 or newer can run the NeoForge installer. The game itself uses the Java 21
        // that the launcher downloads for Minecraft 1.21.1.
        internal static string FindJava(string root, string settingsFile)
        {
            var folders = new List<string>();
            if (settingsFile != null)
            {
                string jre = null;
                try { jre = LegacyLauncherSettings.Get(File.ReadAllText(settingsFile, Encoding.GetEncoding(28591)), "minecraft.jre.dir"); }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
                if (!String.IsNullOrWhiteSpace(jre)) folders.Add(jre);
                folders.Add(Path.Combine(Path.GetDirectoryName(settingsFile), "jre"));
            }
            string parent = Path.GetDirectoryName(root.TrimEnd(Path.DirectorySeparatorChar));
            if (parent != null) folders.Add(Path.Combine(parent, "jre"));
            folders.Add(Path.Combine(root, "runtime"));
            foreach (string folder in folders.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
                foreach (string name in new[] { "java-runtime-delta", "x64", "java-runtime-gamma" })
                    foreach (string path in new[] { Path.Combine(folder, name, "windows-x64", name, "bin", "java.exe"), Path.Combine(folder, name, "bin", "java.exe") })
                        if (File.Exists(path)) return path;
            return null;
        }

        internal static string VersionId(string neoforge) { return "neoforge-" + neoforge; }

        internal static bool Installed(string root, string mc, string neoforge)
        {
            return File.Exists(Path.Combine(root, "versions", VersionId(neoforge), VersionId(neoforge) + ".json")) &&
                File.Exists(Path.Combine(root, "libraries", "net", "neoforged", "neoforge", neoforge, "neoforge-" + neoforge + "-client.jar")) &&
                File.Exists(Path.Combine(root, "versions", mc, mc + ".json"));
        }

        public static void Install(Pack pack, string root, string settingsFile, CancellationToken token)
        {
            string mc = pack.Manifest.dependencies["minecraft"], neoforge = pack.Manifest.dependencies["neoforge"];
            if (!Regex.IsMatch(mc, @"^\d+\.\d+(\.\d+)?$") || !Regex.IsMatch(neoforge, @"^\d+\.\d+\.\d+$")) throw new IOException("Invalid NeoForge version information.");
            string profile = Path.Combine(root, "versions", VersionId(neoforge), VersionId(neoforge) + ".json");
            if (!Installed(root, mc, neoforge)) RunInstaller(root, neoforge, settingsFile, token);
            else if (!Original(profile, mc))
            {
                // Legacy Launcher rewrites a version when it is played directly. Let NeoForge write its own file again.
                string old = profile + ".exemplar-old";
                File.Copy(profile, old, true);
                File.Delete(profile);
                try { RunInstaller(root, neoforge, settingsFile, token); }
                finally { if (!File.Exists(profile)) File.Move(old, profile); else File.Delete(old); }
            }
            if (!Installed(root, mc, neoforge)) throw new IOException("NeoForge did not install completely. Try again.");
            WriteNamedVersion(new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.Deserialize<Dictionary<string, object>>(File.ReadAllText(profile)), mc, root);
        }

        // True for the file that NeoForge wrote itself: it builds on Minecraft's own version.
        internal static bool Original(string profile, string mc)
        {
            try
            {
                var version = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.Deserialize<Dictionary<string, object>>(File.ReadAllText(profile));
                object value;
                return version != null && version.TryGetValue("inheritsFrom", out value) && value as string == mc &&
                    version.TryGetValue("mainClass", out value) && !String.IsNullOrEmpty(value as string);
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        private static void RunInstaller(string root, string neoforge, string settingsFile, CancellationToken token)
        {
            string java = FindJava(root, settingsFile);
            if (java == null) throw new IOException("Java was not found in Legacy Launcher. Open the launcher once, start any Minecraft version, close it, and try again.");
            string url = Maven + neoforge + "/neoforge-" + neoforge + "-installer.jar";
            string expected = Encoding.ASCII.GetString(Fetch(url + ".sha256", 1024, token)).Trim().Split(' ')[0].ToLowerInvariant();
            byte[] jar = Fetch(url, 64 * 1024 * 1024, token);
            using (var sha = SHA256.Create())
                if (expected.Length != 64 || BitConverter.ToString(sha.ComputeHash(jar)).Replace("-", "").ToLowerInvariant() != expected) throw new IOException("The NeoForge installer failed its checksum check.");
            string work = Path.Combine(Path.GetTempPath(), "exemplar-neoforge-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            Directory.CreateDirectory(root);
            try
            {
                string file = Path.Combine(work, "installer.jar");
                File.WriteAllBytes(file, jar);
                // NeoForge's installer refuses a folder without this file.
                string profiles = Path.Combine(root, "launcher_profiles.json");
                if (!File.Exists(profiles)) File.WriteAllText(profiles, "{\"profiles\":{}}");
                var output = new StringBuilder();
                var start = new ProcessStartInfo(java, "-Xmx1G -jar \"" + file + "\" --installClient \"" + root.TrimEnd('\\') + "\"")
                    { WorkingDirectory = work, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                using (var process = new Process { StartInfo = start })
                {
                    DataReceivedEventHandler read = (sender, e) => { if (e.Data != null) lock (output) output.AppendLine(e.Data); };
                    process.OutputDataReceived += read;
                    process.ErrorDataReceived += read;
                    process.Start();
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    var limit = Stopwatch.StartNew();
                    while (!process.WaitForExit(250))
                    {
                        if (!token.IsCancellationRequested && limit.Elapsed < TimeSpan.FromMinutes(20)) continue;
                        try { process.Kill(); } catch (InvalidOperationException) { }
                        process.WaitForExit();
                        token.ThrowIfCancellationRequested();
                        throw new IOException("NeoForge took more than 20 minutes to install. Check the internet connection and try again.");
                    }
                    process.WaitForExit();
                    if (process.ExitCode != 0)
                    {
                        string[] lines;
                        lock (output) lines = output.ToString().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        throw new IOException("NeoForge could not be installed. " + String.Join(" ", lines.Skip(Math.Max(0, lines.Length - 3))));
                    }
                }
            }
            finally { try { Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }

        // The same NeoForge version under a clear name, with the pack's own game folder.
        // NeoForge stops when --gameDir is given twice, and a version that inherits from Minecraft always gets Minecraft's own --gameDir too.
        // So this writes one complete version (Minecraft and NeoForge together) with the folder in it once.
        internal static void WriteNamedVersion(Dictionary<string, object> profile, string mc, string root)
        {
            object value;
            if (!profile.TryGetValue("inheritsFrom", out value) || value as string != mc || !profile.TryGetValue("mainClass", out value) || String.IsNullOrEmpty(value as string))
                throw new IOException("NeoForge returned an unexpected client profile.");
            var json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
            var merged = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(Path.Combine(root, "versions", mc, mc + ".json")));
            if (merged == null) throw new IOException("The Minecraft " + mc + " version file is empty.");
            var game = Items(Arguments(merged), "game");
            int folder = game.FindIndex(item => item as string == "--gameDir");
            if (folder < 0 || folder + 1 >= game.Count || game.FindLastIndex(item => item as string == "--gameDir") != folder)
                throw new IOException("The Minecraft " + mc + " version file has unexpected launch arguments.");
            game[folder + 1] = GameFolder(root);
            var loader = Arguments(profile);
            merged["arguments"] = new Dictionary<string, object> {
                { "game", game.Concat(Items(loader, "game")).ToList() },
                { "jvm", Items(Arguments(merged), "jvm").Concat(Items(loader, "jvm")).ToList() } };
            var names = new HashSet<string>(StringComparer.Ordinal);
            merged["libraries"] = Items(profile, "libraries").Concat(Items(merged, "libraries")).Where(item =>
            {
                var library = item as Dictionary<string, object>;
                object name;
                return library == null || !library.TryGetValue("name", out name) || names.Add(name as string + "|" +
                    (library.ContainsKey("rules") ? json.Serialize(library["rules"]) : ""));
            }).ToList();
            merged["mainClass"] = profile["mainClass"];
            merged["id"] = VersionName;
            merged["jar"] = mc;
            merged.Remove("inheritsFrom");
            string path = Path.Combine(root, "versions", VersionName, VersionName + ".json");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, json.Serialize(merged), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        private static Dictionary<string, object> Arguments(Dictionary<string, object> version)
        {
            object value;
            var arguments = version.TryGetValue("arguments", out value) ? value as Dictionary<string, object> : null;
            if (arguments == null) throw new IOException("A version file has no launch arguments.");
            return arguments;
        }

        private static List<object> Items(Dictionary<string, object> from, string key)
        {
            object value;
            return from.TryGetValue(key, out value) && value is System.Collections.IEnumerable && !(value is string)
                ? ((System.Collections.IEnumerable)value).Cast<object>().ToList() : new List<object>();
        }

        // Personal things a player would miss. Copied once from the 1.20.1 folder and never overwritten. The old folder is only read.
        public static void CopyPersonalFiles(string root)
        {
            string from = LegacyFabricSetup.GameFolder(root), to = GameFolder(root);
            if (!Directory.Exists(from)) return;
            Directory.CreateDirectory(to);
            foreach (string name in new[] { "options.txt", "servers.dat" })
                if (File.Exists(Path.Combine(from, name)) && !File.Exists(Path.Combine(to, name))) File.Copy(Path.Combine(from, name), Path.Combine(to, name));
        }
    }

    // One place that decides which kind of setup a pack needs.
    internal static class LegacySetup
    {
        public static bool Supports(Pack pack) { return NeoForge(pack) || pack.Manifest.dependencies.ContainsKey("fabric-loader"); }
        public static bool NeoForge(Pack pack) { return pack.Manifest.dependencies.ContainsKey("neoforge"); }
        public static string LoaderName(Pack pack) { return NeoForge(pack) ? "NeoForge" : "Fabric"; }
        public static string VersionName(Pack pack) { return NeoForge(pack) ? LegacyNeoForgeSetup.VersionName : LegacyFabricSetup.VersionName; }
        public static string GameFolder(Pack pack, string root) { return NeoForge(pack) ? LegacyNeoForgeSetup.GameFolder(root) : LegacyFabricSetup.GameFolder(root); }
        public static string LoaderVersion(Pack pack) { return pack.Manifest.dependencies[NeoForge(pack) ? "neoforge" : "fabric-loader"]; }
        public static void Install(Pack pack, string root, string settingsFile, CancellationToken token)
        {
            if (!NeoForge(pack)) { LegacyFabricSetup.Install(pack, root, token); return; }
            LegacyNeoForgeSetup.Install(pack, root, settingsFile, token);
            LegacyNeoForgeSetup.CopyPersonalFiles(root);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace OriginsPackInstaller
{
    public sealed class Manifest
    {
        public int formatVersion { get; set; }
        public string game { get; set; }
        public string name { get; set; }
        public string versionId { get; set; }
        public ManifestFile[] files { get; set; }
        public Dictionary<string, string> dependencies { get; set; }
    }

    public sealed class ManifestFile
    {
        public string path { get; set; }
        public Dictionary<string, string> hashes { get; set; }
        public Dictionary<string, string> env { get; set; }
        public string[] downloads { get; set; }
        public long fileSize { get; set; }
    }

    internal sealed class PackFile
    {
        public string Path;
        public long Size;
        public string Sha1;
        public string Sha512;
        public string[] Downloads;
        public string ArchiveEntry;
        public string Patch;           // our changes, a file in the pack
        public PackFile[] Sources;     // the official mods the changes are applied to
    }

    internal sealed class Pack
    {
        public string Source;
        public Manifest Manifest;
        public List<PackFile> Files;
        public bool Lite;

        public Pack ForLite()
        {
            return new Pack { Source = Source, Manifest = Manifest, Lite = true, Files = Files.Where(file => !LiteMode.Skips(file.Path)).ToList() };
        }

        public string Requirements
        {
            get
            {
                return String.Join("  |  ", Manifest.dependencies.OrderBy(pair => pair.Key).Select(pair => pair.Key + " " + pair.Value));
            }
        }

        public int DownloadCount { get { return Files.Count(file => file.ArchiveEntry == null); } }
        public long DownloadSize { get { return Files.Where(file => file.ArchiveEntry == null).Sum(file => file.Sources == null ? file.Size : file.Sources.Sum(source => source.Size)); } }

        public static Pack Load(string path)
        {
            var files = new Dictionary<string, PackFile>(StringComparer.OrdinalIgnoreCase);
            Manifest manifest;
            using (var archive = ZipFile.OpenRead(path))
            {
                var index = archive.GetEntry("modrinth.index.json");
                if (index == null || index.Length > 20 * 1024 * 1024)
                    throw new InvalidDataException("The selected file does not contain a valid Modrinth pack index.");
                var serializer = new JavaScriptSerializer { MaxJsonLength = 20 * 1024 * 1024 };
                using (var reader = new StreamReader(index.Open()))
                    manifest = serializer.Deserialize<Manifest>(reader.ReadToEnd());
                if (manifest == null || manifest.formatVersion != 1 || manifest.game != "minecraft" ||
                    manifest.files == null || manifest.dependencies == null || !manifest.dependencies.ContainsKey("minecraft"))
                    throw new InvalidDataException("This installer supports Minecraft .mrpack format version 1.");
                foreach (var entry in manifest.files)
                {
                    string client;
                    if (entry.env != null && entry.env.TryGetValue("client", out client) && client == "unsupported")
                        continue;
                    var relative = Paths.Relative(entry.path);
                    if (entry.fileSize < 0 || entry.hashes == null || entry.downloads == null || entry.downloads.Length == 0)
                        throw new InvalidDataException("Incomplete download metadata for " + relative);
                    string sha1, sha512;
                    if (!entry.hashes.TryGetValue("sha1", out sha1) || !entry.hashes.TryGetValue("sha512", out sha512) ||
                        !IsHash(sha1, 40) || !IsHash(sha512, 128))
                        throw new InvalidDataException("Missing or invalid checksums for " + relative);
                    foreach (var url in entry.downloads) Downloads.Validate(new Uri(url, UriKind.Absolute));
                    if (files.ContainsKey(relative)) throw new InvalidDataException("Duplicate pack path: " + relative);
                    files.Add(relative, new PackFile { Path = relative, Size = entry.fileSize, Sha1 = sha1,
                        Sha512 = sha512, Downloads = entry.downloads });
                }
                AddOverrides(archive, files, "overrides/");
                AddOverrides(archive, files, "client-overrides/");
                ModPatches.Add(archive, files);
            }
            var result = new Pack { Source = Path.GetFullPath(path), Manifest = manifest,
                Files = files.Values.OrderBy(file => file.Path, StringComparer.OrdinalIgnoreCase).ToList() };
            if (result.Files.Count == 0) throw new InvalidDataException("There are no client files in this modpack.");
            return result;
        }

        private static void AddOverrides(ZipArchive archive, Dictionary<string, PackFile> files, string prefix)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in archive.Entries)
            {
                if (!entry.FullName.StartsWith(prefix, StringComparison.Ordinal) || String.IsNullOrEmpty(entry.Name)) continue;
                var relative = Paths.Relative(entry.FullName.Substring(prefix.Length));
                if (!seen.Add(relative)) throw new InvalidDataException("Duplicate override: " + relative);
                files[relative] = new PackFile { Path = relative, Size = entry.Length, ArchiveEntry = entry.FullName };
            }
        }

        private static bool IsHash(string hash, int length)
        {
            return hash != null && hash.Length == length && hash.All(Uri.IsHexDigit);
        }
    }

    internal static class Paths
    {
        private static readonly HashSet<string> ContentFolders = new HashSet<string>(new[] {
            "mods", "config", "defaultconfigs", "resourcepacks", "shaderpacks", "datapacks",
            "kubejs", "scripts", "global_packs", "openloader", "paxi", "patchouli_books", "schematics",
            "journeymap", "xaero", "globalpacks", "assets", "icon", "resource_pack" }, StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> RootFiles = new HashSet<string>(new[] {
            "options.txt", "optionsof.txt", "servers.dat", "icon.png" }, StringComparer.OrdinalIgnoreCase);

        public static string Relative(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || path.IndexOf('\\') >= 0 || path.StartsWith("/", StringComparison.Ordinal))
                throw new InvalidDataException("Invalid modpack path.");
            var parts = path.Split('/');
            foreach (var part in parts)
            {
                var stem = part.Split('.')[0];
                if (String.IsNullOrEmpty(part) || part == "." || part == ".." || part.EndsWith(".") || part.EndsWith(" ") ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || part.IndexOf(':') >= 0 ||
                    IsDeviceName(stem)) throw new InvalidDataException("Unsafe modpack path: " + path);
            }
            if ((parts.Length == 1 && !RootFiles.Contains(parts[0])) || (parts.Length > 1 && !ContentFolders.Contains(parts[0])))
                throw new InvalidDataException("Unsupported game content path: " + path);
            return String.Join("/", parts);
        }

        private static bool IsDeviceName(string name)
        {
            string stem = name.TrimEnd(' ').ToUpperInvariant();
            return stem == "CON" || stem == "PRN" || stem == "AUX" || stem == "NUL" || stem == "CONIN$" || stem == "CONOUT$" ||
                (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && "123456789\u00b9\u00b2\u00b3".IndexOf(stem[3]) >= 0);
        }

        public static string Under(string root, string relative)
        {
            var full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("File would leave the selected folder.");
            string cursor = full;
            while (!String.Equals(cursor, root, StringComparison.OrdinalIgnoreCase))
            {
                if (File.Exists(cursor) || Directory.Exists(cursor))
                    if ((File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("A linked file or folder is in the installation path: " + cursor);
                cursor = Path.GetDirectoryName(cursor);
            }
            return full;
        }
    }

    internal static class Downloads
    {
        private static readonly HttpClient Client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });

        static Downloads()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            ServicePointManager.DefaultConnectionLimit = 8;
            Client.Timeout = TimeSpan.FromMinutes(5);
            Client.DefaultRequestHeaders.UserAgent.ParseAdd("ExemplarOriginsInstaller/1.0");
        }

        public static void Validate(Uri url)
        {
            var host = url.Host.ToLowerInvariant();
            if (url.Scheme != "https" || !url.IsDefaultPort || !String.IsNullOrEmpty(url.UserInfo) ||
                !(host == "cdn.modrinth.com" || host == "forgecdn.net" || host.EndsWith(".forgecdn.net", StringComparison.Ordinal)))
                throw new InvalidDataException("Unsupported download host: " + host);
        }

        public static bool Matches(string path, PackFile file)
        {
            if (!File.Exists(path) || new FileInfo(path).Length != file.Size) return false;
            return String.Equals(Hash(path, SHA512.Create()), file.Sha512, StringComparison.OrdinalIgnoreCase) &&
                   String.Equals(Hash(path, SHA1.Create()), file.Sha1, StringComparison.OrdinalIgnoreCase);
        }

        public static bool SameFile(string first, string second)
        {
            return File.Exists(first) && new FileInfo(first).Length == new FileInfo(second).Length &&
                Hash(first, SHA512.Create()) == Hash(second, SHA512.Create());
        }

        private static string Hash(string path, HashAlgorithm algorithm)
        {
            using (algorithm)
            using (var stream = File.OpenRead(path))
                return BitConverter.ToString(algorithm.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        public static string Sha512(string path) { return Hash(path, SHA512.Create()); }

        private static HttpResponseMessage Request(Uri url, CancellationToken cancellation)
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                Validate(url);
                var response = Client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellation).GetAwaiter().GetResult();
                if ((int)response.StatusCode < 300 || (int)response.StatusCode >= 400) return response;
                using (response)
                {
                    if (response.Headers.Location == null) throw new IOException("The download redirected without a destination.");
                    url = new Uri(url, response.Headers.Location);
                }
            }
            throw new IOException("Too many download redirects.");
        }

        public static void Fetch(PackFile file, string destination, CancellationToken cancellation)
        {
            Exception last = null;
            foreach (var url in file.Downloads)
            {
                cancellation.ThrowIfCancellationRequested();
                try
                {
                    using (var response = Request(new Uri(url), cancellation))
                    {
                        response.EnsureSuccessStatusCode();
                        using (var input = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                        using (var output = File.Create(destination))
                            Copy(input, output, file.Size, cancellation);
                    }
                    if (!Matches(destination, file)) throw new IOException("Download checksum did not match the pack.");
                    return;
                }
                catch (OperationCanceledException) { cancellation.ThrowIfCancellationRequested(); last = new IOException("Download timed out."); }
                catch (Exception failure) { last = failure; }
                if (File.Exists(destination)) File.Delete(destination);
            }
            throw new IOException("Couldn't obtain " + file.Path + ". " + (last == null ? "No download succeeded." : last.Message), last);
        }

        public static void Copy(Stream input, Stream output, long expectedLength, CancellationToken cancellation)
        {
            var buffer = new byte[81920];
            long total = 0;
            while (true)
            {
                cancellation.ThrowIfCancellationRequested();
                int count = input.ReadAsync(buffer, 0, buffer.Length, cancellation).GetAwaiter().GetResult();
                if (count == 0) break;
                total += count;
                if (total > expectedLength) throw new InvalidDataException("The file is larger than declared in the pack.");
                output.Write(buffer, 0, count);
            }
            if (total != expectedLength) throw new InvalidDataException("The file size does not match the pack.");
        }
    }

    internal sealed class InstallProgress
    {
        public int Done;
        public int Total;
        public string Message;
    }

    internal sealed class Installer
    {
        private const string ReceiptName = ".exemplar-origins.json";

        public sealed class Receipt
        {
            public string Version { get; set; }
            public Dictionary<string, string> Mods { get; set; }
        }

        private sealed class Change
        {
            public string Destination;
            public string Original;
            public bool Installed;
        }

        public static string Run(Pack pack, string selectedFolder, IProgress<InstallProgress> progress,
            CancellationToken cancellation, Func<bool> safeToCommit = null)
        {
            string root = Path.GetFullPath(selectedFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (String.IsNullOrEmpty(root) || String.Equals(root, Path.GetPathRoot(root).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                throw new IOException("Select a Minecraft profile folder, rather than a drive root.");
            Directory.CreateDirectory(root);
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Select the real game folder instead of a linked folder.");
            string stage = Path.Combine(root, ".pack-stage-" + Guid.NewGuid().ToString("N"));
            string backup = Path.Combine(root, "pack-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            string lockName;
            using (var sha = SHA256.Create())
                lockName = "Local\\ExemplarOrigins-" + BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(root.ToUpperInvariant()))).Replace("-", "");
            using (var mutex = new Mutex(false, lockName))
            {
                bool locked;
                try { locked = mutex.WaitOne(0); } catch (AbandonedMutexException) { locked = true; }
                if (!locked) throw new IOException("Another installer is using this game folder.");
                try
                {
                    var previous = ReadReceipt(root);
                    Directory.CreateDirectory(stage);
                    int done = 0;
                    Action<string> completed = message => progress.Report(new InstallProgress {
                        Done = Interlocked.Increment(ref done), Total = pack.Files.Count, Message = message });
                    using (var archive = ZipFile.OpenRead(pack.Source))
                    {
                        foreach (var file in pack.Files.Where(item => item.ArchiveEntry != null))
                        {
                            cancellation.ThrowIfCancellationRequested();
                            string target = Paths.Under(stage, file.Path);
                            Directory.CreateDirectory(Path.GetDirectoryName(target));
                            var entry = archive.GetEntry(file.ArchiveEntry);
                            if (entry == null || entry.Length != file.Size) throw new IOException("The pack changed while it was open.");
                            using (var input = entry.Open())
                            using (var output = File.Create(target)) Downloads.Copy(input, output, file.Size, cancellation);
                            completed("Prepared " + file.Path);
                        }
                    }
                    Parallel.ForEach(pack.Files.Where(item => item.ArchiveEntry == null && item.Patch == null), new ParallelOptions {
                        MaxDegreeOfParallelism = 4, CancellationToken = cancellation }, file =>
                    {
                        string target = Paths.Under(stage, file.Path);
                        string installed = Paths.Under(root, file.Path);
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        if (Downloads.Matches(installed, file))
                        {
                            File.Copy(installed, target);
                            if (!Downloads.Matches(target, file)) throw new IOException("An installed mod changed during verification: " + file.Path);
                        }
                        else Downloads.Fetch(file, target, cancellation);
                        completed("Verified " + file.Path);
                    });
                    ModPatches.Install(pack, root, stage, completed, cancellation);
                    cancellation.ThrowIfCancellationRequested();
                    if (safeToCommit != null && !safeToCommit()) throw new IOException("Minecraft is running. The update will be retried after it closes.");
                    var receipt = new Receipt { Version = pack.Manifest.versionId, Mods = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) };
                    foreach (var file in pack.Files.Where(item => IsMod(item.Path)))
                        receipt.Mods.Add(file.Path, Downloads.Sha512(Paths.Under(stage, file.Path)));
                    File.WriteAllText(Paths.Under(stage, ReceiptName), new JavaScriptSerializer().Serialize(receipt));
                    cancellation.ThrowIfCancellationRequested();
                    if (safeToCommit != null && !safeToCommit()) throw new IOException("Minecraft is running. The update will be retried after it closes.");
                    progress.Report(new InstallProgress { Done = done, Total = pack.Files.Count, Message = "Installing files. Please wait…" });
                    Commit(pack, root, stage, backup, previous);
                    // Only Exemplar's own folder: this installer made it, so mods that are not in the pack are deleted. Elsewhere they stay in the backup.
                    if (OwnFolder(root, previous)) DeleteOldMods(backup);
                    return Directory.Exists(backup) ? backup : null;
                }
                finally
                {
                    try { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
                    finally { mutex.ReleaseMutex(); }
                }
            }
        }

        private static bool OwnFolder(string root, Receipt previous)
        {
            return previous != null && !Directory.Exists(Path.Combine(root, "versions"));
        }

        internal static bool DeletesOldMods(string folder)
        {
            try { string root = Path.GetFullPath(folder); return OwnFolder(root, ReadReceipt(root)); }
            catch (Exception) { return false; } // An unreadable record: nothing is deleted.
        }

        private static void DeleteOldMods(string backup)
        {
            try
            {
                string mods = Path.Combine(backup, "mods");
                if (Directory.Exists(mods)) Directory.Delete(mods, true);
                if (Directory.Exists(backup) && !Directory.EnumerateFileSystemEntries(backup).Any()) Directory.Delete(backup);
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { } // The game works without this; the folder just stays.
        }

        private static bool IsMod(string relative)
        {
            return relative.StartsWith("mods/", StringComparison.OrdinalIgnoreCase) && relative.EndsWith(".jar", StringComparison.OrdinalIgnoreCase);
        }

        internal static string[] InstalledMods(string root)
        {
            var receipt = ReadReceipt(Path.GetFullPath(root));
            return receipt == null ? null : receipt.Mods.Keys.ToArray();
        }

        private static Receipt ReadReceipt(string root)
        {
            string path = Paths.Under(root, ReceiptName);
            if (!File.Exists(path)) return null;
            var receipt = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }.Deserialize<Receipt>(File.ReadAllText(path));
            if (receipt == null || receipt.Mods == null) throw new InvalidDataException("Invalid Exemplar installation record.");
            foreach (var mod in receipt.Mods)
            {
                Paths.Relative(mod.Key);
                if (!IsMod(mod.Key) || mod.Value == null || mod.Value.Length != 128 || !mod.Value.All(Uri.IsHexDigit))
                    throw new InvalidDataException("Invalid mod entry in Exemplar's installation record.");
            }
            return receipt;
        }

        // Mod files in the profile that are not part of the pack, such as mods from an older version or another modpack.
        // Mods that a launcher switched off end in ".jar.disabled".
        internal static List<string> OldMods(Pack pack, string selectedFolder)
        {
            string root = Path.GetFullPath(selectedFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string modDir = Paths.Under(root, "mods");
            if (!Directory.Exists(modDir)) return new List<string>();
            var expected = new HashSet<string>(pack.Files.Select(item => item.Path), StringComparer.OrdinalIgnoreCase);
            return Directory.GetFiles(modDir).Select(file => "mods/" + Path.GetFileName(file))
                .Where(file => IsMod(file) || file.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase))
                .Where(file => !expected.Contains(file)).OrderBy(file => file, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static void Commit(Pack pack, string root, string stage, string backup, Receipt previous)
        {
            var changes = new List<Change>();
            try
            {
                var expected = new HashSet<string>(pack.Files.Select(item => item.Path), StringComparer.OrdinalIgnoreCase);
                var obsolete = new HashSet<string>(OldMods(pack, root), StringComparer.OrdinalIgnoreCase);
                if (previous != null) obsolete.UnionWith(previous.Mods.Keys.Where(old => !expected.Contains(old)));
                // Old mods are moved to the backup folder, so a player can take one back.
                foreach (var old in obsolete)
                {
                    var current = Paths.Under(root, old);
                    if (!File.Exists(current)) continue;
                    var saved = Paths.Under(backup, old);
                    Directory.CreateDirectory(Path.GetDirectoryName(saved));
                    var change = new Change { Destination = current };
                    changes.Add(change);
                    File.Move(current, saved);
                    change.Original = saved;
                }
                foreach (var file in pack.Files) CommitFile(file.Path, root, stage, backup, changes);
                CommitFile(ReceiptName, root, stage, backup, changes);
            }
            catch (Exception failure)
            {
                var restoreFailures = new List<string>();
                foreach (var change in Enumerable.Reverse(changes))
                {
                    try
                    {
                        if (change.Installed) File.Delete(change.Destination);
                        if (change.Original != null) File.Move(change.Original, change.Destination);
                    }
                    catch (Exception restore) { restoreFailures.Add(change.Destination + ": " + restore.Message); }
                }
                if (restoreFailures.Count > 0)
                    throw new IOException("Installation failed and some files could not be restored. Backups: " + backup + "\n" + String.Join("\n", restoreFailures), failure);
                throw;
            }
        }

        private static void CommitFile(string relative, string root, string stage, string backup, List<Change> changes)
        {
            string destination = Paths.Under(root, relative);
            string staged = Paths.Under(stage, relative);
            if (Downloads.SameFile(destination, staged)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            var change = new Change { Destination = destination };
            changes.Add(change);
            if (File.Exists(destination))
            {
                string saved = Paths.Under(backup, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(saved));
                File.Move(destination, saved);
                change.Original = saved;
            }
            File.Move(staged, destination);
            change.Installed = true;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;

namespace OriginsPackInstaller
{
    // Some mods may not be shared as changed copies. The pack only has our changes; the official mod is downloaded
    // and changed on the player's PC. The format is written by make_patched_pack.py.
    internal static class ModPatches
    {
        private const string IndexName = "exemplar-patches.json";
        private const long MaxSize = 64L * 1024 * 1024;

        public sealed class PatchIndex { public int format { get; set; } public PatchEntry[] patches { get; set; } }

        public sealed class PatchEntry
        {
            public string path { get; set; }
            public long fileSize { get; set; }
            public Dictionary<string, string> hashes { get; set; }
            public string patch { get; set; }
            public ManifestFile[] sources { get; set; }
        }

        public static void Add(ZipArchive archive, Dictionary<string, PackFile> files)
        {
            var index = archive.GetEntry(IndexName);
            if (index == null) return;
            if (index.Length > MaxSize) throw new InvalidDataException("The list of changed mods is too large.");
            PatchIndex list;
            using (var reader = new StreamReader(index.Open()))
                list = new JavaScriptSerializer { MaxJsonLength = (int)MaxSize }.Deserialize<PatchIndex>(reader.ReadToEnd());
            if (list == null || list.format != 1 || list.patches == null)
                throw new InvalidDataException("This pack needs a newer installer.");
            foreach (var item in list.patches)
            {
                var relative = Paths.Relative(item.path);
                var entry = item.patch == null || !item.patch.StartsWith("patches/", StringComparison.Ordinal) ? null : archive.GetEntry(item.patch);
                if (entry == null || entry.Length > MaxSize || item.sources == null || item.sources.Length == 0)
                    throw new InvalidDataException("Incomplete changes for " + relative);
                if (files.ContainsKey(relative)) throw new InvalidDataException("Duplicate pack path: " + relative);
                var result = Checked(relative, item.fileSize, item.hashes);
                result.Patch = item.patch;
                result.Sources = item.sources.Select(source =>
                {
                    var file = Checked(relative, source.fileSize, source.hashes);
                    if (source.downloads == null || source.downloads.Length == 0) throw new InvalidDataException("Incomplete download metadata for " + relative);
                    foreach (var url in source.downloads) Downloads.Validate(new Uri(url, UriKind.Absolute));
                    file.Downloads = source.downloads;
                    return file;
                }).ToArray();
                files.Add(relative, result);
            }
        }

        private static PackFile Checked(string relative, long size, Dictionary<string, string> hashes)
        {
            string sha1, sha512;
            if (size <= 0 || size > MaxSize || hashes == null || !hashes.TryGetValue("sha1", out sha1) || !hashes.TryGetValue("sha512", out sha512) ||
                sha1 == null || sha1.Length != 40 || !sha1.All(Uri.IsHexDigit) || sha512 == null || sha512.Length != 128 || !sha512.All(Uri.IsHexDigit))
                throw new InvalidDataException("Missing or invalid checksums for " + relative);
            return new PackFile { Path = relative, Size = size, Sha1 = sha1, Sha512 = sha512 };
        }

        public static void Install(Pack pack, string root, string stage, Action<string> completed, CancellationToken cancellation)
        {
            // Not in "stage" itself: only files named in the pack are moved from there to the game.
            string official = Path.Combine(stage, ".official");
            foreach (var file in pack.Files.Where(item => item.Patch != null))
            {
                cancellation.ThrowIfCancellationRequested();
                string target = Paths.Under(stage, file.Path), installed = Paths.Under(root, file.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                if (Downloads.Matches(installed, file)) File.Copy(installed, target);
                else
                {
                    Directory.CreateDirectory(official);
                    var pool = new MemoryStream();
                    foreach (var source in file.Sources)
                    {
                        string saved = Path.Combine(official, source.Sha1.ToLowerInvariant() + ".jar");
                        if (!Downloads.Matches(saved, source))
                            Downloads.Fetch(new PackFile { Path = file.Path, Size = source.Size, Sha1 = source.Sha1, Sha512 = source.Sha512, Downloads = source.Downloads }, saved, cancellation);
                        using (var jar = ZipFile.OpenRead(saved))
                            foreach (var part in jar.Entries)
                            {
                                if (pool.Length + part.Length > MaxSize) throw new InvalidDataException("An official mod is larger than expected: " + file.Path);
                                using (var input = part.Open()) input.CopyTo(pool);
                            }
                    }
                    var changes = new MemoryStream();
                    using (var archive = ZipFile.OpenRead(pack.Source))
                    using (var input = archive.GetEntry(file.Patch).Open()) input.CopyTo(changes);
                    File.WriteAllBytes(target, Apply(changes.ToArray(), pool.ToArray(), file));
                }
                if (!Downloads.Matches(target, file)) throw new IOException("The changed mod did not match the pack: " + file.Path);
                completed("Prepared " + file.Path);
            }
        }

        // A patch is the size of the result, then pieces: "copy from the official files" or "add these bytes".
        internal static byte[] Apply(byte[] patch, byte[] pool, PackFile file)
        {
            int at = 0;
            Func<long> number = () =>
            {
                long value = 0;
                for (int shift = 0; shift < 42; shift += 7)
                {
                    if (at >= patch.Length) break;
                    byte part = patch[at++];
                    value |= (long)(part & 127) << shift;
                    if (part < 128) return value;
                }
                throw new InvalidDataException("Damaged changes for " + file.Path);
            };
            if (number() != file.Size) throw new InvalidDataException("Damaged changes for " + file.Path);
            var result = new byte[file.Size];
            long done = 0, last = 0;
            while (at < patch.Length)
            {
                long head = number(), length = head >> 1;
                if (length > result.Length - done) throw new InvalidDataException("Damaged changes for " + file.Path);
                if ((head & 1) == 1)
                {
                    long move = number();
                    last += (move & 1) == 0 ? move >> 1 : -((move + 1) >> 1);
                    if (last < 0 || length > pool.Length - last) throw new InvalidDataException("Damaged changes for " + file.Path);
                    Buffer.BlockCopy(pool, (int)last, result, (int)done, (int)length);
                    last += length;
                }
                else
                {
                    if (length > patch.Length - at) throw new InvalidDataException("Damaged changes for " + file.Path);
                    Buffer.BlockCopy(patch, at, result, (int)done, (int)length);
                    at += (int)length;
                }
                done += length;
            }
            if (done != result.Length) throw new InvalidDataException("Damaged changes for " + file.Path);
            return result;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace OriginsPackInstaller
{
    internal sealed class GameProfile
    {
        public string Launcher, Name, GameDirectory, Minecraft, Loader, LoaderVersion;
        public bool SharedDirectory;

        public string VersionDescription
        {
            get
            {
                var parts = new List<string>();
                if (!String.IsNullOrWhiteSpace(Minecraft)) parts.Add("Minecraft " + Minecraft);
                if (!String.IsNullOrWhiteSpace(Loader)) parts.Add(Char.ToUpperInvariant(Loader[0]) + Loader.Substring(1) + (String.IsNullOrWhiteSpace(LoaderVersion) ? "" : " " + LoaderVersion));
                return parts.Count == 0 ? "Version not detected" : String.Join("  ·  ", parts);
            }
        }

        public ProfileCompatibility Compatibility(Pack pack, out string detail)
        {
            string minecraft = pack.Manifest.dependencies["minecraft"];
            var loader = pack.Manifest.dependencies.FirstOrDefault(pair => pair.Key == "fabric-loader" || pair.Key == "quilt-loader" || pair.Key == "forge" || pair.Key == "neoforge");
            string requiredLoader = String.IsNullOrEmpty(loader.Key) ? "vanilla" : loader.Key.Replace("-loader", "");
            string requiredVersion = loader.Value;
            if (!String.IsNullOrWhiteSpace(Minecraft) && Minecraft != minecraft)
            { detail = "Requires Minecraft " + minecraft; return ProfileCompatibility.Mismatch; }
            if (!String.IsNullOrWhiteSpace(Loader) && !String.Equals(Loader, requiredLoader, StringComparison.OrdinalIgnoreCase))
            { detail = "Requires " + requiredLoader + " rather than " + Loader; return ProfileCompatibility.Mismatch; }
            if (!String.IsNullOrWhiteSpace(LoaderVersion) && !String.IsNullOrEmpty(requiredVersion) && LoaderVersion != requiredVersion && !(requiredLoader == "neoforge" && NeoForgeIsCloseEnough(LoaderVersion, requiredVersion)))
            { detail = "Requires " + requiredLoader + " loader " + requiredVersion; return ProfileCompatibility.Mismatch; }
            if (requiredLoader == "neoforge" && String.IsNullOrWhiteSpace(Minecraft) && HasFabricPack(GameDirectory))
            { detail = "This folder has the old Fabric game. Choose a new, empty folder"; return ProfileCompatibility.Mismatch; }
            if (String.IsNullOrWhiteSpace(Minecraft) || String.IsNullOrWhiteSpace(Loader) || (!String.IsNullOrEmpty(requiredVersion) && String.IsNullOrWhiteSpace(LoaderVersion)))
            { detail = "Verify the profile's game and loader versions"; return ProfileCompatibility.Unverified; }
            detail = SharedDirectory ? "Matching versions · shared game folder" : "Matching versions";
            return ProfileCompatibility.Match;
        }

        // Launchers can be a few days behind: the Modrinth App had 21.1.268 when the pack said 21.1.269.
        // No mod in the pack needs more than 21.1.265, so that and everything newer for the same Minecraft is fine.
        internal static bool NeoForgeIsCloseEnough(string have, string required)
        {
            Version mine, wanted;
            return Version.TryParse(have, out mine) && Version.TryParse(required, out wanted) &&
                mine.Major == wanted.Major && mine.Minor == wanted.Minor && mine.Build >= Math.Min(265, wanted.Build);
        }

        // The 1.20.1 packs have a file that starts with "fabric-api-". Pack 2.0.0 does not (it uses forgified-fabric-api).
        private static bool HasFabricPack(string folder)
        {
            try
            {
                string mods = Path.Combine(folder ?? "", "mods"), receipt = Path.Combine(folder ?? "", ".exemplar-origins.json");
                return (Directory.Exists(mods) && Directory.GetFiles(mods, "fabric-api-*.jar*").Length > 0) ||
                    (File.Exists(receipt) && File.ReadAllText(receipt).IndexOf("\"mods/fabric-api-", StringComparison.OrdinalIgnoreCase) >= 0);
            }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return true; }
        }
    }

    internal enum ProfileCompatibility { Match, Unverified, Mismatch }

    internal sealed class LauncherChoice
    {
        public string Key, Name, Description;
        public List<GameProfile> Profiles = new List<GameProfile>();
    }

    internal static class LauncherProfiles
    {
        private static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        private static readonly string Documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        public static List<LauncherChoice> Discover()
        {
            var launchers = new List<LauncherChoice> {
                Create("official", "Minecraft Launcher", "Official Java Edition launcher"),
                Create("tlauncher", "TLauncher", "Existing Java game profile"),
                Create("legacy", "Legacy Launcher", "Existing Java game profile"),
                Create("modrinth", "Modrinth App", "Modrinth-managed instances"),
                Create("curseforge", "CurseForge", "CurseForge-managed instances"),
                Create("prism", "Prism Launcher / MultiMC / PolyMC", "Isolated Minecraft instances"),
                Create("atlauncher", "ATLauncher", "ATLauncher instances"),
                Create("gdlauncher", "GDLauncher", "GDLauncher instances"),
                Create("custom", "Other launcher", "Choose the game folder yourself")
            };
            var official = launchers.Single(choice => choice.Key == "official");
            var tlauncher = launchers.Single(choice => choice.Key == "tlauncher");
            var legacy = launchers.Single(choice => choice.Key == "legacy");
            var sharedGame = Path.Combine(AppData, ".minecraft");
            ReadStandardProfiles(official, sharedGame);
            foreach (var root in new[] { Path.Combine(AppData, ".tlauncher", "game"), Path.Combine(AppData, ".tlauncher", ".minecraft"), Path.Combine(AppData, "TLauncher", "game"), Path.Combine(AppData, "TLauncher", ".minecraft"), Path.Combine(AppData, ".tlauncher"), Path.Combine(AppData, "TLauncher"), Path.Combine(Home, ".minecraft"), sharedGame })
                ReadStandardProfiles(tlauncher, root);
            foreach (var root in new[] { Path.Combine(AppData, "LegacyLauncher", "game"), Path.Combine(AppData, ".legacylauncher", "game"), Path.Combine(AppData, "Legacy Launcher", "game"), sharedGame })
                ReadStandardProfiles(legacy, root);
            var modrinth = launchers.Single(choice => choice.Key == "modrinth");
            foreach (var root in new[] { Path.Combine(AppData, "ModrinthApp"), Path.Combine(AppData, "com.modrinth.theseus"), Path.Combine(AppData, "Modrinth App") })
                ReadModrinth(modrinth, root);
            var curse = launchers.Single(choice => choice.Key == "curseforge");
            foreach (var root in new[] { Path.Combine(Home, "curseforge", "minecraft", "Instances"), Path.Combine(Documents, "Curse", "Minecraft", "Instances"), Path.Combine(Documents, "Curse", "Projects", "Minecraft", "Instances") })
                ReadInstanceFolders(curse, root, false);
            var prism = launchers.Single(choice => choice.Key == "prism");
            foreach (var root in new[] { Path.Combine(AppData, "PrismLauncher", "instances"), Path.Combine(AppData, "MultiMC", "instances"), Path.Combine(AppData, "PolyMC", "instances"), Path.Combine(Home, "PrismLauncher", "instances"), Path.Combine(Home, "MultiMC", "instances") })
                ReadInstanceFolders(prism, root, true);
            var atlauncher = launchers.Single(choice => choice.Key == "atlauncher");
            foreach (var root in new[] { Path.Combine(AppData, "ATLauncher", "instances"), Path.Combine(Home, "ATLauncher", "instances") })
                ReadInstanceFolders(atlauncher, root, false);
            var gdlauncher = launchers.Single(choice => choice.Key == "gdlauncher");
            foreach (var root in new[] { Path.Combine(AppData, "gdlauncher_carbon", "instances"), Path.Combine(AppData, "gdlauncher_next", "instances"), Path.Combine(AppData, "GDLauncher", "instances") })
                ReadInstanceFolders(gdlauncher, root, true);
            return launchers;
        }

        private static LauncherChoice Create(string key, string name, string description)
        { return new LauncherChoice { Key = key, Name = name, Description = description }; }

        private static bool Add(LauncherChoice choice, GameProfile profile)
        {
            profile.GameDirectory = NormalizedDirectory(profile.GameDirectory);
            if (profile.GameDirectory == null) return false;
            profile.Launcher = choice.Name;
            var same = choice.Profiles.FirstOrDefault(item => String.Equals(item.GameDirectory, profile.GameDirectory, StringComparison.OrdinalIgnoreCase) &&
                String.Equals(item.Minecraft, profile.Minecraft, StringComparison.OrdinalIgnoreCase) && String.Equals(item.LoaderVersion, profile.LoaderVersion, StringComparison.OrdinalIgnoreCase) && String.Equals(item.Loader, profile.Loader, StringComparison.OrdinalIgnoreCase));
            if (same == null) choice.Profiles.Add(profile);
            return true;
        }

        private static string NormalizedDirectory(string directory)
        {
            try
            {
                if (String.IsNullOrWhiteSpace(directory) || !Path.IsPathRooted(directory)) return null;
                return Path.GetFullPath(directory);
            }
            catch (ArgumentException) { } catch (NotSupportedException) { } catch (IOException) { } catch (System.Security.SecurityException) { }
            return null;
        }

        private static Dictionary<string, object> Json(string path)
        {
            try { if (File.Exists(path)) return new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.Deserialize<Dictionary<string, object>>(File.ReadAllText(path)); }
            catch (IOException) { } catch (UnauthorizedAccessException) { } catch (ArgumentException) { } catch (InvalidOperationException) { } catch (System.Security.SecurityException) { } catch (NotSupportedException) { }
            return null;
        }

        private static object Value(Dictionary<string, object> data, string key)
        {
            if (data == null) return null;
            var pair = data.FirstOrDefault(item => String.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase));
            return pair.Value;
        }

        private static string StringValue(Dictionary<string, object> data, string key)
        {
            string value = Value(data, key) as string;
            return String.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        private static void ParseVersionId(GameProfile profile, string version)
        {
            if (String.IsNullOrWhiteSpace(version)) return;
            var fabric = Regex.Match(version, @"^(fabric-loader|quilt-loader)-(.+)-(\d+\.\d+(?:\.\d+)?)$", RegexOptions.IgnoreCase);
            if (fabric.Success)
            { profile.Loader = fabric.Groups[1].Value.Replace("-loader", "").ToLowerInvariant(); profile.LoaderVersion = fabric.Groups[2].Value; profile.Minecraft = fabric.Groups[3].Value; return; }
            var forge = Regex.Match(version, @"^(\d+\.\d+(?:\.\d+)?)-(forge|neoforge)-(.+)$", RegexOptions.IgnoreCase);
            if (forge.Success)
            { profile.Minecraft = forge.Groups[1].Value; profile.Loader = forge.Groups[2].Value.ToLowerInvariant(); profile.LoaderVersion = forge.Groups[3].Value; return; }
            // NeoForge's own installer names 21.1.269 for Minecraft 1.21.1 "neoforge-21.1.269".
            var neoforge = Regex.Match(version, @"^neoforge-((2[01])\.(\d+)\.\d+(?:-beta)?)$", RegexOptions.IgnoreCase);
            if (neoforge.Success)
            { profile.Minecraft = "1." + neoforge.Groups[2].Value + (neoforge.Groups[3].Value == "0" ? "" : "." + neoforge.Groups[3].Value); profile.Loader = "neoforge"; profile.LoaderVersion = neoforge.Groups[1].Value; return; }
            if (Regex.IsMatch(version, @"^\d+\.\d+(?:\.\d+)?$")) { profile.Minecraft = version; profile.Loader = "vanilla"; }
        }

        private static void ReadStandardProfiles(LauncherChoice choice, string root)
        {
            if (!Directory.Exists(root)) return;
            bool found = false;
            foreach (string file in new[] { "launcher_profiles.json", "launcher_profiles_microsoft_store.json" })
            {
                var profiles = Value(Json(Path.Combine(root, file)), "profiles") as Dictionary<string, object>;
                if (profiles == null) continue;
                foreach (var item in profiles)
                {
                    var data = item.Value as Dictionary<string, object>;
                    if (data == null) continue;
                    string path = StringValue(data, "gameDir");
                    bool shared = String.IsNullOrWhiteSpace(path);
                    if (shared) path = root;
                    var profile = new GameProfile { Name = StringValue(data, "name") ?? item.Key, GameDirectory = path, SharedDirectory = shared };
                    ParseVersionId(profile, StringValue(data, "lastVersionId"));
                    found = Add(choice, profile) || found;
                }
            }
            if (!found && (Directory.Exists(Path.Combine(root, "versions")) || Directory.Exists(Path.Combine(root, "mods")) || File.Exists(Path.Combine(root, "options.txt"))))
                Add(choice, new GameProfile { Name = Path.GetFileName(root), GameDirectory = root, SharedDirectory = true });
        }

        private static void ReadModrinth(LauncherChoice choice, string root)
        {
            if (!Directory.Exists(root)) return;
            string database = Path.Combine(root, "app.db");
            var dataRoots = new List<string> { root };
            if (File.Exists(database))
            {
                var custom = ReadSqlite(database, "SELECT custom_dir FROM settings LIMIT 1", 1);
                if (custom.Count > 0)
                {
                    string customRoot = NormalizedDirectory(custom[0][0]);
                    if (Directory.Exists(customRoot) && !String.Equals(customRoot, root, StringComparison.OrdinalIgnoreCase)) dataRoots.Insert(0, customRoot);
                }
                var rows = ReadSqlite(database, "SELECT i.name,i.path,c.game_version,c.loader,c.loader_version FROM instances i LEFT JOIN instance_content_sets c ON c.id=i.applied_content_set_id", 5);
                if (rows.Count == 0) rows = ReadSqlite(database, "SELECT name,path,game_version,mod_loader,mod_loader_version FROM profiles", 5);
                foreach (var row in rows) foreach (var dataRoot in dataRoots)
                {
                    string folder = ResolveModrinthFolder(dataRoot, row[1]);
                    if (!Directory.Exists(folder)) continue;
                    Add(choice, new GameProfile { Name = String.IsNullOrWhiteSpace(row[0]) ? Path.GetFileName(folder) : row[0], GameDirectory = folder, Minecraft = row[2], Loader = row[3], LoaderVersion = row[4] });
                    break;
                }
            }
            foreach (var dataRoot in dataRoots)
                foreach (var folder in Directories(Path.Combine(dataRoot, "profiles")).Concat(Directories(Path.Combine(dataRoot, "instances"))))
                    if (!choice.Profiles.Any(profile => String.Equals(profile.GameDirectory, folder, StringComparison.OrdinalIgnoreCase)))
                        Add(choice, new GameProfile { Name = Path.GetFileName(folder), GameDirectory = folder });
        }

        private static string ResolveModrinthFolder(string dataRoot, string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return null;
            try
            {
                if (Path.IsPathRooted(path)) return NormalizedDirectory(path);
                return new[] { Path.Combine(dataRoot, "profiles", path), Path.Combine(dataRoot, "instances", path), Path.Combine(dataRoot, path) }
                    .Select(NormalizedDirectory).FirstOrDefault(Directory.Exists);
            }
            catch (ArgumentException) { } catch (NotSupportedException) { } catch (IOException) { } catch (System.Security.SecurityException) { }
            return null;
        }

        private static string[] Directories(string path)
        {
            try { return Directory.Exists(path) ? Directory.GetDirectories(path) : new string[0]; }
            catch (IOException) { return new string[0]; } catch (UnauthorizedAccessException) { return new string[0]; }
            catch (ArgumentException) { return new string[0]; } catch (NotSupportedException) { return new string[0]; } catch (System.Security.SecurityException) { return new string[0]; }
        }

        private static void ReadInstanceFolders(LauncherChoice launcher, string root, bool nestedGame)
        {
            foreach (var folder in Directories(root)) Add(launcher, ReadInstance(launcher.Name, folder, nestedGame));
        }

        public static GameProfile ReadInstance(string launcher, string folder, bool nestedGame)
        {
            string game = folder;
            if (Directory.Exists(Path.Combine(folder, ".minecraft"))) game = Path.Combine(folder, ".minecraft");
            else if (Directory.Exists(Path.Combine(folder, "minecraft"))) game = Path.Combine(folder, "minecraft");
            else if (nestedGame && File.Exists(Path.Combine(folder, "mmc-pack.json"))) game = Path.Combine(folder, ".minecraft");
            string metaRoot = folder;
            if (String.Equals(Path.GetFileName(folder), ".minecraft", StringComparison.OrdinalIgnoreCase) || String.Equals(Path.GetFileName(folder), "minecraft", StringComparison.OrdinalIgnoreCase))
            {
                string parent = Path.GetDirectoryName(folder);
                if (!String.IsNullOrEmpty(parent) && (File.Exists(Path.Combine(parent, "mmc-pack.json")) || File.Exists(Path.Combine(parent, "minecraftinstance.json")) || File.Exists(Path.Combine(parent, "instance.json"))))
                    metaRoot = parent;
            }
            var profile = new GameProfile { Launcher = launcher, Name = Path.GetFileName(metaRoot), GameDirectory = game };
            var components = Value(Json(Path.Combine(metaRoot, "mmc-pack.json")), "components") as System.Collections.IEnumerable;
            if (components != null) foreach (var component in components)
            {
                var data = component as Dictionary<string, object>;
                string uid = StringValue(data, "uid"), version = StringValue(data, "version");
                if (uid == "net.minecraft") profile.Minecraft = version;
                if (uid == "net.fabricmc.fabric-loader" || uid == "org.quiltmc.quilt-loader" || uid == "net.minecraftforge" || uid == "net.neoforged" || uid == "net.neoforged.neoforge")
                { profile.Loader = uid == "net.fabricmc.fabric-loader" ? "fabric" : uid == "org.quiltmc.quilt-loader" ? "quilt" : uid == "net.minecraftforge" ? "forge" : "neoforge"; profile.LoaderVersion = version; }
            }
            if (components != null && !String.IsNullOrEmpty(profile.Minecraft) && String.IsNullOrEmpty(profile.Loader)) profile.Loader = "vanilla";
            var curse = Json(Path.Combine(metaRoot, "minecraftinstance.json"));
            if (curse != null)
            {
                profile.Name = StringValue(curse, "name") ?? profile.Name;
                var loader = Value(curse, "baseModLoader") as Dictionary<string, object>;
                profile.Minecraft = StringValue(curse, "minecraftVersion") ?? StringValue(curse, "gameVersion") ?? StringValue(loader, "minecraftVersion") ?? profile.Minecraft;
                ParseLoader(profile, StringValue(loader, "name") ?? StringValue(curse, "modLoader"));
                if (!String.IsNullOrEmpty(profile.Loader)) profile.LoaderVersion = profile.LoaderVersion ?? StringValue(loader, "loaderVersion") ?? StringValue(loader, "forgeVersion");
            }
            var generic = Json(Path.Combine(metaRoot, "instance.json"));
            if (generic != null && (String.IsNullOrEmpty(profile.Minecraft) || String.IsNullOrEmpty(profile.Loader)))
            {
                profile.Name = StringValue(generic, "name") ?? profile.Name;
                var minecraft = Value(generic, "minecraft") as Dictionary<string, object> ?? Value(generic, "minecraftVersion") as Dictionary<string, object>;
                profile.Minecraft = profile.Minecraft ?? StringValue(generic, "minecraftVersion") ?? StringValue(generic, "gameVersion") ?? StringValue(generic, "minecraft") ?? StringValue(minecraft, "version");
                var loader = Value(generic, "loader") as Dictionary<string, object> ?? Value(generic, "modLoader") as Dictionary<string, object>;
                if (String.IsNullOrEmpty(profile.Loader)) ParseLoader(profile, StringValue(generic, "loader") ?? StringValue(generic, "modLoader") ?? StringValue(loader, "type") ?? StringValue(loader, "name"));
                if (!String.IsNullOrEmpty(profile.Loader)) profile.LoaderVersion = profile.LoaderVersion ?? StringValue(generic, "loaderVersion") ?? StringValue(loader, "version");
            }
            return profile;
        }

        private static void ParseLoader(GameProfile profile, string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return;
            if (Regex.IsMatch(value, @"^(\d+\.\d+(?:\.\d+)?)-(forge|neoforge)-(.+)$", RegexOptions.IgnoreCase) ||
                Regex.IsMatch(value, @"^(fabric-loader|quilt-loader)-(.+)-(\d+\.\d+(?:\.\d+)?)$", RegexOptions.IgnoreCase))
            { ParseVersionId(profile, value); return; }
            var parts = Regex.Match(value, @"^(fabric|quilt|forge|neoforge)(?:-loader)?(?:[- ](.+))?$", RegexOptions.IgnoreCase);
            if (!parts.Success) return;
            profile.Loader = parts.Groups[1].Value.ToLowerInvariant();
            if (parts.Groups[2].Success) profile.LoaderVersion = parts.Groups[2].Value;
        }

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int len, out IntPtr statement, IntPtr tail);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_step(IntPtr statement);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr sqlite3_column_text(IntPtr statement, int column);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_column_bytes(IntPtr statement, int column);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_finalize(IntPtr statement);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_close(IntPtr db);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_busy_timeout(IntPtr db, int ms);

        private static List<string[]> ReadSqlite(string path, string sql, int columns)
        {
            var normal = QuerySqlite(path, sql, columns, false);
            if (normal != null) return normal;
            return QuerySqlite(path, sql, columns, true) ?? new List<string[]>();
        }

        private static List<string[]> QuerySqlite(string path, string sql, int columns, bool immutable)
        {
            IntPtr db = IntPtr.Zero, statement = IntPtr.Zero;
            try
            {
                string file = immutable ? new Uri(path).AbsoluteUri + "?immutable=1" : path;
                if (sqlite3_open_v2(Encoding.UTF8.GetBytes(file + "\0"), out db, immutable ? 65 : 1, IntPtr.Zero) != 0) return null;
                sqlite3_busy_timeout(db, 300);
                if (sqlite3_prepare_v2(db, Encoding.UTF8.GetBytes(sql + "\0"), -1, out statement, IntPtr.Zero) != 0) return null;
                var rows = new List<string[]>();
                int result;
                while ((result = sqlite3_step(statement)) == 100 && rows.Count < 1000)
                {
                    var row = new string[columns];
                    for (int i = 0; i < columns; i++)
                    {
                        IntPtr pointer = sqlite3_column_text(statement, i);
                        if (pointer == IntPtr.Zero) continue;
                        int length = sqlite3_column_bytes(statement, i);
                        if (length < 0 || length > 65536) return null;
                        var bytes = new byte[length];
                        Marshal.Copy(pointer, bytes, 0, bytes.Length);
                        row[i] = Encoding.UTF8.GetString(bytes);
                    }
                    rows.Add(row);
                }
                return result == 101 || rows.Count == 1000 ? rows : null;
            }
            catch (DllNotFoundException) { return null; } catch (EntryPointNotFoundException) { return null; } catch (BadImageFormatException) { return null; } catch (ArgumentException) { return null; }
            catch (UriFormatException) { return null; } catch (System.Security.SecurityException) { return null; }
            finally
            {
                if (statement != IntPtr.Zero) sqlite3_finalize(statement);
                if (db != IntPtr.Zero) sqlite3_close(db);
            }
        }
    }
}

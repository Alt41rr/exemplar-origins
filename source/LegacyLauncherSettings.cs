using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace OriginsPackInstaller
{
    // Reads and updates Legacy Launcher's own settings file (Java .properties format).
    // The launcher rewrites this file when it closes, so change it only while the launcher is closed.
    internal static class LegacyLauncherSettings
    {
        private static readonly Encoding Latin1 = Encoding.GetEncoding(28591);
        private static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        public static string Find(string launcherExe)
        {
            string beside = String.IsNullOrEmpty(launcherExe) ? null : Path.Combine(Path.GetDirectoryName(launcherExe), "tl.properties");
            return new[] { beside, Path.Combine(AppData, ".tlauncher", "legacy", "Minecraft", "tl.properties"),
                Path.Combine(AppData, ".tlauncher", "legacy.properties") }.FirstOrDefault(path => path != null && File.Exists(path));
        }

        public static string GameFolder(string settingsFile)
        {
            string fallback = Path.Combine(AppData, ".minecraft");
            try
            {
                string folder = settingsFile == null ? null : Get(File.ReadAllText(settingsFile, Latin1), "minecraft.gamedir");
                return String.IsNullOrWhiteSpace(folder) || !Path.IsPathRooted(folder) ? fallback : Path.GetFullPath(folder);
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { } catch (ArgumentException) { } catch (NotSupportedException) { }
            return fallback;
        }

        public static bool Running()
        {
            bool found = false;
            foreach (var process in Process.GetProcesses())
                using (process)
                {
                    try
                    {
                        string name = process.ProcessName;
                        if (name == "LL" || name.StartsWith("LegacyLauncher", StringComparison.OrdinalIgnoreCase) ||
                            ((name == "java" || name == "javaw") && process.MainWindowTitle.StartsWith("Legacy Launcher", StringComparison.OrdinalIgnoreCase))) found = true;
                    }
                    catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
                }
            return found;
        }

        public static void SelectVersion(string settingsFile, string version, bool lite, bool wasLite)
        {
            if (settingsFile == null) throw new IOException("Legacy Launcher's settings were not found.");
            if (Running()) throw new IOException("Legacy Launcher is open.");
            string text = File.ReadAllText(settingsFile, Latin1);
            string changed = Set(text, "login.version", version);
            string memory = Get(text, "minecraft.xmx"), wanted = LiteMode.Memory(memory, lite, wasLite);
            if (wanted != memory) changed = Set(changed, "minecraft.xmx", wanted);
            if (changed == text) return;
            string temp = settingsFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, changed, Latin1);
                File.Replace(temp, settingsFile, settingsFile + ".exemplar-backup");
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal static string Get(string text, string key)
        {
            string line = text.Split('\n').Select(item => item.TrimEnd('\r')).LastOrDefault(item => item.StartsWith(key + "=", StringComparison.Ordinal));
            if (line == null) return null;
            var value = new StringBuilder();
            for (int i = key.Length + 1; i < line.Length; i++)
            {
                if (line[i] != '\\' || i + 1 == line.Length) { value.Append(line[i]); continue; }
                char next = line[++i];
                int code;
                if (next == 'u' && i + 4 < line.Length && Int32.TryParse(line.Substring(i + 1, 4), System.Globalization.NumberStyles.AllowHexSpecifier, null, out code)) { value.Append((char)code); i += 4; }
                else value.Append(next == 't' ? '\t' : next == 'n' ? '\n' : next == 'r' ? '\r' : next == 'f' ? '\f' : next);
            }
            return value.ToString();
        }

        // Every other line stays exactly as the launcher wrote it. The value must be plain text without backslashes.
        internal static string Set(string text, string key, string value)
        {
            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            var lines = text.Split('\n').ToList();
            int index = lines.FindLastIndex(item => item.StartsWith(key + "=", StringComparison.Ordinal));
            if (index >= 0) { lines[index] = key + "=" + value + (lines[index].EndsWith("\r") ? "\r" : ""); return String.Join("\n", lines); }
            return text + (text.Length == 0 || text.EndsWith("\n") ? "" : newline) + key + "=" + value + newline;
        }
    }
}

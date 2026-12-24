using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace OriginsPackInstaller
{
    // Works out what an update changed and shows it as a Windows notification.
    internal sealed class ModChanges
    {
        public readonly List<string> Added = new List<string>(), Removed = new List<string>(), Updated = new List<string>();

        public static ModChanges Compare(IEnumerable<string> before, IEnumerable<string> after)
        {
            var old = new HashSet<string>(before, StringComparer.OrdinalIgnoreCase);
            var now = new HashSet<string>(after, StringComparer.OrdinalIgnoreCase);
            var gone = old.Where(file => !now.Contains(file)).Select(Name).ToList();
            var result = new ModChanges();
            foreach (var name in now.Where(file => !old.Contains(file)).Select(Name))
            {
                int match = gone.FindIndex(item => String.Equals(item, name, StringComparison.OrdinalIgnoreCase));
                if (match < 0) { result.Added.Add(name); continue; }
                gone.RemoveAt(match);
                result.Updated.Add(name);
            }
            result.Removed.AddRange(gone);
            foreach (var list in new[] { result.Added, result.Removed, result.Updated }) list.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        // "mods/VisualWorkbench-v8.0.1-1.20.1-Fabric.jar" becomes "VisualWorkbench".
        internal static string Name(string path)
        {
            string file = Regex.Replace(path.Substring(path.LastIndexOf('/') + 1), @"\.jar$", "", RegexOptions.IgnoreCase);
            string name = Regex.Replace(file, @"[-_+ ](v?\d|mc\d|(fabric|forge|neoforge|quilt|universal)(?=[-_+ ]|$)).*$", "", RegexOptions.IgnoreCase);
            return name.Replace('_', ' ').Trim();
        }

        // Windows allows 255 characters, so each line shows a few names and a count of the rest.
        public string Summary()
        {
            var lines = new[] { Line("Added", Added), Line("Removed", Removed), Line("Updated", Updated) }.Where(line => line != null).ToArray();
            return lines.Length == 0 ? "Settings and files were updated." : String.Join("\n", lines);
        }

        private static string Line(string label, List<string> names)
        {
            if (names.Count == 0) return null;
            string text = label + ": ";
            for (int i = 0; i < names.Count; i++)
            {
                string name = names[i].Length > 40 ? names[i].Substring(0, 39) + "…" : names[i];
                if (i > 0 && text.Length + name.Length > 62) return text + " and " + (names.Count - i) + " more";
                text += (i > 0 ? ", " : "") + name;
            }
            return text;
        }

        public string Details()
        {
            return String.Join("; ", new[] { Tuple.Create("added", Added), Tuple.Create("removed", Removed), Tuple.Create("updated", Updated) }
                .Where(item => item.Item2.Count > 0).Select(item => item.Item1 + ": " + String.Join(", ", item.Item2)));
        }
    }

    internal static class UpdateNotice
    {
        // Keeps the background process open for a few seconds, because the notification belongs to it.
        public static void Show(string version, string text, string logPath)
        {
            using (var components = new System.ComponentModel.Container())
            using (var icon = Icon.ExtractAssociatedIcon(Assembly.GetEntryAssembly().Location))
            {
                var tray = new NotifyIcon(components) { Icon = icon, Text = "Exemplar: Origins", Visible = true };
                var timer = new Timer(components) { Interval = 15000 };
                timer.Tick += delegate { Application.ExitThread(); };
                tray.BalloonTipClicked += delegate
                {
                    try { Process.Start(new ProcessStartInfo(logPath) { UseShellExecute = true }); } catch (System.ComponentModel.Win32Exception) { }
                    Application.ExitThread();
                };
                tray.ShowBalloonTip(10000, "Exemplar: Origins updated to " + version, text, ToolTipIcon.None);
                timer.Start();
                Application.Run();
                tray.Visible = false;
            }
        }
    }
}

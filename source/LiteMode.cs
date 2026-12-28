using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace OriginsPackInstaller
{
    // The Lite version is the same pack without heavy client-only extras, so Lite players can still join the server.
    internal static class LiteMode
    {
        public const int MemoryMb = 4096;

        // Only skip things the server does not need. Names are compared by their start, so new mod versions still match.
        private static readonly string[] Skipped = { "mods/DistantHorizons-", "mods/iris-", "mods/visuality-", "mods/animatica", "mods/AnimaticaFoxified-",
            "mods/fabricskyboxes-", "mods/fsb-interop-", "mods/nuit-", "shaderpacks/" };

        private static readonly Dictionary<string, string> Options = new Dictionary<string, string> {
            { "renderDistance", "6" }, { "simulationDistance", "5" }, { "graphicsMode", "0" }, { "renderClouds", "\"false\"" },
            { "entityShadows", "false" }, { "particles", "1" }, { "biomeBlendRadius", "0" }, { "mipmapLevels", "2" },
            { "entityDistanceScaling", "0.75" }, { "maxFps", "60" } };

        public static bool Skips(string path)
        {
            return Skipped.Any(start => path.StartsWith(start, StringComparison.OrdinalIgnoreCase));
        }

        // Lighter video settings. Used only when a player switches to Lite, so later updates keep the player's own choices.
        public static void ApplyOptions(string gameFolder)
        {
            string path = Paths.Under(Path.GetFullPath(gameFolder).TrimEnd(Path.DirectorySeparatorChar), "options.txt");
            var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string> { "version:3465" };
            foreach (var option in Options)
            {
                string line = option.Key + ":" + option.Value;
                int index = lines.FindIndex(item => item.StartsWith(option.Key + ":", StringComparison.Ordinal));
                if (index >= 0) lines[index] = line; else lines.Add(line);
            }
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllLines(temp, lines, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, path + ".exemplar-backup"); else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        // The launcher's memory setting: Lite lowers it. Full changes it only when it replaces Lite, and only if it is still Lite's value.
        public static string Memory(string current, bool lite, bool wasLite)
        {
            int value;
            bool number = Int32.TryParse(current, out value);
            if (lite) return number && value <= MemoryMb ? current : MemoryMb.ToString();
            return wasLite && number && value == MemoryMb ? "auto" : current;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatus
        {
            public uint Length, Load;
            public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtended;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

        // Memory in this PC, rounded to whole GB. 0 when Windows does not say.
        public static int PcMemoryGb()
        {
            var status = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
            return GlobalMemoryStatusEx(ref status) ? (int)Math.Round(status.TotalPhysical / 1073741824.0) : 0;
        }

        public static bool Suggested(int memoryGb) { return memoryGb > 0 && memoryGb <= 8; }
    }
}

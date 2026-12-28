using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Web.Script.Serialization;

namespace OriginsPackInstaller
{
    internal sealed class UpdateSettings
    {
        public string FeedUrl { get; set; }
        public string GameFolder { get; set; }
        public string PackPath { get; set; }
        public string InstalledSha512 { get; set; }
        public string InstalledVersion { get; set; }
        public string Requirements { get; set; }
        public bool Enabled { get; set; }
        public bool Lite { get; set; }
    }

    internal sealed class UpdateRelease
    {
        public bool paused { get; set; }
        public string versionId { get; set; }
        public string packUrl { get; set; }
        public string sha512 { get; set; }
        public long fileSize { get; set; }
    }

    internal sealed class UpdateSource
    {
        public string manifestUrl { get; set; }
    }

    internal sealed class ForegroundInstallResult
    {
        public string Backup { get; set; }
        public string PreferenceError { get; set; }
    }

    internal static class Updates
    {
        // The game version this installer is made for. Each game version has its own feed file, because installers before 1.7.0
        // cannot set up NeoForge. They keep reading the old feed, which stays on 1.20.1.
        internal const string Minecraft = "1.21.1";
        internal const string DefaultFeed = "https://raw.githubusercontent.com/Alt41rr/exemplar-origins/main/exemplar-update-1.21.1.json";
        private const string OldFeed = "https://raw.githubusercontent.com/Alt41rr/exemplar-origins/main/exemplar-update.json";
        private static readonly string TaskName = "Exemplar Origins Updater - " + WindowsIdentity.GetCurrent().User.Value;
        private static readonly string StateFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExemplarOriginsInstaller");
        private static readonly string SettingsPath = Path.Combine(StateFolder, "settings.json");
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
        private static readonly HttpClient Client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });

        static Updates()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            Client.Timeout = TimeSpan.FromMinutes(5);
            Client.DefaultRequestHeaders.UserAgent.ParseAdd("ExemplarOriginsInstaller/1.0");
        }

        public static UpdateSettings Read()
        {
            UpdateSettings settings = File.Exists(SettingsPath) ? Serializer.Deserialize<UpdateSettings>(File.ReadAllText(SettingsPath)) : new UpdateSettings();
            if (settings == null) settings = new UpdateSettings();
            var sidecar = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "update-source.json");
            if (String.IsNullOrWhiteSpace(settings.FeedUrl) && File.Exists(sidecar))
            {
                var source = Serializer.Deserialize<UpdateSource>(File.ReadAllText(sidecar));
                if (source != null) settings.FeedUrl = source.manifestUrl;
            }
            settings.FeedUrl = CurrentFeed(settings.FeedUrl);
            return settings;
        }

        // Older installers saved the address of the 1.20.1 feed on the player's PC.
        internal static string CurrentFeed(string saved)
        {
            return String.IsNullOrWhiteSpace(saved) || String.Equals(saved.Trim(), OldFeed, StringComparison.OrdinalIgnoreCase) ? DefaultFeed : saved;
        }

        private static void Write(UpdateSettings settings)
        {
            Directory.CreateDirectory(StateFolder);
            string temp = SettingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, Serializer.Serialize(settings));
                if (File.Exists(SettingsPath)) File.Replace(temp, SettingsPath, null);
                else File.Move(temp, SettingsPath);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        public static void ValidateFeed(string url)
        {
            if (String.IsNullOrWhiteSpace(url)) throw new ArgumentException("Enter a public GitHub update manifest URL before enabling background updates.");
            var uri = new Uri(url, UriKind.Absolute);
            ValidateUri(uri);
            if (uri.Host != "raw.githubusercontent.com" && uri.Host != "github.com")
                throw new ArgumentException("Use a public GitHub raw file or GitHub Release URL for the update manifest.");
        }

        private static void ValidateUri(Uri uri)
        {
            string host = uri.Host.ToLowerInvariant();
            if (uri.Scheme != "https" || !uri.IsDefaultPort || !String.IsNullOrEmpty(uri.UserInfo) ||
                !(host == "github.com" || host == "raw.githubusercontent.com" || host == "objects.githubusercontent.com" ||
                  host == "release-assets.githubusercontent.com" || host == "cdn.modrinth.com"))
                throw new InvalidDataException("Unsupported update download host: " + host);
        }

        private static HttpResponseMessage Request(Uri uri, CancellationToken cancellation)
        {
            for (int count = 0; count < 6; count++)
            {
                ValidateUri(uri);
                var response = Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellation).GetAwaiter().GetResult();
                if ((int)response.StatusCode < 300 || (int)response.StatusCode >= 400) return response;
                using (response)
                {
                    if (response.Headers.Location == null) throw new IOException("Update server returned an invalid redirect.");
                    uri = new Uri(uri, response.Headers.Location);
                }
            }
            throw new IOException("Too many update redirects.");
        }

        public static UpdateRelease GetRelease(string feed, CancellationToken cancellation)
        {
            ValidateFeed(feed);
            using (var response = Request(new Uri(feed), cancellation))
            {
                response.EnsureSuccessStatusCode();
                using (var input = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                using (var buffer = new MemoryStream())
                {
                    var block = new byte[4096];
                    int read;
                    while ((read = input.ReadAsync(block, 0, block.Length, cancellation).GetAwaiter().GetResult()) != 0)
                    {
                        if (buffer.Length + read > 65536) throw new InvalidDataException("The update manifest is too large.");
                        buffer.Write(block, 0, read);
                    }
                    string json = System.Text.Encoding.UTF8.GetString(buffer.ToArray()).TrimStart('\uFEFF');
                    var release = Serializer.Deserialize<UpdateRelease>(json);
                    if (release != null && release.paused) return release;
                    if (release == null || String.IsNullOrWhiteSpace(release.versionId) || String.IsNullOrWhiteSpace(release.packUrl) ||
                        release.sha512 == null || release.sha512.Length != 128 || !release.sha512.All(Uri.IsHexDigit) ||
                        release.fileSize < 1 || release.fileSize > 2L * 1024 * 1024 * 1024)
                        throw new InvalidDataException("The update manifest is missing valid release metadata.");
                    ValidateUri(new Uri(release.packUrl));
                    release.sha512 = release.sha512.ToLowerInvariant();
                    return release;
                }
            }
        }

        private static Pack GetPack(UpdateRelease release, CancellationToken cancellation)
        {
            string folder = Path.Combine(StateFolder, "packs");
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, release.sha512 + ".mrpack");
            if (!File.Exists(file) || new FileInfo(file).Length != release.fileSize || Downloads.Sha512(file) != release.sha512)
            {
                string temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".part");
                try
                {
                    using (var response = Request(new Uri(release.packUrl), cancellation))
                    {
                        response.EnsureSuccessStatusCode();
                        using (var source = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                        using (var output = File.Create(temp)) Downloads.Copy(source, output, release.fileSize, cancellation);
                    }
                    if (Downloads.Sha512(temp) != release.sha512) throw new IOException("The released modpack failed its checksum check.");
                    if (File.Exists(file)) File.Replace(temp, file, null); else File.Move(temp, file);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            var pack = Pack.Load(file);
            if (pack.Manifest.name != "Exemplar: Origins" || pack.Manifest.versionId != release.versionId)
                throw new InvalidDataException("The release does not match the Exemplar: Origins update manifest.");
            return pack;
        }

        public static Pack DownloadLatestPack(string feed, CancellationToken cancellation)
        {
            using (var mutex = new Mutex(false, "Local\\ExemplarOriginsUpdateState"))
            {
                EnterStateMutex(mutex);
                try
                {
                    var release = GetRelease(feed, cancellation);
                    if (release.paused) throw new IOException("The current update channel is paused. Select a local .mrpack file instead.");
                    return GetPack(release, cancellation);
                }
                finally { mutex.ReleaseMutex(); }
            }
        }

        private static void SaveAfterInstall(Pack pack, string folder, string feed, bool enabled)
        {
            if (enabled) ValidateFeed(feed);
            var settings = new UpdateSettings { PackPath = pack.Source, GameFolder = folder, FeedUrl = feed,
                Enabled = enabled, Lite = pack.Lite, InstalledSha512 = Downloads.Sha512(pack.Source), InstalledVersion = pack.Manifest.versionId, Requirements = pack.Requirements };
            SaveSettings(settings);
        }

        public static ForegroundInstallResult RunForegroundInstall(Pack pack, string folder,
            IProgress<InstallProgress> progress, CancellationToken cancellation, string feed, bool enabled)
        {
            using (var mutex = new Mutex(false, "Local\\ExemplarOriginsUpdateState"))
            {
                EnterStateMutex(mutex);
                try
                {
                    if (MinecraftRunning()) throw new IOException("Minecraft is running. Close the game before installing.");
                    if (enabled) ValidateFeed(feed);
                    string backup = Installer.Run(pack, folder, progress, cancellation, () => !MinecraftRunning());
                    var result = new ForegroundInstallResult { Backup = backup };
                    try { SaveAfterInstall(pack, folder, feed, enabled); }
                    catch (Exception failure) { result.PreferenceError = failure.GetBaseException().Message; }
                    return result;
                }
                finally { mutex.ReleaseMutex(); }
            }
        }

        public static void SavePreferences(string feed, bool enabled)
        {
            using (var mutex = new Mutex(false, "Local\\ExemplarOriginsUpdateState"))
            {
                EnterStateMutex(mutex);
                try
                {
                    var settings = Read();
                    if (enabled && (String.IsNullOrWhiteSpace(settings.GameFolder) || !Directory.Exists(settings.GameFolder)))
                        throw new IOException("Install Exemplar: Origins into a profile before enabling background updates.");
                    if (enabled) ValidateFeed(feed);
                    settings.FeedUrl = feed;
                    settings.Enabled = enabled;
                    SaveSettings(settings);
                }
                finally { mutex.ReleaseMutex(); }
            }
        }

        private static void EnterStateMutex(Mutex mutex)
        {
            bool locked;
            try { locked = mutex.WaitOne(0); } catch (AbandonedMutexException) { locked = true; }
            if (!locked) throw new IOException("An Exemplar installation or update is in progress. Try again after it finishes.");
        }

        // The caller must own the state mutex while changing preferences or the installed-pack hash.
        private static void SaveSettings(UpdateSettings settings)
        {
            if (settings.Enabled)
            {
                // Save new profile information before starting the task. On a registration
                // failure, keep the profile available for retry but turn background updates off.
                Write(settings);
                try { RegisterTask(); }
                catch
                {
                    settings.Enabled = false;
                    Write(settings);
                    throw;
                }
            }
            else
            {
                Write(settings);
                RemoveTask();
            }
        }

        private static void RegisterTask()
        {
            Directory.CreateDirectory(StateFolder);
            var target = Path.Combine(StateFolder, "Exemplar Origins.exe");
            var current = Assembly.GetEntryAssembly().Location;
            if (!String.Equals(Path.GetFullPath(current), target, StringComparison.OrdinalIgnoreCase) &&
                (!File.Exists(target) || Downloads.Sha512(current) != Downloads.Sha512(target))) File.Copy(current, target, true);
            dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            service.Connect();
            dynamic root = service.GetFolder("\\");
            string identity = WindowsIdentity.GetCurrent().Name;
            dynamic task = BuildTask(service, target, identity);
            root.RegisterTaskDefinition(TaskName, task, 6, identity, null, 3, null);
        }

        internal static dynamic BuildTask(dynamic service, string target, string identity)
        {
            dynamic task = service.NewTask(0);
            task.RegistrationInfo.Description = "Checks the configured Exemplar: Origins release every five minutes and updates the selected profile when Minecraft is closed.";
            task.Principal.UserId = identity;
            task.Principal.LogonType = 3; // Interactive token, without storing a password.
            task.Principal.RunLevel = 0;
            task.Settings.Enabled = true;
            task.Settings.StartWhenAvailable = true;
            task.Settings.DisallowStartIfOnBatteries = false;
            task.Settings.StopIfGoingOnBatteries = false;
            task.Settings.MultipleInstances = 2;
            task.Settings.ExecutionTimeLimit = "PT45M";
            dynamic trigger = task.Triggers.Create(2); // Daily trigger with repetition.
            trigger.StartBoundary = DateTime.Now.AddMinutes(1).ToString("yyyy-MM-ddTHH:mm:ss");
            trigger.DaysInterval = 1;
            trigger.Repetition.Interval = "PT5M";
            trigger.Repetition.Duration = "P1D";
            trigger.Repetition.StopAtDurationEnd = false;
            dynamic action = task.Actions.Create(0);
            action.Path = target;
            action.Arguments = "--check-updates";
            action.WorkingDirectory = Path.GetDirectoryName(target);
            return task;
        }

        private static void RemoveTask()
        {
            // A copied updater indicates that registration may have been attempted earlier.
            if (!File.Exists(Path.Combine(StateFolder, "Exemplar Origins.exe"))) return;
            dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            service.Connect();
            dynamic root = service.GetFolder("\\");
            try { root.DeleteTask(TaskName, 0); }
            catch (COMException ex) { if (ex.ErrorCode != unchecked((int)0x80070002)) throw; }
        }

        public static bool MinecraftRunning()
        {
            foreach (var name in new[] { "java", "javaw", "Minecraft" })
                foreach (var process in Process.GetProcessesByName(name))
                    using (process)
                    {
                        try
                        {
                            string title = process.MainWindowTitle;
                            if (String.IsNullOrWhiteSpace(title) || title.IndexOf("launcher", StringComparison.OrdinalIgnoreCase) < 0)
                                return true;
                        }
                        catch { return true; }
                    }
            return false;
        }

        private sealed class QuietProgress : IProgress<InstallProgress>
        {
            public void Report(InstallProgress value) { }
        }

        public static void RunBackground()
        {
            string noticeVersion = null, noticeText = null;
            using (var mutex = new Mutex(false, "Local\\ExemplarOriginsUpdateState"))
            {
                bool locked;
                try { locked = mutex.WaitOne(0); } catch (AbandonedMutexException) { locked = true; }
                if (!locked) return;
                try
                {
                    var settings = Read();
                    if (!settings.Enabled || !Directory.Exists(settings.GameFolder) || MinecraftRunning()) return;
                    using (var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(40)))
                    {
                        var release = GetRelease(settings.FeedUrl, cancellation.Token);
                        if (release.paused) return;
                        if (release.sha512 == settings.InstalledSha512) return;
                        Version installedVersion, remoteVersion;
                        if (Version.TryParse(settings.InstalledVersion, out installedVersion) && Version.TryParse(release.versionId, out remoteVersion) && remoteVersion <= installedVersion) return;
                        var pack = GetPack(release, cancellation.Token);
                        if (pack.Requirements != settings.Requirements) throw new IOException("Update requires a different game or loader version. Create or update the launcher profile manually before installing it.");
                        if (settings.Lite) pack = pack.ForLite();
                        var before = Installer.InstalledMods(settings.GameFolder);
                        if (before != null) before = before.Union(Installer.OldMods(pack, settings.GameFolder).Where(file => file.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase).ToArray();
                        Installer.Run(pack, settings.GameFolder, new QuietProgress(), cancellation.Token, () => !MinecraftRunning());
                        settings.InstalledSha512 = release.sha512;
                        settings.InstalledVersion = release.versionId;
                        settings.PackPath = pack.Source;
                        Write(settings);
                        Log("Updated Exemplar: Origins to " + release.versionId);
                        noticeVersion = release.versionId;
                        noticeText = "The modpack was updated.";
                        if (before != null)
                        {
                            var changes = ModChanges.Compare(before, Installer.InstalledMods(settings.GameFolder) ?? before);
                            noticeText = changes.Summary();
                            if (changes.Details() != "") Log("Mods " + changes.Details());
                        }
                    }
                }
                catch (Exception failure) { Log("Update deferred: " + failure.GetBaseException().Message); }
                finally { mutex.ReleaseMutex(); }
            }
            // Shown after the lock is released, so it never blocks the installer.
            if (noticeVersion == null) return;
            try { UpdateNotice.Show(noticeVersion, noticeText, Path.Combine(StateFolder, "updates.log")); }
            catch (Exception failure) { Log("Notification not shown: " + failure.GetBaseException().Message); }
        }

        private static void Log(string message)
        {
            try
            {
                Directory.CreateDirectory(StateFolder);
                var path = Path.Combine(StateFolder, "updates.log");
                if (File.Exists(path) && new FileInfo(path).Length > 1024 * 1024) File.Delete(path);
                File.AppendAllText(path, DateTime.Now.ToString("s") + " " + message + Environment.NewLine);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}


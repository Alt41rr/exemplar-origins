using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("Exemplar: Origins")]
[assembly: AssemblyProduct("Exemplar: Origins")]
[assembly: AssemblyDescription("Exemplar: Origins modpack installer")]
    [assembly: AssemblyVersion("1.9.0.0")]
    [assembly: AssemblyFileVersion("1.9.0.0")]

namespace OriginsPackInstaller
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--check-updates")
            {
                Updates.RunBackground();
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var controller = new InstallerWindow()) new System.Windows.Application().Run(controller.View);
        }
    }

    internal sealed partial class InstallerWindow : Form
    {
        private enum Page { Welcome, Launcher, Instance, Review, Installing, Complete }
        private static readonly Color Canvas = Color.FromArgb(25, 23, 21);
        private static readonly Color Side = Color.FromArgb(32, 29, 26);
        private static readonly Color Card = Color.FromArgb(47, 42, 36);
        private static readonly Color SelectedCard = Color.FromArgb(67, 57, 45);
        private static readonly Color Border = Color.FromArgb(104, 88, 68);
        private static readonly Color TextColor = Color.FromArgb(241, 231, 214);
        private static readonly Color Muted = Color.FromArgb(185, 171, 151);
        private static readonly Color Accent = Color.FromArgb(218, 190, 147);
        private static readonly Color AccentInk = Color.FromArgb(39, 31, 23);
        private static readonly Color Warning = Color.FromArgb(231, 177, 108);

        private readonly List<LauncherChoice> launchers = new List<LauncherChoice>();
        private Page page;
        private Pack pack;
        private LauncherChoice selectedLauncher;
        private GameProfile selectedProfile;
        private bool automaticLegacyFabric;
        private string legacyRoot;
        private string legacySelectError;
        private UpdateSettings preferences;
        private string feedUrl;
        private bool backgroundUpdates;
        private bool lite;
        private string liteError;
        private readonly int pcMemoryGb = LiteMode.PcMemoryGb();
        private bool confirmedProfile;
        private Page homePage = Page.Welcome; // the screen with the Install button that was used
        private bool initialized;
        private CancellationTokenSource operation;
        private bool allowCancel;
        private bool closeWhenFinished;
        private string notice;
        private string installError;
        private ForegroundInstallResult installResult;
        private void LoadPreferences()
        {
            try { preferences = Updates.Read(); }
            catch (Exception error)
            {
                preferences = new UpdateSettings { FeedUrl = Updates.DefaultFeed };
                notice = "Saved settings could not be read. " + error.GetBaseException().Message;
            }
            feedUrl = preferences.FeedUrl ?? "";
            lite = String.IsNullOrWhiteSpace(preferences.GameFolder) ? LiteMode.Suggested(pcMemoryGb) : preferences.Lite;
            backgroundUpdates = preferences.Enabled || (String.IsNullOrWhiteSpace(preferences.GameFolder) && !String.IsNullOrWhiteSpace(feedUrl));
        }
        // An installer built with -Pack has the pack inside, so players need only one file.
        private static string PackInside()
        {
            using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("PackInside"))
            {
                if (input == null) return null;
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExemplarOriginsInstaller", "packs");
                Directory.CreateDirectory(folder);
                string file = Path.Combine(folder, "inside-" + Assembly.GetExecutingAssembly().ManifestModule.ModuleVersionId.ToString("N") + ".mrpack");
                if (File.Exists(file) && new FileInfo(file).Length == input.Length) return file;
                using (var output = File.Create(file)) input.CopyTo(output);
                return file;
            }
        }
        private void FindLocalPack()
        {
            // The pack of the last installation is not used here: it can be an old version, and the 1.20.1 pack would be installed again.
            var candidates = new List<string>();
            try { var inside = PackInside(); if (inside != null) candidates.Add(inside); }
            catch (IOException error) { notice = error.Message; } catch (UnauthorizedAccessException error) { notice = error.Message; }
            try { candidates.AddRange(Directory.GetFiles(AppDomain.CurrentDomain.BaseDirectory, "*.mrpack")); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            foreach (var candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var available = Pack.Load(candidate);
                    if (!String.Equals(available.Manifest.name, "Exemplar: Origins", StringComparison.OrdinalIgnoreCase) || available.Manifest.dependencies["minecraft"] != Updates.Minecraft) continue;
                    Version currentVersion, availableVersion;
                    if (pack == null || (Version.TryParse(pack.Manifest.versionId, out currentVersion) && Version.TryParse(available.Manifest.versionId, out availableVersion) && availableVersion.CompareTo(currentVersion) > 0)) pack = available;
                }
                catch (Exception error) { if (pack == null) notice = "Could not open the local pack. " + error.GetBaseException().Message; }
            }
        }
        private string PackSummary()
        {
            return pack == null ? "Download the latest official release or choose an Exemplar .mrpack file." :
                pack.Manifest.name + " " + pack.Manifest.versionId + "\r\n" + pack.Requirements + "  ·  " + pack.DownloadCount + " download files";
        }
        private void BrowsePack()
        {
            using (var dialog = new OpenFileDialog { Filter = "Modrinth modpacks (*.mrpack)|*.mrpack", CheckFileExists = true })
            {
                if (dialog.ShowDialog(DialogOwner) != DialogResult.OK) return;
                try
                {
                    var chosen = Pack.Load(dialog.FileName);
                    if (!String.Equals(chosen.Manifest.name, "Exemplar: Origins", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("This installer expects an Exemplar: Origins release.");
                    pack = chosen;
                    confirmedProfile = false;
                    notice = null;
                    QuickPick();
                }
                catch (Exception error) { notice = error.GetBaseException().Message; }
                Render(Page.Welcome);
            }
        }
        private async Task DownloadPack(bool advanceAfter)
        {
            if (operation != null) return;
            try { Updates.ValidateFeed(feedUrl); }
            catch (Exception error) { notice = error.Message; Render(Page.Welcome); return; }
            operation = new CancellationTokenSource();
            allowCancel = true;
            notice = "Downloading and verifying the latest Exemplar release…";
            Render(Page.Welcome);
            var token = operation.Token;
            string source = feedUrl;
            bool success = false;
            try
            {
                var latest = await Task.Run(() => Updates.DownloadLatestPack(source, token));
                token.ThrowIfCancellationRequested();
                pack = latest; confirmedProfile = false; notice = null; success = true;
            }
            catch (OperationCanceledException) { notice = "Download cancelled. You can try again or choose a local modpack."; }
            catch (Exception error) { notice = "Could not download the modpack. " + error.GetBaseException().Message; }
            finally { operation.Dispose(); operation = null; allowCancel = false; }
            if (closeWhenFinished) { View.Close(); return; }
            if (success) QuickPick();
            if (success && advanceAfter && !ProfileReady()) EnterLaunchers(); else Render(Page.Welcome);
        }
        private void Discover()
        {
            var selected = selectedLauncher == null ? null : selectedLauncher.Key;
            var previousProfile = selectedProfile;
            launchers.Clear();
            launchers.AddRange(LauncherProfiles.Discover());
            selectedLauncher = launchers.FirstOrDefault(item => item.Key == selected);
            selectedProfile = selectedLauncher == null || previousProfile == null ? null :
                selectedLauncher.Profiles.FirstOrDefault(item => SameProfile(item, previousProfile));
            confirmedProfile = false;
            initialized = true;
        }
        private void EnterLaunchers()
        {
            if (!initialized) Discover();
            if (selectedLauncher == null && !String.IsNullOrWhiteSpace(preferences.GameFolder))
            {
                selectedLauncher = launchers.FirstOrDefault(item => item.Profiles.Any(profile => String.Equals(profile.GameDirectory, preferences.GameFolder, StringComparison.OrdinalIgnoreCase)));
                if (selectedLauncher != null) selectedProfile = selectedLauncher.Profiles.FirstOrDefault(profile => String.Equals(profile.GameDirectory, preferences.GameFolder, StringComparison.OrdinalIgnoreCase));
            }
            Render(Page.Launcher);
        }
        // Finds the right game folder, so most players only press Install.
        private void QuickPick()
        {
            if (pack == null || ProfileReady()) return;
            try
            {
                if (!initialized) Discover();
                string detail;
                var ready = launchers.SelectMany(choice => choice.Profiles.Select(profile => new { choice, profile }))
                    .Where(item => !item.profile.SharedDirectory && item.profile.Compatibility(pack, out detail) == ProfileCompatibility.Match).ToList();
                var best = ready.FirstOrDefault(item => SamePath(item.profile.GameDirectory, preferences.GameFolder)) ??
                    ready.FirstOrDefault(item => Installer.DeletesOldMods(item.profile.GameDirectory)) ??
                    ready.FirstOrDefault(item => (item.profile.Name ?? "").IndexOf("exemplar", StringComparison.OrdinalIgnoreCase) >= 0);
                if (best != null) { selectedLauncher = best.choice; selectedProfile = best.profile; automaticLegacyFabric = false; return; }
                if (LegacySetup.Supports(pack) && LegacyLauncherSettings.Find(legacyLauncherPath) != null)
                {
                    selectedLauncher = launchers.First(choice => choice.Key == "legacy");
                    PrepareLegacy(null);
                }
            }
            catch (Exception) { selectedLauncher = null; selectedProfile = null; automaticLegacyFabric = false; } // The player can still choose by hand.
        }
        private static bool SameProfile(GameProfile a, GameProfile b)
        {
            return a != null && b != null && SamePath(a.GameDirectory, b.GameDirectory) && a.VersionDescription == b.VersionDescription;
        }
        private static bool SamePath(string a, string b)
        {
            return !String.IsNullOrWhiteSpace(a) && !String.IsNullOrWhiteSpace(b) &&
                String.Equals(a.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                    b.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
        }
        private bool NeedsConfirmation()
        {
            if (pack == null || selectedProfile == null) return false;
            string detail;
            return selectedProfile.Compatibility(pack, out detail) == ProfileCompatibility.Unverified || selectedProfile.SharedDirectory;
        }
        private void SetupLegacyFabric(string root = null)
        {
            if (pack == null || !LegacySetup.Supports(pack)) return;
            PrepareLegacy(root);
            Render(Page.Instance);
        }
        private void PrepareLegacy(string root)
        {
            if (String.IsNullOrWhiteSpace(root))
                root = LegacyDefaultRoot();
            legacyRoot = Path.GetFullPath(root);
            selectedProfile = new GameProfile {
                Name = LegacySetup.VersionName(pack), Launcher = "Legacy Launcher", GameDirectory = LegacySetup.GameFolder(pack, legacyRoot),
                Minecraft = pack.Manifest.dependencies["minecraft"], Loader = LegacySetup.LoaderName(pack).ToLowerInvariant(), LoaderVersion = LegacySetup.LoaderVersion(pack)
            };
            automaticLegacyFabric = true;
            confirmedProfile = false;
        }
        private string LegacyDefaultRoot()
        {
            return LegacyLauncherSettings.GameFolder(LegacyLauncherSettings.Find(legacyLauncherPath));
        }
        private string legacyLauncherPath;
        private void BrowseLegacyLauncher()
        {
            using (var dialog = new OpenFileDialog { Title = "Locate Legacy Launcher executable", Filter = "Windows applications (*.exe)|*.exe", CheckFileExists = true })
            {
                if (!String.IsNullOrEmpty(legacyLauncherPath) && File.Exists(legacyLauncherPath)) dialog.FileName = legacyLauncherPath;
                if (dialog.ShowDialog(DialogOwner) != DialogResult.OK) return;
                legacyLauncherPath = Path.GetFullPath(dialog.FileName);
                BrowseLegacyRoot();
                Render(Page.Instance);
            }
        }
        private void BrowseLegacyRoot()
        {
            using (var dialog = new FolderBrowserDialog { Description = "Select the Minecraft game data folder used by Legacy Launcher (usually .minecraft).", ShowNewFolderButton = true })
            {
                string launcherFolder = String.IsNullOrEmpty(legacyLauncherPath) ? null : Path.GetDirectoryName(legacyLauncherPath);
                string nearbyGame = launcherFolder == null ? null : new[] { Path.Combine(launcherFolder, ".minecraft"), Path.Combine(launcherFolder, "game"), launcherFolder }
                    .FirstOrDefault(p => Directory.Exists(Path.Combine(p, "versions")));
                if (nearbyGame != null) dialog.SelectedPath = nearbyGame;
                else if (automaticLegacyFabric && Directory.Exists(legacyRoot)) dialog.SelectedPath = legacyRoot;
                else if (Directory.Exists(LegacyDefaultRoot())) dialog.SelectedPath = LegacyDefaultRoot();
                else if (!String.IsNullOrEmpty(legacyLauncherPath)) dialog.SelectedPath = Path.GetDirectoryName(legacyLauncherPath);
                if (dialog.ShowDialog(DialogOwner) == DialogResult.OK) SetupLegacyFabric(dialog.SelectedPath);
            }
        }
        private void BrowseInstance()
        {
            using (var dialog = new FolderBrowserDialog { Description = "Select the game directory for the chosen launcher profile", ShowNewFolderButton = true })
            {
                if (selectedProfile != null && Directory.Exists(selectedProfile.GameDirectory)) dialog.SelectedPath = selectedProfile.GameDirectory;
                else if (Directory.Exists(preferences.GameFolder)) dialog.SelectedPath = preferences.GameFolder;
                if (dialog.ShowDialog(DialogOwner) != DialogResult.OK) return;
                string path = Path.GetFullPath(dialog.SelectedPath);
                selectedProfile = ResolveBrowsedProfile(path);
                automaticLegacyFabric = false;
                confirmedProfile = false;
                Render(Page.Instance);
            }
        }
        private GameProfile ResolveBrowsedProfile(string path)
        {
            var inspected = LauncherProfiles.ReadInstance(selectedLauncher.Name, path, false);
            var known = launchers.SelectMany(choice => choice.Profiles).Where(profile =>
                SamePath(profile.GameDirectory, path) || SamePath(profile.GameDirectory, inspected.GameDirectory)).ToList();
            var local = known.Where(profile => selectedLauncher.Profiles.Contains(profile)).ToList();
            string detail;
            var detected = local.FirstOrDefault(profile => profile.Compatibility(pack, out detail) == ProfileCompatibility.Match) ??
                local.FirstOrDefault(profile => profile.Compatibility(pack, out detail) == ProfileCompatibility.Mismatch) ??
                known.FirstOrDefault(profile => profile.Compatibility(pack, out detail) == ProfileCompatibility.Match) ??
                known.FirstOrDefault(profile => profile.Compatibility(pack, out detail) == ProfileCompatibility.Mismatch) ??
                local.FirstOrDefault() ?? known.FirstOrDefault();
            if (detected == null) return inspected;
            if (known.Any(profile => !SameProfile(profile, detected))) detected.SharedDirectory = true;
            return detected;
        }
        private bool ProfileReady()
        {
            if (pack == null || selectedProfile == null || String.IsNullOrWhiteSpace(selectedProfile.GameDirectory)) return false;
            string detail;
            var compatible = selectedProfile.Compatibility(pack, out detail);
            return compatible != ProfileCompatibility.Mismatch && (!NeedsConfirmation() || confirmedProfile);
        }
        private void EditSource()
        {
            using (var dialog = new Form { Text = "Exemplar update source", StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, ClientSize = new Size(510, 158), BackColor = Card, ForeColor = TextColor, Font = Font, MaximizeBox = false, MinimizeBox = false })
            {
                var label = MakeLabel("Public update manifest URL", 11, TextColor, true); label.SetBounds(16, 15, 470, 25);
                var field = new TextBox { Text = feedUrl, BackColor = Canvas, ForeColor = TextColor, BorderStyle = BorderStyle.FixedSingle }; field.SetBounds(16, 49, 478, 28);
                var save = ActionButton("Save", delegate { try { Updates.ValidateFeed(field.Text.Trim()); feedUrl = field.Text.Trim(); dialog.DialogResult = DialogResult.OK; } catch (Exception error) { MessageBox.Show(dialog, error.Message, "Invalid update source", MessageBoxButtons.OK, MessageBoxIcon.Information); } }, 100); save.SetBounds(394, 101, 100, 38);
                var cancel = ActionButton("Cancel", delegate { dialog.DialogResult = DialogResult.Cancel; }, 100); cancel.SetBounds(281, 101, 100, 38);
                dialog.Controls.AddRange(new Control[] { label, field, save, cancel }); dialog.AcceptButton = save; dialog.CancelButton = cancel;
                dialog.ShowDialog(DialogOwner);
            }
        }
        private void ManageUpdates()
        {
            using (var dialog = new Form { Text = "Manage Exemplar updates", StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, ClientSize = new Size(530, 235), BackColor = Card, ForeColor = TextColor, Font = Font, MaximizeBox = false, MinimizeBox = false })
            {
                var label = MakeLabel("Installed profile", 11, Accent, true); label.SetBounds(16, 14, 495, 24);
                var folder = MakeLabel(preferences.GameFolder, 10, TextColor, false); folder.SetBounds(16, 44, 495, 44);
                var enabled = new CheckBox { Text = "Enable five-minute background updates", Checked = preferences.Enabled, ForeColor = TextColor, BackColor = Card }; enabled.SetBounds(16, 96, 495, 30);
                var field = new TextBox { Text = feedUrl, BackColor = Canvas, ForeColor = TextColor, BorderStyle = BorderStyle.FixedSingle }; field.SetBounds(16, 133, 498, 27);
                var save = ActionButton("Save settings", delegate
                {
                    try { Updates.SavePreferences(field.Text.Trim(), enabled.Checked); preferences = Updates.Read(); feedUrl = preferences.FeedUrl; backgroundUpdates = preferences.Enabled; dialog.DialogResult = DialogResult.OK; }
                    catch (Exception error) { MessageBox.Show(dialog, error.Message, "Update preferences", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }, 130); save.SetBounds(384, 183, 130, 38);
                var cancel = ActionButton("Cancel", delegate { dialog.DialogResult = DialogResult.Cancel; }, 100); cancel.SetBounds(271, 183, 100, 38);
                dialog.Controls.AddRange(new Control[] { label, folder, enabled, field, save, cancel }); dialog.AcceptButton = save; dialog.CancelButton = cancel;
                if (dialog.ShowDialog(DialogOwner) == DialogResult.OK) { notice = preferences.Enabled ? "Background updates are enabled." : "Background updates are disabled."; Render(Page.Welcome); }
            }
        }
        private async Task Install()
        {
            if (!ProfileReady() || operation != null) return;
            if (page == Page.Welcome || page == Page.Review) homePage = page;
            if (automaticLegacyFabric && LegacyLauncherSettings.Running()) { notice = "Close Legacy Launcher first, so Exemplar Origins can be selected for you. Then press Install again."; Render(homePage); return; }
            if (Updates.MinecraftRunning()) { notice = "Close Minecraft and any running Java games before installing the pack."; Render(homePage); return; }
            try { if (backgroundUpdates) Updates.ValidateFeed(feedUrl); }
            catch (Exception error) { notice = error.Message; Render(homePage); return; }
            notice = null;
            installError = null;
            installResult = null;
            legacySelectError = null;
            liteError = null;
            operation = new CancellationTokenSource();
            allowCancel = true;
            var activePack = lite ? pack.ForLite() : pack;
            var destination = selectedProfile.GameDirectory;
            bool newLite = lite && !(preferences.Lite && SamePath(preferences.GameFolder, destination));
            bool wasLite = preferences.Lite;
            var token = operation.Token;
            string activeFeed = feedUrl;
            bool enable = backgroundUpdates;
            Render(Page.Installing);
            var reporter = new Progress<InstallProgress>(update =>
            {
                if (operation == null || page != Page.Installing || progressBar == null || token.IsCancellationRequested) return;
                double previous = progressBar.Value;
                progressBar.Value = Math.Max(previous, Math.Min(progressBar.Maximum, update.Done));
                progressStatus.Text = progressBar.Value + " / " + Math.Max(update.Total, progressBar.Maximum) + " files verified";
                if (update.Done >= previous) progressDetails.Text = update.Message;
                if (update.Message == "Installing files. Please wait…") { progressStatus.Text = "Installing verified files"; allowCancel = false; RefreshActions(); }
            });
            bool cancelled = false;
            bool setupFabric = automaticLegacyFabric;
            string fabricRoot = legacyRoot;
            string launcherSettings = setupFabric ? LegacyLauncherSettings.Find(legacyLauncherPath) : null;
            string selectError = null, optionsError = null;
            try { installResult = await Task.Run(() => {
                if (setupFabric)
                {
                    ((IProgress<InstallProgress>)reporter).Report(new InstallProgress { Done = 0, Total = activePack.Files.Count, Message = "Downloading " + LegacySetup.LoaderName(activePack) + " and creating the Legacy Launcher profile. This can take a few minutes…" });
                    LegacySetup.Install(activePack, fabricRoot, launcherSettings, token);
                }
                var result = Updates.RunForegroundInstall(activePack, destination, reporter, token, activeFeed, enable);
                if (newLite)
                {
                    try { LiteMode.ApplyOptions(destination); }
                    catch (IOException error) { optionsError = error.Message; }
                    catch (UnauthorizedAccessException error) { optionsError = error.Message; }
                }
                if (setupFabric)
                {
                    // The pack is installed by now, so a problem here is only a note for the player.
                    try { LegacyLauncherSettings.SelectVersion(launcherSettings, LegacySetup.VersionName(activePack), activePack.Lite, wasLite); }
                    catch (IOException error) { selectError = error.Message; }
                    catch (UnauthorizedAccessException error) { selectError = error.Message; }
                }
                return result;
            }); }
            catch (OperationCanceledException) { cancelled = true; notice = "Installation cancelled safely."; }
            catch (Exception error)
            {
                var aggregate = error as AggregateException;
                if (aggregate != null) error = aggregate.Flatten().InnerExceptions.First();
                installError = error.GetBaseException().Message;
            }
            finally { operation.Dispose(); operation = null; allowCancel = false; }
            if (closeWhenFinished) { View.Close(); return; }
            if (cancelled) Render(homePage);
            else if (installError != null) Render(Page.Installing);
            else
            {
                legacySelectError = selectError;
                liteError = optionsError;
                try { preferences = Updates.Read(); } catch { }
                Render(Page.Complete);
            }
        }
        private async Task Advance()
        {
            if (operation != null) { RequestCancel(); return; }
            switch (page)
            {
                case Page.Welcome: if (pack == null) await DownloadPack(true); else if (ProfileReady()) await Install(); else EnterLaunchers(); break;
                case Page.Launcher:
                    if (selectedLauncher != null && selectedLauncher.Key == "legacy" && LegacySetup.Supports(pack) && selectedProfile == null) SetupLegacyFabric();
                    else if (selectedLauncher != null) Render(Page.Instance);
                    break;
                case Page.Instance: if (ProfileReady()) Render(Page.Review); break;
                case Page.Review: case Page.Installing: await Install(); break;
                case Page.Complete: View.Close(); break;
            }
        }
        private void GoBack()
        {
            if (operation != null) return;
            if (page == Page.Launcher) Render(Page.Welcome);
            else if (page == Page.Instance) Render(Page.Launcher);
            else if (page == Page.Review) Render(Page.Instance);
            else if (page == Page.Installing) Render(homePage);
        }
        private void RequestCancel()
        {
            if (operation == null || !allowCancel) return;
            operation.Cancel();
            allowCancel = false;
            if (page == Page.Installing && progressDetails != null) progressDetails.Text = "Cancelling safely…";
            if (page == Page.Welcome) { notice = "Cancelling download…"; Render(Page.Welcome); }
            RefreshActions();
        }
        private void ShowLog()
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExemplarOriginsInstaller", "updates.log");
            if (File.Exists(path)) OpenExternal(path);
            else MessageBox.Show(DialogOwner, "Exemplar has no background update log yet.", "Update log", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        private void OpenExternal(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception error) { MessageBox.Show(DialogOwner, error.Message, "Could not open", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        }
        private static Label MakeLabel(string text, float size, Color color, bool bold)
        {
            return new Label { Text = text, ForeColor = color, AutoSize = false,
                Font = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size), TextAlign = ContentAlignment.TopLeft, Margin = Padding.Empty };
        }
        private static void ConfigureButton(Button button, string caption, bool accent)
        {
            button.Text = caption;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderColor = accent ? Accent : Border;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.MouseOverBackColor = accent ? Color.FromArgb(238, 214, 177) : SelectedCard;
            button.BackColor = accent ? Accent : Card;
            button.ForeColor = accent ? AccentInk : TextColor;
            button.Font = new Font("Segoe UI Semibold", 10f);
            button.UseVisualStyleBackColor = false;
            button.Cursor = Cursors.Hand;
        }
        private Button ActionButton(string caption, EventHandler handler, int width = 175)
        {
            var button = new Button { Width = width, Height = 38, Margin = new Padding(0, 0, 10, 7) };
            ConfigureButton(button, caption, false);
            button.Click += handler;
            return button;
        }
    }
}


using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Reflection;

[assembly: AssemblyTitle("Exemplar: Origins")]
[assembly: AssemblyProduct("Exemplar: Origins")]
[assembly: AssemblyDescription("Exemplar: Origins modpack installer")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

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
            Application.Run(new InstallerWindow());
        }
    }

    internal sealed class ProfileFolder
    {
        public string Name;
        public string Path;
        public override string ToString() { return Name; }
    }

    internal sealed class InstallerWindow : Form
    {
        private readonly TextBox packPath = new TextBox();
        private readonly TextBox gamePath = new TextBox();
        private readonly ComboBox profiles = new ComboBox();
        private readonly Label packInfo = new Label();
        private readonly Label status = new Label();
        private readonly ProgressBar bar = new ProgressBar();
        private readonly Button choosePack = new Button();
        private readonly Button chooseFolder = new Button();
        private readonly Button install = new Button();
        private readonly Button cancel = new Button();
        private readonly TextBox updateFeed = new TextBox();
        private readonly CheckBox autoUpdate = new CheckBox();
        private readonly Button saveUpdates = new Button();
        private Pack pack;
        private CancellationTokenSource cancellation;
        private bool closeWhenFinished;

        public InstallerWindow()
        {
            Text = "Exemplar: Origins";
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(780, 700);
            MinimumSize = new Size(700, 700);
            Font = new Font("Segoe UI", 10f);
            AutoScaleMode = AutoScaleMode.Font;

            var frame = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20), ColumnCount = 2, RowCount = 15 };
            frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            frame.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 125));
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            frame.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));

            var title = new Label { Text = "Exemplar: Origins", Font = new Font("Segoe UI Semibold", 20), Dock = DockStyle.Fill };
            AddWide(frame, title, 0);
            AddWide(frame, LabelText("Create a dedicated game profile in your launcher first. This tool installs the modpack's client files into that profile's game folder."), 1);
            AddWide(frame, LabelText("Modrinth export (.mrpack)"), 2);
            packPath.ReadOnly = true;
            packPath.Dock = DockStyle.Fill;
            frame.Controls.Add(packPath, 0, 3);
            SetupButton(choosePack, "Browse…", delegate { SelectPack(); });
            frame.Controls.Add(choosePack, 1, 3);
            packInfo.Text = "Select the exported modpack.";
            packInfo.ForeColor = Color.FromArgb(78, 89, 99);
            packInfo.Dock = DockStyle.Fill;
            AddWide(frame, packInfo, 4);
            AddWide(frame, LabelText("Minecraft profile folder"), 5);
            profiles.DropDownStyle = ComboBoxStyle.DropDownList;
            profiles.Dock = DockStyle.Fill;
            profiles.SelectedIndexChanged += delegate
            {
                var selected = profiles.SelectedItem as ProfileFolder;
                if (selected != null) gamePath.Text = selected.Path;
            };
            AddWide(frame, profiles, 6);
            gamePath.Dock = DockStyle.Fill;
            gamePath.TextChanged += delegate { RefreshInstall(); };
            frame.Controls.Add(gamePath, 0, 7);
            SetupButton(chooseFolder, "Choose folder…", delegate { SelectFolder(); });
            frame.Controls.Add(chooseFolder, 1, 7);
            AddWide(frame, LabelText("Use the same Minecraft and mod-loader versions shown above. Close Minecraft and the launcher before installing. Existing replaced files are backed up."), 8);
            AddWide(frame, LabelText("Automatic updates — public GitHub update manifest URL (optional)"), 9);
            updateFeed.Dock = DockStyle.Fill;
            AddWide(frame, updateFeed, 10);
            autoUpdate.Text = "Check for updates in the background every 5 minutes";
            autoUpdate.Dock = DockStyle.Fill;
            frame.Controls.Add(autoUpdate, 0, 11);
            SetupButton(saveUpdates, "Save settings", delegate { SaveUpdatePreferences(); });
            frame.Controls.Add(saveUpdates, 1, 11);
            bar.Dock = DockStyle.Fill;
            AddWide(frame, bar, 12);
            status.Text = "Ready";
            status.AutoEllipsis = true;
            status.Dock = DockStyle.Fill;
            AddWide(frame, status, 13);
            SetupButton(cancel, "Cancel", delegate { RequestCancel(); });
            cancel.Enabled = false;
            cancel.Dock = DockStyle.Right;
            cancel.Width = 115;
            frame.Controls.Add(cancel, 0, 14);
            SetupButton(install, "Install pack", async delegate { await InstallPack(); });
            frame.Controls.Add(install, 1, 14);
            Controls.Add(frame);

            profiles.Items.Add(new ProfileFolder { Name = "Choose a custom game folder", Path = "" });
            foreach (var profile in FindProfiles()) profiles.Items.Add(profile);
            profiles.SelectedIndex = 0;
            RefreshInstall();
            try
            {
                var preferences = Updates.Read();
                updateFeed.Text = preferences.FeedUrl ?? "";
                autoUpdate.Checked = preferences.Enabled || (String.IsNullOrWhiteSpace(preferences.GameFolder) && !String.IsNullOrWhiteSpace(preferences.FeedUrl));
                if (Directory.Exists(preferences.GameFolder)) gamePath.Text = preferences.GameFolder;
                if (File.Exists(preferences.PackPath)) LoadPack(preferences.PackPath);
                else
                {
                    var nearbyPacks = Directory.GetFiles(AppDomain.CurrentDomain.BaseDirectory, "*.mrpack");
                    if (nearbyPacks.Length == 1) LoadPack(nearbyPacks[0]);
                }
            }
            catch (Exception failure) { status.Text = "Couldn't read saved preferences: " + failure.Message; }

            FormClosing += delegate(object sender, FormClosingEventArgs args)
            {
                if (cancellation == null) return;
                args.Cancel = true;
                closeWhenFinished = true;
                RequestCancel();
            };
        }

        private static Label LabelText(string text)
        {
            return new Label { Text = text, Dock = DockStyle.Fill, AutoEllipsis = false };
        }

        private static void AddWide(TableLayoutPanel panel, Control control, int row)
        {
            panel.Controls.Add(control, 0, row);
            panel.SetColumnSpan(control, 2);
        }

        private static void SetupButton(Button button, string text, EventHandler click)
        {
            button.Text = text;
            button.Dock = DockStyle.Fill;
            button.Click += click;
        }

        private void SelectPack()
        {
            using (var dialog = new OpenFileDialog { Filter = "Modrinth modpacks (*.mrpack)|*.mrpack", CheckFileExists = true })
                if (dialog.ShowDialog(this) == DialogResult.OK) LoadPack(dialog.FileName);
        }

        private void LoadPack(string file)
        {
            try
            {
                pack = Pack.Load(file);
                packPath.Text = file;
                packInfo.Text = pack.Manifest.name + " " + pack.Manifest.versionId + "\r\n" + pack.Requirements +
                    "  |  " + pack.DownloadCount + " downloads (" + (pack.DownloadSize / 1048576.0).ToString("0") + " MB)";
                status.Text = String.IsNullOrWhiteSpace(gamePath.Text) ? "Modpack checked. Choose your game folder." : "Modpack checked. Ready to install.";
            }
            catch (Exception failure)
            {
                pack = null;
                packPath.Text = "";
                packInfo.Text = "Unable to read the selected pack.";
                MessageBox.Show(this, failure.Message, "Invalid modpack", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            RefreshInstall();
        }

        private void SelectFolder()
        {
            using (var dialog = new FolderBrowserDialog { Description = "Select the game folder used by the Minecraft instance", ShowNewFolderButton = true })
            {
                if (Directory.Exists(gamePath.Text)) dialog.SelectedPath = gamePath.Text;
                if (dialog.ShowDialog(this) == DialogResult.OK) gamePath.Text = dialog.SelectedPath;
            }
        }

        private void RefreshInstall()
        {
            install.Enabled = cancellation == null && pack != null && !String.IsNullOrWhiteSpace(gamePath.Text);
        }

        private void SaveUpdatePreferences()
        {
            try
            {
                if (autoUpdate.Checked)
                {
                    var preferences = Updates.Read();
                    if (!String.IsNullOrWhiteSpace(preferences.GameFolder) && MessageBox.Show(this, "Enable background updates for the installed profile?\r\n\r\n" +
                        preferences.GameFolder + "\r\n\r\nWindows will check for updates every five minutes when you are logged on.", "Confirm background updates",
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                }
                Updates.SavePreferences(updateFeed.Text.Trim(), autoUpdate.Checked);
                status.Text = autoUpdate.Checked ? "Background updates enabled for the installed profile." : "Background updates disabled.";
            }
            catch (Exception failure)
            {
                MessageBox.Show(this, failure.Message, "Update preferences", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void RequestCancel()
        {
            if (cancellation == null) return;
            cancellation.Cancel();
            cancel.Enabled = false;
            status.Text = closeWhenFinished ? "Finishing safely before closing…" : "Cancelling safely…";
        }

        private async Task InstallPack()
        {
            if (pack == null) return;
            if (Updates.MinecraftRunning())
            {
                MessageBox.Show(this, "Close Minecraft and any other running Java games or programs before installing the pack.",
                    "Close running game", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (autoUpdate.Checked)
            {
                try { Updates.ValidateFeed(updateFeed.Text.Trim()); }
                catch (Exception failure)
                {
                    MessageBox.Show(this, failure.Message, "Update source required", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            }
            string destination;
            try
            {
                if (!Path.IsPathRooted(gamePath.Text)) throw new IOException("Choose an absolute game folder with Browse.");
                destination = Path.GetFullPath(gamePath.Text);
            }
            catch (Exception failure)
            {
                MessageBox.Show(this, failure.Message, "Invalid game folder", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (MessageBox.Show(this, "Install " + pack.Manifest.name + " into this game folder?\r\n\r\n" + destination +
                "\r\n\r\nMake sure this is the dedicated profile folder for the modpack." + (autoUpdate.Checked ?
                "\r\n\r\nA per-user background update task will also be enabled." : ""), "Confirm installation",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;

            var activePack = pack;
            string activeFeed = updateFeed.Text.Trim();
            bool enableUpdates = autoUpdate.Checked;
            cancellation = new CancellationTokenSource();
            choosePack.Enabled = chooseFolder.Enabled = profiles.Enabled = gamePath.Enabled = updateFeed.Enabled = autoUpdate.Enabled = saveUpdates.Enabled = false;
            install.Enabled = false;
            cancel.Enabled = true;
            bar.Maximum = activePack.Files.Count;
            bar.Value = 0;
            status.Text = "Preparing files…";
            var reporter = new Progress<InstallProgress>(update =>
            {
                if (cancellation == null || cancellation.IsCancellationRequested) return;
                bar.Value = Math.Max(bar.Value, Math.Min(update.Done, bar.Maximum));
                if (update.Done >= bar.Value) status.Text = update.Done + "/" + update.Total + "  " + update.Message;
                if (update.Message == "Installing files. Please wait…") cancel.Enabled = false;
            });
            try
            {
                var result = await Task.Run(() => Updates.RunForegroundInstall(activePack, destination, reporter, cancellation.Token, activeFeed, enableUpdates));
                bar.Value = bar.Maximum;
                status.Text = "Installation complete. Launch this profile with the required game and loader version.";
                string text = "Modpack installed.\r\n\r\nOpen your launcher and start the profile using:\r\n" + activePack.Requirements;
                if (result.Backup != null) text += "\r\n\r\nPrevious files were saved to:\r\n" + result.Backup;
                if (result.PreferenceError != null) text += "\r\n\r\nUpdate preferences could not be saved: " + result.PreferenceError;
                MessageBox.Show(this, text, "Installation complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (OperationCanceledException)
            {
                status.Text = "Installation cancelled.";
            }
            catch (Exception error)
            {
                var aggregate = error as AggregateException;
                if (aggregate != null) error = aggregate.Flatten().InnerExceptions.First();
                status.Text = "Installation failed. " + error.Message;
                MessageBox.Show(this, error.Message, "Installation failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                cancellation.Dispose();
                cancellation = null;
                choosePack.Enabled = chooseFolder.Enabled = profiles.Enabled = gamePath.Enabled = updateFeed.Enabled = autoUpdate.Enabled = saveUpdates.Enabled = true;
                cancel.Enabled = false;
                RefreshInstall();
                if (closeWhenFinished) Close();
            }
        }

        private static IEnumerable<ProfileFolder> FindProfiles()
        {
            var result = new List<ProfileFolder>();
            var app = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            AddProfile(result, "Official / shared .minecraft (verify the path)", Path.Combine(app, ".minecraft"));
            AddProfile(result, "Legacy Launcher game (verify the path)", Path.Combine(app, "LegacyLauncher", "game"));
            AddInstances(result, "Modrinth", Path.Combine(app, "ModrinthApp", "profiles"), false);
            AddInstances(result, "Modrinth", Path.Combine(app, "com.modrinth.theseus", "profiles"), false);
            AddInstances(result, "CurseForge", Path.Combine(home, "curseforge", "minecraft", "Instances"), false);
            AddInstances(result, "CurseForge", Path.Combine(documents, "Curse", "Minecraft", "Instances"), false);
            AddInstances(result, "Prism", Path.Combine(app, "PrismLauncher", "instances"), true);
            AddInstances(result, "MultiMC", Path.Combine(app, "MultiMC", "instances"), true);
            return result.GroupBy(item => item.Path, StringComparer.OrdinalIgnoreCase).Select(group => group.First());
        }

        private static void AddProfile(List<ProfileFolder> result, string label, string location)
        {
            if (Directory.Exists(location)) result.Add(new ProfileFolder { Name = label, Path = location });
        }

        private static void AddInstances(List<ProfileFolder> result, string launcher, string root, bool nestedGame)
        {
            if (!Directory.Exists(root)) return;
            try
            {
                foreach (var child in Directory.GetDirectories(root))
                {
                    string game = child;
                    if (nestedGame)
                    {
                        if (Directory.Exists(Path.Combine(child, ".minecraft"))) game = Path.Combine(child, ".minecraft");
                        else if (Directory.Exists(Path.Combine(child, "minecraft"))) game = Path.Combine(child, "minecraft");
                        else continue;
                    }
                    AddProfile(result, launcher + " — " + Path.GetFileName(child), game);
                }
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }
    }
}

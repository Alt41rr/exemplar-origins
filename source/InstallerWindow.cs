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
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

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

    internal sealed class InstallerWindow : Form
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

        private static GraphicsPath Rounded(RectangleF bounds, float radius)
        {
            float d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            var path = new GraphicsPath();
            path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
            path.AddArc(bounds.Right-d, bounds.Top, d, d, 270, 90);
            path.AddArc(bounds.Right-d, bounds.Bottom-d, d, d, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom-d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void RoundControl(Control control, int radius)
        {
            if (control.Width < 2 || control.Height < 2) return;
            using (var path = Rounded(new RectangleF(0, 0, control.Width, control.Height), radius))
            {
                var old = control.Region;
                control.Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }

        private sealed class GlassPanel : Panel
        {
            public GlassPanel() { DoubleBuffered = true; ResizeRedraw = true; }
            protected override void OnResize(EventArgs e) { base.OnResize(e); RoundControl(this, 16); }
            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if (Width < 2 || Height < 2) return;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = Rounded(new RectangleF(.5f, .5f, Width-1, Height-1), 16))
                using (var gloss = new LinearGradientBrush(ClientRectangle, Color.FromArgb(18, 255, 244, 222), Color.FromArgb(1, 255, 244, 222), 90f))
                using (var pen = new Pen(Color.FromArgb(88, 202, 182, 151)))
                { e.Graphics.FillPath(gloss, path); e.Graphics.DrawPath(pen, path); }
            }
        }

        private sealed class WizardButton : Button
        {
            private bool hover;
            public WizardButton() { DoubleBuffered = true; ResizeRedraw = true; }
            protected override void OnResize(EventArgs e) { base.OnResize(e); RoundControl(this, 12); }
            protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnPaint(PaintEventArgs e)
            {
                if (Width < 2 || Height < 2) return;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Color fill = Enabled ? BackColor : Card;
                using (var path = Rounded(new RectangleF(.5f,.5f,Width-1,Height-1),12))
                using (var brush = new LinearGradientBrush(ClientRectangle, ControlPaint.Light(fill, hover ? .2f : .07f), fill, 90f))
                using (var pen = new Pen(Enabled ? Color.FromArgb(160, Accent) : Border))
                { e.Graphics.FillPath(brush,path); e.Graphics.DrawPath(pen,path); }
                TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? ForeColor : Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle,-5,-5));
            }
        }
        private readonly Panel content = new Panel();
        private readonly TableLayoutPanel sidebar = new TableLayoutPanel();
        private readonly Label stepLabel = new Label();
        private readonly Label footerStatus = new Label();
        private readonly Button back = new WizardButton();
        private readonly Button primary = new WizardButton();
        private readonly Button openLog = new WizardButton();
        private readonly List<LauncherChoice> launchers = new List<LauncherChoice>();
        private Page page;
        private Pack pack;
        private LauncherChoice selectedLauncher;
        private GameProfile selectedProfile;
        private UpdateSettings preferences;
        private string feedUrl;
        private bool backgroundUpdates;
        private bool confirmedProfile;
        private bool initialized;
        private CancellationTokenSource operation;
        private bool allowCancel;
        private bool closeWhenFinished;
        private string notice;
        private string installError;
        private ForegroundInstallResult installResult;
        private ProgressBar progressBar;
        private Label progressStatus;
        private Label progressDetails;

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);

        public InstallerWindow()
        {
            Text = "Exemplar: Origins | Setup";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(900, 690);
            MinimumSize = new Size(805, 625);
            Font = new Font("Segoe UI", 10f);
            BackColor = Canvas;
            ForeColor = TextColor;
            AutoScaleMode = AutoScaleMode.Dpi;
            MaximizeBox = true;
            DoubleBuffered = true;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ExemplarIcon"))
                if (stream != null) using (var icon = new Icon(stream)) Icon = (Icon)icon.Clone();
            BuildShell();
            LoadPreferences();
            FindLocalPack();
            Render(Page.Welcome);
            FormClosing += delegate(object sender, FormClosingEventArgs args)
            {
                if (operation == null) return;
                args.Cancel = true;
                closeWhenFinished = true;
                RequestCancel();
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1, rounded = 2;
                DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
                DwmSetWindowAttribute(Handle, 33, ref rounded, sizeof(int));

                int caption = ColorTranslator.ToWin32(Side), ink = ColorTranslator.ToWin32(TextColor);
                DwmSetWindowAttribute(Handle, 35, ref caption, sizeof(int));
                DwmSetWindowAttribute(Handle, 36, ref ink, sizeof(int));
                GlassBackdrop.TryApply(this, 10);
            }
            catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
        }

        private void BuildShell()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Margin = Padding.Empty, Padding = Padding.Empty, BackColor = Canvas };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 69));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));

            var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(24, 0, 24, 0), Margin = Padding.Empty, BackColor = Side };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
            var brand = MakeLabel("Exemplar: Origins", 20, TextColor, true);
            brand.Padding = new Padding(0);


            brand.Dock = DockStyle.Fill;
            brand.TextAlign = ContentAlignment.MiddleLeft;
            var identity = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            identity.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 48));
            identity.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var emblem = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.CenterImage, Margin = Padding.Empty };
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ExemplarEmblem"))
                if (stream != null) using (var image = Image.FromStream(stream)) emblem.Image = new Bitmap(image, 36, 36);
            emblem.Disposed += delegate { if (emblem.Image != null) emblem.Image.Dispose(); };
            identity.Controls.Add(emblem, 0, 0);
            identity.Controls.Add(brand, 1, 0);
            header.Controls.Add(identity, 0, 0);
            stepLabel.Dock = DockStyle.Fill;
            stepLabel.ForeColor = Accent;
            stepLabel.TextAlign = ContentAlignment.MiddleRight;
            stepLabel.Font = new Font("Segoe UI Semibold", 11f);
            header.Controls.Add(stepLabel, 1, 0);
            root.Controls.Add(header, 0, 0);
            root.SetColumnSpan(header, 2);

            sidebar.Dock = DockStyle.Fill;
            sidebar.BackColor = Side;
            sidebar.Padding = new Padding(15, 24, 12, 20);
            sidebar.Margin = new Padding(0, 1, 0, 0);
            sidebar.ColumnCount = 1;
            root.Controls.Add(sidebar, 0, 1);
            content.Dock = DockStyle.Fill;
            content.Margin = Padding.Empty;
            content.Padding = new Padding(22, 18, 22, 10);
            content.BackColor = Canvas;
            root.Controls.Add(content, 1, 1);

            var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(22, 0, 22, 0), Margin = new Padding(0, 1, 0, 0), BackColor = Side };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 265));
            var footerLeft = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(0, 16, 0, 0) };
            ConfigureButton(openLog, "Update log", false);
            openLog.Width = 105;
            openLog.Height = 32;
            openLog.Margin = new Padding(0, 0, 12, 0);
            openLog.Click += delegate { ShowLog(); };
            footerLeft.Controls.Add(openLog);
            footerStatus.AutoSize = true;
            footerStatus.ForeColor = Muted;
            footerStatus.MaximumSize = new Size(430, 40);
            footerStatus.Margin = new Padding(0, 6, 0, 0);
            footerLeft.Controls.Add(footerStatus);
            footer.Controls.Add(footerLeft, 0, 0);
            var actions = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty, Padding = new Padding(0, 13, 0, 13) };
            ConfigureButton(primary, "Start setup", true);
            primary.Width = 154;
            primary.Height = 44;
            primary.Margin = new Padding(8, 0, 0, 0);
            primary.Click += async delegate { await Advance(); };
            ConfigureButton(back, "Back", false);
            back.Width = 90;
            back.Height = 44;
            back.Click += delegate { GoBack(); };
            actions.Controls.Add(primary);
            actions.Controls.Add(back);
            footer.Controls.Add(actions, 1, 0);
            root.Controls.Add(footer, 0, 2);
            root.SetColumnSpan(footer, 2);
            Controls.Add(root);
            AcceptButton = primary;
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
            var button = new WizardButton { Width = width, Height = 38, Margin = new Padding(0, 0, 10, 7) };
            ConfigureButton(button, caption, false);
            button.Click += handler;
            return button;
        }

        private TableLayoutPanel PageLayout(string title, string description)
        {
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, BackColor = Canvas, Padding = Padding.Empty, Margin = Padding.Empty };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var heading = MakeLabel(title, 23, TextColor, true);
            heading.Dock = DockStyle.Fill;
            layout.Controls.Add(heading, 0, 0);
            var subtitle = MakeLabel(description, 10.5f, Muted, false);
            subtitle.Dock = DockStyle.Fill;
            layout.Controls.Add(subtitle, 0, 1);
            content.Controls.Add(layout);
            return layout;
        }

        private static FlowLayoutPanel VerticalCards()
        {
            var list = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Margin = Padding.Empty, Padding = new Padding(0, 1, 4, 1), BackColor = Canvas };
            list.SizeChanged += delegate { ResizeCards(list); };
            return list;
        }

        private static void ResizeCards(FlowLayoutPanel list)
        {
            int width = Math.Max(200, list.ClientSize.Width - list.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 8);
            list.SuspendLayout();
            try
            {
                foreach (Control control in list.Controls) control.Width = width;
            }
            finally { list.ResumeLayout(true); }
            list.HorizontalScroll.Visible = false;
            list.HorizontalScroll.Enabled = false;
        }

        private void AddCard(FlowLayoutPanel list, Control card)
        {
            card.Margin = new Padding(0, 0, 0, 10);
            list.Controls.Add(card);
            ResizeCards(list);
        }

        private Panel SummaryCard(string title, string description, int height = 93, Color? valueColor = null)
        {
            var panel = new GlassPanel { BackColor = Card, Height = height, Padding = new Padding(15, 11, 15, 10), AccessibleName = title };
            var body = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Card, RowCount = 2, ColumnCount = 1, Margin = Padding.Empty };
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var label = MakeLabel(title, 10, Accent, true); label.Dock = DockStyle.Fill;
            var value = MakeLabel(description, 10.5f, valueColor ?? TextColor, false); value.Dock = DockStyle.Fill;
            body.Controls.Add(label, 0, 0); body.Controls.Add(value, 0, 1);
            panel.Controls.Add(body);
            return panel;
        }

        private RadioButton SelectionCard(string title, string detail, int height, bool enabled, bool selected)
        {
            var card = new RadioButton { Text = title + "\r\n" + detail, Appearance = Appearance.Button, AutoCheck = true,
                FlatStyle = FlatStyle.Flat, Height = height, TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(13, 4, 12, 4), BackColor = selected ? SelectedCard : Card,
                ForeColor = enabled ? TextColor : Muted, Enabled = enabled, Checked = selected,
                Font = new Font("Segoe UI", 10.5f), AccessibleName = title + ", " + detail, UseVisualStyleBackColor = false };
            card.SizeChanged += delegate { RoundControl(card, 14); };
            card.FlatAppearance.BorderSize = 1;
            card.FlatAppearance.BorderColor = selected ? Accent : Border;
            card.FlatAppearance.CheckedBackColor = SelectedCard;
            card.FlatAppearance.MouseOverBackColor = SelectedCard;
            card.CheckedChanged += delegate
            {
                card.FlatAppearance.BorderColor = card.Checked ? Accent : Border;
                card.BackColor = card.Checked ? SelectedCard : Card;
            };
            return card;
        }

        private static void ClearControls(Control parent)
        {
            while (parent.Controls.Count > 0)
            {
                var control = parent.Controls[0];
                parent.Controls.RemoveAt(0);
                control.Dispose();
            }
        }

        private void Render(Page next)
        {
            page = next;
            SuspendLayout();
            ClearControls(content);
            BuildSidebar();
            switch (page)
            {
                case Page.Welcome: ShowWelcome(); break;
                case Page.Launcher: ShowLaunchers(); break;
                case Page.Instance: ShowInstances(); break;
                case Page.Review: ShowReview(); break;
                case Page.Installing: ShowInstalling(); break;
                case Page.Complete: ShowComplete(); break;
            }
            RefreshActions();
            ResumeLayout(true);
        }

        private void BuildSidebar()
        {
            ClearControls(sidebar);
            sidebar.RowStyles.Clear();
            sidebar.RowCount = 6;
            sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
            for (int i = 0; i < 4; i++) sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 65));
            sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var heading = MakeLabel("SETUP STEPS", 9f, Muted, true); heading.Dock = DockStyle.Fill; sidebar.Controls.Add(heading, 0, 0);
            var names = new[] { "Choose launcher", "Select instance", "Review settings", "Install modpack" };
            int number = page == Page.Complete ? 5 : (int)page;
            for (int index = 0; index < names.Length; index++)
            {
                int step = index + 1;
                bool current = step == number;
                var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = current ? SelectedCard : Side, Margin = new Padding(0, 0, 0, 7), Padding = new Padding(3, 2, 5, 2) };
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 33)); row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                var marker = MakeLabel(step < number ? "✓" : step.ToString(), 12, step <= number ? Accent : Muted, true); marker.Dock = DockStyle.Fill; marker.TextAlign = ContentAlignment.MiddleCenter;
                var title = MakeLabel(names[index], 10, current ? TextColor : Muted, current); title.Dock = DockStyle.Fill; title.TextAlign = ContentAlignment.MiddleLeft;
                row.Controls.Add(marker, 0, 0); row.Controls.Add(title, 1, 0);
                sidebar.Controls.Add(row, 0, step);
            }
            stepLabel.Text = page == Page.Welcome ? "Setup assistant" : page == Page.Complete ? "All done" : "Step " + number + " of 4";
        }

        private void LoadPreferences()
        {
            try { preferences = Updates.Read(); }
            catch (Exception error)
            {
                preferences = new UpdateSettings { FeedUrl = "https://raw.githubusercontent.com/Alt41rr/exemplar-origins/main/exemplar-update.json" };
                notice = "Saved settings could not be read. " + error.GetBaseException().Message;
            }
            feedUrl = preferences.FeedUrl ?? "";
            backgroundUpdates = preferences.Enabled || (String.IsNullOrWhiteSpace(preferences.GameFolder) && !String.IsNullOrWhiteSpace(feedUrl));
        }

        private void FindLocalPack()
        {
            var candidates = new List<string>();
            if (File.Exists(preferences.PackPath)) candidates.Add(preferences.PackPath);
            try { candidates.AddRange(Directory.GetFiles(AppDomain.CurrentDomain.BaseDirectory, "*.mrpack")); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            foreach (var candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var available = Pack.Load(candidate);
                    if (!String.Equals(available.Manifest.name, "Exemplar: Origins", StringComparison.OrdinalIgnoreCase)) continue;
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

        private void ShowWelcome()
        {
            var layout = PageLayout("Your next adventure starts here", "Install the Exemplar modpack into the game profile you use to play. Setup guides you through each decision before installing anything.");
            var list = VerticalCards();
            AddCard(list, SummaryCard(pack == null ? "Modpack source" : "Selected modpack", PackSummary(), 100));
            AddCard(list, SummaryCard("Before you start", "Close Minecraft and its launcher. Create a dedicated profile using the required Minecraft and loader version, then keep your game folder easy to identify.", 110));
            AddCard(list, SummaryCard("Background updates", "You can opt in to automatic updates during setup. Installed files are verified against the official release.", 85));
            if (!String.IsNullOrWhiteSpace(notice)) AddCard(list, SummaryCard("Setup information", notice, 110, Warning));
            var actions = new FlowLayoutPanel { Height = 91, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, BackColor = Canvas, Padding = Padding.Empty };
            actions.Controls.Add(ActionButton("Select .mrpack", delegate { BrowsePack(); }, 145));
            actions.Controls.Add(ActionButton("Download latest", async delegate { await DownloadPack(false); }, 155));
            if (!String.IsNullOrWhiteSpace(preferences.GameFolder)) actions.Controls.Add(ActionButton("Manage updates", delegate { ManageUpdates(); }, 150));
            AddCard(list, actions);
            if (operation != null) foreach (Control control in actions.Controls) control.Enabled = false;
            layout.Controls.Add(list, 0, 2);
        }

        private void BrowsePack()
        {
            using (var dialog = new OpenFileDialog { Filter = "Modrinth modpacks (*.mrpack)|*.mrpack", CheckFileExists = true })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var chosen = Pack.Load(dialog.FileName);
                    if (!String.Equals(chosen.Manifest.name, "Exemplar: Origins", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("This installer expects an Exemplar: Origins release.");
                    pack = chosen;
                    confirmedProfile = false;
                    notice = null;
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
            if (closeWhenFinished) { Close(); return; }
            if (success && advanceAfter) EnterLaunchers(); else Render(Page.Welcome);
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

        private void ShowLaunchers()
        {
            var layout = PageLayout("Choose your launcher", "Select the launcher you normally use. Detected instances will be checked on the next step.");
            var list = VerticalCards();
            foreach (var launcher in launchers)
            {
                var choice = launcher;
                string availability = choice.Profiles.Count == 0 ? "Choose a game folder manually" : choice.Profiles.Count + (choice.Profiles.Count == 1 ? " profile detected" : " profiles detected");
                var card = SelectionCard(choice.Name, choice.Description + "  •  " + availability, 67, true, selectedLauncher == choice);
                card.CheckedChanged += delegate
                {
                    if (!card.Checked) return;
                    if (selectedLauncher != choice) { selectedProfile = null; confirmedProfile = false; }
                    selectedLauncher = choice;
                    RefreshActions();
                };
                AddCard(list, card);
            }
            layout.Controls.Add(list, 0, 2);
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

        private void ShowInstances()
        {
            var layout = PageLayout("Select your game instance", "Choose a dedicated profile that uses " + pack.Requirements + ". Profiles with different versions are unavailable.");
            var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty, BackColor = Canvas };
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            split.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            split.RowStyles.Add(new RowStyle(SizeType.Absolute, 49));
            var list = VerticalCards();
            var profiles = new List<GameProfile>(selectedLauncher.Profiles);
            if (selectedProfile != null && !profiles.Any(profile => SameProfile(profile, selectedProfile))) profiles.Insert(0, selectedProfile);
            if (profiles.Count == 0) AddCard(list, SummaryCard("No profiles detected", "Create a profile with the required game and loader versions in your launcher. Refresh this list or browse to its game folder.", 113));
            var confirm = new CheckBox { Text = "I have verified that this profile uses the required Minecraft and loader versions.", AutoSize = false, Dock = DockStyle.Fill, ForeColor = TextColor, BackColor = Canvas, Checked = confirmedProfile, Padding = new Padding(1, 3, 0, 2) };
            confirm.CheckedChanged += delegate { confirmedProfile = confirm.Checked; RefreshActions(); };
            foreach (var item in profiles)
            {
                var profile = item;
                string detail;
                var compatible = profile.Compatibility(pack, out detail);
                string title = String.IsNullOrWhiteSpace(profile.Name) ? profile.GameDirectory : profile.Name;
                if (compatible == ProfileCompatibility.Mismatch)
                {
                    var unavailable = SummaryCard(title + " — unavailable", profile.VersionDescription + "\r\n" + detail, 89, Warning);
                    unavailable.AccessibleName = title + ", unavailable profile, " + detail;
                    AddCard(list, unavailable);
                    continue;
                }
                var card = SelectionCard(title, profile.VersionDescription + "\r\n" + detail, 76, true, SameProfile(profile, selectedProfile));
                card.CheckedChanged += delegate
                {
                    if (!card.Checked) return;
                    if (!SameProfile(selectedProfile, profile)) { confirmedProfile = false; confirm.Checked = false; }
                    selectedProfile = profile;
                    confirm.Visible = NeedsConfirmation();
                    RefreshActions();
                };
                var tip = new ToolTip();
                tip.SetToolTip(card, profile.GameDirectory + "\r\n" + detail);
                card.Disposed += delegate { tip.Dispose(); };
                AddCard(list, card);
            }
            confirm.Visible = NeedsConfirmation();
            split.Controls.Add(list, 0, 0);
            split.Controls.Add(confirm, 0, 1);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 3, 0, 0), BackColor = Canvas };
            buttons.Controls.Add(ActionButton("Browse game folder", delegate { BrowseInstance(); }, 170));
            buttons.Controls.Add(ActionButton("Refresh", delegate { Discover(); if (selectedLauncher == null) Render(Page.Launcher); else Render(Page.Instance); }, 91));
            buttons.Controls.Add(ActionButton("Fabric setup help", delegate { OpenExternal("https://fabricmc.net/use/installer/"); }, 143));
            split.Controls.Add(buttons, 0, 2);
            layout.Controls.Add(split, 0, 2);
        }

        private bool NeedsConfirmation()
        {
            if (pack == null || selectedProfile == null) return false;
            string detail;
            return selectedProfile.Compatibility(pack, out detail) == ProfileCompatibility.Unverified || selectedProfile.SharedDirectory;
        }

        private void BrowseInstance()
        {
            using (var dialog = new FolderBrowserDialog { Description = "Select the game directory for the chosen launcher profile", ShowNewFolderButton = true })
            {
                if (selectedProfile != null && Directory.Exists(selectedProfile.GameDirectory)) dialog.SelectedPath = selectedProfile.GameDirectory;
                else if (Directory.Exists(preferences.GameFolder)) dialog.SelectedPath = preferences.GameFolder;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string path = Path.GetFullPath(dialog.SelectedPath);
                selectedProfile = ResolveBrowsedProfile(path);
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

        private void ShowReview()
        {
            var layout = PageLayout("Review your installation", "Confirm the destination and choose whether Exemplar should keep this profile updated automatically.");
            var list = VerticalCards();
            AddCard(list, SummaryCard("MODPACK", PackSummary() + " · About " + (pack.DownloadSize / 1048576.0).ToString("0") + " MB downloaded when required", 108));
            AddCard(list, SummaryCard("GAME DIRECTORY", selectedLauncher.Name + "  ·  " + selectedProfile.Name + "\r\n" + selectedProfile.GameDirectory, 120));
            var updatesPanel = new GlassPanel { BackColor = Card, Height = 109, Padding = new Padding(13, 8, 13, 8) };
            var updateLayout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Margin = Padding.Empty };
            updateLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
            updateLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            updateLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var enabled = new CheckBox { Text = "Install automatic background updates", Checked = backgroundUpdates, Dock = DockStyle.Fill, AutoSize = false, ForeColor = TextColor, BackColor = Card, Font = new Font("Segoe UI Semibold", 10.5f) };
            enabled.CheckedChanged += delegate { backgroundUpdates = enabled.Checked; };
            var explaining = MakeLabel("Checks every five minutes and installs new releases when Minecraft is closed. You can disable updates later from setup.", 10, Muted, false); explaining.Dock = DockStyle.Fill;
            var sourceLink = new LinkLabel { Text = "Change update source", Dock = DockStyle.Fill, LinkColor = Accent, ActiveLinkColor = TextColor, VisitedLinkColor = Accent, AutoSize = false };
            sourceLink.Click += delegate { EditSource(); };
            updateLayout.Controls.Add(enabled, 0, 0); updateLayout.Controls.Add(explaining, 0, 1); updateLayout.Controls.Add(sourceLink, 0, 2);
            updatesPanel.Controls.Add(updateLayout);
            AddCard(list, updatesPanel);
            AddCard(list, SummaryCard("Before installing", "Close Minecraft and your launcher. The installer verifies downloads and backs up replaced files.", 87));
            if (!String.IsNullOrWhiteSpace(notice)) AddCard(list, SummaryCard("Setup information", notice, 92, Warning));
            layout.Controls.Add(list, 0, 2);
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
                dialog.ShowDialog(this);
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
                if (dialog.ShowDialog(this) == DialogResult.OK) { notice = preferences.Enabled ? "Background updates are enabled." : "Background updates are disabled."; Render(Page.Welcome); }
            }
        }

        private void ShowInstalling()
        {
            var layout = PageLayout(installError == null ? "Installing Exemplar" : "Installation stopped", installError == null ? "The installer downloads and verifies the selected modpack before changing your game profile." : "Review the problem below, then retry or return to your settings.");
            var list = VerticalCards();
            AddCard(list, SummaryCard("Selected profile", selectedProfile.Name + "\r\n" + selectedProfile.GameDirectory, 110));
            var panel = new GlassPanel { Height = 155, BackColor = Card, Padding = new Padding(14, 8, 14, 8) };
            var rows = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Margin = Padding.Empty };
            rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 37)); rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 23)); rows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            progressStatus = MakeLabel(installError == null ? "Preparing files…" : "Installation failed", 15, installError == null ? Accent : Warning, true); progressStatus.Dock = DockStyle.Fill;
            progressBar = new ProgressBar { Dock = DockStyle.Fill, Maximum = Math.Max(1, pack.Files.Count), Minimum = 0, Style = ProgressBarStyle.Continuous, AccessibleName = "Modpack installation progress" };
            progressDetails = MakeLabel(installError ?? "Please keep this window open during setup.", 10, TextColor, false); progressDetails.Dock = DockStyle.Fill; progressDetails.Padding = new Padding(0, 7, 0, 0);
            rows.Controls.Add(progressStatus, 0, 0); rows.Controls.Add(progressBar, 0, 1); rows.Controls.Add(progressDetails, 0, 2); panel.Controls.Add(rows);
            AddCard(list, panel);
            layout.Controls.Add(list, 0, 2);
        }

        private async Task Install()
        {
            if (!ProfileReady() || operation != null) return;
            if (Updates.MinecraftRunning()) { notice = "Close Minecraft and any running Java games before installing the pack."; Render(Page.Review); return; }
            try { if (backgroundUpdates) Updates.ValidateFeed(feedUrl); }
            catch (Exception error) { notice = error.Message; Render(Page.Review); return; }
            notice = null;
            installError = null;
            installResult = null;
            operation = new CancellationTokenSource();
            allowCancel = true;
            var activePack = pack;
            var destination = selectedProfile.GameDirectory;
            var token = operation.Token;
            string activeFeed = feedUrl;
            bool enable = backgroundUpdates;
            Render(Page.Installing);
            var reporter = new Progress<InstallProgress>(update =>
            {
                if (operation == null || page != Page.Installing || progressBar == null || progressBar.IsDisposed || token.IsCancellationRequested) return;
                int previous = progressBar.Value;
                progressBar.Value = Math.Max(previous, Math.Min(progressBar.Maximum, update.Done));
                progressStatus.Text = progressBar.Value + " / " + Math.Max(update.Total, progressBar.Maximum) + " files verified";
                if (update.Done >= previous) progressDetails.Text = update.Message;
                if (update.Message == "Installing files. Please wait…") { progressStatus.Text = "Installing verified files"; allowCancel = false; RefreshActions(); }
            });
            bool cancelled = false;
            try { installResult = await Task.Run(() => Updates.RunForegroundInstall(activePack, destination, reporter, token, activeFeed, enable)); }
            catch (OperationCanceledException) { cancelled = true; notice = "Installation cancelled safely."; }
            catch (Exception error)
            {
                var aggregate = error as AggregateException;
                if (aggregate != null) error = aggregate.Flatten().InnerExceptions.First();
                installError = error.GetBaseException().Message;
            }
            finally { operation.Dispose(); operation = null; allowCancel = false; }
            if (closeWhenFinished) { Close(); return; }
            if (cancelled) Render(Page.Review);
            else if (installError != null) Render(Page.Installing);
            else
            {
                try { preferences = Updates.Read(); } catch { }
                Render(Page.Complete);
            }
        }

        private void ShowComplete()
        {
            var layout = PageLayout("You’re ready to play", "Exemplar is installed. Reopen your launcher, select the configured profile, then start Minecraft.");
            var list = VerticalCards();
            AddCard(list, SummaryCard("Installation complete", pack.Manifest.name + " " + pack.Manifest.versionId + "\r\n" + pack.Requirements, 100));
            AddCard(list, SummaryCard("Launch this profile", selectedLauncher.Name + "  ·  " + selectedProfile.Name + "\r\n" + selectedProfile.GameDirectory, 117));
            if (installResult != null && installResult.PreferenceError != null) AddCard(list, SummaryCard("Update setup needs attention", installResult.PreferenceError, 102, Warning));
            else AddCard(list, SummaryCard("Background updates", backgroundUpdates ? "Enabled. Exemplar checks for new versions while Minecraft is closed." : "Disabled. Open this installer whenever you want to update your modpack.", 86));
            if (installResult != null && installResult.Backup != null) AddCard(list, SummaryCard("Backup created", installResult.Backup, 85));
            var actions = new FlowLayoutPanel { Height = 48, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Canvas };
            actions.Controls.Add(ActionButton("Open game folder", delegate { OpenExternal(selectedProfile.GameDirectory); }, 160));
            AddCard(list, actions);
            layout.Controls.Add(list, 0, 2);
        }

        private void RefreshActions()
        {
            back.Visible = page != Page.Welcome && page != Page.Complete;
            back.Enabled = operation == null;
            primary.Enabled = true;
            if (operation != null)
            {
                primary.Text = allowCancel ? "Cancel" : "Please wait…";
                primary.Enabled = allowCancel;
                back.Enabled = false;
            }
            else
            {
                switch (page)
                {
                    case Page.Welcome: primary.Text = pack == null ? "Download & start" : "Start setup"; break;
                    case Page.Launcher: primary.Text = "Next"; primary.Enabled = selectedLauncher != null; break;
                    case Page.Instance: primary.Text = "Next"; primary.Enabled = ProfileReady(); break;
                    case Page.Review: primary.Text = "Install modpack"; primary.Enabled = ProfileReady(); break;
                    case Page.Installing: primary.Text = "Retry"; break;
                    case Page.Complete: primary.Text = "Finish"; break;
                }
            }
            primary.BackColor = primary.Enabled ? Accent : Border;
            primary.ForeColor = primary.Enabled ? AccentInk : Muted;
            footerStatus.Text = pack == null ? "No local modpack selected" : "Exemplar " + pack.Manifest.versionId;
            openLog.Enabled = File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExemplarOriginsInstaller", "updates.log"));
        }

        private async Task Advance()
        {
            if (operation != null) { RequestCancel(); return; }
            switch (page)
            {
                case Page.Welcome: if (pack == null) await DownloadPack(true); else EnterLaunchers(); break;
                case Page.Launcher: if (selectedLauncher != null) Render(Page.Instance); break;
                case Page.Instance: if (ProfileReady()) Render(Page.Review); break;
                case Page.Review: case Page.Installing: await Install(); break;
                case Page.Complete: Close(); break;
            }
        }

        private void GoBack()
        {
            if (operation != null) return;
            if (page == Page.Launcher) Render(Page.Welcome);
            else if (page == Page.Instance) Render(Page.Launcher);
            else if (page == Page.Review) Render(Page.Instance);
            else if (page == Page.Installing) Render(Page.Review);
        }

        private void RequestCancel()
        {
            if (operation == null || !allowCancel) return;
            operation.Cancel();
            allowCancel = false;
            if (page == Page.Installing && progressDetails != null && !progressDetails.IsDisposed) progressDetails.Text = "Cancelling safely…";
            if (page == Page.Welcome) { notice = "Cancelling download…"; Render(Page.Welcome); }
            RefreshActions();
        }

        private void ShowLog()
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExemplarOriginsInstaller", "updates.log");
            if (File.Exists(path)) OpenExternal(path);
            else MessageBox.Show(this, "Exemplar has no background update log yet.", "Update log", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void OpenExternal(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception error) { MessageBox.Show(this, error.Message, "Could not open", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        }
    }
}

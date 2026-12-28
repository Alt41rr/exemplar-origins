using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

namespace OriginsPackInstaller
{
    internal sealed partial class InstallerWindow
    {
        public readonly Window View;
        private readonly StackPanel host;
        private readonly Button nextButton, backButton;
        private ProgressBar progressBar;
        private TextBlock progressStatus, progressDetails;
        private sealed class DialogHandle : Forms.IWin32Window { public IntPtr Handle { get; set; } }
        private DialogHandle DialogOwner { get { return new DialogHandle { Handle = new WindowInteropHelper(View).Handle }; } }
        private T Get<T>(string name) where T : class { return (T)View.FindName(name); }

        public InstallerWindow()
        {
            var assembly = Assembly.GetExecutingAssembly();
            using (var stream = assembly.GetManifestResourceStream("GlassView")) View = (Window)XamlReader.Load(stream);
            host = Get<StackPanel>("ContentHost");
            nextButton = Get<Button>("NextButton");
            backButton = Get<Button>("BackButton");
            using (var stream = assembly.GetManifestResourceStream("ExemplarEmblem"))
            {
                var icon = new BitmapImage();
                icon.BeginInit(); icon.CacheOption = BitmapCacheOption.OnLoad; icon.StreamSource = stream; icon.EndInit();
                icon.Freeze(); View.Icon = icon; var emblem = Get<Image>("BrandIcon"); emblem.Source = icon; emblem.Clip = new EllipseGeometry(new System.Windows.Point(emblem.Width / 2, emblem.Height / 2), emblem.Width / 2, emblem.Height / 2);
            }
            nextButton.Click += async delegate { await Advance(); };
            backButton.Click += delegate { GoBack(); };
            Get<Button>("CloseButton").Click += delegate { View.Close(); };
            Get<Button>("MinimizeButton").Click += delegate { View.WindowState = System.Windows.WindowState.Minimized; };

            View.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (operation != null) { e.Cancel = true; closeWhenFinished = true; RequestCancel(); }
            };
            LoadPreferences(); FindLocalPack(); QuickPick(); Render(Page.Welcome);
        }
        private TextBlock LabelText(string text, string style)
        { return new TextBlock { Text = text, Style = (Style)View.FindResource(style) }; }
        private void PanelText(string title, string text)
        {
            var body = new StackPanel();
            body.Children.Add(LabelText(title, "CardTitle"));
            body.Children.Add(LabelText(text, "BodyText"));
            host.Children.Add(new Border { Style = (Style)View.FindResource("GlassCard"), Child = body });
        }
        private Button Command(string label, Action run)
        {
            var b = new Button { Content = label, Margin = new Thickness(0,0,8,8) };
            b.Click += delegate { run(); }; return b;
        }
        private void Commands(params Button[] buttons)
        {
            var row = new WrapPanel();
            foreach (var button in buttons) row.Children.Add(button);
            host.Children.Add(row);
        }
        private void Pick(string title, string detail, bool selected, Action choose)
        {
            var body = new StackPanel();
            body.Children.Add(LabelText(title, "CardTitle")); body.Children.Add(LabelText(detail,"BodyText"));
            var button = Command(title, choose);
            button.Content = body; button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Padding = new Thickness(22,13,22,13);
            if (selected) button.BorderBrush = Brushes.Wheat;
            host.Children.Add(button);
        }
        private void OldModsPanel()
        {
            try
            {
                var old = Installer.OldMods(lite ? pack.ForLite() : pack, selectedProfile.GameDirectory);
                if (old.Count == 0) return;
                string names = String.Join(", ", old.Take(5).Select(file => file.Substring(5))) + (old.Count > 5 ? " and " + (old.Count - 5) + " more" : "");
                PanelText("Old mods to remove: " + old.Count, "This profile has mods that are not in the new pack. They will be " + (Installer.DeletesOldMods(selectedProfile.GameDirectory) ? "deleted: " : "moved to a backup folder in the profile: ") + names +
                    "." + (selectedProfile.SharedDirectory ? "\nThis game folder is shared with other profiles, so they lose these mods too." : "") +
                    "\nWorlds, screenshots and the server list stay.");
            }
            catch (IOException error) { PanelText("Old mods", "The mods folder could not be checked: " + error.Message); }
            catch (UnauthorizedAccessException error) { PanelText("Old mods", "The mods folder could not be checked: " + error.Message); }
        }
        private void Toggle(string title, bool initial, Action<bool> changed)
        {
            var check = new CheckBox { Content = title, IsChecked = initial };
            check.Checked += delegate { changed(true); RefreshActions(); };
            check.Unchecked += delegate { changed(false); RefreshActions(); }; host.Children.Add(check);
        }
        private void Render(Page value)
        {
            bool moved = page != value; page = value; host.Children.Clear();
            string[] titles = { "Install Exemplar: Origins", "Choose your launcher", "Select your game profile", "Review your installation", "Installing Exemplar", "Ready to play" };
            string[] subtitles = { "Close Minecraft and your launcher, then press Install.", "Select the launcher you use for Minecraft.", "Choose a profile with the required game and loader versions.", "Check the destination and update preferences.", "Files are verified before installation.", "Reopen your launcher and select the profile below." };
            Get<TextBlock>("PageTitle").Text = titles[(int)page]; Get<TextBlock>("PageSubtitle").Text = subtitles[(int)page];
            Get<TextBlock>("StepText").Text = page == Page.Welcome ? "" : page == Page.Complete ? "COMPLETE" : "STEP " + (int)page + " OF 4";
            var steps = new[] {"StepOne","StepTwo","StepThree","StepFour"};
            ((FrameworkElement)((FrameworkElement)Get<TextBlock>("StepOne").Parent).Parent).Visibility = page == Page.Welcome ? Visibility.Hidden : Visibility.Visible;
            for (int i=0;i<4;i++) Get<TextBlock>(steps[i]).Opacity = i+1 == (int)page ? 1 : .65;
            if (page == Page.Welcome)
            {
                bool ready = ProfileReady();
                if (ready)
                {
                    PanelText("Installs into: " + selectedLauncher.Name, selectedProfile.Name + "\n" + selectedProfile.GameDirectory);
                    OldModsPanel();
                }
                else PanelText(pack == null ? "Press Download" : "One question first", pack == null ? "The newest pack is downloaded and checked for you." : "Your launcher was not found by itself. Press Continue and choose it.");
                string memory = pcMemoryGb > 0 ? " This PC has " + pcMemoryGb + " GB." : "";
                Pick((lite ? "" : "✓ ") + "Full version", "Best with 16 GB of memory or more." + memory, !lite, delegate { lite = false; Render(page); });
                Pick((lite ? "✓ " : "") + "Lite version", "For PCs with 8 GB of memory, or if the game is slow.", lite, delegate { lite = true; Render(page); });
                var more = new[] { ready ? Command("Use another launcher", EnterLaunchers) : null, Command("Choose pack file", BrowsePack),
                    pack == null ? null : Command("Download newest pack", async delegate { await DownloadPack(false); }),
                    String.IsNullOrEmpty(preferences.GameFolder) ? null : Command("Updates", ManageUpdates) };
                Commands(more.Where(button => button != null).ToArray());
            }
            if (page == Page.Launcher) foreach(var entry in launchers)
            {
                var choice = entry;
                Pick(choice.Name, choice.Profiles.Count == 0 ? "Choose the game folder manually" : choice.Profiles.Count + " profiles detected", selectedLauncher == choice,
                    delegate { if(selectedLauncher != choice){ selectedProfile=null; confirmedProfile=false; automaticLegacyFabric=false; } selectedLauncher=choice; Render(page); });
            }
            if (page == Page.Instance)
            {
                bool canAuto = selectedLauncher.Key == "legacy" && LegacySetup.Supports(pack);
                if (canAuto) Pick("Set up " + LegacySetup.LoaderName(pack) + " automatically", "Adds a version named " + LegacySetup.VersionName(pack) + " and selects it for you", automaticLegacyFabric,
                    delegate { if (!automaticLegacyFabric) SetupLegacyFabric(); });
                if (canAuto)
                {
                    PanelText("Legacy Launcher location", (String.IsNullOrEmpty(legacyLauncherPath) ? "Launcher executable not selected (optional)." : legacyLauncherPath) +
                        "\nGame folder: " + (automaticLegacyFabric ? legacyRoot : LegacyDefaultRoot()) +
                        "\nChoose the game data folder used by Legacy Launcher. It normally contains versions and libraries.");
                    Commands(Command("Choose launcher EXE…", BrowseLegacyLauncher), Command("Choose game folder…", BrowseLegacyRoot));
                }
                var list = selectedLauncher.Profiles.ToList();
                if (!automaticLegacyFabric && selectedProfile != null && !list.Contains(selectedProfile)) list.Insert(0,selectedProfile);
                if(list.Count == 0 && !canAuto) PanelText("No profiles found",pack.Requirements + ". Create a matching profile and refresh, or browse to its folder.");
                foreach(var entry in list)
                {
                    var profile = entry; string detail;
                    if(profile.Compatibility(pack,out detail) == ProfileCompatibility.Mismatch) PanelText(profile.Name + " · unavailable",detail);
                    else Pick(profile.Name,profile.VersionDescription + " · " + detail, SameProfile(profile,selectedProfile),
                        delegate { if (!SameProfile(profile,selectedProfile)) confirmedProfile=false; automaticLegacyFabric=false; selectedProfile=profile; Render(page); });
                }
                if(NeedsConfirmation()) Toggle("I verified this profile uses " + pack.Requirements,confirmedProfile,x => confirmedProfile=x);
                Commands(Command("Browse game folder", BrowseInstance), Command("Refresh", delegate { automaticLegacyFabric=false; Discover(); Render(page); }));
            }
            if (page == Page.Review)
            {
                string pc = pcMemoryGb > 0 ? " This PC has " + pcMemoryGb + " GB." : "";
                Pick((lite ? "" : "✓ ") + "Full version", "Everything in the pack. Best with 16 GB of memory or more." + pc, !lite, delegate { lite = false; Render(page); });
                Pick((lite ? "✓ " : "") + "Lite version", "For PCs with 8 GB of memory. The same game and server, without Distant Horizons, shaders and extra effects." + pc, lite, delegate { lite = true; Render(page); });
                PanelText("Modpack",PackSummary()); PanelText(selectedProfile.Name,selectedProfile.GameDirectory);
                OldModsPanel();
                if (automaticLegacyFabric) PanelText(LegacySetup.LoaderName(pack) + " setup", "The installer will download " + LegacySetup.LoaderName(pack) + ", add a version named " + LegacySetup.VersionName(pack) + " to Legacy Launcher and select it. Keep the launcher closed.");
                Toggle("Keep this profile updated in the background",backgroundUpdates,x => backgroundUpdates=x);
                Commands(Command("Change update source",EditSource));
            }
            if(page == Page.Installing)
            {
                PanelText(selectedProfile.Name,selectedProfile.GameDirectory);
                progressStatus = LabelText(installError == null ? "Preparing files…" : "Installation stopped","CardTitle");
                progressDetails = LabelText(installError ?? "", "BodyText");
                progressBar = new ProgressBar { Maximum=Math.Max(1,(lite ? pack.ForLite() : pack).Files.Count), Height=8, Margin=new Thickness(0,10,0,12) };
                host.Children.Add(progressStatus);host.Children.Add(progressBar);host.Children.Add(progressDetails);
            }
            if(page == Page.Complete)
            {
                PanelText(selectedProfile.Name,selectedProfile.GameDirectory);
                if (automaticLegacyFabric) PanelText("Next step", legacySelectError == null ? "Open Legacy Launcher. " + LegacySetup.VersionName(pack) + " is already selected, so just start the game."
                    : "Open Legacy Launcher and choose " + LegacySetup.VersionName(pack) + " from the version list. It could not be selected for you: " + legacySelectError);
                if (lite) PanelText("Lite version", (liteError == null ? "Video settings are set for speed. You can change them in the game. " : "The video settings could not be changed: " + liteError + " ") +
                    (automaticLegacyFabric && legacySelectError == null ? "Minecraft uses up to 4 GB of memory." : "Set Minecraft's memory to 4 GB (4096 MB) in your launcher."));
                PanelText("Background updates",installResult.PreferenceError ?? (backgroundUpdates ? "Enabled" : "Disabled"));
                if(installResult.Backup != null) PanelText("Backup saved", "Replaced files are here. You can delete this folder when the game works:\n" + installResult.Backup);
                Commands(Command("Open game folder",delegate { OpenExternal(selectedProfile.GameDirectory); }));
            }
            if(!String.IsNullOrWhiteSpace(notice)) PanelText("Setup information",notice);
            host.IsEnabled = operation == null;
            var scroll = GUIScrollParent(host); if(moved && scroll != null) scroll.ScrollToTop();
            RefreshActions();
        }
        private static ScrollViewer GUIScrollParent(DependencyObject element)
        {
            while(element != null && !(element is ScrollViewer)) element = VisualTreeHelper.GetParent(element);
            return element as ScrollViewer;
        }
        private void RefreshActions()
        {
            backButton.Visibility = page == Page.Welcome || page == Page.Complete ? Visibility.Collapsed : Visibility.Visible;
            backButton.IsEnabled = operation == null;
            string[] actions = {pack == null ? "Download" : ProfileReady() ? "Install" : "Continue","Continue","Continue","Install modpack","Retry","Finish"};
            nextButton.Content = operation == null ? actions[(int)page] : allowCancel ? "Cancel" : "Please wait…";
            nextButton.IsEnabled = operation != null ? allowCancel : page == Page.Launcher ? selectedLauncher != null : page == Page.Instance || page == Page.Review ? ProfileReady() : true;
            Get<TextBlock>("FooterStatus").Text = pack == null ? "Exemplar: Origins" : "Exemplar: Origins  /  " + pack.Manifest.versionId;
        }
    }
}

// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GrasscutterTools.Forms;
using GrasscutterTools.Pages;
using GrasscutterTools.Properties;
using GrasscutterTools.Servers;
using GrasscutterTools.Utils;
using Strings = GrasscutterTools.Properties.Resources;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench : UserControl
    {
        private readonly FormMain form;
        private BasePage current;
        private readonly DispatcherTimer status = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private bool? online;
        private ConnectionCenter connections;
        internal bool OnConnectionPage => current is PageOpenCommand || SignIn.Visibility == Visibility.Visible;

        private static string T(string key) => Localization.LocalizationService.WorkbenchText(key);
        private static SolidColorBrush Paint(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        private static Visibility VisibleIf(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

        internal Workbench(FormMain form)
        {
            this.form = form;
            Language = System.Windows.Markup.XmlLanguage.GetLanguage(Localization.LocalizationService.Language.IetfLanguageTag);
            InitializeComponent();
            SetupJournal();
            ReviewAfterConnect.Click += (_, _) => DismissSignIn();
            KeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape || !SignIn.IsVisible) return;
                GoBack();
                e.Handled = true;
            };
            ApplyTheme();
            if (!string.IsNullOrEmpty(Settings.Default.CoverPath)) LoadCover(Settings.Default.CoverPath);
            Version.Text = "✦   GRASSCUTTER  /  v" + Common.AppVersion.ToString(3);
            Welcome.Text = T("Welcome");
            if (Welcome.Text.Length > 25) Welcome.FontSize = 23;
            ToolsTitle.Text = T("Editors");
            FindText.Text = UiText.Settings.FindItemsCharactersPlacesOrTools;
            Guide.Content = WithIcon("\uE897", UiText.Settings.QuickStart);
            Guide.Click += (_, _) => ShowGuide();
            Find.ToolTip = FindText.Text;
            Find.Click += (_, _) => Search();
            Classic.Click += (_, _) => form.ChangeLayout(false);
            InitializeLocalCard();
            Connection.Click += (_, _) =>
            {
                if (OnConnectionPage && connections?.InTool == true) connections.CloseTool();
                else form.NavigateTo<PageOpenCommand>();
            };
            ShowUpdate();
            Update.Click += (_, _) => form.Home.ViewUpdate();
            LanguageButton.Content = WithIcon("\uE774", MultiLanguage.LanguageNames[Localization.LocalizationService.SelectedIndex]);
            LanguageButton.Click += (_, _) => ChooseLanguage(LanguageButton);
            Theme.Click += (_, _) => SetTheme(night ? "Light" : "Dark");

            WireCommands();
            WireCatalog();
            BuildTools();
            ToolShelf.Expanded += (_, _) => Dispatcher.InvokeAsync(() =>
            {
                if (ToolShelf.IsVisible && ToolShelf.IsExpanded) ToolShelf.BringIntoView();
            }, DispatcherPriority.Loaded);
            Dashboard.SizeChanged += (_, _) =>
            {
                Find.Width = Math.Min(405, Math.Max(200, Dashboard.ActualWidth - 90));
                ArrangeLaunchers();
                Editors.Columns = Dashboard.ActualWidth < 740 ? 2 : 3;
            };

            status.Tick += (_, _) => RefreshStatus();
            RefreshStatus();
            status.Start();
            // Wait for the first interactive frame. An immediate visit still initializes
            // synchronously, while ordinary visits reuse the entries and background index.
            Dispatcher.InvokeAsync(() =>
            {
                if (IsLoaded && status.IsEnabled) PrepareCatalog();
            }, DispatcherPriority.ApplicationIdle);
            Unloaded += (_, _) => Stop();
        }

        internal void Stop()
        {
            status.Stop();
            form.TripChanged -= UpdateRecentTrips;
            CancelSearchIndex();
            CancelLocalCard();
            connections?.Dispose();
            loadoutPicker?.Dispose();
            loadoutEditor?.Dispose();
            studio?.Dispose();
            editor?.Dispose();
        }

        private static void LabelIcon(Button button, string key)
        {
            button.ToolTip = T(key);
            AutomationProperties.SetName(button, T(key));
        }

        private bool night;
        private static string ThemeMode => Settings.Default.ThemeMode switch
        {
            "Light" => "Light",
            "Dark" => "Dark",
            _ => "System"
        };

        private static bool SystemUsesDarkTheme()
        {
            try
            {
                const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
                return Microsoft.Win32.Registry.GetValue(key, "AppsUseLightTheme", 1) is 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                return false;
            }
        }

        internal void RefreshSystemTheme()
        {
            if (ThemeMode != "System") return;
            var dark = SystemUsesDarkTheme();
            if (night != dark) RenderTheme(dark);
        }

        private void SetTheme(string mode)
        {
            Settings.Default.ThemeMode = mode;
            ApplyTheme();
            PreferencesChanged?.Invoke();
        }

        private void ApplyTheme() => RenderTheme(ThemeMode switch
        {
            "Dark" => true,
            "Light" => false,
            _ => SystemUsesDarkTheme()
        });

        private void RenderTheme(bool dark)
        {
            night = dark;
            Theme.ToolTip = T("Theme") + "  ·  " + T("Theme" + ThemeMode);
            AutomationProperties.SetName(Theme, (string)Theme.ToolTip);
            ApplyPalette(night);
            Theme.Content = night ? "\uE706" : "\uE708";
        }

        private bool LoadCover(string path)
        {
            if (!string.IsNullOrEmpty(path))
            {
                try
                {
                    using var stream = File.OpenRead(path);
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.DecodePixelWidth = 2048;
                    image.StreamSource = stream;
                    image.EndInit();
                    Cover.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
                    return true;
                }
                catch (Exception ex)
                {
                    Logger.W(nameof(Workbench), "Cover image unavailable", ex);
                    Notify(T("Image") + " · " + ex.Message);
                    Cover.Background ??= SceneBrush(Scene);
                    return false;
                }
            }
            Cover.Background = SceneBrush(Scene);
            return true;
        }

        static Workbench()
        {
            // WPF creates private ContextMenu subclasses for editing and scrolling. Resolve the
            // style from the opening control so those menus keep their original command targets.
            EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent,
                new RoutedEventHandler(OnMenuOpened), true);
        }

        private static void OnMenuOpened(object sender, RoutedEventArgs e)
        {
            var menu = (ContextMenu)sender;
            if (menu.PlacementTarget is not FrameworkElement target ||
                target.TryFindResource(typeof(ContextMenu)) is not Style style ||
                style.Resources[typeof(MenuItem)] is not Style entryStyle) return;
            if (menu.Style != style) menu.Style = style;
            // Implicit styles only match the exact type. Keep the original derived items,
            // command targets and CanExecute checks supplied by WPF.
            foreach (var item in menu.Items.OfType<MenuItem>())
            {
                if (item.GetType() == typeof(MenuItem)) continue;
                item.Style = entryStyle;
                if (item.Command == ApplicationCommands.Cut) item.Header = UiText.Common.Cut;
                else if (item.Command == ApplicationCommands.Copy) item.Header = UiText.Common.Copy;
                else if (item.Command == ApplicationCommands.Paste) item.Header = UiText.Common.Paste;
            }
            menu.ApplyTemplate();
            Motion.Enter(Motion.Part(menu, "MenuBody"), -4);
        }

        private void Menu(Button anchor, string[] labels, Action<int> select, int selected)
        {
            var menu = new ContextMenu();
            menu.PlacementTarget = anchor;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                var item = new MenuItem { Header = labels[i], IsChecked = i == selected };
                item.Click += (_, _) => select(index);
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }

        // Local command bindings must leave text entry, IME and the editor's
        // own keyboard shortcuts alone, including a popup's search field.
        internal bool EditingInput => Keyboard.FocusedElement is
            System.Windows.Controls.Primitives.TextBoxBase or PasswordBox or ComboBox { IsEditable: true };

        private void WireCommands()
        {
            // ElementHost can deliver keyboard input to WPF before WinForms KeyPreview.
            PreviewKeyDown += (_, e) =>
            {
                if (e.OriginalSource is TextBox input && input.Tag != null && input.Tag == editor?.Capture) return;
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.ImeProcessed || key == Key.DeadCharProcessed) return;
                var code = (System.Windows.Forms.Keys)KeyInterop.VirtualKeyFromKey(key);
                e.Handled = form.HandleShortcut(code | System.Windows.Forms.Control.ModifierKeys, e.IsRepeat);
            };
            DockBar.Initialize(form);
            SizeChanged += (_, e) =>
            {
                if (e.HeightChanged) DockBar.FitDrawer(e.NewSize.Height);
            };
            DockBar.FitDrawer(ActualHeight);
            DockBar.Auto.Click += (_, _) => PreferencesChanged?.Invoke();
        }

        internal void SyncCommand(string text) => DockBar.SyncCommand(text);
        internal void Notify(string message) => DockBar.Notify(message);

        private OperationSession? displayedSession;
        private ServerFamily displayedFamily;
        private ShenFeatures displayedFeatures;
        private ShenCatalog displayedCatalog;

        private void RefreshStatus()
        {
            connections?.CheckExpiry();
            bool connected = connections?.Connected ?? (Common.OC?.CanInvoke == true);
            DockBar.SetConnection(CurrentSession != null);
            var session = form.CaptureOperationSession();
            bool changed = displayedSession.HasValue && !displayedSession.Value.IsCurrent(session);
            displayedSession = session.Connected ? session : null;
            if (changed)
            {
                restoreBeforeSpawn = false;
                questReplies.Clear();
                landmarkPage?.ForgetSession();
                if (current is PageSpawn) editor?.RefreshCapabilities();
                if (CatalogView.IsVisible && selectedEntry?.Page is PageQuest or PageScene) ShowSelection();
            }
            if (current is PageScene && (changed || online != connected || displayedFamily != Family || displayedFeatures != Capabilities.Features)) UpdateTravelBar();
            var catalog = ActiveShen?.Catalog;
            bool catalogChanged = displayedCatalog != catalog || changed && IsShen;
            if (displayedFamily != Family || displayedFeatures != Capabilities.Features || catalogChanged)
            {
                displayedCatalog = catalog;
                featureNames = null;
                displayedFamily = Family;
                displayedFeatures = Capabilities.Features;
                RefreshGrantCapabilities();
                if (current is PageTeams) teamStudio?.RefreshServer();
                editor?.RefreshCapabilities();
                if (links.TryGetValue(form.Pages[nameof(PageWeather)], out var weatherLink))
                    SetLinkCaption(form.Pages[nameof(PageWeather)], weatherLink);
                if (catalogChanged) cardsForShen = null;
                if (current is PageHome) RefreshCardMode();
                if (current is PageWeather) Title.Text = PageCaption(current);
                UpdateServerHint();
                if (CatalogView.Visibility == Visibility.Visible && current != null) ShowSelection();
                else if (CatalogView.Visibility == Visibility.Visible && selectedEntry is Feature) FilterResults();
                // A held editor may outlive sign-in. Rebind its actions to the new token and UID.
                if (EditorSlot.Content is WeatherStudio && current is PageWeather ||
                    catalogChanged && editor != null && current is (PageSpawn or PageManagement or PageMail or PageSetProp))
                    SetEditorVisible(true);
            }
            if (online == connected && !changed) return;
            online = connected;
            RefreshLocalCard();
            foreach (var tool in windows.Values) tool.RefreshServer();
            Connection.Visibility = VisibleIf(!OnConnectionPage || connected);
            Connection.Content = WithIcon(connected ? "\uE73E" : "\uE968",
                IsShen ? $"Open-Shen  ·  UID {ShenUid}" :
                connected && FormMain.SignedInPlayer > 0 ? $"UID {FormMain.SignedInPlayer}" :
                connected ? connections?.Active?.Label ?? T("Online") : ConnectionCenter.Caption);
            Connection.ToolTip = connected ? connections?.Active?.ToString() ?? Common.OC?.Host : ConnectionCenter.Caption;
            Connection.SetResourceReference(ForegroundProperty, "Accent");
        }

        // Run only on the initial launch. Rebuilding the shell for a language
        // or layout change must not restore a session the player disconnected.
        internal async System.Threading.Tasks.Task RestoreLastConnection()
        {
            if (connections != null) return;
            var storage = new ServerVault();
            var page = (PageOpenCommand)form.Pages[nameof(PageOpenCommand)];
            if (Common.OC?.CanInvoke == true)
            {
                try { page.KeepClassicLogin(storage); }
                catch { Notify(ConnectionCenter.StorageError); }
                return;
            }
            if (storage.Accounts.Count == 0) return;
            connections = new ConnectionCenter(page, RefreshConnection, SceneBrush(Scene), storage);
            await connections.Submit(false, startup: true);
        }

        internal bool Connecting => connections?.Connecting == true;

        internal void TakeConnection(Workbench previous)
        {
            if (previous.connections == null) return;
            connections = new ConnectionCenter((PageOpenCommand)form.Pages[nameof(PageOpenCommand)],
                RefreshConnection, SceneBrush(Scene));
            connections.TakeSession(previous.connections);
            RefreshConnection();
        }

        private void RefreshConnection()
        {
            online = null;
            RefreshLoadoutTarget();
            if (EditorSlot.Content is CommandLibrary library) library.SetAutomationEnabled(Capabilities.UsesOpenCommand);
            RefreshCatalogQuickHint();
            RefreshStatus();
            DockBar.ResetStatus();
            if (SignIn.Visibility == Visibility.Visible) RefreshHeldAction();
        }

        internal void ShowUpdate()
        {
            var session = form.Home.Updates;
            Update.Visibility = VisibleIf(session.ShowBadge);
            if (!session.ShowBadge) return;
            Update.ToolTip = session.Label;
            AutomationProperties.SetName(Update, session.Label);
            UpdateRing.StrokeDashArray = session.Downloading
                ? new DoubleCollection { 11 * Math.PI * session.Percent / 100, 36 } : null;
            UpdateDot.Visibility = VisibleIf(!session.Downloading && session.Available != null);
            UpdateSymbol.Data = Geometry.Parse(UpdateInstall.Pending != null || session.Available == null
                ? "M7,12 L11,16 17,9" : "M12,6 V17 M8,13 L12,17 16,13");
        }
        internal void SetBusy(bool busy) => DockBar.SetBusy(busy);
        internal void ShowLog() => DockBar.ShowLog();
        internal void UpdateLog(string text) => DockBar.UpdateLog(text);

        private static readonly Dictionary<string, string> Icons = new Dictionary<string, string>
        {
            [nameof(PageHome)] = "\uE80F", [nameof(PageOpenCommand)] = "\uE968", [nameof(PageProxy)] = "\uE774",
            [nameof(PageCustomCommands)] = "\uE943", [nameof(PageHotKey)] = "\uE765", [nameof(PageGiveArtifact)] = "\uE734",
            [nameof(PageSetProp)] = "\uE9E9", [nameof(PageSpawn)] = "\uE710", [nameof(PageGiveItem)] = "\uE7B8",
            [nameof(PageAvatar)] = "\uE77B", [nameof(PageGiveWeapon)] = "\uE945", [nameof(PageScene)] = "\uE707",
            [nameof(PageTeams)] = "\uE716",
            [nameof(PageSceneTag)] = "\uE8EC", [nameof(PageWeather)] = "\uE706", [nameof(PageTasks)] = "\uE895",
            [nameof(PageManagement)] = "\uE716", [nameof(PageMail)] = "\uE715", [nameof(PageQuest)] = "\uE73A",
            [nameof(PageAchievement)] = "\uECA7", [nameof(PageSettings)] = "\uE713", [nameof(PageAbout)] = "\uE946"
        };

        private static TextBlock Symbol(string glyph, double size = 16) => new TextBlock
        {
            FontFamily = new FontFamily("Segoe MDL2 Assets"), Text = glyph, FontSize = size,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
        };

        private static DockPanel WithIcon(string glyph, string title)
        {
            var panel = new DockPanel();
            panel.Children.Add(Symbol(glyph));
            panel.Children.Add(new TextBlock { Text = title, Margin = new Thickness(10,0,0,0), TextTrimming = TextTrimming.CharacterEllipsis });
            return panel;
        }

        internal void ShowPage(BasePage page)
        {
            DismissSignIn();
            bool changed = current != page;
            RememberCatalog();
            RecordVisit(page);
            current = page;
            Highlight();
            bool home = page is PageHome;
            bool catalog = Categories.Contains(page.Name) || page is PageQuest or PageAchievement;
            if (page is PageScene) catalog = travelSection == TravelSection.Raw;
            TravelBar.Visibility = VisibleIf(page is PageScene);
            if (page is PageScene && !catalog) UpdateTravelBar();
            Dashboard.Visibility = VisibleIf(home);
            RefreshLocalCard();
            Title.Text = PageCaption(page);
            DockBar.Visibility = VisibleIf(!OnConnectionPage);
            Connection.Visibility = VisibleIf(!OnConnectionPage || online == true);
            if (page == suspendedPage && !catalog)
            {
                CatalogView.Visibility = Visibility.Collapsed;
                EditorSlot.Visibility = Visibility.Visible;
                if (suspendedFocus != null) Keyboard.Focus(suspendedFocus);
            }
            else SetEditorVisible(!home && !catalog);
            suspendedFocus = null;
            suspendedPage = null;
            if (catalog) OpenCatalog(page.Name);
            else if (page is PageScene) landmarkPage?.ShowSection(travelSection);
            UpdateServerHint();
            if (home)
            {
                RefreshCardMode();
                Dashboard.ScrollToTop();
            }
            if (changed)
            {
                EnterPage();
                if (links.TryGetValue(page, out var link)) Motion.Glint(link);
            }
        }

        // Transition a fixed number of regions. Neither large catalogs nor
        // dynamically generated forms pay for walking the visual tree.
        private void EnterPage()
        {
            if (!Motion.Enabled) return;
            Motion.Enter(Title, -4);
            if (Dashboard.Visibility == Visibility.Visible)
            {
                Motion.Enter(Hero, -7);
                Motion.Enter(QuickHeading, -6, 18);
                Motion.Enter(Launchers, -6, 34);
                Motion.Enter(ToolShelf, -6, 48);
            }
            else if (CatalogView.Visibility == Visibility.Visible)
            {
                Motion.Enter(CatalogChoices, -6);
                Motion.Enter(CatalogDetail, -6, 24);
            }
            else Motion.Enter(EditorSlot, -6, 16);
        }

        private BasePage suspendedPage;
        private IInputElement suspendedFocus;
        private TeamStudio teamStudio;
        private PageEditor editor;
        internal bool EditingText => editor?.EditingText == true;
        private IDisposable studio;

        private void SetEditorVisible(bool visible)
        {
            CatalogView.Visibility = VisibleIf(!visible && Dashboard.Visibility != Visibility.Visible);
            editor?.Dispose();
            editor = null;
            studio?.Dispose();
            studio = null;
            EditorSlot.Content = null;
            EditorSlot.Visibility = VisibleIf(visible);
            form.BindEditor(visible ? current : null);
            if (!visible) return;

            if (current is PageTeams)
            {
                teamStudio ??= new TeamStudio(this);
                EditorSlot.Content = teamStudio;
                teamStudio.RefreshServer();
                return;
            }
            if (current is PageScene)
            {
                EditorSlot.Content = GetLandmarkPage();
                return;
            }
            if (current is PageOpenCommand remote)
            {
                connections ??= new ConnectionCenter(remote, RefreshConnection, SceneBrush(Scene));
                EditorSlot.Content = connections;
                RefreshConnection();
                return;
            }
            studio = current switch
            {
                PageGiveArtifact artifact => new ArtifactStudio(artifact, this),
                PageWeather weather => new WeatherStudio(weather, (PageScene)form.Pages[nameof(PageScene)], this),
                PageCustomCommands commands => new CommandLibrary(commands, form),
                _ => null
            };
            if (studio != null)
                EditorSlot.Content = studio;
            else
            {
                editor = new PageEditor(current, this);
                if (current is PageProxy)
                {
                    editor.Proxy.Banner.SetBinding(Border.BackgroundProperty,
                        new System.Windows.Data.Binding(nameof(Cover.Background)) { Source = Cover });
                }
                if (current is PageSettings) SetupPreferences(editor);
                if (current is PageAbout)
                {
                    editor.About.Banner.SetBinding(Border.BackgroundProperty,
                        new System.Windows.Data.Binding(nameof(Cover.Background)) { Source = Cover });
                    editor.About.Check.Click += (_, _) => form.ShowUpdates();
                }
                EditorSlot.Content = editor.View;
            }
        }
    }
}

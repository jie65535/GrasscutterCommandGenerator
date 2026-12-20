// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GrasscutterTools.Pages;
using GrasscutterTools.Properties;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        // Both surfaces read the same settings and use the same actions. Nothing here
        // stages a second copy, including while an appearance popup is still open.
        private event Action PreferencesChanged;

        private void ObservePreference(FrameworkElement view, Action refresh)
        {
            refresh();
            view.Loaded += (_, _) => { PreferencesChanged += refresh; refresh(); };
            view.Unloaded += (_, _) => PreferencesChanged -= refresh;
        }

        private static Button PreferenceButton(string id, string text, Action action)
        {
            var button = new Button
            {
                Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
                Margin = new Thickness(2, 5, 2, 0), Padding = new Thickness(7, 7, 7, 7), MinHeight = 34
            };
            AutomationProperties.SetAutomationId(button, id);
            AutomationProperties.SetName(button, text);
            button.SetResourceReference(BackgroundProperty, "Paper");
            button.Click += (_, _) => action();
            return button;
        }

        private static Button PreferenceLink(string id, string text, Action action)
        {
            var link = PreferenceButton(id, text, action);
            link.Background = Brushes.Transparent;
            link.SetResourceReference(ForegroundProperty, "Accent");
            link.Padding = new Thickness(9, 5, 9, 5);
            link.Margin = new Thickness(0);
            link.FontSize = 13;
            link.HorizontalAlignment = HorizontalAlignment.Right;
            return link;
        }

        // A long translated action can move below its setting without changing the tab order.
        private static Grid PreferencePair(FrameworkElement field, FrameworkElement action)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.Children.Add(field);
            row.Children.Add(action);
            Grid.SetColumn(action, 1);
            field.VerticalAlignment = action.VerticalAlignment = VerticalAlignment.Center;
            row.SizeChanged += (_, e) =>
            {
                if (!e.WidthChanged) return;
                double width = e.NewSize.Width;
                action.MaxWidth = width;
                action.Measure(new Size(width, double.PositiveInfinity));
                bool stack = width < action.DesiredSize.Width + 200;
                Grid.SetColumn(action, stack ? 0 : 1);
                Grid.SetRow(action, stack ? 1 : 0);
                action.HorizontalAlignment = stack ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            };
            return row;
        }

        private CheckBox PreferenceToggle(string id, string text, Func<bool> read, Action<bool> write)
        {
            var check = new CheckBox
            {
                Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
                VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 2, 6, 2), MinHeight = 32
            };
            check.SetResourceReference(ForegroundProperty, "Ink");
            AutomationProperties.SetAutomationId(check, id);
            AutomationProperties.SetName(check, text);
            ObservePreference(check, () => check.IsChecked = read());
            check.Click += (_, _) => { write(check.IsChecked == true); PreferencesChanged?.Invoke(); };
            return check;
        }

        private static TextBlock PreferenceNote(string text)
        {
            var block = new TextBlock
            {
                Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, LineHeight = 19, Margin = new Thickness(5, 4, 4, 4)
            };
            block.SetResourceReference(ForegroundProperty, "Subtle");
            return block;
        }

        private static Border PreferenceCard(string title, Action<StackPanel> build, Button action = null)
        {
            var stack = new StackPanel();
            var heading = new DockPanel { Margin = new Thickness(2, 0, 0, 7) };
            heading.Children.Add(new TextBlock
            {
                Text = "✦", Foreground = Brushes.DarkGoldenrod, FontSize = 17, Margin = new Thickness(0, 0, 9, 0)
            });
            heading.Children.Add(new TextBlock
            {
                Text = title, TextWrapping = TextWrapping.Wrap, FontSize = 16, FontWeight = FontWeights.SemiBold
            });
            if (action != null) heading.Margin = new Thickness(2, 0, 0, 0);
            stack.Children.Add(action == null ? heading : PreferencePair(heading, action));
            build(stack);
            var card = new Border
            {
                Child = stack, Padding = new Thickness(18, 16, 18, 14), Margin = new Thickness(0, 0, 0, 14),
                CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(1)
            };
            card.SetResourceReference(Border.BackgroundProperty, "Card");
            card.SetResourceReference(Border.BorderBrushProperty, "Line");
            AutomationProperties.SetName(card, title);
            return card;
        }

        private void SetupPreferences(PageEditor page)
        {
            var look = PreferenceCard(T("Style"), AddAppearance);
            var general = PreferenceCard(UiText.Common.General, body =>
            {
                var choices = new UniformGrid { Rows = 1 };
                var index = Localization.LocalizationService.SelectedIndex;
                Button languages = null;
                languages = PreferenceButton("Language",
                    UiText.Settings.Language + "  ·  " + MultiLanguage.LanguageNames[index] + "  ▾", () => ChooseLanguage(languages));
                choices.Children.Add(languages);
                choices.Children.Add(PreferenceButton("Classic",
                    UiText.Settings.SwitchToClassic, () => form.ChangeLayout(false)));
                body.Children.Add(choices);
                AddServerFolder(body);
                var modes = new[] { UiText.Settings.AutomaticUpdate, UiText.Settings.NotifyUpdate, UiText.Settings.ManualUpdate };
                var updates = form.Home.Updates;
                Button mode = null;
                mode = PreferenceButton("UpdateMode", "", () => Menu(mode, modes, index =>
                {
                    updates.SetMode((UpdateMode)index);
                    PreferencesChanged?.Invoke();
                }, (int)updates.Mode));
                ObservePreference(mode, () =>
                {
                    var text = modes[(int)updates.Mode];
                    ((TextBlock)mode.Content).Text = text + "  ▾";
                    AutomationProperties.SetName(mode, UiText.Settings.SoftwareUpdate + "  " + text);
                });
                body.Children.Add(PreferencePair(new TextBlock
                {
                    Text = UiText.Settings.SoftwareUpdate, VerticalAlignment = VerticalAlignment.Center
                }, mode));
                body.Children.Add(PreferenceToggle("QuickActions", UiText.Settings.QuickActions,
                    () => Properties.Settings.Default.QuickActions, SetQuickActions));
                body.Children.Add(PreferenceNote(UiText.Settings.QuickActionsHint));
                body.Children.Add(PreferenceToggle("AutoCopy", AutoCopyDescription, () => form.AutoCopy, value =>
                {
                    form.AutoCopy = value;
                    DockBar.Auto.IsChecked = form.AutoCopy;
                }));
            }, PreferenceLink("CheckUpdates",
                UiText.Common.CheckForUpdates + "  ·  v" + Common.AppVersion.ToString(3),
                () => form.ShowUpdates()));
            var nav = PreferenceCard(UiText.Common.NavigationAndHome, body =>
            {
                Button pinsButton = null;
                pinsButton = PreferenceLink("HomePins", UiText.Settings.EditHomeShortcuts, () => CustomizeHome(pinsButton));
                body.Children.Add(PreferencePair(PreferenceToggle("CompactRail",
                    UiText.Settings.CollapseSidebar, () => Compact, SetCompact), pinsButton));
                body.Children.Add(PageOrderEditor((PageSettings)form.Pages[nameof(PageSettings)]));
            });
            var icons = PreferenceCard(UiText.Common.CatalogIcons, AddOnlineOptions);
            var advanced = PreferenceCard(UiText.Settings.Advanced, body =>
            {
                var keys = (PageHotKey)form.Pages[nameof(PageHotKey)];
                var proxy = (PageProxy)form.Pages[nameof(PageProxy)];
                body.Children.Add(PreferencePair(PreferenceToggle("GlobalKeys",
                    UiText.Common.EnableGlobalHotkeys,
                    () => keys.GlobalKeys, value => keys.GlobalKeys = value),
                    PreferenceLink("EditKeys", keys.Text + "…", () => form.SelectPage(keys))));
                body.Children.Add(PreferencePair(PreferenceToggle("ProxyOnStartup",
                    UiText.Settings.StartProxyOnLaunch,
                    () => proxy.StartWithApp, value => proxy.StartWithApp = value),
                    PreferenceLink("EditProxy", proxy.Text + "…", () => form.SelectPage(proxy))));
            });
            page.ArrangePreferences(look, general, nav, icons, advanced);
        }

        private void ChooseLanguage(Button anchor) => Menu(anchor, MultiLanguage.LanguageNames, form.ChangeLanguage,
            Localization.LocalizationService.SelectedIndex);

        private void SetCompact(bool compact)
        {
            Settings.Default.CompactRail = compact;
            RenderRail();
            Motion.Enter(Navigation, -4);
            Motion.Enter(UtilityNav, -4, 18);
            PreferencesChanged?.Invoke();
        }

        // Never decode all three full-size home backgrounds to draw small settings tiles.
        // The thumbnails are shared by the popup and Settings and do not retain WPF controls.
        private readonly ImageBrush[] coverSamples = new ImageBrush[Scenes.Length];

        private ImageBrush CoverSample(int index)
        {
            if (coverSamples[index] != null) return coverSamples[index];
            using var stream = Application.GetResourceStream(BuiltInImages.Background(Scenes[index].File)).Stream;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 360;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
            brush.Freeze();
            return coverSamples[index] = brush;
        }


        private void AddAppearanceChoices(Panel body, Action close = null)
        {
            bool popup = close != null;
            var modes = new UniformGrid { Rows = 1 };
            foreach (var mode in new[] { "System", "Light", "Dark" })
            {
                var choice = PreferenceButton("Theme" + mode, T("Theme" + mode), () => { SetTheme(mode); close?.Invoke(); });
                choice.FontSize = 13;
                choice.Padding = new Thickness(2, 6, 2, 6);
                choice.Margin = new Thickness(2, 0, 0, 0);
                choice.MinHeight = 30;
                ObservePreference(choice, () =>
                {
                    bool selected = mode == ThemeMode;
                    choice.SetResourceReference(BackgroundProperty, selected ? "Selection" : "Paper");
                    choice.SetResourceReference(ForegroundProperty, selected ? "Accent" : "Ink");
                    choice.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
                    AutomationProperties.SetItemStatus(choice, selected ? "✓" : "");
                });
                modes.Children.Add(choice);
            }
            if (popup) body.Children.Add(modes);
            else
            {
                var theme = new DockPanel { Margin = new Thickness(3, 5, 3, 1) };
                var heading = new TextBlock
                {
                    Text = UiText.Settings.Theme,
                    VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold
                };
                theme.Children.Add(heading);
                theme.Children.Add(modes);
                theme.SizeChanged += (_, _) =>
                {
                    bool narrow = theme.ActualWidth < 296;
                    DockPanel.SetDock(heading, narrow ? Dock.Top : Dock.Left);
                    heading.Margin = narrow ? new Thickness(4, 0, 4, 5) : new Thickness(5, 0, 12, 0);
                };
                body.Children.Add(theme);
                AddMotionOptions(body);
                AddCoverTools(body);
            }
            var samples = new UniformGrid { Rows = 1, Margin = new Thickness(-2, popup ? 6 : 1, -2, 0) };
            body.Children.Add(samples);
            for (int i = 0; i < Scenes.Length; i++)
            {
                int index = i;
                var mark = new Border
                {
                    Width = 21, Height = 21, CornerRadius = new CornerRadius(11), Background = Paint("#FFE3A7"),
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(6), Child = Symbol("\uE73E", 12)
                };
                mark.SetValue(TextBlock.ForegroundProperty, Paint("#263149"));
                var tile = new Grid { Height = popup ? 76 : 88 };
                tile.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(7),
                    Background = new LinearGradientBrush
                    {
                        StartPoint = new Point(0, .35), EndPoint = new Point(0, 1),
                        GradientStops = { new GradientStop(Colors.Transparent, 0),
                            new GradientStop(Color.FromArgb(218, 11, 21, 41), 1) }
                    },
                    Child = new TextBlock
                    {
                        Text = T(Scenes[i].Label), Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap,
                        VerticalAlignment = VerticalAlignment.Bottom, FontWeight = FontWeights.SemiBold,
                        Margin = new Thickness(9, 0, 6, 6), FontSize = 13
                    }
                });
                tile.Children.Add(mark);
                var sample = new Button
                {
                    Margin = new Thickness(3), Padding = new Thickness(2), HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Content = tile, Background = CoverSample(i), BorderThickness = new Thickness(2)
                };
                AutomationProperties.SetAutomationId(sample, "Cover" + index);
                AutomationProperties.SetName(sample, T("Image") + " · " + T(Scenes[i].Label));
                ObservePreference(sample, () =>
                {
                    bool selected = index == Scene && string.IsNullOrEmpty(Settings.Default.CoverPath);
                    mark.Visibility = VisibleIf(selected);
                    sample.BorderBrush = selected ? Paint("#E0AB50") : Brushes.Transparent;
                    AutomationProperties.SetItemStatus(sample, selected ? "✓" : "");
                });
                sample.Click += (_, _) =>
                {
                    Settings.Default.JournalScene = index;
                    Settings.Default.CoverPath = "";
                    ApplyTheme();
                    PreferencesChanged?.Invoke();
                    close?.Invoke();
                };
                samples.Children.Add(sample);
            }
        }

        private Button CoverPicker(Action close = null)
        {
            var picker = PreferenceButton("ChooseCover", T("PickBg") + "…", () =>
            {
                close?.Invoke();
                var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "PNG, JPEG, BMP|*.png;*.jpg;*.jpeg;*.bmp" };
                if (dialog.ShowDialog() == true) SetCover(dialog.FileName);
            });
            ObservePreference(picker, () =>
            {
                string path = Settings.Default.CoverPath;
                bool selected = !string.IsNullOrEmpty(path);
                picker.SetResourceReference(BackgroundProperty, selected ? "Selection" : "Paper");
                picker.SetResourceReference(ForegroundProperty, selected ? "Accent" : "Ink");
                picker.ToolTip = selected ? path : null;
                AutomationProperties.SetItemStatus(picker, selected ? "✓" : "");
            });
            return picker;
        }

        private void AddAppearance(Panel body) => AddAppearanceChoices(body);

        private void AddCoverTools(Panel body)
        {
            var picker = CoverPicker();
            picker.FontSize = 13;
            picker.Margin = new Thickness(0);
            picker.Padding = new Thickness(10, 5, 10, 5);
            var reset = PreferenceLink("ResetCover", T("ResetBg"), () => SetCover(""));
            var buttons = new WrapPanel { Children = { picker, reset } };
            var label = new DockPanel { Margin = new Thickness(8, 0, 4, 0) };
            label.Children.Add(new TextBlock
            {
                Text = T("Image"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center
            });
            var source = PreferenceNote("");
            source.TextTrimming = TextTrimming.CharacterEllipsis;
            source.TextWrapping = TextWrapping.NoWrap;
            ObservePreference(source, () =>
            {
                string path = Settings.Default.CoverPath;
                reset.IsEnabled = !string.IsNullOrEmpty(path);
                source.Text = reset.IsEnabled ? Path.GetFileName(path) : "";
                source.ToolTip = reset.IsEnabled ? path : null;
            });
            label.Children.Add(source);
            body.Children.Add(PreferencePair(label, buttons));
        }

        private void SetCover(string path)
        {
            if (!LoadCover(path)) return;
            Settings.Default.CoverPath = path;
            PreferencesChanged?.Invoke();
        }

        private void AddOnlineOptions(Panel body)
        {
            var online = PreferenceToggle("OnlineIcons",
                UiText.Settings.LoadOnlineIconsOnDemand,
                () => catalogPrefs.Online, value =>
                {
                    OnlineIcons.Enabled = catalogPrefs.Online = value;
                    catalogPrefs.Save();
                    ResetIconLoader();
                    if (CatalogView.IsVisible && selectedEntry != null) UpdateArt();
                });
            online.ToolTip = "gi.yatta.moe  ·  enka.network";
            body.Children.Add(PreferencePair(online, PreferenceLink("ClearIcons",
                UiText.Settings.ClearIconCache, async () =>
                {
                    try
                    {
                        await OnlineIcons.Clear();
                        ResetIconLoader();
                        Notify(UiText.Settings.IconCacheCleared);
                    }
                    catch (Exception ex) { Notify(ex.Message); }
                })));
            body.Children.Add(PreferenceNote(UiText.Settings.BuiltInIconsWorkOfflineClearingThe));
        }
    }

    internal sealed partial class PageEditor
    {
        internal void ArrangePreferences(UIElement appearance, UIElement general, UIElement navigation, UIElement icons, UIElement advanced)
        {
            var cards = columns[0].Children;
            cards.Insert(0, appearance);
            cards.Insert(1, general);
            cards.Insert(2, navigation);
            cards.Add(icons);
            cards.Add(advanced);
        }
    }
}

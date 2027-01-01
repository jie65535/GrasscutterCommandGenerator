// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

using GrasscutterTools.Game;
using GrasscutterTools.Pages;
using GrasscutterTools.Utils;
using Strings = GrasscutterTools.Properties.Resources;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal (string Query, int Scene, int? Weather) WeatherFilters;
    }

    internal partial class WeatherStudio : UserControl, IDisposable
    {
        private readonly List<Entry> entries = new();
        private readonly Workbench owner;
        private bool disposed;
        private Button selectedTile;

        private sealed class Entry
        {
            public int Id { get; set; }
            public string Name { get; set; }
            public string Scene { get; set; }
            public string Line { get; set; }
            public int Group { get; set; }
        }

        internal static string Caption => UiText.Travel.WeatherTime;
        internal static string GameTime => UiText.Travel.GameTime;
        internal static string LocalWeather => UiText.Travel.LocalWeather;

        public WeatherStudio(PageWeather page, PageScene scenePage, Workbench workbench = null)
            : this(page, scenePage, workbench?.Family ?? ServerFamily.Grasscutter, action => workbench?.PrepareAction(action), workbench)
        {
        }

        internal WeatherStudio(PageWeather page, PageScene scenePage, ServerFamily family, Action<GameOperation> prepare,
            Workbench workbench = null)
        {
            InitializeComponent();
            owner = workbench;
            bool shen = family == ServerFamily.OpenShen;
            void Apply(Action generate)
            {
                if (disposed) return;
                if (owner == null) generate();
                else if (owner.Family == family && owner.EditorSlot.Content == this) owner.QuickAction(generate);
            }
            void ChangeClimate(int index)
            {
                if (shen)
                    prepare(new GameOperation { Kind = OperationKind.Weather, Id = index });
                else
                    page.GenerateClimate(index);
            }

            var names = Strings.ClimateType.Split(',');
            names[0] = shen ? UiText.Travel.Restore : UiText.Travel.Clear;
            for (int i = 0; i < names.Length && i < Skies.Length; i++)
                ClimateTiles.Children.Add(Tile(i, names[i], index => Apply(() => ChangeClimate(index))));

            if (shen)
            {
                // Only the local world clock belongs here. Region time affects everyone.
                WeatherBody.ClearValue(HeightProperty);
                WeatherBody.MinHeight = 0;
                ClimateLabel.Text = LocalWeather;
                AreaHint.Text = UiText.Travel.AffectsEveryoneInTheTargetPlayerS;
                AreaHint.Visibility = Visibility.Visible;
                WeatherTools.Visibility = TimeLocks.Visibility = RegionPanel.Visibility = Visibility.Collapsed;
                if (owner?.HasShen(ShenUsage.Clock) == true)
                {
                    TimeHeading.Text = GameTime;
                    ClockControls.Visibility = Visibility.Visible;
                    ClockValue.ToolTip = UiText.Shen.TimeOfDay;
                    AutomationProperties.SetName(ClockValue, UiText.Shen.TimeOfDay);
                    ApplyClock.Content = UiText.Shen.SetClock;
                    ApplyClock.ToolTip = UiText.Shen.Clock;
                    CommandOrigin draft = null;
                    ClockValue.TextChanged += (_, _) =>
                    {
                        if (disposed) return;
                        var request = new ShenRequest(ShenUsage.Clock, ClockValue.Text);
                        ApplyClock.IsEnabled = request.Build(owner.PlayerSession) != null;
                        if (draft != null && owner.CurrentPreview == draft)
                            draft = owner.EditShenDraft(request, draft);
                    };
                    QuickInput.Bind(ApplyClock, owner, () =>
                    {
                        var request = new ShenRequest(ShenUsage.Clock, ClockValue.Text);
                        Apply(() => owner.PrepareShen(request));
                        draft = owner.OwnedPreview(request);
                    });
                }
                else TimePanel.Visibility = Visibility.Collapsed;
                return;
            }

            var labels = new ComponentResourceManager(typeof(PageWeather));
            ClimateLabel.Text = labels.GetString("LblClimateType.Text");
            Tip.Text = labels.GetString("LblClimateTip.Text")?.Replace("\r", "").Replace("-\n", "").Replace('\n', ' ').Trim();
            Tip.ToolTip = Tip.Text;
            void Describe(Button button, string description)
            {
                button.ToolTip = description;
                AutomationProperties.SetName(button, description);
            }
            Query.Content = UiText.Travel.CheckWeather;
            Lock.Content = UiText.Travel.Lock;
            Unlock.Content = UiText.Travel.Unlock;
            Describe(Query, labels.GetString("LnkCheckWeather.Text"));
            Describe(Lock, labels.GetString("BtnLockWeather.Text"));
            Describe(Unlock, labels.GetString("BtnUnlockWeather.Text"));
            TimeHeading.Text = GameTime;
            FreezeLabel.Text = UiText.Travel.Freeze;
            ResumeLabel.Text = UiText.Travel.Resume;
            Describe(FreezeTime, UiText.Common.FreezeGameTime);
            Describe(ResumeTime, UiText.Common.ResumeGameTime);
            SceneLabel.Text = Strings.PageSceneTitle;
            TextField.SetHint(Search, Localization.LocalizationService.WorkbenchText("Filter"));
            NoMatch.Text = Localization.LocalizationService.WorkbenchText("NoResults");
            AutomationProperties.SetName(Search, TextField.GetHint(Search));

            void Bind(Button button, Action generate) =>
                QuickInput.Bind(button, owner, () => Apply(generate));
            Bind(Query, () => page.SetCommand("/weather"));
            Bind(Lock, () => page.GenerateLock(true));
            Bind(Unlock, () => page.GenerateLock(false));
            Bind(FreezeTime, () => scenePage.GenerateTimeLock(true));
            Bind(ResumeTime, () => scenePage.GenerateTimeLock(false));

            // Browsing, filtering and restoring a selection never change the weather.
            ApplyWeather.Content = UiText.Travel.ApplyWeather;
            QuickInput.Bind(ApplyWeather, owner, () =>
            {
                if (WeatherList.SelectedItem is Entry item)
                    Apply(() => page.SetCommand("/weather", item.Id.ToString()));
            });
            var filters = owner?.WeatherFilters ?? default;
            Search.Text = filters.Query ?? "";
            Search.TextChanged += (_, _) => Filter();
            Search.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape && Search.Text.Length > 0)
                    Search.Clear();
                else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && WeatherList.Items.Count > 0)
                {
                    WeatherList.SelectedIndex = 0;
                    WeatherList.ScrollIntoView(WeatherList.SelectedItem);
                }
                else return;
                e.Handled = true;
            };
            Scenes.SelectionChanged += (_, _) => { if (Scenes.SelectedIndex >= 0) Filter(); };
            WeatherList.SelectionChanged += (_, _) =>
            {
                ApplyWeather.IsEnabled = WeatherList.SelectedItem is Entry;
                if (ApplyWeather.IsEnabled) Mark(null, keepRow: true);
            };

            var groups = GameData.Weathers.OrderByDescending(group => group.Key == "3").ToList();
            var scenes = new[] { new { Key = "", Display = Strings.All, Count = GameData.Weathers.Lines.Length } }.ToList();
            foreach (var group in groups)
            {
                var map = group.Value;
                var scene = int.TryParse(group.Key, out var id) ? GameData.Scenes[id] : group.Key;
                if (scene == ItemMap.EmptyName) scene = group.Key;
                for (var i = 0; i < map.Count; i++)
                    entries.Add(new Entry { Group = scenes.Count, Scene = scene, Name = map.Names[i], Line = map.Lines[i], Id = map.Ids[i] });
                scenes.Add(new { Key = scene == group.Key ? "" : group.Key + "  ", Display = scene, Count = map.Count });
            }
            SceneTotal.Text = groups.Count.ToString();
            Scenes.ItemsSource = scenes;
            Scenes.SelectedIndex = filters.Scene >= 0 && filters.Scene < scenes.Count ? filters.Scene : 0;
            if (filters.Weather is int weatherId &&
                WeatherList.Items.OfType<Entry>().FirstOrDefault(item => item.Id == weatherId) is Entry saved)
            {
                WeatherList.SelectedItem = saved;
                WeatherList.ScrollIntoView(saved);
            }
        }

        private void Filter()
        {
            var query = Search.Text.Trim().ToLower();
            var useInitials = Encoding.Default.CodePage == 936 && query.Any(c => c >= 'a' && c <= 'z');
            var group = Scenes.SelectedIndex;
            var results = entries.Where(item => (group <= 0 || item.Group == group) &&
                (query.Length == 0 || UIUtil.Contains(item.Line, query, useInitials) ||
                 UIUtil.Contains(item.Scene, query, useInitials))).ToList();
            WeatherList.ItemsSource = results;
            if (results.Count > 0) WeatherList.ScrollIntoView(results[0]);
            NoMatch.Visibility = results.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            MatchCount.Text = $"{results.Count} / {entries.Count}";
        }

        private void Mark(Button tile, bool keepRow = false)
        {
            if (!keepRow) WeatherList.SelectedIndex = -1;
            if (selectedTile != null) selectedTile.ClearValue(BorderBrushProperty);
            selectedTile = tile;
            selectedTile?.SetResourceReference(BorderBrushProperty, "Ink");
        }

        private static readonly string[] Skies = { "#465772", "#B25A30", "#3678A9", "#325B86", "#564587", "#2B7298", "#447877" };

        private Button Tile(int index, string name, Action<int> apply)
        {
            var sky = (Color)ColorConverter.ConvertFromString(Skies[index]);
            var skyLight = Color.FromRgb((byte)(sky.R + 43), (byte)(sky.G + 45), (byte)(sky.B + 37));
            var panel = new StackPanel();
            panel.Children.Add(new Image { Source = Icon(index), Height = 46, Margin = new Thickness(0, 0, 0, 4) });
            var label = index == 2 && CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru" ? "Облачно" : name;
            panel.Children.Add(new Viewbox
            {
                Height = 20, StretchDirection = StretchDirection.DownOnly,
                Child = new TextBlock { Text = label, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White }
            });
            var button = new Button
            {
                Content = panel, ToolTip = name, Margin = new Thickness(4, 0, 4, 0),
                BorderThickness = new Thickness(2), Padding = new Thickness(2, 11, 2, 10),
                Background = new LinearGradientBrush(skyLight, sky, 78)
            };
            AutomationProperties.SetName(button, name);
            QuickInput.Bind(button, owner, () => { Mark(button); apply(index); });
            return button;
        }

        private static DrawingImage Icon(int index)
        {
            var drawing = new DrawingGroup();
            using (var dc = drawing.Open())
            {
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 54, 48));
                var gold = new SolidColorBrush(Color.FromRgb(255, 219, 117));
                void Stroke(string path, Brush ink, double width = 2.6) =>
                    dc.DrawGeometry(null, new Pen(ink, width)
                    {
                        StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
                    }, Geometry.Parse(path));

                if (index == 0)
                {
                    Stroke("M11,21 A16,16 0 1 1 14,34 M10,12 L11,22 L20,20", Brushes.White);
                    dc.DrawGeometry(gold, null, Geometry.Parse("M27,14 Q28,23 35,24 Q28,25 27,34 Q26,25 19,24 Q26,23 27,14"));
                }
                if (index is 1 or 2)
                {
                    if (index == 2) dc.PushTransform(new MatrixTransform(.72, 0, 0, .72, -1, 1));
                    dc.DrawEllipse(gold, new Pen(Brushes.LemonChiffon, 2), new Point(27, 24), 12, 12);
                    Stroke("M27,3v4 M27,41v4 M6,24h4 M44,24h4 M12,9l3,3 M39,36l3,3 M12,39l3,-3 M39,12l3,-3", gold, 3);
                    if (index == 2) dc.Pop();
                }
                if (index is 2 or 3 or 4 or 6)
                {
                    if (index == 2) dc.PushTransform(new TranslateTransform(3, 9));
                    dc.DrawGeometry(new LinearGradientBrush(Colors.White, Colors.LightCyan, 90), null,
                        Geometry.Parse("M15,29 C3,29 4,13 15,13 C19,0 37,1 39,13 C51,13 51,29 40,29Z"));
                    if (index == 2) dc.Pop();
                }
                if (index == 3) Stroke("M18,34l-4,7 M28,36l-4,8 M39,34l-4,7", Brushes.PaleTurquoise, 3);
                if (index == 4) dc.DrawGeometry(gold, new Pen(Brushes.Moccasin, 1),
                    Geometry.Parse("M27,19 L37,19 L29,30 L36,30 L19,46 L24,34 L17,34 Z"));
                if (index == 5)
                    for (var i = 0; i < 6; i++)
                    {
                        dc.PushTransform(new RotateTransform(i * 60, 27, 24));
                        Stroke("M27,24 V3 M21,8 L27,14 L33,8", Brushes.White);
                        dc.Pop();
                    }
                if (index == 6) Stroke("M6,35 H42 M16,41 H48", Brushes.LightCyan, 3);
            }
            drawing.Freeze();
            return new DrawingImage(drawing);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (owner != null && Scenes.SelectedIndex >= 0)
                owner.WeatherFilters = (Search.Text, Scenes.SelectedIndex, (WeatherList.SelectedItem as Entry)?.Id);
            Scenes.ItemsSource = null;
            WeatherList.ItemsSource = null;
        }
    }
}

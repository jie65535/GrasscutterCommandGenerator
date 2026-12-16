// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GrasscutterTools.Game;
using GrasscutterTools.Pages;
using GrasscutterTools.Utils;
using Newtonsoft.Json;
using Strings = GrasscutterTools.Properties.Resources;

namespace GrasscutterTools.Modern
{
    internal partial class ArtifactStudio : UserControl, IDisposable
    {
        private readonly PageGiveArtifact page;
        private ArtifactBuild build;
        private readonly Dictionary<int, Button> slotButtons = new();
        private readonly Dictionary<int, StudioIcon> slotIcons = new();
        private readonly string[] slotLabels = Strings.ArtifactPartLabels.Split(',');
        private readonly Dictionary<string, int[]> stats;
        private int editing = -1;
        private int selectedRoll;
        private string selectedStat;
        private bool disposed;

        private static string Stat(int id) => GameData.ArtifactSubAttribution[id].Split('+')[0].Trim();
        private static string Value(int id) => ArtifactRolls.Value(id) is decimal n
            ? "+" + ArtifactRolls.Format(n, ArtifactRolls.Percent(id))
            : "+" + GameData.ArtifactSubAttribution[id].Split('+')[1];
        private static string RandomMain => UiText.Artifacts.RandomMainStat;
        private static string MainName(int id) => id == 0 ? RandomMain : GameData.ArtifactMainAttribution[id];

        internal ArtifactStudio(PageGiveArtifact page)
        {
            this.page = page;
            InitializeComponent();
            StudioIcon.Attach(this);
            SetLabel.Text = UiText.Artifacts.ChooseASetAndSlot;
            StarsLabel.Text = UiText.Artifacts.Rarity;
            LevelLabel.Text = UiText.Artifacts.Level + $"  ·  {page.MinLevel}–{page.MaxLevel}";
            MainLabel.Text = UiText.Artifacts.MainStat;
            SubLabel.Text = UiText.Artifacts.SubstatsOptional;
            ValueLabel.Text = UiText.Artifacts.ValuePerRoll;
            CountLabel.Text = UiText.Artifacts.Rolls;
            RandomHint.Text = UiText.Artifacts.ToAddYourOwnSubstatsOpenRandom;
            Clear.Content = UiText.Artifacts.ResetStats;
            Clear.ToolTip = UiText.Artifacts.RandomizeTheMainStatAndClearSubstats;
            Generate.Content = UiText.Artifacts.PrepareArtifact;
            Generate.ToolTip = GameActions.ActionHint;
            Presets.Content = UiText.Artifacts.SaveLoad;
            CancelEdit.Content = UiText.Common.Cancel;
            Save.Content = UiText.Artifacts.SaveCurrent;
            Count.ToolTip = CountLabel.Text + "   ·   1 – 1000";
            AutomationProperties.SetName(Count, CountLabel.Text);
            AutomationProperties.SetName(Level, LevelLabel.Text);
            Level.ToolTip = $"{page.MinLevel} – {page.MaxLevel}";
            build = page.ReadBuild();
            stats = GameData.ArtifactSubAttribution.Ids.GroupBy(Stat).ToDictionary(g => g.Key, g => g.ToArray());
            selectedStat = stats.Keys.First();
            SelectSet(build.SetId, false);
            SetupSlots();
            SetupStars();
            BindNumber(Level, LevelMinus, LevelPlus, page.MinLevel, page.MaxLevel, n =>
            {
                if (build.Level == n) return;
                build.Level = n;
                Render(true);
            });
            BindNumber(Count, CountMinus, CountPlus, 1, 1000, _ => { });
            Count.TextChanged += (_, _) => UpdateRollPreview();
            MaxLevel.Click += (_, _) => { build.Level = page.MaxLevel; Render(true); };
            PickSet.Click += (_, _) => ChooseSet();
            PickMain.Click += (_, _) => Choose(MainLabel.Text, PrimaryOptions(), id =>
            {
                build.MainId = id;
                if (id == 0) ResetEdit();
                Render(true);
            }, hint: UiText.Artifacts.StatsForThisSlotComeFirstRandom);
            PickStat.Click += (_, _) => Choose(SubLabel.Text, stats.Select(kv =>
                new Choice(kv.Value[0], kv.Key)), id =>
            {
                TargetValue.Clear();
                selectedStat = Stat(id);
                SelectRoll();
                Render(false);
            });
            PickValue.Click += (_, _) => Choose(selectedStat, stats[selectedStat]
                .OrderByDescending(id => id / 100000 == build.Stars)
                .Select(id => new Choice(id, Value(id), id / 100000 == build.Stars ? $"{build.Stars}★   ·   {id}" : id.ToString())), id =>
            {
                selectedRoll = id;
                Render(false);
            });
            Clear.Click += (_, _) =>
            {
                build.MainId = 0;
                build.Rolls.Clear();
                ResetEdit();
                Render(true);
            };
            AddRoll.Click += (_, _) =>
            {
                if (build.MainId == 0) return;
                var roll = new ArtifactBuild.Roll { Id = selectedRoll, Count = ReadNumber(Count, 1, 1000, 1) };
                bool update = editing >= 0;
                if (editing < 0) build.Rolls.Add(roll);
                else build.Rolls[editing] = roll;
                ResetEdit();
                Render(true);
                NextStep.Text = "✓  " + (update ? UiText.Artifacts.Updated : UiText.Artifacts.Added)
                    + "  ·  " + Stat(roll.Id) + "  ×" + roll.Count;
            };
            CancelEdit.Click += (_, _) => { ResetEdit(); Render(false); };
            Generate.Click += (_, _) =>
            {
                page.ApplyBuild(build);
                if (Keyboard.Modifiers == ModifierKeys.None)
                    NextStep.Text = UiText.Artifacts.ReadyReviewTheActionBelowThenPress;
            };
            Builder.Click += (_, _) => page.OpenCharacterBuilder();
            Presets.Click += (_, _) => OpenPresets();
            SetupPicker();
            SetupTargets();
            Render(false);
        }

        private void SetupSlots()
        {
            // The game's numeric slot order differs from the player's equipment order.
            foreach (int slot in new[] { 4, 2, 5, 1, 3 })
            {
                var label = slotLabels[slot - 1];
                var image = slotIcons[slot] = new StudioIcon { Fallback = BuiltInImages.Artifact(slot), Width = 41, Height = 41 };
                var panel = new StackPanel();
                panel.Children.Add(image);
                panel.Children.Add(new TextBlock
                {
                    Text = label.Split(' ')[0], FontSize = 12, Margin = new Thickness(0,3,0,0),
                    TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
                });
                var button = new Button { Content = panel, ToolTip = label, Padding = new Thickness(2,6,2,6), Margin = new Thickness(3,0,3,0) };
                AutomationProperties.SetName(button, label);
                button.Click += (_, _) => { build.Slot = slot; SelectSet(build.SetId, true); };
                slotButtons[slot] = button;
                Slots.Children.Add(button);
            }
        }

        private void SetupStars()
        {
            for (int i = 1; i <= 5; i++)
            {
                int star = i;
                var button = new Button
                {
                    Content = "★", Padding = new Thickness(0), FontSize = 19, ToolTip = star + " ★",
                    FontFamily = new FontFamily("Segoe UI Symbol")
                };
                AutomationProperties.SetName(button, star + " ★");
                button.Click += (_, _) =>
                {
                    build.Stars = star;
                    if (editing < 0) SelectRoll();
                    Render(true);
                };
                Stars.Children.Add(button);
            }
        }

        private static int ReadNumber(TextBox box, int min, int max, int fallback)
        {
            if (!int.TryParse(box.Text, out int n)) n = fallback;
            return Math.Min(max, Math.Max(min, n));
        }

        private static void BindNumber(TextBox box, Button minus, Button plus, int min, int max, Action<int> commit)
        {
            void UpdateButtons()
            {
                bool valid = int.TryParse(box.Text, out var value);
                minus.IsEnabled = !valid || value > min;
                plus.IsEnabled = !valid || value < max;
            }
            box.TextChanged += (_, _) => UpdateButtons();
            UpdateButtons();
            void Set(int offset)
            {
                int n = Math.Max(min, Math.Min(max, ReadNumber(box, min, max, min) + offset));
                box.Text = n.ToString();
                commit(n);
            }
            minus.Click += (_, _) => Set(-1);
            plus.Click += (_, _) => Set(1);
            box.LostKeyboardFocus += (_, _) => Set(0);
            box.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                Set(0);
            };
        }

        private void UpdateRollPreview()
        {
            if (build.MainId == 0 || selectedRoll == 0) return;
            if (!int.TryParse(Count.Text, out var count) || count < 1 || count > 1000)
            {
                RollPreview.Text = UiText.Artifacts.EnterAWholeNumberFrom1To;
                return;
            }
            string value = Value(selectedRoll);
            bool percent = value.EndsWith("%", StringComparison.Ordinal);
            string amount = value.TrimStart('+').TrimEnd('%').Replace(',', '.');
            string total = "";
            if (!(selectedRoll == 961010 && percent) &&
                decimal.TryParse(amount, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
                total = (ArtifactRolls.Value(selectedRoll).HasValue ? "  =  +" : "  ≈  +")
                    + ArtifactRolls.Format(number * count, percent);
            RollPreview.Text = count == 1
                ? UiText.Artifacts.OneRollAddsTheValueOnceRaise
                : $"{selectedStat}  {value}  ×  {count}{total}";
        }

        private void SelectSet(int setId, bool publish)
        {
            build.SetId = setId;
            if (build.AvailableStars(build.Slot).Length == 0)
                build.Slot = GameData.Artifacts.Ids.First(id => id / 1000 == setId) / 10 % 10;
            var available = build.AvailableStars(build.Slot);
            if (!available.Contains(build.Stars)) build.Stars = available.Max();
            ResetEdit();
            if (publish) Render(true);
        }

        private void SelectRoll()
        {
            var ids = stats[selectedStat];
            selectedRoll = ids.LastOrDefault(id => id / 100000 == build.Stars);
            if (selectedRoll == 0) selectedRoll = ids.First();
        }

        private void ResetEdit()
        {
            matching = false;
            editing = -1;
            Count.Text = "1";
            SelectRoll();
        }

        private static void SetChoice(Button button, string text)
        {
            var content = new DockPanel();
            var arrow = new TextBlock { Text = "⌄", Margin = new Thickness(5,0,0,0) };
            DockPanel.SetDock(arrow, Dock.Right);
            content.Children.Add(arrow);
            content.Children.Add(new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis });
            button.Content = content;
            button.ToolTip = text;
            AutomationProperties.SetName(button, text);
        }

        private void Render(bool publish)
        {
            if (disposed) return;
            PartType.Text = slotLabels[build.Slot - 1];
            PartName.Text = build.PartName;
            PieceArt.Fallback = BuiltInImages.Artifact(build.Slot);
            PieceArt.IconKey = "Artifact/" + build.ItemId;
            GroupName.Text = GameData.ArtifactCats[build.SetId];
            ItemNumber.Text = "ID " + build.ItemId;
            Rarity.Text = new string('★', build.Stars);
            Level.Text = build.Level.ToString();
            MaxLevel.IsEnabled = build.Level < page.MaxLevel;
            Enhancement.Text = "+" + (build.Level - page.MinLevel);
            Hero.Background = new LinearGradientBrush(Color.FromRgb(28, 39, 64), build.Stars switch
            {
                5 => Color.FromRgb(166, 108, 54),
                4 => Color.FromRgb(127, 93, 159),
                3 => Color.FromRgb(61, 127, 161),
                _ => Color.FromRgb(65, 129, 115)
            }, 22);
            foreach (var pair in slotButtons)
            {
                bool selected = pair.Key == build.Slot;
                var ranks = build.AvailableStars(pair.Key);
                pair.Value.IsEnabled = ranks.Length > 0;
                slotIcons[pair.Key].IconKey = ranks.Length == 0 ? null :
                    "Artifact/" + ArtifactBuild.ResolveId(build.SetId, ranks.Contains(build.Stars) ? build.Stars : ranks.Max(), pair.Key);
                pair.Value.SetResourceReference(BackgroundProperty, selected ? "Selection" : "Paper");
                pair.Value.BorderBrush = selected ? Brushes.DarkGoldenrod : Brushes.Transparent;
            }
            var available = build.AvailableStars(build.Slot);
            for (int i = 0; i < Stars.Children.Count; i++)
            {
                var star = (Button)Stars.Children[i];
                star.IsEnabled = available.Contains(i + 1);
                star.Foreground = i < build.Stars ? Brushes.Goldenrod : Brushes.SlateGray;
            }

            SetChoice(PickSet, GroupName.Text);
            SetChoice(PickMain, MainName(build.MainId));
            SetChoice(PickStat, selectedStat);
            SetChoice(PickValue, Value(selectedRoll));
            PickValue.ToolTip = $"{selectedStat} {Value(selectedRoll)}  ·  {selectedRoll}";
            var random = build.MainId == 0;
            Hero.ToolTip = LoadoutStats.Detail(build);
            PrimaryStat.Text = random ? RandomMain : MainLabel.Text + "    " + MainName(build.MainId);
            AddRoll.Content = editing < 0 ? UiText.Artifacts.AddSubstat
                                          : UiText.Artifacts.UpdateSubstat;
            CancelEdit.Visibility = editing < 0 ? Visibility.Collapsed : Visibility.Visible;
            RandomInfo.Visibility = random ? Visibility.Visible : Visibility.Collapsed;
            SubEditor.Visibility = random ? Visibility.Collapsed : Visibility.Visible;
            SubEditor.IsEnabled = !random;
            Clear.IsEnabled = !random || build.Rolls.Count > 0;
            RenderTarget();
            Generate.IsEnabled = Presets.IsEnabled = editing < 0 && !matching;
            UpdateRollPreview();
            RollRows.Children.Clear();
            for (int i = 0; i < build.Rolls.Count; i++) RenderRoll(i);
            RollHint.Text = (random, build.Rolls.Count > 0) switch
            {
                (true, true) => UiText.Artifacts.SubstatsBelowAreInactiveUntilYouPick,
                (true, false) => UiText.Artifacts.TheGameWillRollAllStats,
                (false, false) => UiText.Artifacts.ContinueAsIsOrAddSubstatsOn,
                _ => UiText.Artifacts.SelectASubstatToEditItUse
            };
            NextStep.Text = matching ? UiText.Artifacts.ApplyTheCombinationOrReturnToManual
                : editing >= 0
                ? UiText.Artifacts.UpdateOrCancelYourEditFirst
                : UiText.Artifacts.ReviewTheArtifactThenPrepareItBelow;
            if (publish) page.ApplyBuild(build);
        }

        private void RenderRoll(int index)
        {
            var roll = build.Rolls[index];
            var row = new DockPanel { Margin = new Thickness(0,2,0,2) };
            var remove = new Button { Content = "✕", ToolTip = UiText.Common.Remove, Padding = new Thickness(7) };
            DockPanel.SetDock(remove, Dock.Right);
            remove.Click += (_, _) =>
            {
                build.Rolls.RemoveAt(index);
                ResetEdit();
                Render(true);
                NextStep.Text = UiText.Artifacts.SubstatRemoved + "  ·  " + Stat(roll.Id);
            };
            row.Children.Add(remove);
            string label = Stat(roll.Id) + " " + Value(roll.Id) + "   ×" + roll.Count;
            var edit = new Button
            {
                Content = new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis },
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(8,5,8,5), ToolTip = $"{roll.Id}   ·   {label}"
            };
            edit.SetResourceReference(BackgroundProperty, editing == index ? "Selection" : "Paper");
            edit.IsEnabled = build.MainId != 0;
            edit.Click += (_, _) =>
            {
                editing = index;
                selectedStat = Stat(roll.Id);
                selectedRoll = roll.Id;
                Count.Text = roll.Count.ToString();
                Render(false);
                AddRoll.BringIntoView();
            };
            row.Children.Add(edit);
            RollRows.Children.Add(row);
        }

        private sealed class Choice
        {
            internal Choice(int id, string text, string note = null, bool removable = false)
            {
                Id = id;
                Text = text;
                Note = note ?? id.ToString();
                CanRemove = removable ? Visibility.Visible : Visibility.Collapsed;
            }
            internal int Id { get; }
            public string Text { get; }
            public string Note { get; }
            public Visibility CanRemove { get; }
            public string IconKey { get; set; }
            public ImageSource Fallback { get; set; }
            public Visibility IconVisibility => IconKey == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private Choice PieceChoice(int id, string text, int itemId, string note = null, bool removable = false)
        {
            return new Choice(id, text, note, removable)
            {
                IconKey = itemId > 0 ? "Artifact/" + itemId : null,
                Fallback = BuiltInImages.Artifact(itemId / 10 % 10)
            };
        }

        private IEnumerable<Choice> SetOptions()
        {
            // Match the slot that SelectSet will equip, including circlet-only sets.
            var sets = GameData.Artifacts.Ids.ToLookup(id => id / 1000);
            foreach (int id in GameData.ArtifactCats.Ids)
            {
                int slot = sets[id].Any(n => n / 10 % 10 == build.Slot)
                    ? build.Slot : sets[id].FirstOrDefault() / 10 % 10;
                int item = sets[id].Where(n => n / 10 % 10 == slot)
                    .OrderByDescending(n => n / 100 % 10 == build.Stars).ThenByDescending(n => n).FirstOrDefault();
                if (item != 0) yield return PieceChoice(id, GameData.ArtifactCats[id], item, SetNote(id));
            }
        }

        // The classic page resolves the highest available initial roll count.
        // A matching lower ID may locate the piece but is not the ID it will emit.
        // These sets carry disableFilter in ReliquarySetExcelConfigData. Keep
        // their locally available pieces selectable for custom servers.
        private static string SetNote(int set) => set is 78 or 86 or 99
            ? UiText.Artifacts.SpecialSet + $"  {set}"
            : UiText.Artifacts.Set + $"  {set}";

        private void ChooseSet()
        {
            Choose(SetLabel.Text, SetOptions(), id =>
            {
                if (id >= 1000)
                {
                    build.Slot = id / 10 % 10;
                    build.Stars = id / 100 % 10;
                    build.SourceId = 0;
                    id /= 1000;
                }
                SelectSet(id, true);
            }, hint: UiText.Artifacts.SearchBySetPieceOrIDPiece);
            choosingSet = true;
        }

        private IEnumerable<Choice> PieceResults(string query)
        {
            bool byId = int.TryParse(query, out int requested);
            var matches = GameData.Artifacts.Ids.GroupBy(id => id / 10)
                .Where(g => byId ? g.Contains(requested) : g.Any(id =>
                    GameData.Artifacts[id].IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0))
                .OrderByDescending(g => g.Key / 10 % 10 == build.Stars);
            foreach (var group in matches)
            {
                int id = group.Last();
                if (id <= 0 || GameData.ArtifactCats[id / 1000] == ItemMap.EmptyName) continue;
                string note = byId && requested != id ? $"{requested} → {id}" : $"{id / 100 % 10}★   ID {id}";
                yield return PieceChoice(id, GameData.Artifacts[id] + "  ·  " + GameData.ArtifactCats[id / 1000], id,
                    note);
            }
        }

        private static IEnumerable<Choice> Entries(ItemMap map) => map.Ids.Select(id => new Choice(id, map[id]));

        private IEnumerable<Choice> PrimaryOptions()
        {
            // Keep every ID reachable, including custom main stats for private servers.
            yield return new Choice(0, RandomMain, "—");
            int group = build.Slot switch { 1 => 15, 5 => 10, _ => build.Slot + 10 };
            foreach (var item in Entries(GameData.ArtifactMainAttribution).OrderByDescending(it => it.Id / 1000 == group))
                yield return item;
        }

        private Choice[] choices;
        private bool choosingSet;
        private Action<int> accept;
        private IInputElement previousFocus;

        private void SetupPicker()
        {
            Shade.MouseLeftButtonDown += (_, _) => HidePicker();
            Close.Click += (_, _) => HidePicker();
            Filter.TextChanged += (_, _) => FilterOptions();
            Filter.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Down && e.Key != Key.Up) return;
                e.Handled = true;
                Options.SelectedIndex = Math.Min(Options.Items.Count - 1, Math.Max(0, Options.SelectedIndex + (e.Key == Key.Down ? 1 : -1)));
                if (Options.SelectedItem != null) Options.ScrollIntoView(Options.SelectedItem);
            };
            Picker.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) { e.Handled = true; HidePicker(); }
                if (e.Key != Key.Enter || Keyboard.FocusedElement is Button) return;
                e.Handled = true;
                if (Save.IsVisible && Filter.IsKeyboardFocused) SavePreset();
                else AcceptChoice();
            };
            RowActivation.Bind(Options, AcceptChoice);
            Save.Click += (_, _) => SavePreset();
        }

        private void AcceptChoice()
        {
            if (Options.SelectedItem is not Choice item) return;
            HidePicker();
            accept(item.Id);
        }

        private void Choose(string title, IEnumerable<Choice> items, Action<int> onAccept, bool saving = false, string hint = null)
        {
            choosingSet = false;
            choices = items.ToArray();
            accept = onAccept;
            PickerTitle.Text = title;
            PickerHint.Text = saving ? UiText.Artifacts.EnterANameToSaveThisPiece : hint;
            PickerHint.Visibility = string.IsNullOrEmpty(PickerHint.Text) ? Visibility.Collapsed : Visibility.Visible;
            Save.Visibility = saving ? Visibility.Visible : Visibility.Collapsed;
            NoItems.Text = saving ? UiText.Artifacts.EnterANameAndSaveThisBuild
                                  : Localization.LocalizationService.WorkbenchText("NoResults");
            TextField.SetHint(Filter, saving ? UiText.Artifacts.NameOrSearch
                                     : Localization.LocalizationService.WorkbenchText("Filter"));
            Filter.Clear();
            FilterOptions();
            if (Picker.Visibility != Visibility.Visible) previousFocus = Keyboard.FocusedElement;
            Picker.Visibility = Visibility.Visible;
            Filter.Focus();
        }

        private void FilterOptions()
        {
            string query = Filter.Text.Trim();
            var matches = choices.Where(c =>
                c.Text.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0 || c.Note.Contains(query));
            if (choosingSet && query.Length > 0) matches = matches.Concat(PieceResults(query));
            if (choosingSet)
            {
                bool trial = int.TryParse(query, out int id) && (id is 20002 or 20004 || id is >= 23300 and <= 24825);
                NoItems.Text = trial ? UiText.Artifacts.TheLocalListExcludesThisIDTry
                    : Localization.LocalizationService.WorkbenchText("NoResults");
            }
            Options.ItemsSource = matches.ToArray();
            NoItems.Visibility = Options.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (Options.Items.Count > 0)
            {
                Options.SelectedIndex = 0;
                Options.ScrollIntoView(Options.SelectedItem);
            }
        }

        private void HidePicker()
        {
            Picker.Visibility = Visibility.Collapsed;
            if (previousFocus != null) Keyboard.Focus(previousFocus);
        }

        private static readonly string PresetPath = Common.GetAppDataFile("ArtifactBuilds.json");
        private List<ArtifactBuild> presets;
        private Core.Storage.EditorFile presetFile;

        private void OpenPresets()
        {
            try
            {
                var data = File.Exists(PresetPath) ? File.ReadAllText(PresetPath) : null;
                presets = data == null ? new List<ArtifactBuild>() : JsonConvert.DeserializeObject<List<ArtifactBuild>>(data);
                if (presets == null || presets.Any(p => string.IsNullOrWhiteSpace(p?.Name))) throw new InvalidDataException();
                presetFile = new Core.Storage.EditorFile();
                if (data != null) presetFile.Accept(PresetPath, data);
                Choose(Presets.Content.ToString(), presets.Select((p, i) => PieceChoice(i, p.Name, p.ItemId, $"★{p.Stars}  +{p.Level}", true)), index =>
                {
                    if (!presets[index].Available)
                    {
                        MessageBox.Show(UiText.Artifacts.SomeIDsAreMissingInTheCurrent, Strings.Error);
                        return;
                    }
                    build = presets[index].Copy();
                    build.Level = Math.Max(page.MinLevel, Math.Min(page.MaxLevel, build.Level));
                    ResetEdit();
                    Render(true);
                    NextStep.Text = UiText.Artifacts.Loaded + "  ·  " + build.Name;
                }, true);
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, Strings.Error); }
        }

        private void SavePreset()
        {
            string name = Filter.Text.Trim();
            if (name.Length == 0) name = build.PartName + "  ★" + build.Stars;
            int existing = presets.FindIndex(p => string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase));
            if (existing >= 0 && !Confirm(UiText.Artifacts.Overwrite, name)) return;
            var next = new List<ArtifactBuild>(presets);
            if (existing >= 0) next.RemoveAt(existing);
            var copy = build.Copy();
            copy.Name = name;
            next.Insert(0, copy);
            if (Persist(next)) NextStep.Text = UiText.Common.Saved + "  ·  " + name;
        }

        private void RemovePreset(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            var choice = (Choice)((Button)sender).DataContext;
            if (!Confirm(UiText.Artifacts.Delete, choice.Text)) return;
            var next = new List<ArtifactBuild>(presets);
            next.RemoveAt(choice.Id);
            if (Persist(next)) OpenPresets();
        }

        private bool Confirm(string action, string name) => MessageBox.Show($"{action}  “{name}” ?",
            Presets.Content.ToString(), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

        private bool Persist(List<ArtifactBuild> next)
        {
            try
            {
                if (presetFile.Conflicts(PresetPath) && MessageBox.Show(UiText.Wishes.OverwriteDifferentContentOnDisk +
                    Environment.NewLine + PresetPath, Presets.Content.ToString(), MessageBoxButton.YesNo,
                    MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                    return false;
                presetFile.Save(PresetPath, JsonConvert.SerializeObject(next, Formatting.Indented));
                presets = next;
                HidePicker();
                return true;
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, Strings.Error); return false; }
        }

        public void Dispose()
        {
            disposed = true;
            StudioIcon.Detach(this);
        }
    }
}

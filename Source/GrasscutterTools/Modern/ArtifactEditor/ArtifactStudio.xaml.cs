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
        private readonly Workbench owner;
        private bool native, basic;
        private bool Exact => native && !basic && RandomArtifact.IsChecked != true;
        private int RollBudget => ShenArtifacts.RollBudget(build);
        private int LevelCap => Exact ? ArtifactBuild.MaxLevel(build.Stars) : page.MaxLevel;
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

        internal ArtifactStudio(PageGiveArtifact page, Workbench owner = null)
        {
            this.page = page;
            this.owner = owner;
            native = owner?.Capabilities.NativeOnly == true;
            basic = owner?.Capabilities.CustomArtifacts == false;
            InitializeComponent();
            StudioIcon.Attach(this);
            SetLabel.Text = UiText.Artifacts.ChooseASetAndSlot;
            StarsLabel.Text = UiText.Artifacts.Rarity;
            MainLabel.Text = UiText.Artifacts.MainStat;
            ValueLabel.Text = UiText.Artifacts.ValuePerRoll;
            CountLabel.Text = UiText.Artifacts.Rolls;
            RandomHint.Text = UiText.Artifacts.ToAddYourOwnSubstatsOpenRandom;
            Clear.Content = UiText.Artifacts.ResetStats;
            RandomArtifactLabel.Text = UiText.Catalog.ArtifactRandomBasic;
            RandomArtifact.Checked += (_, _) => Render(false);
            RandomArtifact.Unchecked += (_, _) => Render(false);
            PickInitial.Click += (_, _) => Choose(UiText.Catalog.ArtifactInitial, InitialOptions(), id =>
            {
                build.SourceId = id;
                Render(true);
            });
            EditPresetLabel.Text = UiText.Catalog.EditLocalStats;
            EditPreset.Checked += (_, _) => Render(false);
            EditPreset.Unchecked += (_, _) => Render(false);
            Generate.ToolTip = GameActions.ActionHint;
            Presets.Content = UiText.Artifacts.SaveLoad;
            CancelEdit.Content = UiText.Common.Cancel;
            Save.Content = UiText.Artifacts.SaveCurrent;
            AutomationProperties.SetName(Count, CountLabel.Text);
            build = ReadDraft();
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
            Level.TextChanged += (_, _) =>
            {
                if (Exact) UpdatePreparation();
            };
            BindNumber(Count, CountMinus, CountPlus, 1, 1000, _ => { });
            Count.TextChanged += (_, _) => UpdateRollPreview();
            MaxLevel.Click += (_, _) => { build.Level = LevelCap; Render(true); };
            PickSet.Click += (_, _) => ChooseSet();
            PickMain.Click += (_, _) => Choose(MainLabel.Text, PrimaryOptions(), id =>
            {
                build.MainId = id;
                if (id == 0) ResetEdit();
                Render(true);
            }, hint: Exact ? null : UiText.Artifacts.StatsForThisSlotComeFirstRandom);
            PickStat.Click += (_, _) => Choose(SubLabel.Text, StatOptions(), id =>
            {
                TargetValue.Clear();
                selectedStat = Stat(id);
                SelectRoll();
                Render(false);
            });
            PickValue.Click += (_, _) => Choose(selectedStat, stats[selectedStat]
                .Where(id => !Exact || ShenArtifacts.SubAllowed(build, id))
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
                if (build.MainId == 0 || !AddRoll.IsEnabled) return;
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
                if (CapabilitiesChanged)
                {
                    RefreshCapabilities();
                    return;
                }
                if (!Generate.IsEnabled) return;
                if (Exact)
                {
                    if (!int.TryParse(Level.Text, out var level) || level != build.Level) return;
                    owner.PrepareShenArtifact(build.Copy());
                }
                else if (native)
                    owner.PrepareAction(new GameOperation { Kind = OperationKind.Artifact, Id = build.ItemId });
                else page.ApplyBuild(build);
                if (Keyboard.Modifiers == ModifierKeys.None)
                    NextStep.Text = UiText.Artifacts.ReadyReviewTheActionBelowThenPress;
            };
            Builder.Click += (_, _) => page.OpenCharacterBuilder();
            Presets.Click += (_, _) => OpenPresets();
            SetupPicker();
            SetupTargets();
            Render(false);
        }

        private ArtifactBuild ReadDraft() =>
            native && owner.BasicArtifactDraft != null ? owner.BasicArtifactDraft.Copy() : page.ReadBuild();

        private bool CapabilitiesChanged => owner != null &&
            (native != owner.Capabilities.NativeOnly || basic != !owner.Capabilities.CustomArtifacts);

        internal void RefreshCapabilities()
        {
            if (disposed || !CapabilitiesChanged) return;
            if (Picker.Visibility == Visibility.Visible) HidePicker();
            native = owner.Capabilities.NativeOnly;
            basic = !owner.Capabilities.CustomArtifacts;
            build = ReadDraft();
            SelectSet(build.SetId, false);
            EditPreset.IsChecked = false;
            RandomArtifact.IsChecked = false;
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
                    if (native && build.SourceId != build.ItemId) build.SourceId = 0;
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

        private void BindNumber(TextBox box, Button minus, Button plus, int min, int max, Action<int> commit)
        {
            void UpdateButtons()
            {
                bool valid = int.TryParse(box.Text, out var value);
                minus.IsEnabled = !valid || value > min;
                plus.IsEnabled = !valid || value < (box == Level ? LevelCap : max);
            }
            box.TextChanged += (_, _) => UpdateButtons();
            UpdateButtons();
            void Set(int offset)
            {
                if (Exact && offset == 0)
                {
                    if (int.TryParse(box.Text, out var value)) commit(value);
                    return;
                }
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
            bool valid = int.TryParse(Count.Text, out var count) && count is >= 1 and <= 1000;
            AddRoll.IsEnabled = !Exact || valid && ShenArtifacts.SubAllowed(build, selectedRoll);
            CountPlus.IsEnabled = !valid || count < 1000;
            if (Exact)
            {
                string issue = CheckRollBudget(false, count, out int remaining);
                CountPlus.IsEnabled = remaining > 0 && count < remaining;
                if (issue != null)
                {
                    AddRoll.IsEnabled = false;
                    RollPreview.Text = issue;
                    return;
                }
            }
            if (!valid)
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

        // Manual edits replace one row. A target value replaces every tier of the selected stat.
        private string CheckRollBudget(bool replaceStat, int count, out int remaining)
        {
            var groups = new HashSet<int> { selectedRoll / 10 % 100 };
            long used = 0;
            for (int i = 0; i < build.Rolls.Count; i++)
            {
                var roll = build.Rolls[i];
                if (replaceStat ? Stat(roll.Id) == selectedStat : i == editing) continue;
                groups.Add(roll.Id / 10 % 100);
                used += roll.Count;
            }
            int required = Math.Min(4, RollBudget);
            // Reserve a roll for each missing stat, including when editing several tiers of one stat.
            int reserve = Math.Max(0, required - groups.Count);
            remaining = (int)Math.Max(0, RollBudget - used - reserve);
            if (groups.Count > 4) return UiText.Catalog.ArtifactTooManyStats;
            if (used >= RollBudget) return UiText.Artifacts.SelectASubstatToEditItUse;
            if (count > remaining && reserve > 0)
                return UiText.Catalog.ArtifactDistinctStats(required, groups.Count);
            return count > remaining
                ? UiText.Catalog.ArtifactRollBudget(build.ItemId % 10, build.Level / 4, RollBudget, used + count) : null;
        }

        private IEnumerable<Choice> StatOptions()
        {
            foreach (var stat in stats)
            {
                int id = Exact ? stat.Value.FirstOrDefault(candidate => ShenArtifacts.SubAllowed(build, candidate)) : stat.Value[0];
                if (id != 0) yield return new Choice(id, stat.Key);
            }
        }

        private void SelectSet(int setId, bool publish)
        {
            build.SetId = setId;
            if (build.AvailableStars(build.Slot).Length == 0)
                build.Slot = GameData.Artifacts.Ids.First(id => id / 1000 == setId) / 10 % 10;
            var available = build.AvailableStars(build.Slot);
            if (!available.Contains(build.Stars)) build.Stars = available.Max();
            if (publish && native && build.SourceId != build.ItemId) build.SourceId = 0;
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
            if (Exact && editing < 0 && !ShenArtifacts.SubAllowed(build, selectedRoll))
            {
                var availableStat = StatOptions().FirstOrDefault();
                if (availableStat != null)
                {
                    matching = false;
                    TargetValue.Clear();
                    selectedStat = Stat(availableStat.Id);
                    SelectRoll();
                }
            }
            PartType.Text = slotLabels[build.Slot - 1];
            PartName.Text = build.PartName;
            PieceArt.Fallback = BuiltInImages.Artifact(build.Slot);
            PieceArt.IconKey = "Artifact/" + build.ItemId;
            GroupName.Text = GameData.ArtifactCats[build.SetId];
            ItemNumber.Text = "ID " + build.ItemId;
            Rarity.Text = new string('★', build.Stars);
            Level.Text = build.Level.ToString();
            LevelLabel.Text = UiText.Artifacts.Level + $"  ·  {page.MinLevel}–{LevelCap}";
            Level.ToolTip = $"{page.MinLevel} – {LevelCap}";
            AutomationProperties.SetName(Level, LevelLabel.Text);
            MaxLevel.IsEnabled = build.Level != LevelCap;
            LevelPlus.IsEnabled = build.Level < LevelCap;
            bool basicGrant = native && !Exact;
            bool showStats = !basicGrant || basic && EditPreset.IsChecked == true;
            RandomArtifact.Visibility = native && !basic ? Visibility.Visible : Visibility.Collapsed;
            EditPreset.Visibility = basic ? Visibility.Visible : Visibility.Collapsed;
            PickInitial.Visibility = Exact ? Visibility.Visible : Visibility.Collapsed;
            if (Exact) SetChoice(PickInitial, InitialLabel(build.ItemId));
            LevelControls.Visibility = MainControls.Visibility = PickMain.Visibility =
                RollHint.Visibility = RollRows.Visibility = showStats ? Visibility.Visible : Visibility.Collapsed;
            Generate.Content = basicGrant ? UiText.Catalog.GiveBasicArtifact : UiText.Artifacts.PrepareArtifact;
            Enhancement.Text = showStats ? "+" + (build.Level - page.MinLevel) : "+0";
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
            var random = build.MainId == 0;
            string main = Exact && random ? UiText.Catalog.ArtifactChooseMain : MainName(build.MainId);
            SetChoice(PickMain, main);
            SetChoice(PickStat, selectedStat);
            SetChoice(PickValue, Value(selectedRoll));
            PickValue.ToolTip = $"{selectedStat} {Value(selectedRoll)}  ·  {selectedRoll}";
            Hero.ToolTip = !showStats ? UiText.Catalog.BasicArtifactNotice :
                Exact && random ? main : LoadoutStats.Detail(build);
            PrimaryStat.Text = !showStats ? UiText.Artifacts.TheGameWillRollAllStats :
                random ? main : MainLabel.Text + "    " + main;
            AddRoll.Content = editing < 0 ? UiText.Artifacts.AddSubstat
                                          : UiText.Artifacts.UpdateSubstat;
            CancelEdit.Visibility = editing < 0 ? Visibility.Collapsed : Visibility.Visible;
            SubLabel.Text = Exact ? UiText.Catalog.ArtifactSubstats : UiText.Artifacts.SubstatsOptional;
            if (Exact) SubLabel.Text += $"  ·  {build.Rolls.Sum(roll => (long)roll.Count)}/{RollBudget}";
            Count.ToolTip = CountLabel.Text + $"   ·   1 – {(Exact ? RollBudget : 1000)}";
            RandomInfo.Visibility = !Exact && showStats && random ? Visibility.Visible : Visibility.Collapsed;
            SubEditor.Visibility = showStats && !random ? Visibility.Visible : Visibility.Collapsed;
            SubEditor.IsEnabled = !random;
            PickValue.IsEnabled = !Exact || stats[selectedStat].Any(id => ShenArtifacts.SubAllowed(build, id));
            Clear.IsEnabled = !random || build.Rolls.Count > 0;
            Clear.ToolTip = Exact ? UiText.Artifacts.ResetStats : UiText.Artifacts.RandomizeTheMainStatAndClearSubstats;
            RenderTarget();
            RandomArtifact.IsEnabled = Presets.IsEnabled = EditPreset.IsEnabled = editing < 0 && !matching;
            UpdatePreparation();
            UpdateRollPreview();
            RollRows.Children.Clear();
            for (int i = 0; i < build.Rolls.Count; i++) RenderRoll(i);
            RollHint.Text = Exact && (random || build.Rolls.Count == 0) ? "" : (random, build.Rolls.Count > 0) switch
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
            // Saving a local preset on Open-Shen must never publish a GC command
            // or overwrite the custom artifact left in the classic editor.
            if (!publish) return;
            if (native) owner.BasicArtifactDraft = build.Copy();
            else page.ApplyBuild(build);
        }

        private void UpdatePreparation()
        {
            string error = null;
            if (Exact)
            {
                if (!int.TryParse(Level.Text, out int level)) error = UiText.Catalog.ArtifactLevelRange(build.Stars, LevelCap);
                else
                {
                    var draft = build;
                    if (level != build.Level)
                    {
                        draft = build.Copy();
                        draft.Level = level;
                    }
                    error = ShenArtifacts.Validate(draft, owner.ShenUid);
                }
            }
            Generate.IsEnabled = Presets.IsEnabled && error == null;
            BasicNotice.Text = native && !Exact
                ? UiText.Catalog.BasicArtifactNotice + (basic ? " " + UiText.Shen.LimitedCommands : "")
                : error;
            BasicNotice.Visibility = string.IsNullOrEmpty(BasicNotice.Text) ? Visibility.Collapsed : Visibility.Visible;
            NextStep.Visibility = error == null || editing >= 0 || matching ? Visibility.Visible : Visibility.Collapsed;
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
                    build.SourceId = Exact ? id : 0;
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
                int id = Exact && byId ? requested : group.Last();
                if (id <= 0 || GameData.ArtifactCats[id / 1000] == ItemMap.EmptyName) continue;
                string note = byId && requested != id ? $"{requested} → {id}" : $"{id / 100 % 10}★   ID {id}";
                yield return PieceChoice(id, GameData.Artifacts[id] + "  ·  " + GameData.ArtifactCats[id / 1000], id,
                    note);
            }
        }

        private static IEnumerable<Choice> Entries(ItemMap map) => map.Ids.Select(id => new Choice(id, map[id]));

        private static string InitialLabel(int id) => UiText.Catalog.ArtifactInitial + $"   ×{id % 10}";

        private IEnumerable<Choice> InitialOptions()
        {
            int group = build.ItemId / 10;
            return GameData.Artifacts.Ids.Where(id => id / 10 == group)
                .Select(id => new Choice(id, InitialLabel(id)));
        }

        private IEnumerable<Choice> PrimaryOptions()
        {
            // Keep every ID reachable, including custom main stats for private servers.
            if (!Exact) yield return new Choice(0, RandomMain, "—");
            int group = build.Slot switch { 1 => 15, 5 => 10, _ => build.Slot + 10 };
            foreach (var item in Entries(GameData.ArtifactMainAttribution).OrderByDescending(it => it.Id / 1000 == group))
                if (!Exact || ShenArtifacts.MainAllowed(build, item.Id)) yield return item;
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
                        WorkbenchDialog.Ask(Window.GetWindow(this), UiText.Artifacts.SomeIDsAreMissingInTheCurrent, Strings.Error);
                        return;
                    }
                    build = presets[index].Copy();
                    if (!Exact) build.Level = Math.Max(page.MinLevel, Math.Min(page.MaxLevel, build.Level));
                    ResetEdit();
                    Render(true);
                    NextStep.Text = UiText.Artifacts.Loaded + "  ·  " + build.Name;
                }, true);
            }
            catch (Exception ex) { WorkbenchDialog.Ask(Window.GetWindow(this), ex.Message, Strings.Error); }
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

        private bool Confirm(string action, string name) => WorkbenchDialog.Ask(Window.GetWindow(this), $"{action}  “{name}” ?",
            Presets.Content.ToString(), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

        private bool Persist(List<ArtifactBuild> next)
        {
            try
            {
                if (presetFile.Conflicts(PresetPath) && WorkbenchDialog.Ask(Window.GetWindow(this), UiText.Wishes.OverwriteDifferentContentOnDisk +
                    Environment.NewLine + PresetPath, Presets.Content.ToString(), MessageBoxButton.YesNo,
                    MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                    return false;
                presetFile.Save(PresetPath, JsonConvert.SerializeObject(next, Formatting.Indented));
                presets = next;
                HidePicker();
                return true;
            }
            catch (Exception ex) { WorkbenchDialog.Ask(Window.GetWindow(this), ex.Message, Strings.Error); return false; }
        }

        public void Dispose()
        {
            disposed = true;
            StudioIcon.Detach(this);
        }
    }
}

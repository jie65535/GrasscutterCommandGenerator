// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using GrasscutterTools.Game;
using GrasscutterTools.Game.Drop;
using GrasscutterTools.Properties;
using GrasscutterTools.Utils;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;
using Row = GrasscutterTools.Modern.DropStudioFile.Entry;
using Strings = GrasscutterTools.Properties.Resources;

namespace GrasscutterTools.Modern
{
    internal partial class DropStudio : UserControl, IDisposable
    {
        private readonly Core.Storage.ServerDirectory server = Core.Storage.ServerDirectory.Current;
        private sealed class Choice
        {
            public Choice(int id, string name, bool isItem = false)
            {
                IsItem = isItem;
                Id = id;
                Name = name;
                Line = $"{id}:{name}";
            }

            public int Id { get; }
            private bool IsItem { get; }
            public string IconKey => IsItem ? StudioItems.IconKey(Id) : "Monster/" + Id;
            public string Name { get; }
            public string Line { get; }
            public int Count { get; set; }
            public Visibility Badge => Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            public override string ToString() => Line;
        }

        private sealed class DropView
        {
            internal DropView(Row entry) => Entry = entry;
            internal readonly Row Entry;
            private DropData Data => Entry.Data;
            public int ItemId => Data.ItemId;
            public string Name => StudioItems.Name(ItemId);
            public string IconKey => StudioItems.IconKey(ItemId);
            public string Description => Data.ToString();
            public string Amount => Data.MinCount == Data.MaxCount ? $"× {Data.MinCount}" : $"× {Data.MinCount}–{Data.MaxCount}";
            public string Range => $"{Data.MinWeight}–{Data.MaxWeight}";
            private static GridLength Weight(double value) => new(Math.Max(0, value), GridUnitType.Star);
            public GridLength Start => Weight(Data.MinWeight);
            public GridLength Span => Weight((double)Data.MaxWeight - Data.MinWeight);
            public GridLength End => Weight(10000.0 - Data.MaxWeight);
        }

        private readonly DropStudioLabels text = new();
        private readonly DispatcherTimer debounce = new() { Interval = TimeSpan.FromMilliseconds(150) };
        private DropStudioFile file = new();
        private Choice[] knownMonsters, monsters, items;
        private int[] ids = Array.Empty<int>();
        private Row[] clipboard = Array.Empty<Row>();
        private Window window;
        private string path;
        private bool refreshing, disposed, draft;
        private int monsterVersion, itemVersion;
        private const string Filter = "JSON (*.json)|*.json|*.*|*.*";
        private Row Current => (Drops.SelectedItem as DropView)?.Entry;

        public DropStudio()
        {
            InitializeComponent();
            StudioIcon.Attach(this);
            // Keep several rows visible even when the interval explanation wraps on a short screen.
            DropWorkspace.SizeChanged += (_, e) =>
                DropInputScroll.MaxHeight = Math.Max(80, e.NewSize.Height - 112);
            DataContext = text;
            Loaded += Start;
            Open.Click += (_, _) => ServerFileMenu.Open(Open, server.Drops, path,
                selected => { if (CanLeave()) _ = OpenFile(selected); }, Browse, text.FileLabel);
            Save.Click += (_, _) => SaveFile(false);
            SaveAs.Click += (_, _) => SaveFile(true);
            Undo.Click += (_, _) =>
            {
                file.Undo();
                if (file.Rules != null) ShowRules();
                else AfterEdit();
            };
            InitializeRules();
            Apply.Click += (_, _) => ApplyDraft();
            Revert.Click += (_, _) => { FillEditor(Current?.Data); UpdateActions(); };
            Copy.Click += (_, _) => CopyRows(false);
            CopyAll.Click += (_, _) => CopyRows(true);
            Paste.Click += (_, _) => { file.Upsert(ids, clipboard); AfterEdit(clipboard[0].Data.ItemId); };
            Delete.Click += (_, _) => { file.Remove(ids, new[] { Current }); AfterEdit(); };
            Clear.Click += (_, _) =>
            {
                if (Ask(text.ConfirmClear) != MessageBoxResult.Yes) return;
                file.Remove(ids, file.Common(ids));
                AfterEdit();
            };
            MonsterSearch.TextChanged += (_, _) => SearchChanged(true);
            ItemSearch.TextChanged += (_, _) => SearchChanged(false);
            Configured.Click += (_, _) => SearchChanged(true);
            debounce.Tick += (_, _) => Search();
            Targets.SelectionChanged += (_, e) =>
            {
                if (refreshing) return;
                if (draft && Ask(text.Discard) != MessageBoxResult.Yes)
                {
                    refreshing = true;
                    foreach (var item in e.AddedItems) Targets.SelectedItems.Remove(item);
                    foreach (var item in e.RemovedItems) Targets.SelectedItems.Add(item);
                    refreshing = false;
                    return;
                }
                draft = false;
                ShowDrops();
            };
            Inventory.SelectionChanged += (_, _) =>
            {
                if (!refreshing && Inventory.SelectedItem is Choice item) ItemId.Text = item.Id.ToString();
            };
            Drops.SelectionChanged += (_, e) =>
            {
                if (refreshing) return;
                if (draft && Current != null && Ask(text.Discard) != MessageBoxResult.Yes)
                {
                    refreshing = true;
                    Drops.SelectedItem = e.RemovedItems.Cast<DropView>().FirstOrDefault();
                    refreshing = false;
                    return;
                }
                if (Current != null) FillEditor(Current.Data);
                UpdateActions();
            };
            GiveItem.Click += (_, _) => { draft = true; UpdateActions(); };
            ShareItem.Click += (_, _) => { draft = true; UpdateActions(); };
            foreach (var field in new[] { ItemId, MinCount, MaxCount, MinWeight, MaxWeight })
                field.TextChanged += (_, _) =>
                {
                    if (refreshing) return;
                    draft = true;
                    UpdateActions();
                };
            IsEnabled = false;
        }

        private async void Start(object sender, RoutedEventArgs e)
        {
            Loaded -= Start;
            window = Window.GetWindow(this);
            if (window != null) window.Closing += Closing;
            Status.Text = text.Busy;
            await Task.Run(() =>
            {
                knownMonsters = GameData.Monsters.AllIds.Distinct().OrderBy(id => id)
                    .Select(id => new Choice(id, GameData.Monsters[id])).ToArray();
                items = StudioItems.Lines().Select(line => new Choice(ItemMap.ToId(line), line.Substring(line.IndexOf(':') + 1).Trim(), true)).ToArray();
            });
            if (disposed) return;
            monsters = knownMonsters;
            Inventory.ItemsSource = items;
            ItemCount.Text = items.Length.ToString("N0");
            var lastPath = server.Drops.FirstOrDefault();
            if (File.Exists(lastPath) && await OpenFile(lastPath)) return;
            if (disposed) return;
            ShowTargets(monsters, true);
            IsEnabled = true;
        }

        private bool filterTargets, filterItems;

        private void SearchChanged(bool targets)
        {
            if (refreshing) return;
            if (targets) { filterTargets = true; monsterVersion++; }
            else { filterItems = true; itemVersion++; }
            debounce.Stop();
            debounce.Start();
        }

        private static Choice[] Match(Choice[] source, string search)
        {
            if (search.Length == 0) return source;
            bool initials = Encoding.Default.CodePage == 936 && search.Any(c => c >= 'a' && c <= 'z');
            var matches = source.Where(it => UIUtil.Contains(it.Line, search, initials));
            if (int.TryParse(search, out int exact)) matches = matches.OrderByDescending(it => it.Id == exact);
            return matches.ToArray();
        }

        private async void Search()
        {
            debounce.Stop();
            var m = monsterVersion;
            var i = itemVersion;
            var mQuery = MonsterSearch.Text.Trim().ToLower();
            var iQuery = ItemSearch.Text.Trim().ToLower();
            var source = monsters;
            var matches = filterTargets ? Task.Run(() => Match(source, mQuery)) : null;
            var inventory = filterItems ? Task.Run(() => Match(items, iQuery)) : null;
            filterTargets = filterItems = false;
            if (matches != null)
            {
                var result = await matches;
                if (!disposed && m == monsterVersion && !draft) ShowTargets(result, false);
            }
            if (inventory != null)
            {
                var result = await inventory;
                if (disposed || i != itemVersion) return;
                Inventory.ItemsSource = result;
                NoItems.Visibility = result.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                ItemCount.Text = result.Length.ToString("N0");
            }
        }

        private Choice[] found;
        private void ShowTargets(Choice[] results, bool first)
        {
            found = results;
            refreshing = true;
            foreach (var monster in results) monster.Count = file.Count(monster.Id);
            var visible = Configured.IsChecked == true ? results.Where(x => x.Count > 0).ToArray() : results;
            var selected = new HashSet<int>(ids);
            Targets.ItemsSource = visible;
            Targets.Items.Refresh();
            Targets.UnselectAll();
            if (first)
                Targets.SelectedItem = visible.FirstOrDefault(x => x.Count > 0) ?? visible.FirstOrDefault();
            else
                foreach (var monster in visible.Where(x => selected.Contains(x.Id)))
                    Targets.SelectedItems.Add(monster);
            if (Targets.SelectedItem != null) Targets.ScrollIntoView(Targets.SelectedItem);
            MonsterCount.Text = visible.Length.ToString("N0");
            NoTargets.Visibility = visible.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            refreshing = false;
            ShowDrops();
        }

        private void ShowDrops(int preferred = 0)
        {
            ids = Targets.SelectedItems.Cast<Choice>().Select(x => x.Id).ToArray();
            var rows = file.Common(ids).Select(x => new DropView(x)).ToArray();
            refreshing = true;
            Drops.ItemsSource = rows;
            Drops.SelectedItem = rows.FirstOrDefault(x => x.ItemId == preferred) ?? rows.FirstOrDefault();
            if (Current != null) Drops.ScrollIntoView(Drops.SelectedItem);
            refreshing = false;
            if (!draft) FillEditor(Current?.Data);
            Heading.Text = ids.Length switch
            {
                0 => text.Drops,
                1 => ((Choice)Targets.SelectedItem).Name,
                _ => $"{text.Shared}  ·  {text.Monsters} × {ids.Length}"
            };
            DropCount.Text = $"{text.Drops}  ·  {rows.Length}";
            Subheading.Text = ids.Length > 1 ? text.Scope : ids.Length == 1 ? $"ID  {ids[0]}" : text.Select;
            Empty.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyText.Text = ids.Length == 0 ? text.Select : text.Empty;
            UpdateActions();
        }

        private void FillEditor(DropData? data)
        {
            refreshing = true;
            Inventory.SelectedIndex = -1;
            ItemId.Text = data?.ItemId.ToString() ?? "";
            MinCount.Text = data?.MinCount.ToString() ?? "1";
            MaxCount.Text = data?.MaxCount.ToString() ?? "1";
            MinWeight.Text = data?.MinWeight.ToString() ?? "0";
            MaxWeight.Text = data?.MaxWeight.ToString() ?? "10000";
            GiveItem.IsChecked = data != null && Current?.Give == true;
            ShareItem.IsChecked = data != null && Current?.Share == true;
            refreshing = draft = false;
        }

        private void UpdateActions()
        {
            Undo.IsEnabled = !draft && file.CanUndo;
            PathLabel.Text = path == null ? "Drop.json" : Path.GetFileName(path);
            PathLabel.ToolTip = path;
            Status.Text = file.Dirty || draft ? text.Unsaved : path == null ? text.New : UiText.Editors.FileLoaded;
            if (file.Rules != null)
            {
                UpdateRuleActions();
                return;
            }
            MonsterSearch.IsEnabled = Configured.IsEnabled = !draft;
            bool valid = int.TryParse(ItemId.Text.Split(':')[0], out int id) && id > 0;
            IntervalPreview.Visibility = ids.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (ids.Length > 0)
                ShowPreview(IntervalPreview, DropPreview.Legacy(MinCount.Text, MaxCount.Text, MinWeight.Text, MaxWeight.Text));
            ItemName.Text = valid ? StudioItems.Name(id) : text.Items;
            ItemPreview.IconKey = valid ? StudioItems.IconKey(id) : null;
            Apply.IsEnabled = ids.Length > 0 && valid;
            Revert.Visibility = draft ? Visibility.Visible : Visibility.Collapsed;
            Apply.Content = ids.Length > 1 ? $"{text.Apply}  × {ids.Length}" : text.Apply;
            Copy.IsEnabled = Delete.IsEnabled = !draft && Current != null;
            CopyAll.IsEnabled = Clear.IsEnabled = !draft && Drops.Items.Count > 0;
            Paste.IsEnabled = !draft && ids.Length > 0 && clipboard.Length > 0;
            Paste.Content = clipboard.Length == 0 ? text.Paste : $"{text.Paste} ({clipboard.Length})";
        }

        private static void ShowPreview(TextBlock block, (string Text, bool Warning) summary)
        {
            block.Text = summary.Text;
            block.SetResourceReference(TextBlock.ForegroundProperty, summary.Warning ? "WarningText" : "Accent");
        }

        private void CopyRows(bool all)
        {
            clipboard = all ? file.Common(ids).ToArray() : new[] { Current };
            UpdateActions();
        }

        private void AfterEdit(int preferred = 0)
        {
            if (Configured.IsChecked == true && ids.Any(id => file.Count(id) == 0))
            {
                ShowTargets(found, false);
                return;
            }
            if (Configured.IsChecked == true && found.Count(x => file.Count(x.Id) > 0) != Targets.Items.Count)
            {
                ShowTargets(found, false);
                return;
            }
            foreach (var monster in monsters) monster.Count = file.Count(monster.Id);
            refreshing = true;
            Targets.Items.Refresh();
            refreshing = false;
            ShowDrops(preferred);
        }

        private bool ApplyDraft()
        {
            if (ids.Length == 0 || !int.TryParse(ItemId.Text.Split(':')[0], out int id) || id <= 0 ||
                !int.TryParse(MinCount.Text, out int c1) || !int.TryParse(MaxCount.Text, out int c2) ||
                !int.TryParse(MinWeight.Text, out int w1) || !int.TryParse(MaxWeight.Text, out int w2) ||
                Math.Min(c1, c2) < 1 || Math.Max(c1, c2) > 1000000 || Math.Min(w1, w2) < 0 || Math.Max(w1, w2) > 10000)
            {
                WorkbenchDialog.Ask(window, ids.Length == 0 ? text.Select : text.Invalid, text.Drops, MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            var data = new DropData
            {
                ItemId = id, MinCount = Math.Min(c1, c2), MaxCount = Math.Max(c1, c2),
                MinWeight = Math.Min(w1, w2), MaxWeight = Math.Max(w1, w2)
            };
            var token = JObject.FromObject(data);
            if (GiveItem.IsChecked == true || Current?.Give == true) token["give"] = GiveItem.IsChecked == true;
            if (ShareItem.IsChecked == true || Current?.Share == true) token["share"] = ShareItem.IsChecked == true;
            file.Upsert(ids, new[] { new Row(token) }, Current);
            draft = false;
            AfterEdit(id);
            return true;
        }

        private async void Browse()
        {
            var dialog = new OpenFileDialog { InitialDirectory = server.DataFolder, FileName = path ?? "Drop.json", Filter = Filter };
            if (dialog.ShowDialog(window) == true && CanLeave()) await OpenFile(dialog.FileName);
        }

        private void TrackFile(bool saved = false) =>
            (window as StudioWindow)?.Document(path, () => draft || file.Dirty, () => !file.ExternallyChanged(path),
                p =>
                {
                    if (DropStudioFile.Read(p).Format != file.Format) throw new InvalidDataException();
                }, p => _ = OpenFile(p), saved);

        private async Task<bool> OpenFile(string selected)
        {
            IsEnabled = false;
            Status.Text = text.Busy;
            try
            {
                var loaded = await Task.Run(() => DropStudioFile.Read(selected));
                if (disposed) return false;
                file = loaded;
                path = selected;
                TrackFile();
                debounce.Stop();
                monsterVersion++;
                itemVersion++;
                filterTargets = filterItems = false;
                draft = false;
                bool structured = file.Rules != null;
                LegacyView.Visibility = structured ? Visibility.Collapsed : Visibility.Visible;
                RulesView.Visibility = structured ? Visibility.Visible : Visibility.Collapsed;
                ClearRules();
                if (structured)
                {
                    ShowRules();
                    return true;
                }
                if (!server.Bound) Settings.Default.DropJsonPath = selected;
                var custom = file.Ids.Except(knownMonsters.Select(x => x.Id)).Select(id => new Choice(id, ItemMap.EmptyName));
                monsters = custom.Concat(knownMonsters).ToArray();
                MonsterSearch.Clear();
                ItemSearch.Clear();
                Configured.IsChecked = false;
                ShowTargets(monsters, true);
                return true;
            }
            catch (Exception ex)
            {
                Error(ex);
                return false;
            }
            finally
            {
                IsEnabled = true;
                UpdateActions();
            }
        }

        private bool SaveFile(bool saveAs)
        {
            if (!ResolveDraft()) return false;
            try
            {
                var dest = path;
                if (saveAs || path == null)
                {
                    var dialog = new SaveFileDialog { InitialDirectory = server.DataFolder, FileName = path ?? "Drop.json", Filter = Filter, DefaultExt = ".json" };
                    if (dialog.ShowDialog(window) != true) return false;
                    dest = dialog.FileName;
                }
                if (string.Equals(path, dest, StringComparison.OrdinalIgnoreCase))
                {
                    bool changed = file.ExternallyChanged(dest);
                    if (!file.Dirty)
                    {
                        Status.Text = changed ? UiText.Editors.FileChangedOnDiskSaveAsA : UiText.Editors.FileUnchanged;
                        return !changed;
                    }
                    if (changed && Ask(text.Conflict) != MessageBoxResult.Yes) return false;
                }
                file.Write(dest);
                path = dest;
                if (!server.Bound && file.Rules == null) Settings.Default.DropJsonPath = path;
                UpdateActions();
                TrackFile(true);
                Status.Text = file.Rules == null ? UiText.Editors.FileSavedLocally : UiText.Settings.SavedRestart;
                return true;
            }
            catch (Exception ex)
            {
                Error(ex);
                return false;
            }
        }

        private void Error(Exception ex)
        {
            if (!disposed) WorkbenchDialog.Ask(window, ex.Message, Strings.Error, MessageBoxButton.OK, MessageBoxImage.Error);
        }

        private MessageBoxResult Ask(string message, bool canCancel = false) =>
            WorkbenchDialog.Ask(window, message, text.Drops, canCancel ? MessageBoxButton.YesNoCancel : MessageBoxButton.YesNo,
                MessageBoxImage.Question, canCancel ? MessageBoxResult.Cancel : MessageBoxResult.No);

        private bool ResolveDraft()
        {
            if (!draft) return true;
            switch (Ask(text.Draft, true))
            {
                case MessageBoxResult.Yes: return file.Rules != null ? ApplyRuleDraft() : ApplyDraft();
                case MessageBoxResult.No:
                    if (file.Rules != null) RenderFields();
                    else FillEditor(Current?.Data);
                    UpdateActions();
                    return true;
                default: return false;
            }
        }

        private bool CanLeave()
        {
            if (!ResolveDraft()) return false;
            return !file.Dirty || Ask(text.ConfirmSave, true) switch
            {
                MessageBoxResult.Yes => SaveFile(false),
                MessageBoxResult.No => true,
                _ => false
            };
        }

        private void Closing(object sender, CancelEventArgs e)
        {
            if (!e.Cancel) e.Cancel = !CanLeave();
        }

        private void HandleKeys(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                var search = Rules != null ? RuleSearch
                    : Inventory.IsKeyboardFocusWithin || ItemSearch.IsKeyboardFocused || draft ? ItemSearch : MonsterSearch;
                if (search.Focus()) { search.SelectAll(); e.Handled = true; }
                return;
            }
            var button = (Keyboard.Modifiers, e.Key) switch
            {
                (ModifierKeys.Control, Key.O) => Open,
                (ModifierKeys.Control, Key.S) => Save,
                (ModifierKeys.Control | ModifierKeys.Shift, Key.S) => SaveAs,
                (ModifierKeys.Control, Key.Enter) => file.Rules == null ? Apply : ApplyRule,
                (ModifierKeys.None, Key.Escape) when draft => file.Rules == null ? Revert : RevertRule,
                (ModifierKeys.Control, Key.Z) when !(e.OriginalSource is TextBox input && input.CanUndo) => Undo,
                (ModifierKeys.Control, Key.C) when file.Rules == null && e.OriginalSource is not TextBox => Copy,
                (ModifierKeys.Control, Key.V) when file.Rules == null && e.OriginalSource is not TextBox => Paste,
                (ModifierKeys.None, Key.Delete) when Drops.IsKeyboardFocusWithin => Delete,
                _ => null
            };
            if (button?.IsEnabled != true) return;
            e.Handled = true;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        public void Dispose()
        {
            disposed = true;
            StudioIcon.Detach(this);
            debounce.Stop();
            ruleDebounce.Stop();
            if (window != null) window.Closing -= Closing;
        }
    }
}

// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GrasscutterTools.Game;
using GrasscutterTools.Game.Activity;
using GrasscutterTools.Properties;
using GrasscutterTools.Utils;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Modern
{
    internal partial class ActivityStudio : UserControl, IDisposable
    {
        private readonly Core.Storage.ServerDirectory server = Core.Storage.ServerDirectory.Current;
        private sealed class Option
        {
            public int Id { get; set; }
            public string Name { get; set; }
            public string Group { get; set; }
        }

        private sealed class Entry
        {
            public JObject Json;
            public ActivityConfigItem Value;
            public string Name => Value.ActivityId + "  " + GameData.Activity[Value.ActivityId];
            public string Period => $"{Value.BeginTime:yyyy.MM.dd}  –  {Value.EndTime:yyyy.MM.dd}";
            public string State => Value.BeginTime > DateTime.Now ? UiText.Editors.Upcoming
                : Value.EndTime < DateTime.Now ? UiText.Editors.Ended
                : UiText.Editors.Active;
        }

        private readonly List<Option> options = new();
        private List<Entry> entries = new();
        private Entry selected;
        private bool filling, draft, modified;
        private string path, original;
        private Window host;
        private const string DefaultName = "ActivityConfig.json";

        internal ActivityStudio()
        {
            InitializeComponent();
            DateControls.Configure(Start);
            DateControls.Configure(End);
            Open.Content = UiText.Editors.OpenFile;
            Save.Content = UiText.Editors.SaveFile;
            SaveAs.Content = UiText.Editors.SaveAs;
            var hint = UiText.Editors.NameOrID;
            TextField.SetHint(Search, hint);
            AutomationProperties.SetName(Search, hint);
            IdLabel.Text = UiText.Editors.ActivityID;
            TypeLabel.Text = UiText.Editors.ActivityType;
            ScheduleLabel.Text = UiText.Editors.ScheduleID;
            ConditionLabel.Text = UiText.Editors.ConditionIDsCommaSeparated;
            StartLabel.Text = UiText.Editors.Starts;
            EndLabel.Text = UiText.Editors.Ends;
            Delete.Content = UiText.Common.Delete;
            Empty.Text = UiText.Editors.OpenAFileOrSelectAnActivity;
            Group.Items.Add(UiText.Editors.AllCategories);
            foreach (var pair in GameData.Activity)
            {
                Group.Items.Add(pair.Key);
                for (int i = 0; i < pair.Value.Count; i++)
                    options.Add(new Option { Id = pair.Value.Ids[i], Name = pair.Value.Names[i], Group = pair.Key });
            }
            Group.SelectedIndex = 0;
            Group.SelectionChanged += (_, _) => Filter();
            Search.TextChanged += (_, _) => Filter();
            NoMatchText.Text = UiText.Editors.NoMatchingActivities;
            ClearFilter.Content = UiText.Common.ClearFilters;
            ClearFilter.Click += (_, _) =>
            {
                Group.SelectedIndex = 0;
                Search.Clear();
                Search.Focus();
            };
            Catalog.SelectionChanged += (_, _) =>
            {
                if (filling || Catalog.SelectedItem is not Option option) return;
                if (LeaveDraft()) Show(entries.Find(e => e.Value.ActivityId == option.Id), option.Id);
                Catalog.SelectedItem = null;
            };
            Entries.SelectionChanged += (_, _) =>
            {
                if (filling || Entries.SelectedItem is not Entry entry) return;
                if (LeaveDraft()) Show(entry, entry.Value.ActivityId);
                else { filling = true; Entries.SelectedItem = selected; filling = false; }
            };
            foreach (var box in new[] { Id, Kind, Schedule, Conditions })
                box.TextChanged += (_, _) => Changed();
            foreach (var date in new[] { Start, End })
            {
                date.SelectedDateChanged += (_, _) => Changed();
                date.DateValidationError += (_, e) => Status.Text = e.Exception.Message;
            }
            void Shortcut(Button b, int days)
            {
                b.Content = days + UiText.Editors.Days;
                b.Click += (_, _) =>
                {
                    var first = Start.SelectedDate ?? DateTime.Today;
                    Start.SelectedDate = first;
                    End.SelectedDate = first > DateTime.MaxValue.AddDays(-days) ? DateTime.MaxValue.Date : first.AddDays(days - 1);
                };
            }
            Shortcut(Week,7); Shortcut(Fortnight,14); Shortcut(Month,30);
            Apply.Click += (_, _) => ApplyDraft();
            Delete.Click += (_, _) => Remove();
            Open.Click += (_, _) => Browse();
            Save.Click += (_, _) => Write(false);
            SaveAs.Click += (_, _) => Write(true);
            Loaded += (_, _) =>
            {
                if (host != null) return;
                host = Window.GetWindow(this);
                host.Closing += Closing;
                host.PreviewKeyDown += Keys;
                var file = server.Activity;
                if (File.Exists(file)) Read(file);
            };
            Filter();
            Show(null, options.FirstOrDefault()?.Id ?? 1);
        }

        private void Filter()
        {
            string text = Search.Text.Trim();
            var list = options.Where(o => (Group.SelectedIndex == 0 || o.Group == (string)Group.SelectedItem)
                && (text.Length == 0 || o.Id.ToString().Contains(text) || UIUtil.Contains(o.Name, text, true)))
                .OrderByDescending(o => o.Id.ToString() == text).ToList();
            Catalog.ItemsSource = list;
            NoMatch.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            AllTitle.Text = UiText.Editors.Activities + "   ·   " + list.Count;
        }

        private void Show(Entry entry, int id)
        {
            filling = true;
            selected = entry;
            Id.Text = id.ToString();
            Kind.Text = (entry?.Value.ActivityType ?? 0).ToString();
            Schedule.Text = (entry?.Value.ScheduleId ?? 0).ToString();
            Conditions.Text = string.Join(", ", entry?.Value.MeetCondList ?? new List<int>());
            Start.SelectedDate = entry?.Value.BeginTime.Date ?? DateTime.Today;
            End.SelectedDate = entry?.Value.EndTime.Date ?? DateTime.Today.AddMonths(1);
            Entries.ItemsSource = entries.OrderBy(e => e.Value.BeginTime).ToList();
            Entries.SelectedItem = entry;
            if (entry != null) Entries.ScrollIntoView(entry);
            Empty.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ConfigTitle.Text = UiText.Editors.Schedule + "   ·   " + entries.Count;
            filling = draft = false;
            Status.Text = "";
            Refresh();
        }

        private void Changed()
        {
            if (filling) return;
            draft = true;
            Status.Text = "";
            Refresh();
        }

        private void Refresh()
        {
            bool valid = int.TryParse(Id.Text, out int id) && id > 0;
            ActivityName.Text = valid ? GameData.Activity[id] : IdLabel.Text;
            var days = (End.SelectedDate - Start.SelectedDate)?.Days + 1;
            Duration.Text = days > 0 ? $"{Start.SelectedDate:yyyy.MM.dd}  –  {End.SelectedDate:yyyy.MM.dd}    ·    {days}" + UiText.Editors.Days
                : UiText.Editors.CheckDates;
            bool update = selected?.Value.ActivityId == id;
            Apply.Content = update ? UiText.Editors.Update : UiText.Editors.AddToSchedule;
            Delete.IsEnabled = update;
            FileLabel.Text = (modified || draft ? "●   " : "") + Path.GetFileName(path ?? DefaultName);
            FileLabel.ToolTip = path ?? DefaultName;
        }

        private bool Error(string text) { Status.Text = text; return false; }

        private bool ApplyDraft()
        {
            if (!int.TryParse(Id.Text, out int id) || id <= 0 || !int.TryParse(Kind.Text, out int kind) || kind < 0 ||
                !int.TryParse(Schedule.Text, out int schedule) || schedule < 0)
                return Error(UiText.Editors.CheckActivityIDTypeAndScheduleID);
            var from = Start.SelectedDate;
            var to = End.SelectedDate;
            if (from == null || to == null || from > to) return Error(Duration.Text);
            var conditions = new List<int>();
            if (!string.IsNullOrWhiteSpace(Conditions.Text))
                foreach (string part in Conditions.Text.Split(',', '，'))
                {
                    if (!int.TryParse(part, out int v)) return Error(ConditionLabel.Text + "   ·   " + part);
                    conditions.Add(v);
                }
            var row = selected?.Value.ActivityId == id ? selected : null;
            if (row == null && entries.Any(e => e.Value.ActivityId == id))
                return Error(UiText.Editors.SelectTheExistingActivityInTheSchedule);
            var model = new ActivityConfigItem
            {
                ActivityId = id, ActivityType = kind, ScheduleId = schedule, MeetCondList = conditions,
                BeginTime = row?.Value.BeginTime.Date == from ? row.Value.BeginTime : from.Value.Date,
                EndTime = row?.Value.EndTime.Date == to ? row.Value.EndTime : to.Value.Date.AddHours(23).AddMinutes(59).AddSeconds(59)
            };
            if (row == null) { row = new Entry { Json = new JObject() }; entries.Add(row); }
            foreach (var prop in JObject.FromObject(model).Properties())
                row.Json[row.Json.Property(prop.Name, StringComparison.OrdinalIgnoreCase)?.Name ?? prop.Name] = prop.Value;
            row.Value = model;
            modified = true;
            Show(row, id);
            Status.Text = UiText.Editors.ScheduleUpdatedSaveTheFileToKeep;
            return true;
        }

        private MessageBoxResult Ask(string prompt, MessageBoxButton buttons) => WorkbenchDialog.Ask(host, prompt, host.Title, buttons, MessageBoxImage.Question,
            buttons == MessageBoxButton.YesNo ? MessageBoxResult.No : MessageBoxResult.Cancel);

        private void Remove()
        {
            if (selected == null || Ask(Delete.Content + "  “" + selected.Name + "” ?", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            entries.Remove(selected);
            modified = true;
            Show(null, selected.Value.ActivityId);
        }

        private bool LeaveDraft()
        {
            if (!draft) return true;
            var answer = Ask(UiText.Editors.ApplyThisDraftToTheSchedule, MessageBoxButton.YesNoCancel);
            return answer == MessageBoxResult.No || (answer == MessageBoxResult.Yes && ApplyDraft());
        }

        private bool LeaveFile()
        {
            if (!draft && !modified) return true;
            var answer = Ask(UiText.Editors.SaveChangesToThisFile, MessageBoxButton.YesNoCancel);
            return answer == MessageBoxResult.No || (answer == MessageBoxResult.Yes && Write(false));
        }

        private void Browse()
        {
            var dialog = new OpenFileDialog { InitialDirectory = server.DataFolder, Filter = "ActivityConfig (*.json)|*.json|*.*|*.*" };
            if (dialog.ShowDialog(host) == true && LeaveFile()) Read(dialog.FileName);
        }

        private static List<Entry> ParseRows(string json)
        {
            using var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None };
            var array = JArray.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            while (reader.Read())
                if (reader.TokenType != JsonToken.Comment) throw new InvalidDataException(DefaultName);
            return array.Select(j =>
            {
                if (j is not JObject obj || obj.GetValue("activityId", StringComparison.OrdinalIgnoreCase) == null)
                    throw new InvalidDataException("activityId");
                return new Entry { Value = obj.ToObject<ActivityConfigItem>(), Json = obj };
            }).ToList();
        }

        private void TrackFile(bool saved = false) =>
            (host as StudioWindow)?.Document(path, () => modified || draft,
                () => File.ReadAllText(path) == original, p => ParseRows(File.ReadAllText(p)), Read, saved);

        private void Read(string file)
        {
            try
            {
                var json = File.ReadAllText(file);
                var rows = ParseRows(json);
                original = json;
                path = file;
                if (!server.Bound) Settings.Default.ActivityConfigJsonPath = file;
                entries = rows;
                TrackFile();
                modified = false;
                var first = entries.FirstOrDefault();
                Show(first, first?.Value.ActivityId ?? options.FirstOrDefault()?.Id ?? 1);
                Status.Text = UiText.Editors.FileLoaded;
            }
            catch (Exception ex) { Error(ex.Message); }
        }

        private bool Write(bool choose)
        {
            if (draft && !ApplyDraft()) return false;
            string file = path;
            if (choose || file == null)
            {
                var dialog = new SaveFileDialog { InitialDirectory = server.DataFolder, FileName = DefaultName, Filter = "ActivityConfig (*.json)|*.json", DefaultExt = ".json" };
                if (dialog.ShowDialog(host) != true) return false;
                file = dialog.FileName;
            }
            try
            {
                if (string.Equals(file, path, StringComparison.OrdinalIgnoreCase))
                {
                    if (!File.Exists(file) || File.ReadAllText(file) != original)
                        return Error(UiText.Editors.FileChangedOnDiskSaveAsA);
                    if (!modified)
                    {
                        Status.Text = UiText.Editors.FileUnchanged;
                        return true;
                    }
                }
                var json = JsonConvert.SerializeObject(entries.Select(e => e.Json), Formatting.Indented);
                Core.Storage.ServerFileHistory.Save(file, json);
                original = json;
                path = file;
                if (!server.Bound) Settings.Default.ActivityConfigJsonPath = file;
                modified = false;
                Refresh();
                TrackFile(true);
                Status.Text = UiText.Settings.SavedRestart;
                return true;
            }
            catch (Exception ex) { return Error(ex.Message); }
        }

        private void Keys(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.Control) return;
            if (e.Key == Key.S) { Save.Focus(); Write(false); }
            else if (e.Key == Key.O) Browse();
            else if (e.Key == Key.F) { Search.Focus(); Search.SelectAll(); }
            else return;
            e.Handled = true;
        }

        private void Closing(object sender, CancelEventArgs e) { if (!e.Cancel && !LeaveFile()) e.Cancel = true; }
        public void Dispose()
        {
            if (host == null) return;
            host.Closing -= Closing;
            host.PreviewKeyDown -= Keys;
        }
    }
}

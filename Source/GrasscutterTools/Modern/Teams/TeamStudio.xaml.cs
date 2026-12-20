// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GrasscutterTools.Core.Teams;
using GrasscutterTools.Game;
using T = GrasscutterTools.UiText.Teams;

namespace GrasscutterTools.Modern
{
    internal sealed partial class TeamStudio : UserControl
    {
        private sealed class Row
        {
            internal readonly IReadOnlyList<int> Members;
            internal readonly string OriginalName;
            internal readonly TeamDraft Resume;
            public string[] Icons { get; }
            public string[] Leader { get; }
            public string Title { get; }
            public string Names { get; }
            public string Summary { get; }

            internal Row(IReadOnlyList<int> members, string name = null, TeamDraft resume = null)
            {
                Members = members;
                OriginalName = name;
                Resume = resume;
                Icons = members.Select(i => "Avatar/" + i).ToArray();
                Leader = Icons.Take(1).ToArray();
                Names = string.Join(" · ", members.Select(i => GameData.Avatars[i]));
                if (resume != null)
                {
                    Title = name ?? T.ContinueEditing;
                    Summary = name != null ? T.ContinueEditing : Names;
                    return;
                }
                Title = name ?? T.TeamLead(GameData.Avatars[members[0]]);
                Summary = name == null
                    ? string.Join(" · ", members.Skip(1).Select(i => GameData.Avatars[i]))
                    : T.TeamLead(GameData.Avatars[members[0]]) + " · " + T.Count(members.Count);
            }
        }

        private readonly Workbench owner;
        private readonly TeamStore store;
        private TeamDraft draft;
        private TeamDraft beforePreview;
        private readonly List<TeamDraft> paused = new();
        private readonly Lazy<Row[]> suggestions = new(() => TeamStore.Recommended.Select(t => new Row(t)).ToArray());
        private bool browsing;
        private bool refreshing;
        private Action accept;
        private UIElement previous;
        internal TextBox SearchBox => PickHost.Content is TeamPicker picker ? picker.Query :
            Curtain.IsVisible ? TeamName : Query;
        internal TeamDraft Draft => draft;
        private int Index => draft.SelectedIndex;
        private int Current => draft.Members[Index];

        internal TeamStudio(Workbench owner, TeamStore store = null)
        {
            this.owner = owner;
            this.store = store ?? new TeamStore();
            var first = this.store.Saved.FirstOrDefault();
            draft = new TeamDraft(first?.Members ?? TeamStore.Recommended.FirstOrDefault(), first?.Name);
            InitializeComponent();
            Mine.Content = T.Mine;
            Recommended.Content = T.Recommended;
            Hint.Text = T.Search;
            AutomationProperties.SetName(Query, T.Search);
            AutomationProperties.SetName(TeamName, T.NameHint);
            NewTeam.Content = "＋ " + T.New;
            Undo.Content = "↶ " + T.Undo;
            Save.Content = T.Save;
            SaveAs.Content = T.SaveAs;
            Delete.Content = T.Delete;
            Cancel.Content = T.Cancel;
            Swap.Content = T.Change;
            Remove.Content = T.Remove;
            First.Content = T.SetFirst;
            RosterTitle.Text = T.Roster;
            Extra.Content = "＋ " + T.AddFifth;
            DragHint.Text = T.Drag;
            Empty.Text = T.Empty;
            Mine.Click += (_, _) => ReturnToMine();
            Recommended.Click += (_, _) => ShowLibrary(true);
            Query.TextChanged += (_, _) => FilterLibrary();
            Library.SelectionChanged += (_, _) =>
            {
                if (refreshing || Library.SelectedItem is not Row row) return;
                if (browsing && (draft.CanUndo || draft.OriginalName != null)) beforePreview = draft;
                bool refresh = !browsing && (draft.CanUndo || row.Resume != null);
                SwitchDraft(row.Resume ?? new TeamDraft(row.Members, row.OriginalName));
                if (refresh) FilterLibrary();
                Render();
            };
            NewTeam.Click += (_, _) => Pick(0, true);
            Library.SizeChanged += (_, e) => Library.Tag = e.NewSize.Width < 232;
            Swap.Click += (_, _) => Pick(Index);
            Extra.Click += (_, _) => Pick(draft.Members.Count);
            First.Click += (_, _) => Edit(draft.Move(Index, 0));
            Remove.Click += (_, _) => Edit(draft.Remove(Index));
            Undo.Click += (_, _) =>
            {
                if (draft.CanUndo) Edit(draft.Undo());
                else if (beforePreview != null) ReturnToMine();
            };
            Save.Click += (_, _) => AskSave();
            SaveAs.Click += (_, _) => SaveDraft(true);
            Delete.Click += (_, _) => AskDelete();
            Cancel.Click += (_, _) => CloseOverlay();
            Confirm.Click += (_, _) => accept?.Invoke();
            TeamName.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter || e.IsRepeat) return;
                e.Handled = true;
                accept?.Invoke();
            };
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape && CloseOverlay()) e.Handled = true;
            };
            InitializeDelivery();
            Loaded += (_, _) => StudioIcon.Attach(this);
            Unloaded += (_, _) =>
            {
                StudioIcon.Detach(this);
                CloseOverlay();
                pending = null;
            };
            SizeChanged += (_, _) => ResizeCards();
            ShowLibrary(first == null);
            Render();
        }

        private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

        // Browsing does not consume local undo steps. Only actual edits need a place
        // in My Teams if a different lineup is opened or saved in this session.
        private void SwitchDraft(TeamDraft next)
        {
            if (draft.CanUndo && (draft.Members.Count > 0 || draft.OriginalName != null))
                paused.Insert(0, draft);
            paused.Remove(next);
            draft = next;
        }

        private void ReturnToMine()
        {
            if (beforePreview != null && !draft.CanUndo) SwitchDraft(beforePreview);
            ShowLibrary(false);
            Render();
        }

        private void ShowLibrary(bool recommended)
        {
            if (removing) ShowPositions(false);
            browsing = recommended;
            if (!recommended) beforePreview = null;
            Mine.SetResourceReference(BackgroundProperty, browsing ? "Paper" : "Card");
            Recommended.SetResourceReference(BackgroundProperty, browsing ? "Card" : "Paper");
            Mine.FontWeight = browsing ? FontWeights.Normal : FontWeights.SemiBold;
            Recommended.FontWeight = browsing ? FontWeights.SemiBold : FontWeights.Normal;
            if (Query.Text.Length > 0) Query.Clear();
            else FilterLibrary();
        }

        private IEnumerable<Row> PersonalRows()
        {
            foreach (var item in paused)
                yield return new Row(item.Members, item.OriginalName, item);
            foreach (var saved in store.Saved)
                if (!paused.Any(item => item.OriginalName == saved.Name))
                    yield return new Row(saved.Members, saved.Name);
        }

        private void FilterLibrary()
        {
            FilterBox.Visibility = Show(browsing || store.Saved.Count > 0 || paused.Count > 0 || Query.Text.Length > 0);
            var terms = Query.Text.Split(new[] { ' ', '　' }, StringSplitOptions.RemoveEmptyEntries);
            Hint.Visibility = Show(Query.Text.Length == 0);
            var rows = browsing ? suggestions.Value : PersonalRows();
            var matches = rows.Where(row => terms.All(term =>
                (row.Title + " " + row.Names).IndexOf(term, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                row.Members.Any(id => id.ToString() == term))).ToArray();
            NoRows.Visibility = Show(matches.Length == 0);
            NoRows.Text = !browsing && store.Saved.Count == 0 && paused.Count == 0 ? T.NoSaved : T.NoMatch;
            refreshing = true;
            try { Library.ItemsSource = matches; }
            finally { refreshing = false; }
            SyncRow();
        }

        private void SyncRow()
        {
            refreshing = true;
            try
            {
                Library.SelectedItem = Library.Items.OfType<Row>().FirstOrDefault(row =>
                    row.Resume == null && row.OriginalName == draft.OriginalName &&
                    (!browsing || row.Members.SequenceEqual(draft.Members)));
            }
            finally { refreshing = false; }
        }

        private void Edit(bool changed)
        {
            if (changed) Render();
        }

        private void Render()
        {
            SyncRow();
            int count = draft.Members.Count;
            Heading.Text = draft.OriginalName ?? (count == 0 ? T.New :
                browsing ? T.TeamLead(GameData.Avatars[draft.Members[0]]) : T.DefaultName(GameData.Avatars[draft.Members[0]]));
            Heading.ToolTip = Heading.Text;
            Save.IsEnabled = count != 0 && store.Status == TeamResult.Success;
            Undo.Visibility = Show(draft.CanUndo || beforePreview != null);
            Extra.Visibility = Show(count == 4);
            Meta.Visibility = Show(count >= 2);
            Empty.Visibility = Show(count == 0);
            EditButtons.Visibility = Show(count > 0);
            MemberTitle.Text = count > 0 ? GameData.Avatars[Current] : "";
            First.Visibility = Show(Index > 0);
            DrawRoster();
            RefreshServer();
        }

        private void Pick(int index, bool create = false)
        {
            if (index < 0 || index > draft.Members.Count || index >= TeamDraft.MaxMembers) return;
            previous = Keyboard.FocusedElement as UIElement;
            PickHost.Content = new TeamPicker(create ? Array.Empty<int>() : draft.Members.ToArray(), index, (position, id) =>
            {
                CloseOverlay();
                if (create)
                {
                    var fresh = new TeamDraft();
                    fresh.Set(0, id);
                    SwitchDraft(fresh);
                    ShowLibrary(false);
                    Render();
                }
                else Edit(draft.Set(position, id));
                FocusCard(position);
            }, () => CloseOverlay());
            Editor.Visibility = Visibility.Collapsed;
            PickHost.Visibility = Visibility.Visible;
        }

        internal bool CloseOverlay()
        {
            if (Curtain.Visibility != Visibility.Visible && PickHost.Content == null)
            {
                if (!removing) return false;
                ShowPositions(false);
                return true;
            }
            accept = null;
            gamePrompt = false;
            PickHost.Content = null;
            PickHost.Visibility = Curtain.Visibility = Visibility.Collapsed;
            Editor.IsEnabled = true;
            Editor.Visibility = Visibility.Visible;
            if (IsLoaded && previous?.IsVisible == true) previous.Focus();
            previous = null;
            return true;
        }

        private void Ask(string title, string hint, string button, Action confirm)
        {
            if (Curtain.Visibility != Visibility.Visible) previous = Keyboard.FocusedElement as UIElement;
            Editor.IsEnabled = false;
            Prompt.Text = title;
            Description.Text = hint;
            Problem.Text = "";
            TestFields.Visibility = TeamName.Visibility = SaveAs.Visibility = Delete.Visibility = Visibility.Collapsed;
            Confirm.IsEnabled = true;
            Confirm.Content = button;
            accept = confirm;
            Curtain.Visibility = Visibility.Visible;
            Cancel.Focus();
        }

        private void AskSave()
        {
            Ask(T.SaveTitle, T.NameHint, T.Save, () => SaveDraft(false));
            TeamName.Text = draft.OriginalName ?? T.DefaultName(GameData.Avatars[draft.Members[0]]);
            TeamName.Visibility = Visibility.Visible;
            Delete.Visibility = SaveAs.Visibility = Show(draft.OriginalName != null);
            TeamName.Focus();
            TeamName.SelectAll();
        }

        private void SaveDraft(bool copy)
        {
            string name = TeamName.Text.Trim();
            var result = store.Save(name, draft.Members, copy ? null : draft.OriginalName);
            if (result != TeamResult.Success)
            {
                Problem.Text = Error(result);
                TeamName.Focus();
                return;
            }
            draft.MarkSaved(name);
            CloseOverlay();
            ShowLibrary(false);
            Render();
            Library.ScrollIntoView(Library.SelectedItem);
            Status.Text = T.Saved;
        }

        private void AskDelete()
        {
            string name = draft.OriginalName;
            Ask(T.DeleteTitle(name), T.DeleteHint, T.Delete, () =>
            {
                var result = store.Delete(name);
                if (result != TeamResult.Success) { Problem.Text = Error(result); return; }
                draft.Unlink(name);
                draft.Clear();
                CloseOverlay();
                ShowLibrary(false);
                Render();
                Status.Text = T.Deleted;
            });
        }

        private static string Error(TeamResult result) => result switch
        {
            TeamResult.Corrupt => T.ReadError,
            TeamResult.Changed or TeamResult.NotFound => T.FileChanged,
            TeamResult.InvalidName or TeamResult.InvalidMembers => T.Invalid,
            TeamResult.DuplicateName => T.Duplicate,
            _ => T.SaveError
        };
    }
}

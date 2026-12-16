// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GrasscutterTools.Game;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal sealed partial class TeamPicker : UserControl
    {
        private sealed class Candidate
        {
            internal Candidate(int id) => Id = id;
            internal int Id { get; }
            public string Name => GameData.Avatars[Id];
            public string Hint => Name + "  ·  " + Id;
            public string IconKey => "Avatar/" + Id;
            public BitmapImage Element => BuiltInImages.ElementForAvatar(Id);
            public Visibility Badge => Element == null ? Visibility.Collapsed : Visibility.Visible;
            public bool FiveStar => GameData.AvatarColors[Id] == "5";
            public string Stars => FiveStar ? "★★★★★" : "★★★★";
        }

        private readonly Action<int, int> chosen;
        private readonly Action cancel;
        private readonly int[] available;
        private int selectedPosition;
        private int columns;
        private bool exactMatch;
        internal int[] CandidateIds { get; private set; }

        internal TeamPicker(int[] roster, int position, Action<int, int> chosen, Action cancel)
        {
            InitializeComponent();
            this.chosen = chosen;
            this.cancel = cancel;
            available = GameData.Avatars.Ids.Except(roster).ToArray();
            ShowRoster(roster, position);

            Cancel.Content = UiText.Common.Cancel;
            Cancel.Click += (_, _) => cancel();
            NoResults.Text = Localization.LocalizationService.WorkbenchText("NoResults");
            Clear.Content = UiText.Common.ClearFilters;
            Clear.Click += (_, _) =>
            {
                AvatarFacetBar.Restore(default);
                if (Query.Text.Length == 0) Filter();
                else Query.Clear();
                Query.Focus();
            };
            TextField.SetHint(Query, Localization.LocalizationService.WorkbenchText("Filter"));
            AutomationProperties.SetName(Query, TextField.GetHint(Query));
            Query.TextChanged += (_, _) => Filter();
            AvatarFacetBar.Changed += Filter;
            Characters.SizeChanged += (_, _) =>
            {
                int next = Math.Max(1, (int)((Characters.ActualWidth - 18) / 92));
                if (columns == next) return;
                columns = next;
                ShowRows();
            };
            Filter();
            Loaded += (_, _) =>
            {
                StudioIcon.Attach(this);
                Query.Focus();
            };
            Unloaded += (_, _) => StudioIcon.Detach(this);
            PreviewKeyDown += Navigate;
        }

        private void ShowRoster(int[] roster, int position)
        {
            // Keep the original add slot available when switching back from a replacement.
            for (int i = 0; i < Math.Max(position + 1, roster.Length); i++)
            {
                int index = i;
                string title = i == roster.Length ? UiText.Teams.PickMember
                    : UiText.Teams.ReplaceMember(GameData.Avatars[roster[i]]);
                var slot = new RadioButton { ToolTip = title };
                AutomationProperties.SetName(slot, UiText.Teams.Slot(i + 1) + " · " + title);
                if (i < roster.Length) slot.Content = new StudioIcon { IconKey = "Avatar/" + roster[i] };
                else slot.Content = new TextBlock
                {
                    Text = "+", TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    FontSize = 18, FontWeight = FontWeights.SemiBold
                };
                slot.Checked += (_, _) =>
                {
                    selectedPosition = index;
                    Heading.Text = title;
                    AutomationProperties.SetName(Characters, title);
                };
                Roster.Children.Add(slot);
                slot.IsChecked = i == position;
            }
            if (roster.Length == 0) Roster.Visibility = Visibility.Collapsed;
        }

        private void Filter()
        {
            var query = Query.Text.Trim().ToLower();
            if (query.Length == 8 && int.TryParse(query, out int full)) query = QuickCommands.AvatarCatalogId(full).ToString();
            bool initials = Encoding.Default.CodePage == 936 && query.Any(c => c is >= 'a' and <= 'z');
            bool Exact(int id) => id.ToString() == query || string.Equals(GameData.Avatars[id], query, StringComparison.CurrentCultureIgnoreCase);
            CandidateIds = available.Where(AvatarFacetBar.Matches)
                .Where(id => query.Length == 0 || id.ToString().Contains(query) || UIUtil.Contains(GameData.Avatars[id], query, initials))
                .OrderByDescending(Exact)
                .ToArray();
            exactMatch = CandidateIds.Length > 0 && Exact(CandidateIds[0]) && (CandidateIds.Length == 1 || !Exact(CandidateIds[1]));
            Empty.Visibility = CandidateIds.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowRows();
            if (Characters.Items.Count > 0) Characters.ScrollIntoView(Characters.Items[0]);
        }

        // Virtualize whole rows so the last, partially filled row keeps the same cell width.
        private void ShowRows()
        {
            if (columns == 0) return;
            Characters.ItemsSource = Enumerable.Range(0, (CandidateIds.Length + columns - 1) / columns)
                .Select(row => new
                {
                    Columns = columns,
                    Cells = CandidateIds.Skip(row * columns).Take(columns).Select(id => new Candidate(id)).ToArray()
                }).ToArray();
        }

        private void Pick(object sender, RoutedEventArgs e)
        {
            if (sender is Button { DataContext: Candidate item }) Choose(item.Id);
        }

        internal bool Choose(int id)
        {
            if (!CandidateIds.Contains(id)) return false;
            chosen(selectedPosition, id);
            return true;
        }

        private void Navigate(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.None) return;
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                cancel();
                return;
            }
            if (Roster.IsKeyboardFocusWithin && e.Key is Key.Left or Key.Right)
            {
                int next = selectedPosition + (e.Key == Key.Left ? -1 : 1);
                if (next >= 0 && next < Roster.Children.Count)
                {
                    var slot = (RadioButton)Roster.Children[next];
                    slot.IsChecked = true;
                    slot.Focus();
                }
                e.Handled = true;
                return;
            }
            if (CandidateIds.Length == 0 || columns == 0) return;
            if (Query.IsKeyboardFocused)
            {
                if (e.Key == Key.Enter && (CandidateIds.Length == 1 || exactMatch)) Choose(CandidateIds[0]);
                else if (e.Key is Key.Down or Key.Enter) FocusCard(0);
                else return;
                e.Handled = true;
            }
            else if (Keyboard.FocusedElement is Button { DataContext: Candidate item })
            {
                int index = Array.IndexOf(CandidateIds, item.Id);
                int next = e.Key switch
                {
                    Key.Up => index - columns, Key.Down => index + columns,
                    Key.Left => index - 1, Key.Right => index + 1,
                    Key.Home => 0, Key.End => CandidateIds.Length - 1,
                    _ => -1
                };
                if (next < 0 && e.Key == Key.Up) Query.Focus();
                else if (next >= 0) FocusCard(Math.Min(next, CandidateIds.Length - 1));
                else return;
                e.Handled = true;
            }
        }

        private void FocusCard(int index)
        {
            int row = index / columns;
            Characters.ScrollIntoView(Characters.Items[row]);
            Characters.UpdateLayout();
            if (Characters.ItemContainerGenerator.ContainerFromIndex(row) is DependencyObject root) FocusCell(root);

            bool FocusCell(DependencyObject node)
            {
                if (node is Button { DataContext: Candidate c } button && c.Id == CandidateIds[index]) return button.Focus();
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                    if (FocusCell(VisualTreeHelper.GetChild(node, i))) return true;
                return false;
            }
        }
    }
}

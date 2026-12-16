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
    internal partial class LoadoutPicker : UserControl, IDisposable
    {
        private sealed class Character
        {
            public int Id { get; set; }
            public string Name => GameData.Avatars[Id];
            public string IconKey => "Avatar/" + Id;
            public BitmapImage ElementIcon => BuiltInImages.ElementForAvatar(Id);
            public BitmapImage Fallback { get; set; }
            public string Stars => int.TryParse(GameData.AvatarColors[Id], out int stars) && stars is > 0 and <= 5
                ? new string('★', stars) : "";
            public override string ToString() => Name;
        }

        private readonly Character[] entries;
        private Character[] matches;
        private int columns;
        internal int MatchCount => matches.Length;
        internal int FirstMatch => matches.FirstOrDefault()?.Id ?? 0;
        internal event Action<int> Selected;
        internal event Action Cancelled;

        public void Dispose() => StudioIcon.Detach(this);

        internal LoadoutPicker()
        {
            InitializeComponent();
            StudioIcon.Attach(this);
            Characters.SizeChanged += (_, _) =>
            {
                int next = Math.Max(1, Math.Min(5, (int)(Characters.ActualWidth / 242)));
                if (columns == next || Characters.ActualWidth <= 0) return;
                columns = next;
                ShowRows();
            };
            Heading.Text = UiText.Builds.ChooseACharacter;
            TextField.SetHint(Query, Localization.LocalizationService.WorkbenchText("Filter"));
            NoResults.Text = Localization.LocalizationService.WorkbenchText("NoResults");
            AutomationProperties.SetName(Query, TextField.GetHint(Query));
            AutomationProperties.SetName(Characters, Heading.Text);

            var fallback = BuiltInImages.Catalog("Crown");
            entries = GameData.Avatars.Ids.Select(id => new Character { Id = id, Fallback = fallback }).ToArray();
            Filter();
            Loaded += (_, _) => Query.Focus();
            Query.TextChanged += (_, _) => Filter();
            AvatarFacetBar.Changed += Filter;
            Clear.Content = UiText.Common.ClearFilters;
            Clear.Click += (_, _) =>
            {
                AvatarFacetBar.Restore(default);
                if (Query.Text.Length == 0) Filter();
                else Query.Clear();
                Query.Focus();
            };
            PreviewKeyDown += Navigate;
        }

        private void Filter()
        {
            var query = Query.Text.Trim().ToLower();
            if (query.Length == 8 && int.TryParse(query, out int full)) query = QuickCommands.AvatarCatalogId(full).ToString();
            bool initials = Encoding.Default.CodePage == 936 && query.Any(c => c is >= 'a' and <= 'z');
            var filtered = entries.Where(c => AvatarFacetBar.Matches(c.Id));
            matches = query.Length == 0 ? filtered.ToArray() :
                filtered.Where(c => c.Id.ToString().Contains(query) || UIUtil.Contains(c.Name, query, initials))
                    .OrderByDescending(c => c.Id.ToString() == query || string.Equals(c.Name, query, StringComparison.CurrentCultureIgnoreCase))
                    .ToArray();
            Total.Text = matches.Length + " / " + entries.Length;
            Empty.Visibility = matches.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowRows();
            if (Characters.Items.Count != 0) Characters.ScrollIntoView(Characters.Items[0]);
        }

        // A flat UniformGrid measures every portrait. Let the virtualizing list recycle whole rows.
        private void ShowRows()
        {
            if (columns == 0) return;
            Characters.ItemsSource = Enumerable.Range(0, (matches.Length + columns - 1) / columns)
                .Select(row => new { Columns = columns, Cells = matches.Skip(row * columns).Take(columns).ToArray() })
                .ToArray();
        }

        private void Pick(object sender, RoutedEventArgs e)
        {
            if (sender is Button { DataContext: Character item } && matches.Contains(item)) Selected?.Invoke(item.Id);
        }

        private void Navigate(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.None) return;
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Cancelled?.Invoke();
                return;
            }
            if (matches.Length == 0 || columns == 0) return;
            if (Query.IsKeyboardFocused)
            {
                if (e.Key == Key.Enter) Selected?.Invoke(matches[0].Id);
                else if (e.Key == Key.Down) FocusCard(0);
                else return;
            }
            else if (Keyboard.FocusedElement is Button { DataContext: Character item })
            {
                int index = Array.IndexOf(matches, item);
                int next = e.Key switch
                {
                    Key.Up => index - columns, Key.Down => index + columns,
                    Key.Left => index - 1, Key.Right => index + 1,
                    Key.Home => 0, Key.End => matches.Length - 1,
                    _ => -1
                };
                if (next < 0 && e.Key == Key.Up) Query.Focus();
                else if (next >= 0) FocusCard(Math.Min(next, matches.Length - 1));
                else return;
            }
            else return;
            e.Handled = true;
        }

        private void FocusCard(int index)
        {
            int row = index / columns;
            Characters.ScrollIntoView(Characters.Items[row]);
            Characters.UpdateLayout();
            if (Characters.ItemContainerGenerator.ContainerFromIndex(row) is DependencyObject root) FocusCell(root);

            bool FocusCell(DependencyObject node)
            {
                if (node is Button button && button.DataContext == matches[index]) return button.Focus();
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                    if (FocusCell(VisualTreeHelper.GetChild(node, i))) return true;
                return false;
            }
        }
    }
}

// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GrasscutterTools.Forms;
using GrasscutterTools.Pages;
using GrasscutterTools.Utils;
using Strings = GrasscutterTools.Properties.Resources;

namespace GrasscutterTools.Modern
{
    internal partial class CommandLibrary : UserControl, IDisposable
    {
        private sealed class Entry
        {
            public string Name { get; set; }
            public string Command { get; set; }
            public string Star { get; set; }
            public LibraryLabels Labels { get; set; }
            public Visibility Actions { get; set; }
        }

        private readonly PageCustomCommands page;
        private readonly FormMain form;
        private readonly LibraryLabels labels = new();
        private readonly TextBlock emptyTitle = new();
        private readonly HashSet<string> favorites = new(StringComparer.Ordinal);
        private readonly string favoritesPath = Common.GetAppDataFile("CommandFavorites.txt");
        private Entry[] entries;
        private string original;
        private bool starred;
        private bool usesOpenCommand = true;

        internal void SetAutomationEnabled(bool enabled)
        {
            if (usesOpenCommand == enabled) return;
            usesOpenCommand = enabled;
            Pull.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            Reload();
        }

        internal CommandLibrary(PageCustomCommands page, FormMain form)
        {
            this.page = page;
            this.form = form;
            InitializeComponent();
            DataContext = labels;
            EmptyArea.Content = PageEditor.AutomationEmptyState("Item/144", emptyTitle);
            Import.Click += (_, _) => FileAction(() => { page.ImportCommands(); Reload(); });
            Export.Click += (_, _) => FileAction(page.ExportCommands);
            Reset.Click += (_, _) => FileAction(() => { page.RestoreCommands(); Reload(); });
            Stars.Click += (_, _) => { starred = !starred; Filter(); };
            Search.TextChanged += (_, _) => Filter();
            Search.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) Search.Clear();
                else if (e.Key == Key.Enter && Cards.Items.Count > 0)
                {
                    e.Handled = true;
                    OpenEntry((Entry)Cards.Items[0]);
                }
            };
            Create.Click += (_, _) => ShowEditor(null);
            Save.Click += (_, _) => SaveDraft();
            Pull.Click += (_, _) => { if (usesOpenCommand) Draft.Text = form.CommandText; };
            Delete.Click += (_, _) =>
            {
                if (original == null || !page.RemoveEntry(original)) return;
                if (favorites.Remove(original)) SaveFavorites();
                Back();
            };
            Cancel.Click += (_, _) => Back();
            Editor.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) { e.Handled = true; Back(); }
                else if (e.Key == Key.Enter && e.OriginalSource is TextBox) { e.Handled = true; SaveDraft(); }
            };
            Reload();
            if (File.Exists(favoritesPath))
                FileAction(() => { favorites.UnionWith(File.ReadAllLines(favoritesPath)); Reload(); });
        }

        private void FileAction(Action action)
        {
            try { action(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                MessageBox.Show(ex.Message, Strings.Error, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SaveFavorites() => FileAction(() =>
            Core.Storage.AtomicFile.WriteText(favoritesPath, string.Join(Environment.NewLine, favorites)));

        private void Reload()
        {
            entries = page.LibraryEntries.Select(item => new Entry
            {
                Name = item.Name, Command = item.Command, Labels = labels,
                Actions = usesOpenCommand ? Visibility.Visible : Visibility.Collapsed,
                Star = favorites.Contains(item.Name) ? "★" : "☆"
            }).ToArray();
            Filter();
        }

        private void Filter()
        {
            string query = Search.Text.Trim();
            var filtered = entries.Where(item =>
                (!starred || favorites.Contains(item.Name)) &&
                (item.Name.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                 item.Command.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)).ToArray();
            Cards.ItemsSource = filtered;
            Stars.SetResourceReference(BackgroundProperty, starred ? "Selection" : "Card");
            Empty.Visibility = filtered.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (filtered.Length == 0)
                emptyTitle.Text = query.Length > 0 ? labels.NoMatch : starred ? labels.NoFavorites : labels.NoCommands;
            Status.Text = $"{Strings.PageCustomCommandsTitle}   {filtered.Length} / {entries.Length}";
        }

        private static Entry Read(object sender) => (Entry)((Button)sender).DataContext;

        private void ToggleStar(object sender, RoutedEventArgs e)
        {
            var entry = Read(sender);
            if (!favorites.Add(entry.Name)) favorites.Remove(entry.Name);
            SaveFavorites();
            Reload();
            if (!starred) Cards.ScrollIntoView(entries.First(i => i.Name == entry.Name));
        }

        private void Copy(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(Read(sender).Command);
                Status.Text = labels.Copied;
            }
            catch (ExternalException ex) { Status.Text = ex.Message; }
        }

        private void OpenEntry(Entry entry)
        {
            if (usesOpenCommand) page.SetCommand(entry.Command);
            else ShowEditor(entry);
        }

        private void Generate(object sender, RoutedEventArgs e) => OpenEntry(Read(sender));

        private void Enqueue(object sender, RoutedEventArgs e)
        {
            if (!usesOpenCommand) return;
            foreach (string part in Read(sender).Command.Split('|'))
                if (!string.IsNullOrWhiteSpace(part)) form.CommandQueue.Add(new CommandDraft { Text = part.Trim() });
            Status.Text = $"{labels.Queue}   ·   {form.CommandQueue.Count}";
        }

        private void HotKey(object sender, RoutedEventArgs e)
        {
            if (!usesOpenCommand) return;
            var entry = Read(sender);
            form.CommandText = entry.Command;
            form.NavigateTo<PageHotKey>()?.AddNewHotKey(entry.Name);
        }

        private void Edit(object sender, RoutedEventArgs e) => ShowEditor(Read(sender));

        private void ShowEditor(Entry entry)
        {
            original = entry?.Name;
            Label.Text = original ?? "";
            Draft.Text = entry?.Command ?? (usesOpenCommand ? form.CommandText : "");
            EditorTitle.Child = PageEditor.CardHeading(entry == null ? labels.CreateTitle : labels.Edit);
            Delete.Visibility = entry == null ? Visibility.Collapsed : Visibility.Visible;
            Browser.Visibility = Visibility.Collapsed;
            Editor.Visibility = Visibility.Visible;
            Issue.Text = labels.Help;
            Label.Focus();
        }

        private void SaveDraft()
        {
            string name = Label.Text.Trim();
            string command = Draft.Text.Trim();
            if (name.Length == 0) { Issue.Text = Strings.CommandTagCannotBeEmpty; return; }
            if (command.Length == 0) { Issue.Text = Strings.CommandContentCannotBeEmpty; return; }
            if (name.Contains('\n') || name.Contains('\r') || command.Contains('\n') || command.Contains('\r'))
            {
                Issue.Text = labels.Help;
                return;
            }
            if (name != original && entries.Any(item => item.Name == name))
            {
                Issue.Text = labels.Duplicate;
                return;
            }
            page.SaveEntry(original, name, command);
            if (original != null && favorites.Remove(original))
            {
                favorites.Add(name);
                SaveFavorites();
            }
            Search.Clear();
            starred = false;
            Back();
            Cards.ScrollIntoView(entries.First(item => item.Name == name));
        }

        private void Back()
        {
            Editor.Visibility = Visibility.Collapsed;
            Browser.Visibility = Visibility.Visible;
            Reload();
        }

        public void Dispose()
        {
            Cards.ItemsSource = null;
            StudioIcon.Detach((StackPanel)EmptyArea.Content);
        }
    }

    internal sealed class LibraryLabels
    {
        private readonly CommandLabels shared = new();
        public string Find => UiText.Commands.SearchNamesOrCommands;
        public string Stars => UiText.Commands.Favorites;
        public string Create => "＋ " + CreateTitle;
        public string CreateTitle => UiText.Commands.NewCommand;
        public string NoCommands => UiText.Commands.NoCustomCommandsYet;
        public string NoFavorites => UiText.Commands.NoFavoriteCommandsYet;
        public string Tag => UiText.Commands.Name;
        public string Command => UiText.Commands.Command;
        public string Edit => UiText.Commands.EditCommand;
        public string Copy => UiText.Commands.Copy;
        public string Generate => UiText.Commands.Generate;
        public string Import => UiText.Common.Import;
        public string Export => UiText.Common.Export;
        public string Delete => UiText.Commands.DeleteCommand;
        public string Pull => UiText.Commands.UseCommandBar;
        public string Help => UiText.Commands.UseOneLineSeparateCommandsWith;
        public string Duplicate => UiText.Commands.ThisNameIsAlreadyInUse;
        public string Add => shared.Add;
        public string Queue => shared.Queue;
        public string Clear => shared.Clear;
        public string Copied => shared.Copied;
        public string NoMatch => Localization.LocalizationService.WorkbenchText("NoResults");
        public string HotKey => Strings.PageHotKey;
    }
}

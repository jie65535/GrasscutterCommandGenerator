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
        private readonly List<string> favorites = new();
        private readonly string favoritesPath = Common.GetAppDataFile("CommandFavorites.txt");
        private Entry[] entries;
        private string original;
        private Servers.OperationSession? whisperSession;
        private bool starred;
        private bool usesOpenCommand = true;

        internal void SetAutomationEnabled(bool enabled)
        {
            var session = form.CaptureOperationSession();
            if (whisperSession != null && !whisperSession.Value.IsCurrent(session))
            {
                Recipient.Clear();
                MessageBody.Clear();
                Whisper.IsExpanded = false;
            }
            whisperSession = session;
            Whisper.Visibility = enabled && session.Target.Family == ServerFamily.AstaPS ? Visibility.Visible : Visibility.Collapsed;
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
            Whisper.Header = Tell.Content = UiText.Play.Private;
            SetAutomationEnabled(true);
            TextField.SetHint(MessageBody, UiText.Play.Message);
            System.Windows.Automation.AutomationProperties.SetName(MessageBody, UiText.Play.Message);
            Tell.Click += (_, _) =>
            {
                string message = MessageBody.Text.Trim();
                if (!uint.TryParse(Recipient.Text, out uint uid) || uid == 0) { Recipient.Focus(); return; }
                if (message.Length == 0 || message.Contains('|') || message.Any(char.IsControl) ||
                    message.Contains("\\r") || message.Contains("\\n")) { MessageBody.Focus(); return; }
                var session = form.CaptureOperationSession();
                if (session.Target.Family == ServerFamily.AstaPS && whisperSession?.IsCurrent(session) == true)
                    form.FillLoadout($"/sayto @{uid} {message}", CommandOrigin.Bind(session.Endpoint));
            };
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
            Cards.AllowDrop = true;
            Cards.DragOver += DragOverCard;
            Cards.Drop += DropCard;
            if (File.Exists(favoritesPath))
                FileAction(() => { favorites.AddRange(File.ReadAllLines(favoritesPath).Distinct()); Reload(); });
        }

        private void FileAction(Action action)
        {
            try { action(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                WorkbenchDialog.Ask(ex.Message, Strings.Error, MessageBoxButton.OK, MessageBoxImage.Error);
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
            Cards.ItemsSource = starred ? filtered.OrderBy(e => favorites.IndexOf(e.Name)).ToArray() : filtered;
            Stars.SetResourceReference(BackgroundProperty, starred ? "Selection" : "Card");
            Empty.Visibility = filtered.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (filtered.Length == 0)
                emptyTitle.Text = query.Length > 0 ? labels.NoMatch : starred ? labels.NoFavorites : labels.NoCommands;
            Status.Text = $"{Strings.PageCustomCommandsTitle}   {filtered.Length} / {entries.Length}";
        }

        private Point dragStart;
        private Entry dragged;
        private void StartMove(object sender, MouseButtonEventArgs e)
        {
            dragStart = e.GetPosition(Cards);
            ((TextBlock)sender).CaptureMouse();
            e.Handled = true;
        }

        private void EndMove(object sender, MouseButtonEventArgs e) => ((TextBlock)sender).ReleaseMouseCapture();

        private void MoveCard(object sender, MouseEventArgs e)
        {
            var handle = (TextBlock)sender;
            if (!handle.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed ||
                Math.Abs(e.GetPosition(Cards).Y - dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            handle.ReleaseMouseCapture();
            if (handle.DataContext is not Entry entry) return;
            dragged = entry;
            try { DragDrop.DoDragDrop(handle, new DataObject("GcTools.CommandCard", true), DragDropEffects.Move); }
            finally { dragged = null; }
        }

        private Entry DropTarget(DragEventArgs e)
        {
            if (dragged == null || !Cards.Items.Contains(dragged)) return null;
            var row = ItemsControl.ContainerFromElement(Cards, e.OriginalSource as DependencyObject) as ListBoxItem;
            return row?.DataContext is Entry target && target != dragged ? target : null;
        }

        private void DragOverCard(object sender, DragEventArgs e)
        {
            e.Effects = DropTarget(e) == null ? DragDropEffects.None : DragDropEffects.Move;
            e.Handled = true;
        }

        private void DropCard(object sender, DragEventArgs e)
        {
            e.Handled = true;
            if (DropTarget(e) is not Entry target) return;
            var source = dragged;
            if (starred)
            {
                int index = favorites.IndexOf(target.Name);
                favorites.Remove(source.Name);
                favorites.Insert(index, source.Name);
                SaveFavorites();
                Filter();
            }
            else
            {
                page.MoveEntry(Array.IndexOf(entries, source), Array.IndexOf(entries, target));
                Reload();
            }
            Cards.ScrollIntoView(entries.First(item => item.Name == source.Name));
        }

        private static Entry Read(object sender) => (Entry)((Button)sender).DataContext;

        private void ToggleStar(object sender, RoutedEventArgs e)
        {
            var entry = Read(sender);
            if (!favorites.Remove(entry.Name)) favorites.Add(entry.Name);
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
            var lines = form.CollectGenerated(() => page.SetCommand(Read(sender).Command));
            foreach (string part in lines.SelectMany(line => line.Split('|')))
                if (!string.IsNullOrWhiteSpace(part))
                    form.CommandQueue.Add(new CommandDraft { Text = part.Trim(), Origin = form.CollectedOrigin });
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
            if (original != null && favorites.Contains(original))
            {
                favorites[favorites.IndexOf(original)] = name;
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
        public string Drag => UiText.Play.Drag;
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

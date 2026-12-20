// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using GrasscutterTools.Game;
using GrasscutterTools.Properties;

namespace GrasscutterTools.Modern
{
    internal partial class TextStudio : UserControl, IDisposable
    {
        private readonly Core.Storage.ServerDirectory server = Core.Storage.ServerDirectory.Current;
        private sealed class Row
        {
            public string Hash { get; set; }
            public string Id { get; set; }
            public string Text { get; set; }
        }

        private static readonly string[] Codes = { "zh-cn", "zh-tw", "en-us", "ru-ru" };
        private readonly string[] languages = { "简体中文 (zh-cn)", "繁體中文 (zh-tw)", "English (en-us)", "Русский (ru-ru)" };
        private string root;
        private CancellationTokenSource loader, search;
        private Row[] data;
        private bool disposed;

        internal TextStudio()
        {
            InitializeComponent();
            ReadFolder.Content = UiText.Editors.Load;
            root = server.TextMaps;
            DirectoryLabel.Text = root;
            FolderInput.Attach(DirectoryLabel, Browse, ReadFolder,
                UiText.Editors.ResourcesFolder,
                path => { root = path; LoadData(); });
            Find.Content = UiText.Editors.Search;
            Pattern.Content = UiText.Editors.Regex;
            TextLabel.Text = UiText.Editors.Text;
            CopyText.Content = UiText.Editors.CopyText;
            CopyHash.Content = UiText.Editors.CopyHash;
            CopyId.Content = UiText.Editors.CopyID;
            var hint = UiText.Editors.SearchTextHashOrID;
            TextField.SetHint(Query, hint + "    Ctrl+F");
            AutomationProperties.SetName(Query, hint);
            Locale.ItemsSource = languages;
            Locale.SelectedIndex = Math.Max(0, Array.IndexOf(languages, Settings.Default.TextMapFileName));
            Loaded += (_, _) => { (string.IsNullOrEmpty(root) ? DirectoryLabel : Query).Focus(); LoadData(); };
            DirectoryLabel.TextChanged += (_, _) =>
            {
                if (DirectoryLabel.Text == root || disposed) return;
                loader?.Cancel();
                search?.Cancel();
                data = null;
                DirectoryLabel.ToolTip = null;
                State(UiText.Editors.ChooseTheResourcesFolderContainingTextMapAnd);
            };
            Locale.SelectionChanged += (_, _) => { root = FolderInput.PathText(DirectoryLabel.Text); LoadData(); };
            Query.TextChanged += (_, _) => Filter(true);
            Pattern.Click += (_, _) => Filter(false);
            Find.Click += (_, _) => Filter(false);
            Rows.SelectionChanged += (_, _) => SelectRow();
            CopyText.Click += (_, _) => Copy(Preview.Text);
            CopyHash.Click += (_, _) => Copy((Rows.SelectedItem as Row)?.Hash);
            CopyId.Click += (_, _) => Copy((Rows.SelectedItem as Row)?.Id);
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
                { Query.Focus(); Query.SelectAll(); e.Handled = true; }
                else if (Query.IsKeyboardFocused && e.Key == Key.Enter) { Filter(false); e.Handled = true; }
                else if (Query.IsKeyboardFocused && e.Key == Key.Down && Rows.Items.Count > 0)
                { Rows.Focus(); Rows.SelectedIndex = 0; e.Handled = true; }
                else if (Rows.IsKeyboardFocusWithin && e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
                { Copy(Preview.Text); e.Handled = true; }
            };
            SelectRow();
        }

        private void SelectRow()
        {
            var row = Rows.SelectedItem as Row;
            Preview.Text = row?.Text ?? "";
            Info.Text = row == null ? "" : row.Hash + "    " + row.Id;
            Info.ToolTip = Info.Text;
            CopyText.IsEnabled = Preview.Text.Length > 0;
            CopyHash.IsEnabled = row != null;
            CopyId.IsEnabled = !string.IsNullOrEmpty(row?.Id);
        }

        private void Copy(string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            try { Clipboard.SetText(value); Info.Text = UiText.Editors.Copied; }
            catch (System.Runtime.InteropServices.ExternalException ex) { Info.Text = ex.Message; }
        }

        private void State(string text, bool busy = false)
        {
            Progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            Empty.Text = text;
            Empty.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (text.Length > 0) { Rows.ItemsSource = null; Count.Text = ""; }
        }

        private static CancellationToken Restart(ref CancellationTokenSource source)
        {
            source?.Cancel();
            source?.Dispose();
            source = new CancellationTokenSource();
            return source.Token;
        }

        private async void LoadData()
        {
            if (disposed) return;
            var token = Restart(ref loader);
            search?.Cancel();
            data = null;
            var folder = root;
            var index = Locale.SelectedIndex;
            DirectoryLabel.Text = folder;
            DirectoryLabel.ToolTip = folder;
            (Window.GetWindow(this) as StudioWindow)?.Document(folder);
            if (string.IsNullOrEmpty(folder))
            {
                State(UiText.Editors.ChooseTheResourcesFolderContainingTextMap);
                return;
            }
            State(UiText.Editors.LoadingText, true);
            try
            {
                var result = await Task.Run(() =>
                {
                    if (!System.IO.Directory.Exists(System.IO.Path.Combine(folder, "TextMap")))
                        throw new System.IO.DirectoryNotFoundException();
                    var map = new TextMapData(folder, Codes[index], token);
                    var rows = new Row[map.TextMap.Count];
                    int n = 0;
                    foreach (var pair in map.TextMap)
                    {
                        token.ThrowIfCancellationRequested();
                        map.ManualTextMap.TryGetValue(pair.Key, out string id);
                        rows[n++] = new Row { Hash = pair.Key, Id = id ?? "", Text = pair.Value ?? "" };
                    }
                    return rows;
                }, token);
                if (token.IsCancellationRequested) return;
                if (result.Length == 0)
                {
                    State(UiText.Editors.NoTextForThisLanguageTryAnother);
                    return;
                }
                if (!server.Bound) Settings.Default.ResourcesDirPath = folder;
                Settings.Default.TextMapFileName = languages[index];
                data = result;
                Filter(false);
            }
            catch (System.IO.DirectoryNotFoundException)
            {
                if (!token.IsCancellationRequested) State(UiText.Editors.TextMapNotFoundIfYouOpenedTextMap);
            }
            catch (Exception ex) { if (!token.IsCancellationRequested) State(ex.Message); }
        }

        private async void Filter(bool delay)
        {
            if (disposed || data == null) return;
            var token = Restart(ref search);
            var all = data;
            var text = Query.Text.Trim();
            bool regex = Pattern.IsChecked == true;
            try
            {
                if (delay) await Task.Delay(180, token);
                token.ThrowIfCancellationRequested();
                var results = all;
                if (text.Length > 0)
                {
                    State(UiText.Editors.Searching, true);
                    results = await Task.Run(() =>
                    {
                        var expression = regex ? new Regex(text, RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(100)) : null;
                        bool Match(string s) => expression?.IsMatch(s) ?? s.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
                        var found = new List<Row>();
                        foreach (var row in all)
                        {
                            token.ThrowIfCancellationRequested();
                            if (Match(row.Hash) || Match(row.Id) || Match(row.Text)) found.Add(row);
                        }
                        return found.ToArray();
                    }, token);
                }
                if (token.IsCancellationRequested) return;
                State(results.Length == 0 ? UiText.Editors.NoMatchingText : "");
                Count.Text = $"{results.Length:N0}  /  {all.Length:N0}";
                Rows.ItemsSource = results;
                if (results.Length > 0) { Rows.SelectedIndex = 0; Rows.ScrollIntoView(results[0]); }
            }
            catch (Exception ex) { if (!token.IsCancellationRequested) State(ex.Message); }
        }

        public void Dispose()
        {
            disposed = true;
            loader?.Cancel();
            loader?.Dispose();
            search?.Cancel();
            search?.Dispose();
        }
    }
}

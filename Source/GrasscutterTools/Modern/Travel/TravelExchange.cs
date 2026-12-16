// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using GrasscutterTools.Utils;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using F = System.Windows.Forms;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private sealed class TravelImport
        {
            internal List<TravelPoint> Original { get; }
            public List<TravelPoint> Additions { get; } = new();
            public List<string> Conflicts { get; } = new();
            public List<int> Invalid { get; } = new();
            public TravelImport(List<TravelPoint> original) => Original = original;
        }

        private TravelImport PreviewTravelImport(string content, bool json)
        {
            var preview = new TravelImport(travelPoints);
            var names = new HashSet<string>(travelPoints.Select(p => p.Name.Trim()), StringComparer.OrdinalIgnoreCase);
            void Add(TravelPoint point, int index)
            {
                if (point == null || !point.Valid || point.Name.Length > 64 || point.Name.Any(char.IsControl)
                    || point.Coordinates.Any(x => x.Any(char.IsControl)) ||
                    (point.SceneId != null && !IsTravelSceneId(point.SceneId)))
                {
                    preview.Invalid.Add(index);
                    return;
                }
                if (!names.Add(point.Name)) preview.Conflicts.Add(point.Name);
                else preview.Additions.Add(point);
            }

            content = content.TrimStart('\uFEFF');
            if (json)
            {
                using var input = new JsonTextReader(new StringReader(content)) { MaxDepth = 6, DateParseHandling = DateParseHandling.None };
                var rows = JArray.Load(input, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (input.Read()) throw new InvalidDataException();
                for (int i = 0; i < rows.Count; i++) Add(ParseTravelJson(rows[i] as JObject), i + 1);
            }
            else
            {
                using var input = new StringReader(content);
                int number = 0;
                while (input.ReadLine() is string line)
                {
                    number++;
                    line = line.Trim();
                    if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal) ||
                        (line.StartsWith("#", StringComparison.Ordinal) && !line.Contains("/"))) continue;
                    Add(ParseTravelLine(line), number);
                }
            }
            return preview;
        }

        private static bool IsTravelSceneId(string value) => value.All(c => c >= '0' && c <= '9')
            && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int id) && id > 0;

        private static TravelPoint ParseTravelJson(JObject row)
        {
            if (row == null || row.Properties().Any(p => p.Name is not ("Name" or "Coordinates" or "SceneId" or "IncludeSceneId"))
                || row["Name"]?.Type != JTokenType.String || row["Coordinates"] is not JArray coordinates
                || coordinates.Count != 3 || coordinates.Any(c => c.Type is not (JTokenType.String or JTokenType.Integer))
                || row["SceneId"]?.Type is not (null or JTokenType.String or JTokenType.Integer or JTokenType.Null)
                || row["IncludeSceneId"]?.Type is not (null or JTokenType.Boolean)) return null;
            var scene = (string)row["SceneId"];
            return new TravelPoint
            {
                Name = ((string)row["Name"]).Trim(),
                SceneId = scene,
                IncludeSceneId = (bool?)row["IncludeSceneId"] ?? (scene != null),
                Coordinates = coordinates.Select(c => ((string)c).Trim()).ToArray()
            };
        }

        // Text is a data format only. Accept exactly one /tp and three coordinates plus
        // an optional numeric scene. Never dispatch the input as a command or macro.
        private static TravelPoint ParseTravelLine(string line)
        {
            int slash = line.IndexOf('/');
            if (slash < 0 || (slash > 0 && !char.IsWhiteSpace(line[slash - 1]))) return null;
            string name = line.Substring(0, slash).Trim();
            if (name.Contains("|") || name.Contains(";")) return null;
            var fields = line.Substring(slash).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length is not (4 or 5) || !string.Equals(fields[0], "/tp", StringComparison.OrdinalIgnoreCase)) return null;
            var scene = fields.Length == 5 ? fields[4] : null;
            var coordinates = fields.Skip(1).Take(3).ToArray();
            if (name.Length == 0) name = (scene == null ? "" : "#" + scene + " · ") + string.Join(" ", coordinates);
            return new TravelPoint { Name = name, Coordinates = coordinates, SceneId = scene, IncludeSceneId = scene != null };
        }

        private bool CommitTravelImport(TravelImport preview)
        {
            if (preview.Additions.Count == 0 || !ReferenceEquals(travelPoints, preview.Original)) return false;
            return WriteTravelPoints(preview.Additions.Concat(travelPoints).ToList());
        }

        private string TravelExport(bool json)
        {
            if (json) return JsonConvert.SerializeObject(travelPoints, Formatting.Indented);
            var result = new StringBuilder();
            foreach (var point in travelPoints)
            {
                if (point.Name.Any(char.IsControl) || point.Name.IndexOfAny(new[] { '/', '|', ';' }) >= 0)
                    throw new InvalidDataException(UiText.Travel.SomeNamesContainSpecialCharactersExportAs);
                result.Append(point.Name).Append(" /tp ").Append(string.Join(" ", point.Coordinates));
                if (point.IncludeSceneId) result.Append(' ').Append(point.SceneId);
                result.AppendLine();
            }
            return result.ToString();
        }

        private static void WriteTravelFile(string path, string text)
        {
            Core.Storage.AtomicFile.WriteText(path, text);
        }

        private Button AddTravelExchange(StackPanel panel, Action refresh)
        {
            var row = new UniformGrid { Rows = 1, Margin = new Thickness(-2,5,-2,0) };
            var import = new Button { Content = UiText.Travel.Import, Margin = new Thickness(2,0,2,0) };
            var export = new Button { Content = UiText.Travel.Export, Margin = new Thickness(2,0,2,0) };
            import.SetResourceReference(BackgroundProperty, "Paper");
            export.SetResourceReference(BackgroundProperty, "Paper");
            row.Children.Add(import);
            row.Children.Add(export);
            panel.Children.Add(row);
            import.ToolTip = "TravelBookmarks.json  ·  TXT\n/tp ~ ~100 ~\n" +
                UiText.Travel.Teyvat + " /tp 0 300 0 3";
            export.ToolTip = UiText.Travel.JSONKeepsSceneSettingsTXTExportsNames;
            import.Click += async (_, _) =>
            {
                using var dialog = new F.OpenFileDialog { Filter = "JSON / TXT|*.json;*.txt", Title = (string)import.Content };
                if (dialog.ShowDialog(form) != F.DialogResult.OK) return;
                import.IsEnabled = false;
                try
                {
                    string path = dialog.FileName;
                    var preview = await Task.Run(() =>
                    {
                        using var file = File.OpenRead(path);
                        if (file.Length > 8 * 1024 * 1024) throw new InvalidDataException();
                        using var reader = new StreamReader(file, new UTF8Encoding(false, true), true);
                        return PreviewTravelImport(reader.ReadToEnd(), string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase));
                    });
                    if (!panel.IsVisible || !ConfirmTravelImport(preview, Path.GetFileName(path))) return;
                    if (!CommitTravelImport(preview)) return;
                    refresh();
                    Notify(UiText.Travel.BookmarksImported + " · " + preview.Additions.Count);
                }
                catch (Exception ex)
                {
                    Logger.W(nameof(Workbench), "Cannot import travel bookmarks", ex);
                    Notify(UiText.Travel.CheckTheFileFormatAndSizeMax);
                }
                finally { import.IsEnabled = true; }
            };
            export.Click += (_, _) =>
            {
                using var dialog = new F.SaveFileDialog
                {
                    FileName = "TravelBookmarks", Filter = "JSON|*.json|TXT|*.txt",
                    AddExtension = true, OverwritePrompt = true, Title = (string)export.Content
                };
                if (dialog.ShowDialog(form) != F.DialogResult.OK) return;
                try
                {
                    string path = Path.GetFullPath(dialog.FileName);
                    if (string.Equals(path, Path.GetFullPath(travelFile), StringComparison.OrdinalIgnoreCase))
                    {
                        Notify(UiText.Travel.ChooseAFileOtherThanTheLocal);
                        return;
                    }
                    bool json = string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase);
                    if (!json && !string.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("JSON / TXT");
                    WriteTravelFile(path, TravelExport(json));
                    Notify(UiText.Travel.BookmarksExported + " · " + travelPoints.Count);
                }
                catch (Exception ex)
                {
                    Logger.W(nameof(Workbench), "Cannot export travel bookmarks", ex);
                    Notify(ex is InvalidDataException ? ex.Message :
                        UiText.Travel.CannotExportBookmarks);
                }
            };
            return export;
        }

        private bool ConfirmTravelImport(TravelImport preview, string fileName)
        {
            string add = UiText.Travel.New;
            string keep = UiText.Travel.KeptExisting;
            string invalid = UiText.Travel.Invalid;
            var content = new DockPanel { Margin = new Thickness(18) };
            var summary = new TextBlock
            {
                Text = $"{add}  {preview.Additions.Count}     {keep}  {preview.Conflicts.Count}     {invalid}  {preview.Invalid.Count}",
                TextWrapping = TextWrapping.Wrap, FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,8)
            };
            DockPanel.SetDock(summary, Dock.Top);
            content.Children.Add(summary);
            var notes = new TextBlock
            {
                Text = UiText.Travel.ExistingNamesAreKeptInvalidEntriesShow,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,12)
            };
            notes.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            DockPanel.SetDock(notes, Dock.Top);
            content.Children.Add(notes);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0,12,0,0) };
            var cancel = new Button { Content = UiText.Common.Cancel, IsCancel = true, MinWidth = 90 };
            var merge = new Button
            {
                Content = UiText.Travel.MergeNewEntries,
                IsEnabled = preview.Additions.Count > 0, Margin = new Thickness(8,0,0,0)
            };
            merge.SetResourceReference(StyleProperty, "PrimaryAction");
            actions.Children.Add(cancel);
            actions.Children.Add(merge);
            DockPanel.SetDock(actions, Dock.Bottom);
            content.Children.Add(actions);
            var list = new ListBox { BorderThickness = new Thickness(0) };
            list.SetResourceReference(BackgroundProperty, "Card");
            list.SetResourceReference(ForegroundProperty, "Ink");
            list.SetResourceReference(ItemsControl.ItemTemplateProperty, "EditorItem");
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
            list.ItemsSource = preview.Additions.Select(p => "+   " + p)
                .Concat(preview.Conflicts.Select(n => $"{keep}  ·  {n}"))
                .Concat(preview.Invalid.Select(i => $"{invalid}  ·  #{i}")).ToArray();
            content.Children.Add(list);
            var window = new Window
            {
                Content = content, Width = 520, Height = 490, MinWidth = 360, MinHeight = 310, ShowInTaskbar = false,
                FontFamily = FontFamily, FontSize = FontSize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Title = UiText.Travel.MergePreview + " · " + fileName
            };
            window.Resources.MergedDictionaries.Add(Resources);
            window.SetResourceReference(BackgroundProperty, "Paper");
            window.SetResourceReference(ForegroundProperty, "Ink");
            new WindowInteropHelper(window) { Owner = form.Handle };
            merge.Click += (_, _) => window.DialogResult = true;
            try { return window.ShowDialog() == true; }
            finally { window.Resources.MergedDictionaries.Remove(Resources); }
        }
    }
}

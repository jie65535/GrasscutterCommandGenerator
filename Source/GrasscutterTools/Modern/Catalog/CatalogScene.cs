// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private readonly ComponentResourceManager sceneLabels = new(typeof(PageScene));
        private readonly HashSet<string> knownDomainTitles = new(StringComparer.OrdinalIgnoreCase);
        private string sceneKind = "Scene";
        private bool includeSceneId;
        private Action sceneCoordinateAction;
        private bool coordinateMode;
        private bool editingCoordinates;
        // Keep command tokens intact, including mixed bookmarks such as "~ 300 ~".
        private readonly string[] position = { "0", "300", "0" };
        private readonly string[] fixedPosition = { "0", "300", "0" };
        private readonly string[] relativePosition = { "~", "~", "~" };

        private void AddSceneTabs(StackPanel toolbar)
        {
            var tabs = new UniformGrid { Rows = 1, Margin = new Thickness(-2, 0, -2, 8) };
            void Update()
            {
                foreach (Button tab in tabs.Children)
                {
                    bool active = (string)tab.Tag == sceneKind;
                    tab.SetResourceReference(BackgroundProperty, active ? "Selection" : "Paper");
                    tab.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                }
            }
            void Tab(string kind, string key)
            {
                var button = new Button
                {
                    Tag = kind, Margin = new Thickness(2,0,2,0), Padding = new Thickness(3,6,3,6),
                    Content = sceneLabels.GetString(key + ".Text")
                };
                button.Click += (_, _) =>
                {
                    if (sceneKind == kind) return;
                    sceneKind = kind;
                    Update();
                    UpdateFilterPrompt();
                    FilterResults();
                };
                tabs.Children.Add(button);
            }
            Tab("Scene", "RbListScene");
            Tab("Dungeon", "RbListDungeons");
            Tab("Cutscene", "RbListCutScene");
            Update();
            toolbar.Children.Add(tabs);
        }

        private bool ShowSceneEntry(Entry entry) => entry.Kind == sceneKind;

        private void ShowDomainContext(Entry item)
        {
            if (item.Group == DungeonNames.Ascension)
            {
                catalogObjective.Text = UiText.Travel.SeveralStagesShareThisNameTheirIDs;
                catalogObjective.Visibility = Visibility.Visible;
            }
            else if (item.Group != null && item.Group == DungeonNames.Label(5001))
            {
                DomainLink(UiText.Travel.FindAdventureRankAscensionStages, DungeonNames.Ascension);
            }
        }

        private void DomainLink(string title, string query)
        {
            var button = new Button
            {
                Content = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
                Margin = new Thickness(0, 4, 0, 8)
            };
            button.SetResourceReference(BackgroundProperty, "Paper");
            AutomationProperties.SetAutomationId(button, "FindDomains");
            AutomationProperties.SetName(button, title);
            button.Click += (_, _) =>
            {
                sceneKind = "Dungeon";
                catalogVisits[nameof(PageScene)] = (query, 0, null, null);
                if (category == nameof(PageScene)) OpenCatalog(category);
                else form.SelectPage(form.Pages[nameof(PageScene)]);
            };
            Parameters.Children.Add(button);
        }

        private static string PlayCutscene => UiText.Common.PlayCutscene;

        private void AddSceneTools(PageScene page, Entry entry)
        {
            if (sceneKind == "Scene" && scope == 0 && DungeonNames.Find(Filter.Text.Trim()) != null)
                DomainLink(UiText.Travel.SeeMatchingDomains, Filter.Text);
            else if (entry?.Kind == "Scene" && knownDomainTitles.Contains(entry.Name))
                DomainLink(UiText.Travel.FindDomainsWithThisName, entry.Name);
            // Domain and cutscene actions have no coordinate or map settings.
            if (sceneKind != "Scene") return;
            var defaultLabel = UiText.Travel.SwitchScene;
            var coordinateLabel = UiText.Travel.Teleport;

            Button ActionButton(string title, Action click)
            {
                var button = new Button
                {
                    Content = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
                    Padding = new Thickness(4,7,4,7), Margin = new Thickness(2,0,2,0)
                };
                button.SetResourceReference(BackgroundProperty, "Paper");
                button.Click += (_, _) => click();
                return button;
            }

            bool canInclude = entry?.Kind == "Scene";
            var inputs = new TextBox[3];
            var details = new StackPanel { Margin = new Thickness(0,6,0,0) };
            Button landing = null, custom = null, edit = null;
            landing = ActionButton(UiText.Travel.DefaultLocation, () => SelectTarget(false));
            custom = ActionButton(UiText.Travel.Coordinates, () => SelectTarget(true));
            var targets = new UniformGrid { Rows = 1, Margin = new Thickness(-2,0,-2,0), Children = { landing, custom } };
            AutomationProperties.SetAutomationId(landing, "SceneDefault");
            AutomationProperties.SetAutomationId(custom, "SceneCoordinates");
            landing.IsEnabled = canInclude;
            edit = ActionButton("", () =>
            {
                editingCoordinates = !editingCoordinates;
                UpdateSummary();
            });
            edit.Margin = new Thickness(0,7,0,0);
            AutomationProperties.SetAutomationId(edit, "EditCoordinates");

            void SelectTarget(bool coordinatesSelected)
            {
                coordinateMode = coordinatesSelected;
                editingCoordinates = loadedDestination == null;
                UpdateSummary();
                UpdateTarget();
            }

            void UpdateSummary()
            {
                bool showFields = coordinateMode && (editingCoordinates || loadedDestination == null);
                details.Visibility = VisibleIf(showFields);
                edit.Visibility = VisibleIf(coordinateMode && loadedDestination != null);
                var label = UiText.Travel.Position;
                ((TextBlock)edit.Content).Text = label + "  ·  " + string.Join("  ", position) + (showFields ? "  ▴" : "  ▾");
                landing.SetResourceReference(BackgroundProperty, coordinateMode ? "Paper" : "Selection");
                custom.SetResourceReference(BackgroundProperty, coordinateMode ? "Selection" : "Paper");
                landing.FontWeight = coordinateMode ? FontWeights.Normal : FontWeights.SemiBold;
                custom.FontWeight = coordinateMode ? FontWeights.SemiBold : FontWeights.Normal;
            }
            var mode = new UniformGrid { Rows = 1, Margin = new Thickness(-2,0,-2,0) };
            details.Children.Add(mode);
            var guide = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(1,7,1,7) };
            guide.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            guide.ToolTip = sceneLabels.GetString("LblTp.Text")?.Trim();
            details.Children.Add(guide);

            var coordinates = new UniformGrid { Rows = 1, Margin = new Thickness(-3,0,-3,0) };
            var axes = new Button[3];
            var relative = new bool[3];
            bool restoring = false;
            Action refreshBookmarks = null;
            Button fixedMode = null, relativeMode = null;
            fixedMode = ActionButton(UiText.Travel.FixedPosition, () => SwitchMode(false));
            relativeMode = ActionButton(UiText.Travel.MoveFromHere, () => SwitchMode(true));
            mode.Children.Add(fixedMode);
            mode.Children.Add(relativeMode);
            mode.Visibility = VisibleIf(!IsShen);
            for (int i = 0; i < position.Length; ++i)
            {
                var axis = i;
                var panel = new StackPanel { Margin = new Thickness(3,0,3,0) };
                var title = axes[i] = ActionButton("", () => SwitchMode(!relative[axis], axis));
                title.FontSize = 12;
                title.IsEnabled = !IsShen;
                title.Padding = new Thickness(1,3,1,3);
                title.Margin = new Thickness(0,0,0,4);
                title.ToolTip = UiText.Travel.SwitchJustThisAxisBetweenAFixed;
                panel.Children.Add(title);
                var input = inputs[i] = new TextBox { TextAlignment = TextAlignment.Center, MinHeight = 32 };
                input.TextChanged += (_, _) =>
                {
                    if (restoring) return;
                    string value = input.Text.Trim();
                    if (IsShen) relative[axis] = false;
                    else if (value.StartsWith("~", StringComparison.Ordinal)) relative[axis] = true;
                    else if (relative[axis] && value.Length > 0) value = value == "0" ? "~" : "~" + value;
                    position[axis] = value;
                    RefreshCoordinates();
                };
                input.PreviewKeyDown += (sender, e) =>
                {
                    if (e.Key == Key.Enter)
                    {
                        e.Handled = true;
                        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) QueueSelection();
                        else MakeCommand();
                    }
                    else if (e.Key == Key.Up || e.Key == Key.Down)
                    {
                        e.Handled = true;
                        if (!ParseCoordinate(position[axis], out var value, out _)) return;
                        long next = (long)value + (e.Key == Key.Up ? 100 : -100);
                        if (next >= int.MinValue && next <= int.MaxValue)
                            input.Text = next.ToString(CultureInfo.InvariantCulture);
                    }
                };
                panel.Children.Add(input);
                coordinates.Children.Add(panel);
            }
            details.Children.Add(coordinates);
            var presets = new UniformGrid { Rows = 1, Margin = new Thickness(-2,5,-2,0) };
            void Preset(string label, string x, string y, string z)
            {
                var button = ActionButton(label, () =>
                {
                    position[0] = x;
                    position[1] = y;
                    position[2] = z;
                    DisplayCoordinates();
                });
                button.ToolTip = $"X {x}    Y {y}    Z {z}";
                button.FontSize = 12;
                presets.Children.Add(button);
            }
            Preset(UiText.Travel.OriginAtY300, "0","300","0");
            Preset(UiText.Travel.Rise100, "~","~100","~");
            Preset(UiText.Travel.Drop10, "~","~-10","~");
            details.Children.Add(presets);
            presets.Visibility = VisibleIf(!IsShen);

            var include = new CheckBox
            {
                Content = new TextBlock
                {
                    Text = UiText.Travel.AlsoSwitchTo + "  " + entry?.Name,
                    TextWrapping = TextWrapping.Wrap
                },
                IsChecked = canInclude && includeSceneId, Visibility = VisibleIf(canInclude),
                Margin = new Thickness(0,12,0,0), VerticalContentAlignment = VerticalAlignment.Center
            };
            include.SetResourceReference(ForegroundProperty, "Ink");
            details.Children.Add(include);
            // One visible action, shared by the button, Enter and the queue.
            void UpdateTarget()
            {
                bool withMap = canInclude && includeSceneId;
                bool unchanged = coordinateMode && withMap && loadedDestination != null &&
                    position.SequenceEqual(loadedDestination.Coordinates);
                if (canInclude)
                {
                    catalogObjective.Text = unchanged ? loadedDestination.Name : entry.Objective;
                    catalogObjective.Visibility = VisibleIf(!string.IsNullOrEmpty(catalogObjective.Text));
                }
                Generate.Visibility = VisibleIf(canInclude || coordinateMode);
                Generate.IsEnabled = (canInclude || coordinateMode) && (!IsShen || !coordinateMode || position.All(ShenStudio.IsAbsoluteCoordinate));
                sceneCoordinateAction = coordinateMode ? Teleport : null;
                Generate.Content = !coordinateMode ? defaultLabel : unchanged
                    ? UiText.Travel.GoHere
                    : coordinateLabel;
                var target = withMap ? entry.Name : UiText.Travel.CurrentMap;
                actionGuidance.Text = coordinateMode
                    ? UiText.Travel.Destination + "  ·  " + target
                    : UiText.Travel.UseTheSceneSDefaultLocation;
            }
            include.Click += (_, _) =>
            {
                includeSceneId = include.IsChecked == true;
                UpdateTarget();
                refreshBookmarks?.Invoke();
            };
            DisplayCoordinates();
            refreshBookmarks = AddTravelBookmarks(canInclude ? entry : null, ReadCoordinates);
            Parameters.Children.Add(targets);
            Parameters.Children.Add(edit);
            Parameters.Children.Add(details);

            void DisplayCoordinates()
            {
                restoring = true;
                for (int i = 0; i < inputs.Length; i++)
                {
                    string token = position[i].Trim();
                    relative[i] = token.StartsWith("~", StringComparison.Ordinal);
                    inputs[i].Text = IsShen || !relative[i] ? token : token.Length == 1 ? "0" : token.Substring(1);
                }
                restoring = false;
                RefreshCoordinates();
            }

            void SwitchMode(bool offset, int axis = -1)
            {
                for (int i = 0; i < position.Length; i++)
                    if ((axis == -1 || axis == i) && relative[i] != offset)
                        position[i] = (offset ? relativePosition : fixedPosition)[i];
                DisplayCoordinates();
            }

            void RefreshCoordinates()
            {
                int offsets = 0;
                for (int i = 0; i < axes.Length; i++)
                {
                    if (relative[i]) offsets++;
                    if (ParseCoordinate(position[i], out _, out _))
                        (relative[i] ? relativePosition : fixedPosition)[i] = position[i];
                    var kind = relative[i]
                        ? UiText.Travel.Offset
                        : UiText.Travel.Fixed;
                    string title = "XYZ"[i] + " · " + kind;
                    ((TextBlock)axes[i].Content).Text = title;
                    AutomationProperties.SetName(inputs[i], title);
                    axes[i].SetResourceReference(BackgroundProperty, relative[i] ? "Selection" : "Paper");
                }
                fixedMode.SetResourceReference(BackgroundProperty, offsets == 0 ? "Selection" : "Paper");
                relativeMode.SetResourceReference(BackgroundProperty, offsets == 3 ? "Selection" : "Paper");
                guide.Text = offsets switch
                {
                    0 => UiText.Travel.XAndZSetTheMapPosition,
                    3 => UiText.Travel.MoveFromHereXAndZShift,
                    _ => UiText.Travel.MixedAxesFixedValuesSetADestination
                };
                if (IsShen)
                    guide.Text = UiText.Travel.OpenShenNeedsAbsoluteCoordinates;
                UpdateSummary();
                UpdateTarget();
                refreshBookmarks?.Invoke();
            }

            string[] ReadCoordinates()
            {
                var args = new string[3];
                for (int axis = 0; axis < inputs.Length; axis++)
                {
                    args[axis] = position[axis].Trim();
                    if (IsShen ? ShenStudio.IsAbsoluteCoordinate(args[axis]) : ParseCoordinate(args[axis], out _, out _)) continue;
                    SelectTarget(true);
                    editingCoordinates = true;
                    UpdateSummary();
                    inputs[axis].Focus();
                    inputs[axis].SelectAll();
                    Notify("XYZ"[axis] + " · " + UiText.Travel.EnterAWholeNumberSuchAs0);
                    return null;
                }
                return args;
            }

            void Teleport()
            {
                var args = ReadCoordinates();
                if (args == null) return;
                int? sceneId = canInclude && includeSceneId ? int.Parse(entry.Id) : null;
                if (sceneId.HasValue) catalogPrefs.Record(entry.Key);
                PrepareAction(new GameOperation { Kind = OperationKind.Teleport, Coordinates = args, Map = sceneId });
            }
        }

        private static bool ParseCoordinate(string text, out int value, out bool relative)
        {
            text = text.Trim();
            relative = text.StartsWith("~", StringComparison.Ordinal);
            if (relative) text = text.Length == 1 ? "0" : text.Substring(1);
            return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
        }
    }
}

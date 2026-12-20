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
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private readonly ComponentResourceManager sceneLabels = new(typeof(PageScene));
        private readonly HashSet<string> knownDomainTitles = new(StringComparer.OrdinalIgnoreCase);
        private string sceneKind = "Scene";
        private Action sceneCoordinateAction;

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
                travelSection = TravelSection.Raw;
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
            if (entry == null) return;
            Generate.Content = UiText.Travel.SwitchScene;
            actionGuidance.Text = UiText.Travel.UseTheSceneSDefaultLocation;
            var edit = ToolButton(Parameters, UiText.Travel.SpecifyPosition);
            edit.SetResourceReference(ForegroundProperty, "Accent");
            AutomationProperties.SetAutomationId(edit, "SceneCoordinates");
            edit.Click += (_, _) =>
            {
                edit.Visibility = Visibility.Collapsed;
                var point = new TravelPoint { Name = entry.Name, SceneId = entry.Id,
                    IncludeSceneId = true, Coordinates = new[] { "0", "300", "0" } };
                Generate.Content = UiText.Travel.Teleport;
                var fields = new TravelEditor(this, point);
                sceneCoordinateAction = () => PrepareTrip(fields.Read());
                void Target()
                {
                    actionGuidance.Text = UiText.Travel.Destination + "  ·  " + fields.Destination;
                    Generate.IsEnabled = fields.Read(false) != null;
                }
                fields.Changed = Target;
                Target();
                Parameters.Children.Add(fields);
                Parameters.Children.Add(TravelActions(() => fields.Read(), () => entry.Name));
                ToolButton(Parameters, UiText.Travel.DefaultLocation).Click += (_, _) => ShowSelection();
                fields.FocusAxis();
            };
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

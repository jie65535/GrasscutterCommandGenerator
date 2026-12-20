// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using GrasscutterTools.Pages;
using GrasscutterTools.Servers;
using L = GrasscutterTools.UiText.Travel;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private enum TravelSection { Landmarks, Bookmarks, Recent, Raw }
        private TravelSection travelSection;

        private void OpenTravel(TravelSection section)
        {
            travelSection = section;
            form.SelectPage(form.Pages[nameof(PageScene)]);
        }

        private void OpenRaw(string kind)
        {
            if (travelSection == TravelSection.Raw && current is PageScene && CatalogView.IsVisible)
            {
                if (sceneKind == kind) return;
                sceneKind = kind;
                scope = 0;
                subgroup = null;
                UpdateFilterPrompt();
                UpdateTravelBar();
                FilterResults();
                return;
            }
            if (sceneKind != kind) catalogVisits.Remove(nameof(PageScene));
            sceneKind = kind;
            OpenTravel(TravelSection.Raw);
        }

        private void UpdateTravelBar()
        {
            TravelBar.Children.Clear();
            var row = new WrapPanel();
            TravelBar.Children.Add(row);
            void Tab(TravelSection section, string title, string kind = null)
            {
                var button = ToolButton(row, title);
                AutomationProperties.SetAutomationId(button, "TravelTab" + (kind ?? section.ToString()));
                button.MinHeight = 32;
                button.Padding = new Thickness(9, 4, 9, 4);
                bool selected = section == travelSection && (kind == null || sceneKind == kind);
                if (selected)
                {
                    button.SetResourceReference(BackgroundProperty, "Selection");
                    button.FontWeight = FontWeights.SemiBold;
                    AutomationProperties.SetItemStatus(button, UiText.Common.Selected);
                }
                button.Click += (_, _) =>
                {
                    if (selected) return;
                    if (kind == null) OpenTravel(section);
                    else OpenRaw(kind);
                };
            }
            Tab(TravelSection.Landmarks, LandmarkTitle);
            Tab(TravelSection.Bookmarks, L.Bookmarks);
            Tab(TravelSection.Recent, UiText.Play.RecentPlaces);
            Tab(TravelSection.Raw, sceneLabels.GetString("RbListScene.Text"), "Scene");
            Tab(TravelSection.Raw, sceneLabels.GetString("RbListDungeons.Text"), "Dungeon");
            Tab(TravelSection.Raw, sceneLabels.GetString("RbListCutScene.Text"), "Cutscene");

            var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(actions);
            AddPositionTools(actions);
            ToolButton(actions, L.EnterCoordinates).Click += (_, _) => ShowTravelInput(null);
            foreach (var b in actions.Children.OfType<Button>())
            {
                b.SetResourceReference(ForegroundProperty, "Accent");
                b.SetResourceReference(BackgroundProperty, "Card");
                b.MinHeight = 32;
            }
            void Align()
            {
                double available = row.ActualWidth - row.Children.OfType<Button>().Sum(b => b.DesiredSize.Width)
                    - actions.Children.OfType<Button>().Sum(b => b.DesiredSize.Width);
                actions.Margin = new Thickness(Math.Max(0, Math.Floor(available) - 2), 0, 0, 0);
            }
            row.SizeChanged += (_, _) => Align();
        }

        private void ShowTravelInput(TravelPoint point, OperationSession? origin = null)
        {
            if (current is not PageScene) return;
            if (travelSection == TravelSection.Raw) OpenTravel(TravelSection.Landmarks);
            landmarkPage?.Input(point, origin);
            if (origin.HasValue) UpdateTravelBar();
        }

        private void UpdateRecentTrips()
        {
            if (travelSection == TravelSection.Recent) landmarkPage?.RefreshList();
        }
    }
}

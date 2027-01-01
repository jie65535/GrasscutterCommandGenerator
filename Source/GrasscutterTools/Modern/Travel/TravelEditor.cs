// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using GrasscutterTools.Game;
using L = GrasscutterTools.UiText.Travel;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private void PrepareTrip(GameOperation trip)
        {
            if (trip == null) return;
            if (trip.Map.HasValue) catalogPrefs.Record("Scene/" + trip.Map);
            PrepareAction(trip);
        }

        private static string DestinationName(string id)
        {
            if (string.IsNullOrEmpty(id)) return L.CurrentMap;
            if (!IsTravelSceneId(id)) return L.SceneUnavailable;
            string name = SceneNameForTravel(id);
            return (name == ItemMap.EmptyName ? "" : name + "  ") + "#" + id;
        }

        /// <summary>Editable draft local to one destination. Only an explicit action reads it into the command dock.</summary>
        private sealed class TravelEditor : StackPanel
        {
            private readonly Workbench owner;
            internal readonly TextBox[] Axes = new TextBox[3];
            internal readonly TextBox Map = new() { Width = 102, MinHeight = 32 };
            internal Action Changed;
            internal string Destination => DestinationName(Map.Text.Trim());

            internal TravelEditor(Workbench owner, TravelPoint point)
            {
                this.owner = owner;
                var grid = new UniformGrid { Rows = 1, Margin = new Thickness(-3,4,-3,5) };
                Children.Add(grid);
                for (int i = 0; i < 3; i++)
                {
                    string axis = "XYZ"[i].ToString();
                    var column = new StackPanel { Margin = new Thickness(3,0,3,0) };
                    var input = Axes[i] = new TextBox { TextAlignment = TextAlignment.Center, MinHeight = 32, Padding = new Thickness(2,4,2,4) };
                    var label = ToolButton(column, axis);
                    label.Margin = new Thickness(0,0,0,3);
                    label.Padding = new Thickness(3);
                    label.ToolTip = L.SwitchJustThisAxisBetweenAFixed;
                    label.IsEnabled = !owner.IsShen;
                    string absolute = "", offset = "~";
                    label.Click += (_, _) =>
                    {
                        if (input.Text.StartsWith("~")) { offset = input.Text; input.Text = absolute; }
                        else { absolute = input.Text; input.Text = offset; }
                    };
                    column.Children.Add(input);
                    grid.Children.Add(column);
                    AutomationProperties.SetName(input, axis);
                    AutomationProperties.SetAutomationId(input, "Travel" + axis);
                    DataObject.AddPastingHandler(input, Paste);
                    input.TextChanged += (_, _) =>
                    {
                        label.Content = input.Text.StartsWith("~") ? axis + "  ~" : axis;
                        Changed?.Invoke();
                    };
                    input.PreviewKeyDown += (_, e) =>
                    {
                        if (e.Key is not (Key.Up or Key.Down) || !ParseCoordinate(input.Text, out var value, out var relative)) return;
                        e.Handled = true;
                        long next = (long)value + (e.Key == Key.Up ? 100 : -100);
                        if (next is >= int.MinValue and <= int.MaxValue)
                            input.Text = (relative ? "~" : "") + next.ToString(CultureInfo.InvariantCulture);
                    };
                }
                AutomationProperties.SetName(Map, L.MapId);
                AutomationProperties.SetAutomationId(Map, "TravelMap");
                Map.TextChanged += (_, _) => Changed?.Invoke();
                var mapRow = new DockPanel();
                DockPanel.SetDock(Map, Dock.Right);
                mapRow.Children.Add(Map);
                mapRow.Children.Add(new TextBlock { Text = L.MapId, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
                Children.Add(mapRow);
                var guide = new TextBlock { Text = L.PasteCoordinates, FontSize = 12, TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0,6,0,4) };
                guide.SetResourceReference(ForegroundProperty, "Subtle");
                Children.Add(guide);
                if (owner.IsShen) guide.Text = L.OpenShenNeedsAbsoluteCoordinates;
                else
                {
                    var presets = new WrapPanel();
                    void Preset(string title, params string[] xyz) =>
                        ToolButton(presets, title).Click += (_, _) => Fill(xyz, Map.Text);
                    Preset(L.OriginAtY300, "0","300","0");
                    Preset(L.Rise100, "~","~100","~");
                    Preset(L.Drop10, "~","~-10","~");
                    Children.Add(new Expander { Header = L.MoveFromHere, Content = presets, FontSize = 13 });
                }
                Fill(point?.Coordinates ?? new[] { "", "", "" }, point?.IncludeSceneId == true ? point.SceneId : "");
            }

            internal void Fill(string[] values, string map)
            {
                for (int i = 0; i < Axes.Length; ++i) Axes[i].Text = values[i];
                Map.Text = map ?? "";
            }

            internal void FocusAxis() { Axes[0].Focus(); Axes[0].SelectAll(); }

            private void Paste(object sender, DataObjectPastingEventArgs e)
            {
                if (e.DataObject.GetData(DataFormats.UnicodeText) is not string text || ParseCoordinate(text, out _, out _)) return;
                e.CancelCommand();
                var trip = TripText.Parse(text);
                if (trip == null) { owner.Notify(UiText.Play.InvalidPaste); return; }
                Fill(trip.Coordinates, trip.Map?.ToString());
            }

            internal GameOperation Read(bool explain = true)
            {
                var xyz = Axes.Select(t => t.Text.Trim()).ToArray();
                for (int i = 0; i < 3; ++i)
                {
                    if (owner.IsShen ? ShenActions.IsAbsoluteCoordinate(xyz[i]) : ParseCoordinate(xyz[i], out _, out _)) continue;
                    if (explain)
                    {
                        Axes[i].Focus();
                        Axes[i].SelectAll();
                        owner.Notify(owner.IsShen ? L.OpenShenNeedsAbsoluteCoordinates : "XYZ"[i] + " · " + L.EnterAWholeNumberSuchAs0);
                    }
                    return null;
                }
                var id = Map.Text.Trim();
                if (id.Length > 0 && !IsTravelSceneId(id))
                {
                    if (explain) { Map.Focus(); Map.SelectAll(); owner.Notify(L.MapId + " · " + L.EnterAWholeNumberSuchAs0); }
                    return null;
                }
                return new GameOperation { Kind = OperationKind.Teleport, Coordinates = xyz,
                    Map = id.Length == 0 ? null : int.Parse(id, CultureInfo.InvariantCulture) };
            }
        }
    }
}

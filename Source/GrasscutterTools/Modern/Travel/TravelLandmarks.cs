// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GrasscutterTools.Game;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal static string LandmarkTitle => UiText.Travel.Landmarks;

        private sealed class Landmark
        {
            public string Name => Point.Name;
            public string Hint => Name + "\n" + UiText.Travel.DoubleClickToTeleport;
            public override string ToString() => Name;
            public TravelPoint Point { get; set; }
            public string Search { get; set; }
            public string PointId { get; set; }
            public string Caption => Kind is "bookmark" or "recent"
                ? SceneName + "  ·  " + string.Join("  ", Point.Coordinates)
                : Kind == "scene" ? KindTitle + "  ·  #" + Point.SceneId
                : KindTitle + "  ·  #" + PointId + "  ·  " + SceneName;
            public string Key => Point.SceneId + "/" + PointId;
            public bool Visited { get; set; }
            public string[] Names { get; set; }
            public string Region { get; set; }
            public string SceneName { get; set; }
            public string Kind { get; set; }
            public string KindTitle => Kind switch
            {
                "current" => UiText.Play.Current,
                "custom" => UiText.Travel.Coordinates,
                "scene" => Properties.Resources.PageSceneTitle,
                "bookmark" => UiText.Travel.Bookmarks,
                "recent" => UiText.Play.RecentPlaces,
                "viewpoint" => UiText.Travel.Viewpoint,
                "waypoint" => UiText.Travel.Waypoint,
                "statue" => UiText.Travel.Statue,
                "domain" => UiText.Travel.Domain,
                _ => UiText.Travel.Special
            };
        }

        private List<Landmark> travelDirectory;
        private List<Landmark> ReadLandmarks()
        {
            if (travelDirectory != null) return travelDirectory;
            using var tables = new GameText();
            using var reader = new StringReader(tables.ReadTravel("Landmarks"));
            var aliases = new Dictionary<(string, string), string[]>();
            while (reader.ReadLine() is string line)
            {
                var old = line.Split('\t');
                aliases.Add((old[0], old[1]), old.Skip(5).ToArray());
            }

            var result = new List<Landmark>();
            var seen = new HashSet<(string, string)>();
            foreach (var table in new[] { "Waypoints", "Viewpoints" })
            {
                using var rows = new StringReader(tables.ReadTravel(table));
                while (rows.ReadLine() is string row)
                {
                    var v = row.Split('\t');
                    if (v.Length != 15 || !seen.Add((v[0], v[1]))) throw new InvalidDataException(table);
                    string name = Localization.LocalizationService.Select(v, 5);
                    var point = new TravelPoint
                    {
                        SceneId = v[0], IncludeSceneId = true, Name = name,
                        Coordinates = new[] { Coordinate(v[2]), Coordinate(v[3], true), Coordinate(v[4]) }
                    };
                    if (!point.Valid) throw new InvalidDataException(name);
                    var names = v.Skip(5).Take(4).ToList();
                    if (aliases.TryGetValue((v[0], v[1]), out var old)) names.AddRange(old);
                    var item = new Landmark
                    {
                        Point = point, PointId = v[1], Kind = v[9],
                        SceneName = SceneNameForTravel(v[0]),
                        Region = Localization.LocalizationService.Select(v, 11),
                        Names = names.Select(n => n.Split('·').Last().Trim()).Distinct().ToArray()
                    };
                    item.Visited = item.Kind == "viewpoint" && catalogPrefs.VisitedViewpoints.Contains(item.Key);
                    item.Search = string.Join(" ", names) + " " + v[10] + " " + item.KindTitle + " " + item.Region + " " + item.SceneName + " " + item.PointId;
                    result.Add(item);
                }
            }
            return travelDirectory = result;
        }

        // The command editor accepts whole units. Round height upwards to avoid placing a player below the mark.
        private static string Coordinate(string text, bool height = false)
        {
            var n = decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
            return (height ? decimal.Ceiling(n) : decimal.Round(n, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture);
        }

        private static string SceneNameForTravel(string id) => id switch
        {
            "1004" => UiText.Travel.KnightsOfFavoniusHQ,
            "1008" => UiText.Travel.FavoniusCathedral,
            "11" => UiText.Travel.SeaOfBygoneEras,
            "101" => UiText.Travel.AncientSacredMountain,
            "102" => UiText.Travel.FrostMoon,
            "103" => UiText.Travel.TempleOfSpace,
            _ => GameData.Scenes[int.Parse(id, CultureInfo.InvariantCulture)]
        };
    }
}

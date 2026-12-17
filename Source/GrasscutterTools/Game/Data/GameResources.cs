/**
 *  Grasscutter Tools
 *  Copyright (C) 2023 jie65535
 *
 *  This program is free software: you can redistribute it and/or modify
 *  it under the terms of the GNU Affero General Public License as published
 *  by the Free Software Foundation, either version 3 of the License, or
 *  (at your option) any later version.
 *
 *  This program is distributed in the hope that it will be useful,
 *  but WITHOUT ANY WARRANTY; without even the implied warranty of
 *  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 *  GNU Affero General Public License for more details.
 *
 *  You should have received a copy of the GNU Affero General Public License
 *  along with this program.  If not, see <https://www.gnu.org/licenses/>.
 *
 **/

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using GrasscutterTools.Game.CutScene;
using GrasscutterTools.Game.Data.Excels;
using GrasscutterTools.Game.Inventory;
using GrasscutterTools.Game.Props;
using GrasscutterTools.Utils;

using Newtonsoft.Json;

namespace GrasscutterTools.Game.Data
{
    internal class GameResources
    {
        public Dictionary<int, AchievementData> AchievementData { get; set; }

        public Dictionary<int, AvatarData> AvatarData { get; set; }

        public Dictionary<int, HomeWorldBgmData> HomeWorldBgmData { get; set; }

        public Dictionary<int, DungeonData> DungeonData { get; set; }

        public Dictionary<int, GadgetData> GadgetData { get; set; }

        public List<GatherData> GatherData { get; set; }

        public Dictionary<int, HomeWorldFurnitureData> HomeWorldFurnitureData { get; set; }

        public Dictionary<int, MainQuestData> MainQuestData { get; set; }

        public Dictionary<int, QuestData> QuestData { get; set; }

        private readonly Dictionary<int, long> questChapterTitles;

        public Dictionary<int, MaterialData> MaterialData { get; set; }

        public Dictionary<int, MonsterData> MonsterData { get; set; }

        public Dictionary<int, ReliquaryData> ReliquaryData { get; set; }

        public List<ReliquarySetData> ReliquarySetData { get; set; }

        public List<EquipAffixData> EquipAffixData { get; set; }

        public Dictionary<int, SceneData> SceneData { get; set; }

        public List<SceneTagData> SceneTagData { get; set; }

        public Dictionary<int, WeaponData> WeaponData { get; set; }

        public TextMapData TextMapData { get; set; }

        public List<WeatherData> WeatherData { get; set; }
        public List<CutSceneItem> CutSceneData { get; set; }

        public GameResources(string resourcesDirPath, TextMapData textMapData)
        {
            TextMapData = textMapData;

            var properties = typeof(GameResources).GetProperties();
            foreach (var property in properties)
            {
                var type = property.PropertyType;
                if (!type.IsGenericType) continue;
                var genericArguments = type.GetGenericArguments();
                ResourceTypeAttribute attribute = null;
                foreach (var it in genericArguments)
                {
                    var attributes = it.GetCustomAttributes(typeof(ResourceTypeAttribute), true);
                    if (attributes.Length == 0) continue;
                    attribute = (ResourceTypeAttribute)attributes[0];
                    type = it;
                }
                if (attribute == null) continue;
                var dataFile = Path.Combine(resourcesDirPath, "ExcelBinOutput", attribute.Name);
                var data = LoadDataFile(type, dataFile);
                property.SetValue(this, data, null);
            }

            questChapterTitles = LoadQuestDefinitions(resourcesDirPath, MainQuestData, QuestData);

            var illegalWeaponIds = new SparseSet(
                "10000-10008, 11411, 11506-11508, 12505, 12506, 12508, 12509," +
                "13503, 13506, 14411, 14503, 14508, 15504-15506, 20001");
            foreach (var id in WeaponData.Keys.Where(id => illegalWeaponIds.Contains(id)).ToList())
                WeaponData.Remove(id);

            var illegalRelicIds = new SparseSet(
                "20002, 20004, 23300-24825"
            );
            //var illegalRelicIds = new SparseSet(
            //    "20001, 23300-23340, 23383-23385, 78310-78554, 99310-99554"
            //);
            foreach (var id in ReliquaryData.Keys.Where(id => illegalRelicIds.Contains(id)).ToList())
                ReliquaryData.Remove(id);

            var illegalItemIds = new SparseSet(
                "3004-3008, 3018-3022"
            );
            //var illegalItemIds = new SparseSet(
            //    "3004-3008, 3018-3022, 100086, 100087, 100100-101000, 101106-101110, 101306, 101500-104000," +
            //    "105001, 105004, 106000-107000, 107011, 108000, 109000-110000," +
            //    "115000-130000, 200200-200899, 220050, 220054"
            //);
            foreach (var id in MaterialData.Keys.Where(id => illegalItemIds.Contains(id)).ToList())
                MaterialData.Remove(id);

        }

        private sealed class QuestChapter
        {
            [JsonProperty("id")]
            public int Id { get; set; }

            [JsonProperty("chapterTitleTextMapHash")]
            public long TitleHash { get; set; }
        }

        // Excel omits many subquests. BinOutput has the complete records and
        // short objective hashes; filenames may be hashes rather than quest IDs.
        internal static Dictionary<int, long> LoadQuestDefinitions(string root,
            IDictionary<int, MainQuestData> main, IDictionary<int, QuestData> sub)
        {
            var chapters = new Dictionary<int, long>();
            var chapterPath = Path.Combine(root, "ExcelBinOutput", "ChapterExcelConfigData.json");
            if (File.Exists(chapterPath))
                foreach (var chapter in JsonConvert.DeserializeObject<List<QuestChapter>>(File.ReadAllText(chapterPath)))
                    chapters.Add(chapter.Id, chapter.TitleHash);

            var directory = Path.Combine(root, "BinOutput", "Quest");
            if (!Directory.Exists(directory)) return chapters; // Older Excel-only dumps still work.
            var parents = new Dictionary<int, MainQuestData>();
            var children = new Dictionary<int, QuestData>();
            foreach (var path in Directory.EnumerateFiles(directory, "*.json").OrderBy(it => it, StringComparer.Ordinal))
            {
                var parent = JsonConvert.DeserializeObject<MainQuestData>(File.ReadAllText(path));
                if (parent == null || parent.Id <= 0 || parents.ContainsKey(parent.Id))
                    throw new InvalidDataException("Invalid or duplicate main quest: " + path);
                parents.Add(parent.Id, parent);
                foreach (var quest in parent.SubQuests ?? Enumerable.Empty<QuestData>())
                {
                    if (quest.Id <= 0 || children.ContainsKey(quest.Id) ||
                        (quest.MainId != 0 && quest.MainId != parent.Id))
                        throw new InvalidDataException("Invalid or duplicate subquest in " + path);
                    quest.MainId = parent.Id;
                    children.Add(quest.Id, quest);
                }
            }
            // Validate all definitions before changing either destination.
            foreach (var pair in parents) main[pair.Key] = pair.Value;
            foreach (var pair in children) sub[pair.Key] = pair.Value;
            return chapters;
        }

        private static object LoadDataFile(Type type, string path)
        {
            IList list = null;
            try
            {
                list = (IList)JsonConvert.DeserializeObject(File.ReadAllText(path), typeof(List<>).MakeGenericType(type));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to load \"{path}\", Exception={ex}");
            }
            if (type.IsSubclassOf(typeof(GameResource)))
            {
                var dicType = typeof(Dictionary<,>).MakeGenericType(typeof(int), type);
                var dic = (IDictionary)Activator.CreateInstance(dicType);
                if (list != null)
                {
                    foreach (GameResource gameResource in list)
                    {
                        if (gameResource.Id == 0) continue;
                        dic.Add(gameResource.Id, gameResource);
                    }
                }
                return dic;
            }
            else
            {
                if (list == null)
                    list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(type));
                return list;
            }
        }

        private Dictionary<string, string> Languages = new Dictionary<string, string>
        {
            ["zh-cn"] = "zh-cn",
            ["zh-tw"] = "zh-tw",
            ["en-us"] = "en-us",
            ["ru-ru"] = "ru-ru",
        };

        // A title and its short objective may come from different game versions.
        // Only replace a missing field. A valid objective can contain " - " itself.
        internal static string FillQuestName(string existing, string title, string description)
        {
            const string separator = " - ";
            if (existing == ItemMap.EmptyName)
                return title + separator + description;
            const string missing = @"(?:\[N/A\] \d+|\?\?\?)";
            if (!Regex.IsMatch(title, "^" + missing + "$"))
                existing = Regex.Replace(existing, "^" + missing + "(?= - )", _ => title);
            if (!Regex.IsMatch(description, "^" + missing + "$"))
                existing = Regex.Replace(existing, " - " + missing + "$", _ => separator + description);
            return existing;
        }

        internal static string QuestName(string existing, QuestData quest, MainQuestData parent,
            IReadOnlyDictionary<int, long> chapters, TextMapData texts)
        {
            var title = texts.GetText((parent?.TitleTextMapHash ?? 0).ToString());
            if (!texts.TryGetText(quest.DescTextMapHash.ToString(), out var description)
                && quest.StepDescTextMapHash != 0)
                description = texts.GetText(quest.StepDescTextMapHash.ToString());
            if (existing == ItemMap.EmptyName && parent != null &&
                chapters.TryGetValue(parent.ChapterId, out var chapterHash) &&
                texts.TryGetText(chapterHash.ToString(), out var chapter))
                title = chapter + " · " + title;
            return FillQuestName(existing, title, description);
        }

        private void WriteWeather(string path, ItemMapGroup previous = null)
        {
            var byScene = WeatherData.ToLookup(it => it.SceneId.ToString());
            var scenes = previous == null
                ? WeatherData.Select(it => it.SceneId).Distinct().OrderBy(id => id).Select(id => id.ToString())
                : previous.Keys.Union(byScene.Select(group => group.Key));

            using var writer = new StreamWriter(path, false, Encoding.UTF8);
            foreach (var scene in scenes)
            {
                writer.WriteLine("// " + scene);
                var ids = new HashSet<int>();
                if (previous != null && previous.TryGetValue(scene, out var oldWeather))
                {
                    ids.UnionWith(oldWeather.Ids);
                    foreach (var line in oldWeather.Lines)
                        writer.WriteLine(line);
                }
                foreach (var weather in byScene[scene])
                {
                    if (!ids.Add(weather.AreaId)) continue;
                    var profile = weather.ProfileName ?? "";
                    var name = profile.Substring(profile.LastIndexOf('/') + 1).Replace("ESP_", "");
                    writer.WriteLine($"{weather.AreaId}:{(string.IsNullOrWhiteSpace(name) ? weather.AreaId.ToString() : name)}");
                }
            }
        }

        public void ConvertResources(string projectResourcesDir)
        {
            var currentCultureInfo = Thread.CurrentThread.CurrentUICulture;
            try
            {
                var sb = new StringBuilder(MaterialData.Count * 24);
                var avatars = MaterialData.Values.Where(it => it.MaterialType == "MATERIAL_AVATAR").ToList();
                foreach (var language in Languages)
                {
                    var dir = Path.Combine(projectResourcesDir, language.Key);
                    TextMapData.LoadTextMapByLanguage(language.Value);

                    Thread.CurrentThread.CurrentUICulture = new CultureInfo(language.Key);
                    GameData.LoadResources();

                    // The UI shares zh-cn with zh-tw and en-us with ru-ru.
                    if (language.Key is "zh-cn" or "en-us")
                    {
                        var weatherPath = Path.Combine(dir, "Weather.txt");
                        var weather = File.Exists(weatherPath)
                            ? new ItemMapGroup(File.ReadAllText(weatherPath))
                            : GameData.Weathers;
                        WriteWeather(weatherPath, weather);
                    }

                    #region Achievement

                    // Achievement
                    File.WriteAllLines(
                        Path.Combine(dir, "Achievement.txt"),
                        AchievementData.Values.Where(it => it.IsUsed)
                            .Select(it => $"{it.Id}:{TextMapData.GetText(it.TitleTextMapHash.ToString())} - {TextMapData.GetText(it.DescTextMapHash.ToString())}"),
                        Encoding.UTF8);

                    #endregion Achievement

                    #region Artifact

                    // Artifact
                    File.WriteAllLines(
                        Path.Combine(dir, "Artifact.txt"),
                        ReliquaryData.Values.OrderBy(it => it.Id).Select(it => $"{it.Id}:{TextMapData.GetText(it.NameTextMapHash.ToString())}"),
                        Encoding.UTF8);

                    // ArtifactCat (套装)
                    var affixNameMap = EquipAffixData
                        .Where(a => a.Level == 0 && a.NameTextMapHash != 0)
                        .ToDictionary(a => a.Id, a => a.NameTextMapHash);
                    sb.Clear();
                    foreach (var set in ReliquarySetData.Where(s => s.ContainsList != null && s.ContainsList.Count > 0))
                    {
                        var derivedId = set.ContainsList[0] / 1000;
                        string name = null;
                        if (set.EquipAffixId != 0 && affixNameMap.TryGetValue(set.EquipAffixId, out var nameHash))
                            name = TextMapData.GetText(nameHash.ToString());
                        if (name == null || name.StartsWith("[N/A]"))
                            name = GameData.ArtifactCats[derivedId];
                        if (name == ItemMap.EmptyName)
                            continue;
                        sb.AppendFormat("{0}:{1}", derivedId, name).AppendLine();
                    }
                    File.WriteAllText(Path.Combine(dir, "ArtifactCat.txt"), sb.ToString(), Encoding.UTF8);

                    #endregion Artifact

                    #region Avatar

                    // Avatar
                    File.WriteAllLines(
                        Path.Combine(dir, "Avatar.txt"),
                        avatars.Select(it => $"{it.Id}:{TextMapData.GetText(it.NameTextMapHash.ToString())}")
                            .Concat(AvatarData.Values.Where(it => !avatars.Any(material => material.Id == QuickCommands.AvatarCatalogId(it.Id)))
                                .Select(it => $"{QuickCommands.AvatarCatalogId(it.Id)}:{TextMapData.GetText(it.NameTextMapHash.ToString())}")),
                        Encoding.UTF8);

                    #endregion Avatar

                    #region Dungeon
                    
                    // Dungeon
                    sb.Clear();
                    foreach (var it in DungeonData.Values)
                    {
                        if (!TextMapData.TryGetText(it.NameTextMapHash.ToString(), out var name))
                        {
                            var temp = GameData.Dungeons[it.Id];
                            if (temp != ItemMap.EmptyName)
                                name = temp;
                        }

                        sb.AppendFormat("{0}:{1}", it.Id, name).AppendLine();
                    }
                    File.WriteAllText(
                        Path.Combine(dir, "Dungeon.txt"),
                        sb.ToString(),
                        Encoding.UTF8);
                    //File.WriteAllLines(
                    //    Path.Combine(dir, "Dungeon.txt"),
                    //    DungeonData.Values.Select(it => $"{it.Id}:{TextMapData.GetText(it.NameTextMapHash.ToString())}"),
                    //    Encoding.UTF8);

                    #endregion Dungeon

                    #region Gadget

                    // Gadget
                    sb.Clear();
                    var gatherMap = new Dictionary<int, int>(GatherData.Count);
                    foreach (var it in GatherData.Where(it => !gatherMap.ContainsKey(it.GadgetId)))
                        gatherMap.Add(it.GadgetId, it.ItemId);
                    var furnitureMap = new Dictionary<int, long>(HomeWorldFurnitureData.Count);
                    foreach (var it in HomeWorldFurnitureData.Values.Where(it => it.FurnitureGadgetId != null))
                        foreach (var gadgetId in it.FurnitureGadgetId.Where(id => id > 0 && !furnitureMap.ContainsKey(id)))
                            furnitureMap.Add(gadgetId, it.NameTextMapHash);
                    var oldFirst = language.Key.StartsWith("zh");
                    foreach (var gadgetTypes in GadgetData.Values.OrderBy(it => it.Id).GroupBy(it => it.Type))
                    {
                        sb.Append("// ").AppendLine(GadgetType.ToTranslatedString(gadgetTypes.Key, language.Key));
                        foreach (var it in gadgetTypes)
                        {
                            var name = oldFirst ? GameData.Gadgets[it.Id] : ItemMap.EmptyName;

                            if (name == ItemMap.EmptyName)
                            {
                                if (!TextMapData.TryGetText(it.NameTextMapHash.ToString(), out name)
                                    && !TextMapData.TryGetText(it.InteractNameTextMapHash.ToString(), out name))
                                {
                                    if (gatherMap.TryGetValue(it.Id, out var itemId)
                                        && MaterialData.TryGetValue(itemId, out var item))
                                    {
                                        name = TextMapData.GetText(item.NameTextMapHash.ToString());
                                    }
                                    else if (furnitureMap.TryGetValue(it.Id, out var hash))
                                    {
                                        name = TextMapData.GetText(hash.ToString());
                                    }
                                    else if (!string.IsNullOrEmpty(it.JsonName))
                                    {
                                        name = it.JsonName;
                                    }
                                    else if (!oldFirst)
                                    {
                                        var temp = GameData.Gadgets[it.Id];
                                        if (temp != ItemMap.EmptyName)
                                            name = temp;
                                    }
                                }
                            }

                            sb.AppendFormat("{0}:{1}", it.Id, name).AppendLine();
                        }
                        sb.AppendLine();
                    }

                    // 旧的数据
                    //var old = GameData.Gadgets.AllIds.Where(it => !GadgetData.ContainsKey(it));
                    //if (old.Any())
                    //{
                    //    sb.AppendLine("// Old lines");
                    //    foreach (var it in old)
                    //        sb.AppendFormat("{0}:{1}", it, GameData.Gadgets[it]).AppendLine();
                    //}

                    File.WriteAllText(
                        Path.Combine(dir, "Gadget.txt"),
                        sb.ToString(),
                        Encoding.UTF8);

                    #endregion Gadget

                    #region Item

                    // Item
                    sb.Clear();
                    foreach (var itemTypes in MaterialData.Values.GroupBy(it => it.ItemType))
                    {
                        sb.Append("// ").AppendLine(itemTypes.Key.ToTranslatedString(language.Key));
                        if (itemTypes.Key == ItemType.ITEM_MATERIAL)
                        {
                            foreach (var m in itemTypes
                                         .GroupBy(it => it.MaterialType)
                                         .Where(it => it.Key != "MATERIAL_NONE")
                                         .OrderBy(it => it.Average(m => m.Id)))
                            {
                                sb.Append("// ").AppendLine(m.Key != null ? MaterialType.ToTranslatedString(m.Key, language.Key) : "Unknown");

                                if (m.Key == "MATERIAL_BGM")
                                {
                                    foreach (var materialData in m)
                                    {
                                        var param = int.Parse(materialData.ItemUse[0].UseParam[0]);
                                        var name = HomeWorldBgmData.ContainsKey(param) ? TextMapData.GetText(
                                            HomeWorldBgmData[param].BgmNameTextMapHash.ToString()) : string.Empty;
                                        sb.AppendFormat("{0}:{1} - {2}",
                                            materialData.Id,
                                            TextMapData.GetText(materialData.NameTextMapHash.ToString()),
                                            name);
                                        sb.AppendLine();
                                    }
                                }
                                else
                                {
                                    foreach (var materialData in m)
                                        sb.AppendFormat("{0}:{1}", materialData.Id, TextMapData.GetText(materialData.NameTextMapHash.ToString())).AppendLine();
                                }
                                sb.AppendLine();
                            }
                        }
                        else
                        {
                            foreach (var materialData in itemTypes)
                                sb.AppendFormat("{0}:{1}", materialData.Id, TextMapData.GetText(materialData.NameTextMapHash.ToString())).AppendLine();
                            sb.AppendLine();
                        }
                    }

                    sb.Append("// ").AppendLine(ItemType.ITEM_FURNITURE.ToTranslatedString(language.Key));
                    foreach (var value in HomeWorldFurnitureData.Values)
                        sb.AppendFormat("{0}:{1}", value.Id, TextMapData.GetText(value.NameTextMapHash.ToString())).AppendLine();

                    File.WriteAllText(Path.Combine(dir, "Item.txt"), sb.ToString(), Encoding.UTF8);

                    #endregion Item

                    #region Monsters

                    // Monsters
                    sb.Clear();
                    foreach (var monsterType in MonsterData.Values.OrderBy(it => it.Id)
                                 .GroupBy(it => it.Type)
                                 .OrderBy(it => it.Key))
                    {
                        sb.Append("// ").AppendLine(monsterType.Key.ToTranslatedString(language.Key));
                        foreach (var monsterData in monsterType)
                        {
                            if (TextMapData.TryGetText(monsterData.NameTextMapHash.ToString(), out var text))
                            {
                                sb.AppendFormat("{0}:{1}", monsterData.Id, text);
                            }
                            else
                            {
                                var name = GameData.Monsters[monsterData.Id];
                                if (name == ItemMap.EmptyName)
                                    sb.AppendFormat("{0}:{1} - {2}", monsterData.Id, monsterData.MonsterName, text);
                                else
                                    sb.AppendFormat("{0}:{1}", monsterData.Id, name);
                            }
                            sb.AppendLine();
                        }
                        sb.AppendLine();
                    }
                    File.WriteAllText(
                        Path.Combine(dir, "Monsters.txt"),
                        sb.ToString(),
                        Encoding.UTF8);

                    #endregion Monsters

                    #region Quest

                    // Quest
                    sb.Clear();
                    // Keep historical quests and their curated order when a newer dump omits them.
                    var questPath = Path.Combine(dir, "Quest.txt");
                    var previous = File.Exists(questPath) ? new ItemMap(File.ReadAllText(questPath)) : GameData.Quests;
                    var questIds = previous.Ids.Concat(QuestData.Keys.OrderBy(id => id)).Distinct();
                    foreach (var id in questIds)
                    {
                        var name = previous[id];
                        if (QuestData.TryGetValue(id, out var it)
                            && (name == ItemMap.EmptyName || name.Contains("[N/A]") || name.Contains("???")))
                        {
                            MainQuestData.TryGetValue(it.MainId, out var mainQuest);
                            name = QuestName(name, it, mainQuest, questChapterTitles, TextMapData);
                        }
                        sb.AppendFormat("{0}:{1}", id, name).AppendLine();
                    }
                    File.WriteAllText(questPath, sb.ToString(), Encoding.UTF8);

                    #endregion Quest

                    #region Scene

                    // Scene
                    sb.Clear();
                    foreach (var it in DungeonData.Values)
                    {
                        var scene = SceneData[it.SceneId];
                        scene.NameTextMapHash = it.NameTextMapHash;
                    }
                    foreach (var it in SceneData.Values.OrderBy(it => it.Id))
                    {
                        if (it.NameTextMapHash == 0 || !TextMapData.TryGetText(it.NameTextMapHash.ToString(), out var name))
                        {
                            name = GameData.Scenes[it.Id];
                            if (name == ItemMap.EmptyName)
                                name = it.ScriptData;
                        }
                        if (string.IsNullOrWhiteSpace(name))
                            name = $"{it.SceneType} {it.Id}";
                        sb.AppendLine($"{it.Id}:{name}");
                    }
                    File.WriteAllText(
                        Path.Combine(dir, "Scene.txt"),
                        sb.ToString(),
                        Encoding.UTF8);

                    #endregion Scene

                    #region CutScene

                    // CutScene
                    File.WriteAllLines(
                        Path.Combine(dir, "Cutscene.txt"),
                        CutSceneData.Select(it =>
                        {
                            var text = GameData.CutScenes[it.Id];
                            return text == ItemMap.EmptyName
                                ? $"{it.Id}:{it.Path.Substring(it.Path.IndexOf('/') + 1)}"
                                : $"{it.Id}:{text}";
                        }), Encoding.UTF8);

                    #endregion CutScene

                    #region Weapon

                    // Weapon
                    File.WriteAllLines(
                        Path.Combine(dir, "Weapon.txt"),
                        WeaponData.Values.Select(it => $"{it.Id}:{TextMapData.GetText(it.NameTextMapHash.ToString())}"),
                        Encoding.UTF8);

                    #endregion Weapon
                }

                #region SceneTag

                // SceneTag

                sb.Clear();

                foreach (var scene in SceneTagData
                             .GroupBy(it => it.SceneId))
                {
                    sb.Append("// ").AppendLine(scene.Key.ToString());
                    foreach (var sceneTag in scene)
                        sb.AppendLine($"{sceneTag.Id}:{sceneTag.ResourceLabel()}");
                }
                File.WriteAllText(
                    Path.Combine(projectResourcesDir, "SceneTag.txt"),
                    sb.ToString(),
                    Encoding.UTF8);

                #endregion

                WriteWeather(Path.Combine(projectResourcesDir, "Weather.txt"));

                File.WriteAllLines(
                    Path.Combine(projectResourcesDir, "AvatarColor.txt"),
                    avatars.Join(AvatarData.Values, material => material.Id, avatar => QuickCommands.AvatarCatalogId(avatar.Id),
                        (material, avatar) => $"{material.Id}:{(int)avatar.QualityType}"),
                    Encoding.UTF8);

                File.WriteAllLines(
                    Path.Combine(projectResourcesDir, "WeaponColor.txt"),
                    WeaponData.Values.Select(it => $"{it.Id}:{(it.RankLevel >= 5 ? "yellow" : it.RankLevel >= 4 ? "purple" : "blue")}"),
                    Encoding.UTF8);

                var formalIds = new HashSet<int>(avatars.Select(it => it.Id));
                File.WriteAllText(Path.Combine(projectResourcesDir, "CatalogTraits.json"), JsonConvert.SerializeObject(new
                {
                    Avatars = AvatarData.Values.ToDictionary(it => QuickCommands.AvatarCatalogId(it.Id), it => new CatalogTraits.Avatar
                    {
                        FullId = it.Id, Formal = formalIds.Contains(QuickCommands.AvatarCatalogId(it.Id)),
                        WeaponType = CatalogTraits.ParseWeaponType(it.WeaponType), Stars = (int)it.QualityType
                    }),
                    Weapons = WeaponData.Values.ToDictionary(it => it.Id, it => CatalogTraits.ParseWeaponType(it.WeaponType))
                }, Formatting.Indented), Encoding.UTF8);
            }
            finally
            {
                Thread.CurrentThread.CurrentUICulture = currentCultureInfo;
            }
        }
    }
}

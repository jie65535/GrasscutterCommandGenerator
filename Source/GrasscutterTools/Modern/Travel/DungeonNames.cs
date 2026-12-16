// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        // Map entrance names differ from the challenges shown in the game data.
        // Localized entranceName → id pairs from genshin-db 5.2.15 (MIT, © 2020 theBowja),
        // filtered against our Dungeon.txt. No remote lookup, scene ID conversion or ranges.
        // https://github.com/theBowja/genshin-db/tree/main/src/data/English/domains
        private static class DungeonNames
        {
            private static readonly Dictionary<int, string[]> byId = new();
            private static readonly List<string[]> entrances = new();
            private static readonly string[] ascension =
            {
                "冒险等阶突破", "冒險等階突破", "Adventure Rank Ascension", "Возвышение ранга приключений",
                "冒险等级突破", "冒險等級突破", "世界等级突破", "世界等級突破", "AR ascension", "AR ascention",
                "World level ascension", "Повышение уровня мира", "突破任务", "突破任務"
            };

            static DungeonNames()
            {
                // Repeated names in the local dungeon table. The IDs do not establish
                // which adventure rank or quest step a particular server expects.
                foreach (int id in new[] { 2008, 2012, 2014, 2016, 2017 }) byId.Add(id, ascension);
                Add("忘却之峡", "忘卻之峽", "Forsaken Rift", "Забытый каньон",
                    4210, 4211, 4212, 4213, 4220, 4221, 4222, 4223, 4230, 4231, 4232, 4233);
                Add("塞西莉亚苗圃", "塞西莉亞苗圃", "Cecilia Garden", "Сад Сесилии",
                    4310, 4311, 4312, 4313, 4320, 4321, 4322, 4323, 4330, 4331, 4332, 4333);
                Add("砂流之庭", "砂流之庭", "Court of Flowing Sand", "Зал текущего песка",
                    4340, 4341, 4342, 4343, 4350, 4351, 4352, 4353, 4360, 4361, 4362, 4363);
                Add("有顶塔", "有頂塔", "Tower of Abject Pride", "Башня презренной гордости",
                    4370, 4371, 4372, 4373, 4374, 4375, 4376, 4377, 4378, 4379, 4380, 4381);
                Add("深古瞭望所", "深古瞭望所", "Ancient Watchtower", "Древний дозорный пункт",
                    4382, 4383, 4384, 4385, 4386, 4387, 4388, 4389, 4390, 4391, 4392, 4393);
                Add("菫色之庭", "菫色之庭", "Violet Court", "Фиалковый зал",
                    4400, 4401, 4402, 4403, 4410, 4411, 4412, 4413, 4420, 4421, 4422, 4423);
                Add("昏识塔", "昏識塔", "Steeple of Ignorance", "Башня невежества",
                    4430, 4431, 4432, 4433, 4440, 4441, 4442, 4443, 4450, 4451, 4452, 4453);
                Add("蕴火的幽墟", "蘊火的幽墟", "Blazing Ruins", "Огненные руины",
                    4434, 4435, 4436, 4437, 4444, 4445, 4446, 4447, 4454, 4455, 4456, 4457);
                Add("苍白的遗荣", "蒼白的遺榮", "Pale Forgotten Glory", "Бледный забытый цветок",
                    4460, 4461, 4462, 4463, 4490, 4491, 4492, 4493, 4494, 4495, 4496, 4497);
                Add("深潮的余响", "深潮的餘響", "Echoes of the Deep Tides", "Эхо глубоких приливов",
                    4470, 4471, 4472, 4473, 4500, 4501, 4502, 4503, 4504, 4505, 4506, 4507);
                Add("罪祸的终末", "罪禍的終末", "Denouement of Sin", "Конец греха",
                    4480, 4481, 4482, 4483);
                Add("临瀑之城", "臨瀑之城", "Waterfall Wen", "Город гроз",
                    4484, 4485, 4486, 4487);
                Add("褪色的剧场", "褪色的劇場", "Faded Theater", "Обветшалый театр",
                    4510, 4511, 4512, 4513);
                Add("无光的深都", "無光的深都", "Lightless Capital", "Столица непроглядной тьмы",
                    4651, 4652, 4653, 4654, 4655, 4656, 4657, 4658, 4659, 4660, 4661, 4662);
                Add("霜凝的机枢", "霜凝的機樞", "Frostladen Machinery", "Покрытая инеем машинерия",
                    4665, 4666, 4667, 4668);
                Add("失落的月庭", "失落的月庭", "Lost Mooncourt", "Заброшенный лунный двор",
                    4671, 4672, 4673, 4674, 4675, 4676, 4677, 4678, 4679, 4680, 4681, 4682);
                Add("月童的库藏", "月童的庫藏", "Moonchild's Treasures", "Сокровища Детей луны",
                    4683, 4684, 4685, 4686);
                Add("山风的荆冕", "山風的荊冕", "Thorny Crown of the Mountain Wind", "Терновый венец горного ветра",
                    4687, 4688, 4689, 4690);
                Add("荒坠的圣迹", "荒墜的聖跡", "Relics of the Fallen Grace", "Заброшенные святыни",
                    4691, 4692, 4693, 4694, 4695, 4696, 4697, 4698, 4699, 4700, 4701, 4702);
                Add("逆悬的冰河", "逆懸的冰河", "Inverted Glacier", "Перевёрнутый ледник",
                    4703, 4704, 4705, 4706);
                Add("妄念的创痕", "妄念的創痕", "Scars of Cursed Obsession", "Шрамы одержимости",
                    4707, 4708, 4709, 4710, 4711, 4712, 4713, 4714, 4715, 4716, 4717, 4718);
                Add("仲夏庭园", "仲夏庭園", "Midsummer Courtyard", "Июльские сады",
                    5001, 5002, 5003, 5004, 5005, 5006);
                Add("铭记之谷", "銘記之谷", "Valley of Remembrance", "Долина воспоминаний",
                    5008, 5009, 5010, 5011, 5012);
                Add("山脊守望", "山脊守望", "Ridge Watch", "Горный дозор",
                    5014, 5015, 5016, 5017);
                Add("虹灵的净土", "虹靈的淨土", "Sanctum of Rainbow Spirits", "Святилище мириад духов",
                    5018, 5019, 5020, 5021);
                Add("荒废砌造坞", "荒廢砌造塢", "Derelict Masonry Dock", "Заброшенный причал",
                    5022, 5023, 5024, 5025);
                Add("缘觉塔", "緣覺塔", "Spire of Solitary Enlightenment", "Шпиль одинокого просветления",
                    5050, 5051, 5052, 5053);
                Add("赤金的城墟", "赤金的城墟", "City of Gold", "Город золота",
                    5060, 5061, 5062, 5063);
                Add("熔铁的孤塞", "熔鐵的孤塞", "Molten Iron Fortress", "Расплавленная крепость",
                    5064, 5065, 5066, 5067);
                Add("孤云凌霄之处", "孤雲凌霄之處", "Domain of Guyun", "Владения Гуюнь",
                    5100, 5101, 5102, 5103, 5104, 5105);
                Add("无妄引咎密宫", "無妄引咎密宮", "Hidden Palace of Zhou Formula", "Скрытый дворец Уван",
                    5107, 5108, 5109, 5110);
                Add("华池岩岫", "華池岩岫", "Clear Pool and Mountain Cavern", "Чистая вода и горная пещера",
                    5112, 5113, 5114);
                Add("芬德尼尔之顶", "芬德尼爾之頂", "Peak of Vindagnyr", "Пик Виндагнира",
                    5120, 5121, 5122, 5123);
                Add("岩中幽谷", "岩中幽谷", "The Lost Valley", "Затерянная долина",
                    5125, 5126, 5127, 5128);
                Add("椛染之庭", "椛染之庭", "Momiji-Dyed Court", "Кленовый зал",
                    5200, 5201, 5202, 5203);
                Add("沉眠之庭", "沉眠之庭", "Slumbering Court", "Дремлющий сад",
                    5204, 5205, 5206, 5207);
                Add("震雷连山密宫", "震雷連山密宮", "Hidden Palace of Lianshan Formula", "Лабиринт Ляншань",
                    5214, 5215, 5216, 5217, 5218, 5219, 5220, 5221, 5222, 5223, 5224, 5225);
                Add("太山府", "太山府", "Taishan Mansion", "Тайшаньфу",
                    5254, 5255, 5256, 5257, 5258, 5259, 5260, 5261, 5262, 5263, 5264, 5265);
            }

            private static void Add(string cn, string tw, string en, string ru, params int[] ids)
            {
                string[] names = { cn, tw, en, ru };
                entrances.Add(names);
                foreach (int id in ids) byId.Add(id, names);
            }

            private static string Local(string[] names) => Localization.LocalizationService.Select(names);
            internal static string Ascension => Local(ascension);
            internal static string Label(int id) => byId.TryGetValue(id, out var names) ? Local(names) : null;

            // Match the small set of entrance names once per query. Entries retain
            // their original title, key and stable order for direct name/ID searches.
            internal static HashSet<string> Find(string query)
            {
                if (query.Length < 2 || (query.Length < 4 && query[0] < 128)) return null;
                HashSet<string> found = null;
                foreach (var names in entrances)
                {
                    foreach (var alias in names)
                    {
                        if (alias.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        (found ??= new HashSet<string>()).Add(Local(names));
                        break;
                    }
                }
                foreach (string alias in ascension)
                {
                    if (!query.StartsWith(alias, StringComparison.OrdinalIgnoreCase)) continue;
                    // A typed quest number is a useful clue, never a verified mapping.
                    string suffix = query.Substring(alias.Length).Trim();
                    if (suffix.Length == 0 || (suffix.Length <= 32 && Regex.IsMatch(suffix,
                        @"^[·:：-]?\s*(?:[0-9一二三四五六七八九十]+|[ivx]+)?\s*(?:秘境|祕境|dungeon|domain)?$",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)))
                        (found ??= new HashSet<string>()).Add(Ascension);
                    break;
                }
                return found;
            }
        }
    }
}

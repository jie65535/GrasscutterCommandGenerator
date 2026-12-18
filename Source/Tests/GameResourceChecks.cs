// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using GrasscutterTools.Game;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private static void RunGameResourceChecks()
        {
            static void Check(bool condition, string name)
            {
                if (!condition) throw new InvalidOperationException("Game resources · " + name);
            }

            static void Catalog(int[] ids, int count, string name) =>
                Check(ids.Length == count && ids.Distinct().Count() == count, name);

            var previous = Thread.CurrentThread.CurrentUICulture;
            var previousResources = Properties.Resources.Culture;
            try
            {
                foreach (var (language, slime, objective) in new[]
                {
                    ("zh-CN", "草史莱姆", "将书带去飞云商会"),
                    ("zh-TW", "草史萊姆", "將書帶去飛雲商會"),
                    ("en-US", "Dendro Slime", "Take the book to Feiyun Commerce Guild"),
                    ("ru-RU", "Дендро слайм", "Отнесите книгу в торговую гильдию «Фэйюнь»")
                })
                {
                    Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo(language);
                    Properties.Resources.Culture = Thread.CurrentThread.CurrentUICulture;
                    GameData.LoadResources();
                    Catalog(GameData.Monsters.AllIds.ToArray(), 3574, language + " monsters");
                    Catalog(GameData.Gadgets.AllIds.ToArray(), 32646, language + " gadgets");
                    Catalog(GameData.Items.AllIds.ToArray(), 13348, language + " inventory");
                    Catalog(GameData.Quests.Ids, 34553, language + " full quests");
                    // Fingerprint of every subId in the pinned BinOutput/Quest + Excel source,
                    // not just a count or a handful of selected story quests.
                    using (var sha = SHA256.Create())
                    {
                        var ids = string.Concat(GameData.Quests.Ids.OrderBy(id => id)
                            .Select(id => id.ToString(CultureInfo.InvariantCulture) + "\n"));
                        var hash = BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes(ids))).Replace("-", "");
                        Check(hash.Equals("e9d0acaa9affd3c51bfe503257db6411f3e2058a17a767e0713d0eba22f18e6e",
                            StringComparison.OrdinalIgnoreCase), language + " every source quest ID is embedded");
                    }
                    var act = Enumerable.Range(703301, 61).Concat(Enumerable.Range(703401, 26)).ToArray();
                    Check(act.All(id => GameData.Quests[id] != ItemMap.EmptyName), language + " all 87 chapter 1706 steps");
                    string chapter = language switch {
                        "zh-CN" => "致无垢的黎明", "zh-TW" => "致無垢的黎明",
                        "en-US" => "To a Dawn Unstained", _ => "Навстречу чистому рассвету"
                    };
                    Check(act.All(id => GameData.Quests[id].StartsWith(chapter + " · ", StringComparison.Ordinal)),
                        language + " localized chapter searchable on every step");
                    Catalog(GameData.Avatars.Ids, 171, language + " avatars");
                    using (var sha = SHA256.Create())
                    {
                        var ids = string.Concat(GameData.Avatars.Ids.Select(QuickCommands.AvatarFullId).OrderBy(id => id)
                            .Select(id => id.ToString(CultureInfo.InvariantCulture) + "\n"));
                        var hash = BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes(ids))).Replace("-", "");
                        Check(hash.Equals("1a4b4682a8dbd69c8026fe684775f176eeaeb602e64d649bf845336fb1664179",
                            StringComparison.OrdinalIgnoreCase), language + " every source avatar ID is embedded");
                    }
                    Catalog(GameData.Weapons.Ids, 268, language + " weapons");
                    Check(GameData.Monsters[20010102] == "Slime_Grass_02_SimplifiedAI - " + slime,
                        language + " localized variant preserves its internal search alias");
                    Check(GameData.Quests[2230204].EndsWith(objective, StringComparison.Ordinal),
                        language + " quest objective is embedded in the release");
                    Check(!GameData.Artifacts.Ids.Contains(20002) && !GameData.Weapons.Ids.Contains(11411),
                        language + " excluded test equipment");
                    if (language == "zh-CN")
                    {
                        Check(GameData.Gadgets[77204229] == "乐镇风铃-「呖呖雀语」" &&
                            GameData.Gadgets[77111016] == "「渐褪的余晖」", "direct and furniture-linked gadget names");
                        Check(GameData.Monsters[20010202] == "大型草史莱姆-强攻强化", "curated variant name");
                    }
                }
                Check(OnlineIcons.AssetName("Monster/20010102") == "UI_MonsterIcon_Slime_Grass_02",
                    "variant icon follows its describeId");
                Check(OnlineIcons.AssetName("Item/115") == "UI_ItemIcon_200005" &&
                    OnlineIcons.AssetName("Item/369101") == "UI_AnimalIcon_Cat_02", "shared item and furniture icons");
                Check(OnlineIcons.AssetName("Weapon/11429") == "UI_EquipIcon_Sword_Purewill", "missing weapon icon");
                Check(OnlineIcons.AssetName("Avatar/10000002") == "UI_AvatarIcon_Ayaka", "existing icon override");
            }
            finally
            {
                Thread.CurrentThread.CurrentUICulture = previous;
                Properties.Resources.Culture = previousResources;
                GameData.LoadResources();
            }
        }
    }
}

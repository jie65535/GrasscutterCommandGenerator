// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using static GrasscutterTools.Game.AvatarElement;
using static GrasscutterTools.Game.AvatarRole;

namespace GrasscutterTools.Game
{
    internal enum AvatarElement { Unknown, Pyro, Hydro, Anemo, Electro, Dendro, Cryo, Geo }

    [Flags]
    internal enum AvatarRole
    {
        None = 0,
        OnField = 1,
        OffField = 2,
        Support = 4,
        Heal = 8,
        Shield = 16
    }

    /// <summary>Fixed character traits keyed by the local IDs in Avatar.txt.</summary>
    internal static class AvatarTags
    {
        internal static AvatarElement Element(int catalogId) => Lookup(catalogId).Element;

        internal static AvatarRole Roles(int catalogId) => Lookup(catalogId).Roles;

        // 7.3 data at https://gitlab.com/Dimbreath/AnimeGameData2/-/tree/ea9e30934a772cd8c63c4dd7ddb5620e2f63ab72/ExcelBinOutput
        // Follow Avatar.skillDepotId -> AvatarSkillDepot.energySkill -> AvatarSkill.costElemType.
        // FeatureTagGroup tags 1100, 1101 and 1103 indicate on-field, off-field and support.
        // For survival (1104), check skills and passives for party healing or transferable shields.
        // Damage reduction, self-healing and constellation-only effects do not qualify.
        private static (AvatarElement Element, AvatarRole Roles) Lookup(int catalogId) => catalogId switch
        {
            1002 => (Cryo, OnField), // 神里绫华
            1003 => (Anemo, OffField | Heal), // 琴
            1006 => (Electro, OffField), // 丽莎
            1014 => (Hydro, OffField | Heal), // 芭芭拉
            1015 => (Cryo, OffField), // 凯亚
            1016 => (Pyro, OnField), // 迪卢克
            1020 => (Electro, OnField), // 雷泽
            1021 => (Pyro, OffField), // 安柏
            1022 => (Anemo, OffField | Support), // 温迪
            1023 => (Pyro, OffField), // 香菱
            1024 => (Electro, OffField), // 北斗
            1025 => (Hydro, OffField | Heal), // 行秋
            1026 => (Anemo, OnField), // 魈
            1027 => (Geo, OnField), // 凝光
            1029 => (Pyro, OnField), // 可莉
            1030 => (Geo, OffField | Support | Shield), // 钟离
            1031 => (Electro, OffField), // 菲谢尔
            1032 => (Pyro, OffField | Support | Heal), // 班尼特
            1033 => (Hydro, OnField), // 达达利亚
            1034 => (Geo, OnField | Heal | Shield), // 诺艾尔
            1035 => (Cryo, OffField | Heal), // 七七
            1036 => (Cryo, OffField | Support), // 重云
            1037 => (Cryo, OnField), // 甘雨
            1038 => (Geo, OffField), // 阿贝多
            1039 => (Cryo, OffField | Heal | Shield), // 迪奥娜
            1041 => (Hydro, OffField | Support), // 莫娜
            1042 => (Electro, OnField), // 刻晴
            1043 => (Anemo, OffField | Support), // 砂糖
            1044 => (Pyro, OffField | Shield), // 辛焱
            1045 => (Cryo, OffField), // 罗莎莉亚
            1046 => (Pyro, OnField), // 胡桃
            1047 => (Anemo, OffField | Support), // 枫原万叶
            1048 => (Pyro, OnField), // 烟绯
            1049 => (Pyro, OnField), // 宵宫
            1050 => (Pyro, OffField | Shield), // 托马
            1051 => (Cryo, OnField), // 优菈
            1052 => (Electro, OnField | Support), // 雷电将军
            1053 => (Anemo, OffField | Heal), // 早柚
            1054 => (Hydro, OffField | Support | Heal), // 珊瑚宫心海
            1055 => (Geo, OffField | Support), // 五郎
            1056 => (Electro, OffField | Support), // 九条裟罗
            1057 => (Geo, OnField), // 荒泷一斗
            1058 => (Electro, OffField), // 八重神子
            1059 => (Anemo, OnField), // 鹿野院平藏
            1060 => (Hydro, OffField), // 夜兰
            1061 => (Dendro, OffField | Shield), // 绮良良
            1062 => (Cryo, OnField), // 埃洛伊
            1063 => (Cryo, OffField | Support), // 申鹤
            1064 => (Geo, OffField | Support), // 云堇
            1065 => (Electro, OffField | Heal), // 久岐忍
            1066 => (Hydro, OnField), // 神里绫人
            1067 => (Dendro, OffField), // 柯莱
            1068 => (Electro, OffField | Heal), // 多莉
            1069 => (Dendro, OnField), // 提纳里
            1070 => (Hydro, OffField | Support), // 妮露
            1071 => (Electro, OnField), // 赛诺
            1072 => (Hydro, OffField | Support), // 坎蒂丝
            1073 => (Dendro, OffField | Support), // 纳西妲
            1074 => (Cryo, OffField | Shield), // 莱依拉
            1075 => (Anemo, OnField), // 流浪者
            1076 => (Anemo, OffField | Support), // 珐露珊
            1077 => (Dendro, OffField | Heal), // 瑶瑶
            1078 => (Dendro, OnField), // 艾尔海森
            1079 => (Pyro, OffField), // 迪希雅
            1080 => (Cryo, OffField | Support | Heal), // 米卡
            1081 => (Dendro, OnField), // 卡维
            1082 => (Dendro, OffField | Support | Heal | Shield), // 白术
            1083 => (Anemo, OffField), // 琳妮特
            1084 => (Pyro, OnField), // 林尼
            1085 => (Cryo, OnField), // 菲米尼
            1086 => (Cryo, OnField), // 莱欧斯利
            1087 => (Hydro, OnField), // 那维莱特
            1088 => (Cryo, OffField | Heal), // 夏洛蒂
            1089 => (Hydro, OffField | Support | Heal), // 芙宁娜
            1090 => (Pyro, OffField | Support | Heal), // 夏沃蕾
            1091 => (Geo, OnField), // 娜维娅
            1092 => (Pyro, OnField), // 嘉明
            1093 => (Anemo, OffField | Support | Heal), // 闲云
            1094 => (Geo, OffField), // 千织
            1095 => (Hydro, OffField | Support | Heal), // 希格雯
            1096 => (Pyro, OnField), // 阿蕾奇诺
            1097 => (Electro, OnField), // 赛索斯
            1098 => (Electro, OnField), // 克洛琳德
            1099 => (Dendro, OffField), // 艾梅莉埃
            4100 => (Geo, OffField), // 卡齐娜
            4101 => (Dendro, OnField), // 基尼奇
            4102 => (Hydro, OnField), // 玛拉妮
            4103 => (Geo, OffField | Support | Heal), // 希诺宁
            4104 => (Anemo, OnField), // 恰斯卡
            4105 => (Electro, OffField), // 欧洛伦
            4106 => (Pyro, OnField | OffField | Support), // 玛薇卡
            4107 => (Cryo, OffField | Support | Shield), // 茜特菈莉
            4108 => (Anemo, OffField | Shield), // 蓝砚
            4109 => (Anemo, OnField | Heal), // 梦见月瑞希
            4110 => (Electro, OffField | Support | Heal), // 伊安珊
            4111 => (Electro, OnField), // 瓦雷莎
            4112 => (Cryo, OffField | Support | Heal), // 爱可菲
            4113 => (Anemo, OnField | Support | Heal), // 伊法
            4114 => (Cryo, OnField), // 丝柯克
            4115 => (Hydro, OffField | Shield), // 塔利雅
            4116 => (Electro, OffField | Shield), // 伊涅芙
            4119 => (Dendro, OffField | Support), // 菈乌玛
            4120 => (Electro, OnField), // 菲林斯
            4121 => (Hydro, OffField), // 爱诺
            4122 => (Dendro, OnField), // 奈芙尔
            4123 => (Pyro, OffField | Support), // 杜林
            4124 => (Anemo, OffField | Support | Heal), // 雅珂达
            4125 => (Hydro, OffField | Support), // 哥伦比娅
            4126 => (Geo, OnField), // 兹白
            4127 => (Geo, OffField | Support), // 叶洛亚
            4128 => (Anemo, OnField), // 法尔伽
            4129 => (Cryo, OnField), // 洛恩
            4130 => (Geo, OffField | Support | Heal), // 莉奈娅
            4131 => (Pyro, OffField | Support | Shield), // 尼可
            4132 => (Anemo, OffField | Support), // 布伦妮
            4133 => (Cryo, OnField), // 桑多涅
            4136 => (Electro, OnField), // 米提亚
            4137 => (Electro, OffField | Support | Shield), // 瓦列里
            4140 => (Hydro, OffField | Support | Heal), // 沃雅妮莎
            4143 => (Anemo, OnField), // 薇斯纳
            4147 => (Electro, OnField | OffField | Support | Shield), // 达妮卡
            4148 => (Electro, OffField | Support | Heal), // 阿罗夏
            4149 => (Cryo, OnField | OffField | Support), // 安娜丝塔夏
            4150 => (Cryo, OffField | Support), // 奥黛塔
            // Both Travelers (1005/1007) change skills with resonance. Without the active
            // skill depot they belong only in the unfiltered list, along with unclassified IDs.
            _ => (Unknown, None)
        };
    }
}

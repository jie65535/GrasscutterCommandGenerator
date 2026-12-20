// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later


namespace GrasscutterTools.Modern
{
    internal sealed partial class DropStudioLabels
    {
        internal static string CircularTable => UiText.Drops.ThisTargetLinksBackToTheCurrent;
        internal static string InvalidDistribution => UiText.Drops.ProvideOneProbabilityForEachCountIn;
        internal string AddRow => UiText.Drops.AddEntry;
        internal string EditRule => UiText.Drops.ApplyChanges;
        internal string ConfirmRule => UiText.Drops.DeleteTheSelectedRule;
        internal string Levels => UiText.Drops.LevelRanges;
        internal string Table => UiText.Drops.DropTable;
        internal string InvalidRule => UiText.Drops.CheckThisField;
        internal string Weighted => UiText.Drops.PickOneByWeight;
        internal string Independent => UiText.Drops.RollIndependently;

        internal string FileLabel(string name)
        {
            var format = name switch
            {
                "MonsterDrop.json" => DropFormat.Monster,
                "ChestDrop.json" => DropFormat.Chest,
                "EnergyDrop.json" => DropFormat.Energy,
                "DungeonDrop.json" => DropFormat.Dungeon,
                "DropMaterialExcelConfigData.json" => DropFormat.Material,
                "DropSubfieldMapping.json" => DropFormat.Subfield,
                _ => DropFormat.Table
            };
            return FormatName(format) + "   ·   " + name;
        }

        internal string FormatName(DropFormat format) => format switch
        {
            DropFormat.Monster => UiText.Drops.MonsterLevels,
            DropFormat.Chest => UiText.Drops.ChestLevels,
            DropFormat.Energy => UiText.Drops.Energy,
            DropFormat.Dungeon => UiText.Drops.Domains,
            DropFormat.Material => UiText.Drops.PickupRules,
            DropFormat.Subfield => UiText.Drops.LevelMapping,
            _ => Table
        };

        internal string RuleTip(DropFormat format) => format switch
        {
            DropFormat.Monster or DropFormat.Chest => UiText.Drops.AppliesUntilTheNextLevelThresholdEnter,
            DropFormat.Table => UiText.Drops.TargetAnItemOrSubtableSelectAn,
            DropFormat.Dungeon => UiText.Drops.UseCommasBetweenValuesEnterAFixed,
            DropFormat.Energy => UiText.Drops.SetTheParticleOrOrbIDAnd,
            DropFormat.Material => UiText.Drops.ChooseAnItemToAdjustPickupAnd,
            _ => UiText.Drops.SetTheLevelLimitAndItemFor
        };

        internal string Field(string key) => key switch
        {
            "index" => UiText.Drops.LookupName,
            "minLevel" => UiText.Drops.FromLevel,
            "dropId" => Table + " ID",
            "dropCount" => UiText.Drops.DropCount,
            "sourceType" => UiText.Drops.SourceType,
            "type" => UiText.Drops.ChestType,
            "randomType" => UiText.Drops.DrawMode,
            "dropLevel" => UiText.Drops.DropLevel,
            "itemId" => UiText.Drops.TargetID,
            "weight" => UiText.Drops.Weight,
            "countRange" or "counts" or "count" => Quantity,
            "fallToGround" => UiText.Drops.DropOnGround,
            "ballId" => UiText.Drops.ParticleOrOrbID,
            "items" => Items + " ID",
            "comment" => UiText.Drops.Note,
            "probabilities" => UiText.Drops.Probabilities,
            "mpDouble" => UiText.Drops.DoubleInCoOp,
            "levelLimit" => UiText.Drops.LevelLimit,
            "groupId" => UiText.Drops.GroupID,
            "autoPick" => UiText.Drops.AutoPickup,
            "useOnGain" => UiText.Drops.UseOnPickup,
            "dropSeparately" => UiText.Drops.DropSeparately,
            "disableFirstGainHint" => UiText.Drops.HideFirstPickupHint,
            "forceGainHint" => UiText.Drops.AlwaysNotify,
            _ => key
        };
    }
}

// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    // Keep the same vocabulary on the page, in the pending action and in history.
    internal static class GameActions
    {
        internal static string GiveItem => UiText.Common.GiveItem;
        internal static string DropItem => UiText.Catalog.DropItem;
        internal static string GiveWeapon => UiText.Catalog.GiveWeapon;
        internal static string GiveAvatar => UiText.Catalog.GiveCharacter;
        internal static string GiveArtifact => UiText.Catalog.GiveArtifact;
        internal static string Teleport => UiText.Catalog.Teleport;
        internal static string Quest(int operation) => operation switch
        {
            0 => UiText.Catalog.AcceptQuest,
            1 => UiText.Catalog.MarkQuestAsComplete,
            _ => UiText.Catalog.AcceptAndFinishImmediately
        };
        internal static string QuestHint(int operation, string id) => operation switch
        {
            0 => UiText.Catalog.AcceptToPlayPrerequisitesMayApply(id),
            1 => UiText.Catalog.MarkOnlyAsCompleteThisMaySkip(id),
            _ => UiText.Catalog.AcceptAndFinishOnlyThisMaySkip(id)
        };
        internal static string Achievement(int operation) => operation switch
        {
            0 => UiText.Catalog.GrantAchievement,
            1 => UiText.Catalog.RevokeAchievement,
            _ => UiText.Catalog.SetProgress
        };

        internal static string EnterDomain => UiText.Common.EnterDomain;

        internal static string ActionHint => UiText.Catalog.ClickToPrepareThenPressF5;
    }

    internal partial class Workbench
    {
        private void RefreshAction(Entry item)
        {
            if (item.Page is PageQuest) actionGuidance.Text = GameActions.QuestHint(operation, item.Id);
            string amount = "";
            if (fields.TryGetValue("Amount", out var field) && int.TryParse(field.Input.Text, out int n)
                && n >= field.Min && n <= field.Max) amount = "  × " + n;
            Generate.Content = item.Page switch
            {
                PageGiveItem items => (!IsShen && category != null && items.DropMode ? GameActions.DropItem : GameActions.GiveItem) + amount,
                PageGiveWeapon when !IsShen && category == nameof(PageGiveWeapon) && allWeapons =>
                    weapons.GetString("BtnGiveAllWeapons.Text"),
                PageGiveWeapon => GameActions.GiveWeapon + amount,
                PageQuest => GameActions.Quest(operation),
                PageAchievement => GameActions.Achievement(operation) +
                    (category != null && markedAchievements.Count > 0 ? "  × " + markedAchievements.Count : ""),
                PageAvatar when shenSkillsOnly => UiText.Catalog.SetSkills,
                PageAvatar => GameActions.GiveAvatar,
                PageScene when item.Kind == "Dungeon" => GameActions.EnterDomain,
                PageScene when item.Kind == "Cutscene" => PlayCutscene,
                PageScene when category == null => GameActions.Teleport,
                _ => Generate.Content
            };
        }
    }
}

// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using GrasscutterTools.Game.Props;

namespace GrasscutterTools.Modern
{
    internal static class PlayerActions
    {
        internal static string PrepareHint => UiText.Player.TheseAreTargetValuesClickOrChange;

        internal static string NumberHint(int minimum, int maximum, bool property, bool invalid)
        {
            if (invalid)
                return UiText.Player.EnterAWholeNumber +
                    $"  ·  {minimum} – {maximum}";
            if (!property) return "";
            var title = UiText.Player.Target;
            var range = maximum != int.MaxValue ? $"{minimum} – {maximum}" :
                minimum != int.MinValue ? $"≥ {minimum}" : UiText.Player.WholeNumber;
            return title + "  ·  " + range;
        }
        internal static string CustomState => UiText.Player.CustomStateID;
        internal static string SelectState => UiText.Player.ChooseFunction;
        internal static string StateHint => UiText.Player.EnterAStateID;
        internal static string StatePrompt => UiText.Player.ChooseAFeatureToEnableOrDisable;
        internal static string InvalidState => UiText.Player.EnterAWholeNumberFrom0To;
        internal static string UnlockTitle => UiText.Common.MapAndUnlocks;
        internal static string FreezeTime => UiText.Common.FreezeGameTime;
        internal static string Enable => UiText.Player.Enable;
        internal static string Disable => UiText.Player.Disable;
        internal static string Open => UiText.Player.EnableFeature;
        internal static string Close => UiText.Player.DisableFeature;

        // Documented in Grasscutters/Grasscutter, data/excels/OpenStateData.java.
        // A server can have additional states, so arbitrary numeric IDs remain supported.
        internal static Dictionary<int, string> States() => new()
        {
            [1] = UiText.Player.PaimonMenu,
            [3] = UiText.Player.CharacterAscension,
            [4] = UiText.Player.CharacterTalents,
            [5] = UiText.Player.WeaponAscension,
            [6] = UiText.Player.WeaponRefinement,
            [9] = UiText.Player.Cooking,
            [10] = UiText.Player.WeaponEnhancement,
            [11] = UiText.Player.ArtifactEnhancement,
            [39] = UiText.Player.Expeditions,
            [42] = UiText.Player.SpiralAbyss,
            [45] = UiText.Player.Resin,
            [47] = UiText.Player.StartingAreaBoundary,
            [48] = UiText.Player.WorldBoundary
        };

        internal static string Describe(string key, string value)
        {
            key = key.ToLowerInvariant();
            bool numeric = int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n);
            if (key is "setopenstate" or "unsetopenstate")
            {
                if (!numeric || n < 0) return null;
                States().TryGetValue(n, out var name);
                return UiText.Player.OpenState + "  ·  " +
                    (name == null ? "" : name + " ") + $"#{n}  →  " + (key == "setopenstate" ? Open : Close);
            }
            if (!numeric && value is not ("on" or "off")) return null;
            string title = key switch
            {
                "worldlevel" => UiText.Common.WorldLevel,
                "towerlevel" => UiText.Player.SpiralAbyssFloor,
                "bplevel" => UiText.Player.BattlePassLevel,
                "godmode" => UiText.Common.Invincibility,
                "unlimitedstamina" => UiText.Common.UnlimitedStamina,
                "unlimitedenergy" => UiText.Common.UnlimitedEnergy,
                "is_game_time_locked" => FreezeTime,
                "fly" => UiText.Player.Flight,
                "dive" => UiText.Player.Diving,
                "unlockmap" => UiText.Player.RevealMap,
                _ => PlayerProperty.Values.Find(p => string.Equals(p.Id, key, StringComparison.OrdinalIgnoreCase))?.Name
            };
            if (string.IsNullOrEmpty(title)) return null;
            return title + "  →  " + (numeric ? value : value == "on"
                ? UiText.Common.On : UiText.Common.Off);
        }

        internal static TextBlock Help(string text)
        {
            var hint = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(4,0,4,5) };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            return hint;
        }
    }
}

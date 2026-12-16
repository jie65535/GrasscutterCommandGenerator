// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Modern
{
    // A single row's draft. Neither keystrokes nor preview calculations change the JSON tree.
    internal sealed class DropPreview
    {
        private readonly HashSet<int> tables;
        private readonly long otherWeights;
        private readonly string original;
        private readonly JTokenType type;
        private string mode, target, amount, weight;

        internal DropPreview(JObject table, JObject row, HashSet<int> tables)
        {
            this.tables = tables;
            target = (string)row["itemId"];
            original = amount = (string)row["countRange"];
            type = row["countRange"].Type;
            weight = (string)row["weight"];
            mode = (string)table["randomType"];

            // Duplicate items are separate draws. Exclude just the selected row, once per selection.
            foreach (var entry in table["dropVec"])
            {
                if (ReferenceEquals(entry, row)) continue;
                int value = (int)entry["weight"];
                if (value < 0) { otherWeights = -1; break; }
                otherWeights += value;
            }
        }

        internal string CountTip => type switch
        {
            JTokenType.String => Properties.Resources.DropRangeTip,
            JTokenType.Integer => Properties.Resources.DropWholeCountTip,
            JTokenType.Float => Properties.Resources.DropDecimalCountTip,
            _ => Properties.Resources.DropUnknownCount
        };

        internal void Edit(string key, string value)
        {
            switch (key)
            {
                case "itemId": target = value.Trim(); break;
                case "weight": weight = value.Trim(); break;
                case "countRange": amount = value.Trim(); break;
                case "randomType": mode = value.Trim(); break;
            }
        }

        private static string Percent(int part, long total)
        {
            decimal chance = 100m * part / total;
            if (chance > 0 && chance < .01m) return "<" + .01m.ToString("0.00") + "%";
            if (chance < 100 && chance > 99.99m) return ">" + 99.99m.ToString("0.00") + "%";
            return chance.ToString("0.##") + "%";
        }

        internal (string Text, bool Warning) Describe()
        {
            if (!int.TryParse(target, NumberStyles.None, CultureInfo.InvariantCulture, out int id) || id == 0)
                return (Properties.Resources.DropMissingTarget, true);
            if (tables.Contains(id))
                return (Properties.Resources.DropSubtableTarget, false);
            if (mode is not ("0" or "1"))
                return (Properties.Resources.DropUnknownDraw, false);
            bool weighted = mode == "0";
            if (!int.TryParse(weight, NumberStyles.None, CultureInfo.InvariantCulture, out int value) || weighted && otherWeights < 0)
                return (Properties.Resources.DropInvalidWeight, true);
            long total = weighted ? otherWeights + value : 10000;
            if (total == 0)
                return (Properties.Resources.DropZeroWeight, true);
            if (weighted && total > int.MaxValue)
                return (Properties.Resources.DropWeightOverflow, true);
            if (!weighted && value > 10000)
                return (Properties.Resources.DropFullWeight, true);

            string chance = weighted
                ? Properties.Resources.DropSelectionChance
                : Properties.Resources.DropIndependentRoll;
            chance += $"   {value} / {total}   ·   {Percent(value, total)}";
            if (!TryAmount(amount, out string quantity))
                return (chance + "\n" + Properties.Resources.DropInvalidCount, true);
            if (amount != original && TryAmount(original, out string before) && before != quantity)
                quantity = before + " → " + quantity;
            return (chance + "\n" + Properties.Resources.DropSelectedCount + "   " + quantity, false);
        }

        private bool TryAmount(string input, out string description)
        {
            description = null;
            if (string.IsNullOrWhiteSpace(input) || type is not (JTokenType.String or JTokenType.Float or JTokenType.Integer))
                return false;
            try { DropRules.ParseField("countRange", input, type); }
            catch (InvalidDataException) { return false; }
            var bounds = input.Trim().Split(';');
            if (bounds.Length == 2)
            {
                int low = int.Parse(bounds[0], CultureInfo.InvariantCulture);
                int high = int.Parse(bounds[1], CultureInfo.InvariantCulture);
                description = low == high ? $"× {low}" : $"× {low}–{high}";
            }
            else
            {
                decimal number = decimal.Parse(bounds[0], CultureInfo.InvariantCulture);
                description = number % 1 == 0 ? $"× {(int)number}" :
                    Properties.Resources.DropAverage + number;
            }
            return true;
        }

        internal static (string Text, bool Warning) Legacy(string lowCount, string highCount, string lowWeight, string highWeight)
        {
            if (!int.TryParse(lowWeight, out int start) || !int.TryParse(highWeight, out int end) ||
                Math.Min(start, end) < 0 || Math.Max(start, end) > 10000)
                return (Properties.Resources.DropWeightBounds, true);
            if (start == end)
                return (Properties.Resources.DropEmptyWeightInterval, true);
            if (!int.TryParse(lowCount, out int min) || !int.TryParse(highCount, out int max) ||
                Math.Min(min, max) < 1 || Math.Max(min, max) > 1000000)
                return (Properties.Resources.DropCountBounds, true);
            string amount = min == max ? min.ToString() : $"{Math.Min(min, max)}–{Math.Max(min, max)}";
            string label = Properties.Resources.DropIntervalShare;
            return ($"{label}  {Percent(Math.Abs(end - start), 10000)}   ·   × {amount}", false);
        }
    }
}

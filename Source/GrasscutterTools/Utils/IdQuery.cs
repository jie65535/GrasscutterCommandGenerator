// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Text.RegularExpressions;

namespace GrasscutterTools.Utils
{
    internal static class IdQuery
    {
        // Only accept an entire pasted label. An ID within a name or a command
        // is not a request to silently discard the rest of the search.
        private static readonly Regex Label = new(
            @"^\s*(?:(?:id|ｉｄ|编号|編號)\s*[:：]?\s*)?[#＃]?\s*([0-9０-９]+)\s*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static string Normalize(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var match = Label.Match(text);
            if (!match.Success) return text;
            var digits = match.Groups[1].Value.ToCharArray();
            for (int i = 0; i < digits.Length; i++)
                if (digits[i] >= '０') digits[i] = (char)(digits[i] - '０' + '0');
            return new string(digits);
        }
    }
}

// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Globalization;

namespace GrasscutterTools.Core.Automation
{
    internal static class TaskInput
    {
        internal static bool TryInterval(string text, out TimeSpan delay)
        {
            // Two parts mean hours:minutes. A number by itself means seconds.
            if (int.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int seconds))
                delay = TimeSpan.FromSeconds(seconds);
            else if (!TimeSpan.TryParse(text, out delay)) return false;
            return delay > TimeSpan.Zero && delay < TimeSpan.FromDays(1) && delay.Ticks % TimeSpan.TicksPerSecond == 0;
        }

        internal static bool TryCount(string text, int maximum, out int count) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out count) && count >= 1 && count <= maximum;
    }

    // A valid prefix of an incomplete edit must not replace the last committed interval.
    internal sealed class TaskIntervalDraft
    {
        private DateTime committed;
        internal DateTime Value { get; private set; }

        internal void Load(DateTime value) => committed = Value = value;

        internal bool Edit(string text, bool focused)
        {
            bool valid = TaskInput.TryInterval(text, out var delay);
            Value = valid ? Value.Date + delay : committed;
            if (!focused) Commit();
            return valid;
        }

        internal void Commit() => committed = Value;
    }
}

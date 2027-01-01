// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using GrasscutterTools.Game.Props;

namespace GrasscutterTools.Core.Player
{
    // Values are the requested settings. The server does not report current values here.
    internal sealed class PlayerNumber
    {
        internal PlayerNumber(string key, int minimum, int maximum, int value)
        {
            Value = value;
            Configure(key, minimum, maximum);
        }

        internal string Key { get; private set; }
        internal int Minimum { get; private set; }
        internal int Maximum { get; private set; }
        internal int Value { get; private set; }
        internal bool Contains(long value) => value >= Minimum && value <= Maximum;
        internal bool TryParse(string text, out int value) =>
            int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out value) && Contains(value);

        internal void Configure(string key, int minimum, int maximum)
        {
            Key = key;
            Minimum = minimum;
            Maximum = maximum;
            Value = Math.Min(maximum, Math.Max(minimum, Value));
        }

        internal bool Change(int value)
        {
            if (!Contains(value) || value == Value) return false;
            Value = value;
            return true;
        }
    }

    internal sealed class PlayerState
    {
        private readonly Action<string, string> prepare;
        private readonly Action<string[]> prepareBatch;
        private readonly Action<PlayerNumber, int> prepareValue;
        private readonly Action<int, bool> prepareState;
        private readonly HashSet<string> enabled = new(StringComparer.Ordinal);
        internal event Action Changed;

        internal PlayerNumber World { get; } = new("worldlevel", 0, 8, 8);
        internal PlayerNumber Tower { get; } = new("towerlevel", 0, 12, 12);
        internal PlayerNumber Pass { get; } = new("bplevel", 0, 50, 50);
        internal PlayerNumber Attribute { get; } = new("", 0, int.MaxValue, 0);
        internal PlayerProperty Selected { get; private set; }
        internal bool IsBinary => Attribute.Minimum == 0 && Attribute.Maximum == 1;
        internal int? OpenState { get; private set; }

        internal PlayerState(Action<string, string> prepare, Action<string[]> prepareBatch)
        {
            this.prepare = prepare;
            this.prepareBatch = prepareBatch;
            prepareValue = (field, value) => prepare("/prop", field.Key + " " + value.ToString(CultureInfo.InvariantCulture));
            prepareState = (id, value) => prepare("/prop", (value ? "SetOpenState " : "UnsetOpenState ") +
                id.ToString(CultureInfo.InvariantCulture));
            Select(PlayerProperty.Values[0]);
        }

        // Isolated drafts for servers that accept typed properties and individual open states.
        internal PlayerState(Action<PlayerNumber, int> setValue, Action<int, bool> setState)
        {
            prepareValue = setValue;
            prepareState = setState;
            Select(PlayerProperty.Values.Find(p => p.Id == "PLAYER_LEVEL"));
        }

        internal void Select(PlayerProperty property)
        {
            if (property == null || property == Selected) return;
            Selected = property;
            // A range change may clamp the draft. Browsing never prepares a command.
            Attribute.Configure(property.Id.ToLowerInvariant(), property.Min, property.Max);
            Changed?.Invoke();
        }

        internal void Set(PlayerNumber number, int value, bool reuse = false)
        {
            if (!number.Contains(value)) return;
            if (number.Change(value)) Changed?.Invoke();
            else if (!reuse) return;
            prepareValue(number, value);
        }

        internal void Step(PlayerNumber number, int delta)
        {
            long next = (long)number.Value + delta;
            if (number.Contains(next)) Set(number, (int)next);
        }

        internal bool IsEnabled(string key) => enabled.Contains(key);

        internal void SetFlag(string key, bool value)
        {
            if (prepare == null || !(value ? enabled.Add(key) : enabled.Remove(key))) return;
            Changed?.Invoke();
            prepare("/prop", key + (value ? " on" : " off"));
        }

        internal void SetPropertySwitch(bool value)
        {
            if (prepare == null) prepareValue(Attribute, value ? 1 : 0);
            else prepare("/prop", Attribute.Key + (value ? " on" : " off"));
        }

        internal void SelectOpenState(int? id)
        {
            if (id < 0 || id == OpenState) return;
            OpenState = id;
            Changed?.Invoke();
        }

        internal void SetOpenState(bool value)
        {
            if (OpenState is int id) prepareState(id, value);
        }

        internal void RevealMap() => prepare?.Invoke("/prop", "UnlockMap on");
        internal void UnlockBoundaries() => prepareBatch?.Invoke(new[] { "/prop SetOpenState 47", "/prop SetOpenState 48" });
        internal void UnlockAll() => prepare?.Invoke("/unlockall", "");
    }
}

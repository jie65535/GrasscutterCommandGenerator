// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using GrasscutterTools.Game;

namespace GrasscutterTools.Core.Teams
{
    /// <summary>Local edits only. The first short avatar ID is the starting character.</summary>
    internal sealed class TeamDraft
    {
        internal const int MaxMembers = 5;

        private readonly List<(IReadOnlyList<int> Members, int Selection, string Name)> history = new();

        internal IReadOnlyList<int> Members { get; private set; } = Array.Empty<int>();
        internal int SelectedIndex { get; private set; } = -1;
        internal string OriginalName { get; private set; }
        internal bool CanUndo => history.Count != 0;

        internal TeamDraft(IReadOnlyList<int> initial = null, string name = null)
        {
            if (!ValidMembers(initial)) return;
            Members = Array.AsReadOnly(initial.ToArray());
            OriginalName = name;
            SelectedIndex = 0;
        }

        internal static bool ValidMembers(IReadOnlyList<int> members) =>
            members is { Count: >= 1 and <= MaxMembers } &&
            members.Distinct().Count() == members.Count && members.All(id => GameData.Avatars.Ids.Contains(id));

        internal bool Select(int index)
        {
            if (index < 0 || index >= Members.Count) return false;
            SelectedIndex = index;
            return true;
        }

        /// <summary>Index Count appends a character. Other positions replace in place.</summary>
        internal bool Set(int index, int avatarId)
        {
            if (index < 0 || index > Members.Count) return false;
            var next = Members.ToList();
            if (index == next.Count) next.Add(avatarId);
            else next[index] = avatarId;
            return ValidMembers(next) && Edit(next, index, OriginalName);
        }

        internal bool Remove(int index)
        {
            if (index < 0 || index >= Members.Count) return false;
            var next = Members.ToList();
            next.RemoveAt(index);
            int selection = SelectedIndex > index ? SelectedIndex - 1 : Math.Min(SelectedIndex, next.Count - 1);
            return Edit(next, selection, OriginalName);
        }

        internal bool Move(int from, int to)
        {
            if (from < 0 || from >= Members.Count || to < 0 || to >= Members.Count || from == to) return false;
            var next = Members.ToList();
            next.RemoveAt(from);
            next.Insert(to, Members[from]);
            return Edit(next, to, OriginalName);
        }

        /// <summary>Opening a recommendation leaves the previous saved team untouched and undoable.</summary>
        internal bool Replace(IEnumerable<int> members, string originalName = null)
        {
            var next = members?.Take(MaxMembers + 1).ToList();
            return ValidMembers(next) && Edit(next, 0, originalName);
        }

        internal bool Clear() => Edit(new List<int>(), -1, null);

        private bool Edit(List<int> next, int selection, string name)
        {
            if (OriginalName == name && Members.SequenceEqual(next)) return false;
            if (history.Count == 100) history.RemoveAt(0);
            history.Add((Members, SelectedIndex, OriginalName));
            Members = next.AsReadOnly();
            SelectedIndex = selection;
            OriginalName = name;
            return true;
        }

        internal bool Undo()
        {
            if (!CanUndo) return false;
            (Members, SelectedIndex, OriginalName) = history[history.Count - 1];
            history.RemoveAt(history.Count - 1);
            return true;
        }

        /// <summary>A successful save starts a new edit history, including after a rename or Save As.</summary>
        internal void MarkSaved(string name)
        {
            OriginalName = name.Trim();
            history.Clear();
        }

        /// <summary>Undo can recover a deleted roster but must never relink it to a reused name.</summary>
        internal void Unlink(string name)
        {
            if (string.Equals(name, OriginalName, StringComparison.OrdinalIgnoreCase)) OriginalName = null;
            for (int i = 0; i < history.Count; i++)
            {
                var item = history[i];
                if (string.Equals(name, item.Name, StringComparison.OrdinalIgnoreCase))
                    history[i] = (item.Members, item.Selection, null);
            }
        }
    }
}

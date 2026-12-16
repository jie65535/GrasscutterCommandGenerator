// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using GrasscutterTools.Core.Teams;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        internal void CheckTeamData()
        {
            static void Check(bool ok, string message)
            {
                if (!ok) throw new InvalidOperationException("Teams · " + message);
            }

            var teams = TeamStore.Recommended;
            Check(teams.Count > 0 && teams.All(row => row.Count == 4 && TeamDraft.ValidMembers(row)),
                "invalid built-in lineup");
            Check(teams.Select(row => string.Join(",", row.OrderBy(id => id))).Distinct().Count() == teams.Count,
                "duplicate built-in lineup");
            var draft = new TeamDraft();
            Check(!draft.Undo() && draft.SelectedIndex == -1 && draft.Set(0, 1002), "first member");
            Check(!draft.Set(2, 1003) && !draft.Set(1, 1002) && !draft.Set(1, 9999) &&
                !draft.Set(1, 10000003) && !draft.Replace(new[] { 1003, 1003 }), "reject invalid edits");
            var five = new[] { 1002, 1003, 1005, 1006, 1014 };
            Check(draft.Replace(five, "日常") && !draft.Set(5, 1015) && draft.Select(3), "capacity and selection");
            Check(draft.Set(2, 1015) && draft.SelectedIndex == 2 && draft.Members[2] == 1015 &&
                !draft.Set(2, 1014) && draft.Undo() && draft.Members.SequenceEqual(five), "replace one slot");
            Check(draft.Move(3, 0) && draft.Members.SequenceEqual(new[] { 1006, 1002, 1003, 1005, 1014 }) &&
                draft.SelectedIndex == 0 && draft.Remove(0) && draft.Members[0] == 1002, "change lead, then remove it");
            Check(draft.Undo() && draft.Undo() && draft.SelectedIndex == 3 && draft.Members.SequenceEqual(five),
                "undo restores order and selection");
            Check(draft.Replace(teams[0]) && draft.OriginalName == null && draft.Undo() &&
                draft.OriginalName == "日常" && draft.Members.SequenceEqual(five), "undo recommendation");
            draft.MarkSaved("副本");
            Check(!draft.CanUndo && draft.OriginalName == "副本", "save as starts independent history");
            draft.Clear();
            draft.Unlink("副本");
            Check(draft.Undo() && draft.OriginalName == null && draft.Members.SequenceEqual(five), "undo after deletion");

            var folder = Path.Combine(Path.GetTempPath(), "GcTeams-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "Teams.json");
            try
            {
                var store = new TeamStore(path);
                Check(store.Status == TeamResult.Success && !File.Exists(path), "read without creating a file");
                Check(store.Save("", five) == TeamResult.InvalidName && store.Save(new string('a', 25), five) == TeamResult.InvalidName &&
                    store.Save("空", Array.Empty<int>()) == TeamResult.InvalidMembers, "reject invalid saves");
                Check(store.Save("  日常  ", five) == TeamResult.Success && store.Saved.Single().Name == "日常" &&
                    store.Save("日常", teams[0]) == TeamResult.DuplicateName, "no implicit overwrite");
                using (File.Create(path + ".lock"))
                    Check(store.Delete("日常") == TeamResult.Unavailable && store.Saved.Count == 1, "failed save keeps state");
                File.Delete(path + ".lock");
                var stale = new TeamStore(path);
                Check(stale.Saved.Single().Members.SequenceEqual(five), "round trip five characters");
                Check(store.Save("New", new[] { 1002 }, "日常") == TeamResult.Success &&
                    store.Save("new", teams[0]) == TeamResult.DuplicateName && store.Saved.Single().Members.Count == 1,
                    "rename and retain one character");
                Check(stale.Delete("日常") == TeamResult.Changed && new TeamStore(path).Saved.Single().Name == "New",
                    "conflict preserves the newer file");
                Check(store.Delete("New") == TeamResult.Success && !new TeamStore(path).Saved.Any(), "delete and reopen");
                File.WriteAllText(path, "[{\"name\":\"Future\",\"members\":[1002,9999]}]");
                store = new TeamStore(path);
                Check(store.HiddenCount == 1 && !store.Saved.Any() && store.Save("Future", five) == TeamResult.DuplicateName &&
                    store.Save("2026-12-15T10:30:00Z", five) == TeamResult.Success && new TeamStore(path).HiddenCount == 1 &&
                    File.ReadAllText(path).Contains("[1002,9999]"), "preserve unknown avatars and date-like names");
                foreach (string invalid in new[] { "", "[", "[] []", "[null]", "[{\"name\":\"X\",\"members\":[1002,1002]}]",
                    "[{\"name\":\"X\",\"members\":[\"1002\"]}]", "[{\"name\":\"X\",\"members\":[1002],\"unknown\":1}]",
                    "[{\"name\":\"X\",\"members\":[1002]},{\"name\":\"x\",\"members\":[1003]}]" })
                {
                    File.WriteAllText(path, invalid);
                    store = new TeamStore(path);
                    Check(store.Status == TeamResult.Corrupt && store.Save("X", five) == TeamResult.Corrupt &&
                        store.Delete("X") == TeamResult.Corrupt && File.ReadAllText(path) == invalid, "preserve invalid input");
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}

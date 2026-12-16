// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GrasscutterTools.Core.Storage;
using GrasscutterTools.Game;
using GrasscutterTools.Utils;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GrasscutterTools.Core.Teams
{
    internal enum TeamResult
    {
        Success, InvalidName, DuplicateName, InvalidMembers, NotFound, Corrupt, Changed, Unavailable
    }

    internal sealed class SavedTeam
    {
        [JsonProperty("name")]
        public string Name { get; }

        [JsonProperty("members")]
        public IReadOnlyList<int> Members { get; }

        internal SavedTeam(string name, int[] members)
        {
            Name = name;
            Members = Array.AsReadOnly(members);
        }
    }

    internal sealed class TeamStore
    {
        internal const int MaxNameLength = 24;
        private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
        private static readonly Lazy<IReadOnlyList<IReadOnlyList<int>>> Recommendations = new(() =>
        {
            using var text = new GameText();
            var teams = JsonConvert.DeserializeObject<int[][]>(text.ReadTeams());
            return Array.AsReadOnly(teams.Select(team => (IReadOnlyList<int>)Array.AsReadOnly(team)).ToArray());
        });

        private readonly string path;
        private readonly EditorFile document = new();
        private List<SavedTeam> all = new();

        internal static IReadOnlyList<IReadOnlyList<int>> Recommended => Recommendations.Value;
        internal IReadOnlyList<SavedTeam> Saved { get; private set; } = Array.Empty<SavedTeam>();
        internal TeamResult Status { get; private set; }
        internal int HiddenCount => all.Count - Saved.Count;

        internal TeamStore(string path = null)
        {
            this.path = path ?? Common.GetAppDataFile("Teams.json");
            try
            {
                string source = File.ReadAllText(this.path, new UTF8Encoding(false, true));
                SetTeams(Parse(source));
                document.Accept(this.path, source);
            }
            catch (FileNotFoundException) { } // First use. An empty existing file is still a read failure.
            catch (Exception ex) when (ex is JsonException or InvalidDataException or DecoderFallbackException)
            {
                Status = TeamResult.Corrupt;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Status = TeamResult.Unavailable;
            }
        }

        private static bool ValidName(string name) =>
            name is { Length: > 0 and <= MaxNameLength } && name.Trim() == name && !name.Any(char.IsControl);

        private static List<SavedTeam> Parse(string source)
        {
            using var reader = new JsonTextReader(new StringReader(source)) { DateParseHandling = DateParseHandling.None };
            var rows = JArray.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new InvalidDataException();

            var names = new HashSet<string>(Names);
            var teams = new List<SavedTeam>();
            foreach (var row in rows)
            {
                if (row is not JObject { Count: 2 } || row["name"]?.Type != JTokenType.String ||
                    row["members"] is not JArray { Count: >= 1 and <= TeamDraft.MaxMembers } members)
                    throw new InvalidDataException();
                string name = (string)row["name"];
                if (!ValidName(name) || !names.Add(name) ||
                    members.Any(token => token is not JValue { Value: long id } || id is < 1000 or > 9999))
                    throw new InvalidDataException();
                var ids = members.Values<int>().ToArray();
                if (ids.Distinct().Count() != ids.Length) throw new InvalidDataException();
                teams.Add(new SavedTeam(name, ids));
            }
            return teams;
        }

        private void SetTeams(List<SavedTeam> teams)
        {
            // A newer build may know characters unavailable here. Keep their entire teams on disk.
            all = teams;
            Saved = all.Where(team => TeamDraft.ValidMembers(team.Members)).ToList().AsReadOnly();
        }

        /// <summary>Omitting originalName always creates a new team. Never infer overwrite intent from the new name.</summary>
        internal TeamResult Save(string name, IEnumerable<int> members, string originalName = null)
        {
            if (Status != TeamResult.Success) return Status;
            name = name?.Trim();
            if (!ValidName(name)) return TeamResult.InvalidName;
            var ids = members?.Take(TeamDraft.MaxMembers + 1).ToArray();
            if (!TeamDraft.ValidMembers(ids)) return TeamResult.InvalidMembers;
            var original = Saved.FirstOrDefault(t => Names.Equals(t.Name, originalName));
            if (originalName != null && original == null) return TeamResult.NotFound;
            if (all.Any(t => t != original && Names.Equals(t.Name, name))) return TeamResult.DuplicateName;
            var next = new List<SavedTeam>(all);
            next.Remove(original);
            next.Insert(0, new SavedTeam(name, ids));
            return Commit(next);
        }

        internal TeamResult Delete(string name)
        {
            if (Status != TeamResult.Success) return Status;
            var original = Saved.FirstOrDefault(t => Names.Equals(t.Name, name));
            if (original == null) return TeamResult.NotFound;
            var next = new List<SavedTeam>(all);
            next.Remove(original);
            return Commit(next);
        }

        private TeamResult Commit(List<SavedTeam> next)
        {
            try
            {
                // Serialize the conflict check and replacement across concurrently running workbenches.
                using var gate = new FileStream(path + ".lock", FileMode.CreateNew, FileAccess.Write,
                    FileShare.None, 1, FileOptions.DeleteOnClose);
                if (document.Conflicts(path)) return Status = TeamResult.Changed;
                document.Save(path, JsonConvert.SerializeObject(next));
                SetTeams(next);
                return TeamResult.Success;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EncoderFallbackException)
            {
                return TeamResult.Unavailable;
            }
        }
    }
}

/**
 *  Grasscutter Tools
 *  Copyright (C) 2023 jie65535
 *
 *  This program is free software: you can redistribute it and/or modify
 *  it under the terms of the GNU Affero General Public License as published
 *  by the Free Software Foundation, either version 3 of the License, or
 *  (at your option) any later version.
 *
 *  This program is distributed in the hope that it will be useful,
 *  but WITHOUT ANY WARRANTY; without even the implied warranty of
 *  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 *  GNU Affero General Public License for more details.
 *
 *  You should have received a copy of the GNU Affero General Public License
 *  along with this program.  If not, see <https://www.gnu.org/licenses/>.
 *
 **/


namespace GrasscutterTools.Game.Data.Excels
{
    internal class SceneTagData
    {
        public int Id { get; set; }

        public string SceneTagName { get; set; }

        public int SceneId { get; set; }

        public bool IsDefaultValid { get; set; }

        // SceneTag.txt stores the default flag as a suffix on the resource name.
        private const string DefaultSuffix = " (Default)";

        internal string ResourceLabel() => IsDefaultValid ? SceneTagName + DefaultSuffix : SceneTagName;

        internal static SceneTagData FromResource(int sceneId, int tagId, string label)
        {
            bool marked = label.EndsWith(DefaultSuffix, System.StringComparison.Ordinal);
            return new SceneTagData
            {
                SceneId = sceneId,
                Id = tagId,
                SceneTagName = marked ? label.Substring(0, label.Length - DefaultSuffix.Length) : label,
                IsDefaultValid = marked
            };
        }
    }
}

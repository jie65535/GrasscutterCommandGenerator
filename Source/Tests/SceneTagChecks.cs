// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Windows.Forms;
using GrasscutterTools.Game.Data.Excels;

namespace GrasscutterTools.Pages
{
    internal partial class PageSceneTag
    {
        internal static void RunSceneTagChecks()
        {
            using var page = new PageSceneTag();
            string output = null;
            page.SetCommand = (command, args) => output = command + " " + args;
            page.OnLoad();
            var root = page.TvSceneTags.Nodes["3"];
            var preset = root.Nodes["102"];
            var regular = root.Nodes["103"];
            if (preset.Tag is not SceneTagData { IsDefaultValid: true, Id: 102, SceneId: 3 } data ||
                regular.Tag is not SceneTagData { IsDefaultValid: false, Id: 103 } ||
                data.ResourceLabel() != preset.Text || SceneTagData.FromResource(3, 1, "A (Default) B").IsDefaultValid)
                throw new InvalidOperationException("Scene tag resource format");

            void Click(TreeNode node, MouseButtons button, string expected)
            {
                output = null;
                page.TvSceneTags_NodeMouseClick(page.TvSceneTags, new TreeNodeMouseClickEventArgs(node, button, 1, 0, 0));
                if (output != expected) throw new InvalidOperationException($"Scene tag {button}: {output} != {expected}");
            }

            // Changing the visible labels must never reverse an action.
            preset.Text = "A";
            regular.Text = "B (Default)";
            foreach (bool add in new[] { true, false })
            {
                page.RbOnSelectedCheck.Checked = add;
                page.RbOnDefaultSelectedCheck.Checked = !add;
                Click(regular, MouseButtons.Left, add ? "/tag add 103" : "/tag remove 103");
                Click(regular, MouseButtons.Right, add ? "/tag remove 103" : "/tag add 103");
                Click(preset, MouseButtons.Left, add ? "/tag remove 102" : "/tag add 102");
                Click(preset, MouseButtons.Right, add ? "/tag add 102" : "/tag remove 102");
            }

            page.ChkOnSceneSelectedEnter.Checked = false;
            Click(root, MouseButtons.Left, null);
            page.ChkOnSceneSelectedEnter.Checked = true;
            Click(root, MouseButtons.Left, "/tp 0 400 0 3");
        }
    }
}

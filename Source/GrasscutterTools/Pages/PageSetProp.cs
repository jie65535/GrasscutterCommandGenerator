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

using System;
using System.Windows.Forms;

using GrasscutterTools.Core.Player;
using GrasscutterTools.Game.Props;
using GrasscutterTools.Properties;

namespace GrasscutterTools.Pages
{
    internal partial class PageSetProp : BasePage
    {
        public override string Text => Resources.PageSetPropTitle;

        private readonly PlayerState Player;
        private bool applying;
        private readonly CheckBox[] switches;

        public PageSetProp()
        {
            Player = new PlayerState((command, args) => SetCommand(command, args), commands => SetCommandBatch(commands));
            InitializeComponent();
            switches = new[] { LblGodMode, LblUnlimitedStamina, LblUnlimitedEnergy, ChkTimeFreeze, ChkFly, ChkDive };
            Player.Changed += ApplyState;
            NUDOpenStateValue.ValueChanged += (_, _) =>
            {
                if (!applying) Player.SelectOpenState((int)NUDOpenStateValue.Value);
            };
            ApplyState();
        }

        // The classic controls mirror accepted edits, including edits made in WPF.
        // A narrower numeric range must never prepare another operation.
        private void ApplyState()
        {
            applying = true;
            try
            {
                void SetNumber(NumericUpDown field, PlayerNumber number)
                {
                    field.Maximum = number.Maximum;
                    field.Minimum = number.Minimum;
                    field.Value = number.Value;
                }
                SetNumber(NUDWorldLevel, Player.World);
                SetNumber(NUDTowerLevel, Player.Tower);
                SetNumber(NUDBPLevel, Player.Pass);
                if (CmbPlayerProperty.Items.Count > 0 && CmbPlayerProperty.SelectedItem != Player.Selected)
                    CmbPlayerProperty.SelectedItem = Player.Selected;
                SetNumber(NUDPlayerPropertyValue, Player.Attribute);
                LblPlayerPropertyDesc.Text = Player.Selected.Description;
                NUDOpenStateValue.Value = Player.OpenState ?? 0;
                foreach (var option in switches) option.Checked = Player.IsEnabled((string)option.Tag);
            }
            finally { applying = false; }
        }

        public override void OnLoad()
        {
            PlayerProperty.LoadLabels(Resources.PlayerProperty);
            applying = true;
            try
            {
                CmbPlayerProperty.DisplayMember = nameof(PlayerProperty.Name);
                CmbPlayerProperty.DataSource = PlayerProperty.Values;
            }
            finally { applying = false; }
            ApplyState();
        }

        private void NUDWorldLevel_ValueChanged(object sender, EventArgs e)
        {
            if (!applying) Player.Set(Player.World, (int)NUDWorldLevel.Value, true);
        }

        private void NUDBPLevel_ValueChanged(object sender, EventArgs e)
        {
            if (!applying) Player.Set(Player.Pass, (int)NUDBPLevel.Value, true);
        }

        private void NUDTowerLevel_ValueChanged(object sender, EventArgs e)
        {
            if (!applying) Player.Set(Player.Tower, (int)NUDTowerLevel.Value, true);
        }

        private void BtnSetPropButton_Click(object sender, EventArgs e) => Player.RevealMap();

        private void BtnSetOpenState_Click(object sender, EventArgs e) => ApplyOpenState(true);
        private void BtnUnsetOpenState_Click(object sender, EventArgs e) => ApplyOpenState(false);

        private void ApplyOpenState(bool enable)
        {
            Player.SelectOpenState((int)NUDOpenStateValue.Value);
            Player.SetOpenState(enable);
        }

        private void NUDPlayerPropertyValue_ValueChanged(object sender, EventArgs e)
        {
            if (!applying && CmbPlayerProperty.SelectedIndex >= 0)
                Player.Set(Player.Attribute, (int)NUDPlayerPropertyValue.Value, true);
        }

        private void BtnPlayerPropertyButton_Click(object sender, EventArgs e)
        {
            if (CmbPlayerProperty.SelectedIndex >= 0) Player.SetPropertySwitch(sender == BtnPlayerPropertyOn);
        }

        private void CmbPlayerProperty_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (!applying && CmbPlayerProperty.SelectedItem is PlayerProperty selected)
                Player.Select(selected);
        }

        private void PropCheckedChanged(object sender, EventArgs e)
        {
            if (!applying && sender is CheckBox option) Player.SetFlag((string)option.Tag, option.Checked);
        }

        private void BtnUnlockMapBarrier_Click(object sender, EventArgs e) => Player.UnlockBoundaries();
        private void BtnUnlockAll_Click(object sender, EventArgs e) => Player.UnlockAll();
    }
}

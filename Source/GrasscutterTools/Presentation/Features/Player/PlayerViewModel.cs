// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using GrasscutterTools.Core.Player;
using GrasscutterTools.Game.Props;

namespace GrasscutterTools.Presentation.Features.Player
{
    // Invalid and incomplete drafts live only for this visit. Accepted settings live
    // on PlayerState and survive switching between the two interfaces.
    internal sealed class PlayerViewModel : INotifyPropertyChanged, IDisposable
    {
        internal const int Custom = -1;
        internal PlayerState Player { get; }
        public event PropertyChangedEventHandler PropertyChanged;
        public bool Binary => Player.IsBinary;
        public bool Numeric => !Binary;
        public string Description => Player.Selected.Description;
        public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
        public bool CanApplyState => Player.OpenState.HasValue;
        public bool IsCustom => Choice == Custom;
        public bool NeedsChoice => !Choice.HasValue;
        internal int? Choice { get; private set; }
        internal string CustomText { get; private set; } = "";
        internal int? CustomId => int.TryParse(CustomText.Trim(), NumberStyles.None,
            CultureInfo.InvariantCulture, out int id) ? id : null;

        internal PlayerViewModel(PlayerState player, IReadOnlyDictionary<int, string> names)
        {
            Player = player;
            if (player.OpenState is int id)
            {
                Choice = names.ContainsKey(id) ? id : Custom;
                if (IsCustom) CustomText = id.ToString(CultureInfo.InvariantCulture);
            }
            Player.Changed += Refresh;
        }

        private void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
        public void Dispose() => Player.Changed -= Refresh;

        internal void Select(PlayerProperty property) => Player.Select(property);

        internal void SetBinary(bool value)
        {
            if (Binary) Player.SetPropertySwitch(value);
        }

        internal void Edit(PlayerNumber number, string text, bool reuse = false)
        {
            if (number.TryParse(text, out int value) && (!reuse || value == number.Value))
                Player.Set(number, value, reuse);
        }

        internal void ChooseState(int? choice)
        {
            Choice = choice;
            SyncState();
        }

        internal void EditCustom(string text)
        {
            CustomText = text;
            if (IsCustom) SyncState();
        }

        private void SyncState()
        {
            var id = IsCustom ? CustomId : Choice;
            // Switching between a named and a typed ID still changes the visible UI.
            if (Player.OpenState == id) Refresh();
            else Player.SelectOpenState(id);
        }

        internal void StepCustom(int delta)
        {
            if (CustomId is not int value) return;
            long next = (long)value + delta;
            if (next >= 0 && next <= int.MaxValue) EditCustom(next.ToString(CultureInfo.InvariantCulture));
        }
    }
}

// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Windows.Forms;

namespace GrasscutterTools.Pages
{
    // WPF needs the managed Items and selection events only. A live native list
    // would otherwise duplicate every insertion, even after switching layouts.
    internal sealed class ResourceListBox : ListBox
    {
        internal void UseManagedItems()
        {
            Visible = false;
            if (IsHandleCreated) DestroyHandle();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            // ListBox populates its native rows inside OnHandleCreated.
            BeginUpdate();
            try { base.OnHandleCreated(e); }
            finally { EndUpdate(); }
        }
    }
}

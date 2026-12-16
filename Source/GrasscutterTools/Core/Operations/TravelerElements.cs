// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;

using GrasscutterTools.Game;

namespace GrasscutterTools.Core.Operations
{
    internal static class TravelerElements
    {
        // Classic resources use positional entries. Neither the enum nor the WPF filter order matches them.
        internal static readonly IReadOnlyList<(AvatarElement Element, string Argument)> ClassicOrder =
            Array.AsReadOnly(new[]
            {
                (AvatarElement.Unknown, "white"),
                (AvatarElement.Pyro, "fire"),
                (AvatarElement.Hydro, "water"),
                (AvatarElement.Anemo, "wind"),
                (AvatarElement.Cryo, "ice"),
                (AvatarElement.Geo, "rock"),
                (AvatarElement.Electro, "electro"),
                (AvatarElement.Dendro, "grass")
            });
    }
}

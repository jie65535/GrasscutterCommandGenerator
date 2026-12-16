# Community landmarks

Grasscutter Tools adapted 30 waypoint locations on 2026-12-15 from [BetterGI’s tp.json](https://github.com/babalae/better-genshin-impact/blob/0e0e48111c1fdc0ba6b9b77b8d3edd5507d97578/BetterGenshinImpact/GameTask/AutoTrackPath/Assets/tp.json), maintained by the BetterGI contributors. This selection is provided under [GNU GPL v3](LICENSE.txt), the [upstream license](https://github.com/babalae/better-genshin-impact/blob/0e0e48111c1fdc0ba6b9b77b8d3edd5507d97578/LICENSE).

The SHA-256 of the downloaded JSON is `47c50e0dd170937093b610e4eedbc967661317af052b1307b60c9192e013c6c3`. The editable [Landmarks.tsv](Landmarks.tsv) is included in the repository and embedded in the application as `GrasscutterTools.TravelLandmarks`.

Each tab-separated row starts with the scene ID and the upstream point ID. These identify a `TeleportWaypoint` in `data[].points`. The next three columns store its `tranPosition` converted to whole-number coordinates. X and Z are rounded to the nearest integer and Y is rounded up. The final four columns contain regional labels in Simplified Chinese, Traditional Chinese, English and Russian, adapted for the selector.

Preview a location before applying it. The landing position can vary by server version. No map artwork, commands or scripts are included.

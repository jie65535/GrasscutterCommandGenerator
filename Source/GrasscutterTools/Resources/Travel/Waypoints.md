# 旅行地点数据

[Waypoints.tsv](Waypoints.tsv) 收录 980 个地点，含 818 个传送锚点、64 座神像、74 个秘境入口和 24 个特殊地点。[精选 30 处](Landmarks.tsv) 都在这 980 个地点中，按场景 ID 和点位 ID 配对即可。两个列表各自保留名称和坐标精度。

| 场景 ID | 地图 | 地点数 |
| --- | --- | --- |
| 3 | 提瓦特大陆 | 841 |
| 5 | 渊下宫 | 24 |
| 6 | 层岩巨渊·地下矿区 | 15 |
| 11 | 旧日之海 | 17 |
| 101 | 远古圣山 | 19 |
| 102 | 霜月 | 44 |
| 103 | 空之神殿 | 20 |

## 来源和许可

Grasscutter Tools 于 2026-12-15 整理了 BetterGI 贡献者维护的 [tp.json](https://github.com/babalae/better-genshin-impact/blob/0e0e48111c1fdc0ba6b9b77b8d3edd5507d97578/BetterGenshinImpact/GameTask/AutoTrackPath/Assets/tp.json)，转换为 TSV，补充四语短名、楼层、方位和搜索别名。社区数据沿用 [BetterGI 的 GNU GPL v3](https://github.com/babalae/better-genshin-impact/blob/0e0e48111c1fdc0ba6b9b77b8d3edd5507d97578/LICENSE)，附[许可全文](LICENSE.txt)。原始 JSON 的 SHA-256 为 `47c50e0dd170937093b610e4eedbc967661317af052b1307b60c9192e013c6c3`。

该快照的版本字段指向 [6.7 数据](https://github.com/DimbreathBot/AnimeGameData/commit/d8ab29ce843fe7f2a41aa63458fd020a9da130ff)，后续社区更新已加入新基捷城等地点。所有坐标均按场景和点位 ID 与 [7.3 场景表](https://github.com/DimbreathBot/AnimeGameData/tree/ea9e30934a772cd8c63c4dd7ddb5620e2f63ab72/BinOutput/Scene/Point) 逐项核对。这一检查只验证坐标一致性。不同服务端能到达的场景、实际地形和解锁条件可能不同。

地名参照同版的[多语言名称表](https://github.com/DimbreathBot/AnimeGameData/tree/ea9e30934a772cd8c63c4dd7ddb5620e2f63ab72/TextMap)，部分社区复合地名由本项目补译。游戏名称及相关内容的权利归原权利人所有。核对用的游戏数据仓库未声明额外的开放许可，应用仅内置本项目整理的地点索引。

## 生成规则

文件为无表头的 UTF-8 TSV。每行 15 列，依次为场景 ID、点位 ID、X、Y、Z、四语显示名称、类别、搜索别名、四语大区名称。两组四语字段均按简体中文、繁体中文、英文、俄文排列。类别为 `waypoint`、`statue`、`domain` 或 `special`。搜索别名包含原始名称、上游类型和地区层级。

第 12 至 15 列用于地区筛选，共 14 个大区。场景 3 按上游 `country` 归入 8 个地区，神像、秘境和特殊地点也使用此字段。其余 6 个场景各按独立地图归类。场景 6 沿用精选列表中的“层岩巨渊”简称，搜索别名中保留“层岩巨渊·地下矿区”。

- 坐标使用 `tranPosition` 中的落点，保持 X、Y、Z 顺序和原精度，Y 表示高度。例如场景 3 的 10 号点位为 `2281.4954 220.421 -867.6852`。
- 235 处落点可由场景记录的图层 ID 关联至[地图图层](https://github.com/DimbreathBot/AnimeGameData/blob/ea9e30934a772cd8c63c4dd7ddb5620e2f63ab72/ExcelBinOutput/MapLayerExcelConfigData.json)和[楼层表](https://github.com/DimbreathBot/AnimeGameData/blob/ea9e30934a772cd8c63c4dd7ddb5620e2f63ab72/ExcelBinOutput/MapLayerFloorExcelConfigData.json)。B2 表示地下二层，2F 表示二层。负楼层和场景 6 可搜“地下”。缺少楼层记录时保留原始地区信息，不按海拔猜测。
- 提瓦特大陆同名同层地点的方位按这组落点的中心估算。X 增大朝北，Z 增大朝西。仍有同名时追加点位编号。独立场景直接用点位编号区分同名地点。

在仓库根目录下用 Python 3.9 或更高版本运行 [生成脚本](../../../../Tools/build_waypoints.py)。首次运行下载固定版本的公开 JSON 到 `Source/GrasscutterTools/obj/Waypoints`，也可在命令末尾指定已有的缓存目录。应用运行时无需下载这些文件。

```text
python -X utf8 Tools/build_waypoints.py
```

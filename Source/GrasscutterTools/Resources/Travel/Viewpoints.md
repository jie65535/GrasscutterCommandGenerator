# 观景点索引

[Viewpoints.tsv](Viewpoints.tsv) 收录了 7.3 图鉴中能匹配到场景交互物的 159 个观景点。坐标保留游戏原始单位和小数精度。玩家可以按图鉴名“守护神像的湖泽”搜索，也可以输入“星落湖”或“坠星山谷”查找同一处地点。

| 场景 ID | 地图 | 数量 |
| --- | --- | ---: |
| 3 | 提瓦特大陆 | 148 |
| 6 | 层岩巨渊·地下矿区 | 7 |
| 101 | 远古圣山 | 2 |
| 1004 | 西风骑士团·图书馆 | 1 |
| 1008 | 西风大教堂 | 1 |

**使用前请预览目标。** 坐标取自观景交互物，未在实服验证角色落脚位置、解锁条件或相机朝向。47 个点的上游文件注明使用了自动生成的场景数据。不同版本的服务器可能缺少对应地形或室内场景。

## 来源和核对

1. 以 [7.3 观景图鉴](https://gitlab.com/Dimbreath/animegamedata2/-/blob/ea9e30934a772cd8c63c4dd7ddb5620e2f63ab72/ExcelBinOutput/ViewCodexExcelConfigData.json) 的 279 个 ID 为起点，按 `sceneId` 和 `groupId` 查找 [AstaPS-Resource 的场景文件](https://github.com/MeChen618/AstaPS-Resource/tree/228a5c3f22bf61702f419a5665508c7d24fae92d/Scripts/Scene)。本次用该提交的 Git 文件哈希核对了找到的全部 162 份文件，另有 117 份缺失。
2. 只读取同组内 `configId` 与图鉴相同且 `gadgetId` 为 `70800028` 的唯一一组 `pos` 数字。例如 [星落湖](https://github.com/MeChen618/AstaPS-Resource/blob/228a5c3f22bf61702f419a5665508c7d24fae92d/Scripts/Scene/3/scene3_group133003635.lua#L22) 对应图鉴 `70100001`、组 `133003635`、配置 `635001`。图鉴 `70700020`、`70700022` 和 `70800032` 缺少匹配记录，已排除。
3. 按图鉴名称、`CityConfigData` 与 `WorldAreaConfigData` 的名称哈希查[四语名称表](https://gitlab.com/Dimbreath/animegamedata2/-/tree/ea9e30934a772cd8c63c4dd7ddb5620e2f63ab72/TextMap)。搜索别名包含图鉴编号及能查到的地点、上级区域名称。场景 6 和 101 单独分区，两个室内场景归入蒙德。

文件为无表头的 UTF-8 TSV，按图鉴 ID 排序。15 列依次是场景 ID、带 `v` 前缀的图鉴 ID、X、Y、Z、四语显示名称、类别 `viewpoint`、搜索别名、四语大区名称。两组语言的顺序均为简体中文、繁体中文、英文、俄文，与[旅行地点](Waypoints.md)一致。所有 ID、各语言显示名称、同场景坐标均已检查无重复。

## 离线复核

在 `Source/GrasscutterTools` 目录下，将两个路径换成上述固定版本的本地根目录。脚本使用 Python 3 标准库，只读取表格和场景文本，既不会运行 Lua，也不会联网。

```text
python -X utf8 Tools/build_viewpoints.py path/to/AnimeGameData path/to/AstaPS-Resource --check
```

去掉 `--check` 即可重新生成。按 LF 换行计算的 SHA-256 为 `aa80deef1351470b904a94b2d1cbbcc998431b716ac11287d871f49fe73d7a87`。

## 许可范围

应用仅收录整理后的编号、地点短名、坐标与检索字段，不含上游脚本、图鉴描述、地图或图片。AstaPS-Resource 仓库附有 [MIT 许可](https://github.com/MeChen618/AstaPS-Resource/blob/228a5c3f22bf61702f419a5665508c7d24fae92d/LICENSE)，全文如下。图鉴及多语言表所在仓库未声明额外开放许可。游戏名称及相关内容的权利归原权利人所有。

MIT License

Copyright (c) 2026 Asta

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

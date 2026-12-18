# Game catalog supplements

The supplemental names and icon filenames were imported on 2026-12-17, with
the complete quest correction on 2026-12-18, from
[Dimbreath/AnimeGameData](https://gitlab.com/Dimbreath/animegamedata2), commit
[`663f2f3ea151be236d223b7fc3860df101edfac4`](https://gitlab.com/Dimbreath/animegamedata2/-/tree/663f2f3ea151be236d223b7fc3860df101edfac4),
`CNRELWin7.3.0_R50044743_S49994050_D49996788` (2026-12-15 UTC).
Thank you to Dimbreath for maintaining the release data and translations.
The application already credits AnimeGameData and Dimbreath in About.
Upstream data and artwork retain their respective owners' rights; this import
does not assign the application's source license to upstream content.

The import audited Achievement, Activity, Artifact, ArtifactCat, Avatar,
Cutscene, Dungeon, Gadget, Item, Monsters, Quest, Scene and Weapon catalogs in
Simplified Chinese, Traditional Chinese, English and Russian, as well as the
shared scene tags and weather IDs. The first audit checked the Excel tables
only. Its quest coverage was incomplete: `QuestExcelConfigData` has 17,814
subquests, whereas `BinOutput/Quest` has 34,553. The complete quest import below
corrects that omission. Historical IDs and curated names were retained.

| Catalog | zh-cn | zh-tw | en-us | ru-ru |
| --- | ---: | ---: | ---: | ---: |
| Monster names filled | 1,502 | 1,553 | 1,574 | 1,574 |
| Gadget names filled | 20 | 20 | 0 | 0 |
| Quest objectives filled | 0 | 1 | 1 | 1 |
| Total | 1,522 | 1,574 | 1,575 | 1,575 |

These initial supplements are 6,246 localized rows, not distinct game IDs. Monster variants
use the name linked by `describeId` in `MonsterDescribeExcelConfigData`, keeping
their internal variant alias for searching. Gadget names use exact TextMap
hashes or explicit material/furniture links. Existing quest titles and
objectives containing ` - ` are preserved independently.

The icon index gained 12,127 missing mappings: 10,555 inventory/furniture,
1,558 monster variants, 12 weapons and 2 artifact sets. Existing index overrides
were retained. Filenames come from Excel icon fields and explicit foreign keys;
no filenames or coordinates were guessed. This source contains metadata, not
the image textures. The offline thumbnail pack is unchanged, and other images
continue to use the application's existing online image providers.

Some test, internal and obsolete records have no localized name even in this
dump. Their placeholders remain. The import does not copy another creature's
name based on a similar numeric ID. Historical quests absent from this dump,
manual scene names, color tables, travel positions and community builds remain
intact.

## Complete quest catalog

`build_quest_catalog.py` validates and reads all 4,572 `BinOutput/Quest/*.json`
definitions, then unions their subquests with the Excel table. It uses record
IDs rather than filenames (some filenames are hashes), validates unique IDs
and parent relationships, and retains historical catalog entries. BinOutput
provides the proper short `descTextMapHash`; misleading Excel fields are not
guessed from their values. Chapter names come from `ChapterExcelConfigData`.

| Quest catalog | zh-cn | zh-tw | en-us | ru-ru |
| --- | ---: | ---: | ---: | ---: |
| Previous subquests | 24,416 | 17,814 | 17,814 | 17,814 |
| Added subquests | 10,137 | 16,739 | 16,739 | 16,739 |
| Existing names/objectives filled | 568 | 46 | 46 | 46 |
| Final subquests | 34,553 | 34,553 | 34,553 | 34,553 |

That adds 60,354 localized rows and fills 706 existing rows, in addition to the
initial supplements. Every source subquest ID is present in all four languages.
The complete sorted ID set has SHA-256
`e9d0acaa9affd3c51bfe503257db6411f3e2058a17a767e0713d0eba22f18e6e`
(one decimal ID and LF per line). Release checks verify the actual embedded
catalog against this fingerprint, including duplicates and total counts.

New entries use `chapter · main quest - short objective` when a chapter title
is available, making acts searchable in both interfaces. Existing valid
labels remain intact. Chapter 1706, **致无垢的黎明 / To a Dawn Unstained**, includes
all 87 subquests of main quests 7033 and 7034. The default hidden/test filters
still apply: Simplified Chinese shows 64 steps by default and all 87 with the
hidden/test filters enabled. Enable the checkboxes on the quest page to view
internal steps.
Missing translations fall back to explicitly marked CHS text. Missing source
text remains `[N/A] hash`; an included ID does not imply a published objective.

`QuestCatalogSupplement.json` records the full-import counts, source ID hash,
individual Excel/TextMap hashes, a compact manifest fingerprint of all 4,572
validated BinOutput files, and the exact 87 acceptance IDs. The in-app Debug
converter also merges BinOutput definitions, with an Excel-only compatibility
fallback for older dumps. This data update does not establish server support
for every quest ID.

`GameDataSupplement.json` records the source Git blob IDs, normalized input
SHA-256 hashes, per-catalog audit counts and examples. The importer validates
each input against the pinned commit, including CRLF checkouts and split/Medium
TextMaps. It refuses to write if the source version has catalog IDs missing from
the tool; use the full quest importer for tasks and the regular converter for
other catalogs when updating to another version. Repeating both importers on
the updated tables produces no changes.

From the repository root, with Python 3 and a sparse checkout containing the
required `ExcelBinOutput` files, **all `BinOutput/Quest` files**, and all
CHS/CHT/EN/RU TextMap shards (including Medium):

```text
python Source/GrasscutterTools/Tools/build_quest_catalog.py PATH_TO_DATA --report quests.json
python Source/GrasscutterTools/Tools/build_quest_catalog.py PATH_TO_DATA --write --report quests.json
python Source/GrasscutterTools/Tools/supplement_game_resources.py PATH_TO_DATA --report audit.json
python Source/GrasscutterTools/Tools/supplement_game_resources.py PATH_TO_DATA --write --report audit.json
python -m unittest discover -s Source/GrasscutterTools/Tools/tests
msbuild Source/Tests/Workbench.proj /p:Configuration=Release /p:Checks=RunGameResourceChecks+RunQuestImportChecks+RunFullQuestCatalogChecks+RunQuestActionChecks
```

The importer performs a dry run unless `--write` is supplied. It does not fetch
images, change game-server data or read player connection settings.

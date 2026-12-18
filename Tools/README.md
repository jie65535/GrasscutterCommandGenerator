# Updating GcTools resources

Run these commands from the repository root with Python 3.9 or newer.
The catalog updater uses the standard library. Running GcTools itself requires no Python installation.

```bat
python Tools/update_resources.py --check
python Tools/update_resources.py --source D:/AnimeGameData
python Tools/update_resources.py --source D:/AnimeGameData --write
python -m unittest discover -s Tools/tests
```

The first command checks the four existing catalogs for matching IDs in each table.
The second previews the files that would change. Only `--write` updates the project.
Review the changes under `Source/GrasscutterTools/Resources` before rebuilding.
To compare imports in isolation, first copy that directory and pass the copy with `--resources PATH`.

The source directory contains `ExcelBinOutput`, `TextMap` and, for a complete quest list,
`BinOutput/Quest`. Include CHS, CHT, EN and RU maps, including numbered and Medium files.
For an older Excel-only export the updater keeps historical quest IDs. An empty quest
directory or invalid definitions stop the import. Use `--only quests`, `--only activities`
or `--only banners` to refresh just those tables.

The updater reads existing labels from disk. Keep curated group headings and custom
names in the resource files. Shared translations for item, gadget and monster categories
live in [categories.json](categories.json). Preview any removals carefully. A missing ID
can indicate an old dump. Writing a smaller catalog requires `--allow-removed`.
Files are staged before replacement. If a replacement fails the tool restores earlier
files from that run.

## Remote source

```bat
python Tools/update_resources.py --remote --branch main
```

This uses Git to check out the data folders from Dimbreath's AnimeGameData2 repository
into a temporary directory. Specify a different URL after `--remote` to select a mirror.
Use Git's credential manager for private repositories. For reproducible updates use
`--source` with a checkout at the desired commit.

## Other generators

- [Pinned catalog audits and icon supplements](../Source/GrasscutterTools/Resources/SUPPLEMENT_SOURCE.md) retain their own source and hash checks.
- [Waypoint generation](../Source/GrasscutterTools/Resources/Travel/Waypoints.md) and [wish history](../Source/GrasscutterTools/Resources/Gacha/README.md) use separate data sources.
- `build_viewpoints.py`, `build_icon_index.py` and `build_thumbnails.py` are separate from the catalog update. Thumbnail generation uses Pillow and requests.

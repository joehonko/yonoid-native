# Release notes

What each release adds. The release workflow (`.github/workflows/release.yml`) puts a tag's section under the release's
download text, so each section starts with `## vX.Y` exactly.

## v1.1

**New in v1.1** (milestones N17-N23; details in `docs/roadmap.md`):
- **Space above** (Picture page): 32 px more picture over the level, so Noid stays in view when he is up there.
- **Lives** (Gameplay page, changes the original): 3, 5, 9 or infinite.
- **Music and effects volumes** (Sound page), under the overall volume.
- **Widescreen** fills the starts and ends of levels, looks ahead in level 7, and shows enemies still to come standing
  where they will appear (picture only).
- **Sprite colours** (beta): a contrast pass on the Natural colours and a new face for Noid.
- From the source code: `--export-midi` writes the songs as MIDI files from your ROM's data.
- Linux: checked on a PC running Ubuntu (keyboard, pad, sound); with no sound device the game now plays silent instead
  of stopping.

**Upgrading from v1.0:** the game data made by v1.0 is out of date. On the first start v1.1 builds it again from your
ROM (about 20 seconds); keep the ROM where v1.0 found it, or put it there again. Settings and progress are kept. Save
states from v1.0 may not load.

## v1.0

First release (2026-12-01): Windows zip and Linux AppImage; the game data is built on first run from your own ROM.

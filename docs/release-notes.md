# Release notes

What each release adds. The release workflow (`.github/workflows/release.yml`) puts a tag's section under the release's
download text, so each section starts with `## vX.Y` exactly.

## v1.2.1

**Fixed in v1.2.1:**
- **Files deleted by `--pack-dir`.** Building the game data into a folder that already held other files deleted all of them.
  A build now replaces only the game's own data there and leaves everything else alone. (The same happened to files put
  into the game's own `pack` folder when the data was built again.)
- The right ROM is now accepted whatever its 16-byte header looks like. Files with an older header were refused as
  another version.
- **Checkpoints** (beta): losing a life just after a level's first checkpoint moved that checkpoint to the start of the level.
- **Start at level:** the chosen level is no longer lost when the title screen is left alone until its demo plays.

**Upgrading from v1.2:** the game data, settings and progress are kept. Save states from v1.2 load by replaying their
inputs, which can take a moment. If the checkpoint or start-at-level bug had happened in that game, its save can continue
from another place.

## v1.2

**New in v1.2:**
- **Security: save files.** A crafted save file could make the game run code from outside the game. A save can now only
  hold the game's own data. In v1.0 and v1.1, do not load save files from other people.
- **Damaged files** no longer crash the game or load as a broken game: a damaged save is refused, a damaged game pack opens
  the first-run screen, which builds it again from your ROM, and a damaged art or level layer is left out with a message.
- The game no longer stands still when the screen stops pacing it (display lock with a hidden window or a driver that
  overrides vsync).
- Loading a save or rewinding no longer shows a false CHECKPOINT notice.
- **Sprite colours** Natural and Shaded are no longer beta, and **MODERN** now turns on the Natural colours too.
- For layer makers: other files in `chr/`, maps with flipped tiles, scripts without an ending and songs without a note no
  longer stop the game; the converter answers bad input with a message.

**Upgrading from v1.1:** the game data, settings and progress are kept. Save states from v1.1 load by replaying their
inputs, which can take a moment. Saves made with v1.2 do not load in older versions.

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

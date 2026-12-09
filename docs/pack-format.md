# Asset pack format (version 1)

A pack is a folder. The converter writes the **base pack** to `packs/generated/base/` (git-ignored, regenerated from the user's ROM). Later packs (redrawn art, new content) use the same layout and are layered on top (see "Layer packs"). The code that reads packs is `src/YoNoid.Assets`; it knows nothing about the ROM.

All JSON is camelCase, indented, with sorted maps, so regenerating a pack from the same ROM gives byte-identical files.

## Files
| Path | Content |
|---|---|
| `manifest.json` | format, generator, source ROM CRC32, `files` (path to SHA-256, every file except itself), `counts`, `skipped` (what was not exported and why) |
| `palettes.json` | system colours, the 36 screen palettes, sprite variants, colour cycling |
| `chr/bankNN.png` | the 32 CHR banks of 4 KB as indexed sheets (16x16 tiles, pixel value 0-3). HUD and font tiles are in these |
| `frames.json` + `frames/*.png` | sprite frames and layouts |
| `levels/levelNN.tmj`, `levelNN-blocks.png`, `levelNN.json` | level maps, block tilesets, level data (levels 1-14) |
| `screens/screenNN.png`, `.json` | every screen as the game sets it up: the non-level screens and each level's own screen |
| `animations.json` | layers only: extra frames for pictures (see "Layer packs") |

`PackValidator` reports files that are missing, changed or unlisted, and checks every section below.

## Frame keys
`fx.17@25-3`, `ls0a.85@31-0`.
- `fx` = the original's fixed pictures `$00-$7B`; `ls<set>` = the per-level set of pictures `$80-$FF` (set number as two hex digits).
- The number after the dot is the picture number in two hex digits (the number in an object's picture column).
- After `@`: the sprite CHR bank and the background CHR bank (decimal) the image was drawn with. Odd tiles of 8x16 sprites come from the background bank, so the same picture differs between places.
- Which set a picture belongs to: the game's override (the frame view's sprite order carries it) when not 0, otherwise `spriteSet` of the level file.

## Frame images and layouts
- Frame image: 8-bit indexed PNG with exactly 16 palette entries (preview colours). Pixel value = `slot * 4 + pattern value`; 0 is transparent.
- Slot is the original's sprite palette (0-3). Real colours come from a screen palette (`palettes.screens`, entries 16-31) or a named sprite variant, chosen by the renderer.
- Uncut and unclipped, pieces composited in layout order with the first on top (what the picture hardware does for overlapping sprites).
- `frames.json` `frames`: per key `file`, `width`, `height`, `originX`, `originY` (where the object's own X, Y lies in the image; can lie outside it). Several keys can share one file.
- `frames.json` `layouts`: per layout id (the key without the banks, e.g. `fx.17`) the pieces in drawing order: `dx`, `dy`, `tile`, `slot`, `flipX`, `flipY`, `behind`. A piece's top left is at (object X + dx, object Y + dy). With these a renderer can clip at the screen edges, cut at the top and handle priority exactly like the original.

## Palettes
- `systemColors`: 64 entries `#RRGGBB` (the project's generated NES palette).
- `screens`: the original's screen palettes, each 32 system colour indices (16 background, then 16 sprite).
- `spriteVariants`: named replacements for entries 1-3 of one sprite slot: `player.normal`, `player.speed` (speed power-up flicker), `player.hurt` (blink after a hit).
- `cycling`: per-level background colour cycling as data (entries, period, description). The live palette in the frame view is what a renderer follows; this records what moves.

## Levels
- `levelNN.tmj`: a Tiled map (orthogonal, one tile layer `blocks`, tile id = block number + 1, tileset `levelNN-blocks.png`). Horizontal levels are 7 blocks high, the vertical level (13) is 8 blocks wide and 96 high.
- `levelNN-blocks.png`: RGBA, 32x32 px blocks, 16 per row, coloured with the level's palette (for editing and previews).
- `levelNN.json`: `blocks` (per block `colours`: four 2-bit palette numbers, bits 0-1 top left, 2-3 top right, 4-5 bottom left, 6-7 bottom right quadrant of 2x2 tiles; and 16 `tiles`, 4x4 row by row), `triggers` (per column, or per row for the vertical level: 0 or an index into `objects`), `objects` (`place`, `kind`; entry 0 unused; only entries the triggers refer to), `paletteNumber`, `spriteBank`, `backgroundBank`, `spriteSet`, `splitLine`, `nametable`, solid tile range (`solidFrom`, `solidFromInAir`, `solidBefore`), scroll start (`scrollStartPage`, `scrollStartFine`), `pageLimit`, `startingObjects`, `music`, `screen` (the original's screen number).
- Tile (tx, ty) of the level: block = map[tx / 4, ty / 4], tile = `blocks[block].tiles[ty % 4 * 4 + tx % 4]`. `LevelGrid` in `YoNoid.Assets` does this.

## Screens
`screenNN.png` (256x240, background only: no sprites, typed text, score or timer digits) and `screenNN.json`: `name`, `nametables` (2 x 1024 bytes as base64: 960 tile numbers then 64 attribute bytes each), `paletteNumber`, `spriteBank`, `backgroundBank`, `backgroundBankBelowSplit`, `splitLine`, scroll. Exported: 0 title, 1 map, 3 and 5 contest, 6 game over, 7-20 the screens of levels 1-14 (named "level N", set up as the level start does; their rows below the playfield, the status bar and level 1's water, are the base the native renderer draws those bands from), 22-24 story, 25 (no caller found), 26-30 ending, and the hidden minigame of item $F0 (N10b): 4 (the screen before and after it, drawn with variant 1's colours; the palette is picked by the variant at run time) and 31-34, screen 2 as variants 1-4 set it up (its map holds one background per variant; the frame view names these keys, `GameFlow.ViewScreen`). Screen 2 itself is not a file of its own. The `nametables` are also the base of the frame view's screen layer: rows 30-31 of each page (the 64 colour bytes read as tiles) only show in odd scroll cases.

## Game content (N7)
The play logic reads everything it needs about the game from these files (decision 0007). `YoNoid.Assets.Pack.ContentFiles`
writes and loads them; a layer replaces any of them by path (the top-most pack that has a file wins).
| Path | Content |
|---|---|
| `content/kinds.json` | the object kinds by id: start and defeat script, score, properties, picture, animation, toughness, contact box (`halfWidth`, `height`, `topHalfWidth`), the "nearby" reaction (`nearby`, `nearbyX`, `nearbyY`), `rules` (behaviour the original ties to the kind's number: `SpriteOrder`, `GivesHalo`, `Crusher`, `NotStandable` ...), `dropKind`, `partnerKind` |
| `content/scripts.json` | per script its text file, `rules` (`Trampoline`, `DefeatQuietly`, `NoReaction`, `Pinned`) and the original's address; the same for paths |
| `content/scripts/sNN.txt`, `content/paths/pNN.txt` | scripts and paths as text (below) |
| `content/game.json` | object tables (aim directions, random drops, yo-yo box, stand reach, timer blink rows, helper passes), `common` (spark, points, halo, helper, magic pictures; the strong magic's kind and script), game tables (level screens, timers, map positions, checkpoint pages, crush-death tables, area warps, `levelRules`), player tables, starting-object lists |
| `content/screens/screenNN.json` | each screen as the set-up reads it: descriptor fields, scroll bytes, the unused checkpoint bytes, and byte windows (`address` + bytes) of the map, block colours and graphics, trigger table, object list and warp maps. Positions in the state are addresses inside these windows, so every pointer computation is the original's |
| `content/checkpoints.json` (N13) | the restart points of the checkpoints rule (decision 0012), new data from the converter's `Comfort/CheckpointTable.cs`: `{ "checkpoints": [ { "level", "part", "camera", "dropX" } ] }`. `part` 0 = the level's map, 1 = behind its area change (level 9 only); `camera` = camera X (camera Y from the top in the vertical level 13); `dropX`, `dropY` (optional): the survey's landing spot, kept as data but not used since the checkpoints became snapshots (2026-11-22: the run is copied at the first safe moment after the camera passes `camera`). In level 13 the camera is a whole page (a multiple of 240). Checked on loading (levels 1-14, camera inside the map); points are ordered as the level reaches them. A level whose map comes from a pack above this file's keeps none (edited after the points). Not part of the content signature: a save adds it only when the game uses checkpoints |

`content/additions.json` (layers): new pictures, scripts, kinds and level placements by name; numbers are given at load
(kinds from the first free kind number, scripts after the last used one, picture groups of four from $100). See
`docs/content-workflow.md`, "New content".

Script text: one command per line, `#` comments, numbers in hex (`$1F`) or decimal, `name:` labels. Commands and
their bytes are in `docs/rom-notes.md` (N7, "script commands"): `dir n`, `speed n`, `dir-player n`, `dir-centre n`,
`jump n s`, `jump-now n s`, `nop n`, `sway`, `move n`, `wait n`, `yield`, `restart`, `head-centre`, `turn`,
`turn-level`, `turn-level-mirrored`, `goto label`, `picture-bit0-clear`, `picture-bit0-set`, `become k`,
`attributes-set b`, `attributes-clear b`, `toughness t`, `emit p d w`, `drop dx dy k`, `vanish`, `picture p`,
`turn-level-mirrored-yield`, `turn-level-yield`, `face-set`, `face-clear`, `start-over`, `head-player`, `flee`,
`hand m n`, `shift dx dy`, `world-set f`, `world-clear f`, `aim`, `sound id`; `bytes ...` keeps bytes no run reaches.
Path text: `emit k`, `delay s`, `repeat n k`, `end`, `continue $addr`. A script holds at most 256 bytes.

## Scenes and sound (N20)
What used to be read from raw copies of the original's program. Read and written by `SceneFiles`
(`src/YoNoid.Assets/Pack/SceneFiles.cs`); the records in `src/YoNoid.Core/Content/` (`SceneContent.cs`, `SceneText.cs`,
`ScreenJobs.cs`, `SongText.cs`) say what each field means.
| Path | Content |
|---|---|
| `content/screen-jobs.txt` | writes to video memory by number: `job $0B`, then `copy $224D across source $12` (or `fill`, `down`, `mark`); `source $12 tiles ...`, `source $13 repeat 8 $24` or `source $2E memory $0730` (a row of the game's state, its count first) |
| `content/colours.json` | `palettes` (16 background and 16 sprite colours each) and `banks` (graphics-bank pairs; 255 keeps the one in use) |
| `content/messages.txt` | `message $20 at $BB93`, then one quoted line per line of the box; `<5F>` is a character by its code. At most 111 characters |
| `content/demos.txt` | `demo 1 first 1`, `right+a 32` (buttons, frames), `end $FF` |
| `content/scenes.json` | status bar start rows, text box places, closing letters, tiles of level 2's changed blocks and of the helper power-up |
| `content/contest.json` | the pizza contest: rivals, deals, card values and pictures, board cells |
| `content/minigame.json` | the hidden minigame: goals, holes, mole timings and schedules |
| `content/sound.json` | `periods` (the 12 notes' timer values in octave o2) and `songs` (the song files to load) |
| `content/sounds/sNN.txt` | one song, jingle or effect, or several that share data; NN is the lowest sound number in it |

**Addresses.** `at $...` and `classicAddress` are the original's places. The game's state keeps them and the replays
compare them, so leave them as they are.

**Song text.** First the sounds: `sound $20`, then per channel `track pulse1 notes l0` (`pulse1`, `pulse2`, `triangle`,
`noise`, `saved`; `notes` = music, `plain` = raw tones; then the label it starts at). Then the data in blocks,
`at $9000 room 99`: a block that outgrows its room is moved to free space on loading.
- Commands: `voice a b [c d]` (instrument), `tempo n` (frames per unit), `volume b`, `detune`, `mark-fe`, `call label`,
  `repeat n label` or `repeat forever label`, `end` (also returns from a call).
- Music: `o3 c x4 f# x2. rest x8`: octave (o2 low to o6 high), note, length in units (x1, x2, x4, x8, x16, x32, x48;
  a dot adds half). `unit n` and `level n` (volume) also stand before a note.
- Plain tracks: `tone a b`, `wave a b`, `noise a b` (raw channel values), `sweep b`. `bytes ...` keeps bytes nothing plays.

**MIDI.** `YoNoid.Convert -- --export-midi` writes the base pack's songs as MIDI files into `packs/generated/midi/` (N21; one way
only: the game does not read them).

**Saves.** In the base pack these files are not part of the content signature (they always come from the checked ROM,
and saves from before N20 keep loading); in a layer they are.

**Raw data left.** `classic/prg0.bin` (the sprite layouts as the original stores them) and `classic/chr.bin` (all tiles)
are read by the exact sprites and the classic picture.

## Layer packs (N4)
A layer pack sits on top of the base pack and holds only what it adds or replaces. Its manifest has `"layer": true`
(and an optional `name`); `palettes.json` and `frames.json` are optional. `PackStack` (in `YoNoid.Assets`) loads the
base and the layers in order; every lookup asks the top layer first, so a later layer wins by key:
- **Files** by path, e.g. `chr/bank03.png` (CHR sheets may be HD: a square of 128 x S pixels, S = 1-8, still indexed with
  pixel value 0-3 per tile pixel).
- **Frame images** in `frames.json` `frames`, by one of three key kinds:
  - a full frame key (`fx.17@25-3`): that picture with those CHR banks;
  - a layout id (`fx.17`): that picture with any banks (an exact key in the same layer wins over it);
  - a free name (`noid.walk.2b`: lowercase letters, digits, `.`, `-`, `_`), for images only animations use.
- Layer frame entries may add `scale` (image pixels per game pixel, 1-8; width, height and origin are in image pixels)
  and `behind` (the whole image is drawn behind the background).
- Layer images may be indexed (exactly 16 entries, pixel = slot * 4 + value: coloured by the live palette, so fades and
  flashes stay exact) or true colour RGBA (drawn as painted).
- Layouts and palettes come from the top-most pack that has them.

- **Animations** in `animations.json` (layers): per layout id, `frames` (each an `image`, any frames.json key of
  this pack or one below, and `ticks`, the logic steps it shows, 1 or more) and `end` (`loop` or `hold`). An image
  named like the animation's own key is the picture as drawn without the animation. The renderer times each object
  from the step it switched to the picture (per entity id), so the extra frames split the time the original shows
  that picture; nothing about the game's timing changes. Animations and layer frame images show with the
  "whole-frame sprites" option (decision 0002); HD CHR sheets show in both sprite modes.

The validator checks a layer against the stack below it: a frame or animation for a picture no pack below has is a
warning; an animation image no pack has is an error. Tools: `YoNoid.Convert --export-art` (a starter layer) and
`--seal` (refresh a layer's manifest after editing), see `docs/art-workflow.md`.

## Rules
- A pack never contains anything it cannot be loaded without: no absolute paths, no `..`.
- Anything the converter could not export goes to `manifest.skipped` with the reason, never silently.

## Generated colour layers (N8 step 7)
`packs/generated/colours/natural/` and `.../shaded/` are layer packs the converter makes from the base pack and the
colour tables in `src/YoNoid.Convert/Colours/` (`--colour-layer`, and with every base pack). For every picture a
table covers they hold a full-colour (RGBA) image for each of the base pack's frame keys (same file names, size and
origin; exactly the original's drawn pixels), plus the layout id for bank pairs the base does not hold. The game loads
the chosen one just above the base, under the user's layers, when the option `spritecolours` is not `original`; never committed.

## Background pictures (N10)
A layer may hold `backgrounds.json`: whole background pictures drawn instead of the tiles, so art can run across tile
edges (the smoothed art, decision 0009, or a hand-painted level).
```json
{ "levels": { "1": { "file": "backgrounds/level01.png", "bank": 3, "scale": 4,
                     "sources": { "levels/level01.json": "<sha256>", "levels/level01.tmj": "<sha256>" } } },
  "screens": { "7": [ { "file": "backgrounds/screen07-bank03.png", "bank": 3, "scale": 4, "sources": { "screens/screen07.json": "<sha256>" } } ] } }
```
- A picture is an indexed PNG with 16 entries, pixel = background palette x 4 + pattern value (value 0 is the
  background colour), coloured by the live palette like the tiles (fades and colour cycling exact). A level's picture
  is the whole map (level pixels x `scale`); a screen's is both nametable pages side by side (512 x 240 x `scale`).
- The renderer draws a band from the top-most layer's picture for that level or screen and the band's background CHR
  bank; cells the game changed while playing, rows outside the picture and bands with other banks use the tiles.
- `sources`: the files it was made from, with their SHA-256. While the top-most pack holding one of them has another
  hash (an edited level on top), the picture is not used and the validator warns.

## Generated smooth layers (N10)
`packs/generated/smooth/original/`, `natural/` and `shaded/` are layer packs the converter makes (`--smooth-layer`, and
with every base pack and colour layer; decision 0009): every frame image 4 times larger by the hard-edged xBR filter
(`scale: 4`, size and origin x4). `original/` holds every base frame (indexed) and the background pictures of every
level and screen; `natural/` and `shaded/` the colour layers' frames (full colour) and go above it. Never committed.

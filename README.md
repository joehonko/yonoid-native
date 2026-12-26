# Yo! Noid Native

A native PC remake of the NES game **Yo! Noid** (Capcom, 1990) in C# and MonoGame. It is built on a finished, faithful
port that reproduces the original byte for byte, and it keeps the original's gameplay unless a change is chosen on
purpose (and then only as an option). On top of that it adds a modern renderer, layered asset packs, level editing
and quality-of-life features.

> **This repository contains no game files.** No ROM, no graphics, no level data, no music. You need your own copy of
> the game's ROM; everything the game uses is converted from it on your own machine and never committed.

An unofficial fan project, made with AI coding agents. Code only: the code is MIT-licensed, and the game itself stays
Capcom's (see Legal).

## Status

| Part | State |
|---|---|
| Game logic | Complete: all 14 levels, the pizza contests, title, story, demo, ending and the hidden whack-a-mole minigame (item `$F0`) |
| Faithfulness | Every captured play session replays frame for frame against the original (RAM state through a typed adapter, video memory, sprite list, sound) |
| Native renderer | Draws from the game's frame view and the asset packs; pixel-exact with the original at 256x240, free beyond that |
| Asset packs | Converter writes a base pack from your ROM; layers on top replace or add art, frames, levels and enemies |
| Tests | About 770 (RomTools, Assets, Core); `dotnet test -c Release`. Without the ROM and the recorded sessions most of them skip, none fail |
| Comfort options | An easier timer, level select, Modern and Classic presets; checkpoints in beta (N13, N16) |

Milestones N0-N23 are done (N12 and N14 were dropped); what each release adds is in `docs/release-notes.md`; the full history and every decision is in `docs/roadmap.md` and `docs/decisions/`.

**Left out on purpose:** code the original has but never runs in practice (an unused stun state, an unused game mode,
an item no level places, and a demo ending through the fade transition that no demo can reach). Each is documented in
`docs/rom-notes.md`; if one were ever reached, the port stops with a clear "not ported" message instead of guessing.

## Features

All options are off (or set to the original's behaviour) by default. Those that change the gameplay are marked, are
fixed per run and are recorded in save files. The options menu (Esc, or Y on a pad) has two shortcuts at the top:
**MODERN** turns on the proven extras (widescreen picture, no flicker, clean stereo sound, Natural sprite colours) and nothing marked beta;
**RESET TO CLASSIC** puts the picture, sound and gameplay back to the original's (your controls, overall volume and window stay).

- **Picture:** any scale (1-8x), fill-window scaling, TV-shaped pixels (8:7), widescreen picture up to 64 px of level
  on each side (it also fills the starts and ends of levels and shows enemies still to come where they will appear), *Space above* (32 px more picture over the level, to see Noid when he is up there), *Sprite colours* Natural or
  Shaded (hand-made colour tables for every character of all 14 levels), sprite flicker removal, whole-frame sprites, hit-box overlay (F9)
- **Sound:** separate music and effects volumes; the original console sound, or *Clean*: the same voices band-limited, with fuller bass, in stereo; the songs as MIDI files (`--export-midi`, from the source code)
- **Gameplay (changes the original):** *Timer* slow or off; *Lives* 3, 5, 9 or infinite; level select for the levels you have reached
- **Play:** save states (3 slots, kept on disk), rewind (hold Backspace, last 10 seconds), Xbox-style gamepad,
  rebindable keys and buttons, options menu (Esc), display-locked pacing on 60/120 Hz screens
- **Content:** levels edit in [Tiled](https://www.mapeditor.org/) (blocks and enemy placement); layer packs can add
  new enemy kinds, scripts and pictures by name (sample: `packs/samples/new-enemy`)

### Beta features
Playable, but still being checked and tuned; they are marked BETA in the menu and may change.
- **Wide gameplay** (changes the original): enemies appear and act in the widescreen side areas. It still needs a full
  play-through of every level.
- **Checkpoints** (changes the original): a lost life restarts at the last restart point passed, instead of the
  level's start.

## Download and play

Ready-made builds are on the repository's **Releases** page (no .NET install needed). They contain no game data:

- **Windows:** `YoNoid-Native-win-x64.zip`. Unzip it, put your ROM (`.nes`) in the folder and start `YoNoid.Game.exe`.
  Windows may warn about an unknown program: choose "More info", then "Run anyway".
- **Linux and Steam Deck:** `YoNoid-Native-x86_64.AppImage`. Put your ROM next to it, make it executable and start it.
  For the Steam Deck see [`docs/steam-deck.md`](docs/steam-deck.md).

On first run the game finds the ROM, checks it and builds its pictures and data once (about 20 seconds, shown on
screen), then starts; later runs need no ROM. If no ROM is found, the window lists the folders it looks in. More in the
`PLAY.txt` inside each download.

## Building from source

### Requirements
- Windows or Linux, [.NET 10 SDK](https://dotnet.microsoft.com/)
- Your own ROM of *Yo! Noid (USA)*. The game accepts only the version it was verified against, recognised by the SHA-1
  of its data, with any 16-byte header or none; other regions, revisions and patched ROMs are refused:

  | Hash of | CRC32 | SHA-1 |
  |---|---|---|
  | The `.nes` file with its usual 16-byte header (262,160 bytes, NES 2.0, MMC1) | `AC488A7A` | `58b861ed6f3a6b242ea156d28d0088a0c4ba0fd9` |
  | The ROM without the header (as listed by No-Intro-style databases) | `50D141FC` | `c62ee99255721ab3112db7abf1b7353dbea706ca` |

### Build and play
1. Build the game's pictures and data from your ROM, once (about 20 seconds; it is checked, and nothing is left
   behind if it fails):
   ```bash
   dotnet run -c Release --project src/YoNoid.Convert -- --setup --rom "path/to/Yo! Noid (USA).nes"
   ```
   It goes to `%AppData%\YoNoid\pack` (`~/.config/YoNoid/pack` on Linux); `--pack-dir <folder>` puts it elsewhere
   (other files in that folder are left alone).
2. Play:
   ```bash
   dotnet run -c Release --project src/YoNoid.Game -- --play
   ```
   Useful options: `--level N`, `--wide-gameplay`, `--sprite-colours natural|shaded`, `--sound clean`,
   `--pack-dir <folder>`. The game reads only the pack, never the ROM. After updating the game, it tells you when the
   pack must be built again (step 1).

### For development
Put your ROM at `Mesen/Yo! Noid (USA).nes` (the `Mesen/` folder is git-ignored; research tools and recorded sessions
live there too) and run `dotnet run -c Release --project src/YoNoid.Convert`: it writes `packs/generated/` with
preview pictures, which the game uses when there is no pack in your user folder. Enable the safety hook once with
`git config core.hooksPath tools/git-hooks`. Tests: `dotnet test -c Release` (tests that need the ROM or the recorded
sessions skip without them).

### Keys
| Key | Action |
|---|---|
| Esc / pad Y | Options menu (Quit is an entry there) |
| Ctrl+1/2/3, Ctrl+S, Ctrl+L | Pick a save slot, save, load |
| Backspace / left trigger (hold) | Rewind |
| F1 | Widescreen picture |
| F6 | Native / classic picture |
| F7 | Whole-frame sprites |
| F8 | Picture scale |
| F9 | Hit boxes |
| F10 | Reload packs |
| F12 | TV pixels 8:7 |

The game controls (move, jump, yo-yo, Start, Select) can be rebound in the menu or in `%APPDATA%\YoNoid\controls.txt`.

## How it works

```
your ROM ──> YoNoid.Convert ──> packs/generated/base/   (pictures, Tiled level maps, palettes, game content)
                                packs/generated/colours/   (generated sprite colour layers)
                                art/<name>/   (your own layers, optional)
                                       │
                                       ▼
YoNoid.Core (game logic, deterministic, no graphics) ──> frame view ──> YoNoid.Render ──> YoNoid.Game (window)
```

- **Logic first, picture second.** Each logic step (about 60.1 Hz) produces a *frame view*: scene, camera, level
  layer, entities (stable id, kind, picture, position), HUD values and screen effects. The renderer draws only from
  that and the packs, so new art can never change how the game plays: hit boxes and timings come from the logic.
- **Packs are layered.** The base pack is the original, converted. Layers on top replace pictures (at any scale), add
  animation frames, change levels or add new content; later layers win.
- **Faithfulness is tested, not assumed.** Play sessions recorded in the emulator (inputs plus state per frame) are
  replayed through the port and compared every frame.

## Project layout

| Folder | Contents |
|---|---|
| `src/YoNoid.Core` | Game logic: levels, objects, player, game flow, sound engine; frame view; save states and rewind. No ROM access |
| `src/YoNoid.Render` | Native renderer, window layout, pacing, options and the menu model (framework-free) |
| `src/YoNoid.Game` | MonoGame window, input, audio output, options menu |
| `src/YoNoid.Assets` | Pack format, loading, validation, layering, PNG codec, content files |
| `src/YoNoid.Convert` | ROM to packs: base pack, colour tables, previews, art and level export tools |
| `src/YoNoid.RomTools` | ROM reading and decoding (only this and the converter know about the ROM) |
| `tests/` | Replay tests against the emulator captures, renderer and pack tests |
| `tools/mesen/` | Lua scripts for the [Mesen](https://www.mesen.ca/) emulator: recording captures, logging, starting on a level |
| `tools/samples/` | Small one-file C# tools (sprite survey, checkpoint survey, sample enemy) |
| `tools/git-hooks/` | Pre-commit hook that blocks ROMs, generated data, large binaries and pasted disassembly |
| `packs/samples/` | Committed sample layers made of original content |
| `docs/` | Roadmap, milestone plans, decision records, notes on the original (`rom-notes.md`), guides |

## Guides

- `docs/roadmap.md`: milestones and every deliberate gameplay change
- `docs/art-workflow.md`: export pictures, redraw them at any scale, load them as a layer
- `docs/content-workflow.md`: edit levels and enemy placement in Tiled, add new content
- `docs/pack-format.md`: the pack format
- `docs/steam-deck.md`: installing and playing on the Steam Deck
- `docs/release-notes.md`: what each release adds
- `docs/rom-notes.md`: what is known about the original, each fact marked Verified or Hypothesis

## What is not in this repository

- The ROM, or anything extracted or generated from it (`packs/generated/`, previews, captures, emulator state)
- A disassembly of the original. The game logic is a reimplementation in C#; notes on the original are written in
  our own words
- Hand-made art (`art/`, kept separately)

The `.gitignore` and the pre-commit hook enforce this.

## Known limits

- Built and played on Windows. The Linux AppImage (also meant for the Steam Deck, guide in `docs/steam-deck.md`) was
  played on a PC running Ubuntu from a USB stick (first run, keyboard, pad, sound); a real Steam Deck was not tried yet.
- Checked with a keyboard and an Xbox-style pad on Windows and Linux; other pads were not tried.
- Only the USA version of the game is supported.

## Credits

- Built with AI coding agents ([Claude Code](https://claude.com/claude-code)); every change was checked by the replay
  tests and looked at in play.
- Libraries, tools and research sources, with their licences: `THIRD-PARTY-NOTICES.md` (MonoGame, SDL, OpenAL Soft,
  NVorbis, xUnit; Mesen and Tiled as tools; The Cutting Room Floor, Data Crystal, NesCartDB).

## Legal

Yo! Noid is © 1990 Capcom; the Noid character is a trademark of Domino's Pizza. This is an unofficial fan project, not
affiliated with or endorsed by either. No game files are included or distributed; you need a legally obtained copy of
the game.

The code in this repository is released under the [MIT License](LICENSE). The licence covers this project's own code
and documentation only; it grants no rights to Yo! Noid or to anything converted from your ROM.

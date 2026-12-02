# Third-party notices

Yo! Noid Native is an unofficial fan project. Its own code is under the MIT License (`LICENSE`). This file lists what
it is not the author of.

## The original game
*Yo! Noid* (NES, 1990) is © Capcom. The Noid character is a trademark of Domino's Pizza. This project is not affiliated
with or endorsed by either. **No part of the game is included or distributed here:** no ROM, graphics, levels, music or
text. The game's pictures and data are converted from the player's own copy of the ROM on the player's machine, on first
run. If a rights holder asks for a change or removal, it will be made.

## Libraries shipped with the game
| Library | Licence | Source |
|---|---|---|
| MonoGame.Framework.DesktopGL 3.8.5.1 (window, input, audio) | Microsoft Public License (Ms-PL) | https://github.com/MonoGame/MonoGame |
| SDL 2.32 (in MonoGame.Library.SDL) | zlib licence, © 1997-2025 Sam Lantinga | https://github.com/libsdl-org/SDL |
| OpenAL Soft 1.24 (in MonoGame.Library.OpenAL; sound output) | GNU LGPL 2.0 or later; parts under BSD 3-Clause (© 2015 Archontis Politis, © 2019 Anis A. Hireche, © 2019 Christopher Robinson) | https://github.com/kcat/openal-soft |
| NVorbis 0.10.4 (a MonoGame dependency) | MIT, © 2020 Andrew Ward | https://github.com/NVorbis/NVorbis |

OpenAL Soft is loaded as a separate shared library (`openal.dll`, `libopenal.so`), so it can be replaced by another
build of it; its source is at the link above.

## Libraries used only to build and test
| Library | Licence |
|---|---|
| xUnit 2.9.3, xunit.runner.visualstudio 3.1.4 | Apache License 2.0 |
| Xunit.SkippableFact 1.5.23 | Microsoft Public License (Ms-PL) |
| Microsoft.NET.Test.Sdk 17.14.1 | MIT |
| coverlet.collector 6.0.4 | MIT |
| .NET 10 SDK and runtime (the release is self-contained) | MIT |

## Algorithms and tools
- **xBR** pixel-art scaling, by Hyllian: the *Smooth art* option uses this project's own reimplementation of the
  algorithm (`src/YoNoid.Convert/Smoothing/`). **Scale2x/EPX** (Andrea Mazzoleni; Eric Johnston) appears in the
  comparison samples.
- **[Mesen](https://www.mesen.ca/)** (GPL-3.0) was used for research and to record the play sessions the tests replay.
  It is not included; the Lua scripts in `tools/mesen/` are this project's own.
- **[Tiled](https://www.mapeditor.org/)**: the level editor the exported maps are made for. Not included.

## Research sources
[The Cutting Room Floor](https://tcrf.net/Yo!_Noid), [Data Crystal](https://datacrystal.tcrf.net/wiki/Yo!_Noid) and
NesCartDB, for facts about the game and its cartridge. Everything else was found by this project in the emulator and is
described in its own words in `docs/rom-notes.md`.

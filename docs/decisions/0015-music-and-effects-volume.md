# 0015: Separate volumes for music and effects

**Status:** Accepted (2026-12-08, N21).

## Context
The engine plays songs and effects on the same four voices: an effect takes a voice from the song and gives it back.
The console's mix is not linear, so music and effects cannot be drawn as two sounds and added.

## Decision
1. **Options `musicvolume` and `effectsvolume`** (0-100 in tens, 100 by default; menu Sound page MUSIC and EFFECTS),
   under the window's overall volume. RESET TO CLASSIC puts them back to 100, MODERN leaves them alone.
2. **The volume goes to the voice, by its owner:** after each step `VoiceVolumes` reads which sound number holds each
   voice; from `$20` on it is a song or jingle, below it an effect. The triangle always follows the music: no effect is
   heard on it, and it rests at a level above zero, where a change of owner would click.
3. **Original:** at 100% both, `Apu.Render` as ever (pinned). Otherwise its overload scales the voices' levels before
   the console's mix formula and filters. **Clean:** `CleanMixer.Gain`; a change is a band-limited step.
4. **Sound only:** the volumes belong to the window. The engine, the logic, save states and rewind do not know them.

## Consequences
- With the effects turned down, the melody has short gaps where an effect holds its voice, as the original does.
- An effect a layer adds on the triangle would follow the music volume.
- Own tracks (a layer replacing a song by name) were left out of N21 by the user's choice.

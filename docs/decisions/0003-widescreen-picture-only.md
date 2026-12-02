# 0003: Widescreen shows more picture, not more game

**Status:** Accepted (2026-10-11, user decision in the N5 plan)

## Context
The original's objects live in screen space: an 8-bit screen X plus off-screen flags. An object spawns when an 8 px
scroll step crosses its 32 px level column, about 13 px past the right screen edge (flags `$41`) or 4-11 px past the
left one (`$C1`); it waits there (its script and motion run, but it has no contact box, gets no player reaction and is
not drawn) and is removed 64 px past the edge (`ObjectMotion`, `ObjectSpawning`). Collision reads the streamed
nametable ring, which holds the level from 96 px left of the camera to 352 px right of it. Moving the spawn and removal
edges outward would need object positions in level coordinates: that is the N6 logic refactor.

## Decision
1. **Picture-only widescreen now.** The logic is untouched: same spawning, same 256 px play window, same timing. The
   picture adds up to **64 px of level on each side** (at most 384 x 240), the distance at which the logic still has
   objects.
2. **Objects in the side areas are drawn** (waiting objects at their true position), and the side areas are **shaded**,
   darker toward the outer edge, so the pop-in about 13 px into the right side area is softened and the real play
   window stays clear.
3. Widescreen draws sprites as whole frames (decision 0002, option 1): the original's pieces are cut at the old screen
   edge, which would show as objects sliced at the border between play window and side area.
4. Scenes that are not a scrolling level (title, story, map, the contest) and the status bar are drawn centred with
   black sides. Outside the level map the side areas show the palette's background colour.
5. The side width follows the window's shape (fit), from 0 to 64 px per side; the option is off by default.

## Consequences
- Not a gameplay change: positions, timing, spawning and hit boxes are the original's.
- Visible differences from the original in widescreen: objects can be seen while waiting off the old screen (they
  appear ~13 px into the right side area and vanish 64 px out); a waiting-left object can overlap the left edge of the
  play window for a few pixels before it becomes active.
- **Open, after N6:** real widescreen (spawning and removal further out, objects active in the side areas). That is a
  gameplay change and needs its own decision.

## Follow-up (2026-10-11, user look)
- Level 1's water strip below the play area repeats its 256 columns into the side areas (user request); the status bar
  stays 256 wide with black sides.
- Enemies appearing about 13 px into the right side area: left as is until real widescreen after N6 (user decision).
- 2026-10-31 (user look during N11): the repeated water strip stops where the level map does; left of a level's start
  (and past its end) the side area is the background colour, as the level band above it. Chosen from the user's
  suggestions over starting the camera further right (that would change the game).

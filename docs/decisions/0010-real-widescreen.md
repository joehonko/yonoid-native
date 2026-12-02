# 0010: Real widescreen, a gameplay option

**Status:** Accepted (2026-10-31, user decisions in the N11 plan).

## Context
Decision 0003 made widescreen picture-only: up to 64 px of level a side are drawn, the game stays the original's
256 px game, enemies appear about 13 px into the right side area and the sides are shaded. It left real widescreen
open until the logic had level positions (N6). N11 makes the side areas real play space as a separate option, the
first departure from the original's rules besides the display lock (0005).

The N11 survey (`docs/rom-notes.md`, "N11") found that the original already keeps objects alive in a band beside the
screen: an object waiting right or left (flags `$41` / `$C1`) runs its script, moves, animates, probes the ground and
comes back in when it crosses the screen edge. Only the **edges** limit the band: objects appear 13 px past the right
edge (4 px past the left) and are removed 64 px out. Contact boxes exist only inside the 256 px screen, the player
never leaves it (the camera follows him with a dead zone at screen X 43-77) and a yo-yo thrown past the edge is
flagged off screen, so nothing needs a contact box beside the screen.

## Decision
1. **Option `widegameplay=off|on`, off by default** (`options.txt`, menu Game page, `--wide-gameplay`). With it off the
   game is the original, byte for byte (all replay tests). It is separate from the picture option `widescreen`.
2. **A fixed width: 64 px a side**, a 384 px play window (about 16:9 with TV pixels). The gameplay never depends on the
   window's shape: while the option is on the picture always shows the full 64 px a side (letterboxed if the window
   is narrower), without the side shading of decision 0003; the status bar and the scene screens stay centred.
3. **Edges moved outward, inside the original's object representation** (horizontal levels only; the vertical parts
   and level 13 are unchanged):
   - the spawner reads the trigger column **64 px (two 32 px level columns) further out** on each side; an object
     appears 13 px past the wide right edge (screen byte `$4D`, waiting right) or 4 px past the wide left edge (`$BC`,
     waiting left), at the same level position the original would give it, 64 px of scrolling earlier;
   - when a level (or a horizontal part) starts, the objects of the two columns between the original's spawning edge
     and the wide one appear at once, so nothing is skipped;
   - an object that finds all 9 enemy slots taken at the wide edge gets one more try when the original's edge reaches
     its column (at the original's spawn position), so the wider band never loses an object the original would create
     (found in level 14 by the N11 walk tests);
   - path emitters that send objects in from a screen side place them 64 px further out (`$50` / `$B0` instead of
     `$10` / `$F0`);
   - waiting objects are removed **96 px** out (`$60`) instead of 64: the limit of the nametable ring the ground probes
     read (it holds the level from 96 px left to 352 px right of the camera). A probe that would fall outside the ring
     is not queued (the object keeps its last tile).
4. **True-position aiming** (user choice): with the option on, objects turn and aim using their real screen position
   (level position minus the camera), not the original's quirk of reading the flags byte as a position
   (rom-notes N6). Covers: turn toward the player or the centre, aim at the player, head away from him, face him.
5. **A path emitter waiting beside the screen no longer stops the object loop** (with the option on): the original
   leaves the whole loop for that frame, which with the wider band would freeze the objects in later slots for 64 px
   of scrolling. Only the emitter itself waits.
6. **Switching starts a new game** (user choice): the menu shows "CHANGES THE ORIGINAL GAMEPLAY" and asks to confirm;
   a run never mixes both rules.
7. **Save states and rewind** (decision 0008 extended): the rule is part of the running game; a save file records it,
   and a save made with the other rule is refused like one made with other content. Rewind copies it with the game.

## What stays the original's
Contact (player, yo-yo, stomps) only inside the 256 px screen; the camera, its dead zone and locks; the 9 enemy slots
(a wider band keeps more objects alive; see the second try in 3); timing; content; the title's demo (its recorded
inputs are for the original's game, so it always plays by the original's rules).

## Consequences
- Enemies are seen walking in from beyond the picture's edge instead of popping in; they act 64 px of scrolling
  earlier than in the original, so a few encounters can play differently (an enemy is already further along its path).
- The classic picture (F6) and the frame-view checks still work, but replays recorded with the option on are not
  comparable with the original.
- Recorded in the roadmap's "Gameplay changes".

## Follow-up (2026-10-31, user play-through)
- Level 9's last part had no objects (a bound by page number refused its columns, which start at 64): fixed, the
  bound is the camera's room to move; columns the catch-up could not place go to the original's edge.
- The water strip of level 1 no longer runs beside the black area left of the level's start (decision 0003 follow-up).
- Area changes (levels 6 and 9): the horizontal and vertical parts are separate maps and the climb cannot be left
  backwards, so the side areas change at once. User choice: they fade from the old part's picture over 30 steps
  (about half a second; `NativeRenderer.SideFadeSteps`), with widescreen and wide gameplay alike. Picture only. Not
  chosen: keeping the horizontal stage beside the climb (needs the maps' join), allowing backtracking (a large
  gameplay change).

## Follow-up (N16 step 6, 2026-12-01): moving platforms keep the original's edge
The user found (play 2026-11-22) that level 2's moving icicles appeared 64 px early with wide gameplay and reached the
gap near camera 2250 out of step, almost too far to jump. Platforms move on their own clock from the moment they appear,
so appearing earlier shifts their whole movement. Now harmless kinds that can be stood on (toughness 0, not
`NotStandable`) are left to the original's spawn edge (`ObjectSpawning.KeepsOriginalEdge`, through the same second-try
list as a column that found no free slot): they appear at the original's step and place, and only what attacks uses the
wider band. `WideGameplayTests` now checks, in all 14 levels, that the platform spawns of the wide game and the original
are the same (step, column, place); without the change four levels fail it. Wide gameplay stays BETA until the user's
full play-through.

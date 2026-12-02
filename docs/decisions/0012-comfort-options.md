# 0012: Comfort options (checkpoints, easier timer, level select) and the menu redesign

**Status:** Accepted (2026-11-22, N13; the user's picks in the planning session of 2026-11-21 and their play checks of
2026-11-22).

## Context
The user wants the game kinder to play without losing the original (N13). Picks: checkpoints as "halfway points", an
easier timer (one option: original, slow or off), a level select among the levels reached, and a menu that explains its
options, groups the technical ones and has a page for every rules change. Dropped: more or infinite lives; Noid drawn
fully at the top (already solved by cut sprites and whole-frame sprites).

The original has a mid-level checkpoint of its own, but no level uses it (`CheckpointPages` is `$FF` for levels 1-14,
rom-notes N13); a lost life always goes back through the map to the level's start.

## Decision
1. **Every comfort rule is off by default and fixed per run** (`GameRules(WideGameplay, Checkpoints, Timer)`), recorded in
   save files (version 3; a save with other rules is refused) and chosen on the menu's GAMEPLAY page, where changes wait
   (marked `*`) until APPLY: NEW GAME starts a new game with them. With every rule off the game is the original's:
   every replay and picture test stays byte for byte.
2. **Easier timer** (`timer=original|slow|off`, `--timer X`): SLOW counts a second every 128 steps instead of 64 (twice
   the time), OFF never counts (no time-out, no warning sound). The original's own counter runs as before.
3. **Checkpoints are snapshots** (`checkpoints=on|off`, `--checkpoints`). New data, not the original's:
   `content/checkpoints.json` (26 restart points, near 1/3 and 2/3 of each level; one in level 11, one in level 9 at
   the start of its second stretch, two in level 13 as whole pages; the converter's `Comfort/CheckpointTable.cs`).
   - A point is passed as soon as the camera reaches it (camera X up to it; in level 13 camera Y down to it); the
     furthest passed is kept.
   - At the first safe moment after a new point (Noid on the ground, except in the floating levels 8 and 14, not
     blinking or knocked back, nothing harmful within 48 px) the whole run is copied (`GameRun.Checkpoint`). The copy
     never changes: rewind shares it, save files keep it.
   - A lost life with lives left runs the original's way back (fade-out, the "get ready" map) and then, instead of
     setting the level up again, goes back to the copy and fades it in like a level start: the level exactly as it was
     there (map strip, objects, moving platforms, the magic held then), with the lives and score of now, the level's
     full time and a 2 s blink (nothing hurts; it counts down like a hit's, without the hit's darker colours).
   - Toasts CHECKPOINT and BACK TO CHECKPOINT. Without a copy yet (no point passed safely) the level starts from its
     beginning, as the original. Game over and level clear drop the copy.
   - *Why snapshots:* the first design rebuilt the level at the point (its own set-up, ended at the point). Play checks
     found it missed the spawn rows of the vertical level, the blink flag, walking enemies near the landing spot, moving
     platforms and the strip of map the game keeps beside the screen (junk tiles and ground to fall through in
     widescreen). The user chose saves-like checkpoints instead (2026-11-22); the rebuild code is gone and the level
     set-up is the original's again.
4. **Level select is no rule:** the furthest level played on this PC is kept in `%APPDATA%\YoNoid\progress.txt`
   (`GameProgress`; not with `--classic`); GAMEPLAY page START AT LEVEL offers 1 to it and APPLY starts a new game
   there (the title, then that level, as `--level`; save files already record the start level).
5. **Menu:** pages PICTURE (with the STYLE preset: ORIGINAL or MODERN = widescreen, Shaded sprite colours, smooth art,
   no flicker and clean stereo sound; CUSTOM otherwise), SOUND, CONTROLS, GAMEPLAY, SAVES and ADVANCED (native/classic
   picture, whole-frame sprites, overscan, cut sprites, display lock); every entry has a one-line plain explanation.
   The STYLE never touches the rules.

## Consequences
- A save made after a checkpoint holds two copies of the game (about twice the size); a save from another build loads
  by replaying its inputs, which makes the copy again.
- A copy is taken while playing, so a return puts Noid back into a moment of real play (enemies moving as they were);
  the 2 s blink covers the first moments.
- The points' landing spots (`dropX`, `dropY`) from the survey stay in the data unused.
- Not done: more lives, an easier difficulty, checkpoints placed by the player.

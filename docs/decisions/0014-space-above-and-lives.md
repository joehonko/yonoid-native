# 0014: Space above the level, and a lives rule

**Status:** Accepted (2026-12-06, N18; the user's picks from `docs/milestones/n18-survey.md`).

## Context
Noid can stand or jump so high that his head, or all of him, is above the picture's first line. Whole-frame sprites
already draw what is inside the picture, so showing the rest needs more picture. The user also wanted a lives option.

## Decision
1. **Space above** (`spaceabove=on|off`, off by default, picture only): the native picture gets 32 game lines above
   the original's 240. The game, its camera and its hit boxes are unchanged. Sprites are drawn as whole frames while it
   is on, as in widescreen. Objects above the screen are drawn there, including Noid with flags `$81`, which the
   original never draws. The classic picture has no strip.
   - Vertical parts show the real map above the camera (blocks the game changed there show as they were at first).
     Horizontal levels have no map above line 0: their top row of tiles continues upwards. A plain background colour was
     tried too and left a black bar over the blue skies. Other screens leave the strip black.
   - While a level fades in, Noid stays hidden at the top as in the original: levels 8 and 14 have no tiles for the
     picture he waits with.
   - 32 lines show Noid whole up to where his feet are about 14 px below the original's top edge (he is 46 px tall with
     his ears). Higher up the tips of his ears, then his head, are cut. 48 lines would drop a 1080p window to 3x.
2. **Lives** (`lives=original|5|9|infinite`, a rule of `GameRules`, chosen on the Gameplay page and applied with a new
   game): 5 and 9 are tries, so the status bar starts at 4 or 8; a continue starts with the same number. INFINITE does
   not count a lost life: the level (or checkpoint) restarts as usual and the number on the status bar stays. Extra
   lives work as in the original. The title's demo is not affected by INFINITE.
3. Save files are version 4 and record the lives rule. Older files read as the original's lives.

## Consequences
- With both off every replay and picture test stays byte for byte.
- With the strip the window shows 267 lines instead of 235 (272 with overscan). At 1080p whole multiples stay at 4x.

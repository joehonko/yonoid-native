# N18 survey: comfort options (2026-12-06)

N13 built the easier timer, checkpoints and level select. It dropped more lives, an easier mode and Noid at the top.
This is what was looked at again, and what the user picked.

## What the original does
- **Lives:** 2 in reserve at the start (ROM `$D9B4`), so 3 tries. Every loss (falls, water, enemies, a lost contest or
  minigame) goes through `GameFlow.LoseLife`. An extra life comes when the score's thousands digit reaches 2, 4, 6, 8
  and 0, and from the 1-up item (`$FA`). After game over the title offers 3 continues, with a fresh reserve.
- **Noid at the top:** the sprite list hides every piece that starts above line 0, so he disappears from the head down.
  CUT SPRITES and whole-frame sprites already draw everything inside the picture; the rest of him lies above line 0.
  In horizontal levels, once his feet pass line 0 (object flags `$81`) he is not drawn at all.

## Candidates
| Candidate | Changes the game | Cost | Picked |
| --- | --- | --- | --- |
| Space above the level (32 px strip) | No, picture only | Medium | **Yes** |
| Lives: 3, 5, 9 or infinite | Yes | Small | **Yes** |
| Lives topped up at each level | Yes | Small | No |
| Extra hit (one enemy hit per life survived) | Yes, much easier | Medium | No |
| Restart level from the menu | Player tool | Small | No |
| Slower game speed (90, 75, 50%) | Pace only; the music slows too | Medium | No |
| Unlimited continues | Yes | Small | No |

Listed in the N18 proposal but not offered: easier yo-yo, jump assist, level skip, path hints, danger cues. Rewind, save
states and level select already cover most of what they would give.

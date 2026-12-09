# 0016: The wide picture moves where the camera does not

**Status:** Accepted (2026-12-08, N23; the user's picks from the survey sheets in `docs/milestones/n23.md`).

## Context
Widescreen (0003, 0010) showed the original's 256 px screen in the middle with up to 64 px a side. The survey found two
cases where that wastes the width: level 7, which scrolls by itself while Noid drifts to either side, and the start and
end of every horizontal level, where one side showed nothing. Everywhere else the camera keeps Noid at x 42-81.

## Decision
1. **Picture only.** The wide picture looks up to the margin (64 px) left or right of the original screen, so the original's
   256 columns always stay in the picture. Camera, spawning, contact and hit boxes are unchanged, with WIDE GAMEPLAY too.
   No scrolling rule was changed.
2. **Level 7 looks ahead by the whole margin.** The picture's left edge is the original screen's, the edge that pushes Noid
   and crushes him against walls. Tried first (user pick): moving half way towards Noid. In play it was worse: he was
   crushed in mid-picture by nothing visible, and the level scrolled unevenly.
3. **Level starts and ends: fill.** The picture stops at the map's edge; it follows from the camera alone.
4. **Part of widescreen**, no switch of its own.
5. The map, the space above, level 1's water, all objects and the hit-box overlay move together. The status bar and the
   other screens stay centred. The side shade starts at the original screen's edges.
6. A new place (level, area change, loaded state, restart) takes its shift at once. While a life is lost or a level fades
   out the picture stays where it was (the original clears its camera flags there).

7. **Objects are drawn before the game creates them** (user play: enemies popped up in most levels). The picture shows
   what the spawner will create over the next 160 px on the right, standing still at its starting place
   (`ObjectSystem.ListAhead`, read only); the real object takes over there at the game's own moment. With WIDE GAMEPLAY
   this covers the platforms N16 left to the original's edge (level 2's icicles stay in step), full object slots
   (level 14) and the 6-14 px of an enemy that showed at once at the wide edge.

## Consequences
- With WIDE GAMEPLAY off, enemies in the right side area stand still until the original's edge reaches them.
- Objects are still removed 64 px (96 px) left of the original screen, which shows only at a level's end, and when
  walking back left they appear at the original's left edge (the wide one with WIDE GAMEPLAY).
- What other objects drop or throw appears in mid-picture, as in the original.
- Blocks the game changed are known up to 88 px beside the screen; further out the level map is shown as it was.
- Not shifted: vertical parts (no level beside them), level 9's last part (its map is not in the pack) and the end of level
  9's first part (the climb that follows is centred, so the picture would jump).

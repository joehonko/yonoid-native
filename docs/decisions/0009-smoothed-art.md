# 0009: Smoothed art by a hard-edged xBR filter, backgrounds smoothed as whole pictures

**Status:** Accepted (2026-10-24, user choice from the N10 sample sheets).

## Context
N10 makes new art automatically (user choice 2026-10-23): a pixel-art filter turns the original's blocky outlines
into smooth ones at 4x, the same way for every picture. The sample sheets (`-- --smooth-sample`, N10 step 1) showed
four candidates (Scale4x, MMPX, xBR hard, xBR soft) on Noid, three level 1 characters and a piece of level 1, in the
three sprite colour looks, and each level piece smoothed tile by tile and as one picture.

## Decision
1. **Filter: xBR at 4x without blending** (`SmoothFilter.XbrHard` in `src/YoNoid.Convert/Smoothing/Smoothers.cs`).
   Each new pixel takes the colour that covers most of it, so no new colours appear: pictures in palette shades stay
   indexed and fades, flashes and colour cycling stay exact (decision 0002 does not need its approximation here).
   Full-colour sprites (Natural, Shaded) stay full colour with only their own colours.
2. **Sprites:** every frame image of the base pack (Original) or of the colour layer (Natural, Shaded) is smoothed
   alone, with transparent all round; size and origin x4, so every picture stays exactly where it was.
3. **Backgrounds are smoothed as whole pictures**, not tile by tile (the tile-by-tile sample broke lines at tile
   joins): one picture per level and per fixed screen, each with the CHR bank it is drawn with. The renderer draws a
   band from that picture when its bank matches; cells the game changes while playing (crumbling blocks, typed
   digits) and other banks come from the CHR sheets, smoothed tile by tile, as do the parts of a screen drawn with
   another bank. A level picture is only used while the level map it was made from is the one in play (an edited
   level from a layer falls back to the tile sheets until the smooth layer is remade).
4. **No gameplay change.** Pictures only: logic, positions and hit boxes are untouched; the option `smoothart`
   (off by default) needs whole-frame sprites and a picture scale of at least 4.

## Consequences
- Outlines move by up to half an original pixel where a diagonal is smoothed; a character can look a hair off the
  ground or a wall at a smoothed corner. Hit boxes are unaffected.
- A 4x layer is 16 times the pixels: memory and load time are measured in N10 step 4.
- Hand-drawn layers still win over the smooth layer (they load above it).

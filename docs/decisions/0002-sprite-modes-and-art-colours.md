# 0002: Sprite drawing modes and colours of new art

**Status:** Accepted (2026-10-11, user decisions in the N4 plan)

## Context
N3 draws sprites exactly like the original: the sprite list, 8x16 pieces, at most 8 per line (the flicker), pieces
hidden at the screen edges, overlapping objects' pieces interleaved. That exactness cannot carry redrawn sprite art
(an HD image is not made of 8x16 pieces) or extra animation frames. And the original colours everything through
4-colour palettes that the game changes at run time (fades, the player's flashes, colour cycling), which new art may
or may not want to follow.

## Decision
1. **Two sprite modes.** The default stays the exact original (pieces, flicker). The option **whole-frame sprites**
   (F7, `wholeframesprites=on`) draws each object as one picture at its true position, in the original's drawing
   order (first on top), with no limit per line and no hiding at the edges (the picture clips). Pack art and pack
   animations only show in this mode. HD **tile** sheets (background and sprite pieces) work in both modes.
2. **Art colours: both kinds, palette art preferred.**
   - *Palette art*: indexed PNG with 16 entries, pixel = slot x 4 + value; coloured by the live palette, so fades,
     flashes and colour cycling stay exact.
   - *Full-colour art*: RGBA PNG, drawn as painted; it follows its slot's colours by comparison (per channel, the live
     colours over the screen palette's normal ones): a fade darkens it, the player's flashes tint it. An approximation.
3. Neither choice changes gameplay: positions, timing and hit boxes come from the logic only.

## Consequences
- Whole-frame mode differs from the original in two visible ways (recorded in `docs/milestones/n4.md`): pieces at the
  screen edges show (clipped) instead of disappearing, and where objects overlap one is wholly in front.
- Full-colour art cannot reproduce palette effects exactly; artists who want them use palette art.

# 0001: Goals of the native project

**Status:** Accepted (2026-10-10, user decision). Point 2 ("personal use only") replaced by decision 0013 (publication, 2026-12-01).

## Context
The classic port (`the classic port`, finished 2026-10-10) is native code with no CPU emulation, but its presentation and state keep the NES's shape: a PPU model that draws 8x8 tiles and 8x16 sprite pieces from 4-colour palettes, and logic whose state mirrors the original's RAM so that replays compare byte for byte. That made it exact and public-safe, but it limits extended work: new graphics could only replace existing tiles and sprite pieces one for one (as another port's override folder does for its sprites and tiles), and new animation frames, new characters or new content would need special override machinery on top of the NES model.

## Decision
Start a **separate project**, `<repo>/`, with its own git history, imported from the classic port's final state:
1. **Separate objectives:** the classic port stays frozen as the exact, public-safe reference; this project aims at a native remake with free art and content.
2. **Personal use only.** Not published or distributed. The classic port's rule "nothing derived from the ROM in the repo" is relaxed here, but generated assets still stay out of git for practical reasons (they are regenerated from the ROM; large binaries make the history heavy).
3. **Entity-based presentation:** the logic describes *what* is on screen (entities, level, HUD, effects); a native renderer decides *how* to draw it.
4. **Asset packs:** a converter makes a base pack from the user's ROM; packs layer, so redrawn art and new content are ordinary packs, not overrides.
5. **Gameplay parity first:** the original's gameplay is kept and checked against the classic port's captures until it is deliberately changed. Changes to gameplay are recorded decisions.

## Consequences
- The classic replay tests keep guarding the logic while the presentation is replaced (N1-N5); from the logic refactor (N6) they compare through an adapter.
- Art workflow: export the base pack, edit or redraw frames at any resolution, add frames, layer the result as a pack.
- Widescreen changes gameplay (objects spawn when their column scrolls into view), so it needs its own decision (N5).
- Two codebases share history only up to the import; fixes to the original's behaviour found here are not back-ported unless the user asks.

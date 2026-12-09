# 0006: Typed game state behind a classic adapter

**Status:** Accepted (2026-10-11, user decision in the N6 plan)

## Context
The logic in `YoNoid.Core` was ported routine by routine and keeps the original's RAM shape: one byte per address, the
object table as 16 parallel columns, positions as 8-bit screen bytes plus side flags, and objects shifted on every
scroll step. Replays compare those bytes with the captures. Real widescreen (decision 0003) and data-driven content
(N7) need entities with positions in the level and named states instead.

## Decision
1. **Typed state, same behaviour.** The play state (objects, player, camera and scrolling, world and status) moves to
   typed state: entities, positions in level pixels, explicit object states, and named modes. A refactor step never
   changes behaviour; every replay stays byte for byte after every step.
2. **Classic adapter.** One adapter in the tests maps every compared RAM address to the typed state, both ways (load a
   capture's RAM into the state, read the state back as RAM bytes). It is the only place where RAM addresses are code.
   A round-trip test checks it on every frame of every capture.
3. **8-bit behaviour is kept.** Where the original wraps around or compares bytes, the typed code wraps explicitly (the
   value stays a byte, or a named helper does the wrap). A value becomes a plain number only where it is shown never to
   wrap.
4. **Quirks stay, but are named.** Where the original's code confuses two states, the typed logic rebuilds the
   original's byte in one named helper and tests that byte. Each such quirk is listed in `docs/rom-notes.md` and is a
   candidate for a later deliberate fix (an option and an entry in the roadmap's gameplay changes).
5. **Unknown bytes stay unknown.** Bytes whose purpose is not known keep their name and a "classic" marker. They are
   not given invented meanings.
6. **Scope: play first.** The title, story, map, contest and ending keep their `SceneRam` view for now (a later step).

## Consequences
- The replay tests read the game through the adapter. A wrong mapping shows up in the round-trip test, not as a
  gameplay difference.
- Spawn and removal edges become named distances in level coordinates, so real widescreen can later move them as one
  recorded gameplay change.
- Some code reads less like the original's routines. Its doc comments keep the original's addresses for reference.

## Follow-up (2026-12-08, N19)
Point 6 is closed: the title, story, contest, minigame and ending use typed state too (`SceneState`), and `SceneRam` is
gone. Bytes that the original uses for both a scene and the level are two fields with an explicit hand-over
(`GameFlow.HandOver`); the adapter reads such an address from whichever owns it at that moment. The few without a clean
start and end stay one field (point 4). List in `docs/rom-notes.md`, "N19".

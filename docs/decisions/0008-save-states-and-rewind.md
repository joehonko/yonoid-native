# 0008: Save states and rewind are player tools

**Status:** Accepted (2026-10-18, user choice in the N8 plan: save states with slots kept on disk, and rewind).

## Context
The original has no saving (passwords only for the continue menu, not ported). The user asked for save states that
survive restarting the game, and for rewind (N8 step 4). Part A of N8 made the whole running game one object
(`GameRun`) and a verified deep copy of it (`StateCopy`, about 1.5 ms, 100 KiB). The game must keep playing like the
original: nothing in the logic may know about saving.

## Decision
1. **Tools, not rules.** Save states and rewind act on the whole running game from outside, like a console emulator's.
   The game's rules, timings and data are unchanged; a game that never loads plays exactly as before. They are not
   options of the gameplay but player tools; no replay or capture changes.
2. **What a save holds** (`%APPDATA%\YoNoid\saves\slotN.sav`, slots 1-3): the whole `GameRun`, written by a reflection
   serializer that walks the state like `StateCopy` (`StateSerializer`), with a **fingerprint** of the code's field
   layout; the **input log** (buttons of every step from power-on, run-length coded, a few KiB an hour) and the start
   (test level, contest); the **content signature** of the packs it was made with; time, step count and place.
   The content and classic data are never written: references into them are named by their place in a fixed walk.
3. **Loading.** Same content and same fingerprint: the state is read back (equal to an in-memory copy, tested on all 14
   levels). Same content, other fingerprint (the code changed since): the input log is replayed headless on a new game
   from power-on (same content and start give the same game; measured about 1,500 steps a second, on a background task,
   with a toast showing the percentage).
   Other content (a pack edited or added since): the save is **refused** with a message, since neither the state nor
   the inputs mean the same game there. A damaged file is refused too.
4. **After a load** the sound continues from the loaded state but the queued sound is dropped and fades in quietly
   (no click from the jump), and the pack animations restart their timers (they are picture state, not game state).
5. **Keys:** Ctrl+S save, Ctrl+L load, Ctrl+1/2/3 pick the slot (plain 1-4 still size the window, plain L still
   switches the display lock). The options menu (N8 step 6, Game page: slot, save, load) reaches the same actions, also from the pad (Y opens the menu).
6. **Rewind** (step 4) uses the same copy in memory, and cuts the input log back to the step it returns to, so a save
   after rewinding still replays. Hold Backspace (pad: left trigger; rebindable) to run back through the last 10 s,
   every frame shown and silent; release to play on. A copy every 8 steps (recycled into the objects of dropped
   copies), the steps between re-run with the logged buttons; about 20 MiB for 10 s. Options `rewind=on|off` and
   `rewindmemory` (MiB, default 64).

## Consequences
- A code update can make old saves slower to load (a replay) but not wrong; a save made with other content cannot be
  loaded at all (expected while editing levels: save again after F10).
- New state in `GameRun` that the walk cannot write (threads, file handles, objects shared with something other than
  the content) fails the save tests, as it fails the copy tests.
- Loading a save takes the player out of the original's flow of time, which is the point; nothing in the logic marks
  a loaded game, and the high score and lives are whatever the state holds.

## Follow-up 2026-12-24 (v1.2)
- The state reader takes only the game's own types, plain collections of them and delegates to the game's own methods
  (`StateSerializer.IsStateType`); a state naming anything else is not read, and the input log is replayed. New state of
  another type must be added there (the save tests fail when a state has to be replayed).
- Save version 5 ends with a SHA-256 of the file: it finds damage, it does not prove who made the file. Versions 1-4 still
  load; older builds do not read version 5.

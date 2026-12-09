# 0007: Game content comes from packs

**Status:** Accepted (2026-10-17, user decisions in the N7 plan)

## Context
After N6 the play state is typed, but the logic still reads its content from the ROM at the original's addresses:
- object kinds: 12 one-byte tables of 190 entries;
- object scripts and paths: bytecode, found by pointer tables;
- level descriptors, block maps, triggers and object lists;
- per-level tables in the fixed bank;
- starting objects and player tables;
- music, screen jobs and the scenes.

Several values in the state are ROM addresses (the map pointer, block tables, trigger table, object lists, path
pointers). About 30 kind, script and picture numbers are tested in C#, and about 50 branches test the level number.
So content cannot be edited or added without touching code, and the game needs the ROM file at run time.

## Decision
1. **Content model in Core.** `YoNoid.Core.Content` holds plain records with no framework and no ROM: kinds, scripts,
   paths, levels, game tables, player tables and common pictures.
   - The converter builds it from the ROM (`RomContent`).
   - `YoNoid.Assets` reads and writes it as pack files.
   - Layers replace entries by key or add new ones by name.
2. **Classic numbers stay identities.**
   - Kinds `$00-$BD`, scripts `$00-$FF`, pictures `$00-$FF` and paths keep their numbers.
   - New content is named (`enemy.hopper`) and gets ids from `$100` up, in a fixed load order.
   - The object columns `Kind`, `Script` and `Frame` become `int`; the classic adapter projects their low byte.
3. **Behaviour that C# gives to particular numbers becomes data.**
   - Per-kind flags, per-script flags and named common pictures replace those numbers, and carry the classic values.
   - A new kind can then use any of these behaviours.
4. **State holds handles, not addresses.**
   - Map offsets, block tables, list ids, and path id with an offset replace the ROM pointers.
   - The content keeps the original addresses in a `classic` block, read only by the test adapter to project the RAM
     bytes.
   - **Amended in step 5:** the positions stay addresses, but inside the content's byte windows (each window has a
     base address), so every pointer computation stays the original's. A new screen or path picks its own base.
   - The bytes the original streams from beyond a level's map edges are kept as margins, so the original's video
     memory stays exact.
5. **Level rules.**
   - Each level names the classic level whose special code it uses (`rules`; the originals use their own number).
   - Play code tests the rules level, not the progress number.
   - A new level borrows a classic level's behaviour until that behaviour is data too.
6. **Readable scripts.**
   - Scripts and paths are text: one command per line, with labels for jumps.
   - The assembler and disassembler round-trip every original script to identical bytes.
7. **New pictures.** Pictures from `$100` up are named pack images in aligned groups of four. Bits 0-1 keep their
   meaning (animation phase, facing). They are drawn as whole frames in both sprite modes, because the piece mode has
   no layout for them.
8. **Packs only at run time.**
   - Data not yet converted to readable content goes into the generated pack as raw `classic/` files: music and sound,
     screen jobs, text, palettes table, scenes, contest, sprite layouts, CHR.
   - One `ClassicData` provider serves those files.
   - Core no longer references `YoNoid.RomTools`, and only the converter opens the ROM.

## Amendment (step 9, 2026-10-17)
- **Kinds and scripts stay bytes.** New kinds take the free kind numbers ($BE-$FF, 66), and new scripts the free
  script numbers (after the last used one, up to $FE). The original's formats store both in bytes (level object
  lists, script arguments), so wider ids would need new formats. That is a later decision, when content needs more.
- **Pictures are wider.** `GameObject.Frame` is an int, and new pictures are $100 and up, in groups of four named in
  `content/additions.json`. A script's `picture p` sets the picture inside the object's page.
- **New pictures show with "whole-frame sprites" (F7)**, like all pack art (decision 0002). The exact piece mode has
  no pieces for them and leaves them out.

## Consequences
- **No gameplay change.**
  - The original content is the base pack, and every capture still replays byte for byte through `ClassicState`, with
    the content loaded from the generated pack.
  - New content appears only when a layer adds it.
- **The original's format limits stay.** They hold for original-format data and are checked by the validator: one
  trigger per 32 px column, 255 list entries, Y in 8 px steps, scripts up to 256 bytes, two path slots, nine enemy
  slots. Lifting a limit is a later decision.
- **Raw `classic/` files are ROM-derived.** They stay in the generated pack, which is never committed. Turning them into
  readable data (music, scenes) is later work.
- **New pictures show as whole frames even in the exact piece mode.** That is a visible difference only where new
  content is on screen.

## Follow-up (N20, 2026-12-08)
Music and sound, screen jobs, texts, palettes, demos, contest and minigame are now readable files in `content/`
(`docs/pack-format.md`, "Scenes and sound"). `classic/` keeps only the sprite layouts (`prg0.bin`) and the tiles
(`chr.bin`). The new files count in the content signature only when a layer brings them, so saves from before N20 load.

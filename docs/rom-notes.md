# ROM notes (native project)

New facts about the original found here. The classic port's verified notes are in `classic/rom-notes.md`. Mark each entry Verified (checked against captures or code) or Hypothesis.

## N1 (2026-10-10)

- **Verified: no object-level flip.** The sprite builder gets the attribute flip bit only from the ROM layout. Object flags contribute attribute bit 5 (behind the background) from flags bit 2 (`(flags << 2 & 0x10) << 1`). Facing is part of the picture number (`FaceByDirection` sets picture bit 1 for pictures $20 and up). Flags bits 4-5 only change the clipping rules at the top and bottom. Checked by rebuilding the sprite list from the frame view on 75,000+ frames of 8 captures.
- **Verified: HUD digits.** Digit tiles are $30-$39 (top row) and $40-$49 (bottom row). Lives are two digits at $04B1-$04B2. The score is five digits at $04DA-$04DE (thousands at $04DB). The level timer is three digits at $07D1-$07D3. Across the 8 captures every play frame (mode 2.7) decodes; the score never falls and the timer never rises within a level.
- **Verified: object ids.** The object table has no id of its own. Slots 0-6 are fixed roles; for slots 7-15 the pair (kind `$0670+slot`, level-list entry `$0660+slot`) identifies an enemy while it lives.
- **Hypothesis: item vs enemy.** Slots 7-15 hold both; no flag separating them was found. The frame view only exposes the kind.

## N2 (2026-10-10)

- **Verified: sprite layout format.** A layout is a count byte, then per piece a vertical offset byte (bit 0 = reuse the previous attribute, bits 1-6 the offset halved, bit 7 = negative), the tile, the attribute (omitted when reused) and a signed horizontal offset. Offset byte $80 jumps to a shared sub-list (a pointer follows; the byte index keeps counting inside it) and $81 returns; neither counts as a piece. Attribute bits: 0-1 palette slot, 5 behind the background, 6 flip X, 7 flip Y; bits 2-4 are never set in a real layout. Checked on 413 captured layouts against the sprite list builder at 90 positions each.
- **Verified: where layout pointers go wrong.** 118 of the 124 fixed pictures and 44-104 of the 128 entries per set decode; the rest point into other data (count bytes of 68, 163, 255 ...). Pictures $7C-$7F are never drawn.
- **Verified: 8x16 sprite tile banks.** Even tiles come from the sprite CHR bank, odd tiles from the background CHR bank, so a picture's pixels depend on the pair in force.
- **Verified: CHR banks per screen.** A screen descriptor's CHR byte indexes a table of (sprite bank, background bank) pairs; no screen leaves a bank "unchanged". Level 1 25/3, level 2 29/7, level 3 26/1, level 4 23/1, level 5 28/0, level 6 31/2, level 7 31/0, level 8 22/3, level 9 25/6, level 10 27/4, level 11 24/5, level 12 24/5, level 13 21/8, level 14 22/8 (decimal). The contest sets its sprite bank afterwards from a per-level row (two tables in the fixed bank); level clear sets the background bank to 9, the ending to $0A.
- **Verified: screen descriptor layout** (offsets from the descriptor): 0 map pointer, 2 block colours, 4 block graphics, 6 and 8 column trigger tables (normal and second list), 10 and 12 object lists, 14 nametable, 15-17 solid tile range, 18 layout byte (bit 7 vertical, bit 6 camera mode 1), 19-23 scroll set-up (column, step, page limit, start page, start fine), 24 CHR byte, 25 split line, 26 palette number (bit 7 fade in; $77 and $66 = chosen at run time: screens 2 and 4), 27 starting objects, 28 music.
- **Verified: horizontal map geometry.** The set-up starts the camera at -360 px (page $FE, fine $98), so the descriptor's map pointer lies 12 columns (84 bytes) before the first real column. Width = (last page + 1) x 8 columns, except level 7 where the block colour table directly follows the map and ends it at 136 columns (the page limit says 144). The block colour table is followed by the block graphics table, so the block count is the distance between them. Trigger table pointer is one byte early; object list entries are 2 bytes (place byte, kind); the world position from the place byte is 2 x (place with its two low bits cleared) + 8.
- **Verified: the vertical level (13).** 8 block columns, row-major, 96 block rows = 12 pages of 8 rows. The set-up pointer is the top of page 10 (start page), so the map begins 640 bytes before it. The picture shows 240 px of each 256 px page: nametable row j shows map tile row 32 x page + j (rows 30 and 31 of a page are never shown), and the rows that wrapped to the bottom while scrolling up show the next page's rows. Where the wrap line cuts through an attribute quadrant the original shows one of the two map rows' colours.
- **Verified: palettes.** 36 screen palettes at the bank 6 table at $AA53, each pointing at a length byte ($20) and 32 colours. The player's three sprite colours in slot 1: normal $20 $16 $0F, speed flicker $24 $37 $20, blink after a hit $20 $27 $06.
- **Verified: captures.** Levels 11, 12, 14 and 15 are in the capture set too. While the original is busy setting a screen up (RAM $0064 not 0) the objects left in RAM are not drawn.

## N5 (2026-10-11)

- **Verified: waiting beside the screen.** An object with flags `$41` lies at screen X + 256 (spawned about 13 px past the right edge, removed at X >= $40), `$C1` at X - 256 (spawned 4-11 px past the left edge, removed at X < $C0); it comes back on screen (flags `|3`) when its X byte wraps. Its script and motion keep running. Checked on level 1 and level 8 captures: across 56 crossings between waiting and on screen the true position never jumps by more than 16 px (`WaitingObjectTests`).
- **Verified: the flag bits are ambiguous.** A stunned object blinks by toggling flags bit 1 (`Stunned`), which gives the same flags as waiting (`$43` blinks to `$41`). The frame view leaves stunned objects out of the waiting list.
- **Withdrawn (N6): objects can move by script while waiting.** In level 13 an object of kind $AE waited below the screen (`$11`, Y byte 58) and was shown the next frame 144 px higher (frame 3469 of `level13.csv`), so a waiting object's position does not always continue on screen. **N6 correction:** frame 3469 of `level13.csv` is a save-state load (a `v` row): the frame before it belongs to another timeline, so this was no evidence. Whether a script moves waiting objects is unknown.

## N6 (2026-10-11)

- **Verified: the object flags byte is two sides and a drawn bit.** Bit 0 = slot in use, bit 1 = drawn, bits 7-6 = horizontal side (`01` waiting right, `11` waiting left), bits 5-4 = vertical side (`01` waiting below, `11` waiting above), bit 2 = behind the background. The sides combine: enemies show `00 03 11 31 41 51 C1 D1 F1` over 20 play captures. The player shows `01` while blinking and `$81` when level 1's sway pushes him off the top. The yo-yo shows `F0` and `FF` too.
- **Verified: stunned objects never happen.** The stun counter (`$0352+slot`) is 0 on every captured frame. Its only setter (bank 1, after the yo-yo hit code: the length comes from a 4-entry table indexed by `$00AA`, keeping the old counter's low bit) has no caller (no xref, and the code before it ends with a jump). So the N5 entry "the flag bits are ambiguous" describes unreachable code: in the shipped game a blinking stunned object never meets the waiting tests.
- **Verified: the objects' scroll origin.** The sum of the scroll shifts given to the objects equals camera X on every play frame, level 7's auto-scroll included (it shifts all slots), except at area changes (level 9). Vertically it equals the scroll in level 13 (world flags bit 3 there shifts the objects 1 px with each 1 px of scroll). Level 1's sway moves the scroll and the objects through its own code. Magic `$20` (Tremor) moves the scroll 1 px up and down without moving the objects.
- **Verified (code, quirk): aiming uses the flags byte as a position.** When an object turns toward the screen's centre or toward the player and its flags have bit 6 set (waiting beside the screen), the original compares flags XOR `$80` instead of its X: an object waiting right counts as X >= `$80` (it heads left), one waiting left as X = `$41`-`$7F` (vs the centre: heads right; vs the player: depends on the player's X). Kept as is (`ObjectScripts.TowardCentre/TowardPlayer`); a candidate for a deliberate fix with real widescreen.
- **Verified: objects keep their level position while the camera scrolls.** With the objects' origin moved by every scroll shift and by level 1's sway, it equals the camera (X = page x 256 + fine X; Y = vertical page x 240 + fine Y, scroll values `$F0-$FF` counting as -16 to -1) at the end of every play frame of levels 1, 2, 4, 7, 9 and 13. The exceptions: level 9's area change (the camera jumps; the set-up places the objects) and the Tremor magic's 1 px shake (`ObjectOriginTests`).

## N7 (2026-10-17)

- **Verified (code): script commands.** A command's top three bits pick its group; `n` is the low five bits. The
  argument bytes follow the command.

  | Command | Bytes | Effect |
  |---|---|---|
  | `$00+n` | 1 | direction n (24 directions: 0 down, 6 left, 12 up, 18 right) |
  | `$20+n` | 1 | speed n |
  | `$60+n` | 1 | direction n, mirrored (24 - n) unless the player is to the left; 24 - n = 0 aims at the player |
  | `$80+n` | 1 | the same, mirrored by the screen centre |
  | `$A0+n s` | 2 | jump of strength n, start speed s; while falling it waits (the command runs again next frame) |
  | `$AF` | 1 | restart level 1's sway; yields |
  | `$C0-$DF` | 1 | no effect |
  | `$E0+n s` | 2 | jump without waiting |
  | `$40 n` | 2 | move n px, then go on; yields |
  | `$41 n` | 2 | wait n frames; yields |
  | `$42` | 1 | yield |
  | `$43` | 1 | restart at 0; yields |
  | `$44` | 1 | head for the screen centre |
  | `$45` | 1 | turn round |
  | `$46` | 1 | one turn step toward level flight |
  | `$47` | 1 | one turn step, mirrored |
  | `$48 r` | 2 | go to (position of r) + r; yields |
  | `$49` | 1 | clear picture bit 0 |
  | `$4A` | 1 | set picture bit 0 |
  | `$4B k` | 2 | become kind k (its toughness and animation; the animation byte is not masked here) |
  | `$4C b` | 2 | set attribute bits |
  | `$4D b` | 2 | clear attribute bits |
  | `$4E t` | 2 | toughness t |
  | `$4F p d w` | 4 | become an emitter of path p (delay d, place w); yields |
  | `$50 dx dy k` | 4 | drop kind k at an offset (`k = $FF`: the kind's drop; `dx = $77`: a random X) |
  | `$51` | 1 | disappear |
  | `$52 p` | 2 | picture p |
  | `$53` | 1 | turn step (mirrored); yields |
  | `$54` | 1 | turn step; yields |
  | `$55` | 1 | set picture bit 1 (facing) |
  | `$56` | 1 | clear picture bit 1 |
  | `$57` | 1 | restart the kind's start script; ends |
  | `$58` | 1 | head for the player |
  | `$59` | 1 | show, head diagonally up away from the player |
  | `$5A m n` | 3 | the first shown object running script m gets script n |
  | `$5B dx dy` | 3 | move by dx, dy |
  | `$5C f` | 2 | set world flags (only while shown) |
  | `$5D f` | 2 | clear world flags |
  | `$5E` | 1 | aim at the player (the 16-entry table at bank 1 `$B03B`) |
  | `$5F id` | 2 | sound |

- **Verified (code): path commands.** The pointer starts one byte before the path and moves on before each read.

  | Byte | Meaning |
  |---|---|
  | below `$FC` | the kind to emit |
  | `$FF s` | delay s |
  | `$FE n k` | emit k, n times |
  | `$FD` | end (frees the path slot) |
  | `$FC lo hi` | continue at address hi:lo |

  A slot counts as free when its pointer's low byte is 0.
- **Verified (ROM scan): scripts in use.**
  - **Reachable scripts:** 140, counted from the kind tables (start, defeat, nearby bits 0-5, and the blocked script
    when the Y distance is `$FE`/`$FF`), the scripts the C# tests by number, and the `$5A` arguments.
  - **Range:** the highest is `$8F`.
  - **Length:** the longest reachable span is 145 bytes, and no position passes 255.
  - **Shared tails:** 36 scripts run on into the next one's bytes. Positions are relative to the script's start, so a
    copy per script behaves the same.
  - **Kinds:** 189 of the 190 kinds have a start script.
- **Verified (ROM scan): paths in use.** Only path 0 is used (6 bytes; pointer `$A1B8`). It has no `$FC` jump, and its
  pointer never has a low byte of 0 while it runs, so the "free" test is never fooled in the shipped game.
- **Verified (ROM): the second trigger table and object list are the same as the first.** The descriptor words 6 and 8
  are equal for all 14 levels, and so are words 10 and 12. The flag `$0706` that selects them has no store; the only
  write is an `ASL` in bank 2 at `$867D`. **Hypothesis:** it is always 0 in play.
- **Verified (ROM + code): checkpoints are never taken.** The checkpoint page table at `$E381` is indexed by the level
  number itself, not the level minus 1, and holds `$FF` for levels 1-14 (index 0 holds `$05`). The camera page never
  reaches `$FF`. The descriptor bytes `$1D-$21` that the checkpoint would read are the first bytes of the next data in
  the bank (for level 5 they equal level 6's map pointer).
- **Hypothesis: the kind table gap is unused.** Between the "nearby" table (`$9EB3`) and its X distances (`$A011`) lie
  160 bytes (`$9F71-$A010`). No absolute reader was found (xref on several addresses in the range).
- **Verified (ROM): per-level fixed tables.**
  - Timer starts (`$D874`, one byte per level, the top two digits of the clock): 90 to 180 seconds per level, read into
    `content/game.json` (`timers`) by the converter.
  - Map positions: `$D882` for X, `$D890` for Y.
  - Level 15's entries exist (timer `$48`) but are never used, because level 15 starts the ending.
- **Verified (replay + content check): objects in column 7 never appear.** Every horizontal level starts play with
  the right spawning edge at column 8: all 13 were measured by starting each level, and the edge reads the trigger of
  column 7 at 8 because the trigger table pointer is one byte early. So a column's object is created when the edge
  moves on to column + 1. Columns 0-7 are on screen at the start and the camera never scrolls back past it.
  - The original's lists still hold objects in column 7: level 6 (kind `$4B`), level 8 (`$05`), level 10 (`$05`) and
    level 11 (`$A0`).
  - No object exists when these levels start. The replays of levels 8, 10 and 11 from the map screen match the
    original's RAM on every frame, so the original does not create them either.
  - These entries are dead data.

## After N10: item $F0 (the hidden minigame of levels 2, 6, 7 and 9)
- **Verified (user play, 2026-10-24):** touching item `$F0` (kind `$02`) in level 2 stops the port: "Mode 3's
  sub-modes for item $F0 are not ported yet" (`GameFlow.LevelClear`; `ObjectContacts.PickUp` sets mode 3, sub-mode 0).
  The game freezes on purpose (the window and menu still run). No capture has ever reached this sequence.
- **What it is (user, 2026-10-25):** a whack-a-mole minigame hidden in four levels: the ice rink (2), the boat (6),
  the circus (7) and the haunted house (9). Winning it clears the level (the tally, then the next level). The game
  is the same everywhere; the pictures change per level.
- **Where (Verified, captures):** kind `$02` (item type `$F0`) exists in levels 2, 6, 7 and 9. The captures spawn
  it: `level6.csv` frame 5799, `level7.csv` frame 3402, `level9.csv` frame 6796 (slot 15), none of
  them touched. Level 9's item is in the part of the level the Tiled export does not show (`LevelMaps` exports
  one map per level; level 9's other part is reached by its area change), so `level09.tmj` lacks it.
- **The variant `$00DC` (Verified, code + capture):** mode 3 sub-mode 1 ends by setting `$00DC` from a per-level
  table (bank 5 `$AB34`, by `$00A9`): levels 1-3 → 1, 4-6 → 2, 7-8 → 4, 9-13 → 3, 14 → 0. So level 2 = 1, 6 = 2,
  9 = 3, 7 = 4 (level 2 capture: 1). The goal `$00B0` comes from `$E2BB` by `$00DC`: 12, 15, 20, 18 hits.
- **Mode 3 below `$F0` (code read; sub-modes seen in `level2-minigame.csv`):** bank 5 entry 1 (`$A8C5`) with a
  table of 19 handlers at `$A8D2` (sub-mode 4 is in the fixed bank: screen 4).
  | Sub | What it does |
  |---|---|
  | 0 | the sprite colours `$0180-$018F` saved to `$01A0` |
  | 1 | a timed sequence on the frame counter `$6F` (175 frames in the capture): split-line and colour changes, a sound, a text, objects placed; at the end `$00DC` is set |
  | 2 | a text/rows sequence, then sub-mode 3 |
  | 3 | to the transition (mode 5) with next mode 3, sub-mode 4 |
  | 4 | screen 4 set up (fixed bank) |
  | 5 | `$00E1 = $FF`. First pass (`$00DC` bit 7 clear): world flags `$00D3 = 2`, a per-variant intro (`$AB75` by `$00DC`: three sprites, pictures `$B2-$BB`, move in, a palette row; counter `$8E` every other frame), then mode 5 → 3.06. Second pass (after the game): the player hidden (`$0601 = 0`), three figures from the row at `$ABEB` with the variant's pictures (`$ABF7`), then mode 5 sub-mode 2 (a fade of the background colours only, `$00D4 = $FF`) → 3.0D (won) or 3.10 (`$00D3 = $FE`, lost). The first pass ends the same way into 3.06 |
  | 6, 9, B, D, 10 | text 1, 2, 3, 4, 5 (bank 5 `$BEC1`, fixed-bank job `$3E`) |
  | 7, A, C, E, 11 | wait for the text to end (`$00AB = 0`), then the A button |
  | 8, F | `$AE54` (shared with the contest's end): won pass → mode 5 → 3.F0 (the usual tally); first pass → `$0320 = 1`, mode 5 → mode 1 |
  | 12 | `$AE74` (shared with the contest's loss): `$0320 = 1`, mode 6 sub-mode 2, sound 6 (a life lost, the level again) |
- **Mode 1 with `$0320 = 1` (code read):** `$DBB5` → `$F3FE`: `$F351` saves the level's state (level, positions,
  scroll, map pointer, object table `$0600-$063F` to `$0680-$06BF`, ...) to `$0350-$03BF`, then mode 4. (`$0320 =
  $FF` goes to `$F40A`, not reached here.) The port's `NewGame` throws on `$0320 != 0` today.
- **Mode 4, the minigame (code read; capture frames 8196-9870):** fixed bank `$E25B`, sub-modes 0-3. 0: `$E416`,
  `$00E1 = $80`, `$04EA-$04FE` cleared, 6 timer/score digits from `$E268` to `$0356`, `$00D3 = 2`, screen 2 set up.
  1: `$D0`, `$90`, `$91`, `$C8` cleared, the status rows, goal `$B0` and `$0611` by `$00DC`. 2: split on, then as 3.
  3 (and 2): the status sound request, then bank 5 entry 0 (`$97E3`): six routines per frame: `$9833` the clock
  (a schedule for the moles picked at the start from `$9591` by `$00DC` and frame counter bits 0-1: four per variant;
  timer digits `$0357/$0358` −1 every 64 frames; at 00 sub-mode 3), `$98A3` the schedule (entries (time, slot
  picture, kind) start moles in slots 7-15), `$991B` the moles' animation (tables `$978E/$97B7/$97CB/$97D7`),
  `$99DD` the hammer (slot 0: the D-pad moves it 2 px, 4 with A held; B swings it, `$00A6`), `$9BE7` hits and
  score `$D0`, `$9DC9`. When sub-mode 3 is reached the next call ends it: mode 3, `$00D3 = $FF` if `$D0 >= $B0`
  else `$FE`, `$00DC` bit 7 set, status digits reset. The only "random" input is the frame counter at the start.
- **Screen 2's set-up with world flags 2 (fixed bank `$EC8F`, code read):** not a level restart (the old guess):
  the minigame's screen 2 holds four backgrounds of `$38` bytes (8 columns × 7 blocks) one after the other; the
  set-up moves the map pointer `$0084` on by `$38` per variant and takes the feet bounds `$0094/$0096` from `$EB53`
  by `$00DC`. Other world flags below `$FE` are cleared there. Screen 4 and screen 2 use palettes `$77`/`$66`,
  chosen by `$00DC` (the converter skips them today).
- **Verified (replay, N10b steps 4-5):** `level2-minigame.csv` replays end to end (10,795 frames from level 2's
  map screen: the minigame sequence, the game, the tally, level 3's start): RAM, video memory and sprite lists equal.
  What the replay showed beyond the code reading:
  - The hit loop (`$9BE7`) calls the sound request inside the loop; the bank-switching helper returns with X = 6, so
    after a strike with a sound the loop stops and the fade routine that follows (`$9DC9`) runs on slot 5 (the hit
    effect) instead of 6.
  - The free-slot search (`$F1C8`) compares each used slot's `$0660` with `$0013`, which here is where the sprite
    builder stopped in the previous frame (4 + 4 per piece; bank 0). A mole whose schedule index equals it is skipped.
  - The hammer's probes use the normal probe queue (slots 0 and 1, `$0400/$0410`; `$00A1` = slot + 1 after one).
  - The schedule pointer lives in `$0074/$0075`, the screen descriptor's pointer, which the next set-up overwrites.
- **Lost (Verified, `level2-minigame-lost.csv`):** `$00D3 = $FE` → text 5 → mode 6 sub-mode 2 (a life lost;
  `LoseLife` with world flags `$FE` sets the page to `$F0`), mode 5, then the level's map screen: the level starts
  over from its beginning (page 0, world flags back to the level's own).
- **Variants (Verified, captures of 2026-10-30):** level 6 = variant 2 (goal 15), level 7 = 4 (goal 18), level 9 = 3
  (goal 20) each replay end to end (intro, game, result, tally, the next level's map screen) with the same code as
  level 2: `level6-minigame.csv`, `level7-minigame.csv`, `level9-minigame.csv`; the lost path `level2-minigame-lost.csv`.
- **Item `$F2` (kind `$03`):** in no exported Tiled map, and no capture ever creates an object of that type (all
  level captures scanned; the parts of levels 6 and 9 behind their area changes are covered by `level6.csv` and
  `level9.csv`, which play through them). Stays unported.

## N11 (2026-10-31): the band beside the screen (survey for real widescreen, decision 0010)

- **Verified (code): waiting objects are alive.** An object waiting beside the screen (flags `$41` right, `$C1` left) goes through the whole per-frame update of slots 7-15 (`ObjectUpdate.UpdateObjects`): its script runs, it moves along its heading, jumps and falls, animates, follows its partner and queues a ground probe. It is not drawn and has no contact box (`BuildBoxes` builds boxes only for objects in use with no waiting side). It does not react to the player coming near (`ReactToPlayer` needs it visible), and script commands `$1A` (re-script a visible object) and `$1C` (set world flags) act only on objects shown on screen. Moving across the screen edge brings it back (`ReappearFromSide`).
- **Verified (code): a waiting object's screen byte counts one screen further out**, and its probes go to the other nametable (flags bit 6 flips the nametable bit), which lands at the right place of the 512 px ring. The column streamer keeps the ring filled from 96 px left to 352 px right of the camera (`ColumnStreamer.AheadRight/BehindLeft`), so probes up to 96 px past either edge read the level; beyond, the ring holds a column from 512 px away. In the original nothing probes there: waiting objects are removed 64 px out (`WaitingRange`) and an ahead probe adds at most the half width.
- **Verified (code): the spawner reads one level column (32 px) at each edge**, `World.RightColumn` / `World.LeftColumn` (byte, with `ColumnHigh` bits 7 / 6 as the ninth bit) in the trigger table; the entry's low two Y bits pick which of the column's four 8 px scroll steps creates it. Objects appear 13 px past the right edge (`$0D` minus the fine scroll) or 4 px past the left (`$FC` minus the fine scroll). A level start (and a checkpoint) scrolls the camera in with spawning off (camera mode bit `NoSpawning`), so no object is created during the scroll-in; the counters start 4 columns before the descriptor's column (`GameFlow` level set-up). The area changes of levels 6 and 9 set the counters directly (`PlayerLogic.AreaChangeToHorizontal/ToVertical`).
- **Verified (code): vertical parts** (level 13, the vertical parts of levels 6 and 9) spawn at the bottom or top row (`SpawnRowY`); horizontal scrolling there does not spawn past column `$FC`. Widescreen adds nothing above or below, so these parts are unaffected.
- **Verified (code): path emitters** (script `$FF`) send objects in from a screen side 16 px out (`$10` waiting right / `$F0` waiting left, `EmitAlongPath`). An emitter that waits for a screen position while it is not fully shown makes the original leave the whole object loop for that frame (`FollowPath` returns false), so later slots are not updated until it scrolls in.
- **Verified (code): what reads a screen position as a byte.** Turning toward the player or the centre (`TowardPlayer/TowardCentre`, the flags-as-position quirk of N6), aiming (`Aim`), command `$19` (head away from the player), facing the player (`Animate`, attribute bit 4), dropping an object (command `$50`: not across a screen edge), the near and facing tests (only for visible objects). Everything else uses the object's own byte arithmetic, which the band already supports.
- **Verified (code): the yo-yo stays inside the screen.** Its X is the player's plus or minus its distance; past an edge it is flagged `$F0` (`Yoyo.AddChecked/SubtractChecked`).
- **Hypothesis: slots.** A band 64 px wider on each side keeps more objects alive at once; when the 9 enemy slots are full a column's object is not created (`FindSlotFor` returns 0) until its column crosses the edge again. The N11 walk tests count how often that happens.
- **Deliberate fix (wide gameplay only, decision 0010): true-position aiming.** With the option on, turning toward the player or the centre, aiming at the player, command `$19` and facing the player (attribute bit 4) use the object's screen position counted from the camera (a waiting object one screen further out), not the flags byte of the N6 quirk nor the bare screen byte. With the option off the original's code runs unchanged.

## N13 (2026-11-21): level starts and restarts (survey for checkpoints)
- **Verified (code): the original's checkpoint is a second level start, never used.** `LoseLife` remembers it once the camera page reached the level's page in `$E381` (`$FF` = none for levels 1-14; rom-notes N7), and `SetUpScreen` then reads the five bytes after the descriptor: a map pointer, a spawn column, a page limit and starting objects. The camera still starts at page `$FE`, fine `$98` and scrolls in 45 steps of 8 px to X 0, so the restart is the level start of a map that begins further in (the map pointer moved), not a camera placed in the level. Only the horizontal branch reads it. A native checkpoint therefore sets the camera at its real level position instead (the frame view and the packs draw the level by its real position).
- **Verified (captures, all level captures): Noid's spot at a level start.** On the first play frame (2.7) he is at screen x 48, y 7-8 (x 26 in levels 10 and 11), with the camera at 0 (level 13: camera Y 2640, x 48, y 128-168), and falls onto the ground below. Dying always goes back through the map screen to this start.
- **Verified (captures): the level parts.** Levels 1-8, 10-12 and 14 are one horizontal stretch each (level 6's area-change table is never used in play: `level6.csv` stays horizontal through the end); level 13 is one vertical climb from camera Y 2640 to 0; level 9 is a horizontal stretch (8 pages, the Tiled export), a short climb and a second horizontal stretch of 8 pages reached by its area change (`PlayerLogic.AreaChangeToHorizontal`).
- **Verified (captures): where lives were lost** (camera X): level 1 at 669, 1260 and 1857 (water at the end); level 2 at 1189-1608 and 2189-2264 and 2549-3220 (falls and water, the most deaths); level 3 at 963 and 2357; level 4 four times around 1460; level 5 at 2507 and 2841; level 7 at 1179-2574 (seven times); level 8 at 302-498; level 9 at 554, 1383 and 1547; level 13 at camera Y 1994, 1147 and 1082.
- Level 14 has no solid tiles (solid range 0-0) and uses item flag 8 like the swimming level 8 (classic rom-notes "8, 14"): Noid floats there, so a restart needs open space, not ground.

## 2026-12-01: the two corners no capture covered
- **Verified (capture `level2-sinking.csv`, user 2026-12-01): level 2's sinking blocks.** Standing still on tiles
  `$B0-$B3` (stand-still counter `$00DC` up to 137, 115 frames at 40 or more) sinks the block; several blocks break and
  stay broken, and the last one breaks entirely: Noid falls and loses a life (`Drowned`, then the transition and the
  level start). The port (`PlayerLogic` tile changes) replays all 3,990 frames identically, video memory and sound
  included (`FlowReplayTests`). The classic note's "Hypothesis (captures reach 39 frames at most)" is closed.
- **Still not reached: the demo's end through the transition** (mode 5 sub-mode 1 with the demo flag). The user's
  `title-demo-fade.csv` (2026-12-01) holds the story and the demos of levels 4 and 6; both end the known way, with no
  button and no hit: the last play frame (2.7) goes straight to mode 0.0, already ported (`title-idle.csv` replays all
  four demos from the title). What looks like a fade is the title's own set-up. The capture is not in the tests: the
  script started during a game and the console was reset at frame 4, so with no full-state row after the reset the
  replay can only start cold at the level 4 demo's first play frame, and it drifts 49 frames later (Noid lands 4 px
  lower). **Hypothesis:** state from the level set-up (sub-modes 2.0-2.6) that a cold start from RAM does not rebuild;
  a capture that starts at the title (script running before the reset, or power-on) would replay from the start.
- **Closed as unreachable in practice (code, 2026-12-01; user's decision: not ported).** In a demo every way out of
  play goes straight to the title (mode 0.0), never through the transition: an enemy hit (`ObjectContacts.HurtBy`,
  `ObjectMotion`), a crusher (`ObjectContacts.Crush`), falling off or drowning (`VerticalMovement`: the death mode
  becomes 0 with the demo flag), `PlayerLogic.Hurt` (also the time-out), and any real button (`GameFlow.Step`). Only
  the items that end a level or start a bonus (`$F1`, `$F0`, `$EF`: level clear, minigame, contest) lead to mode 5
  with the demo flag still set, and the demos (first stretch of levels 2, 4, 6, 8) never reach one: six recorded demo
  endings (`title-idle.csv`, `title-demo-fade.csv`) all go straight to the title. The port keeps its
  `NotSupportedException` there (`GameFlow.Transition`), like the other unreachable code (the stun counter, mode 12,
  item `$F2`).

## N19 (2026-12-08): the bytes the scene screens share with the level code
- **Verified (code, captures): bytes used twice.** The original keeps a scene's numbers where the level code keeps
  others; each finds what the other left. The native game hands them over (`GameFlow.HandOver`):
  - Text box (modes level clear, contest, story): `$A8` position (blink timer), `$AC` video address, `$CE/$CF` message
    pointer (jump speed and lock), the buffer `$0380-$039F` (slots 7-15: box top and hits).
  - Minigame play (mode 4, from sub-mode 1): `$D0` score, `$B0` goal, `$90/$91` clock (page limits), `$75` schedule,
    `$C8` ticks, `$A6` swing (player flags), `$CB`, `$B5`; from sub-mode 0 the clock tiles `$0359-$035B` (slots 7-9:
    stun) and the score row's start at `$04EA` (status tiles).
  - Contest (from sub-mode 5): half and cursor `$90/$91` (page limits), `$94/$95` streak and verdict (solid tile
    range), `$97/$98` counts, `$9A-$9D` cards and cells (object list pointers), and further player, power, demo and
    timer bytes: the full list is `SharedBytes` in `tests/YoNoid.Core.Tests/Classic/ClassicState.cs`.
  - No clean start and end, so still one field: `$DC` (stand-still counter; a screen's variant; the contest's "won" in
    bit 7), the fine scroll, the world flags, the item counter, the fade step (colour row in the minigame's intro).
- **Verified (code): screen jobs read these scene bytes** (`PlayerLogic.ReadRam`): the minigame's score row from
  `$04EA`, `$0356-$035B`, `$03F6-$03F8`, `$03FC-$03FE`, `$0786-$07AF`.
- **Write-only in the ported code, so no longer kept:** `$0355` and `$03A0-$03B9` (level state saved by the
  minigame), `$0740-$074B`, `$0353`, `$C9`. Outside the minigame `$74` and `$A1` are no longer kept either.
- The closing box's bytes `$0570-$057D` lie in the video queue's buffer: compared only in mode 3 sub-mode 2.
- Once the minigame's score row is full the native game stops adding to it; the original's code would write on past it.

## N20 (2026-12-08): what the readable scene and sound data showed
- **Verified (code, trial decode): the 55 sounds** (`$00-$36`, table at `$8009` in bank 6) use no command beyond the
  classic notes' list, about 9 KB. Several share data (for example `$20`/`$21`, `$2C`/`$2D`).
- **Verified (code): a jump may land between a note's prefix and its note** (`$9420`), so prefixes are items of their own.
- **Verified (code): an original quirk at `$8346`:** a call right after a sweep command is not read as one; the engine
  plays its bytes as two tones and runs on into the called stretch.
- **Verified (code): the note length table `$B603` has 7 real entries;** the eighth reads on into code (167 units).
- **Verified (code): the score rows' start copy** takes 18 bytes, 14 of data and 4 of what follows.
- **Verified (code): the contest rival's cursor** runs one past his 16 cells (index 17).
- **Checked by an 80,000-step idle run:** the title's demos stop at list positions 91, 71, 75 and 19, inside their lists.
- Nothing in the ported code reads program banks 1, 2 and 4 at run time.

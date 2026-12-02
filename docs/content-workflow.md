# Content workflow: editing levels (N7)

Levels are edited in **Tiled** (free map editor, https://www.mapeditor.org). An edited level is a **layer pack** on
top of the base pack, like art layers (`docs/art-workflow.md`). The game plays it with the original's rules: the same
spawner, scrolling and collision, so the result behaves exactly like a level of the original.

## Once
1. Install Tiled from https://www.mapeditor.org (Download; the installer's defaults are fine).
2. Make the base pack if you have not since N7: `dotnet run -c Release --project src/YoNoid.Convert`.

## Edit a level
1. Start a layer with the level's map (here level 1, into `art/mylevels`):

   ```
   dotnet run -c Release --project src/YoNoid.Convert -- --export-level art/mylevels --level 1
   ```

   This copies `levels/level01.tmj` (the map) and `levels/level01-blocks.png` (its blocks) into the folder. Running it
   again for another level adds that level; files you already edited are kept.
2. Open `art/mylevels/levels/level01.tmj` in Tiled (File > Open).
3. **Blocks** (layer `blocks`): pick a block in the Tilesets panel and paint with the Stamp tool (B). Every cell must
   hold a block; the map keeps its size.
4. **Enemies and items** (layer `objects`, the points named `kind $9C` and so on):
   - **Move:** select the layer, then drag a point with the Select Objects tool (S).
   - **Add:** select a point, copy and paste it (Ctrl+C, Ctrl+V), move the copy, and set its `entry` property to 0 (a
     new entry is chosen for it).
   - **Change what it is:** edit its `kind` property (the kind numbers are in `content/kinds.json` of the base pack;
     the point's name is only a label).
   - **Snapping:** the original places objects on an 8 px grid. A point between steps is moved to the nearest one
     when the game loads the map (`--seal` lists each move). To see exact positions while editing, turn on View >
     Snapping > Snap to Fine Grid and set Edit > Preferences > General > Fine grid divisions to 4.
   - **Not too far left:** in a horizontal level, objects in the first 8 columns (x below 256) are on screen when the
     level starts and never appear, because an object appears when its column scrolls in. `--seal` warns about it.
5. Save (Ctrl+S). Keep the map's Tile Layer Format at CSV (Map > Map Properties), Tiled's default.
6. Refresh the layer's manifest (this also checks it):

   ```
   dotnet run -c Release --project src/YoNoid.Convert -- --seal art/mylevels
   ```

7. Play it:

   ```
   dotnet run -c Release --project src/YoNoid.Game -- --play --level 1 --pack art/mylevels
   ```

   `--pack` is remembered; `--no-packs` goes back to the base pack only. While playing, **F10** reloads the packs:
   after saving and sealing again, F10 starts a new game with the edited level.

## Rules (the original's format)
- **Columns:**
  - One enemy or item per 32 px column of the level. Tiled shows the columns as the map's grid.
  - Level 13 scrolls vertically, so there it is one per 32 px row.
- **Where a point may stand:**
  - x and y are multiples of 8, and y is 8 or more (level 13: x is 4 plus a multiple of 8). Other positions go to the
    nearest step.
  - The point's x inside its column picks the 8 px scroll step that creates the object.
  - y is the height of its feet (level 13: x is its position across).
- **When it appears:** an object appears when its column scrolls in, just outside the screen edge. It does not appear
  again while one created by the same entry lives.
- **Entries:**
  - At most 127.
  - Two points may share an entry only if they are the same object (same kind, height and step).
- **Size:** the map's size cannot change, so a level keeps its length.
- **Problems:** `--seal` and the game report mistakes, such as two points in one column or a missing `kind`. A layer
  with errors is left out, and the game window says so (details in the console). Warnings (a point moved to the 8 px
  grid, an object that never appears) do not stop the layer.

## Where things are
- `levels/levelNN.tmj`: the map. The `blocks` layer holds block numbers + 1 (Tiled's ids). The `objects` layer holds
  points with the properties `kind` and `entry`.
- The game applies the map onto the level's data in the original's format (`YoNoid.Assets.Pack.LevelEdits`).
- The rest of the game content (kinds, scripts, game tables) is in `content/` of the base pack; see
  `docs/pack-format.md`, "Game content".
- Hand-made layers live in `art/` (git-ignored, like art layers).

# New content: a new enemy (N7)
A layer can add new kinds, scripts and pictures and place them in levels, without touching the base pack. The
sample is `packs/samples/new-enemy` ("enemy.hopper", a green hopper in level 1), written by
`dotnet run tools/samples/new-enemy.cs` (it draws the pictures itself; nothing comes from the ROM).

Play it (new pictures show with whole-frame sprites, F7):

```
dotnet run -c Release --project src/YoNoid.Game -- --play --level 1 --pack packs/samples/new-enemy --whole-frames
```

## The files of a content layer
- `content/additions.json`:
  - `pictures`: `{ "name": "hopper" }` makes four pictures. They are shown by the layer's images `hopper.0` to
    `hopper.3` in `frames.json`: bit 0 is the animation phase, bit 1 means facing right.
  - `scripts`: `{ "name": "hopper-walk", "file": "content/scripts/hopper.txt", "rules": "None" }`.
  - `kinds`: every field of a kind (see `content/kinds.json` of the base pack). `startScript`, `defeatScript`,
    `picture`, `dropKind` and `partnerKind` take a number (the original's) or a name (new content's). `rules` lists
    behaviour such as `NotStandable` or `NeverHurts`.
  - `placements`: `{ "level": 1, "x": 544, "y": 96, "kind": "enemy.hopper" }`. The position follows the level map's
    rules (above); the column must be free.
- `content/scripts/*.txt`: scripts in the text form (`docs/pack-format.md`). A value may be a name:
  `become enemy.hopper`, `picture hopper.1`.
- `frames.json` and `frames/*.png`: the pictures (free image names; scale and origin as for art layers,
  `docs/art-workflow.md`).
- In a level map edited in Tiled, a point's `kind` property may be a name (a string) instead of a number.

## Numbers
- Names get numbers when the packs load: base first, then the layers in order.
  - Kinds take the free numbers from `$BE` to `$FF`.
  - Scripts take the free numbers after the original's, up to `$FE`.
  - Picture groups start at `$100`.
- A name is used once across pictures, scripts and kinds.

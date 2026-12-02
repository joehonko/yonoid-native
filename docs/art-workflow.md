# Art workflow: redraw, add frames, see it in the game

New art lives in a **layer pack**: a folder that sits on top of the base pack and holds only what it changes
(`docs/pack-format.md`, "Layer packs"). Keep your layers under `art/` in this project (git-ignored; back it up or give
it its own private repository). Nothing here touches the ROM or the game's logic: positions, timing and hit boxes
stay the original's whatever you draw (press F9 in the game to see the hit boxes).

## 1. Once: the base pack
```
dotnet run -c Release --project src/YoNoid.Convert
```
This writes `packs/generated/base/` from your ROM.

## 2. Make a starter layer to paint over
```
dotnet run -c Release --project src/YoNoid.Convert -- --export-art art/noid-hd --scale 4 --only fx.*
```
- `--scale N`: how much larger than the original your art is (1-8; 4 means 4 x 4 image pixels per original pixel).
- `--only`: which pictures, as a comma list: `fx.17` (one picture), `fx.1*` (all starting with that), `ls0a.*` (a
  level's own set), `*` (everything, the default). `fx` are the pictures every level shares (Noid, the yo-yo,
  effects); `lsNN` are a level set's own (enemies, items).
- `--chr all` or `--chr 3,25`: also export whole tile sheets (backgrounds and sprite pieces) at that scale.
- The folder must be new or empty: the tool never overwrites art.

You get `art/noid-hd/frames/fx.17.png` and so on, one picture per file, named by its picture id, enlarged and ready to
paint over. While playing, the window title shows the player's current picture (`picture fx.17`) so you can find
the one you want. Noid also uses pictures from the level sets: in level 1 his most frequent one is `ls10.90`
(add `ls10.*` to `--only` for those).

## 3. Paint
Open the PNGs in any editor that keeps the image as it is (Aseprite, GIMP, Paint.NET...).
- **Palette art (recommended):** keep the image indexed with its 16 colours. Each colour stands for a palette slot and
  shade (slot x 4 + value; 0, 4, 8, 12 are transparent). The game colours it with the live palette, so fades, the
  player's flashes and colour cycling look exactly like the original.
- **Full-colour art:** save as RGBA (true colour with transparency). Any colours; the game darkens it during fades and
  tints it for the player's flashes, approximately.
- You may change the image size, but then update `width`, `height` and the origin (`originX`, `originY`: where the
  object's own position is in the image, in image pixels) in the layer's `frames.json`.
- **Delete the pictures you did not change** (their file and their `frames.json` entry): an untouched copy still
  replaces the original everywhere, and the original sometimes differs slightly between levels.

## 4. Extra animation frames (optional)
Add your new image to `frames/` and give it a free name in `frames.json`, e.g. `"noid.walk.2b"`. Then write
`animations.json` in the layer:
```json
{
  "animations": {
    "fx.17": {
      "frames": [
        { "image": "fx.17", "ticks": 4 },
        { "image": "noid.walk.2b", "ticks": 4 }
      ],
      "end": "loop"
    }
  }
}
```
While the original shows picture `fx.17`, the game now shows `fx.17` (your art for it, if any) for 4 steps, then
`noid.walk.2b` for 4, and starts again (`"end": "hold"` stays on the last one). A step is 1/60 s. The clock starts
when the object switches to that picture, so the game's own timing is untouched.

## 5. Seal and check
After any change to the files:
```
dotnet run -c Release --project src/YoNoid.Convert -- --seal art/noid-hd
```
This lists the files in the layer's manifest and checks the layer. "Layer validates." means it is ready; otherwise
it says what is wrong.

## 6. See it in the game
```
dotnet run -c Release --project src/YoNoid.Game -- --play --pack art/noid-hd
```
- The game remembers the layers you pass (`--no-packs` forgets them). Several `--pack` options stack, the last on top.
- **F7** turns on whole-frame sprites: needed for redrawn sprite pictures and extra frames (tile sheets show either way).
- **F8** changes the picture scale (automatic fits the window); at 4x your 4x art shows every pixel.
- **F10** reloads the packs: edit, seal, press F10, look.
- **F9** shows the hit boxes, which never change with art.
- A layer with errors is left out; the console window says why.

## 7. With the smoothed art (N10)
The option Smooth art (menu Picture page, `smoothart`) loads generated 4x layers (`packs/generated/smooth/`, decision
0009) under your layers, so your own art still wins where you have drawn something. Good starting points for painting:
- `packs/generated/smooth/original/frames/` holds every picture already smoothed at 4x (indexed, same names and
  origins as an `--export-art --scale 4` layer): copy the ones you want into your layer as a base to paint over.
- Whole background pictures: a layer can hold `backgrounds.json` with a picture of a whole level or screen
  (`docs/pack-format.md`, "Background pictures"); the smooth layer's `backgrounds/levelNN.png` are examples. A
  picture made from a level map is set aside (the tiles show) when that level is edited later, until it is made again.

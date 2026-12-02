using YoNoid.Assets.Pack;
using YoNoid.RomTools;

namespace YoNoid.Converter;

/// <summary>palettes.json: the system colours, the original's screen palettes, the player's sprite colour variants and the level colour cycling.</summary>
public static class PaletteExporter
{
    private const int ScreenPaletteTable = 0xAA53;   // bank 6: one word per screen palette, each pointing at a count byte ($20) and the 32 colours

    public static void Export(NesRom rom, NesPalette system, PackBuilder pack)
    {
        var tables = new ObjectTables(rom);
        var file = pack.Palettes;
        for (int i = 0; i < 64; i++) file.SystemColors.Add($"#{system[i]:X6}");

        int first = tables.ScreenWord(ScreenPaletteTable);
        int count = (first - ScreenPaletteTable) / 2;   // the data follows the pointer table
        for (int n = 0; n < count; n++)
        {
            int at = tables.ScreenWord(ScreenPaletteTable + n * 2);
            int length = tables.Screen(at);
            if (length != 0x20)
            {
                file.Screens.Add(Enumerable.Repeat(0x0F, 32).ToList());   // keeps the numbering; the entry is unusable
                pack.Skipped.Add(new SkippedItem { What = $"screen palette {n}", Reason = $"length byte is ${length:X2}, expected $20" });
                continue;
            }
            file.Screens.Add(Enumerable.Range(0, 32).Select(i => (int)(tables.Screen(at + 1 + i) & 0x3F)).ToList());
        }

        // The player's colours (sprite slot 1, entries 1-3): normal, the speed power-up's flicker, and the blink after a hit.
        file.SpriteVariants["player.normal"] = new SpriteVariant { Slot = 1, Colors = [0x20, 0x16, 0x0F] };
        file.SpriteVariants["player.speed"] = new SpriteVariant { Slot = 1, Colors = [0x24, 0x37, 0x20] };
        file.SpriteVariants["player.hurt"] = new SpriteVariant { Slot = 1, Colors = [0x20, 0x27, 0x06] };

        // Run-time colour changes of the levels' own handlers (classic PlayerLogic.LevelHandler). The live palette in
        // the frame view is what the renderer follows; these are recorded so pack authors know what moves.
        file.Cycling.AddRange(
        [
            new CycleRule { Level = 1, Entries = [9, 10, 11], PeriodFrames = 16, Description = "Rotates left: (9,10,11) becomes (10,11,9)." },
            new CycleRule { Level = 2, Entries = [5, 6, 7], PeriodFrames = 16, Description = "Rotates right: (5,6,7) becomes (7,5,6)." },
            new CycleRule { Level = 3, Entries = [6], PeriodFrames = 0, Description = "Entry 6 is $39 before map page 16 and $22 from page 16 on." },
            new CycleRule { Level = 9, Entries = [6, 7], PeriodFrames = 0, Description = "At map page 8 entries (6,7) become ($37,$31); at page 10 they become ($30,$10)." },
            new CycleRule { Level = 12, Entries = [13, 14], PeriodFrames = 16, Description = "Swaps entries 13 and 14, except during a knockback." },
        ]);
        pack.Counts["screenPalettes"] = file.Screens.Count;
        pack.Counts["spriteVariants"] = file.SpriteVariants.Count;
    }
}

namespace YoNoid.Core.Ppu;

/// <summary>
/// The fixed bands below the playfield, picked by the split line (sprite 0's Y, $007A) the way the original's screen
/// split code does (rom-notes.md, "Milestone 2 results" and "Milestone 6 research"). Checked against Mesen snapshots
/// of level 1 ($AE) and level 2 ($CE). The split lines $7E and $8A (story and contest screens) are not modelled yet.
/// </summary>
public static class StatusBands
{
    /// <summary>The status bar's CHR bank, switched in a few lines below its start.</summary>
    public const int StatusChr = 9;

    /// <summary>The first line <see cref="Apply"/> changes for a split line: the playfield shows above it (the whole picture for a split it does not know).</summary>
    public static int FirstFixedLine(int splitLine) => splitLine switch
    {
        0xAE => 176,
        0xCE => 0xCE + 2,
        0x8A => 0x8A + 2,
        0x7E => 0x7E + 2,
        _ => NesPpu.Height,
    };

    /// <summary>Level 1's water strip (split $AE): lines 176-204 show one screen width of water (nametable 0, row 26) that repeats sideways.</summary>
    public static bool IsWaterLine(int splitLine, int line) => splitLine == 0xAE && line is >= 176 and < 205;

    /// <summary>
    /// Sets the bands from the line after the split down to the bottom of the screen. <paramref name="play"/> is the
    /// playfield's setup (its CHR banks stay in use until the status bar's bank is switched in).
    /// </summary>
    public static void Apply(NesPpu ppu, in LineSetup play, int splitLine)
    {
        switch (splitLine)
        {
            case 0xAE:
                // Level 1: the water strip (nametable 0, row 26), then a delay, then the status bar (nametable 1, row 26).
                var water = play with { ScrollX = 0, NametableX = 0, YOffset = 26 * 8 + 3, SpritesEnabled = false };
                ppu.SetBand(176, water);
                var status = water with { NametableX = 1, YOffset = 26 * 8 + 2 };
                ppu.SetBand(205, status);
                ppu.SetBand(209, status with { YOffset = status.YOffset + 4, BackgroundBank = StatusChr });
                break;
            case 0xCE:
                // Every other level: the status bar alone, set the way level 1 sets its water strip.
                var bar = play with { ScrollX = 0, NametableX = 1, YOffset = 26 * 8 + 3, SpritesEnabled = false };
                ppu.SetBand(0xCE + 2, bar);
                ppu.SetBand(0xCE + 6, bar with { YOffset = bar.YOffset + 4, BackgroundBank = StatusChr });
                break;
            case 0x8A:
                // The pizza contest (Hypothesis until a snapshot is taken; line numbers by analogy with $AE and $CE):
                // below the split the screen scrolls to nametable 0 at Y 20 and, after a delay of about 28 lines, the
                // text bank ($0A) is switched in. Sprites stay on.
                var box = play with { ScrollX = 0, NametableX = 0, YOffset = 20 * 8 + 3 };
                ppu.SetBand(0x8A + 2, box);
                ppu.SetBand(0x8A + 2 + 29, box with { YOffset = box.YOffset + 29, BackgroundBank = 0x0A });
                break;
            case 0x7E:
                // The story screens (snapshots story-text 1-3): the scroll goes on, only the background bank changes from line 128.
                ppu.SetBand(0x7E + 2, play with { YOffset = play.YOffset + 0x7E + 2, BackgroundBank = 0x0A });
                break;
        }
    }
}

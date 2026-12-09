using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;
using YoNoid.Core.Game;
using YoNoid.Core.Player;
using YoNoid.Core.Ppu;
using YoNoid.RomTools;

namespace YoNoid.Converter;

/// <summary>
/// screens/screenNN.png + .json: the backgrounds of the screens (the non-level ones and each level's own), produced by running the game's own
/// screen set-up (the logic project) on the user's ROM, then drawing the nametables with the screen's palette and CHR
/// banks. Sprites, typed text and the score / timer digits are drawn by other code at run time and are not part of the picture.
/// </summary>
public static class ScreenExporter
{
    /// <summary>The screens the original uses outside levels, with the game mode its flow sets them up in (classic GameFlow).</summary>
    private static readonly (int Screen, string Name, byte Mode, byte SubMode)[] Plan =
    [
        (0, "title", 0, 0),
        (1, "map (get ready)", 2, 0),
        (3, "contest, cards", 0x0A, 0),
        (4, "minigame, before and after (variant 1's colours)", 3, 4),
        (5, "contest, second board", 0x0A, 0),
        (6, "game over / level clear tally", 7, 0),
        (22, "story 1", 0x0B, 0),
        (23, "story 2", 0x0B, 0),
        (24, "story 3", 0x0B, 0),
        (25, "unused (no caller found)", 0, 0),
        (26, "ending 1", 0x0D, 0),
        (27, "ending 2", 0x0D, 0),
        (28, "ending 3", 0x0D, 0),
        (29, "ending 4", 0x0D, 0),
        (30, "ending 5", 0x0D, 0),
    ];

    public static void Export(NesRom rom, NesPalette system, PackBuilder pack)
    {
        var tables = new ObjectTables(rom);
        var screens = new ScreenDescriptors(tables);
        int exported = 0;
        // The levels' own screens too (in the mode the level start sets them up in): their rows below the playfield
        // (status bar, level 1's water) are the base of the native renderer's screen layer during play.
        var levels = Enumerable.Range(1, 15).Select(l => (Level: l, Screen: screens.ScreenOfLevel(l))).ToList();
        foreach (var l in levels.Where(l => l.Screen == null))
            pack.Skipped.Add(new SkippedItem { What = $"screen of level {l.Level}", Reason = "the level table names no valid screen" });
        var plan = levels.Where(l => l.Screen != null).Select(l => (Screen: l.Screen!.Value, Name: $"level {l.Level}", Mode: (byte)2, SubMode: (byte)2, l.Level, Variant: 1))
            .Concat(Plan.Select(p => (p.Screen, p.Name, p.Mode, p.SubMode, Level: 1, Variant: 1)))
            .DistinctBy(p => p.Screen)   // a level's screen set up as that level
            // Screen 2 exists only as the minigame sets it up: one background per variant, kept as screens 31-34.
            .Concat(Enumerable.Range(1, 4).Select(v => (Screen: 2, Name: $"minigame, variant {v}", Mode: (byte)4, SubMode: (byte)0, Level: 1, Variant: v)))
            .OrderBy(p => p.Screen);
        foreach (var (screen, name, mode, subMode, level, variant) in plan)
        {
            int key = screen == 2 ? GameFlow.MinigameScreens + variant - 1 : screen;
            if (!screens.IsValid(screen))
            {
                pack.Skipped.Add(new SkippedItem { What = $"screen {screen}", Reason = "no descriptor" });
                continue;
            }
            var d = screens.Read(screen);
            int palette = d.PaletteNumber & 0x7F;
            if (d.PaletteNumber is not (0x77 or 0x66) && palette >= pack.Palettes.Screens.Count)
            {
                pack.Skipped.Add(new SkippedItem { What = $"screen {screen} ({name})", Reason = $"its palette {d.PaletteNumber:X2} is not in the palette table" });
                continue;
            }
            try
            {
                var (file, image) = Render(rom, system, pack.Palettes, screen, name, mode, subMode, level, variant);
                file.Screen = key;
                string stem = $"screens/screen{key:D2}";
                file.Image = stem + ".png";
                pack.AddImage(file.Image, image);
                pack.AddJson(stem + ".json", file);
                exported++;
            }
            catch (NotSupportedException e)
            {
                pack.Skipped.Add(new SkippedItem { What = $"screen {screen} ({name})", Reason = "the logic does not set it up: " + e.Message });
            }
        }
        pack.Counts["screens"] = exported;
    }

    /// <summary>
    /// Sets the screen up as the game does and draws it. <paramref name="variant"/> is the minigame's ($00DC), which
    /// picks the palette of screens 2 and 4 and, for screen 2 (set up with world flags 2), its background.
    /// </summary>
    public static (ScreenFile File, PngImage Image) Render(NesRom rom, NesPalette system, PalettesFile palettes, int screen, string name, byte mode, byte subMode, int level = 1, int variant = 1)
    {
        var classic = RomClassic.Build(rom);
        var ppu = new NesPpu(classic.Chr);
        var logic = new PlayerLogic(RomContent.Build(rom), classic: classic);
        var flow = new GameFlow(logic, classic, ppu);
        flow.PowerOn();
        logic.Level.Level = (byte)level;
        logic.Level.Mode = (GameMode)mode;
        logic.Level.SubMode = subMode;
        logic.Level.StandStill = (byte)variant;   // $00DC
        if (screen == 2) logic.Objects!.World.WorldFlags = 2;
        flow.SetUpScreen(screen);

        var d = new ScreenDescriptors(new ObjectTables(rom)).Read(screen);
        int paletteNumber = flow.Flow.PaletteNumber & 0x7F;   // (screens 2 and 4 pick theirs by the variant)
        var l = logic.Level;
        var f = flow.Flow;
        for (int i = 0; i < 32; i++) ppu.Palette[i] = (byte)palettes.Screens[paletteNumber][i];   // the final palette (the set-up fades it in)

        var setup = new LineSetup
        {
            ScrollX = l.FineX, NametableX = l.PpuCtrl & 1, YOffset = l.FineY,
            BackgroundBank = f.BackgroundChr, SpriteBank = f.SpriteChr,
        }.WithMask(0x0A);   // background only
        ppu.SetBand(0, setup);
        if (f.SplitOn != 0) StatusBands.Apply(ppu, setup, f.SplitLine);
        for (int line = 0; line < NesPpu.Height; line++) ppu.Lines[line] = ppu.Lines[line] with { SpritesEnabled = false };

        var rgb = new int[NesPpu.Width * NesPpu.Height];
        var systemColours = new int[64];
        for (int i = 0; i < 64; i++) systemColours[i] = system[i];
        ppu.Render(rgb, systemColours);

        int? belowSplit = f.SplitOn != 0 && ppu.Lines[NesPpu.Height - 1].BackgroundBank != f.BackgroundChr ? ppu.Lines[NesPpu.Height - 1].BackgroundBank : null;
        var file = new ScreenFile
        {
            Screen = screen, Name = name,
            Nametables = Convert.ToBase64String(ppu.Nametables),
            PaletteNumber = paletteNumber, FadeIn = (flow.Flow.PaletteNumber & 0x80) != 0,
            SpriteBank = f.SpriteChr, BackgroundBank = f.BackgroundChr, BackgroundBankBelowSplit = belowSplit,
            SplitLine = f.SplitOn != 0 ? f.SplitLine : 0, ScrollX = l.FineX, ScrollY = l.FineY, NametableX = l.PpuCtrl & 1,
        };
        var argb = rgb.Select(c => unchecked((int)0xFF000000) | c).ToArray();
        return (file, PngImage.CreateArgb(NesPpu.Width, NesPpu.Height, argb));
    }
}

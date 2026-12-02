using YoNoid.RomTools;

namespace YoNoid.Game;

public static class ViewerOptions
{
    /// <summary>
    /// CHR bank used for level 1 background tiles. Confirmed by comparing the render with Mesen screenshots (rom-notes.md, Milestone 1 results).
    /// Use --chr-bank or the Up/Down keys in the viewer to try others.
    /// </summary>
    public const int Level1BackgroundBank = 3;

    /// <summary>Looks for the user's ROM at Mesen/Yo! Noid (USA).nes, walking up from the current and program folders.</summary>
    public static string? FindRom()
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
            {
                string candidate = Path.Combine(dir.FullName, "Mesen", "Yo! Noid (USA).nes");
                if (File.Exists(candidate)) return candidate;
            }
        return null;
    }

    /// <summary>The pack folder given with --pack-dir (N15), or null for the usual lookup.</summary>
    public static string? PackDir { get; set; }

    /// <summary>The repository's pack folder (packs/generated, holding base/ with a manifest), looked for above the current and the program's folder: development only.</summary>
    public static string? FindRepoPacks()
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
            {
                string candidate = Path.Combine(dir.FullName, "packs", "generated");
                if (YoNoid.Converter.PackSetup.IsPack(candidate)) return candidate;
            }
        return null;
    }

    /// <summary>The pack folder the game plays from (N15): --pack-dir, then the player's folder, then the repository's packs/generated.</summary>
    public static string? FindPacks() =>
        YoNoid.Converter.PackSetup.Resolve(PackDir, YoNoid.Converter.PackSetup.DefaultUserPackDir, FindRepoPacks());

    /// <summary>The base pack inside the pack folder the game plays from, or null.</summary>
    public static string? FindBasePack() => FindPacks() is { } packs ? YoNoid.Converter.PackSetup.BaseOf(packs) : null;

    /// <summary>Saves all 32 CHR banks as a 8x4 grid of 128x128 tile sheets in four greys, with a thin gap.</summary>
    public static void DumpBankSheet(NesRom rom, string path)
    {
        const int cell = 132, cols = 8, rows = 4;
        int width = cols * cell, height = rows * cell;
        var image = new int[width * height];
        Array.Fill(image, 0x203060);
        int[] greys = [0x000000, 0x555555, 0xAAAAAA, 0xFFFFFF];
        int bankCount = rom.ChrSize / Mmc1Banks.ChrBankSize;
        for (int b = 0; b < bankCount && b < cols * rows; b++)
        {
            var bank = rom.File.Span.Slice(Mmc1Banks.ChrFileOffset(rom.PrgSize, b), Mmc1Banks.ChrBankSize);
            int[] sheet = TileDecoder.RenderBankSheet(bank, greys);
            int ox = (b % cols) * cell + 2, oy = (b / cols) * cell + 2;
            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 128; x++)
                    image[(oy + y) * width + ox + x] = sheet[y * 128 + x];
        }
        PngWriter.Save(path, image, width, height);
    }
}

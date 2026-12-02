using System.Security.Cryptography;
using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;
using YoNoid.RomTools;

namespace YoNoid.Converter;

/// <summary>A place where sprites are drawn: the layout set for pictures $80-$FF and the two CHR banks in force.</summary>
public readonly record struct FrameContext(int Set, int SpriteBank, int BackgroundBank, string Why);

/// <summary>
/// frames/*.png + frames.json: every sprite layout that decodes, drawn in every context it can appear in. A context is a
/// (set, sprite bank, background bank) triple; odd tiles of 8x16 sprites come from the background bank, so one picture
/// looks different in different places. Identical images are stored once.
/// </summary>
public static class FrameExporter
{
    public static void Export(NesRom rom, PackBuilder pack)
    {
        var bank0 = new PrgView(rom, switchableBank: 0);
        var layouts = new SpriteLayouts(bank0);
        var contexts = Contexts(rom, layouts);
        var rejected = new SortedDictionary<string, SortedDictionary<int, string>>(StringComparer.Ordinal);
        var decoded = new Dictionary<(bool Fixed, int Set, int Picture), SpriteLayout?>();
        int files = 0;

        foreach (var ctx in contexts)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                bool fixedPass = pass == 0;
                for (int picture = fixedPass ? 0 : 0x80; picture <= (fixedPass ? 0x7B : 0xFF); picture++)
                {
                    var id = (fixedPass, fixedPass ? 0 : ctx.Set, picture);
                    if (!decoded.TryGetValue(id, out var layout))
                    {
                        layout = layouts.Get(id.Item1, id.Item2, picture, out string? problem);
                        decoded[id] = layout;
                        if (layout == null)
                        {
                            string group = fixedPass ? "fx" : $"ls{ctx.Set:x2}";
                            if (!rejected.TryGetValue(group, out var list)) rejected[group] = list = [];
                            list[picture] = problem ?? "not a layout";
                        }
                    }
                    if (layout == null) continue;

                    var key = new FrameKey(fixedPass, id.Item2, picture, ctx.SpriteBank, ctx.BackgroundBank);
                    string text = key.ToString();
                    if (pack.Frames.Frames.ContainsKey(text)) continue;

                    var frame = FrameRenderer.Render(layout, rom.Chr.Span, ctx.SpriteBank, ctx.BackgroundBank);
                    byte[] png = PngCodec.Encode(frame.Image);
                    string file = $"frames/{Convert.ToHexString(SHA256.HashData(png))[..16].ToLowerInvariant()}.png";
                    if (!pack.Contains(file)) files++;
                    pack.Add(file, png);
                    pack.Frames.Layouts.TryAdd(key.LayoutId, frame.Pieces);
                    pack.Frames.Frames[text] = new FrameEntry
                    {
                        File = file, Width = frame.Image.Width, Height = frame.Image.Height,
                        OriginX = frame.OriginX, OriginY = frame.OriginY,
                    };
                }
            }
        }

        foreach (var (group, list) in rejected)
            pack.Skipped.Add(new SkippedItem
            {
                What = $"layouts {group}",
                Reason = $"{list.Count} entries of the picture table are not layouts (pointers into other data): "
                    + string.Join(", ", list.Select(l => $"{l.Key:x2} ({l.Value})")),
            });
        pack.Counts["frames"] = pack.Frames.Frames.Count;
        pack.Counts["frameImages"] = files;
        pack.Counts["frameContexts"] = contexts.Count;
    }

    /// <summary>
    /// Everywhere the game draws sprites, derived from the ROM's screen descriptors. Level play uses the level's set and
    /// the screen's banks; the scenes use the sets the game switches to (classic GameFlow.SetUpScreen: title and map
    /// $0A, level clear $0E or $10, contest and ending $10); the level clear changes the background bank to 9, the
    /// ending to $0A, and the contest and story split lines switch the background bank to $0A part-way down.
    /// </summary>
    public static List<FrameContext> Contexts(NesRom rom, SpriteLayouts layouts)
    {
        var screens = new ScreenDescriptors(new ObjectTables(rom));
        int banks = rom.ChrSize / Mmc1Banks.ChrBankSize;
        var list = new List<FrameContext>();
        void Add(int set, int? sprite, int? background, string why)
        {
            if (sprite == null || background == null || sprite >= banks || background >= banks) return;
            var c = new FrameContext(set, sprite.Value, background.Value, why);
            if (!list.Any(x => x.Set == c.Set && x.SpriteBank == c.SpriteBank && x.BackgroundBank == c.BackgroundBank)) list.Add(c);
        }
        (int? Sprite, int? Background) Banks(int screen) => screens.ChrBanks(screens.Read(screen).Chr);

        var levelSets = new List<int>();
        for (int level = 1; level <= 14; level++)
        {
            int? screen = screens.ScreenOfLevel(level);
            if (screen == null) continue;
            var (sprite, background) = Banks(screen.Value);
            int set = layouts.SetOf(level, 0);
            levelSets.Add(set);
            Add(set, sprite, background, $"level {level}");
            Add(0x0E, sprite, 9, $"level {level} clear");
            Add(0x10, sprite, 9, $"level {level} clear (bonus)");
        }
        levelSets = levelSets.Distinct().ToList();

        void Scene(int screen, string why, params int[] sets)
        {
            if (!screens.IsValid(screen)) return;
            var (sprite, background) = Banks(screen);
            foreach (int set in sets)
            {
                Add(set, sprite, background, why);
                if (screens.Read(screen).SplitLine is 0x8A or 0x7E) Add(set, sprite, 0x0A, why + " below the split");
            }
        }
        Scene(0, "title", 0x0A);
        Scene(1, "map", 0x0A);
        Scene(4, "level clear", 0x0E);
        Scene(2, "minigame of item $F0", 0x0E);
        // After the minigame the tally shows the player: screen 6's sprite bank with the tally's background bank 9.
        if (screens.IsValid(6)) Add(0x10, Banks(6).Sprite, 9, "level clear tally after the minigame");
        foreach (int screen in new[] { 3, 5 })
        {
            Scene(screen, "contest", 0x10);
            if (!screens.IsValid(screen)) continue;
            var (_, background) = Banks(screen);
            for (int level = 1; level <= 14; level++) Add(0x10, screens.ContestSpriteBank(level), background, $"contest of level {level}");
        }
        Scene(6, "game over / level clear", [.. levelSets, 0x10]);
        foreach (int screen in new[] { 22, 23, 24 }) Scene(screen, "story", [.. levelSets]);
        for (int screen = 26; screen <= 30; screen++)
        {
            Scene(screen, "ending", 0x10);
            if (screens.IsValid(screen)) Add(0x10, Banks(screen).Sprite, 0x0A, "ending");
        }
        return list;
    }
}

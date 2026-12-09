using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;

namespace YoNoid.Converter.Colours;

/// <summary>
/// The "modernised sprite colours" (N8 step 7): from the base pack's frame images and the committed
/// <see cref="ColourTables"/>, two generated layer packs of full-colour frame images, <c>natural/</c> and
/// <c>shaded/</c>, in <c>packs/generated/colours/</c>. Every frame key of a coloured picture (all CHR bank pairs and
/// level sets) gets its image, plus the picture's layout id for bank pairs the base pack does not hold. The game draws
/// them with whole-frame sprites (decision 0002); like the base pack they are remade, never committed.
/// </summary>
public static class ColourLayer
{
    public const string Generator = "YoNoid.Convert colour layer";
    public static readonly string[] Looks = ["natural", "shaded"];

    /// <summary>What was written: pictures (layout ids), frame keys and distinct images per look, and pixels no rule covered per table.</summary>
    public sealed record Report(int Pictures, int Keys, int Images, IReadOnlyDictionary<string, int> Uncovered);

    /// <summary>Writes <c>natural/</c> and <c>shaded/</c> into <paramref name="directory"/> (earlier colour layers there are replaced).</summary>
    public static Report Write(AssetPack basePack, string directory, IReadOnlyList<ColourTable>? tables = null)
    {
        tables ??= ColourTables.All;
        var uncovered = tables.ToDictionary(t => t.Name, _ => 0);
        var spriteBank = ColourTables.SpriteBanks(basePack);
        int pictures = 0, keys = 0, images = 0;
        foreach (string look in Looks)
        {
            string target = Path.Combine(directory, look);
            PrepareOutput(target);
            var layer = new PackBuilder(Generator, null) { IsLayer = true, Name = $"sprite colours ({look})" };
            // One coloured image per base image and table (N17: a base image shared by several banks can be coloured by a
            // level's own table in one bank and the general one in another). The first table keeps the base file name;
            // another table's image gets the table's name added.
            var done = new Dictionary<string, string>(StringComparer.Ordinal);       // "file|table" -> layer file
            var fileOwner = new Dictionary<string, string>(StringComparer.Ordinal);  // base file -> first table
            string Coloured(FrameEntry entry, ColourTable table, FrameKey frame)
            {
                string id = entry.File + "|" + table.Name;
                if (done.TryGetValue(id, out var name)) return name;
                name = fileOwner.TryAdd(entry.File, table.Name) || fileOwner[entry.File] == table.Name
                    ? entry.File
                    : Path.ChangeExtension(entry.File, null) + "-" + table.Name.Replace(' ', '-') + Path.GetExtension(entry.File);
                var source = basePack.LoadImage(entry.File);
                var argb = table.Colour(source.Width, source.Height, source.Indices!, look == "shaded", out int missing, frame.LayoutId);
                if (look == Looks[0]) uncovered[table.Name] += missing;
                layer.AddImage(name, PngImage.CreateArgb(source.Width, source.Height, argb));
                return done[id] = name;
            }
            foreach (var group in basePack.Frames.Frames
                .Select(f => (Key: f.Key, Entry: f.Value, Ok: FrameKey.TryParse(f.Key, out var k), Frame: k))
                .Where(f => f.Ok)
                .Select(f => (f.Key, f.Entry, f.Frame, Table: ColourTables.For(f.Frame, spriteBank, tables)))
                .Where(f => f.Table != null)
                .GroupBy(f => f.Frame.LayoutId))
            {
                foreach (var (key, entry, frame, table) in group)
                    layer.Frames.Frames[key] = Copy(entry, Coloured(entry, table!, frame));
                // Bank pairs the base pack does not hold (new places in edited levels): the picture's most common image
                // (of the first table that colours it, when it is several characters).
                var first = tables.First(t => group.Any(f => f.Table == t));
                var common = group.Where(f => f.Table == first).GroupBy(f => f.Entry.File, StringComparer.Ordinal).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).First().First();
                layer.Frames.Frames[group.Key] = Copy(common.Entry, Coloured(common.Entry, first, common.Frame));
                if (look == Looks[0])
                {
                    pictures++;
                    keys += group.Count();
                }
            }
            if (look == Looks[0]) images = done.Count;
            layer.Counts["pictures"] = pictures;
            layer.Counts["frameImages"] = done.Count;
            layer.Write(target);
        }
        return new Report(pictures, keys, images, uncovered);
    }

    private static FrameEntry Copy(FrameEntry e, string file) => new() { File = file, Width = e.Width, Height = e.Height, OriginX = e.OriginX, OriginY = e.OriginY };

    /// <summary>Only an earlier colour layer (or nothing) may be there; anything else is refused rather than deleted.</summary>
    private static void PrepareOutput(string directory)
    {
        if (Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any())
        {
            string manifest = Path.Combine(directory, AssetPack.ManifestFile);
            if (!File.Exists(manifest) || !File.ReadAllText(manifest).Contains(Generator, StringComparison.Ordinal))
                throw new InvalidOperationException($"{directory} is not empty and is not a colour layer; refusing to write there.");
            Directory.Delete(directory, recursive: true);
        }
        Directory.CreateDirectory(directory);
    }

    private const int Background = unchecked((int)0xFF303030), Zoom = 3;

    /// <summary>
    /// A preview per table (<c>colours-NN-name.png</c>, NN its first level): every picture as Original, Natural and
    /// Shaded side by side at 3x, with the CHR banks and colours of that level (a picture of another level set: of the first level of that set).
    /// </summary>
    public static List<string> WritePreviews(AssetPack basePack, string colourDirectory, string outputDirectory, IReadOnlyList<ColourTable>? tables = null)
    {
        tables ??= ColourTables.All;
        Directory.CreateDirectory(outputDirectory);
        var looks = Looks.Select(l => AssetPack.Load(Path.Combine(colourDirectory, l))).ToList();
        var written = new List<string>();
        var levels = basePack.LevelNumbers.Select(basePack.LoadLevelFile).ToList();
        var spriteBank = ColourTables.SpriteBanks(basePack);
        foreach (var table in tables)
        {
            var covered = basePack.Frames.Frames.Keys
                .Where(k => FrameKey.TryParse(k, out var key) && ColourTables.For(key, spriteBank, tables) == table)
                .Order(StringComparer.Ordinal).ToList();
            var ids = covered.Select(k => k[..k.IndexOf('@')]).Distinct().ToList();
            if (ids.Count == 0) continue;
            var cells = new List<(PngImage Original, PngImage Natural, PngImage Shaded)>();
            foreach (string id in ids)
            {
                // As the table's level draws it; a picture of another level set as the first level of that set.
                var own = basePack.LoadLevelFile(table.Level);
                var level = (id.StartsWith("ls", StringComparison.Ordinal) && own.SpriteSet != Convert.ToInt32(id[2..4], 16)
                    ? levels.FirstOrDefault(l => l.SpriteSet == Convert.ToInt32(id[2..4], 16))
                    : null) ?? own;
                string banks = $"@{level.SpriteBank}-{level.BackgroundBank}";
                var screen = basePack.Palettes.Screens[table.PreviewScreen ?? level.PaletteNumber];
                // That level's banks when the table colours them, else the first banks it does (the contest's own).
                string key = covered.Contains(id + banks) ? id + banks : covered.First(k => k.StartsWith(id + "@", StringComparison.Ordinal));
                var natural = looks[0].Frames.Frames[key];
                var source = basePack.LoadImage(basePack.Frames.Frames[key].File);
                var original = PngImage.CreateArgb(source.Width, source.Height,
                    source.Indices!.Select(v => v == 0 ? 0 : unchecked((int)0xFF000000) | basePack.Palettes.Rgb(screen[16 + v])).ToArray());
                cells.Add((original, looks[0].LoadImage(natural.File), looks[1].LoadImage(looks[1].Frames.Frames[key].File)));
            }
            int cellW = cells.Max(c => c.Original.Width) * Zoom + 6, cellH = cells.Max(c => c.Original.Height) * Zoom + 6;
            int groupW = 3 * cellW + 12, columns = Math.Max(1, Math.Min(cells.Count, 1800 / groupW)), rows = (cells.Count + columns - 1) / columns;
            int width = columns * groupW, height = rows * cellH;
            var argb = new int[width * height];
            Array.Fill(argb, Background);
            for (int i = 0; i < cells.Count; i++)
            {
                int gx = i % columns * groupW, gy = i / columns * cellH;
                var c = cells[i];
                PngImage[] three = [c.Original, c.Natural, c.Shaded];
                for (int k = 0; k < 3; k++)
                {
                    var img = three[k];
                    int left = gx + k * cellW + 3, top = gy + 3 + (cellH - 6 - img.Height * Zoom);
                    for (int y = 0; y < img.Height * Zoom; y++)
                        for (int x = 0; x < img.Width * Zoom; x++)
                        {
                            int p = img.Argb![y / Zoom * img.Width + x / Zoom];
                            if ((uint)p >> 24 >= 0x80) argb[(top + y) * width + left + x] = p;
                        }
                }
            }
            string path = Path.Combine(outputDirectory, $"colours-{table.Level:D2}-{table.Name.Replace(' ', '-')}.png");
            PngCodec.Save(path, PngImage.CreateArgb(width, height, argb));
            written.Add(path);
        }
        return written;
    }
}

namespace YoNoid.Assets.Pack;

public enum ProblemSeverity { Warning, Error }

public sealed record PackProblem(ProblemSeverity Severity, string Message)
{
    public override string ToString() => $"{Severity}: {Message}";
}

/// <summary>Checks a loaded pack for internal consistency: files and hashes, palettes, CHR sheets, frame entries and their images.</summary>
public static class PackValidator
{
    /// <summary>
    /// Checks one pack. For a layer, <paramref name="below"/> is the stack it sits on (base and lower layers): frames that
    /// replace a picture no pack below knows are reported as warnings. Without it those checks are skipped for layers.
    /// Never throws for a pack's content: data of the wrong shape (a null where a list belongs, a name for a number) is an error too.
    /// </summary>
    public static List<PackProblem> Validate(AssetPack pack, PackStack? below = null)
    {
        var problems = new List<PackProblem>();
        try { Check(pack, below, problems); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            problems.Add(new PackProblem(ProblemSeverity.Error, $"the pack's data is not valid ({e.GetType().Name}: {e.Message})"));
        }
        return problems;
    }

    private static void Check(AssetPack pack, PackStack? below, List<PackProblem> problems)
    {
        void Error(string m) => problems.Add(new PackProblem(ProblemSeverity.Error, m));
        void Warn(string m) => problems.Add(new PackProblem(ProblemSeverity.Warning, m));

        // Files listed in the manifest exist and match their hash; files on disk that are not listed are reported.
        foreach (var (path, hash) in pack.Manifest.Files)
        {
            string full = pack.PathOf(path);
            if (!File.Exists(full)) { Error($"{path} is listed in the manifest but missing"); continue; }
            if (PackBuilder.Hash(File.ReadAllBytes(full)) != hash) Error($"{path} does not match its hash in the manifest");
        }
        foreach (string file in Directory.EnumerateFiles(pack.Directory, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(pack.Directory, file).Replace('\\', '/');
            if (relative != AssetPack.ManifestFile && !pack.Manifest.Files.ContainsKey(relative)) Warn($"{relative} is not listed in the manifest");
        }

        bool layer = pack.Manifest.IsLayer;
        if (pack.HasPalettes) ValidatePalettes(pack.Palettes, Error);
        ValidateChrSheets(pack, Error);

        // Layouts and frames.
        foreach (var (id, pieces) in pack.Frames.Layouts)
        {
            if (pieces.Count == 0) Error($"layout {id}: no pieces");
            foreach (var p in pieces)
                if (p.Slot is < 0 or > 3 || p.Tile is < 0 or > 255) { Error($"layout {id}: a piece has slot {p.Slot} / tile {p.Tile} out of range"); break; }
        }
        bool LayoutKnown(string id) => pack.Frames.Layouts.ContainsKey(id) || below?.Layout(id) != null;
        foreach (var (key, f) in pack.Frames.Frames)
        {
            string? layout = FrameKey.TryParse(key, out var parsed) ? parsed.LayoutId : layer && FrameNames.IsLayoutId(key) ? key : null;
            if (layout == null && !(layer && FrameNames.IsFreeName(key))) { Error($"frames.json: '{key}' is not a valid frame key"); continue; }
            if (layout != null && !LayoutKnown(layout))
            {
                if (!layer) Error($"frame {key}: layout {layout} has no pieces listed");
                else if (below != null) Warn($"frame {key}: no pack below has picture {layout}, so it never shows");
            }
            if (f.ScaleOrOne is < 1 or > FrameEntry.MaxScale) Error($"frame {key}: scale {f.Scale} is not 1-{FrameEntry.MaxScale}");
            if (!layer && (f.Scale != null || f.Behind != null)) Error($"frame {key}: scale and behind are for layer packs only");
            if (!pack.Manifest.Files.ContainsKey(f.File) || !File.Exists(pack.PathOf(f.File))) { Error($"frame {key}: image {f.File} is missing"); continue; }
            try
            {
                var image = pack.LoadImage(f.File);
                if (image.Width != f.Width || image.Height != f.Height) Error($"frame {key}: {f.File} is {image.Width}x{image.Height}, frames.json says {f.Width}x{f.Height}");
                if (image.IsIndexed)
                {
                    if (image.Palette!.Length != 16) Error($"frame {key}: {f.File} has {image.Palette.Length} palette entries, expected 16 (slot x 4 + pattern value)");
                }
                else if (!layer) Error($"frame {key}: {f.File} must be an indexed image");
            }
            catch (Exception e) when (e is FormatException or NotSupportedException or IOException)
            {
                Error($"frame {key}: {f.File} cannot be read: {e.Message}");
            }
        }
        foreach (var (key, animation) in pack.Animations.Animations)
        {
            if (!FrameNames.IsLayoutId(key)) { Error($"animations.json: '{key}' is not a layout id (like fx.17)"); continue; }
            if (!LayoutKnown(key) && below != null) Warn($"animation {key}: no pack below has picture {key}, so it never shows");
            if (animation.End is not (Animation.Loop or Animation.Hold)) Error($"animation {key}: end must be \"loop\" or \"hold\", not \"{animation.End}\"");
            if (animation.Frames.Count == 0) Error($"animation {key}: no frames");
            foreach (var f in animation.Frames)
            {
                if (f.Ticks < 1) Error($"animation {key}: frame {f.Image} lasts {f.Ticks} steps, at least 1 needed");
                bool known = f.Image == key || pack.Frames.Frames.ContainsKey(f.Image) || below?.FindImage(f.Image) != null;
                if (!known && (below != null || FrameNames.IsFreeName(f.Image))) Error($"animation {key}: image {f.Image} is in no pack");
            }
        }
        if (!layer && (pack.Backgrounds.Levels.Count > 0 || pack.Backgrounds.Screens.Count > 0)) Error("backgrounds.json is for layer packs only");
        var withPack = below == null ? null : new PackStack(below.Base, [.. below.Layers, pack]);
        foreach (var (level, picture) in pack.Backgrounds.Levels)
        {
            (int, int)? size = null;
            if (withPack?.Owner(AssetPack.LevelPath(level)) is { } owner)
            {
                var file = owner.LoadLevelFile(level);
                size = (file.Columns * 32, file.Rows * 32);
            }
            ValidateBackground(pack, withPack, $"level {level}", picture, size, Error, Warn);
        }
        foreach (var (screen, pictures) in pack.Backgrounds.Screens)
            foreach (var picture in pictures) ValidateBackground(pack, withPack, $"screen {screen}", picture, (512, 240), Error, Warn);
        foreach (int level in pack.LevelNumbers) ValidateLevel(pack, level, problems);
        foreach (int screen in pack.ScreenNumbers) ValidateScreen(pack, screen, problems);
        ValidateContent(pack, below, problems);
    }

    /// <summary>Game content (decision 0007): when the pack holds content files, the stack with it on top must load (scripts assemble, JSON reads).</summary>
    private static void ValidateContent(AssetPack pack, PackStack? below, List<PackProblem> problems)
    {
        if (!pack.Manifest.Files.Keys.Any(f => f.StartsWith("content/", StringComparison.Ordinal) || (f.StartsWith("levels/", StringComparison.Ordinal) && f.EndsWith(".tmj", StringComparison.Ordinal)))) return;
        var stack = below == null ? new PackStack(pack) : new PackStack(below.Base, [.. below.Layers, pack]);
        if (!ContentFiles.Has(stack) && !pack.Manifest.Files.Keys.Any(f => f.StartsWith("content/", StringComparison.Ordinal))) return;   // a pre-N7 base below: nothing to load the level onto
        if (!ContentFiles.Has(stack))
        {
            problems.Add(new PackProblem(ProblemSeverity.Error, $"content: {ContentFiles.Kinds} is in no pack"));
            return;
        }
        try
        {
            var notes = new List<string>();
            ContentFiles.Load(stack, notes);
            // Notes are about edits (snapped points, objects that never appear), so only a layer reports them.
            // Only for the levels this layer changes: its own maps, or placements in its additions.
            if (below != null)
                foreach (string note in notes)
                {
                    var m = System.Text.RegularExpressions.Regex.Match(note, @"^level (\d+):");
                    if (!m.Success || pack.Has($"levels/level{int.Parse(m.Groups[1].Value):D2}.tmj") || pack.Has(ContentAdditions.File))
                        problems.Add(new PackProblem(ProblemSeverity.Warning, $"content: {note}"));
                }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or FormatException)
        {
            problems.Add(new PackProblem(ProblemSeverity.Error, $"content: {e.Message}"));
        }
    }

    /// <summary>
    /// A background picture: listed, indexed with 16 entries, its scale 1-8 and (when known) the size of what it shows
    /// times the scale. A source that changed since (an edited level on top) is a warning: the tiles show instead.
    /// </summary>
    private static void ValidateBackground(AssetPack pack, PackStack? stack, string what, BackgroundPicture picture, (int Width, int Height)? size,
        Action<string> error, Action<string> warn)
    {
        if (picture.Scale is < 1 or > FrameEntry.MaxScale) { error($"backgrounds.json: {what}: scale {picture.Scale} is not 1-{FrameEntry.MaxScale}"); return; }
        if (!pack.Manifest.Files.ContainsKey(picture.File) || !File.Exists(pack.PathOf(picture.File))) { error($"backgrounds.json: {what}: image {picture.File} is missing"); return; }
        try
        {
            var image = pack.LoadImage(picture.File);
            if (!image.IsIndexed || image.Palette!.Length != 16) error($"backgrounds.json: {what}: {picture.File} must be indexed with 16 entries (palette x 4 + pattern value)");
            else if (size is var (w, h) && (image.Width != w * picture.Scale || image.Height != h * picture.Scale))
                error($"backgrounds.json: {what}: {picture.File} is {image.Width}x{image.Height}, expected {w * picture.Scale}x{h * picture.Scale}");
        }
        catch (Exception e) when (e is FormatException or NotSupportedException or IOException)
        {
            error($"backgrounds.json: {what}: {picture.File} cannot be read: {e.Message}");
        }
        if (stack == null) return;
        foreach (var (path, hash) in picture.Sources)
            if (stack.Owner(path)?.Manifest.Files.GetValueOrDefault(path) != hash)
                warn($"backgrounds.json: {what} was made from another {path}; the tiles show instead until it is made again");
    }

    /// <summary>CHR sheets: indexed, square, 128 px per scale step (the base pack: exactly 128).</summary>
    private static void ValidateChrSheets(AssetPack pack, Action<string> error)
    {
        foreach (string path in pack.Manifest.Files.Keys.Where(AssetPack.IsChrSheet))
        {
            if (!File.Exists(pack.PathOf(path))) continue;   // reported above
            try
            {
                var image = pack.LoadImage(path);
                int scale = image.Width / ChrSheetSize;
                if (!image.IsIndexed) error($"{path} must be an indexed image (pixel value 0-3)");
                else if (image.Width != image.Height || image.Width % ChrSheetSize != 0 || scale is < 1 or > FrameEntry.MaxScale)
                    error($"{path} is {image.Width}x{image.Height}, expected a square of 128 x 1-{FrameEntry.MaxScale}");
                else if (!pack.Manifest.IsLayer && scale != 1) error($"{path} is {image.Width}x{image.Height}; the base pack's sheets are 128x128");
            }
            catch (Exception e) when (e is FormatException or NotSupportedException or IOException)
            {
                error($"{path} cannot be read: {e.Message}");
            }
        }
    }

    /// <summary>Side of a CHR sheet at scale 1 (16 x 16 tiles of 8 px).</summary>
    public const int ChrSheetSize = 128;

    private static void ValidatePalettes(PalettesFile pal, Action<string> error)
    {
        if (pal.SystemColors.Count != 64) error($"palettes.json: {pal.SystemColors.Count} system colours, expected 64");
        else
            for (int i = 0; i < 64; i++)
                if (!IsColor(pal.SystemColors[i])) { error($"palettes.json: system colour {i} is not #RRGGBB"); break; }
        for (int i = 0; i < pal.Screens.Count; i++)
            if (pal.Screens[i].Count != 32 || pal.Screens[i].Any(c => c is < 0 or > 63))
                error($"palettes.json: screen palette {i} must hold 32 entries of 0-63");
        foreach (var (name, v) in pal.SpriteVariants)
            if (v.Slot is < 0 or > 3 || v.Colors.Count != 3 || v.Colors.Any(c => c is < 0 or > 63))
                error($"palettes.json: sprite variant {name} needs slot 0-3 and 3 colours of 0-63");
    }

    private static void ValidateScreen(AssetPack pack, int number, List<PackProblem> problems)
    {
        void Error(string m) => problems.Add(new PackProblem(ProblemSeverity.Error, $"screen {number}: {m}"));
        ScreenFile file;
        try
        {
            file = pack.LoadScreenFile(number);
        }
        catch (Exception e) when (e is FormatException or IOException)
        {
            Error($"cannot be read: {e.Message}");
            return;
        }
        if (file.Screen != number) Error($"screenNN.json says screen {file.Screen}");
        if (file.PaletteNumber < 0 || file.PaletteNumber >= pack.Palettes.Screens.Count) Error($"palette {file.PaletteNumber} does not exist");
        try
        {
            if (System.Convert.FromBase64String(file.Nametables).Length != 2048) Error("the nametables must be 2048 bytes");
        }
        catch (FormatException)
        {
            Error("the nametables are not valid base64");
        }
        if (!pack.Manifest.Files.ContainsKey(file.Image)) { Error($"{file.Image} is not part of the pack"); return; }
        try
        {
            var image = pack.LoadImage(file.Image);
            if (image.Width != 256 || image.Height != 240) Error($"{file.Image} is {image.Width}x{image.Height}, expected 256x240");
        }
        catch (Exception e) when (e is FormatException or NotSupportedException or IOException)
        {
            Error($"{file.Image} cannot be read: {e.Message}");
        }
    }

    private static void ValidateLevel(AssetPack pack, int number, List<PackProblem> problems)
    {
        void Error(string m) => problems.Add(new PackProblem(ProblemSeverity.Error, $"level {number}: {m}"));
        LevelFile file;
        LevelGrid grid;
        try
        {
            grid = pack.LoadLevel(number, out file);
        }
        catch (Exception e) when (e is FormatException or IOException or KeyNotFoundException or NullReferenceException or InvalidOperationException)
        {
            Error($"cannot be read: {e.Message}");
            return;
        }
        if (file.Level != number) Error($"levelNN.json says level {file.Level}");
        if (file.Blocks.Count is < 1 or > 256) Error($"{file.Blocks.Count} blocks");
        for (int b = 0; b < file.Blocks.Count; b++)
        {
            var block = file.Blocks[b];
            if (block.Tiles.Count != 16 || block.Tiles.Any(t => t is < 0 or > 255) || block.Colours is < 0 or > 255) { Error($"block {b} is malformed"); break; }
        }
        int maxBlock = 0;
        for (int r = 0; r < file.Rows; r++)
            for (int c = 0; c < file.Columns; c++) maxBlock = Math.Max(maxBlock, grid.BlockAt(c, r));
        if (maxBlock >= file.Blocks.Count) Error($"the map uses block {maxBlock} but only {file.Blocks.Count} are defined");
        int triggerCount = file.Vertical ? file.Rows : file.Columns;
        if (file.Triggers.Count != triggerCount) Error($"{file.Triggers.Count} triggers, expected {triggerCount}");
        if (file.Triggers.Count > 0 && file.Triggers.Max() >= file.Objects.Count) Error("a trigger points past the object list");
        if (file.PaletteNumber < 0 || file.PaletteNumber >= pack.Palettes.Screens.Count) Error($"palette {file.PaletteNumber} does not exist");
        foreach (string path in new[] { file.Map, file.Tileset })
            if (!pack.Manifest.Files.ContainsKey(path)) Error($"{path} is not part of the pack");
        try
        {
            var tileset = pack.LoadImage(file.Tileset);
            int needed = (file.Blocks.Count + TiledMap.TilesetColumns - 1) / TiledMap.TilesetColumns * 32;
            if (tileset.Width != TiledMap.TilesetColumns * 32 || tileset.Height != needed) Error($"{file.Tileset} is {tileset.Width}x{tileset.Height}, expected {TiledMap.TilesetColumns * 32}x{needed}");
        }
        catch (Exception e) when (e is FormatException or NotSupportedException or IOException)
        {
            Error($"{file.Tileset} cannot be read: {e.Message}");
        }
    }

    private static bool IsColor(string s) => s.Length == 7 && s[0] == '#' && s[1..].All(Uri.IsHexDigit);
}

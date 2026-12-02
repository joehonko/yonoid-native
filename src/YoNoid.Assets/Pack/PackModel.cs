using System.Text.Json;
using System.Text.Json.Serialization;

namespace YoNoid.Assets.Pack;

/// <summary>JSON settings shared by every pack file: camelCase, indented, sorted maps, so a regenerated pack is byte-identical.</summary>
public static class PackJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}

/// <summary>manifest.json: what this pack is and the SHA-256 of every other file in it.</summary>
public sealed class Manifest
{
    public const int CurrentFormat = 1;

    public int Format { get; set; } = CurrentFormat;
    public string Generator { get; set; } = "";
    /// <summary>A short name for the pack (layers: shown when loading). Optional.</summary>
    public string? Name { get; set; }
    /// <summary>True for a layer pack: it sits on top of the base pack and only holds what it adds or replaces (<see cref="PackStack"/>). Absent for the base pack.</summary>
    public bool? Layer { get; set; }
    [JsonIgnore] public bool IsLayer => Layer == true;
    /// <summary>CRC32 of the source ROM as 8 hex digits, or null for packs not made from a ROM (redrawn art, new content).</summary>
    public string? SourceRomCrc32 { get; set; }
    /// <summary>Pack-relative path (forward slashes) to lowercase hex SHA-256.</summary>
    public SortedDictionary<string, string> Files { get; set; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, int> Counts { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Things the converter could not or chose not to export, with the reason (garbage pointers, screens needing run-time palettes ...).</summary>
    public List<SkippedItem> Skipped { get; set; } = [];
}

public sealed class SkippedItem
{
    public string What { get; set; } = "";
    public string Reason { get; set; } = "";
}

/// <summary>palettes.json.</summary>
public sealed class PalettesFile
{
    /// <summary>The 64 system colours as "#RRGGBB".</summary>
    public List<string> SystemColors { get; set; } = [];
    /// <summary>The original's screen palettes: 16 background then 16 sprite entries, each a system colour index 0-63.</summary>
    public List<List<int>> Screens { get; set; } = [];
    /// <summary>Named replacements for entries 1-3 of one sprite palette slot (the player's flashes, for example).</summary>
    public SortedDictionary<string, SpriteVariant> SpriteVariants { get; set; } = new(StringComparer.Ordinal);
    public List<CycleRule> Cycling { get; set; } = [];

    public int Rgb(int systemIndex) => System.Convert.ToInt32(SystemColors[systemIndex].TrimStart('#'), 16);
}

public sealed class SpriteVariant
{
    /// <summary>Sprite palette slot 0-3.</summary>
    public int Slot { get; set; }
    /// <summary>System colour indices for the slot's entries 1-3.</summary>
    public List<int> Colors { get; set; } = [];
}

/// <summary>A level's run-time colour cycling of background palette entries, recorded as data.</summary>
public sealed class CycleRule
{
    public int Level { get; set; }
    /// <summary>Background palette entries (0-15) that change.</summary>
    public List<int> Entries { get; set; } = [];
    public int PeriodFrames { get; set; }
    public string Description { get; set; } = "";
}

/// <summary>frames.json: every sprite frame image by key (see <see cref="FrameKey"/>), and the pieces of every layout.</summary>
public sealed class FramesFile
{
    /// <summary>The pieces of each layout (<see cref="FrameKey.LayoutId"/>) in drawing order, first on top, so a renderer can clip, cut and prioritise exactly like the original. They do not depend on the CHR banks.</summary>
    public SortedDictionary<string, List<FramePiece>> Layouts { get; set; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, FrameEntry> Frames { get; set; } = new(StringComparer.Ordinal);
}

public sealed class FrameEntry
{
    /// <summary>Pack-relative PNG path. Several keys can share one file.</summary>
    public string File { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    /// <summary>Where the object's own (X, Y) lies inside the image, in image pixels from the top left.</summary>
    public int OriginX { get; set; }
    public int OriginY { get; set; }
    /// <summary>Image pixels per game pixel (1-8; absent = 1). A 4x image of a 16x32 picture is 64x128 with its origin times 4.</summary>
    public int? Scale { get; set; }
    /// <summary>Layer images: the whole image is drawn behind the background (absent = only when the object says so).</summary>
    public bool? Behind { get; set; }

    [JsonIgnore] public int ScaleOrOne => Scale ?? 1;
    public const int MaxScale = 8;
}

/// <summary>Names a layer pack may use for images in frames.json besides full frame keys.</summary>
public static class FrameNames
{
    /// <summary>A layout id like <c>fx.17</c> or <c>ls0a.85</c>: the image replaces that picture whatever CHR banks are in force.</summary>
    public static bool IsLayoutId(string text) => System.Text.RegularExpressions.Regex.IsMatch(text, "^(fx|ls[0-9a-f]{2})\\.[0-9a-f]{2}$");

    /// <summary>A free image name (lowercase letters, digits, '.', '-', '_'), e.g. <c>noid.walk.2b</c>, for images only animations refer to.</summary>
    public static bool IsFreeName(string text) => !IsLayoutId(text) && System.Text.RegularExpressions.Regex.IsMatch(text, "^[a-z0-9][a-z0-9._-]*$");
}

/// <summary>One 8x16 sprite piece. Offsets are from the object's position: the piece's top left is at (object X + Dx, object Y + Dy).</summary>
public sealed class FramePiece
{
    public int Dx { get; set; }
    public int Dy { get; set; }
    public int Tile { get; set; }
    /// <summary>Sprite palette slot 0-3.</summary>
    public int Slot { get; set; }
    public bool FlipX { get; set; }
    public bool FlipY { get; set; }
    public bool Behind { get; set; }
}

/// <summary>
/// A frame key: <c>fx.17@25-3</c> or <c>ls0a.85@25-3</c>. The layout is the original's picture number in hex
/// ("fx" = fixed pictures $00-$7B, "ls&lt;set&gt;" = the per-level set of pictures $80-$FF, set number in hex), the
/// two numbers after @ are the sprite and background CHR banks the image was drawn with (odd tiles of 8x16 sprites
/// come from the background bank).
/// </summary>
public readonly record struct FrameKey(bool Fixed, int Set, int Picture, int SpriteBank, int BackgroundBank)
{
    /// <summary>The key without the banks, e.g. <c>fx.17</c>: names the layout whose pieces are in <see cref="FramesFile.Layouts"/>.</summary>
    public string LayoutId => $"{(Fixed ? "fx" : "ls" + Set.ToString("x2"))}.{Picture:x2}";

    public override string ToString() =>
        $"{(Fixed ? "fx" : "ls" + Set.ToString("x2"))}.{Picture:x2}@{SpriteBank}-{BackgroundBank}";

    public static bool TryParse(string text, out FrameKey key)
    {
        key = default;
        int at = text.IndexOf('@'), dot = text.IndexOf('.');
        if (at < 0 || dot < 0 || dot > at) return false;
        string layout = text[..dot];
        var banks = text[(at + 1)..].Split('-');
        if (banks.Length != 2 || !int.TryParse(banks[0], out int sb) || !int.TryParse(banks[1], out int bb)) return false;
        if (!int.TryParse(text[(dot + 1)..at], System.Globalization.NumberStyles.HexNumber, null, out int picture)) return false;
        bool isFixed = layout == "fx";
        int set = 0;
        if (!isFixed && (!layout.StartsWith("ls") || !int.TryParse(layout[2..], System.Globalization.NumberStyles.HexNumber, null, out set))) return false;
        key = new FrameKey(isFixed, set, picture, sb, bb);
        return key.ToString() == text;
    }
}

/// <summary>
/// animations.json (layer packs): extra frames for pictures, as data. The original shows one picture for as long as its
/// logic keeps it; an animation splits that time into several images. Keyed by layout id (<c>fx.17</c>).
/// </summary>
public sealed class AnimationsFile
{
    public SortedDictionary<string, Animation> Animations { get; set; } = new(StringComparer.Ordinal);
}

public sealed class Animation
{
    /// <summary>The images in order. An image named like the animation's own key (e.g. <c>fx.17</c>) is the picture as drawn without the animation.</summary>
    public List<AnimationFrame> Frames { get; set; } = [];
    /// <summary>After the last frame: <c>loop</c> (start again) or <c>hold</c> (stay on the last).</summary>
    public string End { get; set; } = Loop;

    public const string Loop = "loop", Hold = "hold";

    /// <summary>The frame shown <paramref name="elapsed"/> logic steps after the object switched to this picture (0 = the first step).</summary>
    public AnimationFrame FrameAt(int elapsed)
    {
        int total = Frames.Sum(f => f.Ticks);
        if (End == Hold && elapsed >= total) return Frames[^1];
        int t = total > 0 ? elapsed % total : 0;
        foreach (var f in Frames)
        {
            if (t < f.Ticks) return f;
            t -= f.Ticks;
        }
        return Frames[^1];
    }
}

public sealed class AnimationFrame
{
    /// <summary>A frames.json key (layout id, frame key or free name) of this pack or one below.</summary>
    public string Image { get; set; } = "";
    /// <summary>How many logic steps it shows (1 or more).</summary>
    public int Ticks { get; set; } = 1;
}

/// <summary>
/// backgrounds.json (layer packs, N10): whole background pictures drawn instead of the tiles, so art can run across
/// tile edges (the smoothed art, decision 0009, or a hand-painted level). A picture is used for a band showing that
/// level or screen with that CHR bank, while the files it was made from are unchanged; cells the game changes while
/// playing still come from the tile sheets.
/// </summary>
public sealed class BackgroundsFile
{
    /// <summary>Per level number: its picture, the whole level map (level pixels x scale).</summary>
    public SortedDictionary<int, BackgroundPicture> Levels { get; set; } = [];
    /// <summary>Per screen number: its pictures (one per CHR bank), both nametable pages side by side (512 x 240 x scale).</summary>
    public SortedDictionary<int, List<BackgroundPicture>> Screens { get; set; } = [];
}

public sealed class BackgroundPicture
{
    /// <summary>Pack-relative PNG: indexed with 16 entries, pixel = background palette x 4 + pattern value (value 0 = the background colour).</summary>
    public string File { get; set; } = "";
    /// <summary>The background CHR bank the picture shows; bands drawn with another bank use the tiles.</summary>
    public int Bank { get; set; }
    /// <summary>Image pixels per game pixel (1-8).</summary>
    public int Scale { get; set; } = 1;
    /// <summary>Pack-relative files the picture was made from, with their SHA-256: it is only used while the pack that holds each one (top-most) has that hash.</summary>
    public SortedDictionary<string, string> Sources { get; set; } = new(StringComparer.Ordinal);
}

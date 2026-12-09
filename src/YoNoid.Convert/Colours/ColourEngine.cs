namespace YoNoid.Converter.Colours;

/// <summary>
/// One rule of a colour table: pixels of palette shade <see cref="Shade"/> (slot x 4 + value, as in the frame images)
/// that meet <see cref="When"/> get the colour <see cref="Rgb"/> (0xRRGGBB) and belong to the body part <see cref="Part"/>.
/// A table's rules are tried in order, the first match wins. <see cref="Flat"/> parts (outlines, eyes, small details)
/// get no light and shadow in the Shaded look.
/// </summary>
public sealed record ColourRule(int Shade, string Part, int Rgb, Func<PixelInfo, bool>? When = null, bool Flat = false);

/// <summary>
/// What the rules can ask about a pixel, from a small analysis of its frame. Rows are relative to the frame's drawn
/// area (0 = its top row, 1 = its bottom row), so one rule fits every picture of a character whatever the image size.
/// </summary>
public sealed class PixelInfo
{
    /// <summary>0 top .. 1 bottom of the frame's drawn area.</summary>
    public double Row;
    /// <summary>0 left .. 1 right of the frame's drawn area (facing is part of the picture, so use with care).</summary>
    public double Column;
    /// <summary>The pixel's blob (same shade, 4-connected), numbered from 1 per frame.</summary>
    public int Blob;
    /// <summary>Part of the table's anchor (e.g. Noid's face): the largest blob of pixels its selector picks.</summary>
    public bool InAnchor;
    /// <summary>Position in the anchor's bounding box (0 top/left .. 1 bottom/right; outside it below 0 or above 1); NaN without an anchor.</summary>
    public double AnchorRow = double.NaN, AnchorColumn = double.NaN;
    /// <summary>The pixel's place in the image, and the anchor's box in image pixels (all -1 without an anchor), for rules counted in pixels.</summary>
    public int X, Y, AnchorTop = -1, AnchorBottom = -1, AnchorLeft = -1, AnchorRight = -1;
    public bool HasAnchor => AnchorBottom >= 0;
    /// <summary>Top row of this pixel's blob (same shade, 4-connected), 0..1.</summary>
    public double BlobTop;
    /// <summary>Bottom row of this pixel's blob, 0..1.</summary>
    public double BlobBottom;
    public int BlobSize;
    /// <summary>The blob borders a transparent pixel (or the image edge).</summary>
    public bool BlobTouchesEmpty;
    /// <summary>All pixels of this pixel's blob (N17), for rules about the whole blob.</summary>
    public IReadOnlyList<PixelInfo> BlobMembers = [];
    public bool BlobAny(Func<PixelInfo, bool> test) => BlobMembers.Any(test);
    /// <summary>All pixels of the frame (N17), for rules about the whole picture.</summary>
    public IReadOnlyList<PixelInfo> FramePixels = [];
    /// <summary>Part of a horizontal run of 6 or more pixels of this shade.</summary>
    public bool InLongRun;
    /// <summary>Within 2 rows of a row that has such a run.</summary>
    public bool InHarpoonBand;
    /// <summary>Left or right of every pixel of the other shades.</summary>
    public bool OutsideBody;
    /// <summary>
    /// The pixel's segment (N9): the area its outlines enclose, i.e. 4-connected pixels of any shade but the dark
    /// value 3 of each slot (the outline colour), numbered from 1; 0 for outline pixels. Many characters are drawn in one
    /// light colour and white, so their parts (helmet, jersey, trousers) are told apart by the lines between them.
    /// </summary>
    public int Segment;
    public int SegmentSize;
    /// <summary>The most common shade of the segment (a highlight inside a coloured area, or a part of its own).</summary>
    public int SegmentMain;
    /// <summary>The segment's box, relative to the drawn area like <see cref="Row"/> and <see cref="Column"/> (0 for outline pixels).</summary>
    public double SegmentTop, SegmentBottom, SegmentLeft, SegmentRight;
    /// <summary>The segment's box in image pixels (to compare with the anchor's box).</summary>
    public int SegmentTopY, SegmentBottomY, SegmentLeftX, SegmentRightX;
    /// <summary>The segment's box overlaps the anchor's columns (false without an anchor).</summary>
    public bool SegmentUnderAnchor => HasAnchor && Segment != 0 && SegmentRightX >= AnchorLeft && SegmentLeftX <= AnchorRight;
    /// <summary>The layout id of the picture being coloured (e.g. <c>ls00.98</c>), for a rule that fits one pose only.</summary>
    public string Picture = "";
    /// <summary>The pixel's shade (slot x 4 + value).</summary>
    public int Value;
    /// <summary>This pixel borders a transparent pixel (or the image edge).</summary>
    public bool TouchesEmpty;
    /// <summary>Left, right, up, down; null = transparent or outside.</summary>
    public PixelInfo?[] Neighbours = [];

    public bool Touches(Func<PixelInfo, bool> test) => Neighbours.Any(n => n != null && test(n));

    /// <summary>A neighbour of shade <paramref name="shade"/>.</summary>
    public bool Touches(int shade) => Neighbours.Any(n => n != null && n.Value == shade);
}

/// <summary>
/// A character's colour table (N8 step 7): the pictures it colours (layout ids, or prefixes ending in '*') and its
/// rules. <see cref="Colour"/> turns one indexed frame image into full colour, Natural or Shaded. A fixed picture can
/// show another character in another level (its pieces come from the level's sprite bank: <c>fx.68</c> is the harpoon
/// sailor in level 1, a horn player in level 4); such a table names its <paramref name="levels"/> and colours only the
/// frames drawn with those levels' sprite banks (N9).
/// </summary>
public sealed class ColourTable(string name, int level, string[] pictures, ColourRule[] rules, Func<PixelInfo, bool>? anchor = null, int[]? levels = null, bool anchorBySegment = false, int[]? spriteBanks = null, int? previewScreen = null)
{
    /// <summary>Shown when a pixel's shade has no rule (the generator reports it; a finished table has none).</summary>
    public const int Uncovered = unchecked((int)0xFFFF00FF);

    public string Name => name;
    /// <summary>The first level the character appears in: its colours and CHR banks are used for the preview's original look.</summary>
    public int Level => level;
    /// <summary>The screen palette the preview draws the original look with, for a scene outside the levels (null: the level's).</summary>
    public int? PreviewScreen => previewScreen;
    public IReadOnlyList<string> Pictures => pictures;
    public IReadOnlyList<ColourRule> Rules => rules;

    /// <summary>The same table with each rule passed through <paramref name="change"/> (sample sheets try other colours, N17).</summary>
    public ColourTable WithRules(Func<ColourRule, ColourRule> change) =>
        new(name, level, pictures, [.. rules.Select(change)], anchor, levels, anchorBySegment, spriteBanks, previewScreen);

    /// <summary>The levels whose sprite banks this table is limited to; null = every bank. Scenes outside the levels (the
    /// pizza contest) name their sprite banks instead (<c>spriteBanks</c>).</summary>
    public IReadOnlyList<int>? Levels => levels;

    public bool Covers(string layoutId) => pictures.Any(p => YoNoid.Assets.Pack.ArtTools.Matches(layoutId, p));

    /// <summary>The frame is one of this table's pictures, drawn with a sprite bank of its levels (if limited); <paramref name="spriteBank"/> gives a level's sprite bank.</summary>
    public bool Covers(YoNoid.Assets.Pack.FrameKey key, Func<int, int> spriteBank) =>
        Covers(key.LayoutId) && (levels == null || levels.Any(l => spriteBank(l) == key.SpriteBank))
        && (spriteBanks == null || spriteBanks.Contains(key.SpriteBank));

    /// <summary>
    /// The frame (<paramref name="w"/> x <paramref name="h"/>, pixel = shade, 0 transparent) in full colour as ARGB
    /// (0 = transparent); <paramref name="uncovered"/> counts pixels no rule matched (drawn <see cref="Uncovered"/>).
    /// </summary>
    public int[] Colour(int w, int h, byte[] shades, bool shaded, out int uncovered, string picture = "")
    {
        var part = new int[w * h];            // rule index + 1, 0 = transparent / not covered
        var info = Analyse(w, h, shades);
        foreach (var p in info)
            if (p != null) p.Picture = picture;
        if (anchor != null) Anchor(w, info, anchor, anchorBySegment);
        uncovered = 0;
        for (int i = 0; i < part.Length; i++)
        {
            int v = shades[i];
            if (v == 0) continue;
            for (int r = 0; r < rules.Length; r++)
                if (rules[r].Shade == v && (rules[r].When == null || rules[r].When!(info[i]!)))
                {
                    part[i] = r + 1;
                    break;
                }
        }
        var px = new int[part.Length];
        for (int i = 0; i < part.Length; i++)
            if (part[i] != 0) px[i] = unchecked((int)0xFF000000) | rules[part[i] - 1].Rgb;
            else if (shades[i] != 0)
            {
                px[i] = Uncovered;
                uncovered++;
            }
        return shaded ? Shade(w, h, shades, part, px) : px;
    }

    // Light from the top left. Each part is treated as a rounded form: its own edges facing the light get lighter,
    // edges facing away darker; the whole silhouette adds a softer overall form. Four tones per part.
    private int[] Shade(int w, int h, byte[] shades, int[] part, int[] px)
    {
        var all = Blur(w, h, i => shades[i] != 0 ? 1 : 0, 3);
        var outPx = (int[])px.Clone();
        var byPart = new Dictionary<int, double[]>();
        const double lx = -0.6, ly = -0.8;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x, p = part[i];
                if (p == 0 || rules[p - 1].Flat) continue;
                if (!byPart.TryGetValue(p, out var m)) byPart[p] = m = Blur(w, h, j => part[j] == p ? 1 : 0, 2);
                double Grad(double[] d, out double gy)
                {
                    double At(int xx, int yy) => xx < 0 || yy < 0 || xx >= w || yy >= h ? 0 : d[yy * w + xx];
                    gy = At(x, y + 1) - At(x, y - 1);
                    return At(x + 1, y) - At(x - 1, y);
                }
                double gx1 = Grad(m, out double gy1), gx2 = Grad(all, out double gy2);
                // Outward normal = minus the gradient; lit when it points towards the light.
                double light = -(gx1 * lx + gy1 * ly) + 0.6 * -(gx2 * lx + gy2 * ly);
                int tone = light > 0.22 ? 1 : light < -0.38 ? -2 : light < -0.16 ? -1 : 0;
                if (tone != 0) outPx[i] = Tone(px[i], tone);
            }
        return outPx;
    }

    private static double[] Blur(int w, int h, Func<int, int> mask, int r)
    {
        var d = new double[w * h];
        int n = (2 * r + 1) * (2 * r + 1);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double s = 0;
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx >= 0 && yy >= 0 && xx < w && yy < h) s += mask(yy * w + xx);
                    }
                d[y * w + x] = s / n;
            }
        return d;
    }

    /// <summary>Lighter tones warm up a little, darker ones lean towards blue-violet (the usual pixel-art hue shift).</summary>
    private static int Tone(int argb, int tone)
    {
        double r = (argb >> 16 & 255) / 255.0, g = (argb >> 8 & 255) / 255.0, b = (argb & 255) / 255.0;
        if (tone > 0)
        {
            r += (1 - r) * 0.35;
            g += (1 - g) * 0.30;
            b += (1 - b) * 0.22;
        }
        else
        {
            double k = tone == -1 ? 0.74 : 0.55;
            r *= k * 0.96;
            g *= k * 0.97;
            b = b * k + (tone == -1 ? 0.03 : 0.05);
        }
        static int C(double v) => (int)Math.Round(Math.Clamp(v, 0, 1) * 255);
        return unchecked((int)0xFF000000) | C(r) << 16 | C(g) << 8 | C(b);
    }

    /// <summary>
    /// Rules can be placed relative to a part of the frame rather than the whole drawn area (Noid's eyes and mouth
    /// relative to his face, whatever his ears and pose do): the anchor is the blob (or with <paramref name="bySegment"/>
    /// the segment) with the most pixels the selector picks.
    /// </summary>
    private static void Anchor(int w, PixelInfo?[] info, Func<PixelInfo, bool> select, bool bySegment)
    {
        int Of(PixelInfo p) => bySegment ? p.Segment : p.Blob;
        var counts = new Dictionary<int, int>();
        foreach (var p in info)
            if (p != null && select(p) && (!bySegment || p.Segment != 0)) counts[Of(p)] = counts.GetValueOrDefault(Of(p)) + 1;
        if (counts.Count == 0) return;
        int blob = counts.OrderByDescending(c => c.Value).ThenBy(c => c.Key).First().Key;
        int top = int.MaxValue, bottom = -1, left = int.MaxValue, right = -1;
        for (int i = 0; i < info.Length; i++)
            if (info[i] is { } q && Of(q) == blob)
            {
                top = Math.Min(top, i / w); bottom = Math.Max(bottom, i / w);
                left = Math.Min(left, i % w); right = Math.Max(right, i % w);
            }
        for (int i = 0; i < info.Length; i++)
        {
            if (info[i] is not { } p) continue;
            p.InAnchor = Of(p) == blob;
            (p.AnchorTop, p.AnchorBottom, p.AnchorLeft, p.AnchorRight) = (top, bottom, left, right);
            p.AnchorRow = bottom > top ? (i / w - top) / (double)(bottom - top) : 0;
            p.AnchorColumn = right > left ? (i % w - left) / (double)(right - left) : 0;
        }
    }

    private static PixelInfo?[] Analyse(int w, int h, byte[] shades)
    {
        int top = h, bottom = 0, left = w, right = 0;
        for (int i = 0; i < shades.Length; i++)
            if (shades[i] != 0)
            {
                top = Math.Min(top, i / w);
                bottom = Math.Max(bottom, i / w);
                left = Math.Min(left, i % w);
                right = Math.Max(right, i % w);
            }
        double Rel(int y) => bottom > top ? (y - top) / (double)(bottom - top) : 0;
        var info = new PixelInfo?[w * h];
        var blob = new int[w * h];
        var size = new List<int> { 0 };
        var minY = new List<int> { 0 };
        var maxY = new List<int> { 0 };
        var touches = new List<bool> { false };
        var stack = new Stack<int>();
        for (int s = 0; s < w * h; s++)
        {
            if (shades[s] == 0 || blob[s] != 0) continue;
            int id = size.Count, count = 0, my = h, xy = 0;
            bool t = false;
            stack.Push(s);
            blob[s] = id;
            while (stack.Count > 0)
            {
                int i = stack.Pop(), x = i % w, y = i / w;
                count++;
                my = Math.Min(my, y);
                xy = Math.Max(xy, y);
                foreach (var (xx, yy) in new[] { (x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1) })
                {
                    if (xx < 0 || yy < 0 || xx >= w || yy >= h)
                    {
                        t = true;
                        continue;
                    }
                    int j = yy * w + xx;
                    if (shades[j] == 0) t = true;
                    else if (shades[j] == shades[s] && blob[j] == 0)
                    {
                        blob[j] = id;
                        stack.Push(j);
                    }
                }
            }
            size.Add(count);
            minY.Add(my);
            maxY.Add(xy);
            touches.Add(t);
        }
        // Long horizontal runs and the rows they are on; per shade, the body's columns (pixels of the other shades).
        var longRun = new bool[w * h];
        var bandRow = new bool[h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w;)
            {
                int v = shades[y * w + x], e = x;
                while (e < w && shades[y * w + e] == v) e++;
                if (v != 0 && e - x >= 6)
                {
                    for (int k = x; k < e; k++) longRun[y * w + k] = true;
                    bandRow[y] = true;
                }
                x = e;
            }
        var bodyL = new int[16];
        var bodyR = new int[16];
        for (int v = 0; v < 16; v++)
        {
            bodyL[v] = w;
            bodyR[v] = -1;
            for (int j = 0; j < w * h; j++)
                if (shades[j] != 0 && shades[j] != v)
                {
                    bodyL[v] = Math.Min(bodyL[v], j % w);
                    bodyR[v] = Math.Max(bodyR[v], j % w);
                }
        }
        for (int i = 0; i < w * h; i++)
        {
            if (shades[i] == 0) continue;
            int x = i % w, y = i / w, v = shades[i] & 15;
            bool band = false;
            for (int dy = -2; dy <= 2; dy++)
                if (y + dy >= 0 && y + dy < h && bandRow[y + dy]) band = true;
            info[i] = new PixelInfo
            {
                Row = Rel(y), X = x, Y = y, Blob = blob[i], Column = right > left ? (x - left) / (double)(right - left) : 0,
                BlobTop = Rel(minY[blob[i]]), BlobBottom = Rel(maxY[blob[i]]), BlobSize = size[blob[i]], BlobTouchesEmpty = touches[blob[i]],
                InLongRun = longRun[i], InHarpoonBand = band, OutsideBody = x < bodyL[v] || x > bodyR[v],
                Value = shades[i],
            };
        }
        for (int i = 0; i < w * h; i++)
        {
            if (info[i] is not { } p) continue;
            int x = i % w, y = i / w;
            PixelInfo? At(int xx, int yy) => xx < 0 || yy < 0 || xx >= w || yy >= h ? null : info[yy * w + xx];
            p.Neighbours = [At(x - 1, y), At(x + 1, y), At(x, y - 1), At(x, y + 1)];
            p.TouchesEmpty = p.Neighbours.Any(n => n == null);
        }
        // Each blob's members (N17: rules about a whole blob, e.g. one white patch is all face or all eye).
        foreach (var g in info.OfType<PixelInfo>().GroupBy(p => p.Blob))
        {
            var members = g.ToList();
            foreach (var m in members) m.BlobMembers = members;
        }
        var all = info.OfType<PixelInfo>().ToList();
        foreach (var p in all) p.FramePixels = all;
        // Segments: areas between the outlines (any shade but value 3, 4-connected).
        static bool Inside(PixelInfo? p) => p != null && (p.Value & 3) != 3;
        int segments = 0;
        for (int s = 0; s < w * h; s++)
        {
            if (!Inside(info[s]) || info[s]!.Segment != 0) continue;
            var members = new List<PixelInfo>();
            info[s]!.Segment = ++segments;
            stack.Push(s);
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                members.Add(info[i]!);
                foreach (var n in info[i]!.Neighbours)
                    if (Inside(n) && n!.Segment == 0)
                    {
                        n.Segment = segments;
                        stack.Push(n.Y * w + n.X);
                    }
            }
            double st = Rel(members.Min(m => m.Y)), sb = Rel(members.Max(m => m.Y));
            double sl = members.Min(m => m.Column), sr = members.Max(m => m.Column);
            int ty = members.Min(m => m.Y), by = members.Max(m => m.Y), lx = members.Min(m => m.X), rx = members.Max(m => m.X);
            int main = members.GroupBy(m => m.Value).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key;
            foreach (var m in members)
            {
                m.SegmentMain = main;
                (m.SegmentSize, m.SegmentTop, m.SegmentBottom, m.SegmentLeft, m.SegmentRight) = (members.Count, st, sb, sl, sr);
                (m.SegmentTopY, m.SegmentBottomY, m.SegmentLeftX, m.SegmentRightX) = (ty, by, lx, rx);
            }
        }
        return info;
    }
}

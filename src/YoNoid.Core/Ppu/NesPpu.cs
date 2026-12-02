namespace YoNoid.Core.Ppu;

/// <summary>
/// A small model of the NES picture hardware: two nametables with vertical mirroring (side by side),
/// palettes, 64 sprites of 8x16, and a per-line setup so mid-frame changes (scroll splits, CHR bank
/// switches, sprites off) can be reproduced. No timing and no CPU: the caller fills the state, then
/// renders. Output is either NES colour indices or RGB.
/// </summary>
public sealed class NesPpu
{
    public const int Width = 256;
    public const int Height = 240;
    public const int BankSize = 0x1000;
    public const int SpriteCount = 64;
    public const int MaxSpritesPerLine = 8;

    private readonly ReadOnlyMemory<byte> _chr;

    /// <summary>Two 1 KB nametables (960 tile bytes + 64 attribute bytes each). Logical nametables 2 and 3 mirror 0 and 1.</summary>
    public byte[] Nametables { get; } = new byte[0x800];

    /// <summary>Palette RAM: 16 background entries then 16 sprite entries, each a colour index 0-63. Rewrite entries to cycle colours.</summary>
    public byte[] Palette { get; } = new byte[32];

    /// <summary>Sprite memory: 64 sprites x (Y, tile, attributes, X). Y is one less than the top line the sprite is drawn on.</summary>
    public byte[] Oam { get; } = new byte[SpriteCount * 4];

    public LineSetup[] Lines { get; } = new LineSetup[Height];

    /// <summary>
    /// How many sprites are drawn on one line. The hardware shows 8 (the default, the original's flicker); an
    /// enhancement option raises it to <see cref="SpriteCount"/> so nothing drops out.
    /// </summary>
    public int SpriteLimit { get; set; } = MaxSpritesPerLine;

    /// <summary>Sprites cut at the top of the picture (null = off, the original's behaviour): see <see cref="SpriteOverride"/>.</summary>
    public SpriteOverride[]? TopCut { get; set; }

    /// <param name="chr">All CHR data (the cartridge's pattern memory), addressed in 4 KB banks.</param>
    public NesPpu(ReadOnlyMemory<byte> chr)
    {
        if (chr.Length < BankSize) throw new ArgumentException("CHR must hold at least one 4 KB bank.", nameof(chr));
        _chr = chr;
    }

    /// <summary>
    /// A write through the PPU's data port at a video memory address: nametables ($2000-$2FFF, vertical mirroring)
    /// or palette RAM ($3F00-$3FFF; entries $10/$14/$18/$1C are the same cells as $00/$04/$08/$0C). Pattern memory is
    /// ROM on this cartridge, so writes there are ignored.
    /// </summary>
    public void Write(int address, byte value)
    {
        address &= 0x3FFF;
        if (address >= 0x3F00)
        {
            int i = address & 0x1F;
            Palette[i] = value;
            if ((i & 0x13) == 0x10) Palette[i & 0x0F] = value;
            else if ((i & 0x13) == 0x00) Palette[i | 0x10] = value;
        }
        else if (address >= 0x2000) Nametables[(address & 0x400) | (address & 0x3FF)] = value;
    }

    /// <summary>
    /// Sets every line from <paramref name="startLine"/> down to the bottom of the picture. <c>YOffset</c> is the
    /// offset on the start line; each following line is one pixel row further down, wrapping to row 0 after tile row
    /// 29. As on the hardware, an offset of 240-255 (a "negative" scroll, e.g. the earthquake magic shaking around 0)
    /// first shows tile rows 30-31, the nametable's attribute bytes drawn as tiles, and wraps to row 0 after row 31.
    /// </summary>
    public void SetBand(int startLine, in LineSetup setup)
    {
        int offset = setup.YOffset & 0xFF;
        bool high = offset >= Height;
        for (int y = startLine; y < Height; y++)
        {
            Lines[y] = setup;
            Lines[y].YOffset = offset;
            offset++;
            if (offset == 0x100)
            {
                offset = 0;
                high = false;
            }
            else if (offset == Height && !high) offset = 0;
        }
    }

    /// <summary>Renders to RGB using a 64-entry system palette (0xRRGGBB values).</summary>
    public void Render(Span<int> rgb, ReadOnlySpan<int> systemPalette)
    {
        if (rgb.Length < Width * Height) throw new ArgumentException("Frame buffer too small.", nameof(rgb));
        if (systemPalette.Length < 64) throw new ArgumentException("System palette needs 64 colours.", nameof(systemPalette));
        Span<byte> indices = stackalloc byte[Width * Height];
        RenderIndexed(indices);
        for (int i = 0; i < Width * Height; i++) rgb[i] = systemPalette[indices[i]];
    }

    /// <summary>Renders to NES colour indices (0-63), 256x240.</summary>
    public void RenderIndexed(Span<byte> indices)
    {
        if (indices.Length < Width * Height) throw new ArgumentException("Frame buffer too small.", nameof(indices));
        Span<byte> bgValue = stackalloc byte[Width];   // 0-3 pattern value of the background pixel
        Span<byte> sprIndex = stackalloc byte[Width];  // palette entry (16-31) of the winning sprite pixel, 0 = none
        Span<bool> sprBehind = stackalloc bool[Width];
        Span<int> onLine = stackalloc int[SpriteCount];

        for (int y = 0; y < Height; y++)
        {
            var setup = Lines[y];
            var line = indices.Slice(y * Width, Width);
            DrawBackgroundLine(setup, bgValue, line);
            if (setup.BackgroundHidden || setup.HideLeftBackground)
            {
                // Hidden background pixels show the backdrop colour and count as transparent for sprite priority.
                int hide = setup.BackgroundHidden ? Width : 8;
                line[..hide].Fill((byte)(Palette[0] & 0x3F));
                bgValue[..hide].Clear();
            }
            if (!setup.SpritesEnabled) continue;

            int count = FindSpritesOnLine(y, onLine);
            if (count == 0) continue;
            sprIndex.Clear();
            // Lowest slot wins where sprites overlap, so draw in slot order and never overwrite.
            for (int s = 0; s < count; s++)
                DrawSpriteLine(onLine[s], y, setup, sprIndex, sprBehind);
            if (setup.HideLeftSprites) sprIndex[..8].Clear();
            var row = line;
            for (int x = 0; x < Width; x++)
                if (sprIndex[x] != 0 && !(sprBehind[x] && bgValue[x] != 0))
                    row[x] = (byte)(Palette[sprIndex[x]] & 0x3F);
        }
    }

    private void DrawBackgroundLine(in LineSetup setup, Span<byte> bgValue, Span<byte> row)
    {
        int tileRow = setup.YOffset >> 3, fineY = setup.YOffset & 7;
        int bankBase = BankBase(setup.BackgroundBank);
        var chr = _chr.Span;
        for (int x = 0; x < Width; x++)
        {
            int px = setup.ScrollX + x;
            int page = (setup.NametableX ^ (px >> 8)) & 1;
            int col = (px >> 3) & 31, fineX = px & 7;
            int nt = page * 0x400;
            int tile = Nametables[nt + tileRow * 32 + col];
            // Attribute byte covers a 4x4 tile area; each 2x2 quadrant inside it has two bits.
            byte attr = Nametables[nt + 0x3C0 + (tileRow >> 2) * 8 + (col >> 2)];
            int pal = (attr >> (((tileRow >> 1) & 1) * 4 + ((col >> 1) & 1) * 2)) & 3;
            int addr = bankBase + tile * 16 + fineY;
            int bit = 7 - fineX;
            int v = ((chr[addr] >> bit) & 1) | (((chr[addr + 8] >> bit) & 1) << 1);
            bgValue[x] = (byte)v;
            row[x] = (byte)(Palette[v == 0 ? 0 : pal * 4 + v] & 0x3F);
        }
    }

    /// <summary>Slot numbers (in OAM order) of the first <see cref="SpriteLimit"/> sprites that cover <paramref name="line"/>.</summary>
    private int FindSpritesOnLine(int line, Span<int> found)
    {
        int count = 0;
        for (int s = 0; s < SpriteCount && count < SpriteLimit; s++)
        {
            int top = (TopCut is { } tc && tc[s].Active ? tc[s].Y : Oam[s * 4]) + 1;
            if (line >= top && line < top + 16) found[count++] = s;
        }
        return count;
    }

    private void DrawSpriteLine(int slot, int line, in LineSetup setup, Span<byte> sprIndex, Span<bool> sprBehind)
    {
        int y = Oam[slot * 4], tileByte = Oam[slot * 4 + 1], attr = Oam[slot * 4 + 2], sx = Oam[slot * 4 + 3];
        if (TopCut is { } tc && tc[slot].Active) (y, tileByte, attr, sx) = (tc[slot].Y, tc[slot].Tile, tc[slot].Attribute, tc[slot].X);
        int row = line - (y + 1);
        if ((attr & 0x80) != 0) row = 15 - row;
        // 8x16 sprites: bit 0 of the tile number picks the 4 KB bank, the rest is the top tile of the pair.
        int bank = (tileByte & 1) == 0 ? setup.SpriteBank : setup.BackgroundBank;
        int tile = (tileByte & 0xFE) + (row >> 3);
        int addr = BankBase(bank) + tile * 16 + (row & 7);
        var chr = _chr.Span;
        int lo = chr[addr], hi = chr[addr + 8];
        bool flipX = (attr & 0x40) != 0;
        int palBase = 16 + (attr & 3) * 4;
        for (int i = 0; i < 8; i++)
        {
            int x = sx + i;
            if (x >= Width) break;
            int bit = flipX ? i : 7 - i;
            int v = ((lo >> bit) & 1) | (((hi >> bit) & 1) << 1);
            if (v == 0 || sprIndex[x] != 0) continue;
            sprIndex[x] = (byte)(palBase + v);
            sprBehind[x] = (attr & 0x20) != 0;
        }
    }

    private int BankBase(int bank) => (bank * BankSize) % _chr.Length;
}

using System.Globalization;

namespace YoNoid.Core.Ppu;

/// <summary>
/// Loads a frame captured with <c>tools/mesen/snapshot-frame.lua</c> into a <see cref="NesPpu"/>: video memory and
/// sprite memory as they were, plus the per-line setup, worked out by replaying the logged writes to the
/// scroll, control and mapper registers. Snapshots are derived from the ROM and stay out of the repo; this is a
/// development and test aid, not part of the game.
/// </summary>
public static class FrameSnapshot
{
    // A mapper write this early in a line already affects that line's tiles; later ones affect the next line.
    private const int MapperSameLineCycle = 40;

    public static NesPpu Load(string path, ReadOnlyMemory<byte> chr)
    {
        string? nametables = null, palette = null, oam = null;
        var writes = new List<RegisterWrite>();
        foreach (string line in File.ReadLines(path))
        {
            if (line.StartsWith("nametable ", StringComparison.Ordinal)) nametables = line[10..];
            else if (line.StartsWith("palette ", StringComparison.Ordinal)) palette = line[8..];
            else if (line.StartsWith("oam ", StringComparison.Ordinal)) oam = line[4..];
            else if (line.StartsWith("w ", StringComparison.Ordinal)) writes.Add(RegisterWrite.Parse(line));
        }
        if (nametables == null || palette == null || oam == null)
            throw new InvalidDataException("Snapshot is missing nametable, palette or oam data.");

        var ppu = new NesPpu(chr);
        byte[] nt = Convert.FromHexString(nametables);
        if (nt.Length != 0x1000) throw new InvalidDataException("Nametable dump must be 4 KB.");
        for (int i = 0; i < 0x800; i++)
            if (nt[i] != nt[0x800 + i])
                throw new NotSupportedException("Snapshot does not use vertical mirroring (logical nametables 2 and 3 differ from 0 and 1).");
        Array.Copy(nt, ppu.Nametables, 0x800);
        Convert.FromHexString(palette).CopyTo(ppu.Palette, 0);
        Convert.FromHexString(oam).CopyTo(ppu.Oam, 0);

        ReplayRegisters(writes, ppu.Lines);
        return ppu;
    }

    private readonly record struct RegisterWrite(int Line, int Cycle, int Address, int Value)
    {
        public static RegisterWrite Parse(string text)
        {
            string[] p = text.Split(' ');
            return new RegisterWrite(int.Parse(p[1]), int.Parse(p[2]),
                int.Parse(p[3].AsSpan(2), NumberStyles.HexNumber), int.Parse(p[4].AsSpan(2), NumberStyles.HexNumber));
        }
    }

    /// <summary>Follows the PPU's internal scroll registers and the MMC1 CHR registers through one logged frame.</summary>
    private sealed class Registers
    {
        public int T, V, FineX, MaskReg;
        public bool SecondWrite;
        public int Chr0 = -1, Chr1 = -1;
        private int _shift, _shiftCount;

        public void Write(RegisterWrite w)
        {
            int val = w.Value;
            switch (w.Address)
            {
                case 0x2000:
                    if ((val & 0x30) != 0x30 && RenderingOn)
                        throw new NotSupportedException("Snapshot must use 8x16 sprites and background tiles from the $1000 table.");
                    T = (T & ~0x0C00) | ((val & 3) << 10);
                    break;
                case 0x2001:
                    MaskReg = val;
                    break;
                case 0x2005:
                    if (!SecondWrite) { T = (T & ~0x1F) | (val >> 3); FineX = val & 7; }
                    else T = (T & ~0x73E0) | ((val & 7) << 12) | ((val >> 3) << 5);
                    SecondWrite = !SecondWrite;
                    break;
                case 0x2006:
                    if (!SecondWrite) T = (T & 0x00FF) | ((val & 0x3F) << 8);
                    else { T = (T & 0x7F00) | val; V = T; }
                    SecondWrite = !SecondWrite;
                    break;
                case >= 0x8000:
                    WriteMapper(w.Address, val);
                    break;
            }
        }

        // MMC1: five single-bit writes fill a shift register; the 5th commits to the register chosen by address bits 13-14.
        private void WriteMapper(int address, int val)
        {
            if ((val & 0x80) != 0) { _shift = 0; _shiftCount = 0; return; }
            _shift |= (val & 1) << _shiftCount;
            if (++_shiftCount < 5) return;
            switch ((address >> 13) & 3)
            {
                case 1: Chr0 = _shift; break;
                case 2: Chr1 = _shift; break;
            }
            _shift = 0; _shiftCount = 0;
        }

        public bool RenderingOn => (MaskReg & 0x18) != 0;

        public void EndOfLine()
        {
            if (!RenderingOn) return;
            // Move down one pixel row; at the bottom of a tile row go to the next, wrapping after row 29.
            if ((V & 0x7000) != 0x7000) V += 0x1000;
            else
            {
                V &= ~0x7000;
                int y = (V & 0x03E0) >> 5;
                if (y == 29) { y = 0; V ^= 0x0800; }
                else y = (y + 1) & 31;
                V = (V & ~0x03E0) | (y << 5);
            }
            V = (V & ~0x041F) | (T & 0x041F);  // horizontal position is reloaded from the latched value
        }
    }

    private static void ReplayRegisters(List<RegisterWrite> writes, LineSetup[] lines)
    {
        var r = new Registers();
        int i = 0;
        // Vblank writes come first in the log (lines 240+); the picture starts from the latched scroll.
        // (the pre-render line, -1, comes after the vblank and before line 0)
        while (i < writes.Count && (writes[i].Line >= 240 || writes[i].Line < 0)) r.Write(writes[i++]);
        r.V = r.T;

        for (int line = 0; line < NesPpu.Height; line++)
        {
            // Mapper writes at the very start of a line, and mask writes before the line's pixels end, count for this line.
            int next = i;
            var later = new List<RegisterWrite>();
            for (; next < writes.Count && writes[next].Line == line; next++)
            {
                var w = writes[next];
                bool counts = (w.Address >= 0x8000 && w.Cycle < MapperSameLineCycle) || (w.Address == 0x2001 && w.Cycle < 256);
                if (counts) r.Write(w); else later.Add(w);
            }
            i = next;

            lines[line] = new LineSetup
            {
                ScrollX = ((r.V & 0x1F) << 3) | r.FineX,
                NametableX = (r.V >> 10) & 1,
                YOffset = (((r.V >> 5) & 31) << 3) | ((r.V >> 12) & 7),
                BackgroundBank = r.Chr1,
                SpriteBank = r.Chr0,
                SpritesEnabled = (r.MaskReg & 0x10) != 0,
                BackgroundHidden = (r.MaskReg & 0x08) == 0,
                HideLeftBackground = (r.MaskReg & 0x02) == 0,
                HideLeftSprites = (r.MaskReg & 0x04) == 0,
            };

            foreach (var w in later.Where(w => w.Cycle <= 256)) r.Write(w);
            r.EndOfLine();
            foreach (var w in later.Where(w => w.Cycle > 256)) r.Write(w);
        }
    }
}

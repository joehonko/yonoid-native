using YoNoid.Core.Ppu;

namespace YoNoid.Core.Tests;

/// <summary>Behaviour of the PPU model on tiny hand-made pattern data; no ROM needed.</summary>
public class PpuTests
{
    // In every bank: tile 1 = solid colour 1, tile 2 = solid colour 2, tile 3 = left half colour 1.
    private static byte[] MakeChr()
    {
        var chr = new byte[NesPpu.BankSize * 4];
        for (int bank = 0; bank < 4; bank++)
            for (int row = 0; row < 8; row++)
            {
                int b = bank * NesPpu.BankSize;
                chr[b + 1 * 16 + row] = 0xFF;
                chr[b + 2 * 16 + 8 + row] = 0xFF;
                chr[b + 3 * 16 + row] = 0xF0;
            }
        return chr;
    }

    private static NesPpu NewPpu(byte[]? chr = null)
    {
        var ppu = new NesPpu(chr ?? MakeChr());
        ppu.Palette[0] = 0x0F; ppu.Palette[1] = 0x01; ppu.Palette[2] = 0x02; ppu.Palette[3] = 0x03;
        ppu.Palette[5] = 0x11;                                                    // background palette 1, colour 1
        ppu.Palette[17] = 0x21; ppu.Palette[18] = 0x22; ppu.Palette[19] = 0x23;   // sprite palette 0
        ppu.SetBand(0, new LineSetup());
        return ppu;
    }

    private static NesPpu NewPpuWithSprites()
    {
        var ppu = NewPpu();
        for (int s = 0; s < NesPpu.SpriteCount; s++) ppu.Oam[s * 4] = 0xF8;   // parked below the picture
        ppu.SetBand(0, new LineSetup { SpritesEnabled = true });
        return ppu;
    }

    private static byte[] Render(NesPpu ppu)
    {
        var px = new byte[NesPpu.Width * NesPpu.Height];
        ppu.RenderIndexed(px);
        return px;
    }

    private static void PlaceSprite(NesPpu ppu, int slot, int y, int tile, int attr, int x)
    {
        ppu.Oam[slot * 4] = (byte)y; ppu.Oam[slot * 4 + 1] = (byte)tile;
        ppu.Oam[slot * 4 + 2] = (byte)attr; ppu.Oam[slot * 4 + 3] = (byte)x;
    }

    [Theory]
    [InlineData(5, 234, 239, 0)]      // a normal offset wraps from row 29 (offset 239) to row 0
    [InlineData(252, 3, 255, 0)]      // a "negative" offset shows rows 30-31 first, then row 0 (no jump of 16 px)
    public void Band_offsets_wrap_like_the_hardware(int start, int line, int atLine, int afterLine)
    {
        var ppu = NewPpu();
        ppu.SetBand(0, new LineSetup { YOffset = start });
        Assert.Equal(atLine, ppu.Lines[line].YOffset);
        Assert.Equal(afterLine, ppu.Lines[line + 1].YOffset);
    }

    [Fact]
    public void Empty_frame_is_the_backdrop_colour()
    {
        Assert.All(Render(NewPpu()), p => Assert.Equal(0x0F, p));
    }


    [Theory]
    [InlineData(0x1E, 0x02, 0x02)]   // everything shown
    [InlineData(0x16, 0x0F, 0x0F)]   // background off (level clear): backdrop everywhere
    [InlineData(0x1C, 0x0F, 0x02)]   // background hidden in the leftmost 8 pixels only
    public void Mask_switches_hide_the_background(int mask, int left, int right)
    {
        var ppu = NewPpu();
        ppu.Nametables[0] = 2;
        ppu.Nametables[1] = 2;
        ppu.SetBand(0, new LineSetup().WithMask(mask));
        var px = Render(ppu);
        Assert.Equal(left, px[0]);
        Assert.Equal(right, px[8]);
    }
    [Fact]
    public void Tile_is_drawn_at_its_position_with_its_colour()
    {
        var ppu = NewPpu();
        ppu.Nametables[2 * 32 + 3] = 2;                 // row 2, column 3
        var px = Render(ppu);
        Assert.Equal(0x02, px[16 * 256 + 24]);
        Assert.Equal(0x02, px[23 * 256 + 31]);
        Assert.Equal(0x0F, px[16 * 256 + 23]);
        Assert.Equal(0x0F, px[24 * 256 + 24]);
    }

    [Fact]
    public void Attribute_selects_the_palette_per_2x2_tile_quadrant()
    {
        var ppu = NewPpu();
        ppu.Nametables[0] = 1; ppu.Nametables[2] = 1;   // columns 0 and 2 sit in different quadrants
        ppu.Nametables[0x3C0] = 0b0000_0100;            // top-right quadrant of the first 4x4 area uses palette 1
        var px = Render(ppu);
        Assert.Equal(0x01, px[0]);
        Assert.Equal(0x11, px[16]);
    }

    [Fact]
    public void Horizontal_scroll_moves_into_the_second_nametable_and_wraps()
    {
        var ppu = NewPpu();
        ppu.Nametables[0x400] = 2;                      // second nametable, column 0
        ppu.SetBand(0, new LineSetup { ScrollX = 250 });
        var px = Render(ppu);
        Assert.Equal(0x0F, px[5]);
        Assert.Equal(0x02, px[6]);                      // 250 + 6 = 256: first pixel of nametable 1
        ppu.Nametables[0x400] = 0;
        ppu.Nametables[0] = 2;                          // first nametable, column 0
        ppu.SetBand(0, new LineSetup { ScrollX = 250, NametableX = 1 });   // starting in nametable 1 wraps to nametable 0 after 6 px
        px = Render(ppu);
        Assert.Equal(0x0F, px[5]);
        Assert.Equal(0x02, px[6]);
    }

    [Fact]
    public void Vertical_position_wraps_from_the_last_tile_row_to_the_first()
    {
        var ppu = NewPpu();
        ppu.Nametables[0] = 2;                          // row 0, column 0
        ppu.SetBand(0, new LineSetup { YOffset = 29 * 8 + 4 });   // starts halfway into the last tile row
        var px = Render(ppu);
        Assert.Equal(0x0F, px[3 * 256]);
        Assert.Equal(0x02, px[4 * 256]);                // four lines later the picture is back at row 0
    }

    [Fact]
    public void Split_changes_the_bank_below_the_split_line()
    {
        var chr = MakeChr();
        for (int row = 0; row < 8; row++) chr[NesPpu.BankSize + 16 + row] = 0x00;   // bank 1: tile 1 is empty
        var ppu = NewPpu(chr);
        ppu.Nametables[0] = 1;
        ppu.SetBand(0, new LineSetup { BackgroundBank = 0 });
        ppu.SetBand(100, new LineSetup { BackgroundBank = 1 });
        var px = Render(ppu);
        Assert.Equal(0x01, px[0]);
        Assert.Equal(0x0F, px[100 * 256]);
    }

    [Fact]
    public void Sprite_is_16_lines_tall_and_starts_one_line_below_its_Y()
    {
        var ppu = NewPpuWithSprites();
        PlaceSprite(ppu, 0, 9, 2, 0, 40);               // even tile 2: top tile 2, bottom tile 3
        var px = Render(ppu);
        Assert.Equal(0x0F, px[9 * 256 + 40]);
        Assert.Equal(0x22, px[10 * 256 + 40]);
        Assert.Equal(0x22, px[17 * 256 + 40]);
        Assert.Equal(0x21, px[18 * 256 + 40]);          // bottom tile (3): left half colour 1
        Assert.Equal(0x0F, px[26 * 256 + 40]);
    }

    [Fact]
    public void Sprite_flips_work()
    {
        var ppu = NewPpuWithSprites();
        PlaceSprite(ppu, 0, 9, 2, 0x40, 40);            // horizontal flip: bottom tile's coloured half ends up on the right
        PlaceSprite(ppu, 1, 49, 2, 0x80, 40);           // vertical flip: tile 3 comes first
        var px = Render(ppu);
        Assert.Equal(0x0F, px[18 * 256 + 40]);
        Assert.Equal(0x21, px[18 * 256 + 47]);
        Assert.Equal(0x21, px[50 * 256 + 40]);
        Assert.Equal(0x22, px[58 * 256 + 40]);
    }

    [Fact]
    public void Lower_slot_wins_overlaps_and_behind_background_sprites_hide_under_tiles()
    {
        var ppu = NewPpuWithSprites();
        ppu.Palette[21] = 0x25; ppu.Palette[22] = 0x26;
        PlaceSprite(ppu, 0, 9, 2, 0, 40);
        PlaceSprite(ppu, 1, 9, 2, 1, 40);
        Assert.Equal(0x22, Render(ppu)[10 * 256 + 40]);  // slot 0 on top

        ppu = NewPpuWithSprites();
        ppu.Nametables[1 * 32 + 5] = 1;                 // background tile (value 1) at x 40-47, y 8-15
        PlaceSprite(ppu, 0, 9, 2, 0x20, 40);            // behind background
        var px = Render(ppu);
        Assert.Equal(0x01, px[10 * 256 + 40]);          // background shows through
        Assert.Equal(0x22, px[16 * 256 + 40]);          // below the tile the sprite is visible
    }

    [Fact]
    public void At_most_eight_sprites_per_line_in_slot_order()
    {
        var ppu = NewPpuWithSprites();
        for (int s = 0; s < 10; s++) PlaceSprite(ppu, s, 9, 2, 0, s * 16);
        var px = Render(ppu);
        for (int s = 0; s < 8; s++) Assert.Equal(0x22, px[10 * 256 + s * 16]);
        Assert.Equal(0x0F, px[10 * 256 + 8 * 16]);
        Assert.Equal(0x0F, px[10 * 256 + 9 * 16]);
    }

    [Fact]
    public void Raising_the_sprite_limit_draws_every_sprite_on_the_line()
    {
        var ppu = NewPpuWithSprites();
        ppu.SpriteLimit = NesPpu.SpriteCount;   // the "no flicker" option
        for (int s = 0; s < 10; s++) PlaceSprite(ppu, s, 9, 2, 0, s * 16);
        var px = Render(ppu);
        for (int s = 0; s < 10; s++) Assert.Equal(0x22, px[10 * 256 + s * 16]);
    }

    [Fact]
    public void Sprites_can_be_switched_off_per_line()
    {
        var ppu = NewPpuWithSprites();
        PlaceSprite(ppu, 0, 9, 2, 0, 40);
        ppu.SetBand(14, new LineSetup { SpritesEnabled = false });
        var px = Render(ppu);
        Assert.Equal(0x22, px[13 * 256 + 40]);
        Assert.Equal(0x0F, px[14 * 256 + 40]);
    }

    [Fact]
    public void Odd_sprite_tiles_use_the_background_bank()
    {
        var chr = MakeChr();
        for (int row = 0; row < 8; row++) chr[NesPpu.BankSize * 2 + 2 * 16 + 8 + row] = 0x00;  // bank 2: tile 2 empty
        var ppu = NewPpu(chr);
        ppu.SetBand(0, new LineSetup { SpritesEnabled = true, SpriteBank = 2, BackgroundBank = 0 });
        for (int s = 0; s < NesPpu.SpriteCount; s++) ppu.Oam[s * 4] = 0xF8;
        PlaceSprite(ppu, 0, 9, 2, 0, 40);               // even: sprite bank 2, where tile 2 is empty
        PlaceSprite(ppu, 1, 9, 3, 0, 80);               // odd: background bank 0, top tile 2 is solid
        var px = Render(ppu);
        Assert.Equal(0x0F, px[10 * 256 + 40]);
        Assert.Equal(0x22, px[10 * 256 + 80]);
    }
}

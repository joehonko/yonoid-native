using YoNoid.Core.Ppu;
using YoNoid.Core.World;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests;

public class WorldTests
{
    private static (NesRom rom, LevelData level) Load()
    {
        string path = Fixtures.Require(Fixtures.RomPath);
        var rom = NesRom.Load(path);
        return (rom, LevelLoader.LoadLevel1(rom));
    }

    [Fact]
    public void Camera_stays_inside_the_level_and_keeps_the_player_in_the_dead_zone()
    {
        var camera = new Camera(4096);
        camera.SetX(-50);
        Assert.Equal(0, camera.X);
        camera.SetX(99999);
        Assert.Equal(3840, camera.X);

        camera.SetX(100);
        Assert.Equal(60, camera.FollowX(160));      // inside 43..77: no scroll
        Assert.Equal(100, camera.X);
        Assert.Equal(77, camera.FollowX(200));      // too far right: scroll by the excess
        Assert.Equal(123, camera.X);
        Assert.Equal(43, camera.FollowX(100));
        Assert.Equal(57, camera.X);
        camera.SetX(0);
        Assert.Equal(10, camera.FollowX(10));       // at the left limit the player walks off the dead zone
    }

    [SkippableFact]
    public void Reset_fills_the_window_like_the_original_at_level_start()
    {
        var (rom, level) = Load();
        var ppu = new NesPpu(rom.Chr);
        var written = new List<int>();
        var streamer = new ColumnStreamer(ppu, level.TileColumns, level.GetTile, level.GetBlockColor);
        streamer.ColumnWritten += written.Add;
        streamer.Reset(0);
        // Capture: the first column the game wrote when the camera started to move was level column 45 (352 px / 8 = 44 already there).
        Assert.Equal(Enumerable.Range(0, 45), written);
        for (int t = 0; t < 45; t++)
            for (int row = 0; row < 26; row++)
                Assert.Equal(level.GetTile(t, row), TileMap.TileAtLevel(ppu, t * 8, row * 8));
    }

    [SkippableFact]
    public void Scrolling_right_and_back_keeps_every_visible_tile_equal_to_the_level()
    {
        var (rom, level) = Load();
        var ppu = new NesPpu(rom.Chr);
        var streamer = new ColumnStreamer(ppu, level.TileColumns, level.GetTile, level.GetBlockColor);
        var camera = new Camera(level.WidthPixels);
        streamer.Reset(0);
        int[] steps = [1, 1, 1, 2];
        for (int i = 0; camera.X < camera.MaxX; i++)
        {
            camera.SetX(camera.X + steps[i & 3]);
            streamer.Update(camera.X);
            if (i % 37 == 0) AssertScreenMatchesLevel(ppu, level, camera.X);
        }
        AssertScreenMatchesLevel(ppu, level, camera.X);
        for (int i = 0; camera.X > 0; i++)
        {
            camera.SetX(camera.X - steps[i & 3]);
            streamer.Update(camera.X);
            if (i % 37 == 0) AssertScreenMatchesLevel(ppu, level, camera.X);
        }
        AssertScreenMatchesLevel(ppu, level, 0);
    }

    [SkippableFact]
    public void Columns_are_written_352_px_ahead_when_scrolling_right_and_96_px_behind_when_scrolling_left()
    {
        var (rom, level) = Load();
        var ppu = new NesPpu(rom.Chr);
        var streamer = new ColumnStreamer(ppu, level.TileColumns, level.GetTile, level.GetBlockColor);
        streamer.Reset(1000);
        var written = new List<int>();
        streamer.ColumnWritten += written.Add;
        streamer.Update(1007);
        Assert.Empty(written);              // 1007 + 352 = 1359: still column 169
        streamer.Update(1008);
        Assert.Equal([170], written);       // (1008 + 352) / 8
        written.Clear();
        streamer.Update(900);               // (900 - 96) / 8 = 100; the left trigger was at (1008 - 96) / 8 = 114
        Assert.Equal(Enumerable.Range(100, 14).Reverse(), written);
    }

    [Fact]
    public void Solid_tiles_in_level_1_are_B4_to_BF()
    {
        Assert.False(TileMap.IsSolid(0xB3));
        Assert.True(TileMap.IsSolid(0xB4));
        Assert.True(TileMap.IsSolid(0xBF));
        Assert.False(TileMap.IsSolid(0xC0));
        Assert.False(TileMap.IsSolid(0x6B));
    }

    [SkippableFact]
    public void Screen_probe_uses_scroll_and_wraps_like_the_original()
    {
        var (rom, level) = Load();
        var ppu = new NesPpu(rom.Chr);
        var streamer = new ColumnStreamer(ppu, level.TileColumns, level.GetTile, level.GetBlockColor);
        streamer.Reset(500);
        // Screen position (20, 30) with camera (500, 5): level pixel (520, 36) = tile (65, 4); the original adds one to Y first.
        Assert.Equal(level.GetTile(65, (30 + 1 + 5) / 8), TileMap.TileAtScreen(ppu, 500, 5, 20, 30));
    }

    private static void AssertScreenMatchesLevel(NesPpu ppu, LevelData level, int cameraX)
    {
        for (int x = 0; x < 256; x += 8)
            for (int row = 0; row < 26; row++)
            {
                int t = (cameraX + x) >> 3;
                if (t >= level.TileColumns) continue;
                Assert.Equal(level.GetTile(t, row), TileMap.TileAtLevel(ppu, t * 8, row * 8));
            }
    }
}

/// <summary>Compares our streamed nametables with the ones in a Mesen snapshot (git-ignored; reported as skipped when missing).</summary>
[Trait("Category", "Rom")]
public class StreamedNametableTests
{
    [SkippableTheory]
    [InlineData("Mesen/snapshots/frame1.txt")]
    [InlineData("Mesen/snapshots/frame2.txt")]
    public void Visible_tiles_and_attributes_equal_the_snapshot(string snapshot)
    {
        string rom = Fixtures.Require(Fixtures.RomPath), txt = Fixtures.Require(snapshot);
        var romFile = NesRom.Load(rom);
        var level = LevelLoader.LoadLevel1(romFile);
        var original = FrameSnapshot.Load(txt, romFile.Chr);
        int ppuX = original.Lines[0].NametableX * 256 + original.Lines[0].ScrollX;
        int scrollY = original.Lines[0].YOffset;

        // The camera only tells level X modulo 512: take the candidate whose tiles agree with the snapshot.
        int cameraX = -1;
        for (int j = 0; j < 8 && cameraX < 0; j++)
        {
            int cand = (ppuX - 256 + 512) % 512 + 512 * j;
            if (cand > level.WidthPixels - 256) break;
            var probe = new NesPpu(romFile.Chr);
            new ColumnStreamer(probe, level.TileColumns, level.GetTile, level.GetBlockColor).Reset(cand);
            if (VisibleTilesEqual(probe, original, cand, level)) cameraX = cand;
        }
        Assert.True(cameraX >= 0, "no camera position reproduces the snapshot's tiles");

        var ours = new NesPpu(romFile.Chr);
        // The water and status band (tile rows 26-29, attribute rows 6 and 7 lower halves) is not streamed: seed it.
        for (int nt = 0; nt < 0x800; nt += 0x400)
        {
            for (int i = 26 * 32; i < 960; i++) ours.Nametables[nt + i] = original.Nametables[nt + i];
            for (int i = 6 * 8; i < 64; i++) ours.Nametables[nt + 0x3C0 + i] = original.Nametables[nt + 0x3C0 + i];
        }
        new ColumnStreamer(ours, level.TileColumns, level.GetTile, level.GetBlockColor).Reset(cameraX);
        for (int x = 0; x < 256; x += 8)
        {
            int col = ((cameraX + x + 256) & 511) >> 3, nt = (col >> 5) * 0x400, c = col & 31;
            for (int row = 0; row < 26; row++)
                Assert.Equal(original.Nametables[nt + row * 32 + c], ours.Nametables[nt + row * 32 + c]);
            // attribute rows 0-6 cover tile rows 0-27; only compare rows fully inside the playfield band's own palette bits
            for (int ar = 0; ar < 7; ar++)
                Assert.Equal(original.Nametables[nt + 0x3C0 + ar * 8 + (c >> 2)], ours.Nametables[nt + 0x3C0 + ar * 8 + (c >> 2)]);
        }
        Assert.True(scrollY >= 0);
    }

    private static bool VisibleTilesEqual(NesPpu a, NesPpu b, int cameraX, LevelData level)
    {
        for (int x = 0; x < 256; x += 8)
        {
            int col = ((cameraX + x + 256) & 511) >> 3, nt = (col >> 5) * 0x400, c = col & 31;
            for (int row = 0; row < 26; row++)
                if (a.Nametables[nt + row * 32 + c] != b.Nametables[nt + row * 32 + c]) return false;
        }
        return true;
    }
}

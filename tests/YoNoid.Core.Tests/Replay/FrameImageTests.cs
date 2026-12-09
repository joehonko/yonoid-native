using YoNoid.Core.Tests.Content;
using Xunit.Abstractions;
using YoNoid.Assets.Pack;
using YoNoid.Assets.Png;
using YoNoid.Converter;
using YoNoid.Core.Player;
using YoNoid.Core.Ppu;
using YoNoid.Core.Sprites;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>N2 step 5: the exported sprite frames. Every sprite the captures show has an image, and each image is what the picture hardware model draws.</summary>
[Trait("Category", "Rom")]
public class FrameImageTests(ITestOutputHelper output)
{
    private static NesRom LoadRom() => NesRom.Load(Fixtures.Require(Fixtures.RomPath));

    private static PackBuilder Export(NesRom rom)
    {
        var pack = new PackBuilder("test", null);
        FrameExporter.Export(rom, pack);
        return pack;
    }

    [SkippableFact]
    public void Every_sprite_used_in_the_captures_has_a_frame_image()
    {
        var rom = LoadRom();
        var bank0 = new PrgView(rom, 0);
        var pack = Export(rom);
        var keys = pack.Frames.Frames.Keys.Select(k => { Assert.True(FrameKey.TryParse(k, out var key)); return key; }).ToList();
        var layoutsPresent = keys.Select(k => (k.Fixed, k.Set, k.Picture)).ToHashSet();

        // Every layout seen in any capture (the world captures have no CHR banks) has an image in some context.
        var missingLayouts = CapturedPictures.All(bank0).Keys
            .Where(u => !layoutsPresent.Contains((u.Fixed, u.Set, u.Picture)))
            .Select(u => $"{(u.Fixed ? "fixed" : $"set {u.Set:X2}")} picture {u.Picture:X2}").ToList();
        Assert.True(missingLayouts.Count == 0, "layouts without an image: " + string.Join(", ", missingLayouts));

        // Every use with the real CHR banks (full-RAM captures) has the exact image, including the banks.
        var present = keys.ToHashSet();
        var withBanks = CapturedPictures.WithBanks(bank0);
        var missing = withBanks
            .Where(u => !present.Contains(new FrameKey(u.Key.Use.Fixed, u.Key.Use.Set, u.Key.Use.Picture, u.Key.SpriteBank, u.Key.BackgroundBank)))
            .Select(u => $"{(u.Key.Use.Fixed ? "fx" : $"ls{u.Key.Use.Set:x2}")}.{u.Key.Use.Picture:x2}@{u.Key.SpriteBank}-{u.Key.BackgroundBank} first seen in {u.Value}")
            .OrderBy(s => s).ToList();
        output.WriteLine($"{pack.Frames.Frames.Count} frames in {pack.Counts["frameImages"]} images for {pack.Counts["frameContexts"]} contexts; "
            + $"{CapturedPictures.All(bank0).Count} captured layouts, {withBanks.Count} captured uses with banks");
        Assert.True(missing.Count == 0, $"{missing.Count} captured uses have no frame image:\n  " + string.Join("\n  ", missing.Take(40)));
    }

    [SkippableFact]
    public void Frame_images_equal_what_the_picture_model_draws()
    {
        var rom = LoadRom();
        var bank0 = new PrgView(rom, 0);
        var pack = Export(rom);
        var builder = new SpriteListBuilder(TestContent.ClassicFor(rom).SpriteLayouts);

        // Sprite palette entry v (1-15) gets its own system colour, so every pixel value can be told apart on screen.
        var system = new int[64];
        for (int i = 0; i < 64; i++) system[i] = unchecked((int)0xFF000000) | (i * 4 + 3) << 16 | (255 - i * 3) << 8 | i;
        const int ObjX = 128, ObjY = 120;

        int compared = 0;
        var seenImages = new HashSet<string>();
        foreach (var (text, entry) in pack.Frames.Frames)
        {
            Assert.True(FrameKey.TryParse(text, out var key));
            // Two keys can share a file, but the same file drawn with other banks is a different test case only if the banks differ.
            if (!seenImages.Add(entry.File + "@" + key.SpriteBank + "-" + key.BackgroundBank + (key.Fixed ? "f" : "s" + key.Set) + key.Picture)) continue;

            var ppu = new NesPpu(rom.Chr);
            Array.Clear(ppu.Palette);
            for (int v = 1; v < 16; v++) if (v % 4 != 0) ppu.Palette[16 + v] = (byte)(0x10 + v);
            ppu.SpriteLimit = NesPpu.SpriteCount;
            ppu.SetBand(0, new LineSetup { SpriteBank = key.SpriteBank, BackgroundBank = key.BackgroundBank }.WithMask(0x10));   // sprites only, no 8-per-line limit
            ppu.Oam[0] = 0xF4;

            var objects = new ObjectTable();
            objects[0].Show();
            objects[0].X = ObjX;
            objects[0].Y = ObjY;
            objects[0].Frame = (byte)key.Picture;
            Array.Fill(ppu.Oam, (byte)0xF4);
            builder.Build(objects, new SpriteState { FirstSlot = 0, SecondSlot = 0xFF, LevelSetOverride = (byte)key.Set }, 1, ppu.Oam);
            var screen = new int[NesPpu.Width * NesPpu.Height];
            ppu.Render(screen, system);

            var image = pack.GetImage(entry.File);
            Assert.True(image.IsIndexed);
            int left = ObjX - entry.OriginX, top = ObjY - entry.OriginY;
            int backdrop = system[0];
            for (int y = 0; y < NesPpu.Height; y++)
                for (int x = 0; x < NesPpu.Width; x++)
                {
                    int ix = x - left, iy = y - top;
                    int expected = backdrop;
                    if (ix >= 0 && iy >= 0 && ix < image.Width && iy < image.Height)
                    {
                        int v = image.Indices![iy * image.Width + ix];
                        if (v != 0) expected = system[0x10 + v];
                    }
                    if (screen[y * NesPpu.Width + x] != expected)
                        Assert.Fail($"frame {text}: pixel ({x},{y}) is {screen[y * NesPpu.Width + x]:X8} on the model, {expected:X8} in the image");
                }
            compared++;
        }
        output.WriteLine($"{compared} frames compared pixel by pixel");
        Assert.True(compared > 1000);
    }
}

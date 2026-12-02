using YoNoid.Render;

namespace YoNoid.Core.Tests;

/// <summary>N5 step 5: the window layout (decisions 0003 and 0004).</summary>
public class PictureFitTests
{
    [Fact]
    public void Default_is_the_original_layout()
    {
        // Square pixels, whole multiples, no widescreen: a 3x window shows the 256 x 235 picture at 3x, point sampled.
        var l = PictureFit.Fit(768, 705, 235, 1, ScaleMode.Whole);
        Assert.Equal(new PictureLayout(0, 0, 0, 768, 705, 3, true), l);
        // A full HD screen: 4x with black bars, the picture at 4x.
        l = PictureFit.Fit(1920, 1080, 235, 1, ScaleMode.Whole);
        Assert.Equal((0, 1024, 940, 4, true), (l.Margin, l.TargetWidth, l.TargetHeight, l.PictureScale, l.PointSampling));
        Assert.Equal(((1920 - 1024) / 2, (1080 - 940) / 2), (l.TargetX, l.TargetY));
    }

    [Theory]
    [InlineData(5, 1, 1)]   // 5x: no divisor up to 4 but 1, so a 1x picture enlarged with hard edges
    [InlineData(6, 1, 3)]
    [InlineData(8, 1, 4)]
    [InlineData(6, 4, 6)]   // art drawn at 4x needs its detail: the multiple itself
    [InlineData(8, 4, 4)]
    [InlineData(2, 4, 2)]
    public void Whole_multiples_keep_hard_edges(int multiple, int art, int expected)
    {
        int h = 235 * multiple, w = 256 * multiple;
        var l = PictureFit.Fit(w, h, 235, 1, ScaleMode.Whole, artScale: art);
        Assert.Equal(expected, l.PictureScale);
        Assert.True(l.PointSampling);
    }

    [Fact]
    public void The_old_accidental_blur_is_gone()
    {
        // A fixed 4x picture in a 5x window: not a whole multiple of it, so smooth; automatic picks one that is.
        Assert.False(PictureFit.Fit(1280, 1175, 235, 1, ScaleMode.Whole, fixedScale: 4).PointSampling);
        Assert.True(PictureFit.Fit(1280, 1175, 235, 1, ScaleMode.Whole).PointSampling);
    }

    [Fact]
    public void Widescreen_fills_the_window_shape_up_to_64_pixels_a_side()
    {
        // Full HD, square pixels, whole multiples: 4x, room for 480 game pixels across, so the full 64 a side.
        var l = PictureFit.Fit(1920, 1080, 235, 1, ScaleMode.Whole, maxMargin: 64);
        Assert.Equal((64, 384, 1536, 940, 4, true), (l.Margin, l.GameWidth, l.TargetWidth, l.TargetHeight, l.PictureScale, l.PointSampling));
        // A 4:3-ish window has no room beside the picture.
        Assert.Equal(0, PictureFit.Fit(768, 705, 235, 1, ScaleMode.Whole, maxMargin: 64).Margin);
        // Fill mode, 16:9, 8:7 pixels: 1080 / 235 = 4.6 per line, 1920 / (4.6 x 8/7) = 365 game pixels: 54 a side.
        l = PictureFit.Fit(1920, 1080, 235, PictureFit.TvPixelShape, ScaleMode.Fill, maxMargin: 64);
        Assert.Equal(54, l.Margin);
        Assert.Equal(1080, l.TargetHeight);
        Assert.InRange(l.TargetWidth, 1900, 1920);
    }

    /// <summary>N11 (decision 0010): wide gameplay always shows the whole 64 px a side; a narrow window gets bars above and below.</summary>
    [Fact]
    public void Wide_gameplay_always_shows_the_whole_side_areas()
    {
        // A 4:3-ish window (no room for widescreen): 384 game pixels across at 2x, letterboxed.
        var l = PictureFit.Fit(768, 705, 235, 1, ScaleMode.Whole, maxMargin: 64, fullMargin: true);
        Assert.Equal((64, 384, 768, 470, 2), (l.Margin, l.GameWidth, l.TargetWidth, l.TargetHeight, l.PictureScale));
        Assert.Equal(117, l.TargetY);
        // Fill mode, 16:9 with 8:7 pixels: the full 64 a side too (the window shape alone would give 54).
        Assert.Equal(64, PictureFit.Fit(1920, 1080, 235, PictureFit.TvPixelShape, ScaleMode.Fill, maxMargin: 64, fullMargin: true).Margin);
    }

    [Fact]
    public void Tv_pixels_widen_the_picture()
    {
        // Whole multiples with 8:7 pixels: lines stay exact (4x), the width is stretched smoothly from a 4x picture.
        var l = PictureFit.Fit(1920, 1080, 235, PictureFit.TvPixelShape, ScaleMode.Whole);
        Assert.Equal((940, 1170, 4, false), (l.TargetHeight, l.TargetWidth, l.PictureScale, l.PointSampling));
    }

    [Fact]
    public void Fill_draws_at_the_next_whole_scale_and_shrinks()
    {
        // 1080 / 235 = 4.6 per line: picture at 5x, shrunk to fill the height.
        var l = PictureFit.Fit(1920, 1080, 235, 1, ScaleMode.Fill);
        Assert.Equal((1080, 5, false), (l.TargetHeight, l.PictureScale, l.PointSampling));
        Assert.Equal((int)Math.Round(256 * 1080 / 235.0), l.TargetWidth);
        // An exact multiple in fill mode is still exact and point sampled.
        l = PictureFit.Fit(768, 705, 235, 1, ScaleMode.Fill);
        Assert.Equal((768, 705, 3, true), (l.TargetWidth, l.TargetHeight, l.PictureScale, l.PointSampling));
    }

    [Fact]
    public void Tiny_windows_still_get_a_picture()
    {
        var l = PictureFit.Fit(100, 80, 235, 1, ScaleMode.Whole, maxMargin: 64);
        Assert.InRange(l.Margin, 0, 64);
        Assert.True(l.TargetWidth is > 0 and <= 100 && l.TargetHeight is > 0 and <= 80);
        Assert.Equal(1, l.PictureScale);
    }
}

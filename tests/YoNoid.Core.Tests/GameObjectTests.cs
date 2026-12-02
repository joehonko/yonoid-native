using YoNoid.Core.Player;

namespace YoNoid.Core.Tests;

/// <summary>
/// N6 step 4: the typed presence of an object (in use, drawn, behind, bit 3, horizontal and vertical side) holds every
/// flags byte, and each named check equals the original's byte test for all 256 values.
/// </summary>
public class GameObjectTests
{
    private static GameObject With(int flags) => new() { ClassicFlags = (byte)flags };

    [Fact]
    public void Every_flags_byte_round_trips()
    {
        for (int f = 0; f < 256; f++) Assert.Equal(f, With(f).ClassicFlags);
    }

    [Fact]
    public void Named_checks_equal_the_original_byte_tests()
    {
        for (int f = 0; f < 256; f++)
        {
            var o = With(f);
            Assert.Equal(f == 0, o.IsEmpty);
            Assert.Equal(f == 3, o.IsShown);
            Assert.Equal((f & 3) == 3, o.IsVisible);
            Assert.Equal((f & 0xF1) == 1, o.IsInsideScreen);
            Assert.Equal(f == 0x31, o.IsPlainWaitingAbove);
            Assert.Equal((f & 0xC3) == 0x41, o.WaitsRight);
            Assert.Equal((f & 0xC3) == 0xC1, o.WaitsLeft);
        }
    }

    [Fact]
    public void Setters_write_the_original_bytes()
    {
        var o = new GameObject();
        o.Show(); Assert.Equal(3, o.ClassicFlags);
        o.Wait(HorizontalSide.Right); Assert.Equal(0x41, o.ClassicFlags);
        o.Wait(HorizontalSide.Left); Assert.Equal(0xC1, o.ClassicFlags);
        o.Wait(VerticalSide.Above); Assert.Equal(0x31, o.ClassicFlags);
        o.Wait(VerticalSide.Below); Assert.Equal(0x11, o.ClassicFlags);
        o.PushOffTop(); Assert.Equal(0x81, o.ClassicFlags);
        o.Clear(); Assert.Equal(0, o.ClassicFlags);
    }

    [Fact]
    public void A_blink_keeps_the_waiting_side()
    {
        // The N5 ambiguity: in the byte, a hidden blink phase on the right side reads like "waiting right". In the
        // typed state the side and the drawn bit stay separate parts; only the original's combined test confuses them.
        var o = With(0x43);
        o.Drawn = !o.Drawn;
        Assert.Equal(HorizontalSide.Right, o.Horizontal);
        Assert.False(o.Drawn);
        Assert.Equal(0x41, o.ClassicFlags);
        Assert.True(o.WaitsRight);
        o.Stun = 0x40;
        Assert.False(o.WaitsBeside);
    }
}

using YoNoid.Core.Game;

namespace YoNoid.Core.Ppu;

/// <summary>
/// The classic picture: the line bands the original's frame sets on the picture hardware, worked out from the flow's
/// variables (the playfield scroll from line 0, then the fixed bands below the split, <see cref="StatusBands"/>). Used
/// by the game window's classic picture, the converter and the tests that compare the native renderer with it.
/// </summary>
public static class ClassicPicture
{
    /// <summary>Colour shown while the picture is off.</summary>
    public const byte Black = 0x0F;

    /// <summary>Rendering is switched off (PPUMASK copy): the screen shows black. The caller adds its own "busy setting a screen up" check.</summary>
    public static bool RenderingOff(GameFlow flow) => (flow.Flow.PpuMask & 0x18) == 0;

    /// <summary>Sets every line of <paramref name="flow"/>'s picture model. <paramref name="mask"/> replaces the flow's PPUMASK copy when given.</summary>
    public static void SetUp(GameFlow flow, int? mask = null)
    {
        var l = flow.Logic.Level;
        var f = flow.Flow;
        var play = new LineSetup
        {
            ScrollX = l.FineX,
            NametableX = l.PpuCtrl & 1,
            YOffset = l.FineY,
            BackgroundBank = f.BackgroundChr,
            SpriteBank = f.SpriteChr,
        }.WithMask(mask ?? f.PpuMask);   // sprites / background switches and left-edge clipping
        flow.Ppu.SetBand(0, play);
        if (f.SplitOn != 0) StatusBands.Apply(flow.Ppu, play, f.SplitLine);
    }

    /// <summary>The whole classic picture as system colour indices; black while <paramref name="busy"/> or rendering is off.</summary>
    public static void RenderIndexed(GameFlow flow, bool busy, Span<byte> indices)
    {
        if (busy || RenderingOff(flow))
        {
            indices[..(NesPpu.Width * NesPpu.Height)].Fill(Black);
            return;
        }
        SetUp(flow);
        flow.Ppu.RenderIndexed(indices);
    }
}

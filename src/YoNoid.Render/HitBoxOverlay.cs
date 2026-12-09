using YoNoid.Core.View;

namespace YoNoid.Render;

/// <summary>
/// Debug overlay: the contact boxes of the frame view as outlines over a picture (any scale). Green = the player,
/// yellow = the yo-yo, red = enemies and items. The boxes come from the logic, so they stay the same whatever art is drawn.
/// </summary>
public static class HitBoxOverlay
{
    public const int PlayerColour = 0x40FF40, YoyoColour = 0xFFFF40, ObjectColour = 0xFF4040;

    /// <summary>Draws the outlines into <paramref name="rgb"/>, a picture of (256 + 2 x <paramref name="margin"/>) x (240 + <paramref name="above"/>) game pixels at <paramref name="scale"/>, the original screen <paramref name="margin"/> pixels from the left (widescreen) and <paramref name="above"/> from the top (space above), moved <paramref name="shift"/> pixels to the left (<see cref="NativeRenderer.DrawnShift"/>).</summary>
    public static void Draw(FrameView view, Span<int> rgb, int scale, int margin = 0, int above = 0, int shift = 0)
    {
        int width = (NativeRenderer.Width + 2 * margin) * scale, height = (NativeRenderer.Height + above) * scale;
        int thickness = Math.Max(1, scale / 2);
        foreach (var box in view.HitBoxSpan)
        {
            int colour = box.Kind switch { HitBoxKind.Player => PlayerColour, HitBoxKind.Yoyo => YoyoColour, _ => ObjectColour };
            int left = (box.Left + margin - shift) * scale, top = (box.Top + above) * scale;
            int right = (box.Right + 1 + margin - shift) * scale - 1, bottom = (box.Bottom + 1 + above) * scale - 1;
            for (int t = 0; t < thickness; t++)
            {
                Line(rgb, width, height, left, right, top + t, colour);
                Line(rgb, width, height, left, right, bottom - t, colour);
                Column(rgb, width, height, left + t, top, bottom, colour);
                Column(rgb, width, height, right - t, top, bottom, colour);
            }
        }
    }

    private static void Line(Span<int> rgb, int width, int height, int x0, int x1, int y, int colour)
    {
        if (y < 0 || y >= height) return;
        for (int x = Math.Max(x0, 0); x <= Math.Min(x1, width - 1); x++) rgb[y * width + x] = colour;
    }

    private static void Column(Span<int> rgb, int width, int height, int x, int y0, int y1, int colour)
    {
        if (x < 0 || x >= width) return;
        for (int y = Math.Max(y0, 0); y <= Math.Min(y1, height - 1); y++) rgb[y * width + x] = colour;
    }
}

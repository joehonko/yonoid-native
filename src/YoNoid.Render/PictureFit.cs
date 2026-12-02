namespace YoNoid.Render;

/// <summary>How the window fits the picture (decision 0004).</summary>
public enum ScaleMode : byte
{
    /// <summary>Whole multiples (each game line exactly N window lines), black bars.</summary>
    Whole,
    /// <summary>The largest size that fits, also between whole multiples; drawn sharp (picture at the next whole scale up, shrunk smoothly).</summary>
    Fill,
}

/// <summary>
/// The window's layout for one picture, all in window pixels: where the picture goes, which game area it shows, the
/// picture scale to ask the renderer for, and whether the window may sample it with hard edges.
/// </summary>
public readonly record struct PictureLayout(int Margin, int TargetX, int TargetY, int TargetWidth, int TargetHeight, int PictureScale, bool PointSampling)
{
    /// <summary>Game pixels across: 256 plus the margins.</summary>
    public int GameWidth => NativeRenderer.Width + 2 * Margin;
}

/// <summary>
/// Fits the picture into a window (decisions 0003 and 0004): widescreen margins from the window's shape, the pixel shape
/// (square or 8:7, a TV's), whole-multiple or fill scaling, and the picture scale. Pure arithmetic, no framework.
/// </summary>
public static class PictureFit
{
    /// <summary>A TV showed the NES's pixels 8/7 as wide as tall.</summary>
    public const double TvPixelShape = 8.0 / 7.0;
    public const int MaxPictureScale = NativeRenderer.MaxScale;

    /// <param name="windowWidth">Window (back buffer) width in pixels.</param>
    /// <param name="windowHeight">Window height in pixels.</param>
    /// <param name="shownLines">Game lines shown (235, or 240 with overscan).</param>
    /// <param name="pixelShape">Width of a game pixel over its height: 1, or <see cref="TvPixelShape"/>.</param>
    /// <param name="mode">Whole multiples or fill.</param>
    /// <param name="maxMargin">Widescreen: the largest margin per side (0 = widescreen off).</param>
    /// <param name="fixedScale">The picture scale the user chose (1-8), or 0 for automatic.</param>
    /// <param name="autoCap">Automatic scale: the highest whole scale used when the window shows whole multiples of a smaller one.</param>
    /// <param name="artScale">The loaded art's own scale: automatic scale goes at least this high where possible.</param>
    /// <param name="fullMargin">Always the whole <paramref name="maxMargin"/>, whatever the window's shape (wide gameplay, decision 0010: the play space is fixed); a narrower window gets bars above and below.</param>
    public static PictureLayout Fit(int windowWidth, int windowHeight, int shownLines, double pixelShape, ScaleMode mode,
        int maxMargin = 0, int fixedScale = 0, int autoCap = 4, int artScale = 1, bool fullMargin = false)
    {
        windowWidth = Math.Max(windowWidth, 1);
        windowHeight = Math.Max(windowHeight, 1);
        int lines = windowHeight / shownLines;
        bool whole = mode == ScaleMode.Whole && lines >= 1;

        // Game pixels across that the window has room for at the chosen height, then the margins that fill them.
        double height = whole ? lines * shownLines : Math.Min(windowHeight, windowWidth / (NativeRenderer.Width * pixelShape) * shownLines);
        double across = windowWidth / (height / shownLines * pixelShape);
        int margin = fullMargin ? Math.Max(maxMargin, 0) : Math.Clamp((int)Math.Floor((across - NativeRenderer.Width) / 2), 0, Math.Max(maxMargin, 0));
        int gameWidth = NativeRenderer.Width + 2 * margin;

        double perLine;   // window pixels per game line
        if (whole)
        {
            perLine = Math.Min(lines, Math.Floor(windowWidth / (gameWidth * pixelShape)));
            if (perLine < 1) perLine = Math.Min(windowHeight / (double)shownLines, windowWidth / (gameWidth * pixelShape));
        }
        else perLine = Math.Min(windowHeight / (double)shownLines, windowWidth / (gameWidth * pixelShape));
        int targetHeight = Math.Max(1, (int)Math.Round(shownLines * perLine));
        int targetWidth = Math.Max(1, (int)Math.Round(gameWidth * perLine * pixelShape));

        int multiple = whole && perLine >= 1 && perLine == Math.Floor(perLine) ? (int)perLine : 0;
        int scale = fixedScale is >= 1 and <= MaxPictureScale ? fixedScale : AutoScale(targetWidth, targetHeight, gameWidth, shownLines, multiple, pixelShape == 1, autoCap, artScale);
        bool point = targetWidth % (gameWidth * scale) == 0 && targetHeight % (shownLines * scale) == 0;
        return new PictureLayout(margin, (windowWidth - targetWidth) / 2, (windowHeight - targetHeight) / 2, targetWidth, targetHeight, scale, point);
    }

    /// <summary>
    /// Automatic picture scale. Whole multiples with square pixels: the largest whole divisor of the multiple up to the
    /// cap (the window enlarges it with hard edges), unless the art needs more detail, then the multiple itself (up to 8).
    /// Whole multiples with 8:7 pixels: the multiple (lines stay exact, only the width is stretched smoothly). Fill: the
    /// next whole scale at or above the shown size, so the picture is only ever shrunk (sharp).
    /// </summary>
    public static int AutoScale(int targetWidth, int targetHeight, int gameWidth, int shownLines, int wholeMultiple, bool squarePixels, int cap = 4, int artScale = 1)
    {
        int art = Math.Clamp(artScale, 1, MaxPictureScale);
        if (wholeMultiple >= 1 && squarePixels)
        {
            for (int d = Math.Min(wholeMultiple, Math.Max(cap, art)); d >= 1; d--)
                if (wholeMultiple % d == 0 && d >= Math.Min(art, wholeMultiple)) return Math.Min(d, MaxPictureScale);
            return Math.Min(wholeMultiple, MaxPictureScale);
        }
        if (wholeMultiple >= 1) return Math.Clamp(wholeMultiple, 1, MaxPictureScale);
        double shown = Math.Max(targetWidth / (double)gameWidth, targetHeight / (double)shownLines);
        return Math.Clamp((int)Math.Ceiling(shown - 1e-9), art, MaxPictureScale);
    }
}

namespace YoNoid.Core.View;

/// <summary>
/// Where an object waiting off screen really is, from its screen byte and flags (the rules of <c>ObjectMotion</c>'s
/// shifts): <c>$C1</c> waits one screen left (X - 256), <c>$41</c> one screen right (X + 256); <c>$31</c> one screen up
/// (Y - 256), <c>$11</c> one screen down (Y + 256). Low bits 01 mean waiting (03 is on screen).
/// </summary>
public static class OffScreen
{
    public static int TrueX(byte x, byte flags) => (flags & 0xC3) switch
    {
        0xC1 => x - 256,
        0x41 => x + 256,
        _ => x,
    };

    public static int TrueY(byte y, byte flags) => (flags & 0x31) switch
    {
        0x31 => y - 256,
        0x11 => y + 256,
        _ => y,
    };
}

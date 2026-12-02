using YoNoid.Core.Player;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// Stands in for the objects code (M5) in replays: reads from the capture whether, in a frame, an object hurt the
/// player or struck the yo-yo, and makes the same calls the original's contact checks make at that point of the frame.
/// </summary>
public static class CaptureContacts
{
    public static Action<PlayerLogic> For(CaptureFrame before, CaptureFrame after) => logic =>
    {
        // The yo-yo's attribute byte shifts from $80 to 0 only when it strikes something.
        if (before.Ram(0x602) != 0 && before.Ram(0x682) == 0x80 && after.Ram(0x682) == 0x00)
            logic.Yoyo.Struck(vanish: after.Ram(0x602) == 0 && after.Ram(0x652) != 0xFF);
        // The hurt reaction sets the knockback bit.
        if ((before.Ram(0xA6) & (byte)PlayerFlags.HitKnockback) == 0 && (after.Ram(0xA6) & (byte)PlayerFlags.HitKnockback) != 0)
            logic.Hurt();
    };
}

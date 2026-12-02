namespace YoNoid.Core.Player;

/// <summary>
/// Level 1's own per-frame handler: the whole scene sways slowly up and down (rom-notes.md, "Milestone 4 research").
/// A counter runs every frame; its top bit picks the direction (128 frames each way), and the scroll moves 1 px every
/// 4 frames, or every 8 frames near the turning points. Every object's screen Y moves the opposite way so that
/// objects stay put in the level. Skipped during the hit knockback.
/// </summary>
public static class LevelSway
{
    /// <summary>Runs the sway for one frame over the 16 object slots (slot 0 = player).</summary>
    public static void Update(LevelState level, PlayerState p, ObjectTable objects)
    {
        if ((p.Flags & PlayerFlags.HitKnockback) != 0) return;
        int phase = level.SwayCounter & 0x70;
        bool slow = phase == 0 || phase == 0x70;
        bool move = (level.SwayCounter & (slow ? 7 : 3)) == 0;
        if (move)
        {
            bool down = (level.SwayCounter & 0x80) == 0;
            if (down) level.FineY++;
            else level.FineY--;
            objects.MoveOrigin(0, down ? 1 : -1);   // the objects stay put in the level: their bytes move below
            for (int slot = 0; slot < ObjectTable.Slots; slot++)
            {
                var o = objects[slot];
                if (down)
                {
                    if (o.Y == 0)
                    {
                        if (!o.IsEmpty) o.PushOffTop();   // pushed off the top
                        o.Y = 0xFF;
                    }
                    else o.Y--;
                }
                else
                {
                    if (o.Y == 0xFF)
                    {
                        if (!o.IsEmpty) o.Show();     // back from the top
                        o.Y = 1;
                    }
                    else o.Y++;
                }
            }
        }
        level.SwayCounter++;
        // (the handler then rotates three palette entries every 16 frames and tracks the furthest block reached: M5)
    }
}

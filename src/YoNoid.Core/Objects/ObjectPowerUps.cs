using YoNoid.Core.Player;

namespace YoNoid.Core.Objects;

/// <summary>What the magic launch (Down + B) leads to.</summary>
public enum MagicResult
{
    /// <summary>No magic: the yo-yo is thrown as usual.</summary>
    NormalThrow,
    /// <summary>Magic started; the rest of the yo-yo's frame (throw, pose timer) is skipped.</summary>
    Done,
    /// <summary>Magic $10 (long string) started, then the yo-yo is thrown.</summary>
    ThenThrow,
}

/// <summary>
/// Bank 3 entry 0, the part before the yo-yo: power-ups and magic. The active power is in $00DE (one bit per kind),
/// its time in $00DB ($FF = none; counted down every 64 frames, faster for some effects). Effects: the tremor
/// ($20, the screen shakes and the player freezes), the flash ($80, the palette darkens, brightens and is restored),
/// the sprite recolouring ($40), the halo item ($08, an object above the player), and the script-started lightning
/// flash ($00E1). At the end the sprite palette is restored. Both strong magics also defeat every enemy when their
/// time reaches 16 (in the object loop).
/// </summary>
public sealed partial class ObjectSystem
{
    /// <summary>Queues the sprite palette upload (the fixed-bank job); set by <see cref="Player.PlayerLogic"/>.</summary>
    public Action? QueueSpritePalette { get; set; }

    /// <summary>The video update queue (set by the play logic; the helper power-up writes into it).</summary>
    public Video.VideoQueue? Video { get; set; }

    private byte[] Pal => _level.Palette;

    /// <summary>The power-up part of bank 3 entry 0. Returns false where the original returns before the yo-yo part.</summary>
    public bool UpdatePowerUps()
    {
        if (_level.SwayRestart != 0) LightningFlash();
        if (World.PowerTime == 0xFF) return true;
        var de = _player.PowerUps;
        if ((de & Powers.Fast) == 0)
        {
            if ((de & Powers.Helper) != 0)
            {
                Helper();
                return false;
            }
            bool halo = (de & Powers.Halo) != 0 && Halo();
            if (!halo)
            {
                if ((de & Powers.Tremor) != 0)
                {
                    Tremor();
                    return false;
                }
                if ((de & Powers.Flash) != 0)
                {
                    Flash();
                    return false;
                }
            }
        }

        if ((_level.FrameCounter & 0x3F) == 0)
        {
            if (World.PowerTime == 0)
            {
                EndPower();
                return true;
            }
            World.PowerTime--;
        }
        if (World.PowerTime == 0)
        {
            World.PowerTime = 0xFF;
            EndPower();
            return true;
        }
        if (World.PowerTime < 3)
        {
            // The last seconds: the sprite colours blink back and forth.
            int t = _level.FrameCounter & 0x1F;
            if (t == 0) RestoreSpriteColours();
            else if (t == 0x10)
            {
                Pal[0x12] = Pal[0x32];
                QueueSpritePalette?.Invoke();
            }
        }
        return true;
    }

    private void EndPower()
    {
        World.ItemFlags &= 0xBF;
        if ((_player.PowerUps & Powers.Fast) != 0)
        {
            Sound(0);
            Sound(World.Music);
        }
        _player.Flags &= ~PlayerFlags.NoSpawns;
        _player.PowerUps = Powers.None;
        O[3].Clear();
        RestoreSpriteColours();
    }

    private void RestoreSpriteColours()
    {
        Pal[0x11] = 0x20;
        Pal[0x12] = 0x16;
        Pal[0x13] = 0x0F;
        QueueSpritePalette?.Invoke();
    }

    /// <summary>The end of a magic: the power is cleared and the level music restarts.</summary>
    private void EndMagic()
    {
        _player.PowerUps = Powers.None;
        Sound(0);
        Sound(World.Music);
    }

    /// <summary>Magic $20: the screen and the player shake 1 px every frame, alternating every 4 frames.</summary>
    private void Tremor()
    {
        if (--World.PowerTime == 0) EndMagic();
        if ((World.PowerTime & 4) == 0)
        {
            _level.FineY++;
            _player.ScreenY--;
        }
        else
        {
            _level.FineY--;
            _player.ScreenY++;
        }
        if (_player.ScreenY != 0) MagicPose();
        else EndMagic();
    }

    /// <summary>Magic $80: at fixed moments the palette is saved, darkened, brightened and restored, with a sound.</summary>
    private void Flash()
    {
        if (--World.PowerTime == 0) EndMagic();
        switch (World.PowerTime)
        {
            case 0x7B: PaletteEffect(0); break;
            case 0x78: PaletteEffect(1); break;
            case 0x76: Sound(0x15); break;
            case 0x71: PaletteEffect(2); break;
            case 0x21: PaletteEffect(3); break;
            default: MagicPose(); break;
        }
    }

    /// <summary>The player's picture while casting ($C6 in levels with item flag bit 3).</summary>
    private void MagicPose() => O[0].Frame = (World.ItemFlags & 8) != 0 ? _content.Common.MagicPoseSwimming : _content.Common.MagicPose;

    /// <summary>A short lightning flash started by a script command: palette effects at fixed frames of a 30-frame count.</summary>
    private void LightningFlash()
    {
        byte n = ++_level.SwayCounter;
        switch (n)
        {
            case 0x01: PaletteEffect(0); break;
            case 0x05 or 0x0F: PaletteEffect(4); break;
            case 0x0C or 0x16: PaletteEffect(3); break;
            case 0x1E: _level.SwayRestart = 0; break;
        }
    }

    /// <summary>
    /// Effects on the 16 background colours: 0 save them to the backup (only once: the backup's last byte starts as
    /// $FF), 1 darken, 2 brighten, 3 restore, 4 turn red (black stays). Then the upload is requested.
    /// </summary>
    private void PaletteEffect(int effect)
    {
        if (effect == 0 && Pal[0x2F] != 0xFF) return;
        for (int i = 0; i < 16; i++)
        {
            byte c = Pal[i];
            switch (effect)
            {
                case 0: Pal[0x20 + i] = c; break;
                case 1: if (c >= 0x10) Pal[i] = (byte)(c - 0x10); break;
                case 2: if (c != 0x0F) Pal[i] = c >= 0x10 ? (byte)0x20 : (byte)(c + 0x20); break;
                case 3: Pal[i] = Pal[0x20 + i]; break;
                case 4: if (c != 0x0F) Pal[i] = 0x16; break;
            }
        }
        _level.PaletteRequest = 0xFF;
    }

    /// <summary>Item power $08: an object (slot 3) floats above the player. Returns true when the power's timer then runs.</summary>
    private bool Halo()
    {
        O[3].CopyPresence(O[0]);
        byte y = (byte)(_player.ScreenY - 0x20);
        O[3].Script = y;
        O[3].Y = y;
        O[3].Frame = _content.Common.HaloPicture;
        O[3].X = _player.ScreenX;
        return y != 0;
    }

    /// <summary>
    /// Down + B with a magic power selected and enough scrolls (more than the cost minus one): $80 costs 10, $40 and
    /// $20 cost 5, $10 costs 2 (and is followed by a throw). Not while a power is active or the yo-yo is out.
    /// </summary>
    public MagicResult LaunchMagic()
    {
        if ((_player.PowerUps & (Powers.Flash | Powers.Tremor | Powers.LongString | Powers.Fast)) != 0 || !O[2].IsEmpty) return MagicResult.NormalThrow;
        var m = World.Magic;
        if ((m & Powers.Flash) != 0)
        {
            if (9 >= World.Scrolls) return MagicResult.NormalThrow;
            Spend(0x80, 10);
            return MagicResult.Done;
        }
        if ((m & Powers.Magic40) != 0)
        {
            if (4 >= World.Scrolls) return MagicResult.NormalThrow;
            Pal[0x12] = 0x0F;
            Pal[0x32] = 0x0F;
            O[3].Clear();
            _level.OtherRequest = 0xFF;
            Spend(0x0F, 5);
            return MagicResult.Done;
        }
        if ((m & Powers.Tremor) != 0)
        {
            if (4 >= World.Scrolls) return MagicResult.NormalThrow;
            Sound(0x17);
            Spend(0x80, 5);
            return MagicResult.Done;
        }
        if ((m & Powers.LongString) != 0)
        {
            if (1 >= World.Scrolls || !O[2].IsEmpty) return MagicResult.NormalThrow;
            Spend(0x70, 2);
            return MagicResult.ThenThrow;
        }
        return MagicResult.NormalThrow;
    }

    private void Spend(byte time, int scrolls)
    {
        World.PowerTime = time;
        _player.PowerUps = World.Magic;
        for (; scrolls > 0; scrolls--)
        {
            World.Scrolls--;
            LowerMeter(World.Scrolls);
        }
    }

    /// <summary>The scroll meter loses one step: the last tile that is not empty ($2D) goes down by one.</summary>
    private void LowerMeter(int scrolls)
    {
        var t = World.StatusTiles;
        int row = scrolls < 0x0A ? StatusBar.MeterFirstRow : StatusBar.MeterSecondRow;
        int x = 5;
        while (t[row + x] == 0x2D) x--;
        if (t[row + x] is 0x2F or 0x2E) t[row + x]--;
        World.StatusRequests = 0x80;
    }

    // ---- The helper power-up ($00DE bit 2, item $F4; bank 3). Tables in bank 3, read at runtime.
    private byte Bank3(int address) => _tables.InBank(3, address);

    /// <summary>
    /// The helper power-up: in up to three passes a helper object (slot 3) rises from the bottom of the screen while a
    /// 4-tile column is drawn upwards behind it in nametable 1, one row every 8 px. The time $00DB counts the passes
    /// (4 at the start); each pass begins with a sound, then the helper moves on sideways by a per-pass distance
    /// (it disappears past the screen's right edge). The power ends after the last pass.
    /// </summary>
    private void Helper()
    {
        var o = _player.Objects;
        if ((World.PowerTime & 0x80) != 0)
        {
            World.PowerTime = 4;
            return;
        }
        if (World.PowerTime == 4)
        {
            o[3].Show();
            HelperPass((byte)(0x20 - _level.FineX));
            return;
        }
        int x = World.PowerTime;
        byte y = --o[3].Script;
        if (y < _content.Objects.HelperPassTop[x])
        {
            int nx = o[3].X + _content.Objects.HelperStep[x];
            if (nx >= 0x100) o[3].Clear();
            HelperPass((byte)nx);
            return;
        }
        byte low = _content.Objects.HelperLowest[x];
        o[3].Y = y < low ? low : y;
        if ((y & 7) == 1) HelperRow(++_level.StandStill);
    }

    /// <summary>The start of a pass at screen X <paramref name="x"/> (none after the last).</summary>
    private void HelperPass(byte x)
    {
        Sound(0x1E);
        if (--World.PowerTime == 0)
        {
            _player.PowerUps = Powers.None;
            return;
        }
        _player.SurfacePush = _content.Objects.HelperColumns[World.PowerTime];   // reused here as the column's address (low byte)
        _level.StandStill = 0;
        HelperRow(0);
        var o = _player.Objects;
        o[3].Script = 0xBF;
        o[3].Y = 0xBF;
        o[3].Frame = _content.Common.HelperPicture;
        o[3].X = x;
    }

    /// <summary>
    /// One row of the helper's column, one tile row up from the last: 4 tiles from a bank 3 table (the second pass
    /// uses other tiles for rows 2-3), written at the start of the video queue without counting them, as the original
    /// does.
    /// </summary>
    private void HelperRow(int row)
    {
        if (World.PowerTime == 2 && row is 2 or 3) row += 2;
        int at = 0xB1F2 + Bank3(0xB1EA + row);
        _player.SurfacePush -= 0x20;
        Span<byte> entry = [0x26, _player.SurfacePush, 4, Bank3(at), Bank3(at + 1), Bank3(at + 2), Bank3(at + 3), 0];
        Video!.WriteAt(0, entry);
    }
}

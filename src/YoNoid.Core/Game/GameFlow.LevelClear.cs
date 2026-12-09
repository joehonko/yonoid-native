using YoNoid.Core.Objects;
using YoNoid.Core.Player;

namespace YoNoid.Core.Game;

/// <summary>
/// Mode 3, the level-clear sequence (fixed bank, bank 5 entry 1 and bank 1 entry 5; rom-notes.md, "Milestone 6
/// research"). Reached from the level-end item ($F1, sub-mode $F0) or a won pizza contest. Sub-mode $F0 sets up
/// screen 6 with only sprites shown; $F1-$F7 tally the leftover numbers into the score (the tally number at $0730,
/// then the timer), with waits between; $FF ends the level: the level number moves on (when the world flags are $FF)
/// and the transition (mode 5) leads to the next level's map screen.
/// </summary>
public sealed partial class GameFlow
{
    private void LevelClear()
    {
        switch (Level.SubMode)
        {
            case 0xFF:
                EndLevel();
                Player.Jumping = 0;
                return;
            case 0xF0:
                // (the original also stores $F0 and then $16 in $00F5: not modelled, purpose unknown)
                SetUpScreen(6);
                Flow.PpuMask = 0x16;
                if ((Level.SwayRestart & 0x80) != 0 || World.TallyTiles[1] != 0x30) Player.ObjectFlags = 1;
                Level.SubMode++;
                Level.SwayRestart = 0;
                return;
            case 4:
                SetUpScreen(4);
                Level.SubMode++;
                return;
        }
        if (Level.SubMode < 0xF0)
        {
            MinigameSequence();
            return;
        }
        switch (Level.SubMode & 0x0F)
        {
            case 1: StartTally(); break;
            case 2:
                Flow.PpuMask = 0x1E;
                WaitForPlayer();
                break;
            case 3: TallyNumber(); break;
            case 4 or 6: WaitForPlayer(); break;
            case 5: TallyTime(); break;
            case 7: Level.SubMode = 0xFF; break;
            default: throw new NotSupportedException($"Mode 3 sub-mode ${Level.SubMode:X2} is not ported.");
        }
    }

    /// <summary>$F1: without the level-end flags the tally is skipped; otherwise the tally screen's texts are queued.</summary>
    private void StartTally()
    {
        if (World.WorldFlags != 0xFF)
        {
            Level.SubMode = 0xFF;
            return;
        }
        Flow.ItemCounterStart = World.ItemCounter;
        Level.SwayRestart = 0;
        Flow.BackgroundChr = 9;
        for (int job = 0x27; job <= 0x2B; job++) QueueJob(job);
        NextTallyStep();
    }

    private void NextTallyStep()
    {
        Level.FrameCounter = 0;
        Level.SubMode++;
    }

    /// <summary>
    /// $F2/$F4/$F6: the timer tick is cleared, then the sequence moves on when frame counter bit 6 is set and the
    /// player is hidden or flagged off screen, or when bit 6 is clear and bit 7 set (as the original tests it).
    /// </summary>
    private void WaitForPlayer()
    {
        World.TimerTick = 0;
        byte fc = Level.FrameCounter;
        bool next = (fc & 0x40) != 0
            ? Player.ObjectFlags == 0 || (Player.ObjectFlags & 0x80) != 0
            : (fc & 0x80) != 0;
        if (next) Level.SubMode++;   // (unlike the other steps, the frame counter keeps running)
    }

    /// <summary>$F3: after 160 frames, every 4th frame the tally number loses 1 and the score gains a point, until 000.</summary>
    private void TallyNumber()
    {
        if (World.TimerTick < 0xA0)
        {
            World.TimerTick++;
            return;
        }
        if ((Level.FrameCounter & 3) != 0) return;
        if (!CountDown(World.TallyTiles, 1, 7))
        {
            NextTallyStep();
            return;
        }
        AddTallyPoint();
        QueueJob(0x2B);
        QueueJob(0x29);
    }

    /// <summary>
    /// $F5: every 4th frame the timer loses 1 and the score gains a point. At 000 a shown player is set visible,
    /// $070B goes up, and a text and a sound follow.
    /// </summary>
    private void TallyTime()
    {
        if ((Level.FrameCounter & 3) != 0) return;
        if (!CountDown(World.TimerTiles, 1, 5))
        {
            if (Player.ObjectFlags != 0)
            {
                Player.ObjectFlags = 3;
                Flow.Byte070B++;
                QueueJob(0x2D);
                World.Request(0x11);
            }
            NextTallyStep();
            return;
        }
        AddTallyPoint();
        QueueJob(0x2A);
        QueueJob(0x29);
    }

    /// <summary>
    /// A three-digit number as tiles ('0' = $30 on top, $40 below, the bottom row <paramref name="bottom"/> - <paramref name="top"/>
    /// places later): false when it is 000, otherwise it loses 1 with the borrow done digit by digit.
    /// </summary>
    private static bool CountDown(byte[] tiles, int top, int bottom)
    {
        if (tiles[top + 2] == 0x30 && tiles[top + 1] == 0x30 && tiles[top] == 0x30) return false;
        for (int d = 2; d >= 0; d--)
        {
            if (tiles[top + d] != 0x30)
            {
                tiles[top + d]--;
                tiles[bottom + d]--;
                return true;
            }
            tiles[top + d] = 0x39;
            tiles[bottom + d] = 0x49;
        }
        return true;
    }

    /// <summary>
    /// One point for the tally: the score's tens digit goes up, with the carry through the higher digits (never into
    /// the leftmost one); then the extra-life check and a sound.
    /// </summary>
    private void AddTallyPoint()
    {
        var t = World.StatusTiles;
        const int Top = StatusBar.ScoreTop, Bottom = StatusBar.ScoreBottom;
        for (int x = 4; x != 0; x--)
        {
            if (t[Top + x] != 0x39)
            {
                t[Top + x]++;
                t[Bottom + x]++;
                break;
            }
            t[Top + x] = 0x30;
            t[Bottom + x] = 0x40;
        }
        const int Thousands = StatusBar.ScoreThousands, Target = StatusBar.ExtraLifeTarget;
        if (t[Thousands] == t[Target])
        {
            if (t[Thousands] >= 0x38) t[Target] = 0x30;
            else t[Target] += 2;
            const int Ones = StatusBar.LivesOnes, OnesBottom = StatusBar.LivesOnesBottom;
            t[Ones]++;
            t[OnesBottom]++;
            if (t[Ones] >= 0x3A)
            {
                t[Ones] = 0x30;
                t[OnesBottom] = 0x40;
                t[Ones - 1]++;
                t[OnesBottom - 1]++;
            }
            World.Request(0x0B);
        }
        World.Request(0x11);
    }

    private void QueueJob(int job)
    {
        Logic.Jobs!.Queue(job, Logic.Video);
        Level.VideoQueue = (byte)Logic.Video.Length;
    }

    /// <summary>
    /// Bank 1 entry 5, the end of a level: counters cleared, the level number moves on when the world flags are $FF,
    /// powers cleared, and the transition (mode 5) leads to the level start (mode 2) of the next level.
    /// </summary>
    private void EndLevel()
    {
        Level.StandStill = 0;
        Flow.ClearedC2 = 0;
        World.StunLength = 0;
        if (World.WorldFlags == 0xFF) Level.Level++;
        Flow.NextMode = 2;
        Flow.NextSubMode = 0;
        Player.Jumping = 0;
        Level.Mode = GameMode.Transition;
        Level.SubMode = 0;
        Player.PowerUps = Powers.None;
        World.ItemFlags = 0;
        Flow.Checkpoint = 0;
        Flow.RestartPoint = -1;   // N13: the next level starts from its beginning
        if ((Player.Flags & PlayerFlags.NoSpawns) == 0) return;
        World.PowerTime = 0;
        Flow.ClearedC2 = 0;
        // The scroll meter goes back to its empty row and the scrolls to 0.
        Array.Copy(Content.Scenes.StatusStart, StatusBar.MeterFirstRow, World.StatusTiles, StatusBar.MeterFirstRow, StatusBar.MeterRowsLength);
        World.Scrolls = 0;
        if (Flow.PlayerState != 0) throw new NotSupportedException("The level end's two-player meter rows are not ported yet.");
    }
}

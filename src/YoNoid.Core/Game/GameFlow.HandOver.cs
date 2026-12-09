using YoNoid.Core.Objects;
using YoNoid.Core.Player;

namespace YoNoid.Core.Game;

/// <summary>
/// The bytes the original uses twice (N19, decision 0006 point 4): a scene keeps its own numbers where the level code
/// keeps others, so each finds what the other left behind. Here both have fields of their own; when a scene starts using
/// its bytes it takes the level code's values over, and when it ends its last values go back. In between the level
/// code does not touch these fields.
/// </summary>
public sealed partial class GameFlow
{
    /// <summary>Runs wherever the mode may have changed, before the code of the new mode: after the mode's logic, and where a replay starts.</summary>
    public void HandOver()
    {
        var text = Scenes.Text;
        bool active = HasTextBox;
        if (active != text.Active)
        {
            text.Active = active;
            HandOverText(text, active);
        }
        var moles = Scenes.Moles;
        active = Level.Mode == GameMode.Minigame;
        if (active != moles.HasTiles)
        {
            moles.HasTiles = active;
            for (int i = 0; i < 3; i++) Pass(active, ref O[7 + i].Stun, ref moles.ClockTiles[3 + i]);   // ($0359-$035B)
            for (int i = MoleGame.ScoreRowAt - WorldState.StatusTilesAt; i < World.StatusTiles.Length; i++)
                Pass(active, ref World.StatusTiles[i], ref moles.ScoreRow[i + WorldState.StatusTilesAt - MoleGame.ScoreRowAt]);
        }
        active = active && Level.SubMode >= 1;   // (the screen set-up of sub-mode 0 still writes the level code's values)
        if (active != moles.Active)
        {
            moles.Active = active;
            HandOverMoles(moles, active);
        }
        var contest = Scenes.Contest;
        active = Level.Mode == GameMode.Contest && Level.SubMode >= 5;   // (its two screens are set up before)
        if (active != contest.Active)
        {
            contest.Active = active;
            HandOverContest(contest, active);
        }
    }

    /// <summary>The modes with a text box: the typewriter runs in them.</summary>
    private bool HasTextBox => Level.Mode is GameMode.LevelClear or GameMode.Contest or GameMode.Story;

    /// <summary>One byte changes hands: to the scene (<paramref name="take"/>) or back to the level code.</summary>
    private static void Pass(bool take, ref byte level, ref byte scene)
    {
        if (take) scene = level;
        else level = scene;
    }

    private void HandOverMoles(MoleGame moles, bool take)
    {
        Pass(take, ref Player.LandingTimer, ref moles.Score);
        Pass(take, ref Player.AirCounter, ref moles.Goal);
        Pass(take, ref Level.PageLimit, ref moles.ClockLow);
        Pass(take, ref Level.PageLimitY, ref moles.ClockHigh);
        Pass(take, ref Player.Bumped, ref moles.ScheduleHigh);
        Pass(take, ref Player.Acceleration, ref moles.Ticks);
        Pass(take, ref Player.WalkDistance, ref moles.Moved);
        Pass(take, ref Player.WalkStep, ref moles.HammerStep);
        if (take) moles.Swing = (byte)Player.Flags;
        else Player.Flags = (PlayerFlags)moles.Swing;
    }

    private void HandOverContest(ContestState c, bool take)
    {
        Pass(take, ref Level.PageLimit, ref c.Half);
        Pass(take, ref Level.PageLimitY, ref c.Cursor);
        Pass(take, ref Level.SolidFrom, ref c.Streak);
        Pass(take, ref Level.SolidBefore, ref c.Verdict);
        Pass(take, ref World.RightColumn, ref c.LeftCount);
        Pass(take, ref World.ColumnStep, ref c.RightCount);
        Pass(take, ref Player.AirCounter, ref c.Ticks);
        Pass(take, ref Player.FractionY, ref c.ValueB);
        Pass(take, ref Player.JumpCleared, ref c.ValueA);
        Pass(take, ref Player.SlideCounter, ref c.PictureLow);
        Pass(take, ref World.PowerTime, ref c.PictureHigh);
        Pass(take, ref Flow.DemoTimer, ref c.LeftTaken);
        Pass(take, ref Flow.DemoIndex, ref c.RightTaken);
        Pass(take, ref World.TimerTiles[8], ref c.DoubleDigit);
        if (take)
        {
            (c.ChosenCard, c.DealtCard) = ((byte)World.ObjectList, (byte)(World.ObjectList >> 8));
            (c.ChosenCell, c.DealtCell) = ((byte)World.SecondObjectList, (byte)(World.SecondObjectList >> 8));
            c.Power = (byte)Player.PowerUps;
        }
        else
        {
            World.ObjectList = (ushort)(c.ChosenCard | c.DealtCard << 8);
            World.SecondObjectList = (ushort)(c.ChosenCell | c.DealtCell << 8);
            Player.PowerUps = (Powers)c.Power;
        }
    }

    private void HandOverText(TextBox text, bool take)
    {
        Pass(take, ref Player.BlinkTimer, ref text.Index);
        Pass(take, ref Player.LandingClearA, ref text.AddressLow);
        Pass(take, ref Player.JumpSpeed, ref text.MessageLow);
        Pass(take, ref Player.JumpLocked, ref text.MessageHigh);
        for (int s = ObjectSystem.FirstEnemySlot; s < ObjectTable.Slots; s++)
        {
            Pass(take, ref O[s].BoxTop, ref text.Buffer[s]);
            Pass(take, ref O[s].Hits, ref text.Buffer[0x10 + s]);
        }
    }
}

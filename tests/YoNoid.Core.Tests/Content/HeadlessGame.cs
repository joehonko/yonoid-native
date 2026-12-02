using YoNoid.Core.Content;
using YoNoid.Core.Game;
using YoNoid.Core.Player;
using YoNoid.Core.Ppu;

namespace YoNoid.Core.Tests.Content;

/// <summary>
/// The whole game from power-on with given content, stepped like the game window does (through <see cref="GameRun"/>:
/// busy set-up frames, the vblank's video updates and probe readback, the logic), without drawing. Starts on a test level.
/// </summary>
public sealed class HeadlessGame
{
    public GameRun Run { get; }
    public PlayerLogic Logic => Run.Logic;
    public GameFlow Flow => Run.Flow;
    public NesPpu Ppu => Run.Ppu;

    public HeadlessGame(GameContent content, ClassicData classic, int level) => Run = new GameRun(content, classic, level);

    /// <summary>One frame; code that is not ported yet fails the test.</summary>
    public void Step(Buttons held)
    {
        Run.Step(held);
        if (Run.Frozen != null) throw new InvalidOperationException($"not ported ({Run.Where}): {Run.Frozen}");
    }

    /// <summary>
    /// Taps Start until the level plays, then walks right, jumping now and then, like <c>--hold RJT</c> without the
    /// pauses, and with <paramref name="yoyo"/> throwing the yo-yo now and then. Calls <paramref name="onStep"/> after every
    /// step; stops when it returns false or after <paramref name="frames"/>. <paramref name="steer"/> may change the buttons during play.
    /// </summary>
    public void WalkRight(int frames, Func<int, bool> onStep, bool yoyo = false, Func<int, Buttons, Buttons>? steer = null)
    {
        for (int f = 0; f < frames; f++)
        {
            var held = Logic.Level.IsPlaying
                ? Buttons.Right | (f % 40 < 20 ? Buttons.A : Buttons.None) | (yoyo && f % 25 < 3 ? Buttons.B : Buttons.None)
                : f % 30 < 3 ? Buttons.Start : Buttons.None;
            if (steer != null && Logic.Level.IsPlaying) held = steer(f, held);
            Step(held);
            if (!onStep(f)) return;
        }
    }
}

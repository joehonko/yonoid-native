using YoNoid.Core.Audio;
using YoNoid.Core.Content;
using YoNoid.Core.Player;
using YoNoid.Core.Ppu;
using YoNoid.Core.Sprites;
using YoNoid.Core.View;

namespace YoNoid.Core.Game;

/// <summary>
/// The whole running game from power-on (N8): the logic, the flow, the hardware models (PPU, APU) and what the step
/// loop keeps between frames (busy set-up frames, last buttons, sprite order), stepped like the original's frame:
/// sound step, vblank video updates and probe readback, game logic, then the sprite list and the frame view. The window
/// and the headless tests both step through it; it is also the one object a save state or rewind copies
/// (<see cref="State.StateCopy"/>). The content and classic data are shared, never part of the state.
/// </summary>
public sealed partial class GameRun
{
    public GameContent Content { get; }
    public ClassicData Classic { get; }
    public PlayerLogic Logic { get; }
    public GameFlow Flow { get; }
    public NesPpu Ppu { get; }
    /// <summary>The sound hardware model: the engine's register writes of every step go in at the end of the step.</summary>
    public Apu Apu { get; }
    /// <summary>The level (or contest) picked for testing, 1 and false for a normal game: a save's input log replays from it.</summary>
    public int StartLevel { get; }
    public bool StartInContest { get; }
    /// <summary>The rules this run plays by (decision 0010); fixed for the whole run.</summary>
    public GameRules Rules { get; }
    public SpriteState Sprites { get; } = new();
    private readonly SpriteListBuilder _spriteList;

    /// <summary>What is on screen after the last step, in game terms; the native renderer draws from it (N3).</summary>
    public FrameView View { get; } = new();
    /// <summary>Builds <see cref="View"/>; its background base (the pack) is set by the window.</summary>
    public FrameViewBuilder ViewBuilder { get; } = new();
    /// <summary><see cref="View"/> shows the current screen: false from a screen set-up (picture off) until the first view built after it.</summary>
    public bool ViewBuilt { get; private set; }

    /// <summary>Frames left in which the original is still setting the screen up, picture off.</summary>
    public int Busy { get; private set; }
    public Buttons Previous { get; private set; }
    /// <summary>Set when the game reached code that is not ported yet: the game stays frozen on that frame.</summary>
    public string? Frozen { get; private set; }
    /// <summary>Steps run since power-on (busy set-up frames included, frozen ones not).</summary>
    public long Steps { get; private set; }
    /// <summary>The sound engine's register writes of the last step (also sent to <see cref="Apu"/>).</summary>
    public List<ApuWrite> SoundWrites { get; } = [];
    /// <summary>When not null, gets the sprite list as it was before each new one is built (the view check starts from it).</summary>
    public byte[]? OamBefore { get; set; }

    /// <param name="startLevel">A level (or its contest) picked for testing replaces the title's hand-over.</param>
    /// <param name="rules">The original's rules unless a departure was chosen (decision 0010).</param>
    public GameRun(GameContent content, ClassicData classic, int startLevel = 1, bool startInContest = false, int sampleRate = 44100,
        GameRules rules = default)
    {
        Content = content;
        Classic = classic;
        StartLevel = startLevel;
        StartInContest = startInContest;
        Rules = rules;
        Ppu = new NesPpu(classic.Chr);
        Apu = new Apu(sampleRate);
        _spriteList = new SpriteListBuilder(classic.SpriteLayouts);
        Logic = new PlayerLogic(content, classic: classic);
        Logic.Objects!.Rules = rules;
        Flow = new GameFlow(Logic, classic, Ppu);
        Flow.PowerOn();
        Apu.Write(0x4015, 0x0F);   // the original's start-up: channels on, five-step frame counter
        Apu.Write(0x4017, 0xC0);
        if (startLevel != 1 || startInContest)
        {
            Flow.TestLevel = startLevel;
            Flow.TestContest = startInContest;
        }
    }

    /// <summary>Where the game is, for messages: level and mode.</summary>
    public string Where => $"level {Logic.Level.Level}, mode {Logic.Level.Mode}.{Logic.Level.SubMode}";

    /// <summary>One frame with these buttons held. Returns true when it ended with a new sprite list and frame view (not busy, not frozen).</summary>
    public bool Step(Buttons held)
    {
        if (Frozen != null) return false;
        Steps++;
        SoundWrites.Clear();
        try
        {
            return StepFrame(held);
        }
        finally
        {
            SendSound();
        }
    }

    private bool StepFrame(Buttons held)
    {
        Flow.AudioFrame();
        if (Busy > 0)
        {
            // The original is still setting the screen up, picture off. The vblank that ends the set-up already sends
            // the queued updates (the new palette, black when the screen fades in) before the picture comes back.
            if (--Busy == 0) Logic.Video.Apply(Ppu);
            return false;
        }
        var pressed = held & ~Previous;
        Previous = held;

        // Vblank: last frame's video updates, then the probe readback; then the game logic and the sprite list.
        Logic.Video.Apply(Ppu);
        Logic.Probes.ReadBack(Ppu);
        try
        {
            Flow.Step(held, pressed);
        }
        catch (NotSupportedException e)
        {
            Frozen = e.Message;
            return false;
        }
        Logic.Objects!.World.Sounds.Clear();
        if (Flow.Stopped)
        {
            Frozen = $"mode {Logic.Level.Mode} is not ported yet";
            return false;
        }
        CheckpointStep();   // N13: may take a snapshot, or put the run back to it (then the rest runs on the snapshot)
        Busy = Flow.Flow.BusyFrames;
        if (Busy > 0)
        {
            ViewBuilt = false;   // the view still holds the screen before: never drawn again
            return false;
        }
        Sprites.FirstSlot = Logic.Level.SpriteOrderHint;
        Sprites.SecondSlot = Logic.Objects.World.SecondSpriteSlot;
        Sprites.LevelSetOverride = Flow.Flow.SpriteSet;
        byte rotation = Sprites.Rotation;
        if (OamBefore != null) Ppu.Oam.CopyTo(OamBefore, 0);
        _spriteList.Build(Logic.Player.Objects, Sprites, Logic.Level.Level, Ppu.Oam, Ppu.TopCut);
        ViewBuilder.Build(View, Flow, Sprites.FirstSlot, Sprites.SecondSlot, rotation);
        ViewBuilt = true;
        return true;
    }

    /// <summary>The engine's register writes of this step go to the hardware model (in order, before the next samples are rendered).</summary>
    private void SendSound()
    {
        var writes = Flow.Audio.Writes;
        SoundWrites.AddRange(writes);
        foreach (var w in writes) Apu.Write(w.Address, w.Value);
        writes.Clear();
    }

    /// <summary>The sprite list of <see cref="View"/> rebuilt the frame view's way (the view check); returns the new sprite rotation.</summary>
    public byte BuildSpriteList(Span<byte> oam) => _spriteList.Build(View, oam);
}

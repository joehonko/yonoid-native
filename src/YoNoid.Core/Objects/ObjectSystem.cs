using YoNoid.Core.Content;
using YoNoid.Core.Player;

namespace YoNoid.Core.Objects;

/// <summary>
/// The original's object system (PRG bank 1 and the spawner in the fixed bank), ported routine by routine: spawning
/// from the column triggers, set-up from the kind tables, the per-frame loop with its script interpreter, movement,
/// the shift on scroll, and the contact checks with the player and the yo-yo. Split over several files by topic.
/// Behaviour notes: rom-notes.md, "Milestone 5 research".
/// </summary>
public sealed partial class ObjectSystem
{
    public const int FirstEnemySlot = 7;

    private readonly PlayerState _player;
    private readonly LevelState _level;
    private readonly ProbeQueue _probes;
    private readonly ClassicData _tables;
    private readonly GameContent _content;

    public WorldState World { get; }
    private ObjectTable O => _player.Objects;

    /// <summary>The run's rules (decision 0010), set once when the run is made.</summary>
    public Game.GameRules Rules { get; set; }

    public ObjectSystem(PlayerState player, LevelState level, ProbeQueue probes, ClassicData tables, GameContent content, WorldState? world = null)
    {
        _content = content;
        _player = player;
        _level = level;
        _probes = probes;
        _tables = tables;
        World = world ?? new WorldState();
    }

    private KindDef KindOf(int kind) => _content.Kinds[kind];

    /// <summary>The rules of a script number (none for 0, $FF and numbers without a script).</summary>
    private ScriptRules ScriptRulesOf(int script) => _content.Scripts[script]?.Rules ?? ScriptRules.None;

    /// <summary>Called by the hurt reaction; set by <see cref="PlayerLogic"/>.</summary>
    public Action? HurtPlayer { get; set; }

    /// <summary>Moves the player when the object he stands on moves. Arguments: direction (0 left, 1 right, 2 up, 3 down), pixels.</summary>
    public Action<int, int>? CarryPlayer { get; set; }

    /// <summary>A sound request (the original's sound queue; no audio until M6).</summary>
    private void Sound(byte id) => World.Request(id);

    /// <summary>The frame counter's lowest bit: many routines alternate between even and odd frames.</summary>
    private bool OddFrame => (_level.FrameCounter & 1) != 0;
}

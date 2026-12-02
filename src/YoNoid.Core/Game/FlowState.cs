namespace YoNoid.Core.Game;

/// <summary>
/// The game-flow variables of the original (screen set-up, level start, deaths, pause, fades, game over), one field
/// per RAM byte. Meanings: rom-notes.md, "Milestone 5 research". Several bytes are only carried along because the
/// set-up writes them and later code (other levels, the title, two-player games) reads them.
/// </summary>
public sealed class FlowState
{
    /// <summary>$006E: the status bar split is on.</summary>
    public byte SplitOn;
    /// <summary>$007A: the split line (sprite 0's Y; $AE in level 1, 0 = no status bar).</summary>
    public byte SplitLine;
    /// <summary>$0061: copy of PPUMASK (rendering switches).</summary>
    public byte PpuMask;
    /// <summary>$006A: paused (not 0).</summary>
    public byte Paused;
    /// <summary>$0350: the frame counter when the game was paused (restored on unpausing).</summary>
    public byte PausedFrame;
    /// <summary>$0080: the screen's palette number (bit 7: fade in from black).</summary>
    public byte PaletteNumber;
    /// <summary>$00B7: step of the current fade (0-3).</summary>
    public byte FadeStep;
    /// <summary>$00B9: when set, a fade-out only darkens the background colours.</summary>
    public byte FadeHalf;
    /// <summary>$03FA / $03FB: a mid-level checkpoint was passed / is being used for this set-up.</summary>
    public byte Checkpoint, CheckpointUsed;
    /// <summary>
    /// N13 (checkpoints rule, decision 0012): the restart point a lost life starts the level again from, an index into
    /// <c>GameContent.Checkpoints</c> (-1 = none). Not the original's RAM.
    /// </summary>
    public int RestartPoint = -1;
    /// <summary>N13 (checkpoints rule): a life was lost with lives left; once the fade is over the run goes back to its checkpoint snapshot (<see cref="GameRun"/>).</summary>
    public bool ReturnToCheckpoint;
    /// <summary>$0329: the level to (re)start.</summary>
    public byte StartLevel;
    /// <summary>$00AD / $00AE: game mode and sub-mode after the death transition.</summary>
    public byte NextMode, NextSubMode;
    /// <summary>$00E5: sprite layout set picked by the set-up (0 = by level).</summary>
    public byte SpriteSet;
    /// <summary>$07E0 / $07E1: CHR banks of the sprites and the playfield.</summary>
    public byte SpriteChr, BackgroundChr;
    /// <summary>$00D6: step of the crush animation.</summary>
    public byte CrushStep;
    /// <summary>$00D9: the player's page when he lost the life.</summary>
    public byte DeathPage;
    /// <summary>$0320: two-player / continue state (0 in a one-player game).</summary>
    public byte PlayerState;
    /// <summary>$070B: raised by the level-clear tally when the time was counted with the player shown; read by the title (meaning Hypothesis).</summary>
    public byte Byte070B;
    /// <summary>$0701: the level reached (for the map screen).</summary>
    public byte LevelReached;
    /// <summary>$0708: set at the game over from the frame counter (read by the title).</summary>
    public byte GameOverPick;
    /// <summary>$0700, $0703, $0704-$0705: two-player bookkeeping read at the level start.</summary>
    public byte TwoPlayers, PlayerOneActive;
    public byte[] PerPlayer { get; } = new byte[2];
    /// <summary>$00BC: copied from the per-player byte at the level start.</summary>
    public byte PlayerByte;
    /// <summary>$00C3: blink time restored at the level start (and reset by pausing).</summary>
    public byte StartBlink;
    /// <summary>$00B4, $00BA, $00BB: cleared before the level set-up (other levels' state).</summary>
    public byte ClearedB4, ClearedBA, ClearedBB;
    /// <summary>$00C2: cleared by deaths and some items.</summary>
    public byte ClearedC2;
    /// <summary>$03F9: start value of the item counter.</summary>
    public byte ItemCounterStart;
    /// <summary>$07DF: set to $80 at the level start (reader not traced).</summary>
    public byte Byte07DF;
    /// <summary>$00ED, $00EE, $00EF: demo playback counters (reset by deaths).</summary>
    public byte DemoTimer, DemoIndex, DemoButtons;

    /// <summary>Frames the screen stays black after a set-up (the original's set-up runs for several frames with rendering off).</summary>
    public int BusyFrames;
}

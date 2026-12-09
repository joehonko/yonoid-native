using YoNoid.Core.Player;

namespace YoNoid.Core.Game;

/// <summary>
/// The state of the scene screens (title, story, text box, pizza contest, hidden minigame), N19. The original keeps
/// it in bytes that the level code uses for other things; here each scene has fields of its own.
/// </summary>
public sealed class SceneState
{
    /// <summary>$0065: the newly pressed buttons of this frame as the scenes see them (the text box presses A by itself; the demo plays its own).</summary>
    public Buttons Pressed;
    /// <summary>$0067: the held buttons of this frame.</summary>
    public Buttons Held;
    /// <summary>$00E4: the title's idle ticks, one every 64 frames.</summary>
    public byte TitleIdleTicks;
    /// <summary>$008E: the running scene's place in its sequence: the minigame intro's step, the mole schedule's next entry, the contest's next card to turn face up.</summary>
    public byte Progress;
    public TextBox Text { get; } = new();
    public ClosingBox ClosingBox { get; } = new();
    public MoleGame Moles { get; } = new();
    public ContestState Contest { get; } = new();
}

/// <summary>
/// The text box of the level clear, the contest and the story screens. Except for the waiting frames, the address's high
/// byte and the end of the buffer, its bytes belong to the player and the objects during play (<see cref="GameFlow.HandOver"/>).
/// </summary>
public sealed class TextBox
{
    /// <summary>The text box is using the bytes it shares with the level code.</summary>
    public bool Active;
    /// <summary>$00A8: read position in <see cref="Buffer"/>; with bit 7 set the box's background jobs are running (the low bits count them).</summary>
    public byte Index;
    /// <summary>$00AB / $00AC: video address of the next character (high byte 0 = nothing is being typed).</summary>
    public byte AddressHigh, AddressLow;
    /// <summary>$00CE / $00CF: the message's address in the original's data (only written).</summary>
    public byte MessageLow, MessageHigh;
    /// <summary>$00E7: quiet frames since the message was typed.</summary>
    public byte WaitFrames;
    /// <summary>$0380: the message being typed, ended by a 0.</summary>
    public byte[] Buffer { get; } = new byte[0x70];

    public bool Typing => AddressHigh != 0;
}

/// <summary>The box that closes in on the screen before the hidden minigame ($0570-$057D).</summary>
public sealed class ClosingBox
{
    /// <summary>$0571 / $0570: steps left on this round, sideways and up and down.</summary>
    public byte Columns, Rows;
    /// <summary>$0573 / $0572: steps of the round, two fewer each time.</summary>
    public byte NextColumns, NextRows;
    /// <summary>$0574: the tile of the first step.</summary>
    public byte Tile;
    /// <summary>$0576-$057D: the four drawing corners in screen pixels.</summary>
    public byte[] X { get; } = new byte[4];
    public byte[] Y { get; } = new byte[4];
}

/// <summary>
/// The hidden minigame's play (mode 4). Most of its bytes belong to the level code
/// during play (<see cref="GameFlow.HandOver"/>). The moles and the hammer are objects (<see cref="MoleObjects"/>).
/// </summary>
public sealed class MoleGame
{
    public const int ScoreRowAt = 0x04EA, ScoreCells = 0x14;

    /// <summary>The play is using the bytes it shares with the level code (from its second set-up step on).</summary>
    public bool Active;
    /// <summary>The same for <see cref="ClockTiles"/> and <see cref="ScoreRow"/>, from the mode's start (the set-up draws them).</summary>
    public bool HasTiles;
    /// <summary>$00D0 / $00B0: points so far, and the points that win.</summary>
    public byte Score, Goal;
    /// <summary>$0090 / $0091: frames since the start, the schedule's time.</summary>
    public byte ClockLow, ClockHigh;
    /// <summary>$0074 / $0075: where the schedule is in the original's data (bank 5).</summary>
    public byte ScheduleLow, ScheduleHigh;
    /// <summary>$00C8: +1 every frame; the clock digits move every 64.</summary>
    public byte Ticks;
    /// <summary>$00A6: the hammer: bit 7 swinging, bit 6 its striking frames, $20 stunned.</summary>
    public byte Swing;
    /// <summary>$00CB / $00B5: frames walked since the last walking picture, and that picture (0-3).</summary>
    public byte Moved, HammerStep;
    /// <summary>$00E6: the direction of the last wall probe.</summary>
    public byte LastDirection;
    /// <summary>$0356: the clock's two tile rows, each a count (2) and the two digits.</summary>
    public byte[] ClockTiles { get; } = new byte[6];
    /// <summary>$04EA: the score row: a count, then 20 cells ($50 half, $51 whole).</summary>
    public byte[] ScoreRow { get; } = new byte[ScoreCells + 1];
}

/// <summary>The minigame's meaning of the shared object fields.</summary>
public static class MoleObjects
{
    extension(GameObject o)
    {
        /// <summary>$0640: 0 coming up, 1-3 its kind's timings ($02 fully up), bit 7 hit.</summary>
        public byte MoleState { get => o.Script; set => o.Script = value; }
        /// <summary>$0650: frames in this state, or left to blink once hit.</summary>
        public byte MoleTimer { get => o.ScriptPos; set => o.ScriptPos = value; }
        /// <summary>$0680: the hole it comes up in.</summary>
        public byte Hole { get => o.Attributes; set => o.Attributes = value; }
        /// <summary>$0640 of the hammer: frames left stunned.</summary>
        public byte StunFrames { get => o.Script; set => o.Script = value; }
        /// <summary>$0650 of the hammer: frames since the swing began.</summary>
        public byte SwingFrames { get => o.ScriptPos; set => o.ScriptPos = value; }
    }
}

/// <summary>
/// The pizza contest (mode 10). Its bytes, except the boards, the cards and the countdown, belong to the level code
/// during play (<see cref="GameFlow.HandOver"/>). What the cards and counters mean is a Hypothesis; the names are
/// guesses from how the bytes are used.
/// </summary>
public sealed class ContestState
{
    /// <summary>Where each of the six card rows starts in <see cref="Cards"/> (rows A-C left, D-F right).</summary>
    public const int RowA = 0, RowB = 7, RowC = 14, RowD = 21, RowE = 28, RowF = 35;

    /// <summary>The contest is using the bytes it shares with the level code (from sub-mode 5 on, after its screens' set-up).</summary>
    public bool Active;
    /// <summary>$0090: bit 7 set while the right-hand board is the one being worked on.</summary>
    public byte Half;
    /// <summary>$0091: the cursor's cell, 1-20.</summary>
    public byte Cursor;
    /// <summary>$0094: a counter of equal results (bit 7 / bit 6 mark which side).</summary>
    public byte Streak;
    /// <summary>$0095: 0 equal, bit 7 the first value lower, bit 6 higher.</summary>
    public byte Verdict;
    /// <summary>$0097 / $0098: cards left per side.</summary>
    public byte LeftCount, RightCount;
    /// <summary>$009A-$009D: this turn's two cards and the cells they came from.</summary>
    public byte ChosenCard, DealtCard, ChosenCell, DealtCell;
    /// <summary>$00B0: the turn timer, and other waits.</summary>
    public byte Ticks;
    /// <summary>$00CD / $00CC: the values of the chosen and the dealt card.</summary>
    public byte ValueA, ValueB;
    /// <summary>$00DA / $00DB: the address of the last card picture drawn (only written).</summary>
    public byte PictureLow, PictureHigh;
    /// <summary>$00DE: the power played this turn: 1 doubles, 2 triples, 4 and 8 end the turn their own way.</summary>
    public byte Power;
    /// <summary>$00ED / $00EE: cards taken per side.</summary>
    public byte LeftTaken, RightTaken;
    /// <summary>$07D8 / $07D9: digit tiles of the two powers that can be held more than once.</summary>
    public byte DoubleDigit, TripleDigit;
    /// <summary>$03FF: the countdown of the player's turn.</summary>
    public byte Countdown;
    /// <summary>$03F6-$03F8 and $03FC-$03FE: its two tile rows, each a count and two tiles.</summary>
    public byte[] CountdownTiles { get; } = new byte[6];
    /// <summary>$05D0: the 16 cards to deal.</summary>
    public byte[] Board { get; } = new byte[0x10];
    /// <summary>$05E0: the 20 cells to choose from (bit 7: a power).</summary>
    public byte[] Prizes { get; } = new byte[0x14];
    /// <summary>$0786: the six rows of cards, each a count and six cells ($1E a card, $1F taken); one spare byte that searches may read.</summary>
    public byte[] Cards { get; } = new byte[43];

    public bool LeftUntouched => Cards[RowA + 6] == 0x1E;
    public bool RightUntouched => Cards[RowD + 6] == 0x1E;
}

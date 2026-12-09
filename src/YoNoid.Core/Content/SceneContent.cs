namespace YoNoid.Core.Content;

/// <summary>The game's palettes and graphics-bank pairs, picked by the screens (N20, <c>content/colours.json</c>).</summary>
public sealed record ColourData
{
    /// <summary>The screen palettes by number (a screen's <see cref="ScreenDef.PaletteNumber"/> without bit 7).</summary>
    public required ScreenPalette[] Palettes { get; init; }
    /// <summary>The graphics banks a screen shows, by the low 6 bits of its <see cref="ScreenDef.Chr"/>.</summary>
    public required GraphicsBanks[] Banks { get; init; }

    /// <summary>The 32 colours of a palette: background, then sprites.</summary>
    public byte Colour(int palette, int entry)
    {
        var p = Palettes[palette & 0x7F];
        return entry < 16 ? p.Background[entry] : p.Sprites[entry - 16];
    }
}

/// <summary>Four colours (system colour numbers) for each of four background and four sprite palettes.</summary>
public sealed record ScreenPalette(byte[] Background, byte[] Sprites);

/// <summary>A pair of 4 KB graphics banks; 255 keeps the one in use.</summary>
public sealed record GraphicsBanks(byte Sprites, byte Background);

/// <summary>Small tables of the title, the status bar, the text box, the ending and tiles the play code draws (N20, <c>content/scenes.json</c>).</summary>
public sealed record SceneTables
{
    /// <summary>The status bar's first rows at a new game: lives and the two scroll meter rows (each row starts with its count).</summary>
    public required byte[] StatusStart { get; init; }
    /// <summary>The score rows at a new game (14 bytes), then the 4 bytes the original's copy runs on into.</summary>
    public required byte[] ScoreStart { get; init; }
    /// <summary>The level tally's rows at a new game.</summary>
    public required byte[] TallyStart { get; init; }
    /// <summary>The magic icon with no magic chosen.</summary>
    public required byte[] NoMagicIcon { get; init; }
    /// <summary>The tile after CONTINUE, by the number of continues used (0-7).</summary>
    public required byte[] ContinueTiles { get; init; }
    /// <summary>The screen job for each status bar request (bits 7 to 1).</summary>
    public required byte[] StatusJobs { get; init; }
    /// <summary>The text box's first character's video address (high, low): level clear, contest, story.</summary>
    public required byte[][] TextPlaces { get; init; }
    /// <summary>The closing screen's three letters, each a one-tile video write.</summary>
    public required byte[][] EndLetters { get; init; }
    /// <summary>Level 2's changed blocks, 4 tiles per row: cracked (3), then sinking (3).</summary>
    public required byte[][] ChangedBlocks { get; init; }
    /// <summary>The helper power-up's column, 4 tiles per row (8 rows).</summary>
    public required byte[][] HelperRows { get; init; }
}

/// <summary>The pizza contest's tables (N20, <c>content/contest.json</c>). Tables per level have an unused entry 0.</summary>
public sealed record ContestData
{
    /// <summary>Per level: which of <see cref="Rivals"/> plays.</summary>
    public required byte[] RivalOfLevel { get; init; }
    public required ContestRival[] Rivals { get; init; }
    /// <summary>Per level: how many cards the rival's board lacks at the start.</summary>
    public required byte[] CardsRemoved { get; init; }
    /// <summary>One board row at the start: its count, then the card tiles.</summary>
    public required byte[] BoardRow { get; init; }
    /// <summary>Per level: where its deals start in <see cref="Deals"/>.</summary>
    public required byte[] DealOfLevel { get; init; }
    /// <summary>The rival's cards: 16 rows of 16, picked by level and score digits.</summary>
    public required byte[][] Deals { get; init; }
    /// <summary>Noid's cards: levels 1-7 (two rows), then 8-14 (two rows); cells 0, 5, 10 and 15 are for the powers.</summary>
    public required byte[][] PlayerCards { get; init; }
    /// <summary>The value of each card number.</summary>
    public required byte[] CardValues { get; init; }
    /// <summary>Card pictures: 0 empty, 1-6 pizzas, 7-10 the powers, 11 a blank.</summary>
    public required CardPicture[] CardPictures { get; init; }
    /// <summary>Noid's board: cell 0 is the played card, 1-20 the board.</summary>
    public required ContestCell[] PlayerCells { get; init; }
    /// <summary>The rival's board: cell 0 is the played card, 1-16 the board, 17 the cursor's place past the last cell.</summary>
    public required ContestCell[] RivalCells { get; init; }
    /// <summary>The two power counters as video writes; 254 and 255 stand for their digits.</summary>
    public required byte[] CounterWrites { get; init; }
    /// <summary>The turn timer's four tiles, by the count left.</summary>
    public required byte[][] Countdown { get; init; }
    /// <summary>The verdict picture by how far apart the two values are.</summary>
    public required byte[] DifferencePictures { get; init; }
}

/// <summary>A contest rival: his three sprite colours, first picture and sprite graphics bank.</summary>
public sealed record ContestRival(byte[] Colours, byte Picture, byte SpriteBank);

/// <summary>A card's 4x4 tiles and colour byte; <paramref name="ClassicAddress"/> is compared by the replays.</summary>
public sealed record CardPicture(int ClassicAddress, byte[] Tiles, byte Colours);

/// <summary>A board cell: its video address (<paramref name="High"/> counts from $20), the low byte of its colour address, the cursor's place.</summary>
public sealed record ContestCell(byte High, byte Low, byte ColoursLow, byte CursorX, byte CursorY);

/// <summary>The hidden minigame's tables (N10b, N20, <c>content/minigame.json</c>). Tables per variant (1-4) have an unused entry 0.</summary>
public sealed record MinigameData
{
    /// <summary>Per level: the variant it plays (0 = none).</summary>
    public required byte[] VariantOfLevel { get; init; }
    /// <summary>Per variant: points to win, the hammer's start, the palettes of screens 2 and 4, screen 2's first solid tile.</summary>
    public required byte[] Goals { get; init; }
    public required byte[] StartX { get; init; }
    public required byte[] Palettes { get; init; }
    public required byte[] ScenePalettes { get; init; }
    public required byte[] SolidFrom { get; init; }
    /// <summary>The clock's two tile rows at the start.</summary>
    public required byte[] ClockStart { get; init; }
    /// <summary>The closing box: its four corners, where each goes in the video queue, and the nametables' high address bytes.</summary>
    public required byte[][] BoxCorners { get; init; }
    public required byte[] BoxQueuePlaces { get; init; }
    public required byte[] PageHigh { get; init; }
    /// <summary>The figures after the game (slots 13-15: flags, x, y) and their first picture per variant (from variant 1).</summary>
    public required byte[][] ResultFigures { get; init; }
    public required byte[] ResultPictures { get; init; }
    /// <summary>Variant 3's intro: sprite colour writes, and the circle the figures move on.</summary>
    public required byte[] IntroColours { get; init; }
    public required byte[] CircleX { get; init; }
    public required byte[] CircleY { get; init; }
    /// <summary>The holes' places.</summary>
    public required byte[] HoleX { get; init; }
    public required byte[] HoleY { get; init; }
    /// <summary>Per mole kind: frames going up, waiting up, going down, gone (0 = the state is left out).</summary>
    public required byte[][] MoleTimings { get; init; }
    /// <summary>Mole pictures: per variant two of the small and two of the big mole, then the bomb and the clock mole.</summary>
    public required byte[] MolePictures { get; init; }
    /// <summary>What slots 7-15 become when a bomb stuns the player: flags, x, y.</summary>
    public required byte[][] StunFigures { get; init; }
    public required MoleSchedule[] Schedules { get; init; }
    /// <summary>The schedule played: four per variant.</summary>
    public required byte[] SchedulePicks { get; init; }
}

/// <summary>When which mole comes up where. <paramref name="ClassicAddress"/> is the handle the game's state keeps.</summary>
public sealed record MoleSchedule(int ClassicAddress, MoleEntry[] Moles);

/// <summary><paramref name="Time"/> in frames from the start.</summary>
public readonly record struct MoleEntry(int Time, byte Hole, byte Kind);

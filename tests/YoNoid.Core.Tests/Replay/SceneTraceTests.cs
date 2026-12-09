using System.Runtime.InteropServices;
using Xunit.Abstractions;
using YoNoid.Core.Game;
using YoNoid.Core.Player;
using YoNoid.Core.Tests.Classic;
using YoNoid.Core.Tests.Content;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// N19: the scene screens (title, story, demo, contest, hidden minigame, ending) played with made-up buttons, beyond what
/// the captures cover. After every step the game's memory, the video memory and the sound engine's go into a running
/// hash, compared every <see cref="Every"/> steps with <c>SceneTraces.txt</c>, recorded from the code before the scenes
/// became typed state (hashes only). A chosen gameplay change records it again: run this test with the environment variable
/// <c>YONOID_RECORD_SCENES</c> naming a file to write, one line per run.
/// </summary>
[Trait("Category", "Rom")]
public class SceneTraceTests(ITestOutputHelper output)
{
    private const int Every = 250;

    private static readonly ClassicCell[] Cells = ClassicState.ObjectColumns(0).Concat(ClassicState.Player).Concat(ClassicState.Level)
        .Concat(ClassicState.World).Concat(ClassicState.Requests).Concat(ClassicState.Palette).Concat(ClassicState.ScrollBuffers)
        .Concat(ClassicState.Flow).ToArray();

    /// <summary>The scenes' own bytes outside those cells (the text buffer is left out: the video memory shows the text).</summary>
    private static readonly int[] SceneBytes =
    [
        0x65, 0x67, 0x8E, 0xAB, 0xE4, 0xE6, 0xE7, .. Enumerable.Range(0x356, 6), .. Enumerable.Range(0x3F6, 3), .. Enumerable.Range(0x3FC, 4),
        .. Enumerable.Range(0x4F0, 15), .. Enumerable.Range(0x570, 14), .. Enumerable.Range(0x5D0, 36), .. Enumerable.Range(0x786, 42), 0x7D9,
    ];

    private static readonly Dictionary<int, ClassicCell> ByAddress = Cells.Concat(ClassicState.AllScenes).GroupBy(c => c.Address).ToDictionary(g => g.Key, g => g.First());

    private static byte ReadScene(GameFlow flow, int address) => ByAddress.TryGetValue(address, out var c) ? c.Get(ClassicTarget.Of(flow)) : (byte)0;   // (0: a byte the scenes never use)

    private static void WriteScene(GameFlow flow, int address, byte value) => ByAddress[address].Set(ClassicTarget.Of(flow), value);

    public static IEnumerable<object[]> Runs()
    {
        yield return ["idle", 1, 0, 9000];
        yield return ["taps", 1, 1, 9000];
        yield return ["taps", 1, 2, 9000];
        yield return ["ending", 15, 0, 7000];
        foreach (int level in new[] { 1, 3, 5, 7, 9, 11, 13, 14 })
            for (int seed = 0; seed < 3; seed++) yield return ["contest", level, seed, 20000];
        yield return ["contest", 14, 3, 40000];   // (through lost lives to the game over and the continue menu)
        foreach (int level in new[] { 2, 6, 7, 9 })
            for (int seed = 0; seed < 3; seed++) yield return ["minigame", level, seed, 8000];
    }

    [SkippableTheory]
    [MemberData(nameof(Runs))]
    public void Scenes_play_as_recorded(string kind, int level, int seed, int steps)
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        var run = new GameRun(TestContent.For(rom), TestContent.ClassicFor(rom), level, kind == "contest");
        var target = ClassicTarget.Of(run.Flow);
        var random = new Random(level * 100 + seed);
        var held = Buttons.None;
        bool started = false, won = false;
        int playing = 0, points = 0;
        ulong hash = 14695981039346656037;
        var hashes = new List<string>();
        var modes = new SortedSet<string>();
        var bytes = new byte[Cells.Length + SceneBytes.Length];
        for (int f = 0; f < steps && run.Frozen == null; f++)
        {
            var l = run.Logic.Level;
            if (kind == "contest" && l.Mode == GameMode.Contest && l.SubMode == 5 && !started)
            {
                started = true;
                if (seed != 0) run.Logic.Objects!.World.ItemCounter = (byte)(seed == 1 ? 0xBB : 0x2D);   // pizza powers to spend
            }
            if (kind == "minigame" && l.IsPlaying && !started && ++playing == 60 + seed)
            {
                started = true;   // as touching item $F0 does
                l.Mode = GameMode.LevelClear;
                l.SubMode = 0;
                run.Flow.Flow.PlayerState = 0;
            }
            if (kind == "minigame" && seed == 2 && l.Mode == GameMode.Minigame && l.SubMode == 2 && !won)
            {
                won = true;
                WriteScene(run.Flow, 0xD0, 60);   // enough points to win
            }
            held = Press(kind, run, seed, f, random, held);
            run.Step(held);
            modes.Add($"{l.Mode}.{l.SubMode:X2}");
            if (l.Mode == GameMode.Minigame) points = Math.Max(points, ReadScene(run.Flow, 0xD0));
            for (int i = 0; i < Cells.Length; i++) bytes[i] = Cells[i].Get(target);
            for (int i = 0; i < SceneBytes.Length; i++) bytes[Cells.Length + i] = ReadScene(run.Flow, SceneBytes[i]);
            Add(ref hash, bytes);
            Add(ref hash, run.Ppu.Nametables);
            Add(ref hash, run.Ppu.Palette);
            Add(ref hash, run.Ppu.Oam);
            Add(ref hash, run.Flow.Audio.Ram);
            if ((f + 1) % Every == 0) hashes.Add(((uint)(hash ^ hash >> 32)).ToString("X8"));
        }
        output.WriteLine($"{kind} {level} {seed}: {points} mole points, ends {run.Where}, {run.Steps} steps{(run.Frozen != null ? ", frozen: " + run.Frozen : "")}; {string.Join(" ", modes)}");
        hashes.Add(((uint)(hash ^ hash >> 32)).ToString("X8"));
        string name = $"{kind} {level} {seed}:";
        if (Environment.GetEnvironmentVariable("YONOID_RECORD_SCENES") is { Length: > 0 } record)
        {
            File.AppendAllText(record, $"{name} {string.Join(" ", hashes)}\n");
            return;
        }
        string line = File.ReadLines(Fixtures.Require("tests/YoNoid.Core.Tests/Replay/SceneTraces.txt")).Single(t => t.StartsWith(name));
        var expected = line[name.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int bad = Enumerable.Range(0, Math.Min(expected.Length, hashes.Count)).FirstOrDefault(i => expected[i] != hashes[i], -1);
        Assert.True(bad < 0, $"{name} differs from the recording between steps {bad * Every} and {(bad + 1) * Every}");
        Assert.Equal(expected.Length, hashes.Count);
    }

    private static Buttons Press(string kind, GameRun run, int seed, int f, Random random, Buttons held)
    {
        var l = run.Logic.Level;
        if (kind == "idle") return Buttons.None;
        if (kind == "taps")
        {
            // Rare taps: the title waits long enough for the story screens, which a button then skips or moves on.
            if (l.Mode == GameMode.Title && f < 5000) return Buttons.None;
            return random.Next(seed == 1 ? 150 : 400) == 0 ? (Buttons)(1 << random.Next(8)) : Buttons.None;
        }
        if (l.Mode == GameMode.Minigame)
        {
            if (seed == 0) return f % 5 != 0 ? held : (Buttons)random.Next(256) & ~Buttons.Start;
            return Chase(run, f);
        }
        if (l.Mode == GameMode.Contest && l.SubMode == 0x1B && seed is 1 or 2) return f % 4 < 2 ? Choose(run, best: seed == 1) : Buttons.None;
        if (l.Mode is GameMode.Contest or GameMode.LevelClear)
            return f % 4 != 0 ? held : random.Next(3) == 0 ? (Buttons)(1 << random.Next(8)) : Buttons.None;
        if (l.IsPlaying) return Buttons.Right | (f % 40 < 20 ? Buttons.A : Buttons.None);
        // The title and the map: Start, and on the continue menu sometimes the other line.
        if (l.Mode == GameMode.Title && f % 60 == 45) return Buttons.Select;
        return f % 30 < 3 ? Buttons.Start : Buttons.None;
    }

    /// <summary>The contest's cursor goes to a power (once a turn), else to the best or the worst card left, and takes it.</summary>
    private static Buttons Choose(GameRun run, bool best)
    {
        byte At(int address) => ReadScene(run.Flow, address);
        int target = -1, score = -1;
        for (int cell = 0; cell < 20; cell++)
        {
            byte card = At(0x5E0 + cell);
            if (card == 0 || card >= 0x80 && (!best || At(0xDE) != 0)) continue;
            int value = card >= 0x80 ? 100 + (card & 0x0F) : run.Content.Contest.CardValues[card] & 0x0F;
            if (!best) value = 50 - value;
            if (value > score) (score, target) = (value, cell);
        }
        int cursor = At(0x91) - 1;
        if (cursor == target) return Buttons.A;
        if (cursor / 5 != target / 5) return cursor / 5 < target / 5 ? Buttons.Down : Buttons.Up;
        return cursor < target ? Buttons.Right : Buttons.Left;
    }

    /// <summary>The hammer goes to the nearest mole that is up and strikes it.</summary>
    private static Buttons Chase(GameRun run, int f)
    {
        var o = run.Logic.Player.Objects;
        GameObject? mole = null;
        int best = int.MaxValue;
        for (int s = 7; s < 16; s++)
        {
            if (!o[s].IsShown || o[s].Script > 2) continue;
            int d = Math.Abs(o[s].X - o[0].X) + Math.Abs(o[s].Y - o[0].Y);
            if (d < best) (best, mole) = (d, o[s]);
        }
        if (mole == null) return Buttons.None;
        var b = f % 6 < 2 ? Buttons.B : Buttons.None;
        int dx = mole.X - o[0].X, dy = mole.Y - o[0].Y;
        if (Math.Abs(dy) > 8) return b | (dy > 0 ? Buttons.Down : Buttons.Up);
        if (Math.Abs(dx) > 20) return b | (dx > 0 ? Buttons.Right : Buttons.Left);
        return b;
    }

    private static void Add(ref ulong hash, ReadOnlySpan<byte> data)
    {
        // FNV-1a over 8 bytes at a time (the data is hashed every step).
        foreach (ulong word in MemoryMarshal.Cast<byte, ulong>(data)) hash = (hash ^ word) * 1099511628211;
        foreach (byte b in data[(data.Length & ~7)..]) hash = (hash ^ b) * 1099511628211;
    }
}

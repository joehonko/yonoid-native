using System.IO.Compression;
using System.Security.Cryptography;
using YoNoid.Core.Content;
using YoNoid.Core.Game;
using YoNoid.Core.View;

namespace YoNoid.Core.State;

/// <summary>What a save file says about itself (read without loading the game).</summary>
public sealed record SaveInfo(string Fingerprint, string ContentSignature, int StartLevel, bool StartInContest, long Steps, DateTime SavedUtc, string Where,
    GameRules Rules = default);

/// <summary>The result of loading a save: the game (and its input log), or why it was refused.</summary>
public sealed record SaveLoad(GameRun? Run, InputLog? Log, SaveInfo? Info, bool Replayed, string? Refused)
{
    public static SaveLoad Refuse(string why, SaveInfo? info = null) => new(null, null, info, false, why);
}

/// <summary>
/// A save state on disk (N8 step 3, decision 0008): the game state (<see cref="StateSerializer"/>), the input log from
/// power-on and the content signature. Loading takes the state when the code's fingerprint matches; after a code update
/// it replays the input log on a new game instead (the same content gives the same game). A save made with other
/// content is refused: neither the state nor the inputs mean the same game there, and so is one made with other rules
/// (decisions 0010, 0012, 0014; version 2 records wide gameplay, 3 also the checkpoints and the timer, 4 the lives; older files
/// were made with the original's other rules). Version 5 ends with a SHA-256 of everything before it: the packed state has no
/// check of its own, so a changed byte could load as a game that breaks later.
/// </summary>
public static class SaveFile
{
    private const string Magic = "YONOIDSAVE";
    private const int Version = 5;

    /// <param name="fingerprint">The code's fingerprint to record (tests pass an old one; normally <see cref="StateSerializer.Fingerprint"/>).</param>
    public static void Write(Stream stream, GameRun run, InputLog log, string contentSignature, DateTime? savedUtc = null, string? fingerprint = null)
    {
        if (log.Count != run.Steps) throw new InvalidOperationException($"The input log has {log.Count} steps, the game {run.Steps}.");
        var file = new MemoryStream();
        WriteContents(file, run, log, contentSignature, savedUtc, fingerprint);
        var bytes = file.GetBuffer().AsSpan(0, (int)file.Length);
        stream.Write(bytes);
        stream.Write(SHA256.HashData(bytes));
    }

    private static void WriteContents(Stream stream, GameRun run, InputLog log, string contentSignature, DateTime? savedUtc, string? fingerprint)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        w.Write(Magic);
        w.Write(Version);
        w.Write(fingerprint ?? StateSerializer.Fingerprint);
        w.Write(contentSignature);
        w.Write(run.StartLevel);
        w.Write(run.StartInContest);
        w.Write(run.Rules.WideGameplay);
        w.Write(run.Rules.Checkpoints);   // version 3 (N13, decision 0012)
        w.Write((byte)run.Rules.Timer);
        w.Write((byte)run.Rules.Lives);   // version 4 (N18, decision 0014)
        w.Write(run.Steps);
        w.Write((savedUtc ?? DateTime.UtcNow).ToBinary());
        w.Write(run.Where);
        using (var packed = new DeflateStream(stream, CompressionLevel.Optimal, leaveOpen: true))
        using (var z = new BinaryWriter(packed))
        {
            log.Write(z);
            var state = new MemoryStream();
            using (var s = new BinaryWriter(state, System.Text.Encoding.UTF8, leaveOpen: true)) StateSerializer.Write(run, s);
            z.Write((int)state.Length);
            z.Write(state.GetBuffer(), 0, (int)state.Length);
        }
    }

    /// <summary>The header only (slot lists, refusing early); null when it is not a save file.</summary>
    public static SaveInfo? ReadInfo(Stream stream)
    {
        try
        {
            using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            return ReadHeader(r);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or FormatException or ArgumentException) { return null; }
    }

    private static SaveInfo? ReadHeader(BinaryReader r) => ReadHeader(r, out _);

    private static SaveInfo? ReadHeader(BinaryReader r, out int version)
    {
        version = 0;
        if (r.ReadString() != Magic) return null;
        version = r.ReadInt32();
        if (version is < 1 or > Version) return null;
        string fingerprint = r.ReadString(), signature = r.ReadString();
        int startLevel = r.ReadInt32();
        bool startInContest = r.ReadBoolean();
        bool wide = version >= 2 && r.ReadBoolean();
        bool checkpoints = version >= 3 && r.ReadBoolean();
        var timer = version >= 3 ? (TimerRule)r.ReadByte() : TimerRule.Original;
        var lives = version >= 4 ? (LivesRule)r.ReadByte() : LivesRule.Original;
        if (!Enum.IsDefined(timer) || !Enum.IsDefined(lives)) return null;
        var rules = new GameRules(wide, checkpoints, timer, lives);
        return new SaveInfo(fingerprint, signature, startLevel, startInContest, r.ReadInt64(), DateTime.FromBinary(r.ReadInt64()), r.ReadString(), rules);
    }

    /// <summary>
    /// Loads a save for this content. <paramref name="replayProgress"/> gets the steps replayed so far (every 1,000) when
    /// the input log has to be replayed. Never throws for a bad file: it is refused with a message. A save made with
    /// other <paramref name="rules"/> than the player's is refused.
    /// </summary>
    public static SaveLoad Load(Stream stream, GameContent content, ClassicData classic, string contentSignature,
        IBackgroundBase? background = null, int sampleRate = 44100, Action<long, long>? replayProgress = null, GameRules rules = default)
    {
        SaveInfo? info = null;
        try
        {
            var whole = new MemoryStream();
            stream.CopyTo(whole);
            whole.Position = 0;
            stream = whole;
            using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            int version = 0;
            try { info = ReadHeader(r, out version); }
            catch (Exception e) when (e is IOException or FormatException or ArgumentException) { }
            if (info == null) return SaveLoad.Refuse("not a save file");
            if (version >= 5)
            {
                var bytes = whole.GetBuffer().AsSpan(0, (int)whole.Length);
                if (bytes.Length < SHA256.HashSizeInBytes || !SHA256.HashData(bytes[..^SHA256.HashSizeInBytes]).AsSpan().SequenceEqual(bytes[^SHA256.HashSizeInBytes..]))
                    return SaveLoad.Refuse("damaged", info);
            }
            if (info.ContentSignature != contentSignature) return SaveLoad.Refuse("made with other content", info);
            if (info.Rules != rules) return SaveLoad.Refuse($"made with {info.Rules}", info);
            using var z = new BinaryReader(new DeflateStream(stream, CompressionMode.Decompress, leaveOpen: true));
            var log = InputLog.Read(z);
            if (log.Count != info.Steps) return SaveLoad.Refuse("damaged (input log)", info);
            int stateLength = z.ReadInt32();
            var state = z.ReadBytes(stateLength);
            if (state.Length != stateLength) return SaveLoad.Refuse("damaged", info);
            if (info.Fingerprint == StateSerializer.Fingerprint)
            {
                try
                {
                    using var s = new BinaryReader(new MemoryStream(state));
                    var run = StateSerializer.Read(s, content, classic, background);
                    if (run.Steps == info.Steps) return new SaveLoad(run, log, info, false, null);
                }
                catch (Exception)
                {
                    // Whatever a damaged state (versions before 5) makes the reader do: fall back to the input log.
                }
            }
            var replayed = Replay(log, content, classic, info.StartLevel, info.StartInContest, sampleRate, replayProgress, info.Rules);
            replayed.ViewBuilder.BackgroundBase = background;
            if (replayed.Steps != info.Steps) return SaveLoad.Refuse($"could not be replayed (stopped at step {replayed.Steps} of {info.Steps}: {replayed.Frozen})", info);
            return new SaveLoad(replayed, log, info, true, null);
        }
        catch (Exception)
        {
            // Not only what reading throws: a damaged start level or input log can also break the replayed game.
            return SaveLoad.Refuse("damaged", info);
        }
    }

    /// <summary>A new game from power-on stepped through the input log (the same content and start give the same game).</summary>
    public static GameRun Replay(InputLog log, GameContent content, ClassicData classic, int startLevel, bool startInContest,
        int sampleRate = 44100, Action<long, long>? progress = null, GameRules rules = default)
    {
        var run = new GameRun(content, classic, startLevel, startInContest, sampleRate, rules);
        for (int i = 0; i < log.Count && run.Frozen == null; i++)
        {
            run.Step(log[i]);
            if (progress != null && i % 1000 == 999) progress(i + 1, log.Count);
        }
        return run;
    }
}

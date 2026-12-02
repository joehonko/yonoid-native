using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// Every sprite layout the original actually used in the recorded captures: (fixed or per-level set, set, picture) with
/// the levels it was seen in. Found like the sprite builder finds it: objects with flags 3, pictures $7C-$7F skipped,
/// the set from $00E5 or the level index table. Frames where the original is busy setting a screen up ($0064) are
/// ignored: nothing is drawn from the objects left in RAM then. Full-RAM captures also give the CHR banks in force.
/// </summary>
public static class CapturedPictures
{
    public readonly record struct Use(bool Fixed, int Set, int Picture);

    /// <summary>A use with the CHR banks of its frame ($07E0 sprite bank, $07E1 background bank).</summary>
    public readonly record struct UseWithBanks(Use Use, int SpriteBank, int BackgroundBank);

    public sealed record Result(Dictionary<Use, SortedSet<int>> Layouts, Dictionary<UseWithBanks, string> WithBanks);

    private static Result? _result;
    private static readonly object Lock = new();

    public static Dictionary<Use, SortedSet<int>> All(PrgView bank0) => Compute(bank0).Layouts;

    /// <summary>Uses seen in full-RAM captures, each with a description of where (for failure messages).</summary>
    public static Dictionary<UseWithBanks, string> WithBanks(PrgView bank0) => Compute(bank0).WithBanks;

    private static Result Compute(PrgView bank0)
    {
        lock (Lock)
        {
            if (_result != null) return _result;
            string? any = Fixtures.Find("Mesen/captures/level3.csv");
            Skip.If(any == null, "Mesen/captures is missing (git-ignored local files)");
            var layouts = new SpriteLayouts(bank0);
            var found = new Dictionary<Use, SortedSet<int>>();
            var withBanks = new Dictionary<UseWithBanks, string>();
            foreach (string path in Directory.GetFiles(Path.GetDirectoryName(any!)!, "*.csv").Order())
            {
                if (Path.GetFileName(path) == "sound-1.csv") continue;   // a different format
                var capture = Capture.Load(path);
                foreach (var frame in capture.Frames)
                {
                    int level = frame.Ram(0xA9), setOverride = frame.Ram(0xE5);
                    if (frame.Ram(0x64) != 0) continue;   // the original is busy setting a screen up
                    for (int slot = 0; slot < 16; slot++)
                    {
                        if ((frame.Ram(0x600 + slot) & 3) != 3) continue;
                        int picture = frame.Ram(0x630 + slot);
                        if (picture is >= 0x7C and < 0x80) continue;
                        var use = picture < 0x80
                            ? new Use(true, 0, picture)
                            : new Use(false, layouts.SetOf(level, setOverride), picture);
                        if (!found.TryGetValue(use, out var levels)) found[use] = levels = [];
                        levels.Add(level);
                        if (frame.HasFullRam)
                        {
                            var withBank = new UseWithBanks(use, frame.Ram(0x7E0), frame.Ram(0x7E1));
                            if (!withBanks.ContainsKey(withBank))
                                withBanks[withBank] = $"{Path.GetFileName(path)} frame {frame.Number} (level {level}, mode {frame.Ram(0x70):X2}.{frame.Ram(0x71):X2}, slot {slot})";
                        }
                    }
                }
            }
            return _result = new Result(found, withBanks);
        }
    }
}

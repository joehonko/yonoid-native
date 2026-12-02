using YoNoid.Converter;
using YoNoid.Core.Content;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Content;

/// <summary>N7 step 2: the content built from the ROM holds exactly what the logic reads from the ROM today.</summary>
[Trait("Category", "Rom")]
public class RomContentTests
{
    private static (NesRom Rom, ObjectTables Tables, GameContent Content) Build()
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        return (rom, new ObjectTables(rom), RomContent.Build(rom));
    }

    [SkippableFact]
    public void Kinds_equal_the_kind_tables()
    {
        var (_, t, c) = Build();
        Assert.Equal(RomContent.KindCount, c.Kinds.Length);
        for (int k = 0; k < c.Kinds.Length; k++)
        {
            var d = c.Kinds[k];
            Assert.Equal(k, d.Id);
            Assert.Equal(
                (t.StartScript(k), t.DefeatScript(k), t.Score(k), t.Properties(k), t.Picture(k), t.Animation(k), t.Toughness(k)),
                ((byte)d.StartScript, (byte)d.DefeatScript, d.Score, d.Properties, (byte)d.Picture, d.Animation, d.Toughness));
            Assert.Equal(
                (t.HalfWidth(k), t.Height(k), t.TopHalfWidth(k), t.Nearby(k), t.NearbyX(k), t.NearbyY(k)),
                (d.HalfWidth, d.Height, d.TopHalfWidth, d.Nearby, d.NearbyX, d.NearbyY));
        }
    }

    [SkippableFact]
    public void Scripts_and_paths_are_the_reachable_rom_bytes()
    {
        var (_, t, c) = Build();
        var scripts = c.Scripts.Where(s => s != null).Select(s => s!).ToList();
        Assert.Equal(140, scripts.Count);   // rom-notes N7
        Assert.Equal(145, scripts.Max(s => s.Bytes.Length));
        foreach (var s in scripts)
        {
            Assert.Equal(t.ScriptAddress(s.Id), s.ClassicAddress);
            for (int i = 0; i < s.Bytes.Length; i++) Assert.Equal(t[s.ClassicAddress + i], s.Bytes[i]);
        }
        foreach (var k in c.Kinds)
        {
            if (k.StartScript is not (0 or 0xFF)) Assert.NotNull(c.Scripts[k.StartScript]);
            if (k.DefeatScript is not (0 or 0xFF)) Assert.NotNull(c.Scripts[k.DefeatScript]);
        }

        var path = Assert.Single(c.Paths, p => p != null)!;
        Assert.Equal(0, path.Id);
        Assert.Equal(t.PathAddress(0), path.ClassicAddress);
        Assert.Equal(0xFD, path.Bytes[^1]);
        for (int i = 0; i < path.Bytes.Length; i++) Assert.Equal(t[path.ClassicAddress + 1 + i], path.Bytes[i]);
    }

    [SkippableFact]
    public void Screens_equal_their_descriptors()
    {
        var (_, t, c) = Build();
        var descriptors = new ScreenDescriptors(t);
        for (int n = 0; n < ScreenDescriptors.ScreenCount; n++)
        {
            if (!descriptors.IsValid(n))
            {
                Assert.Null(c.Screens[n]);
                continue;
            }
            var d = descriptors.Read(n);
            var s = c.Screens[n]!;
            byte D(int i) => t.InBank(d.Bank, d.Address + i);
            Assert.Equal((d.Bank, d.Address, d.MapPointer, d.BlockColours, d.BlockGraphics, d.TriggerTable, d.ObjectList, d.SecondObjectList),
                (s.Bank, s.DescriptorAddress, s.MapPointer, s.BlockColoursPointer, s.BlockGraphicsPointer, s.TriggerTablePointer, s.ObjectListPointer, s.SecondObjectListPointer));
            Assert.Equal(D(8) | D(9) << 8, s.SecondTriggerTablePointer);
            Assert.Equal((d.Nametable, d.SolidFrom, d.SolidFromInAir, d.SolidBefore, d.Layout, d.Chr, d.SplitLine, d.PaletteNumber, d.StartingObjects, d.Music),
                (s.Nametable, s.SolidFrom, s.SolidFromInAir, s.SolidBefore, s.Layout, s.Chr, s.SplitLine, s.PaletteNumber, s.StartingObjects, s.Music));
            Assert.Equal(new[] { d.StartColumn, d.ColumnStep, d.PageLimit, d.StartPage, d.StartFine }, s.Scroll);
            Assert.Equal(Enumerable.Range(0x1D, 5).Select(D), s.Checkpoint);
            foreach (var w in new[] { s.Map, s.BlockColours, s.BlockGraphics, s.Triggers, s.ObjectList })
                for (int a = w.Address; a < w.End; a++) Assert.Equal(t.InBank(d.Bank, a), w[a]);
            if (s.MapPointer >= 0x8000) Assert.True(s.Map.Contains(s.MapPointer));
            if (s.StartingObjects < 0x80) Assert.True(c.StartObjects.ContainsKey(s.StartingObjects));
        }
    }

    [SkippableFact]
    public void Small_tables_equal_the_rom()
    {
        var (rom, t, c) = Build();
        void Same(int address, byte[] bytes)
        {
            for (int i = 0; i < bytes.Length; i++) Assert.Equal(t[address + i], bytes[i]);
        }
        Same(0xB03B, c.Objects.AimDirections);
        for (int k = 0; k < c.Kinds.Length; k++)
            Assert.Equal(k is >= 0xA0 and < 0xA6 ? t[0xAD67 + k - 0xA0] : k is >= 0xAA and < 0xAE ? t[0xAD6D + k - 0xAA] : (int?)null, c.Kinds[k].DropKind);
        Same(0xAD71, c.Objects.RandomDrops);
        Same(0xBB1C, c.Objects.YoyoBoxWidth);
        Same(0xBB1E, c.Objects.YoyoBoxHeight);
        Assert.Equal((t[0xB7EA], t[0xB7EB]), (c.Objects.StandReachRight, c.Objects.StandReachLeft));
        Same(0xB458, c.Objects.TimerBlinkA);
        Same(0xB45F, c.Objects.TimerBlinkB);
        foreach (var (address, bytes) in new[] { (0xB19F, c.Objects.HelperLowest), (0xB1A3, c.Objects.HelperPassTop), (0xB1A7, c.Objects.HelperStep), (0xB1AB, c.Objects.HelperColumns) })
            for (int i = 0; i < 4; i++) Assert.Equal(t.InBank(3, address + i), bytes[i]);
        Same(0xDCA4, c.Game.LevelScreens);
        Same(0xD874, c.Game.Timers);
        Same(0xD882, c.Game.MapX);
        Same(0xD890, c.Game.MapY);
        Same(0xE381, c.Game.CheckpointPages);
        Same(0xE352, c.Game.CrushPictures);
        Same(0xE372, c.Game.CrushDelays);

        int warpBank = t.Fixed(0xC856);
        Assert.Equal(new AreaWarp(warpBank, t.InBankWord(warpBank, 0x8005 + t.Fixed(0xC857)), t.InBankWord(warpBank, 0x8005 + t.Fixed(0xC858)), t.Fixed(0xC859), t.Fixed(0xC85A)), c.Game.ToHorizontal);
        Assert.Equal((t.InBankWord(5, 0x800B), t.InBankWord(5, 0x800D)), (c.Game.ToVertical.Source, c.Game.ToVertical.Destination));
        for (int level = 1; level <= 15; level++) Assert.Equal(level, c.Game.RulesOf(level));
        Assert.Equal(22, c.Game.RulesOf(22));

        var p = PlayerTables.Load(rom);
        Assert.Equal(p.WalkFrames, c.Player.WalkFrames);
        Assert.Equal(p.FallOutY, c.Player.FallOutY);
        Assert.Equal(p.SlopeThresholds, c.Player.SlopeThresholds);
        Assert.Equal(p.YoyoReach, c.Player.YoyoReach);

        foreach (var (list, entries) in c.StartObjects)
        {
            int at = t.ScreenWord(0xB101 + list * 2);
            for (int i = 0; i < entries.Length; i++)
                Assert.Equal(new StartObject(t.Screen(at + i * 5), t.Screen(at + i * 5 + 1), t.Screen(at + i * 5 + 2), t.Screen(at + i * 5 + 3), t.Screen(at + i * 5 + 4)), entries[i]);
            Assert.True((t.Screen(at + entries.Length * 5) & 0x80) != 0);
        }
    }
}

using System.Text.Json;
using YoNoid.Assets.Pack;
using YoNoid.Converter;
using YoNoid.Core.Content;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Content;

/// <summary>N7 step 8: levels edited in Tiled. The base pack's maps give back the original bytes; an edited map plays.</summary>
[Trait("Category", "Rom")]
public class LevelEditTests
{
    private static NesRom Rom() => NesRom.Load(Fixtures.Require(Fixtures.RomPath));

    [SkippableFact]
    public void The_base_packs_level_maps_give_back_the_original_screens()
    {
        var rom = Rom();
        var original = RomContent.Build(rom);
        var loaded = TestContent.For(rom);   // the test pack: each level's Tiled map applied onto its screen
        for (int n = 0; n < original.Screens.Length; n++)
            Assert.Equal(JsonSerializer.Serialize(original.Screens[n], ContentFiles.Json), JsonSerializer.Serialize(loaded.Screens[n], ContentFiles.Json));
    }

    [SkippableFact]
    public void Tiled_objects_round_trip_to_triggers_and_places()
    {
        foreach (bool vertical in new[] { false, true })
            for (int column = 0; column < 40; column += 7)
                for (int place = 0; place < 0x80; place += 5)
                {
                    var o = LevelEdits.ToTiled(vertical, column, place, 0x9C, 3);
                    var (c, p, error, snapped) = LevelEdits.FromTiled(vertical, o);
                    Assert.Null(error);
                    Assert.Null(snapped);
                    Assert.Equal((column, (byte)place), (c, p));
                }
        // A point dragged between the original's 8 px steps goes to the nearest one (the user's first edit, 2026-10-17).
        Assert.Equal((4, (byte)(0x3C | 3), (string?)null, ((int, int)?)(152, 128)), LevelEdits.FromTiled(false, new TiledObject(151, 131, 5, null)));
        Assert.Equal((4, 136), LevelEdits.FromTiled(true, new TiledObject(6, 137, 5, null)).Snapped);
        Assert.NotNull(LevelEdits.FromTiled(false, new TiledObject(-20, 40, 5, null)).Error);   // left of the map
        Assert.NotNull(LevelEdits.FromTiled(false, new TiledObject(32, 300, 5, null)).Error);   // far below what a place byte holds
    }

    [SkippableFact]
    public void A_moved_enemy_spawns_at_its_new_column()
    {
        var rom = Rom();
        string dir = TestContent.PackDirectory(rom);
        string tmj = File.ReadAllText(Path.Combine(dir, "levels", "level01.tmj"));
        var objects = TiledObjects.Read(tmj);
        var (columns, rows, blocks) = TiledMap.Read(tmj);
        var taken = objects.Select(o => o.X / 32).ToHashSet();
        // The first enemy from column 12 on whose column + 2 is free: move it 64 px right.
        var moved = objects.Where(o => o.X / 32 >= 12).OrderBy(o => o.X).First(o => !taken.Contains(o.X / 32 + 2));
        int oldColumn = moved.X / 32, newColumn = oldColumn + 2, entry = moved.Entry!.Value;
        var edited = objects.Select(o => o == moved ? o with { X = o.X + 64 } : o).ToList();
        string file = TiledMap.Write(columns, rows, blocks, "level01-blocks.png", blocks.Max() + 1, 32, edited);

        var content = TestContent.WithLayer(rom, new Dictionary<string, byte[]> { ["levels/level01.tmj"] = System.Text.Encoding.UTF8.GetBytes(file) }, out _);
        var screen = content.Screens[7]!;
        Assert.Equal(0, screen.Read(screen.TriggerTablePointer + 1 + oldColumn));
        Assert.Equal(entry, screen.Read(screen.TriggerTablePointer + 1 + newColumn));

        // The trigger table pointer is one byte early: column c's trigger is read when the spawning edge stands at c + 1.
        Assert.Equal(oldColumn + 1, SpawnColumn(TestContent.For(rom), entry));
        Assert.Equal(newColumn + 1, SpawnColumn(content, entry));
    }

    /// <summary>The spawning edge's column when the object of list entry <paramref name="entry"/> first appears in level 1.</summary>
    private static int SpawnColumn(GameContent content, int entry)
    {
        var game = new HeadlessGame(content, TestContent.ClassicFor(Rom()), level: 1);
        int? column = null;
        game.WalkRight(6000, _ =>
        {
            var o = game.Logic.Player.Objects;
            for (int s = 7; s < 16; s++)
                if (!o[s].IsEmpty && o[s].Entry == entry)
                {
                    column = game.Logic.Objects!.World.RightColumn;
                    return false;
                }
            return true;
        });
        return column ?? throw new Xunit.Sdk.XunitException($"entry {entry} never appeared");
    }
}

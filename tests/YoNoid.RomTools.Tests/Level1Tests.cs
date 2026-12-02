using YoNoid.RomTools;

namespace YoNoid.RomTools.Tests;

/// <summary>Checks of level 1 invariants against the user's own ROM. They are reported as skipped when it is absent.</summary>
[Trait("Category", "Rom")]
public class Level1Tests
{
    private static LevelData Load() => LevelLoader.LoadLevel1(NesRom.Load(RomFixture.RequireRomPath()));

    [SkippableFact]
    public void Level_has_expected_size_and_valid_block_numbers()
    {
        var level = Load();
        Assert.Equal(128, level.Columns);
        Assert.Equal(4096, level.WidthPixels);
        for (int c = 0; c < level.Columns; c++)
            for (int r = 0; r < LevelData.BlockRows; r++)
                Assert.True(level.GetBlock(c, r) < level.BlockCount, $"block at {c},{r}");
    }

    [SkippableFact]
    public void Triggers_point_into_the_object_list()
    {
        var level = Load();
        Assert.Equal(128, level.ColumnTriggers.Length);
        Assert.All(level.ColumnTriggers, t => Assert.True(t < level.Objects.Count));
        Assert.Equal(29, level.ColumnTriggers.Count(t => t != 0)); // M0: level 1 uses 29 columns
    }
}

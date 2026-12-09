using YoNoid.Core.Tests.Content;
using Xunit.Abstractions;
using YoNoid.Core.Player;
using YoNoid.Core.Sprites;
using YoNoid.Core.View;
using YoNoid.Core.Tests.Classic;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Replay;

/// <summary>
/// N1's exit check: the sprite list rebuilt from the frame view alone (entities in draw order plus the base layouts)
/// equals the original's list ($0200-$02FF) and rotation in a full-RAM capture, and equals what the object table
/// path builds, on every frame. Same seeding as <see cref="SpriteListTests"/>: the previous frame's list is the start.
/// Also checks that two builders fed the same frames agree on every entity (ids included).
/// </summary>
[Trait("Category", "Rom")]
public class FrameViewSpriteListTests(ITestOutputHelper output)
{
    [SkippableTheory]
    [InlineData("Mesen/captures/player-run1.csv")]
    [InlineData("Mesen/captures/level2-B.csv")]
    [InlineData("Mesen/captures/level3.csv")]
    [InlineData("Mesen/captures/level4.csv")]
    [InlineData("Mesen/captures/level5.csv")]
    [InlineData("Mesen/captures/level6.csv")]
    [InlineData("Mesen/captures/level7.csv")]
    [InlineData("Mesen/captures/level8.csv")]
    public void Sprite_list_from_the_frame_view_matches_the_original_every_frame(string file)
    {
        var capture = Capture.Require(file);
        string romPath = Fixtures.Require(Fixtures.RomPath);
        var builder = new SpriteListBuilder(TestContent.ClassicFor(NesRom.Load(romPath)).SpriteLayouts);

        int compared = 0, mismatched = 0, entities = 0, maxId = 0;
        foreach (var (start, end) in capture.Segments())
        {
            var viewBuilder = new FrameViewBuilder();
            var twin = new FrameViewBuilder();
            for (int n = start + 1; n <= end; n++)
            {
                var before = capture.Frames[n - 1];
                var after = capture.Frames[n];
                var objects = new ObjectTable();
                ClassicState.LoadObjects(after, objects, ClassicState.Flags, ClassicState.X, ClassicState.Y, ClassicState.Frame, ClassicState.Direction, ClassicState.State);
                byte first = after.Ram(0x8C), second = after.Ram(0x7B), rotation = before.Ram(0x6D), levelSet = after.Ram(0xE5), level = after.Ram(0xA9);

                var view = new FrameView();
                viewBuilder.BuildEntities(view, objects, first, second, rotation, levelSet);
                view.Level.Level = level;
                var twinView = new FrameView();
                twin.BuildEntities(twinView, objects, first, second, rotation, levelSet);
                Assert.Equal(view.EntityCount, twinView.EntityCount);
                for (int i = 0; i < view.EntityCount; i++) Assert.Equal(view.Entities[i], twinView.Entities[i]);
                entities += view.EntityCount;
                for (int i = 0; i < view.EntityCount; i++) maxId = Math.Max(maxId, view.Entities[i].Id);

                var seed = new byte[256];
                for (int i = 0; i < 256; i++) seed[i] = before.Ram(0x200 + i);

                // Reference: the object table path (already proven against the original by SpriteListTests).
                var tableOam = (byte[])seed.Clone();
                var state = new SpriteState { FirstSlot = first, SecondSlot = second, Rotation = rotation, LevelSetOverride = levelSet };
                var tableSide = new Ppu.SpriteOverride[Ppu.NesPpu.SpriteCount];
                builder.Build(objects, state, level, tableOam, tableSide);

                var viewOam = (byte[])seed.Clone();
                var viewSide = new Ppu.SpriteOverride[Ppu.NesPpu.SpriteCount];
                byte viewRotation = builder.Build(view, viewOam, viewSide);

                // The view path must equal the table path on every frame, play or not.
                Assert.Equal(tableOam, viewOam);
                Assert.Equal(state.Rotation, viewRotation);
                Assert.Equal(tableSide.Select(s => (s.Active, s.Y, s.Tile, s.Attribute, s.X)), viewSide.Select(s => (s.Active, s.Y, s.Tile, s.Attribute, s.X)));

                if (!Gameplay.PlayerLogicRan(before, after)) continue;   // mode changes: the original skips the builder (see SpriteListTests)
                compared++;
                bool differs = viewRotation != after.Ram(0x6D) || Enumerable.Range(0, 256).Any(i => viewOam[i] != after.Ram(0x200 + i));
                if (differs && mismatched++ < 12) output.WriteLine($"frame {after.Number}: view list differs from the original");
            }
        }
        output.WriteLine($"{file}: {compared} frames compared, {mismatched} with differences, {entities} entities, highest id {maxId}");
        Assert.True(compared > 1000);
        Assert.Equal(0, mismatched);
    }
}

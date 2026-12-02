using YoNoid.Core.Player;
using YoNoid.Assets.Pack;
using YoNoid.Core.Content;
using YoNoid.Core.Objects;
using YoNoid.RomTools;

namespace YoNoid.Core.Tests.Content;

/// <summary>
/// N7 step 9: the sample layer packs/samples/new-enemy adds a new enemy ("enemy.hopper": its own kind values, script and
/// pictures) and places it in level 1. It loads, spawns at its column, runs its script, has its own box, and the yo-yo
/// defeats it after its toughness. Without the layer nothing changes.
/// </summary>
[Trait("Category", "Rom")]
public class NewEnemyTests
{
    private const string Sample = "packs/samples/new-enemy";

    private static (NesRom Rom, GameContent Content) Load()
    {
        var rom = NesRom.Load(Fixtures.Require(Fixtures.RomPath));
        string sample = Path.GetDirectoryName(Fixtures.Require(Sample + "/manifest.json"))!;
        var layer = AssetPack.Load(sample);
        var stack = new PackStack(AssetPack.Load(TestContent.PackDirectory(rom)), [layer]);
        Assert.DoesNotContain(PackValidator.Validate(layer, new PackStack(stack.Base)), p => p.Severity == ProblemSeverity.Error);
        return (rom, ContentFiles.Load(stack));
    }

    [SkippableFact]
    public void The_sample_layer_adds_a_kind_a_script_pictures_and_a_placement()
    {
        var (rom, c) = Load();
        var hopper = c.Kinds.Single(k => k.Name == "enemy.hopper");
        Assert.Equal(0xBE, hopper.Id);                     // the first free kind number
        Assert.Equal(0x100, hopper.Picture);               // the first new picture group
        Assert.Equal("hopper.2", c.PictureName(0x102));
        var script = c.Scripts[hopper.StartScript]!;
        Assert.Equal("hopper-walk", script.Name);
        Assert.Equal(c.Scripts.Take(0x90).Count(s => s != null), TestContent.For(rom).Scripts.Count(s => s != null));   // the originals stay
        Assert.True(hopper.StartScript > 0x8F);

        var screen = c.Screens[7]!;
        int entry = screen.Read(screen.TriggerTablePointer + 1 + 544 / 32);
        Assert.NotEqual(0, entry);
        Assert.Equal(0xBE, screen.Read(screen.ObjectListPointer + entry * 2 + 1));

        Assert.Equal(RomContentKinds, TestContent.For(rom).Kinds.Length);   // without the layer: the original's kinds only
    }

    private const int RomContentKinds = 0xBE;

    [SkippableFact]
    public void The_hopper_plays_in_level_1()
    {
        var (rom, c) = Load();
        var game = new HeadlessGame(c, TestContent.ClassicFor(rom), level: 1);
        int slot = -1, spawnColumn = -1, hits = 0, lastToughness = -1;
        bool walked = false, hopped = false, defeated = false, ownPicture = true;
        var boxes = new HashSet<(int, int)>();
        var o = game.Logic.Player.Objects;
        game.WalkRight(20000, f =>
        {
            if (slot < 0)
            {
                for (int s = ObjectSystem.FirstEnemySlot; s < 16; s++)
                    if (!o[s].IsEmpty && o[s].Kind == 0xBE)
                    {
                        slot = s;
                        if (spawnColumn < 0) spawnColumn = game.Logic.Objects!.World.RightColumn;
                        lastToughness = o[s].Toughness;
                    }
                return true;
            }
            var h = o[slot];
            if (h.IsEmpty || h.Kind != 0xBE)
            {
                slot = -1;   // gone (left behind, or the player lost a life): find it again after the restart
                return true;
            }
            if (h.Script == 0x72) defeated = true;
            if (!defeated)
            {
                ownPicture &= h.Frame is >= 0x100 and < 0x104;
                if ((h.Attributes & 4) != 0) hopped = true;   // jumping
                if (h.ScriptPos > 0) walked = true;
                if (h.Toughness < lastToughness) hits++;
                lastToughness = h.Toughness;
                if (h.IsShown) boxes.Add((h.BoxRight - h.BoxLeft, h.Y - h.BoxTop));
            }
            return !defeated;
        }, steer: (f, held) =>
        {
            // The fight: when the hopper is close ahead, stand (facing right) and throw the yo-yo; otherwise walk on.
            if (slot < 0 || defeated) return held;
            int dx = o[slot].X - game.Logic.Player.ScreenX;
            if (!o[slot].IsShown || dx is <= 0 or >= 96) return held;
            // The player keeps blinking (a blinking player cannot be hurt by touch), so the fight is about the yo-yo only.
            game.Logic.Player.BlinkTimer = 0x40;
            bool grounded = (o[slot].Attributes & 0x0C) == 0;
            return grounded && dx < 64 ? Buttons.Right | (f % 8 < 2 ? Buttons.B : Buttons.None) : Buttons.None;   // throw when it is in reach, else wait
        });

        Assert.True(spawnColumn >= 0, "the hopper never appeared");
        Assert.Equal(544 / 32 + 1, spawnColumn);   // its trigger column + 1 (the table pointer is one byte early)
        Assert.True(walked && hopped, "the hopper did not run its script (walk and hop)");
        Assert.True(ownPicture, "the hopper showed a picture outside its group");
        Assert.Contains((20, 22), boxes);         // half width 10 each side, height 22, from its kind
        Assert.True(defeated, "the yo-yo never defeated the hopper");
        Assert.True(hits >= 1, "the hopper was defeated without a hit first (toughness 2)");
    }
}

using YoNoid.Core.Player;
using YoNoid.Core.View;

namespace YoNoid.Core.Tests;

public class FrameViewBuilderTests
{
    private static void Put(ObjectTable o, int slot, byte flags = 3, byte state = 1, byte entry = 0, byte picture = 0x20)
    {
        o[slot].ClassicFlags = flags; o[slot].Kind = state; o[slot].Entry = entry; o[slot].Frame = picture;
    }

    private static FrameView Build(FrameViewBuilder b, ObjectTable o, byte first = 0xFF, byte second = 0xFF)
    {
        var v = new FrameView();
        b.BuildEntities(v, o, first, second, 0, 0);
        return v;
    }

    [Fact]
    public void Id_is_stable_while_the_object_lives()
    {
        var b = new FrameViewBuilder();
        var o = new ObjectTable();
        Put(o, 8);
        int id = Build(b, o).Entities[0].Id;
        o[8].X = 40;
        Assert.Equal(id, Build(b, o).Entities[0].Id);
        o[8].ClassicFlags = 0x41;   // waiting beside the screen: still the same object, just not drawn
        Assert.Equal(0, Build(b, o).EntityCount);
        o[8].Show();
        Assert.Equal(id, Build(b, o).Entities[0].Id);
    }

    [Fact]
    public void Refilled_slot_gets_a_new_id_and_ids_are_never_reused()
    {
        var b = new FrameViewBuilder();
        var o = new ObjectTable();
        var seen = new HashSet<int>();
        Put(o, 8);
        Assert.True(seen.Add(Build(b, o).Entities[0].Id));
        o[8].ClassicFlags = 0; Build(b, o);
        Put(o, 8);                                  // same kind and entry, after an empty frame
        Assert.True(seen.Add(Build(b, o).Entities[0].Id));
        Put(o, 8, state: 2);                        // refilled within one frame: the kind changed
        Assert.True(seen.Add(Build(b, o).Entities[0].Id));
        Put(o, 8, state: 2, entry: 5);              // ... or the level-list entry changed
        Assert.True(seen.Add(Build(b, o).Entities[0].Id));
    }

    [Fact]
    public void Fixed_slots_keep_their_slot_number_as_id_and_role()
    {
        var b = new FrameViewBuilder();
        var o = new ObjectTable();
        foreach (int s in new[] { 0, 2, 5 }) Put(o, s);
        var v = Build(b, o);
        Assert.Equal(new[] { 0, 2, 5 }, v.EntitySpan.ToArray().Select(e => e.Id));
        Assert.Equal(new[] { EntityRole.Player, EntityRole.Yoyo, EntityRole.Effect }, v.EntitySpan.ToArray().Select(e => e.Role));
    }

    [Fact]
    public void Entities_come_in_draw_order_and_hidden_ones_are_left_out()
    {
        var b = new FrameViewBuilder();
        var o = new ObjectTable();
        Put(o, 0); Put(o, 2); Put(o, 8);
        Put(o, 9, picture: 0x7C);                   // never drawn
        Put(o, 10, flags: 0x31);                    // above the screen
        var v = Build(b, o, first: 2);
        Assert.Equal(new[] { 2, 0, 8 }, v.EntitySpan.ToArray().Select(e => (int)e.Slot));
        Assert.Equal(1, v.Order.SequentialCount);
        Assert.Equal(new[] { 0, 1, 2 }, v.EntitySpan.ToArray().Select(e => e.Priority));
    }
}

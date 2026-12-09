using YoNoid.Core.Objects;
using YoNoid.Core.Game;
using YoNoid.Core.Player;
using YoNoid.Core.Ppu;

namespace YoNoid.Core.View;

/// <summary>
/// Fills a <see cref="FrameView"/> from the logic's state after a step. It only reads the logic; the one thing it
/// keeps is the entity id tracker. Entity ids: slots 0-6 are fixed roles and use their slot number; an enemy or item
/// slot (7-15) gets a new id (16 and up) when the slot goes from empty to in use, or when its kind or level-list entry
/// changes. A slot that dies and is refilled in the same frame is only noticed through that change.
/// </summary>
public sealed class FrameViewBuilder
{
    private const int FirstDynamicSlot = 7, FirstDynamicId = 16;

    private readonly int[] _ids = new int[ObjectTable.Slots];
    private readonly byte[] _kinds = new byte[ObjectTable.Slots];
    private readonly byte[] _entries = new byte[ObjectTable.Slots];
    private readonly bool[] _inUse = new bool[ObjectTable.Slots];
    private int _nextId = FirstDynamicId;
    private int _tick;

    /// <summary>Builds the whole view after <paramref name="flow"/>'s step; the slot and rotation arguments are the sprite list state the host passes to the sprite builder.</summary>
    public void Build(FrameView view, GameFlow flow, byte firstSlot, byte secondSlot, byte rotation)
    {
        var logic = flow.Logic;
        var level = logic.Level;
        var f = flow.Flow;
        var world = logic.Objects!.World;

        view.Tick = ++_tick;
        view.Mode = (byte)level.Mode;
        view.SubMode = level.SubMode;
        view.Scene = SceneKinds.From((byte)level.Mode, level.SubMode);

        view.Camera = new CameraView
        {
            Page = level.Page, FineX = level.FineX, PageY = level.PageY, FineY = level.FineY,
            Nametable = (byte)(level.PpuCtrl & 1),
            VerticalScrolling = (level.CameraMode & CameraModes.Vertical) != 0,
            SplitLine = f.SplitLine, SplitOn = f.SplitOn != 0,
            PageLimit = level.PageLimit, AreaPart = (byte)world.AreaPart,
            SelfScrolling = (world.WorldFlags & 0x40) != 0,
        };
        view.Level = new LevelLayerView
        {
            Level = level.Level,
            BackgroundChr = f.BackgroundChr, SpriteChr = f.SpriteChr, PpuMask = f.PpuMask,
        };

        BuildEntities(view, logic.Player.Objects, firstSlot, secondSlot, rotation, f.SpriteSet);
        var oam = flow.Ppu.Oam;
        (view.Order.MarkerY, view.Order.MarkerTile, view.Order.MarkerAttribute, view.Order.MarkerX) = (oam[0], oam[1], oam[2], oam[3]);

        world.StatusTiles.CopyTo(view.Hud.StatusTiles, 0);
        world.TimerTiles.CopyTo(view.Hud.TimerTiles, 0);
        world.TallyTiles.CopyTo(view.Hud.TallyTiles, 0);
        world.MagicIcon.CopyTo(view.Hud.MagicIcon, 0);
        view.Hud.Magic = (byte)world.Magic;
        view.Hud.Scrolls = world.Scrolls;
        view.Hud.PowerTime = world.PowerTime;
        (view.Hud.Lives, view.Hud.Score, view.Hud.Timer) = (world.Lives, world.Score, world.Timer);

        BuildHitBoxes(view, logic.Objects.LastBoxes);
        BuildAhead(view, flow);

        var e = view.Effects;
        flow.Ppu.Palette.CopyTo(e.Palette, 0);
        e.FadeStep = f.FadeStep;
        e.FadeHalf = f.FadeHalf;
        e.PaletteNumber = f.PaletteNumber;
        e.Sway = level.SwayCounter;
        e.Paused = f.Paused != 0;
        e.PictureOff = f.BusyFrames > 0 || ClassicPicture.RenderingOff(flow);

        if (e.PictureOff) view.Background.BandCount = 0;
        else _background.Build(view.Background, flow);
    }

    /// <summary>How far right of the screen <see cref="FrameView.Ahead"/> looks: the widest side area with the largest shift, and half an object.</summary>
    public const int AheadReach = 2 * BackgroundAdapter.MaxMargin + 32;
    private bool _aheadOn;

    /// <summary>
    /// The objects to come, in a level's horizontal parts. A lost life or a level's end runs in other modes, which clear
    /// the camera mode while the level is still on screen: there the last answer (horizontal or not) holds.
    /// </summary>
    private void BuildAhead(FrameView view, GameFlow flow)
    {
        var level = flow.Logic.Level;
        if (level.Mode == GameMode.Level) _aheadOn = (level.CameraMode & CameraModes.Vertical) == 0;
        if (BackgroundMargin > 0 && _aheadOn && flow.ScreenIsLevel) flow.Logic.Objects!.ListAhead(view.Ahead, AheadReach);
        else view.Ahead.Clear();
    }

    private int _boxSerial;

    /// <summary>The boxes the contact check used this step, from the logic's record (<see cref="ContactBoxes"/>); none if no check ran since the last view.</summary>
    private void BuildHitBoxes(FrameView view, ContactBoxes b)
    {
        int n = 0;
        bool fresh = b.Serial != _boxSerial;
        _boxSerial = b.Serial;
        if (b.Checked && fresh)
        {
            view.HitBoxes[n++] = new HitBoxView { Kind = HitBoxKind.Player, Slot = 0, Left = b.PlayerLeft, Right = b.PlayerRight, Top = b.PlayerTop, Bottom = b.PlayerBottom };
            if (b.YoyoChecked)
                view.HitBoxes[n++] = new HitBoxView { Kind = HitBoxKind.Yoyo, Slot = 2, Left = b.YoyoLeft, Right = b.YoyoRight, Top = b.YoyoTop, Bottom = b.YoyoBottom };
            for (int s = 0; s < b.Has.Length; s++)
                if (b.Has[s])
                    view.HitBoxes[n++] = new HitBoxView { Kind = HitBoxKind.Object, Slot = (byte)s, Left = b.Left[s], Right = b.Right[s], Top = b.Top[s], Bottom = b.Bottom[s] };
        }
        view.HitBoxCount = n;
    }

    private readonly BackgroundAdapter _background = new();

    /// <summary>The base the background changes are listed against (the pack's level maps and screens); null lists every visible cell.</summary>
    public IBackgroundBase? BackgroundBase
    {
        get => _background.Base;
        set => _background.Base = value;
    }

    /// <summary>Pixels beside the screen whose level cells the background also lists (widescreen; see <see cref="BackgroundAdapter.Margin"/>).</summary>
    public int BackgroundMargin
    {
        get => _background.Margin;
        set => _background.Margin = value;
    }

    /// <summary>
    /// Entities in the order the original draws them: the two priority slots first (if set), then every other slot in
    /// slot order. Also keeps the id tracker up to date, so call it once per logic step. The objects waiting beside the
    /// screen follow in <see cref="FrameView.Waiting"/> (stunned objects left out, see <see cref="OffScreen"/>).
    /// </summary>
    public void BuildEntities(FrameView view, ObjectTable o, byte firstSlot, byte secondSlot, byte rotation, byte levelSet)
    {
        TrackIds(o);
        view.Order = new SpriteOrderView { FirstSlot = firstSlot, SecondSlot = secondSlot, Rotation = rotation, LevelSetOverride = levelSet };
        int count = 0;
        if ((firstSlot & 0x80) == 0) Add(view, o, firstSlot, ref count);
        if ((secondSlot & 0x80) == 0) Add(view, o, secondSlot, ref count);
        view.Order.SequentialCount = count;
        for (int slot = 0; slot < ObjectTable.Slots; slot++)
        {
            if (slot == firstSlot || slot == secondSlot) continue;
            Add(view, o, slot, ref count);
        }
        view.EntityCount = count;

        int waiting = 0;
        for (int slot = 0; slot < ObjectTable.Slots; slot++)
        {
            if (!o[slot].WaitsBeside) continue;
            int picture = o[slot].Frame;
            if (picture is >= 0x7C and < 0x80) continue;
            view.Waiting[waiting] = Entity(o, slot, picture, count + waiting);
            waiting++;
        }
        view.WaitingCount = waiting;

        // N18: above the screen; the helper slots between (yo-yo, effects) are left out, they are shown and hidden by other rules.
        int above = 0;
        for (int slot = 0; slot < ObjectTable.Slots; slot++)
        {
            if (slot is > ObjectTable.PlayerSlot and < ObjectTable.FirstEnemySlot || !o[slot].IsAboveScreen) continue;
            int picture = o[slot].Frame;
            if (picture is >= 0x7C and < 0x80) continue;
            view.Above[above] = Entity(o, slot, picture, count + waiting + above);
            above++;
        }
        view.AboveCount = above;
    }

    private void Add(FrameView view, ObjectTable o, int slot, ref int count)
    {
        if (slot >= ObjectTable.Slots || !o[slot].IsVisible) return;
        int picture = o[slot].Frame;
        if (picture is >= 0x7C and < 0x80) return;   // never drawn
        view.Entities[count] = Entity(o, slot, picture, count);
        count++;
    }

    private EntityView Entity(ObjectTable o, int slot, int picture, int priority)
    {
        byte flags = o[slot].ClassicFlags;
        return new EntityView
        {
            Id = _ids[slot], Slot = (byte)slot,
            Role = slot == 0 ? EntityRole.Player : slot == 2 ? EntityRole.Yoyo : slot < FirstDynamicSlot ? EntityRole.Effect : EntityRole.Enemy,
            Kind = slot >= FirstDynamicSlot ? o[slot].Kind : (byte)0,
            Picture = picture, X = o[slot].X, Y = o[slot].Y, Flags = flags,
            BehindBackground = (flags & 0x04) != 0,
            Priority = priority,
        };
    }

    private void TrackIds(ObjectTable o)
    {
        for (int slot = 0; slot < ObjectTable.Slots; slot++)
        {
            bool inUse = !o[slot].IsEmpty;
            if (slot < FirstDynamicSlot) { _ids[slot] = slot; continue; }
            if (inUse && (!_inUse[slot] || _kinds[slot] != o[slot].Kind || _entries[slot] != o[slot].Entry))
                _ids[slot] = _nextId++;
            _inUse[slot] = inUse;
            _kinds[slot] = o[slot].Kind;
            _entries[slot] = o[slot].Entry;
        }
    }
}

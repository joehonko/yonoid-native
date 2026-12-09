using YoNoid.Core.Player;
using YoNoid.Core.View;

namespace YoNoid.Render;

/// <summary>
/// How far the wide picture looks right (positive) or left (negative) of the original screen (N23, decision 0016). Picture
/// only: it reads the frame view once per logic step. Two parts:
/// - at a level's start and end the picture stops at the map's edge instead of showing nothing beyond it. This follows
///   from the camera alone, so it moves exactly with it;
/// - where the screen scrolls by itself (level 7) the picture looks ahead by its whole margin: its left edge is the
///   original screen's, the edge that pushes Noid along (and crushes him against a wall). It stays there, so the level
///   scrolls evenly; if the self-scrolling stops or starts the picture glides, one pixel a step.
/// No shift in vertical parts, in level 9's last part (its map is not in the pack, so only what the game holds beside the
/// screen can be shown) and at the end of level 9's first part (the climb that follows is centred).
/// </summary>
public sealed class PictureShift
{
    /// <summary>A camera step longer than this is a new place (a loaded state, a restart): the shift jumps there.</summary>
    private const int CameraJump = 16;

    private int _ahead, _level, _camera;
    private bool _known, _vertical;

    /// <summary>The shift for the last view given to <see cref="Step"/>.</summary>
    public int Value { get; private set; }

    /// <summary>Forget the last view: the next one is a new place.</summary>
    public void Reset() => (_known, Value) = (false, 0);

    /// <summary>One logic step. <paramref name="mapWidth"/>: the level map's width in pixels (0 = no map; a vertical level's has no room to shift); <paramref name="margin"/>: the picture's side areas.</summary>
    public void Step(FrameView view, int mapWidth, int margin)
    {
        var bg = view.Background;
        if (margin == 0 || mapWidth < NativeRenderer.Width + 2 * margin || bg.BandCount == 0 || bg.Bands[0].Layer != LayerKind.Level)
        {
            Reset();
            return;
        }
        ref var c = ref view.Camera;
        int camera = c.CameraX, level = view.Level.Level;
        bool moved = !_known || level != _level || Math.Abs(camera - _camera) > CameraJump;
        // Losing a life and leaving a level run in other modes, which clear the camera mode and the world flags while the
        // level is still on screen: the picture stays where it was.
        if (!moved && view.Mode != (byte)GameMode.Level) return;
        bool newPlace = moved || c.VerticalScrolling != _vertical;
        (_known, _level, _vertical, _camera) = (true, level, c.VerticalScrolling, camera);
        if (c.VerticalScrolling || c.AreaPart != 0)
        {
            (_ahead, Value) = (0, 0);
            return;
        }

        int target = c.SelfScrolling ? margin : 0;
        _ahead = newPlace ? target : _ahead + Math.Sign(target - _ahead);

        int end = Math.Min(mapWidth, (c.PageLimit + 1) * 256);
        int most = level == 9 ? margin : end - NativeRenderer.Width - margin - camera;   // the picture's right edge on the map's
        int least = margin - camera;                                                     // the picture's left edge on the map's
        Value = Math.Clamp(Math.Max(Math.Min(_ahead, most), least), -margin, margin);
    }
}

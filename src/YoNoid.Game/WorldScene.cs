using YoNoid.Core.Ppu;
using YoNoid.Core.World;
using YoNoid.RomTools;

namespace YoNoid.Game;

/// <summary>
/// Milestone 3 scene: level 1 streamed into the PPU model column by column, with a free camera.
/// Left/Right scroll with the original's walking speed model (+4 per frame up to 40, in 1/32 px; instant stop),
/// Up/Down move the vertical scroll 1 px per frame. Only the playfield (lines 0-174) scrolls. The fixed bands below
/// (water and status bar) and the sprites are not generated yet, so they are taken from a Mesen snapshot
/// (tools/mesen/snapshot-frame.lua); the status bar is a later milestone.
/// The title bar shows the tile under screen point (128, 100) and whether it counts as solid.
/// </summary>
public sealed class WorldScene : IScene
{
    private const int FirstFixedLine = 175;
    private const int Acceleration = 4, TopSpeed = 40;

    private readonly NesPpu _ppu;
    private readonly LevelData _level;
    private readonly ColumnStreamer _streamer;
    private readonly Camera _camera;
    private readonly int[] _systemPalette = new int[64];
    private int _speed, _fraction, _direction = 1;

    public WorldScene(NesRom rom, LevelData level, string snapshotPath, NesPalette palette)
    {
        _level = level;
        _ppu = FrameSnapshot.Load(snapshotPath, rom.Chr);
        for (int i = 0; i < 64; i++) _systemPalette[i] = palette[i];
        level.BackgroundPalette.CopyTo(_ppu.Palette, 0);
        _camera = new Camera(level.WidthPixels);
        _streamer = new ColumnStreamer(_ppu, level.TileColumns, level.GetTile, level.GetBlockColor);
        _streamer.Reset(_camera.X);
        Apply();
    }

    public string Status
    {
        get
        {
            int tile = TileMap.TileAtScreen(_ppu, _camera.X, _camera.Y, 128, 100);
            return $"camera {_camera.X},{_camera.Y} | tile at (128,100) ${tile:X2}{(TileMap.IsSolid(tile) ? " solid" : "")}";
        }
    }

    public void Step(HostInput input)
    {
        if (input.Left != input.Right)
        {
            _direction = input.Right ? 1 : -1;
            _speed = Math.Min(_speed + Acceleration, TopSpeed);
        }
        else _speed = 0;

        _fraction += _speed;
        int pixels = _fraction >> 5;
        _fraction &= 31;
        _camera.SetX(_camera.X + _direction * pixels);
        if (input.Up != input.Down) _camera.SetY(_camera.Y + (input.Down ? 1 : -1));

        _streamer.Update(_camera.X);
        Apply();
    }

    private void Apply()
    {
        int ppuX = _camera.X + 256;   // level 1 starts in the second nametable
        for (int y = 0; y < FirstFixedLine; y++)
        {
            _ppu.Lines[y].ScrollX = ppuX & 255;
            _ppu.Lines[y].NametableX = (ppuX >> 8) & 1;
            _ppu.Lines[y].YOffset = (_camera.Y + y) % 240;
        }
    }

    /// <summary>Moves the camera in one step (debug dumps), streaming the columns in between like a long scroll.</summary>
    public void JumpTo(int cameraX)
    {
        while (_camera.X != Math.Clamp(cameraX, 0, _camera.MaxX))
        {
            _camera.SetX(_camera.X + Math.Sign(cameraX - _camera.X) * Math.Min(2, Math.Abs(cameraX - _camera.X)));
            _streamer.Update(_camera.X);
        }
        Apply();
    }

    public void Draw(Span<int> rgb) => _ppu.Render(rgb, _systemPalette);
}

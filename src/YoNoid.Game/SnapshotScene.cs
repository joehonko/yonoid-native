using YoNoid.Core.Ppu;
using YoNoid.RomTools;

namespace YoNoid.Game;

/// <summary>
/// Development scene: shows a frame captured from Mesen (see tools/mesen/snapshot-frame.lua) through our PPU model.
/// Left/Right walk the camera with the original's speed model (+4 per step up to 40, in 1/32 px; instant stop),
/// which is a way to judge scrolling smoothness. Only the playfield (lines 0-174) scrolls; the bands below stay put.
/// </summary>
public sealed class SnapshotScene : IScene
{
    private const int FirstFixedLine = 175;
    private const int Acceleration = 4, TopSpeed = 40;

    private readonly NesPpu _ppu;
    private readonly int[] _systemPalette = new int[64];
    private readonly LineSetup[] _original = new LineSetup[NesPpu.Height];
    private int _cameraX, _speed, _fraction, _direction = 1;

    public SnapshotScene(NesRom rom, string snapshotPath, NesPalette palette)
    {
        _ppu = FrameSnapshot.Load(snapshotPath, rom.Chr);
        for (int i = 0; i < 64; i++) _systemPalette[i] = palette[i];
        Array.Copy(_ppu.Lines, _original, NesPpu.Height);
        _cameraX = _original[0].NametableX * 256 + _original[0].ScrollX;
    }

    public string Status => $"camera {_cameraX}";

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
        _cameraX = (_cameraX + _direction * pixels + 512) % 512;

        for (int y = 0; y < FirstFixedLine; y++)
        {
            _ppu.Lines[y].ScrollX = _cameraX & 255;
            _ppu.Lines[y].NametableX = _cameraX >> 8;
        }
    }

    public void Draw(Span<int> rgb) => _ppu.Render(rgb, _systemPalette);
}

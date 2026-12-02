using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using YoNoid.RomTools;

namespace YoNoid.Game;

/// <summary>
/// Throwaway debug window: shows the whole level 1 image, scrollable. Keys: Left/Right scroll (hold Shift for
/// fast), Up/Down change the CHR bank, +/- zoom, G block grid, O object markers, Esc quit.
/// The state is shown in the window title because there is no font yet.
/// </summary>
public sealed class ViewerGame : Microsoft.Xna.Framework.Game
{
    private readonly NesRom _rom;
    private readonly LevelData _level;
    private readonly NesPalette _palette;
    private int _bank;
    private int _scroll;   // level pixels
    private int _zoom = 3;
    private bool _grid, _objects = true;

    private readonly GraphicsDeviceManager _graphics;
    private SpriteBatch _batch = null!;
    private Texture2D _levelTexture = null!;
    private Texture2D _white = null!;
    private KeyboardState _previous;

    public ViewerGame(NesRom rom, LevelData level, NesPalette palette, int bank)
    {
        _rom = rom; _level = level; _palette = palette; _bank = bank;
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 1280,
            PreferredBackBufferHeight = 720,
            SynchronizeWithVerticalRetrace = true,
        };
        InactiveSleepTime = TimeSpan.Zero;
        IsMouseVisible = true;
        Window.AllowUserResizing = true;
    }

    protected override void LoadContent()
    {
        _batch = new SpriteBatch(GraphicsDevice);
        _white = new Texture2D(GraphicsDevice, 1, 1);
        _white.SetData([Color.White]);
        _levelTexture = new Texture2D(GraphicsDevice, _level.WidthPixels, _level.HeightPixels);
        RebuildLevelTexture();
    }

    private void RebuildLevelTexture()
    {
        var bank = _rom.File.Span.Slice(Mmc1Banks.ChrFileOffset(_rom.PrgSize, _bank), Mmc1Banks.ChrBankSize);
        int[] rgb = LevelImage.Render(_level, bank, _palette);
        var pixels = new Color[rgb.Length];
        for (int i = 0; i < rgb.Length; i++)
        {
            var (r, g, b) = NesPalette.Unpack(rgb[i]);
            pixels[i] = new Color(r, g, b);
        }
        _levelTexture.SetData(pixels);
    }

    private bool Pressed(KeyboardState now, Keys key) => now.IsKeyDown(key) && _previous.IsKeyUp(key);

    protected override void Update(GameTime gameTime)
    {
        var keys = Keyboard.GetState();
        if (keys.IsKeyDown(Keys.Escape)) Exit();

        int step = keys.IsKeyDown(Keys.LeftShift) ? 32 : 4;
        if (keys.IsKeyDown(Keys.Right)) _scroll += step;
        if (keys.IsKeyDown(Keys.Left)) _scroll -= step;
        if (Pressed(keys, Keys.Up)) { _bank = (_bank + 1) % (_rom.ChrSize / Mmc1Banks.ChrBankSize); RebuildLevelTexture(); }
        if (Pressed(keys, Keys.Down)) { int n = _rom.ChrSize / Mmc1Banks.ChrBankSize; _bank = (_bank + n - 1) % n; RebuildLevelTexture(); }
        if (Pressed(keys, Keys.OemPlus) || Pressed(keys, Keys.Add)) _zoom = Math.Min(8, _zoom + 1);
        if (Pressed(keys, Keys.OemMinus) || Pressed(keys, Keys.Subtract)) _zoom = Math.Max(1, _zoom - 1);
        if (Pressed(keys, Keys.G)) _grid = !_grid;
        if (Pressed(keys, Keys.O)) _objects = !_objects;

        int viewWidth = GraphicsDevice.Viewport.Width / _zoom;
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _level.WidthPixels - viewWidth));
        _previous = keys;
        Window.Title = $"Level viewer | CHR bank {_bank} | scroll {_scroll} px | zoom {_zoom}x | G grid, O objects, Up/Down bank";
        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.Black);
        int viewWidth = GraphicsDevice.Viewport.Width / _zoom + 1;
        int srcWidth = Math.Min(viewWidth, _level.WidthPixels - _scroll);
        int top = 40;

        _batch.Begin(samplerState: SamplerState.PointClamp);
        _batch.Draw(_levelTexture,
            new Rectangle(0, top, srcWidth * _zoom, _level.HeightPixels * _zoom),
            new Rectangle(_scroll, 0, srcWidth, _level.HeightPixels), Color.White);

        if (_grid)
            for (int x = -(_scroll % 32); x < viewWidth; x += 32)
                _batch.Draw(_white, new Rectangle(x * _zoom, top, 1, _level.HeightPixels * _zoom), new Color(255, 255, 255, 90));

        if (_objects)
            for (int col = 0; col < _level.Columns; col++)
            {
                int trigger = _level.ColumnTriggers[col];
                if (trigger == 0) continue;
                int x = (col * 32 - _scroll) * _zoom;
                if (x < -32 * _zoom || x > GraphicsDevice.Viewport.Width) continue;
                int y = top + _level.Objects[trigger].WorldY * _zoom;
                _batch.Draw(_white, new Rectangle(x, y - 2, 32 * _zoom, 4), new Color(255, 40, 40, 200));
            }
        _batch.End();
        base.Draw(gameTime);
    }
}

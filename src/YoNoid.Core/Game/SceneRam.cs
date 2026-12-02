namespace YoNoid.Core.Game;

/// <summary>
/// A view of the original's 2 KB of RAM for the screens that reuse bytes freely (the pizza contest, story screens,
/// the ending). Many of their bytes share an address with a field of the level code (a card cursor lives where the
/// level keeps its last vertical page, and so on), so the scene code names the address and this view decides who owns
/// it: an address with an alias reads and writes the model's field, every other address is a plain byte kept here.
/// <see cref="Touched"/> lists the plain addresses written so far, so replay tests can compare exactly those.
/// </summary>
public sealed class SceneRam
{
    private readonly byte[] _plain = new byte[0x800];
    private readonly bool[] _touched = new bool[0x800];
    private readonly Dictionary<int, (Func<byte> Get, Action<byte> Set)> _aliases = [];

    public byte this[int address]
    {
        get => _aliases.TryGetValue(address, out var a) ? a.Get() : _plain[address];
        set
        {
            if (_aliases.TryGetValue(address, out var a)) a.Set(value);
            else
            {
                _plain[address] = value;
                _touched[address] = true;
            }
        }
    }

    public void Alias(int address, Func<byte> get, Action<byte> set) => _aliases[address] = (get, set);

    /// <summary>Plain (non-aliased) addresses written since the start.</summary>
    public IEnumerable<int> Touched => Enumerable.Range(0, 0x800).Where(a => _touched[a] && !_aliases.ContainsKey(a));

    /// <summary>The plain byte at an address, ignoring aliases (for tests).</summary>
    public byte Plain(int address) => _plain[address];

    /// <summary>Sets a plain byte without marking it written (tests load the start state of a capture this way).</summary>
    public void LoadPlain(int address, byte value) => _plain[address] = value;
}

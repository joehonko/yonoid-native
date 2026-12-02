using YoNoid.Core.Player;

namespace YoNoid.Core.State;

/// <summary>
/// The buttons held on every step of a run since power-on (N8 step 3): replaying them on a new <see cref="Game.GameRun"/>
/// with the same content and start gives the same game, so a save state can be rebuilt after a code update changed the
/// state's layout. Kept beside the run, not in it (a copy of the run for rewind should not copy the whole history); one
/// entry per step the run took, so <see cref="Count"/> equals <see cref="Game.GameRun.Steps"/>.
/// </summary>
public sealed class InputLog
{
    private readonly List<Buttons> _held = [];

    public int Count => _held.Count;
    public Buttons this[int step] => _held[step];

    public void Add(Buttons held) => _held.Add(held);

    /// <summary>Keeps the first <paramref name="steps"/> entries (after going back in time).</summary>
    public void Truncate(int steps)
    {
        if (steps < _held.Count) _held.RemoveRange(steps, _held.Count - steps);
    }

    public InputLog Copy()
    {
        var copy = new InputLog();
        copy._held.AddRange(_held);
        return copy;
    }

    /// <summary>Run-length coded: (buttons, steps) pairs; buttons stay the same for many steps, so an hour is a few KiB.</summary>
    public void Write(BinaryWriter w)
    {
        w.Write(_held.Count);
        int i = 0;
        while (i < _held.Count)
        {
            int run = 1;
            while (i + run < _held.Count && _held[i + run] == _held[i]) run++;
            w.Write((byte)_held[i]);
            w.Write7BitEncodedInt(run);
            i += run;
        }
    }

    public static InputLog Read(BinaryReader r)
    {
        var log = new InputLog();
        int count = r.ReadInt32();
        if (count < 0) throw new InvalidDataException("bad input log length");
        while (log.Count < count)
        {
            var held = (Buttons)r.ReadByte();
            int run = r.Read7BitEncodedInt();
            if (run <= 0 || log.Count + run > count) throw new InvalidDataException("bad input log");
            for (int k = 0; k < run; k++) log._held.Add(held);
        }
        return log;
    }
}

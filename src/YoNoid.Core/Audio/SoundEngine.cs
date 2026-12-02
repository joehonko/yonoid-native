namespace YoNoid.Core.Audio;

/// <summary>One write to a sound register ($4000-$4017).</summary>
public readonly record struct ApuWrite(int Address, byte Value);

/// <summary>
/// The original's sound engine (PRG bank 6), ported routine by routine. The game asks for a sound by number
/// (<see cref="Request"/>, any time during its logic) and the engine's per-frame step (<see cref="Update"/>, once per
/// frame before the logic) advances the music and effects and writes the sound registers, which are collected in
/// <see cref="Writes"/>. All song data is read from the user's ROM at run time through <c>rom</c>, which reads bank 6
/// as mapped at $8000-$BFFF. Findings: rom-notes.md, "Milestone 9 research".
///
/// Five "slots" of 19 bytes each live in the page at $0100 (slot offsets 0, $13, $26, $39, $4C): pulse 1, pulse 2,
/// triangle, noise, and a fifth that is not a channel but the saved copy of pulse 1's music while an effect borrows
/// pulse 1. A slot holds the number of the sound playing (0 = free; a lower number wins over a higher one), the
/// stream position and the note and envelope state.
/// </summary>
public sealed class SoundEngine(Func<int, byte> rom)
{
    // Slot layout (offsets from the slot's start in the $0100 page).
    private const int Id = 0;             // sound number playing, 0 = free
    private const int Flags = 1;          // bit 7 = note format with pitch/length packed in one byte, bit 6 = detune by one, bit 5 = inside a call, bit 4 = inside a loop, low nibble = envelope mode
    private const int PtrLo = 2;          // position in the stream (2 bytes)
    private const int Duration = 4;       // frames left in the current note
    private const int Unit = 5;           // frames per length unit
    private const int Volume = 6;         // value of the volume register ($4000 etc.) as last written
    private const int BaseVolume = 7;     // volume the note starts from / returns to
    private const int Sweep = 8;          // value of the sweep register
    private const int LastHigh = 9;       // last high period byte written (a note is only retriggered when it changes)
    private const int Octave = 0xA;       // octave shift (4 = none)
    private const int Envelope = 0xB;     // envelope lengths (high nibble: attack, low nibble: release)
    private const int EnvTimer = 0xC;     // envelope timer
    private const int LoopCount = 0xD;    // pass counter of the loop being run
    private const int InnerCount = 0xE;   // pass counter of a second, nested loop
    private const int LoopAddress = 0xF;  // stream position of the loop command being run (2 bytes)
    private const int ReturnAddress = 0x11; // where a call returns to (2 bytes)

    private const int SavedSlot = 0x4C;
    private const int SlotSize = 0x13;

    /// <summary>The engine's memory: the page at $0100 (slots at $0100-$015E).</summary>
    public byte[] Ram { get; } = new byte[0x100];

    /// <summary>The game's pause flag ($006A): while set, everything except sounds 5 and 6 stands still.</summary>
    public byte Paused { get; set; }

    /// <summary>The register writes made since the caller last cleared the list, in order.</summary>
    public List<ApuWrite> Writes { get; } = [];

    // Zero-page work bytes of the original ($18-$1F): descriptor and stream positions, temporaries, current slot and channel.
    private int _descriptor, _stream, _period;
    private int _slot, _reg;

    /// <summary>The sound number of the latest request ($00F3).</summary>
    public byte LastRequest { get; private set; }

    private void Write(int address, int value) => Writes.Add(new ApuWrite(address, (byte)value));

    private byte Stream(int y) => rom((_stream + y) & 0xFFFF);

    /// <summary>Silences one channel's volume and sweep registers (the triangle gets 0, the others a "volume 0, halted" value).</summary>
    private void SilenceChannel(int reg)
    {
        int v = reg == 8 ? 0 : 0x30;
        Write(0x4000 + reg, v);
        Write(0x4001 + reg, v);
    }

    // ---- The pause (done by the game's pause routine in the fixed bank, which reaches into the engine's memory).

    private const int PauseCopy = 0x5F;

    /// <summary>Pausing: pulse 1's slot is copied to a spare place (right after the pause jingle took the slot).</summary>
    public void PauseSave()
    {
        for (int i = 0; i < SlotSize; i++) Ram[PauseCopy + i] = Ram[i];
    }

    /// <summary>Unpausing: pulse 1's slot gets the copy back and its last high period byte is cleared.</summary>
    public void PauseRestore()
    {
        for (int i = 0; i < SlotSize; i++) Ram[i] = Ram[PauseCopy + i];
        Ram[LastHigh] = 0;
    }

    // ---- Requests.

    /// <summary>
    /// Starts a sound. Its descriptor lists up to 7 tracks (channel, note format, stream position); a track only takes
    /// its channel if the sound playing there is free or has a number that is not lower than the new one.
    /// </summary>
    public void Request(byte id)
    {
        LastRequest = id;
        int table = (id * 2) & 0xFF;
        _descriptor = rom(0x8009 + table) | rom(0x800A + table) << 8;
        byte tracks = (byte)(rom(_descriptor) & 7);
        int y = 0;
        do
        {
            int first = rom((_descriptor + y) & 0xFFFF);
            int x = rom(0xB25F + ((first >> 4) & 7));   // slot offset of the track's channel
            int current = Ram[x + Id];
            bool take = true;
            if (current != 0)
            {
                if (current < id) take = false;
                else if (x == 0 && Ram[SavedSlot + Id] == 0)
                {
                    // Pulse 1 is busy with music: keep a copy of it that goes on running silently.
                    for (int i = 0; i < SlotSize; i++) Ram[SavedSlot + i] = Ram[i];
                }
            }
            if (!take)
            {
                y += 3;
                continue;
            }
            Ram[x + Flags] = (byte)(first & 0x80);
            y++;
            Ram[x + PtrLo] = rom((_descriptor + y) & 0xFFFF);
            y++;
            Ram[x + PtrLo + 1] = rom((_descriptor + y) & 0xFFFF);
            _stream = Ram[x + PtrLo] | Ram[x + PtrLo + 1] << 8;
            for (int i = Duration; i < Duration + 14; i++) Ram[x + i] = 0;
            Ram[x + Duration] = 1;
            Ram[x + Id] = Stream(0) == 0xFF ? (byte)0 : id;   // a stream that starts with the end mark is just a "silence" request
            if (x != SavedSlot) SilenceChannel((x >> 2) & 0x0C);
            y++;
        } while (--tracks != 0);
    }

    // ---- The per-frame step.

    /// <summary>Runs every slot for one frame, in the order pulse 1, pulse 2, triangle, noise, saved copy.</summary>
    public void Update()
    {
        int counter = 0, x = 0, y = 0;
        while (true)
        {
            _slot = x;
            _reg = y;
            if (Ram[x + Id] != 0) RunSlot(x);
            x = (_slot + SlotSize) & 0xFF;
            y = (_reg + 4) & 0xFF;
            // Restoring pulse 1's music resets the slot and channel counters: the pass then wraps round to the
            // second slot and ends here, the second time round.
            if (y == 4)
            {
                if (counter != 0) return;
                counter = 1;
            }
            if (x == 0x5F) return;
        }
    }

    private void RunSlot(int x)
    {
        while (true)
        {
            int y = 0;
            _stream = Ram[x + PtrLo] | Ram[x + PtrLo + 1] << 8;
            if (--Ram[x + Duration] != 0)
            {
                // The note goes on.
                if (Paused != 0 && Ram[x + Id] != 5 && Ram[x + Id] != 6)
                {
                    Freeze(x);
                    return;
                }
                if ((Ram[x + Flags] & 0x80) != 0 && x != SavedSlot) EnvelopeStep(x);
                return;
            }
            // The note has run out: read the next command.
            if (Paused != 0)
            {
                if (Ram[x + Id] != 5 && Ram[x + Id] != 6)
                {
                    Freeze(x);
                    return;
                }
            }
            else if (x == SavedSlot && Ram[Id] == 0)
            {
                RestoreSavedMusic();
                x = 0;
            }
            while (true)
            {
                int cmd = Stream(y);
                if (cmd == 0xFD)
                {
                    // Call: remember where to return to, go to the address that follows.
                    Ram[x + Flags] |= 0x20;
                    y++;
                    Ram[x + PtrLo] = Stream(y);
                    y++;
                    Ram[x + PtrLo + 1] = Stream(y);
                    y++;
                    int back = (_stream + y) & 0xFFFF;
                    Ram[x + ReturnAddress] = (byte)back;
                    Ram[x + ReturnAddress + 1] = (byte)(back >> 8);
                    break;
                }
                if (cmd == 0xFE)
                {
                    LoopCommand(x, y);
                    break;
                }
                if (cmd == 0xFF)
                {
                    // Return from a call, or the end of the track.
                    if ((Ram[x + Flags] & 0x20) == 0)
                    {
                        StopChannel(x);
                        return;
                    }
                    Ram[x + Flags] &= 0xDF;
                    Ram[x + PtrLo] = Ram[x + ReturnAddress];
                    Ram[x + PtrLo + 1] = Ram[x + ReturnAddress + 1];
                    break;
                }
                if ((x == SavedSlot || x < 0x26) && cmd == 0xF8)
                {
                    y++;
                    byte arg = Stream(y);
                    if (arg == 0xFF) Ram[x + Flags] |= 0x40;
                    else if (arg == 0xFE) Ram[0x72] = 0xFE;
                    else throw new NotSupportedException("Sound command F8 with an argument other than $FF/$FE hangs the original.");
                    y++;
                    continue;
                }
                if (cmd == 0xFC)
                {
                    y++;
                    Ram[x + Unit] = Stream(y);
                    y++;
                    Ram[x + Volume] = Ram[x + BaseVolume] = Stream(y);
                    if ((Ram[x + Flags] & 0x80) != 0)
                    {
                        y++;
                        Ram[x + Flags] = (byte)((Ram[x + Flags] & 0xF0) | (Stream(y) & 0x0F));
                        y++;
                        Ram[x + Envelope] = Stream(y);
                    }
                    y++;
                    continue;
                }
                if (cmd == 0xFB)
                {
                    y++;
                    Ram[x + Unit] = Stream(y);
                    y++;
                    continue;
                }
                if (cmd == 0xFA)
                {
                    y++;
                    Ram[x + BaseVolume] = Stream(y);
                    y++;
                    continue;
                }
                if ((Ram[x + Flags] & 0x80) != 0) MusicNote(x, y);
                else SimpleNote(x, y);
                return;
            }
            // Call, loop and return all end by running the new position at once, in this same frame.
            Ram[x + Duration]++;
        }
    }

    /// <summary>While paused: the note's timer does not run and the channel is held silent.</summary>
    private void Freeze(int x)
    {
        Ram[x + Duration]++;
        SilenceChannel(_reg);
    }

    /// <summary>Stream command FE: repeat a stretch (count, target); loops can nest once. Counters are kept in the slot.</summary>
    private void LoopCommand(int x, int y)
    {
        bool nested = (Ram[x + Flags] & 0x10) != 0
            && (Ram[x + LoopAddress] != (_stream & 0xFF) || Ram[x + LoopAddress + 1] != (_stream >> 8));
        int counter = nested ? InnerCount : LoopCount;
        byte pass = Ram[x + counter]++;
        y++;
        byte count = Stream(y);
        if (pass == count && count != 0xFF)
        {
            // Done: clear the counters and carry on after the command.
            Ram[x + counter] = 0;
            if (!nested)
            {
                Ram[x + LoopAddress] = 0;
                Ram[x + LoopAddress + 1] = 0;
                Ram[x + Flags] &= 0xEF;
            }
            SetPosition(y + 2);
            return;
        }
        if (!nested)
        {
            Ram[x + Flags] |= 0x10;
            Ram[x + LoopAddress] = (byte)_stream;
            Ram[x + LoopAddress + 1] = (byte)(_stream >> 8);
        }
        y++;
        Ram[x + PtrLo] = Stream(y);
        y++;
        Ram[x + PtrLo + 1] = Stream(y);
    }

    /// <summary>Points the slot at the byte after stream offset y.</summary>
    private void SetPosition(int y)
    {
        int next = (_stream + y + 1) & 0xFFFF;
        Ram[_slot + PtrLo] = (byte)next;
        Ram[_slot + PtrLo + 1] = (byte)(next >> 8);
    }

    /// <summary>Frees a slot and silences its channel.</summary>
    private void StopChannel(int x)
    {
        Ram[x + Id] = 0;
        Ram[x + Flags] = 0;
        if (x != SavedSlot) SilenceChannel(_reg);
    }

    /// <summary>An effect on pulse 1 has ended: bring back the music that kept running silently in the fifth slot.</summary>
    private void RestoreSavedMusic()
    {
        for (int i = 0; i < SlotSize; i++) Ram[i] = Ram[SavedSlot + i];
        Ram[SavedSlot + Id] = 0;
        Ram[SavedSlot + Flags] = 0;
        _slot = 0;
        _reg = 0;
        Ram[LastHigh] = 0xFF;   // the restored note is played again from its start
    }

    /// <summary>The optional sweep prefix of a note (command F9 and a value).</summary>
    private int SweepPrefix(int x, int y)
    {
        if (Stream(y) == 0xF9)
        {
            y++;
            Ram[x + Sweep] = Stream(y);
            y++;
        }
        return y;
    }

    // ---- Notes.

    /// <summary>
    /// A note in the plain format (effects, the noise channel): two bytes, the high byte carrying the volume in its upper
    /// nibble and the high period bits in its lower bits; the noise channel and triangle read them differently.
    /// </summary>
    private void SimpleNote(int x, int y)
    {
        Ram[x + Duration] = Ram[x + Unit];
        int a = Ram[x + Volume];
        if (x == SavedSlot || x < 0x26)
        {
            y = SweepPrefix(x, y);
            a = Ram[x + Volume];
        }
        if (x != 0x26 && (a & 0x10) != 0)
        {
            // Constant-volume flag: the note's upper nibble is the volume.
            a = (a & 0xF0) | (Stream(y) >> 4);
            Ram[x + Volume] = (byte)a;
        }
        if (x != SavedSlot)
        {
            Write(0x4000 + _reg, a);
            if (x < 0x26) Write(0x4001 + _reg, Ram[x + Sweep]);
        }
        int first = Stream(y);
        if (x == 0x39)
        {
            bool shortMode = (first & 1) != 0;
            y++;
            int second = Stream(y);
            _period = (second & 0x0F) | ((second & 0xF0) | (shortMode ? 8 : 0)) << 8;
        }
        else
        {
            if (x != 0x26) first &= 7;
            y++;
            _period = Stream(y) | first << 8;
        }
        WritePeriod(x);
        SetPosition(y);
    }

    /// <summary>
    /// A note in the packed format (music on pulse 1, 2 and triangle): optional unit/volume/octave prefix bytes, then one
    /// byte with pitch (upper nibble, 14 = rest), a "dotted" bit and the length (low 3 bits, in units).
    /// </summary>
    private void MusicNote(int x, int y)
    {
        if (x != 0x26)
        {
            y = SweepPrefix(x, y);
            if (x != SavedSlot) Write(0x4001 + _reg, Ram[x + Sweep]);
        }
        while (true)
        {
            int b = Stream(y);
            int kind = b & 0xF0;
            if (kind == 0xD0)
            {
                Ram[x + Unit] = (byte)(b & 0x0F);
                y++;
            }
            else if (kind == 0xC0)
            {
                Ram[x + BaseVolume] = (byte)((Ram[x + BaseVolume] & 0xF0) | (b & 0x0F));
                y++;
            }
            else break;
        }
        int octave = Stream(y) + 0x10;
        if (octave > 0xFF)
        {
            Ram[x + Octave] = (byte)octave;
            y++;
        }
        SetPosition(y);

        int note = Stream(y);
        // Length: unit x (1, 2, 4, 8, 16, 32, 48 ...), the sum is formed with the carry kept between additions.
        int multiplier = rom(0xB603 + (note & 7));
        int sum = 0, carry = 0;
        for (int i = multiplier; i >= 0; i--)
        {
            sum = sum + Ram[x + Unit] + carry;
            carry = sum > 0xFF ? 1 : 0;
            sum &= 0xFF;
        }
        byte duration = (byte)sum;
        if ((note & 8) != 0) duration = (byte)(duration + (duration >> 1));
        Ram[x + Duration] = duration;

        int attack = Ram[x + Envelope] >> 4;
        Ram[x + Volume] = (byte)attack;
        Ram[x + EnvTimer] = (byte)(attack + duration);

        int volume = Ram[x + BaseVolume];
        if ((volume & 0x10) != 0 && (Ram[x + Flags] & 1) != 0)
        {
            // Fade in: start the attack steps below the base volume (not below 0).
            volume = (volume & 0x0F) < attack ? volume & 0xF0 : volume - attack;
        }
        Ram[x + Volume] = (byte)volume;
        if (x != SavedSlot) Write(0x4000 + _reg, volume);

        int pitch = note >> 4;
        if (pitch == 0x0E)
        {
            // Rest.
            if (x != SavedSlot) Write(0x4000 + _reg, _reg == 8 ? 0 : 0x30);
            return;
        }
        int index = pitch * 2;
        int high = rom(0xB67C + index), low = rom(0xB67D + index);
        _period = low | high << 8;
        int shift = Ram[x + Octave];
        while (shift != 4)
        {
            _period >>= 1;
            shift = (shift + 1) & 0xFF;
            if (shift == 0) break;
        }
        WritePeriod(x);
    }

    /// <summary>Writes the period registers ($4002/$4003 and their channel equivalents) for the note in <c>_period</c>.</summary>
    private void WritePeriod(int x)
    {
        if (x == SavedSlot) return;
        int high = (_period >> 8) & 0xFF, low = _period & 0xFF;
        if (x < 0x26 && (Ram[x + Flags] & 0x40) != 0)
        {
            low = (low + 1) & 0xFF;
            if (low == 0) high = (high + 1) & 0xFF;
        }
        Write(0x4002 + _reg, low);
        int a = low;   // the value the original compares below: the low byte, unless the pulse/long-note case loads the high byte
        if (x < 0x26 || (x == 0x26 && (Ram[x + Flags] & 0x80) != 0))
        {
            high |= 8;
            a = high;
        }
        bool write = true;
        if (x != 0x26)
        {
            if (a != Ram[x + LastHigh]) Ram[x + LastHigh] = (byte)a;
            else if (x != 0x39 && (Ram[x + Volume] & 0x10) != 0 && Ram[x + Sweep] == 0) write = false;
        }
        if (write) Write(0x4003 + _reg, high);
    }

    // ---- The envelope, once per frame.

    /// <summary>Volume envelope of a packed-format note: ramps the volume up while the attack lasts, down towards the note's end.</summary>
    private void EnvelopeStep(int x)
    {
        _stream = (_stream - 1) & 0xFFFF;   // the note byte just played
        if ((Stream(0) & 0xF0) == 0xE0) return;   // rest
        if (x != 0x26 && (Ram[x + Volume] & 0x10) == 0) return;   // hardware envelope in use
        Ram[x + EnvTimer]--;
        bool fall = false;
        if (Ram[x + EnvTimer] == Ram[x + Duration])
        {
            int release = Ram[x + Envelope] & 0x0F;
            if (release == 0 || release < Ram[x + EnvTimer]) return;
            if (x == 0x26)
            {
                Write(0x4000 + _reg, 0);
                return;
            }
            fall = true;
        }
        else
        {
            Ram[x + EnvTimer]--;
            int mode = Ram[x + Flags] & 0x0F;
            if (mode == 0) fall = true;
            else
            {
                if ((mode & 1) == 0) return;
                int target = Ram[x + BaseVolume] & 0x0F;
                if ((Ram[x + Volume] & 0x0F) == target) return;
                Ram[x + Volume]++;
                Write(0x4000 + _reg, Ram[x + Volume]);
                return;
            }
        }
        if (fall)
        {
            if ((Ram[x + Volume] & 0x0F) == 0) return;
            Ram[x + Volume]--;
            Write(0x4000 + _reg, Ram[x + Volume]);
        }
    }
}

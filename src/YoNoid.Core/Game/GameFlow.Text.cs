using YoNoid.Core.Player;
namespace YoNoid.Core.Game;

/// <summary>
/// The text box shared by the pizza contest, the story screens and the level clear (fixed bank; rom-notes.md,
/// "Milestone 8 research"). A message is picked from a table in bank 6, copied into a buffer at $0380 and then typed
/// on the screen, one character every second frame: each character is a two-tile column written straight to the start
/// of the video queue. Before the typing starts, the box's background jobs are queued one per frame.
/// </summary>
public sealed partial class GameFlow
{
    // The text engine's bytes.
    private const int TextIndex = 0xA8;      // read position in the buffer; bit 7 set = the box's background jobs are running
    private const int TextAddressHigh = 0xAB;  // video address of the next character (high byte; 0 = nothing being typed)
    private const int TextAddressLow = 0xAC;
    private const int TextBuffer = 0x0380;

    /// <summary>
    /// Starts a message: copies its text into the buffer, picks where the box starts for the current mode and moves the
    /// sub-mode on (the original's message calls all do this). The contest in level 14 uses its own set of messages.
    /// </summary>
    private void StartMessage(int message)
    {
        if (Level.Mode == GameMode.Contest && Level.Level == 0x0E) message += 0x20;
        int table = _tables.Screen(0x8005) | _tables.Screen(0x8006) << 8;
        int entry = table + (message << 1);
        int text = _tables.Screen(entry) | _tables.Screen(entry + 1) << 8;
        Mem[0xCE] = (byte)text;       // (the original keeps the message's address in two bytes the player code uses for jumps)
        Mem[0xCF] = (byte)(text >> 8);
        int x = 0;
        while (true)
        {
            byte c = _tables.Screen(text++);
            if (c == 0) break;
            Mem[TextBuffer + x++] = c;
        }
        Mem[TextBuffer + x] = 0;
        BeginTyping();
    }

    /// <summary>The box's position by mode (a ROM row), the sub-mode moves on and the background jobs start.</summary>
    private void BeginTyping()
    {
        int row = Level.Mode == GameMode.Contest ? 1 : Level.Mode == GameMode.Story ? 2 : 0;
        Mem[TextAddressHigh] = _tables.Fixed(0xF48C + row * 2);
        Mem[TextAddressLow] = _tables.Fixed(0xF48D + row * 2);
        Mem[TextIndex] = 0;
        Level.SubMode++;
        Mem[TextIndex] = 0x80;
    }

    /// <summary>
    /// Runs after the mode's logic every frame, in the level clear (3), the contest (10) and the story screens (11):
    /// first the box's background jobs, one per frame; then, every second frame, the next character is queued.
    /// </summary>
    private void Typewriter()
    {
        if (Flow.Paused != 0) return;
        if (Level.Mode is not (GameMode.LevelClear or GameMode.Contest or GameMode.Story)) return;
        int jobs = Level.Mode == GameMode.LevelClear ? 3 : 2;
        if ((Mem[TextIndex] & 0x80) != 0)
        {
            int n = Mem[TextIndex] & 0x7F;
            if (n >= jobs)
            {
                Mem[TextIndex] = 0;
                return;
            }
            n += 0x19;
            if (jobs == 2) n += 7;
            QueueJob(n);
            Mem[TextIndex]++;
            return;
        }
        if (Mem[TextAddressHigh] == 0) return;
        if ((Level.FrameCounter & 1) != 0) return;
        int x = Mem[TextIndex];
        byte a = Mem[TextBuffer + x];
        if (a == 0)
        {
            Mem[TextAddressHigh] = 0;
            Mem[TextIndex] = 0;
            return;
        }
        var queue = Logic.Video;
        queue[5] = 0;
        a = Mem[TextBuffer + x];
        if (a == 0x20)
        {
            x = 0x5B;
            a = 0;
        }
        else x = 0;
        if (a >= 0xFC)
        {
            // $FE ends a line's text quietly; the others start a new line two rows down.
            if (a == 0xFE) { a = 0; x = 0; }
            else
            {
                int low = (Mem[TextAddressLow] & 0xE0) + 0x40;
                if (low > 0xFF) Mem[TextAddressHigh]++;
                Mem[TextAddressLow] = (byte)((byte)low + (Level.Mode == GameMode.Contest ? 5 : 4));
                a = 0;
                x = 0xFF;
            }
        }
        if (x != 0xFF)
        {
            queue[4] = a;
            queue[3] = (byte)x;
            queue[2] = 2;
            queue[1] = Mem[TextAddressLow];
            a = (Level.PpuCtrl & 0x10) != 0 ? Mem[TextAddressHigh] : (byte)(Mem[TextAddressHigh] + 4);
        }
        queue[0] = a;
        Mem[TextIndex]++;
        Mem[TextAddressLow]++;
    }
}

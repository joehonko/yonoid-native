using YoNoid.Core.Player;
namespace YoNoid.Core.Game;

/// <summary>
/// The text box shared by the pizza contest, the story screens and the level clear (fixed bank; rom-notes.md,
/// "Milestone 8 research"). A message is picked from the content, copied into a buffer at $0380 and then typed
/// on the screen, one character every second frame: each character is a two-tile column written straight to the start
/// of the video queue. Before the typing starts, the box's background jobs are queued one per frame.
/// </summary>
public sealed partial class GameFlow
{
    /// <summary>
    /// Starts a message: copies its text into the buffer, picks where the box starts for the current mode and moves the
    /// sub-mode on (the original's message calls all do this). The contest in level 14 uses its own set of messages.
    /// </summary>
    private void StartMessage(int message)
    {
        if (Level.Mode == GameMode.Contest && Level.Level == 0x0E) message += 0x20;
        var text = Content.Messages[message] ?? throw new NotSupportedException($"There is no message ${message:X2}.");
        var box = Scenes.Text;
        box.MessageLow = (byte)text.ClassicAddress;
        box.MessageHigh = (byte)(text.ClassicAddress >> 8);
        text.Characters.CopyTo(box.Buffer, 0);
        box.Buffer[text.Characters.Length] = 0;
        BeginTyping();
    }

    /// <summary>The box's position by mode, the sub-mode moves on and the background jobs start.</summary>
    private void BeginTyping()
    {
        int row = Level.Mode == GameMode.Contest ? 1 : Level.Mode == GameMode.Story ? 2 : 0;
        Scenes.Text.AddressHigh = Content.Scenes.TextPlaces[row][0];
        Scenes.Text.AddressLow = Content.Scenes.TextPlaces[row][1];
        Level.SubMode++;
        Scenes.Text.Index = 0x80;
    }

    /// <summary>
    /// Runs after the mode's logic every frame, in the level clear (3), the contest (10) and the story screens (11):
    /// first the box's background jobs, one per frame; then, every second frame, the next character is queued.
    /// </summary>
    private void Typewriter()
    {
        if (Flow.Paused != 0) return;
        if (!HasTextBox) return;
        var text = Scenes.Text;
        int jobs = Level.Mode == GameMode.LevelClear ? 3 : 2;
        if ((text.Index & 0x80) != 0)
        {
            int n = text.Index & 0x7F;
            if (n >= jobs)
            {
                text.Index = 0;
                return;
            }
            n += 0x19;
            if (jobs == 2) n += 7;
            QueueJob(n);
            text.Index++;
            return;
        }
        if (!text.Typing) return;
        if ((Level.FrameCounter & 1) != 0) return;
        int x = text.Index;
        byte a = text.Buffer[x];
        if (a == 0)
        {
            text.AddressHigh = 0;
            text.Index = 0;
            return;
        }
        var queue = Logic.Video;
        queue[5] = 0;
        a = text.Buffer[x];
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
                int low = (text.AddressLow & 0xE0) + 0x40;
                if (low > 0xFF) text.AddressHigh++;
                text.AddressLow = (byte)((byte)low + (Level.Mode == GameMode.Contest ? 5 : 4));
                a = 0;
                x = 0xFF;
            }
        }
        if (x != 0xFF)
        {
            queue[4] = a;
            queue[3] = (byte)x;
            queue[2] = 2;
            queue[1] = text.AddressLow;
            a = (Level.PpuCtrl & 0x10) != 0 ? text.AddressHigh : (byte)(text.AddressHigh + 4);
        }
        queue[0] = a;
        text.Index++;
        text.AddressLow++;
    }
}

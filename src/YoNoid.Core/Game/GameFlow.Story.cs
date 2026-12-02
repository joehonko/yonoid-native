using YoNoid.Core.Player;

namespace YoNoid.Core.Game;

/// <summary>
/// Game mode 11, the story screens the title shows when it is left alone (fixed bank plus a small routine in bank 5;
/// rom-notes.md, "Milestone 8 research"): three scenes (screens $16, $17, $18), each set up, faded in, given a typed
/// message and, once the message is typed and 32 quiet frames have passed (or A is pressed), faded out. Start or
/// Select jumps to the final fade; afterwards the game returns to the title. (Mode 12, which would use the same
/// scene routine, is never entered by the original's code.)
/// </summary>
public sealed partial class GameFlow
{
    private void Story()
    {
        if ((Mem[0x65] & 0x30) != 0) Level.SubMode = 0x15;
        switch (Level.SubMode)
        {
            case 0 or 3 or 7 or 0x0A or 0x0E or 0x11:
                if (Flow.SplitLine != 0) Flow.SplitOn = 1;
                Fade();
                break;
            case 0x15: Fade(); break;
            case 1: SetUpScreen(0x16); Level.SubMode++; break;
            case 8: SetUpScreen(0x17); Level.SubMode++; break;
            case 0x0F: SetUpScreen(0x18); Level.SubMode++; break;
            case 2 or 9 or 0x10: Level.SubMode++; break;
            case 4 or 0x0B or 0x12:
                Flow.SplitOn = 1;
                Level.SubMode++;
                break;
            case 5: StartMessage(0x20); break;
            case 0x0C: StartMessage(0x21); break;
            case 0x13: StartMessage(0x22); break;
            case 6 or 0x0D or 0x14: WaitForText(); break;
            case 0x16:
                Level.Mode = GameMode.Title;
                Level.SubMode = 0;
                Mem[TextAddressHigh] = 0;
                break;
            default: throw new NotSupportedException($"Story sub-mode ${Level.SubMode:X2} is not ported.");
        }
    }

    /// <summary>
    /// The demo's button playback at the start of each play frame (fixed bank; camera mode bit 6): a ROM list of
    /// (buttons, frames) pairs per demo, picked by the demo number; the buttons held become the newly pressed ones at
    /// each change. After the list's end marker the demo goes on running right and jumping.
    /// </summary>
    private void DemoInput(ref Buttons held, ref Buttons pressed)
    {
        if ((Level.CameraMode & CameraModes.Demo) == 0) return;
        if (--Flow.DemoTimer == 0)
        {
            int entry = ((Flow.GameOverPick >> 1) - 1 & 0xFF) * 2;
            int list = _tables.ScreenWord(0xAF3F + entry);
            int y = Flow.DemoIndex;
            Flow.DemoButtons = _tables.Screen(list + y);
            y++;
            Mem[0x65] = Flow.DemoButtons;
            Flow.DemoTimer = _tables.Screen(list + y);
            y++;
            Flow.DemoIndex = (byte)y;
        }
        pressed = (Buttons)Mem[0x65];
        int a = Flow.DemoButtons;
        if (a != 0x0F)
        {
            Mem[0x67] = (byte)a;
            held = (Buttons)a;
            return;
        }
        Flow.DemoTimer++;
        Mem[0x67] |= 0x81;
        int f = Level.FrameCounter & 0x7F;
        if (f == 0) Mem[0x65] |= 0x40;
        if (f == 0x0A) Mem[0x65] |= 0x80;
        held = (Buttons)Mem[0x67];
        pressed = (Buttons)Mem[0x65];
    }
}

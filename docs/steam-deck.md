# Playing on the Steam Deck

The Linux build (`YoNoid-Native-x86_64.AppImage`, under **Releases** on the repository page) runs on the Steam Deck as it
is. It contains no game data: on first run it builds the data from your own *Yo! Noid* (USA) NES ROM, as on Windows.

**Status:** written from what is known: the AppImage was played on a PC running Ubuntu (first run, keyboard, an
Xbox-style pad, sound; `docs/milestones/n22.md`). Not yet tried on a real Deck; corrections welcome.

## Install (once, in Desktop Mode)
1. Hold the power button and choose **Switch to Desktop**.
2. Download `YoNoid-Native-x86_64.AppImage` with the browser (Firefox or Chrome from the Discover store).
3. Make a folder `YoNoid` in your home folder (Dolphin, the file manager: Home, right-click, Create New, Folder), so
   `/home/deck/YoNoid`.
4. Move the AppImage into it and copy your ROM there too (`Yo! Noid (USA).nes`, with or without its 16-byte header). A
   USB stick or the microSD card is the easiest way to bring the ROM over.
5. Right-click the AppImage, **Properties**, **Permissions**, tick **Is executable**, OK.
6. Double-click it once. The first-run screen finds the ROM, checks it, builds the game data into
   `~/.config/YoNoid/pack` (about 20 seconds, shown on screen) and starts at the title. Later runs need no ROM. If it
   says no ROM was found, it lists the folders it looks in (beside the AppImage, `~/YoNoid`, `~/.config/YoNoid`): put the
   ROM in one and press A or Enter.
7. Add it to Steam: open Steam (desktop), **Games**, **Add a Non-Steam Game to My Library**, **Browse**, pick the AppImage
   (set the file type filter to All Files if it is not listed), **Add Selected Programs**. You can rename the entry to
   "Yo! Noid Native" in its Properties.
8. Return to Gaming Mode (the desktop icon **Return to Gaming Mode**). The game is in the library under Non-Steam.

## Controls
The Deck's controls arrive as an ordinary pad (Steam Input's default gamepad layout).

| Deck | Game |
|---|---|
| D-pad or left stick | move |
| A (bottom) | jump |
| X (left) or B (right) | yo-yo |
| Menu (right of the screen, three lines) | Start |
| View (left of the screen, two squares) | Select |
| Y (top) | options menu: D-pad moves and changes, A chooses, B goes back, Y closes |
| L2 (hold) | rewind |

Quit is the last entry of the options menu's first page. The Steam button's **Exit game** works too. Settings are saved as
you change them, in `~/.config/YoNoid/options.txt` and `controls.txt`. The game buttons can be changed in the options menu
(Controls) or with Steam Input; Y always opens the menu.

## Screen
- The game starts in a window on the desktop and fills the screen in Gaming Mode; F11 with a keyboard switches fullscreen.
- The Deck LCD runs at 60 Hz: the game locks to it, one game step per refresh (the *display lock* option, on by default).
- The options menu's Picture page has the widescreen picture, the STYLE preset (ORIGINAL or MODERN), sprite colours and
  smooth art.

## Sound
Sound plays through the Deck's PipeWire (its PulseAudio layer), with no setup.

## Updating
Download the new AppImage and replace the old one (keep the same name, or point the Steam entry at the new file). The game
data in `~/.config/YoNoid/pack` is kept. Leave the ROM in `~/YoNoid`: if a later version needs the data built again, the
first-run screen finds it there and builds it.

## If something goes wrong
The game writes what happened in its last run to `~/.config/YoNoid/log.txt`.

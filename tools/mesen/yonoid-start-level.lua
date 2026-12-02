-- yonoid-start-level.lua  (Yo! Noid, USA)
-- Testing aid only (not part of the port): every new game starts on the level chosen below instead of level 1.
--
-- How it works (Verified: the method log-player.lua used to record the level 2-15 captures): when the title hands
-- over to a new game (game mode $0070 = 1), the script writes the level into the "level to begin on" byte $0329
-- before the game reads it. The game then shows that level's map screen and starts it normally. It works again after
-- a game over or a reset, as long as the script is running.
--
-- Usage:
--   1. Set START_LEVEL below (7 = the auto-scrolling level, 13 = the vertical level; 1-14 are levels, 15 is the ending).
--   2. In Mesen: Debug > Script Window, File > Open this file, then Run (or press F5 in the Script Window).
--   3. On the title screen press Start as usual.
-- Stop the script (or set START_LEVEL = nil) to play normally again.

local START_LEVEL = 7

local MEM = emu.memType.nesDebug   -- CPU address space, no read side effects
local MODE = 0x0070                -- game mode: 0 title, 1 new game, 2 level, ...
local LEVEL_TO_BEGIN = 0x0329      -- the level the new game starts on

local applied = false

local function onEndFrame()
  if START_LEVEL == nil then return end
  local mode = emu.read(MODE, MEM)
  if mode == 1 and not applied then
    emu.write(LEVEL_TO_BEGIN, START_LEVEL, MEM)
    applied = true
    emu.displayMessage("Yo! Noid", "Starting on level " .. START_LEVEL)
  elseif mode ~= 1 then
    applied = false   -- ready for the next new game
  end
end

emu.addEventCallback(onEndFrame, emu.eventType.endFrame)
if START_LEVEL ~= nil then
  emu.log("yonoid-start-level: new games start on level " .. START_LEVEL)
  emu.displayMessage("Yo! Noid", "Next new game starts on level " .. START_LEVEL)
end

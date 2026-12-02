-- log-movement.lua
-- Spike B (task 0.6): record, once per frame, everything needed to work out
-- how the player moves: controller input, the scroll the game sets, the
-- addresses we already suspect (player X/Y, walk timer), and two full RAM
-- areas so unknown variables (speed, sub-pixel position, jump state) can be
-- found afterwards by comparing columns.
--
-- Columns:
--   frame         frame number since the script started
--   buttons       controller 1 as 8 letters, '.' when not pressed: order
--                 A B s(elect) S(tart) U D L R
--   scroll_x, scroll_y, ctrl
--                 first two $2005 writes and the last $2000 write the game
--                 made during this frame (the scroll used for the next picture)
--   x, y          $0610 and $0620 (player X/Y according to Data Crystal)
--   walk          $00A2 (walk timer we found in task 0.3)
--   zp            all of $0000-$00FF as 512 hex characters
--   obj           all of $0600-$06FF as 512 hex characters
--
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output: <Mesen home>/LuaScriptData/log-movement/move-<date>-<time>.csv
-- (outside the repo on purpose: RAM logs are game-derived data).
-- Runs until you stop the script.

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end

local path = folder .. "/move-" .. os.date("%Y%m%d-%H%M%S") .. ".csv"
local file = assert(io.open(path, "w"))
file:write("frame,buttons,scroll_x,scroll_y,ctrl,x,y,walk,zp,obj\n")

local MEM = emu.memType.nesDebug   -- CPU address space, no read side effects
local BUTTONS = { "a", "b", "select", "start", "up", "down", "left", "right" }
local LETTERS = { "A", "B", "s", "S", "U", "D", "L", "R" }

local frame = 0
local scroll = {}
local ctrl = -1
local loggedKeys = false

local function onScrollWrite(addr, value)
  if #scroll < 2 then
    scroll[#scroll + 1] = value
  end
end

local function onCtrlWrite(addr, value)
  ctrl = value
end

local function buttonString()
  local input = emu.getInput(0)
  if not loggedKeys then
    -- One-time check that the button names match what this script expects.
    local names = {}
    for k, _ in pairs(input) do names[#names + 1] = tostring(k) end
    table.sort(names)
    emu.log("Controller fields: " .. table.concat(names, ", "))
    loggedKeys = true
  end
  local out = {}
  for i, name in ipairs(BUTTONS) do
    out[i] = input[name] and LETTERS[i] or "."
  end
  return table.concat(out)
end

local function hexBlock(base)
  local parts = {}
  for i = 0, 255 do
    parts[i + 1] = string.format("%02X", emu.read(base + i, MEM))
  end
  return table.concat(parts)
end

local function onEndFrame()
  file:write(string.format("%d,%s,%d,%d,%d,%d,%d,%d,%s,%s\n",
    frame,
    buttonString(),
    scroll[1] or -1, scroll[2] or -1, ctrl,
    emu.read(0x0610, MEM), emu.read(0x0620, MEM), emu.read(0x00A2, MEM),
    hexBlock(0x0000), hexBlock(0x0600)))
  scroll = {}
  frame = frame + 1
  if frame % 60 == 0 then
    file:flush()
  end
end

local function onScriptEnded()
  file:close()
  emu.log("Done: " .. frame .. " frames written to " .. path)
end

emu.addMemoryCallback(onScrollWrite, emu.callbackType.write, 0x2005, 0x2005)
emu.addMemoryCallback(onCtrlWrite, emu.callbackType.write, 0x2000, 0x2000)
emu.addEventCallback(onEndFrame, emu.eventType.endFrame)
emu.addEventCallback(onScriptEnded, emu.eventType.scriptEnded)

emu.log("Logging movement to " .. path .. " (stop the script to finish)")
emu.displayMessage("Movement log", "Recording")

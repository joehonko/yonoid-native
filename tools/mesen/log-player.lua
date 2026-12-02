-- log-player.lua
-- Milestone 4: like log-world.lua, but the end-of-frame state holds all 2 KB of RAM ($0000-$07FF), which includes
-- the sprite list the game builds at $0200-$02FF and the whole object table at $0600-$06FF. Used to check the
-- player's and the yo-yo's sprites, and for more replays (turning, ledges, yo-yo, getting hurt, pause).
--
-- Rows (one CSV, header below):
--   frame,kind,a,b
--     kind "w": CPU write to a PPU register: a = register address, b = value
--     kind "r": CPU read of $2007:           a = 0x2007,          b = value read
--     kind "s": end-of-frame state:          a = buttons held (8 letters, order
--               A B s S U D L R), b = hex of RAM $0000-$07FF (4096 hex characters)
--     kind "v": full state when the script starts and after every save-state load (M6): a = hex of RAM
--               $0000-$07FF, b = hex of both nametables ($2000-$27FF, vertical mirroring) and the 32 palette
--               bytes. It is written before the first "s" row of the new timeline, so replays can start there.
-- Sprite DMA transfers (reported by Mesen as $2004 writes) are skipped.
--
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output: <Mesen home>/LuaScriptData/log-player/player-<date>-<time>.csv
-- (outside the repo on purpose; logs of the game's behavior are not committed).
-- Runs until you stop the script. Stop it before you close Mesen.
--
-- Milestone 6: START_LEVEL picks the level a new game starts on (nil = normal game). When the title hands over to the
-- game (game mode $0070 = 1), the script writes the level into the "level to begin on" byte $0329 once, before the
-- game reads it. Only a recording convenience: the replay tests start from the captured RAM.
local START_LEVEL = 2

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end

local path = folder .. "/player-" .. os.date("%Y%m%d-%H%M%S") .. ".csv"
local file = assert(io.open(path, "w"))
file:write("frame,kind,a,b\n")

local MEM = emu.memType.nesDebug   -- CPU address space, no read side effects
local BUTTONS = { "a", "b", "select", "start", "up", "down", "left", "right" }
local LETTERS = { "A", "B", "s", "S", "U", "D", "L", "R" }

local frame = 0
local dmaBytesLeft = 0

local function onPpuWrite(addr, value)
  if addr == 0x2004 and dmaBytesLeft > 0 then
    dmaBytesLeft = dmaBytesLeft - 1
    return
  end
  if addr == 0x2000 or addr == 0x2005 or addr == 0x2006 or addr == 0x2007 then
    file:write(string.format("%d,w,0x%04X,0x%02X\n", frame, addr, value))
  end
end

local function onDmaWrite(addr, value)
  dmaBytesLeft = 256
end

local function onVramRead(addr, value)
  file:write(string.format("%d,r,0x2007,0x%02X\n", frame, value))
end

local function buttonString()
  local input = emu.getInput(0)
  local out = {}
  for i, name in ipairs(BUTTONS) do
    out[i] = input[name] and LETTERS[i] or "."
  end
  return table.concat(out)
end

local function hexRam()
  local parts = {}
  for i = 0, 0x7FF do
    parts[i + 1] = string.format("%02X", emu.read(i, MEM))
  end
  return table.concat(parts)
end

local levelSet = false

local function onEndFrame()
  if START_LEVEL ~= nil and not levelSet and emu.read(0x70, MEM) == 1 then
    emu.write(0x0329, START_LEVEL, MEM)
    levelSet = true
    emu.displayMessage("Player log", "Starting on level " .. START_LEVEL)
  end
  file:write(string.format("%d,s,%s,%s\n", frame, buttonString(), hexRam()))
  frame = frame + 1
  if frame % 60 == 0 then
    file:flush()
  end
end

local function onScriptEnded()
  file:close()
  emu.log("Done: " .. frame .. " frames written to " .. path)
end

emu.addMemoryCallback(onPpuWrite, emu.callbackType.write, 0x2000, 0x2007)
emu.addMemoryCallback(onDmaWrite, emu.callbackType.write, 0x4014, 0x4014)
emu.addMemoryCallback(onVramRead, emu.callbackType.read, 0x2007, 0x2007)
local PPU = emu.memType.nesPpuMemory

local function hexPpu(from, to)
  local parts = {}
  for a = from, to do
    parts[#parts + 1] = string.format("%02X", emu.read(a, PPU))
  end
  return table.concat(parts)
end

-- The whole state, so that a replay can start here (script start, save-state loads).
local function writeFullState()
  file:write(string.format("%d,v,%s,%s\n", frame, hexRam(), hexPpu(0x2000, 0x27FF) .. hexPpu(0x3F00, 0x3F1F)))
end

local function onStateLoaded()
  writeFullState()
  emu.displayMessage("Player log", "Save state loaded: recording goes on")
end

writeFullState()
emu.addEventCallback(onEndFrame, emu.eventType.endFrame)
emu.addEventCallback(onStateLoaded, emu.eventType.stateLoaded)
emu.addEventCallback(onScriptEnded, emu.eventType.scriptEnded)

emu.log("Logging player activity to " .. path .. " (stop the script to finish)")
emu.displayMessage("Player log", "Recording")

-- log-world.lua
-- Milestone 3: one capture that serves two questions.
--   * Column streaming: when and where the game writes new level columns, and
--     the scroll values it uses (PPU register writes $2000, $2005-$2007).
--   * Collision: which nametable positions the game reads back each frame
--     ($2007 reads, with the address set via $2006) next to the player state.
--
-- Rows (one CSV, header below):
--   frame,kind,a,b
--     kind "w": CPU write to a PPU register: a = register address, b = value
--     kind "r": CPU read of $2007:           a = 0x2007,          b = value read
--     kind "s": end-of-frame state:          a = buttons held (8 letters, order
--               A B s S U D L R), b = hex of RAM $0000-$00FF then $0600-$06FF
--               (1024 hex characters)
-- Sprite DMA transfers (reported by Mesen as $2004 writes) are skipped.
-- The VRAM address of each $2007 access is rebuilt offline from the $2006
-- writes and the increment bit of $2000.
--
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output: <Mesen home>/LuaScriptData/log-world/world-<date>-<time>.csv
-- (outside the repo on purpose; logs of the game's behavior are not committed).
-- Runs until you stop the script. Stop it before you close Mesen.

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end

local path = folder .. "/world-" .. os.date("%Y%m%d-%H%M%S") .. ".csv"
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

local function hexBlock(base)
  local parts = {}
  for i = 0, 255 do
    parts[i + 1] = string.format("%02X", emu.read(base + i, MEM))
  end
  return table.concat(parts)
end

local function onEndFrame()
  file:write(string.format("%d,s,%s,%s%s\n", frame, buttonString(), hexBlock(0x0000), hexBlock(0x0600)))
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
emu.addEventCallback(onEndFrame, emu.eventType.endFrame)
emu.addEventCallback(onScriptEnded, emu.eventType.scriptEnded)

emu.log("Logging world activity to " .. path .. " (stop the script to finish)")
emu.displayMessage("World log", "Recording")

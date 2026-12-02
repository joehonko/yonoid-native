-- log-sound.lua
-- Milestone 9: ground truth for the sound engine. Per frame it logs, in order:
--   * every sound request the game makes (the id in the A register when the engine's request routine is entered),
--   * every call of the engine's per-frame update,
--   * every write to the sound registers $4000-$4017,
--   * at the end of the frame the engine's memory: zero page $0000-$00FF and $0100-$017F.
-- A replay feeds the same requests and updates to our port and compares the register writes and the memory.
--
-- Rows (one CSV, header below):
--   frame,kind,a,b
--     kind "q": a sound request:      a = request id,            b = the two return addresses on top of the stack (8 hex digits: who asked)
--     kind "u": engine update called: a = 0,                     b = 0
--     kind "w": APU register write:   a = register address,      b = value
--     kind "s": end-of-frame state:   a = hex of $0000-$00FF,    b = hex of $0100-$017F
--     kind "v": same as "s", written when the script starts and after every save-state load.
--
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output: <Mesen home>/LuaScriptData/log-sound/sound-<date>-<time>.csv (outside the repo on purpose).
-- Runs until you stop the script. Stop it before you close Mesen.
--
-- The engine lives in PRG bank 6, switched in at $8000-$BFFF. Each bank holds its own number at $8004, so a request
-- or update only counts when that byte reads 6.
local REQUEST_ENTRY = 0xB1BF
local UPDATE_ENTRY = 0xB264

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end

local path = folder .. "/sound-" .. os.date("%Y%m%d-%H%M%S") .. ".csv"
local file = assert(io.open(path, "w"))
file:write("frame,kind,a,b\n")

local MEM = emu.memType.nesDebug   -- CPU address space, no read side effects
local frame = 0

local function bank6() return emu.read(0x8004, MEM) == 6 end

local function onRequest(addr, value)
  if not bank6() then return end
  local st = emu.getState()
  local sp = st["cpu.sp"]
  -- The return addresses of the calls that led here (a call pushes the address of its last byte).
  local function ret(offset)
    local lo = emu.read(0x100 + ((sp + offset) & 0xFF), MEM)
    local hi = emu.read(0x100 + ((sp + offset + 1) & 0xFF), MEM)
    return (hi * 256 + lo + 1) & 0xFFFF
  end
  file:write(string.format("%d,q,%d,%04X%04X\n", frame, st["cpu.a"], ret(1), ret(3)))
end

local function onUpdate(addr, value)
  if not bank6() then return end
  file:write(string.format("%d,u,0,0\n", frame))
end

local function onApuWrite(addr, value)
  file:write(string.format("%d,w,0x%04X,0x%02X\n", frame, addr, value))
end

local function hexRange(from, to)
  local parts = {}
  for i = from, to do
    parts[#parts + 1] = string.format("%02X", emu.read(i, MEM))
  end
  return table.concat(parts)
end

local function writeState(kind)
  file:write(string.format("%d,%s,%s,%s\n", frame, kind, hexRange(0x00, 0xFF), hexRange(0x0100, 0x017F)))
end

local function onEndFrame()
  writeState("s")
  frame = frame + 1
  if frame % 60 == 0 then file:flush() end
end

local function onStateLoaded()
  writeState("v")
  emu.displayMessage("Sound log", "Save state loaded: recording goes on")
end

local function onScriptEnded()
  file:close()
  emu.log("Done: " .. frame .. " frames written to " .. path)
end

emu.addMemoryCallback(onRequest, emu.callbackType.exec, REQUEST_ENTRY, REQUEST_ENTRY)
emu.addMemoryCallback(onUpdate, emu.callbackType.exec, UPDATE_ENTRY, UPDATE_ENTRY)
emu.addMemoryCallback(onApuWrite, emu.callbackType.write, 0x4000, 0x4013)
emu.addMemoryCallback(onApuWrite, emu.callbackType.write, 0x4015, 0x4015)
emu.addMemoryCallback(onApuWrite, emu.callbackType.write, 0x4017, 0x4017)

writeState("v")
emu.addEventCallback(onEndFrame, emu.eventType.endFrame)
emu.addEventCallback(onStateLoaded, emu.eventType.stateLoaded)
emu.addEventCallback(onScriptEnded, emu.eventType.scriptEnded)

emu.log("Logging sound activity to " .. path .. " (stop the script to finish)")
emu.displayMessage("Sound log", "Recording")

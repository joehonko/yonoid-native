-- log-apu.lua
-- Task 0.9 (audio quick look): record every write the game makes to the
-- sound registers, so we can see which APU channels the music and sound
-- effects use and how often the sound engine updates them.
--
-- Registers: $4000-$4003 pulse 1, $4004-$4007 pulse 2, $4008-$400B triangle,
--            $400C-$400F noise, $4010-$4013 DMC (samples), $4015 channel
--            enable, $4017 frame counter.
-- Columns: frame, addr, value
--
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output: <Mesen home>/LuaScriptData/log-apu/apu-<date>-<time>.csv
-- (outside the repo on purpose). Stops by itself after FRAMES_TO_LOG frames.

local FRAMES_TO_LOG = 1200   -- about 20 seconds

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end

local path = folder .. "/apu-" .. os.date("%Y%m%d-%H%M%S") .. ".csv"
local file = assert(io.open(path, "w"))
file:write("frame,addr,value\n")

local frame = 0
local done = false
local refs = {}

local function onWrite(addr, value)
  if done then return end
  file:write(string.format("%d,0x%04X,0x%02X\n", frame, addr, value))
end

local function stop()
  if done then return end
  done = true
  for _, r in ipairs(refs) do
    emu.removeMemoryCallback(r.ref, emu.callbackType.write, r.from, r.to)
  end
  file:close()
  emu.log("Done: " .. frame .. " frames written to " .. path)
  emu.displayMessage("APU log", "Done")
end

local function onEndFrame()
  if done then return end
  frame = frame + 1
  if frame % 60 == 0 then file:flush() end
  if frame >= FRAMES_TO_LOG then stop() end
end

local function add(from, to)
  refs[#refs + 1] = { ref = emu.addMemoryCallback(onWrite, emu.callbackType.write, from, to), from = from, to = to }
end

add(0x4000, 0x4013)
add(0x4015, 0x4015)
add(0x4017, 0x4017)
emu.addEventCallback(onEndFrame, emu.eventType.endFrame)
emu.addEventCallback(stop, emu.eventType.scriptEnded)

emu.log("Logging APU writes for " .. FRAMES_TO_LOG .. " frames to " .. path)
emu.displayMessage("APU log", "Recording " .. FRAMES_TO_LOG .. " frames")

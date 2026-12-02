-- capture-ram-byte.lua
-- Task 0.3: prove the capture pipeline. Once per frame, write the frame number
-- and the value of one RAM byte to a CSV file.
--
-- Requirements (Mesen 2, Script Window):
--   Script > Settings: tick "Allow access to I/O and OS functions".
--   Without it, io.open is unavailable and the script stops with an error.
--
-- Output: <Mesen home>/LuaScriptData/capture-ram-byte/capture.csv
-- This is outside the repo on purpose: RAM logs are game-derived data and
-- must never be committed.

-- The byte to watch, as an offset into the console's 2 KB of system RAM
-- (0x0000-0x07FF). 0x0000 is a placeholder with no known meaning; replace it
-- with a byte you saw changing in the Memory Viewer.
local WATCH_ADDR = 0x00A2

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in Script > Settings.")
  return
end

local path = folder .. "/capture.csv"
local file = assert(io.open(path, "w"))
file:write("frame,addr,value\n")

local frame = 0

local function onEndFrame()
  frame = frame + 1
  local value = emu.read(WATCH_ADDR, emu.memType.nesInternalRam)
  file:write(string.format("%d,0x%04X,%d\n", frame, WATCH_ADDR, value))
  -- Flush once a second so the file is readable while the script runs.
  if frame % 60 == 0 then
    file:flush()
  end
end

local function onScriptEnded()
  file:close()
end

emu.addEventCallback(onEndFrame, emu.eventType.endFrame)
emu.addEventCallback(onScriptEnded, emu.eventType.scriptEnded)

emu.log("Capturing RAM byte " .. string.format("0x%04X", WATCH_ADDR) .. " to " .. path)
emu.displayMessage("Capture", "Logging to capture.csv")

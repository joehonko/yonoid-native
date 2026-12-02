-- log-oam.lua
-- Task 0.5, last item: does the game ever put more than 8 sprites on one
-- scanline, and does it rotate sprite order to make them flicker instead of
-- vanishing? Once per frame, after the picture is drawn and before the next
-- sprite DMA, this writes the full sprite memory (OAM: 64 sprites x 4 bytes)
-- plus a quick per-frame summary.
--
-- Columns: frame, max_on_line, lines_over_8, oam
--   max_on_line   most sprites on any visible line (0-239)
--   lines_over_8  how many lines had more than 8 sprites
--   oam           all 256 OAM bytes as 512 hex characters
-- Sprites are 8x16 in this game (PPUCTRL bit 5 set), so each covers 16 lines.
--
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output: <Mesen home>/LuaScriptData/log-oam/oam-<date>-<time>.csv
-- (outside the repo on purpose). Stops by itself after FRAMES_TO_LOG frames.

local FRAMES_TO_LOG = 1800   -- about 30 seconds
local SPRITE_HEIGHT = 16

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end

local path = folder .. "/oam-" .. os.date("%Y%m%d-%H%M%S") .. ".csv"
local file = assert(io.open(path, "w"))
file:write("frame,max_on_line,lines_over_8,oam\n")

local OAM = emu.memType.nesSpriteRam
local frame = 0
local worstFrameMax = 0
local framesOver = 0

local function onEndFrame()
  local counts = {}
  local hex = {}
  for i = 0, 63 do
    local y = emu.read(i * 4, OAM)
    for b = 0, 3 do
      hex[#hex + 1] = string.format("%02X", emu.read(i * 4 + b, OAM))
    end
    -- A sprite with OAM Y = y is drawn on lines y+1 .. y+16. Y >= 239 hides it.
    if y < 239 then
      for line = y + 1, math.min(y + SPRITE_HEIGHT, 239) do
        counts[line] = (counts[line] or 0) + 1
      end
    end
  end
  local maxOnLine, over = 0, 0
  for _, c in pairs(counts) do
    if c > maxOnLine then maxOnLine = c end
    if c > 8 then over = over + 1 end
  end
  if maxOnLine > worstFrameMax then worstFrameMax = maxOnLine end
  if over > 0 then framesOver = framesOver + 1 end

  file:write(string.format("%d,%d,%d,%s\n", frame, maxOnLine, over, table.concat(hex)))
  frame = frame + 1
  if frame % 60 == 0 then file:flush() end
  if frame >= FRAMES_TO_LOG then
    file:close()
    emu.log(string.format("Done: %d frames. Most sprites on one line: %d. Frames with a line over 8: %d. File: %s",
      frame, worstFrameMax, framesOver, path))
    emu.displayMessage("OAM log", "Done")
    emu.removeEventCallback(callbackRef, emu.eventType.endFrame)
  end
end

callbackRef = emu.addEventCallback(onEndFrame, emu.eventType.endFrame)
emu.log("Logging sprite memory for " .. FRAMES_TO_LOG .. " frames to " .. path)
emu.displayMessage("OAM log", "Recording")

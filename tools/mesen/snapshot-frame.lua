-- snapshot-frame.lua
-- Milestone 2: save everything the picture hardware holds for ONE frame, plus a
-- screenshot of that same frame, so our own renderer can be checked against
-- Mesen. Run it while the game stands still on a level 1 screen where the water
-- strip and the status bar are visible. It watches the game for WARMUP_FRAMES
-- frames (to log the register writes of one full frame), then writes the files
-- and stops by itself.
--
-- Files, in <Mesen home>/LuaScriptData/snapshot-frame/ (outside the repo on purpose,
-- they are derived from the ROM):
--   snap-<stamp>.txt    one "key value" line per item:
--                         nametable   4096 hex chars, PPU $2000-$2FFF (as the PPU sees it)
--                         palette     32 hex chars, PPU $3F00-$3F1F
--                         oam         512 hex chars (64 sprites x 4 bytes)
--                         writes      one line per PPU/mapper register write in the last frame:
--                                     "w scanline cycle addr value"
--                         state       every value Mesen's emu.getState() reports (key=value)
--   snap-<stamp>.png    Mesen's screenshot of the same frame
--
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".

local WARMUP_FRAMES = 120

-- Optional (M6): keep watching after the warm-up until a frame whose vertical scroll (the second scroll write during
-- vblank) is at least this value, e.g. 0xF0 to catch the earthquake magic's "negative" scroll. nil = no condition.
local MIN_SCROLL_Y = nil

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end

local stamp = os.date("%Y%m%d-%H%M%S")
local base = folder .. "/snap-" .. stamp

local frame = 0
local shotPending = false  -- the state is saved; the screenshot follows at the next end of frame
local writes = {}          -- register writes of the frame being played
local lastWrites = {}      -- register writes of the previous complete frame
local callbacks = {}
local scrollWrites = 0     -- $2005 writes during this vblank (the second one is the vertical scroll)
local frameScrollY = -1    -- the vertical scroll written in the vblank before the frame being played

local function position()
  local st = emu.getState()
  return st["ppu.scanline"] or -999, st["ppu.cycle"] or -1
end

local function onWrite(addr, value)
  local line, cycle = position()
  writes[#writes + 1] = string.format("w %d %d 0x%04X 0x%02X", line, cycle, addr, value)
  if addr == 0x2005 and line >= 241 then
    scrollWrites = scrollWrites + 1
    if scrollWrites == 2 then frameScrollY = value end
  end
end

local function hexRange(from, to, memType)
  local t = {}
  for a = from, to do t[#t + 1] = string.format("%02X", emu.read(a, memType)) end
  return table.concat(t)
end

local function writeState()
  local f = assert(io.open(base .. ".txt", "w"))
  f:write("nametable " .. hexRange(0x2000, 0x2FFF, emu.memType.nesPpuMemory) .. "\n")
  f:write("palette " .. hexRange(0x3F00, 0x3F1F, emu.memType.nesPpuMemory) .. "\n")
  f:write("oam " .. hexRange(0, 255, emu.memType.nesSpriteRam) .. "\n")
  for _, w in ipairs(lastWrites) do f:write(w .. "\n") end
  local st = emu.getState()
  local keys = {}
  for k in pairs(st) do keys[#keys + 1] = k end
  table.sort(keys)
  for _, k in ipairs(keys) do f:write("state " .. k .. "=" .. tostring(st[k]) .. "\n") end
  f:close()
end

-- Mesen's screenshot at the end of a frame is still the frame before (found in M6 with the earthquake magic, where
-- the scroll changes every frame); the picture that belongs to the saved state is taken one frame later.
local function writeScreenshot()
  local png = emu.takeScreenshot()
  if png then
    local p = assert(io.open(base .. ".png", "wb"))
    p:write(png)
    p:close()
  end
  emu.log("Snapshot written: " .. base .. ".txt / .png")
  emu.displayMessage("Snapshot", "Done")
end

local function stop()
  for _, c in ipairs(callbacks) do
    emu.removeMemoryCallback(c.ref, emu.callbackType.write, c.from, c.to)
  end
  callbacks = {}
end

local function onEndFrame()
  frame = frame + 1
  scrollWrites = 0
  local waiting = MIN_SCROLL_Y ~= nil and frame >= WARMUP_FRAMES and frameScrollY < MIN_SCROLL_Y
  if frame < WARMUP_FRAMES or (waiting and not shotPending) then
    lastWrites, writes = writes, {}
    return
  end
  if shotPending then
    writeScreenshot()
    emu.removeEventCallback(endFrameRef, emu.eventType.endFrame)
    return
  end
  -- This frame's writes are complete: they belong to the picture just drawn (its screenshot follows next frame).
  lastWrites = writes
  shotPending = true
  writeState()
  stop()
end

local function add(from, to)
  local ref = emu.addMemoryCallback(onWrite, emu.callbackType.write, from, to)
  callbacks[#callbacks + 1] = { ref = ref, from = from, to = to }
end

add(0x2000, 0x2007)   -- PPU registers (control, mask, scroll, address, data)
add(0x8000, 0xFFFF)   -- mapper (MMC1: CHR banks, mirroring)

endFrameRef = emu.addEventCallback(onEndFrame, emu.eventType.endFrame)
emu.log("Watching " .. WARMUP_FRAMES .. " frames, then saving a snapshot. Keep the game still.")
emu.displayMessage("Snapshot", "Keep the game still")

-- log-ppu-writes.lua
-- Spike A (task 0.5): record when, inside each frame, the game talks to the
-- PPU and to the mapper, so we can see how one gameplay frame is assembled.
--
-- Logs, for FRAMES_TO_LOG frames:
--   * every CPU write to the PPU registers $2000-$2007
--   * every CPU write to the mapper ($8000-$FFFF; MMC1 takes one bit per write)
--   * writes to $4014 (sprite DMA)
--   * reads of $2007 (games sometimes read tiles back from VRAM)
--   * reads of $2002 (PPUSTATUS), collapsed into runs: a game waiting for
--     sprite-0 hit or sprite overflow reads $2002 thousands of times in a tight
--     loop, so one row is written per run of reads that returned the same
--     top 3 bits (bit 7 vblank, bit 6 sprite-0 hit, bit 5 sprite overflow).
--     For these rows: scanline/cycle = where the run started, addr = 0x2002,
--     value = the top bits, kind = "status_run:<count>".
--
-- Version 3: faster. v2 asked Mesen for the PPU position on every $2002 read
-- (about 1,700 per frame), which slowed the game to roughly 1 frame per
-- second. v3 asks only when a new run starts, so a run row records where it
-- started and how many reads it had (no end line). It also skips the 256
-- $2004 writes Mesen reports for each sprite DMA ($4014), which are the DMA
-- itself, not separate CPU writes.
--
-- Each row: frame, scanline, cycle, kind, addr, value
--   scanline 0-239 = visible picture, 240 = idle line, 241-260 = vblank,
--   -1 or 261 = pre-render line (Mesen's numbering).
--
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output: <Mesen home>/LuaScriptData/log-ppu-writes/ppu-<date>-<time>.csv
-- (outside the repo on purpose; logs of the game's behavior are not committed).
--
-- Usage: get into a level, start walking so the screen scrolls, then run the
-- script. It stops logging by itself after FRAMES_TO_LOG frames.

local FRAMES_TO_LOG = 120   -- about 2 seconds

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end

local path = folder .. "/ppu-" .. os.date("%Y%m%d-%H%M%S") .. ".csv"
local file = assert(io.open(path, "w"))
file:write("frame,scanline,cycle,kind,addr,value\n")

local frame = 0
local done = false
local callbacks = {}

local function position()
  local st = emu.getState()
  return st["ppu.scanline"] or -999, st["ppu.cycle"] or -1
end

local function row(kind, addr, value)
  local line, cycle = position()
  file:write(string.format("%d,%d,%d,%s,0x%04X,0x%02X\n", frame, line, cycle, kind, addr, value))
end

-- After a $4014 write, Mesen reports the DMA's 256 transfers as $2004 writes.
local dmaBytesLeft = 0

local function onPpuWrite(addr, value)
  if done then return end
  if addr == 0x2004 and dmaBytesLeft > 0 then
    dmaBytesLeft = dmaBytesLeft - 1
    return
  end
  row("ppu_w", addr, value)
end

local function onMapperWrite(addr, value)
  if done then return end
  row("mapper_w", addr, value)
end

local function onDmaWrite(addr, value)
  if done then return end
  row("oamdma_w", addr, value)
  dmaBytesLeft = 256
end

local function onVramRead(addr, value)
  if done then return end
  row("vram_r", addr, value)
end

-- Current run of $2002 reads
local run = nil

local function flushRun()
  if run then
    file:write(string.format("%d,%d,%d,status_run:%d,0x2002,0x%02X\n",
      run.frame, run.line, run.cycle, run.count, run.bits))
    run = nil
  end
end

local function onStatusRead(addr, value)
  if done then return end
  local bits = value & 0xE0
  if run and run.bits == bits then
    run.count = run.count + 1
  else
    flushRun()
    local line, cycle = position()
    run = { frame = frame, line = line, cycle = cycle, count = 1, bits = bits }
  end
end

local function stop()
  if done then return end
  flushRun()
  done = true
  for _, c in ipairs(callbacks) do
    emu.removeMemoryCallback(c.ref, c.kind, c.from, c.to)
  end
  file:close()
  emu.log("Done: " .. frame .. " frames written to " .. path)
  emu.displayMessage("PPU log", "Done")
end

local function onEndFrame()
  if done then return end
  flushRun()
  frame = frame + 1
  if frame >= FRAMES_TO_LOG then
    stop()
  end
end

local function add(fn, kind, from, to)
  local ref = emu.addMemoryCallback(fn, kind, from, to)
  table.insert(callbacks, { ref = ref, kind = kind, from = from, to = to })
end

add(onPpuWrite, emu.callbackType.write, 0x2000, 0x2007)
add(onMapperWrite, emu.callbackType.write, 0x8000, 0xFFFF)
add(onStatusRead, emu.callbackType.read, 0x2002, 0x2002)
add(onVramRead, emu.callbackType.read, 0x2007, 0x2007)
add(onDmaWrite, emu.callbackType.write, 0x4014, 0x4014)
emu.addEventCallback(onEndFrame, emu.eventType.endFrame)
emu.addEventCallback(stop, emu.eventType.scriptEnded)

emu.log("Logging PPU and mapper activity for " .. FRAMES_TO_LOG .. " frames to " .. path)
emu.displayMessage("PPU log", "Recording " .. FRAMES_TO_LOG .. " frames")

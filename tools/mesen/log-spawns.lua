-- log-spawns.lua
-- Spike C (task 0.7): find out where enemies and items are placed in a level.
-- Every time the game writes an object type into the slot table
-- ($06B0-$06BF), record which slot, which type, the CPU's Y register (the
-- entry number the object setup routine reads its tables with) and the
-- camera scroll. At the end of that frame, also record where the new object
-- ended up on screen ($0610+slot, $0620+slot). Comparing entry numbers with
-- level positions lets us find the placement tables in the ROM.
--
-- Columns: frame, slot, type, entry_y, pc, scroll_x, scroll_y, obj_x, obj_y
--   scroll_x includes the nametable bit (0-511), like the movement log.
--   obj_x/obj_y are screen positions at the end of the frame.
--
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output: <Mesen home>/LuaScriptData/log-spawns/spawns-<date>-<time>.csv
-- (outside the repo on purpose). Runs until you stop the script.

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end

local path = folder .. "/spawns-" .. os.date("%Y%m%d-%H%M%S") .. ".csv"
local file = assert(io.open(path, "w"))
file:write("frame,slot,type,entry_y,pc,scroll_x,scroll_y,obj_x,obj_y\n")

local MEM = emu.memType.nesDebug
local frame = 0
local scrollX, scrollY, lastCtrl, nt = 0, 0, 0, 0
local scrollWrites = 0
local pending = {}
local loggedKeys = false

local function cpuValue(st, key)
  local v = st[key]
  if v == nil then return -1 end
  return v
end

local function onTypeWrite(addr, value)
  local st = emu.getState()
  if not loggedKeys then
    local names = {}
    for k, _ in pairs(st) do
      if string.sub(k, 1, 4) == "cpu." then names[#names + 1] = k end
    end
    table.sort(names)
    emu.log("CPU state fields: " .. table.concat(names, ", "))
    loggedKeys = true
  end
  pending[#pending + 1] = {
    slot = addr - 0x06B0,
    type = value,
    y = cpuValue(st, "cpu.y"),
    pc = cpuValue(st, "cpu.pc"),
  }
end

-- Track the scroll the game sets in vblank (first two $2005 writes per frame)
local function onScrollWrite(addr, value)
  scrollWrites = scrollWrites + 1
  if scrollWrites == 1 then
    scrollX = value + 256 * (lastCtrl & 1)
  elseif scrollWrites == 2 then
    scrollY = value
  end
end

local function onCtrlWrite(addr, value)
  if scrollWrites == 0 then lastCtrl = value end
end

local function onEndFrame()
  for _, p in ipairs(pending) do
    file:write(string.format("%d,%d,0x%02X,%d,0x%04X,%d,%d,%d,%d\n",
      frame, p.slot, p.type, p.y, p.pc, scrollX, scrollY,
      emu.read(0x0610 + p.slot, MEM), emu.read(0x0620 + p.slot, MEM)))
  end
  if #pending > 0 then file:flush() end
  pending = {}
  scrollWrites = 0
  frame = frame + 1
end

local function onScriptEnded()
  file:close()
  emu.log("Done: " .. frame .. " frames, written to " .. path)
end

emu.addMemoryCallback(onTypeWrite, emu.callbackType.write, 0x06B0, 0x06BF)
emu.addMemoryCallback(onScrollWrite, emu.callbackType.write, 0x2005, 0x2005)
emu.addMemoryCallback(onCtrlWrite, emu.callbackType.write, 0x2000, 0x2000)
emu.addEventCallback(onEndFrame, emu.eventType.endFrame)
emu.addEventCallback(onScriptEnded, emu.eventType.scriptEnded)

emu.log("Logging object spawns to " .. path .. " (stop the script to finish)")
emu.displayMessage("Spawn log", "Recording")

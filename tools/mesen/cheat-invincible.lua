-- cheat-invincible.lua
-- Testing aid only (not part of the port): keeps the "invulnerable" RAM byte
-- topped up so a capture session is not cut short by dying.
--
-- Status: HYPOTHESIS. Third-party RAM notes (GameHacking.org) say $00A8 relates
-- to invulnerability (the cheat holds it at $3F). Not verified by us. If you
-- still take damage with this running, stop it and use save states instead.
--
-- Does not touch the nametable or scroll, so it does not disturb the
-- column-streaming or tile-readback parts of a log-world capture.
--
-- Usage: load it in the Script Window next to log-world.lua.

local MEM = emu.memType.nesDebug

local function onEndFrame()
  emu.write(0x00A8, 0x3F, MEM)
end

emu.addEventCallback(onEndFrame, emu.eventType.endFrame)
emu.log("cheat-invincible: holding $00A8 at $3F (hypothesis, unverified)")
emu.displayMessage("Cheat", "Invincibility byte held")

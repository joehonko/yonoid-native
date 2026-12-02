# 0013: Publication as a code-only repository

**Status:** Accepted 2026-12-01 (N15, user decision). Replaces point 2 of decision 0001 ("Personal use only. Not
published or distributed"); the rest of 0001 stands.

## Context
Decision 0001 made this project personal and relaxed the classic port's rule that nothing derived from the ROM goes into
the repository. In practice the repository never held ROM data: the packs are generated and git-ignored, the converter
reads the ROM on the player's machine, and the game runs from packs only (decision 0007). The user now wants to publish
the code, following the method of another native port (its publication kit, M10 and M17).

## Decision
- **Code-only public repository `yonoid-native`**, made by `tools/public/export-public.ps1` from this repository:
  whitelisted tracked files, a scrub of local paths and names, one commit with a clean history and a neutral author.
  Nothing from `packs/generated/`, `Mesen/` (ROM, captures, emulator), `art/`, ROMs, saves or pictures goes in; the
  original-art samples in `packs/samples/` do.
- **This repository stays private** and is the only source of exports. It keeps the full history, `CLAUDE.md`, the frozen
  classic snapshot (`docs/classic/`) and the private planning notes (the AI image tool art test, N12). Each release is a new
  export.
- **The pack is never shipped.** On first run the game finds the player's own *Yo! Noid (USA)* ROM, checks it by SHA-1
  (with or without the 16-byte header; other versions are refused), builds the pack into the user folder and plays from
  it. A failed build leaves nothing behind.
- **Platforms:** Windows (zip) and Linux (AppImage, also for the Steam Deck), built by a release workflow on a tag.
- **Public docs:** the README, licence, notices, guides, the roadmap, decisions, milestone docs and `docs/rom-notes.md`,
  scrubbed. They describe the original in prose with addresses; no disassembly and no tables copied from the ROM.
  `docs/classic/` and the art-test notes stay private.
- **Licence:** MIT for this project's code (2026-11-22). It covers no part of the game. Notices in
  `THIRD-PARTY-NOTICES.md`.
- **Title screen and names:** all pictures, including the title screen, are drawn from the player's own ROM; none is in
  the repository.
- **Open trademark question.** *Yo! Noid* is Capcom's game; the Noid character is a trademark of Domino's Pizza. No
  clearance is sought. The README says this is an unofficial fan project. A takedown request would be honoured by
  renaming the project or removing the repository.
- **Made with AI,** stated in the README.
- **The user's call each time:** creating the public repository, pushing to it, tagging a release.

## Consequences
- Public tests skip without a pack, ROM or captures; none fail (checked by a strip test).
- The classic port stays unpublished; nothing here depends on it.
- Gameplay is unchanged; nothing in the game logic depends on publication.

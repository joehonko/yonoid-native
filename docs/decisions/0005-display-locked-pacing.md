# 0005: Display-locked pacing

**Status:** Accepted (2026-10-11, user decision in the N5 plan; on by default confirmed after the user's look). Amends the pacing note of classic decision 0002.

## Context
The logic steps at the NES rate, about 60.0988 Hz, from a free-running clock; the picture is shown at the screen's
refresh rate with vsync. On a 60 Hz screen the logic is 0.16% faster than the screen, so about every 10 seconds one
logic frame is never shown (a small hitch while scrolling). On a 144 Hz screen each logic frame is shown for 2 or 3
refreshes. Blending between frames stays ruled out (classic decision 0002).

## Decision
1. Option **display lock** (`displaylock`, on by default): when vsync is on and the measured refresh rate is within
   0.5% of 60 Hz or 120 Hz, the logic steps exactly once per refresh (or every second refresh) instead of following its
   own clock. Every logic frame is then shown for the same time.
2. Otherwise (off, vsync off, other refresh rates such as 144 Hz, or right after a stall) the free-running clock at
   60.0988 Hz is used as before.
3. The sound follows the actual step rate: each step renders 44100 / step rate samples (735 instead of 733.8 at 60 Hz). The synth's pitch is set per sample, so the pitch stays exact and the music keeps time with the game; a queue running low or high nudges the batch size by 0.5%.

## Consequences
- When locked to a 60.00 Hz screen the game runs 0.16% slower than an NES (one second in about ten minutes). The logic
  itself, and every replay, is unchanged: only real time per step changes. Recorded in the roadmap's gameplay changes.
- On a 144 Hz screen, setting the screen to 120 Hz gives the locked, even cadence.

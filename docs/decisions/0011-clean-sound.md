# 0011: Clean sound in stereo, beside the original sound

**Status:** Accepted (2026-10-31, user choice from the N10c listening sample: version C, clean stereo).

## Context
N10c draws the same songs and effects more cleanly (user choice 2026-10-31). The sample (`-- --sound-sample`, N10c
step 2) played eight pieces in four versions: A the original (the hardware model with the console's TV-like filters,
mono), B clean mono, C clean stereo, D clean stereo with a light reverb. The user picked C.

## Decision
1. **Option `sound=original|clean`** (`options.txt`, menu Sound page, `--sound clean`). **Original stays the
   default** and sounds exactly as before (pinned by `CleanSoundTests.Hardware_sound_is_unchanged`).
2. **Clean = version C:** the hardware model (`Apu`) runs as always, and `CleanMixer` draws its voices with
   band-limited steps (no aliasing on high notes), a linear mix with one gain per voice, a 20 Hz high-pass instead of
   the console's 90 + 440 Hz pair (more bass), no extra low-pass, **no reverb**, in stereo: pulse 1 at -0.5 (a little
   left), pulse 2 at +0.5 (a little right), triangle, noise and sample level centred, equal-power pan. Effects that
   borrow pulse 1 lean a little left; the user heard that in the sample and kept it.
3. **Loudness:** volume 1 as in the sample: +0.2 to +0.8 dB against the original on most songs, +3.7 dB on the
   bass-heavy level 9 song (the bass the console's filters cut). The menu volume applies to both.
4. **Output is stereo always:** the window's sound stream is stereo; Original sends its mono samples to both sides.
5. **Sound only:** no change to the game, its logic, replays, save files or content. The mixer belongs to the window,
   not to the running game, so save states and rewind do not copy it; switching the option, loading a state and the
   end of rewind fade in over 50 ms as a loaded state already did.

## Consequences
- The clean path adds a delay of 16 samples (0.4 ms) to the sound; inaudible, the picture is not delayed.
- Reverb and the stereo width stay in `CleanMixer` (`ReverbMix`, `Width`) without a menu entry; they can become
  options later if wanted.

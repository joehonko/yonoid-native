# 0004: Pixel shape and scaling modes

**Status:** Accepted (2026-10-11, user decision in the N5 plan)

## Context
The window shows the picture at whole multiples with square pixels and black bars. A television showed the NES's
pixels about 8:7 wide. When the shown size was not a whole multiple of the picture (a fixed F8 picture scale in a
larger window), the window switched to smooth sampling and the picture blurred by accident.

## Decision
1. **Pixel shape:** square (default) or **8:7** (each game pixel 8/7 as wide as tall, like a TV).
2. **Scale mode:** **whole multiples** (default, crisp, black bars) or **fill window (sharp)**: the largest size that
   fits, also in between whole multiples. Sharp means the picture is drawn at the next whole scale up and shrunk with
   smooth sampling, so pixels keep hard edges and do not shimmer while scrolling.
3. The accidental blur is fixed: whole sizes use point sampling, anything else uses the sharp path.

## Consequences
- Visual only. With 8:7 the pixels are not square on screen, which a few pixel-art purists dislike; it is an option.
- The automatic picture scale (F8) still caps at 4x unless art needs more (N4); fill mode raises it to the next whole
  scale above the shown size.

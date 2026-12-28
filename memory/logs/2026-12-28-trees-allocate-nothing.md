---
summary: >-
  Forest: a walk through the valley allocates 0 B in 600 frames, not 516,504 B; the engine moves to the commit whose
  trees and tiles prepare what they need before they are drawn. The autowalk loads tiles on worker threads.
---

# 2026-12-28: patches of trees no longer allocate when first drawn

## What changed

- `engine/` moved to `34c4d84e` on `main` (engine #729, #730 and #732).
- `--autowalk` and `--autowalk-lap` add `--async-cells`: tiles load on worker threads, as in normal play.

## State changes

None.

## Checks

- `just forest-valley --fixed-fps 60 ++ --autowalk`, on a software renderer: 0 B, exit code 0, with the mesh draw
  commands left out of the engine to finish in minutes. With all draws it was last run before engine #732: 1,880 B in
  one frame, the same as without them.
- Forest.Tests: 256 pass. Neon.Tests: 230 pass.

## Not done

- Not walked on a real GPU.
- The large world still allocates 0.31 MB in the window while tiles come in (measured in engine #730).

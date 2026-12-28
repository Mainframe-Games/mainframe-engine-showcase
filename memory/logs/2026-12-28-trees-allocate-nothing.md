---
summary: >-
  Forest: a walk through the valley allocates 1,880 B in 600 frames, not 516,504 B; the engine moves to the commit whose
  trees and tiles prepare what they need before they are drawn. The autowalk loads tiles on worker threads.
---

# 2026-12-28: patches of trees no longer allocate when first drawn

## What changed

- `engine/` moved to `50edf63e` on `main` (engine #729 and #730).
- `--autowalk` and `--autowalk-lap` add `--async-cells`: tiles load on worker threads, as in normal play.

## State changes

None.

## Checks

- `just forest-valley --fixed-fps 60 ++ --autowalk`, on a software renderer: 1,880 B in one frame, 46 footsteps.
- Neon.Tests: 230 pass. Forest.Tests: 255 of 256 pass; the last timed out beside a running game and passes alone.

## Not done

- The check still fails until the engine makes the objects for the first tree of a kind ahead (issue #5).
- The large world still allocates 0.31 MB in the window while tiles come in (measured in engine #730).

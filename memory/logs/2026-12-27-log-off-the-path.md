---
summary: >-
  Forest: the fern dell's logs lie beside the path, so the autowalk gets round the loop again; R5 is retaken. The autowalk's
  allocation check fails: the engine creates a buffer for each patch of trees when it is first seen.
---

# 2026-12-27: the fern dell's log blocked the path

## What changed

- The big mossy log lay along the path, and `--autowalk` stood still against it from about frame 1000. The check measured a
  player who did not walk. The dell (`ValleyLayout.FernDell`, its dust) moved about 2.4 m, beside the path.
- R5's camera is aimed anew, to keep the sunlit ferns in the picture, and `r5-floor.png` is retaken.
- `ValleyTests.NoSolidPropStandsInTheWayOnThePath` fails when a solid prop blocks the path.

## Checks

- `--autowalk-lap` walks the whole loop: 469 m, 577 footsteps.
- Forest.Tests (254) and Neon.Tests (230) pass.

## Not done

- `just forest-valley ++ --autowalk` fails with 516,504 B in 600 frames. An earlier probe found 552 B of a frame's 592 B in
  `MeshRenderer.SyncMultiMesh`: the GPU buffer of a patch of trees, created when it is first seen (engine #718). That is the
  engine's to change.
- R5 renders darker than the old picture even with the log in its old place. The cause is not looked into.
- `readme-ferns.jpg` still shows the dell before the move.

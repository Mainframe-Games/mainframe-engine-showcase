---
summary: >-
  Forest.Tests no longer fail now and then: the player's capsules belong to each world, and the woodcutting tests wait for
  the worker instead of counting frames against it.
---

# 2026-12-27: tests that failed now and then

## What changed

- `FirstPersonController` of both games kept its capsules, its headroom probe and its list of overlaps in static fields.
  Tests that ran at the same time wrote them together. They are in `PlayerShapes` now, a resource of each world.
- `WoodcuttingWorldTests` gave the worker that cuts the tree a number of frames, which a busy machine ran through before
  the worker got a turn. Each frame waits for the worker now (`Woodcutting.WaitForWorker`, only for tests).

## Checks

- Forest.Tests (253) and Neon.Tests (230) pass five times in a row, both suites running at the same time.
- Neon starts and the valley walks in Release. `just forest-valley ++ --autowalk` reports about 592 B in some frames, with
  and without this change; its cause is not looked into.

---
summary: >-
  The engine/ submodule follows the engine's main branch, where 2.0 now lives, instead of the 2.0 branch.
---

# 2026-12-27: the engine submodule follows `main`

## What changed

- `engine/` moved from `9b1c3945` on the engine's `2.0` branch to `7afc23d4` on its `main`. 2.0 landed on `main`, with the
  same work under new commits.
- `.gitmodules`, the README, `AGENTS.md`, the workflow settings and the design pages name `main`, and links to the engine's
  pages go to `main`. Engine changes the games need are pull requests into `main`.

## State changes

- `engine/` follows the engine's `main` branch; the `2.0` branch is no longer used.

## Checks

- Neon.Tests 230 pass. Forest.Tests 253 pass, but not on every run (below). Surface shaders are current, the docs site
  builds and the workflow check passes.
- Both games start and draw on the M5.

## Not done

- Forest.Tests fail now and then when all classes run in parallel, on the old engine commit too. One cause is the static
  `s_capsules` dictionary in `FirstPersonController`, which parallel tests write at the same time. Neon has the same field.
  `WoodcuttingWorldTests.TheViewStaysWhereThePlayerLooksWhileTheAxeSwings` also misses its time limit now and then.

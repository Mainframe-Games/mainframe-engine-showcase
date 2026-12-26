---
summary: >-
  Forest and Neon have DLSS as an upscaling choice in the pause menu; TAAU stays the default and the fallback.
---

# 2026-12-26: DLSS in the upscaling row

## What changed

- The Upscaling row of both menus has a fourth choice, DLSS (`Scaling3DMode.Dlss`). It is last in the list because saved settings and the presets name choices by index.
- Render scale works for it too; at 100 % it is DLAA. Native turns DLSS off. The anti-aliasing row is greyed out while DLSS is chosen.
- The frame-rate readout (F3) has a line with the upscaler that really runs and its render scale.

## Checks

- Forest.Tests 261 and Neon.Tests 230 pass.
- Both games ran on a software renderer with DLSS chosen: they fall back to TAAU, the log says why, and the readout says TAAU.

## Not checked

- The menu's switch to DLSS on a real RTX card. The Forest itself ran with DLSS on the RTX 3070 Ti through the project setting (engine PRs 686 and 694).

## State changes

- The pause menus offer DLSS on machines that have it.

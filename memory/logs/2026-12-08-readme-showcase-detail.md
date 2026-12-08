---
summary: >-
  The README gets the engine README's in-depth Forest and Neon sections and all twelve shots; the engine README keeps
  a two-image summary that links here.
---

# 2026-12-08: README in depth

Branch `feature/readme-showcase-detail`. No plan (README only).

## What changed

- `README.md`: the two-game table becomes "Forest" and "Neon" sections, each with the full description and six shots,
  moved from the engine README. Links point inside this repo (`Examples/<Game>`, `docs/design/<game>.md`). The engine
  README keeps the table and links to these sections (mainframe-engine PR #236).

## Decisions

- None.

## Dead ends

- None.

## Verified

- `check.sh`. No code changed, so `just test`, `just shaders-check` and `just docs-build` were not run.

## Not verified

- The README as GitHub renders it.

## State changes

- None.

## Next

- None.

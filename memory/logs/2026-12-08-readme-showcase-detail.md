---
summary: >-
  The README gets the engine README's in-depth Forest and Neon sections and all twelve shots; the engine README keeps
  a two-image summary that links here.
---

# 2026-12-08: README in depth

Branch `feature/readme-showcase-detail`. No plan (README and CI only).

## What changed

- `README.md`: the two-game table becomes "Forest" and "Neon" sections, each with the full description and six shots,
  moved from the engine README. Links point inside this repo (`Examples/<Game>`, `docs/design/<game>.md`). The engine
  README keeps the table and links to these sections (mainframe-engine PR #236).
- `.github/workflows/ci.yml`, broken since the repo split (this PR is its first CI run): the test job fetches
  Forest's LFS objects too (Forest tests read LFS pointers), and the shaders job checks out `engine/Plugins/Spine`.

## Decisions

- None.

## Dead ends

- None.

## Verified

- `check.sh`; `just test` (Forest 227, Neon 215 passed); `just shaders-check` (10 shaders, 0 stale). `just docs-build`
  was not run.

## Not verified

- The README as GitHub renders it.
- The CI fix on GitHub until this PR's run passes.

## State changes

- None.

## Next

- None.

# Mainframe Engine showcase

Instructions for any coding agent, or person, working here. Read `.agents/workflow.md`, then
`.agents/mainframe-workflow/workflow/README.md`, before starting work. `CLAUDE.md` only imports this file.

Two first-person games that show what [Mainframe Engine](https://github.com/Mainframe-Games/mainframe-engine) can do:

- `Examples/Forest/` — "Forest Demo": a walk through a generated 320 m valley (`docs/design/forest.md`).
- `Examples/Neon/` — "Neon Demo": a loft 20 floors up in a rainy neon city (`docs/design/neon.md`).

They moved here from the engine repo with their history (engine ADR 0289). The engine's Demo, one scene per feature,
stays in the engine repo.

## Build & Run

The engine is the git submodule `engine/`, and both games build it from source through `MainframeEnginePath`
(`Examples/<Game>/Directory.Build.props`). After a clone:

```bash
git lfs install
just engine-init       # engine/, its Spine submodule and its LFS content
just test              # Forest.Tests + Neon.Tests (no GPU)
just forest            # the Forest in Release (game flags after --)
just neon              # Neon in Release
just shaders-check     # Neon's surface shaders are current (slangc)
just publish-local     # the release zips (version: the engine tag engine/ is on, or pass one)
just docs              # the docs site
```

`just` lists every recipe: reference shots, the benchmark, the art pipelines (Blender), app icons, audio renders.

- Package versions come from the engine (`Directory.Packages.props` imports `engine/Directory.Packages.props`). Do not add
  packages without discussing them first.
- Never change files under `engine/`. An engine feature or fix the games need is an issue and a PR in the engine repo,
  then a bump of `engine/` here (`git -C engine checkout <tag>`, commit the submodule).
- Engine rules apply to game code: content is read through `ContentFiles`, per-frame code does not allocate, game
  strings go through `Tr` (see the engine's `AGENTS.md`).

## Project memory

Read `memory/README.md` and `memory/context/current-state.md` before starting work. The games' decisions before the
move are the engine's ADRs (`engine/memory/decisions/`).

# Mainframe Engine showcase

Instructions for any coding agent, or person, working here. Read `.agents/workflow.md` before starting work. This project follows the
[Mainframe workflow](https://github.com/Mainframe-Games/workflow): its `mf-*` skills are installed once per machine,
and `mf-start` begins every piece of work. `CLAUDE.md` only imports this file.

Two first-person games that show what [Mainframe Engine](https://github.com/Mainframe-Games/mainframe-engine) can do:

- `Examples/Forest/` — "Forest Demo": a walk through a generated 320 m valley (`docs/design/forest.md`).
- `Examples/Neon/` — "Neon Demo": a loft 20 floors up in a rainy neon city (`docs/design/neon.md`).

They moved here from the engine repo with their history (engine ADR 0289). The engine's Demo, one scene per feature,
stays in the engine repo.

## Build & Run

Both games build against the engine's source: the submodule `engine/`, pinned to a commit of the engine's `main`
branch (2.0, not released yet). `MainframeEnginePath` in each `Examples/<Game>/Directory.Build.props` points at it. After a clone:

```bash
git lfs install
just engine-init       # checks out engine/ and the parts of it a game needs; again after a pull that moves it
just test              # Forest.Tests + Neon.Tests (no GPU)
just forest            # the Forest in Release (game flags after --)
just neon              # Neon in Release
just shaders-check     # the games' surface shaders are current (slangc)
just docs              # the docs site
```

`just` lists every recipe: reference shots, the benchmark, the art pipelines (Blender), app icons, audio renders.

- Each game pins its packages on its own `PackageReference`s (`ImportDirectoryPackagesProps` is off, as in the
  template). Do not add packages without discussing them first.
- An engine feature or fix the games need is a PR in the engine repo into `main`, then a commit here that moves the
  submodule. Commit only a submodule commit that is on GitHub.
- The engine is an ECS: a game is components, systems and resources (`engine/docs/engine/ecs.md`). What the names of
  the 1.x node API became is in `engine/docs/upgrade/2.0/patterns.md`.
- Engine rules apply to game code: content is read through `ContentFiles`, per-frame code does not allocate, game
  strings go through `Tr` (see the engine's `AGENTS.md`).

## Project memory

Read `memory/README.md` and `memory/context/current-state.md` before starting work. The games' decisions before the
move are the engine's ADRs ([`memory/decisions/`](https://github.com/Mainframe-Games/mainframe-engine/tree/main/memory/decisions) in the engine repo).

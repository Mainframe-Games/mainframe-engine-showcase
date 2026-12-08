# Mainframe Engine showcase

Instructions for any coding agent, or person, working here. Read `.agents/workflow.md`, then
`.agents/mainframe-workflow/workflow/README.md`, before starting work. `CLAUDE.md` only imports this file.

Two first-person games that show what [Mainframe Engine](https://github.com/Mainframe-Games/mainframe-engine) can do:

- `Examples/Forest/` — "Forest Demo": a walk through a generated 320 m valley (`docs/design/forest.md`).
- `Examples/Neon/` — "Neon Demo": a loft 20 floors up in a rainy neon city (`docs/design/neon.md`).

They moved here from the engine repo with their history (engine ADR 0289). The engine's Demo, one scene per feature,
stays in the engine repo.

## Build & Run

Both games reference the `MainframeEngine` NuGet package from nuget.org, like any `dotnet new mfgame` project: the
version is `MainframeEngineVersion` in each `Examples/<Game>/Directory.Build.props`. After a clone:

```bash
git lfs install
just test              # Forest.Tests + Neon.Tests (no GPU)
just forest            # the Forest in Release (game flags after --)
just neon              # Neon in Release
just shaders-check     # Neon's surface shaders are current (slangc)
just publish-local     # the release zips (version: the games' MainframeEngineVersion, or pass one)
just docs              # the docs site
```

`just` lists every recipe: reference shots, the benchmark, the art pipelines (Blender), app icons, audio renders.

- Each game pins its packages on its own `PackageReference`s (`ImportDirectoryPackagesProps` is off, as in the
  template), so a release zip builds on its own. Do not add packages without discussing them first.
- An engine feature or fix the games need is an issue and a PR in the engine repo, then, once it is released, a bump of
  `MainframeEngineVersion` in both games (the same version: `build/engine-version.sh` checks). To try an unreleased
  engine, `just pack` in an engine checkout and add `artifacts/nuget` as a local NuGet source; never commit that.
- Engine rules apply to game code: content is read through `ContentFiles`, per-frame code does not allocate, game
  strings go through `Tr` (see the engine's `AGENTS.md`).

## Project memory

Read `memory/README.md` and `memory/context/current-state.md` before starting work. The games' decisions before the
move are the engine's ADRs ([`memory/decisions/`](https://github.com/Mainframe-Games/mainframe-engine/tree/main/memory/decisions) in the engine repo).

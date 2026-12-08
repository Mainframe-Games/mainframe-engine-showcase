# Plan: the games on the MainframeEngine package

**Status:** done, see [log](../logs/2026-12-09-engine-nuget-package.md)
**Docs:** [distribution via NuGet](https://github.com/Mainframe-Games/mainframe-engine/blob/main/docs/design/distribution-nuget.md),
the engine's `mfgame` template (`Templates/MainframeEngine.Templates/content/mfgame`)
**Started:** 2026-12-09

## Goal

Forest and Neon reference the `MainframeEngine` NuGet package from nuget.org, the way a `dotnet new mfgame` project
does. The `engine/` submodule is gone; one property per game names the engine version.

## Not in scope

- Building against an unreleased engine: pack it (`just pack` in the engine) and add a local NuGet source by hand.
- Game code changes beyond what the engine bump to 1.2.1 forces.

## Steps

- [x] Each game's `Directory.Build.props` sets `MainframeEngineVersion` 1.2.1 and stops the root package props; the game
  library references the package; the test projects pin xunit and the test SDK. Verified by: `just test`.
- [x] `shaders-check`/`canvas-shaders` run the package's mf-shaders (`-t:MainframeShaders`). Verified by: `just shaders-check`.
- [x] The brand recipes use `build/brand/app-icon.sh` + `make-ico.py`, copied from the engine. Verified by: the recipes
  name no `engine/` path.
- [x] Release: `build/engine-version.sh` reads both games' `MainframeEngineVersion` (fails when they differ);
  `package-example.sh` stops writing a central package file. Verified by: `just publish-local` builds both zips; an
  unzipped Forest builds on its own.
- [x] CI and publish drop the submodule and the engine's LFS. Verified by: the PR's CI run.
- [x] Remove `engine/` and `.gitmodules`; update `justfile`, `AGENTS.md`, `README.md`, `.agents/workflow.md`, the game
  docs. Verified by: `git grep -n 'engine/'` lists only links to the engine repo.

## Done when

- `git submodule status` prints nothing and `engine/` does not exist.
- `just test`, `just shaders-check`, `just docs-build` and `check.sh` pass from a clean clone with no engine checkout.
- `just forest` and `just neon` start in Release.

## Open questions

- None.

---
summary: >-
  Forest and Neon reference the MainframeEngine NuGet package (1.2.1) like any mfgame project; the engine/ submodule
  and the release pipeline are gone: the repo dogfoods the engine and is never released.
---

# 2026-12-09: the games on the engine package

Branch `feature/engine-nuget-package`. Plan: [2026-12-09-engine-nuget-package](../plans/2026-12-09-engine-nuget-package.md).

## What changed

- `Examples/<Game>/Directory.Build.props`: `MainframeEngineVersion` 1.2.1 and `ImportDirectoryPackagesProps` false, as
  the `mfgame` template writes them; the game libraries reference the `MainframeEngine` package (its buildTransitive
  props replace the `MainframeGame.props` import); the test projects pin xunit.v3 4.0.1, Microsoft.NET.Test.Sdk 18.10.1
  and xunit.runner.visualstudio 4.0.0 (the engine's versions). The root `Directory.Packages.props` is deleted.
- `engine/` and `.gitmodules` removed.
- `justfile`: no `engine-init`; `canvas-shaders`/`shaders-check` run the package's mf-shaders through the
  `MainframeShaders` target on `Neon.Desktop`; the brand recipes use `build/brand/app-icon.sh` and `make-ico.py`, copied
  from the engine.
- Release pipeline removed: `publish.yml`, `build/package-example.sh`, `build/engine-version.sh`, `just publish-local`
  and CI's `workflow_call` trigger. The local copies of the engine's tags (v1.0.0–v1.2.0) were deleted; GitHub had
  none for this repo.
- CI: no submodule, no engine LFS; the shaders job runs the `MainframeShaders` check.
- Neon's surface shaders rebuilt against 1.2.1's include folder (all ten were stale).
- `AGENTS.md`, `README.md`, `.agents/workflow.md`, `memory/README.md`, `docs/design/forest.md` and `neon.md` describe the
  package instead of the submodule.

## Decisions

- The showcase is a package consumer, like any game: an engine change reaches it only through an engine release. To try
  an unreleased engine, pack it (`just pack` in the engine) and add a local NuGet source without committing it.
- Versions sit on each game's `PackageReference`s rather than a root central file, as the template writes them.
- No releases: the showcase is a git repo for dogfooding the engine. The editor's Download menu, which fetched these
  zips, is left alone (Game mode is frozen, engine ADR 0291).

## Dead ends

- None.

## Verified

- `just test` (Forest 227, Neon 215 passed); `just shaders-check` (10 checked, 0 stale); `just docs-build`.
- `just forest --max-frames 300` and `just neon --max-frames 300` exit 0 in Release, no validation errors.

## Not verified

- CI on GitHub until this PR's run passes.
- Walking both games on 1.2.1 by hand (look, sound, feel).
- Both games log "Probes: 'Lighting': the bake is stale" and re-bake in the background at load. The `.mfprobes` files
  were last committed 2026-11-06; whether the bump made them stale or they already were is not checked.

## State changes

- `current-state.md`: the engine is the `MainframeEngine` NuGet package (`MainframeEngineVersion` per game), not the
  `engine/` submodule; no `just engine-init`; no releases (drop the release line); this repo bumps that version, not
  `engine/`.
- `docs/milestones.md` S3: "Own repository with the engine as a submodule" becomes "Own repository on the engine
  package".

## Next

- Re-bake and commit both games' light probes in the editor if the stale warning is new on 1.2.1.

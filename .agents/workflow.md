---
decisions: memory/decisions
decision_naming: dated
proposals: docs/design/future
plans: memory/plans
logs: memory/logs
state: memory/context/current-state.md
milestones: docs/milestones.md
state_max_lines: 100
---

# Project workflow

This project's settings for the [workflow](https://github.com/Mainframe-Games/workflow/blob/main/workflow/README.md). They win over the workflow pages.

In the block above, paths are relative to the repo root and a blank value means unused. `decision_naming` is `numbered`, `dated` or `slug`. Only a [state sync](https://github.com/Mainframe-Games/workflow/blob/main/workflow/state-sync.md) edits `state` and `milestones`.

## Gates

Commands that must pass before shipping. The engine is the submodule `engine/`: `just engine-init` first.

- `just test`
- `just shaders-check` (needs `slangc` from the Vulkan SDK)
- `just docs-build`
- `just workflow-check`

## Shipping

`move`

Use `move` when finished proposals move to a current-state doc. Engine changes the games need are not made here: they
are an issue and a PR in [mainframe-engine](https://github.com/Mainframe-Games/mainframe-engine) into `main` (the
[engine bug](https://github.com/Mainframe-Games/workflow/blob/main/workflow/engine-bug.md) flow), then a commit that moves the `engine/` submodule.

## Commits

Commit and push only when the owner asks. Subjects are plain: `Area: outcome` (`Forest: …`, `Neon: …`, `Engine: move
to <what it brings>`).

## Git

Work goes straight to `main`, without a pull request (the owner's decision, 2026-12-26). A pull request, where one is
wanted, squash-merges.

- Run the gates before pushing: CI runs on `main` after the push. No force pushes.
- Branches are `feature/<slug>` or `fix/<slug>`.
- No releases: this repo is for dogfooding the engine. It has no tags and no publish workflow.
- GitHub Actions minutes are scarce: run things locally first.

## Human checks

- Look, sound and feel of both games on real hardware: walk the Forest and Neon after an engine bump.
- Inspect the reference shots (`just forest-screenshots`, `just neon-screenshots`) before committing them.
- `just forest-bench` counts only on the machine that recorded `Examples/Forest/benchmark-baseline.json`, when it is quiet.

# Current state

What is true and changes slowly, one fact per line. No dates, PR numbers or per-feature status: that lives in `docs/milestones.md`. Only a state sync edits this file.

- Two .NET 11 games, Forest and Neon, each its own solution (`Examples/<Game>/<Game>.slnx`), on Mainframe Engine.
- The engine is the `engine/` submodule, built from source; central package versions are the engine's.
- Build and run with `just` (`just engine-init`, `just test`, `just forest`, `just neon`); Git LFS holds the art.
- Releases are zips of each game tagged with the engine release `engine/` is on; the editor downloads them.
- Engine changes go to the engine repo; this repo only bumps `engine/`.

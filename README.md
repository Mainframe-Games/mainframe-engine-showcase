# Mainframe Engine showcase

Two first-person games built on [Mainframe Engine](https://github.com/Mainframe-Games/mainframe-engine).

| [Forest](docs/design/forest.md) | [Neon](docs/design/neon.md) |
|---|---|
| ![The Forest's glade](docs/images/forest/readme-glade.jpg) | ![Neon's loft](docs/images/neon/readme-loft.jpg) |
| A walk through a generated 320 m valley: a stream over a fall, a pond in the mist, a log cabin, procedural audio. | A loft 20 floors up in a rainy neon city at night: doors, taps, lights, a computer with live monitors, a balcony over the traffic. |

## Play

Each [release](../../releases) has both games as projects for the editor's Download menu, tagged with the engine release
they run on. To build them from source (.NET 11 SDK, Git LFS, [just](https://github.com/casey/just)):

```bash
git clone --recurse-submodules=engine https://github.com/Mainframe-Games/mainframe-engine-showcase.git
cd mainframe-engine-showcase
just engine-init
just forest
just neon
```

The engine is the `engine/` submodule and both games build it from source. See [AGENTS.md](AGENTS.md) for every
command and the rules for changing the engine.

## Licence

The code is MIT, as the engine. Third-party art and audio are listed in each game's `NOTICE.md`.

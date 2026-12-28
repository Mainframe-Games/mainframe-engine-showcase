# Forest Demo

The engine's showcase: 8 × 8 km of coast, forest and mountains to walk and fly through
([docs/design/forest-world.md](../../docs/design/forest-world.md)), and the 320 m valley it began with
([docs/design/forest.md](../../docs/design/forest.md)). It is a game project of its own, built against this checkout's
engine, and **not** part of `MainframeEngine.slnx`.

**Status: playable.** The large world (`Assets/Scenes/world.mfscene`, what starts) has a beach with simulated surf, a
lake, rivers and a waterfall, three caves and a mine, a lookout tower, a campsite, a ruined shack, standing stones, a
snowy summit and the log cabin; a map of all of it on M; an axe and a fishing rod. The valley
(`Assets/Scenes/forest.mfscene`) has a stream from a rocky outcrop over a small fall into a pond, a sand beach on a lake,
a ≈ 3 minute walking loop, and the benchmark. Both have a physical morning sky, volumetric fog, histogram auto exposure,
TAA upscaling, recorded CC0 sound, and a pause menu (Esc) with live graphics, audio and control settings and cameras
(a fly-over, a free camera). Not yet: the release build.

![The bay](../../docs/images/forest/world-beach.jpg)

![The glade](../../docs/images/forest/readme-glade.jpg)

## Run

```bash
just forest                                  # the large world, Release; Esc opens the pause menu, M the map
just forest ++ --at "Sea Cave"               # start at a place (LandPlaces); --fish: a scripted angler
just forest-land                             # make the large world's files after a change of its recipe or a place
just forest-places                           # rebuild the places' models and the fish in Blender
just forest-valley                           # the 320 m valley
just forest-valley --fixed-fps 60 ++ --autowalk # walk the valley and check a 600-frame window allocates 0 B
just forest --fixed-fps 60 ++ --autowalk     # the same from the cabin towards the bay (incoming tiles still allocate)
just forest --fixed-fps 60 ++ --autowalk-lap # walk the whole loop back to the cabin
just forest-valley ++ --shot 3                      # a fixed camera at reference shot R3 (1–9)
just forest ++ --menu graphics               # open the pause menu on a page (graphics, audio, controls, cameras)
just forest-test                             # Forest.Tests: controller, valley generator, project file (no GPU)
just forest-screenshots                      # the reference shots R1–R9 into docs/images/forest (display awake)
just forest-cabin                            # rebuild the log cabin's glTF in Blender (Tools/cabin/build_cabin.py)
just forest-bench                            # fly the benchmark spline at 1920 × 1080: p50/p90/p99, JSON, baseline
```

The reference shots (`--shot <n>`, the pause menu's Cameras page, [docs/design/forest.md#reference-shots](../../docs/design/forest.md#reference-shots)):
R1 Glade, R2 Fall, R3 Bridge, R4 Vista (the misty pond), R5 Floor (the fern dell), R6 Pines, R7 Fall close, R8 Woodland,
R9 Cabin (inside the log cabin, by the fire).

Run it with `dotnet run --project Examples/Forest/Forest.Desktop -c Release`. Game flags go after `++`: `--autowalk`,
`--autowalk-lap`, `--shot <n>`, `--view x,y,z,tx,ty,tz`, `--benchmark`, `--resolution WxH`, `--set Name.Field=value`
(tune the look for a run), `--menu <page>`, `--camera flyover|free|<shot>`, `--option key=value` (a menu option for
the run), `--no-capture` (do not capture the mouse), `--fullscreen`, `--show-fps`
(the frame rate, also in a benchmark). `just forest-audio` renders the soundscape to WAV files; `Tools/build_audio.py` makes the sounds in
`Assets/Audio` from CC0 recordings.

The art (CC0, from ambientCG and Poly Haven, listed in [NOTICE.md](NOTICE.md)) is in `Assets/Art`, stored with Git LFS:
run `git lfs pull` once. `just forest --scene Assets/Scenes/asset_gallery.mfscene ++ --view props` (or `terrain`,
`overview`) shows every terrain layer and prop; `python3 Tools/fetch_assets.py` re-imports them.

## Controls

| Action | Keyboard and mouse | Gamepad |
|---|---|---|
| Move | W A S D (or arrows) | left stick |
| Look | mouse | right stick |
| Sprint | Shift (held) | left stick press (toggle) |
| Crouch | C or Ctrl (held) | B / Circle (toggle) |
| Jump | Space | A / Cross |
| Open / close a door | E | X / Square |
| Map | M | D-pad down |
| Fishing rod: take it, cast, strike, reel in | R, then the left button | D-pad left, then right trigger |
| Axe | left button (held) | right trigger |
| Torch | F | D-pad up |
| Pause menu | Escape | Start (B closes it) |
| Frame rate readout | F3 | |

The Graphics page's Upscaling row has DLSS for NVIDIA RTX cards on Linux: run the engine's `mfe add dlss --accept-license` once on that machine first, which downloads NVIDIA's files under NVIDIA's licence.
Without them the game keeps TAAU. F3 shows which one runs. A build that is handed out with DLSS has to show NVIDIA's mark.

The Graphics page's Quality row sets Low, Medium (the default) or High (every distance, LOD and shadow option at maximum;
about 30 fps at 1080p on an RTX 3070 Ti) in one click. The pause menu's settings (graphics, audio, controls) apply at once and are saved to `settings.json` in the game's user
data folder when it closes ([docs/design/forest.md#pause-menu](../../docs/design/forest.md#pause-menu)).

## Layout

```
Examples/Forest/
├── Forest.slnx, Directory.Build.props, global.json, .gitignore, .gitattributes, NOTICE.md
├── project.mfproj        "Forest Demo": main scene, 1920 × 1080 px window, TAA, input map, autoload Dev
├── benchmark-baseline.json  just forest-bench's reference (this Mac)
├── Forest/               the game's components and systems: Src/ForestGame (Setup), Src/Player (FirstPersonController, footstep surfaces, settings),
│                         Src/World (the scene, ForestValley + ValleyBuilder + ValleyGenerator + ForestVegetation, ForestAssets, the
│                         asset gallery), Src/Dev (ForestDev, PathWalker, ForestBenchmark), Src/Audio,
│                         Src/Menu (PauseMenu, ForestOptions, ForestWorld, ForestCameras, FreeFlyCamera)
├── Forest.Desktop/       GameHost.Run(args, ForestGame.Setup, …)
├── Forest.Tests/         xUnit v3; no GPU (the asset tests skip without the LFS content)
├── Tools/                fetch_assets.py: downloads and imports Assets/Art; cabin/build_cabin.py: the log cabin (Blender);
│                         build_audio.py: cuts Assets/Audio from CC0 recordings
└── Assets/              Scenes/forest.mfscene, Scenes/asset_gallery.mfscene, Settings/AudioBusLayout.mfres,
                          Art/ (CC0 terrain layers, props, sky), Audio/ (CC0 recordings)
```

The scene files are the source: edit them by hand or in edit mode (F9). The valley is generated when the scene opens.

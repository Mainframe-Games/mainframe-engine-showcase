# Mainframe Engine showcase

Two first-person games built on [Mainframe Engine](https://github.com/Mainframe-Games/mainframe-engine).

Every image is the engine rendering in real time.

## Forest

The [Forest](Examples/Forest) is 8 × 8 km of coast, woods and mountains that you walk or fly through without a loading
screen ([design](docs/design/forest-world.md)). The engine makes the land itself: water wears the slopes, rivers run to
the sea, and tiles with all their detail and trees are made around you as you go. There are caves and an old mine to
walk into, a lookout tower, a waterfall, a campsite, a log cabin with a crackling fire, and a beach where simulated
waves break and wet the sand. **M** opens a map that takes you to any of them. Take the rod to a lake, a river or the
sea and catch a fish, or the axe to a tree: it falls the way it was cut.

<table>
  <tr>
    <td align="center" valign="top"><img src="docs/images/forest/world-beach.jpg" width="380" alt="Beach of the large Forest world"><br><b>The bay</b> — simulated surf, wet sand, the sea to the horizon</td>
    <td align="center" valign="top"><img src="docs/images/forest/world-lake.jpg" width="380" alt="Jetty on the lake"><br><b>Mirror Lake</b> — fishing from the jetty</td>
  </tr>
  <tr>
    <td align="center" valign="top"><img src="docs/images/forest/world-cave.jpg" width="380" alt="Crystal cave"><br><b>Crystal Cave</b> — rock behind a hole in the terrain</td>
    <td align="center" valign="top"><img src="docs/images/forest/world-map.jpg" width="380" alt="Map of the land"><br><b>The map</b> — made from the land itself</td>
  </tr>
</table>

It began as a generated 320 m valley, which is still there and is the engine's benchmark: a stream over a fall and under
a log bridge into a pond, about 2 400 Ez Tree trees and dense ground cover. PBR materials lit by a physical sky and its
image-based light, volumetric fog, histogram auto exposure, AgX and a colour-grading LUT, at 2560 × 1440 with 3D at 75 %
and TAA upscaling, or [NVIDIA DLSS](docs/design/forest.md#pause-menu) on an RTX card under Linux
([design](docs/design/forest.md)).

<table>
  <tr>
    <td align="center" valign="top"><img src="docs/images/forest/readme-glade.jpg" width="380" alt="Forest glade"><br><b>Glade</b> — volumetric fog shafts, back-lit translucent meadow grass</td>
    <td align="center" valign="top"><img src="docs/images/forest/readme-woodland.jpg" width="380" alt="Forest woodland"><br><b>Woodland</b> — PCSS soft shadows, contact shadows, GTAO, light probes</td>
  </tr>
  <tr>
    <td align="center" valign="top"><img src="docs/images/forest/readme-pond.jpg" width="380" alt="Forest misty pond"><br><b>Misty pond</b> — screen-space reflections, haze over impostor canopies</td>
    <td align="center" valign="top"><img src="docs/images/forest/readme-fall.jpg" width="380" alt="Forest fall"><br><b>The fall</b> — waterfall spray, refraction and caustics on the gravel bed</td>
  </tr>
  <tr>
    <td align="center" valign="top"><img src="docs/images/forest/readme-ferns.jpg" width="380" alt="Forest fern floor"><br><b>Fern floor</b> — 32-tap depth of field, near and far, over moss and ferns</td>
    <td align="center" valign="top"><img src="docs/images/forest/readme-cabin.jpg" width="380" alt="Forest cabin"><br><b>The cabin</b> — firelight with cube shadows, particles, Poly Haven furniture</td>
  </tr>
</table>

## Neon

[Neon](Examples/Neon) is a first-person walk round a two-bedroom industrial loft 20 floors up in a rainy neon city at
night: open the doors, run the shower, flip the lights and the blinds, watch TV, put music on, sit at a computer whose
six monitors are live and whose terminal runs the apartment, and step out on the balcony over traffic, holograms and
an elevated train — but never leave. Textured CC0 interiors built by a Blender script, about 820 instanced towers whose
neon is all emission and glow, cars on baked curves, a train and fly-bys that follow paths, sub-viewport screens,
nearest-light selection, baked probes, and synthesised sound with an adaptive-music stereo
([design](docs/design/neon.md)).

<table>
  <tr>
    <td align="center" valign="top"><img src="docs/images/neon/readme-loft.jpg" width="380" alt="Neon living room"><br><b>The loft</b> — the city through the window wall, a koi hologram</td>
    <td align="center" valign="top"><img src="docs/images/neon/readme-balcony.jpg" width="380" alt="Neon balcony"><br><b>The balcony</b> — instanced towers, traffic streams, rain</td>
  </tr>
  <tr>
    <td align="center" valign="top"><img src="docs/images/neon/readme-computer.jpg" width="380" alt="Neon computer room"><br><b>The rig</b> — six live sub-viewport monitors and a terminal</td>
    <td align="center" valign="top"><img src="docs/images/neon/readme-skyline.jpg" width="380" alt="Neon skyline"><br><b>The skyline</b> — holograms, an ad airship, emissive facades</td>
  </tr>
  <tr>
    <td align="center" valign="top"><img src="docs/images/neon/readme-mezzanine.jpg" width="380" alt="Neon mezzanine"><br><b>The mezzanine</b> — 16 room lights, nearest-light selection, the TV's feed</td>
    <td align="center" valign="top"><img src="docs/images/neon/readme-shower.jpg" width="380" alt="Neon bathroom"><br><b>The shower</b> — water, steam and misting glass</td>
  </tr>
</table>

## Play

The showcase is not released: it dogfoods the engine. Build both games from source (.NET 11 SDK, Git LFS,
[just](https://github.com/casey/just)):

```bash
git clone https://github.com/Mainframe-Games/mainframe-engine-showcase.git
cd mainframe-engine-showcase
just engine-init       # the engine, in engine/ (again after every pull that moves it)
just forest            # the large world; just forest-valley for the 320 m valley
just neon
```

Both games build against a pinned commit of the engine's `main` branch, which is 2.0 before its release, checked out as
the submodule `engine/`. See
[AGENTS.md](AGENTS.md) for every command and the rules for changing the engine.

## Licence

The code is MIT, as the engine. Third-party art and audio are listed in each game's `NOTICE.md`.

# The large Forest world

The scene `Assets/Scenes/world.mfscene`: 8 × 8 km of coast, hills and mountains with everything the [valley](forest.md) has, and more to find. You walk or fly through all of it without a loading screen.
The valley of 320 m (`Assets/Scenes/forest.mfscene`) stays: it is the [benchmark](forest.md#forestdev---autowalk-and-the-benchmark).

```bash
just forest                                              # the large world
just forest-valley                                       # the valley
just forest ++ --at "Sea Cave"                           # start at a place
just forest ++ --fish                                    # a scripted angler on the jetty
just forest ++ --camera flyover                          # the flight over the land
just forest-world-bench --resolution 2560x1440            # frame times along that flight
```

## The land

![The map](../images/forest/world-map.jpg)

- **The sketch.** `Tools/world/sketch.py` draws where the coast, the bay, the valleys and the mountains are, as a coarse height map: `Assets/Worlds/forest-sketch.png`.
- **The recipe.** `ForestLand` (`Src/World/Land/ForestLand.cs`) makes land of it with the engine's [terrain generation](https://github.com/Mainframe-Games/mainframe-engine/blob/2.0/docs/worlds/terrain-generation.md):
  gullies, water that wears the slopes, a lake that is dammed where the game wants it, 26 rivers, and level ground for each place. It also says what covers the ground: needles, leaves, moss, meadows, scree, rock, snow, sand.
- **The files.** `just forest-land` writes the coarse map of the whole land (`Assets/Worlds/forest-land.*`), the scene and the picture of the map. Run it after each change of the sketch, the recipe or a place. It takes about a minute.
- **The tiles.** The engine's [`TerrainWorld`](https://github.com/Mainframe-Games/mainframe-engine/blob/2.0/docs/worlds/terrain-worlds.md) makes tiles of 256 m around the camera while you play, with all their detail, and shows the coarse map beyond.
  They follow the camera that has the view (`LandEye`), so the free camera and the fly-over have ground too.
- **The trees.** `LandTrees` plants each tile as it is made: birch and aspen by the water and the coast, beech, ash and oak in the valleys, spruce, pine and fir higher up, none above 470 m. Places, rivers and the view from the cabin's door stay clear.
- **The options.** The menu's sliders for trees, bushes, ground cover and terrain write to one `LandDetail`, and every tile takes its values from there.
- **The sea.** An `Ocean` to the horizon. Within 48 m of the camera the waves on the beach are [simulated](https://github.com/Mainframe-Games/mainframe-engine/blob/2.0/docs/worlds/surf.md): they break, run up the sand and leave it wet. They go with the wind of the scene, which must blow towards the beach.

## Places

`LandPlaces.All` lists them. A place gives its ground (`Level`, `Pad`), its model (`Assets/Art/Places`), the space without trees, and where the map puts you.

| Place | What is there |
|---|---|
| Cabin | The [log cabin](forest.md#the-log-cabin), with a view down to the bay |
| The bay | The beach |
| Mirror Lake, Ledge Falls | A lake of 700 m, and the fall where its river leaves it |
| Sea Cave, Falls Cave, Crystal Cave | Caves to walk into. The third has crystals that glow |
| Old Mine | A timbered tunnel with rails and a hall |
| Lookout Tower | Stairs up to a platform, with a view over half the land |
| Jetty | A boat, and deep water for [fishing](#fishing) |
| Campsite, Ruined Shack, Standing Stones, Summit | A tent and a fire; a roof that fell in; a ring of stones; snow |

`just forest-places` builds the models headless in Blender from `Tools/places`. Their textures are those of the valley.

**Caves** are rooms of rock behind a hole in the terrain (`LandPlaces.Holes`). `Underground` notices when the camera is inside and takes the sky's light and the haze down; the rock's shader (`Assets/Shaders/cave_rock.slang`) gets darker with the metres from the mouth, so a cave is dark from outside too. **F** (up on the D-pad) is a torch.

## The map

**M** (down on the D-pad) shows the whole land: every place with its icon, a house for the cabin, and an arrow where you are, pointing the way you look. Pick a place, on the map or in the list, to go there; the map stays until the ground there is made.
Everything is on it from the start. `WorldMap` draws it from `Assets/UI/map.rml` and the picture of `Tools/world/map_picture.py`.

## Fishing

**R** (left on the D-pad) takes the rod in hand, near water or not. It works in the lake, the rivers and the sea.

1. Hold the left button to draw back and let go to cast. The longer you hold, the farther it goes.
2. Wait. The float dips when a fish tries the bait; when it goes under, press at once.
3. Hold to reel in. While the fish pulls, the line tightens: let go before the bar is full, or it snaps. A line that stays slack loses the fish.
4. The fish is in your hand, with its weight and length. Press to let it go.

Brown trout, perch, pike and sea bass bite, each in its water (`Fish.Bite`). Most are small. `FishFight` holds the rules of the fight, `Fishing` the steps, `RodView` the rod, the line and the fish.

## Felling

The [axe](forest.md#woodcutting) works on every tree. A felled one stays down while you are near; when its tile has gone and comes back, the tree stands there again.

## What is heard

The nearest river, lake shore, surf and the fall (`LandWaterSounds`), and the valley's wind, birds and steps. The recordings are listed in [NOTICE.md](https://github.com/Mainframe-Games/mainframe-engine-showcase/blob/main/Examples/Forest/NOTICE.md).

## Speed

`just forest-world-bench` on an RTX 3070 Ti with an i7-11700K, 2560 × 1440 full screen, 3D at 0.75, 2026-12-26:

| Flight | Frames | Average | p50 | p95 | p99 | Slowest | Over 16.7 ms |
|---|---|---|---|---|---|---|---|
| Short | 5,400 | 121 fps | 8.2 ms | 9.9 ms | 11.0 ms | 18.0 ms | 1 |
| Long | 27,000 | 110 fps | 8.7 ms | 12.4 ms | 14.7 ms | 29.2 ms | 108 |

The graphics card takes 13 ms in the dense forest and 14 ms at the campsite. The slow frames that are left are the processor's, when tiles come and go.

## Tests

`Forest.Tests/LandTests.cs`: the places, the map, the fly-over's height above the land, the fish, and that the options reach the tiles.

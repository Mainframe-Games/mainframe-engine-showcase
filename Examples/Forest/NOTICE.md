# Third-party assets in the Forest

The Forest's code, scenes and settings belong to Mainframe Engine and are MIT licensed (see the engine's `LICENSE`).
Everything under `Assets/` is own work (scenes and settings, by hand or in edit mode), copied from the engine's game
template, or one of the third-party assets below. A file under `Assets/` that is neither listed here nor generated is a
release blocker.

The colour-grading LUT (`Assets/Grading/forest-morning.cube`) is generated as well (`ForestGrade`, its numbers fitted to
the reference shots by `Tools/grade_from_shots.py`, written by `--write-lut`): own work, CC0.

All third-party assets are **CC0 1.0** ([public domain dedication](https://creativecommons.org/publicdomain/zero/1.0/)):
no attribution is required, and it is given here as a courtesy. The sounds are [at the end](#sounds). The rest comes only from
[ambientCG](https://ambientcg.com) ("All ambientCG assets are provided under the Creative Commons CC0 1.0 Universal
License", [docs.ambientcg.com/license](https://docs.ambientcg.com/license/)) and [Poly Haven](https://polyhaven.com)
("Our assets are all licensed as CC0", [polyhaven.com/license](https://polyhaven.com/license)); neither site's API has a
per-asset licence field, so the licence is the site-wide one. `Tools/fetch_assets.py` downloads them (plain HTTPS from
the official APIs and download hosts, Poly Haven files checked against their MD5) and converts them:

- **Terrain layers** (`Assets/Art/Terrain/<Layer>/`): ambientCG 2K JPG sets, resized to 1024² — colour and OpenGL
  normal (JPG), an ORM PNG packed from AmbientOcclusion (R), Roughness (G) and metallic 0 (B), and an 8-bit height PNG
  from Displacement.
- **Props** (`Assets/Art/Props/<id>/`): Poly Haven glTF 1K/2K; the grey roughness image is replaced by Poly Haven's ARM
  map of the same asset (occlusion, roughness, metallic) and wired as the glTF's occlusion and metallic-roughness
  texture; the fern's diffuse JPG and Alpha map are merged into one RGBA PNG.
- **Debris** (`Assets/Art/Debris/<id>/`, G8e.7): ambientCG 1K JPG sets of scattered leaves — colour and opacity merged
  into an RGBA PNG, the OpenGL normal (JPG) and an ORM PNG (occlusion 1, roughness, metallic 0).
- **Sky** (`Assets/Art/Sky/`): Poly Haven's tonemapped JPG of the HDRI, resized to 4096 × 2048.
- **Cabin textures** (`Assets/Art/Cabin/Textures/`): ambientCG 2K JPG sets and Poly Haven 2K maps (diffuse, OpenGL
  normal, ARM), resized to 1024² — colour and OpenGL normal (JPG) and an ORM PNG — for the log cabin's walls, log ends,
  floor, shingles, stone, door, wool, linen and leather.

The log cabin itself (`Assets/Art/Cabin/cabin.gltf` and `cabin.bin`) is original: modelled by `Tools/cabin/build_cabin.py`
in Blender (`just forest-cabin`), own work, CC0. Its furniture is the Poly Haven models below, placed at its sockets.

The models of the places and the fish of the 8 km land (`Assets/Art/Places/`, `Assets/Art/Fish/`) are built by
`Tools/places/build_places.py` and `Tools/fish/build_fish.py` in Blender, own work, CC0. The rock of the caves
(`CaveRock_Color.jpg`) is `Rock063` below with other colours (`Tools/places/cave_rock.py`).

| Asset | ID | Where | Source | Author | Licence |
|---|---|---|---|---|---|
| Ground 037 | `Ground037` | `Assets/Art/Terrain/Grass/` | [ambientcg.com/a/Ground037](https://ambientcg.com/a/Ground037) · [download](https://ambientcg.com/get?file=Ground037_2K-JPG.zip) | ambientCG (no author listed) | CC0 1.0 |
| Ground 023 | `Ground023` | `Assets/Art/Terrain/Leaves/` | [ambientcg.com/a/Ground023](https://ambientcg.com/a/Ground023) · [download](https://ambientcg.com/get?file=Ground023_2K-JPG.zip) | ambientCG (no author listed) | CC0 1.0 |
| Moss 002 | `Moss002` | `Assets/Art/Terrain/Moss/` | [ambientcg.com/a/Moss002](https://ambientcg.com/a/Moss002) · [download](https://ambientcg.com/get?file=Moss002_2K-JPG.zip) | ambientCG (no author listed) | CC0 1.0 |
| Rock 063 | `Rock063` | `Assets/Art/Terrain/Rock/` | [ambientcg.com/a/Rock063](https://ambientcg.com/a/Rock063) · [download](https://ambientcg.com/get?file=Rock063_2K-JPG.zip) | ambientCG (no author listed) | CC0 1.0 |
| Ground 067 | `Ground067` | `Assets/Art/Terrain/Dirt/` | [ambientcg.com/a/Ground067](https://ambientcg.com/a/Ground067) · [download](https://ambientcg.com/get?file=Ground067_2K-JPG.zip) | ambientCG (no author listed) | CC0 1.0 |
| Ground 108 | `Ground108` | `Assets/Art/Terrain/Gravel/` | [ambientcg.com/a/Ground108](https://ambientcg.com/a/Ground108) · [download](https://ambientcg.com/get?file=Ground108_2K-JPG.zip) | ambientCG (no author listed) | CC0 1.0 |
| Ground 051 | `Ground051` | `Assets/Art/Terrain/Mud/` | [ambientcg.com/a/Ground051](https://ambientcg.com/a/Ground051) · [download](https://ambientcg.com/get?file=Ground051_2K-JPG.zip) | ambientCG (no author listed) | CC0 1.0 |
| Ground 082 S | `Ground082S` | `Assets/Art/Terrain/Needles/` | [ambientcg.com/a/Ground082S](https://ambientcg.com/a/Ground082S) · [download](https://ambientcg.com/get?file=Ground082S_2K-JPG.zip) | ambientCG (no author listed) | CC0 1.0 |
| Rock Moss Set 01 | `rock_moss_set_01` | `Assets/Art/Props/rock_moss_set_01/` | [polyhaven.com/a/rock_moss_set_01](https://polyhaven.com/a/rock_moss_set_01) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/2k/rock_moss_set_01/rock_moss_set_01_2k.gltf) | Poly Haven (Kless Gyzen) | CC0 1.0 |
| Rock Moss Set 02 | `rock_moss_set_02` | `Assets/Art/Props/rock_moss_set_02/` | [polyhaven.com/a/rock_moss_set_02](https://polyhaven.com/a/rock_moss_set_02) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/2k/rock_moss_set_02/rock_moss_set_02_2k.gltf) | Poly Haven (Kless Gyzen) | CC0 1.0 |
| Boulder 01 | `boulder_01` | `Assets/Art/Props/boulder_01/` | [polyhaven.com/a/boulder_01](https://polyhaven.com/a/boulder_01) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/2k/boulder_01/boulder_01_2k.gltf) | Poly Haven (Rico Cilliers) | CC0 1.0 |
| Rock 07 | `rock_07` | `Assets/Art/Props/rock_07/` | [polyhaven.com/a/rock_07](https://polyhaven.com/a/rock_07) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/rock_07/rock_07_1k.gltf) | Poly Haven (Jenelle van Heerden) | CC0 1.0 |
| Rock 09 | `rock_09` | `Assets/Art/Props/rock_09/` | [polyhaven.com/a/rock_09](https://polyhaven.com/a/rock_09) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/rock_09/rock_09_1k.gltf) | Poly Haven (Jenelle van Heerden) | CC0 1.0 |
| Dead Tree Trunk | `dead_tree_trunk` | `Assets/Art/Props/dead_tree_trunk/` | [polyhaven.com/a/dead_tree_trunk](https://polyhaven.com/a/dead_tree_trunk) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/2k/dead_tree_trunk/dead_tree_trunk_2k.gltf) | Poly Haven (Rob Tuytel) | CC0 1.0 |
| Dead Tree Trunk 02 | `dead_tree_trunk_02` | `Assets/Art/Props/dead_tree_trunk_02/` | [polyhaven.com/a/dead_tree_trunk_02](https://polyhaven.com/a/dead_tree_trunk_02) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/2k/dead_tree_trunk_02/dead_tree_trunk_02_2k.gltf) | Poly Haven (Jenelle van Heerden, Rico Cilliers) | CC0 1.0 |
| Tree Stump 01 | `tree_stump_01` | `Assets/Art/Props/tree_stump_01/` | [polyhaven.com/a/tree_stump_01](https://polyhaven.com/a/tree_stump_01) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/2k/tree_stump_01/tree_stump_01_2k.gltf) | Poly Haven (Rob Tuytel) | CC0 1.0 |
| Tree Stump 02 | `tree_stump_02` | `Assets/Art/Props/tree_stump_02/` | [polyhaven.com/a/tree_stump_02](https://polyhaven.com/a/tree_stump_02) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/tree_stump_02/tree_stump_02_1k.gltf) | Poly Haven (Rob Tuytel) | CC0 1.0 |
| Dry Branches Medium 01 | `dry_branches_medium_01` | `Assets/Art/Props/dry_branches_medium_01/` | [polyhaven.com/a/dry_branches_medium_01](https://polyhaven.com/a/dry_branches_medium_01) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/dry_branches_medium_01/dry_branches_medium_01_1k.gltf) | Poly Haven (Rico Cilliers) | CC0 1.0 |
| Fern 02 | `fern_02` | `Assets/Art/Props/fern_02/` | [polyhaven.com/a/fern_02](https://polyhaven.com/a/fern_02) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/2k/fern_02/fern_02_2k.gltf) | Poly Haven (Rob Tuytel, Rico Cilliers) | CC0 1.0 |
| Root Cluster 01 | `root_cluster_01` | `Assets/Art/Props/root_cluster_01/` | [polyhaven.com/a/root_cluster_01](https://polyhaven.com/a/root_cluster_01) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/root_cluster_01/root_cluster_01_1k.gltf) | Poly Haven (Jenelle van Heerden, Rico Cilliers) | CC0 1.0 |
| Root Cluster 02 | `root_cluster_02` | `Assets/Art/Props/root_cluster_02/` | [polyhaven.com/a/root_cluster_02](https://polyhaven.com/a/root_cluster_02) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/root_cluster_02/root_cluster_02_1k.gltf) | Poly Haven (Jenelle van Heerden) | CC0 1.0 |
| Single Root | `single_root` | `Assets/Art/Props/single_root/` | [polyhaven.com/a/single_root](https://polyhaven.com/a/single_root) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/single_root/single_root_1k.gltf) | Poly Haven (Jenelle van Heerden) | CC0 1.0 |
| Bark Debris 01 | `bark_debris_01` | `Assets/Art/Props/bark_debris_01/` | [polyhaven.com/a/bark_debris_01](https://polyhaven.com/a/bark_debris_01) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/bark_debris_01/bark_debris_01_1k.gltf) | Poly Haven (Greg Zaal, Jenelle van Heerden) | CC0 1.0 |
| Moss 01 | `moss_01` | `Assets/Art/Props/moss_01/` | [polyhaven.com/a/moss_01](https://polyhaven.com/a/moss_01) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/moss_01/moss_01_1k.gltf) | Poly Haven (Rob Tuytel) | CC0 1.0 |
| Stone 01 | `stone_01` | `Assets/Art/Props/stone_01/` | [polyhaven.com/a/stone_01](https://polyhaven.com/a/stone_01) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/stone_01/stone_01_1k.gltf) | Poly Haven (Dario Barresi, Rico Cilliers) | CC0 1.0 |
| Grass Medium 01 | `grass_medium_01` | `Assets/Art/Props/grass_medium_01/` | [polyhaven.com/a/grass_medium_01](https://polyhaven.com/a/grass_medium_01) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/grass_medium_01/grass_medium_01_1k.gltf) | Poly Haven (Rob Tuytel, Rico Cilliers) | CC0 1.0 |
| Dead Quiver Branch 01 | `dead_quiver_branch_01` | `Assets/Art/Props/dead_quiver_branch_01/` | [polyhaven.com/a/dead_quiver_branch_01](https://polyhaven.com/a/dead_quiver_branch_01) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/dead_quiver_branch_01/dead_quiver_branch_01_1k.gltf) | Poly Haven (Greg Zaal, Jenelle van Heerden) | CC0 1.0 |
| Nettle Plant | `nettle_plant` | `Assets/Art/Props/nettle_plant/` | [polyhaven.com/a/nettle_plant](https://polyhaven.com/a/nettle_plant) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/nettle_plant/nettle_plant_1k.gltf) | Poly Haven (Rob Tuytel, Rico Cilliers) | CC0 1.0 |
| Scattered Leaves 004 | `ScatteredLeaves004` | `Assets/Art/Debris/ScatteredLeaves004/` | [ambientcg.com/a/ScatteredLeaves004](https://ambientcg.com/a/ScatteredLeaves004) · [download](https://ambientcg.com/get?file=ScatteredLeaves004_1K-JPG.zip) | ambientCG (no author listed) | CC0 1.0 |
| Lilienstein (tonemapped) | `lilienstein` | `Assets/Art/Sky/` | [polyhaven.com/a/lilienstein](https://polyhaven.com/a/lilienstein) · [download](https://dl.polyhaven.org/file/ph-assets/HDRIs/extra/Tonemapped%20JPG/lilienstein.jpg) | Poly Haven (Andreas Mischok) | CC0 1.0 |
| Ground 054 | `Ground054` | `Assets/Art/Terrain/Sand/` | [ambientcg.com/a/Ground054](https://ambientcg.com/a/Ground054) · [download](https://ambientcg.com/get?file=Ground054_2K-JPG.zip) | ambientCG (no author listed) | CC0 1.0 |
| Rock Face 01 | `rock_face_01` | `Assets/Art/Props/rock_face_01/` | [polyhaven.com/a/rock_face_01](https://polyhaven.com/a/rock_face_01) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/rock_face_01/rock_face_01_1k.gltf) | Poly Haven (Dario Barresi) | CC0 1.0 |
| Rock Face 02 | `rock_face_02` | `Assets/Art/Props/rock_face_02/` | [polyhaven.com/a/rock_face_02](https://polyhaven.com/a/rock_face_02) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/rock_face_02/rock_face_02_1k.gltf) | Poly Haven (Dario Barresi, Rico Cilliers) | CC0 1.0 |
| Mountainside | `mountainside` | `Assets/Art/Props/mountainside/` | [polyhaven.com/a/mountainside](https://polyhaven.com/a/mountainside) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/mountainside/mountainside_1k.gltf) | Poly Haven (Dario Barresi, Rico Cilliers) | CC0 1.0 |
| Old Bed Frame | `old_bed_frame` | `Assets/Art/Props/old_bed_frame/` | [polyhaven.com/a/old_bed_frame](https://polyhaven.com/a/old_bed_frame) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/old_bed_frame/old_bed_frame_1k.gltf) | Poly Haven (Luca B) | CC0 1.0 |
| Wooden Table 02 | `wooden_table_02` | `Assets/Art/Props/wooden_table_02/` | [polyhaven.com/a/wooden_table_02](https://polyhaven.com/a/wooden_table_02) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/wooden_table_02/wooden_table_02_1k.gltf) | Poly Haven (Serhii Khromov) | CC0 1.0 |
| Painted Wooden Chair 02 | `painted_wooden_chair_02` | `Assets/Art/Props/painted_wooden_chair_02/` | [polyhaven.com/a/painted_wooden_chair_02](https://polyhaven.com/a/painted_wooden_chair_02) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/painted_wooden_chair_02/painted_wooden_chair_02_1k.gltf) | Poly Haven (Kirill Sannikov) | CC0 1.0 |
| Rockingchair 01 | `Rockingchair_01` | `Assets/Art/Props/Rockingchair_01/` | [polyhaven.com/a/Rockingchair_01](https://polyhaven.com/a/Rockingchair_01) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/Rockingchair_01/Rockingchair_01_1k.gltf) | Poly Haven (Jorge Camacho) | CC0 1.0 |
| Shelf 01 | `Shelf_01` | `Assets/Art/Props/Shelf_01/` | [polyhaven.com/a/Shelf_01](https://polyhaven.com/a/Shelf_01) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/Shelf_01/Shelf_01_1k.gltf) | Poly Haven (Gabriel Radić) | CC0 1.0 |
| Wooden Lantern 01 | `wooden_lantern_01` | `Assets/Art/Props/wooden_lantern_01/` | [polyhaven.com/a/wooden_lantern_01](https://polyhaven.com/a/wooden_lantern_01) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/wooden_lantern_01/wooden_lantern_01_1k.gltf) | Poly Haven (James Ray Cock) | CC0 1.0 |
| Wooden Bucket 01 | `wooden_bucket_01` | `Assets/Art/Props/wooden_bucket_01/` | [polyhaven.com/a/wooden_bucket_01](https://polyhaven.com/a/wooden_bucket_01) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/wooden_bucket_01/wooden_bucket_01_1k.gltf) | Poly Haven (James Ray Cock) | CC0 1.0 |
| Pot Enamel 01 | `pot_enamel_01` | `Assets/Art/Props/pot_enamel_01/` | [polyhaven.com/a/pot_enamel_01](https://polyhaven.com/a/pot_enamel_01) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/pot_enamel_01/pot_enamel_01_1k.gltf) | Poly Haven (Kuutti Siitonen) | CC0 1.0 |
| Wooden Axe | `wooden_axe` | `Assets/Art/Props/wooden_axe/` | [polyhaven.com/a/wooden_axe](https://polyhaven.com/a/wooden_axe) · [download](https://dl.polyhaven.org/file/ph-assets/Models/gltf/1k/wooden_axe/wooden_axe_1k.gltf) | Poly Haven (Ulan Cabanilla) | CC0 1.0 |
| Rough Wood | `rough_wood` | `Assets/Art/Cabin/Textures/` | [polyhaven.com/a/rough_wood](https://polyhaven.com/a/rough_wood) · [download](https://dl.polyhaven.org/file/ph-assets/Textures/jpg/2k/rough_wood/rough_wood_diff_2k.jpg) | Poly Haven (Rob Tuytel) | CC0 1.0 |
| Tree End 002 | `TreeEnd002` | `Assets/Art/Cabin/Textures/` | [ambientcg.com/a/TreeEnd002](https://ambientcg.com/a/TreeEnd002) · [download](https://ambientcg.com/get?file=TreeEnd002_2K-JPG.zip) | ambientCG (no author listed) | CC0 1.0 |
| Old Wood Floor | `old_wood_floor` | `Assets/Art/Cabin/Textures/` | [polyhaven.com/a/old_wood_floor](https://polyhaven.com/a/old_wood_floor) · [download](https://dl.polyhaven.org/file/ph-assets/Textures/jpg/2k/old_wood_floor/old_wood_floor_diff_2k.jpg) | Poly Haven (Guillaume Monsergent) | CC0 1.0 |
| Wood Siding 012 | `WoodSiding012` | `Assets/Art/Cabin/Textures/` | [ambientcg.com/a/WoodSiding012](https://ambientcg.com/a/WoodSiding012) · [download](https://ambientcg.com/get?file=WoodSiding012_2K-JPG.zip) | ambientCG (no author listed) | CC0 1.0 |
| Stone Wall | `stone_wall` | `Assets/Art/Cabin/Textures/` | [polyhaven.com/a/stone_wall](https://polyhaven.com/a/stone_wall) · [download](https://dl.polyhaven.org/file/ph-assets/Textures/jpg/2k/stone_wall/stone_wall_diff_2k.jpg) | Poly Haven (Dario Barresi, Charlotte Baglioni) | CC0 1.0 |
| Weathered Planks | `weathered_planks` | `Assets/Art/Cabin/Textures/` | [polyhaven.com/a/weathered_planks](https://polyhaven.com/a/weathered_planks) · [download](https://dl.polyhaven.org/file/ph-assets/Textures/jpg/2k/weathered_planks/weathered_planks_diff_2k.jpg) | Poly Haven (Dario Barresi, Dimitrios Savva) | CC0 1.0 |
| Wool Boucle | `wool_boucle` | `Assets/Art/Cabin/Textures/` | [polyhaven.com/a/wool_boucle](https://polyhaven.com/a/wool_boucle) · [download](https://dl.polyhaven.org/file/ph-assets/Textures/jpg/2k/wool_boucle/wool_boucle_diff_2k.jpg) | Poly Haven (colormass, Rico Cilliers) | CC0 1.0 |
| Fabric 045 | `Fabric045` | `Assets/Art/Cabin/Textures/` | [ambientcg.com/a/Fabric045](https://ambientcg.com/a/Fabric045) · [download](https://ambientcg.com/get?file=Fabric045_2K-JPG.zip) | ambientCG (no author listed) | CC0 1.0 |
| Fabric Leather 02 | `fabric_leather_02` | `Assets/Art/Cabin/Textures/` | [polyhaven.com/a/fabric_leather_02](https://polyhaven.com/a/fabric_leather_02) · [download](https://dl.polyhaven.org/file/ph-assets/Textures/jpg/2k/fabric_leather_02/fabric_leather_02_diff_2k.jpg) | Poly Haven (Rob Tuytel) | CC0 1.0 |

## Sounds

Every sound (`Assets/Audio/`) is cut from the recordings below, all on the [Internet Archive](https://archive.org) with
the **CC0 1.0** licence in their item's metadata. `Tools/build_audio.py` downloads them (checked against the archive's
SHA-1, and it stops when an item is not CC0), cuts, equalises, levels and layers them, and writes the OGG files; nothing
is synthesised.

- **USC archive**: the Red Library, the Gold Tapes and the Sunset Editorial library, film sound effects that Craig Smith
  digitised for the University of Southern California
  ([collection](https://archive.org/details/sound-effect-libraries-red-gold-sunset-editorial)).
- **The Designer's Choice UCS Collection**: recorded by Nicholas A. Judy.

| Recording | Heard in | Archive item | By | Licence |
|---|---|---|---|---|
| `WINDVege-Samsung Galaxy Smartphone, CU_Thru Trees, Rustling, Faint Crickets_Nicholas Judy_TDC.wav` | `ambience/leaves` | [Designers-Choice-Collection-Wind](https://archive.org/details/Designers-Choice-Collection-Wind) | Nicholas A. Judy | CC0 1.0 |
| `R22-15-Noisy Dull Wind.wav` | `ambience/wind` | [Red_Library_Nature_Wind](https://archive.org/details/Red_Library_Nature_Wind) | USC archive (Craig Smith) | CC0 1.0 |
| `WATRFlow_Mountain stream gurgling and splashing_CS_USC.wav` | `water/brook` | [SSE_Library_WATER](https://archive.org/details/SSE_Library_WATER) | USC archive (Craig Smith) | CC0 1.0 |
| `WATRFlow_large water flowing movement_CS_USC.wav` | `water/falls` | [SSE_Library_WATER](https://archive.org/details/SSE_Library_WATER) | USC archive (Craig Smith) | CC0 1.0 |
| `WATRFlow_Slow river; small water movement_CS_USC.wav` | `water/lapping` | [SSE_Library_WATER](https://archive.org/details/SSE_Library_WATER) | USC archive (Craig Smith) | CC0 1.0 |
| `WATRSurf_Close up surf_CS_USC.wav` | `water/surf` | [SSE_Library_WATER](https://archive.org/details/SSE_Library_WATER) | USC archive (Craig Smith) | CC0 1.0 |
| `G53-16-Water Drip.wav` | `fishing/plop` | [GOLD_TAPE_53_54_Water](https://archive.org/details/GOLD_TAPE_53_54_Water) | USC archive (Craig Smith) | CC0 1.0 |
| `R23-10-Water Splashes.wav` | `fishing/plop` | [Red_Library_Water_1](https://archive.org/details/Red_Library_Water_1) | USC archive (Craig Smith) | CC0 1.0 |
| `R18-22-Small Waves or Splashes.wav` | `fishing/plop` | [Red_Library_Water_1](https://archive.org/details/Red_Library_Water_1) | USC archive (Craig Smith) | CC0 1.0 |
| `R27-11-Water Splash Into and Out of Tub..wav` | `fishing/splash` | [Red_Library_Water_2](https://archive.org/details/Red_Library_Water_2) | USC archive (Craig Smith) | CC0 1.0 |
| `CLOCKMech-Blue Snowball Microphone, MCU_Timer, Winding, Bell Ringing_Nicholas Judy_TDC.wav` | `fishing/reel` | [Designers-Choice-Collection-Clocks](https://archive.org/details/Designers-Choice-Collection-Clocks) | Nicholas A. Judy | CC0 1.0 |
| `R09-65-Kindling Fire.wav` | `fire/hearth` | [Red_Library_Fire](https://archive.org/details/Red_Library_Fire) | USC archive (Craig Smith) | CC0 1.0 |
| `R10-39-Outdoor Footsteps.wav` | `footsteps/grass` | [Red_Library_Footsteps_2](https://archive.org/details/Red_Library_Footsteps_2) | USC archive (Craig Smith) | CC0 1.0 |
| `R10-44-Footsteps in Leaves.wav` | `footsteps/leaves` | [Red_Library_Footsteps_2](https://archive.org/details/Red_Library_Footsteps_2) | USC archive (Craig Smith) | CC0 1.0 |
| `R11-01-Footsteps on Gravel.wav` | `footsteps/gravel` | [Red_Library_Footsteps_3](https://archive.org/details/Red_Library_Footsteps_3) | USC archive (Craig Smith) | CC0 1.0 |
| `R19-19-Slow Footsteps Deep Dirt.wav` | `footsteps/dirt` | [Red_Library_Footsteps_4](https://archive.org/details/Red_Library_Footsteps_4) | USC archive (Craig Smith) | CC0 1.0 |
| `R25-21-Muddy Footsteps with Bridle Rattles.wav` | `footsteps/mud` | [Red_Library_Footsteps_4](https://archive.org/details/Red_Library_Footsteps_4) | USC archive (Craig Smith) | CC0 1.0 |
| `R10-31-Walking in Water.wav` | `footsteps/water` | [Red_Library_Footsteps_2](https://archive.org/details/Red_Library_Footsteps_2) | USC archive (Craig Smith) | CC0 1.0 |
| `R10-09-Heavy Boots on Wooden Floor.wav` | `footsteps/wood` | [Red_Library_Footsteps_1](https://archive.org/details/Red_Library_Footsteps_1) | USC archive (Craig Smith) | CC0 1.0 |
| `R10-50-Footsteps On Hard Stone.wav` | `footsteps/rock` | [Red_Library_Footsteps_2](https://archive.org/details/Red_Library_Footsteps_2) | USC archive (Craig Smith) | CC0 1.0 |
| `R10-45-Footsteps in Snow or Outdoor Terrain.wav` | `footsteps/sand` | [Red_Library_Footsteps_2](https://archive.org/details/Red_Library_Footsteps_2) | USC archive (Craig Smith) | CC0 1.0 |
| `R11-06-Walking Slowly Outside.wav` | `footsteps/moss` | [Red_Library_Footsteps_3](https://archive.org/details/Red_Library_Footsteps_3) | USC archive (Craig Smith) | CC0 1.0 |
| `R11-07-Walking at a Medium Pace.wav` | `footsteps/default` | [Red_Library_Footsteps_3](https://archive.org/details/Red_Library_Footsteps_3) | USC archive (Craig Smith) | CC0 1.0 |
| `WOODImpt_Two people chopping a tree with axes_CS_USC.wav` | `wood/chop` | [SSE_Library_WOOD](https://archive.org/details/SSE_Library_WOOD) | USC archive (Craig Smith) | CC0 1.0 |
| `R15-10-Chopping Wood.wav` | `wood/chop` | [Red_Library_Tools](https://archive.org/details/Red_Library_Tools) | USC archive (Craig Smith) | CC0 1.0 |
| `R15-09-Axe Hits.wav` | `wood/chop` | [Red_Library_Tools](https://archive.org/details/Red_Library_Tools) | USC archive (Craig Smith) | CC0 1.0 |
| `R15-11-Axe Thuds.wav` | `wood/thud`, `wood/crash` | [Red_Library_Tools](https://archive.org/details/Red_Library_Tools) | USC archive (Craig Smith) | CC0 1.0 |
| `SWSH-Blue Snowball Microphone, CU_Swishes, Big, Low_Nicholas Judy_TDC.wav` | `wood/swish` | [Designers-Choice-Collection-Swooshes](https://archive.org/details/Designers-Choice-Collection-Swooshes) | Nicholas A. Judy | CC0 1.0 |
| `G27-10-General Wooden Creak.wav` | `wood/creak`, `wood/break` | [GOLD_TAPE_27_Creaks](https://archive.org/details/GOLD_TAPE_27_Creaks) | USC archive (Craig Smith) | CC0 1.0 |
| `WOODBrk-Blue Snowball Microphone, CU_Branch, Snaps, Crackles_Nicholas Judy_TDC.wav` | `wood/chop`, `wood/break`, `wood/fall`, `wood/crash` | [Designers-Choice-Collection-Wood](https://archive.org/details/Designers-Choice-Collection-Wood) | Nicholas A. Judy | CC0 1.0 |
| `WOODImpt-Blue Snowball Microphone, CU_Twig, Medium, Snaps_Nicholas Judy_TDC.wav` | `wood/chop`, `wood/break`, `wood/fall`, `wood/crash`, `fishing/snap` | [Designers-Choice-Collection-Wood](https://archive.org/details/Designers-Choice-Collection-Wood) | Nicholas A. Judy | CC0 1.0 |
| `R29-04-Crashing Collapse of Wood Building.wav` | `wood/break`, `wood/crash` | [Red_Library_Crashes](https://archive.org/details/Red_Library_Crashes) | USC archive (Craig Smith) | CC0 1.0 |
| `DESTRClpse_Wooden building collapses quickly_CS_USC.wav` | `wood/crash` | [SSE_Library_DESTRUCTION](https://archive.org/details/SSE_Library_DESTRUCTION) | USC archive (Craig Smith) | CC0 1.0 |
| `DESTRClpse_Wall falls down from fire damage_CS_USC.wav` | `wood/crash` | [SSE_Library_DESTRUCTION](https://archive.org/details/SSE_Library_DESTRUCTION) | USC archive (Craig Smith) | CC0 1.0 |
| `VEGETree-Samsung Galaxy Smartphone, CU_Drag, Also For Body_Nicholas Judy_TDC.wav` | `wood/fall`, `wood/crash` | [Designers-Choice-Collection-Vegetation](https://archive.org/details/Designers-Choice-Collection-Vegetation) | Nicholas A. Judy | CC0 1.0 |
| `BIRDSong-Samsung Galaxy Smartphone, CU_Carolina Wren, Chirping_The Designer's Choice_GNRL1.wav` | `birds/wren` | [Designers-Choice-Collection-Birds](https://archive.org/details/Designers-Choice-Collection-Birds) | Nicholas A. Judy | CC0 1.0 |
| `R30-39-Canyon Wren Sings.wav` | `birds/canyon-wren` | [Red_Library_Animals_Birds](https://archive.org/details/Red_Library_Animals_Birds) | USC archive (Craig Smith) | CC0 1.0 |
| `R30-40-Western Meadow Lark Calls.wav` | `birds/meadowlark` | [Red_Library_Animals_Birds](https://archive.org/details/Red_Library_Animals_Birds) | USC archive (Craig Smith) | CC0 1.0 |
| `R04-34-Bird Songs.wav` | `birds/songbird` | [Red_Library_Animals_Birds](https://archive.org/details/Red_Library_Animals_Birds) | USC archive (Craig Smith) | CC0 1.0 |
| `R01-32-Small Bird Echoes in Forest.wav` | `birds/songbird` | [Red_Library_Animals_Birds](https://archive.org/details/Red_Library_Animals_Birds) | USC archive (Craig Smith) | CC0 1.0 |
| `R30-38-Small Bird Calling.wav` | `birds/trill` | [Red_Library_Animals_Birds](https://archive.org/details/Red_Library_Animals_Birds) | USC archive (Craig Smith) | CC0 1.0 |
| `R30-35-Small Bird Singing.wav` | `birds/trill` | [Red_Library_Animals_Birds](https://archive.org/details/Red_Library_Animals_Birds) | USC archive (Craig Smith) | CC0 1.0 |
| `R30-33-Bird Chirps near Stream.wav` | `birds/trill` | [Red_Library_Animals_Birds](https://archive.org/details/Red_Library_Animals_Birds) | USC archive (Craig Smith) | CC0 1.0 |
| `BIRDCrow-Samsung Galaxy Smartphone, CU_Blue Jay, Calling, Crying, Some Birds_The Designer's Choice_GNRL1.wav` | `birds/jay` | [Designers-Choice-Collection-Birds](https://archive.org/details/Designers-Choice-Collection-Birds) | Nicholas A. Judy | CC0 1.0 |

The complete list of third-party components the engine itself uses, with their licences, is the engine repository's
[THIRD_PARTY_NOTICES.md](https://github.com/Mainframe-Games/mainframe-engine/blob/main/THIRD_PARTY_NOTICES.md).

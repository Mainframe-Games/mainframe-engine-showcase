# Mainframe Engine showcase — local commands. `just` lists them. CI calls dotnet directly (see .github/workflows/ci.yml).
# The games build against the engine's source in engine/ (a submodule on the engine's main branch): `just engine-init` after a clone.

set windows-shell := ["powershell.exe", "-NoLogo", "-NoProfile", "-Command"]

# The game executables whose Assets/ hold surface shaders with committed SPIR-V (.slang, engine ADR 0237)
surface_shader_projects := "Examples/Neon/Neon.Desktop Examples/Forest/Forest.Desktop"

# List recipes
default:
    @just --list

# Check out the engine/ submodule at the commit this repo names, with what a game needs of it: Spine's runtime and the engine's own LFS files (after a clone, and after a pull that moves it)
engine-init:
    git submodule update --init engine
    git -C engine submodule update --init --depth 1 Plugins/Spine
    git -C engine lfs pull --include="MainframeEngine/**"

# Unit tests of both games (no GPU)
test: forest-test neon-test

# Rebuild the games' surface shaders' SPIR-V and layouts with the engine's mf-shaders (needs slangc from the Vulkan SDK)
canvas-shaders projects=surface_shader_projects:
    for project in {{projects}}; do dotnet msbuild $project -restore -nologo -v:m -t:MainframeShaders || exit 1; done

# Fail when a surface shader's committed SPIR-V or layout is stale
shaders-check projects=surface_shader_projects:
    for project in {{projects}}; do dotnet msbuild $project -restore -nologo -v:m -t:MainframeShaders -p:MainframeShadersCommand=check || exit 1; done

# The Forest, 8 x 8 km to walk and fly through, in Release (game flags after ++: --at "Sea Cave", --fish, --no-capture)
forest *args:
    dotnet run --project Examples/Forest/Forest.Desktop -c Release -- {{args}}

# The Forest's 320 m valley (game flags after ++: --autowalk checks 0 B per frame, --shot 3)
forest-valley *args:
    dotnet run --project Examples/Forest/Forest.Desktop -c Release -- --scene Assets/Scenes/forest.mfscene {{args}}

# The Forest's eight reference shots (R1–R8) into docs/images/forest at 2560x1440 → 1600 px wide; display awake (caffeinate -u)
forest-screenshots frames="300":
    build/forest-screenshots.sh {{frames}}

# Forest benchmark: fly the spline at 1920x1080 (3D at 0.75, TAAU; --resolution 2560x1440, --scale 1), print p50/p90/p99, write JSON, compare with the baseline (--write-baseline; quiet machine)
forest-bench *args:
    build/forest-bench.sh {{args}}

# The same measurement on a flight over the large world, 26 m/s along the fly-over's path (game args: --frames 27000 goes all the way round)
forest-world-bench *args:
    build/forest-bench.sh --world {{args}}

# Regenerate the Forest's app icon from Examples/Forest/Brand/*.svg: PNGs, forest.ico, forest.icns and the window icon Assets/Brand/icon.png (needs inkscape; .icns needs macOS)
forest-brand:
    build/brand/app-icon.sh Examples/Forest/Brand forest
    mkdir -p Examples/Forest/Assets/Brand && cp Examples/Forest/Brand/png/icon-256.png Examples/Forest/Assets/Brand/icon.png

# Build the Forest's log cabin (Assets/Art/Cabin/cabin.gltf) headless in Blender from Tools/cabin/build_cabin.py, then its .mfmeta sidecars (BLENDER=<path> overrides; args: --preview DIR, --verify DIR)
forest-cabin *args:
    "${BLENDER:-/Applications/Blender.app/Contents/MacOS/Blender}" -b --factory-startup --python Examples/Forest/Tools/cabin/build_cabin.py -- {{args}}
    python3 Examples/Forest/Tools/fetch_assets.py --only metas

# Make the 8 km land's files after a change of its recipe, its sketch or a place: the sketch (Tools/world/sketch.py), Assets/Worlds and Assets/Scenes/world.mfscene (Release, about a minute), the map's picture and icons
forest-land:
    python3 Examples/Forest/Tools/world/sketch.py
    dotnet run --project Examples/Forest/Forest.Desktop -c Release -- --write-land
    python3 Examples/Forest/Tools/world/map_picture.py

# Build the models of the land's places (Assets/Art/Places) and the fish (Assets/Art/Fish) headless in Blender from Tools/places and Tools/fish, then their .mfmeta sidecars (args: --only NAME)
forest-places *args:
    "${BLENDER:-/Applications/Blender.app/Contents/MacOS/Blender}" -b --factory-startup --python Examples/Forest/Tools/places/build_places.py -- {{args}}
    "${BLENDER:-/Applications/Blender.app/Contents/MacOS/Blender}" -b --factory-startup --python Examples/Forest/Tools/fish/build_fish.py
    python3 Examples/Forest/Tools/fetch_assets.py --only metas

# Forest unit tests: the controller, the project file and the scene contract (no GPU, no LFS content)
forest-test:
    dotnet test Examples/Forest/Forest.Tests

# Render the Forest's sounds to Examples/Forest/artifacts/audio/*.wav (to listen to) and check their levels
forest-audio:
    dotnet test Examples/Forest/Forest.Tests --filter "FullyQualifiedName~ForestAudioRenderTests"

# Neon, a first-person walk round a loft apartment, in Release (game flags after ++: --no-capture)
neon *args:
    dotnet run --project Examples/Neon/Neon.Desktop -c Release -- {{args}}

# Neon unit tests: the controller, the interactables, the apartment's rooms and containment, the scene (no GPU; the apartment tests need the LFS model)
neon-test:
    dotnet test Examples/Neon/Neon.Tests

# Neon's eight reference shots (N1–N8) into docs/images/neon (1920x1080 → 1600 px wide); display awake (caffeinate -u)
neon-screenshots frames="240":
    build/neon-screenshots.sh {{frames}}

# Regenerate Neon's app icon from Examples/Neon/Brand/*.svg: PNGs, neon.ico, neon.icns and the window icon Assets/Brand/icon.png (needs inkscape; .icns needs macOS)
neon-brand:
    build/brand/app-icon.sh Examples/Neon/Brand neon
    mkdir -p Examples/Neon/Assets/Brand && cp Examples/Neon/Brand/png/icon-256.png Examples/Neon/Assets/Brand/icon.png

# Render Neon's synthesised soundscape to Examples/Neon/artifacts/audio/*.wav (mixes) and artifacts/audio/sounds/ (every sound) and check their levels
neon-audio:
    dotnet test Examples/Neon/Neon.Tests --filter "FullyQualifiedName~NeonAudioRenderTests"

# Build Neon's apartment (Assets/Art/Apartment: apartment.gltf, resident.gltf): the posters, then headless Blender from Tools/apartment/build_apartment.py and build_resident.py (after fetch_mpfb_packs.py installs MPFB and its CC0 packs in your Blender), then .mfmeta sidecars (textures: python3 Examples/Neon/Tools/fetch_assets.py; BLENDER=<path> overrides; args: --preview DIR, --verify DIR)
neon-art *args:
    python3 Examples/Neon/Tools/apartment/make_posters.py
    "${BLENDER:-/Applications/Blender.app/Contents/MacOS/Blender}" -b --factory-startup --python Examples/Neon/Tools/apartment/build_apartment.py -- {{args}}
    python3 Examples/Neon/Tools/apartment/fetch_mpfb_packs.py
    "${BLENDER:-/Applications/Blender.app/Contents/MacOS/Blender}" -b --factory-startup --python Examples/Neon/Tools/apartment/build_resident.py
    python3 Examples/Neon/Tools/fetch_assets.py --only metas

# Build Neon's city kit (Assets/Art/City: towers, rail, vehicles, signs glTFs and the signs.png words atlas; fetches Noto Sans JP into a cache) headless in Blender from Tools/city/build_city_kit.py (args: --preview DIR, --verify DIR, --no-atlas)
neon-city-art *args:
    "${BLENDER:-/Applications/Blender.app/Contents/MacOS/Blender}" -b --factory-startup --python Examples/Neon/Tools/city/build_city_kit.py -- {{args}}

# Unreleased changes to the state file and milestones (the workflow's state sync)
state-pending:
    bash "${MAINFRAME_WORKFLOW:-$HOME/.claude/plugins/marketplaces/mainframe}/scripts/check.sh" --pending

# The workflow's check on this branch (the mainframe-workflow plugin's clone; MAINFRAME_WORKFLOW overrides it)
workflow-check:
    bash "${MAINFRAME_WORKFLOW:-$HOME/.claude/plugins/marketplaces/mainframe}/scripts/check.sh"

# Serve the docs site (docs-site/, renders docs/) with live reload and open it
docs: _docs-deps
    npm --prefix docs-site run dev -- --open

# Build the docs site into docs-site/dist; fails on a broken link or a page that does not render
docs-build: _docs-deps
    npm --prefix docs-site run build

# Install the docs-site packages when node_modules is missing or older than package-lock.json
_docs-deps:
    #!/usr/bin/env bash
    set -euo pipefail
    if [ ! -f docs-site/package-lock.json ]; then
        npm --prefix docs-site install --no-audit --no-fund
    elif [ ! -f docs-site/node_modules/.package-lock.json ] || [ docs-site/package-lock.json -nt docs-site/node_modules/.package-lock.json ]; then
        npm --prefix docs-site ci --no-audit --no-fund
    fi

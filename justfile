# Mainframe Engine showcase — local commands. `just` lists them. CI calls dotnet directly (see .github/workflows/ci.yml).
# The games build against the engine submodule at engine/ (`just engine-init` after a clone).

set windows-shell := ["powershell.exe", "-NoLogo", "-NoProfile", "-Command"]

artifacts := justfile_directory() / "artifacts"
# Folders with committed surface-shader SPIR-V (.slang, engine ADR 0237)
surface_shader_folders := "Examples/Neon/Assets"

# List recipes
default:
    @just --list

# Check out the engine submodule and the one engine submodule a build needs (Spine), with the engine's LFS content
engine-init:
    git submodule update --init engine
    git -C engine submodule update --init Plugins/Spine
    git -C engine lfs pull

# Unit tests of both games (no GPU)
test: forest-test neon-test

# Rebuild Neon's surface shaders' SPIR-V and layouts (needs slangc from the Vulkan SDK)
canvas-shaders *folders=surface_shader_folders:
    dotnet run --project engine/Tools/MainframeEngine.ShaderBuild -- build {{folders}}

# Fail when a surface shader's committed SPIR-V or layout is stale
shaders-check *folders=surface_shader_folders:
    dotnet run --project engine/Tools/MainframeEngine.ShaderBuild -- check {{folders}}

# The Forest, a first-person walk, in Release (game flags after ++: --autowalk checks 0 B per frame, --no-capture)
forest *args:
    dotnet run --project Examples/Forest/Forest.Desktop -c Release -- {{args}}

# The Forest's eight reference shots (R1–R8) into docs/images/forest at 2560x1440 → 1600 px wide; display awake (caffeinate -u)
forest-screenshots frames="300":
    build/forest-screenshots.sh {{frames}}

# Forest benchmark: fly the spline at 1920x1080 (3D at 0.75, TAAU; --resolution 2560x1440, --scale 1), print p50/p90/p99, write JSON, compare with the baseline (--write-baseline; quiet machine)
forest-bench *args:
    build/forest-bench.sh {{args}}

# Regenerate the Forest's app icon from Examples/Forest/Brand/*.svg: PNGs, forest.ico, forest.icns and the window icon Assets/Brand/icon.png (needs inkscape; .icns needs macOS)
forest-brand:
    engine/build/brand/app-icon.sh Examples/Forest/Brand forest
    mkdir -p Examples/Forest/Assets/Brand && cp Examples/Forest/Brand/png/icon-256.png Examples/Forest/Assets/Brand/icon.png

# Build the Forest's log cabin (Assets/Art/Cabin/cabin.gltf) headless in Blender from Tools/cabin/build_cabin.py, then its .mfmeta sidecars (BLENDER=<path> overrides; args: --preview DIR, --verify DIR)
forest-cabin *args:
    "${BLENDER:-/Applications/Blender.app/Contents/MacOS/Blender}" -b --factory-startup --python Examples/Forest/Tools/cabin/build_cabin.py -- {{args}}
    python3 Examples/Forest/Tools/fetch_assets.py --only metas

# Forest unit tests: the controller, the project file and the scene contract (no GPU, no LFS content)
forest-test:
    dotnet test Examples/Forest/Forest.Tests

# Render the Forest's procedural sounds to Examples/Forest/artifacts/audio/*.wav (to listen to) and check their levels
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
    engine/build/brand/app-icon.sh Examples/Neon/Brand neon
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

# The release zips the editor's Download menu fetches, exactly like the publish workflow (version: the engine's, default this engine/ tag)
publish-local version="":
    #!/usr/bin/env bash
    set -euo pipefail
    version="{{version}}"
    if [[ -z "$version" ]]; then version="$(build/engine-version.sh)"; fi
    build/package-example.sh Forest "$version" "{{artifacts}}/release"
    build/package-example.sh Neon "$version" "{{artifacts}}/release"

# Unreleased changes to the state file and milestones (the workflow's state sync)
state-pending:
    bash .agents/mainframe-workflow/scripts/check.sh --pending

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

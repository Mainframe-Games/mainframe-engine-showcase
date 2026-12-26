#!/usr/bin/env bash
# The Forest benchmark (docs/design/forest.md#benchmark): builds Release, flies the benchmark spline at 1920 × 1080 with a
# fixed 60 Hz step and VSync off, prints frame-time percentiles, writes artifacts/forest-bench/<time>.json and compares
# p50/p99 with Examples/Forest/benchmark-baseline.json (fails when more than 10 % slower, or when a frame allocated).
# The 3D view renders at the project's scale (0.75, TAAU; ADR 0174) and the report gives both resolutions; later game
# args win: `--resolution 2560x1440` (the G8e target), `--scale 1` (native).
# `--fullscreen` measures in full screen at the desktop's resolution; `--show-fps` keeps the readout on screen to watch.
# Quiet machine only; the display must be awake. Usage: build/forest-bench.sh [--write-baseline] [game args...]
# With --world as the first argument: the flight over the large land at 26 m/s, 5400 frames (90 s) unless --frames says else, compared with nothing.
# Tiles stream in on worker threads there, as in the game (--async-cells).
set -euo pipefail
world=
if [ "${1:-}" = --world ]; then world=1; shift; fi
repo="$(cd "$(dirname "$0")/.." && pwd)"
# The project, not Forest.slnx: a solution build leaves projects outside it (the engine) in Debug.
dotnet build "$repo/Examples/Forest/Forest.Desktop" -c Release -v q -nologo
bin="$repo/Examples/Forest/Forest.Desktop/bin/Release/net11.0"
mkdir -p "$repo/artifacts/forest-bench"
out="$repo/artifacts/forest-bench/forest-bench-$(date +%Y%m%d-%H%M%S).json"
cd "$bin"
if [ -n "$world" ]; then
  exec dotnet Forest.Desktop.dll --scene Assets/Scenes/world.mfscene --async-cells --fixed-fps 60 --no-vsync --no-log-file \
    ++ --benchmark --resolution 1920x1080 --no-capture --frames 5400 --out "$out" "$@"
fi
dotnet Forest.Desktop.dll --scene Assets/Scenes/forest.mfscene --fixed-fps 60 --no-vsync --no-log-file \
  ++ --benchmark --resolution 1920x1080 --no-capture --out "$out" \
  --baseline "$repo/Examples/Forest/benchmark-baseline.json" "$@"

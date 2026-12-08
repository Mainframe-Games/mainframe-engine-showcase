#!/usr/bin/env bash
# Prints the engine version the games build against: MainframeEngineVersion in Examples/<Game>/Directory.Build.props.
# A showcase release is tagged with it (engine ADR 0289), so it fails when the games differ or name a non-release version.
set -euo pipefail
repo="$(cd "$(dirname "$0")/.." && pwd)"
versions="$(sed -n -E 's|.*<MainframeEngineVersion>([^<]*)</MainframeEngineVersion>.*|\1|p' \
  "$repo"/Examples/{Forest,Neon}/Directory.Build.props | sort -u)"
if [[ ! "$versions" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
  echo "error: the games' MainframeEngineVersion must be one engine release X.Y.Z, found: $(echo $versions)" >&2
  exit 1
fi
echo "$versions"

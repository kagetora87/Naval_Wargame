#!/bin/sh
# Install a finished ship build into its asset folder without overwriting hand-made (pinned) textures
# (shipkit/install.py, docs/workflows/ship-kit.md). Used by every ship's build.sh:
#   sh ../shipkit/install.sh <out_dir> <asset_dir> <name>
# Runs install.py with Blender's own Python ($BLENDER, as build.sh), since python3 can be missing on Windows.
set -e
B="${BLENDER:-/d/Blender/blender.exe}"
run() { if [ -f "$B" ]; then "$B" "$@"; else $B "$@"; fi; }
KIT="$(cd "$(dirname "$0")" && (pwd -W 2>/dev/null || pwd))"
mkdir -p "$2"
O="$(cd "$1" && (pwd -W 2>/dev/null || pwd))"; A="$(cd "$2" && (pwd -W 2>/dev/null || pwd))"
OUT=$(run -b --factory-startup --python "$KIT/install.py" -- "$O" "$A" "$3" 2>&1)
echo "$OUT" | grep -E "^install|^installed|Error|Traceback" || true
echo "$OUT" | grep -q "^installed" || { echo "install failed:"; echo "$OUT" | tail -8; exit 1; }

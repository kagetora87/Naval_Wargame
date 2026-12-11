#!/bin/sh
# Full Type 054B asset build: geometry -> textures -> materials/UV/AO/LOD -> glTF. Usage: ./build.sh [notex]
# BLENDER overrides the Blender binary; in the cloud use the bpy module: BLENDER="python3 ../bpy_cli.py" ./build.sh
set -e
B="${BLENDER:-/d/Blender/blender.exe}"
cd "$(dirname "$0")"
HERE="$(pwd -W 2>/dev/null || pwd)"
OUT=$($B -b --factory-startup --python run_all.py 2>&1); echo "$OUT" | grep -E "TOTAL|Error|Traceback" || true
echo "$OUT" | grep -q "TOTAL TRIS" || { echo "run_all failed:"; echo "$OUT" | tail -15; exit 1; }
[ "$1" = "notex" ] || $B -b --factory-startup --python texgen.py -- "$HERE/tex" 2>&1 | grep -E "DONE|Error|Traceback" || true
$B -b type054b.blend --python finish.py -- "$HERE/out/type054b.gltf" ${AO_SIZE:-4096} ${AO_SAMPLES:-24} 2>&1 | grep -E "AO baked|far tris|EXPORTED|Error|Traceback" || true
A="${INSTALL_TO:-../../../assets/ships/type054b}"
mkdir -p "$A/textures"   # keep the .import files (BC7 settings); new textures get complete BC7 .import files
BLENDER="$B" sh ../shipkit/install.sh out "$A" type054b   # never overwrites pinned (hand-made) textures
echo "installed to assets/ships/type054b"

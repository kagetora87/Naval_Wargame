#!/bin/sh
# Full Sansha maritime militia vessel (FT-18) asset build: geometry -> textures -> materials/UV/AO/LOD -> glTF. Usage: ./build.sh [notex]
# BLENDER overrides the Blender binary; in the cloud use the bpy module: BLENDER="python3 ../bpy_cli.py" ./build.sh
set -e
B="${BLENDER:-/d/Blender/blender.exe}"
# a path with spaces ("C:/Program Files/...") runs quoted; "python3 ../bpy_cli.py" (cloud) runs word-split
run() { if [ -f "$B" ]; then "$B" "$@"; else $B "$@"; fi; }
cd "$(dirname "$0")"
HERE="$(pwd -W 2>/dev/null || pwd)"
OUT=$(run -b --factory-startup --python run_all.py 2>&1); echo "$OUT" | grep -E "TOTAL|Error|Traceback" || true
echo "$OUT" | grep -q "TOTAL TRIS" || { echo "run_all failed:"; echo "$OUT" | tail -15; exit 1; }
# textures only when their scripts changed (tex/.texgen_hash); AO bakes only changed parts (../bakecache.py,
# cache in out/ao_cache; AO_FULL=1 forces a full bake)
TH=$(cat texgen.py mmlib.py tex_src/*.png | sha1sum | cut -c1-16)
if [ "$1" != "notex" ] && [ "$(cat tex/.texgen_hash 2>/dev/null)" != "$TH" ]; then
  TG=$(run -b --factory-startup --python texgen.py -- "$HERE/tex" 2>&1); echo "$TG" | grep -E "DONE|Error|Traceback" || true
  # only mark textures current when texgen finished (a crash used to be skipped silently next run)
  echo "$TG" | grep -q "TEXGEN DONE" && echo "$TH" > tex/.texgen_hash || { echo "texgen failed:"; echo "$TG" | tail -8; exit 1; }
else echo "textures unchanged, texgen skipped"; fi
run -b militia.blend --python finish.py -- "$HERE/out/militia.gltf" ${AO_SIZE:-4096} ${AO_SAMPLES:-64} 2>&1 | grep -E "bakecache|bake device|AO baked|grime|weather:|far tris|EXPORTED|Error|Traceback" || true
A="${INSTALL_TO:-../../../assets/ships/militia}"
mkdir -p "$A/textures"   # keep the .import files (BC7 settings); new textures get complete BC7 .import files
BLENDER="$B" sh ../shipkit/install.sh out "$A" militia   # never overwrites pinned (hand-made) textures
echo "installed to assets/ships/militia"

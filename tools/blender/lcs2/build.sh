#!/bin/sh
# Full LCS 2 asset build: geometry -> textures -> materials/UV/AO/LOD -> glb. Usage: ./build.sh [notex]
set -e
B="/d/Blender/blender.exe"
cd "$(dirname "$0")"
OUT=$("$B" -b --factory-startup --python run_all.py 2>&1); echo "$OUT" | grep -E "TOTAL|Error|Traceback" || true
echo "$OUT" | grep -q "TOTAL TRIS" || { echo "run_all failed:"; echo "$OUT" | tail -15; exit 1; }
[ "$1" = "notex" ] || "$B" -b --factory-startup --python texgen.py -- "D:/Naval Wargame/tools/blender/lcs2/tex" 2>&1 | grep -E "DONE|Error|Traceback" || true
"$B" -b lcs2.blend --python finish.py -- "D:/Naval Wargame/tools/blender/lcs2/out/lcs2.gltf" ${AO_SIZE:-4096} ${AO_SAMPLES:-64} 2>&1 | grep -E "AO baked|far tris|EXPORTED|Error|Traceback" || true
# install into the Godot project (glTF + separate textures, no duplicated embedded images)
A="${INSTALL_TO:-../../../assets/ships/lcs2}"
rm -rf "$A" && mkdir -p "$A/textures"
cp out/lcs2.gltf out/lcs2.bin "$A/" && cp out/textures/*.png "$A/textures/"
echo "installed to assets/ships/lcs2"

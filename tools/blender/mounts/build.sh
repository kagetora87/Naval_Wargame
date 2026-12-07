#!/bin/sh
# Build mount modules: geometry -> shared textures -> materials/UV/AO/far LOD -> glTF, installed into assets/mounts/.
#   ./build.sh [notex] [kinds...]        (default kinds: ram essm mk38 ciws, those with a build_<kind>.py)
# BLENDER overrides the Blender binary; in the cloud: BLENDER="python3 ../bpy_cli.py" ./build.sh
set -e
B="${BLENDER:-/d/Blender/blender.exe}"
cd "$(dirname "$0")"
HERE="$(pwd -W 2>/dev/null || pwd)"
NOTEX=""; [ "$1" = "notex" ] && { NOTEX=1; shift; }
KINDS="${*:-ram essm mk38 ciws}"
[ -n "$NOTEX" ] || $B -b --factory-startup --python texgen.py -- "$HERE/tex" 2>&1 | grep -E "DONE|Error|Traceback" || true
A="${INSTALL_TO:-../../../assets/mounts}"
mkdir -p "$A/textures"
for K in $KINDS; do
  [ -f "build_$K.py" ] || continue
  OUT=$($B -b --factory-startup --python run_mount.py -- $K 2>&1); echo "$K: $(echo "$OUT" | grep -E "TOTAL|Error|Traceback")"
  echo "$OUT" | grep -q "TOTAL TRIS" || { echo "$OUT" | tail -15; exit 1; }
  rm -rf "out/stage/$K"
  $B -b "out/$K/$K.blend" --python finish.py -- "$HERE/out/stage/$K/$K.gltf" ${AO_SIZE:-1024} ${AO_SAMPLES:-48} 2>&1 | grep -E "AO baked|far |EXPORTED|Error|Traceback" || true
  mkdir -p "$A/$K"   # keep the .import files (BC7 settings); only the gltf, bin and pngs are replaced
  cp "out/stage/$K/$K.gltf" "out/stage/$K/$K.bin" "$A/$K/"
done
cp out/stage/textures/*.png "$A/textures/"
echo "installed to assets/mounts"

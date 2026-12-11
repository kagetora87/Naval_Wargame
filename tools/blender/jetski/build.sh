#!/bin/sh
# Jet ski asset build: geometry + textures + AO + far LOD -> glTF, then install into assets/ships/jetski with
# complete BC7 .import files for new textures (existing .import files are kept; tools/godot_imports.py
# fills in a fresh uid, path and dest so a Godot import never rewrites them).
# BLENDER overrides the Blender binary; in the cloud: BLENDER="python3 ../bpy_cli.py" ./build.sh
set -e
B="${BLENDER:-/d/Blender/blender.exe}"
run() { if [ -f "$B" ]; then "$B" "$@"; else $B "$@"; fi; }
cd "$(dirname "$0")"
OUT=$(run -b --factory-startup --python build_jetski.py -- ${AO_SIZE:-1024} ${AO_SAMPLES:-64} 2>&1)
echo "$OUT" | grep -E "TOTAL|TEXGEN|bake device|AO baked|far tris|EXPORTED|Error|Traceback" || true
echo "$OUT" | grep -q "EXPORTED" || { echo "build failed:"; echo "$OUT" | tail -15; exit 1; }
A="${INSTALL_TO:-../../../assets/ships/jetski}"
mkdir -p "$A/textures"
BLENDER="$B" sh ../shipkit/install.sh out "$A" jetski   # never overwrites pinned (hand-made) textures
for f in "$A"/textures/*.png; do
  [ -f "$f.import" ] && continue
  nm=0; case "$f" in *_normal.png) nm=1;; esac
  printf '[remap]\n\nimporter="texture"\ntype="CompressedTexture2D"\n\n[params]\n\ncompress/mode=2\ncompress/high_quality=true\ncompress/lossy_quality=0.7\ncompress/hdr_compression=1\ncompress/normal_map=%s\ncompress/channel_pack=0\nmipmaps/generate=true\nmipmaps/limit=-1\nroughness/mode=0\nprocess/fix_alpha_border=true\nprocess/premult_alpha=false\nprocess/normal_map_invert_y=false\nprocess/size_limit=0\ndetect_3d/compress_to=0\n' "$nm" > "$f.import"
done
if [ ! -f "$A/jetski.gltf.import" ]; then
  grep -vE '^(uid|path|source_file|dest_files)=' ../../../assets/ships/shucha/shucha.gltf.import > "$A/jetski.gltf.import"
fi
python3 ../../godot_imports.py fix "$A"
echo "installed to assets/ships/jetski"

#!/bin/sh
# Shared ship kit build (docs/workflows/ship-kit.md): geometry -> textures (only when texgen changed) -> materials,
# UVs, AO (only changed parts re-baked), weathering, far LOD -> glTF -> install into assets/ships/<ship>.
#   tools/blender/shipkit/build.sh <ship> [notex]
# BLENDER overrides the Blender binary; in the cloud use the bpy module: BLENDER="python3 ../bpy_cli.py"
# (relative to the ship folder). INSTALL_TO overrides the asset folder; AO_SIZE / AO_SAMPLES / AO_FULL=1 as before.
# The Blender MCP blender_build job runs the ship's own build.sh, which calls this.
set -e
SHIP="$1"; [ -n "$SHIP" ] || { echo "usage: build.sh <ship> [notex]"; exit 2; }
KIT="$(cd "$(dirname "$0")" && pwd)"
cd "$KIT/../$SHIP"
B="${BLENDER:-/d/Blender/blender.exe}"
# a path with spaces ("C:/Program Files/...") runs quoted; "python3 ../bpy_cli.py" (cloud) runs word-split
run() { if [ -f "$B" ]; then "$B" "$@"; else $B "$@"; fi; }
HERE="$(pwd -W 2>/dev/null || pwd)"
KITW="$(cd "$KIT" && (pwd -W 2>/dev/null || pwd))"
NAME=$(sed -n 's/^NAME *= *"\(.*\)".*/\1/p' shipcfg.py)
[ -n "$NAME" ] || NAME="$SHIP"
OUT=$(run -b --factory-startup --python run_all.py 2>&1); echo "$OUT" | grep -E "TOTAL|Error|Traceback" || true
echo "$OUT" | grep -q "TOTAL TRIS" || { echo "run_all failed:"; echo "$OUT" | tail -15; exit 1; }
# textures only when their scripts changed (tex/.texgen_hash)
TH=$(cat texgen.py *lib.py 2>/dev/null | sha1sum | cut -c1-16)
mkdir -p tex
if [ "$2" != "notex" ] && [ "$(cat tex/.texgen_hash 2>/dev/null)" != "$TH" ]; then
  TG=$(run -b --factory-startup --python texgen.py -- "$HERE/tex" 2>&1); echo "$TG" | grep -E "DONE|Error|Traceback" || true
  echo "$TG" | grep -q "TEXGEN DONE" && echo "$TH" > tex/.texgen_hash || { echo "texgen failed:"; echo "$TG" | tail -8; exit 1; }
else echo "textures unchanged, texgen skipped"; fi
rm -f "out/$NAME.gltf"
run -b "$NAME.blend" --python "$KITW/finish.py" -- "$HERE" "$HERE/out/$NAME.gltf" ${AO_SIZE:-4096} ${AO_SAMPLES:-64} 2>&1 \
  | grep -E "slots:|bakecache|bake device|AO baked|grime|weather:|far tris|EXPORTED|Error|Traceback" || true
[ -f "out/$NAME.gltf" ] || { echo "finish failed"; exit 1; }
A="${INSTALL_TO:-../../../assets/ships/$NAME}"
BLENDER="$B" sh "$KIT/install.sh" out "$A" "$NAME"

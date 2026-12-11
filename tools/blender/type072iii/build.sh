#!/bin/sh
# Type 072-III Yuting (Emei Shan) asset build with the shared ship kit: tools/blender/shipkit/build.sh (docs/workflows/ship-kit.md).
# Usage: ./build.sh [notex]; BLENDER, AO_SIZE, AO_SAMPLES, AO_FULL, INSTALL_TO as there.
exec sh "$(dirname "$0")/../shipkit/build.sh" type072iii "$@"

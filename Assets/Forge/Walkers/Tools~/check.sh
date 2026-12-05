#!/bin/sh
# Forge.Walkers: the golden check, outside Unity (Node and Mono). From anywhere:
#   sh Assets/Forge/Walkers/Tools~/check.sh <path to the interactions_library repo> [--write-polys]
# 1. walker-gold.mjs runs the web's own JavaScript (PartLib, SpeciesRig, LimbArt, EcologyWalkers.solidDef, SkinLeg, EcologyMaw's body,
#    CreatureBody for 150 frames) and writes what it made to a temp folder. With --write-polys it also rewrites
#    ../Resources/ForgeWalkerPolys.json (do that after the kit's drawings or the roster change).
# 2. Harness.cs, compiled with the real Forge sources, builds the same walkers in C# and prints the largest difference of each kind.
# The folder name ends in ~ so Unity does not import any of this.
set -e
HERE="$(cd "$(dirname "$0")" && pwd)"; F="$(cd "$HERE/../.." && pwd)"; REPO="$1"; OUT="${TMPDIR:-/tmp}/forge-walker-gold"
[ -n "$REPO" ] || { echo "usage: check.sh <interactions_library repo> [--write-polys]"; exit 2; }
mkdir -p "$OUT"
if [ "$2" = "--write-polys" ]; then node "$HERE/walker-gold.mjs" "$REPO" "$F/Data" "$OUT" "$F/Walkers/Resources/ForgeWalkerPolys.json"; else node "$HERE/walker-gold.mjs" "$REPO" "$F/Data" "$OUT"; fi
mcs -langversion:experimental -nowarn:0649,0169,0414 -out:"$OUT/harness.exe" $(find "$F/Core" -name '*.cs') "$F"/Kit/Bake/*.cs "$F/Kit/Data/ForgeData.cs" "$F"/Motion/*.cs \
  "$F/Walkers/WalkerKit.cs" "$F/Walkers/LimbArt.cs" "$F/Walkers/WalkerRig.cs" "$F/Walkers/WalkerRigBuilder.cs" "$F/Walkers/WalkerSkin.cs" "$HERE/Harness.cs"
mono "$OUT/harness.exe" "$F/Data" "$OUT" "$F/Walkers/Resources/ForgeWalkerPolys.json"

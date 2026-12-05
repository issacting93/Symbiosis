#!/bin/sh
# Forge.Maw: the golden check, outside Unity (Node and Mono). From anywhere:
#   sh Assets/Forge/Maw/Tests/Tools~/check.sh <path to the interactions_library repo> [--write-fixtures] [<an NUnit shim .cs>]
# 1. With --write-fixtures, maw-gold.mjs runs the web's own ecology-maw.js and rewrites ../Fixtures/maw.json (do that after the web's Maw changes).
# 2. RigCheck.cs, compiled with the real Forge sources, builds the Maw the way the Unity scene does (the kit data through
#    Forge.Walkers.WalkerRigBuilder) and plays the web's recorded runs on it.
# The NUnit tests themselves (../*.cs) run in Unity's Test Runner, or under mono with a stand-in for nunit.framework.
# The folder name ends in ~ so Unity does not import any of this.
set -e
HERE="$(cd "$(dirname "$0")" && pwd)"; F="$(cd "$HERE/../../.." && pwd)"; REPO="$1"; OUT="${TMPDIR:-/tmp}/forge-maw-gold"
mkdir -p "$OUT"
if [ "$2" = "--write-fixtures" ]; then [ -n "$REPO" ] || { echo "usage: check.sh <interactions_library repo> --write-fixtures"; exit 2; }; node "$HERE/maw-gold.mjs" "$REPO" "$HERE/../Fixtures"; fi
mcs -langversion:experimental -nowarn:0649,0169,0414 -out:"$OUT/rigcheck.exe" $(find "$F/Core" -name '*.cs') "$F"/Kit/Bake/*.cs "$F/Kit/Data/ForgeData.cs" "$F"/Motion/*.cs \
  "$F/Walkers/WalkerKit.cs" "$F/Walkers/LimbArt.cs" "$F/Walkers/WalkerRig.cs" "$F/Walkers/WalkerRigBuilder.cs" "$F"/Maw/Logic/*.cs "$F/Maw/Tests/MawFixtures.cs" "$HERE/RigCheck.cs"
FORGE_MAW_FIXTURES="$HERE/../Fixtures" mono "$OUT/rigcheck.exe" "$F/Data" "$F/Walkers/Resources/ForgeWalkerPolys.json"

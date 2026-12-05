#!/usr/bin/env python3
"""The kit creatures' and plants' fans and rings as single placements, by the web tool's own reading
(world/forges/fish-tool/compose-kit-creature.py placements()), for Forge.Compose's golden test of Layouts.Expand(bestiary: false).
  python3 kit-creatures-expand.py <path to interactions_library> <path to Assets/Forge/Compose/Tests/Fixtures>"""
import sys, os, json, importlib.util
repo, out = sys.argv[1], sys.argv[2]
tool = os.path.join(repo, "world/forges/fish-tool/compose-kit-creature.py")
spec = importlib.util.spec_from_file_location("ckc", tool); m = importlib.util.module_from_spec(spec); spec.loader.exec_module(m)
res = []
for f, k in (("kit-creatures.json", "creatures"), ("kit-plants.json", "plants")):
    for r in json.load(open(os.path.join(repo, "packages/kit/data", f)))[k]:
        res.append({"key": r["key"], "parts": r["parts"], "got": list(m.placements(r))})
json.dump(res, open(os.path.join(out, "kit-creatures.json"), "w"), separators=(",", ":"))
print("kit-creatures.json", len(res), "recipes")

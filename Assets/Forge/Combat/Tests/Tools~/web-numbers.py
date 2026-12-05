#!/usr/bin/env python3
# Forge.Combat tests: the key numbers of each ported pattern, read out of the web page's own code (RUN[id], SETUP[id] and PATTERNS in
# games/the-maw/combat/index.html) by pattern: each entry is a regular expression with one group, matched in that pattern's source.
# The result (Fixtures/web-numbers.json) is what WebNumbersTests holds the PatternDefs to: "D.x" a phase's duration, "N.x" a named
# number, "Reach", "Size". A regex that no longer matches means the page changed: the script fails, and the port needs another look.
#
#   python3 web-numbers.py <repo>/games/the-maw/combat/index.html ../Fixtures/web-numbers.json
import json, re, sys

SRC = open(sys.argv[1], encoding='utf-8').read()
N = r'([0-9.]+)'
WANT = {
 'charge': {'Size': r"id: 'charge'.*?size: " + N, 'N.stalkSpeed': r"hunt\(q, " + N + r" \* u, [0-9.]+, dt\); state\('Stalking'\)", 'N.stalkTurn': r"hunt\(q, [0-9.]+ \* u, " + N + r", dt\); state\('Stalking'\)",
            'N.lockRange': r"d < " + N + r" \* u && q\.t > [0-9.]+\) \|\|", 'N.lockAfter': r"d < [0-9.]+ \* u && q\.t > " + N, 'N.lockAnyway': r"\|\| q\.t > " + N + r"\) \{ q\.st = 'lock'",
            'N.track': r"if \(q\.t < " + N + r"\) q\.ang = wrap", 'N.trackTurn': r"-" + N + r" \* dt, [0-9.]+ \* dt\)\); q\.f\.alert = 1; q\.f\.tuck", 'Reach': r"q\.ang, " + N + r" \* u, [0-9.]+ \* u\); state\('Lock",
            'N.laneHalf': r"q\.ang, [0-9.]+ \* u, " + N + r" \* u\); state\('Lock", 'D.lock': r"if \(q\.t >= " + N + r"\) \{ q\.st = 'charge'", 'N.speed': r"q\.st === 'charge'\) \{ q\.sp = " + N + r" \* u",
            'N.hit': r"d < P\.r \+ " + N + r" \* u\) hurt\(\)", 'D.charge': r"if \(q\.t >= " + N + r"\) \{ q\.st = 'rest'", 'N.drift': r"Math\.max\(0, " + N + r" \* u \* \(1 - q\.t\)\)", 'D.rest': r"if \(q\.t >= " + N + r"\) \{ q\.st = 'stalk'"},
 'rage': {'Size': r"id: 'rage'.*?size: " + N, 'N.brake': r"q\.sp - " + N + r" \* u \* dt", 'N.cool': r"q\.heat - dt \* " + N, 'D.fed': r"state\('Fed'\); if \(q\.t >= " + N, 'N.speedMax': r"Math\.min\(" + N + r" \* u, \(",
          'N.speed0': r"Math\.min\([0-9.]+ \* u, \(" + N + r" \+", 'N.gain': r"\+ " + N + r" \* q\.t\) \* u\)", 'N.turn': r"hunt\(q, sp, " + N + r", dt\)", 'N.heatSpan': r"\(sp / u - [0-9.]+\) / " + N, 'N.hit': r"P\.r \+ " + N + r" \* u && hurt\(\)\) \{ q\.st = 'fed'"},
 'slam': {'Size': r"id: 'slam'.*?size: " + N, 'Reach': r"Rm = " + N + r" \* u", 'N.gap': r"GAP = " + N, 'N.speed': r"hunt\(q, " + N + r" \* u, [0-9.]+, dt\); f\.puff", 'N.turn': r"hunt\(q, [0-9.]+ \* u, " + N + r", dt\); f\.puff",
          'D.walk': r"state\('Closing'\); if \(q\.t >= " + N, 'D.swell': r"if \(q\.t >= " + N + r"\) \{ extra\.push", 'N.ringStart': r"r: " + N + r" \* u, rot: q\.rot", 'N.ringSpeed': r"w\.r \+= " + N + r" \* u \* dt", 'N.ringThick': r"w\.r - " + N + r" \* u\)"},
 'spit': {'Size': r"id: 'spit'.*?size: " + N, 'N.far': r"d > " + N + r" \* u \? a :", 'N.near': r": d < " + N + r" \* u \? a \+ Math\.PI :", 'N.backSpeed': r"\? " + N + r" \* u : [0-9.]+ \* u, [0-9.]+, dt\);\n", 'N.speed': r"\? [0-9.]+ \* u : " + N + r" \* u, [0-9.]+, dt\);\n",
          'N.turn': r"\? [0-9.]+ \* u : [0-9.]+ \* u, " + N + r", dt\);\n", 'N.globSpeed': r"fly = d \* G\(\) / \(" + N + r" \* u", 'N.leadMax': r"P\.walk \* fly, " + N + r" \* u", 'D.circle': r"if \(q\.t > " + N + r"\) \{ seg\('amb'",
          'N.period': r"if \(q\.t >= " + N + r"\) \{ q\.t = 0; const ga", 'N.globLife': r"life: " + N + r" \}", 'N.globR': r"arc\('red', g\.x, g\.y, " + N + r" \* u"},
 'pack': {'Size': r"id: 'pack'.*?size: " + N, 'Reach': r"lead\(" + N + r"\), scat", 'N.scatterSpeed': r"ty = m\.y \+ \(m\.y - P\.y\); sp = " + N + r" \* u", 'N.driver': r"sp = i === 0 \? " + N + r" \* u", 'N.flank': r"sp = i === 0 \? [0-9.]+ \* u : " + N + r" \* u",
          'N.spread': r"\(i - 2\.5\) \* " + N + r" \* u", 'N.arrive': r"ty - m\.y\) < " + N + r" \* u\) m\.turn", 'N.turnIn': r"m\.turn = " + N + r"; \}", 'N.turn': r"seek\(m, tx, ty, sp, " + N + r", dt\)", 'N.hit': r"P\.r \+ " + N + r" \* u && hurt\(\)\) B\.scat", 'D.scatter': r"B\.scat = " + N + r"; \}\);"},
 'blink': {'Size': r"id: 'blink'.*?size: " + N, 'N.stalkSpeed': r"hunt\(q, " + N + r" \* u, [0-9.]+, dt\); f\.cloak = 0", 'N.stalkTurn': r"hunt\(q, [0-9.]+ \* u, " + N + r", dt\); f\.cloak = 0", 'D.stalk': r"if \(q\.t >= " + N + r"\) \{ q\.st = 'fade'",
           'D.fade': r"if \(q\.t >= " + N + r"\) \{ q\.st = 'gone'", 'N.behind': r"P\.x - P\.hx \* " + N + r" \* u", 'N.landR': r"arc\('amb', q\.lx, q\.ly, " + N + r" \* u, 0, TAU\); state\('Gone'", 'D.gone': r"if \(q\.t >= " + N + r"\) \{ q\.st = 'show'",
           'N.face': r"if \(q\.t < " + N + r"\) q\.ang = Math\.atan2", 'Reach': r"lane\('red', q\.x, q\.y, q\.ang, " + N + r" \* u", 'N.laneHalf': r"lane\('red', q\.x, q\.y, q\.ang, [0-9.]+ \* u, " + N + r" \* u", 'D.show': r"if \(q\.t >= " + N + r"\) \{ q\.st = 'bite'",
           'N.speed': r"q\.f\.fade = 1; q\.sp = " + N + r" \* u|f\.fade = 1; q\.sp = " + N + r" \* u", 'N.hit': r"P\.r \+ " + N + r" \* u\) hurt\(\); if \(q\.t >= [0-9.]+\) \{ q\.st = 'stalk'", 'D.bite': r"if \(q\.t >= " + N + r"\) \{ q\.st = 'stalk'", 'N.restart': r"q\.st = 'stalk'; q\.t = " + N},
 'sweep': {'Size': r"id: 'sweep'.*?size: " + N, 'Reach': r"len = " + N + r" \* u", 'N.speed': r"q\.sp = " + N + r" \* u;\n", 'N.rayHalf': r"thick\(c, q\.x, q\.y, x, y, " + N + r" \* u\)", 'N.stop': r"gy - q\.y\) > " + N + r" \* u\)",
           'N.armAfter': r"inside && q\.t > " + N, 'D.wind': r"if \(q\.t >= " + N + r"\) \{ q\.st = 'sweep'", 'D.sweep': r"Math\.min\(1, q\.t / " + N + r"\), a = q\.a0", 'D.spent': r"if \(q\.t >= " + N + r"\) \{ q\.st = 'roll'"},
 'adds': {'Size': r"id: 'adds'.*?size: " + N, 'N.orbit': r"ARENA\(\) \* " + N, 'N.speed': r"Math\.sin\(q\.orb\) \* Rr, " + N + r" \* u", 'N.turn': r"Math\.sin\(q\.orb\) \* Rr, [0-9.]+ \* u, " + N, 'D.drift': r"q\.t > " + N + r" \? \(q\.t",
          'D.bud': r"\(q\.t - [0-9.]+\) / " + N, 'N.period': r"if \(q\.t >= " + N + r"\) \{ q\.t = 0; if \(live", 'N.most': r"live\.length < " + N, 'N.addSize': r"q\.ang \+ Math\.PI, " + N + r" \* u, true", 'N.addLife': r"m\.life = " + N,
          'N.addSpeed': r"hunt\(m, " + N + r" \* u", 'N.addTurn': r"hunt\(m, [0-9.]+ \* u, " + N, 'N.hit': r"distP\(m\.x, m\.y\) < P\.r \+ " + N + r" \* u && hurt\(\)\) \{ m\.hitMe"},
 'dead': {'Size': r"id: 'dead'.*?size: " + N, 'N.armAfter': r"q\.t > " + N + r" && distP\(q\.x, q\.y\) < [0-9.]+ \* u\) \{ q\.st = 'snap'", 'N.trigger': r"distP\(q\.x, q\.y\) < " + N + r" \* u\) \{ q\.st = 'snap'", 'Reach': r"arc\('amb', q\.x, q\.y, " + N + r" \* u",
          'D.snap': r"if \(q\.t >= " + N + r"\) \{ arc\('red'", 'N.offSpeed': r"seek\(q, q\.lx, q\.ly, " + N + r" \* u", 'N.offTurn': r"seek\(q, q\.lx, q\.ly, [0-9.]+ \* u, " + N, 'N.offMost': r"if \(q\.t > " + N + r" \|\|", 'N.arrive': r"q\.ly - q\.y\) < " + N + r" \* u\) \{ q\.st = 'dead'"},
 'gaze': {'Size': r"id: 'gaze'.*?size: " + N, 'Reach': r"Rg = " + N + r" \* u", 'N.turn': r"-" + N + r" \* dt, [0-9.]+ \* dt\)\);\n", 'N.warn': r"soon = q\.t > " + N, 'D.shut': r"if \(q\.t >= " + N + r"\) \{ q\.st = 'open'", 'N.forget': r"q\.see - dt \* " + N,
          'N.see': r"if \(q\.see > " + N + r"\)", 'D.open': r"if \(q\.t >= " + N + r"\) \{ q\.st = 'shut'"},
 'bait': {'Size': r"id: 'bait'.*?size: " + N, 'N.hold': r"Math\.cos\(q\.ang\) \* " + N + r" \* u", 'Reach': r"SNAP = " + N + r" \* u", 'N.touch': r"distP\(w\.x, w\.y\) < " + N + r" \* u", 'D.snap': r"if \(q\.t >= " + N + r"\) \{ arc\('red'",
          'N.moveSpeed': r"seek\(q, q\.lx, q\.ly, " + N + r" \* u", 'N.moveTurn': r"seek\(q, q\.lx, q\.ly, [0-9.]+ \* u, " + N, 'N.moveMost': r"if \(q\.t > " + N + r" \|\|", 'N.arrive': r"q\.ly - q\.y\) < " + N + r" \* u\) \{ q\.st = 'wait'", 'N.wispSize': r"enter\('wisp', q\.x, q\.y, 0, " + N + r" \* u"},
 'alarm': {'Size': r"id: 'alarm'.*?size: " + N, 'N.blink': r"m\.al = " + N, 'N.rest': r"m\.cd = " + N + r"; m\.ox", 'N.relay': r"m\.relay = " + N, 'N.link': r"b: m, t: " + N, 'N.sees': r"distP\(m\.x, m\.y\) < " + N + r" \* u\) fire",
           'N.pass': r"far\(m, n\) < " + N + r" \* u", 'N.comeSpeed': r"seek\(q, q\.ox, q\.oy, " + N + r" \* u", 'N.comeTurn': r"seek\(q, q\.ox, q\.oy, [0-9.]+ \* u, " + N, 'N.wake': r"if \(distP\(q\.x, q\.y\) < " + N + r" \* u\) \{ q\.st = 'chase'",
           'N.spin': r"q\.ang \+ " + N + r" \* dt\); state\('Searching'", 'D.look': r"else if \(q\.t >= " + N + r"\) \{ q\.st = 'home'; q\.t = 0; \} \}\n    else if \(q\.st === 'chase'", 'N.chaseSpeed': r"hunt\(q, " + N + r" \* u, [0-9.]+, dt\); state\('Hunted'",
           'N.chaseTurn': r"hunt\(q, [0-9.]+ \* u, " + N + r", dt\); state\('Hunted'", 'N.hit': r"P\.r \+ " + N + r" \* u && hurt\(\)\) \{ q\.st = 'home'", 'D.chase': r"else if \(q\.t >= " + N + r"\) \{ q\.st = 'home'; q\.t = 0; \} \}\n    else \{",
           'N.homeSpeed': r"seek\(q, q\.hx, q\.hy, " + N + r" \* u", 'N.homeTurn': r"seek\(q, q\.hx, q\.hy, [0-9.]+ \* u, " + N},
 'thief': {'Size': r"id: 'thief'.*?size: " + N, 'N.behind': r"P\.x - P\.vx \* " + N + r" \* u", 'N.tailFar': r"d > " + N + r" \* u \? [0-9.]+ \* u : [0-9.]+ \* u, [0-9.]+, dt\); q\.f\.alert", 'N.tailFast': r"d > [0-9.]+ \* u \? " + N + r" \* u :",
           'N.tailSlow': r"d > [0-9.]+ \* u \? [0-9.]+ \* u : " + N + r" \* u", 'N.tailTurn': r"d > [0-9.]+ \* u \? [0-9.]+ \* u : [0-9.]+ \* u, " + N, 'N.shyRange': r"MOVING\(\) && d < " + N + r" \* u", 'N.shyDot': r"/ \(d \|\| 1\) > " + N,
           'N.shy': r"q\.st = 'flee'; q\.t = 0; q\.shy = " + N + r"; \} \}", 'N.rushSpeed': r"seek\(q, P\.x, P\.y, " + N + r" \* u", 'N.rushTurn': r"seek\(q, P\.x, P\.y, [0-9.]+ \* u, " + N, 'Reach': r"d < P\.r \+ " + N + r" \* u\) \{ EcologySim\.kill",
           'N.shyAfterTheft': r"q\.shy = " + N + r"; \} \}\n    else \{", 'N.fleeFar': r"far = d > " + N + r" \* u", 'N.fleeSpeed': r"Math\.sin\(a\) \* 60 \* u, " + N + r" \* u", 'N.fleeTurn': r"Math\.sin\(a\) \* 60 \* u, [0-9.]+ \* u, " + N,
           'N.food': r"extra\.length < " + N + r" && q\.food", 'N.foodEvery': r"q\.food = " + N + r"; const \[x, y\]", 'N.foodSize': r"Math\.random\(\) \* TAU, " + N + r" \* u, true"},
 # ---- the four laid out in depth (Batch3.cs). Numbers of their SETUP are read too: body() adds SETUP[id] to RUN[id] ----
 'under': {'Size': r"id: 'under'.*?size: " + N, 'Reach': r"RING = " + N + r" \* u", 'N.below': r"FL = " + N, 'N.holeClose': r"1 - h\.t / " + N, 'N.furrowStep': r"q\.tr\[0\]\[1\]\) > " + N + r" \* u", 'N.furrowMost': r"q\.tr\.length > " + N,
           'N.lead': r"leadT\(" + N + r"\); seek", 'N.speed': r"seek\(q, tx, ty, " + N + r" \* u", 'N.turn': r"seek\(q, tx, ty, [0-9.]+ \* u, " + N, 'D.under': r"if \(q\.t >= " + N + r"\) \{ q\.st = 'rise'", 'N.slide': r"ty - q\.y\) < " + N + r" \* u; q\.gx",
           'N.edge': r"m = ARENA\(\) \* " + N, 'D.rise': r"k = q\.t / " + N + r", sl", 'N.slideShare': r"Math\.min\(1, k / " + N + r"\)\), late", 'N.holeWait': r"t: -" + N + r" \}", 'N.bend': r"Math\.sign\(side\) : 0\) \* " + N,
           'N.leap': r"S = len \+ " + N + r" \* u", 'D.breach': r"k = Math\.min\(1, q\.t / " + N + r"\), sH", 'N.hop': r"hop = " + N, 'N.breachSpeed': r"f\.alert = 1 - k; q\.sp = " + N + r" \* u",
           'N.hit': r"distP\(q\.pts\[0\], q\.pts\[1\]\) < P\.r \+ " + N + r" \* u", 'N.upSpeed0': r"hunt\(q, \(" + N + r" \+", 'N.upSpeed1': r"hunt\(q, \([0-9.]+ \+ " + N + r" \*", 'N.upEase': r"1 - q\.t / " + N + r"\)\) \* u",
           'N.upTurn0': r"\)\) \* u, " + N + r" \+ ", 'N.upTurn1': r"\)\) \* u, [0-9.]+ \+ " + N + r" \*", 'D.up': r"if \(q\.t >= " + N + r"\) \{ q\.st = 'dive'", 'D.dive': r"k = Math\.min\(1, q\.t / " + N + r"\), sh",
           'N.diveSpeed': r"q\.sp = " + N + r" \* u; if \(k > 0\.05\)"},
 'plant': {'Size': r"id: 'plant'.*?size: " + N, 'N.below': r"FLz = " + N, 'N.swayX': r"Math\.sin\(g \* 0\.9 \+ q\.ph\) \* " + N + r" \* u", 'N.swayY': r"q\.ph \* 1\.3\) \* " + N + r" \* u", 'N.faint': r"f\.cloak = 0; f\.fade = " + N + r"; f\.alert = 0",
           'N.armAfter': r"q\.t > " + N + r" && distP\(q\.fx, q\.fy\)", 'N.trigger': r"distP\(q\.fx, q\.fy\) < len \* " + N, 'D.tell': r"k = Math\.min\(1, q\.t / " + N + r"\); q\.dir = wrap", 'N.follow': r"- q\.dir\), -" + N + r" \* dt",
           'N.lean': r"stand\(-" + N + r" \* ease\(k\)", 'N.laneHalf': r"lane\('amb', q\.fx, q\.fy, q\.dir, len, " + N + r" \* u", 'D.fall': r"k = Math\.min\(1, q\.t / " + N + r"\), th", 'N.flat': r"Math\.PI / 2 - " + N + r" \+ 0\.32",
           'N.hitAfter': r"if \(th > " + N, 'N.hit': r"q\.pts\[1\]\) < P\.r \+ " + N + r" \* u", 'D.down': r"if \(q\.t >= " + N + r"\) \{ lie\(\)", 'N.away': r"p\.y - P\.y\) > " + N + r" \* u", 'N.besideX': r"q\.gx = n\.x \+ " + N + r" \* u",
           'N.besideY': r"q\.gy = n\.y \+ " + N + r" \* u", 'N.faintest': r"f\.fade = Math\.max\(" + N + r", \(f\.fade", 'N.goSpeed': r"Math\.sin\(q\.ang\) \* len, " + N + r" \* u", 'N.goTurn': r"Math\.sin\(q\.ang\) \* len, [0-9.]+ \* u, " + N,
           'N.arrive': r"ty - q\.gy\) < " + N + r" \* u", 'N.goMost': r"\|\| q\.t > " + N + r"\) rise\(\)", 'D.rise': r"k = Math\.min\(1, q\.t / " + N + r"\); stand\(\(Math",
           'N.spot0': r"r = \(" + N + r" \+ Math\.random\(\) \* [0-9.]+\) \* u, pl", 'N.spot1': r"r = \([0-9.]+ \+ Math\.random\(\) \* " + N + r"\) \* u, pl"},
 'drop': {'Size': r"id: 'drop'.*?size: " + N, 'Reach': r"arc\('amb', q\.lx, q\.ly, " + N + r" \* u", 'N.above': r"TWR\.zTop \* t - " + N + r" \* EcologySim", 'N.hangGrav': r"hang3\(q, q\.hx, q\.hy, top, " + N + r", dt, sway\)",
          'N.armAfter': r"q\.t > " + N + r" && distP\(q\.hx, q\.hy\)", 'N.trigger': r"distP\(q\.hx, q\.hy\) < " + N + r" \* u", 'N.lead': r"leadT\(" + N + r"\); \} \}", 'N.tellGrav': r"hang3\(q, q\.hx, q\.hy, top, " + N + r", dt, \[-Math",
          'N.swing': r"-Math\.cos\(a\) \* " + N, 'D.tell': r"if \(q\.t >= " + N + r"\) \{ q\.st = 'fall'", 'D.fall': r"k = Math\.min\(1, q\.t / " + N + r"\), e = k \* k", 'N.fallSpeed': r"0, dt\); q\.sp = " + N + r" \* u",
          'N.downGrav': r"hang3\(q, q\.cx, q\.cy, low, " + N, 'D.down': r"if \(q\.t >= " + N + r"\) \{ q\.st = 'climb'", 'N.foot': r"\(q\.hx - TWR\.x\) \* " + N, 'N.footNear': r"d > " + N + r" \* u0",
          'N.climbSpeed': r"Math\.min\(d, " + N + r" \* u \* dt\)", 'N.climbRate': r"q\.cz -= " + N + r" \* t \* dt", 'N.wallSpeed': r"q\.sp = " + N + r" \* u; if \(q\.cz <= top\)", 'N.rim': r"r = TWR\.r \* " + N, 'N.rimOut': r"r = TWR\.r \* [0-9.]+ \+ " + N},
 'cloak': {'Size': r"id: 'cloak'.*?size: " + N, 'Reach': r"q\.ang, " + N + r" \* u, [0-9.]+ \* u\); state\('It shows", 'N.laneHalf': r"q\.ang, [0-9.]+ \* u, " + N + r" \* u\); state\('It shows", 'N.rustle': r"p\.y - q\.y\) < " + N + r" \* u",
           'N.brush': r"Math\.cos\(q\.ang\) \* " + N + r" \* dt", 'N.wakeLife': r"if \(w\.t > " + N, 'N.lean': r"q\.x - P\.x\) \+ " + N + r" \* q\.dir; seek", 'N.circle': r"P\.x \+ Math\.cos\(a\) \* " + N + r" \* u",
           'N.seenSpeed': r"Math\.sin\(a\) \* 115 \* u, " + N + r" \* u, [0-9.]+, dt\); state\('In plain sight'", 'N.turn': r"Math\.sin\(a\) \* 115 \* u, [0-9.]+ \* u, " + N + r", dt\); state\('In plain sight'",
           'D.seen': r"if \(q\.t >= " + N + r"\) \{ q\.st = 'melt'", 'D.melt': r"k = Math\.min\(1, q\.t / " + N + r"\), a = Math", 'N.meltSpeed': r"Math\.sin\(a\) \* 115 \* u, " + N + r" \* u, [0-9.]+, dt\); f\.cloak = k",
           'N.unseen': r"f\.cloak = 1; f\.fade = " + N, 'N.behind': r"P\.x - P\.vx \* " + N + r" \* u", 'N.stalkSpeed': r"P\.vy \* 40 \* u, " + N + r" \* u", 'N.stalkTurn': r"P\.vy \* 40 \* u, [0-9.]+ \* u, " + N,
           'N.wakeEvery': r"\(q\.wt \+= dt\) > " + N, 'N.showWithin': r"\(d < " + N + r" \* u && q\.t > ", 'N.showAfter': r"\(d < [0-9.]+ \* u && q\.t > " + N, 'N.stalkMost': r"\|\| q\.t > " + N + r"\) \{ q\.st = d <",
           'N.showNear': r"q\.st = d < " + N + r" \* u \?", 'N.face': r"if \(q\.t < " + N + r"\) q\.ang = Math\.atan2", 'D.show': r"if \(q\.t >= " + N + r"\) \{ q\.st = 'bite'", 'N.speed': r"f\.fade = 1; q\.sp = " + N + r" \* u",
           'N.hit': r"P\.r \+ " + N + r" \* u\) hurt\(\); if \(q\.t >= [0-9.]+\) \{ q\.st = 'seen'", 'D.bite': r"hurt\(\); if \(q\.t >= " + N + r"\) \{ q\.st = 'seen'", 'N.plants': r"for \(let i = 0; i < " + N + r"; i\+\+\) \{ const a = i \* 2\.4"},
}
SHELL = {'MawPace': r"MAW_PACE = " + N, 'Hitstop': r"impact\.stop = RM \? 0 : " + N, 'Safe': r"score\.safe = " + N + r"; impactStart", 'SafeAtStart': r"score\.safe = " + N + r"; score\.eaten", 'Arena': r"ARENA = \(\) => " + N + r" \* u0",
         'Frame1': r"toggle\('imp1', !RM && t < " + N, 'Frame2': r"t >= 0\.05 && t < " + N, 'LinesEnd': r"if \(t > " + N + r" \|\| fx\._clear\)", 'KnockEnd': r"if \(RM \|\| t > " + N + r"\) return \[0, 0\]", 'Push': r"\* e \* " + N + r" \* u0, w =", 'Shake': r"\* e \* " + N + r" \* u0, w2",
         'Lines': r"for \(let i = 0; i < " + N + r"; i\+\+\) \{ const r = Math\.sin\(impact\.seed", 'ArenaEdge': r"ARENA\(\) \* " + N + r", 0, TAU, true\)", 'AutoA': r"const A = " + N + r" \* u0, tx = C \+ A", 'AutoNear': r"if \(d < " + N + r" \* u0\) pad\.autoT",
         'EnterAt': r"Math\.cos\(a\) \* ARENA\(\) \* " + N, 'StackTurn': r"a = a0 \+ n \* " + N, 'MaxBend': r"maxBend = " + N, 'PlayerR': r"P\.r = v\.len \* " + N,
         'TowerUp': r"sim\.bounds\.h / 2 - " + N + r", r:", 'TowerR': r", r: " + N + r", zTop", 'TowerTop': r"zTop: " + N, 'Floor': r"FLOOR = " + N, 'FloraAlpha': r"EcologyRender\.lines\(R, opt, floraArt, " + N}

def body(pid):
    m = re.search(r"\n  " + pid + r"\(dt\) \{", SRC)
    if not m: sys.exit('no RUN.' + pid)
    end = SRC.find("\n  // ", m.end())
    if end < 0: end = SRC.find("\n};", m.end())
    head = re.search(r"\{ id: '" + pid + r"'.*", SRC).group(0)
    # SETUP[id], when it has one: "  id(...) {" not taking dt, and the lines indented under it
    st = re.search(r"\n  " + pid + r"\((?!dt\))[^)\n]*\) \{[^\n]*(?:\n    [^\n]*)*", SRC)
    return head + "\n" + SRC[m.start():end] + (st.group(0) if st else '')

out = {'about': 'numbers read out of games/the-maw/combat/index.html by Tools~/web-numbers.py', 'patterns': {}, 'shell': {}}
bad = []
for pid, want in WANT.items():
    src = body(pid); got = {}
    for key, rx in want.items():
        m = re.search(rx, src, re.S)
        if not m: bad.append(pid + '.' + key); continue
        got[key] = float(next(g for g in m.groups() if g is not None))
    out['patterns'][pid] = got
for key, rx in SHELL.items():
    m = re.search(rx, SRC, re.S)
    if not m: bad.append('shell.' + key); continue
    out['shell'][key] = float(m.group(1))
if bad: sys.exit('no match: ' + ', '.join(bad))
json.dump(out, open(sys.argv[2], 'w'), indent=1)
print(sum(len(v) for v in out['patterns'].values()), 'pattern numbers,', len(out['shell']), 'of the shell')

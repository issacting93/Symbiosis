# The diet layer: "you are what you ate"

Pure C# (assembly Forge.Sim, no engine references). A port of the web's `packages/ecology/ecology-diet.js`, plus the
tank extras the web page ran beside it (evolutions, carcasses, riders). The numbers below are the ones the code reads
from `Data/ecology/foodweb.json`; change them there, or on `DietLayer.Rules` for one run.

## Turning it on

```csharp
var eco  = EcologyData.FromJson(foodwebText, key => speciesText(key));
var world = new World(eco, TankConfig.Combat(), seed);
world.Populate(eco.Desired(220));
var diet = DietLayer.Attach(world, DietData.FromJson(foodwebText, eco), innerHost);   // innerHost: the Maw's / player's host, or null
diet.SetPods(xs, ys, n);                    // optional: the pod chain
// every frame:
world.Step(dt); diet.Step(dt);
// read world.Events and diet.Events[0 .. diet.EventCount], then world.ClearEvents(); diet.ClearEvents();
```

`Attach` makes `world.Host` and `world.Hooks` the diet's `DietHost`. It sits in front of `innerHost`: the inner host is
synced first and is asked everything the diet does not answer (bites of the Maw, targets, struggles); if it implements
`IStepHooks` it hears meals, upkeep and births too. Player: `diet.SetMine(slot)`, `Steer`, `Dash`, `Depth`, `Hunt`,
`TakeTrait`, `TakeFrame`, `Pass`, `StartRun`. A body the diet should weigh by its real length or jaw (the Maw): set
`diet.LenOf[slot]`, `diet.JawOf[slot]`. Levels: `diet.Levels = new DietLevels(diet.Rules)`.

## The rules as they are in the code

**Record.** Each creature has a gut (its last 12 meals, by species), mass, tier, frame, up to 2 traits, energy.
A species that hunts starts with 5 to 10 meals from its own menu already in its gut (45% of them one favourite), and
sees 1.5x further. A newborn copies a random living one of its species: gut, frame, each trait with 85% chance, and
15% of the time one gut meal is dropped. So lineages drift.

**Size.** A meal adds the prey species' size to mass: small 1, mid 2, large 3 (cap 45). Tier comes from mass: Small
from 0, Mid from 10, Large from 25. Species start at 2 / 14 / 30. Each tier above or below a species' own changes its
drawn scale by 20%, and with it its body weight (length cubed) in the food web.

**Energy and upkeep.** Only hunters pay (species with a menu or a sting, and the one played by hand). Upkeep =
tier base (2 / 5 / 12) x frame x each trait x 1.5 with a parasite. Energy drains at upkeep x 0.25 / 60 per second;
a meal gives 3 x the prey's size (cap 12); a meal's rest is cut to 0.4. At zero energy the creature loses 6 mass
(and its tier, if it crosses 10 or 25) and energy goes back to 5. Examples: a small shoaler burns 0.005/s (40 min
on a full tank); a large winged hunter 0.08/s (150 s); the same with plate 0.096/s (125 s).

**Frames** (how it moves; a creature has one). Five of the twelve gut meals moving one way offer that frame.
What a species counts as: wing (swift, moth, dragon, worm, eye-wing ...), leg (plated-scavenger, carapace-strider,
puffer, fin-puffer), claw (pincer, the pearl centipedes), everything else shoal.

| frame | upkeep | what taking it changes (upkeep and pod-cracking apply to a species born with it too) |
|---|---|---|
| shoal | x0.6 | schools |
| wing | x1.6 | lives near the surface (depth 0.03-0.4), speed x1.15, glides |
| leg | x0.8 | walks the floor (0.7-1), stop-and-go; eats only what is at depth 0.6 or lower unless it has a harpoon; cracks pods |
| claw | x0.7 | floor band (0.6-0.97), slow to wander, gets a leap dash if it has no dash; takes prey nearer its own weight (see web); cracks pods |

**Traits** (two slots). Three of the twelve gut meals carrying a trait offer it. A trait is shed the moment none of
its prey is left in the gut, or the frame/tier stops fitting. (So a trait given by hand to a creature that has not
eaten its prey is shed at once.)

| trait | from eating | upkeep | effect | limits |
|---|---|---|---|---|
| harpoon | strike-lance and the lance swifts/monarch | x1 | speed x0.85. Stands still 0.6 s to aim, hits 75% within 5.5 body lengths: a lighter target is reeled in for 1.5 s, a heavier one tows it for 4 s. 4 s to reload, 2 s after a miss. Lets a leg frame reach above the floor | not on a shoal frame |
| plate | plated-scavenger, carapace-strider, pearl hundred-worm, plated angler | x1.2 | speed x0.8; twice as likely to twist out of a mouth; counts twice as heavy in the web; snaps harpoon lines | not on a shoal frame |
| puff | puffer, fin-puffer | x1 | puffs up when threatened: cannot be swallowed by anything under twice its length. Puffed up it burns energy 3x | |
| sting | siphon, chain-colony, jelly | x1 | speed x0.75; a bite on it fails, the biter is stung and leaves it alone 4 s | |
| lure | angler, moth | x1 | draws creatures of other species up to 0.6 of its length, within 3.5 body lengths, toward its head | |
| cloak | frond-serpent, rogue | x1 | cannot be eaten while moving slower than 0.45 x the base size | |
| leap | pincer, pearl centiwyrm | x1 | a chase dash: range 2.2 lengths, speed x2.8, 0.45 s, every 3 s | only on leg or claw |
| hitch | leech | x1 | rides beside the nearest creature over twice its length (within 8 lengths) | only while Small |
| shoal | koi, swift | x1.3 | schools; when eaten, its gut and traits pass to the nearest of its kind | not when Large |

**Rivals choose** 2 to 6 seconds after something is offered: the best-supported trait if a slot is free (if full,
25% of the time it replaces their oldest trait); otherwise half the time the best-supported frame; otherwise they
pass until their gut changes. The one played by hand is never chosen for.

**Who eats whom.** Hand-written species menus still hold, as exceptions. On top, any species whose menu is more than
wisps eats by body: prey between 2 and 100 times lighter (weight = length cubed, so 1.26 to 4.6 times shorter).
Plated prey needs a hunter twice as heavy again. A claw frame divides the ratio by 0.6 (prey from 1.2 times lighter).
Prey more than 100 times lighter is only food for grazers/spin-catchers, or if it schools. Then the diet's own
conditions: nothing eats above its tier; prey two tiers down is ignored unless it schools (or the eater grazes);
leg-bound, cloaked and puffed-up rules as above. Prey flee whatever could eat them by the same measure (not the
player, unless `FearMine`). The one played by hand eats by body and those conditions alone, whatever its species.

**Pods and parasites.** A crawler (leg or claw frame, depth below 0.75) that stays within reach of a sealed pod for
1.2 s cracks it: +2 energy for the crawler, 3 spores, and the pod reseals after 22 s. Spores drift up for 16 s. A
Small or Mid creature without a parasite that touches one is infested if its energy is under 9 (the player always).
A parasite: one trait slot gone (the last trait taken is lost if it no longer fits), upkeep x1.5, speed x1.2, and a
steady tug toward the nearest pod. It leaves after 30 s, after 3 meals, or (player) after 3 dashes, letting out 2
spores where the host is. Dash: 0.55 s burst, 2.5 s cooldown, 0.5 energy.

**Evolutions (the tank's, on with or without the diet).** They go by the tank's meal count: every swallow, every
catch (even one that escapes) and every carcass. wisp 1 -> swift 8 -> koi 12 -> manta or hunter; puffer 10 -> siphon;
pincer 10 -> angler 10 -> rogue; strike-lance 8 -> angler; chain-colony 6 -> siphon; serpent 10 -> eel; jelly 10 -> manta.
Evolving: meals reset, x1.08 scale, and one of the old species is born 4-10 s later. At the end of a chain (manta 10,
hunter 8, rogue 8, eel 10, dragon 12) the creature dies, leaves a carcass for 20 s, and 2-4 of the smallest species are
born. Scavengers (wisp, pincer, carapace-strider, plated-scavenger) eat carcasses: one tank meal each.

**A run.** Won at tier Large with 2 traits (the Maw: 4 parts). Lost if eaten, or if energy runs out at mass 0.

**Levels (the Maw's, `DietLevels`).** Each meal of the player is stocked (last 8) and counts 1. A level needs
2 meals, then 3, 4 ... (2 + levels so far). Each level owes exactly one part, picked from the species in stock
(newest first, up to 6); that meal is spent.

## Trade-offs worth designing around

- Size is a bet: Large costs 6x the upkeep of Small and loses the hitch and shoal traits, but only a Large body
  finishes a run, and a heavier body opens heavier prey.
- Wing is the costliest frame and shoal the cheapest, but shoal bars harpoon and plate.
- Plate + harpoon is impossible to hold cheaply: both bar the shoal frame, plate costs 20% more, both slow you.
- Traits are rented, not owned: keep one of its prey in every twelve meals or lose it. Two traits need two diets.
- Leg and claw frames are the only way to crack pods (+2 energy each), and they stand where the spores come out.
- A parasite costs a slot and half again the upkeep but makes the host 20% faster: three quick meals clear it.
- Evolution counts catches, not kills, so a clumsy hunter still moves up its chain, and ends it sooner.

## What is here and what is not

Ported: records, tiers, frames, traits and their limits, offers and shedding, rivals' choices, inheritance, energy
and starvation, the body web's row columns, sting, harpoon, hitch, lure, pods/spores/parasites, the player's steer,
dash, depth, hunt and run, the atlas, evolutions, carcasses, riders, the Maw's level bookkeeping, events.
Not ported: event text, the body effects' drawing, the web's walkers ("guests" are honoured but no walker exists
here), the Maw itself, the habitat and director (hooks.place, lowland), and the web renderer's habit of re-sorting
the creature list every frame.

Tests: `Tests/EditMode/Sim/Diet*.cs`; fixtures `Tests/EditMode/Fixtures/diet-*.json`, made by `~gen/diet-gold.js`.

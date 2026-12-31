# How the seeds were found and the maps drawn

The island, its structures and the items in its chests follow from one number, the seed. (Item amounts and powerups do not.) So the plan was: read how the game builds a world, repeat that outside the game, check it against real worlds, then run it on every seed.

## 1. Reading the game

Muck is a Unity 2019.4 game on Mono, so `Assembly-CSharp.dll` decompiles to readable C# (ILSpy does this). That gives the algorithms. The numbers they use (noise settings, height curve, spawn chances, loot tables, collider shapes) are in the Unity asset files. [`extract.py`](../extract.py) reads those with UnityPy and writes `data.json`.

`data.json` is not in this repository because it comes from the game. You make it from your own copy.

## 2. From lobby text to seed

If the text is a whole number that fits in 32 bits, it is the seed. Anything else, such as `osaka` or `-457.87`, goes through .NET's string hash. Capital letters and spaces count.

`N` and `-N` are different worlds, because the terrain and each structure use the seed plus an offset. They do share what is rolled from the bare seed: `ConsistentRandom` ignores the sign, so both have the same chief chest items.

## 3. Repeating the world generation

The random generator is `ConsistentRandom`, a copy of .NET's `System.Random`. Each generator takes the next offset and creates its own `ConsistentRandom(seed + offset)`:

| Offset | Generator | Offset | Generator |
|---|---|---|---|
| 0 | boat | 14, 15 | loose rocks, mushrooms |
| 1 | caves | 16 | powerup chests |
| 2 | guardians | 17 | shrines and boss shrines |
| 3 | camps (4: their woodmen) | 18 | carts |
| 5 to 8 | trees, birch, fir, oak | 19 | huts |
| 9 | rocks | 20 | dark oak |
| 10 to 13 | iron, gold, mithril, adamantite | 21, 22 | coal, obamium |
| | | 23 | Billy |

The chief chest uses the bare seed, which is why every chief chest in a world holds the same items. Offsets 3, 17, 18 and 19 are confirmed by the game's log. Offsets 0, 1 and 2 are confirmed by seeds that players described. The ore and tree offsets are inferred from the order in the scene and are not confirmed.

**Terrain.** The map is 241 by 241 points, 12 units apart. Height is layered Perlin noise, scaled so the lowest point of the map is 0 and the highest is 1, minus a falloff that sinks the edges, then passed through a height curve and multiplied by 100. The water surface is at 9.29. The game counts everything below 14 as water, 14 to 17 as sand and the rest as grass.

**Structures.** Caves, guardians, camps and Billy pick a random point within 868 units of the centre on each axis, drop a ray onto it, and accept it if it is grass and no steeper than 15 degrees. They try again until they have enough or run out of attempts:

- Caves and camps: at most 3, at least 1. After 6 attempts, the next accepted spot is the last one, so an island with little flat grass gets fewer. In 20,000 random seeds, 89.5% had three camps, 8.9% had two and 1.6% had one.
- Guardians: always 5, in the order red, yellow, green, blue, pink.
- Shrines, carts and huts get a fixed number of attempts and skip the slope check.

**Camps.** Every camp object goes on a circle 80 units from the camp's centre. If the spot is lower than 14 (sea or beach) or on a tent, the object is skipped. This also happens to the chief chest: 9.9% of camps have none.

**Boat.** From a random direction at the edge of the map, a ray goes towards the centre just above the water. The boat goes where it first meets land.

**Spawn.** A random point within 1100 units of the centre. If that point counts as water, the spawn is the centre of the map. Each player then lands up to 50 units from it.

### Details that matter

Small things decide whether a structure's spot is accepted, and one different decision changes every later draw.

- Mono computes `float` expressions in double precision and rounds when it stores them. Rounding in other places moves the terrain by a tiny amount, which is enough to flip some decisions.
- Later rays can hit what is already there: the boat, caves and tents. Their collider shapes are needed.
- Objects in a camp are placed and turned in the same frame, but the physics engine does not see the turn until later. For the next rays, a tent still has its first orientation.
- `Chest.InitChest` picks a free slot with `list.Remove(n)`, which removes the value `n`, not the item at position `n`. A later item can land on an earlier one and erase it. That is why some chests show fewer items than were rolled, or nothing.

The exact version is in [`World.cs`](../sim/World.cs), with the generator, noise and curve in [`Core.cs`](../sim/Core.cs).

## 4. Checking it

[`tests/test.py`](../tests/test.py) repeats these checks:

1. **The game's log.** Muck logs how many of each camp object it placed out of how many it wanted, for example `spawned 3 / 5`. That is 21 pairs per world, plus counts of shrines, carts and huts. Logs from three seeds (393429483, 610326488 and 712981664) match completely, including two camps without a chief chest. The log does not name chest items, but it does show damage. In four runs of 610326488, hits of more than 100 damage start right after the first cave's two chests are opened. That fits the Night Blade predicted there (130 attack), and no ordinary weapon hits that hard.
2. **A second implementation**, written from the decompiled code without looking at the first. On four seeds the loot is the same and positions differ by less than 0.05 units.
3. **Seeds published by players.** 75 of 83 descriptions match. Vague words such as "near" are not tested, distances and items are. Of the 8 that do not match, 5 come from one list of "three Chiefs Spears" seeds. The item is right in all of them, but the simulator places fewer than three chief chests. Only 65.6% of worlds have three, so that list probably assumed three.

One player's in-game map (seed -1570682028) was also compared by eye with the simulated one. Coastline, spawn, boat and camps line up.

## 5. Searching every seed

Simulating one world exactly takes about a millisecond, so all 4.29 billion would take about 50 days of processor time. Three steps cut that down.

**Test the loot with arithmetic.** `System.Random` is linear: draw number *i* for seed *x* is always `(A[i]·|x| + B[i]) mod (2^31 − 1)`, with constants that depend only on *i*. "Does this chest roll a Night Blade?" becomes one multiplication and one comparison. For consecutive seeds it is only an addition, so millions of seeds are tested per second. Chief chests use the bare seed, so the Chiefs Spear is one fixed draw. A cave chest's draw number depends on how many spots were rejected before the cave, so each possibility up to four rejected spots is tested separately.

**Screen what is left.** Whether the weapon is close to spawn, and whether the guardians, a cave and the boat could be close too, mostly follows from random draws that need no terrain. Seeds that pass get an approximate world ([`Approx.cs`](../sim/Approx.cs)). The slow part of terrain is finding its lowest and highest point, because every height depends on them. The screen estimates both from a coarse grid and computes only the heights it needs. It agrees fully with the exact world for 827 of 1000 seeds.

**Do the finalists exactly.** The survivors get the exact world and a real walking route ([`Exact.cs`](../sim/Exact.cs)).

| Search | Worlds screened | Kept | With a full route | Time |
|---|---|---|---|---|
| Night Blade within 200 units, rough route under 2400 | 2,321,689 | 3,781 | 3,663 | 13 min |
| Chiefs Spear within 200 units, rough route under 1330 (2600 with a blade as well) | 12,899,058 | 37 | 36 | 20 min |

## 6. Routes

The route goes from spawn to the weapon, then to the five guardians and a cave with at least 3 ruby nodes in whatever order is shortest, then to the boat. That covers the hardest parts of the ship repair: five gems and rubies.

Distances are walking distances on the height grid (Dijkstra). Ground steeper than 50 degrees is blocked, uphill costs extra and water counts double. All orders of the six middle stops are tried.

## 7. Maps

[`map.py`](../map.py) draws one SVG from the exact world. It colours the height grid by the game's own water, sand and grass levels, adds hill shading, and draws the walking route with numbered stops. Label positions are chosen by trying places around each marker until one is free. North is up, as on the in-game map. The JPG files in [`maps/`](../maps) are browser screenshots of those SVG files.

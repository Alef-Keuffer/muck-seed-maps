# How the seeds were found and the maps drawn

The island, its structures and the items in its chests follow from one number, the seed. (Item amounts and powerups do not.) So the plan was: read how the game builds a world, repeat that outside the game, check it against real worlds, then run it on every seed.

## 1. Reading the game

Muck is a Unity 2019.4 game on Mono, so `Assembly-CSharp.dll` decompiles to readable C# (ILSpy does this). That gives the algorithms. The numbers they use (noise settings, height curve, spawn chances, loot tables, collider shapes) are in the Unity asset files. [`extract.py`](../extract.py) reads those with UnityPy and writes `data.json`.

`data.json` is not in this repository because it comes from the game. You make it from your own copy.

## 2. From lobby text to seed

If the text is a whole number that fits in 32 bits, it is the seed. Anything else, such as `osaka` or `-457.87`, goes through .NET's string hash. Capital letters and spaces count.

`N` and `-N` are different worlds on the same island. The terrain, the boat and the chief chest items use the bare seed, and `ConsistentRandom` ignores its sign. Caves, camps and guardians use the seed plus an offset, so they are somewhere else. The spawn point uses the bare seed in Unity's own generator, which does not ignore the sign, so it usually differs too. In about 1 of 7 pairs both points land in water, and both worlds spawn at the centre.

## 3. Repeating the world generation

The random generator is `ConsistentRandom`, a copy of .NET's `System.Random`. Each world generator takes the next offset, except the apple generator, which always uses 0. Structures draw from their own `ConsistentRandom(seed + offset)`. Trees, ores, pickups and powerup chests draw from `ConsistentRandom(seed)` and use the offset only for the noise map that says where they grow.

| Offset | Generator | Offset | Generator |
|---|---|---|---|
| 0 | boat | 14, 15 | loose rocks, mushrooms |
| 1 | caves | 16 | powerup chests |
| 2 | guardians | 17 | shrines and boss shrines |
| 3 | camps (4 is reserved for their woodmen, but unused) | 18 | carts |
| 5 to 8 | trees, birch, fir, oak | 19 | huts |
| 9 | rocks | 20 | dark oak |
| 10 to 13 | iron, gold, mithril, adamantite | 21, 22 | coal, obamium |
| | | 23 | Billy |

The chief chest uses the bare seed, which is why every chief chest in a world holds the same items. Offsets 3, 17, 18 and 19 are confirmed by the game's log. Offsets 0, 1 and 2 are confirmed by seeds that players described. The ore and tree offsets follow from the order of the generators in the scene. Ore and tree positions have not been compared with the game.

**Terrain.** The map is 241 by 241 points, 12 units apart. Height is layered Perlin noise, scaled so the lowest point of the map is 0 and the highest is 1, minus a falloff that sinks the edges, then passed through a height curve and multiplied by 100. The water surface is at 9.29. The game counts everything below 14 as water, 14 to 17 as sand and the rest as grass.

**Structures.** Caves, guardians, camps and Billy pick a random point within 868 units of the centre on each axis, drop a ray onto it, and accept it if it is grass and no steeper than 15 degrees. They try again until they have enough or run out of attempts:

- Caves and camps: at most 3, at least 1. After 6 attempts, the next accepted spot is the last one, so an island with little flat grass gets fewer. In 300,000 random seeds, 89.7% had three camps, 8.8% had two and 1.5% had one.
- Guardians: always 5, in the order red, yellow, green, blue, pink.
- Shrines, carts and huts get a fixed number of attempts and skip the slope check.

**Camps.** Every camp object goes to a random point on a sphere of radius 80 around the camp's centre, dropped to the ground, so it ends up 0 to 80 units away (usually 40 to 80). If the spot is lower than 14 (the sea and the lowest strip of shore) or on a tent that is already there, the object is skipped. The chief chest comes first, so only the tents of another camp can block it. 9.9% of camps have no chief chest.

**Boat.** From a random direction at the edge of the map, a ray goes towards the centre just above the water. The boat goes where it first meets land, even if that is a strip less than a unit wide.

**Spawn.** A random point within 1100 units of the centre. If that point counts as water, the spawn is the centre of the map. Each player then lands up to 50 units from it. (In Versus mode, players start at separate places that the seed does not decide.)

### Details that matter

Small things decide whether a structure's spot is accepted, and one different decision changes every later draw.

- Mono computes `float` expressions in double precision and rounds when it stores them. Rounding in other places moves the terrain by a tiny amount, which is enough to flip some decisions.
- Later rays can hit what is already there: the boat, caves and tents. Their collider shapes are needed. A guardian can stand on the boat this way.
- Objects in a camp are placed and turned in the same frame, but the physics engine does not see the turn until later. For the next rays, a tent still has its first orientation.
- `Chest.InitChest` picks a free slot with `list.Remove(n)`, which removes the value `n`, not the item at position `n`. A later item can land on an earlier one and erase it. That is why some chests show fewer items than were rolled. An empty chest is one that rolled nothing, which happens to 16% of cave chests.

The exact version is in [`World.cs`](../sim/World.cs), with the generator, noise and curve in [`Core.cs`](../sim/Core.cs).

## 4. Checking it

[`tests/test.py`](../tests/test.py) repeats these checks:

1. **The game's log.** Muck logs how many of each camp object it placed out of how many it wanted, for example `spawned 3 / 5`. That is 7 pairs per camp, plus counts of shrines, carts and huts. Logs from three seeds (393429483, 610326488 and 712981664) match completely, including two camps without a chief chest. The log does not name chest items, but it does show damage. In four runs of 610326488, hits of more than 100 damage start right after the first cave's two chests are opened. That fits the Night Blade predicted there (130 attack). Nothing else a player could have that early hits that hard: even a Mithril Sword (35 attack) reaches only 84 with a critical hit.
2. **A second implementation** of the placement and loot rules, written from the decompiled code without looking at the first. It takes its terrain from the game's own noise code and reads the same `data.json`. On four seeds the loot is the same and positions differ by less than 0.05 units. Only its output is included, in [`tests/independent.json`](../tests/independent.json).
3. **Seeds published by players.** 85 of 95 descriptions match. They are the ones with something to check: an item, a distance, or what stands on the boat. A stated distance may be off by 60 units because players measured from where they stood (the seven we have agree within 18), and "next to" means within 150 units. Of the 10 that do not match, 5 come from one list of "three Chiefs Spears" seeds. The item is right in all of them, but the simulator places fewer than three chief chests. Only 65.6% of worlds have three, so that list probably assumed three.

One player's in-game map (seed -1570682028) was also compared by eye with the simulated one. Coastline, spawn, boat and camps line up.

## 5. Searching every seed

The search looks for worlds where the whole route (section 6) is under 1700 units in straight lines, with the weapon in any cave or any camp. Simulating one world exactly takes about a millisecond, so all 4.29 billion would take about 50 days of processor time. Two rough filters cut that down ([`Approx.cs`](../sim/Approx.cs)).

| Step | Seeds left |
|---|---|
| All seeds | 4,294,967,295 |
| 1. Random draws only | 1,170,279,572 |
| 2. Approximate world | 75,943 |
| 3. Exact world | 3,409 |

**1. Random draws only.** The Chiefs Spear is one fixed draw of the bare seed, so that test is exact. A Night Blade or Gronks Sword in a cave needs a draw below 0.001 among the cave generator's first 300 draws. Then at least five of the first guardian spots have to be near the way from spawn to the boat. None of this needs terrain.

**2. Approximate world.** The slow part of terrain is finding its lowest and highest point, because every height depends on them. The filter estimates both: it samples the coarsest noise layer on a grid, climbs from the 16 best points, and looks at the finer layers only around peaks that could still win. That is right for 99.5% of worlds. After that, it computes only the heights it needs. Camps are left out, so a world with a Chiefs Spear passes when the rest of the route is short enough.

**3. Exact world.** The seeds that are left get the exact world and a real walking route ([`Exact.cs`](../sim/Exact.cs)).

Both filters allow 100 units more than the limit. To see what they lose, `muckseed recall 2100 12000000` simulates 12 million seeds exactly. 190 of them have a route under 2100 units, and the filters keep 188.

The full search took 1 hour 45 minutes on an Apple M4 Max. The seed -2147483648 is the only one not covered, and it has no top weapon.

## 6. Routes

The route goes from spawn to the weapon, then to the five guardians and a cave with at least 3 ruby nodes in whatever order is shortest, then to the boat. That covers the five gems and the rubies for the ship repair. The Ancient Core, a random drop from bosses, and the obamium and adamantite bars are not part of it.

Distances are walking distances on the height grid (Dijkstra). A move between two grid points (12 to 27 units apart) may not climb steeper than 50 degrees, uphill costs extra and water counts double. All orders of the six middle stops are tried.

## 7. Maps

[`map.py`](../map.py) draws one SVG from the exact world. It colours the height grid blue below the water surface (9.29), sand up to 17 and green above, adds hill shading, and draws the walking route with numbered stops. Label positions are chosen by trying places around each marker until one is free. North is up, as on the in-game map. The JPG files in [`maps/`](../maps) are browser screenshots of those SVG files.

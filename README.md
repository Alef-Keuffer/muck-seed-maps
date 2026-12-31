# muck-seed-maps

The best [Muck](https://store.steampowered.com/app/1625450/Muck/) v1.3 seeds, found by checking all 4.29 billion of them, with a route map for each. The tools that found the seeds and drew the maps are here too, so you can map any seed.

| Seed | Good for | What you get | Route |
|---|---|---|---|
| [`926251286`](maps/926251286.jpg) | Best overall | Night Blade and Gold Pickaxe in one chest, 50 units from spawn, in a cave with 6 ruby nodes; 4 guardians within 205 units | 1268 |
| [`-174147582`](maps/-174147582.jpg) | Shortest route | Gronks Sword 120 units from spawn, in a cave with 6 ruby nodes; boat 335 units from spawn | 1040 |
| [`346795827`](maps/346795827.jpg) | Shortest route with a Chiefs Spear | Chiefs Spear 75 units from spawn; guardians, ruby cave and boat all lie to the north | 1069 |
| [`393429483`](maps/393429483.jpg) | Chiefs Spear with guardians close by | Chiefs Spear 65 units from spawn; 4 guardians and a cave with 6 ruby nodes within 245 units | 1162 |
| [`610326488`](maps/610326488.jpg) | Groups | Night Blade 50 units from spawn, plus a Chiefs Spear and a Mithril Sword in the chief chest of all 3 camps | 1630 |
| [`-1988355164`](maps/-1988355164.jpg) | Groups, shorter route | Gronks Sword 125 units from spawn, in a cave with 6 ruby nodes, plus a Chiefs Spear in the chief chest of all 3 camps | 1398 |
| [`4243578`](maps/4243578.jpg) | Night Blade right at spawn | Night Blade 30 units from spawn, in a cave with 4 ruby and 4 adamantite nodes | 1285 |

To play one, host a game and type the number into the seed box in the lobby. The minus sign is part of the seed.

Distances to one place are straight lines from spawn, in game units. **Route** is the whole walk from spawn to the weapon, a ruby cave, all five coloured guardians and the boat. You sprint 13 units per second, but a full stamina bar lasts about 8 seconds, so with breaks 1300 units takes about two minutes.

Opening a chief chest makes its whole camp hostile, and woodmen run faster than you do (18 against 13 units per second). In every Chiefs Spear seed, plan for that fight.

![Map of seed 926251286](maps/926251286.jpg)

[results/seeds.csv](results/seeds.csv) has the 3,409 seeds the search found with a route under 1700 units in straight lines, shortest walk first. `walk_units` is the shortest route on foot and `straight_units` the shortest in straight lines, which can visit the stops in another order. `weapon` is the weapon the route starts with and `weapon_walk_units` the walk to it. `top_weapons` counts the places that hold a Night Blade, Gronks Sword or Chiefs Spear.

## Can I trust this?

The simulator repeats the game's own world generation. It agrees with:

- the real game's log for three seeds, `610326488` and `393429483` among them: how many objects each camp got, and the number of shrines, carts and huts;
- a second implementation of the placement and loot rules, written separately, on four seeds: same loot, and positions within 0.05 units;
- 85 of 95 seed descriptions published by players. The other 10 are listed with reasons in [tests/claims.json](tests/claims.json).

Not checked: of the seeds in the table, only `393429483` and `610326488` have been opened in the real game. Ore and tree positions, including the obamium on the maps, are unconfirmed. If you try a seed and something is off, please open an issue.

## Map your own seed

You need your own copy of Muck, [.NET 10 or later](https://dotnet.microsoft.com/download), `clang` and Python 3.11 or later. The game files are only read, never changed. Everything was run on macOS; Linux and Windows are untested.

```sh
python3 -m venv .venv && source .venv/bin/activate
pip install UnityPy TypeTreeGeneratorAPI numpy pillow
python extract.py                       # reads your Muck install, writes data.json
dotnet build sim -c Release -o bin

dotnet bin/muckseed.dll info osaka      # what is in a seed, as text
dotnet bin/muckseed.dll dump 4243578    # the full world, as worlds/4243578.json
python map.py 4243578                   # the map, as maps/4243578.svg
```

`extract.py` looks in the usual Steam folders. If Muck is somewhere else, pass the path to its `Data` folder. Seeds can be text, exactly as you type them in the lobby. `map.py` takes the number that `dump` prints. It needs a world with a Night Blade, Gronks Sword or Chiefs Spear and a cave with at least 3 ruby nodes, because the route visits both.

To repeat the search (1 hour 45 minutes on an Apple M4 Max):

```sh
dotnet bin/muckseed.dll scan 1700 2147483647 > results/seeds.csv
```

Run the checks with `python tests/test.py`.

[docs/how-it-works.md](docs/how-it-works.md) explains how the world generation was worked out, how the search is fast enough, and how the maps are drawn. [wiki/](wiki) holds the text posted on the Muck Wiki, in [World Generation](https://muck.fandom.com/wiki/World_Generation) and [God Seeds](https://muck.fandom.com/wiki/God_Seeds).

## Limits

- Muck v1.3 only (Steam build 7077400). Other versions generate different worlds.
- "Best" means a short route for the goals above. Huts, ore, food and traders are not part of it.
- The search uses a fast screen that can miss a seed. In a test on 12 million seeds it found 188 of the 190 routes under 2100 units.
- Item amounts and the powerup inside a powerup chest are not decided by the seed.
- Routes avoid steep ground and count water as twice the distance, but they ignore cave rock and huts. Walk around to the cave opening.

## Credits

- [MuckSeedFinder](https://github.com/ChaosNuggets/MuckSeedFinder) and [MuckSeedFinder2](https://github.com/ChaosNuggets/MuckSeedFinder2) by ChaosNuggets searched Muck seeds first.
- The players who published the seeds used as checks. Each entry in [tests/claims.json](tests/claims.json) links to its source.
- Muck is made by Dani. This project is not affiliated with him and contains no game code, models or textures.

[MIT licence](LICENSE), except the text in `wiki/`, which is CC BY-SA 3.0 like the wiki.

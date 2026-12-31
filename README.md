# muck-seed-maps

The best [Muck](https://store.steampowered.com/app/1625450/Muck/) v1.3 seeds, found by checking all 4.29 billion of them, with a route map for each. The tools that found the seeds and drew the maps are here too, so you can map any seed.

| Seed | Good for | What you get | Route |
|---|---|---|---|
| [`4243578`](maps/4243578.jpg) | Best overall | Night Blade about 30 units from spawn, in a cave that also has 4 ruby and 4 adamantite nodes | 1285 |
| [`610326488`](maps/610326488.jpg) | Best for groups | Night Blade about 55 units from spawn, plus a Chiefs Spear and a Mithril Sword in the chief chest of all 3 camps | 1630 |
| [`393429483`](maps/393429483.jpg) | Shortest route | Chiefs Spear about 65 units from spawn; 4 guardians and a ruby cave within 245 units | 1162 |
| [`-1988355164`](maps/-1988355164.jpg) | Gronks Sword | Gronks Sword cave with 6 ruby nodes about 145 units from spawn, plus a Chiefs Spear in all 3 camps | 1398 |

Route is the walking distance in game units from spawn to the weapon, a ruby cave, all five coloured guardians and the boat. You sprint 13 units per second, so 1300 units is about 100 seconds of running. The minus sign is part of the seed.

A chief chest makes its whole camp hostile when you open it, and woodmen run faster than you do (18 against 13 units per second). In every Chiefs Spear seed, plan for that fight.

![Map of seed 4243578](maps/4243578.jpg)

More seeds: [results/night_blade.csv](results/night_blade.csv) (3,663 seeds) and [results/chiefs_spear.csv](results/chiefs_spear.csv) (36 seeds), sorted by route length.

## Can I trust this?

The simulator repeats the game's own world generation. It agrees with:

- the real game's log for three seeds, `610326488` and `393429483` among them: how many objects each camp got, and the number of shrines, carts and huts;
- a second implementation, written separately, on four seeds: same loot, and positions within 0.05 units;
- 75 of 83 seed descriptions published by players. The other 8 are listed with reasons in [tests/claims.json](tests/claims.json).

Not checked: `4243578` and `-1988355164` have not been opened in the real game yet. Ore and tree positions, including the obamium on the maps, are unconfirmed. If you try a seed and something is off, please open an issue.

## Map your own seed

You need your own copy of Muck, [.NET 10 or later](https://dotnet.microsoft.com/download), `clang` and Python 3.11 or later. The game files are only read, never changed.

```sh
pip install UnityPy TypeTreeGeneratorAPI numpy pillow
python extract.py                       # reads your Muck install, writes data.json
dotnet build sim -c Release -o bin

dotnet bin/muckseed.dll info osaka      # what is in a seed, as text
dotnet bin/muckseed.dll dump 4243578    # the full world, as worlds/4243578.json
python map.py 4243578                   # the map, as maps/4243578.svg
```

`extract.py` looks in the usual Steam folders. If Muck is somewhere else, pass the path to its `Data` folder. Seeds can be text, exactly as you type them in the lobby. `map.py` needs a world with a Night Blade, Gronks Sword or Chiefs Spear, because the route starts with the weapon, and it takes the number that `dump` prints.

To repeat the search (13 and 20 minutes on an Apple silicon Mac):

```sh
dotnet bin/muckseed.dll scan blade 2147483647
dotnet bin/muckseed.dll scan spear 2147483647
dotnet bin/muckseed.dll rank candidates_blade.txt > results/night_blade.csv
dotnet bin/muckseed.dll rank candidates_spear.txt > results/chiefs_spear.csv
```

Run the checks with `python tests/test.py`.

[docs/how-it-works.md](docs/how-it-works.md) explains how the world generation was worked out, how the search is fast enough, and how the maps are drawn. [wiki/](wiki) holds the text written for the [Muck Wiki](https://muck.fandom.com/wiki/God_Seeds).

## Limits

- Muck v1.3 only (Steam build 7077400). Other versions generate different worlds.
- "Best" means the shortest route for the goals above. The search looked for a Night Blade within 200 units of spawn in the first cave the game places, or a Chiefs Spear within 200 units in the first camp. A good seed with its weapon in a later cave or camp is not in the lists.
- The fast screen misses about one good seed in six (it agrees fully with the exact world for 827 of 1000 seeds).
- Item amounts and the powerup inside a powerup chest are not decided by the seed.
- Routes avoid steep ground and count water as twice the distance, but they ignore cave rock and huts. Walk around to the cave opening.

## Credits

- [MuckSeedFinder](https://github.com/ChaosNuggets/MuckSeedFinder) and [MuckSeedFinder2](https://github.com/ChaosNuggets/MuckSeedFinder2) by ChaosNuggets searched Muck seeds first.
- The players who published the seeds used as checks. Each entry in [tests/claims.json](tests/claims.json) links to its source.
- Muck is made by Dani. This project is not affiliated with him and contains no game code, models or textures.

[MIT licence](LICENSE)

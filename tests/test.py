"""Compare the simulator with the real game's log, an independent implementation and seeds published by players.

usage: python tests/test.py   (from the repo root, after building; needs data.json)
"""

import itertools
import json
import math
import subprocess
import sys

GOLDEN = {
    926251286: 1268,
    -174147582: 1040,
    346795827: 1069,
    393429483: 1162,
    610326488: 1630,
    -1988355164: 1398,
    4243578: 1285,
    -1419916553: 2226,  # the boat stands on a strip of land 0.43 units wide
}  # walking route in units


def load(name):
    with open(name, encoding="utf-8") as f:
        return json.load(f)


def simulate(seeds):
    done = subprocess.run(
        ["dotnet", "bin/muckseed.dll", "dump", *seeds], check=True, capture_output=True, text=True
    )
    return dict(zip(seeds, map(load, done.stdout.split()), strict=True))


def distance(world, x, z):
    return math.dist(world["spawn"], (x, z))


def game_log(world, log):
    # The game logs placed/wanted for every camp object group, and how many shrines, carts and huts it placed.
    own_huts = [h for h in world["houses"] if "camp" not in (h["extra"] or [])]
    assert " ".join(world["counts"]) == log["counts"]
    assert [len(world["shrines"]), len(world["carts"]), len(own_huts)] == [
        log["shrines"],
        log["carts"],
        log["houses"],
    ]


def independent(world, other):
    def near(a, b):
        assert math.dist(a, (b["x"], b["z"])) < 0.05

    near(world["boat"], other["boat"])
    for kind in ("caves", "guardians", "camps"):
        for a, b in zip(world[kind], other[kind], strict=True):
            near((a["x"], a["z"]), b)
    for a, b in zip(world["camps"], other["camps"], strict=True):
        assert (a["q"] is None) == (b["chiefChest"] is None)
        if a["q"]:
            near(a["q"], b["chiefChest"])
    names = lambda chest: sorted(item.split(" ×")[0] for item in chest)
    assert names(world["chief"]) == sorted(other["chiefLoot"])
    for a, b in zip(world["caves"], other["caves"], strict=True):
        assert sorted(map(names, a["chests"])) == sorted(map(sorted, b["chests"]))
        assert a["extra"].count("Ruby") == b["rubyNodes"]


def claim(world, expect):
    """Why the simulated world contradicts a player's description, or None."""
    chief = [i.split(" ×")[0] for i in world["chief"]]
    found = [
        (i.split(" ×")[0], c["x"], c["z"]) for c in world["caves"] for chest in c["chests"] for i in chest
    ]
    found += [(i, *c["q"]) for c in world["camps"] if c["q"] for i in chief]
    if "chief" in expect:
        item, chests = expect["chief"]
        have = sum(bool(c["q"]) for c in world["camps"])
        if item not in chief or have < chests:
            return f"chief chests: {have} with {', '.join(chief) or 'nothing'}"
    for item, count in expect.get("caves", {}).items():
        have = sum(i == item for i, _, _ in found)
        if have < count:
            return f"{have} {item}"
    if "near" in expect:
        item, claimed = expect["near"]
        d = min((distance(world, x, z) for i, x, z in found if i == item), default=math.inf)
        if (
            abs(d - claimed) > 60
        ):  # players measured from where they stood, and spawn scatters by up to 50 units
            return f"{item} at {d:.0f}"
    if "boat" in expect and distance(world, *world["boat"]) > expect["boat"]:
        return f"boat at {distance(world, *world['boat']):.0f}"
    if "guardian_at_boat" in expect:
        d = min(math.dist(world["boat"], (g["x"], g["z"])) for g in world["guardians"])
        if d > expect["guardian_at_boat"]:
            return f"guardian {d:.0f} from the boat"
    if "camps_apart" in expect:
        camps = [(c["x"], c["z"]) for c in world["camps"]]
        d = min(math.dist(a, b) for a, b in itertools.combinations(camps, 2))
        if d > expect["camps_apart"]:
            return f"camps {d:.0f} apart"
    if "guardian" in expect:
        d = min(distance(world, g["x"], g["z"]) for g in world["guardians"])
        if d > expect["guardian"]:
            return f"guardian at {d:.0f}"
    return None


def main():
    logs, others, claims = (load(f"tests/{n}.json") for n in ("game_log", "independent", "claims"))
    seeds = {str(x["seed"]) for x in logs + others + claims} | set(map(str, GOLDEN))
    worlds = simulate(sorted(seeds))
    for log in logs:
        game_log(worlds[str(log["seed"])], log)
    print(f"game log: {len(logs)} worlds match")
    for other in others:
        independent(worlds[str(other["seed"])], other)
    print(f"independent implementation: {len(others)} worlds match")
    for seed, walk in GOLDEN.items():
        assert round(worlds[str(seed)]["route"]["walk"]) == walk, seed
    print(f"known routes: {len(GOLDEN)} match")
    wrong = 0
    for c in claims:
        problem = claim(worlds[c["seed"]], c["expect"])
        known = c.get("known_mismatch")
        if problem:
            print(
                f"  {'known' if known else 'NEW'} mismatch {c['seed']}: {c['claim']}; {known or 'simulated ' + problem}"
            )
        wrong += bool(problem) != bool(known)
    print(
        f"published claims: {sum(not claim(worlds[c['seed']], c['expect']) for c in claims)} of {len(claims)} match"
    )
    sys.exit(wrong > 0)


main()

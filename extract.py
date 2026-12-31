"""Read the world generation settings from your own Muck install and write data.json.

usage: python extract.py ["path to the game's Data folder"]
Needs: pip install UnityPy TypeTreeGeneratorAPI. The game files are only read.
"""

import json
import os
import sys

sys.modules["UnityPy.UnityPyBoost"] = (
    None  # its C code crashes on Python 3.14; UnityPy then uses plain Python
)
import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler
from UnityPy.helpers.TypeTreeGenerator import TypeTreeGenerator

FOLDERS = [
    "~/Library/Application Support/Steam/steamapps/common/Muck/Muck.app/Contents/Resources/Data",
    "C:/Program Files (x86)/Steam/steamapps/common/Muck/Muck_Data",
    "~/.steam/steam/steamapps/common/Muck/Muck_Data",
]
# The cave, tent and boat colliders: later raycasts can land on them. Path ids are for build 7077400.
MESHES = {"cave": (189, "Sphere"), "tent": (150, "Cube"), "boat": (199, "Boat")}


def main():
    folders = sys.argv[1:] or FOLDERS
    data = next((p for p in map(os.path.expanduser, folders) if os.path.isdir(f"{p}/Managed")), None)
    if not data:
        sys.exit("Muck not found. Pass the path to its Data folder, the one with a Managed folder inside.")
    env = UnityPy.load(data)
    env.typetree_generator = TypeTreeGenerator("2019.4.19f1")
    env.typetree_generator.load_local_dll_folder(os.path.join(data, "Managed"))
    db = read_objects(env)

    def get(p):
        return db[p]["d"]

    def find(cls):
        return [o["d"] for o in db.values() if o["cls"] == cls]

    def name(go):
        return get(go)["m_Name"]

    def components(go):
        return [db[c["component"]] for c in get(go)["m_Component"] if c["component"] in db]

    def curve(c):
        return [[k["time"], k["value"], k["inSlope"], k["outSlope"]] for k in c["m_Curve"]]

    loot = {}

    def table(p):
        t = get(p)
        loot[t["m_Name"]] = [
            [
                get(x["item"])["name"] or get(x["item"])["m_Name"],
                x["dropChance"],
                x["amountMin"],
                x["amountMax"],
            ]
            for x in t["loot"]
        ]
        return t["m_Name"]

    def structure(go):
        s = {"name": name(go), "chests": None, "powerups": None, "res": []}
        for c in components(go):
            d = c["d"]
            if c["cls"] == "SpawnChestsInLocations":
                s["chests"] = {
                    "n": len(d["positions"]),
                    "tables": [[table(t["table"]), t["weight"]] for t in d["lootTables"]],
                }
            if c["cls"] == "SpawnPowerupsInLocations":
                s["powerups"] = {
                    "n": len(d["positions"]),
                    "types": [[name(t["prefab"]), t["weight"]] for t in d["powerupChests"]],
                }
            if c["cls"] == "SpawnResourcesInLocations":
                types = [[name(t["resource"]), t["weight"]] for t in d["lootTables"]]
                s["res"].append(
                    {
                        "n": len(d["positions"]),
                        "min": d["minResources"],
                        "rot": d["randomRotation"],
                        "types": types,
                    }
                )
        return s

    out = {}
    for cls in [
        "CaveSpawner",
        "GuardianSpawner",
        "CampSpawner",
        "StructureSpawner",
        "StructureSpawnerWithChests",
        "BillySpawner",
    ]:
        for d in find(cls):
            prefabs = [[structure(s["prefab"]), s["weight"]] for s in d["structurePrefabs"]]
            out[name(d["m_GameObject"])] = {"n": d.get("nShrines", d.get("maxCaves")), "prefabs": prefabs}
    out["tent"] = structure(find("GenerateCamp")[0]["hut"])
    out["chief"] = table(find("StartChest")[0]["loot"])
    keys = ("noiseScale", "octaves", "persistance", "lacunarity", "blend", "blendStrength", "offset")
    out["noise"] = {d["m_Name"]: {k: d[k] for k in keys} for d in find("NoiseData")}
    out["heightCurve"] = curve(find("TerrainData")[0]["heightCurve"])
    out["gens"] = {
        name(d["m_GameObject"]): {
            "prefabs": [[name(p["prefab"]), p["weight"]] for p in d["resourcePrefabs"]],
            "thr": d["spawnThreshold"],
            "curve": curve(d["noiseDistribution"]),
            "noise": get(d["noiseData"])["m_Name"],
            "randPos": d["randPos"],
            "minH": d["minSpawnHeight"],
            "maxH": d["maxSpawnHeight"],
            "falloff": d["useFalloffMap"],
            "minN": d["minSpawnAmount"],
        }
        for d in find("ResourceGenerator")
    }
    out["loot"] = loot
    out["meshes"] = {k: mesh(env, *v) for k, v in MESHES.items()}
    with open("data.json", "w") as f:
        json.dump(out, f)
    print(f"data.json: {len(loot)} loot tables, {len(out['gens'])} resource generators, {len(MESHES)} meshes")


def read_objects(env):
    """{(file, path id): {cls, d}} with every object pointer turned into such a key."""

    def resolve(af, v):
        if isinstance(v, dict):
            if set(v) == {"m_FileID", "m_PathID"}:
                f = v["m_FileID"]
                if not v["m_PathID"] or not 0 <= f <= len(af.externals):
                    return None
                return (af.externals[f - 1].path.split("/")[-1] if f else af.name, v["m_PathID"])
            return {k: resolve(af, x) for k, x in v.items()}
        return [resolve(af, x) for x in v] if isinstance(v, (list, tuple)) else v

    db = {}
    for o in env.objects:
        if o.type.name not in ("GameObject", "MonoBehaviour"):
            continue
        cls = (
            o.parse_monobehaviour_head().m_Script.read().m_ClassName
            if o.type.name == "MonoBehaviour"
            else None
        )
        try:
            db[(o.assets_file.name, o.path_id)] = {"cls": cls, "d": resolve(o.assets_file, o.read_typetree())}
        except Exception as e:  # noqa: BLE001 (some UI scripts have no usable type tree; none of them matter here)
            print(f"skipped {cls}: {type(e).__name__}", file=sys.stderr)
    return db


def mesh(env, path_id, expected):
    o = next(o for o in env.objects if o.path_id == path_id and o.assets_file.name == "sharedassets1.assets")
    m = o.read()
    if m.m_Name != expected:
        sys.exit(f"Mesh {path_id} is {m.m_Name!r}, not {expected!r}: this is a different game build.")
    h = MeshHandler(m)
    h.process()
    return {
        "v": [list(map(float, a[:3])) for a in h.m_Vertices],
        "t": [list(map(int, t)) for sub in h.get_triangles() for t in sub],
    }


main()

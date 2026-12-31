"""Draw maps/<seed>.svg from worlds/<seed>.json and print the walking route.

usage: python map.py <seed>...   (run "muckseed dump <seed>" first; needs numpy and Pillow)
Left: route close-up. Right: whole island. North is up, as on the in-game map.
"""

import base64
import html
import io
import itertools
import json
import math
import sys

import numpy as np
from PIL import Image

GEMS = [
    ("Red", "#e5383b"),
    ("Yellow", "#ffd000"),
    ("Green", "#2fbf4a"),
    ("Blue", "#2f7dff"),
    ("Pink", "#ff5fc4"),
]
WATER = 9.287435
TOP_WEAPONS = ("Chiefs Spear", "Ancient Bow", "Mithril Sword")
NOTABLE = (
    "Night Blade",
    "Gronks Sword",
    "Black Shard",
    "Blade",
    "Hammer Shaft",
    "Gold Pickaxe",
    "Mithril",
    "Adamantite",
    "Obamium",
    "Chunkium",
)
COLOURS = [  # height, rgb: water, sand from 14, grass from 17, rock, snow
    (-1, (38, 84, 124)),
    (WATER - 3, (46, 104, 150)),
    (WATER - 0.01, (84, 150, 190)),
    (WATER, (214, 196, 146)),
    (16.5, (208, 190, 138)),
    (17, (136, 170, 92)),
    (30, (112, 150, 80)),
    (45, (96, 128, 74)),
    (58, (134, 128, 112)),
    (70, (236, 238, 240)),
    (100, (250, 250, 250)),
]
LEGEND = [
    ("★", "#b8860b", "Chiefs Chest with a top weapon"),
    ("▪", "#b8860b", "Chiefs Chest"),
    ("V", "#8a4b14", "Trader camp"),
    ("C", "#5b4636", "Cave"),
    ("H", "#6b3fa0", "Hut"),
    ("B", "#111", "Boss shrine"),
    ("O", "#0d8f8f", "Obamium ore (not confirmed in game)"),
]
STYLE = """text{font-family:system-ui,sans-serif;text-anchor:middle;font-weight:700}
.big,.small{fill:#fff;stroke:#0b0f14;stroke-width:5px;paint-order:stroke;stroke-linejoin:round}.small{stroke-width:4px;font-weight:600}
.glyph{fill:#fff}.dot{stroke:#fff;stroke-width:1.6}.stop{stroke:#0b0f14;stroke-width:3}.lead{stroke:#fff;stroke-width:3}
.route{fill:none;stroke-linejoin:round;stroke-linecap:round}.scale{fill:none;stroke:#fff;stroke-width:4}.text{fill:#fff;text-anchor:start}"""


def terrain(height, x0, z1, span, px=1000):
    c = np.arange(px) * span / px
    fx, fz = np.clip((x0 + c) / 12 + 120, 0, 239.999), np.clip(120 - (z1 - c) / 12, 0, 239.999)
    j, i = fx.astype(int)[None], fz.astype(int)[:, None]
    dx, dz = fx[None] - j, fz[:, None] - i
    h = (height[i, j] * (1 - dx) + height[i, j + 1] * dx) * (1 - dz) + (
        height[i + 1, j] * (1 - dx) + height[i + 1, j + 1] * dx
    ) * dz
    gz, gx = np.gradient(h, span / px)
    light = np.where(h < WATER, 1, np.clip(1 - (gx + gz) * 0.315, 0.6, 1.3))[..., None]
    rgb = np.stack([np.interp(h, [s[0] for s in COLOURS], [s[1][k] for s in COLOURS]) for k in range(3)], -1)
    out = io.BytesIO()
    Image.fromarray(np.clip(rgb * light, 0, 255).astype("uint8")).save(out, "JPEG", quality=85)
    return base64.b64encode(out.getvalue()).decode()


def route(world):
    """[(kind, name, x, z)] in walking order, plus the grid path and length of every leg."""
    r = world["route"]
    cave = world["caves"][r["cave"]]
    stops = [("spawn", "Spawn", *world["spawn"]), ("weapon", r["wname"], *r["w"])]
    for o in r["ord"]:
        stops.append(
            (o, GEMS[o][0] + " guardian", world["guardians"][o]["x"], world["guardians"][o]["z"])
            if o < 5
            else ("cave", "Ruby cave", cave["x"], cave["z"])
        )
    stops.append(("boat", "Boat", *world["boat"]))
    legs, lengths = r["legs"][:], r["ld"][:]
    if stops[2][0] == "cave" and math.dist(stops[1][2:], stops[2][2:]) < 1:  # the weapon is in the ruby cave
        del stops[2], legs[1], lengths[1]
        stops[1] = ("weapon", r["wname"] + " + rubies", *stops[1][2:])
    return stops, legs, lengths


class Panel:
    def __init__(self, world, stops, legs, zoom):
        self.world, self.zoom = world, zoom
        self.height = np.array(world["Y"], float).reshape(241, 241) / 10
        if zoom:
            xs, zs, margin = [s[2] for s in stops], [s[3] for s in stops], 190
        else:
            i, j = np.where(self.height >= WATER)
            xs, zs, margin = (j - 120) * 12, (120 - i) * 12, 90
        self.span = max(max(xs) - min(xs), max(zs) - min(zs)) + margin
        self.x0, self.z1 = (min(xs) + max(xs) - self.span) / 2, (min(zs) + max(zs) + self.span) / 2
        self.k = 1000 / self.span
        self.boxes, self.marks, self.leads, self.texts, self.pending = [], [], [], [], []
        self.stops, self.legs = stops, legs

    def at(self, x, z):
        return (x - self.x0) * self.k, (self.z1 - z) * self.k

    def block(self, x, y, r):
        self.boxes.append((x - r, y - r, x + r, y + r))

    def blocked(self, b):
        return any(b[0] < q[2] and q[0] < b[2] and b[1] < q[3] and q[1] < b[3] for q in self.boxes)

    def label(self, x, y, text, size, radius, style, required):
        """Place text next to a marker, away from other markers, labels and the route."""
        w, h, best = len(text) * size * 0.56 + 8, size * 1.15, None
        for d in (0, 8, 18, 30, 46, 64, 84):
            for q in range(16):
                ax, ay = math.cos(q * math.pi / 8), math.sin(q * math.pi / 8)
                ex, ey = x + ax * (radius + d), y + ay * (radius + d)
                left, top = ex - w / 2 + ax * w / 2, ey - h / 2 + ay * h / 2
                box = (left, top, left + w, top + h)
                if left < 4 or top < 4 or box[2] > 996 or box[3] > 996 or self.blocked(box):
                    continue
                cost = d + (0 if q in (0, 8) else 3 if q in (4, 12) else 5)
                for u in range(1, 9) if d >= 18 else ():  # leader lines should not cross other things
                    lx, ly = x + (ex - x) * u / 8, y + (ey - y) * u / 8
                    if max(abs(lx - x), abs(ly - y)) >= radius * 0.8:
                        cost += 14 * any(
                            b[0] < lx < b[2]
                            and b[1] < ly < b[3]
                            and not (b[0] <= x <= b[2] and b[1] <= y <= b[3])
                            for b in self.boxes
                        )
                if best is None or cost < best[0]:
                    best = (cost, box, d, ex, ey)
        if best is None:
            if not required:
                return
            best = (0, (x + radius, y - h / 2, x + radius + w, y + h / 2), 0, x, y)
        _, box, d, ex, ey = best
        self.boxes.append(box)
        if d >= 18:
            self.leads.append(f'<line x1="{x:.0f}" y1="{y:.0f}" x2="{ex:.0f}" y2="{ey:.0f}" class="lead"/>')
        self.texts.append(
            f'<text x="{(box[0] + box[2]) / 2:.0f}" y="{(box[1] + box[3]) / 2 + size * 0.35:.0f}" font-size="{size}" class="{style}">{html.escape(text)}</text>'
        )

    def dot(self, x, z, glyph, fill, text="", size=17, r=11, required=False):
        px, py = self.at(x, z)
        if not (12 < px < 988 and 12 < py < 988):
            return
        size, r = (size + 3, r + 2) if self.zoom else (size, r)
        self.marks.append(marker(px, py, glyph, fill, r))
        self.block(px, py, r)
        if text:
            self.pending.append((px, py, text, size, r + 3, "small", required))

    def draw(self):
        w, on_route = self.world, {(round(s[2]), round(s[3])) for s in self.stops}
        path, line = "", []
        for n, leg in enumerate(self.legs):
            grid = [((i % 241 - 120) * 12, (120 - i // 241) * 12) for i in leg[1:-1]]
            pts = [self.at(*p) for p in [self.stops[n][2:], *grid, self.stops[n + 1][2:]]]
            path += "M" + " ".join(f"{x:.1f},{y:.1f}" for x, y in pts)
            for a, b in itertools.pairwise(pts):
                steps = max(1, int(math.dist(a, b) / 20))
                line += [
                    (a[0] + (b[0] - a[0]) * t / steps, a[1] + (b[1] - a[1]) * t / steps)
                    for t in range(steps + 1)
                ]
        for s in self.stops:
            self.block(*self.at(*s[2:]), 19)
        for p in line:
            self.block(*p, 5)

        for c in w["caves"]:
            if (round(c["x"]), round(c["z"])) not in on_route:
                loot = [i.split(" ×")[0] for chest in c["chests"] for i in chest if i.startswith(NOTABLE)]
                self.dot(
                    c["x"],
                    c["z"],
                    "C",
                    "#5b4636",
                    "Cave" + (": " + ", ".join(loot) if loot else ""),
                    required=True,
                )
        weapon = next((x for x in TOP_WEAPONS if x in w["chief"]), "")
        for c in w["camps"]:
            self.dot(c["x"], c["z"], "V", "#8a4b14", "Camp", required=True)
            if c["q"] and (round(c["q"][0]), round(c["q"][1])) not in on_route:
                self.dot(*c["q"], "★" if weapon else "▪", "#b8860b", weapon, 16, 9, bool(weapon))
        for h in w["houses"]:
            self.dot(
                h["x"], h["z"], "H", "#6b3fa0", h["type"].replace("House_", "").replace("House", ""), 14, 8
            )
        for q in w["shrines"]:
            if q["type"].startswith("Boss"):
                self.dot(q["x"], q["z"], "B", "#111", q["type"].replace("BossShrine", "") + " boss", 15, 10)
        for q in w["gens"]["GenerateScanium"]:
            self.dot(q[1], q[2], "O", "#0d8f8f", r=8)

        fills = {"spawn": "#fff", "weapon": "#111", "cave": "#5b4636", "boat": "#fff"}
        for n, (kind, _, x, z) in enumerate(self.stops):
            dark = kind in ("spawn", "boat", 1)
            self.marks.append(
                marker(
                    *self.at(x, z),
                    n or "S",
                    fills.get(kind) or GEMS[kind][1],
                    17,
                    "stop",
                    "#111" if dark else "#fff",
                )
            )
        for _, text, x, z in self.stops:
            self.label(*self.at(x, z), text, 23, 20, "big", True)
        for p in self.pending:
            self.label(*p)

        units = 100 if self.zoom else 200
        bar = units * self.k
        picture = terrain(self.height, self.x0, self.z1, self.span)
        return (
            f'<image href="data:image/jpeg;base64,{picture}" width="1000" height="1000"/>'
            f'<path d="{path}" class="route" stroke="#0b0f14" stroke-width="9"/><path d="{path}" class="route" stroke="#ff8c1a" stroke-width="5"/>'
            + "".join(self.leads + self.marks + self.texts)
            + f'<path d="M20 975v8h{bar:.0f}v-8" class="scale"/><text x="{max(120, 20 + bar / 2):.0f}" y="970" font-size="17" class="small">{units} units ≈ {units // 10} s</text>'
            '<path d="M968 58l-11 0 11-32 11 32z" fill="#fff" stroke="#111"/><text x="968" y="80" font-size="20" class="small">N</text>'
        )


def marker(x, y, glyph, fill, r, style="dot", colour="#fff"):
    size = r * 1.2
    return (
        f'<circle cx="{x:.0f}" cy="{y:.0f}" r="{r}" fill="{fill}" class="{style}"/>'
        f'<text x="{x:.0f}" y="{y + size * 0.36:.1f}" font-size="{size:.0f}" class="glyph" style="fill:{colour}">{glyph}</text>'
    )


def main():
    if not sys.argv[1:]:
        sys.exit(__doc__)
    failed = False
    for seed in sys.argv[1:]:
        try:
            with open(f"worlds/{seed}.json") as f:
                world = json.load(f)
        except FileNotFoundError as e:
            sys.exit(f"{e.filename} not found. Run muckseed dump first, then use the number it prints.")
        if not world["route"]["legs"]:
            print(
                f"{seed}: no route. It needs a Night Blade, Gronks Sword or Chiefs Spear and a cave with 3 or more ruby nodes",
                file=sys.stderr,
            )
            failed = True
            continue
        stops, legs, lengths = route(world)
        close, whole = (Panel(world, stops, legs, zoom).draw() for zoom in (True, False))
        key, x = (
            marker(24, 1088, "1", "#111", 13)
            + '<text x="44" y="1094" font-size="18" class="text">Route order</text>',
            180,
        )
        for glyph, fill, text in LEGEND:
            key += (
                marker(x, 1088, glyph, fill, 13)
                + f'<text x="{x + 20}" y="1094" font-size="18" class="text">{text}</text>'
            )
            x += 62 + len(text) * 9.6
        with open(f"maps/{seed}.svg", "w", encoding="utf-8") as f:
            f.write(
                f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 2010 1116"><style>{STYLE}</style><rect width="2010" height="1116" fill="#14181d"/>'
                f'<text x="16" y="38" font-size="30" class="text">Muck seed {seed}</text><text x="1994" y="38" font-size="18" class="text" style="text-anchor:end">v1.3 · left: route close-up · right: whole island</text>'
                f'<svg y="56" width="1000" height="1000">{close}</svg><svg x="1010" y="56" width="1000" height="1000">{whole}</svg>{key}</svg>'
            )
        print(f"maps/{seed}.svg")
        total = 0
        for n, length in enumerate(lengths, 1):
            total += length
            dx, dz = stops[n][2] - stops[n - 1][2], stops[n][3] - stops[n - 1][3]
            go = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"][
                round(math.degrees(math.atan2(dx, dz)) / 45) % 8
            ]
            print(f"  {n}  {stops[n][1]:<24} {go:<2} {length:5.0f}  total {total:5.0f}")
    sys.exit(failed)


main()

using System.Runtime.CompilerServices;
using System.Text.Json;

// Unity's UnityEngine.Random (xorshift128). In world generation only the player spawn uses it with the seed.
public struct URand
{
    uint a,
        b,
        c,
        d;

    public URand(int s)
    {
        a = (uint)s;
        b = a * 1812433253u + 1;
        c = b * 1812433253u + 1;
        d = c * 1812433253u + 1;
    }

    uint Nx()
    {
        uint t = a ^ (a << 11);
        a = b;
        b = c;
        c = d;
        d = d ^ (d >> 19) ^ t ^ (t >> 8);
        return d;
    }

    public float Val() => (float)(int)(Nx() & 0x7fffff) * 1.1920930376163597e-07f;

    public float R(float mn, float mx)
    {
        float t = Val();
        return mn * t + (1f - t) * mx;
    }

    public (float, float) Circle()
    {
        float an = R(0, 6.28318548f);
        float r = MathF.Sqrt(R(0, 1));
        return (MathF.Cos(an) * r, MathF.Sin(an) * r);
    }
}

public class Mesh3
{
    public V3[] v;
    public int[] t;
    public float rad;
}

// A collider already in the world. Later raycasts can land on it, which moves whatever is spawned there.
public class Placed
{
    public string kind;
    public V3[] v;
    public int[] t;
    public V3 c;
    public float rad;

    public Placed(string k, Mesh3 m, V3 pos, Quat q, float scale)
    {
        kind = k;
        c = pos;
        t = m.t;
        v = new V3[m.v.Length];
        float r = 0;
        for (int i = 0; i < v.Length; i++)
        {
            var w = q.Rot(m.v[i] * scale);
            r = MathF.Max(r, MathF.Sqrt(w.x * w.x + w.z * w.z));
            v[i] = w + pos;
        }
        rad = r;
    }

    static readonly Quat Upright = Quat.AngleAxis(-90, new V3(1, 0, 0)); // both models lie on their side

    public static Placed Boat(V3 shore) =>
        new("boat", Data.boat, shore + new V3(0, 4.64f, 0), Upright, 1);

    public static Placed Cave(V3 ground) => new("cave", Data.cave, ground, Upright, 1);

    // Moves h up to this collider when a ray straight down at (x, z) hits it first.
    public void Down(float x, float z, ref Hit h)
    {
        float ddx = x - c.x,
            ddz = z - c.z;
        if (ddx * ddx + ddz * ddz > rad * rad)
            return;
        for (int k = 0; k < t.Length; k += 3)
        {
            V3 p = v[t[k]],
                q = v[t[k + 1]],
                r = v[t[k + 2]];
            float ny = (q.z - p.z) * (r.x - p.x) - (q.x - p.x) * (r.z - p.z);
            if (ny <= 1e-9f)
                continue;
            float w0 = (q.z - z) * (r.x - x) - (q.x - x) * (r.z - z),
                w1 = (r.z - z) * (p.x - x) - (r.x - x) * (p.z - z),
                w2 = (p.z - z) * (q.x - x) - (p.x - x) * (q.z - z);
            if (w0 < 0 || w1 < 0 || w2 < 0)
                continue;
            float y = (w0 * p.y + w1 * q.y + w2 * r.y) / (w0 + w1 + w2);
            if (y < 200 && (!h.ok || y > h.p.y))
            {
                h.ok = true;
                h.p = new V3(x, y, z);
                var n = V3.Cross(q - p, r - p);
                h.n = n * (1 / n.Len);
                h.kind = kind;
            }
        }
    }
}

public struct Hit
{
    public bool ok;
    public V3 p;
    public V3 n;
    public string kind;
}

public class ChestDef
{
    public int n;
    public (int table, float w)[] tables;
    public float tot;
}

// Contents of one structure prefab: chests, powerup chests, resources
public class SDef
{
    public string name;
    public ChestDef chests;
    public int pn;
    public (string, float)[] ptypes;
    public float ptot;
    public List<(int n, int min, bool rot, (string, float)[] types, float tot)> res = new();
}

public class LootT
{
    public string name;
    public string[] item;
    public double[] p;
    public int[] lo,
        hi;
}

// StructureSpawner: how many to place, and the weighted prefabs
public class Spawner
{
    public int n;
    public (SDef s, float w)[] pre;
    public float tot;
}

// ResourceGenerator: trees, ore, pickups and powerup chests, placed by a noise map
public class Gen
{
    public string name;
    public (string, float)[] pre;
    public float tot,
        thr,
        minH,
        maxH;
    public Curve curve;
    public Noise.ND nd;
    public int randPos,
        off,
        minN;
    public bool fall;
}

public class Poi
{
    public string type;
    public V3 p;
    public V3 q;
    public bool hasQ;
    public List<V3> tents = new();
    public List<string[]> chests;
    public List<string> extra;
}

public static class Data
{
    public static Noise.ND main;
    public static Curve hc;
    public static Dictionary<string, Spawner> sp = new();
    public static SDef tent;
    public static LootT[] loot;
    public static int chief;
    public static Dictionary<string, Gen> gens = new();
    public static Mesh3 cave,
        tentM,
        boat;

    public static void Load(string f)
    {
        var o = JsonDocument.Parse(File.ReadAllText(f)).RootElement;
        var names = new List<string>();
        var ls = new List<LootT>();
        foreach (var l in o.GetProperty("loot").EnumerateObject())
        {
            names.Add(l.Name);
            var e = l.Value.EnumerateArray().ToArray();
            ls.Add(
                new LootT
                {
                    name = l.Name,
                    item = e.Select(x => x[0].GetString()).ToArray(),
                    p = e.Select(x => (double)x[1].GetSingle()).ToArray(),
                    lo = e.Select(x => x[2].GetInt32()).ToArray(),
                    hi = e.Select(x => x[3].GetInt32()).ToArray(),
                }
            );
        }
        loot = ls.ToArray();
        chief = names.IndexOf(o.GetProperty("chief").GetString());
        (string, float)[] W(JsonElement a) =>
            a.EnumerateArray().Select(x => (x[0].GetString(), x[1].GetSingle())).ToArray();
        static float Tot(IEnumerable<float> f)
        {
            float t = 0;
            foreach (var x in f)
                t += x;
            return t;
        }
        SDef SD(JsonElement e)
        {
            var s = new SDef { name = e.GetProperty("name").GetString() };
            var c = e.GetProperty("chests");
            if (c.ValueKind != JsonValueKind.Null)
            {
                var tb = W(c.GetProperty("tables"));
                s.chests = new ChestDef
                {
                    n = c.GetProperty("n").GetInt32(),
                    tables = tb.Select(x => (names.IndexOf(x.Item1), x.Item2)).ToArray(),
                    tot = Tot(tb.Select(x => x.Item2)),
                };
            }
            c = e.GetProperty("powerups");
            if (c.ValueKind != JsonValueKind.Null)
            {
                s.pn = c.GetProperty("n").GetInt32();
                s.ptypes = W(c.GetProperty("types"));
                s.ptot = Tot(s.ptypes.Select(x => x.Item2));
            }
            foreach (var r in e.GetProperty("res").EnumerateArray())
            {
                var ty = W(r.GetProperty("types"));
                s.res.Add(
                    (
                        r.GetProperty("n").GetInt32(),
                        r.GetProperty("min").GetInt32(),
                        r.GetProperty("rot").GetInt32() != 0,
                        ty,
                        Tot(ty.Select(x => x.Item2))
                    )
                );
            }
            return s;
        }
        foreach (
            var n in new[]
            {
                "CaveSpawner",
                "GuardianSpawner",
                "CampSpawner",
                "ShrineGenerator",
                "StructuresGen",
                "HouseGen",
                "BillySpawner",
            }
        )
        {
            var e = o.GetProperty(n);
            var pre = e.GetProperty("prefabs")
                .EnumerateArray()
                .Select(x => (SD(x[0]), x[1].GetSingle()))
                .ToArray();
            sp[n] = new Spawner
            {
                n = e.GetProperty("n").GetInt32(),
                pre = pre,
                tot = Tot(pre.Select(x => x.Item2)),
            };
        }
        tent = SD(o.GetProperty("tent"));
        float[][] C(JsonElement e) =>
            e.EnumerateArray()
                .Select(k => k.EnumerateArray().Select(x => x.GetSingle()).ToArray())
                .ToArray();
        hc = new Curve(C(o.GetProperty("heightCurve")));
        Noise.ND ND(string n)
        {
            var e = o.GetProperty("noise").GetProperty(n);
            float F(string a) => e.GetProperty(a).GetSingle();
            return new Noise.ND
            {
                scale = F("noiseScale"),
                oct = e.GetProperty("octaves").GetInt32(),
                pers = F("persistance"),
                lac = F("lacunarity"),
                blend = F("blend"),
                bs = F("blendStrength"),
                ox = e.GetProperty("offset").GetProperty("x").GetSingle(),
                oy = e.GetProperty("offset").GetProperty("y").GetSingle(),
            };
        }
        main = ND("Noise");
        // GetNextGenOffset() adds 1 per generator, in the order of the lists in the scene's GenerateAllResources.
        // The structure offsets are confirmed against the game's log, the ore and tree offsets are not.
        var order = new Dictionary<string, int>
        {
            { "GenerateTrees", 5 },
            { "GenerateApples", 0 },
            { "GenerateBirch", 6 },
            { "GenerateFir", 7 },
            { "GenerateOak", 8 },
            { "GenerateRocks", 9 },
            { "GenerateIron", 10 },
            { "GenerateGold", 11 },
            { "GenerateMithril", 12 },
            { "GenerateAdamantite", 13 },
            { "GeneratePickupRocks", 14 },
            { "GeneratePickupShrooms", 15 },
            { "GenerateChests", 16 },
            { "GenerateDarkOak", 20 },
            { "GenerateCoal", 21 },
            { "GenerateScanium", 22 },
        };
        foreach (var g in o.GetProperty("gens").EnumerateObject())
        {
            var e = g.Value;
            float F(string a) => e.GetProperty(a).GetSingle();
            var pre = W(e.GetProperty("prefabs"));
            gens[g.Name] = new Gen
            {
                name = g.Name,
                pre = pre,
                tot = Tot(pre.Select(x => x.Item2)),
                thr = F("thr"),
                minH = F("minH"),
                maxH = F("maxH"),
                curve = new Curve(C(e.GetProperty("curve"))),
                nd = ND(e.GetProperty("noise").GetString()),
                randPos = e.GetProperty("randPos").GetInt32(),
                off = order[g.Name],
                minN = e.GetProperty("minN").GetInt32(),
                fall = e.GetProperty("falloff").GetInt32() != 0,
            };
        }
        Mesh3 M(string n)
        {
            var e = o.GetProperty("meshes").GetProperty(n);
            return new Mesh3
            {
                v = e.GetProperty("v")
                    .EnumerateArray()
                    .Select(a => new V3(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle()))
                    .ToArray(),
                t = e.GetProperty("t")
                    .EnumerateArray()
                    .SelectMany(a => a.EnumerateArray().Select(x => x.GetInt32()))
                    .ToArray(),
            };
        }
        cave = M("cave");
        tentM = M("tent");
        boat = M("boat");
    }
}

// The exact world. Every method below repeats the random draws of the game method it is named after, in the same order.
// Heights: the mesh is 241x241 points, 12 units apart; x = (column-120)*12, z = (120-row)*12.
public class World
{
    public const int N = 241;
    const float B = 0.6f * 12f; // worldEdgeBuffer * worldScale
    public const float WaterY = 9.287435f;
    public static readonly string[] Gem = { "Red", "Yellow", "Green", "Blue", "Pink" }; // guardians in spawn order
    public int seed;
    public float[] H = new float[N * N],
        Yc = new float[N * N];
    public Ya Y;

    public World()
    {
        Y = new Ya { w = this };
    }

    // world height of a map point, computed when first asked for
    public class Ya
    {
        public World w;
        public float this[int i]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                float v = w.Yc[i];
                if (float.IsNaN(v))
                    w.Yc[i] = v = Data.hc.E(w.H[i]) * 100f;
                return v;
            }
        }
    }

    public List<Placed> solids = new();
    public V3 boat,
        spawn;
    public bool spawnCenter;
    public List<Poi> caves = new(),
        guardians = new(),
        camps = new(),
        shrines = new(),
        carts = new(),
        houses = new(),
        billy = new();
    public List<Poi> gens = new();
    public string[] chief;
    public List<int> trace = new(); // placed*100 + wanted for each camp object group, as the game logs them

    public void Terrain(int s)
    {
        seed = s;
        solids.Clear();
        caves.Clear();
        guardians.Clear();
        camps.Clear();
        shrines.Clear();
        carts.Clear();
        houses.Clear();
        billy.Clear();
        gens.Clear();
        trace.Clear();
        Noise.Map(s, Data.main, true, H);
        Array.Fill(Yc, float.NaN);
    }

    // height and normal of the terrain mesh
    public bool Ter(float x, float z, out float y, out V3 n)
    {
        y = 0;
        n = default;
        float fj = x / 12f + 120f,
            fi = 120f - z / 12f;
        if (!(fj >= 0 && fj <= 240 && fi >= 0 && fi <= 240))
            return false;
        int j = Math.Min((int)fj, 239),
            i = Math.Min((int)fi, 239);
        float dj = fj - j,
            di = fi - i;
        float a = Y[i * N + j],
            d = Y[(i + 1) * N + j + 1];
        float gj,
            gi;
        if (di >= dj)
        {
            float c = Y[(i + 1) * N + j];
            gj = d - c;
            gi = c - a;
        }
        else
        {
            float c = Y[i * N + j + 1];
            gj = c - a;
            gi = d - c;
        }
        y = a + dj * gj + di * gi;
        n = new V3(-gj / 12f, 1, gi / 12f);
        n = n * (1 / n.Len);
        return true;
    }

    // Physics.Raycast straight down
    public Hit Ray(float x, float z)
    {
        var h = new Hit();
        if (Ter(x, z, out var y, out var n))
        {
            h.ok = true;
            h.p = new V3(x, y, z);
            h.n = n;
            h.kind = "t";
        }
        foreach (var s in solids)
            s.Down(x, z, ref h);
        return h;
    }

    // sphere falling on an edge or a vertex
    static void Seg(
        V3 A,
        V3 E,
        float cx,
        float cz,
        float r,
        ref float best,
        ref V3 bp,
        ref bool upd
    )
    {
        float dx = E.x - A.x,
            dy = E.y - A.y,
            dz = E.z - A.z;
        float a = dx * dx + dz * dz;
        if (a < 1e-9f)
        {
            var P = dy > 0 ? E : A;
            float q = r * r - (P.x - cx) * (P.x - cx) - (P.z - cz) * (P.z - cz);
            if (q < 0)
                return;
            float f = P.y + MathF.Sqrt(q);
            if (f > best)
            {
                best = f;
                bp = P;
                upd = true;
            }
            return;
        }
        float b = dx * (A.x - cx) + dz * (A.z - cz),
            c0 = (A.x - cx) * (A.x - cx) + (A.z - cz) * (A.z - cz);
        float R2 = r * r - c0 + b * b / a;
        if (R2 < 0)
            return;
        float u = dy * MathF.Sqrt(R2) / MathF.Sqrt(a * (a + dy * dy));
        float s = u - b / a;
        s =
            s < 0 ? 0
            : s > 1 ? 1
            : s;
        u = s + b / a;
        float rad = R2 - a * u * u;
        if (rad < 0)
            return;
        float g = A.y + s * dy + MathF.Sqrt(rad);
        if (g > best)
        {
            best = g;
            bp = new V3(A.x + s * dx, A.y + s * dy, A.z + s * dz);
            upd = true;
        }
    }

    // sphere falling on a triangle
    static void SphTri(
        V3 a,
        V3 b,
        V3 c,
        float cx,
        float cz,
        float r,
        ref float best,
        ref V3 bp,
        ref V3 bn,
        ref bool upd
    )
    {
        var n = V3.Cross(b - a, c - a);
        float l = n.Len;
        if (l < 1e-12f)
            return;
        n = n * (1 / l);
        if (n.y <= 1e-6f)
            return;
        float cy = a.y + (r - n.x * (cx - a.x) - n.z * (cz - a.z)) / n.y;
        float px = cx - n.x * r,
            pz = cz - n.z * r;
        float w0 = (b.z - pz) * (c.x - px) - (b.x - px) * (c.z - pz),
            w1 = (c.z - pz) * (a.x - px) - (c.x - px) * (a.z - pz),
            w2 = (a.z - pz) * (b.x - px) - (a.x - px) * (b.z - pz);
        if (w0 >= 0 && w1 >= 0 && w2 >= 0)
        {
            if (cy > best)
            {
                best = cy;
                bp = new V3(px, cy - n.y * r, pz);
                bn = n;
                upd = true;
            }
            return;
        }
        bool e = false;
        Seg(a, b, cx, cz, r, ref best, ref bp, ref e);
        Seg(b, c, cx, cz, r, ref best, ref bp, ref e);
        Seg(c, a, cx, cz, r, ref best, ref bp, ref e);
        if (e)
        {
            bn = (new V3(cx, best, cz) - bp) * (1 / r);
            upd = true;
        }
    }

    V3 VP(int i, int j) => new((j - 120) * 12f, Y[i * N + j], (120 - i) * 12f);

    // Physics.SphereCast straight down
    public Hit Sph(float x, float z, float r)
    {
        var h = new Hit();
        float best = -1e9f;
        V3 bp = default,
            bn = default;
        int i0 = Math.Max(0, (int)MathF.Floor(120f - (z + r) / 12f)),
            i1 = Math.Min(239, (int)MathF.Floor(120f - (z - r) / 12f)),
            j0 = Math.Max(0, (int)MathF.Floor((x - r) / 12f + 120f)),
            j1 = Math.Min(239, (int)MathF.Floor((x + r) / 12f + 120f));
        for (int i = i0; i <= i1; i++)
        for (int j = j0; j <= j1; j++)
        {
            V3 a = VP(i, j),
                d = VP(i + 1, j + 1);
            bool u = false;
            SphTri(a, d, VP(i + 1, j), x, z, r, ref best, ref bp, ref bn, ref u);
            SphTri(d, a, VP(i, j + 1), x, z, r, ref best, ref bp, ref bn, ref u);
            if (u)
            {
                h.ok = true;
                h.kind = "t";
            }
        }
        foreach (var s in solids)
        {
            float ddx = x - s.c.x,
                ddz = z - s.c.z,
                rr = s.rad + r;
            if (ddx * ddx + ddz * ddz > rr * rr)
                continue;
            bool u = false;
            for (int k = 0; k < s.t.Length; k += 3)
                SphTri(
                    s.v[s.t[k]],
                    s.v[s.t[k + 1]],
                    s.v[s.t[k + 2]],
                    x,
                    z,
                    r,
                    ref best,
                    ref bp,
                    ref bn,
                    ref u
                );
            if (u)
            {
                h.ok = true;
                h.kind = s.kind;
            }
        }
        h.p = bp;
        h.n = bn;
        return h;
    }

    public static bool Grass(float y) => y / 100f >= 0.17f;

    public static bool Dry(float y) => y / 100f >= 0.14f;

    static bool Flat(V3 n) => MathF.Acos(MathF.Min(1, n.y)) * 57.29578f <= 15f;

    static (float, float) Pos(ref Rng r)
    {
        double a = r.D() * 2.0 - 1.0;
        float x = (float)((double)(float)a * 241f / 2f);
        double b = r.D() * 2.0 - 1.0;
        float z = (float)((double)(float)b * 241f / 2f);
        return (x * B, z * B);
    }

    static int Pick((string, float)[] t, float tot, ref Rng r)
    {
        float n = (float)r.D(),
            c = 0;
        for (int i = 0; i < t.Length; i++)
        {
            c += t[i].Item2;
            if (n < c / tot)
                return i;
        }
        return 0;
    }

    // LootDrop.GetLoot + Chest.InitChest: item names only, because the amounts are not seeded
    public static string[] Loot(LootT t, ref Rng r, int size = 21)
    {
        int cnt = 0;
        Span<int> it = stackalloc int[32];
        for (int i = 0; i < t.p.Length; i++)
            if (r.D() < t.p[i])
                it[cnt++] = i;
        // Chest.InitChest calls list.Remove(num), which removes the value num, not the index.
        // A later item can therefore land in a used cell and erase the earlier item.
        Span<int> cell = stackalloc int[32];
        for (int i = 0; i < size; i++)
            cell[i] = -1;
        uint have = (1u << size) - 1;
        int n = size;
        for (int i = 0; i < cnt; i++)
        {
            int num = r.N(0, n);
            if ((have >> num & 1) != 0)
            {
                have &= ~(1u << num);
                n--;
            }
            cell[num] = i;
        }
        var o = new List<string>();
        for (int i = 0; i < cnt; i++)
        {
            bool live = false;
            for (int k = 0; k < size; k++)
                if (cell[k] == i)
                    live = true;
            if (live)
            {
                int q = it[i];
                o.Add(t.lo[q] == t.hi[q] ? t.item[q] : t.item[q] + " ×" + t.lo[q] + "–" + t.hi[q]);
            }
        }
        return o.ToArray();
    }

    static List<string[]> Chests(ChestDef c, ref Rng r)
    {
        var l = new List<string[]>();
        int num = r.N(0, c.n) + 1;
        int left = c.n;
        for (int k = 0; k < num; k++)
        {
            r.N(0, left);
            left--;
            r.N(0, c.tables.Length);
            float n = (float)r.D(),
                s = 0;
            int ti = 0;
            for (int i = 0; i < c.tables.Length; i++)
            {
                s += c.tables[i].w;
                if (n < s / c.tot)
                {
                    ti = i;
                    break;
                }
            }
            l.Add(Loot(Data.loot[c.tables[ti].table], ref r));
        }
        return l;
    }

    static List<string[]> Pows(SDef s, ref Rng r)
    {
        var l = new List<string[]>();
        int num = r.N(0, s.pn) + 1;
        int left = s.pn;
        for (int k = 0; k < num; k++)
        {
            r.N(0, left);
            left--;
            l.Add(new[] { s.ptypes[Pick(s.ptypes, s.ptot, ref r)].Item1 });
        }
        return l;
    }

    static int PickS(Spawner s, ref Rng r)
    {
        float n = (float)r.D(),
            c = 0;
        for (int i = 0; i < s.pre.Length; i++)
        {
            c += s.pre[i].w;
            if (n < c / s.tot)
                return i;
        }
        return 0;
    }

    // GenerateBoat: from a random direction on the map edge, look inwards until the shore is hit
    public void Boat()
    {
        boat = Shore(seed, (float x, float z, out float h) => Ter(x, z, out h, out _));
        solids.Add(Placed.Boat(boat));
    }

    public delegate bool Ground(float x, float z, out float h);

    // Where the horizontal ray, one unit above the water, first meets land. The ground is flat between the ray's crossings with
    // grid lines and cell diagonals, so looking at the crossings misses no strip of land, however thin.
    public static V3 Shore(int seed, Ground ground)
    {
        const float y = WaterY + 1f,
            edge = 12f * 120.5f;
        var r = new Rng(seed);
        Span<float> rate = stackalloc float[3]; // crossings per unit: x lines, z lines, diagonals
        Span<int> next = stackalloc int[3];
        for (int t = 0; t < 10001; t++)
        {
            float x = (float)(r.D() - 0.5),
                z = (float)(r.D() - 0.5);
            float l = MathF.Sqrt(x * x + z * z);
            x /= l;
            z /= l;
            rate[0] = MathF.Abs(x) / 12f + 1e-9f;
            rate[1] = MathF.Abs(z) / 12f + 1e-9f;
            rate[2] = MathF.Abs(x + z) / 12f + 1e-9f;
            for (int i = 0; i < 3; i++)
                next[i] = (int)(edge * rate[i]);
            float last = edge,
                low = 1e9f; // the crossing before: distance from the centre and height
            while (true)
            {
                int k = 0;
                for (int i = 1; i < 3; i++)
                    if (next[i] / rate[i] > next[k] / rate[k])
                        k = i;
                float q = next[k]-- / rate[k];
                if (q < -edge)
                    break;
                if (!ground(x * q, z * q, out var h))
                    h = 1e9f; // a ray that starts under the ground passes through it from below, as in the game
                if (h >= y && low < y)
                {
                    q = last + (q - last) * (y - low) / (h - low);
                    return new V3(x * q, y, z * q);
                }
                last = q;
                low = h;
            }
        }
        return default;
    }

    public void Caves()
    {
        var r = new Rng(seed + 1);
        var s = Data.sp["CaveSpawner"];
        int num = 0,
            n2 = 0;
        while (num < s.n)
        {
            n2++;
            var (x, z) = Pos(ref r);
            var h = Ray(x, z);
            if (h.ok)
            {
                if (!Grass(h.p.y) || !Flat(h.n))
                    continue;
                num++;
                PickS(s, ref r);
                r.I(); // turn around the vertical axis
                // shortcut: shrines, carts and huts are placed later and may see the turned cave and tents; turn them if one
                // of those ever differs from the game's log
                var sd = s.pre[0].s;
                var p = new Poi
                {
                    type = "Cave",
                    p = h.p,
                    extra = new(),
                };
                p.chests = Chests(sd.chests, ref r);
                foreach (var q in sd.res)
                {
                    int c = r.N(q.min, q.n);
                    int left = q.n;
                    for (int k = 0; k < c; k++)
                    {
                        r.N(0, left);
                        left--;
                        r.N(0, q.types.Length);
                        if (q.rot)
                        {
                            r.D();
                            r.D();
                            r.D();
                        }
                        p.extra.Add(q.types[Pick(q.types, q.tot, ref r)].Item1);
                    }
                }
                caves.Add(p);
                solids.Add(Placed.Cave(h.p));
            }
            if ((n2 > s.n * 2 && num >= 1) || n2 > s.n * 10)
                break;
        }
    }

    public void Guardians()
    {
        var r = new Rng(seed + 2);
        int num = 0,
            n2 = 0;
        while (num < 5)
        {
            n2++;
            var (x, z) = Pos(ref r);
            var h = Ray(x, z);
            if (h.ok)
            {
                if (!Grass(h.p.y) || !Flat(h.n))
                    continue;
                num++;
                r.D();
                guardians.Add(new Poi { type = "Guardian" + num, p = h.p });
            }
            if (n2 > 500)
                break;
        }
    }

    public void Camps()
    {
        var r = new Rng(seed + 3);
        var hs = Data.sp["HouseGen"];
        int num = 0,
            n2 = 0;
        while (num < 3)
        {
            n2++;
            var (x, z) = Pos(ref r);
            var h = Ray(x, z);
            if (h.ok)
            {
                if (!Grass(h.p.y) || !Flat(h.n))
                    continue;
                num++;
                r.D();
                var c = new Poi
                {
                    type = "Camp",
                    p = h.p,
                    chests = new(),
                    extra = new(),
                };
                r.N(6, 10);
                int hut = r.N(2, 4),
                    am = r.N(2, 3),
                    fi = r.N(2, 4),
                    ba = r.N(2, 7),
                    lo = r.N(2, 8),
                    lp = r.N(2, 5),
                    rp = r.N(2, 5);
                last.Clear();
                int cc = Spawn(h.p, 1, ref r, false);
                if (cc == 1)
                {
                    c.q = last[0];
                    c.hasQ = true;
                }
                last.Clear();
                trace.Add(cc * 100 + 1);
                c.extra.Add(cc == 1 ? "chief" : "nochief");
                int hc = Spawn(h.p, hut, ref r, true);
                c.tents.AddRange(last);
                trace.Add(hc * 100 + hut);
                for (int k = 0; k < hc; k++)
                    c.chests.AddRange(Chests(Data.tent.chests, ref r));
                foreach (var q in new[] { fi, ba, lo, lp, rp })
                    trace.Add(Spawn(h.p, q, ref r, false) * 100 + q);
                for (int k = 0; k < am; k++)
                {
                    var sd = hs.pre[PickS(hs, ref r)].s;
                    if (Find(h.p, ref r, out var hh))
                    {
                        var hp = new Poi { type = sd.name, p = hh.p };
                        if (sd.chests != null)
                            hp.chests = Chests(sd.chests, ref r);
                        if (sd.pn > 0)
                            hp.chests = Pows(sd, ref r);
                        houses.Add(hp);
                        hp.extra = new() { "camp" };
                    }
                }
                camps.Add(c);
            }
            if ((n2 > 6 && num >= 1) || n2 > 30)
                break;
        }
    }

    // GenerateCamp.FindPos: a point on a sphere of radius 80, dropped onto the ground, so 0 to 80 units away
    bool Find(V3 c, ref Rng r, out Hit h)
    {
        float x = (float)r.D() * 2f - 1f,
            y = (float)r.D() * 2f - 1f,
            z = (float)r.D() * 2f - 1f;
        float l = MathF.Sqrt(x * x + y * y + z * z);
        h = default;
        if (l < 1e-5f)
        {
            x = y = z = 0;
            l = 1;
        }
        h = Sph(c.x + x / l * 80f, c.z + z / l * 80f, 1f);
        if (!h.ok)
            return false;
        if (h.kind == "tent")
            return false;
        return Dry(h.p.y);
    }

    List<V3> last = new();

    int Spawn(V3 c, int n, ref Rng r, bool tent)
    {
        int k = 0;
        for (int i = 0; i < n; i++)
            if (Find(c, ref r, out var h))
            {
                k++;
                last.Add(h.p);
                if (tent)
                {
                    // Physics.autoSyncTransforms is off, so rays in the same frame see the tent before it is turned
                    var q = Quat.Look(h.n);
                    solids.Add(new Placed("tent", Data.tentM, h.p, q, 1.33719f));
                }
            }
        return k;
    }

    public void Shrines()
    {
        var r = new Rng(seed + 17);
        var s = Data.sp["ShrineGenerator"];
        for (int i = 0; i < s.n; i++)
        {
            var (x, z) = Pos(ref r);
            var h = Ray(x, z);
            if (h.ok && Grass(h.p.y))
                shrines.Add(new Poi { type = s.pre[PickS(s, ref r)].s.name, p = h.p });
        }
    }

    // StructureSpawner without the slope check
    void Struct(string g, int off, List<Poi> o)
    {
        var r = new Rng(seed + off);
        var s = Data.sp[g];
        for (int i = 0; i < s.n; i++)
        {
            var (x, z) = Pos(ref r);
            var h = Ray(x, z);
            if (h.ok && Grass(h.p.y))
            {
                var sd = s.pre[PickS(s, ref r)].s;
                var p = new Poi { type = sd.name, p = h.p };
                if (sd.chests != null)
                    p.chests = Chests(sd.chests, ref r);
                if (sd.pn > 0)
                    p.chests = Pows(sd, ref r);
                o.Add(p);
            }
        }
    }

    public void Carts() => Struct("StructuresGen", 18, carts);

    public void Houses() => Struct("HouseGen", 19, houses);

    public void Billy()
    {
        var r = new Rng(seed + 23);
        int num = 0,
            n2 = 0;
        while (num < 1)
        {
            n2++;
            var (x, z) = Pos(ref r);
            var h = Ray(x, z);
            if (h.ok)
            {
                if (!Grass(h.p.y) || !Flat(h.n))
                    continue;
                num++;
                r.D();
                billy.Add(new Poi { type = "Billy", p = h.p });
            }
            if ((n2 > 2 && num >= 1) || n2 > 10)
                break;
        }
    }

    public void Chief()
    {
        var r = new Rng(seed);
        chief = Loot(Data.loot[Data.chief], ref r);
    }

    // GameManager.FindSurvivalSpawnPositions: a random point, or the map centre when that point is water; then up to 50 units of scatter
    public void SpawnPt()
    {
        var u = new URand(seed);
        var (a, b) = u.Circle();
        float x = a * 1100f,
            z = b * 1100f;
        V3 c = default;
        spawnCenter = true;
        var h = Ray(x, z);
        if (h.ok && Dry(h.p.y))
        {
            c = h.p;
            spawnCenter = false;
        }
        spawn = c;
        for (int j = 0; j < 100; j++)
        {
            var (p, q) = u.Circle();
            var k = Ray(c.x + p * 50f, c.z + q * 50f);
            if (k.ok && Dry(k.p.y))
            {
                spawn = k.p;
                return;
            }
        }
        spawn = new V3(0, 50, 0);
    }

    float[] nm = new float[N * N];

    public void Resource(string g)
    {
        var d = Data.gens[g];
        var r = new Rng(seed);
        Noise.Map(seed + d.off, d.nd, d.fall, nm);
        int n4 = 0,
            n5 = 0;
        while (n4 < d.minN && n5 < 100)
        {
            n5++;
            for (int j = 0; j < N; j++)
            for (int k = 0; k < N; k++)
            {
                float h = H[j * N + k];
                if (h < d.minH || h > d.maxH)
                    continue;
                float n6 = nm[j * N + k];
                if (n6 < d.thr)
                    continue;
                n6 = (n6 - d.thr) / (1f - d.thr);
                float n7 = d.curve.E((float)r.D());
                if (!(n7 > 1f - n6))
                    continue;
                float x = (k - 120) * 12f + r.N(-d.randPos, d.randPos),
                    z = (120 - j) * 12f + r.N(-d.randPos, d.randPos);
                r.D();
                r.D();
                r.D();
                r.D();
                n4++;
                int t = Pick(d.pre, d.tot, ref r);
                Ter(x, z, out var y, out _);
                gens.Add(new Poi { type = d.pre[t].Item1, p = new V3(x, y, z) });
            }
        }
    }

    public void Structures(int s)
    {
        Start(s);
        Finish();
    }

    // everything that decides which weapons a world has
    public void Start(int s)
    {
        Terrain(s);
        Boat();
        Caves();
        Chief();
    }

    public void Finish()
    {
        Guardians();
        Camps();
        Shrines();
        Carts();
        Houses();
        Billy();
        SpawnPt();
    }
}

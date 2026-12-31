using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// Fast screen. Same random draws and noise as World, but the map's lowest and highest noise value (needed to scale every
// height) are estimated, heights are computed only where needed, and only the boat and caves count as obstacles.
public unsafe class Approx
{
    [DllImport("fast"), SuppressGCTransition]
    static extern void fast_minmax(
        float* X,
        float* Y,
        double* am,
        int K,
        int W,
        float* mn,
        float* mx
    );

    const int K = 16, // peaks to try and window around each; finds the right extremes in 99.5% of worlds
        W = 3;
    const int N = 241;
    float* X,
        Y;
    double* am;
    int oc;
    float mn,
        inv;
    float* Hc;
    int* tag;
    int cur;
    public V3 spawn,
        boat;
    public V3[] g = new V3[5],
        cave = new V3[3];
    public int ng,
        nc;
    public bool[] nb = new bool[3];
    public int[] ruby = new int[3];

    public Approx()
    {
        _ = Noise.Fall; // runs Noise's static constructor, which fills the tables in fast.c
        float* F(int n) => (float*)NativeMemory.AllocZeroed((nuint)n * 4);
        // shortcut: 8 octaves at most, enlarge if the game's noise settings change
        X = F(8 * N);
        Y = F(8 * N);
        am = (double*)NativeMemory.Alloc(64);
        Hc = F(N * N);
        tag = (int*)NativeMemory.AllocZeroed((nuint)(N * N * 4));
    }

    public void Prep(int seed)
    {
        cur++;
        var d = Data.main;
        var r = new Rng(seed);
        r.N(0, 10000);
        oc = d.oct;
        double sc = d.scale;
        float amp = 1,
            fr = 1;
        for (int l = 0; l < oc; l++)
        {
            float ax = (float)((double)(float)r.N(-100000, 100000) + d.ox),
                ay = (float)((double)(float)r.N(-100000, 100000) + d.oy);
            am[l] = amp;
            double f = fr,
                fb = f * d.blend;
            for (int k = 0; k < N; k++)
            {
                double b = ((double)k - 120.5) / sc;
                float a2 = (float)(b * fb + ax);
                X[l * N + k] = (float)(b * f + ax + (double)a2 * d.bs);
                float d1 = (float)(b * f + ay),
                    d2 = (float)(b * fb + ay);
                Y[l * N + k] = (float)((double)d1 + (double)d2 * d.bs);
            }
            amp = (float)((double)amp * d.pers);
            fr = (float)((double)fr * d.lac);
        }
        float a,
            b1;
        fast_minmax(X, Y, am, K, W, &a, &b1);
        mn = a;
        inv = 1f / (b1 - a);
    }

    float Ht(int i, int j)
    {
        int q = i * N + j;
        if (tag[q] == cur)
            return Hc[q];
        float s = 0;
        for (int l = 0; l < oc; l++)
            s += (Noise.Perlin(X[l * N + j], Y[l * N + i]) * 2f - 1f) * (float)am[l];
        float v = (s - mn) * inv;
        v =
            v < 0 ? 0
            : v > 1 ? 1
            : v;
        v -= Noise.Fall[q];
        v = v < 0 ? 0 : v;
        v = Data.hc.E(v) * 100f;
        tag[q] = cur;
        Hc[q] = v;
        return v;
    }

    bool Ter(float x, float z, out float y, out float ny)
    {
        y = 0;
        ny = 0;
        float fj = x / 12f + 120f,
            fi = 120f - z / 12f;
        if (!(fj >= 0 && fj <= 240 && fi >= 0 && fi <= 240))
            return false;
        int j = Math.Min((int)fj, 239),
            i = Math.Min((int)fi, 239);
        float dj = fj - j,
            di = fi - i;
        float a = Ht(i, j),
            d = Ht(i + 1, j + 1),
            gj,
            gi;
        if (di >= dj)
        {
            float c = Ht(i + 1, j);
            gj = d - c;
            gi = c - a;
        }
        else
        {
            float c = Ht(i, j + 1);
            gj = c - a;
            gi = d - c;
        }
        y = a + dj * gj + di * gi;
        ny = 1f / MathF.Sqrt(1 + (gj * gj + gi * gi) / 144f);
        return true;
    }

    static (float, float) Pos(ref Rng r)
    {
        float x = (float)((double)(float)(r.D() * 2.0 - 1.0) * 120.5),
            z = (float)((double)(float)(r.D() * 2.0 - 1.0) * 120.5);
        return (x * 7.2f, z * 7.2f);
    }

    const float Fl = 0.96592583f; // cos 15 degrees, the steepest ground a structure accepts

    static readonly float CaveSize = Placed.Cave(default).rad,
        BoatSize = Placed.Boat(default).rad;

    // Does a structure fit here? Like World.Ray, spots can land on the boat or on a cave.
    bool Acc(float x, float z, out V3 p)
    {
        var h = new Hit
        {
            ok = Ter(x, z, out var y, out var ny),
            p = new V3(x, y, z),
            n = new V3(0, ny, 0),
        };
        if (boat.DistXZ(h.p) < BoatSize)
            Placed.Boat(boat).Down(x, z, ref h);
        for (int i = 0; i < nc; i++)
            if (cave[i].DistXZ(h.p) < CaveSize)
                Placed.Cave(cave[i]).Down(x, z, ref h);
        p = h.p;
        return h.ok && p.y >= 17f && h.n.y >= Fl;
    }

    // First filter: false when the random draws rule out a top weapon. Exact for the spear, which is one fixed draw.
    // For caves, one of the draws has to be below the weapon's chance; 300 draws cover all three caves.
    public static bool CouldHaveWeapon(int seed, out bool spear)
    {
        var chief = new Rng(seed);
        for (int i = 0; i < Spear; i++)
            chief.I();
        spear = chief.D() < Data.loot[Data.chief].p[Spear];
        if (spear)
            return true;
        var cave = new Rng(seed + 1);
        for (int i = 0; i < 300; i++)
            if (cave.D() < WeaponChance)
                return true;
        return false;
    }

    // Second filter, still without terrain: five of the first guardian spots near enough to the way from spawn to boat.
    // A guess, not a guarantee: the boat's distance from the centre and the spots the terrain rejects are not known yet.
    public static bool CouldBeShort(int seed, float limit)
    {
        var u = new URand(seed);
        var (a, b) = u.Circle();
        float rx = a * 1100f,
            rz = b * 1100f,
            rr = MathF.Sqrt(rx * rx + rz * rz);
        var boat = new Rng(seed);
        float bx = (float)(boat.D() - 0.5),
            bz = (float)(boat.D() - 0.5);
        float l = BoatRadius / MathF.Sqrt(bx * bx + bz * bz);
        bx *= l;
        bz *= l;
        bool centre = rr > 500 && BoatRadius < limit; // a spawn point in water moves to the centre
        if (!centre && Far(rx, rz, bx, bz) > limit)
            return false;
        Span<float> g = stackalloc float[2 * Spots];
        var r = new Rng(seed + 2);
        for (int i = 0; i < Spots; i++)
            (g[2 * i], g[2 * i + 1]) = Pos(ref r);
        return Enough(g, rx, rz, bx, bz, limit) || centre && Enough(g, 0, 0, bx, bz, limit);
    }

    const float BoatRadius = 930;
    const int Spots = 14;
    static readonly int Spear = Array.IndexOf(Data.loot[Data.chief].item, "Chiefs Spear");
    static readonly double WeaponChance = CaveLoot().p[
        Array.IndexOf(CaveLoot().item, "Night Blade")
    ];

    static LootT CaveLoot() => Data.loot[Data.sp["CaveSpawner"].pre[0].s.chests.tables[0].table];

    static float Far(float x, float z, float a, float b) =>
        MathF.Sqrt((x - a) * (x - a) + (z - b) * (z - b));

    // at least five guardian spots inside the ellipse spawn - boat
    static bool Enough(Span<float> g, float sx, float sz, float bx, float bz, float limit)
    {
        int n = 0;
        for (int i = 0; i < g.Length; i += 2)
            if (Far(g[i], g[i + 1], sx, sz) + Far(g[i], g[i + 1], bx, bz) <= limit)
                n++;
        return n >= 5;
    }

    // Third filter: straight-line route on the approximate terrain. A spear's place is not known yet, so it counts as free.
    public float Route(int seed, bool spear)
    {
        Prep(seed);
        Boat(seed);
        Caves(seed);
        bool weapon = spear,
            rubies = false;
        for (int i = 0; i < nc; i++)
        {
            weapon |= nb[i];
            rubies |= ruby[i] >= 3;
        }
        if (!weapon || !rubies)
            return 1e9f;
        Guards(seed);
        if (ng < 5)
            return 1e9f;
        Spawn(seed);
        float best = 1e9f;
        for (int i = 0; i < nc; i++)
        {
            if (ruby[i] < 3)
                continue;
            if (spear)
                best = MathF.Min(best, global::Route.Best(spawn, g, cave[i], boat, null));
            for (int k = 0; k < nc; k++)
                if (nb[k])
                    best = MathF.Min(
                        best,
                        cave[k].DistXZ(spawn) + global::Route.Best(cave[k], g, cave[i], boat, null)
                    );
        }
        return best;
    }

    public void Spawn(int seed)
    {
        var u = new URand(seed);
        var (a, b) = u.Circle();
        float sx = a * 1100f,
            sz = b * 1100f;
        spawn = Ter(sx, sz, out var y, out _) && y >= 14f ? new V3(sx, y, sz) : new V3(0, 0, 0);
    }

    public void Guards(int seed)
    {
        var r = new Rng(seed + 2);
        ng = 0;
        for (int k = 0; k < 500 && ng < 5; k++)
        {
            var (x, z) = Pos(ref r);
            if (!Acc(x, z, out var p))
                continue;
            r.D();
            g[ng++] = p;
        }
    }

    public void Boat(int seed)
    {
        var r = new Rng(seed);
        for (int t = 0; t < 50; t++)
        {
            float x = (float)(r.D() - 0.5),
                z = (float)(r.D() - 0.5);
            float l = MathF.Sqrt(x * x + z * z);
            x /= l;
            z /= l;
            float y = World.WaterY + 1,
                sea = 1446;
            for (float q = 1446; q > 0; q -= 3)
            {
                if (!Ter(x * q, z * q, out var h, out _) || h < y)
                {
                    sea = q;
                    continue;
                }
                float land = q;
                for (int i = 0; i < 6; i++)
                {
                    float m = (sea + land) / 2;
                    if (Ter(x * m, z * m, out h, out _) && h >= y)
                        land = m;
                    else
                        sea = m;
                }
                boat = new V3(x * land, y, z * land);
                return;
            }
        }
    }

    public void Caves(int seed)
    {
        var r = new Rng(seed + 1);
        var s = Data.sp["CaveSpawner"];
        var sd = s.pre[0].s;
        var lt = Data.loot[sd.chests.tables[0].table];
        int num = 0,
            n2 = 0;
        nc = 0;
        while (num < 3)
        {
            n2++;
            var (x, z) = Pos(ref r);
            if (Acc(x, z, out var p))
            {
                num++;
                r.I();
                r.I();
                bool has = false;
                int m = r.N(0, 2) + 1;
                for (int k = 0; k < m; k++)
                {
                    r.I();
                    r.I();
                    r.I();
                    int c = 0;
                    for (int i = 0; i < lt.p.Length; i++)
                        if (r.D() < lt.p[i])
                        {
                            c++;
                            if (lt.item[i] is "Night Blade" or "Gronks Sword")
                                has = true;
                        }
                    for (int i = 0; i < c; i++)
                        r.I();
                }
                int rb = 0;
                for (int ri = 0; ri < sd.res.Count; ri++)
                {
                    var q = sd.res[ri];
                    int c = r.N(q.min, q.n);
                    for (int k = 0; k < c; k++)
                    {
                        r.I();
                        r.I();
                        if (q.rot)
                        {
                            r.I();
                            r.I();
                            r.I();
                        }
                        r.I();
                    }
                    if (ri == 1)
                        rb = c;
                }
                nb[nc] = has;
                ruby[nc] = rb;
                cave[nc++] = p;
            }
            else
                continue;
            if ((n2 > 6 && num >= 1) || n2 > 30)
                break;
        }
    }
}

public static class Route
{
    // shortest S -> weapon -> {5 guardians, one ruby cave} -> boat; returns length and visiting order (0-4 guardians, 5 cave)
    [ThreadStatic]
    static float[] dp;

    [ThreadStatic]
    static sbyte[] par;

    public static float Best(V3 w, V3[] g, V3 r, V3 b, int[] ord)
    {
        dp ??= new float[64 * 6];
        par ??= new sbyte[64 * 6];
        Span<V3> n = stackalloc V3[6];
        for (int i = 0; i < 5; i++)
            n[i] = g[i];
        n[5] = r;
        Span<float> D = stackalloc float[36];
        for (int i = 0; i < 6; i++)
        for (int j = 0; j < 6; j++)
            D[i * 6 + j] = n[i].DistXZ(n[j]);
        for (int m = 1; m < 64; m++)
        for (int i = 0; i < 6; i++)
        {
            float v = 1e9f;
            if ((m >> i & 1) != 0)
            {
                int pm = m ^ (1 << i);
                if (pm == 0)
                {
                    v = w.DistXZ(n[i]);
                    par[m * 6 + i] = -1;
                }
                else
                    for (int j = 0; j < 6; j++)
                        if ((pm >> j & 1) != 0)
                        {
                            float t = dp[pm * 6 + j] + D[j * 6 + i];
                            if (t < v)
                            {
                                v = t;
                                par[m * 6 + i] = (sbyte)j;
                            }
                        }
            }
            dp[m * 6 + i] = v;
        }
        float best = 1e9f;
        int e = 0;
        for (int i = 0; i < 6; i++)
        {
            float t = dp[63 * 6 + i] + n[i].DistXZ(b);
            if (t < best)
            {
                best = t;
                e = i;
            }
        }
        if (ord != null)
        {
            int m = 63;
            for (int k = 5; k >= 0; k--)
            {
                ord[k] = e;
                int p = par[m * 6 + e];
                m ^= 1 << e;
                e = p;
            }
        }
        return best;
    }
}

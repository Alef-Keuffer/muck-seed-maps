using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// Fast screen. Same random draws and noise as World, but the map's lowest and highest noise value (needed to scale every
// height) are estimated, heights are computed only where needed, and objects are ignored as obstacles.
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

    const int K = 4,
        W = 4;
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
        boat,
        chief;
    public V3[] g = new V3[5],
        cave = new V3[3];
    public int ng,
        nc;
    public bool[] nb = new bool[3];
    public int[] ruby = new int[3];

    public Approx()
    {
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

    bool Acc(float x, float z, out V3 p)
    {
        bool ok = Ter(x, z, out var y, out var ny) && y >= 17f && ny >= Fl;
        p = new V3(x, y, z);
        return ok;
    }

    // RNG-only necessary condition for a total route <= T: enough guardian attempts and a cave attempt inside the spawn-boat ellipse
    public static bool CouldBeShort(int seed, float dw, float T)
    {
        var u = new URand(seed);
        var (a, b) = u.Circle();
        float rx = a * 1100f,
            rz = b * 1100f,
            rr = MathF.Sqrt(rx * rx + rz * rz);
        var bt = new Rng(seed);
        float bx = (float)(bt.D() - 0.5),
            bz = (float)(bt.D() - 0.5);
        float l = MathF.Sqrt(bx * bx + bz * bz);
        bx *= 930f / l;
        bz *= 930f / l;
        Span<float> px = stackalloc float[14],
            pz = stackalloc float[14],
            cx = stackalloc float[8],
            cz = stackalloc float[8],
            mx = stackalloc float[7],
            mz = stackalloc float[7];
        bool have = false;
        for (int o = 0; o < 2; o++)
        {
            if (o == 0 ? rr > 1000 : rr < 650)
                continue;
            float sx = o == 0 ? rx : 0,
                sz = o == 0 ? rz : 0;
            if (MathF.Sqrt((sx - bx) * (sx - bx) + (sz - bz) * (sz - bz)) > T)
                continue;
            if (!have)
            {
                have = true;
                var g = new Rng(seed + 2);
                for (int i = 0; i < 14; i++)
                    (px[i], pz[i]) = Pos(ref g);
                g = new Rng(seed + 1);
                for (int i = 0; i < 8; i++)
                    (cx[i], cz[i]) = Pos(ref g);
                g = new Rng(seed + 3);
                for (int i = 0; i < 7; i++)
                    (mx[i], mz[i]) = Pos(ref g);
            }
            bool near = false;
            for (int i = 0; i < 7; i++)
                if ((mx[i] - sx) * (mx[i] - sx) + (mz[i] - sz) * (mz[i] - sz) < dw * dw)
                {
                    near = true;
                    break;
                }
            if (!near)
                continue;
            float E(float x, float z) =>
                MathF.Sqrt((x - sx) * (x - sx) + (z - sz) * (z - sz))
                + MathF.Sqrt((x - bx) * (x - bx) + (z - bz) * (z - bz));
            int n = 0;
            for (int i = 0; i < 14; i++)
                if (E(px[i], pz[i]) <= T)
                    n++;
            if (n < 5)
                continue;
            for (int i = 0; i < 8; i++)
                if (E(cx[i], cz[i]) <= T)
                    return true;
        }
        return false;
    }

    // position of the first cave when `rejected` earlier spots failed; false when the chest layout does not fit the tested roll
    public static bool FirstCave(
        int absSeed,
        int rejected,
        int firstChestItems,
        LootT loot,
        out float x,
        out float z
    )
    {
        var r = new Rng(absSeed);
        x = z = 0;
        for (int k = 0; k <= rejected; k++)
            (x, z) = Pos(ref r);
        r.I();
        r.I();
        int chests = r.N(0, 2) + 1;
        if (firstChestItems < 0)
            return true;
        if (chests < 2)
            return false;
        r.I();
        r.I();
        r.I();
        int c = 0;
        foreach (var p in loot.p)
            if (r.D() < p)
                c++;
        return c == firstChestItems;
    }

    public static bool SpawnNear(int seed, float x, float z, float d)
    {
        var u = new URand(seed);
        var (a, b) = u.Circle();
        float ax = a * 1100f - x,
            az = b * 1100f - z;
        return ax * ax + az * az < d * d || x * x + z * z < d * d;
    }

    // approximate full route, or 1e9 when there is no top weapon near spawn
    public float Route(int s, bool bladeOnly, float dw, out bool both)
    {
        both = false;
        Prep(s);
        Spawn(s);
        V3 w1 = default,
            w2 = default;
        bool h1 = false,
            h2 = false;
        if (!bladeOnly)
        {
            if (!Camp1(s) || chief.DistXZ(spawn) > dw)
                return 1e9f;
            h1 = true;
            w1 = chief;
        }
        Caves(s);
        for (int i = 0; i < nc; i++)
            if (nb[i] && cave[i].DistXZ(spawn) <= dw)
            {
                h2 = true;
                w2 = cave[i];
            }
        if (!h1 && !h2)
            return 1e9f;
        both = h1 && h2;
        Guards(s);
        if (ng < 5)
            return 1e9f;
        Boat(s);
        float best = 1e9f;
        for (int q = 0; q < 2; q++)
        {
            if (!(q == 0 ? h1 : h2))
                continue;
            var w = q == 0 ? w1 : w2;
            for (int i = 0; i < nc; i++)
                if (ruby[i] >= 3)
                    best = MathF.Min(
                        best,
                        w.DistXZ(spawn) + global::Route.Best(w, g, cave[i], boat, null)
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

    public bool Camp1(int seed)
    {
        var r = new Rng(seed + 3);
        for (int k = 0; k < 31; k++)
        {
            var (x, z) = Pos(ref r);
            if (!Acc(x, z, out var p))
                continue;
            for (int i = 0; i < 9; i++)
                r.I();
            float a = (float)r.D() * 2f - 1f,
                b = (float)r.D() * 2f - 1f,
                c = (float)r.D() * 2f - 1f;
            float l = MathF.Sqrt(a * a + b * b + c * c);
            chief = new V3(p.x + a / l * 80f, 0, p.z + c / l * 80f);
            return Ter(chief.x, chief.z, out var y, out _) && y >= 14f;
        }
        return false;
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
            for (float q = 1446; q > 0; q -= 6)
            {
                if (Ter(x * q, z * q, out var h, out _) && h >= World.WaterY + 1)
                {
                    boat = new V3(x * q, h, z * q);
                    return;
                }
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

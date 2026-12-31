using System.Text.Json;

// best route of one seed
public class Res
{
    public int seed;
    public float line,
        walk,
        sw;
    public bool spear,
        nb;
    public string wname;
    public V3 w;
    public int cave;
    public int[] ord;
    public int alt; // number of places with a top weapon
}

public static class Exact
{
    public static bool HasTop(IEnumerable<string[]> ch) =>
        ch.Any(c => c.Contains("Night Blade") || c.Contains("Gronks Sword"));

    public static bool HasWeapon(World w) =>
        w.chief.Contains("Chiefs Spear") || w.caves.Any(c => HasTop(c.chests));

    // best route of a finished world, in straight lines
    public static Res Score(World w)
    {
        var r = new Res { seed = w.seed, line = 1e9f };
        r.spear = w.chief.Contains("Chiefs Spear");
        var ws = new List<(string, V3)>();
        if (r.spear)
            foreach (var c in w.camps)
                if (c.hasQ)
                    ws.Add(("Chiefs Spear", c.q));
        foreach (var c in w.caves)
            if (HasTop(c.chests))
            {
                r.nb = true;
                ws.Add(
                    (
                        c.chests.Any(x => x.Contains("Night Blade"))
                            ? "Night Blade"
                            : "Gronks Sword",
                        c.p
                    )
                );
            }
        r.alt = ws.Count;
        if (w.guardians.Count < 5)
            return r;
        var g = w.guardians.Select(x => x.p).ToArray();
        var o = new int[6];
        foreach (var (n, p) in ws)
            for (int i = 0; i < w.caves.Count; i++)
            {
                if (w.caves[i].extra.Count(x => x == "Ruby") < 3)
                    continue;
                float t = p.DistXZ(w.spawn) + Route.Best(p, g, w.caves[i].p, w.boat, o);
                if (t < r.line)
                {
                    r.line = t;
                    r.wname = n;
                    r.w = p;
                    r.cave = i;
                    r.ord = (int[])o.Clone();
                    r.sw = p.DistXZ(w.spawn);
                }
            }
        return r;
    }

    // walking distance: Dijkstra on the 12-unit height grid, no move between grid points climbs above 50 degrees, water costs double
    // shortcut: ignores cave rock and huts, so walk around those; add them as obstacles if exact paths ever matter
    public static (float[] d, int[] par) Dij(World w, V3 a)
    {
        int N = 241;
        var d = new float[N * N];
        Array.Fill(d, 1e9f);
        var par = new int[N * N];
        Array.Fill(par, -1);
        int st = Id(a);
        d[st] = 0;
        var q = new PriorityQueue<int, float>();
        q.Enqueue(st, 0);
        int[] dx =  { 1, -1, 0, 0, 1, 1, -1, -1, 2, 2, -2, -2, 1, -1, 1, -1 },
            dy =  { 0, 0, 1, -1, 1, -1, 1, -1, 1, -1, 1, -1, 2, 2, -2, -2 };
        while (q.TryDequeue(out int u, out float du))
        {
            if (du > d[u])
                continue;
            int ui = u / N,
                uj = u % N;
            float yu = MathF.Max(w.Y[u], World.WaterY);
            for (int k = 0; k < 16; k++)
            {
                int j = uj + dx[k],
                    i = ui + dy[k];
                if (i < 0 || j < 0 || i >= N || j >= N)
                    continue;
                int v = i * N + j;
                float yv = MathF.Max(w.Y[v], World.WaterY),
                    h = 12f * MathF.Sqrt(dx[k] * dx[k] + dy[k] * dy[k]),
                    up = (yv - yu) / h;
                if (up > 1.19f)
                    continue;
                float c = h * MathF.Sqrt(1 + up * up) * (1 + MathF.Max(0, up));
                if (w.Y[v] < World.WaterY || w.Y[u] < World.WaterY)
                    c *= 2;
                if (du + c < d[v])
                {
                    d[v] = du + c;
                    par[v] = u;
                    q.Enqueue(v, d[v]);
                }
            }
        }
        return (d, par);
    }

    public static int Id(V3 p) =>
        Math.Clamp((int)MathF.Round(120 - p.z / 12), 0, 240) * 241
        + Math.Clamp((int)MathF.Round(120 + p.x / 12), 0, 240);

    // re-optimise weapon, cave and order on walking distance
    public static (Res r, List<int[]> legs, float[] ld) Walk(World w)
    {
        var r = Score(w);
        var ws = new List<(string, V3)>();
        if (r.spear)
            foreach (var c in w.camps)
                if (c.hasQ)
                    ws.Add(("Chiefs Spear", c.q));
        foreach (var c in w.caves)
            if (HasTop(c.chests))
                ws.Add(
                    (
                        c.chests.Any(x => x.Contains("Night Blade"))
                            ? "Night Blade"
                            : "Gronks Sword",
                        c.p
                    )
                );
        var g = w.guardians.Select(x => x.p).ToArray();
        var cv = w
            .caves.Select((c, i) => (c, i))
            .Where(x => x.c.extra.Count(e => e == "Ruby") >= 3)
            .ToArray();
        var S = Dij(w, w.spawn);
        var GD = g.Select(x => Dij(w, x)).ToArray();
        var CD = w.caves.Select(x => Dij(w, x.p)).ToArray();
        int B = Id(w.boat);
        float best = 1e9f;
        (float[] d, int[] par)[] bn = null;
        int[] bo = null;
        V3[] bp = null;
        foreach (var (n, p) in ws)
        {
            var WD = Dij(w, p);
            foreach (var (c, ci) in cv)
            {
                var nd = GD.Append(CD[ci]).ToArray();
                var np = g.Append(c.p).ToArray();
                var perm = new int[6];
                float sw = S.d[Id(p)];
                void Rec(int k, int used, float t)
                {
                    if (t >= best)
                        return;
                    if (k == 6)
                    {
                        t += nd[perm[5]].d[B];
                        if (t < best)
                        {
                            best = t;
                            bn = new[] { S, WD }.Concat(perm.Select(x => nd[x])).ToArray();
                            bo = (int[])perm.Clone();
                            bp = new[] { w.spawn, p }
                                .Concat(perm.Select(x => np[x]))
                                .Append(w.boat)
                                .ToArray();
                            r.wname = n;
                            r.w = p;
                            r.cave = ci;
                            r.sw = sw;
                        }
                        return;
                    }
                    for (int i = 0; i < 6; i++)
                        if ((used >> i & 1) == 0)
                        {
                            perm[k] = i;
                            Rec(
                                k + 1,
                                used | 1 << i,
                                t + (k == 0 ? WD.d[Id(np[i])] : nd[perm[k - 1]].d[Id(np[i])])
                            );
                        }
                }
                Rec(0, 0, sw);
            }
        }
        r.walk = best;
        var legs = new List<int[]>();
        var ld = new List<float>();
        if (bn != null)
        {
            r.ord = bo;
            for (int i = 0; i < bn.Length; i++)
            {
                var path = new List<int>();
                int e = Id(bp[i + 1]);
                ld.Add(bn[i].d[e]);
                for (int v = e; v != -1; v = bn[i].par[v])
                    path.Add(v);
                path.Reverse();
                legs.Add(path.ToArray());
            }
        }
        return (r, legs, ld.ToArray());
    }

    public static object P(Poi p) =>
        new
        {
            type = p.type,
            x = p.p.x,
            z = p.p.z,
            y = p.p.y,
            chests = p.chests,
            extra = p.extra,
            q = p.hasQ ? new[] { p.q.x, p.q.z } : null,
            tents = p.tents.Select(t => new[] { t.x, t.z }),
        };

    public static void Dump(World w, string f)
    {
        var (r, legs, ld) = Walk(w);
        var gn = new Dictionary<string, object>();
        foreach (
            var g in new[]
            {
                "GenerateChests",
                "GenerateScanium",
                "GenerateAdamantite",
                "GenerateMithril",
                "GenerateDarkOak",
                "GenerateGold",
                "GenerateIron",
                "GenerateCoal",
            }
        )
        {
            w.gens.Clear();
            w.Resource(g);
            gn[g] = w
                .gens.Select(p => new object[] { p.type, (int)p.p.x, (int)p.p.z, (int)p.p.y })
                .ToArray();
        }
        var o = new
        {
            w.seed,
            counts = w.trace.Select(t => $"{t / 100}/{t % 100}"),
            spawn = new[] { w.spawn.x, w.spawn.z },
            boat = new[] { w.boat.x, w.boat.z },
            chief = w.chief,
            caves = w.caves.Select(P),
            guardians = w.guardians.Select(P),
            camps = w.camps.Select(P),
            shrines = w.shrines.Select(P),
            carts = w.carts.Select(P),
            houses = w.houses.Select(P),
            billy = w.billy.Select(P),
            gens = gn,
            route = new
            {
                r.wname,
                w = new[] { r.w.x, r.w.z },
                r.cave,
                r.ord,
                walk = r.walk,
                line = r.line,
                legs,
                ld,
            },
            Y = w.H.Select((_, i) => (int)MathF.Round(w.Y[i] * 10)).ToArray(),
        };
        File.WriteAllText(
            f,
            JsonSerializer.Serialize(o, new JsonSerializerOptions { IncludeFields = true })
        );
    }
}

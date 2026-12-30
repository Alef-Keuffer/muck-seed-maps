using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

if (args.Length < 2)
{
    Console.WriteLine(
        """
        muckseed info <seed>...            spawn, boat, caves, camps, guardians and loot
        muckseed dump <seed>...            write worlds/<seed>.json for map.py
        muckseed scan blade|spear <max>    screen every seed with |seed| <= max (2147483647 = all)
        muckseed rank <candidate file>     exact worlds and walking routes, as CSV
        muckseed accuracy <n>              how often the fast screen agrees with the exact world
        A seed is a number or text, exactly as typed in the lobby. Run from the repo root (reads data.json).
        """
    );
    return;
}
Data.Load("data.json");
var rest = args.Skip(1).ToArray();
switch (args[0])
{
    case "info":
        Info();
        break;
    case "dump":
        Dump();
        break;
    case "scan":
        Scan(rest[0] == "blade", long.Parse(rest[1]));
        break;
    case "rank":
        Rank();
        break;
    case "accuracy":
        Accuracy(int.Parse(rest[0]));
        break;
    default:
        throw new ArgumentException("unknown command " + args[0]);
}

// The lobby box: a plain int is used as is, anything else goes through .NET Framework's 64-bit string hash.
static int ParseSeed(string text)
{
    if (int.TryParse(text, out int n))
        return n;
    int a = 5381,
        b = 5381;
    for (int i = 0; i < text.Length; i += 2)
    {
        a = unchecked(((a << 5) + a) ^ text[i]);
        if (i + 1 < text.Length)
            b = unchecked(((b << 5) + b) ^ text[i + 1]);
    }
    return unchecked(a + b * 1566083941);
}

void Info()
{
    var w = new World();
    foreach (var text in rest)
    {
        int s = ParseSeed(text);
        w.Structures(s);
        string At(V3 p) => $"{p.DistXZ(w.spawn), 5:F0} units  ({p.x:F0}, {p.z:F0})";
        string Items(IEnumerable<string[]> chests) =>
            string.Join(" | ", chests.Select(c => c.Length == 0 ? "empty" : string.Join(", ", c)));
        Console.WriteLine(
            $"\nSeed {text}{(s.ToString() == text ? "" : $" = {s}")}   spawn ({w.spawn.x:F0}, {w.spawn.z:F0})   distances are from spawn"
        );
        Console.WriteLine($"  boat          {At(w.boat)}");
        for (int i = 0; i < w.guardians.Count; i++)
            Console.WriteLine($"  {World.Gem[i], -6} guard  {At(w.guardians[i].p)}");
        foreach (var c in w.caves)
            Console.WriteLine(
                $"  cave          {At(c.p)}  {Items(c.chests)}  [{string.Join(", ", c.extra.GroupBy(x => x).Select(x => $"{x.Count()} {x.Key}"))}]"
            );
        foreach (var c in w.camps)
            Console.WriteLine(
                $"  camp          {At(c.p)}  chief chest {(c.hasQ ? At(c.q).Trim() : "missing")}"
            );
        Console.WriteLine($"  chief chests  {string.Join(", ", w.chief)}");
    }
}

void Dump()
{
    Directory.CreateDirectory("worlds");
    var w = new World();
    foreach (var text in rest)
    {
        int s = ParseSeed(text);
        Exact.Dump(w, s, $"worlds/{s}.json");
        Console.WriteLine($"worlds/{s}.json");
    }
}

// Draw i of ConsistentRandom(x) equals (A[i]*x + B[i]) mod 2^31-1, so one loot roll can be tested on millions of seeds per second.
// spear: chief chest roll 10. blade: Night Blade roll of the first or second chest in the first cave, for up to four rejected cave spots.
void Scan(bool blade, long max)
{
    const float WeaponDist = 200; // weapon at most this far from spawn
    float maxRoute = blade ? 2400 : 1330; // approximate full route
    const long p = int.MaxValue;
    const int Draws = 64,
        Block = 1 << 14,
        Group = 64;
    var A = new long[Draws];
    var B = new long[Draws];
    var r0 = new Rng(1000);
    var r1 = new Rng(1001);
    for (int i = 0; i < Draws; i++)
    {
        long a = r0.I(),
            b = r1.I();
        A[i] = ((b - a) % p + p) % p;
        B[i] = ((a - A[i] * 1000) % p + p) % p;
    }
    var check = new Rng(123456789);
    for (int i = 0; i < Draws; i++)
        if (check.I() != (A[i] * 123456789 + B[i]) % p)
            throw new Exception("generator is not linear");

    var cave = Data.loot[Data.sp["CaveSpawner"].pre[0].s.chests.tables[0].table];
    var chief = Data.loot[Data.chief];
    int bladeRoll = Array.IndexOf(cave.item, "Night Blade"),
        spearRoll = Array.IndexOf(chief.item, "Chiefs Spear"),
        rolls = cave.item.Length;
    var tests = new List<(int draw, double chance, int rejected, int firstChestItems)>();
    if (!blade)
        tests.Add((spearRoll, chief.p[spearRoll], 0, 0));
    else
        for (int k = 0; k < 5; k++)
        {
            int first = 2 * (k + 1) + 3 + 3; // position draws, prefab, yaw, chest count, then 3 draws per chest before its loot
            tests.Add((first + bladeRoll, cave.p[bladeRoll], k, -1));
            for (int c = 0; c < 6; c++)
                tests.Add((first + rolls + c + 3 + bladeRoll, cave.p[bladeRoll], k, c));
        }

    string file = $"candidates_{(blade ? "blade" : "spear")}.txt";
    using var o = new StreamWriter(file);
    long blocks = max / Block + 1,
        done = 0,
        tested = 0,
        kept = 0;
    var clock = Stopwatch.StartNew();
    Parallel.For(
        0L,
        (blocks + Group - 1) / Group,
        () => new Approx(),
        (g, _, a) =>
        {
            var ok = new byte[Block];
            var found = new List<string>();
            long n = 0;
            void Try(int s)
            {
                n++;
                float route = a.Route(s, blade, WeaponDist, out bool both);
                if (route < maxRoute || (both && route < 2600))
                    found.Add($"{s} {route:F0}");
            }
            for (long b = g * Group; b < Math.Min(blocks, (g + 1) * Group); b++)
            {
                long start = b * Block;
                foreach (var t in tests)
                {
                    if (
                        Fast.fast_scan(
                            (uint)((A[t.draw] * start + B[t.draw]) % p),
                            (uint)A[t.draw],
                            (uint)(t.chance * p) + 1,
                            Block,
                            ok
                        ) == 0
                    )
                        continue;
                    for (int i = 0; i < Block; i++)
                    {
                        long x = start + i;
                        if (ok[i] == 0 || x > max)
                            continue;
                        if (!blade)
                        {
                            if (Approx.CouldBeShort((int)x, WeaponDist - 30, maxRoute + 120))
                                Try((int)x);
                            if (
                                x != 0
                                && Approx.CouldBeShort((int)-x, WeaponDist - 30, maxRoute + 120)
                            )
                                Try((int)-x);
                            continue;
                        }
                        if (
                            !Approx.FirstCave(
                                (int)x,
                                t.rejected,
                                t.firstChestItems,
                                cave,
                                out float cx,
                                out float cz
                            )
                        )
                            continue;
                        for (int sign = -1; sign <= 1; sign += 2) // caves use seed+1, so |seed+1| = x
                            if (
                                (sign == 1 || x != 0)
                                && Approx.SpawnNear((int)(sign * x - 1), cx, cz, WeaponDist)
                            )
                                Try((int)(sign * x - 1));
                    }
                }
            }
            if (found.Count > 0)
                lock (o)
                    foreach (var l in found)
                        o.WriteLine(l);
            Interlocked.Add(ref tested, n);
            Interlocked.Add(ref kept, found.Count);
            long d = Interlocked.Increment(ref done);
            if (d % 100 == 0)
                Console.Error.Write(
                    $"\r{100.0 * d * Group / blocks:F0}%  {clock.Elapsed.TotalSeconds:F0}s  worlds screened {tested}  kept {kept}   "
                );
            return a;
        },
        _ => { }
    );
    Console.Error.WriteLine(
        $"\n{file}: {kept} candidates from {tested} screened worlds in {clock.Elapsed.TotalSeconds:F0}s"
    );
}

void Rank()
{
    var seeds = File.ReadLines(rest[0])
        .Select(l => ParseSeed(l.Split(' ')[0]))
        .Distinct()
        .ToArray();
    var found = new ConcurrentBag<Res>();
    Parallel.ForEach(
        seeds,
        () => new World(),
        (s, _, w) =>
        {
            found.Add(Exact.Walk(w, s).r);
            return w;
        },
        _ => { }
    );
    Console.WriteLine(
        "seed,walk_units,straight_units,weapon,weapon_walk_units,chiefs_spear,night_blade_or_gronks_sword,top_weapons"
    );
    foreach (var r in found.Where(r => r.wname != null).OrderBy(r => r.walk).ThenBy(r => r.seed))
        Console.WriteLine(
            $"{r.seed},{r.walk:F0},{r.line:F0},{r.wname},{r.sw:F0},{(r.spear ? "yes" : "no")},{(r.nb ? "yes" : "no")},{r.alt}"
        );
}

void Accuracy(int n)
{
    var w = new World();
    var a = new Approx();
    int all = 0;
    for (int i = 0; i < n; i++)
    {
        int s = i * 7919 + 13;
        w.Structures(s);
        a.Prep(s);
        a.Spawn(s);
        a.Guards(s);
        a.Boat(s);
        a.Caves(s);
        a.Camp1(s);
        bool same =
            a.ng == w.guardians.Count
            && a.nc == w.caves.Count
            && a.boat.DistXZ(w.boat) < 40
            && a.spawn.DistXZ(w.spawn) < 51
            && w.camps[0].hasQ
            && a.chief.DistXZ(w.camps[0].q) < 8;
        for (int k = 0; same && k < a.ng; k++)
            same = a.g[k].DistXZ(w.guardians[k].p) < 1;
        for (int k = 0; same && k < a.nc; k++)
            same = a.cave[k].DistXZ(w.caves[k].p) < 1;
        if (same)
            all++;
    }
    Console.WriteLine($"{all} of {n} worlds fully agree");
}

static unsafe class Fast
{
    [DllImport("fast")]
    static extern int fast_scan(uint v0, uint d, uint limit, int n, byte* ok);

    public static int fast_scan(uint v0, uint d, uint limit, int n, byte[] ok)
    {
        fixed (byte* q = ok)
            return fast_scan(v0, d, limit, n, q);
    }
}

using System.Collections.Concurrent;
using System.Diagnostics;

const string Usage = """
    muckseed info <seed>...         spawn, boat, caves, camps, guardians and loot
    muckseed dump <seed>...         write worlds/<seed>.json for map.py
    muckseed scan <route> <max>     every seed with |seed| <= max (2147483647 = all) and a route shorter than this, as CSV
    muckseed recall <route> <n>     how many short routes the scan finds, measured on n exact worlds
    A seed is a number or text, exactly as typed in the lobby. Run from the repo root (reads data.json).
    """;
Console.OutputEncoding = System.Text.Encoding.UTF8;
var rest = args.Skip(1).ToArray();
float limit = 0;
long count = 0;
bool numbers =
    rest.Length == 2
    && float.TryParse(rest[0], out limit)
    && long.TryParse(rest[1], out count)
    && count is >= 0 and <= int.MaxValue;
bool seeds = rest.Length > 0 && !rest.Contains(""); // an empty box makes the game pick a random seed
Action run = args.FirstOrDefault() switch
{
    "info" when seeds => Info,
    "dump" when seeds => Dump,
    "scan" when numbers => () => Scan(limit, count),
    "recall" when numbers => () => Recall(limit, (int)count),
    _ => null,
};
if (run == null)
{
    Console.Error.WriteLine(Usage);
    return 1;
}
if (!File.Exists("data.json"))
{
    Console.Error.WriteLine(
        "data.json not found. Run this from the repo root, after python extract.py."
    );
    return 1;
}
Data.Load("data.json");
run();
return 0;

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
        w.Structures(s);
        Exact.Dump(w, $"worlds/{s}.json");
        Console.WriteLine($"worlds/{s}.json");
    }
}

// Every seed with |seed| <= max: random-draw filter, approximate world, exact world, walking route.
void Scan(float limit, long max)
{
    const int Block = 1 << 16;
    long blocks = (2 * max + Block) / Block,
        done = 0,
        could = 0,
        near = 0;
    var found = new ConcurrentBag<Res>();
    var clock = Stopwatch.StartNew();
    using var local = new ThreadLocal<(Approx, World)>(() => (new(), new()));
    Parallel.For(0L, blocks, b =>
    {
        var (approx, world) = local.Value;
        long c = 0,
            n = 0;
        for (long s = b * Block - max; s < (b + 1) * Block - max && s <= max; s++)
        {
            if (
                !Approx.CouldHaveWeapon((int)s, out bool spear)
                || !Approx.CouldBeShort((int)s, limit + Margin)
            )
                continue;
            c++;
            if (approx.Route((int)s, spear) >= limit + Margin)
                continue;
            n++;
            world.Structures((int)s);
            if (Exact.Score(world).line < limit)
                found.Add(Exact.Walk(world).r);
        }
        Interlocked.Add(ref could, c);
        Interlocked.Add(ref near, n);
        long d = Interlocked.Increment(ref done);
        if (d % 256 == 0)
            Console.Error.Write(
                $"\r{100.0 * d / blocks:F1}%  {clock.Elapsed.TotalSeconds:F0}s  found {found.Count}   "
            );
    });
    Console.Error.WriteLine(
        $"\n{2 * max + 1} seeds, {could} could be short, {near} approximately short, {found.Count} found in {clock.Elapsed.TotalSeconds:F0}s"
    );
    Print(found);
}

// Exact worlds for n spread-out seeds: how many of the short routes survive Scan's two rough filters?
void Recall(float limit, int n)
{
    int all = 0,
        kept = 0;
    using var local = new ThreadLocal<(Approx, World)>(() => (new(), new()));
    Parallel.For(0, n, i =>
    {
        var (approx, world) = local.Value;
        int s = unchecked((int)(i * 2654435761L + 12345));
        if (!Approx.CouldHaveWeapon(s, out bool spear))
            return;
        world.Start(s);
        if (!Exact.HasWeapon(world))
            return;
        world.Finish();
        if (Exact.Score(world).line >= limit)
            return;
        Interlocked.Increment(ref all);
        if (Approx.CouldBeShort(s, limit + Margin) && approx.Route(s, spear) < limit + Margin)
            Interlocked.Increment(ref kept);
    });
    Console.WriteLine(
        $"{all} of {n} seeds have a route under {limit}; the scan finds {kept} of them"
    );
}

static void Print(IEnumerable<Res> found)
{
    Console.WriteLine(
        "seed,walk_units,straight_units,weapon,weapon_walk_units,chiefs_spear,night_blade_or_gronks_sword,top_weapons"
    );
    foreach (var r in found.Where(r => r.wname != null).OrderBy(r => r.walk).ThenBy(r => r.seed))
        Console.WriteLine(
            $"{r.seed},{r.walk:F0},{r.line:F0},{r.wname},{r.sw:F0},{(r.spear ? "yes" : "no")},{(r.nb ? "yes" : "no")},{r.alt}"
        );
}

partial class Program
{
    const float Margin = 100; // the rough filters may be this far off
}

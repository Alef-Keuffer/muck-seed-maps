using System.Runtime.CompilerServices;

public struct V3
{
    public float x,
        y,
        z;

    public V3(float a, float b, float c)
    {
        x = a;
        y = b;
        z = c;
    }

    public static V3 operator +(V3 a, V3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);

    public static V3 operator -(V3 a, V3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);

    public static V3 operator *(V3 a, float s) => new(a.x * s, a.y * s, a.z * s);

    public static V3 Cross(V3 a, V3 b) =>
        new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);

    public float Len => MathF.Sqrt(x * x + y * y + z * z);

    public float DistXZ(V3 o) => MathF.Sqrt((x - o.x) * (x - o.x) + (z - o.z) * (z - o.z));
}

public struct Quat
{
    public float x,
        y,
        z,
        w;

    public Quat(float a, float b, float c, float d)
    {
        x = a;
        y = b;
        z = c;
        w = d;
    }

    public static Quat operator *(Quat a, Quat b) =>
        new(
            a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
            a.w * b.y + a.y * b.w + a.z * b.x - a.x * b.z,
            a.w * b.z + a.z * b.w + a.x * b.y - a.y * b.x,
            a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z
        );

    public V3 Rot(V3 v)
    {
        var u = new V3(x, y, z);
        var t = V3.Cross(u, v) * 2f;
        return v + t * w + V3.Cross(u, t);
    }

    public static Quat AngleAxis(double deg, V3 ax)
    {
        double h = deg * Math.PI / 360;
        float s = (float)Math.Sin(h);
        return new(ax.x * s, ax.y * s, ax.z * s, (float)Math.Cos(h));
    }

    // Unity LookRotation(forward, up=(0,1,0)); falls back to FromToRotation(forward) when parallel to up
    public static Quat Look(V3 f)
    {
        float l = f.Len;
        f = f * (1 / l);
        var r = V3.Cross(new V3(0, 1, 0), f);
        float rl = r.Len;
        if (rl < 1e-5f)
        {
            return f.y > 0 ? AngleAxis(-90, new V3(1, 0, 0)) : AngleAxis(90, new V3(1, 0, 0));
        }
        r = r * (1 / rl);
        var u = V3.Cross(f, r);
        float m00 = r.x,
            m10 = r.y,
            m20 = r.z,
            m01 = u.x,
            m11 = u.y,
            m21 = u.z,
            m02 = f.x,
            m12 = f.y,
            m22 = f.z;
        float tr = m00 + m11 + m22;
        if (tr > 0)
        {
            float s = MathF.Sqrt(tr + 1) * 2;
            return new((m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s, s / 4);
        }
        if (m00 > m11 && m00 > m22)
        {
            float s = MathF.Sqrt(1 + m00 - m11 - m22) * 2;
            return new(s / 4, (m01 + m10) / s, (m02 + m20) / s, (m21 - m12) / s);
        }
        if (m11 > m22)
        {
            float s = MathF.Sqrt(1 + m11 - m00 - m22) * 2;
            return new((m01 + m10) / s, s / 4, (m12 + m21) / s, (m02 - m20) / s);
        }
        {
            float s = MathF.Sqrt(1 + m22 - m00 - m11) * 2;
            return new((m02 + m20) / s, (m12 + m21) / s, s / 4, (m10 - m01) / s);
        }
    }
}

// Port of the game's ConsistentRandom, a copy of .NET's System.Random. Only |seed| matters.
public unsafe struct Rng
{
    fixed int S[56];
    int a,
        b;

    public Rng(int seed)
    {
        int num = 161803398 - ((seed == int.MinValue) ? int.MaxValue : Math.Abs(seed));
        S[55] = num;
        int n2 = 1;
        int idx = 0;
        for (int i = 1; i < 55; i++)
        {
            idx += 21;
            if (idx >= 55)
                idx -= 55;
            S[idx] = n2;
            n2 = num - n2;
            if (n2 < 0)
                n2 += int.MaxValue;
            num = S[idx];
        }
        for (int j = 1; j < 5; j++)
        {
            for (int k = 1; k < 25; k++)
            {
                int v = S[k] - S[k + 31];
                if (v < 0)
                    v += int.MaxValue;
                S[k] = v;
            }
            for (int k = 25; k < 56; k++)
            {
                int v = S[k] - S[k - 24];
                if (v < 0)
                    v += int.MaxValue;
                S[k] = v;
            }
        }
        S[0] = 0;
        a = 0;
        b = 21;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int I() // Next()
    {
        if (++a >= 56)
            a = 1;
        if (++b >= 56)
            b = 1;
        int v = S[a] - S[b];
        if (v == int.MaxValue)
            v--;
        if (v < 0)
            v += int.MaxValue;
        S[a] = v;
        return v;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double D() => // NextDouble()
        I() * 4.656612875245797E-10;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int N(int lo, int hi) => // Next(lo, hi)
        (int)(D() * (double)((long)hi - lo)) + lo;
}

// Port of NoiseGenerator.GenerateNoiseMap. The game runs on Mono, which computes float expressions in double and
// rounds when storing, so the casts below are part of the algorithm: removing one moves the terrain.
public static unsafe class Noise
{
    // Ken Perlin's permutation table
    // csharpier-ignore
    static readonly byte[] P0 =
    {
        151, 160, 137, 91, 90, 15, 131, 13, 201, 95, 96, 53, 194, 233, 7, 225,
        140, 36, 103, 30, 69, 142, 8, 99, 37, 240, 21, 10, 23, 190, 6, 148,
        247, 120, 234, 75, 0, 26, 197, 62, 94, 252, 219, 203, 117, 35, 11, 32,
        57, 177, 33, 88, 237, 149, 56, 87, 174, 20, 125, 136, 171, 168, 68, 175,
        74, 165, 71, 134, 139, 48, 27, 166, 77, 146, 158, 231, 83, 111, 229, 122,
        60, 211, 133, 230, 220, 105, 92, 41, 55, 46, 245, 40, 244, 102, 143, 54,
        65, 25, 63, 161, 1, 216, 80, 73, 209, 76, 132, 187, 208, 89, 18, 169,
        200, 196, 135, 130, 116, 188, 159, 86, 164, 100, 109, 198, 173, 186, 3, 64,
        52, 217, 226, 250, 124, 123, 5, 202, 38, 147, 118, 126, 255, 82, 85, 212,
        207, 206, 59, 227, 47, 16, 58, 17, 182, 189, 28, 42, 223, 183, 170, 213,
        119, 248, 152, 2, 44, 154, 163, 70, 221, 153, 101, 155, 167, 43, 172, 9,
        129, 22, 39, 253, 19, 98, 108, 110, 79, 113, 224, 232, 178, 185, 112, 104,
        218, 246, 97, 228, 251, 34, 242, 193, 238, 210, 144, 12, 191, 179, 162, 241,
        81, 51, 145, 235, 249, 14, 239, 107, 49, 192, 214, 31, 181, 199, 106, 157,
        184, 84, 204, 176, 115, 121, 50, 45, 127, 4, 150, 254, 138, 236, 205, 93,
        222, 114, 67, 29, 24, 72, 243, 141, 128, 195, 78, 66, 215, 61, 156, 180,
    };
    static readonly byte* p;
    static readonly float* gx;
    static readonly float* gy;

    static Noise()
    {
        fixed (byte* q = P0)
            fast_init(q);
        p = (byte*)System.Runtime.InteropServices.NativeMemory.Alloc(1024);
        for (int i = 0; i < 1024; i++)
            p[i] = P0[i & 255];
        gx = (float*)System.Runtime.InteropServices.NativeMemory.Alloc(64);
        gy = (float*)System.Runtime.InteropServices.NativeMemory.Alloc(64);
        for (int h = 0; h < 16; h++)
        {
            float cx = 0,
                cy = 0;
            if (h < 8)
                cx += (h & 1) == 0 ? 1 : -1;
            else
                cy += (h & 1) == 0 ? 1 : -1;
            if (h < 4)
                cy += (h & 2) == 0 ? 1 : -1;
            else if (h == 12 || h == 14)
                cx += (h & 2) == 0 ? 1 : -1;
            gx[h] = cx;
            gy[h] = cy;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static float G(int h, float x, float y)
    {
        h &= 15;
        return gx[h] * x + gy[h] * y;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Perlin(float x, float y) // Unity Mathf.PerlinNoise
    {
        x = MathF.Abs(x);
        y = MathF.Abs(y);
        int X = (int)x,
            Y = (int)y;
        x -= X;
        y -= Y;
        X &= 255;
        Y &= 255;
        // p has 1024 entries so index sums never need masking
        x = MathF.Min(x, 1f);
        y = MathF.Min(y, 1f);
        float u = x * x * x * (x * (x * 6f - 15f) + 10f),
            v = y * y * y * (y * (y * 6f - 15f) + 10f);
        int A = p[X] + Y,
            B = p[X + 1] + Y;
        int AA = p[A],
            AB = p[A + 1],
            BA = p[B],
            BB = p[B + 1];
        float l0 = G(p[AA], x, y),
            l1 = G(p[BA], x - 1, y),
            l2 = G(p[AB], x, y - 1),
            l3 = G(p[BB], x - 1, y - 1);
        float a = l0 + u * (l1 - l0),
            b = l2 + u * (l3 - l2);
        return ((a + v * (b - a)) + 0.69f) / 1.483f;
    }

    [System.Runtime.InteropServices.DllImport("fast")]
    static extern void fast_init(byte* perm);

    [
        System.Runtime.InteropServices.DllImport("fast"),
        System.Runtime.InteropServices.SuppressGCTransition
    ]
    static extern void fast_map(
        float* X,
        float* Y,
        double* am,
        int oc,
        float* o,
        double* mn,
        double* mx
    );

    public const int N = 241;
    public static readonly float[] Fall = MakeFall();

    static float[] MakeFall() // FalloffGenerator: lowers the map edges into the sea
    {
        var f = new float[N * N];
        for (int i = 0; i < N; i++)
        for (int j = 0; j < N; j++)
        {
            float v = MathF.Max(
                MathF.Abs((float)((double)i / N * 2 - 1)),
                MathF.Abs((float)((double)j / N * 2 - 1))
            );
            double n = 2.2f;
            float a = (float)Math.Pow(v, 3),
                b = (float)Math.Pow((float)(n - n * v), 3);
            f[j * N + i] = (float)(a / ((double)a + b));
        }
        return f;
    }

    public class ND
    {
        public float scale,
            pers,
            lac,
            blend,
            bs,
            ox,
            oy;
        public int oct;
    }

    // out[y*N+x]
    public static void Map(int seed, ND d, bool fall, float[] o)
    {
        var r = new Rng(seed);
        r.N(0, 10000);
        int oc = d.oct;
        float* ax = stackalloc float[oc];
        float* ay = stackalloc float[oc];
        for (int i = 0; i < oc; i++)
        {
            ax[i] = (float)((double)(float)r.N(-100000, 100000) + d.ox);
            ay[i] = (float)((double)(float)r.N(-100000, 100000) + d.oy);
        }
        double sc = d.scale;
        float* X = stackalloc float[oc * N];
        float* Y = stackalloc float[oc * N];
        double* am = stackalloc double[oc];
        float amp = 1,
            fr = 1;
        for (int l = 0; l < oc; l++)
        {
            am[l] = amp;
            double f = fr,
                fb = f * d.blend;
            for (int k = 0; k < N; k++)
            {
                double b = ((double)k - 120.5) / sc;
                double a = b * f + ax[l];
                float a2 = (float)(b * fb + ax[l]);
                X[l * N + k] = (float)(a + (double)a2 * d.bs);
                float d1 = (float)(b * f + ay[l]),
                    d2 = (float)(b * fb + ay[l]);
                Y[l * N + k] = (float)((double)d1 + (double)d2 * d.bs);
            }
            amp = (float)((double)amp * d.pers);
            fr = (float)((double)fr * d.lac);
        }
        double mn,
            mx;
        fixed (float* q = o)
            fast_map(X, Y, am, oc, q, &mn, &mx);
        Fin(o, (float)mn, (float)mx, fall);
    }

    // normalise to 0..1, then subtract the falloff
    static void Fin(float[] o, float mn, float mx, bool fall)
    {
        double inv = (double)mx - mn;
        var F = Fall;
        for (int i = 0; i < o.Length; i++)
        {
            float v = (float)(((double)o[i] - mn) / inv);
            v =
                v < 0 ? 0
                : v > 1 ? 1
                : v;
            if (fall)
            {
                v -= F[i];
                v =
                    v < 0 ? 0
                    : v > 1 ? 1
                    : v;
            }
            o[i] = v;
        }
    }
}

// Unity AnimationCurve (unweighted Hermite keys: time, value, in-tangent, out-tangent)
public class Curve
{
    readonly float[] t,
        v,
        i,
        o;

    public Curve(float[][] k)
    {
        t = k.Select(a => a[0]).ToArray();
        v = k.Select(a => a[1]).ToArray();
        i = k.Select(a => a[2]).ToArray();
        o = k.Select(a => a[3]).ToArray();
    }

    public float E(float x)
    {
        int n = t.Length;
        if (x <= t[0])
            return v[0];
        if (x >= t[n - 1])
            return v[n - 1];
        int s = 0;
        while (x >= t[s + 1])
            s++;
        float dx = t[s + 1] - t[s];
        float m1 = o[s],
            m2 = i[s + 1],
            d = v[s + 1] - v[s];
        float L = 1f / (dx * dx);
        float d1 = m1 * dx,
            d2 = m2 * dx;
        float c0 = (d1 + d2 - d - d) * L / dx,
            c1 = (d + d + d - d1 - d1 - d2) * L;
        float u = x - t[s];
        return u * (u * (u * c0 + c1) + m1) + v[s];
    }
}

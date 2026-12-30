// Hot loops: full noise maps, a quick min/max estimate, and the linear seed filter.
#include <math.h>
#include <stdint.h>
#include <string.h>
#define N 241
static uint8_t P[1024];
static float GX[16], GY[16];
void fast_init(const uint8_t *perm) {
  for (int i = 0; i < 1024; i++)
    P[i] = perm[i & 255];
  for (int h = 0; h < 16; h++) {
    float x = 0, y = 0;
    if (h < 8)
      x += (h & 1) ? -1 : 1;
    else
      y += (h & 1) ? -1 : 1;
    if (h < 4)
      y += (h & 2) ? -1 : 1;
    else if (h == 12 || h == 14)
      x += (h & 2) ? -1 : 1;
    GX[h] = x;
    GY[h] = y;
  }
}
static inline float fade(float t) { return t * t * t * (t * (t * 6 - 15) + 10); }
// X, Y: oc*N noise coordinates; am: amplitudes. Sums are kept in double and rounded to float after each
// octave, as the game's Mono does.
void fast_map(const float *X, const float *Y, const double *am, int oc, float *out, double *pmn,
              double *pmx) {
  int xi[8][N];
  float fx[8][N], u[8][N];
  for (int l = 0; l < oc; l++)
    for (int k = 0; k < N; k++) {
      float x = fabsf(X[l * N + k]);
      int c = (int)x;
      float f = x - (float)c;
      xi[l][k] = c & 255;
      fx[l][k] = f;
      u[l][k] = (f * (f * f)) * (((f * 6.0f) - 15.0f) * f + 10.0f);
    }
  double mn = 3.4028234663852886e38, mx = -3.4028234663852886e38;
  for (int j = 0; j < N; j++) {
    float sf[N];
    memset(sf, 0, sizeof sf);
    for (int l = 0; l < oc; l++) {
      float y = fabsf(Y[l * N + j]);
      int c = (int)y;
      float fy = y - (float)c, fy1 = fy - 1.0f;
      int yy = c & 255;
      float v = (fy * (fy * fy)) * (((fy * 6.0f) - 15.0f) * fy + 10.0f);
      float a0[N], b0[N], a1[N], b1[N], a2[N], b2[N], a3[N], b3[N];
      for (int k = 0; k < N; k++) {
        int q = xi[l][k], A = P[q] + yy, B = P[q + 1] + yy;
        int h0 = P[P[A]] & 15, h1 = P[P[B]] & 15, h2 = P[P[A + 1]] & 15, h3 = P[P[B + 1]] & 15;
        a0[k] = GX[h0];
        b0[k] = GY[h0];
        a1[k] = GX[h1];
        b1[k] = GY[h1];
        a2[k] = GX[h2];
        b2[k] = GY[h2];
        a3[k] = GX[h3];
        b3[k] = GY[h3];
      }
      for (int k = 0; k < N; k++) {
        float x = fx[l][k], x1 = x - 1.0f;
        float g0 = a0[k] * x + b0[k] * fy, g1 = a1[k] * x1 + b1[k] * fy, g2 = a2[k] * x + b2[k] * fy1,
              g3 = a3[k] * x1 + b3[k] * fy1;
        float a = (g1 - g0) * u[l][k] + g0, b = (g3 - g2) * u[l][k] + g2,
              n = (v * (b - a) + a + 0.69f) / 1.483f;
        sf[k] = (float)((double)sf[k] + (double)(n * 2.0f - 1.0f) * am[l]);
      }
    }
    for (int k = 0; k < N; k++) {
      double s = sf[k];
      if (s > mx)
        mx = s;
      else if (s < mn)
        mn = s;
      out[j * N + k] = (float)s;
    }
  }
  *pmn = mn;
  *pmx = mx;
}
static inline float perlin(float x, float y) {
  x = fabsf(x);
  y = fabsf(y);
  int xi = (int)x, yi = (int)y;
  x -= xi;
  y -= yi;
  xi &= 255;
  yi &= 255;
  float u = fade(x), v = fade(y);
  int A = P[xi] + yi, B = P[xi + 1] + yi;
  int h0 = P[P[A]] & 15, h1 = P[P[B]] & 15, h2 = P[P[A + 1]] & 15, h3 = P[P[B + 1]] & 15;
  float g0 = GX[h0] * x + GY[h0] * y, g1 = GX[h1] * (x - 1) + GY[h1] * y, g2 = GX[h2] * x + GY[h2] * (y - 1),
        g3 = GX[h3] * (x - 1) + GY[h3] * (y - 1);
  float a = g0 + u * (g1 - g0), b = g2 + u * (g3 - g2);
  return ((a + v * (b - a)) + 0.69f) / 1.483f;
}
// Estimate the whole-map min/max: first octave on a coarse grid, climb from the K best points, then scan a
// small window with three octaves.
void fast_minmax(const float *X, const float *Y, const double *am, int K, int W, float *pmn, float *pmx) {
  float g[31][31];
  for (int i = 0; i < 31; i++)
    for (int j = 0; j < 31; j++)
      g[i][j] = perlin(X[j * 8], Y[i * 8]) * 2 - 1;
  for (int s = 1; s >= -1; s -= 2) {
    float best = -1e9f;
    uint8_t dead[31][31];
    memset(dead, 0, sizeof dead);
    for (int k = 0; k < K; k++) {
      int bi = -1, bj = 0;
      float bv = -1e9f;
      for (int i = 0; i < 31; i++)
        for (int j = 0; j < 31; j++)
          if (!dead[i][j] && g[i][j] * s > bv) {
            bv = g[i][j] * s;
            bi = i;
            bj = j;
          }
      if (bi < 0)
        break;
      for (int i = bi - 2; i <= bi + 2; i++)
        for (int j = bj - 2; j <= bj + 2; j++)
          if (i >= 0 && i < 31 && j >= 0 && j < 31)
            dead[i][j] = 1;
      int y = bi * 8, x = bj * 8;
      for (int st = 4; st; st /= 2)
        for (int it = 0; it < 4; it++) {
          const int dx[4] = {1, -1, 0, 0}, dy[4] = {0, 0, 1, -1};
          int moved = 0, nx = x, ny = y;
          for (int q = 0; q < 4; q++) {
            int a = x + dx[q] * st, b = y + dy[q] * st;
            if (a < 0 || b < 0 || a > 240 || b > 240)
              continue;
            float v = (perlin(X[a], Y[b]) * 2 - 1) * s;
            if (v > bv) {
              bv = v;
              nx = a;
              ny = b;
              moved = 1;
            }
          }
          x = nx;
          y = ny;
          if (!moved)
            break;
        }
      for (int b = y - W; b <= y + W; b++)
        for (int a = x - W; a <= x + W; a++) {
          if (a < 0 || b < 0 || a > 240 || b > 240)
            continue;
          float v = 0;
          for (int l = 0; l < 3; l++)
            v += (perlin(X[l * N + a], Y[l * N + b]) * 2 - 1) * (float)am[l];
          v *= s;
          if (v > best)
            best = v;
        }
    }
    if (s == 1)
      *pmx = best;
    else
      *pmn = -best;
  }
}
// ok[i] = 1 when (v0 + i*d) mod (2^31-1) < limit. n must be a multiple of 16. Returns 0 when nothing passed.
int fast_scan(uint32_t v0, uint32_t d, uint32_t limit, int n, uint8_t *ok) {
  const uint32_t p = 2147483647u;
  uint32_t t[16], any = 0;
  uint64_t v = v0;
  for (int i = 0; i < 16; i++) {
    t[i] = (uint32_t)v;
    v = (v + d) % p;
  }
  const uint32_t step = (uint32_t)((uint64_t)d * 16 % p);
  for (int i = 0; i < n; i += 16)
    for (int k = 0; k < 16; k++) {
      uint32_t hit = t[k] < limit;
      ok[i + k] = (uint8_t)hit;
      any |= hit;
      uint32_t q = t[k] + step, r = q - p;
      t[k] = q < r ? q : r;
    }
  return any != 0;
}

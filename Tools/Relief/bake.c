// Bakes Vesper.bytes, the river tree and climate that Relief.cs and Relief.hlsl
// turn into ground. It runs once for a world, never in the game: the result
// depends on floating point order, and every machine needs the same planet.
//   clang -O3 -ffast-math -mcpu=apple-m1 -o bake bake.c && ./bake 54 2000000 | gzip -9n >Vesper.bytes
// A last argument 2 bakes the land of new flights: few large land masses, hard
// and soft rock. Uplift and rock come before the rivers, so all of them still
// run downhill. Without it the first map comes out to the last byte.
// Ideas: stream power landscape (Whipple and Tucker), priority flood (Barnes).
#include <dispatch/dispatch.h>
#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

typedef double d3 __attribute__((ext_vector_type(3)));
typedef float f3 __attribute__((ext_vector_type(3)));
#define INL static inline __attribute__((always_inline))
static int FORM = 1;
static double RAD; // metres, OceanWorld.RadiusOf(0)
#define PI 3.14159265358979323846
#define PAR(n, i) dispatch_apply((size_t)(n), dispatch_get_global_queue(QOS_CLASS_USER_INITIATED, 0), ^(size_t i)

typedef struct { float arcs, caldera, cap, capVar, cfreq, chain, cwarp, delta, fluvial, iters, ksBase, ksOld, ksOro, land, mexp, oldF, oroOff, oroW, plates, pwarp, rift, shelf, shieldH, shieldR, shields, tect, wet; } Par;
// Many small continents, so the sea is never far, with a few high belts.
static const Par Vesper = { .arcs=1, .caldera=1, .cap=320, .capVar=.6, .cfreq=7, .chain=5, .cwarp=.7, .delta=1, .fluvial=1, .iters=1, .ksBase=.03, .ksOld=.10, .ksOro=.34, .land=.60, .mexp=.45, .oldF=3.2, .oroOff=150, .oroW=120, .plates=38, .pwarp=.22, .rift=1, .shelf=1, .shieldH=3500, .shieldR=110, .shields=4, .tect=1, .wet=1.25 };

typedef struct {
    float *H, *A, *amp, *moist, *upl, *sed, *volc; // N*N*6
    int *recv;
    f3 *node;
    int *idx;      // apron index map, (N+2G)^2 per face
    int n;
} Level;
#define G 6
#define MAXP 64
typedef struct { d3 c; float H, R, cal, age; } Volcano;
typedef struct World {
    Par p; uint32_t seed; Level L; float dx, sea;
    int np; d3 pc[MAXP], pw[MAXP]; float pwt[MAXP]; float cthr, csig;
    int nv; Volcano v[128];
    float *trans; // moisture at the climate level
} World;

INL float clampf(float x, float a, float b) { return x < a ? a : x > b ? b : x; }
INL float sat(float x) { return clampf(x, 0, 1); }
INL float sstep(float a, float b, float x) { x = sat((x - a) / (b - a)); return x * x * (3 - 2 * x); }
INL float mixf(float a, float b, float t) { return a + (b - a) * t; }
INL float dotf(f3 a, f3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
INL double dotd(d3 a, d3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
INL d3 crossd(d3 a, d3 b) { return (d3){a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x}; }
INL d3 normd(d3 a) { return a / sqrt(dotd(a, a)); }
INL f3 tof(d3 a) { return (f3){(float)a.x, (float)a.y, (float)a.z}; }

// Same integer hash as OceanWorld.Scramble and TerrainNoise.hlsl.
INL uint32_t scr(uint32_t h) { h = (h ^ (h >> 16)) * 0x7feb352du; h = (h ^ (h >> 15)) * 0x846ca68bu; return h ^ (h >> 16); }
INL float h01(uint32_t h) { return scr(h) * (1.f / 4294967296.f); }
#define HX 1597334677u
#define HY 3812015801u
#define HZ 2798796415u
INL uint32_t cell3(int x, int y, int z, uint32_t s) { return (uint32_t)x * HX + (uint32_t)y * HY + (uint32_t)z * HZ + s * 0x9e3779b9u; }

typedef struct { float v; f3 g; } NG;
INL float gdot(uint32_t h, float x, float y, float z, f3 *g) {
    static const float T[16][3] = {{1,1,0},{-1,1,0},{1,-1,0},{-1,-1,0},{1,0,1},{-1,0,1},{1,0,-1},{-1,0,-1},
        {0,1,1},{0,-1,1},{0,1,-1},{0,-1,-1},{1,1,0},{-1,1,0},{0,-1,1},{0,-1,-1}};
    const float *t = T[scr(h) >> 28];
    *g = (f3){t[0], t[1], t[2]};
    return t[0] * x + t[1] * y + t[2] * z;
}
// Gradient noise with its analytic derivative, roughly -1..1.
static NG gn(d3 p, uint32_t s) {
    int x = (int)floor(p.x), y = (int)floor(p.y), z = (int)floor(p.z);
    float fx = p.x - x, fy = p.y - y, fz = p.z - z;
    float u = fx * fx * fx * (fx * (fx * 6 - 15) + 10), v = fy * fy * fy * (fy * (fy * 6 - 15) + 10), w = fz * fz * fz * (fz * (fz * 6 - 15) + 10);
    float du = 30 * fx * fx * (fx * (fx - 2) + 1), dv = 30 * fy * fy * (fy * (fy - 2) + 1), dw = 30 * fz * fz * (fz * (fz - 2) + 1);
    uint32_t k = cell3(x, y, z, s);
    f3 g[8]; float a[8];
    for (int i = 0; i < 8; i++) {
        int ix = i & 1, iy = i >> 1 & 1, iz = i >> 2;
        a[i] = gdot(k + ix * HX + iy * HY + iz * HZ, fx - ix, fy - iy, fz - iz, &g[i]);
    }
    float wt[8]; f3 dwt[8];
    for (int i = 0; i < 8; i++) {
        float wx = i & 1 ? u : 1 - u, wy = i >> 1 & 1 ? v : 1 - v, wz = i >> 2 ? w : 1 - w;
        float dx = i & 1 ? du : -du, dy = i >> 1 & 1 ? dv : -dv, dz = i >> 2 ? dw : -dw;
        wt[i] = wx * wy * wz; dwt[i] = (f3){dx * wy * wz, wx * dy * wz, wx * wy * dz};
    }
    NG r = {0, 0};
    for (int i = 0; i < 8; i++) { r.v += a[i] * wt[i]; r.g += g[i] * wt[i] + a[i] * dwt[i]; }
    return r;
}
static float fbm(d3 p, uint32_t s, int oct, float gain) {
    float a = 1, v = 0, t = 0;
    for (int i = 0; i < oct; i++) { v += a * gn(p, s + i).v; t += a; a *= gain; p = p * 2.03 + 11.7; }
    return v / t;
}
INL d3 warp3(d3 p, uint32_t s, int oct) {
    return (d3){fbm(p, s, oct, .5f), fbm(p + 31.4, s + 50, oct, .5f), fbm(p - 17.2, s + 90, oct, .5f)};
}

// Equal angle cube. |u| may exceed 1, which continues a face over its edge.
INL d3 fdir(int f, double u, double v) {
    double a = tan(u * PI / 4), b = tan(v * PI / 4);
    d3 r;
    switch (f) {
        case 0: r = (d3){1, a, b}; break; case 1: r = (d3){-1, a, b}; break;
        case 2: r = (d3){a, 1, b}; break; case 3: r = (d3){a, -1, b}; break;
        case 4: r = (d3){a, b, 1}; break; default: r = (d3){a, b, -1};
    }
    return normd(r);
}
INL int faceof(d3 n) {
    double x = fabs(n.x), y = fabs(n.y), z = fabs(n.z);
    return x >= y && x >= z ? (n.x > 0 ? 0 : 1) : y >= z ? (n.y > 0 ? 2 : 3) : (n.z > 0 ? 4 : 5);
}
INL void fuv(int f, d3 n, double *u, double *v) {
    double m, a, b;
    switch (f >> 1) { case 0: m = fabs(n.x); a = n.y; b = n.z; break; case 1: m = fabs(n.y); a = n.x; b = n.z; break; default: m = fabs(n.z); a = n.x; b = n.y; }
    *u = atan(a / m) * 4 / PI; *v = atan(b / m) * 4 / PI;
}
INL int texel(int n, d3 d) {
    int f = faceof(d); double u, v; fuv(f, d, &u, &v);
    int i = (int)((u + 1) * .5 * n), j = (int)((v + 1) * .5 * n);
    i = i < 0 ? 0 : i >= n ? n - 1 : i; j = j < 0 ? 0 : j >= n ? n - 1 : j;
    return (f * n + j) * n + i;
}
INL d3 texdir(int n, int t) {
    int f = t / (n * n), j = t / n % n, i = t % n;
    return fdir(f, (i + .5) * 2 / n - 1, (j + .5) * 2 / n - 1);
}
static int *apron(int n) {
    int m = n + 2 * G, *idx = malloc(sizeof(int) * 6 * m * m);
    PAR(6 * m, r) {
        int f = (int)r / m, j = (int)r % m - G;
        for (int i = -G; i < n + G; i++) {
            int in = i >= 0 && i < n && j >= 0 && j < n;
            idx[(f * m + j + G) * m + i + G] = in ? (f * n + j) * n + i : texel(n, fdir(f, (i + .5) * 2 / n - 1, (j + .5) * 2 / n - 1));
        }
    });
    return idx;
}
#define AT(L, f, i, j) (L)->idx[((f) * ((L)->n + 2 * G) + (j) + G) * ((L)->n + 2 * G) + (i) + G]

// Uniform cubic B spline of one baked channel, blended across cube edges so
// that value and slope are continuous over the whole sphere.
static float bake3(const Level *L, const float *c, d3 n, f3 *grad) {
    int N = L->n; double band = 3.0 * 2 / N;
    double ax[3] = {fabs(n.x), fabs(n.y), fabs(n.z)}, mx = fmax(ax[0], fmax(ax[1], ax[2]));
    double sg[3] = {n.x, n.y, n.z};
    float sw = 0, sv = 0; f3 g = 0;
    for (int k = 0; k < 3; k++) {
        if (ax[k] < mx * .97) continue;
        int f = k * 2 + (sg[k] > 0 ? 0 : 1); double u, v; fuv(f, n, &u, &v);
        double e = fmax(fabs(u), fabs(v)); if (e >= 1 + band) continue;
        float wf = sstep(0, 1, (1 + band - fabs(u)) / (2 * band)) * sstep(0, 1, (1 + band - fabs(v)) / (2 * band));
        double x = (u + 1) * .5 * N - .5, y = (v + 1) * .5 * N - .5;
        int i = (int)floor(x), j = (int)floor(y); float s = x - i, t = y - j;
        float a[4] = {(1 - s) * (1 - s) * (1 - s) / 6, (3 * s * s * s - 6 * s * s + 4) / 6, (-3 * s * s * s + 3 * s * s + 3 * s + 1) / 6, s * s * s / 6};
        float b[4] = {(1 - t) * (1 - t) * (1 - t) / 6, (3 * t * t * t - 6 * t * t + 4) / 6, (-3 * t * t * t + 3 * t * t + 3 * t + 1) / 6, t * t * t / 6};
        float da[4] = {-(1 - s) * (1 - s) / 2, (3 * s * s - 4 * s) / 2, (-3 * s * s + 2 * s + 1) / 2, s * s / 2};
        float db[4] = {-(1 - t) * (1 - t) / 2, (3 * t * t - 4 * t) / 2, (-3 * t * t + 2 * t + 1) / 2, t * t / 2};
        float val = 0, gu = 0, gv = 0;
        for (int q = 0; q < 4; q++) {
            float r = 0, dr = 0;
            for (int p = 0; p < 4; p++) { float h = c[AT(L, f, i - 1 + p, j - 1 + q)]; r += a[p] * h; dr += da[p] * h; }
            val += b[q] * r; gu += b[q] * dr; gv += db[q] * r;
        }
        if (grad) {
            double m = ax[k], A = k == 0 ? n.y : n.x, B = k == 2 ? n.y : n.z, c1 = N * 2 / PI;
            double ua = m / (m * m + A * A) * c1, um = -A / (m * m + A * A) * c1, va = m / (m * m + B * B) * c1, vm = -B / (m * m + B * B) * c1;
            double sgn = sg[k] > 0 ? 1 : -1, gm = (gu * um + gv * vm) * sgn, gA = gu * ua, gB = gv * va;
            d3 q = k == 0 ? (d3){gm, gA, gB} : k == 1 ? (d3){gA, gm, gB} : (d3){gA, gB, gm};
            g += wf * tof(q / RAD);
        }
        sw += wf; sv += wf * val;
    }
    if (grad) { f3 nf = tof(n); g /= sw; *grad = g - nf * dotf(g, nf); }
    return sv / sw;
}

// ---- tectonics ----
typedef struct { float cont, oro, arc, trench, rift, ridge, shear; } Tect;
// 0 near the meridian of the session, where flights begin, 1 far from it. Kilometres.
static float away(d3 n, float from, float to) { d3 e = n - (d3){0, .110571, .993868}; return sstep(from, to, (float)(sqrt(dotd(e, e)) * RAD / 1000)); }
static float crustfield(const World *w, d3 n) {
    d3 q = n * (double)w->p.cfreq; q += warp3(q * 1.3, w->seed + 300, 4) * (double)w->p.cwarp;
    float c = fbm(q, w->seed + 200, 8, .57f);
    // Long swells gather the land. The short ones still draw the shore, so it
    // keeps its arms. The country of the first landing stays where it is,
    // so the level of the sea is measured without them (csig is still 0 then).
    if (w->csig > 0 && FORM == 2) c += .85f * fbm(n * 1.7, w->seed + 900, 2, .4f) * away(n, 70, 260);
    return c;
}
static Tect tectonics(const World *w, d3 n) {
    Tect t = {0};
    float c = crustfield(w, n);
    t.cont = (c - w->cthr) / w->csig;
    d3 q = normd(n + warp3(n * 2.2, w->seed + 400, 5) * (double)w->p.pwarp);
    int a = 0; double best = -9, s[MAXP];
    for (int i = 0; i < w->np; i++) { s[i] = dotd(q, w->pc[i]) + w->pwt[i]; if (s[i] > best) best = s[i], a = i; }
    d3 va = crossd(w->pw[a], q);
    float cs = sstep(-.35f, .25f, t.cont);
    for (int j = 0; j < w->np; j++) if (j != a) {
        d3 e = w->pc[a] - w->pc[j]; double le = sqrt(dotd(e, e));
        float d = (float)((best - s[j]) / le * RAD / 1000);  // km to that boundary
        if (d > 900) continue;
        d3 m = -e / le; m = normd(m - q * dotd(m, q));
        float conv = (float)dotd(va - crossd(w->pw[j], q), m);
        // Which side overrides is a property of the pair. Along strike noise
        // breaks a range into segments.
        float side = h01((a < j ? a * 131 + j : j * 131 + a) + w->seed + 77) < .5f ? (a < j) : (a > j);
        float seg = .75f + .55f * gn(n * 9.0, w->seed + 500).v;
        float pos = fmaxf(0, conv) * seg, neg = fmaxf(0, -conv);
        float ov = fmaxf(cs, side);
        float W = w->p.oroW, off = w->p.oroOff * .5f;
        float x = (d - off * cs) / W;
        t.oro += pos * cs * expf(-x * x * (x < 0 ? 2.2f : 1.f)) * w->p.tect;
        float y = (d - 95) / 34;
        t.arc += pos * (1 - cs) * ov * expf(-y * y) * w->p.arcs;
        t.trench += pos * (1 - cs) * (.675f + (side ? -.325f : .325f) * sstep(0, 55, d)) * expf(-d * d / (55 * 55)) * w->p.tect;
        t.rift += neg * expf(-d * d / (30 * 30)) * cs * w->p.rift;
        t.shear += neg * expf(-(d - 75) * (d - 75) / (45 * 45)) * cs * w->p.rift;
        t.ridge += neg * (1 - cs) * expf(-d / 260);
    }
    t.oro = fminf(t.oro, 1.25f); t.arc = fminf(t.arc, 1.1f); t.trench = fminf(t.trench, 1); t.rift = fminf(t.rift, 1); t.ridge = fminf(t.ridge, 1.2f); t.shear = fminf(t.shear, 1);
    return t;
}
static float volcanoes(const World *w, d3 n, float *act) {
    float h = 0;
    for (int i = 0; i < w->nv; i++) {
        const Volcano *v = &w->v[i]; double c = dotd(n, v->c); if (c < .9) continue;
        d3 e = n - v->c; float d = sqrtf((float)dotd(e, e)) * RAD / 1000;
        if (d > v->R * 1.25f) continue;
        d *= 1 + .16f * gn(n * RAD / (v->R * 420.), w->seed + 610 + i).v + .06f * gn(n * RAD / (v->R * 120.), w->seed + 640 + i).v;
        float x = d / v->R; if (x >= 1) continue;
        float f = 1 - x; f = f * f * (1.35f - .35f * f) * (1 - .35f * v->age);
        float k = v->cal; // caldera radius as a fraction of the edifice
        if (k > 0) { float rim = (1 - k) * (1 - k) * (1.35f - .35f * (1 - k)); float fl = sstep(k * .72f, k, x); f = mixf(rim * .80f, f, fl); }
        h = fmaxf(h, v->H * f); *act = fmaxf(*act, (1 - x) * (1 - v->age));
    }
    return h;
}

static Level newlevel(int n) {
    Level L; size_t c = 6 * (size_t)n * n; L.n = n;
    float **f[] = {&L.H, &L.A, &L.amp, &L.moist, &L.upl, &L.sed, &L.volc};
    for (int i = 0; i < 7; i++) *f[i] = calloc(c, 4);
    L.recv = malloc(c * 4); L.node = malloc(c * sizeof(f3)); L.idx = apron(n);
    return L;
}
static void freelevel(Level *L) { free(L->H); free(L->A); free(L->amp); free(L->moist); free(L->upl); free(L->sed); free(L->volc); free(L->recv); free(L->node); free(L->idx); }

typedef struct { int *order, *next, *head; float *fill; uint8_t *seen; } Flow;
#define NB 65536
INL void nbrs(const Level *L, int t, int *o) {
    int n = L->n, f = t / (n * n), j = t / n % n, i = t % n, k = 0;
    for (int b = -1; b <= 1; b++) for (int a = -1; a <= 1; a++) if (a || b) o[k++] = AT(L, f, i + a, j + b);
}
// Priority flood with a bucket queue, then a steepest receiver among cells
// already reached. The result is always a forest that drains to the sea.
static int route(Level *L, Flow *F, float base, float dxkm, const float *rain) {
    int c = 6 * L->n * L->n, cnt = 0; float q = 16000.f / NB;
    memset(F->seen, 0, c); for (int i = 0; i < NB; i++) F->head[i] = -1;
    #define BKT(h) ({ int b = (int)(((h) - base) / q); b < 0 ? 0 : b >= NB ? NB - 1 : b; })
    for (int t = 0; t < c; t++) {
        L->A[t] = dxkm * dxkm * rain[t];
        if (L->H[t] > base) continue;
        F->seen[t] = 2; F->fill[t] = L->H[t]; L->recv[t] = t;
    }
    for (int t = 0; t < c; t++) if (F->seen[t] == 2) {
        int nb[8]; nbrs(L, t, nb);
        for (int k = 0; k < 8; k++) if (!F->seen[nb[k]]) { int u = nb[k]; F->seen[u] = 1; F->fill[u] = L->H[u]; L->recv[u] = t; int b = BKT(L->H[u]); F->next[u] = F->head[b]; F->head[b] = u; }
    }
    for (int b = 0; b < NB; b++) while (F->head[b] >= 0) {
        int t = F->head[b]; F->head[b] = F->next[t]; F->order[cnt++] = t; F->seen[t] = 3;
        int nb[8]; nbrs(L, t, nb); float bs = 0; int br = -1;
        for (int k = 0; k < 8; k++) {
            int u = nb[k];
            if (!F->seen[u]) { F->seen[u] = 1; F->fill[u] = fmaxf(L->H[u], F->fill[t] + .02f); L->recv[u] = t; int bb = BKT(F->fill[u]); if (bb < b) bb = b; F->next[u] = F->head[bb]; F->head[bb] = u; }
            else if (F->seen[u] >= 2) {
                float diag = (k == 0 || k == 2 || k == 5 || k == 7) ? .7071f : 1; float s = (F->fill[t] - fmaxf(F->fill[u], base)) * diag * (.55f + .9f * h01(t * 8 + k + 977 * L->n));
                if (s > bs) bs = s, br = u;
            }
        }
        if (br >= 0) L->recv[t] = br;
    }
    for (int k = cnt - 1; k >= 0; k--) { int t = F->order[k]; L->A[L->recv[t]] += L->A[t]; }
    return cnt;
}

static void climate(World *w, Level *L) {
    // Prevailing wind carries sea moisture inland. Uplift wrings it out.
    int n = L->n, c = 6 * n * n; float *q = malloc(c * 4), *r = malloc(c * 4), *up = malloc(c * 4); int *src = malloc(c * 4);
    PAR(6 * n, row) { for (int t = (int)row * n; t < ((int)row + 1) * n; t++) {
        d3 d = texdir(n, t); float lat = asinf((float)d.x);
        d3 e = crossd((d3){1, 0, 0}, d); double le = sqrt(dotd(e, e)); e = le > 1e-6 ? e / le : (d3){0, 1, 0}; d3 nn = crossd(d, e);
        float zon = -cosf(lat * 6) + .25f; float mer = .35f * sinf(lat * 6) + .5f * gn(d * 2.0, w->seed + 700).v;
        d3 v = e * zon + nn * mer; double lv = sqrt(dotd(v, v)) + .05; v /= lv;
        d3 s = normd(d - v * (2.6 / n)); src[t] = texel(n, s);
        up[t] = fmaxf(0, fmaxf(0, L->H[t]) - fmaxf(0, L->H[src[t]])); q[t] = 1;
    }});
    for (int it = 0; it < 90; it++) {
        PAR(6 * n, row) { for (int t = (int)row * n; t < ((int)row + 1) * n; t++) {
            float a = q[src[t]];
            if (L->H[t] <= w->sea) a = mixf(a, 1, .25f); else a *= 1 - .022f * 128 / n * 1.0f - fminf(.5f, up[t] / 2600);
            r[t] = a;
        }});
        float *z = q; q = r; r = z;
    }
    for (int it = 0; it < 6; it++) {
        PAR(6 * n, row) { for (int t = (int)row * n; t < ((int)row + 1) * n; t++) { int nb[8]; nbrs(L, t, nb); float s = q[t] * 2; for (int k = 0; k < 8; k++) s += q[nb[k]]; r[t] = s / 10; }});
        float *z = q; q = r; r = z;
    }
    PAR(6 * n, row) { for (int t = (int)row * n; t < ((int)row + 1) * n; t++) {
        d3 d = texdir(n, t); float lat = fabsf(asinf((float)d.x)) * 57.3f;
        float band = .55f + .55f * expf(-lat * lat / 160) - .42f * expf(-(lat - 26) * (lat - 26) / 110) + .30f * expf(-(lat - 52) * (lat - 52) / 220);
        L->moist[t] = sat((.18f + .95f * q[t]) * band * w->p.wet + .16f * fbm(d * 7.0, w->seed + 720, 4, .5f));
    }});
    free(q); free(r); free(up); free(src);
}

static int cmpf(const void *a, const void *b) { float x = *(float *)a, y = *(float *)b; return (x > y) - (x < y); }
static d3 rndsphere(uint32_t *s) {
    double z = 2 * h01(++*s) - 1, a = 2 * PI * h01(++*s), r = sqrt(1 - z * z); return (d3){z, r * cos(a), r * sin(a)};
}

static World *bake(uint32_t seed, int N) {
    World *w = calloc(1, sizeof *w); w->p = Vesper; w->seed = scr(seed + 1);
    Par *p = &w->p; uint32_t rs = scr(seed) & 0xffffff; w->sea = 0;
    w->np = (int)clampf(p->plates, 2, MAXP);
    for (int i = 0; i < w->np; i++) {
        d3 b = 0; double far = -1; // best of eight candidates spreads the seeds
        for (int k = 0; k < 8; k++) { d3 c = rndsphere(&rs); double m = 9; for (int j = 0; j < i; j++) { d3 e = c - w->pc[j]; m = fmin(m, dotd(e, e)); } if (m > far) far = m, b = c; }
        w->pc[i] = b; w->pw[i] = rndsphere(&rs) * (.35 + .8 * h01(++rs)); w->pwt[i] = .16f * (h01(++rs) - .5f);
    }
    { int m = 48, c = 6 * m * m; float *q = malloc(c * 4); PAR(c, t) { q[t] = crustfield(w, texdir(m, (int)t)); });
      double s = 0, s2 = 0; for (int i = 0; i < c; i++) s += q[i], s2 += q[i] * q[i]; s /= c; w->csig = sqrt(s2 / c - s * s);
      qsort(q, c, 4, cmpf); w->cthr = q[(int)clampf((1 - p->land) * c, 0, c - 1)]; free(q); }
    int ns = (int)p->shields;
    for (int i = 0; i < ns && w->nv < 100; i++) {
        d3 c = rndsphere(&rs), ax = rndsphere(&rs); float H = p->shieldH * (.45f + .55f * h01(++rs)), R = p->shieldR * (.5f + .6f * h01(++rs)); int m = 1 + (int)(p->chain * h01(++rs));
        for (int k = 0; k < m; k++) {
            double a = k * R * 1.05e3 / RAD; d3 x = normd(c + crossd(ax, c) * a * (1 + .1 * h01(++rs)) + rndsphere(&rs) * .008);
            float old = m > 1 ? (float)k / (m + .5f) : .1f;
            w->v[w->nv++] = (Volcano){x, H * (1 - .55f * old), R * (1 - .45f * old), p->caldera * (.07f + .08f * h01(++rs)), old};
        }
    }
    int levels[8], nl = 0; for (int n = N; n >= 128; n /= 2) levels[nl++] = n;
    Level L = {0}; float *cap = 0;
    for (int li = nl - 1; li >= 0; li--) {
        int n = levels[li], c = 6 * n * n; Level M = newlevel(n); float dxkm = (float)(RAD * PI / 2 / n / 1000), dxm = dxkm * 1000;
        float *ks = malloc(c * 4), *E = malloc(c * 4), *rain = malloc(c * 4); int first = li == nl - 1; const Level *Lp = &L;
        PAR(6 * n, row) { for (int t = (int)row * n; t < ((int)row + 1) * n; t++) {
            d3 d = texdir(n, t); Tect q = tectonics(w, d); float x = q.cont;
            uint32_t h = scr(t + seed * 7919u);
            int j = t / n % n, i = t % n; float ju = ((h & 1023) / 1023.f - .5f) * .62f, jv = ((h >> 10 & 1023) / 1023.f - .5f) * .62f;
            M.node[t] = tof(fdir(t / (n * n), (i + .5 + ju) * 2 / n - 1, (j + .5 + jv) * 2 / n - 1) * RAD);
            float act = 0, vo = volcanoes(w, d, &act);
            float var = fbm(d * 6.0, seed + 800, 5, .5f), old = 1 - fabsf(fbm(d * (double)p->oldF + warp3(d * 4., seed + 830, 3) * .5, seed + 810, 4, .45f)) * 3.4f;
            old = sat(old); old *= old * sstep(.15f, .6f, x);
            // Arcs become strings of cones, spaced along the trench.
            float bead = 0; if (q.arc > .02f) bead = q.arc * (.35f + 1.1f * sat(.45f + 1.6f * gn(d * 34.0, seed + 840).v));
            float interior = sstep(0, 1.3f, x);
            float land = x > 0 ? 25 + p->cap * (.12f + .88f * interior) * fmaxf(.08f, 1 + p->capVar * 1.7f * var) : 0;
            land += 7500 * q.oro + 900 * q.shear;
            float sh = .16f * p->shelf, s1 = sstep(0, sh, -x), s2 = sstep(sh, sh + .42f, -x);
            float deep = -3900 - 700 * var + 2100 * q.ridge * (1 + .3f * var);
            float sea = mixf(-8 - 130 * s1, deep, s2) - 3600 * q.trench;
            float e = x > 0 ? land : sea;
            float arcH = 5600 * bead - 300 * (q.arc > .02f); if (x <= 0 && arcH > 0) e = fmaxf(e, mixf(sea, 0, sat(arcH / 2600)) + (arcH > 2600 ? (arcH - 2600) * .7f : 0));
            if (vo > 0) { if (e > 0) e += vo; else e = fmaxf(e, e * .55f + vo); }
            E[t] = e;
            ks[t] = p->ksBase * (.55f + .9f * sat(.5f + var)) * (.35f + .65f * interior) + p->ksOro * q.oro * q.oro * 1.1f + p->ksOld * old + .42f * bead + .10f * q.shear + act * .06f; ks[t] *= .6f + .8f * h01(h + 5);
            if (FORM == 2) ks[t] *= mixf(1, .55f + 1.1f * sat(.5f + 1.5f * fbm(d * (RAD / 42000), seed + 910, 2, .5f)), away(d, 20, 80)); // soft and hard rock
            M.upl[t] = sat(q.oro + .5f * old + bead); M.volc[t] = act; rain[t] = 1;
            float up = first ? (e > 0 ? fminf(e, 1500) * .5f + 260 * var : e) : bake3(Lp, Lp->H, normd(d + warp3(d * (n * .16), seed + 860 + n, 3) * (2.6 / n)), 0);
            if (e <= 0) up = e; else if (up <= 1) up = 1 + 6 * h01(h);
            up += (e > 0) * (first ? 700 : 60) * (h01(h + 3) - .5f);
            // The rift floor stays below its shoulders, and may hold a lake.
            M.H[t] = up;
        }});
        cap = E;
        Flow F = {malloc(c * 4), malloc(c * 4), malloc(NB * 4), malloc(c * 4), malloc(c)};
        int its = (int)(p->iters * (n <= 128 ? 22 : n <= 256 ? 10 : n <= 512 ? 4 : 2) + .5f); int cnt = 0;
        if (li == 0 && p->delta > 0) { // deltas: sediment cones at the mouths of the largest rivers
            const Level *Q = Lp; int nq = Q->n, cq = 6 * nq * nq; int nd = 0; d3 mc[256]; float mr[256];
            for (int t = 0; t < cq && nd < 256; t++) if (Q->H[t] > 0 && Q->recv[t] >= 0 && Q->H[Q->recv[t]] <= 0 && Q->A[t] > 30000) { mc[nd] = texdir(nq, t); mr[nd++] = p->delta * 5.5f * powf(Q->A[t] / 1000, .33f) * 1000; }
            d3 *pm = mc; float *pr = mr;
            PAR(6 * n, row) { for (int t = (int)row * n; t < ((int)row + 1) * n; t++) if (E[t] <= 0) {
                d3 d = texdir(n, t); for (int k = 0; k < nd; k++) { d3 e = d - pm[k]; float r = sqrtf((float)dotd(e, e)) * RAD / pr[k]; if (r < 1.6f) { r *= 1 + .5f * fbm(d * 60., seed + 850, 3, .6f); float z = 9 * (1 - r) - 40 * fmaxf(0, r - 1); if (z > M.H[t]) M.H[t] = E[t] = z; } } }});
        }
        for (int it = 0; it < its; it++) {
            cnt = route(&M, &F, 0, dxkm, rain);
            float al = it < its - 2 ? .8f : 1;
            for (int k = 0; k < cnt; k++) { // downstream to upstream, one pass
                int t = F.order[k], r = M.recv[t]; float hr = fmaxf(M.H[r], 0);
                int dg = abs(t / n % n - r / n % n) + abs(t % n - r % n) == 2;
                float st = ks[t] * powf(M.A[t], -p->mexp); st = st / sqrtf(1 + st * st * 6); // rock cannot stand steeper than about 22 degrees at this scale
                float h = hr + st * dxm * (dg ? 1.414f : 1) + .05f;
                h = fminf(h, fmaxf(E[t], hr + .05f));
                M.H[t] = mixf(M.H[t], h, al);
                if (p->fluvial < 1) M.H[t] = mixf(fmaxf(E[t], 1), M.H[t], p->fluvial);
            }
        }
        if (li == 0) { cnt = route(&M, &F, 0, dxkm, rain); for (int k = 0; k < cnt; k++) { int t = F.order[k], r = M.recv[t]; M.H[t] = p->fluvial > .5f ? fmaxf(M.H[t], fmaxf(M.H[r], 0) + .03f) : M.H[t]; } }
        free(F.order); free(F.next); free(F.head); free(F.fill); free(F.seen); free(ks); free(rain); free(cap);
        if (L.H) freelevel(&L); L = M;
        if (n == 128 || (n > 128 && first)) climate(w, &L);
        if (n == 128) { free(w->trans); w->trans = malloc(6 * 128 * 128 * 4); memcpy(w->trans, L.moist, 6 * 128 * 128 * 4); }
    }
    w->L = L; w->dx = (float)(RAD * PI / 2 / N);
    { Level C; C.n = 128; C.idx = apron(128); float *mo = w->trans; Level *cp = &C, *lp = &w->L; int n = N;
      PAR(6 * n, row) { for (int t = (int)row * n; t < ((int)row + 1) * n; t++) {
        lp->moist[t] = bake3(cp, mo, texdir(n, t), 0);
        int nb[8]; nbrs(lp, t, nb); float mx = lp->H[t], mn = mx; for (int k = 0; k < 8; k++) { float h = fmaxf(lp->H[nb[k]], 0); mx = fmaxf(mx, h); mn = fminf(mn, h); }
        lp->amp[t] = mx - fmaxf(lp->H[t], 0) + .30f * (mx - mn); lp->sed[t] = mx - mn;
      }}); free(C.idx); free(w->trans); w->trans = 0; }
    return w;
}

// Five planes: height in 1/8 m from -1024, river width and flood plain as powers
// of the drained area, moisture, and which neighbour takes the water (8: none).
int main(int argc, char **argv) {
    if (argc == 4) FORM = atoi(argv[3]);
    if (argc < 3 || argc > 4 || FORM < 1 || FORM > 2 || (RAD = atof(argv[2])) < 1e5) return fprintf(stderr, "bake SEED RADIUS_IN_METRES [LAND 1 or 2]\n"), 2;
    int n = 512, c = 6 * n * n; World *w = bake((uint32_t)atoi(argv[1]), n); const Level *L = &w->L;
    uint16_t *a = malloc((size_t)c * 8), *wd = a + c, *pl = wd + c; uint8_t *mo = (uint8_t *)(pl + c), *rc = mo + c;
    PAR(c, t) {
        a[t] = (uint16_t)clampf(floorf((L->H[t] + 1024) * 8), 0, 65535);
        wd[t] = (uint16_t)clampf(powf(L->A[t], .42f) * 32 + .5f, 0, 65535);
        pl[t] = (uint16_t)clampf(powf(L->A[t], .34f) * 128 + .5f, 0, 65535);
        mo[t] = (uint8_t)(sat(L->moist[t]) * 255 + .5f);
        int nb[8]; nbrs(L, (int)t, nb); rc[t] = 8;
        for (int k = 0; k < 8; k++) if (L->recv[t] != (int)t && nb[k] == L->recv[t]) { rc[t] = (uint8_t)k; break; }
    });
    return fwrite(a, 8, c, stdout) != (size_t)c;
}

// See look.py. Vector words of HLSL on clang's vectors, then the shader's own text.
#include <chrono>
#include <dispatch/dispatch.h>
#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <algorithm>
#include <string>
#include <vector>
typedef unsigned uint;
typedef float float2 __attribute__((ext_vector_type(2)));
typedef float float3 __attribute__((ext_vector_type(3)));
typedef float float4 __attribute__((ext_vector_type(4)));
typedef float v2 __attribute__((ext_vector_type(2)));
typedef float v3 __attribute__((ext_vector_type(3)));
typedef int int3 __attribute__((ext_vector_type(3)));
#define IN static inline __attribute__((always_inline))
IN float3 F3(float x, float y, float z) { return {x, y, z}; }
IN float3 F3(int3 v) { return {(float)v.x, (float)v.y, (float)v.z}; }
IN float2 F2(float x, float y) { return {x, y}; }
IN float4 F4(float x, float y, float z, float w) { return {x, y, z, w}; }
IN float4 F4(float3 v, float w) { return {v.x, v.y, v.z, w}; }
IN int3 I3(float3 v) { return {(int)v.x, (int)v.y, (int)v.z}; }
IN float saturate(float x) { return x < 0 ? 0 : x > 1 ? 1 : x; }
IN float min(float a, float b) { return a < b ? a : b; }
IN float max(float a, float b) { return a > b ? a : b; }
IN int clamp(int x, int a, int b) { return x < a ? a : x > b ? b : x; }
IN float clamp(float x, float a, float b) { return x < a ? a : x > b ? b : x; }
template<class T> IN T lerp(T a, T b, float t) { return a + (b - a) * t; }
IN float lerp(float a, float b, float t) { return a + (b - a) * t; }
IN float3 lerp(float a, float3 b, float t) { return a + (b - a) * t; }
IN float dot(float3 a, float3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
IN float length(float2 a) { return sqrtf(a.x*a.x + a.y*a.y); }
IN float length(float3 a) { return sqrtf(dot(a, a)); }
IN float3 normalize(float3 a) { return a / length(a); }
IN float3 cross(float3 a, float3 b) { return a.yzx * b.zxy - a.zxy * b.yzx; }
IN float3 abs(float3 a) { return {fabsf(a.x), fabsf(a.y), fabsf(a.z)}; }
IN float3 floor(float3 a) { return {floorf(a.x), floorf(a.y), floorf(a.z)}; }
#define float2(...) F2(__VA_ARGS__)
#define float3(...) F3(__VA_ARGS__)
#define float4(...) F4(__VA_ARGS__)
#define int3(...) I3(__VA_ARGS__)
// TerrainNoise.hlsl, using scalar hashes on clang.
IN float smoothstep(float a, float b, float x) {
    float t = saturate((x-a)/(b-a));
    return t*t*(3-2*t);
}
IN float3 RotateBand(float3 p) {
    return {.36f*p.x+.48f*p.y-.80f*p.z, -.80f*p.x+.60f*p.y, .48f*p.x+.64f*p.y+.60f*p.z};
}
uint Mix32(uint);
IN float Field(float3 p) {
    float3 low = floor(p), w = p-low;
    w = w*w*(3-2*w);
    int3 c = int3(low);
    const uint X = 1597334677u, Y = 3812015801u, Z = 2798796415u;
    uint i = uint(c.x)*X+uint(c.y)*Y+uint(c.z)*Z;
    auto row = [&](uint k) { return lerp(float(Mix32(k)),float(Mix32(k+X)),w.x); };
    auto plane = [&](uint k) { return lerp(row(k),row(k+Y),w.y); };
    return lerp(plane(i),plane(i+Z),w.z)*(1.f/4294967296.f);
}
#include "formula.inc"
#undef float2
#undef float3
#undef float4
#undef int3

typedef double d3 __attribute__((ext_vector_type(3)));
static const double R = 2000000, Turn = 1.46;
static const int N = RELIEF_N, MM = RELIEF_M, GG = RELIEF_G, C = 6 * N * N;
#define PAR(n, i) dispatch_apply((size_t)(n), dispatch_get_global_queue(QOS_CLASS_USER_INITIATED, 0), ^(size_t i)
static d3 unit(d3 a) { return a / ::sqrt(a.x * a.x + a.y * a.y + a.z * a.z); }
static d3 dir(int f, double u, double v) {
    double a = ::tan(u * M_PI / 4), b = ::tan(v * M_PI / 4);
    d3 r[6] = {{1,a,b},{-1,a,b},{a,1,b},{a,-1,b},{a,b,1},{a,b,-1}}; return unit(r[f]);
}
static int axis(double a, double b) { return clamp((int)((::atan(a / b) * 4 / M_PI + 1) * .5 * N), 0, N - 1); }
static void load(const std::string &file) { // as ReliefMap.Border and Expand
    std::vector<uint8_t> raw(8 * (size_t)C); FILE *f = fopen(file.c_str(), "rb");
    if (!f || fread(raw.data(), 1, raw.size(), f) != raw.size()) { puts("short map"); exit(1); } fclose(f);
    _ReliefNodes = new ReliefNode[C]; _ReliefApron = new uint[6 * MM * MM]; _ReliefColumns = new float2[MM];
    for (int i = 0; i < MM; i++) { double t = ::tan(((i - GG + .5) * 2 / N - 1) * M_PI / 4), w = ::floor(t * 2048) / 2048; _ReliefColumns[i] = (float2){(float)w, (float)(t - w)}; }
    for (int k = 0; k < 6 * MM * MM; k++) {
        int fc = k / (MM * MM), j = k / MM % MM - GG, i = k % MM - GG;
        if (i < 0 || j < 0 || i >= N || j >= N) {
            d3 d = dir(fc, (i + .5) * 2 / N - 1, (j + .5) * 2 / N - 1); double x = fabs(d.x), y = fabs(d.y), z = fabs(d.z);
            fc = x >= y && x >= z ? (d.x > 0 ? 0 : 1) : y >= z ? (d.y > 0 ? 2 : 3) : (d.z > 0 ? 4 : 5);
            if (fc < 2) i = axis(d.y, x), j = axis(d.z, x); else if (fc < 4) i = axis(d.x, y), j = axis(d.z, y); else i = axis(d.x, z), j = axis(d.y, z);
        }
        _ReliefApron[k] = (fc * N + j) * N + i;
    }
    const uint8_t *p = raw.data();
    PAR(C, t) {
        auto word = [&](int plane, int c) { size_t at = 2 * ((size_t)plane * C + c); return p[at] | (uint)p[at + 1] << 8; };
        int fc = t / (N * N), j = t / N % N, i = t % N; uint h = Mix32((uint)t + 54u * 7919u);
        double u = ((h & 1023) / 1023. - .5) * .62, v = ((h >> 10 & 1023) / 1023. - .5) * .62;
        d3 q = dir(fc, (i + .5 + u) * 2 / N - 1, (j + .5 + v) * 2 / N - 1) * (R * 8);
        float H = word(0, t) * .125f - 1024, hi = H, lo = H; uint o = p[7 * (size_t)C + t], next = t, k = 0;
        for (int b = -1; b <= 1; b++) for (int a = -1; a <= 1; a++) if (a || b) {
            uint near = _ReliefApron[(fc * MM + j + b + GG) * MM + i + a + GG]; float e = max(word(0, near) * .125f - 1024, 0);
            hi = max(hi, e); lo = min(lo, e); if (k++ == o) next = near;
        }
        _ReliefNodes[t] = {(float)::round(q.x) / 8, (float)::round(q.y) / 8, (float)::round(q.z) / 8, H, word(1, t) | word(2, t) << 16,
            (uint)clamp((hi - max(H, 0) + .3f * (hi - lo)) * 8, 0.f, 65535.f) << 16 | (uint)clamp((hi - lo) * 8, 0.f, 65535.f), next | (uint)p[6 * (size_t)C + t] << 24};
    });
#ifdef BED_CLIMATE
    // OceanWorld.Crust for the shipped Vesper seed and WorldClimate.Base(0).
    auto offset = [](uint axis) { return float(int(Mix32(0x486579ddu + 1597334677u*axis)>>12)-524288); };
    _BedDomain = {offset(1),offset(2),offset(3),1};
    _BedMean = (278.6f*powf(.70f,.25f)+30.517f-273.15f+35)/80;
    _Turn = {float(sin(Turn)),float(cos(Turn)),0,0};
#endif
    ReliefRadius = R; ReliefCell = R * M_PI / (2 * N);
}
#ifdef BED_CLIMATE
static int Kind(Place p, float ground, float valley) { // the country that weighs most, as Country in Relief.hlsl mixes them
    float3 v = float3{(float)p.cell.x, (float)p.cell.y, (float)p.cell.z} * 1024 + p.f, site = {v.x, v.y * _Turn.y + v.z * _Turn.x - ReliefRadius, v.z * _Turn.y - v.y * _Turn.x}, q = site * _BedDomain.w + F3(_BedDomain.x, _BedDomain.y, _BedDomain.z), climate = RegionalClimate(q, _BedDomain);
    float rise = ground <= 10 ? ground : ground - valley; if (rise > 10) rise = 10 + (rise - 10) / 16;
    float3 zone = CountryBands(q, ground, climate, _BedMean, site.x / ReliefRadius, .5f); float4 m = CountryWeights(q, rise, 0, climate, true) * (1 - zone.x - zone.y);
    float w[] = {m.x, m.y, m.z, m.w, zone.x, zone.y}; int best = 0; for (int i = 1; i < 6; i++) if (w[i] > w[best]) best = i; return best;
}
#endif
static Terrain at(d3 up, float px) {
    d3 q = up * R, w = {::floor(q.x / 1024), ::floor(q.y / 1024), ::floor(q.z / 1024)}; Place p;
    p.cell = {(int)w.x, (int)w.y, (int)w.z}; q -= w * 1024; p.f = {(float)q.x, (float)q.y, (float)q.z};
    return Survey(p, float3{(float)up.x, (float)up.y, (float)up.z}, px < 1 ? 1 : px);
}
static d3 place(double e, double n) { double a = e / R, o = n / R + Turn; return {::sin(a), ::cos(a) * ::cos(o), ::cos(a) * ::sin(o)}; }
static void save(const std::string &f, int w, int h, const std::vector<uint8_t> &c) { FILE *o = fopen(f.c_str(), "wb"); fprintf(o, "P6 %d %d 255\n", w, h); fwrite(c.data(), 1, c.size(), o); fclose(o); }
static float3 tint(float h, float steep, float lit, float snow) {
    float3 grass = {.20f, .26f, .12f}, rock = {.45f, .40f, .34f}, c = lerp(grass, rock, Ease(.45f, .9f, steep));
    c = lerp(c, float3{.9f, .92f, .95f}, snow); if (h < 0) return float3{.10f, .19f, .30f}; if (h < 6) c = {.55f, .48f, .36f}; return c * (.28f + 1.25f * lit);
}
struct Eye { const char *name; double e, n; float agl, pitch, yaw, fov; };
static void flight(const Eye &v, const std::string &out) {
    const int W = 560, H = 315; std::vector<uint8_t> px(W * H * 3); uint8_t *im = px.data();
    d3 U = place(v.e, v.n); double a = v.e / R, o = v.n / R + Turn;
    d3 E = {::cos(a), -::sin(a) * ::cos(o), -::sin(a) * ::sin(o)}, S = {0, -::sin(o), ::cos(o)};
    float ground = at(U, 1).height; d3 eye = U * (R + ground + v.agl);
    double ya = v.yaw * M_PI / 180, pi = v.pitch * M_PI / 180;
    d3 fw = (E * ::sin(ya) + S * ::cos(ya)) * ::cos(pi) - U * ::sin(pi), rt = E * ::cos(ya) - S * ::sin(ya);
    d3 tp = {fw.y * rt.z - fw.z * rt.y, fw.z * rt.x - fw.x * rt.z, fw.x * rt.y - fw.y * rt.x}; if (tp.x * U.x + tp.y * U.y + tp.z * U.z < 0) tp = -tp;
    d3 sun = unit(E * .75 + S * -.45 + U * .42); double k = ::tan(v.fov * M_PI / 360), pix = 2 * k / H;
    PAR(W * H, i) {
        double x = ((i % W) + .5 - W / 2.) * pix, y = (H / 2. - (i / W) - .5) * pix; d3 r = unit(fw + rt * x + tp * y), c = {.62, .68, .75}; double t = 4, last = 0; bool hit = false;
        for (int s = 0; s < 700 && t < 160000; s++) {
            d3 p = eye + r * t; double m = ::sqrt(p.x * p.x + p.y * p.y + p.z * p.z), h = m - R; if (h > 7000 && s > 20 && (r.x * p.x + r.y * p.y + r.z * p.z) > 0) break;
            double g = max(at(p / m, t * pix).height, 0), gap = h - g;
            if (gap < 0) { double lo = last, hi = t; for (int b = 0; b < 7; b++) { double q = (lo + hi) / 2; d3 z = eye + r * q; double l = ::sqrt(z.x * z.x + z.y * z.y + z.z * z.z); (l - R < max(at(z / l, q * pix).height, 0) ? hi : lo) = q; } t = hi; hit = true; break; }
            last = t; t += fmax(fmax(4, t * .005), gap * .5);
        }
        if (hit) {
            d3 p = eye + r * t, n = unit(p); double w = fmax(4, t * pix); float h = at(n, w).height, he = at(unit(p + E * w), w).height, hn = at(unit(p + S * w), w).height;
            d3 nn = unit(n * w - E * (he - h) - S * (hn - h)); if (h < 0) nn = n; double lit = fmax(0, nn.x * sun.x + nn.y * sun.y + nn.z * sun.z);
            if (lit > 0) for (double q = w * 3; q < 9000; q *= 1.35) { d3 z = p + n * 2 + sun * q; double l = ::sqrt(z.x * z.x + z.y * z.y + z.z * z.z); if (l - R < at(z / l, fmax(w, q * .05)).height) { lit = 0; break; } }
            float3 b = tint(h, ::sqrt((he - h) * (he - h) + (hn - h) * (hn - h)) / w, lit, 0); double f = 1 - ::exp(-t / 45000);
            c = d3{b.x, b.y, b.z} * (1 - f) + c * f;
        }
        for (int q = 0; q < 3; q++) im[3 * i + q] = clamp((int)(255 * ::pow(c[q], .75)), 0, 255);
    });
    printf("%s ground %.2f\n", v.name, ground); save(out + "/" + v.name + ".ppm", W, H, px);
}
static void square(const std::string &out) {
    const int W = 800; const double w = 125; std::vector<uint8_t> px(W * W * 3); uint8_t *im = px.data();
    PAR(W * W, i) {
        double e = -40000 + ((int)(i % W) - W / 2) * w, n = (W / 2 - (int)(i / W)) * w; float h = at(place(e, n), w).height, a = at(place(e + w, n), w).height - h, b = at(place(e, n + w), w).height - h;
        float3 nn = normalize(float3{-a, (float)w, -b}); float3 c = tint(h, ::sqrt(a * a + b * b) / w, max(0, dot(nn, normalize(float3{-.7f, .5f, .5f}))), 0);
        for (int q = 0; q < 3; q++) im[3 * i + q] = clamp((int)(255 * ::pow(c[q], .75)), 0, 255);
    }); save(out + "/square.ppm", W, W, px);
}
static void globe(const std::string &out) { // over the ship of FarOwner
    const int W = 700; std::vector<uint8_t> px(W * W * 3); uint8_t *im = px.data(); double a = .1017, o = .34 + Turn;
    d3 U = {::sin(a), ::cos(a) * ::cos(o), ::cos(a) * ::sin(o)}, E = {::cos(a), -::sin(a) * ::cos(o), -::sin(a) * ::sin(o)}, S = {0, -::sin(o), ::cos(o)}; __block int land = 0; __block int all = 0;
    PAR(W, row) { int l = 0, n = 0; for (int i = 0; i < W; i++) {
        double x = (i + .5) * 2 / W - 1, y = 1 - (row + .5) * 2 / W, r = x * x + y * y; if (r >= 1) continue; x *= .85; y *= .85; r = x * x + y * y; d3 d = E * x + S * y + U * ::sqrt(1 - r);
        float w = 2800, h = at(d, w).height, he = at(unit(d + E * (w / R)), w).height, hn = at(unit(d + S * (w / R)), w).height; n++; l += h > 0;
        float lit = max(0, dot(normalize(float3{h - he, w * .25f, h - hn}), normalize(float3{-.6f, .6f, .5f}))); float3 c = tint(h > 0 ? max(h, 7) : h, 0, h > 0 ? lit : 0, Ease(900, 1900, h));
        if (h < 0) c = lerp(float3{.10f, .19f, .30f}, float3{.04f, .09f, .2f}, Ease(0, 600, -h));
        for (int q = 0; q < 3; q++) im[3 * (row * W + i) + q] = clamp((int)(255 * ::pow(c[q], .75)), 0, 255); }
        __sync_fetch_and_add(&land, l); __sync_fetch_and_add(&all, n);
    }); printf("globe land %.1f %%\n", 100. * land / all); save(out + "/globe.ppm", W, W, px);
}
// Every river that starts in the square, followed to the sea on the map, and once more on the drawn
// ground: the lowest point across the channel may never climb much above what the water has passed.
// The ground bends the map, so look for the place that the bend carries onto the channel.
static double locate(d3 to, d3 &best) {
    d3 x = to; best = to; double miss = 1e9;
    for (int it = 0; it < 60; it++) {
        d3 u = unit(x), f = u * R, w = {::floor(f.x / 1024), ::floor(f.y / 1024), ::floor(f.z / 1024)}; Place o; o.cell = {(int)w.x, (int)w.y, (int)w.z}; f -= w * 1024; o.f = {(float)f.x, (float)f.y, (float)f.z};
        v3 bend = Coastline(o, 1); Place m = Move(o, bend); v3 n = {(float)u.x, (float)u.y, (float)u.z}, wan = ((Drift(m, -3, 20u) + .5f * Drift(m, -2, 21u)) * (1 / 1.75f) + Drift(m, -1, 22u) * (.25f / 1.75f)) * (ReliefCell * 2.2f * Meander);
#ifdef RELIEF_BEDS
        wan += Drift(m, 1, 23u) * 132.f;
#endif
        wan -= n * dot(wan, n); bend += wan; d3 e = to - (u * R + d3{bend.x, bend.y, bend.z}); e -= u * (e.x * u.x + e.y * u.y + e.z * u.z); double r = ::sqrt(e.x * e.x + e.y * e.y + e.z * e.z);
        if (r < miss) miss = r, best = u; if (r < 2) break; x = u * R + e * (it < 20 ? .7 : .35);
    }
    return miss;
}
static int rivers() {
    int starts = 0, sunk = 0, up = 0, longest = 0, wide = 0; std::vector<int> seg; std::vector<char> seen(C);
    for (int t = 0; t < C; t++) {
        const ReliefNode &a = _ReliefNodes[t]; if (a.height <= Drowned) continue;
        int to = a.next & 0xffffff; wide += to == t || _ReliefNodes[to].height > a.height;
        d3 d = unit(d3{a.x, a.y, a.z}); double e = ::asin(d.x) * R, n = (::atan2(d.z, d.y) - Turn) * R;
        if (fabs(e + 40000) > 50000 || fabs(n) > 50000) continue; starts++; int at = t, steps = 0;
        while (_ReliefNodes[at].height > Drowned && steps < C) { int to = _ReliefNodes[at].next & 0xffffff; if (to == at) break; up += _ReliefNodes[to].height > _ReliefNodes[at].height; if (!seen[at]) seen[at] = 1, seg.push_back(at); at = to; steps++; }
        sunk += _ReliefNodes[at].height <= Drowned; if (steps > longest) longest = steps;
    }
    std::vector<float> climb(seg.size()); float *cl = climb.data(); const int *sg = seg.data(); __block int lost = 0;
    PAR(seg.size(), i) {
        const ReliefNode &a = _ReliefNodes[sg[i]], &b = _ReliefNodes[a.next & 0xffffff]; d3 p = {a.x, a.y, a.z}, q = {b.x, b.y, b.z}, l = q - p; float low = 1e9;
        for (int k = 0; k <= 48; k++) {
            d3 best; double miss = locate(p + l * (k / 48.), best);
            if (miss > 20) { __sync_fetch_and_add(&lost, 1); continue; }
            float bed = max(at(best, 1).height, 0); low = min(low, bed); cl[i] = max(cl[i], bed - low);
            if (getenv("REACH")) { Terrain g = at(best, 1); if (bed - low > 1) printf("reach %d k %d bed %.1f low %.1f floor %.1f flow %.2f ends %.1f %.1f size %.1f\n", (int)i, k, bed, low, g.floor, g.flow, a.height - 100, b.height - 100, (a.width & 65535) / 32.); }
        }
    });
    int bad = 0; float worst = 0; for (float c : climb) bad += c > 1, worst = max(worst, c);
    printf("rivers of the square: %d on land, %d reach the sea, %d steps uphill, longest %d cells. Whole planet: %d uphill. Drawn: %d of %zu reaches climb over 1 m, worst %.1f m, %d points not found\n", starts, sunk, up, longest, wide, bad, seg.size(), worst, lost);
    // The horn of the saddle view: how far the ground falls all round it.
    double pe = 0, pn = 0; float top = -1e9; for (int j = 0; j <= 200; j++) for (int i = 0; i <= 125; i++) { double e = -18080 + i * 8, n = 3880 + j * 5; float h = at(place(e, n), 1).height; if (h > top) top = h, pe = e, pn = n; }
    printf("horn %.0f m at %.0f %.0f, falls", top, pe, pn);
    for (double r : {50., 100., 200., 400.}) { float sum = 0; for (int i = 0; i < 32; i++) sum += top - at(place(pe + r * ::cos(i * M_PI / 16), pn + r * ::sin(i * M_PI / 16)), 1).height; printf(" %.0f m within %.0f m,", sum / 32, r); } puts("");
    for (int i = 0; i < 225; i++) printf("anchor %d %d %.2f\n", -68000 + i % 15 * 4000, -28000 + i / 15 * 4000, at(place(-68000 + i % 15 * 4000, -28000 + i / 15 * 4000), 1).height);
    const int W = 1600; std::vector<float> slope(W * W); float *sl = slope.data(); // pairs a metre apart find any tear
    PAR(W * W, i) { double e = -40000 + ((int)(i % W) - W / 2) * 62.3, n = ((int)(i / W) - W / 2) * 62.3; float h = at(place(e, n), 1).height; sl[i] = h < 0 ? 0 : max(fabsf(at(place(e + 1, n), 1).height - h), fabsf(at(place(e, n + 1), 1).height - h)); });
    int cliff = 0, tear = 0, dry = 0; for (float c : slope) dry += c > 0, cliff += c > 1, tear += c > 3;
    printf("slopes of the square: %.2f %% of land over 45 degrees, %d of %d places over 72 degrees\n", 100. * cliff / dry, tear, dry);
    return sunk == starts && !up && !wide ? 0 : 1;
}
#ifdef RELIEF_BEDS
static double half(int t) { return RiverWidth * (_ReliefNodes[t].width & 65535u) / 32.; }
static d3 spot(int t) { return {_ReliefNodes[t].x, _ReliefNodes[t].y, _ReliefNodes[t].z}; }
static void chart(const std::string &file, d3 middle) { // plan with north up, one contact vertex to a pixel
    const int W = 1100, H = 760; std::vector<uint8_t> px(W * H * 3); uint8_t *im = px.data(); d3 at0; locate(middle, at0);
    double e0 = ::asin(at0.x) * R, n0 = (::atan2(at0.z, at0.y) - Turn) * R, c0 = ::cos(e0 / R); printf("%s at %.0f %.0f\n", file.c_str(), e0, n0);
    PAR(W * H, i) {
        double e = e0 + ((int)(i % W) - W / 2) * 4., n = n0 + (H / 2 - (int)(i / W)) * 4. / c0; Terrain s = at(place(e, n), 4);
        float a = at(place(e + 4, n), 4).height - s.height, b = at(place(e, n + 4 / c0), 4).height - s.height, wet = max(s.standing, 0) - Draft - s.height;
        float3 c = tint(max(s.height, 7), ::sqrt(a * a + b * b) / 4, max(0, dot(normalize(float3{-a, 4, -b}), normalize(float3{-.7f, .5f, .5f}))), 0);
        if (wet > 0) c = lerp(s.standing > 0 ? float3{.25f, .55f, .70f} : float3{.16f, .30f, .45f}, float3{.02f, .08f, .20f}, saturate(wet / 7));
        for (int q = 0; q < 3; q++) im[3 * i + q] = clamp((int)(255 * ::pow(c[q], .75)), 0, 255);
    }); save(file, W, H, px);
}
static int water(const std::string &out, bool draw) {
    std::vector<int> reach; std::vector<int> in(C), last(C, -1); int shrink = 0;
    for (int t = 0; t < C; t++) { int to = _ReliefNodes[t].next & 0xffffff; if (to == t || half(t) <= 22) continue; shrink += half(to) < half(t) && _ReliefNodes[t].height > Drowned; in[to]++; last[to] = t; if (_ReliefNodes[t].height > Drowned) reach.push_back(t); }
    int join = -1, mouth = -1;
    for (int k = 0, seed = 0; k < 200000 && (join < 0 || mouth < 0); k++) {
        int t = reach[Mix32(900001u + k) % reach.size()], to = _ReliefNodes[t].next & 0xffffff;
        if (join < 0 && in[to] >= 2 && half(t) > 34 && _ReliefNodes[to].height > Drowned + 20) join = to;
        if (mouth < 0 && half(t) > 45 && _ReliefNodes[t].height > Drowned + 8 && _ReliefNodes[to].height < Drowned - 4) mouth = t;
    }
    if (draw) { chart(out + "/bend.ppm", (spot(77553) + spot(78064)) * .5); chart(out + "/join.ppm", spot(join));
    { int to = _ReliefNodes[mouth].next & 0xffffff; double a = _ReliefNodes[mouth].height - Drowned, b = _ReliefNodes[to].height - Drowned; chart(out + "/mouth.ppm", spot(mouth) + (spot(to) - spot(mouth)) * (a / (a - b))); } return 0; }
    const int Reaches = 3000, Side = 72; const int *rp = reach.data(); size_t many = reach.size();
    __block int lost = 0, points = 0, dry = 0, uphill = 0, mixed = 0, submerged = 0, mouths = 0, hang = 0, over1 = 0, perched = 0; __block float worst = 0; float *w0 = &worst;
    PAR(Reaches, i) {
        int t = rp[Mix32((uint)i * 7919u + 17u) % many], to = _ReliefNodes[t].next & 0xffffff; d3 a = spot(t), l = spot(to) - a; float before = 1e9;
        for (int k = 1; k < 16; k++) {
            d3 best; double W = half(t) + (half(to) - half(t)) * k / 16.; if (W < 25) continue;
            if (locate(a + l * (k / 16.), best) > 3) { __sync_fetch_and_add(&lost, 1); continue; }
            Terrain c = at(best, 4); if (c.standing <= Draft) continue; __sync_fetch_and_add(&points, 1);
            if (c.standing - Draft <= c.height) __sync_fetch_and_add(&dry, 1);
            if (c.standing > before + .05f) __sync_fetch_and_add(&uphill, 1); before = min(before, c.standing);
            double e = ::floor(::asin(best.x) * R / 4) * 4, n = ::floor((::atan2(best.z, best.y) - Turn) * R / 4) * 4;
            // Square to the flow, 40 m past either edge: a river that runs along a dam shows here.
            d3 way; locate(a + l * ((k + .05) / 16.), way); way = unit(way - best); d3 side = {best.y * way.z - best.z * way.y, best.z * way.x - best.x * way.z, best.x * way.y - best.y * way.x};
            float low = min(at(unit(best + side * ((W + 40) / R)), 4).height, at(unit(best - side * ((W + 40) / R)), 4).height); if (low < c.standing - 5) __sync_fetch_and_add(&perched, 1);
            if (k % 5) continue; std::vector<Terrain> g(Side * Side);
            for (int q = 0; q < Side * Side; q++) g[q] = at(place(e + (q % Side - Side / 2) * 4, n + (q / Side - Side / 2) * 4), 4);
            for (int q = 0; q < Side * (Side - 1); q++) { if (q % Side == Side - 1) continue; int tri[2][3] = {{q, q + 1, q + Side}, {q + 1, q + Side, q + Side + 1}};
                for (auto &v : tri) { int some = 0; float deep = 0; for (int x : v) if (g[x].standing > .5f) some++, deep = max(deep, g[x].standing - Draft - g[x].height); if (some == 0 || some == 3) continue; bool none = false; for (int x : v) none |= g[x].standing == 0; if (!none) continue;
                    __sync_fetch_and_add(&mixed, 1);
                    // Even outside the channel, the sea covers the whole triangle.
                    bool sea = true;
                    for (int x : v) sea &= g[x].height < -Draft;
                    if (sea) { __sync_fetch_and_add(&submerged, 1); continue; }
                    // A zero inside the submerged channel is continuous with the ocean.
                    bool mouth = true;
                    for (int x : v) if (g[x].standing == 0 && (!g[x].inChannel || g[x].height >= -Draft)) mouth = false;
                    if (mouth) { __sync_fetch_and_add(&mouths, 1); continue; }
                    if (deep > 0) { __sync_fetch_and_add(&hang, 1); if (deep > 1) __sync_fetch_and_add(&over1, 1); if (deep > *w0) { *w0 = deep; if (getenv("REACH")) { printf("hang %d k %d deep %.2f W %.0f lat %.2f", t, k, deep, W, e / R); for (int x : v) printf(" (%d,%d g %.1f s %.1f)", x % Side - Side / 2, x / Side - Side / 2, g[x].height, g[x].standing); puts(""); } } } } }
        }
    });
    printf("water: %zu reaches above the sea, %d grow narrower. Dice: %d points on the centre line, %d dry, %d uphill, %d not found, %d with land 5 m lower beside them. %d triangles at the end of the water, %d entirely under sea level, %d other submerged mouths, %d spilling over a bank, %d deeper than 1 m, worst %.2f m\n", many, shrink, points, dry, uphill, lost, perched, mixed, submerged, mouths, hang, over1, worst);
    return dry || hang;
}
#endif
// Forms a person sees from where he stands: what is left of the 4 m contact ground inside 40 m
// once the broad slope and its curve are taken off. FORMS holds "east north bearing" for each eye.
struct Form { float height, slope, step; bool pad, sea; };
static Form form(double e, double n) {
    const int S = 10; float h[2 * S + 1][2 * S + 1]; double A[6][7] = {}; Form o = {}; double c = ::cos(e / R);
    for (int j = -S; j <= S; j++) for (int i = -S; i <= S; i++) h[j + S][i + S] = at(place(e + i * 4, n + j * 4 / c), 4).height;
    o.sea = h[S][S] < 1; auto in = [&](int i, int j) { return i * i + j * j <= S * S; };
    for (int j = -S; j <= S; j++) for (int i = -S; i <= S; i++) if (in(i, j)) { double x = i / 10., y = j / 10., v[7] = {1, x, y, x * x, x * y, y * y, h[j + S][i + S] - h[S][S]}; for (int a = 0; a < 6; a++) for (int b = 0; b < 7; b++) A[a][b] += v[a] * v[b]; }
    for (int a = 0; a < 6; a++) for (int r = 0; r < 6; r++) if (r != a) { double f = A[r][a] / A[a][a]; for (int b = a; b < 7; b++) A[r][b] -= f * A[a][b]; }
    double q[6]; for (int a = 0; a < 6; a++) q[a] = A[a][6] / A[a][a];
    std::vector<float> left; for (int j = -S; j <= S; j++) for (int i = -S; i <= S; i++) if (in(i, j)) { double x = i / 10., y = j / 10.; left.push_back(h[j + S][i + S] - h[S][S] - (q[0] + q[1] * x + q[2] * y + q[3] * x * x + q[4] * x * y + q[5] * y * y)); }
    std::sort(left.begin(), left.end()); o.height = left[left.size() * 99 / 100] - left[left.size() / 100]; o.slope = ::hypot(q[1], q[2]) / 40;
    for (int j = -S; j <= S; j++) for (int i = -S; i < S - 1; i++) o.step = max(o.step, max(fabsf(h[j + S][i + 2 + S] - h[j + S][i + S]), fabsf(h[i + 2 + S][j + S] - h[i + S][j + S])));
    // Level ground for a hull somewhere inside, as LandingSite.Survey asks for.
    for (int j = 3; j < 2 * S - 2 && !o.pad; j++) for (int i = 2; i < 2 * S - 1 && !o.pad; i++) { float x = (h[j][i + 1] - h[j][i - 1]) / 2, y = (h[j + 1][i] - h[j - 1][i]) / 2; bool fit = x * x + y * y < .0256f; for (int b = -2; b <= 2 && fit; b++) for (int a = -1; a <= 1; a++) fit &= fabsf(h[j + b][i + a] - h[j][i] - x * a - y * b) < .13f; o.pad = fit; }
    return o;
}
static void eyes(const std::string &out, const std::vector<d3> &sites) {
    const int W = 480, H = 270, Across = 3, Rows = (sites.size() + Across - 1) / Across; const double k = ::tan(58 * M_PI / 360), pix = 2 * k / H;
    std::vector<uint8_t> px(W * Across * H * Rows * 3); uint8_t *im = px.data(); const d3 *site = sites.data();
    for (size_t v = 0; v < sites.size(); v++) {
        d3 s = site[v], U = place(s.x, s.y); double a = s.x / R, o = s.y / R + Turn, y0 = s.z * M_PI / 180; d3 E = {::cos(a), -::sin(a) * ::cos(o), -::sin(a) * ::sin(o)}, N = {0, -::sin(o), ::cos(o)}, fw = E * ::sin(y0) + N * ::cos(y0), rt = E * ::cos(y0) - N * ::sin(y0), eye = U * (R + max(at(U, 4).height, 0) + 1.76), sun = unit(rt * -.8 + fw * .25 + U * .42);
        PAR(W * H, i) {
            d3 r = unit(fw + rt * (((i % W) + .5 - W / 2.) * pix) + U * ((H / 2. - (i / W) - .5) * pix)), c = {.62, .68, .75}; double t = 1, last = 0; bool hit = false;
            auto gap = [&](double q) { d3 p = eye + r * q; double m = ::sqrt(p.x * p.x + p.y * p.y + p.z * p.z); return m - R - max(at(p / m, max(4, q * pix)).height, 0); };
            for (int q = 0; q < 500 && t < 30000; q++) { double g = gap(t); if (g < 0) { double lo = last, hi = t; for (int b = 0; b < 8; b++) { double z = (lo + hi) / 2; (gap(z) < 0 ? hi : lo) = z; } t = hi; hit = true; break; } if (g > 2500) break; last = t; t += fmax(fmax(.4, t * .012), g * .5); }
            if (hit) {
                d3 p = eye + r * t, n = unit(p); double w = fmax(4, t * pix); float h = at(n, w).height, he = at(unit(p + E * w), w).height, hn = at(unit(p + N * w), w).height; d3 nn = unit(n * w - E * (he - h) - N * (hn - h)); if (h < 0) nn = n; double lit = fmax(0, nn.x * sun.x + nn.y * sun.y + nn.z * sun.z);
                if (lit > 0) for (double q = w * 1.5; q < 4000; q *= 1.4) { d3 z = p + n * .5 + sun * q; double l = ::sqrt(z.x * z.x + z.y * z.y + z.z * z.z); if (l - R < at(z / l, fmax(w, q * .05)).height) { lit = 0; break; } }
                float3 b = tint(h, ::sqrt((he - h) * (he - h) + (hn - h) * (hn - h)) / w, lit, 0); double f = 1 - ::exp(-t / 20000); c = d3{b.x, b.y, b.z} * (1 - f) + c * f;
            }
            size_t to = ((v / Across * H + i / W) * W * Across + v % Across * W + i % W) * 3; for (int q = 0; q < 3; q++) im[to + q] = clamp((int)(255 * ::pow(c[q], .75)), 0, 255);
        });
    }
    save(out + "/eyes.ppm", W * Across, H * Rows, px);
}
static void forms(const std::string &out) {
    std::vector<d3> sites; if (const char *s = getenv("FORMS")) { d3 v; int used; double x, y, z; while (sscanf(s, "%lf %lf %lf%n", &x, &y, &z, &used) == 3) sites.push_back(d3{x, y, z}), s += used; }
    for (size_t i = 0; i < sites.size(); i++) { Form f = form(sites[i].x, sites[i].y); printf("form %2zu height %.2f slope %.3f step over 8 m %.2f pad %d\n", i + 1, f.height, f.slope, f.step, f.pad); }
    const int Dice = 3000; std::vector<Form> all(Dice); std::vector<int> kind(Dice); Form *to = all.data(); int *kn = kind.data();
    PAR(Dice, i) { // uniform over the sphere, dry places only
        for (uint k = 0; k < 40; k++) { uint s = 7000003u + (uint)i * 41u + k; double e = ::asin(2. * Unit(s) - 1) * R, n = (2. * Unit(s ^ 0x5bd1e995u) - 1) * M_PI * R; if (fabs(e) > R * 1.2 || at(place(e, n), 4).height < 1) continue; to[i] = form(e, n); int best = 0;
#ifdef RELIEF_BEDS
            Terrain g = at(place(e, n), 4); d3 u = place(e, n), v = u * R, w = {::floor(v.x / 1024), ::floor(v.y / 1024), ::floor(v.z / 1024)}; Place p; p.cell = {(int)w.x, (int)w.y, (int)w.z}; v -= w * 1024; p.f = {(float)v.x, (float)v.y, (float)v.z}; best = Kind(p, g.height, g.floor);
#endif
            kn[i] = best; return; }
        kn[i] = -1;
    });
    const char *names[] = {"heath", "meadow", "woodland", "marsh", "tundra", "sun flats"};
    for (int b = -1; b < 6; b++) { std::vector<float> h; int pads = 0, seen = 0, level = 0, flat = 0; for (int i = 0; i < Dice; i++) if (kind[i] >= 0 && (b < 0 || kind[i] == b)) { h.push_back(all[i].height); seen += all[i].height > 1.5f; pads += all[i].pad; if (all[i].slope < .06f) level++, flat += all[i].height > 1.5f; }
        if (h.empty()) continue; std::sort(h.begin(), h.end()); size_t n = h.size(); printf("dice %-9s %4zu places: form 10/50/90 %% %.2f %.2f %.2f m, over 1.5 m %.0f %%, a pad within 40 m %.0f %%, %d places on level ground of which %.0f %% over 1.5 m\n", b < 0 ? "all" : names[b], n, h[n / 10], h[n / 2], h[n * 9 / 10], 100. * seen / n, 100. * pads / n, level, 100. * flat / (level ? level : 1)); }
    if (!sites.empty()) eyes(out, sites);
}
int main(int n, char **v) {
    std::string out = v[1], want = std::string(",") + v[2] + ","; load(out + "/planes");
    auto on = [&](const char *s) { return want.find(std::string(",") + s + ",") != std::string::npos; };
    for (Eye e : {Eye{"valley", -17768, 2716, 165, 5, 0, 64}, Eye{"saddle", -17768, 2716, 710, 9, 2, 48}, Eye{"spur", -17768, 2716, 260, 3, -60, 60}, Eye{"crest", -17768, 5500, 260, 3, -75, 60}}) if (on(e.name)) flight(e, out);
#ifdef RELIEF_BAY
    if (on("bay")) {
        // Contact lattice. Follow the northeast thalweg through the saddle
        // to the first submerged reach of the unmodified coast.
        for (int x = 416; x <= 1100; x += 4) {
            int z = 4 * (int)round((-100 + 510 * Ease(538, 1140, x)) / 4);
            auto s = at(place(-49972 + x, 37708 + z), 4);
            float h = Terraces(-49972 + x, 37708 + z, 4, s.height, s.flow);
            if (x % 100 == 0 || h >= 0 || x == 1100)
                printf("inlet %d %d before %.2f after %.2f\n", x, z, s.height, h);
            if (h >= 0 || (x == 1100 && s.height >= 0)) return 1;
        }
    }
#endif
    if (on("coast")) {
        for (int z = 400; z >= -600; z -= 50) {
            printf("N%4d ", z);
            for (int x = 0; x <= 2000; x += 50)
                printf("%4.0f", at(place(-49972 + x, 37708 + z), 4).height);
            puts("");
        }
    }
#ifdef RELIEF_BEDS
    if (on("river")) water(out, true); if (on("water") && water(out, false)) return 1;
#endif
    if (on("forms")) forms(out);
    if (on("cost")) for (int turn = 0; turn < 5; turn++) { // one thread, contact spacing, places by dice
        float sum = 0; auto t = std::chrono::steady_clock::now(); for (uint i = 0; i < 100000; i++) sum += at(place((Unit(i) - .5) * 2e6, (Unit(i ^ 0x5bd1e995u) - .5) * 6e6), 4).height;
        printf("cost %.3f us a sample (%.0f)\n", std::chrono::duration<double, std::micro>(std::chrono::steady_clock::now() - t).count() / 100000, sum);
    }
    if (on("square")) square(out); if (on("globe")) globe(out);
    return atoi(v[3]) ? rivers() : 0;
}

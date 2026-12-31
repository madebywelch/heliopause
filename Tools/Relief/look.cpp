// See look.py. Vector words of HLSL on clang's vectors, then the shader's own text.
#include <dispatch/dispatch.h>
#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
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
    ReliefRadius = R; ReliefCell = R * M_PI / (2 * N);
}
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
            // The ground bends the map, so look for the place that the bend carries onto the channel.
            d3 to = p + l * (k / 48.), x = to, best = to; double miss = 1e9;
            for (int it = 0; it < 60; it++) {
                d3 u = unit(x), f = u * R, w = {::floor(f.x / 1024), ::floor(f.y / 1024), ::floor(f.z / 1024)}; Place o; o.cell = {(int)w.x, (int)w.y, (int)w.z}; f -= w * 1024; o.f = {(float)f.x, (float)f.y, (float)f.z};
                v3 bend = Coastline(o, 1); Place m = Move(o, bend); v3 n = {(float)u.x, (float)u.y, (float)u.z}, wan = ((Drift(m, -3, 20u) + .5f * Drift(m, -2, 21u)) * (1 / 1.75f) + Drift(m, -1, 22u) * (.25f / 1.75f)) * (ReliefCell * 2.2f * Meander);
                wan -= n * dot(wan, n); bend += wan; d3 e = to - (u * R + d3{bend.x, bend.y, bend.z}); e -= u * (e.x * u.x + e.y * u.y + e.z * u.z); double r = ::sqrt(e.x * e.x + e.y * e.y + e.z * e.z);
                if (r < miss) miss = r, best = u; if (r < 2) break; x = u * R + e * (it < 20 ? .7 : .35);
            }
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
    if (on("square")) square(out); if (on("globe")) globe(out);
    return atoi(v[3]) ? rivers() : 0;
}

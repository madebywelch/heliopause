// Bakes the wind-blown sand of Ochre into one file, wind toward +x.
//
//   clang++ -std=c++20 -O3 -ffast-math Tools/Dunes/dunes.cpp -o dunes
//   ./dunes Assets/Heliopause/Shore/Resources/Dunes.bytes
//
// Four square fields that wrap at their edges: a sand sea of linked crescents,
// single barchans on bare ground, the hand-sized ripples that cover both and the
// tongues that slide down a slip face.
// The file starts with the field count. Each field stores its size, metres per
// cell and highest point, then its heights as 16 bit fractions of that height.
// Every step runs in a fixed order from a fixed seed, so a bake repeats exactly.
//
// Adapted from Tools/sky/dunes/dunes.cpp and blow.cpp of OpenCitizen
// (https://github.com/adamkutak/openCitizen), MIT License, Copyright (c) 2026
// OpenCitizen Contributors. See NOTICE.md for the permission notice.
//
// Grains hop downwind, settle in the lee and slide at the angle of repose (Werner
// 1995). A reduced transport model then sharpens the brinks and slip faces (after
// Kroy, Sauermann and Herrmann 2002).
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <functional>
#include <thread>
#include <vector>

namespace {
constexpr float Degrees = .0174533f, Repose = 33 * Degrees, Lee = 14 * Degrees;
constexpr int X[8] = {1, 1, 0, -1, -1, -1, 0, 1}, Y[8] = {0, 1, 1, 1, 0, -1, -1, -1};

struct Rng {
    uint64_t s;
    uint32_t next() { s ^= s << 13; s ^= s >> 7; s ^= s << 17; return uint32_t(s >> 32); }
    float unit() { return next() * 2.3283064e-10f; }
};

struct Field {
    int n;
    float cell;
    std::vector<float> h;
    Field(int n, float cell) : n(n), cell(cell), h(size_t(n) * n) {}
    int wrap(int v) const { return v & (n - 1); }
    float& at(int x, int y) { return h[size_t(wrap(y)) * n + wrap(x)]; }
    float at(int x, int y) const { return h[size_t(wrap(y)) * n + wrap(x)]; }
    float linear(float x, float y) const {
        int i = int(std::floor(x)), j = int(std::floor(y));
        float u = x - i, v = y - j;
        return (at(i, j) * (1 - u) + at(i + 1, j) * u) * (1 - v) + (at(i, j + 1) * (1 - u) + at(i + 1, j + 1) * u) * v;
    }
};

// Each row reads only the previous state, so the split cannot change a result.
void rows(int n, const std::function<void(int)>& work) {
    std::vector<std::thread> pool;
    for (int t = 0; t < 8; ++t) pool.emplace_back([&, t] { for (int y = n * t / 8; y < n * (t + 1) / 8; ++y) work(y); });
    for (auto& t : pool) t.join();
}

Field refined(const Field& from) {
    Field to(from.n * 2, from.cell * .5f);
    auto cubic = [](float a, float b, float c, float d, float t) {
        return b + .5f * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a)));
    };
    rows(to.n, [&](int y) {
        for (int x = 0; x < to.n; ++x) {
            float u = x * .5f - .25f, v = y * .5f - .25f, k[4];
            int i = int(std::floor(u)), j = int(std::floor(v));
            for (int q = 0; q < 4; ++q)
                k[q] = cubic(from.at(i - 1, j + q - 1), from.at(i, j + q - 1), from.at(i + 1, j + q - 1), from.at(i + 2, j + q - 1), u - i);
            to.at(x, y) = std::fmax(0.f, cubic(k[0], k[1], k[2], k[3], v - j));
        }
    });
    return to;
}

class Grains {
public:
    Grains(Field& f, uint64_t seed) : f(f), r{seed * 0x9e3779b97f4a7c15ull + 77}, limit(std::tan(Repose) * f.cell),
        shade(std::tan(Lee) * f.cell), slab(f.cell * (f.n >= 512 ? .04f : f.n >= 256 ? .07f : .1f)) {}

    void blow(int seasons, float spread) {
        for (int s = 0; s < seasons; ++s) {
            float a = spread * ((s / 6) % 2 - .5f) + .12f * std::sin(s * .7f);
            wx = std::cos(a);
            wy = std::sin(a);
            for (size_t i = 0; i < f.h.size(); ++i) hop();
        }
    }

private:
    Field& f;
    Rng r;
    const float limit, shade, slab;
    float wx = 1, wy = 0;

    bool lit(float x, float y, float here) const {
        for (int k = 1; k < 90; k += k < 12 ? 1 : 3)
            if (f.linear(x - wx * k, y - wy * k) - here > shade * k) return false;
        return true;
    }

    void slide(int x, int y) {
        for (int go = 0; go < 24; ++go) {
            float here = f.at(x, y), worst = 0;
            int step = 0, start = r.next() & 7;
            for (int k = 0; k < 8; ++k) {
                int d = (k + start) & 7;
                float over = here - f.at(x + X[d], y + Y[d]) - limit * (d & 1 ? 1.41421f : 1);
                if (over > worst) { worst = over; step = d; }
            }
            if (worst <= 0) return;
            float move = std::fmin(here, worst * .4f);
            f.at(x, y) -= move;
            x += X[step];
            y += Y[step];
            f.at(x, y) += move;
        }
    }

    void hop() {
        int x = r.next() & (f.n - 1), y = r.next() & (f.n - 1);
        float here = f.at(x, y);
        if (here <= .001f || !lit(x, y, here)) return;
        float take = std::fmin(here, slab * (.5f + r.unit()));
        f.at(x, y) -= take;
        for (int d = 0; d < 8; ++d)
            if (f.at(x + X[d], y + Y[d]) - f.at(x, y) > limit * (d & 1 ? 1.41421f : 1)) slide(x + X[d], y + Y[d]);
        float px = x, py = y;
        for (int n = 0; n < 40; ++n) {
            // The wind is stronger over a crest and carries farther.
            float reach = std::fmax(1.6f, 14 / f.cell) * (1 + .03f * std::fmin(60.f, f.linear(px, py))) * (.7f + .6f * r.unit());
            px += wx * reach;
            py += wy * reach;
            int i = int(std::lround(px)), j = int(std::lround(py));
            float there = f.at(i, j);
            if (n < 39 && r.unit() >= (there > .02f ? .6f : .35f) && lit(px, py, there)) continue;
            f.at(i, j) += take;
            slide(f.wrap(i), f.wrap(j));
            return;
        }
    }
};

void settle(Field& f, int most) {
    const float limit = std::tan(Repose) * f.cell;
    std::vector<float> worst(f.n);
    for (int k = 0; k < most; ++k) {
        const Field g = f;
        rows(f.n, [&](int y) {
            worst[y] = 0;
            for (int x = 0; x < f.n; ++x) {
                float here = g.at(x, y), change = 0;
                for (int d = 0; d < 8; ++d) {
                    float next = g.at(x + X[d], y + Y[d]), over = std::fabs(here - next) - limit * (d & 1 ? 1.41421f : 1);
                    if (over <= 0) continue;
                    change += (here > next ? -over : over) * (d & 1 ? .09f : .14f);
                    worst[y] = std::max(worst[y], over);
                }
                f.at(x, y) = std::fmax(0.f, here + change);
            }
        });
        if (*std::max_element(worst.begin(), worst.end()) < .02f * f.cell) return;
    }
}

struct Air { float spread, gain, fill, creep, floor, recover; };

// Saltating sand as a flow. It grows with height and slope, takes some metres to
// fill or to drop, and stops in the separation bubble behind a brink.
void stream(Field& f, float travel, const Air& air) {
    const int n = f.n;
    const float c = f.cell, top = *std::max_element(f.h.begin(), f.h.end()), K = 1 / 30.f, tall = 40;
    const float quick = 1.7f * std::pow(std::max(1.f, 1.3f * top / tall), .7f), dt = .4f * c / (K * quick);
    const float lee = std::tan(Lee) * c, load = 1 - std::exp(-c / air.fill);
    const int steps = int(travel * quick / (.4f * c) + .5f), season = std::max(1, int(24 / (.4f * c)));
    std::vector<float> flow(n, 1.f), top0(n), roof(n, 0.f), wind(n, 1.f), flow1(n), roof1(n), wind1(n), delta(f.h.size());
    for (int s = 0; s < steps; ++s) {
        float a = air.spread * ((s / season) % 2 - .5f) + .24f * std::sin(s * .23f) + .10f * std::sin(s * 1.71f);
        float shear = std::tan(a), run = std::sqrt(1 + shear * shear);
        int k0 = int(std::floor(-shear));
        float mix = -shear - k0;
        for (int m = 0; m < n; ++m) top0[m] = f.at(n - 1, m);
        // The first lap fills the air around the wrapped edge.
        for (int lap = 0; lap < 2; ++lap)
        for (int x = 0; x < n; ++x) {
            for (int y = 0; y < n; ++y) {
                int A = f.wrap(y + k0), B = f.wrap(y + k0 + 1);
                auto from = [&](const std::vector<float>& v) { return v[A] * (1 - mix) + v[B] * mix; };
                float in = from(flow), before = from(top0), here = f.at(x, y);
                float shadow = std::max(before, from(roof)) - lee * run, w = from(wind);
                bool calm = shadow > here + .05f;
                w = calm ? w * std::exp(-c * run / 5) : w + (1 - w) * (1 - std::exp(-c * run / air.recover));
                float full = calm ? 0 : w * (air.floor + K * tall * std::pow(here / tall, 1.7f)
                    + air.gain * std::clamp((here - before) / (c * run), -.2f, .3f));
                float out = in + (full - in) * (full < in ? 1 - std::exp(-c * run / 6) : load * run);
                out = std::fmax(0.f, std::fmin(out, in + here * c * run / dt));
                flow1[y] = out;
                roof1[y] = shadow;
                wind1[y] = w;
                if (lap) delta[size_t(y) * n + x] = (in - out) * dt / (c * run);
            }
            for (int y = 0; y < n; ++y) top0[y] = f.at(x, y);
            flow.swap(flow1);
            roof.swap(roof1);
            wind.swap(wind1);
        }
        for (size_t i = 0; i < f.h.size(); ++i) f.h[i] = std::fmax(0.f, f.h[i] + delta[i]);
        // Grains roll slightly downhill, which keeps the stoss side gentle.
        const Field g = f;
        const float D = std::fmin(.2f, air.creep * dt / (c * c)), steep = .42f * c;
        rows(n, [&](int y) {
            for (int x = 0; x < n; ++x)
            for (int d = 0; d < 8; d += 2) {
                float o = g.at(x + X[d], y + Y[d]) - g.at(x, y);
                if (std::fabs(o) < steep) f.at(x, y) += D * o;
            }
        });
        settle(f, s + 1 == steps ? 4000 : 6);
    }
}

// Dry sand fails in shallow tongues, each cut into those before it: a sharp
// scarp upslope, a sunken track between levees and a raised snout. They slide
// toward +x.
Field avalanches() {
    Field f(1024, .02f);
    Rng r{0x5eed1e55ull};
    auto smooth = [](float a, float b, float v) {
        v = std::clamp((v - a) / (b - a), 0.f, 1.f);
        return v * v * (3 - 2 * v);
    };
    for (int k = 0; k < 900; ++k) {
        // Late failures are the smallest, so wide tongues never bury them all.
        const float age = k / 900.f, half = (.16f + .60f * r.unit() * r.unit()) * (1.25f - .75f * age);
        const float length = half * (9 + 13 * r.unit()), thick = .010f + .022f * half;
        const float x0 = r.unit() * 1024, y0 = r.unit() * 1024, bend = (r.unit() - .5f) * half * 2.2f, turn = r.unit() * 6.28f;
        const float lobes = 2 + 3 * r.unit(), skew = (r.unit() - .5f) * .5f;
        const int down = int(length / f.cell) + 2, wide = int(2.4f * half / f.cell) + 2;
        for (int i = -4; i <= down; ++i)
        for (int j = -wide; j <= wide; ++j) {
            const float along = i * f.cell / length, s = std::clamp(along, 0.f, 1.f);
            // The track opens from the scarp and swells toward the snout.
            float edge = half * (.42f + .58f * smooth(0, .75f, s)) * (1 + .13f * std::sin(s * lobes * 9 + turn));
            const float across = (j * f.cell - bend * std::sin(s * 3.1f + turn) * s) / edge, a = std::fabs(across + skew * s * .3f);
            const float front = 1 - (1 - along) * length / (1.3f * half);
            const float nose = front > 0 ? std::sqrt(a * a + front * front) : a;
            const float back = -along * length / (.35f * half) + a * a * .8f;
            if (nose > 1.25f || back > .9f) continue;
            const float inside = (1 - smooth(.94f, 1.10f, nose)) * (1 - smooth(-.08f, .04f, back));
            const float levee = smooth(.50f, .86f, a) * (1 - .6f * smooth(.75f, 1, s));
            const float fill = smooth(.40f, .92f, s);
            const float shape = thick * (-1.0f * (1 - fill) * (1 - .5f * levee) + .75f * levee + 1.25f * fill * std::sqrt(std::max(0.f, 1 - .55f * nose * nose)));
            float& here = f.at(int(x0) + i, int(y0) + j);
            here += inside * (.25f * here + shape - here);
        }
    }
    const float low = *std::min_element(f.h.begin(), f.h.end());
    for (auto& h : f.h) h -= low;
    return f;
}
}

int main(int count, char** args) {
    if (count != 2) { std::fprintf(stderr, "dunes OUTPUT\n"); return 2; }
    struct Recipe {
        const char* name;
        int coarse, seasons[3];
        float cell, sand, spread, travel[2];
        uint64_t seed;
        Air air;
    };
    const Recipe recipes[] = {
        // A narrow fan of winds and enough sand to fill the troughs join the
        // crests into brinks hundreds of metres long.
        {"ridges", 128, {300, 240, 160}, 16, 17, 14, {300, 40}, 5, {0, 1.4f, 12, .15f, .25f, 100}},
        {"barchans", 128, {600, 420, 260}, 16, 2.4f, 6, {600, 60}, 41, {0, 1.4f, 12, .1f, .3f, 80}},
        // Ripples are the same instability stopped early, before the crests merge.
        {"ripples", 1024, {160, 0, 0}, 4, 8, 4, {70, 0}, 1, {0, .8f, 12, .15f, .25f, 100}},
    };
    std::vector<Field> fields;
    for (auto& recipe : recipes) {
        Field f(recipe.coarse, recipe.cell);
        Rng r{recipe.seed * 7919 + 1};
        for (auto& h : f.h) h = recipe.sand * (.9f + .2f * r.unit());
        Air air = recipe.air;
        air.spread = recipe.spread * Degrees;
        for (int k = 0; k < 3 && recipe.seasons[k]; ++k) {
            if (k) f = refined(f);
            Grains(f, recipe.seed + k).blow(recipe.seasons[k], air.spread);
        }
        stream(f, recipe.travel[0], air);
        if (recipe.travel[1]) {
            f = refined(f);
            stream(f, recipe.travel[1], air);
        }
        const float low = f.n > recipe.coarse ? 0 : *std::min_element(f.h.begin(), f.h.end());
        for (auto& h : f.h) h -= low;
        std::printf("%s: %d x %d at %.0f m, top %.2f m\n", recipe.name, f.n, f.n, f.cell, *std::max_element(f.h.begin(), f.h.end()));
        fields.push_back(f);
    }
    fields.push_back(avalanches());
    std::FILE* out = std::fopen(args[1], "wb");
    if (!out) { std::perror(args[1]); return 1; }
    const int32_t kinds = int32_t(fields.size());
    bool written = std::fwrite(&kinds, 4, 1, out) == 1;
    for (const Field& f : fields) {
        const float top = *std::max_element(f.h.begin(), f.h.end());
        const int32_t size = f.n;
        std::vector<uint16_t> packed(f.h.size());
        for (size_t i = 0; i < packed.size(); ++i) packed[i] = uint16_t(std::lround(f.h[i] / top * 65535));
        written &= std::fwrite(&size, 4, 1, out) == 1 && std::fwrite(&f.cell, 4, 1, out) == 1 && std::fwrite(&top, 4, 1, out) == 1
            && std::fwrite(packed.data(), 2, packed.size(), out) == packed.size();
    }
    if (std::fclose(out) || !written) { std::perror(args[1]); return 1; }
}

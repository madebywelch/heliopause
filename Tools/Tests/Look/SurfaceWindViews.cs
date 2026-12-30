using System;
using System.Collections;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("bank-gusts")]
        static IEnumerator SurfaceWindSurvey(Vector3 spot, Vector3 light)
        {
            var gust = new Vector3(-3, 0, 4);
            void Check(float metres, bool grass, float fraction, float tolerance = .000001f)
            {
                var actual = Squall.NearGroundWind(gust, metres, grass);
                if (!((actual - gust * fraction).magnitude <= tolerance * gust.magnitude))
                    throw new InvalidOperationException($"Wind at {metres} m grass={grass} got {actual:R}, expected {fraction} of {gust}");
            }
            Check(0, true, 0);
            Check(.001f, false, 0);
            // Stull 17.53 with 1 mm roughness. Two and three decades out of four.
            Check(.1f, false, .5f);
            Check(1, false, .75f);
            // FAO 56 Annex 2 Table 2.9, conversion to 2 m rounded to three places.
            Check(2, true, .748f, .0005f);
            Check(1, true, .748f / 1.178f, .0005f);
            // Campbell & Norman, Table 5.2, a=2.5, joined at 120 and 12 mm.
            Check(.12f, true, .15313354f);
            Check(.075f, true, .05996795f);
            Check(.006f, true, .01163797f);

            deadline += 600;
            // Keep the hp-t8ble lips fixed. Plant can select a nearby tuft on another run.
            foreach (var (seed, e, n) in new[] { (727, -5974.78795, 38518.85622), (722, -79555.184, -37089.659) })
            {
                RunChecks.Planting site = null;
                foreach (var step in RunChecks.Plant(game, seed, 4, true, x => site = x)) yield return step;
                if (site.fault != null) throw new InvalidOperationException(site.fault);
                if (!game.weather.DebugPanel.Set(game, WeatherPreset.Live))
                    throw new InvalidOperationException("Cannot restore live weather");

                // Same lips and dawn clock as hp-t8ble, research commit 1847f5066.
                double lat = e / Radius, lon = n / Radius, now = BinarySystem.Time;
                float h = IntactHeight(e, n);
                if (!(h > 0) || Math.Abs(site.east-e)>10 || Math.Abs(site.north-n)>10)
                    throw new InvalidOperationException($"Missing dry bank {seed} at {e},{n} on Vesper {ReliefMap.Revision}");
                var point = Point(lat, lon);
                var day = WorldClimate.DayAt(0, lat, lon, h, now);
                double dawn = now + day.Sunrise;
                int lit = 0, bare = 0, grass = 0;
                float low = float.PositiveInfinity;
                for (int cycle = 0; cycle < 2; cycle++)
                {
                    double start = dawn + cycle * day.Length;
                    var weather = WorldClimate.DayAt(0, lat, lon, h, start);
                    for (int s = 0; s < day.Length; s++)
                    {
                        var wind = Squall.Sample(point, (float)(start + s), out _).Wind;
                        if (!float.IsFinite(wind.sqrMagnitude)) throw new InvalidOperationException("Invalid wind");
                        low = Mathf.Min(low, wind.magnitude);
                        if (weather.Sun(s) <= 0) continue;
                        lit++;
                        if (Squall.NearGroundWind(wind, .075f, false).magnitude < 2) bare++;
                        if (Squall.NearGroundWind(wind, .075f, true).magnitude < 2) grass++;
                    }
                }
                if (lit == 0) throw new InvalidOperationException($"No daylight at bank {seed}");
                Debug.Log($"LOOK wind bank {seed} world {Seed(0)} lip {e:R},{n:R} dawn {dawn:R} day {day.Length:R} min {low:R} daylight {lit} below 2 m/s at 75 mm bare {bare} ({100d*bare/lit:F4}%) grass {grass} ({100d*grass/lit:F4}%)");
            }
        }
    }
}

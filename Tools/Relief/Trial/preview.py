"""Studio scratch copy only: puts one of three lands of Vesper into the copy. today, the
first trial (hp-qbq2g) or new. The land before has to be taken back first, run.sh does."""
from pathlib import Path
import gzip, os, subprocess, sys

assert os.environ['OUT'] and not Path('.git').exists()
mode = sys.argv[1]
look = Path('Tools/Tests/Look/RidgeViews.cs')
if mode == 'views':
    src = look.read_text()
    start = src.index('            // North')
    end = src.index('            FarOwner()')
    look.write_text(src[:start] + '''
            // Heights of the ground one walks on, to compare with look.py --check.
            for(int i=0;i<225;i++) Log($"anchor {-68000+i%15*4000} {-28000+i/15*4000} {OceanWorld.IntactHeight(-68000+i%15*4000,-28000+i/15*4000):F2}");
            var air=game.weather.Airflow;
            foreach(var (name,x,z,h,pitch,yaw,fov) in new[]{
                ("valley",-17768,2716,165,5,0,64),
                ("spur",-17768,2716,260,3,-60,60),
                ("crest",-17768,5500,-260,3,-75,60),
                ("saddle",-17768,2716,710,9,2,48)
            })
            {
                double lat=x/OceanWorld.Radius,lon=z/OceanWorld.Radius;
                float up=h>0 ? h : OceanWorld.IntactHeight(x,z)-h; // above the sea, or above the ground
                game.Local.ManualEntry(lat,lon,up,Vector3.zero);
                game.StopTurn(Quaternion.Euler(pitch,yaw,0));
                air.Seek(11645,up,OceanWorld.Point(lat,lon));
                // The clear sky of the look run holds from the clock it was set at, and that clock hangs on
                // the landing site. Set it again, or one land is seen under a front and the other is not.
                game.weather.DebugPanel.Set(game,WeatherPreset.Live);
                if(!game.weather.DebugPanel.Set(game,WeatherPreset.Clear)) throw new System.InvalidOperationException("Clear weather unavailable");
                var eye=KestrelHelm.Seat+KestrelHelm.Eye;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.identity);
                for(int i=0;i<120;i++) { game.weather.Simulate(game,1f/60); yield return Frames(1); }
                Log($"view {name} ground={OceanWorld.IntactHeight(x,z)} time={air.Seconds} storm={air.Storm:F3} cover={air.Coverage:F3} rain={air.Rain:F3} sight={air.Visibility:F0}");
                yield return Still(name,eye,eye+Vector3.forward,Vector3.up,fov);
            }
''' + src[end:])
    # Keep the weather in its place even if the landing search now prefers another coast.
    landing = Path('Assets/Heliopause/Runtime/LandingSite.cs')
    src = landing.read_text()
    marker = 'var chosen = sessionSeed == First'
    assert src.count(marker) == 1
    landing.write_text(src.replace(marker, """if (sessionSeed == 987735 && OceanWorld.World == 0)
                for (int i = 0; i < 201 * 201; i++)
                {
                    // Outwards in squares, the clearing nearest to today's.
                    int ring = (int)Math.Ceiling((Math.Sqrt(i + 1) - 1) / 2), side = Math.Max(1, 2 * ring), k = i - (2 * ring - 1) * (2 * ring - 1);
                    if (ring == 0) k = 0;
                    int a = k % side, e = k / side;
                    int x = -17768 + 20 * (e == 0 ? a - ring : e == 1 ? ring : e == 2 ? ring - a : -ring);
                    int z = 2716 + 20 * (e == 0 ? -ring : e == 1 ? a - ring : e == 2 ? ring : ring - a);
                    if (!Survey(x, z, OceanWorld.IntactHeight(x, z), out var same, out _)) continue;
                    UnityEngine.Debug.Log($"LOOK landing {x} {z}");
                    return Current = same;
                }
            """ + marker))
    sys.exit()
if mode == 'new':
    subprocess.run(['patch', '-p1', '-i', 'Tools/Relief/land2.patch'], check=True)
    subprocess.run(['clang', '-O3', '-ffast-math', '-mcpu=apple-m1', '-o', 'bake', 'Tools/Relief/bake.c'], check=True)
    land = subprocess.run(['./bake', '54', '2000000', '2'], check=True, capture_output=True).stdout
    Path('Assets/Heliopause/Shore/Resources/Vesper.bytes').write_bytes(gzip.compress(land, 9, mtime=0))
    sys.exit()
assert mode == 'trial'
for path in ['Runtime/Relief.cs', 'Shaders/Relief.hlsl']:
    file = Path('Assets/Heliopause') / path
    src = file.read_text()
    # Tectonic uplift at continental scale. Preserve the starting basin's datum.
    # Anchor the lower ends of tributaries on the baked river network.
    def change(marker, code):
        global src
        assert src.count(marker) == 1, marker
        src = src.replace(marker, code + '\n            ' + marker)
    change('float Hs =', '''float continent = Swell(p, -9, 177u).w + .38f * Swell(p, -7, 178u).w;
            float uplift = 1200 * (continent + .10f) * Ease(85000, 260000, length(n - float3(0, .11057f, .99387f)) * 2000000);''')
    change('s.height = lerp', '''float rock = Ease(-.34f, .34f, Swell(p, -3, 179u).w);
            float flank = Ease(9, 62, h - Drowned) * Ease(5, 200, h - s.floor) * (1 - saturate(2 * s.flow));
            float divide = abs(Swell(q, -2, 180u).w + .32f * Swell(q, -1, 181u).w);
            float spur = 1 - Ease(.015f, .27f, divide);
            h += flank * Keep(px, 4096) * min(h - Drowned, 950.0f) * (lerp(.48f, .91f, rock) * spur - .55f);''')
    src = src.replace('- Drowned;', '- Drowned + uplift;').replace('-Drowned;', '-Drowned + uplift;')
    src = src.replace('s.floor - Drowned)', 's.floor - Drowned + uplift)').replace('s.floor-Drowned)', 's.floor-Drowned + uplift)')
    file.write_text(src)


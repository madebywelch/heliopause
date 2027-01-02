using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    // Robert's shot 154 at its own place and moment, and a flight between the low
    // heaps of Vesper from Swift's helm.
    // HELIOPAUSE_LOOK_TURNS=0,60,120 looks other ways, HELIOPAUSE_SHARED=0 adds the
    // cost of the clouds on the GPU.
    public static partial class LookViews
    {
        // On a shared machine HELIOPAUSE_LOOK_COST=1 still shows a big difference.
        static bool Costed=>Environment.GetEnvironmentVariable("HELIOPAUSE_SHARED")=="0" || Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK_COST")=="1";

        static float[] Turns(string usual) =>
            (Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK_TURNS")??usual).Split(',')
                .Select(s=>float.Parse(s,System.Globalization.CultureInfo.InvariantCulture)).ToArray();

        [LookView("shot-154")]
        static IEnumerator Shot154(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            const double latitude=-.013029549266713143, angle=-.031245787163366595;
            const float clock=77462.59f;
            BinarySystem.Reset(62.5940775629133);
            float ground=Mathf.Max(0,Height(latitude,angle));
            game.Local.ManualEntry(latitude,angle,Mathf.Max(4.087f,ground+2),Vector3.zero);
            game.weather.Airflow.Seek(clock,4,OceanWorld.Point(latitude,angle));
            var level=Quaternion.Inverse(game.Rotation);
            game.eyes.fieldOfView=64;
            bool settled=false;
            foreach(float turn in Turns("0"))
            {
                game.eyes.transform.SetPositionAndRotation(level*(new Vector3(5.6f,0,2.7f)+Vector3.up*3),
                    level*Quaternion.Euler(-13,turn,0));
                for(int i=0;i<(settled ? 40 : 150);i++) { game.weather.Simulate(game,1f/60); yield return Frames(1); }
                settled=true;
                var air=game.weather.Airflow;
                Debug.Log(FormattableString.Invariant($"LOOK shot-154 turn {turn} ground {ground:F1} sun {SolarSystem.Observe(game).Direction} seconds {air.Seconds:F0} cover {air.Coverage:F3} storm {air.Storm:F2} base {air.CloudBase:F0} top {air.CloudTop:F0}"));
                Save($"shot-154-{turn:000}");
                if(Costed) yield return Cost($"shot-154-{turn:000}");
            }
            game.enabled=true;
        }

        // His shots 156 and 157 with the look he had: rings and combs in the high ice.
        [LookView("shot-156")]
        static IEnumerator Shot156(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            const double latitude=-.025103999445682732, angle=.007962000044916671;
            BinarySystem.Reset(62.645148313604295);
            game.Local.ManualEntry(latitude,angle,Mathf.Max(11.5f,Height(latitude,angle)+2),Vector3.zero);
            game.weather.Airflow.Seek(70075.65f,11,OceanWorld.Point(latitude,angle));
            var level=Quaternion.Inverse(game.Rotation);
            game.eyes.fieldOfView=64;
            // As he looked, a little higher so that more of the sky is in it, and straight up.
            var looks=new[]{ Quaternion.Euler(-8,16.8f,0),Quaternion.Euler(-10,217.7f,0),Quaternion.Euler(-60,16.8f,0),Quaternion.Euler(-25,110,0) };
            for(int k=0;k<looks.Length;k++)
            {
                game.eyes.transform.SetPositionAndRotation(level*new Vector3(16.5f,2.5f,2.3f),level*looks[k]);
                for(int i=0;i<(k==0 ? 150 : 60);i++) { game.weather.Simulate(game,1f/60); yield return Frames(1); }
                var air=game.weather.Airflow;
                Debug.Log(FormattableString.Invariant($"LOOK shot-156 {k} storm {air.Storm:F2} cover {air.Coverage:F2} base {air.CloudBase:F0} rain {air.Rain:F2}"));
                Save($"shot-156-{k}");
                if(Costed) yield return Cost($"shot-156-{k}");
            }
            game.enabled=true;
        }

        // One picture of the film. A thousand of them as PNG would be gigabytes.
        static void Film(int number)
        {
            var source=GameViewTarget();
            var copy=RenderTexture.GetTemporary(source.width,source.height,0,RenderTextureFormat.ARGB32);
            var image=new Texture2D(source.width,source.height,TextureFormat.RGB24,false);
            var prior=RenderTexture.active;
            if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(source,copy,new Vector2(1,-1),Vector2.up);
            else Graphics.Blit(source,copy);
            RenderTexture.active=copy;
            image.ReadPixels(new Rect(0,0,source.width,source.height),0,0);
            Directory.CreateDirectory(Path.Combine(Folder,"film"));
            File.WriteAllBytes(Path.Combine(Folder,"film",$"{number:0000}.jpg"),image.EncodeToJPG(93));
            RenderTexture.active=prior;
            RenderTexture.ReleaseTemporary(copy);
            UnityEngine.Object.Destroy(image);
        }

        [LookView("coastal-rolls")]
        static IEnumerator CoastalRolls(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            var air=game.weather.Airflow;
            // Look up from clear air over water along the underside of a wet bank.
            var at=Scout("coastal-rolls",.24f,.52f,65,(a,b,bearing)=>
            {
                var p=Along(a,b,bearing,5200);
                var bank=air.Front(p.latitude,p.angle);
                if(bank.Coverage<.92f || bank.Storm<.5f || air.Front(a,b).Rain>.01f) return false;
                if(!Sees(a,b,bearing,h=>h<0,0,600,1800)) return false;
                return Sees(a,b,bearing,h=>h>0,12500) || Sees(a,b,bearing+1,h=>h>0,6000);
            });
            yield return Sky("coastal-rolls",at,680,5,29,76);
        }

        [LookView("offshore-shower")]
        static IEnumerator OffshoreShower(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            var air=game.weather.Airflow;
            // Sight a natural shower from low over the bay. Prefer a shore
            // behind the rain, with room on either side to see its outline.
            int candidates=0;
            var at=Scout("offshore-shower",.19f,.55f,52,(a,b,bearing)=>
            {
                var target=Along(a,b,bearing,7400);
                var cell=air.Front(target.latitude,target.angle);
                if(cell.Rain<.48f || cell.Storm>.78f || air.Front(a,b).Rain>.01f) return false;
                foreach(float side in new[]{-2300f,2300f})
                {
                    var q=Along(target.latitude,target.angle,bearing+Mathf.PI/2,side);
                    if(air.Front(q.latitude,q.angle).Rain>.04f) return false;
                }
                if(!Sees(a,b,bearing,h=>h<0,0,45,500,1800,3600,5500,7400)) return false;
                return ++candidates>25 || Sees(a,b,bearing,h=>h>30,14000);
            });
            yield return Sky("offshore-shower",at,6,5,10,46,-6);
        }

        [LookView("rain-heads")]
        static IEnumerator RainHeads(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            game.enabled=false;
            Set("InOrbit",false);
            Set("Exterior",false);
            BinarySystem.Reset(0);
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            var air=game.weather.Airflow;
            const float clock=8952, height=1500;
            air.Seek(clock,height,OceanWorld.Point(0,0));
            // Count separate crossings, including a mixed crossing as wet.
            int clouds=0, showers=0, dry=0, wet=0;
            (double lat,double lon,float bearing) white=default, dark=default;
            bool fair=false, storm=false;
            for(int row=0;row<48;row++)
            {
                double lat=(row-24)*4800/OceanWorld.Radius;
                bool inside=false, raining=false;
                for(int x=-120000;x<120000;x+=150)
                {
                    double lon=x/OceanWorld.Radius;
                    var a=air.FrontOn(0,lat,lon,0,height);
                    var ground=air.FrontOn(0,lat,lon);
                    if(a.Rain!=ground.Rain || a.Rain>.05f && a.Heap<.9f)
                        throw new InvalidOperationException($"Rain column mismatch at {row} {x}");
                    if(a.Heap<.5f) { inside=raining=false; continue; }
                    if(!inside) clouds++;
                    inside=true;
                    if(a.Rain>.05f && !raining) { raining=true; showers++; }
                    if(a.Rain==0) dry++;
                    if(a.Rain>.05f) wet++;
                    bool sunny=!fair && a.Rain==0 && a.Storm<.25f && a.Heap>.95f;
                    bool pours=!storm && a.Rain>.55f;
                    if(!sunny && !pours || Height(lat,lon)>height-250) continue;
                    if(pours && WorldClimate.Celsius(0,lat,lon,Height(lat,lon),height,BinarySystem.Time)<4) continue;
                    for(int j=0;j<8;j++)
                    {
                        float bearing=j*Mathf.PI/4;
                        int range=sunny ? 2500 : 10000;
                        bool clear=true;
                        for(int d=range;d>=1500;d-=500)
                        {
                            var q=Along(lat,lon,bearing,-d);
                            var b=air.FrontOn(0,q.latitude,q.angle,0,height);
                            if(b.Heap>.05f || b.Rain>.005f || Height(q.latitude,q.angle)>height-300)
                            { clear=false; break; }
                        }
                        if(!clear) continue;
                        if(sunny) { fair=true; white=(lat,lon,bearing); }
                        else { storm=true; dark=(lat,lon,bearing); }
                        break;
                    }
                }
            }
            Debug.Log($"LOOK rain-heads {showers}/{clouds} wet crossings, {dry} zero rain samples, {wet} raining inside and below");
            if(!fair || !storm || showers*2>=clouds) throw new InvalidOperationException($"Rain targets fair {fair} storm {storm}");
            var eye=game.Hull.Deck.Helm+game.Hull.Deck.Eye;
            game.eyes.fieldOfView=60;
            foreach(var view in new[]{"white","approach","inside"})
            {
                var target=view=="white" ? white : dark;
                var p=Along(target.lat,target.lon,target.bearing,view=="white" ? -2500 : view=="approach" ? -10000 : 0);
                var pose=Quaternion.Euler(0,target.bearing*Mathf.Rad2Deg,0);
                game.Local.ManualEntry(p.latitude,p.angle,height,pose*Vector3.forward*150);
                game.StopTurn(pose);
                air.Seek(clock-3,height,OceanWorld.Point(p.latitude,p.angle));
                for(int i=0;i<180;i++)
                {
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.identity);
                    game.weather.Simulate(game,1f/60);
                    yield return Frames(1);
                }
                Debug.Log($"LOOK rain-heads {view} {p} depth {air.CloudDepth} water {air.Rain}");
                Save("rain-heads-"+view);
            }
            game.enabled=true;
        }

        // Thirty six seconds at 150 m/s and thirty pictures a second.
        // HELIOPAUSE_LOOK_FLIGHT=stills keeps one picture in ninety.
        [LookView("heap-flight")]
        static IEnumerator HeapFlight(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            game.enabled=false;
            Set("InOrbit",false);
            Set("Exterior",false);
            BinarySystem.Reset(0);
            OceanWorld.World=0;
            float[] route=Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK_ROUTE") is { Length:>0 } asked
                ? asked.Split(',').Select(s=>float.Parse(s,System.Globalization.CultureInfo.InvariantCulture)).ToArray()
                : FlightSight.HeapRoute();
            double latitude=route[0]/OceanWorld.Radius, angle=route[1]/OceanWorld.Radius;
            float heading=route[2]*Mathf.Deg2Rad, height=route[3], speed=150;
            bool stills=Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK_FLIGHT")=="stills";
            var air=game.weather.Airflow;
            var eye=game.Hull.Deck.Helm+game.Hull.Deck.Eye;
            const int rate=30, count=36*rate;
            void Pose(float seconds)
            {
                var p=Along(latitude,angle,heading,speed*seconds);
                // A pilot weaves a little and is never quite level.
                float bank=7*Mathf.Sin(seconds*.37f);
                game.Local.ManualEntry(p.latitude,p.angle,height+45*Mathf.Sin(seconds*.21f),Vector3.zero);
                game.StopTurn(Quaternion.Euler(1.5f,heading*Mathf.Rad2Deg,-bank));
                game.weather.Simulate(game,1f/rate);
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.identity);
            }
            Pose(0);
            air.Seek(route[4],height,OceanWorld.Point(latitude,angle));
            game.eyes.fieldOfView=66;
            for(int i=0;i<150;i++) { Pose(0); yield return Frames(1); }
            int inside=0;
            for(int i=0;i<count;i++)
            {
                Pose(i/(float)rate);
                yield return Frames(1);
                if(air.Visibility<2000) inside++;
                if(stills ? i%90==0 : i%180==0) Save($"heap-{i:0000}");
                if(!stills) Film(i);
                if(i%90==0) Debug.Log(FormattableString.Invariant($"LOOK heap-flight {i/rate} s sight {air.Visibility:F0} ground {Height(game.Latitude,game.SurfaceAngle):F0} height {game.Local.Position.y:F0}"));
                if(stills && i%300==150 && Costed) yield return Cost($"heap-{i:0000}");
            }
            Debug.Log($"LOOK heap-flight {inside/(float)rate:F1} s of {count/rate} with less than 2 km of sight");
            game.enabled=true;
        }
    }
}

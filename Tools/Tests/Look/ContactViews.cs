using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // Flies out from the owner's water on many headings and heights and lists
    // every contact, with the height of the hull above everything drawn there.
    public static partial class LookViews
    {
        static float Setting(string name,float or) => float.TryParse(Environment.GetEnvironmentVariable("CONTACTS_"+name),
            System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out float v) ? v : or;
        static float[] Settings(string name,params float[] or) => Environment.GetEnvironmentVariable("CONTACTS_"+name) is { Length:>0 } s ?
            Array.ConvertAll(s.Split(','),x=>float.Parse(x,System.Globalization.CultureInfo.InvariantCulture)) : or;

        static float Highest(double e,double n,float reach)
        {
            float y=0;
            for(int i=-4;i<=4;i++) for(int j=-4;j<=4;j++) y=Mathf.Max(y,OceanWorld.Height(e+i*reach/4,n+j*reach/4));
            return y;
        }

        // From the same water at a mountain 9 km off, with the pilot's own eyes and
        // the real frame loop, to see how long before the blow it is drawn.
        static IEnumerator Outrun()
        {
            deadline+=3000;
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Tap(Key.I);
            yield return Frames(100);
            double peakEast=Setting("PEAK",46892),peakNorth=Setting("PEAKNORTH",52198);
            Time.captureDeltaTime=1/Setting("RATE",30);
            foreach(float speed in Settings("SPEED",300,1000,2700))
            foreach(float height in Settings("HEIGHT",40))
            {
                double east=55680,north=49850;
                float heading=(float)(Math.Atan2(peakEast-east,peakNorth-north)*180/Math.PI);
                var pose=Quaternion.Euler(0,heading,0);
                game.damage.Service();
                if(!game.EngineOn) game.HelmAction("Engine");
                yield return Frames(200);
                game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,height,pose*Vector3.forward*speed);
                game.StopTurn(pose);
                // The old coast's colliders must not wait at the new place.
                game.weather.Simulate(game,1f/60);
                game.SetLimiter(1);
                Set("ThrustCut",false);
                string label=FormattableString.Invariant($"outrun-{speed}-{height}");
                int before=game.Local.Contacts.Count,after=0;
                var marks=new Queue<float>(new float[]{9000,7000,6000,5500,5000,4500,4000,3000,2000,1200,700,400,200});
                if(Setting("BOOST",0)>0) Press(Key.W,Key.LeftShift); else Press(Key.W);
                for(int i=0;i<3000 && after<20;i++)
                {
                    yield return Frames(1);
                    double de=peakEast-game.Latitude*OceanWorld.Radius,dn=peakNorth-game.SurfaceAngle*OceanWorld.Radius;
                    float range=(float)Math.Sqrt(de*de+dn*dn);
                    bool hit=game.Local.Contacts.Count>before;
                    if(hit) after++;
                    if(hit && after is 1 or 5 or 19) Save($"{label}-hit-{after}");
                    if(!hit && marks.Count>0 && range<marks.Peek()) { Save($"{label}-{marks.Dequeue():0000}"); while(marks.Count>0 && range<marks.Peek()) marks.Dequeue(); }
                    if(i%5==0 || hit) Debug.Log(FormattableString.Invariant($"LOOK {label} range {range:F0} at {game.Local.Position.y:F1} m, {game.Local.Velocity.magnitude:F0} m/s, cover {Shader.GetGlobalFloat("_GroundCoverage"):F0}, contacts {game.Local.Contacts.Count-before}, sight {game.weather.Airflow.Conditions.Visibility:F0} m, lost {game.Lost}"));
                    if(Vector3.Dot(new Vector3((float)de,0,(float)dn),pose*Vector3.forward)<-500) break;
                }
                Press();
                if(game.Lost) break;
            }
        }

        static IEnumerator Contacts()
        {
            if(Only=="contacts-outrun") { yield return Outrun(); yield break; }
            deadline+=3000;
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Tap(Key.I);
            yield return Frames(100);
            var flight=(Action<Hands,float>)typeof(Expedition).GetMethod("Flight",Instance).CreateDelegate(typeof(Action<Hands,float>),game);
            var plants=game.weather.GetComponent<FloraField>();
            game.enabled=false;
            float dt=1/Setting("RATE",60);
            var places=new List<(int world,double east,double north)>();
            if(Setting("PLACES",0)==0) places.Add((0,55680,49850));
            // Shallow water beside land, where a low flight crosses the most coast.
            var random=new System.Random(17);
            for(int world=0;world<OceanWorld.WorldCount;world++)
            for(int i=0;i<(int)Setting("PLACES",0);i++)
            {
                OceanWorld.World=world;
                for(int k=0;k<20000;k++)
                {
                    double x=(random.NextDouble()-.5)*2e6,z=(random.NextDouble()-.5)*2e6;
                    if(OceanWorld.Height(x,z) is <-12 or >-2 || Highest(x,z,1200)<3) continue;
                    places.Add((world,x,z));
                    break;
                }
            }
            var found=new Dictionary<string,(int n,float speed,string first)>();
            int flights=0,silent=0,high=0;
            foreach(var (world,east,north) in places)
            foreach(float speed in Settings("SPEED",20,60,150))
            foreach(float height in Settings("HEIGHT",3,6,10,15,18,25,60))
            for(float heading=0;heading<360;heading+=Setting("STEP",30))
            {
                flights++;
                OceanWorld.World=world;
                var pose=Quaternion.Euler(0,heading,0);
                game.damage.Service();
                // A broken frame shuts the engine down for every flight after it.
                if(!game.EngineOn) game.HelmAction("Engine");
                for(int i=0;i<600 && !game.DriveReady;i++) flight(game.Hands,dt);
                game.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,height,pose*Vector3.forward*speed);
                game.StopTurn(pose);
                game.weather.Simulate(game,dt);
                game.SetLimiter(Expedition.LimiterAt(speed));
                Set("ThrustCut",false);
                Press(Key.W);
                int before=game.Local.Contacts.Count;
                float limit=Mathf.Min(Setting("SECONDS",40),Setting("RANGE",3000)/speed);
                for(float t=0;t<limit;t+=dt)
                {
                    var v=game.Local.Velocity;
                    var at=game.Local.Position;
                    flight(game.Hands,dt);
                    game.weather.Simulate(game,dt);
                    plants.Refresh(true);
                    var change=game.Local.Velocity-v;
                    double e=game.Latitude*OceanWorld.Radius,n=game.SurfaceAngle*OceanWorld.Radius;
                    bool named=game.Local.Contacts.Count>before;
                    float allowed=3*(17+.8f*v.magnitude)*dt+1;
                    if(!named && change.magnitude<allowed && Mathf.Abs(game.Local.Position.y-at.y)<Mathf.Abs(v.y)*dt+1) continue;
                    string what=named ? game.Local.Contacts.Latest()[0].What : "NOTHING NAMED";
                    float air=at.y-(game.GearDown?2.2f:1.4f)-Mathf.Max(Highest(e,n,14),game.Local.WaveHeight);
                    if(!named) silent++;
                    // Trees, rocks and freight stations stand above the ground.
                    if(air>1.5f && what is not ("Flora trunk" or "Fractured basalt" or "Freight terminal")) high++;
                    string line=FormattableString.Invariant($"{what} on {OceanWorld.Name(world)} speed {speed} height {height} heading {heading} after {t:F2} s at {e:F1} {n:F1}, hull {air:F2} m above all ground and water, {v:F1} becomes {game.Local.Velocity:F1}, rise {game.Local.Position.y-at.y:F2}, wave {game.Local.WaveHeight:F1}, bed {OceanWorld.Height(e,n):F1}, integrity {game.damage.Integrity:F0}, count {(named?game.Local.Contacts.Latest()[0].Speed:0):F1} m/s, cover {Shader.GetGlobalFloat("_GroundCoverage"):F0}");
                    string key=what+(air>1.5f?" IN THE AIR":"");
                    found[key]=found.TryGetValue(key,out var old) ? (old.n+1,Mathf.Max(old.speed,change.magnitude),old.first) : (1,change.magnitude,line);
                    Debug.Log("LOOK touch "+line);
                    break;
                }
                Press();
                // The list joins blows within a second. Let that pass.
                Time.captureDeltaTime=1.5f;
                yield return Frames(2);
            }
            foreach(var (key,value) in found) Debug.Log(FormattableString.Invariant($"LOOK touched {key} x{value.n}, change up to {value.speed:F1} m/s"));
            Debug.Log($"LOOK contacts {flights} flights, {silent} without a name, {high} in empty air");
            if(silent+high>0) throw new InvalidOperationException("The ship was stopped by nothing that it can see.");
        }
    }
}

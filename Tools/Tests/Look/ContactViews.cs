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
            if(!(OceanWorld.ChartHeight(55680,49850)<-OpenOcean.Draft && OceanWorld.ChartHeight(peakEast,peakNorth)>0))
                throw new InvalidOperationException($"Missing sea or target peak on Vesper {ReliefMap.Revision}");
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

        // How far a ledge or a boulder stands in the hull, from the underside up.
        static float Buried(out Vector3 where)
        {
            float worst=0;
            where=default;
            foreach(var p in LandingSupport.Stations)
                if(Felt(p+Plumb*3,-Plumb,3,out var hit) && 3-hit.distance>worst) (worst,where)=(3-hit.distance,p);
            return worst;
        }

        // A boulder or a ledge that stands clear of the ground, and the ship over it.
        static bool Outcrop(System.Random random,int world,float least,float most,out double east,out double north,out float rise,out float ground)
        {
            OceanWorld.World=world;
            for(int k=0;k<4000;k++)
            {
                double x=Math.Round((random.NextDouble()-.5)*1e6),z=Math.Round((random.NextDouble()-.5)*1e6);
                if(!OceanWorld.TryLand(x,z,out ground,out var up) || ground<12 || up.y<.96f || world==1 && OceanWorld.SandAt(world,x,z).share<.5f) continue;
                game.StopTurn(Quaternion.identity);
                Glide(x,z,ground+14,Vector3.zero,30);
                Physics.SyncTransforms();
                float best=0;
                Vector3 at=default;
                for(int i=-14;i<=14;i++) for(int j=-14;j<=14;j++)
                {
                    var from=new Vector3(i,30,j);
                    if(!Felt(from,Vector3.down,80,out var hit) || hit.collider.name!="Fractured basalt" || !OceanWorld.TryFloor(x+i,z+j,out float floor)) continue;
                    float high=game.Local.Position.y+hit.point.y-floor;
                    if(high>best && high<most) (best,at)=(high,hit.point);
                }
                if(best<least) continue;
                (east,north,rise)=(x+at.x,z+at.z,best);
                return true;
            }
            (east,north,rise,ground)=(0,0,0,0);
            return false;
        }

        static string State()
        {
            var f=game.Local;
            float buried=Buried(out var where);
            var touch=f.Contacts.Count>0 ? f.Contacts.Latest()[0].What : "nothing";
            return FormattableString.Invariant($"active {f.Active} sprung {f.Sprung} tumbling {f.Tumbling} hull {f.HullRest} load {f.StrutLoad:F2} clear {f.Clearance:F2} v {f.Velocity:F2} spin {f.AngularVelocity.magnitude:F2} tilt {Vector3.Angle(Plumb,Vector3.up):F1} buried {buried:F2} at {where:F1} legs {game.damage.LegsIntact} hull {game.damage.Integrity:F0}% last touch {touch}");
        }

        // contacts-rest-WORLD-ROCKS: holds C over a rock below the belly, a foot, the
        // bow and a wing until the ship stands or a minute is over.
        static IEnumerator Settling()
        {
            deadline+=6000;
            var words=Only.Split('-');
            int world=int.Parse(words[2]), rocks=int.Parse(words[3]);
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Tap(Key.I);
            yield return Frames(100);
            var random=new System.Random(4242+world);
            var stations=new (string name,Vector3 at)[]{("belly",new(0,0,0)),("foot",LandingGear.Feet[1]),("bow",new(0,0,10.5f)),("wing",new(4.6f,0,-9.5f)),("flank",new(3.2f,0,3))};
            int stuck=0,all=0;
            for(int n=0;n<rocks;n++)
            {
                bool found=Outcrop(random,world,n%2==0?1.1f:.35f,n%2==0?4:1.1f,out double x,out double z,out float rise,out float ground);
                if(!found) { Debug.Log("LOOK rest no rock"); yield break; }
                foreach(var (name,at) in stations)
                {
                    if(words.Length>6 && (words[5]!=n.ToString() || words[6]!=name)) continue;
                    game.damage.Service();
                    Press();
                    if(!game.EngineOn) game.HelmAction("Engine");
                    Set(game,"GearDown",true);
                    game.StopTurn(Quaternion.identity);
                    OceanWorld.TryLand(x-at.x,z-at.z,out float deck,out _);
                    Glide(x-at.x,z-at.z,Mathf.Max(deck,ground)+rise+4,Vector3.zero,2);
                    yield return Frames(60);
                    Set(game,"ThrustCut",false);
                    game.StopTurn(Quaternion.identity);
                    Glide(x-at.x,z-at.z,Mathf.Max(deck,ground)+rise+4,Vector3.zero,2);
                    Press(Key.C);
                    float still=0,time=0,first=-1;
                    var mark=game.Local.Position;
                    var face=game.Rotation;
                    int before=game.Local.Contacts.Count;
                    for(;time<60 && game.Local.Active && !game.Lost;time+=1f/30)
                    {
                        yield return Frames(1);
                        if((game.Local.Position-mark).magnitude>.05f || Quaternion.Angle(face,game.Rotation)>.5f) { still=0; mark=game.Local.Position; face=game.Rotation; }
                        else still+=1f/30;
                        if(first<0 && game.Local.Contacts.Count>before) first=time;
                        if(still>10) break;
                    }
                    string end=game.Lost?"LOST":!game.Local.Active?"STANDS":still>10?"HOVERS":"MOVES";
                    all++;
                    if(end is "HOVERS" or "MOVES" or "LOST") stuck++;
                    string state=State();
                    // What it rests on must still hold a second later, without the key.
                    Press();
                    var rested=game.Local.Position;
                    float jump=0,late=0;
                    for(int i=0;i<300;i++)
                    {
                        var (was,held)=(game.Local.Position,game.Rotation);
                        yield return Frames(1);
                        float moved=(game.Local.Position-was).magnitude+Quaternion.Angle(held,game.Rotation)*.2f;
                        jump=Mathf.Max(jump,moved);
                        if(i>=240) late=Mathf.Max(late,moved);
                        if(i>=288 && late>.04f) Debug.Log(FormattableString.Invariant($"LOOK restless {game.Local.Position.y:F3} m {game.Attitude:F2} bank {game.Bank:F2}, {State()}"));
                    }
                    end+=FormattableString.Invariant($" (step {jump:F3}, late {late:F4})");
                    var lying=game.Local.Position;
                    float inside=Buried(out _), on=(lying-rested).magnitude, lean=Vector3.Angle(Plumb,Vector3.up);
                    if(words.Length>4) yield return Still($"rest-{world}-{n}-{name}",Quaternion.Inverse(game.Rotation)*new Vector3(17,3,15),new Vector3(0,-.6f,0),52);
                    Press(Key.Space);
                    for(int i=0;i<300;i++)
                    {
                        yield return Frames(1);
                        if(i%30==29 && game.Local.Position.y-lying.y<2) Debug.Log(FormattableString.Invariant($"LOOK held down after {i} at {game.Local.Position:F3} {game.Rotation.eulerAngles:F1}, lifting {game.Local.Lifting}, {State()}"));
                    }
                    Press();
                    if(game.Local.Position.y-lying.y<2) yield return Still($"held-{world}-{n}-{name}",Quaternion.Inverse(game.Rotation)*new Vector3(-17,3,15),new Vector3(0,-.6f,0),52);
                    Debug.Log(FormattableString.Invariant($"LOOK rest world {world} rock {n} rise {rise:F2} under {name}: {end} after {time:F1} s, {state}; then {on:F2} m on, buried {inside:F2}, tilt {lean:F0}, SPACE takes it up {game.Local.Position.y-lying.y:F1} m"));
                }
            }
            Debug.Log($"LOOK rest world {world}: {stuck} of {all} never came down");
            // What reading the ground costs in one frame of a low flight over rocks.
            Glide(game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius,OceanWorld.TryLand(game.Latitude*OceanWorld.Radius,game.SurfaceAngle*OceanWorld.Radius,out float low,out _)?low+1.5f:2,Vector3.zero,2);
            Physics.SyncTransforms();
            var sweep=new HullSweep();
            for(int pass=0;pass<3;pass++)
            {
                var up=Vector3.up;
                var clock=System.Diagnostics.Stopwatch.StartNew();
                for(int i=0;i<200;i++) sweep.FitLandingPlane(game,game.Rotation,low,ref up,false);
                Debug.Log(FormattableString.Invariant($"LOOK rest cost {clock.Elapsed.TotalMilliseconds/200:F3} ms for one look at the ground"));
            }
        }

        // contacts-turn-WORLD-PLACES: turns and rolls low over rocks and against banks.
        static IEnumerator Turning()
        {
            deadline+=6000;
            var words=Only.Split('-');
            int world=int.Parse(words[2]), places=int.Parse(words[3]);
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Tap(Key.I);
            yield return Frames(100);
            var random=new System.Random(977+world);
            float worst=0;
            for(int n=0;n<places;n++)
            {
                if(!Outcrop(random,world,1.4f,5,out double x,out double z,out float rise,out float ground)) { Debug.Log("LOOK turn no rock"); yield break; }
                // Beside the wing that comes round, and below the one that goes down.
                foreach(var (name,at,key) in new[]{("yaw",new Vector3(7.5f,0,-7),Key.LeftArrow),("yaw back",new Vector3(-7.5f,0,-7),Key.RightArrow),("roll",new Vector3(5,0,-9),Key.E),("nose",new Vector3(0,0,11),Key.DownArrow)})
                {
                    game.damage.Service();
                    Press();
                    if(!game.EngineOn) game.HelmAction("Engine");
                    OceanWorld.TryLand(x-at.x,z-at.z,out float deck,out _);
                    float height=name.StartsWith("yaw") ? deck+.9f : ground+rise+3;
                    game.StopTurn(Quaternion.identity);
                    Glide(x-at.x,z-at.z,height,Vector3.zero,2);
                    yield return Frames(60);
                    Set(game,"ThrustCut",false);
                    game.StopTurn(Quaternion.identity);
                    Glide(x-at.x,z-at.z,height,Vector3.zero,2);
                    float deepest=Buried(out _),start=deepest,turned=0;
                    int shook=0,when=-1;
                    var pose=game.Rotation;
                    float before=0;
                    Vector3 part=default;
                    Press(key);
                    for(int i=0;i<150;i++)
                    {
                        yield return Frames(1);
                        float step=Quaternion.Angle(pose,game.Rotation);
                        turned+=step;
                        if(step>.3f && before<.02f && i>5) shook++;
                        before=step;
                        pose=game.Rotation;
                        float b=Buried(out var p);
                        if(b>deepest) (deepest,part,when)=(b,p,i);
                    }
                    Press();
                    worst=Mathf.Max(worst,deepest-start);
                    Debug.Log(FormattableString.Invariant($"LOOK turn world {world} rock {n} rise {rise:F2} {name}: at most {deepest:F2} m inside at {part:F1} in frame {when}, {start:F2} at the start, turned {turned:F0} deg, {shook} starts and stops; {State()}"));
                    if(words.Length>4) yield return Still($"turn-{world}-{n}-{name.Replace(' ','-')}",Quaternion.Inverse(game.Rotation)*new Vector3(17,5,-20),new Vector3(0,0,-5),52);
                }
            }
            Debug.Log(FormattableString.Invariant($"LOOK turn world {world}: at most {worst:F2} m"));
        }

        // Two generated Ochre outcrops, site seed 1. At the first face a 40 m/s
        // approach lost almost all travel in one tick. The second is head-on.
        static IEnumerator BoulderPass()
        {
            bool dray=game.Hull==ShipType.Dray;
            if(!dray && game.Hull!=ShipType.Swift) throw new InvalidOperationException("Use Swift or Dray for contacts-boulder");
            game.enabled=false;
            Set("InOrbit",false);
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            Set("GearDown",false);
            Set("EngineOn",false);
            Set("EngineSpool",0f);
            Set("ThrustCut",true);
            Set("Holding",false);
            OceanWorld.World=1;
            game.StopTurn(Quaternion.identity);
            Glide(-58702,20074.9,216,Vector3.zero,40);
            yield return Frames(96);
            Expect(!Legs.Moving,"gear stowed before boulder approach");
            var pieces=HullSweep.Hull.ToArray().Concat(HullSweep.Fairings.ToArray()).ToArray();
            float bow=pieces.Max(b=>b.max.z);
            var probe=new GameObject("Boulder clearance").AddComponent<BoxCollider>();
            probe.enabled=false;
            float Depth(Vector3 offset,Quaternion pose)
            {
                float worst=0;
                foreach(var rock in Physics.OverlapSphere(Vector3.zero,32))
                {
                    if(rock.name!="Fractured basalt") continue;
                    foreach(var b in pieces)
                    {
                        probe.size=b.size;
                        if(HullSweep.Inside(probe,offset+pose*b.center,pose,rock,out _,out float depth))
                            worst=Mathf.Max(worst,depth);
                    }
                }
                return worst;
            }

            void Pass(string name,double east,double north,float height,float low,float high)
            {
                game.damage.Service();
                game.StopTurn(Quaternion.identity);
                const float dt=1f/30;
                double start=north-bow-.55;
                Glide(east,start,height,new Vector3(0,-3.1f,40),20);
                Physics.SyncTransforms();
                var local=game.Local;
                float depth=Depth(default,Quaternion.identity);
                bool hit=false;
                for(int frame=0;frame<20;frame++)
                {
                    var prior=game.Rotation;
                    double x=local.Latitude*OceanWorld.Radius,z=local.Longitude*OceanWorld.Radius;
                    float y=local.Position.y;
                    if(local.Rotating) game.StopTurn(local.ContactTurn(dt)*prior);
                    local.Tick(game,Vector3.zero,dt,prior);
                    // The environment still holds its pre-step pose until Simulate.
                    var travel=new Vector3((float)(local.Latitude*OceanWorld.Radius-x),local.Position.y-y,(float)(local.Longitude*OceanWorld.Radius-z));
                    var inverse=Quaternion.Inverse(prior);
                    depth=Mathf.Max(depth,Depth(inverse*travel,inverse*game.Rotation));
                    if(!hit && local.ImpactCount>0)
                    {
                        hit=true;
                        float forward=local.Velocity.z,spin=local.AngularVelocity.magnitude;
                        Debug.Log($"LOOK boulder {name} {game.Hull} frame {frame} closing {local.ContactSpeed:F2} forward {forward:F2} spin {spin:F3} hull {game.damage.Integrity:F2}");
                        Expect(local.Contacts.Latest().FirstOrDefault().What=="Fractured basalt" && game.damage.Integrity<85,name+" leaves a real dent");
                        Expect(forward>low && forward<high && spin>.1f && spin<=1.4f,name+" keeps the right slide and turn");
                    }
                    game.weather.Simulate(game,dt);
                    Physics.SyncTransforms();
                }
                double distance=local.Longitude*OceanWorld.Radius-start;
                Debug.Log($"LOOK boulder {name} advance {distance:F2} m overlap {depth*1000:F3} mm");
                Expect(hit && depth<.001f && distance>low*.4f,name+" keeps moving clear of the rock");
            }
            try
            {
                Pass("incline",-58702,20074.9,195.28f,12,24);
                Pass("glance",-58704.75,20074.9,195.38f,20,35);
                Pass("direct",dray?-58753:-58755.2,20065.8,dray?194.05f:194.2f,0,10);
                Expect(ImpactField.Count>0,"a direct strike at the base still marks the soil");
            }
            finally { UnityEngine.Object.Destroy(probe.gameObject); }
        }

        static IEnumerator Contacts()
        {
            if(Only=="contacts-boulder") { yield return BoulderPass(); yield break; }
            if(Only=="contacts-outrun") { yield return Outrun(); yield break; }
            if(Only.StartsWith("contacts-rest",StringComparison.Ordinal)) { yield return Settling(); yield break; }
            if(Only.StartsWith("contacts-turn",StringComparison.Ordinal)) { yield return Turning(); yield break; }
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
                    if(air>1.5f && what is not ("Flora trunk" or "Fractured basalt")) high++;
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

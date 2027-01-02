#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    // The moon from the ground of its planet, from orbit and underfoot.
    // Copied beside the runtime by render.sh. HELIOPAUSE_LOOK_VIEWS=cinder
    // takes every view, or name the ones wanted.
    public static class MoonViews
    {
        public delegate IEnumerator Shooter(string label,Vector3 eye,Vector3 target,float fov);
        const int Moon=OceanWorld.PlanetCount;
        static Expedition game;
        static Func<string,bool> asked;
        static Shooter shoot;
        static Func<int,IEnumerator> frames;

        static void Set(string name,object value) => typeof(Expedition).GetProperty(name).SetValue(game,value);
        static Vector3 V(double3 v) => new((float)v.x,(float)v.y,(float)v.z);
        static bool Wanted(string label) => asked(label);

        public static IEnumerator Run(Expedition expedition,Func<string,bool> wanted,Shooter shot,Func<int,IEnumerator> step)
        {
            game=expedition;
            asked=wanted;
            shoot=(label,eye,target,fov)=>shot(label,eye,target,fov);
            frames=step;
            game.gameObject.AddComponent<Keeper>();
            yield return Home();
            yield return Space();
            yield return Ground();
            yield return Descent();
            if(Wanted("cinder-flight")) yield return Voyage();
            if(Wanted("cinder-prints") || Wanted("cinder-ride") || Wanted("cinder-liftoff")) yield return Excursion();
            if(Wanted("cinder-home") || Wanted("cinder-map") || Wanted("cinder-chart") || Wanted("cinder-freight"))
            {
                const BindingFlags hidden=BindingFlags.Instance|BindingFlags.NonPublic;
                OceanWorld.World=0;
                game.Local.Park(LandingSite.Find(1));
                game.enabled=true;
                var hud=game.GetComponent<Instruments>();
                hud.enabled=true;
                var map=game.Map;
                game.GetType().GetMethod("SetStation",hidden).Invoke(game,new object[]{Expedition.Station.Helm});
                map.GetType().GetMethod("Show",hidden).Invoke(map,new object[]{game});
                map.GetType().GetMethod("Select",hidden).Invoke(map,new object[]{game,Moon});
                yield return frames(30);
                Debug.Log($"LOOK cinder-map open {map.Open}");
                yield return shoot("cinder-map",Vector3.up*60,Vector3.up*90,60);
                var plot=(StarPlot)map.GetType().GetField("plot",hidden).GetValue(map);
                plot.Focus(Moon,.2,Noon()-.7);
                yield return shoot("cinder-chart",Vector3.up*60,Vector3.up*90,60);
                plot.Focus(-1);
                map.GetType().GetProperty("FreightOpen").SetValue(map,true);
                map.GetType().GetMethod("Select",hidden).Invoke(map,new object[]{game,0});
                yield return shoot("cinder-freight",Vector3.up*60,Vector3.up*90,60);
                map.Close();
                hud.enabled=false;
                // Vesper must look as it did before the visit.
                game.enabled=true;
                yield return frames(60);
                yield return shoot("cinder-home",new Vector3(15.1f,7.65f,27.6f),new Vector3(-9,4.6f,-10),50);
            }
        }

        static IEnumerator Shot(string label,Vector3 eye,Vector3 direction,float fov)
        {
            var inverse=Quaternion.Inverse(game.Rotation);
            yield return shoot(label,inverse*eye,inverse*(eye+direction.normalized*50),fov);
        }

        // Tangent directions at the ship, in east, up and north.
        static Vector3 Toward(int world)
        {
            double t=BinarySystem.Time;
            var up=Orbit.Radial(game.Latitude,game.SurfaceAngle);
            var origin=game.InOrbit?game.Path.BarycentricPosition:
                BinarySystem.Centre(OceanWorld.World,t)+up*(OceanWorld.Radius+game.Altitude);
            var d=math.normalize(BinarySystem.Centre(world,t)-origin);
            var north=new double3(0,-Math.Sin(game.SurfaceAngle),Math.Cos(game.SurfaceAngle));
            return V(new double3(math.dot(d,math.cross(up,north)),math.dot(d,up),math.dot(d,north)));
        }

        static double Find(Func<double,bool> match,double step=60,double limit=3e6)
        {
            for(double t=0;t<limit;t+=step) if(match(t)) return t;
            Debug.Log("LOOK cinder no matching time");
            return 0;
        }

        // The shot stops the game, and rocks last one frame unless drawn again.
        sealed class Keeper : MonoBehaviour
        {
            void LateUpdate() { if(game && !game.enabled && game.InOrbit) game.Debris.Draw(game); }
        }

        static IEnumerator Home()
        {
            const double lat=0,lon=0;
            var up=new double3(0,1,0);
            float Height(double t)
            {
                var d=BinarySystem.Separation(0,Moon,t)-up*OceanWorld.RadiusOf(0);
                return (float)math.dot(math.normalize(d),up);
            }
            float Sun(double t) => SolarSystem.Surface(0,lat,lon,10,t).Direction.y;
            foreach(var (label,time,fov) in new (string,Func<double>,float)[]{
                ("cinder-rise",()=>360,40),
                ("cinder-day",()=>Find(t=>Height(t)>.6f && Sun(t)>.35f),46),
                ("cinder-evening",()=>Find(t=>Height(t) is >.22f and <.4f && Sun(t) is >-.02f and <.05f),46),
                ("cinder-night",()=>Find(t=>Height(t) is >.3f and <.5f && Sun(t)<-.2f && SatellitePhase(t)>.85f && SolarSystem.AtWorld(Moon,t).Visibility>.99f),50),
                ("cinder-shadow",()=>Find(t=>Height(t) is >.2f and <.6f && Sun(t)<-.2f && SolarSystem.AtWorld(Moon,t).Visibility<.01f),44)})
            {
                if(!Wanted(label)) continue;
                double t=time();
                BinarySystem.Reset(t);
                yield return frames(30);
                var d=Toward(Moon);
                Debug.Log(FormattableString.Invariant($"LOOK {label} epoch {t:F0} s moon at {d:F2} sun {game.Sun.Direction:F2} visible {game.Sun.Visibility:F2}"));
                yield return Shot(label,new Vector3(-9,7,-6),d+Vector3.down*Mathf.Min(.16f,d.y*.5f),fov);
            }
            BinarySystem.Reset();
            yield return frames(20);
            if(Wanted("cinder-eclipse"))
            {
                // Stand where the shadow of the moon falls, above the clouds.
                double3 spot=default;
                double t=Find(t=>
                {
                    var d=BinarySystem.Separation(0,Moon,t);
                    var sun=math.normalize(SolarSystem.Centre(t)-BinarySystem.Centre(0,t));
                    double along=math.dot(d,sun),miss=math.lengthsq(d)-along*along,r=OceanWorld.RadiusOf(0);
                    if(along<0 || miss>r*r*.5) return false;
                    spot=math.normalize(d-sun*(along-Math.Sqrt(r*r-miss)));
                    return true;
                });
                BinarySystem.Reset(t);
                game.Local.ManualEntry(Math.Asin(spot.x),Math.Atan2(spot.z,spot.y),9000,Vector3.zero);
                game.StopTurn(Quaternion.identity);
                game.enabled=false;
                for(int i=0;i<60;i++) { game.weather.Simulate(game,1f/60); yield return frames(1); }
                var d=Toward(Moon);
                Debug.Log(FormattableString.Invariant($"LOOK cinder-eclipse epoch {t:F0} s moon {d:F2} visible {SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,9000,t).Visibility:F3}"));
                yield return Shot("cinder-eclipse",new Vector3(0,14,0),d+new Vector3(0,-.18f,0),62);
                BinarySystem.Reset();
                game.enabled=true;
                game.Local.Park(LandingSite.Find(1));
                game.StopTurn(LandingSite.Current.Pose);
                yield return frames(60);
            }
            // The first picture of a new game, from the title camera.
            yield return shoot("cinder-title",new Vector3(15.1f,7.65f,27.6f),new Vector3(-9,4.6f,-10),50);
        }

        static double SatellitePhase(double t)
        {
            var sun=math.normalize(SolarSystem.Centre(t)-BinarySystem.Centre(Moon,t));
            return .5-.5*math.dot(math.normalize(BinarySystem.Separation(0,Moon,t)),sun);
        }

        static double Noon()
        {
            var sun=SolarSystem.Centre(BinarySystem.Time)-BinarySystem.Centre(Moon,BinarySystem.Time);
            return math.atan2(sun.z,sun.y);
        }

        static void Fly(double angle,double latitude,double altitude)
        {
            var local=new ProximityFlight();
            OceanWorld.World=Moon;
            local.ManualEntry(latitude,angle,altitude,Vector3.back*(float)Math.Sqrt(BinarySystem.Mu(Moon)/(OceanWorld.Radius+altitude)));
            Set("Path",local.Exit());
            Set("InOrbit",true);
            game.Route.SetFrame(game.Path);
            game.StopTurn(Quaternion.identity);
        }

        static IEnumerator Space()
        {
            foreach(var (label,offset,altitude,look,fov) in new[]{
                ("cinder-far",.9,2100e3,Vector3.down,24f),
                ("cinder-orbit",.75,45e3,new Vector3(.15f,-.42f,1),64f),
                ("cinder-overhead",.75,45e3,new Vector3(.05f,1,-.6f),50f),
                ("cinder-terminator",-1.35,45e3,new Vector3(-.2f,-.5f,-1),64f),
                ("cinder-belt",.6,60.2e3,new Vector3(.1f,-.06f,-1),64f)})
            {
                if(!Wanted(label)) continue;
                // The rubble has a plane of its own.
                var stream=math.cross(Orbit.Radial(0,Noon()+offset+Math.PI*.5),BinarySystem.Pole);
                if(label=="cinder-belt") Fly(math.atan2(stream.z,stream.y),math.asin(stream.x/math.length(stream)),altitude);
                else Fly(Noon()+offset,0,altitude);
                yield return frames(40);
                Debug.Log($"LOOK {label} shows {game.Debris.VisibleCount} rocks, nearest {game.Debris.Nearest.magnitude:F0} m");
                bool far=altitude>1e6;
                yield return Shot(label,new Vector3(0,9,0)+(far?Toward(Moon)*14:Vector3.zero),far?Toward(Moon):look,fov);
            }
            if(Wanted("cinder-giant") || Wanted("cinder-giant-near"))
            {
                // The great rock nearest to mid morning.
                const BindingFlags hidden=BindingFlags.Static|BindingFlags.NonPublic;
                var belt=((Array)typeof(DebrisField).GetField("Belts",hidden).GetValue(null)).GetValue(1);
                var find=typeof(DebrisField).GetMethod("Giant",hidden);
                T Read<T>(object rock,string name) => (T)rock.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(rock);
                object best=null;
                double score=double.NegativeInfinity;
                for(int slot=0;slot<210;slot++)
                {
                    var rock=find.Invoke(null,new[]{belt,slot,(object)BinarySystem.Time});
                    var at=Read<double3>(rock,"position");
                    double value=Read<float>(rock,"radius")-90*Math.Abs(Math.IEEERemainder(math.atan2(at.z,at.y)-Noon()-.5,2*Math.PI));
                    if(value>score) (best,score)=(rock,value);
                }
                var place=Read<double3>(best,"position");
                float size=Read<float>(best,"radius");
                foreach(var (label,gap) in new[]{("cinder-giant",2.2f),("cinder-giant-near",.35f)})
                {
                    if(!Wanted(label)) continue;
                    Fly(math.atan2(place.z,place.y),math.asin(place.x/math.length(place)),60e3);
                    var sun=game.Sun.Direction;
                    var from=(sun+new Vector3(.8f,.3f,0)).normalized;
                    game.Path.Separate(game.Path.Local(place-game.Path.RelativePosition)+from*(size*(1+gap)));
                    yield return frames(6);
                    var d=game.Path.Local(place-game.Path.RelativePosition).normalized;
                    Debug.Log($"LOOK {label} radius {size:F0} m, {game.Debris.VisibleCount} rocks");
                    yield return Shot(label,d*16+Vector3.up*3,d+(gap<1?new Vector3(.2f,.45f,0):Vector3.zero),gap<1?72:52);
                }
            }
            if(Wanted("cinder-planet"))
            {
                Fly(Find(a=>{ Fly(a,0,45e3); return Toward(0).y is >.12f and <.3f; },.02,7),0,45e3);
                yield return frames(30);
                var d=Toward(0);
                Debug.Log($"LOOK cinder-planet toward {d:F2}");
                yield return Shot("cinder-planet",new Vector3(0,9,0),d,50);
            }
            Set("InOrbit",false);
        }

        // The first level clearing within reach of a longitude.
        internal static bool Clearing(double angle,out LandingSite site)
        {
            double radius=OceanWorld.RadiusOf(Moon);
            for(int i=0;i<60000;i++)
            {
                double range=40+i*(1+.004*i),turn=i*2.39996323;
                int x=(int)Math.Round(Math.Cos(turn)*range/4)*4,z=(int)Math.Round((angle*radius+Math.Sin(turn)*range)/4)*4;
                if(LandingSite.Survey(Moon,x,z,OceanWorld.IntactHeight(Moon,x,z,0),out site,out _)) return true;
            }
            site=default;
            return false;
        }

        static void Press(params Key[] keys)
        {
            InputSystem.QueueStateEvent(Keyboard.current,new KeyboardState(keys));
            InputSystem.Update();
        }

        static IEnumerator Held(int count,params Key[] keys)
        {
            Press(keys);
            yield return frames(count);
            Press();
        }

        // Walk, jump, ride and fly with the real controls, thirty frames a second.
        static IEnumerator Excursion()
        {
            const BindingFlags hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
            OceanWorld.World=Moon;
            if(!Clearing(Noon()+.95,out var site)) throw new InvalidOperationException("No clearing on the moon");
            game.enabled=true;
            // The flight leaves the pilot seated with the engine running.
            if(game.EngineOn) game.IsolateDrive();
            typeof(Expedition).GetMethod("SetStation",hidden).Invoke(game,new object[]{Expedition.Station.Walking});
            game.Local.Park(site);
            game.StopTurn(site.Pose);
            yield return frames(60);
            var body=game.transform;
            var motor=game.GetComponent<CharacterController>();
            Vector3 Ground(Vector3 at)
            {
                Physics.SyncTransforms();
                foreach(var hit in Physics.RaycastAll(at+Vector3.up*40,Vector3.down,90,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    if(GroundBed.Terrain(hit.collider)) return hit.point;
                throw new InvalidOperationException("No ground");
            }
            var sun=game.Sun.Direction;
            float yaw=Mathf.Atan2(sun.x,sun.z)*Mathf.Rad2Deg+80;
            void Place(Vector3 at)
            {
                motor.enabled=false;
                body.position=Ground(at)+Vector3.up*.05f;
                motor.enabled=true;
                typeof(Expedition).GetField("yaw",hidden).SetValue(game,yaw);
                typeof(Expedition).GetField("pitch",hidden).SetValue(game,6f);
            }
            Place(new Vector3(16,0,4));
            yield return frames(20);
            var from=body.position;
            yield return Held(90,Key.W);
            float walked=(body.position-from).magnitude;
            from=body.position;
            yield return Held(60,Key.W,Key.LeftShift);
            float ran=(body.position-from).magnitude;
            yield return frames(15);
            float ground=body.position.y,peak=0;
            Press(Key.Space);
            yield return frames(1);
            Press();
            int air=0;
            for(;air<400;air++)
            {
                yield return frames(1);
                peak=Mathf.Max(peak,body.position.y-ground);
                if(air>5 && game.Feet.Grounded) break;
            }
            Debug.Log(FormattableString.Invariant($"LOOK cinder walk {walked/3:F2} m/s, run {ran/2:F2} m/s, jump {peak:F2} m for {air/30f:F1} s, prints {game.GetComponent<Footprints>()?.Count}"));
            var away=(from-body.position).normalized;
            yield return shoot("cinder-prints",body.position+away*1.1f+Vector3.up*1.45f,body.position+away*3.3f,58);
            game.enabled=true;
            if(game.Trike is { } trike)
            {
                Place(new Vector3(14,0,-6));
                yield return frames(5);
                var heading=Quaternion.Euler(0,yaw,0);
                trike.Root.SetPositionAndRotation(Ground(new Vector3(18,0,-8)),heading);
                typeof(CargoTrike).GetProperty("Riding").SetValue(trike,true);
                typeof(Expedition).GetProperty("Seat").SetValue(game,Expedition.Station.Riding);
                yield return frames(5);
                trike.TogglePower();
                from=trike.Root.position;
                int stuck=0;
                float top=0;
                Press(Key.W);
                for(int i=0;i<240;i++)
                {
                    yield return frames(1);
                    top=Mathf.Max(top,Mathf.Abs(trike.Speed));
                    if((bool)typeof(CargoTrike).GetField("blocked",hidden).GetValue(trike)) stuck++;
                }
                var root=trike.Root;
                Debug.Log(FormattableString.Invariant($"LOOK cinder ride {(root.position-from).magnitude:F1} m in 8 s, top {top:F1} m/s, blocked {stuck} frames, {game.weather.exhaust.Regolith.Count} grains"));
                yield return shoot("cinder-ride",root.position-root.forward*4.2f+root.right*3.4f+Vector3.up*1.5f,root.position-root.forward*.6f+Vector3.up*.5f,58);
                game.enabled=true;
                from=root.position;
                yield return Held(90,Key.Space);
                Debug.Log(FormattableString.Invariant($"LOOK cinder ride stops in {(root.position-from).magnitude:F1} m"));
                typeof(CargoTrike).GetProperty("Riding").SetValue(trike,false);
                typeof(Expedition).GetProperty("Seat").SetValue(game,Expedition.Station.Walking);
                root.SetPositionAndRotation(new Vector3(0,0,-13.5f),Quaternion.Euler(0,180,0));
            }
            if(!Wanted("cinder-liftoff")) yield break;
            typeof(Expedition).GetMethod("SetStation",hidden).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return frames(5);
            game.HelmAction("Engine");
            yield return frames(90);
            Press(Key.Space);
            int wait=0;
            for(;wait<150 && game.Local.Clearance<2.2f;wait++) yield return frames(1);
            Debug.Log(FormattableString.Invariant($"LOOK cinder liftoff after {wait/30f:F1} s, {game.weather.exhaust.Regolith.Count} grains in flight"));
            Press();
            yield return shoot("cinder-liftoff",new Vector3(17,1.4f,15),new Vector3(0,.4f,-1),58);
            game.enabled=true;
            yield return Held(150,Key.Space);
            float height=game.Local.Clearance,climb=game.Local.Velocity.y;
            Press(Key.C);
            int down=0;
            for(;down<1800 && game.Hovering;down++) yield return frames(1);
            Press();
            Debug.Log(FormattableString.Invariant($"LOOK cinder hop {height:F0} m at {climb:F1} m/s, down in {down/30f:F0} s, touchdown {game.Local.ContactSpeed:F2} m/s, legs {game.damage.LegsIntact}, hull {game.damage.Integrity:F0}%"));
        }

        // Sun down, planet up.
        static double Dark()
        {
            double noon=Noon(),best=2.4,most=-2;
            var planet=math.normalize(BinarySystem.Separation(Moon,0,BinarySystem.Time));
            var sun=math.normalize(SolarSystem.Centre(BinarySystem.Time)-BinarySystem.Centre(Moon,BinarySystem.Time));
            for(double a=-Math.PI;a<Math.PI;a+=.02)
            {
                var up=Orbit.Radial(0,noon+a);
                if(math.dot(up,sun)>-.12 || math.dot(up,planet)<=most || math.dot(up,planet)>.45) continue;
                most=math.dot(up,planet);
                best=a;
            }
            return best;
        }

        static IEnumerator Ground()
        {
            OceanWorld.World=Moon;
            foreach(var (label,offset,height,look,fov) in new[]{
                ("cinder-10km",.62,10e3,new Vector3(.2f,-.42f,1),64f),
                ("cinder-1km",.62,1.5e3,new Vector3(.2f,-.30f,1),64f)})
            {
                if(!Wanted(label)) continue;
                game.Local.ManualEntry(0,Noon()+offset,height,Vector3.zero);
                game.StopTurn(Quaternion.identity);
                game.enabled=false;
                for(int i=0;i<30;i++) { game.weather.Simulate(game,1f/60); yield return frames(1); }
                yield return Shot(label,new Vector3(0,9,0),look,fov);
                game.enabled=false;
            }
            if(Wanted("cinder-crater"))
            {
                // On the lip of a young crater with the sun low.
                double radius=OceanWorld.RadiusOf(Moon),north=(Noon()+1.0)*radius;
                uint seed=OceanWorld.Seed(Moon);
                double x=0,z=north;
                float most=0;
                for(int i=0;i<40000;i++)
                {
                    double r=20+i*1.3,a=i*2.39996323,e=Math.Cos(a)*r,n=north+Math.Sin(a)*r;
                    float rubble=OceanWorld.Rubble(OceanWorld.PointOn(Moon,e/radius,n/radius),seed);
                    if(rubble>most) (most,x,z)=(rubble,e,n);
                    if(most>.97f) break;
                }
                float ground=OceanWorld.Height(x,z);
                game.Local.ManualEntry(x/radius,z/radius,ground+30,Vector3.zero);
                game.StopTurn(Quaternion.identity);
                game.enabled=false;
                for(int i=0;i<90;i++) { game.weather.Simulate(game,1f/60); yield return frames(1); }
                // Downhill is into the bowl.
                var fall=new Vector3(OceanWorld.Height(x-24,z)-OceanWorld.Height(x+24,z),0,OceanWorld.Height(x,z-24)-OceanWorld.Height(x,z+24)).normalized;
                Debug.Log($"LOOK cinder-crater rubble {most:F2} at {x:F0},{z:F0} height {ground:F0} fall {fall:F2} sun {game.Sun.Direction:F2}");
                yield return Shot("cinder-crater",new Vector3(0,-30+2.4f,0)-fall*9,fall+Vector3.down*.28f+Vector3.Cross(Vector3.up,fall)*.35f,68);
                game.enabled=true;
            }
            foreach(var (label,offset) in new[]{("noon",-.25),("low",-1.02),("night",Dark())})
            {
                string foot="cinder-foot-"+label,ship="cinder-ship-"+label,down="cinder-dust-"+label;
                if(!Wanted(foot) && !Wanted(ship) && !Wanted(down)) continue;
                if(!Clearing(Noon()+offset,out var site)) throw new InvalidOperationException("No clearing on the moon");
                game.enabled=true;
                game.Local.Park(site);
                game.StopTurn(site.Pose);
                for(int i=0;i<80;i++) { game.weather.Simulate(game,1f/60); yield return frames(1); }
                var sun=game.Sun.Direction;
                Debug.Log(FormattableString.Invariant($"LOOK {foot} at {site.East:F0},{site.North:F0} deck {site.Deck:F0} sun {sun:F2} planet {Toward(0):F2} gravity {Orbit.GravityAt(site.Deck):F3}"));
                var side=Vector3.Cross(Vector3.up,new Vector3(sun.x,0,sun.z).normalized);
                Vector3 Stand(Vector3 at)
                {
                    float y=OceanWorld.Height(site.East+at.x,site.North+at.z)-site.Deck;
                    return new Vector3(at.x,y+1.65f,at.z);
                }
                var sight=side+Vector3.down*.05f-new Vector3(sun.x,0,sun.z).normalized*.5f;
                if(label=="night") sight=Vector3.Scale(Toward(0),new Vector3(1,.45f,1));
                yield return Shot(foot,Stand(side*34),sight,64);
                yield return Shot(ship,Stand(side*30+new Vector3(4,0,3)),-side*30+Vector3.up*3,56);
                yield return Shot(down,Stand(side*20),side*2+Vector3.down*1.6f,56);
            }
        }

        // From the heights every landing passes, with the sun behind, beside
        // and ahead of the window.
        static IEnumerator Descent()
        {
            OceanWorld.World=Moon;
            foreach(float height in new[]{500f,1200f,2600f})
            {
                string label=$"cinder-down-{height:F0}";
                if(!Wanted(label+"-behind") && !Wanted(label+"-beside") && !Wanted(label+"-ahead")) continue;
                game.Local.ManualEntry(.3,Noon()+1.0,height,Vector3.zero);
                game.StopTurn(Quaternion.identity);
                game.enabled=false;
                for(int i=0;i<150;i++) { game.weather.Simulate(game,1f/60); yield return frames(1); }
                var sun=game.Sun.Direction;
                var flat=new Vector3(sun.x,0,sun.z).normalized;
                foreach(var (side,look) in new[]{("behind",-flat),("beside",Vector3.Cross(Vector3.up,flat)),("ahead",flat)})
                    yield return Shot($"{label}-{side}",new Vector3(0,-14,0)+look*16,look+Vector3.down*.75f,60);
            }
            game.enabled=true;
        }

        static void Say(FormattableString s) => Debug.Log("LOOK cinder flight "+FormattableString.Invariant(s));

        // One flight with the ordinary controls from the orbit of Vesper to the
        // ground of the moon, up to the belt, onto a great rock and home.
        static IEnumerator Voyage()
        {
            const BindingFlags hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
            var belt=game.Debris;
            string ship=game.Hull.Name.ToLowerInvariant();
            OceanWorld.World=0;
            BinarySystem.Reset();
            var path=default(Orbit);
            for(int a=0;a<24;a++)
            {
                path=new Orbit(a*Math.PI/12,0,0);
                var probe=new Transfer();
                probe.Select(Moon);
                probe.Observe(path,Vector2.zero);
                if(probe.Clear) break;
            }
            Set("Path",path);
            Set("InOrbit",true);
            game.StopTurn(Quaternion.identity);
            game.enabled=true;
            typeof(Expedition).GetMethod("SetStation",hidden).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return frames(10);
            if(!game.EngineOn) game.HelmAction("Engine");
            yield return frames(90);
            IEnumerator Jump(int world)
            {
                game.Route.Select(world);
                yield return frames(5);
                game.HelmAction("Jump");
                int wait=0,trip=0;
                for(;wait<6000 && !game.Route.Active;wait++) yield return frames(1);
                for(;trip<3000 && game.Route.Active;trip++) yield return frames(1);
                Say($"{ship} warp to {OceanWorld.Name(world)} after {wait/30f:F0} s, {trip/30f:F0} s under way, world {OceanWorld.World} at {game.Altitude*.001f:F1} km");
            }
            string State() => FormattableString.Invariant($"{game.Altitude*.001f:F2} km, {game.PilotSpeed:F1} m/s, rock {belt.Clearance:F0} m, impacts {belt.Impacts}, hull {game.damage.Integrity:F0}, gear {game.GearDown} {game.damage.LegsIntact}/4");
            yield return Jump(Moon);
            game.HelmAction("Hover");
            yield return frames(600);
            Say($"H for 20 s: {State()}");
            game.HelmAction("Level");
            Press(Key.C);
            int down=0;
            for(;down<12000 && (game.InOrbit || game.Hovering);down++)
            {
                yield return frames(1);
                float height=game.InOrbit?game.Altitude:game.Local.Clearance;
                if(!game.InOrbit && height<300 && !game.GearDown) game.HelmAction("Gear");
            }
            Press();
            Say($"C to the ground in {down/30f:F0} s, touchdown {game.Local.ContactSpeed:F2} m/s, {State()}");
            Press(Key.Space);
            int up=0;
            for(;up<9000 && !belt.Traffic.HasValue;up++) yield return frames(1);
            Say($"Space to the belt in {up/30f:F0} s, {State()}");
            yield return frames(150);
            Say($"5 s later: {State()}");
            Press();
            game.HelmAction("Hover");
            yield return frames(240);
            Say($"H among the rocks: {State()}");
            // Scan, then fly to the great rock with the nose on it and the main drive.
            game.avionics.Pulse();
            yield return frames(2);
            Say($"scan among the rocks: great rock {belt.Great?.magnitude*.001f:F1} km");
            int cruise=0;
            game.SetLimiter(Expedition.LimiterAt(120));
            for(;cruise<9000 && belt.Great is { } far && (belt.NearestRadius<100 || belt.Clearance>160);cruise++)
            {
                game.StopTurn(Quaternion.LookRotation(far,Vector3.up));
                Press(Key.W);
                yield return frames(1);
            }
            Press();
            if(game.Holding) game.HelmAction("Hover");
            game.HelmAction("Hover");
            yield return frames(240);
            game.SetLimiter(1);
            Say($"W to a great rock in {cruise/30f:F0} s: radius {belt.NearestRadius:F0} m, {State()}");
            if(!game.GearDown) game.HelmAction("Gear");
            var out_=-belt.Nearest.normalized;
            game.StopTurn(Quaternion.LookRotation(Vector3.Cross(out_,Mathf.Abs(out_.x)<.9f?Vector3.right:Vector3.up),out_));
            Press(Key.C);
            int touch=0,rough=belt.RoughTouches;
            string message="";
            for(;touch<5400 && !belt.Anchored;touch++)
            {
                yield return frames(1);
                if(game.Message!=message) { message=game.Message; Say($"message '{message}' at {belt.Clearance:F1} m, {game.PilotSpeed:F2} m/s"); }
                // Told to move aside, a pilot does.
                if(belt.RoughTouches!=rough)
                {
                    Press(Key.Space); yield return frames(60);
                    Press(Key.D); yield return frames(75);
                    Press(Key.C);
                    rough=belt.RoughTouches;
                }
            }
            Press();
            yield return frames(60);
            Say($"on the rock {belt.Anchored} after {touch/30f:F0} s, {State()}");
            if(belt.Anchored) yield return Gaps();
            yield return shoot("cinder-anchored-"+ship,new Vector3(26,7,30),new Vector3(0,0,-1),60);
            game.enabled=true;
            yield return shoot("cinder-anchored-low-"+ship,new Vector3(17,-.6f,19),new Vector3(0,-1.5f,0),52);
            game.enabled=true;
            yield return frames(300);
            Say($"10 s on the rock: {State()}, anchored {belt.Anchored}");
            Press(Key.Space);
            yield return frames(240);
            Press();
            Say($"lifted off, anchored {belt.Anchored}, {State()}");
            // Straight up off the rock leads into an orbit that dips to the ground,
            // and no jump waits for its lane on one of those.
            game.HelmAction("Hover");
            yield return frames(120);
            yield return Jump(0);
            Say($"home: {State()}");
            Set("InOrbit",false);
        }

        // Air below each shoe, by the same field that the rock is drawn from.
        static IEnumerator Gaps()
        {
            const BindingFlags shared=BindingFlags.Static|BindingFlags.NonPublic,own=BindingFlags.Instance|BindingFlags.NonPublic;
            var belt=((Array)typeof(DebrisField).GetField("Belts",shared).GetValue(null)).GetValue(1);
            object rock=typeof(DebrisField).GetMethod("Giant",shared).Invoke(null,new[]{belt,typeof(DebrisField).GetField("anchor",own).GetValue(game.Debris),(object)game.Path.Epoch});
            T Read<T>(string name) => (T)rock.GetType().GetField(name,own).GetValue(rock);
            var spin=Quaternion.Inverse((Quaternion)typeof(DebrisField).GetMethod("Frame",shared).Invoke(null,new object[]{game.Path})*Read<Quaternion>("spin"));
            var at=spin*game.Path.Local(game.Path.RelativePosition-Read<double3>("position"));
            foreach(var foot in LandingGear.Feet)
            {
                var p=at+spin*(game.Rotation*foot);
                Say($"shoe {foot:F1} stands {p.magnitude-Read<float>("radius")*OrbitalRocks.Radius(Read<int>("id"),p.normalized,Read<float>("radius")):F2} m above the rock");
            }
            yield break;
        }
    }
}
#endif

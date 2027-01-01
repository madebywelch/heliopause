using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using static Heliopause.GroundWrecks;

namespace Heliopause
{
    public static partial class Strata
    {
        internal static void ChipSample(double x,double z)
        {
            int world=OceanWorld.World;
            var key=(world,OceanWorld.GroundKey(world),(int)Math.Floor(x/Cell),(int)Math.Floor(z/Pitch(world)));
            var at=new double3(x,OceanWorld.IntactHeight(x,z)-6,z);
            var body=new Lode { x=x, y=(float)at.y, z=z, half=.55f, reach=1.15f, down=1.05f,
                normal=new float3(1,0,0), form=Form.Sheet, ore=Matter.Iron, rich=1 };
            Lode? prior;
            lock(gate) { found.TryGetValue(key,out prior); found[key]=body; }
            try
            {
                float old=0;
                GroundJudge.Measure(world,new GroundChange(GroundKind.Dig,GroundForm.Round,at,default,1.5f,0,0),got=>old=got.ore);
                int before=GroundLedger.Count, bytes=GroundLog.Capture().Length;
                float ore=0, dirt=0;
                for(int j=2;j>=-2;j--)
                for(int a=-1;a<=1;a++)
                for(int b=-2;b<=2;b++)
                {
                    var offset=new float3(a,j,b)*.45f;
                    if(body.Gap(offset)>.36f) continue;
                    var got=GroundJudge.Now(world,new GroundChange(GroundKind.Dig,GroundForm.Round,at+offset,default,.41f,0,0,only:body.ore));
                    ore+=got.ore;
                    dirt+=got.rock+got.soil+got.spoil;
                }
                Say($"CHIPCOST {body.ore} {at} reach {body.reach:F3} old {old:F3} new {ore:F3} earth {dirt:F3} records {GroundLedger.Count-before} base64 chars {GroundLog.Capture().Length-bytes}");
            }
            finally { lock(gate) found[key]=prior; }
        }
    }

    // What players will do to the ground sooner or later: dig under their own
    // ship, bury the ramp and the trike, crash over a tunnel with somebody in
    // it, dig on a slope, on the beach, across the corner of
    // four tiles and over the date line, and a hundred times in one place.
    // HELIOPAUSE_LOOK_VIEWS=dig-break runs all, dig-break-park-slope
    // those two, dig-break-sand a hole in a dune. Copied into an isolated project by Look/render.sh.
    static class GroundBreaks
    {
        const BindingFlags Any=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static double Half => Math.PI*OceanWorld.Radius;
        static float Turf(double x,double z) => OceanWorld.IntactHeight(x,z);
        static float Top(double x,double z) => GroundLedger.Top(x,z,Turf(x,z));
        static IEnumerator Frames(int n) { for(int i=0;i<n;i++) yield return null; }
        static void Press(params Key[] keys)
        {
            InputSystem.QueueStateEvent(Keyboard.current,new KeyboardState(keys));
            InputSystem.Update();
        }
        static void Sit(Expedition.Station station) => typeof(Expedition).GetMethod("SetStation",Any).Invoke(game,new object[]{station});

        // Down on four legs near a place, wherever the survey allows a landing.
        internal static IEnumerator Land(double x,double z) => Land(Berth(x,z));

        internal static IEnumerator Land(LandingSite site)
        {
            GroundLog.Reset();
            game.damage.Service();
            if(game.EngineOn) game.HelmAction("Engine");
            Sit(Expedition.Station.Helm);
            typeof(Expedition).GetProperty("GearDown").SetValue(game,true);
            game.Local.Park(site);
            game.StopTurn(site.Pose);
            yield return Fair();
            for(float until=Time.time+20;(game.Local.Active || !game.Local.Settled) && Time.time<until;) yield return null;
            Require(!game.Local.Active && !game.Local.Embedded,"the ship stands on her legs");
            Sit(Expedition.Station.Walking);
        }

        static LandingSite Berth(double x,double z)
        {
            LandingSite site=default;
            for(int i=0;i<4000 && !site.Valid;i++)
            {
                int e=(int)Math.Round((x+4*(i%63-31))/4)*4, n=(int)Math.Round((z+4*(i/63-31))/4)*4;
                if(!LandingSite.Survey(OceanWorld.World,e,n,OceanWorld.Height(e,n),out site,out _)) site=default;
            }
            return site;
        }

        // The weather takes minutes to clear, and a gale moves a ship on her legs.
        static IEnumerator Fair()
        {
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            for(int i=0;i<60;i++) game.weather.Simulate(game,.0001f);
            for(float until=Time.time+3;Time.time<until;) yield return null;
            Say($"sight {game.weather.Airflow.Conditions.Visibility:F0} m, wind {game.weather.Airflow.Wind.magnitude:F0} m/s, rain {game.weather.Airflow.Rain:F2}, engine {game.EngineOn}, hold {game.Holding}");
        }

        // A place without a ship on it. She lies sixty metres away.
        static IEnumerator Over(double x,double z)
        {
            GroundLog.Reset();
            game.Local.ManualEntry(x/OceanWorld.Radius,(z-60)/OceanWorld.Radius,OceanWorld.Height(x,z)+60,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            yield return Fair();
            // She falls the last metres and leaves a dent of her own there. Wait
            // for that, or it turns up between two readings of the ground.
            for(float until=Time.time+20;game.Local.Active && Time.time<until;) yield return null;
        }

        static void Stand(Transform who,double x,double y,double z)
        {
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            who.position=Here(x,y,z);
            if(who==game.transform) game.Feet.Reset();
            motor.enabled=true;
            Physics.SyncTransforms();
        }

        // Metres of a thing above the ground right below it, whatever roofs are over it.
        static float Air(Vector3 local)
        {
            var p=game.Rotation*local;
            double x=East+p.x, z=North+p.z;
            float y=(float)game.Local.Position.y+p.y;
            if(GroundLedger.Gap(x,y,z) is not float gap) return y-Surface(x,z);
            float at=0;
            if(gap<0) { for(;at<14 && GroundLedger.Gap(x,y+at,z)<0;at+=.05f) {} return -at; }
            for(;at<30 && GroundLedger.Gap(x,y-at,z)>0;at+=.05f) {}
            return at;
        }

        static float Level(Vector3 local) => (float)game.Local.Position.y+(game.Rotation*local).y;

        static void Pilot(string label)
        {
            var p=game.Rotation*game.transform.position;
            Say($"{label}: pilot {Air(game.transform.position):F2} m over the ground, {Level(game.transform.position)-Turf(East+p.x,North+p.z):F2} m from turf, outside {game.Outside}, grounded {game.Feet.Grounded}");
        }

        static void Ship(string label)
        {
            float low=float.MaxValue;
            foreach(var station in LandingSupport.Stations)
            {
                var p=game.Rotation*station;
                low=math.min(low,(float)game.Local.Position.y+p.y-Surface(East+p.x,North+p.z));
            }
            string feet="";
            for(int i=0;i<4;i++)
            {
                var p=game.Rotation*LandingGear.Feet[i];
                feet+=FormattableString.Invariant($" {game.Local.Position.y+p.y-Surface(East+p.x,North+p.z):F2}");
            }
            Say($"{label}: engine {game.EngineOn}, hold {game.Holding}, ship {game.Local.Position.y-Turf(East,North):F2} m from turf, up {(game.Rotation*Vector3.up).y:F3}, active {game.Local.Active}, held {game.Local.Embedded}, legs {game.damage.LegsIntact}, hull {game.damage.Integrity:F0}%, keel {low:F2} m and feet{feet} m over the ground, {GroundLog.Order.Count} records");
            Require(low>-1.2f || game.Local.Embedded,label+": no part of the hull stands in the ground");
        }

        // Level soil where ships can land.
        static (double x,double z) Meadow(float least=12,float most=1000)
        {
            OceanWorld.World=0;
            GroundLog.Reset();
            for(uint seed=1;seed<400;seed++)
            {
                var site=LandingSite.Find(seed);
                if(site.Valid && site.Deck>least && site.Deck<most && site.Normal.y>.99f && GroundMatter.Bedrock(0,site.East,site.North,site.Deck,site.Normal)<.05f &&
                    Berth(site.East,site.North).Valid && math.abs(Turf(site.East+30,site.North)-Turf(site.East,site.North))<4) return (site.East,site.North);
            }
            Require(false,"a meadow to land on");
            return default;
        }

        static (double x,double z) Soil() { Require(CrashChecks.Find("soil",0,out double x,out double z),"a site with soil"); return (x,z); }

        // One leg first, as a careless digger would, then a pit that is deeper
        // than the ship is high, then away under her own power.
        static IEnumerator Park()
        {
            var (x,z)=Meadow();
            yield return Land(x,z);
            Ship("parked");
            var foot=game.Rotation*LandingGear.Feet[0];
            double fx=East+foot.x, fz=North+foot.z;
            float turf=Turf(fx,fz);
            for(int i=0;i<8;i++) { Dig(fx,turf-.3-i*.7,fz,.8f); yield return Frames(6); }
            yield return Settle();
            yield return Frames(300);
            Ship("one leg over a shaft of five metres");
            Require(!game.Local.Active,"she comes to rest with one leg in a shaft");
            var side=new Vector3(foot.x>0?1:-1,0,foot.z>0?1:-1);
            yield return Shot("break-park-leg",East,North,new(side.x*13,3,side.z*13),new(side.x*2,.5f,side.z*3),58);
            Holes(East,North,16,"a shaft under one leg");
            yield return Reload(East,North,"one leg over a shaft");
            double e=East, n=North;
            for(int layer=0;layer<4;layer++)
            {
                for(int lane=-4;lane<=4;lane++) { Dig(e+lane*3.2,Turf(e,n)-1.2-layer*2.4,n-26,2.4f,new float3(0,0,48),true); yield return null; }
                yield return Settle();
                yield return Frames(240);
                Ship($"pit of {2.4*(layer+1)+1.2:F1} m under her");
            }
            for(float until=Time.time+15;game.Local.Active && Time.time<until;) yield return null;
            Ship("the deep pit after a while");
            Require(!game.Local.Active,"she rests on the floor of a deep pit");
            Require(game.Local.Position.y<Turf(e,n)-6,"she went down with the floor");
            yield return Shot("break-park-pit",e,n,new(24,12,-24),new(0,-5,0),60);
            Holes(e,n,20,"a ship at the bottom of a pit");
            Sit(Expedition.Station.Helm);
            game.damage.Patch();
            if(!game.EngineOn) game.HelmAction("Engine");
            for(float until=Time.time+12;game.EngineSpool<1 && Time.time<until;) yield return null;
            double low=game.Local.Position.y;
            game.HelmAction("Hover");
            yield return Frames(30);
            for(float until=Time.time+40;Time.time<until && game.Local.Position.y<Turf(e,n)+6;)
            {
                Press(Key.Space);
                yield return null;
            }
            Press();
            Say($"engine {game.EngineOn}, she rose {game.Local.Position.y-low:F1} m out of the pit, message '{game.Message}'");
            Require(game.Local.Position.y>Turf(e,n)+3,"she flies out of the pit again");
            if(game.EngineOn) game.HelmAction("Engine");
        }

        // Boulders, trees and slopes beside the ship differ from place to place.
        // Wherever she stands, she goes down with her floor. Dug away lane by
        // lane it lies uneven for a moment, and she slides by some metres.
        static IEnumerator Sites()
        {
            OceanWorld.World=0;
            int tried=0;
            for(uint seed=3;seed<4000 && tried<6;seed+=61)
            {
                GroundLog.Reset();
                var site=LandingSite.Find(seed);
                if(!site.Valid || site.Deck<5) continue;
                tried++;
                yield return Land(site.East,site.North);
                double e=East, n=North;
                float turf=Turf(e,n), off=0;
                for(int layer=0;layer<4;layer++)
                {
                    for(int lane=-4;lane<=4;lane++) { Dig(e+lane*3.2,turf-1.2-layer*2.4,n-26,2.4f,new float3(0,0,48),true); yield return null; }
                    yield return Settle();
                    for(float until=Time.time+4;Time.time<until;) { yield return null; off=math.max(off,(float)Math.Sqrt((East-e)*(East-e)+(North-n)*(North-n))); }
                }
                Say($"site {seed}, {turf:F1} m high: moved aside by {off:F2} m at most, floor {turf-Surface(e,n):F1} m down, contact with {string.Join(", ",Beside())}");
                Ship($"site {seed}");
                Require(!game.Local.Active && (game.Rotation*Vector3.up).y>.97f && game.Local.Position.y<turf-3,$"site {seed}: she goes down with her floor");
                if(game.Local.Active || game.Local.Position.y>turf-3) yield return Shot("break-site-"+seed,e,n,new(24,14,-24),new(0,-4,0),60);
            }
            Require(tried>3,$"{tried} landing sites");
        }

        // What solid things other than soil lie within a metre of the hull.
        static HashSet<string> Beside()
        {
            var names=new HashSet<string>();
            foreach(var c in Physics.OverlapBox(new Vector3(0,1,-6),new Vector3(8,3,18),Quaternion.identity,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                if(!c.transform.IsChildOf(game.weather.transform) && !c.transform.IsChildOf(game.transform)) names.Add(c.name);
            return names;
        }

        // On low land the floor soon lies below the level of the sea. Inland no
        // water runs in, so the ship stands down there as anywhere.
        static IEnumerator Low()
        {
            var (x,z)=Meadow(5,8.5f);
            yield return Land(x,z);
            double e=East, n=North;
            float turf=Turf(e,n);
            for(int layer=0;layer<5;layer++)
            {
                for(int lane=-4;lane<=4;lane++) { Dig(e+lane*3.2,turf-1.2-layer*2.4,n-26,2.4f,new float3(0,0,48),true); yield return null; }
                yield return Settle();
                for(float until=Time.time+5;Time.time<until;) yield return null;
                Ship($"land {turf:F1} m high, floor at {Surface(e,n):F1} m, offshore {game.WaterSite}");
            }
            Require(!game.Local.Active && !game.WaterSite && game.Local.Position.y<-3 && (game.Rotation*Vector3.up).y>.99f,"she stands on a dry floor below the level of the sea");
            yield return Shot("break-low-pit",e,n,new(24,14,-24),new(0,-5,0),60);
            Holes(e,n,20,"a dry pit below the level of the sea");
        }

        // A new flight, a loaded save and the step into another pilot's session
        // take the ground back. Nothing of the old pit may be left in the terrain.
        static IEnumerator Renew()
        {
            var (x,z)=Meadow();
            yield return Over(x,z);
            for(int i=0;i<3;i++) Dig(x-5+i*3.4,Turf(x,z)-1.5,z-6,2.4f,new float3(0,0,12),true);
            yield return Settle();
            Require(Top(x,z)<Turf(x,z)-2,"a pit in the meadow");
            string saved=GroundLog.Capture();
            GroundLog.Reset();
            yield return Settle();
            yield return Frames(200);
            Holes(x,z,14,"the meadow after a new start");
            yield return Shot("break-renew",x,z,new(13,7,-13),new(0,-.5f,0),60);
            GroundLog.Restore(saved);
            yield return Settle();
            yield return Frames(60);
            Require(Top(x,z)<Turf(x,z)-2,"the loaded pit is there again");
            Holes(x,z,14,"the meadow with a loaded pit");
        }

        // Earth on the place where the ramp comes down and on the open ramp.
        static IEnumerator Ramp()
        {
            if(game.CargoRamp==null) { Say($"no ramp on this ship"); yield break; }
            var (x,z)=Meadow();
            yield return Land(x,z);
            yield return Frames(120);
            Stand(game.transform,East+9,Surface(East+9,North-20)+.1,North-20);
            Require(game.ToggleCargoRamp(),"the ramp starts to open");
            for(int i=0;i<1500 && !game.CargoRamp.Open;i++) yield return null;
            Require(game.CargoRamp.Open,"the ramp is down");
            Vector3 Toe() => game.CargoRamp.Tip;
            var toe=game.Rotation*Toe();
            double tx=East+toe.x, tz=North+toe.z;
            Say($"toe {Air(Toe()):F2} m over the ground at {toe.z:F1} m, slope {game.CargoRamp.SlopeDegrees:F1}");
            yield return Shot("break-ramp-before",tx,tz,new(8,2.5f,-7),new(0,.6f,2),60);
            float poured=0;
            int refused=0;
            for(int i=0;i<40;i++)
            {
                var got=GroundJudge.Now(0,GroundJudge.Heap(tx,Top(tx,tz),tz+1.2,.6f,0,0,0));
                poured+=got.poured;
                if(got.poured<=0) refused++;
                if(i%8==7) yield return Settle();
            }
            Say($"{poured:F1} m3 poured on the foot of the ramp, {refused} of 40 pours refused, toe {Air(Toe()):F2} m over the ground, slope {game.CargoRamp.SlopeDegrees:F1}");
            yield return Shot("break-ramp-poured",tx,tz,new(8,2.5f,-7),new(0,.6f,2),60);
            Require(Air(Toe())>-.6f,"the ramp does not end up under a heap");
            // Now the ground goes from under its foot.
            for(int i=0;i<4;i++) Dig(tx-2.5,Turf(tx,tz)-.2-i*.9,tz+.3,1.2f,new float3(5,0,0),true);
            yield return Settle();
            yield return Frames(400);
            Say($"trench of 3 m under the foot: toe {Air(Toe()):F2} m over the ground, slope {game.CargoRamp.SlopeDegrees:F1}, footed {game.CargoRamp.Footed}");
            Ship("trench across the ramp");
            yield return Shot("break-ramp-trench",tx,tz,new(8,2.5f,-7),new(0,.6f,2),60);
            Require(game.ToggleCargoRamp(),"the ramp closes again");
            for(int i=0;i<1500 && !game.CargoRamp.Safe;i++) yield return null;
            Require(game.CargoRamp.Safe,"the ramp is up");
            Holes(tx,tz,12,"round the foot of the ramp");
        }

        // Earth on the trike, a pit under it, and a tunnel around it.
        static IEnumerator Trike()
        {
            if(game.Trike==null) { Say($"no trike on this ship"); yield break; }
            var (x,z)=Meadow();
            yield return Land(x,z);
            (x,z)=(East+30,North);
            var root=game.Trike.Root;
            Stand(game.transform,x+6,Surface(x+6,z)+.1,z);
            Stand(root,x,Surface(x,z),z);
            root.rotation=Quaternion.identity;
            ImpactField.Refresh(0,x,z,10);
            yield return Frames(300);
            float turf=Turf(x,z);
            Pilot("beside the trike");
            Say($"trike parked {Air(root.position):F2} m over the ground");
            float poured=0;
            int refused=0;
            for(int i=0;i<30;i++)
            {
                var got=GroundJudge.Now(0,GroundJudge.Heap(x,Top(x,z),z,.6f,0,0,0));
                poured+=got.poured;
                if(got.poured<=0) refused++;
                if(i%5==4) yield return Settle();
            }
            yield return Frames(200);
            Pilot("beside the heap");
            Say($"{poured:F1} m3 poured on the trike, {refused} of 30 pours refused. It stands {Air(root.position):F2} m over the ground, heap {Top(x,z)-turf:F2} m");
            yield return Shot("break-trike-poured",x,z,new(6,3,6),new(0,.5f,0),58);
            // The tip of the heap comes up between the wheels.
            Require(math.abs(Air(root.position))<.7f,"earth does not bury the trike");
            GroundLog.Reset();
            yield return Frames(120);
            Stand(root,x,Surface(x,z),z);
            for(int i=0;i<4;i++) { Dig(x-2,turf-.4-i*.8,z,1.6f,new float3(4,0,0),true); yield return Frames(20); }
            yield return Settle();
            yield return Frames(240);
            Say($"pit of 3 m under the trike: it stands {Air(root.position):F2} m over the ground");
            Require(math.abs(Air(root.position))<.5f,"the trike goes down with the ground");
            yield return Shot("break-trike-pit",x,z,new(7,4,7),new(0,-1.5f,0),58);

            // Down until the floor lies below the level of the sea. Inland it stays dry.
            for(float y=turf-4;y>-5;y-=2.4f) { Dig(x-2,y,z-1.4,2.6f,new float3(4,0,0),true); Dig(x-2,y,z+1.4,2.6f,new float3(4,0,0),true); yield return Settle(); yield return Frames(90); }
            yield return Frames(200);
            Say($"pit down to {Top(x,z):F1} m: trike {Air(root.position):F2} m over its floor");
            Require(Top(x,z)<-1 && math.abs(Air(root.position))<.5f,"the trike stands on a dry floor below the level of the sea");

            // In a tunnel under six metres of roof. Another half metre goes from its floor.
            GroundLog.Reset();
            yield return Frames(120);
            for(int i=0;i<8;i++) Dig(x,turf-6,z-10+i*2.5,1.9f,new float3(0,0,2.5f),true);
            yield return Settle();
            float floor=turf-6;
            for(;floor>turf-12 && GroundLedger.Gap(x,floor,z)>0;) floor-=.02f;
            Say($"tunnel floor {turf-floor:F1} m down, roof {GroundLedger.Cover(x,floor+1,z):F1} m");
            Stand(root,x,floor+.02f,z);
            Stand(game.transform,x,floor+.1f,z+4);
            yield return Frames(200);
            Say($"in the tunnel: trike {Level(root.position)-turf:F2} m from turf");
            Pilot("in the tunnel");
            // Earth on the meadow over his head is no danger to him.
            var overhead=GroundJudge.Now(0,GroundJudge.Heap(x,Turf(x,z+4),z+4,.6f,0,0,0));
            Require(overhead.poured>.3f,$"earth can be poured over a tunnel with somebody in it, '{overhead.refusal}'");
            var on=GroundJudge.Now(0,GroundJudge.Heap(x,floor+1,z+4,.6f,0,0,0));
            Require(on.poured==0 && on.refusal=="Step back to pour here",$"but not on his boots, '{on.refusal}'");
            Dig(x,floor+.35,z-2,1.5f,new float3(0,0,4),true);
            float highest=float.MinValue;
            for(float until=Time.time+6;Time.time<until;) { yield return null; highest=math.max(highest,Level(root.position)-turf); }
            Require(highest<-5,$"and does not rise on the way, {highest:F2} m from turf at most");
            float under=Level(root.position)-turf;
            Say($"floor dug away: trike {under:F2} m from turf and {Air(root.position):F2} m over its floor");
            Pilot("floor dug away");
            Require(under<-5 && math.abs(Air(root.position))<.5f,"a trike in a tunnel goes down with its floor");
            // The ship leaves without it, and a save brings the place back.
            var left=root.position;
            Require(game.Trike.RestoreLeft(Perch.Capture(game,root.position,root.rotation),false),"the trike can be left in a tunnel");
            GroundLog.Restore(GroundLog.Capture());
            float peak=float.MinValue;
            for(float until=Time.time+5;Time.time<until;) { yield return null; if(game.Trike.InView) peak=math.max(peak,Level(root.position)-turf); }
            Require(game.Trike.Left!=null && game.Trike.Here && (root.position-left).magnitude<.3f && peak<-5,
                $"a trike that was left in a tunnel is still there, {(root.position-left).magnitude:F2} m away, at most {peak:F2} m from turf");
            typeof(Vehicle).GetMethod("Fetch",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(game.Trike,null);
            yield return Frames(120);
            // A hull comes down over it and does not reach the tunnel.
            ImpactField.Lay(0,new GroundStroke(GroundStroke.Op.Furrow,0,x,z+3,1.2f,3,Vector2.up,9,.3f,.4f,3));
            yield return Settle();
            yield return Frames(240);
            under=Level(root.position)-turf;
            float pilot=Level(game.transform.position)-turf;
            Say($"a hull over the tunnel: trike {under:F2} m from turf, pilot {pilot:F2} m, roof {GroundLedger.Cover(x,floor+1,z):F1} m");
            Require(under<-5 && pilot<-5,"nobody in a tunnel is lifted through its roof");
            // One that breaks the roof open.
            ImpactField.Lay(0,new GroundStroke(GroundStroke.Op.Pit,0,x,z+3,8.5f,6,Vector2.up,9,.3f,1,5));
            yield return Settle();
            yield return Frames(300);
            Say($"the roof is gone: trike {Air(root.position):F2} m and pilot {Air(game.transform.position):F2} m over the ground, top {Top(x,z)-turf:F1} m from turf, grounded {game.Feet.Grounded}");
            Require(math.abs(Air(root.position))<.6f && Air(game.transform.position) is >-.2f and <1,"both stand on what is left");
            yield return Shot("break-trike-open",x,z,new(16,9,-16),new(0,-5,2),60);
            Holes(x,z,16,"a tunnel broken open by a hull");
            Stand(game.transform,x-30,Surface(x-30,z)+3,z);
            game.Trike.RestorePark(new Vector3(TrikeModel.ParkX,TrikeModel.Deck,TrikeModel.Berth),Quaternion.Euler(0,180,0));
        }

        // The tunnel is there first, three metres under the turf, and the hull
        // comes down along it, then across it.
        static IEnumerator Tunnel()
        {
            var (x,z)=Soil();
            foreach(bool across in new[]{false,true})
            {
                yield return Over(x,z);
                float turf=Turf(x,z), before=Top(x,z);
                float3 way=across?new(2.5f,0,0):new(0,0,2.5f);
                for(int i=0;i<16;i++) { Dig(x+way.x*(i-8),turf-5.2,z+way.z*(i-8),1.9f,way,true); if(i%4==3) yield return null; }
                yield return Settle();
                Say($"tunnel {(across?"across":"along")}: roof {GroundLedger.Cover(x,turf-5.2f,z):F1} m, surface {Top(x,z)-before:F2} m");
                yield return Fall("soil",0,90,8,60,(x,z));
                Ship("crash over a tunnel");
                for(int i=0;i<600 && game.Local.Active;i++) yield return null;
                Require(!game.Local.Active,"the wreck comes to rest over a tunnel");
                string name=across?"across":"along";
                yield return Shot("break-tunnel-"+name,x,z,new(26,14,-26),new(0,-2,0),58);
                Holes(East,North,22,"a crash over a tunnel "+name);
                Holes(x,z,22,"the tunnel after the crash "+name);
                yield return Reload(East,North,"a crash over a tunnel "+name);
            }
            // The next one comes down in the hole of the first, three times.
            for(int again=2;again<=4;again++)
            {
                yield return Fall("soil",0,90,20,60,(x,z));
                Ship($"crash {again} in the same place");
                Require(!game.Local.Active,$"wreck {again} comes to rest");
            }
            yield return Shot("break-tunnel-again",x,z,new(30,18,-30),new(0,-3,0),58);
            Holes(East,North,22,"four crashes and a tunnel in one place");
            yield return Reload(East,North,"four crashes and a tunnel");
        }

        static bool Look(Func<double,double,bool> fits,out double x,out double z)
        {
            x=z=0;
            for(int i=0;i<200000;i++)
            {
                uint h=OceanWorld.SiteSeed(0,4411,i);
                x=((int)(h&32767)-16384)*4;
                z=((int)((h>>16)&32767)-16384)*4;
                if(fits(x,z)) return true;
            }
            return false;
        }

        // On a slope a wreck can twitch by a centimetre for a minute before she
        // counts as at rest, on whole ground as well. What must not happen is
        // that she slides on or sinks. With her bow in the mouth of a tunnel she
        // is eased up to its roof, since her rest only knows the highest ground.
        static float drift;
        static IEnumerator Rests(string label)
        {
            drift=0;
            for(int i=0;i<4 && game.Local.Active;i++)
            {
                var (e,n,y)=(East,North,game.Local.Position.y);
                for(float until=Time.time+4;Time.time<until;) yield return null;
                drift=(float)Math.Sqrt((East-e)*(East-e)+(North-n)*(North-n))+math.max(0,y-game.Local.Position.y);
                Say($"{label}: still active, moved {Math.Sqrt((East-e)*(East-e)+(North-n)*(North-n)):F2} m and {game.Local.Position.y-y:F2} m up in 4 s, speed {game.Local.Velocity.magnitude:F2}, wind {game.weather.Airflow.Wind.magnitude:F0}");
            }
            Say($"{label}: active {game.Local.Active}");
        }

        // Pit, gallery into the hillside, and a hull across both.
        static IEnumerator Slope()
        {
            Require(Look((e,n)=>
            {
                float a=Turf(e,n);
                if(a<20 || a>140) return false;
                float rise=(Turf(e,n+16)-Turf(e,n-16))/32, tilt=math.abs(Turf(e+16,n)-Turf(e-16,n))/32;
                return rise is >.5f and <.75f && tilt<.15f && GroundMatter.Bedrock(0,e,n,a,Vector3.up)<.3f;
            },out double x,out double z),"a steep slope with soil");
            yield return Over(x,z);
            float turf=Turf(x,z);
            Say($"slope {math.degrees(math.atan((Turf(x,z+16)-Turf(x,z-16))/32)):F0} deg, soil {Strata.Soil(0,x,z,turf,Vector3.up):F1} m");
            yield return Fall("soil",0,80,8,30,(x,z));
            yield return Rests("the whole slope");
            yield return Over(x,z);
            for(int i=0;i<6;i++) { Dig(x,turf+1.2,z-3+i*2.5,2,new float3(0,0,2.5f),true); yield return null; }
            for(int i=-3;i<=3;i++) { Dig(x+i*2.5,turf-.5,z-1,1.6f,new float3(2.5f,0,0),true); yield return null; }
            yield return Settle();
            yield return Shot("break-slope",x,z,new(9,4,-16),new(0,1,2),60);
            Holes(x,z,18,"a gallery in a slope");
            // Earth poured at the edge of the terrace runs down the slope.
            float poured=0;
            for(int i=0;i<12;i++) poured+=GroundJudge.Now(0,GroundJudge.Heap(x+5,Top(x+5,z-3),z-3,.6f,0,0,0)).poured;
            yield return Settle();
            Say($"{poured:F1} of 7.2 m3 found a place on the slope");
            Holes(x,z,18,"a heap on a slope");
            yield return Fall("soil",0,80,8,30,(x,z));
            yield return Rests("a dug slope");
            Ship("crash into a dug slope");
            Require(drift<.12f,$"the wreck does not slide on the slope, {drift:F2} m in the last four seconds");
            yield return Shot("break-slope-crash",East,North,new(26,14,-26),new(0,1,2),58);
            Holes(East,North,22,"a wreck in a dug slope");
            Holes(x,z,20,"the gallery after the crash");
            yield return Reload(East,North,"a dug slope with a wreck");
        }

        // A trench from the beach into the sea, below its level all the way.
        static IEnumerator Shore()
        {
            Require(Look((e,n)=>Turf(e,n) is >.9f and <1.6f && Turf(e,n-14) is >-1.6f and <-.5f && Turf(e,n+14)>1.8f,
                out double x,out double z),"a beach");
            yield return Over(x,z);
            float turf=Turf(x,z);
            for(int i=0;i<10;i++) { Dig(x,-1.4,z-16+i*2.4,1.5f,new float3(0,0,2.4f),true); yield return null; }
            yield return Settle();
            Say($"beach at {turf:F1} m, sea bed {Turf(x,z-14):F1} m, trench {Top(x,z):F1} m, in the sea {Top(x,z-14):F1} m, dry pit here {OceanWorld.DryPit(x,z)}, there {OceanWorld.DryPit(x,z-14)}");
            yield return Shot("break-shore",x,z,new(12,6,-16),new(0,-1,-3),62);
            yield return Shot("break-shore-low",x,z,new(1,1.6f,12),new(0,-1.4f,-6),68);
            Holes(x,z,20,"a trench into the sea");
            yield return Fall("soil",0,70,8,60,(x,z+6));
            Ship("crash into a trench on the beach");
            yield return Rests("a dug beach");
            yield return Shot("break-shore-crash",x,z,new(26,14,-26),new(0,0,0),58);
            Holes(x,z,22,"a wreck on a dug beach");
            yield return Reload(x,z,"a dug beach with a wreck");
        }

        // Over the corner of four terrain tiles, then over the date line, where
        // the count of metres starts again and no tile ends.
        static IEnumerator Border()
        {
            const int side=IslandStream.Side;
            Require(Look((e,n)=>
            {
                e=Math.Round(e/side)*side; n=Math.Round(n/side)*side;
                float a=Turf(e,n);
                return a is >12 and <90 && math.abs(Turf(e+20,n)-a)<4 && math.abs(Turf(e,n+20)-a)<4 && math.abs(Turf(e-20,n)-a)<4 && math.abs(Turf(e,n-20)-a)<4;
            },out double x,out double z),"a level corner of four tiles");
            (x,z)=(Math.Round(x/side)*side,Math.Round(z/side)*side);
            yield return Over(x,z);
            float turf=Turf(x,z);
            for(int i=0;i<5;i++) { Dig(x-5+i*2,turf-1-i*.3,z-5+i*2,1.7f,new float3(2,0,2)); yield return null; }
            yield return Settle();
            yield return Shot("break-corner",x,z,new(13,8,-13),new(0,-1,0),60);
            Holes(x,z,18,"a pit over the corner of four tiles");
            yield return Fall("soil",0,80,8,60,(x+2,z));
            Holes(x,z,24,"a wreck over the corner of four tiles");
            yield return Shot("break-corner-crash",x,z,new(24,13,-24),new(0,0,0),58);
            yield return Reload(x,z,"the corner of four tiles");

            double noon=BinarySystem.Time;
            bool found=false;
            for(int i=0;i<60000 && !found;i++)
            {
                x=((int)(OceanWorld.SiteSeed(0,9091,i)&0xFFFF)-32768)*16;
                float a=Turf(x,Half-4);
                found=a is >12 and <120 && math.abs(Turf(x+16,Half-4)-a)<5 && math.abs(Turf(x,Half-24)-a)<5 && math.abs(Turf(x,-Half+20)-a)<5;
            }
            Require(found,"dry land on the date line");
            GroundLog.Reset();
            z=Half-1;
            game.Local.ManualEntry(x/OceanWorld.Radius,(Half-60)/OceanWorld.Radius,Turf(x,Half-4)+40,Vector3.zero);
            BinarySystem.Reset(noon+SolarSystem.Period/2);
            yield return Fair();
            turf=Turf(x,Half-1);
            Say($"date line at x {x:F0}, {turf:F1} m up, step in the ground across it {Turf(x,Half-.01)-Turf(x,-Half+.01):F2} m");
            string said=null;
            for(int i=0;i<6;i++)
            {
                double n=Half-6+i*2;
                var got=GroundJudge.Now(0,new GroundChange(GroundKind.Dig,x,turf-1.2,n>Half?n-2*Half:n,new float3(0,0,2),1.6f,0));
                said??=got.refusal;
            }
            Require(GroundLedger.Count==0 && said!=null,$"a digger at the date line hears '{said}'");
            Require(Dig(x,Turf(x,Half-64)-.8,Half-64,1.6f)>1,"64 metres before it he digs as anywhere");
            // A hull still ploughs across it.
            ImpactField.Lay(0,new GroundStroke(GroundStroke.Op.Furrow,0,x,Half-1,1.6f,3,Vector2.up,9,.3f,.5f,3));
            yield return Settle();
            Say($"furrow {Turf(x,Half-4)-OceanWorld.Height(x,Half-4):F2} m deep before the date line, {Turf(x,-Half+1)-OceanWorld.Height(x,-Half+1):F2} m behind it");
            yield return Shot("break-dateline",x,Half-1,new(11,7,-11),new(0,-1,0),60);
            Seam(x);
            BinarySystem.Reset(noon);
        }

        // Holes() counts from one place, and here the count starts again.
        static void Seam(double x)
        {
            Physics.SyncTransforms();
            var down=Quaternion.Inverse(game.Rotation)*Vector3.down;
            int open=0, off=0, rays=0;
            for(int j=-36;j<=36;j++)
            for(int i=-24;i<=24;i++)
            {
                double e=x+i/3.0+.071, n=Half+j/3.0+.053, wrapped=n>Half?n-2*Half:n;
                float top=OceanWorld.Height(e,wrapped), best=float.MaxValue;
                foreach(var hit in Physics.RaycastAll(Here(e,top+30,n),down,80,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    if(hit.collider.name=="Ocean island") best=math.min(best,hit.distance);
                rays++;
                if(best==float.MaxValue) { open++; continue; }
                float met=top+30-best, low=top, high=top;
                for(int side=0;side<8;side++)
                {
                    double q=n+.45*Math.Sin(side*Math.PI/4);
                    float near=OceanWorld.Height(e+.45*Math.Cos(side*Math.PI/4),q>Half?q-2*Half:q);
                    (low,high)=(math.min(low,near),math.max(high,near));
                }
                if(math.max(low-met,met-high)>.25f) off++;
            }
            Require(open==0 && off<rays*.01f,$"date line: {rays} rays, {open} through the ground, {off} more than 25 cm off");
        }

        // The same bite, the same heap and the same crash again and again.
        static IEnumerator Again()
        {
            var (x,z)=Soil();
            yield return Over(x,z);
            float turf=Turf(x,z);
            var clock=System.Diagnostics.Stopwatch.StartNew();
            float freed=0, worst=0, slowest=0;
            for(int i=0;i<100;i++)
            {
                // The cutter follows the floor down, as it does under a pilot who keeps looking there.
                bool answered=false;
                double asked=Time.realtimeSinceStartupAsDouble;
                GroundJudge.Ask(0,new GroundChange(GroundKind.Dig,x,Top(x,z)-.1,z,default,.8f,0),got=>{ freed+=got.Volume; answered=true; slowest=math.max(slowest,(float)(1000*(Time.realtimeSinceStartupAsDouble-asked))); });
                do { yield return null; worst=math.max(worst,Time.unscaledDeltaTime*1000); } while(!answered);
            }
            yield return Settle();
            Say($"100 bites in one place: {freed:F0} m3, {turf-Top(x,z):F1} m deep, {GroundLedger.Count} records, slowest answer {slowest:F0} ms, worst frame {worst:F0} ms, {clock.Elapsed.TotalSeconds:F0} s");
            yield return Shot("break-again-bites",x,z,new(7,6,-7),new(0,-3,0),60);
            Holes(x,z,12,"100 bites in one place");
            yield return Reload(x,z,"100 bites in one place");
            float poured=0;
            for(int i=0;i<100;i++)
            {
                poured+=GroundJudge.Now(0,GroundJudge.Heap(x,Top(x,z),z,.6f,0,0,0)).poured;
                if(i%4==3) yield return null;
            }
            yield return Settle();
            Say($"100 pours into it: {poured:F0} m3, top {Top(x,z)-turf:F1} m from turf, {GroundLedger.Count} records");
            Holes(x,z,14,"100 pours in one place");
            int hulls=ImpactField.Count, tools=GroundLedger.Count;
            worst=0;
            for(int i=0;i<100;i++)
            {
                clock.Restart();
                ImpactField.Lay(0,new GroundStroke(GroundStroke.Op.Furrow,0,x+.3*(i%5),z+.4*(i%7),1.4f,3,new Vector2(.6f,.8f),8,.4f,.5f,3));
                worst=math.max(worst,(float)clock.Elapsed.TotalMilliseconds);
                if(i%10==9) yield return Settle();
            }
            Say($"100 hulls in one place: {ImpactField.Count-hulls} hull strokes and {GroundLedger.Count-tools} cuts more, worst stroke {worst:F0} ms, {turf-Top(x,z):F1} m deep");
            yield return Shot("break-again-hulls",x,z,new(16,10,-16),new(0,-2,0),60);
            Holes(x,z,18,"100 hulls in one place");
            yield return Reload(x,z,"100 hulls in one place");
        }

        // A trench across a reef. Its walls show the ore, the scanner names it there
        // and nowhere else, and the cutter brings up the same.
        static IEnumerator Reef()
        {
            Require(OreSurvey.Find(0,"Iron",false,out var site),"a reef of iron comes out of the land");
            double x=site.x, z=site.z;
            yield return Over(x,z);
            var near=new List<Lode>();
            Strata.Near(0,x,z,30,near);
            var reef=near.Find(lode => lode.ore==Matter.Iron);
            var across=math.normalize(reef.normal.xz);
            var along=new float2(-across.y,across.x);
            float turf=Turf(x,z), rise=Turf(x-across.x*9+along.x*7,z-across.y*9+along.y*7)-turf+4;
            yield return Shot("break-ore-before",x,z,new(across.x*-9+along.x*7,rise,across.y*-9+along.y*7),new(0,0,0),60);
            float ore=0, all=0;
            var best=Matter.Air;
            for(int lift=0;lift<4;lift++)
            for(int side=-1;side<=1;side++)
            {
                double sx=x-across.x*7+along.x*side*1.6, sz=z-across.y*7+along.y*side*1.6;
                var got=GroundJudge.Now(0,new GroundChange(GroundKind.Dig,sx,turf-.4-lift*1.3,sz,new float3(across.x*14,0,across.y*14),1.5f));
                ore+=got.ore;
                all+=got.Volume;
                if(got.ore>0) best=got.best;
                yield return Settle();
            }
            Say($"trench across {reef.ore}, half {reef.half:F2} m, reach {reef.reach:F0} m, rise {reef.rise:F1}: {all:F0} m3, {ore:F1} m3 of it {best}");
            Require(ore>1 && best==Matter.Iron,"the cutter brings up the ore of the reef");
            int asked=0, named=0, agreed=0;
            var random=new System.Random(5);
            Physics.SyncTransforms();
            for(int i=0;i<1500;i++)
            {
                float t=(float)random.NextDouble()*12-6, down=(float)random.NextDouble()*3.6f+.3f;
                var from=Here(x+across.x*t,turf-down,z+across.y*t);
                var way=new Vector3((float)random.NextDouble()-.5f,(float)random.NextDouble()*.7f-.6f,(float)random.NextDouble()-.5f).normalized;
                if(!Physics.Raycast(from,way,out var hit,12) || !GroundBed.Terrain(hit.collider) || hit.collider.name=="Fractured basalt") continue;
                var at=game.Rotation*hit.point;
                double e=East+at.x, n=North+at.z;
                float y=(float)(game.Local.Position.y+at.y);
                if(!GroundLedger.TryField(e,n,out var field)) continue;
                var column=field.At(e,n);
                if(column.height-y<.6f) continue;
                Strata.Near(0,e,n,2,near);
                var bodies=new Unity.Collections.NativeArray<Lode>(near.ToArray(),Unity.Collections.Allocator.Temp);
                var truth=Lode.At(e,y-.1f,n,column.height,column.head,field.Evaluate(e,y-.1f,n,column).spoil,0,bodies,out _);
                bodies.Dispose();
                var read=Strata.Identify(0,e,n,y,out _);
                asked++;
                if(truth>=Matter.Quartz) named++;
                if(truth>=Matter.Quartz ? read==truth : read is Matter.Air or Matter.Rock) agreed++;
                else if(asked-agreed<6) Say($"the scanner reads {read} and the ground is {truth}, {column.height-y:F1} m down, rock from {column.height-column.head:F1} m");
            }
            Require(asked>300 && named>10 && named<asked && agreed==asked,$"the scanner agrees at {agreed} of {asked} places in the walls, {named} of them ore");
            // What the lens promises on the lip, the walls and the floor is what the judge pays there.
            int bare=0, covered=0, empty=0, wrong=0;
            for(int i=0;i<900;i++)
            {
                float t=(float)random.NextDouble()*18-9, up=i%2==0?1.6f:-(float)random.NextDouble()*3.6f-.3f;
                var from=Here(x+across.x*t,turf+up,z+across.y*t);
                var way=new Vector3((float)random.NextDouble()-.5f,(float)random.NextDouble()*.7f-(i%2==0?1:.6f),(float)random.NextDouble()-.5f).normalized;
                if(!Physics.Raycast(from,way,out var hit,12) || !GroundBed.Terrain(hit.collider) || hit.collider.name=="Fractured basalt") continue;
                var at=game.Rotation*hit.point;
                var face=new double3(East+at.x,game.Local.Position.y+at.y,North+at.z);
                float3 inward=game.Rotation*-hit.normal, sight=game.Rotation*way;
                var read=Strata.Lens(0,face,inward,sight,false,out _,out var to,out float? nearby);
                var start=face+(double3)(inward*.055f);
                var field=GroundLedger.FaceField(0,start.x,start.z);
                var column=field.At(start.x,start.z);
                var sample=field.Evaluate(start.x,(float)start.y,start.z,column);
                if(sample.distance>.035f) continue;
                Strata.Near(0,start.x,start.z,2,near);
                var bodies=new Unity.Collections.NativeArray<Lode>(near.ToArray(),Unity.Collections.Allocator.Temp);
                var truth=Lode.At(start.x,(float)start.y,start.z,column.height,column.head,sample.spoil,0,bodies,out _);
                bodies.Dispose();
                bool promised=read>=Matter.Quartz && nearby==null, here=promised && math.lengthsq(to)==0, right=here==(truth>=Matter.Quartz);
                if(promised)
                {
                    GroundJudge.Yield paid=default;
                    GroundJudge.Measure(0,new GroundChange(GroundKind.Dig,GroundForm.Round,start+(double3)to,default,.41f,0,0,only:read),got=>paid=got);
                    while(!GroundJudge.Idle) { GroundJudge.Tick(); yield return null; }
                    right&=paid.ore>0 && paid.best==read;
                    if(here) bare++; else covered++;
                }
                else empty++;
                if(!right && wrong++<6) Say($"the lens reads {read}, {math.length(to):F2} m away, and the face is {truth}, {column.height-start.y:F1} m down");
            }
            Require(bare>10 && covered>10 && empty>10 && wrong==0,$"the lens keeps its word, {bare} bare, {covered} covered, {empty} without ore, {wrong} wrong");
            yield return Shot("break-ore",x,z,new(across.x*-9+along.x*7,rise,across.y*-9+along.y*7),new(0,-2.5f,0),60);
            for(int side=-1;side<=1;side+=2)
                yield return Lit("break-ore-wall"+(side<0?"":"-other"),x,z,new(across.x*-4-along.x*side*1.2f,-2.2f,across.y*-4-along.y*side*1.2f),
                    new(along.x*side*2.6f,-3,along.y*side*2.6f),70);
            Holes(x,z,14,"a trench across a reef");
        }

        // A large site far away costs a frame here nothing.
        static IEnumerator Far()
        {
            var (x,z)=Soil();
            yield return Over(x,z);
            IEnumerator Measure(string label)
            {
                yield return Frames(120);
                DugGround.Peak=DugGround.Spent=0;
                DugGround.Frames=0;
                yield return Frames(600);
                Say($"{label}: ground work {DugGround.Spent/DugGround.Frames:F4} ms a frame, worst {DugGround.Peak:F2} ms, {GroundLedger.Current?.chunks.Count??0} chunks, {GroundLedger.Current?.stale.Count??0} columns wait for a survey");
                last=DugGround.Spent/DugGround.Frames;
            }
            yield return Measure("whole ground");
            var random=new System.Random(3);
            float turf=Turf(x,z);
            // A guest works out of sight, so nothing there is ever meshed here.
            double fx=x+1500;
            for(int i=0;i<900;i++)
            {
                double e=fx+random.NextDouble()*160, n=z+random.NextDouble()*160;
                GroundLedger.Submit(new GroundChange(GroundKind.Dig,e,Turf(e,n)-1.5,n,new float3(3,-1,2),1.6f));
                if(i%8==7) yield return null;
            }
            for(int i=0;i<3000 && (GroundLedger.Current.crowded.Count>0 || i<200);i++) yield return null;
            yield return Measure("900 strokes 1.5 km away");
            Require(last<.02,"a site out of sight costs nothing");
            game.Local.ManualEntry((fx+80)/OceanWorld.Radius,(z+80)/OceanWorld.Radius,Turf(fx+80,z+80)+40,Vector3.zero);
            for(int i=0;i<60;i++) game.weather.Simulate(game,.0001f);
            yield return Settle();
            Holes(fx+80,z+80,20,"a site that was dug out of sight");
            Require(GroundLedger.Current.stale.Count==0,"every column there has been surveyed on arrival");
        }
        static double last;

        // The steepest metre of ground from a place outwards, in degrees.
        static float Steepest(double x,double z,float reach)
        {
            float steep=0;
            for(int i=0;i<16;i++)
            for(float r=0;r<reach;r+=.25f)
            {
                double s=Math.Sin(i*Math.PI/8), k=Math.Cos(i*Math.PI/8);
                steep=math.max(steep,math.abs(OceanWorld.Height(x+s*(r+1),z+k*(r+1))-OceanWorld.Height(x+s*r,z+k*r)));
            }
            return math.degrees(math.atan(steep));
        }

        // Dry sand runs back after the tool. A cut from before the rule stands.
        static IEnumerator Sand()
        {
            Require(CrashChecks.Find("dune",1,out double x,out double z),"a dune");
            yield return Land(x,z);
            bool Fits(double e,double n,float reach)
            {
                for(int i=0;i<9;i++) if(!GroundMatter.Runs(1,e+reach*(i%3-1),n+reach*(i/3-1))) return false;
                return Steepest(e,n,3)<16;
            }
            (x,z)=(0,0);
            for(int i=0;i<900 && x==0;i++)
            {
                double turn=i*2.39996, far=30+i*.06;
                if(Fits(East+far*Math.Sin(turn),North+far*Math.Cos(turn),12)) (x,z)=(East+far*Math.Sin(turn),North+far*Math.Cos(turn));
            }
            Require(x!=0,"deep, fairly level sand beside the ship");
            Stand(game.transform,x,Surface(x,z)+.1,z);
            typeof(Inventory).GetField("equipped",Any).SetValue(game.Pack,Inventory.Tool.Mover);
            yield return Frames(10);
            Require(game.Pack.Held==Inventory.Tool.Mover,"the earth mover is in hand");
            Say($"seat {game.Seat}, outside {game.Outside}, ready {game.Cutter.Ready}, free {game.Cutter.Free}");
            typeof(Expedition).GetField("yaw",Any).SetValue(game,0f);
            typeof(Expedition).GetField("pitch",Any).SetValue(game,38f);
            yield return Frames(40);
            var way=game.Rotation*Vector3.forward;
            var old=new GroundChange(GroundKind.Dig,GroundForm.Round,new double3(x-way.x*7,Turf(x-way.x*7,z-way.z*7)-.5,z-way.z*7),new float3(0,-.7f,0),.8f,0,0);
            // Before sand ran, only the radius occupied the girth of a round cut.
            using(var bytes=new System.IO.MemoryStream())
            {
                using var writer=new System.IO.BinaryWriter(bytes);
                old.Write(writer);
                bytes.Position=GroundChange.Bytes-7;
                writer.Write((ushort)80);
                bytes.Position=0;
                using var reader=new System.IO.BinaryReader(bytes);
                Require(GroundChange.Read(reader,out old),"read the unmarked round cut");
            }
            GroundJudge.Now(1,old);
            yield return Settle();
            Say($"a cut without the mark stands at {Steepest(old.X,old.Z,2):F0} degrees");
            Require(!old.Slides && GroundLedger.Current.ops[^1].side==0 && Steepest(old.X,old.Z,2)>50,"a cut from an old save keeps its walls");
            int before=GroundLedger.Count;
            void Button(bool down)
            {
                var state=new UnityEngine.InputSystem.LowLevel.MouseState();
                InputSystem.QueueStateEvent(Mouse.current,down?state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left):state);
                InputSystem.Update();
            }
            Button(true);
            for(int i=0;i<150;i++) yield return null;
            float worst=0, start=Time.time, deepest=float.MaxValue;
            double px=GroundLedger.Current.ops[^1].x, pz=GroundLedger.Current.ops[^1].z;
            Button(false);
            deepest=Top(px,pz);
            for(int i=0;i<200 && (i<3 || GroundLedger.Shown(1)>0 || !GroundJudge.Idle);i++) { yield return null; }
            Require(Top(px,pz)<deepest+.05f,"the sand under the hand does not jump back when he lets go");
            bool ran=GroundLedger.Count>before && GroundLedger.Log(1)[^1].Slides;
            Require(ran,$"the tool wrote {GroundLedger.Count-before} strokes that slide");
            if(!ran) { Say($"doing {game.Cutter.Doing}, says '{game.Message}'"); yield break; }
            var last=GroundLedger.Log(1)[^1];
            double hx=last.X, hz=last.Z;
            var eye=new Vector3(-way.z*4.2f-way.x*3,2.3f,way.x*4.2f-way.z*3);
            var hiss=GameObject.Find("Running sand").GetComponent<AudioSource>();
            float loudest=0;
            for(int part=0;part<3;part++)
            {
                for(int i=0;i<16;i++) { yield return null; worst=Mathf.Max(worst,Time.unscaledDeltaTime*1000); if(hiss.isPlaying) loudest=Mathf.Max(loudest,hiss.volume); }
                Say($"the sand hisses at {hiss.volume:F3}, pitch {hiss.pitch:F2}, open to {hiss.GetComponent<AudioLowPassFilter>().cutoffFrequency:F0} Hz, {(hiss.transform.position-game.eyes.transform.position).magnitude:F1} m away");
                Say($"{Time.time-GroundLedger.Current.born[^1]:F2} s after the last record, {Time.time-start:F2} s after the button, the bank stands at {Steepest(hx,hz,6):F0} degrees, hole {Turf(hx,hz)-Top(hx,hz):F2} m");
                // What the pilot sees, with the game running, or no grain would move.
                Type.GetType("Heliopause.LookViews,Assembly-CSharp-Editor").GetMethod("Save",Any).Invoke(null,new object[]{"break-sand-run-"+part});
                var stream=typeof(GroundTool).GetField("stream",Any).GetValue(game.Cutter);
                Say($"{typeof(GroundStream).GetProperty("Count",Any).GetValue(stream)} grains on their way");
            }
            while(Time.time-start<2.2f) yield return null;
            yield return Settle();
            for(float until=Time.time+1;Time.time<until;) yield return null;
            Require(loudest>.12f && !hiss.isPlaying,$"running sand is heard, at most at {loudest:F3}, and falls silent");
            float rest=Steepest(hx,hz,6);
            Say($"at rest {rest:F0} degrees, {Turf(hx,hz)-Top(hx,hz):F2} m deep, bank {GroundLedger.Current.ops[^1].side:F1} m, canister {game.Cutter.Hopper:F1} m3, worst frame {worst:F0} ms");
            yield return Shot("break-sand",hx,hz,eye,new(0,-.7f,0),58);
            Require(rest is >28 and <41,"the hole has run back to the angle of rest of dry sand");
            Require(Steepest(old.X,old.Z,2)>50 || Math.Abs(old.X-hx)+Math.Abs(old.Z-hz)<7,"the old cut has not moved");
            Holes(hx,hz,12,"a hole in dry sand");
            // Keep the new cuts in the same save and guest replay as the old one.
            var trench=new GroundChange(GroundKind.Dig,GroundForm.Ramp,new double3(x-9,Turf(x-9,z)-2.7,z),
                new float3(0,.4f,3),.8f,GroundField.Slanted(.12f),0);
            var plane=new GroundChange(GroundKind.Dig,GroundForm.Plane,new double3(x+9,Turf(x+9,z)-2,z),
                new float3(0,0,2),1,0,0);
            var hull=new GroundChange(GroundKind.Dig,x+8,Turf(x+8,z-9)-1,z-9,default,1,level:true);
            foreach(var cut in new[]{trench,plane,hull})
                Require(cut.Slides && GroundLedger.Submit(1,cut),"a new cut carries the sand mark");
            yield return Settle();
            foreach(var cut in new[]{trench,plane,hull})
            {
                float angle=Steepest(cut.X,cut.Z,3);
                Say($"{cut.Form} in sand rests at {angle:F1} degrees");
                Require(angle is >28 and <41,"a sand bank rests near 34 degrees");
            }
            Require(math.abs(Top(trench.X,trench.Z)-trench.Y)<.1f,"the passage opens to the sky down to its floor");
            yield return Shot("break-sand-trench",trench.X,trench.Z,new(5,3,-6),new(0,-1,1),62);
            yield return Reload(hx,hz,"cuts in dry sand");
            // A guest sees his own stroke first and gets the record later, one after the other.
            var host=GroundDigest.Of(hx,hz);
            var order=new List<GroundRecord>(GroundLog.Order);
            GroundLog.Reset();
            foreach(var record in order)
            {
                GroundLedger.Show(1,new List<GroundChange>{record.Change});
                yield return Frames(6);
                GroundLog.Take(record);
                yield return Frames(3);
            }
            yield return Settle();
            Require(host==GroundDigest.Of(hx,hz),"a guest who has watched every stroke stands on the same ground to the last bit");
            // The steepest flank around, for the eye. The ledges of rock there stand off from the
            // surface that Holes compares with, before anybody has dug as well.
            double e=0, n=0;
            float slope=0;
            for(int i=0;i<4900;i++)
            {
                double a=hx+60+i%70*5, b=hz-175+i/70*5, d=1.5;
                if(!GroundMatter.Runs(1,a,b)) continue;
                float dx=Turf(a+d,b)-Turf(a-d,b), dz=Turf(a,b+d)-Turf(a,b-d), now=math.degrees(math.atan(math.length(new float2(dx,dz))/3));
                if(now>slope) (slope,e,n)=(now,a,b);
            }
            game.Local.ManualEntry((e-60)/OceanWorld.Radius,n/OceanWorld.Radius,Turf(e,n)+60,Vector3.zero);
            yield return Frames(90);
            Stand(game.transform,e-7,Surface(e-7,n)+.1,n);
            yield return Settle();
            for(int i=0;i<3;i++)
                GroundJudge.Now(1,new GroundChange(GroundKind.Dig,GroundForm.Round,new double3(e,Turf(e,n)-.4-i,n),new float3(0,-1,0),.8f,GroundChange.Runs,0));
            yield return Settle();
            Say($"on a flank of {slope:F0} degrees the bank reaches {GroundLedger.Current.ops[^1].side:F1} m, steepest metre {Steepest(e,n,13):F0} degrees");
            Require(GroundLedger.Current.ops[^1].side<=GroundField.Far,"the bank on a steep flank has an end");
            yield return Shot("break-sand-flank",e,n,new(9,9,-9),new(0,-.5f,0),66);
        }

        // Sand, clay and rock beside one landing, each taken by the hose for the same time.
        // What it shows differs. Metres in a second and cubic metres in the canister do not:
        // the numbers below were measured before the hose told the three apart.
        static IEnumerator Stuffs()
        {
            const int w=1;
            Require(CrashChecks.Find("dune",w,out double dx,out double dz),"a dune");
            var names=new[]{"sand","clay","rock"};
            // Cubic metres in two seconds and mean metres in a second, from the game before. It strays
            // up to 5 percent from itself, by the frame in which a new mesh arrives.
            var known=new (float volume,float speed)[]{ (32.8475f,.95f), (5.8075f,.5365f), (1.3450f,.34f) };
            var spots=new (double x,double z,bool set)[3];
            float Bare(double e,double n) => OceanWorld.IntactHeight(w,e,n,0);
            void Search(double e,double n)
            {
                Array.Clear(spots,0,3);
                for(int i=0;i<300 && !(spots[0].set && spots[1].set && spots[2].set);i++)
                {
                    double turn=i*2.39996, far=26+i, a=Math.Round(e+far*Math.Sin(turn)), b=Math.Round(n+far*Math.Cos(turn));
                    var (share,loose)=OceanWorld.SandAt(w,a,b);
                    float thick=Strata.Layers(w,a,b).y;
                    int kind=loose>.7f?0:share>.02f?-1:thick>1.1f?1:thick<.5f?2:-1;
                    if(kind<0 || spots[kind].set || Math.Abs(Bare(a+2,b)-Bare(a-2,b))>1 || Math.Abs(Bare(a,b+2)-Bare(a,b-2))>1) continue;
                    spots[kind]=(a,b,true);
                }
            }
            // The edge of the sand sea has all three. Walk out of it and halve the last step.
            int most=0;
            double ex=dx, ez=dz;
            for(int k=0;k<12 && most<3;k++)
            {
                double sine=Math.Sin(k*Math.PI/6), cosine=Math.Cos(k*Math.PI/6), near=0, far=0;
                float Share(double r) => OceanWorld.SandAt(w,dx+r*sine,dz+r*cosine).share;
                while(far<120000 && Share(far)>.5f) far+=400;
                if(far>=120000) continue;
                near=far-400;
                for(int i=0;i<10;i++) { double half=(near+far)*.5; if(Share(half)>.5f) near=half; else far=half; }
                for(int step=-1;step<=8;step++)
                {
                    double r=far+step*150;
                    Search(dx+r*sine,dz+r*cosine);
                    int n=0;
                    foreach(var spot in spots) if(spot.set) n++;
                    if(n>most) (most,ex,ez)=(n,dx+r*sine,dz+r*cosine);
                }
                Say($"edge of the sand {far:F0} m out at {30*k} degrees, {most} grounds together");
            }
            yield return Land(ex,ez);
            Search(East,North);
            Say($"sand {spots[0]}, clay {spots[1]}, rock {spots[2]} round {East:F0}, {North:F0}");
            typeof(Inventory).GetField("equipped",Any).SetValue(game.Pack,Inventory.Tool.Mover);
            if(Mouse.current==null) InputSystem.AddDevice<Mouse>().MakeCurrent();
            void Button(bool down)
            {
                var state=new UnityEngine.InputSystem.LowLevel.MouseState();
                InputSystem.QueueStateEvent(Mouse.current,down?state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left):state);
                InputSystem.Update();
            }
            float pace=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/60;
            var speed=typeof(GroundTool).GetMethod("Speed",Any);
            for(int kind=2;kind>=0;kind--)
            {
                string name=names[kind];
                if(!spots[kind].set)
                {
                    // Not all of them round one landing, so go to the next dune.
                    Time.captureDeltaTime=pace;
                    yield return Land(dx,dz);
                    Search(East,North);
                    Time.captureDeltaTime=1f/60;
                }
                Require(spots[kind].set,name+" near a landing");
                if(!spots[kind].set) continue;
                var (x,z,_)=spots[kind];
                spots[kind].set=false;
                float thick=Strata.Layers(w,x,z).y;
                // Down to the pale clay, which lies in the lower half of the soil.
                // Bare rock lies under a little earth as well.
                if(name!="sand") for(int i=-1;i<=1;i++)
                    GroundJudge.Now(w,new GroundChange(GroundKind.Dig,x+i,Turf(x,z)-(name=="clay"?.55*thick:thick+.35)+1,z+.5,new float3(0,0,1.5f),1));
                Stand(game.transform,x,Surface(x,z-1.7)+.1,z-1.7);
                typeof(Expedition).GetField("yaw",Any).SetValue(game,0f);
                typeof(Expedition).GetField("pitch",Any).SetValue(game,42f);
                yield return Settle();
                yield return Frames(60);
                Require(game.Cutter.Ready,"the soil hose is in hand");
                float before=game.Cutter.Hopper, fast=0;
                Button(true);
                for(int i=0;i<120;i++)
                {
                    typeof(Expedition).GetField("yaw",Any).SetValue(game,24*Mathf.Sin(i*.05f));
                    yield return null;
                    // The next frame aims at the mesh of this one. Wait for it with the clock all but
                    // still, or the workers decide how much ground is taken. Running sand never rests, so there is an end.
                    Time.captureDeltaTime=1e-6f;
                    for(int n=0;n<40 && (n<2 || !DugGround.Idle || !GroundJudge.Idle);n++) yield return null;
                    Time.captureDeltaTime=1f/60;
                    fast+=(float)speed.Invoke(game.Cutter,new object[]{.8f})/120;
                    if(i is 24 or 34 or 44) Type.GetType("Heliopause.LookViews,Assembly-CSharp-Editor").GetMethod("Save",Any).Invoke(null,new object[]{$"stuff-{name}-{i}"});
                    if(i%20==19) Say($"{name} at {i}: {typeof(GroundTool).GetProperty("Stuff",Any)?.GetValue(game.Cutter)} rock {game.Cutter.Hard:F2}");
                }
                Button(false);
                for(int i=0;i<200 && (i<3 || GroundLedger.Shown(w)>0 || !GroundJudge.Idle);i++) yield return null;
                yield return Frames(10);
                Say($"STUFF {name} at {x:F0}, {z:F0}, {thick:F2} m of soil: {game.Cutter.Hopper-before:F4} m3 in 2 s, {fast:F4} m/s");
                Require(Mathf.Abs((game.Cutter.Hopper-before)/known[kind].volume-1)<.06f && Mathf.Abs(fast/known[kind].speed-1)<.02f,
                    $"{name} gives as much in as much time as before the hose told grounds apart");
            }
            Time.captureDeltaTime=pace;
        }

        internal static void OreChoice()
        {
            GroundTool.Choice pick=default;
            Require(pick.ore==Matter.Air,"no ore leaves the beam quiet");
            Require(!pick.Offer(Matter.Soil,1) && pick.ore==Matter.Air,"earth in front hides ore");
            var view=Vector3.forward;
            Vector3 Turn(float degrees) => Quaternion.AngleAxis(degrees,Vector3.up)*view;
            Require(!GroundTool.InSight(Turn(18),view,false) && GroundTool.InSight(Turn(18),view,true),
                "a small turn keeps a hold without taking another");
            Require(!GroundTool.InSight(Turn(30),view,true) && !GroundTool.InSight(view*7,view,true),
                "turning away or stepping out of reach drops a hold");
            pick.Offer(Matter.Iron,1);
            Require(!pick.Offer(Matter.Copper,1) && pick.ore==Matter.Iron,"the first of two equal faces wins");
            Require(pick.Offer(Matter.Quartz,.5f),"nearer bare ore wins");
            pick=default; // Fresh first hits after another pilot removed the quartz.
            pick.Offer(Matter.Air,.5f);
            Require(pick.Offer(Matter.Iron,1) && pick.ore==Matter.Iron,"a missing piece gives way to the next face");
        }

        // Find today's banded iron, then clear a small patch of cover
        // with the ordinary soil brush to leave a face beside intact earth.
        static IEnumerator Iron(bool film=false,bool cost=false)
        {
            OreChoice();
            if(!OreSurvey.Find(0,"Iron",false,out var site,true)) throw new InvalidOperationException("No iron berth");
            yield return Land(site.berth);
            double x=site.x,z=site.z;
            float turf=Turf(x,z);
            var column=GroundLedger.FaceField(0,x,z).At(x,z);
            var at=new double3(x,column.height+.25,z);
            GroundJudge.Now(0,new GroundChange(GroundKind.Dig,GroundForm.Round,at,new float3(0,column.head-column.height-.3f,0),1.15f,0,0,only:Matter.Soil));
            typeof(Inventory).GetField("equipped",Any).SetValue(game.Pack,Inventory.Tool.Mover);
            yield return Frames(120);
            var eye=game.eyes.transform;
            float best=float.MaxValue, yaw=0, pitch=0;
            for(int turn=0;turn<8 && best==float.MaxValue;turn++)
            {
                double sx=x+2.35*Math.Sin(turn*.7854), sz=z-2.35*Math.Cos(turn*.7854);
                Stand(game.transform,sx,Surface(sx,sz)+.12,sz);
                yield return Frames(35);
                var middle=Here(x,turf,z);
                for(int y=-180;y<180;y+=2)
                for(int p=6;p<=68;p+=2)
                {
                    var way=game.Feet.Facing(y)*Quaternion.Euler(p,0,0)*Vector3.forward;
                    if(!Physics.Raycast(eye.position,way,out var hit,GroundTool.Range,Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore) || !GroundBed.Terrain(hit.collider)) continue;
                    var offset=game.Rotation*(hit.point-hit.normal*.055f);
                    double e=East+offset.x,n=North+offset.z;
                    var c=GroundLedger.FaceField(0,e,n).At(e,n);
                    float h=game.Local.Position.y+offset.y;
                    bool block=GroundStream.Iron(hit);
                    if(block) h=Mathf.Min(h,c.head-.055f);
                    var body=(Lode)site.lode;
                    if(h>c.head || !body.Holds(new float3((float)(e-body.x),h-body.y,(float)(n-body.z)),c.height-h)) continue;
                    float score=Vector3.Distance(hit.point,middle)+Mathf.Abs(p-30)*.03f+(block?0:2);
                    if(score<best) (best,yaw,pitch)=(score,y,p);
                }
            }
            if(best==float.MaxValue) throw new InvalidOperationException($"No iron from {game.transform.position} at {East}, {North}");
            Say($"CHIPS aim {yaw} {pitch} feet {game.transform.position}");
            typeof(Expedition).GetField("yaw",Any).SetValue(game,yaw);
            typeof(Expedition).GetField("pitch",Any).SetValue(game,pitch);
            float pace=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/60;
            yield return Frames(60);
            if(Mouse.current==null) InputSystem.AddDevice<Mouse>().MakeCurrent();
            if(cost)
            {
                yield return OreCost();
                Time.captureDeltaTime=pace;
                yield break;
            }
            if(film)
            {
                yield return OreFilm(yaw,pitch);
                Time.captureDeltaTime=pace;
                yield break;
            }
            InputSystem.QueueStateEvent(Mouse.current,new MouseState().WithButton(MouseButton.Left));
            InputSystem.Update();
            yield return Frames(30);
            Say($"Iron at {East:F0}, {North:F0}, feet {game.transform.position}, yaw {yaw}, pitch {pitch}, {game.Cutter.Stream.Count} grains");
            Require(game.Cutter.Mining.Active || game.Cutter.Mining.Serial>0,
                "taking chips from banded iron");
            Type.GetType("Heliopause.LookViews,Assembly-CSharp-Editor").GetMethod("Save",Any).Invoke(null,new object[]{"hose-iron"});
            InputSystem.QueueStateEvent(Mouse.current,new MouseState());
            InputSystem.Update();
            Time.captureDeltaTime=pace;
        }

        static IEnumerator OreCost()
        {
            int start=game.Pack.Store.Holds(Stuff.Item(Matter.Iron));
            for(int pass=0;pass<2;pass++)
            {
                var times=new List<float>();
                int first=-1;
                if(pass==1)
                {
                    InputSystem.QueueStateEvent(Mouse.current,new MouseState().WithButton(MouseButton.Left));
                    InputSystem.Update();
                }
                var timer=System.Diagnostics.Stopwatch.StartNew();
                for(int i=1;i<=180;i++)
                {
                    yield return null;
                    times.Add((float)timer.Elapsed.TotalMilliseconds);
                    timer.Restart();
                    if(first<0 && game.Pack.Store.Holds(Stuff.Item(Matter.Iron))>start) first=i;
                }
                times.Sort();
                Say($"CHIPCOST held {pass} first {first}/60 s frames median {times[90]:F2} p95 {times[170]:F2} ms, records {GroundLedger.Count}");
            }
            InputSystem.QueueStateEvent(Mouse.current,new MouseState());
            InputSystem.Update();
            yield return Frames(30);
            // A compact iron sheet, fully inside the old brush. The first
            // world's natural iron sheets run to tens of metres per axis.
            Strata.ChipSample(East+160,North+160);
        }

        static IEnumerator OreFilm(float yaw,float pitch)
        {
            var editor=Type.GetType("Heliopause.LookViews,Assembly-CSharp-Editor");
            var grab=(Action<Texture2D>)editor.GetMethod("Grab",Any,null,new[]{typeof(Texture2D)},null).CreateDelegate(typeof(Action<Texture2D>));
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using var film=System.IO.File.Create(System.IO.Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK"),"chips.mjpg"));
            Time.captureDeltaTime=1f/30;
            bool held=false;
            int first=game.Pack.Store.Holds(Stuff.Item(Matter.Iron));
            float found=-1;
            var eye=game.eyes.transform;
            float other=yaw, slope=pitch;
            void Frame(float t)
            {
                if(t==4)
                {
                    float best=float.MaxValue;
                    for(int y=(int)yaw-42;y<=yaw+42;y+=2)
                    for(int p=8;p<=50;p+=2)
                    {
                        var way=game.Feet.Facing(y)*Quaternion.Euler(p,0,0)*Vector3.forward;
                        if(!Physics.Raycast(eye.position,way,out var hit,GroundTool.Range,Physics.DefaultRaycastLayers,
                            QueryTriggerInteraction.Ignore) || !GroundStream.Iron(hit)) continue;
                        float score=Mathf.Abs(y-yaw)+Mathf.Abs(p-pitch)+hit.distance;
                        if(score<best) (best,other,slope)=(score,y,p);
                    }
                }
                float down=Mathf.SmoothStep(0,1,(t-1.6f)/.65f), back=Mathf.SmoothStep(0,1,(t-4)/.75f);
                typeof(Expedition).GetField("yaw",Any).SetValue(game,Mathf.Lerp(yaw,other,back));
                typeof(Expedition).GetField("pitch",Any).SetValue(game,Mathf.Lerp(pitch+down*21,slope,back));
                bool dig=t is >=.4f and <1.5f or >=2.25f and <3.95f or >=4.8f and <6.6f;
                if(dig!=held)
                {
                    held=dig;
                    InputSystem.QueueStateEvent(Mouse.current,dig?new MouseState().WithButton(MouseButton.Left):new MouseState());
                    InputSystem.Update();
                }
                var m=game.Cutter.Mining;
                if(found<0 && game.Pack.Store.Holds(Stuff.Item(Matter.Iron))>first) found=t-.4f;
                if(Mathf.RoundToInt(30*t)%6==0) Say($"CHIPS {t:F2} {m.Ore} aimed {m.Aimed} active {m.Active} spent {m.Spent} serial {m.Serial} radius {m.PieceRadius:F3} first {found:F2} hopper {game.Cutter.Hopper:F3}");
                grab(image);
                var frame=image.EncodeToJPG(90);
                film.Write(frame,0,frame.Length);
            }
            yield return (IEnumerator)editor.GetMethod("Minute",Any).Invoke(null,new object[]{"chips",7.5f,(Action<float>)Frame});
            UnityEngine.Object.Destroy(image);
        }

        internal static IEnumerator Visit(Expedition expedition,string wanted,CrashChecks.Camera photograph)
        {
            game=expedition;
            shot=photograph;
            failed=false;
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            if(wanted=="dig-break-chipcost") yield return Iron(false,true);
            if(wanted=="dig-break-chips") yield return Iron(true);
            if(wanted=="dig-break-iron") yield return Iron();
            foreach(var (name,run) in new (string,Func<IEnumerator>)[]{ ("park",Park), ("low",Low), ("sites",Sites), ("renew",Renew), ("ramp",Ramp), ("trike",Trike), ("tunnel",Tunnel), ("slope",Slope),
                ("shore",Shore), ("border",Border), ("again",Again), ("ore",Reef), ("far",Far), ("sand",Sand), ("stuff",Stuffs) })
            {
                if(wanted!="dig-break" && Array.IndexOf(wanted.Split('-'),name)<0) continue;
                Say($"=== {name}");
                yield return run();
            }
            if(failed) throw new InvalidOperationException("Some ground check failed, see above");
        }
    }
}

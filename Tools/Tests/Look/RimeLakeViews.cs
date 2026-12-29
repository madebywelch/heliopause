using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // The living lakes of Rime from above: a count over the whole belt, the same
        // answers across the seam of longitude, and one end of a lake by day and by night.
        [LookView("rime-tide")]
        static IEnumerator RimeTide(Vector3 spot,Vector3 light) => RimeLake(spot,light);

        [LookView("rime-night")]
        static IEnumerator RimeNight(Vector3 spot,Vector3 light) => RimeLake(spot,light);

        [LookView("rime-bell")]
        static IEnumerator RimeBellStudy(Vector3 spot,Vector3 light) => RimeLake(spot,light);

        [LookView("rime-pit")]
        static IEnumerator RimePitStudy(Vector3 spot,Vector3 light) => RimeLake(spot,light);

        [LookView("rime-lake")]
        static IEnumerator RimeLake(Vector3 spot,Vector3 light)
        {
            deadline+=2400;
            Helmet(false);
            game.enabled=false;
            Time.timeScale=1;
            Time.captureDeltaTime=1f/30;
            OceanWorld.World=LifeLake.Home;
            Set("InOrbit",false);
            double globe=OceanWorld.Radius;
            int rows=LifeLake.Rows,blocks=0,chains=0,count=0,warm=0,inside=0,land=0;
            double slowest=0;
            var clock=System.Diagnostics.Stopwatch.StartNew();
            LifeLake shown=null;
            double closest=double.PositiveInfinity;
            var way=new List<float>();
            // Every eleventh block, and all of them where most ships come down.
            for(int i=-230;i<230;i++)
            for(int j=(i+230)%11;j<rows;j+=11)
            {
                double e=(i+.5)*5656,n=ImpactField.Wrap(LifeLake.Home,(j+.5)*2*Math.PI*globe/rows);
                if(Mathf.Abs(WorldClimate.Slant(3,OceanWorld.PointOn(3,e/globe,n/globe)))<.34202f)
                {
                    inside++;
                    if(LifeLake.WarmRock(e,n))
                    {
                        warm++;
                        float y=OceanWorld.IntactHeight(e,n);
                        if(y>5 && WorldClimate.Zone(3,e/globe,n/globe,y).Celsius is >=-52 and <=-35) land++;
                    }
                }
                double start=clock.Elapsed.TotalMilliseconds;
                var chain=LifeLake.ChainAt(i,j);
                slowest=Math.Max(slowest,clock.Elapsed.TotalMilliseconds-start);
                blocks++;
                if(chain.Length==0) continue;
                chains++;
                count+=chain.Length;
                foreach(var lake in chain)
                {
                    way.Add(lake.Width);
                    if(lake.Width<300 || lake.Width>1000 || lake.Mouths.Length is <16 or >20 || lake.Water-lake.Bed<12) throw new InvalidOperationException($"Lake out of measure at {lake.East},{lake.North}");
                    for(int k=1;k<lake.Mouths.Length;k++)
                    {
                        var a=lake.Mouths[k-1]; var b=lake.Mouths[k];
                        if(a.Set!=b.Set) continue;
                        double d=Math.Sqrt((a.East-b.East)*(a.East-b.East)+Math.Pow(ImpactField.Wrap(3,a.North-b.North),2));
                        if(d is <19 or >121) throw new InvalidOperationException($"Mouths {d} m apart at {a.East},{a.North}");
                    }
                    // Near the middle of the chart, where most ships come down.
                    double far=lake.East*lake.East+lake.North*lake.North;
                    if(lake.Width is >350 and <600 && far<closest) (closest,shown)=(far,lake);
                }
            }
            Debug.Log($"LOOK rime-lake census {blocks} blocks, {warm} of {inside} in the belt warm, {chains} chains, {count} lakes, {warm*32f/Mathf.Max(1,count):F1} km2 of warm rock each, {land*32f/Mathf.Max(1,count):F1} of warm land, widths {way.Min():F0} to {way.Max():F0} mean {way.Average():F0}, {clock.ElapsedMilliseconds} ms, slowest block {slowest:F1}");
            // One place asked for from either side of the seam.
            int across=0;
            var one=new List<LifeLake>(); var two=new List<LifeLake>();
            double turn=2*Math.PI*globe;
            for(double e=-52*globe*Math.PI/180;e<-10*globe*Math.PI/180;e+=4000)
            {
                LifeLake.Around(e,.5*turn-900,4000,one);
                LifeLake.Around(e,-.5*turn-900,4000,two);
                if(one.Count!=two.Count) throw new InvalidOperationException($"{one.Count} against {two.Count} lakes at the seam, east {e}");
                foreach(var lake in one) if(!two.Contains(lake)) throw new InvalidOperationException($"Another lake across the seam at {lake.East},{lake.North}");
                across+=one.Count;
            }
            Debug.Log($"LOOK rime-lake seam: {across} lakes found from both sides");
            if(shown==null) throw new InvalidOperationException("No lake");
            // A second visit starts with nothing remembered.
            ((System.Collections.IDictionary)typeof(LifeLake).GetField("known",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).GetValue(null)).Clear();
            var again=LifeLake.Nearest(shown.Mouths[0].East,shown.Mouths[0].North+turn,50,out _);
            if(again==null || again==shown || !again.Mouths.SequenceEqual(shown.Mouths)) throw new InvalidOperationException("A second visit finds other mouths");

            // Which way Lumen goes, from the ephemeris.
            LifeLake.Mouth open=default,tower=default;
            foreach(var m in shown.Mouths) if(m.Set) { if(m.Tower) tower=m; else open=m; }
            {
                var up=Orbit.Radial(shown.East/globe,shown.North/globe);
                Unity.Mathematics.double3 Sky(double t) => Unity.Mathematics.math.normalize(BinarySystem.Separation(3,2,t));
                double a=shown.East/globe,b=shown.North/globe;
                var eastward=new Unity.Mathematics.double3(Math.Cos(a),-Math.Sin(a)*Math.Cos(b),-Math.Sin(a)*Math.Sin(b));
                var northward=new Unity.Mathematics.double3(0,-Math.Sin(b),Math.Cos(b));
                double best=-1,when=0;
                for(double t=0;t<130000;t+=300) if(Unity.Mathematics.math.dot(Sky(t),up)>best) (best,when)=(Unity.Mathematics.math.dot(Sky(t),up),t);
                var move=Sky(when+300)-Sky(when);
                var level=new Vector2((float)Unity.Mathematics.math.dot(move,eastward),(float)Unity.Mathematics.math.dot(move,northward)).normalized;
                Debug.Log($"LOOK rime-lake Lumen climbs to {Math.Asin(best)*180/Math.PI:F0} degrees and goes {level}, the set end lies {shown.Way}, {Vector2.Angle(level,shown.Way):F1} degrees apart");
                if(Vector2.Angle(level,shown.Way)>25) throw new InvalidOperationException("The ends do not lie along Lumen's path");
            }
            Debug.Log(FormattableString.Invariant($"LOOK rime-lake seed {OceanWorld.Seed(3)}, centre {shown.East:F2}, {shown.North:F2}, width {shown.Width:F1}, way {shown.Way.x:F4}, {shown.Way.y:F4}, ice {shown.Ice:F1}, water {shown.Water:F1}, bed {shown.Bed:F1}"));
            foreach(var m in shown.Mouths) Debug.Log(FormattableString.Invariant($"LOOK rime-lake {(m.Set?"set":"rise")} {m.Index} {(m.Tower?"tower":"open")} {m.East:F2}, {m.North:F2} at {m.Height:F2}"));

            void Land(LifeLake.Mouth m,float up)
            {
                // Beside the crack, out on the shore.
                double e=m.East+(shown.Way.x*34+m.Along.x*14),n=m.North+(shown.Way.y*34+m.Along.y*14);
                game.Local.ManualEntry(e/globe,n/globe,OceanWorld.IntactHeight(e,n)-LandingGear.Feet[0].y+up,Vector3.zero);
                game.StopTurn(Quaternion.identity);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            }
            IEnumerator Picture(string name,LifeLake.Mouth m,Vector2 from,float high,float aim,float fov,int settle=60,float lift=.1f,bool still=false)
            {
                Vector3 At(Vector2 p,float y) => Place(m.East+p.x,m.North+p.y,LifeLake.Floor(m.East+p.x,m.North+p.y)+y);
                var eye=At(from,high);
                var target=At(from.normalized*-aim,lift);
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                game.eyes.fieldOfView=fov;
                for(int i=0;i<settle || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    BinarySystem.Advance(1d/30);
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Simulate(game,1f/30);
                    if(still)
                    {
                        object air=game.weather.LocalAir.Conditions;
                        typeof(Squall.FrontReading).GetField("SurfaceWind").SetValue(air,Vector3.right*.5f);
                        typeof(Squall).GetProperty("Conditions").SetValue(game.weather.LocalAir,air);
                    }
                    game.Fauna.Tick(1f/30);
                    yield return Frames(1);
                }
                Save(name);
                Debug.Log($"LOOK {name} {WorldClimate.Celsius(3,m.East/globe,m.North/globe,m.Height,m.Height,BinarySystem.Time):F1} C, sun {game.Sun.Direction.y:F2}");
            }
            var day=WorldClimate.DayAt(3,open.East/globe,open.North/globe,open.Height,0);
            double noon=0,morning=double.NaN;
            for(double t=0;t<day.Length;t+=day.Length/400)
            {
                if(day.At(t)>day.At(noon)) noon=t;
                if(day.Sun(t)>.35f && !(day.At(t)>=day.At(morning))) morning=t;
            }
            var inward=-shown.Way;
            if(Wanted("rime-tide"))
            {
                // Follow successive turns until both peaks are in daylight.
                var outgoing=shown.Tide(0);
                for(int i=0;i<64;i++)
                {
                    outgoing=shown.Tide(outgoing.Turn+1);
                    if(outgoing.SetOut && day.Sun(outgoing.Peak)>.65 && day.Sun(outgoing.Turn)>.6) break;
                }
                var weak=shown.Tide(outgoing.Turn-900);
                var incoming=shown.Tide(outgoing.Turn+1);
                var strong=shown.Tide(incoming.Peak);
                var back=shown.Tide(outgoing.Peak);
                var fresh=again.Tide(outgoing.Peak);
                if(!back.Out(true) || back.Out(false) || back.Dying || back.Draught<.99f ||
                   !weak.Dying || !weak.SetOut || strong.SetOut || strong.Draught<.99f ||
                   fresh.SetOut!=back.SetOut || Math.Abs(fresh.Draught-back.Draught)>.001)
                    throw new InvalidOperationException("Rime tide failed to thin, swap or repeat");
                Debug.Log($"LOOK rime-tide set out {outgoing.Peak:F0}, dying {outgoing.Turn-900:F0} at {weak.Draught:F3}, turn {outgoing.Turn:F0}, set in {incoming.Peak:F0}, return {fresh.Draught:F3}");
                BinarySystem.Reset(outgoing.Peak);
                Land(open,0);
                // Any wind clears the mist, so hold the air still.
                yield return Picture("rime-mist",open,inward*5+open.Along*2,1.6f,0,52,100,.7f,true);
                Land(tower,0);
                var shore=new Vector2(-tower.Along.y,tower.Along.x)*21+tower.Along*17;
                yield return Picture("rime-flag",tower,shore,1.7f,0,56,100,10);
                BinarySystem.Reset(outgoing.Turn-900);
                yield return Picture("rime-thinning",tower,shore,1.7f,0,56,60,10);
                BinarySystem.Reset(incoming.Peak);
                yield return Picture("rime-in",tower,shore,1.7f,0,56,60,10);
                Land(open,0);
                yield return Picture("rime-drift",open,inward*3+open.Along*1.6f,1.6f,0,52,60,.1f);
                game.enabled=true;
                yield break;
            }
            if(Wanted("rime-night"))
            {
                // The same shore breathing out after sunset.
                var dark=shown.Tide(0);
                for(int i=0;i<200;i++)
                {
                    dark=shown.Tide(dark.Turn+1);
                    if(dark.SetOut && day.Sun(dark.Peak) is <-.08f and >-.3f) break;
                }
                BinarySystem.Reset(dark.Peak);
                Land(tower,0);
                // From the neighbouring mouth down into the hollow that holds the fog.
                var low=shown.Mouths.Where(m => m.Set).OrderBy(m => m.Height).First();
                var ledge=shown.Mouths.Where(m => m.Set && m.Index!=low.Index).OrderBy(m => Math.Abs(m.Index-low.Index)).First();
                var above=new Vector2((float)(ledge.East-low.East),(float)ImpactField.Wrap(3,ledge.North-low.North));
                yield return Picture("rime-night",low,above,1.7f,0,60,100,2);
                yield return Picture("rime-night-shore",low,inward*25,1.7f,0,60,30,2);
                Debug.Log($"LOOK rime-tide night set out {dark.Peak:F0}, sun {day.Sun(dark.Peak):F2}");
                game.enabled=true;
                yield break;
            }
            BinarySystem.Reset(noon);
            Land(open,0);
            if(Wanted("rime-bell") || Wanted("hemling"))
            {
                var side=new Vector2(-open.Along.y,open.Along.x);
                float low=open.Height-LifeLake.Hall;
                float ebb=float.PositiveInfinity,flood=float.NegativeInfinity;
                double when=0;
                for(double t=0;t<130000;t+=300)
                {
                    float level=shown.PoolLevel(open,t);
                    ebb=Mathf.Min(ebb,level);
                    flood=Mathf.Max(flood,level);
                    if(Mathf.Abs(level-low-1.65f)<Mathf.Abs(shown.PoolLevel(open,when)-low-1.65f)) when=t;
                }
                BinarySystem.Reset(when);
                Vector3 At(Vector2 p,float up) => Place(open.East+p.x,open.North+p.y,low+up);
                Call(game,"SetStation",Expedition.Station.Walking);
                game.GetComponent<CharacterController>().enabled=false;
                var from=-side*1.4f+open.Along*1.8f;
                game.transform.position=At(from,RimePit.Landing+.02f);
                var eye=At(from,RimePit.Landing+1.55f);
                var target=At(side*3-open.Along*.6f,2.55f);
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,Quaternion.Inverse(game.Rotation)*Vector3.up));
                game.eyes.fieldOfView=68;
                for(int i=0;i<270 || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    BinarySystem.Advance(1d/30);
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Simulate(game,1f/30);
                    Call(game.Cutter,"Lamp",false);
                    game.Fauna.Tick(1f/30);
                    yield return Frames(1);
                }
                Physics.SyncTransforms();
                var down=Quaternion.Inverse(game.Rotation)*Vector3.down;
                float floor=Felt(eye,down,3,out var contact)?contact.distance:float.PositiveInfinity;
                float depth=game.Waters.Depth(At(side*3.6f,0));
                float expected=shown.PoolLevel(open,BinarySystem.Time)-low;
                Debug.Log(FormattableString.Invariant($"LOOK rime-bell {open.East:F3},{open.North:F3} shelf {low+RimePit.Landing:F2} eye above rock {floor:F2} ebb {ebb:F2} flood {flood:F2} epoch {BinarySystem.Time:F0} depth {depth:F2} expected {expected:F2}"));
                if(Mathf.Abs(floor-1.55f)>.15f || Mathf.Abs(depth-expected)>.05f || flood-ebb<.5f || game.weather.daylight.intensity>.01f)
                    throw new InvalidOperationException("Bell water or darkness disagrees with the room");
                if(Wanted("rime-bell")) Save("rime-bell");
                if(Wanted("hemling"))
                    yield return HemlingWall(At(side*4,expected+.14f),(At(side,0)-At(Vector2.zero,0)).normalized,down);
                game.enabled=true;
                yield break;
            }
            if(Wanted("rime-pit"))
            {
                var side=new Vector2(-open.Along.y,open.Along.x);
                yield return Picture("rime-pit",open,side*.76f,1.6f,.2f,67,270);
                Physics.SyncTransforms();
                var down=Quaternion.Inverse(game.Rotation)*Vector3.down;
                var start=Place(open.East,open.North,open.Height+1);
                float depth=float.PositiveInfinity;
                foreach(var hit in Physics.SphereCastAll(start,.35f,down,9,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    if(hit.collider.name is "Ocean island" or "Fractured basalt") depth=Mathf.Min(depth,hit.distance-.65f);
                double x=open.East+side.x*.9,z=open.North+side.y*.9;
                float rim=Felt(Place(x,z,LifeLake.Floor(x,z)+1),down,2,out var contact)?contact.distance-1:float.PositiveInfinity;
                float cap=GroundLedger.Top(tower.East,tower.North,tower.Height);
                Debug.Log(FormattableString.Invariant($"LOOK rime-pit open {open.East:F3},{open.North:F3} sphere depth {depth:F3} rim error {rim:F3} tower {tower.East:F3},{tower.North:F3} drop {tower.Height-cap:F3}"));
                if(Mathf.Abs(depth-(LifeLake.Hall-RimePit.Landing))>.2f || Mathf.Abs(rim)>.15f || cap!=tower.Height)
                    throw new InvalidOperationException("Rime mouth contact disagrees with its collar");
                game.enabled=true;
                yield break;
            }
            yield return Picture("rime-mouth-day",open,inward*2.6f+open.Along*1.4f,1.5f,0,48,150);
            yield return Picture("rime-crack",open,open.Along*-9+inward*2.5f,1.8f,22,55);
            var door=new Vector2(-tower.Along.y,tower.Along.x);
            Land(tower,0);
            yield return Picture("rime-breathstack",tower,door*13+tower.Along*10,1.7f,0,56,100,6);
            Physics.SyncTransforms();
            var foot=Place(tower.East,tower.North,tower.Height);
            var forward=new Vector3(door.x,0,door.y);
            bool Wall(float y) => Physics.RaycastAll(foot+forward*3+Vector3.up*y,-forward,3)
                .Any(hit=>hit.collider.name=="Breathstack");
            if(!Wall(1.1f) || Wall(.3f)) throw new InvalidOperationException("Breathstack wall or doorway missing");
            Debug.Log($"LOOK rime-lake wall solid above the open doorway at set {tower.Index}");
            BinarySystem.Reset(morning);
            yield return Picture("rime-mouth-cold",open,inward*2.6f+open.Along*1.4f,1.5f,0,48,90);
            BinarySystem.Reset(noon);
            Land(open,60);
            yield return Picture("rime-end-above",open,inward*70+open.Along*-60,42,30,60,150);

            // The best view of 60 lakes with the curve of the world reckoned in,
            // on foot and 7 km from the towers.
            const double farEast=204859.98, farNorth=-387754.36;
            var ridge=new Vector2(1215.5f,-7015f);
            var near=new List<LifeLake>();
            LifeLake.Around(farEast,farNorth,2000,near);
            var middle=near.SelectMany(l=>l.Mouths).OrderBy(m=>Math.Abs(m.East-farEast)+Math.Abs(m.North-farNorth)).First();
            if(!middle.Tower || Math.Abs(middle.East-farEast)>1) throw new InvalidOperationException("The Breathstack seen from 7 km has moved");
            double east=middle.East+ridge.x,north=middle.North+ridge.y;
            var sky=WorldClimate.DayAt(3,east/globe,north/globe,LifeLake.Floor(east,north),0);
            double bright=0;
            for(int i=1;i<100;i++) if(sky.Sun(i*sky.Length/100)>sky.Sun(bright)) bright=i*sky.Length/100;
            BinarySystem.Reset(bright);
            east+=ridge.x*.005; north+=ridge.y*.005; // Park 35 m behind the observer.
            game.Local.ManualEntry(east/globe,north/globe,LifeLake.Floor(east,north)-LandingGear.Feet[0].y,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            float footView=game.Settings.viewFoot;
            float scope=2*Mathf.Rad2Deg*Mathf.Atan(Mathf.Tan(footView*Mathf.Deg2Rad*.5f)/Inventory.Magnification);
            // Aim down by most of what the ground falls away over 7 km.
            yield return Picture("rime-line-7km",middle,ridge,1.62f,0,footView,150,-14);
            yield return Picture("rime-line-7km-scope",middle,ridge,1.62f,0,scope,60,-14);
            game.enabled=true;
        }
    }
}

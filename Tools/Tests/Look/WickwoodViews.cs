using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("lumen-wickwood")]
        static IEnumerator LumenWickwood(Vector3 spot,Vector3 light) => WickBank(false);

        [LookView("lumen-wick-ice")]
        static IEnumerator LumenWickIce(Vector3 spot,Vector3 light) => WickBank(true);

        [LookView("lumen-wick-ochre")]
        static IEnumerator LumenWickOchre(Vector3 spot,Vector3 light) => WickBank(false,true);

        // Two surveyed hollows on Lumen's standard seed. Track a particular
        // rooted clump across changes in weather, camera and streamed cells.
        static IEnumerator WickBank(bool ice,bool ochre=false)
        {
            Helmet(false);
            game.enabled=false;
            Time.timeScale=1;
            Time.captureDeltaTime=1f/30;
            Set("InOrbit",false);
            game.StopTurn(Quaternion.identity);
            OceanWorld.World=2;
            BinarySystem.Reset();
            double globe=OceanWorld.Radius;
            var field=game.weather.GetComponent<FloraField>();
            var (east,north,col,row)=ice ? (729566d,4836813d,79795,529023) : (293687d,4675013d,32120,511328);
            void SetTime(double epoch,WeatherPreset weather=WeatherPreset.Clear)
            {
                BinarySystem.Reset(epoch);
                Set("Sun",SolarSystem.Observe(game));
                game.weather.DebugPanel.Follow(new CrewWeather {
                    World=2,Preset=weather,Start=0,East=east,North=north,Direction=Vector2.up
                });
                game.weather.Airflow.Seek(50000,game.Local.Position.y,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
                field.Regrown();
            }
            IEnumerator Observe(int count)
            {
                for(int i=0;i<count || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    BinarySystem.Advance(1d/30);
                    Set("Sun",SolarSystem.Observe(game));
                    game.weather.Simulate(game,1f/30);
                    yield return Frames(1);
                }
                field.Refresh(true);
            }
            if(!Bare(east,north,out float ground)) throw new InvalidOperationException("Missing Wickwood hollow.");
            var day=WorldClimate.DayAt(2,east/globe,north/globe,ground,0);
            game.Local.ManualEntry((east+19)/globe,north/globe,ground+5,Vector3.zero);
            SetTime(day.Sunrise+.41*day.Length);
            var focus=Place(east,north,ground);
            game.eyes.transform.SetPositionAndRotation(focus+new Vector3(0,2,-5),Quaternion.identity);
            yield return Observe(130);
            if(ochre)
            {
                // Survey only the already grown ring. A different visitor
                // must find these same neighbours, without a planted prop.
                float best=float.PositiveInfinity,level=0;
                double cx=0,cz=0;
                for(int i=-3;i<=3;i++)
                for(int j=-3;j<=3;j++)
                {
                    game.eyes.transform.position=focus+new Vector3(i*62,3,j*62);
                    field.Refresh(true);
                    var nearby=UnityEngine.Object.FindObjectsByType<FloraTrunk>()
                        .Where(t=>t.field==field && t.shape.enabled).ToArray();
                    foreach(var candidate in nearby)
                    {
                        if(field.Lineage(candidate).Variant!=1) continue;
                        var at=candidate.transform.position;
                        float separation=nearby.Where(t=>t!=candidate).Select(t=>Vector3.Distance(t.transform.position,at))
                            .DefaultIfEmpty(100).Min();
                        float score=Mathf.Abs(separation-7)+5*(1-candidate.transform.localScale.y)+.006f*(at-focus).magnitude;
                        if(score>=best) continue;
                        best=score;
                        (cx,cz)=Under(at);
                        (col,row,level)=(candidate.x,candidate.z,field.At(candidate).Ground);
                    }
                    yield return Frames(1);
                }
                if(!float.IsFinite(best)) throw new InvalidOperationException("No native Ochre Wickwood in the bank.");
                game.Local.ManualEntry((cx+19)/globe,cz/globe,level+5,Vector3.zero);
                game.eyes.transform.position=Place(cx,cz,level)+new Vector3(0,2,-5);
                yield return Observe(120);
            }
            var group=UnityEngine.Object.FindObjectsByType<FloraTrunk>().Where(t=>t.field==field && t.shape.enabled).ToArray();
            Log($"Wickwood bank {east},{north}, {field.Population(0)} clumps, {field.Count(0)} drawn, {group.Length} solids");
            WickLoads(field);
            field.CheckLumenRoots();
            foreach(var member in group)
            {
                var habitat=field.At(member);
                if(!habitat.Suitable(0) || habitat.Zone.Celsius<=0 || habitat.Zone.Celsius>=18)
                    throw new InvalidOperationException("Wickwood beyond its sheltered range.");
            }
            var tree=group.FirstOrDefault(t=>t.x==col && t.z==row);
            if(!tree) throw new InvalidOperationException($"Missing Wickwood {col},{row} on seed {OceanWorld.Seed(2)}.");
            var line=field.Lineage(tree);
            var site=field.At(tree);
            var foot=tree.transform.position;
            var (x,z)=Under(foot);
            var root=Place(x,z,site.Ground);
            float scale=tree.transform.localScale.y;
            var light=Vector3.ProjectOnPlane(game.Sun.Direction,Plumb).normalized;
            var side=Vector3.Cross(Plumb,light);
            var face=(light-side*Mathf.Sign(Vector3.Dot(side,root))*1.25f).normalized;
            int stems=FloraGeometry.WickCount(line.Variant);
            Vector3 Axis(int index,float t) => tree.transform.TransformPoint(FloraGeometry.WickAxis(line,index,t));
            int lead=Enumerable.Range(0,stems).OrderByDescending(i=>Vector3.Dot(Axis(i,.65f)-root,face)).First();
            var eye=root+scale*(face*4.1f+Plumb*1.18f);
            var aim=root+scale*Plumb*1.39f;
            var branch=Axis(lead,.64f);
            float tall=scale*(tree.shape.sharedMesh.bounds.max.y-.17f);
            Log($"Wickwood {line.Name} #{line.Population} cell {tree.x},{tree.z} root {x:F3},{z:F3} mean {site.Zone.Celsius:F2} C wind {site.Wind:F2} height {tall:F3} m {stems} stems");
            if(stems is <4 or >8 || line.World!=2 || line.Species!=0 || tall is <1.6f or >3)
                throw new InvalidOperationException("Wrong clump stature or lineage.");
            void Check(string label,bool open,bool cold)
            {
                Physics.SyncTransforms();
                float temp=WorldClimate.Celsius(2,x/globe,z/globe,site.Ground,site.Ground,BinarySystem.Time);
                if(!field.WickState(tree,out float opening,out bool frozen,out byte broken))
                    throw new InvalidOperationException($"Missing {label} clump.");
                Log($"{label} epoch {BinarySystem.Time:F1}, sun {game.Sun.Direction.y:F3}, {temp:F2} C, open {opening:F3} ice {frozen} lost {broken}");
                if((open?opening<.92f:opening>.08f) || frozen!=cold || broken!=0)
                    throw new InvalidOperationException($"Wrong response to {label}.");
                // A real collision and a real scan cross the same stem at chest height.
                var ray=new Ray(Axis(lead,.47f)+face*1.5f,-face);
                if(!tree.shape.Raycast(ray,out var hit,2))
                    throw new InvalidOperationException($"Missing solid stem at {label}.");
                if(!field.Identify(ray,2,out string name,out string variety,out float distance,out var ecology,out _) ||
                    name!="Wickwood" || variety!=line.Name || ecology.Role!=FloraRole.Canopy)
                    throw new InvalidOperationException($"Wrong scanner return {name} {variety} at {label}.");
                Log($"{label} scan {variety} hit {distance:F3} m wood {hit.distance:F3} m");
            }
            Check("Wickwood open",true,false);
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye,Plumb));
            game.eyes.fieldOfView=49;
            if(ochre)
            {
                if(line.Variant!=1 || stems!=6) throw new InvalidOperationException("Wrong Wickwood family.");
                yield return Still("wickwood-ochre",root+side*4.35f+light*1.45f+Plumb*1.05f,aim,Plumb,44);
                var other=group.Where(t=>t!=tree).OrderBy(t=>(t.transform.position-root).sqrMagnitude).FirstOrDefault();
                if(other)
                {
                    var pair=Vector3.ProjectOnPlane(other.transform.position-root,Plumb);
                    var acrossPair=Vector3.Cross(Plumb,pair.normalized);
                    acrossPair*=Mathf.Sign(Vector3.Dot(acrossPair,light));
                    var perch=root+2.9f*acrossPair-pair.normalized*3.9f+Plumb*1.25f;
                    Log($"Wickwood pair {line.Name} and {field.Lineage(other).Name}, {pair.magnitude:F2} m apart");
                    yield return Still("wickwood-pair",perch,aim+pair*.25f,Plumb,44);
                }
                game.weather.DebugPanel.Clear();
                game.enabled=true;
                yield break;
            }
            if(!ice)
            {
                yield return Settle("wickwood-open");
                yield return Still("wickwood-foot",root+scale*(face*1.49f+Plumb*.36f),root+Plumb*(scale*.26f),Plumb,39);
                yield return Still("wickwood-frond",branch+scale*(face*1.09f+Plumb*.18f),branch,Plumb,45);
            }
            else
            {
                // The subject fills the same angle in each still. Look a
                // little down the slope to clear intervening ground cover.
                var direction=(face+Plumb*.26f).normalized;
                foreach(float distance in new[]{25f,35f,51f,100f,120f})
                {
                    float fov=2*Mathf.Atan(2.3f*scale/distance)*Mathf.Rad2Deg;
                    yield return Still($"wickwood-{distance:F0}m",aim+direction*distance,aim,Plumb,fov);
                }
            }
            // Revisit the same view at solar noon or just above the horizon
            // after a long freeze. Keep the weather clear in both pictures.
            day=WorldClimate.DayAt(2,x/globe,z/globe,site.Ground,BinarySystem.Time);
            double rise=BinarySystem.Time+day.Sunrise;
            var canopy=new Wickwood.Canopy();
            if(canopy.Open(x/globe,z/globe,site.Ground,50000,rise-.10*day.Length)!=0)
                throw new InvalidOperationException("Wickwood open at night.");
            double epoch=rise+(ice?.008:.25)*day.Length;
            SetTime(epoch);
            yield return Observe(96);
            // Newly lit plumes open before the bank thaws.
            Check(ice?"Wickwood frost":"Wickwood noon",ice,ice);
            yield return Still(ice?"wickwood-frozen":"wickwood-folded",eye,aim,Plumb,49);

            if(ice)
            {
                // Look down the sun path at the outermost frond, half a
                // metre from the surface returned by the real life scanner.
                var beam=game.Sun.Direction.normalized;
                int rim=Enumerable.Range(0,stems).OrderByDescending(i=>Vector3.Dot(Axis(i,.7f)-root,beam)).First();
                var plume=Axis(rim,.7f);
                float front=0;
                for(int i=0;i<16;i++)
                {
                    var ray=new Ray(Axis(rim,.5f+.025f*i)+beam,-beam);
                    if(!field.Identify(ray,1,out string kind,out _,out float d) || kind!="Wickwood" || 1-d<=front) continue;
                    front=1-d;
                    plume=ray.GetPoint(d);
                }
                if(front<.10f) throw new InvalidOperationException("No sun-facing frozen plume.");
                yield return Still("wickwood-rime",plume+beam*.5f,plume,Plumb,47);
            }
            else
            {
                SetTime(epoch,WeatherPreset.Rain);
                yield return Observe(75);
                Check("Wickwood wet noon",true,false);
                yield return Still("wickwood-rain",eye,aim,Plumb,49);
                WickDrying(x/globe,z/globe,site.Ground,epoch);
                SetTime(epoch);
                yield return Observe(42);
            }
            var across=Vector3.ProjectOnPlane(Axis(lead,.47f)-root,Plumb).normalized;
            var step=root+Vector3.ProjectOnPlane(Axis(lead,.47f)-root,Plumb)+.28f*across;
            int prior=field.Felled;
            field.Tread(step,-across);
            if(!field.WickState(tree,out _,out _,out var lost) || lost!=(ice?1<<lead:0) ||
                !tree.shape.enabled || prior!=field.Felled)
                throw new InvalidOperationException($"Wrong plume or stem response at boot, mask {lost}.");
            if(ice)
            {
                int breaks=field.Broken;
                field.Tread(step,-across,true);
                if(!field.WickState(tree,out _,out _,out var again) || lost!=again || breaks!=field.Broken)
                    throw new InvalidOperationException("Repeated boot contact cut another plume.");
                yield return Still("wickwood-broken",eye,aim,Plumb,49);
                if(tree.GiveWay(Vector3.forward*30,1000,out float work) || work!=0)
                    throw new InvalidOperationException("A trike uprooted frozen Wickwood.");
                tree.Gust(Vector3.right*95,1,100,.6f);
                if(!tree.shape.enabled || field.Felled!=prior)
                    throw new InvalidOperationException("A gust snapped a felted stem.");
                var bank=WickReturn(field,tree,x,z,site.Ground);
                if(!field.WickState(bank,out _,out _,out byte kept) || kept!=lost)
                    throw new InvalidOperationException("Broken fronds grew back when reloaded.");
                Log($"Wickwood frost damaged mask {lost}, repeated {again}, reloaded {kept}");
                WickJourney(field,bank,kept,x,z,site.Ground);
            }
            else yield return WickCollision(field,tree,x,z,site.Ground);
            game.weather.DebugPanel.Clear();
            game.enabled=true;
        }

        static void WickJourney(FloraField field,FloraTrunk bank,byte lost,double x,double z,float ground)
        {
            int signals=field.Broken;
            int logs=field.Felled;
            var foot=bank.transform.localPosition;
            var pose=bank.transform.localRotation;
            var scale=bank.transform.localScale;
            var neighbours=UnityEngine.Object.FindObjectsByType<FloraTrunk>()
                .Where(t=>t.field==field && t!=bank && t.shape.enabled).ToArray();
            var state=new JourneyRecord { Version=JourneyRecord.Schema,Terrain=ReliefMap.Revision };
            field.Capture(state);
            var saved=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(state));
            if(string.IsNullOrEmpty(saved.PlantDamage) || saved.PlantDamage!=state.PlantDamage)
                throw new InvalidOperationException("Wickwood damage lost in the journey record.");

            // An already loaded stem must update before a growth pass or a
            // trip out of sight gets the chance to fix a stale mask.
            void Check(string label,byte expected,int? fallen=null)
            {
                if(!field.WickState(bank,out _,out bool frozen,out byte mask) || !frozen || mask!=expected)
                    throw new InvalidOperationException($"Frozen Wickwood after {label} expected mask {expected}, got {mask}.");
                if(!bank.shape.enabled || (fallen.HasValue && field.Felled!=fallen.Value) ||
                    Vector3.Distance(bank.transform.localPosition,foot)>.002f ||
                    Quaternion.Angle(bank.transform.localRotation,pose)>.1f || bank.transform.localScale!=scale)
                    throw new InvalidOperationException($"Wickwood root, pose or fall count changed after {label}.");
                foreach(var other in neighbours)
                    if(!field.WickState(other,out _,out _,out byte adjacent) || adjacent!=0 || !other.shape.enabled)
                        throw new InvalidOperationException($"Wickwood damage reached {other.x},{other.z} after {label}.");
                field.Capture(state);
                if(expected!=0 && state.PlantDamage!=saved.PlantDamage ||
                    expected==0 && fallen==0 && !string.IsNullOrEmpty(state.PlantDamage))
                    throw new InvalidOperationException($"Wickwood ledger changed on a second save after {label}.");
                Log($"Wickwood journey {label} cell {bank.x},{bank.z} mask {mask} logs {field.Felled} neighbours {neighbours.Length}");
            }

            field.Restore(JsonUtility.FromJson<JourneyRecord>("{}"));
            Check("legacy",0,0);
            field.Restore(saved);
            Check("round trip",lost,logs);

            // A damaged last record cannot leave partially restored stems.
            var bytes=Convert.FromBase64String(saved.PlantDamage);
            var truncated=Convert.ToBase64String(bytes,0,bytes.Length-1);
            bool warned=false;
            void Notice(string text,string stack,LogType type) => warned|=type==LogType.Warning;
            Application.logMessageReceived+=Notice;
            try { field.Restore(new JourneyRecord { Version=JourneyRecord.Schema,PlantDamage=truncated }); }
            finally { Application.logMessageReceived-=Notice; }
            if(!warned) throw new InvalidOperationException("No warning for truncated Wickwood damage.");
            Check("truncated",0,0);

            // Change the terrain profile only during decoding. The same
            // lattice address on a different Lumen inherits no damage.
            uint seed=OceanWorld.Seed(2);
            try
            {
                OceanWorld.SetPreviewSeed(2,seed^1u);
                field.Restore(saved);
            }
            finally { OceanWorld.SetPreviewSeed(2,seed); }
            Check("other seed",0);
            field.Restore(saved);
            Check("recovered",lost,logs);
            if(field.Broken!=signals) throw new InvalidOperationException("Loading damage rang a plume twice.");
            var remote=new CrewPlants.Change {kind=1,planet=2,seed=seed,x=bank.x,z=bank.z,
                time=game.EcologyTime,mask=(byte)(lost==1?2:1)};
            if(!field.ApplyStrip(ref remote) || field.ApplyStrip(ref remote) || field.Broken!=signals+1 ||
                !field.WickState(bank,out _,out _,out byte shared) || shared!=remote.mask)
                throw new InvalidOperationException("A live crew break should ring only once.");
            Log($"Wickwood crew break merged mask {shared}, one fresh signal and no replay signals");
            field.Restore(saved);
            var returned=WickReturn(field,bank,x,z,ground);
            if(!field.WickState(returned,out _,out _,out byte kept) || kept!=lost)
                throw new InvalidOperationException("Restored Wickwood damage did not survive streaming.");
        }

        // Find half an hour of real cloud before a clear front. Compare
        // with an identical noon that stays wet, including a new visitor.
        static void WickDrying(double lat,double lon,float ground,double noon)
        {
            var canopy=new Wickwood.Canopy();
            var covered=new float[7];
            for(int t=0;t<=1800;t+=300)
                if((covered[t/300]=canopy.Open(lat,lon,ground,50000+t,noon+t))<.99f)
                    throw new InvalidOperationException("A covered noon folded the plumes.");
            var sky=game.weather.DebugPanel;
            sky.Clear();
            var point=OceanWorld.PointOn(2,lat,lon);
            int wet=0,start=0;
            for(int t=300;t<=5*86400;t+=300)
            {
                wet=Squall.Falls(2,point,t).cover>=.65f ? wet+1 : 0;
                if(wet>=6) { start=t+300; break; }
            }
            if(start==0) throw new InvalidOperationException("No sustained cloud over Wickwood.");
            sky.Follow(new CrewWeather {World=2,Preset=WeatherPreset.Clear,Start=start,
                East=lat*OceanWorld.Radius,North=lon*OceanWorld.Radius,Direction=Vector2.up});
            float last=1;
            for(int t=0;t<=1800;t+=300)
            {
                float current=canopy.Open(lat,lon,ground,start+t,noon+t);
                float arrival=new Wickwood.Canopy().Open(lat,lon,ground,start+t,noon+t);
                Log($"Wickwood noon {t/60} min clear {current:F3} wet {covered[t/300]:F3} returning {arrival:F3}");
                if(current!=arrival || current>last || last-current>.21f || t==0 && current<.99f || t==1800 && current>.01f)
                    throw new InvalidOperationException("Wickwood closed abruptly, too late or inconsistently.");
                last=current;
            }
        }

        // Aim the actual hull at a standing stem. Move far enough to unload
        // its entire patch, then check the settled pose after streaming back.
        static IEnumerator WickCollision(FloraField field,FloraTrunk tree,double x,double z,float floor)
        {
            double globe=OceanWorld.Radius;
            int before=field.Felled;
            var upright=tree.transform.localRotation;
            var sweep=new HullSweep();
            game.Local.ManualEntry(x/globe,(z-8.5)/globe,floor+1.45,Vector3.zero);
            for(int i=0;i<12;i++) { game.weather.Simulate(game,1f/30); yield return Frames(1); }
            field.Refresh(true);
            Physics.SyncTransforms();
            var velocity=Vector3.forward*20;
            var travel=velocity*.27f;
            sweep.Resolve(game,Quaternion.identity,ref velocity,ref travel,.27f);
            Log($"Wickwood bow impact {field.Felled-before} felled, {velocity.z:F2} m/s through {travel.z:F2} m");
            if(field.Felled!=before+1 || tree.shape.enabled || velocity.z>=20)
                throw new InvalidOperationException("Hull missed the Wickwood stand.");
            yield return Frames(145);
            field.Refresh(true);
            var pose=tree.transform.localRotation;
            if(Quaternion.Angle(upright,pose)<35) throw new InvalidOperationException("Wickwood still upright.");
            var log=WickReturn(field,tree,x,z,floor);
            if(Quaternion.Angle(log.transform.localRotation,pose)>.1f)
                throw new InvalidOperationException("A felled Wickwood grew back when reloaded.");
            Log($"Wickwood log retains tilt {Quaternion.Angle(upright,pose):F1} degrees after a 1200 m return trip");
            var rest=log.transform.localPosition;
            var scale=log.transform.localScale;
            bool solid=log.shape.enabled;
            var state=new JourneyRecord();
            field.Capture(state);
            field.Restore(new JourneyRecord());
            field.Refresh(true);
            if(field.Felled!=0 || Quaternion.Angle(log.transform.localRotation,upright)>.1f || !log.shape.enabled)
                throw new InvalidOperationException("Fresh flight inherited a fallen tree.");
            field.Restore(JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(state)));
            field.Refresh(true);
            float distance=Vector3.Distance(rest,log.transform.localPosition);
            if(field.Felled!=before+1 || distance>.002f || Quaternion.Angle(log.transform.localRotation,pose)>.1f ||
                log.transform.localScale!=scale || log.shape.enabled!=solid)
                throw new InvalidOperationException($"Restored log moved {distance:F4} m or changed pose or collision state.");
            Log($"Wickwood bow save recovered root within {distance:F5} m, scale {scale.y:F3}, collider {solid}");
            game.damage.Service();
            for(int i=0;i<12;i++) { game.weather.Simulate(game,1f/30); yield return Frames(1); }
            var middle=log.transform.position+1.45f*log.transform.localScale.y*log.transform.up;
            var side=Vector3.Cross(log.transform.up,Plumb).normalized;
            yield return Still("wickwood-felled",middle+side*3.1f+Plumb*1.84f,middle,Plumb,39);
        }

        static FloraTrunk WickReturn(FloraField field,FloraTrunk tree,double x,double z,float floor)
        {
            double globe=OceanWorld.Radius;
            int col=tree.x,row=tree.z;
            FloraTrunk Standing() => UnityEngine.Object.FindObjectsByType<FloraTrunk>().FirstOrDefault(t=>
                t.field==field && t.x==col && t.z==row);
            game.Local.ManualEntry((x+1200)/globe,z/globe,floor+5,Vector3.zero);
            field.Refresh(true);
            if(Standing()) throw new InvalidOperationException("Wickwood patch still loaded.");
            game.Local.ManualEntry((x+19)/globe,z/globe,floor+5,Vector3.zero);
            field.Refresh(true);
            return Standing() ?? throw new InvalidOperationException("Missing Wickwood after reload.");
        }
    }
}

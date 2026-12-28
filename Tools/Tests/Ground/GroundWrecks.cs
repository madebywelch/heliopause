using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Hulls and cutters in one place, with pictures. HELIOPAUSE_LOOK_VIEWS=
    // dig-wreck runs all, dig-wreck-out digs a buried ship free,
    // dig-wreck-under drives a tunnel below one, dig-wreck-pit crashes
    // into a pit and undermines the ship, dig-wreck-dune digs in a dune,
    // dig-wreck-crowd times a hull that lands among 1,200 bites.
    // Every one ends with a look for holes and a save that is loaded again.
    // Copied into an isolated project by Look/render.sh.
    public static class GroundWrecks
    {
        internal static Expedition game;
        internal static CrashChecks.Camera shot;
        internal static double East => game.Latitude*OceanWorld.Radius;
        internal static double North => game.SurfaceAngle*OceanWorld.Radius;
        internal static bool failed;

        internal static void Require(bool condition,string label)
        {
            failed|=!condition;
            if(condition) Debug.Log("LOOK ground PASS "+label);
            else Debug.LogError("Ground check failed: "+label);
        }

        internal static void Say(FormattableString text) => Debug.Log("LOOK ground "+FormattableString.Invariant(text));
        internal static Vector3 Here(double x,double y,double z) => Quaternion.Inverse(game.Rotation)*
            new Vector3((float)(x-East),(float)(y-game.Local.Position.y),(float)(z-North));
        internal static float Surface(double x,double z) => OceanWorld.TryFloor(x,z,out float y)?y:OceanWorld.Height(x,z);

        // From a place in the ground to another one, both in planet directions.
        internal static IEnumerator Shot(string label,double x,double z,Vector3 from,Vector3 to,float fov=56)
        {
            float y=OceanWorld.IntactHeight(x,z);
            yield return shot(label,Here(x+from.x,y+from.y,z+from.z),Here(x+to.x,y+to.y,z+to.z),Quaternion.Inverse(game.Rotation)*Vector3.up,fov);
        }

        // The work light that a pilot in a tunnel carries.
        internal static IEnumerator Lit(string label,double x,double z,Vector3 from,Vector3 to,float fov)
        {
            var lamp=new GameObject("Work light").AddComponent<Light>();
            lamp.type=LightType.Spot;
            lamp.range=22;
            lamp.spotAngle=112;
            lamp.innerSpotAngle=30;
            lamp.intensity=26;
            float y=OceanWorld.IntactHeight(x,z);
            Vector3 eye=Here(x+from.x,y+from.y,z+from.z), aim=Here(x+to.x,y+to.y,z+to.z);
            lamp.transform.SetPositionAndRotation(eye+Quaternion.Inverse(game.Rotation)*Vector3.up*.12f,Quaternion.LookRotation(aim-eye));
            yield return Shot(label,x,z,from,to,fov);
            UnityEngine.Object.Destroy(lamp.gameObject);
        }

        internal static IEnumerator Settle()
        {
            for(int i=0;i<2400;i++)
            {
                yield return null;
                if(i>8 && GroundDigest.Ready) break;
            }
            Require(GroundDigest.Ready,"the ground comes to rest");
            for(int i=0;i<4;i++) yield return null;
            for(int i=0;i<900 && game.weather.Crash.DustCount>0;i++) game.weather.Crash.Tick(game,1f/20);
        }

        internal static float Dig(double x,double y,double z,float radius,float3 run=default,bool level=false) =>
            GroundJudge.Now(OceanWorld.World,new GroundChange(GroundKind.Dig,x,y,z,run,radius,0,level)).Volume;

        // Rays from above all over the place. Only the cabin of a wreck may be
        // open, and what a boot meets has to be what the game says is there.
        // The skin that is drawn lies up to a hand outside the colliders.
        static bool Roofed(Ray ray)
        {
            foreach(var part in UnityEngine.Object.FindObjectsByType<MeshFilter>())
            {
                if(!part.sharedMesh || part.sharedMesh.name=="Dug ground" || part.name.Contains("island",StringComparison.OrdinalIgnoreCase) ||
                    !part.TryGetComponent<MeshRenderer>(out var drawn) || !drawn.enabled || !drawn.bounds.IntersectRay(ray)) continue;
                var turn=part.transform.worldToLocalMatrix;
                if(!Met(part.sharedMesh,turn.MultiplyPoint3x4(ray.origin),turn.MultiplyVector(ray.direction))) continue;
                if(roofs.Add(part.name)) Say($"covered by {part.name}");
                return true;
            }
            return false;
        }

        // The meshes of the hull have no copy that scripts may read, except here.
        static bool Met(Mesh mesh,float3 from,float3 way)
        {
            using var all=UnityEditor.MeshUtility.AcquireReadOnlyMeshData(mesh);
            using var at=new Unity.Collections.NativeArray<Vector3>(all[0].vertexCount,Unity.Collections.Allocator.Temp);
            all[0].GetVertices(at);
            for(int s=0;s<all[0].subMeshCount;s++)
            {
                if(all[0].GetSubMesh(s).topology!=MeshTopology.Triangles) continue;
                using var corners=new Unity.Collections.NativeArray<int>(all[0].GetSubMesh(s).indexCount,Unity.Collections.Allocator.Temp);
                all[0].GetIndices(corners,s);
                for(int i=0;i<corners.Length;i+=3)
                {
                    float3 a=at[corners[i]],b=(float3)at[corners[i+1]]-a,c=(float3)at[corners[i+2]]-a,p=math.cross(way,c),q=math.cross(from-a,b);
                    float area=math.dot(b,p);
                    if(math.abs(area)<1e-9f) continue;
                    float u=math.dot(from-a,p)/area,v=math.dot(way,q)/area,far=math.dot(c,q)/area;
                    if(u>=0 && v>=0 && u+v<=1 && far is >0 and <60) return true;
                }
            }
            return false;
        }
        static readonly HashSet<string> roofs=new();

        internal static void Holes(double x,double z,int reach,string label)
        {
            Physics.SyncTransforms();
            var down=Quaternion.Inverse(game.Rotation)*Vector3.down;
            int rays=0, open=0, off=0, bare=0;
            float worst=0;
            string first="";
            for(int j=-3*reach;j<=3*reach;j++)
            for(int i=-3*reach;i<=3*reach;i++)
            {
                double e=x+i/3.0+.071, n=z+j/3.0+.053;
                float top=OceanWorld.Height(e,n);
                var hits=Physics.RaycastAll(Here(e,top+40,n),down,240,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                float best=float.MaxValue;
                foreach(var hit in hits) if(hit.collider.name=="Ocean island") best=Mathf.Min(best,hit.distance);
                bool cabin=false;
                for(float y=-14;y<6 && Wreck.Active && !cabin;y+=.12f)
                for(int side=0;side<9 && !cabin;side++) cabin=Wreck.Inside(e+.4*(side%3-1),top+y,n+.4*(side/3-1));
                if(cabin)
                {
                    // Soil is only left out where the ship is above it.
                    if(best==float.MaxValue && hits.Length==0 && !Roofed(new Ray(Here(e,top+40,n),down)) && bare++<12)
                    {
                        var at=Here(e,top,n);
                        first+=FormattableString.Invariant($" Bare at {at.x:F2}, {at.y:F2}, {at.z:F2} from the ship.");
                    }
                    continue;
                }
                rays++;
                if(best==float.MaxValue)
                {
                    if(open++<6) first+=FormattableString.Invariant($" At {e-x:F2}, {top-OceanWorld.IntactHeight(e,n):F2}, {n-z:F2}, square {(GroundLedger.Open(e,n)?"open":"whole")}.");
                    continue;
                }
                // The mesh may stand a hand beside a steep wall.
                float met=top+40-best, low=top, high=top;
                for(int side=0;side<8;side++)
                {
                    float near=OceanWorld.Height(e+.45*Math.Cos(side*Math.PI/4),n+.45*Math.Sin(side*Math.PI/4));
                    (low,high)=(Mathf.Min(low,near),Mathf.Max(high,near));
                }
                float gap=Mathf.Max(0,Mathf.Max(low-met,met-high));
                worst=Mathf.Max(worst,gap);
                if(gap>.25f) off++;
            }
            Require(open==0 && bare==0 && off<rays*.01f,FormattableString.Invariant($"{label}: {rays} rays, {open} through the ground, {bare} through the cut for the cabin with no ship above, {off} more than 25 cm off, worst {worst:F2} m.{first}"));
        }

        // The save holds the order and nothing else. Loaded in one frame it
        // gives the same ground and the same strokes to the last bit.
        internal static IEnumerator Reload(double x,double z,string label)
        {
            yield return Settle();
            var before=GroundDigest.Of(x,z);
            string saved=GroundLog.Capture();
            int records=GroundLog.Order.Count;
            bool held=game.Local.Embedded;
            float buried=game.Local.Buried;
            Require(GroundLog.Parse(saved,null),"the save is valid");
            var pose=game.Rotation;
            var watch=System.Diagnostics.Stopwatch.StartNew();
            GroundLog.Restore(saved);
            double took=watch.Elapsed.TotalMilliseconds;
            if(held) game.Local.Restore(pose);
            yield return Settle();
            var after=GroundDigest.Of(x,z);
            Require(before==after && GroundLog.Order.Count==records,$"{label}: {records} records, {saved.Length} characters, the same after loading. {before} {after}");
            Say($"{label}: loaded in {took:F1} ms, buried {buried*100:F0}% before and {game.Local.Buried*100:F0}% after");
            Require(game.Local.Embedded==held && Mathf.Abs(game.Local.Buried-buried)<.06f,"the ship lies as deep as before");
        }

        // What a crew does with hand tools: take away whatever soil can still be
        // seen against the hull, one bite after the other, until she lets go.
        static IEnumerator Clear(float turf)
        {
            var skin=HullForm.Current.skin;
            int bites=0;
            float worst=0, start=game.Local.Buried;
            double search=0;
            var clock=System.Diagnostics.Stopwatch.StartNew();
            for(int turn=0;turn<6 && game.Local.Embedded;turn++)
                for(int i=turn;i<skin.Length && game.Local.Embedded;i+=5)
                {
                    var way=game.Rotation*skin[i].normal;
                    if(way.y<-.5f) continue;
                    var p=game.Rotation*skin[i].point+.75f*way;
                    double x=East+p.x, y=game.Local.Position.y+p.y, z=North+p.z;
                    if(y>turf+3 || GroundLedger.Gap(x,y,z) is >.3f || GroundLedger.Land(0,x,z)<y) continue;
                    if(Dig(x,y,z,.8f)<=0 || ++bites%4!=0) continue;
                    // The search for the next four bites is the test's own work.
                    search=Math.Max(search,clock.Elapsed.TotalMilliseconds);
                    clock.Restart();
                    yield return null;
                    worst=Mathf.Max(worst,(float)clock.Elapsed.TotalMilliseconds);
                    clock.Restart();
                }
            Say($"{bites} bites at the skin, {GroundLog.Order.Count} records, buried {start*100:F0}% at first and {game.Local.Buried*100:F0}% now, worst frame of the game {worst:F0} ms and of the search {search:F0} ms, held {game.Local.Embedded}");
        }

        internal static IEnumerator Fall(string ground,int world,float speed,float pitch,float path,(double x,double z)? place=null)
        {
            double x=place?.x??0, z=place?.z??0;
            if(place==null) Require(CrashChecks.Find(ground,world,out x,out z),"a site with "+ground);
            yield return CrashChecks.Fall(game,x,z,speed,pitch,path,0,place==null);
            CrashChecks.Tell(game,"dig-wreck "+ground);
            yield return Settle();
        }

        internal static float Yaw() => math.radians(Quaternion.LookRotation(Vector3.ProjectOnPlane(game.Rotation*Vector3.forward,Vector3.up)+Vector3.forward*1e-4f).eulerAngles.y);

        static IEnumerator Out()
        {
            yield return Fall("soil",0,90,8,60);
            double x=East, z=North;
            float turf=OceanWorld.IntactHeight(x,z), was=game.Local.Buried;
            Require(game.Local.Embedded && was>.2f,$"the ship lies {was*100:F0}% in the soil");
            yield return Shot("dig-wreck-buried",x,z,new(22,9,-18),new(0,0,0));
            Holes(x,z,18,"round a buried ship");
            // One side first, as a crew would. The ship stays where it is.
            float yaw=Yaw(), wide=Kestrel.Active?6.5f:4, bottom=turf-(float)game.Local.Position.y+3;
            float2 along=new(math.sin(yaw),math.cos(yaw)), side=new(along.y,-along.x);
            for(float y=1;y>-bottom;y-=1.5f)
            {
                Dig(x+side.x*(wide+1.4f)-along.x*7,turf+y,z+side.y*(wide+1.4f)-along.y*7,1.6f,new float3(along.x,0,along.y)*14);
                yield return null;
            }
            yield return Settle();
            Say($"one side cleared: buried {game.Local.Buried*100:F0}%, held {game.Local.Embedded}, {GroundLog.Order.Count} records");
            Require(game.Local.Embedded,"a trench along one side does not let the ship go");
            var beside=new Vector3(side.x,0,side.y);
            yield return Shot("dig-wreck-trench",x,z,beside*20+new Vector3(-along.x*12,8,-along.y*12),beside*4+Vector3.down*2);
            Holes(x,z,18,"beside a ship with a trench along it");
            yield return Reload(x,z,"half dug out");
            Holes(x,z,18,"after loading");
            float height=(float)game.Local.Position.y;
            yield return Clear(turf);
            yield return Settle();
            for(int i=0;i<900 && (game.Local.Embedded || game.Local.Active);i++) yield return null;
            yield return Settle();
            Say($"dug out: held {game.Local.Embedded}, active {game.Local.Active}, sank {height-game.Local.Position.y:F2} m, up {(game.Rotation*Vector3.up).y:F2}, legs {game.damage.LegsIntact}, hull {game.damage.Integrity:F0}%");
            Require(!game.Local.Embedded && !game.Local.Active,"a ship that is dug out all round rests on open ground");
            float under=Surface(x,z)-(float)game.Local.Position.y;
            Require(under>-6 && under<1.5f,$"the floor lies {-under:F1} m below its deck, not above it");
            yield return Shot("dig-wreck-free",East,North,new(20,12,-17),new(0,-2,0));
            yield return Shot("dig-wreck-free-low",East,North,beside*13+new Vector3(0,-1.5f,0),new(0,-3,0),64);
            Holes(East,North,20,"round a ship that has been dug out");
            yield return Reload(x,z,"dug out");
        }

        static IEnumerator Under()
        {
            yield return Fall("soil",0,120,45,45);
            var tip=Vector3.up*99;
            foreach(var s in HullForm.Current.skin) if((game.Rotation*s.point).y<tip.y) tip=game.Rotation*s.point;
            double x=East+tip.x, z=North+tip.z;
            float turf=OceanWorld.IntactHeight(x,z), low=(float)game.Local.Position.y+tip.y;
            float yaw=Yaw(), height=(float)game.Local.Position.y;
            float2 way=new(math.cos(yaw),-math.sin(yaw));  // Across the hull
            Say($"lowest skin {turf-low:F1} m below the turf, soil {Strata.Soil(0,x,z,turf,Vector3.up):F1} m");
            // A ramp comes down beside the ship, then a level tunnel passes below it.
            const float bore=1.9f;
            float floor=low-1.2f-bore, drop=turf-floor;
            double sx=x-way.x*(14+drop*1.6f), sz=z-way.y*(14+drop*1.6f);
            for(float t=0;t<1;t+=.125f)
            {
                Dig(sx+way.x*drop*1.6f*t,turf+1-(drop+1)*t,sz+way.y*drop*1.6f*t,bore,new float3(way.x*drop*1.6f,-(drop+1),way.y*drop*1.6f)*.125f,true);
                yield return null;
            }
            for(int i=0;i<10;i++)
            {
                Dig(x+way.x*(-14+2.4f*i),floor,z+way.y*(-14+2.4f*i),bore,new float3(way.x,0,way.y)*2.4f,true);
                yield return null;
            }
            yield return Settle();
            Say($"tunnel below: held {game.Local.Embedded}, moved {game.Local.Position.y-height:F2} m, roof {GroundLedger.Cover(x,floor,z):F1} m, {GroundLog.Order.Count} records");
            Require(game.Local.Embedded && Math.Abs(game.Local.Position.y-height)<.01f,"a tunnel in the rock below leaves the ship where it is");
            Require(GroundLedger.Cover(x,floor,z)>.5f,"the tunnel runs below the hull");
            yield return Shot("dig-wreck-over-tunnel",x,z,new(-way.x*30+way.y*16,14,-way.y*30-way.x*16),new(-way.x*8,-3,-way.y*8),58);
            float eye=floor-turf;
            yield return Lit("dig-wreck-tunnel",x,z,new(-way.x*13,eye+.3f,-way.y*13),new(way.x*6,eye+.1f,way.y*6),72);
            Holes(x,z,22,"over a tunnel below a wreck");
            double rx=x-way.x*(14+drop*.8f), rz=z-way.y*(14+drop*.8f);
            Holes(rx,rz,18,"over the ramp");
            yield return Lit("dig-wreck-ramp",rx,rz,new(-way.x*drop,3,-way.y*drop),new(way.x*3,-drop*.7f,way.y*3),66);
            // Take the rock between them away. The keel shows in the roof.
            for(int i=0;i<4;i++)
            {
                Dig(x+way.x*(-3+2*i),low+.3f,z+way.y*(-3+2*i),1.6f,new float3(way.x,0,way.y)*2);
                yield return null;
            }
            yield return Settle();
            Say($"roof cut open below the keel: held {game.Local.Embedded}, buried {game.Local.Buried*100:F0}%, moved {game.Local.Position.y-height:F2} m");
            yield return Lit("dig-wreck-keel",x,z,new(-way.x*7,eye-.6f,-way.y*7),new(way.x*.5f,low-turf+.6f,way.y*.5f),76);
            yield return Reload(x,z,"over a tunnel");
        }

        static IEnumerator Pit()
        {
            Require(CrashChecks.Find("soil",0,out double x,out double z),"a site with soil");
            game.Local.ManualEntry(x/OceanWorld.Radius,(z-60)/OceanWorld.Radius,OceanWorld.Height(x,z)+60,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            GroundLog.Reset();
            for(int i=0;i<40;i++) yield return null;
            float turf=OceanWorld.IntactHeight(x,z);
            // A quarry 26 m wide and 7 m deep, longer than the ship.
            float half=Fleet.Active.Size.z>30?25:15;
            for(int layer=0;layer<3;layer++)
            for(int lane=0;lane<6;lane++)
            {
                Dig(x-10.5+lane*4.2,turf-.6-layer*2.2,z-half,2.7f,new float3(0,0,2*half),true);
                yield return null;
            }
            yield return Settle();
            float before=Surface(x,z);
            Say($"quarry {turf-before:F1} m deep, {GroundLedger.Count} records");
            yield return Shot("dig-wreck-quarry",x,z,new(26,16,-30),new(0,-5,2),60);
            Holes(x,z,24,"a quarry");
            yield return Fall("soil",0,70,8,70,(x,z));
            float after=float.MaxValue;
            for(int i=-24;i<=24;i++) for(int j=-24;j<=24;j++) after=Mathf.Min(after,Surface(x+i*.5,z+j*.5));
            Say($"after the crash the floor reaches {turf-after:F1} m, ship {turf-game.Local.Position.y:F1} m below the turf, held {game.Local.Embedded}, buried {game.Local.Buried*100:F0}%, {GroundLog.Order.Count} records, {ImpactField.Count} of hulls");
            for(int i=GroundLog.Order.Count-8;i<GroundLog.Order.Count;i++)
                if(GroundLog.Order[i] is { Crash:false } r) Say($"  {r.Change.Kind} at {r.Change.X-x:F1}, {r.Change.Y-turf:F1}, {r.Change.Z-z:F1} run {r.Change.Run} radius {r.Change.Radius:F1}");
            Require(game.Local.Embedded && game.Local.Buried>.2f,"the soil of the quarry floor holds the ship");
            Require(ImpactField.Sample(x+17,z)==0 && ImpactField.Sample(x,z-half-7)==0,"the turf round the quarry has not moved");
            Require(game.Local.Position.y<turf-3,"the ship came down on the floor of the quarry and not on the turf that was there");
            yield return Shot("dig-wreck-in-quarry",x,z,new(26,16,-30),new(0,-5,2),60);
            Holes(East,North,22,"a crash in a quarry");
            yield return Reload(x,z,"a crash in a quarry");
        }

        // A hull stroke into a hole that a crew has dug at for ten minutes. All
        // bites near it are measured again within the frame of the crash.
        static IEnumerator Crowd()
        {
            Require(CrashChecks.Find("soil",0,out double x,out double z),"a site with soil");
            GroundLog.Reset();
            game.Local.ManualEntry(x/OceanWorld.Radius,(z-60)/OceanWorld.Radius,OceanWorld.Height(x,z)+60,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            for(int i=0;i<40;i++) yield return null;
            float turf=OceanWorld.IntactHeight(x,z);
            var random=new System.Random(5);
            float U() => (float)random.NextDouble()*2-1;
            for(int bites=1;bites<=1200;bites++)
            {
                double e=x+5*U(), n=z+5*U();
                GroundLedger.Submit(new GroundChange(GroundKind.Dig,e,OceanWorld.Height(e,n)-.1,n,new float3(U(),.4f*U(),U()),.8f));
                if(bites%8==0) yield return null;
                if(bites is not (100 or 300 or 1200)) continue;
                yield return Settle();
                var clock=System.Diagnostics.Stopwatch.StartNew();
                ImpactField.Lay(OceanWorld.World,new GroundStroke(GroundStroke.Op.Furrow,OceanWorld.World,x+6,z+6,1.5f,3,new Vector2(.7f,.7f),9,.4f,.5f,3));
                double took=clock.Elapsed.TotalMilliseconds;
                float worst=0;
                for(int i=0;i<200 && (i<5 || !GroundDigest.Ready);i++) { yield return null; if(i>0) worst=Mathf.Max(worst,Time.unscaledDeltaTime*1000); }
                Say($"a hull into {bites} bites: {took:F1} ms in its frame, worst frame after it {worst:F0} ms, {GroundLog.Order.Count} records");
            }
            yield return Settle();
            Holes(x,z,14,"a crash into a crowded hole");
            yield return Reload(x,z,"a crowded hole");
        }

        static IEnumerator Dune()
        {
            Require(CrashChecks.Find("dune",1,out double x,out double z),"a dune");
            GroundLog.Reset();
            game.Local.ManualEntry(x/OceanWorld.Radius,(z-34)/OceanWorld.Radius,OceanWorld.Height(x,z-34)+30,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            for(int i=0;i<60;i++) game.weather.Simulate(game,.0001f);
            for(int i=0;i<90;i++) yield return null;
            float turf=OceanWorld.IntactHeight(x,z);
            yield return Shot("dig-wreck-dune-before",x,z,new(11,5.5f,-12),new(0,-1,0),60);
            for(int i=0;i<5;i++)
            {
                Dig(x-2.4+i*1.2,turf-.5-i*.45,z,1.5f,new float3(1.2f,-.4f,0));
                yield return null;
            }
            float freed=Dig(x,turf-2.6,z,1.5f,new float3(2,0,1));
            yield return Settle();
            Say($"pit in a dune {turf-Surface(x,z):F1} m deep, the last bite moved {freed:F1} m3, sand {Strata.Soil(1,x,z,turf,Vector3.up):F1} m");
            Require(Surface(x,z)<turf-2,"a pit in a dune is open");
            yield return Shot("dig-wreck-dune-pit",x,z,new(11,5.5f,-12),new(0,-1,0),60);
            yield return Shot("dig-wreck-dune-edge",x,z,new(5.5f,2.2f,-5),new(-.5f,-2,.5f),66);
            yield return Shot("dig-wreck-dune-far",x,z,new(45,18,-50),new(0,-1,0),44);
            Holes(x,z,16,"a pit in a dune");
            // Then a hull comes down beside it and lies across its rim.
            yield return Fall("dune",1,90,8,60,(x+5,z-2));
            yield return Shot("dig-wreck-dune-crash",x,z,new(24,11,-24),new(3,-1,0),56);
            Holes(x,z,24,"a crash into a pit in a dune");
            yield return Reload(x,z,"a crash into a pit in a dune");
        }

        public static IEnumerator Visit(Expedition expedition,string wanted,CrashChecks.Camera photograph)
        {
            game=expedition;
            shot=photograph;
            failed=false;
            bool Has(string name) => wanted=="dig-wreck" || wanted.Contains(name);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            if(Has("out")) yield return Out();
            if(Has("under")) yield return Under();
            if(Has("pit")) yield return Pit();
            if(Has("dune")) yield return Dune();
            if(Has("crowd")) yield return Crowd();
            if(failed) throw new InvalidOperationException("Some ground check failed, see above");
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    // The great rocks as a player meets them: walked up to, stood on, fired at with
    // the hose, flown into, and passed at 45 m.
    public static partial class LookViews
    {
        static List<(Crag crag,MeshCollider body)> CragSolid => (List<(Crag crag,MeshCollider body)>)Get(Crags,"solid");

        static void CragSays(bool good,string what)
        {
            if(good) Debug.Log("LOOK crag-touch PASS "+what);
            else Debug.LogError("LOOK crag-touch MISS "+what);
        }

        // What stops a boot against what is drawn close by, on the same rays.
        static void CragSkin(string label)
        {
            Physics.SyncTransforms();
            var shapes=(CragShapes)Get(Crags,"shapes");
            var drawn=new GameObject("Drawn rock").AddComponent<MeshCollider>();
            foreach(var kind in CragSolid.GroupBy(s=>CragShapes.Forms[s.crag.form].Kind))
            {
                int rays=0,lost=0,under=0;
                var gaps=new List<float>();
                foreach(var (crag,body) in kind)
                {
                    drawn.transform.SetPositionAndRotation(body.transform.position,body.transform.rotation);
                    drawn.transform.localScale=body.transform.lossyScale;
                    drawn.sharedMesh=shapes[crag.form,0];
                    Physics.SyncTransforms();
                    var middle=body.bounds.center;
                    float reach=body.bounds.extents.magnitude;
                    // Straight down at the root, where the first check looked.
                    if(Felt(body.transform.position+Plumb*(crag.High+6),-Plumb,crag.High+12,out var top) && top.collider.name=="Ocean island") under++;
                    for(int d=0;d<7;d++)
                    {
                        var way=d==6 ? -Plumb : Quaternion.AngleAxis(60*d,Plumb)*Vector3.ProjectOnPlane(Vector3.forward,Plumb).normalized;
                        var side=Vector3.Cross(way,d==6?Vector3.right:Plumb).normalized;
                        var other=Vector3.Cross(way,side);
                        for(int j=-6;j<=6;j++) for(int i=-6;i<=6;i++)
                        {
                            var ray=new Ray(middle-way*(reach+1)+(side*i+other*j)*(reach/6.5f),way);
                            bool a=drawn.Raycast(ray,out var seen,2*reach+2), b=body.Raycast(ray,out var felt,2*reach+2);
                            if(!a && !b) continue;
                            rays++;
                            if(a!=b)
                            {
                                // A ray past the very edge says nothing. Look a hand to each side.
                                var other_=a ? body : drawn;
                                bool edge=false;
                                foreach(var off in new[]{side,-side,other,-other}) edge|=other_.Raycast(new Ray(ray.origin+.15f*off,way),out _,2*reach+2);
                                if(!edge) lost++;
                            }
                            else gaps.Add(Mathf.Abs(Vector3.Dot(seen.point-felt.point,seen.normal)));
                        }
                    }
                }
                gaps.Sort();
                if(gaps.Count==0) continue;
                Debug.Log(FormattableString.Invariant($"LOOK crag-touch skin {label} {kind.Key}: {kind.Count()} rocks, {rays} rays, only drawn or only solid {lost}, apart 50% {gaps[gaps.Count/2]:F3} 95% {gaps[(int)(.95f*(gaps.Count-1))]:F3} most {gaps[^1]:F3} m, root under the soil {under}"));
                CragSays(lost<.01f*rays && gaps[(int)(.95f*(gaps.Count-1))]<.25f,$"{label} {kind.Key} is solid where it is drawn");
            }
            UnityEngine.Object.Destroy(drawn.gameObject);
        }

        // Land the ship on open ground close to a rock, as a pilot would.
        static bool CragBerth(in Crag crag)
        {
            for(float r=crag.Reach+22;r<120;r+=7)
            for(int k=0;k<16;k++)
            {
                double e=crag.east+r*Math.Cos(k*Math.PI/8), n=crag.north+r*Math.Sin(k*Math.PI/8);
                if(OceanWorld.OverlapsRock(e,n,15) || !OceanWorld.TryLand(e,n,out float floor,out var up) || floor<1.5f || up.y<.985f) continue;
                (groundEast,groundNorth)=(e,n);
                return true;
            }
            return false;
        }

        static IEnumerator CragWalk(string name,Crag crag,Vector3 from,bool fire)
        {
            if(!CragBerth(in crag)) { CragSays(false,name+" has no open ground for the ship"); yield break; }
            game.enabled=true;
            Set("InOrbit",false);
            SitMinute(Expedition.Station.Helm);
            Drop(.4f,0,Quaternion.identity,false);
            yield return Frames(150);
            SitMinute(Expedition.Station.Walking);
            Vector3 Root() => Place(crag.east,crag.north,crag.height);
            // The stone nearest to the asked side from which nothing else is in the way.
            Vector3 start=default;
            bool open=false;
            for(int k=0;k<16 && !open;k++)
            {
                var way=Quaternion.AngleAxis((k%2==0?1:-1)*(k+1)/2*22.5f,Vector3.up)*from;
                double e=crag.east+way.x*(crag.Reach+4), n=crag.north+way.z*(crag.Reach+4);
                start=Place(e,n,OceanWorld.IntactHeight(e,n));
                open=Felt(start+Plumb*12,-Plumb,20,out var bed) && bed.collider.name=="Ocean island" && Vector3.Dot(bed.normal,Plumb)>.8f;
            }
            if(!open) { CragSays(false,name+" has no open side to walk from"); yield break; }
            Place(start,0);
            yield return Frames(30);
            var feet=game.transform;
            float level=HeightOf(feet.position), high=level;
            var was=feet.position;
            int still=0,frames=0;
            for(;frames<420 && still<30;frames++)
            {
                var to=Root();
                to+=Plumb*Vector3.Dot(game.eyes.transform.position-to,Plumb);
                Look(to);
                Press(Key.W);
                yield return Frames(1);
                still=(feet.position-was).magnitude<.006f ? still+1 : 0;
                was=feet.position;
                high=Mathf.Max(high,HeightOf(was));
                if(Vector3.ProjectOnPlane(Root()-was,Plumb).magnitude<.4f) break;
            }
            Press();
            yield return Frames(10);
            float left=Vector3.ProjectOnPlane(Root()-feet.position,Plumb).magnitude;
            var eye=game.eyes.transform;
            bool face=Felt(eye.position,eye.forward,3,out var wall) && wall.collider.name=="Fractured basalt";
            // From inside a rock one sees its back faces, which no ray meets, so ask from outside.
            bool inside=Felt(eye.position+Plumb*(crag.High+20),-Plumb,crag.High+20,out var roof) && roof.collider.name=="Fractured basalt" &&
                !Physics.Raycast(eye.position,Plumb,crag.High+20) && !Physics.Raycast(eye.position,-Plumb,3);
            CragSays(!inside,FormattableString.Invariant($"walk {name}: {frames} frames, {left:F2} m from its middle, climbed {high-level:F2} m, rock ahead {face}{(face?$" at {wall.distance:F2} m":"")}, grounded {game.Feet.Grounded}, outside {game.Outside}, solid {CragSolid.Count}, ship {feet.position.magnitude:F0} m away"));
            Save("crag-walk-"+name);
            if(fire) yield return CragFire(name);

            // On the highest place that is flat enough for two boots.
            Physics.SyncTransforms();
            RaycastHit best=default;
            float top=float.NegativeInfinity;
            for(int j=-12;j<=12;j++) for(int i=-12;i<=12;i++)
            {
                var p=Root()+Plumb*(crag.High+8)+new Vector3(i,0,j)*(crag.Reach/12);
                if(!Felt(p,-Plumb,crag.High+12,out var hit) || hit.collider.name!="Fractured basalt" || Vector3.Dot(hit.normal,Plumb)<.86f || HeightOf(hit.point)<=top) continue;
                (best,top)=(hit,HeightOf(hit.point));
            }
            if(!best.collider) { CragSays(false,name+" has no top to stand on"); yield break; }
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            feet.position=best.point+Plumb*.06f;
            motor.enabled=true;
            Physics.SyncTransforms();
            var out_=Vector3.ProjectOnPlane(feet.position,Plumb);
            Face(Quaternion.LookRotation(-out_).eulerAngles.y,14);
            yield return Frames(90);
            float slid=Vector3.ProjectOnPlane(feet.position-best.point,Plumb).magnitude, sank=top-HeightOf(feet.position);
            CragSays(game.Feet.Grounded && slid<.3f && Mathf.Abs(sank)<.15f,FormattableString.Invariant($"stand {name}: {top-OceanWorld.IntactHeight(crag.east,crag.north):F1} m above the ground, slid {slid:F2}, sank {sank:F2}, grounded {game.Feet.Grounded}"));
            Save("crag-top-"+name);
        }

        // The hose at arm's length from the face, as somebody who wants the rock would hold it.
        static IEnumerator CragFire(string name)
        {
            if(game.Pack.Store.Holds(Inventory.Tool.Mover)==0) game.Pack.Store.Add(Inventory.Tool.Mover,1);
            yield return Grip(Inventory.Tool.Mover);
            var eye=game.eyes.transform;
            var tool=game.Cutter;
            float held=tool.Hopper;
            int load=GroundLedger.For(OceanWorld.World)?.log.Count??0, met=0, flowed=0;
            string said="";
            void Hear(string text) => said=text;
            tool.Said+=Hear;
            for(int i=0;i<150;i++)
            {
                Squeeze(MouseButton.Left);
                Press();
                yield return Frames(1);
                if(i<10 || !Felt(eye.position,eye.forward,GroundTool.Range,out var hit) || hit.collider.name!="Fractured basalt") continue;
                met++;
                if(tool.Flow!=GroundTool.Work.None) flowed++;
                if(i==80) Save("crag-fire-"+name);
            }
            tool.Said-=Hear;
            Squeeze(null);
            yield return Frames(40);
            CragSays(met>100 && flowed==0 && said.StartsWith("Solid rock"),FormattableString.Invariant($"fire {name}: on rock {met} frames, flowing {flowed}, canister {held:F2} to {tool.Hopper:F2} m3, marks in the ledger {load} to {GroundLedger.For(OceanWorld.World)?.log.Count??0}, message '{said}'"));
        }

        static void CragShip(string name,Crag crag,float speed,float lead,bool down)
        {
            const float dt=1f/30;
            var pieces=HullSweep.Hull.ToArray().Concat(HullSweep.Fairings.ToArray()).ToArray();
            float bow=pieces.Max(b=>b.max.z), keel=-pieces.Min(b=>b.min.y);
            var probe=new GameObject("Hull clearance").AddComponent<BoxCollider>();
            probe.enabled=false;
            float Depth(Vector3 offset,Quaternion pose)
            {
                float worst=0;
                foreach(var rock in Physics.OverlapSphere(offset,32))
                {
                    if(rock.name!="Fractured basalt") continue;
                    foreach(var b in pieces)
                    {
                        probe.size=b.size;
                        if(HullSweep.Inside(probe,offset+pose*b.center,pose,rock,out _,out float depth)) worst=Mathf.Max(worst,depth);
                    }
                }
                return worst;
            }
            try
            {
                for(int k=0;k<16;k++)
                {
                    var pose=Quaternion.Euler(0,22.5f*k,0);
                    var way=down ? Vector3.down : pose*Vector3.forward;
                    float far=down ? 12 : crag.Reach+bow+3;
                    float height=down ? crag.height+crag.High+keel+2 : crag.height+.55f*crag.High;
                    double e=crag.east-(down?0:way.x*far), n=crag.north-(down?0:way.z*far);
                    // Only the rock may be in the way.
                    bool clear=true;
                    for(float s=-bow-lead;!down && clear && s<far;s+=3)
                        clear=OceanWorld.IntactHeight(e+way.x*s,n+way.z*s)<height-keel-1;
                    if(!clear) continue;
                    game.damage.Service();
                    game.StopTurn(pose);
                    Glide(e,n,height,Vector3.zero,20);
                    Physics.SyncTransforms();
                    if(Depth(default,Quaternion.identity)>0) continue;
                    var inverse=Quaternion.Inverse(game.Rotation);
                    float gap=0;
                    while(gap<far && Depth(inverse*(way*gap),Quaternion.identity)==0) gap+=.1f;
                    if(gap>=far) continue;
                    float run=gap-Mathf.Max(.5f,lead);
                    float time=(gap-run)/speed;
                    Glide(e+(down?0:way.x*run),n+(down?0:way.z*run),height-(down?run:0),way*speed+(down?Vector3.zero:Vector3.up*(4.5f*time)),down?2:20);
                    Physics.SyncTransforms();
                    var local=game.Local;
                    int before=local.ImpactCount, when=-1;
                    float depth=0, lost=0;
                    string what="nothing";
                    int frames=(int)(time/dt)+(down?90:30);
                    for(int f=0;f<frames;f++)
                    {
                        var prior=game.Rotation;
                        double x=local.Latitude*OceanWorld.Radius, z=local.Longitude*OceanWorld.Radius;
                        float y=local.Position.y;
                        var v=local.Velocity;
                        if(local.Rotating) game.StopTurn(local.ContactTurn(dt)*prior);
                        local.Tick(game,Vector3.zero,dt,prior);
                        var travel=new Vector3((float)(local.Latitude*OceanWorld.Radius-x),local.Position.y-y,(float)(local.Longitude*OceanWorld.Radius-z));
                        var turned=Quaternion.Inverse(prior);
                        depth=Mathf.Max(depth,Depth(turned*travel,turned*game.Rotation));
                        lost=Mathf.Max(lost,(local.Velocity-v).magnitude);
                        if(when<0 && local.ImpactCount>before) (when,what)=(f,local.Contacts.Latest().FirstOrDefault().What);
                        game.weather.Simulate(game,dt);
                        Physics.SyncTransforms();
                    }
                    CragSays(depth<.05f && (when>=0 || down),FormattableString.Invariant($"ship {name} at {speed:F0} m/s from {gap-run:F1} m: touched '{what}' in frame {when}, {depth*1000:F0} mm inside at most, lost {lost:F1} m/s in one step, then {local.Velocity:F1}, hull {game.damage.Integrity:F0}, {local.Position.y-crag.height:F1} m over its root of {crag.High:F1} m"));
                    return;
                }
                CragSays(false,$"ship {name} at {speed:F0} m/s found no free way in");
            }
            finally { UnityEngine.Object.Destroy(probe.gameObject); }
        }

        // Views of their own, so that several machines can share the work.
        [LookView("crag-walk")]
        static IEnumerator CragWalks(Vector3 spot,Vector3 light) => CragFeet(("tor",CragShapes.Kind.Tor),("wall",CragShapes.Kind.Wall));

        [LookView("crag-stones")]
        static IEnumerator CragStones(Vector3 spot,Vector3 light) => CragFeet(("block",CragShapes.Kind.Block),("boulder",CragShapes.Kind.Boulder));

        static IEnumerator CragFeet(params (string name,CragShapes.Kind kind)[] rocks)
        {
            deadline+=3000;
            yield return CragLand(true);
            game.GetComponent<Instruments>().enabled=true;
            foreach(var (name,kind) in rocks)
            {
                game.enabled=false;
                if(kind==CragShapes.Kind.Boulder)
                {
                    if(!CragShore(out cragEast,out cragNorth)) { Debug.Log("LOOK crag-touch no boulders in reach"); continue; }
                    yield return CragStand(cragEast,cragNorth);
                }
                var all=CragsOf(kind);
                if(all.Count==0) { CragSays(false,"no "+name); continue; }
                Crag best=default;
                bool found=false;
                foreach(var c in kind==CragShapes.Kind.Tor || kind==CragShapes.Kind.Wall ? all.Take(40) : all)
                    if(CragBerth(in c) && OceanWorld.IntactHeight(c.east,c.north)>1) { (best,found)=(c,true); break; }
                if(!found) { CragSays(false,name+" none with open ground beside it"); continue; }
                yield return CragStand(best.east,best.north);
                CragSkin(name);
                var front=(Vector3)Unity.Mathematics.math.rotate(best.turn,new Unity.Mathematics.float3(0,0,1));
                front.y=0;
                yield return CragWalk(name,best,front.normalized,kind is CragShapes.Kind.Tor or CragShapes.Kind.Wall);
                if(kind==CragShapes.Kind.Wall) yield return CragWalk("wall-back",best,-front.normalized,false);
            }
            game.enabled=true;
        }

        [LookView("crag-ship")]
        static IEnumerator CragShips(Vector3 spot,Vector3 light)
        {
            deadline+=3000;
            yield return CragLand(true);
            Set("InOrbit",false);
            SitMinute(Expedition.Station.Helm);
            foreach(string off in new[]{"GearDown","EngineOn","Holding"}) Set(off,false);
            Set("EngineSpool",0f);
            Set("ThrustCut",true);
            var tor=CragBest(CragsOf(CragShapes.Kind.Tor));
            yield return CragStand(tor.east,tor.north);
            for(int i=0;i<200 && Legs.Moving;i++) { game.weather.Simulate(game,1f/30); yield return Frames(1); }
            CragShip("tor",tor,4,0,false);
            CragShip("tor",tor,40,0,false);
            CragShip("tor-far",tor,150,110,false);
            CragShip("tor-top",tor,2,0,true);
            var wall=CragsOf(CragShapes.Kind.Wall);
            if(wall.Count>0) { CragShip("wall",wall[0],20,0,false); CragShip("wall-top",wall[0],2,0,true); }
            game.enabled=true;
        }

        // ffmpeg -f mjpeg -r 30 -i crag-pass.mjpeg.txt makes the film.
        [LookView("crag-pass-film")]
        static IEnumerator CragPassFilm(Vector3 spot,Vector3 light)
        {
            deadline+=3000;
            HideShip(true);
            yield return CragLand(true);
            const float speed=75;
            const int length=450;
            // Along the way with the most high rocks beside it.
            var high=Crags.All().Where(c=>c.High>5).ToList();
            var way=Vector3.forward;
            int most=-1;
            for(int k=0;k<12;k++)
            {
                var d=Quaternion.Euler(0,30*k,0)*Vector3.forward;
                int n=high.Count(c=> { double x=c.east-cragEast,z=c.north-cragNorth; return Math.Abs(x*d.z-z*d.x)<120 && x*d.x+z*d.z>0; });
                if(n>most) (most,way)=(n,d);
            }
            double east=cragEast-way.x*350, north=cragNorth-way.z*350;
            var floor=new float[length+240];
            for(int i=0;i<floor.Length;i++) floor[i]=Mathf.Max(0,OceanWorld.IntactHeight(east+way.x*speed/30*i,north+way.z*speed/30*i));
            // The ship follows the land, not each hump of it.
            float Over(int i) { float sum=0; for(int k=-60;k<=60;k++) sum+=floor[Mathf.Clamp(i+k,0,floor.Length-1)]; return sum/121+45; }
            yield return CragStand(east,north);
            Time.captureDeltaTime=1f/30;
            game.StopTurn(Quaternion.identity);
            using var film=File.Create(Path.Combine(Folder,"crag-pass.mjpeg.txt"));
            var known=new HashSet<(double,double)>();
            int late=0, before=0, levels=0, bare=0, close=0;
            long skipped=0, weighed=0;
            float worst=0;
            for(int i=-60;i<length;i++)
            {
                int at=Mathf.Max(0,i);
                double e=east+way.x*speed/30*i, n=north+way.z*speed/30*i;
                float y=Over(at);
                game.Local.ManualEntry(e/OceanWorld.Radius,n/OceanWorld.Radius,y,way*speed);
                game.weather.Simulate(game,1f/30);
                game.eyes.transform.SetPositionAndRotation(Vector3.zero,Quaternion.LookRotation(way*.99f+Vector3.down*.16f));
                game.eyes.fieldOfView=62;
                if(i%20==0) HideShip(true);
                yield return Frames(1);
                // A rock that was not laid a picture ago must still be under the ground.
                foreach(var c in Crags.All())
                {
                    if(!known.Add((c.east,c.north)) || i<0) continue;
                    double dx=c.east-e, dz=c.north-n, dy=c.height-y;
                    float metres=(float)Math.Sqrt(dx*dx+dy*dy+dz*dz), shows=c.High*(1-CragField.Sunk(c.High,metres));
                    worst=Mathf.Max(worst,shows);
                    if(shows>.3f) late++;
                    float once=60+85*c.High;
                    if(c.High*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.86f*once,once,metres)))>.3f) before++;
                }
                if(i<0) continue;
                levels=Math.Max(levels,Crags.Triangles);
                (skipped,weighed)=(skipped+Crags.Skipped,weighed+Crags.Weighed);
                // Looked up rock by rock: whatever is this near must be solid, whichever square it is in.
                var bodies=new HashSet<(double,double)>(CragSolid.Select(s=>(s.crag.east,s.crag.north)));
                foreach(var c in Crags.All())
                {
                    double dx=c.east-e, dz=c.north-n;
                    if(Math.Sqrt(dx*dx+dz*dz)-c.Reach>29) continue;
                    close++;
                    if(!bodies.Contains((c.east,c.north))) bare++;
                }
                film.Write(Jpeg());
            }
            HideShip(false);
            game.enabled=true;
            CragSays(late==0,FormattableString.Invariant($"pass at 45 m and {speed} m/s for {length/30} s: {late} rocks came into view whole, highest {worst:F2} m, by the old range {before}, at most {levels} triangles"));
            CragSays(bare==0 && close>0 && skipped>0,FormattableString.Invariant($"solid on the pass: {bare} of {close} near rocks without a body, {skipped/length} rocks a frame left out by their square, {weighed/length} looked at"));
        }
    }
}

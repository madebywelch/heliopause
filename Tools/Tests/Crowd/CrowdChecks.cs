using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Unity.Mathematics;
using UnityEngine;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // People walking round two ships, drawn as they were and as a crowd, with
    // the time each way takes. Compiled beside the game by Look/render.sh.
    public static class CrowdChecks
    {
        const int Steps=48;
        sealed class Walker
        {
            internal Vector3[] path=new Vector3[Steps+1];
            internal float at, pace, length, look;
            internal Vector3 feet, velocity;
            internal Quaternion facing;
            internal CrewSuit suit;
        }

        static Expedition game;
        static readonly List<Walker> people=new();
        static Func<int,IEnumerator> frames;
        static Action<string> save;
        static Throng crowd;
        static int count;
        static bool old, still;
        static double spent;
        static int ticks;

        static bool Floor(Vector3 p,out Vector3 at)
        {
            at=default;
            var hits=Physics.RaycastAll(p+Vector3.up*60,Vector3.down,140,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance));
            foreach(var hit in hits)
            {
                if(!GroundBed.Terrain(hit.collider)) continue;
                at=hit.point;
                return hit.normal.y>.8f;
            }
            return false;
        }

        // Clear of both hulls, on dry ground.
        static bool Open(Vector3 p,Vector3 other) =>
            !(Mathf.Abs(p.x)<7.5f && Mathf.Abs(p.z)<17) && !(Mathf.Abs(p.x-other.x)<9 && Mathf.Abs(p.z-other.z)<17);

        static void Gather(int n,Vector3 other)
        {
            var random=new System.Random(77);
            float F() => (float)random.NextDouble();
            for(int tries=0;people.Count<n && tries<n*60;tries++)
            {
                // Most stand between the ships. The rest thin out to 180 m.
                float reach=people.Count<10?7:people.Count%5<2?26:people.Count%5<4?70:180;
                float turn=F()*2*Mathf.PI, far=Mathf.Sqrt(F())*reach;
                var middle=(people.Count<10?new Vector3(other.x*.47f,0,-10):other*.5f)+new Vector3(Mathf.Cos(turn),0,Mathf.Sin(turn))*far;
                float round=1.2f+4*F(), first=F()*7, wide=.6f+.8f*F();
                var w=new Walker{pace=.7f+1.1f*F(),look=F()*20-10,at=F()};
                bool good=true;
                for(int i=0;i<=Steps && good;i++)
                {
                    float t=first+2*Mathf.PI*i/Steps;
                    var p=middle+new Vector3(Mathf.Cos(t)*round,0,Mathf.Sin(t)*round*wide);
                    good=Open(p,other) && Floor(p,out w.path[i]);
                    if(i>0) w.length+=(w.path[i]-w.path[i-1]).magnitude;
                }
                if(!good) continue;
                // One in seven stands and looks about.
                if(people.Count%7==3) w.pace=0;
                people.Add(w);
            }
            Debug.Log($"LOOK crowd found room for {people.Count} of {n}");
        }

        static void Move(Walker w,float dt)
        {
            w.at=Mathf.Repeat(w.at+w.pace*dt/w.length,1);
            float s=w.at*Steps;
            int i=Mathf.Min(Steps-1,(int)s);
            var leg=w.path[i+1]-w.path[i];
            w.feet=Vector3.Lerp(w.path[i],w.path[i+1],s-i);
            var ahead=w.path[(i+2)%Steps]-w.path[(i+1)%Steps];
            var way=Vector3.Lerp(leg.normalized,ahead.normalized,s-i);
            way.y=0;
            w.facing=Quaternion.LookRotation(way);
            w.velocity=leg.normalized*w.pace;
        }

        // What the crew display does with everybody once a frame.
        static void Tick(float dt)
        {
            for(int i=0;i<count;i++) Move(people[i],still?0:dt);
            var clock=Stopwatch.StartNew();
            if(old)
                for(int i=0;i<count;i++)
                {
                    var w=people[i];
                    w.suit??=new CrewSuit(game,i);
                    w.suit.Show(w.feet,w.facing,w.look,still?Vector3.zero:w.velocity,false,false,dt);
                }
            else
            {
                for(int i=0;i<count;i++)
                {
                    var w=people[i];
                    crowd.Walk(i,i,w.feet,w.facing,still?Vector3.zero:w.velocity,w.look,false,true,true,true);
                }
                crowd.Draw(game.eyes,dt);
            }
            spent+=clock.Elapsed.TotalMilliseconds;
            ticks++;
        }

        static IEnumerator Run(int n)
        {
            for(int i=0;i<n;i++) { Tick(Time.deltaTime); yield return frames(1); }
        }

        static void Clear()
        {
            foreach(var w in people) { w.suit?.Dispose(); w.suit=null; }
        }

        static void Look(Vector3 eye,Vector3 at,float fov)
        {
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(at-eye));
            game.eyes.fieldOfView=fov;
        }

        static bool Compiling =>
            #if UNITY_EDITOR
                UnityEditor.ShaderUtil.anythingCompiling;
            #else
                false;
            #endif

        static double Middle(List<double> v) { if(v.Count==0) return 0; v.Sort(); return v[v.Count/2]; }

        sealed class Cost { internal readonly List<double> gpu=new(), main=new(), render=new(), own=new(); }

        static IEnumerator Measure(Cost to,int frameCount)
        {
            yield return Run(12);
            while(Compiling) yield return Run(1);
            var timing=new FrameTiming[1];
            spent=ticks=0;
            for(int i=0;i<frameCount;i++)
            {
                FrameTimingManager.CaptureFrameTimings();
                yield return Run(1);
                if(FrameTimingManager.GetLatestTimings(1,timing)==0) continue;
                if(timing[0].gpuFrameTime>0) to.gpu.Add(timing[0].gpuFrameTime);
                to.main.Add(timing[0].cpuMainThreadFrameTime);
                to.render.Add(timing[0].cpuRenderThreadFrameTime);
            }
            to.own.Add(spent/ticks);
        }

        // The crowd's own solver against the rig it was copied from.
        static void Poses()
        {
            var stage=new GameObject("Stage",typeof(BoxCollider));
            stage.transform.position=new(0,300,0);
            stage.transform.localScale=new(60,1,60);
            Physics.SyncTransforms();
            var at=new Vector3(0,300.5f,0);
            var suit=new CrewSuit(game,1);
            var mine=new SuitGait{Phase=.5f};
            var parcel=new Shipment();
            string[] names={"Spine","SuitHelmet","LeftArm pivot","RightArm pivot","LeftForearm pivot","RightForearm pivot","LeftGlove pivot","RightGlove pivot",
                "LeftLeg pivot","RightLeg pivot","LeftShin pivot","RightShin pivot","LeftBoot pivot","RightBoot pivot"};
            var worst=new float[names.Length];
            float turned=0, drift=0;
            Vector3 lastLeft=default,lastRight=default;
            bool liftedLeft=false,liftedRight=false;
            var air=typeof(CrewSuit).GetField("lungs",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var bones=new Unity.Collections.NativeArray<SuitPose.Bone>(SuitPose.Bones,Unity.Collections.Allocator.Persistent);
            foreach(var (velocity,crouch) in new[]{(Vector3.zero,false),(Vector3.forward*1.3f,false),(Vector3.forward*Footing.GroundSprint,false),
                (Vector3.back*1.1f,false),(Vector3.right*1.2f,false),(new Vector3(-1,0,1),false),(Vector3.forward*.8f,true)})
            for(int i=0;i<90;i++)
            {
                bool pivot=velocity==Vector3.zero;
                var facing=Quaternion.Euler(0,pivot?Mathf.Clamp(60-Mathf.Abs(i-30)*2,0,60):0,0);
                if(pivot && i==19) { suit.Hide(); suit.Adopt(mine); }
                suit.Show(at,facing,12,velocity,false,crouch,1/60f);
                mine.Step(velocity,facing,true,crouch,12,1,i==0 && pivot,1/60f);
                if(pivot)
                {
                    if(!suit.Legs(out _,out var left,out _,out var right,out _,out _)) throw new InvalidOperationException("Missing boots");
                    if(Vector3.Dot(right-left,facing*Vector3.right)<.15f) throw new InvalidOperationException("Crossed boots");
                    if(i>0) drift=Mathf.Max(drift,Mathf.Min(Vector3.Distance(left,lastLeft),Vector3.Distance(right,lastRight)));
                    liftedLeft|=left.y>at.y+.04f;
                    liftedRight|=right.y>at.y+.04f;
                    lastLeft=left;
                    lastRight=right;
                }
                SuitPose.Solve(mine,float2.zero,game.Feet.SuitRest,((Respiration)air.GetValue(suit)).Swell,bones,0);
                if(!pivot && i<30) continue;
                bool holding=i%4!=0;
                if(holding)
                {
                    bool carrying=i%4==3;
                    var grip=new SuitPose.Grip{Lift=1,Scoped=i%4==1,Hang=carrying?.22f:0};
                    if(carrying) suit.Carry(parcel);
                    else suit.Hold(Inventory.Tool.Grip,grip.Scoped,GripMode.Dig);
                    SuitPose.Hold(mine,ref grip,bones,0);
                }
                else suit.Carry(null);
                var root=GameObject.Find("Crew 1").transform.Find("Walking suit");
                foreach(var t in root.GetComponentsInChildren<Transform>())
                {
                    int k=Array.IndexOf(names,t.name);
                    if(k<0) continue;
                    var b=bones[k];
                    var expected=at+facing*(Vector3)(holding && k==SuitPose.Glove+1?b.Shift.xyz:SuitPose.Point(b,k));
                    worst[k]=Mathf.Max(worst[k],(t.position-expected).magnitude);
                    if(k!=1) turned=Mathf.Max(turned,Quaternion.Angle(t.rotation,facing*(Quaternion)b.Turn));
                }
            }
            Debug.Log("LOOK crowd pose error mm "+string.Join(" ",names.Select((n,i)=>FormattableString.Invariant($"{n.Replace(" pivot","")}:{worst[i]*1000:F2}")))+FormattableString.Invariant($" turn {turned:F3} deg"));
            Debug.Log($"LOOK crowd turn support drift {drift*1000:F2} mm, lifted {liftedLeft}/{liftedRight}");
            if(!liftedLeft || !liftedRight || drift>.001f) throw new InvalidOperationException("Standing turn lost its footing.");
            if(worst.Max()>.001f || turned>.2f) throw new InvalidOperationException("The crowd no longer walks like the suit.");
            Array.Clear(worst,0,worst.Length);
            turned=0;
            var door=Door();
            var deck=Rungway.Deck(new ShipPlan.Ladder { foot=Vector3.right*2.8f,top=new(2.44f,2.1f,0) },0,float.NegativeInfinity,new Rungway());
            var turn=Quaternion.Euler(7,41,3);
            var rig=(SuitRig)typeof(CrewSuit).GetField("rig",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(suit);
            var joints=rig.Spine.parent.GetComponentsInChildren<Transform>(true);
            foreach(var way in new[]{door,deck})
            for(int i=0;i<=120;i++)
            {
                var feet=at+turn*way.Root(way.Most*i/120);
                var facing=turn*way.Facing;
                var tie=new CrewSuit.Tie { Ship=ShipType.Swift,Deck=at,Turn=turn,Rungs=way };
                suit.Show(feet,facing,12,Vector3.zero,false,false,1/60f,default,false,tie,true,1);
                var targets=SuitPose.Targets(way,Quaternion.Inverse(turn)*(feet-at));
                SuitPose.Climb(targets,SuitGait.Nod(suit.Stride.Look),game.Feet.SuitRest,((Respiration)air.GetValue(suit)).Swell,bones,0);
                for(int k=0;k<names.Length;k++)
                {
                    var joint=Array.Find(joints,t=>t.name==names[k]);
                    bool glove=k==SuitPose.Glove || k==SuitPose.Glove+1;
                    var expected=feet+facing*(Vector3)(glove?bones[k].Shift.xyz:SuitPose.Point(bones[k],k));
                    worst[k]=Mathf.Max(worst[k],Vector3.Distance(joint.position,expected));
                    var actual=glove?(k==SuitPose.Glove?rig.Left:rig.Right).Working.skin.transform:joint;
                    if(k!=SuitPose.Helmet) turned=Mathf.Max(turned,Quaternion.Angle(actual.rotation,facing*(Quaternion)bones[k].Turn));
                }
            }
            Debug.Log("LOOK ladder pose error mm "+string.Join(" ",names.Select((n,i)=>FormattableString.Invariant($"{n.Replace(" pivot","")}:{worst[i]*1000:F2}")))+FormattableString.Invariant($" turn {turned:F3} deg"));
            if(!(worst.Max()<=.001f && turned<=.2f)) throw new InvalidOperationException("Crowd ladder pose differs from the suit.");
            suit.Dispose();
            bones.Dispose();
            UnityEngine.Object.Destroy(stage);
        }

        static void Levels(string label)
        {
            Debug.Log(FormattableString.Invariant($"LOOK {label} levels {string.Join("/",Enumerable.Range(0,6).Select(l=>crowd.At(0,l)))} draws {crowd.Submitted} triangles {crowd.Triangles}"));
        }

        // The nearest friend keeps a full rig. The others recede through the
        // crowd levels, all with the same gear on the same stretch of ground.
        static IEnumerator Clothes(float side,bool faces)
        {
            using var display=new CrewDisplay(game);
            using var channel=new CrewGear(game.Crew,game);
            const System.Reflection.BindingFlags fields=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var channels=typeof(CrewSession).GetField("channels",fields);
            var saved=channels.GetValue(game.Crew);
            var active=(IDictionary)typeof(CrewGear).GetField("active",fields).GetValue(channel);
            var pilots=new CrewPilot[5];
            pilots[0]=new CrewPilot{Peer=0,Heard=true,Ship=game.Hull.Id,Frame=game.CaptureShip()};
            var origin=new Vector3(side*16,0,-24);
            if(!Floor(origin,out var ground)) throw new InvalidOperationException("No ground at the viewpoint");
            var eye=ground+Vector3.up*1.56f;
            Look(eye,eye+new Vector3(0,faces?-.055f:-.095f,1),faces?24:34);
            int peer=0;
            // The two nearest keep their rigs. Put the next two in plain sight.
            var group=faces?new[]{(2,-19,151),(2,20,204),(3,-6,166),(5,7,191)}
                :new[]{(5,-16,149),(14,-3,210),(20,7,154),(45,15,204)};
            foreach(var (distance,angle,turn) in group)
            {
                var point=origin+Quaternion.Euler(0,angle,0)*Vector3.forward*distance;
                if(!Floor(point,out var feet)) throw new InvalidOperationException($"No ground at {distance} m");
                var from=pilots[0].Frame;
                (from.Feet,from.Facing,from.Walking,from.Pitch)=(feet,Quaternion.Euler(0,turn,0),Vector3.zero,0);
                (from.Seated,from.Grounded,from.Outside,from.Lost)=(false,false,true,true);
                peer++;
                pilots[peer]=new CrewPilot{Peer=peer,Heard=true,Ship=game.Hull.Id,Frame=from};
                active[peer]=new CrewGear.State{Outfit=Outfit.Clothes};
            }
            channels.SetValue(game.Crew,new CrewReplica[]{channel});
            try
            {
                int settled=0;
                for(int i=0;i<900 && settled<40;i++)
                {
                    display.Tick(pilots,pilots[0],1f/30);
                    display.Crowd(1f/30);
                    if(game.Throng.ReadyToWalk(Outfit.Clothes) && !Compiling) settled++;
                    yield return frames(1);
                }
                if(settled<40) throw new InvalidOperationException("The clothes did not reach the crowd");
                save(faces?"crowd-faces":"crowd-clothes");
            }
            finally { channels.SetValue(game.Crew,saved); }
        }

        public static IEnumerator Run(Expedition target,string only,Vector3 light,Func<int,IEnumerator> step,Action<string> picture)
        {
            game=target;
            frames=step;
            save=picture;
            bool Wanted(string label) => Array.IndexOf(only.Split(','),label)>=0;
            game.enabled=false;
            float side=light.x>0?1:-1;
            if(Wanted("crowd-clothes") || Wanted("crowd-faces")) { yield return Clothes(side,Wanted("crowd-faces")); yield break; }
            var other=new Vector3(side*30,0,4);
            if(Floor(other,out var ground)) other.y=ground.y-(Floor(new(7,0,0),out var home)?home.y:ground.y);
            if(Wanted("crowd-pose")) Poses();
            var began=Stopwatch.StartNew();
            crowd=Throng.Create(game);
            game.Throng=crowd;
            Look(new(side*15,3,-24),new(side*15,1,0),60);
            count=0;
            while(!crowd.Ready(Throng.People)) { crowd.Draw(game.eyes,Time.deltaTime); yield return frames(1); }
            var figure=crowd.Figure(Throng.People);
            Debug.Log(FormattableString.Invariant($"LOOK crowd figure ready after {began.Elapsed.TotalSeconds:F2} s, {figure.Seconds:F2} s of one spare core ({figure.Laps}). Triangles {string.Join("/",figure.Levels.Select(l=>l.Triangles))} strays mm {string.Join("/",figure.Levels.Select(l=>(l.Slack*1000).ToString("F1")))}"));

            if(only.Contains("fleet") || only.Contains("machines"))
            {
                began.Restart();
                for(int i=0;i<3000 && !(crowd.Ready(Throng.Trikes) && crowd.Ready(Throng.Vessel(ShipType.Kestrel)));i++)
                {
                    crowd.Learn(game);
                    crowd.Draw(game.eyes,Time.deltaTime);
                    yield return frames(1);
                }
                foreach(int kind in new[]{Throng.Trikes,Throng.Vessel(ShipType.Kestrel)})
                {
                    var f=crowd.Figure(kind);
                    Debug.Log(FormattableString.Invariant($"LOOK {f.Name} {f.Seconds:F2} s ({f.Laps}). Triangles {string.Join("/",f.Levels.Select(l=>l.Triangles))} strays mm {string.Join("/",f.Levels.Select(l=>(l.Slack*1000).ToString("F1")))}"));
                }
            }
            if(Wanted("crowd-stride"))
            {
                using var friend=new CrewSuit(game,1);
                var view=Quaternion.LookRotation(new Vector3(-side,0,.5f));
                var turn=view*Quaternion.Euler(0,125,0);
                var velocity=turn*Vector3.forward*1.3f;
                var centre=new Vector3(side*12,0,-6);
                game.eyes.fieldOfView=63;
                float edge=Throng.Focus(game.eyes)/Throng.FineSuit;
                long first=0,last=0;
                int changes=0;
                float phase=0;
                for(int i=0;i<=120;i++)
                {
                    Floor(centre+velocity*((i-60)/60f),out var feet);
                    float range=edge*(1.6f-Mathf.Abs(i-60)/60f);
                    Look(feet+Vector3.up*1.5f-view*Vector3.forward*range,feet+Vector3.up,63);
                    friend.Show(feet,turn,0,velocity,false,false,1/60f,outside:true);
                    crowd.Draw(game.eyes,1/60f);
                    var root=friend.VisibleHelmet.parent;
                    long triangles=0;
                    foreach(var filter in root.GetComponentsInChildren<MeshFilter>())
                        if(filter.sharedMesh is Mesh mesh)
                            for(int k=0;k<mesh.subMeshCount;k++) triangles+=mesh.GetIndexCount(k)/3;
                    if(i==0) first=triangles;
                    else if(last!=triangles)
                    {
                        changes++;
                        float phaseStep=Mathf.Repeat(friend.Stride.Phase-phase,2);
                        Debug.Log($"LOOK stride at {range:F2} m: {last} to {triangles} triangles, phase {phase:F3} to {friend.Stride.Phase:F3}");
                        if(phaseStep<=0 || phaseStep>.1f) throw new InvalidOperationException("Stride skipped at suit change");
                    }
                    last=triangles;
                    phase=friend.Stride.Phase;
                    yield return frames(1);
                    if(i==60) save("crowd-stride");
                }
                if(changes!=2 || first!=last) throw new InvalidOperationException("Expected a lighter suit and back");
            }
            if(Wanted("crowd-turn"))
            {
                using var friend=new CrewSuit(game,1);
                var centre=new Vector3(side*12,0,-6);
                var view=Quaternion.LookRotation(new Vector3(-side,0,.5f));
                Floor(centre-view*Vector3.right*.78f,out var a);
                Floor(centre+view*Vector3.right*.78f,out var b);
                var eye=(a+b)*.5f+Vector3.up*1.45f;
                Look(eye-view*Vector3.forward*3.3f,eye-Vector3.up*.56f,37);
                for(int i=0;i<=20;i++)
                {
                    var turn=view*Quaternion.Euler(0,130+2*i,0);
                    friend.Show(a,turn,0,Vector3.zero,false,false,1/60f);
                    crowd.Walk(2,2,b,view*Quaternion.Euler(0,230-2*i,0),Vector3.zero,0,false,true,true,true);
                    crowd.Draw(game.eyes,1/60f);
                    yield return frames(1);
                }
                save("crowd-turn");
            }
            if(Wanted("crowd-outfits"))
            {
                yield return Dressed(side);
                crowd.Dispose();
                game.Throng=null;
                yield break;
            }
            if(Wanted("crowd-busy"))
            {
                yield return Busy(side);
                crowd.Dispose();
                game.Throng=null;
                yield break;
            }
            Gather(1000,other);
            if(Wanted("crowd-levels")) yield return LevelsSheet(light,false);
            var ship=new CrewShip(game);
            ship.Show(other,Quaternion.Euler(0,24,0),true,0,0,.1f);
            var views=new (string name,Vector3 eye,Vector3 at,float fov)[]{
                ("near",new Vector3(side*13,1.7f,-19),new Vector3(side*16,1.2f,8),64),
                ("far",new Vector3(side*2,26,-74),new Vector3(side*18,0,10),52)};
            for(int i=0;i<views.Length;i++) if(Floor(views[i].eye,out var g)) { views[i].eye.y+=g.y; views[i].at.y+=g.y; }
            if(Wanted("crowd-cost"))
            {
                // Short turns with and without the crowd. The work of others on
                // the same machine then falls on both alike.
                var (_,eye,at,fov)=views[0];
                Look(eye,at,fov);
                foreach(int n in new[]{10,50,100,300,1000})
                {
                    var gpu=new List<double>(); var main=new List<double>(); var own=new List<double>(); var plain=new List<double>();
                    for(int round=0;round<14;round++)
                    {
                        var without=new Cost(); var with=new Cost();
                        count=0;
                        yield return Measure(without,14);
                        count=Mathf.Min(n,people.Count);
                        yield return Measure(with,14);
                        plain.Add(Middle(without.gpu));
                        gpu.Add(Middle(with.gpu)-Middle(without.gpu));
                        main.Add(Middle(with.main)-Middle(without.main));
                        own.Add(Middle(with.own));
                    }
                    string Spread(List<double> v) { double m=Middle(v); return FormattableString.Invariant($"{m:F2} ({v[v.Count/4]:F2} to {v[v.Count*3/4]:F2})"); }
                    Levels("cost-"+n);
                    Debug.Log($"LOOK cost-{n} added ms, median and middle half of 14 turns | gpu {Spread(gpu)} on {Spread(plain)} | main {Spread(main)} | own {Spread(own)}");
                }
            }
            foreach(int n in new[]{10,50,100,300,1000})
            {
                if(!Wanted("crowd") && !Wanted("crowd-"+n)) continue;
                count=Mathf.Min(n,people.Count);
                foreach(var (name,eye,at,fov) in views)
                {
                    Look(eye,at,fov);
                    var costs=new Cost[]{new(),new(),new()}; // nobody, before, after
                    int rounds=only.Contains("quick")?1:n>300?2:3;
                    for(int round=0;round<rounds;round++)
                    {
                        count=0; old=false;
                        yield return Measure(costs[0],24);
                        count=Mathf.Min(n,people.Count);
                        yield return Measure(costs[2],24);
                        if(round==0)
                        {
                            yield return Run(40);
                            while(Compiling) yield return Run(1);
                            yield return Run(3);
                            Levels($"crowd-{n}-{name}");
                            save($"crowd-{n}-{name}-after");
                        }
                        if(only.Contains("quick") && n>100) continue;
                        old=true;
                        crowd.Draw(game.eyes,Time.deltaTime);
                        yield return Measure(costs[1],24);
                        if(round==0)
                        {
                            yield return Run(40);
                            while(Compiling) yield return Run(1);
                            yield return Run(3);
                            save($"crowd-{n}-{name}-before");
                        }
                        Clear();
                        old=false;
                    }
                    string Row(string label,Cost c) => FormattableString.Invariant($"{label} gpu {Middle(c.gpu):F2} main {Middle(c.main):F2} render {Middle(c.render):F2} own {Middle(c.own):F3}");
                    Debug.Log($"LOOK crowd-{n}-{name} ms | {Row("nobody",costs[0])} | {Row("before",costs[1])} | {Row("after",costs[2])}");
                }
            }
            if(Wanted("crowd-fleet") || Wanted("crowd-machines")) yield return Fleet(side,light,only);
            crowd.Dispose();
            game.Throng=null;
            ship.Dispose();
        }

        // Walkers, miners and climbers in front of the eyes. Before, everybody who
        // works is a complete suit. After, the crowd draws them from their rigs.
        sealed class Worker
        {
            internal Vector3 spot, feet;
            internal int kind; // walks, digs, climbs, sits
            internal CrewSuit suit;
            internal CrewMount mount;
            internal Rungway way;
            internal GameObject ladder;
        }

        static Rungway Door()
        {
            var way=new Rungway{Out=Vector3.back,Edge=new(0,4.2f,0),RailFoot=Vector3.zero,Rail=.24f,RailTop=5};
            for(int i=0;i<14;i++) way.Treads.Add(new(0,.3f*(i+1),0));
            return way;
        }

        static Rungway Ladder(Worker w,Quaternion turn)
        {
            var way=Door();
            var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);
            var bar=cube.GetComponent<MeshFilter>().sharedMesh;
            var parts=new List<CombineInstance>();
            void Bar(Vector3 at,Vector3 size) => parts.Add(new(){mesh=bar,transform=Matrix4x4.TRS(at,Quaternion.identity,size)});
            foreach(var t in way.Treads) Bar(t,new(.48f,.03f,.03f));
            foreach(int k in new[]{-1,1}) Bar(new(k*.24f,2.5f,0),new(.04f,5,.04f));
            var mesh=new Mesh();
            mesh.CombineMeshes(parts.ToArray());
            w.ladder=new GameObject("Ladder",typeof(MeshFilter),typeof(MeshRenderer));
            w.ladder.GetComponent<MeshFilter>().sharedMesh=mesh;
            w.ladder.GetComponent<MeshRenderer>().sharedMaterial=cube.GetComponent<MeshRenderer>().sharedMaterial;
            w.ladder.transform.SetPositionAndRotation(w.spot,turn);
            UnityEngine.Object.Destroy(cube);
            return way;
        }

        // The same eight friends as complete suits and in the crowd. What they
        // wear, the hood, the face and the hands at work have to match.
        static IEnumerator Dressed(float side)
        {
            using var channel=new CrewGear(game.Crew,game);
            const System.Reflection.BindingFlags fields=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var channels=typeof(CrewSession).GetField("channels",fields);
            var saved=channels.GetValue(game.Crew);
            var active=(IDictionary)typeof(CrewGear).GetField("active",fields).GetValue(channel);
            const float Back=16, Away=6.5f;
            Vector3 eye=default, ahead=default;
            var spots=new Vector3[8];
            // Level ground for all of them, in plain sight from both places of the
            // camera. Begin with the sun on their faces.
            bool Stage(Vector3 from,Vector3 way)
            {
                if(!Floor(from,out eye)) return false;
                eye.y+=1.6f;
                ahead=way;
                var behind=eye-way*Back;
                if(!Floor(behind,out var ground)) return false;
                behind.y=Mathf.Max(behind.y,ground.y+1.6f);
                for(int i=0;i<spots.Length;i++)
                {
                    if(!Floor(eye+way*Away+Vector3.Cross(Vector3.up,way)*((i-3.5f)*1.05f),out spots[i]) || Mathf.Abs(spots[i].y+1.6f-eye.y)>.8f) return false;
                    foreach(var lens in new[]{eye,behind})
                    foreach(float high in new[]{.4f,1.4f})
                        if(Physics.Linecast(lens,spots[i]+Vector3.up*high,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
                }
                return true;
            }
            bool found=false;
            for(int k=0;k<24*25 && !found;k++)
            {
                int bend=k%24, place=k/24;
                var way=Quaternion.Euler(0,(bend%2==0?1:-1)*((bend+1)/2)*15,0)*new Vector3(side,0,-.5f).normalized;
                found=Stage(new Vector3(side*(13+6*(place%5)),0,-8-6*(place/5)),way);
            }
            if(!found) throw new InvalidOperationException("No level ground for the friends");
            var turn=Quaternion.LookRotation(-ahead);
            var team=new List<(Worker on,float shut,float yaw)>();
            channels.SetValue(game.Crew,new CrewReplica[]{channel});
            try
            {
                foreach(var (outfit,kind,shut,yaw) in new[]{(Outfit.Clothes,1,0f,35f),(Outfit.Clothes,0,0f,-20f),(Outfit.Clothes,3,0f,30f),(Outfit.Clothes,2,0f,150f),
                    (Outfit.Cabin,1,1f,30f),(Outfit.Cabin,0,0f,-25f),(Outfit.Cold,1,1f,25f),(Outfit.Cold,0,0f,-30f)})
                {
                    int i=team.Count;
                    team.Add((new Worker{spot=spots[i],kind=kind,suit=new CrewSuit(game,i+1)},shut,yaw));
                    active[i+1]=new CrewGear.State{Outfit=outfit};
                }
                void Tell()
                {
                    foreach(var (w,shut,yaw) in team)
                    {
                        var facing=turn*Quaternion.Euler(0,yaw,0);
                        var tie=new CrewSuit.Tie{Ship=ShipType.Swift,Turn=Quaternion.identity};
                        w.feet=w.spot;
                        if(w.kind==2)
                        {
                            w.way??=Ladder(w,facing);
                            (tie.Rungs,tie.Deck,tie.Turn)=(w.way,w.spot,facing);
                            w.feet=w.spot+facing*w.way.Root(1);
                        }
                        w.suit.Show(w.feet,facing,w.kind==1?12:0,Vector3.zero,w.kind==3,false,0,default,w.kind==3,tie,true,shut);
                        w.suit.Hold(w.kind==1?Inventory.Tool.Grip:Inventory.Tool.None,false,GripMode.Dig);
                        w.suit.Give(crowd,true);
                    }
                    crowd.Draw(game.eyes,0);
                }
                foreach(var (name,back,fov) in new[]{("near",0f,40f),("far",Back,13f)})
                {
                    var from=eye-ahead*back;
                    if(back>0) from.y=Mathf.Max(from.y,Floor(from,out var ground)?ground.y+1.6f:from.y);
                    Look(from,eye+ahead*Away-Vector3.up*.55f,fov);
                    foreach(bool takes in new[]{false,true})
                    {
                        crowd.Takes=takes;
                        int settled=0;
                        for(int i=0;i<1500 && settled<30;i++)
                        {
                            Tell();
                            bool ready=crowd.ReadyToWalk(Outfit.Clothes) & crowd.ReadyToWalk(Outfit.Cabin) & crowd.ReadyToWalk(Outfit.Cold);
                            if(ready && !Compiling) settled++;
                            yield return frames(1);
                        }
                        if(settled<30) throw new InvalidOperationException("The outfits did not reach the crowd");
                        Debug.Log($"LOOK outfits {name} {(takes?"crowd":"whole")} draws {crowd.Submitted} triangles {crowd.Triangles}");
                        save($"outfits-{name}-{(takes?"crowd":"whole")}");
                    }
                }
            }
            finally
            {
                channels.SetValue(game.Crew,saved);
                foreach(var (w,_,_) in team) { w.suit.Dispose(); if(w.ladder) UnityEngine.Object.Destroy(w.ladder); }
            }
        }

        static IEnumerator Busy(float side)
        {
            var start=new Vector3(side*13,0,-8);
            Floor(start,out var eye);
            eye.y+=1.7f;
            var ahead=new Vector3(side,0,-.5f).normalized;
            var right=Vector3.Cross(Vector3.up,ahead);
            var turn=Quaternion.LookRotation(ahead);
            var team=new List<Worker>();
            void Fill(int n,float near,float far)
            {
                for(int i=0;team.Count<n && i<n*20;i++)
                {
                    float z=near+(far-near)*Mathf.Repeat(i*.75487766f,1), x=(2*Mathf.Repeat(i*.5698403f,1)-1)*z*.55f;
                    if(Floor(eye+ahead*z+right*x,out var spot)) team.Add(new Worker{spot=spot,kind=team.Count%3});
                }
                if(team.Count<n) throw new InvalidOperationException($"Room for {team.Count} of {n}");
            }
            void Empty()
            {
                foreach(var w in team) { w.mount?.Dispose(); w.suit?.Dispose(); if(w.ladder) UnityEngine.Object.Destroy(w.ladder); }
                team.Clear();
            }
            float clock=0;
            int moved=0;
            void Tell(float dt)
            {
                clock+=dt;
                moved=0;
                foreach(var w in team) if(w.kind==2) w.feet=w.spot+Vector3.up;
                var order=team.Where(w=>w.kind!=0).OrderBy(w=>(w.spot-game.eyes.transform.position).sqrMagnitude).Take(2).ToArray();
                for(int i=0;i<team.Count;i++)
                {
                    var w=team[i];
                    if(w.kind==0)
                    {
                        float a=clock*.9f+i;
                        Floor(w.spot+new Vector3(Mathf.Sin(a),0,Mathf.Cos(a))*1.5f,out w.feet);
                        var way=new Vector3(Mathf.Cos(a),0,-Mathf.Sin(a));
                        crowd.Walk(i,i,w.feet,Quaternion.LookRotation(way),dt>0?way*1.35f:Vector3.zero,5,false,true,true,true);
                        continue;
                    }
                    var facing=turn*Quaternion.Euler(0,i*77+30*Mathf.Sin(clock*.5f+i),0);
                    var tie=new CrewSuit.Tie{Ship=ShipType.Swift,Turn=Quaternion.identity};
                    if(w.kind==2)
                    {
                        facing=turn*Quaternion.Euler(0,i*77,0);
                        w.way??=Ladder(w,facing);
                        float u=3+2.5f*Mathf.Sin(clock*.5f+i);
                        (tie.Rungs,tie.Deck,tie.Turn)=(w.way,w.spot,facing);
                        w.feet=w.spot+facing*w.way.Root(u);
                    }
                    else w.feet=w.spot;
                    float pitch=w.kind==1?20+14*Mathf.Sin(clock+i):0;
                    if(w.kind==2 && crowd.CanClimb && Array.IndexOf(order,w)<0)
                    {
                        crowd.Walk(i,i,w.feet,facing,Vector3.zero,pitch,false,false,true,true,previous:w.suit);
                        crowd.Climb(i,w.way,Quaternion.Inverse(facing)*(w.feet-w.spot),facing);
                        w.suit?.Dispose();
                        w.suit=null;
                        continue;
                    }
                    if(crowd.Takes && w.kind==1 && Array.IndexOf(order,w)<0)
                    {
                        crowd.Walk(i,i,w.feet,facing,Vector3.zero,pitch,false,true,true,true,previous:w.suit);
                        w.mount??=new CrewMount(game,i,Inventory.Tool.Grip,GripMode.Dig,previous:w.suit);
                        w.suit?.Dispose();
                        w.suit=null;
                        w.mount.Prepare(crowd,dt,GripMode.Dig,ClawFit.Original,false,0,0);
                        continue;
                    }
                    w.mount?.Dispose();
                    w.mount=null;
                    w.suit??=new CrewSuit(game,i);
                    w.suit.Show(w.feet,facing,pitch,Vector3.zero,w.kind==3,false,dt,default,w.kind==3,tie,true,1);
                    w.suit.Hold(w.kind==1?Inventory.Tool.Grip:Inventory.Tool.None,false,GripMode.Dig);
                    w.suit.Give(crowd,Array.IndexOf(order,w)<0);
                    moved++;
                }
                crowd.Work(dt);
                for(int i=0;i<team.Count;i++)
                    if(team[i].mount is {} mount)
                    {
                        crowd.Mount(i,mount,null);
                        mount.Give(crowd);
                    }
                    else if(team[i].kind==2 && team[i].suit==null) crowd.Mount(i,null,null);
                crowd.Draw(game.eyes,dt);
            }
            IEnumerator Go(int n,float dt) { for(int i=0;i<n;i++) { Tell(dt); yield return frames(1); } }
            IEnumerator Ready(float dt)
            {
                yield return Go(8,dt);
                while(Compiling) yield return Go(1,0);
                yield return Go(25,0);
            }

            // One of each kind, both ways, from where a friend stands.
            foreach(var (kind,name) in new[]{(1,"digs"),(2,"climbs"),(3,"sits")})
            {
                Floor(eye+ahead*5,out var spot);
                // The nearest two stay as they are, so they stand behind the eyes.
                for(int i=0;i<2;i++) team.Add(new Worker{spot=eye-ahead*(1.5f+i)-Vector3.up*1.7f,kind=1});
                team.Add(new Worker{spot=spot,kind=kind});
                Look(eye,spot+Vector3.up*(kind==2?1.9f:1.05f),40);
                clock=1;
                foreach(bool takes in new[]{false,true})
                {
                    crowd.Takes=takes;
                    yield return Ready(0);
                    save($"busy-{name}-{(takes?"after":"before")}");
                }
                Empty();
            }

            string[] names={"Draw Calls Count","Batches Count","SetPass Calls Count","Triangles Count","Shadow Casters Count"};
            foreach(int n in new[]{100,300})
            {
                Fill(n,4,44);
                Look(eye,eye+ahead*20-Vector3.up*1.5f,64);
                foreach(bool takes in new[]{false,true})
                {
                    crowd.Takes=takes;
                    yield return Ready(1/60f);
                    var counts=names.Select(c=>Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render,c,1)).ToArray();
                    var seen=names.Select(_=>new List<double>()).ToArray();
                    for(int i=0;i<30;i++)
                    {
                        yield return Go(1,0);
                        for(int k=0;k<counts.Length;k++) seen[k].Add(counts[k].LastValue);
                    }
                    foreach(var c in counts) c.Dispose();
                    int slots=0, drawn=0;
                    foreach(var w in team)
                    {
                        if(w.suit==null && w.mount==null) continue;
                        var root=w.mount?.Root??w.suit.VisibleHelmet;
                        while(root.parent) root=root.parent;
                        foreach(var part in root.GetComponentsInChildren<Renderer>())
                            if(part.enabled && !part.forceRenderingOff) { drawn++; slots+=part.sharedMaterials.Length; }
                    }
                    Debug.Log($"LOOK busy {n} {(takes?"after":"before")} | {string.Join(" | ",names.Select((c,k)=>$"{c} {Middle(seen[k])}"))} | rigs posed {moved} | job grips {team.Count(w=>w.mount!=null)} | job climbers {team.Count(w=>w.kind==2 && w.suit==null)} | renderers of workers {drawn} with {slots} slots | crowd submits {crowd.Submitted} triangles {crowd.Triangles} levels {string.Join("/",Enumerable.Range(0,6).Select(l=>crowd.At(0,l)))}");
                    if(n==100) save($"busy-100-{(takes?"after":"before")}");
                }
                Empty();
            }

            // Walk in among them. People come and go as the nearest two.
            Fill(100,5,60);
            crowd.Takes=true;
            Look(eye,eye+ahead*20-Vector3.up*1.5f,64);
            yield return Ready(1/24f);
            string folder=Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK");
            using var film=File.Create(Path.Combine(folder,"busy-film.txt"));
            var page=new Texture2D(2,2);
            for(int i=0;i<168;i++)
            {
                Floor(eye+ahead*(i*.07f),out var ground);
                var from=ground+Vector3.up*1.7f;
                Look(from,from+ahead*20-Vector3.up*1.5f,64);
                yield return Go(1,1/24f);
                save("busy-page");
                string path=Path.Combine(folder,"busy-page.png");
                page.LoadImage(File.ReadAllBytes(path));
                film.Write(page.EncodeToJPG(88));
                File.Delete(path);
            }
            Empty();
        }

        // Trikes with riders and landed ships, as they were and in the crowd.
        sealed class Bike
        {
            internal readonly Walker on;
            readonly int id;
            Transform deck;
            TrikeModel model;
            TrikeRider rider;
            float roll;
            internal Bike(Walker on,int id) { this.on=on; this.id=id; }
            internal void Show(bool real,float dt)
            {
                Move(on,dt);
                roll+=on.pace*dt/TrikeModel.Radius*Mathf.Rad2Deg;
                // The game keeps the machine itself for its lamp and wheels, and
                // only stops drawing it.
                {
                    if(deck==null)
                    {
                        deck=new GameObject("Bike").transform;
                        model=new TrikeModel(deck);
                        model.Pose();
                        model.SetPower(true,true);
                        rider=new TrikeRider(game.pilot,model,id);
                    }
                    if(hidden!=!real)
                    {
                        hidden=!real;
                        foreach(var part in deck.GetComponentsInChildren<Renderer>(true)) part.forceRenderingOff=hidden;
                    }
                    deck.SetPositionAndRotation(on.feet,on.facing);
                    model.Drive(8,on.pace*dt);
                }
                if(real) rider.Show(model.Fork);
                else { rider.Hide(); crowd.Trike(id,model.Root,8,roll,true,true,true); }
            }
            bool hidden;
            internal void Clear()
            {
                if(deck) UnityEngine.Object.Destroy(deck.gameObject);
                model?.Dispose();
                deck=null; model=null; rider=null; hidden=false;
            }
        }

        static IEnumerator Fleet(float side,Vector3 light,string only)
        {
            count=0;
            var bikes=new List<Bike>();
            for(int i=0;i<people.Count && bikes.Count<24;i+=9)
            {
                var from=people[i];
                bikes.Add(new Bike(new Walker{path=from.path,length=from.length,at=from.at,pace=3},i));
            }
            var places=new List<(Vector3,Quaternion)>();
            for(int i=0;i<12;i++)
            {
                float far=135+45*i, turn=(i%2==0?-1:1)*(4+3.1f*i)+(side>0?24:-24);
                var p=Quaternion.Euler(0,turn,0)*Vector3.forward*far;
                if(Floor(p,out var g)) p.y=g.y+.6f; else p.y=places.Count>0?places[^1].Item1.y:0;
                places.Add((p,Quaternion.Euler(0,i*67,0)));
            }
            var real=new CrewShip[places.Count];
            bool before=false, vehicles=false;
            IEnumerator Go(int n)
            {
                for(int i=0;i<n;i++)
                {
                    float dt=Time.deltaTime;
                    var clock=Stopwatch.StartNew();
                    if(vehicles) foreach(var bike in bikes) bike.Show(before,dt);
                    if(vehicles)
                        for(int k=0;k<places.Count;k++)
                            if(before) (real[k]??=new CrewShip(game)).Show(places[k].Item1,places[k].Item2,true,0,0,dt);
                            else crowd.Vessel(k,Throng.Vessel(ShipType.Kestrel),places[k].Item1,places[k].Item2,true);
                    crowd.Draw(game.eyes,dt);
                    spent+=clock.Elapsed.TotalMilliseconds;
                    ticks++;
                    yield return frames(1);
                }
            }
            void Away()
            {
                foreach(var bike in bikes) bike.Clear();
                for(int k=0;k<real.Length;k++) { real[k]?.Dispose(); real[k]=null; }
            }
            var eye=new Vector3(side*13,3.2f,-22);
            if(Floor(eye,out var ground)) eye.y=ground.y+3.2f;
            Look(eye,eye+new Vector3(side*.42f,-.06f,1)*30,64);
            if(Array.IndexOf(only.Split(','),"crowd-fleet")>=0)
            {
                var costs=new Cost[]{new(),new(),new()};
                var timing=new FrameTiming[1];
                for(int round=0;round<3;round++)
                foreach(int way in new[]{0,2,1})
                {
                    vehicles=way>0;
                    before=way==1;
                    yield return Go(round==0?60:16);
                    while(Compiling) yield return Go(1);
                    spent=ticks=0;
                    for(int i=0;i<24;i++)
                    {
                        FrameTimingManager.CaptureFrameTimings();
                        yield return Go(1);
                        if(FrameTimingManager.GetLatestTimings(1,timing)==0) continue;
                        if(timing[0].gpuFrameTime>0) costs[way].gpu.Add(timing[0].gpuFrameTime);
                        costs[way].main.Add(timing[0].cpuMainThreadFrameTime);
                        costs[way].render.Add(timing[0].cpuRenderThreadFrameTime);
                    }
                    costs[way].own.Add(spent/ticks);
                    if(round==0 && way>0) save(before?"fleet-before":"fleet-after");
                    if(before) Away();
                }
                string Row(string label,Cost c) => FormattableString.Invariant($"{label} gpu {Middle(c.gpu):F2} main {Middle(c.main):F2} render {Middle(c.render):F2} own {Middle(c.own):F3}");
                Debug.Log($"LOOK crowd-fleet ms, {bikes.Count} ridden trikes and {places.Count} ships | {Row("nobody",costs[0])} | {Row("before",costs[1])} | {Row("after",costs[2])}");
            }
            if(Array.IndexOf(only.Split(','),"crowd-machines")>=0)
            {
                // One of each, at the range where the crowd takes over.
                vehicles=true;
                var bike=bikes[0];
                bikes.Clear();
                bikes.Add(bike);
                bike.on.pace=0;
                Move(bike.on,0);
                places.RemoveRange(1,places.Count-1);
                foreach(var (name,at,range,middle) in new[]{("trike",bike.on.feet,15f,.7f),("trike-far",bike.on.feet,45f,.7f),
                    ("ship",places[0].Item1,125f,1f),("ship-far",places[0].Item1,320f,1f)})
                {
                    var from=at+Quaternion.Euler(0,-20,0)*new Vector3(-side,0,-1).normalized*range;
                    Look((Floor(from,out var g)?g:from)+Vector3.up*1.7f,at+Vector3.up*middle,64);
                    foreach(bool way in new[]{true,false})
                    {
                        before=way;
                        yield return Go(150);
                        while(Compiling) yield return Go(1);
                        yield return Go(10);
                        save($"machine-{name}-{(way?"before":"after")}");
                        if(way) Away();
                    }
                }
            }
            Away();
        }

        // One person either side of every change of level, and the real suit in
        // the same place, on the pixels of the game.
        static IEnumerator LevelsSheet(Vector3 light,bool gait)
        {
            var spot=people[0].path[0];
            var level=new Vector3(light.x,0,light.z).normalized;
            float focus=game.eyes.pixelHeight/(2*Mathf.Tan(32*Mathf.Deg2Rad));
            var way=Vector3.zero;
            // Look across the light, where there is nothing in between.
            for(int i=0;i<72 && way==Vector3.zero;i++)
            {
                var d=Quaternion.Euler(0,60+i*5,0)*level;
                bool open=true;
                for(float m=2;m<175 && open;m+=3) open=Floor(spot+d*m,out var g) && Mathf.Abs(g.y-spot.y)<1+m*.06f &&
                    !(Mathf.Abs(g.x)<8 && Mathf.Abs(g.z)<18);
                if(open) way=d;
            }
            if(way==Vector3.zero) way=level;
            count=1;
            var saved=people[0];
            var one=new Walker{length=1};
            for(int i=0;i<one.path.Length;i++) one.path[i]=spot+Quaternion.LookRotation(way)*new Vector3(.3f,0,1)*(i*.01f);
            people[0]=one;
            still=!gait;
            foreach(var (name,range,levels) in new[]{("a",2.4f,new[]{0}),("b",focus/250,new[]{0,1}),("c",focus/96,new[]{1,2}),
                ("d",focus/40,new[]{2,3}),("e",focus/17,new[]{3,4}),("f",focus/7,new[]{4,5})})
            {
                Floor(spot+way*range,out var stand);
                Look(stand+Vector3.up*1.7f,spot+Vector3.up*(range<4?1.05f:.95f),64);
                old=false;
                foreach(int l in levels)
                {
                    crowd.Forced=l;
                    yield return Run(150);
                    while(Compiling) yield return Run(1);
                    yield return Run(20);
                    save($"level-{name}-{l}");
                }
                old=true;
                crowd.Forced=-1;
                crowd.Draw(game.eyes,Time.deltaTime);
                yield return Run(150);
                save($"level-{name}-real");
                Debug.Log(FormattableString.Invariant($"LOOK level-{name} at {range:F1} m"));
                Clear();
                old=false;
            }
            still=false;
            people[0]=saved;
        }
    }
}

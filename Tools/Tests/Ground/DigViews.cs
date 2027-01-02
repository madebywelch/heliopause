#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    sealed partial class GroundTool
    {
        internal void NearlyFull() => seen=hopper=Full-.5f;

        // The capture can read the last completed tick after its frame has ended.
        internal Work CapturedFlow => flowing;

        // The player stays on the bank while the picture camera walks the pit.
        internal void LightForPicture(bool on)
        {
            asking=float.PositiveInfinity;
            rest=dark=on?1:0;
            Lamp(false);
        }
    }

    // Digs a pit, a ramp and a tunnel beside the landing site, photographs
    // them, walks through them and measures what the work costs. Copied beside
    // the runtime by Look/render.sh. HELIOPAUSE_LOOK_VIEWS=dig runs it, and
    // dig,dig-tunnel limits the pictures.
    public static class DigViews
    {
        static Expedition game;
        static Func<string,Vector3,Vector3,float,IEnumerator> shot;
        static Action<Vector3,float> place;
        static double East => game.Latitude*OceanWorld.Radius;
        static double North => game.SurfaceAngle*OceanWorld.Radius;

        static void Require(bool condition,string label)
        {
            if(!condition) throw new InvalidOperationException("Ground check failed: "+label);
            Debug.Log("LOOK ground PASS "+label);
        }

        // Watch a held cut cross capacity, release, pour and take a fresh bite.
        internal sealed class FullHose
        {
            int loose;
            bool poured, drew;
            internal MouseButton? Trigger(int frame) => frame switch
            {
                <100 => MouseButton.Left,
                >=130 and <162 => MouseButton.Right,
                >=186 and <218 => MouseButton.Left,
                _ => null
            };

            internal void Observe(GroundTool tool,int frame,TextWriter log)
            {
                var flow=tool.CapturedFlow;
                log.WriteLine(FormattableString.Invariant($"{frame},{tool.Hopper:F3},{tool.Doing},{flow},{tool.Stream.Count}"));
                if(tool.Hopper>GroundTool.Full) throw new InvalidOperationException("Soil above capacity");
                if(frame<100 && tool.Hopper==GroundTool.Full && tool.Doing==GroundTool.Work.Take)
                {
                    if(flow!=GroundTool.Work.None) throw new InvalidOperationException("Suction while full");
                    if(tool.Stream.Count>0) loose++;
                }
                if(frame==129) Require(tool.Stream.Idle,"loose earth clears on release");
                if(frame>=130 && tool.Hopper<GroundTool.Full) poured=true;
                if(frame>=186 && poured && flow==GroundTool.Work.Take && tool.Stream.Count>0) drew=true;
            }

            internal void Check()
            {
                Require(loose>24,"more than a second of loose earth at capacity without suction");
                Require(poured && drew,"pouring makes room for the next stream");
            }
        }

        static void Say(FormattableString text) => Debug.Log("LOOK ground "+FormattableString.Invariant(text));
        static Vector3 World(double x,float y,double z) => Quaternion.Inverse(game.Rotation)*
            new Vector3((float)(x-East),y-game.Local.Position.y,(float)(z-North));
        static float Surface(double x,double z) => OceanWorld.TryFloor(x,z,out float y)?y:OceanWorld.Height(x,z);

        static IEnumerator Settle()
        {
            for(int i=0;i<900;i++)
            {
                yield return null;
                if(i>4 && DugGround.Idle) yield break;
            }
            throw new InvalidOperationException("The ground never came to rest");
        }

        static void Press(params Key[] keys)
        {
            InputSystem.QueueStateEvent(Keyboard.current,new KeyboardState(keys));
            InputSystem.Update();
        }

        // A dry, open place where a vein comes near the surface and the ramp
        // can run straight into it.
        static (Lode lode,double x,double z,float2 way) Site()
        {
            var near=new List<Lode>();
            Strata.Near(OceanWorld.World,East,North,160,near);
            Say($"{near.Count} lodes within 160 m of the ship");
            (Lode,double,double,float2) best=default;
            float score=float.MaxValue;
            foreach(var lode in near)
            {
                Say($"{lode.ore} at {lode.x-East:F0}, {lode.z-North:F0} m from the ship, {Surface(lode.x,lode.z)-lode.y:F0} m under a surface at {Surface(lode.x,lode.z):F1} m, half {lode.half:F2} reach {lode.reach:F0} dip {math.degrees(math.acos(lode.normal.y)):F0}");
                if(lode.form!=Form.Sheet || lode.normal.y>.6f) continue;
                var way=math.normalize(lode.normal.xz);
                for(int k=-14;k<=14;k++)
                {
                    // Target the middle of the bore, including the bends in the seam.
                    var (x,z,_,thickness)=OreSurvey.Meet(OceanWorld.World,lode,k*2,4.5f);
                    float y=Surface(x,z);
                    var q=new float3((float)(x-lode.x),y-4.5f-lode.y,(float)(z-lode.z));
                    if(!lode.Holds(q,4.5f)) continue;
                    double r=Math.Sqrt((x-East)*(x-East)+(z-North)*(z-North));
                    if(thickness<.10f || r<34 || r>160 || y<1.5f) continue;
                    for(int side=-1;side<=1;side+=2)
                    {
                        var w=way*side;
                        float rough=0;
                        for(int i=0;i<=8;i++) rough=math.max(rough,math.abs(Surface(x-w.x*i*4,z-w.y*i*4)-y));
                        float s=rough+.02f*(float)r-3*thickness-(lode.ore==Matter.Copper?2:0);
                        if(s>=score) continue;
                        score=s;
                        best=(lode,x,z,w);
                    }
                }
            }
            return best;
        }

        static IEnumerator Choose(Action<(Lode lode,double x,double z,float2 way)> ready)
        {
            var site=Site();
            foreach(string mineral in new[]{"Copper","Quartz"})
            {
                if(site.lode.half>0) break;
                if(!OreSurvey.Find(OceanWorld.World,mineral,false,out var reef,forDig:true)) continue;
                GroundWrecks.game=game;
                yield return GroundBreaks.Land(reef.berth);
                site=Site();
            }
            Require(site.lode.half>0,"a vein lies within reach of the ship");
            ready(site);
        }

        public static IEnumerator Approach(Expedition expedition,Action<Vector3,float> ready)
        {
            game=expedition;
            (Lode lode,double x,double z,float2 way) site=default;
            yield return Choose(found=>site=found);
            var (lode,x,z,w)=site;
            float height=Surface(x,z)-4.5f;
            // Leave the final metres to the hand. The open end meets the
            // turf at the same angle that the camera follows down to the vein.
            double3 Point(float d) => new(x-w.x*d,height+.4f*d,z-w.y*d);
            for(int i=18;i>4;i-=2)
            {
                var at=Point(i);
                GroundJudge.Now(OceanWorld.World,new GroundChange(GroundKind.Dig,GroundForm.Round,
                    at,(float3)(Point(i-2)-at),1.45f,0,0,only:Matter.Soil));
            }
            yield return Settle();
            var start=Point(17);
            var forward=Quaternion.Inverse(game.Rotation)*new Vector3(w.x,0,w.y);
            Say($"film approach to {lode.ore} at {x:F1}, {z:F1}, depth 4.5 m");
            ready(World(start.x,Surface(start.x,start.z),start.z),Quaternion.LookRotation(forward).eulerAngles.y);
        }

        static double spent, peak, longest, total;
        static int frames;
        static IEnumerator Measure(string label,Func<bool> more)
        {
            DugGround.Peak=DugGround.Spent=0;
            DugGround.Frames=0;
            longest=total=0;
            frames=0;
            Array.Clear(DugGround.Phases,0,5);
            for(int i=0;i<6 || more();i++)
            {
                yield return null;
                if(frames++>0) { total+=Time.unscaledDeltaTime; longest=Math.Max(longest,Time.unscaledDeltaTime); }
            }
            spent=DugGround.Spent/Math.Max(1,DugGround.Frames);
            peak=DugGround.Peak;
            Say($"{label}: {frames} frames, ground {spent:F3} ms mean {peak:F2} ms worst on the main thread, frame {1000*total/Math.Max(1,frames-1):F1} ms mean {1000*longest:F1} ms worst, last batch visible after {1000*DugGround.Latency:F0} ms, {DugGround.Triangles} triangles in it. Worst begin {DugGround.Phases[0]:F2}, schedule {DugGround.Phases[1]:F2}, upload {DugGround.Phases[2]:F2}, contact {DugGround.Phases[3]:F2}, swap {DugGround.Phases[4]:F2} ms");
        }

        static IEnumerator Walls(bool lamps)
        {
            Require(OreSurvey.Find(0,"Iron",false,out var reef,forDig:true),"a sunlit iron outcrop");
            GroundWrecks.game=game;
            yield return GroundBreaks.Land(reef.berth);
            var near=new List<Lode>();
            Strata.Near(0,reef.x,reef.z,90,near);
            double sx=0,sz=0;
            float best=float.MaxValue;
            for(int i=0;i<240;i++)
            {
                double r=14+i*.24;
                double x=reef.x+r*Math.Cos(i*2.4), z=reef.z+r*Math.Sin(i*2.4);
                float y=Surface(x,z);
                if(y<2 || (x-East)*(x-East)+(z-North)*(z-North)<400) continue;
                float score=10*Strata.Outcrop(x,z,y,near)+(GroundMatter.Sandy(0,x,z)?2:0)
                    +Mathf.Abs(Strata.Soil(0,x,z,y,Vector3.up)-.95f)
                    +Mathf.Abs(Surface(x+2,z)-Surface(x-2,z))+Mathf.Abs(Surface(x,z+2)-Surface(x,z-2));
                if(score>=best) continue;
                (sx,sz,best)=(x,z,score);
            }
            Require(best<float.MaxValue,"open soil beside the iron");
            var sun=game.Sun.Direction;
            var across=Quaternion.Inverse(game.Rotation)*new Vector3(-sun.x,0,-sun.z).normalized;
            var views=new List<(string label,Vector3 eye,Vector3 target)>();
            foreach(var (name,x,z) in new[]{("soil",sx,sz),("iron",reef.x,reef.z)})
            {
                float y=Surface(x,z);
                place(World(x,y,z)+Vector3.Cross(Vector3.up,across)*4,0);
                for(int i=0;i<90;i++) yield return null;
                y=Surface(x,z);
                var cut=GroundJudge.Now(0,new GroundChange(GroundKind.Dig,x,y,z,new float3(0,-.8f,0),1.2f));
                yield return Settle();
                Physics.SyncTransforms();
                var centre=World(x,y-.78f,z);
                Require(Physics.Raycast(centre,across,out var wall,5,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),
                    "the pit has a wall within reach");
                Say($"{name} cut at {x:F1},{z:F1}, loose {Strata.Soil(0,x,z,y,Vector3.up):F2} m, {cut.ore:F2} m3 of {cut.best}, wall {wall.distance:F2} m");
                views.Add((name+"-wall",wall.point-across,wall.point));
                var rim=World(x,y+1.55f,z)-across*1.65f;
                var aim=centre+across*.4f;
                views.Add((name+"-rim",rim,aim));
                if(lamps)
                {
                    views.Add((name+"-close",wall.point-across*.5f,wall.point));
                    // Keep the rim sightline, measuring to the actual bank beyond the aim point.
                    var ray=(aim-rim).normalized;
                    Require(Physics.Raycast(rim,ray,out var bank,6,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),
                        "the rim looks into the cut");
                    views.Add((name+"-3m",bank.point-ray*3,bank.point));
                }
            }
            foreach(bool night in new[]{false,true})
            {
                if(lamps && !night) continue;
                if(night)
                {
                    for(double t=0;t<SolarSystem.Period;t+=SolarSystem.Period/1000)
                    {
                        var star=SolarSystem.Surface(0,game.Latitude,game.SurfaceAngle,game.Local.Position.y,BinarySystem.Time+t);
                        if(star.Direction.y>-.22f) continue;
                        BinarySystem.Reset(BinarySystem.Time+t);
                        break;
                    }
                    for(int i=0;i<90;i++) yield return null;
                }
                Say($"pit lighting, sun height {game.Sun.Direction.y:F2}");
                if(lamps)
                {
                    game.Pack.Reset();
                    game.Pack.Store.Slots[0]=ItemStack.Of(Inventory.Tool.Lamp);
                    game.Pack.Store.Revision++;
                }
                foreach(var mode in lamps?new[]{"work","hand","both"}:new[]{night?"lamp":"day"})
                {
                    if(mode=="hand")
                    {
                        game.Pack.Use(game,0);
                        if(!game.Pack.LampOn) game.Pack.SwitchLamp(game);
                    }
                    foreach(var (label,eye,target) in views)
                    {
                        if(night)
                        {
                            game.enabled=false;
                            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                            for(int i=0;i<45;i++)
                            {
                                if(lamps) game.Tools.Tick(Time.deltaTime);
                                game.Cutter.LightForPicture(mode!="hand");
                                yield return null;
                            }
                            if(lamps)
                            {
                                Require(mode=="work" || game.Tools.Current==Inventory.Tool.Lamp && game.Pack.LampOn,
                                    "hand lamp held and on when requested");
                                Physics.Raycast(eye,target-eye,out var hit,6,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                                Say($"{label}-{mode} distance {hit.distance:F2} m, night cut {hit.collider && game.Cutter.NightCut(hit)}");
                            }
                        }
                        yield return shot(label+"-"+mode,eye,target,72);
                    }
                }
            }
        }

        public static IEnumerator Visit(Expedition expedition,string wanted,Func<string,Vector3,Vector3,float,IEnumerator> photograph,
            Action<Vector3,float> stand)
        {
            game=expedition;
            shot=photograph;
            place=stand;
            if(wanted is "dig-trial-walls" or "dig-trial-lamps") { yield return Walls(wanted=="dig-trial-lamps"); yield break; }
            if(wanted.StartsWith("dig-trial-foam")) { yield return FoamTrial.Run(expedition,wanted); yield break; }
            if(wanted.StartsWith("dig-trial"))
            {
                yield return GroundTrials.Run(expedition,wanted,photograph,stand);
                yield break;
            }
            (Lode lode,double x,double z,float2 way) site=default;
            yield return Choose(found=>site=found);
            var (lode,vx,vz,way)=site;
            float level=Surface(vx,vz);
            Say($"vein of {lode.ore} at {vx:F1}, {vz:F1}, {level:F1} m above datum, {Math.Sqrt((vx-East)*(vx-East)+(vz-North)*(vz-North)):F0} m from the ship, half thickness {lode.half:F2} m");
            float yaw=math.degrees(math.atan2(way.x,way.y));
            var side=new float2(way.y,-way.x);
            (double x,double z) At(float ahead,float right) => (vx+way.x*ahead+side.x*right,vz+way.y*ahead+side.y*right);
            Vector3 Eye(float ahead,float right,float up)
            {
                var (x,z)=At(ahead,right);
                return World(x,Surface(x,z)+up,z);
            }
            // The ship's frame turns with the ship. Aim in planet directions.
            float Yaw(float planet)
            {
                var d=Quaternion.Inverse(game.Rotation)*new Vector3(Mathf.Sin(planet*Mathf.Deg2Rad),0,Mathf.Cos(planet*Mathf.Deg2Rad));
                return Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg;
            }
            place(Eye(-30,3,0),Yaw(yaw));
            for(int i=0;i<200;i++) yield return null;
            Require(GroundLedger.Count==0 && DugGround.Idle,"untouched ground has no records, chunks or work");
            if(wanted=="dig-wall")
            {
                // Look across the sunlit side of a fresh cut from a metre away.
                var (x,z)=At(-30,0);
                float surface=Surface(x,z);
                GroundJudge.Now(0,new GroundChange(GroundKind.Dig,x,surface,z,new float3(0,-1.25f,0),1.2f));
                yield return Settle();
                var sun=game.Sun.Direction;
                var across=Quaternion.Inverse(game.Rotation)*new Vector3(-sun.x,0,-sun.z).normalized;
                var centre=World(x,surface-.55f,z);
                Require(Physics.Raycast(centre,across,out var wall,5,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),
                    "the pit has a wall within reach");
                yield return shot("dig-wall",wall.point-across,wall.point,72);
                yield break;
            }
            yield return shot("dig-before",Eye(-34,7,1.9f),Eye(-14,-1,-.5f),58);

            // What a prospector sees: the line where the vein meets the turf.
            (double x,double z)? trace=null;
            var veins=new List<Lode> { lode };
            for(float t=-14;t<14 && trace==null;t+=.25f)
            {
                var (x,z)=At(t,0);
                if(Strata.Outcrop(x,z,Surface(x,z),veins)>.95f) trace=(x,z);
            }
            Say($"outcrop found: {trace!=null}");
            if(trace is var (ox,oz))
            {
                var q=World(ox,Surface(ox,oz),oz);
                yield return shot("dig-hint",World(ox-way.x*5+side.x*5,Surface(ox-way.x*5+side.x*5,oz-way.y*5+side.y*5)+1.7f,oz-way.y*5+side.y*5),q,56);
            }

            // One bite with nothing else going on. The first one also compiles.
            var (wx,wz)=At(-36,-3);
            for(int i=0;i<2;i++)
            {
                GroundJudge.Now(0,new GroundChange(GroundKind.Dig,wx+i,Surface(wx+i,wz),wz,float3.zero,.3f));
                yield return Settle();
            }
            var (hx,hz)=At(-30,-7);
            var bite=new GroundChange(GroundKind.Dig,hx,Surface(hx,hz),hz,float3.zero,.62f);
            float freed=GroundJudge.Now(0,bite).Volume;
            int kept=GroundLedger.Count;
            Require(freed>.2f && GroundJudge.Now(0,bite).Volume==0 && GroundLedger.Count==kept,
                "the same bite again, while the bank still slides, frees nothing and is not recorded");
            yield return Measure("one bite",()=>!DugGround.Idle);
            float first=(float)peak;

            // A row of scoops by hand, then a trench by a machine.
            var clock=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<9;i++)
            {
                var (x,z)=At(-30+i%3*.55f,-9.2f+i/3*.5f);
                GroundJudge.Now(0,new GroundChange(GroundKind.Dig,x,Surface(x,z)+.02f,z,new float3(way.x,0,way.y)*.35f,.21f+.02f*(i%4)));
            }
            Say($"nine hand scoops judged and applied in {clock.Elapsed.TotalMilliseconds:F1} ms");
            yield return Settle();
            yield return shot("dig-hand",Eye(-32,-10.2f,1.25f),Eye(-29.5f,-8.6f,-.1f),50);

            float dug=0;
            GroundJudge.Yield ore=default;
            double waited=0, slowest=0;
            int judged=0;
            void Cut(float a,float b,float right,float da,float db,float radius,bool flat)
            {
                var (x,z)=At(a,right);
                var (x2,z2)=At(b,right);
                double asked=Time.realtimeSinceStartupAsDouble;
                GroundJudge.Ask(0,new GroundChange(GroundKind.Dig,x,level+da,z,new float3((float)(x2-x),db-da,(float)(z2-z)),radius,0,flat),got=>
                {
                    double ms=1000*(Time.realtimeSinceStartupAsDouble-asked);
                    waited+=ms;
                    slowest=Math.Max(slowest,ms);
                    judged++;
                    dug+=got.Volume*GroundJudge.Bulk;
                    ore.soil+=got.soil; ore.rock+=got.rock; ore.ore+=got.ore; ore.spoil+=got.spoil;
                    if(got.ore>0) { ore.best=got.best; ore.grade=got.grade; }
                });
            }
            float start=Surface(At(-26,0).x,At(-26,0).z)-level;
            // The ramp drops one in four until there is rock overhead.
            const float bore=1.45f;
            const float rampStart=-27, rampEnd=-7;
            float Floor(float t) => math.lerp(start+.4f,-5.4f,saturate((t-rampStart)/(rampEnd-rampStart)));
            static float saturate(float v) => math.clamp(v,0,1);
            var work=new Queue<Action>();
            for(float t=rampStart;t<9;t+=2.5f)
            {
                float a=t, b=math.min(9,t+2.5f);
                work.Enqueue(()=>Cut(a,b,0,Floor(a)+.9f,Floor(b)+.9f,bore,true));
            }
            // The pit beside it, in lifts.
            for(int lift=0;lift<3;lift++)
            for(int k=0;k<5-lift;k++)
            {
                float a=-20+lift*.6f, right=8.5f+(k-(4-lift)*.5f)*1.9f, down=-1.0f-1.35f*lift;
                work.Enqueue(()=>Cut(a,a+7-1.4f*lift,right,down+1+start*.5f,down+1+start*.5f,1.35f,true));
            }
            int strokes=work.Count;
            float due=0;
            yield return Measure("digging two strokes a second",()=>
            {
                if(work.Count>0 && Time.time>=due)
                {
                    due=Time.time+.5f;
                    work.Dequeue()();
                }
                return work.Count>0 || !DugGround.Idle;
            });
            Say($"{strokes} strokes, an answer after {waited/judged:F1} ms mean, {slowest:F1} ms worst. Soil {ore.soil:F1} m3, rock {ore.rock:F1} m3, spoil {ore.spoil:F1} m3, {ore.best} {ore.ore:F2} m3 at {100*ore.grade:F0}%");
            Require(ore.ore>.05f,"the owner of the ground finds the ore in the tunnel");

            // Spoil goes back on the ground as heaps along the trench.
            float poured=0;
            for(int i=0;i<4;i++)
            {
                var (x,z)=At(-24+i*4.4f,-11);
                float volume=dug*.16f*(1-.12f*i);
                poured+=GroundJudge.Now(0,GroundJudge.Heap(x,Surface(x,z),z,volume,2.4f,math.radians(yaw)+.2f*i,0)).poured;
            }
            Say($"burst compiled jobs: {Unity.Burst.BurstCompiler.IsEnabled}");
            Say($"dug {dug:F0} m3 of loose spoil, poured {poured:F0} m3 back");
            yield return Measure("pouring four heaps",()=>!DugGround.Idle);

            yield return shot("dig-after",Eye(-34,7,1.9f),Eye(-14,-1,-.5f),58);
            yield return shot("dig-site",Eye(-37,13,4.6f),Eye(-14,1,-1.5f),58);
            yield return shot("dig-pit",Eye(-24,12.5f,1.75f),Eye(-15.5f,7.8f,-1.2f),62);
            yield return shot("dig-ramp",Eye(-31,1.2f,1.75f),Eye(-13,0,.2f),62);
            var (tx,tz)=At(-21,.3f);
            yield return shot("dig-portal",World(tx,level+Floor(-21)+1.75f,tz),World(At(-11,0).x,level+Floor(-11)+1.5f,At(-11,0).z),66);
            yield return shot("dig-heap",Eye(-31,-15,1.7f),Eye(-18,-11,.8f),52);
            yield return shot("dig-seam",Eye(-26.5f,3.7f,1.1f),Eye(-22.5f,1.4f,-.2f),58);
            yield return shot("dig-far",Eye(-88,30,3),Eye(-16,2,0),34);
            yield return shot("dig-above",Eye(-34,26,34),Eye(-14,2,0),52);

            // The meshes follow the pilot, so he has to go there. At 240 m the
            // terrain is blending into the distant grid and the pit with it.
            foreach(int away in new[]{120,240})
            {
                place(Eye(-away,20,0),Yaw(yaw));
                for(int i=0;i<150;i++) yield return null;
                yield return Settle();
                yield return shot("dig-from-"+away,Eye(-away,20,9),Eye(-16,2,0),2600f/away);
            }

            // Walk down the ramp and into the tunnel on foot.
            place(World(At(-29,0).x,Surface(At(-29,0).x,At(-29,0).z),At(-29,0).z),Yaw(yaw));
            yield return null;
            float cover=0, lowest=float.MaxValue;
            Press(Key.W);
            float began=Time.time, moved=began;
            var last=Vector3.zero;
            DugGround.Peak=0;
            while(Time.time<began+120 && Time.time<moved+4)
            {
                yield return null;
                var p=game.Rotation*game.transform.position;
                if((p-last).sqrMagnitude>.04f) { last=p; moved=Time.time; }
                cover=math.max(cover,GroundLedger.Cover(East+p.x,game.Local.Position.y+p.y+1,North+p.z));
                lowest=math.min(lowest,game.Local.Position.y+p.y-level);
                if(((East+p.x-vx)*way.x+(North+p.z-vz)*way.y)>3.5) break;
            }
            float took=Time.time-began;
            Press();
            for(int i=0;i<30;i++) yield return null;
            var foot=game.Rotation*game.transform.position;
            Say($"walked to {lowest:F2} m below the turf with {cover:F1} m of ground overhead, ground {DugGround.Peak:F2} ms worst while the detail follows the walker");
            Say($"after {took:F0} s stopped {(East+foot.x-vx)*way.x+(North+foot.z-vz)*way.y:F1} m from the vein and {(East+foot.x-vx)*side.x+(North+foot.z-vz)*side.y:F1} m off the middle, soil {level-GroundLedger.At(0,GroundLedger.Current,(int)Math.Floor(vx/8),(int)Math.Floor(vz/8)).field.At(vx,vz).head:F1} m deep there");
            float rough=0, headroom=float.MaxValue;
            for(float t=-13;t<=4;t+=.25f)
            {
                var (x,z)=At(t,0);
                float axis=Floor(t)+.9f;
                bool under=Physics.Raycast(World(x,level+axis,z),Quaternion.Inverse(game.Rotation)*Vector3.down,out var floor,4);
                rough=math.max(rough,under?math.abs(floor.distance-.9f):4);
                // Loose ground can leave the ramp open until the level bore begins.
                if(t<rampEnd) continue;
                bool over=Physics.Raycast(World(x,level+axis,z),Quaternion.Inverse(game.Rotation)*Vector3.up,out var roof,4);
                headroom=math.min(headroom,over?roof.distance+.9f:0);
            }
            Say($"tunnel floor within {rough:F2} m of the plan, at least {headroom:F2} m high");
            Require(rough<.2f && headroom>1.9f,"strokes join to a level floor under a closed roof");
            Require(cover>1.5f && lowest<-3,"a pilot walks down the ramp and stands in the tunnel under a roof");
            Say($"sky at the walker {GroundLedger.Sky(East+foot.x,game.Local.Position.y+foot.y+1.6f,North+foot.z):F3}, prints {game.GetComponent<Footprints>()?.Count}");
            var walkingEye=game.eyes.transform.localPosition;
            yield return shot("dig-out",World(At(2.5f,.2f).x,level+Floor(2.5f)+1.6f,At(2.5f,.2f).z),World(At(-12,0).x,level+Floor(-12)+2.2f,At(-12,0).z),66);
            var (px,pz)=At(-9,0);
            yield return shot("dig-prints",World(px,level+Floor(-9)+1.5f,pz),World(At(-7,.1f).x,level+Floor(-7),At(-7,.1f).z),52);

            game.eyes.transform.localPosition=walkingEye;
            // Photograph freezes the pilot and the work light. Move both before
            // it freezes them. The usual placement ray would land on the roof.
            IEnumerator Inside(string label,float ahead,float right,float turn,float pitch,float fov)
            {
                var (x,z)=At(ahead,right);
                var motor=game.GetComponent<CharacterController>();
                motor.enabled=false;
                game.transform.position=World(x,level+Floor(ahead)+.05f,z);
                motor.enabled=true;
                Physics.SyncTransforms();
                const BindingFlags fields=BindingFlags.Instance|BindingFlags.NonPublic;
                typeof(Expedition).GetField("yaw",fields).SetValue(game,Yaw(yaw+turn));
                typeof(Expedition).GetField("pitch",fields).SetValue(game,pitch);
                for(int i=0;i<30;i++) yield return null;
                var eye=game.eyes.transform;
                yield return shot(label,eye.position,eye.position+eye.forward,fov);
            }
            yield return Inside("dig-tunnel",-4.5f,.15f,0,6,66);
            yield return Inside("dig-vein",-1.8f,.45f,-46,15,54);

            // The seam: every open square must hand over to the volume without
            // a hole that a ray from above could fall through.
            int holes=0, off=0, rays=0;
            for(float a=-34;a<12;a+=.37f)
            for(float b=-14;b<16;b+=.41f)
            {
                var (x,z)=At(a,b);
                float top=Surface(x,z), low=top, high=top;
                // On a wall the answer changes within one cell of the mesh.
                foreach(var (e,n) in new[]{(.2f,0f),(-.2f,0f),(0f,.2f),(0f,-.2f)})
                {
                    float y=Surface(x+e,z+n);
                    low=math.min(low,y);
                    high=math.max(high,y);
                }
                rays++;
                bool hit=false, close=false;
                foreach(var h in Physics.RaycastAll(World(x,high+3,z),Quaternion.Inverse(game.Rotation)*Vector3.down,high-low+6))
                {
                    if(!GroundBed.Terrain(h.collider)) continue;
                    hit=true;
                    float y=high+3-h.distance;
                    close|=h.collider.name=="Fractured basalt" || y>low-.2f && y<high+.2f;
                }
                if(!hit) holes++;
                if(!close) off++;
            }
            Say($"{rays} rays from above: {holes} fell through, {off} found the mesh more than 20 cm from the field");
            Require(holes==0 && off<=rays/500,"the mesh, the field and the untouched terrain close without gaps");

            var cost=new Dictionary<int,List<double>>();
            var here=(int3)math.floor(new double3(vx,level-3,vz)/GroundLedger.Chunk);
            int open=0;
            foreach(int away in new[]{0,1,3,5,9,20})
            {
                var (cracks,rim,used)=Seams(here-new int3((int)(way.x*away),0,(int)(way.y*away)),cost);
                Say($"observer {away} chunks away: detail levels {Convert.ToString(used,2)}, {cracks} open edges, {rim} on the terrain border");
                open+=cracks;
            }
            foreach(var pair in cost)
            {
                pair.Value.Sort();
                if(pair.Value.Count>0) Say($"contouring level {pair.Key}: {pair.Value[0]:F2} ms best, {pair.Value[pair.Value.Count/2]:F2} ms median, {pair.Value[^1]:F1} ms worst of {pair.Value.Count} chunks with a surface");
            }
            Require(open<=4,"chunks of every size close against each other");

            yield return Report();
        }

        // Contour every chunk of the site with the sizes that an observer at one
        // place would get, then pair up all triangle edges. An edge without a
        // partner is a crack, unless it lies where the terrain mesh takes over.
        static (int cracks,int rim,int levels) Seams(int3 centre,Dictionary<int,List<double>> cost)
        {
            var world=GroundLedger.Current;
            var edges=new Dictionary<(int3,int3),int>();
            var border=new HashSet<int3>();
            int used=0;
            foreach(var key in world.chunks)
            {
                int level=DugGround.Level(key,centre);
                used|=1<<level;
                var job=DugGround.Contour(world,key,level,DugGround.Coarse(key,centre,level),out _);
                var clock=System.Diagnostics.Stopwatch.StartNew();
                job.Run();
                if(!cost.TryGetValue(level,out var times)) cost.Add(level,times=new List<double>());
                if(job.indices.Length>0) times.Add(clock.Elapsed.TotalMilliseconds);
                var ids=new int3[job.vertices.Length];
                for(int i=0;i<ids.Length;i++)
                {
                    var v=job.vertices[i];
                    ids[i]=(int3)math.round((v.position+(float3)((key-centre)*new int3(GroundLedger.Chunk,0,GroundLedger.Chunk)))*1024+.31f);
                    double x=key.x*8.0+v.position.x, z=key.z*8.0+v.position.z;
                    bool line=Math.Abs(x/4-Math.Round(x/4))<1e-5 || Math.Abs(z/4-Math.Round(z/4))<1e-5;
                    if(line && math.abs(v.ground.x)<.001f) border.Add(ids[i]);
                }
                for(int i=0;i<job.indices.Length;i+=3)
                for(int k=0;k<3;k++)
                {
                    var a=ids[job.indices[i+k]];
                    var b=ids[job.indices[i+(k+1)%3]];
                    if(a.Equals(b)) continue;
                    if(edges.TryGetValue((b,a),out int n)) { if(n==1) edges.Remove((b,a)); else edges[(b,a)]=n-1; }
                    else edges[(a,b)]=edges.TryGetValue((a,b),out n)?n+1:1;
                }
                DugGround.Free(job);
            }
            int cracks=0, rim=0;
            foreach(var (a,b) in edges.Keys)
            {
                if(border.Contains(a) && border.Contains(b)) { rim++; continue; }
                if(cracks++<6) Say($"open edge {(float3)a/1024+(float3)centre*8} {(float3)b/1024+(float3)centre*8}");
            }
            return (cracks,rim,used);
        }

        // Storage and wire costs, and that a replay gives the same ground.
        static IEnumerator Report()
        {
            var log=GroundLedger.Log(0);
            using var raw=new MemoryStream();
            using(var w=new BinaryWriter(raw,System.Text.Encoding.UTF8,true)) foreach(var c in log) c.Write(w);
            using var packed=new MemoryStream();
            using(var z=new BrotliStream(packed,System.IO.Compression.CompressionLevel.Optimal,true)) z.Write(raw.ToArray());
            Say($"{log.Count} changes, {raw.Length} bytes, {packed.Length} compressed ({(double)packed.Length/log.Count:F1} each)");
            for(int i=0;i<600 && GroundLedger.Current.crowded.Count>0;i++) yield return null;
            var world=GroundLedger.Current;
            long snapshots=0;
            int kept=0;
            foreach(var key in world.chunks)
            {
                // What a baked chunk would cost: distance in a narrow band and
                // the matter, at 25 cm, compressed.
                var field=GroundLedger.At(0,world,key.x,key.z).field;
                var bytes=new byte[33*33*33];
                bool any=false;
                for(int j=0;j<33;j++)
                for(int k=0;k<33;k++)
                for(int i=0;i<33;i++)
                {
                    double x=key.x*8.0+i*.25, z=key.z*8.0+k*.25;
                    var column=field.At(x,z);
                    float d=field.Evaluate(x,key.y*8f+j*.25f,z,column).distance-(key.y*8f+j*.25f-column.height)*column.steep;
                    any|=math.abs(d)>.01f;
                    bytes[(j*33+k)*33+i]=(byte)(int)math.clamp(math.round(d*64)+128,0,255);
                }
                if(!any) continue;
                using var shrunk=new MemoryStream();
                using(var z=new BrotliStream(shrunk,System.IO.Compression.CompressionLevel.Optimal,true)) z.Write(bytes);
                snapshots+=shrunk.Length;
                kept++;
            }
            Say($"{world.chunks.Count} chunks of 8 m, {kept} differ from the seed. Baked at 25 cm they take {snapshots/math.max(1,kept)} bytes each");

            var copy=new List<GroundChange>(log);
            var probes=new List<(double,double,float)>();
            for(int i=0;i<400;i++)
            {
                var c=copy[i%copy.Count];
                double x=c.X+(i%7-3)*.7, z=c.Z+(i%5-2)*.9;
                probes.Add((x,z,GroundLedger.Top(x,z,OceanWorld.IntactHeight(x,z))));
            }
            GroundLedger.Reset();
            raw.Position=0;
            using var r=new BinaryReader(raw);
            for(int i=0;i<copy.Count;i++)
            {
                if(!GroundChange.Read(r,out var c) || !c.Equals(copy[i])) throw new InvalidOperationException($"record {i} was altered by the wire");
                GroundLedger.Apply(0,c,true);
            }
            // Crowded blocks thin their lists in the background.
            for(int i=0;i<600 && (i<5 || !DugGround.Idle || GroundLedger.Current.crowded.Count>0);i++) yield return null;
            foreach(var (x,z,y) in probes)
                if(GroundLedger.Top(x,z,OceanWorld.IntactHeight(x,z))!=y) throw new InvalidOperationException($"replay differs at {x}, {z}");
            Require(true,"a late arrival that replays the log gets the same ground to the last bit");
        }
    }
}
#endif

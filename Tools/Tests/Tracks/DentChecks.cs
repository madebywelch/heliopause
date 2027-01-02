#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using UnityEngine;
using Kind=Heliopause.GroundBed.Kind;

namespace Heliopause
{
    public sealed partial class Footprints
    {
        // Swift, dent-erosion. Replay the same tide and ground edits with both
        // orders of the guard. Count calls at the simulated coast, including
        // the ones that used to be made while the entire trail was inland.
        internal static void CheckErosion()
        {
            const int coast=Own-1, pit=coast+1, tunnel=coast+2;
            double wrap=2*Math.PI*OceanWorld.Radius;
            var original=new Print[Capacity];
            for(int i=0;i<Capacity;i++)
                original[i]=new Print {
                    east=i-coast, north=i==coast ? 1-wrap : 0, under=i==tunnel,
                    life=i==pit ? .032f : i==coast ? .3f : .029f, depth=.03f,
                    runny=i%2==0 ? -.1f : 0
                };
            var current=(Print[])original.Clone();
            bool oldWash=false,newWash=false;
            int before=0,after=0,samples=0;
            int[] remaining={Capacity,Capacity-1,Capacity-1,1,0};
            bool[] washingAfter={true,false,true,true,false};
            for(int sweep=0;sweep<remaining.Length;sweep++)
            {
                int east=sweep==1 ? 2000 : 0;
                bool turned=sweep==1;
                (int live,int sea,bool dirty,List<(int,float,float)> near) Sweep(Print[] marks,bool baseline,ref bool wash)
                {
                    float dt=wash ? .25f : 1, wear=dt*(.0011f+.011f);
                    wash=false;
                    int live=0,seaCalls=0;
                    var visible=new List<(int,float,float)>();
                    for(int i=0;i<marks.Length;i++)
                    {
                        ref var p=ref marks[i];
                        if(p.life<=0) continue;
                        var offset=new Vector3((float)(p.east-east),0,(float)Math.IEEERemainder(p.north,wrap));
                        bool DryPit()
                        {
                            if(baseline) before++;
                            else
                            {
                                if(offset.sqrMagnitude>=40000 || i==tunnel) throw new InvalidOperationException($"Unexpected pit query at {i}");
                                after++;
                            }
                            return i==pit;
                        }
                        bool sample=baseline ? !p.under && !DryPit() && offset.sqrMagnitude<200*200
                                             : CanWash(p,offset) && !DryPit();
                        float clearance=1;
                        if(sample)
                        {
                            seaCalls++;
                            if(offset.sqrMagnitude>=40000) throw new InvalidOperationException($"Distant sea query at {i}");
                            if(i==coast || i==pit || i==tunnel) clearance=-.1f;
                        }
                        float taken=dt*Scour.Rate(clearance);
                        wash|=clearance<0;
                        p.life-=wear+taken;
                        if(p.runny>=0) p.runny=Mathf.MoveTowards(p.runny,1,2*taken);
                        // The first distant print loses its floor while away.
                        if(p.life<=0 || turned && i==0) { p=default; continue; }
                        live++;
                        if(!p.under && Mathf.Abs(offset.x)<=4.5f && Mathf.Abs(offset.z)<=4.5f)
                            visible.Add((i,p.depth*Mathf.SmoothStep(0,1,p.life*1.6f),p.runny));
                    }
                    return (live,seaCalls,turned || live==0,visible);
                }
                var a=Sweep(original,true,ref oldWash);
                var b=Sweep(current,false,ref newWash);
                samples+=b.sea;
                if(a.live!=b.live || a.sea!=b.sea || a.dirty!=b.dirty || oldWash!=newWash ||
                    !System.Linq.Enumerable.SequenceEqual(a.near,b.near) ||
                    newWash!=washingAfter[sweep] || b.live!=remaining[sweep])
                    throw new InvalidOperationException($"Erosion sweep {sweep}, {b.live} live, washing {newWash}");
                for(int i=0;i<Capacity;i++)
                    if(original[i].life!=current[i].life || original[i].runny!=current[i].runny)
                        throw new InvalidOperationException($"Erosion sweep {sweep}, mark {i}");
            }
            // 399 positions strictly inside the cutoff, minus the tunnel.
            // Three visits, then just the dry pit on the final sweep.
            if(after!=3*398+1 || samples!=3*397 || before<=after)
                throw new InvalidOperationException($"Erosion queries: pits {before} to {after}, sea {samples}");
            UnityEngine.Debug.Log($"LOOK rut PASS erosion: dry pit calls {before} to {after}, sea calls {samples} in both, no distant queries");
        }
    }

    public static partial class RutChecks
    {
        static float Sunk(int i) => Undercarriage.Sunk(i);

        static void Report(string name) => Log($"{name}: shoes {1000*Sunk(0):F1} {1000*Sunk(1):F1} {1000*Sunk(2):F1} {1000*Sunk(3):F1} mm, {Land().Heavy.Count} dents");

        static void Plates()
        {
            GroundBed sand=new(0,.05f,.9f,.35f,0), soil=new(0,.05f,.9f,.64f,0), mud=new(0,.05f,.9f,.9f,0), snow=new(0,.1f,.6f,.5f,.72f),
                turf=new(.9f,.05f,.9f,.7f,0), gravel=new(0,.3f,.2f,.5f,0), rock=new(0,1,0,.5f,0);
            var shoe=new Footprints.Sole(default,Quaternion.identity,new(.8f,.8f),.469f,false);
            float quarter=ShipType.Dray.ParkedKg/4;
            float Foot(GroundBed b) => 1000*Footprints.Even(b.Bear,quarter,shoe,0);
            Log($"shoe depth in mm: sand {Foot(sand):F0}, mud {Foot(mud):F0}, snow {Foot(snow):F0}, soil {Foot(soil):F0}, turf {Foot(turf):F0}, gravel {Foot(gravel):F0}, rock {Foot(rock):F1}");
            Require(Foot(sand)>Foot(rock) && Foot(mud)>Foot(rock) && Foot(rock)<.5f,"a loaded shoe sinks deeper in loose ground than on rock");
            Require(sand.Hard==0 && turf.Hard==0 && gravel.Hard==0 && rock.Hard==1,"only bare rock is scratched");
            Require(Mathf.Abs(Footprints.Even(sand.Bear,2*quarter,shoe,0)/Footprints.Even(sand.Bear,quarter,shoe,0)-2)<.001f,"depth follows the weight on a level shoe");

            // The ground carries the same weight wherever it touches.
            float[] flat=new float[8], corner={0,.03f,.03f,.03f,.03f,.03f,.03f,.03f}, slope={0,.01f,.02f,.03f};
            float level=Footprints.Yield(flat,.02f,false), high=Footprints.Yield(corner,.02f,false), tilted=Footprints.Yield(slope,.02f,true);
            float push=0, square=0;
            foreach(float g in corner) push+=Mathf.Max(0,high-g);
            foreach(float g in slope) square+=Mathf.Max(0,tilted-g)*Mathf.Max(0,tilted-g);
            Require(Mathf.Abs(level-.02f)<1e-4f && high>level && Mathf.Abs(push-.16f)<.001f && Mathf.Abs(square-.0016f)<2e-5f,
                FormattableString.Invariant($"a rise takes the load first, {1000*level:F0} mm on the level, {1000*high:F0} mm on one corner"));

            // Landings come and go beside a ship that stays for days.
            var ring=new Footprints.Dents();
            int at=0;
            int Mark() => ring.Open(at++,0,0,0,shoe,out _);
            int parked=Mark();
            for(int i=0;i<5*Footprints.Dents.Capacity;i++) ring.Release(Mark());
            Require(ring.Holds(parked) && ring.At(parked).held,"a parked ship keeps its mark through five rings of newer ones");
            int room=0;
            for(int i=0;i<4*Footprints.Dents.Capacity;i++) if(Mark()>=0) room++;
            Require(room==Footprints.Dents.Capacity-1 && ring.Holds(parked) && ring.Count==Footprints.Dents.Capacity,$"when every place is in use one more shoe leaves no mark, {room} found room");
            ring.Dispose();

            Require(FloraTread.Weigh(1.5f)<FloraTread.Plate && FloraTread.Weigh(9)<FloraTread.Plate &&
                new FloraPassage.Step{press=0xfff}.Tyre(0)<FloraTread.Plate,"no stair, foot or tyre counts as a landing plate");
        }

        static IEnumerator DentChecks()
        {
            Plates();
            foreach(var (world,kind) in Grounds)
            {
                if(Wanted("dent-scratch") && kind!=Kind.Rock) continue;
                if(!SeekPad(world,kind,out var site))
                {
                    if(kind!=Kind.Mud) throw new InvalidOperationException($"No landing on {kind}");
                    // Not every terrain has a level bog as long as the ship. dent-wet rains on soil instead.
                    Log($"no landing on {kind}");
                    continue;
                }
                // Three of these grounds share a world. Start each one clean.
                Land()?.Heavy.Clear();
                yield return Land(site);
                float deck=game.Local.Position.y;
                var pose=game.Rotation;
                yield return Gate(true);
                yield return frames(40);
                string name=kind.ToString().ToLowerInvariant();
                Report(name);
                var land=Land();
                Require(game.Local.Position.y==deck && game.Rotation==pose,name+": the ship stands exactly as before");
                game.enabled=false;
                for(int i=0;i<4;i++)
                {
                    // Rig bodies move points in the ship's rest frame, including the sole.
                    var rig=game.Model.Rig;
                    var leg=rig.Plan.legs[i];
                    var shoe=rig.Root.InverseTransformPoint(rig.Body(leg.foot).TransformPoint(leg.sole));
                    game.eyes.transform.position=On(Flat(shoe+new Vector3(0,0,1.4f)),1.6f);
                    yield return frames(3);
                    var m=Read(Flat(shoe),.30f);
                    if(kind!=Kind.Rock) Require(Mathf.Abs(-m.mean-Sunk(i))<.35f*Sunk(i)+.004f,FormattableString.Invariant($"{name}: shoe {i} stands {1000*Sunk(i):F1} mm deep in a dent of {-1000*m.mean:F1} mm"));
                }
                game.enabled=true;

                if(kind==Kind.Grass)
                {
                    int Worn(Vector3 p) { var f=Flat(p); return Flora.tread.Look(world,OceanWorld.Seed(world),East+f.x,North+f.y,0).wear; }
                    var side=Vector3.right;
                    var sole=LandingGear.Feet[2];
                    int least=255;
                    for(int i=-2;i<=2;i++) least=Mathf.Min(least,Worn(sole+Vector3.forward*(.25f*i)));
                    int beside=Mathf.Max(Worn(sole+side),Worn(sole-side));
                    Require(least>=80 && beside==0,$"grass: the shoe grinds down what grew under it, wear {least}, and nothing beside them, wear {beside}");
                }

                // A parked ship costs no redraws and its marks do not age.
                int marks=land.Heavy.At(land.Heavy.Newest) is { held:true,lip:true } ? 5 : 4;
                int version=land.Heavy.Version;
                yield return frames(90);
                Require(land.Heavy.Version==version && land.Heavy.Count==marks,$"{name}: {marks} dents, redrawn {land.Heavy.Version-version} times in three seconds at rest");

                yield return Gate(false);
                if(kind==Kind.Rock)
                {
                    yield return Sun(24);
                    var spot=Flat(LandingGear.Feet[2]);
                    double markEast=East+spot.x,markNorth=North+spot.y;
                    game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,game.Local.Position.y+30,new Vector3(0,6,0));
                    yield return frames(20);
                    spot=new Vector2((float)(markEast-East),(float)(markNorth-North));
                    yield return shot("rock-scratch",On(spot+new Vector2(.35f,-.75f),1.65f),On(spot),58);
                }
                if(kind!=Kind.Sand) continue;

                // Somebody else sees this ship. Same pose, same ground, same marks.
                var depths=new float[4];
                for(int i=0;i<4;i++) depths[i]=Sunk(i);
                double east=East,north=North;
                float height=game.Local.Position.y;
                int homeX=(int)Math.Round(east/4)*4, homeZ=(int)Math.Round(north/4)*4;
                // Search all around the first pad. The observer stands 32 m from
                // the ship and the guest probes the ground within 85 m of the eyes.
                bool parked=false;
                for(int dz=-48;dz<=48 && !parked;dz+=4)
                for(int dx=-48;dx<=48 && !parked;dx+=4)
                {
                    int distance2=dx*dx+dz*dz;
                    if(distance2<24*24 || distance2>48*48) continue;
                    int x=homeX+dx, z=homeZ+dz;
                    if(!LandingSite.Survey(world,x,z,OceanWorld.Height(x,z),out var next,out _)) continue;
                    bool sand=true;
                    foreach(var foot in LandingGear.Feet)
                        sand&=Bed(x+foot.x,z+foot.z,out float y,out _).Surface==kind && y>2.5f;
                    if(!sand) continue;
                    Log($"sand survey from {homeX},{homeZ} to {x},{z}");
                    yield return Park(next);
                    parked=true;
                }
                Require(parked,"survey found a second sand landing within guest range");
                Require(land.Heavy.Count==marks+4,$"the old marks stay when the ship leaves, {land.Heavy.Count} dents");
                var other=new CrewShip(game);
                var frame=Quaternion.Inverse(game.Rotation);
                for(int i=0;i<20;i++)
                {
                    other.Show(frame*new Vector3((float)(east-East),height-game.Local.Position.y,(float)(north-North)),frame*pose,true,0,0,1f/30);
                    yield return frames(1);
                }
                var seen=new float[4];
                for(int i=0;i<4;i++) seen[i]=other.Sunk(i);
                Log($"own {1000*depths[0]:F1} {1000*depths[1]:F1} {1000*depths[2]:F1} {1000*depths[3]:F1} mm, seen by another player {1000*seen[0]:F1} {1000*seen[1]:F1} {1000*seen[2]:F1} {1000*seen[3]:F1} mm");
                bool agree=true;
                for(int i=0;i<4;i++) agree&=Mathf.Abs(seen[i]-depths[i])<.12f*depths[i]+.001f;
                Require(agree && land.Heavy.Count==marks+4,"another player's copy of the ship finds the same marks from its pose alone");
                other.Dispose();
                yield return frames(3);

                // Drift fast enough to skid before the struts grip below 1 m/s.
                game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,game.Local.Position.y+2,new Vector3(1.6f,-2.6f,0));
                yield return frames(400);
                var struck=default(Footprints.Dent);
                for(int i=0;i<Footprints.Dents.Capacity;i++)
                    if(land.Heavy.Holds(land.Heavy.Newest-i) && land.Heavy.At(land.Heavy.Newest-i) is { held:true } d && d.shock>=struck.shock) struck=d;
                // Compare each shoe on the same ground. The live ship still holds
                // its dents, so a stationary copy presses fresh ones without shock.
                var still=new CrewShip(game);
                still.Show(Vector3.zero,Quaternion.identity,true,0,0,1f/30);
                bool deeper=false;
                for(int i=0;i<4;i++)
                {
                    float quiet=still.Sunk(i), hard=Sunk(i);
                    Log($"sand shoe {i}: parked {1000*quiet:F1} mm, landed {1000*hard:F1} mm");
                    deeper|=quiet>0 && hard>1.05f*quiet;
                }
                still.Dispose();
                yield return shot("sand-hard-landing",On(Flat(LandingGear.Feet[3]+new Vector3(1.75f,0,-1.25f)),.7f),On(Flat(LandingGear.Feet[3]),.05f),48);
                Require(game.Local.Seated && struck.shock>.2f && deeper && struck.slip.magnitude>.005f,
                    FormattableString.Invariant($"a hard landing deepens a shoe mark by over 5%, slides {1000*struck.slip.magnitude:F0} mm and strikes at {struck.shock:F2}"));
                int standing=land.Heavy.Count;
                game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,game.Local.Position.y+30,new Vector3(0,6,0));
                yield return frames(20);
                Require(land.Heavy.Count==standing && Sunk(0)==0 && Sunk(3)==0,"the marks stay behind after takeoff and the shoes hang free");
                if(!LandingSite.Survey(world,homeX,homeZ,OceanWorld.Height(homeX,homeZ),out var back,out _)) throw new InvalidOperationException("No way back");
                yield return Park(back);

                // Fading.
                var erode=typeof(Footprints.Dents).GetMethod("Erode",BindingFlags.Instance|BindingFlags.NonPublic);
                for(int i=0;i<20;i++) erode.Invoke(land.Heavy,new object[]{land,1f,.06f,false});
                int kept=0;
                for(int i=0;i<Footprints.Dents.Capacity;i++) if(land.Heavy.Holds(land.Heavy.Newest-i) && land.Heavy.At(land.Heavy.Newest-i).held) kept++;
                Require(land.Heavy.Count==4 && kept==4,$"weather clears the old marks and leaves the four under the ship, {land.Heavy.Count} dents");
            }
        }

        // The picture with and without marks, in turns so that whatever else
        // the machine does falls on both alike.
        static IEnumerator Compare(string label,Vector3 eye,Vector3 at)
        {
            game.enabled=false;
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(at-eye));
            game.eyes.fieldOfView=60;
            var land=Land();
            var times=new[]{new List<double>(),new List<double>()};
            var timing=new FrameTiming[1];
            yield return frames(60);
            for(int turn=0;turn<48;turn++)
            {
                land.enabled=turn%2==0;
                yield return frames(8);
                for(int i=0;i<16;i++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    yield return frames(1);
                    if(FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) times[turn%2].Add(timing[0].gpuFrameTime);
                }
            }
            land.enabled=true;
            foreach(var list in times) list.Sort();
            // Other work on the machine only ever adds time, so read near the fast end.
            double Fast(int i) => times[i].Count>0 ? times[i][times[i].Count/10] : 0;
            Log($"cost of the picture, {label}: {Fast(0):F2} ms with marks, {Fast(1):F2} ms without, {Fast(0)-Fast(1):+0.00;-0.00} ms at {game.eyes.pixelWidth}x{game.eyes.pixelHeight} on {SystemInfo.graphicsDeviceName}");
            game.enabled=true;
        }

        static IEnumerator DentCosts()
        {
            if(!SeekPad(1,Kind.Sand,out var site)) throw new InvalidOperationException("No sand");
            yield return Land(site);
            yield return Gate(true);
            yield return frames(40);
            var tip=game.CargoRamp.Tip;
            yield return Compare("the toe from half a metre",On(Flat(tip+new Vector3(2.4f,0,-.9f)),.6f),On(Flat(tip+new Vector3(1,0,0)),0));
            yield return Compare("the ramp from standing height",On(Flat(tip+new Vector3(3,0,-3.2f)),1.7f),On(Flat(tip),0));
            yield return Compare("the ship from 30 m",On(Flat(new Vector3(20,0,-34)),1.7f),On(Flat(new Vector3(0,0,-10)),1));

            game.enabled=false;
            game.eyes.transform.position=On(Flat(tip+new Vector3(2.4f,0,-1)),1.6f);
            yield return frames(4);
            Cost("a parked ship and its ramp");
            var idle=(Action)typeof(Footprints).GetMethod("LateUpdate",BindingFlags.Instance|BindingFlags.NonPublic).CreateDelegate(typeof(Action),Land());
            idle();
            long began=Stopwatch.GetTimestamp();
            for(int i=0;i<2000;i++) idle();
            Log($"a parked ship with the ramp down costs {(Stopwatch.GetTimestamp()-began)*PerMicro/2000:F1} us of script a frame");
            var gear=new Footprints.Bearing();
            var sole=new Footprints.Sole(On(Flat(new Vector3(8,0,-20))),Level,new(.8f,.8f),.469f,false);
            gear.Press(game,sole,4000,1f/60);
            long heap=GC.GetAllocatedBytesForCurrentThread(), start=Stopwatch.GetTimestamp();
            for(int i=0;i<2000;i++) gear.Press(game,sole,4000,1f/60);
            double micro=(Stopwatch.GetTimestamp()-start)*PerMicro/2000;
            heap=GC.GetAllocatedBytesForCurrentThread()-heap;
            gear.Release(game);
            Log($"one shoe or ramp works out its mark in {micro:F1} us, only while it moves");
            Require(heap==0,$"{heap} bytes allocated in 2000 of them");
            game.enabled=true;
        }
    }
}
#endif

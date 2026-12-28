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
    public static partial class RutChecks
    {
        static float Sunk(int i) => Undercarriage.Sunk(i);

        static void Report(string name) => Log($"{name}: ramp toe {1000*game.CargoRamp.Sunk:F1} mm, shoes {1000*Sunk(0):F1} {1000*Sunk(1):F1} {1000*Sunk(2):F1} {1000*Sunk(3):F1} mm, {Land().Heavy.Count} dents");

        static void Plates()
        {
            GroundBed sand=new(0,.05f,.9f,.35f,0), soil=new(0,.05f,.9f,.64f,0), mud=new(0,.05f,.9f,.9f,0), snow=new(0,.1f,.6f,.5f,.72f),
                turf=new(.9f,.05f,.9f,.7f,0), gravel=new(0,.3f,.2f,.5f,0), rock=new(0,1,0,.5f,0);
            var lip=new Footprints.Sole(default,Quaternion.identity,new(1.788f,.15f),0,true);
            var shoe=new Footprints.Sole(default,Quaternion.identity,new(.446f,.7245f),.163f,false);
            float quarter=ShipType.Sounder.ParkedKg/4;
            float Toe(GroundBed b) => 1000*Footprints.Even(b.Bear,CargoRamp.ToeKg,lip,.32f);
            float Foot(GroundBed b) => 1000*Footprints.Even(b.Bear,quarter,shoe,0);
            Log($"level ground, ramp then shoe in mm: sand {Toe(sand):F0} {Foot(sand):F0}, mud {Toe(mud):F0} {Foot(mud):F0}, snow {Toe(snow):F0} {Foot(snow):F0}, soil {Toe(soil):F0} {Foot(soil):F0}, turf {Toe(turf):F0} {Foot(turf):F0}, gravel {Toe(gravel):F0} {Foot(gravel):F0}, rock {Toe(rock):F1} {Foot(rock):F1}");
            Require(Toe(sand) is >=30 and <=60 && Toe(mud) is >=30 and <=60 && Toe(soil) is >=10 and <=30 && Toe(turf) is >=10 and <=30 && Toe(gravel) is >2 and <15 && Toe(rock)<.5f,
                "the ramp sinks 3 to 6 cm in sand and mud, 1 to 3 in soil and turf, scrapes gravel and never enters rock");
            Require(Foot(sand)>Toe(sand) && Foot(mud)>Toe(mud) && Foot(rock)<.5f && Foot(sand)<1000*Footprints.Bearing.Limit,"a shoe with a quarter of the ship on it goes deeper than the ramp in loose ground");
            Require(sand.Hard==0 && turf.Hard==0 && gravel.Hard==0 && rock.Hard==1,"only bare rock is scratched");
            Require(Mathf.Abs(Footprints.Even(sand.Bear,4*CargoRamp.ToeKg,lip,.32f)/Footprints.Even(sand.Bear,CargoRamp.ToeKg,lip,.32f)-2)<.001f &&
                Mathf.Abs(Footprints.Even(sand.Bear,2*quarter,shoe,0)/Footprints.Even(sand.Bear,quarter,shoe,0)-2)<.001f,"depth follows the weight, by the square root under a slanted lip");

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
                var ramp=(CargoRamp)game.CargoRamp;
                float deck=game.Local.Position.y;
                var pose=game.Rotation;
                yield return Gate(true);
                yield return frames(40);
                string name=kind.ToString().ToLowerInvariant();
                Report(name);
                var land=Land();
                Require(game.Local.Position.y==deck && game.Rotation==pose,name+": the ship stands exactly as before");
                // Colliders. Boots still meet the ramp where the solver put it.
                var tread=CargoRamp.Hinge+ramp.Tilt*new Vector3(.4f,ramp.RunLength-.3f,0);
                Require(Physics.Raycast(tread+Vector3.up*.4f,Vector3.down,out var solid,.9f) && ramp.IsTread(solid) &&
                    Mathf.Abs(Vector3.Dot(solid.point-ramp.Tip,ramp.Tilt*Vector3.forward))<.001f,name+": the solid ramp has not moved");
                float drawn=0;
                foreach(var part in ramp.Root.GetComponentsInChildren<MeshRenderer>())
                    if(part.name=="Stern / Load slide 5") drawn=Vector3.Dot(ramp.Tip-part.transform.TransformPoint(0,1.76f,0),Level*Vector3.up);
                Require(Mathf.Abs(drawn-ramp.Sunk)<.0015f,FormattableString.Invariant($"{name}: the drawn toe stands {1000*drawn:F1} mm lower, its dent is {1000*ramp.Sunk:F1} mm"));

                // The trough under the lip, seen from beside it.
                var lip=ramp.Tip-ramp.Tilt*new Vector3(0,.03f,.038f);
                game.enabled=false;
                game.eyes.transform.position=On(Flat(lip+new Vector3(2.2f,0,-1)),1.6f);
                yield return frames(4);
                float most=0,rim=0;
                for(int i=-3;i<=3;i++)
                {
                    var m=Read(Flat(lip+new Vector3(.5f*i,0,0)),.16f);
                    most=Mathf.Max(most,-m.low);
                    rim=Mathf.Max(rim,m.high);
                }
                Log($"{name}: map at the lip {1000*most:F1} mm deep, bank {1000*rim:F1} mm");
                if(kind==Kind.Rock) Require(ramp.Sunk<.001f && most is >.0003f and <.006f && rim<.008f,"rock only takes a scratch and a few chips");
                else
                {
                    Require(most>.75f*ramp.Sunk && most<1.6f*ramp.Sunk+.004f && rim>.08f*ramp.Sunk,name+" has a trough and a bank");
                    if(kind is Kind.Sand or Kind.Mud) Require(ramp.Sunk is >.028f and <.065f,name+" takes 3 to 6 cm");
                    if(kind is Kind.Soil or Kind.Grass) Require(ramp.Sunk is >.009f and <.034f,name+" takes 1 to 3 cm");
                }
                for(int i=0;i<4;i++)
                {
                    var shoe=Undercarriage.Parts(i)[0].position;
                    game.eyes.transform.position=On(Flat(shoe+new Vector3(0,0,1.4f)),1.6f);
                    yield return frames(3);
                    var m=Read(Flat(shoe),.30f);
                    if(kind!=Kind.Rock) Require(Mathf.Abs(-m.mean-Sunk(i))<.35f*Sunk(i)+.004f,FormattableString.Invariant($"{name}: shoe {i} stands {1000*Sunk(i):F1} mm deep in a dent of {-1000*m.mean:F1} mm"));
                }
                game.enabled=true;

                if(kind==Kind.Grass)
                {
                    int Worn(Vector3 p) { var f=Flat(p); return Flora.tread.Look(world,OceanWorld.Seed(world),East+f.x,North+f.y,0).wear; }
                    var side=Vector3.Cross(KestrelGear.Toe(2),Vector3.up);
                    var sole=LandingGear.Feet[2];
                    int least=255;
                    for(int i=-2;i<=2;i++) least=Mathf.Min(least,Mathf.Min(Worn(sole+KestrelGear.Toe(2)*(.25f*i)),Worn(ramp.Tip+new Vector3(.8f*i,0,.12f))));
                    int beside=Mathf.Max(Mathf.Max(Worn(sole+side),Worn(sole-side)),Worn(ramp.Tip-new Vector3(0,0,.6f)));
                    Require(least>=80 && beside==0,$"grass: the shoe and the lip grind down what grew under them, wear {least}, and nothing beside them, wear {beside}");
                }

                // A parked ship costs no redraws and its marks do not age.
                int version=land.Heavy.Version;
                long heap=GC.GetAllocatedBytesForCurrentThread();
                yield return frames(90);
                Require(land.Heavy.Version==version && land.Heavy.Count==5,$"{name}: five dents, redrawn {land.Heavy.Version-version} times in three seconds at rest");

                float first=ramp.Sunk;
                if(kind==Kind.Sand)
                {
                    // A trike with a case rolls down over the lip.
                    float before=ramp.Sunk, held=0;
                    for(int i=0;i<=60;i++)
                    {
                        var at=Vector3.Lerp(CargoRamp.Hinge,ramp.Tip,i/60f);
                        Footprints.Roll(game,2,new RollingGear(at,Quaternion.LookRotation(ramp.Tip-CargoRamp.Hinge),0,1,80),1f/30);
                        yield return frames(1);
                        held=Mathf.Max(held,ramp.Sunk);
                    }
                    yield return frames(10);
                    Require(held>1.03f*before && held<1.3f*before,FormattableString.Invariant($"a loaded trike over the lip presses it from {1000*before:F0} to {1000*held:F0} mm"));
                }
                yield return Gate(false);
                Require(ramp.Sunk==0 && land.Heavy.Count==5,name+": the mark stays when the ramp lifts");
                if(kind==Kind.Rock)
                {
                    // A stiff lip meets a ledge in one or two places. Look there.
                    int touch=0;
                    for(int i=0;i<Footprints.Dents.Capacity;i++)
                        if(land.Heavy.Holds(land.Heavy.Newest-i) && land.Heavy.At(land.Heavy.Newest-i) is { lip:true } scar)
                            for(int k=1;k<4;k++) if(scar.front[k]>scar.front[touch]) touch=k;
                    var spot=lip+new Vector3(-(touch/1.5f-1)*1.6f,0,0);
                    Log($"rock touches the lip at {spot.x:F2} m");
                    yield return Sun(24);
                    yield return shot("rock-scratch",On(Flat(spot+new Vector3(.35f,0,-.75f)),.55f),On(Flat(spot),0),50);
                }
                if(kind!=Kind.Sand) continue;

                int fresh=land.Heavy.Newest;
                for(int again=0;again<6;again++) { yield return Gate(true); yield return frames(30); if(again<5) yield return Gate(false); }
                Require(land.Heavy.Count==5 && ramp.Sunk>1.05f*first && ramp.Sunk<=Footprints.Bearing.Limit,FormattableString.Invariant($"seven visits to the same spot work it from {1000*first:F0} to {1000*ramp.Sunk:F0} mm, still one trough"));
                Require(land.Heavy.Newest>fresh && land.Heavy.At(land.Heavy.Newest).lip,"the last visit lies on top of whatever crossed the trough before it");

                yield return Gate(false);

                // Somebody else sees this ship. Same pose, same ground, same marks.
                var depths=new float[4];
                for(int i=0;i<4;i++) depths[i]=Sunk(i);
                double east=East,north=North;
                float height=game.Local.Position.y;
                bool parked=false;
                for(int i=0;i<200 && !parked;i++)
                {
                    int x=(int)Math.Round(east/4)*4+4*(i%5-2), z=(int)Math.Round(north/4)*4+48+4*(i/5);
                    if(!LandingSite.Survey(world,x,z,OceanWorld.Height(x,z),out var next,out _)) continue;
                    yield return Park(next);
                    parked=true;
                }
                Require(parked && land.Heavy.Count==9,$"the old marks stay when the ship leaves, {land.Heavy.Count} dents");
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
                Require(agree && land.Heavy.Count==9,"another player's copy of the ship finds the same marks from its pose alone");
                // Its ramp, known by an angle and a slope, on untouched ground.
                land.Heavy.Clear();
                var hull=new GameObject("Another Sounder").transform;
                hull.SetPositionAndRotation(frame*new Vector3((float)(east-East),height-game.Local.Position.y,(float)(north-North)),frame*pose);
                var twin=new CargoRamp(hull,false);
                twin.Pose(1,ramp.SlopeDegrees);
                for(int i=0;i<60;i++) twin.Bed(game,true,1f/30);
                Require(Mathf.Abs(twin.Sunk-first)<.12f*first,FormattableString.Invariant($"another player sees the toe {1000*twin.Sunk:F1} mm deep, its owner {1000*first:F1} mm"));

                // More visits by others than there is room for do not lift it out again.
                var visitor=new Footprints.Bearing();
                for(int i=0;i<Footprints.Dents.Capacity+6;i++)
                {
                    visitor.Press(game,new(On(new Vector2(9+1.5f*(i%7),-24+1.5f*(i/7))),Level,new(.446f,.7245f),.163f,false),3000,1);
                    visitor.Release(game);
                }
                var edge=twin.Tip-twin.Tilt*new Vector3(0,.03f,.038f);
                var lay=Flat(hull.TransformPoint(edge));
                game.enabled=false;
                game.eyes.transform.position=On(lay,1.6f);
                yield return frames(4);
                float left=-Read(lay,.12f).low;
                game.enabled=true;
                Require(left>.75f*twin.Sunk,FormattableString.Invariant($"after a full ring of newer marks the toe still stands in {1000*left:F1} mm"));
                twin.Depart(game);
                twin.Dispose();
                UnityEngine.Object.Destroy(hull.gameObject);
                other.Dispose();
                yield return frames(3);

                // Drop the ship from two metres with some drift, through the real struts.
                float quiet=Sunk(2);
                game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,game.Local.Position.y+2,new Vector3(.6f,-2.6f,0));
                yield return frames(400);
                var struck=default(Footprints.Dent);
                for(int i=0;i<Footprints.Dents.Capacity;i++)
                    if(land.Heavy.Holds(land.Heavy.Newest-i) && land.Heavy.At(land.Heavy.Newest-i) is { held:true } d && d.shock>=struck.shock) struck=d;
                float hard=Mathf.Max(Mathf.Max(Sunk(0),Sunk(1)),Mathf.Max(Sunk(2),Sunk(3)));
                yield return shot("sand-hard-landing",On(Flat(LandingGear.Feet[3]+new Vector3(1.75f,0,-1.25f)),.7f),On(Flat(LandingGear.Feet[3]),.05f),48);
                Require(game.Local.Seated && struck.shock>.2f && hard>1.05f*quiet && struck.slip.magnitude>.005f,
                    FormattableString.Invariant($"a hard landing presses {1000*hard:F0} mm instead of {1000*quiet:F0}, slides {1000*struck.slip.magnitude:F0} mm and strikes at {struck.shock:F2}"));
                int standing=land.Heavy.Count;
                game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,game.Local.Position.y+30,new Vector3(0,6,0));
                yield return frames(20);
                Require(land.Heavy.Count==standing && Sunk(0)==0 && Sunk(3)==0,"the marks stay behind after takeoff and the shoes hang free");
                int homeX=(int)Math.Round(east/4)*4, homeZ=(int)Math.Round(north/4)*4;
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
            var sole=new Footprints.Sole(On(Flat(new Vector3(8,0,-20))),Level,new(.446f,.7245f),.163f,false);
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

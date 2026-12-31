#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using Debug=UnityEngine.Debug;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // The four wheeler on made ground, one gravity after another. Every number
    // here is a promise about how it drives, whatever it comes to look like.
    public static partial class VehicleChecks
    {
        static Drover rover=default;
        static GameObject field=default;
        static Quaternion flat;
        static double clock;
        // What the two receivers carry in the next run, 37 kg being the heaviest case.
        static (float fore,float aft) haul;
        static string Load => haul.fore+haul.aft>0?$"{haul.fore+haul.aft:F0} kg":"empty";
        static readonly Key[] WA={Key.W,Key.A},WD={Key.W,Key.D},SD={Key.S,Key.D},Halt={Key.Space};

        // One bad number says little. Report them all, then fail.
        static int bad;
        static void Note(bool good,FormattableString text)
        {
            if(!good) bad++;
            Debug.Log((good?"PASS ":"FAIL ")+FormattableString.Invariant(text));
        }
        static VehicleSprings Springs => rover.Frame.Springs;
        static float Weigh(int world) => (float)(OceanWorld.Mu(world)/(OceanWorld.Radius*OceanWorld.Radius));
        static Vector3 Up => flat*Vector3.up;
        // The nearest clear, level ground aft of the side hatch on either beam.
        internal static bool Outside(Expedition game,Vehicle vehicle)
        {
            for(int ring=0;ring<4;ring++)
                for(int i=0;i<10;i++)
                {
                    float side=i%2==0?1:-1, x=side*(9+2.5f*ring), z=-4+(i/2-2)*3;
                    if(vehicle.Park(new Vector3(x,0,z),side>0?0:180)) return true;
                }
            return false;
        }

        // Metres along and across the made ground, and height over it.
        static Vector3 Spot => field.transform.InverseTransformPoint(rover.Root.position);
        static float Lean => Mathf.Asin(Mathf.Clamp(Vector3.Dot(rover.Frame.Body.right,Up),-1,1))*Mathf.Rad2Deg;
        static float Tilt => Vector3.Angle(rover.Frame.Body.up,Up);

        static void Field(Func<float,float,float> height,float wide=40,float from=-10,float to=60,float cell=.125f)
        {
            if(field) Object.DestroyImmediate(field);
            field=Lay("Ocean island",height,wide,from,to,cell,new Vector3(80,26,-20),flat);
            Physics.SyncTransforms();
        }

        static void Begin(Func<float,float,float> height,float x,float z,float yaw=0)
        {
            rover.Stow(0,haul.fore);
            rover.Stow(1,haul.aft);
            const float d=.5f;
            var normal=new Vector3(height(x-d,z)-height(x+d,z),2*d,height(x,z-d)-height(x,z+d)).normalized;
            typeof(Vehicle).GetMethod("Rest",Hidden).Invoke(rover,new object[]{field.transform.TransformPoint(x,height(x,z)+.01f,z),
                flat*Quaternion.FromToRotation(Vector3.up,normal)*Quaternion.Euler(0,yaw,0)});
            Set(rover,"steer",0f);
            rover.RestoreCharge(Vehicle.BatteryKWh);
            if(!rover.Powered) rover.TogglePower();
            Go(1.2f,None);
        }

        // Returns early when the watcher says so.
        static float Go(float seconds,Key[] hands,Func<bool> until=null,float dt=1f/60)
        {
            Press(hands);
            float t=0;
            while(t<seconds-1e-4f)
            {
                t+=dt;
                rover.Tick(game.Hands,dt);
                if(until?.Invoke()==true) break;
            }
            Press();
            return t;
        }

        static float Flat(float x,float z) => 0;

        static int Hanging()
        {
            int n=0;
            for(int i=0;i<4;i++) if(Springs[i].Load<=0) n++;
            return n;
        }

        // The crash trials leave craters, and Moor then takes the next clearing the
        // game finds, which may be another one in every build. A degree of slope is
        // enough to change these numbers, so they have a place of their own, nearly level
        // and 6 m above the sea. The floor under the steep ramp lies below the ground.
        const int MadeEast=-17280, MadeNorth=2840;
        static void Settle()
        {
            if(!LandingSite.Claim(MadeEast,MadeNorth))
                throw new InvalidOperationException($"The clearing at {MadeEast}, {MadeNorth} for the drives on made ground is no longer fit to land on");
            var site=LandingSite.Current;
            game.Local.Park(site);
            game.StopTurn(site.Pose);
        }

        static IEnumerator RoverDrives()
        {
            Settle();
            // Rocks and trunks leave the clearing while its tiles are laid again.
            for(int i=0;i<90;i++) yield return null;
            Require(Outside(game,rover) && rover.Serial==1 && !rover.Inside,$"it stands on the ground beside the ship at {rover.Root.position:F1}");
            rover.ShowCells(.1f);
            yield return null;
            Require(rover.Fitted==2 && rover.ChargeKWh==Vehicle.BatteryKWh && game.Trike.Fitted==2 && game.Cells.Ledger.All.Count==6,"it brings two cells of its own");
            Require(Mathf.Abs(rover.Kilograms-340)<.01f && rover.Spec.Wheels.Length==4,"340 kg on four wheels");
            // The pilot's own eyes, reach and key.
            var side=rover.Root.position+rover.Root.right*1.75f;
            game.GetComponent<CharacterController>().enabled=false;
            game.transform.position=side;
            game.eyes.transform.SetPositionAndRotation(side+rover.Root.up*1.5f,Quaternion.LookRotation(rover.Root.TransformPoint(0,.75f,0)-side-rover.Root.up*1.5f));
            Physics.SyncTransforms();
            typeof(Expedition).GetMethod("Focus",Hidden).Invoke(game,null);
            Require(game.Prompt=="F   Drive Drover",$"looking at it offers the seat, '{game.Prompt}'");
            typeof(Expedition).GetMethod("Interact",Hidden).Invoke(game,null);
            Require(rover.Riding && game.Mounted==rover && !game.Trike.Riding && game.Seat==Expedition.Station.Riding,"F takes the seat");
            yield return null;
            yield return null;
            game.enabled=false;
            Settle();
            flat=Quaternion.FromToRotation(Vector3.up,Quaternion.Inverse(game.Rotation)*Vector3.up);
            int home=OceanWorld.World;
            try
            {
                Field(Flat,40,-20,40,1);
                Drawn();
                foreach(var load in new[]{(0f,0f),(37f,37f)})
                    foreach(int world in new[]{0,1,2,3})
                    {
                        (OceanWorld.World,haul)=(world,load);
                        Manners(world);
                        Ditch();
                        Hills();
                        Abuse();
                    }
                OceanWorld.World=home;
                Note(Tipped && Rolled,$"a steep enough hill and hard enough knocks do turn it over");
                Bed();
                Quarter();
                foreach(var load in new[]{(0f,0f),(37f,37f)})
                    foreach(int world in new[]{0,1,2,3})
                    {
                        (OceanWorld.World,haul)=(world,load);
                        Upturned(world);
                    }
                (OceanWorld.World,haul)=(home,default);
                Ashore();
                Descent();
                Rates();
                Rough();
                foreach(var load in new[]{(0f,0f),(37f,37f)})
                    foreach(int world in new[]{0,1,2,3})
                    {
                        (OceanWorld.World,haul)=(world,load);
                        Aboard();
                    }
                Fetched();
            }
            finally
            {
                OceanWorld.World=home;
                haul=default;
                rover.Stow(0,0);
                rover.Stow(1,0);
            }
            game.enabled=true;
            yield return null;
            Require(bad==0,$"{bad} numbers out of bounds");
        }

        static void Manners(int world)
        {
            float g=Weigh(world);
            string name=OceanWorld.Name(world)+" "+Load;
            var pace=rover.Spec.Drive;
            float laden=Mathf.Clamp01((haul.fore+haul.aft)/rover.Spec.FullBed), goal=Mathf.Lerp(pace.Top,pace.TopLaden,laden);
            float ballast=128+haul.fore+haul.aft;
            Field(Flat,160,-60,180,2);
            Begin(Flat,0,0);
            float sum=0;
            for(int i=0;i<4;i++) sum+=Springs[i].Load;
            float front=Springs[0].Load+Springs[1].Load;
            // Below 1 m/s² the springs compress less and the tyres lose grip sooner.
            bool lightGravity=g<1;
            Note(Mathf.Abs(sum-(rover.Kilograms+ballast)*g)<.03f*sum && front/sum is >.38f and <.56f && Springs[0].Compression>.008f*Mathf.Min(1,g) && Springs[0].Compression<.05f && Springs[2].Compression<.09f,
                $"{name} g={g:F2} rests with loads {Springs[0].Load:F0} {Springs[1].Load:F0} {Springs[2].Load:F0} {Springs[3].Load:F0} N, travel {1000*Springs[0].Compression:F0} {1000*Springs[2].Compression:F0} mm, heave {1000*Springs.Heave:F0} pitch {57.3f*Springs.Pitch:F2}");
            float nose=0,tail=9999;
            float to6=Go(8,W,()=> { nose=Mathf.Max(nose,Springs[2].Load+Springs[3].Load); return rover.Speed>=6; });
            Go(3,W);
            float top=rover.Speed, at=Spot.z;
            float dive=0;
            float stop=Go(5,Halt,()=> { dive=Mathf.Max(dive,Springs[0].Load+Springs[1].Load); return rover.Speed==0; });
            Note(to6>1.4f && to6<Mathf.Lerp(2.4f,3.6f,laden) && Mathf.Abs(top-goal)<.1f && Spot.z-at<6.6f && nose>1.15f*(sum-front) && dive>1.15f*front,
                $"{name} 0 to 6 m/s in {to6:F2} s, top {top:F2}, stops in {Spot.z-at:F2} m {stop:F2} s, rear axle {sum-front:F0} to {nose:F0} N, front {front:F0} to {dive:F0} N");
            Go(2,S);
            float back=rover.Speed;
            Go(2,Halt);

            // Corners from walking pace to flat out, both ways.
            foreach(float speed in new[]{1f,2.5f,4,6,goal})
            {
                Begin(Flat,-40,20);
                Go(8,W,()=>rover.Speed>=speed-.02f);
                float light=0,roll=0,slide=0;
                Vector3 low=Vector3.one*99,high=-low;
                int n=0;
                bool over=false;
                for(int i=0;i<60*Mathf.Max(9,18/speed) && !over;i++)
                {
                    Go(1/60f,rover.Speed<speed?WD:new[]{Key.D});
                    if(i<90) continue;
                    n++;
                    light+=Springs[1].Load+Springs[3].Load;
                    roll=Mathf.Max(roll,Mathf.Abs(Lean));
                    slide=Mathf.Max(slide,((Vector3)typeof(Vehicle).GetField("skid",Hidden).GetValue(rover)).magnitude);
                    low=Vector3.Min(low,Spot); high=Vector3.Max(high,Spot);
                    over=rover.Loose;
                }
                Note(!over && slide<(lightGravity?3.8f:2.6f) && roll<9 && light/n>.08f*sum && light/n<.47f*sum && (speed>1 || high.x-low.x<4.6f),
                    $"{name} full lock at {speed:F1} m/s, circle {high.x-low.x:F1} m, inner wheels carry {light/n:F0} of {sum:F0} N, body roll {roll:F1} deg, slide {slide:F2} m/s, over {over}");
            }
            // Flick from lock to lock flat out, then stand on the brakes in a turn.
            Begin(Flat,0,20);
            Go(4,W);
            float worst=0;
            for(int i=0;i<6;i++) Go(.8f,i%2==0?WA:WD,()=> { worst=Mathf.Max(worst,Mathf.Abs(Lean)); return rover.Loose; });
            Go(2,new[]{Key.Space,Key.D},()=> { worst=Mathf.Max(worst,Mathf.Abs(Lean)); return rover.Loose; });
            Note(!rover.Loose && worst<9 && back is < -3.4f and > -3.7f,$"{name} slalom flat out rolls {worst:F1} deg, over {rover.Loose}, reverse {back:F2} m/s");
        }

        static float Trench(float x,float z)
        {
            // Across the road at 31 degrees, so that each wheel meets it alone.
            float d=Mathf.Abs((z-12-.6f*x)*.857f);
            return -.55f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.30f,.22f,d));
        }

        static void Ditch()
        {
            Field(Trench,24,-6,40,.06f);
            foreach(float pace in new[]{1.2f,3.5f,7})
            {
                Begin(Trench,0,3);
                int three=0,two=0;
                float worst=0,deepest=0;
                bool over=false;
                float t=Go(14,None,()=>
                {
                    Press(rover.Speed<pace?W:None);
                    int hung=Hanging();
                    if(hung==1) three++;
                    if(hung>1) two++;
                    worst=Mathf.Max(worst,Tilt);
                    for(int i=0;i<4;i++) deepest=Mathf.Max(deepest,Springs[i].Airborne);
                    over=rover.Loose;
                    return Spot.z>17 || over;
                });
                Note(!over && three>12 && worst<9 && Spot.z>17,
                    $"{OceanWorld.Name(OceanWorld.World)} {Load} diagonal ditch at {pace} m/s: {t:F1} s to {Spot.z:F1} m, {three} frames on three wheels, {two} on fewer, tilt {worst:F1} deg, daylight {1000*deepest:F0} mm, over {over}");
            }
            // Stop with one front wheel over the ditch and pull away again.
            Begin(Trench,0,3);
            Go(12,None,()=> { Press(rover.Speed<.8f?W:None); return Springs[1].Airborne>.05f || Springs[0].Airborne>.05f; });
            Go(4,Halt);
            var held=Spot;
            float load=0;
            for(int i=0;i<4;i++) load+=Springs[i].Load;
            Note(Springs[0].Load<=0 && Tilt<8 && rover.Speed==0,$"parked over the ditch at {held:F2} with loads {Springs[0].Load:F0} {Springs[1].Load:F0} {Springs[2].Load:F0} {Springs[3].Load:F0} N, tilt {Tilt:F1} deg");
            Go(3,W);
            Note(Spot.z>held.z+5,$"pulls out to {Spot:F2} at {rover.Speed:F1} m/s");
        }

        static void Hills()
        {
            foreach(float degrees in new[]{10f,20,30})
            {
                float rise=Mathf.Tan(degrees*Mathf.Deg2Rad);
                float Hill(float x,float z) => rise*Mathf.Max(0,z);
                // Leave room for the run-up and the wide turn in Rime gravity.
                Field(Hill,48,-10,50,.25f);
                Begin(Hill,0,12);
                var stood=rover.Root.position;
                Go(6,None);
                float crept=Vector3.Distance(stood,rover.Root.position);
                float low=0;
                Go(3,W,()=> { low=Mathf.Min(low,rover.Speed); return false; });
                float climb=rover.Speed;
                float rolled=Go(4,None,()=>rover.Speed==0);
                stood=rover.Root.position;
                Go(4,None);
                float after=Vector3.Distance(stood,rover.Root.position);
                Go(1.5f,S);
                float back=rover.Speed;
                rover.TogglePower();
                Go(3,Halt);
                stood=rover.Root.position;
                Go(4,None);
                Note(crept<.003f && low>-.02f && climb>(haul.fore>0?4.5f:5) && after<.003f && back<-2 && Vector3.Distance(stood,rover.Root.position)<.003f,
                    $"{OceanWorld.Name(OceanWorld.World)} {Load} {degrees} deg hill: creeps {1000*crept:F1} mm in 6 s, rolls back {low:F3} m/s when starting, climbs at {climb:F2} m/s, stops itself in {rolled:F1} s and holds within {1000*after:F1} mm, reverses at {back:F2}, unpowered holds within {1000*Vector3.Distance(stood,rover.Root.position):F1} mm");
                // Along the hill, then a hard turn up it.
                Begin(Hill,-9,20,90);
                Go(3,W,()=>rover.Speed>5);
                float down=Spot.z, lean=Lean;
                Go(1,W);
                Note(!rover.Loose && Mathf.Abs(Spot.z-down)<.3f,$"{degrees} deg across: slips {Spot.z-down:F2} m in 1 s, leans {lean:F1} deg");
                float peak=0;
                Go(2,WA,()=> { peak=Mathf.Max(peak,Tilt); return rover.Loose; });
                Note(degrees>20 || !rover.Loose,$"{OceanWorld.Name(OceanWorld.World)} {Load} {degrees} deg hard turn up: peak tilt {peak:F1}, loose {rover.Loose}, spot {Spot:F2}");
            }
        }

        static bool Tipped,Rolled;

        static void Abuse()
        {
            // Along a steep hill, with a stone step under the uphill wheels.
            bool tipped=false;
            foreach(float degrees in new[]{20f,30,40})
            {
                float rise=Mathf.Tan(degrees*Mathf.Deg2Rad);
                float Hill(float x,float z) => rise*Mathf.Max(0,z)+.45f*Mathf.SmoothStep(0,1,(z-19.8f)/.3f)*Mathf.SmoothStep(0,1,(x+2)/1.4f)*Mathf.SmoothStep(0,1,(4-x)/1.4f);
                Field(Hill,110,-40,50,.125f);
                Begin(Hill,-20,19.9f,90);
                float peak=0;
                Go(9,W,()=> { peak=Mathf.Max(peak,Tilt); return rover.Loose || Spot.x>8; });
                bool over=rover.Loose;
                Go(25,Halt,()=>!rover.Loose || rover.Resting);
                // Nothing holds it on the steeper two, so it may still be on its way down.
                Note(degrees>20 || !over,
                    $"{degrees} deg hill, stone under the uphill wheels: tilt {peak:F0} deg, over {over}, ends {Vector3.Angle(rover.Root.up,Up):F0} deg from upright at {Spot:F1}");
                tipped|=over;
            }
            Tipped|=tipped;
            // One side over a boulder. At full speed the jump can roll it,
            // but the face must never pin it upright. Cross under control too.
            foreach(float tall in new[]{.2f,.3f,.4f})
            {
                float Boulder(float x,float z) { float d=((x-.61f)*(x-.61f)+(z-30)*(z-30))/(.8f*.8f); return d<1?tall*(1-d*d):0; }
                Field(Boulder,30,-10,70,.08f);
                foreach(bool fast in new[]{false,true})
                {
                    Begin(Boulder,0,0);
                    float peak=0,air=0;
                    Go(fast?8:18,W,()=>
                    {
                        if(!fast) Press(rover.Speed<3?W:None);
                        peak=Mathf.Max(peak,Tilt);
                        air=Mathf.Max(air,Springs.Heave);
                        return rover.Loose || Spot.z>60;
                    });
                    bool passed=rover.Loose ? fast && tall>.2f && Spot.z>28 : Spot.z>45;
                    Note(passed,$"{(fast?"full speed":"3 m/s")} over a {100*tall:F0} cm boulder: z {Spot.z:F1}, tilt {peak:F0} deg, lifts {1000*air:F0} mm, over {rover.Loose}");
                }
            }
            // Sideways into a knee high bank.
            int rolled=0;
            float Bank(float x,float z) => .42f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(4,4.35f,x));
            // A tumble on Rime can carry the Drover past 55 m.
            Field(Bank,144,-10,40,.125f);
            foreach(float pace in new[]{2f,4,5,6,7,8})
            {
                Begin(Bank,0,10);
                Set(rover,"skid",field.transform.right*(pace+.5f));
                float peak=0;
                float t=Go(3,Halt,()=> { peak=Mathf.Max(peak,Tilt); return rover.Loose; });
                bool over=rover.Loose;
                float rest=Go(20,Halt,()=>!rover.Loose || rover.Resting);
                rolled+=over?1:0;
                Note((pace>(haul.fore>0?2:4) || !over) && (!rover.Loose || rover.Resting),$"{OceanWorld.Name(OceanWorld.World)} {Load} sideways at {pace:F0} m/s into a bank: tilt {peak:F0} deg, loose {over} after {t:F1} s, {rest:F1} s later {Vector3.Angle(rover.Root.up,Up):F0} deg from upright, loose {rover.Loose}, resting {rover.Resting}, spot {Spot:F2}");
            }
            Rolled|=rolled>1;
            Field(Flat,60,-10,60,.5f);
            foreach(float bank in new[]{92f,-92,178})
            {
                Begin(Flat,0,20);
                typeof(Vehicle).GetMethod("Overturn",Hidden).Invoke(rover,null);
                rover.Root.SetPositionAndRotation(field.transform.TransformPoint(0,1.9f,20),flat*Quaternion.Euler(4,0,bank));
                Physics.SyncTransforms();
                float rest=Go(20,Halt,()=>!rover.Loose || rover.Resting), lies=Vector3.Angle(rover.Root.up,Up);
                bool down=rover.Resting, left=rover.TryLeave(game.GetComponent<CharacterController>(),out _), lifted=rover.Heave();
                float back=0;
                for(;back<12 && rover.Loose;back+=1f/60) rover.Settle(1f/60);
                float clear=field.transform.InverseTransformPoint(rover.Exit).y;
                Note(down && lies>60 && left && Mathf.Abs(clear-.095f)<.02f && lifted && !rover.Loose && Vector3.Angle(rover.Root.up,Up)<12,
                    $"dropped at {bank:F0} deg it lies still at {lies:F0} deg after {rest:F1} s, the driver climbs out and heaves it back on its wheels in {back:F1} s");
                Seat(rover);
            }
            // Between trunks and boulders there is no room right beside it.
            Begin(Flat,0,20);
            typeof(Vehicle).GetMethod("Overturn",Hidden).Invoke(rover,null);
            rover.Root.SetPositionAndRotation(field.transform.TransformPoint(0,1.9f,20),flat*Quaternion.Euler(4,0,92));
            Physics.SyncTransforms();
            Go(20,Halt,()=>!rover.Loose || rover.Resting);
            var trunks=new List<GameObject>();
            for(int i=0;i<30;i++)
            {
                var trunk=GameObject.CreatePrimitive(PrimitiveType.Capsule);
                trunk.transform.SetPositionAndRotation(rover.Root.position+flat*(Quaternion.Euler(0,i<14?360f/14*i:22.5f*(i-14),0)*Vector3.forward*(i<14?.95f:1.5f)),flat);
                trunk.transform.localScale=new Vector3(.5f,3,.5f);
                trunks.Add(trunk);
            }
            Physics.SyncTransforms();
            bool out_=rover.TryLeave(game.GetComponent<CharacterController>(),out _);
            var gap=Quaternion.Inverse(flat)*(rover.Exit-rover.Root.position);
            float far=new Vector2(gap.x,gap.z).magnitude;
            Note(out_ && (far>1.7f || gap.y>.4f),$"between thirty trunks the driver still climbs out, {far:F1} m beside it and {gap.y:F1} m up, found {out_}");
            foreach(var trunk in trunks) UnityEngine.Object.DestroyImmediate(trunk);
            Seat(rover);
        }

        static void Seat(Vehicle vehicle)
        {
            if(vehicle.Riding) return;
            typeof(Vehicle).GetProperty("Riding").GetSetMethod(true).Invoke(vehicle,new object[]{true});
            vehicle.Solid=false;
        }

        static void Bed()
        {
            float last=0,fast=9;
            foreach(var (one,two) in new[]{(0f,0f),(37f,0f),(37f,37f)})
            {
                haul=(one,two);
                Field(Flat,160,-60,180,2);
                Begin(Flat,0,0);
                float sag=Springs[2].Compression, share=(Springs[2].Load+Springs[3].Load)/(Springs[0].Load+Springs[1].Load+Springs[2].Load+Springs[3].Load);
                float to5=Go(8,W,()=>rover.Speed>=5);
                Go(4,W);
                float top=rover.Speed,at=Spot.z;
                Go(5,Halt,()=>rover.Speed==0);
                Note(share>last && top is >6 && top<fast+.01f,$"{one+two:F0} kg on the bed: rear axle carries {100*share:F0} percent, rear sag {1000*sag:F0} mm, 5 m/s in {to5:F2} s, top {top:F2} m/s, stops in {Spot.z-at:F2} m, {60*Vehicle.BatteryKWh/Vehicle.LoadKW(rover.Spec,1,Mathf.Clamp01((one+two)/90),1,0):F0} min of full drive");
                (last,fast)=(share,top);
                // The worst case for a corner. Lowest gravity, a full bed, flat out.
                OceanWorld.World=3;
                Begin(Flat,-25,0);
                Go(6,W);
                float roll=0;
                Go(6,WD,()=> { roll=Mathf.Max(roll,Mathf.Abs(Lean)); return rover.Loose; });
                Note(!rover.Loose && roll<9,$"  and corners flat out on {OceanWorld.Name(3)} with {roll:F1} deg of roll");
                OceanWorld.World=0;
            }
            haul=default;
        }

        // From straight ahead to a quarter turn, the pedal held only to keep the pace.
        static void Quarter()
        {
            foreach(var (world,load) in new[]{(0,(0f,0f)),(3,(0f,0f)),(0,(37f,37f)),(3,(37f,37f))})
            {
                (OceanWorld.World,haul)=(world,load);
                foreach(float pace in new[]{4f,6,9})
                {
                    Field(Flat,260,-120,140,2);
                    Begin(Flat,0,0);
                    Go(8,W,()=>rover.Speed>=pace);
                    float was=rover.Speed,roll=0,slide=0,t=0;
                    var from=Spot;
                    var ahead=rover.Root.forward;
                    for(;t<9 && !rover.Loose && Vector3.Angle(ahead,rover.Root.forward)<90;t+=1/60f)
                    {
                        Go(1/60f,rover.Speed<was?WD:new[]{Key.D});
                        roll=Mathf.Max(roll,Mathf.Abs(Lean));
                        slide=Mathf.Max(slide,((Vector3)typeof(Vehicle).GetField("skid",Hidden).GetValue(rover)).magnitude);
                    }
                    Note(!rover.Loose && t<(haul.fore>0 || Weigh(world)<1?2.4f:2) && roll is >2 and <9,$"{OceanWorld.Name(world)} {Load} turns 90 deg at {was:F1} m/s in {t:F2} s, {Spot.x-from.x:F1} m across and {Spot.z-from.z:F1} m on, leans {roll:F1} deg, slides {slide:F2} m/s");
                }
            }
            haul=default;
        }

        // Rolled every way on rippled ground, level and steep. It may come back
        // by itself. If not, the driver gets out and one heave does it.
        static void Upturned(int world)
        {
            var motor=game.GetComponent<CharacterController>();
            var random=new System.Random(4+world);
            foreach(float degrees in new[]{0f,10,20,35})
            {
                float rise=Mathf.Tan(degrees*Mathf.Deg2Rad);
                // High enough that none of them reaches the sea.
                float Hill(float x,float z) => rise*(z+80)+.05f*Mathf.Sin(x*1.7f+z*2.1f);
                // Wide enough that none rolls off its side.
                Field(Hill,110,-150,30,.4f);
                int alone=0,heaved=0,trapped=0,stuck=0;
                float longest=0,moved=0;
                for(int k=0;k<30;k++)
                {
                    float x=random.Next(-8,8);
                    Begin(Hill,x,0,random.Next(360));
                    typeof(Vehicle).GetMethod("Overturn",Hidden).Invoke(rover,null);
                    rover.Root.SetPositionAndRotation(field.transform.TransformPoint(x,Hill(x,0)+1.7f,0),rover.Root.rotation*Quaternion.Euler(0,0,new[]{95f,-95,178,25}[k%4]));
                    Physics.SyncTransforms();
                    // A loaded Drover on Rime can still be rolling after 40 s on the 35 degree slope.
                    Go(45,Halt,()=>!rover.Loose || rover.Resting);
                    if(!rover.Loose) { alone++; continue; }
                    if(!rover.TryLeave(motor,out string why))
                    {
                        trapped++;
                        rover.ReleaseRider();
                    }
                    var lay=rover.Root.position;
                    float t=0;
                    if(rover.Heave()) for(;t<12 && rover.Loose;t+=1/60f) rover.Settle(1/60f);
                    if(rover.Loose) stuck++; else heaved++;
                    longest=Mathf.Max(longest,t);
                    moved=Mathf.Max(moved,Vector3.Distance(lay,rover.Root.position));
                    Seat(rover);
                }
                Note(stuck==0 && trapped==0,$"{OceanWorld.Name(world)} {Load} rolled over 30 times on {degrees:F0} deg ground: {alone} came back alone, {heaved} after one heave of at most {longest:F1} s that moved it up to {moved:F1} m, {trapped} drivers could not climb out, {stuck} stayed over");
            }
        }

        // The sea throws back what rolls into it.
        static void Ashore()
        {
            Field(Flat,10,-5,5,1);
            float sea=game.Local.Position.y+(game.Rotation*field.transform.position).y, rise=Mathf.Tan(15*Mathf.Deg2Rad);
            float Beach(float x,float z) => rise*z-sea;
            Field(Beach,60,-60,30,.4f);
            // The real ground would be nearer.
            var ground=new List<Collider>();
            foreach(var c in Object.FindObjectsByType<MeshCollider>()) if(c.name=="Ocean island" && c.enabled && c.gameObject!=field) { c.enabled=false; ground.Add(c); }
            foreach(float side in new[]{95f,-95,178})
            {
                Begin(Beach,0,3);
                typeof(Vehicle).GetMethod("Overturn",Hidden).Invoke(rover,null);
                rover.Root.SetPositionAndRotation(field.transform.TransformPoint(0,Beach(0,-7)+1.5f,-7),rover.Root.rotation*Quaternion.Euler(0,0,side));
                Physics.SyncTransforms();
                float t=Go(20,Halt,()=>!rover.Loose || rover.Resting);
                float dry=game.Local.Position.y+(game.Rotation*rover.Root.position).y;
                Note(!rover.Loose && dry is >0 and <2,$"rolled {side:F0} deg into the sea it stands ashore after {t:F1} s, {dry:F1} m above the water");
            }
            foreach(var c in ground) c.enabled=true;
        }

        // The front wheels cross from 45 to 50 degrees on different frames.
        // A vertical slope cutoff used to treat the first wheel as airborne,
        // then block the other and tip the stationary frame into the ground.
        static void Descent()
        {
            float Slope(float x,float z) => 22-z-.18f*Mathf.Max(0,z-.25f*x);
            Field(Slope,12,-6,12,.125f);
            foreach(int hz in new[]{30,53,90})
            {
                Begin(Slope,0,-2);
                float sunk=0;
                Go(6,W,()=>
                {
                    for(int i=0;i<rover.Spec.Wheels.Length;i++)
                    {
                        var w=rover.Spec.Wheels[i];
                        var at=field.transform.InverseTransformPoint(rover.Root.TransformPoint(w.X,Springs[i].lift,w.Z));
                        sunk=Mathf.Max(sunk,Slope(at.x,at.z)-at.y);
                    }
                    return rover.Loose || Spot.z>6;
                },1f/hz);
                Note(!rover.Loose && Spot.z>6 && sunk<.12f,$"{hz} Hz down the grade: z {Spot.z:F2}, deepest tread {sunk:F3} m, tipped {rover.Loose}");
            }
        }

        static void Rates()
        {
            float Road(float x,float z) => .05f*Mathf.Sin(z*1.1f+x*.6f)+.02f*Mathf.Sin(z*3.1f-x*2);
            Field(Road,40,-10,60,.1f);
            Vector3 first=default;
            foreach(int hz in new[]{144,90,60,30,20})
            {
                Begin(Road,-8,0);
                Go(3,W,dt:1f/hz);
                Go(2,WD,dt:1f/hz);
                Go(1.5f,W,dt:1f/hz);
                var end=Spot;
                if(hz==144) first=end;
                // The slope of the ship only changes the rounding here. That alone moved the end by up
                // to 0.34 m on 15 of 16 clearings, and by 0.57 m on one.
                Note(Vector3.Distance(end,first)<.4f,$"{hz} Hz ends at {end:F3}, {Vector3.Distance(end,first):F3} m from 144 Hz");
            }
        }

        // Least daylight under the frame, step bars and bull bar.
        static float Daylight()
        {
            float least=9;
            var body=rover.Frame.Body;
            void Under(float x,float y,float z)
            {
                var at=body.TransformPoint(x,y,z);
                int n=Physics.RaycastNonAlloc(at+Vector3.up*.25f,Vector3.down,below,2,1<<0,QueryTriggerInteraction.Ignore);
                for(int i=0;i<n;i++)
                    if(!below[i].transform.IsChildOf(rover.Root) && below[i].distance-.25f<least)
                        (least,scrape)=(below[i].distance-.25f,$"{below[i].collider.name} at {x:F2}, {z:F2} with the vehicle at {rover.Root.position:F2}");
            }
            for(int i=0;i<=12;i++) foreach(float x in new[]{-.24f,0,.24f}) Under(x,.276f,-.49f+i*.124f);
            foreach(float side in new[]{-.60f,.60f}) for(int i=0;i<=8;i++) Under(side,.281f,-.46f+i*.11f);
            foreach(float x in new[]{-.178f,.178f}) { Under(x,.288f,1.09f); Under(x,.374f,1.156f); }
            Under(0,.416f,1.25f);
            return least;
        }
        static readonly RaycastHit[] below=new RaycastHit[8];
        static string scrape;

        // The trike leaves past a parked Drover. Then the Drover goes up the
        // Dray's stern ramp into its berth and out again, from the real
        // ground and at the steepest that the ramp of the Dray reaches. No ship a
        // player can fly has a steeper one. At 35 degrees the light worlds let a
        // vehicle fly off the hinge, and how it lands is chance.
        static float Steepest => ShipPlan.Load(ShipType.Dray.Plan).ramp.slope+
            (float)typeof(DrayRamp).GetField("Give",Hidden|System.Reflection.BindingFlags.Static).GetValue(null);

        // Keep the real ground and the first landing of a new flight.
        static void FirstLanding()
        {
            var site=LandingSite.Current;
            Require(ReliefMap.Revision==2 && site.World==0 && site.Valid,
                $"first landing on Vesper land {ReliefMap.Revision} at {site.East}, {site.North}");
            game.enabled=false;
            var ramp=game.CargoRamp;
            Require(ramp.CanDeploy(game),"the stern ramp reaches the first clearing");
            ramp.Pose(1,ramp.SlopeDegrees);
            Physics.SyncTransforms();
            var trike=game.Trike;
            Require(trike.Docked && game.Drover.Docked,"both vehicles start in the hold");
            Require(trike.RestorePark(new(.85f,0,trike.Root.position.z),Quaternion.identity),"the trike lines up beside the Drover");
            RoundTrip(trike,.85f);
            trike.Return();
            RoundTrip(game.Drover,-.55f);

            void RoundTrip(Vehicle vehicle,float lane)
            {
                var root=vehicle.Root;
                var start=root.position;
                var name=vehicle.Spec.Callsign;
                Seat(vehicle);
                Physics.SyncTransforms();
                Require(vehicle.TogglePower(),$"{name} powers up");
                DriveTo(Key.S,ramp.Tip.z-5);
                Require(!vehicle.Inside && !vehicle.OnShip && !vehicle.Loose && root.position.z<=ramp.Tip.z-5,
                    $"{name} backs five metres past the ramp to {root.position:F2}, '{vehicle.Guide}'");
                DriveTo(Key.W,start.z-.5f);
                Require(vehicle.Inside && !vehicle.Loose && Vector3.Distance(root.position,start)<1.5f,
                    $"{name} drives back into the hold to {root.position:F2}, '{vehicle.Guide}'");
                vehicle.ReleaseRider();

                void DriveTo(Key pedal,float finish)
                {
                    int sign=pedal==Key.W?1:-1;
                    for(int i=0;i<14*60 && sign*(finish-root.position.z)>0;i++)
                    {
                        SteerRamp(root,start,lane,pedal);
                        vehicle.Tick(game.Hands,1f/60);
                    }
                    Press(Brake);
                    for(int i=0;i<60;i++) vehicle.Tick(game.Hands,1f/60);
                    Press();
                }
            }
        }

        static void SteerRamp(Transform root,Vector3 berth,float lane,Key pedal)
        {
            float target=Mathf.Lerp(lane,berth.x,Mathf.InverseLerp(-7.4f,berth.z,root.position.z));
            float off=root.position.x-target, slant=Vector3.SignedAngle(Vector3.forward,Vector3.ProjectOnPlane(root.forward,Vector3.up),Vector3.up);
            float want=Mathf.Clamp(-off*28,-18,18)*(pedal==Key.W?1:-1)-slant;
            Press(Mathf.Abs(want)<1.2f?new[]{pedal}:new[]{pedal,want*(pedal==Key.W?1:-1)>0?Key.D:Key.A});
        }

        static void Aboard()
        {
            if(field) Object.DestroyImmediate(field);
            var ramp=game.CargoRamp;
            Require(ramp.CanDeploy(game),"the stern ramp reaches the ground");
            Climb(ramp,ramp.SlopeDegrees);
            // Only the hold and the ramp matter here, so the real ground stands aside.
            var ground=new List<Collider>();
            foreach(var c in Object.FindObjectsByType<MeshCollider>()) if(c.name=="Ocean island" && c.enabled) { c.enabled=false; ground.Add(c); }
            ramp.Pose(1,Steepest);
            field=Lay("Ocean island",Flat,12,-14,1,.5f,new Vector3(0,ramp.Tip.y-.01f,ramp.Tip.z),Quaternion.identity);
            Climb(ramp,Steepest);
            Object.DestroyImmediate(field);
            foreach(var c in ground) c.enabled=true;
            game.Trike.Return();
            game.Trike.Solid=true;
            ramp.Pose(0,0);
        }

        static void Climb(SternGate ramp,float slope)
        {
            ramp.Pose(1,slope);
            Physics.SyncTransforms();
            Vector3 toe=ramp.Tip;
            // Follow DrayChecks.Vehicles across the sill, clear of the port jamb.
            const float lane=-.55f;
            var berth=game.Hull.Garage.Start(rover.Spec).position;
            rover.Return();
            Leave(toe.z);
            rover.Stow(0,haul.fore);
            rover.Stow(1,haul.aft);
            rover.RestoreCharge(Vehicle.BatteryKWh);
            bool parked=rover.Park(new Vector3(lane,toe.y,toe.z-4),0);
            Note(parked,$"{OceanWorld.Name(OceanWorld.World)} {Load} stern ramp down at {ramp.SlopeDegrees:F1} deg, rover waiting at {rover.Root.position:F2}");
            if(!rover.Powered) rover.TogglePower();
            float belly=9;
            string worst="";
            int stuck=0;
            void Steer(Key pedal)
            {
                SteerRamp(rover.Root,berth,lane,pedal);
                float gap=Daylight();
                if(gap<belly) (belly,worst)=(gap,scrape);
                if(rover.Guide.Contains("blocked")) stuck++;
            }
            float t=Go(14,None,()=> { Steer(Key.W); return rover.Root.position.z>berth.z-.05f; });
            Go(1,Halt);
            Note(rover.Inside && stuck==0 && belly>.10f,$"up the ramp in {t:F1} s to {rover.Root.position:F2}, blocked {stuck} frames, {1000*belly:F0} mm of daylight under the frame, least over {worst}, in its berth");
            belly=9;
            stuck=0;
            float finish=toe.z-4;
            t=Go(14,None,()=> { Steer(Key.S); return rover.Root.position.z<finish; });
            Go(1,Halt);
            Note(stuck==0 && rover.Root.position.z<finish && !rover.Inside && !rover.OnShip && belly>.10f,$"and down in {t:F1} s to {rover.Root.position:F2}, blocked {stuck} frames, {1000*belly:F0} mm of daylight");
        }

        // On nothing but the forward pedal, with the Drover standing in the hold.
        static void Leave(float toe)
        {
            var trike=game.Trike;
            trike.Return();
            Require(trike.RestorePark(new(.85f,0,trike.Root.position.z),Quaternion.Euler(0,180,0)),"the trike faces down the clear side of the hold");
            Seat(trike);
            rover.Solid=true;
            Physics.SyncTransforms();
            if(!trike.Powered) trike.TogglePower();
            int stuck=0;
            float t=0;
            for(;t<14 && trike.Root.position.z>toe-2;t+=1/60f)
            {
                Press(Key.W);
                trike.Tick(game.Hands,1/60f);
                if(!trike.Guide.Contains("blocked")) continue;
                if(stuck++>0) continue;
                var box=trike.Spec.Shape;
                foreach(var c in Physics.OverlapBox(trike.Root.position+trike.Root.up*box.Lift,box.Half*1.05f,trike.Root.rotation,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    if(!c.transform.IsChildOf(trike.Root)) Debug.Log($"BLOCKED by {c.name} of {c.transform.parent?.name}, {c.bounds}, at {trike.Root.position:F2}");
            }
            Press();
            Note(stuck==0 && trike.Root.position.z<=toe-2 && rover.Inside,$"the trike drives from the hold to the ground in {t:F1} s past the parked Drover, blocked {stuck} frames");
            trike.ReleaseRider();
            trike.Solid=false; // Out of the Drover's way.
            rover.Solid=!rover.Riding;
        }

        // Hands at the ramp switch bring home what cannot be driven.
        static void Fetched()
        {
            var ramp=game.CargoRamp;
            var button=game.Model.Rig.Plan.Door("Ramp").panels[2].position;
            if(rover.Riding) rover.ReleaseRider();
            typeof(Expedition).GetProperty("Seat").SetValue(game,Expedition.Station.Walking);
            Require(Outside(game,game.Trike) && Outside(game,rover),"both stand outside");
            typeof(Vehicle).GetMethod("Overturn",Hidden).Invoke(rover,null);
            rover.Root.SetPositionAndRotation(rover.Root.position+Up*2,rover.Root.rotation*Quaternion.Euler(0,0,178));
            for(int i=0;i<900 && !rover.Resting;i++) rover.Settle(1/60f);
            bool over=rover.Resting;
            string shut=Look(new(1.2f,.09f,-7.15f),button);
            ramp.Pose(1,ramp.SlopeDegrees);
            string one=Look(new(1.2f,.09f,-7.15f),button);
            Call(game,"Winch");
            string two=Look(new(1.2f,.09f,-7.15f),button);
            Call(game,"Winch");
            Physics.SyncTransforms();
            Note(over && !shut.Contains("Winch") && one.Contains("R   Winch Trike home") && two.Contains("R   Winch Drover home") &&
                game.Trike.Docked && rover.Docked && !game.Trike.Crowded && !rover.Crowded,$"the ramp switch winches the trike and an upturned Drover back to their berths: '{one}', '{two}'");
            ramp.Pose(0,0);
        }

        static void Rough()
        {
            float Moor(float x,float z) => .35f*Mathf.Sin(x*.31f+z*.23f)+.16f*Mathf.Sin(x*.9f-z*.7f)+.06f*Mathf.Sin(x*2.3f+z*1.9f)+.035f*Mathf.Sin(z*5.1f-x*4.3f);
            Field(Moor,80,-40,40,.12f);
            var random=new System.Random(11);
            Begin(Moor,0,0);
            float far=0,tilt=0,quick=0;
            int over=0,frames=0,light=0;
            long ticks=0,heap=0;
            var hands=new[]{W,W,WA,WD,Halt,S,W};
            for(int i=0;i<400;i++)
            {
                if(Mathf.Abs(Spot.x)>32 || Mathf.Abs(Spot.z)>32 || rover.Loose)
                {
                    if(rover.Loose) over++;
                    Begin(Moor,0,0,random.Next(360));
                }
                Press(hands[random.Next(hands.Length)]);
                for(int k=random.Next(20,90);k>0 && !rover.Loose;k--)
                {
                    long was=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                    rover.Tick(game.Hands,1f/60);
                    ticks+=Stopwatch.GetTimestamp()-start;
                    heap+=GC.GetAllocatedBytesForCurrentThread()-was;
                    frames++;
                    if(Hanging()>0) light++;
                    far=Mathf.Max(far,Mathf.Abs(Springs.Heave));
                    tilt=Mathf.Max(tilt,Tilt);
                    quick=Mathf.Max(quick,Mathf.Abs(rover.Speed));
                    if(!float.IsFinite(Spot.sqrMagnitude+Springs.Heave+Springs.Roll)) throw new InvalidOperationException("The rover left the world");
                }
            }
            Press();
            Note(over<10 && heap==0 && ticks*1e6/Stopwatch.Frequency/frames<600,$"rough ground: {frames} frames at up to {quick:F1} m/s, rolled over {over} times, a wheel in the air {100f*light/frames:F0} percent of the time, tilt {tilt:F0} deg, heave {1000*far:F0} mm, {ticks*1e6/Stopwatch.Frequency/frames:F0} us and {heap/frames} bytes a frame with the dash");
        }
    }
}
#endif

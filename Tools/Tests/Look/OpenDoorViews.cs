using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // Doors open where no sane pilot would: warp with a full hold, the stern at
    // 150 m/s, a step out of a ship in flight. Film strips, one name for each.
    public static partial class LookViews
    {
        static object Gone => Get(game,"Fall");
        static string Fallen => Get(Gone,"State").ToString();

        // From outside, with the clock stopped. Flakes last a single frame, so they
        // are drawn again for as long as the lens needs.
        static IEnumerator Film(string label,Vector3 eye,Vector3 target,float fov)
        {
            Helmet(true);
            var lens=game.eyes;
            Vector3 was=lens.transform.position;
            var look=lens.transform.rotation;
            float angle=lens.fieldOfView;
            var hud=game.GetComponent<Instruments>();
            game.enabled=false;
            hud.enabled=false;
            Time.timeScale=0;
            for(int i=0;i<36;i++)
            {
                lens.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                lens.fieldOfView=fov;
                var mist=Get(game,"mist");
                if(mist!=null) Call(mist,"Tick",0f);
                yield return Frames(1);
            }
            Save(label);
            lens.transform.SetPositionAndRotation(was,look);
            lens.fieldOfView=angle;
            Helmet(false);
            hud.enabled=true;
            game.enabled=true;
            Time.timeScale=1;
        }

        static void Ajar(bool hatch,bool stern)
        {
            typeof(Expedition).GetField("open",Instance).SetValue(game,hatch);
            typeof(Expedition).GetField("slide",Instance).SetValue(game,hatch?1f:0f);
            typeof(Expedition).GetField("spaceSteps",Instance).SetValue(game,hatch);
            if(hatch) { Set(game.steps,"Deployment",1f); typeof(BoardingSteps).GetMethod("Pose",Instance,null,Type.EmptyTypes,null).Invoke(game.steps,null); }
            if(game.CargoRamp==null) return;
            Set(game,"RampRequested",stern);
            game.CargoRamp.Pose(stern?1:0,0);
            Physics.SyncTransforms();
        }

        // The same hold for every strip: a case in each rack, two cells and a rolled trike loose.
        static void Load(bool loose)
        {
            var jobs=new Shipment[3];
            for(int i=0;i<3;i++)
            {
                jobs[i]=CourierManifest.Offer(0,1+i,FreightKind.Dispatch);
                (jobs[i].Id,jobs[i].Slot,jobs[i].Stage,jobs[i].LoadedOnce)=(Guid.NewGuid().ToString("N"),i,FreightStage.Secured,true);
            }
            Expect(game.Manifest.Restore(jobs,900),"a full hold");
            if(!loose) return;
            var ledger=Get(Get(game,"Cells"),"Ledger");
            foreach(var (slot,at) in new[]{(0,new Vector3(-1.1f,.12f,-13.2f)),(1,new Vector3(.9f,.12f,-15.2f))})
            {
                var cell=(FuelCell)Call(ledger,"At",CellPlace.Dock,0,slot);
                if(cell==null) continue;
                Call(ledger,"Take",cell.Id,cell.Revision,0);
                Call(ledger,"SetDown",cell.Id,cell.Revision,0,new FuelCell { Place=CellPlace.Deck, Position=at, Rotation=Quaternion.Euler(0,40*slot,0) });
            }
        }

        static IEnumerator WarpStrip()
        {
            InSpace(145000,.35f);
            Load(true);
            Helmet(false);
            Stand(new Vector3(1.05f,.05f,-15.6f),180,8);
            Call(game,"OpenToSpace",ShipAir.Room.Cargo);
            yield return Until("an open stern",()=>game.CargoRamp.Open,900);
            Stand(new Vector3(.2f,.05f,-12.4f),180,8);
            yield return Frames(30);
            yield return Still("doors-warp-0-before");
            yield return Film("doors-warp-0-outside",new Vector3(9,4.2f,-29),new Vector3(0,.8f,-15),46);
            Expect(game.Route.Select(1),"a world to go to");
            for(int turn=0;turn<12;turn++)
            {
                Set("Path",new Orbit(turn*Math.PI/6,0,0));
                game.Route.Observe(game.Path,Vector2.zero);
                if(game.Route.Clear && !game.Route.WaitRequired) break;
            }
            game.StopTurn(Quaternion.LookRotation(game.Route.Target));
            yield return Frames(2);
            game.Route.Observe(game.Path,game.Attitude);
            Expect(game.Route.Begin(game.Path,game.Rotation),"the warp begins with the stern open");
            Call(game,"WarnOpen");
            int frame=0;
            foreach(int at in new[]{4,14,26,40,60,90,130})
            {
                for(;frame<at;frame++) { Press(); yield return Frames(1); }
                yield return Still($"doors-warp-{at:000}");
                Log($"doors warp frame {at} {Phase} feet {game.transform.position} pull {Get(game.Feet,"Draught")} said {game.Message}");
                if(at is 14 or 26 or 60) yield return Film($"doors-warp-{at:000}-outside",new Vector3(9,4.2f,-29),new Vector3(0,.8f,-15),46);
            }
            Expect(Phase=="Clipped" && !game.Outside,"the line holds the pilot at the sill");
            yield return Film("doors-warp-held",new Vector3(1.4f,1.9f,-20.6f),new Vector3(0,1,-16.6f),52);
            yield return Beside("doors-warp-hold-after",new Vector3(.3f,1.75f,-16.9f),new Vector3(0,.9f,-11),70);
            Set("Path",game.Route.Drop(game.Path));
            Call(game,"EndTransfer");
            Call(Walk,"Release");
        }

        static void Cruise(float height,float speed,float nose=0)
        {
            var site=LandingSite.Current;
            double r=OceanWorld.Radius;
            Set(game,"InOrbit",false);
            OceanWorld.World=0;
            game.Atmosphere.Reset(101,100);
            game.Local.ManualEntry(site.East/r,site.North/r,site.Deck+height,new Vector3(0,0,speed));
            game.StopTurn(Quaternion.Euler(-nose,0,0));
            game.damage.Service();
            Set(game,"GearDown",false);
            Set(game,"EngineOn",true);
            Set(game,"EngineSpool",1f);
            Set(game,"ThrustCut",false);
            Set(game,"Holding",speed==0);
            game.SetLimiter(Expedition.LimiterAt(Mathf.Max(20,speed)));
            Set(game,"Cruising",speed>0);
            typeof(Expedition).GetField("cruiseSpeed",Instance).SetValue(game,speed);
            game.weather.Simulate(game,1e-4f);
        }

        static IEnumerator SpeedStrip()
        {
            Load(false);
            Cruise(260,150);
            Ajar(false,true);
            Helmet(false);
            Stand(new Vector3(.4f,.05f,-12.2f),180,4);
            yield return Frames(40);
            for(int i=0;i<4;i++)
            {
                Press(); yield return Frames(6);
                yield return Still("doors-speed-inside-"+i);
            }
            Log($"doors speed {game.PilotSpeed:F0} m/s ram {Get(game,"Ram")} ramp {game.CargoRamp.SlopeDegrees:F2} drag {game.Mass.DragScale:F2}");
            yield return Film("doors-speed-outside",new Vector3(11,3.4f,-30),new Vector3(0,.7f,-14),46);
            yield return Film("doors-speed-outside-low",new Vector3(-7,-2.2f,-26),new Vector3(0,.4f,-17),52);
            // Walk towards it upright. Boots do not hold.
            Stand(new Vector3(.2f,.05f,-15.6f),180,12);
            int n=0;
            for(int i=0;i<260 && Fallen=="Aboard";i++)
            {
                Press(Key.W); yield return Frames(1);
                if(i%9==0 && n<6) { yield return Still("doors-speed-walk-"+n); Log($"doors walk {n} {game.transform.position} pull {Get(game.Feet,"Draught")}"); n++; }
            }
            Expect(Fallen=="Falling","at 150 m/s the wind takes an upright pilot out of the stern");
            for(int i=0;i<5;i++) { Press(); yield return Frames(i==0?2:7); yield return Still("doors-speed-out-"+i); }
            Log($"doors out {game.transform.position} {Get(Gone,"Speed")}");
            yield return Until("a landing",()=>Fallen=="Aboard",1500);
            yield return Frames(3);
            yield return Still("doors-speed-returned");
            Expect(!game.Outside && game.Message.Contains("picked you up"),"the ship picks them up and it ends in the cabin, "+game.Message);
        }

        static IEnumerator StepStrip()
        {
            Load(false);
            Cruise(150,0);
            Ajar(false,true);
            Helmet(false);
            Stand(new Vector3(0,.05f,-21.5f),180,24);
            yield return Frames(40);
            yield return Still("doors-step-0-on-the-ramp");
            yield return Until("the edge",()=>Fallen=="Falling",240,Key.W);
            for(int i=0;i<8;i++)
            {
                yield return Still("doors-step-fall-"+i);
                if(i==1) yield return Film("doors-step-outside",game.transform.position+new Vector3(5,1.6f,-7),Vector3.Lerp(game.transform.position,new Vector3(0,0,-16),.35f),58);
                // Over the shoulder at the ship, then back to the ground.
                for(int k=0;k<9;k++) { Call(Gone,"Look",new Vector2(i is 2 or 3 ? 9 : i is 5 or 6 ? 9 : 0,i is 2 or 3 ? 4 : i==5 ? -5 : 0)); Press(); yield return Frames(1); }
            }
            Log($"doors fall {Get(Gone,"Height")} {Get(Gone,"Speed")}");
            yield return Until("the ground",()=>Fallen=="Aboard",900);
            yield return Frames(3);
            yield return Still("doors-step-returned");
            // Low enough to land on the feet.
            Cruise(7,0);
            Ajar(false,true);
            Stand(new Vector3(0,.05f,-23.4f),180,30);
            yield return Frames(10);
            yield return Until("the edge",()=>Fallen=="Falling",240,Key.W);
            yield return Until("the ground",()=>Fallen=="Afoot",240);
            for(int i=0;i<70;i++) { Press(Key.W); yield return Frames(1); }
            Face((float)typeof(Expedition).GetField("yaw",Instance).GetValue(game)+180,-18);
            Press(); yield return Frames(20);
            yield return Still("doors-step-under-the-ship");
            yield return Film("doors-step-under-outside",game.transform.position+new Vector3(4,1.5f,-5),game.transform.position+new Vector3(0,2.2f,3),62);
            Expect(Fallen=="Afoot" && game.Prompt.Length>0,"on foot below the ship with a way back, "+game.Prompt);
        }

        static IEnumerator SeaStrip()
        {
            Set(game,"InOrbit",false);
            OceanWorld.World=0;
            game.Atmosphere.Reset(101,100);
            game.Local.ManualEntry(0,2800/OceanWorld.Radius,2,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            Set(game,"EngineOn",false);
            yield return Frames(240);
            Expect(game.Afloat,"afloat");
            Ajar(true,true);
            Helmet(false);
            Stand(new Vector3(1.2f,.05f,-4.1f),90,16);
            yield return Frames(20);
            yield return Still("doors-sea-hatch");
            yield return Film("doors-sea-outside",new Vector3(15,3.4f,-13),new Vector3(3,-.4f,-8),52);
            Stand(new Vector3(0,.05f,-14.5f),180,10);
            yield return Frames(20);
            yield return Still("doors-sea-stern");
            yield return Film("doors-sea-ramp",new Vector3(7,2.4f,-29),new Vector3(0,0,-18),50);
            Stand(new Vector3(6,-1.4f,-4.1f),90,20);
            yield return Until("the water",()=>game.Feet.Swimming,400,Key.W);
            for(int i=0;i<150;i++) { Press(Key.W); yield return Frames(1); }
            for(int i=0;i<45;i++) { Call(Gone,"Look",new Vector2(4,0)); Press(); yield return Frames(1); }
            yield return Still("doors-sea-swimming");
            yield return Film("doors-sea-swimmer",game.transform.position+new Vector3(3.5f,2.6f,3),game.transform.position+new Vector3(0,1.2f,0),46);
        }

        // Reverse at the bottom without a pause, another E or an extra tap of W.
        static IEnumerator CrewReturn(bool hold)
        {
            if(!game.steps.Hoisted && !game.steps.Kestrel)
                throw new InvalidOperationException("Set HELIOPAUSE_SHIP to Swift, Kestrel, Sounder, Dray or Turnstone for doors-return");
            var door=game.Hull.Entry;
            Stand(new Vector3(door.Out*(door.Seal-.94f),.04f,door.Z),90*door.Out,19);
            game.Feet.Reset();
            yield return Frames(18);
            yield return Tap(Key.E);
            yield return Frames(76);
            Expect(game.HatchAperture>.99f,"crew hatch opened");
            if(game.steps.Laddered)
            {
                yield return Until("top rung",()=>game.Feet.OnDoorLadder,65,Key.W);
                yield return Until("foot of the ladder",()=>!game.Feet.OnDoorLadder,170,hold ? Key.W : Key.S);
                Expect(game.Outside && game.Feet.Grounded,"stood below the ladder");
                if(hold)
                {
                    yield return Frames(15);
                    Expect(!game.Feet.OnDoorLadder,"holding W never reverses the climb");
                    Press();
                    yield return Frames(2);
                }
                Press(Key.W);
                yield return Frames(1);
                Expect(game.Feet.OnDoorLadder,"the first new W takes the ladder");
            }
            else if(game.steps.Hoisted)
            {
                yield return Until("foot of the folding stair",()=>game.transform.position.x*door.Out>Mathf.Abs(game.steps.RampTip.x)+.21f,100,Key.W);
                Face(-90*door.Out,16);
                Press(Key.W);
            }
            else
            {
                yield return Until("bottom of the stair",()=>game.transform.position.x>6.6f,120,Key.W,Key.LeftShift);
                Face(-90,16);
                Press(Key.W,Key.LeftShift);
            }
            float clear=1;
            for(int i=0;i<130 && game.transform.position.x*door.Out>=door.Seal+.4f;i++)
            {
                yield return Frames(1);
                clear=Mathf.Min(clear,game.HatchAperture);
            }
            Expect(clear>.98f,"the door stays clear while the pilot turns on the steps");
            Expect(game.transform.position.x*door.Out<door.Seal+.4f && game.HatchAperture>.98f,"crew hatch clear on return");
            yield return Until("inside the cabin",()=>game.transform.position.x*door.Out<door.Inside-.15f,60,Key.W);
            Press();
            yield return Frames(60);
            Expect(!game.Outside && !game.SideHatchOpen,"crew hatch closed behind the pilot");
            Save(hold?"doors-return-held":"doors-return");
        }

        // A missed foothold calls for the line even on an unburied hull.
        static IEnumerator StrandedStair()
        {
            var door=game.Hull.Entry;
            Stand(game.steps.RampTip+new Vector3(door.Out,.1f,0),-90*door.Out,-10);
            game.Feet.Reset();
            yield return Frames(40);
            Set(game.steps,"Fallback",true);
            yield return Frames(1);
            Expect(game.Outside && game.Prompt.Contains("Climb aboard"),"the line is within reach");
            var start=game.transform.position;
            yield return Tap(Key.E);
            Expect(game.ChangingSeat && (game.transform.position-start).magnitude<.1f,"E takes the line without snapping to the cabin");
            yield return Until("through the hatch",()=>!game.ChangingSeat,180);
            Expect(!game.Outside && !game.Lost && game.Recovery==0,"the line reaches the deck without a rescue");
        }

        static IEnumerator Doorways()
        {
            deadline+=1800;
            game.GetComponent<Instruments>().enabled=true;
            if(Wanted("doors-return"))
            {
                yield return CrewReturn(false);
                if(game.steps.Laddered) yield return CrewReturn(true);
                else if(game.steps.Hoisted) yield return StrandedStair();
            }
            if(Wanted("doors-warp")) yield return WarpStrip();
            if(Wanted("doors-speed")) yield return SpeedStrip();
            if(Wanted("doors-step")) yield return StepStrip();
            if(Wanted("doors-sea")) yield return SeaStrip();
        }
    }
}

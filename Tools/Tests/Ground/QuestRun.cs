#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class HomeViews
    {
        static Vector2? motion;
        static void Complete(Quest q) => Note($"completed {q}");

        // home-quest, Swift, 987735. Run once per checkpoint. Continue only from
        // a verified leg: TryLeg also preserves failed attempts for inspection.
        static IEnumerator QuestRun()
        {
            var old=face;
            var yaw=typeof(Expedition).GetField("yaw",Deep);
            var pitch=typeof(Expedition).GetField("pitch",Deep);
            face=(a,b)=>{
                var delta=new Vector2(Mathf.DeltaAngle((float)yaw.GetValue(game),a),(float)pitch.GetValue(game)-b);
                motion=delta/game.Settings.look;
            };
            yield return StartAtTitle();
            yield return PlayFor(3);
            State("awake");
            if(game.QuestDone(Quest.SeatOrCanister))
            {
                Note($"end of canister route, next quest {game.QuestPin}");
                face=old;
                yield break;
            }
            if(game.QuestDone(Quest.Furnace))
            {
                if(game.QuestDone(Quest.Steel))
                    yield return TryLeg("canister",FirstCan());
                else if(game.QuestDone(Quest.Graphite))
                    yield return TryLeg("workshop",Workshop());
                else if(game.Outside && game.QuestPin==Quest.Graphite)
                    yield return TryLeg("graphite",BringGraphite());
                else yield return TryLeg("outbound",Outbound());
                face=old;
                yield break;
            }
            yield return ReadPlan(Quest.Iron);
            yield return LeaveShip1();
            Require(game.Outside,"through the hatch");
            for(int i=0;i<4;i++)
            {
                face(i*45,10);
                yield return PlayFor(2);
            }
            yield return TryLeg("rust",Rust());
            face=old;
        }

        static IEnumerator ReadPlan(Quest quest)
        {
            yield return Tap(Key.F5);
            Require(game.QuestsOpen,"quests open");
            int moves=(int)quest-(int)game.QuestPin;
            for(int i=0;i<moves;i++) yield return Tap(Key.DownArrow);
            yield return PlayFor(6);
            Snap("plan-"+quest);
            if(moves>0)
            {
                yield return Tap(Key.Enter);
                yield return Tap(Key.Enter);
            }
            if(game.QuestsOpen) yield return Tap(Key.F5);
            Require(game.QuestPin==quest && !game.QuestsOpen,"following "+quest);
            Note($"quest {quest} {game.QuestText((int)quest).Current}");
        }

        static IEnumerator BringGraphite()
        {
            Require(game.Outside,"restored outside by the site");
            int index=0;
            foreach(int angle in new[]{55,125,90,160,15,205,315,260})
            {
                yield return Down(Key.Backquote);
                Pointer(false,90*Vector2.right);
                yield return frames(1);
                Pointer(false);
                press(Array.Empty<Key>());
                yield return frames(4);
                Require(game.Pack.ScannerEquipped,"Scan");
                face(angle,40);
                yield return frames(10);
                InputSystem.QueueStateEvent(Mouse.current,new MouseState().WithButton(MouseButton.Right));
                InputSystem.Update();
                yield return PlayFor(3);
                var scan=game.Pack.Scanner;
                Note($"sample {scan.Name} {scan.Distance:F1} m {scan.Detail}");
                bool found=scan.Name=="Graphite schist";
                Snap("sample-"+index++);
                Pointer(false);
                yield return PlayFor(.5f);
                if(!found) continue;
                yield return JourneyDig();
                yield return Push();
                yield return PlayFor(9,()=>Lumps(Matter.Graphite)>=3);
                Pointer(false);
                yield return frames(10);
                if(Lumps(Matter.Graphite)>0) break;
            }
            Require(game.QuestDone(Quest.Graphite),"collected graphite");
            yield return HandsFree();
            yield return ReadPlan(Quest.Power);
            yield return Helm1();
            if(!game.EngineOn) yield return Tap(Key.I);
            yield return PlayFor(10,()=>game.EngineSpool>=1);
            yield return FlyMarked(1,true);
            yield return Tap(Key.F);
            yield return PlayFor(3);
            yield return LeaveShip1();
            Require(game.Outside,"home again");
            yield return Workshop();
        }

        static IEnumerator FirstCan()
        {
            yield return ReadPlan(Quest.SeatOrCanister);
            yield return Aim(World(Home1,Hearth.Position+Vector3.up*.7f));
            yield return Wait("two more steel",()=>Bars(Substance.Steel)>=2,70);
            yield return Empty();
            yield return Leave();
            var toward=Door(0)-Yard1;
            toward.y=0;
            var side=Vector3.Cross(Vector3.up,toward.normalized);
            var via=Door(0)-toward.normalized*13+side*7;
            yield return Go("around the iron",()=>via,.7f,true,12,true);
            yield return VisitPrinter();
            Require(game.QuestDone(Quest.SeatOrCanister),"collected oil canister");
            yield return ReadPlan(Quest.Lamp);
        }

        static IEnumerator Workshop()
        {
            if(!game.Outside) yield return LeaveShip1();
            yield return HandsFree();
            yield return Aim(Door(0,1));
            yield return PlayFor(2);
            Snap("homeward");
            // Circle to the right of the iron pit in front of the door.
            var toward=Door(0)-game.transform.position;
            toward.y=0;
            var side=Vector3.Cross(Vector3.up,toward.normalized);
            var via=Door(0)-toward.normalized*13+side*7;
            yield return Go("past the pit",()=>via,.7f,true,15,true);
            Require(game.Outside,"still on foot");
            yield return ReadPlan(Quest.Power);
            yield return FitPost();
            yield return Go("back around pit",()=>via,.8f,true,18,true);
            yield return Go("door from right",()=>Door(1)+side*3,.8f,false,12,true);
            Require(game.Outside,"by the door");
            yield return ReadPlan(Quest.Steel);
            yield return Stoke();
            yield return Wait("steel",()=>Bars(Substance.Steel)>0,120);
            yield return Empty();
            State("first steel");
        }

        static IEnumerator Outbound()
        {
            if(game.Seat!=Expedition.Station.Helm) yield return Helm1();
            if(!game.EngineOn) yield return Tap(Key.I);
            yield return PlayFor(10,()=>game.EngineSpool>=1);
            if(!game.avionics.OreMode) yield return Tap(Key.N);
            yield return FlyMarked(3);
            yield return Tap(Key.F);
            yield return PlayFor(3);
            yield return LeaveShip1();
            Require(game.Outside,"beside the mark");
            var hud=game.GetComponent<Instruments>();
            Vector3 Rock()
            {
                if(!hud.SurfacePin(out var mark)) throw new InvalidOperationException("lost mark");
                return mark;
            }
            // The visor hides the caption within five metres.
            if(Flat(Rock(),game.transform.position)>5)
                yield return Go("marked outcrop",Rock,5,true,40);
            yield return PlayFor(2);
            Snap("outcrop");
        }

        static IEnumerator FlyMarked(int row,bool home=false)
        {
            yield return Tap(Key.M);
            yield return PlayFor(4);
            Require(game.Map.Open,"surface map");
            Snap("select");
            IEnumerator Hit(Vector2 point)
            {
                var state=new MouseState{position=point};
                InputSystem.QueueStateEvent(Mouse.current,state);
                InputSystem.Update();
                yield return frames(5);
                InputSystem.QueueStateEvent(Mouse.current,state.WithButton(MouseButton.Left));
                InputSystem.Update();
                yield return frames(1);
                InputSystem.QueueStateEvent(Mouse.current,state);
                InputSystem.Update();
                yield return frames(4);
            }
            yield return Hit(new Vector2(602,760));
            yield return PlayFor(3);
            Snap("places");
            yield return Hit(game.Map.RowPixels(row).center);
            yield return PlayFor(2);
            Snap("choice");
            Note($"selected {game.Map.FollowedName(0)}");
            if(game.Map.FollowedName(0)=="")
            {
                yield return Hit(game.Map.RowPixels(row).center);
                yield return PlayFor(1);
                if(game.Map.FollowedName(0)=="") yield return Hit(new Vector2(1086,560));
                Snap("follow");
            }
            yield return PlayFor(2);
            yield return Tap(Key.M);
            yield return PlayFor(1);
            var hud=game.GetComponent<Instruments>();
            Vector3 Mark()
            {
                if(!hud.SurfacePin(out var mark)) throw new InvalidOperationException("no guidance mark");
                return Vector3.ProjectOnPlane(mark,Quaternion.Inverse(game.Rotation)*Vector3.up);
            }
            Note($"guidance {game.Map.FollowedName(0)}, power {game.Power.Live}, map {game.Map.Open}");
            Note($"following {game.Map.FollowedName(0)} {Mark().magnitude:F0} m");
            Require(game.Map.FollowedName(0)==(home?"Home":"Unknown ore"),"chose destination");
            yield return PlayFor(40,()=>game.Hovering && game.Local.Clearance>420,Key.Space);
            Require(game.Hovering && game.Local.Clearance>10,"lifted");
            yield return PlayFor(12,()=>game.PilotVelocity.magnitude<2,Key.X);
            bool pulse=home;
            for(int i=0;i<60 && Mark().magnitude>18;i++)
            {
                var pin=Mark();
                float d=pin.magnitude;
                Note($"mark {game.Map.FollowedName(0)} {d:F0} m, clearance {game.Local.Clearance:F0} m");
                if(!pulse && d<1150)
                {
                    yield return Tap(Key.Tab);
                    yield return PlayFor(4);
                    Snap("second-pulse");
                    pulse=true;
                    continue;
                }
                var keys=new System.Collections.Generic.List<Key>();
                if(Mathf.Abs(pin.x)>.3f*d) keys.Add(pin.x>0?Key.D:Key.A);
                if(Mathf.Abs(pin.z)>.3f*d) keys.Add(pin.z>0?Key.W:Key.S);
                if(game.Local.Clearance<170 && d>150)
                {
                    yield return PlayFor(20,()=>game.Local.Clearance>320,Key.Space);
                    yield return PlayFor(12,()=>game.PilotVelocity.magnitude<2,Key.X);
                    continue;
                }
                yield return PlayFor(Mathf.Min(5,Mathf.Sqrt((d-12)/25)),()=>Mark().magnitude<18 || game.Local.Clearance<65 || game.PilotVelocity.magnitude>110,keys.ToArray());
                yield return PlayFor(15,()=>game.PilotVelocity.magnitude<2,Key.X);
            }
            Require(pulse && Mark().magnitude<30,"near the mark");
            yield return TouchDown();
            Require(!game.Hovering && !game.Lost,"landed at the mark");
        }

        static IEnumerator Rust()
        {
            yield return Down(Key.Backquote);
            Pointer(false,90*Vector2.right);
            yield return frames(1);
            Pointer(false);
            press(Array.Empty<Key>());
            yield return frames(4);
            Require(game.Pack.ScannerEquipped,"Scan");
            int i=0;
            foreach(int angle in new[]{135,120,150,105})
            {
                face(angle,22);
                yield return frames(8);
                InputSystem.QueueStateEvent(Mouse.current,new MouseState().WithButton(MouseButton.Right));
                InputSystem.Update();
                yield return PlayFor(3);
                var scan=game.Pack.Scanner;
                Note($"scan {angle} {scan.Aiming} {scan.Name} {scan.Detail} {scan.Notice}");
                if(i<2 || scan.Name!=null) Snap("rust-"+i);
                i++;
                bool iron=scan.Name=="Banded iron";
                Pointer(false);
                yield return frames(15);
                if(!iron) continue;
                yield return PlayFor(.48f,null,Key.W);
                face(angle,39);
                yield return frames(8);
                yield return JourneyDig();
                yield return Push();
                yield return PlayFor(12,()=>Lumps(Matter.Iron)>=6);
                Pointer(false);
                if(Lumps(Matter.Iron)>0) break;
            }
            Require(game.QuestDone(Quest.Iron),"iron collected");
            yield return HandsFree();
            yield return ReadPlan(Quest.Room);
            face(75,5);
            yield return frames(8);
            yield return PlayFor(2,null,Key.W);
            yield return FirstShelter();
            yield return Leave();
            yield return ReadPlan(Quest.Graphite);
            yield return Helm1();
            if(!game.EngineOn) yield return Tap(Key.I);
            yield return PlayFor(10,()=>game.EngineSpool>=1);
            if(!game.avionics.OreMode) yield return Tap(Key.N);
            yield return Tap(Key.Tab);
            yield return PlayFor(8);
            Snap("pulse");
            State("pulse");
            yield return Tap(Key.M);
            yield return PlayFor(4);
            Snap("marks");
            yield return Tap(Key.M);
        }
    }
}
#endif

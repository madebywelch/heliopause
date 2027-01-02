using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        IEnumerator WalksPart()
        {
            yield return FormParty();
            if(game.Hull==ShipType.Swift)
            {
                if(game.Seat!=Expedition.Station.Walking) Take(Expedition.Station.Walking);
                yield return Wait("standing on deck to suit up",()=>Inventory.OnFoot(game) && game.Feet.Grounded);
                yield return Wait("cabin suit in Swift's hold",()=>game.Stores.Holds(Inventory.Tool.CabinSuit)>0);
                int suit=Array.FindIndex(game.Stores.Slots,s=>s.Item==Inventory.Tool.CabinSuit);
                Verify(game.ChangeInto(game.Stores,suit,true) && game.Outfit==Outfit.Cabin,"put on the cabin suit");
                yield return Sync("walk-suits");
            }
            yield return JoinFreighter("boarding");
            yield return Depart();
            yield return Outside();
            yield return Sync("complete");
            if(IsHost && game.Hull.Air.Entry==ShipAir.Room.Cabin)
            {
                yield return Wait("captain alone aboard",()=>crew.Pilots.Length==1);
                LastAir();
                yield return new WaitForSeconds(3);
                Verify(game.OnSuit && game.SuitSeconds<LowCharge && game.HatchRequested && game.HatchAperture==1,
                    $"captain alone keeps the hatch open with {game.SuitSeconds:F1} s left");
            }
            if(!IsHost) Debug.Log($"CREW LINK {Role} quitting {crew.DepartureLink(Other)}");
        }

        IEnumerator Depart()
        {
            // Swift spawns in the lock. Wait on the helm side of the inner
            // door while the open lock loses its air on the jump to orbit.
            bool swift=OwnerHull==ShipType.Swift;
            var station=swift ? OwnerHull.Deck.HelmExit : Freighter ? Forward(OwnerHull) : OwnerHull.Deck.Spawn;
            if(Helper)
            {
                Place(AtHatch(game.ObservedHull,1.4f));
                LookAt(game.steps.HatchBounds.center);
                yield return Wait("guest can vent the cabin",()=>game.OpenHatchOffered);
                yield return Tap(Key.E);
                Place(swift ? station : Forward(game.ObservedHull));
            }
            else
            {
                if(game.Seat!=Expedition.Station.Helm)
                    typeof(Expedition).GetMethod("SetStation",BindingFlags.Instance|BindingFlags.NonPublic)
                        .Invoke(game,new object[]{Expedition.Station.Helm});
                if(!game.EngineOn) yield return Tap(Key.I);
                yield return Wait("drive available for warp",()=>game.DriveReady);
            }
            // An open hatch can still admit breathable air on the ground.
            yield return Wait("side door open with passenger inside",()=>game.HatchAperture>.96f);
            if(Helper && !Freighter) Place(station);
            yield return Sync("vented");
            if(!Helper)
            {
                // Place only the departure orbit. Both jumps and the dropout
                // below run through normal controls, route and crew updates.
                int world=OceanWorld.World, destination=BinarySystem.Next(world);
                var radial=Unity.Mathematics.math.normalize(BinarySystem.Separation(world,destination,BinarySystem.Time));
                var orbit=new Orbit(Math.Atan2(radial.z,radial.y)+.2,Math.Asin(radial.x),world);
                typeof(Expedition).GetProperty(nameof(game.Path)).SetValue(game,orbit);
                typeof(Expedition).GetProperty(nameof(game.InOrbit)).SetValue(game,true);
                yield return ClickWorld(destination);
                if(game.GearDown) yield return Tap(Key.L);
                yield return Wait("orbital gear stowed",()=>!game.GearDown && Find(Owner).Frame.Orbit);
                yield return Wait("captain sees the passenger clear of the hatch",()=>{
                    var passenger=Find(Handler);
                    return passenger.Aboard==Owner && passenger.Frame.Rail==0 &&
                        Vector3.Distance(passenger.Frame.Feet,station)<1 && !game.CrewOutside;
                });
                Debug.Log($"CREW LINK J press outside={game.CrewOutside} "+string.Join("; ",Array.ConvertAll(crew.Pilots,
                    p=>$"{p.Peer} aboard={p.Aboard} seated={p.Frame.Seated} outside={p.Frame.Outside} floating={p.Frame.Floating} rail={p.Frame.Rail} feet={p.Frame.Feet}")));
                yield return Tap(Key.J);
                Verify(game.Route.Assisting && game.SideHatchOpen &&
                    game.HoldCaution=="DOOR OPEN / WARP TAKES LOOSE CARGO",
                    "J turns to the course with the open hatch warning on the panel, "+game.HoldCaution);
                yield return Tap(Key.J);
                Verify(!game.Route.Assisting && !game.Route.Active,"J again cancels the turn");
            }
            // Swift's side door vents the lock while the helm stays sealed.
            yield return Wait("crew breathing in orbit",()=>game.InOrbit && game.SideHatchOpen &&
                game.OnSuit==((Helper && !swift) || game.ObservedHull.Air.Entry==ShipAir.Room.Cabin) && !game.Choking);
            if(swift && Helper)
                yield return Wait("lock vented before stepping out",()=>game.Atmosphere.Pressure(OwnerHull.Air.Entry)<5);
            yield return Sync("refused");
        }

        // The passenger steps out in orbit. The captain sees them on their line,
        // cannot fly or shut the door on them, and gets the ship back afterwards.
        IEnumerator Outside()
        {
            if(Helper)
            {
                yield return Wait("passenger is in orbit too",()=>game.InOrbit && game.SideHatchOpen);
                Place(PastSill(game.ObservedHull));
                yield return Wait("line clips on before the edge",()=>game.Walk.Holds(Lifeline.Rail.Hatch) && game.Outside);
                game.Walk.Begin(Off(game.ObservedHull,2,.2f,.3f));
                yield return Wait("passenger drifts out",()=>game.Walk.Floating && game.Walk.Line.Way>7);
            }
            else
            {
                yield return Wait("captain sees the passenger adrift on a line",()=>{
                    var body=Find(Handler).Frame;
                    return body.Floating && body.Outside && body.Rail==(int)Lifeline.Rail.Hatch && body.Line>6 && GameObject.Find("Lifeline");
                });
                // Every way to leave somebody behind, with the keys a pilot has.
                var pace=game.Path.LocalVelocity;
                var course=game.Rotation;
                foreach(var keys in new[]{new[]{Key.W},new[]{Key.W,Key.LeftShift},new[]{Key.Space},new[]{Key.X},new[]{Key.LeftArrow},
                    new[]{Key.Z},new[]{Key.H},new[]{Key.J},new[]{Key.T},new[]{Key.R}})
                {
                    typeof(Expedition).GetField("notice",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(game,"");
                    KeyState(keys);
                    yield return null;
                    for(float t=0;t<.25f;t+=Time.deltaTime) yield return null;
                    string told=game.CrewFlightCue;
                    bool still=!game.Boosting && !game.Cruising && !game.Holding && !game.Leveling && game.Warp==1 &&
                        !game.Route.Active && !game.Route.Assisting && game.FlightInput==Vector3.zero;
                    KeyState();
                    yield return null;
                    Verify(still && told==Expedition.DrivesLocked && game.Message!=Expedition.DrivesLocked,$"{string.Join("+",keys)} moves nothing with a passenger outside and says so, {told}");
                }
                Verify(game.CrewOutside && Quaternion.Angle(course,game.Rotation)<1 && (game.Path.LocalVelocity-pace).magnitude<20 &&
                    !game.SealDoors() && game.SideHatchOpen,"the ship only coasts and the hatch stays open for a passenger outside");
            }
            yield return Sync("overside");
            if(Helper)
            {
                KeyState(Key.F);
                yield return Wait("passenger hauls back through the hatch",()=>!game.Walk.Floating && !game.Outside,40);
                KeyState();
                Verify(game.Recovery==0 && game.Feet.Grounded | game.Feet.Falling<1,"home on foot without a rescue");
                Place(Forward(game.ObservedHull));
            }
            yield return Wait("both see the passenger inside again",()=>!Find(Handler).Frame.Floating && !Find(Handler).Frame.Outside && Find(Handler).Frame.Rail==0);
            // Nobody asked for it to close, so it stands open for both until the captain shuts it.
            yield return new WaitForSeconds(3);
            Verify(game.HatchRequested,"the hatch stays open behind the passenger");
            yield return Sync("still-open");
            if(!Helper) typeof(Expedition).GetMethod("RequestHatch",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(game,new object[]{false});
            yield return Wait("hatch shut by hand",()=>!game.SideHatchOpen);
            yield return Sync("inside-again");
            yield return BothOutside();
        }

        // Ten seconds below the recall threshold, with forty seconds to seal and refill.
        double LowCharge => Spacewalk.Recall(game.Outfit)-10d;

        void LastAir()
        {
            game.Pack.Draw(game.Pack.Reserve);
            typeof(Expedition).GetField("suitSeconds",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(game,LowCharge);
        }

        static int Lines()
        {
            int n=0;
            foreach(var t in FindObjectsByType<Transform>()) if(t.name=="Lifeline") n++;
            return n;
        }

        // Out of the hatch on a line, with a push.
        IEnumerator StepOut(Vector3 push,Lifeline.Rail rail=Lifeline.Rail.Hatch)
        {
            Place(rail==Lifeline.Rail.Stern?new Vector3(0,.06f,game.ObservedHull.Aft.Doorway.z-.25f):PastSill(game.ObservedHull));
            yield return Wait("own line clips on",()=>game.Walk.Holds(rail) && game.Outside);
            game.Walk.Begin(push);
        }

        // Two lines from one rail, an impatient passenger, and a captain who
        // reads the map and names a place out there with keys held down.
        IEnumerator BothOutside()
        {
            yield return Wait("the cabin is full again",()=>game.Atmosphere.Pressure(game.ObservedHull.Air.Entry)>95 && !game.OnSuit,60);
            yield return Sync("refilled");
            if(Helper)
            {
                Place(AtHatch(game.ObservedHull,1.4f));
                LookAt(game.steps.HatchBounds.center);
                yield return Wait("passenger may open the hatch in orbit",()=>game.OpenHatchOffered);
                yield return Tap(Key.E);
                yield return Wait("passenger is told that the air is going out",()=>game.PointingAtDoor && game.Bleeding,5);
                yield return Tap(Key.E);
                yield return Wait("the hatch is open",()=>game.HatchAperture>.99f,30);
                Verify(!game.Outside && !game.Walk.Floating && game.transform.position.x*game.ObservedHull.Entry.Out<2.2f,
                    $"pressing twice throws no passenger out, feet {game.transform.position:F2}");
            }
            else
            {
                yield return Wait("the hatch moves",()=>game.HatchRequested,30);
                float left=game.Atmosphere.Pressure(game.ObservedHull.Air.Entry);
                Verify(left<5,$"the captain's hatch waits for the valve whatever a passenger presses, {left:F0} kPa left");
                yield return Wait("the hatch is open",()=>game.HatchAperture>.99f,30);
            }
            yield return Sync("space-open");
            if(Helper)
            {
                // Swift's open doorway is empty. Aim at the inside switch.
                if(game.ObservedHull==ShipType.Swift)
                {
                    var hatch=game.Model.Rig.Plan.Door(game.ObservedHull.Air.Leaf(ShipAir.Control.Hatch));
                    var plate=hatch.panels.First(p=>p.normal.x<0);
                    yield return AimControl(plate.position+plate.normal*.055f);
                }
                // The host can start closing the door as soon as it hears about the low tank.
                yield return Wait("passenger can close the open door",()=>game.CloseHatchOffered,5);
                var tones=Field<AudioSource[]>(game.sounds,"reserve");
                double previous=Field<double>(game.sounds,"reserveUntil");
                LastAir();
                yield return Wait("passenger sees red oxygen time and gets the double tone",
                    ()=>game.AirWarning && Instruments.OxygenTint(game)==CabinLight.Flare &&
                        Field<double>(game.sounds,"reserveUntil")>previous && !Field<bool>(game.sounds,"reserveCritical") &&
                        tones[0].clip && tones[1].clip && tones[0].volume>0 && tones[1].volume>0,
                    5,()=>$"air={game.Air:F1}% warning={game.AirWarning} tones={tones[0].clip}, {tones[1].clip}");
            }
            yield return Wait("the ship shuts itself for a passenger out of air",()=>!game.SideHatchOpen);
            yield return Wait("the passenger breathes cabin air again",()=>!game.OnSuit,60);
            Verify(!game.Lost && (!Helper || game.SuitSeconds>LowCharge-40),$"with {game.SuitSeconds:F0} s left in the suit");
            if(Helper) typeof(Expedition).GetField("suitSeconds",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(game,Outfits.Of(game.Outfit).Tank);
            yield return Sync("breathing");
            if(!Helper) Verify(game.OpenToSpace(),"captain opens the hatch from the helm for another trip");
            yield return Wait("the hatch is open again",()=>game.HatchAperture>.99f,40);
            yield return Sync("open-again");
            if(!Helper)
            {
                Take(Expedition.Station.Walking);
                yield return Wait("captain stands up",()=>game.Seat==Expedition.Station.Walking && !game.ChangingSeat);
                yield return StepOut(Off(game.ObservedHull,1.8f,.3f,.9f));
            }
            yield return Wait("captain is outside",()=>Find(Owner).Frame.Floating);
            yield return Sync("captain-out");
            if(Helper) yield return StepOut(Off(game.ObservedHull,2,.1f,-.7f));
            yield return Wait("each sees the other on a second line",()=>game.Walk.Floating && Find(Other).Frame.Floating &&
                Find(Other).Frame.Rail==(int)Lifeline.Rail.Hatch && Find(Other).Frame.Line>5 && Lines()==2);
            if(!Helper)
            {
                float thrust=game.Walk.Thrust;
                yield return Tap(Key.M);
                Verify(game.Map.Open && !game.Paused,"M opens the map while floating");
                KeyState(Key.W,Key.F,Key.LeftShift);
                yield return new WaitForSeconds(.5f);
                Verify(game.Walk.Floating && !game.Walk.Hauling && game.Walk.Thrust==thrust,"keys held over the map move nobody");
                KeyState(); yield return null;
                yield return Tap(Key.K);
                Verify(game.Map.Naming,"K marks the place below and asks for a name");
                foreach(char c in "Far wreck")
                {
                    InputSystem.QueueTextEvent(keys,c);
                    InputSystem.Update();
                    yield return null;
                }
                KeyState(Key.F,Key.Space);
                yield return new WaitForSeconds(.4f);
                Verify(game.Map.Naming && game.Walk.Floating && !game.Walk.Hauling && game.Walk.Thrust==thrust,"typing a name pulls no line and spends no air");
                KeyState(); yield return null;
                yield return Tap(Key.Enter);
                int world=OceanWorld.World,last=game.Map.SurfacePinCount(world)-1;
                Verify(!game.Map.Naming && game.Map.Place(world,last).Name=="Far wreck","the place has its name, "+game.Map.Place(world,last).Name);
                game.Map.Delete(game,world,last);
                yield return Tap(Key.M);
                Verify(!game.Map.Open && game.Walk.Floating && !game.Feet.Grounded,"the map closes on a pilot who still floats");
            }
            yield return Sync("map-read");
            if(!Helper)
            {
                KeyState(Key.F);
                yield return Wait("captain hauls in past the other line",()=>!game.Walk.Floating && !game.Outside,45);
                KeyState();
                Verify(game.Recovery==0,"captain is home without a rescue");
                Place(Forward(game.ObservedHull));
                yield return new WaitForSeconds(1.5f);
                Verify(game.HatchRequested && game.SideHatchOpen && game.CrewOutside,"the hatch waits for the one still outside");
                Take(Expedition.Station.Helm);
                yield return null;
                yield return Tap(Key.W);
                Verify(game.CrewFlightCue==Expedition.DrivesLocked && game.Message!=Expedition.DrivesLocked && game.FlightInput==Vector3.zero,"the helm is still locked, "+game.Message);
            }
            yield return Sync("captain-in");
            if(Helper)
            {
                KeyState(Key.F);
                yield return Wait("passenger hauls in last",()=>!game.Walk.Floating && !game.Outside,45);
                KeyState();
                Verify(game.Recovery==0,"passenger is home without a rescue");
                Place(new Vector3(0,.06f,-2.8f));
            }
            yield return Wait("the last passenger is aboard",()=>!Find(Handler).Frame.Outside && Find(Handler).Frame.Rail==0,60);
            yield return Wait("nobody's line is left behind",()=>Lines()==0);
            yield return Sync("both-in");
        }

        // The captain never opens the map. The passenger's frame has to follow
        // the click all the same.
        IEnumerator ClickWorld(int world)
        {
            var mouse=Mouse.current ?? InputSystem.AddDevice<Mouse>();
            var way=game.Path.Local(BinarySystem.Separation(game.Path.World,world,game.Path.Epoch)-game.Path.RelativePosition).normalized;
            game.StopTurn(Quaternion.LookRotation(way)*Quaternion.Euler(0,8,0));
            KeyState(Key.LeftAlt);
            // A fast pointer travels up to 4.25 times as far as the mouse.
            for(int i=0;i<90;i++)
            {
                yield return null;
                Vector2 disc=game.eyes.WorldToScreenPoint(game.eyes.transform.position+Quaternion.Inverse(game.Rotation)*way*100);
                var rest=disc-game.pointer.Cursor;
                if(rest.magnitude<2) break;
                InputSystem.QueueStateEvent(mouse,new MouseState{delta=rest*.2f});
                InputSystem.Update();
            }
            InputSystem.QueueStateEvent(mouse,new MouseState());
            InputSystem.Update();
            yield return null;
            Verify(game.pointer.Pointed==world,$"the captain points at {OceanWorld.Name(world)} through the glass, pointed {game.pointer.Pointed} of {game.pointer.Seen} at {game.pointer.Cursor}");
            InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Left));
            InputSystem.Update();
            yield return null;
            InputSystem.QueueStateEvent(mouse,new MouseState());
            InputSystem.Update();
            yield return null;
            KeyState();
            Verify(!game.Map.Open && game.Route.DestinationSet && game.Route.TargetWorld==world,"a click sets the destination without the map");
        }
    }
}

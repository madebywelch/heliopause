using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        IEnumerator DeckPart()
        {
            if(HostHull!=ShipType.Swift) CheckOwnedTrike();
            yield return Deck();
            yield return Sync("complete");
        }

        void CheckAwayParty()
        {
            var captain=CrewHost.NewPilot(1,1,"Captain");
            var visitor=CrewHost.NewPilot(2,2,"Visitor");
            captain.Ship=visitor.Ship=ShipType.Swift.Id;
            captain.Frame=NetChecks.Parked(1);
            visitor.Frame=NetChecks.Parked(2,1250);
            var core=new CrewHost(null) { Pilots=new[]{captain,visitor} };

            void Request(CrewPilot from,CrewAction action,CrewPilot to,CrewAnswer expected=CrewAnswer.Done)
            {
                bool offered=CrewParty.Can(core.Pilots,from.Peer,action,to.Peer);
                var result=core.Apply(from.Peer,action,to.Peer,false);
                Verify(offered==(expected==CrewAnswer.Done) && result==expected,
                    $"{action} offered={offered}, host={result}, expected {expected}");
            }

            void AcrossCut(CrewPilot from,CrewAction action,CrewPilot to)
            {
                Verify(CrewParty.Can(core.Pilots,from.Peer,action,to.Peer),$"{action} available before cut");
                var before=(visitor.InvitedBy,visitor.Leader,visitor.Aboard,visitor.Frame.Deck);
                foreach(var pilot in core.Pilots)
                {
                    pilot.Away=true;
                    Request(from,action,to,CrewAnswer.Gone);
                    Verify(before==(visitor.InvitedBy,visitor.Leader,visitor.Aboard,visitor.Frame.Deck),
                        $"stale {action} leaves invitation, party and deck unchanged");
                    pilot.Away=false;
                }
                Request(from,action,to);
                Request(from,action,to,action==CrewAction.Invite ? CrewAnswer.Invited : CrewAnswer.Stale);
            }

            AcrossCut(captain,CrewAction.Invite,visitor);
            AcrossCut(visitor,CrewAction.Accept,captain);
            AcrossCut(visitor,CrewAction.Board,captain);
            captain.Away=true;
            Verify(visitor.Aboard==captain.Peer && visitor.Leader==captain.Peer,"passenger keeps the deck and party");
            Request(visitor,CrewAction.Return,visitor);
            Request(visitor,CrewAction.Leave,visitor);
            captain.Away=false;
            Request(captain,CrewAction.Invite,visitor);
            captain.Away=true;
            Request(visitor,CrewAction.Decline,captain);
            captain.Away=false;
            Request(captain,CrewAction.Invite,visitor);
            visitor.Away=true;
            Request(captain,CrewAction.Remove,visitor);
            Verify(visitor.InvitedBy<0 && visitor.Aboard==visitor.Peer,"withdrawal leaves visitor on own Swift");
        }

        IEnumerator Deck()
        {
            if(IsHost && HostHull==ShipType.Swift) CheckAwayParty();
            yield return Wait("remote vessel materialized",()=>GameObject.Find(RemoteName));
            if(HostHull!=ShipType.Swift) CheckRemoteRig();
            Verify(!crew.Can(CrewAction.Board,Other) && !crew.Can(CrewAction.Invite,crew.LocalPeer),
                "boarding and self invitation blocked before joining");
            yield return DeckVisit();
        }

        void CheckRemoteRig()
        {
            var other=GameObject.Find(RemoteName).transform;
            Verify(Has(other,"Ramp inner")==Hauls(Find(Other).Hull),"the ramp belongs only to a remote freighter");
            int bells=0;
            for(int i=0;i<4;i++) if(Find(Other).Hull.Outlets[i].Radius>0) bells++;
            int jets=0;
            foreach(Transform t in other) if(t.name=="Plasma") jets++;
            bool rig=Hauls(Find(Other).Hull)
                ? Has(other,"Leg foot Fore port") && Has(other,"Leg foot Aft starboard") && Has(other,"Stair") &&
                    Has(other,"Crew door") && Has(other,"Hold door")
                : Kestrel.Active
                ? other.Find("Landing 0 Shoe") && other.Find("Landing 3 Shoe") &&
                    other.Find(BoardingLadder.Name) && other.Find(game.hatch.name)?.childCount>0 &&
                    other.Find("Remote hull/"+game.seal.name)?.GetComponent<BoxCollider>()
                : other.Find("Hull") && other.Find("Gear") && other.Find("GearFLFoot") &&
                    other.Find("Boarding ramp") && other.Find("Hatch");
            Verify(rig && other.Find("Remote hull") && jets==bells &&
                Mathf.Abs(other.position.magnitude-CrewCoordinates.Distance(Find(host).Frame,Find(guest).Frame))<.35f && !other.GetComponentInChildren<Camera>(true),
                $"remote hull, landing gear, ramp, hatch and {jets} nozzles at measured range");
            CheckShipView(game);
        }

        IEnumerator DeckVisit()
        {
            yield return Tap(Key.F2);
            Verify(crew.MenuOpen && !game.Paused,"crew roster opens without pausing");
            yield return Tap(Key.Escape);
            Verify(!crew.MenuOpen && !game.Paused,"Escape closes roster without pausing");
            var parked=crew.Me.Frame;
            yield return Sync("initial");
            yield return ChatBefore();
            yield return ChatKeys(false);
            if(!IsHost) Act(CrewAction.Invite,host);
            yield return Wait("guest invitation received",()=>Find(host).InvitedBy==guest);
            yield return Sync("first-invite");
            if(IsHost) Act(CrewAction.Decline,guest);
            yield return Wait("declined invitation leaves both solo",()=>Find(host).InvitedBy<0 && Find(host).Leader!=Find(guest).Leader);
            yield return Sync("declined");
            if(IsHost) Act(CrewAction.Invite,guest);
            yield return Wait("captain invitation received",()=>Find(guest).InvitedBy==host);
            yield return Sync("second-invite");
            if(!IsHost) Act(CrewAction.Accept,host);
            yield return Wait("joined the same party without boarding",()=>Find(host).Leader==host && Find(guest).Leader==host && Find(guest).Aboard==guest);
            yield return Sync("accepted");
            yield return Exchange("party",ChatText.Party,true);
            yield return Exchange("two ships",ChatText.Ship,false);
            yield return SharedPlaces();
            if(HostHull!=ShipType.Swift) yield return ConnectTrikes();
            if(IsHost) typeof(Expedition).GetMethod("SetStation",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game,new object[]{Expedition.Station.Helm});
            yield return Wait("captain at helm",()=>Find(host).Frame.Seated);
            if(!IsHost) Act(CrewAction.Board,host);
            yield return Wait("visitor aboard captain ship",()=>Find(guest).Aboard==host && Find(host).Aboard==host);
            yield return null;
            yield return null;
            if(!IsHost)
                Verify(game.Seat==Expedition.Station.Walking && Mathf.Abs(game.transform.position.x)<.25f &&
                    Mathf.Abs(game.transform.position.z-Expedition.Aisle(Find(host).Frame.Feet,Find(host).Hull).z)<.1f && !game.Outside,
                    $"guest starts inside host aisle at {game.transform.position:F2}");
            else yield return Wait("passenger suit visible on captain deck",()=>GameObject.Find("Crew "+guest));
            yield return Sync("boarded");
            yield return ChatAboard();
            if(HostHull==ShipType.Swift)
            {
                yield return Systems();
                yield return CheckHeldTools();
                yield return SwiftDoor();
                yield return ChatChoices();
                yield break;
            }
            if(!IsHost) CheckVisitingTrike();
            yield return DisconnectTrikes();
            yield return Systems();
            yield return CheckHeldTools();
            if(!Hauls(game.ObservedHull)) yield return Plumbing();
            yield return Stern();
            yield return SideHatch();

            yield return Wait("guest settled in the aisle",()=>!Find(guest).Frame.Outside &&
                Mathf.Abs(Find(guest).Frame.Walking.z)<.03f);
            var start=Find(guest).Frame.Feet;
            yield return Sync("initial-feet");
            if(!IsHost)
            {
                KeyState(Key.W);
                yield return new WaitForSeconds(.58f);
                KeyState();
                yield return null;
            }
            yield return Wait("passenger moves forward and stops in replicated deck coordinates",()=>
                Find(guest).Frame.Feet.z-start.z>.4f && Mathf.Abs(Find(guest).Frame.Walking.z)<.03f);
            if(IsHost)
            {
                var avatar=GameObject.Find("Crew "+guest);
                yield return Wait("crew suit follows received feet",()=>Vector3.Distance(avatar.transform.position,Find(guest).Frame.Feet)<.28f);
            }
            yield return Sync("walked");
            if(Kestrel.Active)
            {
                if(!IsHost)
                {
                    yield return Tap(Key.Digit7);
                    Verify(game.Pack.ScannerEquipped && game.Tools.Visible,"guest can hold the detector on the shared deck");
                    typeof(Expedition).GetMethod("SetStation",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game,new object[]{Expedition.Station.Window});
                }
                yield return Wait("guest takes the aft settee cushion",()=>
                    Find(guest).Frame.Seated && !Find(guest).Frame.Outside && Find(host).Frame.Seated &&
                    KestrelLounge.Same(Find(guest).Frame.Feet,KestrelLounge.Aft) &&
                    KestrelLounge.Same(Find(host).Frame.Feet,KestrelHelm.Seat));
                yield return Wait("both pilots sit down with their hands free",()=>game.Pack.Held==Inventory.Tool.None && !game.Tools.Visible);
                if(IsHost)
                {
                    game.Pack.Store.Slots[6].Mode=GripMode.Scan;
                    game.Pack.Store.Revision++;
                }
                yield return Tap(Key.Digit7);
                Verify(crew.SeatBusy(KestrelLounge.Aft)==IsHost &&
                    game.Seat==(IsHost?Expedition.Station.Helm:Expedition.Station.Window) &&
                    !game.Pack.Open && game.Pack.ScannerEquipped && game.Tools.Visible,
                    "the aft settee cushion is reserved for the guest and both pilots can raise the detector");
                yield return Tap(Key.Digit7);
                yield return Sync("observer");
            }
            var berth=Find(host).Frame;
            double prior=berth.Altitude;
            if(IsHost)
            {
                if(Hauls(game.Hull)) StandOutside();
                yield return Tap(Key.I);
                yield return Wait("pilot starts drive",()=>game.DriveReady);
                yield return Tap(Key.H);
            }
            yield return Wait("captain lifts with passenger",()=>Find(host).Frame.Altitude>prior+1.5 && game.Local.Position.y>prior+1.5 && !Find(host).Frame.Landed);
            Verify(Find(guest).Aboard==host && !game.Lost && !crew.Can(CrewAction.Hatch,host) &&
                game.SideHatchOpen && game.OnSuit && !game.DoorsLocked,
                $"riding altitude {game.Local.Position.y:F2} m from {prior:F2} m on suit air with the hatch open");
            yield return LeftTrike("aloft");
            yield return Sync("aloft");
            if(IsHost) Verify(game.SealDoors(),"helm requests a safe seal in flight");
            yield return Wait("both crew see the sealed and locked ship",()=>game.DoorsLocked &&
                !game.DoorOpen && game.ObservedRamp?.Safe!=false && game.seal.enabled);
            yield return Sync("sealed");
            if(IsHost) yield return ChatKeys(true);
            yield return Sync("chat-helm");
            yield return CheckDrive(host);
            yield return SharedCrash();
            yield return Harbour(berth);
            if(IsHost) KeyState(Key.C);
            yield return Wait("captain and passenger return to ground",()=>
            {
                var captain=crew?.Active==true ? Find(host) : null;
                if(captain==null) throw new InvalidOperationException("Captain disconnected during landing. "+crew?.Status);
                return captain.Frame.Landed && game.Local.Position.y<prior+.5;
            },details:()=>$"height above berth={game.Local.Position.y-prior:F2}, clearance={game.Local.Clearance:F2}, velocity={game.Local.Velocity:F2}, afloat={game.Afloat}, holding={game.Holding}");
            if(IsHost) KeyState();
            yield return Sync("landed");
            yield return LeftTrike("landed");
            yield return CheckLocks();
            if(!IsHost) Act(CrewAction.Return,guest);
            yield return Wait("passenger restored to original ship",()=>Find(guest).Aboard==guest && Find(host).Aboard==host);
            if(!IsHost)
            {
                CheckReturnedTrike();
                Verify(CrewCoordinates.Distance(parked,crew.Me.Frame)<.25f && Mathf.Abs(game.Local.Position.y-(float)parked.Altitude)<.25f &&
                    Mathf.Abs(game.damage.Pressure-parked.Air.CabinPressure)<1 &&
                    game.systems.Water.Fresh==parked.Water.Fresh && game.joinery.WetOpen==parked.WetOpen,
                    "original ship position, pressure, water and wet door restored");
                Verify(game.ObservedRamp==game.CargoRamp && (!Hauls(game.Hull) ||
                    game.CargoRamp.Safe && game.CargoRamp.Root.gameObject.activeInHierarchy),
                    "original stern restored on return");
            }
            yield return Sync("returned");
            yield return Exchange("back home",ChatText.Ship,false);
            yield return ChatChoices();
            yield return LeftTrike("returned");
            yield return GuestLeaves();
            yield return PersonalStorage(false);
            if(!IsHost) Act(CrewAction.Leave,guest);
            yield return Wait("leaving party restores independent leaders",()=>Find(guest).Leader!=Find(host).Leader);
            yield return Sync("left");
            yield return Exchange("after the party",ChatText.Party,false);
            yield return Reconnect();
            ChatReturned();
            yield return Exchange("again",ChatText.Global,true);
            yield return PersonalStorage(true);
            if(Reverse) yield return ReplayedWorld();
            Verify(!crew.Visiting && crew.Me.InvitedBy<0 && crew.Me.Leader==crew.LocalPeer,
                "rejoin restores identity without restoring party permissions");
            yield return Sync("rejoined");
            yield return LeftTrike("rejoined");
            yield return FetchTrike();
        }

        IEnumerator PersonalStorage(bool reconnect)
        {
            const int belt=6;
            // A field suit has fewer places than the grid.
            int locker=Inventory.BeltSize+Outfits.Of(Outfit.Field).Pack-1;
            if(!reconnect && !IsHost)
            {
                yield return Wait("guest can repack after returning",()=>Inventory.OnFoot(game));
                yield return Tap(Key.Tab);
                var pack=game.Pack;
                Verify(pack.Open && pack[belt]==Inventory.Tool.Grip && pack[locker]==Inventory.Tool.None &&
                    pack.BeginDrag(belt) && !pack.Drop(Inventory.Total) && pack[belt]==Inventory.Tool.Grip,
                    "invalid drag leaves personal equipment in place");
                Verify(pack.BeginDrag(belt) && pack.Drop(locker),"guest stores the multi-tool in the final pack slot");
                yield return Tap(Key.Tab);
                Verify(!pack.Open && !game.Paused,"repacking returns to the shared session");
            }
            var gear=crew.Get<CrewGear>();
            yield return Wait(reconnect?"personal inventory restored on rejoin":"both pilots see the stored multi-tool",()=>
            {
                var visitor=gear.For(guest);
                var captain=gear.For(host);
                return visitor.Valid && captain.Valid &&
                    visitor[belt]==Inventory.Tool.None && visitor[locker]==Inventory.Tool.Grip &&
                    captain[belt]==Inventory.Tool.Grip && captain[locker]==Inventory.Tool.None &&
                    game.Pack[belt]==gear.For(crew.LocalPeer)[belt] &&
                    game.Pack[locker]==gear.For(crew.LocalPeer)[locker];
            });
            yield return Sync(reconnect?"inventory-restored":"inventory-stored");
        }

        IEnumerator Plumbing()
        {
            var aisle=game.transform.position;
            if(!IsHost)
            {
                Place(new(-2,.04f,4.106f));
                yield return AimControl(Array.Find(KestrelPlates.All,p=>p.name=="Sink").center);
                yield return Wait("guest reaches galley tap",()=>game.Target?.StartsWith("Tap")==true);
                // Both requests are based on the same observed valve state.
                crew.CabinControl(true);
                crew.CabinControl(true);
            }
            yield return Wait("one shared tap open and drawing from the owner's tank",()=>
                game.systems.IsOn("Tap") && game.systems.Water.Grey>.01);
            yield return Sync("drawing");
            if(!IsHost) yield return Tap(Key.E);
            yield return Wait("both players see the tap close",()=>!game.systems.IsOn("Tap") &&
                Find(host).Frame.Water.Valid && (Find(host).Frame.Plumbing&1)==0);
            Verify(Math.Abs(game.systems.Water.Grey-Find(host).Frame.Water.Grey)<.0001 &&
                Find(guest).Frame.Water.Fresh==WaterState.FreshCapacity,
                "water usage stays on the occupied ship");
            if(!IsHost)
            {
                Place(new(0,.04f,-2.69f));
                yield return AimControl(KestrelPlates.Washroom[0].position);
            }
            var pad=IsHost?null:InputSystem.AddDevice<Gamepad>();
            foreach(bool controller in new[]{false,true})
            foreach(bool hold in new[]{false,true})
            {
                string step=(controller?"pad":"keys")+(hold?"-hold":"-tap");
                if(!IsHost)
                {
                    yield return Wait("guest can open the utility room "+step,()=>game.DoorChoices &&
                        game.Target?.Contains("Open utility room")==true);
                    yield return OpenUtility(controller?pad:null,hold);
                }
                yield return Wait("utility room open on both pilots "+step,()=>game.joinery.WetAperture>.999f);
                yield return Sync("wet-open-"+step);
                if(!IsHost)
                {
                    yield return Wait("guest can shut the utility room",()=>game.Target?.Contains("Close utility room")==true);
                    yield return Tap(Key.E);
                }
                yield return Wait("utility room sealed "+step,()=>game.joinery.WetAperture==0);
                yield return Sync("wet-shut-"+step);
            }
            if(!IsHost)
            {
                InputSystem.RemoveDevice(pad);
                Place(aisle);
            }
            yield return Sync("wet-closed");
        }

        IEnumerator OpenUtility(Gamepad pad,bool hold)
        {
            void Use(bool pressed,bool up)
            {
                if(pad!=null)
                {
                    var state=new GamepadState { rightStick=up?Vector2.up:Vector2.zero };
                    InputSystem.QueueStateEvent(pad,pressed?state.WithButton(GamepadButton.West):state);
                    InputSystem.Update();
                }
                else if(up && pressed) KeyState(Key.E,Key.UpArrow);
                else if(up) KeyState(Key.UpArrow);
                else if(pressed) KeyState(Key.E);
                else KeyState();
            }
            Use(true,false);
            yield return null;
            if(hold)
            {
                yield return Wait("utility room wheel opens",()=>game.Hands.ActionWheel);
                Use(true,true);
                yield return null;
            }
            // Keep pointing at Open through the release of Use.
            Use(false,hold);
            yield return null;
            if(hold) { Use(false,false); yield return null; }
        }

        IEnumerator SwiftDoor()
        {
            var door=game.Bay.CargoDoor;
            var sill=new Vector3(-.1f,.05f,game.ObservedHull.Air.Bulkhead);
            if(!IsHost)
            {
                Place(sill+Vector3.forward);
                yield return AimControl(sill+Vector3.up*1.2f);
                yield return Wait("guest reaches the closed cabin door",()=>!door.Open &&
                    Physics.Raycast(game.eyes.transform.position,game.eyes.transform.forward,out var hit,
                        Mathf.Infinity,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && door.CanUse(hit));
                yield return Tap(Key.E);
            }
            yield return Wait("both see the cabin door open",()=>door.Aperture>.995f);
            if(!IsHost) Place(sill);
            else
            {
                yield return Wait("captain sees the passenger in the doorway",()=>crew.CargoDoorBlocked);
                door.Toggle();
                Verify(door.Open,"the cabin door cannot close on a passenger");
            }
            yield return Sync("swift-sill");
            if(!IsHost) Place(game.ObservedHull.Deck.Spawn);
            else
            {
                yield return Wait("the doorway clears",()=>!crew.CargoDoorBlocked);
                door.Toggle();
            }
            yield return Wait("both see the cabin door shut",()=>door.Aperture==0);
        }

        IEnumerator Stern()
        {
            var aisle=game.transform.position;
            bool hauls=Hauls(game.ObservedHull);
            var door=Engineering(game.ObservedHull);
            Verify(hauls ? game.ObservedRamp is { Safe:true } : game.ObservedRamp==null,"both pilots see a sealed stern, or none");
            if(!IsHost)
            {
                Verify(game.CargoRamp==null || game.ObservedRamp!=game.CargoRamp,
                    "parked stern is separate from the borrowed hull");
                if(hauls)
                {
                    // A visitor arrives in her lock, a hand from two doors.
                    Place(new(.7f,.06f,-1.5f));
                    LookAt(game.eyes.transform.position+Vector3.back*10);
                    yield return null;
                }
                Verify(!crew.RequestRamp() && !crew.RequestEngineeringDoor() && !crew.RequestCargoDoor(),
                    "controls out of reach do nothing");
                Place(door.feet);
                LookAt(door.aim);
                yield return Wait("guest can aim at engineering door",()=>game.Prompt.Contains("Open engineering"));
                Verify(game.DoorChoices,"engineering door offers auto-close");
                yield return ToggleAutomatic();
            }
            yield return Wait("both pilots see the setting",()=>game.ClosesBehind(ShipAir.Control.Engineering));
            yield return Sync("habit");
            IEnumerator ToggleAutomatic()
            {
                KeyState(Key.E);
                yield return Wait("door wheel opens",()=>game.Hands.ActionWheel);
                KeyState(Key.E,Key.DownArrow);
                yield return null;
                KeyState();
                yield return null;
            }
            if(!IsHost) yield return ToggleAutomatic();
            yield return Wait("and see it taken back",()=>!game.ClosesBehind(ShipAir.Control.Engineering));
            if(!IsHost) yield return Tap(Key.E);
            yield return Wait("both pilots see the engineering passage open",()=>game.Bay.Door.Aperture>.995f);
            yield return Sync("engineering");
            if(!IsHost) Place(door.sill);
            else
            {
                yield return Wait("captain detects guest in engineering doorway",()=>crew.EngineeringBlocked);
                game.Bay.Door.Toggle();
                Verify(game.Bay.Door.Open,"engineering leaves cannot close on a guest");
            }
            yield return Sync("threshold");
            if(!IsHost)
            {
                LookAt(game.eyes.transform.position+Vector3.back*10);
                KeyState(Key.W);
                yield return Wait("walk through the engineering door",()=>game.transform.position.z<door.sill.z-(hauls ? 1.4f : 2.6f),12);
                KeyState();
            }
            if(!hauls)
            {
                yield return Sync("passage");
                if(!IsHost)
                {
                    Place(aisle);
                    LookAt(game.eyes.transform.position+Vector3.forward*10);
                }
                yield return Sync("reopened");
                yield break;
            }
            yield return Hold(aisle);
        }

        IEnumerator SideHatch()
        {
            var aisle=game.transform.position;
            // Stairs stand before the door opens. A ladder comes down with it.
            bool ladder=game.steps.Laddered;
            if(!ladder) yield return Wait("captain steps ready",()=>Find(host).Frame.Ramp>.96f);
            if(!IsHost)
            {
                Act(CrewAction.Hatch,host);
                yield return new WaitForSeconds(.3f);
                Verify(!game.SideHatchOpen,"out-of-reach hatch request ignored");
                Place(AtHatch(game.ObservedHull,1.4f));
                LookAt(game.steps.HatchBounds.center);
                yield return Wait("guest can reach hatch from inside",()=>game.Prompt.Contains("Open side door"));
                yield return Tap(Key.E);
            }
            yield return Wait("passenger opens shared side hatch",()=>game.HatchAperture>.96f &&
                Find(host).Frame.Door>.96f);
            if(ladder) yield return Wait("the ladder is down for both",()=>Find(host).Frame.Ramp>.96f);
            yield return Sync("open");
            if(!IsHost) Place(AtHatch(game.ObservedHull,game.ObservedHull.Entry.Seal));
            else
            {
                yield return Wait("captain sees guest in the hatchway",()=>crew.HatchBlocked);
                Verify(!game.SealDoors() && game.SideHatchOpen && !game.DoorsLocked,
                    "side threshold rejects helm closure");
            }
            yield return Sync("hatchway");
            if(game.ObservedHull==ShipType.Kestrel)
            {
                if(!IsHost) Place(new Vector3(3.7f,.06f,KestrelWalk.Entrance));
                yield return Wait("guest stands on the porch",()=>Find(guest).Frame.Feet.x>3.5f);
                if(IsHost) Verify(crew.HatchBlocked && !game.SealDoors() && game.SideHatchOpen,"porch rejects helm closure");
                yield return Sync("porch");
            }
            if(!IsHost)
            {
                Place(aisle);
                LookAt(game.eyes.transform.position+Vector3.forward*10);
            }
            yield return Wait("guest returns to the aisle",()=>!crew.HatchBlocked &&
                !game.InHatch(Find(guest).Frame.Feet));
            yield return Sync("clear");
        }

        IEnumerator CheckLocks()
        {
            Verify(game.DoorsLocked && !game.DoorOpen,"touchdown preserves the captain's lock");
            if(!IsHost)
            {
                if(game.Seat!=Expedition.Station.Walking) yield return Tap(Key.E);
                yield return Wait("guest leaves observer seat",()=>game.Seat==Expedition.Station.Walking && !game.ChangingSeat);
                Place(RampSwitch);
                yield return AimControl(Panel("Ramp",2));
                yield return null;
                Verify(!crew.RequestRamp() && crew.Can(CrewAction.Hatch,host),"the lock holds the ramp and leaves the side door as a way out");
                yield return Tap(Key.E);
            }
            yield return Sync("blocked");
            Verify(game.DoorsLocked && !game.DoorOpen,"the ramp switch does not revoke the captain's lock");
            yield return Sync("held");
            if(!IsHost)
            {
                Place(AtHatch(game.ObservedHull,1.4f));
                LookAt(game.steps.HatchBounds.center);
                yield return Wait("a guest inside is offered the locked side door",()=>game.Prompt.Contains("Open side door"));
                yield return Tap(Key.E);
            }
            yield return Wait("the guest opens the locked side door from inside",()=>game.HatchAperture>.96f && !game.DoorsLocked);
            yield return Sync("unlocked");
            if(!IsHost) yield return Tap(Key.E);
            yield return Wait("passenger reseals shared hatch",()=>!game.DoorOpen && Find(host).Frame.Door<.02f && game.seal.enabled);
            yield return Sync("closed");
        }

        // The captain owns limit, boost and cruise. The passenger must see each
        // as the same limit, speed and engine load.
        IEnumerator CheckDrive(int host)
        {
            double latitude=game.Local.Latitude,longitude=game.Local.Longitude,height=game.Local.Position.y;
            var pose=game.Rotation;
            float Speed() => Find(host)?.Frame.Velocity.magnitude ??
                throw new InvalidOperationException($"Captain unavailable during drive check. {crew.Status}");
            if(IsHost)
            {
                game.Local.ManualEntry(latitude,longitude,height+400,Vector3.zero);
                game.SetLimiter(Expedition.LimiterAt(40));
                KeyState(Key.W);
            }
            yield return Wait("both pilots see W hold the captain's 40 m/s limit",()=>Mathf.Abs(Speed()-40)<2 &&
                game.LimitText=="40 M/S" && Mathf.Abs(game.PilotSpeed-40)<3);
            Verify(Mathf.Abs(game.Output-Find(host).Frame.Output)<.1f && game.Output>.1f,$"both hear engine load {game.Output:F2}");
            yield return Sync("limited");
            if(IsHost) KeyState(Key.W,Key.LeftShift);
            yield return Wait("both pilots see the boost pass the limit",()=>Speed()>70 && game.PilotSpeed>70);
            Verify(game.Boosting==IsHost,"boost belongs to the captain's machine");
            yield return Sync("boosted");
            if(IsHost)
            {
                KeyState();
                // Cruise captures the last flight update's boost as well as the key.
                yield return Wait("Shift released before cruise",()=>!game.Boosting);
                game.HelmAction("Cruise");
            }
            yield return Wait("boost ends at the limit",()=>Mathf.Abs(Speed()-40)<2 && Mathf.Abs(game.PilotSpeed-40)<3);
            yield return new WaitForSecondsRealtime(2);
            Verify(Mathf.Abs(game.PilotSpeed-40)<3 && game.Cruising==IsHost,$"cruise carries both on at {game.PilotSpeed:F1} m/s with no key held");
            yield return Sync("cruised");

            if(IsHost)
            {
                game.HelmAction("Cruise");
                KeyState(Key.W,Key.LeftShift);
            }
            bool AtBoostLimit() => Mathf.Abs(Speed()-80)<2 && Mathf.Abs(game.PilotSpeed-80)<3;
            yield return Wait("both pilots reach the boosted 80 m/s limit",AtBoostLimit);
            yield return Sync("boost-limit");
            // Cruise captures the current speed, which can be just below the
            // limiter in wind. The passenger sees the last transmitted velocity.
            float captured=Mathf.Min(80,IsHost ? game.PilotSpeed : Speed());
            if(IsHost)
            {
                game.HelmAction("Cruise");
                KeyState();
            }
            yield return new WaitForSecondsRealtime(2);
            float reported=Speed();
            Verify(captured>70 && Mathf.Abs(reported-captured)<2 && Mathf.Abs(game.PilotSpeed-captured)<3 &&
                game.Cruising==IsHost && game.Boosting==IsHost && (!IsHost || Mathf.Approximately(game.SpeedCap,captured)),
                $"cruise after Shift release: captured {captured:F1}, frame {reported:F1}, pilot {game.PilotSpeed:F1} m/s, cruise {game.Cruising}, boost {game.Boosting}");
            yield return Sync("boost-cruised");
            if(IsHost)
            {
                game.HelmAction("Cruise");
                yield return Wait("ending cruise releases boost",()=>!game.Cruising && !game.Boosting);
                KeyState(Key.X);
            }
            yield return Wait("X stops the ship for both",()=>Speed()<1 && game.PilotSpeed<1 && Find(host).Frame.Holding);
            yield return StepOutAloft(host);
            if(IsHost)
            {
                KeyState();
                game.SetLimiter(1);
                game.StopTurn(pose);
                game.Local.ManualEntry(latitude,longitude,height,Vector3.zero);
            }
            yield return Wait("the open limit reaches the passenger",()=>game.LimitText=="MAX" && game.Local.Position.y<height+20);
            yield return Sync("driven");
        }

        // A passenger walks off the stern of a ship that hovers high up. Both see the
        // fall, and nobody is left on the ground below.
        IEnumerator StepOutAloft(int host)
        {
            if(!Hauls(Find(host).Hull)) yield break;
            int guest=IsHost?Other:crew.LocalPeer;
            if(IsHost) { KeyState(); yield return Tap(Key.G); }
            yield return Wait("the stern opens in flight",()=>game.ObservedRamp?.Open==true,40);
            yield return Sync("aloft-open");
            var seat=game.Seat;
            var stood=game.transform.position;
            if(!IsHost)
            {
                if(seat!=Expedition.Station.Walking)
                {
                    Take(Expedition.Station.Walking);
                    yield return Wait("the passenger stands up",()=>game.Seat==Expedition.Station.Walking && !game.ChangingSeat);
                }
                Place(new Vector3(0,-.95f,-13.2f));
                LookAt(new Vector3(0,1.2f,-60));
                KeyState(Key.W);
            }
            yield return Wait("the passenger has left the ship",()=>Find(guest).Frame is { Floating:true, Outside:true } body && body.Feet.y< -12,25);
            if(!IsHost) { KeyState(); Verify(game.Fall.State==Overboard.Phase.Falling && game.Crew.Visiting,"falling beside a ship they are a guest of"); }
            yield return Sync("aloft-fell");
            yield return Wait("the emergency return has them aboard again",()=>Find(guest).Frame is { Floating:false, Outside:false } body && body.Feet.y>-1 && Find(guest).Aboard==host,60);
            if(!IsHost)
            {
                if(seat!=Expedition.Station.Walking) Take(seat);
                else Place(stood);
            }
            yield return Sync("aloft-back");
            // As it was found, shut and locked.
            if(IsHost) Verify(game.SealDoors(),"captain seals the ship again");
            yield return Wait("the stern is shut",()=>game.ObservedRamp.Safe,20);
        }
    }
}

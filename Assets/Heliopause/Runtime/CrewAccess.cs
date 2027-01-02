using System;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class CrewSession
    {
        public SternGate VisitingRamp => Visiting?display?.GuestRamp:null;
        public bool VisitingLocked => Visiting && Find(Me.Aboard)?.Frame.DoorsLocked==true;
        internal bool VisitingHatchLocked => Visiting && Find(Me.Aboard) is CrewPilot captain && CrewParty.LockedFor(captain.Frame,game.Outside);
        public bool VisitingRampRequested => Visiting && Find(Me.Aboard)?.Frame.RampRequested==true;

        // Only guests on this deck occupy its moving parts. A pilot's feet
        // on a different ship are in a different coordinate system.
        public bool RampBlocked => OccupiedRamp(false);
        public bool RampSweepBlocked => OccupiedRamp(true);

        internal bool RoofBlocked(float radius)
        {
            if(!Active || Visiting) return false;
            // A pose carries a crouch flag, not the height mid-stride. Allow room to stand.
            foreach(var p in Pilots)
                if(Guest(p,Me) && game.Skylight.Occupied(p.Frame.Feet,game.Feet.StandingHeight,radius)) return true;
            return false;
        }

        bool OccupiedRamp(bool lowering)
        {
            if(!Active || Visiting || game.CargoRamp==null) return false;
            foreach(var p in Pilots)
                if(Guest(p,Me) && (lowering ? game.CargoRamp.BlocksLowering(p.Frame.Feet) :
                    game.CargoRamp.Blocked(p.Frame.Feet) || Out(p,Lifeline.Rail.Stern))) return true;
            return false;
        }

        static bool Out(CrewPilot p,Lifeline.Rail rail) => p.Frame.Rail==(int)rail && (p.Frame.Floating || p.Frame.Outside);

        // Only the ship owner can seal the deck. A spare opens automatically.
        internal bool PassengerLowOnAir
        {
            get
            {
                if(!Active || Visiting || Get<CrewGear>() is not CrewGear gear) return false;
                foreach(var p in Pilots)
                    if(Guest(p,Me) && !p.Frame.Outside && !p.Frame.Floating && gear.For(p.Peer) is { OnSuit:true } worn &&
                        worn.LowAir(game?.PilotRanks(p.Peer).breathing??0) && worn.Reserve<=0) return true;
                return false;
            }
        }

        // A guest beyond the doors of this ship.
        internal bool Overside
        {
            get
            {
                if(!Active || Visiting) return false;
                foreach(var p in Pilots)
                    if(Guest(p,Me) && (p.Frame.Floating || p.Frame.Outside)) return true;
                return false;
            }
        }

        public bool HatchBlocked
        {
            get
            {
                if(!Active || Visiting) return false;
                foreach(var p in Pilots)
                    if(Guest(p,Me) && (game.InHatch(p.Frame.Feet) || Out(p,Lifeline.Rail.Hatch))) return true;
                return false;
            }
        }

        internal bool GuestOnSteps
        {
            get
            {
                if(!Active || Visiting) return false;
                foreach(var p in Pilots)
                    if(Guest(p,Me) && game.steps.OnOuterStair(p.Frame.Feet)) return true;
                return false;
            }
        }

        internal bool EngineeringBlocked
        {
            get
            {
                if(!Active || Visiting) return false;
                foreach(var p in Pilots)
                    if(Guest(p,Me) && game.Bay.Door.Blocked(p.Frame.Feet)) return true;
                return false;
            }
        }

        internal bool CargoDoorBlocked
        {
            get
            {
                if(!Active || Visiting || game.Bay.CargoDoor==null) return false;
                foreach(var p in Pilots)
                    if(Guest(p,Me) && game.Bay.CargoDoor.Blocked(p.Frame.Feet)) return true;
                return false;
            }
        }

        internal bool WetDoorBlocked(float next)
        {
            if(!Active || Visiting) return false;
            foreach(var p in Pilots)
                if(Guest(p,Me) && game.joinery.BlocksWet(p.Frame.Feet,next)) return true;
            return false;
        }

        internal string CabinControl(bool click)
        {
            if(!Visiting || game.Outside || game.Seat!=Expedition.Station.Walking || game.ChangingSeat) return null;
            var eye=game.eyes.transform;
            // The hand sets out first, and the request waits for its touch.
            var hand=click ? game.Tools.Touch : null;
            var part=game.joinery.GuestTarget(new Ray(eye.position,eye.forward),out int slot,out bool open,out var contact);
            if(part!=null)
            {
                if(click)
                {
                    if(!hand.Reaching) hand.Begin(contact);
                    if(RequestControl(slot<0?CrewAsk.Wet:CrewAsk.Fitting,slot<0?0:slot,open) && slot>=0)
                        game.joinery.GuestDrawer(slot,open);
                }
                return part;
            }
            var fixture=game.systems.Target(eye.position,eye.forward,hand);
            int circuit=Array.IndexOf(CrewRequest.Circuits,fixture),valve=Array.IndexOf(CrewRequest.Valves,fixture);
            if(circuit<0 && valve<0) return null;
            if(click) RequestControl(circuit>=0?CrewAsk.Circuit:CrewAsk.Valve,Math.Max(circuit,valve),!game.systems.IsOn(fixture));
            return game.systems.Describe(fixture);
        }

        public bool RequestRamp() => RequestControl(CrewAsk.Gate);
        public bool RequestEngineeringDoor() => RequestControl(CrewAsk.Bay);
        public bool RequestCargoDoor() => RequestControl(CrewAsk.Cargo);
        internal bool RequestHabit(ShipAir.Control door) => RequestControl(CrewAsk.Habit,(int)door,!game.ClosesBehind(door));

        bool RequestControl(CrewAsk what,int slot=0,bool open=false)
        {
            if(!Visiting || game.Seat!=Expedition.Station.Walking || game.ChangingSeat) return false;
            var captain=Find(Me.Aboard);
            if(!Guest(Me,captain)) return false;
            var eye=game.eyes.transform;
            var ray=new Ray(eye.position,eye.forward);
            if(what==CrewAsk.Hatch && VisitingHatchLocked) return false;
            if(what==CrewAsk.Gate && game.Skylight==null && captain.Frame.DoorsLocked) return false;
            if(what==CrewAsk.Gate && !(game.Skylight?.Aim(ray)??VisitingRamp?.Aim(ray)??false)) return false;
            if(what==CrewAsk.Hatch && !game.CrewHatchAim(ray,game.Outside)) return false;
            if(what==CrewAsk.Bay && (game.Outside || !game.Bay.Door.Aim(ray))) return false;
            if(what==CrewAsk.Cargo && (game.Outside || !(captain.Hull?.Volumes.Hold>0) || game.Bay.CargoDoor?.Aim(ray)!=true)) return false;
            // Doors use a desired end state. A fixture is conditional on the
            // state the guest saw, including the three shower temperatures.
            Record(Me,game.CaptureShip());
            var body=Me.Frame;
            var request=new CrewRequest { What=what,Ship=Me.Aboard,Body=body,
                Eye=Quaternion.Inverse(body.Facing)*(eye.position-body.Feet),Slot=slot,Seen=captain.Frame.Plumbing,
                Open=what switch { CrewAsk.Gate=>!captain.Frame.RampRequested,
                    CrewAsk.Hatch=>!captain.Frame.HatchOpen, CrewAsk.Bay=>!captain.Frame.BayOpen,
                    CrewAsk.Cargo=>!captain.Frame.CargoDoorOpen, CrewAsk.Wet=>!captain.Frame.WetOpen, _=>open } };
            // The aim is the one of the key. It goes out when the hand is there.
            game.Tools.Touch.Then(()=> { if(Visiting && Me.Aboard==request.Ship) Ask(request); });
            return true;
        }

        // The captain's machine decides against its own hull, in the order a
        // player would want explained: already so, allowed, reached, clear.
        CrewAnswer Operate(CrewPilot actor,in CrewRequest r)
        {
            var ray=r.Gaze(Me.Frame,out var suit);
            bool outer=r.What is CrewAsk.Gate or CrewAsk.Hatch or CrewAsk.Habit;
            if(!outer && suit.Outside) return CrewAnswer.Reach;
            static CrewAnswer Now(bool reached) => reached ? CrewAnswer.Done : CrewAnswer.Blocked;
            switch(r.What)
            {
                case CrewAsk.Hatch:
                    if(game.HatchRequested==r.Open) return CrewAnswer.Done;
                    if(CrewParty.LockedFor(Me.Frame,suit.Outside)) return CrewAnswer.Locked;
                    var party=CrewParty.Judge(Pilots,actor.Peer,CrewAction.Hatch,Me.Peer);
                    if(party!=CrewAnswer.Done) return party;
                    if(!game.CrewHatchAim(ray,suit.Outside)) return CrewAnswer.Reach;
                    // A passenger may start the valve, never hurry it.
                    if(r.Open && game.Vents(game.Hull.Air.Entry)) return CrewAnswer.Done;
                    game.CrewHatch(r.Open);
                    // The first press may only unfold the steps.
                    return game.HatchRequested==r.Open || r.Open && game.Venting ? CrewAnswer.Done :
                        r.Open && !game.steps.CanOpen ? CrewAnswer.Moving : CrewAnswer.Blocked;
                case CrewAsk.Gate:
                    if(game.Skylight is RoofWindow roof)
                    {
                        if(roof.Open==r.Open) return CrewAnswer.Done;
                        if(!roof.Aim(ray)) return CrewAnswer.Reach;
                        return Now(game.MoveRoof(r.Open));
                    }
                    if(game.CargoRamp==null) return CrewAnswer.Unfit;
                    if(game.RampRequested==r.Open) return CrewAnswer.Done;
                    if(game.DoorsLocked) return CrewAnswer.Locked;
                    if(!game.CargoRamp.Aim(ray)) return CrewAnswer.Reach;
                    if(r.Open && game.Vents(ShipAir.Room.Cargo)) return CrewAnswer.Done;
                    // In thin air the first press lets the air out, as at the hatch.
                    return Now(game.ToggleCargoRamp(true));
                case CrewAsk.Bay:
                    if(game.Bay.Door.Open==r.Open) return CrewAnswer.Done;
                    if(!game.Bay.Door.Aim(ray)) return CrewAnswer.Reach;
                    game.Bay.Door.Toggle();
                    return Now(game.Bay.Door.Open==r.Open);
                case CrewAsk.Cargo:
                    if(game.Bay.CargoDoor is not CargoDoor hold) return CrewAnswer.Unfit;
                    if(hold.Open==r.Open) return CrewAnswer.Done;
                    if(!hold.Aim(ray)) return CrewAnswer.Reach;
                    hold.Toggle();
                    return Now(hold.Open==r.Open);
                case CrewAsk.Wet:
                    if(game.joinery.WetOpen==r.Open) return CrewAnswer.Done;
                    if(!game.joinery.AimWet(ray)) return CrewAnswer.Reach;
                    game.joinery.SetWet(r.Open);
                    return Now(game.joinery.WetOpen==r.Open);
                case CrewAsk.Habit:
                    if(game.ManualDoors) return CrewAnswer.Blocked;
                    var door=(ShipAir.Control)r.Slot;
                    if(!(door switch
                    {
                        ShipAir.Control.Hatch=>game.CrewHatchAim(ray,suit.Outside),
                        ShipAir.Control.Ramp=>game.Skylight?.Aim(ray)??game.CargoRamp?.Aim(ray)??false,
                        ShipAir.Control.Engineering=>!suit.Outside && game.Bay.Door.Aim(ray),
                        ShipAir.Control.Cargo=>!suit.Outside && game.Bay.CargoDoor?.Aim(ray)==true,
                        _=>!suit.Outside && game.joinery.AimWet(ray)
                    })) return CrewAnswer.Reach;
                    game.SetHabit(door,r.Open);
                    return CrewAnswer.Done;
                case CrewAsk.Fitting:
                    if(r.Slot>=game.joinery.FittingCount) return CrewAnswer.Unfit;
                    if(game.joinery.FittingOpen(r.Slot)==r.Open) return CrewAnswer.Done;
                    if(!game.joinery.RequestFitting(ray,r.Slot,r.Open)) return CrewAnswer.Reach;
                    return Now(game.joinery.FittingOpen(r.Slot)==r.Open);
                case CrewAsk.Circuit:
                    if(game.systems.IsOn(r.Fixture)==r.Open) return CrewAnswer.Done;
                    if(game.systems.Target(ray.origin,ray.direction)!=r.Fixture) return CrewAnswer.Reach;
                    game.systems.Toggle(r.Fixture);
                    return Now(game.systems.IsOn(r.Fixture)==r.Open);
                default:
                    // The shower and the lamps of a room have three settings and so
                    // no single end state. The water moves only from the one the asker saw.
                    if(r.Fixture is not ("Shower temperature" or TouchBoard.Room) && game.systems.IsOn(r.Fixture)==r.Open) return CrewAnswer.Done;
                    if(((game.systems.Plumbing^r.Seen)&CabinSystems.ValveMask(r.Fixture))!=0) return CrewAnswer.Stale;
                    if(game.systems.Target(ray.origin,ray.direction)!=r.Fixture) return CrewAnswer.Reach;
                    game.systems.Toggle(r.Fixture);
                    return CrewAnswer.Done;
            }
        }
    }
}

using UnityEngine;

namespace Heliopause
{
    public sealed partial class CrewSession
    {
        public CargoRamp VisitingRamp => Visiting?display?.GuestRamp:null;
        public bool VisitingLocked => Visiting && Find(Me.Aboard)?.Frame.DoorsLocked==true;
        public bool VisitingRampRequested => Visiting && Find(Me.Aboard)?.Frame.RampRequested==true;

        // Only guests on this deck occupy its moving parts. A pilot's feet
        // on a different ship are in a different coordinate system.
        public bool RampBlocked => OccupiedRamp(false);
        public bool RampSweepBlocked => OccupiedRamp(true);

        bool OccupiedRamp(bool lowering)
        {
            if(!Active || Visiting || game.CargoRamp==null) return false;
            foreach(var p in Pilots)
                if(Guest(p,Me) && (lowering ? game.CargoRamp.BlocksLowering(p.Frame.Feet) :
                    game.CargoRamp.Blocked(p.Frame.Feet))) return true;
            return false;
        }

        public bool HatchBlocked
        {
            get
            {
                if(!Active || Visiting) return false;
                foreach(var p in Pilots)
                    if(Guest(p,Me) && game.InHatch(p.Frame.Feet)) return true;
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

        static bool IsControl(Kind kind) => kind is Kind.Gate or Kind.Hatch or Kind.Bay or Kind.Cargo or
            Kind.Wet or Kind.Fixture or Kind.Fitting or Kind.Circuit;

        static bool GuestCircuit(string circuit) => circuit is "Forward hob" or "Aft hob" or "Reading";

        internal string CabinControl(bool click)
        {
            if(!Visiting || game.Outside || game.Seat!=Expedition.Station.Walking || game.ChangingSeat) return null;
            var eye=game.eyes.transform;
            var part=game.joinery.GuestTarget(new Ray(eye.position,eye.forward),out int slot,out bool open);
            if(part!=null)
            {
                if(click) RequestControl(slot<0?Kind.Wet:Kind.Fitting,slot:slot,open:open);
                return part;
            }
            var fixture=game.systems.Target(eye.position,eye.forward);
            bool circuit=GuestCircuit(fixture);
            if(!circuit && CabinSystems.ValveMask(fixture)==0) return null;
            if(click) RequestControl(circuit?Kind.Circuit:Kind.Fixture,fixture,open:!game.systems.IsOn(fixture));
            return game.systems.Describe(fixture);
        }

        public bool RequestRamp() => RequestControl(Kind.Gate);
        public bool RequestEngineeringDoor() => RequestControl(Kind.Bay);
        public bool RequestCargoDoor() => RequestControl(Kind.Cargo);

        bool RequestControl(Kind kind,string fixture=null,int slot=0,bool open=false)
        {
            if(!Visiting || game.Seat!=Expedition.Station.Walking || game.ChangingSeat) return false;
            var captain=Find(Me.Aboard);
            if(!Guest(Me,captain)) return false;
            var eye=game.eyes.transform;
            var ray=new Ray(eye.position,eye.forward);
            if(kind is Kind.Hatch or Kind.Gate && captain.Frame.DoorsLocked) return false;
            if(kind==Kind.Gate && (!captain.Frame.RampRequested && !FreightLanded && !CargoRamp.Airborne(game) ||
                VisitingRamp?.Aim(ray)!=true)) return false;
            if(kind==Kind.Hatch && !game.CrewHatchAim(ray,game.Outside)) return false;
            if(kind==Kind.Bay && (game.Outside || !game.Bay.Door.Aim(ray))) return false;
            if(kind==Kind.Cargo && (game.Outside || !captain.Sounder || game.Bay.CargoDoor?.Aim(ray)!=true)) return false;
            // Doors use a desired end state. A fixture is conditional on the
            // state the guest saw, including the three shower temperatures.
            Record(Me,game.CaptureShip());
            var request=new Packet { Kind=kind,Peer=LocalPeer,Aboard=Me.Aboard,Eye=eye.position,
                Slot=slot,Fixture=fixture,Plumbing=captain.Frame.Plumbing,
                Open=kind switch { Kind.Gate=>!captain.Frame.RampRequested,
                    Kind.Hatch=>!captain.Frame.HatchOpen, Kind.Bay=>!captain.Frame.BayOpen,
                    Kind.Cargo=>!captain.Frame.CargoDoorOpen, Kind.Wet=>!captain.Frame.WetOpen, _=>open } };
            if(IsHost) return Access(Me,request);
            Pose();
            Send(0,request);
            return true;
        }

        bool Access(CrewPilot actor,Packet request)
        {
            var captain=Find(request.Aboard);
            if(!Guest(actor,captain) || actor.Frame.Seated || !IsHost && captain!=Me) return true;
            ref var suit=ref actor.Frame;
            // Only eye height and head bob come from the request. Recreate
            // the look direction from the pose received on this connection.
            var offset=Quaternion.Inverse(suit.Facing)*(request.Eye-suit.Feet);
            if(!(offset.y is >=.85f and <=1.85f && offset.x*offset.x+offset.z*offset.z<=.32f*.32f))
                return true;
            if(request.Kind is Kind.Gate or Kind.Hatch)
            {
                if(captain.Frame.DoorsLocked || request.Open && !captain.Frame.Landed &&
                   (request.Kind==Kind.Hatch || captain.Frame.Afloat || captain.Frame.InTransfer)) return true;
            }
            else if(suit.Outside) return true;
            if(request.Kind is Kind.Gate or Kind.Cargo && !captain.Sounder) return true;
            if(request.Kind==Kind.Fitting && (uint)request.Slot>=game.joinery.FittingCount) return true;
            if(request.Kind==Kind.Circuit && !GuestCircuit(request.Fixture)) return true;
            int valve=CabinSystems.ValveMask(request.Fixture);
            if(request.Kind==Kind.Fixture && (valve==0 ||
                !CabinSystems.ValidPlumbing(request.Plumbing))) return true;
            if(request.Kind==Kind.Hatch && !CrewParty.Can(Pilots,actor.Peer,CrewAction.Hatch,captain.Peer)) return true;
            if(captain!=Me)
            {
                Send(captain.Peer,CurrentRoster());
                Send(captain.Peer,new Packet { Kind=request.Kind,Peer=actor.Peer,Aboard=captain.Peer,
                    Eye=request.Eye,Open=request.Open,Slot=request.Slot,
                    Fixture=request.Kind is Kind.Fixture or Kind.Circuit?request.Fixture:null,
                    Plumbing=request.Plumbing });
                return true;
            }
            var ray=new Ray(request.Eye,suit.Facing*Quaternion.Euler(suit.Pitch,0,0)*Vector3.forward);
            if(request.Kind==Kind.Hatch)
            {
                if(game.CrewHatchAim(ray,suit.Outside)) game.CrewHatch(request.Open);
            }
            else if(request.Kind==Kind.Gate)
            {
                if(!game.DoorsLocked && game.RampRequested!=request.Open &&
                    game.CargoRamp?.Aim(ray)==true)
                    game.ToggleCargoRamp();
            }
            else if(request.Kind==Kind.Bay && game.Bay.Door.Open!=request.Open && game.Bay.Door.Aim(ray))
                game.Bay.Door.Toggle();
            else if(request.Kind==Kind.Cargo && game.Bay.CargoDoor is CargoDoor door &&
                door.Open!=request.Open && door.Aim(ray))
                door.Toggle();
            else if(request.Kind==Kind.Wet && game.joinery.AimWet(ray))
                game.joinery.SetWet(request.Open);
            else if(request.Kind==Kind.Fitting)
                game.joinery.RequestFitting(ray,request.Slot,request.Open);
            else if(request.Kind==Kind.Circuit && game.systems.IsOn(request.Fixture)!=request.Open &&
                game.systems.Target(ray.origin,ray.direction)==request.Fixture)
                game.systems.Toggle(request.Fixture);
            else if(request.Kind==Kind.Fixture && ((game.systems.Plumbing^request.Plumbing)&valve)==0 &&
                game.systems.Target(ray.origin,ray.direction)==request.Fixture)
                game.systems.Toggle(request.Fixture);
            sendAt=0;
            return true;
        }
    }
}

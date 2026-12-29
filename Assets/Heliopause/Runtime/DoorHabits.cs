using UnityEngine;
using Control=Heliopause.ShipAir.Control;

namespace Heliopause
{
    // A door stays as it was left, on the ground, in the air and in space. Each has
    // a setting of its own at its plate: set to close behind whoever goes through,
    // it waits until somebody has been in it and nobody is any more.
    public sealed partial class Expedition
    {
        // As long as the doors of homes wait.
        internal const float Linger=1.6f;
        internal const int Doors=5;
        // One bit for each control, none from the start. On a visit those of that ship.
        internal int Closers { get; private set; }
        internal bool ClosesBehind(Control door) => (Closers&1<<(int)door)!=0;
        readonly float[] clear=new float[Doors];
        int used;
        // The door whose plate or opening the eye rests on.
        Control? doorAimed;

        string Habit(Control door)
        {
            doorAimed=door;
            return ClosesBehind(door) ? "     F   Close behind me" : "     F   Stay open";
        }

        void TurnHabit(Control door)
        {
            bool closes=!ClosesBehind(door);
            if(Crew.Visiting) Crew.RequestHabit(door);
            else SetHabit(door,closes);
            SwitchSound(closes);
        }

        internal void SetHabit(Control door,bool closes)
        {
            int bit=1<<(int)door;
            Closers=closes ? Closers|bit : Closers&~bit;
            used&=~bit;
        }

        void CloseBehind(float dt)
        {
            // A passenger on their last air cannot wait for someone to notice.
            if(InOrbit && (open || RampRequested) && Crew.PassengerLowOnAir)
            {
                if(open && !Occupied(Control.Hatch)) Close(Control.Hatch);
                if(RampRequested && !Occupied(Control.Ramp)) Close(Control.Ramp);
            }
            for(int i=0;i<Doors;i++)
            {
                var door=(Control)i;
                int bit=1<<i;
                if(!ClosesBehind(door) || !Stands(door)) { used&=~bit; continue; }
                if(Occupied(door)) { used|=bit; clear[i]=0; continue; }
                if((used&bit)==0 || (clear[i]+=dt)<Linger) continue;
                used&=~bit;
                Close(door);
            }
        }

        bool Stands(Control door) => door switch
        {
            Control.Hatch=>open && slide==1,
            // The van has a window in her roof in place of a ramp.
            Control.Ramp=>CargoRamp!=null ? RampRequested && CargoRamp.Open : Skylight is { Open:true, Aperture:1 },
            Control.Engineering=>Bay.Door is { Open:true, Progress:1 },
            Control.Cargo=>Bay.CargoDoor is { Open:true, Progress:1 },
            _=>joinery.WetOpen && joinery.WetProgress==1
        };

        // Whoever is outside in flight still has to come back in.
        bool Occupied(Control door) => door switch
        {
            Control.Hatch=>HatchBlocked || steps.OnOuterStair(transform.position) || AwayAloft,
            Control.Ramp=>CargoRamp!=null ? RampBlocked || AwayAloft : RoofBlocked,
            Control.Engineering=>Bay.Door.Occupied,
            Control.Cargo=>Bay.CargoDoor.Occupied,
            _=>Seat==Station.Walking && joinery.BlocksWet(transform.position,0) || Crew?.WetDoorBlocked(0)==true
        };
        bool AwayAloft => Aloft && (Outside || Crew?.Overside==true);

        void Close(Control door)
        {
            switch(door)
            {
                case Control.Hatch: RequestHatch(false); break;
                case Control.Ramp: if(CargoRamp!=null) RampRequested=false; else Skylight.Set(false); break;
                case Control.Engineering: Bay.Door.Toggle(); break;
                case Control.Cargo: Bay.CargoDoor.Toggle(); break;
                default: joinery.SetWet(false); break;
            }
        }

        // Too little outside to hold the air in the ship.
        internal bool Thin => AmbientPressure<60;
        string DoorsStand => SideHatchOpen ? RampUnsealed ? "Hatch and stern open" : "Hatch open" : "Stern open";

        // Said once for each time the doors stand open, on the ground or on the way up.
        bool spilled;
        void Spill()
        {
            if(!DoorOpen) spilled=false;
            else if(!spilled && Thin)
            {
                spilled=true;
                Notify(DoorsStand+". The air goes out.",6);
            }
        }

        // An inner door with an open ship behind it.
        internal string Leeway(Control control)
        {
            if(!Thin) return "";
            foreach(var door in ObservedHull.Air.Doors)
                if(door.Control==control && door.B is ShipAir.Room other && Atmosphere.Exposed(door.A)!=Atmosphere.Exposed(other) &&
                    Presses(Atmosphere.Exposed(door.A) ? other : door.A)) return "     The air goes out";
            return "";
        }

        // One outer and one inner door make a lock. Opening to space shuts the inner
        // one first, or the whole ship would lose its air, and the plate says so.
        bool Locks(ShipAir.Room room) => Presses(room) &&
            (room!=ShipAir.Room.Cabin && Bay.CargoDoor?.Open==true || room==ShipAir.Room.Engineering && Bay.Door.Open);
    }
}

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

        // On the ceiling the pilot may be unable to cross the helm partition.
        // Its frame is within reach even when the pilot blocks the sliding leaf.
        bool HelmBrace => Hull==ShipType.Swift && steps.Overturned && !Outside && NeedsService;
        internal bool MarkHelmDoor => HelmBrace && AirRoom==ShipAir.Room.Cabin;
        bool BraceTarget => focus is (Use.Hatch or Use.Earth or Use.ClimbOut) || focus==Use.BayDoor && HelmBrace;

        bool SwiftDoorAim => focus==Use.Hatch && Hull==ShipType.Swift && !Crew.Visiting;
        string doorResult;
        float doorResultUntil;
        void DoorResult(string result)
        {
            doorResult=result;
            doorResultUntil=Time.time+4;
        }

        // Read the live opening even during the reply. Opening the door can
        // pull a foam patch off the rim again.
        internal string DoorSealHint
        {
            get
            {
                if(!SwiftDoorAim) return null;
                string reply=Time.time<doorResultUntil ? doorResult+" · " : "";
                if(Bent(Hull.Entry.Z)) return reply+(SideHatchOpen ?
                    "Bent seal · Close before foaming" : "Seal lost · Foam the door seal");
                if(DoorTorn) return reply+(SideHatchOpen ?
                    "Door torn · Close before foaming" : "Door torn · Foam the tear");
                if(SideHatchOpen) return reply.Length==0 ? null : reply+"Door open";
                return reply+(damage.CanSeal ? "Door sealed" : "Door sealed · Hull still leaks");
            }
        }

        bool homeDoor;
        internal bool DoorChoices => !Build.Active && Inventory.OnFoot(this) &&
            (doorAimed.HasValue && !ManualDoors || homeDoor && focus==Use.Home);
        internal bool DoorAutomatic => doorAimed is Control door ? ClosesBehind(door) :
            homeView.Site.Parts.TryGetValue(homeKey,out var part) && part.Is(HomePart.AutoClose);
        internal string DoorVerb => doorAimed switch
        {
            Control.WetRoom=>joinery.WetOpen?"Close":"Open",
            Control.Engineering=>Bay.Door.Open?"Close":"Open",
            Control.Cargo=>Bay.CargoDoor.Open?"Close":"Open",
            Control.Ramp when focus==Use.Roof=>(Skylight.Open?"Close":"Open")+(Power.Live?"":" by hand"),
            Control.Ramp=>ObservedRamp is SternGate ramp && ramp.Moving?"Reverse ramp":
                (Crew.Visiting?ObservedRamp.Open:RampRequested)?"Raise ramp":"Lower ramp",
            Control.Hatch=>open?"Close":!Aloft && !steps.CanOpen?"Lower steps":"Open",
            _=>homeView.Site.Parts.TryGetValue(homeKey,out var part) && part.Is(HomePart.Open)?"Close":"Open"
        };

        enum Alternative { None, Automatic, Brace, Winch, Shelf, Recover, Fill, Lash, Unlash, TakeIn, Cooler, Storage, Draw, Tip }
        Alternative second,third;
        object actionTarget;
        int actionSlot;
        string usual,otherLabel;
        internal bool ActionChoices => PlantChoices || !Build.Active && Inventory.OnFoot(this) && focus!=Use.Return && second!=Alternative.None;
        internal int ActionCount => PlantChoices || third==Alternative.None?2:3;
        internal bool RepairOffered => second==Alternative.Brace || third==Alternative.Brace;
        internal int ActionSign(int index) =>
            ActionCount==2 && (focus==Use.Home && !homeDoor || second==Alternative.Fill) ? 7+index :
            index==0 ? DoorChoices?3:5 :
            (index==1?second:third) switch { Alternative.Automatic=>4, Alternative.Brace=>6, _=>5 };
        internal string ActionLabel(int index) => PlantChoices ? (index==0?PlantVerb:PlantOther) :
            index==0 ? usual : (index==1?second:third) switch
        {
            Alternative.Automatic=>DoorAutomatic?"Auto-close off":"Auto-close on",
            Alternative.Brace=>"Brace frame",
            Alternative.Winch when actionTarget is Vehicle v=>(v.Here?"Winch ":"Recover ")+v.Spec.Callsign,
            Alternative.Shelf=>"Open shelf",
            Alternative.Recover=>"Recover gear",
            Alternative.Fill=>"Put your ore in",
            Alternative.Lash=>"Lash down",
            Alternative.Unlash=>"Undo strap",
            Alternative.TakeIn=>"Take in boxes",
            _=>otherLabel
        };

        void OfferAction(Alternative option,string verb,object target=null,int slot=0,string label=null)
        {
            if(second==Alternative.None) second=option;
            else third=option;
            usual=verb;
            otherLabel=label;
            actionTarget=target;
            actionSlot=slot;
        }

        // Keep the same object, hanger or sling row and the same choices until release.
        (Control?, HomeField.View, ushort, Use, object, int, Alternative, Alternative, string) heldAction;
        bool ActionUse(Hands keys,bool click)
        {
            if(DoorChoices) OfferAction(Alternative.Automatic,DoorVerb);
            if(BraceTarget && !Crew.Visiting && NeedsService && Prompt.Contains("E   "))
                OfferAction(Alternative.Brace,doorAimed.HasValue?DoorVerb:focus==Use.ClimbOut?"Climb out":open?"Close":"Open");
            if(focus==Use.Stern && doorAimed.HasValue && Winched is Vehicle stray && Prompt.Contains("E   "))
                OfferAction(Alternative.Winch,DoorVerb,stray);
            if(!ActionChoices && !keys.ActionPending && !keys.ActionReleased) return click;
            ushort key=focus!=Use.Home?(ushort)0:homeDoor?homeKey:homeFitting;
            var target=(doorAimed,focus==Use.Home?homeView:null,key,focus,actionTarget,actionSlot,second,third,usual);
            if(keys.ActionPending || keys.ActionReleased)
            {
                if(!ActionChoices || !heldAction.Equals(target))
                {
                    keys.CancelAction();
                    return false;
                }
                if(!keys.ActionReleased) return false;
                if(keys.ActionChoice<=0) return keys.ActionChoice==0;
                switch(keys.ActionChoice==1?second:third)
                {
                    case Alternative.Automatic:
                        if(doorAimed is Control door) TurnHabit(door);
                        else HandleHome(HomePart.AutoClose);
                        break;
                    case Alternative.Brace: BraceFrame(); break;
                    case Alternative.Winch: Winch(); break;
                    case Alternative.Recover:
                    case Alternative.Shelf: OpenShelf(); break;
                    case Alternative.Cooler: HandleHome(cooler:true); break;
                    case Alternative.Storage: OpenLocker(homeView.Site,homeFitting); break;
                    case Alternative.Draw: TransferOil(homeView.Site.Fittings[homeFitting],true); break;
                    case Alternative.Tip:
                    case Alternative.Fill: HandleBox(); break;
                    case Alternative.Lash:
                    case Alternative.Unlash: Lash(); break;
                    case Alternative.TakeIn: SlingAll(); break;
                }
                return false;
            }
            if(!ActionChoices || !keys.Down(Act.Use) || !keys.Held(Act.Use)) return click;
            heldAction=target;
            // A plain hold opens the door. Auto-close is still on the wheel.
            bool defaultOpen=second==Alternative.Automatic && third==Alternative.None && usual=="Open" &&
                (homeDoor || ObservedHull==ShipType.Swift && !Aloft);
            keys.BeginAction(defaultOpen);
            return false;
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

        internal bool ManualDoors => ObservedHull==ShipType.Swift && !Power.Live;
        bool handHatch;
        float doorKJ;

        // A power cut stops a motor mid-stroke. A fresh pull on the door
        // disengages it for one slow stroke, including an emergency release.
        internal float DoorTravel(float at,float goal,float dt,float duration,bool hand)
        {
            if(at==goal) return at;
            float remaining=Mathf.Abs(goal-at)*duration;
            float seconds=DoorSeconds(dt,hand,remaining);
            return seconds>=remaining ? goal : Mathf.MoveTowards(at,goal,seconds/duration);
        }

        internal float DoorSeconds(float dt,bool hand,float remaining=float.PositiveInfinity)
        {
            if(ManualDoors) return hand ? dt/3 : 0;
            if(Hull==ShipType.Swift) doorKJ+=.35f*Mathf.Min(dt,remaining);
            return dt;
        }

        // Steps and leaves run on frame time, while the pack can tick in warp.
        float DoorServices(float elapsed)
        {
            if(Hull!=ShipType.Swift || elapsed<=0) return 0;
            float load=doorKJ/elapsed;
            doorKJ=0;
            return Power.Live ? load+(Closers!=0 ? .005f : 0) : 0;
        }

        void CloseBehind(float dt)
        {
            // A passenger on their last air cannot wait for someone to notice.
            if(InOrbit && (SideHatchOpen || RampRequested) && Crew.PassengerLowOnAir)
            {
                if(SideHatchOpen && !Occupied(Control.Hatch))
                {
                    Close(Control.Hatch);
                    if(ManualDoors) handHatch=true;
                }
                if(RampRequested && !Occupied(Control.Ramp)) Close(Control.Ramp);
            }
            // Keep the passenger emergency release above, forget stale passages.
            if(ManualDoors) { used=0; return; }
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
            Control.Ramp=>CargoRamp!=null ? RampRequested && CargoRamp.Open : Power.Live && Skylight is { Open:true, Aperture:1 },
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

        // An inner door with an open ship behind it.
        internal string Leeway(Control control)
        {
            if(!Thin) return "";
            foreach(var door in ObservedHull.Air.Doors)
                if(door.Control==control && door.B is ShipAir.Room other && Atmosphere.Exposed(door.A)!=Atmosphere.Exposed(other) &&
                    Presses(Atmosphere.Exposed(door.A) ? other : door.A)) return "     The air goes out";
            return "";
        }

        bool ShutsWorkshop(ShipAir.Room room) => room==ShipAir.Room.Engineering && ObservedHull!=ShipType.Heron && Bay.Door.Open;
        bool Locks(ShipAir.Room room) => Presses(room) &&
            (room!=ShipAir.Room.Cabin && Bay.CargoDoor?.Open==true || ShutsWorkshop(room));
    }
}

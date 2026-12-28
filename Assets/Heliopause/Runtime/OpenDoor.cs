using UnityEngine;
using UnityEngine.Rendering;
using Rail=Heliopause.Lifeline.Rail;
using Room=Heliopause.ShipAir.Room;

namespace Heliopause
{
    // A door opens wherever the ship is and whatever it does. It says once what
    // that will cost, and then it costs that. In space a valve lets the air go
    // first while the steps unfold. A second press does not wait, and then what
    // is left of the air takes everything loose with it.
    public sealed partial class Expedition
    {
        // The equalizing valve, as a share of the open hatch. Seven seconds.
        internal const float Bleed=.17f;
        internal const float Vacuum=2.5f, LeastAir=210;
        internal Spacewalk Walk { get; private set; }
        internal float Heading => yaw;
        internal float Gaze => pitch;
        // Off the ground. The deck has an edge, and past it is space, air or water.
        internal bool Aloft => InOrbit || Hovering || WaterSite;
        // Air leaving through an open door, one at its worst.
        internal float Outrush { get; private set; }
        public bool Venting => venting!=0;
        // Once a pilot has chosen not to wait, the valve shuts and the door does the rest.
        internal bool Bleeding => Crew?.Visiting==true ? Drains(ObservedHull.Air.Entry) || Drains(Room.Cargo) : (venting&~impatient)!=0;
        internal bool Vents(Room room) => (venting&1<<(int)room)!=0;
        internal bool Bleeds(Room room) => (venting&~impatient&1<<(int)room)!=0;
        // A passenger is not told about the valve. Air that leaves with every door shut says it.
        bool Drains(Room room) => Aloft && Atmosphere.Exposed(room) && !DoorOpen && !(room==Room.Cargo && ObservedHull.Air.Airy);
        // Air that the outside would take, or push in. Near the ground it is only a draught.
        internal bool Presses(Room room) => Mathf.Abs(Atmosphere.Pressure(room)-AmbientPressure)>=Mathf.Max(Vacuum,.08f*AmbientPressure);
        // One bit for each room, because the hatch and the stern can both be on their way.
        int venting, impatient, byHand;
        bool spaceSteps, manned, homeward;
        OutrushMist mist;

        // The steps swing out of the hatch before it opens, and stay out until
        // it has closed again.
        internal bool SpaceSteps => Aloft && spaceSteps;

        // Somebody is outside in orbit. The drives must not touch them. One who chose
        // to be left behind no longer counts.
        public bool CrewOutside => InOrbit && (Outside && Seat==Station.Walking && !Walk.Left || Crew?.Overside==true);

        // Seconds until the ship meets the air on the way it is falling now. Between two
        // worlds, or on a path that never closes, there is none.
        internal float UntilAir => !InOrbit ? 0 : Path.OrbitSafe || VerticalSpeed>=0 ? float.PositiveInfinity :
            Mathf.Max(0,(Altitude-Squall.TopFor(Path.World))/-VerticalSpeed);
        internal const float Fetched=60;

        // What opening costs here and now. Never a no.
        internal string Price(Room room)
        {
            bool airless=Presses(room) && AmbientPressure<60;
            if(Route.Active) return "Everything loose goes out";
            if(airless && Crew?.Visiting!=true && !Venting && SuitSeconds<LeastAir) return $"Only {Avionics.TimeLeft(SuitSeconds)} of suit air";
            if(InOrbit && UntilAir<1.5f*Fetched) return "The air goes out. Falling into the wind";
            if(airless) return "The air goes out";
            if(Afloat) return "Open water outside";
            return Ram>=1 ? "The wind will bend it" : Ram>.08f ? "Hard wind outside" : "";
        }

        // The same two presses open the side hatch or, in the hold, the stern.
        // Only the captain may choose not to wait. It would throw out whoever is near.
        internal string SpacePrompt(Room room)
        {
            if(Crew.Visiting && Drains(room)) return $"Venting   {Atmosphere.Pressure(room):0} kPa     Opens when the air is out";
            if(Vents(room)) return Presses(room) ? $"Venting   {Atmosphere.Pressure(room):0} kPa     E   Open now and hold on" : "Steps unfolding";
            var price=Price(room);
            return (room==Room.Cargo ? "E   Open the stern" : "E   Open the hatch")+(price.Length>0 ? "     "+price : "");
        }

        // By the side door unless a room is named.
        internal bool OpenToSpace(Room? which=null)
        {
            var room=which??Hull.Air.Entry;
            if(room==Room.Cargo ? RampRequested : open) return true;
            int bit=1<<(int)room;
            if(Vents(room))
            {
                if(!Presses(room)) return true;
                impatient|=bit;
                Notify("Opening with air inside. Hold Ctrl to brace.",5);
                return true;
            }
            bool standing=Seat==Station.Walking;
            venting|=bit;
            impatient&=~bit;
            byHand=standing ? byHand|bit : byHand&~bit;
            if(InOrbit && weather.Contact) weather.Contact.Cook();
            spaceSteps|=room!=Room.Cargo;
            if(!Presses(room)) return true;
            // Only the hold has to be empty, or the hauler's lock. The rest of the ship keeps its air.
            if(room!=Room.Cabin && Bay.CargoDoor is { Open:true } gate) gate.Toggle();
            if(room==Room.Engineering && Bay.Door.Open) Bay.Door.Toggle();
            Notify("Letting the air out."+(InOrbit && !Route.Active ? " The line clips on by itself." : "")+(standing ? " Step back to cancel." : ""),6);
            return true;
        }

        // What leaves by the stern. The leaf falls away from its frame on a hinge,
        // so the gap is a crack for the first two seconds and then all there is.
        float SternDraught => ObservedRamp is not SternGate ramp ? 0 :
            Aloft ? Mathf.Pow(ramp.Aperture,4) : ramp.Aperture;

        // For the helm, in the words of its own displays.
        internal string OpenDoors => SideHatchOpen ? RampUnsealed ? "HATCH AND STERN OPEN" : "HATCH OPEN" : RampUnsealed ? "STERN OPEN" : null;

        // Cut anything that could leave a person behind.
        void Safe()
        {
            if(Route.Assisting) Route.CancelAssist(this);
            Warp=1;
            Holding=Leveling=Cruising=false;
        }

        const string DrivesLocked="DRIVES LOCKED   CREW OUTSIDE";

        // Drives and time come to rest before anyone is over the sill, also while
        // the captain reads the map or has left the chair with cruise on. Every
        // key that would move the ship then says why it does not.
        void Guard(Hands k)
        {
            if(!CrewOutside) return;
            if(Cruising || Warp!=1 || Holding || Leveling || Route.Assisting)
            {
                Safe();
                Notify("Drives safe. Crew outside.");
            }
            if(k?.Grabbed==true) Notify(DrivesLocked);
        }

        // Nobody but the pilot themselves is out there, so it is theirs to decide.
        // The first press names the lock, the second sends the ship on without them.
        float sentOff=float.NegativeInfinity;
        internal bool SendOn()
        {
            if(!InOrbit || Route.Active || !Outside || Seat!=Station.Walking || Walk.Left || Crew?.Visiting==true) return false;
            if(Crew?.Overside==true) { Notify(DrivesLocked); return false; }
            if(!Powered) { Notify("The engines are off. The ship stays."); return false; }
            if(Time.time>sentOff)
            {
                sentOff=Time.time+6;
                Notify("Drives locked while you are outside.     Z again   The ship leaves without you",6);
                return false;
            }
            sentOff=float.NegativeInfinity;
            Walk.StayBehind();
            Holding=Leveling=false;
            Cruising=true;
            cruiseSpeed=CourseSpeed+Mathf.Max(60,.02f*CourseSpeed);
            Notify("The line is off. The ship flies on.     E   Emergency return",6);
            return true;
        }

        void TickSpaceDoor(float dt)
        {
            if(SideHatchOpen)
            {
                spaceSteps=Aloft;
                venting&=~(1<<(int)Hull.Air.Entry);
            }
            Release(Hull.Air.Entry);
            Release(Room.Cargo);
            if(spaceSteps && !SideHatchOpen && !Outside && !Vents(Hull.Air.Entry)) spaceSteps=false;
            // Whoever comes back in, on foot or on the line, has it shut behind them.
            if(Aloft && open && Outside) boarding=true;
            if(CrewOutside && UntilAir<Fetched) Notify("Falling into the air. The line brings everyone in.",1);
            Homeward();
            Blow(dt);
            Slide(dt);

            // The door follows its valve, unless whoever turned it walks away.
            void Release(Room room)
            {
                if(!Vents(room)) return;
                bool aft=room==Room.Cargo;
                int bit=1<<(int)room;
                float away=aft ? transform.position.z-CargoRamp.Switch :
                    Mathf.Abs(transform.position.z-Hull.Entry.Z)+Mathf.Max(0,Hull.Entry.Seal-1.47f-transform.position.x*Hull.Entry.Out);
                bool alone=Crew?.Active!=true;
                if((byHand&bit)!=0 && alone && !Outside && away>3.4f && Presses(room))
                {
                    venting&=~bit;
                    Notify((aft ? "Stern" : "Hatch")+" stays shut. Air coming back.");
                }
                else if(((impatient&bit)!=0 || !Presses(room)) &&
                    (aft ? !CargoRamp.BlocksLowering(transform.position) && Crew?.RampSweepBlocked!=true : steps.CanOpen))
                {
                    venting&=~bit;
                    doorsLocked=false;
                    if(aft) RampRequested=true;
                    else RequestHatch(true);
                }
            }
        }

        // The last one in has every door shut behind them. So has anyone who is
        // breathing the end of their suit air in an open ship, asked for or not.
        void Homeward()
        {
            bool away=CrewOutside, gasping=!away && (OnSuit && Walk.AirLeft<Spacewalk.Recall || Crew?.Gasping==true);
            if(InOrbit && (manned && !away && !Walk.Left || gasping && (open || RampRequested))) homeward=true;
            manned=away;
            if(!InOrbit || away || !open && !RampRequested) homeward=false;
            if(!homeward) return;
            if(open && !HatchBlocked) RequestHatch(false);
            if(RampRequested && !RampBlocked) RampRequested=false;
        }

        // Pressure falls to nothing in a second or two, and in flight the stream tears
        // at the opening. Anyone near is dragged at it, and a crouch with a hand on the
        // rail holds. When a warp takes hold, the whole room goes the same way.
        void Blow(float dt)
        {
            Outrush=0;
            var pull=Vector3.zero;
            if(DoorOpen && Aloft && Model)
            {
                Undertow(dt);
                var side=ObservedHull.Entry;
                Consider(ObservedHull.Air.Entry,HatchAperture,new(side.Seal*side.Out,1,side.Z),ObservedHull.Side.Out,Rail.Hatch);
                Consider(Room.Cargo,SternDraught,new(0,1.2f,ObservedHull.Aft.Sill.z),Vector3.back,Rail.Stern);
            }
            else Becalm();
            // Anywhere else on the hull the stream has them to itself.
            if(pull==Vector3.zero && Aloft && !InOrbit && Outside && Ram>=.02f && Seat==Station.Walking && !ChangingSeat && !Walk.Floating && !Fall.Active)
                pull=(Quaternion.Inverse(Rotation)*(weather.Airflow.Wind-Local.Velocity)).normalized*(26*Ram);
            Feet.Draught=pull;
            if(mist==null && Outrush<=.02f) return;
            if((mist??=new OutrushMist(weather.transform)).Tick(dt) || Outrush>.02f) return;
            mist.Dispose();
            mist=null;

            void Consider(Room room,float aperture,Vector3 mouth,Vector3 outward,Rail rail)
            {
                if(aperture<=0) return;
                float flow=aperture*Mathf.Clamp01((Atmosphere.Pressure(room)-AmbientPressure)/101.3f), ram=aperture*Ram;
                float half=room==Room.Cargo?1.7f:.75f, drawn=aperture*Mathf.Clamp01(undertow);
                // The field drags the last mist and dust out as well.
                float haze=Mathf.Max(flow,.35f*drawn);
                if(haze>=.004f)
                {
                    Outrush=Mathf.Max(Outrush,Mathf.Sqrt(haze));
                    (mist??=new OutrushMist(weather.transform)).Pour(mouth,outward,half,haze,dt);
                }
                if(haze<.004f && ram<.02f || Seat!=Station.Walking || ChangingSeat || Walk.Floating || Fall.Active) return;
                var chest=transform.position+Vector3.up;
                // Towards the nearest part of the opening a body fits through.
                var side=Vector3.Cross(Vector3.up,outward);
                var to=mouth+side*Mathf.Clamp(Vector3.Dot(chest-mouth,side),.45f-half,half-.45f)-chest;
                bool same=AirRoom==room || Outside && to.sqrMagnitude<9;
                if(!same) return;
                float left=Vector3.Dot(to,outward), far=to.sqrMagnitude;
                float near=1/(1+far/(room==Room.Cargo?9:4.5f)), close=1/(1+far/2.2f);
                // Straight at the opening from the side, then out through it.
                var pulled=(to*Mathf.Clamp01(left)+outward).normalized*(52*flow*near+(Outside ? 0 : 26*ram*close)+15*drawn);
                // Out on the treads there is nothing between them and the stream.
                if(Outside && ram>0) pulled+=((Quaternion.Inverse(Rotation)*(weather.Airflow.Wind-Local.Velocity)).normalized+.7f*outward).normalized*(26*ram);
                // The line holds at the sill, whatever pulls beyond it.
                if(drawn>0 && Walk.Holds(rail) && left<.75f)
                {
                    pulled=Vector3.ProjectOnPlane(pulled,outward);
                    Feet.Check(outward);
                }
                pull+=pulled;
            }
        }

        // The way back in ends here, standing.
        internal void Alight(Vector3 feet,float heading,float gaze)
        {
            Fall.End();
            Face(heading);
            pitch=Mathf.Clamp(gaze,-84,85);
            transform.SetPositionAndRotation(feet,Quaternion.Euler(0,yaw,0));
            eyes.transform.localPosition=new(0,Height,.11f);
            eyes.transform.localRotation=Quaternion.Euler(pitch,0,0);
            Feet.Reset();
            motor.enabled=true;
            // The hatch shuts behind whoever comes in, as it does on the ground.
            boarding=true;
            RefreshAir();
        }

        internal void Face(float heading) => yaw=Mathf.DeltaAngle(0,heading);

        internal void Rescue()
        {
            bool visiting=Crew?.Visiting==true;
            Recovery=1;
            EnterAisle(default,visiting);
            Notify("Emergency return to cabin");
        }
    }

    // Moist air freezes as it leaves. The crystals keep the speed they had and,
    // with nothing to slow them, glitter away from the ship until out of sight.
    internal sealed class OutrushMist : System.IDisposable
    {
        const int Limit=420;
        readonly Vector3[] at=new Vector3[Limit], speed=new Vector3[Limit], axis=new Vector3[Limit];
        readonly float[] size=new float[Limit], age=new float[Limit];
        readonly Matrix4x4[] poses=new Matrix4x4[Limit];
        readonly Transform deck;
        readonly Mesh flake;
        readonly Material frost;
        readonly System.Random random=new(4127);
        int head, live;
        float due;

        internal OutrushMist(Transform deck)
        {
            this.deck=deck;
            flake=new Mesh{name="Frost flake"};
            // A thin six-sided plate, lit on both faces.
            var points=new Vector3[14];
            var normals=new Vector3[14];
            var faces=new int[36];
            for(int side=0;side<2;side++)
            {
                int first=side*7;
                normals[first]=side==0?Vector3.up:Vector3.down;
                for(int i=0;i<6;i++)
                {
                    float a=i*Mathf.PI/3;
                    points[first+1+i]=new(Mathf.Cos(a),0,Mathf.Sin(a)*.7f);
                    normals[first+1+i]=normals[first];
                    int k=(side*6+i)*3, next=first+1+(i+1)%6;
                    faces[k]=first;
                    faces[k+1]=side==0?next:first+1+i;
                    faces[k+2]=side==0?first+1+i:next;
                }
            }
            flake.vertices=points;
            flake.normals=normals;
            flake.triangles=faces;
            frost=TrikeHose.Finish("Frozen breath",new Color(.86f,.93f,1),.1f,.82f);
            frost.enableInstancing=true;
        }

        float Any(float low,float high) => Mathf.Lerp(low,high,(float)random.NextDouble());

        internal void Pour(Vector3 mouth,Vector3 outward,float half,float flow,float dt)
        {
            due+=Mathf.Min(30,900*flow*dt);
            var side=Vector3.Cross(Vector3.up,outward);
            for(;due>=1;due--)
            {
                int i=head;
                head=(head+1)%Limit;
                live=Mathf.Min(Limit,live+1);
                at[i]=mouth+side*Any(-half,half)+Vector3.up*Any(-.95f,.95f)-outward*Any(0,1.2f);
                speed[i]=outward*Any(2.2f,11)*Mathf.Sqrt(flow+.05f)+side*Any(-1,1)+Vector3.up*Any(-1,1);
                axis[i]=new Vector3(Any(-1,1),Any(-1,1),Any(-1,1)).normalized;
                // Mostly dust. A few flakes large enough to flash as they turn.
                size[i]=Mathf.Lerp(.0014f,.0085f,Mathf.Pow((float)random.NextDouble(),5));
                age[i]=0;
            }
        }

        // False once the last of them is out of sight.
        internal bool Tick(float dt)
        {
            int count=0;
            for(int i=0;i<live;i++)
            {
                if((age[i]+=dt)>45) continue;
                at[i]+=speed[i]*dt;
                poses[count++]=deck.localToWorldMatrix*Matrix4x4.TRS(at[i],
                    Quaternion.AngleAxis(age[i]*(70+i%7*55),axis[i]),Vector3.one*size[i]);
            }
            if(count>0 && SystemInfo.supportsInstancing) Graphics.RenderMeshInstanced(new RenderParams(frost)
                { shadowCastingMode=ShadowCastingMode.Off, receiveShadows=true },flake,0,poses,count);
            return count>0;
        }

        public void Dispose()
        {
            Object.Destroy(flake);
            Object.Destroy(frost);
        }
    }
}

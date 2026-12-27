using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using Rail=Heliopause.Lifeline.Rail;
using Room=Heliopause.ShipAir.Room;

namespace Heliopause
{
    // Opening a door with nothing outside it. A valve in the hatch lets the air
    // go first while the steps unfold. A second press does not wait, and then
    // what is left of the air takes everything loose with it.
    public sealed partial class Expedition
    {
        // The equalizing valve, as a share of the open hatch. Seven seconds.
        internal const float Bleed=.17f;
        internal const float Vacuum=2.5f, LeastAir=210;
        internal Spacewalk Walk { get; private set; }
        internal float Heading => yaw;
        internal float Gaze => pitch;
        // Air leaving through an open door, one at its worst.
        internal float Outrush { get; private set; }
        public bool Venting { get; private set; }
        // Once a pilot has chosen not to wait, the valve shuts and the door does the rest.
        internal bool Bleeding => Crew?.Visiting==true ? Drains(Room.Cabin) || Drains(Room.Cargo) : Venting && !impatient;
        internal bool Vents(Room room) => Venting && venting==room;
        internal bool Bleeds(Room room) => Vents(room) && !impatient;
        // A passenger is not told about the valve. Air that leaves with every door shut says it.
        bool Drains(Room room) => InOrbit && Atmosphere.Exposed(room) && !DoorOpen;
        Room venting;
        bool impatient, spaceSteps, manned, homeward;
        OutrushMist mist;

        // The steps swing out of the hatch before it opens, and stay out until
        // it has closed again.
        internal bool SpaceSteps => InOrbit && spaceSteps;

        // Somebody is outside in orbit. The drives must not touch them.
        public bool CrewOutside => InOrbit && (Outside && Seat==Station.Walking || Crew?.Overside==true);

        // Seconds until the ship meets the air on the way it is falling now. Between two
        // worlds, or on a path that never closes, there is none and a door may open.
        internal float UntilAir => !InOrbit ? 0 : Path.OrbitSafe || VerticalSpeed>=0 ? float.PositiveInfinity :
            Mathf.Max(0,(Altitude-Squall.TopFor(Path.World))/-VerticalSpeed);
        internal const float Fetched=60;

        internal string HatchRefusal => !InOrbit || !Model ? "Land before opening the hatch" :
            Route.Active || Route.Assisting || Route.Waiting ? "Leave the warp sequence first" :
            UntilAir<1.5f*Fetched ? "Falling into the air. Climb first" :
            // Once the valve is open the suit is what everybody breathes from.
            !Crew.Visiting && !Venting && SuitSeconds<LeastAir ? "Let the suit refill first" : null;

        // The same two presses open the side hatch or, in the hold, the stern.
        // Only the captain may choose not to wait. It would throw out whoever is near.
        internal string SpacePrompt(Room room) => HatchRefusal ?? (Crew.Visiting && Drains(room)
            ? $"Venting   {Atmosphere.Pressure(room):0} kPa     Opens when the air is out" : Vents(room)
            ? $"Venting   {Atmosphere.Pressure(room):0} kPa     E   Open now and hold on"
            : room==Room.Cargo ? "E   Open the stern to space     The hold is shut off and its air let out"
            : "E   Open to space     The cabin air will be let out");

        internal bool OpenToSpace(Room room=Room.Cabin)
        {
            if(room==Room.Cargo ? RampRequested : open) return true;
            if(HatchRefusal is string reason) { Notify(reason); return false; }
            if(Vents(room))
            {
                impatient=true;
                Notify("Opening with air inside. Hold Ctrl to brace.",5);
                return true;
            }
            Venting=true;
            venting=room;
            if(weather.Contact) weather.Contact.Cook();
            spaceSteps=room==Room.Cabin;
            impatient=false;
            // Only the hold has to be empty. The rest of the ship keeps its air.
            if(room==Room.Cargo && Bay.CargoDoor is { Open:true } gate) gate.Toggle();
            // Coast. The door must not swing under thrust or at thirty times speed.
            Safe();
            Notify("Letting the air out. The line clips on by itself. Step back to cancel.",6);
            return true;
        }

        // What leaves by the stern. The leaf falls away from its frame on a hinge,
        // so the gap is a crack for the first two seconds and then all there is.
        float SternDraught => ObservedRamp is not CargoRamp ramp ? 0 :
            InOrbit ? Mathf.Pow(ramp.Aperture,4) : ramp.Aperture;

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
        void Guard(Keyboard k)
        {
            if(!CrewOutside) return;
            if(Cruising || Warp!=1 || Holding || Leveling || Route.Assisting)
            {
                Safe();
                Notify("Drives safe. Crew outside.");
            }
            if(k==null) return;
            foreach(var key in flightKeys) if(k[key].wasPressedThisFrame) { Notify(DrivesLocked); return; }
        }
        static readonly Key[] flightKeys={Key.W,Key.A,Key.S,Key.D,Key.Q,Key.E,Key.X,Key.Space,Key.C,Key.LeftCtrl,Key.LeftShift,
            Key.UpArrow,Key.DownArrow,Key.LeftArrow,Key.RightArrow};

        void TickSpaceDoor(float dt)
        {
            if(!InOrbit) Venting=spaceSteps=false;
            else if(SideHatchOpen)
            {
                spaceSteps=true;
                if(venting==Room.Cabin) Venting=false;
            }
            if(InOrbit && Venting)
            {
                bool aft=venting==Room.Cargo;
                float away=aft ? transform.position.z-CargoRamp.InsideButton.z :
                    Mathf.Abs(transform.position.z-KestrelWalk.Entrance)+Mathf.Max(0,1.2f-transform.position.x);
                bool alone=Crew?.Active!=true;
                if(HatchRefusal!=null || alone && !Outside && away>3.4f)
                {
                    Venting=false;
                    if(!SideHatchOpen) spaceSteps=false;
                    Notify((aft ? "Stern" : "Hatch")+" stays shut. Air coming back.");
                }
                else if((impatient || Atmosphere.Pressure(venting)<Vacuum) &&
                    (aft ? !CargoRamp.BlocksLowering(transform.position) && Crew?.RampSweepBlocked!=true : steps.CanOpen))
                {
                    Venting=false;
                    doorsLocked=false;
                    if(aft) RampRequested=true;
                    else RequestHatch(true);
                }
            }
            else if(spaceSteps && !SideHatchOpen && !Outside) spaceSteps=false;
            // Whoever comes back in, on foot or on the line, has it shut behind them.
            if(InOrbit && open && Outside) boarding=true;
            if(CrewOutside && UntilAir<Fetched) Notify("Falling into the air. The line brings everyone in.",1);
            Homeward();
            Blow(dt);
        }

        // The last one in has every door shut behind them. So has anyone who is
        // breathing the end of their suit air in an open ship, asked for or not.
        void Homeward()
        {
            bool away=CrewOutside, gasping=!away && (OnSuit && Walk.AirLeft<Spacewalk.Recall || Crew?.Gasping==true || UntilAir<Fetched);
            if(InOrbit && (manned && !away || gasping && (open || RampRequested))) homeward=true;
            manned=away;
            if(!InOrbit || away || !open && !RampRequested) homeward=false;
            if(!homeward) return;
            if(open && !HatchBlocked) RequestHatch(false);
            if(RampRequested && !RampBlocked) RampRequested=false;
        }

        // Pressure falls to nothing in a second or two. Anyone near the opening
        // is dragged at it, and a crouch with a hand on the rail holds.
        void Blow(float dt)
        {
            Outrush=0;
            var pull=Vector3.zero;
            if(InOrbit && Model)
            {
                Consider(Room.Cabin,HatchAperture,new(KestrelWalk.Seal,1,KestrelWalk.Entrance),Vector3.right);
                Consider(Room.Cargo,SternDraught,new(0,1.2f,CargoRamp.Hinge.z),Vector3.back);
            }
            Feet.Draught=pull;
            if(Outrush>.02f || mist!=null) (mist??=new OutrushMist(weather.transform)).Tick(dt);

            void Consider(Room room,float aperture,Vector3 mouth,Vector3 outward)
            {
                float flow=aperture*Mathf.Clamp01((Atmosphere.Pressure(room)-AmbientPressure)/101.3f);
                if(flow<.004f) return;
                Outrush=Mathf.Max(Outrush,Mathf.Sqrt(flow));
                float half=room==Room.Cargo?1.7f:.75f;
                (mist??=new OutrushMist(weather.transform)).Pour(mouth,outward,half,flow,dt);
                if(Seat!=Station.Walking || ChangingSeat || Walk.Floating) return;
                var chest=transform.position+Vector3.up;
                // Towards the nearest part of the opening a body fits through.
                var side=Vector3.Cross(Vector3.up,outward);
                var to=mouth+side*Mathf.Clamp(Vector3.Dot(chest-mouth,side),.45f-half,half-.45f)-chest;
                bool same=AirRoom==room || Outside && to.sqrMagnitude<9;
                if(!same) return;
                float near=1/(1+to.sqrMagnitude/(room==Room.Cargo?9:4.5f));
                // Straight at the opening from the side, then out through it.
                pull+=(to*Mathf.Clamp01(Vector3.Dot(to,outward))+outward).normalized*(52*flow*near);
            }
        }

        // The way back in ends here, standing.
        internal void Alight(Vector3 feet,float heading,float gaze)
        {
            yaw=Mathf.DeltaAngle(0,heading);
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

        internal void Tick(float dt)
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
        }

        public void Dispose()
        {
            Object.Destroy(flake);
            Object.Destroy(frost);
        }
    }
}

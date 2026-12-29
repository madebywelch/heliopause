using UnityEngine;

namespace Heliopause
{
    // Sent with every vehicle. Append only.
    internal enum VehicleKind : byte { Trike, Drover }

    // A designer's sheet for one kind of vehicle. Metres, kilograms, newtons
    // and degrees. The origin is on the ground between the axles, z forward.
    // The solver, springs, ruts, sound, rider and network read nothing else.
    internal sealed class VehicleSpec
    {
        internal struct Wheel
        {
            internal float X,Z,Radius,Half; // Half the width of the tread.
            internal float Hub,Spring,Bump,Rebound,Tyre; // Unsprung kg, N/m, Ns/m twice, N/m
            internal float Travel,Rest; // Full stroke, and the compression it is drawn at.
            internal float Drive,Steer; // Share of the torque and of the bar's angle.
        }

        // A mass on the centre line and its own radii of gyration, squared.
        internal struct Lump
        {
            internal float Z,Y,Pitch,Roll,Most;
            internal Lump(float z,float y,float pitch,float roll,float most=0) =>
                (Z,Y,Pitch,Roll,Most)=(z,y,pitch,roll,most);
        }

        // What the motors and brakes are asked for. Laden values apply with a
        // full bed, or with any case at all when the sheet is not graded.
        internal struct Pace
        {
            internal float Top,TopLaden,Reverse,Deck,Push; // m/s, the last with flat cells
            internal float Pull,PullLaden,Reversal,Brake; // m/s2
            internal float Bar,FastBar,Fast,Parked,Turning; // Degrees at rest and at Fast m/s, then degrees a second
            internal float Skid,SkidLaden,Scrub; // How fast a sideways slide dies, m/s2
            internal float Corner,CornerLoss; // The bar gives no more sideways pull than this, and less by a share with a full bed.
            internal float Creep; // Rear wheels stop helping to steer at this speed.
            internal bool Graded,Hill; // Laden by weight. Holds itself on a grade.
        }

        internal struct Energy { internal double Idle,Drive,DriveLaden,Climb,ClimbLaden; } // kW

        // Limits that come from weight on the wheels. A kind without them
        // always goes where it is pointed, as the trike does.
        internal sealed class Grip
        {
            internal float Friction,Bite; // Share of the load, then newtons each cleated tread holds beyond it.
            internal float Lock; // How much torque a slipping wheel hands to the others.
            internal float Flex; // A corner may hang this far out of the plane of the others.
            internal float Cling; // Pull that keeps the wheels down over a crest, m/s2 beyond gravity.
            internal float Drop; // A wheel looks this far below the usual reach for ground.
        }

        // Chassis springs answer the motion of the ground under them.
        internal struct Ride
        {
            internal float Surge,Sway; // Most pull the springs carry, in g.
            internal float Lean; // Share of a corner that the body shows, whatever the wheels carry.
            internal float Steady; // Sideways pull the flywheel takes before the wheels lift, newton metres.
            internal float Still,Calm; // What it does against any quick lean, Nms, and the most it can, Nm.
            internal float Chase,Catch,HubChase,HubCatch; // How a wheel in the air is brought back.
        }

        internal struct Hull
        {
            internal Vector3 Center,Size; // Solid shape while parked
            internal Vector3 Half; internal float Lift; // Swept shape while driven, and its height
            internal float Head,Helmet; // Height and radius of the seated helmet
            internal float SuitX,SuitZ,Over,Under; // Crew keep this clear
            internal float SideExit,ExitStep,EndExit,Bay,BayEnd;
            internal Vector3[] Masts; // What it lands on when it goes over, beyond the corners of the solid shape.
        }

        // Seat, controls and joints in the chassis frame, one side for limbs.
        internal struct Saddle
        {
            internal Vector3 Body,Hip,Knee,Ankle,Grip,Eye; internal float Lean;
            internal Vector3 Fist; // The right glove's turn in the frame of what it holds.
            internal Vector3 Panel; internal float Tilt;
            internal Vector3 Inlet; // Where the air hose meets the suit, off its spine.
        }

        // Where it first stands in the hold, and the service line.
        internal struct Dock
        {
            internal Pose Start; // Of a new one, or one that was fetched.
            internal Vector3 Outlet,Socket; // The reel on the port wall, and the inlet on the chassis.
        }

        // What it displaces, how much of it the water pushes on, and where its
        // housings let water in. See Wading and TrikeFlood.
        internal struct Ford
        {
            internal float Tyres,Frame; // Litres
            internal float Tread,Width; // Metres across of the tyres, then of the frame above them
            internal TrikeFlood.Seal Motors,Bays;
        }

        // Recordings in Resources/Flight, and how far below the trike they sit.
        internal struct Voice { internal string Motor,Tyres; internal float Level; }

        internal VehicleKind Kind;
        internal string Name,Callsign,Verb;
        internal float Trail; // How far behind the driver the view from outside follows.
        internal float Sweep; // Half the width that combs through the plants.
        internal bool Straps; // Cases stay on the bed when the driver steps off.
        internal Wheel[] Wheels;
        internal float Dry,Air; // Without cells, and what a full bottle adds.
        internal Lump Body,Rider;
        internal float RiderKg;
        internal Lump[] Cargo;
        internal float FullBed; // Freight that counts as laden on a graded sheet.
        internal Pace Drive;
        internal Energy Use;
        internal Ride Springs;
        internal Hull Shape;
        internal Saddle Seat;
        internal Pose[] Cells;
        internal Grip Tread;
        internal Dock Hold;
        internal Vector3 Ring; // Where straps from its frame meet for a crane, over the balance of an empty one.
        internal Vector3[] Lugs; // What those straps hold, starboard side only.
        internal Vector3[] Lashing; // Where a strap to the floor takes hold of its frame, the starboard side.
        internal Voice Sound;
        internal Ford Water;

        internal float Base,Track,HalfBase,Radius,Hubs;
        // Wheel pairs, the same index twice where there is only one.
        internal (int a,int b) Nose,Tail,Port,Starboard;

        internal bool Slides => Tread!=null;
        internal float Kilograms(float air,int cells) => Dry+FuelCell.Kilograms*cells+air/TrikeTether.Capacity*Air;

        // The ring over its balance. Cases on the bed draw it aft.
        internal Vector3 Over(float bare,Vector4 load)
        {
            float moment=bare*Body.Z, sum=bare;
            for(int i=0;i<Cargo.Length;i++) (moment,sum)=(moment+load[i]*Cargo[i].Z,sum+load[i]);
            return new(Ring.x,Ring.y,moment/sum);
        }

        VehicleSpec Finish()
        {
            HalfBase=0;
            foreach(var w in Wheels) HalfBase=Mathf.Max(HalfBase,w.Z);
            (int,int) Pair(System.Predicate<Wheel> on)
            {
                int first=System.Array.FindIndex(Wheels,on);
                return (first,System.Array.FindLastIndex(Wheels,on));
            }
            Nose=Pair(w=>w.Z>0); Tail=Pair(w=>w.Z<0); Port=Pair(w=>w.X<0); Starboard=Pair(w=>w.X>0);
            Base=2*HalfBase;
            Track=2*Wheels[Starboard.a].X;
            Radius=Wheels[Tail.a].Radius;
            foreach(var w in Wheels) Hubs+=w.Hub;
            return this;
        }

        // Degrees at one wheel. Rear wheels help at walking pace only, where
        // a shorter turn matters and a tail that steps out does not.
        internal float Turn(int wheel,float bar,float speed)
        {
            float share=Wheels[wheel].Steer;
            return share==0?0:share>0?bar*share:bar*share*Mathf.InverseLerp(Drive.Creep,.4f*Drive.Creep,Mathf.Abs(speed));
        }

        internal static VehicleSpec Of(VehicleKind kind) => kind==VehicleKind.Drover?Drover:Trike;

        static Quaternion Drawer(float side) => Quaternion.Euler(3.6f,0,0)*Quaternion.Euler(0,side,0);

        // Hard points shared with Tools/Blender/trike.py.
        internal static readonly VehicleSpec Trike=new VehicleSpec
        {
            Kind=VehicleKind.Trike, Name="cargo trike", Callsign="Trike", Verb="Ride", Trail=4, Sweep=.5f, Dry=238, Air=1, RiderKg=128,
            Wheels=new[]
            {
                new Wheel{X=0,Z=TrikeModel.HalfBase,Radius=TrikeModel.Radius,Half=.084f,Hub=22,Spring=10600,Bump=900,Rebound=1700,
                    Tyre=34000,Travel=TrikeSprings.FrontTravel,Rest=TrikeSprings.FrontRest,Steer=1},
                new Wheel{X=-TrikeModel.HalfTrack,Z=-TrikeModel.HalfBase,Radius=TrikeModel.Radius,Half=.108f,Hub=34,Spring=12000,Bump=800,Rebound=1500,
                    Tyre=46000,Travel=TrikeSprings.RearTravel,Rest=TrikeSprings.RearRest,Drive=.5f},
                new Wheel{X=TrikeModel.HalfTrack,Z=-TrikeModel.HalfBase,Radius=TrikeModel.Radius,Half=.108f,Hub=34,Spring=12000,Bump=800,Rebound=1500,
                    Tyre=46000,Travel=TrikeSprings.RearTravel,Rest=TrikeSprings.RearRest,Drive=.5f}
            },
            // Suited rider over the saddle, case on the receiver.
            Body=new(.03f,.50f,.36f,.075f), Rider=new(-.10f,.98f,.09f,.09f), Cargo=new Lump[]{new(-.765f,.88f,.02f,.03f,120)},
            Drive=new Pace
            {
                Top=9,TopLaden=7,Reverse=4,Deck=2.55f,Push=.85f, Pull=4.2f,PullLaden=3,Reversal=7.5f,Brake=11,
                Bar=36,FastBar=17,Fast=9,Parked=130,Turning=145, Skid=4.6f,SkidLaden=3.4f,Scrub=8, Corner=float.PositiveInfinity
            },
            Use=new Energy{Idle=.42,Drive=19,DriveLaden=22.5,Climb=5.1,ClimbLaden=6},
            // The deck motors and brakes hold far more than local weight could
            // grip. Torque links react most of it, the springs take the rest.
            // Hub gyros and the rider's weight chase the ground after a crest.
            Springs=new Ride{Surge=1.2f,Sway=.30f,Steady=float.PositiveInfinity,Chase=45,Catch=5,HubChase=140,HubCatch=9},
            Shape=new Hull
            {
                Center=new(0,.53f,0),Size=new(1.01f,1.02f,2.12f),Half=new(.52f,.57f,1.10f),Lift=.73f,Head=1.51f,Helmet=.22f,
                SuitX=.86f,SuitZ=1.46f,Over=1.45f,Under=-1.86f, SideExit=.64f,ExitStep=.51f,EndExit=1.20f, Bay=.52f,BayEnd=1.1f,
                Masts=new Vector3[]{new(-.36f,1.59f,-.40f),new(.36f,1.59f,-.40f),new(-.36f,1.59f,.12f),new(.36f,1.59f,.12f)}
            },
            // The helm cushion supports both thighs together. Spread the hip
            // pivots to straddle the saddle and plant the tread.
            Seat=new Saddle
            {
                Body=new(0,.290f,-.127f),Lean=10,Hip=new(.152f,.948f,-.035f),Knee=new(.295f,.736f,.238f),Ankle=new(.272f,.477f,.004f),
                Grip=new(.312f,.79f,-.231f),Fist=new(0,0,90),Eye=new(0,1.636f,.07f),Panel=new(0,.736f,-.133f),Tilt=42,
                Inlet=new(.165f,.1f,-.07f)
            },
            Hold=new Dock{Start=new Pose(new(TrikeModel.ParkX,TrikeModel.Deck,TrikeModel.Berth),Quaternion.Euler(0,180,0)),
                Outlet=new(-1.854f,2.067f,-15.62f),Socket=new(0,.856f,-.499f)},
            Ring=new(0,1.27f,.03f),Lugs=new Vector3[]{new(.105f,.8f,.4f),new(.15f,.716f,-.6f)},
            // The lifting rail on the flank, and the slotted rail of the rack.
            Lashing=new Vector3[]{new(.203f,.634f,.33f),new(.272f,.676f,-.970f)},
            Sound=new Voice{Motor="Trike",Tyres="Tyre",Level=1},
            Water=new Ford{Tyres=145,Frame=62,Tread=.40f,Width=.62f,Motors=new(.29f,.45f,10),Bays=new(.47f,.45f,18)},
            // Port first. The drawers follow the fall of the lower frame rail.
            Cells=new[]{new Pose(new(-.122f,.5936f,-.025f),Drawer(90)),new Pose(new(.122f,.5936f,-.025f),Drawer(-90))}
        }.Finish();

        // Hard points, travel and ride height are those of Tools/Blender/drover.py.
        static Wheel Corner(float x,float z) => new()
        {
            X=x,Z=z,Radius=.29f,Half=.108f,Hub=34,Spring=6400,Bump=900,Rebound=800,Tyre=18000,Travel=.22f,Rest=.045f,
            Drive=.25f,Steer=z>0?1:-.4f
        };

        // The Drover. 2.55 by 1.46 m, 340 kg with two cells and full bottles.
        internal static readonly VehicleSpec Drover=new VehicleSpec
        {
            Kind=VehicleKind.Drover, Name="Drover", Callsign="Drover", Verb="Drive", Trail=6, Sweep=.7f, Straps=true, Dry=291, Air=1, RiderKg=128,
            Wheels=new[]{Corner(-.61f,.88f),Corner(.61f,.88f),Corner(-.61f,-.88f),Corner(.61f,-.88f)},
            // The motors sit in the hubs and the cells low amidships. The
            // driver leans back in front of a bed for two cases in tandem.
            Body=new(-.05f,.47f,.50f,.11f), Rider=new(-.02f,.76f,.11f,.09f),
            Cargo=new Lump[]{new(-.79f,.90f,.02f,.03f,120),new(-1.082f,.90f,.02f,.03f,120)},
            Drive=new Pace
            {
                Top=8,TopLaden=6.6f,Reverse=3.6f,Deck=2.3f,Push=.7f, Pull=3.8f,PullLaden=2.8f,Reversal=6.5f,Brake=8.5f,
                Bar=36,FastBar=19,Fast=8,Parked=120,Turning=130, Corner=7.6f,CornerLoss=.28f, Creep=3.2f, Graded=true,Hill=true
            },
            FullBed=90,
            Use=new Energy{Idle=.46,Drive=21,DriveLaden=26,Climb=6.2,ClimbLaden=7.6},
            // The flywheel under the seat steadies a corner in low gravity, up
            // to what the tyres hold. It cannot hold a steep side slope or a
            // kerb met sideways. Beyond it the inner wheels leave.
            Springs=new Ride{Surge=1.1f,Sway=.75f,Lean=.25f,Steady=2000,Still=2000,Calm=650,Chase=45,Catch=5},
            Tread=new Grip{Friction=.85f,Bite=1000,Lock=.85f,Flex=.12f,Cling=3,Drop=.55f},
            Shape=new Hull
            {
                Center=new(0,.62f,0),Size=new(1.40f,.80f,2.52f),Half=new(.62f,.36f,1.25f),Lift=.72f,Head=1.44f,Helmet=.22f,
                SuitX=1.06f,SuitZ=1.61f,Over=1.45f,Under=-1.86f, SideExit=.84f,ExitStep=.45f,EndExit=1.40f, Bay=.735f,BayEnd=1.285f,
                // The roll hoop and the dash bar.
                Masts=new Vector3[]{new(-.22f,1.59f,-.655f),new(.22f,1.59f,-.655f),new(-.19f,.94f,.506f),new(.19f,.94f,.506f)}
            },
            Seat=new Saddle
            {
                Body=new(0,-.092f,-.177f),Lean=-18,Hip=new(.114f,.566f,-.085f),Knee=new(.133f,.622f,.302f),Ankle=new(.093f,.522f,.600f),
                Grip=new(.158f,.0104f,.006f),Fist=new(30.1f,0,-4),Eye=new(0,1.265f,-.245f),Panel=new(0,.905f,.440f),Tilt=26,
                // Over the shoulder to the top of the life pack.
                Inlet=new(.112f,.512f,-.156f)
            },
            // Ahead of the trike, which stands nearest the ramp and can leave
            // alone. A walker passes between them and to starboard of it.
            Hold=new Dock{Start=new Pose(new(-.45f,TrikeModel.Deck,-13.255f),Quaternion.Euler(0,180,0)),
                Outlet=new(-1.854f,2.067f,-13.05f),Socket=new(.42f,.775f,-.365f)},
            // To the dash bar and to the bends of the roll hoop, clear of the driver's seat and of the cases.
            Ring=new(0,1.45f,-.05f),Lugs=new Vector3[]{new(.192f,.966f,.506f),new(.336f,1.01f,-.584f)},
            // The bar along the sill, between the wheels.
            Lashing=new Vector3[]{new(.604f,.296f,.30f),new(.604f,.296f,-.30f)},
            Sound=new Voice{Motor="Drover",Tyres="DroverTyre",Level=.8f},
            // A wheel more, the cells lower down.
            Water=new Ford{Tyres=210,Frame=75,Tread=.55f,Width=.90f,Motors=new(.29f,.45f,10),Bays=new(.31f,.45f,18)},
            Cells=new[]{new Pose(new(-.366f,.432f,-.07f),Quaternion.Euler(0,90,0)),new Pose(new(.366f,.432f,-.07f),Quaternion.Euler(0,-90,0))}
        }.Finish();
    }
}

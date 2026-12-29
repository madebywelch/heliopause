using System;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Where a vessel is, how it moves and since when. This and the ephemeris are
    // all it takes to say where it will be at any later second, so a server can
    // carry a sleeping crew along without a client, a scene or a picture. The
    // six numbers of place and speed at an epoch are the elements of the orbit.
    // They hold for every path, also one that leaves the world or stands still.
    [Serializable]
    internal struct VesselCourse
    {
        internal enum Motion
        {
            Moored,   // On the ground, on the water or held in the air
            Coasting, // Falling freely, as in an orbit
            Station,  // The drive or a rock carries it round the world at a fixed rate
            Crossing  // In warp, on the way to a known orbit
        }

        public bool Present;
        public int World, Kind;
        public double Epoch;
        // Metres from the centre of its world, in axes that never turn.
        public double3 Position, Velocity;
        // Radians a second about the centre of the world, for a station.
        public double3 Turn;
        // The hull against east, up and north at this place.
        public Quaternion Pose;
        // A crossing leaves the place above and enters this orbit.
        public int Goal;
        public double3 GoalPosition, GoalVelocity;
        public float Clock, Duration, Roll;
        public bool Hop;

        internal readonly Motion Way => (Motion)Kind;
        internal readonly double Height => math.length(Position)-OceanWorld.RadiusOf(World);

        // Free fall ends here. Below it there is air, or the hills of a world without any.
        internal static double Floor(int world) => OceanWorld.HasAir(world) ? Squall.TopFor(world) : OceanWorld.Shape(world).Contact+200;
        // The hull burns any closer to the star than this.
        static readonly double Hearth=1.15*SolarSystem.Distance*Math.Sqrt(SolarSystem.ReferenceFlux/HullDamage.SolarLimit);

        // Seconds in one stride, how many strides back it stays from the end of a
        // fall, and the longest absence that is worked out in full. Nobody can tell
        // where a ship was on its orbit weeks ago, so a longer one skips the start.
        const double Stride=8;
        const int Before=15;
        const double Longest=10*86400;

        static bool Finite(double3 v) => double.IsFinite(math.lengthsq(v));
        internal readonly bool Valid
        {
            get
            {
                if((uint)World>=OceanWorld.WorldCount || (uint)Kind>(uint)Motion.Crossing || !(Epoch is >=0 and <=1e10) ||
                    !Finite(Position) || !Finite(Velocity) || !Finite(Turn) || math.lengthsq(Turn)>1 ||
                    !(Height is >=-500 and <=1e12) || !(math.length(Velocity)<=1e7) || !(Quaternion.Dot(Pose,Pose) is >.99f and <1.01f)) return false;
                return Way!=Motion.Crossing || (uint)Goal<OceanWorld.WorldCount && Finite(GoalPosition) && Finite(GoalVelocity) &&
                    math.length(GoalPosition)>OceanWorld.RadiusOf(Goal) && Clock>=0 && Duration is >0 and <=600 && Clock<=Duration && float.IsFinite(Roll);
            }
        }

        internal readonly Orbit Path => new(World,Position,Velocity,Epoch);
        internal readonly Orbit GoalPath => new(Goal,GoalPosition,GoalVelocity,Epoch);

        // The same vessel some seconds later. Halted if the fall would have ended
        // in the air, on the ground or in the star. It then stays two minutes short.
        internal readonly VesselCourse After(double seconds,out bool halted)
        {
            halted=false;
            var next=this;
            seconds=Math.Min(seconds,Ephemeris.End-Epoch);
            if(!(seconds>0)) return next;
            next.Epoch=Epoch+seconds;
            switch(Way)
            {
                case Motion.Station: next.Revolve(seconds); break;
                case Motion.Coasting: next.Coast(seconds,out halted); break;
                case Motion.Crossing:
                    double left=Duration-Clock;
                    if(seconds<left) { next.Clock+=(float)seconds; break; }
                    next.Kind=(int)Motion.Coasting;
                    (next.World,next.Position,next.Velocity)=(Goal,GoalPosition,GoalVelocity);
                    next.Pose=Quaternion.LookRotation(next.Path.LocalVelocity);
                    next.Coast(seconds-left,out halted);
                    break;
            }
            return next;
        }

        // Out of the days when all planets shared one ring. Place and speed count from
        // the world, so an orbit is still the same one. A lane of those days leads
        // nowhere, so the ship has arrived. Whoever drifted between the worlds is taken
        // into the usual orbit over the same place, on the same heading.
        internal void Spread()
        {
            if(Way==Motion.Crossing) this=After(Duration-Clock,out _);
            if(Way==Motion.Moored || math.length(Position)<BinarySystem.Reach(World)) return;
            var up=math.normalize(Position);
            double r=OceanWorld.RadiusOf(World)+ProximityFlight.OrbitHeightOf(World);
            var level=math.normalizesafe(Velocity-up*math.dot(Velocity,up),math.cross(up,new double3(1,0,0)));
            (Kind,Turn)=((int)Motion.Coasting,default);
            (Position,Velocity)=(up*r,level*Math.Sqrt(BinarySystem.Mu(World)/r));
            Pose=Quaternion.LookRotation(Path.LocalVelocity);
        }

        // The horizon turns with the vessel, and the hull keeps its place in the horizon.
        void Revolve(double seconds)
        {
            double rate=math.length(Turn);
            if(rate==0) return;
            var axis=Turn/rate;
            math.sincos(Math.IEEERemainder(rate*seconds,2*Math.PI),out double s,out double c);
            double3 Rotate(double3 v) => v*c+math.cross(axis,v)*s+axis*(math.dot(axis,v)*(1-c));
            var old=Path;
            var ahead=Rotate(old.Inertial(Pose*Vector3.forward));
            var up=Rotate(old.Inertial(Pose*Vector3.up));
            (Position,Velocity)=(Rotate(Position),Rotate(Velocity));
            var now=Path;
            Pose=Quaternion.LookRotation(now.Local(ahead),now.Local(up));
        }

        // The flight's own propagator, in the steps of a fast orbit. The epoch is
        // that of the end already.
        void Coast(double seconds,out bool halted)
        {
            halted=false;
            seconds=Math.Min(seconds,Longest);
            var path=new Orbit(World,Position,Velocity,Epoch-seconds);
            var pose=Pose;
            // What it was, stride by stride, for a fall that ends.
            var trail=new (int world,double3 place,double3 speed,Quaternion pose)[Before];
            for(int i=0;i<Before;i++) trail[i]=(World,Position,Velocity,Pose);
            double step=seconds>86400?4:2;
            for(int n=0;seconds>0;n=(n+1)%Before)
            {
                trail[n]=(path.World,path.RelativePosition,path.RelativeVelocity,pose);
                double dt=Math.Min(Stride,seconds);
                var from=path.RelativePosition;
                int world=path.World;
                path.Propagate(dt,step);
                seconds-=dt;
                pose=(path.World==world ? Quaternion.AngleAxis(path.CourseChange(from),Vector3.up) : path.FrameChange)*pose;
                if(path.Altitude>Floor(path.World) && math.distance(path.BarycentricPosition,SolarSystem.Centre(path.Epoch))>Hearth) continue;
                halted=true;
                // The next one to be written over is the oldest.
                (World,Position,Velocity,Pose)=trail[(n+1)%Before];
                return;
            }
            (World,Position,Velocity,Pose)=(path.World,path.RelativePosition,path.RelativeVelocity,pose.normalized);
        }

        internal static VesselCourse Capture(Expedition game)
        {
            var local=game.Local;
            var course=new VesselCourse { Present=true, Epoch=BinarySystem.Time, World=OceanWorld.World, Pose=game.Steering };
            Orbit path;
            if(game.InOrbit) path=game.Path;
            else if(local.Coast is { } coast) path=coast;
            else
            {
                // Low flight counts on past the date line and the poles, where east and north turn round.
                var place=new CrewFrame { Latitude=game.Latitude, Longitude=game.SurfaceAngle, Rotation=Quaternion.identity };
                CrewMotion.Normalize(ref place);
                path=Orbit.Above(place.Latitude,place.Longitude,local.Height,course.World,place.Rotation*local.Velocity);
                course.Pose=place.Rotation*course.Pose;
            }
            (course.World,course.Position,course.Velocity)=(path.World,path.RelativePosition,path.RelativeVelocity);
            if(game.Route.Active) { game.Route.Capture(ref course); return course; }
            if(!game.InOrbit && (!local.Active || local.Height<=Floor(course.World))) return course;
            course.Kind=(int)Motion.Coasting;
            if(game.InOrbit && game.Debris.Stream(game) is { } stream) (course.Kind,course.Turn)=((int)Motion.Station,stream);
            else if(game.Powered && game.Holding) course.Kind=(int)Motion.Station;
            return course;
        }
    }

    public sealed partial class Orbit
    {
        internal double3 RelativeVelocity => velocity;

        internal Orbit(int world,double3 place,double3 speed,double epoch) => (World,Epoch,position,velocity)=(world,epoch,place,speed);

        internal static Orbit Above(double latitude,double angle,double altitude,int world,Vector3 speed)
        {
            var path=new Orbit(angle,latitude,altitude,world);
            path.velocity=path.Inertial(speed);
            return path;
        }
    }

    public sealed partial class Transfer
    {
        internal int Selected => selected;

        internal void Capture(ref VesselCourse course)
        {
            course.Kind=(int)VesselCourse.Motion.Crossing;
            (course.Goal,course.GoalPosition,course.GoalVelocity)=(arrival.World,arrival.RelativePosition,arrival.RelativeVelocity);
            (course.Clock,course.Duration,course.Roll,course.Hop)=(clock,duration,initialRoll,OrbitalHop);
        }

        // The course and, in warp, the place on it. The path is that of the departure.
        internal void Restore(int world,in VesselCourse course,Orbit path)
        {
            LeaveOrbit();
            Forget();
            Active=Assisting=Waiting=false;
            SetFrame(path);
            selected=(uint)world<OceanWorld.WorldCount && (path==null || world!=path.World || InTransitSpace || LocalDepot(world)!=null) ? world : -1;
            if(path==null || course.Way!=VesselCourse.Motion.Crossing) return;
            arrival=course.GoalPath;
            (clock,duration,initialRoll,OrbitalHop,Active)=(course.Clock,course.Duration,course.Roll,course.Hop,true);
            TakeSides(path);
            Position(path);
        }
    }

    public sealed partial class ProximityFlight
    {
        internal Orbit Coast => Active && Position.y>ContactBand ? coast : null;
        internal double Height => altitudeMetres;
        internal Vector2 Heel => heel;

        // A hull that lay on its side or its roof stays there. It is not righted.
        // Upright on her belly she only waits for the next change below her. Any
        // other way she lies there for good.
        internal void Lie(bool rest,bool upright)
        {
            HullRest=rest && !upright;
            Bedded=rest && upright;
            Prone=rest;
            bedLegs=-1;
        }

        // Afloat, as deep in the water as it was. The sea has moved on since.
        internal void Moor(Expedition game,float depth,Vector2 list,bool rolling)
        {
            Offshore=true;
            Active=settling=rolling;
            lifting=false;
            heel=list;
            Waterplane(game);
            altitudeMetres=WaveHeight-depth;
            heldHeight=null;
            Diving=!rolling && game.Hull==ShipType.Swift && depth>.25f;
            Clearance=0;
        }

        // Out of the ground, for a ship that was still tumbling when its pilot left.
        internal void Clear()
        {
            if(OceanWorld.TryLand(OceanWorld.World,east,north,out float deck,out _)) altitudeMetres=System.Math.Max(altitudeMetres,deck+3);
        }

        internal void Hang() => Velocity=Vector3.zero;
    }
}

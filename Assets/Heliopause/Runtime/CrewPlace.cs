using System;
using UnityEngine;

namespace Heliopause
{
    // One address for anything on or above a planet, in metres. East follows
    // latitude and north follows longitude, as in OceanWorld. A place names its
    // own world and never reads the one the player happens to be on, so a
    // process that holds a different planet, or none, handles it the same way.
    //
    // A pose is either on a deck (a ship and metres) or at a place, never both.
    public readonly struct Place
    {
        public const double Floor=-1000, Ceiling=1e12;
        public readonly int World;
        public readonly double East,North,Level;

        // The only planetary dimension used here.
        static double Radius(int world) => OceanWorld.RadiusOf(world);

        // Reflecting across a pole shifts longitude by half a turn. Every
        // finite input therefore has an address on the planet.
        public Place(int world,double east,double north,double level)
        {
            if((uint)world>=OceanWorld.WorldCount || !double.IsFinite(east) || !double.IsFinite(north) ||
                !(level>=Floor && level<=Ceiling)) throw new ArgumentException("Not a place on a known world.");
            double turn=2*Math.PI*Radius(world);
            east=Math.IEEERemainder(east,turn);
            if(Math.Abs(east)>turn*.25)
            {
                east=(east>0?.5:-.5)*turn-east;
                north+=.5*turn;
            }
            World=world;
            East=east;
            North=Math.IEEERemainder(north,turn);
            Level=level;
        }

        internal static Place Of(in CrewFrame f) =>
            new(f.World,f.Latitude*Radius(f.World),f.Longitude*Radius(f.World),f.Altitude);

        public double Latitude => East/Radius(World);
        public double Longitude => North/Radius(World);

        // Records from older simulation code may carry an offset that has
        // not been wrapped. Slack admits that much and nothing beyond it.
        public static bool Valid(int world,double east,double north,double slack=0) =>
            (uint)world<OceanWorld.WorldCount && Math.Abs(east)<=Math.PI*.5*Radius(world)+slack &&
            Math.Abs(north)<=Math.PI*Radius(world)+slack;

        // Step along the local east, up and north axes. This is the exact
        // inverse of CrewCoordinates, including the curve of the ground.
        public Place Offset(Vector3 metres) => Step(metres,null);

        // The girth at the far end sets how far a step north goes round the
        // planet. That end hardly moves, so a few rounds settle it.
        Place Step(Vector3 metres,double? tread)
        {
            var end=Round(metres,metres.z);
            for(int i=0;i<4;i++)
                end=Round(metres,metres.z*Math.Cos(end.Latitude)/CrewCoordinates.Girth(World,end.Latitude,tread??end.Level));
            return end;
        }

        Place Round(Vector3 metres,double n)
        {
            double r=Radius(World),lat=Latitude,lon=Longitude;
            double sl=Math.Sin(lat),cl=Math.Cos(lat),so=Math.Sin(lon),co=Math.Cos(lon);
            double up=r+Level+metres.y,e=metres.x;
            double x=up*sl+e*cl, y=up*cl*co-e*sl*co-n*so, z=up*cl*so-e*sl*so+n*co;
            double across=Math.Sqrt(y*y+z*z),length=Math.Sqrt(x*x+across*across);
            return new Place(World,r*Math.Atan2(x,across),r*Math.Atan2(z,y),length-r);
        }

        // Where a foot comes down. Every machine lays the ground out flat
        // around its own ship, so height counts from the ship's level and not
        // from the curve, which has fallen away 1.8 m at 2.5 km.
        // CrewCoordinates.Relative undoes this exactly.
        internal Place Tread(Vector3 metres)
        {
            double level=Level+metres.y;
            var at=Step(metres,level);
            return new Place(World,at.East,at.North,level);
        }

        // Metres between two places on one world, safe across the seams.
        public static float Distance(in Place a,in Place b) =>
            CrewCoordinates.Translate(a,b,out var delta,out _)?delta.magnitude:float.PositiveInfinity;

        internal static void Walk(CrewWire w,ref Place p)
        {
            int world=p.World;
            double east=p.East,north=p.North,level=p.Level;
            w.Int(ref world,0,OceanWorld.WorldCount-1);
            if(!w.Ok) return;
            double turn=2*Math.PI*Radius(world);
            const double grain=1d/1024;
            w.Step(ref east,-turn*.25,turn*.25,grain);
            w.Step(ref north,-turn*.5,turn*.5,grain);
            w.Step(ref level,Floor,131072,grain);
            if(w.Reading && w.Ok) p=new Place(world,east,north,level);
        }
    }

    public sealed partial class CrewSession
    {
        // The ship this player is standing in or beside, at the instant drawn.
        internal CrewFrame Berth => Visiting?game.ObserverShip:game.Berth;
    }

    public sealed partial class Expedition
    {
        // Only the pose. Local flight may have crossed a seam or a pole.
        internal CrewFrame Berth
        {
            get
            {
                var frame=new CrewFrame
                {
                    World=OceanWorld.World,Latitude=Latitude,Longitude=SurfaceAngle,
                    Altitude=InOrbit?Path.Altitude:Local.Position.y,Rotation=Rotation,Orbit=InOrbit,InTransfer=Route.Active
                };
                CrewMotion.Normalize(ref frame);
                return frame;
            }
        }
    }
}

using System;
using UnityEngine;

namespace Heliopause
{
    // What has happened since a whole pose that everybody has. The pose is
    // carried on at its own speed first, so only the difference from that is
    // left to say, in as many bits as it needs. The same bytes serve every
    // listener. They round more than a whole pose does, which nobody can see in
    // something that moves. Whatever stops is sent whole once more.
    internal static class CrewChange
    {
        // Bump when a walk below changes. The golden bytes in the crew checks
        // fail until this does.
        internal const int Layout=2;
        // Seconds a whole pose stays in use, and the finest difference in time.
        internal const double Life=1, Longest=1.5, Tick=1d/(1<<17);
        static double Turn(int world) => 2*Math.PI*OceanWorld.RadiusOf(world);

        // Three numbers that share one width. Five bits say which.
        static void Three(CrewWire w,ref double x,ref double y,ref double z,double step)
        {
            long a=0,b=0,c=0;
            int bits=0;
            if(!w.Reading)
            {
                double most=Math.Max(Math.Abs(x),Math.Max(Math.Abs(y),Math.Abs(z)))/step;
                if(!(most<(1<<22))) { w.Require(false); return; }
                a=(long)Math.Round(x/step); b=(long)Math.Round(y/step); c=(long)Math.Round(z/step);
                for(long n=Math.Max(Math.Abs(a),Math.Max(Math.Abs(b),Math.Abs(c)));n!=0;n>>=1) bits++;
            }
            w.Int(ref bits,0,23);
            if(bits==0) { x=y=z=0; return; }
            long half=1L<<bits;
            x=((long)w.Bits((ulong)(a+half),bits+1)-half)*step;
            y=((long)w.Bits((ulong)(b+half),bits+1)-half)*step;
            z=((long)w.Bits((ulong)(c+half),bits+1)-half)*step;
        }

        static void Vector(CrewWire w,ref Vector3 v,in Vector3 from,double step)
        {
            double x=(double)v.x-from.x,y=(double)v.y-from.y,z=(double)v.z-from.z;
            Three(w,ref x,ref y,ref z,step);
            if(w.Reading) v=new((float)(from.x+x),(float)(from.y+y),(float)(from.z+z));
        }

        static void Rotation(CrewWire w,ref Quaternion q,in Quaternion from,double step)
        {
            double x=0,y=0,z=0;
            if(!w.Reading)
            {
                var d=new Quaternion(-from.x,-from.y,-from.z,from.w)*q;
                double sign=d.w<0?-1:1,norm=sign/Math.Sqrt(Quaternion.Dot(d,d));
                (x,y,z)=(d.x*norm,d.y*norm,d.z*norm);
                w.Require(x*x+y*y+z*z<.5);
            }
            // People and parked machines only ever turn on the spot.
            bool level=Math.Abs(x)<step*.5 && Math.Abs(z)<step*.5;
            w.Flag(ref level);
            if(level)
            {
                x=z=0;
                w.Step(ref y,-.75,.75,step);
            }
            else Three(w,ref x,ref y,ref z,step);
            if(!w.Reading) return;
            double rest=1-x*x-y*y-z*z;
            w.Require(rest>.1);
            if(!(rest>.1)) { w.Refuse(); return; }
            q=(from*new Quaternion((float)x,(float)y,(float)z,(float)Math.Sqrt(rest))).normalized;
        }

        internal static bool Suits(in CrewFrame key,in CrewFrame f,CrewFrame.Part part) => part==CrewFrame.Part.Hull ?
            f.Kilograms==key.Kilograms && f.World==key.World && f.Orbit==key.Orbit && f.Landed==key.Landed && f.Afloat==key.Afloat && f.Holding==key.Holding &&
                f.Lost==key.Lost && f.Warp==key.Warp && !f.InTransfer && !key.InTransfer && Math.Abs(Math.Cos(key.Latitude))>.05 &&
                (f.Altitude>=131072)==(key.Altitude>=131072) :
            // A changing grip needs a fresh key. A steady claw costs
            // nothing in changes, and releasing it replaces the key too.
            f.Hands.Clasp==0 && key.Hands.Clasp==0 && f.Hands.Tuck==key.Hands.Tuck && f.Hands.Wave==key.Hands.Wave &&
            f.ChairSite==key.ChairSite && f.ChairId==key.ChairId &&
            f.Deck==key.Deck && f.Seated==key.Seated && f.Crouched==key.Crouched && f.Outside==key.Outside && f.Grounded==key.Grounded &&
                f.Floating==key.Floating && f.Hauling==key.Hauling && f.Gripping==key.Gripping && f.Rail==key.Rail &&
                (!f.Grounded || f.Spot.World==key.Spot.World && Math.Abs(Math.Cos(key.Spot.Latitude))>.05);

        internal static void Walk(CrewFrame.Part part,CrewWire w,in CrewFrame key,ref CrewFrame f,double dt)
        {
            if(part==CrewFrame.Part.Hull) Hull(w,key,ref f,dt);
            else Body(w,key,ref f,dt);
        }

        // Metres along the parallels of latitude and longitude, not a chord.
        static void Go(int world,double latitude,double level,Vector3 velocity,double dt,out double east,out double north)
        {
            double r=OceanWorld.RadiusOf(world),k=dt*r/(r+level);
            east=velocity.x*k;
            north=velocity.z*k/Math.Cos(latitude);
        }

        static void Hull(CrewWire w,in CrewFrame key,ref CrewFrame f,double dt)
        {
            Go(key.World,key.Latitude,key.Altitude,key.Velocity,dt*key.Warp,out double east,out double north);
            double r=OceanWorld.RadiusOf(key.World);
            double e=(f.Latitude-key.Latitude)*r-east, u=f.Altitude-key.Altitude-key.Velocity.y*dt*key.Warp;
            double n=Math.IEEERemainder((f.Longitude-key.Longitude)*r-north,Turn(key.World));
            Three(w,ref e,ref u,ref n,1d/512);
            Rotation(w,ref f.Rotation,key.Rotation,1d/16384);
            Vector(w,ref f.Velocity,key.Velocity,1d/32);
            if(!w.Reading) return;
            f.World=key.World;
            f.Kilograms=key.Kilograms;
            f.Orbit=key.Orbit; f.InTransfer=false; f.Landed=key.Landed; f.Afloat=key.Afloat; f.Holding=key.Holding; f.Lost=key.Lost; f.Warp=key.Warp;
            f.Latitude=key.Latitude+(east+e)/r;
            f.Longitude=Math.IEEERemainder(key.Longitude+(north+n)/r,2*Math.PI);
            f.Altitude=key.Altitude+key.Velocity.y*dt*key.Warp+u;
        }

        static void Body(CrewWire w,in CrewFrame key,ref CrewFrame f,double dt)
        {
            const double place=1d/256,turn=1d/1024,pace=1d/16;
            w.Step(ref f.Pitch,-90,90,.5);
            if(w.Reading)
            {
                f.ChairSite=key.ChairSite; f.ChairId=key.ChairId;
                f.Deck=key.Deck; f.Hands=key.Hands;
                f.Seated=key.Seated; f.Crouched=key.Crouched; f.Outside=key.Outside; f.Grounded=key.Grounded;
                f.Floating=key.Floating; f.Hauling=key.Hauling; f.Gripping=key.Gripping; f.Rail=key.Rail; f.Line=0;
            }
            if(!key.Grounded)
            {
                Vector(w,ref f.Feet,key.Feet+key.Walking*(float)dt,place);
                Rotation(w,ref f.Facing,key.Facing,turn);
                Vector(w,ref f.Walking,key.Walking,pace);
                if(key.Rail!=0) w.Step(ref f.Line,0,64,1d/32);
                return;
            }
            Go(key.Spot.World,key.Spot.Latitude,key.Spot.Level,key.Stride,dt,out double east,out double north);
            double e=f.Spot.East-key.Spot.East-east,u=f.Spot.Level-key.Spot.Level-key.Stride.y*dt;
            double n=Math.IEEERemainder(f.Spot.North-key.Spot.North-north,Turn(key.Spot.World));
            Three(w,ref e,ref u,ref n,place);
            Rotation(w,ref f.Heading,key.Heading,turn);
            Vector(w,ref f.Stride,key.Stride,pace);
            if(!w.Reading) return;
            double level=key.Spot.Level+key.Stride.y*dt+u;
            if(!w.Ok || !(level>=Place.Floor && level<=Place.Ceiling)) { w.Refuse(); return; }
            f.Spot=new Place(key.Spot.World,key.Spot.East+east+e,key.Spot.North+north+n,level);
            f.Feet=f.Walking=Vector3.zero;
            f.Facing=Quaternion.identity;
        }
    }
}

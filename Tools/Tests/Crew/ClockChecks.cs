using System;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void ClockChecks()
        {
            var hostClock=new BinarySystem.CrewClock();
            var visitorClock=new BinarySystem.CrewClock();
            hostClock.Start(500,100);
            visitorClock.Start(499.7,2000);
            Verify(!visitorClock.Observe(double.NaN,2000) && !visitorClock.Observe(-1,2000) &&
                !visitorClock.Observe(500,double.PositiveInfinity) && visitorClock.At(1999)==499.7,
                "malformed or backwards time samples cannot change the sky");
            double previous=visitorClock.At(2000), hostTime=0;
            for(int i=1;i<=600;i++)
            {
                double t=i/60d;
                hostTime=hostClock.At(100+t);
                if(i%4==0) visitorClock.Observe(hostTime,2000+t);
                if(i==222) visitorClock.Observe(495,2000+t);
                double guestTime=visitorClock.At(2000+t);
                double rate=60*(guestTime-previous);
                if(rate<.87999 || rate>1.12001 || visitorClock.At(2000+t)!=guestTime)
                    throw new InvalidOperationException($"Crew sky jumped at tick {i}, rate {rate}");
                previous=guestTime;
            }
            Verify(Math.Abs(previous-hostTime)<.001 &&
                math.distance(BinarySystem.Centre(1,hostTime),BinarySystem.Centre(1,previous))<.01 &&
                Vector3.Distance(SolarSystem.Surface(2,.2,.1,0,previous).Direction,
                    SolarSystem.Surface(2,.2,.1,0,hostTime).Direction)<1e-5f,
                "late crew clock converges on the same distant planet and local sunrise");

            int world=OceanWorld.World;
            double epoch=BinarySystem.Time;
            try
            {
                OceanWorld.World=0;
                BinarySystem.Reset();
                var accelerated=new Orbit();
                var alone=new Orbit();
                var initial=accelerated.RelativePosition;
                accelerated.Propagate(30,.5,1);
                alone.Advance(30);
                Verify(accelerated.Epoch==1 && alone.Epoch==30 &&
                    math.distance(initial,accelerated.RelativePosition)>10000 && BinarySystem.Time==0,
                    "30x local coast moves the ship and leaves shared time independent");
                var radial=math.normalize(BinarySystem.Separation(0,1,0));
                var path=new Orbit(Math.Atan2(radial.z,radial.y),Math.Asin(radial.x));
                var route=new Transfer();
                route.Select(1);
                route.Observe(path,Vector2.zero);
                var facing=Quaternion.LookRotation(route.Target);
                route.Observe(path,new(facing.eulerAngles.y,facing.eulerAngles.x));
                Verify(route.Begin(path,facing,.2f),"shared transfer has a clear departure");
                path=route.Advance(path,1,1.05);
                var point=route.BarycentricPosition;
                path=route.Drop(path);
                Verify(path.Epoch==1.05 && math.distance(path.BarycentricPosition,point)<.01,
                    "dropping a transfer retains position and the corrected session epoch");
            }
            finally
            {
                BinarySystem.Reset(epoch);
                OceanWorld.World=world;
            }
        }
    }
}

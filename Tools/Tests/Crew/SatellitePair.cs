using System;
using System.Collections;
using System.IO;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static Satellite Relay(int id)
        {
            double radius=OceanWorld.RadiusOf(0)+145000;
            var path=new Orbit(0,new double3(0,radius,0),new double3(0,0,Math.Sqrt(BinarySystem.Mu(0)/radius)),0);
            return new Satellite(id,2,path,Vector3.up,false);
        }

        IEnumerator SatellitePair()
        {
            var bodies=game.Satellites;
            var channel=crew.Get<CrewSatellites>();
            int slot=CrewMeter.Channels+channel.Channel;
            long Bytes()=>crew.ParkedMeter is CrewMeter m?(IsHost?m.Out:m.In)[slot]:0;
            yield return Wait("satellite on late join",()=>bodies.Count==1 && Bytes()>0 && bodies[0].Path.Epoch>=2,120);
            using(var invalid=new BinaryReader(new MemoryStream(new byte[82])))
                Verify(channel.Receive(IsHost?1:0,invalid)==Verdict.Malformed && bodies.Count==1,
                    "invalid satellite refused");
            var first=bodies[0].Capture();
            var expected=Relay(1);
            expected.Advance(first.Epoch,int.MaxValue);
            Verify(first.Equals(expected.Capture()),"orbit and battery match from release");
            yield return Sync("late");
            if(IsHost) bodies.Add(Relay(2));
            yield return Wait("live release",()=>bodies.Count==2 && bodies[1].Id==2 && !bodies[1].Open);
            yield return Sync("release");
            if(IsHost)
            {
                bodies[1].Normal=Vector3.right;
                bodies[1].Open=true;
            }
            yield return Wait("leaves turned",()=>bodies[1].Open && bodies[1].Normal.Equals(Vector3.right));
            double epoch=bodies[1].Path.Epoch;
            yield return Wait("orbit advances silently",()=>bodies[1].Path.Epoch>=epoch+2);
            Verify(Bytes()==3*93,$"one record per change, {Bytes()} bytes");
            var prior=crew.ParkedMeter;
            if(!IsHost) bodies.Clear();
            yield return Sync("cut");
            if(IsHost) crew.CutGuest();
            yield return Wait("both satellites after reconnect",()=>crew.ParkedMeter!=prior && Bytes()==2*93 &&
                bodies.Count==2 && bodies[0].Id==1 && bodies[1].Id==2 && bodies[1].Open,60);
            yield return Sync("complete");
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }
    }
}

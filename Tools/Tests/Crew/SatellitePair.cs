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
            var s=new Satellite(id,2,path,Vector3.up,false).Capture();
            if(id==1) s.Packet=new HomePacket {
                Received=true, Epoch=0, World=0, East=12.25, North=-7.5, Stored=3.75,
                HasHall=true, Celsius=21.5, Night=new HomeNight {
                    Recorded=true, Partial=true, HasHall=true, HeatingOff=true, ShipFed=true,
                    First=0, Last=0, LowKWh=.25, LowCelsius=-4.5, Hall=513
                }
            };
            return new Satellite(s);
        }

        IEnumerator SatellitePair()
        {
            var bodies=game.Satellites;
            var channel=crew.Get<CrewSatellites>();
            int slot=CrewMeter.Channels+channel.Channel;
            long Bytes()=>crew.ParkedMeter is CrewMeter m?(IsHost?m.Out:m.In)[slot]:0;
            yield return Wait("satellite on late join",()=>bodies.Count==1 && Bytes()>0 && bodies[0].Path.Epoch>=2,120);
            using(var invalid=new BinaryReader(new MemoryStream(new byte[94])))
                Verify(channel.Receive(IsHost?1:0,invalid)==Verdict.Malformed && bodies.Count==1,
                    "invalid satellite refused");
            var first=bodies[0].Capture();
            var expected=Relay(1);
            expected.Advance(first.Epoch,int.MaxValue);
            Verify(first.Equals(expected.Capture()),"late join preserves orbit, battery and the full night report");
            yield return Sync("late");
            if(IsHost) bodies.Add(Relay(2));
            yield return Wait("live release",()=>bodies.Count==2 && bodies[1].Id==2 && !bodies[1].Open);
            yield return Sync("release");
            // Put a home under the next radio tick on both machines.
            var relay=IsHost ? bodies[1] : Relay(1);
            var site=new HomeSite { Id=relay.Home, Epoch=relay.Path.Epoch+1 };
            site.Parts.Add(HomeShape.Origin,new HomePart(HomeShape.Origin,HomeKind.Deck));
            Land.Adopt(site,new Flat());
            relay.Advance(site.Epoch,1,game.Home);
            Verify(IsHost ? relay.Packet.Received : relay.Packet.Equals(first.Packet),"only the host samples the home");
            var dry=Relay(1).Capture();
            dry.Charge=0;
            dry.Epoch=site.Epoch-1;
            var silent=new Satellite(dry);
            silent.Advance(site.Epoch,1,game.Home);
            Verify(!silent.Transmitting && silent.Packet.Equals(dry.Packet),"silent pass keeps the old report");
            Land.Drop(site);
            yield return Wait("host pass arrives",()=>bodies[1].Packet.Received);
            yield return Sync("pass");
            if(IsHost)
            {
                bodies[1].Normal=Vector3.right;
                bodies[1].Open=true;
            }
            yield return Wait("leaves turned",()=>bodies[1].Open && bodies[1].Normal.Equals(Vector3.right));
            yield return Sync("turned");
            if(IsHost)
            {
                bodies[1].Spin=288;
                bodies[1].SpinStart=1.25;
                bodies[1].BrokenLeaf=true;
                channel.Changed(bodies[1]);
            }
            bool Struck()=>bodies[1].Spin==288 && bodies[1].SpinStart==1.25 && bodies[1].BrokenLeaf;
            yield return Wait("impact replicated",Struck);
            double epoch=bodies[1].Path.Epoch;
            yield return Wait("orbit advances silently",()=>bodies[1].Path.Epoch>=epoch+2);
            Verify(Bytes()==180+105+3*146,$"one record per change, {Bytes()} bytes");
            var prior=crew.ParkedMeter;
            if(!IsHost) bodies.Clear();
            yield return Sync("cut");
            if(IsHost) crew.CutGuest();
            yield return Wait("both satellites after reconnect",()=>crew.ParkedMeter!=prior && Bytes()==180+146 &&
                bodies.Count==2 && bodies[0].Packet.Equals(first.Packet) && bodies[1].Packet.Received &&
                bodies[0].Id==1 && bodies[1].Id==2 && bodies[1].Open && Struck(),60);
            yield return Sync("complete");
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }
    }
}

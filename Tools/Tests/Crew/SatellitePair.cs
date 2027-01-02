using System;
using System.Collections;
using System.IO;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public sealed partial class CrewSession
    {
        internal bool CutRelease;
        partial void BeforeReleaseAnswer(int peer,ref bool drop)
        {
            if(!CutRelease) return;
            CutRelease=false;
            drop=true;
            link.Disconnect(core.members[peer].Socket,"Dropped satellite answer");
        }
    }

    public sealed partial class TwoPilots
    {
        static Satellite Relay(int id)
        {
            double radius=OceanWorld.RadiusOf(0)+145000+5000*(id-1);
            var path=new Orbit(0,new double3(0,radius,0),new double3(0,0,Math.Sqrt(BinarySystem.Mu(0)/radius)),0);
            var s=new Satellite(id,301,path,Vector3.up,false).Capture();
            // Keep the impact epoch fixed for the flight comparison across reconnects.
            if(id==2) s.GasUsed=Satellite.Tank;
            if(id==1) s.Packet=new HomePacket {
                Received=true, Epoch=0, World=0, East=12.25, North=-7.5, Stored=3.75,
                HasHall=true, Celsius=21.5, Night=new HomeNight {
                    Recorded=true, Partial=true, HasHall=true, HeatingOff=true, ShipFed=true,
                    First=0, Last=0, LowKWh=.25, LowCelsius=-4.5, Hall=513
                }
            };
            if(id==1) { s.Charge=0; s.SilentSeconds=21600; }
            return new Satellite(s);
        }

        IEnumerator SatellitePair()
        {
            NetChecks.Golden(Verify);
            var cleared=new HomeSite { Id=1, Owner=1 };
            var standing=new HomeSite { Id=2, Owner=1 };
            var later=new HomeSite { Id=3, Owner=1 };
            standing.Parts.Add(0,default);
            later.Parts.Add(0,default);
            Verify(Satellite.ReleaseHome(new[]{cleared},0,1)==null,"dismantled site alone has no link");
            Verify(Satellite.ReleaseHome(new[]{cleared,standing,later},0,1)==standing &&
                Satellite.ReleaseHome(new[]{later,cleared,standing},0,1)==standing,
                "guest and host skip dismantled site and agree after a site refresh");
            const int empty=147+11, report=188+11, night=222+11;
            var bodies=game.Satellites;
            var channel=crew.Get<CrewSatellites>();
            int slot=CrewMeter.Channels+channel.Channel;
            long Bytes()=>crew.ParkedMeter is CrewMeter m?(IsHost?m.Out:m.In)[slot]:0;
            yield return Wait("satellite on late join",()=>bodies.Count==1 && Bytes()>0 && bodies[0].Path.Epoch>=2,120);
            using(var invalid=new BinaryReader(new MemoryStream(new byte[CrewSatellites.RecordBytes])))
                Verify(channel.Receive(IsHost?1:0,invalid)==Verdict.Malformed && bodies.Count==1,
                    "invalid satellite refused");
            var first=bodies[0].Capture();
            var expected=Relay(1);
            expected.Advance(first.Epoch,int.MaxValue);
            Verify(first.Equals(expected.Capture()),"late join preserves orbit, battery and the full night report");
            Verify(first.SilentSeconds==21600+first.Epoch && bodies[0].Readout==expected.Readout,"silent duration on join");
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
            for(int i=0;i<2;i++)
            {
                int direction=i==0?1:-1;
                Orbit coast=null;
                double started=Time.timeAsDouble;
                double3 axis=default;
                if(!IsHost)
                {
                    var ship=bodies[i].Path.Preview();
                    ship.Advance(BinarySystem.Time-ship.Epoch);
                    axis=direction*ship.Heading;
                    double speed=ship.Speed*(i==0?.7:1.2);
                    ship.Moor(ship.RelativePosition-axis*speed-math.normalize(ship.RelativePosition),
                        ship.RelativeVelocity+axis*speed);
                    typeof(Expedition).GetProperty(nameof(game.Path)).SetValue(game,ship);
                    typeof(Expedition).GetProperty(nameof(game.InOrbit)).SetValue(game,true);
                    game.StopTurn(Quaternion.LookRotation(ship.Local(axis)));
                    coast=ship.Preview();
                }
                yield return Wait($"guest strike {direction}",()=>bodies[i].SpinStart>0,10,
                    ()=>string.Join(" ",Array.ConvertAll(crew.Pilots,p=>$"{p.Peer} orbit={p.Frame.Orbit} kg={p.Frame.Kilograms} v={p.Frame.Velocity}")));
                if(!IsHost)
                {
                    coast.Propagate(Time.timeAsDouble-started,.5,game.Path.Epoch);
                    double recoil=math.dot(coast.RelativeVelocity-game.Path.RelativeVelocity,axis);
                    double behind=math.dot(coast.RelativePosition-game.Path.RelativePosition,axis);
                    Verify(recoil>.1 && recoil<15 && Math.Abs(behind)<5,
                        $"guest flies on, recoil {recoil:F3} m/s and drift {behind:F3} m");
                }
                yield return Sync("struck"+i);
            }
            bool Struck()=>bodies[0].SpinStart>0 && bodies[1].SpinStart>0 && (bodies[1].BrokenLeaf || bodies[1].BrokenRight) &&
                bodies[1].Capture().GasUsed==Satellite.Tank &&
                (bodies[1].Spin==0 || bodies[1].Capture().SpinAxis.Equals(bodies[1].Across));
            Verify(Struck(),"strikes and leaf damage");
            string Forecast(int i)
            {
                var body=new Satellite(bodies[i].Capture());
                double at=body.SpinStart;
                body.Advance(at+30,30);
                var path=body.Path;
                string flight=$"{at:R} {path.RelativePosition.ToString("R",null)} {path.RelativeVelocity.ToString("R",null)}";
                double reach=BinarySystem.Reach(0);
                for(int n=0;n<20000 && !body.Lost && path.World==0 && math.length(path.RelativePosition)<reach;n++)
                    body.Advance(path.Epoch+1,1);
                bool escaped=path.World!=0 || math.length(path.RelativePosition)>=reach && double.IsInfinity(path.Apsides().high);
                Verify(i==0?escaped:body.Lost,$"satellite {i+1} escaped {escaped} lost {body.Lost} at {path.Epoch:R}");
                return $"{flight} {path.World} {path.Epoch:R} {path.RelativePosition.ToString("R",null)}";
            }
            string forecast=Forecast(0)+Forecast(1);
            string record=Path.Combine(Run,"flight");
            if(IsHost) File.WriteAllText(record,forecast);
            yield return Sync("forecast");
            Verify(File.ReadAllText(record)==forecast,"same paths and ends");
            double epoch=bodies[1].Path.Epoch;
            yield return Wait("orbit advances silently",()=>bodies[1].Path.Epoch>=epoch+2);
            Verify(Bytes()==2*night+empty+3*report,$"one record per change, {Bytes()} bytes");
            yield return Sync("printing");
            if(!IsHost)
            {
                if(game.Seat!=Expedition.Station.Walking) Take(Expedition.Station.Walking);
                yield return Wait("walking on own ship",()=>!game.ChangingSeat);
                int index=Array.FindIndex(Print.Table,row=>row.Makes==Inventory.Tool.Satellite);
                foreach(var (what,count) in Print.Table[index].Cost)
                    for(int i=0;i<count;i++) game.Stores.Add(Stuff.Item(what));
                Verify(game.Goods.Begin(index),"guest starts satellite print");
                game.Goods.Tick(Print.Table[index].Seconds+1);
                Verify(game.Goods.Take(),"guest takes own satellite");
                typeof(Expedition).GetProperty(nameof(game.Path)).SetValue(game,new Orbit(.2,.1,OceanWorld.World));
                typeof(Expedition).GetProperty(nameof(game.InOrbit)).SetValue(game,true);
                Place(PastSill(game.Hull)+Off(game.Hull,8,2,0));
                game.Walk.Begin(Vector3.zero);
                yield return Wait("guest holds satellite on line",()=>game.RelayHands!=null);
            }
            else yield return Wait("host sees guest satellite freight",()=>Find(1)?.Mirror?.CarriedBy(1) is { Relay:true,Kilograms:20 });
            var beforeRelease=crew.ParkedMeter;
            if(IsHost) crew.CutRelease=true;
            yield return Sync("kit");
            if(!IsHost)
            {
                IEnumerator Hold(Key key,string label,Func<bool> ready)
                {
                    KeyState(key);
                    yield return null;
                    InputSystem.Update();
                    yield return Wait(label,ready,5,()=>game.RelayHands?.Action);
                    KeyState();
                    yield return null;
                }
                yield return Hold(Key.L,"left leaf opens",()=>game.RelayHands?.Left==1);
                yield return Hold(Key.L,"right leaf opens",()=>game.RelayHands?.Right==1);
                KeyState(Key.G);
                yield return null;
                KeyState();
            }
            yield return Wait("reconnected after lost release answer",()=>crew.ParkedMeter!=null && crew.ParkedMeter!=beforeRelease,60);
            yield return Wait("guest release reaches both pilots",()=>bodies.Count==3 && bodies[2].Id==3 &&
                bodies[2].Open && bodies[2].Panels==new Vector3(1,1,0) && bodies[2].Across.sqrMagnitude>.999f);
            yield return Wait("only the guest case debited once",()=> (IsHost?Find(1).Mirror:game.Manifest).CarriedBy(1)==null &&
                bodies.Count==3 && !crew.Releasing);
            var panels=bodies[2].Panels;
            var prior=crew.ParkedMeter;
            if(!IsHost) bodies.Clear();
            yield return Sync("cut");
            if(IsHost) crew.CutGuest();
            yield return Wait("all satellites after reconnect",()=>crew.ParkedMeter!=prior && Bytes()==night+report+empty &&
                bodies.Count==3 && bodies[0].Packet.Equals(first.Packet) && bodies[1].Packet.Received &&
                bodies[0].Id==1 && bodies[1].Id==2 && bodies[1].Open && Struck() &&
                bodies[2].Across.sqrMagnitude>.999f && bodies[2].Panels.Equals(panels),60);
            Verify(Forecast(0)+Forecast(1)==forecast,"same paths and ends after reconnect");
            Verify(bodies[0].SilentSeconds==21600+bodies[0].Path.Epoch,"silent duration after reconnect");
            yield return Sync("complete");
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    internal sealed class CrewSatellites : CrewReplica
    {
        internal const int RecordBytes=222;
        readonly SatelliteRecord[] solo;
        readonly Dictionary<int,(Satellite body,bool held,bool open,bool lost,double? pass)> sent=new();

        internal CrewSatellites(CrewSession crew,Expedition game):base(crew,game)
        {
            solo=game.Satellites.ConvertAll(s=>s.Capture()).ToArray();
            game.RestoreSatellites(crew.ResumingSatellites);
        }

        public override void Dispose() => game.RestoreSatellites(solo);

        internal override void Joined(int peer)
        {
            Left(peer);
            foreach(var body in game.Satellites) Publish(body,peer);
        }

        readonly Dictionary<int,Orbit> flights=new();
        readonly Dictionary<int,SatelliteSuit> suits=new();
        internal override void Left(int peer)
        {
            flights.Remove(peer);
            suits.Remove(peer);
        }

        void Suit(CrewPilot pilot,Orbit ship)
        {
            ref var f=ref pilot.Frame;
            bool prior=suits.Remove(pilot.Peer,out var start);
            if(!f.Floating || f.Seated || f.Deck!=pilot.Peer) return;
            var now=new SatelliteSuit(ship,f.Rotation.normalized,f.Feet,f.Facing.normalized,f.Walking);
            suits[pilot.Peer]=now;
            if(!prior) return;
            double dt=now.Epoch-start.Epoch;
            if(dt<=0 || dt>.25 || math.length(now.Waist-start.Waist-now.Velocity*dt)>2+100*dt*dt) return;
            foreach(var body in game.Satellites)
            {
                if(body==game.RelayHands?.Caught || !body.Bump(start,now,out var reaction)) continue;
                Changed(body);
                crew.Get<CrewContacts>().SuitHit(pilot,reaction);
            }
        }

        // Consume every accepted hull sample, including two in the same host
        // frame. A body-only packet can advance the pilot stamp without flying.
        internal void Flight(CrewPilot pilot)
        {
            ref var f=ref pilot.Frame;
            if(game.Satellites.Count==0 || pilot.Aboard!=pilot.Peer || !f.Orbit || f.InTransfer ||
                f.Lost || f.Warp!=1 || f.Kilograms<pilot.Hull.DryKg || System.Math.Abs(BinarySystem.Time-f.Epoch)>.5)
            {
                Left(pilot.Peer);
                return;
            }
            if(!flights.TryGetValue(pilot.Peer,out var ship))
            {
                ship=new Orbit(f.World,default,default,f.Epoch);
                ship.Follow(f);
                flights.Add(pilot.Peer,ship);
                Suit(pilot,ship);
                return;
            }
            double since=ship.Epoch,dt=f.Epoch-since;
            if(dt<=0) return;
            int world=ship.World;
            var start=ship.RelativePosition;
            var velocity=ship.RelativeVelocity;
            ship.Follow(f);
            if(world!=ship.World || dt>.25) { suits.Remove(pilot.Peer); return; }
            // Flight integrates frame time. The shared clock slews during
            // sync, so allow that difference only along the flight vector.
            const double rate=BinarySystem.CrewClock.MaxCorrection;
            var travel=ship.RelativePosition-start;
            var mean=(velocity+ship.RelativeVelocity)*.5;
            double elapsed=math.clamp(math.dot(travel,mean)/math.max(1,math.lengthsq(mean)),
                dt/(1+rate),dt/(1-rate));
            if(math.length(travel-mean*elapsed)>2+100*dt*dt) { suits.Remove(pilot.Peer); return; }
            Suit(pilot,ship);
            var rotation=f.Rotation.normalized;
            foreach(var body in game.Satellites)
            {
                var path=body.Path;
                if(path.World!=world) continue;
                double lag=ship.Epoch-path.Epoch;
                double reach=pilot.Hull.Reach+50+dt*math.length(ship.RelativeVelocity-path.RelativeVelocity);
                if(math.lengthsq(path.RelativePosition+lag*path.RelativeVelocity-ship.RelativePosition)>reach*reach) continue;
                if(!body.Sweep(ship,start,since,rotation,f.Kilograms,out var point,out var recoil,pilot.Hull)) continue;
                Changed(body);
                crew.Get<CrewContacts>().SatelliteHit(pilot,point,recoil,ship.PlanetFrame(rotation*recoil));
                // Only the pilot can change the measured flight.
                ship.Follow(f);
            }
        }

        // Free flight and sun tracking run locally. Send the transitions
        // into and out of the hand even when a pilot simply loses the grip.
        internal override void Tick(float dt,bool publish)
        {
            if(!publish || !crew.IsHost) return;
            foreach(var body in game.Satellites)
            {
                if(sent.TryGetValue(body.Id,out var last) && last.body==body &&
                    last.held==(game.RelayHands?.Caught==body) && last.open==body.Open && last.lost==body.Lost &&
                    last.pass==Pass(body)) continue;
                Changed(body);
            }
        }

        static double? Pass(Satellite body) => body.Packet.Received ? body.Packet.Epoch : null;

        // Host writes that alter the orbit in place also call this.
        internal void Changed(Satellite body)
        {
            if(!crew.IsHost) return;
            sent[body.Id]=(body,game.RelayHands?.Caught==body,body.Open,body.Lost,Pass(body));
            Publish(body,-1);
        }

        // Keep every bit of the starting state for the next integration step.
        static void Walk(CrewWire w,ref SatelliteRecord s)
        {
            w.Int(ref s.Id,1,int.MaxValue);
            s.Home=(ushort)w.Bits(s.Home,16);
            w.Raw(ref s.Charge); w.Raw(ref s.SilentSeconds);
            w.Flag(ref s.Lost);
            Throw(w,ref s);
            w.Raw(ref s.SpinAxis.x); w.Raw(ref s.SpinAxis.y); w.Raw(ref s.SpinAxis.z);
            w.Raw(ref s.GasUsed);
            w.Raw(ref s.Spin); w.Raw(ref s.SpinStart); w.Flag(ref s.BrokenLeaf); w.Flag(ref s.BrokenRight);

            ref var p=ref s.Packet;
            w.Flag(ref p.Received);
            if(!p.Received) return;
            w.Flag(ref p.HasHall);
            w.Int(ref p.World,0,OceanWorld.WorldCount-1);
            w.Raw(ref p.Epoch); w.Raw(ref p.East); w.Raw(ref p.North);
            w.Raw(ref p.Stored); w.Raw(ref p.Celsius);
            if(!double.IsFinite(p.Epoch) || !double.IsFinite(p.East) || !double.IsFinite(p.North) ||
                !double.IsFinite(p.Stored) || !double.IsFinite(p.Celsius)) w.Refuse();

            ref var n=ref p.Night;
            w.Flag(ref n.Recorded);
            if(!n.Recorded) return;
            w.Flag(ref n.Partial); w.Flag(ref n.HasHall);
            w.Flag(ref n.HeatingOff); w.Flag(ref n.ShipFed);
            n.Hall=(ushort)w.Bits(n.Hall,16);
            w.Raw(ref n.First); w.Raw(ref n.Last);
            w.Raw(ref n.LowKWh); w.Raw(ref n.LowCelsius);
            if(!double.IsFinite(n.First) || !double.IsFinite(n.Last) ||
                !double.IsFinite(n.LowKWh) || !double.IsFinite(n.LowCelsius)) w.Refuse();
        }

        internal static void Throw(CrewWire w,ref SatelliteRecord s)
        {
            w.Int(ref s.World,0,OceanWorld.WorldCount-1);
            w.Raw(ref s.Epoch);
            w.Raw(ref s.Position.x); w.Raw(ref s.Position.y); w.Raw(ref s.Position.z);
            w.Raw(ref s.Velocity.x); w.Raw(ref s.Velocity.y); w.Raw(ref s.Velocity.z);
            w.Raw(ref s.Normal.x); w.Raw(ref s.Normal.y); w.Raw(ref s.Normal.z);
            w.Raw(ref s.Across.x); w.Raw(ref s.Across.y); w.Raw(ref s.Across.z);
            w.Raw(ref s.Panels.x); w.Raw(ref s.Panels.y); w.Raw(ref s.Panels.z);
            w.Flag(ref s.Open);
        }

        void Publish(Satellite body,int target)
        {
            var s=body.Capture();
            var w=CrewWire.Writer(RecordBytes).Write();
            Walk(w,ref s);
            if(!w.Ok || !s.Valid) throw new System.InvalidOperationException($"Invalid satellite {body.Id}");
            Send(w.Written.ToArray(),target);
        }

        internal override Verdict Receive(int source,BinaryReader r)
        {
            if(crew.IsHost || source!=0) return Verdict.Malformed;
            var w=new CrewWire().Read(r.ReadBytes((int)(r.BaseStream.Length-r.BaseStream.Position)));
            SatelliteRecord s=default;
            Walk(w,ref s);
            if(!w.Finished || !s.Valid) return Verdict.Malformed;
            var bodies=game.Satellites;
            int at=bodies.FindIndex(body=>body.Id==s.Id);
            if(at<0) bodies.Add(new Satellite(s));
            else
            {
                bodies[at].Hide();
                bodies[at]=new Satellite(s);
            }
            return Verdict.Applied;
        }
    }

    public sealed partial class CrewSession
    {
        // One throw in flight per pilot. Keep the decision across a socket
        // replacement, including a refusal. A new number cannot reuse a case.
        readonly Dictionary<int,(CrewRequest request,CrewAnswer answer)> releases=new();
        readonly HashSet<Guid> deployed=new();
        CrewRequest? pendingRelease;
        internal bool Releasing => pendingRelease.HasValue;

        internal void RequestRelease(Shipment job,SatelliteRecord release)
        {
            if(Returning || Releasing) return;
            Record(Me,game.CaptureShip());
            // Printing and throwing can fall within a single roster interval.
            if(NewFreight() || core.rosterDue) SendCargo();
            Ask(new CrewRequest { What=CrewAsk.Satellite,Ship=LocalPeer,Body=Me.Frame,
                Cargo=Guid.ParseExact(job.Id,"N"),Revision=job.Revision,Release=release });
        }

        void RetryRelease()
        {
            if(pendingRelease is not { } request || Returning) return;
            asked[request.Number]=Time.unscaledTimeAsDouble+CrewRequest.Patience;
            Post(0,request);
        }

        bool PriorRelease(in CrewRequest r)
        {
            if(!releases.TryGetValue(r.Actor,out var last) || unchecked((int)(r.Number-last.request.Number))>0) return false;
            Reply(r.Actor,r.Number,r.Equals(last.request)?last.answer:CrewAnswer.Stale);
            return true;
        }

        CrewAnswer DeploySatellite(CrewPilot actor,in CrewRequest r)
        {
            if(game==null) return CrewAnswer.Unfit;
            if(actor.Aboard!=actor.Peer || r.Ship!=actor.Peer || r.Body.Deck!=actor.Peer)
                return CrewAnswer.Aboard;
            var job=actor.Mirror?.CarriedBy(actor.Peer);
            if(job is not { Relay:true } || !Same(job,r.Cargo) || job.Revision!=r.Revision || deployed.Contains(r.Cargo))
                return CrewAnswer.Stale;
            var ship=actor.Frame;
            var s=r.Release;
            s.Id=game.NextSatelliteId();
            if(!s.Valid || s.Across.sqrMagnitude<.999f || s.Open!=(s.Panels.y==1) ||
                s.Panels.y>0 && s.Panels.x!=1 || !ship.Orbit || ship.InTransfer || ship.Lost ||
                s.World!=ship.World || r.Body.Seated || !r.Body.Floating || r.Body.Rail==0 ||
                r.Body.Hauling || r.Body.Gripping || !Credible(actor,actor,r.Body)) return CrewAnswer.Unfit;

            // Compare at the throw epoch. The last ship pose may precede or
            // follow the hand, and a ship in orbit travels kilometres a second.
            double dt=s.Epoch-ship.Epoch;
            var position=Orbit.Radial(ship.Latitude,ship.Longitude)*(OceanWorld.RadiusOf(ship.World)+ship.Altitude);
            var frame=new Orbit(ship.World,position,default,ship.Epoch);
            var velocity=frame.Inertial(ship.Velocity);
            if(Math.Abs(dt)>3 || math.length(s.Position-position-dt*velocity)>64+10*dt*dt ||
                math.length(s.Velocity-velocity)>64+20*Math.Abs(dt)) return CrewAnswer.Reach;
            ushort home=Satellite.ReleaseHome(game.Home.Ledger.Sites,ship.World,actor.Peer)?.Id??0;
            var orbit=new Orbit(s.World,s.Position,s.Velocity,s.Epoch);
            var satellite=new Satellite(s.Id,home,orbit,s.Normal,s.Open) { Across=s.Across, Panels=s.Panels };
            deployed.Add(r.Cargo);
            game.Satellites.Add(satellite);
            Get<CrewSatellites>().Changed(satellite);
            FreightChanged();
            return CrewAnswer.Done;
        }
    }

    public sealed partial class CourierManifest
    {
        // The answer may arrive after the pilot has put the case down.
        internal Shipment Released(Guid id)
        {
            string cargo=id.ToString("N");
            for(int slot=0;slot<Capacity;slot++)
                if(this[slot] is { Relay:true } job && job.Id==cargo)
                {
                    Remove(slot);
                    return job;
                }
            return null;
        }
    }

    public sealed partial class Expedition
    {
        internal void AcceptRelease(Guid id)
        {
            if(Manifest.Released(id)!=null) FinishRelease();
        }
    }
}

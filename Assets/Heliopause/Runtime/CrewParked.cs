using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class CrewSession
    {
        // No pilot, seat, manifest or network identity belongs to these hulls.
        sealed class ParkedHull
        {
            internal ShipRecord Record;
            internal ShipType Type;
            internal Place Place;
            internal Quaternion Pose;
            internal CrewDamage.Snapshot Damage;
            internal CrewShip View;
            KestrelModel source;
            KestrelDrives ports;
            bool failed;

            internal bool Prepare(Expedition game)
            {
                if(failed) return false;
                if(View!=null) return true;
                try
                {
                    var model=game.Model;
                    if(Type!=model.Type)
                    {
                        model=source=KestrelModel.Load(model.transform.parent,Type);
                        ports=CrewDisplay.PrepareSource(model);
                    }
                    View=new CrewShip(game,model);
                    return true;
                }
                catch(Exception error)
                {
                    // Only a replacement roster should try this hull again.
                    failed=true;
                    Dispose();
                    Debug.LogException(error);
                    return false;
                }
            }

            internal void Dispose()
            {
                View?.Dispose();
                View=null;
                ports?.Dispose();
                ports=null;
                if(source) UnityEngine.Object.Destroy(source.gameObject);
                source=null;
            }
        }

        readonly List<ParkedHull> parked=new();

        void ClearParked()
        {
            foreach(var hull in parked) hull.Dispose();
            parked.Clear();
        }

        internal void SetParked(ShipRecord[] ships)
        {
            if(Active && !IsHost) throw new InvalidOperationException("Only the host can park ships.");
            if(ships?.Length>JourneyRecord.ParkedLimit) throw new ArgumentException("Too many parked ships.");
            ClearParked();
            if(ships!=null) foreach(var ship in ships)
            {
                var type=ShipType.Find(ship.Ship);
                if(type?.Model==null) continue;
                var port=ship.Port;
                parked.Add(new ParkedHull {
                    Record=ship,Type=type,Place=new Place(port.World,port.East,port.North,port.Deck),Pose=port.Pose,
                    Damage=new CrewDamage.Snapshot {
                        Revision=1,LostGear=ship.LostGear,Strikes=ship.Strikes??Array.Empty<HullDamage.StrikeRecord>(),
                        Frames=ship.Frames??Array.Empty<HullDamage.FrameRecord>(),Scour=ship.Scour,
                        Erosion=(byte)Mathf.RoundToInt(255*ship.Erosion),Ice=ship.Ice,Drift=CrewDamage.Snapshot.PackDrift(ship.Drift)
                    }
                });
            }
            Get<CrewParked>()?.Changed();
        }

        // A pilot's hull is fixed for the lifetime of a roster and its replicas.
        // Reopen both ends through the usual saved crew flight with fresh rosters.
        static (string name,string address,string shelf,bool host,uint seed,HomeRecord homes)? reload;
        internal HomeRecord ChangingHomes { get; private set; }
        float rejoinUntil,retryJoin;
        uint? expectedSeed;

        internal bool BoardParked(ShipRecord ship)
        {
            if(!IsHost || Visiting || !Keep(true)) return false;
            int index=own.Parked==null ? -1 : Array.IndexOf(own.Parked,ship);
            if(index<0) return false;
            var current=own.Copy();
            current.Port=current.Now.Mark;
            var next=current.Board(index);
            if(!notes.Write(next)) return false;
            Farewell(CrewHost.Kind.ChangeShip);
            ReloadCrew(next.Hull,next.Seed,true);
            return true;
        }

        void ReloadCrew(ShipType hull,uint session,bool host)
        {
            var homes=OwnHomes && Active ? Get<CrewHomes>().ForChange() : null;
            reload=(typedName,Address,Shelf,host,session,homes);
            Dispose();
            game.ReloadCrew(hull,session);
        }

        // A failed live return opens setup once, without dialing again.
        static (string address,string reason)? failedReturn;
        internal string RetryAddress;

        internal void OpenAfterLoad()
        {
            OpenMenu();
            if(failedReturn is { } failure)
            {
                failedReturn=null;
                RetryAddress=failure.address;
                Status=failure.reason;
                return;
            }
            if(reload is not { } resume) return;
            reload=null;
            (Name,Address,Shelf)=(resume.name,resume.address,resume.shelf);
            ChangingHomes=resume.homes;
            expectedSeed=resume.seed;
            continuing=resume.host;
            Connect(resume.host);
            if(!resume.host)
            {
                rejoinUntil=deadline=Time.unscaledTime+(float)Patience;
                Status="The host is changing ships. Rejoining crew.";
            }
        }

        internal void ParkForCheck(int? hull,Place place=default)
        {
            if(hull==null) { SetParked(null); return; }
            if(!game.Model || ShipType.Find(hull.Value)?.Model==null) throw new ArgumentException("Expected a modelled hull.");
            if(!OceanWorld.TryLand(place.World,place.East,place.North,out _,out var normal))
                throw new ArgumentException("Expected a landing site.");
            SetParked(new[]{new ShipRecord { Ship=hull.Value,Port=new Mooring {
                World=place.World,East=place.East,North=place.North,Deck=(float)place.Level,
                Pose=Quaternion.FromToRotation(Vector3.up,normal) } }});
        }

        internal ShipRecord AtParkedDoor(Ray ray,float limit)
        {
            foreach(var hull in parked)
            {
                if(hull.Record==null || hull.View==null || !CrewCoordinates.Relative(Berth,hull.Place,out var at,out var basis)) continue;
                var entry=hull.Type.Entry;
                var inverse=Quaternion.Inverse(basis*hull.Pose);
                var eye=inverse*(ray.origin-at);
                var look=inverse*ray.direction;
                if(eye.x*entry.Out<entry.Seal || look.x*entry.Out>=0) continue;
                float reach=(entry.Out*entry.Seal-eye.x)/look.x;
                if(reach>limit) continue;
                var hit=eye+reach*look;
                if(Mathf.Abs(hit.z-entry.Z)<=entry.Reach && hit.y is >=-.5f and <=2.4f) return hull.Record;
            }
            return null;
        }

        internal void PresentParked()
        {
            if(parked.Count==0 || !game.Model) return;
            var observer=Berth;
            foreach(var hull in parked)
            {
                if(observer.Orbit || observer.InTransfer || !CrewCoordinates.Relative(observer,hull.Place,out var at,out var basis) ||
                    (game.eyes.transform.position-at).sqrMagnitude>CrewInterest.Sight*CrewInterest.Sight)
                {
                    hull.View?.Hide();
                    continue;
                }
                if(!hull.Prepare(game)) continue;
                hull.View.Stand(at,basis*hull.Pose,hull.Damage);
            }
        }

        // One ordered replacement, including an empty list on rejoin after a removal.
        sealed class CrewParked : CrewReplica
        {
            internal CrewParked(CrewSession crew,Expedition game):base(crew,game) {}

            internal override void Joined(int peer) => Changed(peer);

            internal void Changed(int peer=-1)
            {
                using var stream=new MemoryStream();
                using var writer=new BinaryWriter(stream);
                writer.Write((byte)crew.parked.Count);
                foreach(var hull in crew.parked)
                {
                    writer.Write((byte)hull.Type.Id);
                    writer.Write((byte)hull.Place.World);
                    writer.Write(hull.Place.East);
                    writer.Write(hull.Place.North);
                    writer.Write((float)hull.Place.Level);
                    writer.Write(hull.Pose.x);
                    writer.Write(hull.Pose.y);
                    writer.Write(hull.Pose.z);
                    writer.Write(hull.Pose.w);
                    writer.Write(CrewDamage.Encode(hull.Damage));
                }
                Send(stream.ToArray(),peer);
            }

            internal override Verdict Receive(int source,BinaryReader reader)
            {
                if(crew.IsHost || source!=0) return Verdict.Malformed;
                int count=reader.ReadByte();
                if(count>JourneyRecord.ParkedLimit) return Verdict.Malformed;
                var next=new ParkedHull[count];
                for(int i=0;i<count;i++)
                {
                    var type=ShipType.Find(reader.ReadByte());
                    int world=reader.ReadByte();
                    double east=reader.ReadDouble(),north=reader.ReadDouble();
                    float level=reader.ReadSingle();
                    var pose=new Quaternion(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                    if(type?.Model==null || !Place.Valid(world,east,north) || !(level is >=-400 and <=10000) ||
                        !(Quaternion.Dot(pose,pose) is >.999f and <1.001f)) return Verdict.Malformed;
                    var damage=CrewDamage.ReadSnapshot(reader);
                    if(damage==null || damage.Holes.Length!=0 || damage.LostLights.Length!=0) return Verdict.Malformed;
                    next[i]=new ParkedHull { Type=type,Place=new Place(world,east,north,level),Pose=pose,Damage=damage };
                }
                if(reader.BaseStream.Position!=reader.BaseStream.Length) return Verdict.Malformed;
                crew.ClearParked();
                crew.parked.AddRange(next);
                return Verdict.Applied;
            }
        }
    }
}

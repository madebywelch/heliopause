using System.Collections.Generic;
using System.IO;
using static Heliopause.OceanWorld;
using Action=Heliopause.KeeperTray.Action;

namespace Heliopause
{
    // Only the pilot can change their pack. Reserve the town on the host
    // while they check space and cost again, then publish the agreed change.
    internal sealed class CrewTrays : CrewReplica
    {
        enum Op : byte { Request, Grant, Reject, Commit, Cancel, State, Case }
        readonly Dictionary<uint,KeeperTray> trays;
        readonly Dictionary<string,FounderCargo> cases;
        readonly KeeperTray[] solo;
        readonly FounderCargo[] soloCases;
        readonly Dictionary<int,KeeperTray> reserved=new();
        Action pending;
        LifeTown requested;
        int mouth;

        internal CrewTrays(CrewSession crew,Expedition game):base(crew,game)
        {
            trays=game?.Trays??new Dictionary<uint,KeeperTray>();
            cases=game?.FounderCases??new Dictionary<string,FounderCargo>(System.StringComparer.OrdinalIgnoreCase);
            if(game==null) return;
            solo=game.SaveTrays();
            soloCases=game.SaveCases();
            game.RestoreCases(crew.ResumingCases);
            game.RestoreTrays(crew.ResumingTrays);
        }

        public override void Dispose()
        {
            if(game==null) return;
            game.RestoreTrays(solo);
            game.RestoreCases(soloCases);
        }
        internal override void Left(int peer) => reserved.Remove(peer);
        internal override void Joined(int peer)
        {
            foreach(var tray in trays.Values) Publish(tray,peer);
            foreach(var cargo in cases.Values) PublishCase(cargo,peer);
        }

        internal bool Busy(uint town)
        {
            foreach(var tray in reserved.Values) if(tray.town==town) return true;
            return false;
        }

        internal bool UpdateFounders(KeeperTray tray)
        {
            if(!crew.IsHost || Busy(tray.town)) return false;
            trays[tray.town]=tray;
            Publish(tray);
            return true;
        }

        internal void PublishCase(FounderCargo cargo,int peer=-1) => Send(CasePacket(cargo),peer);

        internal static byte[] CasePacket(FounderCargo cargo)
        {
            using var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes);
            w.Write((byte)Op.Case);
            w.Write(cargo.town);
            cargo.bed.Write(w);
            w.Write(cargo.site);
            w.Write(cargo.fitting);
            w.Write(cargo.first??"");
            w.Write(cargo.second??"");
            w.Write(cargo.tray);
            w.Write(cargo.exposure);
            w.Write(cargo.feedSeconds);
            w.Write(cargo.broodSeconds);
            w.Write(cargo.youngFeedSeconds);
            w.Write(cargo.breadSeconds);
            w.Write((byte)cargo.state);
            return bytes.ToArray();
        }

        internal void Publish(KeeperTray tray,int peer=-1)
        {
            using var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes);
            w.Write((byte)Op.State);
            w.Write(tray.town);
            w.Write((byte)tray.door);
            w.Write((byte)tray.count);
            w.Write((ushort)tray.picked);
            w.Write(tray.sunrise);
            tray.founders.Write(w);
            Send(bytes.ToArray(),peer);
        }

        internal void Use(LifeTown town,int i,Action action)
        {
            if(crew.IsHost)
            {
                if(!Busy(town.Seed) && game.UseTray(town,i,action)) Publish(trays[town.Seed]);
                else game.CrewNotice("Tray changed, try again");
                return;
            }
            if(pending!=Action.None) return;
            (pending,requested,mouth)=(action,town,i);
            using var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes);
            w.Write((byte)Op.Request);
            w.Write(town.Column);
            w.Write(town.Row);
            w.Write(town.Seed);
            w.Write((byte)i);
            w.Write((byte)action);
            Send(bytes.ToArray(),0);
        }

        bool Reserve(int peer,int column,int row,uint seed,int i,Action action)
        {
            if(reserved.ContainsKey(peer) || Busy(seed) || Vessel(peer) is not {} ship || Pilot(peer) is not {} pilot) return false;
            var f=ship.Frame;
            var p=pilot.Frame;
            if(f.World!=Ochre || f.Orbit || f.InTransfer || !p.Outside || p.Lost) return false;
            var feet=f.Rotation*p.Feet;
            double radius=RadiusOf(Ochre),x=f.Latitude*radius+feet.x,z=f.Longitude*radius+feet.z;
            if(LifeTown.At(column,row) is not {} town || town.Seed!=seed || i>=town.Mouths.Length) return false;
            var m=town.Mouths[i];
            double dx=x-m.East,dz=ImpactField.Wrap(Ochre,z-m.North);
            if(!(dx*dx+dz*dz<=36)) return false;
            trays.TryGetValue(seed,out var next);
            if(!next.Change(town,i,action,BinarySystem.Time)) return false;
            reserved[peer]=next;
            return true;
        }

        internal override Verdict Receive(int source,BinaryReader r)
        {
            if(crew.IsHost!=(source!=0)) return Verdict.Malformed;
            long size=r.BaseStream.Length-r.BaseStream.Position;
            var op=(Op)r.ReadByte();
            if(crew.IsHost)
            {
                if(op==Op.Request && size==15)
                {
                    int column=r.ReadInt32(),row=r.ReadInt32();
                    uint seed=r.ReadUInt32();
                    int i=r.ReadByte();
                    var action=(Action)r.ReadByte();
                    if(i>=10 || action is <Action.Gather or >Action.Recover ||
                        column< -LifeTown.Rows || column>LifeTown.Rows || row< -LifeTown.Rows || row>LifeTown.Rows) return Verdict.Malformed;
                    bool ok=Reserve(source,column,row,seed,i,action);
                    Send(new[]{(byte)(ok?Op.Grant:Op.Reject)},source);
                    return Verdict.Applied;
                }
                if(size!=1 || op is not (Op.Commit or Op.Cancel)) return Verdict.Malformed;
                if(!reserved.Remove(source,out var tray)) return Verdict.Ignored;
                if(op==Op.Commit)
                {
                    trays[tray.town]=tray;
                    Publish(tray);
                }
                return Verdict.Applied;
            }
            if(op==Op.Case && size>=53+FounderBed.Bytes && size<=53+FounderBed.Bytes+6*FounderCargo.Letters)
            {
                var cargo=new FounderCargo {town=r.ReadUInt32(),bed=FounderBed.Read(r),site=r.ReadUInt16(),fitting=r.ReadUInt16()};
                cargo.first=r.ReadString();
                cargo.second=r.ReadString();
                cargo.tray=r.ReadUInt16();
                cargo.exposure=r.ReadDouble();
                cargo.feedSeconds=r.ReadDouble();
                cargo.broodSeconds=r.ReadDouble();
                cargo.youngFeedSeconds=r.ReadDouble();
                cargo.breadSeconds=r.ReadDouble();
                if(!(cargo.feedSeconds is >=0 and <=FounderCargo.RationSeconds) ||
                   !cargo.ValidBread || !(cargo.broodSeconds is >=0 and <=FounderCargo.GrownAt) ||
                   !(cargo.youngFeedSeconds is >=0 and <=FounderCargo.RationSeconds)) return Verdict.Malformed;
                cargo.state=(CellarerRoom.Condition)r.ReadByte();
                if(!cargo.Valid || cargo.state>CellarerRoom.Condition.Unsupported || r.BaseStream.Position!=r.BaseStream.Length ||
                    FounderCargo.Tag(cargo.first)!=cargo.first || FounderCargo.Tag(cargo.second)!=cargo.second)
                    return Verdict.Malformed;
                if(cargo.exposure>=FounderCargo.Limit) cases.Remove(cargo.bed.id);
                else
                {
                    if(cargo.Awake && cases.TryGetValue(cargo.bed.id,out var prior))
                        cargo.released=prior.Awake?prior.released:BinarySystem.Time;
                    cases[cargo.bed.id]=cargo;
                }
                return Verdict.Applied;
            }
            if(op==Op.State && size==17+FounderBed.Bytes)
            {
                var tray=new KeeperTray {town=r.ReadUInt32(),door=r.ReadByte(),count=r.ReadByte(),picked=r.ReadUInt16(),sunrise=r.ReadDouble(),founders=FounderBed.Read(r)};
                if(!tray.Valid) return Verdict.Malformed;
                trays[tray.town]=tray;
                return Verdict.Applied;
            }
            if(size!=1 || op is not (Op.Grant or Op.Reject)) return Verdict.Malformed;
            if(pending==Action.None) return Verdict.Ignored;
            trays.TryGetValue(requested.Seed,out var before);
            bool paid=op==Op.Grant && before.Exchange(pending,game.Pack.Store,true);
            if(paid) game.Fauna?.Colonies.TapTray(requested,mouth,pending);
            pending=Action.None;
            requested=null;
            if(op==Op.Grant) Send(new[]{(byte)(paid?Op.Commit:Op.Cancel)},0);
            if(!paid) game.CrewNotice("Tray or pack changed, try again");
            return Verdict.Applied;
        }
    }
}

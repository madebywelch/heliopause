using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The herd's observer knows about meals. Only the host removes a pat.
    internal sealed class CrewDung : CrewReplica
    {
        enum Op : byte { Drop, Weather, Pick, Return }
        readonly List<DungPat> pats;
        readonly DungPat[] solo;
        // A guest may lose the last free slot between reaching and receiving.
        readonly Dictionary<int,DungPat> handed=new();
        internal override void Left(int peer) => handed.Remove(peer);

        internal CrewDung(CrewSession crew,Expedition game):base(crew,game)
        {
            pats=game?.Dung??new List<DungPat>();
            if(game==null) return;
            solo=pats.ToArray();
            game.RestoreDung(crew.ResumingDung);
        }

        public override void Dispose() => game?.RestoreDung(solo);

        internal bool Local => Authority(crew.LocalPeer,CrewWildlife.AuthorityRadius)==crew.LocalPeer;

        void Publish(Op op,DungPat pat,int winner=-1,int target=-1)
        {
            using var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes);
            w.Write((byte)op);
            w.Write(pat.id);
            if(op==Op.Pick) w.Write(winner);
            else if(op!=Op.Return)
            {
                if(op==Op.Drop) { w.Write(pat.east); w.Write(pat.north); w.Write((byte)pat.units); w.Write(pat.pellets); }
                w.Write(pat.dry);
                w.Write(Mathf.Min(1,pat.rain));
            }
            Send(bytes.ToArray(),target);
        }

        internal override void Joined(int peer)
        {
            foreach(var pat in pats) Publish(Op.Drop,pat,target:peer);
        }

        internal bool Drop(DungPat pat)
        {
            if(!Local || !crew.IsHost && !pat.Drop(pats,preview:true)) return false;
            return Submit(Op.Drop,pat);
        }

        // The keeper clock runs on the host, even on a headless listener
        // where the observer sending weather is a guest.
        internal bool LeavePellets(DungPat pat)
        {
            if(!crew.IsHost) return false;
            pat.id=BitConverter.ToInt64(Guid.NewGuid().ToByteArray(),0);
            if(!Apply(Op.Drop,pat,-1)) return false;
            Publish(Op.Drop,pat);
            return true;
        }

        internal void Expose(DungPat pat) => Submit(Op.Weather,pat);
        internal void Pick(DungPat pat) => Submit(Op.Pick,pat,crew.LocalPeer);

        bool Submit(Op op,DungPat pat,int winner=-1)
        {
            if(!crew.IsHost) Publish(op,pat,winner,0);
            else if(Apply(op,pat,winner)) Publish(op,pat,winner);
            else return false;
            return true;
        }

        bool Apply(Op op,DungPat pat,int winner)
        {
            int i=DungPat.Index(pats,pat.id);
            if(op==Op.Drop) return i<0 && pat.Drop(pats);
            if(i<0) return false;
            if(op==Op.Weather)
            {
                if(pat.rain>=1) pats.RemoveAt(i);
                else pats[i]=pat;
                return true;
            }
            if(winner!=crew.LocalPeer)
            {
                pats.RemoveAt(i);
                return true;
            }
            if(game.TakePat(pat.id,game.Pack.Store)) return true;
            if(!crew.IsHost)
            {
                pats.RemoveAt(i);
                Publish(Op.Return,pat,target:0);
                game.CrewNotice("Pack full");
            }
            return false;
        }

        internal override Verdict Receive(int source,BinaryReader r)
        {
            if(crew.IsHost!=(source!=0)) return Verdict.Malformed;
            var op=(Op)r.ReadByte();
            long id=r.ReadInt64();
            int i=DungPat.Index(pats,id);
            var pat=i<0?new DungPat{id=id}:pats[i];
            if(op==Op.Return)
            {
                if(!crew.IsHost || r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
                if(!handed.TryGetValue(source,out var given) || given.id!=id) return Verdict.Ignored;
                handed.Remove(source);
                Submit(Op.Drop,given);
                return Verdict.Applied;
            }
            int winner=-1;
            if(op==Op.Pick)
            {
                winner=r.ReadInt32();
                if(winner<0 || crew.IsHost && winner!=source) return Verdict.Malformed;
            }
            else
            {
                if(op==Op.Drop) { pat.east=r.ReadDouble(); pat.north=r.ReadDouble(); pat.units=r.ReadByte(); pat.pellets=r.ReadBoolean(); }
                else if(op!=Op.Weather) return Verdict.Malformed;
                pat.dry=r.ReadSingle();
                pat.rain=r.ReadSingle();
                if(!(pat.dry is >=0 and <=1 && pat.rain is >=0 and <=1) || op==Op.Drop && !pat.Valid) return Verdict.Malformed;
            }
            if(r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
            if(op!=Op.Drop && i<0) return Verdict.Ignored;
            if(crew.IsHost)
            {
                if(Vessel(source) is not {} ship || Pilot(source) is not {} pilot) return Verdict.Ignored;
                var f=ship.Frame;
                var p=pilot.Frame;
                if(f.World!=0 || f.Orbit || f.InTransfer || p.Lost) return Verdict.Ignored;
                var feet=p.Outside?f.Rotation*p.Feet:Vector3.zero;
                double radius=OceanWorld.RadiusOf(0);
                double d=pat.Distance(f.Latitude*radius+feet.x,f.Longitude*radius+feet.z);
                if(op==Op.Pick ? !p.Outside || d>36 :
                    d>400*400 || Authority(source,CrewWildlife.AuthorityRadius)!=source) return Verdict.Ignored;
            }
            if(!Apply(op,pat,winner)) return Verdict.Ignored;
            if(crew.IsHost)
            {
                if(op==Op.Pick) handed[source]=pat;
                Publish(op,pat,winner);
            }
            return Verdict.Applied;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;

namespace Heliopause
{
    // What anybody's scan found in orbit, for the whole crew. A guest tells the
    // host, and the host tells everybody.
    internal sealed class CrewRocks : CrewReplica
    {
        readonly RockFinds finds;
        readonly int[] solo;

        internal CrewRocks(CrewSession crew,Expedition game):base(crew,game)
        {
            finds=game?.Rocks??new RockFinds();
            if(game==null) return;
            solo=finds.Save();
            finds.Load(crew.ResumingRocks);
        }

        public override void Dispose() => game?.Rocks.Load(solo);

        internal static byte[] Encode(IReadOnlyCollection<int> ids)
        {
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((ushort)ids.Count);
            foreach(int id in ids) w.Write((ushort)id);
            return stream.ToArray();
        }

        // All of them are checked before any is used.
        internal static bool Read(BinaryReader r,out int[] ids)
        {
            ids=null;
            int count=r.ReadUInt16();
            if(count==0 || count>RockFinds.Most) return false;
            ids=new int[count];
            for(int i=0;i<count;i++) if(!RockFinds.Valid(ids[i]=r.ReadUInt16())) return false;
            return r.BaseStream.Position==r.BaseStream.Length;
        }

        internal void Found(List<int> ids) => Send(Encode(ids),crew.IsHost?-1:0);

        internal override void Joined(int peer)
        {
            var all=finds.Save();
            if(all.Length>0) Send(Encode(all),peer);
        }

        // Within the reach of a scan from that height. A ship moves on a little
        // before its request arrives.
        internal static bool Plausible(int id,int world,double altitude)
        {
            var belt=RockFinds.Of(id);
            return belt.World==world && Math.Abs(altitude-belt.Height)<=RockFinds.Reach+3000;
        }

        internal override Verdict Receive(int source,BinaryReader r)
        {
            if(crew.IsHost!=(source!=0) || !Read(r,out var ids)) return Verdict.Malformed;
            if(crew.IsHost)
            {
                if(Vessel(source) is not {} ship) return Verdict.Ignored;
                var f=ship.Frame;
                if(!f.Orbit || f.InTransfer || !Array.TrueForAll(ids,id=>Plausible(id,f.World,f.Altitude))) return Verdict.Ignored;
            }
            var news=new List<int>();
            foreach(int id in ids) if(finds.Add(id)) news.Add(id);
            if(crew.IsHost && news.Count>0) Found(news);
            return Verdict.Applied;
        }
    }
}

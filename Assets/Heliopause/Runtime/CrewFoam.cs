using System;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // Foam as it lands, from whoever holds the can. Whether a hole is shut is
    // said by the owner of the hull, with a record of the lumps that close it.
    internal sealed class CrewFoam : CrewReplica
    {
        enum Word : byte { Drops, Lump, Gone, Scrubbed, Store, Drawn }
        const int Batch=24;
        readonly FoamYard.Drop[] waiting=new FoamYard.Drop[Batch];
        int count, ship;
        float since;

        internal CrewFoam(CrewSession crew,Expedition game):base(crew,game) { if(game!=null) game.Foam.Wire=this; }

        // Everybody names a ship by its pilot.
        int Name(int ship) => ship==FoamClump.Mine ? crew.LocalPeer : ship;
        int Known(int ship) => ship==crew.LocalPeer ? FoamClump.Mine : ship;
        bool Alone => !crew.Active || crew.Pilots.Length<2;

        static byte[] Pack(Action<BinaryWriter> write)
        {
            using var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes);
            write(w);
            w.Flush();
            return bytes.ToArray();
        }

        internal void Tell(int on,in FoamYard.Drop drop)
        {
            if(Alone) { count=0; return; }
            if(count>0 && ship!=on || count==Batch) Flush();
            ship=on;
            waiting[count++]=drop;
        }

        internal void Flush()
        {
            if(count==0) return;
            int n=count;
            count=0;
            since=0;
            if(Alone) return;
            Send(Pack(w=>
            {
                w.Write((byte)Word.Drops);
                w.Write(Name(ship));
                var berth=crew.Berth;
                var turn=Quaternion.identity;
                var origin=Vector3.zero;
                if(ship==FoamClump.Planet)
                {
                    // Everybody stands elsewhere, so it is told from a place on the ground.
                    origin=waiting[0].At;
                    turn=berth.Rotation;
                    var spot=Place.Of(berth).Tread(turn*origin);
                    w.Write((byte)spot.World); w.Write(spot.East); w.Write(spot.North); w.Write(spot.Level);
                }
                w.Write((byte)n);
                for(int i=0;i<n;i++)
                {
                    var p=turn*(waiting[i].At-origin);
                    var up=turn*waiting[i].Normal;
                    w.Write(p.x); w.Write(p.y); w.Write(p.z);
                    for(int a=0;a<3;a++) w.Write((sbyte)Mathf.RoundToInt(Mathf.Clamp(up[a],-1,1)*127));
                    w.Write((byte)Mathf.Clamp(Mathf.RoundToInt(waiting[i].Seconds*500),1,255));
                    w.Write((byte)((waiting[i].Cold?1:0)|(waiting[i].Outer?2:0)|((int)waiting[i].Tint<<2)));
                }
            }));
        }

        byte[] Lump(FoamClump c) => Pack(w=>
        {
            int was=c.Ship;
            c.Ship=Name(was);
            w.Write((byte)Word.Lump);
            w.Write((byte)c.Tint);
            c.Write(w);
            c.Ship=was;
        });
        internal void Tell(FoamClump c) { if(!Alone) Send(Lump(c)); }
        internal void Gone(Vector3 at)
        {
            if(!Alone) Send(Pack(w=> { w.Write((byte)Word.Gone); w.Write(crew.LocalPeer); w.Write(at.x); w.Write(at.y); w.Write(at.z); }));
        }
        internal void Scrubbed() { if(!Alone) Send(Pack(w=> { w.Write((byte)Word.Scrubbed); w.Write(crew.LocalPeer); })); }

        // How much foam a ship has is told by her owner. A guest tells what he took.
        float told=-1, talk;
        void Amount(Word word,int on,float cans,int to=-1)
        {
            var bytes=Pack(w=> { w.Write((byte)word); w.Write(on); w.Write(cans); });
            if(to<0) Send(bytes); else Send(bytes,to);
        }

        internal override void Tick(float dt,bool publish)
        {
            talk-=dt;
            if(!Alone && talk<=0)
            {
                talk=.5f;
                var filler=game.Foam.Filler;
                if(Mathf.Abs(filler.Reserve-told)>.02f) Amount(Word.Store,crew.LocalPeer,told=filler.Reserve);
                float took=filler.Drawn();
                if(took>0 && crew.Visiting) Amount(Word.Drawn,crew.Me.Aboard,took);
            }
            since+=dt;
            if(since>.12f) Flush();
        }

        // The host has seen all of it and shows it to whoever comes later. A
        // guest brings the foam on his own hull along.
        internal override void Joined(int peer)
        {
            if(game==null) return;
            Amount(Word.Store,crew.LocalPeer,game.Foam.Filler.Reserve,peer);
            foreach(var c in game.Foam.All)
                if(crew.IsHost) Send(Lump(c),peer);
                else if(c.Ship==FoamClump.Mine) Send(Lump(c));
        }
        internal override void Left(int peer) => game?.Foam.Scrub(peer);

        internal override Verdict Receive(int source,BinaryReader r)
        {
            try
            {
                var word=(Word)r.ReadByte();
                if(word==Word.Lump)
                {
                    var tint=(FoamTint)r.ReadByte();
                    if(tint>FoamTint.Green) return Verdict.Malformed;
                    var c=FoamClump.Read(r);
                    if(c==null || c.Ship==FoamClump.Mine) return Verdict.Malformed;
                    if(source==crew.LocalPeer) return Verdict.Ignored;
                    c.Ship=Known(c.Ship);
                    c.Tint=tint;
                    // Nobody else knows better what sits on this hull.
                    if(c.Ship==FoamClump.Mine || c.Ship>=0 && c.Ship!=source && source!=0) return Verdict.Ignored;
                    game?.Foam.Replace(c);
                    return Verdict.Applied;
                }
                int on=r.ReadInt32();
                if(on<0 && on!=FoamClump.Planet) return Verdict.Malformed;
                if(word is Word.Gone or Word.Scrubbed)
                {
                    var at=word==Word.Gone ? new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()) : default;
                    if(source!=on || on==crew.LocalPeer) return Verdict.Ignored;
                    if(word==Word.Gone) game?.Foam.Clear(on,at);
                    else game?.Foam.Scrub(on);
                    return Verdict.Applied;
                }
                if(word is Word.Store or Word.Drawn)
                {
                    float cans=r.ReadSingle();
                    if(!(cans is >=0 and <=FoamFiller.Full)) return Verdict.Malformed;
                    if(source==crew.LocalPeer) return Verdict.Ignored;
                    if(word==Word.Store)
                    {
                        if(source!=on) return Verdict.Ignored;
                        if(game!=null) game.Foam.Filler.Others[on]=cans;
                    }
                    else if(game!=null && on==crew.LocalPeer) game.Foam.Filler.Reserve=Mathf.Max(0,game.Foam.Filler.Reserve-cans);
                    return Verdict.Applied;
                }
                if(word!=Word.Drops) return Verdict.Malformed;
                Place spot=default;
                if(on==FoamClump.Planet)
                {
                    int world=r.ReadByte();
                    double east=r.ReadDouble(), north=r.ReadDouble(), level=r.ReadDouble();
                    if(!Place.Valid(world,east,north) || !(level is >=Place.Floor and <=100000)) return Verdict.Malformed;
                    spot=new Place(world,east,north,level);
                }
                int n=r.ReadByte();
                if(n is <1 or >Batch) return Verdict.Malformed;
                var origin=Vector3.zero;
                var turn=Quaternion.identity;
                bool here=game!=null && source!=crew.LocalPeer && Pilot(source)!=null && (on!=FoamClump.Planet ||
                    !game.InOrbit && CrewCoordinates.Relative(crew.Berth,spot,out origin,out turn));
                Span<FoamYard.Drop> drops=stackalloc FoamYard.Drop[n];
                for(int i=0;i<n;i++)
                {
                    var p=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                    var up=new Vector3(r.ReadSByte(),r.ReadSByte(),r.ReadSByte());
                    float seconds=r.ReadByte()/500f;
                    byte flags=r.ReadByte();
                    if(!(p.sqrMagnitude<10000) || up.sqrMagnitude<100 || flags>>2>(int)FoamTint.Green) return Verdict.Malformed;
                    drops[i]=new FoamYard.Drop { Tint=(FoamTint)(flags>>2), At=origin+turn*p, Normal=(turn*up).normalized, Seconds=seconds,
                        Cold=(flags&1)!=0, Outer=(flags&2)!=0 };
                }
                if(here) foreach(var drop in drops) game.Foam.Take(Known(on),drop);
                return here ? Verdict.Applied : Verdict.Ignored;
            }
            catch(EndOfStreamException) { return Verdict.Malformed; }
        }

        public override void Dispose() { if(game?.Foam?.Wire==this) game.Foam.Wire=null; }
    }
}

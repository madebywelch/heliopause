using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // Foam as it lands, from whoever holds the can. Whether a hole is shut is
    // said by the owner of the hull, with a record of the lumps that close it.
    internal sealed partial class CrewFoam : CrewReplica
    {
        enum Word : byte { Drops, Lump, Gone, Scrubbed, Store, Drawn, Holder, Request, Answer }
        const int Batch=24;
        readonly FoamYard.Drop[] waiting=new FoamYard.Drop[Batch];
        int count, ship;
        float since;

        internal CrewFoam(CrewSession crew,Expedition game):base(crew,game) { if(game!=null) game.Foam.Wire=this; }

        // Everybody names a ship by its pilot.
        int Name(int ship) => ship==FoamClump.Mine ? crew.LocalPeer : ship;
        int Known(int ship) => ship==crew.LocalPeer ? FoamClump.Mine : ship;
        // A lone guest still has a server listening for the next arrival.
        bool Alone => !crew.Active || crew.IsHost && crew.Pilots.Length<2;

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
        readonly Dictionary<int,byte[]> holders=new();
        byte serial;
        internal void RequestGun(int on,double offer)
        {
            serial++;
            Send(Pack(w=> { w.Write((byte)Word.Request); w.Write(on); w.Write(serial); w.Write(offer); }));
        }

        internal void PublishGun()
        {
            if(Alone) return;
            var state=Pack(w=> { w.Write((byte)Word.Holder); w.Write(crew.LocalPeer); w.Write(game.Foam.Filler.Gun>=0); });
            holders[crew.LocalPeer]=state;
            Send(state);
        }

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
                if(told<0) PublishGun();
                if(told<0 && !crew.IsHost)
                    foreach(var c in game.Foam.All)
                        if(c.Ship==FoamClump.Mine) Send(Lump(c));
                var filler=game.Foam.Filler;
                if(Mathf.Abs(filler.Reserve-told)>.02f) Amount(Word.Store,crew.LocalPeer,told=filler.Reserve);
                float took=filler.Drawn();
                if(took>0 && crew.Visiting) Amount(Word.Drawn,crew.Me.Aboard,took);
            }
            since+=dt;
            if(since>.12f) Flush();
        }

        // A pilotless server keeps the result, never a second application of
        // spray to a leak. Owner channels have no server tick, so age on access.
        sealed class Deck
        {
            internal readonly List<FoamClump> Clumps=new();
            double last;
            internal List<FoamClump> Age()
            {
                double now=Time.unscaledTimeAsDouble;
                float elapsed=(float)(now-last);
                last=now;
                for(int i=Clumps.Count-1;i>=0;i--)
                {
                    var c=Clumps[i];
                    c.Age=Mathf.Min(FoamClump.Dry,c.Age+elapsed);
                    if(c.Age<FoamClump.Dry) continue;
                    if(!c.Seal.Any) Clumps.RemoveAt(i);
                    else if(c.Foamy) c.Shed();
                }
                return Clumps;
            }
        }

        readonly Dictionary<int,Deck> history=new();
        readonly Dictionary<int,float> stores=new();

        List<FoamClump> On(int on)
        {
            if(!history.TryGetValue(on,out var deck)) history.Add(on,deck=new Deck());
            return deck.Age();
        }

        // Deck metres or local east/up/north. Moving faces and running
        // drips need a scene. A later seal from the pilot supersedes this.
        void Land(List<FoamClump> yard,int on,Place origin,in FoamYard.Drop d)
        {
            bool ground=on==FoamClump.Planet;
            var spot=ground ? origin.Tread(d.At) : default;
            FoamClump into=null;
            var offset=Vector3.zero;
            var normal=d.Normal;
            float near=FoamClump.Span;
            foreach(var c in yard)
            {
                if(c.Ship!=on || c.Outer!=d.Outer || c.Tint!=d.Tint || c.Age>60 ||
                    c.Blobs.Count>=FoamClump.Most) continue;
                var delta=d.At-c.At;
                var basis=Quaternion.identity;
                if(ground && !CrewCoordinates.Translate(c.Spot,spot,out delta,out basis)) continue;
                var back=Quaternion.Inverse(c.Lean);
                var up=back*(basis*d.Normal);
                if(Vector3.Dot(c.Up,up)<.55f) continue;
                float far=delta.magnitude;
                if(far>=near) continue;
                near=far;
                into=c;
                offset=back*delta;
                normal=up;
            }
            if(into==null)
            {
                into=new FoamClump { Ship=on, At=d.At, Spot=spot, Up=d.Normal, Tint=d.Tint, Outer=d.Outer, Cold=d.Cold };
                FoamYard.Keep(yard,into);
            }
            float radius=Mathf.Pow(d.Seconds*3900*.2387f,1/3f)*.01f*(.72f+.62f*FoamClump.Hash(d.At));
            float stand=(d.Outer && !d.Cold?.55f:.28f)*radius;
            if(!into.Thicken(offset,radius)) into.Add(offset+normal*stand,radius,0,stand);
        }

        // Hold the roster, never a fleet of encoded lumps. A socket change
        // starts a new pass even when the returning pilot kept the same seat.
        sealed class Visit
        {
            internal int Peer, Socket, Next=-1, Ship;
            internal CrewPilot[] Roster;
            internal CrewPilot Owner;
            internal long After, Last;
        }
        readonly Queue<Visit> visits=new();

        internal override void Joined(int peer)
        {
            if(crew.Listener(peer) is not { } member) return;
            visits.Enqueue(new Visit { Peer=peer, Socket=member.Socket, Roster=crew.Pilots });
        }

        internal void CatchUp()
        {
            // Round robin. Live logs drain first. Charge the actual framed
            // bytes through Transmit and leave headroom for one full lump.
            // Largest record including framing is 1956 bytes (a seal on
            // ground with 64 blobs and 56 dents). Deck headers fit too.
            const int reserve=2048;
            int slot=CrewMeter.Channels+Channel;
            int turns=visits.Count, work=128, bytes=32768;
            while(turns-->0 && work>0 && bytes>=reserve)
            {
                var v=visits.Dequeue();
                var member=crew.Listener(v.Peer);
                if(member==null || member.Socket!=v.Socket) continue;
                if(crew.CanReplay(member,Channel))
                {
                    long before=member.Meter.Out[slot];
                    long limit=before+Math.Min(8192,bytes);
                    for(int i=0;i<32 && work>0 && member.Budget.Room>0 && member.Meter.Out[slot]+reserve<=limit;i++)
                    {
                        work--;
                        if(!Step(v)) break;
                    }
                    bytes-=(int)(member.Meter.Out[slot]-before);
                }
                if(v.After<v.Last || v.Next<v.Roster.Length) visits.Enqueue(v);
            }
        }

        // Read current state at each step. A scrub, tear or replacement removes
        // the old insertion number. Later additions already travelled live.
        // No saved list index can skip a neighbour when an earlier lump dries.
        bool Step(Visit v)
        {
            int peer=v.Peer;
            bool start=v.After>=v.Last;
            if(start)
            {
                if(v.Next>=v.Roster.Length) return false;
                v.Owner=v.Next<0 ? null : v.Roster[v.Next];
                v.Next++;
                v.Ship=v.Owner?.Peer ?? FoamClump.Planet;
                v.After=v.Last=0;
                if(v.Ship==peer) return true;
            }
            int on=v.Ship;
            if(v.Owner!=null && Pilot(on)!=v.Owner) { v.After=v.Last; return true; }
            if(start && v.Owner!=null)
            {
                if(on==crew.LocalPeer)
                {
                    Replay(on,Pack(w=> { w.Write((byte)Word.Holder); w.Write(on); w.Write(game.Foam.Filler.Gun>=0); }),peer);
                    Amount(Word.Store,on,game.Foam.Filler.Reserve,peer);
                }
                else
                {
                    if(holders.TryGetValue(on,out var gun)) Replay(on,gun,peer);
                    if(game==null && stores.TryGetValue(on,out float cans))
                        Replay(on,Pack(w=> { w.Write((byte)Word.Store); w.Write(on); w.Write(cans); }),peer);
                }
            }
            IReadOnlyList<FoamClump> deck=null;
            if(game!=null) deck=game.Foam.OnDeck(Known(on));
            else if(history.TryGetValue(on,out var kept)) deck=start ? kept.Age() : kept.Clumps;
            if(deck==null || deck.Count==0) { v.After=v.Last; return true; }
            if(start)
            {
                v.Last=deck[deck.Count-1].Order;
                return true;
            }
            var c=NextLump(deck,v.After,v.Last);
            if(c==null) { v.After=v.Last; return true; }
            v.After=c.Order;
            // Ground outlives its painter. The listener is always on the roster.
            Replay(on==FoamClump.Planet ? peer : on,Lump(c),peer);
            return true;
        }

        static FoamClump NextLump(IReadOnlyList<FoamClump> deck,long after,long last)
        {
            int lo=0, hi=deck.Count;
            while(lo<hi)
            {
                int mid=(lo+hi)/2;
                if(deck[mid].Order<=after) lo=mid+1;
                else hi=mid;
            }
            if(lo==deck.Count || deck[lo].Order>last) return null;
            return deck[lo];
        }

        internal override void Left(int peer)
        {
            holders.Remove(peer);
            if(game!=null)
            {
                game.Foam.Filler.Guns.Remove(peer);
                game.Foam.Filler.Reply(peer,false,0);
                game.Foam.Scrub(peer);
            }
            else
            {
                stores.Remove(peer);
                history.Remove(peer);
            }
        }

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
                    if(c==null || c.Ship==FoamClump.Mine || r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
                    if(source==crew.LocalPeer && c.Ship!=FoamClump.Planet) return Verdict.Ignored;
                    c.Ship=Known(c.Ship);
                    c.Tint=tint;
                    // Nobody else knows better what sits on this hull.
                    if(c.Ship==FoamClump.Mine || c.Ship>=0 && c.Ship!=source && source!=0) return Verdict.Ignored;
                    if(game!=null) game.Foam.Replace(c);
                    else FoamYard.Replace(On(c.Ship),c);
                    return Verdict.Applied;
                }
                int on=r.ReadInt32();
                if(on<0 && on!=FoamClump.Planet) return Verdict.Malformed;
                if(word==Word.Holder)
                {
                    bool full=r.ReadBoolean();
                    if(on!=source) return Verdict.Ignored;
                    if(game!=null)
                    {
                        var guns=game.Foam.Filler.Guns;
                        if(full) guns.Add(on); else guns.Remove(on);
                    }
                    if(crew.IsHost) holders[on]=Pack(w=> { w.Write((byte)word); w.Write(on); w.Write(full); });
                    return Verdict.Applied;
                }
                if(word is Word.Request or Word.Answer)
                {
                    byte number=r.ReadByte();
                    bool ok=word==Word.Request || r.ReadBoolean();
                    double charge=r.ReadDouble();
                    if(!(charge==-1 || charge is >=0 and <=Items.Can) || r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
                    if(game==null || on!=crew.LocalPeer || source==on) return Verdict.Ignored;
                    var filler=game.Foam.Filler;
                    if(word==Word.Answer)
                    {
                        if(number==serial) filler.Reply(source,ok,charge);
                        return Verdict.Applied;
                    }
                    double given=-1;
                    ok=Pilot(source)?.Aboard==on && filler.Exchange(charge,out given);
                    Send(Pack(w=> { w.Write((byte)Word.Answer); w.Write(source); w.Write(number); w.Write(ok); w.Write(given); }));
                    return Verdict.Applied;
                }
                if(word is Word.Gone or Word.Scrubbed)
                {
                    var at=word==Word.Gone ? new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle()) : default;
                    if(r.BaseStream.Position!=r.BaseStream.Length || !float.IsFinite(at.sqrMagnitude)) return Verdict.Malformed;
                    if(source!=on || on==crew.LocalPeer) return Verdict.Ignored;
                    if(game==null)
                    {
                        if(word==Word.Scrubbed) history.Remove(on);
                        else if(history.TryGetValue(on,out var deck))
                            deck.Clumps.RemoveAll(c=>c.Seal.Any && (c.Seal.Hole.Point-at).sqrMagnitude<.0225f);
                    }
                    else if(word==Word.Gone) game.Foam.Clear(on,at);
                    else game.Foam.Scrub(on);
                    return Verdict.Applied;
                }
                if(word is Word.Store or Word.Drawn)
                {
                    float cans=r.ReadSingle();
                    if(!(cans is >=0 and <=FoamFiller.Full) || r.BaseStream.Position!=r.BaseStream.Length) return Verdict.Malformed;
                    if(source==crew.LocalPeer) return Verdict.Ignored;
                    if(word==Word.Store)
                    {
                        if(source!=on) return Verdict.Ignored;
                        if(game!=null) game.Foam.Filler.Others[on]=cans;
                        else stores[on]=cans;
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
                if(n is <1 or >Batch || r.BaseStream.Length-r.BaseStream.Position!=17*n) return Verdict.Malformed;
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
                    if(game==null && on==FoamClump.Planet && !(spot.Level+p.y is >=Place.Floor and <=100000)) return Verdict.Malformed;
                    drops[i]=new FoamYard.Drop { Tint=(FoamTint)(flags>>2), At=origin+turn*p, Normal=(turn*up).normalized, Seconds=seconds,
                        Cold=(flags&1)!=0, Outer=(flags&2)!=0 };
                }
                if(game==null)
                {
                    if(on!=FoamClump.Planet && Pilot(on)==null) return Verdict.Ignored;
                    var yard=On(on);
                    foreach(var drop in drops) Land(yard,on,spot,drop);
                    return Verdict.Applied;
                }
                if(here) foreach(var drop in drops) game.Foam.Take(Known(on),drop);
                return here ? Verdict.Applied : Verdict.Ignored;
            }
            catch(EndOfStreamException) { return Verdict.Malformed; }
        }

        public override void Dispose()
        {
            if(game?.Foam?.Wire!=this) return;
            game.Foam.Filler.LeaveCrew();
            game.Foam.Wire=null;
        }
    }
}

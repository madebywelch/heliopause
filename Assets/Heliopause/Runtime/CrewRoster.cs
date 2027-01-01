using static Heliopause.CrewHost;
using CrewSeat = Heliopause.CrewSession.CrewSeat;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Who is in the session and what they carry. The host writes one small
    // record per pilot and sends only those a link has not seen, so a friend who
    // boards a ship costs the same in a session of four and in one of three
    // hundred. A large roster comes in several messages and counts when the last
    // one is there.
    public sealed partial class CrewSession
    {
        internal struct CrewSeat
        {
            // Bump when a walk below changes. The golden bytes in the crew
            // checks fail until this does.
            internal const int Layout=3;
            internal const int MostCargo=CourierManifest.Limit, CargoBytes=2048;
            internal int Dock,Ship,Leader,Aboard,InvitedBy;
            internal string Name;
            internal bool Away;

            internal static void Walk(CrewWire w,ref CrewSeat s)
            {
                w.Int(ref s.Dock,0,65535);
                w.Int(ref s.Ship,0,255);
                w.Int(ref s.Leader,0,65535);
                w.Int(ref s.Aboard,0,65535);
                w.Int(ref s.InvitedBy,-1,65535);
                w.Text(ref s.Name,80);
                w.Flag(ref s.Away);
            }

            // New landings continue the list from the welcome.
            internal static void Berths(CrewWire w,int from,Vector2Int[] all)
            {
                int count=all.Length-from;
                w.Int(ref from,0,65535);
                w.Int(ref count,0,4095);
                for(int i=0;i<count;i++) Berth(w,ref all[from+i]);
            }

            internal static void Berth(CrewWire w,ref Vector2Int at)
            {
                int x=at.x,z=at.y;
                w.Int(ref x,-8200000,8200000); // Half way round Lumen
                w.Int(ref z,-8200000,8200000);
                at=new(x,z);
            }

            // The save also knows old orders. Only physical boxes cross the link.
            [Serializable]
            struct Box
            {
                public string Id;
                public int Slot,Revision,Carrier,Bed,BedGrams;
                public FreightStage Stage;
                public float Haul,Condition;
                public bool Leaving,Afield,Lashed,Satellite;
                public Perch Spot;
                public Vector3 Rest;
                public Quaternion Turn;
                public ItemStack[] Lumps;

                internal Box(Shipment job)
                {
                    Id=job.Id; Slot=job.Slot; Revision=job.Revision; Carrier=job.Carrier; Bed=job.Bed; BedGrams=job.Bridge?job.Grams:0;
                    Stage=job.Stage; Haul=job.Haul; Condition=job.Condition;
                    Satellite=job.Relay; Leaving=job.Leaving; Afield=job.Afield; Lashed=job.Lashed;
                    Spot=job.Spot; Rest=job.Rest; Turn=job.Turn; Lumps=job.Lumps;
                }

                internal Shipment Unpack() => new()
                {
                    Kind=Satellite?FreightKind.Satellite:BedGrams==0?FreightKind.Ore:FreightKind.BedCase,Grams=BedGrams,
                    Name=Satellite?"Satellite":BedGrams==0?Shipment.OreBox:Shipment.BedCase,Origin=-1,Destination=-1,LoadedOnce=true,
                    Id=Id,Slot=Slot,Revision=Revision,Carrier=Carrier,Bed=Bed,Stage=Stage,
                    Haul=Haul,Condition=Condition,Leaving=Leaving,Afield=Afield,Lashed=Lashed,
                    Spot=Spot,Rest=Rest,Turn=Turn,Lumps=Lumps
                };
            }

            internal static void Cargo(CrewWire w,ref bool landed,ref Shipment[] jobs)
            {
                w.Flag(ref landed);
                int count=w.Reading?0:jobs.Length;
                w.Int(ref count,0,MostCargo);
                if(!w.Ok) return;
                if(w.Reading) jobs=new Shipment[count];
                for(int i=0;i<count;i++)
                {
                    string text=w.Reading?null:JsonUtility.ToJson(new Box(jobs[i]));
                    w.Text(ref text,CargoBytes);
                    if(!w.Ok) return;
                    if(!w.Reading) continue;
                    try { jobs[i]=JsonUtility.FromJson<Box>(text).Unpack(); }
                    catch(ArgumentException) { w.Refuse(); return; }
                }
            }

            internal static void Front(CrewWire w,ref CrewWeather f)
            {
                int preset=(int)f.Preset;
                w.Raw(ref f.Start);
                w.Int(ref preset,0,255);
                w.Int(ref f.World,0,OceanWorld.WorldCount-1);
                f.East=Whole(w,f.East);
                f.North=Whole(w,f.North);
                w.Raw(ref f.Direction.x);
                w.Raw(ref f.Direction.y);
                f.Preset=(WeatherPreset)preset;
            }
            static double Whole(CrewWire w,double v) => BitConverter.Int64BitsToDouble((long)w.Bits((ulong)BitConverter.DoubleToInt64Bits(v),64));
        }
    }

    internal sealed partial class CrewHost
    {
        // The host's record of one pilot, encoded once for everybody.
        sealed class Entry
        {
            internal byte[] Seat=Array.Empty<byte>(),Cargo=Array.Empty<byte>();
        }
        // Renew replaces byte arrays. Keep references to the exact revisions
        // in this publication, even if a pilot leaves before the last page.
        internal sealed class RosterRows
        {
            internal readonly List<(int peer,byte[] seat,byte[] cargo)> Rows=new();
            internal int Size;

            internal void Add(int peer,byte[] seat,byte[] cargo)
            {
                Rows.Add((peer,seat,cargo));
                Size+=4+(seat?.Length??0)+(cargo?.Length??0);
            }
        }

        // Links share the rows, but each drains its own pages in order.
        internal sealed class RosterBatch
        {
            internal IReadOnlyList<(int peer,byte[] seat,byte[] cargo)> Rows;
            internal int Next,From;
            internal bool Whole,Started;
            internal CrewWeather? Weather;
            internal Vector2Int[] Sites;
            internal int[] Gone;
        }

        // What one link has been promised, including pages still in flight.
        internal sealed class RosterLink
        {
            internal bool HasRoster;
            internal readonly List<int> Gone=new();
            internal readonly Queue<(RosterBatch batch,byte[] packet,int size)> Pending=new();
            internal int QueuedBytes;
            internal int Berths;
            internal bool Front;
        }

        const int RosterBytes=32*1024;
        readonly Dictionary<int,Entry> entries=new();
        readonly CrewWire page=CrewWire.Writer(RosterBytes+MaxSeat);
        internal const int MaxSeat=128+CrewSeat.MostCargo*(CrewSeat.CargoBytes+4);

        static byte[] Renew(CrewWire w,ref byte[] bytes)
        {
            if(!w.Ok) throw new InvalidOperationException("A roster entry outgrew its buffer.");
            if(w.Written.SequenceEqual(bytes)) return null;
            bytes=w.Written.ToArray();
            return bytes;
        }

        static bool ValidId(string s) => s?.Length==32 && Guid.TryParseExact(s,"N",out var id) && id!=Guid.Empty;
        internal static bool ReadFreight(CrewPilot pilot,Shipment[] jobs,bool landed)
        {
            if(jobs==null || jobs.Length>CourierManifest.Limit) return false;
            foreach(var job in jobs)
                if(job is not { Own:true } || !ValidId(job.Id)) return false;
            pilot.Mirror??=new CourierManifest();
            if(!pilot.Mirror.Restore(jobs,0)) return false;
            pilot.Freight=jobs;
            pilot.FreightLanded=landed;
            return true;
        }

        internal bool ReadCargo(Member member,CrewPilot pilot,byte[] bytes)
        {
            // A returning hold can contain all 24 cases in the first packet.
            if(bytes.Length>MaxSeat) return false;
            waiting.TryGetValue(member.Socket,out var pending);
            bool landed=false;
            Shipment[] jobs=null;
            CrewSeat.Cargo(reader.Read(bytes,1),ref landed,ref jobs);
            var owner=pilot??pending.Pilot;
            string name=owner.Name;
            if(!reader.Finished) reader.Text(ref name,80);
            if(!reader.Finished || !ValidName(name) || !ReadFreight(owner,jobs,landed)) return false;
            owner.Name=name;
            if(pending!=null) pending.Laden=true;
            else urgent=rosterDue=true;
            return true;
        }

        CrewWeather front;

        internal void ExchangeRoster(bool cargo,CrewWeather weather,Vector2Int[] sites)
        {
            if(!front.Same(weather))
            {
                rosterDue=true;
                foreach(var member in members.Values) member.Roster.Front=false;
            }
            if(rosterDue || cargo) PublishRoster(weather,sites);
            foreach(var member in members.Values)
                if(member.Roster.Pending.Count!=0) FlushRoster(member);
        }

        void PublishRoster(CrewWeather weather,Vector2Int[] sites)
        {
            rosterDue=false;
            announced.Clear();
            front=weather;
            var changes=new RosterRows();
            foreach(var pilot in Pilots)
            {
                announced.Add(pilot.Peer);
                if(!entries.TryGetValue(pilot.Peer,out var entry)) entries.Add(pilot.Peer,entry=new Entry());
                var seat=new CrewSeat { Dock=pilot.Dock,Ship=pilot.Ship,Leader=pilot.Leader,Aboard=pilot.Aboard,InvitedBy=pilot.InvitedBy,Name=pilot.Name,Away=pilot.Away };
                CrewSeat.Walk(page.Write(),ref seat);
                var changedSeat=Renew(page,ref entry.Seat);
                CrewSeat.Cargo(page.Write(),ref pilot.FreightLanded,ref pilot.Freight);
                var changedCargo=Renew(page,ref entry.Cargo);
                if(changedSeat!=null || changedCargo!=null) changes.Add(pilot.Peer,changedSeat,changedCargo);
            }

            // Every joined link queues every publication after its first full
            // roster. A reconnect starts with a fresh link and needs all rows.
            RosterRows full=null;
            foreach(var member in members.Values)
            {
                if(!Joined(member)) continue;
                if(!member.Roster.HasRoster && full==null)
                {
                    full=new RosterRows();
                    foreach(var pilot in Pilots)
                    {
                        var entry=entries[pilot.Peer];
                        full.Add(pilot.Peer,entry.Seat,entry.Cargo);
                    }
                }
                Tell(member,sites,member.Roster.HasRoster?changes:full);
            }
        }

        void Tell(Member member,Vector2Int[] sites,RosterRows rows)
        {
            var told=member.Roster;
            if(rows.Rows.Count==0 && told.Front && told.Gone.Count==0 && told.Berths>=sites.Length) return;
            var batch=new RosterBatch { Rows=rows.Rows,Whole=!told.HasRoster };
            told.HasRoster=true;
            int size=8+rows.Size;
            if(told.Gone.Count!=0)
            {
                batch.Gone=told.Gone.ToArray();
                size+=2*told.Gone.Count;
                told.Gone.Clear();
            }
            if(!told.Front) { batch.Weather=front; told.Front=true; size+=32; }
            if(told.Berths<sites.Length)
            {
                batch.Sites=sites;
                batch.From=told.Berths;
                size+=4+6*(sites.Length-told.Berths);
                told.Berths=sites.Length;
            }
            Enqueue(member,batch,null,size);
        }

        // Keep reliable traffic in publication order. Bound retained revisions
        // even on a line that stops draining altogether.
        void Enqueue(Member member,RosterBatch batch,byte[] packet,int size)
        {
            var link=member.Roster;
            if(link.QueuedBytes+size>16*1024*1024)
            {
                output.Reject(member.Socket,"Crew send queue full.");
                return;
            }
            link.Pending.Enqueue((batch,packet,size));
            link.QueuedBytes+=size;
        }

        void FlushRoster(Member member)
        {
            var link=member.Roster;
            // A single seat can exceed the bucket's capacity. Allow one page
            // on positive credit, then repay its full cost before the next.
            while(link.Pending.Count!=0 && member.Budget.Room>0 && output.Backlog(member.Socket)<RosterBytes)
            {
                var (batch,packet,size)=link.Pending.Peek();
                if(packet!=null)
                {
                    SendNow(member,packet);
                }
                else
                {
                    bool last=WritePage(batch);
                    SendNow(member,page.Written);
                    if(!last) return;
                }
                link.Pending.Dequeue();
                link.QueuedBytes-=size;
            }
        }

        bool WritePage(RosterBatch batch)
        {
            var w=page.Write();
            w.Bits((byte)Kind.Roster,8);
            bool first=!batch.Started,whole=first && batch.Whole;
            batch.Started=true;
            w.Flag(ref whole);
            bool weather=first && batch.Weather.HasValue,ground=first && batch.Sites!=null;
            w.Flag(ref weather);
            if(weather)
            {
                var sent=batch.Weather.Value;
                CrewSeat.Front(w,ref sent);
            }
            w.Flag(ref ground);
            if(ground) CrewSeat.Berths(w,batch.From,batch.Sites);
            int gone=first?batch.Gone?.Length??0:0;
            w.Bits((ulong)gone,16);
            for(int i=0;i<gone;i++) w.Bits((ulong)batch.Gone[i],16);
            bool more=true;
            int start=batch.Next;
            while(batch.Next<batch.Rows.Count)
            {
                var row=batch.Rows[batch.Next];
                int size=(row.seat?.Length??0)+(row.cargo?.Length??0)+8;
                if(w.Bytes+size>RosterBytes && (batch.Next!=start || w.Bytes+size>CrewTransport.MaxPayload)) break;
                bool seat=row.seat!=null,cargo=row.cargo!=null;
                w.Flag(ref more);
                w.Bits((ulong)row.peer,16);
                w.Flag(ref seat);
                w.Flag(ref cargo);
                if(seat) w.Block(row.seat,row.seat.Length);
                if(cargo) w.Block(row.cargo,row.cargo.Length);
                batch.Next++;
            }
            bool last=batch.Next==batch.Rows.Count;
            more=false;
            w.Flag(ref more);
            w.Flag(ref last);
            return last;
        }
    }

    public sealed partial class CrewSession
    {
        readonly CrewWire page=CrewWire.Writer(MaxSeat);

        // Guest. False only for bytes that break the format or the rules.
        readonly Dictionary<int,CrewPilot> incoming=new();
        readonly HashSet<int> leaving=new(),unnamed=new();
        // Keep live pilots (especially Me and returning pilots) unchanged
        // until all pages and cross-pilot references have been checked.
        readonly Dictionary<int,CrewSeat> seats=new();
        readonly Dictionary<int,CrewPilot> holds=new();
        CrewWeather? pendingWeather;
        Vector2Int[] pendingBerths;
        bool rosterOpen;

        bool ReadRoster(byte[] bytes)
        {
            var r=reader.Read(bytes,1);
            bool weather=false,ground=false,whole=false;
            r.Flag(ref whole);
            if(!rosterOpen)
            {
                if(!heard && !whole) return false;
                incoming.Clear();
                seats.Clear();
                holds.Clear();
                pendingWeather=null;
                pendingBerths=null;
                leaving.Clear();
                unnamed.Clear();
                foreach(var pilot in Pilots) incoming.Add(pilot.Peer,pilot);
                rosterOpen=true;
            }
            // Begin seeds the guest locally. A full roster must confirm that
            // seat explicitly, even if it comes on a later page.
            if(whole) foreach(var pilot in Pilots) unnamed.Add(pilot.Peer);
            r.Flag(ref weather);
            if(weather)
            {
                var sent=new CrewWeather();
                CrewSeat.Front(r,ref sent);
                if(!r.Ok || !sent.Valid(weatherLead,WeatherTime+5)) return false;
                pendingWeather=sent;
            }
            r.Flag(ref ground);
            if(ground)
            {
                int from=0,count=0;
                r.Int(ref from,0,65535);
                r.Int(ref count,0,4095);
                if(!r.Ok || from!=LandingSite.Berths.Length) return false;
                var more=new Vector2Int[count];
                for(int i=0;i<count;i++) CrewSeat.Berth(r,ref more[i]);
                if(!r.Ok) return false;
                pendingBerths=more;
            }
            for(int n=(int)r.Bits(0,16);n>0 && r.Ok;n--)
            {
                int peer=(int)r.Bits(0,16);
                if(peer==LocalPeer || peer==0) return false;
                if(incoming.Remove(peer)) leaving.Add(peer);
            }
            for(bool more=false;;)
            {
                r.Flag(ref more);
                if(!more || !r.Ok) break;
                int peer=(int)r.Bits(0,16);
                bool seated=false,laden=false;
                r.Flag(ref seated);
                r.Flag(ref laden);
                if(!incoming.TryGetValue(peer,out var pilot))
                {
                    if(!seated || !laden) return false;
                    pilot=new CrewPilot { Peer=peer,Ship=-1 };
                    pilot.Frame.Lost=true;
                }
                if(seated)
                {
                    var seat=new CrewSeat();
                    r.Align();
                    CrewSeat.Walk(r,ref seat);
                    if(!r.Ok || !ValidName(seat.Name) || ShipType.Find(seat.Ship)==null || pilot.Ship>=0 && pilot.Ship!=seat.Ship) return false;
                    seats[peer]=seat;
                }
                if(laden)
                {
                    bool landed=false;
                    Shipment[] jobs=null;
                    r.Align();
                    CrewSeat.Cargo(r,ref landed,ref jobs);
                    var hold=pilot.Ship<0?pilot:new CrewPilot();
                    if(!r.Ok || !ReadFreight(hold,jobs,landed)) return false;
                    if(hold!=pilot) holds[peer]=hold;
                }
                r.Align();
                if(seated) unnamed.Remove(peer);
                incoming[peer]=pilot;
            }
            bool last=false;
            r.Flag(ref last);
            if(!r.Finished) return false;
            if(!last) return true;

            rosterOpen=false;
            if(unnamed.Contains(LocalPeer)) return false;
            // Whoever left while this line was broken.
            foreach(int peer in unnamed) if(incoming.Remove(peer)) leaving.Add(peer);
            var list=Pilots;
            if(leaving.Count!=0 || incoming.Count!=list.Length)
            {
                list=new CrewPilot[incoming.Count];
                incoming.Values.CopyTo(list,0);
                Array.Sort(list,(a,b)=>a.Peer.CompareTo(b.Peer));
            }
            foreach(var p in list)
            {
                bool changed=seats.TryGetValue(p.Peer,out var seat);
                int invite=changed?seat.InvitedBy:p.InvitedBy;
                if(!incoming.ContainsKey(changed?seat.Aboard:p.Aboard) || !incoming.ContainsKey(changed?seat.Leader:p.Leader) ||
                    invite>=0 && !incoming.ContainsKey(invite)) return false;
            }
            if(pendingWeather is CrewWeather sentWeather) game.weather.DebugPanel.Follow(sentWeather);
            if(pendingBerths!=null) LandingSite.Add(pendingBerths);
            foreach(var p in list)
            {
                if(seats.TryGetValue(p.Peer,out var seat))
                {
                    if(p==Me && seat.InvitedBy!=p.InvitedBy) invited=true;
                    (p.Dock,p.Ship,p.Leader,p.Aboard,p.InvitedBy,p.Name,p.Away)=(seat.Dock,seat.Ship,seat.Leader,seat.Aboard,seat.InvitedBy,seat.Name,seat.Away);
                }
                if(holds.TryGetValue(p.Peer,out var hold))
                    (p.Mirror,p.Freight,p.FreightLanded)=(hold.Mirror,hold.Freight,hold.FreightLanded);
            }
            if(list!=Pilots) Pilots=list;
            core.Survey();
            foreach(int peer in leaving) Departed(peer);
            if(invited)
            {
                invited=false;
                if(Me.InvitedBy>=0) Invited(Me.InvitedBy);
                else Status="";
            }
            heard=true;
            return true;
        }
        bool invited;
    }
}

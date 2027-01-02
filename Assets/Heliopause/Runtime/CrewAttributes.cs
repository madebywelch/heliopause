using System.Collections.Generic;
using System.IO;

namespace Heliopause
{
    // Same permanent numbering as Stay.PilotHashes. Disconnecting doesn't
    // release a number or its receipts. Only the host edits the list.
    internal sealed class CrewAttributes : CrewReplica
    {
        readonly List<PilotProgress> guests=new();
        bool pending;
        int reported;
        internal PilotProgress? Confirmed { get; private set; }

        internal CrewAttributes(CrewSession crew,Expedition game):base(crew,game)
        {
            if(crew.ResumingAttributes is { } saved) guests.AddRange(saved);
        }

        internal PilotProgress[] Capture() => guests.ToArray();
        internal PilotProgress For(int peer) => peer>0 && peer<=guests.Count?guests[peer-1]:default;

        void Tell(int peer,PilotProgress p,Experience source=Experience.Quest)
        {
            using var stream=new MemoryStream(14);
            using var writer=new BinaryWriter(stream);
            writer.Write(p.Paid);
            writer.Write(p.XP);
            writer.Write((byte)p.Strength);
            writer.Write((byte)p.Running);
            writer.Write((byte)p.Fortitude);
            writer.Write((byte)p.Breathing);
            writer.Write((byte)p.Reach);
            writer.Write((byte)source);
            Send(stream.ToArray(),peer);
        }

        // Only personal quest receipts travel from the owner. The host sets
        // the payout, keeps the receipt and refuses all workshop claims.
        internal void Report(int bits)
        {
            bits&=Rewards.Known;
            if(!Confirmed.HasValue || crew.Returning || (bits&~reported)==0) return;
            reported|=bits;
            using var stream=new MemoryStream(4);
            using var writer=new BinaryWriter(stream);
            writer.Write(bits);
            Send(stream.ToArray(),0);
        }

        internal void Award(int peer,Experience source,int id)
        {
            if(!crew.IsHost || game?.Creative==true || peer<=0 || peer>guests.Count) return;
            var p=For(peer);
            if(!p.Award(source,id)) return;
            guests[peer-1]=p;
            crew.FreightChanged();
            Tell(peer,p,source);
        }

        readonly HashSet<int> airborne=new();
        internal override void Left(int peer) => airborne.Remove(peer);
        internal override void Tick(float dt,bool publish)
        {
            if(!crew.IsHost || !publish || game?.Creative==true) return;
            foreach(var pilot in crew.Pilots)
            {
                if(pilot.Peer<=0 || !pilot.Heard || pilot.Away) continue;
                var frame=pilot.Frame;
                if(!frame.Landed) airborne.Add(pilot.Peer);
                else if(!frame.Lost && !frame.Afloat && pilot.Peer<=guests.Count)
                {
                    var p=For(pilot.Peer);
                    if(!airborne.Remove(pilot.Peer) && p.Sites!=0) continue;
                    bool earned=p.Land(frame.World,frame.Latitude,frame.Longitude);
                    guests[pilot.Peer-1]=p;
                    if(!earned) continue;
                    crew.FreightChanged();
                    Tell(pilot.Peer,p,Experience.Landing);
                }
            }
        }

        internal override void Joined(int peer)
        {
            // Existing buildings predate a new member's participation.
            while(guests.Count<peer) guests.Add(default);
            var p=For(peer);
            int workshop=crew.Get<CrewHomes>().WorkshopQuests&Rewards.Known;
            p.Upgrade(workshop);
            p.Paid|=workshop;
            guests[peer-1]=p;
            Tell(peer,p);
        }

        internal void Earn(int peer,int bits)
        {
            if(peer<=0 || peer>guests.Count) return;
            var p=For(peer);
            if(!p.Earn(bits)) return;
            guests[peer-1]=p;
            crew.FreightChanged();
            Tell(peer,p);
        }

        internal bool Request(PilotAttribute a,int spent)
        {
            if(pending || !Confirmed.HasValue || crew.Returning) return false;
            pending=true;
            Send(new byte[]{(byte)a,(byte)spent},0);
            return true;
        }

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            long size=reader.BaseStream.Length-reader.BaseStream.Position;
            if(crew.IsHost)
            {
                if(source<=0 || source>guests.Count) return Verdict.Malformed;
                if(size==4)
                {
                    int bits=reader.ReadInt32();
                    if((bits&~(QuestBits.Personal&Rewards.Known))!=0) return Verdict.Malformed;
                    Earn(source,bits);
                    return Verdict.Applied;
                }
                if(size!=2) return Verdict.Malformed;
                var a=(PilotAttribute)reader.ReadByte();
                int spent=reader.ReadByte();
                var p=For(source);
                // A repeated request cannot spend the next point.
                if(p.Spend(a,spent))
                {
                    guests[source-1]=p;
                    crew.FreightChanged();
                }
                Tell(source,p);
            }
            else
            {
                if(source!=0 || size!=14) return Verdict.Malformed;
                var p=new PilotProgress { Format=1, Paid=reader.ReadInt32(), XP=reader.ReadInt32(), Strength=reader.ReadByte(),
                    Running=reader.ReadByte(), Fortitude=reader.ReadByte(),
                    Breathing=reader.ReadByte(), Reach=reader.ReadByte() };
                var cause=(Experience)reader.ReadByte();
                if(!p.Valid || cause>Experience.Landing) return Verdict.Malformed;
                bool live=Confirmed.HasValue;
                pending=false;
                Confirmed=p;
                game.ConfirmAttributes(p,cause,live);
            }
            return Verdict.Applied;
        }
    }

    public sealed partial class CrewSession
    {
        internal PilotProgress[] ResumingAttributes => IsHost?coming?.Stay.GuestAttributes:null;
        internal void CaptureGuestAttributes(JourneyRecord state)
        {
            state.Stay.GuestAttributes=Get<CrewAttributes>().Capture();
            state.Stay.PilotHashes=core.PilotHashes();
        }
    }
}

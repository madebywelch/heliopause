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
        internal PilotProgress? Confirmed { get; private set; }

        internal CrewAttributes(CrewSession crew,Expedition game):base(crew,game)
        {
            if(crew.ResumingAttributes is { } saved) guests.AddRange(saved);
        }

        internal PilotProgress[] Capture() => guests.ToArray();
        internal PilotProgress For(int peer) => peer>0 && peer<=guests.Count?guests[peer-1]:default;

        void Tell(int peer,PilotProgress p)
        {
            Send(new byte[]{(byte)p.Paid,(byte)p.Strength,(byte)p.Running,(byte)p.Fortitude,
                (byte)p.Breathing,(byte)p.Reach},peer);
        }

        internal override void Joined(int peer)
        {
            while(guests.Count<peer) guests.Add(default);
            var p=For(peer);
            p.Earn(crew.Get<CrewHomes>().WorkshopQuests);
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
                if(size!=2 || source<=0 || source>guests.Count) return Verdict.Malformed;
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
                if(source!=0 || size!=6) return Verdict.Malformed;
                var p=new PilotProgress { Paid=reader.ReadByte(), Strength=reader.ReadByte(),
                    Running=reader.ReadByte(), Fortitude=reader.ReadByte(),
                    Breathing=reader.ReadByte(), Reach=reader.ReadByte() };
                if(!p.Valid) return Verdict.Malformed;
                pending=false;
                Confirmed=p;
                game.ConfirmAttributes(p);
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

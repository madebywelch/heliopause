using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace Heliopause
{
    // One optional trailer per ground group. Admission precedes welcome and
    // each decision shares the frame of the stroke that earned it.
    internal sealed class CrewGroundBook
    {
        // Decision and Heard are from files written before guests saved the number
        // of an award. Nobody can tell whether those were paid, so they stay settled.
        enum Entry : byte { Clock, Pilot, Decision, Heard, Award, Saved, Piles, Homes }
        internal sealed class Balance
        {
            internal float Hopper, Reserved;
            internal float Available => Math.Max(0,Hopper-Reserved);
            internal uint Issued, Saved;
            // Ore that no guest has yet reported in a save, oldest first.
            internal readonly Queue<(uint id,byte[] slip)> Owed=new();
        }

        internal readonly List<string> Hashes=new();
        readonly List<Balance> pilots=new();
        internal double Epoch { get; private set; }

        internal CrewGroundTrail Trail;
        internal PileBook Piles=new();

        // Replay only needs the last complete home image. Keep it compressed
        // until the clock, pilot numbers and terrain have all been restored.
        internal const int HomeLimit=64*1024*1024;
        byte[] homes;

        internal static void WriteHomes(BinaryWriter w,string image)
        {
            w.Write((byte)Entry.Homes);
            long start=w.BaseStream.Position;
            using(var zip=new DeflateStream(w.BaseStream,CompressionLevel.Fastest,true))
            using(var writer=new StreamWriter(zip)) writer.Write(image);
            if(w.BaseStream.Position-start>HomeLimit) throw new InvalidDataException("Crew homes exceed journal limit");
        }

        internal string TakeHomes()
        {
            if(homes==null) return null;
            using var zip=new DeflateStream(new MemoryStream(homes),CompressionMode.Decompress);
            using var reader=new StreamReader(zip);
            homes=null;
            return reader.ReadToEnd();
        }

        internal System.Threading.Tasks.Task CommitPiles(List<(int peer,PileBook.Receipt slip,int old,PileBook.Entry next)> batch)
        {
            return GroundLog.Order.File?.Commit(w=>WritePiles(w,batch),background:true);
        }

        internal static void WritePiles(BinaryWriter w,List<(int peer,PileBook.Receipt slip,int old,PileBook.Entry next)> batch)
        {
            w.Write((byte)Entry.Piles);
            w.Write(batch.Count);
            foreach(var change in batch)
            {
                w.Write(change.peer);
                change.slip.Write(w);
                w.Write(change.old);
                w.Write(change.next!=null);
                if(change.next!=null) PileBook.Write(w,change.next);
            }
        }

        void Commit(Action<BinaryWriter> entry)
        {
            GroundLog.Order.File?.Commit(entry);
            Trail?.Commit(entry);
        }

        internal Balance For(int peer) => pilots[peer-1];

        internal void Admit(string identity,int peer)
        {
            if(peer!=pilots.Count+1) throw new InvalidDataException("Crew pilot out of order");
            Hashes.Add(identity);
            pilots.Add(new Balance());
            Commit(w=>
            {
                w.Write((byte)Entry.Pilot);
                w.Write(peer);
                w.Write(Convert.FromBase64String(identity));
            });
        }

        // A friend saves one fixed header per pilot in PilotHashes order, then
        // just the successful receipts. Reserve even the pieces still falling.
        const int Limit=4096;
        int outstanding;
        internal bool Room => outstanding+GroundJudge.PossibleAwards<=Limit;

        internal string Capture()
        {
            if(pilots.Count==0) return null;
            using var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes);
            foreach(var balance in pilots)
            {
                w.Write(balance.Issued);
                w.Write(balance.Saved);
                w.Write(balance.Hopper);
                w.Write((ushort)balance.Owed.Count);
                foreach(var award in balance.Owed) w.Write(award.slip);
            }
            return Convert.ToBase64String(bytes.ToArray());
        }

        internal static CrewGroundBook Restore(string[] hashes,string saved)
        {
            var book=new CrewGroundBook();
            hashes??=Array.Empty<string>();
            book.Hashes.AddRange(hashes);
            // Before host accounts, pilot numbers were already permanent.
            if(string.IsNullOrEmpty(saved))
            {
                foreach(var hash in hashes) book.pilots.Add(new Balance());
                return book;
            }
            byte[] data;
            try { data=Convert.FromBase64String(saved); }
            catch(FormatException) { return null; }
            using var r=new BinaryReader(new MemoryStream(data));
            if(hashes.Length==0 || hashes.Length>data.Length/14) return null;
            foreach(var hash in hashes)
            {
                if(r.BaseStream.Position+14>data.Length) return null;
                var balance=new Balance { Issued=r.ReadUInt32(), Saved=r.ReadUInt32(), Hopper=r.ReadSingle() };
                if(balance.Saved>balance.Issued || !(balance.Hopper>=0 && balance.Hopper<=GroundTool.Full)) return null;
                book.pilots.Add(balance);
                int count=r.ReadUInt16();
                book.outstanding+=count;
                if(book.outstanding>Limit) return null;
                uint previous=balance.Saved;
                for(int i=0;i<count;i++)
                {
                    if(!CrewTerrain.ReadAward(r,out var slip,out uint id) || id<=previous || id>balance.Issued) return null;
                    balance.Owed.Enqueue((id,slip));
                    previous=id;
                }
            }
            return r.BaseStream.Position==data.Length ? book : null;
        }

        internal uint Next(int peer) => checked(For(peer).Issued+1);

        // The slip carries the number that Next gave.
        internal void Decide(int peer,byte[] slip)
        {
            var balance=For(peer);
            uint id=++balance.Issued;
            Commit(w=>
            {
                w.Write((byte)Entry.Award);
                w.Write(peer);
                w.Write(id);
                w.Write(balance.Hopper);
                w.Write((byte)slip.Length);
                w.Write(slip);
            });
            if(CrewTerrain.Pays(slip))
            {
                balance.Owed.Enqueue((id,slip));
                outstanding++;
            }
        }

        // The pilot's own save holds everything up to this number.
        internal bool Save(int peer,uint number)
        {
            var balance=For(peer);
            if(number>balance.Issued) return false;
            if(number<=balance.Saved) return true;
            Settle(balance,number);
            Commit(w=>
            {
                w.Write((byte)Entry.Saved);
                w.Write(peer);
                w.Write(number);
            });
            return true;
        }

        void Settle(Balance balance,uint number)
        {
            balance.Saved=number;
            while(balance.Owed.TryPeek(out var award) && award.id<=number)
            {
                balance.Owed.Dequeue();
                outstanding--;
            }
        }

        internal void Write(BinaryWriter w,Action<BinaryWriter> entry)
        {
            w.Write(Epoch=BinarySystem.Time);
            if(entry==null) w.Write((byte)Entry.Clock);
            else entry(w);
        }

        internal void Read(BinaryReader r)
        {
            double epoch=r.ReadDouble();
            if(!double.IsFinite(epoch) || epoch<Epoch) throw new InvalidDataException("Invalid crew clock");
            Epoch=epoch;
            var entry=(Entry)r.ReadByte();
            if(entry==Entry.Clock) return;
            if(entry==Entry.Homes)
            {
                long length=r.BaseStream.Length-r.BaseStream.Position;
                if(length is <1 or >HomeLimit) throw new InvalidDataException("Invalid crew homes length");
                homes=r.ReadBytes((int)length);
                return;
            }
            if(entry==Entry.Piles)
            {
                int n=r.ReadInt32();
                if(n<1 || n>pilots.Count) throw new InvalidDataException();
                while(n-->0) Piles.Replay(r,r.ReadInt32());
                return;
            }
            int peer=r.ReadInt32();
            if(entry==Entry.Pilot && peer==pilots.Count+1)
            {
                var hash=r.ReadBytes(32);
                if(hash.Length!=32) throw new EndOfStreamException();
                Hashes.Add(Convert.ToBase64String(hash));
                pilots.Add(new Balance());
                return;
            }
            if(peer<=0 || peer>pilots.Count) throw new InvalidDataException("Unknown ground pilot");
            var balance=For(peer);
            if(entry is Entry.Decision or Entry.Award)
            {
                uint id=r.ReadUInt32();
                float held=r.ReadSingle();
                if(entry==Entry.Decision) r.ReadBoolean();
                int length=r.ReadByte();
                byte[] slip=r.ReadBytes(length);
                if(!(held>=0 && held<=GroundTool.Full) || length<20 || length>CrewTerrain.LongestSlip || slip.Length!=length ||
                    id!=balance.Issued+1 || entry==Entry.Award && !CrewTerrain.Numbered(slip,id))
                    throw new InvalidDataException("Invalid ground decision");
                balance.Hopper=held;
                balance.Issued++;
                if(entry==Entry.Award && CrewTerrain.Pays(slip))
                {
                    balance.Owed.Enqueue((id,slip));
                    outstanding++;
                }
                return;
            }
            if(entry is not (Entry.Heard or Entry.Saved)) throw new InvalidDataException("Unknown crew ground entry");
            uint number=r.ReadUInt32();
            if(number==0 || number>balance.Issued) throw new InvalidDataException("Invalid ground acknowledgment");
            if(entry==Entry.Saved) Settle(balance,number);
        }
    }
}

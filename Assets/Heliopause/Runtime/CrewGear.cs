using System;
using System.Collections.Generic;
using System.IO;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Personal equipment follows the pilot, even while the flight frame
    // belongs to another ship. A packet never chooses whose gear it changes.
    internal sealed class CrewGear : CrewReplica
    {
        enum Kind : byte { Update, Begin, Resume }
        internal struct State
        {
            // Exactly four possible values per slot, including empty.
            public ulong Slots;
            public byte Selected;
            public Tool Equipped,Held;
            public double Suit,Reserve;
            public bool Scoped,OnSuit,Refilling;
            public Tool this[int i] => (Tool)((Slots>>(2*i))&3);

            public bool Valid
            {
                get
                {
                    if(Selected>=Inventory.SlotCount || !(Suit is >=0 and <=Expedition.CrewSuitCapacity) ||
                        !(Reserve is >=0 and <=Inventory.Cartridge) || OnSuit && Refilling ||
                        Equipped is not (Tool.None or Tool.Monocular or Tool.Detector) ||
                        Held!=Tool.None && Held!=Tool.Cartridge && Held!=Equipped ||
                        Scoped && Held!=Tool.Monocular) return false;
                    int seen=0,belt=1;
                    for(int i=0;i<Inventory.SlotCount;i++)
                    {
                        var item=this[i];
                        if(item==Tool.None) continue;
                        int bit=1<<(int)item;
                        if((seen&bit)!=0) return false;
                        seen|=bit;
                        if(i<Inventory.BeltSize) belt|=bit;
                    }
                    const int kit=(1<<(int)Tool.Cartridge)|(1<<(int)Tool.Monocular)|(1<<(int)Tool.Detector);
                    return seen==kit && (belt&(1<<(int)Equipped))!=0 && (belt&(1<<(int)Held))!=0;
                }
            }

            public bool Same(in State other) => Slots==other.Slots && Selected==other.Selected &&
                Held==other.Held && Scoped==other.Scoped && Equipped==other.Equipped &&
                OnSuit==other.OnSuit && Refilling==other.Refilling && Reserve==other.Reserve && Suit==other.Suit;

            public void Write(BinaryWriter writer)
            {
                writer.Write(Slots);
                writer.Write(Selected);
                writer.Write((byte)Equipped);
                writer.Write((byte)Held);
                writer.Write((byte)((Scoped?1:0)|(OnSuit?2:0)|(Refilling?4:0)));
                writer.Write(Suit);
                writer.Write(Reserve);
            }

            public static bool Read(BinaryReader reader,out State state)
            {
                state=default;
                if(reader.BaseStream.Length-reader.BaseStream.Position!=28) return false;
                state.Slots=reader.ReadUInt64();
                state.Selected=reader.ReadByte();
                state.Equipped=(Tool)reader.ReadByte();
                state.Held=(Tool)reader.ReadByte();
                byte flags=reader.ReadByte();
                state.Scoped=(flags&1)!=0;
                state.OnSuit=(flags&2)!=0;
                state.Refilling=(flags&4)!=0;
                state.Suit=reader.ReadDouble();
                state.Reserve=reader.ReadDouble();
                return flags<8 && state.Valid;
            }
        }

        readonly Dictionary<int,State> active=new();
        // Bound session memory, even if a host cycles through many guests.
        const int Retained=64;
        // By pilot number. Only the secret that earned a number can return to
        // it, so nobody can collect someone else's pack.
        readonly Dictionary<int,State> departed=new();
        readonly Queue<int> order=new();
        bool ready;

        internal CrewGear(CrewSession crew,Expedition game):base(crew,game) => ready=crew.IsHost;

        internal State For(int peer) => active.TryGetValue(peer,out var gear)?gear:default;

        static byte[] Encode(Kind kind,in State state)
        {
            using var data=new MemoryStream(29);
            using var writer=new BinaryWriter(data);
            writer.Write((byte)kind);
            state.Write(writer);
            return data.ToArray();
        }

        internal override void Tick(float dt,bool publish)
        {
            if(!ready || !publish) return;
            var state=game.Pack.CaptureGear(game);
            if(!state.Valid || state.Same(For(crew.LocalPeer))) return;
            active[crew.LocalPeer]=state;
            Send(Encode(Kind.Update,state));
        }

        internal override void Joined(int peer)
        {
            if(Pilot(peer)==null) return;
            // Clients wait for this targeted answer before publishing. Their
            // freshly created belt cannot overwrite a returning pilot's pack.
            if(departed.TryGetValue(peer,out var saved))
            {
                active[peer]=saved;
                Send(Encode(Kind.Resume,saved),peer);
            }
            else Send(new[]{(byte)Kind.Begin},peer);
            foreach(var item in active)
                if(item.Key!=peer) Replay(item.Key,Encode(Kind.Update,item.Value),peer);
        }

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            var kind=(Kind)reader.ReadByte();
            if(kind is Kind.Begin or Kind.Resume)
            {
                if(source!=0 || crew.IsHost || ready) return Verdict.Malformed;
                if(kind==Kind.Resume)
                {
                    if(!State.Read(reader,out var saved)) return Verdict.Malformed;
                    game.RestoreGear(saved);
                }
                else if(reader.BaseStream.Position!=reader.BaseStream.Length) return Verdict.Malformed;
                ready=true;
                return Verdict.Applied;
            }
            if(kind!=Kind.Update || source==crew.LocalPeer || !State.Read(reader,out var state)) return Verdict.Malformed;
            var pilot=Pilot(source);
            if(pilot==null) return Verdict.Ignored;
            // Cabin air can recharge the suit, never its disposable cartridge.
            if(crew.IsHost && active.TryGetValue(source,out var previous) &&
                state.Reserve>previous.Reserve) return Verdict.Ignored;
            active[source]=state;
            return Verdict.Applied;
        }

        internal override void Left(int peer)
        {
            if(!active.Remove(peer,out var gear) || !crew.IsHost) return;
            if(!departed.ContainsKey(peer))
            {
                if(order.Count==Retained) departed.Remove(order.Dequeue());
                order.Enqueue(peer);
            }
            departed[peer]=gear;
        }
    }

    public sealed partial class Expedition
    {
        internal const double CrewSuitCapacity=SuitCapacity;
        internal double CrewSuitSeconds => suitSeconds;
        internal void RestoreGear(in CrewGear.State state)
        {
            if(Pack.Open) Pack.Close(this);
            Pack.RestoreGear(state);
            suitSeconds=state.Suit;
        }
    }

    public sealed partial class Inventory
    {
        internal CrewGear.State CaptureGear(Expedition game)
        {
            ulong bits=0;
            for(int i=0;i<SlotCount;i++) bits|=(ulong)slots[i]<<(2*i);
            Tool hand=OnFoot(game) && !Open && !Carrying(game)?Held:Tool.None;
            return new CrewGear.State
            {
                Slots=bits, Selected=(byte)Selected, Equipped=equipped, Held=hand,
                Scoped=Scoped && hand==Tool.Monocular, Reserve=Reserve,
                Suit=game.CrewSuitSeconds, OnSuit=game.OnSuit, Refilling=game.RefillingSuit
            };
        }

        internal void RestoreGear(in CrewGear.State state)
        {
            Reset();
            for(int i=0;i<SlotCount;i++) slots[i]=state[i];
            Selected=state.Selected;
            Reserve=state.Reserve;
            equipped=state.Equipped;
            CountStored();
        }
    }
}

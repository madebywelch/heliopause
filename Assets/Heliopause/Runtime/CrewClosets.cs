using System.Collections.Generic;
using System.IO;

namespace Heliopause
{
    // What hangs in every ship. Its captain says so whenever it changes. Somebody
    // aboard asks him for a suit and gives his own for it in the same breath, so
    // neither is ever in two places. The host does the same for the closets of homes.
    internal sealed class CrewClosets : CrewReplica
    {
        enum Kind : byte { Hang, Ask, Answer }
        const int Hangers=3, Homes=-1;
        readonly Dictionary<int,ItemStore> ships=new();
        readonly Dictionary<int,byte[]> last=new();
        int told=-1;
        byte serial;
        int keeper=-1;
        Inventory.Tool requested;
        internal bool Waiting => keeper>=0;

        internal CrewClosets(CrewSession crew,Expedition game):base(crew,game) {}

        // The closet of somebody's ship. Empty until he has said what is in it.
        internal ItemStore Of(int peer)
        {
            if(!ships.TryGetValue(peer,out var store)) ships[peer]=store=ItemStore.Closet();
            return store;
        }

        static byte[] Pack(System.Action<BinaryWriter> body)
        {
            using var stream=new MemoryStream(48);
            using var w=new BinaryWriter(stream);
            body(w);
            return stream.ToArray();
        }

        internal override void Tick(float dt,bool publish)
        {
            if(!publish || game.Hull==ShipType.Swift || told==game.Closet.Revision) return;
            told=game.Closet.Revision;
            var say=Pack(w=> { w.Write((byte)Kind.Hang); for(int i=0;i<Hangers;i++) CrewGear.State.Write(w,game.Closet.Slots[i]); });
            last[crew.LocalPeer]=say;
            Send(say);
        }

        internal override void Joined(int peer)
        {
            foreach(var pair in last) if(pair.Key!=peer) Replay(pair.Key,pair.Value,peer);
        }

        internal bool Ask(SuitCloset closet,int place,ItemStack wanted,ItemStack given)
        {
            if(Waiting) return false;
            keeper=closet.Site!=null?0:closet.Ship;
            requested=wanted.Item;
            serial++;
            Send(Pack(w=>
            {
                w.Write((byte)Kind.Ask); w.Write(serial);
                w.Write(closet.Site!=null?Homes:closet.Ship);
                w.Write((ushort)(closet.Site?.Id??0)); w.Write(closet.Fitting);
                w.Write((byte)place); w.Write((byte)wanted.Item);
                CrewGear.State.Write(w,given);
            }));
            return true;
        }

        internal override Verdict Receive(int source,BinaryReader r)
        {
            switch((Kind)r.ReadByte())
            {
                case Kind.Hang:
                {
                    var hung=new ItemStack[Hangers];
                    for(int i=0;i<Hangers;i++)
                    {
                        hung[i]=CrewGear.State.Stack(r);
                        if(!hung[i].Valid || !hung[i].Empty && !Outfits.Is(hung[i].Item)) return Verdict.Malformed;
                    }
                    if(source==crew.LocalPeer) return Verdict.Ignored;
                    var store=Of(source);
                    hung.CopyTo(store.Slots,0);
                    store.Revision++;
                    last[source]=Pack(w=> { w.Write((byte)Kind.Hang); foreach(var s in hung) CrewGear.State.Write(w,s); });
                    return Verdict.Applied;
                }
                case Kind.Ask:
                {
                    byte number=r.ReadByte();
                    int ship=r.ReadInt32();
                    ushort site=r.ReadUInt16();
                    ushort fitting=r.ReadUInt16();
                    int place=r.ReadByte();
                    var wanted=(Inventory.Tool)r.ReadByte();
                    var given=CrewGear.State.Stack(r);
                    if(place>=Hangers || !given.Valid || !given.Empty && !Outfits.Is(given.Item) || wanted!=Inventory.Tool.None && !Outfits.Is(wanted)) return Verdict.Malformed;
                    ItemStore store=null;
                    if(ship==Homes) { if(crew.IsHost && game?.Home.Ledger.Find(site) is HomeSite home) home.Lockers.TryGetValue(fitting,out store); else if(!crew.IsHost) return Verdict.Ignored; }
                    else if(game!=null && ship==crew.LocalPeer && game.Hull!=ShipType.Swift) store=game.Closet;
                    else return Verdict.Ignored;
                    bool ok=store!=null && place<store.Hangers && store.Slots[place].Item==wanted && (ship==Homes || Pilot(source)?.Aboard==ship);
                    var out_=ok?store.Slots[place]:default;
                    if(ok)
                    {
                        store.Slots[place]=given;
                        store.Revision++;
                        game.ClosetHeard();
                    }
                    Send(Pack(w=> { w.Write((byte)Kind.Answer); w.Write(source); w.Write(number); w.Write(ok); CrewGear.State.Write(w,out_); }));
                    return Verdict.Applied;
                }
                case Kind.Answer:
                {
                    int to=r.ReadInt32();
                    byte number=r.ReadByte();
                    bool ok=r.ReadBoolean();
                    var stack=CrewGear.State.Stack(r);
                    if(!stack.Valid || !stack.Empty && !Outfits.Is(stack.Item)) return Verdict.Malformed;
                    if(!Waiting || source!=keeper || to!=crew.LocalPeer || number!=serial) return Verdict.Ignored;
                    if(ok && stack.Item!=requested) return Verdict.Malformed;
                    keeper=-1;
                    game.Granted(ok,stack);
                    return Verdict.Applied;
                }
                default: return Verdict.Malformed;
            }
        }

        internal override void Left(int peer)
        {
            ships.Remove(peer);
            last.Remove(peer);
            if(keeper==peer) keeper=-1;
        }
    }
}

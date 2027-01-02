using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // One kg of ground per block. The press draws directly under its feet.
    // The hose holds cubic metres of loosened soil.
    internal struct SoilPacking
    {
        internal const float HandSeconds=5, PowerSeconds=.5f, Duration=Items.KitKg*HandSeconds;
        internal static float Soil => Items.KitKg*GroundJudge.Bulk/GroundMatter.Soil.bulk;
        internal bool Running, Waiting, Ready;
        internal uint LastAward;
        internal float Seconds;

        internal void Stop() { Running=false; Seconds=0; }

        internal bool Advance(float dt,float held,ItemStore pack)
        {
            if(Ready && pack.Add(Inventory.Tool.Kit,Inventory.BeltSize)) Ready=false;
            if(!Running || Waiting || Ready) return false;
            if(held<Soil || pack.Room(Inventory.Tool.Kit,Inventory.BeltSize)<0)
            {
                Stop();
                return false;
            }
            Seconds=Math.Min(Duration,Seconds+dt);
            return Seconds>=Duration;
        }

        // A guest can fill the last slot while the host is answering.
        internal void Finish(ItemStore pack)
        {
            Waiting=false;
            Seconds=0;
            Ready=!pack.Add(Inventory.Tool.Kit,Inventory.BeltSize);
            if(Ready) Stop();
        }
    }

    // The building stock as crates in slots. The ledger alone knows how much there
    // is, in kilograms. This only keeps where the player sees it, so a crate is
    // never counted twice, whatever lies in the slots around it.
    internal sealed class CrateShelf
    {
        internal const int Stack=20;
        internal readonly int[] Count;
        // Null for the ship, otherwise the home whose stock this is.
        internal readonly HomeSite Site;
        // No more slots than this, so that the rest stays free for other things.
        readonly int most;
        int wish=-1, left=-1;
        internal int Kg { get; private set; }
        internal int Used { get; private set; }
        internal int Last { get; private set; }=-1;
        // Kilograms in the last crate if that one is not full.
        internal int Rest => Kg%Items.KitKg;

        internal CrateShelf(int slots,int most,HomeSite site=null) => (Count,this.most,Site)=(new int[slots],most,site);

        internal bool Part(int i) => i==Last && Rest>0;
        internal int Whole(int i) => Count[i]-(Part(i)?1:0);
        internal int Weight(int i,int n) => n>=Count[i] && Part(i)?(Count[i]-1)*Items.KitKg+Rest:n*Items.KitKg;
        // The next crates that arrive stand here, the next that go come from there.
        internal void Expect(int slot) => wish=slot;
        internal void Release(int slot) => left=slot;

        // Stacks stay where the player put them. Only the difference moves.
        internal void Show(int kg,ItemStore under)
        {
            Kg=kg;
            int want=(kg+Items.KitKg-1)/Items.KitKg, have=0;
            for(int i=0;i<Count.Length;i++)
            {
                if(Taken(under,i)) Count[i]=0;
                have+=Count[i]=Math.Min(Count[i],Stack);
            }
            void Lay(int i)
            {
                int n=Math.Min(Stack-Count[i],want-have);
                Count[i]+=n;
                have+=n;
            }
            if(want>have && wish>=0 && !Taken(under,wish)) { Lay(wish); wish=-1; }
            for(int i=0;i<Count.Length && want>have;i++) if(Count[i]>0) Lay(i);
            for(int i=0;i<Count.Length && want>have && Stacks()<most;i++) if(Count[i]==0 && !Taken(under,i)) Lay(i);
            void Lift(int i)
            {
                int n=Math.Min(Count[i],have-want);
                Count[i]-=n;
                have-=n;
            }
            if(have>want && left>=0) { Lift(left); left=-1; }
            for(int i=Count.Length-1;i>=0 && have>want;i--) Lift(i);
            Last=Array.FindLastIndex(Count,n=>n>0);
            // What finds no slot stands on the last stack.
            if(want>have && Last>=0) Count[Last]+=want-have;
            Used=Stacks();
        }
        int Stacks()
        {
            int n=0;
            foreach(int c in Count) if(c>0) n++;
            return n;
        }
        static bool Taken(ItemStore under,int i) => under!=null && i<under.Slots.Length && !under.Slots[i].Empty;

        internal bool Move(int from,int to,int n)
        {
            n=Math.Min(n,Math.Min(Count[from],Stack-Count[to]));
            if(from==to || n<=0) return false;
            Count[from]-=n;
            Count[to]+=n;
            return true;
        }
    }

    public sealed partial class Inventory
    {
        internal SoilPacking Packing;

        internal void PackSoil(ref float soil,float dt,CrewTerrain host=null)
        {
            if(!Packing.Advance(dt,soil,Store)) return;
            if(host!=null)
            {
                Packing.Waiting=host.PackSoil();
                return;
            }
            soil-=SoilPacking.Soil;
            Packing.Finish(Store);
        }

        // One row more under the grid beside the pack: what is near and can be reached
        // from here, the stock of the home while aboard and of the ship while at home.
        internal const int Strip=3, StripStart=SlotCount+ItemStore.Ship+1;
        internal CrateShelf Racks { get; private set; }
        internal CrateShelf Yard { get; private set; }
        internal string YardName => Yard?.Site==null?"Ship":"Home";
        // How much of a stack is in the hand while it is dragged.
        internal int Amount { get; private set; }
        Expedition user;
        // An old save can have a completely full drawer plus ledger stock.
        // Show the excess only until an ordinary place opens up.
        readonly CrateShelf ownHold=new(ItemStore.Ship+1,ItemStore.Ship);
        CrateShelf hold => guestShip>=0 ? Racks : ownHold;
        int guestShip=-1;
        internal int BesideSlots => Racks==hold ? Math.Max(ItemStore.Ship,hold.Last+1) :
            Math.Max(Beside?.Slots.Length??0,Racks?.Count.Length??0);

        bool Aft(int slot,out CrateShelf shelf,out int i)
        {
            bool strip=slot>=StripStart;
            shelf=strip?Yard:Racks;
            i=strip?slot-StripStart:slot-SlotCount;
            return slot>=SlotCount && shelf!=null && i<shelf.Count.Length;
        }
        internal bool Crated(int slot,out CrateShelf shelf,out int i) => Aft(slot,out shelf,out i) && shelf.Count[i]>0;
        internal int Crates(int slot) => Crated(slot,out var shelf,out int i)?shelf.Count[i]:At(slot).Count;

        internal bool OpenStores(Expedition game)
        {
            if(Open || game.Paused || !game.Hull.UtilityRoom || !OnFoot(game) || Carrying(game) || !game.AtStores) return false;
            Show(game);
            OpenShip(game);
            return true;
        }

        // The world keeps moving behind the pack. Recheck the ship at release,
        // before either the item slots or the building stock can change.
        bool CheckStores()
        {
            if(Racks==hold && guestShip!=(user.Crew?.Visiting==true?user.Crew.Me.Aboard:-1))
            {
                Close(user);
                return false;
            }
            if(!user.Hull.UtilityRoom) return true;
            if(Racks is { Site:null })
            {
                if(OnFoot(user) && !Carrying(user) && user.AtShipStock) return true;
            }
            else if(Yard is not { Site:null } || user.Crew?.Visiting!=true && Racks?.Site is HomeSite site && Reach(user,site)) return true;
            Close(user);
            return false;
        }

        void OpenShip(Expedition game)
        {
            if(game.Crew?.Visiting==true)
            {
                guestShip=game.Crew.Me.Aboard;
                var makers=game.Crew.Get<CrewMakers>();
                Beside=makers.OpenHold(guestShip);
                Remote=makers.MoveHold;
                BesideName=game.Crew.Pilot(guestShip).Hull.Name;
                Racks=new CrateShelf(ItemStore.Ship+1,ItemStore.Ship);
                LayCrates();
                return;
            }
            Beside=game.Stores;
            BesideName=game.Hull.Name;
            Racks=hold;
            if(game.Home.NearestOwn(HomeLedger.Hose) is HomeSite near) Yard=new CrateShelf(Strip,Strip,near);
            LayCrates();
        }

        // By a home or in it: what lies in its yard, and the ship if it stands near.
        void OpenHome(Expedition game,HomeSite site)
        {
            Beside=new ItemStore(0);
            BesideName=site.Name.Length>0?site.Name:"Home";
            Racks=new CrateShelf(8,8,site);
            if(Reach(game,site) && (!game.Hull.UtilityRoom || game.Crew?.Visiting!=true)) Yard=new CrateShelf(Strip,Strip);
            LayCrates();
        }
        static bool Reach(Expedition game,HomeSite site)
        {
            site.Plan(Vector3.zero,out double e,out double n);
            return game.Home.ShipNear(game.FreightPeer,site.Anchor.World,e,n);
        }

        int StockOf(CrateShelf shelf) => shelf.Site?.Stock ?? user.Home.Ledger.Stock(guestShip>=0?guestShip:user.FreightPeer);

        internal void LayCrates()
        {
            if(user==null || Beside==null) return;
            if(Yard?.Site is HomeSite gone && user.Home.Ledger.Find(gone.Id)!=gone) Yard=null;
            if(Racks==hold && hold.Count[ItemStore.Ship]>0 && Beside.Used<ItemStore.Ship)
                hold.Count[ItemStore.Ship]=0;
            Racks?.Show(StockOf(Racks),Beside);
            Yard?.Show(StockOf(Yard),null);
        }

        internal bool Shown(int slot) => slot<SlotCount ? Store.Takes(slot,Tool.Kit) || !Store.Slots[slot].Empty : (slot>=StripStart?Yard!=null:
            slot-SlotCount<BesideSlots);

        // All that one pilot has within reach, in one line.
        internal string Sum
        {
            get
            {
                string Said(CrateShelf shelf) => shelf==null?"":$"    {(shelf.Site==null?"Ship":"Home")} {shelf.Kg:N0} blocks";
                return $"Pack {Store.Holds(Tool.Kit)*Items.KitKg:N0} blocks{(Racks?.Site==null?Said(Racks)+Said(Yard):Said(Yard)+Said(Racks))}";
            }
        }

        void DropShelves()
        {
            if(guestShip>=0) Remote=null;
            guestShip=-1;
            Racks=Yard=null;
            Amount=0;
        }

        // The wheel, or L1 and R1, while something is carried.
        void Weigh(Hands k)
        {
            if(Dragging<0) return;
            float wheel=k.Wheel;
            int step=wheel>0 || k.Down(Act.NextTool)?1:wheel<0 || k.Down(Act.PrevTool)?-1:0;
            if(step==0) return;
            Moving=true;
            Amount=Mathf.Clamp(Amount+step,1,Mathf.Max(1,Crates(Dragging)));
        }

        static bool Stacks(Tool item) => Items.Of(item).Limit>1;

        string Place(int slot)
        {
            if(slot<BeltSize) return $"Belt {slot+1}";
            if(slot<SlotCount) return $"Pack {slot-BeltSize+1}";
            if(slot>=StripStart) return YardName+" blocks";
            int index=slot-SlotCount;
            if(index<Beside.Hangers) return $"Hanger {index+1}";
            if(Oven!=null) return index<Furnace.Half?$"Ore in {index+1}":$"Bars out {index-Furnace.Half+1}";
            return $"{BesideName} {index+1}";
        }

        // Stock left over from a build can include part of a crate. Count
        // that space as occupied before accepting whole crates from the pack.
        int HoldRoom => Math.Max(0,(ItemStore.Ship-Beside.Used)*CrateShelf.Stack-
            (hold.Kg+Items.KitKg-1)/Items.KitKg);

        // Resolve redirects before showing the drop and again at release.
        // A crate represents ledger stock, not an item in the slot beneath it.
        bool Resolve(int from,ref int to,ref int n,out float delta,out bool swap)
        {
            delta=0;
            swap=false;
            if(guestShip>=0 && from>=SlotCount && to>=SlotCount) return false;
            var source=At(from);
            if(Crated(from,out var shelf,out int c))
            {
                if(to<SlotCount)
                {
                    n=Math.Min(n,Math.Min(shelf.Whole(c),Store.Fits(Tool.Kit)));
                    if(!Store.Takes(to,Tool.Kit) || !At(to).Empty && (At(to).Item!=Tool.Kit || At(to).Count>=CrateShelf.Stack))
                        to=Store.Room(Tool.Kit,BeltSize);
                    if(guestShip>=0 && to>=0) n=Math.Min(n,CrateShelf.Stack-At(to).Count);
                    delta=n*Items.KitKg;
                    return to>=0 && n>0;
                }
                if(!Aft(to,out var other,out int d)) return false;
                if(shelf==other)
                {
                    if(!At(to).Empty && !Crated(to,out _,out _)) return swap=n==shelf.Count[c];
                    n=Math.Min(n,CrateShelf.Stack-other.Count[d]);
                }
                return n>0;
            }
            if(from<SlotCount && to>=SlotCount && source.Item==Tool.Kit && Beside.Hangers==0)
            {
                if(!Aft(to,out _,out _))
                {
                    if(LockerSite==null || Yard==null) return false;
                    to=StripStart;
                }
                if(Racks==hold && to<StripStart) n=Math.Min(n,HoldRoom);
                delta=-n*Items.KitKg;
                return n>0;
            }
            // Swapping a pack kit into the underlying item store would bypass
            // the builder ledger. Use a free pack slot as for a block transfer.
            if(Racks==hold && from>=SlotCount && to<SlotCount && At(to).Item==Tool.Kit)
            {
                to=Store.Room(source.Item,BeltSize);
                if(to<0) return false;
            }
            if(Crated(to,out var rack,out _))
            {
                if(rack!=Racks) return false;
                if(from>=SlotCount) return swap=n==source.Count;
                to=BesideRoom(source.Item);
                if(to<0) return false;
            }
            if(!Find(from,out var a,out int i) || !Find(to,out var b,out int j) ||
                !Allowed(a,i,b,j,n) || a.Reserved==i || b.Reserved==j || !b.Takes(j,source.Item)) return false;
            var target=b.Slots[j];
            int limit=Items.Of(source.Item).Limit;
            if(!target.Empty && target.Item==source.Item && limit>1) n=Math.Min(n,limit-target.Count);
            else if(!target.Empty)
            {
                if(n!=source.Count || !a.Takes(i,target.Item)) return false;
                swap=true;
            }
            if(a!=b) delta=(source.Kg*n/source.Count-(swap?target.Kg:0))*(a==Store?-1:1);
            return n>0;
        }

        internal string Destination(Burden load,float allowance=Burden.Free)
        {
            int to=Hover,n=Amount;
            string label=$"{n} × {(lifted.Item==Tool.Fitting?HomeShape.Name(lifted.Fitting):Items.Of(lifted.Item).Name)}";
            if(to<0 || to==Dragging) return label+"     /     Choose a slot";
            if(!StillThere || !Resolve(Dragging,ref to,ref n,out float delta,out bool swap))
                return label+"     /     Cannot put that here";
            string place=lifted.Item==Tool.Kit && Aft(to,out var shelf,out _)?
                (shelf.Site==null?"Ship":"Home")+" blocks":Place(to);
            string action=swap?"Swap with":n<Amount?$"{n} fit in":"To";
            string move=$"{label} / {action} {place}";
            string effect=Burden.Slowdown(new Burden(load.Kg+delta).PaceAt(allowance));
            return effect.Length==0?move:$"{move} / {effect}";
        }

        // Null if crates have no part in this move.
        bool? Carry(int from,int to,int n)
        {
            bool stock=Crated(from,out var a,out int i), onto=Aft(to,out var b,out int j);
            bool crate=At(from).Item==Tool.Kit;
            if(!crate)
            {
                if(!onto || b.Count[j]==0) return null;
                // Something else let go of over a stack of crates.
                if(b!=Racks || from>=StripStart) return false;
                if(from<SlotCount) return BesideRoom(At(from).Item) is int free && free>=0 && Shift(from,free,n);
                if(!Items.Move(Beside,from-SlotCount,Beside.Revision,Beside,j,Beside.Revision)) return false;
                (b.Count[from-SlotCount],b.Count[j])=(b.Count[j],0);
                LayCrates();
                return true;
            }
            n=Math.Min(n,Crates(from));
            if(from<SlotCount && to<SlotCount) return null;
            if(!stock) // Out of the pack. In a locker of a home a crate joins the stock of that home.
            {
                if(from>=SlotCount || Beside?.Hangers>0) return null;
                if(!onto) { if(LockerSite==null || Yard==null) return false; b=Yard; j=-1; }
                else if(b==Racks && j<Beside.Slots.Length && !Beside.Slots[j].Empty) j=-1;
                if(b==hold) n=Math.Min(n,HoldRoom);
                if(n<=0) return false;
                b.Expect(j);
                return Order(b,-n,from);
            }
            if(to<SlotCount)
            {
                n=Math.Min(n,a.Whole(i));
                if(n==0) { user.CrewNotice($"This crate holds {a.Rest} of {Items.KitKg} blocks"); return false; }
                if(!Store.Slots[to].Empty && Store.Slots[to].Item!=Tool.Kit) to=Store.Room(Tool.Kit,BeltSize);
                n=Math.Min(n,Store.Fits(Tool.Kit));
                if(to<0 || n==0) { user.CrewNotice(HomeLedger.Explain(HomeRefusal.Pack)); return false; }
                a.Release(i);
                return Order(a,n,to);
            }
            if(!onto) return false;
            if(a==b)
            {
                if(a==Racks && j<Beside.Slots.Length && !Beside.Slots[j].Empty)
                {
                    if(n<a.Count[i] || !Items.Move(Beside,j,Beside.Revision,Beside,i,Beside.Revision)) return false;
                    (a.Count[i],a.Count[j])=(0,a.Count[i]);
                }
                else if(!a.Move(i,j,n)) return false;
                LayCrates();
                return true;
            }
            // Between the ship and the home, no pack needed.
            var site=a.Site??b.Site;
            int kg=a.Weight(i,n);
            a.Release(i);
            b.Expect(j);
            if(!user.Home.Haul(site,a.Site==null?kg:-kg)) return false;
            LayCrates();
            return true;
        }

        // Above zero into the pack. The ledger is asked, and in somebody else's
        // session the answer comes from the host.
        bool Order(CrateShelf shelf,int n,int slot)
        {
            ushort site=shelf.Site?.Id??0;
            if(user.Crew?.Active==true && !user.Crew.IsHost)
            {
                if(!user.Crew.Get<CrewHomes>().Order(site,n,slot)) return false;
            }
            else
            {
                var no=user.Home.Ledger.Crates(user.FreightPeer,site,n,user.Home,out int moved);
                if(no!=HomeRefusal.None) { user.CrewNotice(HomeLedger.Explain(no)); return false; }
                if(moved>0) Store.Put(Tool.Kit,moved,slot,BeltSize); else Store.Draw(slot,-moved);
                user.Home.Touch();
            }
            user.SwitchSound(n>0);
            Recount();
            return true;
        }

        internal void Recount()
        {
            if(!Bound(equipped)) equipped=Tool.None;
            CountStored();
            LayCrates();
        }

        // Where one more would go in the grid beside the pack, as a slot of the page.
        int BesideRoom(Tool item)
        {
            if(Beside==null) return -1;
            int limit=Items.Of(item).Limit;
            for(int i=0;i<Beside.Slots.Length;i++) if(Beside.Slots[i].Item==item && Beside.Slots[i].Count<limit && Beside.Takes(i,item)) return SlotCount+i;
            for(int i=0;i<Beside.Slots.Length;i++) if(Beside.Slots[i].Empty && Beside.Takes(i,item) && (Racks==null || Racks.Count[i]==0)) return SlotCount+i;
            return -1;
        }

        // The extra strip is a separate store. Never empty it along with the locker.
        internal enum Transfer { One, Half, Stack, Kind, All }

        int AcrossTarget(int slot)
        {
            var item=At(slot).Item;
            if(slot>=SlotCount)
            {
                for(int i=0;i<SlotCount;i++)
                    if(Store.Slots[i].Item==item && Store.Slots[i].Count<Items.Of(item).Limit && Store.Takes(i,item)) return i;
                return Store.Free(item,BeltSize);
            }
            if(item!=Tool.Kit || Beside.Hangers>0) return BesideRoom(item);
            var shelf=Racks??Yard;
            if(shelf==null || shelf==hold && HoldRoom==0) return -1;
            int j=Array.FindIndex(shelf.Count,c=>c is >0 and <CrateShelf.Stack);
            if(j<0) j=shelf==Racks?Array.FindIndex(shelf.Count,c=>c>0):0;
            if(j<0) j=Math.Max(0,BesideRoom(item)-SlotCount);
            return (shelf==Racks?SlotCount:StripStart)+j;
        }

        internal bool CanSend(int slot)
        {
            if(Beside==null || At(slot).Empty || slot==Store.Reserved ||
                user?.Crew?.Get<CrewHomes>() is { Building: not 0 } ||
                Remote!=null && (Store.Reserved>=0 || user.Crew.Get<CrewHomes>().LockerBusy)) return false;
            int to=AcrossTarget(slot), count=Crates(slot);
            return to>=0 && Resolve(slot,ref to,ref count,out _,out bool swap) && !swap;
        }

        static bool SameKind(ItemStack a,ItemStack b) => a.Item==b.Item && a.Fitting==b.Fitting;

        internal void TransferAcross(int slot,Transfer action)
        {
            if(Beside==null || At(slot).Empty) return;
            if(action is Transfer.One or Transfer.Half)
            {
                if(Single(slot) || Crates(slot)==1) SendAcross(slot,action==Transfer.One?1:Math.Max(1,Crates(slot)/2));
                return;
            }
            if(action==Transfer.Stack) { SendAcross(slot); return; }
            if(!CanSend(slot)) return;
            var source=At(slot);
            int start=slot<SlotCount?0:slot<StripStart?SlotCount:StripStart;
            int end=slot<SlotCount?SlotCount:slot<StripStart?StripStart:Total;
            if(Remote!=null)
            {
                QueueMove(slot,Crates(slot));
                for(int i=start;i<end;i++)
                    if(i!=slot && (action==Transfer.All || SameKind(source,At(i))) && CanSend(i))
                        QueueMove(i,Crates(i));
                ContinueBatch();
                return;
            }
            SendAcross(slot);
            for(int i=start;i<end && Beside!=null;i++)
                if(i!=slot && (action==Transfer.All || SameKind(source,At(i))) && CanSend(i)) SendAcross(i);
        }

        // A guest sends one move at a time. Keep the original source
        // stacks so a later reply cannot send a replacement item.
        readonly LinkedList<(int slot,ItemStack source,int count)> batch=new();
        void QueueMove(int slot,int count) => batch.AddLast((slot,At(slot),count));

        internal bool ContinueBatch(bool accepted=true)
        {
            if(!accepted || !Open || Remote==null) batch.Clear();
            while(batch.Count>0)
            {
                var (slot,source,count)=batch.First.Value;
                batch.RemoveFirst();
                if(!source.Equals(At(slot)) || !CanSend(slot)) continue;
                int to=AcrossTarget(slot), fit=count;
                if(!Resolve(slot,ref to,ref fit,out _,out _) || !Shift(slot,to,fit)) continue;
                // Top off a partial stack, then send its remainder to a free slot.
                if(fit<count && (source.Item!=Tool.Kit || guestShip>=0))
                {
                    source.Charge=Math.Max(0,source.Charge-source.Charge*fit/source.Count);
                    source.Count-=(byte)fit;
                    batch.AddFirst((slot,source,count-fit));
                }
                return true;
            }
            return false;
        }

        void NoRoomAcross(int slot)
        {
            if(Oven==null)
            {
                if(slot>=SlotCount) user?.CrewNotice(HomeLedger.Explain(HomeRefusal.Pack));
                else if(Racks==hold) user?.CrewNotice("Ship hold full");
                return;
            }
            if(slot>=SlotCount)
            {
                user?.CrewNotice("Pack full. Move a stack to ship storage.");
                return;
            }
            if(!Stuff.IsOre(At(slot).Item)) return;
            // A partial stack in the pack can still make room for a whole tray slot.
            foreach(var stack in Beside.Slots)
                if(!stack.Empty && Store.Fits(stack.Item)>=stack.Count)
                {
                    user?.CrewNotice("Furnace full. Take a stack back.");
                    return;
                }
            user?.CrewNotice("Furnace full. Make room in your pack.");
        }

        // Fill started stacks first, then continue in a vacant slot. A host
        // request or a ledger order owns the whole move once submitted.
        internal bool SendAcross(int slot,int n=int.MaxValue)
        {
            if(Beside==null || At(slot).Empty || slot==Store.Reserved) return false;
            int left=Math.Min(n,Crates(slot));
            if(Remote!=null)
            {
                if(!CanSend(slot))
                {
                    if(AcrossTarget(slot)<0) NoRoomAcross(slot);
                    return false;
                }
                QueueMove(slot,left);
                return ContinueBatch();
            }
            bool moved=false;
            while(left>0 && Beside!=null)
            {
                int to=AcrossTarget(slot);
                if(to<0)
                {
                    if(!moved) NoRoomAcross(slot);
                    break;
                }
                int before=Crates(slot);
                bool ledger=Crated(slot,out _,out _) || slot<SlotCount && At(slot).Item==Tool.Kit && Beside.Hangers==0;
                if(!Shift(slot,to,left)) break;
                moved=true;
                if(ledger || Crates(slot)>=before) break;
                left-=before-Crates(slot);
            }
            return moved;
        }

        // A click on a stack without moving it sends one of it across.
        bool SendOne(int slot)
        {
            if(!Single(slot)) return false;
            CancelDrag();
            SendAcross(slot,1);
            return true;
        }
        bool Single(int slot) => Beside!=null && Stacks(At(slot).Item);
    }

    internal sealed partial class HomeLedger
    {
        // Crates between a stock and a pack, above zero into the pack. Site zero is
        // the asker's own ship. Whoever asks moves exactly what comes back in moved.
        internal HomeRefusal Crates(int peer,ushort site,int n,IHomeWorld world,out int moved)
        {
            moved=0;
            if(site==0)
            {
                if(!stores.TryGetValue(peer,out int kg)) return HomeRefusal.Reach;
                moved=Math.Min(n,kg/Items.KitKg);
                if(moved==0) return HomeRefusal.Stock;
                stores[peer]=kg-moved*Items.KitKg;
                return HomeRefusal.None;
            }
            var home=Find(site);
            if(home==null) return HomeRefusal.Changed;
            if(!world.Ready(home)) return HomeRefusal.CatchingUp;
            if(n>0?peer!=home.Owner:!world.MayBuild(peer,home.Owner)) return HomeRefusal.Owner;
            home.Plan(Vector3.zero,out double e,out double north);
            if(!world.Present(peer,home) && !world.ShipNear(peer,home.Anchor.World,e,north)) return HomeRefusal.Reach;
            moved=Math.Min(n,home.Stock/Items.KitKg);
            if(moved==0) return HomeRefusal.Stock;
            home.Stock-=moved*Items.KitKg;
            home.Revision++;
            Changed?.Invoke(home,new HomeChange { Action=HomeAction.Haul });
            return HomeRefusal.None;
        }

        // Saves from before the crates have some in slots of their own.
        internal static int Unpack(ItemStore store)
        {
            int n=store.Holds(Inventory.Tool.Kit);
            for(int i=0;i<store.Slots.Length;i++) if(store.Slots[i].Item==Inventory.Tool.Kit) store.Slots[i]=default;
            if(n>0) store.Revision++;
            return n*Items.KitKg;
        }
    }

    internal sealed partial class HomeField
    {
        // The home that the player stands in or beside.
        internal HomeSite Beside()
        {
            foreach(var site in Ledger.Sites)
                if(AtStock(game.FreightPeer,site)) return site;
            return null;
        }

        internal static bool AtStock(HomeSite site,Vector3 p)
        {
            foreach(var part in site.Parts.Values)
            {
                var off=HomeShape.Centre(part.Key)-p;
                if(off.x*off.x+off.z*off.z<4.5f*4.5f && off.y is >-2 and <4) return true;
            }
            foreach(var f in site.Fittings.Values)
                if(f.Kind is HomeKind.Charger or HomeKind.Pad && (f.Position-p).sqrMagnitude<6.5f*6.5f) return true;
            return false;
        }
    }
}

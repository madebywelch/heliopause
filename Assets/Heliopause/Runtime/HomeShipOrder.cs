using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    internal sealed partial class HomeSite
    {
        // A centre on a seam can touch several sections. Dictionary order
        // can change on Continue and on guests, so use the lowest fitting id.
        internal bool DrayDeck(in HomeFitting outline,out Vector3 at,out Quaternion turn)
        {
            at=outline.Position;
            turn=outline.Rotation;
            var centre=new Vector2(at.x,at.z);
            int best=int.MaxValue;
            foreach(var (id,pad) in Pads)
            {
                if(id>=best || !pad.Full || pad.Grading || !Fittings.TryGetValue(id,out var f)) continue;
                var p=pad.In(f,centre);
                var half=PadWork.Span(pad.Shape);
                if(Mathf.Abs(p.x)>half.x+.04f || Mathf.Abs(p.y)>half.y+.04f) continue;
                best=id;
                at.y=pad.Face(f,centre);
                turn=pad.Pose(f)*Quaternion.Inverse(f.Rotation)*outline.Rotation;
            }
            return best!=int.MaxValue;
        }

        internal Matrix4x4 DrayPose(in HomeFitting outline)
        {
            DrayDeck(outline,out var at,out var turn);
            return Matrix4x4.TRS(at,turn,Vector3.one);
        }

        // Count the 3 m squares shared by full, edge and corner sections.
        // Check each corner against the same plane, including the far rim.
        internal bool DrayBerth(in HomeFitting outline)
        {
            foreach(var house in Fittings.Values)
                if(house.Kind==HomeKind.Greenhouse && Greenhouse.InBerth(house,outline)) return false;
            return Paved(outline,6,12);
        }

        internal bool Paved(in HomeFitting outline,int across,int along)
        {
            if(!DrayDeck(outline,out var at,out var turn)) return false;
            var up=turn*Vector3.up;
            var centre=new Vector2(at.x,at.z);
            Span<bool> covered=stackalloc bool[across*along];
            covered.Clear();
            int count=0;
            foreach(var (id,pad) in Pads)
            {
                if(!pad.Full || pad.Grading || !Fittings.TryGetValue(id,out var f) || (f.Yaw-outline.Yaw)%6!=0) continue;
                var span=PadWork.Span(pad.Shape);
                for(float x=1.5f-span.x;x<span.x;x+=3)
                for(float z=1.5f-span.y;z<span.y;z+=3)
                {
                    var middle=pad.Out(f,new(x,z));
                    var p=PadWork.Turned(middle-centre,-outline.Yaw*HomeFitting.Turn);
                    int col=Mathf.FloorToInt(p.x/3+across*.5f), row=Mathf.FloorToInt(p.y/3+along*.5f);
                    if((uint)col>=across || (uint)row>=along) continue;
                    int index=row*across+col;
                    // A diagonal run accumulates rounding on the 5 cm grid.
                    if(covered[index] || Mathf.Abs(p.x-(col-(across-1)*.5f)*3)>.09f || Mathf.Abs(p.y-(row-(along-1)*.5f)*3)>.09f) continue;
                    for(int i=0;i<4;i++)
                    {
                        var corner=pad.Out(f,new(x+(i<2?-1.5f:1.5f),z+(i%2==0?-1.5f:1.5f)));
                        var point=new Vector3(corner.x,pad.Face(f,corner),corner.y);
                        if(Mathf.Abs(Vector3.Dot(point-at,up))>.005f) return false;
                    }
                    covered[index]=true;
                    if(++count==covered.Length) return true;
                }
            }
            return false;
        }

        // The fitting owns the pose, including when the outline moves.
        internal readonly Dictionary<ushort,HomeShipOrder> Ships=new();
        internal int SlipState(ushort id) => Ships.TryGetValue(id,out var order)?Math.Min((int)order.Stage,(int)HomeShipOrder.Step.Wiring):0;
    }

    internal sealed class HomeShipOrder
    {
        internal enum Step : byte { Plan, Keel, Ribs, Decks, HalfSkin, Wiring, Engines, Starboard, Helm, Complete }
        internal enum Request : byte { Start, Give, Cancel, Collect, Take, Stow, Connect, PortEngine, StarboardEngine, Helm, StartTurnstone }

        // The plug returns to its bracket on Continue. Only a seated cable is saved.
        internal int Carrier=-1;
        // Port rib feet 9 and 3, measured from the platform (dray/hull.py).
        internal static readonly PowerPort.Socket Feed=new(new(-2.66f,1.35f,2.079f),Quaternion.LookRotation(Vector3.left));
        internal static readonly PowerPort.Socket Aft=new(new(-2.66f,1.35f,-4.907f),Feed.Facing);

        // Aft lift flanges and the pilot seat rails, in platform coordinates (dray/plan.py).
        internal static readonly (Request request,Step stage,Bounds mount,string name)[] Stations={
            (Request.PortEngine,Step.Engines,new(new(-4.72f,3.36f,-7.15f),new(1.46f,.18f,1.46f)),"port engines"),
            (Request.StarboardEngine,Step.Starboard,new(new(4.72f,3.36f,-7.15f),new(1.46f,.18f,1.46f)),"starboard engines"),
            (Request.Helm,Step.Helm,new(new(0,2.69f,14),new(.84f,.12f,.98f)),"helm")
        };

        internal string DeliveryStatus, Receipt;

        internal string Next => Stage switch
        {
            Step.Engines=>"Fit the port engines under the aft orange ring",
            Step.Starboard=>"Fit the starboard engines under the aft orange ring",
            Step.Helm=>"Set the helm in the cab via the port steps",
            Step.Complete=>DeliveryStatus??"Dray complete. Step off the ship to board at the door.",
            _=>"Connect the Dray wiring first"
        };

        // Append only. The indices of the gram totals are saved.
        static (Tool item,string name,int grams)[] Bill(int iron,int graphite) => new (Tool,string,int)[]{
            (Stuff.Item(Matter.Iron),"iron ore",iron), (Stuff.Item(Matter.Graphite),"graphite",graphite),
            (Tool.Wire,"wire",60000), (Tool.Glass,"glass",20000), (Tool.Carbon,"carbon",30000),
            (Tool.Aluminium,"aluminium",40000), (Tool.Circuits,"circuits",12000),
            (Tool.Canister,"oil",400*Pool.Density(Pool.Oil))
        };
        static readonly (Tool item,string name,int grams)[] dray=Bill(1000000,250000), legacyTurnstone=Bill(750000,180000);
        static readonly (Tool item,string name,int grams)[] turnstone=TurnstoneBill();

        static (Tool item,string name,int grams)[] TurnstoneBill()
        {
            var rows=legacyTurnstone;
            Array.Resize(ref rows,rows.Length+1);
            rows[^1]=(Tool.Alloy,"hard alloy",CourierManifest.TurnstoneBars*1000);
            return rows;
        }
        readonly (Tool item,string name,int grams)[] bill;
        readonly int earth;
        readonly int[] given;
        internal readonly ShipType Hull;

        HomeShipOrder(ShipType hull,bool legacy=false)
        {
            Hull=hull;
            bill=hull==ShipType.Dray?dray:legacy?legacyTurnstone:turnstone;
            given=new int[bill.Length+1];
            earth=(int)hull.DryKg*1000;
            foreach(var row in bill) earth-=row.grams;
        }

        internal static HomeShipOrder Start(ShipType hull)
        {
            var order=new HomeShipOrder(hull);
            if(hull==ShipType.Turnstone)
            {
                var bars=ItemStack.Of(Tool.Alloy,CourierManifest.TurnstoneBars);
                // Returns unload last in first out, so the deposit stays until the order closes.
                order.cargo.Add(bars);
                order.given[turnstone.Length-1]=Grams(bars);
            }
            return order;
        }

        static ShipType HullFor(int id) => id==ShipType.Dray.Id?ShipType.Dray:id==ShipType.Turnstone.Id?ShipType.Turnstone:null;

        readonly List<ItemStack> cargo=new();
        internal bool Returning { get; private set; }
        internal int EarthKg => given[bill.Length]/1000;
        internal int MissingKg => earth/1000-EarthKg;

        // Old saves called the unbuilt stage Ribs (zero).
        internal Step Stage { get; private set; }
        internal bool Supplied
        {
            get
            {
                // Turnstone plans can hold stock, but only the Dray has a build and delivery path.
                if(Hull!=ShipType.Dray || Returning || MissingKg!=0) return false;
                for(int i=0;i<bill.Length;i++) if(given[i]<bill[i].grams) return false;
                return true;
            }
        }

        internal static RobotUnit Builder(HomeSite site,ushort id)
        {
            foreach(var crew in site.Crews.Values)
                foreach(var u in crew.Units)
                    if(u.Task is RobotTask.Keel or RobotTask.Greenhouse && u.Ship==id) return u;
            return null;
        }

        // A plate laid, a fitting moved or a section lifted changes the site revision.
        // Avoid surveying the entire berth on every frame of a four minute weld.
        int surveyed=-1;
        bool supported;
        internal bool Supported(HomeSite site,in HomeFitting fitting)
        {
            if(surveyed!=site.Revision)
            {
                supported=site.DrayBerth(fitting);
                surveyed=site.Revision;
            }
            return supported;
        }

        string Work(HomeSite site,in HomeFitting fitting)
        {
            if(Hull==ShipType.Turnstone) return "Materials stored    Construction unavailable";
            if(Stage==Step.Wiring) return "Hull complete    Take the wiring by the port side door";
            if(Stage>=Step.Engines) return Next;
            if(!Supported(site,fitting)) return HomeLedger.Explain(HomeRefusal.ShipBerth);
            var u=Builder(site,fitting.Id);
            if(u==null) return site.Crews.Count==0?"Place a builder at this home":"Waiting for a free, charged builder";
            if(!u.Stands || u.Help) return "Builder needs help";
            if(u.Held) return "Clear the builder’s path";
            return Stage switch
            {
                Step.Plan=>"Laying the keel",
                Step.Keel=>"Raising the ribs",
                Step.Ribs=>"Fitting floors and tanks",
                Step.Decks=>"Fitting the first half of the skin",
                _=>"Finishing the skin"
            };
        }

        internal string Prompt(HomeSite site,in HomeFitting fitting,bool creative=false)
        {
            if(Returning) return Hull.Name+" cancelled    E   Take returns    F   Refill tray";
            string need="";
            for(int i=0;i<bill.Length;i++)
            {
                var row=bill[i];
                int left=row.grams-given[i];
                if(left<=0) continue;
                need+=row.item==Tool.Canister ? $"  {left/(double)Pool.Density(Pool.Oil):0.###} L oil" : $"  {left/1000} {row.name}";
            }
            if(MissingKg>0) need+=$"  {MissingKg} earth";
            return Hull.Name+"    E   Tray    "+(need.Length==0?Work(site,fitting):creative?"F   Supply for free":"F   Give tray + stock    Missing (kg)"+need)+"    Shift+F   Cancel";
        }

        static int Grams(in ItemStack stack) => stack.Item==Tool.Canister?(int)stack.Charge:
            stack.Count*(Stuff.IsOre(stack.Item)?(int)Stuff.LumpKg:1)*1000;

        // Ore comes in 3 kg lumps. Keep the last whole lump (and any last
        // part-filled can) with the order so cancellation loses no grade or oil.
        internal bool Give(ItemStore tray,int kg)
        {
            given[bill.Length]+=kg*1000;
            int before=cargo.Count;
            for(int s=0;s<tray.Slots.Length;s++)
            {
                ref var stack=ref tray.Slots[s];
                if(stack.Empty) continue;
                for(int i=0;i<bill.Length;i++)
                {
                    if(stack.Item!=bill[i].item || given[i]>=bill[i].grams || Grams(stack)==0) continue;
                    int unit=Grams(stack)/stack.Count;
                    int count=Math.Min(stack.Count,(bill[i].grams-given[i]+unit-1)/unit);
                    var paid=stack;
                    if(count==stack.Count) stack=default;
                    else
                    {
                        paid.Count=(byte)count;
                        paid.Charge*=count/(double)stack.Count;
                        stack.Count-=paid.Count;
                        stack.Charge-=paid.Charge;
                    }
                    given[i]+=Grams(paid);
                    cargo.Add(paid);
                    tray.Revision++;
                    break;
                }
            }
            return kg>0 || before!=cargo.Count;
        }

        // Save the same real stacks as a delivery, including any previous contributions.
        internal void SupplyFree()
        {
            given[bill.Length]=earth/1000*1000;
            for(int i=0;i<bill.Length;i++)
            {
                var item=bill[i].item;
                var one=ItemStack.Of(item);
                if(item==Tool.Canister) one.Charge=ItemStack.OilCapacity;
                if(Stuff.IsOre(item)) one.Charge=1;
                int unit=Grams(one);
                while(given[i]<bill[i].grams)
                {
                    int count=Math.Min(Items.Of(item).Limit,(bill[i].grams-given[i]+unit-1)/unit);
                    var stack=one;
                    stack.Count=(byte)count;
                    stack.Charge*=count;
                    cargo.Add(stack);
                    given[i]+=Grams(stack);
                }
            }
        }

        internal bool NeedsBuilder => Stage<Step.Wiring && Supplied;
        internal void Advance() => Stage++;

        internal bool Return(ItemStore tray)
        {
            Carrier=-1;
            Stage=Step.Plan;
            Returning=true;
            given[bill.Length]=0;
            for(int s=0;s<tray.Slots.Length && cargo.Count>0;s++)
            {
                if(!tray.Slots[s].Empty) continue;
                var stack=cargo[cargo.Count-1];
                tray.Slots[s]=stack;
                tray.Revision++;
                cargo.RemoveAt(cargo.Count-1);
                for(int i=0;i<bill.Length;i++) if(stack.Item==bill[i].item) given[i]-=Grams(stack);
            }
            return cargo.Count==0;
        }

        [Serializable]
        internal struct Record
        {
            public int Fitting, Hull;
            public Step Stage;
            public string Receipt;
            public bool Returning;
            public int[] Grams;
            public ItemStack[] Cargo;
        }

        internal static Record[] Capture(HomeSite site)
        {
            var rows=new Record[site.Ships.Count];
            int n=0;
            foreach(var (id,order) in site.Ships)
                rows[n++]=new Record { Fitting=id, Hull=order.Hull.Id, Stage=order.Stage, Returning=order.Returning, Receipt=order.Receipt,
                    Grams=(int[])order.given.Clone(), Cargo=order.cargo.ToArray() };
            return rows;
        }

        static bool Bind(HomeSite site,int id,HomeShipOrder order) =>
            id is >0 and <=ushort.MaxValue && site.Fittings.TryGetValue((ushort)id,out var f) &&
            (order.bill!=turnstone || order.given[turnstone.Length-1]==turnstone[^1].grams) &&
            (order.Stage==Step.Plan || order.Stage<=Step.Complete && order.Supplied) &&
            f.Kind==HomeKind.DrayOutline && site.Ships.TryAdd((ushort)id,order);

        internal static bool Restore(HomeSite site,Record row)
        {
            if(HullFor(row.Hull) is not ShipType hull || row.Cargo==null) return false;
            // Earlier Turnstone plans had no deposit and their last total is entirely earth.
            bool legacy=hull==ShipType.Turnstone && row.Grams?.Length==legacyTurnstone.Length+1;
            var order=new HomeShipOrder(hull,legacy) { Stage=row.Stage, Returning=row.Returning, Receipt=row.Receipt };
            var bill=order.bill;
            if(row.Grams?.Length!=order.given.Length) return false;
            int kg=row.Grams[bill.Length];
            if(kg<0 || kg>order.earth || kg%1000!=0 || row.Returning && (kg!=0 || row.Cargo.Length==0)) return false;
            order.given[bill.Length]=kg;
            foreach(var stack in row.Cargo)
            {
                if(!stack.Valid || stack.Empty || Grams(stack)==0) return false;
                int i=Array.FindIndex(bill,r=>r.item==stack.Item);
                if(i<0 || order.given[i]>=bill[i].grams) return false;
                order.given[i]+=Grams(stack);
                order.cargo.Add(stack);
            }
            return order.given.AsSpan().SequenceEqual(row.Grams) && Bind(site,row.Fitting,order);
        }

        // Only the host needs the stacks. Guests see totals with the same
        // revision as the outline, including on joining a flight.
        internal static void Write(BinaryWriter w,HomeSite site)
        {
            if(site.Ships.Count==0) return;
            w.Write((ushort)site.Ships.Count);
            foreach(var (id,order) in site.Ships)
            {
                w.Write(id);
                w.Write((byte)order.Hull.Id);
                if(order.Hull==ShipType.Turnstone) w.Write(order.bill==legacyTurnstone);
                w.Write(order.Returning);
                w.Write((byte)order.Stage);
                w.Write(order.Carrier);
                foreach(int grams in order.given) w.Write(grams);
            }
        }

        internal static bool Read(BinaryReader r,HomeSite site)
        {
            site.Ships.Clear();
            long left=r.BaseStream.Length-r.BaseStream.Position;
            if(left==0) return true;
            if(left<2) return false;
            int count=r.ReadUInt16();
            if(count==0) return false;
            for(int n=0;n<count;n++)
            {
                if(r.BaseStream.Length-r.BaseStream.Position<9) return false;
                ushort id=r.ReadUInt16();
                if(HullFor(r.ReadByte()) is not ShipType hull) return false;
                if(hull==ShipType.Turnstone && r.BaseStream.Length-r.BaseStream.Position<7) return false;
                var order=new HomeShipOrder(hull,hull==ShipType.Turnstone && r.ReadBoolean()) { Returning=r.ReadBoolean(), Stage=(Step)r.ReadByte(), Carrier=r.ReadInt32() };
                if(r.BaseStream.Length-r.BaseStream.Position<4*order.given.Length) return false;
                if(order.Carrier< -1 || order.Carrier>=0 && order.Stage!=Step.Wiring) return false;
                for(int i=0;i<order.given.Length;i++)
                {
                    int grams=r.ReadInt32();
                    if(grams<0 || grams>(i==order.bill.Length?order.earth:order.bill[i].grams+ItemStack.OilCapacity)) return false;
                    order.given[i]=grams;
                }
                if(!Bind(site,id,order)) return false;
            }
            return r.BaseStream.Position==r.BaseStream.Length;
        }
    }

    internal sealed partial class HomeLedger
    {
        internal void FinishHullStage(HomeSite site,ushort id)
        {
            site.Ships[id].Advance();
            site.Revision++;
            Changed?.Invoke(site,new HomeChange { Action=HomeAction.ShipOrder, Fitting=id });
        }

        internal bool CarryingCable(int peer)
        {
            foreach(var site in sites)
            {
                if(site.Cable.Carrier==peer) return true;
                foreach(var ship in site.Ships.Values) if(ship.Carrier==peer) return true;
            }
            return false;
        }

        internal void Delivered(HomeSite site,ushort id)
        {
            site.Revision++;
            Changed?.Invoke(site,new HomeChange { Action=HomeAction.ShipOrder, Fitting=id });
        }

        internal void ReleaseWire(HomeSite site,ushort id)
        {
            site.Ships[id].Carrier=-1;
            site.Revision++;
            Changed?.Invoke(site,new HomeChange { Action=HomeAction.ShipOrder, Fitting=id });
        }

        HomeRefusal ShipOrder(HomeSite site,in HomeEdit edit,IHomeWorld world,ref HomeCost? bars)
        {
            ushort id=edit.Fitting;
            if(site.Revision!=edit.Revision || !site.Fittings.TryGetValue(id,out var f) || f.Kind!=HomeKind.DrayOutline ||
                !site.Lockers.TryGetValue(id,out var tray)) return HomeRefusal.Changed;
            site.Ships.TryGetValue(id,out var order);
            var request=(HomeShipOrder.Request)edit.State;
            foreach(var station in HomeShipOrder.Stations)
            {
                if(request!=station.request) continue;
                if(order?.Stage!=station.stage) return HomeRefusal.Changed;
                var mount=site.DrayPose(f).MultiplyPoint3x4(station.mount.center);
                if(!world.Beside(edit.Peer,site,mount,station.stage==HomeShipOrder.Step.Helm?1.95f:3.2f)) return HomeRefusal.Reach;
                order.Advance();
                return HomeRefusal.None;
            }
            if(request is HomeShipOrder.Request.Take or HomeShipOrder.Request.Stow or HomeShipOrder.Request.Connect)
            {
                if(order?.Stage!=HomeShipOrder.Step.Wiring) return HomeRefusal.Changed;
                var socket=request==HomeShipOrder.Request.Connect?HomeShipOrder.Aft:HomeShipOrder.Feed;
                if(!world.Beside(edit.Peer,site,site.DrayPose(f).MultiplyPoint3x4(socket.Seat),3.2f)) return HomeRefusal.Reach;
                if(request==HomeShipOrder.Request.Take)
                {
                    if(order.Carrier>=0 || CarryingCable(edit.Peer)) return HomeRefusal.Changed;
                    order.Carrier=edit.Peer;
                }
                else
                {
                    if(order.Carrier!=edit.Peer) return HomeRefusal.Changed;
                    order.Carrier=-1;
                    if(request==HomeShipOrder.Request.Connect) order.Advance();
                }
                return HomeRefusal.None;
            }
            if(!world.Reaches(edit.Peer,site,f.Position)) return HomeRefusal.Reach;
            switch(request)
            {
                case HomeShipOrder.Request.Start or HomeShipOrder.Request.StartTurnstone when order==null && tray.Empty:
                    if(!site.DrayBerth(f)) return HomeRefusal.ShipBerth;
                    var hull=request==HomeShipOrder.Request.StartTurnstone?ShipType.Turnstone:ShipType.Dray;
                    if(!Creative && hull==ShipType.Turnstone)
                    {
                        if(bars is not HomeCost have || have.Alloy<CourierManifest.TurnstoneBars) return HomeRefusal.Alloy;
                        bars=have-new HomeCost(0,alloy:CourierManifest.TurnstoneBars);
                    }
                    order=HomeShipOrder.Start(hull);
                    if(Creative) order.SupplyFree();
                    site.Ships.Add(id,order);
                    break;
                case HomeShipOrder.Request.Give when order is { Returning:false }:
                    if(Creative) { order.SupplyFree(); break; }
                    int kg=Math.Min(order.MissingKg,Within(edit.Peer,site,world));
                    if(kg>0 && Pay(site,edit.Peer,kg,world)!=HomeRefusal.None) return HomeRefusal.Stock;
                    if(!order.Give(tray,kg)) return HomeRefusal.ShipSupply;
                    break;
                case HomeShipOrder.Request.Cancel when order is { Returning:false }:
                    // Detach before the fitting can take a new order, even if the robot is tipped.
                    if(HomeShipOrder.Builder(site,id) is RobotUnit builder) builder.Ship=0;
                    site.Stock+=order.EarthKg;
                    if(order.Return(tray)) site.Ships.Remove(id);
                    break;
                case HomeShipOrder.Request.Collect when order is { Returning:true }:
                    if(tray.Used==tray.Slots.Length) return HomeRefusal.LockerFull;
                    if(order.Return(tray)) site.Ships.Remove(id);
                    break;
                default: return HomeRefusal.Changed;
            }
            return HomeRefusal.None;
        }
    }
}

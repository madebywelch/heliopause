using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Stored in saves and exchanged with the crew. Append only.
    public enum CellPlace : byte { Bay, Dock, Hands, Deck, Ground, Lost, Home }
    public enum CellAction : byte { Take, Fit, SetDown, Recover, Spill }

    [Serializable]
    public sealed class FuelCell
    {
        public const double Capacity=4.8; // kWh
        public const float Kilograms=24;
        // Bay, Dock and Deck name the ship. Hands names the carrier. A bay's slot
        // counts through that ship's vehicles, the trike first. In a home the slot
        // is sixteen times its number plus the socket. The field Home is the ship
        // that brought the cell and gets it back from a depot.
        public int Id, Home, Ship, Slot, Revision;
        public CellPlace Place;
        public double Charge=Capacity;
        // Deck axes aboard. On the ground, metres above sea level and the
        // east, up, north attitude beside the planet-fixed position.
        public Vector3 Position;
        public Quaternion Rotation=Quaternion.identity;
        public int World;
        public double East, North;

        internal FuelCell Copy() => (FuelCell)MemberwiseClone();
        public float Level => (float)(Charge/Capacity);
        // Round towards the ends honestly. Only a full cell reads 100.
        public int Percent => Charge>=Capacity ? 100 : Charge<=0 ? 0 :
            Math.Clamp((int)Math.Round(100*Charge/Capacity),1,99);
        internal bool Mounted => Place is CellPlace.Bay or CellPlace.Dock;

        internal bool Valid
        {
            get
            {
                if(Id<=0 || Home<0 || Revision is <0 or int.MaxValue || !(Charge is >=0 and <=Capacity)) return false;
                bool posed=Position.sqrMagnitude<=1e10f && Quaternion.Dot(Rotation,Rotation) is >.99f and <1.01f;
                return Place switch
                {
                    CellPlace.Bay=>Ship>=0 && (uint)Slot<CellLedger.Bays*CellLedger.Garage,
                    CellPlace.Dock=>Ship>=0 && (uint)Slot<CellLedger.Slots,
                    CellPlace.Hands=>Ship>=0,
                    CellPlace.Deck=>Ship>=0 && posed && Position.sqrMagnitude<50*50,
                    CellPlace.Ground=>posed && (uint)World<OceanWorld.WorldCount &&
                        Math.Abs(East)<=OceanWorld.RadiusOf(World)*Math.PI*.5+.01 && Math.Abs(North)<=OceanWorld.RadiusOf(World)*Math.PI+.01,
                    CellPlace.Lost=>true,
                    CellPlace.Home=>Ship==-1 && Slot is >=HomeShape.Sockets and <=ushort.MaxValue,
                    _=>false
                };
            }
        }
    }

    // Every cell in the session, wherever it is. The solo game and the crew
    // host decide who holds each one. A ship only meters the charge of the
    // cells mounted in its own trike and dock.
    public sealed class CellLedger
    {
        public const int Bays=2, Slots=4, Issued=4, Garage=32;
        // One record carries the whole list. This many still fit in it.
        const int Limit=227;
        // Ids from here belong to the vehicles beyond the trike.
        internal const int Fleet=1<<20;
        readonly List<FuelCell> cells=new(Issued);
        public IReadOnlyList<FuelCell> All => cells;

        // Both ends of a new connection can name the same cells before the
        // first exchange.
        static int Identify(int home,int n) => home*8+n+1;

        // Home can change on departure. The issue number never does.
        internal static int Issuer(int id) => id>=Fleet ? (id-Fleet)/(Garage*Bays) : (id-1)/8;

        // Keep ledger order and live charge references. Only a socket move or
        // replacement of a cell can change which references a yard needs.
        readonly Dictionary<int,List<FuelCell>> sockets=new();
        bool socketsDirty=true;

        internal void Wired(int site,List<FuelCell> into)
        {
            if(socketsDirty)
            {
                foreach(var list in sockets.Values) list.Clear();
                foreach(var cell in cells)
                {
                    if(cell.Place!=CellPlace.Home) continue;
                    int id=HomeSite.SiteOf(cell.Slot);
                    if(!sockets.TryGetValue(id,out var list)) sockets[id]=list=new();
                    list.Add(cell);
                }
                socketsDirty=false;
            }
            if(sockets.TryGetValue(site,out var wired)) into.AddRange(wired);
        }

        internal void Clear()
        {
            cells.Clear();
            sockets.Clear();
            socketsDirty=true;
        }

        // A vehicle comes with a cell in each bay, once. Host and owner name
        // them alike, so it does not matter who sees the vehicle first.
        internal void Equip(int home,int vehicle)
        {
            for(int i=0;i<Bays && (uint)vehicle<Garage;i++)
            {
                int slot=vehicle*Bays+i, id=Fleet+home*Garage*Bays+slot;
                if(Find(id)!=null || At(CellPlace.Bay,home,slot)!=null || cells.Count>=Limit) continue;
                cells.Add(new FuelCell { Id=id, Home=home, Ship=home, Place=CellPlace.Bay, Slot=slot });
            }
        }

        internal void Issue(int home) => Issue(home,Issued);

        // A list past the limit is refused by every guest, so stop short of it.
        void Issue(int home,int count)
        {
            for(int i=0;i<Issued && count>0 && cells.Count<Limit;i++)
            {
                int id=Identify(home,i);
                var place=i<Bays?CellPlace.Bay:CellPlace.Dock;
                if(Find(id)!=null || At(place,home,i%Bays)!=null) continue;
                cells.Add(new FuelCell { Id=id, Home=home, Ship=home, Place=place, Slot=i%Bays });
                count--;
            }
        }

        // The same pilot on a new connection. What left with their ship comes
        // back as it was, and what they lent is theirs again where it is. Only
        // cells that exist nowhere are issued.
        internal void Return(int home,IReadOnlyList<int> brought,IReadOnlyList<FuelCell> left)
        {
            int owned=0;
            foreach(int id in brought)
                if(Find(id) is FuelCell cell) { cell.Home=home; cell.Revision++; if(id<Fleet) owned++; }
            foreach(var kept in left)
            {
                if(Find(kept.Id)!=null || cells.Count>=Limit) continue;
                bool seated=kept.Mounted && At(kept.Place,home,kept.Slot)==null;
                int slot=seated?kept.Slot:FreeSlot(home);
                if(slot<0) continue;
                var cell=kept.Copy();
                cell.Home=home;
                cells.Add(cell);
                Move(cell,seated?kept.Place:CellPlace.Dock,home,slot);
                if(cell.Id<Fleet) owned++;
            }
            Issue(home,Issued-owned);
        }

        public FuelCell Find(int id)
        {
            foreach(var cell in cells) if(cell.Id==id) return cell;
            return null;
        }

        public FuelCell At(CellPlace place,int ship,int slot)
        {
            foreach(var cell in cells) if(cell.Place==place && cell.Ship==ship && cell.Slot==slot) return cell;
            return null;
        }

        public FuelCell Held(int peer) => peer<0?null:At(CellPlace.Hands,peer,0);

        // Everything a ship has in one place, or in the bays of one vehicle.
        static bool Among(FuelCell cell,CellPlace place,int ship,int vehicle) => cell.Place==place && cell.Ship==ship &&
            (place!=CellPlace.Bay || cell.Slot/Bays==vehicle);

        public int Count(CellPlace place,int ship,bool charged=false,int vehicle=0)
        {
            int n=0;
            foreach(var cell in cells) if(Among(cell,place,ship,vehicle) && (!charged || cell.Charge>0)) n++;
            return n;
        }

        public double Stored(CellPlace place,int ship,int vehicle=0)
        {
            double sum=0;
            foreach(var cell in cells) if(Among(cell,place,ship,vehicle)) sum+=cell.Charge;
            return sum;
        }

        // The bus shares a load in proportion to charge, so two cells reach
        // empty together. Returns what they could actually deliver.
        internal double Drain(int ship,double kWh,int vehicle=0)
        {
            double held=Stored(CellPlace.Bay,ship,vehicle);
            if(!(kWh>0 && held>0)) return 0;
            double keep=Math.Max(0,1-kWh/held);
            foreach(var cell in cells) if(Among(cell,CellPlace.Bay,ship,vehicle)) cell.Charge*=keep;
            return Math.Min(kWh,held);
        }

        // Equal shares, with a full cell's share passed to the others.
        internal double Fill(CellPlace place,int ship,double kWh,int vehicle=0)
        {
            double left=kWh;
            for(int pass=0;pass<Slots && left>1e-12;pass++)
            {
                int open=0;
                foreach(var cell in cells) if(Among(cell,place,ship,vehicle) && cell.Charge<FuelCell.Capacity) open++;
                if(open==0) break;
                double share=left/open;
                foreach(var cell in cells)
                {
                    if(!Among(cell,place,ship,vehicle) || cell.Charge>=FuelCell.Capacity) continue;
                    double given=Math.Min(share,FuelCell.Capacity-cell.Charge);
                    // Never leave a rounding error short of full.
                    double next=cell.Charge+given;
                    cell.Charge=next>FuelCell.Capacity-1e-10?FuelCell.Capacity:next;
                    left-=given;
                }
            }
            return kWh-Math.Max(0,left);
        }

        internal void Divide(int ship,double kWh,int vehicle=0)
        {
            int fitted=Count(CellPlace.Bay,ship,vehicle:vehicle);
            foreach(var cell in cells)
                if(Among(cell,CellPlace.Bay,ship,vehicle)) cell.Charge=Math.Clamp(kWh/fitted,0,FuelCell.Capacity);
        }

        // Saves from before the cells had one charge for the whole trike.
        internal void Migrate(int home,double kWh)
        {
            Clear();
            Issue(home);
            Divide(home,double.IsFinite(kWh)?kWh:0);
        }

        void Move(FuelCell cell,CellPlace place,int ship,int slot)
        {
            if(cell.Place==CellPlace.Home || place==CellPlace.Home) socketsDirty=true;
            cell.Place=place;
            cell.Ship=ship;
            cell.Slot=slot;
            cell.Revision++;
        }

        // The one place a cell changes hands, in solo and on the crew host.
        internal CellRefusal Commit(int peer,in CellRequest r)
        {
            if(r.Action switch
            {
                CellAction.Take=>Take(r.Id,r.Revision,peer),
                CellAction.Fit=>Fit(r.Id,r.Revision,peer,r.Place,r.Ship,r.Slot,r.Found,r.FoundRevision),
                CellAction.SetDown=>r.Spot!=null && SetDown(r.Id,r.Revision,peer,r.Spot),
                CellAction.Recover=>Recover(r.Id,r.Revision,peer),
                CellAction.Spill=>r.Spot!=null && Spill(r.Id,r.Revision,r.Spot),
                _=>false
            }) return CellRefusal.None;
            var cell=Find(r.Id);
            return cell==null || cell.Revision!=r.Revision ?
                    cell?.Place==CellPlace.Hands && cell.Ship!=peer ? CellRefusal.Taken : CellRefusal.Moved :
                r.Action switch { CellAction.Fit=>CellRefusal.Changed, CellAction.Take=>CellRefusal.Hands, _=>CellRefusal.Room };
        }

        // A stale revision means somebody else moved this cell first.
        FuelCell Current(int id,int revision)
        {
            var cell=Find(id);
            return cell?.Revision==revision ? cell : null;
        }

        public bool Take(int id,int revision,int peer)
        {
            var cell=Current(id,revision);
            if(cell==null || peer<0 || cell.Place is CellPlace.Hands or CellPlace.Lost || Held(peer)!=null) return false;
            Move(cell,CellPlace.Hands,peer,0);
            return true;
        }

        // Fitting into an occupied mount exchanges the two cells in one step.
        // Found names the cell the pilot saw there, or zero for an empty mount,
        // so nobody pulls out what a crewmate fitted a moment before.
        public bool Fit(int id,int revision,int peer,CellPlace place,int ship,int slot,int found=0,int foundRevision=0)
        {
            var cell=Current(id,revision);
            if(cell?.Place!=CellPlace.Hands || cell.Ship!=peer || !(place==CellPlace.Home ?
                ship==-1 && slot is >=HomeShape.Sockets and <=ushort.MaxValue :
                ship>=0 && place is CellPlace.Bay or CellPlace.Dock && (uint)slot<(place==CellPlace.Bay?Bays*Garage:Slots))) return false;
            var old=At(place,ship,slot);
            if((old?.Id??0)!=found || old!=null && old.Revision!=foundRevision) return false;
            Move(cell,place,ship,slot);
            if(old!=null) Move(old,CellPlace.Hands,peer,0);
            return true;
        }

        public bool SetDown(int id,int revision,int peer,FuelCell spot)
        {
            var cell=Current(id,revision);
            return cell?.Place==CellPlace.Hands && cell.Ship==peer && Lay(cell,spot);
        }

        // Out of an open door, or across the hold to where it stopped. Nobody's
        // hands are in it. One that nobody saw land is lost until a depot finds it.
        internal bool Spill(int id,int revision,FuelCell spot)
        {
            var cell=Current(id,revision);
            if(cell?.Place is not (CellPlace.Deck or CellPlace.Hands)) return false;
            if(spot.Place!=CellPlace.Lost) return Lay(cell,spot);
            Move(cell,CellPlace.Lost,-1,0);
            return true;
        }

        bool Lay(FuelCell cell,FuelCell spot)
        {
            if(spot.Place is not (CellPlace.Deck or CellPlace.Ground)) return false;
            var next=cell.Copy();
            next.Place=spot.Place;
            next.Position=spot.Position;
            next.Rotation=spot.Rotation;
            next.World=spot.World;
            next.East=spot.East;
            next.North=spot.North;
            next.Ship=spot.Place==CellPlace.Deck?spot.Ship:-1;
            next.Slot=0;
            next.Revision++;
            if(!next.Valid) return false;
            if(next.Place==CellPlace.Home) socketsDirty=true;
            cells[cells.IndexOf(cell)]=next;
            return true;
        }

        // A cell on the ground waits as long as a ship is still on that world.
        // The host asks the whole crew. A solo flight has only this one.
        internal void Abandon(Func<FuelCell,bool> anyone)
        {
            foreach(var cell in All)
                if(cell.Place==CellPlace.Ground && !anyone(cell)) Abandon(cell.Id);
        }

        internal bool Abandon(int id)
        {
            var cell=Find(id);
            if(cell?.Place!=CellPlace.Ground) return false;
            Move(cell,CellPlace.Lost,-1,0);
            return true;
        }

        // Freight brings an abandoned cell back exactly as it was left.
        public bool Recover(int id,int revision,int ship)
        {
            var cell=Current(id,revision);
            int slot=FreeSlot(ship);
            if(cell?.Place!=CellPlace.Lost || cell.Home!=ship || slot<0) return false;
            Move(cell,CellPlace.Dock,ship,slot);
            return true;
        }

        // A home that could not be read cannot keep its cells. Freight has them.
        internal void Orphan(Func<int,bool> stands)
        {
            foreach(var cell in cells) if(cell.Place==CellPlace.Home && !stands(cell.Slot)) Move(cell,CellPlace.Lost,-1,0);
        }

        public FuelCell Missing(int home)
        {
            foreach(var cell in cells) if(cell.Place==CellPlace.Lost && cell.Home==home) return cell;
            return null;
        }

        public int FreeSlot(int ship)
        {
            for(int i=0;i<Slots;i++) if(At(CellPlace.Dock,ship,i)==null) return i;
            return -1;
        }

        // A departing pilot takes their ship and what is aboard it. One in a
        // guest's hands stays in the dock they were visiting. A borrowed cell
        // goes through freight recovery, back to the ship that lent it. What
        // stands on the ground or in a home passes to the heir's ship. Returns the cells
        // that left the session, as they were.
        internal List<FuelCell> Depart(int peer,int aboard=-1,int heir=-1,bool keepSockets=false)
        {
            var gone=new List<FuelCell>(Issued);
            for(int i=cells.Count-1;i>=0;i--)
            {
                var cell=cells[i];
                var last=cell.Copy();
                if(cell.Ship==peer)
                {
                    int slot=cell.Place==CellPlace.Hands && aboard>=0 && aboard!=peer ? FreeSlot(aboard) : -1;
                    if(slot>=0) Move(cell,CellPlace.Dock,aboard,slot);
                    else Move(cell,CellPlace.Lost,-1,0);
                }
                if(cell.Home!=peer) continue;
                // The listener and its sockets outlive the last ship.
                if(keepSockets && heir<0 && cell.Place==CellPlace.Home) continue;
                // Whoever has it now keeps it.
                if(cell.Ship>=0 || cell.Place is CellPlace.Ground or CellPlace.Home && heir>=0)
                {
                    cell.Home=cell.Ship>=0?cell.Ship:heir;
                    cell.Revision++;
                    continue;
                }
                if(cell.Place==CellPlace.Home) socketsDirty=true;
                cells.RemoveAt(i);
                gone.Add(last);
            }
            return gone;
        }

        // Accept a metered charge only from the ship that has the cell mounted.
        internal bool Meter(int ship,int id,int revision,double charge)
        {
            var cell=Current(id,revision);
            if(cell==null || !cell.Mounted || cell.Ship!=ship || !(charge is >=0 and <=FuelCell.Capacity)) return false;
            cell.Charge=charge;
            return true;
        }

        internal FuelCell[] Snapshot()
        {
            var copy=new FuelCell[cells.Count];
            for(int i=0;i<copy.Length;i++) copy[i]=cells[i].Copy();
            return copy;
        }

        internal static bool Valid(IReadOnlyList<FuelCell> list)
        {
            if(list==null || list.Count>Limit) return false;
            for(int i=0;i<list.Count;i++)
            {
                var cell=list[i];
                if(cell?.Valid!=true) return false;
                for(int j=0;j<i;j++)
                {
                    var other=list[j];
                    if(other.Id==cell.Id || other.Place==cell.Place && other.Ship==cell.Ship && other.Slot==cell.Slot &&
                        cell.Place is CellPlace.Bay or CellPlace.Dock or CellPlace.Hands or CellPlace.Home) return false;
                }
            }
            return true;
        }

        internal bool Restore(IReadOnlyList<FuelCell> list)
        {
            if(!Valid(list)) return false;
            Clear();
            foreach(var cell in list) cells.Add(cell.Copy());
            return true;
        }

        internal void Retain(IReadOnlyList<FuelCell> list)
        {
            for(int i=cells.Count-1;i>=0;i--)
            {
                bool kept=false;
                foreach(var cell in list) kept|=cell.Id==cells[i].Id;
                if(!kept)
                {
                    if(cells[i].Place==CellPlace.Home) socketsDirty=true;
                    cells.RemoveAt(i);
                }
            }
        }

        // The host's record of one cell replaces the local copy whole.
        internal bool Follow(FuelCell cell,bool keepCharge)
        {
            if(cell?.Valid!=true) return false;
            int i=cells.FindIndex(c=>c.Id==cell.Id);
            if(cell.Place==CellPlace.Home || i>=0 && cells[i].Place==CellPlace.Home) socketsDirty=true;
            if(i<0) { if(cells.Count>=Limit) return false; cells.Add(cell); return true; }
            if(keepCharge && cells[i].Mounted && cell.Place==cells[i].Place && cell.Ship==cells[i].Ship)
                cell.Charge=cells[i].Charge;
            cells[i]=cell;
            return true;
        }
    }
}

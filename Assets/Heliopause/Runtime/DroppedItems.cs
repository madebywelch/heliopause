using System;
using System.Collections.Generic;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // A pile can hold several full stacks, including bottles with different fills.
    // Replace the array on every edit. The autosave thread may still own the old one.
    [Serializable]
    internal struct DroppedPile
    {
        public int Ship,Home;
        public Perch Spot;
        public Vector3 Local;
        public Quaternion Facing;
        public ItemStack[] Stacks;

        // Managed field JSON measured 10,017 bytes for 32 single-stack piles,
        // 80,129 for 256. Budget about 10 KiB locally and 4% of a 2 MiB journey.
        internal const int Nearby=32, Capacity=256;
        internal readonly ItemStack First => Stacks[0];
        internal readonly int Count
        {
            get { int n=0; foreach(var stack in Stacks) n+=stack.Count; return n; }
        }

        internal readonly bool Matches(ItemStack s) => SameItem(First,s);
        internal static bool SameItem(ItemStack a,ItemStack b) => a.Item==b.Item &&
            (a.Item!=Tool.Fitting || a.Fitting==b.Fitting);

        internal static bool Valid(DroppedPile[] piles)
        {
            int left=Capacity;
            foreach(var p in piles)
            {
                if(p.Stacks is not {Length:>0} || (left-=p.Stacks.Length)<0 ||
                    p.Home is <0 or >HomeLedger.Homes || p.Ship!=0 && (p.Home!=0 || ShipType.Find(p.Ship)==null) ||
                    p.Ship==0 && (!p.Spot.Valid || p.Spot.Sunk) ||
                    (p.Home!=0 || p.Ship!=0) && (!(p.Local.sqrMagnitude<1e6f) ||
                    Quaternion.Dot(p.Facing,p.Facing) is not (>.99f and <1.01f))) return false;
                foreach(var s in p.Stacks) if(s.Empty || !s.Valid || !p.Matches(s)) return false;
            }
            return true;
        }

        internal void Append(ItemStack stack)
        {
            // Fill an existing stack before allocating another record.
            var next=new List<ItemStack>(Stacks??Array.Empty<ItemStack>());
            int limit=Items.Of(stack.Item).Limit;
            for(int i=0;i<next.Count && stack.Count>0;i++)
            {
                var s=next[i];
                if(s.Count==limit) continue;
                int n=Math.Min(limit-s.Count,stack.Count);
                double share=n==stack.Count?stack.Charge:stack.Charge*n/stack.Count;
                s.Count+=(byte)n;
                s.Charge+=share;
                next[i]=s;
                stack.Count-=(byte)n;
                stack.Charge-=share;
            }
            if(stack.Count>0) next.Add(stack);
            Stacks=next.ToArray();
        }

        internal int Take(ItemStore pack)
        {
            int before=Count, suitRoom=Outfits.Is(First.Item)?pack.Fits(First.Item)/2:int.MaxValue;
            var left=new List<ItemStack>();
            var from=new ItemStore(1);
            foreach(var s in Stacks)
            {
                from.Slots[0]=s;
                while(!from.Slots[0].Empty)
                {
                    int to=pack.Room(s.Item,Inventory.BeltSize);
                    if(to>=0 && !pack.Takes(to,s.Item)) to=pack.Free(s.Item,Inventory.BeltSize);
                    if(to<0 || suitRoom==0 ||
                        !Items.Move(from,0,from.Revision,pack,to,pack.Revision)) break;
                    if(Outfits.Is(s.Item)) suitRoom--;
                }
                if(!from.Slots[0].Empty) left.Add(from.Slots[0]);
            }
            Stacks=left.ToArray();
            return before-Count;
        }
    }

    public sealed partial class Inventory
    {
        internal bool LiftToGround(Expedition game,int slot,int count,out ItemStack stack,out string reason)
        {
            stack=default;
            reason="Item unavailable";
            if(slot<0 || count<=0 || slot>=SlotCount && (!Open || !CheckStores() || Remote!=null)) return false;
            if(Crated(slot,out var shelf,out int c))
            {
                if(count>shelf.Whole(c) || count>CrateShelf.Stack || StockOf(shelf)!=shelf.Kg)
                {
                    reason="Choose up to 20 full crates";
                    return false;
                }
                var no=game.Home.Ledger.Crates(game.FreightPeer,shelf.Site?.Id??0,count,game.Home,out int moved);
                if(no!=HomeRefusal.None) { reason=HomeLedger.Explain(no); return false; }
                shelf.Release(c);
                stack=ItemStack.Of(Tool.Kit,moved);
                game.Home.Touch();
                return true;
            }
            if(!Find(slot,out var source,out int i) || source.Reserved==i || source.Slots[i].Count<count ||
                source.Slots[i].Empty || source==Beside && LockerSite!=null && Benches.State(LockerSite,Locker).Running) return false;
            if(source==Store && source.Slots[i].Item==Tool.Tripod && game.Cutter.SaveTripod() is { Present:true } drill && drill.Slot==i)
            {
                reason="Fold the tripod first";
                return false;
            }
            var ground=new ItemStore(1);
            if(!Items.Move(source,i,source.Revision,ground,0,0,count)) return false;
            stack=ground.Slots[0];
            if(stack.Item==Tool.Cartridge) transferEnd=0;
            return true;
        }
    }

    public sealed partial class Expedition
    {
        sealed class LoosePile
        {
            internal DroppedPile Data;
            internal int Id,Deck;
            internal Transform Model;
            internal Vector3 Foot;
            internal void Hide()
            {
                if(Model) UnityEngine.Object.Destroy(Model.gameObject);
                Model=null;
            }
        }
        readonly List<LoosePile> piles=new();
        LoosePile aimedPile;
        bool CanUsePiles => Crew is { Connecting:false } && !AtTitle;
        readonly Dictionary<int,LoosePile> sharedPiles=new();
        internal void ShowPile(PileBook.Entry e)
        {
            if(sharedPiles.ContainsKey(e.Id)) return;
            var view=new LoosePile { Id=e.Id,Deck=e.Deck,Data=e.Data };
            sharedPiles.Add(e.Id,view);
            piles.Add(view);
        }
        internal void HidePile(int id)
        {
            if(!sharedPiles.Remove(id,out var view)) return;
            view.Hide();
            piles.Remove(view);
            if(aimedPile==view) aimedPile=null;
        }
        bool Here(LoosePile p) => p.Id==0 || p.Data.Ship==0 || Crew.Me?.Aboard==p.Deck;

        internal DroppedPile[] SavePiles() => Crew?.Active==true?null:piles.ConvertAll(p=>p.Data).ToArray();
        internal void LoadPiles(DroppedPile[] saved)
        {
            foreach(var p in piles) p.Hide();
            piles.Clear();
            Pickups.Clear();
            sharedPiles.Clear();
            aimedPile=null;
            if(saved!=null) foreach(var data in saved) piles.Add(new LoosePile { Data=data });
        }

        bool LocatePile(in DroppedPile p,out Pose at)
        {
            at=new Pose(p.Local,p.Facing);
            if(p.Ship!=0) return p.Ship==Hull.Id;
            if(p.Home!=0 && Home.Of(Home.Ledger.Find(p.Home)) is { } view && view.Root &&
                view.Site.Anchor.World==p.Spot.World)
            {
                at=new Pose(view.Root.TransformPoint(p.Local),view.Root.rotation*p.Facing);
                return true;
            }
            return p.Spot.Locate(this,out at);
        }

        bool FloorForPile(Vector3 point,out DroppedPile pile,out RaycastHit hit)
        {
            pile=default;
            var up=transform.up;
            if(!Physics.Raycast(point+up*.55f,-up,out hit,1.25f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                || Vector3.Dot(hit.normal,up)<.8f || hit.collider is CharacterController) return false;
            var turn=Quaternion.LookRotation(Vector3.ProjectOnPlane(transform.forward,hit.normal),hit.normal);
            var centre=hit.point+hit.normal*.16f;
            if(Physics.Linecast(eyes.transform.position,centre,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                Physics.CheckBox(centre,new Vector3(.19f,.14f,.19f),turn,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
            if(Home.Struck(hit,out var view,out _,out var fitting))
            {
                if(fitting!=0 || hit.collider!=view.Shell) return false;
                pile.Home=view.Site.Id;
                pile.Local=view.Root.InverseTransformPoint(hit.point);
                pile.Facing=Quaternion.Inverse(view.Root.rotation)*turn;
            }
            else if(!GroundBed.Terrain(hit.collider))
            {
                var structure=Model.transform.parent.Find(KestrelWalk.StructureName);
                if(!(structure && hit.transform.IsChildOf(structure) || Model.Rig is ShipRig rig &&
                    (hit.transform.IsChildOf(rig.Root) || rig.Structure && hit.transform.IsChildOf(rig.Structure)))) return false;
                pile.Ship=Hull.Id;
                pile.Local=hit.point;
                pile.Facing=turn;
                return true;
            }
            if(InOrbit || Waters.Depth(hit.point)>.7f) return false;
            pile.Spot=Perch.Capture(this,hit.point,turn);
            pile.Spot.Floored=pile.Home!=0;
            return pile.Spot.Valid && !pile.Spot.Sunk;
        }

        bool TryDrop(int slot,int count,out string reason)
        {
            reason="Wait until you join";
            if(!CanUsePiles) return false;
            reason="No clear floor nearby";
            if(!Inventory.OnFoot(this) || Walk.Floating || Fall.Loose) return false;
            if(slot<0 || slot>=Inventory.Total || count<=0 || Pack.At(slot).Empty) { reason="Item unavailable"; return false; }
            var source=Pack.At(slot);
            int records=0;
            foreach(var p in piles) records+=p.Data.Stacks.Length;
            var ahead=transform.position+transform.forward*.95f;
            foreach(float side in new[]{0f,-.42f,.42f,-.84f,.84f})
            {
                if(!FloorForPile(ahead+transform.right*side,out var place,out var floor) || !LocatePile(place,out var at)) continue;
                LoosePile merge=null;
                int near=0;
                bool blocked=false;
                foreach(var p in piles)
                {
                    if(!Here(p) || !LocatePile(p.Data,out var there)) continue;
                    float d=(at.position-there.position).sqrMagnitude;
                    if(d<100) near++;
                    if(d<.36f && place.Ship==p.Data.Ship && place.Home==p.Data.Home && p.Data.Matches(source) &&
                        !Physics.Linecast(eyes.transform.position,there.position+there.rotation*Vector3.up*.12f,
                            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) merge=p;
                    else if(d<.16f) blocked=true;
                }
                if(merge==null && blocked) continue;
                if(Crew.Active) return Crew.Get<CrewPiles>().Drop(slot,count,place,out reason);
                if(merge==null && near>=DroppedPile.Nearby || records>=DroppedPile.Capacity)
                {
                    reason="Too many items here";
                    return false;
                }
                if(!Pack.LiftToGround(this,slot,count,out var stack,out reason)) return false;
                if(merge==null) piles.Add(merge=new LoosePile { Data=place });
                merge.Data.Append(stack);
                Feet?.boots.Drop(stack.Item,floor);
                Pack.Recount();
                reason=null;
                return true;
            }
            return false;
        }

        void DrawPiles()
        {
            foreach(var p in piles)
            {
                if(!CanUsePiles || !Here(p) || !LocatePile(p.Data,out var at) || (at.position-transform.position).sqrMagnitude>60*60)
                {
                    p.Hide();
                    continue;
                }
                if(!p.Model)
                {
                    var (mesh,finish)=Tools.Real(p.Data.First);
                    if(!mesh) (mesh,finish)=Tools.Real(Inventory.Tool.CabinSuit);
                    var obj=new GameObject("Dropped "+p.Data.First.Item);
                    obj.AddComponent<MeshFilter>().sharedMesh=mesh;
                    obj.AddComponent<MeshRenderer>().sharedMaterials=finish;
                    p.Model=obj.transform;
                    var bounds=mesh.bounds;
                    var size=bounds.size;
                    p.Model.localScale=Vector3.one*Mathf.Min(.36f/Mathf.Max(size.x,size.z),.28f/size.y);
                    p.Foot=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z)*p.Model.localScale.x;
                }
                p.Model.SetPositionAndRotation(at.position-at.rotation*p.Foot,at.rotation);
            }
        }

        static string PileName(ItemStack stack) =>
            stack.Item==Tool.Fitting?HomeShape.Name(stack.Fitting):Crafting.Plain(stack.Item);

        internal static string PickupReceipt(ItemStack stack,int count) =>
            $"{PileName(stack)} ×{count} → Pack";

        bool AimPile(Ray ray)
        {
            aimedPile=null;
            if(!CanUsePiles || piles.Count==0) return false;
            float far=ReachFor(Use.Pile);
            if(Physics.Raycast(ray,out var hit,far,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) far=hit.distance;
            foreach(var p in piles)
            {
                if(!Here(p) || !LocatePile(p.Data,out var at)) continue;
                var back=Quaternion.Inverse(at.rotation);
                var box=new Bounds(Vector3.up*.14f,new Vector3(.4f,.28f,.4f));
                if(!box.IntersectRay(new Ray(back*(ray.origin-at.position),back*ray.direction),out float d) || d>=far) continue;
                far=d;
                aimedPile=p;
            }
            if(aimedPile==null) return false;
            focus=Use.Pile;
            Prompt=$"E   Take {PileName(aimedPile.Data.First)} ×{aimedPile.Data.Count}";
            return true;
        }

        internal const string CrateLeft="Crate still on the ground";
        internal const string CrateRefusal="Pack full. "+CrateLeft;

        internal void PileFull(Tool item) => CrewNotice(item==Tool.Kit?CrateRefusal:"Pack full");

        internal readonly List<(ItemStack item,int count,string label,float until)> Pickups=new(5);

        internal void ShowPickup(ItemStack item,int count)
        {
            float now=Time.unscaledTime;
            for(int i=Pickups.Count-1;i>=0;i--)
            {
                var row=Pickups[i];
                if(row.until<=now) Pickups.RemoveAt(i);
                else if(DroppedPile.SameItem(row.item,item))
                {
                    count+=row.count;
                    Pickups.RemoveAt(i);
                }
            }
            if(Pickups.Count==5) Pickups.RemoveAt(0);
            Pickups.Add((item,count,PickupReceipt(item,count),now+4));
        }

        void TakePile()
        {
            if(aimedPile==null) { CrewNotice("That pile has changed"); return; }
            var first=aimedPile.Data.First;
            // A new attempt retires the old warning even if success goes to the pickup feed.
            if(first.Item==Tool.Kit && Answer==CrateRefusal) remaining=0;
            if(Crew.Active)
            {
                Crew.Get<CrewPiles>().Take(aimedPile.Id,first);
                aimedPile=null;
                return;
            }
            int taken=aimedPile.Data.Take(Pack.Store);
            if(taken==0) { PileFull(first.Item); return; }
            Pack.Recount();
            if(aimedPile.Data.Stacks.Length==0)
            {
                aimedPile.Hide();
                piles.Remove(aimedPile);
            }
            else if(first.Item==Inventory.Tool.Grip) aimedPile.Hide();
            Feet?.boots.PickUp();
            ShowPickup(first,taken);
            aimedPile=null;
        }
    }
}

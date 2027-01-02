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

        // Things on a shelf stand closer together than piles on a floor.
        internal readonly bool Shelved => Ship!=0 && ShelfSpot(ShipType.Find(Ship),Local)>=0;
        static int ShelfSpot(ShipType hull,Vector3 at) =>
            Array.FindIndex(Shelf(hull),s=>(s-at).sqrMagnitude<1e-4f);
        internal static Vector3[] Shelf(ShipType hull) => hull?.Table?.Invoke().shelf ?? Array.Empty<Vector3>();

        // Squared metres within which a new pile joins one of its kind, and within which another is in its way.
        internal static (float join,float clash) Spacing(in DroppedPile a,in DroppedPile b) =>
            a.Shelved || b.Shelved ? (.0001f,.0001f) : (.36f,.16f);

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
            internal bool Distant;
            internal int Pieces => Math.Min(3,Data.Count);
            internal float Lift;
            internal Vector3 Bottom => Data.Local+Vector3.up*Lift;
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
            var view=new LoosePile { Id=e.Id,Deck=e.Deck,Data=e.Data,Lift=e.Lift };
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
            if(ShelfAhead(new Ray(eyes.transform.position,eyes.transform.forward),source,out var spot,out var board))
            {
                reason="No space on the shelf";
                return spot.Ship!=0 && PutPile(slot,count,source,spot,board,out reason);
            }
            var ahead=transform.position+transform.forward*.95f;
            foreach(float side in new[]{0f,-.42f,.42f,-.84f,.84f})
            {
                if(FloorForPile(ahead+transform.right*side,out var place,out var floor) &&
                    PutPile(slot,count,source,place,floor,out reason)) return true;
                if(reason!=Crowded) return false;
            }
            return false;
        }

        const string Crowded="No clear floor nearby";

        // Crowded when something else stands there, so that the caller may try beside it.
        bool PutPile(int slot,int count,ItemStack source,DroppedPile place,RaycastHit floor,out string reason)
        {
            reason=Crowded;
            if(!LocatePile(place,out var at)) return false;
            LoosePile merge=null;
            int near=0,records=0;
            bool blocked=false;
            foreach(var p in piles)
            {
                records+=p.Data.Stacks.Length;
                if(!Here(p) || !LocatePile(p.Data,out var there)) continue;
                float d=(at.position-there.position).sqrMagnitude;
                if(d<100) near++;
                var (join,clash)=DroppedPile.Spacing(place,p.Data);
                if(d<join && place.Ship==p.Data.Ship && place.Home==p.Data.Home && p.Data.Matches(source) &&
                    !Physics.Linecast(eyes.transform.position,there.position+there.rotation*Vector3.up*.12f,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) merge=p;
                else if(d<clash) blocked=true;
            }
            if(merge==null && blocked) return false;
            if(Crew.Active) return Crew.Get<CrewPiles>().Drop(slot,count,place,out reason);
            if(merge==null && near>=DroppedPile.Nearby || records>=DroppedPile.Capacity)
            {
                reason="Too many items here";
                return false;
            }
            if(!Pack.LiftToGround(this,slot,count,out var stack,out reason)) return false;
            if(merge==null) piles.Add(merge=new LoosePile { Data=place });
            int before=merge.Model?merge.Pieces:0;
            merge.Data.Append(stack);
            if(merge.Model && before!=merge.Pieces) merge.Hide();
            Feet?.boots.Drop(stack.Item,floor);
            Pack.Recount();
            reason=null;
            return true;
        }

        const string ShelfCollider="Alcove";

        // True when the aim is on the open shelf by the bunk. The place is the nearest one that is free or already
        // holds the same thing, and has no ship when every one is taken.
        bool ShelfAhead(Ray ray,ItemStack source,out DroppedPile place,out RaycastHit hit)
        {
            place=default;
            if(!Physics.Raycast(ray,out hit,ReachFor(Use.Shelf),Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                hit.collider.name!=ShelfCollider || AirRoom!=ShipAir.Room.Cargo) return false;
            float best=float.PositiveInfinity;
            foreach(var spot in DroppedPile.Shelf(Hull))
            {
                float d=(spot+Vector3.up*.12f-hit.point).sqrMagnitude;
                if(d>=best || piles.Exists(p=>Here(p) && p.Data.Ship==Hull.Id && !p.Data.Matches(source) &&
                    (p.Data.Local-spot).sqrMagnitude<1e-4f)) continue;
                best=d;
                // They face the room.
                place=new DroppedPile { Ship=Hull.Id,Local=spot,Facing=Quaternion.LookRotation(Vector3.back) };
            }
            return true;
        }

        bool AimShelf(Ray ray)
        {
            if(!CanUsePiles || Outside || Build.Active || !Pack.CanDropHeld) return false;
            var held=Pack.InHand;
            if(held.Empty || !ShelfAhead(ray,held,out var place,out _) || place.Ship==0) return false;
            focus=Use.Shelf;
            Prompt=$"E   Put down {PileName(held)}";
            return true;
        }

        // Use the same parts as the inventory portraits. The solar panel and
        // turbine fold down to the moving face rather than the bare support.
        (Mesh mesh,Material[] finish) PileGoods(ItemStack stack)
        {
            if(stack.Item!=Tool.Fitting) return Tools.Real(stack);
            HomeParts.Load();
            var part=stack.Fitting switch
            {
                HomeKind.Solar=>HomeParts.Part.SolarFace,
                HomeKind.Turbine=>HomeParts.Part.Rotor,
                _=>HomeParts.Of(stack.Fitting)
            };
            if(part is HomeParts.Part.Furnace or HomeParts.Part.Printer) return HomeParts.Drawing(part);
            return (HomeParts.Of(part,1),new[]{HomeParts.Solid});
        }

        void ShowPile(LoosePile pile,bool distant)
        {
            var stack=pile.Data.First;
            var (mesh,finish)=PileGoods(stack);
            var root=new GameObject("Dropped "+(stack.Item==Tool.Fitting?stack.Fitting.ToString():stack.Item.ToString())).transform;
            pile.Model=root;
            pile.Distant=distant;

            // Lay tools on their side and wall fittings on their backs. Quarter
            // turns keep the mesh bounds exact even for an off-centre grip.
            var turn=stack.Item switch
            {
                Tool.Grip or Tool.Builder or Tool.Monocular or Tool.Detector or Tool.Mover or Tool.Foam or Tool.Tripod
                    =>Quaternion.Euler(0,0,90),
                Tool.HullPlate=>Quaternion.Euler(90,0,0),
                Tool.Fitting when stack.Fitting is HomeKind.Panel or HomeKind.Thermometer or HomeKind.Heater
                    or HomeKind.Cooler or HomeKind.AirUnit or HomeKind.Solar or HomeKind.Turbine
                    =>Quaternion.Euler(-90,0,0),
                Tool.Fitting=>Quaternion.Euler(0,180,0),
                _=>Quaternion.identity
            };
            var bounds=mesh.bounds;
            var size=turn*bounds.size;
            size=new Vector3(Mathf.Abs(size.x),Mathf.Abs(size.y),Mathf.Abs(size.z));
            int count=pile.Pieces;
            bool shelf=pile.Data.Shelved;
            if(shelf && count==1 ? size.z>size.x : count>1 && size.x>size.z)
            {
                turn=Quaternion.Euler(0,90,0)*turn;
                size=new Vector3(size.z,size.y,size.x);
            }
            // Keep every copy within the same floor clearance and pickup box.
            int rows=count==3?2:1;
            float width=shelf?.26f:.36f,depth=shelf?.17f:.36f;
            float scale=Mathf.Min((shelf?.22f:.28f)/size.y,
                Mathf.Min((count==1?width:(width-.01f)*.5f)/size.x,(rows==1?depth:(depth-.01f)*.5f)/size.z));
            size*=scale;
            if(distant)
            {
                // One twelve-triangle silhouette, no shadow pass or colliders.
                var shape=new GameObject("Distant");
                shape.transform.SetParent(root,false);
                shape.transform.localPosition=Vector3.up*(size.y*.5f);
                shape.transform.localScale=new Vector3(count==1?size.x:2*size.x+.01f,size.y,rows==1?size.z:2*size.z+.01f);
                shape.AddComponent<MeshFilter>().sharedMesh=Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                var renderer=shape.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=finish[0];
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                return;
            }
            for(int i=0;i<count;i++)
            {
                var piece=new GameObject("Piece");
                piece.transform.SetParent(root,false);
                float x=count==1 || i==2?0:(i-.5f)*(size.x+.01f);
                float z=rows==1?0:(i==2?.5f:-.5f)*(size.z+.01f);
                piece.transform.localRotation=turn;
                piece.transform.localScale=Vector3.one*scale;
                piece.transform.localPosition=new Vector3(x,size.y*.5f,z)-turn*bounds.center*scale;
                piece.AddComponent<MeshFilter>().sharedMesh=mesh;
                piece.AddComponent<MeshRenderer>().sharedMaterials=finish;
            }
        }

        // Press grass only while the weight is there. The shader skips the
        // entire loop outside the patch containing nearby outdoor piles.
        readonly Vector4[] pileFeet=new Vector4[DroppedPile.Nearby];
        bool pressedGrass;

        internal void ShiftPile(int id,Vector3 deck,float lift)
        {
            if(!sharedPiles.TryGetValue(id,out var p)) return;
            p.Data.Local=deck;
            p.Lift=lift;
        }

        // Local stays on solid deck, even during a save in mid-flight. Keep the
        // whole column clear so a dying leak always leaves a path back down.
        void DriftPiles(float dt)
        {
            if(dt<=0 || !CanUsePiles || ObservedHull!=ShipType.Swift || Crew.Active && !Crew.IsHost) return;
            foreach(var p in piles)
            {
                if(p.Data.Ship!=ShipType.Swift.Id || !Here(p)) continue;
                var flow=LeakPull(p.Bottom+Vector3.up*.14f);
                if(flow.sqrMagnitude<.0004f && p.Lift==0) continue;
                var before=p.Bottom;
                float step=Mathf.Min(dt,.05f);
                var travel=flow*(step*6);
                // Split the sweep so an item can slide along the side of a seat.
                SlidePile(p,Vector3.right*travel.x);
                SlidePile(p,Vector3.forward*travel.z);
                float lift=Mathf.Clamp(p.Lift+travel.y-step*.55f,0,1.8f);
                if(lift<=p.Lift || ClearPile(p,p.Data.Local,lift)) p.Lift=lift;
                if(p.Id!=0 && !before.Equals(p.Bottom))
                    Crew.Get<CrewPiles>().Shift(p.Id,p.Data.Local,p.Lift);
            }
        }

        void SlidePile(LoosePile p,Vector3 delta)
        {
            if(delta.sqrMagnitude<1e-10f) return;
            var next=p.Data.Local+delta;
            if(!Physics.Raycast(next+Vector3.up*.06f,Vector3.down,out var floor,.12f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || floor.normal.y<.95f ||
                floor.collider is CharacterController) return;
            if(ClearPile(p,floor.point,p.Lift)) p.Data.Local=floor.point;
        }

        bool ClearPile(LoosePile p,Vector3 deck,float lift)
        {
            foreach(var other in piles)
                if(other!=p && other.Data.Ship==p.Data.Ship && other.Deck==p.Deck &&
                    (other.Data.Local-deck).sqrMagnitude<.16f) return false;
            var half=new Vector3(.19f,.14f+lift*.5f,.19f);
            var centre=Vector3.up*(half.y+.02f);
            var delta=deck-p.Data.Local;
            if(delta.sqrMagnitude>1e-10f && Physics.BoxCast(p.Data.Local+centre,half,delta.normalized,
                p.Data.Facing,delta.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
            return !Physics.CheckBox(deck+centre,half,p.Data.Facing,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }

        void DrawPiles()
        {
            int feet=0;
            var patch=new Bounds();
            if(piles.Count>0) DriftPiles(Time.deltaTime);
            foreach(var p in piles)
            {
                if(!CanUsePiles || !Here(p) || !LocatePile(p.Data,out var at) || (at.position-transform.position).sqrMagnitude>60*60)
                {
                    p.Hide();
                    continue;
                }
                float distance=(at.position-eyes.transform.position).sqrMagnitude;
                bool distant=distance>=100 || p.Model && p.Distant && distance>81;
                if(!distant && p.Data.Home==0 && p.Data.Ship==0 && feet<pileFeet.Length)
                {
                    if(feet==0) patch.center=at.position;
                    else patch.Encapsulate(at.position);
                    pileFeet[feet++]=at.position;
                }
                if(p.Model && p.Distant!=distant) p.Hide();
                if(!p.Model) ShowPile(p,distant);
                p.Model.SetPositionAndRotation(at.position+Vector3.up*p.Lift,at.rotation);
            }
            if(feet>0)
            {
                Shader.SetGlobalVectorArray("_PileFeet",pileFeet);
                Shader.SetGlobalVector("_PileSpan",patch.extents+Vector3.one*.62f);
            }
            if(feet>0 || pressedGrass)
                Shader.SetGlobalVector("_PilePatch",new Vector4(patch.center.x,patch.center.y,patch.center.z,feet));
            pressedGrass=feet>0;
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
                var box=p.Data.Shelved ? new Bounds(Vector3.up*.12f,new Vector3(.28f,.24f,.2f)) : new Bounds(Vector3.up*.14f,new Vector3(.4f,.28f,.4f));
                if(!box.IntersectRay(new Ray(back*(ray.origin-at.position-Vector3.up*p.Lift),back*ray.direction),out float d) || d>=far) continue;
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
            int pieces=aimedPile.Pieces;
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
            else if(first.Item==Inventory.Tool.Grip || pieces!=aimedPile.Pieces) aimedPile.Hide();
            Feet?.boots.PickUp();
            ShowPickup(first,taken);
            aimedPile=null;
        }
    }
}

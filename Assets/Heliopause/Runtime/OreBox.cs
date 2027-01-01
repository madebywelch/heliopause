using System;
using System.Collections.Generic;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public sealed partial class HeldTools
    {
        bool lampOnBox;

        // Hang the lit belt lamp on the left rail while the box takes both hands.
        // The lamp and case share the glove mount, so both follow its sway and retraction.
        void BoxLamp(Shipment job,float dt)
        {
            int slot=job?.Kind==FreightKind.Ore ? game.Pack.LampSlot : -1;
            bool hang=slot>=0 && game.Pack.Store.Slots[slot].LampOn;
            if(hang!=lampOnBox)
            {
                lampOnBox=hang;
                var lamp=items[(int)Tool.Lamp];
                if(hang)
                {
                    var turn=Quaternion.Euler(25,16,0);
                    var grip=new Vector3(-.26f,.11f,.04f)-turn*new Vector3(0,.118f,0);
                    lamp.SetLocalPositionAndRotation(cargo.localPosition+cargo.localRotation*grip,cargo.localRotation*turn);
                    SetLamp(beam,true);
                }
                else lamp.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                lamp.gameObject.SetActive(hang || Current==Tool.Lamp);
            }
            if(!hang) return;
            Dim(dt);
            // The beam points down even when the pilot looks at the horizon.
            beam.intensity=Mathf.Min(beam.intensity,32);
        }
    }

    // An open box for ore, from the printer of the ship. It is a case like any
    // other to hands, straps, crane and hold, only that nobody ordered it: it goes
    // nowhere, earns nothing and weighs what lies in it.
    public sealed partial class Shipment
    {
        // With its own five kilograms a full one weighs 200.
        internal const int Most=65;
        const int Kinds=8;
        // Lumps by ore, up to twenty to an entry, as in a pack.
        [SerializeField] internal ItemStack[] Lumps;
        internal bool Own => Kind==FreightKind.Ore || Bridge || Relay;

        internal static Shipment EmptyBox() => new() { Id=Guid.NewGuid().ToString("N"), Name=OreBox, Kind=FreightKind.Ore,
            Origin=-1, Destination=-1, Stage=FreightStage.Secured, LoadedOnce=true, Condition=0 };

        internal int Filled
        {
            get
            {
                int n=0;
                if(Lumps!=null) foreach(var s in Lumps) n+=s.Count;
                return n;
            }
        }
        // What most of it is, for the picture of the heap.
        internal Matter Mostly
        {
            get
            {
                if(Lumps==null) return Matter.Air;
                Tool best=Tool.None;
                int top=0;
                foreach(var s in Lumps)
                {
                    int n=0;
                    foreach(var o in Lumps) if(o.Item==s.Item) n+=o.Count;
                    if(n>top) (top,best)=(n,s.Item);
                }
                return Stuff.Ore(best);
            }
        }

        // For a box, how full it is stands where a case has its condition.
        internal bool Packed
        {
            get
            {
                if(Origin!=-1 || Destination!=-1 || Fee!=0 || Cost!=0 || !LoadedOnce || Stage==FreightStage.Pickup || Lumps?.Length>Kinds) return false;
                if(Relay) return Lumps is not { Length:>0 };
                if(Bridge) return Stage==FreightStage.Strapped && Bed==VehicleBed.Receivers &&
                    Grams is >=12000 and <=40000 && Lumps is not { Length:>0 } && !Lashed;
                if(Lumps!=null) foreach(var s in Lumps) if(s.Empty || !s.Valid || !Stuff.IsOre(s.Item)) return false;
                return Filled<=Most && Mathf.Abs(Condition-Filled/(float)Most)<.001f;
            }
        }

        // The array is made anew, because a crewmate's copy may still hold the old one.
        [NonSerialized] internal bool TippingPending;
        internal int Take(in ItemStack from)
        {
            if(TippingPending || Kind!=FreightKind.Ore || !Stuff.IsOre(from.Item) || from.Count==0) return 0;
            int left=Math.Min(from.Count,Most-Filled), all=left;
            double each=from.Charge/from.Count;
            var next=new List<ItemStack>(Lumps??Array.Empty<ItemStack>());
            for(int i=0;i<=next.Count && left>0;i++)
            {
                if(i==next.Count) { if(i==Kinds) break; next.Add(new ItemStack { Item=from.Item }); }
                var s=next[i];
                int n=s.Item==from.Item?Math.Min(left,Stuff.Lumps-s.Count):0;
                if(n<=0) continue;
                s.Count+=(byte)n;
                s.Charge+=each*n;
                left-=n;
                next[i]=s;
            }
            if(left==all) return 0;
            next.RemoveAll(s=>s.Count==0);
            Hold(next);
            return all-left;
        }

        internal void Hold(List<ItemStack> now)
        {
            Lumps=now.ToArray();
            Condition=Filled/(float)Most;
            Revision++;
        }
    }

    public sealed partial class CourierManifest
    {
        // Fresh from the printer, into the hands of whoever takes it.
        internal bool Box(int peer,bool satellite=false)
        {
            if(Count>=Capacity || CarriedBy(peer)!=null) return false;
            var box=Shipment.EmptyBox();
            if(satellite) (box.Kind,box.Name,box.Condition)=(FreightKind.Satellite,"Satellite",1);
            (box.Stage,box.Carrier)=(FreightStage.Carried,peer);
            while(slots[box.Slot]!=null) box.Slot++;
            slots[box.Slot]=box;
            Count++;
            return true;
        }
    }

    // The way of the lumps: off the face, through the air and into a box or the pack,
    // one a second. The counting is done where a lump lands.
    internal sealed class OreFlight : IDisposable
    {
        const float Beat=1f, Span=.62f, Reach=10;
        // What a stroke may leave waiting. More than that is spoil, so a wider brush brings no more.
        const int Waiting=5;
        struct Lump
        {
            internal Vector3 From;
            internal ItemStack What;
            internal string Box;
            internal Vector3? Fixed;
            internal float Age, Span, Spin;
            internal bool Caught, Tipped;
        }
        readonly Expedition game;
        readonly Queue<(ItemStack,bool)> coming=new();
        readonly List<Lump> flying=new();
        float beat, crowded;
        const float Lift=.32f, Return=.34f;
        Shipment tipping;
        Transform caseInHand;
        float elapsed, lower;
        AudioSource voice;
        AudioClip[] knocks;

        internal OreFlight(Expedition game) => this.game=game;
        internal bool Busy => coming.Count>0 || flying.Count>0;
        // More has broken off than can fly. On a new journey the tool waits for it instead of digging on for spoil.
        internal bool RoomForBlock => coming.Count<=Waiting-2;
        internal bool Behind => game.Poor && coming.Count>=2;
        internal Action<Tool> Landed;

        internal bool Offer(in ItemStack lump,bool caught=false)
        {
            if(coming.Count>=Waiting) return false;
            coming.Enqueue((lump,caught));
            return true;
        }

        // The nearest box of ours with room, on the ground or strapped to a vehicle that stands here.
        Shipment Near(Vector3 at,Func<Shipment,bool> fit,float reach=Reach)
        {
            if(game.Crew?.Visiting==true) return null;
            Shipment best=null;
            float near=reach*reach;
            for(int i=0;i<game.Manifest.Capacity;i++)
            {
                var job=game.Manifest[i];
                if(job is not { Kind:FreightKind.Ore } || !fit(job) || !Place(job,out var pose)) continue;
                float d=(pose.position-at).sqrMagnitude;
                if(d<near) (near,best)=(d,job);
            }
            return best;
        }
        internal Shipment Loaded(Vector3 at,float reach) => Near(at,job=>job.Filled>0,reach);

        bool Place(Shipment job,out Pose pose)
        {
            pose=default;
            if(job.Stage==FreightStage.Ground) return job.Spot.Locate(game,out pose);
            if(job.Stage!=FreightStage.Strapped || job.Afield || game.Mount(job.Bed) is not { } mount) return false;
            pose=new Pose(mount.position,mount.rotation);
            return true;
        }

        void NoRoom()
        {
            if(Time.time<crowded) return;
            crowded=Time.time+6;
            game.CrewNotice("No room for ore. Free a slot in your pack and dig again.");
        }

        internal void Tick(float dt)
        {
            if(!(dt>0)) return;
            if(tipping!=null)
            {
                elapsed+=dt;
                if(elapsed>=lower+Return || game.Freight?.CarriedBy(game.FreightPeer)!=tipping)
                {
                    tipping=null;
                    caseInHand=null;
                }
            }
            beat=Mathf.Max(0,beat-dt);
            if(coming.Count>0 && beat<=0)
            {
                beat+=Beat;
                var (what,caught)=coming.Dequeue();
                var from=game.Cutter.Contact;
                var box=Near(from,job=>job.Filled+Bound(job.Id)<Shipment.Most);
                if(box==null && game.Pack.Store.Fits(what.Item)-Bound(null)<=0)
                {
                    coming.Clear();
                    NoRoom();
                }
                else Throw(from,what,box?.Id,null,Span,caught);
            }
            for(int i=flying.Count-1;i>=0;i--)
            {
                var f=flying[i];
                // Sample the moving rim once, as each piece breaks free.
                if(f.Age<0 && f.Age+dt>=0 && caseInHand && caseInHand.gameObject.activeInHierarchy)
                    f.From=caseInHand.TransformPoint(new Vector3(-.22f,.10f,.065f*f.Spin));
                f.Age+=dt;
                flying[i]=f;
                if(f.Age<f.Span) continue;
                flying.RemoveAt(i);
                Land(f);
            }
            Draw();
        }
        int Bound(string box)
        {
            int n=0;
            foreach(var f in flying) if(f.Box==box && f.Fixed==null) n++;
            return n;
        }

        void Throw(Vector3 from,in ItemStack what,string box,Vector3? to,float span,bool caught=false) =>
            flying.Add(new Lump { Caught=caught, From=from, What=what, Box=box, Fixed=to, Span=span, Spin=UnityEngine.Random.Range(-1f,1f) });

        // Carry supplies the same handle pose for the glove and the box, before wall clearance.
        internal void Tip(Shipment job,Transform cargo,ref Vector3 grip,ref Quaternion attitude)
        {
            if(job!=tipping) return;
            caseInHand=cargo;
            float t=Mathf.SmoothStep(0,1,Mathf.Min(elapsed/Lift,(lower+Return-elapsed)/Return));
            grip=Vector3.Lerp(grip,new Vector3(.31f,.20f,.66f),t);
            attitude=Quaternion.Slerp(attitude,Quaternion.Euler(0,32,82),t);
        }

        // The store already accepted these lumps. Only a carried box rolls in the hand.
        internal void Pour(Vector3 from,Vector3 to,Shipment box,int accepted)
        {
            var what=new ItemStack { Item=Stuff.Item(box.Mostly), Count=1 };
            int count=Mathf.Min(accepted,12);
            bool held=box.Stage==FreightStage.Carried;
            if(held)
            {
                tipping=box;
                caseInHand=null;
                elapsed=0;
                lower=Lift+.06f*count;
            }
            for(int i=0;i<count;i++)
            {
                var end=to+UnityEngine.Random.insideUnitSphere*.026f;
                if(!held) { Throw(from,what,null,end,.3f+.09f*i); continue; }
                flying.Add(new Lump { From=from, What=what, Fixed=end, Age=-Lift-.06f*i,
                    Span=.31f, Spin=UnityEngine.Random.Range(-1f,1f), Tipped=true });
            }
        }

        Shipment Find(string id)
        {
            for(int i=0;id!=null && i<game.Manifest.Capacity;i++) if(game.Manifest[i]?.Id==id) return game.Manifest[i];
            return null;
        }

        void Land(in Lump f)
        {
            if(f.Fixed!=null) { Knock(f.Fixed.Value); return; }
            if(!Credit(f.What,Find(f.Box),out bool stored)) return;
            if(stored) Knock(End(f));
            else if(game.sounds) game.sounds.OreLanded();
        }

        // Credit only a successful landing, including a fallback from a moved box.
        bool Credit(in ItemStack what,Shipment box,out bool stored)
        {
            stored=box!=null && box.Take(what)>0;
            if(!stored && !game.Pack.Store.Add(what,Inventory.BeltSize)) { NoRoom(); return false; }
            game.Collected(what.Item,stored?box.Id:null,stored && box.Filled>=Shipment.Most);
            Landed?.Invoke(what.Item);
            return true;
        }

        // The flight is about to end. The ground is already gone, so what it gave lands now.
        // Poured lumps are only for show, the store has them. Each lump leaves the air before
        // it counts, so a second call finds nothing.
        internal void Settle()
        {
            var landing=flying.ToArray();
            var waiting=coming.ToArray();
            Forget();
            foreach(var f in landing) if(f.Fixed==null) Credit(f.What,Find(f.Box),out _);
            foreach(var (what,_) in waiting) Credit(what,Near(game.Cutter.Contact,job=>job.Filled<Shipment.Most),out _);
        }

        Vector3 End(in Lump f)
        {
            if(f.Fixed is { } there) return there;
            if(Find(f.Box) is { } box && Place(box,out var pose)) return pose.position+pose.rotation*Vector3.up*.12f;
            // Past the hip and into the pack on the back.
            var eye=game.eyes.transform;
            return eye.position-game.transform.up*.55f+eye.right*.30f;
        }

        void Draw()
        {
            foreach(var f in flying)
            {
                // The claw already showed this trip. Keep the timed credit and box throws.
                if(f.Age<0 || (f.Caught && f.Box==null)) continue;
                var (mesh,finish)=game.Tools.Real(f.What);
                if(!mesh) continue;
                float t=f.Age/f.Span;
                var up=game.transform.up;
                var end=End(f);
                var arc=f.Tipped ? Mathf.Clamp(Vector3.Dot(f.From-end,up),0,.45f)*t*(1-t) :
                    4*t*(1-t)*(.25f+.12f*(end-f.From).magnitude);
                var at=Vector3.Lerp(f.From,end,t)+up*arc;
                var pose=Matrix4x4.TRS(at,Quaternion.Euler(360*f.Spin*t+90*f.Spin,500*t*f.Spin,200*t),Vector3.one*((f.Tipped ? .38f : .7f)+.15f*f.Spin));
                for(int i=0;i<finish.Length;i++) Graphics.RenderMesh(new RenderParams(finish[i]) { shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.On, receiveShadows=true },mesh,i,pose);
            }
        }

        // Stone on stone in a metal box.
        void Knock(Vector3 at)
        {
            if(knocks==null)
            {
                voice=new GameObject("Ore").AddComponent<AudioSource>();
                voice.transform.SetParent(game.weather.transform,false);
                voice.playOnAwake=false;
                voice.minDistance=2;
                voice.maxDistance=30;
                knocks=new AudioClip[4];
                const int rate=24000;
                for(int k=0;k<knocks.Length;k++)
                {
                    float tone=170+55*k;
                    var data=new float[rate/5];
                    var random=new System.Random(k+5);
                    float low=0;
                    for(int n=0;n<data.Length;n++)
                    {
                        float s=n/(float)rate;
                        low+=.22f*((float)random.NextDouble()*2-1-low);
                        data[n]=Mathf.Min(1,n/20f)*(.42f*Mathf.Exp(-s*42)*Mathf.Sin(2*Mathf.PI*tone*s)+.16f*Mathf.Exp(-s*70)*Mathf.Sin(2*Mathf.PI*tone*2.7f*s)+.9f*Mathf.Exp(-s*55)*low);
                    }
                    knocks[k]=AudioClip.Create("Ore lump "+k,data.Length,1,rate,false);
                    knocks[k].SetData(data,0);
                }
            }
            voice.transform.position=at;
            voice.spatialBlend=1;
            voice.pitch=UnityEngine.Random.Range(.9f,1.1f);
            voice.Strike(knocks[UnityEngine.Random.Range(0,knocks.Length)],.4f*game.Settings.cues);
        }

        internal void Forget() { coming.Clear(); flying.Clear(); tipping=null; caseInHand=null; beat=0; }
        public void Dispose()
        {
            Forget();
            if(voice) UnityEngine.Object.Destroy(voice.gameObject);
            if(knocks!=null) foreach(var clip in knocks) if(clip) UnityEngine.Object.Destroy(clip);
        }
    }

    public sealed partial class Expedition
    {
        // A box that the sight line ends on, for the ore in the pack.
        Shipment boxAimed;
        const float Tipping=2.6f;

        // In the middle of a line, after what the hands do with it.
        static string Called(Shipment job) => job.Relay ? "the satellite   20 kg" : job.Filled==0 ? "the empty ore box" : $"the ore box   {job.Kilograms:0} kg";
        static string Tag(Shipment job) => Called(job);

        bool PackHasOre
        {
            get
            {
                foreach(var s in Pack.Store.Slots) if(Stuff.IsOre(s.Item)) return true;
                return false;
            }
        }

        // Keep pickup on tap, offer the ore in the pack on hold.
        void OfferOre(Shipment job)
        {
            if(job.Kind!=FreightKind.Ore || Crew?.Visiting==true || job.Filled>=Shipment.Most || !PackHasOre) return;
            boxAimed=job;
            OfferAction(Alternative.Fill,"Pick up box",job);
        }

        void HandleBox()
        {
            if(focus==Use.Freight && boxAimed!=null)
            {
                int n=0;
                for(int i=0;i<Pack.Store.Slots.Length;i++)
                {
                    var s=Pack.Store.Slots[i];
                    if(Stuff.IsOre(s.Item) && boxAimed.Take(s) is >0 and int went) { Pack.Store.Draw(i,went); n+=went; }
                }
                if(n>0) { if(sounds) sounds.Cargo(true); Notify($"{n*Stuff.LumpKg:0} kg into the box",2); }
                return;
            }
            if(focus==Use.Home && TipBox(out var box) && homeView.Site.Lockers.TryGetValue(homeFitting,out var store))
            {
                if(Crew is { Active:true, IsHost:false })
                {
                    if(box.Stage!=FreightStage.Carried) Notify("Pick up the ore box to tip it.");
                    else Crew.Get<CrewHomes>().Tip(homeView.Site,homeFitting,box);
                    return;
                }
                int n=Unload(Home.Ledger,store,box,out var rest);
                if(n==0) { Notify("The furnace tray is full."); return; }
                // Centre of the input tray in MakerFurnace, just above its floor.
                var fitting=homeView.Site.Fittings[homeFitting];
                var tray=homeView.Root.TransformPoint(fitting.Position+fitting.Rotation*new Vector3(-.285f,.84f,.405f));
                Goods.Flight.Pour(BoxPlace(box),tray,box,n);
                FinishTip(box,n,rest,homeView.Site.Id,homeFitting);
            }
        }

        // Keep the result at the point of use while the empty box still occupies both hands.
        (byte site,ushort fitting,string box,string text,float until) lastTip;

        string FurnaceHands(HomeSite site,ushort fitting) =>
            Time.unscaledTime<lastTip.until && lastTip.site==site.Id && lastTip.fitting==fitting &&
            Manifest.CarriedBy(FreightPeer)?.Id==lastTip.box ? lastTip.text : "Hands full";

        internal void FinishTip(Shipment box,int n,List<ItemStack> rest,byte site,ushort fitting)
        {
            box.Hold(rest);
            Home.Touch();
            if(sounds) sounds.Cargo(false);
            string result=$"{n*Stuff.LumpKg:0} kg into the furnace"+(rest.Count>0?". Tray full":"");
            lastTip=(site,fitting,box.Id,result,Time.unscaledTime+3);
            Notify(result);
        }

        // Count only what crossed into the input tray, before a hot furnace can consume it.
        internal static int Unload(HomeLedger ledger,ItemStore store,Shipment box,out List<ItemStack> rest)
        {
            rest=new List<ItemStack>();
            int n=0;
            foreach(var stack in box.Lumps)
            {
                var s=stack;
                for(int pass=0;pass<2;pass++)
                    for(int i=0;i<Furnace.Half && s.Count>0;i++)
                    {
                        ref var slot=ref store.Slots[i];
                        if(pass==0 ? slot.Item!=s.Item : !slot.Empty) continue;
                        int fits=Math.Min(s.Count,Stuff.Lumps-slot.Count);
                        if(fits<=0) continue;
                        double share=s.Charge*fits/s.Count;
                        slot.Item=s.Item;
                        slot.Count+=(byte)fits;
                        slot.Charge+=share;
                        s.Count-=(byte)fits;
                        s.Charge=Math.Max(0,s.Charge-share);
                        n+=fits;
                        if(s.Item==Stuff.Item(Matter.Copper)) ledger.Workshop|=QuestBits.Copper;
                    }
                if(s.Count>0) rest.Add(s);
            }
            if(n>0) store.Revision++;
            return n;
        }

        // The box in hand, or one that stands beside the furnace that is looked at.
        bool TipBox(out Shipment box)
        {
            box=null;
            if(homeView==null || homeFitting==0 || Crew?.Visiting==true || !homeView.Site.Fittings.TryGetValue(homeFitting,out var thing) || thing.Kind!=HomeKind.Furnace) return false;
            box=Manifest.CarriedBy(FreightPeer) is { Own:true, Filled:>0 } held ? held : Goods.Flight.Loaded(homeView.Root.TransformPoint(thing.Position),Tipping);
            return box!=null;
        }
        Vector3 BoxPlace(Shipment box) => box.Stage==FreightStage.Ground && box.Spot.Locate(this,out var at) ? at.position :
            box.Stage==FreightStage.Strapped && Mount(box.Bed) is { } mount ? mount.position : eyes.transform.position+eyes.transform.forward*.6f-transform.up*.3f;
    }
}

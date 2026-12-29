using UnityEngine;

namespace Heliopause
{
    // Anchor to a terrain pin, independently of the ship and observer.
    // Multiple consignments share the doors of a single physical station.
    public sealed class FreightDepot : System.IDisposable
    {
        const float Reach=2.45f, Pitch=.59f, Range=300;
        static readonly Quaternion East=Quaternion.Euler(0,90,0);
        readonly System.Collections.Generic.List<Site> sites=new();
        readonly Bay[] orders=new Bay[CourierManifest.Limit];
        // Where each order starts or ends, also while all places at the counter are taken.
        readonly Site[] counters=new Site[CourierManifest.Limit];
        FreightDepotBody body;

        public void Tick(Expedition game,float dt)
        {
            System.Array.Clear(orders,0,orders.Length);
            System.Array.Clear(counters,0,counters.Length);
            foreach(var s in sites) s?.Due.Clear();
            if(!game.InOrbit && game.OverGround<OceanWorld.LocalRange)
                foreach(var pin in game.Guidance.Terminals)
                {
                    if(!InRange(game,FreightRoute.Offset(game,pin.x,pin.z))) continue;
                    // The same surveyed destination may be booked by more
                    // than one captain. Only one collider occupies its pin.
                    var site=Locate(game,pin.x,pin.z);
                    site.Due.Add((pin.job,pin.reservedFor));
                    if(pin.reservedFor==null) counters[pin.job.Slot]=site;
                }
            foreach(var s in sites) s?.Seat(orders,game.Freight?.Focus);
            foreach(var s in sites) s?.Tick(game,dt);
        }

        static bool InRange(Expedition game,Vector2 offset)
        {
            if(offset.sqrMagnitude<=Range*Range) return true;
            if(!game.Outside) return false;
            var feet=game.Rotation*game.transform.position;
            return (offset-new Vector2(feet.x,feet.z)).sqrMagnitude<=Range*Range;
        }

        // SITE marks this pilot's surveyed berth even without a shipment.
        internal static bool AtLandingSite(Expedition game)
        {
            var site=LandingSite.Current;
            return site.Valid && FreightRoute.Offset(game,site.East,site.North).sqrMagnitude<=CourierManifest.Reach*CourierManifest.Reach;
        }

        internal bool Attending(Expedition game)
        {
            if(!game.FreightLanded || game.Crew?.Visiting==true) return false;
            if(AtLandingSite(game)) return true;
            foreach(var s in sites)
                if(s!=null && s.World==OceanWorld.World && s.Root.gameObject.activeSelf && s.Distance<=CourierManifest.Reach) return true;
            return false;
        }

        internal bool HasSite(double x,double z)
        {
            foreach(var s in sites)
                if(s!=null && s.World==OceanWorld.World && s.X==x && s.Z==z) return true;
            return false;
        }

        Site Locate(Expedition game,double x,double z)
        {
            // As many as stand within sight. An idle one is moved, a hidden one
            // sooner than one somebody may still be looking at.
            Site chosen=null;
            foreach(var s in sites)
            {
                if(s.World==OceanWorld.World && s.X==x && s.Z==z) return s;
                if(s.Idle && (chosen==null || !s.Root.gameObject.activeSelf)) chosen=s;
            }
            if(body==null)
            {
                body=new FreightDepotBody(game.avionics);
                ImpactField.Changed+=Excavated;
                Font.textureRebuilt+=Invalidate;
            }
            if(chosen==null) sites.Add(chosen=new Site(body,game.avionics.Typeface));
            chosen.Reserve(x,z);
            return chosen;
        }

        void Excavated(int world,double x,double z,float radius)
        {
            foreach(var s in sites)
                if(s!=null && s.World==world && System.Math.Abs(x-s.X)<radius+2 &&
                   System.Math.Abs(z-s.Z)<radius+2) s.Unsettled=true;
        }

        void Invalidate(Font font)
        {
            foreach(var s in sites)
                if(s!=null && s.Typeface==font) s.Redraw=true;
        }

        Bay Active(int slot)
        {
            var bay=(uint)slot<orders.Length ? orders[slot] : null;
            return bay!=null && bay.Site.Root.gameObject.activeSelf ? bay : null;
        }

        public Transform Terminal(int slot) => (uint)slot<counters.Length && counters[slot] is Site site && site.Root.gameObject.activeSelf ? site.Root : null;
        // Metres from the middle of the counter to the place of this order.
        internal float Across(int slot) => Active(slot)?.X??0;

        // Validate guest reach in the captain's deck frame, even if the
        // captain is seated. The guest must be in front of this bay.
        public bool CanReach(Vector3 deckFeet,int slot,string shipmentId=null)
        {
            var b=Active(slot);
            if(b==null || shipmentId!=null && b.Job.Id!=shipmentId) return false;
            var p=b.Site.Root.InverseTransformPoint(deckFeet);
            if(p.y is < -1 or > 1.5f || p.z>-.36f) return false;
            var d=new Vector2(p.x-b.X,p.z+.42f);
            if(!(d.sqrMagnitude<=Reach*Reach)) return false;
            var eye=deckFeet+b.Site.Root.up*1.12f;
            var grip=b.Site.Root.TransformPoint(b.X,1.056f,-.44f);
            return !Physics.Linecast(eye,grip,out var hit,Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) || hit.collider==b.Site.Contact;
        }

        public bool Aim(Expedition game,Ray ray,out int slot,out FreightAction action,out string prompt)
        {
            slot=-1;
            action=default;
            prompt=null;
            if(body==null || !Physics.Raycast(ray,out var hit,3.6f,Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore)) return false;
            foreach(var b in orders)
            {
                if(b==null || b.Site.Contact!=hit.collider) continue;
                var p=b.Site.Root.InverseTransformPoint(hit.point);
                if(p.z>-.4f || p.y is <.74f or >1.61f || Mathf.Abs(p.x-b.X)>Pitch*.5f) continue;
                var job=b.Job;
                // Boarding and roster changes can arrive before this frame's
                // station pass. A stale slot must never target the next ship.
                if(game.Freight?[job.Slot]?.Id!=job.Id) continue;
                if(hit.distance>Reach) prompt="Move closer to the bay";
                else if(!game.FreightLanded) prompt="Land first";
                else if(b.Site.Distance>CourierManifest.Reach) prompt=$"Land within {CourierManifest.Reach} m";
                else if(job.Kind==FreightKind.Pillow)
                {
                    if(job.Stage is FreightStage.Filling or FreightStage.Draining)
                        prompt=(job.Stage==FreightStage.Filling?"Filling   ":"Draining   ")+job.Contents;
                    else if(job.Stage==FreightStage.Slung) prompt="Lower the tank at the hatch plate first";
                    else if(b.Dispatch && job.Stage==FreightStage.Ground) prompt="Use the sling plate beside the hatch";
                    else if(!b.Ready) prompt="Opening bay";
                    else if(Pillow.Connection(game,job,b.Dispatch,out _) is string why) prompt=why;
                    else
                    {
                        slot=job.Slot;
                        action=b.Dispatch ? FreightAction.PickUp : FreightAction.Deliver;
                        prompt=(b.Dispatch?"E   Fill tank beside Swift    ":"E   Drain and deliver    ")+job.Contents;
                    }
                }
                else if(job.Stage==FreightStage.Secured) prompt="It stands in the ship";
                else if(job.Stage==FreightStage.Hoisted) prompt="It hangs on the crane";
                else if(job.Stage==FreightStage.Strapped) prompt="Unstrap it from the Drover";
                else if(job.Stage==FreightStage.Slung) prompt="It hangs in the slings";
                else if(job.Stage==FreightStage.Carried && job.Carrier!=game.FreightPeer) prompt="With crew";
                else if(job.Stage==FreightStage.Carried && !job.LoadedOnce && !b.Dispatch) prompt="Take it aboard first";
                else if(job.Stage==FreightStage.Pickup && !b.Dispatch) prompt="Awaiting collection";
                else if(job.Stage==FreightStage.Pickup && game.Freight.CarriedBy(game.FreightPeer)!=null)
                    prompt="Hands full";
                else if(!b.Ready) prompt="Opening bay";
                else
                {
                    slot=job.Slot;
                    action=job.Stage==FreightStage.Pickup ? FreightAction.PickUp :
                        b.Dispatch ? FreightAction.Return : FreightAction.Deliver;
                    string verb=action==FreightAction.PickUp?"Collect":b.Dispatch?"Return":"Deliver";
                    prompt="E   "+verb+" "+job.Contents;
                }
                return true;
            }
            return false;
        }

        public void Dispose()
        {
            ImpactField.Changed-=Excavated;
            Font.textureRebuilt-=Invalidate;
            foreach(var s in sites) s?.Dispose();
            body?.Dispose();
        }

        sealed class Site
        {
            public readonly Transform Root;
            public readonly MeshCollider Contact;
            public readonly Font Typeface;
            public readonly Bay[] Bays=new Bay[3];
            readonly Transform[] pads=new Transform[4], jacks=new Transform[4];
            readonly MeshRenderer[] detail, distant=new MeshRenderer[8];
            bool simplified;
            readonly Panel display;
            readonly Material ink;
            readonly Light work;
            float floor;
            public double X,Z;
            public int World;
            public bool Unsettled, Redraw;
            public float Distance;
            // Every order that starts or ends here.
            public readonly System.Collections.Generic.List<(Shipment job,string reservedFor)> Due=new();
            public bool Idle => Due.Count==0;

            public Site(FreightDepotBody body,Font font)
            {
                Root=body.Install(out Contact);
                Root.gameObject.SetActive(false);
                for(int i=0;i<4;i++)
                {
                    pads[i]=body.Shoe(Root);
                    jacks[i]=body.Jack(Root);
                }
                for(int i=0;i<Bays.Length;i++) Bays[i]=new Bay(this,body,(i-1)*Pitch);
                Typeface=font;
                ink=body.Ink;
                var face=new GameObject("Consignments").transform;
                face.SetParent(Root,false);
                face.localPosition=new(0,1.455f,-.428f);
                display=new Panel(face,font,ink);
                work=new GameObject("Freight task light").AddComponent<Light>();
                work.transform.SetParent(Root,false);
                work.transform.SetLocalPositionAndRotation(new(0,1.592f,-.5f),Quaternion.Euler(104,0,0));
                work.type=LightType.Spot;
                work.range=3.2f;
                work.spotAngle=138;
                work.innerSpotAngle=86;
                work.color=new(1,.88f,.76f);
                work.intensity=2.1f;
                detail=Root.GetComponentsInChildren<MeshRenderer>(true);
                for(int i=0;i<4;i++) distant[i]=body.Post(Root);
                for(int i=0;i<3;i++) distant[4+i]=body.Cargo(Bays[i].Parcel);
                distant[7]=body.Distant(Root);
                foreach(var r in distant) r.enabled=false;
            }

            // Three places for any number of orders. What somebody has in hand comes
            // first, then the order that is tracked, then what waits to be collected. Whoever has a place keeps it
            // until one that matters more needs it.
            int Need(Shipment job,Shipment focus) => job.Stage is FreightStage.Carried or FreightStage.Filling or FreightStage.Draining ? 0 : job==focus ? 1 : job.Stage==FreightStage.Pickup && job.Origin==World ? 2 : 3;
            bool Seated(Shipment job) => System.Array.Exists(Bays,b=>b.Holds(job));

            public void Seat(Bay[] orders,Shipment focus)
            {
                if(Due.Count>1) Due.Sort((a,b)=>
                {
                    int by=(a.reservedFor!=null).CompareTo(b.reservedFor!=null);
                    if(by==0) by=Need(a.job,focus).CompareTo(Need(b.job,focus));
                    if(by==0) by=Seated(b.job).CompareTo(Seated(a.job));
                    return by!=0 ? by : string.CompareOrdinal(a.job.Id,b.job.Id);
                });
                int n=Mathf.Min(Due.Count,Bays.Length);
                System.Span<bool> done=stackalloc bool[Bays.Length];
                foreach(var b in Bays)
                {
                    b.Job=null;
                    for(int i=0;i<n;i++)
                        if(!done[i] && b.Holds(Due[i].job)) { done[i]=true; b.Take(Due[i],orders); break; }
                }
                // A single order stands in the middle.
                for(int i=0;i<n;i++)
                    for(int k=0;!done[i] && k<Bays.Length;k++)
                        if(Bays[(k+1)%Bays.Length] is { Job:null } b) { done[i]=true; b.Take(Due[i],orders); }
            }

            public void Reserve(double x,double z)
            {
                X=x;
                Z=z;
                World=OceanWorld.World;
                Unsettled=Redraw=true;
                foreach(var b in Bays) b.Close();
            }

            // Use the contact triangles at each foot, including crater cuts.
            // Level the cabinet above the highest shoe and extend each jack.
            void Level()
            {
                float highest=float.NegativeInfinity;
                for(int i=0;i<4;i++)
                {
                    float x=i<2?-.774f:.774f,z=i%2==0?-.248f:.248f;
                    double east=X+z,north=Z-x;
                    // A distant tile can still expose its pre-impact collider
                    // when the excavation arrives. Solve height and normal
                    // together from the updated triangles before locking the jacks.
                    float y=OceanWorld.TryLand(east,north,out var deck,out var normal)
                        ? deck+LandingGear.Feet[0].y : OceanWorld.Height(east,north);
                    highest=Mathf.Max(highest,y);
                    pads[i].SetLocalPositionAndRotation(new(x,y,z),
                        Quaternion.FromToRotation(Vector3.up,Quaternion.Inverse(East)*normal));
                }
                floor=highest;
                for(int i=0;i<4;i++)
                {
                    var p=pads[i];
                    p.localPosition-=Vector3.up*floor;
                    var stem=jacks[i];
                    stem.localPosition=p.localPosition+Vector3.up*.055f;
                    stem.localScale=new(1,.314f-stem.localPosition.y,1);
                    var post=distant[i].transform;
                    post.localPosition=p.localPosition;
                    post.localScale=new(1,.314f-p.localPosition.y,1);
                }
                Unsettled=false;
            }

            public void Tick(Expedition game,float dt)
            {
                if(World<0) return;
                var delta=FreightRoute.Offset(game,X,Z);
                Distance=delta.magnitude;
                // Leave the physical cabinet in place after handoff until
                // it leaves the local terrain ring. No popping underfoot.
                if(game.InOrbit || game.OverGround>=OceanWorld.LocalRange || World!=OceanWorld.World || !InRange(game,delta))
                {
                    if(Root.gameObject.activeSelf) Root.gameObject.SetActive(false);
                    World=-1;
                    return;
                }
                if(Unsettled) Level();
                var turn=Quaternion.Inverse(game.Rotation);
                Root.SetPositionAndRotation(turn*new Vector3(delta.x,floor-game.Local.Position.y,delta.y),turn*East);
                if(!Root.gameObject.activeSelf) Root.gameObject.SetActive(true);
                var observer=game.eyes.transform.position;
                float range=(observer-Root.position).magnitude;
                float limit=(simplified?44:50)*Mathf.Max(1,60/game.eyes.fieldOfView);
                if(simplified!=(range>limit))
                {
                    simplified=range>limit;
                    foreach(var r in detail) r.enabled=!simplified;
                    foreach(var r in distant) r.enabled=simplified;
                }
                bool near=range<20;
                if(work.enabled!=near) work.enabled=near;
                foreach(var b in Bays) b.Tick(game,dt);
                if(near && Redraw)
                {
                    Typeface.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 .-/:%",64);
                    ink.mainTexture=Typeface.material.mainTexture;
                    // Prevent a reflection of the task strip from washing out
                    // the middle order, leaving the outer glass rim exposed.
                    display.Bar(-860,0,1720,190,CabinLight.Hull);
                    if(Idle) display.Text(0,-18,"FREIGHT EXCHANGE",52,CabinLight.Rain,true);
                    foreach(var b in Bays) b.Draw(display);
                    display.Present();
                    Redraw=false;
                }
                if(display.Mount.gameObject.activeSelf!=near) display.Mount.gameObject.SetActive(near);
            }

            public void Dispose()
            {
                foreach(var b in Bays) b.Dispose();
                display.Dispose();
                if(Root) Object.Destroy(Root.gameObject);
            }
        }

        sealed class Bay
        {
            public readonly Site Site;
            public readonly float X;
            public Shipment Job;
            public string ReservedFor;
            readonly Transform lower,upper,socket;
            PillowHose hose;
            public readonly Transform Parcel;
            float travel;
            bool handedOff,receiving;
            string id,caption;
            int revision=-1;
            FreightStage stage;
            public bool Dispatch => Job.Origin==Site.World;
            public bool Ready => travel>=.9f;
            public bool Holds(Shipment job) => id==job.Id;
            public void Take((Shipment job,string reservedFor) due,Bay[] orders)
            {
                (Job,ReservedFor)=due;
                if(ReservedFor==null) orders[Job.Slot]=this;
            }

            public Bay(Site site,FreightDepotBody body,float x)
            {
                Site=site;
                X=x;
                upper=body.Gate(site.Root);
                lower=body.Gate(site.Root);
                lower.localRotation=Quaternion.Euler(0,0,180);
                socket=body.Socket(site.Root);
                socket.localPosition=new(X,1.056f,0);
                socket.gameObject.SetActive(false);
                Parcel=FreightCase.Build(site.Root);
                Parcel.localPosition=new(X,.846f+FreightCase.Size.y*.5f,-.121f);
            }

            void Pose()
            {
                float d=.121f+.243f*Mathf.SmoothStep(0,1,travel);
                upper.localPosition=new(X,1.056f+d,-.313f);
                lower.localPosition=new(X,1.056f-d,-.313f);
            }

            // The scene may already have destroyed the cabinet and its shutters.
            public void Dispose() => hose?.Dispose();

            public void Close()
            {
                travel=0;
                hose?.Dispose();
                hose=null;
                socket.gameObject.SetActive(false);
                id=null;
                revision=-1;
                handedOff=receiving=false;
                Parcel.gameObject.SetActive(false);
                Pose();
            }

            public void Tick(Expedition game,float dt)
            {
                if(id!=Job?.Id || revision!=(Job?.Revision??-1) || Job!=null && (stage!=Job.Stage || caption!=ReservedFor))
                {
                    // A receiver retains the delivered case behind its
                    // shutters until they have actually met at the centre.
                    handedOff=receiving && Job==null && Ready;
                    id=Job?.Id;
                    caption=ReservedFor;
                    revision=Job?.Revision??-1;
                    if(Job!=null)
                    {
                        stage=Job.Stage;
                        if(Job.Kind!=FreightKind.Pillow) FreightCase.Condition(Parcel,Job.Condition,Job.Kind);
                    }
                    receiving=Job!=null && !Dispatch && stage==FreightStage.Carried;
                    Site.Redraw=true;
                }
                bool tank=Job?.Kind==FreightKind.Pillow;
                bool flowing=tank && stage is FreightStage.Filling or FreightStage.Draining;
                bool terminal=flowing || tank && (Dispatch ? stage==FreightStage.Pickup : stage==FreightStage.Ground);
                if(socket.gameObject.activeSelf!=terminal) socket.gameObject.SetActive(terminal);
                if(flowing && travel>.28f) (hose??=new PillowHose()).Show(game,Site.Root,X,Job);
                else if(hose!=null) { hose.Dispose(); hose=null; }
                bool stocked=Job!=null && !tank && Dispatch && stage==FreightStage.Pickup;
                bool open=terminal || stocked || Job!=null && stage==FreightStage.Carried;
                float next=Mathf.MoveTowards(travel,open?1:0,dt*3);
                if(next!=travel)
                {
                    travel=next;
                    Pose();
                }
                bool visible=stocked || handedOff && travel>0;
                if(Parcel.gameObject.activeSelf!=visible) Parcel.gameObject.SetActive(visible);
            }

            public void Draw(Panel p)
            {
                if(Job==null) return;
                float x=X*1000;
                string label=Dispatch ? stage==FreightStage.Pickup?"COLLECT":stage==FreightStage.Carried?"RETURN":"LOADED"
                    : stage==FreightStage.Carried?"DELIVER":"RECEIVING";
                if(Job.Kind==FreightKind.Pillow) label=stage switch
                {
                    FreightStage.Filling=>"FILLING",
                    FreightStage.Draining=>"DRAINING",
                    FreightStage.Pickup=>"FILL TANK",
                    FreightStage.Ground when !Dispatch=>"DRAIN TANK",
                    _=>label
                };
                Color accent=Dispatch?CabinLight.Sounding:CabinLight.Cabin;
                Color pale=CabinLight.Rain;
                Color condition=Job.Condition<1?CabinLight.Flare:accent;
                string lane=(Dispatch?"TO ":"FROM ")+OceanWorld.Name(Dispatch?Job.Destination:Job.Origin).ToUpperInvariant();
                if(ReservedFor!=null)
                    p.Text(x-238,44,"RESERVED   "+ReservedFor.ToUpperInvariant(),32,pale,false,480);
                else
                {
                    p.Text(x-238,44,label,32,accent);
                }
                p.Text(x-238,-14,Job.Contents.ToUpperInvariant(),48,CabinLight.Porcelain,false,480);
                p.Text(x-238,-68,lane,28,pale,false,204);
                p.Bar(x+8,-57,126,7,CabinLight.Rule);
                if(Job.Condition>0) p.Bar(x+8,-57,126*Job.Condition,7,condition);
                p.Text(x+197,-68,$"{Mathf.FloorToInt(Job.Condition*100)}%",28,condition,true);
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Everything that stands in a ship because somebody put it there. A case has a
    // place in ship axes, anywhere on a floor or on another case, and the manifest
    // keeps it. Here it is drawn, solid and heavy. Its feet hold the deck by
    // themselves. Once they let go, it is a body like any other until it lies still.
    public sealed partial class ShipCargo : System.IDisposable
    {
        internal const float Feet=.18f; // Below the middle of a case.
        internal const float Arm=Expedition.HandReach;  // From the eyes to where hands put something down.
        // Closer to the floor than this a case is set down, higher up it is dropped.
        const float Touch=.04f, Level=.97f;
        // The knock at which the feet let go, in metres a second.
        internal const float Knock=8;

        sealed class Item
        {
            internal string Id;
            internal Transform Root;
            internal BoxCollider Shape;
            internal Rigidbody Body;
            internal ConstantForce Pull;
            internal float Condition=-1, Still, Told;
            internal bool Loose, Seen, Hung, Tied, Fresh=true;
            internal Vector3 Slip;
            internal int GripState=-1;
            // Which way was down when it took hold, in ship axes.
            internal Vector3 Down;
            internal FreightKind Kind;
            internal CaseLash Strap;
        }

        readonly Dictionary<string,Item> items=new();
        readonly List<Item> gone=new();
        readonly HashSet<string> dropping=new();
        readonly Collider[] touched=new Collider[32];
        readonly RaycastHit[] below=new RaycastHit[32];
        PhysicsMaterial rubber;
        Expedition game;
        Transform frame;
        public Transform Interior => frame;
        CellDock cells;
        internal ICraneView Controller { get; private set; }
        internal ICrane Crane => Controller as ICrane;
        LoadSlings slings;
        internal LoadSlings Slings => slings;
        ShipRig rig;
        ShipType ship;
        bool owner;
        // A save may name a place before the first frame has built the crane.
        internal RoofLoad House;
        CranePose? left;
        internal void Restore(CranePose? at)
        {
            left=at;
            Park();
        }
        void Park()
        {
            if(left is CranePose at) Controller?.Settle(at);
        }
        // The deck under a guest is the captain's. His own crane waits as he left her.
        bool own=true;
        string hooked;

        // The numbers that a save or another machine may send.
        internal static bool Within(in Pose p) => Abs(p.position.x)<=8 && p.position.y is >=-4 and <=9 && Abs(p.position.z)<=20 &&
            Quaternion.Dot(p.rotation,p.rotation) is >.99f and <1.01f;

        void Install(Expedition game,Transform parent,ShipType hull,KestrelModel model,ShipRig bodies)
        {
            if(frame) Remove();
            ship=hull;
            rig=bodies;
            frame=new GameObject(ship.Name+" cargo").transform;
            frame.SetParent(parent,false);
            if(ship==ShipType.Heron && model.Works is HeronModel heron) Controller=new HeronCrane(rig,owner ? heron : null);
            else if(ship.Craned) Controller=new DrayCrane(rig,model);
            if(owner) Park();
            // A ship that is only looked at has hers from CrewShip, also from farther away.
            if(owner && ship.Slings is { } bay) slings=new LoadSlings(frame,bay,owner);
            if(ship.Garage!=null) cells=new CellDock(game.Cells,frame,owner,ship.Garage.Cells);
        }

        // The machine that the ship belongs to decides where things are.
        bool Decides => owner && game.Crew?.Visiting!=true;

        public void Tick(Expedition game,float dt)
        {
            if(!game.Model) return;
            owner=true;
            this.game=game;
            var ledger=game.Freight;
            // Visiting crews use the captain's layout.
            if(!frame || ship!=game.ObservedHull) Install(game,game.weather.transform,game.ObservedHull,game.Crew?.Deck ? game.Crew.Deck : game.Model,(game.Crew?.Deck ? game.Crew.Deck : game.Model).Rig);
            bool visible=ledger!=null && !game.damage.Debris;
            if(frame.gameObject.activeSelf!=visible) frame.gameObject.SetActive(visible);
            if(!visible) return;
            bool home=game.Crew?.Visiting!=true;
            if(own!=home && Controller!=null)
            {
                if(own) left=Controller.Pose; else Park();
            }
            own=home;
            if(Crane is { } crane)
            {
                crane.Touches??=Touches;
                crane.Out=game.FreightLanded && game.ObservedRamp is { Open:true };
            }
            Machine(ledger,game.CraneShip,dt);
            slings?.Feel(game,dt);
            Show(ledger,game.CraneShip,dt);
            if(!Decides) return;
            slings?.Decide(game,game.Manifest.Jolt,dt);
            game.Manifest.Jolt=0;
            Hold(dt);
        }

        // A remote model receives geometry only. The local player always
        // interacts with the deck mounted in the stationary ship frame.
        internal void Present(Expedition game,Transform parent,KestrelModel model,CourierManifest remote,int peer,float dt,ShipRig bodies=null)
        {
            this.game=game;
            if(!frame) Install(game,parent,model.Type,model,bodies);
            Machine(remote,peer,dt);
            Show(remote,peer,dt);
        }

        // The dock for fuel cells and the crane. Whoever has her control moves her.
        void Machine(CourierManifest ledger,int peer,float dt)
        {
            cells?.Tick(peer,dt);
            if(Controller is HeronCrane frame)
            {
                if(!owner && peer==game.Crew.LocalPeer && game.Cargo.left is CranePose parked)
                    frame.Settle(parked);
                else if(!(owner && game.Craning) && game.Crew?.Active==true &&
                    game.Crew.Get<CrewCrane>() is CrewCrane crew && crew.Seen(peer,out var pose) &&
                    (!Decides || game.FrameBlocked()==null))
                    frame.Follow(pose,dt,Decides);
                frame.Attach(ledger?.Hoisted!=null,Decides ? House.State : (byte)0);
                if(!owner) frame.Empty=game.Crew.Get<CrewCrane>()?.Driver(peer)>=0;
                return;
            }
            var crane=Crane;
            if(crane==null) return;
            var job=ledger?.Hoisted;
            // It hangs the way it stood.
            if(job!=null && job.Id!=hooked) crane.Take(job.Turn.eulerAngles.y);
            hooked=job?.Id;
            crane.Load=Hanging!=null ? Hanging.Kilograms+Hanging.FreightKg : job?.Kilograms??0;
            ShowArray(Decides ? Solar : game.Crew?.Get<CrewCrane>()?.ArrayOn(peer)??default);
            if(Hanging!=null) Look(dt);
            else if(owner && !LiftingArray) MirrorLoad(peer);
            if(!(owner && game.Craning) && game.Crew?.Active==true && game.Crew.Get<CrewCrane>() is CrewCrane others && others.Seen(peer,out var there)) crane.Follow(there,dt);
            else crane.Tick(dt);
            if(Hanging!=null) Swing(dt);
            DrawArray();
        }

        // For the hook and what hangs on it. Boots do not stop her, and she does not stop herself.
        bool Touches(Vector3 at,Vector3 half,Quaternion turn)
        {
            if(LiftingArray && People(at-turn*Vector3.up*ArrayLift.Shape.Lift,turn,true)) return true;
            if(Hanging?.Nears(at-turn*Vector3.up*Hanging.Spec.Shape.Lift,turn)==true) return true;
            int n=Physics.OverlapBoxNonAlloc(at,half,touched,turn,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++) if((!LiftingArray || touched[i]!=pallet) && touched[i].transform!=game.transform && touched[i].transform!=guestLoad && (Hanging==null || touched[i].transform!=Hanging.Root) && Solid(touched[i],null)) return true;
            return false;
        }

        internal Transform Body(Shipment job) => job!=null && items.TryGetValue(job.Id,out var item) ? item.Root : null;
        internal bool Loose(Shipment job) => job!=null && items.TryGetValue(job.Id,out var item) && item.Loose;

        // Whether a strap from rail to rail would hold it: upright or not, but on the floor.
        internal bool Lashable(Shipment job) => job?.Stage==FreightStage.Secured && items.TryGetValue(job.Id,out var item) && !item.Loose &&
            (!Decides || item.Down.y<-.7f) && CaseLash.Reaches(ship,job.Stand);

        void Show(CourierManifest ledger,int peer,float dt)
        {
            slings?.Show(game,ledger,dt,Decides);
            foreach(var item in items.Values) item.Seen=false;
            for(int i=0;i<(ledger?.Capacity??0);i++)
            {
                var job=ledger[i];
                if(job?.Aboard!=true) continue;
                if(!items.TryGetValue(job.Id,out var item)) items.Add(job.Id,item=Make(job));
                item.Seen=true;
                if(item.Condition!=job.Condition || item.Kind!=job.Kind) { (item.Condition,item.Kind)=(job.Condition,job.Kind); FreightCase.Condition(item.Root,job); }
                bool hung=job.Stage==FreightStage.Hoisted;
                // Taut only over a case that has come to its place.
                item.Tied=job.Lashed && !hung && !item.Loose && item.Root.localPosition==job.Rest && item.Root.localRotation==job.Turn && CaseLash.Reaches(ship,job.Stand);
                if(item.Shape && item.Shape.enabled==hung) item.Shape.enabled=!hung;
                if(hung && item.Loose) Freeze(item);
                if(hung && Controller is { } crane)
                {
                    // A rigid sling seats immediately, even when the first manifest predates the pose.
                    var on=crane.Case();
                    if(!item.Hung && crane is DrayCrane) item.Slip=Vector3.ClampMagnitude(item.Root.localPosition-on.position,.4f);
                    item.Hung=true;
                    item.Slip*=Exp(-9*dt);
                    item.Root.SetLocalPositionAndRotation(on.position+item.Slip,on.rotation);
                    if(Decides) (job.Rest,job.Turn)=(on.position,on.rotation);
                    ShowGrip(item,0);
                    continue;
                }
                item.Hung=false;
                ShowGrip(item,hung ? 0 : item.Loose ? 2 : 1);
                if(item.Loose) continue;
                var at=item.Root.localPosition;
                var turn=item.Root.localRotation;
                if(at==job.Rest && turn==job.Turn) continue;
                // What another pair of hands has moved glides there. What was carried is there.
                bool jump=Decides || item.Fresh || (at-job.Rest).sqrMagnitude>1.5f*1.5f;
                float way=jump ? 1 : 1-Exp(-11*dt);
                at=Vector3.Lerp(at,job.Rest,way);
                turn=Quaternion.Slerp(turn,job.Turn,way);
                if((at-job.Rest).sqrMagnitude<1e-6f) (at,turn)=(job.Rest,job.Turn);
                item.Root.SetLocalPositionAndRotation(at,turn);
                if(!Decides) item.Fresh=false;
            }
            gone.Clear();
            foreach(var item in items.Values) if(!item.Seen) gone.Add(item);
            foreach(var item in gone)
            {
                items.Remove(item.Id);
                item.Strap?.Dispose();
                if(!item.Root) continue;
                // Solid until the end of the frame otherwise, and the next one stands on it.
                item.Root.gameObject.SetActive(false);
                Object.Destroy(item.Root.gameObject);
            }
            if(gone.Count>0) check=0;
            Lash(peer);
        }

        // Once everything is in its place, because a strap also goes over what stands beside.
        void Lash(int peer)
        {
            standing.Clear();
            parked.Clear();
            foreach(var item in items.Values)
            {
                if(!item.Tied) { item.Strap?.Show(null,standing,parked); continue; }
                if(standing.Count==0)
                {
                    foreach(var other in items.Values) if(!other.Loose && !other.Hung) standing.Add(other.Root);
                    Vehicles(peer);
                }
                (item.Strap??=new CaseLash(frame)).Show(item.Root,standing,parked);
            }
        }
        readonly List<Transform> standing=new();
        readonly List<(VehicleSpec spec,Pose at)> parked=new();

        // The vehicles on this deck, with a driver or without. A guest knows those of others from the crew.
        void Vehicles(int peer)
        {
            var garage=ship.Garage;
            if(garage==null) return;
            void Add(VehicleSpec spec,Vector3 p,Quaternion r) { if(garage.Holds(p)) parked.Add((spec,new Pose(p,r))); }
            if(Decides) foreach(var vehicle in game.Vehicles) { if(vehicle.Left==null) Add(vehicle.Spec,vehicle.Root.position,vehicle.Root.rotation); }
            else if(game.Crew?.Get<CrewTrikes>() is CrewTrikes others)
                for(int serial=0;serial<2;serial++)
                    if(others.TryPose(peer,serial,out var pose) && !pose.Left) Add(VehicleSpec.Of(pose.Kind),pose.Position,pose.Rotation);
        }

        Item Make(Shipment job)
        {
            var item=new Item { Id=job.Id, Root=job.CaseBody(frame) };
            item.Root.name="Case "+job.Name;
            item.Root.SetLocalPositionAndRotation(job.Rest,job.Turn);
            if(!owner) return item;
            item.Shape=item.Root.gameObject.AddComponent<BoxCollider>();
            item.Shape.size=job.CaseSize;
            // The solver holds a box by two points and lets each take the whole load, so
            // this is half of what the feet have: Expedition.Grip.
            if(!rubber) rubber=new PhysicsMaterial("Case feet") { dynamicFriction=.5f*Expedition.Grip, staticFriction=.5f*Expedition.Grip+.02f, bounciness=.12f, frictionCombine=PhysicsMaterialCombine.Minimum };
            item.Shape.sharedMaterial=rubber;
            item.Body=item.Root.gameObject.AddComponent<Rigidbody>();
            item.Body.isKinematic=true;
            item.Body.useGravity=false;
            item.Pull=item.Root.gameObject.AddComponent<ConstantForce>();
            return item;
        }

        // 0 nothing to hold, 1 it holds, 2 it does not.
        static void ShowGrip(Item item,int state)
        {
            if(item.GripState==state) return;
            item.GripState=state;
            FreightCase.DeckGrip(item.Root,state);
        }

        // --- What holds and what gives ---

        float check;
        Vector3 pace;

        // Which way things fall in here. In flight the deck keeps its own weight,
        // and an open hold takes that of the planet.
        Vector3 Down()
        {
            bool open=game.CargoRamp?.Aperture>.6f && !game.InOrbit;
            return !game.Aloft || open ? Quaternion.Inverse(game.Rotation)*Vector3.down : Vector3.down;
        }

        void Hold(float dt)
        {
            if(!(dt>0)) return;
            var down=Down();
            var speed=game.Local.Velocity;
            float struck=game.Manifest.Struck;
            game.Manifest.Struck=0;
            // What was going one way goes on when the ship no longer does.
            float rebound=Min(2.5f,.12f*struck);
            var push=struck<Knock ? Vector3.zero : Vector3.ClampMagnitude(Quaternion.Inverse(game.Rotation)*(pace-speed)*.4f,5)-down*rebound;
            pace=Vector3.Lerp(pace,speed,1-Exp(-6*dt));
            if(struck>=Knock && ship==ShipType.Dray) game.JoltVehicles(push,rebound);
            if(items.Count==0) return;
            Physics.SyncTransforms();
            // The rules of an open hold: tipped too far, nothing stays by itself.
            bool open=game.Aloft && !game.InOrbit && game.CargoRamp?.Aperture>.6f;
            bool tipped=open && Vector3.ProjectOnPlane(down,Vector3.up).magnitude>Expedition.Grip;
            check-=dt;
            bool look=check<=0;
            if(look) check=.4f;
            for(int i=0;i<game.Manifest.Capacity;i++)
            {
                var job=game.Manifest[i];
                if(job?.Stage!=FreightStage.Secured || !items.TryGetValue(job.Id,out var item)) continue;
                if(item.Fresh)
                {
                    item.Fresh=false;
                    if(job.Lashed && !CaseLash.Reaches(ship,job.Stand)) job.Lashed=false;
                    // A strap holds it to the floor, also in a wreck that is opened upside down.
                    item.Down=job.Lashed ? Vector3.down : down;
                    if(dropping.Remove(job.Id)) Release(item,job,Vector3.zero);
                    else if(!Supported(item,job)) Settle(item,job);
                }
                if(Haul(job,item,dt)) continue;
                if(!item.Loose)
                {
                    // Lashed it holds through anything, as long as it stands on something.
                    if(job.Lashed) { if(look && !Supported(item,job)) Release(item,job,push); }
                    else if(push!=Vector3.zero) Release(item,job,push);
                    else if(tipped && job.Rest.z<ship.Air.Bulkhead) Release(item,job,Vector3.zero);
                    // Upside down after a crash the feet are on the wrong side.
                    else if(!game.Aloft && Vector3.Dot(item.Down,down)<.45f) Release(item,job,Vector3.zero);
                    else if(look && !Supported(item,job)) Release(item,job,Vector3.zero);
                    continue;
                }
                item.Pull.force=down*(9.81f*item.Body.mass);
                var at=new Pose(item.Root.localPosition,item.Root.localRotation);
                if(Away(at.position)) { Over(job,item,at); continue; }
                item.Told+=dt;
                (job.Rest,job.Turn)=(at.position,at.rotation.normalized);
                if(item.Told>.4f && game.Crew?.Active==true) { item.Told=0; job.Revision++; }
                bool still=item.Body.linearVelocity.sqrMagnitude<.0036f && item.Body.angularVelocity.sqrMagnitude<.02f;
                item.Still=still ? item.Still+dt : 0;
                if(item.Still<.5f || tipped && at.position.z<ship.Air.Bulkhead) continue;
                Freeze(item);
                item.Down=down;
                // Nearly on its feet is on its feet.
                var up=(at.rotation*Vector3.up).y<0 ? Vector3.down : Vector3.up;
                if(Vector3.Angle(at.rotation*Vector3.up,up)<6) at.rotation=(Quaternion.FromToRotation(at.rotation*Vector3.up,up)*at.rotation).normalized;
                CourierManifest.Shifted(job,at);
                if((at.position-game.eyes.transform.position).sqrMagnitude<64) game.Clamp(true);
            }
            dropping.Clear();
        }

        void Release(Item item,Shipment job,Vector3 push)
        {
            item.Loose=true;
            job.Lashed=false;
            item.Still=item.Told=0;
            var body=item.Body;
            body.mass=job.Kilograms;
            body.isKinematic=false;
            body.interpolation=RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            body.maxDepenetrationVelocity=2;
            body.linearDamping=.08f;
            body.angularDamping=.4f;
            // No two leave the floor alike.
            float a=(job.Id[0]+31*job.Id[1])%17/17f-.5f;
            body.linearVelocity=push*(1+.35f*a);
            body.angularVelocity=Vector3.Cross(Vector3.up,push)*(.35f+.3f*a);
            check=0;
        }

        static void Freeze(Item item)
        {
            item.Loose=false;
            item.Pull.force=Vector3.zero;
            item.Body.linearVelocity=item.Body.angularVelocity=Vector3.zero;
            item.Body.interpolation=RigidbodyInterpolation.None;
            item.Body.collisionDetectionMode=CollisionDetectionMode.Discrete;
            item.Body.isKinematic=true;
        }

        // Past a door or an edge of the hull.
        bool Away(Vector3 p) => p.z<ship.Aft.Sill.z-.35f && ship.Garage!=null && !Leaf(p) || p.y<-1.3f ||
            Abs(p.x)>.5f*ship.Size.x || p.x*ship.Entry.Out>ship.Entry.Clear && Abs(p.z-ship.Entry.Z)<1.6f || Abs(p.z)>.5f*ship.Size.z+1;

        // Over the open ramp, which carries what the crane or a slope has put there.
        bool Leaf(Vector3 p) => game.ObservedRamp is { Aperture:>.2f } ramp && p.z>ramp.Tip.z-.2f && p.z<ship.Aft.Sill.z+.2f && p.y>Lerp(ship.Aft.Sill.y,ramp.Tip.y,InverseLerp(ship.Aft.Sill.z,ramp.Tip.z,p.z))-.5f;

        // The ramp shuts. What stands on it comes in with it.
        bool Haul(Shipment job,Item item,float dt)
        {
            if(job.Rest.z>=ship.Aft.Sill.z || game.CargoRamp==null || game.Aloft || game.CargoRamp.Open && game.FreightLanded) return false;
            if(item.Loose) Freeze(item);
            var at=new Vector3(job.Rest.x,MoveTowards(job.Rest.y,ship.Aft.Sill.y+Feet+.05f,2*dt),job.Rest.z+2*dt);
            job.Rest=at;
            job.Lashed=false;
            item.Down=Vector3.down;
            if(at.z<ship.Aft.Sill.z) return true;
            job.Turn=Quaternion.Euler(0,job.Turn.eulerAngles.y,0);
            job.Rest.z+=.3f;
            Settle(item,job);
            return true;
        }

        void Over(Shipment job,Item item,Pose at)
        {
            bool stern=ship.Garage!=null && at.position.z<ship.Aft.Sill.z, side=at.position.x*ship.Entry.Out>ship.Entry.Seal;
            bool way=stern && game.CargoRamp?.Aperture>.2f || side && game.SideHatchOpen;
            if(!way)
            {
                // Through a wall, which nothing does. Back to a floor.
                Freeze(item);
                Settle(item,job);
                return;
            }
            if(!game.Aloft)
            {
                game.Manifest.Drop(job,game.Ashore(at));
                game.CargoReport("FELL OUT / "+job.Contents);
                return;
            }
            game.Spill(job,at.position,item.Body.linearVelocity);
        }

        // --- Places ---

        bool Solid(Collider c,Item but) => (but==null || c!=but.Shape) && Crane?.Owns(c.transform)!=true;

        // Whether a case is free of everything at this pose, and how far below its
        // feet the next thing is that would carry it.
        internal bool Fits(Pose pose,Shipment but,out float drop)
        {
            var self=but!=null && items.TryGetValue(but.Id,out var item) ? item : null;
            var (at,turn)=(frame.TransformPoint(pose.position),frame.rotation*pose.rotation);
            drop=float.PositiveInfinity;
            // It stands on its own feet, also on the ceiling of a ship that lies on her back.
            var up=turn*Vector3.up;
            // Just clear of the floor it stands on and of the wall it is pushed against.
            int n=Physics.OverlapBoxNonAlloc(at+up*.012f,(but?.CaseSize??FreightCase.Size)*.5f-new Vector3(.008f,.012f,.008f),touched,turn,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++) if(Solid(touched[i],self)) return false;
            n=Physics.BoxCastNonAlloc(at,new Vector3(FreightCase.Size.x*.42f,.01f,FreightCase.Size.z*.42f),-up,below,turn,8,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++)
                if(below[i].distance>0 && Solid(below[i].collider,self)) drop=Min(drop,below[i].distance+.01f-Feet);
            return true;
        }

        // Something under it, whichever of its sides it lies on.
        bool Supported(Item item,Shipment job)
        {
            var (at,turn)=(frame.TransformPoint(job.Rest),frame.rotation*job.Turn);
            int n=Physics.OverlapBoxNonAlloc(at+frame.rotation*item.Down*.05f,FreightCase.Size*.5f-Vector3.one*.03f,touched,turn,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++) if(Solid(touched[i],item)) return true;
            return false;
        }

        // The nearest free floor to where it was meant to stand: cases of an older
        // save, and those that a crewmate held when the line broke.
        void Settle(Item item,Shipment job)
        {
            var from=job.Rest==Vector3.zero || !Roofed(job.Rest) ? ship.Floor : job.Rest;
            var turn=Quaternion.Euler(0,job.Turn.eulerAngles.y,0);
            for(int i=0;i<900;i++)
            {
                float r=.16f*Sqrt(i), a=i*2.39996f;
                var at=new Pose(from+new Vector3(r*Cos(a),.35f,r*Sin(a)),turn);
                if(!Roofed(at.position) || Away(at.position) || !Fits(at,job,out float drop) || drop>2.4f) continue;
                at.position.y-=drop;
                if(!Fits(at,job,out _) || !Stands(at,item)) continue;
                CourierManifest.Shifted(job,at);
                item.Root.SetLocalPositionAndRotation(at.position,at.rotation);
                item.Down=Vector3.down;
                return;
            }
            Debug.LogWarning($"No floor left for {job.Name}. It stays where it was.");
        }

        bool Roofed(Vector3 p) => Physics.Raycast(frame.TransformPoint(p),frame.up,out var roof,8,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && roof.collider.name!="Ocean island";

        // All four feet on the same level, and none of it on wheels or on the seats.
        bool Stands(Pose at,Item but)
        {
            int feet=0;
            for(int i=0;i<4;i++)
            {
                var foot=at.position+at.rotation*new Vector3((i&1)==0?.17f:-.17f,-Feet+.1f,(i&2)==0?.09f:-.09f);
                var up=frame.rotation*at.rotation*Vector3.up;
                int n=Physics.RaycastNonAlloc(new Ray(frame.TransformPoint(foot),-up),below,.13f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int k=0;k<n;k++)
                    if(Solid(below[k].collider,but) && Bears(below[k],up)) { feet++; break; }
            }
            return feet==4;
        }

        bool Bears(RaycastHit hit,Vector3 up) => Vector3.Dot(hit.normal,up)>Level && hit.collider.name is not ("Helm" or "Settee" or "Berth" or "Berth pillow" or "Folding seat") &&
            hit.transform!=game.transform && !game.Vehicles.Exists(v=>v.Root==hit.transform) && hit.collider.name!="Ocean island";

        // Where the case in hand would stand: on the floor or the case that is looked
        // at, a little nearer if something is in the way. False if no floor is in reach.
        internal bool Stand(Ray ray,float turn,out Pose pose,out bool fits,Shipment held=null)
        {
            pose=default;
            fits=false;
            if(!frame || !frame.gameObject.activeInHierarchy) return false;
            // Whichever way up the one who carries it stands.
            bool capsized=Vector3.Dot(game.transform.up,frame.up)<0;
            var up=capsized ? -frame.up : frame.up;
            var lift=capsized ? Vector3.down : Vector3.up;
            if(!Physics.Raycast(ray,out var hit,game.FreightReach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
            var aim=Vector3.Dot(hit.normal,up)>Level ? hit.point+up*.05f : hit.point+Vector3.ProjectOnPlane(hit.normal,up)*.17f;
            if(ship.Garage!=null && frame.InverseTransformPoint(aim).z<ship.Aft.Sill.z) return false;
            // On what lies under that point, seen from above so that a case can go on top of others.
            if(!Floor(aim,up,out var floor)) return false;
            var level=Quaternion.LookRotation(Vector3.ProjectOnPlane(ray.direction,up).sqrMagnitude>.01f ? Vector3.ProjectOnPlane(ray.direction,up) : Vector3.ProjectOnPlane(game.eyes.transform.up,up),up);
            var facing=Quaternion.Inverse(frame.rotation)*level*Quaternion.Euler(0,turn,0);
            var back=-(level*Vector3.forward);
            for(int i=0;i<=14;i++)
                for(int side=-1;side<=1;side++)
                {
                    if(i==0 && side!=0) continue;
                    var p=floor+back*(.045f*i)+level*Vector3.right*(side*.06f*Min(i,3));
                    if(!Floor(p+up*.05f,up,out var here) || Abs(Vector3.Dot(here-floor,up))>.03f) continue;
                    var at=new Pose(frame.InverseTransformPoint(here)+lift*(Feet+.003f),facing);
                    if(i==0) pose=at;
                    if(Away(at.position) || !Fits(at,held,out _) || !Stands(at,null)) continue;
                    pose=at;
                    return fits=true;
                }
            if(pose.rotation==default) pose=new Pose(frame.InverseTransformPoint(floor)+lift*(Feet+.003f),facing);
            // Across a case below it there is nothing for two of its feet. Along it there is.
            if(Lower(aim,up) is not Item lower || Vector3.Dot(lower.Root.up,up)<Level) return true;
            var along=lower.Root.localRotation;
            if(Quaternion.Angle(along,facing)>90) along*=Quaternion.Euler(0,180,0);
            var top=new Pose(lower.Root.localPosition+lift*(FreightCase.Size.y+.003f),along);
            if(Fits(top,held,out _) && Stands(top,null)) (pose,fits)=(top,true);
            return true;
        }

        Item Lower(Vector3 from,Vector3 up)
        {
            if(!Physics.Raycast(from,-up,out var hit,2.6f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return null;
            foreach(var item in items.Values) if(item.Shape==hit.collider) return item;
            return null;
        }

        bool Floor(Vector3 from,Vector3 up,out Vector3 point)
        {
            point=default;
            float near=float.PositiveInfinity;
            int n=Physics.RaycastNonAlloc(new Ray(from,-up),below,2.6f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            RaycastHit best=default;
            for(int i=0;i<n;i++) if(below[i].distance>0 && below[i].distance<near && below[i].transform!=game.transform) { near=below[i].distance; best=below[i]; }
            point=best.point;
            return near<3 && Bears(best,up);
        }

        // The case that the sight line ends on.
        internal Shipment Aim(Ray ray)
        {
            // Focus can run before the first cargo tick binds the game and builds the cases.
            if(items.Count==0) return null;
            if(!Physics.Raycast(ray,out var hit,game.FreightReach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return null;
            foreach(var item in items.Values)
                if(item.Shape==hit.collider)
                    for(int i=0;i<game.Freight.Capacity;i++) if(game.Freight[i]?.Id==item.Id) return game.Freight[i];
            return null;
        }

        // The case whose grip is within reach of the hook, on the deck or on a vehicle.
        internal Shipment Below(Vector3 hook) => Nearest(hook+Vector3.down*FreightCase.Hang,false,true,out _,out _);

        // The case that the hook would find if it came down here, however high it is.
        internal Shipment Under(Vector3 hook,out Pose place) => Nearest(hook+Vector3.down*FreightCase.Hang,false,false,out place,out _);

        // The height of what lies straight below a point, in ship axes.
        internal float Ground(Vector3 from)
        {
            if(!frame) return 0;
            float near=12;
            int n=Physics.RaycastNonAlloc(new Ray(frame.TransformPoint(from),-frame.up),below,near,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++) if(Solid(below[i].collider,null)) near=Min(near,below[i].distance);
            return from.y-near;
        }

        // Where a case on the hook would stand if it came straight down, and whether it can.
        internal bool Landing(Shipment job,Pose from,out Pose rest)
        {
            Physics.SyncTransforms();
            Nearest(from.position,true,false,out var bed,out int number);
            if(number>=0) { rest=bed; return true; }
            rest=new Pose(from.position,(Quaternion.FromToRotation(from.rotation*Vector3.up,Vector3.up)*from.rotation).normalized);
            if(!Fits(rest,job,out float drop) || drop>6) { rest.position.y=Ground(rest.position)+Feet; return false; }
            rest.position.y-=drop-.003f;
            items.TryGetValue(job.Id,out var item);
            return !Away(rest.position) && Fits(rest,job,out _) && (rest.position.z<ship.Aft.Sill.z || Stands(rest,item));
        }

        // The free bed of a vehicle that takes the case on the hook here.
        internal bool BedAt(Vector3 at,out int bed)
        {
            Nearest(at,true,true,out _,out bed);
            return bed>=0;
        }

        // The middle of the case or the bed that the crane hangs over. With a load,
        // that of a case below too, so that she can put one on the other.
        internal bool Centre(bool loaded,out Vector3 middle,out float turn)
        {
            (middle,turn)=(default,0);
            var crane=Crane;
            if(crane==null) return false;
            var found=Nearest(loaded ? crane.Case().position : crane.Hook,loaded,false,out var at,out int bed);
            if(found==null && bed<0)
            {
                if(loaded || Lift(crane.Hook,false,out at)==null) return false;
            }
            (middle,turn)=(at.position,at.rotation.eulerAngles.y);
            return true;
        }

        Shipment Nearest(Vector3 at,bool loaded,bool touching,out Pose place,out int bed)
        {
            Shipment found=null;
            int seat=-1;
            Pose best=default;
            float near=Expedition.CraneReach*Expedition.CraneReach, top=float.NegativeInfinity;
            void Offer(Shipment job,int number,in Pose p,float reach)
            {
                float up=at.y-p.position.y, off=new Vector2(at.x-p.position.x,at.z-p.position.z).sqrMagnitude;
                // Of two that stand on each other the upper one counts.
                if(off>=Expedition.CraneReach*Expedition.CraneReach || up<-.16f || touching && up>reach || p.position.y<top-.05f || p.position.y<top+.05f && off>=near) return;
                (near,top,found,seat,best)=(off,p.position.y,job,number,p);
            }
            var ledger=game?.Freight;
            for(int i=0;i<(ledger?.Capacity??0);i++)
                if(ledger[i] is { Stage:FreightStage.Secured } job && !(loaded && touching)) Offer(job,-1,job.Stand,.16f);
            if(ledger!=null)
                foreach(var b in game.Beds)
                    for(int k=0;b.Ship==game.CraneShip && k<b.Count;k++)
                    {
                        var job=ledger.StrappedTo(b.Number(k));
                        if(loaded ? job==null && b.Free(k) : job!=null && !job.Bridge && !job.Afield) Offer(job,b.Number(k),Aboard(b.Mount(k)),.38f);
                    }
            // The ring of a laden vehicle is not far from its cases. The nearer one counts.
            if(found!=null && !loaded && Lift(at+Vector3.up*FreightCase.Hang,false,out var ring)!=null &&
                new Vector2(at.x-ring.position.x,at.z-ring.position.z).sqrMagnitude<near) (found,seat,best)=(null,-1,default);
            (place,bed)=(best,seat);
            return found;
        }

        // In ship axes.
        Pose Aboard(Transform t) => new(frame.InverseTransformPoint(t.position),Quaternion.Inverse(frame.rotation)*t.rotation);

        // --- Hands and hook ---

        // Out of a pair of hands or off the hook, on the machine that decides.
        internal bool Put(Shipment job,int peer,Pose at)
        {
            if(job==null || !frame || !Within(at)) return false;
            Physics.SyncTransforms();
            at.rotation=at.rotation.normalized;
            if(job.Stage==FreightStage.Hoisted && BedAt(at.position,out int bed) && game.Manifest.Act(game,job.Slot,FreightAction.Strap,peer,bed)) return true;
            // The chain leans a little, the deck does not.
            var level=Quaternion.FromToRotation(at.rotation*Vector3.up,Vector3.up)*at.rotation;
            if(Vector3.Angle(at.rotation*Vector3.up,Vector3.up)<8) at.rotation=level;
            if(!Fits(at,job,out float drop)) return false;
            bool falls=drop>Touch || ship.Garage!=null && at.position.z<ship.Aft.Sill.z;
            if(!falls) at.position-=at.rotation*Vector3.up*(drop-.001f);
            if(!game.Manifest.Act(game,job.Slot,job.Stage==FreightStage.Hoisted ? FreightAction.Unhook : FreightAction.Secure,peer,-1,default,at)) return false;
            if(items.TryGetValue(job.Id,out var item)) item.Fresh=true;
            if(falls) dropping.Add(job.Id);
            check=0;
            return true;
        }

        // For the crane and for whoever stands here. A guest asks the captain.
        internal bool SetDown(Shipment job,Pose at) => job!=null && (game.Crew?.Visiting==true ?
            game.Crew.RequestFreight(job.Slot,job.Stage==FreightStage.Hoisted ? FreightAction.Unhook : FreightAction.Secure,0,at) : Put(job,game.FreightPeer,at));

        // Onto the hook, from the deck, from another case or from the bed of a vehicle.
        internal bool Take(Shipment job)
        {
            if(job==null || !frame) return false;
            var at=job.Stand;
            if(job.Stage==FreightStage.Strapped)
            {
                var mount=game.Mount(job.Bed);
                if(!mount) return false;
                at=Aboard(mount);
            }
            check=0;
            return game.Crew?.Visiting==true ? game.Crew.RequestFreight(job.Slot,FreightAction.Hook,job.Bed,at) :
                game.Manifest.Act(game,job.Slot,FreightAction.Hook,game.FreightPeer,-1,default,at);
        }

        void Remove()
        {
            // Her deck goes away under it.
            if(Hanging is { } hung && !hung.ToBerth()) hung.Return();
            foreach(var item in items.Values)
            {
                item.Strap?.Dispose();
                if(item.Root) item.Root.gameObject.SetActive(false);
            }
            items.Clear();
            if(frame)
            {
                frame.gameObject.SetActive(false);
                Object.Destroy(frame.gameObject);
            }
            cells?.Dispose();
            cells=null;
            if(Controller!=null && owner && own) left=Controller.Pose;
            eye?.Dispose();
            eye=null;
            pallet=null;
            shown=default;
            Controller?.Dispose();
            Controller=null;
            slings?.Dispose();
            slings=null;
            hooked=null;
            rig=null;
        }

        public void Dispose()
        {
            Solar=default;
            Unhook(Hanging);
            Remove();
            if(!owner) return;
            FreightCase.Dispose();
        }
    }

    public sealed partial class Expedition
    {
        public readonly ShipCargo Cargo=new();
        Pose freightStand;
        // How far the case in hand is turned against the way its carrier looks.
        float caseTurn;
        string turned;
        // With a case in hand that could be set down here. The controller turns it with the cross then.
        internal bool Stowing { get; private set; }
        Material likeness;
        MaterialPropertyBlock likely, unlikely;
        readonly Matrix4x4[] stand=new Matrix4x4[1];

        internal void Tell(string news) => Notify(news,3);
        internal void Clamp(bool shut) { if(sounds) sounds.Cargo(shut); }

        // The receiver of a vehicle aboard this ship.
        internal Transform Mount(int number)
        {
            int peer=Crew?.Visiting==true ? Crew.Me.Aboard : FreightPeer;
            foreach(var bed in Beds)
                for(int k=0;bed.Ship==peer && k<bed.Count;k++) if(bed.Number(k)==number) return bed.Mount(k);
            return null;
        }

        // A case that stands in the ship, for empty hands.
        bool AimStanding(Ray ray)
        {
            if(Freight.CarriedBy(FreightPeer)!=null || Cargo.Aim(ray) is not Shipment job) return false;
            focus=Use.Freight;
            bool full=Cells.Held!=null || Home.Carried!=null, hung=job.Stage==FreightStage.Hoisted;
            (freightSlot,freightAction)=(full || hung ? -1 : job.Slot,FreightAction.Release);
            Prompt=full ? Cells.Held!=null ? "Set down the fuel cell first" : "Stow the power cable first" : hung ? job.Contents+" hangs on the crane" :
                "E   Pick up "+Tag(job);
            if(freightSlot>=0) { OfferOre(job); OfferLash(job); }
            return true;
        }

        // A case that the sight line ends on and that a strap can hold.
        Shipment lashAimed;
        // The same for a vehicle. Only its captain lashes one, a guest sees it.
        Vehicle strapAimed;
        internal bool Lashing => lashAimed!=null || strapAimed!=null;
        const string Tie="     L   Lash down", Untie="     L   Undo the strap",
            NoStrap="     No strap in your pack. The ship printer makes them", Stowed="     Take a strap from the ship stores to lash it";
        string Offer(bool lashed) => lashed ? Untie : Pack.Store.Holds(Inventory.Tool.Strap)>0 ? Tie :
            Crew?.Visiting!=true && Stores.Holds(Inventory.Tool.Strap)>0 ? Stowed : NoStrap;
        bool FreeToLash => !Build.Active && Cutter?.Ready!=true;

        // After the prompt for hands. Only the captain simulates the support under the case
        // and checks it again on request.
        void OfferLash(Shipment job)
        {
            if(!FreeToLash || !Cargo.Lashable(job)) return;
            lashAimed=job;
            if(job.Lashed || Pack.Store.Holds(Inventory.Tool.Strap)>0)
                OfferAction(job.Lashed?Alternative.Unlash:Alternative.Lash,"Pick up case",job);
            Prompt+=Offer(job.Lashed);
        }

        void OfferLash(Vehicle vehicle)
        {
            if(Crew?.Visiting==true || !FreeToLash || !vehicle.Lashable || Cells.Held!=null || Freight.CarriedBy(FreightPeer)!=null) return;
            strapAimed=vehicle;
            Prompt+=Offer(vehicle.Lashed);
        }

        void Lash()
        {
            bool tie=!(strapAimed?.Lashed ?? lashAimed.Lashed), guest=Crew?.Visiting==true;
            if(tie && Pack.Store.Holds(Inventory.Tool.Strap)==0) { Refused(); return; }
            // A guest pays with the request. What is undone here comes back through Straps.
            if(tie && !guest) Pack.Store.Take(Inventory.Tool.Strap);
            if(strapAimed!=null) strapAimed.Lashed=tie;
            else
            {
                var action=tie ? FreightAction.Lash : FreightAction.Unlash;
                bool accepted=guest ? Crew.RequestFreight(lashAimed.Slot,action) : Manifest.Act(this,lashAimed.Slot,action,FreightPeer);
                if(!accepted)
                {
                    if(tie && !guest) Straps.Return();
                    Refused();
                    return;
                }
            }
            if(sounds) sounds.Cargo(true);
        }

        // The case in hand and the floor of the ship in front of it.
        bool AimDeck(Ray ray,Shipment held)
        {
            if(Outside || !Model || !Cargo.Stand(ray,caseTurn,out freightStand,out bool fits,held)) return false;
            Stowing=true;
            if(turned!=held.Id) (turned,caseTurn)=(held.Id,0);
            Likeness(freightStand,fits);
            focus=Use.Freight;
            (freightSlot,freightAction)=(fits ? held.Slot : -1,FreightAction.Secure);
            Prompt=fits ? $"E   Set down {Called(held)}     Wheel turn" : "No room for it here     Wheel turn";
            return true;
        }

        void TurnCase(Hands k)
        {
            if(!Stowing || k==null) return;
            float notch=Hands.Scroll;
            int step=notch>0 ? 1 : notch<0 ? -1 : k.TurnStep;
            if(step!=0) caseTurn=Mathf.Repeat(caseTurn+15*step,360);
        }

        void Likeness(Pose at,bool fits)
        {
            if(!SystemInfo.supportsInstancing) return;
            if(!likeness) likeness=new Material(Resources.Load<Shader>("HomeGhost")) { name="Case preview", enableInstancing=true };
            ref var block=ref fits ? ref likely : ref unlikely;
            if(block==null)
            {
                block=new MaterialPropertyBlock();
                block.SetVectorArray("_HomeRoom",new[]{new Vector4(fits?0:1,0,0,0)});
            }
            var look=new RenderParams(likeness) { matProps=block, shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows=false };
            stand[0]=Matrix4x4.TRS(at.position,at.rotation,Vector3.one);
            Graphics.RenderMeshInstanced(look,FreightCase.Likeness,0,stand,1);
        }

        // On the ground below a place beside the ship.
        internal Perch Ashore(in Pose at)
        {
            var spot=Perch.Capture(this,at.position,at.rotation);
            spot.Ground(LeftCases.Stoop);
            return spot;
        }

        internal void Spill(Shipment job,Vector3 at,Vector3 speed)
        {
            Fling(null,at,speed);
            var lost=new List<string>();
            Forfeit(job,lost);
            Mourn("CARGO LOST",lost);
        }
    }
}

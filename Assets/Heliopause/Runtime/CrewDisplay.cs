using System;
using System.Collections.Generic;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Ships belong to peers. People ride decks. Resolve every deck first so a
    // passenger and its pilot always use the same interpolated transform.
    internal sealed class CrewDisplay : IDisposable
    {
        readonly Expedition game;
        // One extra source of rest meshes for each other class of ship, loaded
        // once in a session. Keep the seat, controls and animated cabin fittings.
        // The pressure structure and the aft room belong to the vessel being visited.
        readonly Dictionary<ShipType,(KestrelModel model,KestrelDrives ports)> others=new();
        KestrelModel visited;
        Transform homeWalk;
        internal KestrelModel Deck => visited ? visited : game.Model;
        internal SternGate GuestRamp {get;private set;}
        readonly List<MeshRenderer> hidden=new();

        internal static KestrelDrives PrepareSource(KestrelModel model)
        {
            model.gameObject.SetActive(false);
            if(model.Rig!=null && !model.Works) KestrelHelm.PrepareGlass(model);
            return KestrelDrives.BuildPorts(model,model.transform);
        }

        internal KestrelModel Vessel(ShipType type)
        {
            // The old rig has no model of its own. Others see a Kestrel.
            if(type.Model==null) type=ShipType.Kestrel;
            if(!game.Model || game.Model.Type==type) return game.Model;
            if(others.TryGetValue(type,out var known)) return known.model;
            var model=KestrelModel.Load(game.Model.transform.parent,type);
            others[type]=(model,PrepareSource(model));
            homeWalk=game.Model.transform.parent.Find(KestrelWalk.StructureName);
            type.Walls.Build(model.transform);
            HullLevels.Install(game,model);
            return model;
        }

        internal void Board(CrewPilot captain)
        {
            // Even two of a class have independent ramp actuators. The parked
            // ship must resume exactly where its captain left it.
            HullForm.Board(captain?.Hull);
            game.CargoRamp?.Depart(game);
            GuestRamp?.Depart(game);
            // Two haulers share the leaves of the model on screen.
            if(captain?.Hull.Ramped==true && captain.Hull==game.Model.Type) GuestRamp??=new DrayRamp(game.Model.Rig);
            else if(GuestRamp!=null)
            {
                GuestRamp.Dispose();
                GuestRamp=null;
                if(game.CargoRamp is DrayRamp home) home.Pose(home.Progress,home.SlopeDegrees);
            }
            Visit(captain!=null && Vessel(captain.Hull) is var deck && deck!=game.Model ? deck : null);
        }

        // Null for the own deck and for another ship of the same class.
        void Visit(KestrelModel other,bool disposing=false)
        {
            if(visited==other) return;
            foreach(var renderer in hidden) if(renderer) renderer.forceRenderingOff=false;
            hidden.Clear();
            if(visited) visited.gameObject.SetActive(false);
            visited=other;
            if(other)
            {
                foreach(var part in game.Model.Parts)
                    Hide(part.Renderer);
                if(KestrelDrives.Ports(game,game.Model) is MeshRenderer ports) Hide(ports);
                other.gameObject.SetActive(true);
            }
            if(game.damage && game.damage.skin && game.damage.skin.TryGetComponent<LandingGear>(out var gear))
                gear.Visit(other);
            if(homeWalk) homeWalk.gameObject.SetActive(!other);
            if(game.avionics) game.avionics.UseVessel(Deck);
            if(!disposing)
            {
                game.weather.exhaust.UseVessel(Deck.Type,visited?others[Deck.Type].ports:null);
                game.weather.UseVessel(game,Deck);
            }
        }

        void Hide(MeshRenderer renderer)
        {
            if(renderer.forceRenderingOff) return;
            renderer.forceRenderingOff=true;
            hidden.Add(renderer);
        }

        readonly List<View> views=new();
        readonly Dictionary<int,View> byPeer=new();
        // Complete suits are for the nearest two and, at any distance, for anyone
        // on a line or adrift. The crowd solves walking and ordinary loads.
        // Seats and special grips still need a rig.
        const float Complete=14, Holding=45;
        // One solve of a rig asks the physics about 14 times, standing on flat
        // ground. Only the closest few get one in every frame. The others solve
        // less often and move in one piece in between, tool and all.
        internal const int Solved=8;
        readonly float[] closest=new float[Solved];
        float solving=float.PositiveInfinity;
        readonly Stack<CrewSuit> wardrobe=new();
        readonly Throng crowd;
        View first,second;
        CrewShip spareSwift;

        internal CrewDisplay(Expedition game)
        {
            this.game=game;
            if(game.Model) HullCrowd.For(game,game.Model);
            crowd=game.Throng=Throng.Create(game);
            // Build one inactive hull during host loading. The first visible
            // frame still sets the entire pose before activating it.
            if(game.Crew?.IsHost==true && game.Model && game.Model.Type==ShipType.Swift)
                spareSwift=new CrewShip(game,game.Model);
        }

        CrewShip TakeShip(KestrelModel model)
        {
            if(spareSwift==null || model!=game.Model) return new CrewShip(game,model);
            var ship=spareSwift;
            spareSwift=null;
            return ship;
        }

        CrewSuit Dress(int peer)
        {
            if(!wardrobe.TryPop(out var suit)) return new CrewSuit(game,peer);
            suit.Wear(peer);
            return suit;
        }

        // After every ship, person and vehicle has been placed.
        internal void Crowd(float dt)
        {
            if(crowd==null) return;
            crowd.Learn(game);
            foreach(var other in others.Values) crowd.LearnVessel(other.model);
            // The hose and the claw have moved the last arm by now.
            foreach(var view in views) view.Give(crowd);
            crowd.Draw(game.eyes,float.IsFinite(dt)?Mathf.Clamp(dt,0,.25f):0);
        }

        // Find the two nearest for the next frame. The person who is complete
        // now keeps the place unless somebody is clearly closer.
        void Rank()
        {
            View a=null, b=null;
            foreach(var view in views)
            {
                if(!(view.Range<Complete)) continue;
                if(a==null || view.Range<a.Range) { b=a; a=view; }
                else if(b==null || view.Range<b.Range) b=view;
            }
            first=a;
            second=b;
            Array.Fill(closest,float.PositiveInfinity);
            foreach(var view in views) if(view.Rigged) Near(closest,view.Range);
            solving=closest[^1];
        }

        // Keep the smallest ranges in order.
        static void Near(float[] closest,float range)
        {
            if(!(range<closest[^1])) return;
            int i=closest.Length-1;
            for(;i>0 && closest[i-1]>range;i--) closest[i]=closest[i-1];
            closest[i]=range;
        }

        // Solves per second, zero for every frame. A planted boot slides along with
        // the body until the next one, so whoever walks nearby is never left out.
        internal static float Rate(float range,float solving,float pace) =>
            range<=solving || range<1.5f ? 0 : !(pace>.1f) ? 15 : range<Complete ? 0 : 30;

        // Spread over the frames by the number of the pilot.
        internal static long Turn(double now,float rate,int peer) => (long)Math.Floor(now*rate+peer*.618);

        // Names follow the drawn body even when a crowd mesh replaces the suit.
        internal struct NameTag
        {
            internal Vector3 head;
            internal Vector2 at;
            internal float distance,aim;
            internal bool party;
            internal CrewPilot pilot;
        }
        readonly List<NameTag> names=new();
        // Names stand over friends this close. Farther off a look at them asks for it.
        internal const float NamesWithin=10, NamesLooked=60;
        int leader;

        internal List<NameTag> NearbyNames(float w,float h)
        {
            names.Clear();
            var eye=game.eyes.transform;
            foreach(var view in views)
            {
                if(!(view.Range<=NamesLooked) || view.Pilot.Away) continue;
                var point=view.Head;
                float distance=Vector3.Distance(point,eye.position);
                if(distance>NamesLooked) continue;
                var p=game.eyes.WorldToViewportPoint(point);
                if(p.z<=0 || p.x<.04f || p.x>.96f || p.y<.1f || p.y>.93f) continue;
                // The reticle can rest on the chest as well as the face.
                var chest=game.eyes.WorldToViewportPoint(point-eye.up*.65f);
                float dx=(p.x-.5f)*w,dy=Mathf.Max(0,Mathf.Max(.5f-p.y,chest.y-.5f))*h;
                float aim=dx*dx+dy*dy;
                bool party=view.Pilot.Leader==leader;
                // A fixed radius can cover two distant pilots even when looking between them.
                if(distance>NamesWithin)
                {
                    float radius=52*NamesWithin/distance;
                    if(aim>radius*radius) continue;
                }
                var label=game.eyes.WorldToViewportPoint(point+eye.up*.25f);
                names.Add(new NameTag { head=point,at=new Vector2(label.x*w,(1-label.y)*h),
                    distance=distance,aim=aim,party=party,pilot=view.Pilot });
            }
            names.Sort((a,b)=>{
                int order=a.distance.CompareTo(b.distance);
                return order!=0?order:a.pilot.Peer.CompareTo(b.pilot.Peer);
            });
            return names;
        }

        View Find(int peer) => byPeer.TryGetValue(peer,out var view) ? view : null;

        internal bool DeckPose(int peer,out Vector3 position,out Quaternion rotation)
        {
            var view=Find(peer);
            position=view?.position??Vector3.zero;
            rotation=view?.rotation??Quaternion.identity;
            return view?.visible==true;
        }

        internal SternGate Ramp(int peer) => Find(peer) is View view ? view.Stern(game) : null;

        void Track(CrewPilot pilot)
        {
            var view=Find(pilot.Peer);
            if(view==null)
            {
                view=new View(pilot.Peer);
                views.Add(view);
                byPeer.Add(view.Peer,view);
            }
            view.Pilot=pilot;
        }

        internal void Tick(CrewPilot[] pilots,CrewPilot me,float dt)
        {
            if(me==null || pilots==null) { Dispose(); return; }
            foreach(var view in views) view.Pilot=null;
            leader=me.Leader;
            Track(me);
            foreach(var p in pilots)
                if(p!=null && p.Peer>=0 && p.Peer!=me.Peer) Track(p);
            for(int i=views.Count-1;i>=0;i--)
            {
                if(views[i].Pilot!=null) continue;
                views[i].Dispose();
                byPeer.Remove(views[i].Peer);
                views.RemoveAt(i);
            }

            dt=float.IsFinite(dt)?Mathf.Clamp(dt,0,.25f):0;
            float blend=1-Mathf.Exp(-18*dt);
            var origin=Find(me.Aboard);
            var observer=game.Crew.Berth;
            foreach(var view in views) view.Deck(this,origin,observer,dt);
            Wrecks(dt);
            foreach(var view in views)
                view.Person(this,view.Peer==me.Peer?null:Find(view.Pilot.Aboard),observer,dt,blend);
            crowd?.Work(dt);
            foreach(var view in views) view.PlaceMount(this);
            Rank();
        }

        // Soil would fill the cabin of a neighbour's wreck, seen through its glass.
        // Keep it out of the nearest one. Earth rides up on its deck and falls off,
        // which goes on for a while after it is out of the ground.
        View muddy;
        void Wrecks(float dt)
        {
            View wreck=null;
            float nearest=120;
            if(ImpactField.Count>0 && !game.InOrbit)
                foreach(var view in views)
                {
                    float range=(view.position-game.eyes.transform.position).magnitude;
                    if(!view.Moored || range>=nearest || !game.Local.Sunk(game.Rotation,HullForm.Of(view.Pilot.Hull),view.position,view.rotation)) continue;
                    nearest=range;
                    wreck=view;
                }
            if(wreck!=null) HullForm.Of(wreck.Pilot.Hull).ShowNeighbour(wreck.position,wreck.rotation);
            else HullForm.HideNeighbour();
            if(wreck!=null || !views.Contains(muddy)) muddy=wreck;
            if(muddy!=null && !game.weather.Crash.Neighbour(game,HullForm.Of(muddy.Pilot.Hull),muddy.position,muddy.rotation,
                muddy.Pilot.Frame.Velocity,muddy==wreck,dt)) muddy=null;
        }

        public void Dispose()
        {
            HullForm.HideNeighbour();
            foreach(var view in views) view.Dispose();
            views.Clear();
            byPeer.Clear();
            first=second=null;
            spareSwift?.Dispose();
            spareSwift=null;
            while(wardrobe.TryPop(out var spare)) spare.Dispose();
            if(game.Throng==crowd) game.Throng=null;
            crowd?.Dispose();
            HullForm.Board(null);
            Visit(null,true);
            GuestRamp?.Dispose();
            GuestRamp=null;
            foreach(var (model,ports) in others.Values)
            {
                ports.Dispose();
                if(model) UnityEngine.Object.Destroy(model.gameObject);
            }
        }

        sealed class View : IDisposable
        {
            internal readonly int Peer;
            internal CrewPilot Pilot;
            CrewShip ship;
            CrewSuit suit;
            CrewMount mount;
            bool climbing;
            LadderLoad back;
            Shipment freight;
            FuelCell battery;
            Tool strapped;
            bool outside;

            internal void PlaceMount(CrewDisplay display)
            {
                if(mount==null && !climbing) return;
                var spine=display.crowd.Mount(Peer,mount,outside?display.game.Crew.Get<CrewTracks>():null);
                if(climbing && (freight!=null || battery!=null || Inventory.NeedsStrap(strapped)))
                {
                    back??=new LadderLoad();
                    back.Show(display.game,null,freight,battery,strapped,true,0,gripping:true,carriedSpine:spine);
                }
                else back?.Reset();
            }

            void Release()
            {
                climbing=false;
                freight=null;
                battery=null;
                back?.Dispose();
                back=null;
                mount?.Dispose();
                mount=null;
            }

            // SuitRig rotates the helmet about a neck 1.40 m above its pivot.
            // Use CrewSuit.Show's head heights on both sides of a detail change.
            internal Vector3 Head => drawn+heading*Vector3.up*(seated?1.32f:Pilot.Frame.Crouched?1.11f:1.60f);
            VisorHinge glass;
            internal float Range { get; private set; }=float.PositiveInfinity;
            internal bool Rigged => suit!=null;
            // The turn of the last solve, and the time since then.
            long solve;
            float owed, waveAge;
            bool waving;
            readonly CrewMotion replay=new();
            internal Vector3 position;
            internal Quaternion rotation;
            internal bool visible;
            internal bool Moored => external && !Pilot.Frame.Orbit && !Pilot.Frame.Afloat;
            // Smoothed in whatever the feet belong to, a deck or the ground.
            Vector3 feet, walking;
            Quaternion facing;
            readonly CrewPath steps=new();
            readonly Rungway way=new();
            // As drawn, in the observer's frame.
            Vector3 drawn, pace;
            Quaternion heading=Quaternion.identity;
            int aboard=-1;
            bool external, seated, grounded, insideBody;

            internal View(int peer) => Peer=peer;
            internal SternGate Stern(Expedition game) => external?ship?.Stern:game.ObservedRamp;

            internal void Deck(CrewDisplay display,View origin,in CrewFrame observer,float dt)
            {
                ref var frame=ref Pilot.Frame;
                if(origin==null || origin==this || frame.Lost ||
                    !CrewCoordinates.Drawn(observer,frame,out position,out rotation))
                {
                    visible=origin==this && !frame.Lost;
                    external=false;
                    position=Vector3.zero;
                    rotation=Quaternion.identity;
                    ship?.Hide();
                    return;
                }
                bool begins=!external;
                external=visible=true;
                var game=display.game;
                // Out of sight. The place still counts for whoever came in it.
                if((game.eyes.transform.position-position).sqrMagnitude>CrewInterest.Sight*CrewInterest.Sight) { ship?.Hide(); return; }
                // Replay in the captain's planetary frame. Apply the observer's
                // latest pose only once so the deck and everyone on it turn together.
                var motion=replay.Sample(frame,Time.unscaledTimeAsDouble,begins,true);
                if(CrewCoordinates.Drawn(observer,motion,out var p,out var q))
                {
                    position=p;
                    rotation=q;
                }
                else motion=frame;
                var model=display.Vessel(Pilot.Hull);
                ship??=display.TakeShip(model);
                var damage=game.Crew.Get<CrewDamage>()?.For(Peer);
                if(model) ship.Simplify(display.crowd,Peer,position,rotation,model.Type,motion.Gear);
                ship.Show(position,rotation,motion.Gear,motion.Door,motion.Drive,dt,motion.Lights,
                    motion.Ramp,motion.RampPitch,motion.RampExtension,damage?.LostGear??0);
                ship.Aft(Peer,motion,Peer==game.Crew.LocalPeer?game.Manifest:Pilot.Mirror,dt,damage);
                game.Crew.Get<CrewTracks>()?.Ship(Peer,position,rotation,model,motion,ship);
            }

            // Someone on a deck moves with it. Someone on the ground does not,
            // even while the ship beside them rocks, or after it has gone.
            internal void Person(CrewDisplay display,View deck,in CrewFrame observer,float dt,float blend)
            {
                var game=display.game;
                ref var frame=ref Pilot.Frame;
                Vector3 target=default;
                Quaternion turn=default;
                bool ground=frame.Grounded;
                bool placed=deck!=null && (ground ? CrewCoordinates.Relative(observer,frame.Spot,out target,out turn) :
                    deck.visible && frame.Deck==deck.Peer);
                if(placed && !ground)
                {
                    target=deck.position+deck.rotation*frame.Feet;
                    turn=deck.rotation;
                }
                if(!placed || game.Feet==null || game.Crew.Get<CrewTrikes>()?.Riding(Peer)==true ||
                    (game.eyes.transform.position-target).sqrMagnitude>350*350)
                {
                    Release();
                    Return(display);
                    Range=float.PositiveInfinity;
                    aboard=-1;
                    return;
                }
                // Anchor the gloves at the sampled lip before smoothing the feet.
                var hands=frame.Hands;
                if(hands.Clasp!=0)
                {
                    var pose=turn*(ground?frame.Heading:frame.Facing);
                    hands.Centre=target+pose*hands.Centre;
                    hands.Palm=pose*hands.Palm;
                }
                // Board, return and seat changes are discrete. Interpolating
                // between their deck coordinates would walk through bulkheads.
                bool home=game.Crew.ChairPose(Pilot,out var floor,out var chairFacing);
                bool snap=aboard!=frame.Deck || seated || frame.Seated || home;
                // Stepping off the treads changes what the feet belong to, not
                // where they are. Carry the drawn position across.
                if(!snap && ground!=grounded)
                {
                    if(ground)
                    {
                        steps.Begin(frame.Epoch,frame.Spot,frame.Stride,frame.Heading.normalized,Time.unscaledTimeAsDouble,
                            Place.Of(observer).Tread(observer.Rotation*drawn),(observer.Rotation*heading).normalized);
                    }
                    else
                    {
                        var back=Quaternion.Inverse(deck.rotation);
                        feet=back*(drawn-deck.position);
                        facing=(back*heading).normalized;
                        walking=back*pace;
                    }
                }
                grounded=ground;
                aboard=frame.Deck;
                seated=frame.Seated || home;
                if(ground)
                {
                    if(snap) steps.Clear();
                    var spot=frame.Spot;
                    walking=frame.Stride;
                    facing=frame.Heading.normalized;
                    steps.Sample(frame.Epoch,ref spot,ref walking,ref facing,walking.sqrMagnitude<1e-4f,Time.unscaledTimeAsDouble,true);
                    // A guess follows the ground instead of the last slope.
                    if(steps.Gliding)
                        spot=new Place(spot.World,spot.East,spot.North,frame.Spot.Level+OceanWorld.Height(spot.East,spot.North)-OceanWorld.Height(frame.Spot.East,frame.Spot.North));
                    if(!CrewCoordinates.Relative(observer,spot,out drawn,out turn)) drawn=target;
                }
                else
                {
                    snap|=(feet-frame.Feet).sqrMagnitude>4;
                    float t=snap?1:blend;
                    feet=Vector3.Lerp(feet,frame.Feet,t);
                    walking=Vector3.Lerp(walking,frame.Walking,t);
                    facing=snap?frame.Facing.normalized:Quaternion.Slerp(facing,frame.Facing.normalized,t);
                    // The drawn ramp hangs lower than the one that carries them.
                    drawn=deck.position+deck.rotation*(feet-Vector3.up*(deck.Stern(game)?.Drop(feet)??0));
                }
                heading=turn*facing;
                pace=turn*walking;
                if(home)
                {
                    drawn=floor;
                    heading=chairFacing;
                    pace=Vector3.zero;
                }
                Shipment carried=null;
                foreach(var job in deck.Pilot.Freight)
                    if(job.Carrier==Peer && job.Stage==FreightStage.Carried) { carried=job; break; }
                var cell=seated || carried!=null?null:game.Cells.Ledger.Held(Peer);
                // It is still on its rails until the drawer lets go.
                if(cell!=null && game.Cells.Releasing(cell.Id)) cell=null;
                float range=(game.eyes.transform.position-drawn-heading*Vector3.up).magnitude;
                Range=suit!=null?range*.8f:range;
                var gear=game.Crew.Get<CrewGear>()?.For(Peer)??default;
                bool busy=hands.Clasp!=0 || carried!=null || cell!=null || gear.OnBack || gear.Held!=Inventory.Tool.None;
                var touch=default(CrewTouch.Reach);
                busy|=!seated && game.Crew.Get<CrewTouch>()?.Seen(Peer,deck.Peer,deck.position,deck.rotation,out touch)==true;
                bool line=frame.Floating || frame.Rail!=0;
                var plant=frame.Outside && !seated && !line && (touch.Raised<=0 || touch.Left)
                    ? CrewSuit.SedgeFor(game,Peer) : default;
                busy|=plant.field!=null;
                // On a ladder the arms and legs belong to its rungs.
                var rungs=ground || seated || line ? null : Rungway.Under(deck.Pilot.Hull,deck.external?deck.ship?.Ladder:game.steps.Ladder,
                    Quaternion.Inverse(deck.rotation)*(drawn-deck.position),way);
                var outfit=game.Crew.Get<CrewGear>()?.Worn(Peer)??Outfit.Field;
                // Bodies pass through each other, so nobody can block a door. Whoever
                // stands where the eye is goes unseen, not seen from within.
                var inside=Quaternion.Inverse(heading)*(game.eyes.transform.position-drawn);
                float girth=insideBody ? .36f : .30f;
                insideBody=!seated && inside.y is >0 and <1.95f && inside.x*inside.x+inside.z*inside.z<girth*girth;
                bool detailed=display.crowd?.ReadyToWalk(outfit)!=true || seated || line ||
                    this==display.first || this==display.second;
                bool ladder=rungs!=null && !insideBody && !detailed && outfit==Outfit.Field && display.crowd.CanClimb;
                detailed|=rungs!=null && !ladder;
                bool load=carried!=null || cell!=null;
                var item=load?Tool.None:gear.Held;
                bool worker=!ladder && !insideBody && !detailed && busy && range<Holding && display.crowd.Takes && outfit==Outfit.Field &&
                    (load || item!=Tool.None && item!=Tool.Canister) && hands.Clasp==0 && !gear.OnBack &&
                    touch.Raised<=0 && !plant.field && game.Crew.Get<CrewCrane>()?.Holds(Peer)!=true &&
                    (!frame.Outside || game.Waters.Depth(drawn)<=0);
                // Start once on the leading edge. Even a stale snapshot cannot
                // leave an arm raised, and the clock survives suit pooling.
                if(hands.Wave && !waving) waveAge=0;
                waving=hands.Wave;
                if(waving) waveAge+=dt;
                bool wave=waving && waveAge<CrewSuit.WaveSeconds && range<Holding && !busy &&
                    !seated && !line && rungs==null && game.Crew.Get<CrewCrane>()?.Holds(Peer)!=true;
                bool whole=detailed || wave || !ladder && busy && range<Holding && !worker;
                float behind=ground ? Mathf.Max(0,Vector3.Dot(target-drawn,heading*Vector3.forward)) : 0;
                glass.Step(dt,game.Crew.Get<CrewGear>()?.Sealed(Peer)!=false);
                if(!seated && !frame.Floating) display.crowd?.Walk(Peer,Peer,drawn,heading,pace,frame.Pitch,frame.Crouched,grounded,frame.Outside && !game.InOrbit,!whole && !insideBody,glass.Shut,
                    outfit,facing,snap?null:suit);
                if(ladder)
                {
                    mount?.Dispose();
                    mount=null;
                    climbing=true;
                    outside=frame.Outside;
                    (freight,battery,strapped)=(carried,cell,gear.Equipped);
                    display.crowd.Climb(Peer,rungs,Quaternion.Inverse(deck.rotation)*(drawn-deck.position),deck.rotation);
                    Return(display);
                    return;
                }
                var raise=mount?.Raise??default;
                if(climbing || !worker || mount!=null && !mount.Matches(item,cell!=null)) Release();
                if(!whole || insideBody)
                {
                    if(worker)
                    {
                        outside=frame.Outside;
                        var mode=item==Tool.Grip?gear.Mode:default;
                        mount??=new CrewMount(game,Peer,item,mode,cell!=null,snap?null:suit);
                        mount.Prepare(display.crowd,dt,mode,gear.Fit,gear.Scoped,hands.Tuck,behind,carried,cell,
                            item==Tool.Lamp && gear[gear.Selected]==Tool.Lamp && gear.Pack[gear.Selected].LampOn);
                    }
                    Return(display);
                    return;
                }
                if(suit==null)
                {
                    suit=display.Dress(Peer);
                    if(!seated && !snap && display.crowd?.Gait(Peer,out var stride)==true) suit.Adopt(stride,raise);
                }
                // A line has hands and a hull of its own. At home in the cabin the
                // dome shows the room, which only a complete suit does.
                shared=!line && this!=display.first && this!=display.second && (!seated || deck.external);
                // Hands on an edge, a rung, a line or a plate stay where those are.
                float rate=wave || seated || line || rungs!=null || hands.Clasp!=0 || touch.Raised>0 ? 0 : Rate(Range,display.solving,pace.magnitude);
                long turned=Turn(Time.unscaledTimeAsDouble,rate,Peer);
                owed+=dt;
                if(rate>0 && turned==solve && suit.Ease(drawn,heading,frame.Pitch))
                {
                    if(frame.Outside) game.Crew.Get<CrewTracks>()?.Walker(Peer,suit,frame.Crouched);
                    Hold(game,dt);
                    return;
                }
                solve=turned;
                ref var ship=ref deck.Pilot.Frame;
                suit.Show(drawn,heading,frame.Pitch,pace,seated,frame.Crouched,owed,feet,deck.external,new CrewSuit.Tie {
                    Hands=hands, Behind=behind, WaveAge=wave?waveAge:0,
                    HomeChair=home, Floating=frame.Floating, Hauling=frame.Hauling && carried==null && cell==null, Gripping=frame.Gripping, Outside=frame.Outside, Rail=(Lifeline.Rail)frame.Rail, Line=frame.Line,
                    Ship=deck.Pilot.Hull, Gate=ship.RampProgress, Tower=TurnstonePlan.Raised(game.Crew,deck.Pilot), Deck=deck.position, Turn=deck.rotation,
                    SwiftLift=seated && deck.external ? deck.ship?.SwiftLift : null,
                    Rungs=rungs, Plating=deck.external?null:game.weather.Contact },frame.Outside,glass.Shut,facing,touch);
                if(frame.Outside && !seated) game.Crew.Get<CrewTracks>()?.Walker(Peer,suit,frame.Crouched);
                suit.CarryLoad(seated?null:carried,cell,!seated && (gear.OnBack || rungs!=null),gear.Equipped,plant);
                owed=0;
                Hold(game,dt);
            }

            void Hold(Expedition game,float dt)
            {
                if(suit.Can is { } can) game.Crew.Get<CrewHose>()?.Fill(Peer,can,dt);
                if(suit.Hose is { } hose) game.Crew.Get<CrewHose>()?.Hold(Peer,hose);
                else if(suit.Miner is { } miner) game.Crew.Get<CrewHose>()?.Hold(Peer,miner);
            }

            bool shared;
            internal void Give(Throng crowd)
            {
                suit?.Give(crowd,shared);
                mount?.Give(crowd);
            }

            void Return(CrewDisplay display)
            {
                if(suit==null) return;
                suit.Hide();
                owed=0;
                display.wardrobe.Push(suit);
                suit=null;
            }

            public void Dispose()
            {
                Release();
                suit?.Dispose();
                ship?.Dispose();
            }
        }
    }
}

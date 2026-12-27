using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Ships belong to peers. People ride decks. Resolve every deck first so a
    // passenger and its pilot always use the same interpolated transform.
    internal sealed class CrewDisplay : IDisposable
    {
        readonly Expedition game;
        // Load at most one extra source of rest meshes for the whole session.
        // Keep the seat, controls and animated cabin fittings. The pressure
        // structure and the aft room belong to the vessel being visited.
        KestrelModel alternate;
        KestrelDrives alternatePorts;
        Transform homeWalk;
        internal KestrelModel Deck => alternate && alternate.gameObject.activeSelf ? alternate : game.Model;
        internal CargoRamp GuestRamp {get;private set;}
        readonly List<MeshRenderer> hidden=new();

        bool Swapped(KestrelModel.Part part) =>
            part.Path is "Kestrel/Upper aeroshell" or "Kestrel/Lower monocoque" ||
            game.Model.Replaces(part) || alternate.Replaces(part);

        KestrelModel Vessel(bool sounder)
        {
            if(!game.Model || game.Model.IsSounder==sounder) return game.Model;
            if(alternate) return alternate;
            alternate=KestrelModel.Load(game.Model.transform.parent,sounder);
            alternate.gameObject.SetActive(false);
            foreach(var part in alternate.Parts)
                if(!Swapped(part)) part.Renderer.enabled=false;
            alternatePorts=KestrelDrives.BuildPorts(alternate,alternate.transform);
            homeWalk=game.Model.transform.parent.Find(KestrelWalk.StructureName);
            KestrelWalk.Build(alternate.transform,sounder);
            return alternate;
        }

        internal void Board(CrewPilot captain)
        {
            // Even two Sounders have independent ramp actuators. The parked
            // ship must resume exactly where its captain left it.
            if(game.CargoRamp!=null) game.CargoRamp.Root.gameObject.SetActive(captain==null);
            if(captain?.Sounder==true) GuestRamp??=new CargoRamp(game.weather.transform);
            else if(GuestRamp!=null)
            {
                GuestRamp.Root.gameObject.SetActive(false);
                GuestRamp.Dispose();
                GuestRamp=null;
            }
            Visit(captain!=null && Vessel(captain.Sounder)!=game.Model);
        }

        void Visit(bool otherClass,bool disposing=false)
        {
            if(!alternate || alternate.gameObject.activeSelf==otherClass) return;
            if(otherClass)
            {
                foreach(var part in game.Model.Parts)
                    if(Swapped(part)) Hide(part.Renderer);
                Hide(game.weather.exhaust.transform.Find("Ceramic control ports").GetComponent<MeshRenderer>());
            }
            else
            {
                foreach(var renderer in hidden) if(renderer) renderer.forceRenderingOff=false;
                hidden.Clear();
            }
            if(homeWalk) homeWalk.gameObject.SetActive(!otherClass);
            alternate.gameObject.SetActive(otherClass);
            if(!disposing)
            {
                var deck=otherClass?alternate:game.Model;
                game.weather.exhaust.UseControlPorts(deck.IsSounder);
                game.weather.UseVessel(game,deck);
                game.Bay.UseVessel(deck.IsSounder);
            }
        }

        void Hide(MeshRenderer renderer)
        {
            if(renderer.forceRenderingOff) return;
            renderer.forceRenderingOff=true;
            hidden.Add(renderer);
        }

        readonly List<View> views=new(CrewCoordinates.Capacity);

        internal CrewDisplay(Expedition game) => this.game=game;

        View Find(int peer)
        {
            foreach(var view in views) if(view.Peer==peer) return view;
            return null;
        }

        internal bool DeckPose(int peer,out Vector3 position,out Quaternion rotation)
        {
            var view=Find(peer);
            position=view?.position??Vector3.zero;
            rotation=view?.rotation??Quaternion.identity;
            return view?.visible==true;
        }

        void Track(CrewPilot pilot)
        {
            var view=Find(pilot.Peer);
            if(view==null)
            {
                view=new View(pilot.Peer);
                views.Add(view);
            }
            view.Pilot=pilot;
        }

        internal void Tick(CrewPilot[] pilots,CrewPilot me,float dt)
        {
            if(me==null || pilots==null) { Dispose(); return; }
            foreach(var view in views) view.Pilot=null;
            Track(me);
            foreach(var p in pilots)
                if(p!=null && p.Peer>=0 && p.Peer!=me.Peer) Track(p);
            for(int i=views.Count-1;i>=0;i--)
            {
                if(views[i].Pilot!=null) continue;
                views[i].Dispose();
                views.RemoveAt(i);
            }

            dt=float.IsFinite(dt)?Mathf.Clamp(dt,0,.25f):0;
            float blend=1-Mathf.Exp(-18*dt);
            var origin=Find(me.Aboard);
            var observer=game.Crew.Berth;
            foreach(var view in views) view.Deck(this,origin,observer,dt);
            foreach(var view in views)
                view.Person(game,view.Peer==me.Peer?null:Find(view.Pilot.Aboard),observer,dt,blend);
        }

        public void Dispose()
        {
            foreach(var view in views) view.Dispose();
            views.Clear();
            Visit(false,true);
            GuestRamp?.Dispose();
            GuestRamp=null;
            alternatePorts?.Dispose();
            if(alternate) UnityEngine.Object.Destroy(alternate.gameObject);
        }

        sealed class View : IDisposable
        {
            internal readonly int Peer;
            internal CrewPilot Pilot;
            CrewShip ship;
            CrewSuit suit;
            CrewMotion replay;
            internal Vector3 position;
            internal Quaternion rotation;
            internal bool visible;
            // Smoothed in whatever the feet belong to, a deck or the ground.
            Vector3 feet, walking;
            Quaternion facing;
            Place spot;
            // As drawn, in the observer's frame.
            Vector3 drawn, pace;
            Quaternion heading=Quaternion.identity;
            int aboard=-1;
            bool external, seated, grounded;

            internal View(int peer) => Peer=peer;

            internal void Deck(CrewDisplay display,View origin,in CrewFrame observer,float dt)
            {
                ref var frame=ref Pilot.Frame;
                if(origin==null || origin==this || frame.Lost ||
                    !CrewCoordinates.Relative(observer,frame,out position,out rotation))
                {
                    visible=origin==this && !frame.Lost;
                    external=false;
                    position=Vector3.zero;
                    rotation=Quaternion.identity;
                    ship?.Hide();
                    return;
                }
                // Replay in the captain's planetary frame. Apply the observer's
                // latest pose only once so the deck and everyone on it turn together.
                var motion=replay.Sample(frame,Time.unscaledTimeAsDouble,!external);
                if(CrewCoordinates.Relative(observer,motion,out var p,out var q))
                {
                    position=p;
                    rotation=q;
                }
                else motion=frame;
                external=visible=true;
                var game=display.game;
                var model=display.Vessel(Pilot.Sounder);
                ship??=new CrewShip(game,model);
                var damage=game.Crew.Get<CrewDamage>()?.For(Peer);
                ship.Show(position,rotation,motion.Gear,motion.Door,motion.Drive,dt,motion.Lights,
                    motion.Ramp,motion.RampPitch,motion.RampExtension,damage?.LostGear??0,motion.RampBlocked);
                ship.Aft(Peer,motion,Peer==game.Crew.LocalPeer?game.Manifest:Pilot.Mirror,dt,damage);
                game.Crew.Get<CrewTracks>()?.Ship(Peer,position,rotation,model,motion,ship);
            }

            // Someone on a deck moves with it. Someone on the ground does not,
            // even while the ship beside them rocks, or after it has gone.
            internal void Person(Expedition game,View deck,in CrewFrame observer,float dt,float blend)
            {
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
                    suit?.Hide();
                    aboard=-1;
                    return;
                }
                // Board, return and seat changes are discrete. Interpolating
                // between their deck coordinates would walk through bulkheads.
                bool snap=aboard!=frame.Deck || seated || frame.Seated;
                // Stepping off the treads changes what the feet belong to, not
                // where they are. Carry the drawn position across.
                if(!snap && ground!=grounded)
                {
                    if(ground)
                    {
                        spot=Place.Of(observer).Tread(observer.Rotation*drawn);
                        facing=(observer.Rotation*heading).normalized;
                        walking=observer.Rotation*pace;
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
                seated=frame.Seated;
                if(ground)
                {
                    var step=Vector3.zero;
                    snap|=!CrewCoordinates.Translate(spot,frame.Spot,out step,out _) || step.sqrMagnitude>4;
                    spot=snap ? frame.Spot : spot.Offset(step*blend);
                    walking=snap ? frame.Stride : Vector3.Lerp(walking,frame.Stride,blend);
                    facing=snap ? frame.Heading.normalized : Quaternion.Slerp(facing,frame.Heading.normalized,blend);
                    if(!CrewCoordinates.Relative(observer,spot,out drawn,out turn)) drawn=target;
                }
                else
                {
                    snap|=(feet-frame.Feet).sqrMagnitude>4;
                    float t=snap?1:blend;
                    feet=Vector3.Lerp(feet,frame.Feet,t);
                    walking=Vector3.Lerp(walking,frame.Walking,t);
                    facing=snap?frame.Facing.normalized:Quaternion.Slerp(facing,frame.Facing.normalized,t);
                    drawn=deck.position+deck.rotation*feet;
                }
                heading=turn*facing;
                pace=turn*walking;
                suit??=new CrewSuit(game,Peer);
                suit.Show(drawn,heading,frame.Pitch,pace,seated,frame.Crouched,dt,feet,deck.external);
                if(frame.Outside && !seated) game.Crew.Get<CrewTracks>()?.Walker(Peer,suit,frame.Crouched);
                Shipment carried=null;
                foreach(var job in deck.Pilot.Freight)
                    if(job.Carrier==Peer && job.Stage==FreightStage.Carried) { carried=job; break; }
                suit.Carry(seated?null:carried);
                var cell=seated || carried!=null?null:game.Cells.Ledger.Held(Peer);
                // It is still on its rails until the drawer lets go.
                suit.Haul(cell!=null && game.Cells.Releasing(cell.Id)?null:cell);
            }

            public void Dispose()
            {
                suit?.Hide();
                suit?.Dispose();
                ship?.Dispose();
            }
        }
    }
}

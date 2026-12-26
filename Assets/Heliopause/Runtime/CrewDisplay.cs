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
        // Boarding another class reuses our moving cabin rig and replaces just
        // the two exterior skins and their extra walking surfaces.
        KestrelModel alternate;
        KestrelDrives alternatePorts;
        Transform extraWalk;
        readonly List<MeshRenderer> hidden=new();

        static bool Shell(KestrelModel.Part part) =>
            part.Path is "Kestrel/Upper aeroshell" or "Kestrel/Lower monocoque";

        KestrelModel Vessel(bool sounder)
        {
            if(!game.Model || game.Model.IsSounder==sounder) return game.Model;
            if(alternate) return alternate;
            alternate=KestrelModel.Load(game.Model.transform.parent,sounder);
            alternate.gameObject.SetActive(false);
            foreach(var part in alternate.Parts)
                if(!Shell(part)) part.Renderer.enabled=false;
            alternatePorts=KestrelDrives.BuildPorts(alternate,alternate.transform);
            if(sounder) Sounder.BuildWalk(alternate.transform);
            else extraWalk=game.Model.transform.parent.Find(KestrelWalk.StructureName+"/Sounder hull");
            return alternate;
        }

        void Visit(bool otherClass)
        {
            if(!alternate || alternate.gameObject.activeSelf==otherClass) return;
            if(otherClass)
            {
                foreach(var part in game.Model.Parts)
                    if(Shell(part)) Hide(part.Renderer);
                Hide(game.weather.exhaust.transform.Find("Ceramic control ports").GetComponent<MeshRenderer>());
            }
            else
            {
                foreach(var renderer in hidden) if(renderer) renderer.forceRenderingOff=false;
                hidden.Clear();
            }
            if(extraWalk) extraWalk.gameObject.SetActive(!otherClass);
            if(game && game.weather && game.weather.exhaust)
                game.weather.exhaust.UseControlPorts(otherClass?alternate.IsSounder:game.Model.IsSounder);
            alternate.gameObject.SetActive(otherClass);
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
            var observer=me.Aboard==me.Peer?me.Frame:game.ObserverShip;
            if(origin!=null && game.Model)
                Visit(Vessel(origin.Pilot.Sounder)!=game.Model);
            foreach(var view in views) view.Deck(this,origin,observer,dt,blend);
            foreach(var view in views)
                view.Person(game,view.Peer==me.Peer?null:Find(view.Pilot.Aboard),dt,blend);
        }

        public void Dispose()
        {
            foreach(var view in views) view.Dispose();
            views.Clear();
            Visit(false);
            alternatePorts?.Dispose();
            if(alternate) UnityEngine.Object.Destroy(alternate.gameObject);
        }

        sealed class View : IDisposable
        {
            internal readonly int Peer;
            internal CrewPilot Pilot;
            CrewShip ship;
            CrewSuit suit;
            CrewFrame motion;
            Vector3 position, feet, walking;
            Quaternion rotation, facing;
            int aboard=-1;
            bool visible, external, seated;

            internal View(int peer) => Peer=peer;

            internal void Deck(CrewDisplay display,View origin,in CrewFrame observer,float dt,float blend)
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
                // Smooth the sender's motion before applying the observer's
                // current rotation. Turning our own deck must cause no lag.
                var last=motion;
                motion=frame;
                if(external && CrewCoordinates.Distance(last,frame)<120)
                {
                    motion.Latitude=last.Latitude+(frame.Latitude-last.Latitude)*blend;
                    motion.Longitude=last.Longitude+Math.IEEERemainder(frame.Longitude-last.Longitude,2*Math.PI)*blend;
                    motion.Altitude=last.Altitude+(frame.Altitude-last.Altitude)*blend;
                    motion.Rotation=Quaternion.Slerp(last.Rotation,frame.Rotation,blend);
                    motion.Door=Mathf.Lerp(last.Door,frame.Door,blend);
                    motion.Ramp=Mathf.Lerp(last.Ramp,frame.Ramp,blend);
                    motion.Drive=Mathf.Lerp(last.Drive,frame.Drive,blend);
                    if(!CrewCoordinates.Relative(observer,motion,out var p,out var q))
                        motion=frame;
                    else { position=p; rotation=q; }
                }
                external=visible=true;
                ship??=new CrewShip(display.game,display.Vessel(Pilot.Sounder));
                ship.Show(position,rotation,frame.Gear,motion.Door,motion.Drive,dt,frame.Lights,
                    motion.Ramp,frame.RampPitch,frame.RampExtension);
            }

            internal void Person(Expedition game,View deck,float dt,float blend)
            {
                ref var frame=ref Pilot.Frame;
                if(deck==null || !deck.visible || game.Feet==null ||
                    !float.IsFinite(frame.Feet.sqrMagnitude) || !float.IsFinite(frame.Walking.sqrMagnitude) ||
                    !float.IsFinite(frame.Pitch) || !(Quaternion.Dot(frame.Facing,frame.Facing) is >1e-8f and <float.PositiveInfinity) ||
                    (game.eyes.transform.position-(deck.position+deck.rotation*frame.Feet)).sqrMagnitude>350*350)
                {
                    suit?.Hide();
                    aboard=-1;
                    return;
                }
                // Board, return and seat changes are discrete. Interpolating
                // between their deck coordinates would walk through bulkheads.
                bool snap=aboard!=deck.Peer || seated || frame.Seated || (feet-frame.Feet).sqrMagnitude>4;
                aboard=deck.Peer;
                seated=frame.Seated;
                float t=snap?1:blend;
                feet=Vector3.Lerp(feet,frame.Feet,t);
                walking=Vector3.Lerp(walking,frame.Walking,t);
                facing=snap?frame.Facing.normalized:Quaternion.Slerp(facing,frame.Facing.normalized,t);
                suit??=new CrewSuit(game,Peer);
                suit.Show(deck.position+deck.rotation*feet,deck.rotation*facing,frame.Pitch,
                    deck.rotation*walking,seated,frame.Crouched,dt,
                    frame.Feet,deck.external);
                Shipment carried=null;
                foreach(var job in deck.Pilot.Freight)
                    if(job.Carrier==Peer && job.Stage==FreightStage.Carried) { carried=job; break; }
                suit.Carry(seated?null:carried);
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

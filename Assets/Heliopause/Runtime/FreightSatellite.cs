using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class Satellite
    {
        internal Vector3 LeafPose => Across.sqrMagnitude>.9f?Panels:Open?new Vector3(1,1,0):Vector3.zero;

        internal void Follow(Orbit grip,Vector3 normal,Vector3 across,Vector3 panels)
        {
            double elapsed=grip.Epoch-Path.Epoch;
            previous=default; // A delayed hull sample cannot hit the pre-catch orbit.
            Path.Moor(grip.RelativePosition,grip.RelativeVelocity);
            Path.Arrive(grip.Epoch);
            if(elapsed>0) Power(elapsed);
            if(Spin>0)
            {
                Spin=0;
                SpinStart=0;
                Hide();
            }
            (Normal,Across,Panels,Open)=(normal,across,panels,panels.y==1);
        }
    }

    public sealed partial class CourierManifest
    {
        internal bool Deploy(Shipment job,int peer)
        {
            if(!job.Relay || CarriedBy(peer)!=job) return false;
            Remove(job.Slot);
            return true;
        }
    }

    // The bail stays in the right hand. Each new grasp of the left works
    // one hinge only. Once both are out, regripping reverses the swivel.
    internal sealed class SatelliteHands
    {
        internal readonly Shipment Job;
        internal readonly Satellite Caught;
        internal bool Broken => Caught?.BrokenLeaf==true;
        readonly SatelliteForecast forecast=new();
        internal float Left, Right, Tilt, Push, Reach;
        internal bool LeftHand { get; private set; }
        internal Vector3 Recoil;
        internal bool Lit;
        internal string Prediction, Action, Power;
        int hinge, direction=-1;
        bool pushing;
        internal float Speed => Lerp(.25f,3,Push);
        internal bool Open => Right==1;
        internal Vector3 Grip => new(.065f,-.03f,.71f-.12f*Push);
        internal const float Scale=1;
        internal Vector3 Centre => Grip-FreightCase.Handle*Scale;
        internal SatelliteHands(Shipment job) => Job=job;

        // A drawing for HeldTools only. The body stays in Satellites, never in the manifest.
        internal SatelliteHands(Satellite body)
        {
            Job=new Shipment { Kind=FreightKind.Satellite };
            Caught=body;
            var panels=body.LeafPose;
            (Left,Right,Tilt)=(panels.x,panels.y,panels.z);
        }

        internal void Tick(Expedition game,Hands keys,float dt)
        {
            var eye=game.eyes.transform;
            var at=eye.TransformPoint(Centre);
            bool clear=game.Walk.Clearance(at)>.78f && !game.Walk.Gripping && !game.Walk.Hauling;
            bool active=clear && keys?.Context==Ctx.Space && !keys.Vanished;
            if(!active || !keys.Held(Act.Lamp)) hinge=0;
            if(active && keys.Down(Act.Lamp))
            {
                hinge=Left<1?1:Right<1?2:3;
                LeftHand=hinge!=2 && !Broken;
                if(hinge==3) direction=-direction;
            }
            bool wasLeft=Left==1, wasOpen=Open;
            if(hinge==1) Left=MoveTowards(Left,1,dt/.8f);
            if(hinge==2) Right=MoveTowards(Right,1,dt/.8f);
            if(hinge==3) Tilt=Clamp(Tilt+direction*50*dt,-SatelliteModel.MostTilt,SatelliteModel.MostTilt);
            if((Left==1)!=wasLeft || Open!=wasOpen) game.sounds?.Cargo(true);
            Reach=MoveTowards(Reach,hinge==0?0:1,dt/.22f);
            if(!active) pushing=false;
            if(active && keys.Down(Act.Ramp)) pushing=true;
            if(pushing && keys.Held(Act.Ramp)) Push=MoveTowards(Push,1,dt/1.2f);
            float speed=Speed;

            var path=game.Path;
            var displacement=game.Rotation*eye.TransformPoint(Centre);
            var motion=game.Rotation*game.Walk.Velocity;
            // Local vertical rotates as the ship coasts. Undo that rotation
            // for the offset from the ship, just as Orbit.Drift does in reverse.
            var omega=Vector3.Cross(Vector3.up,path.LocalVelocity)/(float)(OceanWorld.Radius+path.Altitude);
            motion+=Vector3.Cross(omega,displacement);
            var coast=path.RelativeVelocity+path.Inertial(motion);
            var release=new Orbit(path.World,path.RelativePosition+path.Inertial(displacement),
                coast+path.Inertial(game.Rotation*eye.forward*speed),path.Epoch);
            var normal=path.PlanetFrame(game.Rotation*(eye.rotation*Quaternion.Euler(Tilt,0,0)*Vector3.back));
            var sun=SolarSystem.At(release.BarycentricPosition,release.Epoch);
            float incidence=Max(0,Vector3.Dot(normal,sun.PlanetDirection));
            double watts=Open && !Broken?Satellite.Output(incidence,sun):0;
            Lit=watts>Satellite.Radio;
            Power=Broken?"Broken leaf    0 W":
                !Open?$"Battery only   {(Caught?.Charge??Satellite.Capacity)/Satellite.Radio/60:0} min":
                sun.Visibility<=0?"In shadow":$"Sun {incidence:P0}    {watts:0} W / {Satellite.Radio} W";
            HomeSite home=null;
            if(Caught!=null) home=game.Home.Ledger.Find(Caught.Home);
            else foreach(var site in game.Home.Ledger.Sites)
                if(site.Anchor.World==path.World && site.Owner==game.FreightPeer) { home=site; break; }
            Prediction=forecast.Read(release,home?.Anchor??new HomeAnchor { World=-1 });
            if(home==null) Prediction=Prediction.Replace("Misses home","No home on this world");
            var work=game.Hands.OnPad?"L3":"L";
            var send=game.Hands.OnPad?"R3":"G";
            string next=Left<1?"open left":Right<1?"open right":$"tilt {Tilt:0}°  (regrip to reverse)";
            Action=!clear?"Drift clear of the hull and let go of the line grip":
                $"Hold {work} to {next}     Hold {send}, release to push   {speed:0.00} m/s";
            bool sending=pushing && !keys.Held(Act.Ramp);
            if(Caught!=null)
            {
                // While in hand a save (or losing the grip) leaves it coasting,
                // without applying the push being prepared.
                if(!sending) release.Moor(release.RelativePosition,coast);
                Caught.Follow(release,normal,path.PlanetFrame(game.Rotation*eye.right),new(Left,Right,Tilt));
            }
            if(sending)
            {
                pushing=false;
                game.ReleaseSatellite(Job,home?.Id??0,release,normal,Open);
            }
            if(!pushing) Push=0;
        }
    }

    public sealed partial class Expedition
    {
        internal SatelliteHands RelayHands { get; private set; }

        internal string CatchPrompt { get; private set; }

        void WorkSatellite(Hands k,float dt)
        {
            CatchPrompt=null;
            bool outside=InOrbit && Walk.State==Spacewalk.Phase.Adrift && Walk.Line.On!=Lifeline.Rail.None &&
                !Walk.Returning && !Crew.Visiting;
            var job=outside?Freight?.CarriedBy(FreightPeer):null;
            if(outside && job?.Relay==true)
            {
                if(RelayHands?.Job!=job) RelayHands=new SatelliteHands(job);
            }
            else if(outside && (!Crew.Active || Crew.IsHost) && Inventory.OnFoot(this) && CraneHands && !Walk.Gripping && !Walk.Hauling && !Pack.Open && !Pack.Scoped && !CraneInHand)
            {
                if(RelayHands?.Caught is not Satellite held || held.Spin>0 || held.Lost || held.Path.World!=Path.World)
                {
                    RelayHands=null;
                    var body=CatchTarget(out float speed);
                    if(body==null) return;
                    bool matched=speed<=.5f;
                    CatchPrompt=matched?(Hands.OnPad?"R3":"G")+"   Catch satellite":
                        $"Match satellite speed   {speed:0.0} m/s relative   Get below 0.5 m/s";
                    if(!matched || k?.Context!=Ctx.Space || k.Vanished || !k.Down(Act.Ramp)) return;
                    RelayHands=new SatelliteHands(body);
                    sounds?.Cargo(true);
                    CatchPrompt=null;
                    k=null; // The catch press cannot also start a push.
                }
            }
            else
            {
                RelayHands=null;
                return;
            }
            if(!Crew.Releasing) RelayHands.Tick(this,k,dt);
        }

        Satellite CatchTarget(out float speed)
        {
            speed=0;
            if(Satellites.Count==0) return null;
            var eye=eyes.transform;
            var inverse=Quaternion.Inverse(Rotation);
            Satellite nearest=null;
            float best=1.2f;
            foreach(var body in Satellites)
            {
                double elapsed=Path.Epoch-body.Path.Epoch;
                if(body.Lost || body.Spin<=0 || body.Path.World!=Path.World || elapsed<0 || elapsed>1) continue;
                var offset=Path.Local(body.PositionNow-Path.RelativePosition);
                var at=inverse*offset;
                var to=at-eye.position;
                float distance=to.magnitude;
                if(distance>best || Vector3.Dot(to,eye.forward)<distance*.8f || Walk.Clearance(at)<=.78f) continue;
                // Compare at the same epoch. A second of gravity is larger than the catch speed.
                var now=body.Path.Preview();
                now.Propagate(elapsed,.5,Path.Epoch);
                var omega=Vector3.Cross(Vector3.up,Path.LocalVelocity)/(float)(OceanWorld.Radius+Path.Altitude);
                var motion=Path.Local(now.RelativeVelocity-Path.RelativeVelocity)-Vector3.Cross(omega,offset);
                speed=(inverse*motion-Walk.Velocity).magnitude;
                nearest=body;
                best=distance;
            }
            return nearest;
        }

        internal void ReleaseSatellite(Shipment job,byte home,Orbit release,Vector3 normal,bool open)
        {
            if(RelayHands?.Caught is Satellite caught)
            {
                Walk.Shove(Walk.Velocity-eyes.transform.forward*(job.Kilograms/Spacewalk.Mass*RelayHands.Speed));
                Crew?.Get<CrewSatellites>()?.Changed(caught);
                sounds?.Cargo(false);
                RelayHands=null;
                Notify(caught.Readout,2);
                return;
            }
            if(Crew.Visiting || Crew.Releasing || !job.Relay || Manifest.CarriedBy(FreightPeer)!=job) return;
            Vector3 across=default,panels=default;
            if(RelayHands is SatelliteHands hands)
            {
                across=Path.PlanetFrame(Rotation*eyes.transform.right);
                panels=new(hands.Left,hands.Right,hands.Tilt);
                // The reply can arrive after the pilot has turned or let go.
                hands.Recoil=eyes.transform.forward*(job.Kilograms/Spacewalk.Mass*hands.Speed);
            }
            if(Crew.Active && !Crew.IsHost)
            {
                Crew.RequestRelease(job,new SatelliteRecord {
                    World=release.World, Epoch=release.Epoch, Position=release.RelativePosition,
                    Velocity=release.RelativeVelocity, Normal=normal, Across=across, Panels=panels, Open=open
                });
                return;
            }
            if(!Manifest.Deploy(job,FreightPeer)) return;
            var satellite=new Satellite(NextSatelliteId(),home,release,normal,open) { Across=across, Panels=panels };
            Satellites.Add(satellite);
            FinishRelease(job);
            Notify(satellite.Lost?"Satellite lost":satellite.Readout,2);
        }

        internal int NextSatelliteId()
        {
            int id=1;
            foreach(var other in Satellites) if(other.Id>=id && other.Id<int.MaxValue) id=other.Id+1;
            return id;
        }

        void FinishRelease(Shipment job)
        {
            if(RelayHands?.Job==job)
                Walk.Shove(Walk.Velocity-RelayHands.Recoil);
            sounds?.Cargo(false);
            RelayHands=null;
            Manifest.Persist(this);
        }

        // Only nearby cases need a body. PositionNow interpolates the
        // one-second battery ticks in the same frame as the visor marker.
        readonly List<SatelliteModel> nearbyRelays=new();
        void DrawSatellites()
        {
            int count=0;
            if(InOrbit && !AtTitle) foreach(var satellite in Satellites)
            {
                if(satellite.Lost || satellite.Path.World!=Path.World || satellite==RelayHands?.Caught || satellite.Spin>0) continue;
                var at=Quaternion.Inverse(Rotation)*Path.Local(satellite.PositionNow-Path.RelativePosition);
                if((at-eyes.transform.position).sqrMagnitude>500*500) continue;
                if(count==nearbyRelays.Count) nearbyRelays.Add(new SatelliteModel(null));
                var model=nearbyRelays[count++];
                var front=Quaternion.Inverse(Rotation)*Path.Local(satellite.Normal);
                bool posed=satellite.Across.sqrMagnitude>.9f;
                var up=posed?Vector3.Cross(-satellite.Normal,satellite.Across):
                    Abs(satellite.Normal.y)>.95f?Vector3.right:Vector3.up;
                var panels=satellite.LeafPose;
                var facing=Quaternion.LookRotation(-front,Quaternion.Inverse(Rotation)*Path.Local(up));
                model.Case.SetPositionAndRotation(at,facing*Quaternion.Euler(-panels.z,0,0));
                model.BreakLeaf(satellite.BrokenLeaf);
                model.SetLeaves(panels.x,panels.y,panels.z);
                FreightCase.Grip(model.Case,satellite.Transmitting?1:0);
            }
            while(nearbyRelays.Count>count)
            {
                Destroy(nearbyRelays[count].Case.gameObject);
                nearbyRelays.RemoveAt(count);
            }
        }
    }
}

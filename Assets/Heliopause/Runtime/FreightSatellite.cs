using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class Satellite
    {
        internal static HomeSite ReleaseHome(IReadOnlyList<HomeSite> sites,int world,int owner)
        {
            // Replicating a site can move it to the end of the guest's ledger.
            // Use home number so both pilots see the same first standing home.
            HomeSite first=null;
            for(int i=0;i<sites.Count;i++)
            {
                var site=sites[i];
                if(site.Owner==owner && site.Anchor.World==world && site.Standing &&
                    (first==null || site.Id<first.Id)) first=site;
            }
            return first;
        }

        internal Vector3 LeafPose => Open && Panels==Vector3.zero?new Vector3(1,1,0):Panels;

        internal bool NeedsGas => gasUsed>0;
        internal void Refill() => gasUsed=0;

        internal void Follow(Orbit grip,Vector3 normal,Vector3 across,Vector3 panels)
        {
            double elapsed=grip.Epoch-Path.Epoch;
            previous=default; // A delayed hull sample cannot hit the pre-catch orbit.
            Path.Moor(grip.RelativePosition,grip.RelativeVelocity);
            Path.Arrive(grip.Epoch);
            if(elapsed>0) Power(elapsed);
            if(Spin>0 || SpinStart>0)
            {
                Spin=0;
                SpinStart=grip.Epoch;
                spinAxis=default;
                fired=-1;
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
    // one hinge only.
    internal sealed class SatelliteHands
    {
        internal readonly Shipment Job;
        internal readonly Satellite Caught;
        readonly SatelliteForecast forecast=new();
        internal float Left, Right, Reach;
        internal bool LeftHand { get; private set; }
        internal bool Lit;
        internal string Prediction, Action, Power;
        int hinge;
        internal bool Open => Right==1;
        internal Vector3 Grip => new(.065f,-.03f,.71f);
        internal const float Scale=1;
        internal Vector3 Centre => Grip-FreightCase.Handle*Scale;
        internal SatelliteHands(Shipment job) => Job=job;

        // A drawing for HeldTools only. The body stays in Satellites, never in the manifest.
        internal SatelliteHands(Satellite body)
        {
            Job=new Shipment { Kind=FreightKind.Satellite };
            Caught=body;
            var panels=body.LeafPose;
            (Left,Right)=(panels.x,panels.y);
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
                hinge=Left<1?1:Right<1?2:0;
                if(Open && Caught is { NeedsGas:true })
                {
                    Caught.Refill();
                    game.Crew?.Get<CrewSatellites>()?.Changed(Caught);
                }
                LeftHand=hinge==1 && Caught?.BrokenLeaf!=true;
            }
            bool wasLeft=Left==1, wasOpen=Open;
            if(hinge==1) Left=MoveTowards(Left,1,dt/.8f);
            if(hinge==2) Right=MoveTowards(Right,1,dt/.8f);
            if((Left==1)!=wasLeft || Open!=wasOpen) game.sounds?.Cargo(true);
            Reach=MoveTowards(Reach,hinge==0?0:1,dt/.22f);
            var path=game.Path;
            var displacement=game.Rotation*eye.TransformPoint(Centre);
            var motion=game.Rotation*game.Walk.Velocity;
            // Local vertical rotates as the ship coasts. Undo that rotation
            // for the offset from the ship, just as Orbit.Drift does in reverse.
            var omega=Vector3.Cross(Vector3.up,path.LocalVelocity)/(float)(OceanWorld.Radius+path.Altitude);
            motion+=Vector3.Cross(omega,displacement);
            var coast=path.RelativeVelocity+path.Inertial(motion);
            var release=new Orbit(path.World,path.RelativePosition+path.Inertial(displacement),
                coast,path.Epoch);
            var normal=path.PlanetFrame(game.Rotation*(eye.rotation*Vector3.back));
            var sun=SolarSystem.At(release.BarycentricPosition,release.Epoch);
            float incidence=Max(0,Vector3.Dot(normal,sun.PlanetDirection));
            double fraction=Caught?.PanelFraction??1;
            double watts=Open?Satellite.Output(incidence,sun)*fraction:0;
            Lit=watts>Satellite.Radio;
            Power=fraction==0?"Both leaves broken    0 W":
                fraction<1?$"Broken leaf    {watts:0} W / {Satellite.Radio} W":
                !Open?$"Battery only   {(Caught?.Charge??Satellite.Capacity)/Satellite.Radio/60:0} min":
                sun.Visibility<=0?"In shadow":$"Sun {incidence:P0}    {watts:0} W / {Satellite.Radio} W";
            var home=Caught!=null?game.Home.Ledger.Find(Caught.Home):
                Satellite.ReleaseHome(game.Home.Ledger.Sites,path.World,game.FreightPeer);
            Prediction=forecast.Read(release,home?.Anchor??new HomeAnchor { World=-1 },
                home==null?null:game.Map.HomeLabel(home));
            var work=game.Hands.OnPad?"L3":"L";
            var send=game.Hands.OnPad?"R3":"G";
            string next=!Open?$"Hold {work} to open {(Left<1?"left":"right")}":
                Caught is { NeedsGas:true }?$"{work} to refill gas":
                Caught is { Charge:0 }?"Gas full   Battery flat":
                Caught!=null?$"Gas full   {Satellite.Tank} g":"Turns to sun on release";
            Action=!clear?"Release grip and drift clear of hull":
                $"{next}     {send}   Let go";
            if(Caught!=null)
                Caught.Follow(release,normal,path.PlanetFrame(game.Rotation*eye.right),new(Left,Right,0));
            if(active && keys.Down(Act.Ramp))
                game.ReleaseSatellite(Job,home?.Id??0,release,normal,Open);
        }
    }

    public sealed partial class Expedition
    {
        internal SatelliteHands RelayHands { get; private set; }

        internal bool CatchOffered { get; private set; }
        internal string CatchPrompt { get; private set; }

        void WorkSatellite(Hands k,float dt)
        {
            SuitContacts();
            CatchOffered=false;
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
                    CatchOffered=speed<=.5f;
                    CatchPrompt=CatchOffered?(Hands.OnPad?"R3":"G")+"   Catch satellite":
                        $"{speed:0.0} m/s relative. Get below 0.5";
                    if(!CatchOffered || k?.Context!=Ctx.Space || k.Vanished || !k.Down(Act.Ramp)) return;
                    RelayHands=new SatelliteHands(body);
                    sounds?.Cargo(true);
                    CatchOffered=false;
                    CatchPrompt=null;
                    k=null; // The catch press cannot also let go.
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
                if(body.Lost || (body.Spin<=0 && body.SpinStart<=0 && !body.NeedsGas) || body.Path.World!=Path.World || elapsed<0 || elapsed>1) continue;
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

        internal void ReleaseSatellite(Shipment job,ushort home,Orbit release,Vector3 normal,bool open)
        {
            if(RelayHands?.Caught is Satellite caught)
            {
                sounds?.Cargo(false);
                RelayHands=null;
                Crew?.Get<CrewSatellites>()?.Changed(caught);
                Notify(caught.Readout,2);
                return;
            }
            if(Crew.Visiting || Crew.Releasing || !job.Relay || Manifest.CarriedBy(FreightPeer)!=job) return;
            Vector3 across=default,panels=default;
            if(RelayHands is SatelliteHands hands)
            {
                across=Path.PlanetFrame(Rotation*eyes.transform.right);
                panels=new(hands.Left,hands.Right,0);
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
            FinishRelease();
            Notify(satellite.Lost?"Satellite lost":satellite.Readout,2);
        }

        internal int NextSatelliteId()
        {
            int id=1;
            foreach(var other in Satellites) if(other.Id>=id && other.Id<int.MaxValue) id=other.Id+1;
            return id;
        }

        void FinishRelease()
        {
            sounds?.Cargo(false);
            RelayHands=null;
            Manifest.Persist(this);
        }

        void DrawSatellites()
        {
            foreach(var satellite in Satellites) satellite.Draw(this);
        }
    }
}

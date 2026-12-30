using System;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    internal sealed partial class Satellite
    {
        const double CaseKg=20;
        internal float Spin;
        internal double SpinStart;
        internal bool BrokenLeaf, BrokenRight;
        LineRenderer wake;
        Material plasma;

        Quaternion CasePose(double time) =>
            Drift(time)*Quaternion.LookRotation(-Normal,Vector3.Cross(-Normal,LongAxis))*
            Quaternion.Euler(-LeafPose.z,0,0);

        SatelliteModel model;
        // One radio tick of history lets a delayed crossing straddle a tick.
        // A new impulse invalidates the old trajectory immediately.
        SatelliteRecord previous;

        // Sweep the case in ship space. Inflate each surveyed section by the
        // half width of the case, keeping the gaps between the engines open.
        internal bool Sweep(Orbit ship,double3 start,double since,Quaternion rotation,float kg,
            out Vector3 point,out Vector3 recoil,ShipType hull=null)
        {
            point=recoil=default;
            if(since<Path.Epoch && hull!=null && previous.Id==Id && since>=previous.Epoch &&
                previous.World==ship.World && previous.World==Path.World)
            {
                var earlier=new Satellite(previous);
                if(!earlier.Sweep(ship,start,since,rotation,kg,out point,out recoil,hull)) return false;
                Adopt(earlier);
                return true;
            }
            if(Lost || Path.World!=ship.World || since<Path.Epoch || since-Path.Epoch>1 ||
                ship.Epoch<=since || ship.Epoch-since>1 || !(kg>0)) return false;
            var inverse=Quaternion.Inverse(rotation);
            var from=inverse*ship.Local(PositionAt(since)-start);
            var to=inverse*ship.Local(PositionAt(ship.Epoch)-ship.RelativePosition);
            var travel=to-from;
            float length=travel.magnitude;
            if(length<1e-6f) return false;
            float near=Mathf.Clamp01(-Vector3.Dot(from,travel)/travel.sqrMagnitude);
            const float reach=KestrelHull.FreightRadius+1;
            if((from+travel*near).sqrMagnitude>reach*reach) return false;
            var ray=new Ray(from,travel);
            float first=float.PositiveInfinity;
            Bounds section=default;
            int leaf=0;
            Vector3 offset=default;
            void Check(Bounds box,Vector3 centre,float width,int side)
            {
                var expanded=box;
                expanded.center-=centre;
                expanded.Expand(width);
                if(!expanded.IntersectRay(ray,out float distance) || distance<0 || distance>length || distance>=first) return;
                first=distance;
                section=box;
                leaf=side;
                offset=centre;
            }
            // Two samples along each extended 410 mm leaf, clear of the case.
            var pose=CasePose(since);
            var stops=LeafPose;
            void Test(Bounds box)
            {
                Check(box,default,.52f,0);
                for(int side=-1;side<=1;side+=2)
                {
                    if(side<0?BrokenLeaf || stops.x<1:BrokenRight || stops.y<1) continue;
                    for(int i=0;i<2;i++)
                    {
                        var arm=pose*new Vector3(side*(.38f+.2f*i),-.02f,side*.143f);
                        Check(box,inverse*ship.Local(arm),.2f,side);
                    }
                }
            }
            foreach(var box in hull==null ? HullSweep.Hull : hull.Form.Hull) Test(box);
            foreach(var box in hull==null ? HullSweep.Fairings : hull.Form.Fairings) Test(box);
            if(first>length) return false;

            var at=ray.GetPoint(first)+offset;
            point=section.ClosestPoint(at);
            var outward=(at-point).normalized;
            double hit=since+(ship.Epoch-since)*(first/length);
            var contact=Path.Preview();
            contact.Propagate(hit-Path.Epoch,.5,hit);
            if(contact.World!=ship.World || Contact(contact)) return false;
            var axis=ship.Inertial(rotation*outward);
            double closing=math.dot(ship.RelativeVelocity-contact.RelativeVelocity,axis);
            if(closing<=0) return false;

            double impulse=Impact(contact,axis,closing,kg,.3);
            var reaction=-axis*(impulse/kg);
            ship.Moor(ship.RelativePosition+reaction*(ship.Epoch-hit),ship.RelativeVelocity+reaction);
            recoil=-outward*(float)(impulse/kg);
            // The centre of the overlapping face is the centre of pressure.
            // Flush contact gives no torque. A clipped edge has a short arm.
            var half=Vector3.one*(leaf==0?.26f:.1f);
            var centre=(Vector3.Max(at-half,section.min)+Vector3.Min(at+half,section.max))*.5f;
            float arm=Vector3.Cross(centre-(at-offset),outward).magnitude;
            if(arm>.001f && Spin<90)
            {
                spinAxis=Across;
                Spin=Mathf.Min(90,Spin+(float)(impulse/CaseKg)*arm*12);
            }
            if(leaf>0) BrokenRight=true;
            else if(leaf<0 || Open && closing>=50) BrokenLeaf=true;
            return true;
        }

        void Adopt(Satellite earlier)
        {
            Path.Moor(earlier.Path.RelativePosition,earlier.Path.RelativeVelocity);
            Path.Arrive(earlier.Path.Epoch);
            (Spin,SpinStart,BrokenLeaf,BrokenRight)=(earlier.Spin,earlier.SpinStart,earlier.BrokenLeaf,earlier.BrokenRight);
            (Normal,Across,spinAxis,gasUsed)=(earlier.Normal,earlier.Across,earlier.spinAxis,earlier.gasUsed);
            fired=-1;
            (Charge,silentSeconds,Packet,Lost)=(earlier.Charge,earlier.silentSeconds,earlier.Packet,false);
            previous=default;
        }

        // Both hull and suit transfer equal and opposite momentum. Advance
        // the battery and attitude only to contact, then coast from there.
        double Impact(Orbit contact,double3 axis,double closing,float kg,double restitution)
        {
            double impulse=(1+restitution)*closing/(1/kg+1/CaseKg);
            double partial=contact.Epoch-Path.Epoch;
            Path.Moor(contact.RelativePosition,contact.RelativeVelocity+axis*(impulse/CaseKg));
            Path.Arrive(contact.Epoch);
            Power(partial);
            Settle(contact.Epoch);
            fired=-1;
            previous=default;
            return impulse;
        }

        internal void Hide()
        {
            if(model!=null && model.Case) UnityEngine.Object.Destroy(model.Case.gameObject);
            if(plasma) UnityEngine.Object.Destroy(plasma);
            model=null;
            wake=null;
            plasma=null;
        }

        internal static bool InDrawRange(Vector3 offset) => offset.sqrMagnitude<=500*500;

        internal void Draw(Expedition game)
        {
            if(this==game.RelayHands?.Caught || Lost || game.AtTitle || !game.InOrbit || game.Path.World!=Path.World || BinarySystem.Time-Path.Epoch>1)
            {
                Hide();
                return;
            }
            var delta=PositionNow-game.Path.RelativePosition;
            var inverse=Quaternion.Inverse(game.Rotation);
            var at=inverse*game.Path.Local(delta);
            if(!InDrawRange(at-game.eyes.transform.position)) { Hide(); return; }
            model??=new SatelliteModel(null);
            var pose=CasePose(BinarySystem.Time);
            model.Case.SetPositionAndRotation(at,
                inverse*Quaternion.LookRotation(game.Path.Local(pose*Vector3.forward),game.Path.Local(pose*Vector3.up)));
            var stops=LeafPose;
            model.SetLeaves(stops.x,stops.y,stops.z);
            model.SetDamage(BrokenLeaf,BrokenRight);
            FreightCase.Grip(model.Case,Transmitting?1:0);

            if(fired>=0 && BinarySystem.Time-fired<.2)
            {
                model.Puff(Quaternion.Inverse(pose)*puff);
                game.Walk?.CaseJet(model.Case);
                fired=-1;
            }

            // Loss happens at the first whole second in air. Show the last
            // two seconds of a fast descent as a tapered incandescent streak.
            if(wake) wake.enabled=false;
            if(!OceanWorld.HasAir(Path.World) || Path.Speed<850) return;
            double descent=-math.dot(math.normalize(Path.RelativePosition),Path.RelativeVelocity);
            if(descent<=0) return;
            double remaining=(Path.Altitude-Squall.TopFor(Path.World))/descent-(BinarySystem.Time-Path.Epoch);
            if(remaining>=2) return;
            if(!wake)
            {
                wake=model.Case.gameObject.AddComponent<LineRenderer>();
                plasma=new Material(Resources.Load<Shader>("Spark"));
                wake.sharedMaterial=plasma;
                wake.startColor=wake.endColor=new Color(1,.24f,.04f);
                wake.positionCount=2;
            }
            float heat=Mathf.Clamp01(1-(float)remaining*.5f);
            var forward=inverse*game.Path.Local(Path.Heading);
            wake.enabled=true;
            wake.startWidth=.04f;
            wake.endWidth=heat*1.6f;
            wake.SetPosition(0,at-forward*(heat*7));
            wake.SetPosition(1,at+forward*.45f);
        }
    }
}

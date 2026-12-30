using System;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    internal sealed partial class Satellite
    {
        internal float Spin;
        internal double SpinStart;
        internal bool BrokenLeaf;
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
                var earlier=new Satellite(previous) { Open=Open, Normal=Normal };
                if(!earlier.Sweep(ship,start,since,rotation,kg,out point,out recoil,hull)) return false;
                Path.Moor(earlier.Path.RelativePosition,earlier.Path.RelativeVelocity);
                Path.Arrive(earlier.Path.Epoch);
                (Spin,SpinStart,BrokenLeaf)=(earlier.Spin,earlier.SpinStart,earlier.BrokenLeaf);
                (Charge,silentSeconds,Packet,Lost)=(earlier.Charge,earlier.silentSeconds,earlier.Packet,false);
                previous=default;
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
            void Check(Bounds box)
            {
                var expanded=box;
                expanded.Expand(.52f);
                if(!expanded.IntersectRay(ray,out float distance) || distance<0 || distance>length || distance>=first) return;
                first=distance;
                section=box;
            }
            foreach(var box in hull==null ? HullSweep.Hull : hull.Form.Hull) Check(box);
            foreach(var box in hull==null ? HullSweep.Fairings : hull.Form.Fairings) Check(box);
            if(first>length) return false;

            var at=ray.GetPoint(first);
            point=section.ClosestPoint(at);
            var outward=(at-point).normalized;
            double hit=since+(ship.Epoch-since)*(first/length);
            var contact=Path.Preview();
            contact.Propagate(hit-Path.Epoch,.5,hit);
            if(contact.World!=ship.World || Contact(contact)) return false;
            var axis=ship.Inertial(rotation*outward);
            double closing=math.dot(ship.RelativeVelocity-contact.RelativeVelocity,axis);
            if(closing<=0) return false;

            // Equal and opposite impulses, with a little rebound. Correct the
            // already flown remainder too, or a fast ship ends beyond the case.
            const double mass=20, restitution=.3;
            double impulse=(1+restitution)*closing/(1/kg+1/mass);
            var kick=axis*(impulse/mass);
            var reaction=-axis*(impulse/kg);
            double partial=hit-Path.Epoch;
            Path.Moor(contact.RelativePosition,contact.RelativeVelocity+kick);
            Path.Arrive(hit);
            Power(partial);
            ship.Moor(ship.RelativePosition+reaction*(ship.Epoch-hit),ship.RelativeVelocity+reaction);
            recoil=-outward*(float)(impulse/kg);
            Spin=Mathf.Clamp((float)closing*32,30,360);
            previous=default;
            SpinStart=hit;
            BrokenLeaf|=Open && closing>=8;
            return true;
        }

        internal void Hide()
        {
            if(model!=null && model.Case) UnityEngine.Object.Destroy(model.Case.gameObject);
            model=null;
        }

        internal void Draw(Expedition game)
        {
            if(Lost || !game.InOrbit || game.Path.World!=Path.World || BinarySystem.Time-Path.Epoch>1)
            {
                Hide();
                return;
            }
            var delta=PositionNow-game.Path.RelativePosition;
            if(math.lengthsq(delta)>500*500) { Hide(); return; }
            model??=new SatelliteModel(null){ Left=Open?1:0, Right=Open?1:0, Aerial=Open?1:0 };
            if(BrokenLeaf) model.BreakLeaf();
            var inverse=Quaternion.Inverse(game.Rotation);
            var pose=Quaternion.LookRotation(-Normal,Mathf.Abs(Normal.y)>.99f?Vector3.forward:Vector3.up);
            pose*=Quaternion.AngleAxis((float)(((BinarySystem.Time-SpinStart)*Spin)%360),Vector3.right);
            model.Case.SetPositionAndRotation(inverse*game.Path.Local(delta),
                inverse*Quaternion.LookRotation(game.Path.Local(pose*Vector3.forward),game.Path.Local(pose*Vector3.up)));
        }
    }
}

using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // The same shoulder, waist and boot centres as Spacewalk.Ball, in
    // inertial space so the host can sweep two successive guest poses too.
    internal readonly struct SatelliteSuit
    {
        internal readonly int World;
        internal readonly double Epoch;
        internal readonly double3 Waist, Velocity;
        internal readonly Vector3 Up;

        internal SatelliteSuit(Orbit ship,Quaternion rotation,Vector3 feet,Quaternion facing,Vector3 walking)
        {
            World=ship.World;
            Epoch=ship.Epoch;
            var up=facing*Vector3.up;
            Up=ship.PlanetFrame(rotation*up);
            var offset=rotation*(feet+up);
            Waist=ship.RelativePosition+ship.Inertial(offset);
            var omega=Vector3.Cross(Vector3.up,ship.LocalVelocity)/(float)(OceanWorld.RadiusOf(World)+ship.Altitude);
            Velocity=ship.RelativeVelocity+ship.Inertial(rotation*walking+Vector3.Cross(omega,offset));
        }
    }

    internal sealed partial class Satellite
    {
        internal bool Bump(SatelliteSuit start,SatelliteSuit end,out Vector3 reaction)
        {
            reaction=default;
            double dt=end.Epoch-start.Epoch;
            if(Lost || start.World!=Path.World || end.World!=Path.World || dt<=0 || dt>.25 ||
                start.Epoch-Path.Epoch>1) return false;
            if(start.Epoch<Path.Epoch)
            {
                if(previous.Id!=Id || previous.World!=Path.World || start.Epoch<previous.Epoch) return false;
                var earlier=new Satellite(previous);
                if(!earlier.Bump(start,end,out reaction)) return false;
                Adopt(earlier);
                return true;
            }

            var from=(Vector3)(float3)(start.Waist-PositionAt(start.Epoch));
            var to=(Vector3)(float3)(end.Waist-PositionAt(end.Epoch));
            var travel=to-from;
            float near=Mathf.Clamp01(-Vector3.Dot(from,travel)/Mathf.Max(1e-12f,travel.sqrMagnitude));
            if((from+near*travel).sqrMagnitude>4) return false;

            // Relative moving spheres, Ericson, Real-Time Collision Detection
            // section 5.5.5. Include an initial overlap only while closing.
            float first=float.PositiveInfinity;
            Vector3 normal=default;
            Vector3 torque=default;
            void Check(Vector3 centre,float radius)
            {
                radius+=Spacewalk.Radius;
                foreach(float height in Spacewalk.SuitHeights)
                {
                    var p=from+start.Up*height-centre;
                    var v=travel+(end.Up-start.Up)*height;
                    float b=Vector3.Dot(p,v), c=p.sqrMagnitude-radius*radius;
                    if(b>=0) continue;
                    float d=b*b-v.sqrMagnitude*c;
                    if(d<0) continue;
                    float t=c<=0?0:c/(Mathf.Sqrt(d)-b);
                    if(t>1 || t>=first) continue;
                    normal=-(p+t*v).normalized;
                    first=t;
                    torque=Vector3.Cross(centre,normal);
                }
            }
            // Three overlapping samples across the case give glancing
            // contacts a lever arm. Extended leaves transmit a blow intact.
            var pose=CasePose(start.Epoch);
            var panels=LeafPose;
            Check(default,.19f);
            for(int side=-1;side<=1;side+=2)
            {
                Check(pose*Vector3.right*(side*.13f),.17f);
                if(side<0?BrokenLeaf || panels.x<1:BrokenRight || panels.y<1) continue;
                Check(pose*new Vector3(side*.38f,-.02f,side*.143f),.13f);
                Check(pose*new Vector3(side*.58f,-.02f,side*.143f),.13f);
            }
            if(first>1) return false;
            double hit=start.Epoch+dt*first;
            var contact=Path.Preview();
            contact.Propagate(hit-Path.Epoch,.5,hit);
            if(contact.World!=Path.World || Contact(contact)) return false;
            double3 axis=new(normal.x,normal.y,normal.z);
            // Compare at the same epoch even across a delayed guest frame.
            var gravity=BinarySystem.Acceleration(Path.World,contact.RelativePosition,hit,out _);
            double closing=math.dot(end.Velocity-gravity*(end.Epoch-hit)-contact.RelativeVelocity,axis);
            if(closing<=.001) return false;
            const float suit=128;
            // No bounce at resting contact under sustained thrust.
            double impulse=Impact(contact,axis,closing,suit,math.min(.3,closing*.3));
            if(torque.sqrMagnitude>1e-6f && Spin<90)
            {
                var angular=(spinAxis==Vector3.zero?Across:spinAxis)*Spin+torque*((float)(impulse/CaseKg)*12);
                spinAxis=angular.normalized;
                Spin=Mathf.Min(90,angular.magnitude);
            }
            reaction=-normal*(float)(impulse/suit);
            return true;
        }
    }

    public sealed partial class Expedition
    {
        SatelliteSuit? lastSuit;

        void SuitContacts()
        {
            var prior=lastSuit;
            lastSuit=null;
            if(!InOrbit || Walk.State!=Spacewalk.Phase.Adrift || Crew.Visiting ||
                Crew.Active && !Crew.IsHost) return;
            var now=new SatelliteSuit(Path,Rotation,transform.position,transform.rotation,Walk.Velocity);
            lastSuit=now;
            if(prior is not SatelliteSuit start) return;
            foreach(var body in Satellites)
            {
                if(body==RelayHands?.Caught || !body.Bump(start,now,out var reaction)) continue;
                Walk.Shove(Walk.Velocity+Quaternion.Inverse(Rotation)*Path.Local(reaction));
                Crew.Get<CrewSatellites>()?.Changed(body);
            }
        }
    }
}

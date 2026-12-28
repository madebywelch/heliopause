using System;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void CheckContacts()
        {
            var q=new Quaternion(0,1,0,0);
            var z=Vector3.forward;
            if(CrewContacts.Sweep(ShipType.Kestrel,ShipType.Kestrel,z*38,z*28,q,out _) ||
                CrewContacts.Sweep(ShipType.Kestrel,ShipType.Kestrel,z*38+Vector3.up*10,-z*38+Vector3.up*10,q,out _) ||
                CrewContacts.Sweep(ShipType.Kestrel,ShipType.Kestrel,z*26,z*29,q,out _))
                throw new InvalidOperationException("A miss or an existing overlap drew a ship impact");
            if(!CrewContacts.Sweep(ShipType.Kestrel,ShipType.Kestrel,z*38,-z*38,q,out var hit) ||
                hit.Normal.z<.999f || Mathf.Abs(hit.A.z-13.54f)>.01f || Mathf.Abs(hit.B.z-13.54f)>.01f)
                throw new InvalidOperationException("Swept bows missed or resolved on the wrong end");
            if(!CrewContacts.Sweep(ShipType.Kestrel,ShipType.Sounder,z*38,z*28,q,out hit) || Mathf.Abs(hit.B.z-15.53f)>.01f)
                throw new InvalidOperationException("Sounder inherited the Kestrel bow");
            var side=new Quaternion(0,.70710678f,0,.70710678f);
            if(!CrewContacts.Sweep(ShipType.Kestrel,ShipType.Kestrel,z*30,z*10,side,out hit) ||
                hit.B.x<3 || hit.Normal.z<.999f)
                throw new InvalidOperationException("Broadside lost the remote deck basis");

            var a=new CrewPilot {Frame=new CrewFrame{Rotation=Quaternion.identity,Warp=1,Landed=true}};
            var b=new CrewPilot {Peer=1,Aboard=1,Frame=new CrewFrame{Rotation=q,Warp=1,Velocity=-z*30}};
            var pair=new CrewContacts.Pair();
            bool Sample(float distance,double now=0)
            {
                b.Frame.Longitude=distance/OceanWorld.Radius;
                return pair.Step(a,b,.1f,now,out hit);
            }
            if(Sample(29) || !Sample(26) || Mathf.Abs(hit.Speed-30)>.01f || Sample(24) ||
                Sample(29) || Sample(26))
                throw new InvalidOperationException("One contact did not produce exactly one grounded impact");
            pair=default;
            a.Frame.Landed=false;
            if(Sample(29) || !Sample(26) || Mathf.Abs(hit.Speed-15)>.01f)
                throw new InvalidOperationException("The two mobile hulls did not split the normal impulse");
            b.Frame.Velocity=Vector3.zero;
            if(Sample(26) || !Sample(26) || hit.Speed is <=0 or >2 || hit.Normal.z<.99f)
                throw new InvalidOperationException("Resting hull overlap was ignored or damaged twice");
            pair=default;
            a.Frame.Velocity=b.Frame.Velocity=z*3000;
            a.Frame.Epoch=.05;
            if(Sample(-121) || Sample(-124))
                throw new InvalidOperationException("Asynchronous orbital samples struck a shared course");
            pair=default;
            b.Frame.Velocity=z*2970;
            if(Sample(-119.5f) || !Sample(-122.5f) || Mathf.Abs(hit.Speed-15)>.01f)
                throw new InvalidOperationException("The shared orbital velocity obscured a closing pair");
            a.Frame.Epoch=0;
            a.Frame.Velocity=Vector3.zero;
            b.Frame.Velocity=-z*30;
            pair=default;
            if(Sample(100) || Sample(26)) throw new InvalidOperationException("A discontinuity pulled in a distant pilot");
            Sample(29);
            if(Sample(26,1)) throw new InvalidOperationException("Old pilot samples drove a late impulse");
            Sample(29);
            b.Frame.World=1;
            if(Sample(26)) throw new InvalidOperationException("Different worlds shared a contact");
            b.Frame.World=0;
            Sample(29);
            b.Frame.InTransfer=true;
            if(Sample(26)) throw new InvalidOperationException("A transfer drove an impulse");
            b.Frame.InTransfer=false;
            Sample(29);
            b.Aboard=0;
            if(Sample(26)) throw new InvalidOperationException("A boarding pilot struck the host ship");
        }
    }
}

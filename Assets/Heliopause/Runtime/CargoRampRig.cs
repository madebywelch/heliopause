using System.Collections.Generic;
using UnityEngine;
using Stamp=Heliopause.FreightCase.Stamp;

namespace Heliopause
{
    public sealed partial class CargoRamp
    {
        const int Rubber=0, Alloy=1, Shell=2, Rescue=3, Chrome=4, Dark=5, Lamp=6;
        static readonly Quaternion Across=Quaternion.Euler(0,90,0);
        readonly Transform[] flights=new Transform[5];
        readonly Link[] links=new Link[4];
        readonly MeshRenderer[] status=new MeshRenderer[2];
        readonly List<Stamp> parts=new();
        // Boots and wheels meet the walk. The drawn slides hang a little lower
        // than it once their toe has sunk into the ground.
        readonly Transform[] steps=new Transform[5];
        Transform bottom,top,walk;
        Mesh canopy,shield;
        public MeshRenderer HoodShield {get;private set;}
        public MeshRenderer RampShield {get;private set;}
        Light work;
        MeshRenderer lenses;
        BoxCollider interlock;
        public override BoxCollider Interlock => interlock;
        int signal=-1;

        // Pivots and stroke in deck metres. The stamp library is in mm.
        readonly struct Link
        {
            internal readonly Transform ram;
            readonly Transform piston,leaf;
            readonly Vector3 bearing,joint;
            internal Link(Transform parent,Transform leaf,Vector3 bearing,Vector3 joint,Stamp barrel,Stamp rod)
            {
                this.leaf=leaf;
                this.bearing=bearing;
                this.joint=joint;
                ram=barrel.Instance(parent);
                ram.localPosition=bearing;
                piston=rod.Instance(parent);
            }

            internal void Pose()
            {
                Vector3 point=leaf.localPosition+leaf.localRotation*joint;
                var rotation=Quaternion.LookRotation(point-bearing,Vector3.Cross(point-bearing,Vector3.right));
                ram.localRotation=piston.localRotation=rotation;
                piston.localPosition=point;
            }
        }

        Stamp Cast(string label,FreightCasting c)
        {
            var part=new Stamp(label,c);
            parts.Add(part);
            return part;
        }

        BoxCollider Contact(Transform parent,Vector3 center,Vector3 dimensions)
        {
            if(!contacts) return null;
            var box=parent.gameObject.AddComponent<BoxCollider>();
            box.center=center;
            box.size=dimensions;
            return box;
        }

        void Build()
        {
            var c=new FreightCasting();
            Frame(c);
            Cast("Stern / Pressure ring",c).Instance(Root);
            Contact(Root,new(0,-.07f,-17.45f),new(4.36f,.18f,.30f));
            Contact(Root,new(0,2.70f,-17.45f),new(4.36f,.20f,.30f));
            for(int s=-1;s<=1;s+=2)
                Contact(Root,new(s*2.05f,1.31f,-17.45f),new(.30f,2.58f,.30f));
            interlock=Contact(Root,new(0,1.28f,-17.48f),new(3.8f,2.52f,.08f));

            Console(c);
            var control=Cast("Stern / Guarded call station",c);
            c.Body(Lamp,new(0,144,-74),128,14,7,6,2);
            var indicator=Cast("Stern / Latch indication",c);
            for(int i=0;i<2;i++)
            {
                var button=control.Instance(Root);
                button.localRotation=i==0?Across:Quaternion.identity;
                button.localPosition=(i==0?InsideButton:OutsideButton)+button.localRotation*Vector3.forward*.101f;
                Contact(button,new(0,.04f,-.031f),new(.227f,.356f,.062f));
                status[i]=indicator.Instance(button).GetComponent<MeshRenderer>();
            }

            Upper(c);
            top=Cast("Stern / Upper leaf",c).Instance(Root);
            top.localPosition=new(0,2.65f,Hinge.z);
            Contact(top,new(0,-.432f,-.103f),new(3.85f,.858f,.206f));
            for(int i=-1;i<=1;i++) c.Body(Chrome,new(i*1175,-408,48),884,22,7,10,2);
            lenses=Cast("Stern / Work light lenses",c).Instance(top).GetComponent<MeshRenderer>();
            for(int i=0;i<5;i++)
            {
                Tread(c,i);
                if(i==0) OutsideSkin(c);
                var segment=Cast("Stern / Load slide "+(i+1),c).Instance(i==0?Root:bottom);
                flights[i]=segment;
                if(contacts)
                {
                    steps[i]=new GameObject("Stern / Walk "+(i+1)).transform;
                    steps[i].SetParent(i==0?Root:walk,false);
                }
                if(i==0)
                {
                    bottom=segment;
                    walk=steps[0];
                    bottom.localPosition=Hinge;
                    if(walk) walk.localPosition=Hinge;
                    Contact(walk,new(0,.93f,-.243f),new(3.83f,1.60f,.052f));
                }
                // The first slide includes the narrow pivot tread between
                // the hinge and the main plate. Other slides nest beneath it.
                float start=i==0?0:PanelStart;
                Contact(steps[i],new(0,(PanelEnd+start)*.5f,-.019f),new(2*HalfSpan(i),PanelEnd-start,.038f));
            }

            canopy=new Armor().Mount(top,true,out var upper);
            shield=new Armor().Mount(bottom,false,out var lower);
            HoodShield=upper;
            RampShield=lower;
            if(contacts)
            {
                var mount=new GameObject("Stern / Work light").transform;
                mount.SetParent(top,false);
                mount.localPosition=new(0,-.41f,.07f);
                mount.localRotation=Quaternion.Euler(47,0,0);
                work=mount.gameObject.AddComponent<Light>();
                work.type=LightType.Spot;
                work.color=new Color(.87f,.94f,1);
                work.spotAngle=90;
                work.innerSpotAngle=55;
                work.range=9;
                work.intensity=10;
                work.enabled=false;
            }

            for(int k=0;k<2;k++)
            {
                float tube=k==0?900:570;
                c.Body(Alloy,new(0,0,tube*.5f),94,94,tube,47,7);
                c.Body(Rescue,new(0,0,tube*.57f),98,98,tube*.42f,49,4);
                c.Body(Chrome,new(0,0,tube-26),107,107,42,53.5f,4);
                c.Body(Rubber,new(0,0,tube-2),91,91,14,45.5f,3);
                c.Body(Alloy,Vector3.zero,128,128,90,64,7,Across);
                var ram=Cast("Stern / Lift cylinder",c);
                c.Body(Chrome,new(0,0,-tube*.5f),57,57,tube,28.5f,4);
                c.Body(Alloy,new(0,0,-45),82,82,57,41,4);
                c.Body(Alloy,Vector3.zero,110,110,84,55,6,Across);
                c.Body(Chrome,Vector3.zero,49,49,140,24.5f,4,Across);
                var rod=Cast("Stern / Piston",c);
                for(int i=0;i<2;i++)
                {
                    float x=(i==0?-1:1)*1.998f;
                    links[2*k+i]=new Link(Root,k==0?bottom:top,new(x,k==0?1.49f:1.72f,-17.707f),
                        new(x,k==0?.37f:-.30f,-.107f),ram,rod);
                    Contact(links[2*k+i].ram,new(0,0,tube*.0005f),new(.11f,.11f,tube*.001f));
                }
            }
        }

        void Apply(Quaternion tilt,float cap,float stroke)
        {
            top.localRotation=Quaternion.Euler(99*cap,0,0);
            for(int i=1;i<flights.Length;i++)
            {
                flights[i].localPosition=new(0,i*Stroke*stroke,-i*Step);
                if(contacts) steps[i].localPosition=flights[i].localPosition;
            }
            if(contacts) walk.localRotation=tilt;
            Drape();
            // The pressure leaf doubles as the first tread. Once level,
            // the segment colliders carry walkers through the remaining stroke.
            if(interlock) interlock.enabled=Moving && !Walkable;
            int next=Moving?9:Open?6:7;
            if(next==signal) return;
            signal=next;
            foreach(var lamp in status) lamp.sharedMaterial=FreightCase.Palette[signal];
        }

        void Teardown()
        {
            UnityEngine.Object.Destroy(canopy);
            UnityEngine.Object.Destroy(shield);
            foreach(var part in parts) part.Dispose();
            parts.Clear();
        }
    }
}

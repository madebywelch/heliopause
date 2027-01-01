using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.FreightCase;

namespace Heliopause
{
    // The ground power socket behind a small hinged cover. It lies on the one
    // upright face of the hull beside the boarding stairs, the same on
    // Kestrel, 1.6 m above the ground. Lower down the belly curves away under it.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Loaded once and shared by every ship.
    internal static class PowerPort
    {
        internal readonly struct Socket
        {
            internal readonly Vector3 Seat;
            internal readonly Quaternion Facing;
            internal Socket(Vector3 seat,Quaternion facing) { Seat=seat; Facing=facing; }
            // Where the face of a fitted plug rests, out from the hull.
            internal Vector3 CableEnd => Contact+Facing*Vector3.forward*.205f;
            internal Vector3 Contact => Seat+Facing*new Vector3(0,-.012f,.006f);
        }
        internal static readonly Socket Beside=new(new(4.327f,-.565f,-2.055f),Quaternion.LookRotation(new(.9985f,0,.055f),Vector3.up));
        static readonly Vector3 hinge=new(0,.107f,.016f);
        internal const float Reach=1.9f, Approach=6, Open=112;
        static readonly (Mesh mesh,Material[] finish)[] parts=new (Mesh,Material[])[2];

        static void Load()
        {
            var c=new FreightCasting();
            // A bezel let into the skin, a dark well and a stout insulator with three pins.
            c.Body(Alloy,new(0,0,-6),236,276,34,26,6);
            c.Body(Ink,new(0,0,8),190,228,10,16,3);
            c.Body(Boot,new(0,-12,6),142,142,18,71,5);
            c.Body(Steel,new(0,-12,4),150,150,14,75,4);
            for(int i=0;i<3;i++)
            {
                float a=i*2.0944f;
                c.Body(Steel,new(34*Mathf.Sin(a),-12+34*Mathf.Cos(a),17),i==0?17:22,i==0?17:22,18,i==0?8.5f:11,3);
            }
            c.Body(Lock,new(0,-104,12),120,14,6,5,1.5f);
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Steel,new(s*62,107,14),34,13,13,6.4f,2,Quaternion.Euler(0,90,0));
                for(int t=-1;t<=1;t+=2) c.Body(Steel,new(s*104,t*124,12),11,11,5,5.5f,1);
            }
            var mesh=c.Finish("Ground power port",Palette,out var used);
            parts[0]=(mesh,used);
            // The cover, about its hinge, with a thumb latch at the free edge.
            c=new FreightCasting();
            c.Body(Shell,new(0,-106,8),184,222,9,18,3);
            c.Body(Boot,new(0,-106,1),170,208,6,14,1.5f);
            c.Body(Lock,new(0,-194,13),58,20,7,7,2);
            for(int s=-1;s<=1;s+=2) c.Body(Alloy,new(s*62,-4,4),46,26,10,5,2);
            mesh=c.Finish("Ground power cover",Palette,out used);
            parts[1]=(mesh,used);
        }

        internal static void Dispose()
        {
            for(int i=0;i<parts.Length;i++) { if(parts[i].mesh) Object.Destroy(parts[i].mesh); parts[i]=default; }
        }

        // One hull at a time, wherever that ship stands.
        internal static void Draw(in Socket at,Vector3 deck,Quaternion turn,float open)
        {
            if(!parts[0].mesh) Load();
            var pose=Matrix4x4.TRS(deck,turn,Vector3.one)*Matrix4x4.TRS(at.Seat,at.Facing,Vector3.one);
            Show(parts[0],pose);
            Show(parts[1],pose*Matrix4x4.TRS(hinge,Quaternion.Euler(-Open*Mathf.SmoothStep(0,1,open),0,0),Vector3.one));
        }

        static void Show((Mesh mesh,Material[] finish) part,in Matrix4x4 pose)
        {
            for(int i=0;i<part.finish.Length;i++)
                Graphics.RenderMesh(new RenderParams(part.finish[i]) { shadowCastingMode=ShadowCastingMode.On, receiveShadows=true },part.mesh,i,pose);
        }

        internal static bool Hit(in Socket at,Ray ray,float range,out float distance)
        {
            var back=Quaternion.Inverse(at.Facing);
            return new Bounds(new Vector3(0,0,.05f),new Vector3(.28f,.32f,.2f)).IntersectRay(new Ray(back*(ray.origin-at.Seat),back*ray.direction),out distance) &&
                distance>0 && distance<range;
        }
    }
}

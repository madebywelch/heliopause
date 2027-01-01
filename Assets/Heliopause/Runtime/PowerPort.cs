using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.FreightCase;

namespace Heliopause
{
    // The ground power socket behind a small hinged cover. It lies on the one
    // upright face of the hull beside the boarding stairs, the same on
    // Kestrel, 1.6 m above the ground. Lower down the belly curves away under it.
    internal sealed class PowerPort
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
        // Unity culls an instanced draw as one box. Keep hidden copies out
        // of the colour pass, but let them cast onto the ground in view.
        sealed class Hardware
        {
            readonly Mesh mesh;
            readonly Material[] finishes;
            readonly List<Matrix4x4> visible=new(), hidden=new();

            internal Hardware(Mesh mesh,Material[] source,bool clean=false)
            {
                this.mesh=mesh;
                finishes=new Material[source.Length];
                for(int i=0;i<source.Length;i++) finishes[i]=HomeParts.Hardware(source[i],clean);
            }

            internal void Add(in Matrix4x4 pose,bool seen) => (seen?visible:hidden).Add(pose);

            internal void Flush()
            {
                Show(visible,ShadowCastingMode.On);
                Show(hidden,ShadowCastingMode.ShadowsOnly);
            }

            void Show(List<Matrix4x4> poses,ShadowCastingMode shadows)
            {
                if(poses.Count==0) return;
                for(int i=0;i<finishes.Length;i++)
                {
                    var look=new RenderParams(finishes[i]) { shadowCastingMode=shadows, receiveShadows=true };
                    Submit(look,mesh,i,poses);
                }
                poses.Clear();
            }

            internal void Dispose(bool ownMesh)
            {
                foreach(var m in finishes) Object.Destroy(m);
                if(ownMesh) Object.Destroy(mesh);
            }
        }

        Hardware bezel,cover,receiver;
        readonly List<Matrix4x4>[] plugs={new(),new(),new()};
        readonly List<Matrix4x4> shadows=new();
        readonly Plane[] planes=new Plane[6];
        MaterialPropertyBlock plugged;
        bool crane;

        internal void Begin(Camera eyes,bool crane)
        {
            this.crane=crane;
            GeometryUtility.CalculateFrustumPlanes(eyes,planes);
        }

        // Half a metre encloses the open lid, receiver or plug about its seat.
        bool Seen(in Matrix4x4 pose) => crane ||
            GeometryUtility.TestPlanesAABB(planes,new Bounds(pose.GetColumn(3),Vector3.one));

        void Load()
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
            bezel=new Hardware(mesh,used);
            // The cover, about its hinge, with a thumb latch at the free edge.
            c=new FreightCasting();
            c.Body(Shell,new(0,-106,8),184,222,9,18,3);
            c.Body(Boot,new(0,-106,1),170,208,6,14,1.5f);
            c.Body(Lock,new(0,-194,13),58,20,7,7,2);
            for(int s=-1;s<=1;s+=2) c.Body(Alloy,new(s*62,-4,4),46,26,10,5,2);
            mesh=c.Finish("Ground power cover",Palette,out used);
            cover=new Hardware(mesh,used);
        }

        internal void Dispose()
        {
            bezel?.Dispose(true);
            cover?.Dispose(true);
            receiver?.Dispose(false); // FuelCellKit owns the mesh.
        }

        internal void Add(in Socket at,Vector3 deck,Quaternion turn,float open)
        {
            if(bezel==null) Load();
            var pose=Matrix4x4.TRS(deck,turn,Vector3.one)*Matrix4x4.TRS(at.Seat,at.Facing,Vector3.one);
            bool seen=Seen(pose);
            bezel.Add(pose,seen);
            cover.Add(pose*Matrix4x4.TRS(hinge,Quaternion.Euler(-Open*Mathf.SmoothStep(0,1,open),0,0),Vector3.one),seen);
        }

        internal void Receiver(in Matrix4x4 pose)
        {
            if(receiver==null)
            {
                var (mesh,finish)=FuelCellKit.Receiver();
                receiver=new Hardware(mesh,finish,true);
            }
            receiver.Add(pose,Seen(pose));
        }

        internal void Plug(in Matrix4x4 pose,float distance)
        {
            if(Seen(pose)) plugs[distance<13?0:distance<46?1:2].Add(pose);
            if(distance<95) shadows.Add(pose);
        }

        const int Limit=128;
        static void Submit(RenderParams look,Mesh mesh,int slot,List<Matrix4x4> poses)
        {
            for(int start=0;start<poses.Count;start+=Limit)
                Graphics.RenderMeshInstanced(look,mesh,slot,poses,Mathf.Min(Limit,poses.Count-start),start);
        }

        internal void Flush()
        {
            bezel?.Flush();
            cover?.Flush();
            receiver?.Flush();
            for(int level=0;level<plugs.Length;level++)
            {
                var poses=plugs[level];
                if(poses.Count==0) continue;
                HomeParts.Load();
                if(plugged==null)
                {
                    plugged=new MaterialPropertyBlock();
                    var room=new Vector4[Limit];
                    System.Array.Fill(room,new Vector4(0,0,0,1));
                    plugged.SetVectorArray("_HomeRoom",room);
                }
                var look=new RenderParams(HomeParts.Solid) { matProps=plugged, shadowCastingMode=ShadowCastingMode.Off, receiveShadows=true, layer=Sightlines.Landscape };
                Submit(look,HomeParts.Of(HomeParts.Part.Plug,level),0,poses);
                poses.Clear();
            }
            if(shadows.Count==0) return;
            HomeParts.Load();
            var cast=new RenderParams(HomeParts.Caster) { shadowCastingMode=ShadowCastingMode.ShadowsOnly, receiveShadows=false, layer=Sightlines.Landscape };
            Submit(cast,HomeParts.Shade(HomeParts.Part.Plug),0,shadows);
            shadows.Clear();
        }

        internal static bool Hit(in Socket at,Ray ray,float range,out float distance)
        {
            var back=Quaternion.Inverse(at.Facing);
            return new Bounds(new Vector3(0,0,.05f),new Vector3(.28f,.32f,.2f)).IntersectRay(new Ray(back*(ray.origin-at.Seat),back*ray.direction),out distance) &&
                distance>0 && distance<range;
        }
    }
}

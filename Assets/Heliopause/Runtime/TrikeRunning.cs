using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // A wheel whose tread settles flat against the ground as it rolls. The
    // rim stays round. A ring of radial bones moves the casing between them.
    internal sealed class TrikeTyre
    {
        const int Ring=24;
        const float Bead=.190f, Tread=.252f, Arc=360f/Ring;
        readonly Transform wheel;
        readonly Transform[] bones=new Transform[Ring+1];
        readonly float[] dents=new float[Ring];
        float angle,squash=-1,seen=-1,leant;

        internal TrikeTyre(Transform wheel,Mesh mesh,Material[] surfaces)
        {
            this.wheel=wheel;
            var binds=new Matrix4x4[Ring+1];
            for(int i=0;i<=Ring;i++)
            {
                var bone=new GameObject(i<Ring?"Casing "+i:"Rim").transform;
                bone.SetParent(wheel,false);
                if(i<Ring) bone.localRotation=Quaternion.Euler(i*Arc,0,0);
                binds[i]=Matrix4x4.Rotate(Quaternion.Inverse(bone.localRotation));
                bones[i]=bone;
            }
            // Two motors share one mesh.
            if(mesh.bindposeCount==0)
            {
                Weigh(mesh);
                mesh.bindposes=binds;
                mesh.UploadMeshData(true);
            }
            var skin=wheel.gameObject.AddComponent<SkinnedMeshRenderer>();
            skin.bones=bones;
            skin.rootBone=wheel;
            skin.quality=SkinQuality.Bone4;
            skin.sharedMaterials=surfaces;
            skin.sharedMesh=mesh;
            skin.localBounds=mesh.bounds;
        }

        static void Weigh(Mesh mesh)
        {
            var points=mesh.vertices;
            var weights=new BoneWeight[points.Length];
            for(int i=0;i<points.Length;i++)
            {
                var p=points[i];
                float grip=Mathf.Clamp01((Mathf.Sqrt(p.y*p.y+p.z*p.z)-Bead)/(Tread-Bead));
                grip*=grip*(3-2*grip);
                float turn=Mathf.Repeat(Mathf.Atan2(p.z,p.y)*Mathf.Rad2Deg/Arc,Ring);
                int a=Mathf.Min((int)turn,Ring-1);
                turn-=a;
                weights[i]=new BoneWeight{boneIndex0=a,weight0=grip*(1-turn),boneIndex1=(a+1)%Ring,weight1=grip*turn,
                    boneIndex2=Ring,weight2=1-grip};
            }
            mesh.boneWeights=weights;
        }

        internal void Roll(float degrees)
        {
            angle=Mathf.Repeat(angle+degrees,360);
            wheel.localRotation=Quaternion.Euler(angle,0,0);
        }

        // The road cuts a chord across the tread. The casing bulges sideways
        // beside the patch by what the carcass loses in height.
        internal void Press(float depth,Vector3 up)
        {
            // The arm, fork and chassis all tilt the wheel's frame. The patch
            // stays on the road.
            up=Quaternion.Inverse(wheel.parent.rotation)*up;
            float lean=Mathf.Atan2(-up.z,up.y)*Mathf.Rad2Deg;
            if(squash==depth && seen==angle && leant==lean) return;
            leant=lean;
            squash=depth;
            seen=angle;
            for(int i=0;i<Ring;i++)
            {
                float down=Mathf.Cos((angle+lean+i*Arc+180)*Mathf.Deg2Rad);
                float dent=down>.5f?Mathf.Max(0,TrikeModel.Radius-(TrikeModel.Radius-depth)/down):0;
                if(dent==dents[i]) continue;
                dents[i]=dent;
                var bone=bones[i];
                bone.localPosition=bone.localRotation*new Vector3(0,-dent,0);
                bone.localScale=new(1+2.6f*dent,1,1);
            }
        }
    }

    // A pair of flexible brake lines between fixed ferrules. Each keeps its
    // length, so a closing gap bows it outward.
    internal sealed class TrikeLines
    {
        const int Rings=15, Sides=8;
        const float Width=.0043f;
        readonly Mesh mesh;
        readonly GameObject body;
        readonly Vector3[] vertices=new Vector3[2*Rings*Sides],normals=new Vector3[2*Rings*Sides];
        readonly float length;

        internal TrikeLines(Transform parent,string name,Material finish,float length)
        {
            this.length=length;
            mesh=new Mesh{name=name};
            mesh.MarkDynamic();
            mesh.vertices=vertices;
            var strip=new int[2*(Rings-1)*Sides*6];
            int k=0;
            for(int line=0;line<2;line++)
                for(int i=0;i<Rings-1;i++)
                    for(int j=0;j<Sides;j++)
                    {
                        int a=(line*Rings+i)*Sides+j, b=(line*Rings+i)*Sides+(j+1)%Sides;
                        strip[k++]=a; strip[k++]=b; strip[k++]=a+Sides;
                        strip[k++]=b; strip[k++]=b+Sides; strip[k++]=a+Sides;
                    }
            mesh.triangles=strip;
            body=new GameObject(name);
            body.transform.SetParent(parent,false);
            body.AddComponent<MeshFilter>().sharedMesh=mesh;
            body.AddComponent<MeshRenderer>().sharedMaterial=finish;
        }

        // Both ferrules point down the line. Bow is the side it relaxes to.
        internal void Span(int line,Vector3 from,Vector3 to,Vector3 bow)
        {
            var chord=to-from;
            float gap=chord.magnitude;
            bow=Vector3.ProjectOnPlane(bow,chord).normalized;
            float slack=Mathf.Sqrt(Mathf.Max(0,length-gap)*gap/1.5f), lead=gap*.36f;
            Vector3 a=from+Vector3.down*lead+bow*slack, b=to+Vector3.up*lead+bow*slack;
            var flat=Vector3.Cross(chord,bow).normalized;
            for(int i=0;i<Rings;i++)
            {
                float t=(float)i/(Rings-1),u=1-t;
                var p=from*(u*u*u)+a*(3*u*u*t)+b*(3*u*t*t)+to*(t*t*t);
                var along=((a-from)*(u*u)+(b-a)*(2*u*t)+(to-b)*(t*t)).normalized;
                var side=Vector3.ProjectOnPlane(flat,along).normalized;
                var other=Vector3.Cross(along,side);
                for(int j=0;j<Sides;j++)
                {
                    float q=j*2*Mathf.PI/Sides;
                    int k=(line*Rings+i)*Sides+j;
                    normals[k]=side*Mathf.Cos(q)+other*Mathf.Sin(q);
                    vertices[k]=p+normals[k]*Width;
                }
            }
        }

        internal void Upload()
        {
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.RecalculateBounds();
        }

        internal void Dispose()
        {
            TrikeModel.Release(body);
            TrikeModel.Release(mesh);
        }
    }
}

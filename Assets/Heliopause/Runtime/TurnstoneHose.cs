using System;
using UnityEngine;

namespace Heliopause
{
    // The hose between the drive and the fore side of the tower. It gives as the drive runs, so its bow is
    // drawn anew for every height, from the same points as in the drawing.
    sealed class TurnstoneHose : IDisposable
    {
        const float Radius=.034f, Floor=1.22f, Well=2.35f, Slide=2.58f;
        const int Sides=12, Smooth=8, Pins=8, Rings=(Pins-1)*Smooth+1;
        readonly ChannelRig rig;
        readonly Mesh mesh=new(){name="Drive hose"};
        readonly Vector3[] points=new Vector3[Rings*Sides], normals=new Vector3[Rings*Sides];
        readonly Vector3[] pins=new Vector3[Pins];
        internal readonly MeshRenderer Skin;

        internal TurnstoneHose(ChannelRig rig,Material rubber)
        {
            this.rig=rig;
            var hose=new GameObject("Drive hose",typeof(MeshFilter));
            hose.transform.SetParent(rig.Root,false);
            hose.GetComponent<MeshFilter>().sharedMesh=mesh;
            Skin=hose.AddComponent<MeshRenderer>();
            Skin.sharedMaterial=rubber;
            Draw();
            var triangles=new int[(Rings-1)*Sides*6];
            for(int i=0,t=0;i<Rings-1;i++)
                for(int k=0;k<Sides;k++,t+=6)
                {
                    int a=i*Sides+k, b=i*Sides+(k+1)%Sides;
                    (triangles[t],triangles[t+1],triangles[t+2])=(a,a+Sides,b);
                    (triangles[t+3],triangles[t+4],triangles[t+5])=(b,a+Sides,b+Sides);
                }
            mesh.triangles=triangles;
            // The whole run of the drive.
            mesh.bounds=new Bounds(new(-.25f,3.1f,Well+.45f),new(.7f,5.4f,.8f));
        }

        // Middle of the hose in ship axes, from the drive to its clamp on the tower. t runs from 0 to 1.
        internal Vector3 Along(float t)
        {
            float at=Mathf.Clamp01(t)*(Pins-1);
            int i=Mathf.Min((int)at,Pins-2);
            at-=i;
            Vector3 a=pins[Mathf.Max(0,i-1)], b=pins[i], c=pins[i+1], d=pins[Mathf.Min(Pins-1,i+2)];
            return .5f*(2*b+(c-a)*at+(2*a-5*b+4*c-d)*(at*at)+(3*b-a-3*c+d)*(at*at*at));
        }

        internal void Draw()
        {
            float up=rig["drive"]-Floor;
            Vector3 a=new(-.345f,up+1.29f,Well+.35f), e=new(-.17f,4.85f-Floor-Slide*(1-rig["tower"]),Well+.545f);
            // Both ends shake with the tower.
            var mast=rig.At("Drive").parent;
            a=mast.localRotation*a+mast.localPosition;
            e=mast.localRotation*e+mast.localPosition;
            float dip=Mathf.Min(a.y,e.y)-.34f;
            pins[0]=a;
            pins[1]=a+new Vector3(-.03f,-.03f,.06f);
            pins[2]=new(-.39f,a.y-.14f,Well+.455f);
            pins[3]=new(-.385f,Mathf.Max(dip+.16f,a.y-.5f),Well+.465f);
            pins[4]=new(-.28f,dip,Well+.47f);
            pins[5]=new(-.18f,dip+.15f,Well+.48f);
            pins[6]=e+Vector3.down*.09f;
            pins[7]=e;
            var side=Vector3.right;
            for(int i=0;i<Rings;i++)
            {
                var way=(Along((i+1f)/(Rings-1))-Along((i-1f)/(Rings-1))).normalized;
                side=(side-way*Vector3.Dot(side,way)).normalized;
                var other=Vector3.Cross(way,side);
                var middle=Along(i/(Rings-1f));
                for(int k=0;k<Sides;k++)
                {
                    float turn=2*Mathf.PI*k/Sides;
                    var n=side*Mathf.Cos(turn)+other*Mathf.Sin(turn);
                    normals[i*Sides+k]=n;
                    points[i*Sides+k]=middle+n*Radius;
                }
            }
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
        }

        public void Dispose()
        {
            if(Application.isPlaying) UnityEngine.Object.Destroy(mesh);
            else UnityEngine.Object.DestroyImmediate(mesh);
        }
    }
}

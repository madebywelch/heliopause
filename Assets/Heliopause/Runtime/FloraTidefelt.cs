using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Fuel at flood, air at ebb. Use the same reference orbits for every
    // visit so waiting for a different tide never moves the colonies.
    internal readonly struct Tidefelt
    {
        internal readonly float Low,High;
        internal readonly double Ebb,Flood;

        internal Tidefelt(LifeLake lake,LifeLake.Mouth mouth)
        {
            Low=High=lake.PoolLevel(mouth,0);
            Ebb=Flood=0;
            for(double t=300;t<130000;t+=300)
            {
                float y=lake.PoolLevel(mouth,t);
                if(y<Low) (Low,Ebb)=(y,t);
                if(y>High) (High,Flood)=(y,t);
            }
        }

        internal bool Feeds(float height) => height>Low && height<High;
    }

    public sealed partial class FloraField
    {
        readonly Collider[] walls=new Collider[64];
        readonly HashSet<Mesh> coated=new(), nearby=new();
        Mesh feltMesh;
        Material sulphur;
        LifeLake feltLake;
        LifeLake.Mouth lip;
        Tidefelt tide;

        void ShowFelt()
        {
            var offset=game.Rotation*game.eyes.transform.position;
            var lake=LifeLake.Nearest(east+offset.x,north+offset.z,9,out var mouth);
            if(lake==null || mouth.Tower || height+offset.y>mouth.Height+1) return;
            if(lake!=feltLake || lip.Seed!=mouth.Seed)
            {
                feltLake=lake;
                lip=mouth;
                tide=new Tidefelt(lake,mouth);
                coated.Clear();
            }
            var turn=Quaternion.Inverse(game.Rotation);
            var origin=turn*new Vector3((float)(lip.East-east),tide.Low-height,
                (float)ImpactField.Wrap(LifeLake.Home,lip.North-north));
            var pose=Matrix4x4.TRS(origin,turn,Vector3.one);
            float span=tide.High-tide.Low;
            int count=Physics.OverlapSphereNonAlloc(origin+turn*Vector3.up*(span*.5f),5.6f,walls,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            nearby.Clear();
            for(int i=0;i<count;i++)
                if(walls[i] is MeshCollider c && c.sharedMesh && c.sharedMesh.name=="Dug ground")
                    nearby.Add(c.sharedMesh);
            if(nearby.Count==0) return;
            if(!feltMesh)
            {
                feltMesh=new Mesh { name="Tidefelt",indexFormat=IndexFormat.UInt32 };
                sulphur=new Material(Resources.Load<Shader>("Tidefelt"));
            }
            if(!coated.SetEquals(nearby)) GrowFelt(pose.inverse,count,span);
            if(feltMesh.vertexCount>0)
                Graphics.RenderMesh(new RenderParams(sulphur) { layer=Sightlines.Landscape,shadowCastingMode=ShadowCastingMode.Off },feltMesh,0,pose);
        }

        // Copy only the bell faces when a contour is published. GroundContour
        // marks the natural walls with negative soil depth, excluding spoil.
        void GrowFelt(Matrix4x4 local,int count,float span)
        {
            coated.Clear();
            var points=new List<Vector3>();
            var normals=new List<Vector3>();
            var faces=new List<int>();
            var uv=new List<Vector2>();
            void Add(Vector3 p,Vector3 n,float thread)
            {
                points.Add(p);
                normals.Add(n);
                uv.Add(new Vector2(p.y/span,thread));
            }
            for(int i=0;i<count;i++)
            {
                if(walls[i] is not MeshCollider c || !nearby.Contains(c.sharedMesh) || !coated.Add(c.sharedMesh)) continue;
                var transformToBell=local*c.transform.localToWorldMatrix;
                using var data=Mesh.AcquireReadOnlyMeshData(c.sharedMesh);
                var vertices=data[0].GetVertexData<GroundVertex>();
                var indices=data[0].GetIndexData<int>();
                var map=new int[vertices.Length];
                for(int j=0;j<vertices.Length;j++)
                {
                    var v=vertices[j];
                    if(v.ground.y>=0 || v.normal.y>.3f) continue;
                    var p=transformToBell.MultiplyPoint3x4(v.position);
                    if(p.y<-.4f || p.y>span+.4f || Abs(new Vector2(p.x,p.z).magnitude-RimePit.Radius)>.32f) continue;
                    Vector3 n=v.normal;
                    // Thickness follows the place, so neighbouring meshes meet without a crack.
                    p+=n*(.004f+.03f*OceanWorld.Noise(p*4));
                    map[j]=points.Count+1;
                    Add(p,n,0);
                }
                for(int j=0;j<indices.Length;j+=3)
                {
                    int a=map[indices[j]]-1,b=map[indices[j+1]]-1,d=map[indices[j+2]]-1;
                    if(a<0 || b<0 || d<0) continue;
                    faces.Add(a); faces.Add(b); faces.Add(d);
                    Hang(a,b,d);
                }
            }
            // Soft strings of sulphur threads. They gather in patches, long
            // beside long, and end above low water.
            void Hang(int a,int b,int d)
            {
                Vector3 pa=points[a],ab=points[b]-pa,ad=points[d]-pa,middle=pa+(ab+ad)/3;
                float patch=SmoothStep(0,1,InverseLerp(.38f,.68f,OceanWorld.Noise(new Vector3(middle.x*3,middle.y*5,middle.z*3))));
                uint seed=unchecked(lip.Seed+(uint)RoundToInt(middle.x*500)*73856093u+
                    (uint)RoundToInt(middle.y*500)*19349663u+(uint)RoundToInt(middle.z*500)*83492791u);
                float Next() => OceanWorld.Hash(unchecked(seed+=7919));
                int strings=FloorToInt(Vector3.Cross(ab,ad).magnitude*.5f*Lerp(50,900,patch)+Next());
                for(int k=0;k<strings;k++)
                {
                    float u=Next(),w=Next();
                    if(u+w>1) (u,w)=(1-u,1-w);
                    var root=pa+ab*u+ad*w;
                    float level=root.y/span;
                    float reach=Next(),drop=Min(root.y-.03f,.05f+.35f*reach*Lerp(.3f,1,patch));
                    float girth=.003f+.0035f*Next(),shade=.65f+.35f*Next(),sway=.03f*(Next()-.5f);
                    if(level is <.3f or >.75f || drop<.04f) continue;
                    var n=Vector3.Lerp(Vector3.Lerp(normals[a],normals[b],u),normals[d],w).normalized;
                    var across=Vector3.Cross(n,Vector3.up).normalized;
                    // Free below an overhang, lying on the wall where it slopes out.
                    var fall=n.y>0?Vector3.ProjectOnPlane(Vector3.down,n).normalized:Vector3.down;
                    int start=points.Count;
                    for(int m=0;m<4;m++)
                    {
                        float t=m/3f;
                        var p=root+fall*(drop*t)+n*(m==0?0:.024f)+across*(sway*t*t);
                        if(m==3) { Add(p,n,shade); break; }
                        var side=across*(girth*(1-.2f*m));
                        Add(p-side,n-across*.8f,shade);
                        Add(p+side,n+across*.8f,shade);
                        int q=start+2*m;
                        faces.Add(q); faces.Add(q+1); faces.Add(q+2);
                        if(m<2) { faces.Add(q+1); faces.Add(q+3); faces.Add(q+2); }
                    }
                }
            }
            feltMesh.Clear();
            feltMesh.SetVertices(points);
            feltMesh.SetNormals(normals);
            feltMesh.SetUVs(0,uv);
            feltMesh.SetTriangles(faces,0);
        }
    }
}

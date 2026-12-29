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
                    uint seed=unchecked(lip.Seed+(uint)j*7919);
                    p+=n*(.006f+.012f*OceanWorld.Hash(seed));
                    map[j]=points.Count+1;
                    Add(p,n,0);
                    if(n.y>-.04f || !tide.Feeds(tide.Low+p.y) || p.y/span is <.34f or >.74f) continue;
                    var across=Vector3.Cross(n,Vector3.up).normalized;
                    for(int k=0;k<3;k++)
                    {
                        seed+=7;
                        var root=p+across*(.024f*(k-1));
                        float drop=Min(p.y,.05f+.35f*OceanWorld.Hash(seed));
                        var width=across*(.003f+.005f*OceanWorld.Hash(seed+1));
                        int start=points.Count;
                        Add(root-width,n,1);
                        Add(root+width,n,1);
                        Add(root+Vector3.down*drop+n*.013f,n,1);
                        faces.Add(start); faces.Add(start+1); faces.Add(start+2);
                    }
                }
                for(int j=0;j<indices.Length;j+=3)
                {
                    int a=map[indices[j]],b=map[indices[j+1]],d=map[indices[j+2]];
                    if(a==0 || b==0 || d==0) continue;
                    faces.Add(a-1); faces.Add(b-1); faces.Add(d-1);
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

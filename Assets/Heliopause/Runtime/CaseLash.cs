using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The strap over a case that somebody has lashed to the rails in the floor of the
    // Dray. The manifest knows only that it is lashed. Where the two ends sit follows
    // from the place of the case. In ship axes, like everything in ShipCargo.
    sealed class CaseLash
    {
        // Tools/Blender/dray/hold.py, hold_deck.
        static readonly float[] rails={ -2.075f,-.36f,.72f,2.075f };
        const float Aft=-8.38f, Fore=4.49f, Half=.024f, Thick=.004f;
        // The middle of the highest case that a strap still goes over.
        const float Top=1.6f;

        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static Material web;
        readonly GameObject band;
        readonly Mesh mesh;
        Pose? laid;

        internal static bool Reaches(ShipType ship,in Pose at) => ship==ShipType.Dray &&
            at.position.z-Half>Aft && at.position.z+Half<Fore && Abs(at.position.x)<2.4f && at.position.y>0 && at.position.y<Top;

        internal CaseLash(Transform frame)
        {
            if(!web) web=HullFinish.Create("Lashing webbing",HullFinish.Kind.Cloth,HullFinish.Place.Case,HullFinish.Rgb(0xd8661f),HullFinish.Rgb(0xd8661f),0,.85f,0);
            mesh=new Mesh { name="Case lashing" };
            band=new GameObject(mesh.name);
            band.transform.SetParent(frame,false);
            band.AddComponent<MeshFilter>().sharedMesh=mesh;
            band.AddComponent<MeshRenderer>().sharedMaterial=web;
        }

        internal void Show(Pose? at)
        {
            if(band.activeSelf!=at.HasValue) band.SetActive(at.HasValue);
            if(at is not Pose pose || laid is Pose old && old.position==pose.position && old.rotation==pose.rotation) return;
            laid=pose;
            Lay(pose);
        }

        internal void Dispose()
        {
            if(band) { band.SetActive(false); Object.Destroy(band); }
            Object.Destroy(mesh);
        }

        // Across the ship, taut from a rail over the edges of the case to the other rail.
        void Lay(in Pose at)
        {
            var corners=new Vector3[8];
            float low=float.PositiveInfinity, high=float.NegativeInfinity;
            for(int i=0;i<8;i++)
            {
                corners[i]=at.position+at.rotation*Vector3.Scale(FreightCase.Size*.5f,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                (low,high)=(Min(low,corners[i].x),Max(high,corners[i].x));
            }
            // Only the slice of the case that lies under the band carries it.
            var slice=new List<Vector2>();
            foreach(float z in new[]{ at.position.z-Half,at.position.z+Half })
                for(int i=0;i<8;i++)
                    for(int bit=1;bit<8;bit<<=1)
                    {
                        var (a,b)=(corners[i],corners[i|bit]);
                        if((i&bit)==0 && (a.z-z)*(b.z-z)<0) slice.Add(Vector3.Lerp(a,b,(z-a.z)/(b.z-a.z)));
                    }
            foreach(var c in corners) if(Abs(c.z-at.position.z)<=Half) slice.Add(c);
            float left=float.PositiveInfinity, right=float.NegativeInfinity;
            foreach(var p in slice) (left,right)=(Min(left,p.x),Max(right,p.x));
            // A case against the wall stands on the last rail or past it. There the strap goes straight down.
            var (port,starboard)=(new Vector2(left-.01f,0),new Vector2(right+.01f,0));
            for(int i=0;i<rails.Length;i++) if(rails[i]<low) port.x=rails[i];
            for(int i=rails.Length-1;i>=0;i--) if(rails[i]>high) starboard.x=rails[i];
            slice.Add(starboard);
            slice.Sort((a,b)=>a.x!=b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            // The upper side of all of it.
            var path=new List<Vector2> { port };
            foreach(var p in slice)
            {
                if((p-path[^1]).sqrMagnitude<1e-6f) continue;
                while(path.Count>1 && Cross(path[^1]-path[^2],p-path[^1])>=0) path.RemoveAt(path.Count-1);
                path.Add(p);
            }
            Weave(path,at.position.z);
        }

        static float Cross(Vector2 a,Vector2 b) => a.x*b.y-a.y*b.x;

        void Weave(List<Vector2> path,float z)
        {
            var points=new List<Vector3>();
            var normals=new List<Vector3>();
            var faces=new List<int>();
            void Face(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
            {
                int n=points.Count;
                var up=Vector3.Cross(b-a,c-a).normalized;
                foreach(var p in new[]{ a,b,c,d }) { points.Add(p); normals.Add(up); }
                foreach(int i in new[]{ 0,1,2,0,2,3 }) faces.Add(n+i);
            }
            static Vector2 Out(Vector2 a,Vector2 b) => new Vector2(a.y-b.y,b.x-a.x).normalized;
            var outer=new Vector2[path.Count];
            for(int i=0;i<path.Count;i++)
            {
                var before=i>0 ? Out(path[i-1],path[i]) : Out(path[0],path[1]);
                var after=i<path.Count-1 ? Out(path[i],path[i+1]) : before;
                var middle=(before+after).normalized;
                outer[i]=path[i]+middle*(Thick/Max(.5f,Vector2.Dot(middle,before)));
            }
            for(int i=1;i<path.Count;i++)
            {
                Vector3 At(Vector2 p,int side) => new(p.x,p.y,z+side*Half);
                var (a,b,c,d)=(path[i-1],path[i],outer[i-1],outer[i]);
                Face(At(c,-1),At(c,1),At(d,1),At(d,-1));
                Face(At(a,-1),At(b,-1),At(b,1),At(a,1));
                Face(At(a,-1),At(c,-1),At(d,-1),At(b,-1));
                Face(At(a,1),At(b,1),At(d,1),At(c,1));
            }
            mesh.Clear();
            mesh.indexFormat=IndexFormat.UInt16;
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetUVs(0,new Vector2[points.Count]);
            mesh.SetTriangles(faces,0);
            mesh.RecalculateBounds();
        }
    }
}

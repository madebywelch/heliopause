using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // A cable that lies where it was dropped. One tube through a line of
    // points, with nothing solid in it for a boot or a wheel to catch.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // One jacket for every cable, shed with the homes.
    internal sealed class HomeCord : IDisposable
    {
        const int Sides=9;
        static Material jacket;
        readonly GameObject body;
        readonly MeshRenderer skin;
        readonly Mesh mesh;
        readonly List<Vector3> vertices=new(), normals=new();
        readonly List<int> triangles=new();

        internal HomeCord(string name,Transform parent)
        {
            body=new GameObject(name);
            body.transform.SetParent(parent,false);
            mesh=new Mesh { name=name };
            mesh.MarkDynamic();
            body.AddComponent<MeshFilter>().sharedMesh=mesh;
            skin=body.AddComponent<MeshRenderer>();
            jacket??=HullFinish.Create("Home cable",HullFinish.Kind.Rubber,HullFinish.Place.Home,HullFinish.Rgb(0x1d2123),HullFinish.Rgb(0x1d2123),0,.62f,0);
            skin.sharedMaterial=jacket;
            skin.shadowCastingMode=ShadowCastingMode.On;
        }

        internal bool Visible { set { if(body && body.activeSelf!=value) body.SetActive(value); } }
        // Gone with the home that it lay in.
        internal bool Lost => !body;
        internal void Clear() { vertices.Clear(); normals.Clear(); triangles.Clear(); }

        internal void Add(List<Vector3> path,float radius)
        {
            if(path.Count<2) return;
            var axis=Vector3.zero;
            int first=vertices.Count;
            for(int i=0;i<path.Count;i++)
            {
                var way=(path[Min(i+1,path.Count-1)]-path[Max(i-1,0)]).normalized;
                if(i==0) axis=Vector3.Cross(way,Abs(way.y)<.9f?Vector3.up:Vector3.right);
                axis=Vector3.ProjectOnPlane(axis,way).normalized;
                var other=Vector3.Cross(way,axis);
                for(int k=0;k<Sides;k++)
                {
                    float a=2*PI*k/Sides;
                    var n=axis*Cos(a)+other*Sin(a);
                    normals.Add(n);
                    vertices.Add(path[i]+n*radius);
                    if(i==0) continue;
                    int p=first+(i-1)*Sides+k, q=first+(i-1)*Sides+(k+1)%Sides;
                    triangles.Add(p); triangles.Add(q); triangles.Add(p+Sides);
                    triangles.Add(q); triangles.Add(q+Sides); triangles.Add(p+Sides);
                }
            }
        }

        internal void Present()
        {
            mesh.Clear();
            mesh.indexFormat=vertices.Count>65000?IndexFormat.UInt32:IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles,0);
            mesh.RecalculateBounds();
            skin.enabled=triangles.Count>0;
        }

        public void Dispose()
        {
            if(mesh) Object.Destroy(mesh);
            if(body) Object.Destroy(body);
        }
        internal static void Shed() { if(jacket) Object.Destroy(jacket); jacket=null; }

        // The same along a way with corners. As it tightens the ground lets go
        // of it from the start on, until it is one straight line.
        internal static void Haul(List<Vector3> path,List<Vector3> way,Vector3 leave,Vector3 arrive,float radius,float slack,float tight,float shiver,Func<Vector3,float> floor)
        {
            path.Clear();
            Vector3 from=way[0], to=way[^1];
            float span=0;
            for(int i=1;i<way.Count;i++) span+=new Vector2(way[i].x-way[i-1].x,way[i].z-way[i-1].z).magnitude;
            int count=Clamp(CeilToInt(span/.2f),10,160), leg=1;
            float reach=Min(1.15f,span*.42f), bends=Max(1,span/9), passed=0;
            Vector3 along=Vector3.forward;
            float Leg(int i)
            {
                var flat=new Vector3(way[i].x-way[i-1].x,0,way[i].z-way[i-1].z);
                float d=flat.magnitude;
                if(d>.001f) along=flat/d;
                return d;
            }
            float here=Leg(1);
            path.Add(from);
            path.Add(from+Vector3.Lerp(leave,along,tight)*.05f);
            for(int i=1;i<count;i++)
            {
                float t=i/(float)count, s=t*span;
                while(s>passed+here && leg<way.Count-1) { passed+=here; here=Leg(++leg); }
                var line=way[leg-1]+along*(s-passed);
                line.y=Lerp(from.y,to.y,t);
                var side=new Vector3(along.z,0,-along.x);
                // It sways less near a corner, or it would lie in the wall.
                float free=Min(s-(leg>1?passed:0),(leg<way.Count-1?passed+here:span)-s);
                var p=line+side*(slack*Min(1,Max(0,free)/2.5f)*Sin(2*PI*bends*t+.7f));
                float a=Clamp01(1-s/reach), b=Clamp01(1-(span-s)/reach);
                p+=leave*(.24f*a*a*(1-a)*4)+arrive*(.24f*b*b*(1-b)*4);
                p.y=Min(from.y,to.y);
                float y=floor(p+Vector3.up*.3f)+radius*.8f;
                if(a>0) y=Lerp(y,Max(y,from.y),a*a);
                if(b>0) y=Lerp(y,Max(y,to.y),b*b);
                p.y=y;
                float lift=SmoothStep(0,1,2*tight-t);
                if(lift>0)
                {
                    line.y=Max(line.y,floor(line+Vector3.up*.3f)+radius*.8f)+shiver*Sin(PI*t);
                    p=Vector3.Lerp(p,line,lift);
                }
                path.Add(p);
            }
            path.Add(to+arrive*.05f);
            path.Add(to);
            for(int pass=0;pass<2;pass++)
                for(int i=2;i<path.Count-2;i++)
                {
                    var p=path[i];
                    p.y=Max(p.y,(path[i-1].y+2*p.y+path[i+1].y)/4);
                    path[i]=p;
                }
        }

        // Down from one end, along the ground and up to the other. Slack lies
        // in long bends, and less of it the further the cable is drawn out.
        internal static void Route(List<Vector3> path,Vector3 from,Vector3 leave,Vector3 to,Vector3 arrive,float radius,float slack,Func<Vector3,float> floor)
        {
            path.Clear();
            var flat=new Vector3(to.x-from.x,0,to.z-from.z);
            float span=flat.magnitude;
            var along=span>.01f?flat/span:Vector3.forward;
            var side=new Vector3(along.z,0,-along.x);
            int count=Clamp(CeilToInt(span/.22f),10,160);
            float reach=Min(1.15f,span*.42f), bends=Max(1,span/9);
            path.Add(from);
            path.Add(from+leave*.05f);
            for(int i=1;i<count;i++)
            {
                float t=i/(float)count, s=t*span;
                float sway=slack*Min(1,Min(s,span-s)/2.5f);
                var p=from+along*s+side*(sway*Sin(2*PI*bends*t+.7f));
                // Both ends swing out along their socket before they fall.
                float a=Clamp01(1-s/reach), b=Clamp01(1-(span-s)/reach);
                p+=leave*(.24f*a*a*(1-a)*4)+arrive*(.24f*b*b*(1-b)*4);
                float y=floor(p+Vector3.up*.3f)+radius*.8f;
                if(a>0) y=Lerp(y,Max(y,from.y),a*a);
                if(b>0) y=Lerp(y,Max(y,to.y),b*b);
                path.Add(new Vector3(p.x,y,p.z));
            }
            path.Add(to+arrive*.05f);
            path.Add(to);
            // Take the corners off, as a cable this stiff would.
            for(int pass=0;pass<2;pass++)
                for(int i=2;i<path.Count-2;i++)
                {
                    var p=path[i];
                    p.y=Max(p.y,(path[i-1].y+2*p.y+path[i+1].y)/4);
                    path[i]=p;
                }
        }
    }
}

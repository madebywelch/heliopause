using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Castings of the printer and the furnace. The same rolled bodies as every
    // other machine, turned rings, screws, and how much hands and loads have
    // rubbed each of them. Millimetres until the mesh is made.
    sealed class MakerCasting : FreightCasting
    {
        internal static readonly Quaternion Up=Quaternion.Euler(-90,0,0), Across=Quaternion.Euler(0,90,0);
        readonly List<Vector4> used=new();

        // Where a body is worn, its rolled edges go first and its faces a little.
        internal void Box(int mat,Vector3 at,float w,float h,float l,float r,float bevel,Quaternion q=default,float worn=.35f,float heat=0)
        {
            int first=vertices.Count;
            Body(mat,at,w,h,l,r,bevel,q);
            int ring=(vertices.Count-first)/8;
            for(int i=0;i<vertices.Count-first;i++)
                used.Add(new Vector4(worn*(i/ring is >0 and <7 ? 1 : .4f),heat,0,0));
        }

        // A box given by its three sides, extruded along its thinnest so that the
        // rolled edge runs round its face.
        internal void Slab(int mat,Vector3 at,Vector3 size,float r,float bevel,float worn=.35f,float heat=0)
        {
            if(size.x<=size.y && size.x<=size.z) Box(mat,at,size.z,size.y,size.x,r,bevel,Across,worn,heat);
            else if(size.y<=size.z) Box(mat,at,size.x,size.z,size.y,r,bevel,Up,worn,heat);
            else Box(mat,at,size.x,size.y,size.z,r,bevel,default,worn,heat);
        }

        internal void Rod(int mat,Vector3 from,Vector3 to,float d,float bevel=1.5f,float worn=.2f)
        {
            var way=to-from;
            Box(mat,(from+to)*.5f,d,d,way.magnitude,d*.5f,bevel,Quaternion.LookRotation(way,Abs(way.y)>Abs(way.x)+Abs(way.z)?Vector3.forward:Vector3.up),worn);
        }

        // A socket head, with the hollow for its key.
        internal void Bolt(int steel,int dark,Vector3 at,float d,Quaternion q)
        {
            Box(steel,at+q*Vector3.forward*(d*.18f),d,d,d*.5f,d*.5f,d*.12f,q,.6f);
            Box(dark,at+q*Vector3.forward*(d*.36f),d*.46f,d*.46f,d*.16f,d*.23f,.3f,q,0);
        }

        // Turned about its own Y. Each pair of the profile is radius and height,
        // listed from the outside bottom upwards and over the rim.
        internal void Turn(int mat,Vector3 at,Vector2[] profile,int steps=48,Quaternion q=default,float worn=.3f,float heat=0)
        {
            if(q.Equals(default(Quaternion))) q=Quaternion.identity;
            while(faces.Count<=mat) faces.Add(new List<int>());
            var number=new Vector2((vertices.Count*.618034f)%1*.98f+.01f,0);
            for(int k=0;k+1<profile.Length;k++)
            {
                Vector2 a=profile[k], b=profile[k+1], along=b-a;
                if(along.sqrMagnitude<1e-6f) continue;
                Vector2 Out(Vector2 d) => new Vector2(d.y,-d.x).normalized;
                var flat=Out(along);
                // Shallow corners are rolled, sharp ones stay sharp.
                Vector2 na=flat, nb=flat;
                if(k>0) { var p=Out(a-profile[k-1]); if(Vector2.Dot(p,flat)>.55f) na=(p+flat).normalized; }
                if(k+2<profile.Length) { var p=Out(profile[k+2]-b); if(Vector2.Dot(p,flat)>.55f) nb=(p+flat).normalized; }
                int first=vertices.Count;
                for(int i=0;i<=steps;i++)
                {
                    float t=2*PI*i/steps;
                    var d=new Vector3(Cos(t),0,Sin(t));
                    foreach(var (p,n) in new[]{(a,na),(b,nb)})
                    {
                        vertices.Add((at+q*(d*p.x+Vector3.up*p.y))*.001f);
                        normals.Add(q*(d*n.x+Vector3.up*n.y));
                        batch.Add(number);
                        used.Add(new Vector4(worn,heat,0,0));
                    }
                    if(i==0) continue;
                    int e=first+2*i;
                    faces[mat].AddRange(new[]{e-2,e-1,e, e,e-1,e+1});
                }
            }
        }

        // The thread of a conveyor screw about its own Y, open on both sides.
        internal void Screw(int mat,Vector3 at,float core,float rim,float length,float pitch)
        {
            while(faces.Count<=mat) faces.Add(new List<int>());
            int steps=CeilToInt(length/pitch*20);
            for(int side=-1;side<=1;side+=2)
            {
                int first=vertices.Count;
                for(int i=0;i<=steps;i++)
                {
                    float t=i/20f*2*PI, y=i/20f*pitch;
                    var d=new Vector3(Cos(t),0,Sin(t));
                    foreach(float r in new[]{core,rim})
                    {
                        vertices.Add((at+d*r+Vector3.up*(y+side*1.1f))*.001f);
                        normals.Add((Vector3.up*side+new Vector3(-d.z,0,d.x)*(-side*pitch/(2*PI*r))).normalized);
                        batch.Add(new Vector2(.4f,0));
                        used.Add(new Vector4(r==rim?.8f:0,0,0,0));
                    }
                    if(i==0) continue;
                    int e=first+2*i;
                    faces[mat].AddRange(side>0 ? new[]{e-2,e,e-1, e-1,e,e+1} : new[]{e-2,e-1,e, e-1,e+1,e});
                }
            }
        }

        // Takes another casting in, moved by so many metres.
        internal void Add(MakerCasting other,Vector3 at)
        {
            int first=vertices.Count;
            foreach(var p in other.vertices) vertices.Add(p+at);
            normals.AddRange(other.normals);
            batch.AddRange(other.batch);
            used.AddRange(other.used);
            while(faces.Count<other.faces.Count) faces.Add(new List<int>());
            for(int i=0;i<other.faces.Count;i++) foreach(int corner in other.faces[i]) faces[i].Add(first+corner);
        }

        // The mesh, and which finish each of its parts wears.
        internal Mesh Cast(string name,Material[] finishes,out int[] wears)
        {
            wears=Array.FindAll(Array.ConvertAll(faces.ToArray(),f=>f.Count>0 ? faces.IndexOf(f) : -1),i=>i>=0);
            var mesh=Finish(name,finishes,out _);
            mesh.SetUVs(5,used);
            used.Clear();
            // Foam lies on it, see DrawnFaces.
            mesh.UploadMeshData(false);
            return mesh;
        }
    }

    // Meshes for the maker's own shader: finish in the colour, and in the
    // coordinate the height at which a spot is made, its gloss and how near the fire is.
    sealed class MakerShape
    {
        readonly List<Vector3> points=new(), normals=new();
        readonly List<Color> paints=new();
        readonly List<Vector4> made=new();
        readonly List<int> faces=new();
        internal int Count => points.Count;

        internal int Add(Vector3 at,Vector3 normal,Color paint,Vector4 spot)
        {
            points.Add(at);
            normals.Add(normal);
            paints.Add(paint);
            made.Add(spot);
            return points.Count-1;
        }
        internal void Face(int a,int b,int c) { faces.Add(a); faces.Add(b); faces.Add(c); }

        // Seen from the side its normal points to.
        internal void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color paint,Func<Vector3,Vector4> spot)
        {
            var n=Vector3.Cross(b-a,c-a).normalized;
            int i=Add(a,n,paint,spot(a));
            Add(b,n,paint,spot(b));
            Add(c,n,paint,spot(c));
            Add(d,n,paint,spot(d));
            Face(i,i+1,i+2);
            Face(i,i+2,i+3);
        }

        // A brick or a bar whose top is smaller than its foot by the draft, with
        // broken edges. Metres.
        internal void Bar(Vector3 at,Vector3 size,float draft,float edge,Color paint,Func<Vector3,Vector4> spot,Quaternion q=default)
        {
            if(q.Equals(default(Quaternion))) q=Quaternion.identity;
            float x=size.x*.5f, z=size.z*.5f;
            // Three rings: foot, shoulder, top.
            var rings=new[]{ (x,z,0f), (x-draft*.92f,z-draft*.92f,size.y-edge), (x-draft-edge,z-draft-edge,size.y) };
            Vector3 At(int ring,int corner,bool turned)
            {
                var (w,l,y)=rings[ring];
                float c=Min(edge*1.5f,Min(w,l)*.5f);
                float sx=corner is 0 or 3 ? 1 : -1, sz=corner<2 ? 1 : -1;
                return at+q*new Vector3(sx*(w-(turned?c:0)),y,sz*(l-(turned?0:c)));
            }
            // Eight points round each ring, the corners cut.
            Vector3 Ring(int ring,int i) => At(ring,i/2,(i&1)==0^(i/2)%2==0);
            for(int r=0;r<2;r++)
                for(int i=0;i<8;i++)
                    Quad(Ring(r,i),Ring(r+1,i),Ring(r+1,(i+1)%8),Ring(r,(i+1)%8),paint,spot);
            foreach(int r in new[]{0,2})
            {
                int first=Count;
                var n=q*(r==0?Vector3.down:Vector3.up);
                for(int i=0;i<8;i++) { var p=Ring(r,i); Add(p,n,paint,spot(p)); }
                for(int i=1;i<7;i++) if(r==0) Face(first,first+i,first+i+1); else Face(first,first+i+1,first+i);
            }
        }

        internal Mesh Cast(string name,bool sealedUp=true)
        {
            var mesh=new Mesh{name=name,indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};
            Into(mesh);
            if(sealedUp) mesh.UploadMeshData(false);
            return mesh;
        }

        // In place of what the mesh held before.
        internal void Into(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetColors(paints);
            mesh.SetUVs(0,made);
            mesh.SetTriangles(faces,0);
        }
    }
}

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
        internal Pose? ShelterPlug;
        internal void Clear() { ShelterPlug=null; vertices.Clear(); normals.Clear(); triangles.Clear(); }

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

        const float Stiff=.08f; // The sleeve of the plug holds this much straight.
        const float Bend=.2f;   // The smallest bend, nine times the radius. Under a metre of cable turns tighter.
        static readonly List<Vector3> fine=new(), bare=new(), laid=new();
        static readonly List<float> run=new(), rise=new(), crest=new();

        // The same along a way with corners. As it tightens the ground lets go
        // of it from the start on, until it is one straight line.
        internal static void Haul(List<Vector3> path,List<Vector3> way,Vector3 leave,Vector3 arrive,float radius,float slack,float tight,float shiver,Func<Vector3,float> floor,HomeWay walls=null)
        {
            path.Clear();
            fine.Clear();
            bare.Clear();
            Vector3 from=way[0], to=way[^1];
            float span=0;
            for(int i=1;i<way.Count;i++) span+=new Vector2(way[i].x-way[i-1].x,way[i].z-way[i-1].z).magnitude;
            int count=Clamp(CeilToInt(span/.1f),12,320), leg=1;
            float pace=span/count, bends=Max(1,span/9), passed=0, low=Min(from.y,to.y)+.3f;
            Vector3 along=Vector3.forward;
            float Leg(int i)
            {
                var flat=new Vector3(way[i].x-way[i-1].x,0,way[i].z-way[i-1].z);
                float d=flat.magnitude;
                if(d>.001f) along=flat/d;
                return d;
            }
            float Lie(Vector3 p) { p.y=low; return floor(p)+radius*.8f; }
            float here=Leg(1), first=here;
            var head=from+leave*Stiff;
            // The line first, then the same line with its slack.
            for(int i=0;i<=count;i++)
            {
                float t=i/(float)count, s=t*span;
                while(s>passed+here && leg<way.Count-1) { passed+=here; here=Leg(++leg); }
                var line=way[leg-1]+along*(s-passed);
                line.y=Lerp(from.y,to.y,t);
                bare.Add(line);
                var side=new Vector3(along.z,0,-along.x);
                // It sways less near a corner, or it would lie in the wall.
                float free=Min(s-(leg>1?passed:0),(leg<way.Count-1?passed+here:span)-s);
                var p=line+side*(slack*Min(1,Max(0,free)/2.5f)*Sin(2*PI*bends*t+.7f));
                fine.Add(walls?.Hold(p,line)??p);
            }
            var tail=to+arrive*Stiff;
            // Round the corners in plan. Both ends swing out of their socket
            // and come down on the ground in one curve.
            int ease=Max(1,RoundToInt(Bend/Max(pace,.001f)));
            Vector3 Plan(List<Vector3> row,int i)
            {
                int k=Min(ease,Min(i,count-i));
                var sum=Vector3.zero;
                for(int j=i-k;j<=i+k;j++) sum+=row[j];
                return sum/(2*k+1);
            }
            int Land(float leg) => Clamp(RoundToInt(Min(Min(1.15f,span*.42f),Max(.5f,leg))/Max(pace,.001f)),2,count/2-1);
            int a=Land(first), b=count-Land(here);
            laid.Clear();
            for(int i=0;i<=count;i++)
            {
                float t=i/(float)count, lift=SmoothStep(0,1,2*tight-t);
                var p=Plan(fine,i);
                p.y=Lie(p);
                if(lift>0)
                {
                    var line=Plan(bare,i);
                    line.y=Max(line.y,Lie(line))+shiver*Sin(PI*t);
                    p=Vector3.Lerp(p,line,lift);
                }
                laid.Add(p);
            }
            run.Clear();
            rise.Clear();
            for(int i=0;i<=count;i++)
            {
                run.Add(i==0?0:run[i-1]+new Vector2(laid[i].x-laid[i-1].x,laid[i].z-laid[i-1].z).magnitude);
                rise.Add(laid[i].y);
            }
            Roll(run,rise,Bend);
            for(int i=0;i<=count;i++) laid[i]=new Vector3(laid[i].x,rise[i],laid[i].z);
            // Out of the sleeve in an arc, then falling free to the ground.
            void Swing(Vector3 end,Vector3 way,int land,int into)
            {
                const float wheel=1.15f*Bend;
                var foot=laid[land];
                Vector3 at=end, aim=way, inward=Vector3.zero;
                float angle=0;
                for(int i=0;i<6;i++)
                {
                    aim=(foot-at).normalized;
                    inward=(aim-way*Vector3.Dot(aim,way)).normalized;
                    angle=way==Vector3.zero?0:Vector3.Angle(way,aim)*Deg2Rad;
                    at=end+wheel*(Sin(angle)*way+(1-Cos(angle))*inward);
                }
                int turns=CeilToInt(angle/.3f);
                // Almost straight on, there is nothing to turn.
                if(angle<.15f)
                {
                    turns=0;
                    at=end;
                    if(way!=Vector3.zero) aim=way;
                }
                void Put(Vector3 p) { p.y=Max(p.y,Lie(p)); path.Add(p); }
                path.Add(end);
                for(int i=1;i<=turns;i++)
                {
                    float turned=angle*i/turns;
                    Put(end+wheel*(Sin(turned)*way+(1-Cos(turned))*inward));
                }
                float reach=(foot-at).magnitude;
                int falls=Clamp(CeilToInt(reach/.07f),3,30);
                var p=at+aim*(reach*.35f);
                var q=foot-(laid[land+into]-foot).normalized*(reach*.4f);
                for(int i=1;i<falls;i++)
                {
                    float t=i/(float)falls, u=1-t;
                    Put(u*u*u*at+3*u*u*t*p+3*u*t*t*q+t*t*t*foot);
                }
            }
            path.Add(from);
            Swing(head,leave,a,1);
            for(int i=a;i<=b;i++) path.Add(laid[i]);
            int seam=path.Count;
            Swing(tail,arrive,b,-1);
            path.Reverse(seam,path.Count-seam);
            path.Add(to);
        }

        // The smallest wheel rolls over these heights from above and below. None
        // sinks, and no turn up or down stays tighter than the wheel.
        static void Roll(List<float> at,List<float> high,float wheel)
        {
            float Reach(List<float> row,int i,float size,int sign)
            {
                float best=float.NegativeInfinity;
                for(int way=-1;way<=1;way+=2)
                    for(int j=i;j>=0 && j<at.Count;j+=way)
                    {
                        float d=at[j]-at[i];
                        if(Abs(d)>=size) break;
                        best=Max(best,sign*row[j]+Sqrt(size*size-d*d));
                    }
                return sign*best;
            }
            crest.Clear();
            for(int i=0;i<at.Count;i++) crest.Add(Reach(high,i,2*wheel,1));
            for(int i=0;i<at.Count;i++) high[i]=Max(high[i],Reach(crest,i,wheel,-1)-wheel);
        }

        // Sills, treads and plates have lifted the path off the smooth line that
        // it had before. Round that lift alone, and draw the curve finer.
        internal static void Ease(List<Vector3> path,List<float> smooth)
        {
            if(path.Count<5) return;
            Vector3 from=path[0], to=path[^1];
            int last=path.Count-2;
            run.Clear();
            rise.Clear();
            for(int i=1;i<=last;i++)
            {
                rise.Add(path[i].y-smooth[i]);
                path[i]=new Vector3(path[i].x,smooth[i],path[i].z);
                run.Add(i==1?0:run[^1]+(path[i]-path[i-1]).magnitude);
            }
            Roll(run,rise,1.5f*Bend);
            for(int i=2;i<last;i++) path[i]+=Vector3.up*rise[i-1];
            fine.Clear();
            fine.Add(from);
            for(int i=1;i<last;i++)
            {
                Vector3 p=path[i], q=path[i+1];
                fine.Add(p);
                // Halfway along the curve. The sleeves say which way it goes
                // at both ends.
                float two=2*(q-p).magnitude;
                var before=i>1?path[i-1]:q-(p-from).normalized*two;
                var after=i<last-1?path[i+2]:p-(q-to).normalized*two;
                fine.Add((p+q)*.5f+(p+q-before-after)*.0625f);
            }
            fine.Add(path[last]);
            fine.Add(to);
            path.Clear();
            path.AddRange(fine);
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

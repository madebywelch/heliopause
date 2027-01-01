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
        internal Bounds Bounds => skin.bounds;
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

        internal const float Stiff=.08f; // The sleeve of the plug holds this much straight.
        const float Bend=.2f;   // Minimum centreline radius in metres.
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

        // The ground, lips of steps and even the pump stroke can all introduce
        // corners. Fit circular fillets last, in three dimensions. At a turn of
        // angle a the circle takes R*tan(a/2) from each adjacent straight.
        static readonly List<Vector3> guide=new(), direct=new();
        internal const float Wheel=Bend+.005f;
        static float Cut(int i)
        {
            if(i==0 || i==guide.Count-1) return Stiff;
            var a=(guide[i]-guide[i-1]).normalized;
            var b=(guide[i+1]-guide[i]).normalized;
            float dot=Clamp(Vector3.Dot(a,b),-1,1);
            if(dot>0) return Wheel*Vector3.Cross(a,b).magnitude/(1+dot);
            return Wheel*(1-dot)/Max(.000001f,Vector3.Cross(a,b).magnitude);
        }

        internal static void RoundBends(List<Vector3> path,Vector3 leave,Vector3 arrive)
        {
            var from=path[0];
            var to=path[^1];
            leave=leave.normalized;
            arrive=arrive.normalized;
            const float arm=Stiff+Wheel+.002f, across=2*Wheel+.01f;
            var along=(to-from).normalized;
            if(leave==default) leave=along;
            if(arrive==default) arrive=-along;
            if(along==default || ((to-from).sqrMagnitude<=4*arm*arm && Vector3.Dot(leave,along)>.999f && Vector3.Dot(arrive,along)<-.999f))
            {
                path.Clear();
                path.Add(from);
                if(along!=default) path.Add(to);
                return;
            }
            var head=from+leave*arm;
            var tail=to+arrive*arm;
            guide.Clear();
            guide.Add(from);
            guide.Add(head);
            // If the run doubles back behind the socket, turn beside the
            // machine first. A downward U-turn would go through the ground.
            void Around(Vector3 p,Vector3 axis,int index,int step)
            {
                var towards=path[index];
                while(index+step>=0 && index+step<path.Count && (path[index]-towards).sqrMagnitude<.64f) index+=step;
                towards=path[index];
                if(Vector3.Dot(towards-p,axis)>=0) return;
                var side=Vector3.Cross(Vector3.up,axis).normalized;
                if(side==default) side=Vector3.ProjectOnPlane(towards-p,axis).normalized;
                if(side==default) side=Vector3.right;
                if(Vector3.Dot(side,towards-p)<0) side=-side;
                guide.Add(p+side*across);
            }
            Around(head,leave,0,1);
            int first=guide.Count-1;
            for(int i=1;i<path.Count-1;i++)
            {
                var p=path[i];
                if((p-from).sqrMagnitude<.16f || (p-to).sqrMagnitude<.16f) continue;
                if((p-guide[^1]).sqrMagnitude>.0025f) guide.Add(p);
            }
            int last=guide.Count;
            Around(tail,arrive,path.Count-1,-1);
            guide.Add(tail);
            guide.Add(to);

            // Where two circles overlap, drop an intervening sample and
            // reconsider both its neighbours. Never shrink the wheel to fit.
            for(int i=0;i<guide.Count-1;)
            {
                float a=Cut(i), b=Cut(i+1);
                if(a+b<=Vector3.Distance(guide[i],guide[i+1])) { i++; continue; }
                if(first+1>=last)
                {
                    // Opposing sleeves with too little room between them.
                    // Turn at right angles on a plane clear of both.
                    var normal=Vector3.Cross(leave,arrive).normalized;
                    if(normal==default) normal=Vector3.Cross(leave,Abs(leave.y)<.9f?Vector3.up:Vector3.right).normalized;
                    if(normal.y<0) normal=-normal;
                    var p=head+normal*(across+Max(0,Vector3.Dot(tail-head,normal)));
                    var q=tail+normal*(across+Max(0,Vector3.Dot(head-tail,normal)));
                    guide.Clear();
                    guide.Add(from); guide.Add(head); guide.Add(p);
                    if(Vector3.Distance(p,q)<across)
                    {
                        var alongPlane=(q-p).normalized;
                        if(alongPlane==default) alongPlane=leave;
                        var side=Vector3.Cross(normal,alongPlane).normalized;
                        if(side.y<0) side=-side;
                        guide.Add(p-alongPlane*across);
                        guide.Add(p-alongPlane*across+side*across);
                        guide.Add(q+side*across);
                    }
                    guide.Add(q); guide.Add(tail); guide.Add(to);
                    break;
                }
                int remove=Clamp(a>b?i:i+1,first+1,last-1);
                guide.RemoveAt(remove);
                last--;
                i=Max(0,remove-2);
            }

            path.Clear();
            path.Add(from);
            // The ribbed hose socket takes its axis from the first three rings.
            path.Add(from+leave*(Stiff*.5f));
            for(int i=1;i<guide.Count-1;i++)
            {
                var p=guide[i];
                var a=(p-guide[i-1]).normalized;
                var b=(guide[i+1]-p).normalized;
                float angle=Atan2(Vector3.Cross(a,b).magnitude,Vector3.Dot(a,b));
                var start=p-a*Cut(i);
                if((start-path[^1]).sqrMagnitude>1e-8f) path.Add(start);
                if(angle<.0001f) continue;
                var inward=Vector3.ProjectOnPlane(b,a).normalized;
                int steps=CeilToInt(angle/.18f);
                for(int j=1;j<=steps;j++)
                {
                    float t=angle*j/steps;
                    path.Add(start+Wheel*(Sin(t)*a+(1-Cos(t))*inward));
                }
            }
            path.Add(to+arrive*(Stiff*.5f));
            path.Add(to);
        }

        internal static void Route(List<Vector3> path,Vector3 from,Vector3 leave,Vector3 to,Vector3 arrive,float radius,float slack,Func<Vector3,float> floor,bool round=true)
        {
            direct.Clear();
            direct.Add(from);
            direct.Add(to);
            Haul(path,direct,leave,arrive,radius,slack,0,0,floor);
            if(round) RoundBends(path,leave,arrive);
        }
    }
}

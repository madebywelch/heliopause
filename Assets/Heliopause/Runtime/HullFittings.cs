using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    sealed partial class HullPlating
    {
        // What a wreck gains: cables that hang from torn plates, patches over
        // sealed holes and the strongbacks of a field brace.
        sealed class Fittings
        {
            readonly HullPlating hull;
            readonly HullWound[] wounds;
            readonly Tears tears;
            readonly List<Vertex> vertices=new();
            readonly List<int>[] faces={ new(),new(),new(),new() };
            readonly List<Vector3> roots=new();
            const int Bare=0,Dark=1,Paint=2;

            internal Fittings(HullPlating hull,HullWound[] wounds,Tears tears)
            {
                this.hull=hull;
                this.wounds=wounds;
                this.tears=tears;
            }

            Vector3 Skin(Vector3 rest) => rest+HullWound.Move(rest,wounds,hull.walls,out _);

            internal Cut Build()
            {
                foreach(var plate in tears.open) Cables(plate);
                foreach(var w in wounds)
                {
                    if(!w.mended) continue;
                    if(w.kind==HullWound.Kind.Blow) { if(w.speed>=30 && w.torn && tears.Under(w.point)==null) Patch(w); }
                    else Splice(w);
                }
                var bounds=new Bounds(vertices.Count>0 ? vertices[0].p : Vector3.zero,Vector3.zero);
                foreach(var v in vertices) bounds.Encapsulate(v.p);
                return new Cut { vertices=vertices,faces=faces,bounds=bounds,roots=roots };
            }

            int Point(Vector3 p,Vector3 n,byte crush=0)
            {
                vertices.Add(new Vertex { p=p,n=n,rest=p,batch=new Color32(90,90,90,90),wear=new Color32(crush,0,0,0) });
                return vertices.Count-1;
            }

            void Quad(int slot,int a,int b,int c,int d)
            {
                faces[slot].Add(a); faces[slot].Add(b); faces[slot].Add(c);
                faces[slot].Add(a); faces[slot].Add(c); faces[slot].Add(d);
            }

            void Face(int slot,Vector3 a,Vector3 b,Vector3 c,Vector3 d,byte crush=0)
            {
                var n=Vector3.Cross(b-a,c-a).normalized;
                Quad(slot,Point(a,n,crush),Point(b,n,crush),Point(c,n,crush),Point(d,n,crush));
            }

            // A bar between two points, square to the skin.
            void Beam(int slot,Vector3 a,Vector3 b,Vector3 up,float wide,float tall)
            {
                var along=(b-a).normalized;
                var side=Vector3.Cross(up,along).normalized*(wide*.5f);
                up=Vector3.Cross(along,side).normalized*tall;
                Vector3 a0=a-side,a1=a+side,b0=b-side,b1=b+side;
                Face(slot,a0+up,b0+up,b1+up,a1+up);
                Face(slot,a1,a1+up,b1+up,b1);
                Face(slot,a0,b0,b0+up,a0+up);
                Face(slot,a0,a0+up,a1+up,a1);
                Face(slot,b0,b1,b1+up,b0+up);
                Face(slot,a0,a1,b1,b0);
            }

            void Tube(int slot,Vector3[] path,float radius)
            {
                const int Sides=6;
                int first=vertices.Count;
                for(int i=0;i<path.Length;i++)
                {
                    var run=(path[Math.Min(i+1,path.Length-1)]-path[Math.Max(i-1,0)]).normalized;
                    var x=Vector3.Cross(run,Mathf.Abs(run.y)<.9f ? Vector3.up : Vector3.right).normalized;
                    var y=Vector3.Cross(run,x);
                    for(int k=0;k<Sides;k++)
                    {
                        float t=k*Mathf.PI*2/Sides;
                        var n=x*Mathf.Cos(t)+y*Mathf.Sin(t);
                        Point(path[i]+n*radius,n);
                    }
                }
                for(int i=1;i<path.Length;i++)
                for(int k=0;k<Sides;k++)
                {
                    int a=first+(i-1)*Sides+k,b=first+(i-1)*Sides+(k+1)%Sides;
                    Quad(slot,a,b,b+Sides,a+Sides);
                }
            }

            // Whole skin at this place and a hand's breadth to every side of it.
            bool Anchored(Plate plate,Vector3 at,out Vector3 rest)
            {
                bool Skinned(Vector3 p,out Vector3 found) => hull.Trace(p+plate.normal*.45f,-plate.normal,.9f,true,out found) && tears.Find(found,plate.normal)==null;
                if(!Skinned(at,out rest)) return false;
                var across=Vector3.Cross(plate.normal,Vector3.forward).normalized*.05f;
                return Skinned(at+Vector3.forward*.05f,out _) && Skinned(at-Vector3.forward*.05f,out _) && Skinned(at+across,out _) && Skinned(at-across,out _);
            }

            void Cables(Plate plate)
            {
                var random=new System.Random((int)(plate.centre.z*911+plate.centre.y*353+plate.centre.x*127));
                float Next(float a,float b) => Mathf.Lerp(a,b,(float)random.NextDouble());
                if(!plate.gone && plate.angle<.55f) return;
                var across=plate.side<2 ? Vector3.up : Vector3.right;
                Vector2 half=.5f*new Vector2(plate.zB-plate.zA,plate.uB-plate.uA);
                var middle=new Vector3(plate.side<2 ? plate.centre.x : .5f*(plate.uA+plate.uB),plate.side<2 ? .5f*(plate.uA+plate.uB) : plate.centre.y,.5f*(plate.zA+plate.zB));
                int count=plate.gone ? 4 : 2;
                for(int i=0;i<count;i++)
                {
                    // They ran behind the skin and come out from under the sheets that
                    // are left round the hole. Past the edge of a doorway or the stern
                    // there is no sheet, and nothing to hang from.
                    int edge=(int)Next(0,3.99f);
                    float run=Next(-.7f,.7f), throwOut=Next(.18f,.42f);
                    var way=(edge<2 ? Vector3.forward : across)*(edge%2==0 ? 1 : -1);
                    var rim=middle+way*((edge<2 ? half.x : half.y)+.07f)+(edge<2 ? across*(run*half.y) : Vector3.forward*(run*half.x));
                    if(!Anchored(plate,rim,out var rest)) continue;
                    var start=Skin(rest)-plate.normal*Mathf.Clamp(.5f*hull.walls.Clearance(rest),.02f,.05f);
                    var throwing=plate.normal*throwOut-way*Next(.18f,.34f)+(edge<2 ? across : Vector3.forward)*Next(-.12f,.12f);
                    float fall=Next(.15f,.55f);
                    var path=new Vector3[11];
                    for(int k=0;k<path.Length;k++)
                    {
                        float t=k/(path.Length-1f);
                        path[k]=start+throwing*(1.6f*t-.7f*t*t)+Vector3.down*(fall*t*t)+Vector3.forward*(.03f*Mathf.Sin(t*9+i));
                    }
                    float radius=Next(.007f,.016f);
                    // It hangs outside. One that would fall through a ceiling has torn off.
                    if(Array.Exists(path,p=>(p-hull.walls.Inside(p)).sqrMagnitude<.15f*.15f)) continue;
                    roots.Add(rest);
                    Tube(Dark,path,radius);
                    // The bare strands of the parted end.
                    var end=path[^1];
                    var last=(end-path[^2]).normalized;
                    for(int k=0;k<3;k++)
                    {
                        var stray=last+new Vector3(Next(-.6f,.6f),Next(-.6f,.6f),Next(-.6f,.6f));
                        Tube(Bare,new[]{ end-last*.01f,end+stray*.03f,end+stray*.055f+Vector3.down*.01f },.0022f);
                    }
                }
            }

            // Sheet riveted over the hole of an old puncture.
            void Patch(in HullWound w)
            {
                const int N=9;
                var x=Vector3.Cross(w.inward,Mathf.Abs(w.inward.y)<.8f ? Vector3.up : Vector3.forward).normalized;
                var y=Vector3.Cross(w.inward,x);
                float half=.34f+.12f*w.wreck;
                float top=float.NegativeInfinity;
                var grid=new Vector3[N,N];
                var proud=new float[N,N];
                for(int i=0;i<N;i++)
                for(int j=0;j<N;j++)
                {
                    var from=w.point+x*(half*(2f*i/(N-1)-1))+y*(half*.8f*(2f*j/(N-1)-1))-w.inward*.4f;
                    if(!hull.Trace(from,w.inward,.9f,false,out var rest)) return;
                    grid[i,j]=Skin(rest);
                    proud[i,j]=-Vector3.Dot(grid[i,j],w.inward);
                    top=Mathf.Max(top,proud[i,j]);
                }
                // Beaten to the shape of the hole, but it rests on the highest
                // fold beside each point so that none comes through the sheet.
                for(int i=0;i<N;i++)
                for(int j=0;j<N;j++)
                {
                    float over=proud[i,j];
                    for(int k=Math.Max(0,i-1);k<=Math.Min(N-1,i+1);k++)
                    for(int l=Math.Max(0,j-1);l<=Math.Min(N-1,j+1);l++) over=Mathf.Max(over,proud[k,l]);
                    grid[i,j]-=w.inward*(Mathf.Lerp(over,top,.8f)-proud[i,j]+.035f);
                }
                for(int i=1;i<N;i++)
                for(int j=1;j<N;j++) Face(Paint,grid[i-1,j-1],grid[i-1,j],grid[i,j],grid[i,j-1],30);
                for(int i=0;i<N;i++)
                for(int j=0;j<N;j++)
                    if((i==0 || j==0 || i==N-1 || j==N-1) && (i+j)%2==0)
                    {
                        var p=Vector3.Lerp(grid[i,j],grid[N/2,N/2],.09f);
                        Beam(Bare,p-x*.011f,p+x*.011f,-w.inward,.022f,.010f);
                    }
            }

            // Two or three strongbacks bolted across the kink, tied together.
            void Splice(in HullWound w)
            {
                const float Span=1.62f;
                float axis=hull.walls.Axis(w.point.z), anchor=Mathf.Atan2(w.point.y-axis,w.point.x);
                var beams=new List<(Vector3 a,Vector3 b,Vector3 up,float turn)>();
                foreach(float offset in new[]{ -.17f,.17f,-.42f,.42f,-.7f,.7f,-1f,1f,-1.35f,1.35f,-1.75f,1.75f,-2.2f,2.2f })
                {
                    float turn=anchor+offset;
                    var outward=new Vector3(Mathf.Cos(turn),Mathf.Sin(turn),0);
                    var points=new Vector3[9];
                    bool sound=true;
                    for(int i=0;i<points.Length && sound;i++)
                    {
                        float z=w.point.z+Span*(2f*i/(points.Length-1)-1);
                        sound=hull.Trace(new Vector3(0,axis,z)+outward*9,-outward,8.4f,false,out var rest) &&
                            hull.walls.Clearance(rest)>.10f;
                        points[i]=sound ? Skin(rest) : default;
                    }
                    if(!sound) continue;
                    // Stand the beam off until the highest fold clears it.
                    float lift=0;
                    for(int i=1;i<points.Length-1;i++)
                        lift=Mathf.Max(lift,Vector3.Dot(points[i]-Vector3.Lerp(points[0],points[^1],i/(points.Length-1f)),outward));
                    if(lift>.5f) continue;
                    var stand=outward*(lift+.03f);
                    var up=Vector3.Cross(points[^1]-points[0],Vector3.Cross(outward,points[^1]-points[0])).normalized;
                    beams.Add((points[0]+stand,points[^1]+stand,up,turn));
                    foreach(int end in new[]{ 0,points.Length-1 })
                    {
                        var foot=points[end]+outward*.012f;
                        var run=Vector3.forward*(end==0?-.02f:.02f);
                        Beam(Paint,foot-Vector3.forward*.15f+run,foot+Vector3.forward*.15f+run,outward,.26f,.022f);
                        if(lift>.02f) Beam(Paint,foot,points[end]+stand+outward*.02f,Vector3.forward,.07f,.07f);
                        for(int k=0;k<4;k++)
                        {
                            var bolt=foot+outward*.022f+Vector3.forward*(k<2?-.11f:.11f)+Vector3.Cross(outward,Vector3.forward)*(k%2==0?-.09f:.09f);
                            Beam(Bare,bolt-Vector3.forward*.014f,bolt+Vector3.forward*.014f,outward,.028f,.018f);
                        }
                    }
                    if(beams.Count==3) break;
                }
                foreach(var (a,b,up,_) in beams)
                {
                    Beam(Paint,a,b,up,.095f,.022f);
                    Beam(Paint,a+up*.022f,b+up*.022f,up,.024f,.070f);
                    Beam(Paint,a+up*.092f,b+up*.092f,up,.095f,.020f);
                }
                beams.Sort((a,b)=>a.turn.CompareTo(b.turn));
                for(int i=1;i<beams.Count;i++)
                {
                    if(beams[i].turn-beams[i-1].turn>.8f) continue;
                    foreach(float t in new[]{ .22f,.5f,.78f })
                    {
                        var p=Vector3.Lerp(beams[i-1].a,beams[i-1].b,t)+beams[i-1].up*.112f;
                        var q=Vector3.Lerp(beams[i].a,beams[i].b,t)+beams[i].up*.112f;
                        Beam(Paint,p,q,(beams[i].up+beams[i-1].up).normalized,.07f,.016f);
                    }
                }
            }
        }
    }
}

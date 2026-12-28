using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // All geometry is measured from the centre in metres. The throat and
    // collector paths in this mesh are also the keeper's entrance and route.
    internal sealed class HearthShell
    {
        readonly HearthRange home;
        readonly List<Vector3> positions=new();
        readonly List<Color32> hues=new();
        readonly List<Vector2> parts=new();
        readonly List<int> faces=new();
        uint state;
        readonly float[] shore=new float[24];
        readonly float phase,drift;

        internal HearthShell(HearthRange site)
        {
            home=site;
            phase=2*PI*OceanWorld.Hash(home.Seed^0xb45023u);
            drift=.025f+.068f*OceanWorld.Hash(home.Seed^0xd72731u);
            for(int i=0;i<shore.Length;i++)
            {
                var p=Spoke(i*(2*PI/shore.Length))*site.Radius;
                shore[i]=site.Ground(p.x,p.z);
            }
        }

        static Vector3 Spoke(float angle)=>new(Sin(angle),0,Cos(angle));

        internal float Surface(Vector3 p)
        {
            float angle=Atan2(p.x,p.z);
            float w=Repeat(angle/(2*PI),1)*shore.Length;
            int k=(int)w;
            float t=Clamp01(new Vector2(p.x,p.z).magnitude/home.Radius);
            float foot=Lerp(shore[k%shore.Length],shore[(k+1)%shore.Length],w-k);
            float lump=.066f*Sin(2.1f*p.x+1.4f*p.z+phase)*Sin(.93f*p.x-2.4f*p.z)
                +home.Rise*drift*t*(1.4f*Sin(angle+phase)+.54f*Cos(3*angle-phase));
            return home.Rise*Pow(Max(0,1-Pow(t,2.3f)),.92f)+foot*t+lump*(1-t*t);
        }

        // Wet shoulders recruit living moss. The family seed chooses the
        // direction and scale of the patches, shared across all three LODs.
        float Moss(Vector3 p)
        {
            float u=p.x*(1.22f+drift*5)+phase,v=p.z*(1.73f-drift*6)-1.7f*phase;
            return Sin(u+Cos(2.1f*v))*Cos(v+.27f*Sin(1.5f*u));
        }

        internal Vector3 Vent(int i)
        {
            float angle=phase+i*2.0943951f+.41f*OceanWorld.Hash(home.Seed+(uint)i);
            var p=Spoke(angle)*((.118f+.104f*OceanWorld.Hash(home.Seed+(uint)(i+13)))*home.Radius);
            p.y=Surface(p);
            return p;
        }

        float Draw()
        {
            state^=state<<13;
            state^=state>>17;
            state^=state<<5;
            return (state>>8)*(1f/16777216);
        }

        static readonly Color Peat=new(.061f,.029f,.016f);
        int Point(Vector3 p,Color c,float kind=0,float mask=1)
        {
            int index=positions.Count;
            positions.Add(p);
            hues.Add(c);
            parts.Add(new Vector2(kind,mask));
            return index;
        }

        void Tri(int a,int b,int c)
        {
            faces.Add(a); faces.Add(b); faces.Add(c);
        }

        void Quad(int a,int b,int c,int d) { Tri(a,b,c); Tri(c,d,a); }

        void Stitch(int a,int count,bool reverse=false)
        {
            for(int j=0;j<count;j++)
            {
                int b=a+(j+1)%count,c=a+j;
                if(reverse) Quad(c,b,b+count,c+count);
                else Quad(c,c+count,b+count,b);
            }
        }

        Mesh Finish(string name)
        {
            var result=new Mesh { name=name,hideFlags=HideFlags.HideAndDontSave };
            if(positions.Count>65535) result.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
            result.SetVertices(positions);
            result.SetColors(hues);
            result.SetUVs(0,parts);
            result.SetTriangles(faces,0);
            result.RecalculateNormals();
            var bounds=result.bounds;
            bounds.Expand(.6f);
            result.bounds=bounds;
            positions.Clear(); hues.Clear(); parts.Clear(); faces.Clear();
            return result;
        }

        internal Mesh Body(int detail)
        {
            state=home.Seed|1;
            bool near=detail==0,far=detail==2;
            int sides=near?72:far?14:30, rings=near?22:far?6:11;
            var straw=new Color(.213f,.143f,.073f);
            int centre=Point(Vector3.up*home.Rise,straw);
            for(int i=1;i<=rings;i++)
            {
                float t=i/(float)rings;
                for(int j=0;j<sides;j++)
                {
                    var p=home.Radius*t*Spoke(j*(2*PI/sides));
                    p.y=Surface(p)-(i==rings?.15f:0);
                    float lichen=SmoothStep(0,1,.15f+.88f*Moss(p));
                    Point(p,Color.Lerp(straw,new Color(.050f,.071f,.022f),lichen)*(.85f+.3f*Draw()));
                }
                if(i==1)
                    for(int j=0;j<sides;j++) Tri(centre,j+1,(j+1)%sides+1);
                else Stitch(positions.Count-2*sides,sides);
            }
            if(near) Thatch(sides,rings);
            if(!far)
            {
                for(int i=0;i<3;i++) Chimney(i,near);
                for(int i=0;i<8;i++) Entrance(i,near);
            }
            return Finish("Hearth thatch");
        }

        // A separate, closed walking surface. Stems, fungi and steam cannot
        // catch a boot. The rim at the foot goes under the surrounding ground.
        internal Mesh Support()
        {
            const int bands=12,sides=32;
            Point(Vector3.up*home.Rise,Peat);
            for(int i=1;i<=bands;i++)
            {
                for(int j=0;j<sides;j++)
                {
                    var p=Spoke(j*(2*PI/sides))*(home.Radius*i/bands);
                    p.y=Surface(p)+(i==bands?-.14f:.035f);
                    Point(p,Peat);
                }
                if(i==1) for(int j=0;j<sides;j++) Tri(0,j+1,(j+1)%sides+1);
                else Stitch(positions.Count-2*sides,sides);
            }
            return Finish("Hearth footing");
        }

        // The outer end of every bundle lies on top of the row below.
        void Thatch(int sides,int rings)
        {
            // Interpolate the actual triangles, not their ideal profile.
            // Each root must pass through the visible skin even at a seam.
            float half=PI/sides,radial=rings/(home.Radius*Cos(half));
            float Roof(Vector3 p)
            {
                int k=Min(sides-1,FloorToInt(Repeat(Atan2(p.x,p.z),2*PI)*sides/(2*PI)));
                var mid=Spoke((k+.5f)*2*half);
                float r=Clamp(Vector3.Dot(p,mid)*radial,0,rings);
                float v=Clamp(.5f*(r+(mid.z*p.x-mid.x*p.z)*radial/Tan(half)),0,r);
                int i=Min(rings-1,(int)r);
                float u=r-i;
                float Y(int band,int spoke)=>positions[band==0?0:1+(band-1)*sides+spoke%sides].y;
                float a=Y(i,k),c=Y(i+1,k+1);
                if(v<=u*(i+1) || i==0)
                {
                    float b=Y(i+1,k);
                    return a+(b-a)*u+(c-b)*v/(i+1);
                }
                return a+(c-a)*u+(Y(i,k+1)-a)*(v-u*(i+1))/i;
            }

            Vector3 one=Vent(0),two=Vent(1),three=Vent(2);
            one.y=two.y=three.y=0;
            for(float r=.16f;r<home.Radius-.04f;r+=.215f)
            {
                int count=CeilToInt(2*PI*r/.223f);
                float start=Draw();
                for(int j=0;j<count;j++)
                {
                    float angle=(j+start+Draw()*.23f)*(2*PI/count);
                    Vector3 outwards=Spoke(angle),side=Vector3.Cross(Vector3.up,outwards);
                    float width=.12f+.035f*Draw();
                    float startR=r-.10f+.145f*(Draw()-.5f);
                    var root=outwards*startR;
                    float patch=Moss(root);
                    Color straw=Color.Lerp(new Color(.14f,.092f,.044f),new Color(.32f,.23f,.122f),Draw());
                    var color=Color.Lerp(straw,new Color(.062f,.072f,.026f),Clamp01((patch+.42f*Draw()-.17f)*1.3f));
                    // The wind turns handfuls together. Neighbours cross at their tips,
                    // especially around the crown where the roof has no downhill bias.
                    float turn=.82f*Sin(5.6f*root.x+2.9f*root.z+phase)+.62f*patch;
                    if(r<.8f) turn+=1.6f*Cos(3*angle+phase);
                    for(int l=0;l<11;l++)
                    {
                        float x=width*((l+Draw())/5.5f-1);
                        float length=.29f+.26f*Draw(),bend=(Draw()-.5f)*.112f;
                        var stem=outwards*length+side*bend;
                        var heel=root+side*x+stem*(.36f+2*bend);
                        // Let the last row lie downhill and bed into the terrain.
                        // The bundles above that row fan out from their tucks.
                        bool skirt=r>=home.Radius-.55f;
                        var along=skirt?outwards:Spoke(angle+turn+10*bend);
                        var across=Vector3.Cross(Vector3.up,along);
                        var tip=skirt?root+side*x+stem:heel+along*(.47f*length);
                        float exposed=(tip-heel).magnitude;
                        if(tip.sqrMagnitude>home.Radius*home.Radius)
                            tip.y=home.Ground(tip.x,tip.z)-.052f;
                        else
                        {
                            float lift=.014f+.044f*Draw();
                            // Moist straw is pressed flat under the vent collar.
                            if(r<home.Radius*.23f+1)
                            {
                                float gap=Min((tip-one).sqrMagnitude,Min((tip-two).sqrMagnitude,(tip-three).sqrMagnitude));
                                lift=SmoothStep(-.003f,lift,InverseLerp(.38f*.38f,.49f*.49f,gap));
                            }
                            tip.y=Roof(tip)+lift;
                        }
                        var tint=color*(.82f+Draw()*.45f);
                        float halfWidth=.011f+.015f*Draw();
                        var left=heel-across*halfWidth;
                        var right=heel+across*halfWidth;
                        left.y=Roof(left)-.003f;
                        right.y=Roof(right)-.003f;
                        // Pack along/across distances in the existing part coordinates.
                        // Negative kinds identify a strand on the occupied roof.
                        int k=Point(left,tint*.79f,-1,x-halfWidth);
                        Point(right,tint*.92f,-1,x+halfWidth);
                        Point(tip,tint,-1-exposed,x);
                        Tri(k,k+2,k+1);
                    }
                }
            }
        }

        // The collar and the living caps are not on the smooth walking surface.
        // Sample the actual wet triangles as we lay them, without a mesh readback.
        internal readonly GlintBed[] lips=new GlintBed[3];

        void Chimney(int index,bool near)
        {
            var p=Vent(index);
            int n=near?24:10;
            int start=positions.Count;
            // A rounded wet collar surrounds a half metre of dark inner wall.
            for(int ring=0;ring<5;ring++)
            {
                float y=ring switch { 0=>-.035f,1=>.079f,2=>.094f,3=>.01f,_=>-.49f };
                float r=ring switch { 0=>.40f,1=>.31f,2=>.252f,3=>.225f,_=>.218f };
                for(int j=0;j<n;j++)
                {
                    var v=p+Spoke(j*(2*PI/n))*(r+Draw()*.021f);
                    v.y=Surface(v)+y;
                    var c=Color.Lerp(new Color(.102f,.053f,.028f),new Color(.017f,.010f,.007f),ring*.25f);
                    Point(v,c*(.67f+Draw()*.46f),1,ring*.25f);
                }
                if(ring>0) Stitch(positions.Count-2*n,n,true);
            }
            int bottom=Point(p-Vector3.up*.50f,Color.black,1);
            for(int i=0;i<n;i++) Tri(bottom,start+4*n+i,start+4*n+(i+1)%n);
            if(!near) return;
            var bed=lips[index]=new GlintBed();
            for(int i=0;i<n;i++)
            {
                int a=start+n+i,b=start+n+(i+1)%n;
                bed.Face(positions[a],positions[b],positions[b+n],false);
                bed.Face(positions[a],positions[b+n],positions[a+n],false);
            }
            // Keep the two draws per shelf. The trails and plugs downstream
            // of this vent must not move when the cap tessellation changes.
            Span<Vector3> roots=stackalloc Vector3[17];
            int detailed=0;
            for(int k=0;k<roots.Length;k++)
            {
                float angle=k*2.399963f+index;
                var axis=Spoke(angle);
                float width=.018f+.032f*Draw(),depth=.021f+.36f*Draw();
                float top=Min(p.y-.028f,Surface(p+axis*.237f)-.035f);
                var root=p+axis*.166f;
                root.y=Clamp(p.y-depth,top-.355f,top);
                // Offset neighbouring shelves in height where their fans
                // would meet. Always stay in the warm half metre of wall.
                for(int step=0;step<9;step++)
                {
                    bool clear=true;
                    for(int j=0;j<k;j++)
                    {
                        var d=roots[j]-root;
                        if(Abs(d.y)<.044f && d.x*d.x+d.z*d.z<.106f*.106f) { clear=false; break; }
                    }
                    if(clear) break;
                    root.y=top-step*.046f;
                }
                roots[k]=root;
                // Give up to eight exposed perches a longer strip. At six
                // triangles per step, even a full vent stays within 1,308.
                bool perch=root.y+.33f*width>p.y-.16f;
                int sides=perch && detailed++<8?16:10;
                Nightlamp(perch?bed:null,p,axis,root.y,width,angle+phase,sides);
            }
        }

        // One fan grows from the wall. Its base is buried beyond the widest
        // point of the throat. The upper skin rolls over the edge and returns
        // underneath as a much brighter pore layer.
        void Nightlamp(GlintBed bed,Vector3 vent,Vector3 outwards,float y,float width,float seed,int sides)
        {
            var side=Vector3.Cross(Vector3.up,outwards);
            var back=vent+outwards*.258f;
            back.y=y;
            int crown=Point(back+Vector3.up*(.235f*width),new Color(.272f,.196f,.110f,.5f),2,0);
            int basePoint=Point(back-Vector3.up*(.20f*width),new Color(.244f,.298f,.227f,.5f),2,1);
            for(int j=0;j<=sides;j++)
            {
                // Spend the shorter arcs on the exposed, tightly curved end.
                float u=j/(float)sides,t=u*2-1;
                float a=t*(1.03f+.47f*t*t);
                float x=Sin(a),arch=Cos(a),fold=Sin(3*a+seed);
                float reach=(.041f+1.23f*width)*arch*(1+.033f*fold+.010f*Sin(6*a+seed));
                var root=back+side*(x*width);
                var tip=root-outwards*reach;
                tip.y+=width*(.057f*fold+.12f*x*Sin(seed)-.092f);
                float thickness=width*(.55f+.45f*arch);
                float tone=.93f+.07f*Sin(5*a+seed);
                void Row(float across,float height,float tissue,float r,float g,float b)
                {
                    var p=Vector3.LerpUnclamped(root,tip,across);
                    p.y+=height*thickness;
                    Point(p,new Color(r*tone,g*tone,b*tone,u),2,tissue);
                }
                Row(.76f,.332f,.151f,.608f,.473f,.291f);
                Row(1,.087f,.38f,.833f,.789f,.639f);
                Row(.917f,-.093f,.64f,.605f,.671f,.493f);
                if(j==0) continue;
                int v=positions.Count-6;
                Tri(crown,v+3,v);
                Quad(v,v+3,v+4,v+1);
                Quad(v+1,v+4,v+5,v+2);
                Tri(v+2,v+5,basePoint);
                // Eight actual, upward-facing triangles on the exposed
                // shoulder. Never seat a Glint on the roll or in the wall.
                if(bed!=null && j>sides/2-2 && j<=sides/2+2)
                {
                    bed.Face(positions[v],positions[v+3],positions[v+4],true);
                    bed.Face(positions[v+4],positions[v+1],positions[v],true);
                }
            }
        }

        void Entrance(int i,bool near)
        {
            var centre=home.Mouth(i);
            var front=new Vector3(centre.x,0,centre.z).normalized;
            var side=Vector3.Cross(Vector3.up,front);
            int sides=near?16:8;
            var hub=centre+Vector3.up*.117f;
            for(int ring=0;ring<3;ring++)
            {
                int start=positions.Count;
                for(int j=0;j<sides;j++)
                {
                    float angle=2*PI*j/sides;
                    float width=ring==0?.31f:ring==1?.225f:.178f;
                    var p=hub+(side*Cos(angle)+Vector3.up*Sin(angle))*width;
                    float top=Clamp01(Sin(angle));
                    p+=front*((ring==0?-.53f:ring==1?.08f:.049f)-top*.086f+Draw()*.025f);
                    Point(p,ring==2?Peat*.26f:Peat*(1.2f+Draw()*.87f),3);
                }
                if(ring>0) Stitch(start-sides,sides,true);
            }
            int centreIndex=Point(hub+front*.017f,new Color(.007f,.003f,.002f),3);
            for(int j=0;j<sides;j++) Tri(centreIndex,centreIndex-sides+j,centreIndex-sides+(j+1)%sides);
            // The compressed plug withdraws under the lip as the tunnel opens.
            int cap=Point(hub+front*.13f,new Color(.147f,.084f,.049f),4+i);
            for(int j=0;j<sides;j++)
            {
                float angle=2*PI*j/sides;
                var edge=hub+(side*Cos(angle)+Vector3.up*Sin(angle))*(.183f+Draw()*.019f);
                Point(edge+front*.081f,new Color(.222f,.134f,.068f)*(.64f+Draw()*.72f),4+i);
            }
            for(int j=0;j<sides;j++) Tri(cap,cap+1+j,cap+1+(j+1)%sides);
        }

        internal Mesh Tracks()
        {
            // A renewed track must not depend on which coat LOD was last seen.
            state=(home.Seed^0x88c92af3u)|1u;
            double x=home.East,z=home.North;
            bool disturbed=GroundLedger.Opened(2,x,z,68) || ImpactField.Intersects(2,x-68,z-68,x+68,z+68);
            for(int i=0;i<8;i++)
            {
                int count=CeilToInt(home.Length(i)*1.7f);
                bool connected=false;
                for(int j=0;j<=count;j++)
                {
                    float t=j/(float)count,metres=home.Length(i)*t;
                    var p=home.Trail(i,metres);
                    bool intact=!disturbed || !GroundLedger.Open(x+p.x,z+p.z) &&
                        Abs(ImpactField.Sample(x+p.x,z+p.z))<.02f;
                    var heading=home.Trail(i,metres+.08f)-home.Trail(i,metres-.08f);
                    var side=Vector3.Cross(Vector3.up,heading).normalized;
                    p.y+=.008f;
                    int a=positions.Count;
                    for(int k=-1;k<=1;k++)
                    {
                        var v=p+side*k*(.137f+Draw()*.047f);
                        if(k!=0) v.y=home.Ground(v.x,v.z)+.004f;
                        Point(v,Peat*((k==0?.63f:.95f)*(.65f+.62f*Draw())),12,(1-SmoothStep(0,1,InverseLerp(.7f,1,t)))*(k==0?1:.23f));
                    }
                    if(connected && intact) for(int k=0;k<2;k++) Quad(a-3+k,a+k,a+1+k,a-2+k);
                    connected=intact;
                }
            }
            return Finish("Hearth approaches");
        }
    }
}

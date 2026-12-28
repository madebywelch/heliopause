using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        // Each stem emerges from one socket in a continuous mass of felt.
        // Both populations inherit that skeleton, including their collider.
        const float WickCollar=.08f;
        internal static int WickCount(int variant) => 4+2*variant;

        static float WickAngle(in FloraLineage line,int stem) =>
            (stem+.11f*(Sample(line.VarietySeed,stem+312)-.5f))*2*PI/WickCount(line.Variant);

        static float WickRing(int variant) => .164f+.043f*variant;

        // t runs from the soil to the growing point. Five chords describe
        // the bow. Refine along those same chords to keep even a distant
        // plume attached to its stem and its contact point.
        internal static Vector3 WickAxis(in FloraLineage line,int stem,float t)
        {
            uint seed=line.VarietySeed;
            float height=stem==0 ? 3.08f : stem==WickCount(line.Variant)/2 ? 2.10f : 2.31f+.69f*Sample(seed,stem+490);
            float s=Clamp01((t-WickCollar)/(1-WickCollar));
            float f=5*s-Floor(5*s);
            float arc=s*(1-s)-f*(1-f)/25;
            var outward=Ray(WickAngle(in line,stem));
            float root=WickRing(line.Variant)+.036f*(Sample(seed,stem+88)-.5f);
            float reach=root+(.19f+.35f*Sample(seed,stem+716))*(s+arc);
            float drift=.60f*(Sample(seed,stem+885)-.5f)*arc;
            return up*Mathf.Lerp(.17f,height,t)+outward*reach+Cross(up,outward)*drift;
        }

        internal static float WickRadius(in FloraLineage line,int stem,float t)
        {
            t=Clamp01((t-WickCollar)/(1-WickCollar));
            return (.0617f+.0015f*Sample(line.VarietySeed,stem+584))*(1-.38f*t-.39f*t*t*t);
        }

        void WickwoodStems()
        {
            int n=WickCount(variant);
            float pitch=2*PI/n, ring=WickRing(variant);
            Color peat=new Color32(57,47,38,0), felt=new Color32(110,87,60,0);
            Color bud=new Color32(91,119,77,0);
            int heart=points.Count;
            Vertex(up*.234f,peat,0,.025f,blade:-5);
            Vertex(zero,peat,0,0,blade:-5);
            int sector=points.Count;
            for(int i=0;i<n;i++)
            {
                float a=WickAngle(in lineage,i), b=(i-.5f)*pitch;
                Vector3 toe=Ray(a+.15f*(Sample(lineage.VarietySeed,i+132)-.5f)), cleft=Ray(b);
                float size=Sample(lineage.VarietySeed,i+315);
                Vertex(cleft*(ring+.054f)+up*.181f,peat,b,.004f,blade:-5);
                Vertex(toe*(ring+.087f+.069f*size)+up*(.145f+.025f*size),felt,a,0,blade:-5);
                Vertex(cleft*(ring-.071f)+up*.259f,peat,b,.034f,blade:-5);
                Vertex(toe*(ring-.114f)+up*.278f,felt,a,.042f,blade:-5);
                Vertex(cleft*(ring+.087f),peat,b,0,blade:-5);
                Vertex(toe*(ring+.120f+.062f*size),peat,a,0,blade:-5);
            }
            // Index shared seams, including the underside revealed when
            // the entire foot is torn free. No embedded or overlapping caps.
            System.Span<int> socket=stackalloc int[6];
            int sides=collision ? 6 : Pick(12,6,6);
            int steps=collision ? 5 : Pick(20,10,5);
            float section=0;
            for(int i=0;i<n;i++)
            {
                int own=sector+6*i, next=sector+6*((i+1)%n);
                Tri(heart,next+2,own+3);
                Tri(heart,own+3,own+2);
                Tri(heart+1,own+4,own+5);
                Tri(heart+1,own+5,next+4);
                Tri(own+4,own,own+5);
                Tri(own+5,own,own+1);
                Tri(own+5,own+1,next+4);
                Tri(next+4,own+1,next);
                socket[0]=own+1;
                socket[1]=next;
                socket[2]=next+2;
                socket[3]=own+3;
                socket[4]=own+2;
                socket[5]=own;
                float angle=WickAngle(in lineage,i);
                float radius=WickRadius(in lineage,i,0);
                section+=radius*radius*radius;
                int collar=points.Count;
                for(int j=0;j<=steps;j++)
                {
                    float t=Mathf.Lerp(WickCollar,1,j/(float)steps);
                    var center=WickAxis(in lineage,i,t);
                    float r=WickRadius(in lineage,i,t);
                    int row=points.Count;
                    var tone=Color.Lerp(felt,bud,t*t);
                    for(int k=0;k<sides;k++)
                    {
                        float a=angle+k*(2*PI/sides);
                        float ridge=Sin(4*a+7*t)+.6f*Sin(7*a-4*t);
                        var p=center+Ray(a)*(r*(1+.017f*ridge));
                        Vertex(p,tone*(.95f+.12f*ridge),a,t,blade:-5);
                    }
                    if(j==0) WickSocket(socket,row,sides,i,felt);
                    else
                    {
                        // New growth has smooth skin. Lower down, the old
                        // leaf bases remain as overlapping folded scales.
                        int phase=(int)(6*Sample(lineage.Seed,j+321*i));
                        int stride=lod==0 && t<.36f ? 3 : 6;
                        for(int k=0;k<sides;k++)
                        {
                            int a=collar+k, b=collar+(k+1)%sides;
                            int c=row+k, d=row+(k+1)%sides;
                            if(collision || lod==2 || t>.84f || (k+phase)%stride!=0)
                            {
                                Tri(a,c,b);
                                Tri(b,c,d);
                                continue;
                            }
                            float variation=Sample(lineage.Seed,i*500+j*sides+k);
                            float arc=angle+(k+.5f)*(2*PI/sides);
                            var ridge=Ray(arc)*(r*(.12f+.32f*variation)*(1-.65f*t));
                            WickScale(a,b,c,d,arc,tone,ridge,variation);
                        }
                    }
                    collar=row;
                }
                WickTip(collar,sides,i,bud);
            }
            // The joined stems bear one bending load. Their moments add.
            stout=Pow(section,1f/3);
        }

        // Water threads reach the pale heart of a rolled growing tip.
        // A few centimetres of fresh growth bend out toward the light.
        void WickTip(int collar,int sides,int stem,Color bud)
        {
            if(collision || lod==2)
            {
                for(int k=1;k<sides-1;k++) Tri(collar,collar+k+1,collar+k);
                return;
            }
            var tip=WickAxis(in lineage,stem,1);
            float angle=WickAngle(in lineage,stem);
            float vigor=Sample(lineage.Seed,330+stem);
            var shoot=Ray(angle+2*vigor-1)*(.006f+.009f*vigor)+up*(.021f+.019f*vigor);
            int core=points.Count;
            Vertex(tip+shoot,new Color32(179,163,81,0),0,1,blade:-5);
            for(int k=0;k<sides;k++)
            {
                float a=angle+k*(2*PI/sides);
                var thread=Vector3.Lerp(tip,points[collar+k],.61f);
                var roll=shoot*(.43f+.16f*Sin(3*a));
                Vertex(thread+roll,bud*(k%2==0?.78f:1.31f),a,1,blade:-5);
                int next=(k+1)%sides;
                int l=core+1+k,r=core+1+next;
                Tri(collar+k,l,collar+next);
                Tri(collar+next,l,r);
                Tri(core,r,l);
            }
        }

        // The thick, lobed foot turns in under the lean of each stem.
        // Follow its first chord so the transition is tangent at the neck.
        void WickSocket(System.ReadOnlySpan<int> socket,int collar,int sides,int stem,Color felt)
        {
            if(sides==6)
            {
                for(int k=0;k<sides;k++)
                {
                    int next=(k+1)%sides;
                    Tri(socket[k],collar+k,socket[next]);
                    Tri(socket[next],collar+k,collar+next);
                }
                return;
            }
            float angle=WickAngle(in lineage,stem);
            var tangent=WickAxis(in lineage,stem,.14f)-WickAxis(in lineage,stem,WickCollar);
            tangent.y=0;
            int rim=points.Count;
            for(int j=1;j<=3;j++)
            for(int k=0;k<sides;k++)
            {
                int a=socket[k/2], b=socket[(k/2+1)%6];
                int c=collar+k;
                var heel=k%2==0 ? points[a] : (points[a]+points[b])*.5f;
                float f=j*.25f, rise=f*(.54f+.46f*f);
                float arc=angle+2*PI*k/sides;
                float flute=Sin(5*arc-1.6f*f);
                var joint=Vector3.Lerp(heel,points[c],f*(2-f))-tangent*(f*f*(1-f));
                joint+=Ray(arc)*(.026f*flute*f*(1-f));
                joint.y=Mathf.Lerp(heel.y,points[c].y,rise);
                float height=Mathf.Lerp(Max(0,(heel.y-.17f)/2.6f),WickCollar,rise);
                Vertex(joint,felt*(.96f+.13f*flute),arc,height,blade:-5);
            }
            for(int j=1;j<=3;j++)
            for(int k=0;k<sides;k++)
            {
                int a=socket[k/2], b=socket[(k/2+1)%6];
                int lo=rim+(j-1)*sides+k, hi=rim+(j-1)*sides+(k+1)%sides;
                if(j==1)
                {
                    Tri(a,lo,hi);
                    if(k%2==1) Tri(a,hi,b);
                }
                int top=j==3 ? collar : rim+j*sides;
                int l=top+k, r=top+(k+1)%sides;
                if(j==2 && (k+stem)%4==0)
                {
                    float variation=Sample(lineage.Seed,789+stem*sides+k);
                    float arc=angle+(k+.5f)*(2*PI/sides);
                    WickScale(lo,hi,l,r,arc,felt,Ray(arc)*(.007f+variation*.010f),variation);
                }
                else
                {
                    Tri(lo,l,hi);
                    Tri(hi,l,r);
                }
            }
        }

        // A turned lip and the dark crease beneath it share the edges
        // of the bark cell. The points stay attached after a fall.
        void WickScale(int a,int b,int c,int d,float arc,Color tone,Vector3 ridge,float variation)
        {
            float top=uv[c].y, baseHeight=uv[a].y;
            float shoulder=.52f+.33f*variation;
            float hang=.19f+.19f*variation;
            var left=Vector3.Lerp(points[a],points[c],shoulder);
            var right=Vector3.Lerp(points[b],points[d],.77f);
            var keel=Vector3.Lerp(Vector3.Lerp(points[a],points[c],hang),
                Vector3.Lerp(points[b],points[d],hang),.23f+.53f*variation);
            float low=Mathf.Lerp(baseHeight,top,hang);
            float high=Mathf.Lerp(baseHeight,top,.7f);
            var edge=Color.Lerp(tone,new Color32(173,131,72,0),(1-top)*(.4f+.6f*variation));
            int l=points.Count, h=l+1, tip=l+2, crease=l+3;
            Vertex(Vector3.Lerp(left,right,.14f)+ridge*.36f,tone,arc-.15f,high,blade:-5);
            Vertex(Vector3.Lerp(left,right,.82f)+ridge*.66f,edge,arc+.15f,high,blade:-5);
            float drop=Min(.004f+.017f*variation,(points[c].y-points[a].y)*.16f);
            Vertex(keel+ridge-up*drop,edge*1.17f,arc,low,blade:-5);
            Vertex(keel,tone*.66f,arc,low,blade:-5);
            Tri(a,c,l); Tri(c,d,l); Tri(l,d,h); Tri(d,b,h);
            Tri(a,l,tip); Tri(l,h,tip); Tri(tip,h,b);
            Tri(a,tip,crease); Tri(tip,b,crease); Tri(a,crease,b);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The ivory spiral, one waist-high spike among the low Knotblooms of a damp
    // hollow. Its flower stem rolls up like the cyme of a forget-me-not (Myosotis):
    // petals overlap on the outside of the curl, nectar beads sit on the inside.
    internal static partial class Knotbloom
    {
        // All heads open and none spent at the season FloraLife gives it.
        const float IvoryDelay=.30f, Hub=.575f;
        // Distance from the hub at every quarter turn, from the stem to the tip.
        static readonly float[] Curl={.310f,.246f,.226f,.205f,.142f,.076f,.045f,.026f},
            Length={.140f,.132f,.120f,.094f,.072f,.049f,.027f,.011f};

        static float Along(float[] table,float turn)
        {
            float x=Clamp(turn,0,table.Length-1);
            int i=Min((int)x,table.Length-2);
            float f=x-i,a=table[Max(0,i-1)],b=table[i],c=table[i+1],d=table[Min(table.Length-1,i+2)];
            return b+.5f*f*(c-a+f*(2*a-5*b+4*c-d+f*(3*(b-c)+d-a)));
        }

        static Vector3 Outward(float turn) => new(Sin(turn*PI/2),-Cos(turn*PI/2),0);

        // The curl leans a little out of its plane, so it also reads from the side.
        static Vector3 Rachis(float turn) => Outward(turn)*Along(Curl,turn)+new Vector3(0,Soil+Hub,.012f*turn-.03f);

        // Visitors stand on the crest petals, the highest and freest place.
        static Head Crest()
        {
            var top=Rachis(2)+Outward(2)*(.55f*Along(Length,2));
            return new Head(Vector3.up*(Soil-.012f),Rachis(0),top,Vector3.up,1,IvoryDelay);
        }

        sealed partial class Body
        {
            static readonly Color Pale=new(.97f,.93f,.79f), Warm=new(.93f,.85f,.66f), Throat=new(.80f,.73f,.44f),
                Amber=new(.93f,.47f,.08f), Blade=new(.33f,.55f,.42f), Shade=new(.17f,.33f,.25f), Spike=new(.50f,.53f,.24f);

            // About 1800 triangles, 400, and 200. At most one grows in eight metres.
            void Spiral(int lod)
            {
                int leaves=lod==0 ? 17 : lod==1 ? 11 : 7;
                for(int i=0;i<leaves;i++) Basal(i,leaves,lod);

                // Petals crowd towards the tip as they shrink.
                int nodes=lod==0 ? 64 : lod==1 ? 34 : 18;
                var at=Nodes(nodes);
                var line=new List<Vector3>();
                var foot=Vector3.up*(Soil-.012f);
                var knee=new Vector3(-.045f,Soil+.25f,-.03f);
                int bends=lod==0 ? 5 : 2;
                for(int i=0;i<bends;i++)
                {
                    float t=i/(float)bends;
                    line.Add((1-t)*(1-t)*foot+2*t*(1-t)*knee+t*t*Rachis(0));
                }
                foreach(float turn in at) line.Add(Rachis(turn));
                // From afar the stem itself carries the amber of the beads.
                Vine(line,bends,lod);
                for(int i=0;i<nodes;i++)
                {
                    float rank=.35f+.30f*i/(nodes-1);
                    for(int k=-1;k<=1;k+=2) Petal(at,i,k,rank,lod);
                    if(lod==2) continue;
                    float size=Along(Length,at[i])*(lod==0 ? .105f : .14f);
                    Disc(Rachis(at[i])-Outward(at[i])*(size*.75f),size,Amber,IvoryDelay,.5f,DiscPart,1);
                }
            }

            static float[] Nodes(int count)
            {
                const int steps=420;
                var sum=new float[steps+1];
                float end=Curl.Length-1;
                for(int i=1;i<=steps;i++)
                {
                    float a=end*(i-1)/steps,b=end*i/steps;
                    sum[i]=sum[i-1]+(Rachis(b)-Rachis(a)).magnitude/Along(Length,(a+b)*.5f);
                }
                var at=new float[count];
                int s=1;
                for(int i=0;i<count;i++)
                {
                    float want=sum[steps]*i/(count-1);
                    while(s<steps && sum[s]<want) s++;
                    at[i]=end*(s-1+InverseLerp(sum[s-1],sum[s],want))/steps;
                }
                return at;
            }

            void Vine(List<Vector3> line,int bends,int lod)
            {
                int first=points.Count;
                for(int i=0;i<line.Count;i++)
                {
                    var way=(line[Min(i+1,line.Count-1)]-line[Max(i-1,0)]).normalized;
                    bool curl=i>=bends;
                    float t=curl ? (i-bends)/(float)(line.Count-1-bends) : 0;
                    float wide=curl ? Lerp(.0085f,.0015f,t) : .0095f;
                    var tint=curl ? Color.Lerp(Spike,lod==2 ? Amber : Warm,lod==2 ? .8f : .3f) : Color.Lerp(Stem,Spike,i/(float)bends);
                    for(int k=-1;k<=1;k+=2)
                        Point(line[i],way,tint,StemPart,k,i/(float)(line.Count-1),Sway(line[i]),IvoryDelay,.5f,
                            curl ? .12f : .35f,Vector3.zero,Vector3.zero,Vector3.up*wide);
                    if(i==0) continue;
                    int q=first+2*i-2;
                    faces.AddRange(new[]{q,q+2,q+3,q,q+3,q+1});
                }
            }

            // Everything on the curl moves with the stem under it.
            static float Sway(Vector3 p) => .016f*Clamp01((p.y-Soil)/.9f);

            // Two rows spread to either side of the curl, so it is never a flat disc.
            void Petal(float[] at,int i,int side,float rank,int lod)
            {
                float turn=at[i],length=Along(Length,turn)*Draw(.94f,1.06f);
                var root=Rachis(turn);
                var ahead=(Rachis(turn+.02f)-Rachis(turn-.02f)).normalized;
                var outward=Outward(turn);
                var flank=Vector3.forward*side;
                var way=(outward*.87f+flank*Draw(.40f,.56f)).normalized;
                var face=(flank*.87f-outward*.48f).normalized;
                // Tilted like shingles, each petal lies over the edge of the next.
                var across=(ahead+face*.30f).normalized;
                float wide=length*(lod==0 ? .25f : lod==1 ? .46f : .78f);
                var shutWay=(ahead*.86f+outward*.46f+flank*.16f).normalized;
                var hang=(Vector3.down*.85f+outward*.30f+flank*.22f).normalized;
                var tint=Color.Lerp(Pale,Warm,Draw(0,1));
                var crown=Vector3.ClampMagnitude(new Vector3(face.x+outward.x*.4f,0,face.z),1);
                int rows=lod==0 ? 5 : 2,first=points.Count;
                for(int r=0;r<=rows;r++)
                {
                    // Rows crowd towards the tip, which ends round and not in a spike.
                    float t=1-Pow(1-r/(float)rows,1.5f),half=r==rows ? 0 : wide*Width(t);
                    // Sickle petals: the tip sweeps along the curl and turns back outwards.
                    var mid=way*(length*t*(1-.10f*t))+ahead*(length*.46f*t*t)+face*(length*.16f*t*t);
                    var n=(face-way*(.32f*t)).normalized;
                    var tone=Color.Lerp(Throat,tint,SmoothStep(0,1,t/.42f));
                    for(int k=-1;k<=1;k+=2)
                    {
                        if(r==rows && k>0) break;
                        var offset=mid+across*(k*half);
                        Point(root+offset,(n+across*(k*.38f)).normalized,tone,BladePart,r==rows ? 0 : k,t,Sway(root)+.004f*t,
                            IvoryDelay,rank,.34f*(1-t)*(1-t),crown,
                            shutWay*(length*.82f*t)+across*(k*half*.45f)-offset,
                            hang*(length*.74f*t)+across*(k*half*.5f)-offset);
                    }
                }
                Blades(first,rows,face);
            }

            // Narrow at the claw, widest past the middle, then a rounded point.
            static float Width(float t) => .30f+.72f*Sin(PI*(.10f+.72f*t));

            void Basal(int i,int count,int lod)
            {
                // Inner leaves stand up around the stem, outer ones arch to the ground.
                float age=i/(float)(count-1);
                var o=Ray(i*2.39996f+.4f);
                var side=Vector3.Cross(Vector3.up,o);
                float reach=Lerp(.15f,.33f,age)*Draw(.92f,1.08f),high=Lerp(.17f,.05f,age)*Draw(.90f,1.10f);
                float wide=Lerp(.040f,.056f,age)*(lod==0 ? 1 : lod==1 ? 1.25f : 1.6f);
                var root=Vector3.up*(Soil-.008f)+o*.008f;
                var tip=o*reach+Vector3.up*(Soil+high)+side*(reach*.16f);
                var knee=o*(reach*.42f)+Vector3.up*(Soil+high*1.02f+.045f);
                int rows=lod==0 ? 5 : lod==1 ? 3 : 2,first=points.Count;
                var tone=Color.Lerp(Blade*1.06f,Blade*.86f,Draw(0,1));
                // A trough along the midrib, so both halves catch the light apart.
                int lanes=lod==0 ? 3 : 2;
                for(int r=0;r<=rows;r++)
                {
                    float t=r/(float)rows;
                    var p=(1-t)*(1-t)*root+2*t*(1-t)*knee+t*t*tip;
                    var along=((1-t)*(knee-root)+t*(tip-knee)).normalized;
                    var across=Vector3.Cross(Vector3.up,along).normalized;
                    var up=Vector3.Cross(along,across).normalized;
                    if(r==rows)
                    {
                        Point(p,up,tone,BladePart,0,1,.006f,2,Draw(.35f,.65f),0,o*.7f,Vector3.zero,Vector3.zero);
                        break;
                    }
                    float half=wide*(.38f+.68f*Sin(PI*Min(.9f,.12f+.66f*t)));
                    for(int l=0;l<lanes;l++)
                    {
                        float x=2*l/(lanes-1f)-1;
                        Point(p+across*(x*half)+up*(Abs(x)*half*.30f),(up-across*(x*.42f)).normalized,
                            Color.Lerp(Shade,tone,.25f+.75f*t),BladePart,x,t,.006f*t,2,.5f,.55f*(1-t),o*.7f,Vector3.zero,Vector3.zero);
                    }
                }
                Blades(first,rows,Vector3.up,lanes);
            }

            // Rows of points that close in one tip. The leaf material is two-sided.
            void Blades(int first,int rows,Vector3 front,int lanes=2)
            {
                void Face(int a,int b,int c)
                {
                    bool turned=Vector3.Dot(Vector3.Cross(points[b]-points[a],points[c]-points[a]),front)<0;
                    faces.AddRange(turned ? new[]{a,c,b} : new[]{a,b,c});
                }
                for(int r=0;r<rows;r++)
                for(int l=0;l<lanes-1;l++)
                {
                    int a=first+r*lanes+l;
                    if(r==rows-1) { Face(a,first+rows*lanes,a+1); continue; }
                    Face(a,a+lanes,a+lanes+1);
                    Face(a,a+lanes+1,a+1);
                }
            }
        }
    }
}

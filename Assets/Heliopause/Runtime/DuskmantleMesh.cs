using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        // A continuous pleated sheet on a stalk tall enough to clear the
        // loose snow. Each coarser rim keeps every other rib.
        const float FanStalk=.235f, FanReach=.34f;
        // Flora.shader draws the sheet in towards the tip of the stalk as it is eaten.
        internal static float FanHeight(FloraLineage line,float remaining) => FanStalk+FanReach*line.Length*remaining;

        void Thawfold()
        {
            stout=.006f;
            int ribs=Pick(16,8,4);
            var neck=up*FanStalk+forward*.04f;
            var stem=new Color(.27f,.23f,.15f,0);
            var jade=new Color(.075f,.32f,.27f);
            var silver=new Color(.83f,.91f,.96f);
            void Vertex(Vector3 pos,Vector3 margin,Vector3 fold,Color pigment,float u,float t,int groove=0)
            {
                points.Add(pos);
                colors.Add(pigment);
                uv.Add(new Vector4(u,t,.07f*t,range));
                joints.Add(new Vector4(fold.x,fold.z,.48f,3.25f));
                tissue.Add(new Vector4(margin.x,margin.y,margin.z,fold.y));
                // A whole unit on the shelter marks a groove for Flora.shader.
                crown.Add(new Vector4(groove+.58f*(1-t),u*.6f,.42f,1.47f));
            }
            void Triangle(int a,int b,int c)
            {
                faces.Add(a); faces.Add(b); faces.Add(c);
            }
            // Repeat the two neck corners for the jade sheet. Both sides
            // need the same margin so Thin moves them together.
            for(int i=0;i<6;i++)
            {
                float sign=i%2==0?-1:1;
                var edge=right*(.008f*sign);
                Vertex((i<2?zero:neck)+edge,edge,zero,i<4?stem:jade,sign,0);
            }
            Triangle(0,2,1);
            Triangle(1,2,3);
            for(int j=0;j<=ribs;j++)
            {
                float u=2f*j/ribs-1;
                int groove=j%2;
                float ridge=1-2*groove;
                float reach=FanReach*lineage.Length*(1-.24f*u*u);
                var open=up*(reach*Cos(u*1.12f))+right*(reach*Sin(u*1.12f))
                    +forward*(.013f*ridge+.063f*u*u);
                var shut=up*(.32f*lineage.Length*(1-.12f*u*u))+right*(.062f*u)+forward*(.009f*ridge);
                var margin=open-up*open.y;
                var pigment=Color.Lerp(jade,silver,ridge>0?.16f:.01f);
                int i=points.Count;
                int anchor=j<=ribs/2?4:5;
                if(j==ribs/2) Triangle(4,i,5);
                if(lod==2)
                {
                    Vertex(neck+open,margin,shut-open,pigment,u,1,groove);
                    if(j>0) Triangle(anchor,i-1,i);
                    continue;
                }
                Vertex(neck+open*.96f,margin*.96f,(shut-open)*.96f,pigment,u,.96f,groove);
                Vertex(neck+open,margin,shut-open,silver,u,1,groove);
                if(j==0) continue;
                Triangle(anchor,i-2,i);
                Triangle(i-2,i-1,i);
                Triangle(i,i-1,i+1);
            }
        }

        // Five cushions per ground-cover site. Coarser meshes keep the same
        // cushion centres and trade groups of shoots for broader silhouettes.
        void Duskmantle()
        {
            if(lineage.Thawfold) { Thawfold(); return; }
            const float Bed=.032f; // FloraField.Burial for ground cover
            var frozenScale=new Vector3(1,.68f,1);
            const float frozenTilt=12*Deg2Rad;
            stout=.0018f;
            pulp=.008f;
            int shoots=lod==0?8:lod==1?4:3;
            int leaves=lod==0?7:lod==1?3:1;
            float Noise(int n) => Sample(lineage.Seed,n);

            // The flora pass linearises the vertex pigment. These are the
            // reflectances of exposed leaves, before the shelter of a tuft.
            Color pigment=lineage.Variant switch
            {
                1 => new Color(.20f,.085f,.022f),
                2 => lineage.Population==0?new Color(.036f,.068f,.017f):new Color(.115f,.032f,.036f),
                _ => new Color(.075f,.080f,.022f)
            };
            Color peat=new Color(.019f,.011f,.006f).gamma;
            Color rust=new Color(.16f,.03f,.012f).gamma;
            Color tip=pigment.gamma;
            float phase=0,id=0;
            void Vertex(Vector3 p,Vector3 edge,Color color,float u,float v,float flex=0,Vector3 fold=default)
            {
                points.Add(p+edge);
                colors.Add(color);
                uv.Add(new Vector4(u,v,flex,range));
                // No woody branches or sag lever. Unfurl uses those slots for
                // the frozen leaf tip displacement, weighted by blade.y.
                joints.Add(new Vector4(fold.x,fold.z,phase,3));
                tissue.Add(new Vector4(edge.x,edge.y,edge.z,fold.y));
                var normal=(up+new Vector3(p.x,0,p.z)*3).normalized;
                crown.Add(new Vector4(.78f*Clamp01(1-(p.y-Bed)/.086f),normal.x,normal.z,id));
            }
            void Face(int a,int b,int c)
            {
                faces.Add(a);
                faces.Add(b);
                faces.Add(c);
            }
            void Stem(Vector3 root,Vector3 top,Vector3 side,Color color,float flex)
            {
                int i=points.Count;
                Vertex(root,-side,peat,-1,0);
                Vertex(root,side,peat,1,0);
                Vertex(top,-side*.55f,color,-1,1,flex);
                Vertex(top,side*.55f,color,1,1,flex);
                Face(i,i+2,i+1);
                Face(i+1,i+2,i+3);
            }
            for(int k=0;k<5;k++)
            {
                float a=k*PI*.5f+Noise(k)*.42f;
                var centre=k==0?zero:Ray(a)*(.095f+.054f*Noise(k+5))*lineage.Spread;
                float height=(.052f+.046f*Noise(12+k))*lineage.Length*(lineage.Variant==1?1.21f:1);
                for(int s=0;s<shoots;s++)
                {
                    if(lod==2 && s==2 && k>1) continue;
                    int index=20+k*8+s;
                    phase=Noise(index);
                    float angle=a+s*Turn+phase*.45f;
                    var outwards=Ray(angle);
                    float distance=Sqrt(Repeat(.23f+s*.381966f,1));
                    var basePoint=centre+outwards*(.082f*distance);
                    var top=basePoint+up*(Bed+height*(1-.33f*distance*distance)*(.68f+.44f*phase))
                        +outwards*(.008f+.009f*distance);
                    var axis=Scale(top-basePoint,frozenScale).normalized;
                    Color tuft=Color.Lerp(peat,tip,.75f+.25f*Noise(100+index));
                    id=1.06f+.88f*phase;
                    if(lod<2)
                        Stem(basePoint,top,Ray(angle+PI*.5f)*(lod==0?.0011f:.0028f),tuft,0);
                    for(int j=0;j<leaves;j++)
                    {
                        float t=(j+1f)/leaves;
                        float azimuth=angle+j*Turn*lineage.Curl;
                        float tilt=lod==2?0:(75-35f*j/(leaves-1))*Deg2Rad;
                        float length=lod==0?.019f:.029f;
                        var node=lod==2?basePoint:Vector3.Lerp(basePoint,top,.49f+.46f*t);
                        var direction=Ray(azimuth);
                        var apex=lod==2?top:node+(direction*Sin(tilt)+up*Cos(tilt))*length;
                        var fold=zero;
                        if(lod<2)
                        {
                            var radial=ProjectOnPlane(direction,axis).normalized;
                            var frozen=axis*Cos(frozenTilt)+radial*Sin(frozenTilt);
                            fold=frozen*(frozenScale.y*length)-Scale(apex-node,frozenScale);
                        }
                        var side=Ray(azimuth+PI*.5f)*lineage.Width*(lod==0?.0023f:lod==1?.0065f:.013f);
                        int i=points.Count;
                        id=1.06f+.88f*Noise(index*8+j+300);
                        if(lod==0)
                        {
                            var mid=Vector3.Lerp(node,apex,.39f);
                            Vertex(node,zero,tuft,0,0,fold:fold);
                            Vertex(mid,-side,tuft,-1,.39f,fold:fold);
                            Vertex(mid,side,tuft,1,.39f,fold:fold);
                            Vertex(apex,zero,tip,0,1,fold:fold);
                            Face(i,i+1,i+2);
                            Face(i+2,i+1,i+3);
                        }
                        else
                        {
                            Vertex(node,-side,tuft,-1,0,fold:fold);
                            Vertex(node,side,tuft,1,0,fold:fold);
                            Vertex(apex,zero,tip,0,1,fold:fold);
                            Face(i,i+1,i+2);
                        }
                    }
                }

                // Fewer, broader shoots keep the same total blade width on snow.
                // Keep the original seed stride so retained shoots stay in place.
                int young=Pick(28,5,0);
                for(int frond=0;frond<young;frond++)
                {
                    int index=1100+k*42+frond;
                    phase=Noise(index);
                    id=1.06f+.88f*phase;
                    float angle=a+frond*Turn+.4f*phase;
                    var basePoint=centre+Ray(angle)*(.102f*Sqrt(phase));
                    float reach=Bed+height*(.27f+.49f*Noise(index+280));
                    var leaf=Ray(angle+1.5f)*(lod==0?.0042f:.00672f);
                    var middle=basePoint+up*(reach*.79f)+Ray(angle)*.004f;
                    int i=points.Count;
                    Vertex(basePoint,zero,peat,0,0);
                    Vertex(middle,-leaf,Color.Lerp(peat,tip,.71f),-1,.63f);
                    Vertex(middle,leaf,Color.Lerp(peat,tip,.71f),1,.63f);
                    Vertex(basePoint+up*reach+Ray(angle)*.013f,zero,tip,0,1);
                    Face(i,i+1,i+2);
                    Face(i+2,i+1,i+3);
                }
                // One fertile tuft. Capsule and stem tip share their exact
                // wind deflection, keeping the nodding head attached.
                if(k!=(int)(lineage.Seed%5u) || lod==2) continue;
                for(int s=0;s<(lod==0?9:4);s++)
                {
                    phase=Noise(800+s);
                    id=1.06f+.88f*phase;
                    var toward=Ray(a+s*Turn);
                    var side=Cross(up,toward);
                    var foot=centre+toward*(.015f+.027f*phase);
                    var head=foot+up*(Bed+.10f+.06f*Noise(830+s))+toward*.018f;
                    float flex=.015f+.016f*phase;
                    Stem(foot,head,side*(lod==0?.00065f:.0013f),rust,flex);
                    var middle=head+toward*.002f;
                    int i=points.Count;
                    Vertex(head,zero,rust,0,0,flex);
                    Vertex(middle,-side*.0013f,rust,-1,.5f,flex);
                    Vertex(middle,up*.0015f,tip,0,.5f,flex);
                    Vertex(middle,side*.0013f,rust,1,.5f,flex);
                    Vertex(head+toward*.004f-up*.001f,zero,rust,0,1,flex);
                    Face(i,i+1,i+2);
                    Face(i,i+2,i+3);
                    Face(i+1,i+4,i+2);
                    Face(i+2,i+4,i+3);
                }
            }
        }
    }
}

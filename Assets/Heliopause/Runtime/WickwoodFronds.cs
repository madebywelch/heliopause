using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        // Every resolution keeps all 26 attachment points per stem. The
        // nearest mesh resolves the side branches separately. Their smaller
        // paired leaflets use the same contour in all four render passes.
        internal const int WickFronds=26;

        void WickwoodFronds()
        {
            for(int stem=0;stem<WickCount(variant);stem++)
            for(int i=0;i<WickFronds;i++)
            {
                int node=stem*WickFronds+i;
                float q=i/(WickFronds-1f), t=.338f+.65f*q;
                float phase=Sample(3021+node);
                float bearing=Whorl(node)+stem*.41f;
                Vector3 ray=Ray(bearing), side=Cross(ray,up);
                var basePoint=WickAxis(in lineage,stem,t);
                float height=WickAxis(in lineage,stem,1).y-.17f;
                float radius=WickRadius(in lineage,stem,t);
                float outward=Dot(ray,new Vector3(basePoint.x,0,basePoint.z).normalized);
                float aim=Clamp01(.5f+.5f*outward);
                float arch=Sin(PI*q);
                float length=Clamp((.54f+.145f*arch+.135f*phase)*(.87f+.13f*aim)*lineage.Length,.555f,.79f);
                float width=(.074f+.034f*arch+.023f*phase)*lineage.Width;
                float start=.025f+.73f*q+.34f*(phase-.35f)-.29f*(1-aim);
                float curve=1.72f+.47f*Sample(5013+node);
                float sweep=.46f*(Sample(6731+node)-.5f);
                int mask=t<.8f?1<<stem:0;
                // The lateral drift adds length to the arch. Bound the
                // integral of sqrt(1+4*sweep^2*f^2) over the whole curve.
                length=Min(length,.8f/(1+(2f/3)*sweep*sweep));
                Color amber=new Color32(174,111,54,255);
                Color olive=Color.Lerp(shade,light,.50f+.38f*phase+.12f*q);
                var tone=Color.Lerp(olive,amber,.80f*Pow(1-q,4));
                var patina=Color.Lerp(new Color32(79,144,129,255),new Color32(124,157,89,255),aim*phase);
                tone=Color.Lerp(tone,patina,(.25f+.26f*q)*phase);
                Color growing=Color.Lerp(light,new Color32(202,161,87,255),.21f+.37f*phase);
                growing=Color.Lerp(growing,patina,.46f*q);
                var hinge=basePoint+ray*(radius*.64f);

                // A circular arch starts above the horizon and curves under
                // its own weight. At rest the tip lies down the *same* stem,
                // following the lean instead of cutting through the wood.
                void Midrib(float f,out Vector3 open,out Vector3 folded)
                {
                    float a=start-curve*f;
                    open=hinge+(length/curve)*(ray*(Sin(start)-Sin(a))+up*(Cos(a)-Cos(start)))+
                        side*(sweep*length*f*f);
                    float down=Min(length*.92f,t*height-.25f);
                    float u=t-f*down/height;
                    float sleeve=WickRadius(in lineage,stem,u)*(.64f+.65f*Clamp01(10*f));
                    folded=WickAxis(in lineage,stem,u)+ray*(sleeve+.060f*Sin(PI*.86f*f));
                }

                void Emit(Vector3 p,Vector3 folded,Color pigment,float u,float v,float f,int blade)
                {
                    float sway=f*f/lineage.Stiffness;
                    // Keep the bend weights at the attachment at zero.
                    Vertex(p,pigment,u,v,.078f*sway,new Vector3(ray.x,ray.z,phase),folded-p,mask,blade);
                }

                int steps=Pick(11,5,3);
                int previous=-1;
                for(int j=0;j<=steps;j++)
                {
                    float f=j/(float)steps;
                    Midrib(f,out var centre,out var closed);
                    float angle=start-curve*f;
                    var normal=up*Cos(angle)-ray*Sin(angle);
                    var tangent=up*Sin(angle)+ray*Cos(angle);
                    float twist=.41f*Sin(phase*8+f*3.2f);
                    var span=side*Cos(twist)+normal*Sin(twist);
                    float size=width*Pow(Max(0,Sin(f*PI)),.66f);
                    float w=lod==0?.0062f*(1-.88f*f):.004f+size*(lod==1?1.29f:1.42f);
                    Color tint=Color.Lerp(tone,growing,f*.83f);
                    int row=points.Count;
                    int jump=lod==0?1:2;
                    int stride=lod==0?3:2;
                    float keel=w*.77f;
                    for(int k=-1;k<=1;k+=jump)
                    {
                        float offset=w*k, lift=k==0?keel:0;
                        Emit(centre+span*offset+normal*lift,
                            closed+side*(offset*(lod==0?1:.41f))+ray*lift,
                            lod==0?Color.Lerp(tint,amber,k==0?.68f:.27f):tint,k,f,f,lod==0?-6:-7);
                    }
                    if(previous>=0)
                    {
                        for(int edge=0;edge<stride-1;edge++)
                        {
                            Tri(previous+edge,row+edge,previous+edge+1);
                            Tri(previous+edge+1,row+edge,row+edge+1);
                        }
                    }
                    previous=row;
                    if(lod!=0 || j==0 || j==steps) continue;
                    for(int k=-1;k<=1;k+=2)
                    {
                        // Each pinna starts at the keel. The broad shoulder
                        // takes light above it, the slim tip hangs below.
                        float shift=Sample(18021+node*42+4*j+k);
                        float reach=size*(.84f+.34f*shift);
                        float fan=(.023f+.038f*shift+.046f*f)*(.71f+.29f*arch);
                        float widthHere=length/steps*(.49f+.17f*shift);
                        var point=centre+span*(k*reach)+tangent*fan-normal*(reach*(.27f+.26f*shift));
                        var tucked=closed+side*(k*reach*.47f)-up*fan+ray*(.022f*shift);
                        Color tip=Color.Lerp(tint,growing,.28f+.46f*shift);
                        int a=points.Count;
                        Emit(centre+normal*keel,closed+ray*keel,tone,0,0,f,-4);
                        for(int h=0;h<2;h++)
                        {
                            float along=h==0?.28f:.72f;
                            var mid=Vector3.Lerp(centre,point,along)+normal*(reach*(h==0?.19f:.12f));
                            var bent=Vector3.Lerp(closed,tucked,along)+ray*(h==0?.007f:.011f);
                            float sweepBack=reach*(h==0?.055f:.017f);
                            for(int edge=-1;edge<=1;edge+=2)
                            {
                                float z=edge*widthHere*(h==0?1:.84f)-sweepBack;
                                Emit(mid+tangent*z-normal*(.007f*edge*k),bent-up*(z*.85f),
                                    h==0?tint:tip,edge,along,f,-4);
                            }
                        }
                        Emit(point,tucked,tip,0,1,f,-4);
                        Tri(a,a+1,a+2);
                        Tri(a+2,a+1,a+3);
                        Tri(a+2,a+3,a+4);
                        Tri(a+4,a+3,a+5);
                    }
                }
            }
        }
    }
}

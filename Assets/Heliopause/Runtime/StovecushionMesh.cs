using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        // One slightly inset contact surface for every colour and population.
        // The rounded shoulder carries feet even across a level of detail change.
        internal static Mesh StoveShell()
        {
            var form=new FloraGeometry(FloraLineage.For(2,1,0),1,true) { name="Stovecushion support",collision=true };
            form.StoveDome();
            return form.Finish();
        }

        void StoveDome()
        {
            const float height=.62f;
            int sides=Pick(48,20,12),rings=Pick(20,8,5);
            float phase=2*PI*Sample(37);
            var tip=new Color(.095f,.040f,.066f).gamma;
            var baseColour=new Color(.012f,.005f,.009f).gamma;
            var green=new Color(.052f,.106f,.019f).gamma;
            float density=(variant==1?23:variant==2?18:20.4f)/lineage.Width;
            float width=variant==1?.78f:variant==2?1.23f:1;
            stout=.16f;
            pulp=.015f;

            Vector3 Dome(float t,float a)
            {
                float r=Sin(t);
                var p=Ray(a)*r+up*(height*Cos(t));
                if(collision) return p*.976f;
                float lobes=.016f*Sin(a*5+phase+t)+.007f*Cos(a*9+t*3-phase);
                return p*(1+r*lobes);
            }

            // Equal area coordinates keep the rosettes round at the rim.
            void Shell(float t,float a,bool skirt)
            {
                var p=Dome(t,a);
                if(skirt) p=p*.95f+down*.135f;
                var q=Ray(a)*Sqrt(Max(0,1-Cos(t)));
                var pigment=Color.Lerp(baseColour,tip,skirt?0:lod==0?.2f:.56f+.32f*Cos(t));
                Vertex(p,pigment,lod==0?q.x-4:q.x,Max(0,1+q.z),joint:new Vector3(lod==0?0:density,0,phase),blade:-2);
            }
            Shell(0,0,false);
            for(int ring=1;ring<=rings+1;ring++)
            {
                int row=points.Count;
                for(int i=0;i<sides;i++)
                {
                    Shell(Min(ring,rings)*PI/(2*rings),2*PI*i/sides,ring>rings);
                    int a=row+i,b=row+(i+1)%sides;
                    if(ring==1) Tri(0,b,a);
                    else { Tri(a-sides,b-sides,a); Tri(a,b-sides,b); }
                }
            }
            if(collision || lod==2) return;

            // Eight cohorts keep their bearings between resolutions. At
            // arm's length each bunch resolves into several individual fruit.
            var bunches=lod==0?new Vector3[8]:null;
            for(int i=0;i<8;i++)
            {
                float a=Whorl(i)+phase;
                float t=.12f+1.10f*Sqrt((i+.15f+.65f*Sample(i+52))/8);
                var centre=Dome(t,a);
                var tangent=Ray(a+PI*.5f);
                var rise=(Ray(a)*Sin(t)+up*(Cos(t)/height)).normalized;
                var across=Cross(tangent,rise);
                Vector3 Reach(float s) => Cos(s)*tangent+Sin(s)*across;
                for(int b=0;b<(lod==0?3:1);b++)
                {
                    float r=(.014f+.007f*Sample(62+i*3+b))*width;
                    var p=centre+rise*(r*1.32f)+Reach(b*2*PI/3+a)*(.025f*width);
                    int start=points.Count, count=lod==0?16:4, steps=lod==0?10:3;
                    void Fruit(Vector3 v,float h) =>
                        Vertex(p+v*r,green,0,h,joint:new Vector3(0,0,i),margin:v*r,blade:-3);
                    Fruit(rise*.86f,1);
                    for(int k=1;k<steps;k++)
                    {
                        float angle=k*PI/steps;
                        int row=points.Count;
                        for(int j=0;j<count;j++)
                        {
                            Fruit(Reach(2*PI*j/count)*Sin(angle)+rise*Cos(angle),.5f+.5f*Cos(angle));
                            int u=row+j,v=row+(j+1)%count;
                            if(k==1) Tri(start,v,u);
                            else { Tri(u-count,v-count,u); Tri(u,v-count,v); }
                        }
                    }
                    int end=points.Count;
                    Fruit(-rise,0);
                    for(int j=0;j<count;j++) Tri(end,end-count+j,end-count+(j+1)%count);
                }
                if(lod!=0) continue;
                bunches[i]=centre;
                Rosette(centre,rise,tangent,across,a,1.55f*width,true);
            }
            if(lod!=0) return;

            // Close enough to see between leaves. A spiral at nearly equal
            // intervals of surface area packs the buds without radial seams.
            int buds=variant==1?1600:variant==2?1450:1500;
            for(int i=0;i<buds;i++)
            {
                float fraction=(i+.5f)/buds;
                float a=phase+Turn*i+.031f*(Sample(800+i)-.5f);
                float t=Acos(1-fraction*(1-.21f*(1-fraction)))+.021f*(Sample(8600+i)-.5f);
                var centre=Dome(t,a);
                // Leave room for the fruit and its protective collar when
                // the surrounding rosettes fold into tall buds at night.
                bool occupied=false;
                foreach(var bunch in bunches)
                    if((centre-bunch).sqrMagnitude<.0042f*width*width) { occupied=true; break; }
                if(occupied) continue;
                var tangent=Ray(a+PI*.5f);
                var rise=(Ray(a)*Sin(t)+up*(Cos(t)/height)).normalized;
                var across=Cross(tangent,rise);
                Rosette(centre,rise,tangent,across,2*PI*Sample(12000+i),
                    (.82f+.36f*Sample(3000+i))*lineage.Length,false);
            }

            void Rosette(Vector3 centre,Vector3 rise,Vector3 tangent,Vector3 across,float spin,float size,bool guard)
            {
                int hinge=points.Count;
                Vertex(centre-rise*.003f,baseColour,3,0,blade:-2);
                for(int j=0;j<6;j++)
                {
                    float angle=spin+j*Turn+.21f*Sin(spin*5+j*4);
                    var direction=tangent*Cos(angle)+across*Sin(angle);
                    float length=size*(j==5 && !guard?.65f:1);
                    var edge=Cross(rise,direction)*(.015f*width*length);
                    var top=guard ? direction*(.046f*size)+rise*(.009f*size) :
                        direction*(.033f*length)+rise*(.014f*size+.0019f*j);
                    var closed=guard ? direction*(.036f*size)+rise*(.016f*size) :
                        rise*(.023f*size+.0017f*j)+direction*(.010f*length);
                    int k=points.Count;
                    // A raised midrib and rounded, fleshy shoulders. Fold
                    // every point about the common base when the sun sets.
                    void Leaf(float h,float u,float fold)
                    {
                        var p=centre+h*top+u*edge+rise*fold;
                        var bud=(closed-top)*h-.40f*u*edge;
                        Vertex(p,Color.Lerp(baseColour,tip,h),3+u,h,margin:bud,blade:-2);
                    }
                    Leaf(.42f,-.97f,.0006f);
                    Leaf(.54f,0,.0042f);
                    Leaf(.42f,.97f,.0006f);
                    Leaf(.81f,-.68f,.001f);
                    Leaf(.81f,.68f,.001f);
                    Leaf(1,0,0);
                    Tri(hinge,k,k+1);
                    Tri(hinge,k+1,k+2);
                    Tri(k+1,k,k+3);
                    Tri(k+2,k+1,k+4);
                    Tri(k+1,k+3,k+5);
                    Tri(k+4,k+1,k+5);
                }
            }
        }
    }
}

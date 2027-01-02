using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraGeometry
    {
        // Five heads from one low fork. In profile the inner pair stand
        // behind the fan and the outer pair reach towards the viewer.
        // Keep the willow foot so the axe, log and rooted collider agree.
        void Splitfin(WillowPart part)
        {
            int steps=Pick(21,8,3);
            if(lod==2 && part==WillowPart.Whole) Core(4,steps);
            else
            {
                steps=Max(8,steps);
                WillowBole(Pick(20,7,7),steps,part);
                if(part!=WillowPart.Log) WillowRoots();
            }
            if(part==WillowPart.Stump || collision) return;

            float hand=lineage.Population==0 ? 1 : -1;
            for(int i=0;i<5;i++)
            {
                int arm=i-2;
                float side=System.Math.Sign(arm), spread=Abs(arm)*.5f;
                float k=Sample(820+i);
                bool outer=Abs(arm)==2;
                float seat=arm==0 ? .96f : outer ? .30f : .37f;
                var basePoint=Axis.Join(seat,steps);
                float reach=(outer ? 4.55f : 2.22f)*(.94f+.12f*k);
                float height=arm==0 ? 9.86f : outer ? 6.34f : 8.22f;
                var head=new Vector3(side*reach+hand*(.23f-.47f*spread),
                    height+.45f*(k-.5f)+side*hand*.32f,
                    (outer ? .78f : arm==0 ? .1f : -.87f)+side*.47f+Sample(830+i)-.5f);
                // Pull the elbow inward so light shows between rising stems.
                var bow=up*(.17f+.58f*spread)-right*(side*.54f*spread)+forward*(.32f*(k-.5f));
                var path=new Shoot(basePoint,head-basePoint,bow);
                var hinge=new Bough(Sample(840+i));
                int sections=Pick(10,5,3);
                int first=points.Count;
                Stem(path,arm==0 ? .064f : outer ? .143f : .116f,.028f,
                    Pick(8,4,3),sections,branch:hinge);
                // The live limbs carry the same furrowed bark as the bole.
                for(int j=first;j<crown.Count;j++) crown[j]=new Vector4(0,0,0,WillowBark);
                SplitfinHead(path,hinge,sections,i,hand);
            }
        }

        void SplitfinHead(Shoot path,Bough hinge,int sections,int head,float hand)
        {
            // A high tuft of new leaves and six lower sprays. Each spray has
            // its own woody attachment, with blades folding over the rim.
            for(int i=0;i<7;i++)
            {
                int id=head*7+i;
                float a=hand*(i*Turn+.67f*head);
                float k=Sample(860+id);
                bool top=i==6;
                float t=top ? 1 : 1-(.17f+.48f*(1-i/5f))/path.Length;
                var start=path.Join(t,sections);
                var tip=path.At(1)+(top ? up*.48f : Ray(a)*(.48f+.29f*k)+up*(.15f-.60f*(i%3)*.5f));
                var twig=new Shoot(start,tip-start,up*(.13f+.09f*k));
                var joint=hinge.Fork(t);
                int cuts=Pick(3,1,1);
                Limb(twig,joint,.036f,cuts);
                int leaves=Pick(12,4,2);
                for(int j=0;j<leaves;j++)
                {
                    // Thin around the whole spray, retaining the same buds,
                    // wind phase and shedding order at successive distances.
                    int bud=j*(12/leaves), seed=12*id+bud;
                    float m=Sample(1000+seed), n=Sample(1500+seed);
                    float b=a+Turn*bud;
                    float seat=.52f+.48f*Repeat(.39f*bud+.13f*k,1);
                    var root=twig.Join(seat,cuts);
                    var radial=Ray(b);
                    float drop=top ? .32f+.55f*n : .92f+.86f*n;
                    var delta=radial*(.32f+.41f*m)-up*drop;
                    var arch=up*(.39f+.40f*m)+radial*.19f;
                    var leaf=new Shoot(root,delta,arch);
                    float width=Pick(145,284,430)*.001f*(.84f+.32f*n);
                    Blade(leaf,Ray(b+PI*.5f),width,-.34f,1.34f*m-.67f,
                        shade,light*((top ? 1.07f : .82f)+.27f*n),.16f,Pick(5,3,2),
                        lod==0,joint.At(seat),pairs:Pick(9,6,4),bud:seed);
                }
            }
        }
    }
}

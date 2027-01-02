using UnityEngine;
using static UnityEngine.Mathf;
using static UnityEngine.Vector3;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        // Two broken arcs under the crown. Draw every offset before checking the
        // floor so a change to one root cannot move its neighbours.
        void Parasols(in Specimen tree,double x,double z)
        {
            uint state=(tree.lineageSite^0x79a27b91u)|1u;
            float start=2*PI*Draw(ref state);
            float span=Min(3.25f,lines[tree.line].Tree.Crown*tree.CrownScale*.86f);
            if(span<1.45f) return;
            for(int i=0;i<7;i++)
            {
                float a=start+(i<4 ? .46f*i : 3.2f+.57f*(i-4))+.20f*Draw(ref state);
                float r=Mathf.Lerp(1.15f,span,Draw(ref state));
                float yaw=360*Draw(ref state),scale=.68f+.50f*Draw(ref state);
                int form=(int)(Draw(ref state)*3);
                var at=new Vector3(r*Cos(a),0,r*Sin(a));
                double e=x+at.x,n=z+at.z;
                float room=.55f*scale;
                if(DugUnder(e,n,room) || Struck(e,n) || !CachedFloor(e,n,out float y,out var normal) ||
                    y<.15f || normal.y<.88f || InRiver(e,n,y) || OceanWorld.OverlapsRock(world,e,n,room) ||
                    LandingSite.Clear(world,e,n,room) || Homes.Occupied(world,e,n,room) ||
                    Homes.KeepClear(world,e,n,room) || LavaTubes.Around(world,e,n,room+2).active) continue;
                var bed=Habitat.Sample(world,e,n,y,normal);
                if(bed.Soil<.36f || bed.Moisture<.60f || bed.Zone.Celsius<1) continue;
                at.y=y;
                scrapWork.Add(new Scrap { at=at,scale=scale,mesh=FirstParasol+form,
                    turn=Quaternion.FromToRotation(up,normal)*Quaternion.AngleAxis(yaw,up) });
            }
        }
    }

    public sealed partial class FloraGeometry
    {
        internal static Mesh Parasol(FloraLineage line,int form)
        {
            var plant=new FloraGeometry(line,1,litter:true) { name="Parasol" };
            for(int i=0;i<3+form;i++) plant.ParasolStem(i,form);
            for(int i=0;i<plant.points.Count;i++) plant.Shelter(i,-.1f,up);
            return plant.Finish();
        }

        void ParasolStem(int i,int form)
        {
            int seed=3481+form*97+i;
            float a=i*Turn+Sample(seed);
            var outwards=Ray(a);
            var foot=outwards*.04f-up*.045f;
            var hub=outwards*(i==0 ? .06f : .21f+.12f*Sample(seed+6))
                +up*(i==0 ? .63f : .31f+.23f*Sample(seed+12));
            var stem=new Color(.52f,.63f,.26f,0);
            int start=points.Count;
            for(int k=0;k<3;k++)
            {
                var wall=Ray(2*PI*k/3)*.012f;
                Vertex(foot+wall,stem*.55f,0,0,margin:wall,blade:Wood);
                Vertex(hub+wall,stem,0,1,margin:wall,blade:Wood);
                int p=start+2*k,q=start+2*((k+1)%3);
                Tri(p,p+1,q);
                Tri(q,p+1,q+1);
            }

            // Folded blades share a low centre. Raised edges hold dry scraps.
            var axis=(up+outwards*(.15f+.42f*Sample(seed+17))).normalized;
            var side=Cross(axis,outwards).normalized;
            var front=Cross(side,axis);
            float radius=.14f+.055f*Sample(seed+24);
            for(int j=0;j<8;j++)
            {
                float angle=a+j*PI/4;
                var along=front*Cos(angle)+side*Sin(angle);
                var across=Cross(axis,along);
                float length=radius*(.88f+.18f*Sample(seed+32+j));
                var mid=hub+along*(length*.66f)+axis*.026f;
                var edge=across*(length*.31f);
                var green=Color.Lerp(new Color(.19f,.39f,.14f),new Color(.51f,.70f,.31f),Sample(seed+49+j));
                int p=points.Count;
                float blade=1.08f+.10f*j;
                Vertex(hub,green*.58f,0,0,blade:blade);
                Vertex(mid-edge+axis*.014f,green,-1,.65f,margin:-edge,blade:blade);
                Vertex(mid,green*.84f,0,.65f,blade:blade);
                Vertex(mid+edge+axis*.014f,green,1,.65f,margin:edge,blade:blade);
                Vertex(hub+along*length+axis*(.031f+.038f*Sample(seed+63+j)),green*1.12f,0,1,blade:blade);
                Tri(p,p+1,p+2);
                Tri(p,p+2,p+3);
                Tri(p+1,p+4,p+2);
                Tri(p+2,p+4,p+3);
            }
            Bulb(hub-axis*.008f,axis*.047f,.032f,a,stem,new Color(.89f,.91f,.43f),6,3,hub);
            if(i%2==0) Flake(hub+front*.056f+up*.018f,a+1,.048f,.019f,new Color(.67f,.41f,.16f));
        }
    }
}

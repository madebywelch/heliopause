using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // A dead hearth settles to a mat of peat. The richest regrowth is at
    // its edge. The young heap has fresh, loose thatch but no hot core yet.
    internal static class HearthRelics
    {
        static float Peat(float radius,float border,float fleck,out Color hue)
        {
            float r=radius+.24f*border+.24f*(fleck-.5f);
            float mat=SmoothStep(0,1,(6.55f-r)/.78f);
            float rim=SmoothStep(0,1,(r-4.55f)/1.15f);
            float relief=mat*(.028f+.043f*rim+.021f*fleck);
            var peat=Color.Lerp(new Color(.044f,.026f,.018f),new Color(.074f,.052f,.034f),fleck);
            var moss=Color.Lerp(new Color(.027f,.040f,.009f),new Color(.094f,.127f,.041f),fleck);
            hue=Color.Lerp(peat,moss,rim);
            return relief;
        }

        // Stay on the first triangle of a metre square, clear of the diagonal.
        internal static Vector3 Bed(HearthRange site,int slot,Vector3 ring,int x,int z,out Vector3 normal)
        {
            uint seed=unchecked(site.Seed+0x9e3779b9u*(uint)(slot+1));
            float phase=2*PI*OceanWorld.Hash(seed);
            Vector3 Corner(int i,int j)
            {
                float border=Sin(1.15f*i+phase)*Cos(.93f*j-phase);
                float fleck=OceanWorld.Hash(unchecked(seed+(uint)(j*15+i)));
                float y=site.Ground(ring.x+i,ring.z+j)+Peat(Sqrt(i*i+j*j),border,fleck,out _);
                return new Vector3(ring.x+i,y,ring.z+j);
            }
            var a=Corner(x,z);
            var east=Corner(x+1,z)-a;
            var north=Corner(x,z+1)-a;
            normal=Vector3.Cross(north,east).normalized;
            return a+.29f*(east+north);
        }

        internal static Mesh Ruins(HearthRange s,bool dead=false,bool footing=false)
        {
            var positions=new List<Vector3>(1024);
            var hues=new List<Color32>(1024);
            var parts=new List<Vector2>(1024);
            var faces=new List<int>(5304);
            // A ring uses at most 14 x 14 squares, a bud 10 x 10. The grid
            // divides each ground triangle the same way as the contact mesh.
            // End on the bed itself and omit any wholly coplanar triangles.
            for(int slot=footing?4:dead?-1:0;slot<=4;slot++)
            {
                Vector3 centre=default;
                if(slot>=0 && !s.Relic(slot,out centre)) continue;
                bool bud=slot==4;
                int firstFace=faces.Count;
                int half=bud?5:7,stride=half*2+1,first=positions.Count;
                float step=bud?.4f:1;
                uint seed=unchecked(s.Seed+0x9e3779b9u*(uint)(slot+1));
                float phase=2*PI*OceanWorld.Hash(seed);
                for(int j=-half;j<=half;j++) for(int i=-half;i<=half;i++)
                {
                    float x=i*step,z=j*step;
                    float fleck=OceanWorld.Hash(unchecked(seed+(uint)(j*stride+i)));
                    float border=Sin(1.15f*x+phase)*Cos(.93f*z-phase);
                    float radius=Sqrt(x*x+z*z);
                    float relief;
                    Color hue;
                    if(bud)
                    {
                        float height=Clamp01(1-.25f*radius*radius);
                        relief=height*(.69f+.16f*border+.12f*fleck);
                        hue=Color.Lerp(new Color(.128f,.073f,.031f),new Color(.346f,.231f,.110f),fleck);
                        // The last clumps settle into dark leaf litter. Leave the
                        // contact lattice untouched, sink the loose apron into it.
                        if(!footing)
                        {
                            float skirt=SmoothStep(0,1,InverseLerp(1.53f,2,radius));
                            hue=Color.Lerp(hue,new Color(.134f,.084f,.036f),skirt);
                            relief-=skirt*(.010f+.045f*fleck);
                        }
                    }
                    else
                    {
                        relief=Peat(radius,border,fleck,out hue);
                    }
                    float east=centre.x+x,north=centre.z+z;
                    float y=s.Ground(east,north);
                    if(slot<0 && OceanWorld.TryGround(s.East+east,s.North+north,out float contact)) y=contact-s.Height;
                    positions.Add(new Vector3(east,y+relief,north));
                    hues.Add(hue);
                    float cover=bud?(2-radius)/.33f:(6.52f+.43f*border-radius)/1.5f;
                    parts.Add(new Vector2(bud?14:13,bud || relief>0?Clamp01(cover):0));
                }
                for(int j=0;j<2*half;j++) for(int i=0;i<2*half;i++)
                {
                    int a=first+j*stride+i;
                    Tri(a,a+stride,a+1);
                    Tri(a+1,a+stride,a+stride+1);
                }
                if(!bud || footing) continue;
                // Loose, crossing handfuls on an unfinished bud. The heel of
                // every blade lies in one of the supporting ground triangles.
                int end=faces.Count;
                float Random()=>OceanWorld.Hash(unchecked(++seed*2654435761u));
                for(int j=firstFace;j<end;j+=3)
                {
                    var a=positions[faces[j]];
                    var b=positions[faces[j+1]];
                    var c=positions[faces[j+2]];
                    var normal=Vector3.Cross(b-a,c-a);
                    for(int k=0;k<8;k++)
                    {
                        float u=Random(),v=Random();
                        if(u+v>1) { u=1-u; v=1-v; }
                        var p=a+u*(b-a)+v*(c-a);
                        float radius=new Vector2(p.x-centre.x,p.z-centre.z).magnitude;
                        if(radius>1.8f) continue;
                        float bearing=Atan2(p.x-centre.x,p.z-centre.z)+2.6f*(Random()-.5f)+.75f*Sin(p.x*5+p.z*3+phase);
                        var along=new Vector3(Sin(bearing),0,Cos(bearing));
                        float width=.010f+.017f*Random(),length=.110f+.156f*Random();
                        var side=Vector3.Cross(Vector3.up,along)*width;
                        var tip=p+along*length;
                        side.y=-Vector3.Dot(side,normal)/normal.y;
                        tip.y+=.021f+.053f*Random()-Vector3.Dot(along,normal)*length/normal.y;
                        var tint=Color.Lerp(new Color(.12f,.073f,.031f),new Color(.32f,.206f,.087f),Random());
                        int i=positions.Count;
                        p.y-=.003f;
                        positions.Add(p-side);
                        positions.Add(tip);
                        positions.Add(p+side);
                        hues.Add(tint*.75f); hues.Add(tint); hues.Add(tint*.9f);
                        parts.Add(new Vector2(15,u+1-width));
                        parts.Add(new Vector2(15+length,u+1));
                        parts.Add(new Vector2(15,u+1+width));
                        Tri(i,i+1,i+2);
                    }
                }
            }
            void Tri(int a,int b,int c)
            {
                if(parts[a].y+parts[b].y+parts[c].y<=0) return;
                faces.Add(a); faces.Add(b); faces.Add(c);
            }
            var mesh=new Mesh { name="Old hearths and bud",hideFlags=HideFlags.HideAndDontSave };
            mesh.SetVertices(positions);
            mesh.SetColors(hues);
            mesh.SetUVs(0,parts);
            mesh.SetTriangles(faces,0);
            if(faces.Count!=0) mesh.RecalculateNormals();
            return mesh;
        }
    }
}

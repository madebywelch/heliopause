using System.Collections.Generic;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Ores, materials and the hand lamp as real shapes. Their pictures in the
    // pack are drawn from them, like those of the tools.
    public sealed partial class HeldTools
    {
        const int WareWidth=320, WareHeight=240;
        readonly Material[][] wares=new Material[Stuff.Range][];
        readonly List<Material> stock=new();

        // The mesh of anything that fits in a slot, for a machine that makes it or
        // a tray that it lies in. Metres, and a tool has its grip at the origin.
        internal (Mesh mesh,Material[] finish) Real(Tool item) => !Items.Known(item)?default:
            (meshes[(int)item],Stuff.Loose(item)?wares[(int)item]:items[(int)item].GetComponent<MeshRenderer>().sharedMaterials);

        void Ware(Tool item)
        {
            int id=(int)item;
            meshes[id]=Wares.Cast(item,Tint,out wares[id]);
            meshes[id].name=Items.Of(item).Name;
            drawings[id]=Draw(meshes[id],wares[id],Stuff.IsOre(item)?Quaternion.Euler(-28,24,0):Wares.Pose(item),WareWidth,WareHeight,false);
        }

        Material Tint(uint hex,float metal,float smooth)
        {
            var m=new Material(finishes[Alloy]) { name="Goods" };
            m.SetColor("_BaseColor",new Color32((byte)(hex>>16),(byte)(hex>>8),(byte)hex,255));
            m.SetFloat("_Metallic",metal);
            m.SetFloat("_Smoothness",smooth);
            stock.Add(m);
            return m;
        }

        // The lamp turns itself down in front of a wall, or it would only blind.
        Light beam;
        float reached=8;
        void Dim(float dt)
        {
            var eye=game.eyes.transform;
            float far=Physics.Raycast(eye.position,eye.forward,out var hit,30,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)?hit.distance:30;
            reached=Mathf.Lerp(reached,far,1-Mathf.Exp(-9*dt));
            beam.intensity=Mathf.Clamp(3.2f*reached*reached,5,260);
        }

        // Wide enough to walk by, bright enough for a cave. Only the holder's own lamp throws shadows.
        static Light Beam(Transform lamp,bool own)
        {
            var light=Child(lamp,"Beam").gameObject.AddComponent<Light>();
            light.transform.localPosition=new Vector3(0,.118f,.12f);
            light.type=LightType.Spot;
            light.range=60;
            light.spotAngle=74;
            light.innerSpotAngle=12;
            light.intensity=60;
            light.color=new Color(1,.94f,.84f);
            light.shadows=own?LightShadows.Soft:LightShadows.None;
            return light;
        }

        sealed partial class Casting
        {
            // A square lantern on the common grip, with a cage before the glass.
            void Lantern()
            {
                void Tube(int mat,float z,float d,float length,float bevel) => Body(mat,new(0,118,z),d,d,length,d*.5f,bevel);
                Body(Alloy,new(0,72,4),46,44,30,9,4,Vertical);
                Body(Pale,new(0,118,10),96,86,92,20,9);
                // The rear cover seats on a rubber gasket. A narrow light pipe
                // carries a trace of the working lens through the top of the cover.
                Body(Rubber,new(0,118,-36),90,80,7,17,2);
                Body(Pale,new(0,118,-42),84,74,10,15,4);
                Body(Alloy,new(0,142,-47),29,8,4,4,1.5f);
                Body(Shine,new(0,142,19),15,1.8f,137,.9f,.5f);
                for(int s=-1;s<=1;s+=2)
                for(int h=-1;h<=1;h+=2)
                {
                    var seat=new Vector3(s*30,118+h*25,-47);
                    Body(Steel,seat,6,6,2.5f,3,.7f);
                    Body(Rubber,seat-Vector3.forward,3.5f,1,1,.48f,.3f,Quaternion.Euler(0,0,30*s*h));
                }
                // The rear heat sink continues the fins around the barrel.
                Body(Alloy,new(0,112,-36),50,39,26,6,1.5f);
                for(int i=-2;i<=2;i++) Body(Steel,new(i*9,112,-51),3,35,8,1.5f,1.2f);
                for(int i=0;i<5;i++) Body(Alloy,new(0,118,-14+i*11),100,90,3,20,1.2f);
                Tube(Alloy,62,98,22,4);
                Tube(AmberSeal,72,100,5,1.6f);
                Tube(Rubber,80,102,14,4);
                Tube(Steel,87,86,3,1);
                Tube(Shine,88,80,3,1);
                for(int s=-1;s<=1;s+=2)
                {
                    Body(Steel,new(s*17,118,94),5,92,5,2.4f,1.4f);
                    Body(Steel,new(0,118+s*17,94),92,5,5,2.4f,1.4f);
                    Body(Rubber,new(s*49,118,8),6,46,60,5,2.6f);
                }
                Body(Rubber,new(0,168,8),20,12,58,5,3);
            }
        }
    }

    static class Wares
    {
        internal delegate Material Finish(uint hex,float metal,float smooth);
        static readonly Quaternion Upright=Quaternion.Euler(-90,0,0);

        internal static Quaternion Pose(Tool item) => item switch
        {
            Tool.Wire=>Quaternion.Euler(-24,30,-18), Tool.Glass=>Quaternion.Euler(-12,38,0), Tool.Circuits=>Quaternion.Euler(-48,28,0),
            Tool.Cells=>Quaternion.Euler(-24,20,0), _=>Quaternion.Euler(-30,34,0)
        };

        internal static Mesh Cast(Tool item,Finish finish,out Material[] used) =>
            Stuff.IsOre(item)?Rock(Stuff.Ore(item),finish,out used):Bar(item,finish,out used);

        static Mesh Bar(Tool item,Finish finish,out Material[] used)
        {
            var c=new FreightCasting();
            Material[] palette;
            switch(item)
            {
                case Tool.Cuttings:
                    for(int i=0;i<28;i++)
                        c.Body(i%2,new(9*(i%7-3),8*(i/7),0),7,5,132+i%5*9,2,1,Quaternion.Euler(i%9-4,i%13-6,i*37));
                    return c.Finish("Dry sedge",new[]{finish(0xb49b54,0,.1f),finish(0x817436,0,.1f)},out used);
                case Tool.Compost:
                    for(int i=0;i<48;i++)
                    {
                        float r=10*Mathf.Sqrt(i);
                        c.Body(i%2,new(r*Mathf.Sin(i*2.4f),37-r*.45f,r*Mathf.Cos(i*2.4f)),27,23,29,10,5,Quaternion.Euler(i*41,i*73,i*13));
                    }
                    return c.Finish("Cured compost",new[]{finish(0x302016,0,.13f),finish(0x483326,0,.1f)},out used);
                case Tool.Dung:
                    return GrazerDung(finish,out used);
                case Tool.Steel:
                    // Three cast bars with a groove to break them at.
                    palette=new[]{finish(0x8b9298,.82f,.55f),finish(0x565d63,.7f,.4f)};
                    void Ingot(float x,float y,float turn)
                    {
                        var q=Quaternion.Euler(0,turn,0);
                        c.Body(0,new(x,y,0),46,30,150,7,6,q);
                        c.Body(1,new Vector3(x,y+14,0),30,4,118,2,1.6f,q);
                    }
                    Ingot(-27,15,0); Ingot(27,15,0); Ingot(0,46,4);
                    break;
                case Tool.HullPlate:
                    palette=new[]{finish(0x58626c,.8f,.42f),finish(0xb2bcc2,.75f,.54f),finish(0xe39228,.2f,.36f)};
                    c.Body(0,new(0,78,0),236,156,8,18,2);
                    for(int side=-1;side<=1;side+=2)
                    {
                        c.Body(1,new(0,78,side*5),194,116,6,12,2);
                        for(int y=48;y<=108;y+=30) c.Body(0,new(0,y,side*9),152,12,6,6,2);
                        for(int x=-104;x<=104;x+=208)
                            for(int y=14;y<=142;y+=128) c.Body(1,new(x,y,side*5),12,12,4,6,1);
                        c.Body(2,new(0,146,side*4),78,9,2,2,.5f);
                    }
                    break;
                case Tool.Strap:
                    // Orange webbing on a roll, its end in the ratchet.
                    palette=new[]{finish(0xd8661f,0,.2f),finish(0xa94a12,0,.15f),finish(0xbac3c5,.8f,.6f),finish(0x23282b,.05f,.35f)};
                    for(int i=0;i<6;i++) c.Body(i%2,new(-48,60,0),120-i*16,120-i*16,48+i*1.2f,60-i*8,1.2f);
                    c.Body(3,new(-48,60,0),22,22,56,11,1);
                    c.Body(0,new(10,2,0),116,4,48,1.8f,.6f);
                    for(int s=-1;s<=1;s+=2) c.Body(2,new(82,20,s*29),104,36,4,12,1.2f);
                    c.Body(2,new(66,20,0),22,22,66,11,2);
                    c.Body(2,new(100,14,0),12,12,62,6,1.4f);
                    c.Body(3,new(128,32,0),38,18,68,8,3);
                    break;
                case Tool.Aluminium:
                    // Bright rolled plates, not quite in line.
                    palette=new[]{finish(0xdfe5e8,.62f,.62f),finish(0xaab2b7,.6f,.5f)};
                    for(int i=0;i<5;i++) c.Body(i%2,new(i%2*7-3,6+i*13,i*3-6),158,112,9,9,2.4f,Upright*Quaternion.Euler(0,0,i*3-6));
                    break;
                case Tool.Glass:
                    palette=new[]{finish(0x9fd3d2,.35f,.95f),finish(0x4f9c9f,.3f,.9f)};
                    for(int i=0;i<3;i++)
                    {
                        c.Body(0,new(i*14,60+i*2,i*34-34),124,104,7,6,2.4f);
                        c.Body(1,new(i*14,60+i*2,i*34-34),128,108,3,8,1);
                    }
                    break;
                case Tool.Wire:
                    // Copper on a black reel.
                    palette=new[]{finish(0xd9803f,.85f,.6f),finish(0x2f3336,.1f,.3f),finish(0xf0a463,.85f,.7f)};
                    c.Body(1,new(0,4,0),134,134,8,67,3,Upright);
                    c.Body(1,new(0,92,0),134,134,8,67,3,Upright);
                    c.Body(1,new(0,99,0),52,52,8,26,3,Upright);
                    for(int i=0;i<9;i++) c.Body(i%2*2,new(0,13+i*8.9f,0),112,112,9,56,4,Upright);
                    break;
                case Tool.Carbon:
                    // Pressed bricks with a grey sheen and a pale band.
                    palette=new[]{finish(0x4c5157,.35f,.5f),finish(0x23272b,.1f,.3f),finish(0xb9b2a0,.05f,.3f)};
                    for(int i=0;i<3;i++)
                    {
                        var at=new Vector3(i==2?0:i*62-31,i==2?64:21,0);
                        c.Body(0,at,54,40,128,6,3);
                        for(int k=0;k<4;k++) c.Body(1,at+new Vector3(0,20.5f,k*26-39),36,2,9,1,.6f);
                        c.Body(2,at,55.5f,41.5f,10,6,1);
                    }
                    break;
                case Tool.Cells:
                    palette=new[]{finish(0x2f8f86,.25f,.55f),finish(0xc2c8ca,.8f,.65f),finish(0xe08a2c,.15f,.45f)};
                    for(int i=0;i<4;i++)
                    {
                        float x=i%2*50-25, z=i/2*50-25;
                        c.Body(0,new(x,52,z),44,44,96,22,4,Upright);
                        c.Body(2,new(x,88,z),45.4f,45.4f,10,22.7f,1.4f,Upright);
                        c.Body(1,new(x,102,z),36,36,6,18,2,Upright);
                        c.Body(1,new(x,107,z),15,15,8,7.5f,2,Upright);
                    }
                    break;
                case Tool.Circuits:
                    palette=new[]{finish(0x2c7a4a,.1f,.5f),finish(0x1d2124,.15f,.45f),finish(0xe7b84a,.8f,.65f),finish(0xb9c0c4,.75f,.6f)};
                    c.Body(0,new(0,3,0),168,118,6,5,1.4f,Upright);
                    c.Body(1,new(-22,11,8),54,54,11,3,1.6f,Upright);
                    c.Body(3,new(-22,17,8),34,34,3,2,1,Upright);
                    c.Body(1,new(46,10,22),42,24,9,2,1.4f,Upright);
                    c.Body(1,new(46,10,-10),42,24,9,2,1.4f,Upright);
                    for(int i=0;i<3;i++) c.Body(3,new(-70,13,-34+i*30),16,16,16,8,2,Upright);
                    for(int i=0;i<11;i++) c.Body(2,new(-62+i*12.4f,7,-51),7,16,3,1,.8f,Upright);
                    for(int i=0;i<5;i++) c.Body(2,new(26+i*10,6.6f,44),4,20,2,1,.6f,Upright);
                    break;
                default:
                    // Round bars with the blue bloom of heat.
                    palette=new[]{finish(0x7f8fae,.9f,.72f),finish(0xb0a4c4,.9f,.8f),finish(0xd9a24a,.85f,.7f)};
                    for(int i=0;i<3;i++)
                    {
                        var at=new Vector3(i==2?0:i*46-23,i==2?62:22,0);
                        c.Body(0,at,42,42,168,21,4);
                        c.Body(1,at,42.8f,42.8f,34,21.4f,2);
                        c.Body(2,at+Vector3.forward*52,42.8f,42.8f,8,21.4f,1.4f);
                    }
                    break;
            }
            return c.Finish(item.ToString(),palette,out used);
        }

        // Rock, mineral, and how metallic and smooth the mineral is.
        internal static (uint rock,uint mineral,float metal,float smooth) Look(Matter ore) => ore switch
        {
            Matter.Quartz=>(0xdad5c8,0xf6f4ee,.05f,.85f), Matter.Copper=>(0x6d5e4c,0x35a27c,.1f,.6f), Matter.Iron=>(0x8a3b2a,0x4b4648,.5f,.6f),
            Matter.Gold=>(0xd8d0c0,0xf2bd3f,.9f,.75f), Matter.Aluminium=>(0xb65d34,0xe3b98e,0,.2f), Matter.Titanium=>(0x3b3b41,0x8d5b48,.4f,.6f),
            Matter.Graphite=>(0x4a4c50,0x9298a0,.6f,.7f), Matter.Nickel=>(0x8d5c36,0x7fae4a,.05f,.45f), Matter.Tin=>(0xb8b0a0,0x3c2a20,.3f,.8f),
            Matter.Lithium=>(0xe2dbd6,0xc49fc6,.05f,.75f), Matter.Silver=>(0x8f7f80,0xe6eaec,.92f,.8f), Matter.Chromite=>(0xb4b0a6,0x25282b,.55f,.7f),
            Matter.Meteorite=>(0x57534f,0xb4b7b9,.9f,.7f), _=>(0x77706a,0xb0a89c,.1f,.5f)
        };

        static Mesh GrazerDung(Finish finish,out Material[] used)
        {
            used=new[]{finish(0x49301b,0,.1f),finish(0xbb9153,0,.06f)};
            const int steps=40;
            var random=new System.Random(317);
            float Noise() => (float)random.NextDouble()*2-1;
            var points=new List<Vector3>{new(0,.066f,0)};
            var soil=new List<int>();
            var straw=new List<int>();
            // Carry the same folds down the sides, with smaller clods across the top.
            for(int ring=1;ring<=8;ring++)
            {
                int start=points.Count;
                for(int i=0;i<steps;i++)
                {
                    float a=i*(2*Mathf.PI/steps);
                    float fold=.13f*Mathf.Sin(3*a)+.09f*Mathf.Cos(7*a)+.055f*Mathf.Sin(11*a);
                    float r=Mathf.Min(ring,7)*.015f*(1+fold+.055f*Noise());
                    float y=ring==8?-.005f:.068f-.00105f*ring*ring+.008f*Noise();
                    points.Add(new Vector3(r*Mathf.Cos(a),y,r*Mathf.Sin(a)));
                    int b=start+i,c=start+(i+1)%steps;
                    soil.Add(ring==1?0:b-steps); soil.Add(c); soil.Add(b);
                    if(ring==1) continue;
                    soil.Add(b-steps); soil.Add(c-steps); soil.Add(c);
                }
            }
            int baseCentre=points.Count;
            points.Add(new Vector3(0,-.005f,0));
            for(int i=0;i<steps;i++)
            {
                soil.Add(baseCentre);
                soil.Add(baseCentre-steps+i);
                soil.Add(baseCentre-steps+(i+1)%steps);
            }
            // Short split blades follow actual surface edges, both ends embedded.
            for(int i=0;i<36;i++)
            {
                int a=1+random.Next(5)*steps+i*17%steps;
                int b=a+steps;
                if(i%3==0 && a%steps!=0) b++;
                if(i%3==1 && a>2*steps && a%steps!=0) b=a+1;
                var mid=(points[a]+points[b])*.5f+Vector3.up*.0025f;
                var width=Vector3.Cross(points[b]-points[a],Vector3.up).normalized*(.0018f+.0007f*Noise());
                int tip=points.Count;
                points.Add(points[a]); points.Add(mid+width); points.Add(points[b]); points.Add(mid-width);
                straw.Add(tip); straw.Add(tip+1); straw.Add(tip+2);
                straw.Add(tip); straw.Add(tip+2); straw.Add(tip+3);
            }
            var mesh=new Mesh{name="Grazer dung",subMeshCount=2};
            mesh.SetVertices(points);
            mesh.SetTriangles(soil,0);
            mesh.SetTriangles(straw,1);
            mesh.RecalculateNormals();
            return mesh;
        }

        // One lump as it is picked off the face, crusted with what it is worth.
        static Mesh Rock(Matter ore,Finish finish,out Material[] used)
        {
            var (rock,mineral,metal,smooth)=Look(ore);
            used=new[]{finish(rock,.04f,.25f),finish(mineral,metal,smooth)};
            var points=new List<Vector3>();
            var normals=new List<Vector3>();
            var faces=new[]{new List<int>(),new List<int>()};
            int seed=(int)ore*17;
            float Draw(int k) => Rubble.Chance(0,seed,k);
            void Lump(int of,Vector3 at,Vector3 half,int id) =>
                Rubble.Lump(points,normals,faces[of],at,Quaternion.Euler(360*Draw(id),360*Draw(id+1),360*Draw(id+2)),half,0,seed+id);
            Lump(0,new(0,.06f,0),new(.105f,.072f,.082f),1);
            Lump(0,new(.085f,.034f,-.045f),new(.052f,.040f,.046f),5);
            for(int i=0;i<13;i++)
            {
                // Seen from the front and above, where the light is.
                float turn=(i*.618f%1-.5f)*230*Mathf.Deg2Rad, rise=.15f+.85f*Draw(40+i);
                var way=new Vector3(Mathf.Sin(turn)*(1-.5f*rise),rise,-Mathf.Cos(turn)*(1-.5f*rise)).normalized;
                float size=Mathf.Lerp(.016f,.036f,Draw(60+i)*Draw(61+i)+.3f);
                Lump(1,new Vector3(0,.056f,0)+Vector3.Scale(way,new Vector3(.095f,.062f,.074f)),new Vector3(size*1.2f,size*.8f,size),80+i*4);
            }
            var mesh=new Mesh();
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.subMeshCount=2;
            for(int i=0;i<2;i++) mesh.SetTriangles(faces[i],i);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}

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
        internal (Mesh mesh,Material[] finish) Real(ItemStack stack) => stack.Item==Tool.Grip?RealClaw(stack.Fit):Real(stack.Item);

        internal (Mesh mesh,Material[] finish) Real(Tool item) => !Items.Known(item)?default:item==Tool.Grip?RealClaw():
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
        internal void SetLamp(Light light,bool on)
        {
            if(light.enabled==on) return;
            light.enabled=on;
            // Switch both finishes on this lamp alone.
            var housing=light.transform.parent.GetComponent<MeshRenderer>();
            var materials=housing.sharedMaterials;
            MaterialPropertyBlock dark=null;
            if(!on)
            {
                dark=new MaterialPropertyBlock();
                dark.SetColor("_EmissionColor",Color.black);
                dark.SetColor("_Glow",Color.black);
                dark.SetColor("_BaseColor",new Color(.07f,.09f,.1f));
            }
            housing.SetPropertyBlock(dark,System.Array.IndexOf(materials,finishes[Shine]));
            housing.SetPropertyBlock(dark,System.Array.IndexOf(materials,finishes[LampIndicator]));
        }

        float reached=8;
        void Dim(float dt)
        {
            var eye=game.eyes.transform;
            float far=Physics.Raycast(eye.position,eye.forward,out var hit,30,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)?hit.distance:30;
            // Leave room for the beam to strike the bank head on. The hand
            // mount is rebuilt each frame and may already have tucked farther in.
            const float bankReach=1f;
            float limit=Mathf.Clamp(far/bankReach,.13f,1);
            if(Current==Tool.Lamp && limit<clearance && game.Cutter.NightCut(hit))
            {
                float tuck=limit/clearance;
                mount.localPosition*=tuck;
                mount.localScale*=tuck;
                clearance=limit;
            }
            // Converge on the dot even when the lamp is tucked in.
            beam.transform.LookAt(eye.position+eye.forward*far,eye.up);
            reached=Mathf.Lerp(reached,far,1-Mathf.Exp(-9*dt));
            beam.intensity=Mathf.Clamp(3.2f*reached*reached,5,260);
            // At arm's length the lens is much nearer the wall than the eye.
            // Fade back to the walking beam by three metres.
            if(Current==Tool.Lamp && reached<3)
            {
                float forward=Vector3.Dot(beam.transform.position-eye.position,eye.forward);
                float gap=Mathf.Max(.2f,reached-forward);
                beam.intensity=Mathf.Lerp(3.2f*gap*gap,beam.intensity,Mathf.SmoothStep(0,1,(reached-1.25f)/1.75f));
            }
        }

        // Share one linear mask across the local lamp and crew lamps.
        readonly Texture2D lampCookie=LampCookie();
        static Texture2D LampCookie()
        {
            const int size=128;
            var mask=new Texture2D(size,size,TextureFormat.RGBA32,false,true)
                { name="Hand lamp", wrapMode=TextureWrapMode.Clamp };
            for(int y=0;y<size;y++)
            for(int x=0;x<size;x++)
            {
                float u=(x+.5f)*2/size-1;
                float v=((y+.5f)*2/size-1)*2.5f;
                float radius=Mathf.Sqrt(u*u+v*v);
                float value=Mathf.SmoothStep(1,0,Mathf.InverseLerp(.22f,1,radius));
                mask.SetPixel(x,y,new Color(value,value,value,1));
            }
            mask.Apply(false,true);
            return mask;
        }

        // Wide enough to walk by, bright enough for a cave. Only the holder's own lamp throws shadows.
        Light Beam(Transform lamp,bool own)
        {
            var light=Child(lamp,"Beam").gameObject.AddComponent<Light>();
            light.transform.localPosition=new Vector3(0,.118f,.12f);
            light.type=LightType.Spot;
            light.range=60;
            light.spotAngle=100;
            light.innerSpotAngle=60;
            light.cookie=lampCookie;
            light.intensity=60;
            light.color=new Color(.93f,.97f,1);
            light.shadows=own?LightShadows.Soft:LightShadows.None;
            return light;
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
                case Tool.Hay:
                case Tool.Cuttings:
                    for(int i=0;i<28;i++)
                        c.Body(i%2,new(9*(i%7-3),8*(i/7),0),7,5,132+i%5*9,2,1,Quaternion.Euler(i%9-4,i%13-6,i*37));
                    if(item==Tool.Hay) return c.Finish("Rich hay",new[]{finish(0x9aab52,0,.1f),finish(0xd38b72,0,.1f)},out used);
                    return c.Finish("Dry sedge",new[]{finish(0xb49b54,0,.1f),finish(0x817436,0,.1f)},out used);
                case Tool.Compost:
                    for(int i=0;i<48;i++)
                    {
                        float r=10*Mathf.Sqrt(i);
                        c.Body(i%2,new(r*Mathf.Sin(i*2.4f),37-r*.45f,r*Mathf.Cos(i*2.4f)),27,23,29,10,5,Quaternion.Euler(i*41,i*73,i*13));
                    }
                    return c.Finish("Cured compost",new[]{finish(0x302016,0,.13f),finish(0x483326,0,.1f)},out used);
                case Tool.LeafturnerShell:
                    // Paired rows of overlapping plates with an open seam.
                    for(int side=-1;side<=1;side+=2)
                    for(int i=0;i<8;i++)
                    {
                        float r=3+Mathf.Sin(i*Mathf.PI/7);
                        c.Body(i%2,new(side*r*.62f,0,2*i-7),r,1,2.5f,.45f,.2f,Quaternion.Euler(0,0,-side*36));
                    }
                    return c.Finish("Leafturner shells",new[]{finish(0xbd8440,0,.4f),finish(0xf1c57b,0,.5f)},out used);
                case Tool.Cellarbread:
                    used=new[]{finish(0xf2cb94,0,.15f)};
                    return ColonyField.Dough(0);
                case Tool.PaneSkin:
                    used=new[]{finish(0xedaf54,.08f,.44f)};
                    return KeeperTray.Skin();
                case Tool.Dung:
                    return DungForm.Ware(finish,out used);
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
                case Tool.Thread:
                case Tool.CoatedThread:
                    bool coated=item==Tool.CoatedThread;
                    palette=new[]{finish(coated?0xb76524u:0xc2a362u,0,.25f),finish(0x513626,0,.2f),finish(coated?0xe29643u:0xdec68bu,0,.35f)};
                    for(int i=0;i<2;i++) c.Body(1,new(0,2+i*44,0),34,34,4,17,1,Upright);
                    for(int i=0;i<20;i++) c.Body(i%2*2,new(0,5+i*2,0),28,28,2.2f,14,1,Upright);
                    c.Body(1,new(0,49,0),13,13,3,6.5f,1,Upright);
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

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // All three instruments seat in the same 34 x 43 mm gloved grip.
    public sealed class HeldTools : System.IDisposable
    {
        readonly Expedition game;
        readonly Transform mount;
        readonly ToolGrip hand;
        readonly Transform[] items=new Transform[4];
        readonly Mesh[] meshes=new Mesh[4];
        readonly Material[] finishes=new Material[8];
        readonly Material ink;
        readonly Texture2D[] portraits=new Texture2D[4];
        readonly Panel display,gauge;
        readonly RaycastHit[] hits=new RaycastHit[12];
        readonly CharacterController player;
        float lift,clearance=1;
        static readonly Vector3 ScreenCenter=new(0,.124f,-.034f);
        static readonly Color White=new(.87f,.96f,1),Cyan=new(.22f,.93f,.83f),
            Grid=new(.08f,.275f,.305f),Amber=new(1,.58f,.17f);
        public Tool Current {get;private set;}
        public bool Visible => Current!=Tool.None;
        public Transform Screen => display.Mount;
        public string Reading {get;private set;}

        static Transform Child(Transform parent,string name)
        {
            var t=new GameObject(name).transform;
            t.SetParent(parent,false);
            return t;
        }

        public HeldTools(Expedition owner)
        {
            game=owner;
            player=game.GetComponent<CharacterController>();
            mount=Child(game.eyes.transform,"Hand instruments");
            mount.gameObject.SetActive(false);
            hand=ToolGrip.Create(game,mount);
            var lit=Shader.Find("Universal Render Pipeline/Lit");
            void Finish(int i,string label,uint hex,float metal,float smooth)
            {
                var m=finishes[i]=new Material(lit){name=label};
                m.SetColor("_BaseColor",new Color32((byte)(hex>>16),(byte)(hex>>8),(byte)hex,255));
                m.SetFloat("_Metallic",metal);
                m.SetFloat("_Smoothness",smooth);
            }
            Finish(Rubber,"Overmould",0x23292d,.04f,.27f);
            Finish(Alloy,"Anodised frame",0x53646c,.55f,.44f);
            Finish(Pale,"Ceramic shell",0xcecbba,.08f,.38f);
            Finish(AmberSeal,"Safety orange",0xdf652d,.09f,.38f);
            Finish(Steel,"Ferrule",0xbac2c3,.78f,.64f);
            Finish(Glass,"Display backing",0x062127,.08f,.22f);
            Finish(Blue,"Oxygen blue",0x2985a3,.22f,.48f);
            Finish(Lens,"Coated optic",0x164967,.44f,.94f);
            var builder=new Casting();
            for(int i=1;i<items.Length;i++)
            {
                var tool=(Tool)i;
                var root=items[i]=Child(mount,tool.ToString());
                builder.Build(tool,root,finishes,out meshes[i]);
                root.gameObject.SetActive(false);
            }
            ink=new Material(game.avionics.Graphics);
            Panel Face(Tool tool,Vector3 center,string name)
            {
                var t=Child(items[(int)tool],name);
                t.localPosition=center;
                return new Panel(t,game.avionics.Typeface,ink);
            }
            display=Face(Tool.Detector,ScreenCenter,"Field receiver");
            gauge=Face(Tool.Cartridge,new(0,.138f,-.0455f),"Remaining oxygen");
        }

        public void Dispose()
        {
            hand.Dispose();
            display.Dispose();
            gauge.Dispose();
            Object.Destroy(ink);
            foreach(var m in finishes) Object.Destroy(m);
            foreach(var image in portraits) if(image) Object.Destroy(image);
            foreach(var mesh in meshes) if(mesh) Object.Destroy(mesh);
            if(mount) Object.Destroy(mount.gameObject);
        }

        // A small orthographic projection of the actual housing. Bake once
        // per tool without a second camera, scene lighting or render layers.
        public Texture2D Portrait(Tool tool)
        {
            int id=(int)tool;
            if(tool==Tool.None || portraits[id]) return portraits[id];
            const int width=384,height=208;
            var pixels=new Color32[width*height];
            var depth=new float[pixels.Length];
            System.Array.Fill(depth,float.PositiveInfinity);
            var rotation=tool switch {
                Tool.Monocular=>Quaternion.Euler(-18,64,12),
                Tool.Cartridge=>Quaternion.Euler(-12,-24,-67),
                _=>Quaternion.Euler(-14,26,-23)
            };
            var mesh=meshes[id];
            var v=mesh.vertices;
            var n=mesh.normals;
            var light=new Vector3(-.32f,.72f,-.62f).normalized;
            var shine=(light-Vector3.forward).normalized;
            var bounds=new Bounds(rotation*v[0],Vector3.zero);
            for(int i=0;i<v.Length;i++) bounds.Encapsulate(v[i]=rotation*v[i]);
            float size=Min((width-6)/bounds.size.x,(height-6)/bounds.size.y);
            for(int i=0;i<v.Length;i++)
            {
                v[i]=(v[i]-bounds.center)*size+new Vector3(width/2,height/2,0);
                n[i]=rotation*n[i];
            }
            var materials=items[id].GetComponent<MeshRenderer>().sharedMaterials;
            for(int slot=0;slot<materials.Length;slot++)
            {
                var color=materials[slot].GetColor("_BaseColor");
                int[] indices=mesh.GetTriangles(slot);
                for(int k=0;k<indices.Length;k+=3)
                {
                    int i=indices[k],j=indices[k+1],l=indices[k+2];
                    var a=v[i]; var b=v[j]; var c=v[l];
                    var u=b-a; var t=c-a;
                    float area=u.x*t.y-u.y*t.x;
                    if(area>=-.0001f) continue;
                    int x0=CeilToInt(Min(a.x,Min(b.x,c.x))),x1=FloorToInt(Max(a.x,Max(b.x,c.x)));
                    int y0=CeilToInt(Min(a.y,Min(b.y,c.y))),y1=FloorToInt(Max(a.y,Max(b.y,c.y)));
                    for(int y=y0;y<=y1;y++)
                    for(int x=x0;x<=x1;x++)
                    {
                        float p=((x-a.x)*t.y-(y-a.y)*t.x)/area;
                        float q=((y-a.y)*u.x-(x-a.x)*u.y)/area;
                        if(p<0 || q<0 || p+q>1) continue;
                        int pixel=y*width+x;
                        float d=a.z+p*u.z+q*t.z;
                        if(d>=depth[pixel]) continue;
                        depth[pixel]=d;
                        var normal=n[i]*(1-p-q)+n[j]*p+n[l]*q;
                        float sheen=.41f*Pow(Clamp01(Vector3.Dot(normal,shine)),22);
                        var lit=color*(.6f+.64f*Clamp01(Vector3.Dot(normal,light)))+Color.white*sheen;
                        lit.a=1;
                        pixels[pixel]=lit;
                    }
                }
            }
            var image=new Texture2D(width,height,TextureFormat.RGBA32,true)
                {name=mesh.name,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            image.SetPixels32(pixels);
            image.Apply(true,true);
            return portraits[id]=image;
        }

        public void Tick(float dt)
        {
            var kit=game.Pack;
            var desired=Inventory.OnFoot(game) && !game.AtTitle && !kit.Open && !kit.Scoped
                ?kit.Held:Tool.None;
            if(desired!=Current)
            {
                if(Visible) items[(int)Current].gameObject.SetActive(false);
                Current=desired;
                Reading=null;
                lift=0;
                if(!Visible) hand.Pose(0,0,1);
                mount.gameObject.SetActive(Visible);
                if(Visible) items[(int)Current].gameObject.SetActive(true);
            }
            if(!Visible) return;
            lift=MoveTowards(lift,1,dt/.19f);
            float raised=SmoothStep(0,1,lift);
            var cam=game.eyes;
            var eye=cam.transform;
            float half=Tan(cam.fieldOfView*Deg2Rad*.5f);
            float view=InverseLerp(.249f,.625f,half);
            float scale=Min(half/.453f,half*cam.aspect/.73f)*Lerp(1,.845f,view);
            bool detector=Current==Tool.Detector;
            float time=Time.time;
            float side=Min(Lerp(.277f,.246f,view),.52f/cam.aspect);
            float depth=.385f;
            var center=new Vector3(2*depth*half*cam.aspect*side,
                depth*half*(-.316f+.009f*Sin(time*1.82f)-.86f*(1-raised)),depth);
            var turn=Quaternion.LookRotation(center,Vector3.up)*
                Quaternion.Euler(-5,detector?-4:-23,1.4f*Sin(time*1.11f)-16*(1-raised));
            var pivot=detector?ScreenCenter:new Vector3(0,.125f,0);

            // Slide back along the same viewing ray near a wall. Screen and
            // hand move together. No overlay pass or forced depth override.
            float target=1;
            var axis=eye.TransformDirection(center);
            float span=axis.magnitude;
            float reach=(detector?.108f:.151f)*scale;
            int n=Physics.SphereCastNonAlloc(eye.position,reach,axis/span,hits,span+reach,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++)
                if(hits[i].collider!=player)
                    target=Min(target,Max(.28f,(hits[i].distance-.015f)/(span+.04f*scale)));
            clearance=Min(target,clearance+dt*3);
            mount.localScale=Vector3.one*(scale*clearance);
            mount.localRotation=turn;
            mount.localPosition=(center-turn*pivot*scale)*clearance;
            hand.Pose((int)Current,raised,scale);
            if(Current==Tool.Monocular) return;
            var type=game.avionics.Typeface;
            type.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789° /.%-",64);
            ink.mainTexture=type.material.mainTexture;
            if(detector) Draw(kit.Scanner);
            else
            {
                gauge.Text(0,9,"OXYGEN",6,White,true);
                gauge.Text(0,-1,$"{kit.Reserve:0} s",8,Cyan,true);
                gauge.Bar(-14,-9,28,2,Grid);
                gauge.Bar(-14,-9,(float)kit.Reserve*28/180,2,Cyan);
                gauge.Present();
            }
        }

        void Draw(HandheldScanner scan)
        {
            var p=display;
            var center=new Vector2(-50,-4);
            const float radius=30;
            static Vector2 Axis(float angle) => new(Sin(angle*Deg2Rad),Cos(angle*Deg2Rad));
            p.Bar(-83,31,166,.49f,Grid);
            p.Text(-82,35,scan.Aiming?"FIELD ID":"LIFE SCAN",8,Cyan);
            p.Text(-12,35,scan.Count==1?"1 FIX":$"{scan.Count} FIXES",7.8f,White,false,51);
            p.Text(57,35,"64 m",7.8f,White,false,26);
            p.Circle(center,radius,.7f,Grid);
            p.Circle(center,radius*.5f,.48f,Grid);
            for(int i=0;i<24;i++)
            {
                var dir=Axis(i*15);
                p.Line(center+dir*radius,center+dir*(i%6==0?26:28.5f),.55f,i%6==0?Cyan:Grid);
            }
            p.Line(center,center+Axis(scan.Bearing)*radius,.62f,Cyan);
            p.Circle(center,.58f,1.16f,White);
            for(int i=0;i<scan.Count;i++)
            {
                // Draw the focused fix last when the herd is tightly grouped.
                int slot=(scan.Focus+i+1)%scan.Count;
                var track=scan[slot];
                var pos=center+Axis(track.Bearing)*(radius*track.Range/HandheldScanner.Range);
                bool focus=!scan.Aiming && slot==scan.Focus;
                p.Circle(pos,.84f,1.68f,focus?Amber:Cyan);
                if(focus) p.Circle(pos,3.1f,.68f,Amber);
            }
            var fix=scan.Focus>=0?scan[scan.Focus]:default;
            Reading=scan.Aiming?scan.Name:fix.Name;
            string detail=scan.Aiming?scan.Detail:fix.Activity;
            if(Reading!=null)
            {
                p.Text(-12,10,Reading,12.5f,White,false,95);
                p.Text(-12,-5,detail,9.8f,Cyan,false,95);
                float distance=scan.Aiming?scan.Distance:fix.Range;
                p.Text(-12,-26,$"{distance:0.0} m",12,Amber,false,48);
                if(!scan.Aiming)
                {
                    float angle=Mathf.DeltaAngle(0,fix.Bearing);
                    p.Text(41,-26,$"{angle:R 000;L 000;000}°",10,White,false,42);
                }
            }
            else
            {
                p.Text(-12,4,scan.Aiming?"AIM AT SPECIMEN":"SEARCHING",10,White,false,95);
                p.Text(-12,-14,scan.Aiming?"No match":"No contacts",9,Cyan);
            }
            p.Present();
        }

        const int Rubber=0,Alloy=1,Pale=2,AmberSeal=3,Steel=4,Glass=5,Blue=6,Lens=7;

        // Sweep a filleted perimeter through both rolled shoulders of each
        // machined part. Units are millimetres until submitted to the mesh.
        sealed class Casting
        {
            readonly List<Vector3> vertices=new(),normals=new();
            readonly List<int>[] faces=new List<int>[8];
            static readonly Quaternion Vertical=Quaternion.Euler(-90,0,0);

            public void Build(Tool tool,Transform root,Material[] finishes,out Mesh mesh)
            {
                vertices.Clear();
                normals.Clear();
                for(int i=0;i<faces.Length;i++) (faces[i]??=new List<int>()).Clear();
                Body(Rubber,new(0,0,0),34,43,112,14,4,Vertical);
                Body(Alloy,new(0,-56,0),37,47,7,13,2,Vertical);
                Body(Alloy,new(0,55,0),40,50,12,15,3,Vertical);
                Body(AmberSeal,new(0,60,0),39,49,3,14,1,Vertical);
                switch(tool)
                {
                    case Tool.Detector: Receiver(); break;
                    case Tool.Monocular: Scope(); break;
                    case Tool.Cartridge: Flask(); break;
                }
                mesh=new Mesh {name=root.name+" housing"};
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                var palette=new List<Material>();
                for(int i=0;i<faces.Length;i++) if(faces[i].Count>0) palette.Add(finishes[i]);
                mesh.subMeshCount=palette.Count;
                int slot=0;
                foreach(var f in faces) if(f.Count>0) mesh.SetTriangles(f,slot++);
                root.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=root.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterials=palette.ToArray();
                renderer.shadowCastingMode=ShadowCastingMode.Off;
            }

            void Body(int mat,Vector3 origin,float width,float height,float length,float r,float bevel,Quaternion q=default)
            {
                if(q.Equals(default(Quaternion))) q=Quaternion.identity;
                float x=width*.5f-r,y=height*.5f-r,z=length*.5f;
                var index=faces[mat];
                bool round=x==0 && y==0;
                int steps=round?16:r>8?9:4;
                int stride=4*(steps+(round?0:1));
                int first=vertices.Count;
                void Triangle(int a,int b,int c) {index.Add(a);index.Add(b);index.Add(c);}
                for(int ring=0;ring<8;ring++)
                {
                    int start=vertices.Count;
                    float angle=(ring<4?ring-3:ring-4)*PI/6;
                    float extent=r-bevel*(1-Cos(angle));
                    float depth=(ring<4?-1:1)*(z-bevel)+bevel*Sin(angle);
                    for(int i=0;i<stride;i++)
                    {
                        int corner=i/(stride/4);
                        float t=(corner+i%(stride/4)/(float)steps)*PI*.5f;
                        var d=new Vector3(Cos(t),Sin(t),0);
                        var c=new Vector3(corner==0 || corner==3?x:-x,corner<2?y:-y,depth);
                        vertices.Add((origin+q*(c+d*extent))*.001f);
                        normals.Add(q*(d*Cos(angle)+Vector3.forward*Sin(angle)));
                        if(ring==0) continue;
                        int a=start+i,b=start+(i+1)%stride;
                        Triangle(a-stride,b-stride,a);
                        Triangle(a,b-stride,b);
                    }
                }
                int last=first+stride*7;
                for(int i=1;i<stride-1;i++)
                {
                    Triangle(first,first+i+1,first+i);
                    Triangle(last,last+i,last+i+1);
                }
            }

            void Receiver()
            {
                Body(Alloy,new(0,124,5),211,125,65,22,10);
                Body(Rubber,new(0,124,-6),213,126,4,22,1.2f);
                Body(Pale,new(0,124,-17),211,124,19,21,6);
                Body(Rubber,new(0,124,-26),192,109,10,14,4);
                Body(Alloy,new(0,124,-31),184,101,4,10,1.8f);
                Body(Glass,new(0,124,-33),177,94,1.6f,7,.65f);
                Body(Alloy,new(0,185,13),86,10,33,4,2);
                Body(Rubber,new(0,190,13),79,4,28,1.8f,1);
                for(int s=-1;s<=1;s+=2)
                {
                    Body(Rubber,new(s*103,124,6),14,82,64,6,5);
                    Body(AmberSeal,new(s*103,124,-25),11,68,6,5,2);
                    for(int j=-4;j<=4;j++)
                        Body(Alloy,new(s*103,124+6*j,-28),8,2,1.8f,.85f,.5f);
                    for(int h=-1;h<=1;h+=2)
                    {
                        var at=new Vector3(s*96,124+h*48,-26);
                        Body(Rubber,at,8,8,2.8f,4,.88f);
                        Body(Steel,at-Vector3.forward,5.6f,5.6f,2.3f,2.8f,.61f);
                        Body(Rubber,at-Vector3.forward*2,3,1,1,.43f,.28f,Quaternion.Euler(0,0,28*s*h));
                    }
                }
            }

            void Scope()
            {
                Body(Alloy,new(0,79,5),44,40,78,10,5);
                void Tube(int mat,float z,float d,float length,float bevel) =>
                    Body(mat,new(0,115,z),d,d,length,d*.5f,bevel);
                Tube(Pale,16,84,132,9);
                Tube(Alloy,79,92,28,3);
                Tube(AmberSeal,65,91,5,1);
                Tube(Rubber,93,96,14,3);
                Tube(Alloy,-48,81,16,3);
                Tube(Rubber,-65,72,24,4);
                for(int i=0;i<48;i++)
                {
                    var q=Quaternion.Euler(0,0,360*i/48);
                    Body(Alloy,new Vector3(0,115,-65)+q*Vector3.up*36,2.45f,2.45f,17,1.1f,.8f,q);
                }
                Tube(AmberSeal,-77,71,3,1);
                Tube(Alloy,-83,64,10,2);
                Tube(Rubber,-94,72,18,6);
                Tube(Alloy,-102,57,4,1.9f);
                Tube(Glass,-104,50,2,1);
                Tube(Lens,-105,44,2,1);
            }

            void Flask()
            {
                void Ring(int mat,float y,float d,float length,float bevel) =>
                    Body(mat,new(0,y,0),d,d,length,d*.5f,bevel,Vertical);
                Ring(Alloy,66,84,14,5);
                Ring(Pale,137,82,146,25);
                Ring(Blue,90,84,13,2);
                Ring(Alloy,99,84,5,1.6f);
                Ring(Blue,181,83,9,1);
                Ring(Steel,209,51,15,4);
                Ring(Alloy,221,43,14,3);
                Ring(AmberSeal,230,50,9,2);
                Ring(Steel,238,28,11,2);
                Ring(Rubber,244,25,4,1);
                Body(Alloy,new(0,139,-37),43,54,13,9,4);
                Body(Glass,new(0,138,-43),37,43,4,6,1.7f);
            }
        }
    }
}

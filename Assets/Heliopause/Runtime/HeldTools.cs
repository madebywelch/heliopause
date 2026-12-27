using System.Threading.Tasks;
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
        Transform cargo;
        public bool Carrying => cargo && cargo.gameObject.activeSelf;
        readonly Transform[] items=new Transform[4];
        readonly Mesh[] meshes=new Mesh[4];
        readonly Material[] finishes=new Material[8];
        readonly Material ink;
        readonly Texture2D[] portraits=new Texture2D[4];
        readonly Task<Color32[]>[] drawings=new Task<Color32[]>[4];
        readonly Panel display,gauge;
        readonly RaycastHit[] hits=new RaycastHit[12];
        readonly CharacterController player;
        float lift,clearance=1;
        bool hauling;
        readonly CellHands cells;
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
            cells=new CellHands(game,this,mount,hand);
            var lit=Shader.Find("Universal Render Pipeline/Lit");
            void Finish(int i,string label,uint hex,float metal,float smooth)
            {
                var m=finishes[i]=new Material(lit){name=label};
                m.SetColor("_BaseColor",new Color32((byte)(hex>>16),(byte)(hex>>8),(byte)hex,255));
                m.SetFloat("_Metallic",metal);
                m.SetFloat("_Smoothness",smooth);
            }
            Finish(Rubber,"Overmould",0x262729,.04f,.28f);
            Finish(Alloy,"Anodised frame",0x535757,.66f,.48f);
            Finish(Pale,"Ceramic shell",0xe2dac4,.1f,.46f);
            Finish(AmberSeal,"Safety orange",0xeb8725,.16f,.41f);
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
                drawings[i]=Draw(tool);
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

        // A remote instrument shares the casting but no local scanner readings.
        internal Transform Remote(Tool tool,Transform grip)
        {
            int index=(int)tool;
            var root=Child(grip,items[index].name);
            root.gameObject.AddComponent<MeshFilter>().sharedMesh=meshes[index];
            root.gameObject.AddComponent<MeshRenderer>().sharedMaterials=items[index].GetComponent<MeshRenderer>().sharedMaterials;
            return root;
        }

        public void Dispose()
        {
            hand.Dispose();
            cells.Dispose();
            display.Dispose();
            gauge.Dispose();
            Object.Destroy(ink);
            foreach(var m in finishes) Object.Destroy(m);
            foreach(var image in portraits) if(image) Object.Destroy(image);
            foreach(var mesh in meshes) if(mesh) Object.Destroy(mesh);
            if(mount) Object.Destroy(mount.gameObject);
        }

        // Inventory illustrations use the same castings as the held tools.
        // Bake the studio lighting once, independent of in-game weather.
        const int PortraitWidth=768,PortraitHeight=576;

        public Texture2D Portrait(Tool tool)
        {
            int id=(int)tool;
            if(tool==Tool.None || portraits[id]) return portraits[id];
            var image=new Texture2D(PortraitWidth,PortraitHeight,TextureFormat.RGBA32,true)
                {name=meshes[id].name,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            image.SetPixels32(drawings[id].Result);
            image.Apply(true,true);
            drawings[id]=null;
            return portraits[id]=image;
        }

        // Each drawing takes a tenth of a second, which the first frame of the
        // belt used to pay for all three. Read the casting here and shade it on
        // another thread while the title is up.
        Task<Color32[]> Draw(Tool tool)
        {
            var mesh=meshes[(int)tool];
            var materials=items[(int)tool].GetComponent<MeshRenderer>().sharedMaterials;
            var finish=new (Color color,float metal,bool glass,bool lens)[materials.Length];
            var triangles=new int[materials.Length][];
            for(int slot=0;slot<materials.Length;slot++)
            {
                var surface=materials[slot];
                finish[slot]=(surface.GetColor("_BaseColor").linear,surface.GetFloat("_Metallic"),
                    surface==finishes[Glass] || surface==finishes[Lens],surface==finishes[Lens] && tool==Tool.Monocular);
                triangles[slot]=mesh.GetTriangles(slot);
            }
            Vector3[] v=mesh.vertices,n=mesh.normals;
            return Task.Run(()=>Shade(tool,v,n,finish,triangles));
        }

        static Color32[] Shade(Tool tool,Vector3[] v,Vector3[] n,(Color color,float metal,bool glass,bool lens)[] finish,int[][] triangles)
        {
            const int width=PortraitWidth,height=PortraitHeight;
            var pixels=new Color32[width*height];
            var depth=new float[pixels.Length];
            System.Array.Fill(depth,float.PositiveInfinity);
            var rotation=tool switch {
                Tool.Monocular=>Quaternion.Euler(-16,125,13),
                Tool.Cartridge=>Quaternion.Euler(-12,28,-53),
                _=>Quaternion.Euler(-19,30,-23)
            };
            var bounds=new Bounds(rotation*v[0],Vector3.zero);
            for(int i=0;i<v.Length;i++) bounds.Encapsulate(v[i]=rotation*v[i]);
            float size=Min((width-20)/bounds.size.x,(height-20)/bounds.size.y);
            var center=new Vector3(width/2,height/2,0)-bounds.center*size;
            var objective=center+rotation*new Vector3(0,.115f,.1045f)*size;
            var inverse=Quaternion.Inverse(rotation);
            for(int i=0;i<v.Length;i++)
            {
                v[i]=v[i]*size+center;
                n[i]=rotation*n[i];
            }
            for(int slot=0;slot<finish.Length;slot++)
            {
                var (color,metal,glass,lens)=finish[slot];
                int[] indices=triangles[slot];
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
                        var normal=(n[i]*(1-p-q)+n[j]*p+n[l]*q).normalized;
                        float key=Clamp01(.35f-.42f*normal.x+.69f*normal.y-.28f*normal.z);
                        float rim=1+normal.z;
                        float strip=Clamp01(1-Abs(.55f*normal.x+.83f*normal.y-.38f)*7);
                        float edge=Clamp01(1-Abs(.78f*normal.x-.63f*normal.y-.66f)*10);
                        float polish=.045f+.51f*metal;
                        var lit=color*(.13f+key*key+.27f*rim);
                        lit+=new Color(.87f,.93f,1)*(strip*strip*polish+rim*rim*.075f);
                        lit+=new Color(1,.65f,.28f)*edge*edge*polish;
                        if(glass)
                        {
                            if(lens)
                            {
                                var point=(new Vector3(x,y,d)-objective)/size;
                                float glint=Clamp01(1-Abs(point.y-.29f*point.x-.011f)*82);
                                var uv=inverse*point;
                                float radius=Clamp01((uv.x*uv.x+uv.y*uv.y)/(.032f*.032f));
                                lit=new Color(.006f,.016f,.048f)+new Color(.025f,.19f,.24f)*radius;
                                lit+=new Color(.33f,.6f,.72f)*glint*glint;
                                lit*=1-.8f*Clamp01((radius-.76f)*7);
                            }
                            else
                            {
                                float band=Clamp01((y-.34f*x)/height);
                                lit+=new Color(.068f,.115f,.14f)*(band*band+(band>.36f?.18f:0));
                            }
                        }
                        lit.a=1;
                        pixels[pixel]=lit;
                    }
                }
            }
            // Contact shading at the lips of sleeves and recesses. Test
            // opposite neighbours together to leave sloping faces clear.
            for(int i=0;i<pixels.Length;i++)
            {
                float z=depth[i];
                if(float.IsPositiveInfinity(z)) continue;
                float valley=Occluded(depth,i,z,3)+Occluded(depth,i,z,9);
                var tint=pixels[i];
                float factor=1-.105f*valley;
                tint.r=(byte)(tint.r*factor);
                tint.g=(byte)(tint.g*factor);
                tint.b=(byte)(tint.b*factor);
                pixels[i]=tint;
            }
            return pixels;

            static float Occluded(float[] z,int i,float at,int r)
            {
                int dy=r*width;
                return Clamp01((at-.5f*(z[i-r]+z[i+r]))/r)+
                    Clamp01((at-.5f*(z[i-dy]+z[i+dy]))/r);
            }
        }

        // Retract on the same sight lines, including both far corners.
        // A sphere sweep starting inside a close wall would miss it.
        internal float Retract(Transform eye,Vector3 grip,Quaternion attitude,Vector3 half,Vector3 handle,float scale,float dt)
        {
            float target=1;
            for(int i=0;i<9;i++)
            {
                var corner=i==8?Vector3.zero:Vector3.Scale(half,new((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                var axis=eye.TransformDirection(grip+attitude*(corner-handle)*scale);
                float length=axis.magnitude;
                int n=Physics.RaycastNonAlloc(eye.position,axis/length,hits,length+.012f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int j=0;j<n;j++)
                    if(hits[j].collider!=player) target=Min(target,Max(.13f,(hits[j].distance-.012f)/length));
            }
            return clearance=Min(target,clearance+dt*3);
        }

        void Carry(Shipment job,float dt)
        {
            var cam=game.eyes;
            var eye=cam.transform;
            float half=Tan(cam.fieldOfView*Deg2Rad*.5f);
            float span=Min(half/.5f,half*cam.aspect/.86f);
            float scale=Min(1,.78f*span);
            // A stair correction can be the controller's last Move, and the
            // gravity walker bypasses it entirely. Use the boots' actual gait.
            float sway=SmoothStep(0,1,game.Feet.Gait);
            float phase=game.Feet.StridePhase*PI;
            lift=MoveTowards(lift,1,dt/.24f);
            float raised=SmoothStep(0,1,lift);
            var grip=new Vector3(Min(.28f,.243f*span),
                half*(-.123f-.57f*(1-raised)+.016f*sway*Sin(2*phase)),.551f);
            var attitude=Quaternion.Euler(-7,-16,2.5f*sway*Cos(phase));
            Retract(eye,grip,attitude,FreightCase.Size*.5f,FreightCase.Handle,scale,dt);
            mount.localPosition=grip*clearance;
            mount.localScale=Vector3.one*(scale*clearance);
            mount.localRotation=attitude*FreightCase.Glove;
            hand.Pose(1,raised,scale);
            FreightCase.Condition(cargo,job.Condition,job.Kind);
        }

        public void Tick(float dt)
        {
            // Hand over one finished drawing a frame, normally behind the title.
            for(int i=1;i<drawings.Length;i++)
                if(drawings[i]?.IsCompleted==true) { Portrait((Tool)i); break; }
            var kit=game.Pack;
            bool free=Inventory.OnFoot(game) && !kit.Open;
            var job=free?game.Freight?.CarriedBy(game.FreightPeer):null;
            bool laden=cells.Tick(free && job==null,dt);
            var desired=free && job==null && !laden && !kit.Scoped?kit.Held:Tool.None;
            if(desired!=Current || Carrying!=(job!=null) || laden!=hauling)
            {
                if(Visible) items[(int)Current].gameObject.SetActive(false);
                Current=desired;
                Reading=null;
                lift=0;
                hauling=laden;
                if(!Visible && job==null && !laden) hand.Pose(0,0,1);
                if(job!=null && !cargo)
                {
                    cargo=FreightCase.Build(mount);
                    cargo.localRotation=Quaternion.Inverse(FreightCase.Glove);
                    cargo.localPosition=-(cargo.localRotation*FreightCase.Handle);
                    foreach(var renderer in cargo.GetComponentsInChildren<MeshRenderer>(true))
                        renderer.shadowCastingMode=ShadowCastingMode.Off;
                }
                if(cargo) cargo.gameObject.SetActive(job!=null);
                mount.gameObject.SetActive(Visible || job!=null || laden);
                if(Visible) items[(int)Current].gameObject.SetActive(true);
            }
            if(job!=null) { Carry(job,dt); return; }
            if(!Visible) return;
            lift=MoveTowards(lift,1,dt/.19f);
            float raised=SmoothStep(0,1,lift);
            var cam=game.eyes;
            var eye=cam.transform;
            float half=Tan(cam.fieldOfView*Deg2Rad*.5f);
            float view=InverseLerp(.249f,.625f,half);
            float scale=Min(half/.453f,half*cam.aspect/.73f)*Lerp(1,.845f,view);
            bool detector=Current==Tool.Detector;
            // The arms ride on the ribs, and tired lungs lift them further.
            float breath=game.Visor.Lungs.Swell;
            // As the lens zooms, keep the glass below the sightline and
            // leave room for the animal to move across the reticle.
            float side=Min(Lerp(detector?.253f:.277f,.246f,view),.52f/cam.aspect);
            float depth=detector?Lerp(.407f,.385f,view):.385f;
            float drop=detector?Lerp(.43f,.316f,view):.316f;
            var center=new Vector3(2*depth*half*cam.aspect*side,
                depth*half*(-drop+.011f*(breath-.5f)-.86f*(1-raised)),depth);
            var turn=Quaternion.LookRotation(center,Vector3.up)*
                Quaternion.Euler(-5,detector?-4:-23,1.1f*(breath-.5f)-16*(1-raised));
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
            var fix=scan.Focus>=0?scan[scan.Focus]:default;
            Reading=scan.Aiming?scan.Name:fix.Name;
            if(scan.Aiming && Reading!=null)
            {
                Specimen(p,scan);
                p.Present();
                return;
            }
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
                p.Circle(pos,.84f,1.68f,track.Animal?.Predator==true?Amber:Cyan);
                if(focus) p.Circle(pos,3.1f,.68f,White);
            }
            if(Reading!=null)
            {
                var accent=fix.Animal?.Predator==true?Amber:Cyan;
                p.Text(-12,10,Reading,12.5f,accent,false,95);
                p.Text(-12,-5,fix.Activity,9.8f,White,false,95);
                p.Text(-12,-26,$"{fix.Range:0.0} m",12,Amber,false,48);
                float angle=Mathf.DeltaAngle(0,fix.Bearing);
                p.Text(41,-26,$"{angle:R 000;L 000;000}°",10,White,false,42);
            }
            else
            {
                p.Text(-12,4,scan.Aiming?"AIM AT SPECIMEN":"SEARCHING",10,White,false,95);
                p.Text(-12,-14,scan.Aiming?"No match":"No contacts",9,Cyan);
            }
            p.Present();
        }

        // With a positive sightline the entire glass belongs to this one
        // specimen. The rotating sweep continues independently in the background.
        static void Specimen(Panel p,HandheldScanner scan)
        {
            void Title(string family,string stage,string name,Color accent)
            {
                p.Text(-82,35,family,8.4f,accent,false,66);
                p.Text(10,35,stage,8.4f,White,true,51);
                p.Text(63,35,$"{scan.Distance:0.0} m",8.4f,White,true,38);
                p.Bar(-82,30,164,.7f,Grid);
                p.Text(-82,12,name,14,White,false,164);
            }

            if(scan.Plant is FloraEcology plant)
            {
                bool fungus=plant.Role==FloraRole.Decomposer;
                string stage=plant.Stage switch {
                    FloraStage.Sprout=>"SPROUT", FloraStage.Juvenile=>"JUVENILE",
                    FloraStage.Senescent=>"SENESCENT", _=>"MATURE"
                };
                string role=plant.Role switch {
                    FloraRole.Canopy=>"Canopy", FloraRole.Understory=>"Understory",
                    FloraRole.Groundcover=>"Ground cover", FloraRole.GrazerFood=>"Grazer food",
                    _=>"Decomposer"
                };
                string variety=fungus?scan.Name+" / "+scan.Detail:scan.Detail;
                Title(fungus?"FUNGUS":"FLORA",stage,variety,Cyan);
                p.Text(-82,-2,role,10,Cyan,false,71);
                string mutation=plant.Mutation switch {
                    FloraMutation.Pale=>"Pale mutation", FloraMutation.Dwarf=>"Dwarf mutation",
                    FloraMutation.Broad=>fungus?"Broad-cap mutation":"Broad-leaf mutation", _=>null
                };
                if(mutation!=null) p.Text(-5,-2,mutation,9,Amber,false,87);
                else if(scan.Remaining<.995f)
                    p.Text(-5,-2,$"{100*scan.Remaining:0}% remaining",9,Amber,false,87);
                p.Bar(-82,-9,164,.7f,Grid);
                void Need(float x,string label,float value)
                {
                    p.Text(x,-22,label,7.4f,Cyan,true,50);
                    p.Text(x,-37,value<.33f?"Low":value<.67f?"Medium":"High",10,White,true,50);
                }
                if(!fungus) Need(-56,"LIGHT",plant.LightNeed);
                Need(fungus?-40:0,"WATER",plant.WaterNeed);
                Need(fungus?40:56,fungus?"LITTER":"MINERALS",plant.NutrientNeed);
            }
            else if(scan.Animal is LifeDetector.Profile animal)
            {
                var accent=animal.Predator?Amber:Cyan;
                Title(animal.Predator?"CARNIVORE":"HERBIVORE",animal.Stage,scan.Name,accent);
                p.Text(-82,-2,animal.Role,9.5f,accent,false,92);
                p.Text(53,-2,$"{animal.Years:0.0} yr",9,White,true,58);
                p.Bar(-82,-9,164,.7f,Grid);
                p.Text(-82,-22,animal.Diet,9.3f,White,false,164);
                p.Text(-82,-37,scan.Detail,10,accent,false,164);
            }
            else if(scan.MarineDepth is float depth)
            {
                Title("MARINE",scan.MarineJuvenile?"JUVENILE":"ADULT",scan.Name,Cyan);
                p.Text(-82,-6,scan.Detail,10,Cyan,false,164);
                p.Bar(-82,-14,164,.7f,Grid);
                p.Text(-82,-33,$"DEPTH   {depth:0.0} m",11,White,false,164);
            }
            else
            {
                Title("FLORA","",scan.Name,Cyan);
                p.Text(-82,-7,scan.Detail,11,Cyan,false,164);
            }
        }

        const int Rubber=0,Alloy=1,Pale=2,AmberSeal=3,Steel=4,Glass=5,Blue=6,Lens=7;

        sealed class Casting : FreightCasting
        {
            static readonly Quaternion Vertical=Quaternion.Euler(-90,0,0);

            public void Build(Tool tool,Transform root,Material[] finishes,out Mesh mesh)
            {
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
                mesh=Finish(root.name+" housing",finishes,out var palette);
                root.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=root.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterials=palette;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
            }

            void Receiver()
            {
                // The front shell seats on the gasket. The rear enclosure
                // stops at the seal, leaving the ceramic shoulder exposed.
                Body(Alloy,new(0,62,3),73,49,13,18,4,Vertical);
                Body(Alloy,new(0,124,16),211,125,43,22,10);
                Body(Rubber,new(0,124,-6),213,126,6,22,1.2f);
                Body(Pale,new(0,124,-17),211,124,20,21,6);
                Body(Rubber,new(0,124,-26),192,109,10,14,4);
                Body(Alloy,new(0,124,-31),184,101,4,10,1.8f);
                Body(Glass,new(0,124,-33),177,94,1.6f,7,.65f);
                Body(Alloy,new(0,186,11),86,14,34,6,3);
                Body(Rubber,new(0,193,11),78,27,4,9,1.2f,Vertical);
                Body(Lens,new(0,195,11),70,21,1.8f,8,.7f,Vertical);
                Body(Alloy,new(0,124,38),130,90,6,18,2);
                Body(Rubber,new(0,124,41),114,73,5,16,2);
                Body(Glass,new(0,124,44),108,68,2.8f,14,1);
                for(int s=-1;s<=1;s+=2)
                {
                    // Raised protective rails keep the sensor window off
                    // the ground when the unit is laid on its face.
                    Body(Rubber,new(s*67,184,12),43,30,9,9,3,Vertical);
                    for(int i=-2;i<=2;i++)
                        Body(Alloy,new(s*67+i*7,188,12),3.6f,21,3,1.5f,1,Vertical);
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
                // Saddle clamps and the two through bolts carry the load
                // into the handle without cutting into the optical tube.
                for(int s=-1;s<=1;s+=2)
                {
                    float z=5+s*27;
                    Tube(Alloy,z,86,8,1.6f);
                    Tube(Steel,z,86.4f,1.2f,.42f);
                    for(int side=-1;side<=1;side+=2)
                    {
                        var across=Quaternion.Euler(0,side*90,0);
                        var seat=new Vector3(side*22,70,z);
                        Body(Rubber,seat,11,11,2,5.5f,.8f,across);
                        Body(Steel,seat+Vector3.right*side,7,7,2.5f,3.5f,.8f,across);
                        Body(Rubber,seat+Vector3.right*side*2,3.2f,3.2f,1,1.6f,.4f,across);
                    }
                }
                Tube(Alloy,79,92,28,3);
                Tube(AmberSeal,64,91,5,1);
                Tube(Rubber,77,93,12,1);
                for(int i=0;i<36;i++)
                {
                    var q=Quaternion.Euler(0,0,360*i/36);
                    Body(Alloy,new Vector3(0,115,77)+q*Vector3.up*46.5f,4.4f,2.8f,11,1.25f,1,q);
                }
                Tube(Steel,86,93,2.5f,.9f);
                Tube(Rubber,93,96,14,3);
                Tube(Alloy,99,85,5,2);
                Tube(Steel,101,78,2,.7f);
                Tube(Glass,102,74,2.8f,1.2f);
                Tube(Lens,103,64,3,1.4f);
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
                // The split neck guard and ferrule expose the recessed
                // oxygen fitting while protecting its face from impact.
                Ring(Alloy,190,81,6,2);
                Ring(Steel,194,78,3,1);
                Ring(Steel,209,51,15,4);
                Ring(Alloy,221,43,14,3);
                Ring(AmberSeal,230,50,9,2);
                Ring(Steel,238,28,11,2);
                Ring(Rubber,244,25,4,1);
                Ring(Steel,246,21,2,.9f);
                Ring(Glass,247,14,1,.4f);
                for(int s=-1;s<=1;s+=2)
                {
                    Body(Alloy,new(32*s,211,0),11,31,43,5,4,Vertical);
                    Body(Steel,new(32*s,230,0),12,32,6,5,2,Vertical);
                    Body(Alloy,new(39*s,139,0),9,13,86,4,3,Vertical);
                    Body(Blue,new(43*s,139,0),2.5f,9,71,1,.8f,Vertical);
                }
                for(int i=0;i<18;i++)
                {
                    var q=Quaternion.Euler(0,360*i/18,0);
                    Body(Alloy,new Vector3(0,220,0)+q*Vector3.forward*21.5f,3,8,2,1.4f,.8f,q);
                }
                Body(Alloy,new(0,139,-37),43,54,13,9,4);
                Body(Glass,new(0,138,-43),37,43,4,6,1.7f);
            }
        }
    }
}

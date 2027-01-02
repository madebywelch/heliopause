using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Every instrument seats in the same 34 x 43 mm gloved grip.
    public sealed partial class HeldTools : System.IDisposable
    {
        readonly Expedition game;
        readonly Transform mount;
        readonly LadderLoad back=new();
        internal bool Stowing => back.Swing<1 && LadderCargo;
        internal bool LadderCargo => game.Feet.Spine &&
            (game.Pack.LadderTool!=Tool.None || game.Cells.Held!=null || game.Freight?.CarriedBy(game.FreightPeer)!=null);
        readonly ToolGrip hand;
        Mesh cableGrip;
        bool holdingCable;
        Transform cargo;
        SatelliteModel relay;
        GroundDrill folded;
        public bool Carrying => cargo && cargo.gameObject.activeSelf;
        readonly Transform[] items=new Transform[Stuff.Range];
        readonly Mesh[] meshes=new Mesh[Stuff.Range];
        readonly Material[] finishes=new Material[15];
        readonly Material ink;
        readonly Texture2D[] portraits=new Texture2D[Stuff.Range];
        readonly Task<Color32[]>[] drawings=new Task<Color32[]>[Stuff.Range];
        int pendingDrawings;
        // Parts of a home for the builder's wheel.
        readonly System.Collections.Generic.Dictionary<HomeKind,Texture2D> sketches=new();
        readonly System.Collections.Generic.Dictionary<HomeKind,Task<Color32[]>> sketching=new();
        int sketched=-1,uploadedSketch=-1,requestedPortrait=-1,recipeStarted,recipePrinted;
        readonly Panel display,gauge,card,oil;
        readonly OilCan can;
        readonly AudioSource glug;
        LineRenderer oilStream;
        Material crude;

        internal const float TankReach=1.6f;
        Transform oilRoot;
        Vector3 oilLip;
        float oilEnd;
        internal float OilTime => Mathf.Max(0,oilEnd-Time.time);

        internal void TipOil(Transform root,Vector3 inlet)
        {
            oilRoot=root;
            oilLip=inlet;
            oilEnd=Time.time+1;
        }

        bool PosePour(float level)
        {
            var drill=game.Cutter.Tripod;
            bool home=oilRoot && OilTime>0;
            if(home && Vector3.Distance(game.eyes.transform.position,oilRoot.TransformPoint(oilLip))>TankReach)
            {
                oilEnd=0;
                home=false;
            }
            float remaining=home?OilTime:drill?.PourTime??0;
            if(PourOil(remaining,home) && !game.Paused)
            {
                if(!glug.clip) glug.clip=Resources.Load<AudioClip>("Ship/RigOil");
                glug.volume=.42f*game.Settings.nature*(game.sounds?game.sounds.Others:1);
                glug.pitch=.86f+.28f*level;
                if(!glug.isPlaying && glug.clip) glug.Play();
            }
            else if(glug.isPlaying) glug.Stop();
            return remaining>0;
        }

        bool PourOil(float remaining,bool home)
        {
            bool flowing=remaining>=.25f && remaining<=.75f;
            if(oilStream) oilStream.enabled=flowing;
            if(remaining<=0) return false;

            var eye=game.eyes.transform;
            var lip=home?oilRoot.TransformPoint(oilLip):game.Cutter.Tripod.Lip;
            var up=game.Feet.Stance*Vector3.up;
            var across=Vector3.ProjectOnPlane(lip-eye.position,up).normalized;
            if(across==Vector3.zero) across=game.Feet.Stance*Vector3.forward;
            // Tip the rear filler neck over the inlet. The tank swings out to the right.
            var turn=Quaternion.LookRotation(across,up)*Quaternion.Euler(0,32,112);
            var mouth=lip+up*.175f-Vector3.ProjectOnPlane(turn*Vector3.up,up)*.11f;
            float reach=SmoothStep(0,1,Min(remaining,1-remaining)*4);
            mount.localScale=Vector3.Lerp(mount.localScale,Vector3.one,reach);
            mount.SetPositionAndRotation(Vector3.Lerp(mount.position,mouth-turn*OilCan.Filler,reach),
                Quaternion.Slerp(mount.rotation,turn*OilCan.Glove,reach));
            if(!flowing) return false;
            FlowOil(ref oilStream,items[(int)Tool.Canister],mouth,lip,up);
            return true;
        }

        internal void FlowOil(ref LineRenderer stream,Transform can,Vector3 mouth,Vector3 lip,Vector3 up)
        {
            if(!stream)
            {
                stream=Child(can,"Light oil").gameObject.AddComponent<LineRenderer>();
                if(!crude) crude=new Material(finishes[Glass]);
                crude.SetColor("_BaseColor",new Color32(86,46,14,255));
                crude.SetFloat("_Smoothness",.95f);
                stream.sharedMaterial=crude;
                stream.generateLightingData=true;
                stream.positionCount=9;
                stream.startWidth=.014f;
                stream.endWidth=.009f;
            }
            stream.enabled=true;
            for(int i=0;i<=8;i++)
            {
                float t=i/8f;
                stream.SetPosition(i,Vector3.Lerp(mouth,lip,t)+up*(.08f*t*(1-t)));
            }
        }
        readonly RaycastHit[] hits=new RaycastHit[12];
        readonly CharacterController player;
        float lift,change,clearance=1;
        readonly AudioClip gripSeat=GripSeat();

        internal static bool BeltDraw(Tool tool) =>
            tool is Tool.Grip or Tool.Lamp or Tool.Cartridge or Tool.Foam or Tool.Builder;

        // Meet the working pose in 133 ms, then let the wrist settle over 67 ms.
        // Keep the final approach moving through the grip rather than stopping twice.
        const float Contact=2f/3;
        static float Rise(float t)
        {
            if(t>=Contact) return 1+.035f*Sin(PI*InverseLerp(Contact,1,t));
            float u=t/Contact;
            return u*u*(2.78f-1.78f*u);
        }

        // Soft palm impact followed by the short, harder catch of the handle.
        static AudioClip GripSeat()
        {
            const int rate=48000;
            var samples=new float[rate/10];
            var random=new System.Random(71);
            float rub=0;
            for(int i=0;i<samples.Length;i++)
            {
                float t=i/(float)rate, noise=(float)random.NextDouble()*2-1;
                rub+=.21f*(noise-rub);
                float tap=Max(0,t-.013f);
                samples[i]=(.36f*Sin(2*PI*t*(158-540*t))+.44f*rub)*Exp(-58*t)
                    +(.18f*Sin(2*PI*925*tap)+.16f*noise)*Min(1,tap*4000)*Exp(-220*tap);
            }
            var clip=AudioClip.Create("Tool grip",samples.Length,1,rate,false);
            clip.SetData(samples,0);
            return clip;
        }
        bool hauling,lowering;
        readonly CellHands cells;
        MoverRig mover;
        // Where the earth goes in and out, while the earth mover is in hand.
        internal Transform Nozzle => nose!=null && nose.Rig.Root.gameObject.activeInHierarchy?nose.Rig.Mouth:
            Current==Tool.Mover && mount.gameObject.activeSelf?mover?.Mouth:null;
        readonly VisorWipe wipe;
        internal readonly TouchHand Touch;
        internal void StopWipe() => wipe.End();
        static readonly Vector3 ScreenCenter=new(0,.124f,-.034f);
        static readonly Color White=CabinLight.Porcelain,Cyan=CabinLight.Sounding,
            Grid=CabinLight.Rule,Amber=CabinLight.Cabin;
        public Tool Current {get;private set;}
        public bool Visible => Current!=Tool.None;
        internal bool HandsFree => !Visible && !Carrying && !hauling && !wipe.Active && !Touch.Active;
        internal bool Burdened => cells.Carrying;
        internal Material[] Finishes => finishes;
        public Transform Screen => display.Mount;
        public string Reading {get;private set;}
        // Where the oil runs into the canister, while it is in the hand.
        internal Vector3? CanMouth => Current==Tool.Canister && mount.gameObject.activeSelf?items[(int)Tool.Canister].TransformPoint(OilCan.Port):null;
        // Where sealing foam comes out, while the can is in the hand.
        internal Transform Spout => Current==Tool.Foam && mount.gameObject.activeSelf?spout:null;
        readonly Transform spout;
        readonly Mesh stains;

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
            wipe=new VisorWipe(game,cells);
            Touch=new TouchHand(game,this,cells);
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
            Finish(Laminate,"Folded laminate",0xb9ab88,0,.16f);
            Finish(Shine,"Lamp glass",0xfff1d2,0,.8f);
            finishes[Shine].EnableKeyword("_EMISSION");
            finishes[Shine].SetColor("_EmissionColor",new Color(1,.9f,.72f)*6);
            // The rear light pipe follows daylight independently of the seven lenses.
            finishes[LampIndicator]=new Material(Resources.Load<Shader>("MoverLamp")) { name="Lamp indicator" };
            finishes[LampIndicator].SetColor("_Glow",new Color(.85f,.58f,.26f));
            Finish(Slate,"Cabin suit cloth",0x4a5860,0,.16f);
            Finish(Fawn,"Field suit cloth",0x7c776b,0,.16f);
            Finish(Rust,"Cold suit cloth",0x96481e,0,.16f);
            Finish(FoamBlue,"Foam refill",0x4d93de,0,.30f);
            var builder=new Casting();
            for(int i=1;i<items.Length;i++)
            {
                var tool=(Tool)i;
                if(tool==Tool.Grip || !Items.Known(tool)) continue;
                pendingDrawings++; // Both Ware and Draw queue one portrait.
                if(Stuff.Loose(tool)) { Ware(tool); continue; }
                var root=items[i]=Child(mount,tool.ToString());
                if(tool==Tool.OilPump)
                {
                    meshes[i]=Draw(GroundKit.Part.Pump).Finish("Oil pump",GroundGear.Palette,out var materials);
                    root.gameObject.AddComponent<MeshFilter>().sharedMesh=meshes[i];
                    root.gameObject.AddComponent<MeshRenderer>().sharedMaterials=materials;
                    FitPump(root);
                }
                else builder.Build(tool,root,finishes,out meshes[i]);
                root.gameObject.SetActive(false);
                drawings[i]=Draw(tool);
            }
            mover=new MoverRig(game,items[(int)Tool.Mover]);
            beam=Beam(items[(int)Tool.Lamp],true);
            ink=new Material(game.avionics.Graphics);
            Panel Face(Tool tool,Vector3 center,string name)
            {
                var t=Child(items[(int)tool],name);
                t.localPosition=center;
                return new Panel(t,game.avionics.Typeface,ink);
            }
            // The backing ends at 33.7 mm and the bezel rises to 36.6 mm.
            display=Face(Tool.Detector,ScreenCenter+Vector3.back*.0023f,"Field receiver");
            // Just the lower rim and the gripping fingers. The receiver shares
            // the tool's lifetime, including stowing it and switching hands.
            var spill=Child(display.Mount,"Receiver light");
            spill.localPosition=new(0,-.043f,-.0357f);
            var light=spill.gameObject.AddComponent<Light>();
            light.type=LightType.Point;
            light.color=Cyan.gamma;
            light.range=.16f;
            light.intensity=.009f;
            light.shadows=LightShadows.None;
            oil=Face(Tool.Canister,OilCan.Glass.position,"Oil sight glass");
            oil.Mount.localRotation=OilCan.Glass.rotation;
            can=new OilCan(this,items[(int)Tool.Canister]);
            glug=items[(int)Tool.Canister].gameObject.AddComponent<AudioSource>();
            glug.playOnAwake=false;
            glug.priority=40;
            glug.loop=true;
            gauge=Face(Tool.Cartridge,new(0,.138f,-.0455f),"Remaining oxygen");
            card=Face(Tool.Builder,new(0,.136f,-.0565f),"Part in hand");
            column=new Casting().Column(finishes,out blue);
            cork=new Casting().Float(finishes,out orange);
            Sight=FoamWindow(items[(int)Tool.Foam]);
            spout=Child(items[(int)Tool.Foam],"Nozzle");
            spout.localPosition=new(0,.184f,.176f);
            stains=Stain(items[(int)Tool.Foam]);
            nose=new ClawMotion(TakeClaw(mount),ClawMode.Dig);
            items[(int)Tool.Grip]=nose.Rig.Root;
            nose.Rig.Root.gameObject.SetActive(false);
            clawPanel=new Panel(nose.Rig.Screen,game.avionics.Typeface,ink);
        }

        // A remote instrument shares the casting but no local scanner readings.
        internal ClawMotion Remote(GripMode mode,Transform grip) => new(TakeClaw(grip),(ClawMode)mode);

        // The pump mesh starts at its feet. Both gloves meet the lifting bar.
        static void FitPump(Transform root)
        {
            GroundGear.Build(GroundKit.Part.Caps,root);
            var turn=Quaternion.Inverse(FreightCase.Glove);
            root.SetLocalPositionAndRotation(-(turn*GroundKit.PumpGrip.At),turn);
        }

        internal Transform Remote(Tool tool,Transform grip)
        {
            var (mesh,finish)=Real(tool);
            var root=Child(grip,tool.ToString());
            root.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            root.gameObject.AddComponent<MeshRenderer>().sharedMaterials=finish;
            if(tool==Tool.Lamp) Beam(root,false);
            if(tool==Tool.OilPump) FitPump(root);
            return root;
        }

        public void Dispose()
        {
            Object.Destroy(gripSeat);
            if(crude) Object.Destroy(crude);
            folded?.Dispose();
            back.Dispose();
            sedge?.Dispose();
            Touch.Dispose();
            wipe.Dispose();
            mover.Dispose();
            clawPanel?.Dispose();
            pull?.Dispose();
            nose?.Rig.Dispose();
            claw?.Dispose();
            hand.Dispose();
            if(cableGrip) Object.Destroy(cableGrip);
            cells.Dispose();
            display.Dispose();
            gauge.Dispose();
            oil.Dispose();
            can.Dispose();
            card.Dispose();
            if(column) Object.Destroy(column);
            if(cork) Object.Destroy(cork);
            if(stains) Object.Destroy(stains);
            Object.Destroy(lampCookie);
            Object.Destroy(ink);
            foreach(var m in finishes) Object.Destroy(m);
            foreach(var m in stock) Object.Destroy(m);
            foreach(var image in portraits) if(image) Object.Destroy(image);
            foreach(var image in sketches.Values) if(image) Object.Destroy(image);
            foreach(var mesh in meshes) if(mesh) Object.Destroy(mesh);
            if(mount) Object.Destroy(mount.gameObject);
        }

        // Inventory illustrations use the same castings as the held tools.
        // Bake the studio lighting once, independent of in-game weather.
        const int PortraitWidth=768,PortraitHeight=576;

        internal Texture2D Portrait(ItemStack stack) => stack.Fitting!=HomeKind.None?Sketch(stack.Fitting):
            stack.Item==Tool.Grip?ClawPortrait(stack.Fit):Portrait(stack.Item);

        public Texture2D Portrait(Tool tool)
        {
            if(tool==Tool.Grip) return ClawPortrait(ClawFit.Basic);
            int id=(int)tool;
            if(tool==Tool.None || portraits[id]) return portraits[id];
            // A quick opening can ask for a whole page before Tick has caught up.
            // Give visible items one extra upload per frame and never wait for shading.
            if(requestedPortrait==Time.frameCount || drawings[id]?.IsCompleted!=true) return null;
            requestedPortrait=Time.frameCount;
            return Upload(tool);
        }

        Texture2D Upload(Tool tool)
        {
            int id=(int)tool;
            var image=Stuff.Loose(tool)?Print(meshes[id].name,WareWidth,WareHeight,drawings[id].Result):Print(meshes[id].name,PortraitWidth,PortraitHeight,drawings[id].Result);
            drawings[id]=null;
            pendingDrawings--;
            return portraits[id]=image;
        }

        static Texture2D Print(string name,int width,int height,Color32[] pixels)
        {
            var image=new Texture2D(width,height,TextureFormat.RGBA32,true) {name=name,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            image.SetPixels32(pixels);
            image.Apply(true,true);
            return image;
        }

        // Start when loading has supplied the home meshes. Read one casting and
        // upload one finished picture per frame, without waiting for shading.
        void PrepareRecipes()
        {
            var choices=HomeRecipe.Choices;
            if(recipePrinted==choices.Length || HomeParts.Finish==null) return;
            if(recipeStarted<choices.Length && sketched!=Time.frameCount)
            {
                var kind=choices[recipeStarted++];
                if(!sketching.ContainsKey(kind)) Sketch(kind);
            }
            if(recipePrinted<recipeStarted && Sketch(choices[recipePrinted])) recipePrinted++;
        }

        // One is read a frame and drawn on another thread, like the tools.
        internal Texture2D Sketch(HomeKind kind)
        {
            if(sketches.TryGetValue(kind,out var image)) return image;
            if(sketching.TryGetValue(kind,out var pending))
            {
                if(!pending.IsCompleted || uploadedSketch==Time.frameCount) return null;
                uploadedSketch=Time.frameCount;
                sketching.Remove(kind);
                return sketches[kind]=Print(HomeWheel.Name(kind),SketchWidth,SketchHeight,pending.Result);
            }
            if(sketched==Time.frameCount) return null;
            sketched=Time.frameCount;
            HomeParts.Load();
            if(kind==HomeKind.DrayOutline)
            {
                sketching[kind]=Draw(HomeOutline.Hull,new[]{HomeParts.Finish[5]},Quaternion.Euler(-20,135,0),SketchWidth,SketchHeight,false);
                return null;
            }
            if(kind is HomeWheel.Room or HomeKind.SolarArray or HomeKind.Steps or HomeKind.Pad or HomeKind.Charger or HomeKind.Greenhouse)
            {
                var (whole,used)=HomeParts.Sketch(kind);
                sketching[kind]=Draw(whole,used,kind==HomeKind.Steps?Quaternion.Euler(-16,236,0):Quaternion.Euler(-24,38,0),SketchWidth,SketchHeight,false);
                Object.Destroy(whole);
                return null;
            }
            // What turns is what a panel and a turbine are known by.
            var (mesh,finish)=HomeParts.Drawing(kind==HomeKind.Solar?HomeParts.Part.SolarFace:kind==HomeKind.Turbine?HomeParts.Part.Rotor:HomeParts.Of(kind));
            var turn=HomeShape.Level(kind)?Quaternion.Euler(-28,34,0):
                HomeShape.Fitted(kind)?Quaternion.Euler(-12,205,0):Quaternion.Euler(-10,32,0);
            sketching[kind]=Draw(mesh,finish,turn,SketchWidth,SketchHeight,false);
            return null;
        }
        const int SketchWidth=256,SketchHeight=192;

        static Quaternion Pose(Tool tool) => tool switch {
            Tool.Monocular=>Quaternion.Euler(-16,125,13),
            Tool.Cartridge=>Quaternion.Euler(-12,28,-53),
            Tool.Builder=>Quaternion.Euler(-14,118,8),
            Tool.Foam=>Quaternion.Euler(-14,122,4),
            Tool.Kit or Tool.Fitting=>Quaternion.Euler(-14,32,-8),
            Tool.Box=>Quaternion.Euler(-30,32,0),
            Tool.Satellite=>Quaternion.Euler(-16,18,-14),
            Tool.Mover=>Quaternion.Euler(-14,118,6),
            Tool.Lamp=>Quaternion.Euler(-14,150,6),
            Tool.Canister=>Quaternion.Euler(-16,-38,0),
            _=>Quaternion.Euler(-19,30,-23)
        };

        // Each drawing takes a tenth of a second, which the first frame of the
        // belt used to pay for all three. Read the casting here and shade it on
        // another thread while the title is up.
        Task<Color32[]> Draw(Tool tool)
        {
            if(tool==Tool.Satellite)
            {
                var (whole,used)=SatelliteModel.Portrait();
                var drawing=Draw(whole,used,Pose(tool),PortraitWidth,PortraitHeight,false);
                Object.Destroy(whole);
                return drawing;
            }
            return Draw(meshes[(int)tool],items[(int)tool].GetComponent<MeshRenderer>().sharedMaterials,Pose(tool),PortraitWidth,PortraitHeight,tool==Tool.Monocular);
        }

        Task<Color32[]> Draw(Mesh mesh,Material[] materials,Quaternion rotation,int width,int height,bool optic)
        {
            var finish=new (Color color,float metal,bool glass,bool lens)[materials.Length];
            var triangles=new int[materials.Length][];
            for(int slot=0;slot<materials.Length;slot++)
            {
                var surface=materials[slot];
                // The glazing of a home has a shader of its own and names no colour.
                finish[slot]=!surface.HasProperty("_BaseColor") ? (new Color(.012f,.014f,.016f),0,true,false) :
                    (surface.GetColor("_BaseColor").linear,surface.GetFloat("_Metallic"),
                    surface==finishes[Glass] || surface==finishes[Lens],surface==finishes[Lens] && optic);
                triangles[slot]=mesh.GetTriangles(slot);
            }
            Vector3[] v=mesh.vertices,n=mesh.normals;
            return Task.Run(()=>Shade(rotation,width,height,v,n,finish,triangles));
        }

        static Color32[] Shade(Quaternion rotation,int width,int height,Vector3[] v,Vector3[] n,(Color color,float metal,bool glass,bool lens)[] finish,int[][] triangles)
        {
            var pixels=new Color32[width*height];
            var depth=new float[pixels.Length];
            System.Array.Fill(depth,float.PositiveInfinity);
            var bounds=new Bounds(rotation*v[0],Vector3.zero);
            for(int i=0;i<v.Length;i++) bounds.Encapsulate(v[i]=rotation*v[i]);
            float size=Min((width-20)/bounds.size.x,(height-20)/bounds.size.y);
            var center=new Vector3(width/2,height/2,0)-bounds.center*size;
            var objective=center+rotation*new Vector3(0,.115f,.0988f)*size;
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

            float Occluded(float[] z,int i,float at,int r)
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
            float target=SightClearance(eye,grip,attitude,half,handle,scale);
            return clearance=Min(target,clearance+dt*3);
        }

        internal float SightClearance(Transform eye,Vector3 grip,Quaternion attitude,Vector3 half,Vector3 handle,float scale)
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
            return target;
        }

        float handoff;
        bool bottom;

        internal void MeetHandle(ref Vector3 grip,ref Quaternion turn)
        {
            if(handoff<=0) return;
            var pose=LadderLoad.Handoff(bottom);
            var spine=game.Feet.Spine;
            var eye=game.eyes.transform;
            float weight=SmoothStep(0,1,handoff);
            grip=Vector3.Lerp(grip,eye.InverseTransformPoint(spine.TransformPoint(pose.position)),weight);
            turn=Quaternion.Slerp(turn,Quaternion.Inverse(eye.rotation)*spine.rotation*pose.rotation,weight);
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
            lift=MoveTowards(lift,1,dt*game.HandSpeed/.24f);
            float raised=SmoothStep(0,1,lift);
            var grip=new Vector3(Min(.28f,.243f*span),
                half*(-.123f-.57f*(1-raised)+.016f*sway*Sin(2*phase)),.551f);
            // The arm gives where the weight wants to go on. The eye does not.
            float give=game.Settings.Motion;
            var heave=game.Feet.Heave;
            grip+=new Vector3(heave.x-.6f*game.Feet.Trail,-.4f*heave.magnitude,.8f*heave.z)*(.045f*give);
            var attitude=Quaternion.Euler(-7+7*give*heave.z,-16-6*give*game.Feet.Trail,2.5f*sway*Cos(phase)-7*give*heave.x);
            if(job?.Relay==true && game.RelayHands is SatelliteHands work)
            {
                mount.localPosition=work.Grip;
                mount.localRotation=FreightCase.Glove;
                mount.localScale=Vector3.one*SatelliteHands.Scale;
                hand.Pose(1,raised,SatelliteHands.Scale,placed:true);
                relay.SetDamage(work.Caught?.BrokenLeaf==true,work.Caught?.BrokenRight==true);
                relay.SetLeaves(work.Left,work.Right,0);
                FreightCase.Grip(cargo,work.Lit?1:2);
                if(work.Reach>0)
                {
                    var hinge=new Vector3(work.LeftHand?-.246f:.246f,-.02f,-.15f);
                    cells.Left().Bring(game.transform,cargo.TransformPoint(hinge),cargo.rotation*CellHands.Hand.GloveFor(-1),
                        work.Reach,.25f,SatelliteHands.Scale);
                }
                return;
            }
            if(relay!=null)
            {
                relay.SetDamage(false,false);
                relay.SetLeaves(0,0,0);
                FreightCase.Grip(cargo,0);
            }
            if(job?.Kind==FreightKind.Ore) game.Goods.Flight.Tip(job,cargo,ref grip,ref attitude);
            Retract(eye,grip,attitude,(job?.CaseSize??FreightCase.Size)*.5f,FreightCase.Handle,scale,dt);
            grip*=clearance;
            MeetHandle(ref grip,ref attitude);
            mount.localPosition=grip;
            mount.localScale=Vector3.one*(scale*clearance);
            mount.localRotation=attitude*FreightCase.Glove;
            hand.Pose(1,raised,scale);
            if(job!=null) FreightCase.Condition(cargo,job);
        }

        bool CableGrip(out Pose pose,out float scale)
        {
            pose=default;
            scale=1;
            var site=game.Home?.Carried;
            if(site==null || !game.Home.End(site,out var tip,out var way,out var turn,out scale)) return false;
            game.Home.Locate(site,out var origin,out var axes);
            // PowerPort draws the plug face 10 cm behind End. The steel bail
            // in home.py runs across local X, 96 mm up and 112 mm from the face.
            var bar=origin+axes*(tip-way*(.1f*scale)+turn*new Vector3(0,.096f,.112f)*scale);
            var grip=Glove.Grip(Glove.Shape.Rope);
            var palm=axes*turn*Quaternion.LookRotation(Vector3.down,Vector3.right)*Quaternion.Inverse(grip.rotation);
            // ToolGrip mounts every cast relative to the instrument handle.
            var offset=Glove.Grip(Glove.Shape.Handle).position-grip.position;
            pose=new Pose(bar+palm*offset*scale,palm);
            return true;
        }

        public void Tick(float dt)
        {
            PrepareRecipes();
            // Hand over one finished drawing a frame, normally behind the title.
            if(pendingDrawings>0)
                for(int i=1;i<drawings.Length;i++)
                    if(drawings[i]?.IsCompleted==true) { Upload((Tool)i); break; }
            var kit=game.Pack;
            // Hands on the line, or on the rail, have put everything else away.
            bool line=game.Walk is { State:not Spacewalk.Phase.Aboard } walk && (walk.Clasp>0 || walk.Fasten>0);
            // On the hull the suit's own two gloves do the holding.
            bool strapped=game.Feet?.OnBack==true && game.Seat==Expedition.Station.Walking && !game.AtTitle;
            bool showing=strapped || back.Swing>0 && Inventory.OnFoot(game) && !kit.Open;
            var carried=showing ? game.Freight?.CarriedBy(game.FreightPeer) : null;
            if(strapped && back.Swing==0)
                back.From(game.Feet.Spine,Carrying ? cargo : Inventory.NeedsStrap(Current) ? items[(int)Current] : cells.HeldCell);
            bool returning=!strapped && back.Swing>0;
            strapped|=back.Show(game,game.Feet?.LoadRig,carried,showing?game.Cells.Held:null,
                showing ? kit.LadderTool : Tool.None,strapped,dt,game.Feet?.LadderGrip==true,true);
            returning&=!strapped && LadderCargo;
            if(returning)
            {
                bottom=game.Feet.ByRungs;
                handoff=1;
            }
            else if(handoff>0)
            {
                if(strapped || !LadderCargo) handoff=0;
                else if(!bottom || !game.Feet.NearRungs) handoff=MoveTowards(handoff,0,dt/.24f);
            }
            bool free=!strapped && Inventory.OnFoot(game) && !kit.Open && game.Walk?.Gripping!=true;
            var job=free?game.RelayHands?.Job??game.Freight?.CarriedBy(game.FreightPeer):null;
            // Whatever both hands are needed for comes first.
            bool spare=free && !line && job==null && !game.CraneInHand && game.Cells.Held==null && !game.Cells.Grasp(out _);
            if(!spare) wipe.End();
            bool laden=cells.Tick(free && job==null,dt,returning);
            Pose plug=default;
            float plugScale=1;
            bool clinging=game.Feet?.Clinging==true;
            bool cable=spare && !clinging && CableGrip(out plug,out plugScale);
            if(holdingCable && !cable) hand.Wear(null);
            holdingCable=cable;
            if(cable) { wipe.End(); spare=false; laden=true; }
            bool planting=CarrySedge(spare && Touch.Side<=0,dt);
            if(planting) { wipe.End(); spare=false; laden=true; }
            laden|=line && !laden && job==null && cells.Line(game.Walk);
            // The control of the crane is no item, and it fills the right hand.
            bool control=game.CraneInHand && free && !laden && job==null;
            laden|=control;
            var desired=!strapped && !clinging && Inventory.Handy(game) && !kit.Open && game.Walk?.Gripping!=true && job==null && !laden && !kit.Scoped?kit.Held:Tool.None;
            if(desired==Tool.Tripod && game.Cutter.Tripod is { Remote:false }) desired=Tool.None;
            // The glove comes down from the visor before it takes a tool.
            if(wipe.Active && desired!=Current && desired!=Tool.None)
            {
                wipe.Drop();
                if(wipe.Side>0) desired=Current;
            }
            if(Touch.Side>0 && (desired!=Tool.None || laden || job!=null)) Touch.End();
            if(desired!=Tool.Grip)
            {
                pull?.Stop();
                lastPiece=game.Cutter.ClawContact.Serial;
            }
            if(desired!=Tool.Mover && Current==Tool.Mover) cells.Left().Lent=false;
            if(job!=null && cargo && job.Relay!=(relay!=null))
            {
                cargo.gameObject.SetActive(false);
                Object.Destroy(cargo.gameObject);
                cargo=null;
                relay=null;
            }
            // Keep the last instrument in the glove on the way down. Yield
            // immediately to a rail, a load, or another use of the right hand.
            bool instrument=Current is Tool.Grip or Tool.Lamp;
            bool away=instrument && desired==Tool.None && kit.Held==Tool.None && spare &&
                !laden && !wipe.Active && !Touch.Active;
            if(away!=lowering || desired!=Current && !away)
            {
                hand.BeginChange(instrument);
                lowering=away;
                change=0;
            }
            bool drawing=BeltDraw(desired) && !lowering;
            float last=change;
            change=MoveTowards(change,1,dt*game.HandSpeed/(drawing?.2f:.19f));
            if(drawing && last<Contact && change>=Contact) game.sounds?.GripSound(gripSeat);
            if(lowering)
            {
                if(change<1) desired=Current;
                else lowering=false;
            }
            if(desired!=Current || Carrying!=(job!=null) || laden!=hauling)
            {
                if(Visible) items[(int)Current].gameObject.SetActive(false);
                Current=desired;
                if(Current==Tool.Grip) nose.Rig.Rest((ClawMode)kit.Mode);
                Reading=null;
                lift=BeltDraw(Current)?1:0;
                hauling=laden;
                if(!Visible && job==null && !laden) hand.Pose(0,0,1);
                if(job!=null && !cargo)
                {
                    if(job.Relay) relay=new SatelliteModel(mount);
                    cargo=relay?.Case??FreightCase.Build(mount);
                    cargo.localRotation=Quaternion.Inverse(FreightCase.Glove);
                    cargo.localPosition=-(cargo.localRotation*FreightCase.Handle);
                    foreach(var renderer in cargo.GetComponentsInChildren<MeshRenderer>(true))
                        renderer.shadowCastingMode=ShadowCastingMode.Off;
                }
                if(cargo) cargo.gameObject.SetActive(job!=null);
                if(Visible && Current!=Tool.Tripod) items[(int)Current].gameObject.SetActive(true);
                if(Current==Tool.Tripod && folded==null)
                {
                    folded=new GroundDrill(mount);
                    var carriedTurn=Quaternion.Inverse(FreightCase.Glove)*GroundKit.DrillCarried;
                    folded.Root.SetLocalPositionAndRotation(-(carriedTurn*GroundKit.DrillGrip().At),carriedTurn);
                }
                if(folded!=null) folded.Root.gameObject.SetActive(Current==Tool.Tripod);
            }
            BoxLamp(job,dt);
            wipe.Tick(spare && !Touch.Active,Current,dt);
            Touch.Tick(dt);
            bool used=Visible || job!=null || laden || wipe.Side>0 || Touch.Side>0;
            if(mount.gameObject.activeSelf!=used) mount.gameObject.SetActive(used);
            if(cable)
            {
                mount.SetPositionAndRotation(plug.position,plug.rotation);
                mount.localScale=Vector3.one*plugScale;
                if(!cableGrip) cableGrip=ToolGrip.MakeGlove(Glove.Shape.Rope);
                hand.Wear(cableGrip);
                hand.Pose(1,1,1,placed:true);
                return;
            }
            if(control) { game.HoldCrane(mount,hand,dt); return; }
            if(job!=null) { Carry(job,dt); return; }
            if(!Visible) return;
            if(Current is Tool.Tripod or Tool.OilPump) { Carry(null,dt); return; }
            if(Current==Tool.Mover) { Move(dt); return; }
            if(Current==Tool.Canister) { can.Tick(dt); return; }
            // The wheel of parts is in front, and the hand makes room for it.
            lift=MoveTowards(lift,kit.Function==Tool.Builder && game.Build.Wheel.Seen>0?0:1,dt*game.HandSpeed/.19f);
            float raised=SmoothStep(0,1,lift);
            if(drawing) raised*=Rise(change);
            float arm=lowering?SmoothStep(0,1,change):1;
            if(Current==Tool.Grip)
            {
                var mode=(ClawMode)kit.Mode;
                var rig=ChangeClaw(mode,dt);
                var at=game.Cutter.Place;
                rig.Tint(CrashPlume.Lit(CrashPlume.Tint(OceanWorld.World,at.x,at.y,0)));
                HoldClaw(raised,dt,arm);
                Mine(rig,game.Paused?0:dt);
                Letters();
                ReadClaw(clawPanel,mode);
                return;
            }
            var cam=game.eyes;
            var eye=cam.transform;
            bool building=Current==Tool.Builder && game.Seat==Expedition.Station.Walking;
            float half=Tan(cam.fieldOfView*Deg2Rad*.5f);
            // A wide lens cannot enlarge the working glove past the sleeve ring.
            if(building) half=Min(half,.625f);
            float view=InverseLerp(.249f,.625f,half);
            float scale=Min(half/.453f,half*cam.aspect/.73f)*Lerp(1,.845f,view);
            bool detector=Current is Tool.Detector or Tool.Builder;
            // The arms ride on the ribs, and tired lungs lift them further.
            float breath=game.Visor.Lungs.Swell;
            // As the lens zooms, keep the glass below the sightline and
            // leave room for the animal to move across the reticle.
            float side=Min(Lerp(detector?.253f:.277f,.246f,view),.52f/cam.aspect);
            float depth=detector?Lerp(.407f,.385f,view):.385f;
            float drop=detector?Lerp(.43f,.316f,view):.316f;
            // Hold spare air farther out and below the ship marker, with room for the glove.
            if(Current==Tool.Cartridge)
            {
                side=Min(side,.211f);
                depth=.49f;
                drop=.41f;
            }
            // Looking at the ground brings a fixed grip back into the shoulder.
            // Reach past the chest and tip the display back towards the wearer.
            // The parts wheel moves the hand to the side as the view tips down.
            float down=building?Clamp01(-Vector3.Dot(eye.forward,game.Feet.Stance*Vector3.up)):0;
            depth+=.145f*down;
            // Only the parts wheel takes the Builder sideways when looking down.
            float aside=down*(1-SmoothStep(0,1,lift));
            float lower=(Current==Tool.Builder?1.35f:.86f)*(1-raised);
            var center=new Vector3(2*depth*half*cam.aspect*side+down*.025f+.30f*aside,
                depth*half*(-drop+.011f*(breath-.5f)-lower+(Current==Tool.Builder?1.35f:0)*aside)+.09f*down,depth);
            var turn=Quaternion.LookRotation(center,Vector3.up)*
                Quaternion.Euler(-5-22*down,(detector?-4:-23)-24*down,1.1f*(breath-.5f)-16*(1-raised));
            if(Current==Tool.Cartridge) turn*=Quaternion.Euler(0,0,23);
            if(Current==Tool.Foam)
            {
                // It points ahead, and the valve shakes the whole arm.
                float t=Time.time, shake=game.Foam.Force;
                turn=Quaternion.LookRotation(center,Vector3.up)*Quaternion.Euler(-2-1.4f*shake+shake*(PerlinNoise(t*23,1)-.5f)*1.7f,-27+shake*(PerlinNoise(t*19,5)-.5f)*1.5f,2-14*(1-raised));
                center+=new Vector3(0,0,-.012f*shake)+new Vector3(PerlinNoise(t*27,2)-.5f,PerlinNoise(t*25,8)-.5f,0)*(.0035f*shake);
            }
            center+=(Vector3)game.Tremor*.009f;
            var pivot=detector?ScreenCenter:new Vector3(0,.125f,0);

            // Pulling the lamp straight back towards the shoulder folds the
            // wrist past a right angle. Keep the multi-tool grip at the boots.
            if(Current==Tool.Lamp)
            {
                float steep=SmoothStep(0,1,InverseLerp(.25f,.85f,-Vector3.Dot(eye.forward,game.Feet.Stance*Vector3.up)));
                var pose=InstrumentPose(raised,0);
                center=Vector3.Lerp(center,pose.grip+pose.turn*pivot*pose.scale,steep);
                turn=Quaternion.Slerp(turn,pose.turn,steep);
                scale=Lerp(scale,pose.scale,steep);
            }

            // Slide back along the same viewing ray near a wall. Screen and
            // hand move together. No overlay pass or forced depth override.
            if(Current is Tool.Lamp or Tool.Kit or Tool.Fitting or Tool.Box)
            {
                var bounds=meshes[(int)Current].bounds;
                Retract(eye,center,turn,bounds.extents,pivot-bounds.center,scale,dt);
            }
            else
            {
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
            }
            mount.localScale=Vector3.one*(scale*clearance);
            mount.localRotation=turn;
            mount.localPosition=(center-turn*pivot*scale)*clearance;
            // In the socket on the wall, with the hand still on it.
            bool docked=Current==Tool.Foam & game.Foam.Filler.Dock(out var berth,out float held);
            if(docked)
            {
                mount.GetPositionAndRotation(out var from,out var tilt);
                mount.SetPositionAndRotation(Vector3.Lerp(from,berth.position,held),Quaternion.Slerp(tilt,berth.rotation,held));
                mount.localScale=Vector3.one*Lerp(scale*clearance,1,held);
            }
            if(Inventory.NeedsStrap(Current))
            {
                var grip=mount.localPosition;
                MeetHandle(ref grip,ref turn);
                mount.localPosition=grip;
                mount.localRotation=turn;
            }
            if(Current==Tool.Lamp) hand.Instrument(arm,scale,false,lowering);
            else hand.Pose((int)Current,raised,scale,0,docked);
            if(Current==Tool.Lamp)
            {
                SetLamp(beam,kit.LampOn);
                if(beam.enabled) Dim(dt);
            }
            if(Current is Tool.Monocular or Tool.Kit or Tool.Lamp or Tool.FoamCharge) return;
            Letters();
            if(Current==Tool.Detector) Draw(kit.Scanner);
            else if(Current==Tool.Builder) Draw(card,game.Build);
            else if(Current==Tool.Foam) Sight(game.Foam.Level);
            else
            {
                gauge.Text(0,9,"OXYGEN",6,White,true);
                gauge.Text(0,-1,$"{Mathf.CeilToInt(game.AirTime(kit.Reserve))} s",8,Cyan,true);
                gauge.Bar(-14,-9,28,2,Grid);
                gauge.Bar(-14,-9,(float)(kit.Reserve/Items.Bottle*28),2,Cyan);
                gauge.Present();
            }
        }

        void Letters()
        {
            var type=game.avionics.Typeface;
            type.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789°³ /.%,-",64);
            ink.mainTexture=type.material.mainTexture;
        }

        static void Fill(Panel glass,float level)
        {
            glass.Text(0,17,$"{20*level:0.0} L",14,White,true);
            glass.Bar(-45,-9,90,9,Grid);
            if(level>0) glass.Bar(-45,-9,90*level,9,Amber);
            for(int i=1;i<4;i++) glass.Bar(-45+22.5f*i,-9,1,9,CabinLight.Hull);
            glass.Present();
        }

        // The same glass on a canister that stands somewhere, and what fills it.
        internal System.Action<float> Glazed(Transform can)
        {
            var t=Child(can,"Oil sight glass");
            t.gameObject.layer=can.gameObject.layer;
            t.SetLocalPositionAndRotation(OilCan.Glass.position,OilCan.Glass.rotation);
            var glass=new Panel(t,game.avionics.Typeface,ink);
            return level => { Letters(); Fill(glass,level); };
        }

        // A window in the can. The foam stands behind it and a float rides on top, no light in it.
        static readonly Vector3 SightFoot=new(0,.095f,-.045f);
        readonly Mesh column,cork;
        readonly Material[] blue,orange;
        readonly System.Action<float?> Sight;

        internal System.Action<float?> FoamWindow(Transform gun)
        {
            Transform Behind(string name,Mesh mesh,Material[] paints)
            {
                var t=Child(gun,name);
                t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
                var r=t.gameObject.AddComponent<MeshRenderer>();
                r.sharedMaterials=paints;
                r.shadowCastingMode=ShadowCastingMode.Off;
                return t;
            }
            var fill=Behind("Foam left",column,blue);
            fill.localPosition=SightFoot;
            var buoy=Behind("Foam float",cork,orange);
            return reading =>
            {
                if(fill.gameObject.activeSelf!=reading.HasValue)
                {
                    fill.gameObject.SetActive(reading.HasValue);
                    buoy.gameObject.SetActive(reading.HasValue);
                }
                if(reading is float level)
                {
                    fill.localScale=new(1,Max(.001f,level),1);
                    buoy.localPosition=SightFoot+Vector3.up*Clamp(.042f*level,.0013f,.0407f);
                }
            };
        }

        // Old foam that nobody wipes off.
        static Mesh Stain(Transform can)
        {
            var clump=new FoamClump { At=new Vector3(1,2,3), Scale=.3f };
            void Lump(float x,float y,float z,float r) => clump.Add(new Vector3(x,y,z)*.001f,r*.001f);
            // A little crust under the soft tip, and one run down the can. The orange nozzle stays clean.
            Lump(5,177,166,4); Lump(-3,175,164,4); Lump(1,174,159,4);
            Lump(-27,160,30,6); Lump(-31,151,30,6); Lump(-33,141,29,5); Lump(-34,132,28,4);
            clump.Rest();
            var mesh=clump.Detach();
            var t=Child(can,"Old foam");
            t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial=FoamYard.Material;
            r.shadowCastingMode=ShadowCastingMode.Off;
            var block=new MaterialPropertyBlock();
            FoamYard.Colour(block,FoamYard.Usual);
            block.SetFloat("_Age",.33f);
            block.SetFloat("_Wet",0);
            block.SetFloat("_Room",.6f);
            block.SetFloat("_Seed",2);
            r.SetPropertyBlock(block);
            return mesh;
        }

        // Two hands and eight kilograms. It hangs lower than the instruments, leans
        // into its work and shivers a little while earth runs through it.
        float strain, recoil;
        void Move(float dt)
        {
            lift=MoveTowards(lift,1,dt*game.HandSpeed/.34f);
            float raised=SmoothStep(0,1,lift);
            var doing=game.Cutter.Doing;
            strain=MoveTowards(strain,doing==GroundTool.Work.None?0:1,dt*5);
            recoil=Lerp(recoil,doing switch { GroundTool.Work.None=>0, GroundTool.Work.Give=>-1, _=>1 },1-Exp(-7*dt));
            var cam=game.eyes;
            float half=Tan(cam.fieldOfView*Deg2Rad*.5f), span=Min(half/.5f,half*cam.aspect/.86f), scale=.92f*Min(1,.82f*span+.1f);
            float sway=SmoothStep(0,1,game.Feet.Gait), phase=game.Feet.StridePhase*PI, breath=game.Visor.Lungs.Swell-.5f, give=game.Settings.Motion;
            float shiver=strain*give*(.0011f+.0014f*game.Cutter.Hard);
            var grip=new Vector3(Min(.235f,.205f*span),half*(-.44f-.75f*(1-raised)+.011f*breath+.014f*sway*Sin(2*phase)),.40f+.016f*recoil);
            grip+=(Vector3)game.Tremor*.009f;
            grip+=new Vector3(PerlinNoise1D(Time.time*31)-.5f,PerlinNoise1D(Time.time*37+9)-.5f,PerlinNoise1D(Time.time*29+4)-.5f)*(2*shiver);
            var heave=game.Feet.Heave;
            grip+=new Vector3(heave.x-.5f*game.Feet.Trail,-.4f*heave.magnitude,.8f*heave.z)*(.04f*give);
            // Show the supporting wrist to the left of the canister.
            var turn=Quaternion.Euler(-7+34*(1-raised)+1.6f*recoil+6*give*heave.z,-28-5*(1-raised)-5*give*game.Feet.Trail,2*sway*Cos(phase)-6*give*heave.x+7*(1-raised));
            clearance=Retract(cam.transform,grip,turn,new Vector3(.05f,.05f,.17f),new Vector3(0,-.10f,-.17f),scale,dt);
            float close=Max(.62f,clearance);
            mount.localPosition=grip*close;
            mount.localScale=Vector3.one*(scale*close);
            mount.localRotation=turn;
            var left=cells.Left();
            left.Lent=true;
            left.Bring(game.transform,mount.TransformPoint(MoverRig.Fore),mount.rotation*MoverRig.Hold,raised,.35f,scale*close);
            // The farther hand sets the reach. Follow its slide towards the eye
            // with the whole tool so neither glove leaves its handle.
            mount.localScale=left.Mount.localScale;
            mount.localPosition=grip*(mount.localScale.x/scale);
            hand.Pose((int)Tool.Mover,raised,scale,placed:true);
            mover.Tick(game.Cutter.Doing,game.Cutter.Level,game.Cutter.Tint,dt,game.Cutter.DigProgress,game.Cutter.HeatGlow);
        }

        // The builder's own small screen: a check or a cross for the place, and beside it
        // the part with what it takes.
        void Draw(Panel p,HomeBuild build)
        {
            bool no=build.Aimed && build.Why!=HomeRefusal.None;
            bool room=build.Kind==HomeWheel.Room, sized=room && build.Aimed && !no;
            Reading=build.DrawingSurvey?build.SurveySize:HomeWheel.Name(build.Kind);
            void Title()
            {
                p.Text(-47,20,Reading.ToUpperInvariant(),10,White,false,94);
                p.Bar(-47,14,94,.5f,Grid);
            }
            if(build.Active && (build.RemovalProgress>0 || build.Shutting))
            {
                bool removing=build.RemovalProgress>0;
                Title();
                p.Text(-47,-1,removing?"REMOVING":$"{build.FramesLeft} LEFT",11,White);
                if(removing)
                {
                    p.Bar(-47,-18,94,7,Grid);
                    p.Bar(-47,-18,94*build.RemovalProgress,7,Amber);
                }
                p.Present();
                return;
            }
            if(!game.Outside || game.InOrbit || build.DrawingSurvey)
            {
                Title();
                if(game.InOrbit || !game.Outside) p.Text(-47,-1,game.InOrbit?"LAND FIRST":"STEP OUTSIDE TO BUILD",9,Cyan,false,94);
                else p.Text(-47,-1,game.Creative?"FREE":$"{build.SurveyKg:N0} kg",9,Cyan);
                if(game.Creative) { p.Text(-47,-17,"CREATIVE",8,Cyan); p.Present(); return; }
                p.Text(-47,-17,"BLOCKS",6.4f,Cyan);
                if(!game.Settings.hud || !build.Active) p.Text(-14,-18,$"{build.Stock:0}",9,White);
                p.Bar(-47,-25,94,2,Grid);
                p.Bar(-47,-25,94*Clamp01(build.Stock/(float)HomeLedger.Issued),2,Cyan);
                p.Present();
                return;
            }
            Mark(p,new(-25.5f,0),build.Aimed,no);
            var cost=sized?build.Whole:room?default:build.Aimed?build.Price:HomeCost.Of(build.Kind);
            string plain=game.Creative?"FREE":build.Kind==HomeKind.Pad?$"{PadWork.Plates} crates{build.Minutes}":
                HomeShape.Fitted(build.Kind)?$"{HomeShape.Kg(build.Kind)} kg":room && !sized?"":cost.Kg==0?"0 blocks":null;
            int lines=plain!=null?plain.Length>0?1:0:
                (cost.Blocks>0?1:0)+(cost.Steel>0?1:0)+(cost.Glass>0?1:0);
            const float middle=23, wide=46, row=13;
            float y=lines*row*.5f-3.5f;
            p.Text(middle,y+1.5f,sized?$"ROOM {build.Size.w} x {build.Size.d}":Reading.ToUpperInvariant(),11,White,true,wide);
            // What there is too little of stands out in the list.
            void Line(string text,bool scarce)
            {
                y-=row;
                p.Text(middle,y,text,9.5f,scarce?Amber:White,true,wide);
            }
            if(plain!=null) { if(lines>0) Line(plain,false); }
            else
            {
                var lacks=build.Aimed?cost.Beyond(new HomeCost(build.Stock)+build.Bars):default;
                if(cost.Blocks>0) Line($"{cost.Blocks:N0} blocks",lacks.Blocks>0);
                if(cost.Steel>0) Line($"{cost.Steel:N0} steel",lacks.Steel>0);
                if(cost.Glass>0) Line($"{cost.Glass:N0} glass",lacks.Glass>0);
            }
            p.Present();
        }

        static readonly string SweepRange=$"{HandheldScanner.Range:0} m";
        static readonly string SweepLabel="SWEEP "+SweepRange;
        // Shape tells it as well as colour: a check, a cross, or a faint ring without a place.
        static void Mark(Panel p,Vector2 at,bool aimed,bool no)
        {
            const float radius=20, stroke=3.6f;
            var tint=!aimed?Grid:no?Amber:Cyan;
            p.Circle(at,radius,1.6f,tint);
            if(!aimed) p.Text(at.x,at.y-3.5f,"AIM",10,Cyan,true,30);
            else if(no)
            {
                const float arm=8.5f;
                p.Line(at+new Vector2(-arm,-arm),at+new Vector2(arm,arm),stroke,tint);
                p.Line(at+new Vector2(-arm,arm),at+new Vector2(arm,-arm),stroke,tint);
            }
            else
            {
                Vector2 left=at+new Vector2(-12,0), foot=at+new Vector2(-4,-8), tip=at+new Vector2(13,9);
                // The short stroke runs on by half a width and fills the corner.
                p.Line(left,foot+(foot-left).normalized*(stroke*.5f),stroke,tint);
                p.Line(foot,tip,stroke,tint);
            }
        }

        void Draw(HandheldScanner scan)
        {
            var p=display;
            var fix=scan.Focus>=0?scan[scan.Focus]:default;
            Reading=scan.Aiming?scan.Name:fix.Name;
            bool identified=scan.Aiming && Reading!=null;
            bool sweep=!identified && scan.Notice==null;
            bool reflections=game.Settings.reflections;
            float sun=InverseLerp(-.1f,.3f,game.Sun.Direction.y);
            float light=Lerp(.55f,1,sun);
            var center=new Vector2(-50,-4);
            const float radius=30;
            static Vector2 Axis(float angle) => new(Sin(angle*Deg2Rad),Cos(angle*Deg2Rad));

            int rear=p.VertexCount;
            p.Bar(-87,0,174,89,CabinLight.Alpha(CabinLight.Hull,.58f));
            if(sweep)
            {
                p.Circle(center,radius*.5f,.55f,Grid);
                if(reflections && scan.Operating)
                    p.Circle(center,radius*.5f,radius,CabinLight.Alpha(Cyan,.13f*light),42,scan.Bearing-42);
                p.Line(center,center+Axis(scan.Bearing)*radius,.85f,Cyan);
                for(int i=0;i<scan.Count;i++)
                {
                    // Draw the focused fix last when the herd is tightly grouped.
                    int slot=(scan.Focus+i+1)%scan.Count;
                    var track=scan[slot];
                    var pos=center+Axis(track.Bearing)*(radius*track.Range/HandheldScanner.Range);
                    p.Circle(pos,.84f,1.68f,track.Animal?.Predator==true?CabinLight.Flare:Cyan);
                    if(!scan.Aiming && slot==scan.Focus) p.Circle(pos,3.1f,.68f,White);
                }
            }
            else if(scan.State==HandheldScanner.Verdict.Steady)
            {
                p.Bar(-60,-20,120,4,Grid);
                p.Bar(-60,-20,120*scan.Steadiness,4,Cyan);
            }
            else if(identified && scan.Assay is float grade && !scan.Leached)
            {
                p.Bar(-36,-33,118,5,Grid);
                p.Bar(-36,-33,118*Clamp01(grade),5,Amber);
            }
            // Retraction scales the tool, including the clearance behind the ink.
            p.Recess(rear,.0018f*p.Mount.lossyScale.z);
            if(reflections)
            {
                var eye=p.Mount.InverseTransformPoint(game.eyes.transform.position);
                float x=Clamp(eye.x/Max(.1f,-eye.z)*80,-54,54);
                p.Line(new(x-19,40),new(x+19,-40),20,CabinLight.Alpha(CabinLight.Rain,.012f+.028f*sun));
            }
            p.Bar(-83,30,166,.6f,Grid);
            if(scan.Operating)
            {
                var edge=scan.State switch {
                    HandheldScanner.Verdict.Blocked or HandheldScanner.Verdict.TooFar=>Amber,
                    _ when scan.Animal?.Predator==true=>CabinLight.Flare,
                    _=>Cyan
                };
                if(reflections) p.Bar(-83,30,64,3,CabinLight.Alpha(edge,.13f*light));
                p.Bar(-83,30,64,1,CabinLight.Alpha(edge,light));
            }
            if(!sweep)
            {
                if(identified) Specimen(p,scan);
                else Unread(p,scan);
                p.Present();
                return;
            }
            p.Text(-82,35,scan.Aiming?"FIELD ID":"LIFE SCAN",8,Cyan);
            p.Text(-12,35,scan.Count==1?"1 FIX":$"{scan.Count} FIXES",7.8f,White,false,scan.Aiming?34:51);
            if(scan.Aiming) p.Text(26,35,SweepLabel,7.8f,White,false,57);
            else p.Text(57,35,SweepRange,7.8f,White,false,26);
            p.Circle(center,radius,.75f,CabinLight.Alpha(Cyan,.65f*light));
            for(int i=0;i<24;i++)
            {
                var dir=Axis(i*15);
                p.Line(center+dir*radius,center+dir*(i%6==0?26:28.5f),.55f,i%6==0?Cyan:Grid);
            }
            p.Circle(center,.58f,1.16f,White);
            if(Reading!=null)
            {
                var accent=fix.Animal?.Predator==true?CabinLight.Flare:Cyan;
                p.Text(-12,10,Reading,12.5f,accent,false,95);
                p.Text(-12,-5,fix.Activity,9.8f,White,false,95);
                p.Text(-12,-26,$"{fix.Range:0.0} m",17,White,false,48,true);
                float angle=Mathf.DeltaAngle(0,fix.Bearing);
                p.Text(41,-26,$"{angle:R 000;L 000;000}°",10,CabinLight.Rain,false,42);
            }
            else
            {
                p.Text(-12,4,scan.Aiming?"AIM AT SPECIMEN":"SEARCHING",10,White,false,95);
                p.Text(-12,-14,scan.Aiming?"No match":"No contacts",9,Cyan);
            }
            p.Present();
        }

        static void Unread(Panel p,HandheldScanner scan)
        {
            p.Text(-82,35,"FIELD ID",8.4f,Cyan,false,66);
            p.Text(63,35,$"{scan.Away:0} m",8.4f,White,true,38);
            bool steady=scan.State==HandheldScanner.Verdict.Steady;
            p.Text(0,2,scan.Notice,22,steady?Cyan:Amber,true,158);
            if(!steady) p.Text(0,-22,scan.Reason,11,White,true,158);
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
                if(scan.Assay.HasValue)
                {
                    DepositSigns.Plot(p,new Vector2(-74,12),7,2,accent,PlaceKind.Ore,name);
                    p.Text(-62,12,DepositSigns.Label(name),14,White,false,144);
                }
                else p.Text(-82,12,name,14,White,false,164);
            }
            // Far off, the lower half holds what little can be made out.
            void Faint(string seen,Color accent)
            {
                p.Bar(-82,-9,164,.7f,Grid);
                if(seen!=null) p.Text(-82,-22,seen,10,accent,false,164);
                p.Text(-82,-37,$"{100*scan.Certainty:0}% certain",9.3f,White,false,164);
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
                    FloraRole.Cushion=>"Cushion", FloraRole.PeatFormer=>"Peat former", _=>"Decomposer"
                };
                string variety=fungus?scan.Name+" / "+scan.Detail:scan.Detail;
                Title(fungus?"FUNGUS":"FLORA",scan.Detailed>0?stage:"",variety,Cyan);
                if(scan.Detailed<2) { Faint(scan.Detailed>0?role:null,Cyan); return; }
                p.Text(-82,-2,role,10,Cyan,false,71);
                string mutation=plant.Mutation switch {
                    FloraMutation.Pale=>"Pale mutation", FloraMutation.Dwarf=>"Dwarf mutation",
                    FloraMutation.Broad=>fungus?"Broad-cap mutation":"Broad-leaf mutation", _=>null
                };
                if(mutation!=null) p.Text(-5,-2,mutation,9,Amber,false,87);
                else if(scan.Ripeness>=0)
                    p.Text(-5,-2,scan.Ripeness>.9f?"1/8 ripe":scan.Ripeness>.06f?"Ripening":"Green fruit",9,Amber,false,87);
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
                var accent=animal.Predator?CabinLight.Flare:Cyan;
                Title(animal.Predator?"CARNIVORE":"HERBIVORE",scan.Detailed>0?animal.Stage:"",scan.Name,accent);
                if(scan.Detailed<2) { Faint(scan.Detailed>0?scan.Detail:null,accent); return; }
                p.Text(-82,-2,animal.Role,9.5f,accent,false,92);
                p.Text(53,-2,$"{animal.Years:0.0} yr",9,White,true,58);
                p.Bar(-82,-9,164,.7f,Grid);
                p.Text(-82,-22,animal.Diet,9.3f,White,false,164);
                p.Text(-82,-37,scan.Detail,10,accent,false,164);
            }
            else if(scan.MarineDepth is float depth)
            {
                Title("MARINE",scan.Detailed==0?"":scan.MarineJuvenile?"JUVENILE":"ADULT",scan.Name,Cyan);
                if(scan.Detailed<2) { Faint(scan.Detailed>0?scan.Detail:null,Cyan); return; }
                p.Text(-82,-6,scan.Detail,10,Cyan,false,164);
                p.Bar(-82,-14,164,.7f,Grid);
                p.Text(-82,-33,$"DEPTH   {depth:0.0} m",11,White,false,164);
            }
            else if(scan.Leached)
            {
                Title("MINERAL","ALTERED",scan.Name,Amber);
                p.Text(-82,-6,scan.Detail,10,Cyan,false,164);
                p.Bar(-82,-14,164,.7f,Grid);
            }
            else if(scan.Assay is float grade)
            {
                Title("MINERAL",grade<.05f?"BARREN":grade<.22f?"TRACE":grade<.42f?"POOR":grade<.68f?"GOOD":"RICH",DepositSigns.Label(scan.Name),Amber);
                p.Text(-82,-6,scan.Detail,10,Cyan,false,164);
                p.Bar(-82,-14,164,.7f,Grid);
                p.Text(-82,-33,"GRADE",9,White,false,40);
            }
            else
            {
                Title(scan.Family,"",scan.Name,Cyan);
                p.Text(-82,-7,scan.Detail,11,Cyan,false,164);
            }
        }

        const int Rubber=0,Alloy=1,Pale=2,AmberSeal=3,Steel=4,Glass=5,Blue=6,Lens=7,Laminate=8,Shine=9,Slate=10,Fawn=11,Rust=12,FoamBlue=13;

        sealed partial class Casting : FreightCasting
        {
            static readonly Quaternion Vertical=Quaternion.Euler(-90,0,0);

            public void Build(Tool tool,Transform root,Material[] finishes,out Mesh mesh)
            {
                // Nobody holds a box or a can up like a tool.
                if(tool==Tool.Tripod) DrillHead();
                else if(tool is Tool.Box or Tool.Satellite) OreCrate();
                else if(tool!=Tool.Canister)
                {
                    Body(Rubber,new(0,0,0),34,43,112,14,4,Vertical);
                    Body(Alloy,new(0,-56,0),37,47,7,13,2,Vertical);
                    Body(Alloy,new(0,55,0),40,50,12,15,3,Vertical);
                    Body(AmberSeal,new(0,60,0),39,49,3,14,1,Vertical);
                }
                switch(tool)
                {
                    case Tool.Detector: Receiver(); break;
                    case Tool.Monocular: Scope(); break;
                    case Tool.Cartridge: Flask(); break;
                    case Tool.Canister: Canister(); break;
                    case Tool.Builder: Driver(); break;
                    case Tool.Kit or Tool.Fitting: Bundle(); break;
                    case Tool.Foam: Sprayer(); break;
                    case Tool.Mover: Mover(); break;
                    case Tool.Lamp: Lantern(); break;
                    case Tool.FoamCharge: Refill(); break;
                    case Tool.CabinSuit: Garment(Slate,.78f); break;
                    case Tool.FieldSuit: Garment(Fawn,.92f); break;
                    case Tool.ColdSuit: Garment(Rust,1.12f); break;
                }
                mesh=Finish(root.name+" housing",finishes,out var palette);
                root.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=root.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterials=palette;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
            }

            // A suit rolled into a bag of its own cloth, strapped twice.
            void Garment(int cloth,float fat)
            {
                float w=214*fat, l=128*fat;
                for(int i=0;i<5;i++)
                {
                    float at=(i-2)*62f, waist=1-.035f*(i-2)*(i-2);
                    Body(cloth,new(0,-46+at,0),w*waist,l*waist,70,54*fat,24,Vertical);
                }
                for(int h=-1;h<=1;h+=2)
                {
                    Body(Rubber,new(0,-46+h*84,0),(w+7)*.97f,(l+7)*.97f,26,56*fat,2,Vertical);
                    Body(Steel,new(34,-46+h*84,-l*.5f-3),42,34,7,6,2);
                    Body(Rubber,new(34,-46+h*84,-l*.5f-7),24,14,4,3,1);
                }
                Body(Alloy,new(0,118,0),104,46,14,20,5,Vertical);
                Body(Rubber,new(0,146,0),92,22,16,9,5);
                for(int s=-1;s<=1;s+=2) Body(Rubber,new(s*42,130,0),14,44,18,6,4);
                Body(AmberSeal,new(-52*fat,-46,-l*.5f-1),38,30,4,5,1.4f);
            }
        }
    }
}

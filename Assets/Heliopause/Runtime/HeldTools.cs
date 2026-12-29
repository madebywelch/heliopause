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
            (game.Pack.KitInHand || game.Cells.Held!=null || game.Freight?.CarriedBy(game.FreightPeer)!=null);
        readonly ToolGrip hand;
        Transform cargo;
        public bool Carrying => cargo && cargo.gameObject.activeSelf;
        readonly Transform[] items=new Transform[Stuff.Range];
        readonly Mesh[] meshes=new Mesh[Stuff.Range];
        readonly Material[] finishes=new Material[13];
        readonly Material ink;
        readonly Texture2D[] portraits=new Texture2D[Stuff.Range];
        readonly Task<Color32[]>[] drawings=new Task<Color32[]>[Stuff.Range];
        // Parts of a home for the builder's wheel.
        readonly System.Collections.Generic.Dictionary<HomeKind,Texture2D> sketches=new();
        readonly System.Collections.Generic.Dictionary<HomeKind,Task<Color32[]>> sketching=new();
        int sketched=-1;
        readonly Panel display,gauge,card,sight;
        readonly RaycastHit[] hits=new RaycastHit[12];
        readonly CharacterController player;
        float lift,clearance=1;
        bool hauling;
        readonly CellHands cells;
        MoverRig mover;
        // Where the earth goes in and out, while the earth mover is in hand.
        internal Transform Nozzle => Current==Tool.Mover && mount.gameObject.activeSelf?mover?.Mouth:null;
        readonly VisorWipe wipe;
        internal readonly TouchHand Touch;
        internal void StopWipe() => wipe.End();
        static readonly Vector3 ScreenCenter=new(0,.124f,-.034f);
        static readonly Color White=CabinLight.Porcelain,Cyan=CabinLight.Sounding,
            Grid=CabinLight.Rule,Amber=CabinLight.Cabin;
        public Tool Current {get;private set;}
        public bool Visible => Current!=Tool.None;
        internal bool Burdened => cells.Carrying;
        public Transform Screen => display.Mount;
        public string Reading {get;private set;}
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
            Finish(Slate,"Cabin suit cloth",0x4a5860,0,.16f);
            Finish(Fawn,"Field suit cloth",0x7c776b,0,.16f);
            Finish(Rust,"Cold suit cloth",0x96481e,0,.16f);
            var builder=new Casting();
            for(int i=1;i<items.Length;i++)
            {
                var tool=(Tool)i;
                if(!Items.Known(tool)) continue;
                if(Stuff.Loose(tool)) { Ware(tool); continue; }
                var root=items[i]=Child(mount,tool.ToString());
                builder.Build(tool,root,finishes,out meshes[i]);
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
            display=Face(Tool.Detector,ScreenCenter,"Field receiver");
            gauge=Face(Tool.Cartridge,new(0,.138f,-.0455f),"Remaining oxygen");
            card=Face(Tool.Builder,new(0,.136f,-.0565f),"Part in hand");
            sight=Face(Tool.Foam,new(0,.118f,-.0485f),"Foam left");
            spout=Child(items[(int)Tool.Foam],"Nozzle");
            spout.localPosition=new(0,.184f,.176f);
            stains=Stain(items[(int)Tool.Foam]);
        }

        // A remote instrument shares the casting but no local scanner readings.
        internal Transform Remote(Tool tool,Transform grip)
        {
            int index=(int)tool;
            var root=Child(grip,items[index].name);
            root.gameObject.AddComponent<MeshFilter>().sharedMesh=meshes[index];
            root.gameObject.AddComponent<MeshRenderer>().sharedMaterials=items[index].GetComponent<MeshRenderer>().sharedMaterials;
            if(tool==Tool.Lamp) Beam(root,false);
            return root;
        }

        public void Dispose()
        {
            back.Dispose();
            sedge?.Dispose();
            Touch.Dispose();
            wipe.Dispose();
            mover.Dispose();
            hand.Dispose();
            cells.Dispose();
            display.Dispose();
            gauge.Dispose();
            card.Dispose();
            sight.Dispose();
            if(stains) Object.Destroy(stains);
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

        public Texture2D Portrait(Tool tool)
        {
            int id=(int)tool;
            if(tool==Tool.None || portraits[id]) return portraits[id];
            var image=Stuff.Loose(tool)?Print(meshes[id].name,WareWidth,WareHeight,drawings[id].Result):Print(meshes[id].name,PortraitWidth,PortraitHeight,drawings[id].Result);
            drawings[id]=null;
            return portraits[id]=image;
        }

        static Texture2D Print(string name,int width,int height,Color32[] pixels)
        {
            var image=new Texture2D(width,height,TextureFormat.RGBA32,true) {name=name,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            image.SetPixels32(pixels);
            image.Apply(true,true);
            return image;
        }

        // One is read a frame and drawn on another thread, like the tools.
        internal Texture2D Sketch(HomeKind kind)
        {
            if(sketches.TryGetValue(kind,out var image)) return image;
            if(sketching.TryGetValue(kind,out var pending))
            {
                if(!pending.IsCompleted) return null;
                sketching.Remove(kind);
                return sketches[kind]=Print(HomeWheel.Name(kind),SketchWidth,SketchHeight,pending.Result);
            }
            if(sketched==Time.frameCount) return null;
            sketched=Time.frameCount;
            HomeParts.Load();
            if(kind is HomeWheel.Room or HomeKind.Steps or HomeKind.Pad or HomeKind.Charger)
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
            Tool.Kit=>Quaternion.Euler(-14,32,-8),
            Tool.Box=>Quaternion.Euler(-30,32,0),
            Tool.Mover=>Quaternion.Euler(-14,118,6),
            Tool.Lamp=>Quaternion.Euler(-14,150,6),
            _=>Quaternion.Euler(-19,30,-23)
        };

        // Each drawing takes a tenth of a second, which the first frame of the
        // belt used to pay for all three. Read the casting here and shade it on
        // another thread while the title is up.
        Task<Color32[]> Draw(Tool tool) => Draw(meshes[(int)tool],items[(int)tool].GetComponent<MeshRenderer>().sharedMaterials,Pose(tool),PortraitWidth,PortraitHeight,tool==Tool.Monocular);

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
            lift=MoveTowards(lift,1,dt/.24f);
            float raised=SmoothStep(0,1,lift);
            var grip=new Vector3(Min(.28f,.243f*span),
                half*(-.123f-.57f*(1-raised)+.016f*sway*Sin(2*phase)),.551f);
            // The arm gives where the weight wants to go on. The eye does not.
            float give=game.Settings.Motion;
            var heave=game.Feet.Heave;
            grip+=new Vector3(heave.x-.6f*game.Feet.Trail,-.4f*heave.magnitude,.8f*heave.z)*(.045f*give);
            var attitude=Quaternion.Euler(-7+7*give*heave.z,-16-6*give*game.Feet.Trail,2.5f*sway*Cos(phase)-7*give*heave.x);
            Retract(eye,grip,attitude,FreightCase.Size*.5f,FreightCase.Handle,scale,dt);
            grip*=clearance;
            MeetHandle(ref grip,ref attitude);
            mount.localPosition=grip;
            mount.localScale=Vector3.one*(scale*clearance);
            mount.localRotation=attitude*FreightCase.Glove;
            hand.Pose(1,raised,scale);
            FreightCase.Condition(cargo,job);
        }

        public void Tick(float dt)
        {
            // Hand over one finished drawing a frame, normally behind the title.
            for(int i=1;i<drawings.Length;i++)
                if(drawings[i]?.IsCompleted==true) { Portrait((Tool)i); break; }
            var kit=game.Pack;
            // Hands on the line, or on the rail, have put everything else away.
            bool line=game.Walk is { State:not Spacewalk.Phase.Aboard } walk && (walk.Clasp>0 || walk.Fasten>0);
            // On the hull the suit's own two gloves do the holding.
            bool strapped=game.Feet?.OnBack==true && game.Seat==Expedition.Station.Walking && !game.AtTitle;
            bool showing=strapped || back.Swing>0 && Inventory.OnFoot(game) && !kit.Open;
            var carried=showing ? game.Freight?.CarriedBy(game.FreightPeer) : null;
            if(strapped && back.Swing==0)
                back.From(game.Feet.Spine,Carrying ? cargo : Current==Tool.Kit ? items[(int)Tool.Kit] : cells.HeldCell);
            bool returning=!strapped && back.Swing>0;
            strapped|=back.Show(game,game.Feet?.LoadRig,carried,showing?game.Cells.Held:null,
                showing && kit.KitInHand,strapped,dt,game.Feet?.LadderGrip==true,true);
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
            var job=free?game.Freight?.CarriedBy(game.FreightPeer):null;
            // Whatever both hands are needed for comes first.
            bool spare=free && !line && job==null && !game.CraneInHand && game.Cells.Held==null && !game.Cells.Grasp(out _);
            if(!spare) wipe.End();
            bool laden=cells.Tick(free && job==null,dt,returning);
            bool planting=CarrySedge(spare && Touch.Side<=0,dt);
            if(planting) { wipe.End(); spare=false; laden=true; }
            laden|=line && !laden && job==null && cells.Line(game.Walk);
            // The control of the crane is no item, and it fills the right hand.
            bool control=game.CraneInHand && free && !laden && job==null;
            laden|=control;
            var desired=!strapped && Inventory.Handy(game) && !kit.Open && game.Walk?.Gripping!=true && job==null && !laden && !kit.Scoped?kit.Held:Tool.None;
            // The glove comes down from the visor before it takes a tool.
            if(wipe.Active && desired!=Current && desired!=Tool.None)
            {
                wipe.Drop();
                if(wipe.Side>0) desired=Current;
            }
            if(Touch.Side>0 && (desired!=Tool.None || laden || job!=null)) Touch.End();
            if(desired!=Tool.Mover && Current==Tool.Mover) cells.Left().Lent=false;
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
                if(Visible) items[(int)Current].gameObject.SetActive(true);
            }
            wipe.Tick(spare && !Touch.Active,Current,dt);
            Touch.Tick(dt);
            bool used=Visible || job!=null || laden || wipe.Side>0 || Touch.Side>0;
            if(mount.gameObject.activeSelf!=used) mount.gameObject.SetActive(used);
            if(control) { game.HoldCrane(mount,hand,dt); return; }
            if(job!=null) { Carry(job,dt); return; }
            if(!Visible) return;
            if(Current==Tool.Mover) { Move(dt); return; }
            // The wheel of parts is in front, and the hand makes room for it.
            lift=MoveTowards(lift,Current==Tool.Builder && game.Build.Wheel.Seen>0?0:1,dt/.19f);
            float raised=SmoothStep(0,1,lift);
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
            // Looking at the ground brings a fixed grip back into the shoulder.
            // Reach past the chest and tip the display back towards the wearer.
            // The parts wheel moves the hand to the side as the view tips down.
            float down=building?Clamp01(-Vector3.Dot(eye.forward,game.Feet.Stance*Vector3.up)):0;
            depth+=.145f*down;
            float lower=(Current==Tool.Builder?1.35f:.86f)*(1-raised);
            var center=new Vector3(2*depth*half*cam.aspect*side+down*(.025f+.30f*(1-raised)),
                depth*half*(-drop+.011f*(breath-.5f)-lower*(1-down))+.09f*down,depth);
            var turn=Quaternion.LookRotation(center,Vector3.up)*
                Quaternion.Euler(-5-22*down,(detector?-4:-23)-24*down,1.1f*(breath-.5f)-16*(1-raised));
            if(Current==Tool.Foam)
            {
                // It points ahead, and the valve shakes the whole arm.
                float t=Time.time, shake=game.Foam.Force;
                turn=Quaternion.LookRotation(center,Vector3.up)*Quaternion.Euler(-2-1.4f*shake+shake*(PerlinNoise(t*23,1)-.5f)*1.7f,-27+shake*(PerlinNoise(t*19,5)-.5f)*1.5f,2-14*(1-raised));
                center+=new Vector3(0,0,-.012f*shake)+new Vector3(PerlinNoise(t*27,2)-.5f,PerlinNoise(t*25,8)-.5f,0)*(.0035f*shake);
            }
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
            // In the socket on the wall, with the hand still on it.
            bool docked=Current==Tool.Foam & game.Foam.Filler.Dock(out var berth,out float held);
            if(docked)
            {
                mount.GetPositionAndRotation(out var from,out var tilt);
                mount.SetPositionAndRotation(Vector3.Lerp(from,berth.position,held),Quaternion.Slerp(tilt,berth.rotation,held));
                mount.localScale=Vector3.one*Lerp(scale*clearance,1,held);
            }
            if(Current==Tool.Kit)
            {
                var grip=mount.localPosition;
                MeetHandle(ref grip,ref turn);
                mount.localPosition=grip;
                mount.localRotation=turn;
            }
            hand.Pose((int)Current,raised,scale,0,docked);
            if(Current==Tool.Lamp) Dim(dt);
            if(Current is Tool.Monocular or Tool.Kit or Tool.Lamp or Tool.FoamCharge) return;
            var type=game.avionics.Typeface;
            type.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789° /.%,-",64);
            ink.mainTexture=type.material.mainTexture;
            if(Current==Tool.Detector) Draw(kit.Scanner);
            else if(Current==Tool.Builder) Draw(game.Build);
            else if(Current==Tool.Foam) Sight(game.Foam.Level);
            else
            {
                gauge.Text(0,9,"OXYGEN",6,White,true);
                gauge.Text(0,-1,$"{kit.Reserve:0} s",8,Cyan,true);
                gauge.Bar(-14,-9,28,2,Grid);
                gauge.Bar(-14,-9,(float)(kit.Reserve/Items.Bottle*28),2,Cyan);
                gauge.Present();
            }
        }

        // A window in the can. One mark for each hole that is still in it.
        void Sight(float level)
        {
            sight.Bar(-4,0,8,48,Grid);
            if(level>.01f) sight.Bar(-4,-24+24*level,8,48*level,level<.17f?Amber:Cyan);
            for(int i=1;i<6;i++) sight.Bar(-4,-24+8*i,3,.6f,CabinLight.Hull);
            sight.Present();
        }

        // Old foam that nobody wipes off.
        static Mesh Stain(Transform can)
        {
            var clump=new FoamClump { At=new Vector3(1,2,3), Scale=.3f };
            void Lump(float x,float y,float z,float r) => clump.Add(new Vector3(x,y,z)*.001f,r*.001f);
            Lump(8,195,166,7); Lump(-7,175,170,8); Lump(10,178,160,7); Lump(-9,190,156,7); Lump(-3,168,163,7);
            Lump(1,160,160,5); Lump(2,151,159,4); Lump(9,195,140,6); Lump(-10,176,138,6); Lump(-4,171,146,6);
            Lump(-25,163,34,9); Lump(-30,150,33,8); Lump(-33,137,32,7); Lump(-34,125,31,5); Lump(-20,169,38,8); Lump(-12,174,46,7);
            Lump(-28,158,-22,8); Lump(-34,147,-23,6); Lump(-36,138,-23,5);
            Lump(25,99,30,8); Lump(30,108,27,6);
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
            lift=MoveTowards(lift,1,dt/.34f);
            float raised=SmoothStep(0,1,lift);
            var doing=game.Cutter.Doing;
            strain=MoveTowards(strain,doing==GroundTool.Work.None?0:1,dt*5);
            recoil=Lerp(recoil,doing switch { GroundTool.Work.None=>0, GroundTool.Work.Give=>-1, _=>1 },1-Exp(-7*dt));
            var cam=game.eyes;
            float half=Tan(cam.fieldOfView*Deg2Rad*.5f), span=Min(half/.5f,half*cam.aspect/.86f), scale=.92f*Min(1,.82f*span+.1f);
            float sway=SmoothStep(0,1,game.Feet.Gait), phase=game.Feet.StridePhase*PI, breath=game.Visor.Lungs.Swell-.5f, give=game.Settings.Motion;
            float shiver=strain*give*(.0011f+.0014f*game.Cutter.Hard);
            var grip=new Vector3(Min(.235f,.205f*span),half*(-.44f-.75f*(1-raised)+.011f*breath+.014f*sway*Sin(2*phase)),.40f+.016f*recoil);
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
            mover.Tick(game.Cutter.Doing,game.Cutter.Level,game.Cutter.Tint,dt);
        }

        // The builder's own small screen: the part, its weight and the stock.
        void Draw(HomeBuild build)
        {
            var p=card;
            bool no=build.Aimed && build.Why!=HomeRefusal.None;
            var tint=no?Amber:Cyan;
            bool room=build.Kind==HomeWheel.Room, sized=room && build.Aimed && !no;
            Reading=build.DrawingSurvey?build.SurveySize:HomeWheel.Name(build.Kind);
            p.Text(-47,20,sized?$"ROOM  {build.Size.w} x {build.Size.d}":Reading.ToUpperInvariant(),10,White,false,94);
            p.Bar(-47,14,94,.5f,Grid);
            if(!game.Outside || game.InOrbit) p.Text(-47,-1,game.InOrbit?"LAND FIRST":"USE OUTSIDE",9,Cyan);
            else if(build.DrawingSurvey) p.Text(-47,-1,$"{build.SurveyKg:N0} kg",9,tint);
            else
            {
                p.Text(-47,-1,sized?build.Whole.Brief:room?"":build.Kind==HomeKind.Pad?$"{PadWork.Plates} crates{build.Minutes}":HomeShape.Fitted(build.Kind)?$"{HomeShape.Kg(build.Kind)} kg":(build.Aimed?build.Price:HomeCost.Of(build.Kind)).Brief,9,sized && build.Scarce?Amber:tint);
                p.Text(33,-1,build.Kind==HomeKind.Pad?no?"NO":"":build.Aimed?no?"NO":"FITS":"AIM",9,tint,true,28);
            }
            p.Text(-47,-17,"STOCK",6.4f,Cyan);
            p.Text(-14,-18,$"{build.Stock:0} kg",9,build.Aimed && build.Cost>build.Stock?Amber:White);
            p.Bar(-47,-25,94,2,Grid);
            p.Bar(-47,-25,94*Clamp01(build.Stock/(float)HomeLedger.Issued),2,tint);
            p.Present();
        }

        void Draw(HandheldScanner scan)
        {
            var p=display;
            var fix=scan.Focus>=0?scan[scan.Focus]:default;
            Reading=scan.Aiming?scan.Name:fix.Name;
            if(scan.Aiming && Reading!=null)
            {
                Specimen(p,scan,game.Book?.Scan(scan)!=null);
                p.Present();
                return;
            }
            if(scan.Notice!=null)
            {
                Unread(p,scan);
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
                p.Circle(pos,.84f,1.68f,track.Animal?.Predator==true?CabinLight.Flare:Cyan);
                if(focus) p.Circle(pos,3.1f,.68f,White);
            }
            if(Reading!=null)
            {
                var accent=fix.Animal?.Predator==true?CabinLight.Flare:Cyan;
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

        static void Unread(Panel p,HandheldScanner scan)
        {
            p.Text(-82,35,"FIELD ID",8.4f,Cyan,false,66);
            p.Text(63,35,$"{scan.Away:0} m",8.4f,White,true,38);
            p.Bar(-82,30,164,.7f,Grid);
            bool steady=scan.State==HandheldScanner.Verdict.Steady;
            p.Text(0,2,scan.Notice,22,steady?Cyan:Amber,true,158);
            if(!steady) p.Text(0,-22,scan.Reason,11,White,true,158);
            else
            {
                p.Bar(-60,-20,120,4,Grid);
                p.Bar(-60,-20,120*scan.Steadiness,4,Cyan);
            }
        }

        // With a positive sightline the entire glass belongs to this one
        // specimen. The rotating sweep continues independently in the background.
        static void Specimen(Panel p,HandheldScanner scan,bool linked)
        {
            void Title(string family,string stage,string name,Color accent)
            {
                p.Text(-82,35,family,8.4f,accent,false,66);
                p.Text(10,35,stage,8.4f,White,true,51);
                p.Text(63,35,$"{scan.Distance:0.0} m",8.4f,White,true,38);
                p.Bar(-82,30,164,.7f,Grid);
                p.Text(-82,linked?17:12,name,14,White,false,164);
                if(linked) p.Text(-82,7,"F1   Almanac",8,Cyan,false,164);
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
                Title("MINERAL",grade<.05f?"BARREN":grade<.22f?"TRACE":grade<.42f?"POOR":grade<.68f?"GOOD":"RICH",scan.Name,Amber);
                p.Text(-82,-6,scan.Detail,10,Cyan,false,164);
                p.Bar(-82,-14,164,.7f,Grid);
                p.Text(-82,-33,"GRADE",9,White,false,40);
                p.Bar(-36,-33,118,5,Grid);
                p.Bar(-36,-33,118*Clamp01(grade),5,Amber);
            }
            else
            {
                Title(scan.Family,"",scan.Name,Cyan);
                p.Text(-82,-7,scan.Detail,11,Cyan,false,164);
            }
        }

        const int Rubber=0,Alloy=1,Pale=2,AmberSeal=3,Steel=4,Glass=5,Blue=6,Lens=7,Laminate=8,Shine=9,Slate=10,Fawn=11,Rust=12;

        sealed partial class Casting : FreightCasting
        {
            static readonly Quaternion Vertical=Quaternion.Euler(-90,0,0);

            public void Build(Tool tool,Transform root,Material[] finishes,out Mesh mesh)
            {
                // Nobody holds a box up like a tool.
                if(tool==Tool.Box) FreightCase.Crate(this,Pale,Alloy,Rubber,Steel,AmberSeal);
                else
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
                    case Tool.Builder: Driver(); break;
                    case Tool.Kit: Bundle(); break;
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

            // A cam driver: it throws the locks of a panel from the outside.
            void Driver()
            {
                Body(Alloy,new(0,72,4),46,44,30,9,4,Vertical);
                Body(Pale,new(0,122,34),86,84,150,24,10);
                Body(Rubber,new(0,122,-44),92,90,16,24,5);
                Body(AmberSeal,new(0,122,104),88,86,6,24,2);
                void Tube(int mat,float z,float d,float length,float bevel) => Body(mat,new(0,118,z),d,d,length,d*.5f,bevel);
                Tube(Alloy,124,78,36,6);
                Tube(Rubber,146,66,10,3);
                Tube(Steel,164,44,34,4);
                Tube(Alloy,186,30,20,4);
                for(int i=0;i<4;i++)
                {
                    var q=Quaternion.Euler(0,0,90*i+45);
                    Body(Steel,new Vector3(0,118,200)+q*Vector3.up*10,7,7,18,2.4f,1.4f,q);
                }
                // Sockets for the next locks ride in a rack along the top.
                Body(Alloy,new(0,170,30),44,14,96,5,2.4f);
                for(int i=0;i<4;i++) Body(Steel,new(0,179,-4+i*23),17,17,10,8.5f,2,Vertical);
                for(int s=-1;s<=1;s+=2)
                {
                    Body(Rubber,new(s*44,122,30),6,46,96,5,2.6f);
                    for(int i=0;i<5;i++) Body(Alloy,new(s*47,122,-6+i*18),3,34,4,1.4f,1);
                    // Two work lights aim at the joint.
                    Body(Alloy,new(s*30,160,112),18,18,16,9,3);
                    Body(Lens,new(s*30,160,121),12,12,2,6,.6f);
                }
                Body(Alloy,new(0,136,-50),118,78,12,12,4);
                Body(Glass,new(0,136,-55),108,66,2.4f,9,.8f);
                Body(AmberSeal,new(0,44,30),14,26,8,4,2);
            }

            // A squat can on its side of the fist, a short trigger and a bent nozzle.
            // A dense puck in a thin sleeve, as wide as the glass of the socket.
            void Refill()
            {
                void Ring(int mat,float y,float d,float length,float bevel) => Body(mat,new(0,y,0),d,d,length,d*.5f,bevel,Vertical);
                Ring(Alloy,66,50,10,3);
                Ring(Laminate,108,42,76,4);
                Ring(AmberSeal,80,44,6,1.6f);
                Ring(Alloy,149,45,8,2.4f);
                Ring(Rubber,155,30,6,2);
            }

            void Sprayer()
            {
                void Ring(int mat,float y,float d,float length,float bevel) => Body(mat,new(0,y,0),d,d,length,d*.5f,bevel,Vertical);
                void Tube(int mat,float y,float z,float d,float length,float bevel) => Body(mat,new(0,y,z),d,d,length,d*.5f,bevel);
                Ring(Alloy,66,76,10,3);
                Ring(Pale,116,86,88,15);
                Ring(AmberSeal,86,87,11,2);
                Ring(Rubber,149,87,7,3);
                Ring(Alloy,159,68,14,6);
                Ring(Steel,168,46,10,3);
                // Valve head and the barrel to the front.
                Body(Alloy,new(0,182,16),36,30,64,10,5);
                Body(Rubber,new(0,199,6),23,9,46,4,2.4f);
                Tube(Steel,184,62,24,36,3);
                Tube(Rubber,184,92,29,26,4);
                for(int i=0;i<4;i++) Tube(Alloy,184,83+i*6,30.5f,2.2f,.8f);
                Tube(AmberSeal,184,110,30,6,1.6f);
                Tube(Alloy,184,130,22,36,3);
                Tube(Steel,184,154,17,16,2);
                Tube(Rubber,184,168,20,13,3);
                Tube(Glass,184,175,11,1.4f,.4f);
                // The trigger in front of the first finger, under a guard.
                Body(AmberSeal,new(0,44,32),13,40,9,4,2.4f,Quaternion.Euler(14,0,0));
                Body(Alloy,new(0,36,50),9,56,5,2.2f,1.4f);
                Body(Alloy,new(0,8,36),9,5,32,2.2f,1.4f);
                // The window that shows how full it is.
                Body(Alloy,new(0,118,-40),22,64,12,6,3);
                Body(Glass,new(0,118,-46),13,54,2.4f,4,.8f);
                for(int s=-1;s<=1;s+=2)
                {
                    Body(Rubber,new(s*40,116,0),8,30,52,4,2.4f);
                    for(int i=0;i<4;i++) Body(Alloy,new(s*44,98+i*13,0),2.4f,3,22,1,.8f);
                }
            }

            // A pump in a cast frame. The canister stands beside it, its hose runs
            // to the barrel, and the wide mouth is worn bright by what went through.
            void Mover()
            {
                void Tube(int mat,float z,float d,float length,float bevel) => Body(mat,new(0,122,z),d,d,length,d*.5f,bevel);
                Body(Alloy,new(0,72,6),48,46,34,10,4,Vertical);
                Body(Pale,new(6,124,34),92,88,78,22,9);
                Body(Alloy,new(6,124,-8),84,80,14,20,3);
                Body(Pale,new(6,117,-34),88,70,40,18,7);
                // The motor sits bare behind the shell, between its fins.
                void Motor(int mat,float z,float d,float length,float bevel) => Body(mat,new(6,124,z),d,d,length,d*.5f,bevel);
                Motor(Alloy,-66,70,46,5);
                for(int i=0;i<6;i++) Motor(Rubber,-52-i*7,82,3.4f,1.2f);
                Motor(Steel,-94,60,8,2.4f);
                Motor(Rubber,-101,46,8,3);
                for(int i=0;i<3;i++)
                {
                    var q=Quaternion.Euler(0,0,120*i);
                    Body(Steel,new Vector3(6,124,-99)+q*Vector3.up*23,6,6,5,3,1);
                }
                // A bar to lift it by, and the feed line of the lamps.
                for(int i=0;i<2;i++) Body(Steel,new(6,178,58-i*78),8,34,8,4,1.4f);
                Body(Steel,new(6,194,19),9,9,92,4.5f,2);
                Body(Rubber,new(6,194,19),15,15,54,7.5f,2.4f);
                for(int i=0;i<9;i++) Body(Rubber,new(50,150-i*2.2f,60+i*17),7,7,19,3.5f,1.4f,Quaternion.Euler(-7,0,0));
                Body(Alloy,new(6,124,78),98,92,12,24,4);
                Body(AmberSeal,new(6,124,68),95,91,4,23,1.5f);
                // Ribs that cool the motor.
                for(int i=0;i<4;i++) Body(Alloy,new(6,168,12+i*13),60,8,5,2.4f,1.6f);
                for(int s=-1;s<=1;s+=2)
                for(int i=0;i<4;i++) Body(Rubber,new(6+s*46,112+i*9,36),3,4,44,1.4f,.9f);
                for(int s=-1;s<=1;s+=2)
                for(int h=-1;h<=1;h+=2) Body(Steel,new(6+s*38,124+h*34,85),9,9,5,4.5f,1.2f);
                Tube(Alloy,104,84,44,6);
                Tube(Rubber,150,74,56,5);
                for(int i=0;i<5;i++) Tube(Rubber,130+i*10,80,5,2);
                Tube(Alloy,196,82,40,4);
                Tube(Steel,218,88,5,1.6f);
                // The mouth opens in steps, a rolled lip at the end.
                for(int i=0;i<6;i++) Tube(i==5?Steel:Alloy,226+i*11,90+i*9,14,3);
                Tube(AmberSeal,232,95,4,1.4f);
                Tube(Rubber,291,146,10,4);
                Tube(Steel,298,140,5,2);
                for(int i=0;i<6;i++)
                {
                    var q=Quaternion.Euler(0,0,60*i+30);
                    Body(Alloy,new Vector3(0,122,256)+q*Vector3.up*59,9,10,62,3,2,q);
                }
                // The second handle, under the barrel.
                Body(Alloy,new(0,84,176),30,26,40,8,3);
                Body(Rubber,MoverRig.Fore*1000,33,41,96,14,4,MoverRig.Hold*Vertical);
                Body(Alloy,new(0,-17,176),36,45,8,13,2,MoverRig.Hold*Vertical);
                // Cradle and caps of the canister on the left.
                Body(Alloy,new(-58,120,-10),34,30,66,8,3);
                void Cap(int mat,float y,float d,float length,float bevel) => Body(mat,new(-104,y,-14),d,d,length,d*.5f,bevel,Vertical);
                Cap(Alloy,52,96,16,4);
                Cap(Rubber,62,92,6,2);
                Cap(Rubber,198,92,6,2);
                Cap(Alloy,208,96,16,4);
                Cap(Steel,219,46,10,3);
                Cap(AmberSeal,214,72,3,1);
                for(int i=0;i<4;i++)
                {
                    var q=Quaternion.Euler(0,90*i+45,0);
                    Body(Steel,new Vector3(-104,130,-14)+q*Vector3.forward*46,5,5,146,2.4f,1,Vertical);
                }
                // The hose climbs to the barrel before it meets the wrist.
                Vector3 a=new(-104,42,-14),b=new(-98,-25,72),c=new(-77,175,108),d=new(-34,112,196);
                const int turns=34;
                for(int i=0;i<=turns;i++)
                {
                    float t=i/(float)turns,u=1-t;
                    var p=a*(u*u*u)+b*(3*u*u*t)+c*(3*u*t*t)+d*(t*t*t);
                    var way=(b-a)*(u*u)+(c-b)*(2*u*t)+(d-c)*(t*t);
                    Body(Rubber,p,i%2==0?36:31,i%2==0?36:31,11,i%2==0?18:15.5f,2.4f,Quaternion.LookRotation(way));
                }
                Body(Steel,a+Vector3.up*3,42,42,8,21,2,Vertical);
                Body(Steel,d,42,42,10,21,2,Quaternion.LookRotation(d-c));
                // Scuffed bumper where it is set down.
                Body(Rubber,new(6,76,-52),74,16,70,7,4);
            }

            // Six panels, folded flat under two straps.
            void Bundle()
            {
                // Carried by its lid, small enough to see past.
                void Body(int mat,Vector3 at,float w,float h,float l,float r,float bevel,Quaternion q=default) =>
                    base.Body(mat,at*.72f,w*.72f,h*.72f,l*.72f,r*.72f,bevel*.72f,q);
                for(int i=0;i<6;i++) Body(Laminate,new((i%2)*3-1.5f,-52,-42+i*17),226,212,15.5f,16,6);
                Body(Alloy,new(0,56,0),232,16,108,7,4);
                Body(Alloy,new(0,-160,0),232,14,108,7,4);
                for(int s=-1;s<=1;s+=2)
                {
                    Body(AmberSeal,new(s*66,-52,-54),24,226,4,2,1.2f);
                    Body(AmberSeal,new(s*66,-52,54),24,226,4,2,1.2f);
                    Body(AmberSeal,new(s*66,62,0),24,4,112,2,1.2f);
                    Body(Steel,new(s*66,-20,-58),34,26,5,5,1.8f);
                    Body(Rubber,new(s*66,-20,-61),18,12,3,3,1);
                    for(int h=-1;h<=1;h+=2) Body(Steel,new(s*110,-52+h*104,0),16,16,112,6,3);
                }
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

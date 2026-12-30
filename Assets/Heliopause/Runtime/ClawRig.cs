using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The multi-tool as a thing: one set of meshes and finishes for the hand, the belt, the
    // ground and every other pilot. Nothing is drawn before somebody asks for it.
    public sealed partial class HeldTools
    {
        ClawStock claw;
        ClawStock Claw => claw??=new ClawStock(finishes);

        internal ClawRig TakeClaw(Transform parent) => new(Claw,Child(parent,"Multi-tool"));
        // As it lies on the ground or in a tray.
        internal (Mesh mesh,Material[] finish) RealClaw(ClawMode mode) => Claw.Figure(mode);
        // As the belt and the pack show it.
        internal Texture2D ClawPortrait(ClawMode mode)
        {
            if(Claw.Portraits[(int)mode] is Texture2D done && done) return done;
            var (mesh,finish)=Claw.Figure(mode);
            var pending=Claw.Drawings[(int)mode]??=Draw(mesh,finish,Quaternion.Euler(-14,118,6),PortraitWidth,PortraitHeight,false);
            return pending.IsCompleted?Claw.Portraits[(int)mode]=Print("Multi-tool "+mode,PortraitWidth,PortraitHeight,pending.Result):null;
        }

        // One hand holds it the same way in every mode, with nose, window and screen in sight.
        // The other arm stays free.
        internal void HoldClaw(float raised,float dt)
        {
            var cam=game.eyes;
            float half=Tan(cam.fieldOfView*Deg2Rad*.5f), span=Min(half/.5f,half*cam.aspect/.86f), scale=.92f*Min(1,.82f*span+.1f);
            float sway=SmoothStep(0,1,game.Feet.Gait), phase=game.Feet.StridePhase*PI, breath=game.Visor.Lungs.Swell-.5f, give=game.Settings.Motion;
            var grip=new Vector3(Min(.225f,.2f*span),half*(-.41f-.75f*(1-raised)+.011f*breath+.014f*sway*Sin(2*phase)),.42f);
            var heave=game.Feet.Heave;
            grip+=(Vector3)game.Tremor*.009f+new Vector3(heave.x-.5f*game.Feet.Trail,-.4f*heave.magnitude,.8f*heave.z)*(.04f*give);
            var turn=Quaternion.Euler(-8+34*(1-raised)+6*give*heave.z,-27-5*give*game.Feet.Trail,2*sway*Cos(phase)-6*give*heave.x);
            float close=Max(.62f,Retract(cam.transform,grip,turn,new Vector3(.05f,.05f,.13f),new Vector3(0,-.10f,-.09f),scale,dt));
            mount.localPosition=grip*close;
            mount.localScale=Vector3.one*(scale*close);
            mount.localRotation=turn;
            hand.Pose(1,raised,scale,placed:true);
        }

        // On its screen while it digs: what a stroke does, how wide, and how much is loaded.
        void Draw(Panel p,GroundTool cutter)
        {
            bool full=cutter.Level>.995f;
            p.Text(-47,20,cutter.Levels?"LEVEL":cutter.Doing==GroundTool.Work.Give?"POUR":"DIG",11,White,false,60);
            p.Text(28,20,$"{2*cutter.Brush:0.0} m",10,Cyan,true,38);
            p.Bar(-47,14,94,.5f,Grid);
            p.Text(-47,-3,$"{GroundTool.Full*cutter.Level:0.0} m³",15,full?Amber:White,false,70);
            if(full) p.Text(34,-3,"FULL",9,Amber,true,28);
            p.Bar(-47,-22,94,5,Grid);
            if(cutter.Level>.002f) p.Bar(-47,-22,94*cutter.Level,5,full?Amber:Cyan);
            p.Present();
        }

        internal sealed class ClawStock : System.IDisposable
        {
            readonly Casting cast=new();
            readonly Material[] finishes;
            readonly List<Object> made=new();
            readonly (Mesh mesh,Material[] finish)[] figures=new (Mesh,Material[])[4];
            internal readonly Task<Color32[]>[] Drawings=new Task<Color32[]>[4];
            internal readonly Texture2D[] Portraits=new Texture2D[4];
            internal readonly (Mesh mesh,Material[] finish) Body, Collar, Blade, Link, Lamps, Grate, Bit, Eye, Halo, Hose, Soil;
            internal Material Lit => finishes[Shine];
            internal Material Dark => finishes[Lens];
            internal Material Search => finishes[Casting.Teal];
            internal Material Rim => finishes[AmberSeal];
            internal Material Earth => finishes[Casting.Earth];

            internal ClawStock(Material[] common)
            {
                finishes=new Material[common.Length+3];
                common.CopyTo(finishes,0);
                T Own<T>(T thing,string name) where T:Object { thing.name=name; made.Add(thing); return thing; }
                finishes[Casting.Earth]=Own(new Material(Resources.Load<Shader>("PackedSoil")),"Earth in the multi-tool");
                finishes[Casting.Pane]=Own(new Material(Resources.Load<Shader>("MoverGlass")),"Window of the multi-tool");
                var teal=finishes[Casting.Teal]=Own(new Material(common[Shine]),"Search light");
                teal.SetColor("_BaseColor",new Color(.35f,.9f,.85f));
                teal.SetColor("_EmissionColor",new Color(.16f,.9f,.8f)*5);
                Body=Cast("Body",cast.ClawBody);
                Collar=Cast("Collar",cast.Collar);
                Blade=Cast("Blade",cast.Blade);
                Link=Cast("Rods",cast.Link);
                Lamps=Cast("Lamps",()=>cast.Lamps(Shine));
                Grate=Cast("Grate",cast.Grate);
                Bit=Cast("Driver",cast.Drive);
                Eye=Cast("Eye",cast.Eye);
                Halo=Cast("Halo",()=>cast.Halo(Casting.Teal));
                Soil=Cast("Earth",cast.Soil);
                // Out of sight behind the shoulder of its owner.
                Hose=Cast("Hose",()=>cast.Hose(110,new(150,-60,-230),new(120,-330,-420),70,4,18));
            }

            (Mesh,Material[]) Cast(string name,System.Action draw)
            {
                draw();
                var mesh=cast.Finish("Multi-tool "+name,finishes,out var used);
                made.Add(mesh);
                return (mesh,used);
            }

            internal (Mesh mesh,Material[] finish) Figure(ClawMode mode)
            {
                ref var figure=ref figures[(int)mode];
                if(!figure.mesh) figure=Cast(mode.ToString(),()=>cast.ClawFigure(mode));
                return figure;
            }

            // A hose to the pack of a pilot one sees from outside. The caller owns the mesh.
            internal Mesh Pipe(Vector3 before,Vector3 end)
            {
                cast.Hose(300,before*1000,end*1000,44,3,10);
                return cast.Finish("Multi-tool hose",finishes,out _);
            }

            public void Dispose()
            {
                foreach(var thing in made) if(thing) Object.Destroy(thing);
                foreach(var image in Portraits) if(image) Object.Destroy(image);
            }
        }

        // One multi-tool with its moving nose. It decides nothing: a mode says what stands in the
        // throat, an angle how far the blades stand open, a reach how far lens or driver are out.
        // What stands in the throat may only change while the blades are closed and hide it, and
        // the driver needs them five degrees open to pass its orange ring.
        internal sealed class ClawRig : System.IDisposable
        {
            readonly ClawStock stock;
            readonly Transform collar, eye, driver;
            readonly Transform[] blades=new Transform[6], rods=new Transform[6];
            readonly MeshRenderer lamps, grate, halo, hose, earth;
            readonly Mesh soil;
            readonly Vector3[] full, cut;
            Mesh pipe;
            Vector3 plugged;
            float level=-1;

            internal Transform Root { get; }
            // The letters of the readout, and where the earth goes in and out.
            internal Transform Screen { get; }
            internal Transform Mouth { get; }
            internal ClawMode Mode { get; private set; }
            // Degrees that the blades stand open.
            internal float Open { get; private set; }

            internal ClawRig(ClawStock stock,Transform root)
            {
                this.stock=stock;
                Root=root;
                MeshRenderer Part(string name,(Mesh mesh,Material[] finish) look)
                {
                    var go=new GameObject(name);
                    go.transform.SetParent(root,false);
                    go.AddComponent<MeshFilter>().sharedMesh=look.mesh;
                    var draw=go.AddComponent<MeshRenderer>();
                    draw.sharedMaterials=look.finish;
                    draw.shadowCastingMode=ShadowCastingMode.Off;
                    return draw;
                }
                Part("Body",stock.Body);
                collar=Part("Collar",stock.Collar).transform;
                for(int i=0;i<6;i++) { blades[i]=Part("Blade",stock.Blade).transform; rods[i]=Part("Rods",stock.Link).transform; }
                lamps=Part("Lamps",stock.Lamps);
                grate=Part("Grate",stock.Grate);
                foreach(var part in new[]{lamps,grate}) Set(part.transform,Casting.Throat);
                eye=Part("Eye",stock.Eye).transform;
                halo=Part("Halo",stock.Halo);
                halo.transform.SetParent(eye,false);
                driver=Part("Driver",stock.Bit).transform;
                hose=Part("Hose",stock.Hose);
                earth=Part("Earth",stock.Soil);
                soil=Object.Instantiate(stock.Soil.mesh);
                soil.MarkDynamic();
                earth.GetComponent<MeshFilter>().sharedMesh=soil;
                full=soil.vertices;
                cut=new Vector3[full.Length];
                Screen=new GameObject("Screen").transform;
                Mouth=new GameObject("Mouth").transform;
                foreach(var place in new[]{Screen,Mouth}) place.SetParent(root,false);
                Set(Screen,Casting.Letters);
                Mouth.localPosition=new Vector3(0,.122f,.185f);
                Rest(ClawMode.Dig);
                Fill(0);
            }

            static void Set(Transform t,Pose at) => t.SetLocalPositionAndRotation(at.position,at.rotation);

            // The nose as a mode wants it.
            internal void Rest(ClawMode mode)
            {
                var (open,reach)=Casting.At(mode);
                Turn(mode,open,reach);
            }

            // Reach is in millimetres: the lens comes out up to 56, the driver up to 40.
            internal void Turn(ClawMode mode,float open,float reach)
            {
                Mode=mode;
                Open=Clamp(open,0,88);
                Set(collar,Casting.CollarAt(Open));
                for(int i=0;i<6;i++) { Set(blades[i],Casting.BladeAt(i,Open)); Set(rods[i],Casting.RodAt(i,Open)); }
                bool glass=mode is ClawMode.Scan or ClawMode.Look;
                grate.enabled=mode==ClawMode.Dig;
                lamps.sharedMaterial=mode==ClawMode.Dig?stock.Lit:stock.Dark;
                eye.gameObject.SetActive(glass);
                // Blades that are not open yet hold the lens back.
                if(glass) Set(eye,Casting.EyeAt(Min(reach,Lerp(22,56,InverseLerp(10,30,Open)))));
                halo.sharedMaterial=mode==ClawMode.Scan?stock.Search:stock.Rim;
                driver.gameObject.SetActive(mode==ClawMode.Build);
                Set(driver,Casting.DriverAt(reach));
            }

            // How full it is, behind the window. The top of the earth lies level in the tool.
            internal void Fill(float load)
            {
                load=Clamp01(load);
                if(Abs(load-level)<.002f) return;
                level=load;
                earth.enabled=load>.004f;
                float top=Casting.Bed+Casting.Heap*load;
                for(int i=0;i<full.Length;i++) { cut[i]=full[i]; cut[i].y=Min(cut[i].y,top); }
                soil.SetVertices(cut);
            }

            internal void Tint(Vector4 colour) => stock.Earth.SetVector("_Tint",colour);

            // From outside one sees the whole hose. It swings out round the arm of its pilot,
            // hangs below the elbow and ends in the side of the pack.
            static readonly Vector3 Pack=new(.13f,1.12f,-.19f), Slack=new(.52f,.72f,0);
            internal void Plumb(Transform pilot)
            {
                var end=Root.InverseTransformPoint(pilot.TransformPoint(Pack));
                if(pipe && (end-plugged).sqrMagnitude<.004f*.004f) return;
                plugged=end;
                if(pipe) Object.Destroy(pipe);
                pipe=stock.Pipe(Root.InverseTransformPoint(pilot.TransformPoint(Slack)),end);
                hose.GetComponent<MeshFilter>().sharedMesh=pipe;
            }

            public void Dispose()
            {
                if(pipe) Object.Destroy(pipe);
                Object.Destroy(soil);
                if(Root) Object.Destroy(Root.gameObject);
            }
        }
    }
}

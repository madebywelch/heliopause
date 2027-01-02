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
        Panel clawPanel;
        internal ClawRig InHand => nose?.Rig;
        ClawStock claw;
        ClawStock Claw => claw??=new ClawStock(finishes);

        internal ClawRig TakeClaw(Transform parent) => new(Claw,Child(parent,"Multi-tool"));
        // As it lies on the ground or in a tray.
        internal (Mesh mesh,Material[] finish) RealClaw(ClawFit fit=ClawFit.Original) => Claw.Figure(fit);
        // What lies in the printer when it has made the upgrade.
        internal (Mesh mesh,Material[] finish) ClawUpgrade => Claw.Upgrade;
        // As the belt and the pack show it.
        internal Texture2D ClawPortrait(ClawFit fit)
        {
            int look=ClawStock.Look(fit);
            if(Claw.Portraits[look] is Texture2D done && done) return done;
            var (mesh,finish)=Claw.Figure(fit);
            var pending=Claw.Drawings[look]??=Draw(mesh,finish,Quaternion.Euler(-14,118,6),PortraitWidth,PortraitHeight,false);
            return pending.IsCompleted?Claw.Portraits[look]=Print("Multi-tool "+fit,PortraitWidth,PortraitHeight,pending.Result):null;
        }

        // The lamp shares this reach when looking down.
        (Vector3 grip,Quaternion turn,float scale) InstrumentPose(float raised,float kick,float carry=0)
        {
            var cam=game.eyes;
            float half=Tan(cam.fieldOfView*Deg2Rad*.5f), span=Min(half/.5f,half*cam.aspect/.86f), scale=.92f*Min(1,.82f*span+.1f);
            float sway=SmoothStep(0,1,game.Feet.Gait), phase=game.Feet.StridePhase*PI, breath=game.Visor.Lungs.Swell-.5f, give=game.Settings.Motion;
            var grip=new Vector3(Min(.225f,.2f*span),half*(-.41f-.11f*carry-.75f*(1-raised)+.011f*breath+.014f*sway*Sin(2*phase)),.42f);
            grip.z-=.014f*give*kick;
            var heave=game.Feet.Heave;
            grip+=(Vector3)game.Tremor*.009f+new Vector3(heave.x-.5f*game.Feet.Trail,-.4f*heave.magnitude,.8f*heave.z)*(.04f*give);
            var turn=Quaternion.Euler(-8+34*carry+34*(1-raised)+6*give*heave.z,-27-5*give*game.Feet.Trail,2*sway*Cos(phase)-6*give*heave.x);
            return (grip,turn,scale);
        }

        float rockPressure,runCarry;
        internal void HoldClaw(float raised,float dt,float progress=1)
        {
            // Load the grip steadily in hard ground. The ore kick remains a separate impulse.
            var tool=game.Cutter;
            float load=tool.Doing==GroundTool.Work.Take && !tool.ClawContact.Aimed && tool.Layers!=GroundTool.Profile.Today
                ? tool.FaceLayer switch { GroundTool.Layer.Dense=>1f, GroundTool.Layer.Firm=>.5f, _=>0f } : 0;
            rockPressure=MoveTowards(rockPressure,load,dt*5);
            // Let the wrist settle into the run. Working always takes priority.
            bool running=game.Feet.Sprinting && tool.Doing==GroundTool.Work.None && !game.Zooming &&
                !game.Hands.Held(Act.Dig) && !game.Hands.Held(Act.Pour);
            runCarry=MoveTowards(runCarry,running?1:0,dt/(running?.2f:.1f));
            float carry=SmoothStep(0,1,runCarry)*raised*progress;
            var (grip,turn,scale)=InstrumentPose(raised,Max(rockPressure,pull?.Kick??0),carry);
            // Wider than the nose, for the ore that flies into it. Even 62% of
            // the normal reach puts the nose through a wall 30 cm away.
            float close=Retract(game.eyes.transform,grip,turn,new Vector3(.10f,.10f,.14f),new Vector3(0,-.122f,-.09f),scale,dt);
            mount.localPosition=grip*close;
            mount.localScale=Vector3.one*(scale*close);
            mount.localRotation=turn;
            hand.Instrument(progress,scale,true,lowering);
            if(nose!=null && game.Feet.Spine) nose.Rig.Plumb(game.Feet.Spine);
        }

        internal static float GlassLight(Expedition game) => Lerp(.55f,1,InverseLerp(-.1f,.3f,game.Sun.Direction.y));

        void ReadClaw(Panel p,ClawMode mode)
        {
            Reading=null;
            // The physical pane is only half a millimetre behind the ink.
            int rear=p.VertexCount;
            float heat=mode==ClawMode.Dig?game.Cutter.HeatGlow:0;
            var back=Color.Lerp(CabinLight.Hull,new Color(.48f,.055f,.006f),heat);
            p.Circle(Vector2.zero,18,36,CabinLight.Alpha(back,.85f));
            if(game.Settings.reflections)
            {
                var eye=p.Mount.InverseTransformPoint(game.eyes.transform.position).normalized;
                p.Cap(Vector2.zero,36,new Vector2(-eye.x,1).normalized,20+eye.y*10,CabinLight.Alpha(White,.045f*GlassLight(game)));
            }
            p.Recess(rear,.00035f*p.Mount.lossyScale.z);
            if(mode==ClawMode.Dig) Draw(p,game.Cutter);
            else if(mode==ClawMode.Look)
            {
                var eye=game.eyes.transform;
                var sight=game.Lookout.Look(new Ray(eye.position,eye.forward),game.eyes.farClipPlane);
                Reading=sight.Clear?"-- m":$"{sight.Distance:0.0} m";
                p.Text(0,12,"LOOK",8,CabinLight.Rain,true);
                p.Text(0,-5,Reading,13,White,true,60,true);
                p.Text(0,-20,$"{Inventory.Magnification} x",9,Cyan,true,40);
            }
            else ScanGlass(p,game.Pack.Scanner);
            p.Present();
        }

        void ScanGlass(Panel p,HandheldScanner scan)
        {
            var fix=scan.Focus>=0?scan[scan.Focus]:default;
            Reading=scan.Notice??(scan.Aiming?scan.Name:fix.Name);
            float distance=scan.Notice!=null?scan.Away:scan.Aiming?scan.Distance:fix.Range;
            if(scan.Aiming && scan.Assay is float grade && scan.Notice==null)
            {
                DepositSigns.Plot(p,new Vector2(0,22),6,1.7f,Amber,PlaceKind.Ore,Reading);
                p.Text(0,2,DepositSigns.Label(Reading),12,White,true,58,true);
                p.Text(0,-11,$"GRADE {grade*100:0}%",8,Cyan,true,54,true);
                p.Text(0,-23,scan.Where??$"{distance:0.0} m",8,CabinLight.Rain,true,42,true);
                return;
            }
            var c=new Vector2(0,14);
            static Vector2 Axis(float angle) => new(Sin(angle*Deg2Rad),Cos(angle*Deg2Rad));
            p.Circle(c,15,.8f,Grid);
            p.Circle(c,7.5f,.6f,Grid);
            p.Line(c,c+Axis(scan.Bearing)*15,.9f,Cyan);
            for(int i=0;i<scan.Count;i++)
            {
                var track=scan[i];
                var point=c+Axis(track.Bearing)*(15*Clamp01(track.Range/HandheldScanner.Range));
                p.Circle(point,1,2,i==scan.Focus?Amber:Cyan);
            }
            p.Text(0,-13,Reading??(scan.Aiming?"NO MATCH":"SEARCHING"),9,Reading==null?Cyan:White,true,56,true);
            p.Text(0,-24,Reading!=null?$"{distance:0.0} m":$"{HandheldScanner.Range:0} m",8,CabinLight.Rain,true,40);
        }

        void Arc(Panel p,float fraction,Color tint)
        {
            float degrees=360*Clamp01(fraction);
            int rear=p.VertexCount;
            p.Circle(Vector2.zero,30,2.4f,Grid);
            if(game.Settings.reflections) p.Circle(Vector2.zero,30,7.2f,CabinLight.Alpha(tint,.13f*GlassLight(game)),degrees);
            p.Circle(Vector2.zero,30,2.4f,CabinLight.Alpha(tint,GlassLight(game)),degrees);
            p.Recess(rear,.0002f*p.Mount.lossyScale.z);
            if(degrees>0 && degrees<360)
                p.Circle(new Vector2(Sin(degrees*Deg2Rad),Cos(degrees*Deg2Rad))*30,1.1f,2.2f,White);
        }

        void Draw(Panel p,GroundTool cutter)
        {
            var ore=cutter.Mining;
            if(ore.Spent)
            {
                p.Text(0,2,"No reachable",9,White,true,58);
                p.Text(0,-10,"ore",9,White,true);
                return;
            }
            bool tree=cutter.TreeProgress>0;
            if(tree || ore.Aimed && cutter.Doing!=GroundTool.Work.Give)
            {
                float progress=tree?cutter.TreeProgress:ore.Progress;
                Arc(p,progress,Cyan);
                p.Text(0,0,tree?"Tree":Crafting.Sign(ore.Ore),16,White,true,44);
                p.Text(0,-14,$"{FloorToInt(100*Clamp01(progress))}%",9,Cyan,true,36,true);
                return;
            }

            // The same ring measures the canister during a continuous stroke.
            bool full=cutter.Level>.995f;
            Arc(p,cutter.Level,full?Amber:Cyan);
            string action=cutter.Levels?"LEVEL":cutter.Doing==GroundTool.Work.Give?"POUR":cutter.Doing==GroundTool.Work.Take?"SOIL":"DIG";
            p.Text(0,10,action,8,CabinLight.Rain,true,36);
            p.Text(0,-4,$"{GroundTool.Full*cutter.Level:0.0} m³",11,full?Amber:White,true,48,true);
            p.Text(0,-17,full?"FULL":$"{2*cutter.Brush:0.0} m",8,full?Amber:Cyan,true,36);
        }

        internal sealed class ClawStock : System.IDisposable
        {
            readonly Casting cast=new();
            readonly Material[] finishes;
            readonly List<Object> made=new();
            readonly (Mesh mesh,Material[] finish)[] figures=new (Mesh,Material[])[2];
            internal readonly Task<Color32[]>[] Drawings=new Task<Color32[]>[2];
            internal readonly Texture2D[] Portraits=new Texture2D[2];
            (Mesh mesh,Material[] finish) upgrade;
            internal static int Look(ClawFit fit) => fit==ClawFit.Upgraded?1:0;
            internal readonly (Mesh mesh,Material[] finish) Body, FinnedBody, Seams, Emitter, Hose, Soil;
            internal Material[] Finishes => finishes;
            internal Material Optic => finishes[Casting.Optic];
            internal Material Lip => finishes[Casting.Lip];
            internal Material Busy => finishes[Casting.Seam];
            internal Material Idle => finishes[Casting.Resting];

            internal ClawStock(Material[] common)
            {
                finishes=new Material[common.Length+6];
                common.CopyTo(finishes,0);
                T Own<T>(T thing,string name) where T:Object { thing.name=name; made.Add(thing); return thing; }
                finishes[Casting.Earth]=Own(new Material(Resources.Load<Shader>("PackedSoil")),"Earth in the multi-tool");
                // Packed soil in local coordinates, lit behind glass.
                finishes[Casting.Earth].SetFloat("_Pressed",3);
                finishes[Casting.Pane]=Own(new Material(Resources.Load<Shader>("MoverGlass")),"Window of the multi-tool");
                // Both are dark until a rig lights its own, see ClawRig.Glow.
                Material Dark(int like,string name)
                {
                    var m=Own(new Material(common[like]),name);
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor",Color.black);
                    return m;
                }
                finishes[Casting.Optic]=Dark(Lens,"Beam lens");
                finishes[Casting.Lip]=Dark(Steel,"Lip of the nose");
                // White glaze over a darker body. Its wear is painted by Tools/ToolView/Ceramic.cs.
                var glaze=finishes[Casting.Ceramic]=Own(new Material(common[Pale]),"Glazed shell");
                glaze.SetColor("_BaseColor",new Color32(0xee,0xe8,0xda,255));
                glaze.SetFloat("_Metallic",0);
                glaze.SetFloat("_Smoothness",.72f);
                glaze.SetTexture("_BaseMap",Resources.Load<Texture2D>("MultiToolShell"));
                var busy=finishes[Casting.Seam]=Own(new Material(common[Shine]),"Working light");
                busy.SetColor("_BaseColor",new Color(.30f,.80f,1));
                busy.SetColor("_EmissionColor",new Color(.12f,.75f,.92f)*2.6f);
                // The same line at rest: clear blue plastic without light.
                var idle=finishes[Casting.Resting]=Own(new Material(common[Blue]),"Working light at rest");
                idle.SetColor("_BaseColor",new Color32(0x2c,0x66,0x7c,255));
                Body=Cast("Body",()=>cast.ClawBody(false));
                FinnedBody=Cast("Finned body",()=>cast.ClawBody(true));
                Seams=Cast("Working lights",()=>cast.Seams(Casting.Seam));
                Emitter=Cast("Emitter",cast.Emitter);
                Soil=Cast("Earth",cast.Soil);

                Hose=Cast("Hose",()=>cast.PackHose(new(.52f,-.33f,-.23f),new(.12f,-.33f,-.42f)));
            }

            (Mesh,Material[]) Cast(string name,System.Action draw)
            {
                draw();
                var mesh=cast.Finish("Multi-tool "+name,finishes,out var used);
                made.Add(mesh);
                return (mesh,used);
            }

            internal (Mesh mesh,Material[] finish) Figure(ClawFit fit)
            {
                ref var figure=ref figures[Look(fit)];
                if(!figure.mesh) figure=Cast("Figure",()=>cast.ClawFigure(fit==ClawFit.Upgraded));
                return figure;
            }

            internal (Mesh mesh,Material[] finish) Upgrade
            {
                get
                {
                    if(!upgrade.mesh) upgrade=Cast("Upgrade",cast.ClawUpgrade);
                    return upgrade;
                }
            }

            internal void Bend(Mesh mesh,Vector3 slack,Vector3 end,float travel,float pressure) =>
                cast.BendHose(mesh,slack,end,travel,pressure);

            public void Dispose()
            {
                foreach(var thing in made) if(thing) Object.Destroy(thing);
                foreach(var image in Portraits) if(image) Object.Destroy(image);
            }
        }

        // One multi-tool. It decides nothing: a mode gives the lens its colour, and whoever
        // cuts says when the beam runs.
        internal sealed class ClawRig : System.IDisposable
        {
            readonly ClawStock stock;
            readonly MeshRenderer body, seams, emitter, hose, earth;
            readonly Light glow;
            readonly Mesh soil;
            readonly Vector3[] full, cut;
            readonly Mesh pipe;
            readonly MaterialPropertyBlock grain=new(), lit=new();
            Vector3 plugged, bend;
            float pressure, travel;
            bool pulsing;
            float level=-1;

            internal Transform Root { get; }
            // The letters of the readout, and where the earth goes in and out.
            internal Transform Screen { get; }
            internal Transform Mouth { get; }
            internal ClawMode Mode { get; private set; }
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
                body=Part("Body",stock.Body);
                seams=Part("Working lights",stock.Seams);
                emitter=Part("Emitter",stock.Emitter);
                glow=new GameObject("Beam light").AddComponent<Light>();
                glow.transform.SetParent(root,false);
                // Just before the lens, so that it lights the bore and the lip.
                glow.transform.localPosition=Casting.LensTop+Vector3.forward*.006f;
                glow.type=LightType.Point;
                glow.range=.135f;
                glow.shadows=LightShadows.None;
                glow.enabled=false;
                hose=Part("Hose",stock.Hose);
                pipe=Object.Instantiate(stock.Hose.mesh);
                pipe.MarkDynamic();
                hose.GetComponent<MeshFilter>().sharedMesh=pipe;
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
                seams.sharedMaterial=stock.Idle;
                Mouth.localPosition=Casting.Opening;
                Rest(ClawMode.Dig);
                Fill(0);
            }

            static void Set(Transform t,Pose at) => t.SetLocalPositionAndRotation(at.position,at.rotation);

            ClawFit fit;
            internal bool Upgraded => fit==ClawFit.Upgraded;

            internal void Fit(ClawFit next)
            {
                if(next==fit) return;
                fit=next;
                var look=Upgraded?stock.FinnedBody:stock.Body;
                body.GetComponent<MeshFilter>().sharedMesh=look.mesh;
                body.sharedMaterials=look.finish;
            }

            internal void Rest(ClawMode mode)
            {
                Mode=mode;
                cutting=false;
            }

            // The lines in the shell light while the beam or the stream is at work.
            bool cutting;
            bool Working => cutting || pressure>0;
            readonly MaterialPropertyBlock lines=new();
            float brightness;
            void Light(bool working,float daylight,float dt)
            {
                if(!working && brightness==0) return;
                brightness=MoveTowards(brightness,working?1:0,dt*(working?10:5));
                if(brightness==0)
                {
                    seams.SetPropertyBlock(null);
                    seams.sharedMaterial=stock.Idle;
                    return;
                }
                if(seams.sharedMaterial!=stock.Busy) seams.sharedMaterial=stock.Busy;
                float fade=SmoothStep(0,1,brightness);
                lines.SetColor("_BaseColor",Color.Lerp(stock.Idle.GetColor("_BaseColor"),stock.Busy.GetColor("_BaseColor"),fade));
                lines.SetColor("_EmissionColor",stock.Busy.GetColor("_EmissionColor")*(fade*daylight));
                seams.SetPropertyBlock(lines);
            }

            // The beam runs until the next Rest. Gives the place on the lens where it starts.
            internal Vector3 Beam()
            {
                cutting=true;
                return Root.TransformPoint(Casting.LensTop);
            }

            // The lens is bright at once and cools off in most of a second. Scanning it stays
            // softly lit. A long cut heats the lip, only ever in the hand that cuts.
            const float Cooling=.8f, Searching=.3f;
            float shine, shown=-1, warm=-1;
            internal void Glow(float dt,float heat=0)
            {
                float goal=Working?1:Mode==ClawMode.Scan?Searching:0;
                shine=Max(goal,shine-dt/Cooling);
                if(shine==shown && heat==warm) return;
                (shown,warm)=(shine,heat);
                var colour=Mode==ClawMode.Scan?new Color(.16f,.9f,.8f):new Color(.19f,.76f,1);
                // Squared, as hot things fade: fast at first, then a long dim rest.
                float bright=shine*shine;
                Paint(stock.Optic,colour*(5*bright));
                Paint(stock.Lip,new Color(6,.55f,.04f)*heat);
                glow.enabled=bright>.01f;
                glow.color=colour;
                glow.intensity=.025f*bright;
            }

            void Paint(Material finish,Color light)
            {
                // A vector, which Unity takes as it is. It would convert a colour once more.
                lit.SetVector("_EmissionColor",light);
                emitter.SetPropertyBlock(lit,System.Array.IndexOf(stock.Emitter.finish,finish));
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

            internal void Tint(Vector4 colour)
            {
                grain.SetVector("_Tint",colour);
                earth.SetPropertyBlock(grain);
            }

            // The stream is visual only. GroundTool owns the load, including pending strokes.
            internal void Flow(GroundTool.Work work,float load,float dt,bool beam,float daylight)
            {
                int direction=work==GroundTool.Work.Take?1:work==GroundTool.Work.Give?-1:0;
                pressure=MoveTowards(pressure,Abs(direction),dt*7);
                Light(beam || direction!=0,daylight,dt);
                Fill(Max(load,.85f*pressure));
                if(direction==0 && pressure==0 && !pulsing) return;
                travel=Repeat(travel+direction*dt*2,10);
                grain.SetVector("_Slip",new Vector4(0,0,travel*.1f,pressure));
                earth.SetPropertyBlock(grain);
            }

            // Both ends follow the wearer, including the pack when the spine bows.
            internal void Plumb(Transform spine) => Plumb(spine.localToWorldMatrix);

            internal void Plumb(Matrix4x4 spine)
            {
                var end=Root.InverseTransformPoint(spine.MultiplyPoint3x4(new Vector3(.13f,.245f,-.19f)));
                var slack=Root.InverseTransformPoint(spine.MultiplyPoint3x4(new Vector3(.68f,-.20f,-.18f)));
                if(pressure==0 && !pulsing && (end-plugged).sqrMagnitude<.000016f && (slack-bend).sqrMagnitude<.000016f) return;
                plugged=end;
                bend=slack;
                pulsing=pressure>0;
                stock.Bend(pipe,slack,end,travel,pressure);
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

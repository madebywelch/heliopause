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

        internal ClawRig TakeClaw(Transform parent,bool batch=false) => new(Claw,Child(parent,"Multi-tool"),batch);
        // As it lies on the ground or in a tray.
        internal (Mesh mesh,Material[] finish) RealClaw(ClawMode mode,ClawFit fit=ClawFit.Original) => Claw.Figure(mode,fit);
        // What lies in the printer when it has made the upgrade.
        internal (Mesh mesh,Material[] finish) ClawUpgrade => Claw.Upgrade;
        // As the belt and the pack show it.
        internal Texture2D ClawPortrait(ClawMode mode,ClawFit fit)
        {
            int look=ClawStock.Look(mode,fit);
            if(Claw.Portraits[look] is Texture2D done && done) return done;
            var (mesh,finish)=Claw.Figure(mode,fit);
            var pending=Claw.Drawings[look]??=Draw(mesh,finish,Quaternion.Euler(-14,118,6),PortraitWidth,PortraitHeight,false);
            return pending.IsCompleted?Claw.Portraits[look]=Print("Multi-tool "+mode,PortraitWidth,PortraitHeight,pending.Result):null;
        }

        // The lamp shares this reach when looking down.
        (Vector3 grip,Quaternion turn,float scale) InstrumentPose(float raised,float kick)
        {
            var cam=game.eyes;
            float half=Tan(cam.fieldOfView*Deg2Rad*.5f), span=Min(half/.5f,half*cam.aspect/.86f), scale=.92f*Min(1,.82f*span+.1f);
            float sway=SmoothStep(0,1,game.Feet.Gait), phase=game.Feet.StridePhase*PI, breath=game.Visor.Lungs.Swell-.5f, give=game.Settings.Motion;
            var grip=new Vector3(Min(.225f,.2f*span),half*(-.41f-.75f*(1-raised)+.011f*breath+.014f*sway*Sin(2*phase)),.42f);
            grip.z-=.014f*give*kick;
            var heave=game.Feet.Heave;
            grip+=(Vector3)game.Tremor*.009f+new Vector3(heave.x-.5f*game.Feet.Trail,-.4f*heave.magnitude,.8f*heave.z)*(.04f*give);
            var turn=Quaternion.Euler(-8+34*(1-raised)+6*give*heave.z,-27-5*give*game.Feet.Trail,2*sway*Cos(phase)-6*give*heave.x);
            return (grip,turn,scale);
        }

        internal void HoldClaw(float raised,float dt,float progress=1)
        {
            var (grip,turn,scale)=InstrumentPose(raised,pull?.Kick??0);
            // Include the spread blades and the extended lens. Even 62% of
            // the normal reach puts the nose through a wall 30 cm away.
            float close=Retract(game.eyes.transform,grip,turn,new Vector3(.10f,.10f,.14f),new Vector3(0,-.122f,-.09f),scale,dt);
            mount.localPosition=grip*close;
            mount.localScale=Vector3.one*(scale*close);
            mount.localRotation=turn;
            hand.Instrument(progress,scale,true,lowering);
            if(nose!=null && game.Feet.Spine) nose.Rig.Plumb(game.Feet.Spine);
        }

        void ReadClaw(Panel p,ClawMode mode)
        {
            Reading=null;
            if(mode==ClawMode.Dig) { Draw(p,game.Cutter); return; }
            p.Bar(-47,14,94,.5f,Grid);
            if(mode==ClawMode.Look)
            {
                var eye=game.eyes.transform;
                var sight=game.Lookout.Look(new Ray(eye.position,eye.forward),game.eyes.farClipPlane);
                Reading=sight.Clear?"-- m":$"{sight.Distance:0.0} m";
                p.Text(-47,20,"LOOK",11,White);
                p.Text(28,20,$"{Inventory.Magnification} x",10,Cyan,true);
                p.Text(-47,-3,Reading,15,White,false,94);
                p.Bar(-47,-22,94,.8f,Grid);
                for(int i=-5;i<=5;i++) p.Bar(9*i,-25,1,i==0?8:4,Cyan);
            }
            else
            {
                var scan=game.Pack.Scanner;
                var fix=scan.Focus>=0?scan[scan.Focus]:default;
                Reading=scan.Notice??(scan.Aiming?scan.Name:fix.Name);
                float distance=scan.Notice!=null?scan.Away:scan.Aiming?scan.Distance:fix.Range;
                p.Text(-47,20,"SCAN",11,White);
                p.Text(28,20,$"{HandheldScanner.Range:0} m",10,Cyan,true,38);
                var c=new Vector2(-24,-9);
                static Vector2 Axis(float angle) => new(Sin(angle*Deg2Rad),Cos(angle*Deg2Rad));
                if(scan.Aiming && scan.Assay.HasValue && scan.Notice==null)
                {
                    DepositSigns.Plot(p,c,15,4,Amber,PlaceKind.Ore,Reading);
                    p.Text(1,-2,DepositSigns.Label(Reading),10,Amber,false,46);
                    p.Text(1,-18,scan.Where??$"{distance:0.0} m",10,White,false,46);
                    p.Present();
                    return;
                }
                p.Circle(c,19,.8f,Grid);
                p.Circle(c,10,.6f,Grid);
                p.Line(c,c+Axis(scan.Bearing)*19,.9f,Cyan);
                for(int i=0;i<scan.Count;i++)
                {
                    var track=scan[i];
                    var point=c+Axis(track.Bearing)*(19*track.Range/HandheldScanner.Range);
                    p.Circle(point,1,2,i==scan.Focus?Amber:Cyan);
                }
                p.Text(1,-2,Reading??(scan.Aiming?"NO MATCH":"SEARCHING"),10,Reading==null?Cyan:Amber,false,46);
                if(Reading!=null) p.Text(1,-18,$"{distance:0.0} m",10,White,false,46);
            }
            p.Present();
        }

        // On its screen while it digs: what a stroke does, how wide, and how much is loaded.
        void Draw(Panel p,GroundTool cutter)
        {
            // Looking straight down hides the blades. Warm the backlight too.
            float heat=cutter.HeatGlow;
            if(heat>0) p.Bar(-47,0,94,52,new Color(.48f,.055f,.006f)*heat);
            var ore=cutter.Mining;
            if(ore.Spent)
            {
                p.Text(0,0,"No reachable ore",16,White,true,94,true);
                p.Present();
                return;
            }
            bool tree=cutter.TreeProgress>0;
            if(tree || ore.Aimed && cutter.Doing!=GroundTool.Work.Give)
            {
                float progress=tree?cutter.TreeProgress:ore.Progress;
                p.Text(0,7,tree?"Tree":Crafting.Plain(ore.Ore),22,White,true,94,true);
                p.Bar(-47,-17,94,10,Grid);
                if(progress>0) p.Bar(-47,-17,94*progress,10,Amber);
                p.Present();
                return;
            }

            // Soil flows continuously. The gauge measures the canister, not a timed cut.
            bool full=cutter.Level>.995f;
            p.Text(-47,20,cutter.Levels?"LEVEL":cutter.Doing==GroundTool.Work.Give?"POUR":cutter.Doing==GroundTool.Work.Take?"SOIL":"DIG",11,White,false,60);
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
            readonly (Mesh mesh,Material[] finish)[] figures=new (Mesh,Material[])[12];
            internal readonly Task<Color32[]>[] Drawings=new Task<Color32[]>[12];
            internal readonly Texture2D[] Portraits=new Texture2D[12];
            (Mesh mesh,Material[] finish) upgrade;
            // Every mode looks different with each fitting.
            internal static int Look(ClawMode mode,ClawFit fit) => (int)mode+4*(int)fit;
            internal readonly (Mesh mesh,Material[] finish) Body, FinnedBody, Seams, Collar, Blade, BrightCollar, AmberBlade, Link, Lamps, Grate, Eye, Halo, Hose, Soil;
            internal Material[] Finishes => finishes;
            internal Material Lit => finishes[Shine];
            internal Material Edge => finishes[Steel];
            internal Material Dark => finishes[Lens];
            internal Material Search => finishes[Casting.Teal];
            internal Material Rim => finishes[AmberSeal];
            internal Material Busy => finishes[Casting.Seam];
            internal Material Idle => finishes[Casting.Resting];

            internal ClawStock(Material[] common)
            {
                finishes=new Material[common.Length+4];
                common.CopyTo(finishes,0);
                T Own<T>(T thing,string name) where T:Object { thing.name=name; made.Add(thing); return thing; }
                finishes[Casting.Earth]=Own(new Material(Resources.Load<Shader>("PackedSoil")),"Earth in the multi-tool");
                // Packed soil in local coordinates, lit behind glass.
                finishes[Casting.Earth].SetFloat("_Pressed",3);
                finishes[Casting.Pane]=Own(new Material(Resources.Load<Shader>("MoverGlass")),"Window of the multi-tool");
                var teal=finishes[Casting.Teal]=Own(new Material(common[Shine]),"Search light");
                teal.SetColor("_BaseColor",new Color(.35f,.9f,.85f));
                teal.SetColor("_EmissionColor",new Color(.16f,.9f,.8f)*5);
                // White glaze over a darker body. Its wear is painted by Tools/ToolView/Ceramic.cs.
                var glaze=finishes[Casting.Ceramic]=Own(new Material(common[Pale]),"Glazed shell");
                glaze.SetColor("_BaseColor",new Color32(0xee,0xe8,0xda,255));
                glaze.SetFloat("_Metallic",0);
                glaze.SetFloat("_Smoothness",.72f);
                glaze.SetTexture("_BaseMap",Resources.Load<Texture2D>("MultiToolShell"));
                var busy=finishes[Casting.Seam]=Own(new Material(common[Shine]),"Working light");
                busy.SetColor("_BaseColor",new Color(.30f,.80f,1));
                busy.SetColor("_EmissionColor",new Color(.10f,.62f,1)*4);
                // The same line at rest: clear blue plastic without light.
                var idle=finishes[Casting.Resting]=Own(new Material(common[Blue]),"Working light at rest");
                idle.SetColor("_BaseColor",new Color32(0x2c,0x66,0x7c,255));
                Body=Cast("Body",()=>cast.ClawBody(false));
                FinnedBody=Cast("Finned body",()=>cast.ClawBody(true));
                Seams=Cast("Working lights",()=>cast.Seams(Casting.Seam));
                Collar=Cast("Collar",()=>cast.Collar(false));
                BrightCollar=Cast("Bright collar",()=>cast.Collar(true));
                Blade=Cast("Blade",()=>cast.Blade(false));
                AmberBlade=Cast("Amber blade",()=>cast.Blade(true));
                Link=Cast("Rods",cast.Link);
                Lamps=Cast("Lamps",()=>cast.Lamps(Shine));
                Grate=Cast("Grate",cast.Grate);
                Eye=Cast("Eye",cast.Eye);
                Halo=Cast("Halo",()=>cast.Halo(Casting.Teal));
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

            internal (Mesh mesh,Material[] finish) Figure(ClawMode mode,ClawFit fit)
            {
                ref var figure=ref figures[Look(mode,fit)];
                if(!figure.mesh) figure=Cast(mode.ToString(),()=>cast.ClawFigure(mode,fit));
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

            // Unity culls a RenderMeshInstanced call as one unit. Keep the groups small
            // and leave the glass, load and deforming hose on their own renderers.
            const int Group=16;
            readonly List<ClawRig> remote=new();
            readonly Matrix4x4[] collars=new Matrix4x4[Group], blades=new Matrix4x4[6*Group], rods=new Matrix4x4[6*Group];
            Material[] collarPaint, bladePaint, rodPaint, upgradedCollarPaint, upgradedBladePaint;

            Material[] Instanced(Material[] finish)
            {
                var paint=new Material[finish.Length];
                for(int i=0;i<paint.Length;i++)
                {
                    paint[i]=new Material(finish[i]) { enableInstancing=true };
                    made.Add(paint[i]);
                }
                return paint;
            }

            internal void Register(ClawRig rig) => remote.Add(rig);
            internal void Remove(ClawRig rig) => remote.Remove(rig);

            internal void DrawRemote()
            {
                DrawFinish(false);
                DrawFinish(true);
            }

            void DrawFinish(bool upgraded)
            {
                int count=0;
                foreach(var rig in remote)
                {
                    if(rig.Upgraded!=upgraded || !rig.Root || !rig.Root.gameObject.activeInHierarchy) continue;
                    rig.Place(count,collars,blades,rods);
                    if(++count<Group) continue;
                    DrawGroup(count,upgraded);
                    count=0;
                }
                if(count>0) DrawGroup(count,upgraded);
            }

            void DrawGroup(int count,bool upgraded)
            {
                var band=upgraded?(upgradedCollarPaint??=Instanced(BrightCollar.finish)):(collarPaint??=Instanced(Collar.finish));
                var blade=upgraded?(upgradedBladePaint??=Instanced(AmberBlade.finish)):(bladePaint??=Instanced(Blade.finish));
                Draw(upgraded?BrightCollar.mesh:Collar.mesh,band,collars,count);
                Draw(upgraded?AmberBlade.mesh:Blade.mesh,blade,blades,6*count);
                Draw(Link.mesh,rodPaint??=Instanced(Link.finish),rods,6*count);

                static void Draw(Mesh mesh,Material[] paint,Matrix4x4[] poses,int n)
                {
                    for(int i=0;i<paint.Length;i++)
                    {
                        var draw=new RenderParams(paint[i]) { shadowCastingMode=ShadowCastingMode.Off, receiveShadows=true };
                        Graphics.RenderMeshInstanced(draw,mesh,i,poses,n);
                    }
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

        // One multi-tool with its moving nose. It decides nothing: a mode says what stands in the
        // throat, an angle how far the blades stand open, a reach how far the lens is out.
        // What stands in the throat may only change while the blades are closed and hide it.
        internal sealed class ClawRig : System.IDisposable
        {
            readonly ClawStock stock;
            readonly Transform eye;
            readonly Transform[] noseParts;
            readonly Matrix4x4[] nosePose;
            readonly MeshRenderer body, seams, lamps, grate, halo, hose, earth;
            readonly Light glow;
            readonly Mesh soil;
            readonly Vector3[] full, cut;
            readonly Mesh pipe;
            readonly MaterialPropertyBlock grain=new();
            Vector3 plugged, bend;
            float pressure, travel;
            bool pulsing;
            float level=-1;

            internal Transform Root { get; }
            // The letters of the readout, and where the earth goes in and out.
            internal Transform Screen { get; }
            internal Transform Mouth { get; }
            internal ClawMode Mode { get; private set; }
            // Degrees that the blades stand open.
            internal float Open { get; private set; }

            internal ClawRig(ClawStock stock,Transform root,bool batch=false)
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
                if(batch)
                {
                    nosePose=new Matrix4x4[13];
                    stock.Register(this);
                }
                else
                {
                    noseParts=new Transform[13];
                    noseParts[0]=Part("Collar",stock.Collar).transform;
                    for(int i=0;i<6;i++)
                    {
                        noseParts[1+i]=Part("Blade",stock.Blade).transform;
                        noseParts[7+i]=Part("Rods",stock.Link).transform;
                    }
                }
                lamps=Part("Lamps",stock.Lamps);
                grate=Part("Grate",stock.Grate);
                foreach(var part in new[]{lamps,grate}) Set(part.transform,Casting.Throat);
                eye=Part("Eye",stock.Eye).transform;
                halo=Part("Halo",stock.Halo);
                halo.transform.SetParent(eye,false);
                glow=eye.gameObject.AddComponent<Light>();
                glow.type=LightType.Point;
                glow.range=.135f;
                glow.shadows=LightShadows.None;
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
                // The readings were laid out for a wide screen. Their corners fit the round glass.
                Screen.localScale=Vector3.one*.64f;
                Mouth.localPosition=new Vector3(0,.122f,.185f);
                Rest(ClawMode.Dig);
                Fill(0);
            }

            static void Set(Transform t,Pose at) => t.SetLocalPositionAndRotation(at.position,at.rotation);

            ClawFit fit;
            internal bool Upgraded => fit==ClawFit.Upgraded;

            // Only the held claw gets hot. Other pilots and pack portraits
            // share the original steel, even when they have the same fitting.
            Material hotEdge;
            internal void Heat(float glow)
            {
                if(!hotEdge)
                {
                    if(glow<=0) return;
                    hotEdge=new Material(stock.Edge) { name="Heated cutting edges" };
                    hotEdge.EnableKeyword("_EMISSION");
                    DressEdges();
                }
                hotEdge.SetColor("_EmissionColor",new Color(6,.55f,.04f)*glow);
            }

            void DressEdges()
            {
                var finish=(Material[])(Upgraded?stock.AmberBlade:stock.Blade).finish.Clone();
                finish[System.Array.IndexOf(finish,stock.Edge)]=hotEdge;
                for(int i=1;i<=6;i++) noseParts[i].GetComponent<MeshRenderer>().sharedMaterials=finish;
            }

            internal void Fit(ClawFit next)
            {
                if(next==fit) return;
                bool upgraded=next==ClawFit.Upgraded;
                static void Dress(Transform part,(Mesh mesh,Material[] finish) look)
                {
                    part.GetComponent<MeshFilter>().sharedMesh=look.mesh;
                    part.GetComponent<MeshRenderer>().sharedMaterials=look.finish;
                }
                if(noseParts!=null && upgraded!=Upgraded)
                {
                    Dress(noseParts[0],upgraded?stock.BrightCollar:stock.Collar);
                    for(int i=1;i<=6;i++) Dress(noseParts[i],upgraded?stock.AmberBlade:stock.Blade);
                }
                if(upgraded!=Upgraded) Dress(body.transform,upgraded?stock.FinnedBody:stock.Body);
                fit=next;
                if(hotEdge) DressEdges();
                Rest(Mode);
            }

            internal void Place(int index,Matrix4x4[] collars,Matrix4x4[] cutters,Matrix4x4[] links)
            {
                var root=Root.localToWorldMatrix;
                collars[index]=root*nosePose[0];
                for(int i=0;i<6;i++)
                {
                    cutters[6*index+i]=root*nosePose[1+i];
                    links[6*index+i]=root*nosePose[7+i];
                }
            }

            // The nose as a mode wants it.
            internal void Rest(ClawMode mode)
            {
                var (open,reach)=Casting.At(mode);
                Turn(mode,open,reach);
            }

            // Reach is in millimetres: the lens comes out up to 56.
            internal void Turn(ClawMode mode,float open,float reach,bool extracting=false)
            {
                Mode=mode;
                open*=Casting.Spread(mode,fit);
                Open=Clamp(open,0,88);
                void Position(int part,Pose pose)
                {
                    if(nosePose!=null) nosePose[part]=Matrix4x4.TRS(pose.position,pose.rotation,Vector3.one);
                    else Set(noseParts[part],pose);
                }
                Position(0,Casting.CollarAt(Open));
                for(int i=0;i<6;i++)
                {
                    Position(1+i,Casting.BladeAt(i,Open));
                    Position(7+i,Casting.RodAt(i,Open));
                }
                bool glass=extracting || mode is ClawMode.Scan or ClawMode.Look;
                grate.enabled=mode==ClawMode.Dig && !extracting;
                lamps.sharedMaterial=mode==ClawMode.Dig?stock.Lit:stock.Dark;
                eye.gameObject.SetActive(glass);
                // Blades that are not open yet hold the lens back.
                if(glass) Set(eye,Casting.EyeAt(Min(reach,Lerp(22,56,InverseLerp(10,30,Open)))));
                glow.color=extracting || mode==ClawMode.Scan?new Color(.16f,.9f,.8f):new Color(1,.42f,.08f);
                glow.intensity=.025f*Clamp01(reach/22);
                halo.sharedMaterial=extracting || mode==ClawMode.Scan?stock.Search:stock.Rim;
                cutting=extracting;
                Light();
            }

            // The lines in the shell light while the beam or the stream is at work.
            bool cutting;
            void Light()
            {
                var wanted=cutting || pressure>0?stock.Busy:stock.Idle;
                if(seams.sharedMaterial!=wanted) seams.sharedMaterial=wanted;
            }

            internal Vector3 Extract(float catchPiece)
            {
                Turn(ClawMode.Dig,50-21*catchPiece,46-18*catchPiece,true);
                return eye.TransformPoint(Vector3.forward*.007f);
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
            internal void Flow(GroundTool.Work work,float load,float dt)
            {
                int direction=work==GroundTool.Work.Take?1:work==GroundTool.Work.Give?-1:0;
                pressure=MoveTowards(pressure,Abs(direction),dt*7);
                Light();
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
                if(nosePose!=null) stock.Remove(this);
                if(hotEdge) Object.Destroy(hotEdge);
                if(pipe) Object.Destroy(pipe);
                Object.Destroy(soil);
                if(Root) Object.Destroy(Root.gameObject);
            }
        }
    }
}

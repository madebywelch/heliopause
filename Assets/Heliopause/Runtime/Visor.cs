using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The player's own dome is never drawn in first person. The wearer's side
    // of the glass is therefore laid over the finished scene.
    internal sealed class Visor
    {
        static readonly int BreathId=Shader.PropertyToID("_VisorBreath"), StateId=Shader.PropertyToID("_VisorState"),
            RainId=Shader.PropertyToID("_VisorRain"), SoftId=Shader.PropertyToID("_VisorSoft"),
            HazeId=Shader.PropertyToID("_VisorHaze"), HasteId=Shader.PropertyToID("_VisorHaste"),
            SheetId=Shader.PropertyToID("_VisorSheet"), DeepId=Shader.PropertyToID("_VisorDeep"),
            DripId=Shader.PropertyToID("_VisorDrip"), PathId=Shader.PropertyToID("_VisorPath"), SwipeId=Shader.PropertyToID("_VisorSwipe"),
            FrostId=Shader.PropertyToID("_VisorFrost"), RimeId=Shader.PropertyToID("_VisorRime"), IceId=Shader.PropertyToID("_VisorIce");
        // Where the rim of the glass is, in half screen heights from the middle.
        // Down it lies in the ring, below any view. Up it is over the brow.
        const float Seated=-1.35f, Raised=1.7f;
        internal Respiration Lungs;
        // 1 sealed, 0 up and out of sight.
        internal float Worn { get; private set; }
        // Other pilots animate their own hinge, including its wait before opening.
        internal bool Needed { get; private set; }
        internal bool Moving => Worn is >0 and <1;
        // The moment the glass last went up, in game time.
        internal float Opened { get; private set; }=float.NegativeInfinity;
        internal float Wetness { get; private set; }
        // Seconds since the last drop landed.
        internal float Dry { get; private set; }
        // True from the moment a hand is due at the glass until it has left it.
        // Whatever else moves the visor waits for this.
        internal bool Wiping { get; set; }
        // Enough water to be worth a hand, and nothing left of the last wipe.
        internal bool Drenched => (beads>.22f || Icy) && path.w==0 && Worn==1;
        // More ice than water, which lies lower.
        internal bool Icy => Frost.Rime>.3f && Frost.Rime>beads;
        // Middle of the arc a glove has wiped, its mean radius and half its width.
        Vector4 path;
        float from, front, within, streaks, drip, soaked, beads;
        // Water line on the outside of the suit.
        internal Tideline Soaked;
        internal readonly VisorFrost Frost=new();
        float warmth=12, climate, seconds, runoff, sheet;
        Vector2 sway, gale;
        VisorHinge hinge;
        RainGuard guard;
        WaterGuard wader;
        float haste;
        Quaternion last=Quaternion.identity;
        Pass pass;

        internal void Tick(Expedition game,float dt)
        {
            if(!(dt>0)) return;
            seconds=Repeat(seconds+dt,3600);
            climate-=dt;
            if(climate<=0)
            {
                climate=1;
                warmth=game.Elements.Felt;
            }
            bool carrying=game.Freight?.CarriedBy(game.FreightPeer)!=null;
            bool walking=game.Seat==Expedition.Station.Walking;
            // With a load the same work gives less way, and every step costs more of it.
            var load=game.Load;
            float share=walking?Clamp01(game.Feet.Pace/(game.SprintReference*game.GroundPace())):0;
            float legs=.95f*Pow(share,1.5f)+.5f*load.Strain*InverseLerp(0,.3f,share);
            // A case or a storm makes a walk harder. Neither is a run.
            float work=legs+(carrying?.15f:0)+.05f*game.Exposure.SuitDrain;
            work=Max(Max(work,game.Walk.Effort),.75f*game.Distress);
            if(legs<Respiration.Easy) work=Min(work,Respiration.Easy);
            float outside=game.AmbientPressure;
            if(game.Bleeding) Lungs.Settle(game.Atmosphere.Pressure(game.AirRoom));
            Lungs.Feel(dt,game.Outside?outside:game.Atmosphere.Pressure(game.AirRoom),outside,game.OnSuit,
                !game.Outside && game.Atmosphere.Leaking(game.AirRoom));
            // With the glass up there is nothing to breathe on.
            Lungs.StepBody(dt,work,Worn>0?Lungs.Chill(warmth):0,game.Air<25?.6f:1,game.Pant,game.Breathless);

            // A glove that wipes the rain away finishes first.
            // Off once the air around the head is good, and back on before the
            // first breath of anything else.
            float before=Height;
            float shower=game.Outside && !game.Exposure.Sheltered?game.weather.LocalAir.Rain:0;
            // The shower of the washroom is a warm rain on whoever stands under it.
            if(!game.Outside && game.systems && game.systems.DeflectedJets>0) shower=Max(shower,.9f);
            // Flakes in the face bring the glass down as rain does. On the warm
            // dome they melt and leave a few drops.
            float flakes=game.Outside && game.weather.Snow is { } snow ? snow.Air.Fall*(1-(game.weather.Surroundings?.Here.Cover ?? 0)) : 0;
            float feet=!game.Outside?0:walking?game.Feet.Water:game.Seat==Expedition.Station.Riding?game.Trike.Depth-RideHeight:0;
            bool needed=guard.Step(dt,shower+flakes) | wader.Step(feet) | game.OnSuit | Wiping;
            // Nobody has glass to shut who wears no suit, or is halfway into one.
            bool bare=!Outfits.Suited(game.Outfit) || PilotBody.Undressed;
            needed&=!bare;
            Needed=needed;
            if(hinge.Step(dt,needed) && !bare)
            {
                if(!needed) Opened=Time.time;
                if(!game.Exterior && !bare && game.sounds) game.sounds.Suit.Latch(needed);
            }
            Worn=bare?0:hinge.Shut;
            // How far the rim runs while a shutter is open. On the way down that
            // would smear it to nothing, and it should be seen to shut.
            haste=Min(.09f,Abs(Height-before)/(150*dt));
            // However much there is, it takes the same time to dry. Where it was
            // wiped the glass is as wet as the rain since then has made it.
            // On cold glass they stay flakes, and what stood there as water freezes.
            Frost.Heating=game.Outfit switch { Outfit.Cabin=>.04f, Outfit.Cold=>.65f, _=>.17f };
            Frost.Tick(game,dt,warmth,Worn,Lungs,flakes,beads);
            shower+=.02f*Sqrt(flakes)*(1-Frost.Grip);
            float soak=Clamp01(1.4f*shower), pace=shower>0?dt:soaked*dt/16;
            Wetness=MoveTowards(Wetness,soak,pace);
            // Under a raised visor nothing lands on it. It starts clear and fills
            // as if the rain had just begun.
            if(Worn==0) beads=0;
            else if(Worn==1) beads=MoveTowards(beads,soak,shower>0?.22f*pace:pace);
            within=MoveTowards(within,soak,shower>0?.22f*pace:pace);
            streaks=MoveTowards(streaks,0,dt/(shower>0?2:15));
            if(Frost.Grip>0 && shower<=0) beads=MoveTowards(beads,0,Frost.Grip*dt/20);
            if(streaks==0 && within>=beads && Frost.Healed) path=default;
            Dry=shower>0 || flakes>.02f?0:Dry+dt;
            if(shower>0) soaked=Wetness;
            // New beads only land in the rain. The others stay until they dry.
            if(shower>0) drip=Repeat(drip+dt,3600);
            // Under water the glass is clear. It comes up streaming, the sheet
            // parts within seconds and leaves beads that dry or are wiped later.
            bool under=game.Waters.Head>.06f;
            if(under)
            {
                Wetness=beads=soaked=1;
                Dry=within=streaks=0;
                path=default;
            }
            sheet=under?1:MoveTowards(sheet,0,dt/2.6f);
            Soaked.Follow(feet,dt);

            // Marks on the glass trail the head slightly and wind drags runoff.
            var eye=game.eyes.transform;
            var turn=Quaternion.Inverse(last)*eye.rotation;
            last=eye.rotation;
            var rate=Vector3.ClampMagnitude(new Vector3(turn.x,turn.y,turn.z)*(Sign(turn.w)*2*Rad2Deg/dt),240);
            sway=Vector2.Lerp(sway,new Vector2(rate.y,-rate.x)*.00011f,1-Exp(-11*dt));
            var push=eye.InverseTransformDirection(game.Exposure.WindLoad);
            gale=Vector2.Lerp(gale,new Vector2(push.x,push.y),1-Exp(-2*dt));
            runoff=Repeat(runoff+dt*(.35f+.65f*Wetness),3600);
        }

        float Height => Lerp(Raised,Seated,SmoothStep(0,1,Worn));

        // An arc about a point on the glass, in half screen heights and in
        // radians from straight up.
        internal void Wipe(Vector2 middle,float inner,float outer,float start,float water)
        {
            path=new Vector4(middle.x,middle.y,(inner+outer)*.5f,(outer-inner)*.5f);
            from=front=start;
            within=0;
            streaks=water;
            Frost.Wiped();
        }

        internal void Sweep(float angle) => front=angle;


        // The boots of a rider rest on treads above the road.
        const float RideHeight=.31f;

        // Enqueue after the light meter, or the fog would pump the exposure.
        internal void Draw(Expedition game,ScriptableRenderer renderer)
        {
            // Only the wearer's own eye looks through it.
            int glassy=game.Settings.visor;
            if(glassy==0 || Worn<=0 || game.Exterior || game.Behind || game.AtTitle || game.Lost || game.Pack.Scoped || !game.isActiveAndEnabled) return;
            pass??=new Pass();
            var glass=pass.Glass;
            float share=glassy==1?.5f:1;
            bool under=game.Waters.Eye>.06f;
            glass.SetVector(BreathId,new Vector4(Lungs.Bloom*share,Lungs.Film*share,Lungs.Effort,seconds));
            glass.SetVector(StateId,new Vector4(Height,under?0:beads*share,sway.x,sway.y));
            glass.SetFloat(HasteId,haste);
            glass.SetFloat(SheetId,under?0:sheet*share);
            glass.SetFloat(DeepId,Max(0,game.Waters.Eye));
            glass.SetVector(RainId,new Vector4(gale.x,gale.y,runoff,Lungs.Shock));
            glass.SetFloat(DripId,drip);
            glass.SetVector(PathId,path);
            glass.SetVector(SwipeId,new Vector4(from,front,within,streaks));
            glass.SetVector(FrostId,new Vector4(Frost.Inside*share,Frost.Wet*share,Frost.Thaw,Frost.Pulse));
            glass.SetVector(RimeId,new Vector4(Frost.Rime*share,Frost.Regrown*share,0,0));
            renderer.EnqueuePass(pass);
        }

        internal void Dispose()
        {
            if(pass!=null) CoreUtils.Destroy(pass.Glass);
            pass=null;
        }

        sealed class Pass : ScriptableRenderPass
        {
            internal readonly Material Glass=CoreUtils.CreateEngineMaterial(Resources.Load<Shader>("Visor"));

            internal Pass()
            {
                renderPassEvent=RenderPassEvent.BeforeRenderingPostProcessing+1;
                Glass.SetTexture(IceId,Resources.Load<Texture2D>("VisorFrost"));
            }

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                var resources=frame.Get<UniversalResourceData>();
                if(resources.isActiveTargetBackBuffer) return;
                var source=resources.activeColorTexture;
                var desc=graph.GetTextureDesc(source);
                desc.clearBuffer=false;
                desc.msaaSamples=MSAASamples.None;
                desc.bindTextureMS=false;
                desc.name="Visor";
                var target=graph.CreateTexture(desc);

                // Droplets scatter light over a wide angle. Two reduced copies
                // of the scene supply the narrow and broad lobes.
                TextureHandle Reduce(TextureHandle from,int shift,string name,int id)
                {
                    var half=new TextureDesc(Max(1,desc.width>>shift),Max(1,desc.height>>shift))
                    {
                        format=GraphicsFormat.B10G11R11_UFloatPack32,name=name,
                        filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp
                    };
                    var to=graph.CreateTexture(half);
                    var step=new RenderGraphUtils.BlitMaterialParameters(from,to,Glass,0);
                    using var builder=graph.AddBlitPass(step,passName:name,returnBuilder:true);
                    if(id!=0) builder.SetGlobalTextureAfterPass(to,id);
                    return to;
                }
                var soft=Reduce(source,2,"Visor soft",SoftId);
                var haze=Reduce(Reduce(soft,3,"Visor spread",0),4,"Visor haze",HazeId);

                var blit=new RenderGraphUtils.BlitMaterialParameters(source,target,Glass,1);
                using(var builder=graph.AddBlitPass(blit,passName:"Visor",returnBuilder:true))
                {
                    builder.UseTexture(soft,AccessFlags.Read);
                    builder.UseTexture(haze,AccessFlags.Read);
                    if(resources.mainShadowsTexture.IsValid()) builder.UseTexture(resources.mainShadowsTexture,AccessFlags.Read);
                }
                resources.cameraColor=target;
            }
        }
    }
}

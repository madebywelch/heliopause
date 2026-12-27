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
            HazeId=Shader.PropertyToID("_VisorHaze"), HasteId=Shader.PropertyToID("_VisorHaste");
        // Where the rim of the glass is, in half screen heights from the middle.
        // Down it lies in the ring, below any view. Up it is over the brow.
        const float Seated=-1.35f, Raised=1.7f;
        internal Respiration Lungs;
        // 1 sealed, 0 up and out of sight.
        internal float Worn { get; private set; }
        internal bool Moving => Worn is >0 and <1;
        // The moment the glass last went up, in game time.
        internal float Opened { get; private set; }=float.NegativeInfinity;
        internal float Wetness { get; private set; }
        float warmth=12, climate, seconds, runoff;
        Vector2 sway, gale;
        VisorHinge hinge;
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
                warmth=Outside(game);
            }
            bool carrying=game.Freight?.CarriedBy(game.FreightPeer)!=null;
            bool walking=game.Seat==Expedition.Station.Walking;
            float legs=walking?.95f*Pow(game.Feet.Pace/Footing.GroundSprint,1.5f):0;
            // A case or a storm makes a walk harder. Neither is a run.
            float work=legs+(carrying?.15f:0)+.05f*game.Exposure.SuitDrain;
            work=Max(work,game.Walk.Effort);
            if(legs<Respiration.Easy) work=Min(work,Respiration.Easy);
            float outside=game.AmbientPressure;
            if(game.Bleeding) Lungs.Settle(game.Atmosphere.Pressure(game.AirRoom));
            Lungs.Feel(dt,game.Outside?outside:game.Atmosphere.Pressure(game.AirRoom),outside,game.OnSuit,
                !game.Outside && game.Atmosphere.Leaking(game.AirRoom));
            // With the glass up there is nothing to breathe on.
            Lungs.Step(dt,work,Worn>0?Lungs.Chill(warmth):0,game.Air<25?.6f:1);

            // Off once the air around the head is good, and back on before the
            // first breath of anything else.
            float before=Height;
            if(hinge.Step(dt,game.OnSuit))
            {
                if(!game.OnSuit) Opened=Time.time;
                if(!game.Exterior && game.sounds) game.sounds.Suit.Latch(game.OnSuit);
            }
            Worn=hinge.Shut;
            // How far the rim runs while a shutter is open. On the way down that
            // would smear it to nothing, and it should be seen to shut.
            haste=Min(.09f,Abs(Height-before)/(150*dt));
            float shower=game.Outside && !game.Exposure.Sheltered?game.weather.LocalAir.Rain:0;
            Wetness=MoveTowards(Wetness,Clamp01(1.4f*shower),dt/(shower>0?1:8));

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

        // Thermal zones are a relative index. Map them to the air in Celsius.
        static float Outside(Expedition game)
        {
            if(game.InOrbit) return -20;
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            float ground=Max(0,OceanWorld.Height(east,north));
            float index=Habitat.Sample(east,north,ground,Vector3.up).Zone.Temperature;
            return Lerp(-35,45,index)-.0065f*Max(0,game.Altitude-ground);
        }

        // Enqueue after the light meter, or the fog would pump the exposure.
        internal void Draw(Expedition game,ScriptableRenderer renderer)
        {
            // Only the wearer's own eye looks through it.
            if(Worn<=0 || game.Exterior || game.AtTitle || game.Lost || game.Pack.Scoped || !game.isActiveAndEnabled) return;
            pass??=new Pass();
            var glass=pass.Glass;
            glass.SetVector(BreathId,new Vector4(Lungs.Bloom,Lungs.Film,Lungs.Effort,seconds));
            glass.SetVector(StateId,new Vector4(Height,Wetness,sway.x,sway.y));
            glass.SetFloat(HasteId,haste);
            glass.SetVector(RainId,new Vector4(gale.x,gale.y,runoff,Lungs.Shock));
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

            internal Pass() => renderPassEvent=RenderPassEvent.BeforeRenderingPostProcessing+1;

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

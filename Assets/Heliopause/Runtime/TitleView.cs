using System;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // The picture behind the menu: the chosen ship in low orbit, where the world
    // it is about to land on hides the star. It has a camera, a clock and models
    // of its own and outlives a change of scene, so the landing site can load,
    // move and prepare behind it. Sky directions share one fixed frame in which
    // the camera looks along z. Lengths there are planet radii, or metres for
    // the ship.
    [AutoStaticsCleanup]
    public sealed partial class TitleView : MonoBehaviour
    {
        public static TitleView Current {get;private set;}

        // The side of a ship that the title shows, in ship axes. TitleBaker keeps
        // what can be seen from around here.
        [NoAutoStaticsCleanup]
        public static readonly Vector3 Sight=Quaternion.Euler(5,55,0)*Vector3.forward;

        const float Cycle=600, Lens=30, Longest=1/30f;
        // Low orbit: the limb is a horizon and not the edge of a ball.
        const float Height=.125f, Disc=.00967f;
        // Where the edge crosses the picture, in halves of it, and the way out of
        // the world there, in degrees from the right.
        [NoAutoStaticsCleanup]
        static readonly Vector2 Break=new(.226f,.22f), Berth=new(.30f,-.14f);
        const float Outward=33;
        // Metres to a ship as long as Kestrel in a picture as wide as this.
        const float Stand=142, Close=105, Wide=2974f/1466;

        // Seconds, then the star's height over the edge in degrees and its way
        // along the edge from the ship.
        [NoAutoStaticsCleanup]
        static readonly Curve StarRise=new(new(0,-.60f),new(90,-.05f),new(150,.62f),new(210,-.05f),new(330,-2.4f),new(405,-6),new(500,-3.4f));
        [NoAutoStaticsCleanup]
        static readonly Curve StarTrack=new(new(0,0),new(150,-2.3f),new(330,-.5f),new(405,.4f));

        // Degrees along and across the strip of ground below, reach and turn of
        // each spiral that TitleMaps draws there.
        [NoAutoStaticsCleanup]
        public static readonly Vector4[] Eddies={new(22.2f,10.8f,1.30f,1),new(13.2f,14.5f,1.15f,.9f),new(4,9.5f,1.35f,1),new(43.4f,13,1.2f,.9f),new(33.6f,10,1.1f,.9f)};

        Camera lens;
        Material paint, glass;
        Material[] paints;
        Picture picture;
        MaterialPropertyBlock look, before;
        readonly Dictionary<ShipType,TitleHull> hulls=new();
        readonly Dictionary<ShipType,ResourceRequest> coming=new();
        TitleHull hull, leaving;
        readonly Vector4[] worlds=new Vector4[2], hues=new Vector4[2], bolts=new Vector4[2];
        Texture2D[] maps;
        float cross=1, chosenAt=-60, closeness, boltAt=-9, nextBolt=float.MaxValue, clock, shown, ran;
        Vector4 bolt;
        bool storm;
        int drawn, print;

        // Seconds into the picture. The checks set it to look at one moment.
        public float Clock { get => clock; set => clock=value; }
        public float StarHeight {get;private set;}
        // The hull now on screen, which the menu names.
        public ShipType Ship => hull?.Ship;
        public bool Drawing => lens && lens.enabled;
        TitleScore score;
        // Settings of the player, and work that the first picture waits for.
        internal float Music { set => score.Gain=value; }
        internal float Volume {private get; set;}=1;
        internal bool Waiting {private get; set;}

        // Null where nothing can be drawn, as in a server or a crew test.
        internal static TitleView Open(ShipType ship)
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null || ship==null) return null;
            if(!Current)
            {
                var shader=Resources.Load<Shader>("Title");
                if(!shader || !shader.isSupported) { Debug.LogError("The title picture cannot be drawn on this machine."); return null; }
                var home=new GameObject("Title");
                DontDestroyOnLoad(home);
                Current=home.AddComponent<TitleView>();
                Current.Prepare(shader);
            }
            Current.Restart(ship);
            return Current;
        }

        void Prepare(Shader shader)
        {
            useGUILayout=false;
            lens=gameObject.AddComponent<Camera>();
            lens.cullingMask=0;
            lens.clearFlags=CameraClearFlags.SolidColor;
            lens.backgroundColor=Color.black;
            lens.allowHDR=lens.allowMSAA=false;
            lens.fieldOfView=Lens;
            // Above the eyes, whose first pictures are drawn below this one.
            lens.depth=20;
            var data=lens.GetUniversalAdditionalCameraData();
            data.renderShadows=data.renderPostProcessing=data.requiresColorTexture=data.requiresDepthTexture=false;
            data.volumeLayerMask=0;
            // The second renderer has no occlusion or reflection passes.
            data.SetRenderer(1);
            paint=CoreUtils.CreateEngineMaterial(shader);
            glass=CoreUtils.CreateEngineMaterial(shader);
            glass.SetFloat("_TitleBlend",(float)BlendMode.OneMinusSrcAlpha);
            glass.SetFloat("_TitleSolid",0);
            paints=new[]{paint,glass};
            print=paint.FindPass("Print");
            maps=new Texture2D[4];
            string[] files={"Clouds","CloudDetail","Dust","Loss"}, names={"_TitleClouds","_TitleDetail","_TitleDust","_TitleLoss"};
            for(int i=0;i<4;i++)
            {
                maps[i]=Resources.Load<Texture2D>("Title/"+files[i]);
                if(!maps[i]) throw new System.IO.FileNotFoundException("Missing Resources/Title/"+files[i]+". Run Tools/Title/bake.sh.");
                paint.SetTexture(names[i],maps[i]);
            }
            look=new MaterialPropertyBlock();
            before=new MaterialPropertyBlock();
            picture=new Picture(this);
            score=new TitleScore(gameObject);
            RenderPipelineManager.beginCameraRendering+=Begin;
        }

        void Restart(ShipType ship)
        {
            clock=shown=ran=0;
            drawn=0;
            closeness=0;
            chosenAt=-60;
            list=black=0;
            if(stage==Stage.Open && !Application.isBatchMode) AudioListener.volume=Volume;
            stage=Stage.Menu;
            way=null;
            lens.enabled=true;
            if(hull==null || hull.Ship!=ship)
            {
                hull=Hull(ship);
                leaving=null;
                cross=1;
            }
            idle=dimmed=0;
            boltAt=-9;
            nextBolt=storm ? 5 : float.MaxValue;
            score.Restart();
        }

        TitleHull Hull(ShipType ship)
        {
            if(hulls.TryGetValue(ship,out var ready)) return ready;
            var file=coming.Remove(ship,out var load) ? load.asset as TextAsset : Resources.Load<TextAsset>("Title/"+ship.Name);
            return hulls[ship]=new TitleHull(ship,file);
        }

        internal void Choose(ShipType ship)
        {
            if(ship==null || hull?.Ship==ship) return;
            leaving=hull;
            hull=Hull(ship);
            cross=0;
            chosenAt=ran;
        }

        internal void Weather(bool front)
        {
            if(front==storm) return;
            storm=front;
            // A click gets its answer at once.
            nextBolt=front ? ran+.45f : float.MaxValue;
        }

        void Update()
        {
            // A long frame must look like a short pause and never like a jump.
            float dt=Mathf.Min(Time.unscaledDeltaTime,Longest);
            ran+=dt;
            clock+=dt;
            // The first pictures build their pipelines. Begin once they are past.
            if(++drawn>3 && (!Waiting || drawn>120)) shown+=dt;
            cross=Mathf.MoveTowards(cross,1,dt/.35f);
            if(cross>=1) leaving=null;
            float goal=ran-chosenAt<7.5f ? 1 : 0;
            closeness=Mathf.MoveTowards(closeness,goal,dt/(goal>0 ? 1.5f : 4));
            // One other ship a frame, once the picture is up.
            if(shown>1.5f) Fetch();
            Bolt();
            Pass(dt);
            Listen(dt);
            score.Tick(stage!=Stage.Menu,dt);
            if(lens && lens.enabled) Compose();
        }

        void Fetch()
        {
            foreach(var ship in ShipType.Offered)
            {
                if(hulls.ContainsKey(ship)) continue;
                if(!coming.TryGetValue(ship,out var load)) coming[ship]=TitleHull.Request(ship);
                else if(load.isDone) Hull(ship);
                return;
            }
        }

        // Silent light inside the far front, at uneven gaps.
        void Bolt()
        {
            if(storm && ran>=nextBolt)
            {
                boltAt=ran;
                nextBolt=ran+UnityEngine.Random.Range(6f,20f);
                var at=Thunderhead();
                bolt=new Vector4(at.x,at.y,3.2f,0);
            }
            float age=ran-boltAt;
            float pulse=age is <0 or >.5f ? 0 : Mathf.Sin(Mathf.PI*Mathf.Clamp01(age/.34f))*(.72f+.28f*Mathf.Cos(age*47));
            bolts[0]=new Vector4(bolt.x,bolt.y,bolt.z,.26f*Mathf.Max(0,pulse));
            // The cloud around it passes the light on.
            bolts[1]=new Vector4(bolt.x+.2f,bolt.y-.12f,bolt.z*.28f,.055f*Mathf.Max(0,pulse));
        }

        // A place inside one of the spirals, as long as one stands below the ship
        // and clear of the menu. Otherwise the light comes out of the haze there.
        Vector2 Thunderhead()
        {
            float tan=Mathf.Tan(Lens*.5f*Mathf.Deg2Rad);
            foreach(var eddy in Eddies)
            {
                var at=new Vector2(eddy.x,eddy.y)+UnityEngine.Random.insideUnitCircle*.55f;
                float a=(Mathf.Repeat(at.x-phase+24,48)-24)*Mathf.Deg2Rad, b=at.y*Mathf.Deg2Rad;
                var ray=Mathf.Cos(b)*(Mathf.Sin(a)*along-Mathf.Cos(a)*down)+Mathf.Sin(b)*over-eye;
                float x=.5f+.5f*ray.x/(ray.z*lens.aspect*tan), y=.5f-.5f*ray.y/(ray.z*tan);
                if(ray.z>0 && x is >.46f and <.62f && y is >.62f and <.94f) return at;
            }
            return Chart(Aim(2*UnityEngine.Random.Range(.49f,.57f)-1,1-2*UnityEngine.Random.Range(.74f,.88f),lens.aspect));
        }

        static float Wave(float seconds,float period,float shift=0) => Mathf.Sin(2*Mathf.PI*(seconds/period+shift));
        static float Smooth(float a,float b,float x) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,x));
        static Vector4 With(Vector3 v,float w) => new(v.x,v.y,v.z,w);

        static Vector3 Aim(float x,float y,float aspect)
        {
            float t=Mathf.Tan(Lens*.5f*Mathf.Deg2Rad);
            return new Vector3(x*aspect*t,y*t,1).normalized;
        }

        Vector3 down, eye, along, over;
        float phase;

        // Degrees along and across the strip of ground below, as TitleMaps drew it.
        Vector2 Chart(Vector3 ray)
        {
            float b=-Vector3.Dot(ray,eye), d=1-(eye+ray*b).sqrMagnitude;
            var n=(eye+ray*(b-Mathf.Sqrt(Mathf.Max(0,d)))).normalized;
            return new Vector2(Mathf.Atan2(Vector3.Dot(n,along),-Vector3.Dot(n,down))*Mathf.Rad2Deg+phase,
                Mathf.Asin(Mathf.Clamp(Vector3.Dot(n,over),-1,1))*Mathf.Rad2Deg);
        }

        void Compose()
        {
            float aspect=lens.aspect, t=Mathf.Repeat(clock,Cycle), tan=Mathf.Tan(Lens*.5f*Mathf.Deg2Rad);
            var edge=Aim(Break.x,Break.y,aspect);
            var away=Vector3.ProjectOnPlane(Quaternion.Euler(0,0,Outward)*Vector3.right,edge).normalized;
            float limb=Mathf.Asin(1/(1+Height));
            down=edge*Mathf.Cos(limb)-away*Mathf.Sin(limb);
            along=Vector3.Cross(edge,away);
            eye=-down*(1+Height);
            over=Vector3.ProjectOnPlane(edge,down).normalized;
            // The ground passes one way only, so every cycle shows another sea.
            phase=Mathf.Repeat(24-.015f*clock,48);

            // The edge leans, so its place at the ship's height depends on the shape
            // of the window. Keep the cabin and its figure in front of the light.
            var berth=Aim(Berth.x+.234f*(1/aspect-1/Wide),Berth.y,aspect);
            Vector3 At(float up,float way) => Quaternion.AngleAxis(way/Mathf.Sin(limb),-down)*(Quaternion.AngleAxis(up,along)*edge);
            // Where along the edge the ship hangs.
            float behind=0;
            for(float w=-12,best=-1;w<12;w+=.25f)
            {
                float d=Vector3.Dot(At(0,w),berth);
                if(d>best) (best,behind)=(d,w);
            }
            StarHeight=StarRise.At(t,Cycle);
            var star=At(StarHeight,behind+StarTrack.At(t,Cycle));

            float clear=Smooth(-.50f,.75f,StarHeight), dusk=Mathf.Exp(Mathf.Min(0,StarHeight)/2.2f);
            // A quiet eye: it follows the star itself and so never hunts.
            float iris=Mathf.Lerp(1.25f-.25f*Smooth(-6,-.6f,StarHeight),.80f,clear)*Mathf.SmoothStep(0,1,shown/1.2f);
            float pixel=2*tan/Mathf.Max(1,lens.pixelHeight);
            paint.SetVector("_TitleEye",With(eye,pixel));
            paint.SetVector("_TitleStar",With(star,clear));
            foreach(var part in paints) part.SetVector("_TitleLens",new Vector4(aspect*tan,tan,clock,iris));
            var ground=Matrix4x4.identity;
            ground.SetRow(0,along);
            ground.SetRow(1,-down);
            ground.SetRow(2,over);
            paint.SetMatrix("_TitleGround",ground);
            paint.SetVector("_TitleAlong",With(along,phase));
            var moon=new Vector3(-.16f,.66f,-.74f).normalized;
            paint.SetVector("_TitleMoonlight",With(moon,.21f));
            // Two of the four worlds that share this sky, past the star, as thin
            // crescents. The far one is only a pale bead.
            worlds[0]=With(Aim(.80f,.52f,aspect),Mathf.Sin(3.9f*Mathf.Deg2Rad));
            hues[0]=new Vector4(.62f,.30f,.15f,1);
            worlds[1]=With(Aim(.55f,.80f,aspect),Mathf.Sin(.63f*Mathf.Deg2Rad));
            hues[1]=new Vector4(.42f,.52f,.62f,0);
            paint.SetVectorArray("_TitleWorlds",worlds);
            paint.SetVectorArray("_TitleHues",hues);
            paint.SetVectorArray("_TitleBolts",bolts);
            var warm=Vector4.Lerp(new Vector4(1,.36f,.10f),new Vector4(1,.72f,.42f),clear);
            // Below the edge the glare stays where the light still comes from.
            paint.SetVector("_TitleGlareFrom",At(Mathf.Max(.15f,StarHeight),behind+StarTrack.At(t,Cycle)));
            paint.SetVector("_TitleGlare",warm*(.75f*clear+.22f*dusk*dusk));
            paint.SetVector("_TitleGlint",new Vector4(.16f*dusk,.055f*dusk,.022f*dusk,20));

            // The ship hangs with its belly a little towards the eye. It turns a
            // few degrees and drifts two metres, out of step with the light.
            float length=hull.Reach.z*2, span=Mathf.Min(1.235f,Mathf.Pow(length/27.4f,.75f));
            float stand=Mathf.Lerp(Stand,Close,Mathf.SmoothStep(0,1,closeness))*length/27.4f/span*Wide/aspect;
            var hang=Vector3.ProjectOnPlane(Quaternion.Euler(0,0,-8+1.2f*Wave(clock,430))*Vector3.up,berth).normalized;
            float tilt=(-5+1.0f*Wave(clock,410,.2f))*Mathf.Deg2Rad;
            var top=hang*Mathf.Cos(tilt)-berth*Mathf.Sin(tilt);
            var bow=Quaternion.AngleAxis(-55+3*Wave(clock,370,.1f),top)*Vector3.ProjectOnPlane(-berth,top);
            var pose=Quaternion.LookRotation(bow,top);
            var place=berth*stand+new Vector3(1.0f*Wave(clock,290),.5f*Wave(clock,290,.3f),0);
            var body=Matrix4x4.TRS(place,pose,Vector3.one);
            var clip=GL.GetGPUProjectionMatrix(Matrix4x4.Perspective(Lens,aspect,1,900),false)*Matrix4x4.Scale(new Vector3(1,1,-1))*body;
            look.SetMatrix("_TitleClip",clip);
            look.SetMatrix("_TitlePose",body);
            foreach(var part in paints)
            {
                part.SetVector("_TitleStar",With(star,clear));
                part.SetVector("_TitleFillFrom",moon);
                part.SetVector("_TitleFill",new Vector4(.60f,.77f,1)*.20f);
                part.SetVector("_TitleBandFrom",At(1.0f,behind+StarTrack.At(t,Cycle)*.6f));
                part.SetVector("_TitleBand",Vector4.Lerp(new Vector4(1,.50f,.24f),new Vector4(1,.66f,.42f),clear)*(.35f+1.1f*dusk+1.5f*clear));
                part.SetVector("_TitleSea",new Vector4(.16f,.36f,.62f)*.16f);
                part.SetVector("_TitleDown",With(down,Mathf.Cos(limb)));
                part.SetVector("_TitleBeam",new Vector4(1,.47f,.18f)*(5.5f*Smooth(-.35f,.6f,StarHeight)));
            }
            // Once in a while the figure looks round, takes the view in and turns back.
            float glance=Mathf.Repeat(ran,97);
            float neck=(Smooth(31,33.5f,glance)-Smooth(42,45,glance))*38*Mathf.Deg2Rad;
            Dress(look,hull,neck,cross>=1 ? 2 : cross);
            if(leaving==null) return;
            before.SetMatrix("_TitleClip",clip);
            before.SetMatrix("_TitlePose",body);
            Dress(before,leaving,neck,-cross);
        }

        static void Dress(MaterialPropertyBlock block,TitleHull hull,float neck,float share)
        {
            block.SetVector("_TitleCentre",hull.Centre);
            block.SetVector("_TitleReach",hull.Reach);
            block.SetVector("_TitleNeck",With(hull.Neck,neck));
            block.SetVector("_TitleShow",new Vector4(share,1,0,0));
        }

        void Begin(ScriptableRenderContext context,Camera camera)
        {
            if(camera==lens && hull!=null) lens.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(picture);
        }

        // Everything into one multisampled target, smoothed after tone mapping.
        sealed class Picture : ScriptableRenderPass
        {
            readonly TitleView owner;
            sealed class Data { public TitleView owner; public TextureHandle colour, shown; }
            internal Picture(TitleView owner)
            {
                this.owner=owner;
                renderPassEvent=RenderPassEvent.BeforeRenderingPostProcessing;
            }

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                var resources=frame.Get<UniversalResourceData>();
                var size=frame.Get<UniversalCameraData>().cameraTargetDescriptor;
                var desc=new TextureDesc(size.width,size.height)
                {
                    name="Title picture",format=GraphicsFormat.R8G8B8A8_SRGB,msaaSamples=MSAASamples.MSAA4x,
                    clearBuffer=true,clearColor=Color.black,filterMode=FilterMode.Bilinear
                };
                var colour=graph.CreateTexture(desc);
                desc.name="Title depth";
                desc.format=GraphicsFormat.D32_SFloat;
                var depth=graph.CreateTexture(desc);
                using(var builder=graph.AddRasterRenderPass<Data>("Title",out var data))
                {
                    data.owner=owner;
                    data.colour=colour;
                    builder.SetRenderAttachment(colour,0);
                    builder.SetRenderAttachmentDepth(depth);
                    builder.AllowPassCulling(false);
                    builder.SetRenderFunc(static (Data data,RasterGraphContext context) =>
                        data.owner.Draw(context.cmd,context.GetTextureUVOrigin(data.colour)==TextureUVOrigin.BottomLeft));
                }
                // Reading it resolves the samples. This renderer keeps its own target
                // for the last step, so swapping the handle would show nothing. The
                // two may keep their rows in opposite order.
                using(var builder=graph.AddRasterRenderPass<Data>("Title resolve",out var data))
                {
                    data.owner=owner;
                    data.colour=colour;
                    data.shown=resources.activeColorTexture;
                    builder.UseTexture(colour);
                    builder.SetRenderAttachment(data.shown,0);
                    builder.SetRenderFunc(static (Data data,RasterGraphContext context) =>
                    {
                        bool over=context.GetTextureUVOrigin(data.colour)!=context.GetTextureUVOrigin(data.shown);
                        Blitter.BlitTexture(context.cmd,data.colour,over ? new Vector4(1,-1,0,1) : new Vector4(1,1,0,0),data.owner.paint,data.owner.print);
                    });
                }
            }
        }

        void Draw(RasterCommandBuffer cmd,bool flip)
        {
            paint.SetFloat(Flip,flip ? -1 : 1);
            glass.SetFloat(Flip,flip ? -1 : 1);
            cmd.DrawProcedural(Matrix4x4.identity,paint,0,MeshTopology.Triangles,3);
            Hull(cmd,hull,look,1);
            if(leaving!=null) Hull(cmd,leaving,before,1);
        }

        static readonly int Show=Shader.PropertyToID("_TitleShow"), Flip=Shader.PropertyToID("_TitleFlip");
        void Hull(RasterCommandBuffer cmd,TitleHull ship,MaterialPropertyBlock block,int pass)
        {
            cmd.DrawMesh(ship.Mesh,Matrix4x4.identity,paint,0,pass,block);
            var share=block.GetVector(Show);
            block.SetVector(Show,new Vector4(share.x,share.y,1,0));
            cmd.DrawMesh(ship.Mesh,Matrix4x4.identity,glass,1,pass,block);
            block.SetVector(Show,share);
        }

        void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering-=Begin;
            foreach(var ship in hulls.Values) ship.Dispose();
            foreach(var owned in paints) CoreUtils.Destroy(owned);
            if(emblem) Destroy(emblem);
            score?.Dispose();
            if(maps!=null) foreach(var map in maps) if(map) Resources.UnloadAsset(map);
            if(Current==this) Current=null;
        }

        // A smooth closed curve that never passes beyond its own points.
        readonly struct Curve
        {
            readonly Vector2[] keys;
            internal Curve(params Vector2[] keys) => this.keys=keys;

            internal float At(float t,float period)
            {
                var points=keys;
                int n=points.Length, i=n-1;
                while(i>0 && points[i].x>t) i--;
                Vector2 Key(int k) => points[(k%n+n)%n]+new Vector2(period*Mathf.Floor((float)k/n),0);
                float Slope(int k)
                {
                    Vector2 a=Key(k-1), b=Key(k), c=Key(k+1);
                    float l=(b.y-a.y)/(b.x-a.x), r=(c.y-b.y)/(c.x-b.x);
                    return l*r<=0 ? 0 : 2*l*r/(l+r);
                }
                Vector2 p=Key(i), q=Key(i+1);
                float w=q.x-p.x, u=(t-p.x)/w, v=1-u;
                return p.y*(1+2*u)*v*v+q.y*u*u*(3-2*u)+w*(Slope(i)*u*v*v-Slope(i+1)*u*u*v);
            }
        }
    }
}

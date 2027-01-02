using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // The picture behind the menu: the chosen ship at her berth between the dunes,
    // with the sun low beside her. It has a camera and a clock of its own and
    // outlives a change of scene, so the landing site can load, move and prepare
    // behind it. What it shows was drawn by the game beforehand, see TitlePlate.
    [AutoStaticsCleanup]
    public sealed partial class TitleView : MonoBehaviour
    {
        public static TitleView Current {get;private set;}

        const float Longest=1/30f;
        // The camera breathes over the picture and keeps away from its edge.
        const float Margin=.945f;

        Camera lens;
        Material paint;
        Picture picture;
        readonly Dictionary<ShipType,TitlePlate> plates=new();
        readonly Dictionary<ShipType,(ResourceRequest colour,ResourceRequest depth)> coming=new();
        TitlePlate plate, leaving;
        ResourceRequest landscape;
        Texture2D landing;
        ShipType wanted;
        float cross=1, clock, shown;
        int drawn;

        // Seconds into the picture. The checks set it to look at one moment.
        public float Clock { get => clock; set => clock=value; }
        // The ship now on screen, which the menu names.
        public ShipType Ship => plate?.Ship;
        public bool Drawing => lens && lens.enabled;
        TitleScore score;
        // Settings of the player, and work that the first picture waits for.
        internal float Music { set => score.Gain=value; }
        internal float Volume {private get; set;}=1;
        internal bool Waiting {private get; set;}

        // WindowsBuilder puts a small scene first. The same camera and plate
        // stay up through the flight scene and the menu's normal wait for sound.
        bool opening, lit;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void OpenWindowsTitle()
        {
            if(Application.platform!=RuntimePlatform.WindowsPlayer || SceneManager.GetActiveScene().name!="Opening") return;
            Debug.Log($"Windows opening scene at {Time.realtimeSinceStartupAsDouble:F3} s");
            if(!Application.isBatchMode && Fleet.Active.Model!=null && Open(Fleet.Active) is TitleView title)
                title.StartCoroutine(title.LoadFlight());
            else SceneManager.LoadSceneAsync("Heliopause");
        }

        System.Collections.IEnumerator LoadFlight()
        {
            opening=lit=true;
            Compose();
            yield return new WaitForEndOfFrame();
            Debug.Log($"Windows title frame submitted at {Time.realtimeSinceStartupAsDouble:F3} s");
            yield return null;
            // As on a change of ship, read the pack on workers and upload
            // meshes a few at a time instead of doing it all in Awake.
            while(!ShipPack.Ahead.Fetch(Ship,Time.realtimeSinceStartupAsDouble+.009)) yield return null;
            Debug.Log($"Windows loading flight scene at {Time.realtimeSinceStartupAsDouble:F3} s");
            yield return SceneManager.LoadSceneAsync("Heliopause");
            opening=false;
            Debug.Log($"Windows flight scene loaded at {Time.realtimeSinceStartupAsDouble:F3} s");
        }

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
            // Above the eyes, whose first pictures are drawn below this one.
            lens.depth=20;
            var data=lens.GetUniversalAdditionalCameraData();
            data.renderShadows=data.renderPostProcessing=data.requiresColorTexture=data.requiresDepthTexture=false;
            data.volumeLayerMask=0;
            // The second renderer has no occlusion or reflection passes.
            data.SetRenderer(1);
            paint=CoreUtils.CreateEngineMaterial(shader);
            picture=new Picture(this);
            // Read alongside the menu, before a journey is chosen.
            landscape=Resources.LoadAsync<Texture2D>("Title/Landing");
            score=new TitleScore(gameObject);
            RenderPipelineManager.beginCameraRendering+=Begin;
        }

        void Restart(ShipType ship)
        {
            StopOrbit();
            clock=shown=0;
            drawn=0;
            list=black=0;
            if(stage==Stage.Open && !FlightSettings.Muted) AudioListener.volume=Volume;
            stage=Stage.Menu;
            way=null;
            lens.enabled=true;
            wanted=ship;
            if(plate==null || plate.Ship!=ship)
            {
                if(!plates.TryGetValue(ship,out plate)) plate=plates[ship]=new TitlePlate(ship);
                leaving=null;
                cross=1;
            }
            idle=dimmed=0;
            score.Restart();
        }

        // Never waits for a file. A picture that is still coming takes over when it is here.
        internal void Choose(ShipType ship)
        {
            if(ship==null) return;
            wanted=ship;
            Turn();
        }

        void Turn()
        {
            if(plate.Ship==wanted || !Has(wanted)) return;
            var next=plates[wanted];
            // Back to the one that is just leaving, from where the light stands now.
            if(next==leaving) (plate,leaving,cross)=(leaving,plate,1-cross);
            else
            {
                // In a quick row of choices the picture that shows most of itself fades.
                if(cross>=.5f) leaving=plate;
                (plate,cross)=(next,0);
            }
        }

        // Whether the picture of this ship is in memory. Asks for it otherwise.
        bool Has(ShipType ship)
        {
            if(plates.ContainsKey(ship)) return true;
            if(!coming.TryGetValue(ship,out var load)) coming[ship]=load=TitlePlate.Request(ship);
            if(!load.colour.isDone || !load.depth.isDone) return false;
            coming.Remove(ship);
            plates[ship]=new TitlePlate(ship,(Texture2D)load.colour.asset,(Texture2D)load.depth.asset);
            return true;
        }

        void Update()
        {
            if(FlightSettings.Windows && Time.unscaledDeltaTime>=1)
                Debug.Log($"Windows title frame {Time.unscaledDeltaTime:F3} s at {Time.realtimeSinceStartupAsDouble:F3} s, "+
                    (opening ? "opening" : way?.Doing ?? "menu"));
            // A long frame must look like a short pause and never like a jump.
            float dt=Mathf.Min(Time.unscaledDeltaTime,Longest);
            clock+=dt;
            if(opening) { Compose(); return; }
            // The first pictures build their pipelines. Begin once they are past.
            if(++drawn>3 && (!Waiting || drawn>120)) shown+=dt;
            Turn();
            cross=Mathf.MoveTowards(cross,1,dt/.45f);
            if(cross>=1) leaving=null;
            Pass(dt);
            Listen(dt);
            score.Tick(stage!=Stage.Menu,dt);
            if(lens && lens.enabled) Compose();
        }

        static float Wave(float seconds,float period,float shift=0) => Mathf.Sin(2*Mathf.PI*(seconds/period+shift));

        void Compose()
        {
            float aspect=lens.aspect, tan=Mathf.Tan(TitlePlate.Lens(plate.Ship)*.5f*Mathf.Deg2Rad);
            // Fill the window from the middle of the picture. A narrow window keeps
            // the ship, which stands to the right, and a wide one keeps the horizon.
            float near=Margin-.012f+.012f*Wave(clock,170,.25f);
            float across=Mathf.Min(1,aspect/TitlePlate.Aspect), down=Mathf.Min(1,TitlePlate.Aspect/aspect);
            float wide=near*across, high=near*down;
            float x=.5f+.13f*(1-across)-.5f*wide, y=.5f+.04f*(1-down)-.5f*high;
            paint.SetVector(Fit,new Vector4(wide,high,x,y));
            // It glides past the ship, so slowly that only the shadows seem to move.
            var move=new Vector3(.13f*Wave(clock,83),.03f*Wave(clock,61,.2f),.25f*Wave(clock,127,.1f));
            paint.SetVector(Move,new Vector4(move.x,move.y,move.z,1/TitlePlate.Berth));
            paint.SetVector(Lens,new Vector4(tan*TitlePlate.Aspect,tan,1/TitlePlate.Nearest,lit ? 1 : Mathf.SmoothStep(0,1,shown/1.2f)));
            float fall=plate.Fall*Mathf.Deg2Rad;
            paint.SetVector(Ground,new Vector4(TitlePlate.Eye,Mathf.Sin(fall),Mathf.Cos(fall),TitlePlate.Berth));
            paint.SetVector(Wind,new Vector4(3.2f*clock,1.1f*(1+.25f*Wave(clock,23)),Mathf.SmoothStep(0,1,cross),0));
            var before=leaving ?? plate;
            paint.SetTexture(Now,plate.Colour);
            paint.SetTexture(NowDepth,plate.Depth);
            paint.SetTexture(Before,before.Colour);
            paint.SetTexture(BeforeDepth,before.Depth);
        }

        static readonly int Fit=Shader.PropertyToID("_TitleFit"), Move=Shader.PropertyToID("_TitleMove"), Lens=Shader.PropertyToID("_TitleLens"),
            Ground=Shader.PropertyToID("_TitleGround"), Wind=Shader.PropertyToID("_TitleWind"),
            Now=Shader.PropertyToID("_TitlePlate"), NowDepth=Shader.PropertyToID("_TitleDepth"), Before=Shader.PropertyToID("_TitleBefore"),
            BeforeDepth=Shader.PropertyToID("_TitleBeforeDepth"), Flip=Shader.PropertyToID("_TitleFlip");

        static readonly int Landing=Shader.PropertyToID("_TitleLanding"), LandingFit=Shader.PropertyToID("_TitleLandingFit");

        void Begin(ScriptableRenderContext context,Camera camera)
        {
            if(camera!=lens || plate==null) return;
            // Present can come after Update. Select the photograph on the very
            // first render, and keep it until the camera goes dark.
            if(Loading && landing)
            {
                float ratio=lens.aspect*landing.height/landing.width;
                paint.SetTexture(Landing,landing);
                paint.SetVector(LandingFit,new Vector4(Mathf.Min(1,ratio),Mathf.Min(1,1/ratio),0,0));
            }
            else paint.SetVector(LandingFit,Vector4.zero);
            lens.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(picture);
        }

        sealed class Picture : ScriptableRenderPass
        {
            readonly TitleView owner;
            sealed class Data { public TitleView owner; public TextureHandle shown; public Rect viewport; }
            internal Picture(TitleView owner)
            {
                this.owner=owner;
                renderPassEvent=RenderPassEvent.BeforeRenderingPostProcessing;
            }

            public override void RecordRenderGraph(RenderGraph graph,ContextContainer frame)
            {
                using var builder=graph.AddRasterRenderPass<Data>("Title",out var data);
                data.owner=owner;
                data.shown=frame.Get<UniversalResourceData>().activeColorTexture;
                // URP can retain the window viewport when this pass draws
                // into a smaller or larger target before the final blit.
                var target=frame.Get<UniversalCameraData>().cameraTargetDescriptor;
                data.viewport=new Rect(0,0,target.width,target.height);
                builder.SetRenderAttachment(data.shown,0);
                builder.AllowPassCulling(false);
                builder.SetRenderFunc(static (Data data,RasterGraphContext context) =>
                {
                    // The target may keep its rows in either order.
                    data.owner.paint.SetFloat(Flip,context.GetTextureUVOrigin(data.shown)==TextureUVOrigin.BottomLeft ? -1 : 1);
                    context.cmd.SetViewport(data.viewport);
                    context.cmd.DrawProcedural(Matrix4x4.identity,data.owner.paint,0,MeshTopology.Triangles,3);
                });
            }
        }

        void OnDestroy()
        {
            StopOrbit();
            RenderPipelineManager.beginCameraRendering-=Begin;
            foreach(var ship in plates.Values) ship.Dispose();
            CoreUtils.Destroy(paint);
            if(landscape!=null && landscape.isDone && landscape.asset) Resources.UnloadAsset(landscape.asset);
            score?.Dispose();
            if(Current==this) Current=null;
        }
    }
}

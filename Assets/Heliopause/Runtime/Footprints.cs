using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Boot strikes held in planet metres, and the wheel tracks of WheelRuts.cs
    // drawn with them in the order they were made. Two height maps around the observer
    // are redrawn from the lists whenever they change. The terrain shader marches
    // its view and sun rays through them, so a print has walls, a raised rim
    // and its own shadow. The physical triangles stay where they are.
    public sealed partial class Footprints : MonoBehaviour
    {
        internal const int Capacity=768;
        const float NearSpan=8, FarSpan=48;
        const int NearSize=2048, FarSize=4096;
        // Blocks of wheel track on top of each other underfoot before the
        // lowest is lost.
        const int Buried=16;
        // How far a loaded boot sinks into the softest soil, in metres.
        const float Sinkage=.042f, SlipSinkage=.078f;

        struct Print
        {
            public double east,north;
            public Vector2 toe;
            public float level,depth,life,seed,born,runny;
            public bool left;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Stamp4
        {
            public Vector4 frame, shape;
        }

        static readonly int NearMap=Shader.PropertyToID("_TreadNearMap"), FarMap=Shader.PropertyToID("_TreadFarMap"),
            NearFrame=Shader.PropertyToID("_TreadNear"), FarFrame=Shader.PropertyToID("_TreadFar"),
            Stamps=Shader.PropertyToID("_Treads"), Window=Shader.PropertyToID("_TreadWindow");

        readonly Print[] trail=new Print[Capacity];
        readonly Stamp4[] batch=new Stamp4[Capacity];
        readonly SeaState sea=new();
        Expedition game;
        FloraField field;
        Material sole;
        GraphicsBuffer strikes;
        CommandBuffer commands;
        MaterialPropertyBlock block;
        Map near, far;
        int next, planet;
        uint seed;
        float refresh, wait, late;
        int farSeen, wideSeen;
        bool dirty, rolled, passing, turn;

        public int Count { get; private set; }
        public int Total => Left+Right;
        public int Left { get; private set; }
        public int Right { get; private set; }

        sealed class Map
        {
            readonly float span;
            readonly int size, texture, frame;
            readonly RenderTexture height;
            readonly float[] order=new float[Capacity];
            double east=double.NaN, north;

            internal Map(string name,float span,int size,int texture,int frame)
            {
                this.span=span;
                this.size=size;
                this.texture=texture;
                this.frame=frame;
                height=new RenderTexture(new RenderTextureDescriptor(size,size,GraphicsFormat.R16G16_SFloat,GraphicsFormat.None)
                    { useMipMap=true, autoGenerateMips=false })
                    { name=name, wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Trilinear };
                height.Create();
            }

            // Recentre in whole coarse steps so that a print always falls on
            // the same texels and its edges cannot crawl as the pilot walks.
            internal bool Follow(double x,double z)
            {
                if(Math.Abs(x-east)<span*.125 && Math.Abs(z-north)<span*.125) return false;
                double step=span/16;
                east=Math.Round(x/step)*step;
                north=Math.Round(z/step)*step;
                return true;
            }

            internal void Draw(CommandBuffer commands,Material sole,MaterialPropertyBlock block,GraphicsBuffer strikes,
                Print[] trail,int oldest,Stamp4[] batch,int offset,Ruts ruts,int deep)
            {
                int count=0;
                float reach=span*.5f+.5f;
                // Oldest first, so whatever trod here last lies on top.
                for(int i=0;i<Capacity;i++)
                {
                    int slot=(oldest+i)%Capacity;
                    ref var p=ref trail[slot];
                    if(p.life<=0) continue;
                    float x=(float)(p.east-east), z=(float)Math.IEEERemainder(p.north-north,2*Math.PI*OceanWorld.Radius);
                    if(Mathf.Abs(x)>reach || Mathf.Abs(z)>reach) continue;
                    order[count]=p.born;
                    batch[count++]=new Stamp4 {
                        frame=new(x,z,p.toe.x,p.toe.y),
                        shape=new(p.depth*Mathf.SmoothStep(0,1,p.life*1.6f),p.left?-1:1,p.seed,p.runny)
                    };
                }
                commands.SetRenderTarget(height,0);
                commands.ClearRenderTarget(false,true,Color.clear);
                if(count>0) commands.SetBufferData(strikes,batch,0,offset,count);
                block.SetBuffer(Stamps,strikes);
                int drawn=0;
                void Strikes(int until)
                {
                    if(until<=drawn) return;
                    block.SetVector(Window,new Vector4(2/span,span/size,offset+drawn,0));
                    commands.DrawProcedural(Matrix4x4.identity,sole,0,MeshTopology.Triangles,6,until-drawn,block);
                    drawn=until;
                }
                for(int b=ruts.First(east,north,reach,deep);b>=0;b=ruts.Next(b,east,north,reach))
                {
                    int older=drawn;
                    while(older<count && order[older]<=ruts.Born(b)) older++;
                    Strikes(older);
                    ruts.Draw(commands,b,east,north,span,span/size);
                }
                Strikes(count);
                commands.GenerateMips(height);
            }

            internal void Bind(double shipEast,double shipNorth)
            {
                Shader.SetGlobalTexture(texture,height);
                Shader.SetGlobalVector(frame,new Vector4((float)(east-shipEast),
                    (float)Math.IEEERemainder(north-shipNorth,2*Math.PI*OceanWorld.Radius),1/span,span/size));
            }

            internal void Forget() => east=double.NaN;

            internal void Release()
            {
                height.Release();
                Destroy(height);
            }
        }

        double East => game.Latitude*OceanWorld.Radius;
        double North => game.SurfaceAngle*OceanWorld.Radius;

        void Awake()
        {
            game=GetComponent<Expedition>();
            field=game.weather.GetComponent<FloraField>();
            ruts=new Ruts();
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) return;
            var shader=Resources.Load<Shader>("BootTread");
            if(!shader || !shader.isSupported)
            {
                Debug.LogError("BootTread is missing or unsupported. Boots leave no impressions.",this);
                return;
            }
            sole=new Material(shader);
            strikes=new GraphicsBuffer(GraphicsBuffer.Target.Structured,2*Capacity,Marshal.SizeOf<Stamp4>());
            commands=new CommandBuffer { name="Boot impressions" };
            block=new MaterialPropertyBlock();
            near=new Map("Impressions underfoot",NearSpan,NearSize,NearMap,NearFrame);
            far=new Map("Impressions nearby",FarSpan,FarSize,FarMap,FarFrame);
        }

        // Returns the depth of the new print, so the boot can stand in it.
        public static float Stamp(Expedition game,Vector3 sole,Vector3 forward,bool left) =>
            game.Outside && !game.InOrbit ? Stamp(game,sole,forward,left,game.transform.up,false) : 0;

        internal static float Stamp(Expedition game,Vector3 sole,Vector3 forward,bool left,Vector3 up,bool remote)
        {
            float reach=remote?.32f:.17f;
            if(!Physics.Raycast(sole+up*reach,-up,out var hit,2*reach,Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) || Vector3.Dot(hit.normal,up)<.72f || !GroundBed.Terrain(hit.collider)) return 0;
            if(!game.TryGetComponent<Footprints>(out var tracks))
                tracks=game.gameObject.AddComponent<Footprints>();
            return tracks.Contact(hit,forward,left,remote);
        }

        void Tide()
        {
            int current=OceanWorld.World;
            uint key=OceanWorld.Seed(current);
            if(planet!=current || seed!=key)
            {
                Array.Clear(trail,0,trail.Length);
                next=Count=0;
                ruts.Clear();
                planet=current;
                seed=key;
                near?.Forget();
                far?.Forget();
                dirty=true;
            }
            sea.Sample(East,North,game.weather.Airflow,game.weather.Airflow.SeaTime);
        }

        float Contact(RaycastHit hit,Vector3 forward,bool left,bool remote)
        {
            Tide();
            var p=game.Rotation*hit.point;
            float level=p.y+game.Local.Position.y;
            if(Clearance(p)<=.006f) return 0;
            if(field) field.Step(hit.point,forward);
            if(!remote) game.Crew?.Get<CrewTracks>()?.Strike(hit.point,forward,left);
            var normal=game.Rotation*hit.normal;
            var toe=Vector3.ProjectOnPlane(game.Rotation*forward,normal);
            var heading=new Vector2(toe.x,toe.z);
            if(heading.sqrMagnitude<1e-6f) return 0;
            if(left) Left++; else Right++;
            double east=East+p.x, north=North+p.z;
            var bed=GroundBed.Read(game,hit);
            // The wind packs level sand. Grains that slid down a lee face lie loose.
            float loose=bed.Dune*Mathf.InverseLerp(.93f,.88f,normal.y);
            float depth=Mathf.Lerp(Sinkage,SlipSinkage,loose)*bed.Give;
            // Bare rock takes nothing, however hard the step.
            if(depth<.001f) return 0;
            if(trail[next].life<=0) Count++;
            trail[next]=new Print { east=east, north=north, toe=heading.normalized, level=level, depth=depth,
                life=1, seed=Mathf.Repeat(Total*.618034f,1), born=Time.time,
                runny=bed.Surface==GroundBed.Kind.Sand ? 1-bed.Crisp : -bed.Stones, left=left };
            next=(next+1)%Capacity;
            dirty=true;
            return depth;
        }

        void LateUpdate()
        {
            if(!game || Count==0 && !ruts.Any) return;
            Tide();
            float dt=game.Paused ? 0 : Time.deltaTime;
            refresh+=dt;
            // Prints erode over minutes. Rain softens them within one or two
            // and the sea takes them in seconds. Settle the books once a second.
            if(refresh>=1)
            {
                float rain=game.weather.LocalAir.Rain;
                foreach(ref var p in trail.AsSpan())
                {
                    if(p.life<=0) continue;
                    var offset=new Vector3((float)(p.east-East),0,
                        (float)Math.IEEERemainder(p.north-North,2*Math.PI*OceanWorld.Radius));
                    // Beyond the loaded coast there is no sea level to compare.
                    float clearance=offset.sqrMagnitude<200*200 ? p.level+OpenOcean.Draft-sea.Surface(offset) : 1;
                    p.life-=refresh*(.0011f+.011f*rain+.16f*Mathf.InverseLerp(.24f,0,clearance));
                    if(p.life>0 && clearance>0) continue;
                    p=default;
                    Count--;
                }
                ruts.Erode(refresh*(.0011f+.011f*rain));
                refresh=0;
                // The broad maps follow in their own turns, never all at once.
                // The last print to go still has to leave both.
                rolled=true;
                dirty|=Count==0 && !ruts.Any;
                farSeen=wideSeen=-1;
            }
            ruts.Wash(this);
            if(near==null) return;
            ruts.Upload();
            var eye=game.Rotation*game.eyes.transform.position;
            double x=East+eye.x, z=North+eye.z;
            // A fresh ribbon starts under the wheels, where only the near map
            // is read. The broad maps take turns to catch up behind the rider.
            bool close=near.Follow(x,z), broad=far.Follow(x,z), wide=ruts.Follow(x,z);
            // Someone riding past at a distance needs them under the wheels.
            wait-=Time.deltaTime;
            late+=Time.deltaTime;
            broad|=passing && late>.025f;
            if(wait<=0)
            {
                if(turn) wide|=ruts.Any && ruts.Version!=wideSeen;
                else broad|=ruts.Version!=farSeen;
                turn=!turn;
                wait=.06f;
            }
            if(close || broad || wide || dirty || rolled)
            {
                commands.Clear();
                if(close || dirty || rolled) near.Draw(commands,sole,block,strikes,trail,next,batch,0,ruts,Buried);
                if(broad || dirty)
                {
                    far.Draw(commands,sole,block,strikes,trail,next,batch,Capacity,ruts,Ruts.Blocks);
                    farSeen=ruts.Version;
                    late=0;
                    passing=false;
                }
                if(wide)
                {
                    ruts.DrawWide(commands);
                    wideSeen=ruts.Version;
                }
                Graphics.ExecuteCommandBuffer(commands);
                dirty=rolled=false;
            }
            ruts.Bind(East,North);
            near.Bind(East,North);
            far.Bind(East,North);
        }

        void OnDisable()
        {
            Shader.SetGlobalVector(NearFrame,Vector4.zero);
            Shader.SetGlobalVector(FarFrame,Vector4.zero);
            Ruts.Unbind();
        }

        void OnDestroy()
        {
            near?.Release();
            far?.Release();
            ruts?.Dispose();
            strikes?.Release();
            commands?.Release();
            if(sole) Destroy(sole);
        }
    }
}

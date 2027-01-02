using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Boot strikes held in planet metres. The wheel tracks of WheelRuts.cs and
    // the ship's marks of HeavyMarks.cs are drawn with them in the order they
    // were made. Two height maps around the observer are redrawn from the lists
    // whenever they change. The terrain shader marches its view and sun rays
    // through them, so a print has walls, a raised rim and its own shadow. The
    // physical triangles stay where they are.
    public sealed partial class Footprints : MonoBehaviour
    {
        // The wearer's own trail, and a ring of its own for everyone else, or a
        // busy square would wipe out the way home within a second.
        internal const int Own=768, Others=512, Capacity=Own+Others;
        // Prints other people may add in a second and in one breath, and how
        // far off a new one is worth finding the ground for.
        const float Tread=24, Burst=8, Earshot=40;
        // Theirs reach the maps this often, except right beside the wearer.
        const float Settle=.2f;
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
            public bool left, under;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Stamp4
        {
            public Vector4 frame, shape;
        }

        static readonly int NearMap=Shader.PropertyToID("_TreadNearMap"), FarMap=Shader.PropertyToID("_TreadFarMap"),
            NearFrame=Shader.PropertyToID("_TreadNear"), FarFrame=Shader.PropertyToID("_TreadFar"),
            Stamps=Shader.PropertyToID("_Treads"), Window=Shader.PropertyToID("_TreadWindow");

        Print[] trail=new Print[Capacity];
        // Nothing rubs out a print where no wind blows. Come back later and
        // the trail is still there.
        readonly Dictionary<(int,uint),(Print[] trail,int next,int theirs,int count)> kept=new();
        readonly Stamp4[] batch=new Stamp4[Capacity];
        readonly SeaState sea=new();
        Expedition game;
        FloraField field;
        Material sole;
        GraphicsBuffer strikes;
        CommandBuffer commands;
        MaterialPropertyBlock block;
        Map near, far;
        int next, theirs=Own, planet;
        float allowance=Burst, stirred;
        bool stir;
        uint seed;
        float refresh, faded, wait, late, unsettled;
        int farSeen, wideSeen, dentSeen;
        int Version => ruts.Version+dents.Version;
        bool dirty, rolled, passing, washing, turn, below;

        public int Count { get; private set; }
        public int Total => Left+Right;
        public int Left { get; private set; }
        public int Right { get; private set; }

        // The terrain reads signed height and packing at all three ranges.
        // RG half keeps both in four bytes even where signed RGBA8 cannot blend.
        static RenderTexture ImpressionMap(string name,int size)
        {
            var map=new RenderTexture(new RenderTextureDescriptor(size,size,GraphicsFormat.R16G16_SFloat,GraphicsFormat.None)
                { useMipMap=true, autoGenerateMips=false })
                { name=name, wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Trilinear };
            map.Create();
            return map;
        }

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
                height=ImpressionMap(name,size);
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
                Print[] trail,int oldest,int theirs,Stamp4[] batch,int offset,Ruts ruts,int deep,Dents dents,bool under)
            {
                int count=0;
                float reach=span*.5f+.5f;
                // Oldest first across both rings, so whatever trod here last
                // lies on top.
                for(int i=0,j=0;i<Own || j<Others;)
                {
                    int mine=(oldest+i)%Own, other=Own+(theirs-Own+j)%Others;
                    bool own=j==Others || i<Own && (trail[mine].life<=0 || trail[other].life>0 && trail[mine].born<=trail[other].born);
                    if(own) i++; else j++;
                    ref var p=ref trail[own ? mine : other];
                    if(p.life<=0 || p.under!=under) continue;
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
                void Before(float time)
                {
                    int older=drawn;
                    while(older<count && order[older]<=time) older++;
                    Strikes(older);
                }
                // No wheel or keel has been in a tunnel yet. Their marks lie on the roof.
                int dent=under ? -1 : dents.Next(-1,east,north,reach);
                void Heavy(float time)
                {
                    for(;dent>=0 && dents.At(dent).born<=time;dent=dents.Next(dent,east,north,reach))
                    {
                        Before(dents.At(dent).born);
                        dents.Draw(commands,dent,east,north,span,span/size);
                    }
                    Before(time);
                }
                for(int b=under ? -1 : ruts.First(east,north,reach,deep);b>=0;b=ruts.Next(b,east,north,reach))
                {
                    Heavy(ruts.Born(b));
                    ruts.Draw(commands,b,east,north,span,span/size);
                }
                Heavy(float.PositiveInfinity);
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
            dents=new Dents();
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

        void OnEnable()
        {
            ImpactField.Changed+=Turned;
            GroundLedger.Published+=Turned;
        }

        // Tiles publish the new ground over the next moments, so keep looking.
        void Turned(int world,double x,double z,float radius) { if(world==planet) unsettled=3; }

        // A hull, a blade or falling soil has moved the ground since. A print on
        // the floor of a tunnel is measured there and not against the roof.
        static bool Gone(double east,double north,float level) =>
            OceanWorld.TryFloor(east,north,out float now) && Mathf.Abs(now-level)>.05f && !GroundLedger.Carries(east,level,north);

        // Returns the depth of the new print, so the boot can stand in it.
        public static float Stamp(Expedition game,Vector3 sole,Vector3 forward,bool left) =>
            game.Outside && !game.InOrbit ? Stamp(game,sole,forward,left,game.transform.up,false,game.Feet?.Pace>3.4f) : 0;

        internal static float Stamp(Expedition game,Vector3 sole,Vector3 forward,bool left,Vector3 up,bool remote,bool running=false,int peer=0)
        {
            float reach=remote?.32f:.17f;
            if(remote && (sole-game.eyes.transform.position).sqrMagnitude>Earshot*Earshot) return 0;
            if(remote && game.TryGetComponent<Footprints>(out var land) && land.allowance<1 &&
                game.Feet?.boots.MayHear(peer,sole,reach)!=true) return 0;
            if(!Physics.Raycast(sole+up*reach,-up,out var hit,2*reach,Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) || Vector3.Dot(hit.normal,up)<.72f || !GroundBed.Terrain(hit.collider)) return 0;
            if(!game.TryGetComponent<Footprints>(out var tracks))
                tracks=game.gameObject.AddComponent<Footprints>();
            return tracks.Contact(hit,forward,left,remote,running,peer);
        }

        void Tide()
        {
            int current=OceanWorld.World;
            uint key=OceanWorld.Seed(current);
            if(planet!=current || seed!=key)
            {
                if(!OceanWorld.HasAir(planet) && Count>0) kept[(planet,seed)]=(trail,next,theirs,Count);
                if(kept.Remove((current,key),out var old)) (trail,next,theirs,Count)=old;
                else (trail,next,theirs,Count)=(new Print[Capacity],0,Own,0);
                ruts.Clear();
                dents.Clear();
                planet=current;
                seed=key;
                near?.Forget();
                far?.Forget();
                dirty=true;
            }
            sea.Sample(East,North,game.weather.Airflow,game.weather.Airflow.SeaTime);
        }

        float Contact(RaycastHit hit,Vector3 forward,bool left,bool remote,bool running,int peer)
        {
            Tide();
            var p=game.Rotation*hit.point;
            float level=p.y+game.Local.Position.y;
            bool under=GroundLedger.Cover(East+p.x,level,North+p.z)>0;
            if(!under && !OceanWorld.DryPit(East+p.x,North+p.z) && Clearance(p)<-Scour.Deepest) return 0;
            bool soundOnly=remote && allowance<1;
            if(!soundOnly && field) field.Step(hit.point,forward,remote,running);
            if(!remote) game.Crew?.Get<CrewTracks>()?.Strike(hit.point,forward,left,running);
            var normal=game.Rotation*hit.normal;
            var toe=Vector3.ProjectOnPlane(game.Rotation*forward,normal);
            var heading=new Vector2(toe.x,toe.z);
            if(heading.sqrMagnitude<1e-6f) return 0;
            double east=East+p.x, north=North+p.z;
            var bed=GroundBed.Read(game,hit);
            if(remote) game.Feet?.boots.Nearby(peer,hit,running,bed.Surface);
            if(soundOnly) return 0;
            if(left) Left++; else Right++;
            // The wind packs level sand. Grains that slid down a lee face lie loose.
            float loose=bed.Dune*Mathf.InverseLerp(.93f,.88f,normal.y);
            float depth=Mathf.Lerp(Sinkage,SlipSinkage,loose)*bed.Give;
            // Bare rock takes nothing, however hard the step.
            if(depth<.001f) return 0;
            // The floor of a ship's mark is packed. A boot goes down to it and
            // no farther, and leaves no banks that would fill the hole.
            float floor=dents.Floor(east,north);
            if(floor>.6f*depth) return floor;
            // Two centimetres of grains leave ahead of the toe.
            if(!OceanWorld.HasAir(planet)) game.weather.exhaust.Regolith.Kick(p,toe.normalized*1.5f+Vector3.up*.75f,16,1.1f);
            ref int slot=ref remote ? ref theirs : ref next;
            if(trail[slot].life<=0) Count++;
            trail[slot]=new Print { east=east, north=north, toe=heading.normalized, level=level, depth=depth,
                life=1, seed=Mathf.Repeat(Total*.618034f,1)-(!remote && PilotBody.Undressed?1:0), // Below zero is a sock.
                born=Time.time,
                runny=bed.Surface==GroundBed.Kind.Sand ? 1-bed.Crisp : -bed.Stones, left=left, under=under };
            if(!remote) { next=(next+1)%Own; dirty=true; return depth; }
            theirs=Own+(theirs+1-Own)%Others;
            allowance--;
            if((hit.point-game.eyes.transform.position).sqrMagnitude<4*4) dirty=true;
            else stir=true;
            return depth;
        }

        // Beyond the loaded coast there is no sea level to compare.
        static bool CanWash(in Print p,Vector3 offset) => !p.under && offset.sqrMagnitude<200*200;

        void LateUpdate()
        {
            // A settling shoe may have discarded the last provisional dent.
            bool cleared=near!=null && !dents.Any && dents.Version!=dentSeen;
            if(!game || Count==0 && kept.Count==0 && !ruts.Any && !dents.Any && !cleared) return;
            dirty|=cleared;
            Tide();
            float dt=game.Halted ? 0 : Time.deltaTime;
            refresh+=dt;
            allowance=Mathf.Min(Burst,allowance+Tread*dt);
            // Drawing the maps costs the same for one new print as for fifty.
            stirred+=dt;
            if(stir && stirred>=Settle) { dirty=true; stir=false; stirred=0; }
            // Prints erode over minutes. Rain softens them within one or two
            // and the sea takes them in a few waves. Settle the books once a
            // second, and more often while a sheet runs over one.
            bool bare=false;
            if(refresh>=1 && !OceanWorld.HasAir(planet)) refresh=0;
            if(refresh>=(washing ? .25f : 1))
            {
                washing=false;
                bool tracks=ruts.Any || dents.Any, worn=Count>0 || ruts.Any;
                // Falling snow fills them about half as fast as rain.
                float rain=game.weather.LocalAir.Rain+.5f*(game.weather.Snow?.Air.Fall ?? 0), wear=refresh*(.0011f+.011f*rain);
                bool turned=unsettled>0;
                unsettled-=refresh;
                foreach(ref var p in trail.AsSpan())
                {
                    if(p.life<=0) continue;
                    var offset=new Vector3((float)(p.east-East),0,
                        (float)Math.IEEERemainder(p.north-North,2*Math.PI*OceanWorld.Radius));
                    float clearance=CanWash(p,offset) && !OceanWorld.DryPit(p.east,p.north) ? p.level+OpenOcean.Draft-sea.Surface(offset) : 1;
                    float taken=refresh*Scour.Rate(clearance);
                    washing|=clearance<0;
                    p.life-=wear+taken;
                    // Loose grains run back into the hole and round it off.
                    if(p.runny>=0) p.runny=Mathf.MoveTowards(p.runny,1,2*taken);
                    if(p.life>0 && !(turned && Gone(p.east,p.north,p.level))) continue;
                    p=default;
                    Count--;
                }
                ruts.Erode(wear);
                if(turned) ruts.Turn(this);
                worn|=dents.Erode(this,refresh,wear,turned) || turned;
                washing|=ruts.Washed;
                faded+=refresh;
                refresh=0;
                // The broad maps follow in their own turns, never all at once.
                // Under a parked ship nothing changes and nothing is redrawn.
                if(worn)
                {
                    rolled=true;
                    if(faded>=1) (farSeen,wideSeen,faded)=(-1,-1,0);
                }
                // The last mark to go still has to leave every map.
                bare=tracks && !ruts.Any && !dents.Any;
                dirty|=turned || worn && Count==0 && !ruts.Any && !dents.Any;
            }
            ruts.Wash(this);
            if(near==null) return;
            ruts.Upload();
            var eye=game.Rotation*game.eyes.transform.position;
            double x=East+eye.x, z=North+eye.z;
            // The maps are flat. In a tunnel they hold the prints on its floor,
            // and outside those on the ground above it.
            bool under=GroundLedger.Cover(x,game.Local.Position.y+eye.y,z)>0;
            if(under!=below) { below=under; dirty=true; }
            // A fresh ribbon starts under the wheels, where only the near map
            // is read. The broad maps take turns to catch up behind the rider.
            bool close=near.Follow(x,z), broad=far.Follow(x,z), wide=ruts.Follow(x,z) || bare || cleared;
            // Someone riding past at a distance needs them under the wheels.
            wait-=Time.deltaTime;
            late+=Time.deltaTime;
            broad|=passing && late>.025f;
            if(wait<=0)
            {
                if(turn) wide|=(ruts.Any || dents.Any) && Version!=wideSeen;
                else broad|=Version!=farSeen;
                turn=!turn;
                wait=.06f;
            }
            rolled|=dents.Version!=dentSeen;
            if(close || broad || wide || dirty || rolled)
            {
                commands.Clear();
                dents.Begin();
                dentSeen=dents.Version;
                if(close || dirty || rolled) near.Draw(commands,sole,block,strikes,trail,next,theirs,batch,0,ruts,Buried,dents,under);
                if(broad || dirty)
                {
                    far.Draw(commands,sole,block,strikes,trail,next,theirs,batch,Capacity,ruts,Ruts.Blocks,dents,under);
                    farSeen=Version;
                    late=0;
                    passing=false;
                }
                if(wide)
                {
                    ruts.DrawWide(commands,dents);
                    wideSeen=Version;
                }
                Graphics.ExecuteCommandBuffer(commands);
                dirty=rolled=false;
            }
            dents.Bind();
            ruts.Bind(East,North);
            near.Bind(East,North);
            far.Bind(East,North);
        }

        void OnDisable()
        {
            ImpactField.Changed-=Turned;
            GroundLedger.Published-=Turned;
            Shader.SetGlobalVector(NearFrame,Vector4.zero);
            Shader.SetGlobalVector(FarFrame,Vector4.zero);
            Ruts.Unbind();
        }

        void OnDestroy()
        {
            near?.Release();
            far?.Release();
            ruts?.Dispose();
            dents?.Dispose();
            strikes?.Release();
            commands?.Release();
            if(sole) Destroy(sole);
        }
    }
}

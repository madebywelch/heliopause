using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Heliopause
{
    // All the ground has to know about a vehicle this frame, in the observer's
    // ship frame. Clear is the daylight under each tyre in metres.
    internal readonly struct RollingGear
    {
        internal readonly Vector3 Position;
        internal readonly Vector4 Clear;
        internal readonly VehicleSpec Spec;
        internal readonly Quaternion Rotation;
        internal readonly float Steer, Throttle, CargoKg;

        internal RollingGear(Vector3 position,Quaternion rotation,float steer,float throttle,float cargoKg,Vector4 clear=default,VehicleSpec spec=null)
        {
            Position=position;
            Rotation=rotation;
            Steer=steer;
            Throttle=throttle;
            CargoKg=cargoKg;
            Clear=clear;
            Spec=spec??VehicleSpec.Trike;
        }
    }

    public abstract partial class Vehicle
    {
        internal RollingGear Gear
        {
            get
            {
                // A wheel that hops or hangs leaves the ground unmarked.
                var clear=default(Vector4);
                for(int i=0;i<Spec.Wheels.Length;i++) clear[i]=InAir?1:Frame.Springs[i].Airborne;
                return new(Root.position,Root.rotation,steer,Throttle,FreightKg,clear,Spec);
            }
        }
    }

    public sealed partial class Footprints
    {
        Ruts ruts;
        // Zero is this pilot, everybody else by one more than their number.
        readonly System.Collections.Generic.Dictionary<int,Rolling> vehicles=new();
        float sap;

        // Called once a frame for every ridden trike in sight. Tracks are laid
        // by each observer from the pose it already has, on the terrain it has
        // loaded, so nothing is sent. Like boot prints they are never saved.
        internal static void Roll(Expedition game,int slot,in RollingGear gear,float dt)
        {
            if(slot<0 || game.InOrbit || game.Hovering || game.Halted) return;
            if(!game.TryGetComponent<Footprints>(out var land)) land=game.gameObject.AddComponent<Footprints>();
            land.Tide();
            int before=land.ruts.Version;
            if(!land.vehicles.TryGetValue(slot,out var wheels)) land.vehicles.Add(slot,wheels=new Rolling());
            land.sap=slot==0 && land.field ? land.field.Stain : 0;
            wheels.Advance(land,gear,dt);
            // Only the rider reports what the wheels ran over. See FloraTread.
            if(slot==0 && land.field) land.field.Wheels(gear,wheels,dt);
            if(land.ruts.Version==before) return;
            float away=(gear.Position-game.eyes.transform.position).magnitude;
            land.rolled|=away<6;
            land.passing|=away is >5 and <28;
        }

        internal Ruts Tracks => ruts;
        internal Rolling Vehicle(int slot) => vehicles.TryGetValue(slot,out var wheels) ? wheels : null;

        // Metres of dry ground above the moving sea.
        float Clearance(Vector3 p) => p.y+game.Local.Position.y+OpenOcean.Draft-sea.Surface(p);

        // Ribbons of joints in planet metres, in a ring of fixed blocks. Each
        // block has its own origin and bounds, so a map replays only what it
        // can see and a long drive uploads only the joints it has just laid.
        internal sealed class Ruts : IDisposable
        {
            internal const int Blocks=128, Span=96;
            const int WideSize=2048, Fading=8;
            const float WideSpan=160;

            [StructLayout(LayoutKind.Sequential)]
            internal struct Joint
            {
                internal Vector4 place; // Offset from the block, heading of the wheel, distance rolled
                internal Vector4 press; // Depth, crispness, stones, half width
                internal Vector4 slip;  // Scrub to the right, smear, dark packing, presence
                internal Vector3 wear;  // Erosion clock at birth, joints back to the previous one, direction
            }

            sealed class Block
            {
                internal double east,north;
                internal Vector2 min,max;
                internal int serial=-1,count,from,to;
                internal float born,low,swept,laid;
            }

            static readonly int Buffer=Shader.PropertyToID("_Ruts"), Window=Shader.PropertyToID("_RutWindow"),
                Origin=Shader.PropertyToID("_RutOrigin"), WideMap=Shader.PropertyToID("_RutWideMap"), WideFrame=Shader.PropertyToID("_RutWide");
            readonly Joint[] joints=new Joint[Blocks*Span];
            readonly float[] levels=new float[Blocks*Span];
            readonly Block[] blocks=new Block[Blocks];
            readonly Material tyre;
            readonly GraphicsBuffer buffer;
            readonly RenderTexture wide;
            double wideEast=double.NaN,wideNorth;
            int serial,tideBlock,tideJoint;
            float clock;

            internal int Count { get; private set; }
            internal int Version { get; private set; }
            internal static int Bytes => Blocks*Span*Marshal.SizeOf<Joint>();
            internal bool Any => Count>0;
            // Whether the sea took from any of them on the last round.
            internal bool Washed { get; private set; }
            bool taking;

            internal Ruts()
            {
                for(int i=0;i<Blocks;i++) blocks[i]=new Block();
                if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) return;
                var shader=Resources.Load<Shader>("TyreTread");
                if(!shader || !shader.isSupported)
                {
                    Debug.LogError("TyreTread is missing or unsupported. Tyres leave no tracks.");
                    return;
                }
                tyre=new Material(shader);
                buffer=new GraphicsBuffer(GraphicsBuffer.Target.Structured,joints.Length,Marshal.SizeOf<Joint>());
                wide=new RenderTexture(new RenderTextureDescriptor(WideSize,WideSize,
                    SystemInfo.GetCompatibleFormat(GraphicsFormat.R8G8B8A8_SNorm,GraphicsFormatUsage.Blend),GraphicsFormat.None)
                    { useMipMap=true, autoGenerateMips=false })
                    { name="Wheel tracks afar", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Trilinear };
                wide.Create();
            }

            internal void Clear()
            {
                foreach(var b in blocks) (b.serial,b.count)=(-1,0);
                Count=0;
                wideEast=double.NaN;
            }

            // The oldest ribbon gives up its place. It has faded by then.
            internal int Open(double east,double north)
            {
                var b=blocks[serial%Blocks];
                Count-=b.count;
                (b.east,b.north,b.serial,b.count,b.from,b.to)=(east,north,serial++,0,Span,0);
                b.min=Vector2.positiveInfinity;
                b.max=Vector2.negativeInfinity;
                b.low=float.PositiveInfinity;
                b.born=b.swept=Time.time;
                return b.serial;
            }

            internal bool Holds(int block,int more) => block>=0 && blocks[block%Blocks] is var b && b.serial==block && b.count+more<=Span;

            internal int Add(int block)
            {
                var b=blocks[block%Blocks];
                Count++;
                return block%Blocks*Span+b.count++;
            }

            internal ref Joint At(int index) => ref joints[index];

            internal void Put(int index,double east,double north,float level,Joint joint)
            {
                var b=blocks[index/Span];
                joint.place.x=(float)(east-b.east);
                joint.place.y=(float)Math.IEEERemainder(north-b.north,2*Math.PI*OceanWorld.Radius);
                joint.wear.x=clock;
                joints[index]=joint;
                levels[index]=level;
                var margin=Vector2.one*.4f;
                b.min=Vector2.Min(b.min,(Vector2)joint.place-margin);
                b.max=Vector2.Max(b.max,(Vector2)joint.place+margin);
                b.low=Mathf.Min(b.low,level);
                b.laid=clock;
                Version++;
                Touch(index);
            }

            internal void Touch(int index)
            {
                var b=blocks[index/Span];
                b.from=Mathf.Min(b.from,index%Span);
                b.to=Mathf.Max(b.to,index%Span+1);
            }

            // Weather wears every track alike, so one clock ages them all.
            internal void Erode(float wear) => clock+=wear;

            // Tracks end where the ground has been moved since.
            internal void Turn(Footprints land)
            {
                for(int k=0;k<Blocks;k++)
                {
                    var b=blocks[k];
                    if(b.serial<0 || clock-b.laid>=1) continue;
                    for(int i=0;i<b.count;i++)
                    {
                        ref var joint=ref joints[k*Span+i];
                        var offset=new Vector2((float)(b.east-land.East)+joint.place.x,
                            (float)Math.IEEERemainder(b.north-land.North,2*Math.PI*OceanWorld.Radius)+joint.place.y);
                        if(clock-joint.wear.x>=1 || offset.sqrMagnitude>200*200 ||
                            !Gone(b.east+joint.place.x,b.north+joint.place.y,levels[k*Span+i])) continue;
                        joint.wear.x=clock-1;
                        Touch(k*Span+i);
                        Version++;
                    }
                }
            }

            // Waves reach only the tracks beside them. Look at a few joints a
            // frame, since the height of the sea takes a while to work out.
            internal void Wash(Footprints land)
            {
                if(tideBlock==0 && tideJoint==0) (Washed,taking)=(taking,false);
                var b=blocks[tideBlock];
                if(b.serial<0 || tideJoint>=b.count || b.low+OpenOcean.Draft-land.sea.Mean>1.8f)
                {
                    b.swept=Time.time;
                    tideBlock=(tideBlock+1)%Blocks;
                    tideJoint=0;
                    return;
                }
                // One look stands for the time since the last, but not for a wave.
                float elapsed=Mathf.Min(2,Time.time-b.swept);
                for(int last=Mathf.Min(b.count,tideJoint+16);tideJoint<last;tideJoint++)
                {
                    int i=tideBlock*Span+tideJoint;
                    var offset=new Vector3((float)(b.east-land.East+joints[i].place.x),0,
                        (float)Math.IEEERemainder(b.north-land.North,2*Math.PI*OceanWorld.Radius)+joints[i].place.y);
                    if(offset.sqrMagnitude>200*200) continue;
                    float clearance=levels[i]+OpenOcean.Draft-land.sea.Surface(offset);
                    float taken=elapsed*Scour.Rate(clearance);
                    if(taken<=0) continue;
                    taking|=clearance<0;
                    joints[i].wear.x-=taken;
                    joints[i].press.y=Mathf.MoveTowards(joints[i].press.y,.1f,1.5f*taken);
                    Touch(i);
                }
            }

            internal void Upload()
            {
                if(buffer==null) return;
                for(int i=0;i<Blocks;i++)
                {
                    var b=blocks[i];
                    if(b.to<=b.from) continue;
                    buffer.SetData(joints,i*Span+b.from,i*Span+b.from,b.to-b.from);
                    (b.from,b.to)=(Span,0);
                }
            }

            // Share of a block's bounds inside a square window.
            float Within(int s,double east,double north,float reach)
            {
                var b=blocks[s%Blocks];
                if(b.serial!=s || b.count==0 || clock-b.laid>=1) return 0;
                float x=(float)(b.east-east), z=(float)Math.IEEERemainder(b.north-north,2*Math.PI*OceanWorld.Radius);
                float w=Mathf.Min(x+b.max.x,reach)-Mathf.Max(x+b.min.x,-reach), h=Mathf.Min(z+b.max.y,reach)-Mathf.Max(z+b.min.y,-reach);
                return w>0 && h>0 ? w*h/((b.max.x-b.min.x)*(b.max.y-b.min.y)) : 0;
            }

            // Oldest block worth replaying in a square window. Someone going
            // round in circles buries the rest, and the replay stays bounded.
            // Only what lies inside counts, or loops beside an old track
            // would erase it.
            internal int First(double east,double north,float reach,float most)
            {
                int first=-1;
                for(int s=serial-1;s>=Mathf.Max(0,serial-Blocks) && most>0;s--)
                    if(Within(s,east,north,reach) is >0 and var share) (first,most)=(s,most-share);
                return first;
            }

            // Next in order of age.
            internal int Next(int after,double east,double north,float reach)
            {
                for(int s=after+1;s<serial;s++) if(Within(s,east,north,reach)>0) return s;
                return -1;
            }

            internal float Born(int block) => blocks[block%Blocks].born;

            internal void Draw(CommandBuffer commands,int block,double east,double north,float span,float texel,int pass=0)
            {
                if(!tyre) return;
                var b=blocks[block%Blocks];
                commands.SetGlobalBuffer(Buffer,buffer);
                commands.SetGlobalVector(Window,new Vector4(2/span,texel,block%Blocks*Span,clock));
                commands.SetGlobalVector(Origin,new Vector4((float)(b.east-east),
                    (float)Math.IEEERemainder(b.north-north,2*Math.PI*OceanWorld.Radius),
                    Mathf.Clamp01((block+Blocks-serial+1-blocks[(serial-1)%Blocks].count/(float)Span)/Fading),0));
                commands.DrawProcedural(Matrix4x4.identity,tyre,pass,MeshTopology.Triangles,6,b.count);
            }

            internal bool Follow(double east,double north)
            {
                if(Math.Abs(east-wideEast)<WideSpan/16 && Math.Abs(north-wideNorth)<WideSpan/16) return false;
                const double step=WideSpan/16;
                wideEast=Math.Round(east/step)*step;
                wideNorth=Math.Round(north/step)*step;
                return true;
            }

            // Tone, slope and flattened turf for the eighty metres in which a
            // rut is still wider than a pixel but its tread is not.
            internal void DrawWide(CommandBuffer commands,Dents dents)
            {
                if(!tyre) return;
                commands.SetRenderTarget(wide,0);
                commands.ClearRenderTarget(false,true,Color.clear);
                for(int b=First(wideEast,wideNorth,WideSpan*.5f,Blocks);b>=0;b=Next(b,wideEast,wideNorth,WideSpan*.5f))
                    Draw(commands,b,wideEast,wideNorth,WideSpan,WideSpan/WideSize,1);
                for(int d=dents.Next(-1,wideEast,wideNorth,WideSpan*.5f);d>=0;d=dents.Next(d,wideEast,wideNorth,WideSpan*.5f))
                    dents.Draw(commands,d,wideEast,wideNorth,WideSpan,WideSpan/WideSize,1);
                commands.GenerateMips(wide);
            }

            internal void Bind(double shipEast,double shipNorth)
            {
                if(!wide || double.IsNaN(wideEast)) return;
                Shader.SetGlobalTexture(WideMap,wide);
                Shader.SetGlobalVector(WideFrame,new Vector4((float)(wideEast-shipEast),
                    (float)Math.IEEERemainder(wideNorth-shipNorth,2*Math.PI*OceanWorld.Radius),1/WideSpan,WideSpan/WideSize));
            }

            internal static void Unbind() => Shader.SetGlobalVector(WideFrame,Vector4.zero);

            public void Dispose()
            {
                buffer?.Release();
                if(wide)
                {
                    wide.Release();
                    Destroy(wide);
                }
                if(tyre) Destroy(tyre);
            }
        }

        // One vehicle and the three pens it draws with. Speed, braking and
        // cornering come from the pose alone, so a crewmate's trike digs as
        // the rider's own does.
        internal sealed class Rolling
        {
            const float Deepest=.043f, Limit=.052f;
            const float Stride=.2f, Longest=.5f, Bend=4;

            // Under one tyre at one instant.
            struct Touch
            {
                internal bool on;
                internal double east,north;
                internal float level,yaw,depth,smear;
                internal Ruts.Joint joint;
            }

            struct Pen
            {
                internal bool down;
                internal int anchor,contact,tip;
                internal float rolled,direction,radius;
                internal Touch start,last;
            }

            Pen[] pens=new Pen[3];
            VehicleSpec spec=VehicleSpec.Trike;
            double east,north;
            float level,steer,speed,accel,sway,rest;
            Quaternion facing;
            int block=-1,frame=-2,world;
            bool settled;
            internal float Kilograms { get; private set; }

            // The pose of a vehicle that somebody rode in the last frame or two.
            internal bool Live(Footprints land,out Vector3 at)
            {
                at=default;
                if(frame<Time.frameCount-2 || world!=OceanWorld.World) return false;
                at=Quaternion.Inverse(land.game.Rotation)*new Vector3((float)(east-land.East),level-land.game.Local.Position.y,
                    (float)Math.IEEERemainder(north-land.North,2*Math.PI*OceanWorld.Radius));
                return true;
            }

            // Three wheels in step would print the same lumps side by side.
            internal Rolling()
            {
                for(int i=0;i<pens.Length;i++) pens[i].rolled=(149+307*i)*TreadPitch;
            }

            internal Vector4 Weight { get; private set; }
            internal float Slip { get; private set; }
            internal float Speed => speed;
            internal float Depth(int wheel) => pens[wheel].down ? pens[wheel].last.depth : 0;
            internal float Smear(int wheel) => pens[wheel].down ? pens[wheel].last.smear : 0;

            // Weight on each contact in kilograms, both cells fitted. Braking
            // and a descent lean on the front, the cases on the rear.
            internal static Vector4 Load(float cargoKg,float forward,float sideways,VehicleSpec spec=null)
            {
                spec??=VehicleSpec.Trike;
                float bare=spec.Kilograms(0,CellLedger.Bays),pilot=spec.RiderKg;
                var bed=spec.Cargo[0];
                float mass=bare+pilot+cargoKg;
                float balance=(bare*spec.Body.Z+pilot*spec.Rider.Z+cargoKg*bed.Z)/mass;
                float height=(bare*spec.Body.Y+pilot*spec.Rider.Y+cargoKg*bed.Y)/mass;
                float front=Mathf.Clamp(mass*(.5f+(balance-Mathf.Clamp(forward,-.5f,.5f)*height)/spec.Base),0,mass);
                float lean=Mathf.Clamp(sideways*height/spec.Track,-.6f,.6f);
                var load=default(Vector4);
                for(int i=0;i<spec.Wheels.Length;i++)
                {
                    var w=spec.Wheels[i];
                    float axle=w.Z>0?front:mass-front, half=.5f*axle;
                    load[i]=w.X==0?axle:w.X<0?half+half*lean:half-half*lean;
                }
                return load;
            }

            void Lift()
            {
                for(int i=0;i<pens.Length;i++) pens[i].down=false;
            }

            internal void Advance(Footprints land,in RollingGear gear,float dt)
            {
                if(!(dt>0) || !float.IsFinite(gear.Position.sqrMagnitude)) return;
                var game=land.game;
                var p=game.Rotation*gear.Position;
                double x=land.East+p.x, z=land.North+p.z;
                float y=game.Local.Position.y+p.y;
                var pose=game.Rotation*gear.Rotation;
                var step=new Vector3((float)(x-east),y-level,(float)Math.IEEERemainder(z-north,2*Math.PI*OceanWorld.Radius));
                // A mount, a boarding or a jump in a peer's pose starts afresh.
                bool fresh=spec!=gear.Spec || frame<Time.frameCount-2 || world!=OceanWorld.World || step.sqrMagnitude>2.5f*2.5f;
                if(fresh)
                {
                    if(pens.Length!=gear.Spec.Wheels.Length) pens=new Pen[gear.Spec.Wheels.Length];
                    spec=gear.Spec;
                    Lift();
                    block=-1;
                    step=Vector3.zero;
                    (facing,steer)=(pose,gear.Steer);
                    speed=accel=sway=rest=0;
                    settled=false;
                }
                frame=Time.frameCount;
                Kilograms=spec.Kilograms(0,CellLedger.Bays)+spec.RiderKg+gear.CargoKg;
                world=OceanWorld.World;
                Vector3 up=pose*Vector3.up, ahead=pose*Vector3.forward;
                float now=Vector3.Dot(step,ahead)/dt;
                float turn=Vector3.Dot(Vector3.Cross(facing*Vector3.forward,ahead),up)/dt;
                float ease=1-Mathf.Exp(-dt/.07f);
                accel+=((now-speed)/dt-accel)*ease;
                sway+=(turn*now-sway)*ease;
                speed=now;
                bool still=Mathf.Abs(now)<.015f && Mathf.Abs(turn)<.02f;
                rest=still?rest+dt:0;
                // Standing weight works the tyre in a little farther, once.
                bool sink=rest>.3f && !settled;
                if(still && !fresh && !sink) return;
                settled=sink || still && settled;

                float gravity=Mathf.Max(.5f,Orbit.GravityAt(game.Altitude));
                float brake=Mathf.InverseLerp(6.5f,10,-accel*Mathf.Sign(now))*Mathf.InverseLerp(.05f,.6f,Mathf.Abs(now));
                float spin=Mathf.Abs(gear.Throttle)*Mathf.InverseLerp(1.6f,3.6f,Mathf.Abs(accel))*Mathf.InverseLerp(4,.8f,Mathf.Abs(now));
                float scrub=Mathf.Clamp(sway/11,-1,1);
                var load=Load(gear.CargoKg,accel/Mathf.Max(gravity,6)+ahead.y,sway/Mathf.Max(gravity,9),spec);
                (Weight,Slip)=(load,Mathf.Max(Mathf.Max(brake,spin),Mathf.Abs(scrub)));
                var from=new Vector3((float)(east-land.East),level-game.Local.Position.y,(float)(z-land.North)-step.z);
                if(fresh) from=p;
                int n=Mathf.Clamp(Mathf.CeilToInt(step.magnitude/Stride),1,16);
                var inverse=Quaternion.Inverse(game.Rotation);
                for(int k=1;k<=n;k++)
                {
                    float t=(float)k/n;
                    var at=inverse*Vector3.Lerp(from,p,t);
                    var turned=inverse*Quaternion.Slerp(facing,pose,t);
                    float bar=Mathf.Lerp(steer,gear.Steer,t);
                    if(!land.ruts.Holds(block,3*pens.Length)) Reopen(land.ruts,x,z);
                    for(int i=0;i<pens.Length;i++)
                    {
                        var w=spec.Wheels[i];
                        var hub=at+turned*new Vector3(w.X,0,w.Z);
                        float slip=Mathf.Max(Mathf.Max(brake,w.Drive>0?spin:0),Mathf.Abs(scrub));
                        var heading=turned*Quaternion.Euler(0,spec.Turn(i,bar,speed),0)*Vector3.forward;
                        var touch=gear.Clear[i]>.012f ? default :
                            Press(land,hub,turned*Vector3.up,heading,w.Half,load[i],slip,-scrub,sink);
                        pens[i].radius=w.Radius;
                        Extend(land.ruts,ref pens[i],touch);
                    }
                }
                (east,north,level,facing,steer)=(x,z,y,pose,gear.Steer);
            }

            static Touch Press(Footprints land,Vector3 hub,Vector3 up,Vector3 heading,float half,float kilograms,
                float smear,float lean,bool sink)
            {
                var t=default(Touch);
                var game=land.game;
                const float reach=.35f;
                // From inside the chassis box, which a ray then ignores.
                if(!Physics.Raycast(hub+up*reach,-up,out var hit,reach+.07f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    return t;
                var bed=GroundBed.Read(game,hit);
                if(bed.Give<=.01f) return t;
                var p=game.Rotation*hit.point;
                if(land.Clearance(p)<-Scour.Deepest) return t;
                var way=game.Rotation*heading;
                float weight=Mathf.Clamp(Mathf.Sqrt(kilograms/(2000*half)),.5f,1.25f);
                t.on=true;
                t.east=land.East+p.x;
                t.north=land.North+p.z;
                t.level=p.y+game.Local.Position.y;
                t.yaw=Mathf.Atan2(way.x,way.z);
                t.smear=smear;
                t.depth=Mathf.Min(Limit,Deepest*bed.Give*weight*(1+.35f*smear)*(sink?1.15f:1));
                // Tonnes have packed the floor of a ship's mark. A tyre rolls
                // over it, and drawing its banks there would fill the hole.
                if(land.dents.Floor(t.east,t.north)>.6f*t.depth) return default;
                t.joint.press=new(t.depth,bed.Crisp,bed.Stones,half);
                // A sliding tyre tears down to darker soil.
                t.joint.slip=new(lean,smear,Mathf.Max(Mathf.Lerp(bed.Dark,Mathf.Max(bed.Dark,.7f*bed.Crisp),smear),.8f*land.sap),1);
                return t;
            }

            static float Gap(in Touch a,in Touch b,out Vector2 way)
            {
                way=new((float)(b.east-a.east),(float)Math.IEEERemainder(b.north-a.north,2*Math.PI*OceanWorld.Radius));
                return way.magnitude;
            }

            static void Write(Ruts ruts,int index,in Touch t,float rolled,int link,float direction)
            {
                var joint=t.joint;
                joint.place=new(0,0,t.yaw,rolled);
                joint.wear=new(0,link,direction);
                ruts.Put(index,t.east,t.north,t.level,joint);
            }

            // Where the tread leaves the ground, half a contact patch away.
            static Touch Toe(in Touch t,float direction,float radius,out float length)
            {
                var toe=t;
                toe.joint.slip.w=0;
                length=Mathf.Sqrt(2*radius*Mathf.Max(.004f,t.depth));
                toe.east+=Mathf.Sin(t.yaw)*length*direction;
                toe.north+=Mathf.Cos(t.yaw)*length*direction;
                return toe;
            }

            void Lead(Ruts ruts,ref Pen pen,in Touch t)
            {
                Write(ruts,pen.contact,t,pen.rolled,pen.contact-pen.anchor,pen.direction);
                var toe=Toe(t,pen.direction,pen.radius,out float length);
                Write(ruts,pen.tip,toe,pen.rolled+length*pen.direction,pen.tip-pen.contact,pen.direction);
                pen.last=t;
            }

            void Extend(Ruts ruts,ref Pen pen,in Touch t)
            {
                if(!t.on)
                {
                    pen.down=false;
                    return;
                }
                if(!pen.down)
                {
                    // Behind the first contact the tread comes in as it goes out.
                    pen.down=true;
                    pen.direction=speed<0?-1:1;
                    pen.anchor=ruts.Add(block);
                    pen.contact=ruts.Add(block);
                    pen.tip=ruts.Add(block);
                    var heel=Toe(t,-pen.direction,pen.radius,out float length);
                    Write(ruts,pen.anchor,heel,pen.rolled,0,pen.direction);
                    pen.rolled+=length*pen.direction;
                    pen.start=heel;
                    Lead(ruts,ref pen,t);
                    return;
                }
                float moved=Gap(pen.last,t,out var way);
                float direction=way.x*Mathf.Sin(t.yaw)+way.y*Mathf.Cos(t.yaw)<-.002f?-1:moved>.002f?1:pen.direction;
                if(direction!=pen.direction)
                {
                    // Backing up. Keep the wall at the far end and roll back
                    // over the same bed.
                    pen.direction=direction;
                    pen.anchor=ruts.Add(block);
                    Write(ruts,pen.anchor,pen.last,pen.rolled,0,direction);
                    pen.contact=ruts.Add(block);
                    pen.tip=ruts.Add(block);
                    pen.start=pen.last;
                }
                else
                {
                    float length=Gap(pen.start,t,out _);
                    var (a,b)=(pen.start.joint,t.joint);
                    var change=a.press-b.press;
                    var slide=a.slip-b.slip;
                    if(moved>.002f && (length>Longest || Mathf.Abs(Mathf.DeltaAngle(pen.start.yaw*Mathf.Rad2Deg,t.yaw*Mathf.Rad2Deg))>Bend ||
                        Mathf.Abs(change.x)>.003f || Mathf.Abs(change.y)+Mathf.Abs(change.z)>.16f || slide.sqrMagnitude>.03f))
                    {
                        pen.start=pen.last;
                        (pen.anchor,pen.contact)=(pen.contact,pen.tip);
                        pen.tip=ruts.Add(block);
                    }
                }
                pen.rolled=Mathf.Repeat(pen.rolled+moved*direction,1024*TreadPitch);
                Lead(ruts,ref pen,t);
            }

            // Thirty blocks around a 285 mm radius, as in trike.py.
            const float TreadPitch=2*Mathf.PI*.285f/30;

            // Continue every ribbon in a new block. The unfinished ends stay
            // behind as joints that draw nothing.
            void Reopen(Ruts ruts,double x,double z)
            {
                int old=block;
                block=ruts.Open(x,z);
                bool kept=old>=0 && ruts.Holds(old,0);
                for(int i=0;i<pens.Length;i++)
                {
                    ref var pen=ref pens[i];
                    if(!pen.down) continue;
                    if(kept)
                    {
                        ruts.At(pen.contact).wear.y=ruts.At(pen.tip).wear.y=0;
                        ruts.Touch(pen.contact);
                        ruts.Touch(pen.tip);
                    }
                    var (from,last)=(pen.start,pen.last);
                    float back=Gap(from,last,out _);
                    pen.anchor=ruts.Add(block);
                    pen.contact=ruts.Add(block);
                    pen.tip=ruts.Add(block);
                    Write(ruts,pen.anchor,from,pen.rolled-back*pen.direction,0,pen.direction);
                    Lead(ruts,ref pen,last);
                }
            }
        }
    }
}

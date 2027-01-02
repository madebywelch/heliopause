using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    public sealed partial class Footprints
    {
        Dents dents;
        internal Dents Heavy => dents;
        Collider soil;
        readonly RaycastHit[] under=new RaycastHit[16];

        // The underside of a rigid part that bears on the ground, in the
        // observer's ship frame. The origin is its middle, x runs across it, y
        // away from the ground and z along it. A lip bears on its front edge.
        internal readonly struct Sole
        {
            internal readonly Vector3 Position;
            internal readonly Quaternion Rotation;
            internal readonly Vector2 Half;
            internal readonly float Corner;
            internal readonly bool Lip;
            // Which way it goes for each metre that it sinks. A strut leans and
            // a ramp swings, so the drawn part also moves sideways.
            internal readonly Vector3 Way;
            internal readonly float Rim; // Deepest it may sink

            internal Sole(Vector3 position,Quaternion rotation,Vector2 half,float corner,bool lip,Vector3 way=default,float rim=Bearing.Limit)
            {
                Position=position;
                Rotation=rotation;
                Half=half;
                Corner=corner;
                Lip=lip;
                Way=way;
                Rim=rim;
            }

            internal float Area => 4*Half.x*Half.y-2*Corner*Corner;
        }

        // What one heavy part did to the ground: an outline, how deep each part
        // of it went and the mass behind it. It is drawn from these numbers
        // alone, and they are enough to dig the same shape for good.
        internal struct Dent
        {
            internal double east,north;  // Middle of the outline, planet metres
            internal float level,yaw,corner,kilograms;
            internal float floor;        // Ground under the middle. The level belongs to the corner that touched first
            internal Vector2 half,slip;  // Half size, and the way back to first contact
            internal Vector2 drift;      // How far it moved sideways while it sank
            internal Vector4 front,back; // Metres below the untouched ground, four across. Negative hangs clear.
            internal float crisp,stones,dark,hard,shock,life,seed,born;
            internal bool held,lip;

            internal readonly float Deepest => Mathf.Max(Mathf.Max(Mathf.Max(front.x,front.y),Mathf.Max(front.z,front.w)),
                Mathf.Max(Mathf.Max(back.x,back.y),Mathf.Max(back.z,back.w)));

            // Dry dune sand does not darken. There the packing says how flat the
            // ripples were pressed, and under a plate nothing is left of them.
            internal void Lie(in GroundBed bed) => (crisp,stones,dark,hard)=(bed.Crisp,bed.Stones,Mathf.Max(bed.Dark,bed.Dune),bed.Hard);
        }

        // Physics rays, not the drawn relief. The answer is the height of a
        // point above the untouched ground.
        bool Beneath(Vector3 point,Vector3 up,out float gap,out RaycastHit ground,out bool steel)
        {
            const float lift=.8f;
            gap=lift;
            ground=default;
            steel=false;
            int count=Physics.RaycastNonAlloc(point+up*lift,-up,under,2*lift,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            float nearest=float.PositiveInfinity;
            for(int i=0;i<count;i++)
            {
                ref var hit=ref under[i];
                // Steel plates lie on it.
                if(RobotYard.Floors.Contains(hit.collider)) { steel=true; return false; }
                // Asking a collider for its name allocates, so remember the last one.
                if(hit.distance>=nearest || hit.collider!=soil && !GroundBed.Terrain(hit.collider)) continue;
                soil=hit.collider;
                nearest=hit.distance;
                ground=hit;
            }
            if(ground.collider==null) return false;
            gap=nearest-lift;
            return true;
        }

        // How hard the ground under a shoe is, from loose sand at 0 to rock and
        // plate at 1, and the recordings that belong to it.
        internal static float Firmness(Expedition game,Vector3 foot,out string surface)
        {
            if(!game.TryGetComponent<Footprints>(out var land)) land=game.gameObject.AddComponent<Footprints>();
            bool soil=land.Beneath(foot,Quaternion.Inverse(game.Rotation)*Vector3.up,out _,out var hit,out bool steel);
            surface=steel ? "Ramp" : "Rock";
            // What is no terrain is an outcrop.
            if(!soil) return 1;
            var bed=GroundBed.Read(game,hit);
            // Sand under shallow water has no load figure of its own.
            if(bed.Surface==GroundBed.Kind.Shallow) { surface="Mud"; return .3f; }
            surface=VesselAudio.Surface(bed.Surface);
            return Mathf.InverseLerp(.012f,0,bed.Bear);
        }

        // Kilograms that ridden vehicles add to the far edge of a ramp. The
        // ground under it is packed by then and gives only part of the way.
        internal float Crossing(Vector3 hinge,Vector3 tip)
        {
            float sum=0;
            var run=tip-hinge;
            foreach(var vehicle in vehicles.Values)
            {
                if(vehicle==null || !vehicle.Live(this,out var p)) continue;
                float along=Vector3.Dot(p-hinge,run)/run.sqrMagnitude;
                if(along is >0 and <1.08f && (p-hinge-run*along).sqrMagnitude<2.2f*2.2f) sum+=.35f*vehicle.Kilograms*along;
            }
            return sum;
        }

        // How far a part goes in before the ground carries it. Gaps are the
        // heights of its underside above the ground, so a rise takes the load
        // first. Under a flat sole the push grows with depth. Under a slanted
        // lip the contact also grows, so there it goes with the square.
        internal static float Yield(ReadOnlySpan<float> gaps,float even,bool lip)
        {
            float low=float.PositiveInfinity;
            foreach(float gap in gaps) low=Mathf.Min(low,gap);
            if(!(even>0)) return low;
            float high=low+even*(lip?2:gaps.Length);
            float need=(lip?even*even:even)*gaps.Length;
            for(int i=0;i<18;i++)
            {
                float mid=(low+high)*.5f, push=0;
                foreach(float gap in gaps)
                {
                    float d=Mathf.Max(0,mid-gap);
                    push+=lip?d*d:d;
                }
                if(push<need) low=mid;
                else high=mid;
            }
            return high;
        }

        // Depth on level ground. Bear is metres for each tonne on a square metre.
        // Loose ground is held by its own weight, so gravity cancels out.
        internal static float Even(float bear,float kilograms,in Sole sole,float grade) => sole.Lip
            ? Mathf.Sqrt(2*bear*kilograms/(2000*sole.Half.x)*Mathf.Clamp(grade,.10f,.70f))
            : bear*kilograms/(1000*sole.Area);

        // One part of one ship. Everybody works its marks out from the pose and
        // the load that they already see, on the ground that they have loaded.
        internal sealed class Bearing
        {
            internal const float Limit=.092f;
            const float Rate=.11f, Stretch=.9f, Scratch=.012f;
            readonly float[] gaps=new float[8];
            int mark=-1, floorRevision;
            double east,north,restEast,restNorth;
            float clear,fall,worked,review,restLevel,restLoad;
            Vector3 lean;
            bool aloft;
            GroundBed bed;

            // Metres that the drawn part stands below its solid one.
            internal float Depth { get; private set; }
            internal bool Moving { get; private set; }

            // Off the ground, at this height or a little below it in the hole.
            internal float Lift(Expedition game,float height)
            {
                Moving=false;
                // The last frame before contact ends anywhere above the ground,
                // so the speed comes from the one before it.
                float rate=aloft && Time.deltaTime>0 ? (clear-height)/Time.deltaTime : 0;
                float left=mark<0 ? 0 : Mathf.Max(0,Depth-Mathf.Max(0,height));
                if(left==0 || height>.008f) Release(game);
                // Only a part that was seen to come down can land hard.
                (clear,fall)=(height,rate);
                aloft=height is >.004f and <2;
                return left;
            }

            // Nobody is watching any more. The mark stays and starts to age.
            internal void Release(Expedition game)
            {
                if(mark>=0 && game && game.TryGetComponent<Footprints>(out var land)) land.dents.Release(mark);
                mark=-1;
                Depth=review=0;
                Moving=aloft=false;
            }

            internal float Press(Expedition game,in Sole sole,float kilograms,float dt,bool soilOnly=false)
            {
                if(game.InOrbit || !float.IsFinite(sole.Position.sqrMagnitude) || !(kilograms>0)) return Lift(game,1);
                if(!game.TryGetComponent<Footprints>(out var land)) land=game.gameObject.AddComponent<Footprints>();
                var p=game.Rotation*sole.Position;
                double x0=land.East+p.x, z0=land.North+p.z;
                bool alive=mark>=0 && land.dents.Holds(mark);
                // A parked ship asks every frame and gets the same answer.
                var tilt=game.Rotation*(sole.Rotation*Vector3.one);
                float level=p.y+game.Local.Position.y;
                bool samePose=floorRevision==RobotYard.FloorRevision && (tilt-lean).sqrMagnitude<1e-7f &&
                    Math.Abs(x0-restEast)+Math.Abs(z0-restNorth)+Mathf.Abs(level-restLevel)<.0005;
                if(samePose && (alive || mark<0 && Time.time<review) && !Moving && Mathf.Abs(kilograms-restLoad)<1) return Depth;
                bool inspect=soilOnly && (!alive || !samePose || review>0 && Time.time>=review);
                floorRevision=RobotYard.FloorRevision;
                (restEast,restNorth,restLevel,restLoad,lean)=(x0,z0,level,kilograms,tilt);

                var inverse=Quaternion.Inverse(game.Rotation);
                var up=inverse*Vector3.up;
                RaycastHit ground=default;
                float near=float.PositiveInfinity;
                for(int i=0;i<8;i++)
                {
                    float x=(i%4/1.5f-1)*sole.Half.x, z=i<4?sole.Half.y:-sole.Half.y;
                    // Stay inside cut corners.
                    if(sole.Corner>0) (x,z)=(x*.86f,z*.86f);
                    if(!land.Beneath(sole.Position+sole.Rotation*new Vector3(x,0,z),up,out gaps[i],out var hit,out bool steel))
                    {
                        // A rigid shoe cannot sink into soil on one side through steel on the other.
                        if(steel) return Lift(game,1);
                        gaps[i]=.4f;
                    }
                    else
                    {
                        // Swift's rigid plate bridges a seam. A ledge within its
                        // stroke supports the whole shoe, even if soil came first.
                        if(inspect && gaps[i]<=sole.Rim)
                        {
                            var sample=GroundBed.Read(game,hit);
                            if(sample.Surface==GroundBed.Kind.Rock || (sample.Hard>.5f && sample.Surface!=GroundBed.Kind.Shallow))
                            {
                                // Streamed ground can replace a provisional soft
                                // contact during the settling review.
                                if(alive && review>0 && Math.Abs(x0-east)+Math.Abs(z0-north)<.06)
                                    land.dents.Discard(mark);
                                Release(game);
                                review=Time.time+2;
                                return 0;
                            }
                        }
                        if(gaps[i]<near) (near,ground)=(gaps[i],hit);
                    }
                }
                if(near>(soilOnly ? sole.Rim : .05f)) return Lift(game,near);

                // Along the longer side. On a hillside the other one is not
                // square to it when both are seen from above.
                var way=game.Rotation*(sole.Rotation*(sole.Lip?Vector3.right:Vector3.forward));
                float yaw=sole.Lip ? Mathf.Atan2(-way.z,way.x) : Mathf.Atan2(way.x,way.z);
                Vector2 back=new((float)(east-x0),(float)Math.IEEERemainder(north-z0,2*Math.PI*OceanWorld.Radius));
                if(alive && (back.sqrMagnitude>Stretch*Stretch || Mathf.Abs(Mathf.DeltaAngle(yaw*Mathf.Rad2Deg,land.dents.At(mark).yaw*Mathf.Rad2Deg))>3))
                {
                    // It has been dragged on. The old mark is finished.
                    land.dents.Release(mark);
                    alive=false;
                }
                bool fresh=!alive;
                float shock=0;
                if(fresh)
                {
                    land.Tide();
                    bed=GroundBed.Read(game,ground);
                    bool again=false;
                    mark=bed.Surface is GroundBed.Kind.None or GroundBed.Kind.Shallow || land.Clearance(game.Rotation*ground.point)<=.006f ? -1 :
                        land.dents.Open(x0,z0,(game.Rotation*ground.point).y+game.Local.Position.y,yaw,sole,out again);
                    if(mark<0)
                    {
                        // Ask again after a while, not in every frame.
                        review=Time.time+2;
                        Moving=false;
                        return Depth=0;
                    }
                    float closing=aloft && dt>0 ? Mathf.Max(fall,(clear-near)/dt) : 0;
                    shock=sole.Lip ? 0 : Mathf.InverseLerp(1.2f,4.5f,closing);
                    ref var made=ref land.dents.At(mark);
                    if(!again) made.Lie(bed);
                    made.shock=Mathf.Max(made.shock,shock);
                    review=Time.time+.6f;
                    (east,north)=again?(made.east-made.drift.x,made.north-made.drift.y):(x0,z0);
                    back=default;
                    if(again) Depth=0;
                }
                ref var dent=ref land.dents.At(mark);
                if(review>0 && Time.time>=review)
                {
                    // After a jump the ground can arrive a few frames behind the
                    // ship. Look once more at what the part came to rest on.
                    review=0;
                    var now=GroundBed.Read(game,ground);
                    if(Mathf.Abs(now.Bear-bed.Bear)>.1f*bed.Bear)
                    {
                        Depth=worked=dent.kilograms=0;
                        dent.Lie(now);
                    }
                    bed=now;
                }
                float grade=(gaps[4]+gaps[5]+gaps[6]+gaps[7]-gaps[0]-gaps[1]-gaps[2]-gaps[3])/(8*sole.Half.y);
                float even=Even(bed.Bear,kilograms,sole,grade)*(1+.3f*dent.shock);
                float goal=Mathf.Clamp(Yield(gaps.AsSpan(0,sole.Lip?4:8),even,sole.Lip),0,sole.Rim);
                // Down on the same spot again. It works the hole a little deeper.
                // A ship that was standing there already only takes it over.
                if(fresh) worked=dent.kilograms>0 && bed.Hard<1
                    ? Mathf.Min(sole.Rim,dent.Deepest+(aloft ? .12f*Mathf.Max(0,1.5f*goal-dent.Deepest) : 0)) : 0;
                goal=Mathf.Max(goal,worked);
                bool arrives=fresh && aloft;
                if(fresh) Depth=aloft?0:goal;
                float before=aloft?0:Depth;
                Depth=Mathf.Max(Depth,Mathf.MoveTowards(Depth,goal,Rate*Mathf.Max(0,dt)));
                Moving=Depth<goal || review>0;
                // A strut leans, so its shoe slides out while it takes up the
                // load. The ground remembers only the way under full weight.
                back*=Depth>before ? 1-Mathf.Min(1,3*(Depth-before)/Depth) : 1;
                (east,north)=(x0+back.x,z0+back.y);
                aloft=false;
                clear=0;

                // A bare ledge takes a scratch where it touches and no more. It is
                // about this much rougher than the triangles that stand for it.
                float cut=Mathf.Max(Depth,near+Scratch*bed.Hard);
                float Below(int i) => Mathf.Min(Limit,cut-gaps[i]);
                Vector4 front=new(Below(0),Below(1),Below(2),Below(3)), rear=new(Below(4),Below(5),Below(6),Below(7));
                var right=new Vector2(Mathf.Cos(yaw),-Mathf.Sin(yaw));
                var slip=new Vector2(Vector2.Dot(back,right),Vector2.Dot(back,new(-right.y,right.x)));
                var aside=game.Rotation*sole.Way*Mathf.Max(Depth,goal);
                land.dents.Set(mark,x0,z0,new(aside.x,aside.z),yaw,front,rear,slip,kilograms);
                if(arrives) land.Arrive(sole,ground,bed,up,even,shock,soilOnly);
                return Depth;
            }
        }

        // The moment a heavy part meets the ground.
        void Arrive(in Sole sole,in RaycastHit ground,in GroundBed bed,Vector3 up,float depth,float shock,bool swift)
        {
            var side=sole.Rotation*new Vector3(sole.Half.x,0,0);
            var ahead=sole.Rotation*new Vector3(0,0,sole.Half.y);
            var middle=sole.Position+ahead;
            if((middle-game.eyes.transform.position).sqrMagnitude>70*70) return;
            var wash=game.weather.exhaust;
            float strength=Mathf.Clamp01(.35f+6*depth+shock);
            // Even a soft landing presses loose ground out from under Swift.
            // Use the shoe's own contact plane, including on another pilot's ship.
            bool sheet=swift && bed.Surface!=GroundBed.Kind.Snow;
            if(sheet) wash.TouchdownDust(game,sole.Position,ground.normal,bed,strength);
            if(sole.Lip || shock>0) wash.Squeeze(game,middle-side,middle+side,ahead.normalized,up,bed,strength,sheet);
            if(sole.Lip) game.sounds.Thud(middle,bed,strength);
            else if(shock>0) wash.Squeeze(game,sole.Position-ahead+side,sole.Position-ahead-side,-ahead.normalized,up,bed,strength,sheet);
        }

        // A ring of dents, drawn with the prints and the wheel tracks.
        internal sealed class Dents : IDisposable
        {
            // Two dozen ships side by side.
            internal const int Capacity=128;

            [StructLayout(LayoutKind.Sequential)]
            struct Stamp
            {
                internal Vector4 place; // Offset from the middle of the map, sine and cosine of the heading
                internal Vector4 shape; // Half size, cut corners, seed
                internal Vector4 front, back;
                internal Vector4 bed;   // Crispness, stones, dark packing, bare rock
                internal Vector4 past;  // Way back to first contact, shock, share not yet eroded
                internal Vector4 state; // Lip, lifted off
            }

            static readonly int Buffer=Shader.PropertyToID("_Dents"), Window=Shader.PropertyToID("_DentWindow"), Range=Shader.PropertyToID("_TreadRange");
            readonly Dent[] dents=new Dent[Capacity];
            readonly int[] serials=new int[Capacity];
            readonly Stamp[] stamp=new Stamp[1];
            readonly Material press;
            readonly GraphicsBuffer buffer;
            readonly MaterialPropertyBlock block=new();
            int serial, offset;

            internal int Count { get; private set; }
            internal int Version { get; private set; }
            internal bool Any => Count>0;
            internal int Newest => serial-1;

            internal Dents()
            {
                Array.Fill(serials,-1);
                if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) return;
                var shader=Resources.Load<Shader>("HeavyDent");
                if(!shader || !shader.isSupported)
                {
                    Debug.LogError("HeavyDent is missing or unsupported. Ships leave no marks on the ground.");
                    return;
                }
                press=new Material(shader);
                // One region for each of the three maps drawn in a frame.
                buffer=new GraphicsBuffer(GraphicsBuffer.Target.Structured,3*Capacity,Marshal.SizeOf<Stamp>());
            }

            internal void Clear()
            {
                Array.Fill(serials,-1);
                Count=0;
                Version++;
            }

            internal bool Holds(int mark) => mark>=0 && serials[mark%Capacity]==mark;
            internal ref Dent At(int mark) => ref dents[mark%Capacity];
            // The place of this mark still belongs to a part that stands there,
            // however many rings ago it came.
            bool Kept(int mark) => serials[mark%Capacity]>=0 && At(mark).held;

            // The oldest dent gives up its place, but never one that is in use.
            // Below zero there is no room, and one more ship leaves no mark.
            // A part that comes down within a hand of its old mark uses it again,
            // now on top of whatever crossed it in between.
            internal int Open(double east,double north,float level,float yaw,in Sole sole,out bool again)
            {
                again=false;
                var made=new Dent { east=east, north=north, level=level, yaw=yaw, half=sole.Half, corner=sole.Corner, lip=sole.Lip,
                    seed=Mathf.Repeat(serial*.618034f,1) };
                for(int i=0;i<Capacity && !again;i++)
                {
                    ref var old=ref dents[i];
                    if(serials[i]<0 || old.held || old.lip!=sole.Lip || Mathf.Abs(old.half.x-sole.Half.x)>.01f) continue;
                    float x=(float)(old.east-east)-old.drift.x, z=(float)Math.IEEERemainder(old.north-north,2*Math.PI*OceanWorld.Radius)-old.drift.y;
                    if(x*x+z*z>.06f*.06f || Mathf.Abs(Mathf.DeltaAngle(old.yaw*Mathf.Rad2Deg,yaw*Mathf.Rad2Deg))>1.5f) continue;
                    again=true;
                    made=old;
                    serials[i]=-1;
                    Count--;
                }
                for(int i=0;i<Capacity && Kept(serial);i++) serial++;
                if(Kept(serial)) return -1;
                int mark=serial++;
                if(serials[mark%Capacity]<0) Count++;
                serials[mark%Capacity]=mark;
                (made.held,made.life,made.born)=(true,1,Time.time);
                made.floor=OceanWorld.TryFloor(east,north,out float floor) ? floor : float.NaN;
                At(mark)=made;
                Version++;
                return mark;
            }

            internal void Set(int mark,double east,double north,Vector2 drift,float yaw,Vector4 front,Vector4 back,Vector2 slip,float kilograms)
            {
                ref var d=ref At(mark);
                bool fresh=d.kilograms==0;
                // Ground does not spring back.
                if(!fresh) (front,back)=(Vector4.Max(front,d.front),Vector4.Max(back,d.back));
                // Half a millimetre is not worth a new picture of the ground.
                bool same=!fresh && (front-d.front).sqrMagnitude+(back-d.back).sqrMagnitude<5e-7f && (slip-d.slip).sqrMagnitude<4e-6f;
                d.kilograms=Mathf.Max(d.kilograms,kilograms);
                if(same) return;
                (d.east,d.north,d.drift,d.yaw,d.front,d.back,d.slip)=(east+drift.x,north+drift.y,drift,yaw,front,back,slip);
                Version++;
            }

            internal void Discard(int mark)
            {
                if(!Holds(mark)) return;
                serials[mark%Capacity]=-1;
                Count--;
                Version++;
            }

            internal void Release(int mark)
            {
                if(!Holds(mark) || !At(mark).held) return;
                At(mark).held=false;
                Version++;
            }

            // Marks fade at the same pace as boot prints and wheel tracks.
            internal bool Erode(Footprints land,float seconds,float wear,bool turned)
            {
                bool faded=false;
                for(int i=0;i<Capacity;i++)
                {
                    ref var d=ref dents[i];
                    if(serials[i]<0 || d.held) continue;
                    var at=new Vector3((float)(d.east-land.East),0,(float)Math.IEEERemainder(d.north-land.North,2*Math.PI*OceanWorld.Radius));
                    float dry=at.sqrMagnitude<200*200 ? d.level+OpenOcean.Draft-land.sea.Surface(at) : 1;
                    d.life-=wear+seconds*.16f*Mathf.InverseLerp(.24f,0,dry);
                    faded=true;
                    if(d.life>0 && !(turned && at.sqrMagnitude<200*200 && Gone(d.east,d.north,d.floor))) continue;
                    serials[i]=-1;
                    Count--;
                }
                return faded;
            }

            // Metres of floor below the untouched ground, for whoever steps in.
            internal float Floor(double east,double north)
            {
                float floor=0;
                for(int i=0;i<Capacity;i++)
                {
                    ref var d=ref dents[i];
                    if(serials[i]<0 || d.life<.6f || d.hard>.5f) continue;
                    float x=(float)(east-d.east), z=(float)Math.IEEERemainder(north-d.north,2*Math.PI*OceanWorld.Radius);
                    if(x*x+z*z>4) continue;
                    float s=Mathf.Sin(d.yaw), c=Mathf.Cos(d.yaw), across=(x*c-z*s)/d.half.x, along=(x*s+z*c)/d.half.y;
                    if(Mathf.Abs(across)>.95f || Mathf.Abs(along)>.95f) continue;
                    float t=(across+1)*1.5f;
                    int k=Mathf.Min(2,(int)t);
                    floor=Mathf.Max(floor,Mathf.Lerp(Mathf.Lerp(d.back[k],d.back[k+1],t-k),Mathf.Lerp(d.front[k],d.front[k+1],t-k),.5f+.5f*along));
                }
                return floor;
            }

            internal void Begin() => offset=0;

            bool Visible(int mark,double east,double north,float reach)
            {
                if(!Holds(mark)) return false;
                ref var d=ref At(mark);
                float wide=reach+d.half.magnitude+d.slip.magnitude+.3f;
                return Math.Abs(d.east-east)<wide && Math.Abs(Math.IEEERemainder(d.north-north,2*Math.PI*OceanWorld.Radius))<wide;
            }

            internal int Next(int after,double east,double north,float reach)
            {
                // Not only the last few. A ship may have stood here for days.
                int next=-1;
                foreach(int s in serials) if(s>after && (next<0 || s<next) && Visible(s,east,north,reach)) next=s;
                return next;
            }

            internal void Draw(CommandBuffer commands,int mark,double east,double north,float span,float texel,int pass=0)
            {
                if(!press || offset>=3*Capacity) return;
                ref var d=ref At(mark);
                stamp[0]=new Stamp {
                    place=new((float)(d.east-east),(float)Math.IEEERemainder(d.north-north,2*Math.PI*OceanWorld.Radius),Mathf.Sin(d.yaw),Mathf.Cos(d.yaw)),
                    shape=new(d.half.x,d.half.y,d.corner,d.seed),
                    front=d.front, back=d.back,
                    bed=new(d.crisp,d.stones,d.dark,d.hard),
                    past=new(d.slip.x,d.slip.y,d.shock,Mathf.SmoothStep(0,1,d.life*1.6f)),
                    state=new(d.lip?1:0,d.held?0:1,0,0)
                };
                commands.SetBufferData(buffer,stamp,0,offset,1);
                block.SetBuffer(Buffer,buffer);
                block.SetVector(Window,new Vector4(2/span,texel,offset++,0));
                commands.DrawProcedural(Matrix4x4.identity,press,pass,MeshTopology.Triangles,6,1,block);
            }

            // How far the terrain shader looks below and above the ground. It
            // keeps to the reach of a boot while there is nothing deeper.
            internal void Bind()
            {
                float deepest=0;
                for(int i=0;i<Capacity;i++) if(serials[i]>=0) deepest=Mathf.Max(deepest,dents[i].Deepest*1.15f);
                Shader.SetGlobalVector(Range,deepest>.02f ? new Vector4(deepest+.004f,.027f,0,0) : Vector4.zero);
            }

            public void Dispose()
            {
                buffer?.Release();
                if(press) Destroy(press);
            }
        }
    }
}

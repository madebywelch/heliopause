using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // A platform of sixteen plates and how far it has come. The fitting says where
    // its middle is. This says how the ground lets it lie, and what is done.
    internal sealed class PadWork
    {
        internal const int Plates=16, Row=4;
        internal const float Plate=1.5f, Thick=.08f, Half=3, PlateKg=Items.KitKg;
        internal ushort Laid;    // A bit for each plate, row by row from the side the robots come from.
        internal uint Seams;     // A bit for each place that is welded, five in a row.
        internal short Lift;     // Millimetres from the fitting up to the face of the plates.
        internal short LeanX, LeanZ; // Rise to the right and ahead, in parts of ten thousand.
        internal byte Side;      // Quarter turns to the side that the robots come from.
        internal bool Sided;     // Chosen for good, since a plate has been laid.
        // Zero is the original order. A rough section gets a small number
        // of supervised passes before it asks for the hand tool.
        internal const byte ByHand=9;
        internal byte Pass;
        // Only during grading. The lower fitting number runs both sections.
        internal ushort Partner;
        internal bool Grading => Pass>0;
        internal bool Told;      // Said once that crates are missing. Not saved.
        internal readonly byte[] Pile=new byte[2]; // Plates that lie ready, left and right.

        // The fitting carries the footprint. The robot timetable and the 17-byte
        // progress record keep their original addresses, even for the centre lanes.
        internal const byte Edge=1, Corner=2;
        internal byte Shape;
        internal ushort Mask => Shape switch { Edge=>0x6666, Corner=>0x0660, _=>ushort.MaxValue };
        internal int Capacity => Shape switch { Edge=>8, Corner=>4, _=>Plates };
        internal bool Needs(int plate) => (Mask&~Laid&1<<plate)!=0;
        internal bool Full => Laid==Mask;
        // Shape comes from the fitting, including on a guest and on Continue.
        // Only full sections can be paired. A corner has no straight blade run.
        internal static bool Fits(byte shape,bool pair,bool grading) =>
            shape==0 || !pair && (shape==Edge || shape==Corner && !grading);

        internal bool Bind(in HomeFitting f)
        {
            Shape=f.State;
            return Fits(Shape,Partner!=0,Grading) && (Laid&~Mask)==0 && (Shape!=Edge || Side%2==0) &&
                Pile[0]<=Capacity/2 && Pile[1]<=Capacity/2;
        }

        internal static Vector2 Span(byte shape) => new(shape==0?Half:Half/2,shape==Corner?Half/2:Half);
        // Probe the centre of each ninth of the actual section, including narrow edges.
        internal static Vector3 Probe(in HomeFitting spot,int i)
        {
            var half=Span(spot.State);
            return spot.Position+spot.Rotation*new Vector3((i%3-1)*half.x*2/3,0,(i/3-1)*half.y*2/3);
        }

        internal int Count { get { int n=0; for(int bits=Laid;bits!=0;bits&=bits-1) n++; return n; } }
        internal bool Has(int plate) => (Laid>>plate&1)!=0;

        internal float Yaw(in HomeFitting f) => f.Yaw*HomeFitting.Turn+Side*90;
        // From the plan of the pad, where the robots come from below, to the axes of the home.
        internal static Vector2 Turned(Vector2 p,float yaw)
        {
            float a=yaw*Deg2Rad, c=Cos(a), s=Sin(a);
            return new(p.x*c+p.y*s,p.y*c-p.x*s);
        }
        internal Vector2 Out(in HomeFitting f,Vector2 plan) => new Vector2(f.Position.x,f.Position.z)+Turned(plan,Yaw(f));
        static Vector2Int Stride(float yaw) =>
            Vector2Int.RoundToInt(Turned(new Vector2(0,2*Half),yaw)/HomeFitting.Step);

        static bool Adjacent(in HomeFitting anchor,in HomeFitting spot)
        {
            if(anchor.Yaw!=spot.Yaw || spot.State!=0) return false;
            var step=Stride(anchor.Yaw*HomeFitting.Turn);
            int x=spot.X-anchor.X,z=spot.Z-anchor.Z;
            return (x,z)==(step.x,step.y) || (x,z)==(-step.x,-step.y) ||
                (x,z)==(step.y,-step.x) || (x,z)==(-step.y,step.x);
        }

        // The 5 cm fitting grid rounds a diagonal 6 m step up by as much as
        // 10 mm. Share the same integer quarter-steps on both sides of a joint.
        internal Vector2 PlateGrid(in HomeFitting f,float column,float row)
        {
            float x=column-Row/2,z=row-Row/2;
            if(Shape!=0) return Out(f,new Vector2(x,z)*Plate);
            var stride=Stride(Yaw(f));
            return new Vector2(f.X*Row+x*stride.y+z*stride.x,f.Z*Row+z*stride.y-x*stride.x)*(HomeFitting.Step/Row);
        }
        internal Vector2 In(in HomeFitting f,Vector2 at) => Turned(at-new Vector2(f.Position.x,f.Position.z),-Yaw(f));

        // Height of the plates' face over a point of the home.
        internal float Face(in HomeFitting f,Vector2 at)
        {
            var p=Turned(at-new Vector2(f.Position.x,f.Position.z),-f.Yaw*HomeFitting.Turn);
            return f.Position.y+Lift*.001f+(p.x*LeanX+p.y*LeanZ)*.0001f;
        }
        internal Quaternion Pose(in HomeFitting f) =>
            f.Rotation*Quaternion.FromToRotation(Vector3.up,new Vector3(-LeanX*.0001f,1,-LeanZ*.0001f).normalized);
        // Middle of the upper face of one plate.
        internal Vector3 Place(in HomeFitting f,int plate)
        {
            var at=PlateGrid(f,plate%Row+.5f,plate/Row+.5f);
            return new(at.x,Face(f,at),at.y);
        }
        internal static Vector2 Middle(int plate) => new((plate%Row-1.5f)*Plate,(plate/Row-1.5f)*Plate);
        internal static int At(Vector2 plan) => Abs(plan.x)>=Half || Abs(plan.y)>=Half?-1:
            FloorToInt((plan.y+Half)/Plate)*Row+FloorToInt((plan.x+Half)/Plate);

        // The ground under it as one plane, a finger's breadth over the highest bump. The
        // ribs of the plates reach down into the sand.
        internal const float Slope=.13f, Uneven=.28f, Over=.045f, BladeLimit=.39f;
        // Round the shared surface once, even when the two snapped centres
        // are at different heights.
        internal static PadWork Level(HomeSite site,in HomeFitting f,float high) => new()
        {
            Shape=f.State,
            Lift=(short)(RoundToInt((high-site.Anchor.Level+Over)*1000)-RoundToInt(f.Position.y*1000))
        };

        // A 3 m edge needs a turning apron. The blade is .78 m ahead of the
        // axle, and the outer tip sweeps .95 m. A four metre longitudinal
        // run limits the lateral part of that offset to .47 m.
        internal static readonly Vector2 EdgeApron=Span(Edge)+new Vector2(1.45f,1.75f);

        internal static Vector2 BladeSweep(byte shape) => shape==Edge?EdgeApron:Vector2.one*(Half+.7f);

        internal static bool CanPush(in HomeFitting spot,Vector3 low,Vector3 high)
        {
            if(!Fits(spot.State,false,true)) return false;
            if(spot.State==Edge && Abs((Quaternion.Inverse(spot.Rotation)*(high-low)).z)<3.999f) return false;
            float rise=high.y-low.y;
            return rise>Uneven && rise<=BladeLimit && new Vector2(high.x-low.x,high.z-low.z).sqrMagnitude>=16;
        }

        internal static HomeRefusal Survey(HomeSite site,in HomeFitting spot,IHomeWorld world,out PadWork pad,ushort edge=0)
        {
            pad=null;
            const int n=7;
            Span<float> y=stackalloc float[n*n];
            float sum=0, x1=0, z1=0, square=0;
            var turn=spot.Rotation;
            var span=Span(spot.State)/Half;
            for(int i=0;i<y.Length;i++)
            {
                float x=i%n-3, z=i/n-3;
                site.Plan(spot.Position+turn*new Vector3(x*span.x,0,z*span.y),out double e,out double north);
                if(!world.Ground(site.Anchor.World,e,north,out y[i])) return HomeRefusal.Water;
                if(!float.IsFinite(y[i]) || y[i]<.25f) return HomeRefusal.Water;
                y[i]-=site.Anchor.Level+spot.Position.y;
                sum+=y[i]; x1+=x*y[i]; z1+=z*y[i]; square+=x*x;
            }
            float mean=sum/y.Length, right=spot.State==0?x1/square:0, ahead=spot.State==0?z1/square:0, high=float.NegativeInfinity, low=float.PositiveInfinity;
            for(int i=0;i<y.Length;i++)
            {
                float off=y[i]-mean-right*(i%n-3)-ahead*(i/n-3);
                high=Max(high,off);
                low=Min(low,off);
            }
            if(right*right+ahead*ahead>Slope*Slope || high-low>Uneven) return HomeRefusal.Steep;
            // Keep the ordinary slope and roughness tests above. A finished
            // neighbour also fixes the plane, so no bump may break through it
            // and the ribs must still reach the ground at the lowest sample.
            if(edge!=0)
            {
                // Two finished edges can meet at one free square. Verify the
                // one the player saw, even if another one has a lower Id.
                if(!site.Fittings.TryGetValue(edge,out var anchor) || !site.Pads.TryGetValue(edge,out var bed) ||
                    !bed.Full || bed.Shape!=0 || bed.Grading || !Adjacent(anchor,spot)) return HomeRefusal.Changed;
                float face=bed.Face(anchor,new(spot.Position.x,spot.Position.z));
                int lift=RoundToInt((face-spot.Position.y)*1000);
                if(lift<short.MinValue || lift>short.MaxValue) return HomeRefusal.Steep;
                for(int i=0;i<y.Length;i++)
                {
                    float gap=lift*.001f+((i%n-3)*bed.LeanX+(i/n-3)*bed.LeanZ)*.0001f-y[i];
                    if(gap<0 || gap>Uneven+Over) return HomeRefusal.Steep;
                }
                pad=new PadWork { Lift=(short)lift, LeanX=bed.LeanX, LeanZ=bed.LeanZ };
                return HomeRefusal.None;
            }
            pad=new PadWork { Shape=spot.State, Lift=(short)RoundToInt((mean+high+Over)*1000), LeanX=(short)RoundToInt(right*10000), LeanZ=(short)RoundToInt(ahead*10000) };
            return HomeRefusal.None;
        }

        internal const int Bytes=17;
        internal void Write(Span<byte> to,ushort id)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(to,id);
            BinaryPrimitives.WriteUInt16LittleEndian(to[2..],Laid);
            // Keep the low partner byte in place. Bits 20 to 23 above the welds hold its high nibble.
            BinaryPrimitives.WriteUInt32LittleEndian(to[4..],Seams|(uint)Partner<<24|(uint)(Partner>>8)<<20);
            BinaryPrimitives.WriteInt16LittleEndian(to[8..],Lift);
            BinaryPrimitives.WriteInt16LittleEndian(to[10..],LeanX);
            BinaryPrimitives.WriteInt16LittleEndian(to[12..],LeanZ);
            to[14]=(byte)(Side|(Sided?4:0)|Pass<<3);
            (to[15],to[16])=(Pile[0],Pile[1]);
        }
        internal static bool Read(ReadOnlySpan<byte> from,out ushort id,out PadWork pad)
        {
            if(from.Length!=Bytes) { id=0; pad=null; return false; }
            id=BinaryPrimitives.ReadUInt16LittleEndian(from);
            pad=new PadWork { Laid=BinaryPrimitives.ReadUInt16LittleEndian(from[2..]), Seams=BinaryPrimitives.ReadUInt32LittleEndian(from[4..])&0xfffff, Partner=(ushort)(from[7]|(from[6]>>4)<<8),
                Lift=BinaryPrimitives.ReadInt16LittleEndian(from[8..]), LeanX=BinaryPrimitives.ReadInt16LittleEndian(from[10..]),
                LeanZ=BinaryPrimitives.ReadInt16LittleEndian(from[12..]), Side=(byte)(from[14]&3), Sided=(from[14]&4)!=0, Pass=(byte)(from[14]>>3) };
            (pad.Pile[0],pad.Pile[1])=((byte)Math.Min(8,(int)from[15]),(byte)Math.Min(8,(int)from[16]));
            return id!=0 && pad.Pass<=ByHand && (pad.Partner==0 || pad.Grading && pad.Partner<=HomeShape.Fittings && pad.Partner!=id) &&
                (!pad.Grading ||
                pad.Laid==0 && pad.Seams==0 && !pad.Sided && pad.Pile[0]+pad.Pile[1]==0);
        }
    }

    internal enum RobotTask : byte { Parked, Out, Plate, Home, Blade, Frame, Keel, Greenhouse }

    // One stretch of a robot's work, in the axes of the home.
    internal struct RobotLeg
    {
        internal enum Sort : byte { Move, Turn, Take, Lay, Weld, Watch, Shake, Blade }
        internal Sort Kind;
        internal Vector2 From, To;       // Of the middle of its tracks.
        internal float Yaw, Next;        // Heading at the start and at the end.
        internal float Seconds;
        internal Vector2 Target, End;    // Plate or bead.
        internal sbyte Plate, Seam;
        internal bool Push;
        internal bool Gate, Leaves;      // Enters the lane between the two, and is out of it again.
    }

    // What one robot does and since when. Everything that is seen of it follows
    // from this and from the clock, the same on every machine.
    internal sealed class RobotUnit
    {
        internal const float Room=1.2f, DriveKW=1.6f, ArmKW=3.2f, TorchKW=6, FillKW=9, Low=.10f, Ready=.35f; // kWh and shares of it.
        internal RobotTask Task;
        internal ushort Ship; // Outline id, zero when recalled.
        // One saved byte per trip. Old keel trips already hold the yaw in 0..23.
        internal HomeShipOrder.Step HullStage => (HomeShipOrder.Step)(Level/24);
        internal void BeginHull(ushort id,HomeShipOrder.Step stage,byte yaw,Vector2 from,float heading)
        {
            Begin(RobotTask.Keel);
            (Ship,Level,From,FromYaw)=(id,(byte)(yaw+24*(int)stage),from,heading);
        }
        internal HomePart Frame; // The exact face paid for when this robot was sent.
        internal byte Half, Order, Leg, Level;
        // The stack height byte is free on a blade pass. Show the same
        // rounded litres to everyone. Only the measured pair can edit soil.
        internal byte Litres;
        internal float Time, Charge=1;
        // A guest ship answers one outstanding request per docked unit.
        internal int Ticket;
        internal double Requested, SocketSeconds;
        internal double Demand(double seconds) => Math.Min((1-Charge)*Room,FillKW*seconds/3600);
        internal Vector2 From;           // Where the task began.
        internal float FromYaw;
        internal Vector2[] Way=Array.Empty<Vector2>();
        internal bool Laden, Held, Help, Charging, Rising, Cheer;
        internal float Fallen, Down;     // Degrees, and seconds since it fell or began to rise.
        internal byte Falls;
        internal Vector2 Slip;           // Metres off its place, since something has pushed it.
        // Not sent: how fast its clock runs, how long it waits, and when it looks ahead again.
        internal float Pace, Waits, Since;
        // Replan the temporary turn and next corner from Slip after a load.
        internal float Steer;
        internal Vector2? Corner;
        internal string Obstacle;
        internal bool Displaced => Slip!=Vector2.zero || Steer!=0;
        internal float Retry; // Seconds of the current hold before another search is due.
        internal BladePush Push; // The quote is recomputed after a load, never paid out of a save.
        internal readonly List<RobotLeg> Legs=new();
        internal bool Compiled;

        internal bool Out => Task!=RobotTask.Parked;
        internal bool Stands => Fallen==0;
        internal Vector2 Driving => Leg<Legs.Count && Legs[Leg] is { Kind:RobotLeg.Sort.Move } leg?
            (leg.To-leg.From).normalized:Vector2.zero;
        internal string FrameWork => !Stands?"Tipped over":Held?"Waiting for clearance":
            Leg==Legs.Count-1 && Legs[Leg].Kind==RobotLeg.Sort.Move?"Backing clear":
            Leg<Legs.Count && Legs[Leg].Kind==RobotLeg.Sort.Weld?"Welding":
            Leg<Legs.Count && Legs[Leg].Kind==RobotLeg.Sort.Lay?"Fitting the skin":
            Laden?"Bringing steel":"Collecting steel";
        internal void Advance(RobotLeg leg,float dt,out float before,out float share)
        {
            before=leg.Seconds>0?Time/leg.Seconds:0;
            float kw=leg.Push?ArmKW:leg.Kind switch
            {
                RobotLeg.Sort.Weld=>TorchKW,
                RobotLeg.Sort.Take or RobotLeg.Sort.Lay or RobotLeg.Sort.Blade=>ArmKW,
                _=>DriveKW
            };
            Time+=dt*Pace;
            Charge=Max(0,Charge-kw*Pace*dt/3600/Room);
            share=leg.Seconds>0?Min(1,Time/leg.Seconds):1;
        }

        internal void NextLeg(RobotLeg leg)
        {
            // What is left of this frame belongs to the next stretch, unless that has to wait.
            Time-=leg.Seconds;
            Leg++;
            if(Leg<Legs.Count && (Legs[Leg].Gate || Legs[Leg].Kind==RobotLeg.Sort.Weld)) Time=0;
        }

        internal void Begin(RobotTask task)
        {
            Ticket=0; SocketSeconds=0;
            (Task,Leg,Time,Compiled,Waits,Retry,Help,Cheer)=(task,0,0,false,0,0,false,false);
            // Or it would be seen for one frame where its last task began.
            Push?.Cancel();
            Push=null;
            Litres=0;
            Ship=0;
            Frame=default;
            Legs.Clear();
        }

        // Shove snaps to n / 50. Preserve that tick when float rounding
        // puts it just short. Between ticks, recovery still truncates.
        static sbyte SlipTick(float metres)
        {
            float scaled=Clamp(metres*50,-120,120);
            int tick=RoundToInt(scaled);
            // Mono may keep division wider than the stored float until this cast.
            return (sbyte)(metres==(float)(tick/50f)?tick:scaled);
        }

        internal void Write(System.IO.BinaryWriter w)
        {
            w.Write((byte)Task); w.Write((byte)(Half|Order<<1)); w.Write(Leg); w.Write(Task==RobotTask.Blade?Litres:Level);
            w.Write((ushort)Clamp(Time*100,0,65535)); w.Write((byte)RoundToInt(Clamp01(Charge)*250));
            w.Write((byte)((Laden?1:0)|(Held?2:0)|(Help?4:0)|(Charging?8:0)|(Rising?16:0)|(Cheer?32:0)));
            w.Write((short)RoundToInt(From.x*100)); w.Write((short)RoundToInt(From.y*100)); w.Write((short)RoundToInt(DeltaAngle(0,FromYaw)*100));
            w.Write((sbyte)Clamp(RoundToInt(Fallen),-120,120)); w.Write((byte)Clamp(Down*10,0,255)); w.Write(Falls);
            w.Write(SlipTick(Slip.x)); w.Write(SlipTick(Slip.y));
            if(Task==RobotTask.Frame) { w.Write(Frame.Key); w.Write((byte)Frame.Kind); w.Write(Frame.State); }
            if(Task is RobotTask.Keel or RobotTask.Greenhouse) w.Write(Ship);
            w.Write((byte)Way.Length);
            foreach(var p in Way) { w.Write((short)RoundToInt(p.x*100)); w.Write((short)RoundToInt(p.y*100)); }
        }
        // The clock truncates toward zero. Correct a decoded tick only
        // when rounding to float would drop it on the very next receipt.
        static float TimeAt(int n,bool strict)
        {
            float x=strict?n/100f:n*.01f;
            return (int)(x*100)==n?x:BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(x)+1);
        }

        internal bool Read(System.IO.BinaryReader r,bool strict=false)
        {
            byte task=r.ReadByte(), place=r.ReadByte();
            if(task>(byte)RobotTask.Greenhouse || place>15) return false;
            (Task,Half,Order,Leg,Level)=((RobotTask)task,(byte)(place&1),(byte)(place>>1),r.ReadByte(),r.ReadByte());
            if(Task==RobotTask.Blade)
            {
                if(Level>25) return false;
                (Litres,Level)=(Level,0);
            }
            ushort ticks=r.ReadUInt16();
            Time=TimeAt(ticks,strict);
            byte charge=r.ReadByte(), flags=r.ReadByte();
            if(strict && (charge>250 || flags>63)) return false;
            Charge=Min(1,charge/250f);
            (Laden,Held,Help,Charging,Rising,Cheer)=((flags&1)!=0,(flags&2)!=0,(flags&4)!=0,(flags&8)!=0,(flags&16)!=0,(flags&32)!=0);
            From=new Vector2(r.ReadInt16(),r.ReadInt16())*.01f;
            FromYaw=r.ReadInt16()*.01f;
            Fallen=r.ReadSByte();
            Down=r.ReadByte()*.1f;
            Falls=r.ReadByte();
            int x=r.ReadSByte(), y=r.ReadSByte();
            if(strict && (Abs(FromYaw)>180 || Abs(Fallen)>120 || Abs(x)>120 || Abs(y)>120)) return false;
            Slip=new Vector2(x,y)/50;
            if(Task==RobotTask.Frame)
            {
                Frame=new HomePart(r.ReadUInt16(),(HomeKind)r.ReadByte(),r.ReadByte());
                if(!Frame.Framed || !HomeShape.Fits(Frame.Kind,Frame.Key) || Charging || Cheer) return false;
            }
            if(Task is RobotTask.Keel or RobotTask.Greenhouse)
            {
                Ship=r.ReadUInt16();
                if(Task==RobotTask.Greenhouse && Level>=24) return false;
                if(HullStage>=HomeShipOrder.Step.Wiring || Laden || Charging || Cheer) return false;
            }
            int n=r.ReadByte();
            if(Task is RobotTask.Frame or RobotTask.Keel or RobotTask.Greenhouse && n==0) return false;
            if(n>RobotWay.Most || Task==RobotTask.Blade && (n<2 || Laden || Cheer)) return false;
            Way=new Vector2[n];
            for(int i=0;i<n;i++) Way[i]=new Vector2(r.ReadInt16(),r.ReadInt16())*.01f;
            Compiled=false;
            return true;
        }
    }

    // The timetable. Two robots, each with one half of the pad and a stack of its
    // own, and only one at a time in the two lanes in the middle.
    internal static partial class RobotPlan
    {
        internal const float Laden=1.2f, Empty=1.6f, Back=1.35f, Spin=84, Ease=.5f, Soft=.4f;
        internal const float Take=5.6f, Lay=6.2f, Weld=3.9f, Look=3.4f;
        internal const float Outer=2.25f, Inner=.75f, Apron=-4.9f; // Lanes and the line where they turn.
        // Ten lifts, sets and welds plus turns and travel use about 0.21 kWh.
        internal const float HullReserve=.25f/RobotUnit.Room;
        internal static bool HullReverse(HomeShipOrder.Step stage) => stage is HomeShipOrder.Step.Keel or HomeShipOrder.Step.Decks;
        internal const float Front=1.95f;                         // How far a robot rolls straight out of its bay.
        internal const int Orders=8;

        internal static int Hand(int half) => half==0?-1:1;
        internal static Vector2 Stack(int half) => new(Hand(half)*(Outer+RobotModel.Ahead),Apron);
        internal static Vector2 Stand(int half) => new(Hand(half)*Outer,Apron);
        // A robot rolls straight out of the charger before it can turn.
        // Keep that exit clear of another crew's loading lanes.
        internal static bool AcrossBay(in HomeFitting charger,in HomeFitting site,PadWork pad)
        {
            for(int i=0;i<(charger.Solo?1:RobotCrew.Many);i++)
            {
                var p=pad.In(site,Bay(charger,i,Front));
                if(InLane(p)) return true;
            }
            return false;
        }
        internal static bool InLane(Vector2 p) => Abs(p.x)<Outer+RobotWay.Passing &&
            p.y>Apron-RobotWay.Passing && p.y<PadWork.Half+.8f;
        internal static float Facing(int half) => half==0?270:90;
        // The left one begins outside and the right one in the middle, so that they are never in each other's way.
        internal static bool Inside(int half,int order) => order%2==1!=(half==1);
        internal static int Plate(int half,int order) => order/2*PadWork.Row+(half==0?Inside(half,order)?1:0:Inside(half,order)?2:3);

        internal static Vector2 Bay(in HomeFitting charger,int robot,float ahead=.05f) =>
            new Vector2(charger.Position.x,charger.Position.z)+PadWork.Turned(new((robot==0?-1:1)*.66f,ahead),charger.Yaw*HomeFitting.Turn);

        internal static float Seconds(float way,float speed,float ease)
        {
            way=Abs(way);
            return way<.004f?0:way<speed*ease?2*Sqrt(way*ease/speed):way/speed+ease;
        }
        // Share of the way after so many seconds, eased in and out.
        internal static float Along(float t,float seconds,float way,float speed,float ease)
        {
            way=Abs(way);
            if(seconds<=0) return 1;
            t=Clamp(t,0,seconds);
            float up=way<speed*ease?seconds/2:ease, top=way/(seconds-up);
            float d=t<up?.5f*top*t*t/up:t>seconds-up?way-.5f*top*(seconds-t)*(seconds-t)/up:top*(t-up/2);
            return way<=0?1:Clamp01(d/way);
        }

        internal static float Speed(in RobotLeg leg,bool laden)
        {
            var way=leg.To-leg.From;
            bool back=Vector2.Dot(way,Course(leg.Yaw))<0;
            return leg.Push?.55f:laden?Laden:back?Back:Empty;
        }
        internal static Vector2 Course(float yaw) => new(Sin(yaw*Deg2Rad),Cos(yaw*Deg2Rad));
        // Back up when that keeps the tracks closer to the scheduled heading.
        internal static float RecoveryTurn(Vector2 move,float home)
        {
            if(move==Vector2.zero) return 0;
            float angle=Bearing(move);
            if(Vector2.Dot(move.normalized,Course(home))<-.001f) angle+=180;
            return DeltaAngle(home,angle);
        }
        internal static float Bearing(Vector2 way) => Repeat(Atan2(way.x,way.y)*Rad2Deg,360);

        sealed class Track
        {
            internal List<RobotLeg> Legs;
            internal Vector2 At;
            internal float Yaw;
            internal bool Laden;
            internal void Move(Vector2 to,bool gate=false,bool leaves=false,bool push=false)
            {
                var leg=new RobotLeg { Kind=RobotLeg.Sort.Move, From=At, To=to, Yaw=Yaw, Next=Yaw, Plate=-1, Seam=-1, Gate=gate, Leaves=leaves, Push=push };
                leg.Seconds=Seconds((to-At).magnitude,Speed(leg,Laden),Ease);
                if(leg.Seconds>0 || gate || leaves) Legs.Add(leg);
                At=to;
            }
            internal void Turn(float yaw)
            {
                float by=DeltaAngle(Yaw,yaw);
                if(Abs(by)<.5f) { Yaw=yaw; return; }
                Legs.Add(new RobotLeg { Kind=RobotLeg.Sort.Turn, From=At, To=At, Yaw=Yaw, Next=Yaw+by, Seconds=Seconds(by,Spin,Soft), Plate=-1, Seam=-1 });
                Yaw=yaw;
            }
            internal void Do(RobotLeg.Sort kind,float seconds,Vector2 target,Vector2 end=default,int plate=-1,int seam=-1) =>
                Legs.Add(new RobotLeg { Kind=kind, From=At, To=At, Yaw=Yaw, Next=Yaw, Seconds=seconds, Target=target, End=end, Plate=(sbyte)plate, Seam=(sbyte)seam });
        }

        static Vector2 Point(Vector2 p) => new(RoundToInt(p.x*100)*.01f,RoundToInt(p.y*100)*.01f);

        // The stretches of the task that a robot is at.
        internal static void Compile(RobotUnit u,int robot,in HomeFitting charger,in HomeFitting spot,PadWork pad)
        {
            u.Legs.Clear();
            u.Compiled=true;
            if(u.Task==RobotTask.Parked) return;
            // Decide where a turn begins using the same centimetres as a
            // saved route. Otherwise a rounded bend can shift every leg index.
            var t=new Track { Legs=u.Legs, At=Point(u.From), Yaw=RoundToInt(DeltaAngle(0,u.FromYaw)*100)*.01f };
            if(u.Task==RobotTask.Frame) { FrameTrip(t,u,robot,charger); return; }
            if(u.Task==RobotTask.Plate)
            {
                if(pad==null) return;
                Trip(t,u.Half,u.Order,spot,pad);
                return;
            }
            if(u.Cheer)
            {
                // The last one looks at what they have made and shakes the dust off.
                if(pad!=null) t.Do(RobotLeg.Sort.Watch,Look,pad.Out(spot,new Vector2(0,-1)));
                t.Do(RobotLeg.Sort.Shake,RobotModel.ShakeTime,default);
            }
            for(int i=0;i<u.Way.Length;i++)
            {
                var p=Point(u.Way[i]);
                // The last two corners are where the blade meets the
                // high point and where it spreads the same soil.
                if(u.Task==RobotTask.Blade && i==u.Way.Length-1)
                {
                    t.Turn(Bearing(p-t.At));
                    t.Do(RobotLeg.Sort.Blade,1.25f,t.At);
                    t.Move(p,push:true);
                    t.Do(RobotLeg.Sort.Blade,1.25f,p);
                    return;
                }
                if((p-t.At).sqrMagnitude<.0025f) continue;
                t.Turn(Bearing(p-t.At));
                t.Move(p);
            }
            if(u.Task==RobotTask.Out) { if(pad!=null) t.Turn(Repeat(Facing(u.Half)+pad.Yaw(spot),360)); return; }
            if(u.Task is RobotTask.Keel or RobotTask.Greenhouse)
            {
                // Work along the spine in 1.2 m runs. The saved route ends beside the first joint.
                float yaw=u.Level%24*HomeFitting.Turn;
                if(u.HullStage!=HomeShipOrder.Step.Plan)
                {
                    // Ten loads per pass. Pick up outboard and swing in to the joint.
                    float travel=yaw+(HullReverse(u.HullStage)?180:0);
                    for(int i=0;i<10;i++)
                    {
                        if(i>0) { t.Turn(travel); t.Move(t.At+Course(travel)*(22.8f/9)); }
                        t.Turn(yaw+90);
                        t.Do(RobotLeg.Sort.Take,Take,t.At+Course(t.Yaw)*RobotModel.Ahead);
                        t.Turn(yaw-90);
                        var at=t.At+Course(t.Yaw)*RobotModel.Ahead;
                        t.Do(RobotLeg.Sort.Lay,Lay,at);
                        t.Do(RobotLeg.Sort.Weld,Weld,at-Course(yaw)*.6f,at+Course(yaw)*.6f);
                    }
                    return;
                }
                var along=Course(yaw);
                for(int i=0;i<(u.Task==RobotTask.Greenhouse?2:20);i++)
                {
                    if(i>0) { t.Turn(yaw); t.Move(t.At+along*1.2f); }
                    t.Turn(yaw-90);
                    var joint=t.At+Course(t.Yaw)*RobotModel.Ahead;
                    t.Do(RobotLeg.Sort.Weld,6,joint-along*.6f,joint+along*.6f);
                }
                return;
            }
            // Tail first into the bay.
            t.Turn(charger.Yaw*HomeFitting.Turn);
            t.Move(Bay(charger,robot));
        }

        static void Trip(Track t,int half,int order,HomeFitting f,PadWork pad)
        {
            float yaw=pad.Yaw(f);
            bool inside=Inside(half,order);
            int s=Hand(half), plate=Plate(half,order), row=order/2;
            float lane=s*(inside?Inner:Outer);
            var middle=PadWork.Middle(plate);
            var stand=new Vector2(middle.x,middle.y-RobotModel.Ahead);
            var home=pad.Out(f,Stand(half));
            (t.At,t.Yaw)=(home,Repeat(Facing(half)+yaw,360));
            float facing=t.Yaw;
            t.Do(RobotLeg.Sort.Take,Take,pad.Out(f,Stack(half)),default,plate);
            t.Laden=true;
            if(inside) t.Move(pad.Out(f,new(lane,Apron)),gate:true);
            t.Turn(yaw);
            t.Move(pad.Out(f,stand));
            t.Do(RobotLeg.Sort.Lay,Lay,pad.Out(f,middle),default,plate);
            t.Laden=false;
            // The corners on this side, as far as the plates round them lie.
            foreach(int side in new[]{s,-s})
            {
                int column=RoundToInt((lane+side*PadWork.Plate/2+PadWork.Half)/PadWork.Plate), seam=row*5+column;
                // Round the outside nothing joins that the torch could reach from here.
                if(column is 0 or PadWork.Row) continue;
                Bead(seam,out var a,out var b);
                t.Do(RobotLeg.Sort.Weld,Weld,pad.Out(f,a),pad.Out(f,b),-1,seam);
            }
            t.Move(pad.Out(f,new(lane,Apron)));
            t.Turn(facing);
            if(inside) t.Move(home,leaves:true);
        }

        // Where a bead begins and ends on the plan of the pad.
        internal static void Bead(int seam,out Vector2 a,out Vector2 b)
        {
            float x=seam%5*PadWork.Plate-PadWork.Half, z=seam/5*PadWork.Plate-PadWork.Half;
            (a,b)=(new(x,z+.24f),new(x,seam<5?z+.03f:z-.05f));
        }

        // Whether the plates lie that a bead would join.
        internal static bool Joins(PadWork pad,int seam)
        {
            if(seam<0 || (pad.Seams>>seam&1)!=0) return false;
            int row=seam/5, column=seam%5;
            if(pad.Shape!=0 && column!=2) return false;
            for(int c=Max(0,column-1);c<=Min(PadWork.Row-1,column);c++)
                for(int r=Max(pad.Shape==PadWork.Corner?1:0,row-1);r<=row;r++)
                    if(!pad.Has(r*PadWork.Row+c)) return false;
            return true;
        }

        // Minutes for what is left of a pad. Two robots do a half each, one does both in turn.
        internal static float Minutes(PadWork pad,float way,int robots)
        {
            var u=new RobotUnit { Task=RobotTask.Plate };
            var f=new HomeFitting();
            float longest=0, both=0;
            var trial=new PadWork();
            for(int half=0;half<2;half++)
            {
                float sum=0;
                for(int order=0;order<Orders;order++)
                {
                    if(pad?.Has(Plate(half,order))==true) continue;
                    (u.Half,u.Order)=((byte)half,(byte)order);
                    Compile(u,half,f,f,trial);
                    foreach(var leg in u.Legs) if(leg.Kind!=RobotLeg.Sort.Weld) sum+=leg.Seconds;
                    sum+=Weld*1.5f;
                }
                longest=Max(longest,sum);
                both+=sum;
            }
            if(robots==1) longest=both;
            return longest<=0?0:(longest+8+way/Empty)/60;
        }
    }

    internal sealed partial class HomeSite
    {
        internal readonly Dictionary<ushort,PadWork> Pads=new();

        // A point on the rim and the centre of a pulled square can both
        // indicate the same edge. The returned Id belongs to the old pad.
        internal bool PadEdge(Vector2 at,bool rim,out HomeFitting next)
        {
            next=default;
            const float reach=2*PadWork.Half+PadWork.Plate;
            float best=PadWork.Plate*PadWork.Plate;
            foreach(var (id,pad) in Pads)
            {
                if(!pad.Full || pad.Shape!=0 || pad.Grading || !Fittings.TryGetValue(id,out var f)) continue;
                var delta=at-new Vector2(f.Position.x,f.Position.z);
                if(delta.sqrMagnitude>reach*reach) continue;
                float yaw=f.Yaw*HomeFitting.Turn;
                var p=PadWork.Turned(delta,-yaw);
                var normal=Abs(p.x)>Abs(p.y)?new Vector2(Sign(p.x),0):new Vector2(0,Sign(p.y));
                var target=normal*(2*PadWork.Half);
                var near=rim?new Vector2(Clamp(p.x,-PadWork.Half,PadWork.Half),Clamp(p.y,-PadWork.Half,PadWork.Half)):target;
                if(rim) near+=normal*(PadWork.Half-Vector2.Dot(normal,near));
                float d=(p-near).sqrMagnitude;
                if(d>best || d==best && next.Id!=0 && id>next.Id) continue;
                best=d;
                next=f;
                var step=PadWork.Turned(target,yaw);
                next.Set(f.Position+new Vector3(step.x,0,step.y),yaw);
            }
            return next.Id!=0;
        }

        internal readonly Dictionary<ushort,RobotCrew> Crews=new();
        // Something of it stands, a house or only a pad in the open.
        internal bool Kept => Parts.Count>0 || Fittings.Count>0;
        // Something stands that needs a house. Robots and their pads do without.
        internal bool Leaning { get { foreach(var f in Fittings.Values) if(f.Kind is not (HomeKind.Charger or HomeKind.Pad or HomeKind.DrayOutline or HomeKind.Greenhouse)) return true; return false; } }

        // The safety sweep extends beyond the working section. Keep both
        // strips bare until the last blade has cleared their common edge.
        static bool BesideBlade(in HomeFitting blade,in HomeFitting pad)
        {
            var a=blade.Position;
            var b=pad.Position;
            return HomeShape.Crossed(new(a.x,a.z),blade.Yaw*HomeFitting.Turn,PadWork.BladeSweep(blade.State),
                new(b.x,b.z),pad.Yaw*HomeFitting.Turn,PadWork.Span(pad.State));
        }

        internal bool PendingBlade(in HomeFitting target)
        {
            foreach(var (id,pad) in Pads)
                if(pad.Grading && BesideBlade(Fittings[id],target)) return true;
            return false;
        }

        // Once paving has started an adjoining sweep cannot safely run.
        internal bool BladeRoom(in HomeFitting first,bool pair)
        {
            var far=pair?HomeLedger.Following(first):first;
            foreach(var (id,pad) in Pads)
            {
                if(pad.Grading) continue;
                var target=Fittings[id];
                if(!BesideBlade(first,target) && (!pair || !BesideBlade(far,target))) continue;
                if(pad.Laid!=0) return false;
                foreach(var crew in Crews.Values)
                    if(crew.Pad==id) return false;
            }
            return true;
        }

        // Adjacent sections share an apron. Keep it clear until the first
        // crew has parked, even after its final plate lands.
        internal bool Available(RobotCrew crew,in HomeFitting target)
        {
            // The next lane can be checked before it is staked.
            Pads.TryGetValue(target.Id,out var requested);
            if(requested is { Grading:false } && PendingBlade(target)) return false;
            ushort far=requested?.Partner??0;
            bool placed=Fittings.TryGetValue(crew.Id,out var bay);
            if(far!=0 && (far<target.Id || !placed || (Fittings[far].Position-bay.Position).sqrMagnitude>HomeLedger.Hose*HomeLedger.Hose)) return false;
            foreach(var other in Crews.Values)
            {
                if(other==crew || other.Pad==0) continue;
                if(other.Pad==target.Id) return false;
                if(!Fittings.TryGetValue(other.Pad,out var working) || !Pads.TryGetValue(other.Pad,out var work)) continue;
                if((working.Position-target.Position).sqrMagnitude<7*7 ||
                    far!=0 && (working.Position-Fittings[far].Position).sqrMagnitude<7*7 ||
                    work.Partner!=0 && (Fittings[work.Partner].Position-target.Position).sqrMagnitude<7*7 ||
                    far!=0 && work.Partner!=0 && (Fittings[work.Partner].Position-Fittings[far].Position).sqrMagnitude<7*7) return false;
                if(placed && RobotPlan.AcrossBay(bay,working,work) ||
                    requested?.Sided==true && Fittings.TryGetValue(other.Id,out var theirs) && RobotPlan.AcrossBay(theirs,target,requested)) return false;
            }
            return true;
        }

        // Active sections claim crates in fitting order. A plate on the rack
        // has already been debited and no longer needs a place on the pile.
        internal int ForCrew(RobotCrew crew,int available)
        {
            foreach(var owner in Crews.Values)
            {
                if(owner.Pad==0 || owner.Pad>=crew.Pad || !Pads.TryGetValue(owner.Pad,out var earlier) || earlier.Grading) continue;
                available-=earlier.Capacity-earlier.Count;
                foreach(var u in owner.Units) if(u.Laden) available++;
            }
            return Max(0,available);
        }

        // Metres from the nearest deck or yard part.
        internal float Span(Vector3 from)
        {
            float best=Lead(from,out _);
            foreach(var f in Fittings.Values) best=Min(best,new Vector2(f.Position.x-from.x,f.Position.z-from.z).magnitude);
            return best;
        }

        // What the fittings of this build need beside them, also in a save that somebody has cut short.
        internal void Yardwork(IHomeWorld world)
        {
            foreach(var f in Fittings.Values)
            {
                if(f.Kind==HomeKind.Pad && !Pads.ContainsKey(f.Id)) Pads[f.Id]=PadWork.Survey(this,f,world,out var pad)==HomeRefusal.None?pad:new PadWork { Shape=f.State, Lift=80 };
                if(f.Kind==HomeKind.Charger && !Crews.ContainsKey(f.Id)) Crews[f.Id]=new RobotCrew(f.Id,f.Solo);
            }
            Prune(Pads,HomeKind.Pad);
            Prune(Crews,HomeKind.Charger);
            ClearIdlePiles();
        }

        // The piles only show stock assigned to a pair. Older saves can
        // retain the picture of a stack after its charger has been packed.
        internal void ClearIdlePiles()
        {
            foreach(var (id,pad) in Pads)
            {
                if(pad.Pile[0]+pad.Pile[1]==0) continue;
                bool active=false;
                foreach(var crew in Crews.Values) if(crew.Pad==id) { active=true; break; }
                if(!active) pad.Pile[0]=pad.Pile[1]=0;
            }
        }
        void Prune<T>(Dictionary<ushort,T> of,HomeKind kind)
        {
            List<ushort> gone=null;
            foreach(var id in of.Keys) if(!Fittings.TryGetValue(id,out var f) || f.Kind!=kind) (gone??=new()).Add(id);
            if(gone!=null) foreach(var id in gone) of.Remove(id);
        }
    }

    internal sealed partial class HomeLedger
    {
        PadWork surveyed;

        internal static HomeFitting Following(HomeFitting first)
        {
            first.Set(first.Position+first.Rotation*Vector3.forward*(2*PadWork.Half),first.Yaw*HomeFitting.Turn);
            return first;
        }

        // The preview and the host sample the same snapped corners on both
        // halves. The points are in home axes, with heights above sea level.
        internal static HomeRefusal MeasureBed(HomeSite site,IHomeWorld world,bool pair,ref HomeFitting first,
            ref HomeFitting second,out Vector3 bottom,out Vector3 top)
        {
            var low=new Vector3(0,float.PositiveInfinity,0);
            var high=new Vector3(0,float.NegativeInfinity,0);
            bool Dry(ref HomeFitting f)
            {
                var center=f.Position;
                var rotation=f.Rotation;
                var step=PadWork.Span(f.State)/PadWork.Half;
                for(int x=-3;x<=3;x++) for(int z=-3;z<=3;z++)
                {
                    var point=center+rotation*new Vector3(x*step.x,0,z*step.y);
                    site.Plan(point,out double east,out double north);
                    if(!world.Ground(site.Anchor.World,east,north,out float y) || !float.IsFinite(y) || y<.25f) return false;
                    if(x==0 && z==0) f.Y=(short)RoundToInt((y-site.Anchor.Level)/HomeFitting.Step);
                    point.y=y;
                    if(y<low.y) low=point;
                    if(y>high.y) high=point;
                }
                return true;
            }
            bool dry=Dry(ref first) && (!pair || Dry(ref second));
            (bottom,top)=(low,high);
            return !dry?HomeRefusal.Water:high.y-low.y>PadWork.Uneven?HomeRefusal.Steep:HomeRefusal.None;
        }

        internal static bool HasBlade(HomeSite site,in HomeFitting first,bool pair)
        {
            var far=pair?Following(first):first;
            foreach(var f in site.Fittings.Values)
                if(f.Kind==HomeKind.Charger && (f.Position-first.Position).sqrMagnitude<=Hose*Hose &&
                    (!pair || (f.Position-far.Position).sqrMagnitude<=Hose*Hose)) return true;
            return false;
        }

        // Robot updates carry one section. Use the ordinary site delta to
        // publish both parts of a joint pass and their final common height.
        internal void Graded(HomeSite site,in HomeFitting spot,PadWork pad,byte pass)
        {
            pad.Pass=pass;
            if(pad.Partner==0) return;
            var far=site.Pads[pad.Partner];
            far.Pass=pass;
            if(pass==0) pad.Partner=far.Partner=0;
            site.Revision++;
            Changed?.Invoke(site,new HomeChange { Action=HomeAction.Strip, Kind=HomeKind.Pad, Fitting=spot.Id });
        }

        // The survey sight extends beyond arm's reach. Both ends of
        // a linked order must be in reach of the same pilot.
        internal static bool ReachesBed(IHomeWorld world,int peer,HomeSite site,bool pair,Vector3 first,Vector3 second) =>
            world.Reaches(peer,site,first) && (!pair || world.Reaches(peer,site,second));

        // A strip books two regular sections together. An edge, a corner or
        // one remaining square books a single bed on the same grid.
        HomeRefusal Strip(HomeSite site,in HomeEdit edit,IHomeWorld world,ref HomeChange change)
        {
            if(edit.Kind!=HomeKind.Pad || edit.Spot.Kind!=HomeKind.Pad || edit.Amount!=0 ||
                edit.Spot.Mount!=HomeMount.Ground || edit.Spot.Yaw>=24) return HomeRefusal.Changed;
            if(edit.Site==0 && sites.Count+Unread.Count>=Homes) return HomeRefusal.Homes;
            bool pair=edit.Action==HomeAction.Strip;
            if(edit.State>1 || !PadWork.Fits(edit.Spot.State,pair,edit.State!=0)) return HomeRefusal.Changed;
            if(site.Fittings.Count+(pair?2:1)>HomeShape.Fittings) return HomeRefusal.FittingsFull;
            if(!site.YardFits(HomeKind.Pad,pair?2:1)) return HomeRefusal.YardFull;
            var first=edit.Spot;
            first.Id=1;
            while(site.Fittings.ContainsKey(first.Id)) first.Id++;
            var second=Following(first);
            do second.Id++; while(site.Fittings.ContainsKey(second.Id));
            if(pair && ((second.Position-first.Position).sqrMagnitude>37 || HomeShape.Meets(first,second))) return HomeRefusal.Changed;

            if(!ReachesBed(world,edit.Peer,site,pair,first.Position,second.Position)) return HomeRefusal.Reach;
            var bed=MeasureBed(site,world,pair,ref first,ref second,out var bottom,out var top);
            if(edit.State==1)
            {
                if(bed!=HomeRefusal.Steep || !PadWork.CanPush(first,bottom,top)) return bed==HomeRefusal.None?HomeRefusal.Changed:bed;
                if(!HasBlade(site,first,pair)) return HomeRefusal.Far;
                if(!site.BladeRoom(first,pair)) return HomeRefusal.Room;
            }
            else if(bed!=HomeRefusal.None) return bed;
            var near=PadWork.Level(site,first,top.y);
            near.Pass=edit.State;
            var far=pair?PadWork.Level(site,second,top.y):null;
            if(pair && near.Grading)
            {
                near.Partner=second.Id;
                far.Partner=first.Id;
                far.Pass=near.Pass;
            }
            var no=TestWork(site,first,edit.Peer,world,near,out _);
            if(no!=HomeRefusal.None) return no;
            if(pair)
            {
                no=TestWork(site,second,edit.Peer,world,far,out _);
                if(no!=HomeRefusal.None) return no;
            }
            site.Fittings.Add(first.Id,first);
            site.Pads.Add(first.Id,near);
            if(pair)
            {
                site.Fittings.Add(second.Id,second);
                site.Pads.Add(second.Id,far);
            }
            change.Action=HomeAction.Place;
            change.Fitting=first.Id;
            return HomeRefusal.None;
        }

        // Two pilots can both have started with an empty yard. The reservation
        // is the outline itself, even when no physical plate has been laid.
        internal bool Overlapping(HomeSite site,in HomeFitting spot,bool edgeWork=false)
        {
            var half=edgeWork?PadWork.EdgeApron:PadWork.Span(spot.State);
            site.Plan(spot.Position,out double e,out double n);
            foreach(var other in sites)
            {
                if(other.Anchor.World!=site.Anchor.World || other.Pads.Count==0) continue;
                var p=other.Local(e,n);
                float yaw=site.Anchor.Heading+spot.Yaw*HomeFitting.Turn-other.Anchor.Heading;
                foreach(var id in other.Pads.Keys)
                {
                    if(!other.Fittings.TryGetValue(id,out var f)) continue;
                    var bed=other.Pads[id];
                    var room=bed.Shape==PadWork.Edge && bed.Grading && bed.Pass<PadWork.ByHand?PadWork.EdgeApron:PadWork.Span(f.State);
                    if(HomeShape.Crossed(p,yaw,half,new(f.Position.x,f.Position.z),f.Yaw*HomeFitting.Turn,room)) return true;
                }
            }
            return false;
        }

        HomeRefusal TestWork(HomeSite site,in HomeFitting spot,int peer,IHomeWorld world,PadWork stage,out ushort blocker,ushort edge=0)
        {
            blocker=0;
            surveyed=null;
            if(RobotCode.Extended(site)) return HomeRefusal.Busy;
            if(spot.Mount!=HomeMount.Ground) return HomeRefusal.Loose;
            if(!world.Reaches(peer,site,spot.Position)) return HomeRefusal.Reach;
            if(site.Kept && site.Span(spot.Position)>Hose) return HomeRefusal.Far;
            site.Plan(spot.Position,out double e,out double n);
            if(!world.Ground(site.Anchor.World,e,n,out float y) || Mathf.Abs(y-site.Anchor.Level-spot.Position.y)>.3f) return HomeRefusal.Loose;
            if(y<.25f) return HomeRefusal.Water;
            bool pad=spot.Kind==HomeKind.Pad;
            if(pad)
            {
                if(Overlapping(site,spot,stage is { Shape:PadWork.Edge,Grading:true })) return HomeRefusal.PadOverlap;
                if(stage!=null) surveyed=stage;
                else if(PadWork.Survey(site,spot,world,out surveyed,edge) is var no && no!=HomeRefusal.None) return no;
            }
            else
            {
                // Both robots stand on it, so the ground has to be about level.
                for(int i=0;i<4;i++)
                {
                    site.Plan(spot.Position+spot.Rotation*new Vector3(i<2?-1.1f:1.1f,0,i%2==0?-1:1),out e,out n);
                    if(!world.Ground(site.Anchor.World,e,n,out float corner) || Mathf.Abs(corner-y)>.3f) return HomeRefusal.Steep;
                }
                if(world.Standing(site,spot) is var stands && stands!=HomeRefusal.None) return stands;
            }
            foreach(var other in site.Fittings.Values)
                if(other.Id!=spot.Id && HomeShape.Meets(spot,other))
                {
                    blocker=other.Id;
                    if(!pad) return HomeRefusal.Room;
                    return other.Kind switch
                    {
                        HomeKind.Pad=>HomeRefusal.PadOverlap,
                        HomeKind.Charger=>HomeRefusal.PadCharger,
                        _=>HomeRefusal.PadEquipment
                    };
                }
            var bulk=HomeShape.Bulk(spot);
            foreach(var part in site.Parts.Values)
            {
                if(HomeShape.Slot(part.Key)!=HomeShape.Floor) continue;
                var at=HomeShape.Centre(part.Key);
                if(at.y-spot.Position.y<bulk.y+.35f && HomeShape.Crossed(new(spot.Position.x,spot.Position.z),spot.Yaw*HomeFitting.Turn,new(bulk.x,bulk.z),new(at.x,at.z),0,Vector2.one*1.5f))
                {
                    if(!pad) return HomeRefusal.Room;
                    return part.Kind==HomeKind.Deck?HomeRefusal.PadDeck:HomeRefusal.PadHome;
                }
            }
            return pad?world.Paves(site,spot,surveyed):world.Trodden(site,spot)?HomeRefusal.Occupied:HomeRefusal.None;
        }

        // A new floor over plates or a charger, whichever home they belong to. High above plates is fine.
        bool Paved(HomeSite site,Vector3 floor)
        {
            site.Plan(floor,out double e,out double n);
            foreach(var other in sites)
            {
                if(other.Anchor.World!=site.Anchor.World || other.Pads.Count+other.Crews.Count==0) continue;
                var p=other.Local(e,n);
                if(p.sqrMagnitude>150*150) continue;
                foreach(var f in other.Fittings.Values)
                {
                    if(f.Kind is not (HomeKind.Pad or HomeKind.Charger or HomeKind.Greenhouse)) continue;
                    var bulk=HomeShape.Bulk(f);
                    if(site.Anchor.Level+floor.y-other.Anchor.Level-f.Position.y<bulk.y+.35f &&
                        HomeShape.Crossed(new(f.Position.x,f.Position.z),f.Yaw*HomeFitting.Turn,new(bulk.x,bulk.z),p,site.Anchor.Heading-other.Anchor.Heading,Vector2.one*1.5f)) return true;
                }
            }
            return false;
        }

        // Crates within reach of the owner's pads, in whole plates.
        internal int Plates(HomeSite site,IHomeWorld world) => Creative?PadWork.Plates:(int)(Within(site.Owner,site,world)/PadWork.PlateKg);

        // The plates of a pad in the works lie on the ground, so they stay when the ship leaves.
        // What is left over without a house goes back aboard.
        internal void Unload(HomeSite site,IHomeWorld world)
        {
            if(Creative) return;
            int kg=0;
            foreach(var crew in site.Crews.Values)
            {
                if(!site.Pads.TryGetValue(crew.Pad,out var pad) || pad.Grading) continue;
                int plates=pad.Capacity-pad.Count;
                foreach(var u in crew.Units) if(u.Laden) plates--;
                kg+=plates*(int)PadWork.PlateKg;
            }
            site.Plan(Vector3.zero,out double e,out double n);
            if(kg==site.Stock || kg<site.Stock && site.Parts.Count>0 || !stores.TryGetValue(site.Owner,out int aboard) || !world.ShipNear(site.Owner,site.Anchor.World,e,n)) return;
            int moved=Min(kg-site.Stock,aboard);
            stores[site.Owner]=aboard-moved;
            site.Stock+=moved;
        }

        // One crate leaves the real stock with every plate that a robot lifts.
        internal bool Fetch(HomeSite site,IHomeWorld world) => Pay(site,site.Owner,(int)PadWork.PlateKg,world)==HomeRefusal.None;
        internal void Bring(HomeSite site,IHomeWorld world,int plates) { if(plates>0) Pay(site,site.Owner,-plates*(int)PadWork.PlateKg,world); }

        internal void Lay(HomeSite site,ushort id,int plate)
        {
            if(!site.Pads.TryGetValue(id,out var pad) || pad.Grading || (uint)plate>=PadWork.Plates || !pad.Needs(plate)) return;
            pad.Laid|=(ushort)(1<<plate);
            site.Revision++;
            Changed?.Invoke(site,new HomeChange { Action=HomeAction.Lay, Fitting=id, Kind=HomeKind.Pad, Key=(ushort)plate });
        }

        // Hands on both handles of one that cannot get up by itself.
        HomeRefusal Lift(HomeSite site,in HomeEdit edit,IHomeWorld world)
        {
            if(!site.Crews.TryGetValue(edit.Fitting,out var crew) || edit.Key>=crew.Units.Length) return HomeRefusal.Changed;
            var u=crew.Units[edit.Key];
            if(u.Stands || u.Rising) return HomeRefusal.Changed;
            if(!world.Reaches(edit.Peer,site,new Vector3(crew.At[edit.Key].x,site.Fittings[edit.Fitting].Position.y,crew.At[edit.Key].y))) return HomeRefusal.Reach;
            crew.Raise(edit.Key,true);
            return HomeRefusal.None;
        }

        // What comes back with a pad or a charger that is taken up, in plates.
        static int Returned(HomeSite site,in HomeFitting fitting)
        {
            int plates=site.Pads.TryGetValue(fitting.Id,out var pad)?pad.Count:0;
            foreach(var crew in site.Crews.Values)
                if(crew.Id==fitting.Id || crew.Pad==fitting.Id) plates+=crew.Empty();
            return plates;
        }
    }
}

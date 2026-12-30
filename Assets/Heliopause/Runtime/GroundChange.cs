using System;
using System.IO;
using Unity.Mathematics;

namespace Heliopause
{
    public enum GroundKind : byte { Dig, Fill }

    // What the terrain tool makes with one stroke. A cut is round, a passage to
    // walk in, or a plane that takes what stands above it. A fill is a mound with
    // a round top, one with a flat top, or a lump that sits on a wall. The ends of
    // a passage are level, which leaves a stair where one follows another down a
    // slope. Only old flights have them. Those of a ramp go on along its slope.
    public enum GroundForm : byte { Round, Passage, Plane, Ramp, Pad=1, Lump=2 }

    // The only thing that is stored or sent when somebody changes the ground:
    // 26 bytes for a stroke from A to B. Centimetres in integers are the same
    // on every machine. Shape, layers and ore follow from seed and place.
    public readonly struct GroundChange : IEquatable<GroundChange>
    {
        public const int Bytes=26, Version=2;
        // The height field holds 21,000 km. The limit only keeps out nonsense.
        public const float MaxRadius=16.5f, MaxRun=64, MaxHeight=20000;
        public readonly GroundKind Kind;
        public readonly bool Level;
        // Made by the terrain tool, which binds the wall that it leaves. No bank
        // slides after it, unless it Slides, and the faces are smooth.
        public readonly bool Fine;
        public readonly GroundForm Form;
        public readonly Matter Added;
        public readonly int East, North, Height;
        public readonly short RunEast, RunUp, RunNorth;
        public readonly ushort Girth;
        public readonly uint Time;

        // The low bits hold centimetres. A fill of the terrain tool keeps the width
        // of its crest in decimetres above them, which older records leave empty. A
        // ramp and a plane that slopes keep the slope of their ends there, since centimetres of a short run
        // say little about it. A round cut has no crest. One in dry sand says so there,
        // and older round cuts, which have nought, keep the walls they were left with.
        const int Low=2047;
        internal const float Runs=.1f;
        // Header 2 is a sliding dig. Hull records start at 4. Round hose cuts
        // keep their original crest mark so both encodings replay unchanged.
        const byte Sand=2;
        readonly bool sand;
        internal bool Slides => sand || Fine && Kind==GroundKind.Dig && Form==GroundForm.Round && Girth>Low;
        public float Radius => (Girth&Low)*.01f;
        public float Crest => (Girth>>11)*.1f;
        public double X => East*.01;
        public double Z => North*.01;
        public float Y => Height*.01f;
        public float3 Run => new(RunEast*.01f,RunUp*.01f,RunNorth*.01f);

        public GroundChange(GroundKind kind,double east,double height,double north,float3 run,float radius,
            uint time=0,bool level=false,Matter added=Matter.Air,int? world=null)
        {
            // A value that does not fit makes the whole record invalid. The
            // nearest one that fits would dig somewhere else.
            bool fits=true;
            int Centi(double metres,double limit)
            {
                if(Math.Abs(metres)<=limit) return (int)Math.Round(metres*100);
                fits=false;
                return 0;
            }
            double half=Math.PI*OceanWorld.RadiusOf(world??OceanWorld.World);
            Kind=kind;
            Level=level;
            Fine=false;
            Form=default;
            Added=added;
            East=Centi(east,half);
            North=Centi(Math.IEEERemainder(north,2*half),half+.01);
            Height=Centi(height,MaxHeight);
            RunEast=(short)Centi(run.x,MaxRun);
            RunUp=(short)Centi(run.y,MaxRun);
            RunNorth=(short)Centi(run.z,MaxRun);
            Girth=(ushort)Centi(radius,MaxRadius);
            if(!fits) Girth=0;
            Time=time;
            sand=fits && kind==GroundKind.Dig && GroundMatter.Runs(world??OceanWorld.World,East*.01,North*.01);
        }

        // A stroke of the terrain tool.
        internal GroundChange(GroundKind kind,GroundForm form,double3 at,float3 run,float radius,float crest,uint time,int? world=null)
            : this(kind,at.x,at.y,at.z,run,radius,time,false,kind==GroundKind.Fill?Matter.Spoil:Matter.Air,world)
        {
            Fine=true;
            Form=form;
            // Panewort shafts reach 45 to 60 cm down. Leave most of that
            // rooted layer over the bore and the hose can bind the walls.
            // Record the decision here so a later change of bed cannot move it.
            if(sand && (world??OceanWorld.World)==OceanWorld.Ochre && form is GroundForm.Round or GroundForm.Ramp)
            {
                float crown=Y+(form==GroundForm.Round?Radius:GroundField.Tall*Radius);
                if(OceanWorld.IntactHeight(OceanWorld.Ochre,X,Z,0)-crown>=.35f && LifeTown.UnderBed(X,Z))
                    sand=false;
            }
            if(sand && form==GroundForm.Round)
            {
                crest=Runs;
                sand=false;
            }
            if(Girth>0) Girth=(ushort)(Girth|math.clamp((int)math.round(crest*10),0,31)<<11);
        }

        // The same stroke at another time. The owner of the ground dates it.
        internal GroundChange(in GroundChange o,uint time)
        {
            this=o;
            Time=time;
        }

        GroundChange(BinaryReader r)
        {
            byte head=r.ReadByte();
            sand=(head&15)==Sand;
            Kind=sand?GroundKind.Dig:(GroundKind)(head&15);
            Level=(head&16)!=0;
            Fine=(head&32)!=0;
            Form=(GroundForm)(head>>6);
            East=r.ReadInt32();
            North=r.ReadInt32();
            Height=r.ReadInt32();
            RunEast=r.ReadInt16();
            RunUp=r.ReadInt16();
            RunNorth=r.ReadInt16();
            Girth=r.ReadUInt16();
            Added=(Matter)r.ReadByte();
            Time=r.ReadUInt32();
        }

        public void Write(BinaryWriter w)
        {
            w.Write((byte)((sand?Sand:(int)Kind)|(Level?16:0)|(Fine?32:0)|(int)Form<<6));
            w.Write(East);
            w.Write(North);
            w.Write(Height);
            w.Write(RunEast);
            w.Write(RunUp);
            w.Write(RunNorth);
            w.Write(Girth);
            w.Write((byte)Added);
            w.Write(Time);
        }

        // A record from the wire is only used when every field could have been
        // written by an honest peer.
        public static bool Read(BinaryReader r,out GroundChange change)
        {
            change=default;
            if(r.BaseStream.Length-r.BaseStream.Position<Bytes) return false;
            change=new GroundChange(r);
            return change.Valid;
        }

        // The record does not say where it belongs. Whoever keeps it does.
        internal bool On(int world) => Valid && Math.Abs(X)<=Math.PI*OceanWorld.RadiusOf(world)*.5 && Math.Abs(Z)<=Math.PI*OceanWorld.RadiusOf(world)+.01;

        public bool Valid => Kind<=GroundKind.Fill && !(sand && Fine && Form==GroundForm.Round) && (Girth&Low) is >=5 and <=(int)(MaxRadius*100) &&
            (Fine ? Form<=(Kind==GroundKind.Dig?GroundForm.Ramp:GroundForm.Lump) && !Level : Form==0 && Girth<=Low) && Math.Abs(Y)<=MaxHeight &&
            math.lengthsq(Run)<=MaxRun*MaxRun && Math.Abs(X)<=Math.PI*OceanWorld.Widest*.5 &&
            Math.Abs(Z)<=Math.PI*OceanWorld.Widest+.01 && Added<=Matter.Diamond && (Kind==GroundKind.Fill)==(Added!=Matter.Air);

        internal bool Same(in GroundChange o) => Equals(new GroundChange(o,Time));
        public bool Equals(GroundChange o) => Kind==o.Kind && sand==o.sand && Level==o.Level && Fine==o.Fine && Form==o.Form && Added==o.Added && East==o.East && North==o.North &&
            Height==o.Height && RunEast==o.RunEast && RunUp==o.RunUp && RunNorth==o.RunNorth && Girth==o.Girth && Time==o.Time;
        public override bool Equals(object o) => o is GroundChange change && Equals(change);
        public override int GetHashCode() => HashCode.Combine(East,North,Height,Girth,Time);
    }
}

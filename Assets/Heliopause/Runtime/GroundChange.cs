using System;
using System.IO;
using Unity.Mathematics;

namespace Heliopause
{
    public enum GroundKind : byte { Dig, Fill }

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
        public readonly Matter Added;
        public readonly int East, North, Height;
        public readonly short RunEast, RunUp, RunNorth;
        public readonly ushort Girth;
        public readonly uint Time;

        public float Radius => Girth*.01f;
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
        }

        GroundChange(BinaryReader r)
        {
            byte head=r.ReadByte();
            Kind=(GroundKind)(head&15);
            Level=(head&16)!=0;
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
            w.Write((byte)((int)Kind|(Level?16:0)));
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

        public bool Valid => Kind<=GroundKind.Fill && Girth is >=5 and <=(int)(MaxRadius*100) && Math.Abs(Y)<=MaxHeight &&
            math.lengthsq(Run)<=MaxRun*MaxRun && Math.Abs(X)<=Math.PI*OceanWorld.Widest*.5 &&
            Math.Abs(Z)<=Math.PI*OceanWorld.Widest+.01 && Added<=Matter.Diamond && (Kind==GroundKind.Fill)==(Added!=Matter.Air);

        public bool Equals(GroundChange o) => Kind==o.Kind && Level==o.Level && Added==o.Added && East==o.East && North==o.North &&
            Height==o.Height && RunEast==o.RunEast && RunUp==o.RunUp && RunNorth==o.RunNorth && Girth==o.Girth && Time==o.Time;
        public override bool Equals(object o) => o is GroundChange change && Equals(change);
        public override int GetHashCode() => HashCode.Combine(East,North,Height,Girth,Time);
    }
}

using System;
using System.Text;
using UnityEngine;

namespace Heliopause
{
    // One walk per message. The same function checks, writes and reads each
    // field, so a range cannot be enforced on one side and forgotten on the
    // other. Numbers are rounded to a step before they are compared or sent.
    // A value that is out of range or not a number has no encoding, and a bit
    // pattern outside the range is refused before anything uses it.
    //
    // Steps are powers of two wherever the value has no natural unit. Decoding
    // and encoding again then gives the same bits, so a relay adds no traffic.
    internal sealed class CrewWire
    {
        enum Mode : byte { Check, Write, Read }
        byte[] data;
        int at,end;
        Mode mode;
        internal bool Ok { get; private set; }
        internal bool Reading => mode==Mode.Read;
        // Whole bytes used so far. Written tails are padded with zeroes.
        internal int Bytes => (at+7)>>3;
        internal bool Finished => Ok && Bytes==end>>3 && (at==end || Tail==0);
        int Tail => data[at>>3]>>(at&7);

        internal static CrewWire Writer(int capacity) => new() { data=new byte[capacity] };
        internal ReadOnlySpan<byte> Written => data.AsSpan(0,Bytes);

        internal CrewWire Check() => Begin(Mode.Check,data,0);
        internal CrewWire Write() => Begin(Mode.Write,data,data.Length*8);
        internal CrewWire Read(byte[] packet,int skip=0) => Read(packet,packet.Length,skip);
        internal CrewWire Read(byte[] packet,int length,int skip)
        {
            Begin(Mode.Read,packet,length*8);
            at=8*skip;
            Ok=at<=end;
            return this;
        }

        CrewWire Begin(Mode kind,byte[] buffer,int bits)
        {
            data=buffer;
            mode=kind;
            at=0;
            end=bits;
            Ok=true;
            return this;
        }

        // A rule between fields. It only restrains what this machine sends.
        // Received values are judged once the whole message is in place.
        internal void Require(bool rule) { if(!rule && mode!=Mode.Read) Ok=false; }

        // For a reader that finds out only after decoding.
        internal void Refuse() => Ok=false;

        internal void Align() => at=(at+7)&~7;

        // What another writer has just written, bit after bit.
        internal void Join(CrewWire other)
        {
            for(int i=0;i<other.at;i+=8) Bits(other.data[i>>3],Math.Min(8,other.at-i));
        }

        // Bytes encoded once and copied to everybody. Aligned on both sides.
        internal void Block(byte[] bytes,int size)
        {
            Align();
            if(!Ok || at+8*size>end) { Ok=false; return; }
            Buffer.BlockCopy(bytes,0,data,at>>3,size);
            at+=8*size;
        }

        internal ulong Bits(ulong value,int count)
        {
            if(mode==Mode.Check || !Ok) return mode==Mode.Read?0:value;
            if(at+count>end) { Ok=false; return 0; }
            ulong result=0;
            for(int done=0;done<count;)
            {
                int shift=at&7,n=Math.Min(8-shift,count-done);
                if(mode==Mode.Read) result|=(ulong)((data[at>>3]>>shift)&((1<<n)-1))<<done;
                else
                {
                    if(shift==0) data[at>>3]=0;
                    data[at>>3]|=(byte)(((value>>done)&((1ul<<n)-1))<<shift);
                }
                at+=n;
                done+=n;
            }
            return mode==Mode.Read?result:value;
        }

        internal void Flag(ref bool value) => value=Bits(value?1ul:0,1)!=0;

        internal void Int(ref int value,int min,int max)
        {
            if(mode!=Mode.Read && (value<min || value>max)) { Ok=false; return; }
            ulong n=Bits((ulong)((long)value-min),Width((ulong)((long)max-min)));
            if(n>(ulong)((long)max-min)) { Ok=false; return; }
            if(Reading) value=(int)(min+(long)n);
        }

        internal void Number(ref uint value) => value=(uint)Bits(value,32);
        internal void Raw(ref float value) => value=BitConverter.Int32BitsToSingle((int)Bits((uint)BitConverter.SingleToInt32Bits(value),32));
        internal void Raw(ref double value) => value=BitConverter.Int64BitsToDouble((long)Bits((ulong)BitConverter.DoubleToInt64Bits(value),64));

        static int Width(ulong span)
        {
            int bits=0;
            while(span!=0) { bits++; span>>=1; }
            return bits;
        }

        // Zero and both limits always survive exactly. A parked velocity or a
        // closed door must compare equal to itself on every machine.
        internal void Step(ref double value,double min,double max,double step)
        {
            double low=Math.Round(min/step),high=Math.Round(max/step),n=Math.Round(value/step);
            if(mode!=Mode.Read && !(n>=low && n<=high)) { Ok=false; return; }
            ulong span=(ulong)(high-low),code=Bits(mode==Mode.Read?0:(ulong)(n-low),Width(span));
            if(code>span) { Ok=false; return; }
            if(!Reading) return;
            n=low+code;
            value=n==low?min:n==high?max:n*step;
        }

        internal void Step(ref float value,double min,double max,double step)
        {
            double wide=value;
            Step(ref wide,min,max,step);
            if(Reading) value=(float)wide;
        }

        internal void Fraction(ref float value,int bits=12) => Step(ref value,0,1,1d/(1<<bits));

        internal void Vector(ref Vector3 v,float limit,double step)
        {
            Require(v.sqrMagnitude<=limit*limit*1.0001f);
            Step(ref v.x,-limit,limit,step);
            Step(ref v.y,-limit,limit,step);
            Step(ref v.z,-limit,limit,step);
        }

        // The largest component follows from the other three. Seventeen bits
        // each move the end of a 15 m hull by less than half a millimetre.
        internal void Turn(ref Quaternion q)
        {
            const int bits=17;
            const double side=.70710678118654757,step=2*side/((1<<bits)-2);
            if(!Reading)
            {
                float norm=Quaternion.Dot(q,q);
                if(!(norm is >=.995f and <=1.005f)) { Ok=false; return; }
            }
            Span<double> c=stackalloc double[4];
            int big=0;
            if(!Reading)
            {
                double scale=1/Math.Sqrt((double)q.x*q.x+(double)q.y*q.y+(double)q.z*q.z+(double)q.w*q.w);
                for(int i=0;i<4;i++) c[i]=q[i]*scale;
                // Near a tie keep the lowest index, or one steady attitude
                // could alternate between two equally good encodings.
                for(int i=1;i<4;i++) if(Math.Abs(c[i])>Math.Abs(c[big])+1e-6) big=i;
                if(c[big]<0) for(int i=0;i<4;i++) c[i]=-c[i];
            }
            big=(int)Bits((ulong)big,2);
            double rest=1;
            for(int i=0;i<4;i++)
            {
                if(i==big) continue;
                double v=Math.Clamp(c[i],-side,side);
                Step(ref v,-side,side,step);
                c[i]=v;
                rest-=v*v;
            }
            if(!Reading || !Ok) return;
            // No rotation has three components this large.
            if(rest<.2) { Ok=false; return; }
            c[big]=Math.Sqrt(rest);
            q=new Quaternion((float)c[0],(float)c[1],(float)c[2],(float)c[3]);
        }

        static readonly UTF8Encoding Utf8=new(false,true);
        internal void Text(ref string text,int limit)
        {
            var bytes=Reading?null:Utf8.GetBytes(text??"");
            int length=bytes?.Length??0;
            Int(ref length,0,limit);
            if(!Ok) return;
            if(Reading) bytes=new byte[length];
            for(int i=0;i<length;i++) bytes[i]=(byte)Bits(bytes[i],8);
            if(!Reading || !Ok) return;
            try { text=Utf8.GetString(bytes); }
            catch(ArgumentException) { Ok=false; }
        }

        internal void Id(ref Guid id)
        {
            Span<byte> bytes=stackalloc byte[16];
            if(!Reading) id.TryWriteBytes(bytes);
            for(int i=0;i<16;i++) bytes[i]=(byte)Bits(bytes[i],8);
            if(Reading) id=new Guid(bytes);
        }
    }
}

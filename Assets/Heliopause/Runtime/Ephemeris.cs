using System;
using System.Threading.Tasks;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    // Where the star and every world are at a given second. Gravity is the
    // only rule: a table holds all positions and velocities once every three
    // days, and the stretch around the asked time is integrated from its last
    // entry. Nothing is carried from frame to frame, so every machine finds the
    // same sky from the time alone and small rounding never adds up. Only sums,
    // products, quotients and square roots are used, which every processor
    // rounds alike. Editor/EphemerisTable.cs writes the table. Main thread only.
    [AutoStaticsCleanup]
    public static partial class Ephemeris
    {
        public const int Star=OceanWorld.WorldCount, Bodies=Star+1;
        public const double Span=262144, Step=512;
        const int Steps=(int)(Span/Step), Row=Star*6;

        // Kahan and Li's symmetric composition of order eight. Seventeen
        // leapfrogs of these lengths cancel each other's error.
        [NoAutoStaticsCleanup]
        static readonly double[] Stages=Mirror(.13020248308889008087881763,.56116298177510838456196441,
            -.38947496264484728640807860,.15884190655515560089621075,-.39590389413323757733623154,
            .18453964097831570709183254,.25837438768632204729397911,.29501172360931029887096624,-.60550853383003451169892108);
        static double[] Mirror(params double[] half)
        {
            var all=new double[half.Length*2-1];
            for(int i=0;i<half.Length;i++) all[i]=all[all.Length-1-i]=half[i];
            return all;
        }

        sealed class Stretch
        {
            internal int Index;
            internal readonly double3[] Place=new double3[(Steps+1)*Bodies], Speed=new double3[(Steps+1)*Bodies],
                Pull=new double3[(Steps+1)*Bodies];
        }

        // Two stretches, so a forecast across a boundary does not rebuild both.
        static Stretch recent,older;
        static Task<Stretch> next=null;
        static int coming=-1;
        static double[] table;

        static double[] Table
        {
            get
            {
                if(table!=null) return table;
                var asset=Resources.Load<TextAsset>("Ephemeris");
                if(!asset) throw new InvalidOperationException("The ephemeris is missing from this build");
                var bytes=asset.bytes;
                Resources.UnloadAsset(asset);
                var values=new double[bytes.Length/8];
                Buffer.BlockCopy(bytes,0,values,0,values.Length*8);
                return table=values;
            }
        }

        // A hundred years. The sky stands still after that.
        public static double End => Table.Length/Row*Span;

        internal static double Mu(int body) => body==Star?SolarSystem.Mu:OceanWorld.Mu(body);

        static void Attract(double[] mu,double3[] x,double3[] a)
        {
            for(int i=0;i<Bodies;i++) a[i]=default;
            for(int i=0;i<Bodies;i++) for(int j=i+1;j<Bodies;j++)
            {
                var d=x[j]-x[i];
                double r=d.x*d.x+d.y*d.y+d.z*d.z, q=1/(r*Math.Sqrt(r));
                a[i]+=d*(mu[j]*q);
                a[j]-=d*(mu[i]*q);
            }
        }

        // The table leaves the star out because the common centre of mass
        // stays at the origin.
        static Stretch Fill(double[] table,int index,Stretch s)
        {
            var mu=new double[Bodies];
            for(int i=0;i<Bodies;i++) mu[i]=Mu(i);
            var x=new double3[Bodies];
            var v=new double3[Bodies];
            var a=new double3[Bodies];
            for(int i=0;i<Star;i++)
            {
                int k=index*Row+i*6;
                x[i]=new(table[k],table[k+1],table[k+2]);
                v[i]=new(table[k+3],table[k+4],table[k+5]);
                x[Star]-=x[i]*(mu[i]/mu[Star]);
                v[Star]-=v[i]*(mu[i]/mu[Star]);
            }
            Attract(mu,x,a);
            for(int n=0;;n++)
            {
                for(int i=0;i<Bodies;i++) { s.Place[n*Bodies+i]=x[i]; s.Speed[n*Bodies+i]=v[i]; s.Pull[n*Bodies+i]=a[i]; }
                if(n==Steps) break;
                foreach(double w in Stages)
                {
                    double h=w*Step;
                    for(int i=0;i<Bodies;i++) { v[i]+=a[i]*(.5*h); x[i]+=v[i]*h; }
                    Attract(mu,x,a);
                    for(int i=0;i<Bodies;i++) v[i]+=a[i]*(.5*h);
                }
            }
            s.Index=index;
            return s;
        }

        // Filling a stretch takes several milliseconds. Have the next one ready
        // before the clock gets there.
        internal static void Prepare(double epoch)
        {
            int index=(int)(epoch/Span)+1;
            if(epoch<index*Span-1800 || coming==index || index*Span>=End || recent?.Index==index) return;
            var knots=Table;
            coming=index;
            next=Task.Run(()=>Fill(knots,index,new()));
        }

        static Stretch At(ref double epoch)
        {
            epoch=Math.Clamp(epoch,0,End);
            int index=Math.Min((int)(epoch/Span),Table.Length/Row-1);
            epoch-=index*Span;
            if(recent?.Index==index) return recent;
            (recent,older)=(older,recent);
            if(recent?.Index==index) return recent;
            if(next!=null && coming==index) (recent,next)=(next.Result,null);
            else recent=Fill(Table,index,recent??new());
            return recent;
        }

        static readonly double3[] places=new double3[Bodies];
        static double drawn=double.NaN;

        // Many readers ask for the same moment within a frame. The array is
        // good until the next question.
        internal static double3[] Places(double epoch)
        {
            if(epoch==drawn) return places;
            double t=epoch;
            var s=At(ref t);
            for(int i=0;i<Bodies;i++) places[i]=Read(s,i,t,out _,false);
            drawn=epoch;
            return places;
        }

        internal static double3 Speed(int body,double epoch)
        {
            var s=At(ref epoch);
            Read(s,body,epoch,out var speed,true);
            return speed;
        }

        // Place, speed and pull meet at both ends of every step, so paths and
        // their first two derivatives are continuous.
        static double3 Read(Stretch s,int body,double epoch,out double3 speed,bool moving)
        {
            int n=Math.Min((int)(epoch/Step),Steps-1), i=n*Bodies+body, j=i+Bodies;
            double t=epoch/Step-n,h=Step;
            var p=s.Place[i]; var v=s.Speed[i]*h; var a=s.Pull[i]*(h*h);
            var d=s.Place[j]-p-v-a*.5;
            var e=s.Speed[j]*h-v-a;
            var f=s.Pull[j]*(h*h)-a;
            var c3=d*10-e*4+f*.5; var c4=e*7-d*15-f; var c5=d*6-e*3+f*.5;
            speed=moving ? (v+a*t+(c3*3+c4*(4*t)+c5*(5*t*t))*(t*t))*(1/h) : default;
            return p+v*t+a*(.5*t*t)+(c3+c4*t+c5*(t*t))*(t*t*t);
        }

        // Carry one entry forward with the very code that reads the table, so
        // neighbouring stretches meet exactly.
        public static double[] Extend(ReadOnlySpan<double> first,int count)
        {
            var all=new double[count*Row];
            first.CopyTo(all);
            var s=new Stretch();
            for(int k=0;k<count-1;k++)
            {
                Fill(all,k,s);
                for(int i=0;i<Star;i++)
                {
                    int q=(k+1)*Row+i*6,e=Steps*Bodies+i;
                    (all[q],all[q+1],all[q+2])=(s.Place[e].x,s.Place[e].y,s.Place[e].z);
                    (all[q+3],all[q+4],all[q+5])=(s.Speed[e].x,s.Speed[e].y,s.Speed[e].z);
                }
            }
            return all;
        }

        public static ReadOnlySpan<double> Entry(int index) => new(Table,index*Row,Row);
        internal static ReadOnlySpan<double> Last => Entry(Table.Length/Row-1);
    }
}

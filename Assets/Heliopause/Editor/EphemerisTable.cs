using System;
using System.IO;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Heliopause
{
    // Writes and proves the table that Ephemeris reads. The start below is the
    // whole design of the system: Vesper with its moon in the middle, Lumen
    // paired with Rime on one side and Ochre on the other, all on one ring 200,000
    // km from the star. Runs of these exact digits kept every body in place for
    // 400,000 years. A change of a few metres or of any gravity parameter makes
    // another system, whose life has to be found again before it is used.
    public static class EphemerisTable
    {
        const string Path="Assets/Heliopause/Shore/Resources/Ephemeris.bytes";
        const int Century=12038;

        // Metres and metres per second. The common centre of mass rests at the
        // origin, which places the star.
        static readonly double[] Start=
        {
            -150862268.38001412,-108565596.64780548,-69598103.277613834,-7.9044268788364134,1711.3583730831824,-2641.8965630246989, // Vesper
            -115379869.67633326,-152566503.57202876,56197765.129633732,-1615.1703124369774,226.13176813994266,-2708.394535122306, // Ochre
            -90287245.240880057,19308338.691643123,-176686192.51986435,1867.1227577733659,2343.9419851189623,-736.84155414197664, // Lumen
            -87325176.101619765,13637433.2381192,-162215023.82775044,2571.5944289145832,2974.8859622319842,-731.28140604652447, // Rime
            -144236410.60792404,-103925491.72406954,-62670329.88876912,151.78189423545598,2220.3645257972303,-3289.952421638829 // Cinder
        };

        // The same start carried to entry 12,037, 99.99 years on, by another
        // program with another method, a Bulirsch-Stoer extrapolation.
        static readonly double[] Later=
        {
            -138969415.42303517,-49976002.570555083,-134229441.07173795,
            -148008862.79824206,-128598402.79816681,-28177513.648352928,
            -28089117.41820278,82621970.702232137,-177650084.30792227,
            -38664006.419689082,70286474.126623258,-173293131.46735081,
            -143070505.7297959,-49192058.851552173,-143262231.18578663
        };

        [MenuItem("Heliopause/Rebuild ephemeris")]
        public static void Rebuild()
        {
            var values=Ephemeris.Extend(Start,Century);
            var bytes=new byte[values.Length*8];
            Buffer.BlockCopy(values,0,bytes,0,bytes.Length);
            File.WriteAllBytes(Path,bytes);
            AssetDatabase.ImportAsset(Path);
        }

        static double3 Pull(double3 at,double epoch,int self=-1)
        {
            double3 sum=default;
            for(int i=0;i<=OceanWorld.WorldCount;i++)
            {
                if(i==self) continue;
                bool star=i==OceanWorld.WorldCount;
                var d=(star?SolarSystem.Centre(epoch):BinarySystem.Centre(i,epoch))-at;
                double r=math.length(d);
                sum+=d*((star?SolarSystem.Mu:BinarySystem.Mu(i))/(r*r*r));
            }
            return sum;
        }

        // The path of a falling ship by other means than Orbit: measured from
        // the common centre of mass, with nothing but six pulls, in fourth
        // order steps.
        public static (double3 place,double3 speed) Fall(Orbit path,double seconds,double step=1)
        {
            double t=path.Epoch,end=t+seconds;
            var x=path.BarycentricPosition;
            var v=path.BarycentricVelocity;
            int count=(int)Math.Ceiling(seconds/step);
            double h=seconds/count;
            for(int n=0;n<count;n++,t=path.Epoch+n*h)
            {
                var a=Pull(x,t);
                var b=Pull(x+v*(.5*h),t+.5*h);
                var c=Pull(x+(v+a*(.5*h))*(.5*h),t+.5*h);
                var d=Pull(x+(v+b*(.5*h))*h,t+h);
                x+=(v+(a+b+c)*(h/6))*h;
                v+=(a+(b+c)*2+d)*(h/6);
            }
            return (x,v);
        }

        static double Energy(ReadOnlySpan<double> row)
        {
            Span<double3> x=stackalloc double3[6],v=stackalloc double3[6];
            Span<double> mu=stackalloc double[6];
            mu[5]=SolarSystem.Mu;
            for(int i=0;i<5;i++)
            {
                mu[i]=BinarySystem.Mu(i);
                x[i]=new(row[i*6],row[i*6+1],row[i*6+2]);
                v[i]=new(row[i*6+3],row[i*6+4],row[i*6+5]);
                x[5]-=x[i]*(mu[i]/mu[5]);
                v[5]-=v[i]*(mu[i]/mu[5]);
            }
            double sum=0;
            for(int i=0;i<6;i++)
            {
                sum+=.5*mu[i]*math.lengthsq(v[i]);
                for(int j=0;j<i;j++) sum-=mu[i]*mu[j]/math.distance(x[i],x[j]);
            }
            return sum;
        }

        internal static void Validate(Action<bool,string> check)
        {
            check((int)(Ephemeris.End/Ephemeris.Span)==Century && Ephemeris.Entry(0).SequenceEqual(Start),
                "The ephemeris does not begin at the designed start. Run Heliopause/Rebuild ephemeris");
            // A gravity parameter changed without a new table shows up here.
            double seam=0;
            foreach(int k in new[]{0,1,733,6000,Century-2})
            {
                var carried=Ephemeris.Extend(Ephemeris.Entry(k),2);
                var stored=Ephemeris.Entry(k+1);
                for(int i=0;i<30;i++) seam=Math.Max(seam,Math.Abs(carried[30+i]-stored[i]));
            }
            double planets=0,moon=0,drift=0,first=Energy(Ephemeris.Entry(0));
            for(int i=0;i<5;i++)
            {
                double gap=math.distance(BinarySystem.Centre(i,(Century-1)*Ephemeris.Span),new(Later[i*3],Later[i*3+1],Later[i*3+2]));
                if(i==OceanWorld.PlanetCount) moon=gap; else planets=Math.Max(planets,gap);
            }
            for(int k=0;k<Century;k+=37) drift=Math.Max(drift,Math.Abs(Energy(Ephemeris.Entry(k))/first-1));
            // Between the entries: every body must be accelerated by exactly
            // what the others pull, and move at the speed it reports.
            double force=0,speed=0,balance=0;
            for(int n=0;n<200;n++)
            {
                double t=1000+n*15731743.7;
                double3 centre=default;
                for(int i=0;i<5;i++)
                {
                    double3 At(double e) => BinarySystem.Centre(i,e);
                    double3 a=At(t-50),b=At(t),c=At(t+50);
                    force=Math.Max(force,math.length((a-b*2+c)/2500-Pull(b,t,i)));
                    speed=Math.Max(speed,math.length((At(t+5)-At(t-5))/10-BinarySystem.Velocity(i,t)));
                    centre+=b*BinarySystem.Mu(i);
                }
                balance=Math.Max(balance,math.length(centre+SolarSystem.Centre(t)*SolarSystem.Mu)/SolarSystem.Mu);
            }
            double jump=0;
            for(int k=1;k<30;k++) for(int i=0;i<5;i++)
            {
                double t=k*Ephemeris.Span;
                jump=Math.Max(jump,math.distance(BinarySystem.Centre(i,t-1e-3)+BinarySystem.Velocity(i,t)*1e-3,BinarySystem.Centre(i,t)));
            }
            // As the clock nears a boundary a worker fills the next stretch. It
            // must be the same one that a late question would have filled.
            const double edge=900*Ephemeris.Span;
            double clock=BinarySystem.Time;
            var asked=BinarySystem.Centre(0,edge+50);
            BinarySystem.Centre(0,0);
            BinarySystem.Centre(0,Ephemeris.Span);
            BinarySystem.Reset(edge-10);
            BinarySystem.Advance(1);
            check(math.all(asked==BinarySystem.Centre(0,edge+50)),"A stretch filled ahead of time differs from one filled on demand");
            BinarySystem.Reset(clock);
            Debug.Log(FormattableString.Invariant(
                $"Ephemeris: stretches meet to {seam:E1} m, {jump:E1} m across a boundary. After 100 years {planets:F0} m from another integrator, {moon:F0} m for the moon. Energy holds to {drift:E1}, forces to {force:E1} m/s², speeds to {speed:E1} m/s, centre of mass to {balance:E1} m"));
            check(seam<.001,"The table does not follow from the gravity in the catalogue. Rebuild the ephemeris");
            check(jump<.001,"The sky jumps between two entries of the table");
            check(planets<100 && moon<5000,"The century does not agree with the independent integration");
            check(drift<1e-10 && balance<.001,"The system gains energy or drifts away");
            check(force<1e-6 && speed<1e-4,"A world is not carried by the gravity of the others");
        }
    }
}

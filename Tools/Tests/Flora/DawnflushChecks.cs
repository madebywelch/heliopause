#if UNITY_EDITOR
using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Run alongside Relief/run.py --wet for the ten-morning water balance.
    public static class DawnflushChecks
    {
        public static void Run()
        {
            int original=World;
            try
            {
                World=OchreStorms.World;
                if(Dawnflush.Firm(.99f,0,1) || Dawnflush.Firm(0,0,.49f) ||
                   Dawnflush.Supplied(float.PositiveInfinity,70) || Dawnflush.Supplied(.471f,70) ||
                   Dawnflush.Supplied(0,75.01f) || !Dawnflush.Supplied(.47f,75))
                    throw new Exception("Sand, crust, plain, depth or heat boundary");
                Survey("A",1317647.298,-2734484.929);
                Survey("B",-1083663.923,-232471.524);
                Survey("C",-147082.696,1074716.117);
                Survey("sand",-558442.514,-658938.163);
                Debug.Log("PASS completed");
            }
            finally { World=original; GroundLedger.Release(); }
        }

        static void Survey(string name,double east,double north)
        {
            if(!TryLand(east,north,out float deck,out var up)) throw new Exception(name);
            var h=Habitat.Sample(east,north,deck+LandingGear.Feet[0].y,up);
            var grid=new Dawnflush.Survey();
            const int side=Dawnflush.Side,row=Dawnflush.Row,step=Dawnflush.Step;
            int count=0,best=0,bx=0,bz=0;
            for(int j=-1;j<=1;j++)
            for(int i=-1;i<=1;i++)
            {
                int x=((int)Math.Floor(east/side)+i)*side,z=((int)Math.Floor(north/side)+j)*side;
                grid.Read(x,z);
                for(int b=0;b<row-1;b++)
                for(int a=0;a<row-1;a++)
                {
                    int k=b*row+a;
                    count+=(int)grid.cover[k];
                    int score=(int)(grid.cover[k]+grid.cover[k+1]+grid.cover[k+row]+grid.cover[k+row+1]);
                    if(score>best) (best,bx,bz)=(score,x+a*step+step/2,z+b*step+step/2);
                }
            }
            Debug.Log($"RELIEF {name} distinct grid hits {count} best {best} at {bx},{bz}");
            if((name=="sand")!=(count==0)) throw new Exception(name+" unexpected rim occupancy");
            var site=new WorldClimate.OchreAir(east,north);
            var day=WorldClimate.DayAt(World,east/Radius,north/Radius,h.Ground,0);
            int frost=0,fog=0,dew=0,thaw=-1,brine=0;
            float gap=100,rh=0,peak=-100;
            for(int m=-(int)(day.Length/120);m<day.Length/120;m++)
            {
                double t=day.Sunrise+m*60;
                var d=site.At(t,t);
                if(d.FreezingFog) fog++;
                if(d.Ground<0 && d.Ground<=d.DewPoint) frost++;
                if(m<0) continue;
                peak=Mathf.Max(peak,d.Ground);
                if(d.Ground<=0) continue;
                if(thaw<0) thaw=m;
                if(d.Ground<=d.DewPoint) dew++;
                if(d.Damp>=.755f) brine++;
                gap=Mathf.Min(gap,d.Ground-d.DewPoint);
                rh=Mathf.Max(rh,d.Damp);
                if(m==thaw || m==thaw+120 || m==thaw+240)
                    Debug.Log($"RELIEF {name} minute {m} T={d.Ground} RH={d.Damp} Td={d.DewPoint}");
            }
            float Tone(double seconds) => Dawnflush.Colour(east,north,h.Ground,day.Sunrise+seconds);
            if(name!="sand" && (Tone(-600)!=0 || Tone((thaw+120)*60)<=0 || Tone(day.Length/4)!=0))
                throw new Exception(name+" morning colour");
            Debug.Log($"RELIEF {name} dawn={day.Sunrise} cellar={h.Zone.Celsius} sand={h.Sand} marsh={h.Region.Marsh} moisture={h.Moisture} maxRH={rh} peak={peak} frostMin={frost} fogMin={fog} thawMin={thaw} dewMin={dew} brineMin={brine} minGap={gap}");
        }
    }
}
#endif

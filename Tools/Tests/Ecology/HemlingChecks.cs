#if UNITY_EDITOR
using System;
using UnityEngine;

namespace Heliopause
{
    public static partial class RunChecks
    {
        // The felt of a wall feeds its hem, and the hem keeps to the water.
        [EcologyCheck]
        static void Hemline()
        {
            static void Check(bool good,string what) { if(!good) throw new InvalidOperationException("Hemlings: "+what); }
            int before=OceanWorld.World,rooms=0;
            OceanWorld.World=LifeLake.Home;
            try
            {
                var lake=LifeLake.Nearest(185473.009,-385167.234,600,out _);
                Check(lake!=null,"the recorded lake moved");
                foreach(var m in lake.Mouths)
                {
                    if(m.Tower) continue;
                    var tide=new Tidefelt(lake,m);
                    var herd=new Hemlings(m,tide);
                    rooms++;
                    // The design's web, written a second time: 2.75 kg of felt a square metre and year.
                    double eaten=herd.Count*.78,grown=herd.Area*2.75;
                    Check(herd.Count>0,"an empty wall");
                    Check(eaten<=grown/3*1.01,$"eat {eaten:F1} of {grown:F1} kg");
                    Check(new Hemlings(m,tide).Count==herd.Count,"another number for a guest");
                    var pit=new RimePit(m);
                    float highest=float.NegativeInfinity,lowest=float.PositiveInfinity;
                    for(double t=300;t<130000;t+=300)
                    {
                        float water=lake.PoolLevel(m,t),above=Hemlings.Above(lake.Tide(t),m.Set);
                        for(int i=0;i<herd.Count;i++)
                        {
                            var at=herd.Seat(i,t,water,above,out _);
                            var p=Hemlings.Out(m,at.x/RimePit.Radius,RimePit.Radius);
                            Check(Mathf.Abs(at.y-water)<.65f,"left the water line");
                            Check(above>0 || at.y<water,"sits in the freezing breath");
                            Check(at.y>pit.Bottom(m.East+p.x,m.North+p.y),"sits in the floor");
                            (lowest,highest)=(Mathf.Min(lowest,at.y),Mathf.Max(highest,at.y));
                            if(i==0) continue;
                            var next=herd.Seat(i-1,t,water,above,out _);
                            Check((next-at).magnitude>.09f,"sits on its neighbour");
                        }
                    }
                    Check(herd.Wait(0,9)<herd.Wait(0,1),"the near side wakes first");
                    Debug.Log($"ECO Hemlings {herd.Count} on {herd.Area:F1} m2, eat {eaten:F0} of {grown:F0} kg, from {lowest-tide.Low:F2} to {highest-tide.Low:F2} m over ebb, tide {tide.High-tide.Low:F2}");
                }
                Check(rooms>0,"no open mouth");
                // Thinner growth feeds fewer.
                LifeLake.Nearest(185473.009,-385167.234,1,out var open);
                int full=new Hemlings(open,new Tidefelt(lake,open)).Count;
                Check(full<Mathf.CeilToInt(2*Mathf.PI*RimePit.Radius*3.7f*2.75f/3/.78f),"more than a whole wall can feed");
            }
            finally { OceanWorld.World=before; }
        }
    }
}
#endif

using System;
using Unity.Mathematics;

namespace Heliopause
{
    // Keep one while holding the case. Read once per frame, keeping the last
    // complete forecast on screen while the next release path is checked.
    internal sealed class SatelliteForecast
    {
        Orbit path;
        HomeAnchor anchor;
        double3 up;
        double radius, elapsed, arc, low, high, passStart, darkStart;
        int world;
        string lines, label;
        internal double Round, BestPass, NextPass, LongestDark;

        internal string Read(Orbit release,HomeAnchor home,string name)
        {
            label=name;
            if(world!=release.World || anchor.World!=home.World || anchor.East!=home.East || anchor.North!=home.North)
            {
                path=null;
                lines=null;
            }
            if(path==null)
            {
                path=release.Preview();
                world=path.World;
                anchor=home;
                radius=OceanWorld.RadiusOf(world);
                up=home.World==world?Orbit.Radial(home.East/radius,home.North/radius):double3.zero;
                low=high=path.Altitude;
                elapsed=arc=Round=BestPass=LongestDark=0;
                passStart=darkStart=NextPass=-1;
            }

            for(int sample=0;sample<128;sample++)
            {
                if(path.World!=world) return Finish("Leaves this world");
                low=Math.Min(low,path.Altitude);
                high=Math.Max(high,path.Altitude);
                if(Satellite.Contact(path)) return Finish(OceanWorld.HasAir(world)?"Enters air":"Hits ground");

                // The home is fixed. The case clears its horizon when it
                // crosses the tangent plane at the home.
                if(math.dot(path.RelativePosition,up)>radius)
                {
                    if(passStart<0) passStart=elapsed;
                    if(NextPass<0) NextPass=elapsed;
                    BestPass=Math.Max(BestPass,elapsed-passStart);
                }
                else passStart=-1;
                if(SolarSystem.At(path.BarycentricPosition,path.Epoch).Visibility<.5f)
                {
                    if(darkStart<0) darkStart=elapsed;
                    LongestDark=Math.Max(LongestDark,elapsed-darkStart);
                }
                else darkStart=-1;

                if(arc>=4*Math.PI) return Finish(null);
                if(elapsed>=86400) return Finish("Under two rounds");

                // Count actual angular travel, including the other worlds'
                // pull. Resolve contact at the satellite's one-second cadence.
                double dt=path.Altitude<Squall.TopFor(world)+20000?1:6;
                var before=math.normalize(path.RelativePosition);
                path.Propagate(dt,dt==1?.5:3);
                double step=Math.Acos(math.clamp(math.dot(before,math.normalize(path.RelativePosition)),-1,1));
                if(arc<2*Math.PI && arc+step>=2*Math.PI)
                    Round=elapsed+dt*(2*Math.PI-arc)/step;
                arc+=step;
                elapsed+=dt;
            }
            return lines??"Checking orbit";
        }

        static string Duration(double seconds) => seconds<60?$"{seconds:F0} s":$"{seconds/60:F1} min";

        string Finish(string warning)
        {
            path=null;
            double middle=(low+high)/2000;
            string band=middle<400?"Low":middle<1500?"Medium":"High";
            string span=warning==null?"Next 2 rounds":elapsed==0?$"{warning} now":$"{warning} in {Duration(elapsed)}";
            string period=Round>0?$"{Round/60:F1} min per round":"No full round";
            string pass=label==null?"No home on this world":NextPass<0?$"Misses {label}":BestPass==0?$"Over {label} now":
                $"Over {label} {Duration(BestPass)}  "+(NextPass==0?"now":$"next in {Duration(NextPass)}");
            return lines=$"{band}   Height {low/1000:F0} to {high/1000:F0} km\n"+
                $"{span}   {period}\n{pass}\nLongest darkness {Duration(LongestDark)}";
        }
    }
}

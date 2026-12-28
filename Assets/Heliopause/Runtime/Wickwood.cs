using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    internal static class Wickwood
    {
        // The felt dries in exposed ground. Recruitment needs a damp, stable
        // bank, then the tree layer checks the shape of the whole hollow.
        internal static float Density(in Habitat h)
        {
            float mean=h.Zone.Celsius;
            if(mean<=0 || mean>=18 || h.Up<.94f || h.Clearance<.65f ||
                h.Elevation>44 || h.Sand>0 || !Habitat.Rootable(h.Cover)) return 0;
            float shelter=1-SnowReading.Rise(.19f,.45f,h.Wind);
            float moisture=SnowReading.Rise(.42f,.62f,h.Moisture);
            float temperate=SnowReading.Rise(0,1,mean)*(1-SnowReading.Rise(15,18,mean));
            return shelter*moisture*temperate;
        }

        // At the cold edge even the finest 12 cm shoot keeps a 10 cm foot.
        internal const float Minimum=.84f;
        internal static float Stature(float mean) => Mathf.Lerp(Minimum,1,SnowReading.Rise(0,3,mean));

        // A half-hour response to the last five sky readings. A newly
        // streamed hollow reproduces exactly the same state as one nearby
        // all night. Only re-evaluate the sky on a new five-minute mark.
        internal struct Canopy
        {
            const double Step=300;
            double at,offset;
            int version;
            bool known;
            float left,right;

            internal float Open(double latitude,double longitude,float ground,double seconds,double epoch)
            {
                double mark=Math.Floor(seconds/Step)*Step;
                double lead=Math.Round(epoch-seconds);
                if(!known || mark!=at || lead!=offset || version!=WeatherDebug.Version)
                {
                    var point=PointOn(2,latitude,longitude);
                    float sum=0;
                    for(int i=0;i<=5;i++)
                    {
                        double when=mark-Step*i;
                        var sun=SolarSystem.Surface(2,latitude,longitude,ground,lead+when);
                        float blade=0;
                        if(sun.Direction.y>0 && sun.Visibility>0)
                        {
                            blade=sun.Visibility;
                            if(sun.Direction.y>.68f)
                            {
                                var sky=Squall.Falls(2,point,(float)when);
                                float dry=(1-SnowReading.Rise(.3f,.65f,sky.cover))*(1-SnowReading.Rise(.05f,.25f,sky.rain));
                                blade*=1-dry*SnowReading.Rise(.68f,.83f,sun.Direction.y);
                            }
                        }
                        if(i==0) right=blade;
                        else if(i==5) left=blade;
                        else sum+=blade;
                    }
                    left=(left+sum)*.2f;
                    right=(right+sum)*.2f;
                    at=mark;
                    offset=lead;
                    version=WeatherDebug.Version;
                    known=true;
                }
                return Mathf.Lerp(left,right,(float)((seconds-at)/Step));
            }
        }
    }

    public sealed partial class FloraField
    {
        // At full height the widest stem is 80 cm from the centre.
        // Reserve room for its lean. Either seed grid can arrive first
        // when the pilot flies into a new area.
        const float WickRoom=.90f;
        static bool WickNeighbour(double east,double north,float radius)
        {
            double reach=WickRoom+radius;
            int west=(int)Math.Floor((east-reach)*TreeRows/TreeSide);
            int south=(int)Math.Floor((north-reach)*TreeRows/TreeSide);
            int right=(int)Math.Floor((east+reach)*TreeRows/TreeSide);
            int top=(int)Math.Floor((north+reach)*TreeRows/TreeSide);
            for(int z=south;z<=top;z++)
            for(int x=west;x<=right;x++)
            {
                // Address one seed cell directly. Keep the global origin
                // in doubles all the way to the local offset.
                RootOffset(2,0,x,z,0,1,TreeSide/(float)TreeRows,out _,out float u,out float v);
                double dx=x*(double)TreeSide/TreeRows+u-east;
                double dz=z*(double)TreeSide/TreeRows+v-north;
                if(dx*dx+dz*dz<reach*reach) return true;
            }
            return false;
        }

        internal bool WickState(FloraTrunk tree,out float opening,out bool frozen,out byte broken)
        {
            opening=0;
            frozen=false;
            broken=0;
            if(world!=2 || !tree || tree.field!=this || !tree.isActiveAndEnabled) return false;
            var patch=layers[0].At((int)Math.Floor(tree.x/(double)TreeRows),(int)Math.Floor(tree.z/(double)TreeRows));
            foreach(ref readonly var stem in patch.plants[..patch.count])
            {
                if(Solid(in stem)!=tree) continue;
                opening=stem.thaw;
                frozen=stem.frozen;
                broken=stem.plumes;
                return true;
            }
            return false;
        }
    }
}

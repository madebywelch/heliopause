using System;
using UnityEngine;

namespace Heliopause
{
    public static class OceanCurrent
    {
        // Metres per second in the same tangent frame as Squall. Resolve
        // circulation on the sphere so currents meet across the longitude seam.
        public static Vector3 Sample(int world,double latitude,double longitude,double seconds)
        {
            if(OceanWorld.RiverTree(world))
            {
                double r=OceanWorld.RadiusOf(world);
                if(OceanWorld.RiverLevel(world,latitude*r,longitude*r)>0) return Vector3.zero;
            }
            double c=Math.Cos(latitude),s=Math.Sin(latitude);
            double u=Math.Cos(longitude),v=Math.Sin(longitude);
            var up=new Vector3((float)s,(float)(c*u),(float)(c*v));
            var east=new Vector3((float)c,(float)(-s*u),(float)(-s*v));
            var north=new Vector3(0,(float)-v,(float)u);

            // The prevailing winds set the large-scale circulation. Superpose
            // two families of counter-rotating gyres. Each flow is tangent
            // to its own stream lines and has no sources or sinks at the poles.
            // Their widths are metres, so a larger ocean holds more of them.
            float radius=(float)OceanWorld.RadiusOf(world);
            var prevailing=Squall.Flow(world);
            var axis=new Vector3(prevailing.z,0,-prevailing.x).normalized;
            var cross=Vector3.Cross(axis,Vector3.up);
            double seed=OceanWorld.SiteSeed(world,-9,7)*(2*Math.PI/4294967296.0);
            double phase=seed+seconds*(2*Math.PI/SolarSystem.Period);
            float jet=(float)Math.Sin(radius/58600*Vector3.Dot(up,axis)+phase);
            float eddy=(float)Math.Sin(radius/9550*Vector3.Dot(up,cross)-seed+4*phase);
            var circulation=axis*(prevailing.magnitude*.045f+.18f*jet)+cross*(.22f*eddy);
            var current=Vector3.Cross(circulation,up);
            return new Vector3(Vector3.Dot(current,east),0,Vector3.Dot(current,north));
        }
    }
}

using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using static Unity.Mathematics.math;

namespace Heliopause
{
    internal static class PulseShape
    {
        // Local metres, including depth. A caller can reuse one list for
        // the whole pulse. Twenty bearings resolve the seven folds in Rim.
        const int Bearings=20;
        internal const int Capacity=3*Bearings+2;

        internal static void Sample(in Lode body,List<Vector3> points)
        {
            points.Clear();
            if(!(body.half>0 && body.reach>0 && body.down>0) || body.form>Form.Blanket ||
                !all(isfinite(float4(body.reach,body.down,body.half,body.seed)))) return;
            if(body.form is Form.Sheet or Form.Pod && !(abs(lengthsq(body.normal)-1)<.001f)) return;
            body.Axes(out var along,out var dip);
            var pole=body.normal*body.half;
            for(int i=0;i<Bearings;i++)
            {
                sincos(2*PI*i/Bearings,out float s,out float c);
                var ring=along*(c*body.reach)+dip*(s*body.down);
                var flat=float3(c,0,s);
                switch(body.form)
                {
                    case Form.Sheet:
                        // The very edge pinches to nothing. The inner ring
                        // catches the swell and faults seen along the sheet.
                        Sheet(body,ring*.96f,points);
                        if(i%2==0) Sheet(body,ring*.7f,points);
                        break;
                    case Form.Pod:
                        Rim(body,default,ring,points);
                        Rim(body,default,(ring+pole)*.70710678f,points);
                        Rim(body,default,(ring-pole)*.70710678f,points);
                        break;
                    case Form.Pipe:
                        Rim(body,float3(0,-.001f*body.down,0),flat*body.half,points);
                        Rim(body,float3(0,-.999f*body.down,0),flat*body.half,points);
                        break;
                    case Form.Blanket:
                        Blanket(body,flat*body.reach,points);
                        break;
                }
            }
            if(body.form==Form.Sheet) Sheet(body,default,points);
            if(body.form==Form.Pod)
            {
                Rim(body,default,pole,points);
                Rim(body,default,-pole,points);
            }
        }

        static void Sheet(in Lode body,float3 p,List<Vector3> points)
        {
            // Approach from outside so Across picks the outermost strand
            // on each side of a branching gold or tin vein.
            float start=body.Strands==0?0:body.Girth;
            for(int side=-1;side<=1;side+=2)
            {
                var q=p+body.normal*(side*start);
                float across=body.Across(q,out float thickness);
                Add(body,q+body.normal*(side*.9f*thickness-across),points);
            }
        }

        static void Rim(in Lode body,float3 centre,float3 ray,List<Vector3> points)
        {
            // Along a ray Gap is linear for a pod and for the side of a
            // pipe. Both probes are beyond even the widest ripple, so the
            // end caps never mask that side. Stay just inside the mineral.
            float a=body.Gap(centre+1.5f*ray), b=body.Gap(centre+2*ray);
            if(b>a) Add(body,centre+ray*((1.5f-.5f*a/(b-a))*.999f),points);
        }

        static void Blanket(in Lode body,float3 ray,List<Vector3> points)
        {
            // Search inward through gaps in the cover. The blanket follows
            // the land, so use the surface at the centre as the local datum.
            float high=1;
            while(high>.1f && body.Cover(ray.xz*(high-.1f))<=.5f) high-=.1f;
            float low=max(0,high-.1f);
            for(int i=0;i<4;i++)
            {
                float middle=(low+high)*.5f;
                if(body.Cover(ray.xz*middle)>.5f) low=middle;
                else high=middle;
            }
            var p=ray*low;
            Add(body,p,points);
            Add(body,p-float3(0,1.998f*body.half,0),points);
        }

        static void Add(in Lode body,float3 p,List<Vector3> points)
        {
            if(all(isfinite(p)) && body.Holds(p,-p.y)) points.Add(new Vector3(p.x,p.y,p.z));
        }
    }
}

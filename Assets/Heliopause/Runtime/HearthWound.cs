using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Only the ordered, accepted ground records count. A dropped prediction
    // cannot chill a home, and arrivals reconstruct it from the same strokes.
    internal sealed class HearthWound
    {
        int read;
        double torn=double.PositiveInfinity,cut=double.NegativeInfinity;
        float size;
        internal Vector3 At { get; private set; }
        internal float Heat(double time)=>1-Clamp01((float)((time-torn)/(5*86400)));
        internal float Hole(double time)=>time<cut?0:size*(1-SmoothStep(0,1,(float)(time-cut)/1800));
        internal float Burst(double time)=>time<cut?0:Clamp01(1-(float)(time-cut)/55);
        internal bool Mending(double time)=>time>=cut+40 && time<cut+1800 && time<torn;

        internal bool Read(HearthRange site,HearthShell shell,IReadOnlyList<GroundRecord> log)
        {
            bool disturbed=false;
            if(read>log.Count)
            {
                read=0;
                torn=double.PositiveInfinity;
                cut=double.NegativeInfinity;
                disturbed=true;
            }
            while(read<log.Count)
            {
                var record=log[read++];
                if(record.World!=2) continue;
                Vector3 p,run;
                double when;
                float radius;
                // A trail or young heap can sit well below the roof. Check the
                // whole bank in plan before testing a cut against the roof.
                const float bank=68;
                if(record.Crash)
                {
                    var s=record.Stroke;
                    if(!s.Near(site.East,site.North,bank)) continue;
                    disturbed=true;
                    if(s.depth<.04f) continue;
                    p=new((float)(s.east-site.East),0,(float)(s.north-site.North));
                    run=new(-s.axis.x*s.length,0,-s.axis.y*s.length);
                    radius=s.Girth;
                    when=s.time;
                }
                else
                {
                    var op=record.Change;
                    p=new((float)(op.X-site.East),op.Y-site.Height,(float)(op.Z-site.North));
                    run=(Vector3)op.Run;
                    radius=op.Radius;
                    // Include the opened cell and up to 30 m of loose bank on a bore.
                    float side=op.Kind==GroundKind.Dig && !op.Fine?30:radius+op.Crest;
                    float reach=bank+OceanWorld.Spacing+side;
                    if(Abs(p.x)>reach+Abs(run.x) || Abs(p.z)>reach+Abs(run.z)) continue;
                    disturbed=true;
                    if(op.Kind!=GroundKind.Dig) continue;
                    when=op.Time;
                }
                var core=new Vector3(0,site.Rise*.28f,0);
                float along=Vector3.Dot(core-p,run)/Max(.00001f,run.sqrMagnitude);
                var closest=p+run*Clamp01(along);
                if(Abs(closest.y)>radius+site.Rise || closest.y+radius<-.35f) continue;
                float span=new Vector2(closest.x,closest.z).magnitude;
                if(span>site.Radius+radius) continue;
                if(radius-span>.38f*site.Radius || run.magnitude>site.Radius && span<radius)
                    torn=Math.Min(torn,when);
                if(when<cut) continue;
                cut=when;
                size=Clamp(radius,.15f,.8f);
                if(span>site.Radius-.3f) closest*=(site.Radius-.3f)/span;
                closest.y=shell.Surface(closest);
                At=closest;
            }
            return disturbed;
        }
    }
}

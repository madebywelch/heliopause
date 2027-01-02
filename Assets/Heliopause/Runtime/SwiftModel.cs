using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // The Swift as she is drawn: quiet paint, the lamps by circuit, and the fans that
    // turn in her four engines.
    sealed class SwiftModel : ChannelHull
    {
        PlanLamps lamps;
        // Keep each level's original emission before the pilot changes the shared paint.
        internal readonly Dictionary<Material,(uint bit,Color glow)> Lenses=new();
        float turn, speed;
        internal override IReadOnlyList<(Light light,ChannelPlan.Lamp fitting)> Lights => lamps.Lights;
        internal override void Glow(string circuit,bool on) => lamps.Glow(circuit,on);

        // Allow a hand's width around the upholstery without widening the
        // walking colliders in the aisle. Both boxes are in deck coordinates.
        Bounds cushion,back;
        internal bool AimChair(Ray ray,float reach) =>
            cushion.IntersectRay(ray,out float seat) && seat<=reach ||
            back.IntersectRay(ray,out float rest) && rest<=reach;

        private protected override void Fit()
        {
            var plan=Parts.Rig.Plan;
            cushion=plan.Find(plan.colliders,c=>c.name=="Pilot seat","pilot seat").Box;
            back=plan.Find(plan.colliders,c=>c.name=="Pilot seat back","pilot seat back").Box;
            const float margin=.18f;
            cushion.Expand(2*margin);
            back.Expand(2*margin);

            foreach(var level in levels)
            {
                QuietPaint.Apply(level.Parts,"");
                SwiftPaint.Apply(level);
                foreach(var lamp in plan.lamps)
                {
                    var paint=level.Finish("Swift lamp / "+lamp.circuit);
                    if(!paint || Lenses.ContainsKey(paint)) continue;
                    int index=CabinSystems.SwitchIndex(VesselLighting.Circuit(lamp.circuit));
                    Lenses.Add(paint,(index<0 ? 0 : 1u<<index,paint.GetColor("_EmissionColor")));
                }
                if(SwiftPaint.Beams(level) is Material made && made) Own(made);
            }
            int near=Array.FindIndex(Rig.Plan.levels,l=>l.asset=="SwiftNear");
            int mid=Array.FindIndex(Rig.Plan.levels,l=>l.asset=="SwiftMid");
            for(int level=0;level<levels.Length;level++)
                foreach(var part in levels[level].Parts)
                {
                    // Too small to throw a shadow that anybody sees.
                    if(part.Name=="fine" || HullSkin.Clear(part)) part.Renderer.shadowCastingMode=ShadowCastingMode.Off;
                    var body=Rig.At(part.Parent);
                    if(!body) throw new System.IO.InvalidDataException("Swift plan has no body "+part.Parent);
                    // The lining crosses the helm bulkhead. Each level splits it between
                    // rooms at different triangle edges, so switch both halves together.
                    var group=part.Path;
                    if(group is "Swift/Helm inside" or "Swift/Porch inside" &&
                        part.Material is "Swift cabin lining / Warm enamel" or "Swift cabin cloth / Headlining" or "Swift cabin joints / hairline")
                        group="Swift/Front lining inside";
                    // The flanges beside the steps flash white when their simplified
                    // normals change. Keep the same titanium renderers across this switch.
                    if(group=="Swift/Belly" && part.Material==SwiftPaint.Titanium && near>=0 && mid>=0)
                    {
                        if(level==mid) continue;
                        if(level==near) Draw(mid,group,body,part.Renderer);
                    }
                    Draw(level,group,body,part.Renderer);
                }
            lamps=new(Rig,Parts,Array.Empty<string>());
            foreach(var (light,fitting) in lamps.Lights)
            {
                if(fitting.circuit!="porch") continue;
                // Centre each beam between the deployed treads on its side of the door.
                // Concentrate the 120 degree flood into 42 degrees at roughly equal flux.
                var target=new Vector3(2.16f,-.5f,fitting.position.z);
                light.transform.localRotation=Quaternion.LookRotation(target-fitting.position,Vector3.forward);
                light.spotAngle=42;
                light.innerSpotAngle=28;
                light.intensity*=7.5f;
                light.range=3.7f;
            }
        }

        // The fans run on for a while when the engines are cut.
        private protected override void Tend()
        {
            speed=Mathf.MoveTowards(speed,game.EngineOn && !game.Lost ? 340+900*game.EngineSpool : 0,220*Time.deltaTime);
            if(speed==0) return;
            turn=Mathf.Repeat(turn+speed*Time.deltaTime,360);
            Rig["fans"]=turn;
            Rig.Pose();
        }
    }
}

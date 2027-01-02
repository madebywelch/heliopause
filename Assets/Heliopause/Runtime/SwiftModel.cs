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
        readonly List<Material> bezels=new();
        bool reflecting;
        readonly List<(Material wood,Transform drawer,Vector3 strip)> drawerLights=new();
        static readonly int DrawerLight=Shader.PropertyToID("_DrawerLight");
        bool cabinLit;
        float turn, speed;

        internal void ReflectScreens(bool on)
        {
            if(reflecting==on) return;
            reflecting=on;
            // Both panes have the same tilt and size and differ only along the deck X axis.
            var a=Rig.Plan.screens[0];
            var b=Rig.Plan.screens[1];
            var pair=new Vector4(a.center.x,b.center.x,a.center.y,a.center.z);
            foreach(var paint in bezels) paint.SetVector("_DisplayPair",on ? pair : Vector4.zero);
        }
        internal override IReadOnlyList<(Light light,ChannelPlan.Lamp fitting)> Lights => lamps.Lights;
        internal override void Glow(string circuit,bool on) => lamps.Glow(circuit,on);

        // The two ends of the lock strip cross-light the tools and printer.
        // Keep a soft skirt on the beams and a low point at each end of the aisle.
        internal static float NightShare(string label) => label switch
        {
            "Hold 1" or "Hold 2"=>1.55f,
            "Helm 2"=>1.1f,
            "Cabin 2" or "Cabin 4"=>.65f,
            "Cabin 1" or "Cabin 3" or "Helm 1"=>.14f,
            _=>1
        };

        internal void WorkLights(bool dim,CabinSystems systems)
        {
            // A new Swift starts with cabin power on the night setting.
            cabinLit=systems.IsOn("Cabin") || systems.IsOn("Night");
            foreach(var (light,fitting) in lamps.Lights)
            {
                // Deck metres, from SwiftPlan and the working faces in ShipType.
                (Vector3 target,float cone) aim=fitting.label switch
                {
                    "Hold 1"=>(ShipType.Swift.Foam.Value.position,48),
                    "Hold 2"=>(new Vector3(-1.16f,1.14f,.65f),58),
                    "Helm 2"=>(new Vector3(-.83f,.82f,2.83f),68),
                    "Cabin 2"=>(new Vector3(-1.16f,.89f,-2.72f),62),
                    "Cabin 4"=>(new Vector3(-.98f,1.22f,-1.54f),64),
                    _=>default
                };
                if(aim.cone==0) continue;
                var type=dim ? LightType.Spot : LightType.Point;
                if(light.type==type) continue;
                light.type=type;
                if(!dim) continue;
                light.transform.localRotation=Quaternion.LookRotation(aim.target-light.transform.localPosition,Vector3.forward);
                light.spotAngle=aim.cone;
                light.innerSpotAngle=.34f*aim.cone;
            }
            // The strip itself must still be visible over a working beam.
            uint Bit(string circuit) => 1u<<CabinSystems.SwitchIndex(circuit);
            float level=dim ? .14f : 1;
            foreach(var (paint,lens) in Lenses)
            {
                bool on;
                if(lens.bit==Bit("Cabin")) on=cabinLit;
                else if(lens.bit==Bit("Deck")) on=systems.IsOn("Deck");
                else if(lens.bit==Bit("Cab")) on=systems.IsOn("Cab");
                else continue;
                paint.SetColor("_EmissionColor",on ? lens.glow*level : Color.black);
            }
        }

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
                if(SwiftPaint.BellShields(level) is Material copper && copper) Own(copper);
                if(SwiftPaint.Beams(level) is Material made && made) Own(made);
            }
            int near=Array.FindIndex(Rig.Plan.levels,l=>l.asset=="SwiftNear");
            int mid=Array.FindIndex(Rig.Plan.levels,l=>l.asset=="SwiftMid");
            for(int level=0;level<levels.Length;level++)
                foreach(var part in levels[level].Parts)
                {
                    // Only the cast housings of the helm catch light from the glass.
                    if(part.Path=="Swift/Helm inside" && part.Parent=="" &&
                        part.Material=="Swift cabin trim / Enamel")
                    {
                        var glass=plan.screens[0];
                        var paint=Own(new Material(part.Paint));
                        paint.SetVector("_DisplayGlass",new Vector4(glass.up.y,glass.up.z,glass.width*.5f,glass.height*.5f));
                        part.Wear(paint);
                        bezels.Add(paint);
                    }
                    // Too small to throw a shadow that anybody sees.
                    if(part.Name=="fine" || HullSkin.Clear(part)) part.Renderer.shadowCastingMode=ShadowCastingMode.Off;
                    var body=Rig.At(part.Parent);
                    if(!body) throw new System.IO.InvalidDataException("Swift plan has no body "+part.Parent);
                    // The doors share this ash. Give each moving box its own light
                    // at each detail level. ship.py drawer() has a 12 mm back.
                    if(part.Parent.StartsWith("Bunk drawer ",StringComparison.Ordinal) && part.Material=="Swift cabin doors / Ash")
                    {
                        var wood=Own(new Material(part.Paint));
                        part.Wear(wood);
                        var box=part.Bounds;
                        drawerLights.Add((wood,body,new(box.min.x+.012f,box.max.y-.019f,box.center.z)));
                    }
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
                if(fitting.circuit=="reading")
                {
                    // Keep the warm spill on the lining and pillow, clear of the aisle.
                    light.color=new Color(1,.73f,.46f);
                    light.range=1.25f;
                    continue;
                }
                if(fitting.label.StartsWith("Alcove",StringComparison.Ordinal))
                {
                    // One small light for each level of the recess, none of it in the room.
                    light.transform.localPosition=fitting.position+fitting.direction*.10f;
                    light.range=.45f;
                    continue;
                }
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
            foreach(var (wood,drawer,strip) in drawerLights)
            {
                bool lit=cabinLit && drawer.localPosition.x>.005f;
                if(lit==(wood.GetVector(DrawerLight).w>0)) continue;
                wood.SetVector(DrawerLight,lit ? new Vector4(strip.x,strip.y,strip.z,1) : Vector4.zero);
            }
            speed=Mathf.MoveTowards(speed,game.EngineOn && !game.Lost ? 340+900*game.EngineSpool : 0,220*Time.deltaTime);
            if(speed==0) return;
            turn=Mathf.Repeat(turn+speed*Time.deltaTime,360);
            Rig["fans"]=turn;
            Rig.Pose();
        }
    }
}

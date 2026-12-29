using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // The trolley, jaws and frame are bodies in the drawing. Only the runs of cable
    // between the trolley and the travelling block have to be made as the hoist pays out.
    sealed class HeronModel : ChannelHull
    {
        internal HeronPlan Plan => (HeronPlan)Rig.Plan;
        PlanLamps lamps;
        readonly List<(Material paint,Color lit,string circuit)> distant=new();
        readonly Dictionary<string,bool> glowing=new();
        internal override IReadOnlyList<(Light light,ChannelPlan.Lamp fitting)> Lights => lamps.Lights;
        float fanSpeed;

        private protected override void Fit()
        {
            var tint=Own(new Material(Load<Shader>("TintedGlass")){name="Heron canopy coat"});
            for(int level=0;level<levels.Length;level++)
            {
                QuietPaint.Apply(levels[level].Parts,"Heron frames  /  Gear  /  Enamel");
                foreach(var part in levels[level].Parts)
                {
                    KestrelHelm.Matte(part);
                    var body=Rig.At(part.Parent);
                    if(!body) throw new System.IO.InvalidDataException("Heron plan has no body "+part.Parent);
                    if(part.Name is "fine" or "canopy" || HullSkin.Clear(part)) part.Renderer.shadowCastingMode=ShadowCastingMode.Off;
                    if(part.Name=="canopy") Draw(level,part.Path,body,Skin("Canopy coat",body,part.Mesh,tint));
                    Draw(level,part.Path,body,part.Renderer);
                }
            }
            var signals=new[]{"red","green","beacon","pins","feet"};
            lamps=new(Rig,Parts,signals);
            // The three emitters share a shelf. Point bulbs cast three white disks into
            // its underside. Throw a single overlapping wash toward the middle of the bench.
            foreach(var (light,fitting) in Lights)
            {
                if(fitting.circuit!="bench") continue;
                light.type=LightType.Spot;
                light.transform.SetLocalPositionAndRotation(fitting.position+.02f*fitting.direction,
                    Quaternion.LookRotation(fitting.direction+.75f*Vector3.right,Vector3.forward));
                light.spotAngle=104;
                light.innerSpotAngle=90;
                light.range=1.5f;
                light.intensity=1.65f*fitting.kilolumen;
            }
            // One physical lamp per fitting. Every level has its own lens material.
            var circuits=new HashSet<string>(signals);
            foreach(var lamp in Plan.lamps) circuits.Add(lamp.circuit);
            for(int level=1;level<levels.Length;level++)
                foreach(string circuit in circuits)
                    if(levels[level].Finish("Heron lamp / "+circuit) is Material paint)
                        distant.Add((paint,paint.GetColor("_EmissionColor"),circuit));
            SetEngines(90);
            Lines();
            Signals();
        }

        static MeshRenderer Skin(string name,Transform body,Mesh mesh,Material paint)
        {
            var part=new GameObject(name);
            part.transform.SetParent(body,false);
            part.AddComponent<MeshFilter>().sharedMesh=mesh;
            var skin=part.AddComponent<MeshRenderer>();
            skin.sharedMaterial=paint;
            skin.shadowCastingMode=ShadowCastingMode.Off;
            return skin;
        }

        internal override void Glow(string circuit,bool on)
        {
            if(glowing.TryGetValue(circuit,out bool last) && on==last) return;
            glowing[circuit]=on;
            lamps.Glow(circuit,on);
            foreach(var (paint,lit,name) in distant) if(name==circuit) paint.SetColor("_EmissionColor",on ? lit : Color.black);
        }

        void Signals()
        {
            bool markers=!game || game.systems?.IsOn("Markers")==true;
            Glow("red",markers);
            Glow("green",markers);
            Glow("beacon",markers);
            bool live=!game || game.Power.Live;
            Glow("pins",live && Rig["pins"]>=1);
            Glow("feet",live && game && (game.InOrbit || game.Hovering && game.Local.Clearance>0));
        }

        // Down from horizontal. The fore pair must always clear the aft pair in flight.
        internal void SetEngines(float angle)
        {
            foreach(var engine in Plan.engines) Rig[engine.channel]=Mathf.Max(angle,engine.leastInFlight);
            Rig.Pose();
        }

        internal static void SetEngines(ChannelRig rig,float[] angles,float push,bool weightless,float turn,float dt)
        {
            var engines=((HeronPlan)rig.Plan).engines;
            for(int i=0;i<engines.Length;i++)
            {
                var e=engines[i];
                float goal=Mathf.Clamp(ShipJoints.Goal(i,push,weightless,turn),e.leastInFlight,e.shaft.max);
                angles[i]=Mathf.MoveTowards(angles[i],goal,dt*e.shaft.speed);
                rig[e.channel]=Mathf.Max(angles[i],e.leastInFlight);
            }
            rig.Pose();
        }

        // Down to wheel contact = length*sin(angle) + drop*cos(angle) + wheel.
        // Extend the second flight only after the hinge reaches its lower stop.
        internal static (float angle,float more)? Reach(ShipPlan.Flight stair,float down)
        {
            if(!float.IsFinite(down) || down<0 || stair==null || stair.length<=0 || stair.steepest<=0) return null;
            float high=down-stair.wheel, steep=stair.steepest*Mathf.Deg2Rad;
            float length=(high-stair.drop*Mathf.Cos(steep))/Mathf.Sin(steep);
            if(length>stair.longest+.00001f) return null;
            if(length>=stair.length) return (stair.steepest,Mathf.Min(length,stair.longest)-stair.length);
            float radius=Mathf.Sqrt(stair.length*stair.length+stair.drop*stair.drop);
            float angle=Mathf.Asin(high/radius)-Mathf.Atan2(stair.drop,stair.length);
            return (angle*Mathf.Rad2Deg,0);
        }

        internal (float angle,float more)? Reach(float down) => Reach(Plan.stair,down);

        const int Sides=8;
        Mesh cables;
        Vector3[] points,normals;
        float paid=-1;

        void Lines()
        {
            cables=Own(new Mesh{name="Heron hoist lines"});
            cables.MarkDynamic();
            points=new Vector3[Plan.lines.Length*2*Sides];
            normals=new Vector3[points.Length];
            var slide=Rig.At(Plan.lines[0].above);
            var faces=new int[Plan.lines.Length*Sides*6];
            int f=0;
            for(int k=0;k<Plan.lines.Length;k++)
            {
                var line=Plan.lines[k];
                if(!slide || Rig.At(line.above)!=slide || Rig.At(line.below) is not Transform block || block.parent!=slide)
                    throw new System.IO.InvalidDataException("Heron line must run from the trolley to its hoist block");
                for(int j=0;j<Sides;j++)
                {
                    int i=2*(k*Sides+j), n=2*(k*Sides+(j+1)%Sides);
                    faces[f++]=i; faces[f++]=n; faces[f++]=i+1;
                    faces[f++]=i+1; faces[f++]=n; faces[f++]=n+1;
                }
            }
            Hang();
            cables.triangles=faces;
            var paint=Parts.Finish("Heron rope  /  Gear  /  Satin titanium");
            if(!paint) throw new System.IO.InvalidDataException("Heron has no rope finish");
            var skin=Skin("Hoist lines",slide,cables,paint);
            for(int level=0;level<levels.Length;level++)
                if(Plan.levels[level].slack<=.05f) Draw(level,"Heron/Lines",slide,skin);
        }

        // Both ends ride the cross slide. Only the drop changes their separation.
        void Hang()
        {
            if(paid==Rig["lines"]) return;
            paid=Rig["lines"];
            for(int k=0;k<Plan.lines.Length;k++)
            {
                var line=Plan.lines[k];
                var block=Rig.At(line.below);
                var a=line.top;
                var b=block.localPosition+block.localRotation*line.low;
                var axis=(b-a).normalized;
                var u=Vector3.Cross(axis,Mathf.Abs(axis.x)>.9f ? Vector3.up : Vector3.right).normalized;
                var v=Vector3.Cross(axis,u);
                for(int j=0;j<Sides;j++)
                {
                    int i=2*(k*Sides+j);
                    float angle=j*(2*Mathf.PI/Sides);
                    var normal=u*Mathf.Cos(angle)+v*Mathf.Sin(angle);
                    normals[i]=normals[i+1]=normal;
                    points[i]=a+normal*line.radius;
                    points[i+1]=b+normal*line.radius;
                }
            }
            cables.SetVertices(points);
            cables.SetNormals(normals);
            cables.RecalculateBounds();
        }

        private protected override void Tend()
        {
            fanSpeed=Mathf.MoveTowards(fanSpeed,game.EngineOn && !game.Lost ? 340+900*game.EngineSpool : 0,220*Time.deltaTime);
            if(fanSpeed>0) Rig["fans"]=Mathf.Repeat(Rig["fans"]+fanSpeed*Time.deltaTime,360);
        }

        private protected override void LateUpdate()
        {
            base.LateUpdate();
            Rig.Tick(Time.deltaTime);
            Hang();
            Signals();
        }
    }
}

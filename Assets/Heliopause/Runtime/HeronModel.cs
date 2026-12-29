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
            Stops();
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

        internal bool FrameWarned;
        internal bool Parked => !Rig.Working && Rig["lines"]==0 && Rig["jaws"]==0 && Rig["pins"]==0 &&
            Rig["trolley across"]==0 && Rig["trolley along"]==0 && Rig["slew"]==0;

        readonly Collider[] nearby=new Collider[48];
        ChannelPlan.Channel across,along,slew,lines,jaws;
        Transform block;
        float neutralLength,neutralWidth;
        Vector3 envelope;

        void Stops()
        {
            ChannelPlan.Channel Find(string name) => Array.Find(Plan.channels,c=>c.name==name && c.speed>0) ??
                throw new System.IO.InvalidDataException("Missing Heron travel rate for "+name);
            across=Find("trolley across");
            along=Find("trolley along");
            slew=Find("slew");
            lines=Find("lines");
            jaws=Find("jaws");
            block=Rig.At("Hoist block");
            neutralLength=Find("frame long").work;
            neutralWidth=Find("frame wide").work;
            // The unextended load frame has 340 mm corner posts. Leave 100 mm below
            // the lowest pin, and room for one step of rotation around the outside.
            var pin=Plan.load.pins[0]-Plan.load.roof;
            envelope=new(Mathf.Abs(pin.x)+.24f,.58f,Mathf.Abs(pin.z)+.24f);
        }

        bool Obstructed(float x,float z,float drop,float angle)
        {
            var at=transform.TransformPoint(Plan.load.roof+new Vector3(x,.48f-drop,z));
            int hits=Physics.OverlapBoxNonAlloc(at,envelope,nearby,transform.rotation*Quaternion.AngleAxis(-angle,Vector3.up),
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(hits==nearby.Length) return true;
            for(int i=0;i<hits;i++)
                if(!nearby[i].transform.IsChildOf(block)) return true;
            return false;
        }

        // Hold down to free the jaws and pay out. Hold up to bring the frame home.
        // Every step is powered and checked anew. Letting go arrests it even mid-stow.
        internal string Jog(Hands k,float dt)
        {
            const string stand="E   Stand";
            if(!game || game.Seat!=Expedition.Station.Window || game.Exterior || game.Outside || game.ChangingSeat ||
                game.Paused || game.Lost || game.Crew==null || game.Crew.Active || game.Crew.Connecting ||
                k==null || k.Context!=Ctx.Hoist || dt<=0 || k.Down(Act.Use) || k.Down(Act.Mount)) return stand;
            if(!game.Power.Live) return "Hoist unpowered     "+stand;
            if(game.EngineOn) return "Stop engines to use hoist     "+stand;
            if(!game.FreightLanded || !game.Local.Settled || !game.GearDown || game.Jacking || game.damage.LegsIntact!=Plan.legs.Length ||
                (game.Rotation*Vector3.up).y<.985f) return "Settle on level ground     "+stand;
            if(Rig.Working || Rig["pins"]!=0 || Rig["frame long"]!=neutralLength || Rig["frame wide"]!=neutralWidth) return "Hoist busy     "+stand;
            var haul=k.Haul;
            float turn=(k.Held(Act.CaretRight) || k.Held(Act.TurnRight) ? 1 : 0)-
                (k.Held(Act.CaretLeft) || k.Held(Act.TurnLeft) ? 1 : 0);
            const string vertical="     Ctrl   Lower     Space   Raise and stow     "+stand;
            string help=k.OnPad ? "W A S D   Move     D-pad left/right   Rotate"+vertical : "W A S D   Move     Left/right arrows   Rotate"+vertical;
            if(haul==Vector3.zero && turn==0) return help;
            dt=Mathf.Min(dt,.05f);
            float x=Rig[across.name],z=Rig[along.name],drop=Rig[lines.name],angle=Rig[slew.name];
            float Next(ChannelPlan.Channel c,float input) => Mathf.Clamp(Rig[c.name]+input*c.speed*dt,c.min,c.max);
            float Home(ChannelPlan.Channel c) => Mathf.MoveTowards(Rig[c.name],0,haul.y*c.speed*dt);
            if(haul.y>0)
            {
                // The interlock includes one metre. Square up on the last free
                // step above that boundary before attempting to cross it.
                float raised=Home(lines);
                if(raised>1) drop=raised;
                else if(angle!=0 || x!=0 || z!=0) (angle,x,z)=(Home(slew),Home(across),Home(along));
                else if(drop>0) drop=raised;
                else if(Rig[jaws.name]>0) Rig.Send(jaws.name,0,Home(jaws));
            }
            else if(haul.y<0)
            {
                if(Rig[jaws.name]<1) Rig.Send(jaws.name,1,Next(jaws,-haul.y));
                else drop=Next(lines,-haul.y);
            }
            else
            {
                // The operator faces aft. Right is port and forward is aft.
                x=Next(across,-haul.x);
                z=Next(along,-haul.z);
                if(turn!=0 && drop<1) return "Lower 1 m to rotate     "+stand;
                angle=Next(slew,-turn);
            }
            if(Obstructed(x,z,drop,angle)) return "Frame clearance     Space   Raise     "+stand;
            if(x!=Rig[across.name]) Rig.Send(across.name,x,x);
            if(z!=Rig[along.name]) Rig.Send(along.name,z,z);
            if(angle!=Rig[slew.name]) Rig.Send(slew.name,angle,angle);
            if(drop!=Rig[lines.name]) Rig.Send(lines.name,drop,drop);
            if(Parked) FrameWarned=false;
            return help;
        }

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

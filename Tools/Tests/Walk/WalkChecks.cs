#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // How it feels to walk, in numbers. First the bare curves, then the real
    // controller on a course of boxes, then a played walk through the ship.
    // Run HELIOPAUSE_FREIGHT_TEST=walk Tools/Tests/Freight/freight-tests.sh.
    // HELIOPAUSE_WALK_PART=Hops runs one part alone.
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class WalkChecks
    {
        const string Running="Heliopause.WalkTests";
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        const float Hand=.18f, Tick=1f/60;
        static Expedition game;
        static Footing feet;
        static Transform body;
        static CharacterController motor;

        public static void Start()
        {
            string only=Environment.GetEnvironmentVariable("HELIOPAUSE_WALK_PART");
            if(string.IsNullOrEmpty(only) || only==nameof(OnFoot)) ReliefMap.NewFlight=1;
            SessionState.SetBool(Running,true);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            ShaderUtil.allowAsyncCompilation=false;
            QualitySettings.realtimeReflectionProbes=false;
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Register() => EditorApplication.playModeStateChanged+=state=>
        {
            if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running,false)) return;
            game=Object.FindAnyObjectByType<Expedition>();
            game.StartCoroutine(Run());
        };

        static bool failed;
        static void Check(bool ok,string what)
        {
            Debug.Log((ok?"PASS ":"FAIL ")+what);
            failed|=!ok;
        }
        static void Say(FormattableString line) => Debug.Log("WALK "+FormattableString.Invariant(line));

        static IEnumerator Run()
        {
            yield return null;
            yield return new WaitForSeconds(1);
            feet=game.Feet;
            body=game.transform;
            motor=game.GetComponent<CharacterController>();
            typeof(Expedition).GetMethod("SetStation",Hidden).Invoke(game,new object[]{Expedition.Station.Walking});
            yield return new WaitForSeconds(1);
            string only=Environment.GetEnvironmentVariable("HELIOPAUSE_WALK_PART");
            int ran=0;
            if(string.IsNullOrEmpty(only) || only==nameof(OnFoot))
            {
                ran++;
                yield return OnFoot();
            }
            game.enabled=false;
            var settled=game.Rotation;
            foreach(Action part in new Action[]{Curves,Rates,HipsAndBoots,Course,RobotContact,Walls,Slopes,Hops,Ledges,RiverBank,Soles,Land,Precise,Tour,Treads,Allocations,Boarding})
            {
                if(part.Method.Name==nameof(Boarding) && string.IsNullOrEmpty(only)) continue;
                if(!string.IsNullOrEmpty(only) && part.Method.Name!=only) continue;
                ran++;
                try { part(); }
                catch(Exception error) { Check(false,part.Method.Name+" "+error); }
                game.StopTurn(settled);
                yield return null;
            }
            Check(ran>0,"a part ran");
            if(!failed) Debug.Log("PASS completed");
            EditorApplication.Exit(failed?1:0);
        }

        // ---- The bare curves

        static (float time,float way) Until(Legs legs,ref Vector3 speed,Vector3 wanted,float dt,Func<Vector3,bool> done)
        {
            float time=0,way=0;
            while(time<5 && !done(speed)) { way+=legs.Drive(ref speed,wanted,dt).magnitude; time+=dt; }
            return (time,way);
        }

        static void Launch()
        {
            foreach(bool deck in new[]{true,false})
            foreach(int hz in new[]{30,60,120})
            {
                float walk=deck?1.76f:2.65f, sprint=deck?Footing.DeckSprint:Footing.GroundSprint;
                var side=Vector3.right*Legs.Pace(Vector3.right,walk,sprint);
                Vector3 Go(bool run,Vector3 speed)
                {
                    var legs=Legs.For(deck,deck?9.81f:1.8f,1,WalkStyle.New,run);
                    var target=Vector3.forward*(run?sprint:walk);
                    var path=Vector3.zero;
                    for(int i=0;i<hz/4;i++) path+=legs.Drive(ref speed,target,1f/hz);
                    return path;
                }
                var plain=Go(false,Vector3.zero);
                var fast=Go(true,Vector3.zero);
                Check(fast.z>1.25f*plain.z && Mathf.Abs(fast.x)<.0001f,
                    $"Shift helps on the first step at {hz} Hz, deck {deck}, {plain.z:F3} to {fast.z:F3} m");
                var right=Go(true,side);
                var left=Go(true,-side);
                Check(right.x>0 && right.x<.20f && Mathf.Abs(right.x+left.x)<.0001f && Mathf.Abs(Go(false,side).x-right.x)<.0001f,
                    $"a sprint never prolongs a released strafe at {hz} Hz, deck {deck}, {right.x:F3} m");
            }
        }

        static void Curves()
        {
            Launch();
            const float dt=1f/960;
            foreach(var style in new[]{WalkStyle.New,WalkStyle.Heavy})
            foreach(var (place,deck,gravity,walk,sprint) in new[]{("deck",true,9.81f,1.76f,Footing.DeckSprint),("Vesper",false,1.80f,2.65f,Footing.GroundSprint),
                ("Lumen",false,1.57f,2.65f,Footing.GroundSprint),("Ochre",false,1.35f,2.65f,Footing.GroundSprint),("Rime",false,1.13f,2.65f,Footing.GroundSprint)})
            foreach(float pace in new[]{walk,sprint})
            {
                bool run=pace==sprint;
                var legs=Legs.For(deck,gravity,1,style,run);
                Vector3 ahead=Vector3.forward*pace, v=Vector3.zero, first=Vector3.zero;
                legs.Drive(ref first,ahead,Tick);
                var up=Until(legs,ref v,ahead,dt,x=>x==ahead);
                var stop=v; var halt=Until(legs,ref stop,Vector3.zero,dt,x=>x==Vector3.zero);
                var back=v; var still=Until(legs,ref back,-ahead,dt,x=>x.z<=0); var turned=Until(legs,ref back,-ahead,dt,x=>x==-ahead);
                var side=v; float slow=pace; var corner=Until(legs,ref side,Vector3.right*pace,dt,x=> { slow=Mathf.Min(slow,x.magnitude); return x==Vector3.right*pace; });
                Say($"curve {style} {place} {pace:F2} m/s | first frame {first.z:F2} m/s | full after {up.time:F2} s | stops in {halt.time:F2} s and {halt.way:F2} m | reverses in {still.time:F2}+{turned.time:F2} s | corner {corner.time:F2} s, slowest {slow:F2} m/s");
                if(style==WalkStyle.Heavy) continue;
                Check(first.z>.5f && first.z<(run?1.5f:1.2f) && up.time<(deck?run?.40f:.13f:run?1.0f:.32f),$"{place} at {pace:F2} moves on the first frame and is at full speed after {up.time:F2} s");
                Check(halt.way<(deck?run?.60f:.11f:run?2.3f:.45f) && still.time>.09f,$"{place} at {pace:F2} stops within two steps, {halt.way:F2} m, and a reversal takes {still.time+turned.time:F2} s");
            }
            float Slide(float gravity) { var v=Vector3.forward*Footing.GroundSprint; return Until(Legs.For(false,gravity,1,WalkStyle.New),ref v,Vector3.zero,dt,x=>x==Vector3.zero).way; }
            Check(Slide(1.13f)>Slide(1.35f) && Slide(1.35f)>Slide(1.57f) && Slide(1.57f)>Slide(1.80f),$"a lighter world stops later, {Slide(1.13f):F2} m on Rime and {Slide(1.80f):F2} m on Vesper");
            float P(float x,float z) => Legs.Pace(new Vector3(x,0,z).normalized,2.65f,Footing.GroundSprint);
            Say($"pace, sprinting: ahead {P(0,1):F2}, diagonal {P(1,1):F2}, sideways {P(1,0):F2}, back {P(0,-1):F2}");
            Check(P(0,1)==Footing.GroundSprint && P(1,1)>5 && Mathf.Abs(P(1,0)-2.2525f)<.001f && Mathf.Abs(P(0,-1)-1.855f)<.001f && Legs.Pace(Vector3.zero,1,2)==0,"nobody sprints sideways or backwards");
            Check(Mathf.Abs(Legs.Pace(Vector3.forward*.4f,2.65f,2.65f)-2.65f)<.001f,"half a stick is half of the pace, through the length of the input");
        }

        // The same keys at 30, 60 and 120 frames a second.
        static void Rates()
        {
            Vector3 Key(float t) => t<.5f ? Vector3.forward*Footing.GroundSprint : t<1 ? Vector3.right*Footing.GroundSprint : t<1.5f ? new Vector3(-1.9f,0,-1.9f) : t<2 ? Vector3.zero : Vector3.left*2.25f;
            foreach(bool deck in new[]{true,false})
            {
                Vector3[] at=new Vector3[4];
                float[] full=new float[4];
                int k=0;
                foreach(int rate in new[]{30,60,120,960})
                {
                    var legs=Legs.For(deck,1.35f,1,WalkStyle.New);
                    var v=Vector3.zero;
                    for(int i=0;i<rate*5/2;i++) { var step=legs.Drive(ref v,Key((i+.5f)/rate),1f/rate); at[k]+=step; full[k]+=step.magnitude; }
                    k++;
                }
                float worst=0;
                for(int i=0;i<3;i++) worst=Mathf.Max(worst,(at[i]-at[3]).magnitude/full[3]);
                Check(worst<.02f,$"30, 60 and 120 frames a second end the same walk {worst:P2} of the way apart, deck {deck}, {full[3]:F2} m");
            }
            float[] low=new float[3], left=new float[3];
            int n=0;
            foreach(int rate in new[]{30,60,120})
            {
                var knees=new Knees();
                knees.Land(2.4f);
                for(int i=0;i<rate/10*4;i++)
                {
                    knees.Tick(i<rate/10?.2f/(rate/10):0,1f/rate);
                    if(i==rate/10-1) low[n]=knees.Bend;
                    if(i==rate/5-1) left[n]=knees.Step;
                }
                n++;
            }
            Say($"knees after .1 s {low[0]:F4} {low[1]:F4} {low[2]:F4}, step left after .2 s {left[0]:F4} {left[1]:F4} {left[2]:F4}");
            Check(Mathf.Abs(low[0]/low[2]-1)<.02f && Mathf.Abs(left[0]/left[2]-1)<.02f,"knees bend alike at every frame rate");
        }

        static void HipsAndBoots()
        {
            // A boot that stands moves back exactly as fast as the body goes on.
            float slip=0;
            foreach(float pace in new[]{.6f,1.76f,2.65f,Footing.DeckSprint,Footing.GroundSprint})
            foreach(float lope in new[]{1,Legs.Lope(1.8f),Legs.Lope(1.13f)})
            {
                float length=Legs.Stride(pace,new(0,0,1),lope), stand=Legs.Contact(new(0,0,1),length);
                for(float p=0;p<stand-.02f;p+=.01f)
                    slip=Mathf.Max(slip,length*Mathf.Abs(Legs.Stroke(p,stand)-Legs.Stroke(p+.01f,stand)-.01f));
            }
            Check(slip<.0001f,$"a standing boot does not slide, {slip*1000:F3} mm in a hundredth of a step");
            foreach(var (place,lope,pace) in new[]{("deck",1f,1.76f),("deck",1f,Footing.DeckSprint),("Vesper",Legs.Lope(1.8f),2.65f),("Vesper",Legs.Lope(1.8f),Footing.GroundSprint),("Rime",Legs.Lope(1.13f),2.65f),("Rime",Legs.Lope(1.13f),Footing.GroundSprint)})
            {
                float now=Legs.Stride(pace,new(0,0,1),lope), old=Legs.OldStride(pace,Vector3.forward);
                Say($"stride {place} {pace:F2} m/s: {now:F2} m, {pace/now:F2} steps/s, before {old:F2} m, {pace/old:F2} steps/s");
            }
        }

        // ---- The real controller

        static void Put(Vector3 at,float yaw)
        {
            motor.enabled=false;
            body.position=at;
            body.rotation=feet.Facing(yaw);
            motor.enabled=true;
            Physics.SyncTransforms();
            feet.Reset();
            for(int i=0;i<20;i++) feet.Walk(Vector3.zero,false,false,false,Tick,true);
        }

        static void Step(Vector3 input,bool fast=false,bool jump=false,float dt=Tick) => feet.Walk(input,fast,jump,false,dt,true);
        static Vector3 Flat(Vector3 v) => new(v.x,0,v.z);
        static float Eye => body.position.y+game.eyes.transform.localPosition.y;

        static void Trace(WalkStyle style,string scene,float t,float pace,float eye) => Say($"TRACE,{style},{scene},{t:F4},{pace:F4},{eye:F4}");

        static readonly List<GameObject> boxes=new();
        static void Box(Vector3 low,Vector3 high)
        {
            var box=new GameObject("Course",typeof(BoxCollider));
            box.transform.position=(low+high)*.5f;
            box.transform.localScale=high-low;
            boxes.Add(box);
        }

        // A builder can still move between sweeps while it brakes or turns.
        static void RobotContact()
        {
            var o=new Vector3(80,300,0);
            var root=new GameObject("Yard").transform;
            boxes.Add(root.gameObject);
            var bank=GameObject.CreatePrimitive(PrimitiveType.Plane);
            bank.name="Fractured basalt";
            boxes.Add(bank);
            var yard=new RobotYard(root);
            var view=new HomeField.View{Yard=yard,Site=new HomeSite(),Root=root,Awake=true};
            var nearby=(List<HomeField.View>)game.Home.Near;
            nearby.Add(view);
            int world=OceanWorld.World;
            var held=new List<GroundChange>(GroundLedger.Current?.live ?? new());
            try
            {
                var robot=yard.Robots(1,1,null)[0];
                var box=(BoxCollider)yard.Solid[1][0];
                var hull=robot.Root.Find("Hull");
                // The folded arm can meet the pilot before the hull on a grade.
                var parts=robot.Root.GetComponentsInChildren<BoxCollider>(true);
                feet.Style=WalkStyle.New;
                foreach(var (tilt,grade,dug) in new[]{(0,0,false),(2,0,false),(2,12,false),(2,-12,false),(0,0,true),(2,12,true)})
                {
                    game.StopTurn(Quaternion.Euler(0,0,tilt));
                    var frame=Quaternion.Inverse(game.Rotation);
                    root.SetPositionAndRotation(o,frame);
                    bank.transform.SetPositionAndRotation(o,frame*Quaternion.Euler(-grade,0,0));
                    float height=Mathf.Tan(grade*Mathf.Deg2Rad);
                    if(dug)
                    {
                        var p=game.Rotation*o;
                        GroundLedger.Show(world,new(){new GroundChange(GroundKind.Dig,game.Latitude*OceanWorld.Radius+p.x,
                            game.Local.Position.y+p.y,game.SurfaceAngle*OceanWorld.Radius+p.z,default,.5f)});
                    }
                    foreach(bool crouch in new[]{false,true})
                    foreach(int side in new[]{0,90,180,270})
                    {
                        motor.enabled=false;
                        Physics.SyncTransforms();
                        var state=new RobotState{Heading=side,Ring=RobotRing.Charging};
                        void Show()
                        {
                            robot.Show(state,Tick);
                            Physics.SyncTransforms();
                        }
                        for(int i=0;i<40;i++) Show();
                        Put(root.TransformPoint(0,.08f-height*1.7f,-1.7f),0);
                        float worst=1;
                        float Walk(Vector3 input)
                        {
                            feet.Walk(input,false,false,crouch,Tick,true);
                            float gap=float.PositiveInfinity;
                            for(int k=0;k<=20;k++)
                            {
                                var p=body.position+body.up*Mathf.Lerp(motor.radius,motor.height-motor.radius,k/20f);
                                foreach(var part in parts)
                                    if(part.enabled && (part==box || robot.Arm(part)))
                                        gap=Mathf.Min(gap,Vector3.Distance(p,part.ClosestPoint(p))-motor.radius);
                            }
                            worst=Mathf.Min(worst,gap);
                            return gap;
                        }
                        float parked=0;
                        for(int i=0;i<75;i++) parked=Walk(Vector3.forward);
                        state.Ring=RobotRing.Working;
                        for(int i=0;i<3;i++)
                        {
                            state.Position-=new Vector3(0,height,1)*.025f;
                            Show();
                            Walk(Vector3.forward);
                        }
                        for(int i=0;i<18;i++) Walk(Vector3.forward);
                        for(int i=0;i<6;i++)
                        {
                            state.Heading+=1.5f;
                            Show();
                            Walk(Vector3.forward);
                        }
                        var start=body.position;
                        for(int i=0;i<24;i++) Walk(new Vector3(.9f,0,.3f));
                        float slide=Vector3.Dot(body.position-start,root.right);
                        bool fits=Vector3.Distance(box.transform.position,hull.position)<.001f && Quaternion.Angle(box.transform.rotation,hull.rotation)<.1f;
                        Check(feet.GravityWalk==(tilt!=0) && feet.OnSoil==dug && fits && parked<.05f && worst>-.0005f && slide>.22f,
                            $"robot tilt {tilt} grade {grade} dug {dug}/{feet.OnSoil} low {crouch} side {side} parked {parked:F4} closest {worst:F4} slide {slide:F3} fit {fits}");
                    }
                }
            }
            finally
            {
                GroundLedger.Show(world,held);
                nearby.Remove(view);
                yard.Dispose();
                Clean();
            }
        }

        static void Course()
        {
            int world=OceanWorld.World;
            // High over the ship, so nothing else is in the way.
            var o=new Vector3(80,300,0);
            game.StopTurn(Quaternion.identity);
            Box(o+new Vector3(-6,-1,-6),o+new Vector3(6,0,80));
            for(int i=0;i<8;i++) Box(o+new Vector3(20,-1,2+.28f*i),o+new Vector3(23,.17f*(i+1),2+.28f*(i+1)));
            Box(o+new Vector3(20,-1,-6),o+new Vector3(23,0,2));
            Box(o+new Vector3(20,-1,2+.28f*8),o+new Vector3(23,.17f*8,20));
            Box(o+new Vector3(30,-1,-6),o+new Vector3(33,0,2));
            Box(o+new Vector3(30,-1,2),o+new Vector3(33,.2f,20));
            Physics.SyncTransforms();
            try
            {
                var way=new Dictionary<(WalkStyle,int),float>();
                foreach(var style in new[]{WalkStyle.Old,WalkStyle.New,WalkStyle.Heavy})
                {
                    feet.Style=style;
                    foreach(var (name,fast,seconds) in new[]{("walk",false,1f),("sprint",true,1.4f)})
                    {
                        Put(o+new Vector3(0,.03f,0),0);
                        var was=body.position;
                        for(int i=0;i<240;i++)
                        {
                            Step(i*Tick<seconds?Vector3.forward:Vector3.zero,fast);
                            Trace(style,name,(i+1)*Tick,Flat(body.position-was).magnitude/Tick,Eye-o.y);
                            was=body.position;
                        }
                    }
                    Put(o+new Vector3(0,.03f,0),0);
                    var last=body.position;
                    for(int i=0;i<240;i++)
                    {
                        body.rotation=feet.Facing(i<90?0:180);
                        Step(Vector3.forward,true);
                        Trace(style,"reverse",(i+1)*Tick,(body.position-last).z/Tick,Eye-o.y);
                        last=body.position;
                    }
                    foreach(var (name,x,fast,from) in new[]{("step",31.5f,false,0f),("steprun",31.5f,true,-2f),("stairs",21.5f,false,0f)})
                    {
                        Put(o+new Vector3(x,.03f,from),0);
                        float peak=0,low=float.PositiveInfinity,eye=Eye;
                        var before=body.position;
                        for(int i=0;i<180;i++)
                        {
                            Step(Vector3.forward,fast);
                            float pace=Flat(body.position-before).magnitude/Tick, rise=(Eye-eye)/Tick;
                            Trace(style,name,(i+1)*Tick,pace,Eye-o.y);
                            peak=Mathf.Max(peak,rise);
                            if(i>35 && i<150) low=Mathf.Min(low,pace);
                            (before,eye)=(body.position,Eye);
                        }
                        Say($"{style} {name}: eye rises at most {peak:F2} m/s, slowest frame on the way {low:F2} m/s, ends {body.position.y-o.y:F2} m up");
                        if(style==WalkStyle.New) Check(peak<2.7f && low>(fast?4.5f:2.2f) && body.position.y-o.y>(name=="stairs"?1.3f:.19f),$"{name} lifts the eye at {peak:F2} m/s and costs no speed, {low:F2} m/s");
                    }
                    Put(o+new Vector3(0,.03f,0),0);
                    float ground=Eye,deepest=0,air=0;
                    for(int i=0;i<200;i++)
                    {
                        Step(i<60?Vector3.forward:Vector3.zero,false,i==40);
                        Trace(style,"jump",(i+1)*Tick,0,Eye-o.y);
                        if(!feet.Grounded) air+=Tick;
                        else if(i>42) deepest=Mathf.Max(deepest,ground-Eye);
                    }
                    Say($"{style} jump: {air:F2} s in the air, eye dips {deepest*100:F1} cm");
                }
                feet.Style=WalkStyle.New;
                float share=game.Settings.bob;
                game.Settings.bob=0;
                Put(o+new Vector3(0,.03f,0),0);
                float still=Eye-body.position.y,most=0;
                for(int i=0;i<240;i++) { Step(i<150?Vector3.forward:Vector3.zero,true,i==70); most=Mathf.Max(most,(game.eyes.transform.localPosition-new Vector3(0,still,.11f)).magnitude); }
                game.Settings.bob=share;
                Check(most<.004f,$"with body motion at zero the eye keeps its place over the boots within {most*1000:F1} mm, through a sprint, a jump and a stop");

                foreach(int planet in new[]{0,1,2,3})
                {
                    OceanWorld.World=planet;
                    foreach(int rate in new[]{30,60,120})
                    {
                        Put(o+new Vector3(0,.03f,0),0);
                        float from=body.position.z;
                        for(int i=0;i<rate*4;i++) Step(i<rate*3/2?Vector3.forward:Vector3.zero,true,false,1f/rate);
                        way[(WalkStyle.New,rate)]=body.position.z-from;
                    }
                    float a=way[(WalkStyle.New,30)],b=way[(WalkStyle.New,60)],c=way[(WalkStyle.New,120)];
                    Check(Mathf.Abs(a/c-1)<.02f && Mathf.Abs(b/c-1)<.02f,$"{OceanWorld.Name(planet)}, {Orbit.GravityAt(game.Altitude):F2} m/s2: 1.5 s of sprint and the stop cover {a:F2}, {b:F2} and {c:F2} m at 30, 60 and 120 frames a second");
                }
            }
            finally
            {
                OceanWorld.World=world;
                feet.Style=WalkStyle.New;
                foreach(var box in boxes) Object.DestroyImmediate(box);
                boxes.Clear();
                Physics.SyncTransforms();
            }
        }

        // ---- Where a body with momentum can go wrong

        // Pushing on a wall, brushing along it and standing in a corner, on both motors.
        static void Walls()
        {
            var o=new Vector3(80,300,0);
            Box(o+new Vector3(-20,-1,-20),o+new Vector3(20,0,20));
            Box(o+new Vector3(-20,0,4),o+new Vector3(20,3,5));
            Box(o+new Vector3(6,0,-20),o+new Vector3(7,3,20));
            try
            {
                foreach(float tilt in new[]{0,3f,20f,-20f})
                {
                    game.StopTurn(Quaternion.Euler(0,0,tilt));
                    Physics.SyncTransforms();
                    foreach(var style in new[]{WalkStyle.Old,WalkStyle.New})
                    foreach(var (name,x,yaw,brush) in new[]{("straight on",0f,0f,false),("at 60 degrees",-8f,30f,true),("at 30 degrees",-12f,60f,true),("into a corner",4f,45f,false)})
                    {
                        feet.Style=style;
                        string line="";
                        float slowest=9,fastest=0,shake=0,most=0;
                        foreach(int rate in new[]{30,60,120})
                        {
                            Put(o+new Vector3(x,.03f,1.5f),yaw);
                            Vector3 was=body.position, ran=default;
                            int n=rate*2;
                            for(int i=0;i<n;i++)
                            {
                                Step(Vector3.forward,true,false,1f/rate);
                                var v=Flat(body.position-was)*rate;
                                if(i>n*2/3) { shake=Mathf.Max(shake,(v-ran).magnitude); most=Mathf.Max(most,feet.Heave.magnitude); }
                                (was,ran)=(body.position,v);
                            }
                            slowest=Mathf.Min(slowest,ran.magnitude); fastest=Mathf.Max(fastest,ran.magnitude);
                            line+=$" {ran.magnitude:F2}";
                        }
                        Say($"wall {name}, tilt {tilt:F0}, {style}: ends at{line} m/s at 30, 60 and 120, speed changes by {shake:F3} m/s from frame to frame, load {most:F3}");
                        bool pace=brush ? slowest>Footing.GroundSprint*(yaw>45?.6f:.35f) : fastest<.05f;
                        if(style==WalkStyle.New) Check(pace && shake<.05f && most<.1f && fastest-slowest<.12f,
                            $"a sprint {name} on a wall is steady, tilt {tilt:F0}, {slowest:F2} to {fastest:F2} m/s, shake {shake:F3}, load {most:F3}");
                    }
                }
            }
            finally { Clean(); }
        }

        static void Clean()
        {
            foreach(var box in boxes) Object.DestroyImmediate(box);
            boxes.Clear();
            feet.Style=WalkStyle.New;
            game.StopTurn(Quaternion.identity);
            Physics.SyncTransforms();
        }

        // Up, down and across a grade, then the keys are let go.
        static void Slopes()
        {
            var o=new Vector3(80,300,0);
            try
            {
                GradeChanges(o);
                Clean();
                foreach(float grade in new[]{8f,20f,32f,40f})
                foreach(float tilt in new[]{0,3f})
                {
                    var slab=new GameObject("Course",typeof(BoxCollider));
                    slab.transform.SetPositionAndRotation(o,Quaternion.Euler(-grade,0,0));
                    slab.transform.localScale=new(60,1,80);
                    boxes.Add(slab);
                    game.StopTurn(Quaternion.Euler(0,0,tilt));
                    Physics.SyncTransforms();
                    foreach(var style in new[]{WalkStyle.Old,WalkStyle.New})
                    {
                        feet.Style=style;
                        float creep=0,air=0,jolt=0;
                        string line="";
                        foreach(var (name,yaw) in new[]{("up",0f),("down",180f),("across",90f)})
                        {
                            line+=$" | {name}";
                            foreach(int rate in new[]{30,60,120})
                            {
                                Put(o+new Vector3(0,.60f/Mathf.Cos(grade*Mathf.Deg2Rad),0),yaw);
                                Vector3 was=body.position, from=was;
                                float eye=Eye, climb=0;
                                for(int i=0;i<rate*3/2;i++)
                                {
                                    Step(Vector3.forward,true,false,1f/rate);
                                    if(!feet.Grounded) air+=1f/rate;
                                    float up=(Eye-eye)*rate;
                                    if(i>rate) jolt=Mathf.Max(jolt,Mathf.Abs(up-climb));
                                    (eye,climb)=(Eye,up);
                                }
                                line+=$" {Flat(body.position-from).magnitude:F2}";
                                for(int i=0;i<rate;i++) Step(Vector3.zero,false,false,1f/rate);
                                was=body.position;
                                for(int i=0;i<rate*2;i++) Step(Vector3.zero,false,false,1f/rate);
                                creep=Mathf.Max(creep,(body.position-was).magnitude);
                            }
                        }
                        Say($"grade {grade:F0}, tilt {tilt:F0}, {style}: metres in 1.5 s at 30, 60, 120{line} | in the air {air:F2} s, eye changes speed by {jolt:F2} m/s in a frame, creeps {creep*1000:F1} mm in 2 s");
                        if(style==WalkStyle.New) Check(creep<.004f,$"nobody slides down {grade:F0} degrees with the keys released, tilt {tilt:F0}, {creep*1000:F1} mm");
                    }
                    Clean();
                }
            }
            finally { Clean(); }
        }

        static void GradeChanges(Vector3 origin)
        {
            // Only terrain meshes feed Uphill. Across this plane the rise is zero,
            // so we can sample a crest at the exact same instant at every rate.
            game.StopTurn(Quaternion.identity);
            var hill=GameObject.CreatePrimitive(PrimitiveType.Plane);
            boxes.Add(hill);
            hill.name="Fractured basalt";
            hill.transform.SetPositionAndRotation(origin,Quaternion.Euler(-30,0,0));
            hill.transform.localScale=new(6,1,6);
            feet.Style=WalkStyle.New;
            var start=origin+Vector3.up*.08f;
            var level=Vector3.right;
            foreach(int hz in new[]{30,60,120})
            {
                Put(start,0);
                float dt=1f/hz, distance=0, grade=0;
                void Sample(string name,Vector3 way,int ticks)
                {
                    float pace=0;
                    for(int i=0;i<ticks*hz/60;i++)
                    {
                        pace=2.65f*feet.Uphill(way,dt);
                        if(way!=Vector3.zero) distance+=pace*dt;
                    }
                    for(int i=0;i<ticks;i++)
                        grade=way==Vector3.zero ? Mathf.MoveTowards(grade,0,.1f) :
                            Mathf.Lerp(grade,way.z*Mathf.Tan(30*Mathf.Deg2Rad),.12f);
                    Check(Mathf.Abs(pace-2.65f*SoilMotor.Pace(grade))<.001f,
                        $"grade {hz} Hz {name}, available {pace:F4} m/s, integrated {distance:F4} m");
                }
                Sample("flat",level,30);
                Sample("enter",Vector3.forward,6);
                Sample("climb",Vector3.forward,24);
                Sample("crest",level,6);
                Sample("climb again",Vector3.forward,30);
                Sample("braking",Vector3.zero,2);
                Sample("stopped",Vector3.zero,28);
                Sample("restart",Vector3.forward,30);
                Sample("reverse",Vector3.back,6);
                Sample("uphill again",Vector3.forward,30);
                feet.Reset();
                Check(feet.Uphill(level,dt)==1,$"no hill after reset at {hz} Hz");

                int contacts=feet.Contacts;
                distance=0;
                void WalkPart(string name,Vector3 input,int ticks)
                {
                    for(int i=0;i<ticks*hz/60;i++)
                    {
                        Step(input,dt:dt);
                        distance+=feet.Pace*dt;
                    }
                    Say($"slope {hz} Hz {name} {feet.Pace:F3} m/s, {distance:F3} m, phase {feet.StridePhase:F2}, contacts {feet.Contacts-contacts}");
                }
                hill.transform.rotation=Quaternion.identity;
                Put(start,0);
                WalkPart("flat",Vector3.forward,60);
                hill.transform.rotation=Quaternion.Euler(-30,0,0);
                Put(start,0);
                contacts=feet.Contacts;
                distance=0;
                WalkPart("enter",Vector3.forward,12);
                WalkPart("climb",Vector3.forward,48);
                WalkPart("level",level,60);
                WalkPart("climb",Vector3.forward,60);
                WalkPart("reverse",Vector3.back,60);
                WalkPart("stop",Vector3.zero,60);
                Check(feet.Pace<.01f && feet.Contacts>contacts,$"steps then rest at {hz} Hz");
            }
        }

        static void JumpPush(Vector3 start)
        {
            Put(start,0);
            float ease=game.Load.Pace;
            var thrust=typeof(Footing).GetField("thrust",Hidden);
            var push=typeof(Footing).GetMethod("PushOn",Hidden);
            // Exact last tick, short remainder, release and the speed after a roof hit.
            foreach(var (remaining,held,speed) in new[]{(Tick,true,1f),(Tick/2,true,1f),(Tick/2,false,1f),(Tick/2,true,0f),(Tick/2,true,-1f)})
            {
                feet.Plunge(Vector3.zero,speed);
                thrust.SetValue(feet,remaining);
                push.Invoke(feet,new object[]{held,true,Tick,1f});
                float expected=held && speed>0 ? .38f*ease*remaining/.2f : 0;
                Check((float)thrust.GetValue(feet)==0 && Mathf.Abs(feet.VerticalSpeed-speed-expected)<.00001f,
                    $"last {remaining:F5} s held {held} rising at {speed} adds {feet.VerticalSpeed-speed:F5} m/s");
            }

            float gravity=Orbit.GravityAt(game.Altitude), scale=Mathf.Sqrt(gravity/1.8f);
            Check(OceanWorld.World==0 && game.Outside && !game.InOrbit,$"level Vesper at {gravity:F3} m/s²");
            foreach(string mode in new[]{"tap","midway","hold"})
            {
                float low=float.MaxValue,high=0;
                foreach(int hz in new[]{30,60,120})
                {
                    Put(start,0);
                    float dt=1f/hz, ground=body.position.y, apex=0, extra=0;
                    // Release on the nearest input frame to halfway through the push.
                    int ticks=mode=="tap" ? 0 : mode=="midway" ? Mathf.RoundToInt(.1f*hz/scale) : hz;
                    int jumps=feet.Jumps, air=0;
                    float previous=(ticks==0 ? 1.28f : 1.42f)*scale*Mathf.Sqrt(ease);
                    for(int i=0;i<3*hz;i++)
                    {
                        feet.Walk(Vector3.zero,false,i==0 || air==2,false,dt,true,air<ticks);
                        if(feet.Jumps==jumps) continue;
                        if(feet.Grounded) break;
                        extra+=feet.VerticalSpeed-previous+gravity*dt;
                        previous=feet.VerticalSpeed;
                        apex=Mathf.Max(apex,body.position.y-ground);
                        air++;
                    }
                    float expected=.38f*scale*ease*Mathf.Min(1,ticks*dt*scale/.2f);
                    Check(air>2 && feet.Grounded && feet.Jumps==jumps+1 && Mathf.Abs(extra-expected)<.001f,
                        $"{mode} {hz} Hz extra {extra:F5} of {expected:F5} m/s, apex {apex:F4} m, jumps {feet.Jumps-jumps}");
                    low=Mathf.Min(low,apex);
                    high=Mathf.Max(high,apex);
                }
                Say($"{mode} apex spread {(high-low)*1000:F1} mm");
            }
        }

        // Runs one way and presses jump again and again before every landing. Each
        // flight goes where he runs, and no farther aside than after a single press.
        static void Hops()
        {
            var o=new Vector3(80,300,0);
            int world=OceanWorld.World;
            var held=new List<GroundChange>(GroundLedger.Current?.live ?? new());
            try
            {
                foreach(var (grade,tilt,dug) in new[]{(0f,0f,false),(0f,3f,false),(12f,0f,false),(12f,3f,false),(25f,0f,false),(25f,3f,false),(0f,0f,true),(12f,3f,true)})
                {
                    game.StopTurn(Quaternion.Euler(0,0,tilt));
                    var frame=Quaternion.Inverse(game.Rotation);
                    var slab=GameObject.CreatePrimitive(PrimitiveType.Plane);
                    slab.name=dug?"Fractured basalt":"Course";
                    slab.transform.SetPositionAndRotation(o,frame*Quaternion.Euler(-grade,0,0));
                    slab.transform.localScale=new(40,1,40);
                    boxes.Add(slab);
                    if(dug)
                    {
                        var changes=new List<GroundChange>();
                        for(int x=-40;x<=40;x+=8) for(int z=-40;z<=40;z+=8)
                        {
                            var p=game.Rotation*(o+frame*new Vector3(x,z*Mathf.Tan(grade*Mathf.Deg2Rad),z));
                            changes.Add(new GroundChange(GroundKind.Dig,game.Latitude*OceanWorld.Radius+p.x,
                                game.Local.Position.y+p.y,game.SurfaceAngle*OceanWorld.Radius+p.z,default,.5f));
                        }
                        GroundLedger.Show(world,changes);
                    }
                    Physics.SyncTransforms();
                    var up=frame*Vector3.up;
                    if(grade==0 && tilt==0 && !dug) JumpPush(o+up*.08f);
                    foreach(int rate in new[]{30,60,120})
                    {
                        float worst=0, first=0, kept=1;
                        int fewest=4, soft=0;
                        string at="", line="";
                        for(int yaw=0;yaw<360;yaw+=45)
                        {
                            Put(o+up*.08f,yaw);
                            for(int i=0;i<rate;i++) Step(Vector3.forward,true,false,1f/rate);
                            var from=body.position;
                            bool flying=false;
                            int n=0;
                            line+=$" | {yaw}:";
                            for(int i=0;i<rate*12 && n<4;i++)
                            {
                                // One press starts it. Then a finger that hammers, eight times a second.
                                bool press=i==0 || flying && i%(rate/8)==0 || n>0 && !flying && i%(rate/8)==0;
                                float ran=Vector3.Dot(feet.Momentum,body.forward);
                                Step(Vector3.forward,true,press,1f/rate);
                                if(feet.OnSoil) soft++;
                                if(!feet.Grounded && !flying)
                                {
                                    flying=true;
                                    from=body.position;
                                    kept=Mathf.Min(kept,Vector3.Dot(feet.Momentum,body.forward)/Mathf.Max(.1f,ran));
                                }
                                else if(feet.Grounded && flying)
                                {
                                    flying=false;
                                    var way=Vector3.ProjectOnPlane(body.position-from,up);
                                    if(way.magnitude<.5f) continue;
                                    float aside=Vector3.SignedAngle(body.forward,way,up);
                                    line+=$" {aside:F1}";
                                    if(n++==0) first=Mathf.Max(first,Mathf.Abs(aside));
                                    else if(Mathf.Abs(aside)>Mathf.Abs(worst)) (worst,at)=(aside,$"heading {yaw}, jump {n}");
                                }
                            }
                            fewest=Mathf.Min(fewest,n);
                        }
                        Say($"hops grade {grade:F0} tilt {tilt:F0} dug {dug} {rate} Hz: degrees aside{line}");
                        Check(fewest>=2 && dug==soft>0 && Mathf.Abs(worst)<1.5f && first<1.5f && kept>.95f,
                            $"hammering jump keeps the way of a run, grade {grade:F0}, tilt {tilt:F0}, dug {dug}, {rate} Hz: {worst:F1} degrees at {at}, first jump {first:F1}, a take-off keeps {kept:P0} of the pace, soil {soft>0}, at least {fewest} jumps");
                    }
                    GroundLedger.Show(world,held);
                    Clean();
                }
            }
            finally { GroundLedger.Show(world,held); Clean(); }
        }

        // Lets go shortly before a drop outside, as on the roof of a home.
        static void Ledges()
        {
            var o=new Vector3(80,300,0);
            Box(o+new Vector3(-4,-1,-8),o+new Vector3(4,0,0));
            Box(o+new Vector3(-20,-5,-20),o+new Vector3(20,-3,20));
            Physics.SyncTransforms();
            try
            {
                foreach(bool fast in new[]{false,true})
                {
                    int fell=0,runs=0;
                    for(float gap=.05f;gap<1.9f;gap+=.05f)
                    {
                        Put(o+new Vector3(0,.03f,-6),0);
                        for(int i=0;i<300 && body.position.z<o.z-gap;i++) Step(Vector3.forward,fast);
                        for(int i=0;i<90;i++) Step(Vector3.zero);
                        runs++;
                        if(body.position.y<o.y-.5f) fell++;
                    }
                    Check(fell==0,$"a {(fast?"sprint":"walk")} let go before a drop outside stays on top, {fell} of {runs} fell");
                    Put(o+new Vector3(0,.03f,-6),0);
                    for(int i=0;i<300;i++) Step(Vector3.forward,fast);
                    Check(body.position.y<o.y-2.5f,"and with the key held they walk off");
                }
            }
            finally { Clean(); }

            var rig=(SuitRig)typeof(Footing).GetField("rig",Hidden).GetValue(feet);
            int Prints(bool left) => game.TryGetComponent<Footprints>(out var tracks) ? (left?tracks.Left:tracks.Right) : 0;
            foreach(var (home,height,run) in new[]{(false,.52f,3f),(true,.52f,3.4f),(false,1f,3f)})
            {
                Mesh mesh=null;
                try
                {
                    var basePlane=GameObject.CreatePrimitive(PrimitiveType.Plane);
                    boxes.Add(basePlane);
                    basePlane.name="Ocean island";
                    basePlane.transform.position=o;
                    var lip=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    boxes.Add(lip);
                    Object.DestroyImmediate(lip.GetComponent<BoxCollider>());
                    // Terrain reads the grass and rock cover from the second UV set.
                    mesh=lip.GetComponent<MeshFilter>().mesh;
                    mesh.uv2=new Vector2[mesh.vertexCount];
                    var top=lip.AddComponent<MeshCollider>();
                    top.sharedMesh=mesh;
                    lip.name=home?"Home shell":"Ocean island";
                    lip.transform.position=o+new Vector3(0,height*.5f,2);
                    lip.transform.localScale=new Vector3(4,height,4);
                    Put(o+new Vector3(0,.05f,-run),0);
                    int start=feet.Contacts;
                    for(int i=0;i<180 && !feet.Hoisting;i++) Step(Vector3.forward);
                    bool hands=height>.62f, left=feet.StridePhase>=1;
                    var lead=left?rig.Left:rig.Right;
                    int before=feet.Contacts, prints=Prints(left), other=Prints(!left);
                    string label=$"{lip.name} {height} m, left {left}";
                    Check(feet.Hoisting && feet.Clinging==hands && before>start && lead.Floor.collider!=top,
                        $"{label} reached after walking on the lower floor");
                    bool planted=false;
                    for(int i=0;i<120 && feet.Hoisting;i++)
                    {
                        Step(Vector3.forward);
                        if(feet.Contacts==before || planted) continue;
                        planted=true;
                        Check(!hands && feet.Hoisting && (feet.StridePhase<1)==left && lead.Floor.collider==top &&
                            Mathf.Abs(lead.Sole.y-o.y-height)<.04f,$"{label} leading sole lands on top during the step");
                        Say($"{label} contact {feet.Contacts}, floor {lead.Floor.collider}, sound {feet.LastFootfall}, sole {lead.Sole}");
                    }
                    int after=before+(hands?0:1);
                    Check(!feet.Hoisting && planted!=hands && feet.Contacts==after &&
                        Prints(left)==prints+(hands||home?0:1) && Prints(!left)==other,
                        $"{label} contacts {before} to {feet.Contacts}, terrain strikes {Prints(left)-prints}/{Prints(!left)-other}");
                    if(hands) continue;
                    for(int i=0;i<4;i++) Step(Vector3.forward);
                    Check(feet.Contacts==after && lead.Floor.collider==top,$"{label} no second plant on walking on");
                    for(int i=0;i<60 && feet.Contacts==after;i++) Step(Vector3.forward);
                    Check(feet.Contacts==after+1 && (feet.StridePhase<1)!=left && (left?rig.Right:rig.Left).Floor.collider==top,
                        $"{label} next stride lands on the other foot");
                }
                finally { feet.Reset(); Clean(); Object.DestroyImmediate(mesh); }
            }
        }

        // Start the pull at the waterline of a filled suit. The course is
        // above the ship so the motor crosses the lip without real waves.
        static void RiverBank()
        {
            var o=new Vector3(80,300,0);
            const float depth=1.61f;
            feet.Style=WalkStyle.New;
            game.StopTurn(Quaternion.identity);
            try
            {
                Box(Vector3.zero,Vector3.one);
                var cap=boxes[^1];
                cap.name="Fractured basalt";
                foreach(float high in new[]{.28f,1.05f,1.15f,1.25f,1.60f,1.90f})
                foreach(float kg in new[]{0f,240f})
                {
                    float bottom=Mathf.Min(.5f,high-.4f);
                    cap.transform.localScale=new Vector3(4,high-bottom,3);
                    cap.transform.position=o+new Vector3(0,depth+(high+bottom)*.5f,1.8f);
                    motor.enabled=false;
                    body.SetPositionAndRotation(o,Quaternion.identity);
                    motor.enabled=true;
                    feet.Reset();
                    Physics.SyncTransforms();
                    float pace=new Burden(kg).Pace;
                    bool caught=feet.Ashore(Vector3.forward,depth,pace);
                    for(int i=0;caught && i<480 && body.position.z<.55f;i++) Step(Vector3.zero);
                    Check(caught && body.position.z>=.55f && body.position.y>=o.y+depth+high-.05f,
                        $"over a {high} m river shelf with {kg} kg");
                }
                feet.Reset();
                motor.enabled=false;
                body.position=o+Vector3.forward*.5f;
                motor.enabled=true;
                Physics.SyncTransforms();
                Check(!feet.Ashore(Vector3.forward,depth,1),"no pull through the underside of the cap");
            }
            finally { feet.Reset(); Clean(); }
        }

        // The real rig. A sole on the floor must not travel.
        static void Soles()
        {
            var o=new Vector3(80,300,0);
            Box(o+new Vector3(-30,-1,-30),o+new Vector3(30,0,30));
            Physics.SyncTransforms();
            try
            {
                foreach(var style in new[]{WalkStyle.Old,WalkStyle.New})
                foreach(var (name,way) in new[]{("ahead",new Vector3(0,0,1)),("a little aside",new Vector3(.26f,0,.97f)),("diagonal",new Vector3(.707f,0,.707f)),("sideways",new Vector3(1,0,0)),("back",new Vector3(0,0,-1))})
                foreach(bool fast in new[]{false,true})
                {
                    if(fast && way.z<.5f) continue;
                    feet.Style=style;
                    float start=0,run=0,stop=0,down=0,all=0,rise=0;
                    Put(o+new Vector3(0,.03f,0),0);
                    Vector3[] at={body.position,body.position};
                    for(int k=0;k<2;k++) { feet.TryLeg(k==0,out _,out at[k]); }
                    for(int i=0;i<210;i++)
                    {
                        Step(i<120?way:Vector3.zero,fast);
                        int low=0;
                        for(int k=0;k<2;k++)
                        {
                            feet.TryLeg(k==0,out _,out var sole);
                            if(sole.y-o.y<.012f)
                            {
                                low++;
                                float slip=Flat(sole-at[k]).magnitude;
                                if(i<25) start+=slip; else if(i<120) run+=slip; else stop+=slip;
                            }
                            at[k]=sole;
                            rise=Mathf.Max(rise,sole.y-o.y);
                        }
                        if(i is >=60 and <120) { all++; if(low>0) down++; }
                    }
                    Say($"soles {style} {name} {(fast?"sprint":"walk")}: slide {start*100:F1} cm in the start, {run/95*6000:F1} cm for each second of the way, {stop*100:F1} cm in the stop, a boot down {down/all:P0} of the time, highest {rise*100:F1} cm");
                    if(style==WalkStyle.New) Check(start<.55f && run/95*60<.9f && stop<.45f,$"boots {name} at a {(fast?"sprint":"walk")} hardly slide on the floor, {run/95*6000:F0} cm a second and {stop*100:F0} cm in the stop");
                }
            }
            finally { Clean(); }
        }

        // The real ground round the ship, eight ways from several places.
        static void Land()
        {
            float Floor(Vector3 p) => Physics.Raycast(p+Vector3.up*60,Vector3.down,out var hit,140,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)?hit.point.y:float.NaN;
            foreach(var style in new[]{WalkStyle.Old,WalkStyle.New})
            {
                feet.Style=style;
                float apart=0,creep=0,air=0,time=0,jolt=0,joltSum=0; int stuck=0,runs=0,joltN=0;
                string worst="";
                foreach(var p in new[]{new Vector3(18,0,-6),new Vector3(-20,0,8),new Vector3(26,0,24),new Vector3(-30,0,-26),new Vector3(4,0,40)})
                for(int d=0;d<8;d++)
                {
                    float y=Floor(p);
                    if(float.IsNaN(y)) continue;
                    var end=new Vector3[3];
                    float[] ran=new float[3];
                    int k=0;
                    foreach(int rate in new[]{30,60,120})
                    {
                        Put(new(p.x,y+.05f,p.z),d*45);
                        var from=body.position;
                        float eye=Eye,climb=0;
                        for(int i=0;i<rate*2;i++)
                        {
                            Step(Vector3.forward,true,false,1f/rate);
                            time+=1f/rate; if(!feet.Grounded) air+=1f/rate;
                            float up=(Eye-eye)*rate;
                            if(rate==60 && i>10) { float a=Mathf.Abs(up-climb); jolt=Mathf.Max(jolt,a); joltSum+=a; joltN++; }
                            (eye,climb)=(Eye,up);
                        }
                        ran[k]=Flat(body.position-from).magnitude;
                        for(int i=0;i<rate;i++) Step(Vector3.zero,false,false,1f/rate);
                        end[k++]=body.position;
                        for(int i=0;i<rate*2;i++) Step(Vector3.zero,false,false,1f/rate);
                        creep=Mathf.Max(creep,(body.position-end[k-1]).magnitude);
                    }
                    runs++;
                    if(ran[1]<5) stuck++;
                    float gap=Mathf.Max(Flat(end[0]-end[2]).magnitude,Flat(end[1]-end[2]).magnitude);
                    if(gap>apart) { apart=gap; worst=$"from {p.x:F0} {p.z:F0} heading {d*45}, {ran[0]:F2} {ran[1]:F2} {ran[2]:F2} m"; }
                }
                Say($"land {style}: {runs} runs, {stuck} held up, ends at most {apart:F2} m apart at 30, 60 and 120 ({worst}), {air/time:P1} in the air, eye changes speed by {joltSum/joltN:F3} m/s a frame, {jolt:F2} at worst, creeps {creep*1000:F1} mm in 2 s");
                if(style==WalkStyle.New) Check(creep<.004f,$"nobody creeps on the land after a stop, {creep*1000:F1} mm");
            }
            feet.Style=WalkStyle.New;
        }

        // ---- Aboard

        static readonly Vector2[] Loop={new(0,7.57f),new(1.51f,7.66f),new(1.51f,8.24f),new(2.45f,8.32f),new(2.45f,9.7f),new(1.55f,10.85f),new(1.28f,11.33f),
            new(0,11.33f),new(0,12.30f),new(0,11.33f),new(-1.28f,11.33f),new(-1.55f,10.85f),new(-2.45f,9.7f),new(-2.45f,8.32f),new(-1.51f,8.24f),
            new(-1.51f,7.66f),new(0,7.57f),new(0,KestrelWalk.Entrance),new(1.35f,KestrelWalk.Entrance)};

        static float Clear()
        {
            float near=2;
            for(int i=0;i<24;i++)
            foreach(float h in new[]{.45f,1f,1.5f})
                if(Physics.Raycast(body.position+body.up*h,Quaternion.AngleAxis(i*15,body.up)*Vector3.forward,out var hit,2,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    near=Mathf.Min(near,hit.distance);
            return near;
        }

        // Lets the key go exactly at the mark, as somebody does who knows the ship.
        static bool To(Vector2 p,bool fast,ref float near,out float over)
        {
            Vector2 Off() => p-new Vector2(body.position.x,body.position.z);
            var way=Off().normalized;
            float yaw=0,pitch=0;
            bool there=false;
            over=0;
            for(int i=0;i<900;i++)
            {
                if(!there)
                {
                    var d=Off();
                    yaw=Mathf.Atan2(d.x,d.y)*Mathf.Rad2Deg;
                    there=d.magnitude<.05f || Vector2.Dot(d,way)<0;
                }
                // Braking may carry the pilot from tilted ground onto the level deck.
                feet.Face(ref yaw,ref pitch);
                var was=body.position;
                Step(there?Vector3.zero:Vector3.forward,fast);
                near=Mathf.Min(near,Clear());
                if(there && Flat(body.position-was).magnitude<1e-5f) { over=Mathf.Max(0,-Vector2.Dot(Off(),way)); return true; }
            }
            return false;
        }

        static void Open()
        {
            typeof(Expedition).GetField("open",Hidden).SetValue(game,true);
            typeof(Expedition).GetField("slide",Hidden).SetValue(game,1f);
            typeof(BoardingSteps).GetProperty("Deployment").SetValue(game.steps,1f);
            typeof(Expedition).GetMethod("MoveHatch",Hidden).Invoke(game,null);
            game.CargoRamp?.Pose(1,0);
            Physics.SyncTransforms();
        }

        static void Tour()
        {
            Open();
            foreach(var style in new[]{WalkStyle.Old,WalkStyle.New,WalkStyle.Heavy})
            foreach(var (name,fast) in new[]{("deck",false),("deckrun",true)})
            {
                feet.Style=style;
                Put(new(0,.05f,6.4f),180);
                var was=body.position;
                for(int i=0;i<120;i++)
                {
                    Step(i<60?Vector3.forward:Vector3.zero,fast);
                    Trace(style,name,(i+1)*Tick,Flat(body.position-was).magnitude/Tick,Eye);
                    was=body.position;
                }
            }
            var tip=game.steps.RampTip;
            // The frozen scene can end at the last tread. Give the turn a level landing.
            try
            {
                Box(tip+new Vector3(-.1f,-1,-2),tip+new Vector3(5,0,2));
                Physics.SyncTransforms();
                RoundTrip(tip);
            }
            finally { Clean(); }
        }

        static void RoundTrip(Vector3 tip)
        {
            foreach(var style in new[]{WalkStyle.Old,WalkStyle.New,WalkStyle.Heavy})
            foreach(bool fast in new[]{false,true})
            {
                feet.Style=style;
                Put(new(0,.05f,6.4f),0);
                float near=2,worst=0,sum=0;
                int n=0;
                string stuck="";
                var route=new List<Vector2>(Loop) { new(tip.x+1,KestrelWalk.Entrance), new(tip.x+.5f,KestrelWalk.Entrance), new(3.3f,KestrelWalk.Entrance), new(1.35f,KestrelWalk.Entrance), new(0,KestrelWalk.Entrance) };
                foreach(var p in route)
                {
                    bool outside=p.x>2.6f;
                    if(!To(p,fast,ref near,out float over)) { stuck=$"stuck on the way to {p} at {body.position:F2}"; break; }
                    if(outside) continue;
                    n++; sum+=over; worst=Mathf.Max(worst,over);
                }
                Say($"tour {style} {(fast?"sprint":"walk")}: closest wall {near:F3} m from the middle of the suit, past the mark {sum/Mathf.Max(1,n)*100:F1} cm on average, {worst*100:F1} at worst, {n} marks {stuck}");
                Check(stuck=="" && near>motor.radius-.01f,$"{style} {(fast?"sprint":"walk")} round the bow, down the stairs and back up, closest wall {near:F3} m {stuck}");
                if(style==WalkStyle.New && !fast) Check(worst<Hand,$"walking stops within a hand of every mark, {worst*100:F1} cm");
            }
        }

        // In front of a closed door, at a run and at a walk.
        static void Precise()
        {
            var door=new GameObject("Door",typeof(BoxCollider));
            try
            {
                foreach(var style in new[]{WalkStyle.New,WalkStyle.Heavy})
                foreach(bool fast in new[]{false,true})
                {
                    feet.Style=style;
                    float worst=0,least=1;
                    for(float gap=.35f;gap<=1.0f;gap+=.05f)
                    {
                        Put(new(0,.05f,2.4f),180);
                        float mark=body.position.z-2.2f;
                        door.transform.position=new(0,1.1f,mark-gap-.05f);
                        door.transform.localScale=new(1.1f,2.2f,.1f);
                        Physics.SyncTransforms();
                        for(int i=0;i<300 && body.position.z>mark;i++) Step(Vector3.forward,fast);
                        float let=body.position.z;
                        for(int i=0;i<60;i++) Step(Vector3.zero,fast);
                        worst=Mathf.Max(worst,(let-body.position.z)/Mathf.Max(.12f,.35f*(gap-.16f)));
                        least=Mathf.Min(least,let-body.position.z);
                    }
                    Check(worst<=1.2f && least>=0,$"{style} {(fast?"sprint":"walk")} lets go in front of a door and goes on {least*100:F1} cm at least, at most {worst:P0} of a third of the way to it");
                }
            }
            finally { Object.DestroyImmediate(door); feet.Style=WalkStyle.New; Physics.SyncTransforms(); }
        }

        // In orbit the end of the treads is where floating starts.
        static void Treads()
        {
            Open();
            var orbit=typeof(Expedition).GetProperty("InOrbit");
            orbit.SetValue(game,true);
            // No ground under a ship in orbit.
            var ground=Array.FindAll(Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude),c=>c.enabled && c is not CharacterController && !c.transform.IsChildOf(game.steps.transform) &&
                (c.name=="Ocean island" || c.bounds.size.x>60));
            foreach(var c in ground) c.enabled=false;
            Physics.SyncTransforms();
            try
            {
                float end=float.NegativeInfinity;
                int lost=0,runs=0;
                string under="";
                foreach(var style in new[]{WalkStyle.New,WalkStyle.Heavy})
                for(float release=2.4f;release<8.4f;release+=.1f)
                {
                    feet.Style=style;
                    Put(new(1.2f,.05f,KestrelWalk.Entrance),90);
                    int i=0;
                    for(;i<240 && body.position.x<release && feet.Grounded;i++) Step(Vector3.forward,true);
                    if(!feet.Grounded || body.position.x<release-.05f) break;
                    runs++;
                    if(Physics.Raycast(body.position+Vector3.up*.5f,Vector3.down,out var tread,3)) under=tread.collider.name;
                    for(i=0;i<120;i++) Step(Vector3.zero);
                    if(!feet.Grounded) lost++;
                    else end=Mathf.Max(end,body.position.x);
                }
                Check(runs>20 && lost==0,$"in orbit a released sprint never leaves the treads, {runs} runs, {lost} lost, farthest stop at {end:F2} m on {under}");
            }
            finally { foreach(var c in ground) c.enabled=true; Physics.SyncTransforms(); orbit.SetValue(game,false); feet.Style=WalkStyle.New; }
        }

        static void Allocations()
        {
            foreach(var style in new[]{WalkStyle.Old,WalkStyle.New})
            {
                feet.Style=style;
                Put(new(0,.05f,6.4f),180);
                for(int i=0;i<60;i++) Step(Vector3.forward);
                Put(new(0,.05f,6.4f),180);
                long start=GC.GetAllocatedBytesForCurrentThread();
                var clock=System.Diagnostics.Stopwatch.StartNew();
                int steps=feet.Contacts;
                for(int i=0;i<240;i++) Step(i%80<40?Vector3.forward:i%80<60?Vector3.back:Vector3.zero,i%160<80);
                double ms=clock.Elapsed.TotalMilliseconds/240;
                long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
                Say($"{style}: {bytes} bytes and {ms:F4} ms a frame over 240 frames with {feet.Contacts-steps} footfalls");
                if(style==WalkStyle.New) Check(bytes<240*64,$"walking allocates {bytes} bytes in 240 frames");
            }
        }
    }
}
#endif

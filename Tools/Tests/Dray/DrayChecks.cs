#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Control=Heliopause.ShipAir.Control;
using Object=UnityEngine.Object;
using Room=Heliopause.ShipAir.Room;

namespace Heliopause
{
    // A pilot's first evening with the hauler, run by flight-tests.sh in a
    // disposable project: in through the lock, up to the seat, down the ramp and
    // round the stair, then up and back to the ground. Numbers come first.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class DrayChecks
    {
        const string Running="Heliopause.DrayTests";
        const float Frame=1f/30;
        static Expedition game;
        static Keyboard keys;
        static Mouse mouse;
        static ShipType Ship => ShipType.Dray;

        public static void Start()
        {
            if(!Application.isBatchMode) throw new InvalidOperationException("Use HELIOPAUSE_SHIP=Dray with flight-tests.sh.");
            SessionState.SetBool(Running,true);
            Table();
            Air();
            Shell();
            Weight();
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            ShaderUtil.allowAsyncCompilation=false;
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void Register()
        {
            Application.logMessageReceived+=(message,stack,type)=>
            {
                if(!SessionState.GetBool(Running,false) || type is not (LogType.Error or LogType.Exception or LogType.Assert)) return;
                SessionState.SetBool(Running,false);
                Debug.Log($"FAIL {message}\n{stack}");
                EditorApplication.Exit(1);
            };
            EditorApplication.playModeStateChanged+=state=>
            {
                if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running,false)) return;
                game=Object.FindAnyObjectByType<Expedition>();
                game.StartCoroutine(Run());
            };
        }

        static void Require(bool condition,string check)
        {
            if(!condition) throw new InvalidOperationException(check+(!game ? "" :
                $" at {game.transform.position:F3}, look {game.eyes.transform.forward:F2}, prompt '{game.Prompt}', target '{game.Target}', " +
                $"message '{game.Message}', location {game.Local.Position:F2}, velocity {game.Local.Velocity:F2}, attitude {game.Rotation.eulerAngles:F2}, " +
                $"legs {game.damage.LegsIntact}, hover {game.Hovering}, sprung {game.Local.Sprung}, seated {game.Local.Seated}, grounded {game.Feet?.Grounded}, " +
                $"outside {game.Outside}, stairs {game.steps.HatchHint} {game.steps.Deployment:F2}, ramp {game.CargoRamp?.Progress:F2}, hatch {game.HatchAperture:F2}, " +
                $"air {game.AirRoom} {game.damage.Pressure:F1}, integrity {game.damage.Integrity:F0}"));
            Debug.Log("PASS "+check);
        }

        static void Refuses<T>(Action act,string check) where T:Exception
        {
            try { act(); }
            catch(T) { Debug.Log("PASS "+check); return; }
            Require(false,check);
        }

        static bool Near(float a,float b,float by=.0015f) => Mathf.Abs(a-b)<=by;
        static bool Near(Vector3 a,Vector3 b,float by=.0015f) => (a-b).magnitude<=by;

        // ---------------------------------------------------------------- numbers

        // The game keeps a few numbers of the table in code, because it needs
        // them before Unity can read a file. They must stay the same numbers.
        static void Table()
        {
            Refuses<FileNotFoundException>(()=>ShipPlan.Load("NoSuchPlan"),"a missing table stops the ship from loading");
            var plan=ShipPlan.Load(Ship.Plan);
            Refuses<InvalidDataException>(()=>plan.Door("Coal hatch"),"a door that the table does not know is an error");
            Require(ShipType.Find(3)==Ship && ShipType.Named("Dray")==Ship && Ship.Id==3,"ship number 3 is the Dray");
            Require(JourneyRecord.Schema>4,"every ship is written in a version that older builds refuse, so none reads the Dray as a Kestrel");
            Require(Ship.Garage==VehicleHold.Hauler && Near(plan.ramp.hinge,Ship.Garage.Hinge),"vehicles drive in over the hinge of the ramp");
            foreach(var spec in new[]{VehicleSpec.Drover,VehicleSpec.Trike})
            {
                var at=Ship.Garage.Start(spec);
                Require(at.position.x<0 && (spec==VehicleSpec.Trike ? at.position.z>0 : at.position.z<0),spec.Callsign+" starts to port with a clear lane to starboard");
                Require(Ship.Garage.Holds(spec,at.position,at.rotation) && Ship.Garage.Serves(spec,at.position,at.rotation),"within reach of its line");
            }
            Require(Near(Ship.Garage.Tip(1,plan.ramp.slope),plan.ramp.toe,.25f),"an observer knows where the ramp ends");
            Levels();
            for(int i=0;i<4;i++)
            {
                var leg=plan.legs[i];
                Require(Near(leg.sole,Ship.Legs[i].Sole) && Near(leg.socket,Ship.Legs[i].Socket) && Near(leg.sole,Ship.Gear.Feet[i]),leg.name+" leg stands where the table has it");
                Require(Near(leg.footRadius,Ship.Shoe.Half.x) && Near(leg.unloadedTravel,Ship.Gear.UnloadedTravel) && Near(-leg.bumpTravel,Ship.Gear.LoadedStop) &&
                    Near(leg.tilt,12.3f) && Near(leg.ankle.y-leg.sole.y,Ship.Gear.Ankle),leg.name+" leg has the stroke of the table");
            }
            float mid=(plan.legs[0].sole.z+plan.legs[2].sole.z)*.5f, half=(plan.legs[0].sole.z-plan.legs[2].sole.z)*.5f;
            Require(Near(plan.balance.centreEmpty.z-mid,Ship.Balance,.002f) && Near(plan.balance.centreEmpty.y,Ship.Heart),"the ship balances where the table has it");
            Require(Near(.25f*(1+Ship.Balance/half),plan.legs[0].loadEmpty,.002f) && Near(.25f*(1-Ship.Balance/half),plan.legs[2].loadEmpty,.002f),"fore legs carry 60 percent");
            Require(Near(plan.lift.Sum(o=>o.ratedKN),Ship.LiftKN,.1f),"lift engines are rated together");
            var bores=Ship.Outlets;
            foreach(var (outlet,index) in new[]{(plan.main[1],0),(plan.main[0],3),(plan.lift[0],4),(plan.lift[1],5),(plan.lift[2],6),(plan.lift[3],7)})
                Require(Near(outlet.point,bores[index].Point) && outlet.body==bores[index].Body && Near(outlet.radius,bores[index].Radius),outlet.name+" blows from its own nozzle");
            Require(bores[1].Radius==0 && bores[2].Radius==0,"there are only two main engines");
            foreach(DriveLayout.Circuit circuit in Enum.GetValues(typeof(DriveLayout.Circuit)))
            {
                var jet=plan.Find(plan.jets,j=>j.name==circuit.ToString() && j.point.x>0,circuit+" jet");
                var port=Ship.Ports[(int)circuit];
                Require(Near(jet.point,port.Point) && Near(jet.axis,port.Axis) && Near(jet.radius,port.Radius),circuit+" jets sit in their nozzles");
            }
            float Arm(ShipPlan.Outlet a,ShipPlan.Outlet b) => Mathf.Abs(a.arm.z/b.arm.z);
            var fore=plan.Find(plan.jets,j=>j.name=="LateralFore","fore side jet");
            var aft=plan.Find(plan.jets,j=>j.name=="LateralAft","aft side jet");
            Require(Near(Arm(plan.lift[0],plan.lift[2]),Ship.LiftArms) && Near(Arm(fore,aft),Ship.SideArms),"the mixer knows the arms of this ship");
            foreach(var door in Ship.Air.Doors.ToArray().Where(d=>d.B.HasValue))
            {
                var opening=plan.Door(door.Leaf);
                Require(Near(opening.center.x,door.Sill.x) && Near(opening.center.z,door.Sill.z),door.Leaf+" stands in its bulkhead");
            }
        }

        // Which rooms anybody can see from where, and no level that flutters.
        static void Levels()
        {
            const HullLevels.Part Out=HullLevels.Part.Out, Hold=HullLevels.Part.Hold, Lock=HullLevels.Part.Lock, Cabin=HullLevels.Part.Cabin;
            Require(HullLevels.Seen(false,false,false,false)==(Out|Cabin),"from outside the windows are always open");
            Require(HullLevels.Seen(false,true,false,false)==(Out|Cabin|Hold),"an open ramp shows the hold");
            Require(HullLevels.Seen(true,true,false,false)==HullLevels.Part.All,"and so are the crew door and the ramp when they stand open");
            float[] edges={30,110,400};
            Require(HullLevels.Choose(edges,29,0)==0 && HullLevels.Choose(edges,31,0)==1 && HullLevels.Choose(edges,28,1)==1 && HullLevels.Choose(edges,26,1)==0 && HullLevels.Choose(edges,500,0)==3,
                "a level gives way a tenth nearer than it came");
        }

        // Closed geometry on both sides of every opening, then a breach in each
        // room, as Shipyard/PressureChecks.cs does for the older ships.
        static void Air()
        {
            var layout=Ship.Air;
            var doors=layout.Doors.ToArray();
            Room? At(Vector3 p) => Ship.Walls.Outside(p) ? null : layout.At(p);
            int tested=0;
            void Probe(Control control,Vector3 centre,Vector3 normal,float floor)
            {
                tested++;
                var door=doors.Single(d=>d.Control==control);
                centre.y=floor;
                foreach(float side in new[]{ -1f,1f })
                {
                    var point=centre+normal*(.2f*side);
                    var other=At(centre-normal*(.2f*side));
                    var room=At(point);
                    Require(room!=other && (room==door.A && other==door.B || other==door.A && room==door.B),
                        $"{control} parts {room?.ToString()??"outside"} from {other?.ToString()??"outside"}");
                    if(room is not Room here) continue;
                    var air=new ShipAir();
                    air.Step(1,0,false,layout,holes:new[]{ new HullDamage.Opening(point,normal,"Check",20,HullDamage.Pane.None,false) });
                    Require(air.Leaking(here) && air.Pressure(here)<100,$"a hole beside {control} drains {here}");
                    if(door.B==null) continue;
                    var beyond=here==door.A?door.B.Value:door.A;
                    Require(!air.Leaking(beyond) && air.Pressure(beyond)>101,$"shut, {control} keeps the air in {beyond}");
                    float low=air.Pressure(here);
                    air.Step(1,0,false,layout,engineering:control==Control.Engineering?1:0,cargo:control==Control.Cargo?1:0,wet:control==Control.WetRoom?1:0);
                    Require(air.Pressure(here)>low && air.Pressure(beyond)<101,$"open, {control} lets air from {beyond} into {here}");
                }
            }
            var plan=ShipPlan.Load(Ship.Plan);
            Probe(Control.Hatch,plan.Door("Crew door").center,Vector3.right,.03f);
            Probe(Control.Ramp,plan.Door("Ramp").center+Vector3.back*.1f,Vector3.forward,.03f);
            Probe(Control.Cargo,plan.Door("Hold door").center,Vector3.forward,.03f);
            Probe(Control.Engineering,plan.Door("Cell door").center,Vector3.forward,.12f);
            Probe(Control.WetRoom,plan.Door("Toilet door").center,Vector3.right,1.42f);
            Require(tested==doors.Length,"all five openings have a probe");
            Require(Joinery.StoreSlot(plan)==34,"ship stores follow all 34 existing fittings, before the blind");
            Require(plan.Washroom is { Shower:false } && plan.touchPlates.Single(p=>p.name=="Water").fields.SequenceEqual(new[]{"basin"}),
                "the basin stands alone in the utility room");

            // The promise of the doors: a bare hold, and shirtsleeves in front.
            var bare=new ShipAir();
            for(int i=0;i<60;i++) bare.Step(1,0,true,layout,ramp:1);
            Require(bare.Pressure(Room.Cargo)<1 && bare.Pressure(Room.Engineering)>101 && bare.Pressure(Room.Cabin)>101 && bare.Pressure(Room.WetRoom)>101,
                "an open ramp behind a shut hold door leaves lock and cabin alone");
            for(int i=0;i<60;i++) bare.Step(1,0,true,layout,ramp:1,cargo:1);
            Require(bare.Pressure(Room.Engineering)<1 && bare.Pressure(Room.Cabin)>101,"with the hold door open the lock goes too, and the crew cell holds");
            var wet=new ShipAir();
            for(int i=0;i<60;i++) wet.Step(1,0,true,layout,hatch:1);
            Require(wet.Pressure(Room.Engineering)<1 && wet.Pressure(Room.Cargo)>101 && wet.Pressure(Room.Cabin)>101,"the crew door empties the lock and nothing else");
        }

        static void Shell()
        {
            var form=Ship.Form;
            Require(form.Stations.Length<=KestrelHull.StationCapacity && form.Stations.Length>100,$"{form.Stations.Length} bearings fit the solver");
            Require(Near(form.Stations.Min(p=>p.y),-form.Keel,.001f),"nothing but the legs hangs below the keel");
            Require(form.Hull.All(b=>b.max.y<7 && Mathf.Abs(b.center.x)+b.extents.x<6.6f),"the sweep stays inside the hull");
            var walls=Ship.Walls;
            // A blow counts against the room behind it, and only there.
            Require(!walls.Loads(new(4.7f,3.7f,-8),Vector3.left) && !walls.Loads(new(0,5.4f,0),Vector3.down) && !walls.Loads(new(2.5f,1.4f,0),Vector3.right),
                "engines, spine and blows from inside carry no air");
            Require(walls.Loads(new(2.52f,1.4f,-2),Vector3.left) && walls.Loads(new(-2.52f,1.4f,2),Vector3.right) && walls.Loads(new(1.7f,2.4f,13.4f),Vector3.left),
                "hold and cab walls keep the air in");
            Require(!walls.Seal(new(-2.55f,1.1f,6.5f),Vector3.right,30,true,out _) && !walls.Seal(new(-2.55f,1.1f,5.93f),Vector3.right,10,true,out _),
                "neither the middle of the plug nor a light touch tears its seal");
            Require(walls.Seal(new(-2.55f,1.1f,5.93f),Vector3.right,30,true,out var rim) && !walls.Stern(rim),"a hard blow on the jamb does");
            Require(walls.Seal(new(1.95f,1.4f,-8.7f),Vector3.forward,30,true,out rim) && walls.Stern(rim) &&
                !walls.Seal(new(1.95f,1.4f,-8.7f),Vector3.forward,30,false,out _),"the ramp has a seal only while it is shut");
            Require(walls.Openings(new(-2.55f,1,6.5f))<.01f && walls.Openings(new(0,2.6f,16.4f))<.05f && walls.Openings(new(2.55f,1.4f,-2))>1,"glass and doors hold their shape");
            Require(walls.Clearance(new(2.5f,1.4f,-2)) is >.08f and <.12f,"the hold wall can only give as far as its lining");
        }

        // Thirty four tonnes. Heavier than Kestrel in every number that a hand
        // on the stick can feel, and still able to fly.
        static void Weight()
        {
            double radius=OceanWorld.RadiusOf(0);
            var gravity=Vector3.down*(float)(BinarySystem.Mu(0)/(radius*radius));
            ShipMass Load(float kilograms) => new(Ship,WaterState.Full,0,kilograms-Ship.ParkedKg);
            Vector3 Rise(ShipMass mass) => ProximityFlight.Thrust(Quaternion.identity,Vector3.up,1000,false,Vector3.zero,gravity,20,1,1f/60,
                Vector3.zero,1,mass.AccelerationScale,mass.DragScale,false,mass.Lift)+gravity;
            Vector3 Hover(ShipMass mass) => ProximityFlight.Thrust(Quaternion.identity,Vector3.zero,1000,true,Vector3.zero,gravity,20,1,1f/60,
                Vector3.zero,1,mass.AccelerationScale,mass.DragScale,false,mass.Lift)+gravity;
            Require(Rise(Load(90000)).y<0 && Hover(Load(90000)).y<0,"ninety tonnes do not fly on Vesper");
            Require(Mathf.Abs(Hover(Load(78000)).y)<.01f && Rise(Load(78000)).y is >0 and <.6f,"seventy eight tonnes hover and barely climb on Vesper");
            var kestrel=new ShipMass(ShipType.Kestrel,WaterState.Full,0,0);
            var empty=Load(Ship.ParkedKg);
            var full=Load(38000);
            Require(float.IsPositiveInfinity(kestrel.Lift) && kestrel.AccelerationScale==1 && kestrel.TurnScale==1,"Kestrel's engines have no new limit");
            Require(Rise(empty).y>Rise(full).y && Rise(full).y>Rise(Load(58000)).y && Rise(Load(58000)).y>1.5f,"freight costs climb, and a full ship still climbs");
            Require(empty.TurnScale<.7f && full.TurnScale<empty.TurnScale && empty.TurnScale>.4f && Ship.Agility is >.5f and <.75f,
                $"the ship turns slower than Kestrel ({empty.TurnScale:F2} of its torque per tonne, {Ship.Agility:F2} of its rate) and not at a crawl");
            Require(full.Trim<empty.Trim && empty.Trim>1.9f,"a full hold shifts the balance aft");
        }

        // ---------------------------------------------------------------- walking

        static void Input(Vector2 look=default,params Key[] down)
        {
            InputSystem.QueueStateEvent(keys,new KeyboardState(down));
            InputSystem.QueueStateEvent(mouse,new MouseState{delta=look/game.Settings.look});
            InputSystem.Update();
        }

        static IEnumerator Tap(Key key)
        {
            Input(default,key);
            yield return null;
            Input();
            yield return null;
        }

        static Vector2 Turn(Vector3 direction)
        {
            var level=Quaternion.Inverse(game.Feet.Facing(0));
            var current=Quaternion.LookRotation(level*game.eyes.transform.forward).eulerAngles;
            var desired=Quaternion.LookRotation(level*direction).eulerAngles;
            return new(Mathf.DeltaAngle(current.y,desired.y),Mathf.DeltaAngle(desired.x,current.x));
        }

        static IEnumerator Aim(Vector3 point)
        {
            for(int i=0;i<4;i++)
            {
                Input(Turn(point-game.eyes.transform.position));
                yield return null;
            }
            Input();
            yield return null;
        }

        // Through the actual collision geometry. No position is ever written.
        static IEnumerator Walk(float x,float z,float near=.1f)
        {
            Vector3 Course()=>new(x-game.transform.position.x,0,z-game.transform.position.z);
            int budget=(int)(Course().magnitude/(1.2f*Frame))+90;
            while(Course().magnitude>near && --budget>0)
            {
                Input(Turn(Course()+Vector3.down*Course().magnitude*.15f),Key.W);
                yield return null;
            }
            Input();
            yield return null;
            Require(Course().magnitude<near+.12f && !game.Lost,$"walk to ({x:F2}, {z:F2})");
        }

        static IEnumerator Wait(float seconds)
        {
            for(float t=0;t<seconds;t+=Frame) { Input(); yield return null; }
        }

        static IEnumerator Until(Func<bool> done,float seconds,string check)
        {
            for(float t=0;t<seconds && !done();t+=Frame) { Input(); yield return null; }
            Require(done(),check);
        }

        static Vector3 Panel(string door,int side) => game.Model.Rig.Plan.Door(door).panels[side].position;

        // A switch answers when the hand lies on it, a sixth of a second after the key.
        const float Touch=.5f;

        static IEnumerator Use(Vector3 point,string prompt)
        {
            yield return Aim(point);
            Require(game.Prompt.Contains(prompt) || game.Target?.Contains(prompt)==true,$"the hand finds '{prompt}'");
            yield return Tap(Key.E);
        }

        static float Pressure(Room room) => game.Atmosphere.Pressure(room);

        static IEnumerator Run()
        {
            yield return null;
            InputSystem.settings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            Application.runInBackground=true;
            InputSystem.settings.updateMode=InputSettings.UpdateMode.ProcessEventsManually;
            keys=InputSystem.AddDevice<Keyboard>();
            keys.MakeCurrent();
            mouse=InputSystem.AddDevice<Mouse>();
            mouse.MakeCurrent();
            Input();
            Time.captureDeltaTime=Frame;
            yield return Wait(3);
            if(Fleet.Active==ShipType.Kestrel)
            {
                // How the pilot of another class meets one.
                yield return Friend(Ship);
                Debug.Log("PASS completed");
                SessionState.SetBool(Running,false);
                EditorApplication.Exit(0);
                yield break;
            }
            Require(Fleet.Active==Ship && game.Model.Type==Ship && game.Hull==Ship,"the pilot flies the Dray");
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_DRAY_DESCENT")=="1")
            {
                yield return FastDescent();
                Debug.Log("PASS completed");
                SessionState.SetBool(Running,false);
                EditorApplication.Exit(0);
                yield break;
            }
            // One part alone, each in a run of its own beside the others. All of them without a name.
            string part=Environment.GetEnvironmentVariable("HELIOPAUSE_DRAY_PART") ?? "";
            Require(part is "" or "ramp" or "aboard" or "trike" or "drover" or "flight" or "blows" or "wreck" or "saves" or "space",$"part '{part}' is known");
            bool Runs(string name) => part=="" || part==name;
            yield return Standing();
            if(OceanWorld.Highland(OceanWorld.World)) CheckVesperBorders();
            if(Runs("aboard"))
            {
                yield return Shifting();
                Rain();
                yield return Inside();
                yield return Hands();
            }
            if(Runs("aboard") || part=="ramp")
            {
                yield return Ramp();
                yield return Vehicles();
            }
            if(Runs("aboard")) yield return Stair();
            if(Runs("trike")) yield return Rolls(game.Trike,game.Drover);
            if(Runs("drover")) yield return Rolls(game.Drover,game.Trike);
            if(Runs("flight"))
            {
                yield return Flight();
                yield return Friend(ShipType.Kestrel);
                yield return Friend(Ship);
            }
            if(Runs("blows"))
            {
                yield return Blows();
                yield return Sea();
            }
            if(Runs("wreck"))
            {
                yield return Fall();
                yield return Wreck();
            }
            if(Runs("saves")) Saved();
            if(Runs("space")) yield return Space();
            Debug.Log("PASS completed");
            SessionState.SetBool(Running,false);
            EditorApplication.Exit(0);
        }

        static void CheckVesperBorders()
        {
            var timer=System.Diagnostics.Stopwatch.StartNew();
            var scan=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Heliopause/Editor/Border.compute");
            int kernel=scan.FindKernel("Scan");
            const int sites=81, perSite=8*1024+512;
            using var steps=new ComputeBuffer(sites*perSite,sizeof(float));
            scan.SetTexture(kernel,"_UplandHeight",Shader.GetGlobalTexture("_UplandHeight"));
            scan.SetVectorArray("_UplandPhase",Shader.GetGlobalVectorArray("_UplandPhase"));
            var rects=Shader.GetGlobalVectorArray("_UplandRect");
            if(rects==null || rects[0].z<=rects[0].x)
                throw new System.InvalidOperationException("Vesper height maps are not ready for the border scan");
            scan.SetVectorArray("_UplandRect",rects);
            scan.SetBuffer(kernel,"_Steps",steps);
            scan.Dispatch(kernel,16,9,sites);
            var gaps=new float[steps.count];
            steps.GetData(gaps);
            int contact=0,rings=0;
            float worst=0;
            for(int i=0;i<gaps.Length;i++)
            {
                if(float.IsFinite(gaps[i]) && gaps[i]<=1) continue;
                if(i%perSite<8192) rings++;
                else contact++;
                worst=Mathf.Max(worst,gaps[i]);
            }
            string result=$"Vesper borders over 1 m in {gaps.Length} samples: contact {contact}, rings {rings}, worst fault {worst:F2} m, {timer.ElapsedMilliseconds} ms";
            if(contact+rings>0) throw new System.InvalidOperationException(result);
            Debug.Log("PASS "+result);
        }

        static IEnumerator Standing()
        {
            foreach(var shape in game.weather.GetComponentsInChildren<MeshCollider>())
                Require(shape.gameObject.layer==2 || !shape.transform.IsChildOf(game.Model.transform),"the hull has no mesh that the ground solver takes for terrain");
            yield return Until(()=>game.Local.Seated,8,"the ship comes to rest on its legs");
            Require(game.damage.LegsIntact==4 && game.damage.Integrity==100 && !game.Hovering,"four legs carry it");
            Require(Vector3.Angle(game.Rotation*Vector3.up,Vector3.up)<4,"it stands level enough to work in");
            var gear=game.damage.skin.GetComponent<LandingGear>();
            for(int i=0;i<4;i++)
            {
                var sole=gear.Parts(i)[0].GetComponent<Renderer>().bounds.min;
                var at=game.Rotation*new Vector3(Ship.Legs[i].Sole.x,sole.y,Ship.Legs[i].Sole.z);
                Require(OceanWorld.TryGround(game.Latitude*OceanWorld.Radius+at.x,game.SurfaceAngle*OceanWorld.Radius+at.z,out float ground),"ground under leg "+i);
                float gap=game.Local.Position.y+at.y-ground;
                Require(Mathf.Abs(gap)<.12f,$"foot {i} rests on the ground, {gap*100:F1} cm off");
            }
            Require(!game.Outside && game.AirRoom==Room.Engineering && game.Feet.Grounded,"the pilot appears in the works lock");
        }

        // Drops stop on the hull that one sees, and no line from the sky leads
        // into a room whose doors are shut.
        static void Rain()
        {
            var contact=game.weather.Contact;
            Require(contact,"rain knows the hull");
            foreach(var (room,below) in new[]{ (new Vector3(1.2f,1.5f,-5),3.3f),(new Vector3(-1.2f,1.5f,3),3.3f),(new Vector3(.8f,1.5f,6),3.3f),
                (new Vector3(.1f,3,8.8f),4.1f),(new Vector3(.2f,2.4f,11),4.1f),(new Vector3(-.9f,2.4f,10.4f),4.1f),(new Vector3(0,2.3f,14.2f),4.4f),(new Vector3(0,2.2f,16.1f),3.7f) })
                foreach(var slant in new[]{ Vector3.zero,new Vector3(9,0,4),new Vector3(-9,0,-6),new Vector3(5,0,-11) })
                {
                    Require(contact.Trace(room+Vector3.up*20+slant,room,out var hit) && (hit.point-room).magnitude>.12f &&
                        Ship.Walls is HullWalls && (Ship.Walls.Outside(hit.point) || (hit.point-room).y>.2f),$"no drop reaches {room} on the way down from {slant}, it stops at {hit.point:F2}");
                    if(slant==Vector3.zero) Require(hit.point.y>below-1.1f,$"straight down it meets the roof at {hit.point.y:F2} m");
                }
            // The gear arm roofs the middle of a foot. Its fore rim is open to the sky.
            Require(contact.Trace(new(-5.4f,20,8.2f),new(-5.4f,-1.2f,8.2f),out var arm) && arm.point.y>0,"the arm keeps the middle of a foot dry");
            Require(contact.Trace(new(-5.4f,20,8.81f),new(-5.4f,-1.3f,8.81f),out var foot) && foot.point.y<-.9f,$"and its rim gets wet at {foot.point.y:F2} m");
        }

        // The upper aisle starts to starboard of the lower doorway. Follow the
        // line checked against the mesh in dray/check_inside.py, in both directions.
        // The Drover pushed over the deck a little each frame. The kilograms stay the
        // same, and she still leans to the side where it stands.
        static IEnumerator Shifting()
        {
            var rover=game.Drover;
            var (home,turn)=(rover.Root.position,rover.Root.rotation);
            float kilograms=game.Mass.Kilograms, port=0, starboard=0, back=0;
            // How far the starboard shoes are pushed in beyond those to port, in millimetres.
            float Lean() => -1000*(game.Rotation*(Ship.Gear.Feet[1]-Ship.Gear.Feet[0])).y;
            IEnumerator Push(float x)
            {
                float height=game.Local.Position.y, highest=height;
                var at=rover.Root.position;
                while(at.x!=x)
                {
                    at.x=Mathf.MoveTowards(at.x,x,.02f);
                    if(!rover.RestorePark(new(at.x,home.y,home.z),turn)) Require(false,$"room for the Drover at {at.x:F2}");
                    Input();
                    yield return null;
                    highest=Mathf.Max(highest,game.Local.Position.y);
                    if(game.Hovering) Require(false,"she stays on the ground while the load moves");
                }
                yield return Until(()=>game.Local.Seated,8,"she comes to rest again");
                var (pose,rest)=(game.Rotation,game.Local.Position.y);
                for(float t=0;t<2;t+=Frame)
                {
                    Input();
                    yield return null;
                    if(!game.Local.Seated || game.Rotation!=pose || game.Local.Position.y!=rest) Require(false,"and stays still");
                }
                Require(highest-height<.02f && game.damage.LegsIntact==4,$"without a hop, {(highest-height)*1000:F1} mm up at most");
            }
            port=Lean();
            yield return Push(-home.x);
            starboard=Lean();
            yield return Push(home.x);
            back=Lean();
            Require(Mathf.Abs(game.Mass.Kilograms-kilograms)<3,"nothing was loaded or unloaded");
            // A third of a tonne under 37 moves the shoes by less than a millimetre.
            Require(starboard>port+.3f && back<starboard-.3f && Near(back,port,.3f),$"the shoes on the side of the load go in, {port:F1} mm, {starboard:F1} mm, {back:F1} mm for {rover.Kilograms:F0} kg");
        }

        static IEnumerator Landing(float x,float z)
        {
            var corner=game.Model.Rig.Solid("Cab","Toilet wall aft of the door");
            var motor=game.GetComponent<CharacterController>();
            float nearest=float.PositiveInfinity;
            var path=Walk(x,z);
            while(path.MoveNext())
            {
                yield return path.Current;
                var chest=game.transform.position+Vector3.up;
                nearest=Mathf.Min(nearest,Vector3.Distance(chest,corner.ClosestPoint(chest)));
            }
            Require(float.IsFinite(nearest) && nearest>=motor.radius,$"the top stair clears the suit, {nearest:F3} m to the wall for a {motor.radius:F3} m radius");
        }

        static IEnumerator Inside()
        {
            // Failure paths first: nothing opens from across the room.
            yield return Walk(-1.2f,6.1f);
            yield return Aim(new(.06f,1.3f,7.72f));
            Require(!game.Prompt.Contains("Open engineering door"),"the cell door stays out of reach across the lock");
            var plan=game.Model.Rig.Plan;
            var lamps=plan.Find(plan.touchPlates,p=>p.name=="Lock lamps","lock lights");
            yield return Use(lamps.center,"Lock lamps");
            yield return Until(()=>!Lit("Task lamp"),2,"the lock plate cuts the lamp at the bench");
            yield return Use(lamps.center,"Lock lamps");
            yield return Until(()=>Lit("Task lamp"),2,"the lamp at the bench lights again");
            yield return Walk(.0f,6.0f);
            yield return Aim(new(.06f,1.3f,7.72f));
            Require(game.Prompt.Contains("Open engineering door"),"the cell door is in reach from the lock");
            yield return Tap(Key.E);
            yield return Until(()=>game.Bay.Door.Aperture==1,3,"the cell door slides open");
            yield return Walk(.065f,7.6f);
            yield return Tap(Key.E);
            yield return Wait(Touch);
            Require(game.Bay.Door.Open,"it does not close on somebody in the doorway");
            yield return Landing(.17f,9.95f);
            Require(game.transform.position.y is >1.36f and <1.46f && game.AirRoom==Room.Cabin,"seven steps lead up to the crew");
            yield return Walk(.06f,8.95f);
            yield return Use(Panel("Cell door",1),"Close engineering door");
            yield return Until(()=>game.Bay.Door.Aperture==0,3,"the cell door shuts behind the pilot");
            yield return Walk(.15f,10.75f);
            var utility=Panel("Toilet door",0);
            yield return Use(utility,"Open utility room");
            yield return Until(()=>game.joinery.WetAperture==1,3,"the utility room opens");
            yield return Walk(-.66f,10.74f);
            Require(game.AirRoom==Room.WetRoom,"the utility room is isolated");
            yield return Walk(.15f,10.78f);
            yield return Use(utility,"Close utility room");
            yield return Until(()=>game.joinery.WetAperture==0,3,"and closes again");
            yield return Walk(.05f,12.95f);
            yield return Use(KestrelHelm.Seat+Vector3.up*.8f,"Take the helm");
            Require(game.Seat==Expedition.Station.Helm && Near(game.eyes.transform.position,new Vector3(0,2.64f,14.22f),.02f),"the pilot sits at the eye of the drawing");
            Capture("seat");
            yield return Tap(Key.F);
            yield return Wait(.6f);
            Require(game.Seat==Expedition.Station.Walking && !game.ChangingSeat && game.AirRoom==Room.Cabin,"and gets up again");
            yield return Walk(.17f,9.95f);
            yield return Landing(.065f,8.95f);
            yield return Use(Panel("Cell door",1),"Open engineering door");
            yield return Until(()=>game.Bay.Door.Aperture==1,3,"the cell door opens from the crew's side");
            yield return Walk(.06f,8.6f);
            yield return Walk(.06f,6.6f);
            Require(game.transform.position.y<.06f && game.AirRoom==Room.Engineering,"back down in the lock");
            yield return Use(Panel("Cell door",0),"Close engineering door");
        }

        static IEnumerator Ramp()
        {
            yield return Walk(0,5.6f);
            yield return Use(new(0,1.2f,4.6f),"Open cargo bulkhead");
            yield return Until(()=>game.Bay.CargoDoor.Aperture==1,3,"the hold door slides into its bulkhead");
            yield return Walk(0,3.4f);
            Require(game.AirRoom==Room.Cargo,"the hold is a room of its own");
            yield return Use(Panel("Hold door",0),"Close cargo bulkhead");
            yield return Until(()=>game.Bay.CargoDoor.Aperture==0,3,"the hold door shuts");
            Require(!game.RampRequested && !game.CargoRamp.Aim(new Ray(game.eyes.transform.position,Vector3.back)),"no switch reaches across the hold");
            // Standing on the sill, inside, is safe while it opens.
            yield return Walk(1.2f,-7.15f);
            Capture("hold");
            yield return Use(Panel("Ramp",2),"Lower stern ramp");
            yield return Until(()=>game.RampRequested,Touch,"the ramp starts down");
            yield return Until(()=>game.CargoRamp.Progress>.3f,6,"its leaves unfold");
            Require(!game.CargoRamp.Walkable && Pressure(Room.Cargo)<101.2f,"nobody can walk on a folding ramp, and the hold is open to the weather");
            yield return Until(()=>game.CargoRamp.Open,10,"the ramp is down");
            Require(Pressure(Room.Engineering)>101 && Pressure(Room.Cabin)>101 && !game.Atmosphere.Exposed(Room.Engineering),"lock and cabin keep their air");
            var tip=game.CargoRamp.Tip;
            var at=game.Rotation*tip;
            OceanWorld.TryGround(game.Latitude*OceanWorld.Radius+at.x,game.SurfaceAngle*OceanWorld.Radius+at.z,out float soil);
            float gap=game.Local.Position.y+at.y-soil;
            Require(gap is >-.12f and <.15f,$"its lip lies on the ground, {gap*100:F1} cm off");
            yield return Walk(0,-8.2f);
            yield return Walk(0,-11.4f);
            Require(game.Outside && game.Feet.Grounded && game.CargoRamp.IsRider(game.transform.position),"the pilot walks down the ramp");
            Capture("ramp");
            yield return Walk(0,tip.z-1.6f);
            Require(game.Feet.Grounded && game.Outside && !game.CargoRamp.IsRider(game.transform.position),"and steps off onto the ground");
            // Under the leaves nobody may raise it.
            yield return Walk(0,-13);
            yield return Aim(Panel("Ramp",0));
            Require(game.RampBlocked,"a pilot on the ramp keeps it down");
            yield return Walk(0,tip.z-1.4f);
            yield return Walk(3.4f,tip.z-.8f);
            yield return Walk(3.05f,-9.95f);
            yield return Use(Panel("Ramp",0),"Raise and seal");
            yield return Until(()=>game.CargoRamp.Safe,12,"the switch on the stern post raises it");
        }

        static bool Lit(string fitting)
        {
            foreach(var lamp in game.weather.GetComponentsInChildren<Light>(true))
                if(lamp.name==fitting+" lamp" && lamp.enabled) return true;
            return false;
        }

        // Switches, a drawer, a case on the open deck and the crane over it.
        static IEnumerator Hands()
        {
            var levels=game.Model.GetComponent<HullLevels>();
            var rig=game.Model.Rig;
            var plan=rig.Plan;
            var drawer=plan.Find(plan.touch,t=>t.name=="Bench 2","drawer");
            var slide=plan.Find(plan.bodies,b=>b.name==drawer.body,drawer.body);
            var set=game.Model.Parts.First(p=>p.Gathered && rig.Pieces(p).Any(q=>q.Parent==drawer.body));
            bool Parked(bool idle) => !set.Idle && rig.Pieces(set).Where(q=>q.Parent==drawer.body).All(q=>q.Idle==idle);
            yield return Walk(.45f,6.6f);
            yield return Use(drawer.grip,"Open drawer");
            var stroke=slide.max*slide.axis;
            yield return Until(()=>Near(rig.Body(drawer.body).localPosition,stroke),2,"the bench drawer runs to its stop");
            Require(Parked(false),"the open drawer is drawn separately from the bench");
            yield return Use(drawer.grip+stroke,"Close drawer");
            yield return Until(()=>Near(rig.Body(drawer.body).localPosition,Vector3.zero) && Parked(true),2,"the closed drawer is drawn with its neighbours again");
            Capture("lock-lit");

            yield return Walk(1.05f,5.5f);
            var lamp=plan.Find(plan.touch,p=>p.name=="Task lamp head","task lamp");
            var grip=rig.Body(lamp.body).TransformPoint(lamp.grip);
            yield return Aim(grip);
            var shade=rig.Solid(lamp.body,"Task lamp shade");
            Require(shade.Raycast(new Ray(game.eyes.transform.position,game.eyes.transform.forward),out _,1f),"a hand on the task lamp meets its physical shade");

            yield return Walk(0,5.6f);
            yield return Use(new(0,1.2f,4.6f),"Open cargo bulkhead");
            yield return Until(()=>game.Bay.CargoDoor.Aperture==1,3,"into the hold");
            yield return Walk(.1f,3.6f);
            yield return Use(Panel("Hold door",0),"Close cargo bulkhead");
            yield return Until(()=>game.Bay.CargoDoor.Aperture==0,3,"its door shuts");
            yield return Wait(.6f);
            Require(game.VesselLights.Capturing || levels.Shown==(HullLevels.Part.All&~HullLevels.Part.Out),$"every room is drawn and the hull outside is not, {levels.Shown}");
            var lamps=plan.Find(plan.touchPlates,p=>p.name=="Hold lamps","hold lights");
            bool deck=game.systems.IsOn("Deck");
            yield return Use(lamps.center,"Hold lamps");
            yield return Until(()=>!game.systems.IsOn("Hold") && !Lit("Hold port 3"),2,"the hold plate puts out its lamps");
            Require(game.systems.IsOn("Deck")==deck,"the lock keeps its own lighting");
            yield return Use(lamps.center,"Hold lamps");
            yield return Until(()=>game.systems.IsOn("Hold") && Lit("Hold port 3"),2,"the hold lights come back");
            var crane=game.Cargo.Crane;
            Require(crane!=null && !crane.Moving,"the crane waits at the front wall");
            var job=Shipment.EmptyBox();
            (job.Id,job.Stage,job.LoadedOnce)=(1.ToString("x32"),FreightStage.Secured,true);
            Require(game.Manifest.Restore(new[]{job},1200) && game.Manifest.Act(game,0,FreightAction.Release,game.FreightPeer),"a case in hand");
            float light=game.Mass.Kilograms;
            yield return Walk(.15f,2.9f);
            var floor=new Vector3(1.23f,0,2.42f);
            yield return Use(floor,"Set down");
            yield return Wait(.6f);
            var caseOnDeck=game.Manifest[0];
            Require(caseOnDeck.Stage==FreightStage.Secured && game.Mass.Kilograms>=light,"the ship carries the case");
            Require(Near(caseOnDeck.Rest,floor+Vector3.up*ShipCargo.Feet,.12f),"the case rests on the part of the deck the pilot chose");
            Require(!crane.Moving,"the crane waits for somebody to drive it");
            yield return Use(caseOnDeck.Rest,"Pick up");
            Require(game.Manifest.CarriedBy(game.FreightPeer)!=null,"and it is in hand again");
            game.Manifest.Restore(Array.Empty<Shipment>(),1200);
            yield return Until(()=>!crane.Moving,8,"the crane comes to rest");
            yield return Walk(.6f,3.9f);
            yield return Use(crane.Control,"Take the crane control");
            Require(game.Craning,"the box on the wall takes its controls");
            yield return Tap(Key.E);
            yield return Walk(.1f,3.7f);
            yield return Use(Panel("Hold door",0),"Open cargo bulkhead");
            yield return Until(()=>game.Bay.CargoDoor.Aperture==1,3,"and back to the lock");
            yield return Walk(0,5.6f);
            yield return Use(Panel("Hold door",1),"Close cargo bulkhead");
            yield return Until(()=>game.Bay.CargoDoor.Aperture==0,3,"with the hold shut");
        }

        // Along the tested line, backward out of the hold or forward into it.
        static IEnumerator Drive(Vehicle vehicle,bool astern,params Vector2[] line)
        {
            foreach(var point in line)
            {
                float budget=22;
                while(true)
                {
                    var to=new Vector3(point.x-vehicle.Root.position.x,0,point.y-vehicle.Root.position.z);
                    var ahead=Vector3.ProjectOnPlane(vehicle.Root.forward,Vector3.up).normalized;
                    if(Vector3.Dot(to,astern ? -ahead : ahead)<.12f) break;
                    if((budget-=Frame)<0) Require(false,$"the {vehicle.Spec.Callsign} reaches {point:F1}, it is at {vehicle.Root.position:F2}, '{vehicle.Guide}'");
                    float off=Vector3.SignedAngle(ahead,(astern ? -to : to).normalized,Vector3.up)*(astern ? -1 : 1);
                    var keys=new System.Collections.Generic.List<Key>{ astern ? Key.S : Key.W };
                    if(Mathf.Abs(off)>1.5f) keys.Add(off>0 ? Key.D : Key.A);
                    Input(default,keys.ToArray());
                    yield return null;
                }
            }
            Input(default,Key.Space);
            for(int i=0;i<30;i++) yield return null;
            Input();
        }

        // Thrown from the side with the ramp shut. Nothing goes through a wall, the
        // other vehicle or the pilot, and hands put it back on its wheels.
        static IEnumerator Rolls(Vehicle vehicle,Vehicle other)
        {
            void Stand(Vector3 at)
            {
                var motor=game.GetComponent<CharacterController>();
                motor.enabled=false;
                game.transform.position=at;
                motor.enabled=true;
                Physics.SyncTransforms();
            }
            void Beside() => Stand(new(vehicle.Root.position.x>0 ? -1.2f : 1.4f,.1f,vehicle.Root.position.z));
            var was=game.transform.position;
            string wrong="";
            // Beside its way, and then in it. To port the wall is near and may catch it, and so may the pilot.
            float z=game.Hull.Garage.Start(vehicle.Spec).position.z;
            foreach(var (push,pilot,topples,beside) in new[]{ (2f,new Vector3(1.6f,.1f,-1),(bool?)false,false),(5,new(1.6f,.1f,-1),true,false),(-5,new(1.6f,.1f,-1),null,false),(5,new(.75f,.1f,z),null,false),(5,new(1.6f,.1f,-1),null,true) })
            {
                vehicle.Return();
                other.Return();
                if(beside) Require(other.Place(new(1.25f,0,z),Quaternion.identity),"the other one stands right beside it");
                other.Lashed=true;
                Stand(pilot);
                yield return Wait(.3f);
                var home=(other.Root.position,other.Root.rotation);
                game.JoltVehicles(Vector3.right*push,2.4f);
                float over=0, wall=0, met=0, near=9, time=0, sunk=0;
                var box=vehicle.Root.GetComponent<BoxCollider>();
                var room=game.Hull.Garage.Room;
                while(time<20 && (time<.2f || vehicle.Loose && !vehicle.Resting))
                {
                    yield return null;
                    time+=Frame;
                    if(!vehicle.Loose) continue;
                    over=Mathf.Max(over,Vector3.Angle(vehicle.Root.up,Vector3.up));
                    foreach(var mast in vehicle.Spec.Shape.Masts)
                    {
                        var p=vehicle.Root.TransformPoint(mast);
                        wall=Mathf.Max(wall,(p-room.ClosestPoint(p)).magnitude);
                    }
                    var them=other.Root.GetComponent<BoxCollider>();
                    if(Physics.ComputePenetration(box,box.transform.position,box.transform.rotation,them,them.transform.position,them.transform.rotation,out _,out float deep)) { met=Mathf.Max(met,deep); if(deep>.03f) sunk+=Frame; }
                    for(float y=.35f;y<1.7f;y+=.2f)
                    {
                        var p=game.transform.position+Vector3.up*y;
                        near=Mathf.Min(near,(p-box.ClosestPoint(p)).magnitude);
                    }
                }
                string how=$"{vehicle.Spec.Callsign} thrown {push:F1} m/s sideways: tipped {over:F0} deg, still after {time:F1} s at {Vector3.Angle(vehicle.Root.up,Vector3.up):F0} deg, {vehicle.Root.position:F2}, through a wall {wall:F3} m, into the other{(beside ? " beside it" : "")} {met:F3} m and {sunk:F2} s deeper than 3 cm, nearest to the pilot {near:F2} m, loose {vehicle.Loose}";
                if(other.Root.position!=home.Item1 || other.Root.rotation!=home.Item2) { wrong+=" lashed"; Debug.Log("FAIL the lashed one moved, "+how); }
                if(!(wall<.1f && met<.1f && near>.2f && (!vehicle.Loose || vehicle.Resting) && (topples==null || over>45==topples))) { wrong+=$" {push:F1}"; Debug.Log("FAIL "+how); }
                else Debug.Log("PASS "+how);
                if(vehicle.Loose)
                {
                    if(beside)
                    {
                        other.Lashed=false;
                        other.Return();
                        yield return Wait(3);
                        Require(!vehicle.Loose || vehicle.Resting && Vector3.Angle(vehicle.Root.up,Vector3.up)>45,"it falls on when what held it is gone");
                        break;
                    }
                    Require(over>45,"only one that went over asks for hands");
                    Capture($"rolled-{vehicle.Spec.Callsign}-{push:F0}");
                    Beside();
                    yield return Wait(.3f);
                    yield return Aim(box.bounds.center);
                    Require(game.Prompt.Contains("Heave"),$"hands can right it, '{game.Prompt}'");
                    yield return Tap(Key.F);
                    yield return Until(()=>!vehicle.Loose,8,"one heave puts it back on its wheels");
                }
                yield return Wait(.5f);
                Require(vehicle.Docked && !vehicle.Crowded,$"it stands clear on the deck, {vehicle.Root.position:F2}");
                if(push==-5)
                {
                    // The shove can leave the far wall's aisle beyond hand reach.
                    var at=vehicle.Root.position;
                    Stand(new(at.x+(at.x>0 ? -1.6f : 1.6f),.1f,at.z));
                    yield return Wait(.3f);
                    yield return Aim(vehicle.Root.position+Vector3.up*.6f);
                    Require(game.Prompt.Contains(vehicle.Spec.Verb),$"the hand finds the {vehicle.Spec.Callsign}, '{game.Prompt}'");
                    yield return Tap(Key.F);
                    Require(vehicle.Riding,$"and takes a driver, '{game.Prompt}'");
                    yield return Tap(Key.I);
                    var from=vehicle.Root.position;
                    float far=0;
                    foreach(var key in new[]{ Key.S,Key.W })
                        for(int i=0;i<20;i++) { Input(default,key); yield return null; far=Mathf.Max(far,(vehicle.Root.position-from).magnitude); }
                    Require(vehicle.Powered && far>.1f,$"and drives {far:F2} m, '{vehicle.Guide}'");
                    for(int i=0;i<30;i++) { Input(default,Key.Space); yield return null; }
                    Input();
                    yield return Tap(Key.F);
                    Require(!vehicle.Riding,"and lets them off");
                }
            }
            Require(wrong=="","a loose vehicle rolls over clear of walls, the other one and the pilot, and a lashed one holds"+wrong);
            vehicle.Return();
            other.Return();
            Stand(was);
            yield return Wait(.3f);
        }

        // The Drover out and in over the ramp, the trike standing where it is.
        static IEnumerator Vehicles()
        {
            var (trike,rover)=(game.Trike,game.Drover);
            Require(trike?.Docked==true && rover?.Docked==true && !trike.Crowded && !rover.Crowded,"trike and Drover have room on the deck");
            Require(game.Cells.Ledger.All.Count>=4,"with their fuel cells");
            Require(game.CargoRamp.Safe && game.Manifest.Count==0,"the ramp is shut and no cases are aboard");
            var start=trike.Root.position;
            rover.Lashed=true;
            var home=(rover.Root.position,rover.Root.rotation);
            game.Manifest.Shock(7,Time.time);
            yield return Wait(.5f);
            Require(trike.Root.position==start && rover.Root.position==home.position,"a normal landing leaves both vehicles parked");
            game.Manifest.Shock(20,Time.time);
            yield return Wait(2.5f);
            Require(Vector3.Distance(start,trike.Root.position)>.1f && trike.Docked && !trike.Crowded &&
                rover.Root.position==home.position,"a hard landing shifts only the unlashed trike and leaves it clear to drive");
            trike.Return();
            rover.Lashed=false;
            yield return Walk(3.05f,-9.95f);
            yield return Use(Panel("Ramp",0),"Lower stern ramp");
            yield return Until(()=>game.CargoRamp.Open,12,"the ramp comes down for the vehicles");
            yield return Walk(3.4f,game.CargoRamp.Tip.z-1.4f);
            yield return Walk(0,game.CargoRamp.Tip.z-1.4f);
            yield return Walk(.5f,-7.4f);
            yield return Walk(.3f,-4.2f);
            yield return Aim(rover.Root.position+Vector3.up*.6f);
            Require(game.Prompt.Contains("Drive"),$"the hand finds the Drover, '{game.Prompt}'");
            string line=rover.ToggleService();
            Require(rover.Servicing,$"its line reaches it, '{line}'");
            Capture("service");
            yield return Wait(1);
            rover.ToggleService();
            yield return Tap(Key.F);
            Require(rover.Riding,"the pilot takes the seat");
            yield return Tap(Key.I);
            yield return Wait(.3f);
            Require(rover.Powered,"and switches it on");
            float end=game.CargoRamp.Tip.z;
            yield return Drive(rover,true,new(-1.0f,-5.4f),new(-.55f,-7.4f),new(-.55f,-9.5f),new(-.45f,end-4.5f));
            Require(!rover.Inside && !rover.OnShip,"the Drover backs down the ramp onto the ground");
            Capture("drover-out");
            yield return Drive(rover,false,new(-.55f,-10.5f),new(-.55f,-8.2f),new(-1.0f,-5.6f),new(-1.2f,-3.95f));
            Require(rover.Inside,$"and climbs back into the hold, {rover.Root.position:F2}");
            yield return Tap(Key.F);
            Require(!rover.Riding && !game.Outside,"the pilot gets off beside it");
            yield return Wait(.5f);
            Require(rover.ToBerth() && Near(rover.Root.position,home.Item1,.01f),"the winch can set it straight");
            yield return Walk(.35f,-6.2f);
            yield return Walk(0,-8.2f);
            yield return Walk(0,end-1.4f);
            yield return Walk(3.4f,end-.8f);
            yield return Walk(3.05f,-9.95f);
            yield return Use(Panel("Ramp",0),"Raise and seal");
            yield return Until(()=>game.CargoRamp.Safe,12,"the ramp shuts behind both of them");
        }

        static IEnumerator Stair()
        {
            // Round the stern, past the aft leg and along the port side.
            yield return Walk(3.4f,-17.6f,.3f);
            yield return Walk(-7.4f,-17.6f,.3f);
            yield return Walk(-7.4f,6.5f,.3f);
            yield return Walk(-5.0f,6.5f);
            Require(game.steps.Ready && !game.steps.Fallback,"the stair stands on the ground");
            float foot=game.steps.RampTip.y;
            Capture("stair");
            // The switch hangs on the wall ahead of the stair, within reach of the ground.
            yield return Walk(-4.3f,7.75f);
            yield return Use(Panel("Crew door",0),"Open side door");
            yield return Until(()=>game.HatchAperture==1,4,"the plug comes out and runs aft");
            Require(!game.seal.enabled && Near(game.hatch.localPosition,new Vector3(-.135f,0,-1.24f),.01f),"the crew door stands beside its opening");
            game.SetHabit(ShipAir.Control.Hatch,true);
            yield return Walk(-4.6f,6.5f);
            yield return Walk(-1.4f,6.5f);
            Require(!game.Outside && game.AirRoom==Room.Engineering && game.transform.position.y is >-.02f and <.06f,$"the pilot climbs the stair from {foot:F2} m into the lock");
            yield return Until(()=>game.HatchAperture==0,6,"the door shuts behind them");
            yield return Until(()=>Pressure(Room.Engineering)>100 && !game.OnSuit,40,"the lock fills again");
            // Out again, and in by the lever inside.
            yield return Use(Panel("Crew door",1),"Open side door");
            yield return Until(()=>game.HatchAperture==1,4,"it opens from the inside");
            yield return Walk(-4.7f,6.5f);
            Require(game.Outside && game.Feet.Grounded && game.transform.position.y<-.9f,"and lets the pilot down to the ground");
            yield return Until(()=>game.HatchAperture==0,6,"it shuts behind whoever leaves");
            // Step back within hand reach of the leaf after walking clear of the ladder.
            yield return Walk(-3.85f,6.5f);
            yield return Use(new(-2.5f,1.1f,6.5f),"Open side door");
            yield return Until(()=>game.HatchAperture==1,4,"the plug itself is a handle too");
            yield return Walk(-1.3f,6.5f);
            Require(!game.Outside,"back aboard");
            yield return Until(()=>game.HatchAperture==0,6,"all doors shut");
        }

        static IEnumerator Helm()
        {
            yield return Walk(0,6.0f);
            if(!game.Bay.Door.Open)
            {
                yield return Use(new(.06f,1.3f,7.72f),"Open engineering door");
                yield return Until(()=>game.Bay.Door.Aperture==1,3,"the way to the helm is open");
            }
            yield return Walk(.06f,7.7f);
            yield return Walk(.05f,12.95f);
            yield return Use(KestrelHelm.Seat+Vector3.up*.8f,"Take the helm");
        }

        static IEnumerator Fly(float seconds,params Key[] hands)
        {
            for(float t=0;t<seconds;t+=Frame) { Input(default,hands); yield return null; }
            Input();
        }

        static IEnumerator FastDescent()
        {
            var home=LandingSite.Current;
            var legs=game.damage.skin.GetComponent<LandingGear>();
            Set("Seat",Expedition.Station.Helm);
            game.StopTurn(Quaternion.identity);
            game.Local.ManualEntry(home.Latitude,home.Longitude,home.Deck+550,Vector3.zero);
            game.HelmAction("Gear");
            yield return Until(()=>!game.GearDown && legs.Extension==0,4,"the pilot folds the legs");
            game.Local.ManualEntry(home.Latitude,home.Longitude,home.Deck+500,Vector3.zero);
            game.HelmAction("Gear");
            yield return Until(()=>game.GearDown && legs.Extension==1,4,"legs lowered at 500 m");
            game.Local.ManualEntry(home.Latitude,home.Longitude,game.Local.Position.y,Vector3.down*100);
            for(float t=0;t<10 && game.damage.LegsIntact==4;t+=Frame)
            {
                Input();
                yield return null;
                if(!game.GearDown || legs.Extension!=1) Require(false,"legs stay out throughout the fast descent");
            }
            Require(game.damage.LegsIntact<4 && game.Local.Position.y<home.Deck+5,"the extended legs take the impact");
        }

        static IEnumerator Flight()
        {
            yield return Helm();
            Require(!game.EngineOn && game.steps.Stowed,"cold engines, the ladder away behind a shut door");
            yield return Tap(Key.Space);
            Require(!game.Hovering,"it does not lift on a dead drive");
            yield return Tap(Key.I);
            yield return Until(()=>game.EngineSpool==1,30,"the engines run up");
            float ground=game.Local.Position.y;
            yield return Fly(4,Key.Space);
            Require(game.Hovering && game.Local.Position.y>ground+3,$"it lifts, {game.Local.Position.y-ground:F1} m in four seconds");
            yield return Fly(5,Key.Space);
            yield return Tap(Key.L);
            yield return Until(()=>game.damage.skin.GetComponent<LandingGear>().Extension==0,4,"the legs rise");
            float low=float.PositiveInfinity;
            for(int i=0;i<4;i++) low=Mathf.Min(low,game.damage.skin.GetComponent<LandingGear>().Parts(i)[0].GetComponent<Renderer>().bounds.min.y);
            Require(low>-.80f,$"nothing hangs lower than {low:F2} m in flight");
            Capture("aloft");
            yield return Tap(Key.H);
            yield return Wait(4);
            Require(game.Local.Velocity.magnitude<.4f && game.Holding,"it holds a hover");
            // Every door opens in the air. The leaves run out as far as over level ground.
            Require(game.ToggleCargoRamp(),"the ramp opens in a hover");
            yield return Until(()=>game.CargoRamp.Open,30,"it runs out in the air");
            Require(game.Hovering && Mathf.Abs(game.CargoRamp.SlopeDegrees-game.Model.Rig.Plan.ramp.slope)<1.2f && game.CargoRamp.Tip.z<-12,$"level with nothing below, {game.CargoRamp.SlopeDegrees:F1} degrees");
            Require(game.ToggleCargoRamp(),"and shuts again");
            yield return Until(()=>game.CargoRamp.Safe,30,"sealed in the air");
            // How the stick feels: the spin builds and stops without a wobble.
            float yaw=game.Attitude.x, first=0, rate=0;
            for(float t=0;t<4;t+=Frame)
            {
                float before=game.Attitude.x;
                Input(default,Key.RightArrow);
                yield return null;
                rate=Mathf.DeltaAngle(before,game.Attitude.x)/Frame;
                if(t<.35f) first=rate;
            }
            Require(rate is >11 and <20,$"held over, it turns {rate:F1} degrees a second");
            Require(first<.75f*rate,$"and gathers that turn slowly, {first:F1} after a third of a second");
            Input();
            for(float t=0;t<2.5f;t+=Frame) { float before=game.Attitude.x; Input(); yield return null; rate=Mathf.DeltaAngle(before,game.Attitude.x)/Frame; }
            Require(Mathf.Abs(rate)<1 && Mathf.Abs(Mathf.DeltaAngle(yaw,game.Attitude.x))>30,"it stops turning when the hand lets go");
            var joint=game.Model.Rig.Body("Bell port").localRotation*Vector3.back;
            Require(joint.y is >.05f and <.11f,$"at rest the bells lean {Mathf.Asin(joint.y)*Mathf.Rad2Deg:F1} degrees to push through the centre");
            yield return Fly(5,Key.W);
            float speed=game.PilotSpeed;
            Require(speed is >20 and <70,$"five seconds of W give {speed:F0} m/s");
            yield return Fly(9,Key.X);
            Require(game.PilotSpeed<1,"the brake stops it");
            yield return Tap(Key.L);
            yield return Until(()=>game.GearDown && game.damage.skin.GetComponent<LandingGear>().Extension==1,5,"legs out");
            for(float t=0;t<90 && game.Hovering;t+=Frame)
            {
                // Coast between taps of C. Brake with X for the final approach.
                float sink=-game.Local.Velocity.y;
                bool approach=game.Local.Clearance<25;
                if(approach && sink>2) Input(default,Key.X);
                else if(sink<(approach ? 1 : 10)) Input(default,Key.C);
                else Input();
                yield return null;
            }
            Input();
            yield return Until(()=>!game.Hovering && game.Local.Seated,20,"it lands and settles");
            Require(game.damage.LegsIntact==4 && game.damage.Integrity==100 && !game.Local.Tumbling,"softly, on four legs");
            yield return Tap(Key.I);
            yield return Wait(1);
            Require(game.steps.Stowed,"the ladder waits for the door");
        }

        // Somebody else's ship, drawn from the few numbers that crews exchange.
        static IEnumerator Friend(ShipType type)
        {
            var display=new CrewDisplay(game);
            var ship=new CrewShip(game,display.Vessel(type));
            var place=new Vector3(26,0,4);
            var frame=game.CaptureShip();
            try
            {
                Refused(ship);
                (frame.RampProgress,frame.RampSlope,frame.BayProgress,frame.CargoDoorProgress)=(1,12.6f,1,1);
                for(int i=0;i<40;i++)
                {
                    ship.Show(place,Quaternion.identity,true,1,.4f,Frame,true,1,type==Ship?0:-33,type==Ship?.3f:.989f);
                    ship.Aft(7,frame,game.Manifest,Frame,null);
                    yield return null;
                }
                var root=GameObject.Find("Remote "+type.Name).transform;
                Require(root.gameObject.activeInHierarchy,"a friend's "+type+" is on screen");
                var shown=root.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled).ToArray();
                var box=shown[0].bounds;
                foreach(var r in shown) if(!r.name.Contains("Plasma")) box.Encapsulate(r.bounds);
                Require(box.center.x>place.x-9 && box.center.x<place.x+9 && box.size.x>type.Size.x-1,$"in its own place and size, {box.size:F1}");
                Require(root.GetComponentsInChildren<MeshCollider>(true).Length==0,"without a mesh that the ground solver takes for terrain");
                if(type==Ship)
                {
                    var door=root.GetComponentsInChildren<Transform>(true).First(t=>t.name=="Crew door" && t.childCount>0);
                    Require(Near(door.localPosition,new Vector3(-.135f,0,-1.24f),.01f),"its crew door stands open");
                    var hold=root.GetComponentsInChildren<Transform>(true).First(t=>t.name=="Hold door" && t.childCount>0);
                    var plan=ShipPlan.Load(type.Plan);
                    var leaf=plan.Find(plan.bodies,b=>b.name==plan.Door("Hold door").body,"hold door slide");
                    Require(leaf.max>0 && Near(hold.localPosition,leaf.axis*leaf.max,.01f),"and so does its hold door");
                    var jets=shown.Where(r=>r.name=="Plasma").ToArray();
                    Require(jets.Length==2 && jets.All(j=>Near(Mathf.Abs(root.InverseTransformPoint(j.transform.position).x),4.72f,.05f)),"two flames leave its two bells");
                }
                View("friend-"+type.Name,place+new Vector3(-19,2.6f,15),place+new Vector3(0,1.4f,-1));
                for(int i=0;i<60;i++)
                {
                    ship.Show(place+Vector3.up*9,Quaternion.identity,false,0,1,Frame,true,0,type==Ship?0:-33,type==Ship?.3f:.989f);
                    (frame.RampProgress,frame.BayProgress,frame.CargoDoorProgress)=(0,0,0);
                    ship.Aft(7,frame,game.Manifest,Frame,null);
                    yield return null;
                }
                var feet=Enumerable.Range(0,4).Select(i=>ship.Shoe(i)).ToArray();
                Require(feet.All(f=>f && f.GetComponent<Renderer>().bounds.min.y>7.9f),"it folds its legs in flight");
            }
            finally
            {
                ship.Dispose();
                display.Dispose();
            }
            yield return null;
            Require(!GameObject.Find("Remote "+type.Name),"and leaves nothing behind");
        }

        static void Refused(CrewShip ship)
        {
            ship.Show(new(float.NaN,0,0),Quaternion.identity,true,0,0,Frame);
            Require(!GameObject.Find("Remote Dray") && !GameObject.Find("Remote Kestrel"),"a broken pose from the wire shows nothing");
        }

        static void View(string label,Vector3 eye,Vector3 target)
        {
            var lens=game.eyes.transform;
            lens.GetPositionAndRotation(out var p,out var q);
            float angle=game.eyes.fieldOfView;
            lens.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            game.eyes.fieldOfView=56;
            Capture(label);
            lens.SetPositionAndRotation(p,q);
            game.eyes.fieldOfView=angle;
        }

        static IEnumerator Blows()
        {
            var hull=game.damage;
            float Moved(Vector3 p) => (hull.skin.WetSurface(p)-p).magnitude;
            Require(hull.skin.Surface(new(9,1.6f,-2),Vector3.left,out var flank) && Mathf.Abs(flank.x-2.55f)<.25f,$"the hold wall is there to hit, at {flank.x:F2}");
            hull.Contact(flank,Vector3.left,8,0);
            Require(Moved(flank)>.02f && hull.CanSeal && hull.Integrity<100,$"a bump dents it {Moved(flank)*100:F0} cm and lets no air out");
            // However hard the blow, its plates pile up in front of the sheet.
            foreach(float speed in new[]{ 9f,17,30 })
            {
                hull.Service();
                hull.Contact(flank,Vector3.left,speed,0);
                float deepest=9;
                for(float y=.3f;y<2.8f;y+=.1f)
                    for(float z=-1.6f;z<1.6f;z+=.1f) deepest=Mathf.Min(deepest,hull.skin.WetSurface(new(2.5f,flank.y-1.5f+y,flank.z+z)).x);
                Require(deepest is >2.4f and <2.49f,$"at {speed:F0} m/s its plates stop at {deepest:F3} m, in front of the lining");
            }
            // Lamps that fail during a dent and after a repair split their glass, and the next blow bends that.
            var lights=game.VesselLights;
            // The plating alone, because a blow through the hull would break the lamp first.
            void Bend()
            {
                for(int i=0;i<lights.Count;i++)
                {
                    var at=lights.Center(i);
                    var inward=new Vector3(-at.x,Mathf.Min(2-at.y,-.5f),0).normalized;
                    hull.skin.Plating.Strike(new HullDamage.StrikeRecord{ Point=at,Normal=inward,Speed=20 },false,out _,out _,out _);
                }
                hull.skin.Pump(true);
            }
            hull.Service();
            Bend();
            lights.Impact(lights.Center(0),39);
            hull.Service();
            hull.skin.Pump(true);
            for(int i=0;i<lights.Count;i++) lights.Impact(lights.Center(i),39);
            Bend();
            lights.Apply(game);
            Require(Enumerable.Range(0,lights.Count).All(lights.Broken),$"{lights.Count} broken lamps keep their glass through a blow, a repair and another blow");
            hull.Service();
            Require(Moved(flank)==0,"the depot takes the dent out");
            Require(hull.skin.Surface(new(9,3.8f,-8),Vector3.left,out var cowl),"the nacelle has plates");
            hull.Contact(cowl,Vector3.left,32,0);
            Require(hull.CanSeal,"a torn nacelle costs no air");
            hull.Service();
            hull.Contact(flank,Vector3.left,34,0);
            Require(hull.LeakCount==1 && game.Atmosphere!=null,"a wreck of a blow on the hold tears it open");
            yield return Wait(8);
            Require(Pressure(Room.Cargo)<Pressure(Room.Engineering)-2 || game.AmbientPressure>90,"only the hold leaks");
            Require(Pressure(Room.Engineering)>101 && Pressure(Room.Cabin)>101,"the crew keeps its air");
            hull.Patch();
            hull.Service();
            Require(hull.CanSeal && hull.Integrity==100,"mended");
            hull.Contact(Ship.Legs[1].Sole,Vector3.up,9,3);
            Require(hull.LegsIntact==3 && !hull.LegIntact(1),"a hard landing shears a leg");
            yield return Wait(6);
            Require(!game.Lost && float.IsFinite(game.Local.Position.y),"and the ship settles on what is left");
            hull.Service();
            yield return Wait(3);
            Require(hull.LegsIntact==4,"the depot fits a new one");
        }

        // The hold's belly floats it. Its deck lies just above the water.
        static IEnumerator Sea()
        {
            game.StopTurn(Quaternion.identity);
            OceanWorld.World=0;
            var survey=new System.Random(17);
            int north=2800;
            for(int i=0;;i++)
            {
                if(OceanWorld.ChartHeight(0,north)<-35 && OceanWorld.ChartHeight(0,north-18)<-35 &&
                    OceanWorld.ChartHeight(0,north+18)<-35) break;
                if(i==40000) throw new InvalidOperationException($"No deep channel on Vesper {ReliefMap.Revision}");
                north=survey.Next(1,2000000);
            }
            Debug.Log($"DRAY sea north {north}, bed {OceanWorld.ChartHeight(0,north):F1} m");
            game.Local.ManualEntry(0,north/OceanWorld.Radius,1,Vector3.down);
            yield return Wait(14);
            Require(game.Afloat && !game.Lost,"it floats");
            Require(Mathf.Abs(game.Local.Position.y-game.Local.WaveHeight)<.6f && (game.Rotation*Vector3.up).y>.94f,$"upright, its deck {game.Local.Position.y-game.Local.WaveHeight:F2} m off the waves");
            Require(game.damage.Integrity==100 && game.damage.LegsIntact==4,"without a scratch");
            Capture("afloat");
            game.Local.ManualEntry(0,north/OceanWorld.Radius,32,Vector3.down*24);
            float gap=float.PositiveInfinity;
            for(float t=0;t<14;t+=Frame)
            {
                Input();
                yield return null;
                var at=game.Local.Position;
                gap=Mathf.Min(gap,at.y-(OceanWorld.TryFloor(at.x,at.z,out float bed)?bed:OceanWorld.ChartHeight(at.x,at.z)));
            }
            Require(game.Afloat && gap>.2f && game.damage.CanSeal,$"a hard ditching stops {gap:F1} m over the bed and it comes up again");
            game.damage.Service();
        }

        // From the height of a house with cold engines.
        static IEnumerator Fall()
        {
            var home=LandingSite.Current;
            game.StopTurn(Quaternion.identity);
            game.Local.ManualEntry(home.Latitude,home.Longitude,home.Deck+45,Vector3.zero);
            yield return Until(()=>game.damage.LegsIntact<4,20,"legs that meet the ground at that speed shear off");
            yield return Until(()=>!game.Hovering || game.Local.Velocity.sqrMagnitude<.01f,40,"the wreck comes to rest");
            yield return Wait(2);
            float low=float.PositiveInfinity, drawn=float.PositiveInfinity;
            foreach(var p in Ship.Form.Stations)
            {
                // The land as it is drawn, not only as it is computed.
                foreach(var hit in Physics.RaycastAll(p+Vector3.up*9,Vector3.down,20))
                    if(hit.collider is MeshCollider) drawn=Mathf.Min(drawn,hit.distance-9);
                var at=game.Rotation*p;
                if(!OceanWorld.TryGround(game.Latitude*OceanWorld.Radius+at.x,game.SurfaceAngle*OceanWorld.Radius+at.z,out float ground)) continue;
                low=Mathf.Min(low,game.Local.Position.y+at.y-ground);
            }
            Require(low is >-.5f and <1.6f,$"on the ground and not in it, {low:F2} m at the lowest plate");
            Require(Mathf.Abs(drawn-low)<.15f,$"and the land one sees is there too, {drawn:F2} m");
            Require(game.damage.Integrity<100 && !game.damage.Debris,$"with {game.damage.Integrity:F0} percent of its frame");
            View("wreck",new(-13,1.4f,17),new(0,1.2f,1));
        }

        const System.Reflection.BindingFlags Hidden=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public;
        static void Set(string name,object value) => typeof(Expedition).GetProperty(name,Hidden).SetValue(game,value);
        static void Aisle() => typeof(Expedition).GetMethod("EnterAisle",Hidden).Invoke(game,new object[]{Vector3.zero,false});

        static bool Aboard() => game.Prompt.Contains("Climb aboard") || game.Prompt.Contains("Squeeze in") || game.Prompt.Contains("E   Dig");

        // Whatever a crash leaves of the ship, nobody stays shut in it or out of it.
        static IEnumerator Wreck()
        {
            var home=LandingSite.Current;
            foreach(var (name,lie,height,side) in new[]{
                ("on sheared legs",Quaternion.identity,0f,false),
                ("at 90",Quaternion.Euler(3,0,90),9f,true),
                ("at 96",Quaternion.Euler(3,0,96),9f,true),
                ("at 108",Quaternion.Euler(3,0,108),9f,true),
                ("on its roof",Quaternion.Euler(3,10,178),9f,false),
                ("nose first",Quaternion.Euler(34,0,0),60f,false) })
            {
                // Climbing back aboard leaves the side door open for the next crash.
                if(game.HatchRequested || game.HatchAperture>0)
                {
                    Aisle();
                    yield return Wait(1);
                    game.CrewHatch(false);
                    yield return Until(()=>game.HatchAperture==0,6,"side door shut before landing "+name);
                }
                if(height>0)
                {
                    game.damage.Service();
                    game.StopTurn(lie);
                    // The fast one digs in, well away from the landing site.
                    bool fast=height>20;
                    game.Local.ManualEntry(home.Latitude+(fast?600/OceanWorld.Radius:0),home.Longitude,home.Deck+height,fast?new Vector3(0,-75,110):Vector3.zero);
                    yield return Wait(12);
                    yield return Until(()=>!game.Hovering,60,"the ship comes to rest "+name);
                    if(side) game.StopTurn(lie);
                    if(fast) Require(game.Local.Embedded && game.damage.Integrity<60 && !game.Lost,$"dug in {game.Local.BurialDepth:F1} m, with {game.damage.Integrity:F0} percent of its frame");
                }
                Aisle();
                // Overturned, EnterAisle starts behind the closed cabin bulkhead.
                // Start on the lock ceiling for the same approach to the side door.
                if(game.steps.Overturned) game.transform.position=new(0,2.75f,6.4f);
                yield return Wait(3);
                Require(!game.Outside && game.Feet.Grounded,$"aboard {name}, {Vector3.Angle(game.Rotation*Vector3.up,Vector3.up):F0} degrees over");
                View("wreck-"+name.Replace(' ','-'),Quaternion.Inverse(game.Rotation)*new Vector3(-14,6,17),Vector3.zero);
                // Approach the leaf within hand reach, as in Stair.
                yield return Walk(-1.4f,6.5f);
                yield return Aim(new(-2.48f,1.2f,6.5f));
                string way=game.Prompt;
                if(way.Contains("Climb out") || way.Contains("Squeeze out") || way.Contains("E   Dig"))
                {
                    for(int i=0;i<8 && !game.Outside;i++) { yield return Tap(Key.E); yield return Wait(2.5f); }
                    Require(game.Outside,$"'{way}' leads out {name}");
                    yield return Wait(2);
                    Require(game.Feet.Grounded,"onto firm ground");
                    if(side)
                    {
                        game.CrewHatch(false);
                        yield return Until(()=>game.HatchAperture==0,6,"door shut "+name);
                    }
                    yield return Aim(Ship.Side.Sill+Vector3.up*.8f);

                    if(!Aboard())
                    {
                        // Walk from the landing spot to within hand reach of the hanging line.
                        var up=game.Feet.LocalUp;
                        Vector3 ToLine()=>Vector3.ProjectOnPlane(Ship.Side.Sill-game.transform.position,up);
                        for(float t=0;t<10 && ToLine().magnitude>1.7f;t+=Frame)
                        {
                            Input(Turn(ToLine()),Key.W);
                            yield return null;
                        }
                        yield return Wait(1);
                        yield return Aim(Ship.Side.Sill);
                    }
                    Require(Aboard() && (!side || Mathf.Abs(game.Bank-lie.eulerAngles.z)<.1f),
                        $"from below the door {name}, roll {game.Bank:F2}, hatch {game.HatchAperture:F2}");
                    for(int i=0;i<4 && game.Outside;i++) { yield return Tap(Key.E); yield return Wait(2.5f); }
                    Require(!game.Outside && !game.Lost,"and back in");
                }
                else Require(!side && (way.Contains("Open side door") || way.Contains("Deploying") || way.Contains("Lower")),$"the door itself opens {name}");
                yield return Wait(1);
            }
            game.damage.Service();
            game.StopTurn(home.Pose);
            game.Local.Park(home);
            Aisle();
            yield return Wait(4);
        }

        // The file knows the ship by its number and gives it back.
        static Shipment[] StrappedCases()
        {
            var cases=new[]{Shipment.EmptyBox(),Shipment.EmptyBox()};
            for(int i=0;i<cases.Length;i++)
                (cases[i].Slot,cases[i].Stage,cases[i].Bed)=(i,FreightStage.Strapped,2+i);
            return cases;
        }

        static void SavedVehicles(string folder,JourneyStore store,JourneyRecord state)
        {
            var trike=game.Trike;
            var rover=game.Drover;
            Vector3 front=new(-.8f,0,1.6f),aft=new(-.9f,0,-3);
            Require(trike.RestorePark(front,Quaternion.identity) && rover.RestorePark(aft,Quaternion.identity),"both parked away from their berths");
            trike.RestoreCharge(4.2f);
            rover.RestoreCharge(3.3f);
            trike.Tether.Restore(789);
            rover.Tether.Restore(456);
            var cases=StrappedCases();
            Require(game.Manifest.Restore(cases,1200),"two cases strapped to the Drover");
            var loaded=Journey.Portrait(game);
            loaded.Port=state.Port;
            Require(store.Write(loaded),"save the loaded Dray");
            trike.Return();
            rover.Return();
            Require(game.Manifest.RestoreSaved(state),"clear the load");
            game.RestoreJourney(state);
            var saved=new JourneyStore(folder).Latest;
            Require(saved!=null && saved.Hull==Ship && game.Manifest.RestoreSaved(saved),"read the loaded Dray from disk");
            game.RestoreJourney(saved);
            rover.ShowFreight();
            Require(trike.Docked && rover.Docked && trike.Root.position==front && rover.Root.position==aft,
                $"restored trike at {trike.Root.position:F4} and Drover at {rover.Root.position:F4}");
            Require(game.Cells.Ledger.All.Count==6 && Mathf.Abs(trike.ChargeKWh-4.2f)<.001f && Mathf.Abs(rover.ChargeKWh-3.3f)<.001f &&
                trike.Air==789 && rover.Air==456,$"six cells, trike {trike.ChargeKWh} kWh and {trike.Air} s, Drover {rover.ChargeKWh} kWh and {rover.Air} s");
            Require(game.Manifest.Count==2 && game.Manifest.StrappedTo(2)?.Id==cases[0].Id && game.Manifest.StrappedTo(3)?.Id==cases[1].Id &&
                rover.FreightKg==10,"both cases back on the Drover, 10 kg");
            Require(game.Manifest.RestoreSaved(state),"restore the original manifest");
            game.RestoreJourney(state);
            rover.ShowFreight();
        }

        static void Saved()
        {
            var folder=Path.Combine(Path.GetTempPath(),"Dray-"+Guid.NewGuid().ToString("N"));
            try
            {
                if(game.systems.IsOn("Cab")) game.systems.Toggle("Cab");
                var state=Journey.Portrait(game);
                state.Port=new Mooring{ World=OceanWorld.World,East=LandingSite.Current.East,North=LandingSite.Current.North,Deck=LandingSite.Current.Deck,Pose=LandingSite.Current.Pose };
                var store=new JourneyStore(folder);
                Require(store.Write(state),"a flight in the Dray can be saved");
                var back=new JourneyStore(folder).Latest;
                Require(back!=null,"and opens again, "+store.Problem);
                Require(back.Hull==Ship && back.Version==JourneyRecord.Grips && back.Cells.Length>=4 && back.Trike.Present && back.Drover.Present,$"as ship {back.Ship} in version {back.Version}");
                Require(back.Vessel.Present && (back.Vessel.Switches&1<<CabinSystems.SwitchIndex("Cab"))==0 && back.Vessel.CellDoor==game.Bay.Door.Open,"with her switches and doors");
                game.systems.Toggle("Cab");
                game.RestoreJourney(back);
                Require(!game.systems.IsOn("Cab"),"a lamp that was off is off again");
                game.systems.Toggle("Cab");
                SavedVehicles(folder,store,back);
                // As the first build with a Dray wrote it.
                var first=back.Copy();
                first.Pack=Array.ConvertAll(back.Pack,slot=>slot.Item==Inventory.Tool.Grip ? ItemStack.Of(Inventory.Tool.Mover) : slot);
                (first.Version,first.Terrain,first.Trike,first.Drover,first.Cells,first.Vessel)=(3,0,default,default,null,default);
                Require(first.Valid(),"a flight from before her vehicles opens");
                game.RestoreJourney(first);
                Require(game.Trike.Docked && game.Drover.Docked && game.Cells.Ledger.All.Count>=4,"and finds them in the hold with their cells");
                game.RestoreJourney(back);
                Require(game.Local.Position.y>0 && game.damage.Integrity==100 && !game.Outside,"which stands there again");
            }
            finally { if(Directory.Exists(folder)) Directory.Delete(folder,true); }
        }

        // Out in orbit by the lock and by the ramp, on the line and home again.
        static IEnumerator Space()
        {
            game.damage.Service();
            // As a climb ends: the struts let go of the ground.
            game.Local.Exit();
            Set("InOrbit",true);
            Set("Path",new Orbit(.4,.2,0));
            Aisle();
            yield return Wait(2);
            if(!game.Bay.Door.Open) { game.Bay.Door.Toggle(); yield return Wait(2); }
            Require(!game.Venting && game.AirRoom==Room.Engineering && game.Bay.Door.Open,"in orbit in the lock, with the way to the cab open");
            yield return Walk(-.6f,6.5f);
            yield return Use(new(-2.48f,1.2f,6.5f),"The air goes out");
            yield return Until(()=>game.Venting,Touch,"the first press lets the air out of the lock");
            Require(!game.HatchRequested,"and leaves the door shut");
            yield return Until(()=>game.HatchAperture==1,40,"then the crew door opens by itself");
            Require(Pressure(Room.Engineering)<3 && Pressure(Room.Cabin)>100 && Pressure(Room.Cargo)>100 && !game.Bay.Door.Open,
                $"cab {Pressure(Room.Cabin):F0} and hold {Pressure(Room.Cargo):F0} kPa keep their air, the lock has {Pressure(Room.Engineering):F1}");
            Require(game.OnSuit && !game.Outside && game.Walk.State==Spacewalk.Phase.Aboard && game.steps.Clear && game.steps.Stowed,"the pilot stands in the open lock on suit air");
            Capture("space-door");
            game.SetHabit(ShipAir.Control.Hatch,true);
            game.SetHabit(ShipAir.Control.Ramp,true);
            yield return Walk(-2.15f,6.5f);
            Require(game.Walk.State==Spacewalk.Phase.Clipped && game.HatchBlocked,"the hook closes before the first step outside");
            yield return Walk(-3.0f,6.5f,.2f);
            Require(game.Outside && game.CrewOutside,"out on the stair");
            Around(Lifeline.Rail.Hatch,new Vector3(-3.3f,-.6f,6.5f));
            View("space-hull",new(-9,5,16),new(-1,1,4));
            yield return Until(()=>game.HatchAperture==0,12,"the door shuts behind the last one in");
            yield return Until(()=>Pressure(Room.Engineering)>95,90,"and the lock fills again");
            Require(!game.OnSuit && !game.Outside && game.Recovery==0,"back on ship's air without a rescue");

            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.position=new Vector3(1.2f,.05f,-7);
            motor.enabled=true;
            yield return Wait(1);
            Require(game.AirRoom==Room.Cargo && game.ToggleCargoRamp() && game.Venting && !game.RampRequested,"the hold lets its air out before the ramp moves");
            yield return Until(()=>game.CargoRamp.Open,60,"then the ramp falls open");
            Require(Pressure(Room.Cargo)<3 && Pressure(Room.Engineering)>95,"with the hold door shut the lock keeps its air");
            yield return Walk(0,-7.8f);
            Require(game.Walk.Holds(Lifeline.Rail.Stern),"the stern has a rail of its own");
            yield return Walk(0,-10,.2f);
            Around(Lifeline.Rail.Stern,new Vector3(0,.05f,-10));
            yield return Until(()=>game.CargoRamp.Safe,30,"the ramp shuts behind the last one in");
            Require(!game.Outside && game.Recovery==0,"home without a rescue");
        }

        // Let go at every side of the ship. The line always brings its pilot home.
        static void Around(Lifeline.Rail rail,Vector3 step)
        {
            const float tick=1f/60;
            var walk=game.Walk;
            var motor=game.GetComponent<CharacterController>();
            var way=Ship.Way(rail);
            var random=new System.Random(11);
            var centre=new Vector3(0,2,0);
            int tried=0,wrapped=0,refused=0,rescued=0;
            float slowest=0;
            string far="",stuck="";
            while(tried<90)
            {
                double z=2*random.NextDouble()-1,turn=2*Math.PI*random.NextDouble(),ring=Math.Sqrt(1-z*z);
                var place=centre+Vector3.Scale(new((float)(ring*Math.Cos(turn)),(float)z,(float)(ring*Math.Sin(turn))),new Vector3(9,7,19))*(.55f+.6f*(float)random.NextDouble());
                if(walk.Clearance(place)<.7f || Vector3.Distance(place,way.Hook)>25) continue;
                tried++;
                walk.Release();
                Set("Recovery",0f);
                motor.enabled=false;
                game.transform.SetPositionAndRotation(step,Quaternion.identity);
                motor.enabled=true;
                Physics.SyncTransforms();
                walk.Tick(tick);
                walk.Begin(Vector3.zero);
                var first=(way.Doorway+way.Out*4-centre).normalized;
                var last=(place-centre).normalized;
                for(int leg=0;leg<=8;leg++)
                {
                    var stop=leg==8?place:centre+Vector3.Scale(Vector3.Slerp(first,last,leg/8f),new Vector3(11,8,23));
                    for(int i=0;i<400 && walk.Floating && Vector3.Distance(walk.Position,stop)>.6f;i++)
                    {
                        // The same speed again every tick against a taut line breaks it.
                        float most=walk.Line.Way>=Spacewalk.Reach ? .9f*Spacewalk.Strength*tick/Spacewalk.Mass : 6;
                        walk.Shove(Vector3.ClampMagnitude((stop-walk.Position)*4,most));
                        walk.Tick(tick);
                    }
                }
                if(!walk.Floating) { refused++; continue; }
                walk.Shove(new Vector3((float)random.NextDouble()-.5f,(float)random.NextDouble()-.5f,(float)random.NextDouble()-.5f)*2);
                for(int i=0;i<45;i++) walk.Tick(tick);
                if(walk.Line.Corners>0) wrapped++;
                float time=0;
                var from=walk.Position;
                while(walk.Floating && time<80)
                {
                    if(walk.State==Spacewalk.Phase.Adrift) walk.Steer(Vector3.zero,hauling:true);
                    walk.Tick(tick);
                    time+=tick;
                }
                // Hands that make no way for long enough are taken aboard at once.
                if(game.Recovery>0 && !game.Outside && !walk.Floating) rescued++;
                else if(walk.Floating || game.Outside) { if(stuck.Length<700) stuck+=$" {from:F1} ends {walk.State} at {walk.Position:F1};"; }
                if(time>slowest) (slowest,far)=(time,from.ToString("F1"));
            }
            Set("Recovery",0f);
            Require(stuck=="" && refused<9 && rescued<=(rail==Lifeline.Rail.Hatch?1:6),$"{rail}: {tried} places round the hull, {wrapped} with the line over an edge, {refused} taken in on the way, {rescued} by the emergency return, all home within {slowest:F0} s, the longest from {far}{stuck}");
        }

        static void Capture(string label)
        {
            var folder=Environment.GetEnvironmentVariable("HELIOPAUSE_CAPTURES");
            if(string.IsNullOrEmpty(folder) || SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var target=RenderTexture.GetTemporary(1600,900,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var image=new Texture2D(1600,900,TextureFormat.RGBA32,false);
            var (camera,previous,old)=(game.eyes,RenderTexture.active,game.eyes.targetTexture);
            camera.targetTexture=target;
            camera.Render();
            RenderTexture.active=target;
            image.ReadPixels(new Rect(0,0,1600,900),0,0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(folder,label+".png"),image.EncodeToPNG());
            camera.targetTexture=old;
            RenderTexture.active=previous;
            RenderTexture.ReleaseTemporary(target);
            Object.Destroy(image);
        }
    }
}
#endif

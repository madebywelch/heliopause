using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    // One crash from the fall to the empty pit, flown and walked with real keys.
    // crash-trial-slope-roll-150 names a ground (also slope, coast and home), a way in and
    // a speed. Cold holds Space from the moment the engine is switched on, save writes the
    // journey half way out and loads it, again falls into the same pit once more, peer shows
    // the pull to a second pilot who is parked beside, log skips the pictures and stay leaves the walk out.
    // Door goes from the helm out through the buried crew door with the tool, and back to the helm. Lee turns
    // the roll round, so that the door lies underneath.
    public static partial class CrashChecks
    {
        // crash-coastsave, Swift or Dray, site seed 1. The submerged end of
        // this bank used to catch the bow like a wall at 30 Hz. With film a camera
        // that stands beside the bank takes every fourth step.
        static IEnumerator CoastSave(Expedition e,Camera shoot,bool film)
        {
            const double x=15825,z=39410;
            const float grade=.1941423f, dt=1f/30;
            OceanWorld.World=0;
            GroundLog.Reset();
            bool enabled=e.enabled;
            e.enabled=false;
            try
            {
                Call(e,"SetStation",Expedition.Station.Helm);
                if(e.EngineOn) e.HelmAction("Engine");
                var f=e.Local;
                float y=OceanWorld.Height(x,z),bottom=0;
                foreach(var box in HullSweep.Hull.ToArray()) bottom=Mathf.Min(bottom,box.min.y);
                void Drop(float h,Vector3 v) => f.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,h,v);
                Drop(y+12,Vector3.zero);
                e.StopTurn(Quaternion.Euler(Mathf.Atan(grade)*Mathf.Rad2Deg,0,0));
                if(e.GearDown) e.HelmAction("Gear");
                var legs=e.damage.skin.GetComponent<LandingGear>();
                for(int i=0;i<360 && (i<52 || legs.Moving);i++)
                {
                    e.weather.Simulate(e,dt);
                    yield return null;
                }
                Judge(!legs.Moving && !e.GearDown && !e.EngineOn,"gear stowed and drive off before impact");
                Drop(y-bottom+.92f,new Vector3(0,-40*grade-4.2f,40));
                bool saved=false;
                float jolt=0;
                string when="";
                for(int i=0;i<120;i++)
                {
                    var (was,way)=(f.Position,f.Velocity);
                    e.weather.Simulate(e,dt);
                    Call(e,"Flight",null,dt);
                    var place=new Vector3((float)(f.Latitude*OceanWorld.Radius-x),f.Position.y,(float)(f.Longitude*OceanWorld.Radius-z));
                    float lost=(way-f.Velocity).magnitude;
                    if(lost>jolt) (jolt,when)=(lost,$"step {i}, {place.z:F1} m down the bank");
                    Debug.Log($"LOOK coastsave {i} at {place:F2}, step {(f.Position-was).magnitude:F2} m, speed {f.Velocity:F2}, lost {lost:F2}, up {(e.Rotation*Vector3.up).y:F3}, sea {f.WaveHeight:F2}, tumbling {f.Tumbling}, afloat {f.Waterborne}, hull {e.damage.Integrity:F1}");
                    if(film && i%4==0)
                    {
                        var turn=Quaternion.Inverse(e.Rotation);
                        yield return shoot($"crash-coastsave-{e.Hull.Name.ToLowerInvariant()}-{i:000}",turn*(new Vector3(62,y+16,45)-place),turn*(new Vector3(0,y-6,45)-place),turn*Vector3.up,64);
                    }
                    if(saved || !f.Skidding || !f.Tumbling || f.Waterborne) continue;
                    var (at,v,spin,pose)=(f.Position,f.Velocity,f.AngularVelocity,e.Rotation);
                    float hull=e.damage.Integrity;
                    var record=Journey.Portrait(e);
                    record.Port=new Mooring { World=0, East=x, North=z, Deck=y-LandingGear.Feet[0].y, Pose=pose };
                    var copy=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(record));
                    if(!copy.Valid() || !copy.Now.Present) throw new InvalidOperationException("Slide did not save");
                    e.RestoreJourney(copy,copy.Now);
                    saved=true;
                    Judge(!e.EngineOn && !e.GearDown && f.Tumbling && v.z>30 && (f.Position-at).magnitude<.01f &&
                        (f.Velocity-v).magnitude<.01f && (f.AngularVelocity-spin).magnitude<.001f &&
                        Quaternion.Angle(pose,e.Rotation)<.1f && Mathf.Abs(hull-e.damage.Integrity)<.01f,
                        $"after Continue, position {at:F3} to {f.Position:F3}, speed {v:F3} to {f.Velocity:F3}, spin {spin:F3} to {f.AngularVelocity:F3}");
                }
                double travel=f.Longitude*OceanWorld.Radius-z;
                Judge(saved && f.Waterborne && travel>30 && e.damage.Integrity>95,
                    $"{e.Hull} carried {travel:F1} m down the bank, afloat {f.Waterborne}, hull {e.damage.Integrity:F1}, most speed lost in a step {jolt:F2} m/s at {when}");
            }
            finally { e.enabled=enabled; }
        }

        // crash-seats stages the occupied furniture in an already settled wreck.
        // From the Stand key onward the ordinary controls have to do the work.
        static IEnumerator Seats(Expedition e)
        {
            var plan=Fleet.Active.Deck;
            var body=e.transform;
            var motor=e.GetComponent<CharacterController>();
            var site=LandingSite.Current;
            int failures=0;
            foreach(bool inverted in new[]{false,true})
            {
                e.damage.Service();
                if(inverted)
                {
                    e.Local.ManualEntry(site.Latitude,site.Longitude,site.Deck+plan.Overhead,Vector3.zero);
                    e.StopTurn(Quaternion.Euler(0,0,180));
                    typeof(ProximityFlight).GetProperty("HullRest").SetValue(e.Local,true);
                    typeof(ProximityFlight).GetProperty("Active").SetValue(e.Local,false);
                }
                e.damage.Contact(new(0,plan.Overhead,plan.BerthApproach.z),Vector3.down,28,0);
                e.weather.Simulate(e,1f/30);
                Physics.SyncTransforms();
                yield return Wait(.8f);
                foreach(var (name,seat) in new[]{("bench",plan.LoungeAft),("fore",plan.LoungeFore),("bunk",plan.BerthApproach)})
                {
                    if(!float.IsFinite(seat.x)) continue;
                    bool bunk=name=="bunk";
                    if(bunk)
                    {
                        e.Bunk.Sleep(seat);
                        typeof(Expedition).GetProperty("Seat").SetValue(e,Expedition.Station.Berth);
                    }
                    else
                    {
                        typeof(Expedition).GetField("windowSeat",Hidden).SetValue(e,seat);
                        Call(e,"SetStation",Expedition.Station.Window);
                    }
                    yield return Wait(.2f);
                    var eye=e.eyes.transform.position;
                    float jump=0;
                    Keys(Key.E);
                    for(int frame=0;frame<26;frame++)
                    {
                        yield return null;
                        if(frame==0) Keys();
                        var next=e.eyes.transform.position;
                        jump=Mathf.Max(jump,Vector3.Distance(next,eye));
                        eye=next;
                    }
                    var up=inverted?e.Feet.LocalUp:Vector3.up;
                    var start=body.position;
                    bool walking=e.Seat==Expedition.Station.Walking && e.Feet.Grounded && !e.Outside &&
                        e.steps.Overturned==inverted && Vector3.Dot(up,body.up)>.99f && motor.enabled!=inverted;
                    bool Supported(float side) => Physics.Raycast(start+body.right*side+.13f*up,-up,out var hit,.24f,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && hit.collider!=motor && Vector3.Dot(hit.normal,up)>.65f;
                    bool left=Supported(-.105f),right=Supported(.105f);
                    float offset=Vector3.ProjectOnPlane(start-seat,up).magnitude;
                    typeof(Expedition).GetField("yaw",Hidden).SetValue(e,bunk?180f:0f);
                    Keys(Key.W);
                    yield return Wait(.62f);
                    Keys();
                    var end=body.position;
                    float walked=Vector3.ProjectOnPlane(end-start,up).magnitude;
                    bool passed=walking && left && right && jump<.4f && offset<2.45f && walked>.52f &&
                        e.Feet.Grounded && !e.Outside && e.damage.Integrity<100;
                    if(!passed) failures++;
                    Debug.Log($"LOOK SEAT {(passed?"PASS":"FAIL")} {Fleet.Active.Name} {(inverted?"roof":"deck")} {name}: hull {e.damage.Integrity:F1}, roll {e.Bank:F0}, stand {walking}, feet {left}/{right}, at {start:F3}, offset {offset:F2}, peak eye step {jump:F3}, walked {walked:F2} to {end:F3}, grounded {e.Feet.Grounded}, outside {e.Outside}");
                    yield return Wait(.15f);
                }
            }
            if(failures>0) throw new InvalidOperationException($"{failures} occupied seats failed in {Fleet.Active.Name}");
        }

        // crash-lash, HELIOPAUSE_SHIP=Dray. Two cases side by side, one lashed with the
        // key, through a save and a crash at 20 m/s, and then picked up with one press.
        // crash-lash-save and crash-lash-fall take one half each, for two machines at once.
        static IEnumerator Lashing(Expedition e,Camera shoot,bool save,bool fall)
        {
            if(e.Hull!=ShipType.Dray) throw new InvalidOperationException("Set HELIOPAUSE_SHIP=Dray for crash-lash");
            Shipment Case(int slot,float x,float turn)
            {
                var job=Shipment.EmptyBox();
                (job.Id,job.Slot,job.Stage,job.LoadedOnce,job.Rest,job.Turn)=((slot+1).ToString("x32"),slot,FreightStage.Secured,true,new Vector3(x,.183f,-2),Quaternion.Euler(0,turn,0));
                return job;
            }
            // A save of an older build has no word for a strap.
            string old=JsonUtility.ToJson(Case(0,.2f,30)).Replace("\"Lashed\":false,","");
            Judge(!old.Contains("Lashed") && !JsonUtility.FromJson<Shipment>(old).Lashed,"an old case loads unlashed");
            if(!Find("soil",0,out double x,out double z)) throw new InvalidOperationException("No soil site");
            yield return Drop(e,x,z,4,0,86,0);
            if(!e.Manifest.Restore(new[]{ JsonUtility.FromJson<Shipment>(old),Case(1,1.4f,0) },5000)) throw new InvalidOperationException("Cases refused");
            IEnumerator Face(int slot)
            {
                Call(e,"SetStation",Expedition.Station.Walking);
                var at=e.Manifest[slot].Rest;
                Put(e,new Vector3(at.x,.05f,at.z-1.1f),0,52);
                yield return Wait(.6f);
            }
            int Straps() => e.Pack.Store.Holds(Inventory.Tool.Strap);
            yield return Face(0);
            yield return Tap(Key.L);
            yield return Wait(.3f);
            Judge(!e.Manifest[0].Lashed && e.Prompt.Contains("ship printer"),$"no strap, prompt '{e.Prompt}'");
            e.Goods.Restore(new JourneyRecord { Printing=(int)Inventory.Tool.Strap, Printed=1 });
            Judge(e.Goods.Take() && Straps()==1,"the printer hands out a strap");
            yield return Wait(.3f);
            Debug.Log($"LOOK lash prompt '{e.Prompt}'");
            yield return Tap(Key.L);
            yield return Wait(.3f);
            Judge(Straps()==0,"the strap is out of the pack");
            Judge(e.Manifest[0].Lashed && e.Prompt.Contains("Undo the strap"),$"L lashes the case, prompt '{e.Prompt}'");
            yield return Tap(Key.L);
            yield return Wait(.3f);
            Judge(!e.Manifest[0].Lashed && Straps()==1,"L again frees it and the strap is back");
            yield return Tap(Key.L);
            yield return Wait(.3f);
            IEnumerator Look(string name) => shoot("crash-lash-"+name,new Vector3(-.75f,1.5f,-4.1f),new Vector3(.75f,.1f,-1.9f),Vector3.up,60);
            yield return Look("before");
            if(save)
            {
                var portrait=Journey.Portrait(e);
                OceanWorld.TryLand(x,z,out float deck,out _);
                portrait.Port=new Mooring { World=0, East=x, North=z, Deck=deck, Pose=e.Rotation };
                var record=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(portrait));
                Judge(record.Valid(),"the journey with a strap is valid");
                Judge(e.Manifest.Restore(record.Cargo,record.Credits),"its cargo loads");
                yield return Wait(.6f);
                Judge(e.Manifest[0].Lashed && !e.Manifest[1].Lashed,"one case is lashed after loading, the other is not");
                Judge(Straps()==0,"loading makes no strap");
            }
            if(!fall) yield break;
            var (held,free)=(e.Manifest[0].Stand,e.Manifest[1].Stand);
            yield return Drop(e,x,z+30,20,8,45,0);
            yield return Wait(4);
            var (after,loose)=(e.Manifest[0],e.Manifest[1]);
            Judge(after.Lashed && after.Rest==held.position && after.Turn==held.rotation,$"lashed: {held.position:F3} to {after.Rest:F3}, condition {after.Condition:F2}");
            Judge((loose.Rest-free.position).magnitude>.05f || Quaternion.Angle(loose.Turn,free.rotation)>5,$"loose: {free.position:F3} to {loose.Rest:F3}, turned {Quaternion.Angle(loose.Turn,free.rotation):F0}");
            yield return Look("after");
            yield return Face(0);
            Debug.Log($"LOOK lash prompt '{e.Prompt}'");
            yield return Tap(Key.E);
            yield return Wait(.3f);
            Judge(after.Stage==FreightStage.Carried && !after.Lashed && Straps()==1,"one press picks up the lashed case, the strap is in the pack");
        }

        // crash-lash-ride, HELIOPAUSE_SHIP=Dray. The trike lashed with the key and the Drover
        // loose, through a save, then nose up in flight with the ramp open.
        static IEnumerator LashedRide(Expedition e,Camera shoot)
        {
            if(e.Hull!=ShipType.Dray) throw new InvalidOperationException("Set HELIOPAUSE_SHIP=Dray for crash-lash");
            if(!Find("soil",0,out double x,out double z)) throw new InvalidOperationException("No soil site");
            yield return Drop(e,x,z,4,0,86,0);
            e.Trike.Return();
            e.Drover.Return();
            IEnumerator Face()
            {
                Call(e,"SetStation",Expedition.Station.Walking);
                var at=e.Trike.Root.position;
                Put(e,new Vector3(at.x+1.5f,.05f,at.z),-90,35);
                yield return Wait(.6f);
            }
            int Straps() => e.Pack.Store.Holds(Inventory.Tool.Strap);
            e.Pack.Store.Add(Inventory.Tool.Strap,Inventory.BeltSize);
            yield return Face();
            Judge(e.Prompt.Contains("R   Connect") && e.Prompt.Contains("L   Lash down"),$"hose and strap have a key each, prompt '{e.Prompt}'");
            yield return Tap(Key.L);
            yield return Wait(.3f);
            Judge(e.Trike.Lashed && !e.Trike.Servicing && !e.Drover.Lashed && e.Prompt.Contains("Undo the strap"),$"L lashes the trike, prompt '{e.Prompt}'");
            var suit=e.suit.gameObject;
            bool visible=suit.activeSelf;
            suit.SetActive(false);
            try
            {
                yield return shoot("crash-lash-ride",new Vector3(.95f,1.6f,.4f),new Vector3(-.95f,.4f,2.7f),Vector3.up,60);
                Judge(Straps()==0,"the trike has the strap");
                e.Drover.Lashed=true;
                yield return Wait(.2f);
                yield return shoot("crash-lash-ride-drover",new Vector3(1.1f,1.6f,-6.2f),new Vector3(-1.1f,.3f,-3.9f),Vector3.up,60);
            }
            finally
            {
                e.Drover.Lashed=false;
                suit.SetActive(visible);
            }
            yield return Wait(.2f);
            Judge(Straps()==1 && e.Pack.Store.Take(Inventory.Tool.Strap),"the strap of the Drover comes back");

            var portrait=Journey.Portrait(e);
            OceanWorld.TryLand(x,z,out float deck,out _);
            portrait.Port=new Mooring { World=0, East=x, North=z, Deck=deck, Pose=e.Rotation };
            string text=JsonUtility.ToJson(portrait);
            var record=JsonUtility.FromJson<JourneyRecord>(text);
            Judge(record.Valid() && record.Trike.Lashed && !record.Drover.Lashed,"the save holds the straps");
            string old=text.Replace("\"Lashed\":true,","").Replace("\"Lashed\":false,","");
            var before=JsonUtility.FromJson<JourneyRecord>(old);
            Judge(!old.Contains("Lashed") && before.Valid() && before.Trike.Parked && !before.Trike.Lashed,"a save without the word is valid and unlashed");
            before.Trike.Restore(e.Trike,300);
            Judge(e.Trike.Docked && !e.Trike.Lashed,"and leaves the trike loose");
            record.Trike.Restore(e.Trike,300);
            Judge(e.Trike.Lashed,"the trike is lashed after loading");

            var held=(e.Trike.Root.position,e.Trike.Root.rotation);
            Call(e,"SetStation",Expedition.Station.Helm);
            typeof(Expedition).GetProperty("RampRequested").SetValue(e,true);
            var nose=Quaternion.Euler(-52,0,0);
            for(float t=0;t<8 && !e.Drover.Gone;t+=Time.deltaTime)
            {
                e.Local.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,deck+300,Vector3.zero);
                e.StopTurn(nose);
                e.CargoRamp.Pose(1,0);
                yield return null;
            }
            Judge(e.Drover.Gone,"the loose Drover slides out of the stern");
            Judge(!e.Trike.Gone && e.Trike.Lashed && held==(e.Trike.Root.position,e.Trike.Root.rotation),$"the lashed trike stays at {e.Trike.Root.position:F3}");
            yield return Drop(e,x,z,4,0,86,0);
            Judge(e.Trike.Lashed,"and through the landing");
            yield return Face();
            string offer=e.Prompt;
            yield return Tap(Key.F);
            yield return Wait(.3f);
            Judge(e.Trike.Riding && !e.Trike.Lashed && Straps()==1,$"one press of F mounts it and undoes the straps, prompt '{offer}'");
        }

        static void Keys(params Key[] down)
        {
            InputSystem.QueueStateEvent(Keyboard.current,new KeyboardState(down));
            InputSystem.Update();
        }

        static IEnumerator Tap(Key key)
        {
            // Input is stepped by hand, so a key counts as new until the next step.
            Keys(key);
            yield return null;
            Keys();
            yield return null;
        }

        // A bank that a ship cannot stand on, and a beach with the sea ahead.
        static bool FindEdge(string ground,out double x,out double z)
        {
            OceanWorld.World=0;
            x=z=0;
            for(int i=0;i<200000;i++)
            {
                uint h=OceanWorld.SiteSeed(0,5119,i);
                x=((int)(h&32767)-16384)*4;
                z=((int)((h>>16)&32767)-16384)*4;
                if(!OceanWorld.TryLand(x,z,out float deck,out var up)) continue;
                if(ground=="coast")
                {
                    if(deck>6 || !OceanWorld.TryLand(x,z-40,out _,out _) || OceanWorld.Height(x,z+18)>-1.5f) continue;
                    return true;
                }
                if(deck<9 || deck>120 || up.y is >.88f or <.78f || !OceanWorld.TryLand(x,z+25,out _,out var far) || far.y is >.90f or <.76f ||
                    !OceanWorld.TryLand(x,z-25,out _,out var near) || near.y is >.90f or <.76f || GroundMatter.Bedrock(0,x,z,deck,up)>.3f) continue;
                return true;
            }
            return false;
        }

        // Two rooms beside the place where the ship comes down.
        static HomeSite Settlement(Expedition e)
        {
            const BindingFlags any=BindingFlags.Static|BindingFlags.NonPublic;
            typeof(HomeViews).GetField("game",any).SetValue(null,e);
            e.Home.Ledger.Provision(0,50000);
            var anchor=typeof(HomeViews).GetMethod("Find",any).Invoke(null,new object[]{2,1,1.6f,0f,0f,11f,17f,false,0});
            var with=new object[]{null,anchor,0,1,0,0,null,true,0};
            typeof(HomeViews).GetMethod("Room",any).Invoke(null,with);
            return (HomeSite)with[0];
        }

        static IEnumerator Drop(Expedition e,double x,double z,float speed,float pitch,float path,float roll)
        {
            e.damage.Service();
            Call(e,"SetStation",Expedition.Station.Helm);
            typeof(Expedition).GetProperty("GearDown").SetValue(e,false);
            if(e.EngineOn) e.HelmAction("Engine");
            float a=path*Mathf.Deg2Rad;
            var velocity=new Vector3(0,-speed*Mathf.Sin(a),speed*Mathf.Cos(a));
            OceanWorld.TryLand(x,z,out float deck,out _);
            float height=Mathf.Max(24,-velocity.y*.45f),lead=velocity.z*height/-velocity.y;
            void Enter(Vector3 v)
            {
                e.Local.ManualEntry(x/OceanWorld.Radius,(z-lead)/OceanWorld.Radius,deck+height,v);
                e.StopTurn(Quaternion.Euler(pitch,0,roll));
            }
            Enter(Vector3.zero);
            for(int i=0;i<60;i++) e.weather.Simulate(e,.0001f);
            for(int i=0;i<20;i++) yield return null;
            Enter(velocity);
            e.weather.DebugPanel.Set(e,WeatherPreset.Clear);
            yield return Rest(e);
        }

        // Corners of the ground that reach into the cabin, where they would push the crew
        // about. A steep wall may leave the odd splinter just inside the plates.
        static int Soiled(Expedition e,out string where)
        {
            int found=0;
            where="";
            foreach(var ground in UnityEngine.Object.FindObjectsByType<MeshCollider>())
            {
                if(ground.name!="Ocean island" || !ground.sharedMesh || (ground.bounds.center-Vector3.up).magnitude>ground.bounds.extents.magnitude+30) continue;
                var frame=ground.transform.localToWorldMatrix;
                var points=ground.sharedMesh.vertices;
                foreach(int i in ground.sharedMesh.triangles)
                {
                    var p=frame.MultiplyPoint3x4(points[i]);
                    if(p.y is <.1f or >1.9f || !HullForm.Current.Inside(p,.45f)) continue;
                    // A drill room is open to the ground, and what lies in it belongs there. The cut
                    // edge of that ground ends in the metal of the bulkheads, a few centimetres on.
                    if(e.Hull.Walls!=null && Array.Exists(e.Hull.Walls.Yards,yard=>yard.SqrDistance(p)<.05f*.05f)) continue;
                    if(found++%400==0 && where.Length<160) where+=$" {p:F2}";
                }
            }
            return found;
        }

        // A tile that was dug up and then lent to intact ground elsewhere must not
        // keep the numbers that move its corners. ImpactPatch.Upload puts
        // material and signed cut depth in TEXCOORD2. TEXCOORD3 drives motion
        // in Basalt, with two signed slopes, remaining height and start time.
        static void Lent(string label)
        {
            // Lean takes the difference of two heights at least a metre apart.
            const float maxHeight=60, maxSlope=2*maxHeight;
            int tiles=0,ragged=0;
            float most=0;
            var late=new System.Collections.Generic.List<Vector4>();
            foreach(var shape in UnityEngine.Object.FindObjectsByType<MeshFilter>())
            {
                var mesh=shape.sharedMesh;
                if(shape.name!="Ocean island" || !mesh || !mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord3)) continue;
                mesh.GetUVs(3,late);
                tiles++;
                bool bad=false;
                foreach(var v in late)
                {
                    bad|=!(Mathf.Abs(v.x)<maxSlope && Mathf.Abs(v.y)<maxSlope &&
                           Mathf.Abs(v.z)<maxHeight && v.w>=0 && v.w<=Time.time+.2f);
                    if(float.IsFinite(v.z)) most=Mathf.Max(most,Mathf.Abs(v.z));
                }
                if(bad) ragged++;
            }
            Judge(ragged==0,$"{label} {ragged} of {tiles} tiles with a moving surface hold nonsense, at most {most:G3} m");
        }

        static float Under(Expedition e)
        {
            var p=e.Rotation*e.transform.position;
            return OceanWorld.TryFloor(e.Latitude*OceanWorld.Radius+p.x,e.SurfaceAngle*OceanWorld.Radius+p.z,out float y) ? p.y+e.Local.Position.y-y : float.NaN;
        }

        static void Put(Expedition e,Vector3 feet,float yaw,float pitch)
        {
            var motor=e.GetComponent<CharacterController>();
            motor.enabled=false;
            e.transform.position=feet;
            typeof(Expedition).GetField("yaw",Hidden).SetValue(e,yaw);
            typeof(Expedition).GetField("pitch",Hidden).SetValue(e,pitch);
            e.Feet.Reset();
            motor.enabled=true;
            Physics.SyncTransforms();
        }

        // Down the hold and over the end of the ramp with W, whatever lies there.
        static IEnumerator Stroll(Expedition e,Camera shoot,string label,bool quiet)
        {
            Call(e,"SetStation",Expedition.Station.Walking);
            if(!e.RampRequested) e.ToggleCargoRamp();
            yield return Wait(9);
            Put(e,new Vector3(.4f,1.15f,e.CargoRamp.Sill.z+5)-(e.Feet.GravityWalk ? Quaternion.Inverse(e.Rotation)*Vector3.up : Vector3.up),180,8);
            yield return Wait(1);
            yield return null;
            var eyes=e.eyes.transform;
            var (look,at)=(eyes.rotation,eyes.position);
            float turn=0,step=0,below=0;
            string when="";
            bool left=false, gravity=e.Feet.GravityWalk;
            int changes=0, buriedEyes=0;
            Keys(Key.W);
            for(float until=Time.time+7;Time.time<until;)
            {
                yield return null;
                if(gravity!=e.Feet.GravityWalk) { gravity=!gravity; changes++; }
                if(e.Local.Embedded && e.Hull.Walls.Outside(eyes.position))
                {
                    var p=e.Rotation*eyes.position;
                    double x=e.Latitude*OceanWorld.Radius+p.x, z=e.SurfaceAngle*OceanWorld.Radius+p.z;
                    float y=e.Local.Position.y+p.y;
                    if(OceanWorld.TryFloor(x,z,out var bed) && y<bed && GroundLedger.Gap(x,y,z) is not >0) buriedEyes++;
                }
                float swing=Quaternion.Angle(look,eyes.rotation);
                if(swing>turn) (turn,when)=(swing,$"at {e.transform.position:F1}, {7-until+Time.time:F1} s, unsteady {e.Feet.Unsteady:F2}, gravity {e.Feet.GravityWalk}");
                step=Mathf.Max(step,Vector3.Distance(at,eyes.position));
                (look,at)=(eyes.rotation,eyes.position);
                if(e.Outside && !left)
                {
                    left=true;
                    if(!quiet) yield return shoot(label+"-ramp",eyes.position,eyes.position+eyes.forward,eyes.up,64);
                    (look,at)=(eyes.rotation,eyes.position);
                }
                if(e.Outside && Under(e) is < 0 and float deep) below=Mathf.Min(below,deep);
            }
            Keys();
            yield return Wait(1);
            Judge(buriedEyes==0 && changes<=1,$"{label} straight walk out over the ramp: {changes} changes of down and {buriedEyes} frames under soil");
            Judge(turn<12 && step<.6f && below>-.35f,$"{label} ramp: view turns at most {turn:F1} degrees and moves {step*100:F0} cm in a frame, {(e.Outside ? "outside" : "aboard")} at {e.transform.position:F1}, grounded {e.Feet.Grounded}, feet {Under(e):F2} m over the ground and never lower than {below:F2}, ramp blocked {e.RampBlocked}, most {when}");
            if(!quiet) yield return shoot(label+"-strolled",eyes.position,eyes.position+eyes.forward,eyes.up,64);
            Put(e,Kestrel.Spawn,0,4);
            if(e.RampRequested) e.ToggleCargoRamp();
            yield return Wait(3);
        }

        // Look at the hatch and press E until the pilot is through, both ways.
        static IEnumerator Through(Expedition e,Camera shoot,string label,bool quiet)
        {
            Call(e,"SetStation",Expedition.Station.Walking);
            yield return Wait(.5f);
            // In a ship that lies on its back or its side he stands on what is below.
            Put(e,Door(e,1.3f,1.15f)-(e.Feet.GravityWalk ? Quaternion.Inverse(e.Rotation)*Vector3.up : Vector3.up),90*e.Hull.Entry.Out,4);
            var eyes=e.eyes.transform;
            yield return Wait(1);
            void Aim(Vector3 at)
            {
                var way=Quaternion.Inverse(e.Feet.Facing(0))*(at-e.eyes.transform.position).normalized;
                typeof(Expedition).GetField("yaw",Hidden).SetValue(e,Mathf.Atan2(way.x,way.z)*Mathf.Rad2Deg);
                typeof(Expedition).GetField("pitch",Hidden).SetValue(e,-Mathf.Asin(way.y)*Mathf.Rad2Deg);
            }
            foreach(bool out_ in new[]{true,false})
            {
                string said="";
                int presses=0;
                for(;presses<6 && e.Outside!=out_;presses++)
                {
                    if(out_) Aim(Door(e,2.5f,1.1f));
                    yield return Wait(.3f);
                    said+=$" [{e.Prompt}]";
                    if(e.Prompt.Length==0)
                    {
                        foreach(var near in Physics.OverlapSphere(eyes.position,1.2f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) said+=" "+near.name;
                        Physics.Raycast(eyes.position,eyes.forward,out var hit,3);
                        said+=$" | {e.transform.position:F2} sees {(hit.collider ? hit.collider.name : "nothing")} at {hit.distance:F2}";
                    }
                    yield return Tap(Key.E);
                    yield return Wait(.2f);
                    for(int i=0;i<300 && e.ChangingSeat;i++) yield return null;
                    if(e.Message.Length>0) said+=$" ({e.Message})";
                    if(out_ && e.HatchCover>.25f) yield return Hose(e,12,()=>e.Outside || e.HatchCover<=.25f);
                }
                var stood=e.transform.position;
                float steep=OceanWorld.TryLand(e.Latitude*OceanWorld.Radius+(e.Rotation*stood).x,e.SurfaceAngle*OceanWorld.Radius+(e.Rotation*stood).z,out _,out var normal) ? normal.y : 0;
                yield return Wait(1.2f);
                float over=Under(e);
                said+=$", set down at {stood:F1} on a slope of {steep:F2}";
                Judge(e.Outside==out_ && e.Feet.Grounded && (!out_ || over is >-.3f and <3),
                    $"{label} hatch {(out_ ? "out" : "in")}: {presses} presses, at {e.transform.position:F1}, grounded {e.Feet.Grounded}, {over:F2} m over the ground, cover {e.HatchCover:F2}, read{said}");
                if(!quiet) yield return shoot($"{label}-{(out_ ? "outside" : "aboard")}",eyes.position,
                    out_ ? e.weather.transform.TransformPoint(Door(e,3f,1f)) : eyes.position+eyes.forward,eyes.up,64);
                if(e.Outside!=out_) { Put(e,Kestrel.Spawn,0,4); yield break; }
                if(!out_) yield break;
                // Away from the hull on his own feet.
                stood=e.transform.position;
                Keys(Key.W);
                yield return Wait(3);
                Keys();
                Judge((e.transform.position-stood).magnitude>1.5f,$"{label} walks {(e.transform.position-stood).magnitude:F1} m away from the hatch");
                var motor=e.GetComponent<CharacterController>();
                Put(e,stood,0,4);
                motor.enabled=!e.Feet.GravityWalk;
            }
        }

        static void Mouse(bool down)
        {
            var state=new MouseState { position=new Vector2(Screen.width,Screen.height)*.5f };
            InputSystem.QueueStateEvent(UnityEngine.InputSystem.Mouse.current,down ? state.WithButton(MouseButton.Left) : state);
            InputSystem.Update();
        }

        static void Toward(Expedition e,Vector3 at)
        {
            var way=Quaternion.Inverse(e.Feet.Facing(0))*(at-e.eyes.transform.position).normalized;
            typeof(Expedition).GetField("yaw",Hidden).SetValue(e,Mathf.Atan2(way.x,way.z)*Mathf.Rad2Deg);
            typeof(Expedition).GetField("pitch",Hidden).SetValue(e,Mathf.Clamp(-Mathf.Asin(way.y)*Mathf.Rad2Deg,-45,45));
        }

        // The tool in hand, the button held and W, out through the doorway and up.
        static IEnumerator Hose(Expedition e,float limit,Func<bool> done)
        {
            // Digging is a mode of the multi-tool. A pilot may have it in the pack.
            var slots=e.Pack.Store.Slots;
            int key=Array.FindIndex(slots,0,Inventory.BeltSize,s=>s.Item==Inventory.Tool.Grip);
            if(key<0) slots[key=6]=ItemStack.Of(Inventory.Tool.Grip);
            slots[key].Mode=GripMode.Dig;
            if(e.Pack.Function!=Inventory.Tool.Mover) yield return Tap(Key.Digit1+key);
            yield return Wait(.5f);
            // Held up by the hull he turns aside, first a little and then more, as anybody would.
            var stood=e.transform.position;
            float moved=Time.time;
            int turns=0;
            for(float until=Time.time+limit;Time.time<until && !done();)
            {
                if((e.transform.position-stood).magnitude>.5f) { stood=e.transform.position; moved=Time.time; }
                else if(Time.time-moved>2) { turns++; moved=Time.time; }
                var up=Quaternion.Inverse(e.Rotation)*Vector3.up;
                var away=Vector3.ProjectOnPlane(e.Hull.Side.Out,up).normalized;
                // Through the frame first, then up to the open.
                away=Quaternion.AngleAxis((turns+1)/2*(turns%2==0 ? -40 : 40),up)*away;
                Toward(e,e.Outside ? e.eyes.transform.position+3*away+1.3f*up : Door(e,e.Hull.Side.Sill.x*e.Hull.Entry.Out+1.2f,1.15f));
                Keys(Key.W);
                Mouse(true);
                yield return null;
            }
            Mouse(false);
            Keys();
            yield return null;
        }

        // The aisle from here to there, as somebody sees it who looks round the furniture. Down is
        // the deck's aboard, however the wreck lies. The inner door counts as open.
        static List<Vector3> Aisle(Expedition e,Vector3 to,float radius,out Vector3 nearest)
        {
            const float Cell=.12f, Rise=.27f;
            var motor=e.GetComponent<CharacterController>();
            var leaves=(BoxCollider[])typeof(EngineeringDoor).GetField("leaves",Hidden).GetValue(e.Bay.Door);
            var hits=new RaycastHit[16];
            var beside=new Collider[24];
            bool Real(Collider c) => c!=motor && !GroundBed.Terrain(c) && Array.IndexOf(leaves,c)<0;
            bool Stand(Vector3 near,out Vector3 feet)
            {
                feet=near;
                int n=Physics.SphereCastNonAlloc(near+Vector3.up*(radius+Rise),radius,Vector3.down,hits,2*Rise,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                float least=float.MaxValue;
                for(int i=0;i<n;i++) if(hits[i].distance>0 && hits[i].distance<least && Real(hits[i].collider)) least=hits[i].distance;
                if(least==float.MaxValue) return false;
                feet.y=near.y+Rise-least+.01f;
                n=Physics.OverlapCapsuleNonAlloc(feet+Vector3.up*(radius+.01f),feet+Vector3.up*(e.Feet.StandingHeight-radius),radius,beside,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int i=0;i<n;i++) if(Real(beside[i])) return false;
                return true;
            }
            var start=e.transform.position;
            var from=new Dictionary<Vector3Int,(Vector3Int back,Vector3 feet)>();
            var open=new Queue<Vector3Int>();
            Vector3Int Key(int x,int z,float y) => new(x,Mathf.RoundToInt(y/.6f),z);
            var first=Key(0,0,start.y);
            from[first]=(first,start);
            open.Enqueue(first);
            var best=first;
            float close=(start-to).magnitude;
            while(open.Count>0 && close>.2f)
            {
                var at=open.Dequeue();
                for(int k=0;k<8;k++)
                {
                    // Straight ways first, then across the corner.
                    int turn=k<4 ? 2*k : 2*k-7;
                    int dx=turn is 1 or 2 or 3 ? 1 : turn is 5 or 6 or 7 ? -1 : 0, dz=turn is 7 or 0 or 1 ? 1 : turn is 3 or 4 or 5 ? -1 : 0;
                    var near=new Vector3(start.x+Cell*(at.x+dx),from[at].feet.y,start.z+Cell*(at.z+dz));
                    if(e.Hull.Walls.Outside(near) || !Stand(near,out var feet)) continue;
                    var key=Key(at.x+dx,at.z+dz,feet.y);
                    if(from.ContainsKey(key)) continue;
                    from[key]=(at,feet);
                    open.Enqueue(key);
                    if((feet-to).magnitude<close) (close,best)=((feet-to).magnitude,key);
                }
            }
            nearest=from[best].feet;
            var way=new List<Vector3>();
            for(var at=best;at!=first;at=from[at].back) way.Add(from[at].feet);
            way.Reverse();
            return way;
        }

        // W along that aisle, and E at the inner door when it is shut in front of him.
        static IEnumerator Along(Expedition e,Vector3 to,float near,string label)
        {
            void Look(Vector3 at)
            {
                var way=Quaternion.Inverse(e.Feet.Facing(0))*(at-e.transform.position);
                typeof(Expedition).GetField("yaw",Hidden).SetValue(e,Mathf.Atan2(way.x,way.z)*Mathf.Rad2Deg);
                typeof(Expedition).GetField("pitch",Hidden).SetValue(e,8f);
            }
            var leaves=(BoxCollider[])typeof(EngineeringDoor).GetField("leaves",Hidden).GetValue(e.Bay.Door);
            for(int round=0;round<6 && (e.transform.position-to).magnitude>near;round++)
            {
                List<Vector3> way=null;
                var nearest=Vector3.zero;
                foreach(float radius in new[]{.36f,.31f})
                {
                    way=Aisle(e,to,radius,out nearest);
                    if((nearest-to).magnitude<=near) break;
                }
                Debug.Log(FormattableString.Invariant($"LOOK {label} aisle from {e.transform.position:F2} to {to:F2}: {way.Count} places, ends at {nearest:F2}, deck down {!e.Feet.GravityWalk}"));
                int next=0;
                var stood=e.transform.position;
                float moved=Time.time;
                while(next<way.Count && Time.time-moved<1.2f && (e.transform.position-to).magnitude>near)
                {
                    var here=e.transform.position;
                    while(next<way.Count && Vector3.ProjectOnPlane(way[next]-here,Vector3.up).magnitude<(next==way.Count-1 ? .08f : .3f)) next++;
                    if(next==way.Count) break;
                    Look(way[next]);
                    Keys(Key.W);
                    yield return null;
                    if((e.transform.position-stood).magnitude>.15f) { stood=e.transform.position; moved=Time.time; }
                    var leaf=leaves[0];
                    if(e.Bay.Door.Open || !leaf || (leaf.bounds.ClosestPoint(here+Vector3.up)-here-Vector3.up).magnitude>.75f) continue;
                    // The rest of the way has to lead through it.
                    if(!way.GetRange(next,way.Count-next).Exists(p=>e.Bay.Door.Blocked(p))) continue;
                    Keys();
                    Toward(e,leaf.bounds.center);
                    yield return null;
                    yield return null;
                    Debug.Log($"LOOK {label} at the inner door, says '{e.Prompt}'");
                    if(!e.Prompt.Contains("Open ")) break;
                    yield return Tap(Key.E);
                    for(float until=Time.time+3;Time.time<until && e.Bay.Door.Aperture<.99f;) yield return null;
                    moved=Time.time;
                }
                Keys();
                yield return Wait(.3f);
                if((e.transform.position-to).magnitude<=near) break;
                string held="";
                foreach(var c in Physics.OverlapCapsule(e.transform.position+Vector3.up*.45f,e.transform.position+Vector3.up*1.4f,.42f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    if(c is not CharacterController) held+=" "+c.name;
                Debug.Log(FormattableString.Invariant($"LOOK {label} held up at {e.transform.position:F2}, place {next} of {way.Count}, beside{held}, says '{e.Prompt}'"));
            }
        }

        // From the helm out through the buried crew door, and back to the helm.
        static IEnumerator Doorway(Expedition e,Camera shoot,string label,bool quiet)
        {
            var eyes=e.eyes.transform;
            int soil=0,hull=0,frames=0;
            string worst="";
            bool watching=true;
            var beside=new Collider[16];
            // The collider of the door stands in the doorway until the leaf is all but gone,
            // so the leaf he sees is what counts. Kestrel's front edge hangs beside the leaf.
            var leaf=new List<Renderer>();
            if(e.hatch) leaf.AddRange(e.hatch.GetComponentsInChildren<Renderer>());
            if(e.Hull==ShipType.Kestrel) leaf.AddRange(GameObject.Find("Leading stile").GetComponentsInChildren<Renderer>());
            float closest=float.PositiveInfinity;
            IEnumerator Watch()
            {
                while(watching)
                {
                    yield return new WaitForEndOfFrame();
                    frames++;
                    var p=e.Rotation*eyes.position;
                    double x=e.Latitude*OceanWorld.Radius+p.x, z=e.SurfaceAngle*OceanWorld.Radius+p.z;
                    float y=e.Local.Position.y+p.y;
                    bool under=e.Hull.Walls.Outside(eyes.position) && OceanWorld.TryFloor(x,z,out var bed) && y<bed && GroundLedger.Gap(x,y,z) is not >0;
                    string plate=null;
                    int n=Physics.OverlapSphereNonAlloc(eyes.position,.03f,beside,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                    for(int i=0;i<n;i++) if(beside[i] is not CharacterController && !(beside[i]==e.seal && leaf.Count>0) && !GroundBed.Terrain(beside[i]) && !beside[i].transform.IsChildOf(e.transform)) plate=beside[i].name;
                    float gap=float.PositiveInfinity;
                    foreach(var r in leaf) if(r && r.enabled && r.gameObject.activeInHierarchy) gap=Mathf.Min(gap,Mathf.Sqrt(r.bounds.SqrDistance(eyes.position)));
                    if(e.ChangingSeat) closest=Mathf.Min(closest,gap);
                    if(gap<.03f) plate??="Door leaf";
                    if(under) soil++;
                    if(plate!=null) hull++;
                    if((under || plate!=null) && worst.Length<400) worst+=FormattableString.Invariant($" {(under ? "soil" : plate)} {eyes.position:F2} body {e.transform.position:F2} door {e.HatchAperture:F2} {(e.HatchRequested ? "opening" : "closing")} {(e.ChangingSeat ? "climbing" : "walking")} frame {1000*Time.deltaTime:F0} ms;");
                }
            }
            var watch=e.StartCoroutine(Watch());
            string Now() => FormattableString.Invariant($"at {e.transform.position:F1}, outside {e.Outside}, up {(e.Rotation*Vector3.up).y:F2}, cover {e.HatchCover:F2}, door {e.HatchAperture:F2}, feet {Under(e):F2}, says '{e.Prompt}' '{e.Message}'");
            IEnumerator Go(Vector3 to,float near,float limit)
            {
                for(float until=Time.time+limit;Time.time<until && (e.transform.position-to).magnitude>near;)
                {
                    Toward(e,to+1.1f*Vector3.up);
                    Keys(Key.W);
                    yield return null;
                }
                Keys();
                yield return Wait(.3f);
            }
            IEnumerator Use(Predicate<string> offer,int most)
            {
                for(int i=0;i<most && !offer(e.Prompt);i++) yield return null;
                if(!offer(e.Prompt)) yield break;
                yield return Tap(Key.E);
                for(int i=0;i<300 && e.ChangingSeat;i++) yield return null;
                yield return Wait(.4f);
            }
            var chair=e.transform.position;
            yield return Tap(Key.F);
            yield return Wait(1);
            Judge(e.Seat==Expedition.Station.Walking,$"{label} stands up from the helm, {Now()}");
            if(e.Seat!=Expedition.Station.Walking) { watching=false; yield break; }
            var stand=e.transform.position;
            var inside=Door(e,1.1f,.04f);
            yield return Along(e,inside,.5f,label);
            bool walked=(e.transform.position-inside).magnitude<.8f;
            Judge(walked,$"{label} walked from the helm to the door, {Now()}");
            // The rest is still worth a look.
            if(!walked) { watching=false; Put(e,inside+.3f*(Quaternion.Inverse(e.Rotation)*Vector3.up),90*e.Hull.Entry.Out,4); yield return Wait(.6f); watching=true; watch=e.StartCoroutine(Watch()); }
            float before=e.HatchCover;
            Toward(e,Door(e,2.5f,1.1f));
            yield return Wait(.3f);
            Debug.Log($"LOOK {label} at the door, {Now()}");
            if(before>.25f)
            {
                yield return Use(p=>p.Contains("Open side door"),30);
                yield return Wait(1.6f);
                Judge(e.HatchAperture>.9f && !e.Outside,$"{label} the door opens onto the earth, {Now()}");
                if(!quiet) yield return shoot(label+"-earth",eyes.position,eyes.position+eyes.forward,eyes.up,64);
            }
            int records=GroundLog.Order.Count;
            for(int round=0;round<4 && !(e.Outside && Under(e) is >-.4f);round++)
            {
                if(e.HatchCover>.25f || e.Outside) 
                {
                    var was=e.transform.position;
                    int had=GroundLog.Order.Count;
                    bool Way() => e.Prompt.Contains("Climb out") || e.Prompt.Contains("out through");
                    yield return Hose(e,e.Outside ? 14 : 6,()=>e.Outside ? Under(e) is >-.4f : e.HatchCover<=.25f || Way());
                    if(round>0 && !Way() && had==GroundLog.Order.Count && (e.transform.position-was).magnitude<.3f) break;
                }
                Debug.Log($"LOOK {label} dug, {GroundLog.Order.Count-records} records, {Now()}");
                if(!quiet && round==0) yield return shoot(label+"-dug",eyes.position,eyes.position+eyes.forward,eyes.up,64);
                if(e.Outside) continue;
                Toward(e,Door(e,e.Hull.Side.Sill.x*e.Hull.Entry.Out+1.2f,1.1f));
                yield return Wait(.2f);
                // W into the doorway may have begun the climb already.
                if(!e.ChangingSeat) yield return Use(p=>p.Contains("Climb out") || p.Contains("out through"),30);
                for(int i=0;i<300 && e.ChangingSeat;i++) yield return null;
                // No earth and no prompt: the door stands free, and he walks.
                if(!e.Outside && e.HatchCover<=.25f) yield return Go(Door(e,e.Hull.Side.Sill.x*e.Hull.Entry.Out+1.4f,0),.8f,5);
                Debug.Log($"LOOK {label} through the door, {Now()}");
            }
            yield return Wait(1);
            Judge(e.Outside && e.Feet.Grounded && Under(e) is >-.5f,$"{label} is out on the open ground, {Now()}");
            bool went=e.Outside;
            Judge(before<=.25f || GroundLog.Order.Count>records,$"{label} the tool dug {GroundLog.Order.Count-records} records, {before:F2} m lay there");
            if(!quiet) yield return shoot(label+"-outside",eyes.position,e.weather.transform.TransformPoint(Door(e,3f,1f)),eyes.up,64);
            for(int round=0;round<4 && e.Outside;round++)
            {
                if(!e.Prompt.Contains("Climb aboard")) yield return Go(Door(e,e.Hull.Side.Sill.x*e.Hull.Entry.Out+.4f,.1f),.7f,6);
                Toward(e,Door(e,1.5f,1.1f));
                yield return Wait(.2f);
                Debug.Log($"LOOK {label} before the door from outside, {Now()}");
                yield return Use(p=>p.Contains("Climb aboard") || p.Contains("in through") || p.Contains("Open side door"),10);
                if(e.Outside) yield return Go(inside,.7f,3);
            }
            Judge(went && !e.Outside,$"{label} is back aboard, {Now()}");
            Judge(went && (e.HatchCover<=.25f || !Physics.Raycast(Door(e,1.2f,1.1f),e.Hull.Side.Out,out var stop,2.6f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || !GroundBed.Terrain(stop.collider)),$"{label} the way he dug stays open");
            yield return Along(e,stand,.35f,label);
            bool back=(e.transform.position-stand).magnitude<.6f;
            Judge(back,$"{label} walked from the door to the helm, {Now()}");
            if(!back) { Put(e,stand,0,4); yield return Wait(.5f); }
            foreach(var c in UnityEngine.Object.FindObjectsByType<Collider>())
            {
                if(e.Seat==Expedition.Station.Helm) break;
                if(c.name!="Helm" || c.isTrigger) continue;
                Toward(e,c.bounds.center);
                yield return null;
                yield return null;
                if(e.Prompt.Contains("helm") && !e.Prompt.Contains("door")) yield return Use(p=>true,1);
            }
            for(int i=0;i<48 && e.Seat!=Expedition.Station.Helm;i++)
            {
                typeof(Expedition).GetField("yaw",Hidden).SetValue(e,(i%8-4)*14f);
                typeof(Expedition).GetField("pitch",Hidden).SetValue(e,10f+15*(i/8%3));
                yield return null;
                yield return null;
                // A shut door stands before the seat on some decks.
                if(e.Prompt.Contains("Open door to the helm")) { yield return Use(p=>true,1); yield return Wait(1.2f); yield return Go(chair,.8f,4); }
                else if(e.Prompt.Contains("helm") && !e.Prompt.Contains("door")) yield return Use(p=>true,1);
            }
            Judge(e.Seat==Expedition.Station.Helm,$"{label} is back at the helm, {Now()}");
            watching=false;
            e.StopCoroutine(watch);
            Judge(soil==0 && hull==0,$"{label} eye inside soil in {soil} and inside the hull in {hull} of {frames} frames, the door leaf {closest:F2} m away at the closest.{worst}");
        }

        // The journey as the disk would have it, put back into the same game.
        static void Reload(Expedition e,string label)
        {
            var port=new Mooring { World=OceanWorld.World,East=e.Latitude*OceanWorld.Radius,North=e.SurfaceAngle*OceanWorld.Radius,
                Deck=e.Local.Position.y,Pose=e.Rotation,Buried=e.Local.Embedded };
            typeof(Journey).GetField("port",Hidden|BindingFlags.Static).SetValue(null,port);
            var record=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(Journey.Portrait(e)));
            float share=e.Local.Buried,deck=e.Local.Position.y,solid=Solid(e,port.East,port.North);
            int strokes=ImpactField.Count;
            e.RestoreJourney(record);
            float now=Solid(e,port.East,port.North);
            Judge(e.Local.Embedded==port.Buried && Mathf.Abs(e.Local.Buried-share)<.03f && Mathf.Abs(e.Local.Position.y-deck)<.02f && ImpactField.Count==strokes && Mathf.Abs(now-solid)<8,
                $"{label} loaded: buried {share:P0} and now {e.Local.Buried:P0}, {e.Local.Position.y-deck:F2} m higher, strokes {strokes} and {ImpactField.Count}, solid {solid:F0} and {now:F0} m³");
        }

        // I, then Space or W, held until she hovers.
        static IEnumerator Free(Expedition e,Camera shoot,string label,Key key,bool cold,bool save,bool quiet,bool view)
        {
            double x=e.Latitude*OceanWorld.Radius,z=e.SurfaceAngle*OceanWorld.Radius;
            Call(e,"SetStation",Expedition.Station.Helm);
            e.damage.Patch();
            Judge(Soiled(e,out string there)<4,label+" no ground stands in the cabin before the pull"+there);
            float before=Solid(e,x,z),share=e.Local.Buried,whole=share*HullForm.Current.volume,ground=e.Local.Position.y+e.Local.SurfaceRise;
            if(!e.EngineOn) yield return Tap(Key.I);
            if(!e.EngineOn) { Judge(false,$"{label} the engine starts with I, hull {e.damage.Integrity:F0}%, power {e.Power.Live}, seat {e.Seat}, says '{e.Message}'"); yield break; }
            if(!cold) while(e.EngineSpool<1) yield return null;
            // crash-trial-stay-log-view-110. Project onto camera up so terrain
            // shortening the boom and the impact horizon cannot change the reading.
            var eye=e.eyes.transform;
            var chair=eye.localPosition;
            float Height() => Vector3.Dot(eye.position,eye.up)/Mathf.Cos(24*Mathf.Deg2Rad);
            if(view) yield return Tap(Key.V);
            float buriedHeight=Height();
            float start=Time.time,last=e.Local.Position.y,jump=0,slack=0,speed=0,hull=e.damage.Integrity;
            var redraw=e.gameObject.AddComponent<Redraw>();
            redraw.game=e;
            bool shot=quiet,held=true;
            string read="";
            Keys(key);
            while(e.Local.Embedded && Time.time-start<40)
            {
                yield return null;
                float rise=e.Local.Position.y-last;
                last=e.Local.Position.y;
                jump=Mathf.Max(jump,Mathf.Abs(rise));
                // ComeFree hands motion to Velocity and clears Breakout.
                if(e.Local.Embedded)
                {
                    slack=Mathf.Max(slack,speed-e.Local.Breakout);
                    speed=e.Local.Breakout;
                }
                if(Time.time-start>.6f && read=="") read=e.Stuck;
                if(!shot && e.Local.Buried<.55f*share)
                {
                    shot=true;
                    var turn=Quaternion.Inverse(e.Rotation);
                    float top=ground-e.Local.Position.y,at=Time.time;
                    yield return shoot(label+"-half",turn*(new Vector3(18,11,-19)+Vector3.up*top),turn*(new Vector3(0,2,0)+Vector3.up*top),turn*Vector3.up,58);
                    start+=Time.time-at;
                }
                if(save && held && e.Local.Buried<.6f*share)
                {
                    Keys();
                    held=false;
                    float at=Time.time;
                    while(e.Local.Active && Time.time-at<8) yield return null;
                    Reload(e,label);
                    yield return Wait(.5f);
                    if(!e.EngineOn) yield return Tap(Key.I);
                    if(!e.EngineOn) { Judge(false,$"{label} the engine starts again after loading, says '{e.Message}'"); yield break; }
                    while(e.EngineSpool<1) yield return null;
                    start+=Time.time-at;
                    (last,speed)=(e.Local.Position.y,0);
                    Keys(key);
                }
            }
            float took=Time.time-start;
            bool free=!e.Local.Embedded;
            float released=e.Local.SurfaceRise;
            float releaseSpeed=e.Local.Velocity.magnitude;
            yield return Wait(.6f);
            Keys();
            if(view)
            {
                yield return Wait(1.4f);
                float clearHeight=Height();
                Judge(free && e.Exterior && buriedHeight>1.1f && Mathf.Abs(clearHeight-1)<.05f &&
                    e.Local.SurfaceRise<=Mathf.Max(.001f,released*.01f),
                    $"{label} outside target {buriedHeight:F3} m buried, {clearHeight:F3} m clear, SurfaceRise {released:F3} m at release and {e.Local.SurfaceRise:F3} m two seconds later");
                yield return Tap(Key.V);
                Judge(!e.Exterior && Vector3.Distance(eye.localPosition,chair)<.01f,
                    $"{label} chair before {chair:F3}, after {eye.localPosition:F3}");
                UnityEngine.Object.Destroy(redraw);
                yield break;
            }
            yield return Wait(4);
            float after=Solid(e,x,z);
            Judge(free && e.Hovering && !e.Local.Embedded && Mathf.Abs(after-before)<Mathf.Max(25,.05f*whole) && jump<.45f && slack<.3f && e.damage.Integrity>=hull-1,
                $"{label} free {free} after {took:F1} s with {key}{(cold ? " and a cold engine" : "")}, earth {before:F0} m³ before and {after:F0} after a hull of {whole:F0} m³, longest step {jump*100:F0} cm, pull slackens {slack:F2} m/s, last pull {speed:F2} m/s, release {releaseSpeed:F2} m/s, hull {hull:F0}% and {e.damage.Integrity:F0}%, hovers {e.Hovering} at {e.PilotSpeed:F1} m/s, read '{read}'");
            UnityEngine.Object.Destroy(redraw);
            e.Local.ManualEntry((x+45)/OceanWorld.Radius,(z+10)/OceanWorld.Radius,Mathf.Max(e.Local.Position.y,ground)+9,Vector3.zero);
            yield return Wait(1);
            int lost=Leaks(e,x,z,14,out float off);
            Judge(lost==0,$"{label}: {lost} rays fall through the pit, the rest meet it within {off*100:F1} cm");
            Lent(label);
            if(quiet) yield break;
            var inverse=Quaternion.Inverse(e.Rotation);
            OceanWorld.TryFloor(x,z,out float floor);
            var pit=new Vector3((float)(x-e.Latitude*OceanWorld.Radius),floor-e.Local.Position.y,(float)(z-e.SurfaceAngle*OceanWorld.Radius));
            yield return shoot(label+"-pit",inverse*(pit+new Vector3(17,14,-13)),inverse*pit,inverse*Vector3.up,60);
            float wall=OceanWorld.TryFloor(x+5,z-5,out float side) ? side-floor : 0;
            yield return shoot(label+"-pit-in",inverse*(pit+new Vector3(5,wall+1.8f,-5)),inverse*pit,inverse*Vector3.up,72);
        }

        // What a second pilot sees who is parked beside: the same pull once more, with this
        // ship out of the way and another one going up along the recorded path.
        static IEnumerator Watched(Expedition e,Camera shoot,string label)
        {
            double x=e.Latitude*OceanWorld.Radius,z=e.SurfaceAngle*OceanWorld.Radius;
            string ground=GroundLog.Capture();
            var path=new System.Collections.Generic.List<(Vector3 at,Quaternion pose,Vector3 velocity,GroundStroke? stroke,bool left)>();
            float level=e.Local.Position.y;
            e.damage.Patch();
            Call(e,"SetStation",Expedition.Station.Helm);
            if(!e.EngineOn) e.HelmAction("Engine");
            while(e.EngineSpool<1) yield return null;
            Keys(Key.Space);
            for(float until=float.PositiveInfinity,start=Time.time;Time.time<until && Time.time-start<40;)
            {
                yield return null;
                if(!e.Local.Embedded && until>1e9f) until=Time.time+2.5f;
                GroundStroke? now=ImpactField.TryPress(OceanWorld.World,x,z,30,out var press) ? press : null;
                path.Add((new Vector3((float)(e.Latitude*OceanWorld.Radius-x),e.Local.Position.y-level,(float)(e.SurfaceAngle*OceanWorld.Radius-z)),e.Rotation,e.Local.Velocity,now,!now.HasValue));
            }
            Keys();
            GroundLog.Restore(ground);
            GroundStroke last=default;
            if(!ImpactField.TryPress(OceanWorld.World,x,z,30,out last)) { Debug.LogError(label+" has no hull in the ground"); yield break; }
            e.Local.ManualEntry((x-32)/OceanWorld.Radius,(z+4)/OceanWorld.Radius,level+e.Local.SurfaceRise+16,Vector3.zero);
            e.StopTurn(Quaternion.identity);
            var store=new GameObject("Peer model");
            var model=KestrelModel.Load(store.transform,Fleet.Active);
            KestrelDrives.BuildPorts(model,model.transform);
            store.SetActive(false);
            var redraw=e.gameObject.AddComponent<Redraw>();
            redraw.game=e;
            using(var other=new CrewShip(e,model))
            {
                int shown=0;
                for(int i=-40;i<path.Count;i++)
                {
                    var step=path[Mathf.Max(0,i)];
                    // Holds its place, whatever the wind does.
                    e.Local.ManualEntry((x-32)/OceanWorld.Radius,(z+4)/OceanWorld.Radius,level+16,Vector3.zero);
                    e.StopTurn(Quaternion.identity);
                    if(step.stroke is GroundStroke s && s.Opening && s.enter!=last.enter) { ImpactField.Lay(OceanWorld.World,s); last=s; }
                    else if(step.left && last.op==GroundStroke.Op.Press) { ImpactField.Lay(OceanWorld.World,last.Vacate(OceanWorld.World)); last=default; }
                    var at=step.at+new Vector3(32,-16,-4);
                    bool sunk=e.Local.Sunk(e.Rotation,HullForm.Current,at,step.pose);
                    if(sunk) HullForm.Current.ShowNeighbour(at,step.pose); else HullForm.HideNeighbour();
                    e.weather.Crash.Neighbour(e,HullForm.Current,at,step.pose,step.velocity,sunk,1/30f);
                    other.Show(at,step.pose,true,0,1,1/30f,lights:true);
                    yield return null;
                    if(i<0 || i<shown*path.Count/6) continue;
                    var place=at-step.at;
                    yield return shoot($"{label}-watched-{shown++}",place+new Vector3(-17,11,-20),place+new Vector3(0,3,0),Vector3.up,58);
                }
            }
            HullForm.HideNeighbour();
            UnityEngine.Object.Destroy(redraw);
            UnityEngine.Object.Destroy(store);
        }

        // Count the sites the repair survey shows, including breaches (which replace
        // the ordinary mark at the contact). A gasket is neither glass nor plate.
        static void Thirds(Expedition e,string name)
        {
            float fore=float.MinValue,aft=float.MaxValue;
            foreach(var face in HullForm.Current.skin)
            {
                fore=Mathf.Max(fore,face.point.z);
                aft=Mathf.Min(aft,face.point.z);
            }
            int Third(float z) => Mathf.Clamp((int)(3*(fore-z)/(fore-aft)),0,2);
            int[] dents=new int[3],tears=new int[3],glass=new int[3];
            foreach(var site in e.damage.SurveySites())
            {
                int i=Third(site.Point.z);
                switch(site.Label)
                {
                    case "Door dented": case "Plate dented": case "Plates buckled": case "Plates dished": dents[i]++; break;
                    case "Plates torn": tears[i]++; break;
                    case "Glass fracture": glass[i]++; break;
                }
            }
            foreach(var hole in e.damage.Leaks)
                if(!hole.Hatch) (hole.Pane==HullDamage.Pane.None ? tears : glass)[Third(hole.Point.z)]++;
            Debug.Log($"LOOK thirds {name} front/mid/stern dents {string.Join("/",dents)} tears {string.Join("/",tears)} glass {string.Join("/",glass)}");
        }

        static IEnumerator Trial(Expedition e,Camera shoot,Predicate<string> has,string label,float speed)
        {
            var (way,pitch,path,roll)=has("flat") ? ("flat",4f,20f,0f) : has("belly") ? ("belly",0,84,0) : has("side") ? ("side",0,90,90) : has("tail") ? ("tail",-70,80,0) : has("roll") ? ("roll",12,40,has("lee") ? -115 : 115) : ("nose",70,72,0);
            double x,z;
            string ground=has("slope") ? "slope" : has("coast") ? "coast" : has("sand") ? "sand" : has("dune") ? "dune" : has("snow") ? "snow" : has("rock") ? "rock" : "soil";
            ImpactField.Reset();
            if(ground is "slope" or "coast" ? !FindEdge(ground,out x,out z) : !Find(ground,ground switch { "sand"=>1,"dune"=>1,"snow"=>3,_=>0 },out x,out z))
            {
                Debug.LogError("No site for "+label);
                yield break;
            }
            HomeSite home=null;
            if(has("home"))
            {
                yield return Drop(e,x,z,11,0,86,0);
                ImpactField.Reset();
                home=Settlement(e);
            }
            bool quiet=has("log");
            for(int round=0;round<(has("again") ? 2 : 1);round++)
            {
                string name=round==0 ? label : label+"-again";
                yield return Drop(e,x,z,speed,pitch,path,roll);
                Tell(e,name);
                if(has("thirds"))
                {
                    Thirds(e,name);
                    if(!quiet)
                    {
                        // Lift the wreck clear of the pit to show both ends in daylight.
                        e.Local.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,OceanWorld.Height(x,z)+45,Vector3.zero);
                        e.StopTurn(Quaternion.identity);
                        yield return Wait(.4f);
                        yield return shoot(name+"-front",new Vector3(8,5,10),Vector3.up,Vector3.up,49);
                        yield return shoot(name+"-back",new Vector3(8,5,-11),Vector3.up,Vector3.up,49);
                    }
                    yield break;
                }
                Judge(float.IsFinite(e.Local.Position.y) && !e.Lost && (e.Local.Embedded || !e.Local.Active),name+" came to rest");
                int soiled=Soiled(e,out string where);
                Judge(soiled<4,$"{name} no ground stands in the cabin, {soiled} corners{where}, wreck {Wreck.Active}");
                if(!quiet)
                {
                    var turn=Quaternion.Inverse(e.Rotation);
                    float top=OceanWorld.TryFloor(e.Local.Latitude*OceanWorld.Radius,e.Local.Longitude*OceanWorld.Radius,out float y) ? y-e.Local.Position.y : 0;
                    yield return shoot(name+"-dust",turn*(new Vector3(-24,11,-22)+Vector3.up*top),turn*(new Vector3(0,1,0)+Vector3.up*top),turn*Vector3.up,56);
                    for(int i=0;i<900 && e.weather.Crash.DustCount>0;i++) e.weather.Crash.Tick(e,1f/20);
                    yield return shoot(name+"-rest",turn*(new Vector3(-24,11,-22)+Vector3.up*top),turn*(new Vector3(0,1,0)+Vector3.up*top),turn*Vector3.up,56);
                }
                if(has("door")) { yield return Doorway(e,shoot,name,quiet); yield break; }
                if(has("peer")) { yield return Watched(e,shoot,name); yield break; }
                if(home!=null)
                {
                    yield return Wait(2);
                    HomeLedger.Relief(home,HomeShape.Key(16,16,2,0),e.Home,out float low,out float high);
                    Debug.Log($"LOOK {name} home level {home.Anchor.Level:F2}, ground under it {low:F2} to {high:F2}, parts {home.Parts.Count}, unsettled {home.Unsettled}");
                    var turn=Quaternion.Inverse(e.Rotation);
                    var there=new Vector3((float)(home.Anchor.East-e.Latitude*OceanWorld.Radius),home.Anchor.Level-e.Local.Position.y+1.5f,(float)(home.Anchor.North-e.SurfaceAngle*OceanWorld.Radius));
                    var side=Vector3.Cross(Vector3.up,there).normalized;
                    var redraw=e.gameObject.AddComponent<Redraw>();
                    redraw.game=e;
                    if(!quiet) yield return shoot(name+"-home",turn*(there*1.25f+side*13+Vector3.up*4),turn*(there*.75f),turn*Vector3.up,64);
                    UnityEngine.Object.Destroy(redraw);
                }
                if(!has("stay"))
                {
                    if(e.CargoRamp!=null) yield return Stroll(e,shoot,name,quiet);
                    if(e.Local.Embedded) yield return Through(e,shoot,name,quiet);
                }
                if(e.Local.Embedded) yield return Free(e,shoot,name,round==0 ? Key.Space : Key.W,has("cold")!=(round==1),has("save"),quiet,has("view"));
                else if(has("view")) Judge(false,name+" needs a buried ship");
                else Debug.Log($"LOOK {name} lies free, nothing holds her");
                if(has("view")) yield break;
            }
            for(int k=1;k<=3;k++)
            {
                OceanWorld.TryLand(x+260*k,z,out float far,out _);
                e.Local.ManualEntry((x+260*k)/OceanWorld.Radius,z/OceanWorld.Radius,Mathf.Max(far,0)+30,Vector3.zero);
                yield return Wait(1.5f);
                Lent($"{label} {260*k} m away");
            }
        }
    }
}

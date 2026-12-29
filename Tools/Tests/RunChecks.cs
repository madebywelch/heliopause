using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;
using Pane=Heliopause.HullDamage.Pane;

namespace Heliopause
{
    [InitializeOnLoad, Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class RunChecks
    {
        const string Running = "Heliopause.FlightTests";
        static Keyboard keyboard;

        static RunChecks()
        {
            Application.logMessageReceived += (message, stack, type) =>
            {
                if (type is not (LogType.Error or LogType.Exception or LogType.Assert) ||
                    !SessionState.GetBool(Running, false)) return;

                Check(false, message + "\n" + stack);
            };
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running, false)) return;
                var game = Object.FindAnyObjectByType<Expedition>();
                game.StartCoroutine(Test(game));
            };
        }

        static void CheckShipAir()
        {
            const ShipAir.Room cabin=ShipAir.Room.Cabin, bay=ShipAir.Room.Engineering,
                cargo=ShipAir.Room.Cargo, wet=ShipAir.Room.WetRoom;
            var air=new ShipAir();
            var bad=air.Capture();
            bad.WetPressure=float.NaN;
            Check(!air.Restore(bad) && !air.Restore(default) && air.Pressure(wet)>101,
                "missing or malformed compartment data leaves the ship intact");
            bad=air.Capture();
            bad.CargoPressure=0;
            Check(!air.Restore(bad),"vacuum cannot carry a breathable reserve");
            var layout=ShipType.Sounder.Air;
            var small=ShipType.Surveyor.Air;
            Check(layout.At(new(-2,1,-3.2f))==wet && layout.At(new(0,1,-7))==bay &&
                layout.At(new(0,1,-12))==cargo && small.At(new(-1,1,-3.4f))==wet,
                "passengers and leaks use the physical bulkhead planes on both hull families");

            foreach(var hull in new[]{ShipType.Surveyor,ShipType.Kestrel,ShipType.Sounder})
            {
                var plan=hull.Air;
                float leaf=hull!=ShipType.Surveyor?-1.314f:-.745f;
                float partition=hull!=ShipType.Surveyor?-5.573f:-4.64f;
                Check(plan.At(new(leaf+.01f,1,-3.4f))==cabin && plan.At(new(leaf-.01f,1,-3.4f))==wet &&
                    plan.At(new(0,1,partition+.01f))==cabin && plan.At(new(0,1,partition-.01f))==bay &&
                    plan.Doors.Length==(hull==ShipType.Sounder?5:3),"pressure boundaries follow the cabin door leaves");
                var zones=new ShipAir();
                zones.Step(3,0,false,plan,hatch:1);
                Check(zones.Pressure(cabin)==0 && zones.Pressure(wet)>101 && zones.Pressure(bay)>101,
                    "a vented cabin leaves both closed compartments habitable");
                zones.Step(2,0,false,plan,wet:1);
                Check(zones.Pressure(cabin)>1 && zones.Pressure(wet)<20 && zones.Pressure(bay)>101,
                    "opening the washroom shares its air without venting isolated machinery");
            }
            air.Step(3,0,true,layout,ramp:1);
            Check(air.Exposed(cargo) && !air.Pumping(cargo) && air.Pressure(cargo)==0 && air.Oxygen(cargo)==0 &&
                air.Pumping(bay) && air.Pressure(bay)>101 && air.Oxygen(cabin)==100 && !air.Exposed(cabin),
                "an open ramp vents only the isolated hold in vacuum");
            var saved=air.Capture();
            air.Step(.3f,0,false,layout,cargo:.1f);
            float partial=air.Pressure(cargo);
            Check(air.Restore(saved) && air.Pressure(cargo)==0 && air.Exposed(cargo),"restore independent zones");
            air.Step(.3f,0,false,layout,cargo:1);
            Check(partial>0 && air.Pressure(cargo)>partial,"partly open bulkhead limits the rate of exchange");
            air.Step(4,0,false,layout,cargo:1);
            double share=layout.Volume(bay)/(double)(layout.Volume(cargo)+layout.Volume(bay));
            Check(Math.Abs(air.Pressure(bay)-share*101.3)<.001 && Math.Abs(air.Pressure(cargo)-share*101.3)<.001 &&
                Math.Abs(air.Oxygen(bay)-share*100)<.001 && Math.Abs(air.Oxygen(cargo)-share*100)<.001,
                "sealed compartments conserve pressure-volume and breathable gas when equalizing");
            air.Step(1,0,true,layout,ramp:1,cargo:1,engineering:1);
            Check(air.Exposed(bay) && air.Exposed(cabin) && !air.Pumping(cabin) && air.Pumping(wet) &&
                !air.Exposed(wet) && air.Oxygen(wet)==100,"wet room stays sealed across a fully vented corridor");
            air.Step(2,0,false,layout,hatch:1);
            air.Step(4,0,false,layout,wet:1);
            Check(air.Pressure(cabin)>1 && air.Oxygen(cabin)>1 && air.Pressure(wet)<10 &&
                Math.Abs(air.Pressure(cabin)-air.Pressure(wet))<.001,"wet room shares its air when opened");
            air.Step(30,0,true,layout);
            Check(air.Oxygen(cargo)==100 && air.Oxygen(cabin)==100 && air.Pressure(wet)>101,
                "sealed rooms recover independently under power");
            air.Reset(98,92);
            air.Step(3,98,false,small,ramp:1,cargo:1);
            Check(air.Pressure(bay)==98 && air.Oxygen(wet)==92 && !air.Exposed(bay),
                "legacy saves seed all rooms and hulls without a cargo ramp ignore its state");
        }

        // Walk from a vented compartment into a fresh one while the pumps run.
        // The visor may lift once. It used to lift, drop and lift again.
        static void CheckVisorAir()
        {
            const ShipAir.Room cabin=ShipAir.Room.Cabin, bay=ShipAir.Room.Engineering;
            foreach(var (name,sounder,vented,fresh) in new[]{("engineering",false,cabin,bay),("engineering",true,cabin,bay),
                ("washroom",false,cabin,ShipAir.Room.WetRoom),("cargo",true,ShipAir.Room.Cargo,bay)})
            {
                var plan=(sounder?ShipType.Sounder:ShipType.Kestrel).Air;
                int most=0;
                for(int wait=0;wait<=120;wait++)
                {
                    var air=new ShipAir();
                    air.Step(1.6f,60,false,plan,hatch:vented==cabin?1:0,ramp:vented==cabin?0:1);
                    bool suited=true;
                    int changes=0;
                    float door=0;
                    for(int i=0;i<900;i++)
                    {
                        // Open after the wait, step over the sill half a second
                        // later, shut it, and come back the same way.
                        float t=i/60f-wait*.1f;
                        door=Mathf.MoveTowards(door,t is >0 and <2.4f or >4 ? 1 : 0,1/(60*.78f));
                        float gap=Mathf.SmoothStep(0,1,door);
                        var (a,b,c)=name switch { "cargo"=>(0f,gap,0f), "washroom"=>(0f,0f,gap), _=>(gap,0f,0f) };
                        air.Step(1/60f,60,true,plan,engineering:a,cargo:b,wet:c);
                        var room=t is >.5f and <4.6f ? fresh : vented;
                        bool next=Expedition.NeedsSuit(air.Exposed(room),air.Settled(room,plan,a,b,c),air.Pressure(room),!suited);
                        if(next!=suited) changes++;
                        suited=next;
                    }
                    if(suited) throw new InvalidOperationException("The visor never lifted in a sealed cabin");
                    most=Math.Max(most,changes);
                }
                Check(most==1,$"{(sounder?"Sounder":"Kestrel")} visor lifts once however soon the {name} door opens after a venting");
            }
        }

        // Openings are measured from the hull. Sample rays through each one and
        // require the window over the landscape to contain them.
        static void CheckSightlines()
        {
            var full=Sightlines.Full(64,2.03f);
            Quaternion Yaw(float y,float x=0) => Quaternion.Euler(x,y,0);
            Sightlines.Window Look(Vector3 eye,Quaternion turn,Sightlines.Openings doors) => Sightlines.Look(eye,turn,full,doors);
            var shut=new Sightlines.Openings(ShipType.Sounder.Air,false,false,false,false);
            var open=new Sightlines.Openings(ShipType.Sounder.Air,true,true,true,true);
            Check(Look(new(0,1.67f,-7.4f),Yaw(180),shut).Empty && Look(new(0,1.67f,-13),Yaw(180),shut).Empty &&
                Look(new(0,1.67f,-13),Yaw(0),shut).Empty,
                "closed compartments hide the landscape");
            Check(!Look(new(0,1.67f,-13),Yaw(180),open).Empty && !Look(new(1.2f,1.67f,-4.1f),Yaw(90),shut).Empty &&
                !Look(new(0,1.67f,8.5f),Yaw(0),shut).Empty,"the ramp, the hatch pane and the windscreen show it");
            var glazing=new System.Collections.Generic.List<Vector3>();
            var hull=new GameObject("Glazing check").transform;
            foreach(var part in KestrelModel.Load(hull,ShipType.Kestrel).Parts)
                if(part.Material=="K / silica laminate") glazing.AddRange(part.Mesh.vertices);
            Object.DestroyImmediate(hull.gameObject);
            int seen=0;
            var random=new System.Random(41);
            float Between(float a,float b) => a+(b-a)*(float)random.NextDouble();
            for(int i=0;i<4000;i++)
            {
                var room=i%4;
                var eye=room switch
                {
                    0=>new Vector3(Between(-.6f,.6f),Between(1,1.8f),Between(-9.2f,-5.7f)),
                    1=>new Vector3(Between(-1.8f,1.8f),Between(1,1.8f),Between(-17,-10)),
                    2=>new Vector3(Between(-.8f,2.3f),Between(1,1.8f),Between(-5.4f,-1)),
                    _=>new Vector3(Between(-2.5f,2.5f),Between(1,1.8f),Between(0,9))
                };
                // Aim at glass or an open door, then check the straight line.
                Vector3 through;
                if(i%3==0) through=new(Between(-2,2),Between(0,2.5f),CargoRamp.Hinge.z);
                else if(i%3==1) through=new(KestrelWalk.Seal,Between(.1f,1.9f),KestrelWalk.Entrance+Between(-.6f,.6f));
                else through=glazing[random.Next(glazing.Count)];
                var ray=through-eye;
                bool Passes(float plane,float width,float height)
                {
                    float t=(plane-eye.z)/ray.z;
                    if(t is <=0 or >=1) return true;
                    var p=eye+ray*t;
                    return Mathf.Abs(p.x)<width && p.y>.05f && p.y<height;
                }
                if(!Passes(-5.573f,.80f,2) || !Passes(CargoDoor.Plane,.74f,2)) continue;
                var turn=Quaternion.LookRotation(ray)*Quaternion.Euler(Between(-25,25),Between(-40,40),0);
                var local=Quaternion.Inverse(turn)*ray;
                var at=new Vector2(local.x/local.z,local.y/local.z);
                if(Mathf.Abs(at.x)>full.High.x || Mathf.Abs(at.y)>full.High.y) continue;
                var window=Look(eye,turn,open);
                if(window.Empty || at.x<window.Low.x-.001f || at.x>window.High.x+.001f || at.y<window.Low.y-.001f || at.y>window.High.y+.001f)
                    throw new InvalidOperationException($"Hid the view from {eye:F2} through {through:F2}");
                var plants=Sightlines.Narrow(turn,window,full);
                if(!plants.Visible(ray*20,(ray*20).sqrMagnitude,.01f,0))
                    throw new InvalidOperationException($"Dropped a plant seen from {eye:F2} through {through:F2}");
                seen++;
            }
            Check(seen>1200,$"{seen} lines of sight through doors and glass stay inside the drawn window");
            // A crown that is out of sight may still shade what is in sight.
            var shade=Sightlines.Narrow(Quaternion.identity,Look(new(0,1.67f,-7.4f),Yaw(180),shut),full);
            var beside=new Vector3(6,0,10);
            Check(shade.Visible(beside,beside.sqrMagnitude,.01f,400) && !shade.Visible(beside,beside.sqrMagnitude,.01f,0),
                "plants keep their shadows when no opening shows them");
            Check(Sightlines.Daylit(ShipAir.Room.Cabin,shut) && !Sightlines.Daylit(ShipAir.Room.Engineering,shut) &&
                !Sightlines.Daylit(ShipAir.Room.Cargo,shut) && Sightlines.Daylit(ShipAir.Room.Engineering,open) &&
                Sightlines.Daylit(ShipAir.Room.Cargo,open),"only a sealed windowless room drops the land's shadows");
        }

        // Missing reflection weight is filled in by the open sky, which once put
        // grass on the engineering door by day and made it glow in the dark.
        static void CheckRoomImages()
        {
            foreach(bool sounder in new[]{false,true})
            {
                float least=1;
                Vector3 at=default;
                void Sample(Vector3 p)
                {
                    float share=RoomImages.Indoors(p,sounder);
                    if(share>=least) return;
                    least=share;
                    at=p;
                }
                // Every leaf through its whole travel, with its frame and sill.
                for(float x=-1.55f;x<=1.56f;x+=.05f)
                for(float y=0;y<=2.13f;y+=.071f)
                for(float z=-.32f;z<=.33f;z+=.04f)
                {
                    Sample(new(x,y,-5.573f+z));
                    if(sounder) Sample(new(x,y,CargoDoor.Plane+z));
                    Sample(new(-1.1f+z,y,-3.3f+x));
                }
                // The engine room floor, casings and aft wall.
                for(float x=-2.13f;x<=2.14f;x+=.213f)
                for(float z=-9.77f;z<-5.4f;z+=.09f) { Sample(new(x,0,z)); Sample(new(x,2.1f,z)); }
                Check(least>.99f,$"doors and engine room on {(sounder?"Sounder":"Kestrel")} reflect only the ship, least {least:F2} at {at:F2}");
            }
        }

        // What the hands feel over time, without a controller.
        static void CheckRumble()
        {
            const float dt=1/60f;
            var hands=new Rumble();
            hands.Blow(float.NaN);
            hands.Blow(float.PositiveInfinity);
            hands.Blow(-3);
            hands.Blow(.6f);
            Check(hands.Tick(dt)==Vector2.zero,"a soft landing and invalid speeds stay silent");
            hands.Ignite();
            Check(hands.Tick(dt).x is >0 and <.1f,"a light tap at ignition");
            hands.Clear();
            hands.Blow(9);
            Check(hands.Tick(dt)==Vector2.zero,"a pause cancels the beat and preserves the rest");
            hands.Tick(2);
            hands.Blow(3);
            hands.Blow(9);
            hands.Ignite();
            float hard=hands.Tick(dt).x;
            Check(hard is >.15f and <=.25f,"only the hardest contact reaches the motors");
            int beats=0;
            for(int i=0;i<600*60;i++)
            {
                if(i%12==0) hands.Blow(3);
                if(hands.Tick(dt)!=Vector2.zero && i>=30) beats++;
            }
            Check(beats==0,"a chain of knocks never starts another beat");
            for(int i=0;i<60*60;i++)
            {
                hands.Blow(4,true);
                if(hands.Tick(dt)!=Vector2.zero) beats++;
            }
            Check(beats==0,"sliding over rock stays silent");

            foreach(int hz in new[]{30,60,144})
            {
                hands=new Rumble();
                var window=new bool[10*hz];
                int running=0,longest=0,rest=hz,shortest=hz,count=0,total=0,most=0;
                for(int i=0;i<600*hz;i++)
                {
                    // A crash competes with a landing and ignition every frame.
                    hands.Crash();
                    hands.Blow(12);
                    hands.Ignite();
                    var motors=hands.Tick(1f/hz);
                    bool on=motors!=Vector2.zero;
                    if(on)
                    {
                        if(running==0)
                        {
                            if(motors.x is <=.25f or >.6f) throw new Exception("Wrong crash strength");
                            shortest=Math.Min(shortest,rest);
                            count++;
                        }
                        longest=Math.Max(longest,++running);
                        rest=0;
                    }
                    else { running=0; rest++; }
                    int slot=i%window.Length;
                    if(window[slot]) total--;
                    window[slot]=on;
                    if(on) total++;
                    most=Math.Max(most,total);
                }
                Check(count>100 && longest<=hz && shortest>=hz && most<=hz,
                    $"{hz} Hz, ten minutes: {count} crashes, longest {longest} frames, shortest rest {shortest}, most in ten seconds {most}");
            }
            uint sum=~0u;
            foreach(char c in "123456789") sum=DualSenseReport.Add(sum,(byte)c);
            var cable=DualSenseReport.Of(48,0,new Vector2(1,.5f));
            var air=DualSenseReport.Of(547,3,new Vector2(1,.5f));
            Check(~sum==0xCBF43926 && cable.Length==48 && cable.Id==2 && cable.B1==3 && cable.B2==0 && cable.B3==128 && cable.B4==255 && cable.Check==0 &&
                air.Length==(FlightSettings.Windows?547:78) && air.Id==0x31 && air.B1==0x30 && air.B2==0x10 && air.B3==3 && air.B4==0 && air.B5==128 && air.B6==255 && air.Check==0xCE0E9CCF,
                "a DualSense is told on a cable and on the air, and its light is left alone");
            // CRC fixtures from zlib over 0xA2 followed by the first 74 report bytes.
            foreach(int size in new[]{48,78})
            {
                bool wireless=size==78;
                int rgb=wireless?47:45;
                foreach(var color in new[]{PadLight.Blue,PadLight.Red})
                {
                    var report=DualSenseReport.Of(size,3,default,color);
                    var bytes=System.Runtime.InteropServices.MemoryMarshal.AsBytes(new[]{report}.AsSpan()).Slice(InputDeviceCommand.BaseCommandSize);
                    bool red=color==PadLight.Red;
                    Check(report.Length==size && bytes[wireless?3:1]==0 && bytes[wireless?4:2]==4 &&
                        bytes[rgb]==(red?255:0) && bytes[rgb+1]==(red?0:16) && bytes[rgb+2]==(red?0:40) &&
                        report.Check==(wireless?(red?0xD7E66D2Eu:0x2FCE7DB0u):0u),
                        $"DualSense {size} bytes, {color} leaves both motors alone");
                }
            }
            var setup=DualSenseReport.Of(78,3,default,PadLight.Setup);
            var raw=System.Runtime.InteropServices.MemoryMarshal.AsBytes(new[]{setup}.AsSpan()).Slice(InputDeviceCommand.BaseCommandSize);
            Check(raw[41]==2 && raw[44]==2 && setup.Check==0xB274FBB8,"Bluetooth releases the startup light before setting a colour");
        }

        // The engine room must read as worked metal and dull paint.
        static void CheckMachinery()
        {
            foreach(bool sounder in new[]{false,true})
            {
                var rig=new GameObject("Finish check").transform;
                try
                {
                    // Default casts for every light. HullFinish holds the others.
                    const uint any=1, lamplit=any|1<<5, sunlit=any|1<<6;
                    int machines=0, lamp=0, sun=0;
                    foreach(var part in KestrelModel.Load(rig,sounder?ShipType.Sounder:ShipType.Kestrel).Parts)
                    {
                        var surface=part.Renderer.sharedMaterial;
                        if(surface.shader.name!="Heliopause/Hull surface") continue;
                        uint casts=part.Renderer.shadowCastingMode==ShadowCastingMode.Off ? 0 : part.Renderer.renderingLayerMask;
                        if((casts&lamplit)!=0) lamp++;
                        if((casts&sunlit)!=0) sun++;
                        if(!part.Name.Contains("induction compressor") && !part.Name.Contains("drive bank") && !part.Name.Contains("shield and bus")) continue;
                        machines++;
                        // Hands polish the rail, and varnish seals the windings.
                        bool smooth=part.Material.EndsWith("Chromed brass") || part.Material.EndsWith("Annealed copper");
                        if(surface.GetFloat("_Smoothness")>(smooth?.55f:.43f) || surface.GetFloat("_ClearCoatMask")>0 || surface.GetFloat("_Oil")==0)
                            throw new InvalidOperationException($"{part.Name} shines in {part.Material}");
                    }
                    Check(machines>12,$"{machines} engine room castings are satin or duller on {(sounder?"Sounder":"Kestrel")}");
                    Check(lamp<700 && sun<1100 && lamp>300 && sun>500,$"{lamp} parts shade cabin lamps and {sun} shade the sun");
                }
                finally { Object.DestroyImmediate(rig.gameObject); }
            }
        }

        static void CheckMirror()
        {
            var mount=new GameObject("Vanity mount").transform;
            var lens=new GameObject("Mirror test").AddComponent<Camera>();
            lens.enabled=false;
            Mesh whole=new(), cut=null;
            try
            {
                mount.SetPositionAndRotation(new(1,2,3),Quaternion.Euler(13,22,-8));
                var disc=new Bounds(new(-3.465f,1.538f,-3.552f),new(.016f,.678f,.678f));
                var face=new Vector3(disc.max.x,disc.center.y,disc.center.z);
                Vector3 World(Vector3 offset) => mount.TransformPoint(face+offset);
                Check(!WetMirror.Frame(lens,mount,disc,World(Vector3.left)),"mirror ignores the wall side");
                var viewer=World(new(1,.1f,.15f));
                Check(WetMirror.Frame(lens,mount,disc,viewer) &&
                    Vector3.Distance(lens.transform.position,World(new(-1,.1f,.15f)))<.0001f,
                    "virtual eye reflects only the plane normal");
                Vector2 Image(Vector3 offset) => lens.WorldToViewportPoint(World(offset));
                Check(Vector2.Distance(Image(Vector3.zero),new(.5f,.5f))<.0001f &&
                    Vector2.Distance(Image(new(0,.339f,-.339f)),Vector2.one)<.0001f &&
                    Vector2.Distance(Image(new(1,.1f,.15f)),new(.5f-.15f/.678f,.5f+.1f/.678f))<.0001f,
                    "off-axis reflection fills the aperture and tracks the helmet on a banked ship");

                bool Seen(float x,float y,float z) => WetMirror.Reaches(disc,new(x-.05f,y-.05f,z-.05f),new(x+.05f,y+.05f,z+.05f));
                Check(Seen(-2.2f,.1f,-5.2f) && Seen(0,1,-3.4f) && Seen(3.55f,1.2f,-2) && !Seen(0,1,3) && !Seen(0,1,-7.5f) &&
                    !Seen(0,3.4f,-3.4f) && !Seen(-5,1,-3.5f),"the mirror draws the washroom and the lobby, not the rest of the ship");
                // One corner of a sheet that runs the length of the deck, with
                // three lamps on it that each have a slot.
                whole.vertices=new Vector3[]{new(-2,1,-3),new(-2,1,-4),new(-1.8f,1,-4),new(0,1,3),new(0,1,9),new(1,1,9)};
                whole.normals=Array.ConvertAll(whole.vertices,_ => Vector3.up);
                whole.subMeshCount=3;
                whole.SetTriangles(new[]{3,4,5},0);
                whole.SetTriangles(new[]{0,1,2},1);
                whole.SetTriangles(new[]{3,4,5},2);
                cut=WetMirror.Trim(whole,disc);
                Check(cut.vertexCount==3 && cut.subMeshCount==3 && cut.GetIndexCount(0)==0 && cut.GetIndexCount(1)==3 &&
                    cut.GetIndexCount(2)==0 && cut.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal) &&
                    Mathf.Abs(cut.bounds.max.z+3)<.001f && Mathf.Abs(cut.bounds.min.z+4)<.001f,
                    "a cut for the mirror keeps the visible triangles, their slots, their format and their bounds");
            }
            finally
            {
                Object.DestroyImmediate(whole);
                if(cut) Object.DestroyImmediate(cut);
                Object.DestroyImmediate(lens.gameObject);
                Object.DestroyImmediate(mount.gameObject);
            }
        }

        // Run the deterministic checks without entering Play mode.
        public static void Smoke()
        {
            SessionState.SetBool(Running, true);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            FlightChecks.Validate();
            Debug.Log("PASS vessel");
            CheckShipAir();
            CheckMirror();
            CheckRenderScale();
            CheckVisorAir();
            CheckSightlines();
            CheckRoomImages();
            CheckMachinery();
            CheckRumble();
            {
                Check(!default(WaterState).Valid &&
                    !new WaterState { Fresh=double.NaN }.Valid &&
                    !new WaterState { Fresh=100, Grey=30 }.Valid &&
                    !new WaterState { Fresh=38, Grey=121, Black=1 }.Valid &&
                    !new WaterState { Fresh=119, Black=41 }.Valid,
                    "missing, corrupt, non-conserving and overflowing tanks are rejected");
                var tanks=WaterState.Full;
                tanks.Draw(double.NaN,true,true,true);
                tanks.Draw(double.PositiveInfinity,true,true,true);
                tanks.Draw(-1,true,true,true);
                tanks.Draw(600,false,false,false);
                Check(tanks.Valid && tanks.Fresh==160,"closed outlets and invalid timesteps do not draw");
                tanks.Draw(60,true,false,false);
                Check(tanks.Grey==3 && tanks.Fresh==157,"galley drains into grey");
                tanks.Draw(60,false,true,false);
                Check(tanks.Grey==5 && tanks.Fresh==155,"basin drains into grey");
                tanks.Draw(60,false,false,true);
                Check(tanks.Grey==9 && tanks.Fresh==151,"shower consumes four litres per minute");
                var simultaneous=WaterState.Full;
                for(int n=0;n<3600;n++) simultaneous.Draw(1d/60,true,true,true);
                Check(simultaneous.Valid && Math.Abs(simultaneous.Fresh-tanks.Fresh)<1e-8 &&
                    Math.Abs(simultaneous.Grey-tanks.Grey)<1e-8,
                    "three simultaneous outlets conserve water across frame sizes");
                tanks.Draw(1e6,true,true,true);
                tanks.Draw(1e6,true,true,true);
                Check(tanks.Valid && !tanks.CanDraw && tanks.Fresh==40 && tanks.Grey==120 &&
                    tanks.TryFlush() && tanks.Fresh==38.75 && tanks.Black==1.25,
                    "full grey stops sinks and shower but permits toilet use");
                tanks=WaterState.Full;
                for(int n=0;n<115200;n++) tanks.Draw(1d/144,true,true,true);
                Check(tanks.Grey==120 && tanks.Fresh==40,"high frame rates retain every last flush");
                tanks=WaterState.Full;
                for(int n=0;n<32;n++) Check(tanks.TryFlush(),"flush reserved");
                Check(!tanks.TryFlush() && tanks.Fresh==120 && tanks.Black==40 && tanks.CanDraw,
                    "a full black tank only disables flushing");
                tanks.Draw(1e6,true,false,false);
                Check(tanks.Valid && tanks.Fresh==0 && !tanks.CanDraw && !tanks.TryFlush(),
                    "empty supply stops every outlet without overdraft");
            }
            float ear=0, fresh=EngineFeedback.Settle(ref ear,.5f,1/60f), steady=0;
            for(int i=0;i<60*40;i++) steady=EngineFeedback.Settle(ref ear,.5f,1/60f);
            float surge=EngineFeedback.Settle(ref ear,.9f,1/60f), eased=EngineFeedback.Settle(ref ear,.3f,1/60f);
            Check(fresh>.49f && steady is >.19f and <.22f && surge>.8f && eased<steady &&
                EngineFeedback.Settle(ref ear,float.NaN,1)==0,$"a steady drone settles from {fresh:F2} to {steady:F2} and a change is heard again");
            float newcomer=0, loudest=0, end=0;
            for(int i=0;i<60*6;i++) loudest=Mathf.Max(loudest,end=EngineFeedback.Settle(ref newcomer,.5f,1/60f,i/60f));
            float begun=0;
            Check(EngineFeedback.Settle(ref begun,.5f,1/60f,0)==0 && loudest<.21f && end>.19f && EngineFeedback.Settle(ref newcomer,.9f,1/60f,7)>.8f,
                $"whoever appears aboard meets the hum at {end:F2}, never above {loudest:F2}, and still hears a change");
            Check(EngineFeedback.TrikeRev(0,0)==0 && EngineFeedback.TrikeRev(0,1)>0 &&
                EngineFeedback.TrikeRev(4,1)>EngineFeedback.TrikeRev(4,0) &&
                EngineFeedback.TrikeRev(4,1)==EngineFeedback.TrikeRev(-4,-1) &&
                EngineFeedback.TrikeRev(11,1)==1 && EngineFeedback.TrikeRev(float.NaN,1)==0,
                "trike motor responds to wheel speed and throttle in both directions");
            Check(Mathf.Approximately(EngineFeedback.Compressor(0),.045f) &&
                Mathf.Approximately(EngineFeedback.Compressor(.25f),.099f) &&
                Mathf.Approximately(EngineFeedback.Compressor(1),.153f) &&
                EngineFeedback.Compressor(float.NaN)==0,"cabin compressor gain across the pressure cycle");
            CheckSizes();
            CheckWorlds();
            CheckDunes();
            CheckTrajectories();
            CheckMoon();
            SessionState.SetBool(Running, false);
            Debug.Log("PASS completed");
        }

        public static void Start()
        {
            SessionState.SetBool(Running, true);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            ShaderUtil.allowAsyncCompilation=false;
            FlightChecks.Validate();
            Debug.Log("PASS vessel");
            // Headless flight checks have no device for the cabin cubemap.
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)
                QualitySettings.realtimeReflectionProbes=false;
            EditorApplication.EnterPlaymode();
        }

        static void Check(bool ok, string info)
        {
            Debug.Log((ok ? "PASS " : "FAIL ") + info);
            if (ok) return;
            SessionState.SetBool(Running, false);
            EditorApplication.Exit(1);
        }

        static void Press(params Key[] keys)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
            InputSystem.Update();
        }

        static IEnumerator Tap(Key key)
        {
            Press(key);
            yield return null;
            Press();
            yield return null;
            // A control answers when the hand touches it, not when the key goes down.
            // The hand counts no more than .05 s a frame and stands still in a pause.
            var hand=UnityEngine.Object.FindAnyObjectByType<Expedition>()?.Tools?.Touch;
            for(float reach=0;key==Key.E && hand?.Active==true && Time.timeScale>0 && reach<.2f;reach+=Mathf.Min(Time.deltaTime,.05f))
                yield return null;
        }

        static void Station(Expedition e, Expedition.Station seat) =>
            typeof(Expedition).GetMethod("SetStation", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).Invoke(e, new object[] { seat });

        static void CheckBiomes(int world)
        {
            var names=new System.Collections.Generic.HashSet<string>();
            // The landing grid can be mostly sea. Judge diversity across the planet.
            int[] biomeCounts=new int[4];
            int land=0,edges=0,frozen=0;
            for(int i=0;i<2048;i++)
            {
                double east=OceanWorld.Radius*Math.Asin((i+.5)/1024-1);
                double north=OceanWorld.Radius*Math.IEEERemainder(i*2.399963229728653,Math.PI*2);
                float y=OceanWorld.Height(east,north);
                if(y<=.5f) continue;
                var h=Habitat.Sample(east,north,y,Vector3.up);
                var next=Habitat.Sample(east+1,north,y,Vector3.up);
                if(h.Zone.Frost*h.Zone.Heat!=0 || h.Zone.Heat*next.Zone.Frost!=0 ||
                    h.Zone.Frost*next.Zone.Heat!=0 || Mathf.Abs(h.Zone.Temperature-next.Zone.Temperature)>.02f)
                    throw new InvalidOperationException($"Abrupt thermal edge on {world} at {east}, {north}");
                if(h.Zone.Frost is >0 and <1 || h.Zone.Heat is >0 and <1) edges++;
                if(h.Zone.Frost==1) frozen++;
                var mix=h.Region;
                if(mix.Heath>.5f) biomeCounts[0]++;
                if(mix.Meadow>.5f) biomeCounts[1]++;
                if(mix.Woodland>.5f) biomeCounts[2]++;
                if(mix.Marsh>.5f) biomeCounts[3]++;
                names.Add(h.BiomeName);
                land++;
            }
            Check(Array.FindAll(biomeCounts,count=>count>0).Length>=3,
                $"world {world} dominant biomes at {land} dry samples: {biomeCounts[0]} heath, {biomeCounts[1]} meadow, {biomeCounts[2]} woodland, {biomeCounts[3]} marsh");
            // Rime stays frozen across all three types of bare ground.
            if(world==3)
            {
                Check(frozen==land && names.SetEquals(new[]{"Frozen rock","Frost plain","Ice flats"}),
                    $"Rime {frozen} of {land} land sites fully frozen, regions {string.Join(", ",names)}");
                return;
            }
            Check(names.Count>=4 && edges>0,
                $"{OceanWorld.Name(world)} {land} land sites, {edges} transition sites, regions {string.Join(", ",names)}");
        }

        // The sand sea is a function of the seed. Sand rests at the angle
        // of repose, joins without a step and leaves level ground to land on.
        static void CheckDunes()
        {
            int origin=OceanWorld.World;
            try
            {
                OceanWorld.World=1;
                int sand=0,slip=0,level=0,stone=0,over=0;
                float step=0, summit=0;
                bool steady=true;
                for(int i=0;i<60000;i++)
                {
                    uint h=OceanWorld.SiteSeed(1,i,5);
                    double x=((h&65535)-32768.0)*30, z=((h>>16)-32768.0)*30;
                    float y=OceanWorld.Height(x,z);
                    var site=Habitat.Sample(x,z,y,Vector3.up);
                    if(OceanWorld.Province(x,z)!=OceanWorld.Landform.Dunes)
                    {
                        if(site.Sand>0) throw new InvalidOperationException($"Dune sand outside its landform at {x}, {z}");
                        continue;
                    }
                    if(y<3) continue;
                    summit=Mathf.Max(summit,y);
                    if(site.Sand<.99f) { stone++; continue; }
                    sand++;
                    steady&=OceanWorld.Height(x,z)==y;
                    step=Mathf.Max(step,Mathf.Abs(OceanWorld.Height(x+.05,z+.05)-y));
                    float dx=(OceanWorld.Height(x+2,z)-OceanWorld.Height(x-2,z))/4, dz=(OceanWorld.Height(x,z+2)-OceanWorld.Height(x,z-2))/4;
                    float slope=Mathf.Atan(Mathf.Sqrt(dx*dx+dz*dz))*Mathf.Rad2Deg;
                    if(slope>36) over++;
                    if(slope>29) slip++;
                    if(slope<2.3f) level++;
                }
                Check(steady && sand>2000 && stone>100 && step<.12f,
                    $"Ochre dunes repeat at {sand} sand and {stone} rock samples, largest step {step*100:F1} cm over 7 cm");
                Check(summit>150 && summit<OceanWorld.Summit,
                    $"Sandstone rises to {summit:F0} m, under the {OceanWorld.Summit} m that flight warnings expect");
                // Over 39,000 samples 0.4% pass it, 0.5% in an unlucky tenth of them.
                Check(over<.006f*sand && slip>.04f*sand && level>.2f*sand,
                    $"{over} of {sand} dune samples pass the angle of repose, {100f*slip/sand:F0}% slip face and {100f*level/sand:F0}% level");
            }
            finally { OceanWorld.World=origin; }
        }

        // Each world has a size of its own. Its hills are measured in metres, so
        // they must be as steep on the far side as at the first landing.
        static void CheckSizes()
        {
            var expected=new[]{(2000,1.80f),(1500,1.45f),(2600,1.92f),(1100,.80f),(400,.35f)};
            int origin=OceanWorld.World;
            try
            {
                float Slope(double east,double north)
                {
                    double rise=0;
                    for(int i=0;i<4000;i++)
                    {
                        double x=east+Math.Cos(i*2.39996323)*(400*Math.Sqrt(i)), z=north+Math.Sin(i*2.39996323)*(400*Math.Sqrt(i));
                        rise+=Math.Abs(OceanWorld.Height(x+40,z)-OceanWorld.Height(x,z));
                    }
                    return (float)(rise/4000);
                }
                for(int world=0;world<OceanWorld.WorldCount;world++)
                {
                    OceanWorld.World=world;
                    double r=OceanWorld.RadiusOf(world);
                    var (kilometres,gravity)=expected[world];
                    Check(OceanWorld.Radius==r && r==1000*kilometres && Mathf.Abs(Orbit.GravityAt(0)-gravity)<.002f,
                        $"{OceanWorld.Name(world)} measures {2*kilometres} km across with {Orbit.GravityAt(0):F2} m/s² at the shore, horizon {Math.Sqrt(4*r)*.001:F1} km from eye height");
                    double gap=0;
                    int joined=0;
                    for(int i=-200;i<200;i++)
                    {
                        double east=i*.0075*r;
                        gap=Math.Max(gap,Math.Abs(OceanWorld.Height(east,Math.PI*r)-OceanWorld.Height(east,-Math.PI*r)));
                        // Either side of the meridian a step of one metre is only a step.
                        double a=OceanWorld.Height(east,Math.PI*r-.5), b=OceanWorld.Height(east,-Math.PI*r+.5);
                        if(Math.Abs(a-b)<2.5) joined++;
                    }
                    Check(gap<.05 && joined==400,$"{OceanWorld.Name(world)} joins across the longitude seam to {1000*gap:F1} mm over 400 places");
                    float near=0,far=0;
                    foreach(double lat in new[]{0,.5,-.5})
                    {
                        near+=Slope(lat*r*.02,0)/3;
                        far+=Slope(lat*r,Math.PI*r*.97)/3;
                    }
                    Check(far/near is >.45f and <2.2f,$"{OceanWorld.Name(world)} rises {near:F2} m in 40 m at the first landing and {far:F2} m on the far side");
                    // Records name their own world, whichever one receives them.
                    for(int there=0;there<OceanWorld.WorldCount;there++)
                    {
                        double edge=Math.PI*OceanWorld.RadiusOf(there);
                        var front=new CrewWeather { World=there, Preset=WeatherPreset.Rain, North=edge, East=.4*edge, Direction=Vector2.up };
                        var outside=front;
                        outside.North=edge+200000;
                        var frame=new CrewFrame { World=there, Longitude=Math.PI, Latitude=.8, Rotation=Quaternion.identity };
                        var beside=frame;
                        // On the ground a metre north is one of longitude, near a pole too.
                        beside.Longitude=-Math.PI+30/OceanWorld.RadiusOf(there);
                        if(front.Valid(0,0)!=OceanWorld.HasAir(there) || outside.Valid(0,0) || Mathf.Abs(CrewCoordinates.Distance(frame,beside)-30)>.01f)
                            throw new InvalidOperationException($"From {world} a place on {there} is judged by the wrong size");
                    }
                }
                Check(true,"weather and crew positions use the size of the world they name");
            }
            finally { OceanWorld.World=origin; }
        }

        static double SplashdownNorth()
        {
            // Stay far from the scar tile. Pick by intact height so TryLand is tested independently.
            for(int i=0;i<64;i++)
            {
                double north=434000+20011*i;
                if(OceanWorld.IntactHeight(0,north)<-10) return north;
            }
            throw new InvalidOperationException($"No water deeper than 10 m along the {OceanWorld.Name(OceanWorld.World)} splashdown transect");
        }

        static void CheckWorlds()
        {
            int origin=OceanWorld.World;
            try
            {
                int worlds=OceanWorld.PlanetCount;
                var heights=new float[worlds,256];
                var cover=new Vector4[worlds,256];
                var winds=new Vector3[worlds];
                var currents=new Vector3[worlds];
                int different=0;
                for(int visit=0;visit<2*worlds;visit++)
                {
                    int world=visit%worlds;
                    OceanWorld.World=world;
                    bool replay=visit>=worlds;
                    if(!replay) CheckBiomes(world);
                    double lane=1000/OceanWorld.Radius;
                    var flow=OceanCurrent.Sample(world,0,lane,42);
                    var laterFlow=OceanCurrent.Sample(world,0,lane,42+SolarSystem.Period*.13);
                    Check(flow.y==0 && flow.magnitude is >.1f and <1.5f && (laterFlow-flow).magnitude>.05f &&
                        (!replay || flow==currents[world]) && (OceanCurrent.Sample(world,.18,-Math.PI,42)-
                        OceanCurrent.Sample(world,.18,Math.PI,42)).magnitude<.001f,
                        $"world {world} current {flow} m/s evolves to {laterFlow} m/s and wraps the longitude seam");
                    currents[world]=flow;
                    int land=0,sea=0,grass=0,rock=0;
                    bool consistent=true;
                    // Sample in reverse on the second visit to detect generation
                    // that depends on the order in which tiles were requested.
                    for(int n=0;n<256;n++)
                    {
                        int i=replay?255-n:n;
                        double x=256*(i%16-8),z=256*(i/16-8);
                        if(x==0 && z==0) continue;
                        float h=OceanWorld.Height(x,z);
                        if(replay) consistent&=h==heights[world,i];
                        else if(world==1 && Mathf.Abs(h-heights[0,i])>1) different++;
                        heights[world,i]=h;
                        bool dry=OceanWorld.TryLand(x,z,out float deck,out var normal);
                        consistent&=float.IsFinite(h) && dry==(h>=-OpenOcean.Draft);
                        if(dry)
                        {
                            land++;
                            consistent&=Mathf.Abs(deck-h-1.096f)<.001f && Mathf.Abs(normal.sqrMagnitude-1)<.001f;
                            var bed=OceanWorld.Substrate(world,x,z,h,normal);
                            var site=Habitat.Sample(x,z,h,normal);
                            var mix=site.Region;
                            var weights=new Vector4(mix.Heath,mix.Meadow,mix.Woodland,mix.Marsh);
                            consistent&=Mathf.Abs(Vector4.Dot(weights,Vector4.one)-1)<.00001f;
                            for(int zone=0;zone<4;zone++)
                                consistent&=weights[zone] is >=0 and <=1;
                            for(int channel=0;channel<4;channel++)
                                if(!(bed[channel] is >=0 and <=1 && site.Cover[channel] is >=0 and <=1))
                                    throw new InvalidOperationException($"World {world} at ({x},{z}) has invalid substrate {bed} or cover {site.Cover}");
                            if(replay && !site.Cover.Equals(cover[world,i]))
                                throw new InvalidOperationException($"World {world} at ({x},{z}) changed cover from {cover[world,i]:F6} to {site.Cover:F6} on return");
                            cover[world,i]=site.Cover;
                            if(site.Suitable(0) && (!site.Suitable(3) || site.Rock>=.65f || site.Elevation>=49))
                                throw new InvalidOperationException($"Tree on bare or high ground at {world} ({x},{z})");
                            if(site.ColonySize>0 && (site.Cracks<=.51f || site.Rock<=.52f || site.Wind>=.65f))
                                throw new InvalidOperationException($"Fungus outside a sheltered crack at {world} ({x},{z})");
                            if(site.Suitable(3)) grass++;
                            if(site.Rock>.6f && !site.Suitable(0)) rock++;
                        }
                        else sea++;
                    }
                    Check(consistent && land>0 && sea>0,
                        $"world {world} {(replay?"return":"first visit")} has matching terrain and contact at {land} land and {sea} sea samples");
                    // Lumen is frozen and bare at its origin, so look across the climates too.
                    for(int n=0;n<256;n++)
                    {
                        double x=20011*(n%16-8),z=20011*(n/16-8);
                        if(OceanWorld.TryLand(x,z,out _,out var up) &&
                            Habitat.Sample(x,z,OceanWorld.Height(x,z),up).Suitable(3)) grass++;
                    }
                    // Only a world with life of its own carries turf (OceanWorld.HasLife).
                    Check(grass>0==OceanWorld.HasLife(world) && rock>0,
                        $"world {world} has {grass} grass sites and {rock} exposed rock sites, {land} dry samples at the origin");
                    double splash=SplashdownNorth();
                    float bottom=OceanWorld.Height(0,splash);
                    Check(bottom<-10 && !OceanWorld.TryLand(0,splash,out _,out _),
                        $"world {world} splashdown at (0, {splash}) over {-bottom:F1} m of water");
                    var deep=Habitat.Sample(0,splash,bottom,Vector3.up);
                    // Stay below even the marsh reeds' shallow-water allowance.
                    float floor=OceanWorld.Waterline(0,0)-OpenOcean.Draft-1;
                    var flooded=Habitat.Sample(0,0,floor,Vector3.up);
                    var cliff=Habitat.Sample(0,0,12,Vector3.right);
                    for(int species=0;species<5;species++)
                    {
                        if(flooded.Suitable(species))
                            throw new InvalidOperationException($"World {world} species {species} accepts open water at clearance {flooded.Clearance} m");
                        if(deep.Suitable(species))
                            throw new InvalidOperationException($"World {world} species {species} accepts deep water at clearance {deep.Clearance} m");
                        if(cliff.Suitable(species))
                            throw new InvalidOperationException($"World {world} species {species} accepts vertical rock with up {cliff.Up}");
                    }
                    var air=new Squall();
                    const double lat=.18,lon=-.26;
                    var now=air.Forecast(lat,lon);
                    var later=air.Forecast(lat,lon,150);
                    float forecastCover=air.CoverageAt(OceanWorld.Point(lat,lon),150);
                    var distant=air.Forecast(-lat,-lon);
                    air.Tick(150,0,OceanWorld.Point(lat,lon));
                    Check(Mathf.Abs(air.Coverage-forecastCover)<.001f && Mathf.Abs(air.Rain-later.Rain)<.001f,
                        $"world {world} forecast matches advancing cloud and rain coverage after 150 s");
                    if(replay)
                    {
                        Check(air.Wind==winds[world],$"world {world} weather replays at the same position and time");
                        continue;
                    }
                    var regions=new System.Collections.Generic.HashSet<OceanWorld.Landform>();
                    float highest=float.NegativeInfinity,lowest=float.PositiveInfinity;
                    int clear=0,wet=0;
                    var column=new Squall();
                    for(int i=0;i<100;i++)
                    {
                        // Equal-area latitude spacing with a golden-angle longitude offset.
                        double east=OceanWorld.Radius*Math.Asin((2*i+1)*.01-1);
                        double north=OceanWorld.Radius*Math.IEEERemainder(i*2.39996322973,2*Math.PI);
                        regions.Add(OceanWorld.Province(east,north));
                        float elevation=OceanWorld.Height(east,north);
                        highest=Mathf.Max(highest,elevation);
                        lowest=Mathf.Min(lowest,elevation);
                        var point=OceanWorld.Point(east/OceanWorld.Radius,north/OceanWorld.Radius);
                        column.Tick(1,0,point);
                        if(Mathf.Abs(column.Coverage-column.CoverageAt(point))>.001f ||
                            !(column.Coverage>=0 && column.Coverage<=1))
                            throw new InvalidOperationException($"World {world} cloud mismatch at {point}");
                        if(column.Coverage<=.6f)
                        {
                            clear++;
                            if(column.Rain!=0) throw new InvalidOperationException($"Rain in clear air at {point}");
                        }
                        if(column.Rain>0) wet++;
                        column.Tick(0,column.CloudBase+541,point);
                        if(column.Rain!=0) throw new InvalidOperationException($"Rain above cloud column at {point}");
                    }
                    Check(regions.Count>=5 && highest>20 && highest<OceanWorld.Summit && lowest< -10,
                        $"world {world} spans {regions.Count} geologic regions and {lowest:F0} to {highest:F0} m in 100 global samples, under the {OceanWorld.Summit:F0} m that flight warnings expect");
                    Check(clear>0 && wet>0,$"world {world} rain follows cloud cover with {clear} clear and {wet} wet samples");
                    winds[world]=air.Wind;
                    Check((now.Wind-later.Wind).magnitude>.1f && (now.Wind-distant.Wind).magnitude>.1f &&
                        (later.Wind-air.Wind).magnitude<.01f && Mathf.Abs(later.Rain-air.Rain)<.001f &&
                        later.CloudBase>0 && later.CloudTop>later.CloudBase,
                        $"world {world} weather varies with place and time and matches its 150 s forecast");
                    air.Tick(1,Squall.AtmosphereTop+1,OceanWorld.Point(lat,lon));
                    Check(Squall.DensityAt(0)>Squall.DensityAt(5000) && Squall.DensityAt(5000)>0 &&
                        air.Density==0 && air.Wind==Vector3.zero && air.Rain==0,
                        $"world {world} air thins and stops above {Squall.AtmosphereTop:F0} m");
                    var clearAir=WorldAtmosphere.Sample(world,0,0);
                    var storm=WorldAtmosphere.Sample(world,0,1);
                    var high=WorldAtmosphere.Sample(world,5000,1);
                    var space=WorldAtmosphere.Sample(world,Squall.TopFor(world),1);
                    Check(clearAir.PressureKPa>storm.PressureKPa && storm.PressureKPa>high.PressureKPa &&
                        high.PressureKPa>0 && high.OxygenKPa>0 && high.OxygenKPa<storm.OxygenKPa &&
                        Mathf.Abs(high.OxygenKPa-high.OxygenPercent*.01f*high.PressureKPa)<.001f &&
                        Mathf.Abs(high.Gravity-Orbit.GravityAt(5000))<.0001f,
                        $"world {world} clear pressure {clearAir.PressureKPa:F2} kPa, oxygen {clearAir.OxygenPercent:F2}%, gravity {clearAir.Gravity:F2} m/s²");
                    Check(space.Vacuum && space.PressureKPa==0 && space.OxygenKPa==0 && space.DensityKgM3==0 &&
                        space.GroundGravity==storm.Gravity && space.GroundPressureKPa==storm.PressureKPa &&
                        space.GroundOxygenKPa==storm.OxygenKPa && space.OxygenPercent==clearAir.OxygenPercent,
                        $"world {world} orbital survey retains surface readings in vacuum");
                }
                Check((currents[0]-currents[1]).magnitude>.1f,"ocean circulation differs between worlds");
                Check(OceanWorld.Seed(0)!=OceanWorld.Seed(1) && different>100 && (winds[0]-winds[1]).magnitude>.5f,
                    $"worlds have distinct climates and terrain ({different} of 255 elevations differ by over a metre)");
                OceanWorld.World=0;
                var weather=new Squall();
                weather.Tick(1,0,Vector3.zero);
                float startRain=weather.Rain;
                weather.Tick(164,0,Vector3.zero);
                float gap=weather.Rain;
                // A returning shower can pass before the end of the forecast window.
                float returnRain=0;
                for(int second=166;second<=750;second++)
                {
                    weather.Tick(1,0,Vector3.zero);
                    returnRain=Mathf.Max(returnRain,weather.Rain);
                }
                Check(startRain>.05f && gap<.005f && returnRain>.05f,
                    $"passing Vesper storm changes rain from {startRain:P0} to {gap:P0} at 165 s, then peaks at {returnRain:P0} by 750 s");
                var fair=new Squall();
                fair.Tick(62440,0,Vector3.zero);
                float wettest=fair.Rain;
                for(int i=0;i<36;i++)
                {
                    fair.Tick(5,0,Vector3.zero);
                    wettest=Mathf.Max(wettest,fair.Rain);
                }
                Check(wettest<.01f,$"Fair departure stays dry through the first three minutes, peak rain {wettest:P1}");
                uint seed=OceanWorld.Seed(0);
                float moisture=FloraField.Moisture(3600,920);
                Vector4 soil=OceanWorld.Substrate(0,3600,920,12,Vector3.up);
                try
                {
                    OceanWorld.SetPreviewSeed(0,seed^0x7a56b14du);
                    var newFront=new Squall().Forecast(.18,-.26,150);
                    int changed=0;
                    for(int x=0;x<16;x++)
                        if(x!=8 && Mathf.Abs(heights[0,128+x]-OceanWorld.Height(256*(x-8),0))>1) changed++;
                    Check(changed>=10 && (newFront.Wind-winds[0]).magnitude>.1f,
                        "changing only Vesper's seed regenerates terrain and weather");
                    Check(Mathf.Abs(FloraField.Moisture(3600,920)-moisture)>.0001f,
                        "ecological moisture follows the terrain seed");
                    Check(OceanWorld.Substrate(0,3600,920,12,Vector3.up)!=soil,
                        "changing the seed changes substrate even at fixed slope and elevation");
                }
                finally { OceanWorld.SetPreviewSeed(0,seed); }
                Check(OceanWorld.Height(256,0)==heights[0,137],"restoring the seed recovers the original terrain");
                Check(FloraField.Moisture(3600,920)==moisture &&
                    OceanWorld.Substrate(0,3600,920,12,Vector3.up).Equals(soil),
                    "restoring the seed restores the vegetation climate and substrate");
            }
            finally { OceanWorld.World=origin; }
        }

        // The picture on the helm screen against the flown trajectory.
        static void CheckOrbitShape(int world,double boost)
        {
            var path=new Orbit(.7,.35,world);
            path.Burn(boost,.2);
            path.Advance(200);
            OrbitShape Shape(out SolarLight ground)
            {
                ground=SolarSystem.Surface(world,path.Latitude,path.Angle,0,path.Epoch);
                return new OrbitShape(OceanWorld.Radius+path.Altitude,path.LocalVelocity,ground.Direction,BinarySystem.Mu(world));
            }
            var shape=Shape(out var light);
            var (low,high)=path.Apsides();
            double miss=Math.Max(Math.Abs(shape.RadiusAt(shape.Ship)-OceanWorld.Radius-path.Altitude),
                Math.Max(Math.Abs(shape.RadiusAt(shape.Low)-OceanWorld.Radius-low),
                    Math.Abs(shape.RadiusAt(shape.Low+Math.PI)-OceanWorld.Radius-high)));
            double edge=shape.UntilTerminator, round=shape.Period, lowest=double.PositiveInfinity, at=0;
            Check(miss<50 && shape.Daylight==light.Direction.y>0 && edge>0 && edge<round,
                $"world {world} orbit picture passes through the ship, its lowest and highest point within {miss:F1} m");
            bool day=shape.Daylight;
            // The other worlds' tides shift an orbit by kilometres each round, and
            // Lumen that of Rime by a hundred in an hour. Look again a quarter hour
            // ahead of each moment, as the live screen does.
            path.Advance(Math.Max(0,edge-900));
            double remaining=Shape(out _).UntilTerminator;
            path.Advance(remaining);
            Shape(out light);
            Check(Mathf.Abs(light.Direction.y)<.04f,$"world {world} {(day?"dark":"light")} below after {edge:F0} s, star height {light.Direction.y:F3}");
            // Close to Vesper even the length of a round changes on the way.
            for(int i=0;i<40 && (shape=Shape(out _)).Until(shape.Low) is >900 and var ahead;i++)
                path.Advance(Math.Max(ahead*.5,Math.Min(ahead,60)));
            low=path.Apsides().low;
            double expected=shape.Until(shape.Low);
            for(int i=0;i<1800;i++)
            {
                path.Advance(1);
                if(path.Altitude<lowest) { lowest=path.Altitude; at=i+1; }
            }
            // Rime and Cinder have a heavier neighbour close by. In that quarter hour
            // its tide changes the speed by several metres a second.
            bool paired=world>=3;
            Check(Math.Abs(at-expected)<(paired?150:30) && Math.Abs(lowest-low)<(paired?3000:1000),
                $"world {world} lowest point reached {at-expected:F0} s from the time shown, {lowest-low:F0} m from the height shown");
        }

        static void CheckDestinations()
        {
            int origin=OceanWorld.World;
            double clock=BinarySystem.Time;
            try
            {
                for(int world=0;world<OceanWorld.WorldCount;world++)
                {
                    OceanWorld.World=world;
                    CheckOrbitShape(world,60);
                    var route=new Transfer();
                    var low=new Orbit(.4,.1,world);
                    route.Observe(low,Vector2.zero);
                    Check(!route.DestinationSet && route.TargetWorld==world && route.Destination==route.Origin && !route.Clear &&
                        !route.Aligned && !route.OrbitalHop && !route.Begin(low,Quaternion.identity),
                        $"{route.Origin} is the selected world until the pilot picks another");
                    int away=(world+1)%OceanWorld.WorldCount;
                    route.Select(away);
                    route.ClearDestination();
                    route.Observe(low,Vector2.zero);
                    Check(!route.DestinationSet && route.TargetWorld==world && !route.Clear && route.TargetRadius==0,
                        "a dropped destination leaves nothing to warp to");
                    // Coasting into another world's pull changes the world below, not
                    // the pilot's choice. Reaching the chosen world completes it.
                    int third=(world+2)%OceanWorld.WorldCount;
                    route.Select(third);
                    OceanWorld.World=away;
                    route.Observe(new Orbit(0,0,away),Vector2.zero);
                    Check(route.Origin==OceanWorld.Name(away) && route.DestinationSet && route.TargetWorld==third,
                        $"crossing into {route.Origin}'s pull keeps the course to {route.Destination}");
                    OceanWorld.World=third;
                    route.Observe(new Orbit(0,0,third),Vector2.zero);
                    Check(route.Origin==OceanWorld.Name(third) && !route.DestinationSet && route.TargetWorld==third,
                        $"reaching {route.Origin} by hand completes the course");
                }
                var fall=new OrbitShape(OceanWorld.Radius+90000,Vector3.down*300,Vector3.up,BinarySystem.Mu(0));
                var escape=new OrbitShape(OceanWorld.Radius+90000,Vector3.forward*4000,Vector3.right,BinarySystem.Mu(0));
                var held=new OrbitShape(OceanWorld.Radius+90000,Vector3.zero,Vector3.right,BinarySystem.Mu(0));
                Check(double.IsInfinity(fall.Period) && double.IsInfinity(escape.Period) && double.IsInfinity(escape.UntilTerminator) &&
                    double.IsFinite(escape.Ship) && double.IsFinite(fall.Ship) && double.IsFinite(held.Ship) && double.IsFinite(held.Low),
                    "a vertical fall, an escape and a held position still give a picture");
            }
            finally
            {
                OceanWorld.World=origin;
                BinarySystem.Reset(clock);
            }
        }

        // The moon is data appended to four planets that must not notice it.
        static void CheckMoon()
        {
            const int moon=OceanWorld.PlanetCount;
            int origin=OceanWorld.World;
            double clock=BinarySystem.Time;
            try
            {
                for(int world=0;world<moon;world++)
                {
                    OceanWorld.World=world;
                    Check(OceanWorld.Radius==OceanWorld.RadiusOf(world) && ProximityFlight.OrbitHeight==145000 && OceanWorld.LocalRange==640 &&
                        ProximityFlight.TraverseSpeed is >16000 and <=20000 && OceanWorld.HasAir(world) && OceanWorld.Parent(world)<0,
                        $"{OceanWorld.Name(world)} keeps its capture orbit and flight envelope");
                    Check(OceanWorld.RadiusOf(moon)<.75*OceanWorld.Radius &&
                        OceanWorld.Mu(moon)/Math.Pow(OceanWorld.RadiusOf(moon),2)<.5*OceanWorld.Mu(world)/Math.Pow(OceanWorld.Radius,2),
                        $"the moon is clearly smaller and lighter than {OceanWorld.Name(world)}");
                }
                BinarySystem.Reset();
                double low=double.PositiveInfinity,high=0;
                for(double t=0;t<SolarSystem.Period*20;t+=3600)
                {
                    double r=Unity.Mathematics.math.length(BinarySystem.Separation(0,moon,t));
                    low=Math.Min(low,r);
                    high=Math.Max(high,r);
                }
                Check(low>9.6e6 && high<12.2e6,$"the moon falls round Vesper between {low*.001:F0} and {high*.001:F0} km");
                // A new journey opens under a crescent, and the shadow follows.
                var opening=BinarySystem.Separation(0,moon,0)-new Unity.Mathematics.double3(0,OceanWorld.RadiusOf(0),0);
                double rise=Math.Asin(opening.y/Unity.Mathematics.math.length(opening))*180/Math.PI,begins=0,ends=0;
                for(double t=0;t<7200;t+=5)
                {
                    if(SolarSystem.Surface(0,0,0,10,t).Visibility>0) continue;
                    if(begins==0) begins=t;
                    ends=t;
                }
                Check(rise is >10 and <22 && begins is >3000 and <5400 && ends-begins is >300 and <900,
                    $"the moon stands {rise:F0}° over the first landing and covers the star after {begins/60:F0} min for {(ends-begins)/60:F0} min");

                // Follow the shadow of the moon to the ground, then wait for the
                // moon to enter the shadow of its planet.
                double solar=-1,lunar=-1;
                float dark=1,edge=0;
                for(double t=0;t<3e6 && (solar<0 || lunar<0);t+=120)
                {
                    if(lunar<0 && SolarSystem.AtWorld(moon,t).Visibility<.01f) lunar=t;
                    var d=BinarySystem.Separation(0,moon,t);
                    var sun=Unity.Mathematics.math.normalize(SolarSystem.Centre(t)-BinarySystem.Centre(0,t));
                    double along=Unity.Mathematics.math.dot(d,sun),miss=Unity.Mathematics.math.lengthsq(d)-along*along,r=OceanWorld.RadiusOf(0);
                    if(solar>=0 || along<0 || miss>r*r*.5) continue;
                    var spot=Unity.Mathematics.math.normalize(d-sun*(along-Math.Sqrt(r*r-miss)));
                    double lat=Math.Asin(spot.x),lon=Math.Atan2(spot.z,spot.y);
                    var there=SolarSystem.Surface(0,lat,lon,10,t);
                    if(there.Direction.y<.3f) continue;
                    solar=t;
                    dark=there.Visibility;
                    edge=Mathf.Max(SolarSystem.Surface(0,lat-.45,lon,10,t).Visibility,SolarSystem.Surface(0,lat+.45,lon,10,t).Visibility);
                }
                Check(solar>0 && dark<.01f && edge>.9f && lunar>0,
                    $"the moon first eclipses the star after {solar/86400:F1} days and first enters the shadow of its planet after {lunar/86400:F1}");

                OceanWorld.World=moon;
                var heights=new float[400];
                float bottom=float.PositiveInfinity,top=0,steepest=0;
                int level=0;
                for(int pass=0;pass<2;pass++)
                {
                    for(int n=0;n<heights.Length;n++)
                    {
                        int i=pass==0?n:heights.Length-1-n;
                        double x=OceanWorld.Radius*Math.Asin((i+.5)/200-1),z=OceanWorld.Radius*Math.IEEERemainder(i*2.399963229728653,2*Math.PI);
                        float h=OceanWorld.Height(x,z);
                        bool dry=OceanWorld.TryLand(x,z,out _,out var normal);
                        if(!dry || !(h is >=4 and <=700) || pass==1 && h!=heights[i])
                            throw new InvalidOperationException($"Moon ground {h} at {x}, {z}, landing {dry}, first {heights[i]}");
                        heights[i]=h;
                        bottom=Mathf.Min(bottom,h);
                        top=Mathf.Max(top,h);
                        steepest=Mathf.Max(steepest,Mathf.Acos(Mathf.Clamp01(normal.y))*Mathf.Rad2Deg);
                        if(normal.y>.998f) level++;
                    }
                    OceanWorld.World=0;
                    OceanWorld.Height(1234,5678);
                    OceanWorld.World=moon;
                }
                Check(top-bottom>250 && steepest<58 && level>100,
                    $"moon ground repeats from {bottom:F0} to {top:F0} m, steepest of 400 sites {steepest:F0}°, {level/2} nearly level");
                var air=new Squall();
                air.Tick(60,0,Vector3.zero);
                var ground=Habitat.Sample(40,80,OceanWorld.Height(40,80),Vector3.up);
                bool barren=true;
                for(int species=0;species<5;species++) barren&=!ground.Suitable(species);
                var reading=WorldAtmosphere.Sample(moon,0,0);
                Check(air.Density==0 && air.Wind==Vector3.zero && air.SurfaceWind==Vector3.zero && air.Rain==0 && air.Storm==0 &&
                    air.Flash==0 && float.IsPositiveInfinity(air.Visibility) && reading.Vacuum && barren &&
                    !OceanWorld.HasSea(moon) && !OceanWorld.HasLife(moon) && Mathf.Abs(reading.GroundGravity-.35f)<.001f,
                    $"moon has no air, weather, sea or life and {reading.GroundGravity:F2} m/s² at the surface");

                // Two pilots on the moon meet at its size, not at a planet's.
                var host=new CrewFrame { World=moon,Altitude=400,Rotation=Quaternion.identity };
                var guest=host;
                guest.Longitude=50/OceanWorld.Radius;
                guest.Latitude=-30/OceanWorld.Radius;
                OceanWorld.World=0;
                bool met=CrewCoordinates.Relative(host,guest,out var gap,out _);
                OceanWorld.World=moon;
                Check(met && (gap-new Vector3(-30.03f,0,50.05f)).magnitude<.02f,$"crew on the moon see each other at {gap:F2} m from any world");

                MoonChecks.Crew(Check);
                MoonChecks.Capture(Check);

                // Vesper's tide breathes in the capture orbit but does not end
                // it, and a ship that leaves falls to the planet without a jump.
                var path=new Orbit(0,0,moon);
                double before=path.Altitude,speed=path.Speed;
                path.Advance(2*Math.PI*(OceanWorld.Radius+before)/speed);
                Check(path.World==moon && path.OrbitSafe && Math.Abs(path.Altitude-before)<25000 && speed is >330 and <380,
                    $"moon orbit at {before*.001:F0} km and {speed:F0} m/s closes to {Math.Abs(path.Altitude-before)*.001:F1} km");
                path.Burn(260);
                var point=path.BarycentricPosition;
                for(int i=0;i<4000 && path.World==moon;i++)
                {
                    point=path.BarycentricPosition+path.BarycentricVelocity*10;
                    path.Advance(10);
                }
                Check(path.World==0 && Unity.Mathematics.math.distance(point,path.BarycentricPosition)<200,
                    $"escape at {path.Altitude*.001:F0} km over Vesper hands over without a jump");
                var flight=new ProximityFlight();
                flight.ManualEntry(0,0,2000,Vector3.zero);
                var ship=new Orbit(flight);
                for(int i=0;i<60*30;i++) ProximityFlight.Fly(ship,Quaternion.identity,Vector3.forward,ProximityFlight.Unlimited,false,1f/60);
                Check(ship.Speed is >500 and <1300 && ship.Altitude is >1500 and <3500,
                    $"full thrust over the moon holds {ship.Speed:F0} m/s at {ship.Altitude:F0} m");
                for(int i=0;i<60*20 && ship.Speed>1;i++) ProximityFlight.Fly(ship,Quaternion.identity,Vector3.zero,ProximityFlight.Unlimited,true,1f/60);
                Check(ship.Speed<=1 && ship.Altitude>1000,$"H stops over the moon at {ship.Altitude:F0} m");
            }
            finally
            {
                OceanWorld.World=origin;
                BinarySystem.Reset(clock);
            }
        }

        static void CheckWarpDrop(Orbit from,int destination,float fraction)
        {
            var route=new Transfer();
            void Engage(Orbit path)
            {
                if(!route.Select(destination)) throw new InvalidOperationException("Warp destination unavailable");
                route.Observe(path,Vector2.zero);
                var facing=Quaternion.LookRotation(route.Target);
                route.Observe(path,new(facing.eulerAngles.y,facing.eulerAngles.x));
                if(!route.Begin(path,facing))
                    throw new InvalidOperationException($"Rejected alignment from primary {path.World} to {destination}");
            }
            try
            {
                var path=new Orbit(from.Angle,from.Latitude,from.World);
                Engage(path);
                float dt=route.SecondsLeft*fraction;
                path=route.Advance(path,dt);
                BinarySystem.Advance(dt);
                var point=route.BarycentricPosition;
                var direction=path.PlanetFrame(route.Course);
                double epoch=path.Epoch;
                path=route.Drop(path);
                double error=Unity.Mathematics.math.distance(point,path.BarycentricPosition);
                var forward=path.PlanetFrame(route.Orientation*Vector3.forward);
                int primary=fraction<.5f?from.World:destination;
                Check(!route.Active && route.InTransitSpace && route.TargetWorld==destination &&
                    path.World==primary && OceanWorld.World==primary && path.Epoch==epoch && error<.01 &&
                    Math.Abs(path.Speed-from.Speed)<.01 && Vector3.Dot(forward,direction)>.999f &&
                    Vector3.Dot(path.LocalVelocity.normalized,route.Course)>.999f,
                    $"warp drop at {fraction:P0} preserves course and epoch, position error {error:F4} m, speed {path.Speed:F1} m/s, primary {path.World}");
                for(int body=0;body<OceanWorld.WorldCount;body++)
                    if(!route.CanSelect(body) || !route.Select(body) || route.TargetWorld!=body)
                        throw new InvalidOperationException($"In transit, primary {primary} cannot select {body}");
                Check(!route.CanSelect(-1) && !route.CanSelect(OceanWorld.WorldCount),
                    "free flight allows every catalog world and rejects invalid targets");
                Engage(path);
                Check(Unity.Mathematics.math.distance(point,route.BarycentricPosition)<.01,
                    "re-engaging warp starts from the release point");
                path=route.Advance(path,route.SecondsLeft);
                Check(!route.Active && !route.InTransitSpace && path.World==destination && path.OrbitSafe &&
                    !route.CanSelect(destination) && route.CanSelect(from.World) &&
                    !route.DestinationSet && route.TargetWorld==destination,
                    $"warp resumes from primary {primary} and reaches stable orbit at {destination}");
            }
            finally
            {
                OceanWorld.World=from.World;
                BinarySystem.Reset(from.Epoch);
            }
        }

        static void CheckTransfers()
        {
            int origin=OceanWorld.World;
            double clock=BinarySystem.Time;
            try
            {
                for(int world=0;world<OceanWorld.WorldCount;world++)
                for(int destination=0;destination<OceanWorld.WorldCount;destination++)
                for(int season=0;season<4;season++)
                {
                    if(destination==world) continue;
                    OceanWorld.World=world;
                    double epoch=SolarSystem.Period*season/4;
                    // The moon or its planet can stand in the way for an hour or
                    // two. Leave when the lane opens, as the pilot is told to.
                    Orbit path;
                    for(;;epoch+=900)
                    {
                        BinarySystem.Reset(epoch);
                        var radial=Unity.Mathematics.math.normalize(BinarySystem.Separation(world,destination,epoch));
                        path=new Orbit(Math.Atan2(radial.z,radial.y),Math.Asin(radial.x),world);
                        var probe=new Transfer();
                        probe.Select(destination);
                        probe.Observe(path,Vector2.zero);
                        if(probe.Clear || epoch>SolarSystem.Period*season/4+14400) break;
                    }
                    if(world==0 && destination==1 && season==0)
                    {
                        CheckWarpDrop(path,destination,.25f);
                        CheckWarpDrop(path,destination,.75f);
                    }
                    var route=new Transfer();
                    if(!route.Select(destination) || route.Select(world) || route.Select(-1) ||
                        route.TargetWorld!=destination || route.Destination!=OceanWorld.Name(destination))
                        throw new InvalidOperationException($"Invalid target selection from {world} to {destination}");
                    route.Observe(path,Vector2.zero);
                    var toward=route.Target;
                    var angles=new Vector2(Mathf.Atan2(toward.x,toward.z)*Mathf.Rad2Deg,
                        -Mathf.Asin(Mathf.Clamp(toward.y,-1,1))*Mathf.Rad2Deg);
                    route.Observe(path,angles);
                    if(!route.Begin(path,Quaternion.Euler(angles.y,angles.x,0)))
                        throw new InvalidOperationException($"Clear departure rejected, {world} to {destination}, season {season}");
                    if(route.Select((destination+1)%OceanWorld.WorldCount) || route.TargetWorld!=destination)
                        throw new InvalidOperationException($"A selected transfer from {world} to {destination} changed target in flight");
                    double margin=double.PositiveInfinity;
                    for(int i=0;i<700 && route.Active;i++)
                    {
                        path=route.Advance(path,.1f);
                        BinarySystem.Advance(.1f);
                        for(int body=0;body<OceanWorld.WorldCount;body++)
                        {
                            var offset=route.BarycentricPosition-BinarySystem.Centre(body,path.Epoch);
                            margin=Math.Min(margin,Unity.Mathematics.math.length(offset)-OceanWorld.RadiusOf(body)-Squall.TopFor(body));
                        }
                    }
                    var sun=SolarSystem.Surface(path.World,path.Latitude,path.Angle,0,path.Epoch);
                    // A satellite may lie wholly in its planet's shadow.
                    bool lit=OceanWorld.Parent(destination)>=0 || sun.Visibility>.95f;
                    Check(!route.Active && path.World==destination && path.OrbitSafe && margin>=-2 &&
                        lit && sun.Direction.y>.4f,
                        $"world {world} to {destination} season {season} transfer clears atmosphere by {margin:F0} m, arrival sun {sun.Direction.y:F2} with {sun.Visibility:P0} visibility");
                }
            }
            finally
            {
                OceanWorld.World=origin;
                BinarySystem.Reset(clock);
            }
        }

        static void CheckTrajectories()
        {
            double time=BinarySystem.Time;
            // Only moons stay close to their parents. On different rings the
            // separation sweeps from the difference of the radii to their sum.
            // EphemerisTable allows 5% radial variation on each ring.
            for(int i=0;i<OceanWorld.WorldCount;i++) for(int j=0;j<i;j++)
            {
                double near=double.PositiveInfinity,far=0,mean=0;
                for(int n=0;n<400;n++)
                {
                    double r=Unity.Mathematics.math.length(BinarySystem.Separation(i,j,n*7865003.0));
                    near=Math.Min(near,r);
                    far=Math.Max(far,r);
                    mean+=r/400;
                }
                double named=BinarySystem.Distance(i,j);
                double a=BinarySystem.Distance(Ephemeris.Star,i),b=BinarySystem.Distance(Ephemeris.Star,j);
                bool parentPair=OceanWorld.Host(i)==j || OceanWorld.Host(j)==i;
                bool range=parentPair ? far/near<1.45 :
                    Math.Abs(near-Math.Abs(a-b))<.05*(a+b) && Math.Abs(far-(a+b))<.05*(a+b);
                Check(BinarySystem.Distance(j,i)==named && Math.Abs(mean/named-1)<.02 && range &&
                    near>BinarySystem.Reach(i)+OceanWorld.RadiusOf(j) && near>BinarySystem.Reach(j)+OceanWorld.RadiusOf(i),
                    $"{OceanWorld.Name(i)} and {OceanWorld.Name(j)} stay between {near*1e-6:F1} and {far*1e-6:F1} thousand km for a century (mean {mean*1e-6:F1}, expected {named*1e-6:F1})");
            }
            var local=new ProximityFlight();
            local.ManualEntry(145005,.27,0);
            var radial=new Orbit(local);
            Check(!radial.OrbitSafe && radial.Speed<7 && radial.Apsides().low<0,
                "crossing orbital altitude without tangential speed stays on a falling trajectory");
            local.ManualEntry(145005,.27,(float)Math.Sqrt(BinarySystem.Mu(0)/(OceanWorld.RadiusOf(0)+145005)));
            var path=new Orbit(local);
            Check(path.OrbitSafe && (path.LocalVelocity-local.Velocity).magnitude<.001f &&
                Math.Abs(path.Angle-local.Longitude)<1e-6,"local to orbital handoff preserves position and velocity");
            foreach(int hz in new[]{30,60,144})
            {
                var flight=new Orbit(local);
                var (place,pace)=EphemerisTable.Fall(flight,60);
                for(int i=0;i<60*hz;i++) ProximityFlight.Fly(flight,Quaternion.identity,Vector3.zero,0,false,1f/hz);
                double drift=Unity.Mathematics.math.distance(place,flight.BarycentricPosition);
                double energy=.5*(Unity.Mathematics.math.lengthsq(flight.BarycentricVelocity)-Unity.Mathematics.math.lengthsq(pace));
                Check(drift<.01 && Math.Abs(energy)<.1 && Math.Abs(flight.Epoch-path.Epoch-60)<.001 && flight.Altitude<path.Altitude,
                    $"60 s unpowered coast at {hz} Hz stays {drift:F4} m and {energy:F4} m²/s² from the independent path");
            }
            var inclined=new Orbit(.27,.6);
            local.ManualEntry(inclined);
            var independent=new Orbit(local);
            double period=2*Math.PI*(OceanWorld.Radius+inclined.Altitude)/inclined.Speed;
            inclined.Advance(period);
            independent.Advance(period);
            double separation=Unity.Mathematics.math.distance(independent.BarycentricPosition,inclined.BarycentricPosition);
            Check(separation<5 && (independent.LocalVelocity-inclined.LocalVelocity).magnitude<.002f,
                $"inclined orbital handoff stays within {separation:F2} m after a revolution");
            int origin=OceanWorld.World;
            try
            {
                float FirstImpulse(float spool)
                {
                    local.ManualEntry(0,0,50,Vector3.zero);
                    var flight=new Orbit(local);
                    ProximityFlight.Fly(flight,Quaternion.identity,Vector3.forward,ProximityFlight.Unlimited,false,1f/60,spool:spool);
                    return flight.LocalVelocity.z;
                }
                float cold=FirstImpulse(0),early=FirstImpulse(.25f),half=FirstImpulse(.5f),hot=FirstImpulse(1);
                Check(Mathf.Abs(cold)<.001f && early>.01f && early<half && half<hot &&
                    Mathf.Abs(half*2-hot)<.001f,"forward thrust builds continuously through ignition");
                var down=Quaternion.Euler(90,0,0);
                for(int world=0;world<OceanWorld.PlanetCount;world++)
                {
                    OceanWorld.World=world;
                    foreach(int hz in new[]{30,144})
                    {
                        var dive=new Orbit(0,0,world);
                        float step=1f/hz;
                        double Coast(float speed,Quaternion attitude)
                        {
                            local.ManualEntry(0,0,3000,Vector3.down*speed);
                            var falling=new Orbit(local);
                            for(int i=0;i<30*hz && falling.Altitude>0;i++)
                                ProximityFlight.Fly(falling,attitude,Vector3.zero,0,false,step);
                            return -falling.LocalVelocity.y;
                        }
                        double nose=Coast(800,down),broadside=Coast(800,Quaternion.identity),slow=Coast(150,down);
                        Check(nose is >680 and <800 && nose>2*broadside && slow>150,
                            $"world {world} cutoff at {hz} Hz, nose {nose:F1} m/s, broadside {broadside:F1} m/s, slow dive {slow:F1} m/s");
                        local.ManualEntry(0,0,50,Vector3.zero);
                        var pass=new Orbit(local);
                        int ticks=0;
                        while(pass.Speed<90 && ticks<9*hz)
                        {
                            ProximityFlight.Fly(pass,Quaternion.identity,Vector3.forward,ProximityFlight.Unlimited,false,step);
                            ticks++;
                        }
                        Check(ticks*step is >6 and <7,$"world {world} level flight reaches 90 m/s in {ticks*step:F2}s at {hz} Hz");
                        while(ticks++<30*hz) ProximityFlight.Fly(pass,Quaternion.identity,Vector3.forward,ProximityFlight.Unlimited,false,step);
                        Check(pass.Speed is >750 and <950,$"world {world} retains atmospheric maximum {pass.Speed:F1} m/s");
                        while(dive.Altitude>3000 && dive.Epoch-time<60)
                            ProximityFlight.Fly(dive,down,Vector3.forward,ProximityFlight.Unlimited,false,step);
                        local.ManualEntry(dive);
                        var braking=new Orbit(local);
                        for(int i=0;i<9*hz && braking.Speed>1;i++)
                            ProximityFlight.Fly(braking,down,Vector3.zero,ProximityFlight.Unlimited,true,step);
                        Check(braking.Speed<=1 && braking.Altitude>150 && braking.Altitude<dive.Altitude,
                            $"world {world} H from 3 km arrests the dive with {braking.Altitude:F0} m left at {hz} Hz");
                        while(dive.Altitude>80 && dive.Epoch-time<60)
                            ProximityFlight.Fly(dive,down,Vector3.forward,ProximityFlight.Unlimited,false,step);
                        Check(dive.Altitude<=80 && dive.Epoch-time>=45 && dive.LocalVelocity.y< -700,
                            $"world {world} unbraked dive from orbit in {dive.Epoch-time:F1} s, {dive.LocalVelocity.y:F0} m/s at {hz} Hz");
                    }
                }
                foreach(int world in new[]{0,1})
                {
                    OceanWorld.World=world;
                    var route=new Orbit(0,0,world);
                    var coast=new Orbit(0,0,world);
                    const float dt=1f/30;
                    for(int i=0;i<600;i++)
                    {
                        ProximityFlight.Fly(route,Quaternion.identity,Vector3.zero,ProximityFlight.Unlimited,false,dt);
                        ProximityFlight.Fly(coast,Quaternion.identity,Vector3.zero,0,false,dt);
                    }
                    Check((route.LocalVelocity-coast.LocalVelocity).magnitude<.001f && Math.Abs(route.Altitude-coast.Altitude)<.01,
                        $"world {world} hands off and ignition cutoff coast identically");
                    foreach(int hz in new[]{30,60,144})
                    {
                        var fast=new Orbit(0,0,world);
                        fast.Burn(2000-fast.Speed);
                        var ballistic=new Orbit(0,0,world);
                        ballistic.Burn(2000-ballistic.Speed);
                        float step=1f/hz;
                        for(int i=0;i<5*hz;i++)
                        {
                            ProximityFlight.Fly(fast,Quaternion.identity,Vector3.zero,0,false,step);
                            ballistic.Advance(step);
                        }
                        Check(Math.Abs(fast.Speed-ballistic.Speed)<.001,
                            $"world {world} engine-off coast matches gravity at {hz} Hz, {fast.Speed:F3} m/s");
                        double restart=fast.Speed;
                        for(int i=0;i<3*hz;i++)
                            ProximityFlight.Fly(fast,Quaternion.identity,Vector3.forward*.125f,1200,false,step);
                        Check(fast.Speed>restart-1,$"world {world} a lower speed limit keeps {fast.Speed:F2} m/s at {hz} Hz");
                        for(int i=0;i<hz;i++)
                            ProximityFlight.Fly(fast,Quaternion.identity,Vector3.back,1200,false,step);
                        Check(fast.Speed<restart-100,$"world {world} reverse still brakes at {hz} Hz");
                    }
                    foreach(var push in new[]{Vector3.forward,new Vector3(0,1,1)})
                    {
                        var slow=new Orbit(0,0,world);
                        double before=slow.Speed;
                        for(int i=0;i<90;i++) ProximityFlight.Fly(slow,Quaternion.identity,push,300,false,1f/30);
                        Check(slow.Speed>before-2,$"world {world} a 300 m/s limit never brakes an orbit, {push} keeps {slow.Speed:F0} of {before:F0} m/s");
                    }
                    var turn=new Orbit(0,0,world);
                    var climb=new Orbit(0,0,world);
                    var strafe=new Orbit(0,0,world);
                    double initialSpeed=turn.Speed;
                    for(int i=0;i<30;i++)
                    {
                        ProximityFlight.Fly(turn,Quaternion.Euler(0,90,0),Vector3.forward,ProximityFlight.Unlimited,false,dt);
                        ProximityFlight.Fly(climb,Quaternion.identity,Vector3.up,ProximityFlight.Unlimited,false,dt);
                        ProximityFlight.Fly(strafe,Quaternion.identity,new(1,1,0),ProximityFlight.Unlimited,false,dt);
                    }
                    float bend=Mathf.Atan2(turn.LocalVelocity.x,turn.LocalVelocity.z)*Mathf.Rad2Deg;
                    Check(Math.Abs(turn.LocalVelocity.z-initialSpeed)<initialSpeed*.1 && bend is >1 and <5 &&
                        climb.LocalVelocity.z>initialSpeed*.99 && climb.LocalVelocity.y is >1 and <40,
                        $"world {world} full thrust preserves orbital momentum after turning {turn.LocalVelocity} and lifting {climb.LocalVelocity}");
                    Check(strafe.LocalVelocity.x>5 && strafe.LocalVelocity.y>1 && strafe.LocalVelocity.z>initialSpeed*.9,
                        $"world {world} simultaneous strafe and lift retain both thrust axes at an open limit {strafe.LocalVelocity}");
                    route=new Orbit(0,0,world);
                    double altitude=route.Altitude,peak=0;
                    int ticks=0;
                    while(route.Angle>=0 && ticks<400*30)
                    {
                        ProximityFlight.Fly(route,Quaternion.identity,Vector3.forward,ProximityFlight.Unlimited,false,dt);
                        peak=Math.Max(peak,Math.Abs(route.Altitude-altitude));
                        ticks++;
                    }
                    Check(route.Angle< -3.13 && peak<1000 && route.Speed>ProximityFlight.TraverseSpeed*.95,
                        $"world {world} half circuit in {ticks*dt:F1}s at {route.Speed:F0} m/s, altitude drift {peak:F1} m");
                    for(int i=0;i<1800 && route.Speed>1;i++)
                    {
                        ProximityFlight.Fly(route,Quaternion.identity,Vector3.zero,ProximityFlight.Unlimited,true,dt);
                        peak=Math.Max(peak,Math.Abs(route.Altitude-altitude));
                    }
                    Check(route.Speed<=1 && peak<1000,$"world {world} H brakes traversal to {route.Speed:F2} m/s with {peak:F1} m drift");
                    for(int i=0;i<15;i++) ProximityFlight.Fly(route,Quaternion.Euler(30,0,0),Vector3.forward,ProximityFlight.Unlimited,false,dt);
                    Check(route.LocalVelocity.y< -1,$"world {world} pitch down leaves level traversal");
                }
            }
            finally { OceanWorld.World=origin; }
            Check(BinarySystem.Time==time,"forecast trajectories do not advance the simulation clock");
            CheckTransfers();
            CheckDestinations();
        }

        static IEnumerator CheckSplashHorizon(Expedition e)
        {
            // The wave rotation and the remaining flight attitude decay
            // separately. A 1.3 degree pitch at the default chase azimuth
            // used to leave about 0.59 degrees of visible horizon roll.
            Check(e.Afloat && !e.Exterior,"splash horizon replay begins afloat at the helm");
            var attitude=Quaternion.Euler(e.Attitude.y,e.Attitude.x,e.Bank);
            yield return Tap(Key.V);
            try
            {
                foreach(var residual in new[]{new Vector2(1.3f,0),new Vector2(0,-2)})
                {
                    e.StopTurn(Quaternion.Euler(residual.x,e.Attitude.x,residual.y));
                    yield return null;
                    var right=e.Rotation*e.eyes.transform.right;
                    float roll=Mathf.Asin(Mathf.Clamp(right.y,-1,1))*Mathf.Rad2Deg;
                    Check(e.Afloat && e.Exterior && Mathf.Max(Mathf.Abs(e.Attitude.y),Mathf.Abs(e.Bank))>.6f &&
                        Mathf.Abs(roll)<.25f,$"afloat camera roll {roll:F3} degrees at residual pitch {e.Attitude.y:F3}, " +
                        $"bank {e.Bank:F3}, wave rotation {e.Local.SeaRotation.eulerAngles:F2}");
                }
            }
            finally { e.StopTurn(attitude); }
            yield return Tap(Key.V);
            Check(!e.Exterior && e.Afloat,"splash horizon replay returned to the helm");
        }

        static IEnumerator CheckSwell(Expedition e)
        {
            float start=Time.time;
            float low=e.Local.Position.y,high=low,minBank=180,maxBank=-180;
            float trough=e.Local.WaveHeight,crest=trough;
            const float requiredHeave=.6f;
            yield return Tap(Key.V);
            bool afloat=true;
            float worstBank=0;
            float limit=Time.maximumDeltaTime;
            Time.maximumDeltaTime=.1f;
            Time.timeScale=6;
            // Crossing waves can cancel over the hull for a few periods.
            // Keep observing a quiet start for at most one more window.
            while(Time.time-start<12 || (high-low<=requiredHeave && Time.time-start<24))
            {
                yield return null;
                afloat&=e.Afloat && !e.Lost;
                var right=e.Rotation*e.eyes.transform.right;
                worstBank=Mathf.Max(worstBank,Mathf.Abs(Mathf.Asin(right.y)*Mathf.Rad2Deg));
                low=Mathf.Min(low,e.Local.Position.y);
                high=Mathf.Max(high,e.Local.Position.y);
                trough=Mathf.Min(trough,e.Local.WaveHeight);
                crest=Mathf.Max(crest,e.Local.WaveHeight);
                float bank=Mathf.DeltaAngle(0,e.Local.SeaRotation.eulerAngles.z);
                minBank=Mathf.Min(minBank,bank);
                maxBank=Mathf.Max(maxBank,bank);
            }
            Time.timeScale=1;
            Time.maximumDeltaTime=limit;
            float elapsed=Time.time-start;
            Check(e.Exterior && worstBank<.25f,$"external horizon stays level in swell, peak bank {worstBank:F2} degrees");
            yield return Tap(Key.V);
            Check(afloat && high-low>requiredHeave && maxBank-minBank>3,
                $"afloat on Vesper for {elapsed:F1} s (afloat={afloat}), peak-to-peak heave {high-low:F2} m, " +
                $"water under hull {crest-trough:F2} m and roll {maxBank-minBank:F1} degrees");
        }

        static (float pressure,float height) ReadWake()
        {
            var field=Shader.GetGlobalTexture("_SeaWake") as RenderTexture;
            if(!field || !field.IsCreated()) throw new InvalidOperationException("Missing GPU sea response");
            var prior=RenderTexture.active;
            var readback=new Texture2D(field.width,field.height,TextureFormat.RGBAHalf,false,true);
            try
            {
                RenderTexture.active=field;
                readback.ReadPixels(new Rect(0,0,field.width,field.height),0,0,false);
                float pressure=0,height=0;
                foreach(var pixel in readback.GetPixels())
                {
                    pressure=Mathf.Min(pressure,pixel.a);
                    if(pixel.a<-.05f) height=Mathf.Min(height,pixel.r);
                }
                return (pressure,height);
            }
            finally
            {
                RenderTexture.active=prior;
                Object.Destroy(readback);
            }
        }

        static IEnumerator CheckWeatherMix(Expedition e)
        {
            var mix=e.weather.StormSound;
            var loops=new[]{mix.Wind,mix.Rain};
            static AudioClip Load(string name) => Resources.Load<AudioClip>("Storm/"+name);
            var wind=Load("Air");
            var rain=Load("Rain");
            var gust=Load("Gust");
            var thunder=Array.ConvertAll(new[]{"ThunderNear","ThunderNear2","ThunderNear3",
                "ThunderRoll","ThunderRoll2","ThunderRoll3","ThunderFar","ThunderFar2","ThunderFar3"},Load);
            static bool Loaded(AudioClip clip) => clip && clip.samples>0 && clip.loadState!=AudioDataLoadState.Failed;
            var sources=e.weather.GetComponentsInChildren<AudioSource>();
            AudioSource ShipLoop(string name)
            {
                var clip=Resources.Load<AudioClip>("Ship/"+name);
                var voice=Array.Find(sources,v=>v.clip==clip && v.loop && v.spatialBlend==1);
                Check(Loaded(clip) && voice && voice.isActiveAndEnabled,$"{name} has a spatial loop on the ship");
                return voice;
            }
            var glass=ShipLoop("RainGlass");
            var supply=ShipLoop("VentSupply");
            var extract=ShipLoop("VentReturn");
            Check(supply.clip!=extract.clip && supply.clip!=wind && extract.clip!=wind && e.weather.fans.volume==0,
                "local ventilation replaces the cabin fan and stays separate from exterior wind");
            var natural=new System.Collections.Generic.HashSet<AudioClip>();
            foreach(var species in new[]{"Reedhart","Sailback","Tidecrown","Frostback","Glassfin","Veilray","Ridgewhale"})
            {
                foreach(var state in new[]{"Graze","Care","Alarm","Pain"})
                {
                    var clip=Resources.Load<AudioClip>("Fauna/"+species+state);
                    Check(Loaded(clip) && natural.Add(clip),$"{species} {state} has a distinct spatial call");
                }
            }
            Check(Loaded(Resources.Load<AudioClip>("Fauna/Hoof")),"moving herds have a footfall recording");
            // Use slant distance in deck space, independent of the local terrain elevation.
            float CallAt(float metres,float exposure) =>
                FaunaVoices.Transmission(metres*metres,48,exposure);
            Check(CallAt(59,0)==0 && CallAt(59,1)==0 && CallAt(48,1)==0 &&
                CallAt(47,1)>0 && CallAt(47,1)<CallAt(36,1),
                "land calls fade out before a 59 m flyover, including in exterior view");
            Check(CallAt(3,0)>0 && CallAt(3,0)<CallAt(3,.6f) && CallAt(3,.6f)<CallAt(3,1) &&
                CallAt(18,0)==0 && CallAt(18,1)>0,
                "the sealed cabin muffles nearby animals and excludes distant calls");
            Check(FaunaVoices.Transmission(59*59,180,1,true,false,2)==0 &&
                FaunaVoices.Transmission(59*59,180,0,true,true,2)>0,
                "a distant whale carries through the floating hull but not during a flyover");
            foreach(var action in new[]{"GearUp","Crash","Scrape","DriveCrank","TrikeLoad","DroverLoad",
                "TrikeStart","TrikeStop","OxygenLock","OxygenRelease"})
            {
                var clip=Resources.Load<AudioClip>("Flight/"+action);
                Check(Loaded(clip) && clip!=e.sounds.hatchOpen && clip!=e.sounds.hatchClose && natural.Add(clip),
                    $"{action} has a distinct mechanical sound");
            }
            Check(Loaded(wind) && Loaded(rain) && Loaded(gust) && Array.TrueForAll(thunder,Loaded) &&
                new System.Collections.Generic.HashSet<AudioClip>(thunder).Count==thunder.Length,
                "wind, rain, gust and nine distinct thunder recordings load");
            Check(mix.Wind==e.weather.outside && mix.Rain==e.weather.rain &&
                mix.Wind.clip==wind && mix.Rain.clip==rain && glass.clip!=rain &&
                Array.TrueForAll(loops,s=>s.isActiveAndEnabled && s.loop) && !mix.Thunder.loop && !mix.Gust.loop && mix.Gust.clip==gust,
                "weather routes continuous layers separately from gusts and thunder");
            var filter=mix.Wind.GetComponent<AudioLowPassFilter>();
            Check(mix.Exposure==0 && glass.volume>0 && mix.Rain.volume==0 && mix.Wind.volume==0 &&
                filter && filter.enabled && filter.cutoffFrequency<5000,
                $"sealed cabin hears rain on glass {glass.volume:F3} without direct wind or rain");
            float weather=e.Settings.weather;
            try
            {
                e.Settings.weather=0;
                // The windscreen loop fades to rest, unlike direct wind and rain.
                yield return new WaitForSeconds(1.1f);
                Check(Array.TrueForAll(loops,s=>s.volume==0) && mix.Thunder.volume==0 && mix.Gust.volume==0 && glass.volume<.001f,
                    "muting weather silences the storm and the rain on glass");
            }
            finally { e.Settings.weather=weather; }
            yield return new WaitForSeconds(.2f);
            Check(glass.volume>0,"restoring weather brings back rain on glass");
            // Advance a single storm separately so a delayed roll is checked
            // against its own discharge, independent of the scene clock.
            var rig=new GameObject("Lightning test");
            var probe=new StormAudio(rig.AddComponent<AudioSource>(),rig.AddComponent<AudioSource>());
            try
            {
                const float dt=1f/60;
                var air=new Squall();
                void Tick(float altitude=0)
                {
                    air.Tick(dt,altitude,Vector3.zero);
                    probe.Tick(air,air.Wind,Vector3.right,1,1,dt);
                }
                for(int i=0;i<30;i++) Tick();
                // Hold the prevailing wind in the lee and vary only the listener's motion.
                probe.Lee=0;
                probe.Motion=4;
                probe.Tick(air,Vector3.right*4,Vector3.right,1,1,dt);
                float breeze=probe.Wind.volume, pan=probe.Wind.panStereo;
                probe.Motion=20;
                probe.Tick(air,Vector3.left*20,Vector3.right,1,1,dt);
                Check(breeze==0 && probe.Wind.volume>0 && pan<0 && probe.Wind.panStereo>0,
                    "a sheltered listener hears rushing air only at speed and its pan follows the flow");
                probe.Lee=1;
                probe.Motion=0;
                for(int i=0;i<60*90 && probe.ThunderDelay<=0;i++) Tick();
                float delay=probe.ThunderDelay;
                int strike=air.Lightning;
                Check(strike>0 && delay>dt && Mathf.Abs(delay-air.Discharge.magnitude/343)<2*dt && probe.ThunderCount==0,
                    $"lightning {strike} precedes thunder by {delay:F2}s");
                int frames=0;
                while(probe.ThunderCount==0 && frames*dt<delay+.1f)
                {
                    Tick();
                    frames++;
                }
                Check(probe.ThunderCount==1 && Array.IndexOf(thunder,probe.Thunder.clip)>=0 &&
                    probe.Thunder.volume>0 && Mathf.Abs(frames*dt-delay)<.05f,
                    $"one audible roll reaches the listener after {frames*dt:F2}s");
                for(int i=0;i<30;i++) Tick();
                Check(probe.ThunderCount==1,"the double flash does not retrigger thunder");
                Tick(145000);
                Check(probe.Wind.volume==0 && probe.Rain.volume==0 && probe.Gust.volume==0 && probe.Thunder.volume==0,
                    "entering vacuum cuts wind, rainfall and thunder");
            }
            finally
            {
                probe.Stop();
                Object.Destroy(rig);
            }
        }

        static IEnumerator CheckDryWash(Expedition e)
        {
            // Return to the same clearing under the Fair forecast. Keep the
            // landing and engine controls live so wash follows actual thrust.
            e.StopTurn(Quaternion.identity);
            // Keep the landing gear supported for the entire cold start.
            // Only place the ship in the hover test pose once thrust is live.
            e.Local.Park(LandingSite.Current);
            e.OpenTitle();
            e.StageWeather(false);
            e.BeginSession();
            Check(e.weather.Airflow.Rain<.01f,"a calm hour starts a dry flight");
            // A clear departure can have no showers for miles. Find a dry
            // edge of a real front, then keep both observers on the same clock.
            var air=e.weather.Airflow;
            float departure=air.Seconds;
            double latitude=e.Latitude, longitude=e.SurfaceAngle;
            var origin=OceanWorld.Point(latitude,longitude);
            Vector3 rainSite=default;
            for(int ahead=0;ahead<86400 && rainSite==default;ahead+=600)
            {
                if(air.Forecast(latitude,longitude,ahead).Rain>0) continue;
                for(int distance=500;distance<=10000 && rainSite==default;distance+=500)
                for(int azimuth=0;azimuth<360;azimuth+=10)
                {
                    var offset=Quaternion.Euler(0,azimuth,0)*Vector3.forward*distance;
                    var weather=air.Forecast(latitude+offset.x/OceanWorld.Radius,
                        longitude+offset.z/(OceanWorld.Radius*Math.Cos(latitude)),ahead);
                    if(weather.Rain<=.22f) continue;
                    rainSite=offset;
                    air.Seek(departure+ahead,e.Local.Position.y,origin);
                    break;
                }
            }
            Check(rainSite!=default,$"a passing shower is within 10 km of the dry ship at {air.Seconds:F0} s");
            Station(e,Expedition.Station.Walking);
            e.GetComponent<CharacterController>().enabled=false;
            e.transform.position=Quaternion.Inverse(e.Rotation)*rainSite;
            e.weather.Simulate(e,1f/60);
            var shower=e.weather.shower;
            float localRain=Shader.GetGlobalFloat("_RainAmount");
            Check(e.Outside && e.weather.Airflow.Rain<.01f && localRain>.1f && shower.gameObject.activeSelf &&
                Mathf.Abs(Vector3.Distance(shower.transform.position,e.eyes.transform.position)-19)<.1f,
                $"walker encounters {localRain:P0} rain {rainSite.magnitude:F0} m away while the ship stays dry");
            Station(e,Expedition.Station.Helm);
            e.weather.Simulate(e,1f/60);
            Check(Shader.GetGlobalFloat("_RainAmount")<.01f,"returning to the helm restores local weather");
            air.Seek(departure,e.Local.Position.y,origin);
            yield return Tap(Key.I);
            yield return new WaitForSeconds(DriveResponse.StartSeconds+.2f);
            Check(e.DriveReady,"drive ready for the dry hover");
            AtLandingSite(e,4);
            if(!e.Holding) yield return Tap(Key.H);
            var exhaust=e.weather.exhaust;
            int start=exhaust.DustEmitted;
            yield return new WaitForSeconds(2.5f);
            Check(e.weather.Airflow.Rain<.08f && e.Hovering && exhaust.LiftDrive>.04f &&
                exhaust.DustEmitted>start && exhaust.DustCount is >0 and <=128,
                $"dry hover at {e.Altitude:F1} m raises {exhaust.DustEmitted-start} dust particles, {exhaust.DustCount} active, " +
                $"rain {e.weather.Airflow.Rain:F2}, hovering {e.Hovering}, lift {exhaust.LiftDrive:F2}");
            yield return Tap(Key.I);
            yield return new WaitForSeconds(4.2f);
            Check(!e.EngineOn && exhaust.DustCount==0,"dry wash dissipates after the lift jets stop");
        }

        static void CheckBallisticWaterEntry(Expedition e)
        {
            var flight=e.Local;
            int scars=ImpactField.Count;
            bool running=e.EngineOn;
            if(running) e.HelmAction("Engine");
            // Two survey stations on Vesper. The channel is deep enough for
            // a vertical freighter. The shelf must arrest the same plunge.
            const int shelfNorth=45725;
            float Replay(int north,float speed,int hz)
            {
                float dt=1f/hz;
                e.StopTurn(Quaternion.identity);
                flight.ManualEntry(0,north/OceanWorld.Radius,speed<2?1:32,Vector3.down*speed);
                e.weather.Simulate(e,dt);
                float depth=0,submerged=0,fastestRise=0,spray=0,keelGap=float.PositiveInfinity;
                float settled=-1;
                for(int frame=0;frame<hz*14;frame++)
                {
                    flight.Tick(e,Vector3.zero,dt,e.Rotation);
                    var at=flight.Position;
                    float immersion=flight.WaveHeight-at.y;
                    depth=Mathf.Max(depth,immersion);
                    spray=Mathf.Max(spray,flight.WaterImpact);
                    fastestRise=Mathf.Max(fastestRise,flight.Velocity.y);
                    if(immersion>5 && !e.Afloat) submerged+=dt;
                    if(e.Afloat && settled<0) settled=frame*dt;
                    if(north==shelfNorth)
                    {
                        if(!OceanWorld.TryFloor(at.x,at.z,out float bed))
                            bed=OceanWorld.ChartHeight(at.x,at.z);
                        keelGap=Mathf.Min(keelGap,at.y-bed);
                    }
                }
                string label=$"{speed:F0} m/s at {hz} Hz, depth {depth:F2} m, " +
                    $"under {submerged:F2} s, peak rise {fastestRise:F2} m/s, afloat {settled:F2} s";
                Check(e.Afloat && settled>0 && Mathf.Abs(flight.Position.y-flight.WaveHeight)<.45f &&
                    fastestRise<4 && flight.WaterImpact==0 && e.damage.Integrity>=87 &&
                    e.damage.CanSeal && !e.damage.GlassOpen && e.damage.LegsIntact==4 &&
                    !e.damage.Debris && ImpactField.Count==scars,"sealed water recovery "+label);
                if(speed<2)
                    Check(depth<1 && e.damage.Integrity==100,"gentle set-down "+label);
                else if(north==shelfNorth)
                    Check(depth is >2 and <10 && keelGap>.6f,
                        $"shelf at north {north} arrests dive with deck {keelGap:F2} m over bed, "+label);
                else if(speed==1000)
                    Check(spray==1 && flight.ContactSpeed>970 && submerged>4 && depth is >18 and <35 &&
                        settled>6,"full immersion under momentum "+label);
                e.damage.Service();
                return depth;
            }
            Replay(1000,1,30);
            float fast=Replay(1000,100,30);
            float dive=Replay(1000,1000,60);
            float slowFrame=Replay(1000,1000,10);
            Check(fast>5 && dive>fast+6 && Mathf.Abs(slowFrame-dive)<.5f,
                $"entry depth follows speed across tick rates, {fast:F2}, {dive:F2}, {slowFrame:F2} m");
            Replay(shelfNorth,1000,30);
            if(running) e.HelmAction("Engine");
        }

        // Low flights over coasts on every world. In clear air only the drive and
        // the wind may change the speed, whatever stops the ship must stand where it
        // is drawn, and the ground that is drawn must be the ground that is felt.
        static void CheckEmptyAir(Expedition e)
        {
            var contacts=new HullContacts();
            for(int i=0;i<12;i++) for(int blow=1;blow<3;blow++) contacts.Add(e,"Thing "+i,Vector3.zero,blow+i);
            contacts.Add(e,"A slow rub",Vector3.zero,.2f);
            var kept=contacts.Latest();
            Check(contacts.Count==12 && kept.Length==10 && kept[0].What=="Thing 11" && kept[9].What=="Thing 2" && kept[0].Speed==13,
                "the last ten contacts are kept by name, each with its hardest blow");

            var flight=(Action<Hands,float>)typeof(Expedition).GetMethod("Flight",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
                .CreateDelegate(typeof(Action<Hands,float>),e);
            var plants=e.weather.GetComponent<FloraField>();
            int home=OceanWorld.World;
            double latitude=e.Local.Latitude,longitude=e.Local.Longitude,altitude=e.Local.Position.y;
            var pose=e.Rotation;
            bool running=e.EngineOn;
            Press();
            const float dt=1f/30, speed=60;
            var random=new System.Random(17);
            int flights=0,coasts=0,ground=0,solid=0;
            float widest=0;
            // The highest ground within reach of the hull, or the sea.
            float Under(double x,double z)
            {
                float top=Mathf.Max(0,e.Local.WaveHeight);
                for(int i=-3;i<=3;i++) for(int j=-3;j<=3;j++) top=Mathf.Max(top,OceanWorld.Height(x+6*i,z+6*j));
                return top;
            }
            for(int world=0;world<OceanWorld.WorldCount;world++)
            for(int place=0;place<2;place++)
            {
                OceanWorld.World=world;
                double east=0,north=0;
                // Shallow water with land close by, where the bed rises under the ship.
                for(int i=0;i<40000;i++)
                {
                    (east,north)=((random.NextDouble()-.5)*2e6,(random.NextDouble()-.5)*2e6);
                    if(OceanWorld.Height(east,north) is >-12 and <-2 && OceanWorld.Height(east+300,north) is >2 and <40) break;
                }
                for(int leg=0;leg<6;leg++)
                {
                    float height=new[]{5f,9,14,17,28,45}[(leg+place)%6];
                    var course=Quaternion.Euler(0,60*leg,0);
                    e.damage.Service();
                    // A crash cuts the thrust, and a broken frame the engine, for every flight after it.
                    if(!e.EngineOn) e.HelmAction("Engine");
                    for(int i=0;i<300 && !e.DriveReady;i++) flight(e.Hands,dt);
                    typeof(Expedition).GetProperty("ThrustCut").GetSetMethod(true).Invoke(e,new object[]{false});
                    e.StopTurn(course);
                    e.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,height,course*Vector3.forward*speed);
                    e.SetLimiter(Expedition.LimiterAt(speed));
                    e.weather.Simulate(e,dt);
                    plants.Refresh(true);
                    Press(Key.W);
                    flights++;
                    for(int step=0;step<240;step++)
                    {
                        var before=e.Local.Velocity;
                        float level=e.Local.Position.y;
                        bool wooded=Array.Exists(Physics.OverlapSphere(Vector3.zero,24,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),thing=>thing.GetComponent<FloraTrunk>());
                        flight(e.Hands,dt);
                        double x=e.Latitude*OceanWorld.Radius,z=e.SurfaceAngle*OceanWorld.Radius;
                        float change=(e.Local.Velocity-before).magnitude,air=level-2.2f-Under(x,z);
                        // The shore moves the sea level under a low hull, never one in the air.
                        if(air<1.5f) { coasts++; break; }
                        if(change>4 || Mathf.Abs(e.Local.Position.y-level)>4)
                        {
                            // Trees, rocks and freight stations rise above the ground.
                            var met=e.Local.Contacts.Count>0 ? e.Local.Contacts.Latest()[0].What : "";
                            bool drawn=wooded && met=="Flora trunk";
                            foreach(var thing in Physics.OverlapSphere(Vector3.zero,22,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                                // The GPU draws trees and the rocks of the desert without a renderer.
                                drawn|=thing is MeshCollider && thing.name==met && met!="Ocean island" && Shader.GetGlobalFloat("_GroundCoverage")>22 &&
                                    (world==1 || thing.GetComponent<FloraTrunk>() || thing.GetComponentInChildren<Renderer>() is { enabled:true });
                            if(!drawn) throw new InvalidOperationException(FormattableString.Invariant(
                                $"The ship hit something in empty air on {OceanWorld.Name(world)} at {x:F0}, {z:F0}, {air:F1} m above the ground, {before:F1} became {e.Local.Velocity:F1}, named '{met}'"));
                            solid++;
                            break;
                        }
                        e.weather.Simulate(e,dt);
                        plants.Refresh(true);
                        if(step%20!=0) continue;
                        Physics.SyncTransforms();
                        var up=Quaternion.Inverse(e.Rotation)*Vector3.up;
                        foreach(var hit in Physics.RaycastAll(up*200,-up,600,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                        {
                            if(hit.collider.name!="Ocean island") continue;
                            float seen=e.Local.Position.y+200-hit.distance;
                            var mesh=((MeshCollider)hit.collider).sharedMesh;
                            if(!OceanWorld.TryFloor(x,z,out float felt) || !hit.collider.GetComponent<MeshRenderer>().enabled ||
                                hit.collider.GetComponent<MeshFilter>().sharedMesh!=mesh)
                                throw new InvalidOperationException($"Ground without a picture on {OceanWorld.Name(world)} at {x:F0}, {z:F0}");
                            widest=Mathf.Max(widest,Mathf.Abs(seen-felt));
                            ground++;
                        }
                    }
                }
            }
            Press();
            Check(flights==12*OceanWorld.WorldCount && coasts>4 && ground>20 && widest<.05f,
                $"nothing stops the ship in clear air on {flights} low flights over every world. {coasts} came down to a coast, {solid} met a tree or a rock, and drawn and felt ground agree to {widest*1000:F0} mm at {ground} points");
            OceanWorld.World=home;
            e.SetLimiter(1);
            e.damage.Service();
            e.StopTurn(pose);
            e.Local.ManualEntry(latitude,longitude,altitude,Vector3.zero);
            e.weather.Simulate(e,dt);
            if(e.EngineOn!=running) e.HelmAction("Engine");
        }

        static void CheckWaterContact(Expedition e,Transform obstacle)
        {
            // Carry momentum into the water, then hit a wall in the floating
            // phase. Move it through the local frame as the ship advances.
            var size=obstacle.localScale;
            obstacle.gameObject.SetActive(false);
            e.Local.ManualEntry(0,1000/OceanWorld.Radius,-3,new Vector3(0,-1,8));
            e.weather.Simulate(e,1f/60);
            e.Local.Tick(e,Vector3.zero,1f/60,e.Rotation);
            var start=e.Local.Position;
            Check(!e.EngineOn && e.Local.Offshore && e.Local.Velocity.z>7 && e.Local.ImpactCount==0,
                "an unpowered splash retains forward motion before reaching the rock");
            obstacle.localScale=new(5,4,.15f);
            obstacle.gameObject.SetActive(true);
            for(int i=0;i<24 && e.Local.ImpactCount==0;i++)
            {
                var inverse=Quaternion.Inverse(e.Rotation);
                obstacle.SetPositionAndRotation(inverse*(start+new Vector3(0,.76f,8)-e.Local.Position),inverse);
                Physics.SyncTransforms();
                e.Local.Tick(e,Vector3.zero,1f/60,e.Rotation);
            }
            float travel=e.Local.Position.z-start.z;
            Check(e.Local.ImpactCount>0 && travel is >.25f and <1 && e.Local.Velocity.z<2,
                $"floating bow stops after {travel:F2} m against a rock, forward speed {e.Local.Velocity.z:F2} m/s");
            var met=e.Local.Contacts.Latest();
            Check(met.Length>0 && met[0].What==obstacle.name && met[0].Speed>5 && Math.Abs(met[0].North-1000)<20,
                $"the hit names {met[0].What} at {met[0].Speed:F1} m/s, {met[0].East:F1} east and {met[0].North:F1} north");
            var record=typeof(Snapshots).GetMethod("Describe",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(e.GetComponent<Snapshots>(),null);
            Check(JsonUtility.ToJson(record).Contains($"\"Contacts\":[{{\"What\":\"{obstacle.name}\""),"the record of key U begins its contacts with the last hit");
            e.damage.Service();
            obstacle.localScale=size;
            obstacle.rotation=Quaternion.identity;
        }

        static IEnumerator CheckWaterDrift(Expedition e)
        {
            Vector3 Flat(Vector3 v) => new(v.x,0,v.z);
            var start=e.Local.Position;
            var expected=Vector3.zero;
            for(int i=0;i<900;i++)
            {
                e.Local.Tick(e,Vector3.zero,1f/60,e.Rotation);
                expected+=e.Local.DriftVelocity/60;
            }
            var actual=Flat(e.Local.Position-start);
            Check(!e.EngineOn && e.Afloat && e.damage.Integrity==100 && actual.magnitude>2 &&
                (expected-actual).magnitude<Mathf.Max(1,.08f*expected.magnitude),$"unpowered drift over 15 s follows the sea by {actual}, expected {expected}");
            e.HelmAction("Engine");
            var speed=Flat(e.Local.Velocity);
            e.HelmAction("Hover");
            Check(e.DriveReady && e.Local.Lifting && e.Holding,"a single hover command engages during ignition");
            e.Local.Tick(e,Vector3.zero,1f/60,e.Rotation);
            Check(e.Local.Lifting && e.Holding && speed.magnitude>.2f &&
                (Flat(e.Local.Velocity)-speed).magnitude<.25f,"sea launch carries drift into the initial lift stroke");
            yield return null;
            e.HelmAction("Engine");
            e.Local.Tick(e,Vector3.zero,1f/60,e.Rotation);
        }

        // The one idea behind the helm: W goes, the limiter says how fast,
        // letting go stops, Shift boosts and X brakes.
        static IEnumerator CheckGo(Expedition e)
        {
            var wheel=InputSystem.AddDevice<Mouse>();
            void Roll(float notches)
            {
                InputSystem.QueueStateEvent(wheel,new MouseState {scroll=new Vector2(0,notches)});
                InputSystem.Update();
            }
            Check(e.Limiter==1 && e.LimitText=="MAX","a pilot who never touches the wheel has no speed limit");
            e.SetLimiter(.5f);
            float start=e.Limiter;
            Roll(3);
            yield return null;
            float raised=e.Limiter;
            Roll(0);
            yield return null;
            Check(raised>start && e.Limiter==raised,"a wheel step raises the limit once");
            Roll(-120);
            yield return null;
            Roll(0);
            Check(e.Limiter<raised && e.Limiter>start,"a platform that reports 120 a notch moves the limit one step");
            InputSystem.RemoveDevice(wheel);

            // Fly at one fixed step so distances do not depend on the editor.
            var flight=(Action<Hands,float>)typeof(Expedition).GetMethod("Flight",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
                .CreateDelegate(typeof(Action<Hands,float>),e);
            void Fly(float seconds,params Key[] keys)
            {
                Press(keys);
                for(int i=0;i<seconds*60;i++) flight(e.Hands,1f/60);
            }
            var origin=e.Local;
            double latitude=origin.Latitude,longitude=origin.Longitude,altitude=origin.Position.y;
            var pose=e.Rotation;
            float Ahead(Vector3? velocity=null) => Vector3.Dot(velocity??e.Local.Velocity,e.Rotation*Vector3.forward);
            void Reset(float speed)
            {
                e.StopTurn(Quaternion.identity);
                e.Local.ManualEntry(latitude,longitude,3000,Vector3.forward*speed);
            }
            e.SetLimiter(Expedition.LimiterAt(100));
            Reset(0);
            Fly(1,Key.W);
            float early=Ahead();
            Fly(14,Key.W);
            float steady=Ahead(), cruiseLoad=e.Output;
            Check(early is >4 and <16 && Mathf.Abs(steady-100)<4 && Mathf.Abs(e.VerticalSpeed)<3,
                $"W gathers {early:F1} m/s in a second and holds the 100 m/s limit at {steady:F1}");
            Check(e.LimitReached,"the helm says that the limit is what holds the ship back");
            Fly(10,Key.W);
            Check(!e.LimitReached,"a pilot who keeps the limit is told once");
            Fly(.5f);
            Check(Ahead() is >60 and <97,$"letting go sheds speed over seconds, {Ahead():F1} m/s after half a second");
            Fly(20);
            float idle=e.Output;
            Check(e.Local.Velocity.magnitude<4 && Mathf.Abs(e.Altitude-3000)<40 && !e.Holding && idle<cruiseLoad,
                $"hands off the ship hovers at {e.Local.Velocity.magnitude:F1} m/s, {e.Altitude:F0} m, load {idle:F2} below {cruiseLoad:F2}");

            Reset(100);
            Fly(1,Key.D,Key.W);
            Fly(8,Key.W);
            var side=Vector3.Dot(e.Local.Velocity,e.Rotation*Vector3.right);
            Check(Mathf.Abs(side)<4,$"coupled flight stops the sideways drift, {side:F1} m/s");

            e.SetLimiter(1);
            Reset(0);
            Fly(3,Key.Space);
            float climb=e.VerticalSpeed;
            Fly(3,Key.W);
            Check(climb>10 && e.VerticalSpeed<.15f*climb && Ahead()>25,
                $"W after a climb levels off from {climb:F1} to {e.VerticalSpeed:F1} m/s while gathering {Ahead():F1} m/s, even at MAX");
            e.SetLimiter(Expedition.LimiterAt(100));

            Reset(0);
            Fly(.3f,Key.LeftShift);
            bool hasty=e.Message.Contains("HOLD W");
            Fly(.4f,Key.LeftShift);
            Check(!hasty && e.Message.Contains("HOLD W") && !e.Boosting && Ahead()<4,
                "Shift alone does not move the ship and says what does");

            Reset(100);
            float battery=e.PowerPercent;
            Fly(12,Key.W);
            float plain=battery-e.PowerPercent;
            battery=e.PowerPercent;
            Fly(1,Key.W,Key.LeftShift);
            float roar=e.Output;
            Fly(11,Key.W,Key.LeftShift);
            float spent=battery-e.PowerPercent;
            battery=e.PowerPercent;
            Fly(6,Key.W,Key.LeftShift);
            float held=battery-e.PowerPercent;
            Check(e.Boosting && Ahead() is >180 and <205 && roar>.9f && spent>plain+.5f && held<.3f*spent,
                $"Shift doubles the limit to {Ahead():F0} m/s at engine load {roar:F2}. The push costs {spent:F1}% of the battery against {plain:F2}%, holding it {held:F2}%");
            Fly(12,Key.W);
            Check(!e.Boosting && Mathf.Abs(Ahead()-100)<5,$"releasing Shift settles back to {Ahead():F1} m/s");

            Reset(100);
            Fly(1,Key.X,Key.W);
            Check(e.Holding && Ahead()<40,$"X brakes even with W held, {Ahead():F1} m/s after a second");
            Fly(4);
            Check(e.Holding && e.PilotSpeed<1,"X leaves the ship holding its position");
            Fly(.2f,Key.W);
            Check(!e.Holding,"W releases the hold");
            Fly(1);

            e.HelmAction("Cruise");
            Fly(6);
            Check(e.Cruising && !e.Steady && Ahead()>40,$"cruise from a hover works up to the limit, {Ahead():F1} m/s");
            e.HelmAction("Cruise");
            e.SetLimiter(1);
            Reset(60);
            e.HelmAction("Cruise");
            Fly(20);
            float kept=Ahead();
            Fly(3,Key.W);
            float faster=Ahead();
            Fly(20);
            Check(e.Steady && Mathf.Abs(kept-60)<3 && faster>kept+15 && Mathf.Abs(Ahead()-faster)<4,
                $"cruise holds {kept:F1} m/s with the limit at MAX, and W on top sets {faster:F1}, held at {Ahead():F1}");
            e.SetLimiter(Expedition.LimiterAt(100));
            Fly(.1f,Key.S);
            Check(!e.Cruising,"S ends cruise");

            foreach(var boost in new[]{false,true})
            {
                e.StopTurn(Quaternion.identity);
                e.Local.ManualEntry(latitude,longitude,400,Vector3.zero);
                float fastest=0, last=0, seconds=0;
                while(e.Altitude>30 && seconds<90)
                {
                    if(boost) Fly(.1f,Key.C,Key.LeftShift); else Fly(.1f,Key.C);
                    seconds+=.1f;
                    fastest=Mathf.Max(fastest,-e.VerticalSpeed);
                    last=-e.VerticalSpeed;
                }
                Check(fastest>12 && last<12 && seconds<60,
                    $"C {(boost?"with boost ":"")}falls at up to {fastest:F0} m/s and has slowed to {last:F1} m/s by 30 m, {seconds:F0} s");
            }
            // The legs fold with frames, which the fixed steps below do not
            // give them. Stow them before the air can tear them off.
            Press();
            e.StopTurn(Quaternion.identity);
            e.Local.ManualEntry(latitude,longitude,400,Vector3.zero);
            if(e.GearDown) e.HelmAction("Gear");
            yield return new WaitForSeconds(1.9f);
            Check(!e.GearDown && e.damage.LegsIntact==4,"gear stowed for the climb");

            // Leaving a world must never depend on finding the wheel. Orbit and
            // back again, so put the frame of reference right by hand.
            var energy=typeof(PowerSupply).GetField("energy",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var charge=energy.GetValue(e.Power);
            void Put(string name,object value) => typeof(Expedition).GetProperty(name).GetSetMethod(true).Invoke(e,new[]{value});
            float Leave(float limit,float nose,out float cost,params Key[] keys)
            {
                Put("InOrbit",false);
                energy.SetValue(e.Power,charge);
                e.StopTurn(Quaternion.Euler(-nose,0,0));
                e.Local.ManualEntry(latitude,longitude,400,Vector3.zero);
                e.SetLimiter(limit);
                float before=e.PowerPercent, seconds=0;
                for(;seconds<120 && !e.InOrbit && !e.Lost;seconds+=.5f) Fly(.5f,keys);
                cost=before-e.PowerPercent;
                return e.InOrbit ? seconds : float.PositiveInfinity;
            }
            float rise=Leave(1,0,out float cheap,Key.Space);
            Check(rise<100,$"Space reaches space in {rise:F0} s for {cheap:F1}% of the battery");
            float limited=Leave(Expedition.LimiterAt(100),0,out _,Key.Space);
            Check(Mathf.Abs(limited-rise)<2,$"a 100 m/s limit does not hold a climb down, {limited:F0} s");
            float steep=Leave(1,35,out _,Key.W);
            Check(steep<100,$"W with the nose 35 degrees up reaches space in {steep:F0} s");
            Put("InOrbit",false);
            energy.SetValue(e.Power,charge);
            var climbing=Quaternion.Euler(-21,0,0);
            e.StopTurn(climbing);
            e.Local.ManualEntry(latitude,longitude,600,climbing*Vector3.forward*600);
            e.SetLimiter(1);
            e.HelmAction("Cruise");
            Station(e,Expedition.Station.Walking);
            float away=0, slowest=600, quickest=600, drop=float.MaxValue, height=e.Altitude;
            for(;away<420 && !e.Lost && !e.InOrbit;away+=1)
            {
                Fly(1);
                slowest=Mathf.Min(slowest,e.PilotSpeed); quickest=Mathf.Max(quickest,e.PilotSpeed);
                drop=Mathf.Min(drop,e.Altitude-height); height=e.Altitude;
            }
            bool arrived=e.InOrbit;
            float nose=Mathf.DeltaAngle(0,e.Attitude.y);
            Fly(60);
            Check(arrived && drop>0 && slowest>570 && quickest<640 && Mathf.Abs(nose+21)<2 && e.InOrbit && e.Altitude>height,
                $"a pilot who walks away during a climb is carried into space in {away:F0} s at {slowest:F0} to {quickest:F0} m/s, nose {-nose:F1} degrees up, still rising a minute later from {height:F0} to {e.Altitude:F0} m");
            bool carried=e.Cruising;
            Station(e,Expedition.Station.Helm);
            e.HelmAction("Cruise");
            Check(carried && !e.Cruising,"cruise lasts until the pilot is back at the helm and presses Z");
            float rush=Leave(1,0,out float dear,Key.Space,Key.LeftShift);
            Check(rush<.8f*rise && dear>cheap && dear<25,$"boost cuts the climb to {rush:F0} s for {dear:F1}% of the battery");

            void Circle()
            {
                energy.SetValue(e.Power,charge);
                e.StopTurn(Quaternion.identity);
                Put("Path",new Orbit(longitude,latitude));
                Put("InOrbit",true);
                e.SetLimiter(Expedition.LimiterAt(300));
            }
            Circle();
            float orbital=Ahead(e.Path.LocalVelocity);
            battery=e.PowerPercent;
            Fly(5,Key.W);
            Check(e.AtLimit && Mathf.Abs(Ahead(e.Path.LocalVelocity)-orbital)<2,"W above the limit coasts and says so");
            Fly(4,Key.W,Key.LeftShift);
            Check(e.Boosting && Ahead(e.Path.LocalVelocity)>orbital+300,
                $"boost pushes past the limit in orbit, {orbital:F0} to {Ahead(e.Path.LocalVelocity):F0} m/s");
            foreach(var key in new[]{Key.A,Key.D,Key.Space})
            {
                Circle();
                Fly(4,key);
                var drift=Quaternion.Inverse(e.Rotation)*e.Path.LocalVelocity;
                float slide=key==Key.Space ? drift.y : key==Key.D ? drift.x : -drift.x;
                Check(slide>50 && Mathf.Abs(drift.z-orbital)<5,
                    $"{key} in orbit adds {slide:F0} m/s its own way and leaves {drift.z:F0} of {orbital:F0} m/s ahead");
            }
            energy.SetValue(e.Power,charge);
            Press();
            yield return CheckWorlds(e,orbit=>{ Put("Path",orbit); Put("InOrbit",true); });
            energy.SetValue(e.Power,charge);
            Put("InOrbit",false);
            e.StopTurn(pose);
            e.Local.ManualEntry(latitude,longitude,altitude,Vector3.zero);
            e.SetLimiter(1);
            yield return CheckNoWorlds(e);
            if(!e.GearDown) e.HelmAction("Gear");
            yield return new WaitForSeconds(1.9f);
            if(Kestrel.Active)
            {
                var loaded=typeof(ProximityFlight).GetProperty("Sprung",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                float seconds=0;
                for(;seconds<60 && !(bool)loaded.GetValue(e.Local);seconds+=.05f) Fly(.05f,Key.C);
                e.HelmAction("Cruise");
                Fly(.6f,Key.W,Key.LeftShift);
                Check(seconds<60 && !e.Cruising && !e.Boosting && e.PilotSpeed<.5f && e.Output<.3f,
                    $"shoes on the ground after {seconds:F1} s lock out W, boost and cruise, {e.PilotSpeed:F2} m/s at engine load {e.Output:F2}");
                Press();
                e.StopTurn(pose);
                e.Local.ManualEntry(latitude,longitude,altitude,Vector3.zero);
            }
            Check(e.GearDown && e.Hovering && e.damage.LegsIntact==4,$"the ship is back over its pad, gear {e.GearDown}, hovering {e.Hovering}, {e.damage.LegsIntact} legs");
        }

        static IEnumerator CheckFullLift(Expedition e,bool water)
        {
            Check(e.EngineOn && e.EngineSpool>.95f && !e.Hovering && e.Afloat==water,
                $"warmed for Space liftoff from {(water?"water":"land")}");
            e.SetLimiter(1);
            Press(Key.Space);
            yield return new WaitForSeconds(.25f);
            float release=e.Local.Clearance;
            yield return new WaitForSeconds(1.5f);
            Press();
            float clearance=e.Local.Clearance;
            Check(e.Hovering && !e.Afloat && e.Local.Velocity.y>0 &&
                (water?release<1 && clearance is >.5f and <8:release<.15f && clearance is >1 and <7),
                $"open limit lift clears {(water?"swell":"ground")} by {release:F2} m at 0.25 s and {clearance:F2} m at 1.75 s");
        }

        static IEnumerator CheckWash(Expedition e)
        {
            yield return Tap(Key.I);
            yield return new WaitForSeconds(2.25f);
            var calm=ReadWake();
            Check(!e.EngineOn && e.Afloat && calm.pressure>-.001f,"no jet pressure on the ocean after engine cutoff");
            int before=e.weather.sea.JetSprayCount;
            int dust=e.weather.exhaust.DustEmitted;
            yield return Tap(Key.I);
            yield return new WaitForSeconds(DriveResponse.StartSeconds+.2f);
            yield return Tap(Key.H);
            float pressure=0,height=0,earlyPressure=0;
            for(int i=0;i<4;i++)
            {
                yield return new WaitForSeconds(.3f);
                var wake=ReadWake();
                if(i<2) earlyPressure=Mathf.Min(earlyPressure,wake.pressure);
                pressure=Mathf.Min(pressure,wake.pressure);
                height=Mathf.Min(height,wake.height);
            }
            int spray=e.weather.sea.JetSprayCount-before;
            Check(e.weather.exhaust.DustEmitted==dust,"jets raise spray without creating dust over open water");
            Check(earlyPressure<-.01f && e.Hovering && e.Holding && e.Local.Velocity.y>0 && !e.Afloat,
                $"sea lift loads the surface at {earlyPressure:F2} before rising at {e.Local.Velocity.y:F2} m/s");
            Check(pressure<-.05f && height<-.01f && spray>0,
                $"jet pressure {pressure:F2}, GPU sea depression {height:F2} m, {spray} jet spray particles during liftoff");
        }

        static IEnumerator AimPointer(Expedition e,Mouse mouse,Vector2 point)
        {
            var bounds=e.eyes.pixelRect;
            // On a busy machine the frame times jump, and each jump costs another try.
            for(int frame=0;frame<120;frame++)
            {
                var remaining=point-e.pointer.Cursor;
                float pixels=remaining.magnitude;
                if(pixels<=1) break;
                InputSystem.QueueStateEvent(mouse,new MouseState{delta=remaining/HelmPointer.Gain(e.pointer.Look,e.eyes.fieldOfView,bounds.height)});
                InputSystem.Update();
                yield return null;
            }
            Check(Vector2.Distance(e.pointer.Cursor,point)<=2,$"pointer reaches {point} at {e.pointer.Cursor}");
        }

        static void LandAt(Expedition e,uint seed)
        {
            LandingSite.Find(seed);
            e.StopTurn(LandingSite.Current.Pose);
            AtLandingSite(e,0);
            for(int i=0;i<55;i++) e.weather.Simulate(e,1f/60);
            for(int i=0;i<30;i++) e.Fauna.Tick(1f/60,false);
        }

        // The detector reaches at least 200 m. The herd of the first landing can stand
        // farther off, so go to the next one that has some of a herd closer by.
        static uint LandBesideHerd(Expedition e)
        {
            int Within(float range)
            {
                int n=0;
                for(int i=0;i<e.Fauna.Count;i++) if(e.Fauna[i].Position.magnitude<range) n++;
                return n;
            }
            uint seed=SessionSeed;
            while(Within(150)<2 && seed<SessionSeed+40) LandAt(e,++seed);
            Check(Within(150)>1,$"landing {seed} has a herd in reach of the detector");
            return seed;
        }

        static IEnumerator CheckPulse(Expedition e)
        {
            var detector=e.Fauna.Detector;
            yield return Tap(Key.Digit3);
            Check(e.Pack.ScannerEquipped && e.Tools.Visible,"the handheld detector can be raised at the helm");
            yield return Tap(Key.Digit3);
            Check(e.Pack.Held==Inventory.Tool.None && !e.Tools.Visible,"and put away again with the same key");
            yield return Tap(Key.Tab);
            Check(e.avionics.LifeMap && !e.Pack.Open && !e.Paused && detector.Pulsing && detector.Operating && !detector.Enabled &&
                Mathf.Abs(detector.LoadKW-.28f)<.001f,"Tab at the helm powers one sweep without opening inventory");
            void Advance(int steps)
            {
                for(int i=0;i<steps;i++) detector.Tick(e,e.Fauna,1f/60f);
            }
            Advance(60);
            float sweep=detector.Pulse01;
            yield return Tap(Key.Tab);
            Check(detector.Pulsing && sweep is >.4f and <.7f && detector.Pulse01>=sweep,
                "repeated Tab cannot restart a pulse in progress");
            Advance(90);
            Check(!detector.Pulsing && detector.Holding && !detector.Operating && !detector.Enabled &&
                detector.LoadKW==0 && detector.Count>0,$"sweep holds {detector.Count} real fixes after powering down");
            var nearest=detector[0];
            Advance(420);
            Check(detector.Holding && detector[0].Id==nearest.Id && detector[0].Age>nearest.Age+6.9f &&
                Vector3.Distance(detector[0].Position,nearest.Position)<.01f,"pulse retains the measured fix for review");
            Advance(72);
            Check(!detector.Holding && detector.Count==0 && detector.Pulse01==0,"a stale pulse clears after eight seconds");
            var eye=e.eyes.transform.position;
            var tab=e.avionics.transform.Find("MFD 0").TransformPoint(.064f,.123f,0);
            e.avionics.PointAt(eye,(tab-eye).normalized,true,false);
            Check(!e.avionics.LifeMap && !detector.Enabled,"return from a pulse restores the chart without enabling continuous scans");
            e.systems.Toggle("Instruments");
            yield return Tap(Key.Tab);
            Check(!detector.Pulsing && !detector.Operating && !e.Paused && !e.Pack.Open,
                "unpowered instruments reject a helm pulse without opening inventory");
            e.systems.Toggle("Instruments");
            yield return null;
        }

        static IEnumerator CheckMapFocus(Expedition e,Mouse mouse)
        {
            var mfd=e.avionics.transform.Find("MFD 0");
            var rail=e.avionics.transform.Find("Controls 0");
            Vector2 Project(Transform panel,float x,float y)=>
                e.eyes.WorldToScreenPoint(panel.TransformPoint(x,y,0));
            IEnumerator Click()
            {
                InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Left));
                InputSystem.Update();
                yield return null;
                InputSystem.QueueStateEvent(mouse,new MouseState());
                InputSystem.Update();
                yield return null;
            }
            IEnumerator Open()
            {
                Press(Key.LeftAlt);
                yield return null;
                yield return AimPointer(e,mouse,Project(mfd,0,0));
                yield return Click();
                Check(!e.pointer.MapFocused,"a single chart click keeps the full helm in view");
                yield return Click();
                Press();
                yield return new WaitForSeconds(.4f);
                Check(e.pointer.MapFocused && e.pointer.Free && !e.Paused,
                    "a double click focuses navigation and retains the pointer after Option release");
            }
            var eye=e.eyes.transform.position;
            float Width()=>Vector2.Distance(Project(mfd,-.20f,0),Project(mfd,.20f,0));
            float normal=Width();
            yield return Open();
            Check(Width()>normal*1.2f,"the actual chart occupies more of the focused camera view");
            yield return AimPointer(e,mouse,Project(rail,.032f,0));
            yield return Click();
            Check(e.avionics.WeatherChart && e.pointer.MapFocused,"WX works in the focused chart");
            yield return AimPointer(e,mouse,Project(mfd,.064f,.123f));
            yield return Click();
            Check(e.avionics.LifeMap && e.Fauna.Detector.Enabled,"LIFE controls work after moving the camera");
            yield return AimPointer(e,mouse,Project(mfd,.064f,.123f));
            yield return Click();
            Check(!e.avionics.LifeMap && e.avionics.WeatherChart,"LIFE restores the focused weather chart");
            yield return AimPointer(e,mouse,Project(rail,.032f,0));
            yield return Click();
            yield return AimPointer(e,mouse,Project(mfd,-.165f,.123f));
            yield return Click();
            yield return new WaitForSeconds(.4f);
            Check(!e.pointer.MapFocused && !e.pointer.Free && !e.avionics.WeatherChart &&
                Vector3.Distance(e.eyes.transform.position,eye)<.02f,"BACK returns to the helm and restores mouse look");
            yield return Open();
            yield return Tap(Key.Escape);
            yield return new WaitForSeconds(.4f);
            Check(!e.pointer.MapFocused && !e.pointer.Free && !e.Paused &&
                Vector3.Distance(e.eyes.transform.position,eye)<.02f,"Escape closes a focused panel without pausing flight");
            e.Fauna.Detector.Enabled=false;
        }

        // Where the ephemeris puts a world, apart from everything the pointer
        // reads, so a wrong mark cannot vouch for itself.
        static Vector3 Toward(Expedition e,int world,out float clear)
        {
            var path=e.Path;
            var centre=path.PlanetFrame(Vector3.up)*(float)(OceanWorld.Radius+path.Altitude);
            var apart=BinarySystem.Separation(path.World,world,path.Epoch);
            var line=new Vector3((float)apart.x,(float)apart.y,(float)apart.z)-centre;
            float radius=Mathf.Asin((float)OceanWorld.Radius/line.magnitude)*Mathf.Rad2Deg;
            float limb=Mathf.Asin((float)OceanWorld.Radius/centre.magnitude)*Mathf.Rad2Deg;
            // In radii of the disc. Above one it is whole, below minus one it is gone.
            clear=(Vector3.Angle(line,-centre)-limb)/radius;
            return path.Local(line).normalized;
        }

        static Vector2 OnGlass(Expedition e,Vector3 local) =>
            e.eyes.WorldToScreenPoint(e.eyes.transform.position+Quaternion.Inverse(e.Rotation)*local*100);

        static IEnumerator PressMouse(Mouse mouse,MouseButton button=MouseButton.Left)
        {
            InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(button));
            InputSystem.Update();
            yield return null;
            InputSystem.QueueStateEvent(mouse,new MouseState());
            InputSystem.Update();
            yield return null;
        }

        static IEnumerator CheckWorlds(Expedition e,Action<Orbit> place)
        {
            var home=e.Path;
            var mouse=InputSystem.AddDevice<Mouse>();
            var glass=typeof(HelmPointer).GetField("glass",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            // The whole card has to stand in one pane.
            bool InPane(Rect card)
            {
                var pane=glass.GetValue(e.pointer);
                return e.eyes.pixelRect.Contains(card.min) && e.eyes.pixelRect.Contains(card.max) &&
                    (bool)pane.GetType().GetMethod("Fits").Invoke(pane,new object[]{card.center,card.size*.5f});
            }
            // Earlier freight checks may have left a course.
            e.Map.DropCourse(e);
            int shown=0,hidden=0,open=-1;
            Orbit lane=null;
            for(int side=0;side<4;side++)
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                if(world==e.Path.World) continue;
                place(new Orbit(side*Math.PI/2,.2,home.World));
                var way=Toward(e,world,out float clear);
                if(Mathf.Abs(clear)<1.2f) continue;
                string at=$"{OceanWorld.Name(world)} from {side*90} degrees";
                // Level and over the shoulder, so marks and cards meet every edge of the pane.
                e.StopTurn(Quaternion.LookRotation(way)*Quaternion.Euler(4+side,side*4-7,0));
                Press();
                yield return null;
                yield return null;
                Check(e.pointer.PointedTag.width==0 && e.pointer.DestinationTag.width==0,$"no card stands in the glass unasked, {at}, course {e.Route.DestinationSet}, pointer {e.pointer.Free}");
                Press(Key.LeftAlt);
                yield return null;
                yield return AimPointer(e,mouse,OnGlass(e,Toward(e,world,out _)));
                if(clear<0)
                {
                    Check(e.pointer.Pointed!=world,"a world behind the planet gives nothing away, "+at);
                    hidden++;
                    continue;
                }
                Check(e.pointer.Pointed==world && e.Target==OceanWorld.Name(world) && InPane(e.pointer.PointedTag),
                    $"a visible world answers with its card in one pane, {at}, {e.pointer.PointedTag}");
                shown++;
                if(e.Route.DestinationSet) Check(false,"pointing alone chooses nothing");
                yield return PressMouse(mouse);
                Check(!e.Map.Open && e.Route.DestinationSet && e.Route.TargetWorld==world && e.pointer.Selected && e.pointer.Pointed<0 &&
                    InPane(e.pointer.DestinationTag) && !e.Route.Assisting && !e.Route.Active,"a click makes it the destination without the map, "+at);
                if(e.pointer.WarpButton.width>0)
                {
                    Check(InPane(e.pointer.WarpButton),"the warp action stays in the pane, "+at);
                    if(open<0 && e.Route.Clear && !e.Route.WaitRequired) { open=world; lane=new Orbit(side*Math.PI/2,.2,home.World); }
                }
                else Check(e.pointer.Hint(e).Length>0,"a refusal is said on the card, "+e.pointer.Hint(e));
                e.Map.DropCourse(e);
            }
            Check(shown>3 && hidden>0,$"{shown} worlds in sight and {hidden} behind the planet were tried");
            Check(open>=0,"one of them has an open lane");

            // A swaying turn carries a world through the pane ahead. Its card
            // goes along and does not flutter between two sides.
            place(lane);
            Press();
            yield return null;
            yield return null;
            e.Map.SetCourse(e,open);
            int hops=0;
            Vector2 lean=default;
            float reach=40*Mathf.Min(e.eyes.pixelRect.width/1280f,e.eyes.pixelRect.height/800f);
            for(int i=0;i<=80;i++)
            {
                e.StopTurn(Quaternion.LookRotation(Toward(e,open,out _))*Quaternion.Euler(1,10-.25f*i+i%2*.4f,0));
                yield return null;
                var now=e.pointer.DestinationTag.center-e.pointer.Marker;
                Check(e.pointer.DiscRadius>0 && InPane(e.pointer.DestinationTag),$"the card stays with its world in a turn, step {i}");
                if(i>0 && (now-lean).magnitude>reach) hops++;
                lean=now;
            }
            Check(hops<3,$"the card of {OceanWorld.Name(open)} changed sides {hops} times");
            e.Map.DropCourse(e);

            // The dot alone, then the whole way to warp without the map.
            place(lane);
            Press();
            yield return null;
            Quaternion Dead() => Quaternion.LookRotation(Toward(e,open,out _))*
                Quaternion.Inverse(Quaternion.LookRotation(e.eyes.transform.forward));
            e.StopTurn(Dead());
            yield return null;
            yield return null;
            Check(!e.pointer.Free && e.pointer.Pointed==open && e.pointer.PointedTag.width==0 && e.Target==OceanWorld.Name(open),
                "the dot on a world marks it without a card");
            yield return PressMouse(mouse);
            Check(e.Route.TargetWorld==open && e.pointer.Selected && e.pointer.Free,"a click on the dot selects it");
            yield return PressMouse(mouse,MouseButton.Right);
            Check(!e.pointer.Selected && !e.pointer.Free && e.Route.DestinationSet,"right click closes the action and keeps the course");
            e.Map.DropCourse(e);
            e.StopTurn(Quaternion.LookRotation(Toward(e,open,out _))*Quaternion.Euler(0,12,0));
            Press(Key.LeftAlt);
            yield return null;
            yield return AimPointer(e,mouse,OnGlass(e,Toward(e,open,out _)));
            yield return PressMouse(mouse);
            yield return AimPointer(e,mouse,e.pointer.WarpButton.center);
            Check(e.pointer.OverWarp,"the action waits under its button");
            yield return PressMouse(mouse);
            Check(!e.Map.Open && e.Route.TargetWorld==open && (e.Route.Assisting || e.Route.Active),
                $"two clicks start the warp to {OceanWorld.Name(open)}, {e.Message}");
            Press();
            yield return Tap(Key.J);
            Check(!e.Route.Assisting && !e.Route.Active,"J cancels it");
            e.Map.DropCourse(e);
            InputSystem.RemoveDevice(mouse);
            place(home);
            yield return null;
        }

        static IEnumerator CheckNoWorlds(Expedition e)
        {
            var pose=e.Rotation;
            var mouse=InputSystem.AddDevice<Mouse>();
            Press(Key.LeftAlt);
            yield return null;
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                if(world==OceanWorld.World) continue;
                var sky=new Orbit(e.SurfaceAngle,e.Latitude,OceanWorld.World);
                var apart=BinarySystem.Separation(OceanWorld.World,world,BinarySystem.Time);
                var way=sky.Local(new Vector3((float)apart.x,(float)apart.y,(float)apart.z)).normalized;
                e.StopTurn(Quaternion.LookRotation(way));
                yield return null;
                yield return AimPointer(e,mouse,OnGlass(e,way));
                Check(!e.InOrbit && e.pointer.Seen==0 && e.pointer.Pointed<0 && e.pointer.PointedTag.width==0 &&
                    e.pointer.DestinationTag.width==0,$"in the air {OceanWorld.Name(world)} is only sky");
            }
            Press();
            InputSystem.RemoveDevice(mouse);
            e.StopTurn(pose);
            yield return null;
        }

        static IEnumerator ClickWarp(Expedition e,bool blocked=false)
        {
            // Put a visible world in the windscreen but outside the manual
            // jump cone. An occluded world is addressable by its edge cue.
            var mouse=InputSystem.AddDevice<Mouse>();
            Press(Key.LeftAlt);
            yield return null;
            var camera=e.eyes;
            IEnumerator Click(Vector2 point)
            {
                yield return AimPointer(e,mouse,point);
                var state=new MouseState().WithButton(MouseButton.Left);
                InputSystem.QueueStateEvent(mouse,state);
                InputSystem.Update();
                yield return null;
                InputSystem.QueueStateEvent(mouse,new MouseState());
                InputSystem.Update();
                yield return null;
            }
            var direction=Quaternion.Inverse(e.Rotation)*e.Route.Target;
            var disc=camera.WorldToScreenPoint(camera.transform.position+direction*100);
            if(blocked)
                Check(e.pointer.Free && !e.Route.Clear && e.pointer.DiscRadius==0 &&
                    camera.pixelRect.Contains(e.pointer.DestinationTag.center),"blocked world has an onscreen route cue");
            else
                Check(e.pointer.Free && disc.z>0 && camera.pixelRect.Contains(disc) &&
                    Vector2.Distance(e.pointer.Marker,disc)<2 && e.pointer.DiscRadius>0,"annotation tracks the visible disc before alignment");
            yield return Click(blocked?e.pointer.DestinationTag.center:(Vector2)disc);
            Check(e.pointer.Selected && !e.Route.Active && !e.Route.Assisting &&
                e.pointer.WarpButton.width>0 && camera.pixelRect.Contains(e.pointer.WarpButton.center),
                $"clicking {e.Route.Destination} selects the target without starting warp");
            yield return Click(e.pointer.WarpButton.center);
            Press();
            yield return null;
            InputSystem.RemoveDevice(mouse);
            if(blocked)
                Check(!e.pointer.Free && e.Route.Assisting && e.Route.Waiting && e.Warp==30 && !e.Route.Active,
                    "confirmed occluded route waits at accelerated orbital time");
            else
                Check(!e.pointer.Free && (e.Route.Assisting || e.Route.Active),"clicking warp starts assisted alignment");
        }

        static IEnumerator CheckLifePanel(Expedition e)
        {
            var screen=e.avionics.transform.Find("MFD 2");
            var habitatEye=e.eyes.transform.position;
            string HabitatAt(float x,float y) =>
                e.avionics.PointAt(habitatEye,(screen.TransformPoint(x,y,0)-habitatEye).normalized,true,false);
            var priorHabitat=e.systems.IsOn("Cabin");
            HabitatAt(-.023f,.123f);
            Check(e.avionics.LifeSupport,"habitat opens compartment air and tank gauges");
            yield return new WaitForSeconds(.25f);
            var habitatVertices=screen.GetComponent<MeshFilter>().sharedMesh.vertices;
            Check(habitatVertices.Length>100 && Array.TrueForAll(habitatVertices,
                p=>Mathf.Abs(p.x)<.26f && Mathf.Abs(p.y)<.16f && Mathf.Abs(p.z)<.001f),
                "air and tank gauges stay inside the habitat screen");
            HabitatAt(-.115f,.010f);
            HabitatAt(.124f,-.084f);
            Check(e.systems.IsOn("Cabin")==priorHabitat && e.avionics.LifeSupport,
                "readouts and unavailable service do not switch hidden circuits");
            HabitatAt(-.023f,.123f);
            Check(!e.avionics.LifeSupport,"habitat returns to circuit controls");
        }

        static void CheckPanel(Expedition e,string phase)
        {
            var panel=e.avionics.transform.Find("MFD 0").GetComponent<MeshFilter>().sharedMesh;
            var vertices=panel.vertices;
            Check(vertices.Length>100 && Array.TrueForAll(vertices,p=>Mathf.Abs(p.x)<.26f &&
                Mathf.Abs(p.y)<.16f && Mathf.Abs(p.z)<.001f),
                $"navigation stays lit and all {vertices.Length} vertices stay on the display during {phase}");
        }

        static MarineContact MarineReturn(Expedition e,LifeDetector.Track hit)
        {
            for(int i=0;i<e.Marine.Count;i++)
                if(e.Marine[i].Id==hit.Id) return e.Marine[i];
            throw new InvalidOperationException($"Unknown marine return {hit.Id}");
        }

        static void CheckSweep(Expedition e)
        {
            // Freeze the herd while the beam completes two revolutions, so
            // each measured contact can be matched to its exact source.
            var field=e.Fauna;
            var detector=field.Detector;
            const float dt=LifeDetector.SweepSeconds/60;
            detector.Tick(e,field,dt);
            float start=detector.Bearing;
            for(int i=0;i<15;i++) detector.Tick(e,field,dt);
            Check(detector.Operating && Mathf.Abs(Mathf.DeltaAngle(start,detector.Bearing)-90)<.1f,
                "the life detector covers a quarter turn in 0.6 seconds");
            for(int i=0;i<110;i++) detector.Tick(e,field,dt);
            var seen=new System.Collections.Generic.HashSet<(bool,uint)>();
            int named=0;
            for(int i=0;i<detector.Count;i++)
            {
                var hit=detector[i];
                if(!seen.Add((hit.Marine,hit.Id))) throw new InvalidOperationException($"Duplicate LIFE contact {hit.Id}");
                if(hit.Marine)
                {
                    var fish=MarineReturn(e,hit);
                    var offset=e.Rotation*fish.Position;
                    float azimuth=Mathf.Atan2(offset.x,offset.z)*Mathf.Rad2Deg-e.Attitude.x;
                    bool close=offset.magnitude<=LifeDetector.IdentificationRange;
                    if(offset.magnitude>e.ObservedHull.WildlifeRange || Vector3.Distance(hit.Position,fish.Position)>.02f ||
                        Mathf.Abs(hit.Range-new Vector2(offset.x,offset.z).magnitude)>.02f ||
                        Mathf.Abs(Mathf.DeltaAngle(azimuth,hit.Bearing))>.1f || !hit.HasPrevious ||
                        Mathf.Abs(hit.Depth-fish.Depth)>.02f || Mathf.Abs(hit.Speed-fish.Speed)>.01f ||
                        hit.Name!=(close?fish.Name:null) || hit.Activity!=(close?fish.Activity:null) || hit.Animal.HasValue)
                        throw new InvalidOperationException($"Invalid aquatic LIFE return {hit.Id} at {hit.Depth:F1} m depth");
                    if(close) named++;
                    continue;
                }
                int j=0;
                while(j<field.Count && field[j].Id!=hit.Id) j++;
                if(j==field.Count)
                    throw new InvalidOperationException($"Unknown LIFE contact {hit.Id}");
                var animal=field[j];
                Vector3 delta=e.Rotation*animal.Position;
                float range=new Vector2(delta.x,delta.z).magnitude;
                float bearing=Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg-e.Attitude.x;
                bool identify=delta.magnitude<=LifeDetector.IdentificationRange;
                if(identify)
                {
                    named++;
                    var forward=e.Rotation*animal.Forward;
                    float heading=Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg;
                    var step=animal.Travel;
                    float course=animal.Speed<=.05f ? heading :
                        (Mathf.Atan2(animal.Direction.x,animal.Direction.y)+Mathf.Atan2(step.x,step.y))*Mathf.Rad2Deg;
                    string role=LifeDetector.Place(animal);
                    string diet=animal.Predator?"HUNTS GRAZERS":
                        "FAVORS "+FloraLineage.For(OceanWorld.World,animal.BodyPlan==0?3:2,0).SpeciesName.ToUpperInvariant();
                    if(hit.Animal is not LifeDetector.Profile profile || profile.Predator!=animal.Predator ||
                        profile.Role!=role || profile.Stage!=animal.Age.ToString().ToUpperInvariant() ||
                        profile.Years!=animal.AgeYears || profile.Diet!=diet)
                        throw new InvalidOperationException($"Wrong LIFE profile for {animal.Name} {animal.Id}, expected {animal.Age}, {role}, {diet}");
                    bool eating=animal.Predator?animal.Feeding:animal.Graze>.75f;
                    string observed=eating && !string.IsNullOrEmpty(animal.FeedingOn)?"EATING "+animal.FeedingOn.ToUpperInvariant():
                        animal.Act==FaunaAct.Drink?"DRINKING":detector.Observe(animal);
                    if(hit.Activity!=observed || !(Mathf.Abs(Mathf.DeltaAngle(hit.Heading,heading))<.1f &&
                        Mathf.Abs(Mathf.DeltaAngle(hit.Course,course))<.1f))
                        throw new InvalidOperationException($"Invalid {animal.Name} reading {hit.Activity}, heading {hit.Heading:F1}/{heading:F1}, " +
                            $"course {hit.Course:F1}/{course:F1}, speed {animal.Speed:F2}, food {animal.FeedingOn}");
                }
                if(delta.magnitude>e.ObservedHull.WildlifeRange || Vector3.Distance(hit.Position,animal.Position)>.02f ||
                    Mathf.Abs(hit.Range-range)>.02f || Mathf.Abs(Mathf.DeltaAngle(bearing,hit.Bearing))>.1f ||
                    Mathf.Abs(hit.Speed-animal.Speed)>.01f || hit.Age>LifeDetector.SweepSeconds+.01f ||
                    !hit.HasPrevious || (identify?hit.Name!=animal.Name:hit.Name!=null || hit.Activity!=null || hit.Animal.HasValue))
                    throw new InvalidOperationException($"Invalid LIFE return {hit.Id} at {hit.Range:F1} m, {hit.Bearing:F1}° vs {range:F1} m, {bearing:F1}°");
            }
            bool company=false, reached=false;
            for(int i=0;i<field.Count;i++)
            {
                company|=field[i].Position.magnitude<LifeDetector.IdentificationRange-6;
                reached|=field[i].Position.magnitude<e.ObservedHull.WildlifeRange-10;
            }
            Check((named>0 || !company) && (seen.Count>0 || !reached) && seen.Count<=field.Count+e.Marine.Count,
                $"life detector tracks {seen.Count} visible animals out of {field.Count+e.Marine.Count}, {named} close enough to identify");
        }

        static bool StreamedFloor(Vector3 point)
        {
            var hits=Physics.RaycastAll(point+5*Vector3.up,Vector3.down,10);
            foreach(var hit in hits)
            {
                if(hit.collider is not MeshCollider tile || tile.name!="Ocean island" ||
                    Mathf.Abs(hit.point.y-point.y)>.015f) continue;
                var surface=tile.GetComponent<MeshRenderer>();
                if(surface && surface.enabled && surface.sharedMaterial && surface.sharedMaterial.shader.isSupported &&
                    tile.sharedMesh==tile.GetComponent<MeshFilter>().sharedMesh) return true;
            }
            Debug.Log($"Expected terrain at {point:F4}, contacts {hits.Length}");
            foreach(var hit in hits)
            {
                var c=hit.collider;
                var filter=c.GetComponent<MeshFilter>();
                var renderer=c.GetComponent<MeshRenderer>();
                Debug.Log($"{c.name} hit {hit.point:F4}, rendered {renderer && renderer.enabled}, " +
                    $"same surface {filter && c is MeshCollider tile && filter.sharedMesh==tile.sharedMesh}");
            }
            return false;
        }

        static void CheckGroundObserver(Expedition e)
        {
            int origin=OceanWorld.World;
            var motor=e.GetComponent<CharacterController>();
            e.StopTurn(Quaternion.identity);
            Station(e,Expedition.Station.Walking);
            motor.enabled=false;
            void Walk(int world,int east,int north,params int[] samples)
            {
                OceanWorld.World=world;
                Check(OceanWorld.TryLand(east,north,out float deck,out _),$"{e.Route.Origin} land at ({east}, {north})");
                e.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,deck,Vector3.zero);
                foreach(int x in samples)
                {
                    OceanWorld.TryLand(east+x,north,out float current,out _);
                    float y=current-deck-1.096f;
                    e.transform.position=x>0 ? new Vector3(x,y,0) : Vector3.zero;
                    for(int frame=0;frame<(x==0?25:7);frame++) e.weather.Simulate(e,1f/60);
                    Physics.SyncTransforms();
                    Check(Mathf.Abs(e.weather.GroundObserver.x-x)<.2f &&
                        OceanWorld.TryFloor(east+x,north,out float floor) && Mathf.Abs(floor-y-deck)<.002f &&
                        OceanWorld.TryFloor(east,north,out float parked) && Mathf.Abs(parked-deck+1.096f)<.002f &&
                        StreamedFloor(new(x,y,0)) && StreamedFloor(new(0,-1.096f,0)),
                        $"{e.Route.Origin} ground and collision under observer at {x} m and parked hull");
                }
            }
            try
            {
                foreach(int world in new[]{0,1})
                {
                    // Both ends of the walk must be on land in this world's terrain.
                    const int distance=560;
                    int north=5248;
                    for(;north<65000;north+=128)
                        if(OceanWorld.TryLand(world,0,north,out _,out _) &&
                            OceanWorld.TryLand(world,distance,north,out _,out _)) break;
                    Check(north<65000,$"world {world} has dry ground at both ends of a {distance} m walk");
                    Walk(world,0,north,0,distance,0);
                }
                // Cross a recycled collider slot at 486 m, then double back.
                Walk(1,-4032,-122816,0,6,130,252,302,330,428,486,525,392,130,18,330,525);
            }
            finally
            {
                OceanWorld.World=origin;
                Station(e,Expedition.Station.Helm);
            }
        }

        static void CheckFamilies(FaunaField animals)
        {
            for(int i=0;i<animals.Count;i++)
            {
                var a=animals[i];
                int kin=0;
                for(int j=0;j<animals.Count;j++)
                {
                    var other=animals[j];
                    if(other.Herd!=a.Herd) continue;
                    kin++;
                    if(other.Species!=a.Species || i!=j && a.Rank==other.Rank)
                        throw new InvalidOperationException($"Invalid family {a.Herd} for {a.Name} {a.Id}");
                }
                bool dependent=a.Age is FaunaAge.Juvenile or FaunaAge.Adolescent;
                if((uint)a.Species>=FaunaKinds.Count || kin!=a.FamilySize || kin>FaunaPopulation.MaxFamily ||
                    !(a.AgeYears>=0 && a.AgeYears<a.LifespanYears && a.Maturity is >=0 and <=1 && a.Vitality is >0 and <=1) ||
                    a.Predator!=(a.Role==FaunaRole.Hunter) || a.Predator && kin>4 ||
                    (a.Predator || dependent) && a.Sentinel || !a.Predator && dependent!=(a.Role==FaunaRole.Dependent))
                    throw new InvalidOperationException($"Invalid animal {a.Id}, species {a.Species}, {a.Age} {a.AgeYears:F2} years, " +
                        $"{a.Role} with {kin}/{a.FamilySize} in family {a.Herd}");
            }
        }

        // Trunks are solid only near a player. Nobody further out may stand in one.
        static void CheckWoods(FaunaField animals,FloraField plants,int world)
        {
            int far=0;
            for(int i=0;i<animals.Count;i++)
            {
                var a=animals[i];
                if(a.Position.magnitude>56) far++;
                if(plants.Stem(a.East,a.North,.4f*a.Scale,out double x,out double z))
                    throw new InvalidOperationException($"{a.Name} at {a.Position} stands in the tree at {x:F1} {z:F1} on world {world}");
            }
            Check(true,$"none of {animals.Count} animals on world {world} stands in a tree, {far} of them beyond the solid trunks");
        }

        // Build 0057, shot 0038: a Tidecrown with its hind half in a trunk that had
        // turned solid around it, unable to take a step.
        static void CheckCaught(Expedition e,FaunaField animals,FloraField plants)
        {
            var hidden=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public;
            var herd=(Array)typeof(FaunaField).GetField("animals",hidden).GetValue(animals);
            // The clock has just gone back. The herd takes its places for that hour first.
            for(int i=0;i<240;i++) animals.Tick(1f/60,false);
            int chosen=-1;
            double stemX=0,stemZ=0;
            float near=float.PositiveInfinity;
            for(int i=0;i<animals.Count;i++)
            {
                var a=animals[i];
                if(a.Predator || a.Position.magnitude>=near || !plants.Stem(a.East,a.North,45,out double x,out double z) ||
                    !OceanWorld.TryFloor(x+.5,z,out _)) continue;
                (chosen,stemX,stemZ,near)=(i,x,z,a.Position.magnitude);
            }
            if(chosen<0) { Debug.Log("No tree near the herd"); return; }
            uint id=animals[chosen].Id;
            object animal=herd.GetValue(chosen);
            var pose=animal.GetType().GetField("pose",hidden);
            var contact=(FaunaContact)pose.GetValue(animal);
            (contact.East,contact.North,contact.Speed)=(stemX+.5,stemZ,0);
            pose.SetValue(animal,contact);
            herd.SetValue(animal,chosen);
            float gap=0,free=0,held=0;
            for(int tick=1;tick<=60*90 && free==0;tick++)
            {
                animals.Tick(1f/60,false);
                for(int i=0;i<animals.Count;i++)
                    if(animals[i].Id==id) gap=(float)Math.Sqrt(Math.Pow(animals[i].East-stemX,2)+Math.Pow(animals[i].North-stemZ,2));
                if(tick==1) held=gap;
                if(gap>2) free=tick/60f;
            }
            Check(held<1 && free>0,$"an animal caught {held:F1} m from the middle of a tree walks out of it, {gap:F1} m away after {free:F1} s");
        }

        // Why nobody has eaten: the hour, the ground under them or the plants.
        static void Fasting(FaunaField animals,FloraField plants)
        {
            const System.Reflection.BindingFlags hidden=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public;
            var herd=(Array)typeof(FaunaField).GetField("animals",hidden).GetValue(animals);
            var lodes=new System.Collections.Generic.List<Lode>();
            for(int i=0;i<animals.Count;i++)
            {
                var a=animals[i];
                object animal=herd.GetValue(i), member=animal.GetType().GetField("member",hidden).GetValue(animal), mind=animal.GetType().GetField("mind",hidden).GetValue(animal);
                float height=OceanWorld.Height(a.East,a.North);
                Strata.Near(OceanWorld.World,a.East,a.North,20,lodes);
                bool food=plants.FindFood(in a,height,Vector3.up,double.PositiveInfinity,0,out var root,true);
                Debug.Log(FormattableString.Invariant($"FASTING {a.Name} {a.Age} at {a.Position}, {height:F1} m above the sea, hungry {member.GetType().GetField("hungry",hidden).GetValue(member)}, act {mind.GetType().GetField("act",hidden).GetValue(mind)}, rest {a.Rest:F2}, poison {Strata.Outcrop(a.East,a.North,height,lodes):F2} of {lodes.Count} bodies, sand {Strata.Sand(OceanWorld.World,a.East,a.North,height):F2}, floor {OceanWorld.TryFloor(a.East,a.North,out _)}, resident {plants.Resident(a.East,a.North)}, food {food} {root.name}"));
            }
        }

        static void CheckHerd(Expedition e,FloraField plants)
        {
            var animals=e.Fauna;
            var lookout=new System.Collections.Generic.Dictionary<uint,uint>();
            // A herd with a single adult has nobody to take over from it.
            var adults=new System.Collections.Generic.HashSet<(uint herd,uint id)>();
            var relays=new System.Collections.Generic.HashSet<uint>();
            bool handedOff=false;
            const string favourite="Ribbon Sedge";
            int meals=0,preferred=0;
            float gap=0;
            // The herd lives by the clock, so the clock runs while someone sits
            // near it. Roots exist only close to an observer.
            double clock=BinarySystem.Time;
            Station(e,Expedition.Station.Walking);
            e.GetComponent<CharacterController>().enabled=false;
            // Up to three rounds of a herd's day. For most of one nobody stands watch.
            for(int tick=0;tick<84000;tick++)
            {
                if(tick%600==0)
                {
                    int lead=0;
                    while(lead<animals.Count-1 && animals[lead].Predator) lead++;
                    var at=animals[lead].Position;
                    var seat=at-Vector3.ProjectOnPlane(at,Vector3.up).normalized*24;
                    if(Physics.Raycast(seat+Vector3.up*20,Vector3.down,out var ground,40,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) seat=ground.point;
                    e.transform.position=seat;
                    e.weather.Simulate(e,1f/30);
                    // Unseen patches are full grown at once. Drawn ones take half a second.
                    for(int i=0;i<36;i++) plants.Refresh(false);
                    Physics.SyncTransforms();
                }
                BinarySystem.Advance(1/30d);
                animals.Tick(1f/30,false);
                for(int i=0;i<animals.Count;i++)
                {
                    var a=animals[i];
                    if(a.Predator) continue;
                    if(a.Age==FaunaAge.Adult && adults.Add((a.Herd,a.Id)))
                        foreach(var other in adults) if(other.herd==a.Herd && other.id!=a.Id) relays.Add(a.Herd);
                    if(a.Sentinel && a.Watching && !a.Running)
                    {
                        if(a.Age is FaunaAge.Juvenile or FaunaAge.Adolescent)
                            throw new InvalidOperationException($"Dependent {a.Id} stood watch for herd {a.Herd}");
                        if(lookout.TryGetValue(a.Herd,out uint previous)) handedOff|=previous!=a.Id;
                        lookout[a.Herd]=a.Id;
                    }
                    if(!a.Feeding || a.Graze<.75f) continue;
                    var muzzle=a.Direction*(a.Scale*(a.BodyPlan==0?1.30f:1.04f));
                    float reach=Vector2.Distance(muzzle,a.Plant);
                    if(string.IsNullOrEmpty(a.FeedingOn) || !plants.HasForage(in a) || !(reach<.30f) || a.Running)
                        throw new InvalidOperationException($"{a.Name} {a.Id} grazing on {a.FeedingOn} at {a.Position}, muzzle gap {reach:F2} m");
                    gap=Mathf.Max(gap,reach);
                    meals++;
                    if(a.FeedingOn==favourite) preferred++;
                }
                if(handedOff && preferred>0) break;
            }
            double watched=BinarySystem.Time-clock;
            BinarySystem.Reset(clock);
            Station(e,Expedition.Station.Helm);
            e.weather.Simulate(e,1f/30);
            Check(handedOff || relays.Count==0,$"{e.Route.Origin} lookouts rotate within a herd across {lookout.Count} observed family groups, {relays.Count} of them with two adults, in {watched:F0} s");
            if(preferred==0) Fasting(animals,plants);
            Check(preferred>0,$"{e.Route.Origin} grazing on live {favourite} verified in {preferred} of {meals} feeding samples, maximum reach error {gap:F2} m");
        }

        // Ferndivers freeze and dive each on its own, and Ledgehorns climb. Neither
        // runs with a herd, so the first animal has to be a grazer with company.
        static bool LeadsHerd(FaunaField animals)
        {
            if(animals.Count==0 || animals[0].Predator || animals[0].Species is FaunaKinds.Ferndiver or FaunaKinds.Ledgehorn) return false;
            for(int i=1;i<animals.Count;i++) if(animals[i].Herd==animals[0].Herd) return true;
            return false;
        }

        // A clearing with a view of a herd is not one beside it. Ask the atlas where
        // the grazers of Vesper stand at this hour, the nearest squares first.
        static System.Collections.Generic.IEnumerable<LandingSite> BesideGrazers(LandingSite from)
        {
            var squares=new System.Collections.Generic.List<(int x,int z)>();
            for(int x=-6;x<=6;x++) for(int z=-6;z<=6;z++) squares.Add((x,z));
            squares.Sort((a,b)=>(a.x*a.x+a.z*a.z).CompareTo(b.x*b.x+b.z*b.z));
            foreach(var (x,z) in squares)
            {
                uint deme=LifeAtlas.DemeAt(from.East+x*LifeAtlas.Breadth,from.North+z*LifeAtlas.Breadth);
                LifeAtlas.Survey(deme);
                foreach(var h in new System.Collections.Generic.List<HerdHome>(LifeAtlas.Herds(deme)))
                {
                    if(h.species is not (FaunaKinds.Reedhart or FaunaKinds.Tidecrown or FaunaKinds.Frostback) ||
                        !LifeScript.Where(h,LifeClock.Now,out var plan) || plan.Moving) continue;
                    if(BesideHerd(plan,out var site)) yield return site;
                }
            }
        }

        static bool BesideHerd(HerdPlan plan,out LandingSite site)
        {
            for(int k=0;k<48;k++)
            {
                double angle=k*2.399963,reach=70+2*k;
                int e=(int)Math.Round((plan.East+reach*Math.Sin(angle))/OceanWorld.Spacing)*OceanWorld.Spacing;
                int n=(int)Math.Round((plan.North+reach*Math.Cos(angle))/OceanWorld.Spacing)*OceanWorld.Spacing;
                float y=OceanWorld.Height(e,n);
                if(y<3 || !LandingSite.Survey(OceanWorld.World,e,n,y,out site,out _)) continue;
                return true;
            }
            site=default;
            return false;
        }

        static void CheckAlarmRelay(Expedition e)
        {
            var animals=e.Fauna;
            // Approach a lookout from beyond its companions' direct detection
            // radius. A second runner with no direct sighting proves the relay.
            Station(e,Expedition.Station.Walking);
            e.GetComponent<CharacterController>().enabled=false;
            bool relayed=false;
            for(int i=0;i<animals.Count && !relayed;i++)
            {
                var watcher=animals[i];
                if(watcher.Predator || watcher.Running || watcher.Species is FaunaKinds.Ferndiver or FaunaKinds.Ledgehorn || watcher.Position.magnitude>320) continue;
                // Someone who appears and stands still is fled from at six tenths
                // of the distance at which a walker is.
                float leave=.6f*FaunaTemper.Of(watcher.Species).Leave;
                for(int angle=0;angle<360;angle+=30)
                {
                    var site=watcher.Position+Quaternion.Euler(0,angle,0)*Vector3.forward*(.85f*leave);
                    if(site.sqrMagnitude<100 || !Physics.Raycast(site+Vector3.up*8,Vector3.down,out var floor,12,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || floor.normal.y<.8f) continue;
                    int mate=-1;
                    for(int j=0;j<animals.Count;j++)
                    {
                        var other=animals[j];
                        if(j!=i && other.Herd==watcher.Herd && !other.Running &&
                            Vector3.Distance(other.Position,watcher.Position)<22 &&
                            Vector3.Distance(other.Position,floor.point)>1.12f*leave) { mate=j; break; }
                    }
                    if(mate<0) continue;
                    e.transform.position=floor.point;
                    bool direct=false;
                    for(int frame=0;frame<120 && !relayed;frame++)
                    {
                        animals.Tick(1f/30,false);
                        var runner=animals[mate];
                        if(runner.Alert.sqrMagnitude>0) break;
                        relayed=direct && runner.Running;
                        // Whoever of them sees the person first gives the alarm.
                        for(int j=0;j<animals.Count;j++) direct|=j!=mate && animals[j].Herd==watcher.Herd && animals[j].Alert.sqrMagnitude>.5f;
                    }
                    break;
                }
            }
            Station(e,Expedition.Station.Helm);
            Check(relayed,"a nearby lookout alerts a herd mate beyond direct detection range");
        }

        static void CheckHerdRecovery(Expedition e,FloraField plants)
        {
            const float dt=1f/60;
            // They run farther than they used to and walk back in a file.
            const int withdraw=72,end=6600,required=30;
            var animals=e.Fauna;
            // Arrive has already run 30 of the startup ticks. Keep the same
            // family and its accumulated food and watch history through flight.
            plants.Refresh(true);
            Physics.SyncTransforms();
            for(int i=30;i<63;i++) animals.Tick(dt,false);
            uint herd=animals[0].Herd;
            var family=new System.Collections.Generic.Dictionary<uint,(Vector3 anchor,int still,double east,double north,float phase)>();
            for(int i=0;i<animals.Count;i++)
                if(animals[i].Herd==herd) family.Add(animals[i].Id,(animals[i].Position,0,animals[i].East,animals[i].North,animals[i].Phase));
            var runners=new System.Collections.Generic.HashSet<uint>();
            var strides=new System.Collections.Generic.List<float>();
            bool calm=false;
            int longest=0,settled=0,best=0,first=-1;
            uint stalled=0;
            // A brief approach used to leave two animals trying to
            // regroup in place for 20 seconds after the walker left.
            int pairs=0,trailAge=0;
            float alignment=0,bent=0,trailing=0;
            bool recovered=false;
            double trailX=0,trailZ=0;
            Vector3 back=Vector3.zero,charge=Vector3.zero;
            double clock=BinarySystem.Time;
            for(int frame=-4200;frame<end;frame++)
            {
                BinarySystem.Advance(dt); // The herd lives by the clock
                if(frame==0)
                {
                    Station(e,Expedition.Station.Walking);
                    e.GetComponent<CharacterController>().enabled=false;
                    // Walk up to the one with the most company. A grazing herd is
                    // spread so wide that nobody may stand at its middle.
                    Vector3 centre=Vector3.zero;
                    int most=-1;
                    for(int i=0;i<animals.Count;i++)
                    {
                        if(animals[i].Herd!=herd) continue;
                        int company=0;
                        for(int j=0;j<animals.Count;j++)
                            if(animals[j].Herd==herd && Vector3.Distance(animals[i].Position,animals[j].Position)<12) company++;
                        if(company>most) (most,centre)=(company,animals[i].Position);
                    }
                    // He comes from outside. Someone among them would scatter them.
                    var inward=Vector3.ProjectOnPlane(centre,Vector3.up).normalized;
                    var middle=centre;
                    for(int i=0;i<animals.Count;i++)
                    {
                        float ahead=Vector3.Dot(animals[i].Position-middle,inward);
                        if(animals[i].Herd==herd && Vector3.Distance(animals[i].Position,middle)<18 && ahead<Vector3.Dot(centre-middle,inward)) centre=middle+inward*ahead;
                    }
                    var approach=centre-inward*5;
                    if(!Physics.Raycast(approach+Vector3.up*5,Vector3.down,out var hit,10,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                        throw new InvalidOperationException($"No walkable support near family at {centre}");
                    e.transform.position=hit.point;
                    e.weather.Simulate(e,dt);
                    for(int i=0;i<36;i++) plants.Refresh(false);
                    Physics.SyncTransforms();
                    back=hit.point-inward*15;
                    charge=inward;
                }
                // A spread herd only watches someone who stands there. He runs at them.
                if(frame>0 && frame<withdraw) e.transform.position+=charge*(5*dt);
                if(frame==withdraw)
                {
                    // He steps back and watches. Grass far from everyone is not kept.
                    if(Physics.Raycast(back+Vector3.up*10,Vector3.down,out var ground,20,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) back=ground.point;
                    e.transform.position=back;
                    e.weather.Simulate(e,dt);
                }
                int kills=animals.PredationCount;
                animals.Tick(dt,false);
                // A hunter can take a family member at any time, also while
                // they flee the walker. Require both a matching carcass and
                // its feeding hunter on that tick.
                if(animals.PredationCount>kills)
                {
                    for(int i=0;i<animals.CarcassCount;i++)
                    {
                        var victim=animals.Carcass(i);
                        if(!victim.Dead || victim.Herd!=herd || !family.ContainsKey(victim.Id)) continue;
                        for(int j=0;j<animals.Count;j++)
                        {
                            var hunter=animals[j];
                            if(!hunter.Predator || hunter.Quarry!=victim.Id || hunter.Hunt!=HuntPhase.Feeding) continue;
                            family.Remove(victim.Id);
                            runners.Remove(victim.Id);
                            Debug.Log($"PASS {hunter.Name} caught {victim.Id} at tick {frame}, {family.Count} survivors");
                            break;
                        }
                    }
                }
                bool watching=false,grazing=false,busy=false;
                int present=0;
                for(int i=0;i<animals.Count;i++)
                {
                    var a=animals[i];
                    if(!family.TryGetValue(a.Id,out var state)) continue;
                    present++;
                    var travel=new Vector2((float)(a.East-state.east),(float)(a.North-state.north))/dt;
                    var right=new Vector2(a.Direction.y,-a.Direction.x);
                    var reported=a.Speed*(a.Direction*a.Travel.y+right*a.Travel.x);
                    if((travel-reported).magnitude>.02f || !(a.Rest is >=0 and <=1) ||
                        a.Rest>0 && (travel.sqrMagnitude>.001f || Mathf.Abs(a.TurnRate)>.01f))
                        throw new InvalidOperationException($"Animal {a.Id} actual velocity {travel}, reported {reported}, rest {a.Rest:F2} at tick {frame}");
                    state.east=a.East;
                    state.north=a.North;
                    if(a.Speed>=3.5f)
                    {
                        const float tau=2*Mathf.PI;
                        strides.Add(Mathf.Repeat(a.Phase-state.phase,tau)/(dt*tau));
                    }
                    state.phase=a.Phase;
                    if(a.Running && frame>=0 && a.Speed>1)
                    {
                        runners.Add(a.Id);
                        if(frame>=60 && frame<180)
                        for(int j=i+1;j<animals.Count;j++)
                        {
                            var mate=animals[j];
                            if(mate.Herd!=herd || !mate.Running || mate.Speed<=1) continue;
                            alignment+=Vector2.Dot(a.Direction,mate.Direction);
                            pairs++;
                        }
                        // Measure a running stride. The first push-off can stay
                        // on the same roots while the animal turns in place.
                        if(bent==0 && a.Speed>3)
                        {
                            float pressure=plants.BrushAt(a.East,a.North).magnitude;
                            if(pressure>.03f) { bent=pressure; trailX=a.East; trailZ=a.North; }
                        }
                    }
                    busy|=a.Running || a.Regrouping;
                    watching|=a.Sentinel && a.Watching;
                    grazing|=a.Graze>.75f && (a.Feeding ? plants.HasForage(in a) : a.Act==FaunaAct.Graze);
                    if(!a.Regrouping || (a.Position-state.anchor).sqrMagnitude>.25f*.25f)
                        state=(a.Position,0,a.East,a.North,a.Phase);
                    else if(++state.still>longest) { longest=state.still; stalled=a.Id; }
                    family[a.Id]=state;
                }
                if(present<2 || present!=family.Count)
                    throw new InvalidOperationException($"Vesper family {herd} has {present}/{family.Count} members at tick {frame}, " +
                        $"{animals.PredationCount-kills} hunted and {animals.CarcassCount} carcasses, {animals.Count} animals");
                if(bent>0 && !recovered)
                {
                    bool clear=true;
                    for(int i=0;i<animals.Count;i++)
                    {
                        var a=animals[i];
                        double x=a.East-trailX,z=a.North-trailZ;
                        if(x*x+z*z<1.6*1.6) { clear=false; break; }
                    }
                    float pressure=plants.BrushAt(trailX,trailZ).magnitude;
                    // Mates who linger can outlast the bent grass, so keep the strongest reading.
                    if(!clear) trailAge=0;
                    else if(++trailAge==1) trailing=Mathf.Max(trailing,pressure);
                    else if(trailAge==180) recovered=pressure<.005f && trailing>.005f;
                }
                if(frame<0) calm|=watching && grazing;
                if(frame<=withdraw) continue;
                settled=watching && grazing && !busy?settled+1:0;
                best=Math.Max(best,settled);
                if(settled==required && first<0) first=frame-required+1;
            }
            BinarySystem.Reset(clock);
            strides.Sort();
            float median=strides.Count>0?strides[strides.Count/2]:0;
            float fastest=strides.Count>0?strides[strides.Count-1]:0;
            Check(strides.Count>30 && median is >=1.6f and <=2.25f && fastest<=2.5f,
                $"sprint cadence across {strides.Count} frames, median {median:F2} and peak {fastest:F2} cycles/s");
            // Up to fourteen graze over forty metres. The ones he runs between part round him.
            Check(pairs>=20 && alignment/pairs>.35f,
                $"family runs together across {pairs} paired strides with mean heading agreement {alignment/Math.Max(1,pairs):F2}");
            Check(recovered,$"grass bends {bent:F3}, retains {trailing:F3} after the herd passes and recovers within three seconds");
            string recovery=first<0
                ? $"no recovery in {(end-withdraw)*dt:F2} s, best watch and feeding streak {best}/{required} ticks"
                : $"watch and feeding resumed after {(first-withdraw)*dt:F2} s";
            Check(calm && runners.Count>=2 && longest<300 && first>withdraw,
                $"Vesper family {herd} calm {calm}, {runners.Count}/{family.Count} fled, {recovery}, " +
                $"longest stalled regroup {longest*dt:F2} s for {stalled}");
        }

        static void CheckFauna(Expedition e)
        {
            var shader=Resources.Load<Shader>("FaunaRig");
            Check(shader && shader.isSupported && !ShaderUtil.ShaderHasError(shader),"native fauna shader is available");
            var fishSkin=Resources.Load<Shader>("MarineSkin");
            Check(fishSkin && fishSkin.isSupported && !ShaderUtil.ShaderHasError(fishSkin),"marine skin shader is available");
            int origin=OceanWorld.World;
            var animals=e.Fauna;
            var radar=animals.Detector;
            var plants=e.weather.GetComponent<FloraField>();
            bool enabled=radar.Enabled;
            var motor=e.GetComponent<CharacterController>();
            var home=LandingSite.Current;
            void Arrive(double north,float altitude,double east=0)
            {
                e.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,altitude,Vector3.zero);
                for(int i=0;i<55;i++)
                {
                    e.weather.Simulate(e,1f/60);
                    plants.Refresh(false);
                }
                Physics.SyncTransforms();
                for(int i=0;i<30;i++)
                {
                    e.Marine.Tick(1f/60,false);
                    animals.Tick(1f/60,false);
                }
            }
            try
            {
                e.StopTurn(Quaternion.identity);
                foreach(int world in new[]{0,1})
                {
                    OceanWorld.World=world;
                    radar.Enabled=true;
                    Arrive(world==0?1000:50000,2);
                    Check(animals.Count==0,$"world {world} open water has no land animals");
                    radar.Tick(e,animals,LifeDetector.SweepSeconds);
                    for(int i=0;i<radar.Count;i++)
                        if(!radar[i].Marine || MarineReturn(e,radar[i]).Depth<=0)
                            throw new InvalidOperationException($"Stale open-water return {radar[i].Id}");
                    if(world==0)
                    {
                        var species=new System.Collections.Generic.HashSet<MarineSpecies>();
                        for(int i=0;i<e.Marine.Count;i++)
                        {
                            var a=e.Marine[i];
                            if(!(a.Depth>0) || !OceanWorld.TryFloor(a.East,a.North,out var bed) ||
                                a.Position.y+e.Local.Position.y<=bed || !float.IsFinite(a.Phase))
                                throw new InvalidOperationException($"Invalid {a.Name} at {a.Position}, depth {a.Depth} m");
                            species.Add(a.Species);
                        }
                        // Deep water feeds few homes, so not every kind is near.
                        Check(species.Count>1 && species.Contains(MarineSpecies.Ridgewhale) && radar.Count>0,
                            $"Vesper open water has {e.Marine.Count} swimmers, {species.Count} species and {radar.Count} scanner returns");
                        CheckSweep(e);
                    }
                    if(world==1)
                    {
                        // No herds and no sea life. Dewnecks live in gardens on the damp rim
                        // of a salt pan, outside the herd field. DewneckChecks counts this one.
                        const int rimEast=1317600,rimNorth=-2734512;
                        Check(OceanWorld.TryLand(rimEast,rimNorth,out float deck,out _),"the Ochre pan rim has ground to land on");
                        Arrive(rimNorth,deck,rimEast);
                        // One of the nine squares around the pilot is surveyed for each drawn frame.
                        for(int i=0;i<9;i++) plants.Refresh(true);
                        int necks=0;
                        foreach(var rim in plants.rims) necks+=rim?.garden?.Length??0;
                        radar.Tick(e,animals,LifeDetector.SweepSeconds);
                        Check(necks>0 && animals.Count==0 && e.Marine.Count==0 && radar.Count==0,
                            $"Ochre pan rim has {necks} Dewnecks, {animals.Count} herd animals, {e.Marine.Count} swimmers and {radar.Count} scanner returns");
                        continue;
                    }
                    // A safe clearing need not have a herd within the active field.
                    // The flight and alarm checks need grazers that run together.
                    var spot=home;
                    Arrive(spot.North,spot.Deck,spot.East);
                    int landings=1;
                    if(!LeadsHerd(animals))
                        foreach(var site in BesideGrazers(home))
                        {
                            spot=site;
                            landings++;
                            Arrive(spot.North,spot.Deck,spot.East);
                            if(LeadsHerd(animals) || landings>40) break;
                        }
                    if(!LeadsHerd(animals))
                    {
                        Check(false,$"world {world} has no grazing herd after {landings} landings");
                        continue;
                    }
                    double east=spot.East,north=spot.North;
                    float altitude=spot.Deck;
                    CheckFamilies(animals);
                    var ids=new System.Collections.Generic.HashSet<uint>();
                    int suitable=0;
                    for(int i=0;i<animals.Count;i++)
                    {
                        var a=animals[i];
                        float ground=a.Position.y+altitude;
                        bool supported=OceanWorld.TryFloor(a.East,a.North,out float bed) && Mathf.Abs(bed-ground)<.02f;
                        if(!ids.Add(a.Id) || !supported || !float.IsFinite(a.Phase) ||
                            !(a.Normal.y>.75f && a.Scale>0 && a.Forward.sqrMagnitude>.99f) ||
                            ground+OpenOcean.Draft<=OceanWorld.Waterline(a.East,a.North) ||
                            OceanWorld.OverlapsRock(a.East,a.North,1))
                            throw new InvalidOperationException($"Invalid {a.Name} pose or support at {a.Position} on world {world}");
                        if(a.Predator) continue;
                        var site=Habitat.Sample(a.East,a.North,ground,a.Normal);
                        if(a.BodyPlan==0?site.Grass>=.19f && site.Moisture>=.44f:site.Soil>=.22f || site.Cracks>=.46f) suitable++;
                    }
                    Check(suitable>0,$"world {world} has {ids.Count} grounded animals with {suitable} on local forage at landing {landings}");
                    CheckWoods(animals,plants,world);
                    void Repopulate()
                    {
                        // Leave and re-enter the stream to start from the same
                        // animals without lingering alarms from the last trial.
                        e.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,1200,Vector3.zero);
                        animals.Tick(.05f,false);
                        e.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,altitude,Vector3.zero);
                        for(int i=0;i<30;i++) animals.Tick(1f/60,false);
                    }
                    {
                        var gaze=e.eyes.transform.rotation;
                        e.eyes.transform.rotation=Quaternion.LookRotation(animals[0].Position-e.eyes.transform.position);
                        animals.Tick(0);
                        e.eyes.transform.rotation=gaze;
                        Check(animals.Rendered>0 && animals.Rendered<=animals.Count+animals.Distant,"Vesper animals in view reach the renderer");
                        var target=animals[0];
                        Station(e,Expedition.Station.Walking);
                        motor.enabled=false;
                        var behind=target.Position-Vector3.ProjectOnPlane(target.Forward,Vector3.up).normalized*5;
                        if(!Physics.Raycast(behind+Vector3.up*8,Vector3.down,out var floor,12,
                            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                            throw new InvalidOperationException($"No support behind {target.Name} at {behind}");
                        e.transform.position=floor.point;
                        float initial=Vector3.Distance(e.transform.position,target.Position);
                        float peak=0;
                        // One that was lying down has to get up first.
                        for(int i=0;i<150;i++)
                        {
                            animals.Tick(1f/60,false);
                            peak=Mathf.Max(peak,animals[0].Speed);
                        }
                        var fleeing=animals[0];
                        float distance=Vector3.Distance(fleeing.Position,e.transform.position);
                        Check(e.Outside && target.Id==fleeing.Id && target.Alarm<.5f && fleeing.Alarm>.65f &&
                            fleeing.Phase!=target.Phase && distance>initial+.1f,
                            $"{target.Name} {target.Id} at {target.Position} facing {target.Forward} flees to {fleeing.Position} " +
                            $"at up to {peak:F2} m/s with {fleeing.Alarm:P0} alarm, distance {initial:F2} to {distance:F2} m " +
                            $"from walker on {floor.collider.name} at {floor.point}");
                        Station(e,Expedition.Station.Helm);
                        Repopulate();
                        CheckAlarmRelay(e);
                        Repopulate();
                        // Put a trunk in the escape path. The real landing
                        // corridor intentionally excludes obstructing rocks.
                        target=animals[0];
                        Station(e,Expedition.Station.Walking);
                        motor.enabled=false;
                        var site=target.Position-Vector3.forward*5;
                        if(!Physics.Raycast(site+Vector3.up*5,Vector3.down,out var support,10,
                            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                            throw new InvalidOperationException($"No ground on the approach to {target.Name}");
                        e.transform.position=support.point;
                        e.weather.Simulate(e,1f/60); // Trunks count only near the observer
                        // The shared escape route can avoid an obstacle before
                        // the individual planner needs a detour. First measure
                        // the path in clear air, then block an actual crossing.
                        const int leadTicks=18;
                        for(int i=0;i<leadTicks;i++) animals.Tick(1f/60,false);
                        var approach=animals[0].Position;
                        // The leader may first have to pivot away from its food.
                        // Use an actual point 3.6 m ahead, independent of turn duration.
                        int ticks=0;
                        while(ticks<300 && Vector3.Distance(animals[0].Position,approach)<3.6f)
                        {
                            animals.Tick(1f/60,false);
                            ticks++;
                        }
                        var crossing=animals[0].Position;
                        Check(Vector3.Distance(crossing,approach)>=3.6f,
                            $"{target.Name} clear path from {approach} reaches {crossing} in {ticks/60f:F2} s");
                        Station(e,Expedition.Station.Helm);
                        Repopulate();
                        Station(e,Expedition.Station.Walking);
                        motor.enabled=false;
                        e.transform.position=support.point;
                        e.weather.Simulate(e,1f/60);
                        var trunk=new GameObject("Test trunk");
                        trunk.SetActive(false);
                        trunk.transform.position=crossing+Vector3.up;
                        trunk.AddComponent<BoxCollider>().size=new(.6f,4,.6f);
                        trunk.AddComponent<FloraTrunk>();
                        int prior=animals.Detours;
                        float clearance=float.MaxValue;
                        var last=target.Position;
                        float path=0,peakTurn=0,stalled=0,longest=0;
                        var obstacles=new Collider[12];
                        // Allow a full pivot, deceleration and new stride
                        // without relaxing clearance or net travel.
                        for(int i=0;i<420;i++)
                        {
                            if(i==leadTicks)
                            {
                                if(animals[0].Id!=target.Id || Vector3.Distance(animals[0].Position,approach)>.02f)
                                    throw new InvalidOperationException($"{target.Name} replay diverged: expected {approach}, got {animals[0].Position}");
                                trunk.SetActive(true);
                                Physics.SyncTransforms();
                            }
                            animals.Tick(1f/60,false);
                            var a=animals[0];
                            if(i>=leadTicks) clearance=Mathf.Min(clearance,Vector3.Distance(a.Position,crossing));
                            path+=Vector3.Distance(a.Position,last);
                            peakTurn=Mathf.Max(peakTurn,Mathf.Abs(a.TurnRate));
                            stalled=a.Speed<.05f?stalled+1f/60:0;
                            longest=Mathf.Max(longest,stalled);
                            last=a.Position;
                            int count=Physics.OverlapSphereNonAlloc(a.Position+Vector3.up*.77f,.62f*a.Scale,obstacles,
                                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                            for(int j=0;j<count;j++)
                                if(obstacles[j].name=="Fractured basalt" || obstacles[j].TryGetComponent<FloraTrunk>(out _))
                                    throw new InvalidOperationException($"{a.Name} intersected {obstacles[j].name} at {a.Position}");
                            if(OceanWorld.OverlapsRock(a.East,a.North,1.1f))
                                throw new InvalidOperationException($"Animal {a.Id} entered rock at {a.Position}");
                        }
                        trunk.SetActive(false);
                        Object.Destroy(trunk);
                        float moved=Vector3.Distance(target.Position,animals[0].Position);
                        Check(clearance>1 && moved>Vector3.Distance(target.Position,crossing) && peakTurn is >.1f and <3.1f,
                            $"trunk blocks original escape path at {crossing}, nearest approach {clearance:F2} m, " +
                            $"{animals.Detours-prior} detours, peak turn {peakTurn:F2} rad/s, longest stop {longest:F2} s, " +
                            $"leader moves {moved:F2} m on a {path:F2} m path from {target.Position} to {last}");
                        Station(e,Expedition.Station.Helm);
                        Repopulate();
                    }
                    CheckHerd(e,plants);
                    CheckWoods(animals,plants,world);
                    CheckCaught(e,animals,plants);
                    e.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,300,Vector3.zero);
                    e.Marine.Tick(.1f,false);
                    animals.Tick(.1f,false);
                    Check(e.Marine.Count==0 && !radar.Operating && radar.Count==0 && radar.LoadKW==0,
                        $"world {world} scanner drops returns above its {e.ObservedHull.WildlifeRange} m range");
                }
                // Only Vesper favours landings near herds. Follow the cold rim family
                // from LowmaneChecks at the current hour on Lumen.
                OceanWorld.World=2;
                {
                    const uint family=463751136;
                    LifeAtlas.Survey(LifeAtlas.DemeOf(family));
                    if(!LifeScript.Where(family,LifeClock.Now,out var plan) || !BesideHerd(plan,out var site))
                        throw new InvalidOperationException($"No landing beside Lumen Lowmane family {family} at {LifeClock.Now}");
                    Arrive(site.North,site.Deck,site.East);
                    CheckFamilies(animals);
                    int nearby=0,reached=0,close=0;
                    for(int i=0;i<animals.Count;i++)
                    {
                        var a=animals[i];
                        if(a.Position.magnitude<LifeDetector.IdentificationRange-6) close++;
                        if(a.Position.magnitude<e.ObservedHull.WildlifeRange-10) reached++;
                        if(!OceanWorld.TryFloor(a.East,a.North,out float floor) ||
                            Mathf.Abs(floor-site.Deck-a.Position.y)>.02f)
                            throw new InvalidOperationException($"Invalid {a.Name} on Lumen at {a.Position}");
                        if(a.Species==FaunaKinds.Lowmane && a.Herd==family) nearby++;
                    }
                    for(int i=0;i<90;i++) radar.Tick(e,animals,1f/30);
                    int named=0;
                    for(int i=0;i<radar.Count;i++) if(radar[i].Name!=null && radar[i].Activity!=null) named++;
                    Check(nearby>=2 && (radar.Count>0 || reached==0) && (named>0 || close==0),
                        $"Lumen landing has {nearby} Lowmanes in sight, {reached} within reach of the scanner and {close} of them close, and {radar.Count} real returns, {named} with a name");
                }
                // Rime lake life lives outside the herd and marine fields.
                OceanWorld.World=3;
                var ice=LandingSite.Find(SessionSeed);
                Arrive(ice.North,ice.Deck,ice.East);
                radar.Tick(e,animals,LifeDetector.SweepSeconds);
                Check(animals.Count==0 && e.Marine.Count==0 && radar.Count==0,
                    $"Rime landing has {animals.Count} herd animals, {e.Marine.Count} swimmers and {radar.Count} scanner returns");
                OceanWorld.World=0;
                LandingSite.Find(SessionSeed);
                radar.Enabled=false;
                // A first landing can face climbers, which have checks of their own. The
                // strides and distances here are those of a grazer on open ground.
                // Most hours of a herd's day are for something else than grazing.
                bool Grazing()
                {
                    if(animals.Count==0 || animals[0].Species!=0) return false;
                    uint herd=animals[0].Herd;
                    double clock=BinarySystem.Time;
                    bool both=false;
                    for(int tick=0;tick<1200 && !both;tick++)
                    {
                        BinarySystem.Advance(1/60d);
                        animals.Tick(1f/60,false);
                        bool watching=false,grazing=false;
                        for(int i=0;i<animals.Count;i++)
                        {
                            var a=animals[i];
                            if(a.Herd!=herd) continue;
                            watching|=a.Sentinel && a.Watching;
                            grazing|=a.Graze>.75f && a.Act==FaunaAct.Graze;
                        }
                        both=watching && grazing;
                    }
                    BinarySystem.Reset(clock);
                    return both;
                }
                var meadow=home;
                bool found=false;
                for(uint seed=1;seed<40 && !found;seed++)
                {
                    Arrive(meadow.North,meadow.Deck,meadow.East);
                    if(found=Grazing()) Arrive(meadow.North,meadow.Deck,meadow.East);
                    else meadow=LandingSite.Find(seed);
                }
                Check(found,"a landing beside a grazing herd");
                if(found) CheckHerdRecovery(e,plants);
                LandingSite.Find(SessionSeed);
            }
            finally
            {
                OceanWorld.World=origin;
                radar.Enabled=enabled;
                Station(e,Expedition.Station.Helm);
            }
        }

        static void CheckApproach(Expedition e)
        {
            e.StopTurn(Quaternion.identity);
            // Reuse the same streaming slots for a wet approach and a dry one.
            // The predicted contact must survive the switch to visible tiles.
            bool dry=OceanWorld.World==1;
            const int east=0;
            int north=dry?8016:1000;
            float height=OceanWorld.Height(east,north);
            var plants=e.weather.GetComponent<FloraField>();
            int peak=0;
            for(int altitude=3000;altitude>=300;altitude-=15)
            {
                e.Local.ManualEntry(0,north/OceanWorld.Radius,altitude,Vector3.down*900);
                e.weather.Simulate(e,1f/60);
                plants.Refresh(altitude==420);
                peak=Math.Max(peak,plants.GrownPatches);
                if(dry && altitude==420)
                    Check(plants.Count(0)==0,$"descending over Ochre shows {plants.Count(0)} Vesper trees at 420 m");
                if(altitude>2100 || altitude%150!=0) continue;
                if(!OceanWorld.TryFloor(east,north,out float bed) || Mathf.Abs(bed-height)>.001f)
                    throw new InvalidOperationException($"{e.Route.Origin} lost approach floor at altitude {altitude}: expected {height}, got {bed}");
                if(!dry || altitude>=OceanWorld.LocalRange) continue;
                Physics.SyncTransforms();
                if(!OceanWorld.TryLand(5,north+1,out float deck,out _))
                    throw new InvalidOperationException($"Missing dry landing site on Ochre at (5, {north+1})");
                if(!StreamedFloor(new(5,deck-1.096f-altitude,1)))
                    throw new InvalidOperationException($"Ochre approach mesh and collider diverged at altitude {altitude}, " +
                        $"pose {e.Rotation.eulerAngles} at {e.Local.Position:F3}, observer {e.weather.GroundObserver}");
            }
            Check(peak<=32,$"{e.Route.Origin} terrain stream grew at most {peak} vegetation patches per update");
            Check(dry?height>0:height<0,$"{e.Route.Origin} keeps the {(dry?"landing site":"seabed")} at {height:F2} m throughout a 900 m/s approach");
        }

        // Offscreen readback catches blown-out cloud layers and the magenta
        // error shader even when motion, physics and input all pass.
        static void CheckCloudLayers(Expedition e)
        {
            const int width=256,height=144;
            var c=e.eyes;
            var prior=(c.targetTexture,c.transform.position,c.transform.rotation,RenderTexture.active,OceanWorld.World);
            var target=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var frame=new Texture2D(width,height,TextureFormat.RGBA32,false);
            try
            {
                c.targetTexture=target;
                c.transform.SetPositionAndRotation(new(0,5,0),Quaternion.identity);
                foreach(int world in new[]{0,1})
                {
                    OceanWorld.World=world;
                    e.Local.ManualEntry(0,Math.PI,80,Vector3.zero);
                    e.weather.Simulate(e,1f/60);
                    var night=SolarSystem.Observe(e);
                    float dark=e.weather.daylight.intensity;
                    e.Local.ManualEntry(0,0,80,Vector3.zero);
                    e.weather.Simulate(e,1f/60);
                    var day=SolarSystem.Observe(e);
                    Check(night.Flux==0 && day.Flux>0 && e.weather.daylight.intensity>dark &&
                        Vector3.Dot(e.Rotation*e.weather.daylight.transform.forward,-day.Direction)>.999f,
                        $"{e.Route.Origin} day and night track the physical sun, light {dark:F2} to {e.weather.daylight.intensity:F2}");
                    // A descending ship needs ground tiles ahead of its trajectory.
                    var approach=new Vector3(400,-800,300);
                    var targetPoint=OceanWorld.Approach(0,0,8000,approach);
                    e.Local.ManualEntry(0,0,8000,approach);
                    var flora=e.weather.GetComponent<FloraField>();
                    int peak=0;
                    for(int i=0;i<55;i++)
                    {
                        e.weather.Simulate(e,1f/60);
                        int loaded=flora.PrewarmedMeshes;
                        flora.Refresh(false);
                        peak=Math.Max(peak,flora.PrewarmedMeshes-loaded);
                    }
                    Check(peak<=1 && flora.Count(0)==0 && flora.Count(3)==0,
                        $"{e.Route.Origin} preloads {flora.PrewarmedMeshes} hidden vegetation meshes with a peak of {peak} per update");
                    double x=Math.Round(targetPoint.east/OceanWorld.Spacing)*OceanWorld.Spacing;
                    double z=Math.Round(targetPoint.north/OceanWorld.Spacing)*OceanWorld.Spacing;
                    Check(x>3000 && z>2000 && OceanWorld.TryFloor(x,z,out float ground) &&
                        Mathf.Abs(ground-OceanWorld.Height(x,z))<.001f,
                        $"{e.Route.Origin} preloaded floor at projected entry point ({x:F0}, {z:F0}) m");
                    CheckApproach(e);
                    foreach(int altitude in new[]{390,639,641,870,1150,1500,1850,2200,2600,4550})
                    {
                        e.Local.ManualEntry(altitude,.017,0);
                        e.weather.Simulate(e,1f/60);
                        c.Render();
                        RenderTexture.active=target;
                        frame.ReadPixels(new Rect(0,0,width,height),0,0);
                        frame.Apply();
                        int white=0,magenta=0;
                        long light=0;
                        foreach(var pixel in frame.GetRawTextureData<Color32>())
                        {
                            if(pixel.r>244 && pixel.g>244 && pixel.b>244) white++;
                            if(pixel.r>240 && pixel.g<12 && pixel.b>240) magenta++;
                            light+=pixel.g;
                        }
                        int mean=(int)(light/(width*height));
                        Check(magenta==0 && white<width*height/10 && mean>4 && mean<225,
                            $"{e.Route.Origin} cloud layer {altitude} m, mean green {mean}, clipped {white}, shader errors {magenta}");
                    }
                }
            }
            finally
            {
                OceanWorld.World=prior.World;
                c.targetTexture=prior.targetTexture;
                c.transform.SetPositionAndRotation(prior.position,prior.rotation);
                RenderTexture.active=prior.active;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(frame);
            }
        }

        // Fly past clouds while a pillar crosses the view, at every size that
        // RenderScale draws. What it uncovers has to be the sky as it is marched
        // at full size without any memory. Once a smaller image cut the shape of
        // the ship out of the clouds, a little to the side of the ship.
        static void CheckCloudsPastEdges(Expedition e)
        {
            const int width=640,block=20,frames=24;
            const double east=2679.93, north=40040.55; // Metres, as the clouds are laid out
            var c=e.eyes;
            var pipeline=UniversalRenderPipeline.asset;
            var march=typeof(Weather).GetField("clouds",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(e.weather);
            var drawn=march.GetType().GetField("rendered",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var air=e.weather.Airflow;
            var prior=(c.targetTexture,c.transform.position,c.transform.rotation,RenderTexture.active,OceanWorld.World,e.Rotation,
                e.Latitude,e.SurfaceAngle,e.Local.Position.y,e.Local.Velocity,air.Seconds,BinarySystem.Time,pipeline.renderScale);
            var target=RenderTexture.GetTemporary(width,360,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var image=new Texture2D(width,360,TextureFormat.RGBA32,false);
            var pillar=GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            pillar.localScale=new Vector3(.35f,9,.1f);
            var forward=Quaternion.Euler(-16,0,0);
            void Fly(int i,float height,float speed,float climb)
            {
                float t=(i-frames)/60f;
                e.Local.ManualEntry(east/OceanWorld.Radius,(north+speed*t)/OceanWorld.Radius,height+climb*t,Vector3.zero);
                e.weather.Simulate(e,1f/60);
                pillar.SetPositionAndRotation(c.transform.position+forward*new Vector3(3*t+.4f,0,3),forward);
                c.Render();
            }
            // Steps between neighbours, without the edges of the pillar.
            float Detail(Color32[] picture)
            {
                float sum=0;
                for(int i=2;i<picture.Length;i++) if(i%width>1 && Mathf.Abs(picture[i].r-picture[i-2].r) is var step and <30) sum+=step;
                return sum;
            }
            Color32[] Read()
            {
                RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,width,360),0,0);
                return image.GetPixels32();
            }
            // The end of a flight as it is drawn, and again at full size without a past.
            (Color32[] live,Color32[] still) Both(float scale,float height,float speed,float climb)
            {
                RenderScale.Apply(pipeline,scale);
                air.Seek(66657,height,OceanWorld.Point(east/OceanWorld.Radius,north/OceanWorld.Radius));
                for(int i=0;i<=frames;i++) Fly(i,height,speed,climb);
                var live=Read();
                RenderScale.Apply(pipeline,1);
                drawn.SetValue(march,-10);
                for(int i=0;i<frames;i++) c.Render();
                return (live,Read());
            }
            try
            {
                OceanWorld.World=0;
                BinarySystem.Reset(64.58);
                e.StopTurn(Quaternion.identity);
                c.targetTexture=target;
                c.transform.SetPositionAndRotation(new(0,5,0),forward);
                // A jump across the world draws the weather map anew in one go.
                // Else it is renewed over many frames.
                air.Seek(66657,620,OceanWorld.Point(east/OceanWorld.Radius,north/OceanWorld.Radius));
                e.Local.ManualEntry(0,2,620,Vector3.zero);
                e.weather.Simulate(e,1f/60);
                foreach(float speed in new[]{0f,600,2000})
                foreach(float scale in new[]{1f,.88f,.7f})
                {
                    var (live,still)=Both(scale,620,speed,speed/3);
                    int off=0, clouds=0, count=0;
                    for(int y=0;y<image.height;y+=block)
                    for(int x=0;x<width;x+=block,count++)
                    {
                        int sum=0, low=255, high=0;
                        for(int v=y;v<y+block;v++)
                        for(int u=x;u<x+block;u++)
                        {
                            var (a,b)=(live[v*width+u],still[v*width+u]);
                            sum+=a.r-b.r+a.g-b.g+a.b-b.b;
                            low=Mathf.Min(low,b.r);
                            high=Mathf.Max(high,b.r);
                        }
                        if(Mathf.Abs(sum)>12*3*block*block) off++;
                        if(high-low>24) clouds++;
                    }
                    Check(clouds>count/5 && off<=count/50,
                        $"clouds past a moving pillar at {speed:F0} m/s and {100*scale:F0}% size stray in {off} of {count} blocks, {clouds} hold detail");
                    if(speed>0 || scale==1) continue;
                    // The first frame after a change of size is as sharp as the ones
                    // that follow. It used to forget the sky and blur it at a stroke.
                    RenderScale.Apply(pipeline,scale);
                    c.Render();
                    float sharp=Detail(Read())/Detail(live);
                    Check(sharp>.93f,$"the sky keeps {100*sharp:F0}% of its detail in the frame that first draws at {100*scale:F0}% size");
                }
                // On the way down from orbit nothing of the planet may hang in the
                // black above it. How coarse a far cloud is drawn goes by the window,
                // or fields of heaps would melt together when the size steps.
                forward=Quaternion.Euler(12,0,0);
                c.transform.rotation=forward;
                float grain=0;
                foreach(float scale in new[]{1f,.7f})
                {
                    RenderScale.Apply(pipeline,scale);
                    c.Render();
                    float seen=((Material)march.GetType().GetField("material",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(march)).GetVector("_CloudPattern").w;
                    if(scale==1) grain=seen;
                    var (live,still)=Both(scale,50000,1400,-3000);
                    int ghosts=0, dark=0, count=0;
                    // Only the top of the picture, above the trees round the ship.
                    for(int y=13*block;y<image.height;y+=block)
                    for(int x=0;x<width;x+=block,count++)
                    {
                        int was=0, now=0;
                        for(int v=y;v<y+block;v++)
                        for(int u=x;u<x+block;u++)
                        {
                            var (a,b)=(live[v*width+u],still[v*width+u]);
                            now+=a.r+a.g+a.b;
                            was+=b.r+b.g+b.b;
                        }
                        if(was<30*3*block*block) { dark++; if(now-was>2*3*block*block) ghosts++; }
                    }
                    Check(dark>count/2 && ghosts<=dark/50,$"in a fall from orbit at {100*scale:F0}% size {ghosts} of {dark} dark blocks of space hold a ghost");
                    Check(grain>0 && Mathf.Approximately(seen,grain),$"clouds at {100*scale:F0}% size are drawn for a pixel {1000*seen:F2} mrad wide");
                }
            }
            finally
            {
                RenderScale.Apply(pipeline,prior.renderScale);
                OceanWorld.World=prior.World;
                BinarySystem.Reset(prior.Time);
                e.StopTurn(prior.Rotation);
                e.Local.ManualEntry(prior.Latitude,prior.SurfaceAngle,prior.y,prior.Velocity);
                air.Seek(prior.Seconds,prior.y,OceanWorld.Point(prior.Latitude,prior.SurfaceAngle));
                c.targetTexture=prior.targetTexture;
                c.transform.SetPositionAndRotation(prior.position,prior.rotation);
                RenderTexture.active=prior.active;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pillar.gameObject);
                Object.Destroy(image);
            }
        }

        static IEnumerator CheckLandingFeet(Expedition e)
        {
            yield return new WaitForSeconds(1.5f);
            Physics.SyncTransforms();
            var gear=e.damage.skin.GetComponent<LandingGear>();
            for(int i=0;i<4;i++)
            {
                var shoe=gear.Parts(i)[4];
                var sole=new Vector3(0,float.PositiveInfinity,0);
                var matrix=shoe.localToWorldMatrix;
                foreach(var vertex in ShipDetail.PhysicalMesh(shoe.GetComponent<MeshFilter>()).vertices)
                {
                    var p=matrix.MultiplyPoint3x4(vertex);
                    if(p.y<sole.y) sole=p;
                }
                float gap=float.PositiveInfinity;
                foreach(var hit in Physics.RaycastAll(sole+Vector3.up,Vector3.down,2,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    if(hit.collider.name=="Ocean island")
                        gap=Mathf.Min(gap,hit.distance-1);
                Check(Mathf.Abs(gap)<.01f,$"{e.Route.Origin} {shoe.name} signed ground gap {gap*1000:F2} mm");
                if(e.Exterior)
                    Check(StreamedFloor(sole),$"external camera keeps rendered ground beneath {shoe.name}");
            }
        }

        static void CheckSeaFloor(Expedition e)
        {
            // Mesh vertices, physics and the sea shader must classify the same bed.
            var atlas=Shader.GetGlobalTexture("_FloorAtlas") as Texture2D;
            Check(atlas && atlas.isReadable && atlas.format==TextureFormat.RGFloat,
                $"{e.Route.Origin} coastal depth texture published");
            int dry=0,wet=0;
            float error=0;
            double east=e.Latitude*OceanWorld.Radius,north=e.SurfaceAngle*OceanWorld.Radius;
            for(int x=-64;x<=64;x+=8)
            for(int z=-64;z<=64;z+=8)
            {
                if(!OceanWorld.TryFloor(east+x,north+z,out float bed))
                    throw new InvalidOperationException($"Missing coastal tile at {east+x:F1}, {north+z:F1}");
                bool land=OceanWorld.TryLand(east+x,north+z,out float deck,out _);
                if(land)
                {
                    dry++;
                    error=Mathf.Max(error,Mathf.Abs(deck-1.096f-bed));
                }
                else
                {
                    wet++;
                    error=Mathf.Max(error,bed+OpenOcean.Draft);
                }
            }
            Check(error<.001f && (e.Afloat ? wet>0 : dry>0),
                $"{e.Route.Origin} sea floor agrees with {dry} land and {wet} submerged contacts within {error*1000:F2} mm");
            // A wave may thin to nothing over its bed. It never drops below
            // it, stands taller than its own depth allows or ends in a wall.
            var sea=new SeaState();
            sea.Sample(east,north,e.weather.Airflow,e.weather.Airflow.Seconds);
            float under=0,over=0,step=0;
            for(int x=-60;x<=60;x+=3)
            for(int z=-60;z<=60;z+=3)
            {
                var point=new Vector3(x,0,z);
                float level=sea.Surface(point,out float depth);
                float standing=OceanWorld.Waterline(east+x,north+z);
                if(depth>0) under=Mathf.Max(under,standing-depth-level);
                if(depth is >0 and <3) over=Mathf.Max(over,level-standing-depth);
                step=Mathf.Max(step,Mathf.Abs(sea.Surface(point+Vector3.right*.01f)-level));
            }
            Check(under<.001f && over<1.2f && step<.05f,
                $"{e.Route.Origin} surf stays {under*1000:F1} mm over its bed, {over:F2} m over shoal depth and {step*100:F1} cm in a centimetre");
            // A sheet pushes whoever stands in it the way it runs.
            float fastest=0;
            bool flat=true;
            for(int i=0;i<64;i++)
            {
                sea.Sample(east,north,e.weather.Airflow,e.weather.Airflow.Seconds+i*.37);
                // One place in a hundred thousand rounds onto the wrong side of a beat.
                for(int x=-60;x<=60;x+=3)
                for(int z=-60;z<=60;z+=3)
                    flat&=float.IsFinite(sea.Surface(new Vector3(x,0,z)));
                for(int x=-60;x<=60;x+=12)
                for(int z=-60;z<=60;z+=12)
                {
                    var flow=sea.Sheet(new Vector3(x,0,z));
                    flat&=float.IsFinite(flow.sqrMagnitude) && flow.y==0;
                    fastest=Mathf.Max(fastest,flow.magnitude);
                }
            }
            Check(flat && fastest<=2.51f,$"{e.Route.Origin} sheets run up and back at {fastest:F2} m/s at most");
        }

        static IEnumerator CheckParkedGear(Expedition e)
        {
            var parkedGear=e.damage.skin.GetComponent<LandingGear>();
            foreach(bool down in new[]{false,true})
            {
                yield return Tap(Key.L);
                float deadline=Time.time+8;
                while(parkedGear.Moving && Time.time<deadline) yield return null;
                Check(e.GearDown==down && parkedGear.Extension==(down?1:0),
                    $"parked {e.Hull.Name} {(down?"extends":"folds")} its legs, gear down={e.GearDown}, extension={parkedGear.Extension:F3}");
            }
        }

        static IEnumerator CheckFailedGear(Expedition e)
        {
            var damage=e.damage;
            var gear=damage.skin.GetComponent<LandingGear>();
            Check(!damage.skin.transform.Find("Dish"),"no retired dish remains on the hull");
            damage.Touchdown(8.1f,Vector3.up,true,false);
            damage.Touchdown(8.1f,Vector3.up,true,false);
            Check(damage.LegsIntact==2,"successive hard landings load different intact legs");
            damage.Service();
            float height=e.Local.Position.y;
            var initialUp=Quaternion.Inverse(e.Rotation)*Vector3.up;
            float limit=Time.maximumDeltaTime;
            Time.maximumDeltaTime=.08f;
            Time.timeScale=6;
            for(int i=0;i<4;i++)
            {
                var corner=LandingGear.Feet[i];
                damage.Contact(corner,Vector3.up,11,i+2);
                var pieces=gear.Parts(i);
                Check(!damage.LegIntact(i) && damage.LegsIntact==3 && damage.Integrity==100 && damage.CanSeal &&
                    Array.TrueForAll(pieces,t=>!t.gameObject.activeSelf),$"leg {i} detached independently");
                yield return new WaitForSeconds(4);
                var supports=Shader.GetGlobalVectorArray("_FloraSupports");
                Check(supports is {Length:8} && supports[2*i].w==0 && supports[2*((i+1)%4)].w==1,
                    $"broken leg {i} releases its own vegetation footprint");
                corner.y=0;
                // Position tracks the cabin. Measure both height and tilt about midships.
                var upChange=Quaternion.Inverse(e.Rotation)*Vector3.up-initialUp;
                var middle=Vector3.forward*LandingSupport.Midships;
                float tilt=Vector3.Dot(upChange,corner-middle);
                float drop=height-e.Local.Position.y-Vector3.Dot(upChange,middle);
                // The struts on the other corners extend as they are relieved,
                // so the middle of the ship may hardly move.
                Check(drop-tilt>.25f && drop>-.03f && tilt<-.1f && damage.CanSeal,
                    $"leg {i} failure dropped its corner {drop-tilt:F3} m, the hull {drop:F3} m");
                damage.Service();
                yield return new WaitForSeconds(4);
                Check(Shader.GetGlobalVectorArray("_FloraSupports")[2*i].w==1,
                    $"repair restores the footprint of leg {i}");
                Check(damage.LegsIntact==4 && damage.LegIntact(i) && Mathf.Abs(e.Local.Position.y-height)<.01f &&
                    Array.TrueForAll(pieces,t=>t.gameObject.activeSelf),$"leg {i} restored and hull supported");
            }
            Time.timeScale=1;
            Time.maximumDeltaTime=limit;
        }

        static IEnumerator CheckFallback(Expedition e)
        {
            // Move the ground just out of reach for a frame. Freeze the pilot
            // loop so it cannot translate the terrain back or drop the ship.
            var ground=GameObject.Find("Volcanic islands").transform;
            var start=ground.position;
            try
            {
                e.enabled=false;
                ground.position=start+Vector3.down*3;
                typeof(BoardingSteps).GetField("sampled",System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).SetValue(e.steps,false);
                yield return null;
                Check(e.steps.Fallback && e.steps.CanOpen && !e.DoorOpen && e.seal.enabled,
                    $"short ramp preserves emergency egress with a drop warning, {e.steps.HatchHint}");
            }
            finally
            {
                ground.position=start;
                typeof(BoardingSteps).GetField("sampled",System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).SetValue(e.steps,false);
                Physics.SyncTransforms();
                e.enabled=true;
                e.SetPaused(false);
            }
            yield return null;
            Check(!e.steps.Fallback && e.steps.CanOpen,"boarding ramp recovers normal support");
        }

        static void CheckGearLoad(HullDamage damage)
        {
            var wind=new Vector3(40,0,500);
            damage.AirLoad(0,wind,60);
            damage.AirLoad(1,Vector3.forward*250,60);
            Check(damage.LegsIntact==4 && damage.GearLoad>0 && damage.GearLoad<1,
                "deployed gear tolerates vacuum and subcritical aerodynamic loads");
            damage.AirLoad(1,wind,.1f);
            Check(damage.GearLoad>1 && damage.LegsIntact==4,"brief overload strains gear without immediate loss");
            for(int t=0;t<12;t++) damage.AirLoad(1,wind,.05f);
            Check(damage.LegsIntact==3 && !damage.LegIntact(1),"windward forward strut fails first under sustained pressure");
            for(int t=0;t<70;t++) damage.AirLoad(1,wind,.05f);
            Check(damage.LegsIntact==0 && damage.CanSeal && damage.Integrity==100,
                "sustained aerodynamic load strips exposed gear independently of the hull");
        }

        static void CheckRampProtection(Expedition e)
        {
            e.weather.GetComponent<FloraField>().Refresh(true);
            var hinge=Shader.GetGlobalVector("_FloraHinge");
            var span=Shader.GetGlobalVector("_FloraRampAxis");
            var tip=Shader.GetGlobalVector("_FloraRamp");
            var deck=e.steps.transform.parent.Find("Steps");
            var direction=new Vector3(span.x,span.y,0);
            var end=e.steps.RampTip-(Vector3)hinge;
            bool raised=!e.steps.Stowed && !e.steps.Overturned;
            Check(deck && Shader.GetGlobalVector("_FloraContact").x==1 && tip.w==1 &&
                Vector3.Distance(tip,e.steps.RampTip)<.01f && Vector3.Distance(direction,deck.right)<.01f &&
                Mathf.Abs(span.z-Vector3.Dot(deck.right,end))<.01f && span.w is >.58f and <.75f &&
                (raised ? hinge.w>.9f : hinge.w is >.11f and <.25f),
                $"foliage clears the {span.z:F2} m ramp and {hinge.w:F2} m rails at {e.steps.Deployment:P0} deployment, overturned {e.steps.Overturned}");
        }

        static void CheckBootClips()
        {
            var bank=new System.Collections.Generic.HashSet<AudioClip>();
            foreach(string surface in new[]{"Cabin","Ramp","Gravel","Grass","Soil","Mud","Rock","Snow","Shallow"})
            for(int variation=1;variation<=4;variation++)
            {
                string name=surface+variation;
                var clip=Resources.Load<AudioClip>("Footsteps/"+name);
                if(!clip || !bank.Add(clip) || clip.channels!=1 || clip.samples==0 || clip.loadState==AudioDataLoadState.Failed)
                    throw new InvalidOperationException($"Missing or unusable boot recording {name}");
            }
            Check(bank.Count==36,"four distinct boot samples loaded for each walking surface");
            Check(Instruments.SoundName("Cabin2")=="Footstep deck 2" && Instruments.SoundName("ScuffHard1")=="Scuff hard 1" &&
                Instruments.SoundName("Snow")=="Blowing snow" && Instruments.SoundName("Snow3")=="Footstep snow 3","sounds have readable names");
            CheckCut();
        }

        // A line that passes the viewer must keep the part that is in view.
        static void CheckCut()
        {
            var cut=typeof(Instruments).GetMethod("Cut",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
            var lens=Matrix4x4.Perspective(66,1.6f,.1f,1000)*Matrix4x4.Scale(new Vector3(1,1,-1));
            bool Cut(Vector3 a,Vector3 b,out Vector2 p,out Vector2 q)
            {
                Vector4 Clip(Vector3 v)=>lens*new Vector4(v.x,v.y,v.z,1);
                var parts=new object[]{Clip(a),Clip(b),1280f,800f,null,null};
                bool seen=(bool)cut.Invoke(null,parts);
                p=(Vector2)parts[4];
                q=(Vector2)parts[5];
                return seen;
            }
            bool Inside(Vector2 v)=>v.x is >=-.5f and <=1280.5f && v.y is >=-.5f and <=800.5f;
            Check(Cut(new(0,-1.65f,-2),new(0,-1.65f,6),out var near,out var far) && Inside(near) && Inside(far) &&
                near.y>799 && far.y is >500 and <600,"a route that starts behind the viewer is drawn from the edge of the screen");
            Check(!Cut(new(0,0,-1),new(0,0,-5),out _,out _) && !Cut(new(40,0,5),new(40,0,9),out _,out _) &&
                !Cut(new(float.NaN,0,5),new(0,0,5),out _,out _),"lines out of view cost nothing");
        }

        // Soil, moisture and rock decide between these where no turf grows.
        static readonly string[] BareGround={"Soil","Mud","Gravel","Rock","Shallow"};

        // The heels sound from the Boots object under the player.
        static AudioSource Heel(Expedition e,AudioClip clip) =>
            Array.Find(e.GetComponentsInChildren<AudioSource>(),voice=>voice.clip==clip && !voice.loop && voice.isPlaying);

        static AudioClip Footstep(Expedition e,string surface,AudioClip previous)
        {
            var clip=e.Feet.LastFootfall;
            bool match=clip && (surface=="Bare" ? Array.Exists(BareGround,name=>clip.name.StartsWith(name,StringComparison.Ordinal))
                : clip.name.StartsWith(surface,StringComparison.Ordinal));
            var heel=clip ? Heel(e,clip) : null;
            // Out in a storm a roll of thunder takes the heel away on purpose.
            bool thunder=surface is not ("Cabin" or "Ramp") && e.weather.StormSound?.HeelGain<.02f;
            string fault=!match ? "wrong surface" : clip==previous ? "a repeated recording" :
                clip!=Resources.Load<AudioClip>("Footsteps/"+clip.name) ? "a clip from outside the boot recordings" :
                !heel ? "no voice plays it" : heel.volume<=0 && !thunder ? "no audible voice" : null;
            if(fault!=null)
                throw new InvalidOperationException($"Expected a fresh {surface} step at {e.transform.position}, got {clip} after {previous}: {fault}");
            return clip;
        }

        // Check the newly planted foot independently of the sound selector.
        // A step can cross a material boundary before the body reaches it.
        // Where the wearer stands, what each room holds and which doors are open.
        static string Air(Expedition e)
        {
            var text=$"in the {e.AirRoom} with doors {e.Bay.Door.Aperture:F2} {e.joinery.WetAperture:F2}";
            foreach(ShipAir.Room room in System.Enum.GetValues(typeof(ShipAir.Room))) text+=$", {room} {e.Atmosphere.Oxygen(room):F1}%";
            return text;
        }

        static string LeadingSurface(Expedition e)
        {
            if(!e.Feet.TryLeg(true,out _,out var l) || !e.Feet.TryLeg(false,out _,out var r))
                throw new InvalidOperationException("Missing sole pose during footfall");
            var sole=Vector3.Dot(l-r,e.transform.forward)>0?l:r;
            if(!Physics.Raycast(sole+Vector3.up*.17f,Vector3.down,out var hit,.34f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                throw new InvalidOperationException($"Unsupported step at {sole}");
            if(hit.collider.name is "Threshold" or "Steps" or "Toe board") return "Ramp";
            if(hit.collider.name=="Ocean island") return hit.textureCoord2.x>.19f?"Grass":"Bare";
            return "Cabin";
        }

        static float Lungs(Expedition e,string name)
        {
            const System.Reflection.BindingFlags hidden=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var visor=typeof(Expedition).GetProperty("Visor",hidden).GetValue(e);
            object lungs=visor.GetType().GetField("Lungs",hidden).GetValue(visor);
            return (float)lungs.GetType().GetProperty(name,hidden).GetValue(lungs);
        }

        static bool Sited(Expedition e,AudioClip clip,Vector3 where)
        {
            var site=typeof(VesselAudio).GetMethod("Site",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var voice=Array.Find(e.sounds.GetComponentsInChildren<AudioSource>(),v=>v.clip==clip);
            var parts=new object[]{voice,null};
            return voice && (bool)site.Invoke(e.sounds,parts) && Vector3.Distance((Vector3)parts[1],where)<.01f;
        }

        static IEnumerator WalkSurface(Expedition e,string destination,float seconds)
        {
            var footsteps=new HashSet<string>();
            int start=e.Feet.Contacts,heard=start;
            AudioClip last=null;
            string first=null,surface=null;
            var origin=e.transform.position;
            float until=Time.time+seconds;
            Press(Key.W);
            while(Time.time<until)
            {
                yield return null;
                if(e.Feet.Contacts==heard) continue;
                heard=e.Feet.Contacts;
                surface=LeadingSurface(e);
                first??=surface;
                last=Footstep(e,surface,last);
                // The list leaves out what thunder covers.
                if(Heel(e,last).volume<.01f) continue;
                string name=Instruments.SoundName(last.name);
                footsteps.Add(name[..name.LastIndexOf(' ')]);
            }
            Press();
            yield return null;
            var dial=e.GetComponent<Instruments>();
            yield return new WaitForSecondsRealtime(.2f);
            foreach(string cue in footsteps)
                Check(dial.Listed(cue)==1,$"a walk keeps one row for {cue} in the sound list");
            foreach(string cue in new[]{"Scuff loose","Scuff grass","Scuff hard","Scuff wet"})
                if(dial.Listed(cue)>1) throw new InvalidOperationException($"{dial.Listed(cue)} rows for {cue}");
            Check(heard-start>=2 && (destination==null ? first is "Bare" or "Grass" && surface is "Bare" or "Grass"
                : first=="Bare" && surface==destination),
                $"{heard-start} steps from {first} to {surface} use the surface under each boot, " +
                $"start {origin:F2}, travel {e.transform.position-origin:F2}, wind load {e.Exposure.WindLoad:F2}");
        }

        static Vector3 GrassBoundary()
        {
            // Find a dry crossing on published triangles, independently of
            // the boot audio code. Leave room for both boots at each end.
            bool Ground(Vector3 p,out RaycastHit hit)=>Physics.Raycast(p+Vector3.up*24,Vector3.down,out hit,48,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && hit.collider.name=="Ocean island" &&
                hit.normal.y>.94f;
            for(int radius=12;radius<=84;radius+=12)
            for(int x=-radius;x<=radius;x+=2)
            for(int z=-radius;z<=radius;z++)
            {
                if(Math.Abs(x)<radius-12 && Math.Abs(z)<radius-12 || x*x+z*z<100) continue;
                var p=new Vector3(x,0,z);
                if(!Ground(p,out var a) || a.textureCoord2.x>.1f || !Ground(p+Vector3.forward*3.6f,out var b) ||
                    b.textureCoord2.x<.32f || Math.Abs(a.point.y-b.point.y)>.65f) continue;
                bool clear=true;
                // Cover the full 2.1 s walk at 2.65 m/s plus the leading
                // boot. Allow for crosswind while crossing to the grass.
                for(int i=0;i<=16 && clear;i++)
                for(int j=-2;j<=2;j++)
                {
                    float side=j*(.1f+.032f*i);
                    if(!Ground(p+new Vector3(side,0,.4f*i),out var step) ||
                        i<=4 && step.textureCoord2.x>.16f || i>=7 && step.textureCoord2.x<.23f)
                    { clear=false; break; }
                }
                if(clear) return a.point+Vector3.up*.035f;
            }
            throw new InvalidOperationException("No walkable gravel to grass boundary in the streamed terrain");
        }

        static IEnumerator CheckHandheld(Expedition e)
        {
            var kit=e.Pack;
            var scanner=kit.Scanner;
            bool power=e.systems.IsOn("Instruments");
            if(power) e.systems.Toggle("Instruments");
            try
            {
                yield return Tap(Key.Tab);
                yield return Tap(Key.Digit3);
                yield return new WaitForSeconds(LifeDetector.SweepSeconds+.25f);
                var forward=e.Rotation*e.eyes.transform.forward;
                float heading=Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg;
                // A herd stands in sight of a landing, but not always within reach of the hand.
                int near=0;
                for(int i=0;i<e.Fauna.Count;i++) if((e.Fauna[i].Position-e.eyes.transform.position).magnitude<HandheldScanner.Range-6) near++;
                Check(kit.ScannerEquipped && !kit.Equipped && scanner.Operating &&
                    !e.Fauna.Detector.Operating && Mathf.Abs(Mathf.DeltaAngle(heading,scanner.Heading))<.1f &&
                    scanner.Count>=near && (scanner.Count==0 || scanner.Focus>=0 && scanner.Focus<scanner.Count),
                    $"portable detector has {scanner.Count} returns, {near} of them animals close by, on heading {scanner.Heading:F1} with ship instruments off");
                float nearest=scanner.Count==0?0:Mathf.Abs(Mathf.DeltaAngle(scanner[scanner.Focus].Bearing,0));
                for(int i=0;i<scanner.Count;i++)
                {
                    var hit=scanner[i];
                    var offset=e.Rotation*(hit.Position-e.eyes.transform.position);
                    float bearing=Mathf.Atan2(offset.x,offset.z)*Mathf.Rad2Deg-heading;
                    float range=new Vector2(offset.x,offset.z).magnitude;
                    if(hit.Marine)
                    {
                        if(hit.Name!=MarineReturn(e,hit).Name || !(hit.Depth>0) || hit.Animal.HasValue)
                            throw new InvalidOperationException($"Invalid handheld marine return {hit.Id}");
                    }
                    else
                    {
                        int j=0;
                        while(j<e.Fauna.Count && e.Fauna[j].Id!=hit.Id) j++;
                        if(j==e.Fauna.Count || hit.Name!=e.Fauna[j].Name ||
                            hit.Animal is not LifeDetector.Profile profile || profile.Predator!=e.Fauna[j].Predator)
                            throw new InvalidOperationException($"Unknown handheld return {hit.Id}");
                    }
                    if(offset.magnitude>HandheldScanner.Range+.01f || Mathf.Abs(range-hit.Range)>.03f ||
                        Mathf.Abs(Mathf.DeltaAngle(hit.Bearing,bearing))>.2f ||
                        Mathf.Abs(Mathf.DeltaAngle(0,bearing))+.2f<nearest || string.IsNullOrEmpty(hit.Activity))
                        throw new InvalidOperationException($"Invalid handheld fix for {hit.Name} at {hit.Range:F2} m and {hit.Bearing:F1} degrees");
                }
                yield return Tap(Key.Tab);
                Check(kit.Open && !scanner.Operating,"opening inventory suspends the portable sweep");
                yield return Tap(Key.Digit2);
                Check(kit.Equipped && !kit.ScannerEquipped && !scanner.Operating && scanner.Count==0,
                    "equipping the monocular clears and stows the handheld detector");
                yield return Tap(Key.Tab);
                yield return Tap(Key.Digit2);
            }
            finally { if(power) e.systems.Toggle("Instruments"); }
        }

        static IEnumerator CheckFieldIdentification(Expedition e,Mouse mouse,Func<Vector3,Vector3,IEnumerator> lookFrom)
        {
            var scanner=e.Pack.Scanner;
            var flora=e.weather.GetComponent<FloraField>();
            void Aim(bool held)
            {
                InputSystem.QueueStateEvent(mouse,held?new MouseState().WithButton(MouseButton.Right):new MouseState());
                InputSystem.Update();
            }
            flora.Refresh(true);
            Physics.SyncTransforms();
            var trees=Object.FindObjectsByType<FloraTrunk>();
            Array.Sort(trees,(a,b)=>a.transform.position.sqrMagnitude.CompareTo(b.transform.position.sqrMagnitude));
            // Its own fronds must not hang between the operator and the trunk.
            var leaves=Array.Find(typeof(FloraField).GetMethods(System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic),
                m=>m.Name=="Identify" && m.GetParameters().Length==5);
            FloraTrunk tree=null;
            foreach(var trunk in trees)
            {
                if(!trunk.GetComponent<MeshCollider>().enabled || trunk.transform.up.y<=.9f) continue;
                var root=trunk.transform.position;
                var stand=root-Vector3.ProjectOnPlane(root,Vector3.up).normalized*1.65f;
                var floor=Array.Find(Physics.RaycastAll(stand+Vector3.up*2,Vector3.down,4),h=>h.collider.name=="Ocean island");
                if(!floor.collider) continue;
                yield return lookFrom(floor.point+Vector3.up*.035f,root+trunk.transform.up*.82f);
                yield return new WaitForSeconds(.2f);
                flora.Refresh(true);
                var sight=new Ray(e.eyes.transform.position,e.eyes.transform.forward);
                if(!trunk.GetComponent<MeshCollider>().Raycast(sight,out var bark,5) ||
                    (bool)leaves.Invoke(flora,new object[]{sight,bark.distance-.35f,null,null,0f})) continue;
                tree=trunk;
                break;
            }
            Check(tree,"the scanner operator can stand on solid ground by a mature tree and see its trunk");
            var family=flora.Lineage(tree);
            yield return Tap(Key.Tab);
            yield return Tap(Key.Digit3);
            bool ClearReading() => scanner.Name==null && scanner.Detail==null && scanner.Distance==0 &&
                !scanner.Plant.HasValue && scanner.Remaining==0 && !scanner.Animal.HasValue &&
                !scanner.MarineDepth.HasValue && !scanner.MarineJuvenile;
            Check(e.Pack.ScannerEquipped && scanner.Operating && !scanner.Aiming && ClearReading(),
                "passive life scan does not identify a specimen without aiming");
            Aim(true);
            yield return new WaitForSeconds(.35f);
            var ray=new Ray(e.eyes.transform.position,e.eyes.transform.forward);
            var collider=tree.GetComponent<MeshCollider>();
            Check(collider.Raycast(ray,out var hit,5),"the identification ray hits the selected tree");
            var mounted=e.Tools.Screen;
            var viewport=e.eyes.WorldToViewportPoint(mounted.position);
            Check(e.Tools.Current==Inventory.Tool.Detector && mounted.gameObject.activeInHierarchy &&
                viewport.x is >0 and <1 && viewport.y is >0 and <1 && viewport.z>e.eyes.nearClipPlane &&
                mounted.GetComponent<MeshFilter>().sharedMesh.vertexCount>50 && e.Tools.Reading==scanner.Name,
                $"held {e.Tools.Current} screen at {viewport:F3} displays {e.Tools.Reading} for {scanner.Name}");
            Check(scanner.Aiming && scanner.Name==family.SpeciesName && scanner.Detail==family.Name &&
                scanner.Plant is FloraEcology plant && plant.Role==FloraRole.Canopy && plant.Age is >=0 and <1 &&
                scanner.Remaining==1 && !scanner.Animal.HasValue && !scanner.MarineDepth.HasValue &&
                Mathf.Abs(scanner.Distance-hit.distance)<.35f,
                $"aiming at {family.Name} identifies {scanner.Name}, {scanner.Detail}, at {scanner.Distance:F2} m");
            var barrier=new GameObject("Field identification obstruction");
            try
            {
                barrier.transform.position=ray.GetPoint(hit.distance*.45f);
                barrier.AddComponent<BoxCollider>().size=Vector3.one*.55f;
                Physics.SyncTransforms();
                yield return null;
                yield return null;
                Check(scanner.Aiming && ClearReading() && e.Tools.Reading==null,
                    "an opaque obstruction clears the handheld detector and its physical display");
            }
            finally { barrier.SetActive(false); Object.Destroy(barrier); }
            yield return null;
            Check(scanner.Name==family.SpeciesName && scanner.Plant?.Role==FloraRole.Canopy,
                "removing the obstruction restores the live sightline");
            Aim(false);
            yield return null;
            Check(!scanner.Aiming && ClearReading(),"releasing aim drops the identified specimen");
            yield return Tap(Key.Tab);
            yield return Tap(Key.Digit3);
            Check(!e.Pack.ScannerEquipped && !scanner.Operating,"the handheld detector stows after field identification");
        }

        static IEnumerator CheckShoreTracks(Expedition e)
        {
            var field=e.weather.GetComponent<FloraField>();
            var track=e.GetComponent<Footprints>();
            int left=track?track.Left:0, right=track?track.Right:0;
            yield return WalkSurface(e,null,1.65f);
            field.Refresh(true);
            track=e.GetComponent<Footprints>();
            Check(track && track.Count>0 && track.Left>left && track.Right>right,
                "both boots leave impressions when walking from the ramp onto the shore");
            var walker=Shader.GetGlobalVector("_FloraWalker");
            var ramp=Shader.GetGlobalVector("_FloraRamp");
            var marks=Shader.GetGlobalVectorArray("_FloraPrints");
            Check(walker.w>1 && Vector3.Distance(walker,e.transform.position)<.05f &&
                ramp.w==1 && Vector3.Distance(ramp,e.steps.RampTip)<.05f,
                "foliage tracks the moving walker and the deployed ramp");
            bool TracksLeg(bool isLeft,string side)
            {
                var bend=Shader.GetGlobalVector("_FloraKnee"+side);
                var tread=Shader.GetGlobalVector("_FloraSole"+side);
                return e.Feet.TryLeg(isLeft,out var knee,out var sole) && bend.w>0 && tread.w>0 &&
                    Vector3.Distance(bend,knee)<.01f && Vector3.Distance(tread,sole)<.01f;
            }
            Check(Shader.GetGlobalVector("_FloraContact").w==1 && TracksLeg(true,"L") && TracksLeg(false,"R"),
                "foliage receives both posed boots and knees at the footfall");
            Check(Shader.GetGlobalVector("_FloraContact").y>0 && marks.Length>0 &&
                marks[0].w>0 && Vector3.Distance(marks[0],e.transform.position)<1.5f,
                "the most recent footfall bends vegetation at the boot position");
            int before=track.Total, standing=track.Count;
            Footprints.Stamp(e,new(3.05f,-.34f,-3.32f),Vector3.right,true);
            Check(track.Total==before,"metal ramp does not take a soil impression");
            yield return new WaitForSeconds(2.1f);
            field.Refresh(true);
            Check(Shader.GetGlobalVector("_FloraContact").y==0 && track.Count>0 && track.Count==track.Total-before+standing,
                "vegetation springs back while the tread marks remain");
            yield return CheckTreadDepth(e,track);
        }

        // Read the height map back. A print has to be a recess with a raised
        // rim at the place the boot struck, and its depth must match the boot.
        static IEnumerator CheckTreadDepth(Expedition e,Footprints track)
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
            var up=e.transform.up;
            var toe=Vector3.ProjectOnPlane(e.transform.forward,up).normalized;
            float depth=0;
            Vector3 strike=default;
            for(int i=0;i<24 && depth<.012f;i++)
            {
                strike=e.transform.position+Quaternion.AngleAxis(i*47,up)*toe*(.5f+.1f*i);
                if(Physics.Raycast(strike+up*2,-up,out var bed,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    depth=Footprints.Stamp(e,strike=bed.point,toe,true);
            }
            Check(depth>=.012f,$"soft ground beside the ramp takes a {1000*depth:F0} mm print");
            yield return null;
            yield return null;
            var map=(RenderTexture)Shader.GetGlobalTexture("_TreadNearMap");
            var frame=Shader.GetGlobalVector("_TreadNear");
            var read=UnityEngine.Rendering.AsyncGPUReadback.Request(map,0,TextureFormat.RGFloat);
            read.WaitForCompletion();
            var texels=read.GetData<Vector2>();
            var p=e.Rotation*strike;
            int x=Mathf.RoundToInt(((p.x-frame.x)*frame.z+.5f)*map.width);
            int y=Mathf.RoundToInt(((p.z-frame.y)*frame.z+.5f)*map.height);
            float low=0, high=0, packed=0;
            int reach=Mathf.CeilToInt(.3f/frame.w);
            for(int j=-reach;j<=reach;j++)
            for(int i=-reach;i<=reach;i++)
            {
                if((uint)(x+i)>=(uint)map.width || (uint)(y+j)>=(uint)map.height) continue;
                var h=texels[(y+j)*map.width+x+i];
                low=Mathf.Min(low,h.x);
                high=Mathf.Max(high,h.x);
                packed=Mathf.Max(packed,h.y);
            }
            Check(!read.hasError && low<-.8f*depth && low>-1.6f*depth && high>.1f*depth && high<depth && packed>.5f,
                $"the print is cut {-1000*low:F0} mm into the ground with a {1000*high:F0} mm rim");
        }

        static IEnumerator CheckFlora(Expedition e)
        {
            var plants=e.weather.GetComponent<FloraField>();
            Check(plants && plants.leaves && plants.leaves.shader.name=="Heliopause/Flora" &&
                !ShaderUtil.ShaderHasError(plants.leaves.shader),
                "surface vegetation has a working leaf shader");
            for(int i=0;i<4;i++) Check(plants.Count(i)>0,$"flora group {i} has {plants.Count(i)} live instances");
            plants.Refresh(true);
            Check(plants.Crossing(3)>0 && plants.GrownPatches<=24,
                $"grass blends across detail levels at {plants.Crossing(3)} roots while settled growth stays within budget");
            int colonies=plants.Population(4);
            Check(colonies>0,$"{colonies} fungal colonies grow in the loaded terrain");
            // Sample actual fissures instead of depending on a particular
            // island. Varying available moisture must affect colony size.
            int caps=0;
            var home=LandingSite.Current;
            for(int i=-48;i<=48 && caps!=14;i++)
            for(int j=-48;j<=48;j++)
            {
                double east=home.East+4*i,north=home.North+4*j;
                if(!OceanWorld.TryLand(east,north,out float deck,out var normal)) continue;
                int size=Habitat.Sample(east,north,deck-1.096f,normal).ColonySize;
                if(size>0) caps|=1<<size;
            }
            Check(caps==14,$"streamed terrain supports solitary, paired and clustered fungi, size mask {caps}");
            var trunks=Object.FindObjectsByType<FloraTrunk>();
            Array.Sort(trunks,(a,b)=>a.transform.position.sqrMagnitude.CompareTo(b.transform.position.sqrMagnitude));
            Check(trunks.Length>1 && Array.TrueForAll(trunks,t=>t.GetComponent<MeshCollider>() &&
                !LandingSite.Clear(home.East+t.transform.localPosition.x,home.North+t.transform.localPosition.z,4.7f)),
                $"{trunks.Length} solid trunks clear of the landing and takeoff corridor");
            Check(Array.TrueForAll(trunks,t=>{
                var site=plants.At(t);
                return site.Suitable(0) && site.Grass>.52f && site.Rock<.65f && site.Soil>.36f && site.Up>.92f;
            }),"every solid trunk grows on sheltered, grassy soil above the waterline");
            // A small patch of turf on top of a narrow rock cannot carry a
            // mature root system. Check ground support out to the drip line.
            foreach(var tree in trunks)
            {
                var root=tree.transform.localPosition;
                float ground=plants.At(tree).Elevation;
                float radius=Mathf.Clamp(3.4f*tree.transform.localScale.x,2.8f,4);
                for(int i=0;i<8;i++)
                {
                    double angle=i*Math.PI/4;
                    double east=e.Local.Latitude*OceanWorld.Radius+root.x+radius*Math.Cos(angle);
                    double north=e.Local.Longitude*OceanWorld.Radius+root.z+radius*Math.Sin(angle);
                    if(!OceanWorld.TryFloor(east,north,out float bed) || Mathf.Abs(ground-bed)>.28f*radius+.002f)
                        throw new InvalidOperationException($"Unsupported roots near ({east:F2},{north:F2}) at {ground:F2} m above bed {bed:F2} m");
                }
            }
            Debug.Log($"PASS {trunks.Length} root zones have ground support in all eight directions");
            Check(Habitat.Sample(home.East,home.North,OceanWorld.Height(home.East,home.North),home.Normal).Grass>.19f,
                "the starting site is on natural turf");
            Check(Array.TrueForAll(trunks,t=>{
                var family=plants.Lineage(t);
                var expected=FloraLineage.For(OceanWorld.World,0,family.Variant,family.Population);
                return family.Species==0 && family.ParentSeed==expected.ParentSeed &&
                    family.VarietySeed==expected.VarietySeed && family.Seed==expected.Seed;
            }),"every solid tree resolves to its local population and parent variety");
            int fallen=plants.Felled;
            var sites=Shader.GetGlobalTexture("_TreeSites") as Texture2D;
            Check(sites && sites.format==TextureFormat.R8 && sites.isReadable,"orbital canopy publishes individual tree sites");
            var prior=sites.GetPixelData<byte>(0).ToArray();
            trunks[0].Strike(Vector3.right,1);
            Check(plants.Felled==fallen,"gentle contact leaves a tree rooted");
            var trunk=trunks[0].transform;
            var stemShape=trunks[0].GetComponent<MeshCollider>();
            var upright=trunk.localRotation;
            var outward=Vector3.ProjectOnPlane(trunk.position,trunk.parent.up).normalized;
            trunks[0].Strike(-outward,9);
            Check(plants.Felled==fallen+1,"heavy contact fells the struck tree");
            plants.Refresh(true);
            int removed=0;
            var current=sites.GetPixelData<byte>(0);
            for(int i=0;i<prior.Length;i++) if(prior[i]>=2 && current[i]==1) removed++;
            Check(removed==1,$"felling one trunk removes {removed} matching tree from distant canopy");
            yield return new WaitForSeconds(.15f);
            plants.Refresh(true);
            float tilt=Quaternion.Angle(upright,trunk.localRotation);
            Check(tilt is >1 and <55 && !stemShape.enabled,$"tree is falling through {tilt:F1} degrees before making ground contact");
            yield return new WaitForSeconds(4.5f);
            plants.Refresh(true);
            var resting=trunk.localRotation;
            var basePoint=trunk.localPosition;
            float gap=float.PositiveInfinity;
            foreach(var v in stemShape.sharedMesh.vertices)
            {
                var q=trunk.parent.InverseTransformPoint(trunk.TransformPoint(v));
                if(OceanWorld.TryFloor(home.East+q.x,home.North+q.z,out float floor))
                    gap=Mathf.Min(gap,q.y+e.Local.Position.y-floor);
            }
            Check(stemShape.enabled && Quaternion.Angle(upright,resting)>35 && gap is >-.25f and <.2f,
                $"fallen trunk is solid and rests on the slope, minimum gap {gap:F3} m");
            plants.Refresh(true);
            Check(Vector3.Distance(trunk.localPosition,basePoint)<.001f && Quaternion.Angle(trunk.localRotation,resting)<.1f,
                "refreshing the landing area preserves the settled trunk");
            var stem=trunks[1];
            stem.Strike(stem.transform.parent.up,.10f);
            yield return new WaitForSeconds(.30f);
            double begin=Time.timeAsDouble;
            do
            {
                stem.Strike(stem.transform.parent.up,.10f);
                if(Time.timeAsDouble-begin<.38 && plants.Felled!=fallen+1)
                    throw new Exception("Separated contacts counted as continuous load");
                yield return null;
            } while(Time.timeAsDouble-begin<.75);
            Check(plants.Felled==fallen+2,"trunk buckles under sustained vertical landing load");
        }

        static void CheckTreePassage(Expedition e)
        {
            e.StopTurn(Quaternion.identity);
            AtLandingSite(e,4);
            e.weather.Simulate(e,1f/60);
            var flora=e.weather.GetComponent<FloraField>();
            flora.Refresh(true);
            var trees=Array.FindAll(Object.FindObjectsByType<FloraTrunk>(),t=>t.GetComponent<MeshCollider>().enabled);
            Check(trees.Length>=2,"two generated standing trees available for collision sweeps");
            var sweep=new HullSweep();
            // Use real generated trunks and a fixed approach path. A second
            // obstacle checks that felling the tree cannot skip a rock behind it.
            var rock=GameObject.CreatePrimitive(PrimitiveType.Cube);
            rock.GetComponent<BoxCollider>().enabled=false;
            rock.GetComponent<Renderer>().enabled=false;
            rock.AddComponent<MeshCollider>().sharedMesh=rock.GetComponent<MeshFilter>().sharedMesh;
            rock.transform.position=new(0,.74f,10);
            rock.transform.localScale=Vector3.one*.2f;
            rock.SetActive(false);
            try
            {
                foreach(var tree in trees) tree.GetComponent<MeshCollider>().enabled=false;
                for(int i=0;i<2;i++)
                {
                    var tree=trees[i];
                    var shape=tree.GetComponent<MeshCollider>();
                    int count=flora.Felled;
                    tree.transform.SetPositionAndRotation(new(0,-1,8.45f),Quaternion.identity);
                    shape.enabled=true;
                    rock.SetActive(i==1);
                    Physics.SyncTransforms();
                    AtLandingSite(e,4);
                    var motion=Vector3.forward*4;
                    var speed=Vector3.forward;
                    sweep.Resolve(e,Quaternion.identity,ref speed,ref motion,4);
                    Check(shape.enabled && flora.Felled==count && motion.z<2.5f && e.damage.Integrity==100,
                        $"a gentle bow contact stops against a standing trunk at {motion}");
                    motion=Vector3.forward*4;
                    speed=Vector3.forward*20;
                    sweep.Resolve(e,Quaternion.identity,ref speed,ref motion,.2f);
                    Check(!shape.enabled && flora.Felled==count+1 && e.damage.Integrity is >0 and <100,
                        $"a 20 m/s strike fells one tree and leaves {e.damage.Integrity:F1}% hull integrity");
                    if(i==0)
                        Check(motion.z is >3.3f and <=4.001f && speed.z is >15 and <20,
                            $"breaking through the trunk retains {speed.z:F1} m/s across {motion.z:F2} m");
                    else
                        Check(motion.z is >1.7f and <2.86f,$"rock behind the tree arrests the bow after {motion.z:F2} m");
                    e.damage.Service();
                }
            }
            finally
            {
                rock.SetActive(false);
                Object.Destroy(rock);
                for(int i=2;i<trees.Length;i++) trees[i].GetComponent<MeshCollider>().enabled=true;
                flora.Refresh(true);
                Physics.SyncTransforms();
            }
        }

        static void CheckShipDetail(Expedition e)
        {
            var detail=e.damage.GetComponent<ShipDetail>();
            Check(detail && detail.isActiveAndEnabled,"ship selects geometry for the player camera");
            var eye=e.eyes.transform;
            var saved=eye.position;
            static long Indices(Mesh mesh)
            {
                long count=0;
                for(int i=0;i<mesh.subMeshCount;i++) count+=mesh.GetIndexCount(i);
                return count;
            }
            void Inspect(Transform model,string resource,string required)
            {
                var asset=Resources.Load<GameObject>(resource);
                Check(asset && asset.transform.Find(required),resource+" includes "+required);
                long full=0,reduced=0;
                foreach(var proxy in asset.GetComponentsInChildren<MeshFilter>(true))
                {
                    var part=model.Find(proxy.name);
                    var source=part.GetComponent<MeshFilter>();
                    eye.position=part.GetComponent<Renderer>().bounds.center;
                    detail.Refresh();
                    var near=source.sharedMesh;
                    eye.position=Vector3.up*80;
                    detail.Refresh();
                    var far=source.sharedMesh;
                    long before=Indices(near),after=Indices(far);
                    Check(far==proxy.sharedMesh && ShipDetail.PhysicalMesh(source)==near &&
                        near.subMeshCount==far.subMeshCount && after>0 && after<=before*.65 &&
                        part.TransformVector(far.bounds.min-near.bounds.min).magnitude<.03f &&
                        part.TransformVector(far.bounds.max-near.bounds.max).magnitude<.03f,
                        $"{resource}/{proxy.name} draws {after/3} of {before/3} triangles with original collision mesh");
                    full+=before;
                    reduced+=after;
                }
                Check(full>0 && reduced<full,$"{resource} triangle count {full/3} near, {reduced/3} far");
            }
            try
            {
                Inspect(e.damage.skin.transform,"HullLOD","Hull");
                Inspect(e.avionics.transform,"CabinLOD","FlightDeck");
            }
            finally
            {
                eye.position=saved;
                detail.Refresh();
            }
        }

        static IEnumerator CheckLighting(Expedition e)
        {
            var pipeline=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Check(pipeline && e.eyes.GetUniversalAdditionalCameraData().renderPostProcessing,
                "player camera renders through the active URP post-processing path");
            int pc=Array.IndexOf(QualitySettings.names,"PC");
            var desktop=pc<0 ? null : QualitySettings.GetRenderPipelineAssetAt(pc) as UniversalRenderPipelineAsset;
            Check(desktop && desktop.useSRPBatcher && desktop.gpuResidentDrawerMode==GPUResidentDrawerMode.InstancedDrawing,
                "PC quality enables SRP batching and GPU resident instanced drawing");
            bool compatible=desktop.IsGPUResidentDrawerSupportedBySRP(out string reason,out _);
            Check(compatible,"PC renderer supports GPU resident drawing "+reason);
            var probes=ProbeReferenceVolume.instance;
            if(!probes.isInitialized || !probes.DataHasBeenLoaded())
            {
                static bool Lit(Color c) => float.IsFinite(c.r+c.g+c.b) && c.maxColorComponent>0;
                var local=Quaternion.Inverse(e.Rotation);
                var light=new Color[3];
                RenderSettings.ambientProbe.Evaluate(new[]{local*Vector3.up,local*Vector3.right,local*Vector3.down},light);
                Check(RenderSettings.ambientMode==AmbientMode.Custom && Array.TrueForAll(light,Lit) &&
                    light[0].grayscale>light[2].grayscale,"daylight lights sky, horizon and ground without baked probes");
            }
            if(!QualitySettings.realtimeReflectionProbes)
            {
                Check(Shader.GetGlobalVector("_CabinProbe").w==0,"disabled reflections leave no live cabin probe");
                yield break;
            }
            var probe=e.weather.GetComponentInChildren<ReflectionProbe>();
            Check(probe && probe.isActiveAndEnabled && probe.mode==ReflectionProbeMode.Realtime &&
                probe.refreshMode==ReflectionProbeRefreshMode.ViaScripting &&
                probe.timeSlicingMode==ReflectionProbeTimeSlicingMode.IndividualFaces && probe.hdr &&
                probe.boxProjection && probe.bounds.Contains(e.eyes.transform.position),
                "box-projected cabin reflection covers the player and updates in slices");
            for(int i=0;i<90 && Shader.GetGlobalVector("_CabinProbe").w==0;i++) yield return null;
            var cube=Shader.GetGlobalTexture("_CabinRadiance");
            Check(cube && cube==probe.texture && cube.dimension==TextureDimension.Cube && cube.width==probe.resolution &&
                Shader.GetGlobalVector("_CabinProbe").w==1,"completed cabin cubemap reaches the ship shaders");
        }

        static IEnumerator CheckCameraResponse(Expedition e,Mouse gaze)
        {
            var camera=e.eyes;
            var lens=camera.GetComponent<CameraResponse>();
            Check(lens && lens.isActiveAndEnabled,"camera response is attached to the active player view");
            const GraphicsFormat format=GraphicsFormat.R32G32B32A32_SFloat;
            bool metering=SystemInfo.supportsAsyncGPUReadback &&
                SystemInfo.IsFormatSupported(format,GraphicsFormatUsage.Render) &&
                SystemInfo.IsFormatSupported(format,GraphicsFormatUsage.ReadPixels);
            if(metering)
            {
                // Meter two uniform fields before grading. Await actual readback
                // across frames without synchronously stalling the GPU.
                var saved=(camera.targetTexture,camera.clearFlags,camera.backgroundColor,camera.cullingMask,RenderTexture.active);
                var target=RenderTexture.GetTemporary(160,90,24,RenderTextureFormat.ARGB32);
                try
                {
                    camera.targetTexture=target;
                    camera.cullingMask=0;
                    camera.clearFlags=CameraClearFlags.SolidColor;
                    foreach(bool dark in new[]{true,false})
                    {
                        camera.backgroundColor=dark ? Color.black : Color.white;
                        bool Adapted() => dark ? lens.MeteredLuminance is >=.0039f and <.01f && lens.ExposureEV>.14f :
                            lens.MeteredLuminance is >.5f and <=4.01f && lens.ExposureEV<.12f;
                        for(int i=0;i<16 && (i==0 || !Adapted());i++)
                            yield return new WaitForSecondsRealtime(.18f);
                        Check(Adapted() && lens.ExposureEV is >=-.451f and <=.611f,
                            $"meter on {camera.backgroundColor} reads {lens.MeteredLuminance:F4}, exposure {lens.ExposureEV:F3} EV");
                    }
                }
                finally
                {
                    camera.targetTexture=saved.targetTexture;
                    camera.clearFlags=saved.clearFlags;
                    camera.backgroundColor=saved.backgroundColor;
                    camera.cullingMask=saved.cullingMask;
                    RenderTexture.active=saved.active;
                    RenderTexture.ReleaseTemporary(target);
                }
            }
            else Check(lens.MeteredLuminance==0 && Mathf.Approximately(lens.ExposureEV,.13f),
                "unsupported meter keeps the base film exposure");

            bool lights=e.systems.IsOn("Cabin");
            try
            {
                e.systems.Toggle("Cabin");
                yield return new WaitForSecondsRealtime(.4f);
                Check(e.systems.IsOn("Cabin")!=lights && lens.ExposureEV is >=-.451f and <=.611f &&
                    (!metering || lens.MeteredLuminance is >=.0039f and <=4.01f),
                    "switching cabin lights leaves the camera within its exposure limits");
            }
            finally { if(e.systems.IsOn("Cabin")!=lights) e.systems.Toggle("Cabin"); }
            float peak=0;
            // Off until somebody asks for it. From here on it has something to clear.
            e.Settings.blur=35;
            for(int i=0;i<4;i++)
            {
                InputSystem.QueueStateEvent(gaze,new MouseState{delta=Vector2.right*((i%2==0?18:-18)/e.Settings.look)});
                InputSystem.Update();
                yield return null;
                peak=Mathf.Max(peak,lens.BlurIntensity);
            }
            InputSystem.QueueStateEvent(gaze,new MouseState());
            InputSystem.Update();
            Check(peak is >0 and <=.141f,$"fast head turn engages bounded motion blur at {peak:F3}");

            // Resuming via Escape saves preferences. Leave the user's copy untouched.
            const string key="Heliopause.preferences";
            string preferences=PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;
            try
            {
                yield return Tap(Key.Escape);
                yield return Tap(Key.Tab);
                Check(e.Paused && !e.Pack.Open,"Tab cannot replace the Escape menu with inventory");
                float held=lens.ExposureEV;
                yield return new WaitForSecondsRealtime(.25f);
                Check(e.Paused && lens.BlurIntensity==0 && lens.ExposureEV==held,
                    "pause clears motion blur and holds exposure");
                yield return Tap(Key.Escape);
                Check(!e.Paused && lens.BlurIntensity==0,"resuming does not smear the view");
            }
            finally
            {
                if(e.Paused) e.SetPaused(false);
                if(preferences==null) PlayerPrefs.DeleteKey(key);
                else PlayerPrefs.SetString(key,preferences);
                PlayerPrefs.Save();
            }
        }

        static IEnumerator CheckSlots(Expedition e,Mouse mouse)
        {
            var bag=e.Pack;
            bool Initial()
            {
                for(int i=7;i<Inventory.SlotCount;i++) if(bag[i]!=Inventory.Tool.None) return false;
                return bag[0]==Inventory.Tool.Cartridge && bag[1]==Inventory.Tool.Monocular &&
                    bag[2]==Inventory.Tool.Detector && bag[3]==Inventory.Tool.Builder && bag[4]==Inventory.Tool.Kit &&
                    bag[5]==Inventory.Tool.Foam && bag[6]==Inventory.Tool.Mover;
            }
            Rect Slot(int i) => Inventory.SlotRect(i,1280,800);
            bool grid=Inventory.BeltSize==8 && Inventory.SlotCount==32;
            for(int i=0;i<32;i++)
            {
                var r=Slot(i);
                grid&=r.width>0 && r.height>0 && r.x>=0 && r.xMax<=1280 && r.y>=0 && r.yMax<=800;
                grid&=r.y==Slot(i-i%8).y && r.x==Slot(i%8).x;
                for(int j=0;j<i;j++) grid&=!r.Overlaps(Slot(j));
            }
            Check(grid && Slot(8).y<Slot(16).y && Slot(16).y<Slot(24).y && Slot(24).yMax<Slot(0).y,
                "three storage rows of eight fit above the hotbar without overlapping");
            // Drive the same screen-space drag path as a real pointer. The
            // inventory scales its virtual layout and uses an upper-left origin.
            IEnumerator Move(int slot,bool held)
            {
                float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f);
                var point=Inventory.SlotRect(slot,Screen.width/scale,Screen.height/scale).center*scale;
                point.y=Screen.height-point.y;
                var state=new MouseState{position=point};
                InputSystem.QueueStateEvent(mouse,held?state.WithButton(MouseButton.Left):state);
                InputSystem.Update();
                yield return null;
            }
            IEnumerator Drag(int source,int destination)
            {
                yield return Move(source,true);
                Check(bag.Dragging==source,$"drag begins on slot {source+1}");
                yield return Move(destination,true);
                yield return Move(destination,false);
                Check(bag.Dragging==-1 && bag.Open && e.Paused,"release ends the drag without resuming play");
            }
            yield return Tap(Key.Tab);
            Check(bag.Open && Initial() && bag.Held==Inventory.Tool.None,
                "spare air, monocular, scanner, builder, crate, foam and soil hose occupy the first seven hotbar slots");
            yield return Move(2,true);
            yield return Tap(Key.Escape);
            yield return Move(5,false);
            Check(Initial() && bag.Dragging==-1 && bag.Open && e.Paused,"Escape cancels a drag without moving the tool");
            yield return Drag(2,1);
            Check(bag[1]==Inventory.Tool.Detector && bag[2]==Inventory.Tool.Monocular,"occupied slots swap tools");
            yield return Drag(1,7);
            Check(bag[1]==Inventory.Tool.None && bag[7]==Inventory.Tool.Detector,"unused hotbar slot accepts the scanner");
            yield return Tap(Key.Tab);
            yield return Tap(Key.Digit2);
            Check(!bag.Open && !e.Paused && bag.Held==Inventory.Tool.None,"empty hotbar key does nothing");
            yield return Tap(Key.Digit8);
            yield return new WaitForSeconds(.25f);
            Check(bag.ScannerEquipped && !bag.Open && !e.Paused && e.Tools.Visible &&
                e.Tools.Current==Inventory.Tool.Detector && e.Tools.Screen,"8 raises the scanner assigned to the final hotbar slot");
            yield return Tap(Key.Tab);
            Check(!e.Tools.Visible && !bag.Scanner.Operating,"the open pack suspends the held scanner");
            // The field suit opens twenty storage pockets. The last four are closed.
            yield return Drag(7,27);
            Check(!bag.ScannerEquipped && bag[7]==Inventory.Tool.None && bag[27]==Inventory.Tool.Detector,
                "moving the held scanner into storage stows it");
            yield return Tap(Key.Numpad8);
            Check(bag.Open && bag.Held==Inventory.Tool.None,"a stored item is unbound");
            yield return Drag(27,16);
            yield return Drag(16,8);
            yield return Drag(8,6);
            yield return Tap(Key.Numpad7);
            Check(!bag.Open && bag.ScannerEquipped,"keypad 7 raises the newly assigned detector");
            yield return Tap(Key.Digit7);
            yield return Tap(Key.Tab);
            yield return Drag(6,8);
            yield return Drag(8,1);
            yield return Drag(1,2);
            Check(Initial(),"returning tools from storage restores the original hotbar");
            yield return Tap(Key.Tab);
            yield return Tap(Key.Numpad2);
            Check(bag.Equipped && !bag.Open && !e.Paused,"keypad hotkeys follow the same slot assignments");
            yield return Tap(Key.Digit2);
            Check(bag.Held==Inventory.Tool.None && !e.Tools.Visible,"using the held hotkey again stows the instrument");
        }

        static IEnumerator CheckInventory(Expedition e,Mouse mouse)
        {
            var bag=e.Pack;
            float normal=e.eyes.fieldOfView;
            yield return Tap(Key.Tab);
            Check(bag.Open && e.Paused && Time.timeScale==1 && bag.Reserve==600,
                "Tab opens the carried supplies while simulation continues");
            yield return Tap(Key.Digit1);
            Check(bag.Open && bag.Reserve==600 && e.SuitSeconds==600,"a full suit cannot waste stored oxygen");
            yield return Tap(Key.Escape);
            Check(!bag.Open && !e.Paused,"Escape closes inventory directly to play");
            yield return Tap(Key.Tab);
            yield return Tap(Key.Digit2);
            yield return new WaitForSeconds(.25f);
            Check(!bag.Open && !e.Paused && bag.Equipped && !bag.Scoped && e.Tools.Current==Inventory.Tool.Monocular,
                "equipping the monocular raises it in the right hand");
            InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Right));
            InputSystem.Update();
            yield return new WaitForSeconds(.55f);
            float zoom=Mathf.Tan(normal*Mathf.Deg2Rad*.5f)/Mathf.Tan(e.eyes.fieldOfView*Mathf.Deg2Rad*.5f);
            Check(bag.Scoped && !e.Tools.Visible && Mathf.Abs(zoom-6)<.1f,$"held secondary mouse gives {zoom:F2}x magnification");
            InputSystem.QueueStateEvent(mouse,new MouseState());
            InputSystem.Update();
            yield return new WaitForSeconds(.55f);
            Check(!bag.Scoped && e.Tools.Current==Inventory.Tool.Monocular && Mathf.Abs(e.eyes.fieldOfView-normal)<.1f,"releasing the monocular restores normal vision");
            yield return Tap(Key.Tab);
            yield return Tap(Key.Digit2);
            Check(!bag.Equipped && !e.Paused && !bag.Open,"return monocular to inventory");
        }

        static void AtLandingSite(Expedition e,float clearance)
        {
            var site=LandingSite.Current;
            e.Local.ManualEntry(site.Latitude,site.Longitude,site.Deck+clearance,Vector3.zero);
        }

        static uint SessionSeed => uint.TryParse(Environment.GetEnvironmentVariable("HELIOPAUSE_SITE_SEED"),
            out uint supplied)?supplied:1;

        static void CheckCrew()
        {
            static bool Allowed(string address)=>CrewTransport.IsPrivate(System.Net.IPAddress.Parse(address));
            Check(Allowed("127.0.0.1") && Allowed("10.0.0.1") && Allowed("192.168.1.1") &&
                Allowed("172.16.0.1") && Allowed("172.31.0.1") && Allowed("100.64.0.1") && Allowed("100.127.0.1") &&
                !Allowed("172.32.0.1") && !Allowed("100.63.0.1") && !Allowed("100.128.0.1") &&
                !Allowed("0.0.0.0") && !Allowed("::1") && !Allowed("203.0.113.1"),
                "crew address filter accepts local and shared IPv4 ranges and rejects wildcard, public and IPv6 addresses");

            var front=new CrewWeather { Start=5000, Preset=WeatherPreset.Tornado,
                East=912345.25, North=Math.PI*OceanWorld.RadiusOf(OchreStorms.World)+2, Direction=Vector2.up };
            Check(!front.Valid(0,5400),"Vesper rejects an Ochre tornado");
            front.World=OchreStorms.World;
            var forged=front;
            forged.Direction=Vector2.zero;
            Check(!forged.Valid(0,5400),"network storm requires a unit heading");
            forged=front;
            forged.Start=5401;
            Check(!forged.Valid(0,5400) && !front.Valid(5100,5400),"network storm cannot start in the future");
            forged=front;
            forged.North=double.NaN;
            Check(!forged.Valid(0,5400) && !front.Valid(0,double.NaN),
                "invalid weather coordinates and time rejected");
            var received=JsonUtility.FromJson<CrewWeather>(JsonUtility.ToJson(front));
            Check(received.Valid(0,5400) && received.Preset==front.Preset && received.Start==front.Start &&
                Math.Abs(received.North-front.North)<.001 && received.East==front.East,
                "storm origin and phase survive the crew wire format across the longitude seam");
            var sky=new Squall();
            var column=OceanWorld.Point(.23,-.47);
            sky.Seek(100,0,column);
            sky.Follow(100.09,0,column);
            Check(Mathf.Abs(sky.Seconds-100.09f)<.001f && sky.Drift!=Vector3.zero,"weather takes the session's time as given");
            sky.Follow(5400,0,column);
            var referenceSky=new Squall();
            referenceSky.Seek(5400,0,column);
            Check(sky.Seconds==5400 && sky.Wind==referenceSky.Wind && sky.Rain==referenceSky.Rain &&
                sky.Drift==Vector3.zero,"recover the host weather after suspension without integrating old gusts");

            // Cross the longitude seam with the local pilot facing east.
            var local=new CrewFrame { Longitude=Math.PI-20/OceanWorld.Radius, Rotation=Quaternion.Euler(0,90,0) };
            var remote=new CrewFrame { Longitude=-local.Longitude, Rotation=Quaternion.identity, Altitude=2 };
            Check(CrewCoordinates.Relative(local,remote,out var point,out var facing) &&
                Vector3.Distance(point,new Vector3(-40,2,0))<.01f && (facing*Vector3.forward-Vector3.left).magnitude<.001f,
                $"nearby vessel across the longitude seam appears 40 m to port and 2 m up at {point}");
            remote.Latitude=double.NaN;
            Check(!CrewCoordinates.Relative(local,remote,out _,out _) && float.IsPositiveInfinity(CrewCoordinates.Distance(local,remote)),
                "invalid crew coordinates cannot place or board a vessel");

            var pilots=new CrewPilot[LandingSite.FirstBerths];
            try
            {
                for(int i=0;i<pilots.Length;i++)
                {
                    var site=CrewCoordinates.Landing(1,i);
                    int id=i*7;
                    pilots[i]=new CrewPilot { Peer=id,Leader=id,Aboard=id,Dock=i,Frame=new CrewFrame {
                        World=site.World,Latitude=site.Latitude,Longitude=site.Longitude,Altitude=site.Deck,
                        Rotation=site.Pose,Landed=true } };
                    Check(site.Valid && OceanWorld.TryLand(site.East+5.25,site.North-3.32,out _,out var ramp) && ramp.y>.96f &&
                        Array.TrueForAll(LandingGear.Feet,f=>OceanWorld.TryLand(site.East+f.x,site.North+f.z,out _,out _)),
                        $"crew berth {i} has dry landing pads and a walkable ramp exit");
                }
                for(int i=0;i<pilots.Length;i++)
                {
                    var frame=pilots[i].Frame;
                    Check(LandingSite.Clear(frame.Latitude*OceanWorld.Radius,frame.Longitude*OceanWorld.Radius,0),
                        $"crew berth {i} remains reserved after the last pilot joins");
                    for(int j=0;j<i;j++)
                    {
                        float distance=CrewCoordinates.Distance(frame,pilots[j].Frame);
                        Check(distance>=40 && distance<=CrewParty.BoardingRange,$"crew berths {i} and {j} are {distance:F1} m apart");
                    }
                }
            }
            finally { LandingSite.Find(SessionSeed); }

            var host=pilots[0];
            var guest=pilots[1];
            var member=pilots[2];
            bool Act(int sender,CrewAction action,int target)=>CrewParty.Apply(pilots,sender,action,target);
            Check(!Act(-1,CrewAction.Invite,7) && !Act(0,CrewAction.Invite,1) && !Act(0,(CrewAction)999,7) &&
                !Act(7,CrewAction.Board,0) && Act(0,CrewAction.Invite,7) && !Act(7,CrewAction.Accept,14) &&
                !Act(7,CrewAction.Board,0) && guest.Aboard==7 && guest.InvitedBy==0 &&
                Act(7,CrewAction.Decline,0) && !Act(7,CrewAction.Accept,0),
                "crew rejects unknown peers, spoofed or stale accepts and boarding before acceptance");
            Check(Act(0,CrewAction.Invite,7) && Act(7,CrewAction.Accept,0) && !Act(7,CrewAction.Invite,14) &&
                Act(0,CrewAction.Invite,14) && Act(14,CrewAction.Accept,0) && Act(0,CrewAction.Invite,21),
                "only the party leader can invite more pilots");
            var parked=guest.Frame;
            guest.Frame.World=1;
            Check(!Act(7,CrewAction.Board,0),"boarding cannot cross worlds");
            guest.Frame=host.Frame;
            guest.Frame.Altitude+=251;
            Check(!Act(7,CrewAction.Board,0),"boarding rejects a ship beyond 250 m");
            guest.Frame=parked;
            guest.Frame.Landed=false;
            Check(!Act(7,CrewAction.Board,0) && !Act(0,CrewAction.Board,7),"both vessels must land before boarding");
            guest.Frame.Landed=true;
            Check(Act(7,CrewAction.Board,0) && guest.Aboard==0 && !Act(0,CrewAction.Board,14) &&
                !Act(14,CrewAction.Board,7) && !Act(14,CrewAction.Hatch,0) && Act(7,CrewAction.Hatch,0),
                "boarding prevents nested visits and grants only the guest hatch access");
            host.Frame.Landed=false;
            Check(Act(7,CrewAction.Hatch,0) && !Act(7,CrewAction.Return,14) && Act(7,CrewAction.Return,7) &&
                guest.Aboard==7 && guest.Leader==0,"in flight the guest can open the hatch and return home");
            host.Frame.Landed=true;
            Check(Act(7,CrewAction.Board,14) && !Act(7,CrewAction.Remove,14) && Act(0,CrewAction.Remove,14) &&
                guest.Aboard==7 && member.Leader==14 && Act(7,CrewAction.Board,0) && Act(7,CrewAction.Leave,7) &&
                guest.Leader==7 && guest.Aboard==7,"removal and voluntary departure return affected passengers");
            Check(Act(0,CrewAction.Invite,7) && Act(7,CrewAction.Accept,0) && Act(7,CrewAction.Board,0),
                "a former passenger can rejoin and board again");
            CrewParty.Depart(pilots,0);
            Check(Array.TrueForAll(pilots,p=>p.Leader==p.Peer && p.Aboard==p.Peer && p.InvitedBy==-1),
                "captain disconnect returns guests, disbands the party and clears pending invitations");
        }

        static void CheckGeneratedStart(Expedition e)
        {
            var site=LandingSite.Current;
            uint seed=SessionSeed;
            bool Same(LandingSite a)=>a.East==site.East && a.North==site.North && a.Deck==site.Deck;
            Check(site.Valid && Math.Abs(e.Local.Latitude-site.Latitude)*OceanWorld.Radius<.01 &&
                Math.Abs(e.Local.Longitude-site.Longitude)*OceanWorld.Radius<.01 &&
                Mathf.Abs(e.Local.Position.y-site.Deck)<.1f && Quaternion.Angle(e.Rotation,site.Pose)<1 &&
                OceanWorld.TryFloor(site.East,site.North,out float floor) && Mathf.Abs(floor-OceanWorld.Height(site.East,site.North))<.001f &&
                floor>0 && !e.Afloat && !e.Hovering && e.GearDown,
                $"session {seed} starts on streamed terrain at {site.East:F0}, {site.North:F0}, deck {site.Deck:F2} m");
            var other=LandingSite.Find(seed^3u);
            var replay=LandingSite.Find(seed);
            Check(!Same(other) && Same(replay),"different sessions survey different sites and the same seed repeats its clearing");
        }

        // The owner tests by this list, so no build leaves without its own short entry.
        static void CheckChangeList()
        {
            var builds=WhatsNew.Read(WhatsNew.Source);
            Check(builds.Count>0 && builds[0].build==Instruments.BuildNumber && builds[0].lines.Count is >0 and <=24 &&
                builds[0].lines.TrueForAll(line=>line.Length<=70),
                $"the change list starts with build {Instruments.BuildNumber} and stays short");
        }

        static void CheckShotHistory()
        {
            CheckShotCosts();
            var history=new Snapshots.History();
            Check(history.Before(10).Length==0 && history.Advance(10,80,false,true) &&
                history.Latest.Frames==0 && history.Latest.Seconds==0,"first picture sample anchors the clock");
            for(int i=1;i<=30;i++) history.Advance(10+i/60.0,1000f/60,true,false);
            var steady=history.Latest;
            Check(history.Before(10.5).Length==2 && steady.Frames==30 && steady.Seconds==.5f && steady.Milliseconds<17 &&
                !steady.Unfocused && !steady.Paused,"steady 60 fps excludes startup");
            history.Advance(10.6,100,false,false);
            history.Advance(10.8,200,true,false);
            history.Advance(11.125,325,true,false);
            var burst=history.Latest;
            Check(burst.Frames==3 && burst.Seconds==.625f && burst.Milliseconds==325 &&
                burst.Unfocused && !burst.Paused,"slow frames include overshoot and earlier focus loss");
            history.Advance(11.375,250,true,true);
            history.Advance(11.625,250,true,false);
            Check(history.Latest.Paused && !history.Latest.Unfocused,"resuming retains the pause marker");
            for(int i=1;i<=20;i++) history.Advance(11.625+i*.025,25,true,false);
            var slow=history.Latest;
            history.Advance(12.15,25,true,false);
            for(int i=1;i<=28;i++) history.Advance(12.15+i*.475/28,475f/28,true,false);
            Check(slow.Frames==20 && history.Latest.Frames==29 && slow.Seconds==history.Latest.Seconds &&
                slow.Milliseconds==history.Latest.Milliseconds && !slow.Paused && !slow.Unfocused,
                "frame counts distinguish 40 from 58 fps with the same 25 ms peak");
            for(int i=1;i<=61;i++) history.Advance(12.625+i*.5,500,true,false);
            var way=history.Before(43.25);
            Check(way.Length==60 && way[0].Ago==.125f && way[59].Ago==29.625f &&
                !way[59].Paused && !way[59].Unfocused && history.Before(43.5)[0].Ago==.375f,
                "pictures keep the newest thirty seconds without changing the track");
        }

        // A new ship or world has to be named in the file as well, or reports leave it out.
        static void CheckShotReport()
        {
            var schema=ShotReport.Schema();
            var fields=(Newtonsoft.Json.Linq.JObject)schema["properties"];
            bool Known(string field,string name) => ShotReport.Fits(name,(Newtonsoft.Json.Linq.JObject)fields[field],schema);
            bool all=true;
            foreach(var ship in ShipType.All) all&=Known("Ship",ship.Name);
            foreach(var seat in Enum.GetNames(typeof(Expedition.Station))) all&=Known("Seat",seat);
            for(int i=0;i<OceanWorld.WorldCount;i++) all&=Known("World",OceanWorld.Name(i));
            Check(all && !Known("Ship","Nobody"),"ShotReport.json names every ship, seat and world");
        }

        static void CheckShotCosts()
        {
            var costs=new Snapshots.Costs();
            var batch=new FrameTiming[2];
            costs.Add(batch,2,0);
            Check(costs.Before(1).Length==0,"missing native timings leave no invented frames");
            for(ulong i=2;i<=302;i+=2)
            {
                batch[0]=new FrameTiming { frameStartTimestamp=i, cpuFrameTime=i, cpuMainThreadFrameTime=9,
                    cpuRenderThreadFrameTime=7, gpuFrameTime=6, cpuMainThreadPresentWaitTime=3 };
                batch[1]=new FrameTiming { frameStartTimestamp=i-1, cpuFrameTime=i-1 };
                if(i%4==0) (batch[0],batch[1])=(batch[1],batch[0]);
                int newest=costs.Add(batch,2,i);
                if(batch[newest].frameStartTimestamp!=i) Check(false,"render scale needs the latest native frame");
                costs.Add(batch,2,i+.25);
            }
            var frames=costs.Before(303);
            Check(frames.Length==300 && frames[0].FrameMs==302 && frames[1].FrameMs==301 &&
                frames[299].FrameMs==3 && frames[0].ObservedAgo==1 && costs.Before(304)[0].ObservedAgo==2,
                "shots keep 300 distinct completed frames newest first across overlap and wrap");
            Check(frames[0].MainMs==9 && frames[0].RenderMs==7 && frames[0].GpuMs==6 &&
                frames[0].PresentWaitMs==3,"shots separate main, render, GPU and present wait");
        }

        static void CheckShotNumbers()
        {
            string folder=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"HeliopauseShots."+Guid.NewGuid());
            int empty=Snapshots.Next(folder);
            System.IO.Directory.CreateDirectory(folder);
            try
            {
                foreach(var name in new[]{"0002.png","0011.json","notes.txt","-40.png"})
                    System.IO.File.WriteAllText(System.IO.Path.Combine(folder,name),"");
                Check(empty==1 && Snapshots.Next(folder)==12,"pictures count on from the highest number and ignore other files");
            }
            finally { System.IO.Directory.Delete(folder,true); }
        }

        static IEnumerator CheckTitle(Expedition e)
        {
            var start=e.eyes.transform.position;
            var battery=e.PowerPercent;
            var position=e.Local.Position;
            e.OpenTitle();
            Check(!e.weather.DebugPanel.Available(e) && !e.CanTestShip,"test flights are unavailable at the title");
            var air=e.weather.Airflow;
            Check(air.Rain<.01f && air.Coverage<.5f && e.Sun.Flux>0,
                $"A calm hour opens in sunlight with {air.Coverage:P0} cloud and {air.Rain:P0} rain");
            e.StageWeather(true);
            Check(air.Rain>.3f && air.Coverage>.5f,
                $"A storm shows {air.Coverage:P0} cloud and {air.Rain:P0} rain");
            Check(e.AtTitle && e.Paused && AudioListener.pause && Time.timeScale==0 &&
                (!TitleView.Current || !e.eyes.enabled) && Vector3.Distance(start,e.eyes.transform.position)<.15f,
                "the title pauses flight and power, and never draws the landing site");
            yield return Tap(Key.Escape);
            Check(e.AtTitle && e.TitleSettings,"Escape opens settings while the title stays active");
            yield return Tap(Key.Enter);
            Check(e.AtTitle && e.TitleSettings,"Enter in settings cannot launch a session");
            yield return Tap(Key.Escape);
            Check(e.AtTitle && !e.TitleSettings && e.PowerPercent==battery && e.Local.Position==position,
                "dismissing title settings leaves ship position and reserve untouched");
            // Stage the overwrite prompt without creating or reading a player's save.
            typeof(Instruments).GetField("confirmNew",System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).SetValue(e.GetComponent<Instruments>(),true);
            Press(Key.LeftShift,Key.Escape);
            yield return null;
            Press();
            yield return null;
            Check(e.AtTitle && e.TitleSettings && e.Paused,"Shift Escape opens settings over the save replacement prompt");
            yield return Tap(Key.Escape);
            Check(e.AtTitle && !e.TitleSettings && e.Paused && air.Rain>.3f &&
                e.PowerPercent==battery && e.Local.Position==position,
                "one Escape returns to the title without a stale replacement prompt");
            // The rest of the flight checks use the full belt and this forecast.
            e.RequestNew();
            Check(e.Boarding && e.AtTitle && e.Paused,"free flight begins the landing survey while flight is paused");
            // After a change to a large shader the first frame waits minutes for its compiler.
            double entryDeadline=Time.realtimeSinceStartupAsDouble+900;
            while(e.Boarding && Time.realtimeSinceStartupAsDouble<entryDeadline) yield return null;
            Check(!e.Boarding && !e.AtTitle && !e.Paused && !AudioListener.pause && Time.timeScale==1 &&
                air.Rain>.3f && e.eyes.enabled && e.Seat==Expedition.Station.Walking &&
                e.suit.gameObject.activeSelf && Vector3.Distance(start,e.eyes.transform.position)<.15f,
                "free flight starts a playable session at the cabin camera"+(e.Boarding?", waits for "+e.Waiting:""));
        }

        // Replay a GPU whose cost follows the pixels, at 60 frames a second.
        static void CheckRenderScale()
        {
            (float scale,int changes) Hold(float native,float seconds,ref RenderScale.Governor governor)
            {
                const float budget=1f/60;
                int changes=0;
                for(float t=0;t<seconds;)
                {
                    float gpu=native*governor.Scale*governor.Scale/1000, frame=Mathf.Ceil(gpu/budget)*budget;
                    if(governor.Tick(frame,frame>1.2f*budget)) changes++;
                    t+=frame;
                }
                return (governor.Scale,changes);
            }
            var light=new RenderScale.Governor();
            Check(Hold(15,120,ref light)==(1,0),"a scene inside its budget is never rescaled");
            var heavy=new RenderScale.Governor();
            var (settled,tries)=Hold(20,300,ref heavy);
            Check(settled*settled*20<16.6f && tries is >1 and <24,
                $"a 20 ms scene is held at {settled:P0} and tries native resolution less often, {tries} changes in five minutes");
            var after=Hold(14,90,ref heavy);
            Check(after.scale==1,"native resolution returns once the load is gone");
            var recovery=new RenderScale.Governor();
            for(int i=0;i<3*48;i++) recovery.Tick(1f/30,true);
            Check(recovery.Scale==.7f,"sustained overload reaches the smallest picture");
            for(int i=0;i<24*48;i++) recovery.Tick(1f/60,i%24==0);
            Check(recovery.Scale==1,"two isolated misses per window still allow recovery to full size");
            var spike=new RenderScale.Governor();
            int moves=0;
            for(int i=0;i<3600;i++) if(spike.Tick(1f/60,i%20==0)) moves++;
            Check(moves==0,"scattered late frames do not change the resolution");

            const float ms=1000f/60;
            var sync=new RenderScale.Governor{Floor=.7f};
            var timing=new FrameTiming{cpuMainThreadFrameTime=5,cpuRenderThreadFrameTime=2};
            for(int i=0;i<48;i++)
            {
                sync.Tick(1f/30,ms,new FrameTiming{cpuMainThreadFrameTime=12});
                sync.Tick(1f/30,ms,new FrameTiming{cpuRenderThreadFrameTime=12});
            }
            Check(sync.Scale==1,"busy CPU threads prevent a drop without GPU timing");
            for(int i=0;i<12;i++) sync.Tick(1f/30,ms,timing);
            sync.Tick(.383f,ms,timing);
            sync.Tick(1f/30,ms,timing);
            Check(sync.Scale==1,"a loading hitch clears the partial window");
            for(int i=0;i<46;i++) sync.Tick(1f/24,ms,timing);
            Check(sync.Scale==.7f,"missed display beats without GPU timing reach the floor within two seconds");
            for(int i=0;i<600;i++) sync.Tick(1f/60,ms,timing);
            Check(sync.Scale==.7f,"ten quiet seconds without GPU timing do not trigger a probe");
            for(int i=0;i<1800;i++) sync.Tick(1f/60,ms,timing);
            Check(sync.Scale==1,"sustained recovery without GPU timing returns to native resolution");
        }

        static void CheckWeatherVolumes()
        {
            var air=Shader.GetGlobalTexture("_WeatherVolume") as Texture3D;
            var clouds=Shader.GetGlobalTexture("_CloudTexture") as Texture3D;
            bool Ready(Texture3D t)=>t && t.width==48 && t.height==48 && t.depth==48 && t.mipmapCount>1 &&
                t.graphicsFormat==GraphicsFormat.R8G8B8A8_UNorm && t.wrapMode==TextureWrapMode.Repeat &&
                t.filterMode==FilterMode.Trilinear;
            Check(Ready(air) && Ready(clouds) && air!=clouds,
                $"weather and cloud textures independently bound on startup, air {air}, clouds {clouds}");
        }

        static void CheckJetArrays()
        {
            var outlets=Shader.GetGlobalVectorArray(EngineWash.JetMouth);
            var axes=Shader.GetGlobalVectorArray(EngineWash.JetDirection);
            Check(outlets is {Length:8} && axes is {Length:8} &&
                outlets[6].x< -2.5f && outlets[7].x>2.5f && outlets[6].z< -5 && outlets[7].z< -5 &&
                axes[6].y<-.99f && axes[7].y<-.99f,
                "both aft lift outlets reach the shader after startup or scene reload");
        }

        static IEnumerator CheckFrameRate(Expedition e)
        {
            var dial=e.GetComponent<Instruments>();
            Check(PlayerSettings.fullScreenMode==FullScreenMode.FullScreenWindow &&
                PlayerSettings.resizableWindow && PlayerSettings.defaultIsNativeResolution && !PlayerSettings.allowFullscreenSwitch,
                "native full screen with a resizable window and one owner of the shortcut");
            Check(dial && dial.ShowFps && !dial.Overlay,"FPS is visible on startup without the debug layer");
            Check(int.TryParse(PlayerSettings.macOS.buildNumber,out int build) && build>0 &&
                build<=99999 && Instruments.BuildNumber==build.ToString("D4"),
                $"visible build {Instruments.BuildNumber} matches macOS build {build}");
            int reports=0;
            void Heed(string message,string trace,LogType type) { if(message.StartsWith("LAYER ",StringComparison.Ordinal)) reports++; }
            Application.logMessageReceived+=Heed;
            for(int opening=1;opening<=2;opening++)
            {
                yield return Tap(Key.P);
                yield return new WaitForSecondsRealtime(.3f);
                Check(dial.ShowFps && dial.Overlay && reports==opening,$"P opens the debug layer and logs the place, report {reports}");
                yield return Tap(Key.P);
                Check(!dial.Overlay && !dial.ShowFps,"P closes the debug layer");
                if(opening==2) break;
                yield return Tap(Key.P);
                Check(dial.ShowFps && !dial.Overlay,"P brings back the sound names without the layer");
            }
            Application.logMessageReceived-=Heed;
            var prior=dial.SampleTime;
            var limit=Time.realtimeSinceStartupAsDouble+3;
            while(dial.SampleTime==prior && Time.realtimeSinceStartupAsDouble<limit) yield return null;
            int frame=Time.frameCount;
            double start=dial.SampleTime;
            float scale=Time.timeScale;
            Time.timeScale=.3f;
            limit=Time.realtimeSinceStartupAsDouble+3;
            while(dial.SampleTime==start && Time.realtimeSinceStartupAsDouble<limit) yield return null;
            Time.timeScale=scale;
            double rate=(Time.frameCount-frame)/(dial.SampleTime-start);
            Check(!dial.ShowFps && start>prior && rate>0 && Math.Abs(rate-dial.FramesPerSecond)<rate*.05,
                $"hidden counter tracks wall time at 0.3 speed, actual {rate:F1}, shown {dial.FramesPerSecond:F1} FPS");
            yield return Tap(Key.P);
            Check(dial.ShowFps && !dial.Overlay,"P restores frame rate display");
        }

        static IEnumerator RoundSeat(Expedition e)
        {
            float side=Mathf.Sign(e.transform.position.x);
            // On a busy machine one slow frame would carry the walker past the aisle.
            float slowest=Time.maximumDeltaTime;
            Time.maximumDeltaTime=Time.fixedDeltaTime;
            Press(Key.W);
            float limit=Time.time+1.2f;
            while(e.transform.position.z>1.42f && Time.time<limit) yield return null;
            Press(side>0?Key.D:Key.A);
            limit=Time.time+1.2f;
            float cloth=0;
            while(side*e.transform.position.x>.05f && Time.time<limit)
            {
                yield return null;
                foreach(var voice in e.sounds.GetComponentsInChildren<AudioSource>())
                    if(voice.isPlaying && voice.clip && voice.clip.name.StartsWith("Fabric",StringComparison.Ordinal)) cloth=Mathf.Max(cloth,voice.volume);
            }
            Press();
            yield return null;
            Time.maximumDeltaTime=slowest;
            Check(cloth<.06f,$"cloth stays under the steps on a clean deck, gain {cloth:F3}");
            Vector3 p=e.transform.position;
            Check(Mathf.Abs(p.x)<.19f && p.z<1.45f && e.Feet.Grounded && !e.Outside,
                $"walk around helm into central aisle at {p}");
        }

        // Fog, ribs and hands read one breath. Step it outside the game clock.
        static void CheckBreath(Expedition e)
        {
            const System.Reflection.BindingFlags hidden=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var type=typeof(Expedition).Assembly.GetType("Heliopause.Respiration");
            var step=type.GetMethod("Step",hidden);
            float Read(object lungs,string name)=>(float)type.GetProperty(name,hidden).GetValue(lungs);
            (int breaths,float fog) Breathe(object lungs,float seconds,float work,float chill)
            {
                const float dt=1/60f;
                int breaths=0;
                float fog=0,last=Read(lungs,"Volume");
                bool rising=false;
                for(float t=0;t<seconds;t+=dt)
                {
                    step.Invoke(lungs,new object[]{dt,work,chill,1f});
                    float volume=Read(lungs,"Volume");
                    if(rising && volume<last) breaths++;
                    rising=volume>last;
                    last=volume;
                    fog=Mathf.Max(fog,Read(lungs,"Bloom"));
                }
                return (breaths,fog);
            }
            var rest=Activator.CreateInstance(type);
            var calm=Breathe(rest,60,0,.42f);
            Check(calm.breaths==13 && calm.fog<.01f,
                $"resting breath leaves the glass clear, {calm.breaths} breaths a minute, peak {calm.fog:F2}");
            var dash=Activator.CreateInstance(type);
            Check(Breathe(dash,5,1,1).fog<.05f,"a five second dash leaves the glass clear");
            // Visor holds a loaded walk or a storm to this much work.
            float easy=(float)type.GetField("Easy",hidden|System.Reflection.BindingFlags.Static).GetRawConstantValue();
            Check(Breathe(Activator.CreateInstance(type),180,easy,1).fog<.01f,"no walk fogs the glass, whatever the load or the weather");
            var sprint=Activator.CreateInstance(type);
            var hard=Breathe(sprint,30,1,1);
            Check(hard.breaths>13 && hard.fog>.85f && Read(sprint,"Film")>.5f && Read(sprint,"Effort")>.85f,
                $"a cold sprint fogs it heavily, {hard.breaths} breaths in 30 s, peak {hard.fog:F2}");
            Breathe(sprint,25,0,0);
            Check(Read(sprint,"Bloom")<.01f && Read(sprint,"Effort") is >.3f and <.6f,
                "fresh fog clears while exertion is still fading");
            var startle=type.GetMethod("Startle",hidden);
            var breach=Activator.CreateInstance(type);
            startle.Invoke(breach,new object[]{float.NaN});
            Check(Read(breach,"Bloom")==0,"an unreadable pressure does not fog the glass");
            startle.Invoke(breach,new object[]{1f});
            Check(Read(breach,"Bloom")>.7f && Read(breach,"Film")>.5f,"losing cabin pressure fogs the glass at once");
            Breathe(breach,90,0,.6f);
            Check(Read(breach,"Bloom")<.02f && Read(breach,"Film")<.05f && Read(breach,"Shock")<.01f,
                "the fan clears the glass once the pressure settles");
            var feel=type.GetMethod("Feel",hidden);
            // Seconds in still air, then a change to what the wearer breathes.
            object Wear(float from,float to,float outside,bool holed,float seconds=3)
            {
                object lungs=Activator.CreateInstance(type);
                for(int i=0;i<60;i++) feel.Invoke(lungs,new object[]{1/60f,from,outside,false,false});
                for(float t=0;t<seconds;t+=1/60f)
                {
                    feel.Invoke(lungs,new object[]{1/60f,Mathf.MoveTowards(from,to,t*90),outside,true,holed});
                    step.Invoke(lungs,new object[]{1/60f,0f,.6f,1f});
                }
                return lungs;
            }
            Check(Read(Wear(101.3f,94,94,false),"Shock")==0 && Read(Wear(101.3f,94,94,false),"Bloom")<.01f,
                "a hatch opened to sea level air leaves the glass clear");
            Check(Read(Wear(101.3f,101.3f,0,false),"Shock")==0,"spent air in a sealed cabin is not a decompression");
            Check(Read(Wear(101.3f,68,68,false),"Shock") is >.1f and <.4f,"thin air outside fogs it in part");
            Check(Read(Wear(101.3f,0,0,false),"Shock")>.8f,"a hatch opened to vacuum fogs it completely");
            var hole=Wear(101.3f,0,0,true,60);
            Check(Read(hole,"Shock")==1,"breath stays close for as long as the cabin is open to vacuum");
            feel.Invoke(hole,new object[]{1/60f,0f,0f,true,false});
            Breathe(hole,60,0,.6f);
            Check(Read(hole,"Shock")<.05f,"patching the hole lets the breath settle");
            var loaded=Activator.CreateInstance(type);
            feel.Invoke(loaded,new object[]{1/60f,0f,0f,true,true});
            Check(Read(loaded,"Shock")==0,"a journey saved on suit air opens with clear glass");
            foreach(float dt in new[]{0f,float.NaN,1f,100f}) step.Invoke(sprint,new object[]{dt,float.PositiveInfinity,1f,1f});
            Check(Read(sprint,"Volume") is >=0 and <=1 && Read(sprint,"Bloom") is >=0 and <=1 && Read(sprint,"Film") is >=0 and <=1,
                "stalled frames keep the breath in range");
            var visor=typeof(Expedition).GetProperty("Visor",hidden).GetValue(e);
            Check(!e.OnSuit && (float)visor.GetType().GetProperty("Worn",hidden).GetValue(visor)==0,
                "breathable cabin air leaves the helmet glass clear");
        }

        // The mirrored dome keeps the exported mount and its ring, and nobody
        // pays for a reflection that is not on screen.
        static void CheckHelmet(Expedition e)
        {
            const System.Reflection.BindingFlags hidden=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var dome=e.suit.Find("SuitHelmet").GetComponent<MeshRenderer>();
            var ring=dome.transform.Find("NeckRing").GetComponent<MeshRenderer>();
            long triangles=0;
            foreach(var part in new[]{dome,ring})
            {
                var mesh=part.GetComponent<MeshFilter>().sharedMesh;
                for(int i=0;i<mesh.subMeshCount;i++) triangles+=mesh.GetIndexCount(i)/3;
            }
            // The open visor exposes the neck seal added in BubbleHelmet.Machine.
            const int neckSeal=48*14*2;
            Check(triangles is >8000 and <(25000+neckSeal),$"dome and neck ring stay in budget at {triangles} triangles");
            Check(dome.sharedMaterials.Length==1 && dome.sharedMaterial.shader.name=="Heliopause/Bubble" &&
                Array.Exists(ring.sharedMaterials,m=>m.name=="Orange") && Array.TrueForAll(ring.sharedMaterials,m=>m),
                "the dome is one sheet of glass and the crew colour is on the ring");
            Check(ring.enabled && dome.shadowCastingMode==ShadowCastingMode.ShadowsOnly && ring.shadowCastingMode==ShadowCastingMode.ShadowsOnly,
                "the wearer sees neither the dome nor its ring, and both still cast a shadow");
            var mirror=e.GetComponent("HelmetMirror");
            Check(!mirror || (int)mirror.GetType().GetProperty("Drawn",hidden).GetValue(mirror)==0,
                "no reflection is drawn until a helmet is on screen");

            // The dome shows the ground behind the viewer, so its plants must not
            // come and go with the direction the player looks in.
            var flora=e.weather.GetComponent<FloraField>();
            var refresh=typeof(FloraField).GetMethod("Refresh",hidden,null,new[]{typeof(bool),typeof(Camera)},null);
            var lens=new GameObject("Dome check").AddComponent<Camera>();
            lens.enabled=false;
            lens.fieldOfView=90;
            lens.aspect=1;
            lens.transform.position=e.eyes.transform.position;
            var facing=e.eyes.transform.rotation;
            int Shown(float turn)
            {
                e.eyes.transform.rotation=Quaternion.AngleAxis(turn,Vector3.up)*facing;
                refresh.Invoke(flora,new object[]{true,e.eyes});
                return (int)typeof(FloraField).GetMethod("Reflect",hidden).Invoke(flora,new object[]{lens});
            }
            int ahead=Shown(0), left=Shown(-48), behind=Shown(180);
            e.eyes.transform.rotation=facing;
            UnityEngine.Object.Destroy(lens.gameObject);
            Check(ahead>0 && ahead==left && ahead==behind,$"a dome shows the same plants wherever the player looks, {ahead}, {left} and {behind}");
        }

        static void CheckBow(Expedition e)
        {
            var body=e.transform;
            var start=body.position;
            foreach(int side in new[]{-1,1})
            {
                bool clear=true;
                foreach(var p in new Vector2[]{new(0,7.57f),new(side*1.51f,7.66f),new(side*1.51f,8.24f),
                    new(side*2.45f,8.32f),new(side*2.45f,9.7f),new(side*1.55f,10.85f),new(side*1.28f,11.33f),
                    new(0,11.33f),new(0,12.30f),new(0,11.33f),new(-side*1.28f,11.33f),new(-side*1.55f,10.85f),
                    new(-side*2.45f,9.7f),new(-side*2.45f,8.32f),new(-side*1.51f,8.24f),new(-side*1.51f,7.66f),
                    new(0,7.57f),new(start.x,start.z)})
                {
                    Vector2 Delta()=>p-new Vector2(body.position.x,body.position.z);
                    float pace=0;
                    for(int i=0;i<240 && (Delta().magnitude>.026f || pace>.05f);i++)
                    {
                        // Legs take a tenth of a second to stop. Let go before the mark.
                        if(Delta().magnitude>.014f+pace*.057f) Press(Key.W); else Press();
                        if(Delta().magnitude>.026f) body.rotation=e.Feet.Facing(Mathf.Atan2(Delta().x,Delta().y)*Mathf.Rad2Deg);
                        var was=body.position;
                        e.Feet.Walk(e.Hands,1f/60,true);
                        pace=Vector3.ProjectOnPlane(body.position-was,Vector3.up).magnitude*60;
                        clear &= e.Feet.Grounded && !e.Outside && !e.Feet.Crouched;
                    }
                    if(Delta().magnitude>.026f){clear=false;break;}
                }
                Check(clear,$"walk around the console via {side}, reach the bow and return from the opposite aisle at {body.position}");
            }
            Press();
            body.rotation=e.Feet.Facing(0);
        }

        static void CheckReactor(Expedition e)
        {
            Check(e.Power.Reactor is { Enabled:true, Overdrive:false } && !e.Bay.Isolated,
                "Kestrel starts on rated reactor power with the drive connected");
            Physics.SyncTransforms();
            bool Target(float x,float z,bool expected)
            {
                Vector3 eye=new(0,1.6f,z),pad=new(x,1.341f,-9.211f);
                return Physics.Raycast(eye,pad-eye,out var hit,3,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                    && e.Bay.CanUseReactor(hit,out bool boost) && boost==expected && !e.Bay.CanUse(hit);
            }
            Check(Target(.166f,-8.1f,false) && Target(-.166f,-8.1f,true) && !Target(.166f,-7,false),
                "both reactor pads are in reach from the bay and separate from the drive isolator");

            var core=new Reactor();
            var pack=new PowerSupply(core);
            core.ToggleBoost();
            pack.Tick(90,2,true,.045f,0);
            Check(core.Overdrive && core.Heat==0 && core.OutputKW<Reactor.RatedKW,
                "armed overdrive stays cold at idle beyond the full boost budget");
            pack.Tick(20,(Reactor.RatedKW+Reactor.BoostKW)*.5f,false,0,0);
            Check(Mathf.Abs(core.Heat-.25f)<.0001f,"half load uses half the thermal budget per second");
            pack.Tick(16,2,true,0,0);
            Check(core.Overdrive && core.Heat==0,"an armed idle reactor cools between burns");
            core.ToggleBoost();
            pack.Tick(60,2,false,0,0);
            Check(pack.Percent==100 && core.OutputKW==2 && pack.NetKW==0,
                "full pack limits reactor output to the live cabin load");
            core.TogglePower();
            pack.Tick(3600,(float)PowerSupply.CapacityKWh,false,0,0);
            Check(!pack.Live && pack.Draw==0 && !core.ToggleBoost(),"offline core cannot boost a dead bus");
            core.TogglePower();
            pack.Tick(180,0,false,0,0);
            Check(pack.Live && pack.NetKW==-Reactor.RatedKW && pack.Percent>0,"reactor restarts with an empty pack");
            pack.Tick(1,0,true,1,0);
            float drain=pack.NetKW;
            core.ToggleBoost();
            pack.Tick(1,0,true,1,0);
            Check(pack.NetKW>0 && pack.NetKW<drain && core.OutputKW==Reactor.BoostKW,
                "overdrive reduces full-thrust discharge without making flight free");
            float before=pack.Percent;
            double spent=((Reactor.BoostDuration-1)*pack.NetKW+drain)/3600d;
            pack.Tick(Reactor.BoostDuration,0,true,1,0);
            Check(core.Cooling && !core.Overdrive && !core.ToggleBoost() &&
                Math.Abs(pack.Percent-before+spent*100/PowerSupply.CapacityKWh)<.0001,
                "a long frame splits overdrive and rated generation at thermal cutoff");
            core.TogglePower();
            core.TogglePower();
            Check(!core.ToggleBoost(),"power cycling cannot clear the thermal interlock");
            pack.Tick(Reactor.CooldownDuration,0,false,0,0);
            Check(core.Heat==0 && core.ToggleBoost(),"cooldown restores overdrive availability");
        }

        static void CheckHatchRain(Expedition e)
        {
            var rain=e.weather.Contact;
            bool wasWet=rain.gameObject.activeSelf;
            rain.gameObject.SetActive(true);
            void Pose(float opening)
            {
                e.steps.Slide(opening);
                rain.SetFlow(Vector3.down,new(-18,-15,0),0);
                Physics.SyncTransforms();
            }
            bool Hits(float z,out RaycastHit hit) =>
                rain.Trace(new(2.92f,1.55f,z),new(2.49f,1.55f,z),out hit);
            try
            {
                Pose(0);
                Check(Hits(-4.10f,out var pane) && pane.collider is MeshCollider &&
                    Mathf.Abs(pane.point.x-2.6905f)<.001f,$"rain contacts closed lock at {pane.point.x:F5}");
                Pose(.5f);
                Check(!Hits(-3.69f,out _) && Hits(-4.79f,out var leaf) && leaf.collider==pane.collider &&
                    Mathf.Abs(leaf.point.x-pane.point.x)<.001f,
                    "half-open hatch admits rain forward of its moving pressure pane only");
                Pose(1);
                Check(!Hits(-4.10f,out _),"sliding the whole hatch aft uncovers the threshold");
            }
            finally
            {
                Pose(0);
                rain.gameObject.SetActive(wasWet);
            }
        }

        // Film finds the panel gaps, and rolled over the hull drips back onto
        // itself. The sealed rooms behind it must stay dry.
        static void CheckDrips(Expedition e)
        {
            var rain=e.weather.Contact;
            bool wasWet=rain.gameObject.activeSelf;
            rain.gameObject.SetActive(true);
            var catchment=GameObject.Find("Rain catchment").transform;
            var spray=catchment.Find("Spray and runoff").GetComponent<ParticleSystem>();
            var rooms=Array.FindAll(catchment.GetComponentsInChildren<BoxCollider>(),b=>b.name.EndsWith("liner"));
            var drops=new ParticleSystem.Particle[spray.main.maxParticles];
            try
            {
                foreach(var (label,down,fall) in new[]{("parked",Vector3.down,new Vector3(-25,-15,3)),
                    ("rolled",new Vector3(.3f,.95f,0),new Vector3(6,15,-3))})
                {
                    rain.SetFlow(down,fall,1,12);
                    Physics.SyncTransforms();
                    int drips=rain.DripCount,inside=0;
                    for(int step=0;step<240;step++)
                    {
                        rain.SimulateDrops(1f/60);
                        int n=spray.GetParticles(drops);
                        for(int i=0;i<n;i++)
                            if(Array.Exists(rooms,b=>b.bounds.Contains(drops[i].position))) inside++;
                    }
                    Check(rooms.Length>=5 && rain.DripCount-drips>20 && inside==0,
                        $"{rain.DripCount-drips} drips of a {label} hull stay out of its {rooms.Length} rooms, {inside} seen inside");
                }
            }
            finally
            {
                rain.gameObject.SetActive(wasWet);
            }
        }

        // A sloped landing attitude rotates the whole grid relative to the hull.
        // Check the first streamed frame, then recook an impact under the same feet.
        static void CheckTiltedContact(Expedition e)
        {
            int origin=OceanWorld.World;
            try
            {
                OceanWorld.World=1;
                e.StopTurn(Quaternion.Euler(-8,3,-21));
                var local=Quaternion.Inverse(e.Rotation);
                void Approach(int x,int z)
                {
                    Check(OceanWorld.TryLand(x,z,out var deck,out _),"dry Ochre approach");
                    e.Local.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,deck,Vector3.zero);
                    void Contact(string phase)
                    {
                        e.weather.Simulate(e,1f/60);
                        Physics.SyncTransforms();
                        // The last metre to the terminal must use the same
                        // triangles as the hull and the grounded boots.
                        float peak=0;
                        for(int i=0;i<=48;i++)
                        {
                            double east=x+.5*i;
                            if(!OceanWorld.TryFloor(east,z,out var h) || !OceanWorld.TryLand(east,z,out var d,out _))
                                throw new InvalidOperationException($"Missing {phase} contact at {east}, {z}");
                            var point=local*new Vector3(i*.5f,h-deck,0);
                            var up=local*Vector3.up;
                            var hit=Array.Find(Physics.RaycastAll(point+up*8,-up,16),r=>r.collider.name=="Ocean island");
                            if(hit.collider is not MeshCollider ground || ground.sharedMesh!=ground.GetComponent<MeshFilter>().sharedMesh ||
                                !ground.GetComponent<MeshRenderer>().enabled)
                                throw new InvalidOperationException($"Invisible {phase} contact at {east}, {z}");
                            peak=Mathf.Max(peak,Mathf.Max(Vector3.Distance(point,hit.point),Mathf.Abs(h-d-LandingGear.Feet[0].y)));
                        }
                        Check(peak<.002f,$"tilted Ochre {phase} terrain, collider and 24 m approach agree within {peak*1000:F2} mm");
                    }
                    Contact("arrival");
                    Check(ImpactField.Strike(x+12,z,new Vector3(4,-38,0),Vector3.up,.2f),"Ochre approach cut");
                    Contact("crater");
                }
                Approach(2268,-63860);
                Approach(757404,661280);
            }
            finally { ImpactField.Reset(); OceanWorld.World=origin; }
        }

        // Holds C over a boulder, and the nose down into one. The ship used to stop at
        // the first touch and hang there with the key held, and a part that only turned
        // went into the rock, because a collider that is off is never inside anything.
        static IEnumerator CheckBoulders(Expedition e)
        {
            const System.Reflection.BindingFlags hidden=System.Reflection.BindingFlags.Instance|
                System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public;
            var stations=(Vector3[])typeof(ProximityFlight).Assembly.GetType("Heliopause.LandingSupport").GetProperty("Stations",hidden).GetValue(null);
            void Put(string name,object value) => typeof(Expedition).GetProperty(name).GetSetMethod(true).Invoke(e,new[]{value});
            float before=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/60;
            e.damage.Service();
            Station(e,Expedition.Station.Helm);
            if(!e.EngineOn) e.HelmAction("Engine");
            yield return new WaitForSeconds(DriveResponse.StartSeconds+.2f);
            var stone=GameObject.CreatePrimitive(PrimitiveType.Cube);
            stone.name="Fractured basalt";
            Object.DestroyImmediate(stone.GetComponent<BoxCollider>());
            stone.AddComponent<MeshCollider>().sharedMesh=stone.GetComponent<MeshFilter>().sharedMesh;
            var rock=stone.transform;
            // The stone stands on the pad, below this point of the hull.
            void Over(Vector3 at,Vector3 size,float height)
            {
                Press();
                rock.SetParent(null,true);
                e.damage.Service();
                Put("ThrustCut",false);
                Put("Holding",false);
                Put("GearDown",true);
                e.StopTurn(Quaternion.identity);
                AtLandingSite(e,height);
                for(int i=0;i<10;i++) e.weather.Simulate(e,.0001f);
                Physics.SyncTransforms();
                var ground=Array.Find(Physics.RaycastAll(at+Vector3.up*9,Vector3.down,60),h=>h.collider.name=="Ocean island");
                rock.SetPositionAndRotation(ground.point+Vector3.up*(.5f*size.y-.3f),Quaternion.identity);
                rock.localScale=size;
                // It belongs to the ground and turns with it.
                rock.SetParent(ground.collider.transform,true);
                Physics.SyncTransforms();
            }
            // How far the underside is in the stone, in metres.
            float Inside()
            {
                float worst=0;
                foreach(var p in stations)
                {
                    var q=rock.InverseTransformPoint(p);
                    var size=rock.lossyScale;
                    worst=Mathf.Max(worst,Mathf.Min((.5f-Mathf.Abs(q.x))*size.x,Mathf.Min((.5f-Mathf.Abs(q.y))*size.y,(.5f-Mathf.Abs(q.z))*size.z)));
                }
                return worst;
            }
            try
            {
                foreach(var (part,at,size) in new[]{("belly",new Vector3(0,0,1),new Vector3(2.4f,2.4f,2.4f)),("wing",new Vector3(4.6f,0,-9.5f),new Vector3(2,3.2f,2)),
                    ("bow",new Vector3(0,0,10.5f),new Vector3(2,3,2)),("foot",LandingGear.Feet[1],new Vector3(3,1.6f,3))})
                {
                    Over(at,size,5);
                    Press(Key.C);
                    float seconds=0;
                    for(;seconds<25 && e.Local.Active;seconds+=1f/60) yield return null;
                    Press();
                    bool down=!e.Local.Active;
                    for(int i=0;i<300;i++) yield return null;
                    float depth=Inside(),tilt=Vector3.Angle(e.Rotation*Vector3.up,Vector3.up),swing=0;
                    var (place,pose)=(e.Local.Position,e.Rotation);
                    for(int i=0;i<60;i++)
                    {
                        yield return null;
                        swing=Mathf.Max(swing,(e.Local.Position-place).magnitude+Quaternion.Angle(pose,e.Rotation)*.1f);
                    }
                    Check(down && !e.Lost && depth<.12f && swing<.02f,
                        $"held C sets the ship down with a boulder under the {part} after {seconds:F1} s, tilted {tilt:F0} degrees, {depth:F2} m into the rock, and it lies still within {swing*1000:F0} mm");
                    Press(Key.Space);
                    for(int i=0;i<360;i++) yield return null;
                    Check(e.Local.Position.y>place.y+3,$"and it lifts off again, {e.Local.Position.y-place.y:F0} m in 6 s");
                }
                Over(new Vector3(0,0,12.6f),new Vector3(3,3.6f,3),3.2f);
                float start=Inside(),deepest=0;
                Press(Key.DownArrow);
                for(int i=0;i<180;i++)
                {
                    yield return null;
                    deepest=Mathf.Max(deepest,Inside());
                }
                Press();
                Check(start<.01f && deepest<.3f,$"a nose that is pushed down stops at the boulder below it, {deepest:F2} m inside at most, {e.Attitude.y:F0} degrees down");
            }
            finally
            {
                Press();
                Time.captureDeltaTime=before;
                Object.Destroy(stone);
                e.damage.Service();
                e.StopTurn(Quaternion.identity);
                AtLandingSite(e,4);
            }
        }

        // The mirror draws copies of the fixed parts, and one part can carry the
        // lamps of several circuits. Each has to go out in the glass as well.
        static void CheckVanity(Expedition e)
        {
            const System.Reflection.BindingFlags hidden=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var mirror=Object.FindAnyObjectByType<WetMirror>();
            if(!mirror && SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var match=typeof(WetMirror).GetMethod("Match",hidden);
            var cuts=(IList)typeof(WetMirror).GetField("room",hidden).GetValue(mirror);
            var block=new MaterialPropertyBlock();
            int Slots(out int lit,out int wrong)
            {
                int all=lit=wrong=0;
                foreach(var cut in cuts)
                {
                    match.Invoke(mirror,new[]{cut});
                    var source=(MeshRenderer)cut.GetType().GetField("source").GetValue(cut);
                    var copy=(MeshRenderer)cut.GetType().GetField("copy").GetValue(cut);
                    for(int i=0;i<copy.sharedMaterials.Length;i++,all++)
                    {
                        source.GetPropertyBlock(block,i);
                        var (glow,tint,bare)=(block.GetColor("_EmissionColor"),block.GetColor("_BaseColor"),block.isEmpty);
                        copy.GetPropertyBlock(block,i);
                        if(glow!=block.GetColor("_EmissionColor") || tint!=block.GetColor("_BaseColor") || bare!=block.isEmpty ||
                            source.sharedMaterials[i]!=copy.sharedMaterials[i]) wrong++;
                        if(glow.maxColorComponent>.01f) lit++;
                    }
                }
                return all;
            }
            int slots=Slots(out int before,out int bad);
            Check(cuts.Count>50 && slots>cuts.Count && before>3 && bad==0,$"the washroom mirror repeats all {slots} finishes of {cuts.Count} parts");
            e.systems.Toggle("Washroom");
            Slots(out int washroomOff,out bad);
            e.systems.Toggle("Washroom");
            Check(washroomOff<before && bad==0,$"switching Washroom lamps shows in the mirror, {before} to {washroomOff} lit");

            // The room switch cycles full, off, night, full. Toggling Cabin
            // directly leaves the same fittings glowing at night brightness.
            const string room="Room lamps";
            e.systems.Toggle(room);
            Slots(out int cabinOff,out bad);
            Check(cabinOff<before && bad==0,$"switching Cabin lamps shows in the mirror, {before} to {cabinOff} lit");
            e.systems.Toggle(room);
            Slots(out int night,out bad);
            e.systems.Toggle(room);
            Check(night==before && bad==0,$"the mirror shows the Cabin lamps at night, {night} lit");
            var pane=((MeshRenderer)cuts[0].GetType().GetField("source").GetValue(cuts[0]));
            block.Clear();
            block.SetFloat("_FaultCount",2);
            pane.SetPropertyBlock(block,0);
            Slots(out _,out int marked);
            pane.SetPropertyBlock(null,0);
            Slots(out _,out bad);
            Check(marked==0 && bad==0,"a repaired part loses its damage in the mirror");
            // The eyes drop the land and the sea when they face no window.
            const int country=1<<Sightlines.Landscape | 1<<Sightlines.Sea;
            int seen=e.eyes.cullingMask;
            try
            {
                e.eyes.cullingMask&=~country;
                typeof(WetMirror).GetMethod("Overlook",hidden).Invoke(mirror,null);
                int through=((Camera)typeof(WetMirror).GetField("country",hidden).GetValue(mirror)).cullingMask;
                Check((through&country)==country && (through&1<<8)==0,"the mirror shows the land and the sea through the hatch while the eyes face a wall");
            }
            finally { e.eyes.cullingMask=seen; }
        }

        static IEnumerator CheckKestrel(Expedition e)
        {
            CheckVanity(e);
            CheckReactor(e);
            var reactor=e.Power.Reactor;
            reactor.ToggleBoost();
            e.Power.Tick(Reactor.BoostDuration,Reactor.BoostKW,false,0,0);
            yield return new WaitForSeconds(.4f);
            var plumes=Array.FindAll(e.Interior.Root.GetComponentsInChildren<ParticleSystem>(),p=>p.name=="Reactor smoke");
            var vent=Resources.Load<AudioClip>("Flight/ThermalVent");
            Check(reactor.Cooling && plumes.Length==3 && Array.TrueForAll(plumes,p=>p.isEmitting && p.particleCount>0),
                "thermal trip vents in the bay and at both outlets, particles " +
                string.Join(", ",Array.ConvertAll(plumes,p=>$"{p.particleCount} (emitting {p.isEmitting})")));
            bool Audible()=>Array.Exists(e.sounds.GetComponentsInChildren<AudioSource>(),v=>v.clip==vent && v.loop && v.volume>0);
            Check(vent && !Audible(),"reactor vent is silent forward of the bay");
            var start=e.transform.position;
            var motor=e.GetComponent<CharacterController>();
            void MoveTo(Vector3 feet)
            {
                motor.enabled=false;
                e.transform.position=feet;
                motor.enabled=true;
                e.Feet.Reset();
            }
            MoveTo(new(0,.035f,-8.1f));
            yield return new WaitForSeconds(.35f);
            Check(Audible(),"the fizzle is audible at the reactor");
            Check(Array.Exists(plumes,p=>Vector3.Distance(p.transform.position,new(0,1.47f,-9.04f))<.01f),
                "reactor smoke stays on the ship");
            MoveTo(start);
            yield return new WaitForSeconds(.35f);
            Check(!Audible(),"leaving the bay fades the fizzle");
            e.Power.Tick(Reactor.CooldownDuration,1,false,0,0);
            yield return null;
            Check(!reactor.Cooling && Array.TrueForAll(plumes,p=>!p.isEmitting),"cooling clears the smoke emitters");
            CheckBow(e);
            // The same finish is worn in several rooms, so a name alone may find
            // a door sill. Measure every part of the place in question.
            (float dullest,float brightest) Polish(string path,string finish)
            {
                float dullest=float.PositiveInfinity, brightest=float.NegativeInfinity;
                foreach(var part in e.Model.Parts)
                {
                    if(part.Material!=finish || !part.Path.Contains(path)) continue;
                    float smooth=part.Renderer.sharedMaterial.GetFloat("_Smoothness");
                    dullest=Mathf.Min(dullest,smooth);
                    brightest=Mathf.Max(brightest,smooth);
                }
                if(dullest>brightest) throw new InvalidOperationException($"No part of {path} wears {finish}");
                return (dullest,brightest);
            }
            float fasteners=Polish("Engine cowls","Kestrel  /  Drive  /  Polished fasteners").dullest;
            float nacelles=Polish("Engine cowls","Kestrel  /  Drive  /  Satin titanium").dullest;
            Check(fasteners>.7f && nacelles>.6f,$"the nacelles outside keep their polish, fasteners {fasteners:F2} and titanium {nacelles:F2}");
            float castings=Polish("Machinery","Kestrel  /  Satin titanium").brightest;
            Check(castings<.43f,$"engine room castings are dull, {castings:F2}");
            // Hands keep the compressor rails smoother than the castings.
            var handrail=Polish("Machinery","Kestrel  /  Chromed brass");
            Check(handrail.dullest>castings && handrail.brightest<.55f,$"engine room rails are satin from use, {handrail.brightest:F2}");
            Check(e.Model && e.Model.Parts.Count>100 && !e.Outside && !e.DoorOpen &&
                e.seal.enabled && !e.Bay.Door.Open && e.damage.CanSeal,"Kestrel starts inside a sealed, intact cabin");
            var helmet=e.suit.Find("SuitHelmet").GetComponent<MeshRenderer>();
            Check(helmet.gameObject.activeInHierarchy && helmet.enabled && helmet.shadowCastingMode==ShadowCastingMode.ShadowsOnly,
                "walking in first person keeps the helmet in the shadow pass");
            CheckBreath(e);
            CheckHelmet(e);
            var identify=typeof(HandheldScanner).GetMethod("Identify",System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic);
            HandheldScanner Scan(Vector3 origin,Vector3 towards,bool surface)
            {
                var scanner=new HandheldScanner();
                identify.Invoke(scanner,new object[]{e,new Ray(origin,towards-origin),surface});
                return scanner;
            }
            Vector3 fern=new(2.11f,1.43f,5.88f);
            var from=new Vector3(.15f,1.52f,5.88f);
            Check(Scan(from,new Vector3(2.065f,.95f,5.83f),true).Name==null,
                "ceramic pot gives no specimen reading");
            var low=new Vector3(2.11f,.38f,5.19f);
            Check(Physics.Raycast(low,(fern-low).normalized,out var obstruction,1) &&
                obstruction.collider.name=="Planter" && Scan(low,fern,false).Name==null,
                "planter blocks identification from below the rim");
            foreach(bool surface in new[]{true,false})
            {
                var reading=Scan(from,fern,surface);
                Check(reading.Operating && reading.Name=="Atrium fern" && reading.Distance is >1.6f and <1.7f,
                    $"handheld identifies living fern at {reading.Distance:F2} m with surface loaded {surface}");
            }
            Check(e.steps.Kestrel && e.steps.CanOpen && e.steps.HatchBounds.Contains(e.seal.bounds.center),
                "Kestrel boarding hardware is live at the pressure door");
            var oldTread=new Vector3(4.16f,-.19f,KestrelWalk.Entrance);
            var below=new Vector3(4.16f,-2.25f,KestrelWalk.Entrance);
            Check(e.steps.ResumePorch(oldTread).y>0 && e.steps.ResumePorch(below)==below,
                "a save on the former top treads resumes on the porch without moving a pilot underneath");
            var shield=e.Interior.Root.Find("Reactor mounts");
            float cold=DriveVibration.Strength(0,0,1), fast=DriveVibration.Strength(1200,0,1);
            float hot=DriveVibration.Strength(1200,1,1);
            e.Interior.Vibrate(hot,.5f);
            Check(shield.childCount>0 && shield.localPosition.magnitude is >.0001f and <.0007f &&
                cold<fast && fast<hot && DriveVibration.Attenuation(6,true)==0 &&
                DriveVibration.Attenuation(1,false)==0 && DriveVibration.Strength(1200,1,0)==0,
                "reactor mounts respond to drive heat and speed only in the bay");
            e.Interior.Vibrate(0,.5f);
            Check(shield.localPosition==Vector3.zero,"idle reactor returns to its exact rest pose");
            CheckHatchRain(e);
            CheckDrips(e);
            e.weather.GetComponent<FloraField>().Refresh(true);
            var flights=Shader.GetGlobalVectorArray("_FloraFlights");
            Check(e.steps.Laddered && e.steps.Stowed && flights is {Length:4} &&
                Shader.GetGlobalFloat("_KestrelWeather")>.5f &&
                Vector3.Distance((Vector3)Shader.GetGlobalVector("_FloraHinge"),e.steps.Ladder.Hinge)<.001f,
                "vegetation clearance follows the Kestrel ladder at the closed hatch");
            Check(!e.Paused && !e.Lost && AudioListener.volume==0,"Kestrel automated flight is silent");
            var originalHull=e.Hull;
            var front=e.weather.DebugPanel;
            yield return Tap(Key.F4);
            Check(front.Open && !e.InOrbit && e.CanTestShip && !e.TestFlight,"F4 opens the solo ship picker");
            string[] choices={"Swift","Kestrel","Dray","Turnstone","Heron"};
            Check(WeatherDebug.ShipCount==choices.Length,"F4 lists only the playable ships");
            float bottom=WeatherDebug.Gait(1280,front.Count,0).yMax;
            for(int i=0;i<choices.Length;i++)
            {
                var ship=WeatherDebug.Choice(i);
                var row=WeatherDebug.Ship(1280,front.Count,i);
                Check(ship?.Name==choices[i] && ship.Model!=null && ShipType.Find(ship.Id)==ship &&
                    row.width>0 && row.height>0 && row.xMin>=0 && row.xMax<=1280 && row.yMin>=bottom && row.yMax<=800,
                    $"F4 offers {choices[i]} on its own row");
                bottom=row.yMax;
            }
            yield return Tap(Key.F4);
            Check(!front.Open && !e.Paused && !e.TestFlight && e.Hull==originalHull,
                "F4 closes the picker without changing ships");
            yield return Tap(Key.F4);
            Check(front.Open && !e.Paused && !front.Set(e,WeatherPreset.Tornado) &&
                !front.Set(e,(WeatherPreset)999) && front.Selected==WeatherPreset.Live,
                "Vesper weather controls reject unsupported storms without changing conditions");
            Check(front.Set(e,WeatherPreset.Downburst),"Vesper downburst selected");
            yield return null;
            var downburstSample=e.weather.Airflow.Conditions;
            Check(downburstSample.Downburst>.6f && downburstSample.Rain>.45f,
                $"downburst reaches the active flight weather with {downburstSample.Rain:P0} rain");
            yield return Tap(Key.Escape);
            Check(!front.Open && !e.Paused && front.Selected==WeatherPreset.Downburst,
                "Escape returns control without canceling the storm");
            Check(front.Set(e,WeatherPreset.Live) && front.Selected==WeatherPreset.Live,
                "weather override cleared");
            yield return null;
            foreach(var root in new[]{e.avionics.transform,e.damage.skin.transform})
                foreach(Transform child in root)
                    if(child.TryGetComponent<MeshRenderer>(out var renderer) &&
                        renderer.enabled && child.GetComponent<MeshFilter>() &&
                        AssetDatabase.GetAssetPath(child.GetComponent<MeshFilter>().sharedMesh).EndsWith(".fbx"))
                        Check(false,"legacy surface still drawn "+child.name);

            yield return Tap(Key.Tab);
            Check(e.Pack.Open && e.Paused,"storage pauses solo flight on foot");
            yield return Tap(Key.Tab);
            Station(e,Expedition.Station.Window);
            yield return null;
            Check(Vector3.Distance(e.transform.position,new Vector3(2.674f,-.077f,2.7775f))<.01f && !e.Outside && !GameObject.Find("Observer"),
                "guest uses the lounge and the port chair is gone");
            yield return Tap(Key.F);
            yield return new WaitForSeconds(.5f);
            Check(e.Seat==Expedition.Station.Walking && !e.Outside &&
                Vector3.Distance(e.transform.position,new Vector3(1.91f,.045f,4.60f))<.12f,
                $"guest stands at the open end of the lounge (seat {e.Seat}, outside {e.Outside}, feet {e.transform.position:F3})");
            Station(e,Expedition.Station.Helm);
            yield return null;
            var eye=e.eyes.transform.position;
            Check(Vector3.Distance(eye,KestrelHelm.Seat+KestrelHelm.Eye)<.01f,"starboard seat at the Kestrel console");
            yield return CheckLifePanel(e);
            var visor=e.pilot.Find("PilotHelmet").GetComponent<MeshRenderer>();
            Check(visor.gameObject.activeInHierarchy && visor.enabled && visor.shadowCastingMode==ShadowCastingMode.ShadowsOnly,
                "first-person pilot casts a complete shadow without a visible visor");
            Press(Key.O);
            yield return null;
            yield return null;
            Check(e.damage.Surveying && e.Exterior,"holding O reveals the external damage survey");
            Check(visor.shadowCastingMode==ShadowCastingMode.On,"exterior camera restores the pilot helmet");
            Press();
            yield return null;
            yield return null;
            Check(!e.damage.Surveying && !e.Exterior && Vector3.Distance(eye,e.eyes.transform.position)<.01f,
                "releasing O returns to the same eye without moving the pilot");
            yield return Tap(Key.M);
            Check(e.Map.Open && e.Map.SelectedWorld==OceanWorld.World && !e.Paused,"M opens a live system map");
            var localTag=e.Map.WorldLabel(OceanWorld.World);
            var offset=localTag.center-e.Map.WorldPixel(OceanWorld.World);
            bool anchored=localTag.width>0;
            for(int frame=0;frame<60 && anchored;frame++)
            {
                yield return null;
                var current=e.Map.WorldLabel(OceanWorld.World);
                anchored=current.width>0 && (current.center-e.Map.WorldPixel(OceanWorld.World)-offset).magnitude<localTag.height*.5f;
            }
            Check(anchored,"local world label stayed anchored through 60 live frames");
            var chartMouse=InputSystem.AddDevice<Mouse>();
            int previousTarget=e.Route.TargetWorld;
            IEnumerator ClickHome()
            {
                var planet=new MouseState{position=e.Map.WorldPixel(OceanWorld.World)};
                InputSystem.QueueStateEvent(chartMouse,planet.WithButton(MouseButton.Left));
                InputSystem.Update();
                yield return null;
                InputSystem.QueueStateEvent(chartMouse,planet.WithButton(MouseButton.Left,false));
                InputSystem.Update();
                yield return null;
            }
            yield return ClickHome();
            Check(e.Map.SelectedWorld==OceanWorld.World && e.Map.FocusedWorld<0 && e.Route.TargetWorld==previousTarget,
                "single click selects without changing course");
            yield return ClickHome();
            // StarPlot.Tick advances both transitions in unscaled time. Batch capture
            // can simulate a second while the camera is still moving and ignores scroll.
            IEnumerator SettleChart()
            {
                for(float elapsed=0;elapsed<1;elapsed+=Time.unscaledDeltaTime) yield return null;
            }
            yield return SettleChart();
            var pairZoom=e.Map.Zoom;
            Check(pairZoom>1 && e.Map.FocusedWorld<0 && e.Route.TargetWorld==previousTarget,
                "double click shows home and its moon without changing course");
            yield return ClickHome();
            yield return ClickHome();
            Check(e.Map.FocusedWorld==OceanWorld.World && e.Route.TargetWorld==previousTarget,
                "double click inspects home world without changing course");
            var zoom=e.Map.Zoom;
            InputSystem.QueueStateEvent(chartMouse,new MouseState
                {position=e.Map.WorldPixel(OceanWorld.World),scroll=new Vector2(0,120)});
            InputSystem.Update();
            yield return null;
            Check(e.Map.Zoom>zoom && e.Map.FocusedWorld==OceanWorld.World,"scroll zooms the inspected globe");
            yield return Tap(Key.Escape);
            Check(e.Map.Open && e.Map.FocusedWorld<0 && !e.Paused && Mathf.Approximately(e.Map.Zoom,pairZoom),
                "Escape returns to home and its moon");
            yield return Tap(Key.Escape);
            yield return SettleChart();
            Check(e.Map.Open && e.Map.FocusedWorld<0 && !e.Paused && Mathf.Approximately(e.Map.Zoom,1),
                "Escape backs out of planet inspection and restores the system lens");
            InputSystem.RemoveDevice(chartMouse);
            e.Map.SetCourse(e,1);
            Check(e.Route.DestinationSet && e.Route.TargetWorld==1 && !e.Route.Active,"waypoint selects Ochre without launching");
            yield return Tap(Key.Escape);
            Check(!e.Map.Open && !e.Paused && e.Seat==Expedition.Station.Helm,"Escape returns directly to the controls");
            yield return Tap(Key.M);
            Check(e.Map.Open,"system map open before window recovery");
            Press(Key.LeftShift,Key.Escape);
            yield return null;
            Press();
            yield return null;
            Check(e.Paused && !e.Map.Open && !e.Pack.Open && Time.timeScale==0 &&
                e.Route.DestinationSet && e.Route.TargetWorld==1,"Shift Escape opens pause over map without discarding course");
            yield return Tap(Key.Escape);
            Check(!e.Paused && Time.timeScale==1,"resume after window recovery");
            yield return CheckParkedGear(e);
            yield return Tap(Key.I);
            float level=e.Altitude;
            Press(Key.Space);
            yield return new WaitForSeconds(.45f);
            Check(e.Starting && e.Hovering && e.Local.Lifting && e.DriveReady && e.Output>0,
                "Space opens the lift valves during the first crank");
            yield return new WaitForSeconds(4);
            Press();
            Check(e.Hovering && e.Altitude>level+1 && e.EngineSpool>.9f && !e.DoorOpen,
                $"powered lift clears the ground by {e.Altitude-level:F2} m");
            yield return Tap(Key.L);
            yield return new WaitForSeconds(1.9f);
            Check(!e.GearDown && e.steps.Deployment<.01f && e.damage.LegsIntact==4,"retracted ladder and four intact unloaded gear");
            yield return Tap(Key.L);
            yield return new WaitForSeconds(1.9f);
            Check(e.GearDown && e.damage.Integrity==100 && !e.Lost,"airborne gear cycles without damage");
            yield return CheckGo(e);
            CheckBallisticWaterEntry(e);
            CheckEmptyAir(e);

            // Replay the same powered skid at a fixed step, regardless of editor frame rate.
            var site=LandingSite.Find(14u);
            var flight=(Action<Hands,float>)typeof(Expedition).GetMethod("Flight",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
                .CreateDelegate(typeof(Action<Hands,float>),e);
            const float dt=1f/60;
            e.StopTurn(site.Pose);
            e.SetLimiter(1);
            e.Local.ManualEntry(site.Latitude,site.Longitude,site.Deck+.85f,site.Pose*new Vector3(0,-17,21));
            e.HelmAction("Cruise");
            Check(e.Cruising,"cruise drives the ship into the ground");
            for(int i=0;i<36;i++) e.weather.Simulate(e,dt);
            float skid=0;
            int impactFrame=-1;
            for(int i=0;i<150 && e.Hovering;i++)
            {
                var last=e.Local.Position;
                flight(null,dt);
                e.weather.Simulate(e,dt);
                if(impactFrame<0 && e.Local.ImpactCount>0) impactFrame=i;
                else if(impactFrame>=0) skid+=Vector3.ProjectOnPlane(e.Local.Position-last,Vector3.up).magnitude;
                if(impactFrame>=0 && i-impactFrame>=120) break;
            }
            Check(impactFrame>=0 && e.EngineOn && !e.Cruising && (e.ThrustCut || !e.Hovering) && !e.Lost && !e.damage.Debris &&
                e.damage.LegsIntact<4 && skid is >.25f and <18 && e.PilotSpeed<8,
                $"powered oblique strike cuts thrust and skids {skid:F2} m over two seconds, speed {e.PilotSpeed:F1} m/s");
            // A quiet frame on the drive shoulder is not the final rest
            // pose when both aft legs have gone. Keep the helm occupied.
            e.damage.Service();
            var clearing=LandingSite.Find(1227997213u);
            if(e.EngineOn) e.HelmAction("Engine");
            e.StopTurn(clearing.Pose*Quaternion.Euler(-8,0,-21));
            e.Local.ManualEntry(clearing.Latitude,clearing.Longitude,clearing.Deck+2.4f,Vector3.down*.4f);
            for(int i=2;i<4;i++) e.damage.Contact(LandingGear.Feet[i],Vector3.up,8,i+2);
            for(int i=0;i<24;i++) e.weather.Simulate(e,dt);
            bool seated=true;
            int parked=0;
            Vector3 settledUp=default;
            float drift=0;
            for(int i=0;i<600 && parked<240;i++)
            {
                flight(null,dt);
                e.weather.Simulate(e,dt);
                seated&=e.Seat==Expedition.Station.Helm && !e.Exterior &&
                    Vector3.Distance(e.transform.position,KestrelHelm.Seat)<.01f;
                parked=e.Hovering?0:parked+1;
                // Bed stops at a stable pose even when the fitted plane keeps changing.
                // Measure rocking over the last second against the hull at three seconds.
                if(parked==180)
                {
                    settledUp=e.Rotation*Vector3.up;
                    drift=0;
                }
                if(parked>180) drift=Mathf.Max(drift,Vector3.Angle(e.Rotation*Vector3.up,settledUp));
            }
            Check(parked==240 && e.Local.Bedded && !e.Local.HullRest && e.damage.LegsIntact==2 && drift<.25f &&
                e.Local.Position.y<clearing.Deck+.5f && seated,
                $"two-strut landing, helm {e.Seat}, parked {parked}, bedded {e.Local.Bedded}, peak final tilt drift {drift:F2} degrees, deck offset {e.Local.Position.y-clearing.Deck:F2} m");
            CheckShearedGear(e);
        }

        static void CheckShearedGear(Expedition e)
        {
            var damage=e.damage;
            var drift=(Action<float>)typeof(HullDamage).GetMethod("DriftGear",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
                .CreateDelegate(typeof(Action<float>),damage);
            damage.Service();
            double r=OceanWorld.Radius;
            e.StopTurn(Quaternion.identity);
            e.Local.ManualEntry(.3,Math.PI-5/r,1800,Vector3.forward*500);
            damage.AirLoad(1,new Vector3(40,0,500),.7f);
            var gear=damage.skin.GetComponent<LandingGear>();
            var piece=GameObject.Find("Sheared "+gear.Parts(1)[0].name);
            Check(piece && !damage.LegIntact(1) && !piece.GetComponentInChildren<Collider>() &&
                !piece.GetComponentInChildren<Rigidbody>(),"released strut has no ship-frame body or walking collider");
            var origin=piece.transform.position;
            drift(1f/60);
            drift(.1f);
            var leg=piece.transform;
            var position=leg.position;
            var orientation=leg.rotation;
            float travel=position.z-origin.z;
            Check(travel is >25 and <50,$"released strut inherits flight speed and slows in air, {travel:F2} m in 100 ms");
            e.Local.ManualEntry(.3+33/r,-Math.PI+8/r,1802,Vector3.zero);
            e.StopTurn(Quaternion.Euler(12,103,26));
            drift(0);
            var error=Vector3.Distance(e.Rotation*leg.position+new Vector3(33,2,13),position);
            Check(error<.001f && Quaternion.Angle(e.Rotation*leg.rotation,orientation)<.1f,
                $"released strut keeps planet pose across turning and meridian crossing, {error*1000:F2} mm error");
            int world=OceanWorld.World;
            try
            {
                OceanWorld.World=BinarySystem.Next(world);
                drift(0);
                Check(!piece.activeSelf,"released strut does not follow the ship to another world");
            }
            finally { OceanWorld.World=world; }
        }


        // The picture that ends the streaks must agree with the skin that the
        // splashes are traced to, or rain falls through the wing.
        static void CheckRainShelter(RainContact rain,Vector3 fall)
        {
            var picture=(RenderTexture)Shader.GetGlobalTexture("_RainShelter");
            var frame=Shader.GetGlobalMatrix("_RainToShelter");
            var read=UnityEngine.Rendering.AsyncGPUReadback.Request(picture);
            read.WaitForCompletion();
            var depths=read.GetData<float>();
            int dry=0,wet=0,wrong=0;
            for(float y=-1.5f;y<5;y+=.65f)
            for(float x=-9;x<=9;x+=.37f)
            for(float z=-12;z<=12;z+=.41f)
            {
                var p=new Vector3(x,y,z);
                var q=frame.MultiplyPoint3x4(p);
                bool sheltered=q.x is >0 and <1 && q.y is >0 and <1 &&
                    q.z>depths[(int)(q.y*picture.height)*picture.width+(int)(q.x*picture.width)]+.0005f;
                if(sheltered) dry++; else wet++;
                if(sheltered!=rain.Trace(p-fall*30,p,out _)) wrong++;
            }
            Check(dry>400 && wet>400 && wrong<.04f*(dry+wet),
                $"streaks end where the skin catches them, {wrong} of {dry+wet} places differ and {dry} are dry");
            rain.SimulateDrops(1f/60);
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<30;i++) rain.SimulateDrops(1f/60);
            long spent=GC.GetAllocatedBytesForCurrentThread()-before;
            Check(spent==0,$"falling rain leaves no garbage ({spent} bytes)");
        }

        // A drip took its first step, and every step of a long frame, without
        // looking. It fell through the skin or a seam of the canopy into the cabin.
        static void CheckDryCabin(RainContact rain,ParticleSystem runoff)
        {
            Vector3[] eyes={new(0,1.5f,2.6f),new(-.16f,1.59f,-.96f),new(.5f,1.59f,-3.3f)};
            var drops=new ParticleSystem.Particle[runoff.main.maxParticles];
            var hits=new RaycastHit[32];
            bool backs=Physics.queriesHitBackfaces;
            int drips=rain.DripCount, inside=0;
            var first=Vector3.zero;
            for(int step=0;step<900;step++)
            {
                float t=step/60f;
                var wind=Quaternion.Euler(0,24*t,0)*Vector3.forward*(15+11*Mathf.Sin(1.9f*t)+4*Mathf.Sin(7.3f*t));
                var pose=Quaternion.Euler(12*Mathf.Sin(.9f*t),0,30*Mathf.Sin(1.25f*t));
                rain.SetFlow(pose*Vector3.down,pose*(wind+15*Vector3.down),1,12);
                rain.SimulateDrops(step%7==0 ? .08f : 1f/60);
                Physics.queriesHitBackfaces=true;
                for(int i=runoff.GetParticles(drops)-1;i>=0;i--)
                {
                    var p=drops[i].position;
                    bool Clear(Vector3 eye)
                    {
                        // The skin and the panes block the view, the invisible liners do not.
                        int n=Physics.RaycastNonAlloc(eye,p-eye,hits,(p-eye).magnitude,1<<2,QueryTriggerInteraction.Ignore);
                        return !Array.Exists(hits[..n],h=>!h.collider.name.EndsWith("liner"));
                    }
                    if(Mathf.Abs(p.x)>1.9f || p.y<0 || p.y>2.6f || p.z>6 || p.z<-4.5f || !Array.Exists(eyes,Clear)) continue;
                    if(inside++==0) first=p;
                }
                Physics.queriesHitBackfaces=backs;
            }
            // Now and then a ray slips between two parts of the skin and meets a drop on it.
            Check(rain.DripCount-drips>100 && inside<5,
                $"{rain.DripCount-drips} drips stay out of the cabin, {inside} drawings of a drop show inside, the first at {first:F2}");
        }

        // The walls round this cabin are boxes that cover the windows as well.
        static void CheckPanes(Expedition e)
        {
            bool Out(float x,float y,float z,Vector3 way) => e.Lookout.Look(new Ray(new(x,y,z),way.normalized),12).Clear;
            Check(Out(0,1.36f,2.38f,new(0,.04f,1)) && Out(0,1.62f,2.2f,new(-.3f,.03f,1)) && Out(.75f,1.62f,-.96f,new(1,.02f,0)),
                "instruments look out through the canopy and the side window");
            Check(!Out(0,1.36f,2.38f,Vector3.down) && !Out(0,1.36f,2.38f,Vector3.up) && !Out(-.16f,1.59f,-.96f,Vector3.left) && !Out(.4f,1.59f,.9f,Vector3.back),
                "roof, deck and walls stay in the way");
        }

        static IEnumerator Test(Expedition e)
        {
            // A graphics-disabled editor has no OS keyboard. Expedition needs
            // an input device from the first tick to stream the landing site.
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)
                Time.captureDeltaTime=1f/60;
            // Unity switches off a keyboard that joins a game in the background,
            // unless focus is ignored before it joins.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            keyboard = InputSystem.AddDevice<Keyboard>();
            yield return new WaitForSeconds(.25f);
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            // A sleeping player stays on the Unity logo until its window is clicked.
            Check(Application.runInBackground,"the game keeps loading behind another window");
            InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            CheckShotNumbers();
            CheckShotHistory();
            CheckShotReport();
            CheckChangeList();
            var faults=Hands.Faults();
            Check(faults.Count==0,"every action has a key and a button on the controller"+string.Join(". ",faults));
            CheckGeneratedStart(e);
            CheckGroundChanges();
            CheckOres(e);
            // That took seconds in a single frame. Let the clocks of the particles
            // pass over it before any rain is falling.
            for(int i=0;i<3;i++) yield return null;
            if(Kestrel.Active)
            {
                yield return CheckTitle(e);
                yield return CheckKestrel(e);
                CheckTiltedContact(e);
                yield return CheckBoulders(e);
                Station(e,Expedition.Station.Helm);
                CheckOrbitalRocks(e);
                CheckMoonFlight(e);
                InputSystem.RemoveDevice(keyboard);
                SessionState.SetBool(Running,false);
                Debug.Log("PASS completed");
                EditorApplication.Exit(0);
                yield break;
            }
            CheckCrew();
            Check(!Application.isBatchMode || AudioListener.volume==0,
                "automated flight tests have silent output");
            yield return CheckTitle(e);
            CheckWeatherVolumes();
            CheckJetArrays();
            CheckSizes();
            CheckWorlds();
            CheckDunes();
            CheckTrajectories();
            CheckMoon();

            IEnumerator Cruise(string destination,Func<bool> arrived,float timeout,float scale=14)
            {
                float start=Time.time;
                float realStart=Time.realtimeSinceStartup;
                float oldLimit=Time.maximumDeltaTime;
                Time.maximumDeltaTime=.25f;
                Time.timeScale=scale;
                while(!arrived() && !e.Lost && Time.time-start<timeout && Time.realtimeSinceStartup-realStart<timeout)
                    yield return null;
                Time.timeScale=1;
                Time.maximumDeltaTime=oldLimit;
                Check(arrived() && !e.Lost,$"{destination} in {Time.time-start:F1}s, altitude {e.Altitude:F1}m, speed {e.PilotSpeed:F1}m/s, vertical {e.VerticalSpeed:F1}m/s, limit {e.LimitText}, integrity {e.damage.Integrity:F0}, {e.Message}");
                yield return null;
            }

            var prefs=FlightSettings.Parse("{\"look\":5,\"inverted\":true,\"volume\":-12,\"music\":3}");
            Check(prefs.look==.65f && prefs.inverted && prefs.volume==0 && prefs.music==1 &&
                FlightSettings.Parse("{\"music\":-1}").music==0,"settings restore clamps look, master and music levels independently");
            e.Settings=new FlightSettings();
            yield return CheckFrameRate(e);
            yield return CheckLighting(e);
            yield return CheckWeatherMix(e);
            CheckShipDetail(e);
            Check(e.Settings.look>.23f && e.Settings.steer,"trackpad sensitivity and mouse steering defaults");
            Check(FlightSettings.Parse("{\"ctrlDescends\":true,\"look\":0.3}").look==.3f,
                "settings saved with the old throttle layout still load");
            var cabin=e.systems;
            var lamps=cabin.GetComponentsInChildren<Light>(true);
            foreach(string circuit in new[]{"Landing","Porch"})
            {
                bool landing=circuit=="Landing";
                var bank=Array.FindAll(lamps,l=>landing?l.name is "Landing light" or "Ground flood":l.name is "Porch" or "Step lights");
                bool restore=cabin.IsOn(circuit);
                if(restore) cabin.Toggle(circuit);
                float off=cabin.LoadKW;
                Check(Array.TrueForAll(bank,l=>!l.enabled),$"{circuit} circuit switches off all fixtures");
                cabin.Toggle(circuit);
                Check(Array.TrueForAll(bank,l=>l.isActiveAndEnabled && (!landing || l.intensity>6)) &&
                    (landing?Array.FindAll(bank,l=>l.name=="Landing light").Length==2 &&
                        Array.FindAll(bank,l=>l.name=="Ground flood").Length==2:bank.Length>=2) &&
                    Mathf.Abs(cabin.LoadKW-off-(landing?.56f:.04f))<.0001f,
                    $"{circuit} circuit powers {bank.Length} exterior lights drawing {cabin.LoadKW-off:F2} kW");
                if(!restore) cabin.Toggle(circuit);
            }
            var audio=e.sounds;
            var voices=audio.GetComponentsInChildren<AudioSource>();
            // Any numbered take of a cue will do. A different cue will not.
            static string Cue(AudioClip clip) => clip ? clip.name.TrimEnd("0123456789".ToCharArray()) : null;
            bool Routed(AudioClip clip,bool loop=false) =>
                clip && Array.Exists(voices,v=>Cue(v.clip)==Cue(clip) && v.loop==loop && v.volume>0);
            float baseline=cabin.LoadKW;
            cabin.Toggle("Reading");
            Check(!e.weather.readingLight.enabled && Mathf.Abs(baseline-cabin.LoadKW-.002f)<.00001f,"reading lamp cuts its 2 W draw");
            cabin.Toggle("Reading");
            var eye=new Vector3(-.16f,1.59f,-.96f);
            var direction=(new Vector3(-1.205f,1.16f,-1.17f)-eye).normalized;
            Check(cabin.Target(eye,direction)=="Tap" && cabin.Target(eye-direction*3,direction)==null,"tap requires local reach");
            cabin.Toggle("Tap");
            cabin.Toggle("Aft hob");
            Check(cabin.stream.activeInHierarchy && cabin.hotplates[0].enabled && cabin.LoadKW>baseline+1,"galley water and hob under load");
            cabin.Toggle("Aft hob");
            cabin.Toggle("Tap");
            // Change the starting location only. Drive sight lines and actions
            // through the same mouse and E events used during a normal walk.
            var gaze=InputSystem.AddDevice<Mouse>();
            yield return CheckCameraResponse(e,gaze);
            yield return CheckSlots(e,gaze);
            yield return CheckInventory(e,gaze);
            var motor=e.GetComponent<CharacterController>();
            IEnumerator LookFrom(Vector3 feet,Vector3 point)
            {
                motor.enabled=false;
                e.transform.position=feet;
                motor.enabled=true;
                e.Feet.Reset();
                var offset=point-feet;
                float yaw=Mathf.Atan2(offset.x,offset.z)*Mathf.Rad2Deg;
                var horizontal=new Vector2(offset.x,offset.z).magnitude-e.eyes.transform.localPosition.z;
                float pitch=Mathf.Atan2(e.eyes.transform.localPosition.y-offset.y,horizontal)*Mathf.Rad2Deg;
                var turn=new Vector2(Mathf.DeltaAngle(e.transform.eulerAngles.y,yaw),
                    -Mathf.DeltaAngle(e.eyes.transform.localEulerAngles.x,pitch));
                InputSystem.QueueStateEvent(gaze,new MouseState{delta=turn/e.Settings.look});
                InputSystem.Update();
                yield return null;
                InputSystem.QueueStateEvent(gaze,new MouseState());
                InputSystem.Update();
                yield return null;
            }

            var aisle=new Vector3(.13f,.035f,-3.49f);
            CheckBootClips();
            var tip=e.steps.RampTip;
            var toe=Array.Find(Physics.RaycastAll(tip+Vector3.up,Vector3.down,2),h=>h.collider.name=="Ocean island");
            Check(e.steps.Ready && e.steps.Deployment==1 && toe.collider && Mathf.Abs(toe.distance-1)<.05f,
                $"boarding steps are deployed on the local terrain, tip gap {toe.distance-1:F3} m");
            // Rotate the walker so each input follows the same unobstructed
            // strip of deck. Measure each sole in the moving body's frame.
            foreach(var (keys,bearing) in new[]{(new[]{Key.A},90),(new[]{Key.D},-90),(new[]{Key.S},180),
                (new[]{Key.W,Key.A},45),(new[]{Key.S,Key.D},-135)})
            {
                var facing=Quaternion.Euler(0,bearing,0);
                yield return LookFrom(aisle,aisle+Vector3.up*1.6f+facing*Vector3.forward*3);
                yield return new WaitForSeconds(.2f);
                int startCount=e.Feet.Contacts;
                float until=Time.time+1.2f,lo=float.MaxValue,hi=float.MinValue,gap=float.MaxValue;
                Press(keys);
                while(Time.time<until)
                {
                    yield return null;
                    if(!e.Feet.TryLeg(true,out _,out var l) || !e.Feet.TryLeg(false,out _,out var r))
                        throw new InvalidOperationException("Missing walking leg pose");
                    l=e.transform.InverseTransformPoint(l);
                    r=e.transform.InverseTransformPoint(r);
                    gap=Mathf.Min(gap,r.x-l.x);
                    float travel=(facing*l).z;
                    lo=Mathf.Min(lo,travel);
                    hi=Mathf.Max(hi,travel);
                }
                Press();
                int steps=e.Feet.Contacts;
                // The boot in the air may still come down while the legs brake.
                yield return new WaitForSeconds(.15f);
                int rest=e.Feet.Contacts;
                yield return new WaitForSeconds(.25f);
                Check(steps-startCount>=2 && rest<=steps+1 && e.Feet.Contacts==rest && e.Feet.Grounded &&
                    gap>.15f && hi-lo>(Math.Abs(bearing)==90?.13f:.29f),
                    $"{string.Join("+",keys)} walking makes {steps-startCount} contacts, stride {hi-lo:F2} m, minimum boot spacing {gap:F2} m");
            }
            yield return LookFrom(aisle,new(.13f,1.62f,-2));
            yield return new WaitForSeconds(.25f);
            var clothes=e.suit.GetComponentsInChildren<Renderer>();
            var leftBoot=Array.Find(clothes,r=>r.name=="LeftBoot");
            var rightBoot=Array.Find(clothes,r=>r.name=="RightBoot");
            Check(leftBoot && rightBoot,"both articulated boots rendered");
            float sole=leftBoot.bounds.min.y;
            float deck=GameObject.Find("Aisle tread").GetComponent<BoxCollider>().bounds.max.y;
            Check(Mathf.Abs(sole-deck)<.003f && Mathf.Abs(rightBoot.bounds.min.y-deck)<.003f,
                $"resting soles at {sole-deck:F3} m and {rightBoot.bounds.min.y-deck:F3} m relative to aisle tread");
            int contacts=e.Feet.Contacts;
            float leftLift=0,rightLift=0;
            float walkEnd=Time.time+1.25f;
            int heard=contacts;
            AudioClip lastStep=null;
            Press(Key.W);
            while(Time.time<walkEnd)
            {
                yield return null;
                if(e.Feet.Contacts>heard)
                {
                    heard=e.Feet.Contacts;
                    lastStep=Footstep(e,"Cabin",lastStep);
                }
                leftLift=Mathf.Max(leftLift,leftBoot.bounds.min.y-sole);
                rightLift=Mathf.Max(rightLift,rightBoot.bounds.min.y-sole);
            }
            Press();
            Check(leftLift>.05f && rightLift>.05f,$"walking lifts boots {leftLift:F2} m and {rightLift:F2} m");
            Check(e.Feet.Grounded && e.Feet.Contacts-contacts>=2,
                $"walking makes {e.Feet.Contacts-contacts} foot contacts in 1.25 seconds");
            // Keep the launch keys down through the knee bend.
            IEnumerator TakeOff(params Key[] keys)
            {
                int before=e.Feet.Jumps;
                Press(keys);
                for(float until=Time.time+.25f;e.Feet.Jumps==before && Time.time<until;) yield return null;
                Check(e.Feet.Jumps==before+1 && !e.Feet.Grounded && e.Feet.VerticalSpeed>0,"Space pushes off the cabin deck");
            }
            int jumps=e.Feet.Jumps;
            yield return TakeOff(Key.Space);
            contacts=e.Feet.Contacts;
            Press();
            yield return null;
            yield return Tap(Key.Space);
            Check(e.Feet.Jumps==jumps+1 && e.Feet.Contacts==contacts,"airborne input cannot jump twice or produce extra footsteps");
            yield return new WaitForSeconds(.65f);
            Check(e.Feet.Grounded,"jump returns to the cabin deck");
            // Face across the cabin so both inputs test the same clear aisle.
            yield return LookFrom(aisle,aisle+new Vector3(-3,1.62f,0));
            yield return new WaitForSeconds(.16f);
            Press(Key.D);
            yield return null;
            yield return TakeOff(Key.D,Key.Space);
            float launchZ=e.transform.position.z;
            Press(Key.A);
            yield return null;
            float steerZ=e.transform.position.z;
            Press();
            yield return null;
            Check(!e.Feet.Grounded && steerZ>launchZ && e.transform.position.z>steerZ,
                "opposite strafe and key release preserve takeoff direction in the air");
            yield return new WaitForSeconds(.65f);
            float landedZ=e.transform.position.z;
            Press(Key.A);
            yield return null;
            Press();
            Check(e.Feet.Grounded && e.transform.position.z<landedZ,
                "opposite strafe takes effect immediately after landing");
            float standingHeight=motor.height;
            foreach(var control in new[]{Key.LeftCtrl,Key.RightCtrl})
            {
                Press(control);
                yield return new WaitForSeconds(.4f);
                float crouch=e.eyes.transform.position.y-e.transform.position.y;
                Check(e.Feet.Crouched && e.Feet.Grounded && crouch>1 && crouch<1.25f &&
                    motor.height<standingHeight-.25f,$"{control} lowers both eye and collision capsule to crouch, eye {crouch:F2} m");
                Press();
                // The last part of standing up eases back to full height.
                for(float until=Time.time+1;motor.height<standingHeight-.01f && Time.time<until;) yield return null;
                Check(!e.Feet.Crouched && e.Feet.Grounded && Mathf.Abs(motor.height-standingHeight)<.01f,
                    $"releasing {control} stands up in the aisle");
            }
            float pace=0;
            foreach(Key shift in new[]{Key.None,Key.LeftShift,Key.RightShift})
            {
                yield return LookFrom(aisle,new(.13f,1.62f,-2));
                var start=e.transform.position;
                if(shift==Key.None) Press(Key.W);
                else Press(Key.W,shift);
                float elapsed=0;
                // Legs need a third of a second to reach a sprint. Time what follows.
                for(float ready=0;ready<.36f;ready+=Time.deltaTime) yield return null;
                start=e.transform.position;
                do
                {
                    yield return null;
                    elapsed+=Time.deltaTime;
                } while(elapsed<.24f);
                Press();
                float speed=(e.transform.position.z-start.z)/elapsed;
                if(shift==Key.None) pace=speed;
                Check(!e.Outside && !e.Boosting && (shift==Key.None ? speed>1.5f : speed>pace*1.5f),
                    $"aisle speed {speed:F2} m/s, modifier {shift}, no boost on foot");
                yield return null;
            }
            yield return LookFrom(aisle,new(.13f,1.62f,-2));
            yield return Tap(Key.E);
            Check(!e.DoorOpen && e.seal.enabled && e.Prompt=="","facing away beside hatch leaves it sealed and hides prompt");
            yield return Tap(Key.V);
            Check(e.Exterior && !e.pilot.gameObject.activeSelf,"cabin observation has no duplicate pilot");
            var response=e.eyes.GetComponent<CameraResponse>();
            Check(response.BlurIntensity==0 && response.ExposureEV is >=-.451f and <=.611f,
                "switching to the exterior camera clears motion blur without overexposure");
            yield return Tap(Key.V);
            Check(!e.Exterior && response.BlurIntensity==0 && response.ExposureEV is >=-.451f and <=.611f,
                "returning to first person starts with a sharp image");
            // The line to the edge of the hatch passes through the outside
            // starboard wall. The old proximity check let this open the hatch.
            yield return LookFrom(new(2.4f,-1.06f,-2.31f),new(1.71f,1.23f,-2.92f));
            yield return Tap(Key.E);
            Check(!e.DoorOpen && e.Prompt=="","cannot open hatch through side wall");
            var hatchCenter=new Vector3(1.83f,1.17f,-3.32f);
            yield return LookFrom(aisle,hatchCenter);
            yield return CheckFallback(e);
            yield return Tap(Key.B);
            yield return new WaitForSeconds(.55f);
            Check(!e.steps.Requested && !e.steps.CanOpen && e.steps.Deployment>0 && e.steps.Deployment<1,
                "B starts folding the ramp while standing inside");
            yield return new WaitForSeconds(1.1f);
            Check(e.steps.Stowed && !e.DoorOpen && e.seal.enabled,"manual stow leaves the hatch sealed");
            CheckRampProtection(e);
            bool wasWarned=e.Forewarned;
            yield return Tap(Key.E);
            if(!wasWarned && e.Forewarned)
            {
                Check(e.steps.Stowed && !e.DoorOpen && e.seal.enabled,"exposure warning leaves the hatch and ramp secured");
                yield return Tap(Key.E);
            }
            Check(e.steps.Requested && !e.steps.CanOpen && !e.DoorOpen && e.seal.enabled,
                "using the stowed hatch deploys the ramp before allowing exit");
            yield return new WaitForSeconds(1.7f);
            Check(e.Prompt.Contains("Open hatch"),"looking at sealed hatch offers entry");
            CheckRampProtection(e);
            var rain=e.weather.Contact;
            int sill=rain.SillDrips,deckDrops=rain.DeckHits,ingress=rain.IngressCount;
            yield return new WaitForSeconds(.8f);
            Check(rain.SillDrips==sill && rain.DeckHits==deckDrops && rain.IngressCount==ingress,
                "sealed hatch keeps live rainfall off the threshold and deck");
            yield return Tap(Key.E);
            yield return new WaitForSeconds(1.4f);
            Check(e.DoorOpen && !e.seal.enabled && e.Prompt.Contains("Close hatch"),"aimed hatch opens and leaves its aperture usable");
            Check(Mathf.Abs(e.damage.Pressure-WorldAtmosphere.Pressure(OceanWorld.World,e.Altitude,e.weather.Airflow.Storm))<.1f,
                $"open hatch equalizes at local atmospheric pressure {e.damage.Pressure:F2} kPa");
            Check(!e.OnSuit && e.CabinOxygen is >=75 and <97 && Lungs(e,"Shock")==0,
                $"an ordinary landing opens the hatch to Vesper's air without a visor, {e.CabinOxygen:F0}% oxygen");
            Check(Sited(e,audio.hatchOpen,e.seal.transform.position),"the debug layer places the hatch cue at the hatch");
            Check(Routed(audio.hatchOpen),"opening the hatch routes the opening cue");
            var storm=e.weather.StormSound;
            Check(storm.Exposure is >0 and <1 && storm.Rain.volume>0,
                $"open hatch partially exposes the aisle to rain at {storm.Exposure:P1}");
            yield return Tap(Key.B);
            yield return new WaitForSeconds(1.5f);
            Check(e.steps.Requested && e.steps.Deployment==1 && e.DoorOpen,"open hatch interlocks ramp retraction");
            Check(rain.SillDrips>sill && rain.DeckHits>deckDrops,
                $"open hatch admits {rain.IngressCount-ingress} wind-driven drops and {rain.SillDrips-sill} sill drips, {rain.DeckHits-deckDrops} deck impacts");
            yield return LookFrom(aisle,new(.13f,1.62f,-2));
            yield return Tap(Key.E);
            Check(e.DoorOpen && e.Prompt=="","looking away cannot close an open hatch");
            yield return LookFrom(aisle,hatchCenter);
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.3f);
            yield return LookFrom(new(1.48f,.035f,-3.32f),hatchCenter);
            yield return new WaitForSeconds(.65f);
            Check(e.DoorOpen && !e.seal.enabled,"stepping back into the threshold reverses a closing hatch");
            yield return LookFrom(aisle,hatchCenter);
            yield return Tap(Key.E);
            yield return new WaitForSeconds(1.4f);
            Check(!e.DoorOpen && e.seal.enabled && e.Prompt.Contains("Open hatch"),
                "a sealed hatch offers to reopen");
            Check(storm.Exposure==0 && storm.Wind.volume==0 && storm.Rain.volume==0,
                "sealing the hatch cuts off direct wind and rain in the aisle");
            Check(Routed(audio.hatchClose),"closing the hatch routes its own latch cue");
            yield return new WaitForSeconds(1.3f);
            sill=rain.SillDrips;
            deckDrops=rain.DeckHits;
            ingress=rain.IngressCount;
            yield return new WaitForSeconds(.75f);
            Check(rain.SillDrips==sill && rain.DeckHits==deckDrops && rain.IngressCount==ingress,
                "rain ingress and deck impacts cease after resealing");
            yield return Tap(Key.E);
            yield return Tap(Key.F);
            Check(e.ClosesBehind(ShipAir.Control.Hatch) && e.Prompt.Contains("F   Close behind me"),"F at the hatch sets it to close behind");
            yield return new WaitForSeconds(1.4f);
            yield return LookFrom(new(.13f,.035f,-3.32f),new(2,1.62f,-3.32f));
            yield return new WaitForSeconds(.2f);
            float stop=Time.time+4;
            int unsupported=0;
            heard=e.Feet.Contacts;
            int rampSteps=0;
            lastStep=null;
            Press(Key.W);
            while(e.transform.position.x<5.45f && Time.time<stop)
            {
                yield return null;
                if(!e.Feet.Grounded) unsupported++;
                if(e.Feet.Contacts==heard) continue;
                heard=e.Feet.Contacts;
                string underfoot=LeadingSurface(e);
                lastStep=Footstep(e,underfoot,lastStep);
                if(underfoot=="Ramp") rampSteps++;
            }
            Press();
            Check(rampSteps>0,$"heard {rampSteps} contacts on the boarding ramp");
            Check(e.Outside && e.transform.position.x>=5.45f && unsupported==0,
                $"walked down both boarding panels to {e.transform.position} with {unsupported} frames airborne");
            yield return new WaitForSeconds(3.2f);
            Check(!e.DoorOpen && e.seal.enabled,"hatch reseals once the occupant clears the ramp");
            // The visor shuts in the rain, and then the drops are heard on the helmet.
            float patter=e.weather.Surroundings.Level(Soundscape.Layer.Helmet);
            Check(storm.Exposure==1 && (storm.Helmet==1 ? patter : storm.Rain.volume)>0,
                $"listener outside is fully exposed to rainfall, open {storm.Rain.volume:F3}, on the helmet {patter:F3}, visor {storm.Helmet:F2}");
            yield return Tap(Key.B);
            Check(e.steps.Requested && e.steps.CanOpen,"a person outside cannot retract their route aboard");
            yield return CheckShoreTracks(e);
            yield return CheckHandheld(e);
            yield return CheckFieldIdentification(e,gaze,LookFrom);
            // Releasing detector aim eases back to the normal field of view.
            // Until then the game scales mouse turns by the remaining zoom.
            yield return new WaitForSeconds(.5f);
            var crossing=GrassBoundary();
            yield return LookFrom(crossing,crossing+new Vector3(0,1.6f,5));
            yield return new WaitForSeconds(.2f);
            Check(Vector3.Dot(e.transform.forward,Vector3.forward)>.995f,
                $"walker faces the selected crossing, heading {e.transform.forward:F3}");
            yield return WalkSurface(e,"Grass",2.1f);
            yield return LookFrom(aisle,hatchCenter);
            e.weather.GetComponent<FloraField>().Refresh(true);
            Check(Shader.GetGlobalVector("_FloraWalker").w==0 && Shader.GetGlobalVector("_FloraContact").w==0 &&
                Shader.GetGlobalVector("_FloraSoleL").w==0 && Shader.GetGlobalVector("_FloraKneeR").w==0,
                "walking inside leaves vegetation undisturbed");
            var meadow=e.weather.GetComponent<FloraField>();
            long spent=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<30;i++) meadow.Refresh(true);
            spent=GC.GetAllocatedBytesForCurrentThread()-spent;
            Check(spent==0,$"drawing the plants leaves no garbage ({spent} bytes)");

            Check(rain.Impacts>0 && rain.RunoffCount>0 && rain.DripCount>0,"rain strikes hull, drains over skin and drips at edges");
            bool Catches(Vector3 from,Vector3 to,string name) =>
                rain.Trace(from,to,out var hit) && hit.collider is MeshCollider skinCollider &&
                skinCollider.sharedMesh==ShipDetail.PhysicalMesh(e.damage.skin.transform.Find(name).GetComponent<MeshFilter>());
            Check(Catches(new(0,6,0),Vector3.zero,"Hull") &&
                Catches(new(6,1.45f,-1),new(.6f,1.45f,-1),"WindowSide") &&
                Catches(new(6,1.2f,-3.32f),new(.6f,1.1f,-3.32f),"Hatch") &&
                Catches(new(0,1.5f,9),new(0,1.11f,0),"WindowFront"),"roof, glazing and shut hatch catch rain on visible meshes");
            // Streaks end on the ship in the picture, not in the simulation. So
            // the skin must cover the path of each drop that is in the cabin.
            var fall=e.weather.shower.transform.rotation*Vector3.down;
            bool Covered(Vector3 p) => rain.Trace(p-fall*30,p,out _);
            static bool CabinDry(ParticleSystem shower,Func<Vector3,bool> covered=null)
            {
                var bay=new Bounds(new(0,1.03f,-5.28f),new(2.52f,2.06f,1.64f));
                var drops=new ParticleSystem.Particle[shower.main.maxParticles];
                int count=shower.GetParticles(drops);
                for(int i=0;i<count;i++)
                {
                    // Unity keeps expired particles until its next step.
                    if(drops[i].remainingLifetime<=0) continue;
                    var p=drops[i].position;
                    if(bay.Contains(p) || Mathf.Abs(p.x)<1.52f && Mathf.Abs(p.z)<3.95f &&
                        p.y>.05f && p.y<2.17f)
                        if(covered==null || !covered(p)) return false;
                }
                return count>0;
            }
            Check(CabinDry(e.weather.shower,Covered),"the skin catches every drop on its way to the cabin");
            CheckRainShelter(rain,fall);
            var runoff=GameObject.Find("Spray and runoff").GetComponent<ParticleSystem>();
            // A lull between gusts can leave no drop to look at.
            for(int i=0;i<600 && runoff.particleCount==0;i++) yield return null;
            Check(CabinDry(runoff),"spray and runoff stay outside cabin and engineering bay");
            int priorHits=rain.Impacts;
            e.weather.shower.gameObject.SetActive(false);
            // On a busy machine one frame can last a quarter of a second, and the check would run before the rain moves.
            float rained=0;
            for(int seen=0;rained<.25f || seen<8;seen++) { yield return null; rained+=Time.deltaTime; }
            Check(rain.Impacts>priorHits && CabinDry(e.weather.shower,Covered),"returning to rain restores the catchment before emission");
            CheckDryCabin(rain,runoff);
            CheckPanes(e);


            yield return LookFrom(new(3.05f,-.34f,-3.32f),hatchCenter);
            yield return Tap(Key.E);
            yield return new WaitForSeconds(1.4f);
            Check(e.DoorOpen && !e.seal.enabled,"exterior approach opens hatch from steps");
            yield return LookFrom(new(1.83f,.035f,-3.32f),new(0,1.6f,-3.32f));
            yield return null;
            yield return LookFrom(aisle,hatchCenter);
            yield return new WaitForSeconds(3.2f);
            Check(!e.DoorOpen && e.seal.enabled,"boarding and clearing doorway reseals hatch");

            yield return LookFrom(aisle,new(-.689f,1.12f,-3.84f));
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.85f);
            yield return LookFrom(aisle,new(-.689f,1.12f,-2.98f));
            Check(e.Target?.StartsWith("Close utility room")==true && e.joinery.WetAperture==1,"aimed use opens the utility room");
            {
                var water=cabin.Water;
                foreach(string retired in new[]{"Basin tap","Shower","Toilet lid","Flush"})
                {
                    cabin.Toggle(retired);
                    Check(!cabin.IsOn(retired),retired+" is unavailable on the refitted Surveyor");
                }
                var tray=e.joinery.transform.Find(Joinery.StoreBody).GetComponent<BoxCollider>();
                float front=tray.bounds.max.z;
                var pull=new Vector3(tray.bounds.center.x,.808f,front);
                yield return LookFrom(aisle,pull);
                Check(e.Target!="Open ship stores" && !e.AtStores,"stores require entering the utility room");
                yield return LookFrom(new(-1.18f,.106f,-2.97f),pull);
                Check(e.Target=="Open ship stores" && !e.AtStores,"aiming at the closed drawer finds its pull");
                yield return Tap(Key.E);
                // Opening the inventory pauses scaled time on a solo flight.
                float until=Time.unscaledTime+1;
                while(!e.Pack.Open && Time.unscaledTime<until) yield return null;
                // The pack pauses time, often before physics has seen the last
                // step of the drawer. Bring the box to where the drawer is drawn.
                Physics.SyncTransforms();
                Check(e.Pack.Open,"extended drawer opens the pack");
                Check(e.AtStores && e.Pack.Beside==e.Stores,$"extended drawer opens the ship stores, in reach {e.AtStores}");
                Check(Mathf.Abs(tray.bounds.max.z-front-.280f)<.001f,$"stores drawer runs out {tray.bounds.max.z-front:F4} m");
                var fittings=new byte[e.joinery.FittingCount];
                e.joinery.CaptureFittings(fittings);
                Check(fittings.Length==39 && fittings[27]==255,"the open drawer occupies the first spare crew fitting");
                yield return Tap(Key.Escape);
                Check(!e.Pack.Open && !e.Paused,"closing stores returns control to the pilot");
                yield return new WaitForSeconds(.6f);
                Physics.SyncTransforms();
                e.joinery.CaptureFittings(fittings);
                Check(Mathf.Abs(tray.bounds.max.z-front-.280f)<.001f && fittings[27]==255,"the drawer stays open when the stores close");
                yield return Tap(Key.E);
                yield return new WaitForSeconds(.6f);
                e.joinery.CaptureFittings(fittings);
                Check(Mathf.Abs(tray.bounds.max.z-front)<.001f && fittings[27]==0,"E pushes it shut and clears its crew state");
                Check(cabin.Water.Fresh==water.Fresh && cabin.Water.Grey==water.Grey && cabin.Water.Black==water.Black &&
                    cabin.FlushProgress==0 && cabin.DeflectedJets==0 && !Routed(audio.shower,true),
                    "retired fixtures use no water and produce no spray or shower audio");
            }
            yield return LookFrom(aisle,new(-.689f,1.12f,-2.98f));
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.85f);
            yield return LookFrom(aisle,new(-.689f,1.12f,-3.84f));
            Check(e.Target?.StartsWith("Open utility room")==true && e.joinery.WetAperture==0,"aimed use seals the utility room");

            IEnumerator Hinge(string door,Vector3 front)
            {
                var locker=e.joinery.transform.Find(door).GetComponent<BoxCollider>();
                var rest=locker.transform.rotation;
                var pin=locker.transform.position;
                Check(locker.bounds.SqrDistance(pin)<.0025f,door+" has a hinge at the door");
                yield return LookFrom(front,locker.bounds.center);
                yield return Tap(Key.E);
                yield return new WaitForSeconds(.7f);
                Check(Quaternion.Angle(rest,locker.transform.rotation)>75 &&
                    Vector3.Distance(locker.transform.position,pin)<.001f,door+" swings around a stationary hinge");
                yield return LookFrom(front,locker.bounds.center);
                yield return Tap(Key.E);
                yield return new WaitForSeconds(.7f);
                Check(Quaternion.Angle(rest,locker.transform.rotation)<.1f,door+" returns flush");
            }
            yield return Hinge("SternLocker21",new(1.0f,.024f,-3.1f));
            yield return Hinge("LinenLocker1",new(-.15f,.035f,1.048f));
            {
                var previousWater=cabin.Water;
                cabin.Toggle("Tap");
                yield return new WaitForSeconds(.15f);
                cabin.Toggle("Tap");
                Check(cabin.Water.Valid && cabin.Water.Fresh<previousWater.Fresh &&
                    cabin.Water.Grey>previousWater.Grey && cabin.Water.Black==previousWater.Black,
                    "the galley tap draws fresh water into the grey tank only");
                // Preserve black water carried over from before the refit.
                const double freshAtCutoff=WaterState.FreshCapacity-WaterState.GreyCapacity-WaterState.FlushLitres;
                cabin.RestoreWater(new WaterState {
                    Fresh=freshAtCutoff+.001,Grey=WaterState.GreyCapacity-.001,Black=WaterState.FlushLitres });
                cabin.Toggle("Tap");
                yield return new WaitForSeconds(.1f);
                Check(!cabin.IsOn("Tap") && !cabin.stream.activeSelf && cabin.Water.Valid &&
                    Math.Abs(cabin.Water.Fresh-freshAtCutoff)<1e-6 && cabin.Water.Grey==WaterState.GreyCapacity &&
                    cabin.Water.Black==WaterState.FlushLitres,
                    "grey tank cutoff closes the galley tap without disturbing old waste");
                cabin.Toggle("Tap");
                Check(!cabin.IsOn("Tap") && cabin.Describe("Tap")=="Grey tank full","full drains cannot be reopened");
                cabin.RestoreWater(previousWater);
            }

            var drawer=e.joinery.transform.Find("BunkDrawer1").GetComponent<BoxCollider>();
            float shut=drawer.bounds.min.x;
            Vector3 Pull()=>new(drawer.bounds.min.x+.018f,drawer.bounds.center.y,drawer.bounds.center.z);
            var bunk=new Vector3(-.24f,.035f,-.082f);
            yield return LookFrom(bunk,Pull());
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.6f);
            Check(shut-drawer.bounds.min.x>.3f,"berth drawer extends into aisle");
            yield return LookFrom(bunk,Pull());
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.6f);
            Check(Mathf.Abs(drawer.bounds.min.x-shut)<.001f,"berth drawer closes on its runners");
            yield return LookFrom(new(.28f,.036f,-.622f),new(1.5f,1.62f,-.622f));
            Press(Key.LeftCtrl);
            yield return new WaitForSeconds(.35f);
            Press(Key.LeftCtrl,Key.W,Key.Space);
            yield return new WaitForSeconds(.65f);
            Press();
            yield return new WaitForSeconds(.4f);
            // The knees bend before the jump, so the fall onto the mattress ends later.
            for(float until=Time.time+1;!e.Feet.Grounded && Time.time<until;) yield return null;
            Check(e.Feet.Grounded && e.Feet.Crouched && e.transform.position.y>.55f &&
                e.eyes.transform.position.y<2.1f,$"low overhead prevents standing on the mattress at {e.transform.position}, eye {e.eyes.transform.position.y:F2} m, body {motor.height:F2} m, grounded {e.Feet.Grounded}");
            Press(Key.S);
            yield return new WaitForSeconds(.95f);
            Press();
            yield return new WaitForSeconds(.35f);
            Check(e.Feet.Grounded && !e.Feet.Crouched && e.transform.position.y<.1f,
                "stepping down from the mattress restores standing clearance");
            foreach(var key in new[]{Key.E,Key.F})
            {
                yield return LookFrom(new(0,.035f,-.622f),new(.99f,.64f,-.622f));
                yield return Tap(Key.E);
                Check(e.Seat==Expedition.Station.Berth && e.Bunk.Moving,"aiming at mattress starts lying down");
                Check(Routed(audio.bunk),"moving onto the berth triggers the fabric cue");
                yield return new WaitForSeconds(.15f);
                Check(Array.Exists(new[]{"Bunk","Bunk 2","Bunk 3"},e.GetComponent<Instruments>().Hears),"the debug display names the bunk cue");
                yield return new WaitForSeconds(.70f);
                var pillow=e.eyes.transform.position;
                var facing=e.eyes.transform.forward;
                var pillowOffset=pillow-GameObject.Find("Berth pillow").transform.position;
                Check(!e.Bunk.Moving && Mathf.Abs(pillowOffset.x)<.3f && pillowOffset.y is >.2f and <.6f &&
                    pillowOffset.z is >-.4f and <.1f &&
                    facing.z<0 && facing.x>0,$"resting eye at {pillow} looks out from the berth along {facing}");
                yield return Tap(key);
                yield return new WaitForSeconds(.85f);
                Check(e.Seat==Expedition.Station.Walking && !e.Bunk.Moving && e.Feet.Grounded &&
                    e.transform.position.x<.7f,$"{key} returns from berth to aisle");
            }
            yield return LookFrom(new(0,.035f,.182f),new(-1.512f,1.482f,.182f));
            yield return Tap(Key.E);
            Check(!cabin.IsOn("Ventilation"),"aimed galley extractor controls ventilation");
            yield return Tap(Key.E);
            Check(cabin.IsOn("Ventilation"),"galley ventilation restored");
            var wall=new Vector3(0,.035f,.607f);
            yield return LookFrom(wall,new(1.507f,1.378f,.607f));
            yield return Tap(Key.E);
            Check(e.Target==null && cabin.IsOn("Instruments"),"wall beneath the reading light has no hidden instrument switch");
            yield return LookFrom(wall,new(1.635f,1.626f,.607f));
            yield return Tap(Key.E);
            Check(!cabin.IsOn("Ventilation"),"flush reading nook grille controls ventilation");
            yield return Tap(Key.E);
            Check(cabin.IsOn("Ventilation"),"ventilation resumes at the grille");
            yield return LookFrom(new(0,.035f,.218f),new(1.311f,1.66f,.218f));
            yield return Tap(Key.E);
            Check(!cabin.IsOn("Reading") && !e.weather.readingLight.enabled,"aimed reading lamp switches off");
            yield return Tap(Key.E);
            Check(cabin.IsOn("Reading") && e.weather.readingLight.enabled,"reading lamp switch restores light");

            var chart=new Vector3(0,.035f,-1.71f);
            yield return LookFrom(chart,new(0,1.6f,.6f));
            yield return Tap(Key.E);
            Check(e.Seat==Expedition.Station.Walking && e.Prompt=="","proximity to chart table does not seat player");
            yield return LookFrom(chart,new(1.18f,.74f,-1.71f));
            yield return Tap(Key.E);
            Check(e.Seat==Expedition.Station.Window,"looking at desk seats player");
            yield return Tap(Key.E);
            Check(e.Seat==Expedition.Station.Walking,"E rises from the chart table");
            var cockpit=new Vector3(0,.035f,1.1f);
            yield return LookFrom(cockpit,new(0,1.6f,-1));
            yield return Tap(Key.E);
            Check(e.Seat==Expedition.Station.Walking && e.Prompt=="","facing away beside helm does not seat player");
            yield return LookFrom(cockpit,new(0,1.08f,2.22f));
            yield return Tap(Key.E);
            Check(e.Seat==Expedition.Station.Helm,"looking at the pilot chair engages helm");
            Check(Routed(audio.chair),"pilot chair routes the seat cue");
            yield return Tap(Key.I);
            yield return new WaitForSeconds(DriveResponse.StartSeconds+.2f);
            foreach(var side in new[]{Key.A,Key.D})
            {
                Press(side,Key.F);
                yield return null;
                Press();
                yield return new WaitForSeconds(.55f);
                var exit=e.transform.position;
                Check(e.Seat==Expedition.Station.Walking && exit.x*(side==Key.A?-1:1)>.7f &&
                    exit.z>1.9f && !e.ChangingSeat,$"{side} and F step out beside the chair at {exit}");
                yield return RoundSeat(e);
                if(side==Key.A)
                {
                    Station(e,Expedition.Station.Helm);
                    yield return null;
                }
            }
            var door=e.Bay.Door;
            var forwardLatch=new Vector3(.445f,1.2f,-4.443f);
            var bayApproach=new Vector3(0,.035f,-3.37f);
            bool Blocked(float x) => Physics.Raycast(new Vector3(x,1.2f,-4.3f),Vector3.back,out var hit,.5f) &&
                Mathf.Abs(hit.point.z+4.64f)<.04f;
            Check(!door.Open && door.Aperture==0 && Blocked(-.2f) && Blocked(.2f),
                "engineering bulkhead starts closed with both leaves blocking the passage");
            Press(Key.W);
            float aftLimit=Time.time+5;
            while(e.transform.position.z>bayApproach.z && Time.time<aftLimit) yield return null;
            Press();
            Check(e.transform.position.z<=bayApproach.z,"walk aft from the helm to the closed bulkhead");
            yield return LookFrom(bayApproach,new(.365f,1.225f,-5.76f));
            Check(e.Prompt?.StartsWith(door.Prompt,StringComparison.Ordinal)==true && !e.Bay.Isolated,
                $"closed leaf occludes the drive isolator, prompt '{e.Prompt}'");
            yield return LookFrom(bayApproach,forwardLatch);
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.9f);
            Check(door.Open && door.Aperture==1 && e.EngineOn,"jamb control opens the bulkhead without interrupting propulsion");
            yield return LookFrom(bayApproach,new(0,1.62f,-5.8f));
            Press(Key.W);
            aftLimit=Time.time+3;
            while(e.transform.position.z> -5 && Time.time<aftLimit) yield return null;
            Press();
            yield return null;
            Check(!e.Outside && e.transform.position.z<=-5 && e.Feet.Grounded && e.EngineOn,
                $"walk from helm into pressurized engineering bay at {e.transform.position}");
            var display=e.weather.transform.Find("Engineering diagnostics");
            Check(display && display.GetComponent<MeshRenderer>().enabled &&
                display.GetComponent<MeshFilter>().sharedMesh.vertexCount>100,"engineering display renders instruments");
            var bay=new Vector3(0,.036f,-5.03f);
            yield return LookFrom(bay,new(-.158f,1.14f,-5.92f));
            yield return Tap(Key.E);
            Check(!e.Bay.Isolated && e.EngineOn,"aiming at the diagnostic display cannot trip the adjacent isolator");
            yield return LookFrom(bay,new(.365f,1.305f,-5.76f));
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.35f);
            Check(e.Bay.Isolated && !e.EngineOn && e.SpeedCap==0 && cabin.IsOn("Instruments"),
                "drive isolation cuts live propulsion and leaves instruments powered");
            Station(e,Expedition.Station.Helm);
            yield return Tap(Key.I);
            Check(!e.EngineOn && e.Bay.Isolated,"open isolator prevents remote startup");
            Station(e,Expedition.Station.Walking);
            yield return new WaitForSeconds(.55f);
            yield return LookFrom(bay,new(.365f,.99f,-5.76f));
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.35f);
            Check(!e.Bay.Isolated && !e.EngineOn,"resetting drive isolation leaves ignition off");
            yield return LookFrom(bayApproach,forwardLatch);
            Check(door.Open && door.Aperture==1,"bulkhead remains open after resetting the drive");
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.24f);
            Check(!door.Open && door.Aperture is >0 and <1,"cabin latch starts closing both engineering leaves");
            yield return new WaitForSeconds(.7f);
            Physics.SyncTransforms();
            Check(door.Aperture==0 && Blocked(-.2f) && Blocked(.2f),"closed engineering door blocks both sides of the opening");
            yield return LookFrom(bayApproach,new(.12f,1.2f,-4.64f));
            yield return Tap(Key.E);
            yield return new WaitForSeconds(.9f);
            Check(door.Open && door.Aperture==1 && !Blocked(-.2f) && !Blocked(.2f),
                "aiming at the closed leaf reopens the passage");
            yield return LookFrom(new(0,.035f,-5.36f),new(.546f,1.2f,-4.702f));
            yield return Tap(Key.E);
            Check(!door.Open,"the machinery-side latch also closes the engineering door");
            yield return LookFrom(new(0,.035f,-4.64f),forwardLatch);
            yield return new WaitForSeconds(.9f);
            Check(door.Open && door.Aperture==1,"entering the closing doorway reverses both leaves");
            door.Toggle();
            Check(door.Open,"the door refuses to close on an occupant");
            Station(e,Expedition.Station.Helm);
            yield return null;
            InputSystem.RemoveDevice(gaze);
            FlightChecks.ValidateHelm(e);
            Debug.Log("PASS controls");
            var noseUp=Avionics.AttitudeDegrees(Quaternion.Euler(-20,83,-35));
            var noseDown=Avionics.AttitudeDegrees(Quaternion.Euler(14,-112,40));
            var vertical=Avionics.AttitudeDegrees(Quaternion.Euler(-90,35,-27),-27);
            Check(Vector2.Distance(noseUp,new Vector2(20,35))<.01f && Vector2.Distance(noseDown,new Vector2(-14,-40))<.01f,
                "artificial horizon resolves nose-up pitch and right-wing-down bank independently of heading");
            Check(Vector2.Distance(vertical,new Vector2(90,27))<.05f,"vertical climb retains axial bank");
            Check(Avionics.VerticalBrakeDistance(120,120)==0 &&
                Mathf.Abs(Avionics.VerticalBrakeDistance(120,-120)-ProximityFlight.BrakeDistance(120))<.01f,
                "descent cue uses the actual brake distance and clears on climb");
            var lens=e.eyes;
            foreach(float aspect in new[]{4f/3,16f/10,16f/9,21f/9})
            {
                lens.aspect=aspect;
                Station(e, Expedition.Station.Helm);
                bool Visible(string face,float x,float y)
                {
                    var p=lens.WorldToViewportPoint(e.avionics.transform.Find(face).TransformPoint(x,y,0));
                    return p.z>0 && p.x>0 && p.x<1 && p.y>0 && p.y<1;
                }
                Check(Visible("MFD 0",-.235f,.125f) && Visible("MFD 2",.235f,.125f)
                    && Visible("Controls 0",-.192f,-.022f) && Visible("Controls 2",.192f,-.022f),
                    $"outboard readouts and switches in view at aspect {aspect:F2}");
                var center=e.avionics.transform.Find("MFD 1");
                float top=lens.WorldToViewportPoint(center.TransformPoint(0,.155f,0)).y;
                Check(top>0 && top<.4f,$"center display top at {top:P1} of viewport height from bottom at aspect {aspect:F2}");
            }
            lens.ResetAspect();
            Station(e, Expedition.Station.Helm);
            var mouse=InputSystem.AddDevice<Mouse>();
            Press(Key.LeftAlt);
            yield return null;
            Check(e.pointer.Free && response.BlurIntensity==0,"Option engages the free pointer with motion blur off");
            var aim=e.eyes.transform.rotation;
            var screen=e.avionics.transform.Find("MFD 2");
            var screenPoint=(Vector2)e.eyes.WorldToScreenPoint(screen.TransformPoint(-.115f,.010f,0));
            var priorCabin=e.systems.IsOn("Cabin");
            Check(Mathf.Abs(HelmPointer.Gain(.26f,64,2160)-2*HelmPointer.Gain(.26f,64,1080))<.001f &&
                Mathf.Abs(HelmPointer.Gain(.52f,64,1080)-2*HelmPointer.Gain(.26f,64,1080))<.001f,
                "the pointer follows the look setting and the size of the screen");
            yield return AimPointer(e,mouse,screenPoint);
            InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Left));
            InputSystem.Update();
            yield return null;
            Check(e.systems.IsOn("Cabin")!=priorCabin && Quaternion.Angle(aim,e.eyes.transform.rotation)<.01f,"free pointer operates habitat without rotating the camera");
            e.systems.Toggle("Cabin");
            InputSystem.QueueStateEvent(mouse,new MouseState());
            Press();
            yield return null;
            Check(!e.pointer.Free,"Option release restores look");
            yield return CheckLifePanel(e);
            uint herdSeed=LandBesideHerd(e);
            yield return CheckPulse(e);
            yield return CheckMapFocus(e,mouse);
            InputSystem.RemoveDevice(mouse);
            var rail=e.avionics.transform.Find("Controls 0");
            var weatherButton=(rail.TransformPoint(.032f,0,0)-e.eyes.transform.position).normalized;
            string NavTab(float x,float y=.123f)
            {
                var tab=e.avionics.transform.Find("MFD 0").TransformPoint(x,y,0);
                var eye=e.eyes.transform.position;
                return e.avionics.PointAt(eye,(tab-eye).normalized,true,false);
            }
            string Survey() => NavTab(-.018f);
            string Life() => NavTab(.064f);
            var detector=e.Fauna.Detector;
            Check(!detector.Enabled && !detector.Operating && detector.LoadKW==0,
                "life detector starts switched off");
            Check(Life()=="Life detector" && e.avionics.LifeMap && detector.Enabled,
                "opening LIFE from navigation powers the detector");
            yield return new WaitForSeconds(.3f);
            CheckPanel(e,"life scan");
            Check(Mathf.Abs(detector.LoadKW-.28f)<.001f && Mathf.Abs(e.PowerDraw-e.systems.LoadKW-detector.LoadKW)<.001f,
                "the powered scan draws its own 280 W on the ship's bus");
            CheckSweep(e);
            var nearest=detector[0];
            float azimuth=nearest.Bearing*Mathf.Deg2Rad;
            float plot=.084f*Mathf.Clamp01(nearest.Range/e.avionics.LifeRange);
            Check(NavTab(-.125f+Mathf.Sin(azimuth)*plot,-.005f+Mathf.Cos(azimuth)*plot)=="Select life contact",
                "LIFE accepts a click on an animal at its measured bearing and range");
            if(detector.Count>1) Check(NavTab(.186f,-.128f)=="Next life contact","LIFE cycles through real returns");
            Check(Life()=="Show navigation" && !e.avionics.LifeMap && detector.Operating && detector.LoadKW>0,
                "leaving LIFE restores the previous chart and keeps scanning");
            e.systems.Toggle("Instruments");
            yield return null;
            Check(Life()==null && !detector.Operating && detector.Count==0 && detector.LoadKW==0,
                "loss of instrument power clears returns, disables scanning and removes its load");
            e.systems.Toggle("Instruments");
            yield return null;
            Check(Life()=="Life detector" && e.avionics.LifeMap && detector.Enabled,
                "returning to the powered LIFE display enables scanning");
            Check(NavTab(-.033f)=="Stop life scan" && !detector.Enabled && detector.LoadKW==0,
                "scan control stops the detector independently of instrument power");
            Check(NavTab(-.033f)=="Start life scan" && detector.Enabled,"scan control restarts the detector");
            Check(Life()=="Show navigation" && !e.avionics.LifeMap,"LIFE returns to navigation");
            if(herdSeed!=SessionSeed) LandAt(e,SessionSeed);
            IEnumerator RoundTrip(bool weather)
            {
                Check(Survey()=="World survey" && e.avionics.WorldSurvey,"WORLD tab opens the planetary survey");
                yield return new WaitForSeconds(.3f);
                CheckPanel(e,"world survey");
                Check(Life()=="Life detector" && Life()=="World survey" && e.avionics.WorldSurvey,
                    "LIFE returns to the planetary survey");
                Check(Survey()==(weather?"Show surface weather":"Show navigation") &&
                    !e.avionics.WorldSurvey && e.avionics.WeatherChart==weather,
                    weather?"survey restores the weather chart":"survey restores navigation");
            }
            yield return RoundTrip(false);
            e.systems.Toggle("Instruments");
            Check(Survey()==null && !e.avionics.WorldSurvey,"the unpowered WORLD tab ignores clicks");
            e.systems.Toggle("Instruments");
            e.avionics.PointAt(e.eyes.transform.position,weatherButton,true,false);
            yield return new WaitForSeconds(.3f);
            Check(e.avionics.WeatherChart && e.avionics.ChartRange>5000,"WX switches the local radar to a regional weather chart");
            Check(Life()=="Life detector" && NavTab(-.033f)=="Stop life scan" && Life()=="Show surface weather" &&
                e.avionics.WeatherChart && !detector.Enabled,"LIFE returns to the surface weather chart with scanning off");
            yield return RoundTrip(true);
            Check(Life()=="Life detector" && NavTab(-.033f)=="Stop life scan" && Life()=="Show surface weather",
                "detector can be switched off without changing the selected navigation mode");
            e.avionics.PointAt(e.eyes.transform.position,weatherButton,true,false);
            yield return new WaitForSeconds(.3f);
            Check(!e.avionics.WeatherChart && e.avionics.ChartRange<5000,"WX returns to local terrain");
            var seat=e.eyes.transform.position;
            yield return Tap(Key.V);
            Check(e.Exterior && e.pilot.gameObject.activeSelf && Vector3.Distance(e.eyes.transform.position,seat)>5,"V switches to exterior view");
            yield return Tap(Key.V);
            Check(!e.Exterior && !e.pilot.gameObject.activeSelf && Vector3.Distance(e.eyes.transform.position,seat)<.05f,"V restores pilot view");
            var horizon=Shader.Find("Heliopause/Horizon");
            Check(horizon && !ShaderUtil.ShaderHasError(horizon),"horizon shader");
            Check(e.GearDown && !e.EngineOn,"cold vessel on its legs");
            var berthPosition=e.Local.Position;
            yield return Tap(Key.B);
            yield return new WaitForSeconds(1.65f);
            Check(e.steps.Stowed,"B stows the ramp from the helm");
            yield return Tap(Key.B);
            yield return new WaitForSeconds(1.65f);
            Check(e.steps.CanOpen,"B deploys the ramp from the helm");
            yield return CheckLandingFeet(e);
            Check((e.Local.Position-berthPosition).magnitude<.01f,
                $"the ship stays put through ramp cycles, moved {(e.Local.Position-berthPosition)*1000:F1} mm");
            yield return CheckFailedGear(e);
            // Four times a corner fell 0.4 m and was jacked up again. The shoes
            // scrape a little each time, and never twice the same way.
            Check((e.Local.Position-berthPosition).magnitude<.15f,
                $"it shifts little by losing and refitting every leg, moved {(e.Local.Position-berthPosition)*1000:F1} mm");
            yield return CheckParkedGear(e);
            // Give the struts time to settle after lifting the hull off its belly.
            int resting=0;
            for(float limit=Time.time+15;resting<30 && Time.time<limit;)
            {
                berthPosition=e.Local.Position;
                yield return null;
                resting=e.Local.Position==berthPosition?resting+1:0;
            }
            Check(resting>=30,$"the refitted ship comes to rest, speed {e.Local.Velocity.magnitude*1000:F2} mm/s");
            yield return CheckFlora(e);
            Check(e.GearDown,"the parked ship rests on deployed gear");
            yield return Tap(Key.H);
            yield return Tap(Key.Space);
            Check(!e.Hovering && !e.InOrbit,"cold engines block departure");
            Check((e.Local.Position-berthPosition).magnitude<.01f && !e.Afloat,
                $"an unpowered ship stays on its supports through ramp and gear cycles, moved {(e.Local.Position-berthPosition)*1000:F1} mm");
            yield return Tap(Key.I);
            Check(Routed(Resources.Load<AudioClip>("Flight/DriveCrank")),
                "starter contactor engages immediately before the engine reaches running speed");
            Check(e.EngineOn && e.DriveReady,"I enables the controls immediately");
            var filter=e.engines.GetComponent<AudioLowPassFilter>();
            Check(filter && filter.enabled,"engine has an active atmospheric filter");
            yield return new WaitForSeconds(.45f);
            Check(e.EngineSpool>0 && e.EngineSpool<1 && e.engines.volume>0,$"ignition spooling at {e.EngineSpool:P1}");
            Check(e.Starting && audio.ignition==Resources.Load<AudioClip>("Flight/SpoolUp") &&
                Routed(audio.ignition),"starting the engine routes the ignition cue");
            yield return new WaitForSeconds(DriveResponse.StartSeconds-.15f);
            Check(e.EngineSpool==1 && e.engines.volume>0,"engine reaches running speed");
            float surfaceCutoff=filter.cutoffFrequency;
            float parked=e.PowerPercent;
            yield return new WaitForSeconds(1.2f);
            Check(!e.Hovering && e.PowerPercent<parked && e.PowerDraw is >31 and <40,
                $"a parked engine idles without being told and draws {e.PowerDraw:F1} kW");
            double remaining=e.Power.HoursLeft;
            yield return Tap(Key.I);
            Check(!e.EngineOn && e.PowerDraw<1 && e.Power.HoursLeft>remaining*25,"cutoff extends endurance on cabin loads");
            yield return new WaitForSeconds(.45f);
            Check(e.EngineSpool>0 && e.EngineSpool<1 && e.engines.volume>0,$"shutdown spooling at {e.EngineSpool:P1}");
            Check(Routed(Resources.Load<AudioClip>("Flight/SpoolDown")),"cutoff routes the rundown cue");
            yield return new WaitForSeconds(DriveResponse.StopSeconds-.15f);
            Check(e.EngineSpool==0 && e.engines.volume<.001f,"engines silent after rundown");
            Check(e.weather.exhaust.ChamberDrive==0 && e.weather.exhaust.MainDrive==0 &&
                Shader.GetGlobalVector("_Exhaust").w==0,"cutoff extinguishes the engine chambers and exhaust");
            yield return Tap(Key.I);
            yield return new WaitForSeconds(DriveResponse.StartSeconds+.2f);
            foreach(var (speed,label) in new[]{(10f,"10 M/S"),(300f,"300 M/S"),(2500f,"2.5 KM/S")})
            {
                e.SetLimiter(Expedition.LimiterAt(speed));
                Check(Mathf.Abs(e.SpeedCap-speed)<.02f*speed && e.LimitText==label,
                    $"limiter at {speed} m/s allows {e.SpeedCap} and reads {e.LimitText}");
            }
            e.SetLimiter(1);
            Check(e.LimitText=="MAX" && e.SpeedCap>=ProximityFlight.Unlimited,"the top of the limiter leaves only the flight envelope");
            yield return Tap(Key.H);
            yield return new WaitForSeconds(.25f);
            Check(e.Local.Clearance is >=0 and <.1f && e.weather.exhaust.LiftDrive>.04f,
                $"vertical jets load before strut release, clearance {e.Local.Clearance:F3} m, lift {e.weather.exhaust.LiftDrive:P1}");
            yield return new WaitForSeconds(.4f);
            Check(!e.steps.Ready && e.steps.Deployment>0 && e.steps.Deployment<1 && e.seal.enabled && !e.DoorOpen,
                $"ramp stowing behind sealed hatch at {e.steps.Deployment:P1}");
            yield return new WaitForSeconds(1.1f);
            Check(e.Hovering && e.Local.Clearance>1.3f && e.steps.Stowed,
                $"ground launch gains {e.Local.Clearance:F2} m of clearance and stows the ramp");
            Check(Routed(audio.lift),"leaving the ground routes the lift cue");
            yield return Tap(Key.B);
            Check(e.steps.Stowed && !e.steps.Requested && !e.steps.CanOpen,"flight interlocks ramp extension");
            Physics.SyncTransforms();
            var footprint=Physics.OverlapBox(new Vector3(4.25f,-.45f,-3.32f),new Vector3(.16f,.8f,.8f));
            Check(!Array.Exists(footprint,c=>c.name is "Steps" or "Toe board" or "Rail"),
                "retracted ramp leaves no invisible tread or handrail outside the hatch");
            yield return new WaitForSeconds(3.2f);
            var wind=e.weather.Airflow.Wind;
            var trim=e.Local.HoldNormal;
            float lean=Vector3.Angle(Vector3.up,trim);
            Check(e.Holding && e.PilotSpeed<.08f && lean>0 && lean<12.5f &&
                Vector3.Dot(trim,wind)<0 && Vector3.Dot(e.Rotation*Vector3.up,wind)<0 &&
                e.Local.HoldJets.sqrMagnitude>0,
                $"hover trims {lean:F2} degrees into {wind.magnitude:F1} m/s wind with drift {e.PilotSpeed:F3} m/s");
            Check(e.Warning.Text=="" && e.Warning.Seconds==0,"stable low hover does not trigger a terrain warning");
            yield return Tap(Key.H);
            yield return new WaitForSeconds(.75f);
            Check(!e.Holding && e.Local.HoldJets==Vector3.zero && e.PilotSpeed>.02f,
                $"releasing H restores wind drift at {e.PilotSpeed:F2} m/s");
            var exhaust=e.weather.exhaust;
            Check(EngineWash.OutletCount==8 && exhaust.LiftDrive>.12f && exhaust.MainDrive<.1f,
                $"neutral hover uses belly jets at {exhaust.LiftDrive:P0} with fixed main engines at {exhaust.MainDrive:P0}");
            float idleGlow=exhaust.ChamberDrive;
            Check(idleGlow>.1f && Mathf.Abs(Shader.GetGlobalVector("_Exhaust").w-idleGlow)<.001f,
                "powered idle keeps the chambers lit without sustained main thrust");
            yield return Tap(Key.H);
            yield return new WaitForSeconds(1.2f);
            // Observe touchdown at normal speed. Accelerated cruise can
            // advance through the deployment before the next sample.
            Check(e.Hovering && e.steps.Stowed,"ramp remains stowed on approach");
            Press(Key.C);
            float landBy=Time.time+20;
            while(e.Hovering && !e.Lost && Time.time<landBy) yield return null;
            Press();
            Check(!e.Hovering && !e.Lost && !e.Afloat && e.GearDown && e.damage.Integrity==100 && e.damage.LegsIntact==4,
                $"landed on the pad with gear intact at {e.Local.Position}");
            yield return new WaitForSeconds(.5f);
            Check(e.steps.Deployment>0 && e.steps.Deployment<1 && !e.steps.Ready && e.seal.enabled && !e.DoorOpen,
                $"ramp deploying behind sealed hatch at {e.steps.Deployment:P1}");
            yield return new WaitForSeconds(1.3f);
            Check(e.steps.Ready && e.steps.Deployment==1,"boarding ramp reaches full extension");
            yield return CheckLandingFeet(e);

            float pack=e.PowerPercent;
            var stand=e.Local.Position;
            Press(Key.W);
            yield return new WaitForSeconds(.5f);
            // The struts may still be easing to rest by a millimetre or two.
            float dragged=Vector3.ProjectOnPlane(e.Local.Position-stand,Vector3.up).magnitude;
            Check(!e.Hovering && dragged<.01f && e.Output<.05f,
                $"W cannot drag a parked ship along the ground, {1000*dragged:F1} mm at engine load {e.Output:F3}");
            Press(Key.Space);
            yield return new WaitForSeconds(2);
            Check(e.Hovering && e.Altitude>1,"Space lifts off from rest");
            Press();
            yield return CheckGo(e);
            float low=e.Altitude;
            Press(Key.Space);
            yield return new WaitForSeconds(.85f);
            Press();
            yield return new WaitForSeconds(.6f);
            Check(e.Altitude>low+2,"manual climb");
            float high=e.Altitude;
            Press(Key.C);
            yield return new WaitForSeconds(.45f);
            Press();
            Check(e.Local.Velocity.y<0 && e.Altitude<high,$"manual descent {e.Local.Velocity.y:F2} m/s at {e.Altitude:F2} m, prior {high:F2} m");
            Press(Key.LeftCtrl);
            yield return new WaitForSeconds(.45f);
            Check(e.Translation.y<0 && e.VerticalSpeed<0,"Ctrl descends as C does");
            Press();
            yield return Tap(Key.H);
            Check(e.Holding,"H brakes to station keeping");
            yield return new WaitForSeconds(.4f);
            var gear=e.damage.skin.GetComponent<LandingGear>();
            Check(gear!=null,"landing gear connected to pressure hull");
            var foot=gear.Parts(0)[4].GetComponent<Renderer>();
            float footY=foot.bounds.center.y;
            yield return Tap(Key.L);
            yield return new WaitForSeconds(1.55f);
            Check(!e.GearDown && foot.bounds.center.y>footY+.5f,"gear retracted");
            var retraction=Resources.Load<AudioClip>("Flight/GearUp");
            var carriage=Array.Find(e.sounds.GetComponentsInChildren<AudioSource>(),v=>v.clip==retraction);
            Check(carriage && Mathf.Approximately(carriage.pitch,1),"gear movement starts a retraction cue");
            e.damage.AirLoad(1,Vector3.forward*500,60);
            Check(e.damage.LegsIntact==4 && e.damage.GearLoad==0,"fully stowed gear survives the same high-speed flow");
            yield return Tap(Key.L);
            yield return new WaitForSeconds(1.55f);
            Check(e.GearDown && Mathf.Abs(foot.bounds.center.y-footY)<.1f,"gear deployed");
            Check(carriage.clip==retraction && Mathf.Approximately(carriage.pitch,.92f),
                "the same gear motor runs at a lower pitch during deployment");
            CheckGearLoad(e.damage);
            var holdingPoint=e.Local.Position;
            yield return Tap(Key.F);
            yield return new WaitForSeconds(.65f);
            gaze=InputSystem.AddDevice<Mouse>();
            yield return LookFrom(aisle,new(.13f,1.62f,-2));
            yield return Tap(Key.F);
            Check(e.damage.LegsIntact==0,"F away from the hatch leaves sheared legs missing");
            yield return LookFrom(aisle,hatchCenter);
            int balance=e.Manifest.Credits;
            Check(!e.Prompt.Contains("Patch") && e.Manifest.RepairCost(e)>=440,
                "sheared legs require service and do not expose a pressure patch");
            yield return Tap(Key.F);
            Check(e.damage.LegsIntact==0 && !e.Manifest.Repair(e) && e.Manifest.Credits==balance,
                "neither hatch nor service board replaces landing gear in flight");
            e.damage.Service(); // Restore the gear for the subsequent landing replay.
            float drift=Vector3.Distance(holdingPoint,e.Local.Position);
            Check(e.Holding && drift<.08f,$"hold stays engaged with pilot away, displacement {drift:F3} m");
            InputSystem.RemoveDevice(gaze);
            Station(e,Expedition.Station.Helm);
            Press(Key.D,Key.W);
            yield return new WaitForSeconds(.22f);
            Check(e.Translation.x>0 && e.Translation.z>0 && !e.Holding,"forward and lateral thrust releases hold");
            Press(Key.A,Key.S);
            yield return new WaitForSeconds(.22f);
            Check(e.Translation.x<0 && e.Translation.z<0,"reverse and lateral thrust");
            Press();
            yield return new WaitForSeconds(.4f);

            Check(e.GearDown && !e.GearTooFast,"the legs stay deployed through low-speed manoeuvres");
            e.SetLimiter(1);
            Press(Key.Space);
            yield return Cruise("automatic gear retraction",()=>!e.GearDown,35);
            Check(e.Local.Clearance>5 && e.PilotSpeed>=Expedition.GearStowSpeed && e.damage.LegsIntact==4,
                $"all four supports retract automatically at {e.PilotSpeed:F1} m/s, clearance {e.Local.Clearance:F1} m");
            Press(Key.Space,Key.L);
            yield return null;
            Press(Key.Space);
            Check(e.GearTooFast && !e.GearDown,
                $"L cannot extend the landing gear above {Expedition.GearDeploySpeed} m/s");
            yield return Cruise("high-altitude chart",()=>e.Altitude>30000,90);
            yield return new WaitForSeconds(.25f);
            Check(e.avionics.ChartRange>10000 && float.IsFinite(e.avionics.ChartRange),
                $"chart zooms out for terrain at {e.Altitude:F0} m, range {e.avionics.ChartRange:F0} m");
            CheckPanel(e,"high-altitude climb");
            yield return Cruise("manual atmospheric exit",()=>e.InOrbit,60);
            Press();
            Check(e.Altitude>=Squall.AtmosphereTop && e.Path.World==0 && !e.Path.OrbitSafe && e.VerticalSpeed>0,
                $"Space crosses the atmosphere on a rising ballistic trajectory at {e.Altitude:F0} m");
            Check(e.Warning.Text=="" && !e.Warning.Urgent,"terrain callouts stay silent in orbit");
            var initialChartPose=e.Rotation;
            foreach(int bearingDegrees in new[]{0,37,90,180,270,359})
            {
                e.StopTurn(Quaternion.Euler(0,bearingDegrees,0));
                float mapHeading=TerrainChart.Heading(e);
                var ahead=e.Rotation*Vector3.forward;
                var right=e.Rotation*Vector3.right;
                Check(Mathf.Abs(Mathf.DeltaAngle(bearingDegrees,mapHeading))<.01f &&
                    Vector2.Distance(TerrainChart.Relative(new(ahead.x,ahead.z),mapHeading),Vector2.up)<.001f &&
                    Vector2.Distance(TerrainChart.Relative(new(right.x,right.z),mapHeading),Vector2.right)<.001f,
                    $"heading-up chart plots nose and starboard correctly at {bearingDegrees} degrees");
            }
            e.StopTurn(initialChartPose);
            Check(e.PowerPercent<pack && e.PowerDraw>0,"thrust consumes stored power");
            yield return Tap(Key.H);
            Check(e.Holding,"H requests a brake burn in space");
            yield return Cruise("braking in space",()=>e.PilotSpeed<1,20);
            yield return Tap(Key.H);
            yield return Tap(Key.T);
            Check(!e.Holding && !e.Path.OrbitSafe && e.Warp==1,"T cannot advance an unsafe trajectory");
            yield return new WaitForSeconds(.85f);
            // The cabin tone fades to silence when the braking burn ends.
            Check(filter.cutoffFrequency<surfaceCutoff && Mathf.Abs(filter.cutoffFrequency-900)<5,
                $"engine cutoff {surfaceCutoff:F0} Hz at surface and {filter.cutoffFrequency:F0} Hz in vacuum");
            yield return Tap(Key.V);
            yield return new WaitForSeconds(.65f);
            Check(e.Exterior && e.engines.volume<.001f,"no airborne exhaust sound outside the ship in vacuum");
            yield return Tap(Key.V);
            e.StopTurn(Quaternion.Euler(30,37,-24));
            yield return Tap(Key.R);
            Check(e.Leveling && !e.Holding,"R levels the nose and bank without touching the drive");
            // Keep the attitude controller at gameplay speed during this short maneuver.
            float levelingStart=Time.time, longestStep=0;
            int frames=0;
            while(e.Leveling && !e.Lost && Time.time-levelingStart<6)
            {
                yield return null;
                longestStep=Mathf.Max(longestStep,Time.deltaTime);
                frames++;
            }
            Check(!e.Leveling && !e.Lost,
                $"wings level in {Time.time-levelingStart:F2}s across {frames} frames, longest {longestStep:F3}s, pitch {e.Attitude.y:F2}, bank {e.Bank:F2}");
            Check(Mathf.Abs(e.Attitude.y)<.5f && Mathf.Abs(e.Bank)<.5f && Mathf.Abs(e.Attitude.x-37)<1,
                $"R preserved heading {e.Attitude.x:F1} with pitch {e.Attitude.y:F1} and bank {e.Bank:F1}");
            mouse=InputSystem.AddDevice<Mouse>();
            float heading=e.Attitude.x;
            InputSystem.QueueStateEvent(mouse,new MouseState{delta=new Vector2(45,0)});
            InputSystem.Update();
            yield return null;
            float step=Mathf.Abs(Mathf.DeltaAngle(heading,e.Attitude.x));
            InputSystem.QueueStateEvent(mouse,new MouseState());
            InputSystem.Update();
            yield return new WaitForSeconds(.65f);
            Check(Mathf.DeltaAngle(heading,e.Attitude.x)>step+.05f,"mouse input builds turn rate without an instant turn");
            InputSystem.RemoveDevice(mouse);
            float yaw=e.Attitude.x;
            Press(Key.RightArrow);
            yield return new WaitForSeconds(.45f);
            Press();
            Check(Mathf.DeltaAngle(yaw,e.Attitude.x)>0,"right arrow yaws right");
            foreach(var key in new[]{Key.E,Key.Q})
            {
                float level=e.Bank;
                float sign=key==Key.E?-1:1;
                float Firing() => sign*(exhaust.StarboardDrive-exhaust.PortDrive);
                Press(key);
                yield return new WaitForSeconds(.10f);
                Check(sign*e.RollTorque>0 && Firing()>0,$"{key} fires the correct roll bank");
                yield return new WaitForSeconds(1.55f);
                float roll=sign*Mathf.DeltaAngle(level,e.Bank);
                Check(e.Seat==Expedition.Station.Helm && Firing()>0 && roll>25,
                    $"held {key} rolls {roll:F1} degrees with sustained thrust");
                Press();
                yield return new WaitForSeconds(.12f);
                Check(Firing()<0 && sign*e.RollTorque<0,$"releasing {key} fires the opposite bank to arrest the roll");
                yield return new WaitForSeconds(.95f);
            }

            var damage=e.damage;
            var skin=damage.skin.transform.Find("Hull").GetComponent<MeshFilter>();
            var original=ShipDetail.PhysicalMesh(skin);
            float pressure=damage.Pressure;
            damage.Contact(Vector3.zero,Vector3.up,float.NaN,1);
            damage.Contact(Vector3.zero,Vector3.up,1.9f,2);
            Check(damage.LegsIntact==4 && damage.CanSeal && ShipDetail.PhysicalMesh(skin)==original,"invalid and low speed contacts ignored");
            CheckGlazing(damage);
            damage.Contact(new Vector3(0,.74f,6.8f),Vector3.back,11,0);
            var crashSound=Resources.Load<AudioClip>("Flight/Crash");
            Check(Array.Exists(e.sounds.GetComponentsInChildren<AudioSource>(),v=>v.clip==crashSound),
                "a hard nose impact uses the structural crash recording");
            Check(damage.CanSeal && damage.Integrity<100 && ShipDetail.PhysicalMesh(skin)!=original && GlassMatches(damage),
                "a lower nose strike leaves a dent without opening metal or glass");
            yield return new WaitForSeconds(.5f);
            Check(damage.Pressure>=pressure-.01f,"a closed dent retains cabin pressure");
            damage.Contact(new Vector3(1.949f,1.425f,-.825f),Vector3.left,14,0);
            Check(!damage.CanSeal && GlassMatches(damage,Pane.Observation,true),
                "a direct strike opens the observation pane without rupturing the windscreen");
            yield return new WaitForSeconds(.8f);
            Check(pressure>80 && damage.Pressure<pressure,$"breach vents cabin from {pressure:F2} to {damage.Pressure:F2} kPa");
            Check(damage.LeakCount==1 && damage.Leaks[0].Pane==Pane.Observation && damage.LeakGain>.1f &&
                damage.vent.spatialBlend==1 && Vector3.Distance(damage.vent.transform.position,damage.LeakPoint)<.01f &&
                Mathf.Abs(damage.vent.volume-damage.LeakGain*e.Settings.cabin)<.05f,
                "vent audio follows the open pane and pressure differential in vacuum");
            CheckSuitSupply(e);
            yield return Tap(Key.F);
            yield return new WaitForSeconds(.65f);
            gaze=InputSystem.AddDevice<Mouse>();
            yield return LookFrom(aisle,hatchCenter);
            Check(e.OnSuit && e.Prompt.Contains("Open the hatch") && !damage.CanPatch && !e.Prompt.Contains("Brace frame"),
                $"a broken pane alone offers no frame brace on suit air in orbit, '{e.Prompt}'");
            yield return Tap(Key.Tab);
            double oxygen=e.SuitSeconds+e.Pack.Reserve;
            // Inventory handles the digit before life support spends this frame's air.
            Press(Key.Digit1);
            yield return null;
            Press();
            float breathed=e.Calm(Time.deltaTime)*(1+e.SuitLoad);
            Check(e.Pack.Open && Mathf.Abs(e.SuitSeconds+breathed-600)<.001f && e.Pack.Reserve is >0 and <600 &&
                Math.Abs(e.SuitSeconds+e.Pack.Reserve+breathed-oxygen)<.001,
                $"partial top-up conserves suit and stored oxygen, {e.Pack.Reserve:F1} seconds left in inventory");
            yield return null;
            yield return Tap(Key.Tab);
            Check(!e.Pack.Open && !e.Paused,"Tab closes inventory without opening pause");
            e.LifeSupport(3);
            yield return Tap(Key.F);
            InputSystem.RemoveDevice(gaze);
            Check(!damage.CanSeal && damage.GlassOpen && damage.Mouths.Count==1,
                "F at the hatch leaves the broken pane open for foam");
            var mouth=damage.Mouths[0];
            foreach(var cell in mouth.Cells) damage.Fill(mouth.Hole.Point+cell,mouth.Need);
            damage.Restitch();
            Check(damage.Integrity is >0 and <100 && damage.CanSeal && !damage.GlassOpen &&
                damage.GlassCracked(Pane.Observation) && ShipDetail.PhysicalMesh(skin)!=original,
                "foam seals the cabin without erasing wear, dents or cracked glass");
            damage.Service();
            Check(damage.Integrity==100 && ShipDetail.PhysicalMesh(skin)==original &&
                !damage.GlassCracked(Pane.Observation),"full service restores the pressure hull");
            CheckSuitRefill(e);
            Station(e,Expedition.Station.Helm);
            damage.Contact(new Vector3(1.8f,1,-3.32f),Vector3.left,11,0);
            Check(damage.CanSeal,"a dent in the middle of the hatch spares its gasket");
            damage.Contact(new Vector3(1.98f,1,-2.76f),Vector3.left,17,0);
            damage.Contact(new Vector3(1.98f,1,-2.76f),Vector3.left,17,0);
            Check(!damage.CanSeal && damage.LeakCount==1 && damage.Leaks[0].Hatch &&
                damage.Fault.ToLowerInvariant().Contains("gasket"),"repeated impacts on the hatch gasket leave a single leak");
            damage.Service();

            // The helm screen is about the world below. It offers no other
            // world, and only shows and drops one picked on the map.
            string Offers()
            {
                var mfd=e.avionics.transform.Find("MFD 0");
                var eye=e.eyes.transform.position;
                string found="";
                for(float y=-.140f;y<.141f;y+=.010f)
                for(float x=-.230f;x<.231f;x+=.010f)
                {
                    string hint=e.avionics.PointAt(eye,(mfd.TransformPoint(x,y,0)-eye).normalized,false,false);
                    for(int world=0;world<OceanWorld.WorldCount;world++)
                        if(hint?.Contains(OceanWorld.Name(world))==true && !found.Contains(hint)) found+=hint+";";
                }
                return found;
            }
            Check(!e.Route.DestinationSet && e.Route.TargetWorld==OceanWorld.World && Offers()=="",
                "climbing to orbit chooses no destination");
            e.Map.SetCourse(e,1);
            Check(e.Route.DestinationSet && e.Route.TargetWorld==1 && Offers()=="Drop the course to OCHRE;",
                $"in orbit the navigation screen shows the world picked on the map and nothing else to select, {Offers()}");
            Check(NavTab(.199f,-.130f)=="Drop the course to OCHRE" && !e.Route.DestinationSet &&
                e.Route.TargetWorld==OceanWorld.World,"DROP on the navigation screen returns to the world below");
            yield return null;
            Check(Offers()=="" && !e.Route.Clear && !e.Route.Aligned && e.pointer.DestinationTag.width==0,
                "without a destination neither the screen nor the windscreen names another world");
            CheckPanel(e,"orbit without a destination");
            yield return Tap(Key.J);
            Check(!e.Route.Active && !e.Route.Assisting && e.Message.Contains("CLICK A WORLD") && e.Message.Length<=35,
                "J asks for a destination, "+e.Message);
            foreach(int destination in new[]{2,3,1})
            {
                e.Map.SetCourse(e,destination);
                Check(e.Route.DestinationSet && e.Route.TargetWorld==destination && !e.Route.Active && !e.Route.Assisting &&
                    Offers()==$"Drop the course to {OceanWorld.Name(destination)};",
                    $"the map sets course for {OceanWorld.Name(destination)} without starting a transfer");
                Check(!e.Message.Contains("CLICK A WORLD"),"a chosen world takes the request away");
            }
            yield return null;
            CheckPanel(e,"orbit with a destination");
            if(!e.Route.Clear)
            {
                // This session may start on the far side. Put the separate
                // pointing fixture on the near side after testing ascent.
                var radial=Unity.Mathematics.math.normalize(BinarySystem.Separation(0,1,BinarySystem.Time));
                PlaceInOrbit(new Orbit(Math.Atan2(radial.z,radial.y),Math.Asin(radial.x),0));
                yield return null;
            }
            Check(e.Route.Clear && OceanWorld.World==0,"Ochre is in sight for the transfer controls");
            var chartPose=Quaternion.LookRotation(e.Route.Target)*Quaternion.Euler(0,55,0);
            e.StopTurn(chartPose);
            yield return Tap(Key.M);
            Check(e.Map.Open && !e.Route.Aligned && e.Route.Clear &&
                e.Map.SelectedWorld==e.Route.TargetWorld,"system map starts with a clear off-axis target");
            var chartMouse=InputSystem.AddDevice<Mouse>();
            var chartCommand=new MouseState {position=e.Map.JumpButton.center};
            InputSystem.QueueStateEvent(chartMouse,chartCommand.WithButton(MouseButton.Left));
            InputSystem.Update();
            yield return null;
            InputSystem.QueueStateEvent(chartMouse,chartCommand);
            InputSystem.Update();
            yield return null;
            Check(e.Map.Open && e.Route.Assisting && !e.Route.Active,
                "system map keeps alignment engaged while it owns the pointer");
            yield return Tap(Key.Escape);
            Check(!e.Map.Open && e.Route.Assisting,"closing chart keeps warp guidance");
            yield return Tap(Key.J);
            Check(!e.Route.Assisting && !e.Route.Active,"J cancels chart guidance");
            InputSystem.RemoveDevice(chartMouse);

            // Offset in the sightline's frame. World yaw leaves a target
            // directly above the ship aligned with the nose.
            e.StopTurn(Quaternion.LookRotation(e.Route.Target)*Quaternion.Euler(0,25,0));
            yield return Tap(Key.J);
            Check(e.Route.Assisting && !e.Route.Aligned && !e.Route.Active,"J acquires a target off the nose");
            yield return Cruise("J aligns and begins warp",()=>e.Route.Active,12);
            yield return Cruise("outbound crossing reaches deep space",()=>e.Route.Progress>.10f,16);
            var tunnel=e.weather.GetComponent<WarpField>();
            Check(tunnel && tunnel.Intensity>.25f && Mathf.Abs(tunnel.Axis.magnitude-1)<.01f,
                "powered warp produces a directional field");
            var dropPoint=e.Route.BarycentricPosition;
            double dropEpoch=e.Path.Epoch, dropSpeed=e.Path.Speed;
            var lane=e.Path.PlanetFrame(e.Route.Course);
            yield return Tap(Key.J);
            // Allow only ordinary coasting during the key press and release.
            double coast=(e.Path.Epoch-dropEpoch)*(Unity.Mathematics.math.length(e.Path.BarycentricVelocity)+10);
            double dropDrift=Unity.Mathematics.math.distance(dropPoint,e.Path.BarycentricPosition);
            Check(!e.Route.Active && !e.Route.Assisting && e.Route.InTransitSpace && e.InOrbit && e.Warp==1 &&
                e.EngineOn && Math.Abs(e.Path.Speed-dropSpeed)<1 && dropDrift<=coast+.1 &&
                Vector3.Dot(lane,e.Path.PlanetFrame(e.Rotation*Vector3.forward))>.999f,
                $"J drops into free flight on course at {e.Path.Speed:F1} m/s, drift {dropDrift:F2} m for {coast:F2} m of coasting");
            Check(tunnel.Intensity==0 && tunnel.Axis==Vector3.zero &&
                e.Route.CanSelect(0) && e.Route.CanSelect(1) && e.Route.DestinationSet && e.Route.TargetWorld==1,
                "dropping warp clears the field, retaining Ochre and allowing either endpoint");
            yield return new WaitForSeconds(.85f);
            Check(Routed(audio.warpEnd) && !Routed(audio.warpLoop,true),
                "manual disengagement plays the exit cue and fades the warp loop");

            e.StopTurn(Quaternion.LookRotation(e.Route.Target)*Quaternion.Euler(0,18,0));
            yield return null;
            yield return Tap(Key.J);
            Check(e.Route.Assisting && !e.Route.Active,"J starts a new alignment from interplanetary space");
            yield return Cruise("J re-engages outbound warp",()=>e.Route.Active,12);
            yield return new WaitForSeconds(1);
            Check(e.Route.Active && e.Route.Progress>0 && tunnel.Intensity>.25f &&
                Vector3.Dot(lane,e.Path.PlanetFrame(e.Route.Course))>.99f,
                "re-engaged warp makes forward progress toward Ochre");
            yield return Tap(Key.J);
            Check(!e.Route.Active && e.Route.InTransitSpace && tunnel.Intensity==0 && tunnel.Axis==Vector3.zero,
                "J exits a second crossing without engaging a return leg");

            e.StopTurn(Quaternion.LookRotation(e.Route.Target));
            yield return null;
            mouse=InputSystem.AddDevice<Mouse>();
            InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Left));
            InputSystem.Update();
            yield return null;
            Check(e.pointer.Selected && e.pointer.Free && !e.Route.Active,"center click selects Ochre without Option");
            InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(MouseButton.Right));
            InputSystem.Update();
            yield return null;
            Check(!e.pointer.Selected && !e.pointer.Free && !e.Route.Assisting,"right click dismisses the destination");
            InputSystem.RemoveDevice(mouse);
            e.StopTurn(Quaternion.LookRotation(e.Route.Target)*Quaternion.Euler(0,12,0));
            yield return null;
            yield return ClickWarp(e);
            yield return Cruise("assisted alignment and jump",()=>e.Route.Active,12);
            float dialled=e.Limiter;
            yield return Tap(Key.I);
            yield return Tap(Key.C);
            yield return Tap(Key.T);
            Check(e.Route.Active && e.EngineOn && e.Limiter==dialled && !e.Cruising && e.Warp==1,"warp locks cutoff, time acceleration and descent");
            // The loop waits for the scheduled entry cue to start on the audio clock.
            for(float until=Time.realtimeSinceStartup+2; !Routed(audio.warpLoop,true) && Time.realtimeSinceStartup<until;)
                yield return null;
            Check(Routed(audio.warpStart) && Routed(audio.warpLoop,true),"warp entry and sustained drive have independent voices");
            yield return new WaitForSeconds(.55f);
            Check(exhaust.ChamberDrive>idleGlow+.08f && Shader.GetGlobalVector("_Exhaust").w>idleGlow+.08f &&
                !e.avionics.WorldSurvey && Survey()==null && Life()==null && !detector.Operating,
                "warp brightens the engine chambers and locks both survey tabs");
            CheckPanel(e,"warp");
            yield return Tap(Key.F);
            yield return Cruise("warp to Ochre",()=>!e.Route.Active,70);
            Check(OceanWorld.World==1 && e.InOrbit && e.Path.World==1 && e.Path.OrbitSafe &&
                Mathf.Abs(e.Altitude-ProximityFlight.OrbitHeight)<10 && e.Seat==Expedition.Station.Walking,
                "warp reaches stable orbit around Ochre with the pilot away from the controls");
            Check(!e.Route.DestinationSet && e.Route.TargetWorld==1 && e.Route.Origin=="OCHRE",
                "arrival makes Ochre the world on the screen and chooses no way back");
            Station(e,Expedition.Station.Helm);
            yield return Tap(Key.I);
            yield return new WaitForSeconds(2.25f);
            Check(Routed(audio.warpEnd) && !Routed(audio.warpLoop,true),"warp arrival cuts the sustained loop and triggers arrival cue");
            double Energy() => .5*e.Path.Speed*e.Path.Speed-BinarySystem.Mu(1)/(OceanWorld.RadiusOf(1)+e.Path.Altitude);
            double energy=Energy();
            double phase=e.SurfaceAngle;
            double epoch=e.Path.Epoch;
            var startPosition=e.Path.RelativePosition;
            var startTide=BinarySystem.Tide(1,startPosition,epoch);
            yield return Tap(Key.T);
            Check(e.Warp==30,"safe coasting orbit accepts time acceleration");
            yield return new WaitForSeconds(.85f);
            yield return Tap(Key.T);
            Check(e.Warp==1 && !e.EngineOn && e.Path.Epoch-epoch is >.5 and <6 && Math.Abs(e.SurfaceAngle-phase)>.01,
                $"a fast coast carries the ship round {e.SurfaceAngle-phase:F4} rad in {e.Path.Epoch-epoch:F3} world seconds, warp {e.Warp}, engine on {e.EngineOn}");
            // Over this short arc, integrate the other bodies' pull relative to Ochre along the ship's displacement.
            var endTide=BinarySystem.Tide(1,e.Path.RelativePosition,e.Path.Epoch);
            double tidalWork=Unity.Mathematics.math.dot((startTide+endTide)*.5,e.Path.RelativePosition-startPosition);
            double deltaEnergy=Energy()-energy;
            Check(Math.Abs(deltaEnergy-tidalWork)<.1,
                $"fast coast energy change {deltaEnergy:F3} J/kg matches tidal work {tidalWork:F3} J/kg");
            CheckPanel(e,"orbital coast");
            yield return Tap(Key.I);
            yield return new WaitForSeconds(DriveResponse.StartSeconds+.2f);

            // Fix the starting longitude so both flights have a reproducible landing
            // site. The pilot still has to fly from orbit through touchdown.
            void PlaceInOrbit(Orbit path)
            {
                typeof(Expedition).GetProperty("Path").SetValue(e,path);
                typeof(Expedition).GetProperty("InOrbit").SetValue(e,true);
                e.StopTurn(Quaternion.identity);
            }
            IEnumerator Dive(bool expectScore)
            {
                // 400 m short of the first meridian the dive ends on level ground.
                PlaceInOrbit(new Orbit(-400/OceanWorld.Radius));
                var heat=e.weather.GetComponent<EntryHeat>();
                Check(heat && EntryHeat.Heating(4000,0)==0 && EntryHeat.Heating(500,1)==0 &&
                    EntryHeat.Heating(4000,.02f)>.5f,"entry heating requires speed and air");
                e.StopTurn(Quaternion.Euler(90,0,0));
                e.SetLimiter(1);
                Press(Key.W);
                float start=Time.time;
                float limit=Time.maximumDeltaTime;
                Time.maximumDeltaTime=.10f;
                Time.timeScale=8;
                float glow=0, flux=0;
                // The flight computer no longer commands a retroburn for
                // the pilot. Use H before crossing the braking envelope.
                const float brakeAt=3000;
                while((e.InOrbit || e.Local.Clearance>brakeAt) && !e.Lost && Time.time-start<61)
                {
                    yield return null;
                    glow=Mathf.Max(glow,heat.Glow);
                    flux=Mathf.Max(flux,heat.Flux);
                }
                Time.timeScale=1;
                Time.maximumDeltaTime=limit;
                Press();
                float elapsed=Time.time-start;
                Check(!e.InOrbit && e.Hovering && e.Local.Clearance<=brakeAt && elapsed<=60 &&
                    e.VerticalSpeed< -700,
                    $"{e.Route.Origin} W held nose-down from 145 km to {e.Local.Clearance:F1} m clearance in {elapsed:F2} s");
                Check(flux>.1f && glow>.1f && heat.Wear>0,
                    $"entry peak flux {flux:P0}, glow {glow:P0}, lasting heat shield wear {heat.Wear:P0}");
                // MusicDirector gives Entry ten minutes of rest after the first dive.
                bool scored=Routed(Resources.Load<AudioClip>("Flight/Entry"));
                Check(scored==expectScore,expectScore ? "atmospheric entry routes a dedicated one-shot" :
                    "the return dive respects the entry score cooldown");
                yield return Tap(Key.H);
                yield return Tap(Key.R);
                // Keep the attitude controller at real time for the final
                // flare. Fast-forward can turn one slow frame into a full turn.
                yield return Cruise("brake and level before landing",()=>e.PilotSpeed<1 && !e.Leveling,12,1);
                Check(e.Holding && e.Local.Clearance>150 && e.Local.Clearance<brakeAt &&
                    Vector3.Dot(e.Rotation*Vector3.up,e.Local.HoldNormal)>.95f &&
                    heat.Flux==0 && heat.Glow<glow && heat.Wear>0,
                    $"H and R stopped descent with {e.Local.Clearance:F1} m remaining, shield cooling");
                Press(Key.C);
                yield return Cruise("controlled descent to deployment height",()=>e.Local.Clearance<80,90);
                Press();
                yield return Tap(Key.H);
                yield return Cruise("hold for gear",()=>e.PilotSpeed<1,5,1);
            }
            yield return Dive(expectScore:true);
            Check(!e.GearDown && !e.GearTooFast && !e.GearBlocked,"slowing over the landing site unlocks manual deployment");
            yield return Tap(Key.L);
            yield return new WaitForSeconds(1.6f);
            Press(Key.C);
            yield return Cruise("manual Ochre landing",()=>!e.Hovering,40);
            Press();
            Check(!e.Afloat && e.GearDown && e.damage.CanSeal && e.damage.LegsIntact==4 &&
                OceanWorld.TryFloor(e.Local.Latitude*OceanWorld.Radius,e.Local.Longitude*OceanWorld.Radius,out _) && e.Altitude>0,
                $"Ochre landing on streamed terrain without Vesper scenery at {e.Local.Position}");
            yield return Tap(Key.V);
            Check(e.Exterior,"V observes the parked vessel on Ochre");
            yield return CheckLandingFeet(e);
            yield return Tap(Key.V);
            CheckSeaFloor(e);
            yield return CheckFullLift(e,false);
            yield return Tap(Key.L);
            e.SetLimiter(1);
            Press(Key.Space);
            yield return Cruise("ascent from Ochre",()=>e.InOrbit,90);
            Press();

            // An orbit over the far side has a real, predictable wait to clear the limb.
            PlaceInOrbit(new Orbit(1.25,.25));
            e.Map.SetCourse(e,0);
            yield return null;
            Check(!e.Route.Clear && e.Route.CanWait && e.Route.WaitSeconds>0,
                $"far side departure blocked for {e.Route.WaitSeconds:F0} s");
            yield return ClickWarp(e,true);
            yield return Tap(Key.J);
            Check(!e.Route.Assisting && !e.Route.Active && e.Warp==1,"cancelling assisted departure restores real time");
            yield return ClickWarp(e,true);
            yield return Cruise("automatic return departure after clearing horizon",()=>e.Route.Active,240);
            yield return Cruise("warp back to Vesper",()=>!e.Route.Active,70);
            Check(OceanWorld.World==0 && e.InOrbit && e.Path.OrbitSafe,"returned to Vesper");
            yield return Dive(expectScore:false);
            Press(Key.C);
            yield return Cruise("manual splashdown",()=>e.Afloat,45);
            Press();
            Check(e.weather.sea.gameObject.activeInHierarchy && !e.InOrbit && !e.GearDown,"afloat with skids stowed");
            yield return Tap(Key.B);
            Check(e.steps.Stowed && !e.steps.CanOpen,"ramp remains stowed at sea");
            yield return CheckSplashHorizon(e);
            yield return CheckSwell(e);
            CheckSeaFloor(e);
            var seam=OceanWorld.Point(.14,System.Math.PI)-OceanWorld.Point(.14,-System.Math.PI);
            Check(seam.magnitude<.001f,"sphere joins across the antimeridian");
            yield return Tap(Key.F);
            Check(e.Seat==Expedition.Station.Walking && e.ChangingSeat,"F starts standing animation");
            yield return new WaitForSeconds(.45f);
            Check(!e.ChangingSeat && e.suit.gameObject.activeSelf,"stand completes and walking body returns");
            Check(e.transform.position.x>.7f,"F alone takes the starboard exit");
            yield return RoundSeat(e);
            Press(Key.W);
            yield return new WaitForSeconds(1.55f);
            Press();
            yield return null;
            Check(e.transform.position.z<-.9f,"walk on water "+e.transform.position);
            Station(e, Expedition.Station.Window);
            yield return Tap(Key.E);
            Check(e.Seat==Expedition.Station.Walking,"E leaves window seat");
            Station(e, Expedition.Station.Window);
            yield return Tap(Key.S);
            Check(e.Seat==Expedition.Station.Walking,"movement releases seat on water");

            Station(e, Expedition.Station.Helm);
            yield return CheckWash(e);
            // Leave the last fraction of a second to the real flight loop so
            // the same frame that empties the pack must cut the systems out.
            Check(e.EngineOn && e.Power.Live && e.systems.IsOn("Ventilation"),"powered before depletion");
            float reserve=e.SuitSeconds;
            e.Power.Tick(e.Power.HoursLeft*3600-.001,e.PowerDraw,false,0,0);
            yield return new WaitForSeconds(.25f);
            Check(!e.Power.Live && !e.EngineOn && e.SpeedCap==0 && e.PowerDraw==0 && !e.systems.IsOn("Ventilation")
                && !e.weather.readingLight.enabled,"depletion cuts engines, lights and ventilation");
            Check(e.CabinOxygen<100 && !e.OnSuit && e.SuitSeconds==reserve,
                "a sealed, unpowered cabin spends its own oxygen before drawing from the suit");
            yield return Tap(Key.I);
            Check(!e.EngineOn && !e.Power.Live,"empty pack blocks restart");
            // An open bulkhead shares the engine room's air and adds a minute.
            if(e.Bay.Door.Open) e.Bay.Door.Toggle();
            e.Bay.Door.Tick(1);
            Check(e.Bay.Door.Aperture==0,"the bulkhead shuts without power");
            int cabinSeconds=0;
            while(!e.OnSuit && cabinSeconds<1500)
            {
                e.LifeSupport(1);
                cabinSeconds++;
            }
            Check(e.OnSuit && !e.Lost && cabinSeconds is >=590 and <=601 && e.SuitSeconds>598,
                $"unpowered cabin lasts {cabinSeconds}s before switching to the independent suit bottle, {Air(e)}");
            for(int i=0;i<590;i++) e.LifeSupport(1);
            Check(!e.Lost && e.OnSuit && e.SuitSeconds is >7 and <=10,
                $"crew alive with {e.SuitSeconds:F1}s of emergency oxygen left");
            double spare=e.Pack.Reserve;
            e.LifeSupport(11);
            Check(!e.Lost && spare>0 && e.Pack.Reserve==0 && Math.Abs(e.SuitSeconds-spare)<.001,
                $"spare air opens by itself at the last breath and gives its {spare:F0} seconds");
            for(int i=0;i<600 && e.SuitSeconds>2;i++) e.LifeSupport(1);
            Check(!e.Lost,"crew alive on spare air");
            e.LifeSupport(3);
            Check(e.Fainting && !e.Lost && e.SuitSeconds==0 && !e.damage.Debris,
                "exhausting all three oxygen supplies makes the pilot faint with the vessel intact");
            for(float elapsed=0;e.Fainting && elapsed<3;elapsed+=Time.deltaTime) yield return null;
            Check(!e.Fainting && !e.Lost && !e.Outside && e.Seat==Expedition.Station.Walking &&
                e.Air>=50 && e.Pack.Reserve==0 && !e.damage.Debris,
                "the pilot wakes aboard with emergency suit air and an empty spare");
            yield return Tap(Key.Escape);
            Check(!e.Lost && e.Paused,"Escape pauses the flight after recovery");
            yield return Tap(Key.Escape);
            Check(!e.Lost && !e.Paused,"Back resumes the flight after recovery");

            ReloadFor(e,Wildlife);
        }

        static void ReloadFor(Expedition e,Func<Expedition,IEnumerator> replay)
        {
            void Loaded(Scene scene,LoadSceneMode mode)
            {
                SceneManager.sceneLoaded-=Loaded;
                var game=Object.FindAnyObjectByType<Expedition>();
                game.StartCoroutine(replay(game));
            }
            SceneManager.sceneLoaded+=Loaded;
            SceneManager.LoadScene(e.gameObject.scene.buildIndex);
        }

        static IEnumerator Wildlife(Expedition e)
        {
            // Replaying on the crash site inherits consumed forage, casualties
            // and elapsed growth time. Start the pursuit from a fresh landing.
            Time.captureDeltaTime=1f/60;
            yield return new WaitForSeconds(.25f);
            Station(e,Expedition.Station.Helm);
            yield return new WaitForSeconds(1);
            CheckFauna(e);

            // The editor can retain the legacy six-element globals across reloads.
            // Both aft lift jets must still be visible in the replacement arrays.
            Shader.SetGlobalVectorArray("_JetMouth",new Vector4[6]);
            Shader.SetGlobalVectorArray("_JetDirection",new Vector4[6]);
            ReloadFor(e,Collision);
        }

        static void CheckTerrainWarning(Expedition e)
        {
            var warning=e.Warning;
            var caution=Resources.Load<AudioClip>("Warnings/Terrain");
            var urgent=Resources.Load<AudioClip>("Warnings/PullUp");
            Check(caution && urgent && caution!=urgent && caution.samples>0 && urgent.samples>0,
                "terrain caution and pull-up warning have distinct recordings");
            warning.Voice.Stop();
            e.StopTurn(Quaternion.identity);
            void Forecast(float height,float speed,float dt)
            {
                height+=LandingSite.Current.Deck;
                e.Local.ManualEntry(LandingSite.Current.Latitude,LandingSite.Current.Longitude,height,Vector3.up*speed);
                e.weather.Simulate(e,1f/60);
                e.weather.GetComponent<FloraField>().Refresh(true);
                warning.Tick(dt);
                Check(Mathf.Approximately(e.Local.Position.y,height) && Mathf.Approximately(e.VerticalSpeed,speed),
                    "predicting ground contact leaves the live trajectory untouched");
            }
            // Sample the physical header geometry, even when it is on a different tab.
            int Annunciator()
            {
                typeof(Avionics).GetMethod("Draw",System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(e.avionics,null);
                var panel=e.avionics.transform.Find("MFD 0").GetComponent<MeshFilter>().sharedMesh;
                var vertices=panel.vertices;
                var colors=panel.colors;
                for(int i=0;i<vertices.Length;i++)
                    if(vertices[i].x>.105f && vertices[i].y>.138f && colors[i].r>.8f)
                        return colors[i].g<.25f?2:1;
                return 0;
            }
            Check(!e.EngineOn,"forecasting terrain on an unpowered approach");
            Forecast(800,20,9);
            Check(warning.Text=="" && warning.Seconds==0,"climbing away from terrain clears the alert");
            Forecast(100,-20,.2f);
            Check(warning.Text=="TERRAIN" && !warning.Urgent && warning.Seconds is >3 and <6 &&
                warning.Voice.clip==caution && warning.Voice.volume>0,
                $"ballistic approach gives {warning.Text}, impact in {warning.Seconds:F2}s");
            Check(Annunciator()==1,"amber terrain caution reaches the navigation glass");
            Forecast(15,-20,.2f);
            Check(warning.Text=="PULL UP" && warning.Urgent && warning.Seconds is >0 and <1.6f &&
                warning.Voice.clip==urgent && warning.Voice.volume>0,
                $"imminent collision escalates to {warning.Text} after a caution, impact in {warning.Seconds:F2}s");
            Check(Annunciator()==2,"warning and nav header escalate in the same forecast");
            int announced=warning.Calls;
            Forecast(15,-20,4);
            Forecast(100,-20,.2f);
            Forecast(15,-20,.2f);
            Check(warning.Urgent && warning.Calls==announced,
                "one pull-up call for a sustained threat even when urgency flickers");
            Forecast(800,20,.2f);
            Check(!warning.Urgent && warning.Text=="" && !warning.Voice.isPlaying,
                "recovery clears the warning and stops its audio");
            Check(Annunciator()==0 && !warning.Water && warning.Contact==Vector2.zero,
                "climbout clears the nav alert and impact marker");
        }

        static IEnumerator CheckOverturnedExit(Expedition e)
        {
            // Stage a motionless wreck on the two dorsal supports. The mountain
            // replay covers the impact and settling independently of egress.
            AtLandingSite(e,2.154f);
            e.StopTurn(Quaternion.Euler(0,0,180));
            typeof(ProximityFlight).GetProperty("HullRest").SetValue(e.Local,true);
            typeof(ProximityFlight).GetProperty("Active").SetValue(e.Local,false);
            e.weather.Simulate(e,1f/60);
            Physics.SyncTransforms();
            yield return new WaitForSeconds(1.9f);
            Check(e.steps.Overturned && e.steps.CanOpen && !e.steps.Ready,
                "capsized wreck parks the ramp clear of the hatch");
            CheckRampProtection(e);
            yield return Tap(Key.F);
            yield return new WaitForSeconds(.6f);
            Check(e.Seat==Expedition.Station.Walking && e.Feet.GravityWalk && e.Feet.Grounded &&
                e.transform.position.y>2 && Vector3.Dot(e.Rotation*e.transform.up,Vector3.up)>.99f,
                $"pilot stands on the overhead under local gravity at {e.transform.position}");
            Press(Key.W);
            float stop=Time.time+4;
            while(e.transform.position.z> -3.31f && Time.time<stop) yield return null;
            Press();
            var mouse=InputSystem.AddDevice<Mouse>();
            InputSystem.QueueStateEvent(mouse,new MouseState{delta=Vector2.right*(90/e.Settings.look)});
            InputSystem.Update();
            yield return null;
            InputSystem.QueueStateEvent(mouse,new MouseState());
            InputSystem.Update();
            yield return null;
            InputSystem.RemoveDevice(mouse);
            Check(e.Prompt.Contains("Open hatch"),$"walk to the overturned hatch at {e.transform.position}, facing {e.transform.forward}");
            yield return Tap(Key.E);
            yield return new WaitForSeconds(1.4f);
            Check(e.DoorOpen && !e.seal.enabled,"open the overhead exit from inside the wreck");
            bool closesBehind=e.ClosesBehind(ShipAir.Control.Hatch);
            if(!closesBehind) yield return Tap(Key.F);
            Press(Key.W);
            stop=Time.time+3;
            while(e.transform.position.x<2.85f && Time.time<stop) yield return null;
            Press();
            yield return new WaitForSeconds(3.4f);
            Check(e.Outside && e.Feet.Grounded && !e.OnSuit && e.transform.position.x>2.65f,
                $"escape the overturned ship onto solid ground at {e.transform.position}");
            Check(!e.DoorOpen && e.seal.enabled,"overturned hatch seals after crossing with Close behind me enabled");
            e.SetHabit(ShipAir.Control.Hatch,closesBehind);
            Station(e,Expedition.Station.Helm);
            e.StopTurn(Quaternion.identity);
        }

        static void CheckImpactSupport(Expedition e)
        {
            var sweep=new HullSweep();
            float deck=LandingSite.Current.Deck;
            AtLandingSite(e,4);
            foreach(int roll in new[]{0,90,180})
            {
                e.StopTurn(LandingSite.Current.Pose*Quaternion.Euler(0,0,roll));
                e.weather.Simulate(e,1f/60);
                Physics.SyncTransforms();
                Vector3 normal=Vector3.up;
                sweep.FitLandingPlane(e,e.Rotation,deck,ref normal);
                float contact=sweep.GroundContact(e,normal,deck,out var point,out var surface,out int section)-deck;
                float depth=-Vector3.Dot(e.Rotation*point,LandingSite.Current.Normal);
                float expected=roll==0 ? 0 : roll==90 ? 2.70f : 2.154f;
                Check(Mathf.Abs(contact-expected)<.06f && Mathf.Abs(depth-contact-1.096f)<.08f &&
                    surface.y>.99f && (roll==0 ? section is >=2 and <=5 : section==0),
                    $"roll {roll}° contacts pad at {point}, section {section}, floor {contact:F3} m, normal {surface}");
            }
            // A narrow crest can pass between all four shoes while striking
            // the middle of the keel. Keep the real pad below the fixture.
            AtLandingSite(e,0);
            e.StopTurn(Quaternion.identity);
            e.weather.Simulate(e,1f/60);
            var ridge=new GameObject("Ocean island");
            var mesh=new Mesh {
                vertices=new Vector3[]{new(-.55f,-1.096f,-2.55f),new(-.55f,-1.096f,-1.45f),
                    new(.55f,-1.096f,-1.45f),new(.55f,-1.096f,-2.55f),new(0,.25f,-2)},
                triangles=new[]{0,1,4,1,2,4,2,3,4,3,0,4}
            };
            try
            {
                ridge.AddComponent<MeshCollider>().sharedMesh=mesh;
                Physics.SyncTransforms();
                var up=Vector3.up;
                sweep.FitLandingPlane(e,e.Rotation,deck,ref up);
                float floor=sweep.GroundContact(e,up,deck,out var keel,out var face,out int part)-deck;
                Check(floor>.65f && part==0 && Mathf.Abs(keel.z+2)<.1f && face.y>0,
                    $"keel rests {floor:F2} m higher on the ridge between landing legs at {keel}");
            }
            finally
            {
                ridge.SetActive(false);
                Object.Destroy(ridge);
                Object.Destroy(mesh);
            }
        }

        static IEnumerator CheckBallisticContact(Expedition e)
        {
            // Offset the start so an angled impact hits the flat central pad.
            // One foot must load before the belly and impart angular momentum. Where two
            // load at once the hull hardly turns, so another pad has its turn.
            Quaternion pose;
            for(uint pad=3;;pad+=4)
            {
                var site=LandingSite.Find(SessionSeed^pad);
                LandingSite.Find(SessionSeed);
                e.Local.ManualEntry((site.East-5.35)/OceanWorld.Radius,(site.North-1.8)/OceanWorld.Radius,
                    site.Deck+10,new Vector3(12,-22,4));
                e.StopTurn(Quaternion.Euler(0,0,12));
                for(int i=0;i<30;i++) e.weather.Simulate(e,1f/60);
                e.weather.GetComponent<FloraField>().Refresh(true);
                Physics.SyncTransforms();
                if(!e.EngineOn) e.HelmAction("Engine");
                Check(e.EngineOn && e.GearDown && e.Hovering,"powered approach with extended landing gear");
                yield return Tap(Key.I);
                Check(!e.EngineOn && e.SpeedCap==0 && e.VerticalSpeed< -15,"cutting ignition leaves downward momentum");
                float start=Time.time;
                while(e.Local.ImpactCount==0 && !e.Lost && Time.time-start<1) yield return null;
                var velocity=e.Local.Velocity;
                var spin=e.Local.AngularVelocity;
                pose=e.Rotation;
                if(spin.magnitude<=.01f && e.Local.ImpactCount>0 && pad<120) { e.damage.Service(); continue; }
                Check(e.Local.ImpactCount>0 && e.Local.Active && e.damage.LegsIntact<4 && !e.Lost && !e.damage.Debris &&
                    new Vector2(velocity.x,velocity.z).magnitude>3 && spin.magnitude>.01f,
                    $"unpowered strike on {4-e.damage.LegsIntact} legs retains velocity {velocity} m/s and spin {spin} rad/s");
                break;
            }
            yield return new WaitForSeconds(.3f);
            float turn=Quaternion.Angle(pose,e.Rotation);
            Check(!e.EngineOn && !e.Lost && !e.damage.Debris && turn>1 && float.IsFinite(e.Local.Position.sqrMagnitude),
                $"crash rotates hull {turn:F1}° across {e.Local.ImpactCount} contacts with {e.damage.Integrity:F1}% integrity");
            e.damage.Service();
            e.StopTurn(Quaternion.identity);
        }

        static bool GlassMatches(HullDamage damage,Pane struck=Pane.None,bool open=false)
        {
            foreach(Pane pane in Enum.GetValues(typeof(Pane)))
            {
                if(pane==Pane.None) continue;
                if(damage.GlassCracked(pane)!=(pane==struck) ||
                    damage.GlassPunctured(pane)!=(open && pane==struck)) return false;
            }
            return damage.GlassOpen==open;
        }

        static void CheckGlazing(HullDamage damage)
        {
            var glazing=new (Pane id,Vector3 point,Vector3 inward)[]{
                (Pane.Windscreen,new(0,1.877f,5.04f),new(0,-.7f,-.7f)),
                (Pane.Port,new(-1.8065f,1.3245f,4.7664f),new(.92f,-.24f,-.3f)),
                (Pane.Starboard,new(1.8065f,1.3245f,4.7664f),new(-.92f,-.24f,-.3f)),
                (Pane.Observation,new(1.949f,1.425f,-.825f),Vector3.left)
            };
            var front=damage.skin.transform.Find("WindowFront").GetComponent<MeshFilter>();
            var side=damage.skin.transform.Find("WindowSide").GetComponent<MeshFilter>();
            // Cast through each actual sheet. Three independent panes share one
            // renderer, so a changed mesh alone cannot identify the broken one.
            var test=new GameObject("Pane probe"){layer=2}.AddComponent<MeshCollider>();
            bool GeometryMatches()
            {
                foreach(var (id,point,inward) in glazing)
                {
                    var glass=id==Pane.Observation ? side : front;
                    test.transform.SetParent(glass.transform,false);
                    test.sharedMesh=ShipDetail.PhysicalMesh(glass);
                    Physics.SyncTransforms();
                    var d=inward.normalized;
                    bool blocked=test.Raycast(new Ray(point-d*.09f,d),out _,.18f) ||
                        test.Raycast(new Ray(point+d*.09f,-d),out _,.18f);
                    bool intact=!damage.GlassPunctured(id);
                    if(blocked!=intact) return false;
                }
                return true;
            }
            try
            {
                Check(GlassMatches(damage) && GeometryMatches(),"all four glass surfaces cover their sightlines");
                foreach(var (id,point,inward) in glazing)
                {
                    damage.Contact(point,inward,4.9f,0);
                    Check(damage.CanSeal && GlassMatches(damage),$"{id} withstands a subthreshold 4.9 m/s strike");
                    damage.Contact(point,inward,5.5f,0);
                    Check(damage.CanSeal && GlassMatches(damage,id) && GeometryMatches(),
                        $"{id} cracks alone without opening the pressure vessel");
                    damage.Service();
                    damage.Contact(point,inward,11,0);
                    Check(damage.CanSeal && GlassMatches(damage,id) && GeometryMatches(),
                        $"{id} holds pressure under an 11 m/s impact");
                    damage.Service();
                    damage.Contact(point,inward,14,0);
                    Check(!damage.CanSeal && GlassMatches(damage,id,true) && GeometryMatches(),
                        $"only {id} has a physical opening at the impact");
                    damage.Service();
                    Check(GlassMatches(damage) && damage.CanSeal && GeometryMatches(),
                        $"repair closes {id} and clears its cracks");
                }
                foreach(var (_,point,inward) in glazing) damage.Contact(point,inward,14,0);
                Check(damage.LeakCount==glazing.Length && Array.TrueForAll(glazing,g=>damage.GlassPunctured(g.id)) && GeometryMatches(),
                    "successive impacts preserve physical holes in all four windows");
                damage.Service();
                Check(GlassMatches(damage) && GeometryMatches(),"service restores every pane after multiple breaches");
                foreach(var frame in new[]{new Vector3(1.5186f,1.7465f,4.8467f),new(0,2.525f,4.377f),new(1.949f,.86f,-.825f)})
                {
                    damage.Contact(frame,frame.z<0?Vector3.left:Vector3.back,11,0);
                    Check(damage.Integrity<100 && GlassMatches(damage),$"striking solid frame at {frame} spares the glazing");
                    damage.Service();
                }
            }
            finally
            {
                test.enabled=false;
                Object.Destroy(test.gameObject);
            }
        }

        static void CheckGlazingSweeps(Expedition e,HullSweep sweep,Transform rock)
        {
            var damage=e.damage;
            var skin=damage.skin.transform.Find("Hull").GetComponent<MeshFilter>();
            var original=ShipDetail.PhysicalMesh(skin);
            var size=rock.localScale;
            rock.localScale=Vector3.one*.2f;
            void Strike(Vector3 center,Vector3 motion,Pane pane)
            {
                // A separate approach resets angular velocity and the cooldown
                // that prevents one crumpling panel taking repeated blows.
                e.Local.ManualEntry(0,0,4550,Vector3.zero);
                rock.position=center;
                Physics.SyncTransforms();
                float rate=pane==Pane.None?6:12;
                var v=motion*rate;
                var travel=motion;
                sweep.Resolve(e,Quaternion.identity,ref v,ref travel,1/rate);
                Check(e.Local.ImpactCount==1 && travel.magnitude is >.4f and <1.8f && damage.Integrity<100,
                    $"narrow obstacle at {center} intercepts {motion} after {travel}");
                if(pane==Pane.None)
                    Check(damage.CanSeal && GlassMatches(damage) && ShipDetail.PhysicalMesh(skin)!=original && travel.x>.3f,
                        "oblique nose collision dents the metal and slides without glazing damage");
                else
                    Check(GlassMatches(damage,pane,true),
                        $"swept rock breaks only the {pane} glass");
                damage.Service();
            }
            Strike(new(0,.76f,8.15f),new(.4f,0,2),Pane.None);
            Strike(new(0,1.78f,6.52f),Vector3.forward*2,Pane.Windscreen);
            Strike(new(-3.05f,1.3245f,4.7664f),Vector3.left*2,Pane.Port);
            Strike(new(3.05f,1.3245f,4.7664f),Vector3.right*2,Pane.Starboard);
            Strike(new(3.25f,1.52f,-.82f),Vector3.right*2,Pane.Observation);
            rock.localScale=size;
        }

        static void CheckSuitSupply(Expedition e)
        {
            // Advance breathing only, so an extended leak does not change
            // the ship's trajectory or the time of an orbital intercept.
            for(int i=0;i<150 && !e.OnSuit;i++) e.LifeSupport(.1f);
            float bottle=e.SuitSeconds;
            Check(e.OnSuit && !e.Lost && e.CabinOxygen<75 && bottle>580,
                $"automatic suit supply takes over with {bottle:F1}s left at {e.CabinOxygen:F1}% cabin oxygen");
            for(int i=0;i<600;i++) e.LifeSupport(.1f);
            Check(e.OnSuit && !e.Lost && e.CabinOxygen<50 && e.Air is >80 and <95 &&
                Mathf.Abs(bottle-e.SuitSeconds-60)<.01f,
                $"one minute in the vented cabin consumes {bottle-e.SuitSeconds:F1} seconds of suit oxygen");
        }

        static void CheckSuitRefill(Expedition e)
        {
            var voices=e.sounds.GetComponentsInChildren<AudioSource>();
            var compressor=Resources.Load<AudioClip>("Flight/Compressor");
            var seated=Resources.Load<AudioClip>("Flight/Sealed");
            float reserve=e.SuitSeconds;
            e.LifeSupport(.1f);
            Check(e.OnSuit && e.SuitSeconds<reserve,"repair does not refill the bottle before the cabin is breathable");
            Check(compressor && Array.Exists(voices,v=>v.clip==compressor && v.loop && v.volume is >0 and <=.154f),
                "repressurizing an unbreathable cabin starts the compressor loop");
            for(int i=0;i<600 && e.SuitSeconds<=reserve;i++) e.LifeSupport(.1f);
            Check(!e.OnSuit && e.CabinOxygen>=80 && e.SuitSeconds>reserve && e.SuitSeconds<600,
                $"breathable cabin starts refilling the suit at {e.CabinOxygen:F1}% oxygen");
            for(int i=0;i<600;i++) e.LifeSupport(.1f);
            Check(e.SuitSeconds==600 && e.Air==100 && e.CabinOxygen==100 && !e.OnSuit && !e.Lost,
                "powered cabin replenishes both oxygen reserves without overfilling the suit");
            Check(seated && Array.Exists(voices,v=>v.clip==seated && !v.loop && v.volume>0) &&
                !Array.Exists(voices,v=>v.clip==compressor && v.volume>0),
                "return to breathable air fades out the compressor and seats the valve");
        }

        static IEnumerator CheckStructuralFailure(Expedition e)
        {
            var damage=e.damage;
            var skin=damage.skin.transform.Find("Hull").GetComponent<MeshFilter>();
            var original=ShipDetail.PhysicalMesh(skin);
            var shell=skin.GetComponent<Renderer>();
            var cabin=e.avionics.transform.Find("FlightDeck").GetComponent<Renderer>();
            bool Intact() => !damage.Debris && !e.Lost && shell.enabled && !shell.forceRenderingOff &&
                cabin.enabled && !cabin.forceRenderingOff;
            damage.Contact(new(3,1,-7.3f),Vector3.left,16,0);
            Check(damage.CanSeal && damage.Integrity<100 && Intact(),"a hit on the drive fairing spares the pressure liner");
            damage.Service();
            // A repair closes the leak, but the previous crash may have
            // already vented the cabin. Run the pump before the next hit.
            for(int i=0;i<400;i++) e.LifeSupport(.1f);
            Check(damage.Pressure>100 && e.CabinOxygen>99 && !e.OnSuit,
                "repaired pressure liner holds a breathable atmosphere");
            for(int i=0;i<3;i++) damage.Contact(new(-1,1,4),Vector3.back,29,0);
            Check(damage.Integrity==0 && damage.CanSeal && damage.LeakRate==0 && Intact(),
                "cumulative frame damage cannot vent a liner without a physical opening");
            var survey=damage.SurveySites();
            Check(damage.CanPatch && damage.FrameFailed && damage.PatchAction=="Brace frame" &&
                survey.Count>0 && survey[0].Label=="Structural frame failed" && survey[0].Critical &&
                Vector3.Distance(survey[0].Point,damage.LossPoint)<1.8f,
                "sealed failure reports its load bearing in O and requests a frame brace");
            damage.Patch();
            Check(!damage.CanPatch && damage.CanSeal && damage.Integrity==10 && damage.Fault=="" &&
                !damage.FrameFailed,"bracing the frame clears the drive lock independently of leaks");
            damage.Service();
            var point=new Vector3(0,.74f,6.8f);
            damage.Contact(point,Vector3.forward,34,0);
            Check(damage.CanSeal,"a strike directed away from the pressure liner cannot make an opening");
            damage.Service();
            damage.Contact(point,Vector3.back,34,0);
            Check(damage.Integrity is >50 and <60 && !damage.CanSeal && Intact() && damage.LeakCount==1 &&
                Vector3.Distance(damage.LeakPoint,point)<.65f && Vector3.Distance(damage.vent.transform.position,damage.LeakPoint)<.01f,
                $"34 m/s puncture vents at the point of impact with {damage.Integrity:F1}% of the hull intact");
            // The dent refines triangles locally. The authored vertices retain
            // their indices so a global collapse cannot pass as a local breach.
            var rest=original.vertices;
            var struck=ShipDetail.PhysicalMesh(skin).vertices;
            float radius=0,depth=0;
            var toShip=skin.transform.localToWorldMatrix;
            for(int i=0;i<rest.Length;i++)
            {
                if(rest[i]==struck[i]) continue;
                radius=Mathf.Max(radius,Vector3.Distance(point,toShip.MultiplyPoint3x4(rest[i])));
                depth=Mathf.Max(depth,toShip.MultiplyVector(struck[i]-rest[i]).magnitude);
            }
            Check(depth is >.005f and <.5f && radius<1.5f,
                $"puncture moves metal {depth:F3} m deep within {radius:F3} m of the contact");
            yield return Tap(Key.I);
            Check(e.EngineOn && e.SpeedCap>0,"drive remains available after a local puncture");
            float pressure=damage.Pressure;
            damage.Contact(point,Vector3.back,110,0);
            yield return new WaitForSeconds(.5f);
            float ambient=WorldAtmosphere.Pressure(OceanWorld.World,e.Altitude,e.weather.Airflow.Storm);
            Check(damage.Integrity==0 && damage.LossPoint==point && !damage.CanSeal &&
                damage.Pressure<pressure && damage.Pressure>=ambient-.1f && e.Air>0 && Intact(),
                $"structural failure vents {pressure-damage.Pressure:F1} kPa while crew and damaged vessel remain present");
            Check(!e.EngineOn && e.SpeedCap==0,"structural failure cuts propulsion");
            survey=damage.SurveySites();
            Check(damage.CanPatch && damage.FrameFailed && survey.Count>=2 &&
                survey[0].Label=="Structural frame failed" && survey[1].Label==damage.Leaks[0].Fault,
                "a ruptured frame and its pressure breach have independent survey markers");
            yield return Tap(Key.I);
            Check(!e.EngineOn && Intact(),"ruptured frame inhibits restart without killing the crew");
            for(int i=0;i<200;i++) e.LifeSupport(.1f);
            var gas=WorldAtmosphere.Sample(OceanWorld.World,e.Altitude,e.weather.Airflow.PressureSeverity);
            Check(!e.OnSuit && Mathf.Abs(e.CabinOxygen-100*gas.OxygenKPa/21.2f)<1,
                $"a holed cabin on Vesper keeps {e.CabinOxygen:F0}% oxygen, the {gas.OxygenKPa:F1} kPa outside");
            // The same hole where nobody can breathe the air outside.
            var metres=typeof(ProximityFlight).GetField("altitudeMetres",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var level=metres.GetValue(e.Local);
            metres.SetValue(e.Local,System.Convert.ChangeType(3000,metres.FieldType));
            ambient=WorldAtmosphere.Pressure(OceanWorld.World,e.Altitude,e.weather.Airflow.PressureSeverity);
            float oxygen=e.CabinOxygen;
            for(int i=0;i<200 && (i==0 || Mathf.Abs(damage.PressureDelta)>.001f);i++) e.LifeSupport(.1f);
            Check(damage.LeakRate>0 && damage.LeakGain<.01f && Mathf.Abs(damage.Pressure-ambient)<.1f && e.CabinOxygen<oxygen,
                $"vent falls silent at {ambient:F2} kPa while gas exchange lowers oxygen {oxygen:F1} to {e.CabinOxygen:F1}%");
            CheckSuitSupply(e);
            metres.SetValue(e.Local,level);
            damage.Service();
            Check(damage.CanSeal && damage.Integrity==100 && ShipDetail.PhysicalMesh(skin)==original &&
                Intact(),"service restores the failed frame and original shell");
            Check(!damage.CanPatch && damage.SurveySites().Count==0,"full service clears the survey and hatch action");
            CheckSuitRefill(e);
            yield return Tap(Key.I);
            Check(e.EngineOn,"repair restores drive availability");
            yield return new WaitForSeconds(DriveResponse.StartSeconds+.2f);
            yield return CheckFullLift(e,true);
            yield return Tap(Key.I);
        }

        static void CheckFaunaStrike(Expedition e)
        {
            // Use a fresh population per pass. Earlier collision checks must
            // not remove the specimen being tracked across the swept path.
            var plants=e.weather.GetComponent<FloraField>();
            LandAt(e,SessionSeed);
            LandBesideHerd(e);
            var site=LandingSite.Current;
            try
            {
                e.StopTurn(Quaternion.identity);
                AtLandingSite(e,0);
                for(int i=0;i<36;i++)
                {
                    e.weather.Simulate(e,1f/60);
                    plants.Refresh(false);
                }
                Physics.SyncTransforms();
                foreach(bool high in new[]{true,false})
                {
                    using var field=new FaunaField(e);
                    float deck=site.Deck+(high?12:0);
                    e.Local.ManualEntry(site.Latitude,site.Longitude,deck,Vector3.zero);
                    e.weather.Simulate(e,1f/60);
                    plants.Refresh(false);
                    Physics.SyncTransforms();
                    for(int i=0;i<30;i++) field.Tick(1f/60,false);
                    var sensor=field.Detector;
                    sensor.Enabled=true;
                    void Scan()
                    {
                        for(int i=0;i<80;i++) sensor.Tick(e,field,1f/30);
                    }
                    Scan();
                    // The nearest of the herd, on whichever side it stands.
                    var animal=field[0];
                    for(int i=1;i<field.Count;i++) if(field[i].Position.sqrMagnitude<animal.Position.sqrMagnitude) animal=field[i];
                    var course=new Vector3((float)(animal.East-site.East),0,(float)(animal.North-site.North)).normalized;
                    bool Tracked()
                    {
                        for(int i=0;i<sensor.Count;i++) if(!sensor[i].Marine && sensor[i].Id==animal.Id) return true;
                        return false;
                    }
                    bool Alive()
                    {
                        for(int i=0;i<field.Count;i++) if(field[i].Id==animal.Id) return !field[i].Dead;
                        return false;
                    }
                    Check(Tracked() && animal.Position.magnitude>9 && !animal.Dead,
                        $"radar sees {animal.Name} {animal.Id} at {animal.Position} among {sensor.Count} fixes before a pass at {deck-site.Deck:F0} m");
                    double beyondEast=animal.East+10*course.x,beyondNorth=animal.North+10*course.z;
                    var travel=new Vector3((float)(beyondEast-site.East),0,(float)(beyondNorth-site.North));
                    e.Local.ManualEntry(beyondEast/OceanWorld.Radius,beyondNorth/OceanWorld.Radius,deck,travel/.1f);
                    field.Tick(.1f,false);
                    if(high)
                    {
                        Check(field.DeathCount==0 && field.CarcassCount==0 && Alive(),"high overflight spares the herd");
                        continue;
                    }
                    int index=0;
                    while(index<field.CarcassCount && field.Carcass(index).Id!=animal.Id) index++;
                    Check(index<field.CarcassCount && field.DeathCount>0 && !Alive() && !Tracked(),
                        "swept hull impact removes only a struck animal from the live herd and detector");
                    var body=field.Carcass(index);
                    Check(body.Dead && body.Impact.sqrMagnitude>0 && body.DeathTime>=0,
                        $"physical strike leaves the same {animal.Name} with a {body.Impact.magnitude:F2} m/s impulse");
                    e.Local.ManualEntry(beyondEast/OceanWorld.Radius,beyondNorth/OceanWorld.Radius,deck,Vector3.zero);
                    for(int i=0;i<36;i++) field.Tick(.1f,false);
                    Scan();
                    Check(!Alive() && !Tracked() && field.Carcass(index).DeathTime>=3,
                        "subsequent sweeps exclude the settled body");
                    AtLandingSite(e,500);
                    field.Tick(.1f,false);
                    AtLandingSite(e,0);
                    for(int i=0;i<30;i++) field.Tick(1f/60,false);
                    Check(!Alive() && field.Count>0,"streaming the herd back in does not resurrect the animal");
                }
            }
            finally
            {
                LandingSite.Find(SessionSeed);
                AtLandingSite(e,0);
            }
        }

        static IEnumerator CheckValleyJump(Expedition e)
        {
            // Land above a wooded valley over six metres below deck. A
            // ship-relative depth check used to recall a dry walker there.
            var survey=typeof(LandingSite).GetMethod("Survey",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic,null,
                new[]{typeof(int),typeof(int),typeof(int),typeof(float),typeof(LandingSite).MakeByRefType(),typeof(float).MakeByRefType()},null);
            LandingSite site=default;
            Vector3 below=default;
            float best=0;
            for(int candidate=0;candidate<20000 && best<6;candidate++)
            {
                float out_=400*Mathf.Sqrt(candidate), way=candidate*2.39996f;
                int x=4*Mathf.RoundToInt((-17596+Mathf.Cos(way)*out_)/4), z=4*Mathf.RoundToInt((-7660+Mathf.Sin(way)*out_)/4);
                float y=OceanWorld.Height(x,z);
                if(y<10) continue;
                var found=new object[]{0,x,z,y,null,null};
                if(!(bool)survey.Invoke(null,found)) continue;
                var place=(LandingSite)found[4];
                float count=0;
                Vector3 sum=default;
                for(int i=0;i<160;i++)
                {
                    float reach=18+.22f*i, bearing=i*2.39996f;
                    var at=new Vector3(Mathf.Cos(bearing)*reach,0,Mathf.Sin(bearing)*reach);
                    if(!OceanWorld.TryLand(place.East+at.x,place.North+at.z,out float deck,out var slope) || slope.y<.96f) continue;
                    float ground=deck+LandingGear.Feet[0].y;
                    at.y=ground-place.Deck;
                    if(at.y is >-7.4f or <-14 || ground<2) continue;
                    var spot=Habitat.Sample(place.East+at.x,place.North+at.z,ground,slope);
                    if(!spot.Suitable(0)) continue;
                    float wood=Niche.Abundance(0,spot.Region.Heath,spot.Region.Meadow,spot.Region.Woodland,spot.Region.Marsh,spot.Zone.Frost,spot.Zone.Heat);
                    count+=wood;
                    sum+=wood*at;
                }
                if(count<=best) continue;
                (best,site,below)=(count,place,sum/count);
            }
            Check(best>0,$"a clearing at {site.East}, {site.North} above a wooded valley with room for {best:F1} trees");
            var plants=e.weather.GetComponent<FloraField>();
            var motor=e.GetComponent<CharacterController>();
            try
            {
                Station(e,Expedition.Station.Helm);
                e.StopTurn(site.Pose);
                e.Local.ManualEntry(site.Latitude,site.Longitude,site.Deck+.1f,Vector3.down);
                // The full wind once kept a landed ship sliding on its struts,
                // so it never counted as down. Set down in a gale.
                var air=e.weather.Airflow;
                float clock=air.Seconds,gale=clock;
                var spot=OceanWorld.Point(site.Latitude,site.Longitude);
                for(;gale<clock+40000 && air.Front(site.Latitude,site.Longitude,gale-clock,site.Deck).Wind.magnitude<27;gale+=20) {}
                air.Seek(gale,site.Deck,spot);
                double east=e.Latitude*OceanWorld.Radius,north=e.SurfaceAngle*OceanWorld.Radius;
                float strongest=0;
                // The struts take a second or two to settle the hull.
                for(int i=0;i<180;i++)
                {
                    e.weather.Simulate(e,1f/60);
                    strongest=Mathf.Max(strongest,air.Wind.magnitude);
                    if(e.Local.Active) e.Local.Tick(e,Vector3.zero,1f/60,e.Rotation);
                    plants.Refresh(false);
                }
                east-=e.Latitude*OceanWorld.Radius;
                north-=e.SurfaceAngle*OceanWorld.Radius;
                float slid=(float)Math.Sqrt(east*east+north*north);
                air.Seek(clock,site.Deck,spot);
                plants.Refresh(true);
                Physics.SyncTransforms();
                Check(!e.Local.Active && !e.Afloat && !e.EngineOn && strongest>20 && slid<.5f,
                    $"ship parks above the valley in a {strongest:F0} m/s gale and slides {slid:F2} m, afloat {e.Afloat}, engine {e.EngineOn}, " +
                    $"speed {e.Local.Velocity.magnitude:F3} m/s");
                Station(e,Expedition.Station.Walking);
                yield return new WaitForSeconds(.6f);
                var trees=Object.FindObjectsByType<FloraTrunk>();
                var up=Quaternion.Inverse(e.Rotation)*Vector3.up;
                var valley=Quaternion.Inverse(e.Rotation)*below;
                Array.Sort(trees,(a,b)=>(a.transform.position-valley).sqrMagnitude.CompareTo((b.transform.position-valley).sqrMagnitude));
                RaycastHit ground=default;
                foreach(var tree in trees)
                {
                    if(!tree.GetComponent<MeshCollider>().enabled || tree.transform.position.y> -5) continue;
                    var point=tree.transform.position+tree.transform.right*1.4f;
                    if(!Physics.Raycast(point+up*3,-up,out var hit,6,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                        hit.collider.name!="Ocean island" || hit.point.y>=-6.65f || Vector3.Dot(hit.normal,up)<.94f ||
                        Physics.CheckCapsule(hit.point+up*.45f,hit.point+up*2.2f,.35f)) continue;
                    var local=e.Rotation*hit.point;
                    if(local.y+e.Local.Position.y<1) continue;
                    ground=hit;
                    break;
                }
                Check(ground.collider,$"physical high ground beside a valley tree among {trees.Length} trunks at {ground.point}");
                motor.enabled=false;
                e.transform.position=ground.point+up*.035f;
                motor.enabled=!e.Feet.GravityWalk;
                e.Feet.Reset();
                yield return new WaitForSeconds(.45f);
                int jumps=e.Feet.Jumps;
                Check(e.Outside && e.Feet.Grounded && e.transform.position.y< -6 && e.Recovery==0,
                    $"walker remains on dry land at deck-relative height {e.transform.position.y:F2} m");
                yield return Tap(Key.Space);
                float top=0,stop=Time.time+2.5f;
                while(!e.Feet.Grounded && Time.time<stop)
                {
                    var gap=Vector3.Dot(up,e.transform.position-ground.point);
                    if(!e.Outside || gap<-.06f || e.Recovery>0)
                        throw new InvalidOperationException($"Lost support near tree, position {e.transform.position}, ground gap {gap:F3}");
                    top=Mathf.Max(top,gap);
                    yield return null;
                }
                Check(e.Outside && e.Feet.Grounded && e.Feet.Jumps==jumps+1 && top>.4f && e.Recovery==0 &&
                    Vector3.Distance(e.transform.position,ground.point)<.15f,
                    $"jump beside the tree rises {top:F2} m and lands on the same terrain without recall");
            }
            finally
            {
                Station(e,Expedition.Station.Helm);
                LandingSite.Find(SessionSeed);
                e.StopTurn(LandingSite.Current.Pose);
                AtLandingSite(e,0);
                e.weather.Simulate(e,1f/60);
            }
        }

        static void CheckStormExposure(Expedition e)
        {
            var air=e.weather.Airflow;
            var field=e.weather.GetComponent<FloraField>();
            var exposure=e.Exposure;
            int world=OceanWorld.World;
            float clock=air.Seconds;
            static Vector3 Point(double x,double z) =>
                OceanWorld.Point(x/OceanWorld.Radius,z/OceanWorld.Radius);
            try
            {
                OceanWorld.World=OchreStorms.World;
                var storm=OchreStorms.Hurricane(0,0);
                var eye=OchreStorms.At(storm.East,storm.North,0);
                var wall=OchreStorms.At(storm.East+storm.EyeRadius,storm.North,0);
                Check(eye.Eye>.95f && eye.Wind.magnitude<1 && wall.Wind.magnitude>45 &&
                    wall.Acid>.5f && wall.Hurricane>.6f && eye.PressureDrop>wall.PressureDrop,
                    $"Ochre storm eye stays calm, eyewall wind {wall.Wind.magnitude:F1} m/s, acid {wall.Acid:P0}");
                var funnel=OchreStorms.Tornado(0,0);
                double x=funnel.East+funnel.Radius,z=funnel.North;
                var core=OchreStorms.At(funnel.East,z,0);
                var edge=OchreStorms.At(x,z,0);
                Check(core.Wind.y>20 && edge.Wind.magnitude>95 && edge.Tornado>.65f &&
                    Math.Abs(OchreStorms.Tornado(0,30).North-z)>1,
                    $"moving tornado lifts at {core.Wind.y:F1} m/s and rotates at {edge.Wind.magnitude:F1} m/s");
                var deck=OceanWorld.Height(x,z)+1.096f;
                e.StopTurn(Quaternion.identity);
                Station(e,Expedition.Station.Helm);
                e.Local.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,deck,Vector3.zero);
                air.Seek(0,deck,Point(x,z));
                for(int i=0;i<35;i++)
                {
                    e.weather.Simulate(e,1f/60);
                    field.Refresh(false);
                }
                field.Refresh(true);
                Physics.SyncTransforms();
                float before=e.damage.Integrity;
                int felled=field.Felled;
                for(int i=0;i<20;i++)
                {
                    e.weather.Simulate(e,.1f);
                    exposure.Tick(e,.1f);
                }
                Check(exposure.HullAcid>.1f && exposure.Sheltered && exposure.SuitDose==0 &&
                    exposure.SuitDrain==0 && e.damage.Integrity<before && e.damage.CanSeal,
                    $"storm abrades {before-e.damage.Integrity:F2}% hull while the pilot stays sheltered");
                Check(field.Felled>felled,$"local vortex topples {field.Felled-felled} trees in its path");
                Station(e,Expedition.Station.Walking);
                e.GetComponent<CharacterController>().enabled=false;
                var wind=Vector3.ProjectOnPlane(air.Wind,Vector3.up);
                // The tiles have moved with the ship since the last physics step.
                Physics.SyncTransforms();
                var site=-wind.normalized*9;
                var ground=Array.Find(Physics.RaycastAll(site+Vector3.up*12,Vector3.down,24),
                    hit=>hit.collider.name=="Ocean island");
                Check(ground.collider,"exposed walker has physical terrain upwind of the hull");
                e.transform.position=ground.point+Vector3.up*.035f;
                e.weather.Simulate(e,1f/60);
                for(int i=0;i<50;i++) exposure.Tick(e,.1f);
                float reserve=e.SuitSeconds;
                e.LifeSupport(.5f);
                float used=reserve-e.SuitSeconds;
                Check(e.Outside && !exposure.Sheltered && exposure.Acid>0 && exposure.SuitDose>0 &&
                    exposure.WindLoad.sqrMagnitude>0 && exposure.SuitDrain>0 && used>.5f &&
                    Mathf.Abs(used-.5f*(1+exposure.SuitDrain))<.01f,
                    $"unprotected suit takes {exposure.Acid:P0} acid and spends {used:F2} s of oxygen in half a second");
                // Hold this same exposed storm sample while the controller
                // settles on the actual ground. Neither the feet nor the
                // collision capsule should travel without input.
                e.Feet.Reset();
                Physics.SyncTransforms();
                for(int i=0;i<30;i++) e.Feet.Walk(e.Hands,1f/60,false);
                var planted=e.transform.position;
                int contacts=e.Feet.Contacts;
                float worst=0;
                for(int i=0;i<120;i++)
                {
                    e.Feet.Walk(e.Hands,1f/60,false);
                    worst=Mathf.Max(worst,Vector3.ProjectOnPlane(e.transform.position-planted,e.transform.up).magnitude);
                }
                Check(e.Outside && e.Feet.Grounded && exposure.WindLoad.sqrMagnitude>0 &&
                    e.Feet.Contacts==contacts && worst<.01f,
                    $"exposed boots hold for two seconds in tornado wind, lateral travel {worst:F4} m");
                float dose=exposure.SuitDose;
                Station(e,Expedition.Station.Helm);
                e.weather.Simulate(e,1f/60);
                exposure.Tick(e,.1f);
                Check(exposure.Sheltered && exposure.SuitDrain==0 && exposure.SuitDose<dose && exposure.WindLoad==Vector3.zero,
                    "returning to the cabin stops extra oxygen consumption and clears the filter");
            }
            finally
            {
                OceanWorld.World=world;
                Station(e,Expedition.Station.Helm);
                e.damage.Service();
                AtLandingSite(e,0);
                air.Seek(clock,e.Altitude,Point(LandingSite.Current.East,LandingSite.Current.North));
                e.weather.Simulate(e,1f/60);
                exposure.Tick(e,.1f);
            }
            Check(exposure.HullAcid==0 && exposure.SuitDose==0 && exposure.Hurricane==0 && exposure.Tornado==0,
                "no Ochre hazards carry over to Vesper");
        }

        // The volume under Tools/Tests/Ground has its own runs with pictures.
        // Here the shared rules must hold beside everything else in the game.
        static void CheckGroundChanges()
        {
            var site=LandingSite.Current;
            double x=site.East+90, z=site.North+40;
            float turf=OceanWorld.Height(x,z);
            GroundLedger.Reset();
            Check(GroundLedger.Count==0 && GroundLedger.Top(x,z,turf)==turf && !GroundLedger.Open(x,z),
                "untouched ground answers from its seed alone");
            Check(!GroundLedger.Submit(new GroundChange(GroundKind.Fill,x,turf,z,default,2)) && GroundLedger.Count==0,
                "a heap of nothing is refused");
            var bite=new GroundChange(GroundKind.Dig,x,turf-1,z,default,1.5f);
            Check(GroundLedger.Submit(bite) && GroundLedger.Count==1 && OceanWorld.Height(x,z)<turf-2.1f,
                $"a stroke opens the ground to {OceanWorld.Height(x,z)-turf:F2} m");
            var heap=new GroundChange(GroundKind.Fill,x,turf+1.2f,z,default,1.8f,added:Matter.Spoil);
            Check(GroundLedger.Submit(heap) && OceanWorld.Height(x,z)>turf+.6f,"spoil fills the hole and stands above it");
            Check(GroundLedger.Submit(bite) && OceanWorld.Height(x,z)<turf-2.1f,"changes apply in their order");
            GroundLedger.Reset();
            Check(OceanWorld.Height(x,z)==turf,"a new session starts on whole ground");
            CheckGroundRules(x,z);
        }

        // What must hold for the shared ground whatever else changes. The
        // slower trials with pictures are in Tools/Tests/Ground.
        static void CheckGroundRules(double x,double z)
        {
            float turf=OceanWorld.Height(x,z);
            int planet=OceanWorld.World;
            static GroundChange Dig(double x,double y,double z,float radius,Unity.Mathematics.float3 run=default) => new(GroundKind.Dig,x,y,z,run,radius);

            // This all happens within one frame, so every bank is still at the
            // start of its slide. A late guest gets the list when it has ended.
            // Both must come to the same bounds and the same opened squares.
            for(int i=0;i<30;i++)
            {
                GroundLedger.Submit(Dig(x+i%6*.7-2,turf-.3f-i*.1f,z+i%5*.8-2,.8f,new Unity.Mathematics.float3(.6f,-.4f,0)));
                if(i%10==9) GroundLedger.Submit(new GroundChange(GroundKind.Fill,x+3,turf+1,z,default,1.4f,added:Matter.Spoil));
            }
            var script=new List<GroundChange>(GroundLedger.Log(planet));
            var open=new HashSet<(int x,int z)>(GroundLedger.Current.open);
            var shapes=new List<GroundOp>(GroundLedger.Current.ops);
            GroundLedger.Reset();
            foreach(var change in script) GroundLedger.Apply(planet,change,true);
            bool same=GroundLedger.Current.open.SetEquals(open);
            for(int i=0;i<shapes.Count;i++)
            {
                var (a,b)=(shapes[i],GroundLedger.Current.ops[i]);
                same&=a.low.Equals(b.low) && a.high.Equals(b.high) && a.side==b.side && a.loose==b.loose && a.top==b.top;
            }
            Check(same,$"{script.Count} strokes in one frame and after the banks have settled decide the same");
            // The cuts start up to 2 m west of centre and run east. Follow
            // the west bank from the outermost cut, beyond the uneven floor.
            float last=OceanWorld.Height(x-2,z);
            Check(last<turf-.45f,$"the settled bank starts {turf-last:F3} m below the turf");
            float maxDrop=float.NegativeInfinity, dropAt=0;
            for(int step=1;step<=35;step++)
            {
                float r=2+step*.2f;
                float y=OceanWorld.Height(x-r,z), drop=last-y;
                if(!float.IsFinite(drop)) { maxDrop=drop; dropAt=r; break; }
                if(drop>maxDrop) { maxDrop=drop; dropAt=r; }
                last=y;
            }
            float turfDelta=OceanWorld.Height(x-12,z)-OceanWorld.IntactHeight(x-12,z);
            Check(Mathf.Abs(turfDelta)<.05f,$"the turf at 12 m differs from intact ground by {turfDelta:F3} m");
            Check(float.IsFinite(maxDrop) && maxDrop<.45f,$"the settled bank drops at most {maxDrop:F3} m per 0.2 m at {dropAt:F1} m");
            GroundLedger.Reset();

            // A bore in rock leaves the turf alone, however long it is.
            GroundLedger.Submit(Dig(x,turf-40,z,1.4f,new Unity.Mathematics.float3(6,0,0)));
            Check(GroundLedger.Current.ops[0].side==0 && GroundLedger.Current.open.Count==0 && GroundLedger.Current.chunks.Count<=12,
                $"a gallery 40 m down wakes {GroundLedger.Current.chunks.Count} chunks and no turf");
            // Another world's strokes must not take the plants of this one.
            int other=(planet+1)%OceanWorld.WorldCount;
            GroundLedger.Apply(other,Dig(x,OceanWorld.IntactHeight(other,x,z,0)-.5,z,1),true);
            bool bare=true;
            foreach(var node in GroundLedger.For(other).nodes.Values) bare&=node.cover.Equals(Unity.Mathematics.float4.zero);
            GroundLedger.Arrive(GroundLedger.For(other));
            Check(bare && GroundLedger.For(other).nodes.Count==0 && GroundLedger.For(other).open.Count>0,"a stroke on another world paints nothing until somebody arrives there");
            GroundLedger.Reset();

            var first=GroundJudge.Now(planet,Dig(x,turf-.6,z,.8f));
            Check(first.Volume>.8f && GroundJudge.Now(planet,Dig(x,turf-.6,z,.8f)).Volume==0 && GroundLedger.Count<=5,
                $"a bite frees {first.Volume:F2} m3 once and nothing the second time");
            GroundLedger.Reset();
            for(int i=0;i<20;i++) GroundJudge.Now(planet,GroundJudge.Heap(x,OceanWorld.Height(x,z),z,1,0,0,0));
            float crest=OceanWorld.Height(x,z)-turf;
            Check(crest>1 && crest<2.2f,$"20 m3 poured on one spot stand {crest:F2} m high");
            GroundLedger.Reset();

            var peak=Dig(x,4770.25,z,1);
            Check(peak.Valid && Mathf.Abs(peak.Y-4770.25f)<.006f && !Dig(x,25000,z,1).Valid && !Dig(x,0,z,1,new Unity.Mathematics.float3(400,0,0)).Valid,
                "the record holds a mountain top and refuses what does not fit");
            CheckWorkedPlace(planet,x,z,turf,Dig);
            var eye=new Unity.Mathematics.double3(x,turf+1.6,z);
            bool Reach(double east,double height,float radius,Unity.Mathematics.float3 run=default) => GroundTool.Allowed(Dig(east,height,z,radius,run),eye,0);
            Check(Reach(x+2,turf,.8f) && !Reach(x+40,turf,.8f) && !Reach(x+1,turf-200,.8f) && !Reach(x+2,turf,2) &&
                !Reach(x+2,turf,.8f,new Unity.Mathematics.float3(9,0,0)),"a guest digs within reach of his own tool only");
            var pour=GroundJudge.Heap(x+2,turf,z,.6f,0,0,0);
            Check(GroundTool.Allowed(pour,eye,1) && !GroundTool.Allowed(pour,eye,.2f),"a guest pours what he has dug");
        }

        // Hulls and cutters in one place. One order holds both, and the ground
        // that follows from it is the same when it is read again.
        static void CheckWorkedPlace(int planet,double x,double z,float turf,Func<double,double,double,float,Unity.Mathematics.float3,GroundChange> dig)
        {
            GroundStroke Hull(GroundStroke.Op op,double east,double north,float depth,float radius) =>
                new(op,planet,east,north,depth,radius,Vector2.up,4,1,.8f,5,0);
            // A hull that comes down on the floor of a pit goes through that floor.
            for(int i=0;i<4;i++) GroundLedger.Submit(dig(x-3+2*i,turf-1.5,z,2.2f,new Unity.Mathematics.float3(0,-1.5f,0)));
            float floor=OceanWorld.Height(x,z), rim=OceanWorld.Height(x+9,z);
            Check(ImpactField.Lay(planet,Hull(GroundStroke.Op.Pit,x,z,2,4))==ImpactField.Laid.Done && OceanWorld.Height(x,z)<floor-1.7f,
                $"a hull takes the floor of a pit from {turf-floor:F1} m to {turf-OceanWorld.Height(x,z):F1} m");
            // A tunnel that nobody can see from above lies open once a crater reaches it.
            double y=turf-7, far=z+40;
            GroundLedger.Submit(dig(x-4,y,far,1.5f,new Unity.Mathematics.float3(8,0,0)));
            bool hidden=!GroundLedger.Open(x,far) && GroundLedger.Cover(x,(float)y,far)>3;
            ImpactField.Lay(planet,Hull(GroundStroke.Op.Pit,x,far+2,6.4f,6));
            Check(hidden && GroundLedger.Open(x,far) && OceanWorld.Height(x,far)<y-1.2,"a crater breaks into the tunnel below it and one looks down to its floor");
            // The hull leaves, and with it the soil that stood in its place.
            double side=x+40;
            ImpactField.Lay(planet,Hull(GroundStroke.Op.Press,side,z,5,3));
            for(int i=-1;i<=1;i+=2) for(int k=0;k<4;k++)
                GroundLedger.Submit(dig(side+4.4*i,turf-1-k*1.5,z-6,1.6f,new Unity.Mathematics.float3(0,0,10)));
            float core=OceanWorld.Height(side,z-2);
            ImpactField.TryPress(planet,side,z,2,out var press);
            ImpactField.Lay(planet,press.Vacate(planet));
            Check(OceanWorld.Height(side,z-2)<core-3.5f,$"no core stays behind where a hull was dug out, {core-OceanWorld.Height(side,z-2):F1} m lower");

            // Without the two seconds in which fresh banks slide, since all of
            // this happens within one frame.
            float[] Heights()
            {
                var heights=new float[3*60*60];
                for(int i=0;i<heights.Length;i++)
                {
                    int part=i/3600, n=i%3600;
                    double e=(part==2?side:x)-15+n%60*.5, k=(part==1?far:z)-15+n/60*.5;
                    if(!GroundLedger.TryField(e,k,out var field)) { heights[i]=OceanWorld.Height(e,k); continue; }
                    field.rest=true;
                    heights[i]=field.Ask(GroundField.Query.Top,e,k);
                }
                return heights;
            }
            var before=Heights();
            var open=new HashSet<(int x,int z)>(GroundLedger.Current.open);
            var shapes=new List<GroundOp>(GroundLedger.Current.ops);
            int records=GroundLog.Order.Count;
            string saved=GroundLog.Capture();
            GroundLog.Restore(saved);
            bool same=GroundLedger.Current.open.SetEquals(open) && shapes.Count==GroundLedger.Current.ops.Count && GroundLog.Capture()==saved;
            for(int i=0;i<shapes.Count && same;i++)
            {
                var (a,b)=(shapes[i],GroundLedger.Current.ops[i]);
                same=a.low.Equals(b.low) && a.high.Equals(b.high) && a.side==b.side && a.loose==b.loose && a.top==b.top;
            }
            var after=Heights();
            int moved=0;
            for(int i=0;i<after.Length;i++) if(after[i]!=before[i]) moved++;
            Check(same && moved==0,$"{records} records of hulls and cutters give the same ground again, {moved} of {after.Length} heights differ");
            GroundLog.Reset();
            Check(ImpactField.Count==0 && GroundLedger.Count==0 && GroundLog.Order.Count==0,"one new start clears both");
        }

        // Ore is a function of seed and place. Nothing is stored, so every
        // machine has to find the same bodies from wherever it asks.
        static void CheckOres(Expedition game)
        {
            double R=OceanWorld.RadiusOf(3);
            var near=new System.Collections.Generic.List<Lode>();
            var far=new System.Collections.Generic.List<Lode>();
            bool same=true;
            int shared=0;
            foreach(var (x,z) in new[]{(4000.0,Math.PI*R-20),(4000.0,20-Math.PI*R),(1.49*R,9000.0),(-1.2*R,2e6),(35000.0,-51000.0)})
            for(int k=0;k<40;k++)
            {
                double px=x+k*700, pz=z;
                Strata.Near(3,px,pz,300,near);
                Strata.Near(3,px+190,pz+250,900,far);
                foreach(var a in near)
                {
                    int hits=0;
                    foreach(var b in far)
                        if(a.seed==b.seed && a.x==b.x && Math.Abs(a.z-b.z)<.001 && a.y==b.y && a.ore==b.ore && a.rich==b.rich) hits++;
                    same&=hits==1;
                    shared++;
                }
            }
            Check(same && shared>100,$"{shared} ore bodies are the same from two places, across the date line and near a pole");

            var random=new System.Random(12);
            for(int world=0;world<OceanWorld.PlanetCount;world++)
            {
                R=OceanWorld.RadiusOf(world);
                var seen=new System.Collections.Generic.HashSet<Matter>();
                int shown=0, land=0, tips=0, rooted=0, spots=0, named=0;
                for(int t=0;t<9000 && land<420;t++)
                {
                    double x=(random.NextDouble()-.5)*2.4*R, z=(random.NextDouble()-.5)*2*Math.PI*R;
                    if(OceanWorld.IntactHeight(world,x,z,1000)<4) continue;
                    land++;
                    Strata.Near(world,x,z,2000,near);
                    foreach(var lode in near)
                    {
                        seen.Add(lode.ore);
                        double dx=lode.x-x, dz=lode.z-z;
                        for(int k=0;k<6;k++)
                        {
                            // Whatever the scanner names is there. Whatever it leaves
                            // out does not lie bare.
                            double px=lode.x+(random.NextDouble()-.5)*lode.Girth, pz=lode.z+(random.NextDouble()-.5)*lode.Girth;
                            float y=OceanWorld.IntactHeight(world,px,pz,0);
                            if(y<.5f || Strata.Sanded(world,px,pz)) continue;
                            bool bare=lode.Holds(new((float)(px-lode.x),y-.1f-lode.y,(float)(pz-lode.z)),.1f);
                            if(!bare) continue;
                            spots++;
                            if(lode.show>0 && Strata.Identify(world,px,pz,y,out float grade)>=Matter.Quartz && grade>=0) named++;
                        }
                        if(lode.show<1 || dx*dx+dz*dz>2000*2000) continue;
                        shown++;
                        if(lode.form==Form.Blanket || lode.reach>200) continue;
                        // Look for the tip along the middle of the body, then dig below it.
                        lode.Axes(out _,out var dip);
                        bool tip=false, deep=false;
                        var way=lode.form==Form.Sheet?dip*lode.down:lode.form==Form.Pod?-lode.Crown():new(0,-lode.down,0);
                        for(float v=-1;v<=1;v+=.02f)
                        {
                            var p=way*v;
                            if(lode.form==Form.Sheet) p-=lode.normal*lode.Across(p,out _);
                            float above=lode.y+p.y-OceanWorld.IntactHeight(world,lode.x+p.x,lode.z+p.z,0);
                            if(!lode.Holds(p,-above)) continue;
                            tip|=above>-2;
                            deep|=above<-3;
                        }
                        tips++;
                        if(tip && (deep || lode.form!=Form.Sheet)) rooted++;
                    }
                }
                // Camps of the rarest ores lie far apart. Look until each has turned up.
                bool Missing()
                {
                    for(var ore=Matter.Quartz;ore<=Matter.Diamond;ore++)
                        if(ore is not (Matter.Titanium or Matter.Platinum) && Ore.Recipe(world,ore)>0 && !seen.Contains(ore)) return true;
                    return false;
                }
                for(int t=0;t<60000 && Missing();t++)
                {
                    double x=(random.NextDouble()-.5)*2.4*R, z=(random.NextDouble()-.5)*2*Math.PI*R;
                    if(OceanWorld.IntactHeight(world,x,z,1000)<4) continue;
                    Strata.Near(world,x,z,600,near);
                    foreach(var lode in near) seen.Add(lode.ore);
                }
                bool complete=true;
                string wrong="";
                for(var ore=Matter.Quartz;ore<=Matter.Diamond;ore++)
                {
                    if(ore is Matter.Titanium or Matter.Platinum) continue;
                    bool can=Ore.Recipe(world,ore)>0;
                    if(can!=seen.Contains(ore)) { complete=false; wrong+=" "+ore; }
                }
                string name=OceanWorld.Name(world);
                Check(complete,$"{name} has the ores of its recipe and no other{wrong}");
                float rate=shown/(land*Mathf.PI*4);
                Check(rate is >1 and <3.2f,$"{name} shows {rate:F2} outcrops in a square kilometre");
                Check(rooted>=tips*.93f,$"{rooted} of {tips} showings on {name} reach the surface and go on below it");
                Check(spots>200 && named>=spots*.995f,$"the scanner names ore at {named} of {spots} spots where it lies bare on {name}");
            }

            // The answer for a miner and the stain on the turf name one body.
            Strata.Near(0,0,0,1,near);
            int agreed=0, asked=0;
            for(int t=0;t<4000 && asked<60;t++)
            {
                double x=(random.NextDouble()-.5)*R, z=(random.NextDouble()-.5)*4*R;
                float y=OceanWorld.IntactHeight(0,x,z,0);
                if(y<5) continue;
                Strata.Near(0,x,z,250,near);
                foreach(var lode in near)
                {
                    if(lode.form!=Form.Sheet || lode.show<1 || lode.reach>200) continue;
                    lode.Axes(out _,out var dip);
                    var p=dip*(-.3f*lode.down);
                    p-=lode.normal*lode.Across(p,out float thickness);
                    float surface=OceanWorld.IntactHeight(0,lode.x+p.x,lode.z+p.z,0), depth=surface-lode.y-p.y;
                    if(thickness<.1f || depth<1) continue;
                    var one=new Unity.Collections.NativeArray<Lode>(1,Unity.Collections.Allocator.Temp);
                    one[0]=lode;
                    asked++;
                    if(Lode.At(lode.x+p.x,lode.y+p.y,lode.z+p.z,surface,surface-.8f,false,0,one,out float grade)==lode.ore && grade>=0 &&
                        Lode.At(lode.x+p.x,surface-.4f,lode.z+p.z,surface,surface-.8f,false,0,one,out _)==Matter.Soil &&
                        Lode.At(lode.x+p.x,lode.y+p.y,lode.z+p.z,surface,surface-.8f,true,0,one,out _)==Matter.Spoil) agreed++;
                    one.Dispose();
                }
            }
            Check(asked>=40 && agreed==asked,$"{agreed} of {asked} strokes into a vein bring up its own ore, soil lies on top and spoil is spent");
            var none=new Unity.Collections.NativeArray<Lode>(0,Unity.Collections.Allocator.Temp);
            Check(Lode.At(0,1,0,1.5f,.4f,false,0,none,out float black,.9f)==Matter.Titanium && black>.2f &&
                Lode.At(0,1,0,1.5f,.4f,false,0,none,out _)==Matter.Soil,"black sand pays where the surf has sorted it and nowhere else");
            none.Dispose();
            foreach(var (sound,said) in ReefChecks.Room(game)) Check(sound,said);
            foreach(var (sound,said) in ReefChecks.Holes()) Check(sound,said);
            foreach(var r in ReefChecks.Stand(game,10))
                Check(r.blocks>10 && r.worst<=.05f && r.strays==0 && r.adrift==0,
                    $"{r.blocks} blocks at {r.outcrops} outcrops of {r.ore} stand on the ground and on their ore, highest foot {r.worst:F2} m, {r.strays} strays, {r.adrift} of {r.stones} loose stones in the air");
        }

        static void CheckImpactScars(Expedition e)
        {
            // Repeat the same two descents on independent generated clearings.
            // Compare the old and new surfaces at metre lattice vertices, where
            // the collision mesh and analytical deformation should agree.
            const float dt=1f/60;
            int origin=OceanWorld.World;
            var before=new float[25,25];
            int grassySites=0;
            var plants=e.weather.GetComponent<FloraField>();
            int GroundCover()
            {
                // Patches grow a few at a time. Count once none is still to come.
                int roots=-1;
                for(int round=0;round<40;round++)
                {
                    for(int i=0;i<24;i++) plants.Refresh(false);
                    plants.Refresh(true);
                    int now=plants.Population(3);
                    if(now==roots) break;
                    roots=now;
                }
                return roots;
            }
            void Publish(double x,double z,float altitude,int ticks)
            {
                e.StopTurn(Quaternion.identity);
                e.Local.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,altitude,Vector3.zero);
                for(int i=0;i<ticks;i++) e.weather.Simulate(e,dt);
                Physics.SyncTransforms();
            }
            try
            {
                for(int world=0;world<OceanWorld.PlanetCount;world++)
                {
                    OceanWorld.World=world;
                    var site=LandingSite.Find(SessionSeed^7u);
                    int count=ImpactField.Count;
                    string name=OceanWorld.Name(world);
                    float view=site.Deck+5;
                    Publish(site.East,site.North,view,30);
                    // A living world can have frozen, bare clearings. Sample the
                    // crash area before the skid changes the ground.
                    bool suitable=false;
                    for(int x=-12;x<=12;x++)
                    for(int z=-12;z<=12;z++)
                    {
                        double x0=site.East+x,z0=site.North+z;
                        if(!OceanWorld.TryFloor(x0,z0,out before[x+12,z+12]))
                            throw new InvalidOperationException($"{name} missing floor before impact at offset {x}, {z}");
                        if(!suitable && OceanWorld.HasLife(world) && OceanWorld.TryLand(x0,z0,out _,out var up))
                            suitable=Habitat.Sample(x0,z0,before[x+12,z+12],up).Suitable(3);
                    }
                    int grass=suitable?GroundCover():0;
                    if(suitable)
                    {
                        Check(grass>0,$"{name} suitable clearing has {grass} grass roots before impact");
                        grassySites++;
                    }
                    e.Local.ManualEntry(site.Latitude,site.Longitude,site.Deck+.1f,Vector3.down);
                    // Flight ends when the struts carry the ship, not on first contact.
                    for(int i=0;i<180 && e.Local.Active;i++)
                    {
                        e.weather.Simulate(e,dt);
                        e.Local.Tick(e,Vector3.down,dt,e.Rotation);
                    }
                    Check(!e.Local.Active && !e.Afloat && e.damage.LegsIntact==4 && ImpactField.Count==count,
                        $"{name} controlled touchdown leaves the terrain intact");

                    // Broadside and shallow, so the hull leaves its own trench open behind it.
                    var velocity=new Vector3(48,-13,0);
                    e.Local.ManualEntry((site.East-22)/OceanWorld.Radius,site.Longitude,site.Deck+3,velocity);
                    for(int i=0;i<400 && (ImpactField.Count==count || e.Local.Active);i++)
                    {
                        e.weather.Simulate(e,dt);
                        e.Local.Tick(e,Vector3.zero,dt,e.Rotation);
                    }
                    Check(e.Local.ImpactCount>0 && ImpactField.Count>count &&
                        (e.damage.Integrity<100 || e.damage.LegsIntact<4),
                        $"{name} hard oblique impact leaves {ImpactField.Count-count} new terrain scars");
                    e.damage.Service();
                    Publish(site.East,site.North,view,2);
                    if(suitable)
                    {
                        int remaining=GroundCover();
                        Check(remaining>0 && remaining<grass,
                            $"{name} soil displacement scours {grass-remaining} of {grass} local grass roots");
                    }
                    var marks=Shader.GetGlobalVectorArray("_Impact");
                    var furrows=Shader.GetGlobalVectorArray("_Furrow");
                    int trench=-1;
                    for(int i=0;i<marks.Length && trench<0;i++)
                        if(furrows[i].x>.8f && furrows[i].z>1.5f && Math.Abs(marks[i].x)<=11 && Math.Abs(marks[i].y)<=11) trench=i;
                    Check(Shader.GetGlobalInteger("_ImpactCount")>0 && trench>=0,
                        $"{name} rendered trench follows the eastbound skid");
                    int dx=Mathf.RoundToInt(marks[trench].x), dz=Mathf.RoundToInt(marks[trench].y);
                    if(Math.Abs(dx)>12 || Math.Abs(dz)>12)
                        throw new InvalidOperationException($"{name} nearest crater outside the crash area at {marks[0]}");
                    double east=site.East+dx,north=site.North+dz;
                    float cut=ImpactField.Sample(east,north);
                    float behind=ImpactField.Sample(east-4,north),beside=float.NegativeInfinity;
                    // The dent in which the ship came to rest can widen the trench.
                    for(float away=1;away<3;away+=.25f)
                        beside=Mathf.Max(beside,ImpactField.Sample(east-4,north+away*marks[trench].w),ImpactField.Sample(east-4,north-away*marks[trench].w));
                    Check(cut<-.10f && behind<beside-.1f && beside>.01f && ImpactField.Intensity(east,north)>.7f,
                        $"{name} cut {cut:F3} m, inbound trench {behind:F3} m, bank beside it {beside:F3} m");
                    bool ConfirmFloor()=>OceanWorld.TryFloor(east,north,out float actual) &&
                        Mathf.Abs(actual-before[dx+12,dz+12]-cut)<.004f && StreamedFloor(new(dx,actual-view,dz));
                    Check(ConfirmFloor(),$"{name} physical collider and rendered surface lowered together");
                    double splash=SplashdownNorth();
                    Publish(0,splash,4,30);
                    plants.Refresh(false);
                    Check(!OceanWorld.TryFloor(east,north,out _),$"{name} scar tile evicts");
                    Check(!ImpactField.Strike(0,splash,velocity,Vector3.up,.5f),
                        $"{name} deep water at (0, {splash}) rejects excavation");
                    Publish(site.East,site.North,view,30);
                    Check(ConfirmFloor(),$"{name} reload restores the cut in collision and rendering");
                    if(suitable) Check(GroundCover()<grass,$"{name} reload restores scoured ground cover");
                    uint seed=OceanWorld.Seed(world);
                    try
                    {
                        OceanWorld.SetPreviewSeed(world,seed^0x384ac351u);
                        Check(ImpactField.Sample(east,north)==0,$"{name} impact isolated from another terrain seed");
                    }
                    finally { OceanWorld.SetPreviewSeed(world,seed); }
                    Check(ImpactField.Sample(east,north)==cut,$"{name} returning to the same seed restores its excavation");
                }
                Check(grassySites>0,$"impact and reload tested grass scouring at {grassySites} clearings");
            }
            finally
            {
                OceanWorld.World=origin;
                LandingSite.Find(SessionSeed);
                e.damage.Service();
            }
        }

        static void CheckBurial(Expedition e)
        {
            var flight=e.Local;
            float Number(object owner,string name) => Convert.ToSingle(owner.GetType().GetProperty(name,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public).GetValue(owner));
            object Soil() => typeof(ProximityFlight).GetProperty("Soil",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(flight);
            var site=LandingSite.Current;
            const System.Reflection.BindingFlags hidden=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public;
            object Get(object owner,string name) => owner.GetType().GetProperty(name,hidden).GetValue(owner);
            bool Held() => (bool)Get(flight,"Embedded");
            var trail=new System.Collections.Generic.List<Vector2>();
            (float share,float depth,float run) Drop(float speed,float pitch,float path,float fps,bool gear=false)
            {
                ImpactField.Reset();
                e.damage.Service();
                typeof(Expedition).GetProperty("GearDown").SetValue(e,gear);
                trail.Clear();
                e.StopTurn(Quaternion.Euler(pitch,0,0));
                float a=path*Mathf.Deg2Rad;
                flight.ManualEntry(site.Latitude,site.Longitude,site.Deck+24,Vector3.zero);
                for(int i=0;i<30;i++) e.weather.Simulate(e,.0001f);
                Physics.SyncTransforms();
                flight.ManualEntry(site.Latitude,site.Longitude,site.Deck+24,new Vector3(0,-speed*Mathf.Sin(a),speed*Mathf.Cos(a)));
                for(int i=0;i<fps*20 && flight.Active;i++)
                {
                    float before=flight.Velocity.y;
                    flight.Tick(e,Vector3.zero,1/fps,e.Rotation);
                    var soil=Soil();
                    if((bool)Get(flight,"Ploughing") && (bool)Get(soil,"Touching"))
                    {
                        var mouth=(Vector3)Get(soil,"Mouth");
                        trail.Add(new Vector2((float)(flight.Latitude*OceanWorld.Radius-site.East)+mouth.x,(float)(flight.Longitude*OceanWorld.Radius-site.North)+mouth.z));
                    }
                    if(flight.Velocity.y>Mathf.Max(3,before+3)) throw new InvalidOperationException($"thrown back at {flight.Velocity} after {speed} m/s");
                }
                return (Number(flight,"Buried"),Number(flight,"BurialDepth"),Number(Soil(),"Travel"));
            }
            try
            {
                var slow=Drop(20,72,74,60);
                var fast=Drop(150,72,74,60);
                var coarse=Drop(150,72,74,20);
                var fine=Drop(150,72,74,144);
                var extreme=Drop(3800,72,74,60);
                Check(slow.depth>1 && fast.depth>slow.depth*1.8f && extreme.depth>fast.depth && extreme.depth<120,
                    $"a dive goes {slow.depth:F1} m into soil at 20 m/s, {fast.depth:F1} m at 150 and {extreme.depth:F1} m at 3800");
                Check(Mathf.Abs(coarse.depth-fast.depth)<.08f*fast.depth && Mathf.Abs(fine.depth-fast.depth)<.08f*fast.depth,
                    $"burial does not depend on the frame rate, {coarse.depth:F2}, {fast.depth:F2} and {fine.depth:F2} m at 20, 60 and 144 Hz");
                var belly=Drop(60,0,85,60);
                var skid=Drop(60,4,12,60);
                Check(belly.depth<fast.depth*.4f && belly.run<4 && skid.run>10 && skid.depth<4,
                    $"a flat fall stops in {belly.run:F1} m, a shallow one ploughs on for {skid.run:F1} m");
                // The crash that a pilot has most often: down too hard, nose a little low.
                var hard=Drop(90,8,60,60);
                Check(Held() && hard.share>.25f && hard.depth>1.5f && hard.depth<fast.depth,
                    $"a 90 m/s arrival with the nose 8 degrees low leaves {hard.share:P0} of the ship {hard.depth:F1} m deep");
                var skip=Drop(400,5,13,60);
                int bare=0;
                foreach(var p in trail) if(ImpactField.Intensity(site.East+p.x,site.North+p.y)<.25f) bare++;
                Check(!flight.Active && trail.Count>10 && bare<=trail.Count/8 && (skip.share>.05f || skip.run>300),
                    $"a 400 m/s shallow crash ends {skip.share:P0} buried after {skip.run:F0} m, and {trail.Count-bare} of {trail.Count} places it touched are furrowed");
                int crashes=(int)Get(flight,"Crashes");
                Drop(13,0,86,60,true);
                Check(!Held() && (int)Get(flight,"Crashes")==crashes && e.damage.LegsIntact>=1 && e.damage.Integrity>60,
                    $"a bad landing at 13 m/s keeps {e.damage.LegsIntact} legs and {e.damage.Integrity:F0}% hull, and the ground does not give way");
                CheckSteepFace(e);
                // The wreck stays where it stopped, and the ground goes round it.
                fast=Drop(150,72,74,60);
                var rest=flight.Position;
                for(int i=0;i<120;i++) flight.Tick(e,Vector3.zero,1f/60,e.Rotation);
                Check(!flight.Active && flight.HullRest && flight.Position==rest && !e.Lost && !e.damage.Debris,
                    "a buried ship lies still and its pilot is alive");
                // On one side the way it took stays half open.
                double beside=0,along=0;
                float buried=float.NegativeInfinity;
                for(int i=-3;i<=3;i+=3)
                for(int j=-3;j<=3;j+=3)
                {
                    double x=Math.Round(flight.Latitude*OceanWorld.Radius)+i,z=Math.Round(flight.Longitude*OceanWorld.Radius)+j;
                    float level=ImpactField.Sample(x,z);
                    if(level>buried) (buried,beside,along)=(level,x,z);
                }
                Check(buried>.05f && ImpactField.Count<=4,$"soil stands {buried:F2} m above the old ground against the hull");
                // The cabin is cut out of the ground. As soon as the hull moves
                // there has to be a floor under the opening.
                double middle=Math.Round(flight.Latitude*OceanWorld.Radius),centre=Math.Round(flight.Longitude*OceanWorld.Radius);
                bool ran=e.EngineOn;
                float spool=e.EngineSpool;
                void Drive(bool on,float share)
                {
                    typeof(Expedition).GetProperty("EngineOn").SetValue(e,on);
                    typeof(Expedition).GetProperty("EngineSpool").SetValue(e,share);
                }
                typeof(Expedition).GetProperty("ThrustCut").SetValue(e,false);
                Drive(true,1);
                float seconds=0,creep=0;
                for(;Held() && seconds<30;seconds+=1f/60)
                {
                    if(!flight.Active) flight.Lift();
                    flight.Tick(e,Vector3.up,1f/60,e.Rotation);
                    if(seconds<.5f) creep=Mathf.Max(creep,Number(flight,"Breakout"));
                }
                Drive(ran,spool);
                Check(!Held() && seconds is >2 and <14 && creep<.5f,$"held Space pulls the ship out in {seconds:F1} s, at first with no more than {creep:F2} m/s");
                for(int i=0;i<40;i++) e.weather.Simulate(e,.0001f);
                Physics.SyncTransforms();
                float deepest=0;
                var floor=Vector3.zero;
                for(int i=-14;i<=14;i++)
                for(int j=-14;j<=14;j++)
                {
                    float level=ImpactField.Sample(middle+i,centre+j);
                    if(level>=deepest) continue;
                    deepest=level;
                    OceanWorld.TryFloor(middle+i,centre+j,out float y);
                    floor=Quaternion.Inverse(e.Rotation)*new Vector3((float)(middle+i-flight.Latitude*OceanWorld.Radius),y-flight.Position.y,
                        (float)(centre+j-flight.Longitude*OceanWorld.Radius));
                }
                bool solid=false;
                foreach(var hit in Physics.RaycastAll(floor+Quaternion.Inverse(e.Rotation)*Vector3.up*2,Quaternion.Inverse(e.Rotation)*Vector3.down,4))
                    solid|=hit.collider.name=="Ocean island" && hit.distance is >1.8f and <2.2f;
                Check(deepest<-1.5f && solid,$"breaking loose opens a pit {-deepest:F1} m deep with solid ground at its bottom");
                buried=ImpactField.Sample(beside,along);
                string saved=GroundLog.Capture();
                int count=ImpactField.Count;
                ImpactField.Reset();
                Check(ImpactField.Sample(beside,along)==0,"a new flight starts on whole ground");
                GroundLog.Restore(saved);
                Check(ImpactField.Count==count && ImpactField.Sample(beside,along)==buried && GroundLog.Capture()==saved,
                    $"{count} strokes come back from {saved.Length} characters exactly as they were");
                GroundLog.Restore(null);
                // Hundreds of blows on one spot grow deeper, not longer.
                for(int i=0;i<200;i++) ImpactField.Strike(site.East+40+i%3*.2,site.North,new Vector3(0,-9,0),Vector3.up,.4f);
                for(int i=0;i<200;i++)
                {
                    float level=ImpactField.Sample(site.East+40,site.North);
                    ImpactField.Strike(site.East+40,site.North,new Vector3(0,-9-i,0),Vector3.up,.4f);
                    if(ImpactField.Sample(site.East+40,site.North)>level+.01f) throw new InvalidOperationException("a blow raised the bottom of its pit");
                }
                Check(ImpactField.Count<=30 && ImpactField.Sample(site.East+40,site.North)<-5,
                    $"400 blows make {ImpactField.Count} strokes and a pit {-ImpactField.Sample(site.East+40,site.North):F1} m deep");
            }
            finally
            {
                ImpactField.Reset();
                e.damage.Service();
                typeof(Expedition).GetProperty("GearDown").SetValue(e,true);
                flight.ManualEntry(site.Latitude,site.Longitude,site.Deck+4,Vector3.zero);
                e.StopTurn(Quaternion.identity);
                for(int i=0;i<30;i++) e.weather.Simulate(e,.0001f);
                Physics.SyncTransforms();
            }
        }

        // Level flight into a steep face. A bow in shattered rock holds nothing
        // up, so the ship has to come down and lie on the slope.
        static void CheckSteepFace(Expedition e)
        {
            var flight=e.Local;
            for(int i=0,found=0;i<200000 && found<2;i++)
            {
                uint h=OceanWorld.SiteSeed(OceanWorld.World,771,i);
                double x=((int)(h&32767)-16384)*4,z=((int)((h>>16)&32767)-16384)*4;
                float low=OceanWorld.Height(x,z);
                if(low<8 || low>120 || OceanWorld.Height(x,z+45)-low<28 || Mathf.Abs(OceanWorld.Height(x,z-120)-low)>10) continue;
                found++;
                ImpactField.Reset();
                e.damage.Service();
                e.StopTurn(Quaternion.identity);
                flight.ManualEntry(x/OceanWorld.Radius,(z-90)/OceanWorld.Radius,low+12,Vector3.zero);
                for(int k=0;k<60;k++) e.weather.Simulate(e,.0001f);
                Physics.SyncTransforms();
                flight.ManualEntry(x/OceanWorld.Radius,(z-90)/OceanWorld.Radius,low+12,new Vector3(0,0,150));
                for(int k=0;k<6000 && flight.Active;k++)
                {
                    if(k%4==0) e.weather.Simulate(e,.0001f);
                    flight.Tick(e,Vector3.zero,1f/60,e.Rotation);
                }
                OceanWorld.TryLand(flight.Latitude*OceanWorld.Radius,flight.Longitude*OceanWorld.Radius,out float deck,out _);
                Check(!flight.Active && flight.Position.y-deck<7,$"a ship that hits steep face {found} comes to rest {flight.Position.y-deck:F1} m over the ground below its middle");
            }
        }

        static IEnumerator CheckMountainCrash(Expedition e)
        {
            // A generated Vesper ridge, about twenty degrees uphill. Start
            // behind the crest and cut ignition before the first tree or rock.
            const int east=-26240,north=-57652;
            Check(OceanWorld.TryLand(east,north,out float deck,out var slope),
                $"Vesper land at ({east}, {north}) for mountain crash");
            Check(slope.y is >.89f and <.96f,
                $"mountainside at ({east}, {north}) rises {Vector3.Angle(slope,Vector3.up):F1}°");
            var uphill=new Vector3(-slope.x,0,-slope.z).normalized;
            var across=new Vector3(-slope.z,0,slope.x).normalized;
            var course=(uphill+.4f*across).normalized;
            e.Local.ManualEntry((east-course.x*10)/OceanWorld.Radius,(north-course.z*10)/OceanWorld.Radius,
                deck+17,course*15+Vector3.down*23);
            e.StopTurn(Quaternion.LookRotation(course)*Quaternion.Euler(9,0,14));
            for(int i=0;i<30;i++) e.weather.Simulate(e,1f/60);
            Physics.SyncTransforms();
            e.HelmAction("Engine");
            yield return Tap(Key.I);
            Check(!e.EngineOn && e.VerticalSpeed< -15 && e.Local.ImpactCount==0,
                $"unpowered descent at {e.VerticalSpeed:F1} m/s before reaching the ridge");
            float limit=Time.time+1.5f;
            while(e.Local.ImpactCount==0 && Time.time<limit && !e.Lost) yield return null;
            var hit=e.Local.Position;
            var pose=e.Rotation;
            float start=Time.time;
            float angle=0;
            for(int i=0;i<120 && !e.Lost;i++)
            {
                yield return null;
                angle=Mathf.Max(angle,Quaternion.Angle(pose,e.Rotation));
            }
            float skid=Vector3.ProjectOnPlane(e.Local.Position-hit,Vector3.up).magnitude;
            Check(!e.EngineOn && !e.Lost && !e.damage.Debris && e.Local.ImpactCount>0 &&
                angle>5 && skid>.5f && e.damage.Integrity is >0 and <100,
                $"mountain crash after cutoff rotates {angle:F1}°, slides {skid:F2} m over {e.Local.ImpactCount} hits, {e.damage.Integrity:F1}% hull");
            while(e.Local.Active && !e.Lost && Time.time-start<28) yield return null;
            Check(!e.Local.Active && !e.Lost && !e.damage.Debris && e.Local.Velocity.magnitude<.1f &&
                e.Local.AngularVelocity.magnitude<.01f && e.Local.ImpactCount>1,
                $"wreck settles in {Time.time-start:F2}s at {e.Local.Position}, velocity {e.Local.Velocity}, spin {e.Local.AngularVelocity} after {e.Local.ImpactCount} contacts");
            e.damage.Service();
            e.StopTurn(Quaternion.identity);
        }

        // Belt, anchorage and touchdown at a fifth of the weakest planet's pull.
        static void CheckMoonFlight(Expedition e)
        {
            const int moon=OceanWorld.PlanetCount;
            var clock=BinarySystem.Time;
            int world=OceanWorld.World;
            var saved=e.Path;
            var attitude=e.Rotation;
            try
            {
                MoonChecks.Belt(e,Check);
                BinarySystem.Reset();
                OceanWorld.World=moon;
                e.StopTurn(Quaternion.identity);

                // Fall two metres, then come down far too hard.
                double x=0,z=0;
                bool found=false;
                for(int i=0;i<60000 && !found;i++)
                {
                    x=Math.Round(Math.Cos(i*2.39996)*(40+i*.5)/4)*4;
                    z=Math.Round(Math.Sin(i*2.39996)*(40+i*.5)/4)*4;
                    found=true;
                    for(int dx=-12;dx<=12 && found;dx+=4)
                    for(int dz=-16;dz<=16 && found;dz+=4)
                        found=OceanWorld.TryLand(x+dx,z+dz,out _,out var up) && up.y>.9993f;
                }
                Check(found,"moon has level ground near its meridian");
                OceanWorld.TryLand(x,z,out float deck,out _);
                float dt=1f/60,took=0;
                e.Local.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,deck+2,Vector3.zero);
                for(;took<12 && e.Local.Active;took+=dt)
                {
                    e.weather.Simulate(e,dt);
                    e.Local.Tick(e,Vector3.zero,dt,e.Rotation);
                }
                Check(!e.Local.Active && !e.Afloat && e.damage.LegsIntact==4 && took is >2.4f and <6,
                    $"a two metre drop on the moon takes {took:F2} s and the gear holds");
                int scars=ImpactField.Count;
                e.Local.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,deck+3,new Vector3(30,-28,0));
                for(int i=0;i<60 && ImpactField.Count==scars;i++)
                {
                    e.weather.Simulate(e,dt);
                    e.Local.Tick(e,Vector3.zero,dt,e.Rotation);
                }
                Check(ImpactField.Count>scars,"a hard landing digs into the regolith");
            }
            finally
            {
                e.damage.Service();
                BinarySystem.Reset(clock);
                typeof(Expedition).GetProperty("Path").SetValue(e,saved);
                typeof(Expedition).GetProperty("InOrbit").SetValue(e,false);
                OceanWorld.World=world;
                e.StopTurn(attitude);
                ImpactField.Reset();
                e.Debris.Draw(e);
            }
        }

        static void CheckOrbitalRocks(Expedition e)
        {
            var clock=BinarySystem.Time;
            int world=OceanWorld.World;
            var saved=e.Path;
            var field=e.Debris;
            try
            {
                field.Draw(e);
                Check(!e.InOrbit && field.VisibleCount==0,"orbital rocks stay out of the surface scene");
                BinarySystem.Reset();
                OceanWorld.World=1;
                const int altitude=112000;
                float circular=(float)Math.Sqrt(BinarySystem.Mu(1)/(OceanWorld.Radius+altitude));
                var local=new ProximityFlight();
                local.ManualEntry(Math.PI/6,Math.PI/4,altitude,Vector3.forward*circular);
                var path=local.Exit();
                typeof(Expedition).GetProperty("Path").SetValue(e,path);
                typeof(Expedition).GetProperty("InOrbit").SetValue(e,true);
                e.StopTurn(Quaternion.identity);
                field.Draw(e);
                var target=field.Nearest;
                Check(field.VisibleCount>100 && target.magnitude>field.NearestRadius && field.NearestRadius>0,
                    $"Ochre belt resolves {field.VisibleCount} rocks, nearest centre {target.magnitude:F1} m away");
                var chase=target.normalized*20+field.NearestVelocity;
                Check(path.Thrust(chase-path.LocalVelocity),"intercept selected rock at 20 m/s relative speed");
                int before=field.Impacts;
                float hull=e.damage.Integrity,impulse=0;
                for(int step=0;step<1300 && field.Impacts==before;step++)
                {
                    field.Before(e);
                    path.Advance(.1);
                    var incoming=path.LocalVelocity;
                    field.After(e);
                    impulse=(path.LocalVelocity-incoming).magnitude;
                }
                Check(field.Impacts==before+1 && impulse>1 && e.damage.Integrity<hull && !e.Lost,
                    $"physical orbital rock hit at {path.Epoch:F1} s changes velocity by {impulse:F1} m/s, {e.damage.Integrity:F1}% hull");
            }
            finally
            {
                e.damage.Service();
                BinarySystem.Reset(clock);
                OceanWorld.World=world;
                typeof(Expedition).GetProperty("Path").SetValue(e,saved);
                typeof(Expedition).GetProperty("InOrbit").SetValue(e,false);
                field.Draw(e);
                Check(field.VisibleCount==0,"returning to the surface clears the orbital rock field");
            }
        }

        static IEnumerator Collision(Expedition e)
        {
            Time.captureDeltaTime = 1f / 60;
            yield return new WaitForSeconds(.25f);
            e.Settings=new FlightSettings();
            CheckWeatherVolumes();
            CheckJetArrays();
            Station(e, Expedition.Station.Helm);
            yield return Tap(Key.I);
            yield return new WaitForSeconds(DriveResponse.StartSeconds+.2f);
            yield return Tap(Key.H);
            float launchTimeout=Time.time+5;
            while(e.Local.Lifting && Time.time<launchTimeout) yield return null;
            Check(!e.Local.Lifting,"vertical launch clears the ground");
            yield return new WaitForSeconds(1.5f);
            // A held hover banks into the wind. Release trim and aim along
            // the same level line that the collision check will raycast.
            e.SetLimiter(1);
            yield return Tap(Key.Z);
            Check(e.Cruising && !e.Holding,"Z cruises forward with no key held");
            e.StopTurn(Quaternion.identity);
            e.weather.Simulate(e,1f/60);
            Physics.SyncTransforms();

            // The lower bow strikes this ridge. A ray near the middle of the nose clears its crown.
            // Attach the calibrated obstruction to a streamed tile. Its pose
            // must follow the flight frame as the ship rotates and translates.
            var tile=Array.Find(Physics.RaycastAll(new(0,8,10),Vector3.down,24),
                h=>h.collider.name=="Ocean island").collider;
            Check(tile!=null,"streamed ground ahead of bow");
            var obstacle=GameObject.CreatePrimitive(PrimitiveType.Cube);
            obstacle.GetComponent<Renderer>().enabled=false;
            obstacle.GetComponent<BoxCollider>().enabled=false;
            var rock=obstacle.AddComponent<MeshCollider>();
            rock.sharedMesh=obstacle.GetComponent<MeshFilter>().sharedMesh;
            obstacle.transform.position=new(0,-2.55f,20.5f);
            obstacle.transform.localScale=new(5,6,1);
            obstacle.transform.SetParent(tile.transform,true);
            Physics.SyncTransforms();
            var bow = new Ray(new Vector3(0, .15f, 6.24f), Vector3.forward);
            if (!rock.Raycast(bow, out var hit, 20))
            {
                Check(false, $"lower bow misses basalt from {e.Local.Position} at {e.Attitude}");
                yield break;
            }
            float z = hit.point.z;
            Check(z > 18 && z < 24, $"basalt obstacle ahead at z={z:F1}");

            var skin = e.damage.skin.transform.Find("Hull").GetComponent<MeshFilter>();
            var original = ShipDetail.PhysicalMesh(skin);
            Check(e.damage.Integrity == 100 && e.Hovering, "undamaged hull before impact");
            yield return new WaitForSeconds(.25f);
            Check(e.Local.Velocity.z>1 && e.weather.exhaust.MainDrive>.1f,"cruise powers fixed rear engines and accelerates without W");
            yield return Tap(Key.F);
            float moving=e.Local.Velocity.z;
            yield return new WaitForSeconds(.48f);
            Check(e.Seat==Expedition.Station.Walking && e.Local.Velocity.z>moving && e.Cruising,
                "leaving the helm preserves sustained forward thrust");
            float peak = 0, deadline = Time.time + 4;
            while (e.damage.Integrity == 100 && Time.time < deadline)
            {
                peak = Mathf.Max(peak, e.Local.Velocity.z);
                yield return null;
            }
            Press();
            Check(peak > 10 && e.damage.Integrity < 100 && e.Local.Impact > 0,
                $"basalt collision at {peak:F1} m/s, {e.damage.Integrity:F1} hull remaining");
            var deformed=ShipDetail.PhysicalMesh(skin);
            Check(deformed != original && deformed.vertexCount > original.vertexCount &&
                skin.GetComponent<Renderer>().enabled, "impact visibly deformed the hull mesh");
            Check(GlassMatches(e.damage),"low basalt ledge dents the bow without cracking a window");
            e.damage.Service();
            // Put the same pinnacle just off the beam. Turning in place through
            // its flank must stop the bow even without a translation vector.
            Station(e,Expedition.Station.Helm);
            if(e.EngineOn) e.HelmAction("Engine");
            Check(!e.EngineOn,"unpowered before ocean entry");
            AtLandingSite(e,4);
            var beam=Quaternion.Euler(0,90,0);
            e.StopTurn(beam);
            e.weather.Simulate(e,1f/60);
            obstacle.transform.SetPositionAndRotation(Quaternion.Inverse(beam)*new Vector3(0,0,5),Quaternion.Inverse(beam));
            obstacle.transform.localScale=new(2,2,1);
            Physics.SyncTransforms();
            e.StopTurn(Quaternion.identity);
            var velocity=Vector3.zero;
            var travel=Vector3.zero;
            new HullSweep().Resolve(e,beam,ref velocity,ref travel,1);
            Check(Mathf.Abs(e.Attitude.x)>1 && !e.Lost,$"rotating bow stopped at {e.Attitude.x:F1} degrees");
            e.damage.Service();

            obstacle.SetActive(false);
            Object.Destroy(obstacle);
            CheckImpactSupport(e);
            CheckTerrainWarning(e);
            yield return CheckOverturnedExit(e);
            CheckTreePassage(e);
            yield return CheckBallisticContact(e);
            yield return CheckMountainCrash(e);
            e.Local.ManualEntry(144998,1.7,0);
            for(int i=0;i<30;i++) e.Local.Tick(e,Vector3.zero,.001f,e.Rotation);
            Check(e.Local.Position.y<144997.9f,"high-altitude sub-centimetre steps accumulate");

            CheckGroundObserver(e);
            CheckImpactScars(e);
            CheckBurial(e);
            CheckCloudLayers(e);
            CheckCloudsPastEdges(e);
            e.weather.Simulate(e,1f/60);
            // These teleports ran in one frame, before LateUpdate could
            // retire the mountainside trees from the crash test.
            e.weather.GetComponent<FloraField>().Refresh(true);
            // Inject a narrow, invisible rock beside the aft drive bank in an isolated pose.
            // The old central box misses a wing contact by over a metre.
            var block=GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.GetComponent<Renderer>().enabled=false;
            block.GetComponent<BoxCollider>().enabled=false;
            block.AddComponent<MeshCollider>().sharedMesh=block.GetComponent<MeshFilter>().sharedMesh;
            block.transform.localScale=Vector3.one*.15f;
            var swept=new HullSweep();
            var still=Vector3.zero;
            e.StopTurn(Quaternion.identity);
            foreach(float side in new[]{-1f,1f})
            {
                block.transform.position=new Vector3(side*4.32f,DriveLayout.Height,-7.5f);
                Physics.SyncTransforms();
                var drift=Vector3.right*side*1.4f;
                swept.Resolve(e,Quaternion.identity,ref still,ref drift,2);
                Check(drift.magnitude<1 && drift.magnitude>.2f,$"outer engine blocks side contact at {drift.x:F2} m");
                var glance=new Vector3(side*1.4f,0,1.35f);
                drift=glance;
                swept.Resolve(e,Quaternion.identity,ref still,ref drift,2);
                Check(Mathf.Abs(drift.x)>.2f && Mathf.Abs(drift.x)<1 && Mathf.Abs(drift.z-glance.z)<.03f,
                    $"glancing contact arrests the normal and retains tangent motion {drift}");
                var barrier=Object.Instantiate(block,new Vector3(side*4.16f,DriveLayout.Height,-4.55f),Quaternion.identity);
                Physics.SyncTransforms();
                drift=glance;
                swept.Resolve(e,Quaternion.identity,ref still,ref drift,2);
                Check(drift.z>.75f && drift.z<1.2f,$"secondary obstruction limits the slide to {drift}");
                barrier.SetActive(false);
                Object.Destroy(barrier);
            }
            block.transform.position=new Vector3(4.45f,DriveLayout.Height,-7.05f);
            Physics.SyncTransforms();
            e.StopTurn(Quaternion.Euler(0,-15,0));
            var zero=Vector3.zero;
            swept.Resolve(e,Quaternion.identity,ref still,ref zero,3);
            Check(e.Attitude.x> -14 && e.Attitude.x< -1,$"aft bank bounds rotation at {e.Attitude.x:F1} degrees");
            e.StopTurn(Quaternion.identity);
            CheckGlazingSweeps(e,swept,block.transform);
            CheckWaterContact(e,block.transform);
            // The same swept fixture now represents a log across the keel.
            // Measure spring equilibrium without the log, then sample it in the approach frame.
            block.SetActive(false);
            e.StopTurn(Quaternion.identity);
            e.Local.ManualEntry(0,1000/OceanWorld.Radius,0,Vector3.zero);
            var up=Vector3.up;
            swept.FitLandingPlane(e,e.Rotation,0,ref up);
            float baseHeight=swept.Floor(e,0,up);
            e.Local.ManualEntry(0,1000/OceanWorld.Radius,baseHeight+.095f,Vector3.down);
            block.AddComponent<FloraTrunk>();
            block.transform.SetPositionAndRotation(new Vector3(0,-.75f,0),Quaternion.Euler(0,0,90));
            block.SetActive(true);
            Physics.SyncTransforms();
            swept.FitLandingPlane(e,e.Rotation,0,ref up);
            var approach=Vector3.down*.08f;
            swept.Resolve(e,e.Rotation,ref still,ref approach,.1f);
            // As in ProximityFlight, the sweep leaves bearing surfaces to GroundContact.
            float supported=swept.GroundContact(e,up,0,out var keel,out _,out _);
            Check(supported>baseHeight+.04f && supported<baseHeight+.09f &&
                e.Local.Position.y+approach.y<=supported &&
                Mathf.Abs(supported+keel.y-e.Local.Position.y-block.GetComponent<MeshCollider>().bounds.max.y)<.001f,
                $"fallen wood supports the keel within suspension travel (rise {supported-baseHeight:F4} m, keel {keel.y:F4} m)");
            block.SetActive(false);
            Object.Destroy(block);
            swept.FitLandingPlane(e,e.Rotation,0,ref up);
            var lift=Vector3.up*.2f;
            swept.Resolve(e,e.Rotation,ref still,ref lift,.1f);
            Check(Mathf.Abs(swept.Floor(e,0,up)-baseHeight)<.001f,"departure releases the log contact");
            Check(Mathf.Abs(HullSweep.GroundOffset(Vector3.up,true))<.001f &&
                HullSweep.GroundOffset(Vector3.right,true)>2.25f,"ground contact follows deployed feet and wide shoulders");
            float dorsal=HullSweep.GroundOffset(Vector3.down,false)-LandingGear.Feet[0].y;
            Check(dorsal is >=3.24f and <3.28f,$"inverted collision reaches dorsal heat exchanger at {dorsal:F3} m");

            CheckBallisticWaterEntry(e);
            CheckEmptyAir(e);
            int marksBeforeSplash=ImpactField.Count;
            // Ballistic impact from 18 m, well clear of the landing site.
            e.StopTurn(Quaternion.identity);
            e.Local.ManualEntry(18,1000/OceanWorld.Radius,0);
            e.weather.Simulate(e,1f/60);
            float depth=0;
            for(int i=0;i<480;i++)
            {
                e.Local.Tick(e,Vector3.zero,1f/60,e.Rotation);
                if(e.Local.Offshore) depth=Mathf.Min(e.Local.Position.y-e.Local.WaveHeight,depth);
            }
            Check(depth< -1 && !e.Lost && e.damage.Integrity<100,$"hard ocean entry immerses hull {depth:F2} m");
            Check(e.Afloat && Mathf.Abs(e.Local.Position.y-e.Local.WaveHeight)<.25f,"buoyancy recovers to the moving waterline");
            Check(e.damage.CanSeal && !e.damage.GlassOpen && e.damage.LegsIntact==4 &&
                ImpactField.Count==marksBeforeSplash,"splashdown preserves pressure and attachments and leaves no crater");
            e.damage.Service();
            yield return CheckWaterDrift(e);
            e.damage.Touchdown(86,Vector3.down,true,true);
            Check(e.damage.CanSeal && e.damage.Integrity>=87 && !e.damage.Debris &&
                !e.damage.GlassOpen,"high-speed inverted water slap cannot puncture hull");
            e.damage.Service();
            e.damage.SolarExposure(SolarSystem.Surface(0,0,0,0,0),60);
            Check(e.damage.Integrity==100,"ordinary daylight cannot burn through thermal protection");
            var star=SolarSystem.Centre(0);
            var close=SolarSystem.At(star+new Unity.Mathematics.double3(.25*SolarSystem.Distance,0,0),0);
            e.damage.SolarExposure(close,1);
            Check(e.damage.Integrity<99 && !e.Lost && e.damage.CanSeal,
                $"high stellar flux {close.Flux:F0} W/m² heats the intact hull, {e.damage.Integrity:F1} integrity");
            e.damage.Service();
            yield return CheckStructuralFailure(e);
            yield return CheckDryWash(e);
            CheckOrbitalRocks(e);
            CheckMoonFlight(e);
            CheckFaunaStrike(e);
            yield return CheckValleyJump(e);
            CheckStormExposure(e);
            e.damage.SolarExposure(SolarSystem.At(star,0),1);
            Check(e.Lost && e.damage.Debris && e.damage.Debris.Count>10,"entering the photosphere destroys the vessel");
            yield return new WaitForFixedUpdate();
            Check(skin.GetComponent<Renderer>().forceRenderingOff,"intact hull removed after breakup");
            // A press made right after a physics step would be seen by two frames
            // and undo itself. Start it where every other press starts.
            yield return null;
            yield return Tap(Key.Escape);
            Check(e.Lost && e.Paused,$"Escape reaches Quit during hull breakup, lost {e.Lost} paused {e.Paused} active {e.isActiveAndEnabled} "+
                $"map {e.Map.Open} pack {e.Pack.Open} weather {e.weather.DebugPanel.Open} crew {e.Crew?.MenuOpen} keys {Keyboard.current==keyboard}");
            InputSystem.RemoveDevice(keyboard);
            SessionState.SetBool(Running, false);
            Debug.Log("PASS completed");
            EditorApplication.Exit(0);
        }
    }
}

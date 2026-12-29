#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // The rover in the real game, on the ground it landed on. Copied beside the
    // runtime by Look/render.sh. rover-look takes stills, rover-drive drives it
    // through the keyboard and measures the ride, rover-ditch hangs a wheel and
    // rover-sand looks back along the four tracks of a turn. rover-shoot is the
    // portrait: beside the trike in low sun on sand. rover-rain and rover-hold
    // show it wet, and stowed with the trike. rover-levels compares its meshes.
    // rover-near is what the driver and someone standing beside them see, by day
    // and by its own lamps.
    public static class RoverViews
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        static Expedition game;
        static Drover rover;
        static Func<string,Vector3,Vector3,float,IEnumerator> shot;
        static Func<int,IEnumerator> frames;
        static Action<string> save;

        static void Press(params Key[] keys)
        {
            InputSystem.QueueStateEvent(Keyboard.current,new KeyboardState(keys));
            InputSystem.Update();
        }

        static void Log(FormattableString text) => Debug.Log("LOOK rover "+FormattableString.Invariant(text));

        public static IEnumerator Run(Expedition owner,string views,Func<string,Vector3,Vector3,float,IEnumerator> photograph,Func<int,IEnumerator> wait,Action<string> still)
        {
            (game,shot,frames,save)=(owner,photograph,wait,still);
            bool Wanted(string label) => Array.IndexOf(views.Split(','),label)>=0;
            rover=game.Drover ?? throw new InvalidOperationException($"No Drover aboard. Set HELIOPAUSE_SHIP=Dray for {views}.");
            if(views=="rover-exit") { yield return Dismounts(); yield break; }
            if(!VehicleChecks.Outside(game,rover)) throw new InvalidOperationException("No room for a rover");
            game.GetComponent<CharacterController>().enabled=false;
            yield return frames(20);
            if(Wanted("rover-look")) yield return Look();
            yield return Board();
            if(Wanted("rover-look")) yield return Seat();
            if(Wanted("rover-ditch")) yield return Ditch();
            if(Wanted("rover-drive")) yield return Drive();
            if(Wanted("rover-sand")) yield return Sand();
            if(Wanted("rover-rain")) yield return Rain();
            if(Wanted("rover-shoot")) yield return Shoot();
            if(Wanted("rover-levels")) yield return Levels();
            if(Wanted("rover-near")) yield return Near();
            if(Wanted("rover-hold")) yield return Stowed();
        }

        static IEnumerator Around(string label,params (string name,Vector3 eye,Vector3 target,float fov)[] views)
        {
            // Driving updates helmet visibility every frame until Photograph freezes the game.
            var shell=rover.Riding ? rover.Helmet.GetComponent<MeshRenderer>() : null;
            try
            {
                foreach(var (name,eye,target,fov) in views)
                {
                    SuitRig.SetHelmetView(shell,true);
                    yield return shot(label+"-"+name,rover.Root.TransformPoint(eye),rover.Root.TransformPoint(target),fov);
                }
            }
            finally
            {
                SuitRig.SetHelmetView(shell,rover.Beheld);
            }
        }

        static IEnumerator Look()
        {
            rover.Stow(0,37,1,FreightKind.Trade);
            rover.Stow(1,20);
            yield return frames(20);
            yield return Around("rover",("side",new(-4.2f,1.5f,.4f),new(0,.6f,0),44f),("front",new(-2.6f,1.5f,3.3f),new(0,.6f,.1f),44f),
                ("bed",new(1.9f,1.9f,-2.7f),new(0,.7f,-.4f),46f),("wheel",new(-1.9f,.8f,1.7f),new(-.62f,.40f,.86f),40f));
            // Beside the trike, for size.
            var trike=game.Trike;
            var home=(trike.Root.position,trike.Root.rotation);
            trike.Park(rover.Root.TransformPoint(-2.3f,.3f,0),rover.Root.eulerAngles.y);
            yield return frames(10);
            yield return Around("rover",("trike",new(-3.6f,2.1f,4.6f),new(-1.1f,.6f,0),48f));
            trike.Place(home.Item1,home.Item2);
            rover.Stow(1,0);
        }

        static void Mount(Vehicle vehicle)
        {
            var side=vehicle.Root.TransformPoint(1.75f,0,0);
            game.GetComponent<CharacterController>().enabled=false;
            game.transform.position=side;
            game.eyes.transform.position=side+vehicle.Root.up*1.5f;
            game.eyes.transform.LookAt(vehicle.Root.TransformPoint(0,.7f,0));
            Physics.SyncTransforms();
            game.Mount(vehicle);
            if(!vehicle.Riding) throw new InvalidOperationException("Could not take the seat");
        }

        static IEnumerator Board()
        {
            Mount(rover);
            Press();
            yield return frames(3);
            Press(Key.I);
            yield return frames(1);
            Press(Key.L);
            yield return frames(1);
            Press();
            yield return frames(30);
        }

        // Four walls on a level patch. Shorten the walls to leave a gap at
        // each corner, still blocking all six side steps and both end steps.
        static IEnumerator Dismounts()
        {
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            var level=Quaternion.FromToRotation(Vector3.up,up);
            var field=VehicleChecks.Lay("Ocean island",(x,z)=>0,12,-6,12,.25f,new(80,22,-20),level);
            var motor=game.GetComponent<CharacterController>();
            float radius=motor.radius+motor.skinWidth+.015f;
            foreach(var vehicle in new Vehicle[]{game.Trike,rover})
            {
                var root=vehicle.Root;
                var spec=vehicle.Spec;
                void Check(bool ok,string result)
                {
                    Log($"{spec.Callsign} {result}, riding {vehicle.Riding}, speed {vehicle.Speed:F2}, message '{game.Message}'");
                    if(!ok) throw new InvalidOperationException(spec.Callsign+" failed: "+result);
                }
                Check(vehicle.Place(field.transform.TransformPoint(0,.01f,0),level),"parked on test patch");
                Mount(vehicle);
                Press();
                yield return frames(4);
                Press(Key.I);
                yield return frames(1);
                Press(Key.W);
                for(int i=0;i<90 && vehicle.Speed<1;i++) yield return frames(1);
                Check(vehicle.Speed>=1,"moving");
                Press(Key.W,Key.F);
                yield return frames(1);
                Check(vehicle.Riding && game.Message.Contains("Brake"),"refused moving exit");
                Press(Key.Space);
                yield return frames(30);
                Press(Key.F);
                yield return frames(1);
                var first=root.InverseTransformPoint(vehicle.Exit);
                Check(!Vehicle.ExitRefusal(game.Message),"cleared brake warning");
                Check(!vehicle.Riding && game.Seat==Expedition.Station.Walking &&
                    Mathf.Abs(first.x-spec.Shape.SideExit-radius)<.06f &&
                    Mathf.Abs(first.z+spec.Shape.ExitStep)<.06f,$"ordinary exit {first:F3}");
                Press();
                yield return frames(2);
                Mount(vehicle);
                yield return frames(4);
                var walls=new GameObject("Exit test walls").transform;
                walls.SetPositionAndRotation(root.position,root.rotation);
                for(int i=0;i<4;i++)
                {
                    var wall=GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
                    wall.SetParent(walls,false);
                    wall.GetComponent<Renderer>().sharedMaterial=field.GetComponent<Renderer>().sharedMaterial;
                    wall.localRotation=Quaternion.Euler(0,90*i,0);
                    wall.localPosition=Vector3.up*1.15f+wall.localRotation*Vector3.forward*
                        (radius+(i%2==0?spec.Shape.EndExit:spec.Shape.SideExit));
                    wall.localScale=new(5,2.4f,.12f);
                }
                Press(Key.F);
                yield return frames(1);
                Check(vehicle.Riding && game.Message.Contains("clear ground"),"refused exit through solid walls");
                Press();
                yield return frames(2);
                for(int i=0;i<4;i++) walls.GetChild(i).localScale=new(i%2==0?.30f:1.4f*spec.Shape.ExitStep,2.4f,.12f);
                Physics.SyncTransforms();
                Press(Key.F);
                yield return frames(1);
                var local=walls.InverseTransformPoint(vehicle.Exit);
                Check(!Vehicle.ExitRefusal(game.Message),"cleared obstruction warning");
                Check(!vehicle.Riding && game.Seat==Expedition.Station.Walking && Mathf.Abs(local.x)>.3f &&
                    Mathf.Abs(local.z)>.7f,$"corner exit {local:F3}");
                var chest=vehicle.Exit+up*.65f;
                var chassis=root.GetComponent<BoxCollider>();
                float gap=Vector3.Distance(chest,chassis.ClosestPoint(chest));
                foreach(var wall in walls.GetComponentsInChildren<BoxCollider>())
                    gap=Mathf.Min(gap,Vector3.Distance(chest,wall.ClosestPoint(chest)));
                Check(chassis.enabled && gap>=radius-.001f,$"clear of chassis and walls by {gap-radius:F3} m");
                Press();
                yield return frames(40);
                float drift=Vector3.Distance(game.transform.position,vehicle.Exit);
                Check(!game.Lost && game.Feet.Grounded && drift<.24f,$"stood clear, settled {drift:F3} m");
                save("rover-exit-"+spec.Callsign);
                Object.DestroyImmediate(walls.gameObject);
                Mount(vehicle);
                yield return frames(4);
                const string news="Cargo delivered";
                game.Tell(news);
                Press(Key.F);
                yield return frames(1);
                Check(!vehicle.Riding && game.Message==news,"preserved unrelated notice");
                Press();
                yield return frames(2);
                vehicle.Return();
            }
            Object.DestroyImmediate(field);
        }

        static IEnumerator Seat()
        {
            save("rover-eyes");
            yield return Around("rover",("driver",new(-2.5f,1.7f,1.9f),new(0,.85f,0),44f));
        }

        // The driver's own eyes and hands across the open country, looking back
        // at the tracks at the end.
        static IEnumerator Drive()
        {
            var springs=rover.Frame.Springs;
            float was=0,rate=0,worst=0,sum=0,lift=0,lean=0,far=0;
            int n=0,aloft=0,flying=0,over=0,stopped=0,slow=0;
            var last=rover.Root.position;
            var random=new System.Random(4);
            Key[] hands={Key.W};
            for(int i=0;i<30*75;i++)
            {
                if(i%40==0)
                {
                    int pick=random.Next(6);
                    hands=pick==0?new[]{Key.W,Key.A}:pick==1?new[]{Key.W,Key.D}:new[]{Key.W};
                }
                // Back out of whatever it met and turn away.
                if(rover.Guide.Contains("blocked")) { stopped++; slow=45; }
                Press(slow-->0?new[]{Key.S,Key.A}:hands);
                yield return frames(1);
                if(rover.Loose) { over++; Press(); yield return frames(150); if(rover.Loose) { Log($"rolled over and stayed there at {rover.Root.position:F1}"); break; } }
                var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
                float eye=Vector3.Dot(game.eyes.transform.position,up), now=(eye-was)*30, accel=(now-rate)*30;
                (was,rate)=(eye,now);
                far+=Vector3.Distance(last,rover.Root.position);
                last=rover.Root.position;
                if(i<20) continue;
                n++;
                sum+=accel*accel;
                worst=Mathf.Max(worst,Mathf.Abs(accel));
                int off=0;
                for(int k=0;k<4;k++) if(springs[k].Load<=0) off++;
                if(off>0) aloft++;
                if(off==4) flying++;
                lift=Mathf.Max(lift,springs.Heave);
                lean=Mathf.Max(lean,Vector3.Angle(rover.Frame.Body.up,up));
                if(i is 200 or 700 or 1400) save("rover-drive-"+i);
                if(i==330)
                {
                    // Four wheels, four tracks, the rear pair in or beside the front.
                    var ruts=game.GetComponent<Footprints>().Vehicle(0);
                    Log($"tracks {1000*ruts.Depth(0):F0} {1000*ruts.Depth(1):F0} {1000*ruts.Depth(2):F0} {1000*ruts.Depth(3):F0} mm deep");
                    Press();
                    yield return Around("rover",("ruts",new(1.4f,2.4f,-1.2f),new(0,0,-6.5f),58f));
                    last=rover.Root.position;
                }
                if(new Vector2(last.x,last.z).magnitude>420) break;
            }
            Log($"drove {far:F0} m in {n/30f:F0} s on {OceanWorld.Name(OceanWorld.World)}, a wheel light {100f*aloft/n:F0} percent, all four {100f*flying/n:F0}, eye acceleration {Mathf.Sqrt(sum/n):F2} rms {worst:F1} worst m/s2, body lifts {1000*lift:F0} mm, tilt {lean:F0} deg, met something in {stopped} frames, rolled over {over} times, charge {rover.ChargeKWh:F2} kWh");
            Press(Key.Space);
            yield return frames(60);
            Press();
            yield return Around("rover",("tracks",new(.8f,2.6f,2.2f),new(0,0,-6),58f));
        }

        // The driver gets off and out of the picture.
        static IEnumerator Alight()
        {
            rover.ReleaseRider();
            yield return frames(5);
            game.suit.gameObject.SetActive(false);
        }

        // Turn the clock until the sun stands about this high over the site.
        static IEnumerator Sun(float degrees)
        {
            double best=0;
            float off=float.PositiveInfinity;
            for(double t=0;t<SolarSystem.Period;t+=SolarSystem.Period/3000)
            {
                var star=SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,game.Local.Position.y,BinarySystem.Time+t);
                float error=Mathf.Abs(Mathf.Asin(star.Direction.y)*Mathf.Rad2Deg-degrees);
                if((degrees<0 || star.Visibility>.99f) && error<off) (off,best)=(error,t);
            }
            BinarySystem.Reset(BinarySystem.Time+best);
            yield return frames(8);
        }

        static IEnumerator Shoot()
        {
            yield return Desert();
            yield return Sun(13);
            var light=Quaternion.Inverse(game.Rotation)*Vector3.up;
            light=Vector3.ProjectOnPlane(-RenderSettings.sun.transform.forward,light);
            // Its port bow to the sun.
            float yaw=Mathf.Atan2(light.x,light.z)*Mathf.Rad2Deg+48;
            rover.Stow(0,37,1,FreightKind.Trade);
            rover.Stow(1,21,1,FreightKind.Wildlife);
            for(int ring=0;ring<8 && !rover.Park(rover.Root.position+rover.Root.right*(.5f*ring),yaw);ring++) yield return frames(1);
            for(int i=0;i<40;i++) { Press(i<14?new[]{Key.D}:Array.Empty<Key>()); yield return frames(1); }
            yield return Around("shoot",("front",new(-2.9f,1.15f,3.5f),new(0,.66f,.05f),38f),("rear",new(-3.0f,1.75f,-3.3f),new(0,.70f,-.15f),38f),
                ("side",new(-4.6f,1.05f,.1f),new(0,.72f,0),36f),("low",new(-1.7f,.42f,3.0f),new(-.05f,.62f,.4f),44f),
                ("wheel",new(-1.75f,.72f,1.95f),new(-.46f,.40f,.90f),34f),("spring",new(-1.05f,.80f,1.75f),new(-.30f,.45f,.88f),36f),
                ("cab",new(-1.35f,1.35f,.75f),new(-.02f,.78f,.10f),44f),("tail",new(-1.0f,1.05f,-2.35f),new(-.05f,.60f,-1.0f),42f),
                ("bottles",new(1.35f,1.45f,.75f),new(.10f,.98f,-.55f),44f),("bed",new(1.5f,1.75f,-2.3f),new(0,.85f,-.85f),44f),("pedals",new(-.75f,.95f,.10f),new(-.05f,.42f,.70f),52f));
            yield return frames(6);
            save("shoot-seat");
            for(int i=0;i<20;i++) { Press(Key.W,Key.A); yield return frames(1); }
            save("shoot-seat-turning");
            Press(Key.Space);
            yield return frames(60);
            Press();
            yield return Alight();
            var trike=game.Trike;
            var home=(trike.Root.position,trike.Root.rotation);
            for(int k=0;k<6 && !trike.Park(rover.Root.TransformPoint(1.9f+.2f*k,.3f,.1f),rover.Root.eulerAngles.y+4);k++) yield return frames(1);
            yield return frames(20);
            yield return Around("shoot",("trike",new(-2.6f,1.35f,5.0f),new(.85f,.62f,0),40f),("trike-rear",new(-2.2f,1.9f,-4.6f),new(.85f,.60f,0),40f),
                ("far",new(-9,2.2f,12),new(.6f,.7f,0),24f));
            trike.Place(home.Item1,home.Item2);
        }

        static IEnumerator Near()
        {
            yield return Desert();
            rover.Stow(0,37,1,FreightKind.Trade);
            rover.Stow(1,20);
            foreach(var (name,hands) in new[]{("ahead",Array.Empty<Key>()),("lock-left",new[]{Key.A}),("lock-right",new[]{Key.D})})
            {
                for(int i=0;i<40;i++) { Press(hands); yield return frames(1); }
                save("near-seat-"+name);
            }
            Press();
            yield return frames(40);
            typeof(Expedition).GetField("pitch",Hidden).SetValue(game,60f);
            yield return frames(8);
            save("near-seat-down");
            typeof(Expedition).GetField("pitch",Hidden).SetValue(game,20f);
            yield return Around("near",("over",new(-1.35f,1.62f,-.1f),new(.1f,.5f,.2f),64f),("hip",new(1.15f,1.15f,.15f),new(0,.62f,-.05f),50f),
                ("lap",new(.42f,1.62f,.42f),new(0,.68f,-.05f),40f),("back",new(1.5f,1.0f,-.05f),new(0,.88f,-.35f),40f),
                ("hose",new(1.05f,1.60f,-.95f),new(.22f,1.15f,-.45f),40f),("hose-over",new(.35f,1.95f,.15f),new(.20f,1.15f,-.48f),44f));
            yield return Sun(-25);
            yield return frames(40);
            save("near-night-seat");
            yield return Around("near",("night-front",new(-2.6f,1.62f,4.2f),new(0,.6f,.3f),56f),("night-rear",new(-2.4f,1.9f,-4.2f),new(0,.6f,0),56f));
        }

        static IEnumerator Rain()
        {
            if(!game.weather.DebugPanel.Set(game,WeatherPreset.Rain)) throw new InvalidOperationException("Rain unavailable");
            yield return frames(420);
            yield return Around("rain",("front",new(-2.8f,1.35f,3.3f),new(0,.68f,.05f),40f),("cowl",new(-1.0f,1.25f,1.9f),new(0,.66f,.7f),40f));
            save("rain-seat");
        }

        // Each level of detail near by, then on both sides of the distance where
        // the game changes from one to the next. Those pairs should look alike.
        static IEnumerator Levels()
        {
            var detail=rover.Root.GetComponent<VehicleDetail>();
            detail.enabled=false;
            void Force(int level) => detail.Refresh(rover.Root.position+rover.Root.up*1000,level==0?0:1.25f*detail.Slack[level]/900);
            for(int level=0;level<detail.Slack.Length;level++)
            {
                Force(level);
                // The very next frame, in case a change leaves a gap.
                yield return frames(1);
                save("level-new-"+level);
                var (triangles,batches)=detail.Cost();
                Log($"level {level}: {triangles} triangles in {batches} batches");
                yield return Around("level",(level.ToString(),new(-2.6f,1.25f,3.2f),new(0,.66f,.05f),40f));
            }
            float grain=2000*Mathf.Tan(32*Mathf.Deg2Rad)/1466;
            for(int level=1;level<detail.Slack.Length;level++)
            {
                // Zoomed in fourfold on what is seen at the usual field of view.
                float far=detail.Slack[level]*1.12f/(.9f*grain)+1.2f;
                var eye=new Vector3(.60f,.22f,.77f)*far+Vector3.up*.6f;
                foreach(int shown in new[]{level-1,level})
                {
                    Force(shown);
                    yield return Around("level",($"change-{level}-at-{far:F0}m-shows-{shown}",eye,new(0,.7f,0),2*Mathf.Atan(1.7f/far)*Mathf.Rad2Deg));
                }
            }
            detail.enabled=true;
        }

        // Both in their berths with a load on the bed, then on their service lines.
        static IEnumerator Stowed()
        {
            yield return Alight();
            var trike=game.Trike;
            var home=(rover.Root.position,rover.Root.rotation);
            trike.Return();
            rover.Return();
            rover.Stow(0,37,1,FreightKind.Trade);
            rover.Stow(1,21,.6f,FreightKind.Wildlife);
            yield return frames(40);
            Log($"in the hold: both inside {rover.Docked && trike.Docked}, crowded {rover.Crowded || trike.Crowded}");
            IEnumerator Shot(string label,Vector3 eye,Vector3 at,float fov) => shot("hold-"+label,eye,at,fov);
            yield return Shot("aft",new(1.75f,1.75f,-17.0f),new(-.65f,.60f,-14.6f),62);
            yield return Shot("fore",new(1.1f,1.70f,-10.3f),new(-.6f,.55f,-14.4f),58);
            yield return Shot("walker",new(1.0f,1.62f,-15.6f),new(-.75f,.70f,-14.4f),66);
            trike.ToggleService();
            rover.ToggleService();
            yield return frames(20);
            yield return Shot("service",new(.95f,1.75f,-15.0f),new(-1.2f,1.0f,-13.6f),70);
            yield return Shot("inlet",new(-1.75f,1.45f,-12.1f),new(-.88f,.85f,-12.9f),50);
            trike.DisconnectService();
            rover.DisconnectService();
            rover.Stow(0,0);
            rover.Stow(1,0);
            rover.Place(home.Item1,home.Item2);
        }

        // Open sand on another world, where a track shows best.
        static IEnumerator Desert()
        {
            if(!RutChecks.Seek(1,GroundBed.Kind.Sand,out var site,out var stand)) throw new InvalidOperationException("No sand");
            game.enabled=false;
            game.Local.Park(site);
            game.StopTurn(site.Pose);
            game.enabled=true;
            yield return frames(60);
            rover.Stow(0,0);
            for(int ring=0;ring<8 && !rover.Park(Quaternion.Inverse(game.Rotation)*new Vector3(stand.x+ring,0,stand.y+ring),20);ring++) yield return frames(1);
            yield return frames(20);
        }

        static IEnumerator Sand()
        {
            yield return Desert();
            for(int i=0;i<75;i++) { Press(Key.W); yield return frames(1); }
            for(int i=0;i<36;i++) { Press(Key.W,Key.A); yield return frames(1); }
            Press(Key.Space);
            yield return frames(45);
            Press();
            var ruts=game.GetComponent<Footprints>().Vehicle(0);
            Log($"sand tracks {1000*ruts.Depth(0):F0} {1000*ruts.Depth(1):F0} {1000*ruts.Depth(2):F0} {1000*ruts.Depth(3):F0} mm deep at {rover.Root.position:F1}");
            yield return Around("rover",("sand",new(1.6f,2.8f,2.4f),new(.8f,0,-4.5f),62f));
        }

        // A made field clear of the scenery with one trench across it.
        static IEnumerator Ditch()
        {
            static float Trench(float x,float z) => -.55f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.30f,.22f,Mathf.Abs((z-12-.6f*x)*.857f)));
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            var level=Quaternion.FromToRotation(Vector3.up,up)*Quaternion.Euler(0,60,0);
            var home=(rover.Root.position,rover.Root.rotation);
            var field=VehicleChecks.Lay("Ocean island",Trench,24,-6,40,.06f,new Vector3(80,22,-20),level);
            Physics.SyncTransforms();
            rover.Place(field.transform.TransformPoint(0,.01f,7),level);
            yield return frames(10);
            for(int i=0;i<400 && rover.Frame.Springs[0].Airborne<.05f;i++)
            {
                Press(rover.Speed<1?new[]{Key.W}:Array.Empty<Key>());
                yield return frames(1);
            }
            Press(Key.Space);
            yield return frames(60);
            Press();
            Log($"port front wheel hangs {1000*rover.Frame.Springs[0].Airborne:F0} mm clear");
            yield return Around("rover",("ditch",new(-2.7f,.9f,2.9f),new(-.2f,.35f,.4f),44f));
            typeof(Vehicle).GetMethod("Overturn",Hidden).Invoke(rover,null);
            rover.Root.SetPositionAndRotation(field.transform.TransformPoint(0,1.5f,22),level*Quaternion.Euler(3,0,80));
            for(int i=0;i<400 && !rover.Resting;i++) yield return frames(1);
            yield return Around("rover",("over",new(3.4f,2.2f,2.8f),new(0,.6f,0),46f));
            Object.DestroyImmediate(field);
            typeof(Vehicle).GetMethod("Rest",Hidden).Invoke(rover,new object[]{home.Item1,home.Item2});
            yield return frames(20);
        }
    }
}
#endif

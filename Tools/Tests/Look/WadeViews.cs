using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // Into the water and out again, on foot and on the trike. Strips from the
    // side, from the wearer's eyes and from under the surface.
    public static partial class LookViews
    {
        // A hull and a pair of boots, dropped over the same deep water. The
        // broken lead must survive the save and the host log, and be swimmable.
        static IEnumerator CrossIce()
        {
            AudioListener.volume=0;
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            Set(game,"InOrbit",false);
            Set(game,"GearDown",false);
            Set(game,"EngineOn",false);
            Set(game,"EngineSpool",0f);
            OceanWorld.World=PackIce.Rime;
            const double x=-202,z=400000;
            double r=OceanWorld.Radius;
            var ice=game.Waters.Ice;
            Expect(WorldClimate.SeaIce(PackIce.Rime,x/r,z/r)>.99f && OceanWorld.IntactHeight(x,z)<-8,"deep frozen test site");
            game.Local.ManualEntry(x/r,z/r,3.5f,Vector3.down);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            yield return Frames(240);
            Expect(game.Afloat && !ice.Bears(x,z) && GroundLog.Order.Count>0 && GroundLog.Order.TrueForAll(e=>e.Ice) &&
                ImpactField.Strokes(PackIce.Rime)==0,"the ship broke ice without digging up the bed");
            yield return Film("ice-afloat",new Vector3(11,7.5f,11),Vector3.zero,55);

            Vector3 Spot()
            {
                var p=game.Rotation*game.transform.position;
                return new Vector3((float)(game.Latitude*r-x+p.x),p.y+game.Local.Position.y+OpenOcean.Draft,(float)(game.SurfaceAngle*r-z+p.z));
            }
            void PlaceAt(float east,float yaw) => Board(Quaternion.Inverse(game.Rotation)*
                new Vector3((float)(x+east-game.Latitude*r),.44f-game.Local.Position.y,(float)(z-game.SurfaceAngle*r)),yaw,20);
            if(game.ObservedHull==ShipType.Swift)
            {
                Board(game.ObservedHull.Side.Landing,90,16);
                yield return Frames(25);
                game.OpenToSpace();
                yield return Frames(315);
                Expect(game.HatchAperture>.99f,"the side hatch opened onto the floes");
                Press(Key.W);
                yield return Frames(48);
                Expect(game.Outside && game.Feet.OnPack,"the pilot walked straight off the steps");
                yield return Film("ice-door",new Vector3(5,1.9f,5),new Vector3(3,.56f,0),55);
                yield return Frames(112);
                Press();
                Face(270,20);
                yield return Frames(20);
            }
            else
            {
                PlaceAt(14,270);
                yield return Frames(165);
            }
            Expect(game.Feet.OnPack && !game.Feet.Swimming && Mathf.Abs(Spot().y)<.05f,"boots land on the visible sheet");
            yield return Film("ice-standing",game.transform.position+new Vector3(4,2.5f,-2),game.transform.position+Vector3.up*.75f,54);
            var start=Spot();
            Press(Key.W);
            yield return Frames(48);
            Press();
            yield return Frames(12);
            var end=Spot();
            Expect(game.Feet.OnPack && start.x-end.x>3,"the pilot crossed the sheet");
            yield return Tap(Key.Space);
            float apex=0;
            for(int i=0;i<170;i++) { yield return Frames(1); apex=Mathf.Max(apex,Spot().y); }
            Expect(apex>.5f && game.Feet.OnPack && (Spot()-end).magnitude<.25f,"the jump returned to the ice");
            Debug.Log($"ICE afloat={game.Afloat} cuts={GroundLog.Order.Count} stood={start:F3} walked={end:F3} jumped={apex:F2} landed={Spot():F3}");
            IceHistory(ice,x,z);
            Expect(ice.Bears(x+14,z) && !ice.Bears(x+23,z),"between the two ships the sheet is intact");
            PlaceAt(23,90);
            yield return Frames(126);
            float depth=game.Feet.Water;
            Expect(game.Feet.Swimming && depth>1,"the second opening holds water");
            var low=game.transform.position+Up*.12f;
            yield return Snap("ice-below",low,low+Vector3.right*2+Up,62);
            Press(Key.W,Key.Space);
            for(int i=0;i<270 && game.Feet.Water>.3f;i++) yield return Frames(1);
            Press(Key.W);
            yield return Frames(30);
            Press();
            yield return Frames(60);
            Expect(game.Feet.OnPack && !game.Feet.Swimming,"the swimmer climbed onto the ice");
            Debug.Log($"ICE swim depth={depth:F2} end={Spot():F3} dry={game.Feet.OnPack}");
            yield return Film("ice-broken",game.transform.position+new Vector3(10,6,-4),game.transform.position+Vector3.left*6,54);

            // Return to open sea without reloading the scene.
            int before=GroundLog.Order.Count;
            Board(Vector3.zero,0,0);
            OceanWorld.World=0;
            game.Local.ManualEntry(0,2800/OceanWorld.Radius,2,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            yield return Frames(240);
            Board(Quaternion.Inverse(game.Rotation)*new Vector3(12,.55f,0),270,20);
            yield return Frames(105);
            Debug.Log($"ICE Vesper afloat={game.Afloat} swimming={game.Feet.Swimming} water={game.Feet.Water:F2} cuts={GroundLog.Order.Count}");
            Expect(game.Afloat && game.Feet.Swimming && !ice.Bears(x,z) && GroundLog.Order.Count==before,"no ice survives on Vesper");
        }

        static void IceHistory(PackIce ice,double x,double z)
        {
            foreach(var leg in game.ObservedHull.Legs)
            {
                var foot=game.Rotation*leg.Sole;
                Expect(!ice.Bears(game.Latitude*OceanWorld.Radius+foot.x,game.SurfaceAngle*OceanWorld.Radius+foot.z),
                    "outboard struts also clear the sheet");
            }
            var saved=GroundLog.Capture();
            GroundLog.Reset();
            ice.Follow(game);
            Expect(ice.Bears(x,z),"a new journey starts with unbroken ice");
            GroundLog.Restore(saved);
            ice.Follow(game);
            Expect(saved==GroundLog.Capture() && !ice.Bears(x,z),"reloading restores the opening");
            int original=GroundLog.Order.Count;
            double r=OceanWorld.Radius;
            using var trial=new CrewSession(game);
            using var replica=new CrewTerrain(trial,game);
            var guest=new CrewPilot{Peer=1,Aboard=1,Heard=true,Ship=ShipType.Swift.Id,Frame=new CrewFrame
                {World=PackIce.Rime,Deck=1,Latitude=(x+23)/r,Longitude=z/r,Rotation=Quaternion.identity,Afloat=true,Altitude=25}};
            var me=new CrewPilot{Heard=true,Ship=ShipType.Swift.Id};
            Set(trial,"IsHost",true);
            Set(trial,"Pilots",new[]{me,guest});
            Set(trial,"Me",me);
            Call(trial,"Record",me,game.CaptureShip());
            Expect(me.Frame.Grounded && me.Frame.Spot.World==PackIce.Rime,"crew sees the pilot at a world position");
            using(var forged=new MemoryStream())
            {
                using var packet=new BinaryWriter(forged);
                packet.Write((uint)1);
                packet.Write((byte)PackIce.Rime);
                GroundLog.Order[0].Stroke.Write(packet);
                forged.Position=0;
                using var reader=new BinaryReader(forged);
                Expect(replica.Receive(1,reader)==Verdict.Malformed,"the guest cannot cut ice by request");
            }
            replica.Tick(.1f,true);
            Expect(GroundLog.Order.Count==original,"a remote ship above the surface does not break ice");
            guest.Frame.Altitude=0;
            replica.Tick(.1f,true);
            replica.Tick(.1f,true);
            int total=GroundLog.Order.Count;
            Expect(total==original+1,"one remote arrival makes one opening");
            var transcript=GroundLog.Capture();
            using var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes);
            w.Write((byte)GroundChange.Version);
            w.Write((byte)total);
            w.Write(0);
            foreach(var record in GroundLog.Order) record.Write(w);
            using var read=new BinaryReader(bytes);
            GroundLog.Reset();
            Set(trial,"IsHost",false);
            for(int i=0;i<2;i++)
            {
                bytes.Position=0;
                Expect(replica.Receive(0,read)==Verdict.Applied,"host log accepted");
                replica.Tick(0,false);
                Expect(transcript==GroundLog.Capture(),"late replay and duplicate produce the same history");
            }
            bytes.GetBuffer()[6]=0;
            bytes.Position=0;
            Expect(replica.Receive(0,read)==Verdict.Malformed && transcript==GroundLog.Capture(),"a fracture on another world is refused");
            ice.Follow(game);
            Debug.Log($"ICE save restored. Host records {original} to {total}. Late replay identical={transcript==GroundLog.Capture()}");
        }

        static readonly string[] WadeViews={"wade-side","wade-eyes","wade-under","wade-out","wade-trike-side","wade-trike-eyes","wade-trike-under","wade-trike-out","wade-trike-winch"};
        static double Milliseconds(int n,Action work)
        {
            var clock=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<n;i++) work();
            return clock.Elapsed.TotalMilliseconds/n;
        }
        // The same waters for either vehicle. "drover" in the list chooses the second.
        static Vehicle Bike => Only.Contains("drover") ? game.Drover : game.Trike;
        static void Leave(Vector3 at,float yaw)
        {
            Bike.Root.SetPositionAndRotation(at,Quaternion.FromToRotation(Vector3.up,Up)*Quaternion.Euler(0,yaw,0));
            Call(Get(Get(Bike,"Frame"),"Springs"),"Forget");
            Set(Bike,"speed",0f);
            Set(Bike,"skid",Vector3.zero);
        }
        static bool Wades(string label) => Only=="wade" || Wanted(label);
        static object Sea => Get(game,"Waters");
        static float Submerged(Vector3 p) => (float)Call(Sea,"Under",p);
        static Vector3 Up => Quaternion.Inverse(game.Rotation)*Vector3.up;

        static void Force(object on,string name,object value) => on.GetType().GetProperty(name,Instance).DeclaringType.GetProperty(name,Instance).SetValue(on,value);

        // One frame of the live game seen from anywhere. The lens takes the
        // water at its own place, and nobody's faceplate is in the way.
        static IEnumerator Snap(string label,Vector3 eye,Vector3 target,float fov)
        {
            var visor=typeof(Expedition).GetProperty("Visor",Instance).GetValue(game);
            float worn=(float)Get(visor,"Worn"), wearer=(float)Get(Sea,"Eye"), field=game.eyes.fieldOfView;
            var head=(game.eyes.transform.position,game.eyes.transform.rotation);
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,Up));
            game.eyes.fieldOfView=fov;
            Helmet(true);
            var dome=Bike?.Root.Find($"Chassis/{(Bike==game.Drover ? "Drover" : "Trike")} rider/PilotHelmet");
            void Crown(bool on) { if(dome) typeof(CargoTrike).Assembly.GetType("Heliopause.SuitRig").GetMethod("SetHelmetView").Invoke(null,new object[]{dome.GetComponent<MeshRenderer>(),on}); }
            Crown(true);
            Force(visor,"Worn",0f);
            Force(Sea,"Eye",Submerged(eye));
            view.Repaint();
            yield return new WaitForEndOfFrame();
            Save(label);
            Force(visor,"Worn",worn);
            Force(Sea,"Eye",wearer);
            game.eyes.fieldOfView=field;
            game.eyes.transform.SetPositionAndRotation(head.position,head.rotation);
            Helmet(false);
            Crown(false);
        }

        static IEnumerator Eyes(string label)
        {
            view.Repaint();
            yield return new WaitForEndOfFrame();
            Save(label);
        }

        // Dry level ground for the ship with a beach that falls away evenly
        // to swimming depth. Returns the way to the water and its distance.
        static bool Beach(out double east,out double north,out float deck,out float bearing,out float reach)
        {
            double R=OceanWorld.Radius;
            var random=new System.Random(11);
            for(int i=0;i<400000;i++)
            {
                east=(random.NextDouble()-.5)*.5*R;
                north=(random.NextDouble()-.5)*2*Math.PI*R;
                if(!OceanWorld.TryLand(east,north,out deck,out var up) || deck>7 || deck<1.5f || up.y<.992f) continue;
                for(int k=0;k<16;k++)
                {
                    bearing=k*22.5f;
                    double dx=Math.Sin(bearing*Math.PI/180), dz=Math.Cos(bearing*Math.PI/180);
                    double x=east,z=north;
                    float Bed(float r) => OceanWorld.Height(x+dx*r,z+dz*r);
                    reach=0;
                    for(float r=26;r<58 && reach==0;r+=.5f) if(Bed(r)<-OpenOcean.Draft) reach=r;
                    if(reach<28) continue;
                    float last=Bed(reach-9);
                    bool even=last<2.4f;
                    // Bare sand shows every mark the water works on.
                    for(float r=reach-6;r<=reach && even;r+=1.5f) even=Habitat.Sample(x+dx*r,z+dz*r,Bed(r),Vector3.up).Grass<.10f;
                    for(float r=reach-8;r<=reach+26 && even;r++) { float y=Bed(r); even=last-y is >-.02f and <.30f; last=y; }
                    if(even && Bed(reach+7)<-.75f && Bed(reach+13)<-1.6f && Bed(reach+22)<-2.6f) return true;
                }
            }
            east=north=0; deck=bearing=reach=0;
            return false;
        }

        static IEnumerator Shore()
        {
            if(!Beach(out double east,out double north,out float deck,out float bearing,out float reach)) throw new InvalidOperationException("No beach");
            double R=OceanWorld.Radius;
            Log($"beach at {east:F0} {north:F0} deck {deck:F1} bearing {bearing} water at {reach:F1} m");
            // The sun stands low over the sea, a little to one side.
            double epoch=0, best=9;
            for(double t=0;t<SolarSystem.Period;t+=SolarSystem.Period/4000)
            {
                var star=SolarSystem.Surface(OceanWorld.World,east/R,north/R,deck,BinarySystem.Time+t);
                if(star.Direction.y is <.20f or >.34f || star.Visibility<.99f) continue;
                double turn=Math.Abs(Mathf.DeltaAngle(bearing+50,Mathf.Atan2(star.Direction.x,star.Direction.z)*Mathf.Rad2Deg));
                if(turn<best*20) { best=turn/20; epoch=t; }
            }
            BinarySystem.Reset(BinarySystem.Time+epoch);
            game.Local.ManualEntry(east/R,north/R,deck+3,Vector3.zero);
            typeof(Expedition).GetProperty("InOrbit").SetValue(game,false);
            game.StopTurn(Quaternion.identity);
            yield return Frames(20);
            if(!game.GearDown) yield return Tap(Key.L);
            for(int i=0;i<900 && game.Hovering;i++) { if(i==60) Press(Key.C); yield return Frames(1); }
            Press();
            yield return Frames(40);
            var sun=game.weather.transform.InverseTransformDirection(-RenderSettings.sun.transform.forward);
            Log($"landed {!game.Hovering} offshore {game.WaterSite} sun {sun} gravity {Orbit.GravityAt(0):F2}");
            // Whatever blows here at this hour, show the water in fair weather.
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            yield return Frames(120);
            var out_=Quaternion.Inverse(game.Rotation)*(Quaternion.Euler(0,bearing,0)*Vector3.forward);
            out_=Vector3.ProjectOnPlane(out_,Vector3.up).normalized;
            float yaw=Mathf.Atan2(out_.x,out_.z)*Mathf.Rad2Deg;
            // The edge itself, from the hull as it came to rest.
            float edge=0;
            for(float r=15;r<75 && edge==0;r+=.25f) if(game.Local.Position.y+(game.Rotation*Ground(out_*r)).y<-OpenOcean.Draft-.05f) edge=r;
            Log($"edge {edge:F1}");
            Vector3 At(float r) => Ground(out_*(edge+r));
            var side=Vector3.Cross(Up,out_);
            if(Vector3.Dot(side,sun)>0) side=-side;
            if(Only=="wade-tunnel") yield return DryTunnel(At,yaw,out_);
            if(Wanted("wade-cost")) yield return WadeCost(At,yaw);
            if(Array.Exists(WadeViews[..4],Wades)) yield return OnFoot(At,yaw,out_,side);
            if((Fleet.Active==ShipType.Sounder) && Array.Exists(WadeViews[4..],Wades)) yield return OnWheels(At,yaw,out_,side);
            if(Wades("wade-ten-walk")) yield return TenOnFoot(At,yaw,out_,side);
            if(Wades("wade-dip")) yield return Dip(At,yaw,out_,side);
            if(Wades("wade-prints")) yield return Prints(At,yaw,out_,side);
            if((Fleet.Active==ShipType.Sounder) && Wades("wade-ten-drive")) yield return TenOnWheels(At,yaw,out_,side);
            if(Wades("wade-herd")) yield return Hooves(At,out_,side);
            if(Wades("wade-legs")) yield return LegsInSurf(At,out_);
        }

        // wade-tunnel. Two walkers at the same latitude and longitude, separated by the seabed.
        static IEnumerator DryTunnel(Func<float,Vector3> at,float yaw,Vector3 seaward)
        {
            AudioListener.volume=0;
            var line=Vector3.ProjectOnPlane(game.Rotation*seaward,Vector3.up).normalized;
            var shore=game.Rotation*at(0);
            double x=game.Latitude*OceanWorld.Radius+shore.x, z=game.SurfaceAngle*OceanWorld.Radius+shore.z;
            float floor=-14;
            Vector3 Local(float along,float y) => Quaternion.Inverse(game.Rotation)*
                new Vector3((float)(x-game.Latitude*OceanWorld.Radius)+line.x*along,y-game.Local.Position.y,
                    (float)(z-game.SurfaceAngle*OceanWorld.Radius)+line.z*along);
            void Cut(float start,float length)
            {
                var change=new GroundChange(GroundKind.Dig,GroundForm.Ramp,
                    new Unity.Mathematics.double3(x+line.x*start,floor,z+line.z*start),
                    new Unity.Mathematics.float3(line.x*length,0,line.z*length),1.35f,1.5f,(uint)game.EcologyTime);
                if(!GroundLedger.Submit(change)) throw new InvalidOperationException("Tunnel rejected");
            }
            IEnumerator Settle()
            {
                for(int i=0;i<450 && (i<25 || !GroundDigest.Ready);i++) yield return Frames(1);
                Expect(GroundDigest.Ready,"tunnel floor settled");
            }
            Cut(-11,29);
            for(int pass=0;pass<2;pass++)
            {
                if(pass==1)
                {
                    var record=Journey.Portrait(game);
                    record.Port=new Mooring {World=OceanWorld.World,East=game.Latitude*OceanWorld.Radius,
                        North=game.SurfaceAngle*OceanWorld.Radius,Deck=game.Local.Position.y,Pose=game.Rotation};
                    var copy=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(record));
                    if(!copy.Valid()) throw new InvalidOperationException("Invalid journey after digging");
                    game.RestoreJourney(copy);
                    Expect(GroundLog.Capture()==copy.Ground,"Continue restores the dug tunnel");
                }
                yield return Settle();
                int damp=0,steps=0;
                for(int r=-7;r<=16;r++)
                {
                    var low=Local(r,floor+.10f);
                    if(game.Waters.Depth(low)>0 || game.Waters.Under(low+Up*1.6f)>-.7f) damp++;
                    if(!Physics.Raycast(low+Up,-Up,out var hit,1.4f) ||
                       GroundBed.Read(game,hit).Surface is not (GroundBed.Kind.Rock or GroundBed.Kind.Sand)) steps++;
                }
                Board(Local(pass==0 ? 8 : 14,floor+.10f),yaw+pass*180,0);
                yield return Frames(18);
                var start=game.transform.position;
                Press(Key.W);
                int wet=0, drowned=0;
                for(int i=0;i<70;i++)
                {
                    if(pass==0 && i==12) Cut(17,9);
                    yield return Frames(1);
                    if(game.Feet.Water>0 || game.Feet.Swimming || game.Waters.Eye>-.7f || game.weather.Surroundings.Here.Submerged>0) wet++;
                    if((bool)Get(game,"Drowning")) drowned++;
                    if(i==35) yield return Eyes($"tunnel-{pass}");
                }
                Press();
                float travel=Vector3.Dot(game.transform.position-start,seaward)*(pass==0 ? 1 : -1);
                Debug.Log($"LOOK tunnel pass={pass} depth-errors={damp} wrong-floor={steps} wet-frames={wet} drowning={drowned} outside={game.Outside} travel={travel:F2} clip={game.Feet.LastFootfall?.name} {Feet()}");
                Expect(damp==0 && steps==0 && wet==0 && drowned==0 && game.Outside && game.Feet.Grounded && travel>2,"walk through a dry tunnel below wet ground");
            }
            Place(at(-7),yaw);
            yield return Frames(35);
            Debug.Log($"LOOK tunnel dry shore {Feet()}");
            Expect(game.Outside && game.Feet.Water==0 && game.Waters.Eye<0,"the dry shore is still dry");
            Place(at(6),yaw);
            yield return Frames(35);
            Debug.Log($"LOOK tunnel wade {Feet()}");
            Expect(game.Feet.Water is >0 and <1.6f && game.Waters.Eye<0,"wet boots and a dry visor in the shallows");
            Place(at(23),yaw);
            yield return Frames(55);
            Debug.Log($"LOOK tunnel sea {Feet()}");
            yield return Eyes("tunnel-sea");
            Expect(game.Feet.Water>1.7f && game.Waters.Eye>0 && (bool)Get(game,"Drowning"),"above the tunnel the ocean still covers the diver");

            var shaft=new GroundChange(GroundKind.Dig,GroundForm.Round,
                new Unity.Mathematics.double3(x+line.x*12,floor+1,z+line.z*12),
                new Unity.Mathematics.float3(0,-floor,0),1.4f,0,(uint)game.EcologyTime);
            if(!GroundLedger.Submit(shaft)) throw new InvalidOperationException("Shaft rejected");
            yield return Settle();
            float flooded=game.Waters.Depth(Local(12,floor+1));
            Debug.Log($"LOOK tunnel open shaft {flooded:F2}");
            Expect(flooded>10,"the shaft through the seabed holds water");

            // Lower than the suit limit and the old shader offset below the ship.
            floor=-Mathf.Max(Heliopause.Wading.DeepestSuit+4,120);
            Cut(3,12);
            yield return Settle();
            Board(Local(8,floor+.10f),yaw,0);
            yield return Frames(30);
            float gap=(game.transform.position-Local(8,floor)).magnitude;
            var eye=game.eyes.transform.position;
            float air=Vector4.Dot(Shader.GetGlobalVector("_WaterPlane"),new Vector4(eye.x,eye.y,eye.z,1));
            Debug.Log($"LOOK tunnel below suit limit gap={gap:F2} eye over plane={air:F2} {Feet()}");
            Expect(game.Outside && gap<.3f && game.Feet.Grounded && game.Feet.Water==0,"no deep-water rescue in an air pocket");
            Expect(air>0,"the camera stays above the shader water plane underground");
        }

        // What the water costs over the same picture of a dry shore. The
        // scene stands still, so the difference is the passes alone.
        static IEnumerator WadeCost(Func<float,Vector3> at,float yaw)
        {
            foreach(var (label,where,pitch) in new[]{("dry",-3f,0f),("waist",4f,10f),("under",19f,0f)})
            {
                Place(at(where),yaw);
                yield return Frames(60);
                Face(yaw,pitch);
                Press(Key.W);
                yield return Frames(20);
                Press();
                var timing=new FrameTiming[1];
                var gpu=new System.Collections.Generic.List<double>();
                for(int i=0;i<240;i++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) gpu.Add(timing[0].gpuFrameTime);
                }
                gpu.Sort();
                var spot=game.transform.position;
                Log($"cost {label} gpu median {(gpu.Count>0?gpu[gpu.Count/2]:0):F2} ms, a depth query {1000*Milliseconds(2000,()=>Submerged(spot)):F2} us, the water around the player {Milliseconds(200,()=>Call(Sea,"Tick",1/60f)):F3} ms a frame | {Feet()}");
            }
        }

        static string Feet() => FormattableString.Invariant($"depth {(float)Get(game.Feet,"Water"):F2} pace {(float)Get(game.Feet,"Pace"):F2} rise {game.Feet.VerticalSpeed:F2} grounded {game.Feet.Grounded} swimming {Get(game.Feet,"Swimming")} eye {(float)Get(Sea,"Eye"):F2} air {game.SuitSeconds:F0}");

        static IEnumerator OnFoot(Func<float,Vector3> at,float yaw,Vector3 seaward,Vector3 side)
        {
            var body=game.transform;
            // A cold cache draws the suit in cyan until its shader is ready.
            Place(at(-6),yaw);
            for(int i=0;i<2;i++)
            {
                yield return Frames(4);
                yield return Snap("wade-side-ready",body.position+side*3+Up*1.2f,body.position+Up,50);
                while(UnityEditor.ShaderUtil.anythingCompiling) yield return Frames(1);
            }
            // Walk straight in and let the water decide. Ten pictures from
            // beside the walker, then ten more from inside the helmet.
            foreach(bool beside in new[]{true,false})
            {
                string label=beside?"wade-side":"wade-eyes";
                if(!Wades(label)) continue;
                Place(at(-3),yaw);
                yield return Frames(30);
                Face(yaw,beside?0:16);
                int shot=0;
                float next=-1;
                var begun=body.position;
                for(int i=0;i<1100 && shot<11;i++)
                {
                    Press(Key.W);
                    yield return null;
                    float depth=(float)Get(game.Feet,"Water");
                    if(i%30==0) Log($"{label} {i/30} s {Feet()}");
                    // Sharper steps in depth near the surface, then by time.
                    bool take=shot==0 ? i==20 : shot<8 ? depth>=new[]{0,.08f,.25f,.5f,.8f,1.1f,1.35f,1.55f}[shot] : i>next;
                    if(!take) continue;
                    next=i+70;
                    var middle=body.position+Up*1.0f;
                    if(beside) yield return Snap($"{label}-{shot:D2}",middle+side*3.6f-seaward*.5f+Up*Mathf.Lerp(.55f,Mathf.Max(.25f,depth-1f+.2f),Mathf.InverseLerp(.5f,1.4f,depth)),middle-Up*.1f,46);
                    else yield return Eyes($"{label}-{shot:D2}");
                    shot++;
                }
                Log($"{label} went {(body.position-begun).magnitude:F1} m {Feet()}");
            }
            if(Wades("wade-under"))
            {
                Place(at(19),yaw);
                yield return Frames(90);
                Log($"under standing {Feet()}");
                Face(yaw,8);
                yield return Frames(20);
                yield return Eyes("wade-under-sea");
                Face(yaw+180,-4);
                yield return Frames(20);
                yield return Eyes("wade-under-shore");
                Face(yaw+60,-52);
                yield return Frames(20);
                yield return Eyes("wade-under-up");
                Face(yaw+200,34);
                yield return Frames(20);
                yield return Eyes("wade-under-bed");
                var middle=body.position+Up;
                yield return null;
                yield return Snap("wade-under-wearer",middle+side*2.6f+Up*.1f,middle,50);
                // Blow gas into the suit, float, and open the eyes in the air.
                Face(yaw+170,0);
                int shot=0;
                for(int i=0;i<330;i++)
                {
                    Press(Key.Space);
                    yield return null;
                    if(i%30==0) Log($"rise {i/30} s {Feet()}");
                    float eye=(float)Get(Sea,"Eye");
                    if(shot<4 && (shot==0 && eye<.25f || shot==1 && eye<.02f || shot==2 && eye<-.05f || shot==3 && i>300))
                        yield return Eyes($"wade-under-rise-{shot++}");
                }
                Press();
                yield return Frames(60);
                Log($"afloat {Feet()}");
                middle=body.position+Up*1.3f;
                yield return null;
                yield return Snap("wade-under-afloat",middle+side*2.6f+Up*(Submerged(middle)+.02f),middle,52);
            }
            if(Wades("wade-out"))
            {
                Place(at(11),yaw+180);
                yield return Frames(20);
                Face(yaw+180,6);
                int shot=0;
                for(int i=0;i<900 && shot<5;i++)
                {
                    Press(Key.W,Key.LeftShift);
                    yield return null;
                    float depth=(float)Get(game.Feet,"Water");
                    if(i%30==0) Log($"out {i/30} s {Feet()}");
                    if(depth>new[]{1.3f,.8f,.35f,.1f,.01f}[shot]) continue;
                    var middle=body.position+Up;
                    yield return Snap($"wade-out-{shot++}",middle-seaward*2.6f+side*1.6f+Up*.3f,middle-Up*.1f,48);
                }
                Press();
            }
        }

        // Leave it drowned off the beach and let the ship fetch it.
        static IEnumerator Winch(Func<float,Vector3> at,float yaw,Vector3 seaward,Vector3 side)
        {
            var trike=Bike;
            var root=trike.Root;
            if(trike.Riding) Call(trike,"ReleaseRider");
            Call(trike,"RestoreFlood",true);
            Press();
            yield return Frames(3);
            if(!game.CargoRamp.Walkable) Log($"ramp {Call(game,"ToggleCargoRamp")}");
            for(int i=0;i<400 && !game.CargoRamp.Walkable;i++) yield return null;
            Leave(at(12),yaw+40);
            Place(game.CargoRamp.Tip+new Vector3(4,0,-2),0);
            yield return Frames(30);
            Log($"winch {Call(trike,"ToBerth")} from {(at(12)-game.CargoRamp.Tip).magnitude:F0} m");
            for(int i=0;i<900 && !((string)Get(trike,"FloodPrompt")).StartsWith("R");i++) yield return null;
            Log($"in the hold {Get(trike,"FloodPrompt")}");
            Log($"winched docked {trike.Docked} at {root.position:F2} | {game.Message} | {Works()}");
            if(!trike.Docked) throw new InvalidOperationException("The winch left the trike outside.");
        }

        // What the window of rings holds: the highest ring, the highest over
        // sand that only a sheet covers, foam, and water thrown on dry ground.
        static (float ring,float sheet,float foam,float wet) Window()
        {
            var map=Get(Sea,"field") as RenderTexture;
            if(!map) return default;
            var frame=Shader.GetGlobalVector("_WadeFrame");
            if(frame.z<=0) return default;
            var read=UnityEngine.Rendering.AsyncGPUReadback.Request(map,0,TextureFormat.RGBAFloat);
            read.WaitForCompletion();
            var cells=read.GetData<Color>();
            var sea=(SeaState)Get(Sea,"sea");
            var (ring,sheet,foam,wet)=(0f,0f,0f,0f);
            for(int j=0;j<map.height;j+=4)
            for(int i=0;i<map.width;i+=4)
            {
                var c=cells[j*map.width+i];
                ring=Mathf.Max(ring,Mathf.Abs(c.r));
                foam=Mathf.Max(foam,c.b);
                var p=new Vector3(frame.x+((i+.5f)/map.width-.5f)/frame.z,0,frame.y+((j+.5f)/map.height-.5f)/frame.z);
                sea.Surface(p,out float column);
                if(column>=0) continue;
                sheet=Mathf.Max(sheet,Mathf.Abs(c.r));
                wet=Mathf.Max(wet,c.a);
            }
            return (ring,sheet,foam,wet);
        }

        static int PrintsLeft => game.GetComponent<Footprints>()?.Count ?? 0;

        // The meter adapts to what the lens shows, so hold it on the subject
        // between pictures. The game takes it back on its next update.
        static void Aim(Vector3 eye,Vector3 target)
        {
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,Up));
            Force(Sea,"Eye",Submerged(eye));
        }

        // Five seconds in and five out again. Every half second one picture
        // from the side and one of what the boots do to the water.
        static IEnumerator TenOnFoot(Func<float,Vector3> at,float yaw,Vector3 seaward,Vector3 side)
        {
            var body=game.transform;
            Place(at(-3.4f),yaw);
            yield return Frames(4);
            yield return Snap("wade-ready",body.position+side*3+Up*1.2f,body.position+Up,50);
            while(UnityEditor.ShaderUtil.anythingCompiling) yield return Frames(1);
            Place(at(-3.4f),yaw);
            yield return Frames(30);
            float sheet=0,foam=0,wet=0,deep=0,dry=0;
            for(int i=0;i<300;i++)
            {
                if(i==105) Face(yaw+180,0);
                if(i<105) Press(Key.W); else Press(Key.W,Key.LeftShift);
                yield return null;
                var feet=body.position;
                Aim(feet+side*3.4f+Up*1.25f,feet+Up*.72f);
                deep=Mathf.Max(deep,(float)Get(game.Feet,"Water"));
                if(i%5==0)
                {
                    var w=Window();
                    (sheet,foam)=(Mathf.Max(sheet,w.sheet),Mathf.Max(foam,w.foam));
                    if(i>200) wet=Mathf.Max(wet,w.wet);
                    if(i==295) dry=w.wet;
                }
                if(i%15!=0) continue;
                Log($"ten {i/30f:F1} s {Feet()} {PrintsLeft} prints");
                yield return Snap($"wade-ten-walk-{i/15:D2}",feet+side*3.4f+Up*1.25f,feet+Up*.72f,50);
                yield return null;
                yield return Snap($"wade-ten-boots-{i/15:D2}",feet+side*1.35f+seaward*(i<105?.9f:-.9f)+Up*1.15f,feet+Up*.05f,52);
            }
            Press();
            Expect(deep>.3f,FormattableString.Invariant($"the walk went {deep:F2} m deep"));
            Expect(foam>.1f && sheet>.0005f,FormattableString.Invariant($"boots raise foam {foam:F2}, and rings of {1000*sheet:F1} mm run on over sand that only a sheet covers"));
            Expect(wet>.3f && dry>.1f,FormattableString.Invariant($"a wet suit darkens the dry sand, {wet:F2} then {dry:F2}"));
            var pace=body.position;
            yield return Snap("wade-ten-trail",pace+side*1.2f+Vector3.ProjectOnPlane(seaward,Up)*-1.6f+Up*1.7f,at(-1.2f),58);
        }

        static IEnumerator TenOnWheels(Func<float,Vector3> at,float yaw,Vector3 seaward,Vector3 side)
        {
            var root=Bike.Root;
            // The views before this one may have drowned it.
            Call(Bike,"RestoreFlood",false);
            yield return Mount(at(-9),yaw);
            yield return Snap("wade-trike-ready",root.position+side*4.2f+Up*1.2f,root.position+Up*.6f,48);
            while(UnityEditor.ShaderUtil.anythingCompiling) yield return Frames(1);
            yield return Mount(at(-9),yaw);
            Face(0,14);
            float wet=0,deep=0;
            for(int i=0;i<300;i++)
            {
                Press(i<90 ? Key.W : Key.S);
                yield return null;
                Aim(root.position+side*4.0f+seaward*1.0f+Up*1.6f,root.position+Up*.45f);
                deep=Mathf.Max(deep,(float)Get(Bike,"Depth"));
                if(i%5==0 && i>220) wet=Mathf.Max(wet,Window().wet);
                if(i%15!=0) continue;
                Log($"ten {i/30f:F1} s {Works()}");
                var middle=root.position+Up*.45f;
                yield return Snap($"wade-ten-drive-{i/15:D2}",middle+side*4.0f+seaward*1.0f+Up*1.15f,middle,52);
                yield return null;
                yield return Snap($"wade-ten-wheel-{i/15:D2}",middle+side*2.3f+seaward*2.0f+Up*.75f,middle+seaward*.35f-Up*.4f,48);
            }
            Press();
            Expect(deep is >.3f,FormattableString.Invariant($"the trike went {deep:F2} m deep"));
            Expect(wet>.3f,FormattableString.Invariant($"wheels carry water up the beach, {wet:F2}"));
        }

        // A lens at the surface while waves pass it.
        static IEnumerator Dip(Func<float,Vector3> at,float yaw,Vector3 seaward,Vector3 side)
        {
            Place(at(8),yaw);
            yield return Frames(30);
            var middle=game.transform.position+Up*.9f;
            for(int i=0;i<12;i++)
            {
                var eye=middle+side*3.2f;
                yield return null;
                // Half the pictures are taken a hand under the moving surface and
                // half a hand over it, on crests and in troughs alike.
                eye+=Up*(Submerged(eye)+(i%2==0?-.08f:.08f));
                Log($"dip {i} lens {Submerged(eye):F2} m under the wave and {-OpenOcean.Draft-game.Local.Position.y-(game.Rotation*eye).y:F2} m under still water");
                yield return Snap($"wade-dip-{i}",eye,middle-Up*.25f,58);
                yield return Frames(20);
            }
        }

        // Boots and wheels along the edge, then a fixed lens over the marks
        // while the sheets run over them.
        static IEnumerator Prints(Func<float,Vector3> at,float yaw,Vector3 seaward,Vector3 side)
        {
            var body=game.transform;
            float along=Mathf.Atan2(side.x,side.z)*Mathf.Rad2Deg;
            var middle=at(-.9f);
            if((Fleet.Active==ShipType.Sounder))
            {
                var root=Bike.Root;
                yield return Mount(at(-1.5f)-side*3.2f,along);
                Face(0,14);
                for(int i=0;i<62;i++) { Press(Key.W); yield return null; }
                Press();
                yield return Frames(10);
                Call(Bike,"ReleaseRider");
                yield return Frames(3);
                Leave(at(-14)+side*6,along);
            }
            foreach(float row in new[]{-.25f,-2.3f})
            {
                Place(at(row)-side*2.2f,along);
                yield return Frames(4);
                for(int i=0;i<52;i++) { Press(Key.W); yield return null; }
                Press();
            }
            Place(at(-7)-side*2,yaw);
            yield return Frames(8);
            int first=PrintsLeft, left=first;
            var land=game.GetComponent<Footprints>();
            for(int i=0;i<16;i++)
            {
                left=PrintsLeft;
                var low=Ground(middle+seaward*.65f);
                Log($"prints {i*1.5f:F1} s {left} of {first}, {Get(Get(land,"Tracks"),"Count")} joints, sheet {Submerged(middle):F3} m over the middle and {Submerged(low):F3} m lower down");
                Vector3 lens=middle-seaward*1.9f-side*.4f+Up*1.65f, mark=middle+seaward*.1f;
                yield return Snap($"wade-prints-{i:D2}",lens,mark,56);
                for(int k=0;k<43;k++) { yield return Frames(1); Aim(lens,mark); }
            }
            Expect(first>4 && left<first,$"the sea took {first-left} of {first} prints at its edge in 24 s");
        }

        // A herd that crosses the wash in a wind that sends the sheets up to it.
        static IEnumerator Hooves(Func<float,Vector3> at,Vector3 seaward,Vector3 side)
        {
            game.weather.DebugPanel.Set(game,WeatherPreset.Gusts);
            var herd=game.Fauna;
            Place(at(-9),0);
            for(int i=0;i<900 && herd.Count==0;i++) yield return Frames(1);
            Log($"herd of {herd.Count}");
            if(herd.Count==0) { Log($"no animals live near this beach"); yield break; }
            var animals=(Array)Get(herd,"animals");
            var type=animals.GetType().GetElementType();
            var field=type.GetField("pose",Instance);
            var ground=type.GetField("ground",Instance);
            // A hand below the lowest place where the herd sets its feet by itself.
            float row=0;
            while(row>-8 && game.Local.Position.y+(game.Rotation*at(row)).y<-OpenOcean.Draft+.12f) row-=.1f;
            var place=game.Rotation*at(row);
            var along=game.Rotation*side;
            // It would run from the lens, so lead it by hand along the sand.
            void Lead(float metres)
            {
                object one=animals.GetValue(0);
                var pose=(FaunaContact)field.GetValue(one);
                pose.East=game.Latitude*OceanWorld.Radius+place.x+along.x*metres;
                pose.North=game.SurfaceAngle*OceanWorld.Radius+place.z+along.z*metres;
                pose.Speed=.9f;
                pose.Travel=Vector2.up;
                pose.Phase=Mathf.Repeat(pose.Phase+2*Mathf.PI*pose.Speed/pose.Stride/30,2*Mathf.PI);
                type.GetField("heading",Instance).SetValue(one,Mathf.Atan2(along.x,along.z));
                field.SetValue(one,pose);
                ground.SetValue(one,(float)OceanWorld.Height(pose.East,pose.North));
                animals.SetValue(one,0);
            }
            Lead(-6);
            Place(at(row)-seaward*9,0);
            int washed=0;
            float ring=0;
            for(int i=0,shot=0;i<900 && shot<6;i++)
            {
                Lead(-6+.03f*Mathf.PingPong(i,400));
                yield return Frames(1);
                var p=herd[0];
                float over=Submerged(p.Position);
                if(over>.01f) { washed++; ring=Mathf.Max(ring,Window().foam); }
                if(i%60==0) Log($"herd {i/30} s speed {p.Speed:F2} water {over:F2}");
                if(i%60!=30 && (over<=.02f || i%12!=0)) continue;
                yield return Snap($"wade-herd-{shot++}",p.Position+side*3.0f+seaward*1.6f+Up*1.0f,p.Position+Up*.45f,46);
            }
            Log($"hooves washed for {washed} frames, foam {ring:F2}");
            Expect(washed<20 || ring>.02f,"hooves that step in the wash whip up foam");
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
        }

        // Set the ship down with its bow legs in the wash.
        static IEnumerator LegsInSurf(Func<float,Vector3> at,Vector3 seaward)
        {
            double R=OceanWorld.Radius;
            var feet=LandingGear.Feet;
            var line=game.Rotation*at(0);
            var way=game.Rotation*seaward;
            float reach=0;
            int leg=0;
            for(int i=0;i<4;i++) if(Vector3.Dot(feet[i],way)>reach) (reach,leg)=(Vector3.Dot(feet[i],way),i);
            double east=game.Latitude*R+line.x-way.x*(reach-1.6f), north=game.SurfaceAngle*R+line.z-way.z*(reach-1.6f);
            Place(at(-6),0);
            game.Local.ManualEntry(east/R,north/R,OceanWorld.Height(east,north)+4.5f,Vector3.zero);
            typeof(Expedition).GetProperty("InOrbit").SetValue(game,false);
            game.StopTurn(Quaternion.identity);
            yield return Frames(20);
            if(!game.GearDown) yield return Tap(Key.L);
            int shot=0;
            float foam=0;
            for(int i=0;i<700 && shot<10;i++)
            {
                if(i==30) Press(Key.C);
                yield return Frames(1);
                var gear=(LandingGear)Get(Sea,"gear");
                var with=new object[]{leg,null};
                if(!gear || !(bool)typeof(LandingGear).GetMethod("Sole",Instance).Invoke(gear,with)) continue;
                var sole=(Vector3)with[1];
                float deep=Submerged(sole);
                foam=Mathf.Max(foam,i%10==0?Window().foam:0);
                bool take=shot<3 ? deep>new[]{-.25f,.02f,.12f}[shot] : !game.Hovering && i%24==0;
                if(!take && i%60!=0) continue;
                Log($"legs {i/30f:F1} s leg {leg} {deep:F2} m under, landed {!game.Hovering} afloat {game.WaterSite}");
                if(!take) continue;
                var aside=Vector3.Cross(Up,seaward);
                yield return Snap($"wade-legs-{shot++}",sole+aside*2.6f+seaward*2.4f+Up*1.3f,sole+Up*.35f,52);
            }
            Press();
            Log($"legs {shot} pictures, foam {foam:F2}");
        }

        static string Works() => FormattableString.Invariant($"v {(float)Get(Bike,"Speed"):F2} depth {(float)Get(Bike,"Depth"):F2} {Get(Bike,"Flooded")} motor {(float)Get(Get(Bike,"flood"),"Motor"):F2} bay {(float)Get(Get(Bike,"flood"),"Bay"):F2} powered {Bike.Powered} charge {Bike.ChargeKWh:F2} | {Get(Bike,"Guide")} | {game.Message}");

        static IEnumerator Mount(Vector3 at,float yaw)
        {
            var trike=Bike;
            if(trike.Riding) Call(trike,"ReleaseRider");
            yield return Frames(3);
            Leave(at,yaw);
            var root=trike.Root;
            game.GetComponent<CharacterController>().enabled=false;
            game.transform.position=root.position-root.right*1.2f;
            var eye=game.transform.position+Up*1.6f;
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(root.position+Up*.6f-eye));
            Physics.SyncTransforms();
            Call(game,"Mount",trike);
            if(!trike.Riding) throw new InvalidOperationException("Could not mount");
            Press();
            yield return Frames(20);
            if(!trike.Powered) Call(trike,"TogglePower");
            if(!trike.Headlamp) yield return Tap(Key.L);
        }

        static IEnumerator OnWheels(Func<float,Vector3> at,float yaw,Vector3 seaward,Vector3 side)
        {
            var root=Bike.Root;
            yield return Mount(at(-9),yaw);
            yield return Snap("wade-trike-ready",root.position+side*4.2f+Up*1.2f,root.position+Up*.6f,48);
            while(UnityEditor.ShaderUtil.anythingCompiling) yield return Frames(1);
            foreach(bool beside in new[]{true,false})
            {
                string label=beside?"wade-trike-side":"wade-trike-eyes";
                if(!Wades(label)) continue;
                yield return Mount(at(-9),yaw);
                Face(0,14);
                int shot=0;
                for(int i=0;i<300 && shot<12;i++)
                {
                    Press(Key.W);
                    yield return null;
                    if(i%10==0) Log($"{label} {i/30f:F1} s {Works()}");
                    float depth=(float)Get(Bike,"Depth");
                    bool take=shot<7 ? depth>=new[]{0,.04f,.15f,.28f,.45f,.65f,.85f}[shot] && i>10 : i%24==0;
                    if(!take) continue;
                    var middle=root.position+Up*.6f;
                    if(beside) yield return Snap($"{label}-{shot:D2}",middle+side*4.2f+seaward*1.1f+Up*.55f,middle,48);
                    else yield return Eyes($"{label}-{shot:D2}");
                    shot++;
                }
                Press();
            }
            if(Wades("wade-trike-under"))
            {
                yield return Mount(at(8),yaw);
                yield return Frames(40);
                var middle=root.position+Up*.6f;
                yield return null;
                yield return Snap("wade-trike-under-beam",middle-side*2.9f+seaward*2.2f-Up*.05f,middle+seaward*.5f,58);
                yield return null;
                yield return Snap("wade-trike-under-half",middle+side*3.4f+seaward*.8f+Up*(Submerged(middle)+.01f),middle,50);
                for(int i=0;i<1700;i++)
                {
                    yield return null;
                    if(i%60==0) Log($"drowning {i/30} s {Works()}");
                    if(i==45) yield return Eyes("wade-trike-under-warned");
                    if(i==700) yield return Eyes("wade-trike-under-dead");
                }
            }
            if(Wades("wade-trike-out"))
            {
                if(!Wades("wade-trike-under")) yield return Mount(at(5),yaw);
                // Whatever still turns, push it home by hand. Then drain and mend.
                Force(Bike,"Powered",false);
                int shot=0;
                for(int i=0;i<1500 && (float)Get(Bike,"Depth")>0;i++)
                {
                    Press(Key.S);
                    yield return null;
                    if(i%60==0) Log($"pushing {i/30} s {Works()}");
                    if(shot<3 && (float)Get(Bike,"Depth")<new[]{.6f,.3f,.05f}[shot])
                    {
                        var middle=root.position+Up*.6f;
                        yield return Snap($"wade-trike-out-{shot++}",middle+side*3.6f-seaward*1.4f+Up*.4f,middle,48);
                    }
                }
                Press();
                yield return Frames(30);
                yield return Eyes("wade-trike-out-drained");
                Call(Bike,"ReleaseRider");
                yield return Frames(4);
                for(int i=0;i<700;i++)
                {
                    Place(root.position+side*1.3f,0);
                    Look(root.position+Up*.6f);
                    if(i==640) yield return Tap(Key.R); else yield return null;
                    if(i%60==0) Log($"draining {i/30} s {Works()} | {game.Prompt}");
                }
                yield return Frames(200);
                Log($"mended {Works()} | {game.Prompt}");
            }
            if(Wades("wade-trike-winch")) yield return Winch(at,yaw,seaward,side);
        }
    }
}

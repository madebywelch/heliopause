#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Driven snow and hoar on a ship, on vehicles and on a home, from the windward and
    // the lee side at the same moment. HELIOPAUSE_LOOK_VIEWS=snow-sides, -sides-hoar,
    // -sides-home or -sides-cost, for HELIOPAUSE_SHIP. -sides-drover parks the Drover
    // out there, for a ship that carries one, and -sides-walk goes into a home on foot.
    public static partial class SnowChecks
    {
        static HullFrost Frost => (HullFrost)typeof(EntryHeat).GetField("frost",Hidden).GetValue(UnityEngine.Object.FindAnyObjectByType<EntryHeat>());
        static Vector4 Sides => game.damage.Drift.Load.Sides;

        static void Bare()
        {
            game.damage.Drift=default;
            typeof(HullFrost).GetField("land",Hidden).SetValue(Frost,default(DriftLoad));
            typeof(Snowfall).GetField("hull",Hidden).SetValue(Snow,default(SnowLoad));
            typeof(Snowfall).GetField("drives",Hidden).SetValue(Snow,default(SnowLoad));
            foreach(var vehicle in game.Vehicles)
            {
                typeof(SnowCoat).GetField("load",Hidden).SetValue(vehicle.Coat,default(SnowLoad));
                typeof(SnowCoat).GetField("drift",Hidden).SetValue(vehicle.Coat,default(DriftLoad));
            }
            game.damage.Ice=default;
        }

        static void Weathered(float minutes)
        {
            for(int i=0;i<60*minutes;i++)
            {
                Snow.Sense(game,game.weather.Airflow,game.weather.Airflow,Vector3.zero,game.Local.Position.y,1);
                Frost.Tick(game,1,0);
                foreach(var vehicle in game.Vehicles) vehicle.Coat.Tick(game,vehicle.Inside,0,1);
            }
        }

        // Around the ship, from both sides of the wind and into the cab.
        static IEnumerator Round(string label)
        {
            float reach=Fleet.Active.Stern ? 21 : 14;
            var wind=Level*game.weather.Airflow.SurfaceWind;
            wind.y=0;
            wind.Normalize();
            float side=Mathf.Abs(wind.x)>.2f ? -Mathf.Sign(wind.x) : 1;
            Log($"sides {label} wind {wind:F2} at {game.weather.Airflow.SurfaceWind.magnitude:F1} m/s, fall {Snow.Air.Fall:F2}, {Snow.Air.Celsius:F0} C, sides {Sides:F2}, lying on her {Snow.Hull:F2}, hoar {game.damage.Ice.Hull:F2}");
            foreach(var (name,eye,at,fov) in new[]{
                ("wind",new Vector3(side*reach,0,4),new Vector3(0,2.6f,-1),62f),
                ("lee",new Vector3(-side*reach,0,4),new Vector3(0,2.6f,-1),62),
                ("wind-near",new Vector3(side*7.5f,0,1),new Vector3(side*2,2.4f,-3),60),
                ("bow",new Vector3(side*9,0,24),new Vector3(0,2.6f,6),50)})
            {
                game.suit.gameObject.SetActive(false);
                // Places are those of the ship, and On asks for those of the land.
                var there=game.Rotation*eye;
                var ground=On(there.x,there.z,1.75f);
                game.transform.position=ground-Level*Vector3.up*1.7f;
                game.eyes.transform.SetPositionAndRotation(ground,Quaternion.LookRotation(at-ground,Level*Vector3.up));
                game.eyes.fieldOfView=fov;
                yield return Run(24);
                while(UnityEditor.ShaderUtil.anythingCompiling) yield return Run(1);
                yield return Run(6);
                save($"sides-{Fleet.Active.Name}-{label}-{name}");
            }
        }

        // The ship as she wakes from a save: a new account of the frost, and what the record holds.
        static void Reload(string json)
        {
            var heat=UnityEngine.Object.FindAnyObjectByType<EntryHeat>();
            Frost.Dispose();
            typeof(EntryHeat).GetField("frost",Hidden).SetValue(heat,new HullFrost());
            game.damage.Drift=default;
            game.damage.Restore(JsonUtility.FromJson<JourneyRecord>(json));
            Frost.Tick(game,.01f,0);
        }

        static string Saved()
        {
            var state=new JourneyRecord();
            game.damage.Capture(state);
            return JsonUtility.ToJson(state);
        }

        // Snow from one flank, then the wind takes the other. HELIOPAUSE_LOOK_VIEWS=snow-sides-kept.
        static IEnumerator Kept(LandingSite cold)
        {
            Front(WeatherPreset.Rain,14);
            yield return Run(60);
            Bare();
            Weathered(6);
            game.StopTurn(cold.Pose*Quaternion.Euler(0,150,0));
            yield return Run(40);
            Frost.Tick(game,.01f,0);
            var (sides,json)=(Sides,Saved());
            var past=Level*game.weather.Airflow.SurfaceWind;
            var fresh=DriftLoad.After(past,Mathf.Min(1,Snow.Lying)).Sides;
            Require(sides.magnitude>.05f && (sides-fresh).magnitude>.05f && Shader.GetGlobalVector("_DriftWay").w==1,
                FormattableString.Invariant($"an older wind left {sides:F3}, that of now would leave {fresh:F3}"));
            var way=Shader.GetGlobalVector("_DriftWay");
            Shader.SetGlobalVector("_DriftWay",default);
            Reload(json);
            Require((Sides-sides).magnitude<.001f,FormattableString.Invariant($"reload keeps {Sides:F3}"));
            Require((Shader.GetGlobalVector("_DriftWay")-way).magnitude<.001f,"and the older wind that shows it");
            game.damage.Drift=new DriftRecord { Known=true };
            Reload(Saved());
            Require(Sides.magnitude<.001f,FormattableString.Invariant($"a bare hull stays bare, {Sides:F4}"));
            game.damage.Drift=default;
            string old=Saved();
            old=old.Replace("\"Drift\":"+JsonUtility.ToJson(default(DriftRecord))+",","");
            Require(!old.Contains("\"Drift\""),"a save as it was before");
            Reload(old);
            Require((Sides-fresh).magnitude<.02f && fresh.magnitude>.02f,FormattableString.Invariant($"an older save starts with the wind of now, {Sides:F3}"));
        }

        static IEnumerator Aboard(string label)
        {
            // Where the owner saw ice on the walls of the Dray's cab, or the seat of any other ship.
            bool dray=Fleet.Active.Name.Contains("Dray",StringComparison.OrdinalIgnoreCase);
            var eye=dray ? new Vector3(-.37f,3.03f,11.87f) : Fleet.Active.Name.Contains("Turnstone",StringComparison.OrdinalIgnoreCase) ? new Vector3(0,4,10) : new Vector3(0,2.3f,6);
            if(!dray)
            {
                game.enabled=true;
                Sit();
                yield return frames(60);
                game.enabled=false;
                eye=game.eyes.transform.position;
            }
            foreach(var (name,turn) in new[]{("ahead",0f),("side",70f),("back",180f)})
            {
                if(dray) game.transform.position=eye-Vector3.up*1.7f;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.Euler(-8,turn+12,0));
                game.eyes.fieldOfView=74;
                yield return Run(24);
                while(UnityEditor.ShaderUtil.anythingCompiling) yield return Run(1);
                save($"sides-{Fleet.Active.Name}-{label}-inside-{name}");
            }
        }

        // The way in, as the storm leaves it: ladder or stairs out, from the ground and from the door.
        static IEnumerator Doorway(string label)
        {
            void Toggle() => typeof(Expedition).GetMethod("ToggleHatch",Hidden).Invoke(game,new object[]{false});
            Toggle();
            if(!game.HatchRequested && game.Forewarned) Toggle();
            Time.captureDeltaTime=1f/60;
            game.enabled=true;
            yield return frames(300);
            game.enabled=false;
            Time.captureDeltaTime=0;
            var entry=game.Hull.Entry;
            var door=new Vector3(2.6f*entry.Out,0,entry.Z);
            Require(game.HatchAperture>.95f && game.steps.Deployment>.95f,"open hatch and deployed entry");
            Log($"sides doorway hatch {game.HatchAperture:F2} ladder {game.steps.Laddered} deployed {game.steps.Deployment:F2} tip {game.steps.RampTip:F2}");
            foreach(var (name,eye,at) in new[]{
                ("front",door+new Vector3(4.4f*entry.Out,0,1.4f),door+Vector3.down*.4f),
                ("near",door+new Vector3(2f*entry.Out,0,-1.5f),door+Vector3.down*.7f),
                ("down",door+new Vector3(-.5f*entry.Out,1.65f,0),door+new Vector3(1.3f*entry.Out,-1.6f,0))})
            {
                var there=game.Rotation*eye;
                var from=name=="down" ? eye : On(there.x,there.z,1.7f);
                game.transform.position=from-Level*Vector3.up*1.7f;
                game.eyes.transform.SetPositionAndRotation(from,Quaternion.LookRotation(at-from,Level*Vector3.up));
                game.eyes.fieldOfView=64;
                yield return Run(24);
                while(UnityEditor.ShaderUtil.anythingCompiling) yield return Run(1);
                yield return Run(6);
                save($"sides-{Fleet.Active.Name}-{label}-door-{name}");
            }
            if(game.HatchRequested) Toggle();
            game.enabled=true;
            yield return frames(300);
            game.enabled=false;
        }

        // A paint can be used on both sides of a door. Check the material
        // that the renderer received, across every assembled level of detail.
        static void CabinCoats()
        {
            int inside=0, outside=0;
            var leaks=new HashSet<string>();
            var jambs=new HashSet<string>();
            var frames=new HashSet<string>();
            foreach(var model in game.Model.GetComponentsInChildren<KestrelModel>(true))
            {
                var skin=model.Type.Skin;
                foreach(var part in model.Parts)
                {
                    var paint=part.Renderer.sharedMaterial;
                    if(!paint || !paint.HasProperty("_Shelter")) continue;
                    bool bare=paint.GetFloat("_Shelter")<=0;
                    bool room=skin.Within(part) || model.Type.Plan==null && skin.Indoors(part);
                    // The exposed bead and the dry return travel with the window,
                    // including the two that move independently of the shell.
                    if(part.Path is "Swift/Trim" or "Swift/Roof window" or "Swift/Door")
                    {
                        if(part.Material=="Swift cabin trim / Enamel") { jambs.Add(part.Path); room=true; }
                        if(bare && part.Material=="Swift frames  /  Gear  /  Enamel") frames.Add(part.Path);
                    }
                    if(room)
                    {
                        inside++;
                        if(bare || paint.GetFloat("_Field")>0 || skin.Weathers(part))
                            leaks.Add(part.Path+" / "+part.Material);
                    }
                    else if(skin.Weathers(part) && bare) outside++;
                }
            }
            if(Fleet.Active==ShipType.Swift)
                Require(jambs.Count==3 && frames.SetEquals(jambs),$"Swift fixed, roof and door windows have {jambs.Count} dry jambs and {frames.Count} exposed frames");
            Require(inside>0 && outside>0 && leaks.Count==0,
                $"{Fleet.Active.Name} weather stays outside, {inside} room finishes, {outside} weathered plates, leaks {leaks.Count} {string.Join(", ",leaks)}");
        }

        static IEnumerator Hulls()
        {
            if(!only.Contains("snow-sides")) yield break;
            if(Wanted("snow-sides-orbit"))
            {
                OceanWorld.World=0;
                var sun=SolarSystem.AtWorld(0,BinarySystem.Time).PlanetDirection;
                void Place(Vector3 radial)
                {
                    double lat=Math.Asin(radial.x), lon=Math.Atan2(radial.z,radial.y);
                    game.Local.ManualEntry(lat,lon,145000,Vector3.zero);
                    typeof(Expedition).GetProperty(nameof(game.Path)).SetValue(game,new Orbit(lon,lat,0));
                    typeof(Expedition).GetProperty(nameof(game.InOrbit)).SetValue(game,true);
                    typeof(Expedition).GetProperty(nameof(game.Sun)).SetValue(game,SolarSystem.Observe(game));
                }
                Place(-sun);
                Bare();
                game.damage.Ice=new IceLoad(0xe6e6);
                Frost.Tick(game,720,0);
                Require(game.Sun.Visibility==0 && game.damage.Ice.Packed==0xe6e6,"hoar survives twelve minutes in eclipse");
                Place(sun);
                game.StopTurn(Quaternion.identity);
                game.suit.gameObject.SetActive(false);
                var eye=new Vector3(8,10,13);
                game.transform.position=eye-Vector3.up*1.7f;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(new Vector3(0,2,3)-eye));
                game.eyes.fieldOfView=54;
                yield return Run(60);
                while(UnityEditor.ShaderUtil.anythingCompiling) yield return Run(1);
                save("hoar-orbit-before");
                Frost.Tick(game,720,0);
                Require(game.Sun.Visibility>.99f && game.damage.Ice.Hull<.01f && game.damage.Ice.Engines<.01f,
                    $"twelve minutes in sunlight leave {game.damage.Ice.Hull:F4} hull and {game.damage.Ice.Engines:F4} drive hoar");
                yield return Run(30);
                save("hoar-orbit-after");
                yield break;
            }
            var cold=RimeSite(1,24);
            yield return Park(cold);
            yield return Sun(24);
            if(Wanted("snow-sides-kept")) yield return Kept(cold);
            bool cabin=Wanted("snow-sides-cabin");
            if(cabin) CabinCoats();
            if(cabin || Wanted("snow-sides"))
            {
                Front(WeatherPreset.Rain,14);
                yield return Run(60);
                // The wind on her flank, a little from ahead.
                float across=0, best=0;
                for(int a=0;a<360;a+=15)
                {
                    var past=Quaternion.Inverse(cold.Pose*Quaternion.Euler(0,a,0))*game.weather.Airflow.SurfaceWind.normalized;
                    float fit=Mathf.Abs(past.x)-.6f*Mathf.Abs(past.z+.35f);
                    if(fit>best) (best,across)=(fit,a);
                }
                game.StopTurn(cold.Pose*Quaternion.Euler(0,across,0));
                yield return Run(40);
                Bare();
                if(cabin)
                {
                    yield return Aboard("bare");
                    Weathered(10);
                    Require(Sides.sqrMagnitude>.01f && Snow.Hull>.01f,$"snow and wind reached the hull, sides {Sides:F2} depth {Snow.Hull:F2}");
                    yield return Aboard("10min");
                    yield return Round("10min");
                    yield break;
                }
                yield return Round("0min");
                Weathered(2);
                yield return Round("2min");
                Weathered(8);
                yield return Round("10min");
                yield return Aboard("10min");
                yield return Doorway("10min");
                // The ship comes round, so the wind takes the other flank.
                game.StopTurn(cold.Pose*Quaternion.Euler(0,across+150,0));
                yield return Run(40);
                Weathered(.2f);
                yield return Round("turned");
                Weathered(4);
                yield return Round("turned-4min");
            }
            if(Wanted("snow-sides-hoar"))
            {
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                yield return Run(60);
                Bare();
                game.damage.Ice=new IceLoad(0xe6e6);
                yield return Round("hoar");
                yield return Aboard("hoar");
            }
            if(Wanted("snow-sides-home"))
            {
                Front(WeatherPreset.Rain,14);
                yield return Run(60);
                yield return HomeViews.Wintry(game,frames,save);
            }
            if(Wanted("snow-sides-drover"))
            {
                Front(WeatherPreset.Rain,14);
                yield return Run(60);
                yield return Rover();
            }
            if(Wanted("snow-sides-walk"))
            {
                Front(WeatherPreset.Rain,14);
                yield return Run(60);
                yield return HomeViews.WalkIn(game,frames,save,keys=>Press(keys),Face);
            }
            if(Wanted("snow-sides-trike"))
            {
                Front(WeatherPreset.Rain,14);
                var trike=game.Trike.Root;
                var spot=game.Rotation*new Vector3(16,0,2);
                trike.SetPositionAndRotation(On(spot.x,spot.z,.05f),Quaternion.FromToRotation(Vector3.up,Level*Vector3.up)*Quaternion.Euler(0,25,0));
                Bare();
                for(int i=0;i<480;i++) game.Trike.Coat.Tick(game,false,0,1);
                var root=game.Trike.Root;
                var wind=Level*game.weather.Airflow.SurfaceWind;
                wind.y=0;
                wind.Normalize();
                foreach(var (name,way) in new[]{("wind",-wind),("lee",wind)})
                {
                    var eye=root.position+way*3.6f+Vector3.Cross(way,Vector3.up)*1.2f+Vector3.up*1.7f;
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(root.position+Vector3.up*.6f-eye,Level*Vector3.up));
                    game.eyes.fieldOfView=56;
                    yield return Run(30);
                    save("sides-trike-"+name);
                }
            }
            if(Wanted("snow-sides-cost")) yield return Dues();
        }

        // The Drover as the player finds it, with nothing set by hand. The game runs until
        // the cover has settled.
        static IEnumerator Rover()
        {
            var rover=game.Drover ?? throw new InvalidOperationException("Choose a ship that carries a Drover");
            if(!VehicleChecks.Outside(game,rover)) throw new InvalidOperationException("No room for a Drover");
            Time.captureDeltaTime=1f/60;
            game.enabled=true;
            yield return frames(270);
            game.enabled=false;
            Time.captureDeltaTime=0;
            var root=rover.Root;
            var wind=Level*game.weather.Airflow.SurfaceWind;
            var past=root.InverseTransformDirection(wind).normalized;
            float side=past.x>0 ? -1 : 1;
            var load=(SnowLoad)typeof(SnowCoat).GetField("load",Hidden).GetValue(rover.Coat);
            var drift=(DriftLoad)typeof(SnowCoat).GetField("drift",Hidden).GetValue(rover.Coat);
            Log($"shelter drover at {root.position:F1}, wind past her {past:F2} at {wind.magnitude:F1} m/s, fall {Snow.Air.Fall:F2}, {Snow.Air.Celsius:F0} C, ground {Snow.Lying:F2}, lying {load.Depth:F2}, sides {drift.Sides:F2}, inside {rover.Inside}");
            var block=new MaterialPropertyBlock();
            uint Tag(Renderer face)
            {
                if(face is MeshRenderer mesh) return mesh.GetShaderUserValue();
                face.GetPropertyBlock(block);
                return (uint)block.GetInteger("_SkinSnow");
            }
            foreach(var face in root.GetComponentsInChildren<Renderer>())
                if(face.enabled) Log($"shelter drover part {face.name} {face.GetType().Name} coated {(Tag(face)&0xfffffff)!=0}");
            foreach(var (name,eye,at,fov) in new[]{
                ("wind",new Vector3(side*3.4f,1.7f,2.2f),new Vector3(0,.6f,0),52f),
                ("lee",new Vector3(-side*3.4f,1.7f,-2.2f),new Vector3(0,.6f,0),52),
                ("top",new Vector3(side*1.2f,2.9f,-2.2f),new Vector3(0,.6f,-.2f),50),
                ("wheel",new Vector3(side*1.9f,.9f,1.9f),new Vector3(side*.6f,.45f,.86f),42),
                ("seat",new Vector3(side*1.5f,1.7f,.9f),new Vector3(0,.6f,.1f),48),
                ("under",new Vector3(side*1.9f,.35f,-.1f),new Vector3(0,.4f,-.1f),56)})
            {
                game.suit.gameObject.SetActive(false);
                var from=root.TransformPoint(eye);
                game.transform.position=from-Level*Vector3.up*1.7f;
                game.eyes.transform.SetPositionAndRotation(from,Quaternion.LookRotation(root.TransformPoint(at)-from,Level*Vector3.up));
                game.eyes.fieldOfView=fov;
                yield return Run(24);
                while(UnityEditor.ShaderUtil.anythingCompiling) yield return Run(1);
                yield return Run(6);
                save("sides-drover-"+name);
            }
            rover.Frame.Drive(0,2,2);
            rover.Coat.Tick(game,false,0,1f/60);
            int clean=0;
            foreach(var face in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if(!rover.Coat.Wheels.Contains(face.rootBone)) continue;
                if(Tag(face)!=SnowCoat.Loose(0)) throw new InvalidOperationException("Snow stayed on "+face.name+" after rolling");
                clean++;
            }
            if(clean<4) throw new InvalidOperationException("Missing Drover wheels");
            Log($"shelter drover wheels clean after rolling across {clean} renderers");
        }

        // All snow on hulls against none, by turns, so that others on the machine disturb
        // both alike. Only SnowOnHull reads _Snow.x and _SnowCoat.xy, so the ground and the
        // air keep theirs. Vehicles bring their own depth and keep it in both states.
        static IEnumerator Dues()
        {
            Front(WeatherPreset.Rain,14);
            yield return Run(60);
            Weathered(10);
            yield return Round("cost");
            var timing=new FrameTiming[1];
            var spent=new[]{new List<double>(),new List<double>()};
            // EntryHeat.LateUpdate writes these globals after the coroutine resumes.
            var sides=Sides;
            var ice=new IceLoad(0x6060);
            int kind=0, mismatches=0;
            Vector4 ground=Shader.GetGlobalVector("_Snow"), coat=Shader.GetGlobalVector("_SnowCoat");
            Require(ground.x>.004f && coat.x>.004f && coat.y>.004f,FormattableString.Invariant($"snow lies on her, ground {ground:F3} coat {coat:F3}"));
            Vector4 Ground() => kind==0 ? new Vector4(0,ground.y,ground.z,ground.w) : ground;
            Vector4 Coat() => kind==0 ? new Vector4(0,0,coat.z,coat.w) : coat;
            var rendered=new int[2];
            void Apply(ScriptableRenderContext context,Camera camera)
            {
                if(camera!=game.eyes) return;
                if(kind==0) HullFrost.Show(default,default,default,0);
                else HullFrost.Show(ice,sides,sides,0);
                Shader.SetGlobalVector("_Snow",Ground());
                Shader.SetGlobalVector("_SnowCoat",Coat());
            }
            void Verify(ScriptableRenderContext context,Camera camera)
            {
                if(camera!=game.eyes) return;
                var drift=kind==0 ? Vector4.zero : sides;
                var hoar=kind==0 ? Vector4.zero : new Vector4(ice.Hull,ice.Engines,0,0);
                if(Shader.GetGlobalVector("_HullDrift")!=drift || Shader.GetGlobalVector("_LandDrift")!=drift ||
                    Shader.GetGlobalVector("_HullHoar")!=hoar || Shader.GetGlobalVector("_Snow")!=Ground() ||
                    Shader.GetGlobalVector("_SnowCoat")!=Coat()) mismatches++;
                rendered[kind]++;
            }
            Log($"sides cost {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType} {game.eyes.pixelWidth}x{game.eyes.pixelHeight} bow drift {sides:F3}");
            ulong stamp=0;
            RenderPipelineManager.beginCameraRendering+=Apply;
            RenderPipelineManager.endCameraRendering+=Verify;
            try
            {
                for(int round=0;round<240;round++)
                {
                    kind=round%2;
                    for(int i=0;i<12;i++)
                    {
                        FrameTimingManager.CaptureFrameTimings();
                        yield return frames(1);
                        if(FrameTimingManager.GetLatestTimings(1,timing)==0 || timing[0].frameStartTimestamp<=stamp) continue;
                        stamp=timing[0].frameStartTimestamp;
                        if(i>5 && timing[0].gpuFrameTime>0) spent[kind].Add(timing[0].gpuFrameTime);
                    }
                }
                for(kind=0;kind<2;kind++)
                {
                    yield return frames(24);
                    save($"sides-{Fleet.Active.Name}-cost-{(kind==0 ? "off" : "on")}");
                }
                kind=1;
            }
            finally
            {
                RenderPipelineManager.beginCameraRendering-=Apply;
                RenderPipelineManager.endCameraRendering-=Verify;
            }
            Log($"sides cost rendered {rendered[0]} off {rendered[1]} on, {mismatches} mismatches, GPU samples {spent[0].Count} off {spent[1].Count} on");
            if(mismatches!=0 || rendered[0]<1440 || rendered[1]<1440 || spent[0].Count<10 || spent[1].Count<10)
                throw new InvalidOperationException("Hull snow needs verified camera renders and GPU timings in both states");
            foreach(var list in spent) list.Sort();
            double off=spent[0][spent[0].Count/20], on=spent[1][spent[1].Count/20];
            Log($"sides cost GPU p05 {off:F4} ms without, {on:F4} ms with, delta {on-off:F4} ms");
        }
    }

    public static partial class HomeViews
    {
        // One room with a door and a window, standing in the storm.
        public static IEnumerator Wintry(Expedition owner,Func<int,IEnumerator> wait,Action<string> picture)
        {
            (game,save,frames)=(owner,picture,wait);
            var site=Cabin(owner);
            game.enabled=true;
            yield return frames(60);
            game.enabled=false;
            var heat=UnityEngine.Object.FindAnyObjectByType<EntryHeat>();
            var frost=(HullFrost)typeof(EntryHeat).GetField("frost",Hidden).GetValue(heat);
            for(int i=0;i<600;i++) frost.Tick(game,1,0);
            var wind=Quaternion.Inverse(game.Rotation)*game.weather.Airflow.SurfaceWind;
            wind.y=0;
            wind.Normalize();
            var middle=World(site,new Vector3(4.5f,1.4f,1.5f));
            foreach(var (name,way) in new[]{("wind",-wind),("lee",wind)})
            {
                var eye=middle+(way+.35f*Vector3.Cross(way,Vector3.up)).normalized*11+Vector3.up*.6f;
                game.transform.position=eye-Vector3.up*1.7f;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(middle-eye));
                game.eyes.fieldOfView=60;
                for(int i=0;i<40;i++) { game.weather.Simulate(game,1f/60); yield return frames(1); }
                save("sides-home-"+name);
            }
            var inside=World(site,new Vector3(1,1.7f,1));
            game.transform.position=inside-Vector3.up*1.7f;
            game.eyes.transform.SetPositionAndRotation(inside,Quaternion.LookRotation(World(site,new Vector3(8,1,2))-inside));
            for(int i=0;i<40;i++) { game.weather.Simulate(game,1f/60); yield return frames(1); }
            save("sides-home-inside");
            Clear();
        }

        // From the storm through a door that looks into the wind, with real keys. The front
        // was put here all at once, so its minutes are given to the walls first.
        public static IEnumerator WalkIn(Expedition owner,Func<int,IEnumerator> wait,Action<string> picture,Action<Key[]> keys,Action<float,float> look)
        {
            (game,save,frames,press,face)=(owner,picture,wait,keys,look);
            game.gameObject.AddComponent<Painter>();
            Ledger.Provision(0,50000);
            var wind=game.weather.Airflow.SurfaceWind;
            HomeSite site=null;
            Room(ref site,Find(2,2,1.8f,0,Mathf.Repeat(Mathf.Atan2(wind.x,wind.z)*Mathf.Rad2Deg,360),30),0,1,0,1,
                new Dictionary<ushort,HomeKind>{ [K(1,0,0,2)]=HomeKind.Door, [K(0,0,0,2)]=HomeKind.Window });
            Fit(site,HomeKind.Lamp,new Vector3(1.5f,2.75f,1.5f),0,HomeMount.Ceiling);
            Fit(site,HomeKind.Battery,new Vector3(1.5f,0,4.2f),180,HomeMount.Floor);
            Fit(site,HomeKind.Locker,new Vector3(3.6f,0,4.2f),180,HomeMount.Floor);
            Fill(site,9);
            Vector3 Feet() => game.Home.Into(site,game.transform.position);
            void Tell(string label)
            {
                var snow=game.weather.Snow;
                Debug.Log(FormattableString.Invariant($"LOOK snow shelter home {label} feet {Feet():F2} indoors {game.Home.Indoors} fall {snow.Air.Fall:F2} ground {snow.Lying:F2} land sides {Shader.GetGlobalVector("_LandDrift"):F2} suit {snow.Suit:F2}"));
                picture("sides-home-"+label);
            }
            var frost=(HullFrost)typeof(EntryHeat).GetField("frost",Hidden).GetValue(UnityEngine.Object.FindAnyObjectByType<EntryHeat>());
            for(int i=0;i<600;i++) frost.Tick(game,1,0);
            site.Plan(new Vector3(3,0,-6.5f),out double east,out double north);
            if(!game.Home.Ground(OceanWorld.World,east,north,out float ground)) throw new InvalidOperationException("No ground before the door");
            Time.captureDeltaTime=1f/60;
            game.eyes.fieldOfView=60;
            Stand(World(site,new Vector3(3,ground-site.Anchor.Level+.1f,-6.5f)));
            game.Feet.Reset();
            yield return Settle(270);
            yield return Aim(World(site,new Vector3(3,1.2f,-1.5f)));
            Tell("before");
            press(new[]{Key.W});
            bool sill=false;
            for(int i=0;i<900 && Feet().z<1.4f;i++)
            {
                Look(World(site,new Vector3(3,1.35f,4)));
                if(game.Prompt.Contains("Open door"))
                {
                    press(Array.Empty<Key>());
                    yield return Tap(Key.E);
                    yield return frames(40);
                    Tell("open");
                    press(new[]{Key.W});
                }
                if(!sill && Feet().z>-1.5f) { sill=true; Tell("sill"); }
                yield return frames(1);
            }
            press(Array.Empty<Key>());
            Require(sill && game.Home.Indoors,$"through the door on foot, {Feet():F2}");
            yield return Aim(World(site,new Vector3(1.5f,1.1f,4.4f)));
            Tell("entered");
            yield return Aim(World(site,new Vector3(3,1,-1.5f)));
            Tell("door-behind");
            yield return frames(270);
            foreach(var (name,at) in new[]{("inside-door",new Vector3(3,1.1f,-1.5f)),("inside-window",new Vector3(0,1.3f,-1.5f)),
                ("inside-back",new Vector3(1.5f,1.1f,4.4f)),("inside-floor",new Vector3(.4f,0,.6f))})
            {
                yield return Aim(World(site,at));
                yield return frames(40);
                Tell(name);
            }
            game.enabled=false;
            Time.captureDeltaTime=0;
            Clear();
        }
    }
}
#endif

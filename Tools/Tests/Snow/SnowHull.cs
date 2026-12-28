#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Heliopause
{
    // Driven snow and hoar on a ship, on vehicles and on a home, from the windward and
    // the lee side at the same moment. HELIOPAUSE_LOOK_VIEWS=snow-sides, -sides-hoar,
    // -sides-home or -sides-cost, for HELIOPAUSE_SHIP.
    public static partial class SnowChecks
    {
        static HullFrost Frost => (HullFrost)typeof(EntryHeat).GetField("frost",Hidden).GetValue(UnityEngine.Object.FindAnyObjectByType<EntryHeat>());
        static Vector4 Sides => ((DriftLoad)typeof(HullFrost).GetField("hull",Hidden).GetValue(Frost)).Sides;

        static void Bare()
        {
            typeof(HullFrost).GetField("hull",Hidden).SetValue(Frost,default(DriftLoad));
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
            var cold=RimeSite(1,24);
            yield return Park(cold);
            yield return Sun(24);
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

        // Frame by frame by turns, so that others on the machine disturb both alike.
        static IEnumerator Dues()
        {
            Front(WeatherPreset.Rain,14);
            yield return Run(60);
            Weathered(10);
            yield return Round("cost");
            var timing=new FrameTiming[1];
            var spent=new[]{new List<double>(),new List<double>()};
            for(int round=0;round<240;round++)
            {
                int kind=round%2;
                for(int i=0;i<12;i++)
                {
                    if(kind==0) HullFrost.Show(default,default,default,0); else HullFrost.Show(new IceLoad(0x6060),Sides,Sides,0);
                    FrameTimingManager.CaptureFrameTimings();
                    yield return frames(1);
                    if(i>5 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) spent[kind].Add(timing[0].gpuFrameTime);
                }
            }
            foreach(var list in spent) list.Sort();
            if(spent[0].Count>9 && spent[1].Count>9) Log($"sides cost {spent[0][spent[0].Count/20]:F3} ms without, {spent[1][spent[1].Count/20]:F3} ms with, best twentieth of {spent[0].Count} frames");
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
    }
}
#endif

using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Heliopause
{
    public static class FlightChecks
    {
        static void Check(bool pass,string failure)
        {
            if (!pass) throw new InvalidOperationException(failure);
        }

        // A crest belongs to its place on the globe, not to the ship that looks
        // at it. Away from the equator the two ways to count north differ most.
        static void CheckSwell()
        {
            int home=OceanWorld.World;
            OceanWorld.World=0;
            var air=new Squall();
            var ship=new SeaState();
            var other=new SeaState();
            double east=.6*OceanWorld.Radius, north=0;
            while(OceanWorld.ChartHeight(east,north)>-20 || OceanWorld.ChartHeight(east+30,north+40)>-20) north+=500;
            ship.Sample(east,north,air,100);
            other.Sample(east+30,north+40,air,100);
            float seen=ship.Surface(new Vector3(30,0,40))-ship.Mean, there=other.Surface(Vector3.zero)-other.Mean;
            Check(Mathf.Abs(seen-there)<.02f,$"The swell moves along with the ship, {seen:F3} against {there:F3} m");
            OceanWorld.World=home;
        }

        [MenuItem("Heliopause/Validate vessel")]
        public static void Validate()
        {
            CheckSwell();
            var battery=new PowerSupply();
            battery.Tick(1,float.NaN,true,1,0);
            Check(double.IsPositiveInfinity(battery.HoursLeft) && battery.Percent==100,"Invalid load corrupted pack");
            battery.Tick(3600,.04f,false,0,0);
            Check(battery.Percent>99.99f && battery.Percent<100,"Light load was lost or excessive");
            Check(Math.Abs(battery.HoursLeft-59999)<.01,"Light-load endurance is incorrect");
            battery.Tick(900,0,true,1,0);
            Check(Mathf.Abs(battery.Percent-50)<.01f,"Full thrust drain is incorrect");
            Check(Math.Abs(battery.HoursLeft*3600-900)<.1,"Endurance did not follow engine load");
            battery.Tick(3600,0,true,1,0);
            Check(!battery.Live && battery.Draw==0 && battery.Percent==0 && battery.HoursLeft==0,"Empty supply kept delivering power");
            EphemerisTable.Validate(Check);
            foreach(int world in new[]{0,1})
            {
                var path=new Orbit(0,.15,world);
                double speed=path.Speed;
                Check(path.OrbitSafe && path.World==world,"Invalid circular arrival");
                Check(!path.Burn(double.NaN) && path.Speed==speed,"Invalid burn changed velocity");
                Check(path.Burn(12,.12),"Finite burn rejected");
                var (low,high)=path.Apsides();
                Check(low<path.Altitude && high>path.Altitude,"Burn did not change the orbit");
                // More than one turn under six pulls, beside an independent path.
                var (place,pace)=EphemerisTable.Fall(path,10000);
                path.Advance(10000);
                Check(Unity.Mathematics.math.distance(place,path.BarycentricPosition)<1 &&
                    Unity.Mathematics.math.distance(pace,path.BarycentricVelocity)<.001,"An unpowered orbit does not follow gravity");
                var fall=new Orbit(0,0,world);
                Check(fall.Burn(-1000) && fall.IsBound && !fall.OrbitSafe && fall.Apsides().low<0,
                    "Retrograde burn did not create a surface-crossing trajectory");
                var escape=new Orbit(0,0,world);
                Check(escape.Burn(1000) && !escape.IsBound && !escape.OrbitSafe &&
                    double.IsPositiveInfinity(escape.Apsides().high),"Escape burn was inhibited or retained a false apoapsis");
                // Every world has a day of its own length.
                double night=.5*SolarSystem.DayOf(world);
                var dawn=SolarSystem.Surface(world,0,0,0,0);
                var dusk=SolarSystem.Surface(world,0,0,0,night);
                Check(dawn.Direction.y*dusk.Direction.y<0 && Mathf.Min(dawn.Visibility,dusk.Visibility)<.001f &&
                    Mathf.Max(dawn.Visibility,dusk.Visibility)>.99f,"Surface daylight did not follow the solar orbit");
                var light=Avionics.Daylight(world,0,0,0);
                var dark=Avionics.Daylight(world,0,0,night);
                Check(light.metres==0 && light.elevation>0 && dark.metres>0 && dark.elevation<0,
                    "Daylight guidance disagrees with surface illumination");
                // Follow the indicated great-circle arc from the night side.
                double arc=dark.metres/OceanWorld.RadiusOf(world), heading=dark.heading*Math.PI/180;
                double lat=Math.Asin(Math.Sin(arc)*Math.Sin(heading));
                double lon=Math.Atan2(Math.Sin(arc)*Math.Cos(heading),Math.Cos(arc));
                var horizon=SolarSystem.Surface(world,lat,lon,0,night);
                Check(Math.Abs(horizon.Direction.y)<.01,"Indicated day boundary misses the solar horizon");
            }
            var drift=Avionics.Drift(new Vector3(3,17,4),Vector2.right);
            Check(drift==new Vector2(-4,3),"Landing drift does not follow ship heading");
            var star=SolarSystem.Centre(0);
            var distance=new Unity.Mathematics.double3(.1*SolarSystem.Distance,0,0);
            var near=SolarSystem.At(star+distance,0);
            var far=SolarSystem.At(star+2*distance,0);
            Check(far.Flux>0 && Mathf.Abs(near.Flux/far.Flux-4)<.001f && !near.Fatal &&
                SolarSystem.At(star,0).Fatal,"Solar exposure violates inverse square falloff or photosphere boundary");

            var a=new Squall();
            var b=new Squall();
            for (var i=0;i<600;i++) { a.Tick(1f/60,390,Vector3.zero); b.Tick(1f/60,390,Vector3.zero); }
            Check(a.Wind==b.Wind && a.Drift==b.Drift && a.Drift.sqrMagnitude>1,"Wind and drift diverged");
            a.Tick(.25f,Squall.AtmosphereTop,Vector3.zero);
            Check(a.Wind==Vector3.zero,"Wind reached orbit");

            float previous=0;
            for (int i=0;i<=300;i++)
            {
                Vector3 travel=Expedition.HatchTravel(i/300f);
                Check(travel.x==0 && travel.y==0 && travel.z<=previous,"Hatch left its pocket");
                previous=travel.z;
            }
            Check(Mathf.Approximately(previous,-1.146f),"Incorrect hatch travel");

            var e=Object.FindAnyObjectByType<Expedition>();
            Check(e && e.systems && e.avionics && e.joinery && e.weather && e.damage,"Missing vessel systems");
            var audio=e.sounds;
            Check(audio && audio.enabled,"Missing cabin audio routing");
            var cues=new[]{audio.chair,audio.bunk,audio.panelOn,audio.panelOff,audio.relayOn,audio.ignition,audio.lift,
                audio.hatchOpen,audio.hatchClose,audio.shower,audio.warpStart,audio.warpEnd,audio.warpLoop};
            var clips=new System.Collections.Generic.HashSet<AudioClip>();
            foreach(var clip in cues)
                Check(clip && clip.length>0 && clips.Add(clip),"Missing, empty or duplicate cabin or flight cue");
            foreach(var name in new[]{"Air","Rain","Gust","ThunderNear","ThunderRoll","ThunderFar"})
            {
                var clip=Resources.Load<AudioClip>("Storm/"+name);
                Check(clip && clip.channels==2 && clip.frequency>=44100 && clip.samples>0 && clips.Add(clip),
                    "Missing, duplicated or degraded storm recording: "+name);
            }
            foreach(MusicDirector.Mood mood in System.Enum.GetValues(typeof(MusicDirector.Mood)))
                Check(mood==MusicDirector.Mood.None || Resources.Load<AudioClip>(MusicDirector.Recording(mood)),"Missing piece of music: "+mood);
            Check((Physics.DefaultRaycastLayers & (1 << e.gameObject.layer))==0,"Player blocks interaction rays");
            Check(!GameObject.Find("Thermostat") && !e.joinery.GetComponentInChildren<TextMesh>(),"Legacy wall controls or text present");
            Check(new SerializedObject(e.joinery).FindProperty("leaves").arraySize==30,"Missing movable cabin panels");
            Check(new SerializedObject(e.avionics).FindProperty("typeface").objectReferenceValue,"Missing instrument font");
            Check(QualitySettings.activeColorSpace==ColorSpace.Linear,"Linear lighting required for exposure and sky occlusion");
            foreach(var guid in AssetDatabase.FindAssets("t:Material",new[]{"Assets/Heliopause/Materials","Assets/Heliopause/Shore"}))
            {
                var path=AssetDatabase.GUIDToAssetPath(guid);
                var surface=AssetDatabase.LoadAssetAtPath<Material>(path);
                Check(surface && surface.shader && surface.shader.isSupported,"Unsupported surface at "+path);
                if(surface.shader.name!="Universal Render Pipeline/Lit") continue;
                float smoothness=surface.GetFloat("_Smoothness"), metallic=surface.GetFloat("_Metallic");
                Check(smoothness>=0 && smoothness<=1 && metallic>=0 && metallic<=1,"Invalid physical material at "+path);
                Check(!surface.name.StartsWith("Hull") || metallic==0 || metallic==1 || surface.GetTexture("_MetallicGlossMap"),
                    "Mixed bare and painted hull surfaces need a metallic mask at "+path);
            }
            foreach (var guid in AssetDatabase.FindAssets("t:Shader",new[]{"Assets/Heliopause"}))
            {
                var file=AssetDatabase.GUIDToAssetPath(guid);
                var shader=AssetDatabase.LoadAssetAtPath<Shader>(file);
                Check(shader && !ShaderUtil.ShaderHasError(shader),"Shader failed to import at "+file);
            }
            if (!Application.isPlaying)
            {
                float initial=e.systems.Fahrenheit;
                Check(Mathf.Approximately(initial,69.8f),$"Expected cabin to start at 21 C (69.8 F), got {initial} F");
            }
            var deck=GameObject.Find("Tide pools").GetComponent<MeshCollider>();
            Physics.SyncTransforms();
            foreach (string name in new[]{"GearFLFoot","GearFRFoot","GearRLFoot","GearRRFoot"})
            {
                var bnd=GameObject.Find(name).GetComponent<Renderer>().bounds;
                Check(deck.Raycast(new Ray(bnd.center+Vector3.up,Vector3.down),out var hit,3)
                    && Mathf.Abs(bnd.min.y-hit.point.y)<.001f,name+" lost contact with the shelf");
            }
        }

        // Exercise actual panel hit testing at the pilot's eye position. Restore every circuit.
        public static void ValidateHelm(Expedition e)
        {
            Check(e.Seat==Expedition.Station.Helm && e.systems.IsOn("Instruments"),"Sit at a powered helm first");
            Check(e.systems.Target(new(.13f,1.63f,1.48f),Quaternion.Euler(5,0,0)*Vector3.forward)==null,
                "Instrument lighting blocks the helm seat");
            Vector3 eye=e.eyes.transform.position;
            var screen=e.avionics.transform.Find("MFD 2");
            string Hit(Transform face,float x,float y,bool click,bool held=false) =>
                e.avionics.PointAt(eye,(face.TransformPoint(x,y,0)-eye).normalized,click,held);
            string[] names={"Cabin","Galley","Reading","Chart","Heater","Ventilation","Deck","Washroom","Porch","Landing"};
            for(int i=0;i<names.Length;i++)
            {
                string circuit=names[i];
                float x=i<5?-.115f:.115f, y=.010f-i%5*.026f;
                bool before=e.systems.IsOn(circuit);
                // A hull whose washroom became a utility room names the switch after it.
                string label=circuit=="Washroom" && e.Hull.UtilityRoom ? "Utility lamps" : circuit;
                Check(Hit(screen,x,y,false)==label,"Wrong target on "+circuit);
                try
                {
                    Hit(screen,x,y,true);
                    Check(e.systems.IsOn(circuit)!=before,circuit+" failed to switch");
                }
                finally
                {
                    if(e.systems.IsOn(circuit)!=before) e.systems.Toggle(circuit);
                }
            }
            var seen=new System.Collections.Generic.HashSet<string>();
            for(int i=0;i<3;i++)
            {
                var rail=e.avionics.transform.Find("Controls "+i);
                for(int j=0;j<6;j++)
                {
                    string action=Hit(rail,(j-2.5f)*.064f,0,false);
                    bool enabled=(i*6+j) switch
                    {
                        0=>!e.InOrbit && !e.Afloat,
                        1=>e.DriveReady,
                        2=>e.DriveReady && (e.Hovering || e.InOrbit),
                        4=>e.InOrbit && e.Path.OrbitSafe,
                        7=>e.Limiter>0,
                        8=>e.Limiter<1,
                        9=>!e.GearBlocked,
                        _=>true
                    };
                    Check(enabled ? action!=null && seen.Add(action) : action==null,"Invalid key on rail "+i+", position "+j);
                }
            }
            var dial=e.avionics.transform.Find("MFD 1");
            float previous=e.Limiter;
            try
            {
                float[] positions={.21f,.343f,.49f};
                foreach(float target in positions)
                {
                    float angle=(target*2-1)*132*Mathf.Deg2Rad;
                    Hit(dial,-.121f+.087f*Mathf.Sin(angle),-.006f+.087f*Mathf.Cos(angle),target==positions[0],true);
                    Check(Mathf.Abs(e.Limiter-target)<.001f,"Speed limit failed to follow pointer");
                }
                Hit(dial,-.121f,.081f,false);
                Check(Mathf.Abs(e.Limiter-.49f)<.001f,"Speed limit moved after release");
            }
            finally
            {
                Hit(dial,-.121f,.081f,false);
                e.SetLimiter(previous);
            }
            e.systems.Toggle("Instruments");
            try { Check(Hit(screen,-.115f,.010f,false)==null,"Unpowered display accepted input"); }
            finally { e.systems.Toggle("Instruments"); }
        }
    }
}

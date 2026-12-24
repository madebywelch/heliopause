using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    public sealed class Avionics : MonoBehaviour
    {
        static readonly Color32 Green = new(166,255,189,255);
        static readonly Color32 Amber = new(255,184,86,255);
        const float PlotRadius = .094f;
        const float RadarRange = 25;

        [Serializable]
        sealed class Dial
        {
            public Transform pointer;
            public TextMesh title, reading, unit;

            public void Set(string name, string value, string units, float bearing)
            {
                Write(title,name);
                Write(reading,value);
                Write(unit,units);
                pointer.localRotation = Quaternion.Euler(0,0,-bearing);
            }
        }

        [SerializeField] Expedition game;
        [SerializeField] Dial port, center, starboard, berth;
        [SerializeField] TextMesh plotMode, plotValue, plotUnit, air, hull, hatch;
        [SerializeField] Transform target, walker, terrain;
        float nextSample;

        // Rows run left to right, then top to bottom within each side bank.
        static readonly string[] Commands =
        {
            "Cabin","Reading","Galley","Deck","Heater","Ventilation","Landing","Porch",
            "Ocean","Hover","Instruments","Orbit","Warp","Decrease","Engine","Increase"
        };
        static readonly string[] ScreenNames =
        {
            "Change port readout","Change navigation scale","Change primary readout",
            "Change systems page","Change starboard readout"
        };

        [SerializeField] Transform[] keys, indicators, screens;
        [SerializeField] GameObject displays, scaleMarks;
        readonly bool[] alternate = new bool[5];
        bool Powered => !game.systems || game.systems.IsOn("Instruments");

        // Test the control faces in their own planes. Only the helm calls this
        // method, so keys don't need gameplay colliders in the narrow cockpit.
        public string PointAt(Vector3 origin, Vector3 direction, bool activate)
        {
            if (keys == null || direction.sqrMagnitude < .0001f) return null;
            direction.Normalize();
            int selected = -1;
            float nearest = 2.4f;
            for (int i=0; i<keys.Length+screens.Length; ++i)
            {
                int screen = i-keys.Length;
                bool round = screen>=0 && screen%2==0;
                var t = screen>=0 ? screens[screen] : keys[i];
                float forward = Vector3.Dot(direction,t.forward);
                if (forward < .01f) continue;
                float distance = Vector3.Dot(t.position-origin,t.forward)/forward;
                if (distance<=0 || distance>=nearest) continue;
                Vector3 p = t.InverseTransformPoint(origin+direction*distance);
                if (round)
                {
                    if (p.sqrMagnitude > .126f*.126f) continue;
                }
                else
                {
                    float halfWidth = screen>=0 ? .185f : i<8 ? .082f : i<13 ? .172f : .151f;
                    float halfHeight = screen>=0 ? .127f : .058f;
                    if (Mathf.Abs(p.x)>halfWidth || Mathf.Abs(p.y)>halfHeight) continue;
                }
                nearest = distance;
                selected = i;
            }
            if (selected<0) return null;
            int page = selected-keys.Length;
            if (page>=0 && Powered)
            {
                if (activate)
                {
                    alternate[page] = !alternate[page];
                    Sample();
                }
                if (page==1 && game.InOrbit) return "Change orbit readout";
                if (page==1 && game.Afloat) return "Select pitch or roll";
                if (page==1 && game.InTransit) return "Select drift or bank";
                return ScreenNames[page];
            }
            string action = page>=0 ? "Instruments" : Commands[selected];
            if (selected>=8 && selected<keys.Length && selected!=10)
            {
                if (activate)
                {
                    game.HelmAction(action);
                    Sample();
                }
                return action switch
                {
                    "Orbit" => game.InOrbit ? "Return to shore" : "Launch to orbit",
                    "Ocean" => game.InOrbit ? "Descend over ocean" : "Ocean transfer",
                    "Hover" => game.Hovering ? "Set down" : "Engage hover",
                    "Engine" => game.EngineOn ? "Shut down engine" : "Start engine",
                    "Increase" => "Increase throttle",
                    "Decrease" => "Reduce throttle",
                    _ => "Toggle orbital time warp"
                };
            }
            if (activate)
            {
                game.systems.Toggle(action);
                Sample();
            }
            return (game.systems.IsOn(action) ? "Switch off " : "Switch on ")+action;
        }

        bool ControlLit(int index) => Commands[index] switch
        {
            "Ocean" => game.Afloat,
            "Hover" => game.Hovering,
            "Orbit" => game.InOrbit,
            "Warp" => game.Warp>1,
            "Engine" => game.EngineOn,
            "Increase" => game.EngineOn && game.Throttle<1,
            "Decrease" => game.EngineOn && game.Throttle>0,
            _ => game.systems && game.systems.IsOn(Commands[index])
        };

#if UNITY_EDITOR
        // Shipyard bakes the display hierarchy into the scene. Only telemetry changes in play mode.
        public void Initialize(Expedition expedition)
        {
            game = expedition;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var material = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Heliopause/Materials/Status.mat");
            var panel = Mount(transform,"Instruments",Vector3.zero,Quaternion.Euler(0,180,0));
            var tilt = Quaternion.Euler(21,0,0);
            Vector3 pivot = new(0,0,1.747f);
            Transform Station(Transform parent, string name, int column, Vector3 center, Quaternion slope)
            {
                var turn = Quaternion.Euler(0,column*18,0);
                return Mount(parent,name,pivot+turn*(center-pivot),turn*slope);
            }

            Transform Screen(int column, bool round)
            {
                // Match the machined recesses in Tools/Blender/cabin.py.
                Vector3 p = new(0,.932f,3.297f);
                p += tilt * (round ? new Vector3(0,.02f,-.196f) : new Vector3(0,0,-.168f));
                return Station(panel,"Station "+column,column,p,tilt);
            }

            TextMesh Text(Transform face, string name, float x, float y, float height)
            {
                var mount = Mount(face,name,new Vector3(x,y,-.001f),Quaternion.identity);
                var label = mount.gameObject.AddComponent<TextMesh>();
                label.font = font;
                label.anchor = TextAnchor.MiddleCenter;
                label.alignment = TextAlignment.Center;
                label.fontSize = 72;
                label.characterSize = height * 10 / 51;
                label.color = Green;
                var renderer = mount.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = font.material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                return label;
            }

            Transform Mark(Transform face, string name, float width, float length)
            {
                var t = Mount(face,name,new Vector3(0,0,-.002f),Quaternion.identity);
                t.localScale = new Vector3(width,length,.001f);
                t.gameObject.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                var renderer = t.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                return t;
            }

            Dial Gauge(Transform face)
            {
                var spindle = Mount(face,"Bearing",Vector3.zero,Quaternion.identity);
                Mark(spindle,"Index",.009f,.023f).localPosition = new Vector3(0,.093f,-.003f);
                return new Dial
                {
                    pointer = spindle,
                    title = Text(face,"Channel",0,.043f,.016f),
                    reading = Text(face,"Reading",0,0,.033f),
                    unit = Text(face,"Units",0,-.043f,.016f)
                };
            }

            port = Gauge(Screen(-2,true));
            center = Gauge(Screen(0,true));
            starboard = Gauge(Screen(2,true));
            berth = Gauge(Mount(panel,"Nook",new Vector3(1.503f,1.378f,.607f),Quaternion.Euler(0,90,0)));

            var systems = Screen(1,false);
            air = Text(systems,"Suit",0,.08f,.029f);
            hull = Text(systems,"Integrity",0,0,.029f);
            hatch = Text(systems,"Airlock",0,-.08f,.029f);
            var navigation = Screen(-1,false);
            plotMode = Text(navigation,"Target",.098f,.055f,.019f);
            plotValue = Text(navigation,"Range",.098f,0,.031f);
            plotUnit = Text(navigation,"Units",.098f,-.056f,.019f);
            var map = Mount(navigation,"Plot",new Vector3(-.072f,0,0),Quaternion.identity);
            target = Mark(map,"Station",.013f,.013f);
            walker = Mark(map,"Suit",.008f,.008f);
            terrain = Mount(map,"Outcrops",Vector3.zero,Quaternion.identity);

            screens = new[] {port.pointer.parent,navigation,center.pointer.parent,systems,starboard.pointer.parent};
            displays = panel.gameObject;
            scaleMarks = transform.Find("ScaleMarks").gameObject;
            var controls = Mount(transform,"Helm controls",Vector3.zero,Quaternion.Euler(0,180,0));
            keys = new Transform[Commands.Length];
            indicators = new Transform[keys.Length];
            for (int i=0; i<keys.Length; i++)
            {
                bool side = i<8;
                var angle = side ? tilt : Quaternion.Euler(48,0,0);
                int column = side ? (i<4 ? -3 : 3) : (i<13 ? i-10 : i-14);
                Vector3 p = side
                    ? new Vector3(0,.932f,3.297f) +
                      angle * new Vector3(i%2==0 ? -.088f : .088f,i%4<2 ? .065f : -.065f,-.189f)
                    : (i<13 ? new Vector3(0,.785f,3.043f) : new Vector3(0,.685f,2.933f)) + angle*new Vector3(0,0,-.09f);
                keys[i] = Station(controls,Commands[i],column,p,angle);
                var led = Mark(keys[i],"Power",side?.065f:.033f,.011f);
                led.localPosition = side ? new Vector3(0,.022f,-.002f) : new Vector3(.109f,0,-.002f);
                indicators[i] = led;
            }

            // Plot the nearest protruding lava bench on each radial transect.
            // These rocks are immobile relative to the landed ship.
            var benches = game.weather.landscape.Find("Basalt shelf/Lava benches");
            if (benches && benches.TryGetComponent<MeshCollider>(out var rocks))
            {
                Physics.SyncTransforms();
                for (int i=0; i<24; ++i)
                {
                    var direction = Quaternion.Euler(0,i*15,0) * Vector3.forward;
                    for (float r=5; r<RadarRange; r+=.5f)
                    {
                        var ray = new Ray(direction*r + Vector3.up*5,Vector3.down);
                        if (!rocks.Raycast(ray,out var hit,6.1f)) continue;
                        var mark = Mark(terrain,"Return",.003f,.006f);
                        mark.localPosition = Plot(hit.point);
                        break;
                    }
                }
            }
            Sample();
        }

        static Transform Mount(Transform parent, string name, Vector3 position, Quaternion rotation)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent,false);
            t.SetLocalPositionAndRotation(position,rotation);
            return t;
        }
#endif

        Vector3 Plot(Vector3 p)
        {
            float range = alternate[1] ? RadarRange*2 : RadarRange;
            Vector2 offset = Vector2.ClampMagnitude(new Vector2(p.x,p.z)/range,1)*PlotRadius;
            return new Vector3(offset.x,offset.y,-.003f);
        }

        static void Write(TextMesh label,string value,bool warn=false)
        {
            if (label.text != value) label.text = value;
            Color tint = warn ? Amber : Green;
            if (label.color != tint) label.color = tint;
        }

        void LateUpdate()
        {
            if (!game || game.Paused || Time.time < nextSample) return;
            nextSample = Time.time + .1f;
            Sample();
        }

        void Sample()
        {
            for (int i=0; i<keys.Length; ++i)
            {
                var led = indicators[i].gameObject;
                bool lit = ControlLit(i);
                if (lit != led.activeSelf) led.SetActive(lit);
            }
            bool powered = Powered;
            if (displays.activeSelf != powered) displays.SetActive(powered);
            if (scaleMarks.activeSelf != powered) scaleMarks.SetActive(powered);
            if (!powered) return;
            var wind = game.weather.Airflow.Wind;
            float from = Mathf.Repeat(Mathf.Atan2(-wind.x,-wind.z)*Mathf.Rad2Deg,360);
            float integrity = game.damage ? game.damage.Integrity : 100;
            bool fault = game.damage && !game.damage.CanSeal;
            if (alternate[3] && game.systems)
            {
                Write(air,$"CABIN    {game.systems.Temperature:0.0} C");
                Write(hull,game.systems.IsOn("Heater") ? "HEAT ON" : "HEAT OFF");
                Write(hatch,game.systems.IsOn("Ventilation") ? "FAN ON" : "FAN OFF");
            }
            else
            {
                Write(air,$"SUIT O2    {game.Air:0}%",game.Air < 25);
                Write(hull,$"HULL    {integrity:0}%",integrity < 70);
                Write(hatch,fault ? "SEAL FAULT" : game.DoorOpen ? "HATCH OPEN" : "SEALED",fault || game.DoorOpen);
            }
            terrain.localScale = alternate[1] ? new Vector3(.5f,.5f,1) : Vector3.one;
            bool local = !game.InOrbit && (!game.InTransit || game.Hovering || game.Afloat);
            terrain.gameObject.SetActive(local && !game.Hovering && !game.Afloat);
            walker.gameObject.SetActive(local && game.Outside);
            walker.localPosition = Plot(game.transform.position);
            if (game.InOrbit)
            {
                var path = game.Path;
                var (low,high) = path.Apsides();
                float phase = Mathf.Repeat((float)path.Angle*Mathf.Rad2Deg,360);
                port.Set("PERI",$"{low/1000:0.0}","KM",Mathf.Lerp(-135,135,(float)low/600000));
                center.Set("ALT",$"{path.Altitude/1000:0.0}","KM",phase);
                starboard.Set("APO",$"{high/1000:0.0}","KM",Mathf.Lerp(-135,135,(float)high/600000));
                berth.Set("ORBIT",$"{phase:0.0}","DEG",phase);
                target.localPosition = Quaternion.Euler(0,0,-phase) * new Vector3(0,PlotRadius,-.004f);
                Write(plotMode,alternate[1] ? "WARP" : "SPEED");
                Write(plotValue,alternate[1] ? game.Warp.ToString() : $"{path.Speed:0}");
                Write(plotUnit,alternate[1] ? "X" : "M/S");
                AlternateChannels(integrity);
                return;
            }

            var relative = game.probe.position-transform.position;
            float bearing = Mathf.Repeat(Mathf.Atan2(relative.x,relative.z)*Mathf.Rad2Deg,360);
            string speed = wind.magnitude.ToString("0.0");
            if (!game.Hovering && !game.Afloat) port.Set("WIND",speed,"M/S",from);
            berth.Set("WIND",speed,"M/S",from);
            if (game.Afloat)
            {
                Vector2 tilt = game.weather.sea.Tilt;
                port.Set("WIND",speed,"M/S",from);
                center.Set("FROM",$"{from:000}","DEG",from);
                target.localPosition = new Vector3(tilt.y,-tilt.x,0)*(PlotRadius/8) + Vector3.back*.004f;
                Write(plotMode,alternate[1] ? "PITCH" : "ROLL");
                Write(plotValue,(alternate[1] ? tilt.x : tilt.y).ToString("0.0"));
                Write(plotUnit,"DEG");
            }
            else if (local)
            {
                if (game.Hovering)
                {
                    port.Set("SPEED",$"{game.PilotSpeed:0.0}","M/S",Mathf.Lerp(-135,135,game.PilotSpeed/30));
                    center.Set("HEIGHT",$"{game.Altitude:0.0}","M",Mathf.Lerp(-135,135,game.Altitude/100));
                }
                else
                {
                    center.Set("PROBE",$"{bearing:000}","DEG",bearing);
                }
                target.localPosition = Plot(relative);
                Write(plotMode,game.HasData ? "SITE" : "PROBE");
                Write(plotValue,$"{new Vector2(relative.x,relative.z).magnitude:0.0}");
                Write(plotUnit,alternate[1] ? "M / 50" : "M / 25");
            }
            else
            {
                float progress = game.Progress;
                float bank = game.weather.Airflow.Bank;
                center.Set(game.Departing ? "ASCENT" : "DESCENT",$"{progress*100:0}","PCT",progress*360);
                starboard.Set("BANK",$"{bank:0.0}","DEG",bank);
                target.localPosition = new Vector3(0,PlotRadius*(progress*2-1),-.004f);
                Write(plotMode,alternate[1] ? "BANK" : "DRIFT");
                Write(plotValue,alternate[1] ? $"{bank:0.0}" : $"{game.weather.Airflow.Velocity.magnitude:0.0}");
                Write(plotUnit,alternate[1] ? "DEG" : "M/S");
            }
            AlternateChannels(integrity);
        }

        void AlternateChannels(float integrity)
        {
            if (alternate[0] && game.systems)
            {
                float degrees = game.systems.Temperature;
                port.Set("CABIN",$"{degrees:0.0}","C",Mathf.Lerp(-135,135,(degrees+20)/60));
            }
            if (alternate[2])
                center.Set("SUIT",$"{game.Air:0}","O2 %",Mathf.Lerp(-135,135,game.Air*.01f));
            if (!alternate[4] && !game.InOrbit && !game.InTransit)
                starboard.Set("ENGINE",game.EngineOn ? $"{game.Throttle*100:0}" : "OFF",game.EngineOn ? "PCT" : "IGN",Mathf.Lerp(-135,135,game.Throttle));
            if (alternate[4])
            {
                if (game.InOrbit || !game.InTransit)
                    starboard.Set("HULL",$"{integrity:0}","PCT",Mathf.Lerp(-135,135,integrity*.01f));
                else
                {
                    starboard.Set("THR",$"{game.Throttle*100:0}","PCT",Mathf.Lerp(-135,135,game.Throttle));
                }
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed class CabinSystems : MonoBehaviour
    {
        const float HeaterKW=1.6f, HobKW=1.4f, FanKW=.12f, ScreensKW=.064f;
        bool heating;
        public float Fahrenheit => game.Atmosphere.Celsius(ShipAir.Room.Cabin)*1.8f+32;
        public GameObject stream;
        public Light[] hotplates;
        public Expedition game;
        [SerializeField] Shader galley, wetShader;
        IWashroom wet;
        internal DrayPanel Panel { get; private set; }
        internal TouchBoard Board { get; private set; }
        WaterState water=WaterState.Full;
        public WaterState Water => water;
        public Vector3 ShowerHead => wet?.ShowerHead ?? Vector3.zero;
        public int DeflectedJets => wet?.DeflectedJets ?? 0;
        public float FlushProgress => wet?.FlushProgress ?? 0;
        [SerializeField] Renderer jet, splash;
        [SerializeField] Renderer[] rings;
        Material effects;
        GameObject basin;
        readonly HashSet<string> disabled=new() { "Tap","Basin tap","Basin heater","Forward hob","Aft hob","Dark" };
        // Wire order. Capture the physical switches even when the bus is dead.
        static readonly string[] Switches={"Cabin","Galley","Reading","Chart","Heater","Ventilation",
            "Deck","Washroom","Porch","Landing","Instruments","Forward hob","Aft hob",
            // The hauler lights its hold, its cab and its working places apart.
            "Hold","Cab","Work",
            // Set when the night lamps are to stay off as well. An old save has
            // nothing here, and there they come on with the others off.
            "Dark"};
        const int Rooms=13, Every=16;
        // Three of them belong to hulls with a plan. No other ship sends those.
        internal static int SwitchMask(ShipType ship) => (1<<(ship?.Plan!=null ? Every : Rooms))-1 | 1<<Every;
        internal static int SwitchIndex(string name) => System.Array.IndexOf(Switches,name);
        // Before the heater alone decided about warmth it was off unless somebody
        // switched it on. Such a save starts with it on, once.
        internal static int SavedSwitches(int bits,bool chosen) => chosen ? bits : bits|1<<SwitchIndex("Heater");
        internal bool Heating => heating;
        // What the machines in the cabin give off, in kW.
        internal float WasteHeat
        {
            get
            {
                float heat=(IsOn("Ventilation")?FanKW:0)+(IsOn("Instruments")?ScreensKW:0);
                foreach(var hob in hotplates) if(hob.enabled) heat+=.22f*HobKW;
                return heat;
            }
        }
        internal uint SwitchState
        {
            get
            {
                int bits=0;
                for(int i=0;i<Switches.Length;i++)
                    if(!disabled.Contains(Switches[i])) bits|=1<<i;
                return (uint)(bits&SwitchMask(game.Hull));
            }
        }

        bool switchesRestored;
        internal void FollowSwitches(uint bits,bool refresh)
        {
            switchesRestored=true;
            if(bits!=SwitchState)
            {
                for(int i=0;i<Switches.Length;i++)
                    if((bits&(1u<<i))==0) disabled.Add(Switches[i]);
                    else disabled.Remove(Switches[i]);
                refresh=true;
            }
            if(refresh) Apply();
            else Thermostat();
        }
        readonly Dictionary<Light,string> lights=new();
        readonly List<(Renderer mesh,int slot,string circuit,Color tint,Color glow)> bulbs=new();
        readonly List<(Bounds bounds,string circuit)> fixtures=new();
        static readonly float[] HobZ={-.063f,.429f};
        MaterialPropertyBlock block;

        public bool IsOn(string circuit)
        {
            // They come on when the cell goes dark, to find the way by.
            if(circuit=="Night") return game.Power.Live && disabled.Contains("Cabin") && disabled.Contains("Dark");
            if(circuit==TouchBoard.Room) circuit="Cabin";
            if(wet==null && circuit is "Shower" or "Flush" or "Toilet lid" or "Shower temperature") return false;
            return wet?.State(circuit) ?? (game.Power.Live && !disabled.Contains(circuit));
        }

        public string Describe(string circuit)
        {
            if(circuit is "Tap" or "Basin tap" or "Shower" && !water.CanDraw)
                return water.Fresh<=0?"Fresh tank empty":"Grey tank full";
            if(circuit=="Flush" && !IsOn(circuit) && !water.CanFlush)
                return water.Fresh<WaterState.FlushLitres?"Not enough fresh water":"Black tank full";
            return wet?.Describe(circuit,game.Settings) ?? Board?.Label(circuit) ?? circuit+"    "+(IsOn(circuit)?"ON":"OFF");
        }

        public void RestoreWater(WaterState state)
        {
            if(!state.Valid) return;
            water=state;
            if(!water.CanDraw) CloseOutlets();
        }

        internal bool CanServiceWater
        {
            get
            {
                return FreightDepot.Attending(game);
            }
        }

        internal bool ServiceWater()
        {
            if(!CanServiceWater || water.Fresh==WaterState.FreshCapacity) return false;
            CloseOutlets();
            wet?.Stop();
            water=WaterState.Full;
            return true;
        }

        void CloseOutlets()
        {
            disabled.Add("Tap");
            disabled.Add("Basin tap");
            if(stream) stream.SetActive(false);
            if(basin) basin.SetActive(false);
            if(wet?.State("Shower")!=true) return;
            wet.Toggle("Shower");
            game.sounds.Shower(false);
        }

        // Visiting uses the captain's tank volumes and valve positions. Only
        // the captain runs the pump simulation and reserves flush water.
        const int Tap=1,Basin=2,Heater=4,Shower=8,Lid=16,Flush=32;
        // Cool, warm, hot.
        internal int Heat => wet?.Preset??0;
        static byte UtilityValve(ShipType hull) => (byte)(hull.Plumbing==ShipType.Pipes.Basin ? Basin : Tap);

        internal (bool Basin,int Rate) UtilitySink
        {
            get
            {
                var hull=game.ObservedHull;
                if(!hull.UtilityRoom) return default;
                byte valve=UtilityValve(hull);
                // FollowWater filters the local fixtures. A visitor reads the
                // captain's valve even if the parked ship has a different tap.
                byte valves=game.Crew?.Visiting==true ? game.ObserverShip.Plumbing : Plumbing;
                bool running=game.Power.Live && water.CanDraw && (valves&valve)!=0;
                return (valve==Basin,!running?0:valve==Basin?WaterState.BasinRate:WaterState.GalleyRate);
            }
        }

        public byte Plumbing => (byte)((IsOn("Tap")?Tap:0) | (IsOn("Basin tap")?Basin:0) |
            (IsOn("Basin heater")?Heater:0) | (IsOn("Shower")?Shower:0) |
            (IsOn("Toilet lid")?Lid:0) | (IsOn("Flush")?Flush:0) | (wet?.Preset??0)<<6);
        public static bool ValidPlumbing(byte plumbing) => (plumbing>>6)<3;

        // Compare only the valve a visitor touched. Opening a tap on the
        // same tick should not discard another visitor's shower adjustment.
        internal static int ValveMask(string circuit) => circuit switch
        {
            "Tap"=>Tap, "Basin tap"=>Basin, "Basin heater"=>Heater, "Shower"=>Shower,
            "Toilet lid"=>Lid, "Flush"=>Flush, "Shower temperature"=>0xc0, _=>0
        };

        public void FollowWater(WaterState state,byte plumbing,float dt)
        {
            if(!state.Valid || !ValidPlumbing(plumbing)) return;
            // Only restore fitted outlets. Keep the actual tank balances.
            if(game.Hull.UtilityRoom) plumbing&=UtilityValve(game.Hull);
            water=state;
            bool wasRunning=wet?.State("Shower")==true;
            void FollowValve(string name,int flag)
            {
                if((plumbing&flag)!=0) disabled.Remove(name);
                else disabled.Add(name);
            }
            FollowValve("Tap",Tap);
            FollowValve("Basin tap",Basin);
            FollowValve("Basin heater",Heater);
            if(stream) stream.SetActive(IsOn("Tap"));
            if(basin) basin.SetActive(IsOn("Basin tap"));
            bool running=(plumbing&Shower)!=0;
            wet?.Follow(running,(plumbing&Lid)!=0,(byte)(plumbing>>6),(plumbing&Flush)!=0,dt);
            if(wasRunning!=running) game.sounds.Shower(running);
        }

        public float LoadKW
        {
            get
            {
                if(!game.Power.Live) return 0;
                float total=heating ? HeaterKW : 0;
                if(wet!=null) total+=wet.LoadKW;
                // Both landing banks include their drivers and position lights.
                if(game.Model)
                {
                    total+=game.VesselLights?.LoadKW??0;
                    if(IsOn("Basin tap")) total+=.075f+(IsOn("Basin heater")?2.12f:0);
                }
                else
                {
                    if(IsOn("Landing")) total+=.56f;
                    if(IsOn("Porch")) total+=.04f;
                    foreach(var lamp in lights)
                        if(lamp.Key.enabled && lamp.Value is not ("Landing" or "Porch")) total+=.002f;
                }
                if(IsOn("Ventilation")) total+=FanKW;
                if(IsOn("Instruments")) total+=ScreensKW;
                total+=.016f; // Engineering diagnostics stay live with the helm dark.
                if(IsOn("Night")) total+=.012f;
                if(IsOn("Tap")) total+=.09f;
                foreach(var hob in hotplates) if(hob.enabled) total+=HobKW;
                return total;
            }
        }

        void BindLights()
        {
            var colors=new Dictionary<string,Color>();
            foreach(var lamp in GetComponentsInChildren<Light>(true))
            {
                string circuit=VesselLighting.LegacyLamp(lamp.name);
                if(circuit==null) continue;
                lights.Add(lamp,circuit);
                colors[circuit]=lamp.color.linear;
                // Keep pools of task light under their shades and off the glass.
                if(circuit is "Chart" or "Reading")
                {
                    var target=circuit=="Reading" ? new Vector3(1.11f,.73f,.508f) : new Vector3(1.159f,.78f,-1.695f);
                    lamp.type=LightType.Spot;
                    lamp.transform.rotation=Quaternion.LookRotation(target-lamp.transform.position,Vector3.forward);
                    lamp.innerSpotAngle=73;
                    lamp.spotAngle=128;
                }
            }
            foreach(var r in GetComponentsInChildren<MeshRenderer>(true))
            {
                var materials=r.sharedMaterials;
                for(int i=0;i<materials.Length;i++)
                {
                    var m=materials[i];
                    if(!m) continue;
                    string circuit=VesselLighting.LegacyLens(r.name,m.name);
                    if(circuit==null) continue;
                    var glow=m.GetColor("_EmissionColor");
                    if(m.name=="Lamp" && colors.TryGetValue(circuit,out var color))
                    {
                        float brightness=circuit switch
                        {
                            "Deck"=>1.5f, "Reading"=>2.4f, "Chart"=>2.5f, "Galley"=>2.8f, _=>3.2f
                        };
                        glow=color*brightness;
                    }
                    var tint=m.GetColor("_BaseColor");
                    if(circuit=="Landing")
                    {
                        tint=r.name switch
                        {
                            "PortNav"=>new Color(1,.01f,.006f),
                            "StarboardNav"=>new Color(.012f,1,.22f),
                            "SternNav"=>Color.white,
                            _=>new Color(1,.90f,.73f)
                        };
                        glow=tint*8;
                    }
                    bulbs.Add((r,i,circuit,tint,glow));
                }
            }
        }

        void Start()
        {
            block=new MaterialPropertyBlock();
            // A fresh Swift starts on the middle setting. A saved or shared switch wins.
            if(!switchesRestored && game.Hull==ShipType.Swift) disabled.Add("Cabin");
            Board=new TouchBoard(game);
            if(!game.Model) BindLights();
            effects=new Material(galley);
            void Bind(Renderer renderer,float mode)
            {
                renderer.enabled=true;
                renderer.sharedMaterial=effects;
                block.Clear();
                block.SetFloat("_Mode",mode);
                renderer.SetPropertyBlock(block);
            }
            Bind(jet,0);
            Bind(splash,1);
            foreach(var ring in rings) Bind(ring,game.Model?3:2);
            if(game.Interior!=null)
            {
                // The scaled jet runs from the actual aerator to its own drain.
                var root=game.Interior.Root;
                stream.transform.SetParent(root,false);
                stream.transform.localPosition=new(-2.844f,.744f,4.106f);
                stream.transform.localScale=new(1,(1.085f-.744f)/.368f,1);
                for(int i=0;i<hotplates.Length;i++)
                {
                    var t=hotplates[i].transform;
                    t.SetParent(root,false);
                    t.localPosition=new(-2.893f,1.063f,i==0?1.542f:2.004f);
                }
                WetMirror.Install(game);
                Board.Fit(KestrelPlates.All,_=>root);
            }
            else if(game.Model)
            {
                var rig=game.Model.Rig;
                void Basin(Transform on,Vector3 drain,float fall)
                {
                    basin=Instantiate(stream,on);
                    basin.name="Basin water";
                    basin.transform.localPosition=drain;
                    basin.transform.localScale=new(.82f,fall/.368f,.82f);
                    Bind(basin.transform.Find("Jet").GetComponent<Renderer>(),0);
                    Bind(basin.transform.Find("Ripples").GetComponent<Renderer>(),1);
                }
                if(game.Hull==ShipType.Dray) Panel=new DrayPanel(game,rig);
                if(rig.Plan.Washroom is { } room)
                {
                    if(!game.Hull.UtilityRoom) wet=new Washroom(rig,room,wetShader,game.suit);
                    Basin(rig.Body(room.body),room.drain,room.fall);
                    WetMirror.Install(game);
                }
                else if(game.Hull.Plumbing==ShipType.Pipes.Basin)
                {
                    Basin(rig.Root,new(1.515f,.866f,-1.47f),.215f);
                }
                if(rig.Plan.touchPlates is { Length:>0 } plates) Board.Fit(plates,rig.Body,rig.Switches);
            }
            else
            {
                RegisterFixtures();
            }
            Apply();
        }

        void OnDestroy()
        {
            wet?.Dispose();
            if(effects) Destroy(effects);
        }

        public void Apply()
        {
            foreach(var entry in lights) entry.Key.enabled=IsOn(entry.Value);
            foreach(var (r,i,circuit,tint,glow) in bulbs)
            {
                bool on=IsOn(circuit);
                r.GetPropertyBlock(block,i);
                block.SetColor("_EmissionColor",on ? glow : Color.black);
                block.SetColor("_BaseColor",on ? tint : new Color(.24f,.24f,.23f));
                r.SetPropertyBlock(block,i);
            }
            if(!game.Power.Live)
            {
                CloseOutlets();
                wet?.Stop();
            }
            stream.SetActive(IsOn("Tap"));
            if(basin) basin.SetActive(IsOn("Basin tap"));
            for(int i=0;i<hotplates.Length;i++)
            {
                bool active=IsOn(i==0?"Aft hob":"Forward hob");
                hotplates[i].enabled=active;
                rings[i].gameObject.SetActive(active);
            }
            Thermostat();
            game.VesselLights?.Apply(game);
        }

        internal enum RoomLight { Off, Night, Full }
        internal RoomLight NextRoomLight => IsOn("Cabin") ? RoomLight.Off :
            IsOn("Night") ? RoomLight.Full : RoomLight.Night;

        public void Toggle(string circuit)
        {
            if(!game.Power.Live && circuit is not ("Toilet lid" or "Reactor")) return;
            if(game.Hull.UtilityRoom && (ValveMask(circuit)&~UtilityValve(game.Hull))!=0) return;
            if(Board?.Work(circuit,false)==true) return;
            if(circuit==TouchBoard.Room)
            {
                var next=NextRoomLight;
                if(next==RoomLight.Full) disabled.Remove("Cabin"); else disabled.Add("Cabin");
                if(next==RoomLight.Off) disabled.Remove("Dark"); else disabled.Add("Dark");
                // The lamps under the lockers and at the table belong to the hauler's one room.
                if(game.Hull.Plan!=null)
                    foreach(var lamp in new[]{ "Galley","Chart" })
                        if(IsOn("Cabin")) disabled.Remove(lamp); else disabled.Add(lamp);
                Apply();
                Click(IsOn("Cabin") || IsOn("Night"));
                return;
            }
            if(circuit is "Tap" or "Basin tap" or "Shower" && !water.CanDraw) return;
            if(circuit=="Flush")
            {
                if(wet==null || IsOn(circuit) || !water.TryFlush()) return;
                if(!water.CanDraw) CloseOutlets();
            }
            if(wet==null || !wet.Toggle(circuit))
            {
                if(!disabled.Add(circuit)) disabled.Remove(circuit);
                Apply();
            }
            if(circuit=="Shower") game.sounds.Shower(IsOn(circuit));
            if(circuit!="Toilet lid") Click(IsOn(circuit));
        }

        // The seat has a sound of its own for its keys.
        void Click(bool on)
        {
            if(game.Seat!=Expedition.Station.Helm && game.sounds) game.sounds.Panel(on);
        }

        // Draws power only while a room it can reach is off comfort, with or without the fan.
        void Thermostat()
        {
            float threshold=heating?.05f:.5f;
            heating=false;
            if(!IsOn("Heater")) return;
            for(int i=0;i<4;i++)
            {
                var room=(ShipAir.Room)i;
                if(game.Atmosphere.Holds(room) && Mathf.Abs(game.Atmosphere.Celsius(room)-ShipAir.Comfort)>threshold)
                    heating=true;
            }
        }

        void Update()
        {
            if(game.Halted || game.Lost) return;
            if(water.CanDraw && game.Power.Live)
            {
                water.Draw(game.Calm(Time.deltaTime),IsOn("Tap"),IsOn("Basin tap"),IsOn("Shower"));
                if(!water.CanDraw) CloseOutlets();
            }
            Thermostat();
        }

        void LateUpdate()
        {
            if(game.Halted || game.Lost) return;
            Panel?.Tick(Time.deltaTime);
            wet?.Tick(Time.deltaTime);
            Board?.Tick();
            TouchPlate.Light(Mathf.Lerp(.55f,1,Mathf.InverseLerp(-.1f,.3f,game.Sun.Direction.y))*Mathf.Lerp(.4f,1,Mathf.Clamp01(game.PowerPercent/15)));
            // The amber field and the low knock are one answer. What does move has its own sound.
            if(TouchPlate.Tick(Time.deltaTime,game.Crew?.Visiting==true ? .8f : 0)) game.Refused();
        }

        internal void AddFixture(string circuit,Vector3 center,Vector3 size) =>
            fixtures.Add((new Bounds(center,size),circuit));

        void RegisterFixtures()
        {
            AddFixture("Reading",new(1.311f,1.66f,.218f),new(.26f,.205f,.26f));
            AddFixture("Ventilation",new(-1.512f,1.482f,.182f),new(.06f,.247f,.893f));
            AddFixture("Ventilation",new(1.635f,1.626f,.607f),new(.030f,.138f,.232f));
            // Tap pedestal, lever, high arch and aerator.
            AddFixture("Tap",new(-1.45f,1.032f,-1.17f),new(.093f,.251f,.096f));
            AddFixture("Tap",new(-1.42f,1.051f,-1.094f),new(.11f,.14f,.084f));
            AddFixture("Tap",new(-1.328f,1.19f,-1.17f),new(.29f,.065f,.073f));
            AddFixture("Tap",new(-1.205f,1.158f,-1.17f),new(.068f,.081f,.073f));
        }

        public string Target(Vector3 eye,Vector3 direction) => Target(eye,direction,null);

        internal string Target(Vector3 eye,Vector3 direction,TouchHand hand)
        {
            bool live=game.Power.Live;
            var ray=new Ray(eye,direction);
            // A dead plate has nothing to say, the starter of the reactor apart.
            if(Board?.Target(ray) is string plate) return live || plate=="Reactor" ? plate : null;
            string choice=null;
            float distance=Expedition.HandReach;
            wet?.Test(ray,live,ref choice,ref distance);
            if(!live && choice==null) return null;
            foreach(var (bounds,circuit) in fixtures)
            {
                if(!live || !bounds.IntersectRay(ray,out float d) || d<0 || d>=distance) continue;
                distance=d;
                choice=circuit;
            }
            // The printed power strip and either cooking disk switch the same zone.
            if(!game.Model && live && ray.direction.y<-.001f)
            {
                float d=(.936f-eye.y)/ray.direction.y;
                if(d>0 && d<distance)
                {
                    var hit=ray.GetPoint(d);
                    for(int i=0;i<HobZ.Length;i++)
                    {
                        float x=hit.x+1.232f, z=hit.z-HobZ[i];
                        if(x*x+z*z>.205f*.205f && (Mathf.Abs(x-.259f)>.034f || Mathf.Abs(z)>.094f)) continue;
                        choice=i==0?"Aft hob":"Forward hob";
                        distance=d;
                    }
                }
            }
            if(choice==null) return null;
            if(Physics.Raycast(ray,out var obstacle,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                (!game.Model || distance-obstacle.distance>=.026f)) return null;
            if(hand!=null && !hand.Reaching) hand.Begin(null,ray.GetPoint(distance),-direction);
            return choice;
        }

#if UNITY_EDITOR
        public void Initialize(Expedition expedition,Material steel)
        {
            game=expedition;
            wetShader=UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>("Assets/Heliopause/Shaders/WetRoom.shader");
            galley=UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>("Assets/Heliopause/Shaders/Galley.shader");
            Renderer Fixture(string name,PrimitiveType type,Transform parent,Vector3 position,Vector3 scale,Material material=null)
            {
                var go=GameObject.CreatePrimitive(type);
                go.name=name;
                go.transform.SetParent(parent,false);
                go.transform.localPosition=position;
                go.transform.localScale=scale;
                if(type==PrimitiveType.Quad) go.transform.localRotation=Quaternion.Euler(90,0,0);
                DestroyImmediate(go.GetComponent<Collider>());
                var renderer=go.GetComponent<Renderer>();
                renderer.sharedMaterial=material;
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                return renderer;
            }

            var lamp=game.weather.readingBulb.sharedMaterial;
            Fixture("Chart housing",PrimitiveType.Cylinder,transform,new(1.30f,2.102f,-1.70f),new(.157f,.012f,.157f),steel);
            Fixture("Chart diffuser",PrimitiveType.Cylinder,transform,new(1.30f,2.088f,-1.70f),new(.137f,.003f,.137f),lamp);
            const float nozzle=1.133f, basin=.765f;
            stream=new GameObject("Fresh water");
            stream.transform.SetParent(transform,false);
            stream.transform.localPosition=new(-1.205f,basin,-1.17f);
            float half=(nozzle-basin)*.5f;
            jet=Fixture("Jet",PrimitiveType.Cylinder,stream.transform,new(0,half,0),new(.016f,half,.016f));
            splash=Fixture("Ripples",PrimitiveType.Quad,stream.transform,new(0,.004f,0),new(.113f,.113f,1));
            stream.SetActive(false);
            hotplates=new Light[2];
            rings=new Renderer[2];
            for(int i=0;i<2;i++)
            {
                var t=new GameObject("Induction ring").transform;
                t.SetParent(transform,false);
                t.localPosition=new(-1.232f,1.063f,HobZ[i]);
                var light=hotplates[i]=t.gameObject.AddComponent<Light>();
                light.type=LightType.Point;
                light.intensity=.38f;
                light.color=new Color(1,.19f,.04f);
                light.range=.48f;
                light.enabled=false;
                rings[i]=Fixture("Heating zone",PrimitiveType.Quad,t,new(0,-.126f,0),new(.6f,.6f,1));
                rings[i].gameObject.SetActive(false);
            }
        }
#endif
    }
}

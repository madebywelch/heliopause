using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed class CabinSystems : MonoBehaviour
    {
        const float Setpoint=23, HeaterKW=1.6f, HobKW=1.4f;
        float celsius=19;
        bool heating;
        public float Fahrenheit => celsius*1.8f+32;
        public GameObject stream;
        public Light[] hotplates;
        public Expedition game;
        [SerializeField] Shader galley, wetShader;
        WetRoom wet;
        public Vector3 ShowerHead => wet?.ShowerHead ?? Vector3.zero;
        public int DeflectedJets => wet?.DeflectedJets ?? 0;
        public float FlushProgress => wet?.FlushProgress ?? 0;
        [SerializeField] Renderer jet, splash;
        [SerializeField] Renderer[] rings;
        Material effects;
        GameObject basin;
        readonly HashSet<string> disabled=new() { "Heater","Tap","Basin tap","Basin heater","Forward hob","Aft hob" };
        readonly Dictionary<Light,string> lights=new();
        readonly List<(Renderer mesh,int slot,string circuit,Color tint,Color glow)> bulbs=new();
        readonly List<(Bounds bounds,string circuit)> fixtures=new();
        static readonly float[] HobZ={-.063f,.429f};
        MaterialPropertyBlock block;

        public bool IsOn(string circuit) =>
            wet?.State(circuit) ?? (game.Power.Live && !disabled.Contains(circuit));

        public string Describe(string circuit) =>
            wet?.Describe(circuit) ?? circuit+"    "+(IsOn(circuit)?"ON":"OFF");

        public float LoadKW
        {
            get
            {
                if(!game.Power.Live) return 0;
                float total=heating ? HeaterKW : 0;
                if(wet!=null) total+=wet.LoadKW;
                // Both landing banks include their drivers and position lights.
                if(game.Interior!=null)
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
                if(IsOn("Ventilation")) total+=.12f;
                if(IsOn("Instruments")) total+=.064f;
                total+=.016f; // Engineering diagnostics stay live with the helm dark.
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
            if(game.Interior==null) BindLights();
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
            foreach(var ring in rings) Bind(ring,game.Interior!=null?3:2);
            if(game.Interior!=null)
            {
                // Both outlets use the same tapered column and ripple shader.
                // The scaled jet runs from the actual aerator to its own drain.
                var root=game.Interior.Root;
                stream.transform.SetParent(root,false);
                stream.transform.localPosition=new(-2.844f,.744f,4.106f);
                stream.transform.localScale=new(1,(1.085f-.744f)/.368f,1);
                basin=Instantiate(stream,root);
                basin.name="Vanity water";
                basin.transform.localPosition=new(-3.257f,.878f,-3.552f);
                basin.transform.localScale=new(.82f,(1.037f-.878f)/.368f,.82f);
                // Renderer property blocks are instance state.
                Bind(basin.transform.Find("Jet").GetComponent<Renderer>(),0);
                Bind(basin.transform.Find("Ripples").GetComponent<Renderer>(),1);
                for(int i=0;i<hotplates.Length;i++)
                {
                    var t=hotplates[i].transform;
                    t.SetParent(root,false);
                    t.localPosition=new(-2.893f,1.063f,i==0?1.542f:2.004f);
                }
                wet=new WetRoom(root,root,wetShader,game.suit,game.Interior);
            }
            else
            {
                if(wetShader && game.weather.readingBulb.transform.parent.Find("ShowerValve"))
                    wet=new WetRoom(transform,game.weather.readingBulb.transform.parent,wetShader,game.suit);
                else Debug.LogError("Missing washroom fixtures. Rebuild the scene with Shipyard.",this);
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
            if(!game.Power.Live) wet?.Stop();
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

        public void Toggle(string circuit)
        {
            if(!game.Power.Live && circuit!="Toilet lid") return;
            if(wet==null || !wet.Toggle(circuit))
            {
                if(!disabled.Add(circuit)) disabled.Remove(circuit);
                Apply();
            }
            if(circuit=="Shower") game.sounds.Shower(IsOn(circuit));
            else if(game.Seat!=Expedition.Station.Helm) game.SwitchSound(IsOn(circuit));
        }

        // A half-degree deadband prevents heater chatter. The same relay
        // drives pack draw and cabin heating, including losses at an open hatch.
        void Thermostat() => heating=IsOn("Heater") && celsius<(heating?Setpoint:Setpoint-.5f);

        void Update()
        {
            if(game.Paused || game.Lost) return;
            bool exposed=game.DoorOpen || !game.damage.CanSeal;
            float loss=exposed?.07f:IsOn("Ventilation")?.014f:.009f;
            float heatKW=heating ? HeaterKW : 0;
            foreach(var hob in hotplates) if(hob.enabled) heatKW+=.22f*HobKW;
            celsius+=Time.deltaTime*(.27f*heatKW+loss*((exposed?-2:11)-celsius));
            Thermostat();
        }

        void LateUpdate()
        {
            if(game.Paused || game.Lost) return;
            game.Interior?.Tick(Time.deltaTime);
            wet?.Tick(Time.deltaTime);
        }

        internal void AddFixture(string circuit,Vector3 center,Vector3 size) =>
            fixtures.Add((new Bounds(center,size),circuit));

        void RegisterFixtures()
        {
            // Match the physical diffusers and controls, not the offset Unity
            // light sources used to cast illumination clear of their housings.
            void Add(string circuit,Vector3 center,Vector3 size) => fixtures.Add((new Bounds(center,size),circuit));
            Add("Reading",new(1.311f,1.66f,.218f),new(.26f,.205f,.26f));
            Add("Ventilation",new(-1.512f,1.482f,.182f),new(.06f,.247f,.893f));
            Add("Ventilation",new(1.635f,1.626f,.607f),new(.030f,.138f,.232f));
            Add("Chart",new(1.30f,2.10f,-1.70f),new(.164f,.05f,.164f));
            Add("Washroom",new(-1.08f,2.23f,-3.34f),new(.19f,.05f,.19f));
            foreach(float z in new[]{-3.3f,-1.2f,.86f,2.94f})
                Add("Cabin",new(0,2.267f,z),new(.233f,.055f,.233f));
            Add("Cabin",new(0,2.00f,-5.29f),new(.233f,.055f,.233f));
            foreach(float z in new[]{-1.54f,.25f,.74f})
                Add("Galley",new(-1.28f,1.641f,z),new(.15f,.047f,.15f));
            foreach(float z in new[]{-1.918f,-.315f,.767f})
                Add("Deck",new(-.902f,.068f,z),new(.043f,.068f,.167f));
            foreach(float z in new[]{-.937f,.798f})
                Add("Deck",new(.708f,.079f,z),new(.037f,.063f,.136f));
            foreach(float z in new[]{2.12f,2.60f})
                foreach(int side in new[]{-1,1})
                    Add("Deck",new(side*1.39f,.089f,z),new(.038f,.069f,.166f));
            // Tap pedestal, lever, high arch and aerator.
            Add("Tap",new(-1.45f,1.032f,-1.17f),new(.093f,.251f,.096f));
            Add("Tap",new(-1.42f,1.051f,-1.094f),new(.11f,.14f,.084f));
            Add("Tap",new(-1.328f,1.19f,-1.17f),new(.29f,.065f,.073f));
            Add("Tap",new(-1.205f,1.158f,-1.17f),new(.068f,.081f,.073f));
        }

        public string Target(Vector3 eye,Vector3 direction)
        {
            bool live=game.Power.Live;
            var ray=new Ray(eye,direction);
            string choice=null;
            float distance=2.05f;
            wet?.Test(ray,live,ref choice,ref distance);
            if(!live && choice==null) return null;
            foreach(var (bounds,circuit) in fixtures)
            {
                if(!live || !bounds.IntersectRay(ray,out float d) || d<0 || d>=distance) continue;
                distance=d;
                choice=circuit;
            }
            // The printed power strip and either cooking disk switch the same zone.
            if(game.Interior==null && live && ray.direction.y<-.001f)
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
            if(!Physics.Raycast(ray,out var obstacle,distance,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                return choice;
            if(game.Interior!=null) return distance-obstacle.distance<.026f ? choice : null;
            // The walking envelope extends just past the closed lid.
            if(choice=="Toilet lid" && obstacle.collider.name=="Toilet" && distance-obstacle.distance<.12f)
                return choice;
            if(choice is "Shower" or "Shower temperature" && obstacle.collider.name=="Riser" &&
                distance-obstacle.distance<.08f) return choice;
            // Kick lights sit slightly inside the broad walking colliders.
            if(choice=="Deck" && obstacle.collider.name is "Galley" or "Berth" or "Instruments" &&
                distance-obstacle.distance<.27f) return choice;
            return null;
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

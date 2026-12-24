using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed class CabinSystems : MonoBehaviour
    {
        public float Temperature { get; private set; } = 19;
        public Transform[] switches;
        public TextMesh climate;
        public GameObject stream;
        public Light[] hotplates;
        public Material on, off;
        public Expedition game;
        public bool IsOn(string circuit) => !disabled.Contains(circuit);
        readonly HashSet<string> disabled = new() {"Heater","Tap","Forward hob","Aft hob"};
        readonly string[] names = { "Heater","Ventilation","Cabin","Deck","Galley","Porch","Landing","Instruments" };
        readonly Dictionary<Light,string> lights = new();
        readonly List<(Renderer mesh,int slot,string circuit)> bulbs = new();
        MaterialPropertyBlock block;
        float nextSample;

        void Start()
        {
            foreach (var l in GetComponentsInChildren<Light>())
            {
                string circuit = l.name switch
                {
                    "Reading lamp" => "Reading",
                    "Work light" => "Galley",
                    "Overhead" => "Cabin",
                    "Wet room" => "Washroom",
                    "Chart light" => "Chart",
                    "Instrument glow" => "Instruments",
                    "Porch" or "Step lights" => "Porch",
                    "Landing light" => "Landing",
                    "Floor wash" => "Deck",
                    _ => null
                };
                if (circuit!=null) lights.Add(l,circuit);
            }
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                var materials=r.sharedMaterials;
                for(int i=0;i<materials.Length;i++)
                {
                    var m=materials[i];
                    if (!m) continue;
                    if (m.name=="Lamp") bulbs.Add((r,i,r.name switch
                    {
                        "Deck"=>"Cabin", "ReadingBulb"=>"Reading", "Stowage"=>"Galley",
                        "Head"=>"Washroom", _=>"Deck"
                    }));
                    if (m.name=="Phosphor" && r.name=="FlightDeck") bulbs.Add((r,i,"Instruments"));
                    if (m.name=="HullLight" && r.name!="Nozzles") bulbs.Add((r,i,r.name=="Hatch"?"Porch":"Landing"));
                }
            }
            Apply();
        }

        void Apply()
        {
            block ??= new MaterialPropertyBlock();
            foreach (var entry in lights) entry.Key.enabled=IsOn(entry.Value);
            foreach (var (r,i,circuit) in bulbs)
            {
                if (IsOn(circuit)) r.SetPropertyBlock(null,i);
                else
                {
                    block.SetColor("_EmissionColor",Color.black);
                    r.SetPropertyBlock(block,i);
                }
            }
            for (int i=0;i<switches.Length;i++)
            {
                var t=switches[i];
                bool enabledCircuit=IsOn(names[i]);
                t.localRotation=Quaternion.Euler(0,0,enabledCircuit?-18:18);
                t.GetComponent<Renderer>().sharedMaterial=enabledCircuit?on:off;
            }
            stream.SetActive(IsOn("Tap"));
            hotplates[0].enabled=IsOn("Aft hob");
            hotplates[1].enabled=IsOn("Forward hob");
        }

        public void Toggle(string circuit)
        {
            if (!disabled.Add(circuit)) disabled.Remove(circuit);
            Apply();
        }

        void Update()
        {
            bool ventilate=IsOn("Ventilation");
            float target=IsOn("Heater") ? 23 : 11;
            if (hotplates[0].enabled || hotplates[1].enabled) target+=3;
            if (game.DoorOpen || !game.damage.CanSeal) target=-2;
            Temperature=Mathf.MoveTowards(Temperature,target,Time.deltaTime*(game.DoorOpen?.92f:ventilate?.28f:.15f));
            if (Time.time>=nextSample)
            {
                climate.text=$"{Temperature:0.0} C     "+(ventilate?"AIR ON":"AIR OFF");
                nextSample=Time.time+.33f;
            }
        }

        public string Target(Vector3 eye, Vector3 direction)
        {
            bool Aim(Vector3 p,float radius)
            {
                Vector3 delta=p-eye;
                float t=Vector3.Dot(delta,direction);
                return t>0 && t<2.05f && (delta-t*direction).sqrMagnitude<radius*radius;
            }
            for (int i=0;i<switches.Length;i++)
                if(Aim(switches[i].position,.042f)) return names[i];
            if (Aim(new(1.31f,1.58f,.84f),.21f)) return "Reading";
            if (Aim(new(1.50f,1.38f,.61f),.14f)) return "Instruments";
            if (Aim(new(1.51f,.862f,-.95f),.15f)) return "Chart";
            if (Aim(new(1.51f,1.62f,.59f),.13f)) return "Ventilation";
            if (Aim(new(-1.30f,1.13f,-1.17f),.21f)) return "Tap";
            if (Aim(new(-1.21f,.94f,-.063f),.238f)) return "Aft hob";
            if (Aim(new(-1.21f,.94f,.429f),.238f)) return "Forward hob";
            if (Aim(new(-1.08f,2.22f,-3.34f),.22f)) return "Washroom";
            foreach (var pair in lights)
            {
                if (pair.Key.name is "Porch" or "Landing light" or "Step lights") continue;
                if (Aim(pair.Key.transform.position,.20f)) return pair.Value;
            }
            return null;
        }

#if UNITY_EDITOR
        public void Initialize(Expedition expedition, Material trim, Material active, Material dark, Material steel)
        {
            game=expedition; on=active; off=dark;
            Transform Box(string id,Vector3 pos,Vector3 scale, Material material)
            {
                var t=GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
                t.name=id; t.SetParent(transform,false); t.position=pos; t.localScale=scale;
                DestroyImmediate(t.GetComponent<Collider>());
                t.GetComponent<Renderer>().sharedMaterial=material;
                return t;
            }
            TextMesh Label(Vector3 p,string content,float size)
            {
                var t=new GameObject(content).transform;
                t.SetParent(transform,false); t.position=p; t.rotation=Quaternion.Euler(0,-90,0);
                var label=t.gameObject.AddComponent<TextMesh>();
                label.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                label.GetComponent<Renderer>().sharedMaterial=label.font.material;
                label.anchor=TextAnchor.MiddleCenter;
                label.fontSize=64; label.characterSize=size;
                label.text=content;
                return label;
            }
            Box("Thermostat",new(-.536f,1.241f,-2.60f),new(.049f,.448f,.40f),dark);
            climate=Label(new(-.508f,1.415f,-2.60f),"19.0 C     AIR ON",.0048f);
            switches=new Transform[names.Length];
            for (int i=0;i<names.Length;i++)
            {
                var p=new Vector3(-.50f,1.333f-i/2*.082f,-2.751f+i%2*.193f);
                Box("Bezel",p,new(.022f,.059f,.038f),trim);
                switches[i]=Box(names[i],p+Vector3.right*.014f,new(.023f,.044f,.024f),active);
                Label(p+new Vector3(-.007f,0,.093f),names[i].ToUpperInvariant(),.0034f);
            }
            stream=Box("Fresh water",new(-1.205f,.967f,-1.17f),new(.009f,.34f,.009f),steel).gameObject;
            stream.SetActive(false);
            hotplates=new Light[2];
            for(int i=0;i<2;i++)
            {
                var t=new GameObject("Induction ring").transform;
                t.SetParent(transform,false);
                t.position=new(-1.232f,1.063f,-.063f+i*.492f);
                var l=hotplates[i]=t.gameObject.AddComponent<Light>();
                l.type=LightType.Point; l.intensity=.38f; l.color=new Color(1,.19f,.04f); l.range=.48f;
                l.enabled=false;
            }
        }
#endif
    }
}

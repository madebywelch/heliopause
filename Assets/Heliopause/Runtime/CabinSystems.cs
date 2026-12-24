using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed class CabinSystems : MonoBehaviour
    {
        float celsius = 19;
        public float Fahrenheit => celsius * 1.8f + 32;
        public GameObject stream;
        public Light[] hotplates;
        public Expedition game;
        public bool IsOn(string circuit) => !disabled.Contains(circuit);
        readonly HashSet<string> disabled = new() {"Heater","Tap","Forward hob","Aft hob"};
        readonly Dictionary<Light,string> lights = new();
        readonly List<(Renderer mesh,int slot,string circuit)> bulbs = new();
        MaterialPropertyBlock block;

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
            celsius=Mathf.MoveTowards(celsius,target,Time.deltaTime*(game.DoorOpen?.92f:ventilate?.28f:.15f));
        }

        public string Target(Vector3 eye, Vector3 direction)
        {
            bool Aim(Vector3 p,float radius)
            {
                Vector3 delta=p-eye;
                float t=Vector3.Dot(delta,direction);
                return t>0 && t<2.05f && (delta-t*direction).sqrMagnitude<radius*radius
                    && !Physics.Raycast(eye,direction,t-radius,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            }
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
                if (pair.Key.name is not ("Overhead" or "Work light" or "Floor wash")) continue;
                if (Aim(pair.Key.transform.position,.20f)) return pair.Value;
            }
            return null;
        }

#if UNITY_EDITOR
        public void Initialize(Expedition expedition, Material steel)
        {
            game=expedition;
            stream=GameObject.CreatePrimitive(PrimitiveType.Cube);
            stream.name="Fresh water";
            stream.transform.SetParent(transform,false);
            stream.transform.position=new(-1.205f,.967f,-1.17f);
            stream.transform.localScale=new(.009f,.34f,.009f);
            DestroyImmediate(stream.GetComponent<Collider>());
            stream.GetComponent<Renderer>().sharedMaterial=steel;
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

using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    sealed partial class VesselLighting
    {
        sealed class Fixture
        {
            public string circuit,label;
            public Bounds bounds;
            public Light lamp,bounce;
            public Renderer lens;
            public int slot;
            public Color tint,glow;
            public bool broken,moving;
            public Bounds Position => moving && lens ? lens.bounds : bounds;
        }

        readonly List<Fixture> fixtures=new();
        readonly List<Mesh> lenses=new();
        readonly MaterialPropertyBlock block=new();
        Expedition vessel;
        public bool NeedsService { get; private set; }
        public int Count => fixtures.Count;
        public bool Broken(int index) => fixtures[index].broken;
        public Vector3 Center(int index) => fixtures[index].Position.center;
        public string Label(int index) => fixtures[index].label;
        public float LoadKW { get; private set; }

        public void Impact(Vector3 localPoint,float closing)
        {
            if(!float.IsFinite(closing) || closing<5 || !float.IsFinite(localPoint.sqrMagnitude)) return;
            // A glancing blow can knock out the lens itself. Only hard hits
            // transmit a shock across the liner to the inboard fittings.
            float radius=.24f+1.18f*Mathf.InverseLerp(5,39,closing);
            bool changed=false;
            foreach(var f in fixtures)
            {
                if(f.broken || f.Position.SqrDistance(localPoint)>radius*radius) continue;
                f.broken=true;
                changed=true;
            }
            if(!changed) return;
            NeedsService=true;
            state=-1;
            Apply(vessel);
        }

        public void Repair()
        {
            if(!NeedsService) return;
            NeedsService=false;
            foreach(var f in fixtures) f.broken=false;
            state=-1;
            vessel.systems.Apply();
        }

        public void Apply(Expedition game)
        {
            LoadKW=0;
            int exterior=0,steps=0,active=0,lit=0;
            foreach(var f in fixtures)
            {
                // The original ship already switches its grouped diffuser
                // materials in CabinSystems. Override only damaged fittings.
                if(!Kestrel.Active && !f.broken) continue;
                bool on=!f.broken && game.systems.IsOn(f.circuit);
                if(f.lamp) f.lamp.enabled=on;
                if(f.bounce) f.bounce.enabled=on;
                if(f.lens)
                {
                    f.lens.GetPropertyBlock(block,f.slot);
                    block.SetColor("_EmissionColor",on ? f.glow : Color.black);
                    block.SetColor("_BaseColor",on ? f.tint : f.broken ?
                        new Color(.046f,.038f,.032f) : new Color(.24f,.24f,.22f));
                    f.lens.SetPropertyBlock(block,f.slot);
                }
                if(f.circuit=="Landing")
                {
                    exterior++;
                    if(on) active++;
                }
                else if(f.circuit=="Porch")
                {
                    steps++;
                    if(on) lit++;
                }
                else if(on && f.circuit!="Instruments") LoadKW+=f.lamp ? .002f : .00035f;
            }
            if(exterior>0) LoadKW+=.56f*active/exterior;
            if(steps>0) LoadKW+=.04f*lit/steps;
        }

        internal static string LegacyLamp(string name) => name switch
        {
            "Reading lamp"=>"Reading",
            "Work light"=>"Galley",
            "Overhead"=>"Cabin",
            "Wet room"=>"Washroom",
            "Chart light"=>"Chart",
            "Instrument glow"=>"Instruments",
            "Porch" or "Step lights"=>"Porch",
            "Landing light" or "Ground flood"=>"Landing",
            "Floor wash"=>"Deck",
            _=>null
        };

        internal static string LegacyLens(string name,string material) => material switch
        {
            "Lamp"=>name switch
            {
                "Deck" or "Engineering"=>"Cabin",
                "ReadingBulb"=>"Reading",
                "Stowage"=>"Galley",
                "Head"=>"Washroom",
                "Chart diffuser"=>"Chart",
                "FlightDeck" or "Berth" or "Galley"=>"Deck",
                _=>null
            },
            "HullLight" when name is "Hatch" or "Gear"=>"Porch",
            "HullLight" when name!="Nozzles"=>"Landing",
            _=>null
        };

        void BindLegacy(Expedition game)
        {
            var ship=game.weather.transform;
            foreach(var lamp in ship.GetComponentsInChildren<Light>(true))
            {
                string circuit=LegacyLamp(lamp.name);
                if(circuit==null) continue;
                fixtures.Add(new Fixture { lamp=lamp,label=lamp.name,circuit=circuit,
                    bounds=new Bounds(lamp.transform.position,Vector3.one*.23f) });
            }
            foreach(var lens in ship.GetComponentsInChildren<MeshRenderer>(true))
            {
                if(lens.name=="Nozzles") continue;
                var slots=lens.sharedMaterials;
                for(int slot=0;slot<slots.Length;slot++)
                {
                    var material=slots[slot];
                    if(!material) continue;
                    string circuit=LegacyLens(lens.name,material.name);
                    if(circuit==null) continue;
                    var part=lens.GetComponent<MeshFilter>().sharedMesh;
                    Vector3 point=part.isReadable ? lens.transform.TransformPoint(part.GetSubMesh(slot).bounds.center)
                        : lens.bounds.center;
                    float best=float.PositiveInfinity;
                    Fixture nearest=null;
                    foreach(var f in fixtures)
                    {
                        float score=(f.bounds.center-point).sqrMagnitude;
                        if(f.circuit!=circuit || f.lens || score>=best) continue;
                        nearest=f;
                        best=score;
                    }
                    if(nearest==null || best>.85f*.85f)
                    {
                        nearest=new Fixture { label=circuit+" light",circuit=circuit,
                            bounds=new Bounds(point,Vector3.one*.17f) };
                        fixtures.Add(nearest);
                    }
                    nearest.lens=lens;
                    nearest.slot=slot;
                }
            }
        }

        void Bind(Expedition game)
        {
            vessel=game;
            if(!Kestrel.Active)
            {
                BindLegacy(game);
                return;
            }
            foreach(var part in game.Model.Parts)
            {
                string material=part.Material;
                if(material is not ("K / port" or "K / starboard" or "K / warm locator"
                    or "Kestrel cabin | Light" or "Kestrel cabin | Night light" or "Kestrel cabin | Cove"
                    or "Kestrel  /  Cove • 2600 K" or "Kestrel  /  Diffuser • 3000 K"
                    or "Entry  /  Diffused tread marker" or "Entry  /  Vestibule lens")) continue;
                var renderer=part.Renderer;
                var name=part.Name;
                if(name.Contains("Progress lights") || name.Contains("Coaming") ||
                   name.Contains("Swept composite") || material=="Kestrel cabin | Cove")
                {
                    Add(name,material,renderer,0,part.Bounds);
                    continue;
                }
                Split(name,material,renderer,part.Mesh);
            }
            var cabin=new List<Light>();
            foreach(var f in fixtures)
            {
                if(f.lamp && f.circuit is not ("Landing" or "Porch")) cabin.Add(f.lamp);
                if(f.bounce) cabin.Add(f.bounce);
            }
            game.weather.BindCabin(cabin.ToArray());
            Apply(game);
        }

        // The exporter preserves one renderer per finish. Restore electrical
        // independence of spatially separate fixtures on that same finish.
        void Split(string name,string material,Renderer renderer,Mesh source)
        {
            var points=source.vertices;
            var triangles=source.triangles;
            var roots=new int[points.Length];
            var seen=new Dictionary<Vector3,int>();
            for(int i=0;i<points.Length;i++)
            {
                // Flat normals duplicate rim vertices. Weld only for grouping.
                if(!seen.TryGetValue(points[i],out int root)) seen.Add(points[i],root=i);
                roots[i]=root;
            }
            int Find(int i)
            {
                while(roots[i]!=i) i=roots[i]=roots[roots[i]];
                return i;
            }
            for(int i=0;i<triangles.Length;i+=3)
            {
                int root=Find(triangles[i]);
                roots[Find(triangles[i+1])]=root;
                roots[Find(triangles[i+2])]=root;
            }
            var groups=new Dictionary<int,List<int>>();
            foreach(int index in triangles)
            {
                int key=Find(index);
                if(!groups.TryGetValue(key,out var group)) groups.Add(key,group=new List<int>());
                group.Add(index);
            }
            if(groups.Count<=1)
            {
                Add(name,material,renderer,0,renderer.bounds);
                return;
            }
            var mesh=Object.Instantiate(source);
            lenses.Add(mesh);
            mesh.subMeshCount=groups.Count;
            var paint=new Material[groups.Count];
            int slot=0;
            foreach(var group in groups.Values)
            {
                mesh.SetTriangles(group,slot,false);
                paint[slot]=renderer.sharedMaterial;
                var bounds=new Bounds(renderer.transform.TransformPoint(points[group[0]]),Vector3.zero);
                foreach(int id in group) bounds.Encapsulate(renderer.transform.TransformPoint(points[id]));
                Add(name,material,renderer,slot++,bounds);
            }
            renderer.GetComponent<MeshFilter>().sharedMesh=mesh;
            renderer.sharedMaterials=paint;
        }

        static string Circuit(string name,string material,Vector3 p)
        {
            if(name.Contains("Coaming")) return "Deck";
            if(material.StartsWith("K / ",System.StringComparison.Ordinal)) return "Landing";
            if(name.Contains("Main access") || name.StartsWith("Entry",System.StringComparison.Ordinal)) return "Porch";
            if(name.Contains("Washroom") || name.Contains("Headliner") && p.x< -1.15f) return "Washroom";
            if(name.Contains("Sleeping berth") && p.y>1) return "Reading";
            if(name.Contains("Swept composite")) return "Instruments";
            if(material.EndsWith("Night light",System.StringComparison.Ordinal) || name.Contains("Companionway")) return "Deck";
            if(name.Contains("Aft arch") && Mathf.Abs(p.x)>1.5f) return "Galley";
            if(name.Contains("Tensioned canopy") && p.z>7) return "Chart";
            return "Cabin";
        }

        void Add(string name,string material,Renderer renderer,int slot,Bounds bounds)
        {
            var p=bounds.center;
            var size=bounds.size;
            string circuit=Circuit(name,material,p);
            bool marker=circuit=="Landing";
            var tint=renderer.sharedMaterial.GetColor("_BaseColor");
            float gain=marker ? 7 : circuit=="Deck" ? 1.5f : material.Contains("Cove") ? 2.1f : 3.4f;
            var f=new Fixture
            {
                circuit=circuit,label=circuit+" light",bounds=bounds,lens=renderer,slot=slot,
                tint=tint,glow=tint.linear*gain,moving=name.Contains("Progress lights")
            };
            fixtures.Add(f);
            // Target the luminous edge around an opening. A single bounds
            // test over a portal would block interaction through open doors.
            if(!marker && circuit!="Instruments" && !f.moving && !name.Contains("Coaming")
                && !name.Contains("thermal core") && !name.Contains("compressor") && material!="Kestrel cabin | Cove")
            {
                if(name.Contains("pocket") || name.Contains("Aft arch") && size.y>1.5f)
                {
                    var along=size.x>size.z ? Vector3.right : Vector3.forward;
                    float half=(Mathf.Max(size.x,size.z)-.06f)*.5f;
                    foreach(int edge in new[]{-1,1})
                        vessel.Interior.Fixture(circuit,p+along*(edge*half),new(.092f,size.y,.092f));
                }
                else if(name.Contains("Headliner") && size.x>1)
                {
                    foreach(int edge in new[]{-1,1})
                    {
                        vessel.Interior.Fixture(circuit,p+Vector3.right*((size.x-.027f)*.5f*edge),new(.093f,.075f,size.z));
                        vessel.Interior.Fixture(circuit,p+Vector3.forward*((size.z-.027f)*.5f*edge),new(size.x,.075f,.093f));
                    }
                }
                else vessel.Interior.Fixture(circuit,p,size+Vector3.one*.042f);
            }

            Light Beam(string label,Vector3 direction,float range,float intensity,float spread,bool shadow=false)
            {
                var go=new GameObject(label);
                go.transform.SetParent(vessel.weather.transform,false);
                go.transform.position=p+direction.normalized*.085f;
                go.transform.rotation=Quaternion.LookRotation(direction,Vector3.forward);
                var lamp=f.lamp=go.AddComponent<Light>();
                lamp.type=LightType.Spot;
                lamp.color=marker ? new Color(1,.89f,.76f) : new Color(1,.824f,.639f);
                lamp.range=range;
                lamp.intensity=intensity;
                lamp.spotAngle=spread;
                lamp.innerSpotAngle=spread*.55f;
                if(shadow)
                {
                    lamp.shadows=LightShadows.Soft;
                    lamp.shadowBias=.11f;
                    lamp.shadowNormalBias=.13f;
                }
                return lamp;
            }

            // Approximate the diffuse return from the liner beneath a broad
            // panel. No fixed bake can follow a broken or isolated source.
            void Return(float drop,float radius,float energy)
            {
                var go=new GameObject("Liner bounce");
                go.transform.SetParent(f.lamp.transform,false);
                go.transform.position=p-Vector3.up*drop;
                var bounce=f.bounce=go.AddComponent<Light>();
                bounce.type=LightType.Point;
                bounce.color=new Color(1,.827f,.678f);
                bounce.range=radius;
                bounce.intensity=energy;
            }
            float side=Mathf.Sign(p.x);
            if(marker)
            {
                if(p.z>11)
                    Beam("Landing light",new(side*.21f,-.24f,1),96,346,67);
                else if(p.z< -9 && p.y<.8f)
                    Beam("Ground flood",new(side*.22f,-1,.13f),45,54,112);
                else if(p.y< -1 && p.z>3)
                    Beam("Belly flood",new(side*.16f,-1,.1f),29,28,125);
                return;
            }
            if(name.Contains("Tensioned canopy") && material.EndsWith("Light",System.StringComparison.Ordinal))
            {
                if(size.z>1)
                {
                    Beam("Overhead",Vector3.down,5.4f,5.4f,146,p.z>3 && p.z<7);
                    Return(1.16f,3.82f,1.17f);
                }
                else Beam("Downlight",new(side*.57f,-1,0),4.42f,2.35f,126);
            }
            else if(name.Contains("Headliner"))
            {
                if(p.z> -5.4f)
                {
                    Beam(circuit=="Washroom"?"Wet room":"Overhead",Vector3.down,3.72f,3.35f,144,p.z< -3);
                    Return(.87f,2.56f,circuit=="Washroom"?.57f:.69f);
                }
                else
                {
                    Beam("Service light",new(side*.45f,-1,0),2.86f,.89f,126);
                    if(p.z< -8.95f || p.z> -6.2f || Mathf.Abs(p.z+7.54f)<.1f) Return(.92f,2.12f,.24f);
                }
            }
            else if(circuit=="Galley") Beam("Work light",Vector3.down,1.94f,1.12f,128);
            else if(circuit=="Reading" && size.x<.2f)
            {
                vessel.weather.readingLight=Beam("Reading lamp",new(.31f,-.78f,-.67f),1.93f,.92f,98);
                vessel.weather.readingBulb=renderer;
            }
            else if(material=="Entry  /  Vestibule lens")
                Beam("Porch",new(p.x>3.5f?.66f:0,-1,0),p.x>3.5f?7:3,p.x>3.5f?16:2,123,true);
            else if(name.Contains("vanity") && p.y>1)
                Beam("Vanity",new(1,-.73f,0),1.84f,.42f,128);
        }

        void ReleaseFixtures()
        {
            foreach(var mesh in lenses) if(mesh) Object.Destroy(mesh);
            foreach(var f in fixtures) if(Kestrel.Active && f.lamp) Object.Destroy(f.lamp.gameObject);
            lenses.Clear();
            fixtures.Clear();
        }
    }
}

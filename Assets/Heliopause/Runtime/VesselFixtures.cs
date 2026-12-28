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
            public bool broken,moving,dark;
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
            System.Array.Fill(drawn,-1);
            Apply(vessel);
        }

        // A broken frame parts some of the wiring round it at once. The rest
        // makes and breaks contact until the frame is braced.
        internal void Shake(Vector3 anchor)
        {
            bool changed=false;
            foreach(var f in fixtures)
            {
                var p=f.bounds.center;
                if(f.broken || Mathf.Abs(p.z-anchor.z)>2.3f || Mathf.Repeat(p.x*7.3f+p.y*3.1f+p.z*5.7f,1)>.4f) continue;
                changed=f.broken=true;
            }
            if(!changed) return;
            NeedsService=true;
            System.Array.Fill(drawn,-1);
            Apply(vessel);
        }

        bool faltering;
        internal void Falter(Vector3? anchor)
        {
            if(anchor==null && !faltering) return;
            faltering=anchor!=null;
            bool changed=false;
            for(int i=0;i<fixtures.Count;i++)
            {
                var f=fixtures[i];
                bool dark=false;
                if(anchor is Vector3 at && !f.broken && f.circuit is not ("Landing" or "Porch" or "Instruments") &&
                    Mathf.Abs(f.bounds.center.z-at.z)<4.2f)
                {
                    // A few short dips every several seconds, never a strobe.
                    float t=Time.time*.13f+i*.37f, spell=Mathf.Repeat(t,1);
                    dark=spell<.10f && Mathf.PerlinNoise(Time.time*5.5f,i*3.7f)>.5f;
                }
                changed|=dark!=f.dark;
                f.dark=dark;
            }
            if(changed) Apply(vessel);
        }

        public void Repair()
        {
            if(!NeedsService) return;
            NeedsService=false;
            foreach(var f in fixtures) f.broken=false;
            System.Array.Fill(drawn,-1);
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
                if(!Kestrel.Active && !f.broken && !f.dark) continue;
                bool on=!f.broken && !f.dark && game.systems.IsOn(f.circuit);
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

        // One lamp for each fitting that lights a room. Their lenses still glow by
        // themselves, and the floods outside wait for a switch of their own.
        void Rooms(ShipRig rig)
        {
            foreach(var fitting in rig.Plan.lamps)
            {
                if(fitting.circuit=="" || fitting.kilolumen<.3f) continue;
                string circuit=fitting.circuit switch { "hold" or "lock" or "bench"=>"Deck", "toilet"=>"Washroom", "galley"=>"Galley", _=>"Cabin" };
                var go=new GameObject(fitting.label+" lamp");
                go.transform.SetParent(rig.Body(fitting.body),false);
                go.transform.localPosition=fitting.position+fitting.direction*.05f;
                go.transform.localRotation=Quaternion.LookRotation(fitting.direction,Mathf.Abs(fitting.direction.y)>.9f?Vector3.forward:Vector3.up);
                var lamp=go.AddComponent<Light>();
                lamp.type=LightType.Spot;
                lamp.color=new Color(1,.86f,.70f);
                // These cast no shadow, so a longer reach would light the ground
                // under a parked ship straight through the deck.
                lamp.range=Mathf.Min(4,fitting.position.y-rig.Plan.legs[0].sole.y+.25f);
                lamp.intensity=(circuit=="Deck" ? 2.9f : 2.1f)*fitting.kilolumen;
                lamp.spotAngle=Mathf.Min(150,fitting.cone);
                lamp.innerSpotAngle=lamp.spotAngle*.45f;
                var fixture=new Fixture{ lamp=lamp,label=fitting.label,circuit=circuit,bounds=new Bounds(fitting.position,Vector3.one*.12f) };
                fixtures.Add(fixture);
                if(fitting.circuit is not ("cab" or "cell" or "lock")) continue;
                // What the room gives back, or its ceiling and the panel over the
                // seat stay black at night. Too short to reach the ground.
                var bounce=fixture.bounce=new GameObject("Liner bounce").AddComponent<Light>();
                bounce.transform.SetParent(go.transform,false);
                bounce.transform.localPosition=Vector3.forward*1.05f;
                bounce.type=LightType.Point;
                bounce.color=new Color(1,.83f,.68f);
                bounce.range=2.7f;
                bounce.intensity=.75f*fitting.kilolumen;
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
            if(game.Model.Rig is ShipRig rig) Rooms(rig);
            System.Action<string,string,Renderer,int,Bounds> add=Add;
            foreach(var part in game.Model.Parts) BindLens(part,part.Renderer,lenses,add,false);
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
        internal static void BindLens(KestrelModel.Part part,Renderer renderer,List<Mesh> owned,
            System.Action<string,string,Renderer,int,Bounds> add,bool deckSpace)
        {
            string material=part.Material;
            if(material is not ("K / port" or "K / starboard" or "K / warm locator"
                or "Kestrel cabin | Light" or "Kestrel cabin | Night light" or "Kestrel cabin | Cove"
                or "Kestrel  /  Cove • 2600 K" or "Kestrel  /  Diffuser • 3000 K"
                or "Entry  /  Diffused tread marker" or "Entry  /  Vestibule lens")) return;
            var name=part.Name;
            if(name.Contains("Progress lights") || name.Contains("Coaming") ||
               name.Contains("Swept composite") || material=="Kestrel cabin | Cove")
            {
                add(name,material,renderer,0,part.Bounds);
                return;
            }
            var source=part.Mesh;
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
                add(name,material,renderer,0,deckSpace?part.Bounds:renderer.bounds);
                return;
            }
            var mesh=Object.Instantiate(source);
            owned.Add(mesh);
            mesh.subMeshCount=groups.Count;
            var paint=new Material[groups.Count];
            int slot=0;
            Vector3 Point(int id) => deckSpace?points[id]:renderer.transform.TransformPoint(points[id]);
            foreach(var group in groups.Values)
            {
                mesh.SetTriangles(group,slot,false);
                paint[slot]=renderer.sharedMaterial;
                var bounds=new Bounds(Point(group[0]),Vector3.zero);
                foreach(int id in group) bounds.Encapsulate(Point(id));
                add(name,material,renderer,slot++,bounds);
            }
            renderer.GetComponent<MeshFilter>().sharedMesh=mesh;
            renderer.sharedMaterials=paint;
        }

        internal static string Circuit(string name,string material,Vector3 p)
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

        internal static float Gain(string circuit,string material) =>
            circuit=="Landing" ? 7 : circuit=="Deck" ? 1.5f : material.Contains("Cove") ? 2.1f : 3.4f;

        void Add(string name,string material,Renderer renderer,int slot,Bounds bounds)
        {
            var p=bounds.center;
            var size=bounds.size;
            string circuit=Circuit(name,material,p);
            bool marker=circuit=="Landing";
            var tint=renderer.sharedMaterial.GetColor("_BaseColor");
            float gain=Gain(circuit,material);
            // This strip frames the whole view just before the viewer steps
            // through the engine room door, then leaves it all at once. At full
            // strength the picture lost a tenth of its light in one frame.
            if(name.Contains("acoustic door pocket")) gain*=.3f;
            var f=new Fixture
            {
                circuit=circuit,label=circuit+" light",bounds=bounds,lens=renderer,slot=slot,
                tint=tint,glow=tint.linear*gain,moving=name.Contains("Progress lights")
            };
            fixtures.Add(f);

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
                // Only the bedside lamp has a local switch. Passive diffusers,
                // doorway trims and overhead strips are controlled at Habitat.
                vessel.Interior.Fixture("Reading",p,size+Vector3.one*.042f);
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

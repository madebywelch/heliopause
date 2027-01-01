using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    sealed partial class VesselLighting
    {
        sealed class Fixture
        {
            public string circuit,label,finish;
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
        // What is left of the lamps of a room at night.
        const float Glimmer=.13f;
        bool dims, resting;
        readonly List<bool> dimmed=new();
        internal float Share(int lamp) => resting && lamp<dimmed.Count && dimmed[lamp] ? Glimmer : 1;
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
            int exterior=0,steps=0,active=0,burning=0;
            resting=dims && game.systems.IsOn("Night");
            Shine(game);
            foreach(var f in fixtures)
            {
                // The original ship already switches its grouped diffuser
                // materials in CabinSystems. Override only damaged fittings.
                if(!Kestrel.Active && !f.broken && !f.dark) continue;
                bool on=!f.broken && !f.dark && game.systems.IsOn(f.circuit);
                // Ships without night lamps turn the ones of their rooms down.
                bool night=!on && f.circuit=="Cabin" && resting && !f.broken && !f.dark;
                on|=night;
                if(f.lamp) f.lamp.enabled=on;
                if(f.bounce) f.bounce.enabled=on;
                if(f.lens)
                {
                    f.lens.GetPropertyBlock(block,f.slot);
                    block.SetColor("_EmissionColor",night ? f.glow*Glimmer : on ? f.glow : Color.black);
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
                    if(on) burning++;
                }
                else if(f.circuit=="Work") LoadKW+=on ? .03f : 0;
                else if(on && f.circuit!="Instruments") LoadKW+=f.lamp ? .002f : .00035f;
            }
            if(exterior>0) LoadKW+=.56f*active/exterior;
            if(steps>0) LoadKW+=.04f*burning/steps;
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

        // Which switch a fitting of a hull with a plan hangs on.
        static string Circuit(ShipPlan.Lamp fitting) => fitting.circuit switch
        {
            "hold"=>"Hold", "lock" or "bench"=>"Deck", "cab"=>"Cab", "toilet"=>"Washroom", "galley"=>"Galley", "bunk"=>"Reading", "night"=>"Night",
            ""=>fitting.kind switch { "head"=>"Landing", "work"=>fitting.label is "Brow flood" or "Cab flood" ? "Landing" : fitting.label=="Crew door" ? "Porch" : "Work", _=>null },
            _=>fitting.label=="Table" ? "Chart" : "Cabin"
        };

        // Lenses only glow. Each is as many meshes as there are levels of the hull.
        readonly List<(Renderer lens,string circuit,Color tint,Color glow)> lit=new();
        // Lamps that reach the ground. Only the nearest few are worth their light.
        readonly List<Light> floods=new();
        const int Floods=5;

        // Her lamps stand where the model has them. The ones outside go with the
        // porch, because the helm has no other switch for them.
        internal static string Circuit(string driller) => driller switch
        {
            "head" or "red"=>"Landing", "site" or "tower" or "porch"=>"Porch", "well" or "lock" or "hold"=>"Deck", "shop"=>"Galley", "cab" or "cabin"=>"Cabin",
            "helm"=>"Cab", "bunk" or "reading"=>"Reading", "toilet"=>"Washroom",
            "work" or "load"=>"Work", "entry"=>"Porch", "store"=>"Washroom", "bench"=>"Chart", _=>null
        };
        readonly HashSet<string> circuits=new();

        void Rooms(ChannelHull hull)
        {
            foreach(var (lamp,fitting) in hull.Lights)
            {
                if(Circuit(fitting.circuit) is not string circuit) continue;
                circuits.Add(fitting.circuit);
                // Without a shadow it would light the ground through the deck.
                if(fitting.kind=="room") lamp.range=Mathf.Min(lamp.range,fitting.position.y-ShipPlan.Load(vessel.Hull.Plan).legs[0].sole.y+.23f);
                fixtures.Add(new Fixture{ lamp=lamp,label=fitting.label,circuit=circuit,
                    finish=hull.Parts.Type.Name+" lamp / "+fitting.circuit,bounds=new Bounds(fitting.position,Vector3.one*.12f) });
                if(circuit=="Porch") floods.Add(lamp);
            }
        }

        void Rooms(ShipRig rig)
        {
            Light Lamp(ShipPlan.Lamp fitting,string circuit,Vector3 at,Vector3 way,float range,float intensity,float spread)
            {
                var go=new GameObject(fitting.label+" lamp");
                go.transform.SetParent(rig.Body(fitting.body),false);
                go.transform.localPosition=at+way*.05f;
                go.transform.localRotation=Quaternion.LookRotation(way,Mathf.Abs(way.y)>.9f?Vector3.forward:Vector3.up);
                var lamp=go.AddComponent<Light>();
                lamp.type=LightType.Spot;
                (lamp.range,lamp.intensity,lamp.spotAngle,lamp.innerSpotAngle)=(range,intensity,spread,spread*.45f);
                fixtures.Add(new Fixture{ lamp=lamp,label=fitting.label,circuit=circuit,
                    finish=fitting.finish,bounds=new Bounds(at,Vector3.one*.12f) });
                return lamp;
            }
            foreach(var fitting in rig.Plan.lamps)
            {
                string circuit=Circuit(fitting);
                if(circuit==null) continue;
                if(fitting.circuit=="")
                {
                    // The brow and the bow each burn as one lamp to a side.
                    bool ahead=circuit=="Landing";
                    if(ahead && !(fitting.position.x is >1.6f and <1.8f or <-1.6f and >-1.8f)) continue;
                    float reach=ahead ? fitting.kind=="head" ? 88 : 110 : 6+1.5f*fitting.kilolumen;
                    var flood=Lamp(fitting,circuit,fitting.position,fitting.direction,reach,ahead ? fitting.kind=="head" ? 150 : 210 : 7*fitting.kilolumen,
                        ahead ? fitting.kind=="head" ? 44 : 58 : Mathf.Min(140,fitting.cone));
                    flood.color=new Color(1,.89f,.76f);
                    if(!ahead) floods.Add(flood);
                    continue;
                }
                if(fitting.kilolumen<.2f) continue;
                bool hold=circuit is "Hold" or "Deck";
                // These cast no shadow, so a longer reach would light the ground
                // under a parked ship straight through the deck.
                var lamp=Lamp(fitting,circuit,fitting.position,fitting.direction,Mathf.Min(4,fitting.position.y-rig.Plan.legs[0].sole.y+.25f),
                    (hold ? 2.9f : 2.1f)*fitting.kilolumen,Mathf.Min(150,fitting.cone));
                lamp.color=new Color(1,.86f,.70f);
                bool row=fitting.circuit=="hold";
                bool wash=fitting.circuit=="toilet";
                if(!row && !wash && fitting.circuit is not ("cab" or "cell" or "lock")) continue;
                // One to a pair of lamps is enough in the hold.
                if(row && fitting.position.x<0) continue;
                // What the room gives back, or its ceiling and the panel over the
                // seat stay black at night. Too short to reach the ground.
                var bounce=fixtures[^1].bounce=new GameObject("Liner bounce").AddComponent<Light>();
                bounce.transform.SetParent(rig.Body(fitting.body),false);
                bounce.transform.localPosition=row ? new(0,1.72f,fitting.position.z) :
                    // In the cab it would hang a hand from the lockers and burn a spot on them.
                    Vector3.Scale(fitting.position,new(fitting.circuit=="cab" ? .4f : 1,1,1))+fitting.direction*1.1f+(wash ? .7f : 0)*Vector3.down;
                bounce.type=LightType.Point;
                bounce.color=new Color(1,.83f,.68f);
                bounce.range=row ? 2.95f : wash ? 1.5f : 2.7f;
                bounce.intensity=(row ? 1.05f : .75f)*fitting.kilolumen;
            }
            Glow(vessel.Model.Parts);
            foreach(string level in vessel.Model.Type.Coarser) Glow(vessel.Model.Level(level).Parts);

            void Glow(IReadOnlyList<KestrelModel.Part> parts)
            {
                foreach(var part in parts)
                {
                    string circuit=part.Path switch
                    {
                        "Dray/Lamps hold"=>"Hold", "Dray/Lamps lock" or "Dray/Lamps bench"=>"Deck", "Dray/Lamps cab"=>"Cab",
                        "Dray/Lamps galley"=>"Galley", "Dray/Lamps toilet"=>"Washroom", "Dray/Lamps night"=>"Night",
                        _=>part.Material switch
                        {
                            // The lamps on the frame share one mesh and hang on three switches. The table's
                            // glass is in one with the ceiling's, and lamps on a joint are among their room.
                            "Dray lamp / clear lens" or "Dray lamp / cabin" or "Dray lamp / hold" or "Dray lamp / backlight"=>Shared,
                            // These have no switch and burn as long as there is power.
                            "Dray lamp / port" or "Dray lamp / starboard" or "Dray lamp / marker"=>"Markers",
                            _=>null
                        }
                    };
                    if(circuit==null) continue;
                    if(circuit!=Shared) { Bulb(part.Renderer,circuit); continue; }
                    Split(rig,part);
                }
            }
        }

        void Bulb(Renderer lens,string circuit)
        {
            var paint=lens.sharedMaterial;
            lit.Add((lens,circuit,paint.GetColor("_BaseColor"),paint.GetColor("_EmissionColor")));
        }

        const string Shared="";

        // One renderer to a switch, over the same vertices. Each face belongs to the
        // lamp in its finish that stands nearest.
        void Split(ShipRig rig,KestrelModel.Part part)
        {
            var mesh=part.Mesh;
            var groups=Faces(mesh,0,middle=>
            {
                ShipPlan.Lamp nearest=null;
                float best=float.PositiveInfinity;
                foreach(var fitting in rig.Plan.lamps)
                {
                    if(fitting.finish!=part.Material) continue;
                    float d=(fitting.position-middle).sqrMagnitude;
                    if(d<best) (nearest,best)=(fitting,d);
                }
                return Circuit(nearest)??"Work";
            });
            if(groups.Count==1)
            {
                foreach(string only in groups.Keys) Bulb(part.Renderer,only);
                return;
            }
            var shape=Object.Instantiate(mesh);
            lenses.Add(shape);
            shape.subMeshCount=groups.Count;
            var paints=new Material[groups.Count];
            int slot=0;
            foreach(var (circuit,list) in groups)
            {
                shape.SetTriangles(list,slot,false);
                paints[slot]=new Material(part.Renderer.sharedMaterial);
                bulbs.Add((paints[slot],circuit,paints[slot].GetColor("_BaseColor"),paints[slot].GetColor("_EmissionColor")));
                slot++;
            }
            part.Transform.GetComponent<MeshFilter>().sharedMesh=shape;
            part.Renderer.sharedMaterials=paints;
        }
        readonly List<(Material paint,string circuit,Color tint,Color glow)> bulbs=new();
        static readonly Color Unlit=new(.24f,.24f,.22f);

        static Dictionary<T,List<int>> Faces<T>(Mesh mesh,int slot,System.Func<Vector3,T> owner)
        {
            var points=mesh.vertices;
            var faces=mesh.GetTriangles(slot);
            var groups=new Dictionary<T,List<int>>();
            for(int i=0;i<faces.Length;i+=3)
            {
                var middle=(points[faces[i]]+points[faces[i+1]]+points[faces[i+2]])/3;
                var key=owner(middle);
                if(!groups.TryGetValue(key,out var list)) groups.Add(key,list=new());
                list.Add(faces[i]);
                list.Add(faces[i+1]);
                list.Add(faces[i+2]);
            }
            return groups;
        }

        // Keep the normal single draw per switch until a fitting fails. Each
        // level can combine different lamps, even on the same piece of glass.
        readonly HashSet<string> separated=new();
        readonly List<(Renderer lens,int slot,Fixture lamp)> independent=new();

        void Separate(string finish)
        {
            var lamps=fixtures.FindAll(f=>f.finish==finish);
            BindGlass(vessel.Model);
            foreach(string asset in vessel.Model.Type.Coarser) BindGlass(vessel.Model.Level(asset));

            void BindGlass(KestrelModel model)
            {
                foreach(var part in model.Parts)
                {
                    if(part.Material!=finish) continue;
                    vessel.damage.skin.Plating?.Release(part.Renderer);
                    var filter=part.Transform.GetComponent<MeshFilter>();
                    // The Dray already split this mesh by switch. Retain each
                    // slot's paint, including the dim setting and its switch.
                    var source=filter.sharedMesh;
                    var rest=vessel.Model.Rest(part);
                    var groups=new List<(int slot,Fixture lamp,List<int> faces)>();
                    for(int slot=0;slot<source.subMeshCount;slot++)
                        foreach(var (lamp,faces) in Faces(source,slot,NearestLamp)) groups.Add((slot,lamp,faces));

                    Fixture NearestLamp(Vector3 middle)
                    {
                        var at=rest.MultiplyPoint3x4(middle);
                        float best=float.PositiveInfinity;
                        Fixture nearest=null;
                        foreach(var lamp in lamps)
                        {
                            float d=(at-lamp.bounds.center).sqrMagnitude;
                            if(d<best) (nearest,best)=(lamp,d);
                        }
                        return nearest;
                    }
                    if(groups.Count<=source.subMeshCount)
                    {
                        foreach(var group in groups) independent.Add((part.Renderer,group.slot,group.lamp));
                        continue;
                    }
                    var shape=Object.Instantiate(source);
                    lenses.Add(shape);
                    shape.subMeshCount=groups.Count;
                    var paints=vessel.damage.Finishes(part.Renderer);
                    var materials=new Material[groups.Count];
                    int index=0;
                    foreach(var (slot,lamp,faces) in groups)
                    {
                        shape.SetTriangles(faces,index,false);
                        materials[index]=paints[slot];
                        independent.Add((part.Renderer,index++,lamp));
                    }
                    filter.sharedMesh=shape;
                    vessel.damage.SetFinishes(part.Renderer,materials);
                }
            }
        }

        void Shine(Expedition game)
        {
            if(game.Model && game.Model.Works)
                foreach(string circuit in circuits) game.Model.Works.Glow(circuit,game.systems.IsOn(Circuit(circuit)));
            foreach(var f in fixtures)
                if((f.broken || f.dark) && f.finish!=null && separated.Add(f.finish)) Separate(f.finish);
            // The glass follows its lamp, which at night burns low in the rooms.
            float Burning(string circuit) => game.systems.IsOn(circuit) ? 1 : circuit=="Cabin" && resting ? Glimmer : 0;
            foreach(var (lens,circuit,tint,glow) in lit)
            {
                float on=Burning(circuit);
                block.Clear();
                block.SetColor("_EmissionColor",glow*on);
                block.SetColor("_BaseColor",on>0 ? tint : Unlit);
                lens.SetPropertyBlock(block);
            }
            foreach(var (paint,circuit,tint,glow) in bulbs)
            {
                float on=Burning(circuit);
                paint.SetColor("_EmissionColor",glow*on);
                paint.SetColor("_BaseColor",on>0 ? tint : Unlit);
            }
            // A material slot overrides the whole-renderer block. Clearing it
            // on repair restores the current switch, even if it changed meanwhile.
            if(independent.Count==0) return;
            block.Clear();
            block.SetColor("_EmissionColor",Color.black);
            block.SetColor("_BaseColor",new Color(.046f,.038f,.032f));
            foreach(var (lens,slot,lamp) in independent)
                lens.SetPropertyBlock(lamp.broken || lamp.dark ? block : null,slot);
        }

        // The ones farther off keep their glowing lens. In daylight none of them
        // shows on the ground, and each would still be paid for.
        readonly List<(float range,Light lamp)> ranks=new();
        void Nearest(Expedition game)
        {
            if(floods.Count==0) return;
            bool dark=game.weather.daylight.intensity<2.5f;
            var eye=game.eyes.transform.position;
            ranks.Clear();
            foreach(var f in fixtures)
                if(f.lamp && f.circuit=="Landing") f.lamp.enabled=dark && !f.broken && !f.dark && game.systems.IsOn(f.circuit);
                else if(f.lamp && f.circuit is "Work" or "Porch") ranks.Add((f.broken || f.dark || !game.systems.IsOn(f.circuit) ? 1e9f : (f.lamp.transform.position-eye).sqrMagnitude,f.lamp));
            ranks.Sort((a,b)=>a.range.CompareTo(b.range));
            for(int i=0;i<ranks.Count;i++)
            {
                bool on=dark && i<Floods && ranks[i].range<70*70;
                if(ranks[i].lamp.enabled!=on) ranks[i].lamp.enabled=on;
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
            if(game.Model.Works) Rooms(game.Model.Works);
            else if(game.Model.Rig is ShipRig rig) Rooms(rig);
            System.Action<string,string,Renderer,int,Bounds> add=Add;
            foreach(var part in game.Model.Parts) BindLens(part,part.Renderer,lenses,add,false);
            var cabin=new List<Light>();
            foreach(var f in fixtures)
            {
                if(f.lamp && f.circuit is not ("Landing" or "Porch" or "Work")) cabin.Add(f.lamp);
                if(f.bounce) cabin.Add(f.bounce);
            }
            dims=!fixtures.Exists(f=>f.circuit=="Night");
            foreach(var lamp in cabin) dimmed.Add(dims && fixtures.Exists(f=>f.circuit=="Cabin" && (f.lamp==lamp || f.bounce==lamp)));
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
                    bool utility=circuit=="Washroom";
                    Beam(utility?"Wet room":"Overhead",Vector3.down,3.72f,3.35f,144,p.z< -3);
                    // A point below the utility panel would sit inside a standing crew member.
                    Return(utility?0:.87f,2.56f,utility?.57f:.69f);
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
            foreach(var bulb in bulbs) if(bulb.paint) Object.Destroy(bulb.paint);
            foreach(var f in fixtures) if(Kestrel.Active && f.lamp) Object.Destroy(f.lamp.gameObject);
            lenses.Clear();
            fixtures.Clear();
        }
    }
}

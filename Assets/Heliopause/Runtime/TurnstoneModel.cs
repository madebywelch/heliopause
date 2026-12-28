using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // The Turnstone as it is drawn: what hangs in the drums and in the hole, the hose of the drive, liquid
    // behind glass, lamps and the choice of a level for every room. The game flies her like any hull
    // with a plan. Whoever drills calls Rig, Pipes, Hold and Flow.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Only the names of the pages are shared.
    [DefaultExecutionOrder(-50)] // With ShipDetail, after the view has moved.
    sealed class TurnstoneModel : MonoBehaviour
    {
        internal const string Glass="Turnstone sight glass", Liquid="Turnstone liquid", Gauge="Turnstone gauge / liquid";
        internal enum Held { Nothing, Pipe, Head }

        internal TurnstoneRig Rig {get;private set;}
        internal KestrelModel Parts {get;private set;}
        internal TurnstoneDetail Detail {get;private set;}
        readonly List<UnityEngine.Object> made=new();
        // One mesh for each finish and level of a drum, with its pipes in the order the drum fills.
        readonly List<(Mesh mesh,int one,int drum)> racks=new();
        readonly Dictionary<(string place,Held load),List<GameObject>> carried=new();
        readonly List<Renderer> wet=new();
        readonly List<(Material paint,Color lit,string circuit)> lenses=new();
        readonly List<(Light light,TurnstonePlan.Lamp fitting)> lights=new();
        internal IReadOnlyList<(Light light,TurnstonePlan.Lamp fitting)> Lights => lights;
        Material liquid,sight;
        TurnstoneHose hose;
        int left=-1, seen=-1;
        float run;

        // Alone and at work, for pictures and checks.
        internal static TurnstoneModel Build(Transform parent)
        {
            var model=KestrelModel.Load(parent,ShipType.Turnstone).Driller;
            model.Rig.Set("work");
            return model;
        }

        // One renderer that a level draws, and the body it hangs on.
        internal readonly struct Shown
        {
            internal readonly int Level;
            internal readonly string Path;
            internal readonly string Body;
            internal readonly MeshRenderer Skin;
            internal Shown(int level,string path,string body,MeshRenderer skin) { Level=level; Path=path; Body=body; Skin=skin; }
        }
        // Everything there is to draw, for a friend's ship of the same class.
        internal readonly List<Shown> All=new();
        KestrelModel[] levels;
        readonly Dictionary<string,Matrix4x4> rest=new();
        internal Matrix4x4 Rest(string body) => rest.TryGetValue(body,out var pose) ? pose : Matrix4x4.identity;

        void Draw(int level,string path,Transform at,MeshRenderer skin)
        {
            Detail.Add(level,path,at,skin);
            All.Add(new(level,path,at==transform ? "" : at.name,skin));
        }

        internal void Assemble(KestrelModel parts)
        {
            Parts=parts;
            Rig=parts.Rig.Works;
            var plan=Rig.Plan;
            foreach(var body in plan.motion) rest[body.name]=transform.worldToLocalMatrix*Rig.At(body.name).localToWorldMatrix;
            levels=Array.ConvertAll(plan.levels,level=>level.asset==parts.Type.Model ? parts : parts.Level(level.asset));
            Detail=new(plan.levels);
            liquid=Own(new Material(Load<Shader>("SightLiquid")){name="Rushing liquid"});
            sight=Own(new Material(Load<Shader>("SightGlass")){name="Thick glass"});
            var tint=Own(new Material(Load<Shader>("TintedGlass")){name="Dark coat"});
            Calm();
            for(int level=0;level<plan.levels.Length;level++)
            {
                // The ones that all pipes and drill heads are drawn from.
                var stock=new Dictionary<Held,List<KestrelModel.Part>>
                {
                    [Held.Pipe]=levels[level].Withdraw(part=>part.Parent=="Pipe"), [Held.Head]=levels[level].Withdraw(part=>part.Parent=="Drill head")
                };
                foreach(var pattern in stock.Values) foreach(var part in pattern) part.Transform.gameObject.SetActive(false);
                foreach(var part in levels[level].Parts)
                {
                    // Too small to throw a shadow that anybody sees.
                    if(part.Name=="fine") part.Renderer.shadowCastingMode=ShadowCastingMode.Off;
                    if(part.Material==Liquid)
                    {
                        part.Renderer.sharedMaterial=liquid;
                        part.Renderer.shadowCastingMode=ShadowCastingMode.Off;
                        wet.Add(part.Renderer);
                    }
                    else if(part.Material==Glass) part.Renderer.sharedMaterial=sight;
                    var body=Rig.At(part.Parent);
                    // The coat on the outside of the cab's glass.
                    if(part.Name=="canopy")
                    {
                        var film=Copy(part,part.Mesh,body,Vector3.zero);
                        film.sharedMaterial=tint;
                        film.shadowCastingMode=ShadowCastingMode.Off;
                        Draw(level,part.Path,body,film);
                    }
                    if(!body && part.Parent is not ("Well hose" or "Well hose stowed")) throw new System.IO.InvalidDataException("Turnstone plan has no body "+part.Parent);
                    Draw(level,part.Path,body ? body : transform,part.Renderer);
                    if(!body) Place(part.Parent,Held.Nothing).Add(part.Renderer.gameObject);
                }
                if(stock[Held.Pipe].Count>0) Rack(plan,level,stock[Held.Pipe]);
                foreach(var drum in plan.drums)
                    foreach(var load in new[]{Held.Pipe,Held.Head})
                        Carry(level,drum.hand,load,stock[load],drum.grip);
                var tip=new Vector3(plan.pipe.well.x,plan.pipe.tip,plan.pipe.well.z);
                for(int k=1;k<=2;k++) Carry(level,"String",Held.Pipe,stock[Held.Pipe],tip+Vector3.down*(k*plan.pipe.length));
                Carry(level,"String",Held.Head,stock[Held.Head],tip+Vector3.down*plan.pipe.length);
                Carry(level,plan.drums[0].body,Held.Head,stock[Held.Head],plan.drums[0].head);
            }
            hose=new(Rig,parts.Finish("Turnstone rubber  /  Gear  /  rubber"));
            Draw(0,"Turnstone/Drive",Rig.Root,hose.Skin);
            for(int level=1;level<plan.levels.Length && plan.levels[level].slack<.03f;level++) Draw(level,"Turnstone/Drive",Rig.Root,hose.Skin);
            Lamps(plan);
            Pipes(plan.pipe.count);
            foreach(var drum in plan.drums) Hold(drum.hand,Held.Nothing);
            Hold("String",Held.Nothing);
            Hold(plan.drums[0].body,Held.Head);
            Flow(default,0,0);
            Detail.Refresh(new(0,1,30),1);
            Hoses();
        }

        // The drawing keeps its big surfaces quiet. This paint is newer than that of the ships that carry freight.
        void Calm()
        {
            foreach(var level in levels) foreach(var part in level.Parts)
            {
                var paint=part.Renderer.sharedMaterial;
                if(!paint.HasFloat("_Relief")) continue;
                bool outside=HullFinish.Site(part.Material) is HullFinish.Place.Gear or HullFinish.Place.Drive;
                // Drawn tube shows a faint grain along its length. Across it, it would look like a thread. A thin
                // oxide keeps it a light grey where there is no sky to mirror.
                if(part.Material=="Turnstone drill pipe  /  Gear  /  Satin titanium")
                {
                    paint.SetFloat("_Turn",1);
                    paint.SetFloat("_Metallic",.7f);
                }
                if(paint.GetFloat("_Metallic")>.5f)
                {
                    paint.SetFloat("_Relief",paint.GetFloat("_Grain")==0 ? .012f : .045f);
                    paint.SetFloat("_Soil",outside ? .2f : .1f);
                    // A room has no sky for bare metal to mirror. Without some body of its own a sink is a black hole.
                    if(!outside) paint.SetFloat("_Metallic",.55f);
                }
                if(part.Material=="Entry Turnstone drill room floor / Carborundum tread")
                {
                    // Boots keep the tops bright.
                    paint.SetFloat("_Grain",HullFinish.Lozenges);
                    paint.SetFloat("_Pitch",1.7f);
                    paint.SetFloat("_Relief",.35f);
                    paint.SetColor("_Tint",new(.62f,.60f,.57f));
                    paint.SetFloat("_Soil",.12f);
                }
                if(!part.Material.EndsWith("Enamel",StringComparison.Ordinal)) continue;
                // Orange peel shows as leather under a lamp two metres away. Only the dark frames chip, on their edges.
                paint.SetFloat("_Relief",.004f);
                paint.SetFloat("_Wear",part.Material=="Turnstone frames  /  Gear  /  Enamel" ? .15f : 0);
                paint.SetFloat("_Soil",outside ? .5f : .12f);
            }
        }

        T Own<T>(T thing) where T:UnityEngine.Object
        {
            made.Add(thing);
            return thing;
        }

        static T Load<T>(string name) where T:UnityEngine.Object => Resources.Load<T>(name) is T found && found ? found :
            throw new System.IO.FileNotFoundException("Missing Resources/"+name);

        List<GameObject> Place(string place,Held load) => carried.TryGetValue((place,load),out var list) ? list : carried[(place,load)]=new();

        void Rack(TurnstonePlan plan,int level,List<KestrelModel.Part> stock)
        {
            for(int d=0;d<plan.drums.Length;d++)
            {
                var drum=plan.drums[d];
                foreach(var part in stock)
                {
                    var copies=Array.ConvertAll(drum.places,p=>new CombineInstance { mesh=part.Mesh, transform=Matrix4x4.Translate(p) });
                    var mesh=Own(new Mesh{name=drum.body+" pipes"});
                    if(part.Mesh.vertexCount*copies.Length>ushort.MaxValue) mesh.indexFormat=IndexFormat.UInt32;
                    mesh.CombineMeshes(copies,true,true);
                    racks.Add((mesh,(int)part.Mesh.GetIndexCount(0),d));
                    Show(level,drum.body,Copy(part,mesh,Rig.At(drum.body),Vector3.zero));
                }
            }
        }

        void Carry(int level,string body,Held load,List<KestrelModel.Part> stock,Vector3 foot)
        {
            foreach(var part in stock)
            {
                var skin=Copy(part,part.Mesh,Rig.At(body),foot);
                Show(level,body,skin);
                Place(body,load).Add(skin.gameObject);
            }
        }

        void Show(int level,string body,MeshRenderer skin) => Draw(level,"Turnstone/"+body,Rig.At(body),skin);

        static MeshRenderer Copy(KestrelModel.Part part,Mesh mesh,Transform parent,Vector3 at)
        {
            var copy=new GameObject(part.Parent,typeof(MeshFilter));
            copy.transform.SetParent(parent,false);
            copy.transform.localPosition=at;
            copy.GetComponent<MeshFilter>().sharedMesh=mesh;
            var skin=copy.AddComponent<MeshRenderer>();
            skin.sharedMaterial=part.Renderer.sharedMaterial;
            skin.shadowCastingMode=ShadowCastingMode.TwoSided;
            return skin;
        }

        // How many lengths have not gone down the hole. The outer ring of a drum empties first.
        internal void Pipes(int count)
        {
            count=Mathf.Clamp(count,0,Rig.Plan.pipe.count);
            if(count==left) return;
            left=count;
            foreach(var (mesh,one,drum) in racks)
                mesh.SetSubMesh(0,new SubMeshDescriptor(0,one*((count+1-drum)/2)),MeshUpdateFlags.DontRecalculateBounds);
        }

        // What an arm, the hole or the starboard drum's place for the drill head holds.
        internal void Hold(string place,Held load)
        {
            foreach(var one in new[]{Held.Pipe,Held.Head})
                if(carried.TryGetValue((place,one),out var parts))
                    foreach(var part in parts) part.SetActive(one==load);
        }

        // Liquid in both glasses. Front is how far it has come, from 0 at the well to 1 at the last tank, and
        // speed is in metres a second.
        internal void Flow(Color color,float front,float speed)
        {
            bool any=front>0;
            foreach(var part in wet) part.gameObject.SetActive(any);
            if(!any) return;
            liquid.SetColor("_BaseColor",color);
            liquid.SetFloat("_Front",front);
            run=speed;
        }

        // The hose lies on the well at work and on its hook for flight. Half way it is in nobody's hands.
        void Hoses()
        {
            float on=Rig["well hose"];
            foreach(var part in Place("Well hose",Held.Nothing)) part.SetActive(on>=1);
            foreach(var part in Place("Well hose stowed",Held.Nothing)) part.SetActive(on<=0);
        }

        // The lenses glow by circuit. A light belongs to each lamp, and the owner says how many may burn.
        void Lamps(TurnstonePlan plan)
        {
            var circuits=new HashSet<string>();
            foreach(var lamp in plan.lamps)
            {
                circuits.Add(lamp.circuit);
                var light=new GameObject(lamp.label+" light").AddComponent<Light>();
                light.transform.SetParent(Rig.At(lamp.body),false);
                bool room=lamp.kind=="room";
                light.transform.SetLocalPositionAndRotation(lamp.position,Quaternion.LookRotation(lamp.direction,Mathf.Abs(lamp.direction.y)>.9f ? Vector3.forward : Vector3.up));
                light.type=room ? LightType.Point : LightType.Spot;
                light.spotAngle=Mathf.Min(lamp.cone,120);
                light.innerSpotAngle=.6f*light.spotAngle;
                light.range=room ? 4.5f : lamp.cone<80 ? 45 : 12;
                light.intensity=room ? 1.2f*lamp.kilolumen : 3.5f*lamp.kilolumen;
                light.color=lamp.color;
                light.shadows=LightShadows.None;
                light.enabled=false;
                lights.Add((light,lamp));
            }
            foreach(string circuit in new[]{"head","tower","site","red","green","amber","well","lock","shop","cab","toilet","tell-tale","sight glass"})
                foreach(var level in levels) if(level.Finish("Turnstone lamp / "+circuit) is Material paint) lenses.Add((paint,paint.GetColor("_EmissionColor"),circuit));
        }

        internal void Lit(string circuit,bool on)
        {
            foreach(var (light,fitting) in lights) if(fitting.circuit==circuit) light.enabled=on;
            Glow(circuit,on);
        }

        // Only the lenses, where somebody else decides which lamps throw light.
        internal void Glow(string circuit,bool on)
        {
            foreach(var (paint,lit,name) in lenses) if(name==circuit) paint.SetColor("_EmissionColor",on ? lit : Color.black);
            if(circuit!="sight glass") return;
            liquid.SetFloat("_Strip",on ? 1 : 0);
            sight.SetFloat("_Strip",on ? 1 : 0);
        }

        internal void Solidify() => Parts.Rig.Solidify(transform,default);

        // The paint that frost settles on, for HullFrost. The drill room has a roof.
        internal IEnumerable<MeshRenderer> Skin()
        {
            foreach(var part in Parts.Parts)
                if(part.Path!="Turnstone/Well" && part.Name=="main" && part.Material.EndsWith("/  Gear  /  Enamel",StringComparison.Ordinal)) yield return part.Renderer;
        }

        Expedition game;
        internal void Watch(Expedition owner) => game=owner;

        // Nothing hangs down at her sides in the air. A torn hull has only its full level.
        void Tend()
        {
            if(!game) return;
            float up=game.Aloft ? 1 : 0, now=Rig["ladders"];
            if(now!=up) Rig.Send("ladders",up,Mathf.MoveTowards(now,up,.5f*Time.deltaTime));
            // The rails stand up for whoever is on the deck.
            float flat=Array.Exists(Parts.Rig.Plan.ladders,game.OnTop) ? 0 : 1;
            now=Rig["rails"];
            if(now!=flat) Rig.Send("rails",flat,Mathf.MoveTowards(now,flat,Time.deltaTime/3));
            Detail.Torn=game.damage.Integrity<100 || game.damage.LeakCount>0 || game.damage.Debris;
        }

        void LateUpdate()
        {
            Tend();
            if(seen!=Rig.Revision)
            {
                seen=Rig.Revision;
                hose.Draw();
                Hoses();
            }
            if(run!=0) liquid.SetFloat("_Run",Mathf.Repeat(liquid.GetFloat("_Run")+run*Time.deltaTime,64));
            var eyes=Camera.main;
            if(eyes) Detail.Refresh(eyes.transform.position,2000*Mathf.Tan(.5f*Mathf.Deg2Rad*eyes.fieldOfView)/Mathf.Max(1,eyes.pixelHeight));
        }

        void OnDestroy()
        {
            foreach(var thing in made)
                if(!thing) continue;
                else if(Application.isPlaying) Destroy(thing);
                else DestroyImmediate(thing);
            hose?.Dispose();
        }
    }
}

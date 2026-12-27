#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Installed only in the disposable project. Position a known family
    // on walkable ground, then use the normal field tick for all decisions,
    // pursuit, contact, carcass creation, eating and cooldowns.
    public sealed partial class FaunaField
    {
        internal (uint hunter,uint target,uint relative) Encounter(bool companion)
        {
            Tick(0,false);
            // Move the local wild families out of the clearing. Other
            // populations can still stream in, so follow the three IDs.
            for(int i=0;i<25;i++) Tick(.05f,false);
            while(Count>0)
            {
                departed[departures++]=(this[Count-1].Id,east,north);
                Remove(Count-1);
            }
            uint Place(uint family,int species,int rank,double x,double z)
            {
                var p=new FaunaContact{Herd=family,Rank=rank,Species=species};
                if(!FaunaPopulation.Profile(ref p,BinarySystem.Time) ||
                    !Support(x,z,out var y,out var normal) || Blocked(x,z,y,p.Scale))
                    throw new InvalidOperationException($"Unusable encounter ground at {x:F2}, {z:F2}");
                if(p.Predator) { p.Hunger=.96f; p.Stamina=1; }
                Introduce(p,x,z,y,normal,0);
                return p.Id;
            }
            var hunter=Place(51,FaunaPopulation.Riftstalker,0,east,north+16);
            var target=Place(60,0,4,east,north+24);
            uint relative=companion?Place(60,0,0,east+10,north+32):0;
            return (hunter,target,relative);
        }
    }

    // This replaces the flight entry point only in the muted ecology project.
    [InitializeOnLoad]
    public static class RunChecks
    {
        const string Running="Heliopause.EcologyTests";
        const float Step=.05f;

        static RunChecks()
        {
            Application.logMessageReceived+=(message,stack,type)=>
            {
                if(!SessionState.GetBool(Running,false) ||
                    type is not (LogType.Error or LogType.Exception or LogType.Assert)) return;
                if(message.Contains("ArgumentOutOfRangeException") && stack.Contains("UnityEditor.Search.SearchDatabase") &&
                    stack.Contains("UnityEditor.Search.SearchInit.IndexationOnStartup") && !stack.Contains("Heliopause.")) return;
                SessionState.SetBool(Running,false);
                Debug.Log($"FAIL {message}\n{stack}");
                EditorApplication.Exit(1);
            };
            EditorApplication.playModeStateChanged+=state=>
            {
                if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running,false)) return;
                var game=Object.FindAnyObjectByType<Expedition>();
                game.StartCoroutine(Exercise(game));
            };
        }

        public static void Start()
        {
            if(!Application.isBatchMode || Application.productName!="Heliopause-check-ecology")
                throw new InvalidOperationException("Use Tools/Tests/Ecology/verify.py");
            Environment.SetEnvironmentVariable("HELIOPAUSE_SITE_SEED","151023");
            Environment.SetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT",Path.Combine(Application.dataPath,"..","EcologyProfile"));
            SessionState.SetBool(Running,true);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            ShaderUtil.allowAsyncCompilation=false;
            EditorApplication.EnterPlaymode();
        }

        static void Check(bool valid,string what)
        {
            if(!valid) throw new InvalidOperationException(what);
            Debug.Log("PASS "+what);
        }

        static void Communities()
        {
            int original=OceanWorld.World;
            try
            {
                for(int world=0;world<OceanWorld.WorldCount;world++)
                {
                    OceanWorld.World=world;
                    int groves=0,thickets=0,wetlands=0;
                    for(int i=-24;i<24;i++)
                    for(int j=-24;j<24;j++)
                    {
                        int x=i*107,z=j*107;
                        if(!OceanWorld.TryLand(x,z,out float deck,out var up)) continue;
                        var h=Habitat.Sample(x,z,deck+LandingGear.Feet[0].y,up);
                        var r=h.Region;
                        if(h.Wetland>r.Marsh) wetlands++;
                        for(int k=0;k<4;k++)
                        {
                            if(!h.Suitable(k)) continue;
                            float baseRate=Niche.Abundance(k,r.Heath,r.Meadow,r.Woodland,r.Marsh,h.Zone.Frost,h.Zone.Heat);
                            float rate=h.Abundance(k);
                            if(!(rate>=baseRate && rate<=1) || (h.Richness==0 && rate!=baseRate))
                                throw new InvalidOperationException($"Invalid density at {world} ({x},{z}) for species {k}");
                            if(rate<=baseRate+.01f) continue;
                            if(k==0) groves++;
                            else thickets++;
                        }
                    }
                    bool fertile=OceanWorld.Biome(world)==0;
                    Check((fertile ? groves>0 && thickets>0 : groves+thickets==0) && (world==2)==(wetlands>0),
                        $"{OceanWorld.Name(world)} enhanced {groves} canopy sites and {thickets} understory or ground sites");
                }
            }
            finally { OceanWorld.World=original; }
        }

        static void Vegetation()
        {
            GroundCover();
            int sites=0,mutations=0;
            var forms=new Dictionary<FloraMutation,FloraEcology>();
            for(int world=0;world<OceanWorld.WorldCount;world++)
            for(int species=0;species<FloraLineage.SpeciesCount;species++)
            for(int variety=0;variety<FloraLineage.Varieties;variety++)
            {
                var line=FloraLineage.For(world,species,variety);
                for(uint site=0;site<1024;site++)
                {
                    var start=FloraEcology.At(line,site,.23f,.34f,.45f);
                    FloraEcology Next(float phase) =>
                        FloraEcology.At(line,site,1,1,1,(1d-start.Age+phase)*start.LifetimeSeconds);
                    var young=Next(.10f);
                    var full=Next(.5f);
                    var old=Next(.97f);
                    var shoot=Next(1.02f);
                    if(shoot.Stage!=FloraStage.Sprout || young.Stage!=FloraStage.Juvenile ||
                        full.Stage!=FloraStage.Mature || old.Stage!=FloraStage.Senescent ||
                        !(shoot.Scale<young.Scale && young.Scale<full.Scale && full.Scale>old.Scale &&
                          young.Forage<full.Forage && old.Forage<full.Forage && old.Litter>full.Litter) ||
                        start.Mutation!=full.Mutation || shoot.Mutation!=start.Mutation)
                        throw new InvalidOperationException($"Plant succession {line.Name}, site {site}, {start.Mutation}");
                    sites++;
                    if(start.Mutation!=FloraMutation.None) mutations++;
                    if(world==0 && species==3 && variety==0) forms[full.Mutation]=full;
                }
            }
            Check(mutations>0 && mutations<sites/10 && forms.Count==4,
                $"vegetation ages, sheds litter and resprouts with {mutations} rare forms in {sites} sites");
            var normal=forms[FloraMutation.None];
            Check(forms[FloraMutation.Dwarf].Scale<normal.Scale &&
                forms[FloraMutation.Broad].WaterNeed>normal.WaterNeed &&
                forms[FloraMutation.Pale].Forage<normal.Forage,
                "at equal maturity dwarf, broad and pale plants differ in scale, water demand and edible yield");
            var grass=FloraLineage.For(0,3,0);
            var bright=FloraEcology.At(grass,47,1,1,1);
            var dark=FloraEcology.At(grass,47,0,1,1);
            var dry=FloraEcology.At(grass,47,1,0,1);
            Check(bright.Regrowth>dark.Regrowth && bright.Regrowth>dry.Regrowth,
                "the same pasture regrows more slowly in shade and drought");
            var tree=FloraLineage.For(0,0,0);
            var leaf=FloraEcology.At(tree,1,1,1,1);
            float Fall(float age)=>FloraEcology.At(tree,1,1,1,1,(1d-leaf.Age+age)*leaf.LifetimeSeconds).Litter;
            var rich=FloraEcology.Fungus(0,1,0,1,Fall(.955f));
            var sparse=FloraEcology.Fungus(0,1,1,1,Fall(.5f));
            Check(rich.Regrowth>sparse.Regrowth && rich.Regrowth>FloraEcology.Fungus(0,1,0,0,Fall(.955f)).Regrowth &&
                rich.Regrowth==FloraEcology.Fungus(0,1,1,1,Fall(.955f)).Regrowth && rich.Forage==0,
                "wet fungi benefit from canopy litter independently of sunlight");
        }

        static void GroundCover()
        {
            int meshes=0;
            foreach(int world in new[]{0,2})
            {
                // Fine turf carries five tillers per root. The rain
                // sprites are independent of the blade tessellation.
                int[] limits=world==0?new[]{350,105,25}:new[]{325,97,22};
                int[] shoots=world==0?new[]{58,26,12}:new[]{54,24,11};
                for(int v=0;v<FloraLineage.Varieties;v++)
                for(int p=0;p<FloraLineage.Populations;p++)
                {
                    var line=FloraLineage.FromSeed(world,OceanWorld.DefaultSeed(world),3,v,p);
                    var tips=new List<Vector3>();
                    for(int lod=0;lod<3;lod++)
                    {
                        var mesh=FloraGeometry.Build(line,lod);
                        var vertices=mesh.vertices;
                        var uv=new List<Vector4>();
                        mesh.GetUVs(0,uv);
                        int seen=0,beads=0;
                        for(int i=0;i<uv.Count;i++)
                        {
                            if(uv[i].y<0) beads++;
                            if(uv[i].y!=1) continue;
                            if(lod==0) tips.Add(vertices[i]);
                            else if(vertices[i]!=tips[seen])
                                throw new InvalidOperationException($"Moved {line.Name} tip {seen} at LOD {lod}");
                            seen++;
                        }
                        int triangles=(int)mesh.GetIndexCount(0)/3-beads/2;
                        Object.Destroy(mesh);
                        if(seen!=shoots[lod] || triangles>limits[lod])
                            throw new InvalidOperationException($"{line.Name} LOD {lod}: {seen} tips, {triangles} triangles");
                        meshes++;
                    }
                }
            }
            Check(meshes==36,$"{meshes} sedge and rush meshes retain tip positions within their blade triangle budgets");

            foreach(int pitch in new[]{0,40})
            {
                var rotation=Quaternion.Euler(pitch,0,0);
                var view=new FloraField.PlantView(rotation,60,16f/9);
                int before=0,after=0;
                for(int x=-34;x<=34;x++)
                for(int z=-34;z<=34;z++)
                {
                    var eyeToRoot=new Vector3(x,-1.65f,z);
                    float square=eyeToRoot.sqrMagnitude;
                    if(square>=34*34) continue;
                    float bound=Vector3.Dot(eyeToRoot,view.cone)+1.6f;
                    if(bound<0 || bound*bound<square) continue;
                    before++;
                    if(view.Visible(eyeToRoot,square,1.6f,18.7f*18.7f)) after++;
                    else
                    {
                        var local=Quaternion.Inverse(rotation)*eyeToRoot;
                        float half=local.z*Mathf.Tan(30*Mathf.Deg2Rad);
                        if(square<18.7f*18.7f || Mathf.Abs(local.y)<=half && Mathf.Abs(local.x)<=half*16/9)
                            throw new InvalidOperationException($"Culled visible grass or caster at {eyeToRoot}");
                    }
                }
                Check(after>0 && after<before*(pitch==0?.99f:.6f),
                    $"{pitch} degree ground view submits {after} of {before} grass clusters");
            }
        }

        static void LifeCycle()
        {
            var sizes=new HashSet<int>();
            uint group=0;
            for(uint i=1;i<=1024;i++)
            {
                int size=FaunaPopulation.FamilySize(i);
                if(size<2 || size>FaunaPopulation.MaxFamily) throw new InvalidOperationException($"Invalid brood size {size}");
                if(FaunaPopulation.FamilySize(i,0)!=size ||
                    FaunaPopulation.FamilySize(i,1)!=Math.Min(size+2,FaunaPopulation.MaxFamily))
                    throw new InvalidOperationException($"Invalid pasture capacity for family {i}");
                sizes.Add(size);
                if(group==0 && size>=3) group=i;
            }
            Check(sizes.Count>=4 && group>0,$"seeded pastures produce {sizes.Count} distinct family sizes");
            var calf=new FaunaContact{Herd=group,Rank=2};
            Check(FaunaPopulation.Profile(ref calf,0) && calf.Age==FaunaAge.Juvenile &&
                calf.Role==FaunaRole.Dependent,"young herd member begins as a dependent");
            var adolescent=calf;
            var adult=calf;
            var elder=calf;
            double At(double age)=>calf.Born+calf.LifespanYears*FaunaPopulation.YearSeconds*age;
            Check(FaunaPopulation.Profile(ref adolescent,At(.12)) && adolescent.Age==FaunaAge.Adolescent &&
                FaunaPopulation.Profile(ref adult,At(.46)) && adult.Age==FaunaAge.Adult &&
                FaunaPopulation.Profile(ref elder,At(.95)) && elder.Age==FaunaAge.Elder &&
                calf.Scale<adolescent.Scale && adolescent.Scale<adult.Scale &&
                adult.Vitality>elder.Vitality && adult.PaceFactor>elder.PaceFactor &&
                elder.Id==calf.Id && adult.Role!=calf.Role,
                "a calf grows to an independent adult, then slows as an elder");
            var next=elder;
            Check(!FaunaPopulation.Profile(ref next,At(1)+1) &&
                FaunaPopulation.Profile(ref next,At(1)+FaunaPopulation.YearSeconds*.3) &&
                next.Id!=calf.Id && next.Age==FaunaAge.Juvenile,
                "a vacant family slot receives a distinct newborn after the previous lifespan ends");
            PastureChoice();
        }

        static void PastureChoice()
        {
            int original=OceanWorld.World;
            try
            {
                for(int world=0;world<OceanWorld.WorldCount;world++)
                {
                    OceanWorld.World=world;
                    int moved=0,extra=0,wet=0;
                    for(int i=-12;i<12;i++)
                    for(int j=-12;j<12;j++)
                    {
                        uint group=OceanWorld.SiteSeed(world,i,j)^0xb3ed46afu;
                        double x=i*128,z=j*128,e=x,n=z;
                        var origin=Habitat.Sample(x,z,OceanWorld.IntactHeight(x,z),Vector3.up);
                        var site=FaunaField.Pasture(group,false,ref x,ref z);
                        var replay=FaunaField.Pasture(group,false,ref e,ref n);
                        int species=FaunaPopulation.Grazer(group,in site);
                        if(e!=x || n!=z || species!=FaunaPopulation.Grazer(group,in replay) ||
                            site.Richness<origin.Richness || (x!=i*128 || z!=j*128) && site.Richness<=.2f)
                            throw new InvalidOperationException($"Unstable pasture {group} on {world}");
                        if(site.Richness>origin.Richness) moved++;
                        extra+=FaunaPopulation.FamilySize(group,site.Richness)-FaunaPopulation.FamilySize(group);
                        if(species==2 && site.Animal((group>>8)*(1f/16777216))==0) wet++;
                    }
                    Check((OceanWorld.Biome(world)==0 ? moved>0 && extra>0 : moved+extra+wet==0) &&
                        (world!=2 || wet>0),$"{OceanWorld.Name(world)} improved {moved} grazing sites, {extra} more slots, {wet} wetland families");
                }
            }
            finally { OceanWorld.World=original; }
        }

        static int Find(FaunaField field,uint id)
        {
            for(int i=0;i<field.Count;i++) if(field[i].Id==id) return i;
            return -1;
        }

        static void Advance(FaunaField field)
        {
            BinarySystem.Advance(Step);
            field.Tick(Step,false);
        }

        static void Pasture(FaunaField field,FloraField plants)
        {
            var families=new Dictionary<uint,int>();
            var watches=new Dictionary<uint,uint>();
            var ages=new HashSet<FaunaAge>();
            int predators=0;
            for(int i=0;i<field.Count;i++)
            {
                var p=field[i];
                if(p.Predator) { predators++; continue; }
                families.TryGetValue(p.Herd,out int n);
                families[p.Herd]=n+1;
                ages.Add(p.Age);
            }
            Check(new HashSet<int>(families.Values).Count>=2 && ages.Count>=3 && predators>0,
                $"streamed {families.Count} herds in {ages.Count} age classes, predator count {predators}");
            bool change=false,protectedCalf=false,rest=false,observed=false;
            double x=0,z=0;
            float min=1;
            int meals=plants.CompletedMeals;
            for(int tick=0;tick<1200;tick++)
            {
                Advance(field);
                for(int i=0;i<field.Count;i++)
                {
                    var p=field[i];
                    if(p.Predator) continue;
                    if(!float.IsFinite(p.Speed) || !float.IsFinite(p.Phase) || p.Scale<=0 ||
                        p.Sentinel && p.Age is (FaunaAge.Juvenile or FaunaAge.Adolescent))
                        throw new InvalidOperationException($"Invalid herd posture {p.Id}, {p.Age}, guard {p.Sentinel}");
                    if(p.Sentinel && p.Watching && !p.Running)
                    {
                        change|=watches.TryGetValue(p.Herd,out uint last) && p.Id!=last;
                        watches[p.Herd]=p.Id;
                    }
                    if(p.Age==FaunaAge.Elder && !p.Running && p.Rest>.75f) rest=true;
                    if(p.Age==FaunaAge.Juvenile && !p.Running)
                    {
                        int guardian=Find(field,field.Mind(i).Guardian);
                        if(guardian>=0 && field[guardian].Herd==p.Herd &&
                            field[guardian].Age is (FaunaAge.Adult or FaunaAge.Elder) &&
                            Vector3.Distance(p.Position,field[guardian].Position)<7) protectedCalf=true;
                    }
                    if(!p.Feeding || p.Graze<.80f) continue;
                    double e=p.East+p.Plant.x,n=p.North+p.Plant.y;
                    if(!plants.HasForage(in p) || !plants.SamplePlant(e,n,.01f,out _,out float remaining))
                        throw new InvalidOperationException($"Grazer {p.Id} feeding without a root at {e:F3}, {n:F3}");
                    if(remaining<min) { min=remaining; x=e; z=n; observed=true; }
                }
                if(change && protectedCalf && rest && observed && min<.8f) break;
            }
            Check(change && protectedCalf && rest,$"guard shift {change}, protected calf {protectedCalf}, elder rest {rest}");
            Check(observed && min<.95f && plants.CompletedMeals>meals && plants.CroppedPlants>0,
                $"muzzle contact depletes real plants to {min:P0} after {plants.CompletedMeals-meals} meals");
            Check(plants.SamplePlant(x,z,.01f,out var original,out float before) && before<1,
                "consumed root remains visibly clipped after grazing");
            BinarySystem.Advance(180);
            plants.AdvanceForage(Step);
            for(int i=0;i<60;i++) plants.Refresh(false);
            Check(plants.SamplePlant(x,z,.01f,out var renewed,out float after) && after>before && after>.99f,
                $"cropped root recovers from {before:P0} to {after:P0}");
            Check(renewed.Age!=original.Age && renewed.Mutation==original.Mutation,
                "same streamed root ages without changing its inherited traits");
        }

        static void Predators(Expedition game)
        {
            using(var field=new FaunaField(game))
            {
                var (hunter,last,_)=field.Encounter(false);
                for(int i=0;i<80;i++)
                {
                    Advance(field);
                    if(field[Find(field,hunter)].Quarry==last)
                        throw new InvalidOperationException("Last survivor selected as prey");
                }
                Check(Find(field,last)>=0,"a hunter spares the last member of a family");
            }
            using(var field=new FaunaField(game))
            {
                var (hunter,target,_)=field.Encounter(true);
                Advance(field);
                FaunaContact Hunter()=>field[Find(field,hunter)];
                Check(Hunter().Quarry==target && Hunter().Hunt==HuntPhase.Stalking,
                    "hungry predator singles out the exposed herbivore");
                var blind=new GameObject("Line of sight obstruction");
                try
                {
                    var start=Hunter().Position;
                    var delta=field[Find(field,target)].Position-start;
                    blind.transform.SetPositionAndRotation(start+.7f*delta,Quaternion.LookRotation(delta));
                    blind.AddComponent<BoxCollider>().size=new Vector3(45,16,.5f);
                    Physics.SyncTransforms();
                    for(int i=0;i<72;i++) Advance(field);
                    Check(Hunter().Quarry==0 && Find(field,target)>=0 && field.PredationCount==0,
                        "prey escapes when the hunter loses line of sight");
                }
                finally { Object.DestroyImmediate(blind); }
                for(int i=0;i<60;i++) Advance(field);
                Check(Hunter().Quarry==0,"hunter does not instantly reacquire escaped prey");
            }

            using(var field=new FaunaField(game))
            {
                var (hunter,target,relative)=field.Encounter(true);
                bool pursuit=false,flee=false,pounce=false,ate=false,rest=false;
                float stamina=1,hunger=1,arc=0;
                int changes=0;
                HuntPhase phase=HuntPhase.Patrolling;
                for(int i=0;i<840;i++)
                {
                    Advance(field);
                    var p=field[Find(field,hunter)];
                    if(p.Hunt!=phase)
                    {
                        phase=p.Hunt;
                        if(changes++<16) Debug.Log($"ECO {i*Step:F1}s {phase}, quarry {p.Quarry}, hunger {p.Hunger:F2}, stamina {p.Stamina:F2}");
                    }
                    int victim=Find(field,target);
                    if(victim>=0) flee|=field[victim].Running && field[victim].Speed>1;
                    pursuit|=phase==HuntPhase.Pursuing && p.Quarry==target && p.Speed>1;
                    pounce|=phase==HuntPhase.Pouncing && p.Pounce>0;
                    ate|=phase==HuntPhase.Feeding && p.Quarry==target && p.Feeding && p.FeedingOn=="REEDHART";
                    rest|=ate && phase==HuntPhase.Resting && p.Rest>.7f;
                    stamina=Mathf.Min(stamina,p.Stamina);
                    hunger=Mathf.Min(hunger,p.Hunger);
                    arc=Mathf.Max(arc,p.Pounce);
                }
                Check(pursuit && flee && pounce && arc>.5f && stamina<.99f,
                    $"active pursuit {pursuit}, fleeing {flee}, pounce {arc:F2}, low stamina {stamina:F2}");
                int bodies=0;
                for(int i=0;i<field.CarcassCount;i++)
                    if(field.Carcass(i).Id==target && field.Carcass(i).Dead) bodies++;
                Check(field.PredationCount>=1 && Find(field,target)<0 && bodies==1,
                    $"carcass count for quarry {target} is {bodies} across {field.PredationCount} hunts");
                int survivor=Find(field,relative);
                Check(survivor>=0 && field[survivor].FamilySize==1,
                    "the surviving animal retains its identity and the family count drops to one");
                Check(ate && hunger<.5f && rest,$"predator feeds {ate}, hunger falls to {hunger:F2}, rests {rest}");
            }
        }

        static void Geometry()
        {
            var models=new FaunaModels();
            try
            {
                for(int species=0;species<=FaunaPopulation.Riftstalker;species++)
                {
                    var near=models.MeshFor(species,true);
                    var far=models.MeshFor(species,false);
                    var bounds=models.RestBounds(species);
                    var p=new FaunaContact{Species=species,Herd=37,Rank=0,Normal=Vector3.up,Forward=Vector3.forward,
                        Direction=Vector2.up,Travel=Vector2.up,Position=new Vector3(4*species,0,20)};
                    Check(FaunaPopulation.Profile(ref p,0) && near && far && near.vertexCount>far.vertexCount &&
                        far.vertexCount>0 && bounds.size.y>0 && bounds.size.z>0 &&
                        models.MeshFor(species,true)==near && models.MeshFor(species,false)==far,
                        $"{p.Name} reuses detailed and distant meshes with valid resting bounds");
                    models.Draw(in p,true);
                    models.Draw(in p,false);
                }
                models.Flush();
            }
            finally { models.Dispose(); }
        }

        // Run every animal through its gaits and every change of mind.
        // Feet hold their ground, joints fold the way anatomy allows, and no
        // part of the body jumps between one frame and the next.
        static void Movement()
        {
            for(int species=0;species<=FaunaPopulation.Riftstalker;species++) Movement(species);
        }

        static void Movement(int species)
        {
            const float dt=1f/60;
            var build=FaunaBuild.All[species];
            using var rig=new FaunaRig(build);
            rig.MeshAt(0);
            var bones=rig.Skeleton;
            Vector3 Pivot(string name) => Array.Find(bones,b=>b.Name==name).Pivot;
            string[] rows=build.Rows==3?new[]{"front","middle","rear"}:new[]{"front","rear"};
            int feet=2*build.Rows;
            FaunaContact Stand() => new() {Species=species,Id=7,Scale=1,Normal=Vector3.up,Up=Vector3.up,Forward=Vector3.forward,Travel=Vector2.up};
            foreach(float speed in new[]{.5f,1.15f,1.8f,2.6f,4.2f})
            {
                var p=Stand();
                p.Speed=speed;
                var mind=new FaunaMotion(bones,build,p.Id);
                var held=new Vector3?[feet];
                float slip=0,fold=0;
                int least=feet;
                for(int k=0;k<420;k++)
                {
                    p.AdvanceStride(dt);
                    p.Position+=p.Forward*speed*dt;
                    mind.Advance(in p,k*dt);
                    int down=0;
                    for(int i=0;i<feet;i++)
                    {
                        string leg=rows[i/2],side=(i&1)==0?"L":"R";
                        var toe=p.Position+mind.Posed(leg+"Hoof"+side,FaunaModels.Foot(species,i)+new Vector3(0,0,.05f));
                        bool loaded=FaunaModels.Cycle(in p,i,out float duty)<duty;
                        if(loaded) down++;
                        if(k>90 && loaded && held[i] is {} at) slip=Mathf.Max(slip,Vector3.Distance(at,toe));
                        held[i]=loaded?held[i]??toe:null;
                        // The fore knee folds back and the hock forward.
                        var joint=mind.Posed(leg+"Cannon"+side,Pivot(leg+"Cannon"+side));
                        var above=joint-mind.Posed(leg+"Fore"+side,Pivot(leg+"Fore"+side));
                        var below=mind.Posed(leg+"Pastern"+side,Pivot(leg+"Pastern"+side))-joint;
                        float bend=Vector3.Cross(above,below).x*(i<feet-2?1:-1);
                        fold=Mathf.Min(fold,bend);
                    }
                    if(k>90) least=Mathf.Min(least,down);
                }
                Check(slip<.004f && fold>-.02f && (speed>1.2f || least>=feet/2),
                    $"{build.Name} at {speed:F2} m/s slips {slip*1000:F1} mm with at least {least} feet down, joints bend {fold:F3} the wrong way");
            }

            var q=Stand();
            var body=new FaunaMotion(bones,build,q.Id);
            string[] watched={"head","muzzle","earL","tail4","pelvis","frontHoofL","rearHoofR","frontCannonL"};
            var last=new Vector3[watched.Length];
            float jolt=0;
            string part="";
            for(int k=0;k<60*24;k++)
            {
                // Graze, look up, bolt, pull up, lie down, rise and fall.
                float t=k*dt;
                q.Graze=Mathf.MoveTowards(q.Graze,t is >1 and <6?1:0,dt*1.4f);
                q.Vigilance=Mathf.MoveTowards(q.Vigilance,t is >6 and <10?1:0,dt*(t<10?4.2f:1.42f));
                q.Alarm=Mathf.MoveTowards(q.Alarm,t is >7 and <10?1:0,dt*(t<10?4:.7f));
                q.Attention=Mathf.MoveTowards(q.Attention,t is >6 and <10?.8f:0,dt*4);
                q.Speed=Mathf.MoveTowards(q.Speed,t is >7 and <10?4.2f:0,dt*(t<10?7.2f:2.8f));
                q.Rest=Mathf.SmoothStep(0,1,t<17?(t-13)/2.4f:1-(t-17)/1.5f);
                if(t>21) (q.Dead,q.DeathTime,q.Impact,q.Clearance)=(true,t-21,new Vector2(3,1),float.PositiveInfinity);
                q.AdvanceStride(q.Dead?0:dt);
                body.Advance(in q,t);
                for(int i=0;i<watched.Length;i++)
                {
                    var at=body.Posed(watched[i],Pivot(watched[i]));
                    if(!float.IsFinite(at.sqrMagnitude)) throw new InvalidOperationException($"{watched[i]} lost at {t:F2} s");
                    if(k>0 && Vector3.Distance(at,last[i])>jolt) (jolt,part)=(Vector3.Distance(at,last[i]),$"{watched[i]} at {t:F2} s");
                    last[i]=at;
                }
            }
            Check(jolt<.30f,$"{build.Name} moves at most {jolt*100:F1} cm in a frame, {part}");
        }

        static IEnumerator Exercise(Expedition game)
        {
            // A headless Unity player has no physical keyboard. Solo flight
            // only advances when a pilot has an input device.
            if(Keyboard.current==null) InputSystem.AddDevice<Keyboard>();
            Time.captureDeltaTime=Step;
            yield return null;
            Check(!game.Paused && AudioListener.volume==0,"silent simulation");
            var plants=game.weather.GetComponent<FloraField>();
            var fauna=game.Fauna;
            for(int i=0;i<60;i++) plants.Refresh(false);
            yield return new WaitForSeconds(2);
            Physics.SyncTransforms();
            var rig=Resources.Load<Shader>("FaunaRig");
            Check(rig && rig.isSupported && !ShaderUtil.ShaderHasError(rig),"fauna shader compiles");
            Check(plants.leaves && plants.leaves.shader.isSupported && !ShaderUtil.ShaderHasError(plants.leaves.shader),
                "flora shader compiles");
            Check(fauna.Count>=3,$"landing pasture contains {fauna.Count} animals");
            Geometry();
            Movement();
            Communities();
            Vegetation();
            LifeCycle();
            Pasture(fauna,plants);
            Predators(game);
            SessionState.SetBool(Running,false);
            Debug.Log("PASS completed");
            EditorApplication.Exit(0);
        }
    }
}
#endif

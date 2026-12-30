#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Marks a check that the ecology lane finds by itself, in any *Checks.cs file.
    // It takes the running Expedition or nothing, and may return an IEnumerator.
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class EcologyCheckAttribute : Attribute {}

    // This replaces the flight entry point only in the muted ecology project.
    [InitializeOnLoad]
    public static partial class RunChecks
    {
        const string Running="Heliopause.EcologyTests";
        const float Step=.05f;

        static RunChecks()
        {
            Application.logMessageReceived+=(message,stack,type)=>
            {
                if(!SessionState.GetBool(Running,false) ||
                    type is not (LogType.Error or LogType.Exception or LogType.Assert)) return;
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
            // A dedicated replay uses the recorded edge. In the full suite
            // DistantHarvest searches for a usable buried cache on today's land.
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_ECOLOGY")==nameof(KeepnutHarvest))
                ReliefMap.NewFlight=1;
            // Exercise active wild animals at startup when possible. Herd ranges can change.
            Environment.SetEnvironmentVariable("HELIOPAUSE_SITE_SEED","160");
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

        [EcologyCheck]
        static void Communities()
        {
            int original=OceanWorld.World;
            try
            {
                for(int world=0;world<OceanWorld.PlanetCount;world++)
                {
                    OceanWorld.World=world;
                    int groves=0,thickets=0,wetlands=0;
                    var rooted=new int[4];
                    // Once around the origin and once across the climates.
                    // Lumen is frozen and bare at its origin.
                    foreach(int spacing in new[]{107,20011})
                    for(int i=-24;i<24;i++)
                    for(int j=-24;j<24;j++)
                    {
                        int x=i*spacing,z=j*spacing;
                        if(!OceanWorld.TryLand(x,z,out float deck,out var up)) continue;
                        var h=Habitat.Sample(x,z,deck+LandingGear.Feet[0].y,up);
                        var r=h.Region;
                        if(h.Wetland>r.Marsh) wetlands++;
                        if(!OceanWorld.HasLife(world) && h.Grass>0)
                            throw new InvalidOperationException($"Turf on lifeless {OceanWorld.Name(world)} ({x},{z})");
                        for(int k=0;k<4;k++)
                        {
                            if(!h.Suitable(k)) continue;
                            float rate=h.Abundance(k);
                            bool valid=rate>=0 && rate<=1;
                            if(rate>0) rooted[k]++;
                            // Lumen's plants have ranges of their own and no niche.
                            if(world!=2)
                            {
                                float niche=Niche.Abundance(k,r.Heath,r.Meadow,r.Woodland,r.Marsh,h.Zone.Frost,h.Zone.Heat);
                                float stand=h.Stand(k),crowding=h.Crowding(k);
                                // Glades thin trees. Vesper's lantern mats fill gaps.
                                // Cold can only thin the resulting population.
                                valid&=rate<=crowding && crowding<=1 && stand<=1;
                                valid&=k==0 ? crowding<=stand :
                                    world==0 && k==2 ? crowding>=stand : crowding==stand;
                                // Only Ochre's barren ground reduces the niche.
                                valid&=world==1 || stand>=niche;
                                // Only Vesper enriches a stand beyond its niche.
                                valid&=world==0 || stand<=niche;
                                if(stand>niche+.01f)
                                {
                                    if(k==0) groves++;
                                    else thickets++;
                                }
                            }
                            if(!valid) throw new InvalidOperationException($"Invalid density at {world} ({x},{z}) for species {k}");
                        }
                    }
                    Check((world==0)==(groves>0 && thickets>0) && (world==2)==(wetlands>0) &&
                        (!OceanWorld.HasLife(world) || Array.TrueForAll(rooted,n=>n>0)),
                        $"{OceanWorld.Name(world)} enriches {groves} canopy and {thickets} lower stands, viable sites per species {string.Join(", ",rooted)}");
                }
            }
            finally { OceanWorld.World=original; }
        }

        [EcologyCheck]
        static void Vegetation()
        {
            Check(!FloraField.ThawfoldBed(.4f,4,-3) && !FloraField.ThawfoldBed(.8f,0,-6) &&
                !FloraField.ThawfoldBed(.8f,5,1) && FloraField.ThawfoldBed(.8f,4,-3),
                "Thawfold needs wet soil that both freezes and thaws");
            GroundCover();
            int sites=0,mutations=0;
            var forms=new Dictionary<FloraMutation,FloraEcology>();
            for(int world=0;world<OceanWorld.PlanetCount;world++)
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
                        !(shoot.Scale<young.Scale && young.Scale<full.Scale && (world==0 && species==0
                            ? full.Scale==old.Scale && old.LeafLoss==1 && old.Forage==0
                            : full.Scale>old.Scale) &&
                          // Nothing grazes on a peat former.
                          (full.Role==FloraRole.PeatFormer ? young.Forage==0 && full.Forage==0 && old.Forage==0 :
                           young.Forage<full.Forage && old.Forage<full.Forage) && old.Litter>full.Litter) ||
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
                // Duskmantle is five cushions of leafy shoots per root.
                int[] limits=world==0?new[]{350,105,25}:new[]{974,174,12};
                int[] shoots=world==0?new[]{58,26,12}:new[]{527,137,12};
                for(int v=0;v<FloraLineage.Varieties;v++)
                for(int p=0;p<FloraLineage.Populations;p++)
                {
                    var line=FloraLineage.FromSeed(world,OceanWorld.DefaultSeed(world),3,v,p);
                    int[] expected=line.Thawfold?new[]{17,9,5}:shoots;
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
                            // Sedge keeps its tips. Duskmantle trades leaves for
                            // broader ones up to a centimetre longer on the same shoots.
                            else if(world==0 ? vertices[i]!=tips[seen] : !tips.Exists(t=>(t-vertices[i]).sqrMagnitude<.03f*.03f))
                                throw new InvalidOperationException($"Moved {line.Name} tip {seen} at LOD {lod}");
                            seen++;
                        }
                        int triangles=(int)mesh.GetIndexCount(0)/3-beads/2;
                        Object.Destroy(mesh);
                        if(seen!=expected[lod] || triangles>limits[lod])
                            throw new InvalidOperationException($"{line.Name} LOD {lod}: {seen} tips, {triangles} triangles");
                        meshes++;
                    }
                }
            }
            Check(meshes==36,$"{meshes} ground cover meshes hold their tips and triangle budgets");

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

        [EcologyCheck]
        static void Geometry()
        {
            var models=new FaunaModels();
            try
            {
                for(int species=0;species<FaunaKinds.Count;species++)
                {
                    if(FaunaBuild.All[species]==null) continue;
                    var near=models.MeshFor(species,true);
                    var far=models.MeshFor(species,false);
                    var bounds=models.RestBounds(species);
                    var p=new FaunaContact{Species=species,Herd=LifeAtlas.DemeAt(2e4,3e4)|1,Normal=Vector3.up,Forward=Vector3.forward,
                        Direction=Vector2.up,Travel=Vector2.up,Position=new Vector3(4*species,0,20)};
                    while(p.Seat<FaunaPopulation.Seats(species)-1 && !FaunaPopulation.Profile(ref p,0)) p.Seat++;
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

        static int landingAnimals;

        [EcologyCheck]
        static void LandingPasture()
        {
            Check(landingAnimals>=3,$"landing pasture contains {landingAnimals} animals within 1.2 km");
        }

        static IEnumerator Exercise(Expedition game)
        {
            var checks=typeof(RunChecks).GetMethods(BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public)
                .Where(method=>Attribute.IsDefined(method,typeof(EcologyCheckAttribute))).ToArray();
            string only=Environment.GetEnvironmentVariable("HELIOPAUSE_ECOLOGY");
            if(!string.IsNullOrEmpty(only))
            {
                var names=only.Split(',');
                var missing=names.Except(checks.Select(check=>check.Name)).ToArray();
                if(missing.Length>0)
                    throw new InvalidOperationException($"Unknown HELIOPAUSE_ECOLOGY checks: '{string.Join("', '",missing)}'");
                checks=checks.Where(check=>names.Contains(check.Name)).ToArray();
            }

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
            // Other checks can move the ship or change worlds before LandingPasture runs.
            landingAnimals=fauna.LandingAnimals();
            Debug.Log($"landing pasture has {fauna.Count} active animals, herds {fauna.Bands()}");
            foreach(var check in checks)
            {
                Debug.Log("ECO "+check.Name);
                IEnumerator run=null;
                bool more=true;
                while(more)
                {
                    // HELIOPAUSE_SOFT=1 notes a failure and goes on with the next check.
                    try
                    {
                        run??=check.Invoke(null,check.GetParameters().Length==0?null:new object[]{game}) as IEnumerator;
                        more=run!=null && run.MoveNext();
                    }
                    catch(Exception error) when(soft)
                    {
                        Debug.Log("LIFE MISS "+check.Name+": "+(error.InnerException??error).Message);
                        more=false;
                    }
                    if(more) yield return run.Current;
                }
            }
            SessionState.SetBool(Running,false);
            Debug.Log("PASS completed");
            EditorApplication.Exit(0);
        }
    }
}
#endif

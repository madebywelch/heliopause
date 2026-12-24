using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public static class CabinProbes
    {
        const string Scene="Assets/Scenes/Heliopause.unity";
        const string SetPath="Assets/Heliopause/Cabin probes.asset";
        const string LightingPath="Assets/Heliopause/Cabin probes.lighting";
        const string SharedPath="Assets/Heliopause/Cabin probes.CellSharedData.bytes";
        const string SettingsPath="Assets/SourceFiles/Settings/PC_RPAsset.asset";
        static ProbeVolumeBakingSet set;
        static Expedition game;
        static double start, next;
        static DateTime previousWrite;
        static int phase;

        // Run in an isolated PC quality project after Assemble with -batchmode
        // -executeMethod Heliopause.CabinProbes.Bake. The async completion exits Unity.
        public static void Bake()
        {
            if (!Application.isBatchMode)
                throw new InvalidOperationException("Bake cabin probes in batch mode with graphics enabled.");
            try
            {
                start=EditorApplication.timeSinceStartup;
                previousWrite=File.GetLastWriteTimeUtc(SharedPath);
                var pc=AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(SettingsPath);
                if(!pc || GraphicsSettings.currentRenderPipeline!=pc)
                    throw new InvalidOperationException("Select PC quality before baking cabin probes.");
                var settings=new SerializedObject(pc);
                settings.FindProperty("m_LightProbeSystem").intValue=(int)LightProbeSystem.ProbeVolumes;
                settings.FindProperty("m_ProbeVolumeMemoryBudget").intValue=(int)ProbeVolumeTextureMemoryBudget.MemoryBudgetLow;
                settings.ApplyModifiedPropertiesWithoutUndo();

                var scene=EditorSceneManager.OpenScene(Scene);
                game=Object.FindAnyObjectByType<Expedition>();
                set=AssetDatabase.LoadAssetAtPath<ProbeVolumeBakingSet>(SetPath);
                if(!set)
                {
                    set=ScriptableObject.CreateInstance<ProbeVolumeBakingSet>();
                    AssetDatabase.CreateAsset(set,SetPath);
                }
                string guid=AssetDatabase.AssetPathToGUID(Scene);
                if(!set.sceneGUIDs.Contains(guid) && !set.TryAddScene(guid))
                    throw new InvalidOperationException("Scene already belongs to a different baking set.");
                if(set.lightingScenarios.Count==0 && !set.TryAddScenario("Default"))
                    throw new InvalidOperationException("Could not initialize the default cabin lighting scenario.");
                set.minDistanceBetweenProbes=.35f;
                set.simplificationLevels=2;
                // Leave sky radiance to Weather and the moving planet. Bake visibility only.
                set.skyOcclusion=true;
                set.skyOcclusionBakingSamples=128;
                set.skyOcclusionBakingBounces=1;
                set.skyOcclusionShadingDirection=true;
                set.skyOcclusionBackFaceCulling=false;
                set.skyOcclusionAverageAlbedo=.44f;
                EditorUtility.SetDirty(set);

                int count=Place(game);
                var lights=Object.FindObjectsByType<Light>(FindObjectsInactive.Include);
                foreach(var light in lights)
                    if(light.lightmapBakeType!=LightmapBakeType.Realtime)
                        throw new InvalidOperationException("Expected realtime light: "+light.name+" "+light.lightmapBakeType);
                Debug.Log($"APV configured {count} occluders, {lights.Length} realtime lights on {SystemInfo.graphicsDeviceType}.");
                var lighting=AssetDatabase.LoadAssetAtPath<LightingSettings>(LightingPath);
                if(!lighting)
                {
                    lighting=new LightingSettings();
                    AssetDatabase.CreateAsset(lighting,LightingPath);
                }
                Lightmapping.lightingSettings=lighting;
                lighting.bakedGI=true;
                lighting.directSampleCount=8;
                lighting.indirectSampleCount=16;
                lighting.environmentSampleCount=16;
                lighting.lightProbeSampleCountMultiplier=1;
                lighting.maxBounces=1;
                EditorUtility.SetDirty(lighting);
                AssetDatabase.SaveAssets();
                if(!EditorSceneManager.SaveScene(scene))throw new IOException("Save failed.");
                phase=0;
                EditorApplication.update+=Step;
            }
            catch(Exception e) { Fail(e); }
        }
        internal static void Restore(Expedition game)
        {
            var baked=AssetDatabase.LoadAssetAtPath<ProbeVolumeBakingSet>(SetPath);
            if (!baked || !baked.HasBakedData()) return;
            string guid=AssetDatabase.AssetPathToGUID(Scene);
            if (!baked.sceneGUIDs.Contains(guid)) return;
            Place(game);
            Lightmapping.lightingSettings=AssetDatabase.LoadAssetAtPath<LightingSettings>(LightingPath);
            Lightmapping.lightingDataAsset=AssetDatabase.LoadAssetAtPath<LightingDataAsset>("Assets/Heliopause/LightingData-0.asset");
            // Shipyard builds an unsaved scene. URP normally writes these references only when baking.
            var binding=new GameObject(nameof(ProbeVolumePerSceneData)){hideFlags=HideFlags.HideInHierarchy};
            binding.SetActive(false);
            var data=new SerializedObject(binding.AddComponent<ProbeVolumePerSceneData>());
            data.FindProperty("sceneGUID").stringValue=guid;
            data.FindProperty("serializedBakingSet").objectReferenceValue=baked;
            data.ApplyModifiedPropertiesWithoutUndo();
            binding.SetActive(true);
        }
        static int Place(Expedition game)
        {
            var volume=Object.FindAnyObjectByType<ProbeVolume>();
            if(!volume) volume=new GameObject("Cabin sky visibility").AddComponent<ProbeVolume>();
            volume.transform.position=new(0,1,-.90f);
            volume.mode=ProbeVolume.Mode.Local;
            volume.size=new(5.6f,4.9f,13.3f);
            volume.fillEmptySpaces=true;
            volume.overridesSubdivLevels=true;
            volume.lowestSubdivLevelOverride=0;
            volume.highestSubdivLevelOverride=0;
            EditorUtility.SetDirty(volume);

            // The hull frame stays at the origin. Exclude animated doors, glass,
            // equipment and the travelling world. Contributing GI permits mesh changes.
            int count=0;
            foreach(var r in game.avionics.GetComponentsInChildren<MeshRenderer>(true))
            {
                if(r.name is "Deck" or "AftLockers" or "Berth" or "Engineering" or "FlightDeck"
                    or "Galley" or "Head" or "PilotSeat" or "Stowage" or "WindowDesk")
                {
                    Geometry(r); count++;
                }
            }
            Geometry(game.damage.skin.transform.Find("Hull").GetComponent<MeshRenderer>());
            return count+1;
        }
        static void Geometry(MeshRenderer renderer)
        {
            GameObjectUtility.SetStaticEditorFlags(renderer.gameObject,StaticEditorFlags.ContributeGI);
            renderer.receiveGI=ReceiveGI.LightProbes;
            renderer.scaleInLightmap=0;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer.gameObject);
            foreach(var m in renderer.sharedMaterials)
                if(m && (m.globalIlluminationFlags & MaterialGlobalIlluminationFlags.BakedEmission)!=0 &&
                    (m.globalIlluminationFlags & MaterialGlobalIlluminationFlags.EmissiveIsBlack)==0)
                    throw new InvalidOperationException("Baked emitter on "+renderer.name+"/"+m.name);
        }
        static void Step()
        {
            try
            {
                double time=EditorApplication.timeSinceStartup;
                if(time-start>240) throw new TimeoutException("APV bake timeout.");
                // Renderer reconfiguration can dispose the pipeline during the
                // first editor update. Render until the active instance is ready.
                if(phase==0 || (phase==1 && !ProbeReferenceVolume.instance.isInitialized))
                {
                    var rt=RenderTexture.GetTemporary(256,144,24);
                    try {RenderPipeline.SubmitRenderRequest(game.eyes,new UniversalRenderPipeline.SingleCameraRequest{ destination=rt });}
                    finally {RenderTexture.ReleaseTemporary(rt);}
                    phase=1;
                    return;
                }
                if(phase==1)
                {
                    Debug.Log($"APV launch ready={ProbeReferenceVolume.instance.isInitialized}, set={set.name}, scenes={set.sceneGUIDs.Count}, scenarios={set.lightingScenarios.Count}");
                    if(!AdaptiveProbeVolumes.BakeAsync()) throw new InvalidOperationException("APV placement rejected.");
                    phase=2;
                    return;
                }
                if(AdaptiveProbeVolumes.isRunning)
                {
                    if(time>next){Debug.Log($"APV baking {time-start:F1}s");next=time+5;}
                    return;
                }
                if(!set.HasBakedData() || !File.Exists(SharedPath) || File.GetLastWriteTimeUtc(SharedPath)==previousWrite)
                    throw new InvalidOperationException("No fresh cabin sky visibility was written.");
                EditorApplication.update-=Step;
                AssetDatabase.SaveAssets();
                if(!EditorSceneManager.SaveOpenScenes()) throw new IOException("Could not save the baked scene.");
                Debug.Log($"APV PASS {time-start:F1}s sky data {new FileInfo(SharedPath).Length} bytes");
                EditorApplication.Exit(0);
            }
            catch(Exception e){Fail(e);}
        }
        static void Fail(Exception e)
        {
            EditorApplication.update-=Step;
            Debug.LogError("APV FAIL "+e);
            if(AdaptiveProbeVolumes.isRunning) AdaptiveProbeVolumes.Cancel();
            EditorApplication.Exit(2);
        }
    }
}

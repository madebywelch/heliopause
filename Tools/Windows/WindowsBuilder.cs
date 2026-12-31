using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Tools/Windows/build.sh copies this file into a copy of the project. What it sets
    // stays there, so the project and the Mac player never see it.
    public static class WindowsBuilder
    {
        static void CheckRecording(string name,GraphicsDeviceType api)
        {
            string path=$"Assets/Heliopause/Shore/Resources/{name}.graphicsstate";
            if(!System.IO.File.Exists(path)) return;
            var states=AssetDatabase.LoadAssetAtPath<GraphicsStateCollection>(path);
            if(!states || states.graphicsDeviceType!=api || states.variantCount==0 || states.totalGraphicsStateCount==0)
                throw new InvalidOperationException($"Expected a nonempty {api} recording at {path}");
            Debug.Log($"Loaded {name} for {api}: {states.variantCount} variants, {states.totalGraphicsStateCount} states");
        }

        public static void Build()
        {
            var path=Environment.GetEnvironmentVariable("WINDOWS_EXE");
            if(string.IsNullOrEmpty(path)) throw new InvalidOperationException("Use Tools/Windows/build.sh");
            if(!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone,BuildTarget.StandaloneWindows64))
                throw new InvalidOperationException("This Unity has no Windows Build Support (Mono)");
            var apis=(Environment.GetEnvironmentVariable("WINDOWS_APIS") is { Length:>0 } chosen ? chosen : "Direct3D12,Vulkan")
                .Split(',').Select(Enum.Parse<GraphicsDeviceType>).ToArray();
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64,false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,apis);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone,ScriptingImplementation.Mono2x);
            foreach(string phase in new[]{"PipelinesFirst","Pipelines"})
            {
                CheckRecording(phase,GraphicsDeviceType.Direct3D12);
                CheckRecording(phase+"Vulkan",GraphicsDeviceType.Vulkan);
            }
            // Two copies would write one save.
            PlayerSettings.forceSingleInstance=true;
            // No flight assets or ship construction before the first title frame.
            const string opening="Assets/Scenes/Opening.unity";
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            new GameObject("Opening listener").AddComponent<AudioListener>();
            if(!EditorSceneManager.SaveScene(scene,opening)) throw new InvalidOperationException("Cannot save opening scene");
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                extraScriptingDefines=Environment.GetEnvironmentVariable("WINDOWS_STEAM")=="1"
                    ? new[]{"HELIOPAUSE_STEAM"} : Array.Empty<string>(),
                scenes=new[]{opening,"Assets/Scenes/Heliopause.unity"}, locationPathName=path,
                target=BuildTarget.StandaloneWindows64, options=
                    // A release player traces nothing.
                    Environment.GetEnvironmentVariable("WINDOWS_RECORD")=="1" ? BuildOptions.Development : BuildOptions.None
            });
            if(report.summary.result!=BuildResult.Succeeded) throw new InvalidOperationException("Windows build failed");
            Debug.Log($"PASS built Windows player for {string.Join(" and ",apis)}");
            Debug.Log("PASS completed");
        }
    }
}

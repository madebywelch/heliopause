using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Tools/Linux/build.sh copies this file into a copy of the project. What it sets
    // stays there, so the project and the Mac player never see it.
    public static class LinuxBuilder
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
            var path=Environment.GetEnvironmentVariable("LINUX_EXE");
            if(string.IsNullOrEmpty(path)) throw new InvalidOperationException("Use Tools/Linux/build.sh");
            if(!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone,BuildTarget.StandaloneLinux64))
                throw new InvalidOperationException("This Unity has no Linux Build Support (Mono)");
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneLinux64,false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneLinux64,new[]{GraphicsDeviceType.Vulkan});
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone,ScriptingImplementation.Mono2x);
            CheckRecording("Pipelines",GraphicsDeviceType.Vulkan);
            PlayerSettings.forceSingleInstance=false;
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=new[]{"Assets/Scenes/Heliopause.unity"}, locationPathName=path,
                target=BuildTarget.StandaloneLinux64, options=
                    // A release player traces nothing.
                    Environment.GetEnvironmentVariable("LINUX_RECORD")=="1" ? BuildOptions.Development : BuildOptions.None
            });
            if(report.summary.result!=BuildResult.Succeeded) throw new InvalidOperationException("Linux build failed");
            Debug.Log("PASS built Linux player for Vulkan");
            Debug.Log("PASS completed");
        }
    }
}

using System;
using System.IO;
using System.Threading;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;

namespace Heliopause
{
    // The supervisor samples this editor's compiler children at each boundary.
    public static class HorizonCompile
    {
        static readonly string Prefix = Path.Combine(Environment.GetEnvironmentVariable("OUT"), "row");
        static int row;
        static int first;

        static void Signal(string state, string label)
        {
            string path = Prefix + row + state;
            File.WriteAllText(path + ".tmp", label);
            File.Move(path + ".tmp", path);
            while (!File.Exists(path + ".ack")) Thread.Sleep(10);
        }

        static void Compile(ShaderCompilerPlatform api, BuildTarget target, string name, params string[] keywords)
        {
            if (row++ < first) return;
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(name);
            var pass = ShaderUtil.GetShaderData(shader).GetSubshader(0).GetPass(0);
            // Vulkan links both stages on the vertex request. Asking for
            // its fragment separately produces an empty result.
            var stage = api == ShaderCompilerPlatform.Vulkan
                ? ShaderType.Vertex : ShaderType.Fragment;
            string label = $"{shader.name} {api} {stage} [{string.Join(" ",keywords)}]";
            Signal(".start",System.Diagnostics.Process.GetCurrentProcess().Id+" "+label);
            string status = "failed";
            try
            {
                var result = pass.CompileVariant(stage,keywords,api,target,false);
                foreach (var message in result.Messages) Debug.Log($"{label}: {message.severity} {message.message} {message.file}:{message.line}");
                byte[] data = result.ShaderData ?? Array.Empty<byte>();
                // DXC leaves DXIL or SPIR-V, FXC an SHEX chunk. Kept to tell which one ran.
                File.WriteAllBytes(Prefix+row+".bin",data);
                status = $"success={result.Success} bytes={data.Length}";
            }
            catch (Exception error) { Debug.LogException(error); }
            Signal(".end",status);
        }

        static void Measure(ShaderCompilerPlatform api, BuildTarget target)
        {
            const string horizon = "Assets/Heliopause/Shaders/Horizon.shader";
            Compile(api,target,horizon);
            Compile(api,target,horizon,"_CLOUD_MARCH");
            Compile(api,target,horizon,"_AIRLESS");
            Compile(api,target,horizon,"_CLOUD_MARCH","_AIRLESS");
            Compile(api,target,"Assets/Heliopause/Shore/Basalt.shader","_MAIN_LIGHT_SHADOWS_CASCADE","_ADDITIONAL_LIGHT_SHADOWS",
                "_SHADOWS_SOFT","_SCREEN_SPACE_OCCLUSION","_CLUSTER_LIGHT_LOOP");
        }

        public static void Run()
        {
            first = int.Parse(Environment.GetEnvironmentVariable("HORIZON_SKIP"));
            Measure(ShaderCompilerPlatform.Vulkan,BuildTarget.StandaloneLinux64);
            Measure(ShaderCompilerPlatform.D3D12,BuildTarget.StandaloneWindows64);
            Measure(ShaderCompilerPlatform.Metal,BuildTarget.StandaloneOSX);
        }
    }
}

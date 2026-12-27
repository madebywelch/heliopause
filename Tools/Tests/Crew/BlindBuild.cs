#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // The pilots of a crew run have no graphics device, so nothing they carry is
    // ever drawn. Leaving every shader out saves most of the build. CREW_SEE
    // takes pictures and keeps them all.
    sealed class BlindBuild : IPreprocessShaders, IPreprocessComputeShaders
    {
        static readonly bool Blind=string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CREW_SEE"));
        public int callbackOrder => 1000;

        public void OnProcessShader(Shader shader,ShaderSnippetData snippet,IList<ShaderCompilerData> variants)
        {
            if(Blind) variants.Clear();
        }

        public void OnProcessComputeShader(ComputeShader shader,string kernel,IList<ShaderCompilerData> variants)
        {
            if(Blind) variants.Clear();
        }
    }
}
#endif

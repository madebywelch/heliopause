Shader "Heliopause/Ripples"
{
    Properties { [HideInInspector] _MainTex ("Previous surface", 2D) = "black" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../SeaState.hlsl"
            #include "../Ripples.hlsl"
            TEXTURE2D(_MainTex);
            float4 _WadeStep;       // shift of the window, seconds, gravity or zero once all is calm
            float4 _WadeBodies[64]; // position, radius, throw
            float4 _WadeMotion[64]; // way travelled, foam, water thrown on dry ground
            int _WadeCount;

            float4 Vert(float4 position : POSITION) : SV_POSITION { return TransformObjectToHClip(position.xyz); }

            float4 Old(float2 uv)
            {
                return any(abs(uv-.5)>.5) ? 0 : SAMPLE_TEXTURE2D_LOD(_MainTex,sampler_LinearClamp,uv,0);
            }

            float4 Frag(float4 pixel : SV_POSITION) : SV_Target
            {
                float2 uv = pixel.xy*_WadeFrame.w, from = uv+_WadeStep.xy;
                float2 p = _WadeFrame.xy+(uv-.5)/_WadeFrame.z;
                float4 last = Old(from);
                float dt = _WadeStep.z;
                if (dt <= 0) return last;
                float wet = last.w*exp(-dt/38);
                float2 rim = abs(uv-.5);
                float edge = 1-smoothstep(.44,.5,max(rim.x,rim.y));
                float push = 0, whip = 0;
                for (int i = 0; i < _WadeCount; ++i)
                {
                    float2 d = p-_WadeBodies[i].xy;
                    float r = _WadeBodies[i].z, near = exp(-dot(d,d)/(r*r));
                    // Water piles up ahead of a body and falls in behind it.
                    push += near*(9*dot(d,_WadeMotion[i].xy)/r+60*_WadeBodies[i].w*r);
                    whip = max(whip,near*_WadeMotion[i].z);
                    wet = max(wet,saturate(1.4*near)*_WadeMotion[i].w);
                }
                // Drops still fall on dry sand long after the last ring.
                if (_WadeStep.w <= 0) return float4(0,0,0,wet*edge);
                float thick = SeaThickness(p);
                // Hollows below the size of the terrain mesh still hold water
                // where the mesh is dry. Strand.hlsl knows how deep they are.
                float afloat = smoothstep(-.07,.01,thick);
                // Rings a hand wide run at the pace gravity allows them, and
                // slower where they feel the bed. A light world has slow rings.
                float2 e = float2(_WadeFrame.w,0);
                float speed = _WadeStep.w*clamp(thick,.012,.15);
                float laplace = (Old(from+e).x+Old(from-e).x+Old(from+e.yx).x+Old(from-e.yx).x-4*last.x)
                    *_WadeFrame.z*_WadeFrame.z/(_WadeFrame.w*_WadeFrame.w);
                float v = (last.y+dt*speed*laplace)*exp(-dt*lerp(5,.85,smoothstep(0,.12,thick)));
                // Bubbles left on sand burst sooner than those afloat.
                float air = max(whip,last.z*exp(-dt*lerp(1.9,.75,afloat)));
                v = clamp(v+push,-1.5,1.5)*afloat;
                // A thin sheet can neither open below its bed nor pile up high.
                float room = clamp(.8*thick+.012,.004,.12);
                float h = clamp((last.x+dt*v)*(1-.35*dt),-room,room)*afloat;
                // The rim swallows what reaches it.
                return float4(h,v,air,wet)*edge;
            }
            ENDHLSL
        }
    }
}

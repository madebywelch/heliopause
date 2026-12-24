Shader "Heliopause/Breakers"
{
    Properties
    {
        _Micro ("Capillary normals (linear)", 2D) = "gray" {}
        _Squall ("Reflected sky", 2D) = "gray" {}
        _Height ("Spindrift (linear)", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "ShoreReflection.hlsl"

            TEXTURE2D(_Height); SAMPLER(sampler_Height);
            TEXTURE2D(_Micro); SAMPLER(sampler_Micro);

            struct Vertex
            {
                float4 positionCS : SV_POSITION;
                float3 pos : TEXCOORD0;
                float2 gradient : TEXCOORD1;
                float crest : TEXCOORD2;
            };

            // Each train contributes height and both analytic slope components.
            float3 Swell(float2 p, float2 k, float speed, float height)
            {
                float phase = dot(k,p) + speed*_Time.y;
                float s, c;
                sincos(phase,s,c);
                return height * float3(s + .18*(s*s-.5), k*c*(1+.36*s));
            }

            Vertex Vert(float4 position : POSITION)
            {
                Vertex o;
                float3 p = TransformObjectToWorld(position.xyz);
                // Deep swell has inertia. Shorter wavelets follow the local wind more closely.
                float2 current = p.xz - _WindDrift.xz*.029;
                float2 chop = p.xz - _WindDrift.xz*.075;
                float3 wave = Swell(current, float2(.59,.10), 2.35,.39)
                            + Swell(current, float2(.78,-.22), 2.73,.24)
                            + Swell(current, float2(1.42,.52), 3.56,.15);
                wave += lerp(.70,1.37,WindStrength()) * (Swell(chop, float2(2.03,-.62), 4.28,.087)
                            + Swell(chop, float2(3.71,.47), 5.81,.056));
                float shoal = smoothstep(17,29,p.x);
                p.y += wave.x*lerp(.43,1,shoal) - .68*(1-smoothstep(14,20,p.x));
                o.pos = p;
                o.gradient = wave.yz;
                o.crest = wave.x - wave.y*.25 + (1-shoal)*.30;
                o.positionCS = TransformWorldToHClip(p);
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float2 p = i.pos.xz;
                float2 drift = float2(.24,.015)*_Time.y - .062*_WindDrift.xz;
                float2 a = SAMPLE_TEXTURE2D(_Micro,sampler_Micro,p*.22 + drift*.30).rg - .5;
                float2 b = SAMPLE_TEXTURE2D(_Micro,sampler_Micro,p.yx*.77 + drift.yx*.51).rg - .5;
                float3 n = normalize(float3(-i.gradient.x,1,-i.gradient.y) + float3(a.x+b.y,0,a.y+b.x)*lerp(.48,.98,WindStrength()));
                float3 v = GetWorldSpaceNormalizeViewDir(i.pos);
                float3 r = reflect(-v,n);
                float fresnel = .08 + .92*pow(1-saturate(dot(n,v)),4);
                float3 sky = lerp(float3(.021,.051,.082),StormReflection(r,.4),smoothstep(-.18,.25,r.y));
                float3 water = lerp(float3(.012,.031,.052),sky,fresnel);
                float turbulence = SAMPLE_TEXTURE2D(_Height,sampler_Height,(p + drift)*float2(.40,.25)).r;
                float froth = SAMPLE_TEXTURE2D(_Height,sampler_Height,(p.yx + drift.yx*2.4)*float2(.053,.28)).r;
                float foam = smoothstep(.52,.79, i.crest + (turbulence+froth-.86)*.84);
                float downwind = saturate(dot(n.xz,_Gust.xz)*.14);
                float mist = smoothstep(.22,.69,i.crest) * (.48 + turbulence) * (.73+downwind);
                water += float3(.053,.083,.11) * mist;
                water += foam * float3(.45,.58,.69) * (.30 + turbulence) * (1 + 1.8*_SheetFlash);
                float dist = distance(_WorldSpaceCameraPos, i.pos);
                return half4(BlendDistanceFogColorFromEyeDepth(water,dist,unity_FogColor.rgb),1);
            }
            ENDHLSL
        }
    }
}

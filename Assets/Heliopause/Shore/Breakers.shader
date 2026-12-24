Shader "Heliopause/Breakers"
{
    Properties
    {
        _Micro ("Capillary normals (linear)", 2D) = "gray" {}
        _Squall ("Reflected sky", 2D) = "gray" {}
        _Height ("Spindrift (linear)", 2D) = "gray" {}
        [HideInInspector] _Afloat ("Deep water", Float) = 0
        [HideInInspector] _Train0 ("Primary swell", Vector) = (.59,.10,2.35,.39)
        [HideInInspector] _Train1 ("Secondary swell", Vector) = (.78,-.22,2.73,.24)
        [HideInInspector] _Train2 ("Cross swell", Vector) = (1.42,.52,3.56,.15)
        [HideInInspector] _Train3 ("Wind sea", Vector) = (2.03,-.62,4.28,.087)
        [HideInInspector] _Train4 ("Chop", Vector) = (3.71,.47,5.81,.056)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Cull Off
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

            #include "ShipVolume.hlsl"
            float4 _WavePhase, _WaveScale, _WaveOffset, _FlightPosition;
            CBUFFER_START(UnityPerMaterial)
                float4 _Train0, _Train1, _Train2, _Train3, _Train4;
                float _Afloat;
            CBUFFER_END
            TEXTURE2D(_Height); SAMPLER(sampler_Height);
            TEXTURE2D(_Micro); SAMPLER(sampler_Micro);

            struct Vertex
            {
                float4 positionCS : SV_POSITION;
                float3 pos : TEXCOORD0;
                float2 gradient : TEXCOORD1;
                float crest : TEXCOORD2;
                float2 seaUV : TEXCOORD3;
                float wash : TEXCOORD4;
            };

            // Each train contributes height and both analytic slope components.
            float3 Swell(float2 p, float4 train, float phase)
            {
                float s, c;
                sincos(dot(train.xy,p) + lerp(train.z*_Time.y,phase,_Afloat),s,c);
                return train.w * float3(s + .18*(s*s-.5), train.xy*c*(1+.36*s));
            }

            Vertex Vert(float4 position : POSITION)
            {
                Vertex o;
                float3 p = position.xyz;
                o.seaUV = p.xz;
                float3 wave = Swell(p.xz,_Train0,_WavePhase.x) + Swell(p.xz,_Train1,_WavePhase.y)
                    + Swell(p.xz,_Train2,_WavePhase.z);
                wave *= lerp(1,_WaveScale.y,_Afloat);
                wave += lerp(1,_WaveScale.z,_Afloat) * (Swell(p.xz,_Train3,_WavePhase.w)
                    + Swell(p.xz,_Train4,_WaveScale.x));
                float2 coast = abs(p.xz+_FlightPosition.xz+float2(29,0))-float2(51,82);
                float shelf = (1-smoothstep(0,42,length(max(coast,0))))*(1-step(.999,_FlightPosition.w));
                shelf *= 1-_WorldVariant;
                float shoal = 1-shelf*(1-smoothstep(17,30,p.x+_FlightPosition.x));
                wave *= lerp(.29,1,shoal);
                p.y += wave.x - 1.52*shelf*_Afloat;
                float3 world = TransformObjectToWorld(p);
                float across;
                float wake = WakePressure(world,across);
                float pulse = sin(world.z*3.7+_Time.y*19+abs(across)*4);
                p.y += wake * (.17*pulse + .43*min(2,across*across)-.24);
                o.pos = TransformObjectToWorld(p);
                o.wash = wake*(1.24+.33*pulse);
                o.gradient = wave.yz + wake*float2(across*.33,pulse*.48);
                o.crest = wave.x - wave.y*.25 + (1-shoal)*.24;
                o.positionCS = TransformWorldToHClip(o.pos);
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                // Dissolve the finite near mesh into the analytic ocean well
                // before either the geometry boundary or the camera's far plane.
                float dist = distance(_WorldSpaceCameraPos,i.pos);
                float noise = frac(52.982*frac(dot(floor(i.positionCS.xy),float2(.06711,.00584))));
                float range = lerp(265,163,smoothstep(30,161,_FlightPosition.y));
                clip(1-smoothstep(.49*range,range,dist)-noise-.00001);
                float shell = HullDistance(i.pos);
                clip(shell);
                float2 p = i.seaUV + _WaveOffset.xy;
                float2 q = i.seaUV + _WaveOffset.zw;
                float2 drift = float2(.24,.015)*_Time.y - .062*_WindDrift.xz;
                float2 warp = SAMPLE_TEXTURE2D(_Micro,sampler_Micro,q*.031+drift*.055).rg - .5;
                float2 a = SAMPLE_TEXTURE2D(_Micro,sampler_Micro,p*.22 + drift*.30+warp*.17).rg - .5;
                float2 b = SAMPLE_TEXTURE2D(_Micro,sampler_Micro,
                    float2(.57*p.x+.32*p.y,.32*p.x-.57*p.y)+drift.yx*.51-warp*.11).rg-.5;
                float3 n = normalize(float3(-i.gradient.x,1,-i.gradient.y) +
                    float3(a.x+b.y,0,a.y+b.x)*lerp(.46,.89,WindStrength()));
                float3 v = TransformWorldToObjectDir(GetWorldSpaceNormalizeViewDir(i.pos));
                float3 r = reflect(-v,n);
                float fresnel = .05 + .95*pow(1-saturate(dot(n,v)),4);
                float3 sky = lerp(float3(.021,.051,.082),StormReflection(r,.4),smoothstep(-.18,.25,r.y));
                float3 deep = lerp(float3(.008,.024,.041),float3(.005,.066,.053),_WorldVariant);
                float3 water = lerp(deep,sky,fresnel);
                float turbulence = SAMPLE_TEXTURE2D(_Height,sampler_Height,(p+drift)*float2(.40,.25)+warp*.085).r;
                float froth = SAMPLE_TEXTURE2D(_Height,sampler_Height,(q.yx+drift.yx*2.4)*float2(.053,.28)).r;
                float foam = smoothstep(.48,.82,i.crest * lerp(1,.67,_Afloat) + (turbulence+froth-.86)*.84);
                float contact = (1-smoothstep(0,.51,shell))*(.52+turbulence*.42);
                foam = max(foam,smoothstep(.36,.95,i.wash+contact+turbulence*.41+froth*.20-.29));
                float downwind = saturate(dot(n.xz,TransformWorldToObjectDir(_Gust.xyz,false).xz)*.14);
                float mist = smoothstep(.22,.69,i.crest) * (.48 + turbulence) * (.73+downwind);
                water += lerp(float3(.048,.078,.10),float3(.028,.145,.122),_WorldVariant) * mist;
                water += foam * float3(.35,.46,.56) * (.30 + turbulence) * (1 + 1.45*_SheetFlash);
                // Looking up from under a crest gives transmitted light rather than white foam.
                float3 submerged = float3(.006,.052,.081)*(.37+.85*saturate(-dot(n,v))+.4*froth);
                water = lerp(submerged,water,smoothstep(-.07,.04,v.y));
                return half4(BlendDistanceFogColorFromEyeDepth(water,dist,unity_FogColor.rgb),1);
            }
            ENDHLSL
        }
    }
}

Shader "Heliopause/Flora"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "MarineSky.hlsl"
        float4 _TrunkWind, _BoughWind, _FloraDrift;
        float4 _FloraWind, _FloraUp, _FloraEast, _FloraNorth;
        float4 _JetMouth[8], _JetDirection[8];
        float _RainAmount;

        struct Bud
        {
            float3 pos : POSITION;
            float3 normal : NORMAL;
            half4 color : COLOR;
            float4 blade : TEXCOORD0; // midrib distance, length, tip flex, species range
            float4 joint : TEXCOORD1; // parent weight, fork weight, branch phase, species
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        // A smooth limit keeps the shoot responsive to gusts even in a gale.
        float3 Deflection(float3 wind)
        {
            return wind * rsqrt(1+dot(wind,wind));
        }

        float3 BentNormal(float3 n, float3 tilt)
        {
            float3 up = _FloraUp.xyz;
            n = TransformObjectToWorldNormal(n);
            return SafeNormalize(n+tilt*dot(n,up)-up*dot(n,tilt));
        }

        float3 Bend(Bud v, out float fade, out float hue, out float3 tilt)
        {
            float3 root = TransformObjectToWorld(float3(0,0,0));
            float3 p = TransformObjectToWorld(v.pos);
            float2 ground = float2(dot(root,_FloraEast.xyz) + _FloraEast.w,
                                   dot(root,_FloraNorth.xyz) + _FloraNorth.w);
            float2 phase = ground * (TWO_PI / 2048);
            hue = sin(dot(phase,float2(31,89))) * .11 + sin(dot(phase,float2(333,473))) * .07;
            // The field travels with accumulated air displacement. Integer tile
            // counts close the spatial wrap at 2048 m and the clock at 128 s.
            float2 parcel = (ground-_FloraDrift.xy)/2048;
            float clock = _FloraDrift.z;
            float4 bank = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
                float3(2*parcel,clock),0);
            float4 eddy = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
                float3(7*parcel,3*clock),0);
            float gust = .60+.79*bank.g+.26*(bank.r-.5);
            float stem = dot(phase,float2(173,131));
            float shoot = stem + TWO_PI*v.joint.z;
            float pulse = sin(shoot+TWO_PI*183*clock+2.8*eddy.g);
            float3 up = _FloraUp.xyz;
            float3 jet = 0;
            if (dot(p,p)<576)
            {
                // Downwash becomes radial outflow where each plume meets land.
                [unroll] for (int i=0;i<8;i++)
                {
                    float3 offset = p - _JetMouth[i].xyz;
                    float3 axis = _JetDirection[i].xyz;
                    float along = dot(offset,axis);
                    float3 radial = offset - axis*along;
                    float width = .50 + max(0,along)*.42;
                    float push = _JetMouth[i].w * smoothstep(0,.62,along) * (1-smoothstep(4,12,along));
                    push *= saturate(1-dot(radial,radial)/(width*width));
                    jet += push * (axis + 2*radial/width);
                }
                jet -= up*dot(up,jet);
            }

            // Parent and fork weights are inherited at each leaf attachment.
            // Keep the trunk response common to every vertex at a given height.
            float tree = 1-step(.5,v.joint.w);
            float grass = step(2.5,v.joint.w);
            float3 trunk = Deflection(_TrunkWind.xyz*(.038*gust)+.42*jet);
            float3 bough = Deflection(_BoughWind.xyz*(.051*(gust+.29*(eddy.g-.5)))+.79*jet);
            float3 twig = Deflection(_FloraWind.xyz*(.064*(gust+.38*(eddy.r-.5)))+jet);
            float3 trunkFlow = lerp(lerp(bough,twig,grass),trunk,tree);
            float lift = max(0,v.pos.y);
            float stiffness = lerp(.043,.0051,tree);
            float3 body = trunkFlow*(stiffness*lift*lift);
            float3 sway = bough + cross(up,bough)*(.19*pulse+.18*(bank.a-.5));
            body += sway*(v.joint.x*lerp(.061,.143,tree));
            body += (twig+cross(up,twig)*(.31*pulse))*(.081*v.joint.y);

            // Flutter follows the tip, leaving the petiole fixed to its shoot.
            // Water on a blade damps the fast motion and adds a little droop.
            float ripple = sin(shoot+TWO_PI*453*clock+dot(v.pos,float3(3,2,4))+3*eddy.a);
            float wet = _FloraDrift.w;
            float flutter = (.32*ripple+.25*pulse+.34*(eddy.g-.5))*(1-.41*wet);
            float3 leaf = (twig*(1+.27*flutter)+cross(up,twig)*flutter)*v.blade.z;
            float3 bend = body+leaf;
            bend -= up*(.27*dot(bend,bend)/max(.18,lift)+v.blade.z*.12*wet);
            tilt = body*(2/max(.35,lift))+leaf*lerp(1.7,3.1,grass);
            float scale = length(TransformObjectToWorldDir(float3(0,1,0),false));
            fade = 1-smoothstep(.75,1,distance(root,_WorldSpaceCameraPos)/v.blade.w);
            return p+bend*scale;
        }

        float Vein(float2 uv)
        {
            float u = abs(uv.x);
            return (uv.y-.17*u-.046*u*u)*13 + .071*sin(uv.y*62);
        }

        void Margin(float2 pixel, float3 uv, float leaf)
        {
            if (uv.z < 1)
                clip(uv.z - frac(52.982 * frac(dot(floor(pixel),float2(.06711,.00584)))) - .0001);
            // Notches follow the spaces between lateral veins in all passes.
            float phase = Vein(uv.xy);
            float serration = 1-smoothstep(.22,.49,abs(frac(phase)-.5));
            float lobes = .5 + .5*sin(uv.y*29 + uv.x*2);
            float depth = (.051+.26*lobes*lobes) * (1-saturate(fwidth(phase)*1.6));
            clip(1 - abs(uv.x)*leaf - depth*serration);
        }
        ENDHLSL

        Pass
        {
            Name "Leaf"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"

            #include "AerialPerspective.hlsl"
            #include "SurfaceBRDF.hlsl"

            struct Plant
            {
                float4 positionCS : SV_POSITION;
                float3 p : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 uv : TEXCOORD2;
                float3 local : TEXCOORD3;
                half4 tint : COLOR;
            };

            Plant Vert(Bud v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Plant o;
                float hue;
                float3 tilt;
                o.p = Bend(v,o.uv.z,hue,tilt);
                o.positionCS = TransformWorldToHClip(o.p);
                o.normal = BentNormal(v.normal,tilt);
                o.uv.xy = v.blade.xy;
                o.local = v.pos;
                o.tint = half4(SRGBToLinear(v.color.rgb) * (1+hue*half3(1.4,.5,-.4)),v.color.a);
                return o;
            }

            // Perturb in screen derivatives so the relief follows each twisted
            // blade and stem without storing a second basis on every vertex.
            float3 Relief(float3 p, float3 n, float height)
            {
                float3 dx = ddx(p), dy = ddy(p);
                float3 a = cross(dy,n), b = cross(n,dx);
                float area = dot(dx,a);
                float3 slope = (ddx(height)*a + ddy(height)*b) * sign(area) / max(abs(area),1e-10);
                return SafeNormalize(n - slope*rsqrt(1 + 3*dot(slope,slope)));
            }

            half4 Frag(Plant i, FRONT_FACE_TYPE front : FRONT_FACE_SEMANTIC) : SV_Target
            {
                Margin(i.positionCS.xy,i.uv,i.tint.a);
                float3 n = SafeNormalize(i.normal) * IS_FRONT_VFACE(front,1,-1);
                float3 v = GetWorldSpaceNormalizeViewDir(i.p);
                float3 albedo = i.tint.rgb;
                float leaf = i.tint.a;
                float relief;
                if (leaf > .5)
                {
                    float4 cells = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local*2.47);
                    float4 spots = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local*11.37+cells.ara*.072);
                    float u = abs(i.uv.x);
                    float vein = Vein(i.uv.xy) + cells.a*.087;
                    float spacing = fwidth(vein);
                    float ribs = (1-smoothstep(.013,.053+spacing,abs(frac(vein)-.5)))*(1-saturate(spacing*2));
                    float aa = fwidth(u);
                    float spine = (1-smoothstep(.01,.037+aa,u))*(1-saturate(aa*6));
                    float rim = smoothstep(.74,.99+aa,u);
                    float network = 1-smoothstep(.014,.054+fwidth(spots.b),spots.b);
                    float freckles = smoothstep(.56,.85,cells.g+.17*spots.r)*smoothstep(.5,.88,spots.a);
                    float marrow = .75*spine+.38*ribs+.19*network;
                    albedo *= .63 + .20*u + .4*cells.a + .25*spots.r;
                    albedo += (marrow+.42*rim)*(albedo+.051)*float3(.92,.99,.55);
                    albedo = lerp(albedo,float3(.29,.16,.05),.77*freckles);
                    relief = .00048*(marrow+cells.a*.73+spots.a*.21) + .0007*spine;
                }
                else
                {
                    float3 q = i.local*float3(3,.47,3);
                    float4 bark = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,q*.63);
                    float4 scales = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,q*1.28+bark.ara*.038);
                    float4 rough = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local*13.7);
                    float split = 1-smoothstep(.008,.105+fwidth(scales.b),scales.b);
                    float ridges = smoothstep(.19,.62,bark.g+.22*scales.a);
                    float lichen = smoothstep(.53,.75,bark.a*.61+rough.r*.24+scales.g*.18);
                    albedo *= (.49 + .68*ridges + .34*rough.a)*(.97-.57*split);
                    albedo += float3(.105,.119,.052)*lichen;
                    relief = .006*(ridges-.60*split+.54*scales.g+.21*rough.r);
                }
                n = Relief(i.p,n,relief);
                albedo *= 1-.16*_RainAmount;
                float sky = .68+.32*dot(n,_FloraUp.xyz);
                float3 color = albedo * GroundLight() * (.21+.40*sky) * float3(.76,.88,1);
                float wet = saturate(_RainAmount);
                float smoothness = lerp(.21,.47,leaf)+wet*lerp(.19,.115,leaf);
                DielectricSurface surface = Dielectric(n,v,smoothness,lerp(.039,.021,wet));
                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(screenUV,false);
                color *= ao.indirectAmbientOcclusion;
                float4 shadow = TransformWorldToShadowCoord(i.p,false);
                Light sun = GetMainLight(shadow,i.p,half4(1,1,1,1),true,false);
                color += SurfaceLight(sun,surface,n,v,albedo,leaf)*ao.directAmbientOcclusion;
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData = (InputData)0;
                    inputData.positionWS = i.p;
                    inputData.normalizedScreenSpaceUV = screenUV;
                    uint lightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light lamp = GetAdditionalLight(lightIndex,i.p,half4(1,1,1,1),true);
                        color += SurfaceLight(lamp,surface,n,v,albedo,leaf)*ao.directAmbientOcclusion;
                    LIGHT_LOOP_END
                #endif
                float d = distance(_WorldSpaceCameraPos,i.p);
                float3 lit = BlendDistanceFogColorFromEyeDepth(color,d*.71,unity_FogColor.rgb);
                float extinction = d*_MarineFog.w*.71;
                return half4(ExteriorAir(lit,i.p,d,1-exp(-min(36,extinction*extinction))),1);
            }
            ENDHLSL
        }

        HLSLINCLUDE
        struct Depth
        {
            float4 positionCS : SV_POSITION;
            float4 uv : TEXCOORD0;
            float3 normal : TEXCOORD1;
        };

        half4 DepthFrag(Depth i) : SV_Target
        {
            Margin(i.positionCS.xy,i.uv.xyz,i.uv.w);
            return i.positionCS.z;
        }

        Depth DepthVert(Bud v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            Depth o;
            float hue;
            float3 tilt;
            o.uv = float4(v.blade.xy,0,v.color.a);
            o.positionCS = TransformWorldToHClip(Bend(v,o.uv.z,hue,tilt));
            o.normal = BentNormal(v.normal,tilt);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ShadowVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection, _LightPosition;

            Depth ShadowVert(Bud v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Depth o;
                float hue;
                float3 tilt;
                o.uv = float4(v.blade.xy,0,v.color.a);
                float3 p = Bend(v,o.uv.z,hue,tilt);
                float3 n = BentNormal(v.normal,tilt);
                o.normal = n;
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDir = normalize(_LightPosition-p);
                #else
                    float3 lightDir = _LightDirection;
                #endif
                if (dot(n,lightDir)<0) n = -n;
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p,n,lightDir)));
                return o;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            ENDHLSL
        }

        // The desktop renderer requests a depth and normals prepass for SSAO.
        // Use the same deformed vertices and leaf margins as the colour pass.
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthVert
            #pragma fragment NormalFrag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

            half4 NormalFrag(Depth i, FRONT_FACE_TYPE front : FRONT_FACE_SEMANTIC) : SV_Target
            {
                Margin(i.positionCS.xy,i.uv.xyz,i.uv.w);
                float3 n = SafeNormalize(i.normal) * IS_FRONT_VFACE(front,1,-1);
                return half4(PackNormalWSToTexture(n),0);
            }
            ENDHLSL
        }
    }
}

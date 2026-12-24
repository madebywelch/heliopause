Shader "Heliopause/Flora"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        float4 _FloraWind, _FloraUp, _FloraEast, _FloraNorth;
        float4 _JetMouth[6], _JetDirection[6];
        float _RainAmount;

        struct Bud
        {
            float3 pos : POSITION;
            float3 normal : NORMAL;
            half4 color : COLOR;
            float4 blade : TEXCOORD0; // midrib distance, length, tip flex, species range
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        // Reconstruct the stationary ground coordinate from the moving hull
        // frame. All phase frequencies wrap exactly with the 2048 m offsets.
        float3 Bend(Bud v, out float fade, out float hue)
        {
            float3 root = TransformObjectToWorld(float3(0,0,0));
            float3 p = TransformObjectToWorld(v.pos);
            float2 ground = float2(dot(root,_FloraEast.xyz) + _FloraEast.w,
                                   dot(root,_FloraNorth.xyz) + _FloraNorth.w);
            float2 phase = ground * (TWO_PI / 2048);
            float wave = sin(dot(phase,float2(97,61)) - _Time.y*1.86);
            float gust = sin(dot(phase,float2(41,-83)) + _Time.y*2.31);
            hue = sin(dot(phase,float2(31,89))) * .11 + sin(dot(phase,float2(333,473))) * .07;
            float flap = sin(dot(phase,float2(227,151)) + dot(v.pos,float3(5,2,4)) + _Time.y*8);
            float3 flow = _FloraWind.xyz * (.030 + .008*wave + .007*gust);
            if (dot(p,p)<576)
            {
                // Downwash becomes radial outflow where each plume meets land.
                [unroll] for (int i=0;i<6;i++)
                {
                    float3 offset = p - _JetMouth[i].xyz;
                    float3 axis = _JetDirection[i].xyz;
                    float along = dot(offset,axis);
                    float3 radial = offset - axis*along;
                    float width = .50 + max(0,along)*.42;
                    float push = _JetMouth[i].w * smoothstep(0,.62,along) * (1-smoothstep(4,12,along));
                    push *= saturate(1-dot(radial,radial)/(width*width));
                    flow += push * (axis + 2*radial/width);
                }
            }
            float3 up = _FloraUp.xyz;
            flow -= up*dot(up,flow);
            flow *= rsqrt(max(1,dot(flow,flow)));
            float stiffness = v.blade.w>200 ? .0052 : .054;
            float lift = max(0,v.pos.y);
            float bend = stiffness*lift*lift + v.blade.z*(1+.29*flap);
            float scale = length(TransformObjectToWorldDir(float3(0,1,0),false));
            p += (flow - up*(.32*dot(flow,flow))) * (bend*scale);
            fade = 1-smoothstep(.75,1,distance(root,_WorldSpaceCameraPos)/v.blade.w);
            return p;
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
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "MarineSky.hlsl"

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
                o.p = Bend(v,o.uv.z,hue);
                o.positionCS = TransformWorldToHClip(o.p);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.uv.xy = v.blade.xy;
                o.local = v.pos;
                o.tint = half4(SRGBToLinear(v.color.rgb) * (1+hue*half3(1.4,.5,-.4)),v.color.a);
                return o;
            }

            float3 LightLeaf(Light l, float3 n, float3 view, float3 albedo, float leaf)
            {
                float nl = dot(n,l.direction);
                float transmission = saturate(-nl) * leaf;
                float forward = saturate(dot(-view,l.direction));
                float3 diffuse = albedo * (saturate(nl) + transmission*(.58+.46*pow(forward,4))*float3(1,.91,.65));
                float3 h = SafeNormalize(view+l.direction);
                float wax = pow(saturate(dot(n,h)),42+98*_RainAmount) * (.032+.078*leaf+.24*_RainAmount);
                return l.color*l.distanceAttenuation*l.shadowAttenuation*(diffuse+wax*saturate(nl*6));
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
                float4 shadow = TransformWorldToShadowCoord(i.p,false);
                Light sun = GetMainLight(shadow,i.p,half4(1,1,1,1),true,false);
                color += LightLeaf(sun,n,v,albedo,leaf);
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData = (InputData)0;
                    inputData.positionWS = i.p;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                    uint lightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        color += LightLeaf(GetAdditionalLight(lightIndex,i.p),n,v,albedo,leaf);
                    LIGHT_LOOP_END
                #endif
                float d = distance(_WorldSpaceCameraPos,i.p);
                return half4(BlendDistanceFogColorFromEyeDepth(color,d*.71,unity_FogColor.rgb),1);
            }
            ENDHLSL
        }

        HLSLINCLUDE
        struct Depth
        {
            float4 positionCS : SV_POSITION;
            float4 uv : TEXCOORD0;
        };

        half4 DepthFrag(Depth i) : SV_Target
        {
            Margin(i.positionCS.xy,i.uv.xyz,i.uv.w);
            return 0;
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
                o.uv = float4(v.blade.xy,0,v.color.a);
                float3 p = Bend(v,o.uv.z,hue);
                float3 n = TransformObjectToWorldNormal(v.normal);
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

            Depth DepthVert(Bud v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Depth o;
                float hue;
                o.uv = float4(v.blade.xy,0,v.color.a);
                o.positionCS = TransformWorldToHClip(Bend(v,o.uv.z,hue));
                return o;
            }
            ENDHLSL
        }
    }
}

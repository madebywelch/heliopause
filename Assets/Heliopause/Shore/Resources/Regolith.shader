Shader "Heliopause/Regolith"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        struct Shard
        {
            float3 position : POSITION;
            float3 normal : NORMAL;
            half4 color : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Fragment
        {
            float4 positionCS : SV_POSITION;
            float3 p : TEXCOORD0;
            float3 normal : TEXCOORD1;
            float4 local : TEXCOORD2;
            float3 mineral : TEXCOORD3;
        };

        Fragment Vert(Shard v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            Fragment o;
            o.p=TransformObjectToWorld(v.position);
            o.normal=TransformObjectToWorldNormal(v.normal);
            o.positionCS=TransformWorldToHClip(o.p);
            float size=length(TransformObjectToWorldDir(float3(1,0,0),false));
            o.local=float4(v.position*size,size);
            float3 centre=TransformObjectToWorld(float3(0,0,0));
            o.mineral=float3(v.color.rg,smoothstep(6200,7200,length(centre)*min(1,60/size)));
            return o;
        }

        void Fade(Fragment i)
        {
            if(i.mineral.z>0)
                clip(InterleavedGradientNoise(i.positionCS.xy,0)-i.mineral.z-.0001);
        }

        half4 Depth(Fragment i) : SV_Target
        {
            Fade(i);
            return i.positionCS.z;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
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
            #include "../../Shaders/SurfaceBRDF.hlsl"

            float _AirlessBelow; // One over a world without air

            // Continuous, solid-space noise. The material follows the fragment
            // as it tumbles, with no projected UV seams at the poles.
            float4 Cell(float4 n)
            {
                float4 p=frac(n*.1031);
                p*=p+33.33;
                return frac(p*(p+p));
            }

            float Field(float3 p)
            {
                float3 w=frac(p);
                w=w*w*(3-2*w);
                float n=dot(floor(p),float3(1,137,1571));
                float4 a=n+float4(0,1,137,138);
                float4 v=lerp(Cell(a),Cell(a+1571),w.z);
                return lerp(lerp(v.x,v.y,w.x),lerp(v.z,v.w,w.x),w.y);
            }

            float3 Relief(float3 dx,float3 dy,float3 n,float h)
            {
                float3 u=cross(dy,n), v=cross(n,dx);
                float det=dot(dx,u);
                float3 slope=(ddx(h)*u+ddy(h)*v)*sign(det)/max(1e-10,abs(det));
                return SafeNormalize(n-slope*rsqrt(1+1.6*dot(slope,slope)));
            }

            // Bowls of old blows on the great rocks, in metres of their own.
            float Pocks(float3 p,float cell,float footprint)
            {
                float seen=1-smoothstep(.06,.25,footprint/cell);
                [branch] if(seen<=0) return 0;
                float3 q=p/cell, corner=floor(q-.5);
                float depth=0;
                [loop] for(int k=0;k<8;++k)
                {
                    float3 at=corner+float3(k&1,k>>1&1,k>>2);
                    float4 h=Cell(dot(at,float3(1,137,1571))+float4(0,41,83,127));
                    float r=.12+.30*h.w*h.w;
                    float a=length(q-at-.5-.5*(h.xyz-.5))/r;
                    depth+=r*(.12*(1-smoothstep(.75,1.35,a))*step(1,a)-.34*max(0,1-a*a))*step(.35,frac(h.w*17));
                }
                return depth*cell*seen;
            }

            half4 Frag(Fragment i) : SV_Target
            {
                Fade(i);
                float3 dx=ddx(i.p), dy=ddy(i.p);
                float3 n=SafeNormalize(i.normal);
                float3 face=SafeNormalize(cross(dx,dy));
                n=SafeNormalize(n+.27*face*sign(dot(n,face)));
                float3 view=SafeNormalize(_WorldSpaceCameraPos-i.p);
                float seed=frac(i.mineral.y+.614*i.local.w);
                float scale=rsqrt(max(1,i.local.w*.16));
                float3 p=i.local.xyz*scale+seed*27;
                float footprint=max(length(dx),length(dy))*scale;
                float mineral=Field(.49*p);
                float slab=Field(1.67*p.yzx+1.37*mineral);
                float strata=dot(p,float3(.37,1.21,-.6))+.77*slab+.92*mineral;
                float fracture=abs(frac(strata*.47)-.5);
                float crack=(1-smoothstep(.006,.062,fracture))*(1-smoothstep(.05,.48,footprint));
                float chip=abs(Field(5.73*p.zxy+.63*slab)-.43);
                float grit=Field(26.9*p+2*chip)-.5;
                float dust=Field(109*p.yzx)-.5;
                float a=1-smoothstep(.016,.22,footprint);
                float b=1-smoothstep(.004,.05,footprint);
                float c=1-smoothstep(.001,.012,footprint);
                float height=.23*mineral+.14*slab-.047*crack+.061*a*chip+.015*b*grit+.0035*c*dust;
                // Lines a hair wide on a boulder would be trenches on a mountain.
                float great=smoothstep(55,120,i.local.w);
                crack*=1-.85*great;
                float raw=max(length(dx),length(dy));
                [branch] if(great>0)
                    height+=great*scale*(Pocks(i.local.xyz,46,raw)+Pocks(i.local.yzx+7,15,raw)+Pocks(i.local.zxy+3,4.2,raw));
                n=Relief(dx,dy,n,height/scale);

                // Fractured silicate, bright grains near exposed edges and
                // fine carbonaceous dust collected at the seams.
                float cavity=saturate((i.mineral.x-.52)*1.8+.32*slab);
                float vein=smoothstep(.71,.82,mineral+.16*slab);
                float3 albedo=lerp(float3(.047,.057,.074),float3(.165,.176,.19),slab);
                albedo*=lerp(float3(.84,.93,1.07),float3(1.14,1.02,.86),seed);
                albedo*=.61+.58*mineral+.36*vein+.57*a*chip+.52*b*grit+.27*c*dust;
                albedo*=(1-.76*crack)*(.57+.43*cavity);
                DielectricSurface surface=Dielectric(n,view,.22+.18*vein,.042);
                float4 shadow=TransformWorldToShadowCoord(i.p,false);
                Light sun=GetMainLight(shadow,i.p,half4(1,1,1,1),true,false);
                AmbientOcclusionFactor ao=GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS),false);
                float3 color=SurfaceLight(sun,surface,n,view,albedo,0)*ao.directAmbientOcclusion;
                color+=albedo*float3(.017,.028,.052)*(.38+.62*cavity)*ao.indirectAmbientOcclusion;
                // Close over a moon its sunlit ground lights the underside.
                color+=albedo*_AirlessBelow*max(0,SampleSH(n))*(.38+.62*cavity)*ao.indirectAmbientOcclusion;
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData=(InputData)0;
                    inputData.positionWS=i.p;
                    inputData.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.positionCS);
                    uint lightCount=GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light lamp=GetAdditionalLight(lightIndex,i.p,half4(1,1,1,1),true);
                        color+=SurfaceLight(lamp,surface,n,view,albedo,0)*ao.directAmbientOcclusion;
                    LIGHT_LOOP_END
                #endif
                return half4(color,1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Shadow
            #pragma fragment Depth
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection, _LightPosition;

            Fragment Shadow(Shard v)
            {
                Fragment o=Vert(v);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDir=normalize(_LightPosition-o.p);
                #else
                    float3 lightDir=_LightDirection;
                #endif
                o.positionCS=ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.p,o.normal,lightDir)));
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
            #pragma vertex Vert
            #pragma fragment Depth
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment NormalFrag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

            half4 NormalFrag(Fragment i) : SV_Target
            {
                Fade(i);
                return half4(PackNormalWSToTexture(SafeNormalize(i.normal)),0);
            }
            ENDHLSL
        }
    }
}

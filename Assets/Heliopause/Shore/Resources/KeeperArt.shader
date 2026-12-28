Shader "Heliopause/Hearthkeeper"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        // The back of a comb of hair is seen at a grazing angle.
        Cull Off
        HLSLINCLUDE
        #define FOG_EXP2 1
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4x4 _KeeperBones[22];
            float4 _KeeperLamp; // Nightlamp output, height above feet
            float4 _KeeperCoat; // colour, frost, in a lamp beam, blink
        CBUFFER_END

        struct Skin
        {
            float3 p : POSITION;
            float3 n : NORMAL;
            float4 joints : TEXCOORD0;
            float4 pigment : COLOR;
        };
        struct Surface
        {
            float4 positionCS : SV_POSITION;
            float3 p : TEXCOORD0;
            float3 n : TEXCOORD1;
            float3 part : TEXCOORD2;
            float3 pigment : TEXCOORD3;
        };
        Surface Pose(Skin v)
        {
            Surface o;
            int index=(int)v.joints.x;
            float4x4 frame=lerp(_KeeperBones[index],_KeeperBones[min(index+1,21)],frac(v.joints.x));
            if(v.joints.y==2) v.p.y=lerp(v.p.y,.013,_KeeperCoat.w);
            float3 p=mul(frame,float4(v.p*1000,1)).xyz*.001;
            p.y=max(.001,p.y);
            o.p=TransformObjectToWorld(p);
            o.positionCS=TransformWorldToHClip(o.p);
            o.n=TransformObjectToWorldNormal(mul((float3x3)frame,v.n));
            o.part=v.joints.yzw;
            o.pigment=v.pigment.rgb;
            return o;
        }

        // Each lock splits into fine hairs at the ends. Let the gaps fill when
        // subpixel, so the coat stays solid in shadows and on distant animals.
        float Strand(Surface i)
        {
            if(i.part.x<.5 || i.part.x>1.5) return .5;
            float s=i.part.y*9;
            float fine=saturate(fwidth(s)*1.45-.25);
            float tone=frac(floor(s)*.618+.31);
            clip(min(.68+.32*tone-i.part.z,1.32-.81*i.part.z-abs(2*frac(s)-1))+fine);
            return lerp(tone,.5,fine);
        }

        half4 Depth(Surface i) : SV_Target { Strand(i); return i.positionCS.z; }
        ENDHLSL

        Pass
        {
            Name "Coat"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Pose
            #pragma fragment Shade
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "../../Shaders/MarineSky.hlsl"
            #include "../../Shaders/AerialPerspective.hlsl"
            #include "../HideLight.hlsl"

            // Fibres on the undercoat stay attached to the straightened skin,
            // even as a wrist folds back. Wider clumps survive at arm's length.
            float Fibre(float2 p)
            {
                float grain=p.y+sin(p.x*7+p.y*.27)*.74+.24*sin(p.x*17+p.y*1.14);
                float visible=1-smoothstep(.15,.86,fwidth(grain));
                return .5*visible*sin(grain*6.2832);
            }

            // Each quarter of the ring carries about .02 m² of emitting
            // gills. Integrate it as one soft source and limit its apparent
            // solid angle up close. The outside world supplies the glow.
            float3 Pores(Surface i,float3 tint,float3 n,float3 view,bool wet)
            {
                float3 light=0;
                float3 mirror=reflect(-view,n);
                float2 outward=float2(.20,0);
                [unroll] for(int k=0;k<4;k++)
                {
                    float3 cap=float3(outward.x,_KeeperLamp.y,outward.y);
                    float3 ray=TransformObjectToWorld(cap)-i.p;
                    float r2=max(dot(ray,ray),.0001);
                    float3 dir=ray*rsqrt(r2);
                    float area=.02/(.02+PI*r2);
                    float3 reflected=tint*saturate((dot(dir,n)+.21)/1.21);
                    if(wet) reflected+=.32*pow(saturate(dot(mirror,dir)),13);
                    light+=reflected*area;
                    outward=float2(-outward.y,outward.x);
                }
                return light*float3(.07,1,.58)*(.92*_KeeperLamp.x);
            }

            half4 Shade(Surface i) : SV_Target
            {
                float3 n=SafeNormalize(i.n),v=GetWorldSpaceNormalizeViewDir(i.p);
                float3 up=TransformObjectToWorldDir(float3(0,1,0));
                float3 tint=i.pigment;
                bool fur=i.part.x<1.5,eye=i.part.x>1.5 && i.part.x<2.5;
                bool wet=eye || (i.part.x>2.5 && i.part.x<3.5);
                float strand=Strand(i);
                if(fur)
                {
                    tint*=lerp(float3(.79,.81,.90),float3(1.34,1.24,1.07),_KeeperCoat.x);
                    // Underfur follows the spine. Filter its grain at distance.
                    if(i.part.x<.5)
                    {
                        float2 brush=i.part.yz;
                        strand+=.23*Fibre(brush*float2(2,57))+.51*Fibre(brush*float2(4,161))
                            +.58*Fibre(brush*float2(7,331));
                    }
                    tint*=.91+.36*strand;
                    float frost=_KeeperCoat.y*smoothstep(.26,.92,dot(n,up));
                    tint=lerp(tint,float3(.62,.67,.72),frost*(.12+.58*strand*strand));
                }
                if(eye) tint+=float3(.18,.052,.007)*_KeeperCoat.z*pow(saturate(dot(n,v)),5);
                float smoothness=eye?.94:wet?.73:fur?.23:.37;
                HideSurface skin=PrepareHide(tint,n,v,smoothness,wet?.032:.023,fur?.19:.05,fur?1:0);
                float2 uv=GetNormalizedScreenSpaceUV(i.positionCS);
                AmbientOcclusionFactor ao=GetScreenSpaceAmbientOcclusion(uv,false);
                float3 bounce=GroundBounce(up);
                float3 color=tint*HideAmbient(n,up,bounce);
                float graze=Pow4(1-skin.nv);
                if(fur)
                {
                    // Guard hairs scatter skylight forward. This softens the
                    // transition from dark roots to the finer flank silhouette.
                    float spread=1-skin.nv;
                    color+=tint*GroundLight()*(.14+.44*spread*spread);
                }
                else if(wet) color+=HideMirror(reflect(-v,n),skin.roughness,bounce)*(.032+.94*graze);
                color*=ao.indirectAmbientOcclusion;
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.p,false),i.p,half4(1,1,1,1),true,false);
                color+=HideLight(sun,skin,n,v)*ao.directAmbientOcclusion;
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData=(InputData)0;
                    inputData.positionWS=i.p;
                    inputData.normalizedScreenSpaceUV=uv;
                    uint count=GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(count)
                        Light lamp=GetAdditionalLight(lightIndex,i.p,half4(1,1,1,1),true);
                        color+=HideLight(lamp,skin,n,v)*ao.directAmbientOcclusion;
                    LIGHT_LOOP_END
                #endif
                if(_KeeperLamp.x>0) color+=Pores(i,tint,n,v,wet);
                if(_MarineFog.w<=0) return half4(color,1);
                float d=distance(_WorldSpaceCameraPos,i.p);
                float3 lit=BlendDistanceFogColorFromEyeDepth(color,d*.71,unity_FogColor.rgb);
                float extinction=d*_MarineFog.w*.71;
                return half4(ExteriorAir(lit,i.p,d,1-exp(-min(36,extinction*extinction))),1);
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
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection,_LightPosition;
            Surface Shadow(Skin v)
            {
                Surface o=Pose(v);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDir=SafeNormalize(_LightPosition-o.p);
                #else
                    float3 lightDir=_LightDirection;
                #endif
                o.positionCS=ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.p,o.n,lightDir)));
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
            #pragma vertex Pose
            #pragma fragment Depth
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Pose
            #pragma fragment Normals
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 Normals(Surface i) : SV_Target { Strand(i); return half4(PackNormalWSToTexture(SafeNormalize(i.n)),0); }
            ENDHLSL
        }
    }
}

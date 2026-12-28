Shader "Heliopause/Hearth"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off
        HLSLINCLUDE
        #define FOG_EXP2 1
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _ThroatA,_ThroatB,_ThroatC;
            float4 _GateA,_GateB,_Wound;
            float4 _HearthState; // snow, glow, heat remaining, has chimneys
        CBUFFER_END
        struct Straw
        {
            float3 p : POSITION;
            float3 n : NORMAL;
            float2 part : TEXCOORD0;
            half4 hue : COLOR;
        };
        struct Heap
        {
            float4 positionCS : SV_POSITION;
            float3 p : TEXCOORD0;
            float3 n : TEXCOORD1;
            float3 local : TEXCOORD2;
            float2 part : TEXCOORD3;
            half4 hue : COLOR;
        };

        Heap Lay(Straw v)
        {
            Heap o;
            // Packed plugs withdraw under the lip in trail order.
            if(v.part.x>=4 && v.part.x<12)
            {
                int k=(int)v.part.x-4;
                float seal=k<4?_GateA[k&3]:_GateB[k&3];
                v.p.y-=.40*(1-saturate(seal));
            }
            o.p=TransformObjectToWorld(v.p);
            o.positionCS=TransformWorldToHClip(o.p);
            o.n=TransformObjectToWorldNormal(v.n);
            o.local=v.p;
            o.part=v.part;
            o.hue=v.hue;
            return o;
        }

        float StrawSeed(float2 p)
        {
            float3 a=frac(p.xyx*float3(.1031,.11369,.13787));
            a+=dot(a,a.yzx+19.19);
            return frac((a.x+a.y)*a.z);
        }

        float Grain(float2 p)
        {
            float2 i=floor(p),f=frac(p);
            f=f*f*(3-2*f);
            return lerp(lerp(StrawSeed(i),StrawSeed(i+float2(1,0)),f.x),
                lerp(StrawSeed(i+float2(0,1)),StrawSeed(i+1),f.x),f.y);
        }

        float Vent(float2 p)
        {
            float2 a=p-_ThroatA.xz,b=p-_ThroatB.xz,c=p-_ThroatC.xz;
            return _HearthState.w>0?sqrt(min(dot(a,a),min(dot(b,b),dot(c,c)))):100;
        }

        // Shadows and depth share the cutouts. Anchor the edges of the trail
        // to the peat so scattered crumbs do not crawl with the camera.
        float Openings(Heap i)
        {
            float vent=Vent(i.local.xz);
            if(i.part.x<.5) clip(vent-.282);
            // Split the exposed tips into unequal fibres. Each cut starts
            // at the free end, so no fragment hangs above a detached root.
            if(i.part.x<-.5 || i.part.x>14.5)
            {
                float reach=i.part.x<0?-1-i.part.x:i.part.x-15;
                float strand=i.part.y*175;
                float resolved=saturate(1.5-2*fwidth(strand));
                float length=.035+.27*StrawSeed(float2(floor(strand),0));
                clip(lerp(.6,length,resolved)-reach);
            }
            else if(i.part.x>13.5) clip(i.part.y-.025-.19*Grain(i.local.xz*14));
            else if(i.part.x>12.5)
            {
                float patch=.51*Grain(i.local.xz*1.7)+.27*Grain(i.local.xz*5.1)+.22*StrawSeed(floor(i.local.xz*45));
                clip(i.part.y-.034-patch);
            }
            else if(i.part.x>11.5)
            {
                float edge=.72*Grain(i.local.xz*51)+.28*StrawSeed(floor(i.local.xz*160));
                clip(i.part.y-edge);
            }
            return vent;
        }

        half4 Depth(Heap i) : SV_Target { Openings(i); return i.positionCS.z; }
        ENDHLSL
        Pass
        {
            Name "Thatch"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Lay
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

            float _RainAmount;

            // Each cut end has its own grain in metres. The compacted layer
            // beneath it uses broken fibres without a singularity at the crown.
            float StrawGrain(float3 p,float2 part,float range)
            {
                bool blade=part.x<-.5 || part.x>14.5;
                float2 q=blade?float2(part.y*276,abs(part.x)*22):
                    float2(p.x+.21*p.y,p.z-.33*p.y)*float2(174,147);
                q+=float2(1.7,-2.6)*Grain(p.xz*17+p.y*4);
                float fade=(1-smoothstep(4,16,range))*(1-smoothstep(.35,2.5,length(fwidth(q))));
                return lerp(.5,Grain(q),fade);
            }

            half4 Shade(Heap i) : SV_Target
            {
                float vent=Openings(i);
                float d=distance(_WorldSpaceCameraPos,i.p);
                float3 up=TransformObjectToWorldDir(float3(0,1,0));
                float3 n=SafeNormalize(i.n);
                bool roof=i.part.x<.5,collar=i.part.x>.5 && i.part.x<1.5;
                bool cap=i.part.x>1.5 && i.part.x<2.5;
                bool gate=i.part.x>3.5 && i.part.x<11.5;
                float warmth=saturate(_HearthState.z);
                float melt=(1-smoothstep(.35,.77,vent))*warmth;
                float wet=saturate(_RainAmount+melt+(collar?.42:0));
                float crumbs=Grain(i.local.xz*29+i.local.y*17);
                float dusting=(roof || gate || i.part.x>11.5)?smoothstep(.04,.66,dot(n,up)+crumbs*.35):0;
                float snow=saturate(_HearthState.x*dusting*(1-melt));
                float straw=roof || i.part.x>12.5?StrawGrain(i.local,i.part,d):.5;
                float grain=lerp(.5,crumbs,1-smoothstep(8,22,d));
                float rise=(.009*grain+.003*straw)*(1-.87*snow)*(cap?.08:1);
                // On a cap alpha spans the fan, and part.y follows its skin
                // from the crown round the curled lip to the underside.
                float veins=0,dew=0;
                if(cap && d<3)
                {
                    float2 fan=float2(i.hue.a,i.part.y);
                    float2 pore=fan*float2(83,73)+i.local.xz*34;
                    float fine=(1-smoothstep(.6,1.8,length(fwidth(pore))))*(1-smoothstep(1,3,d));
                    dew=(Grain(pore)-.5)*fine;
                    float angle=(fan.x-.5)*(139+14*sin(fan.y*4))+3*Grain(6*fan+i.local.xz)+.7*dew;
                    veins=pow(saturate(.5+.5*sin(angle)),4)*fine;
                    rise+=.00018*dew+veins*lerp(.00004,.00038,smoothstep(.39,.62,fan.y));
                }
                float3 dx=ddx(i.p),dy=ddy(i.p);
                float3 u=cross(dy,n),v=cross(n,dx);
                float det=dot(dx,u);
                n=SafeNormalize(n-(ddx(rise)*u+ddy(rise)*v)*sign(det)/max(1e-9,abs(det)));

                float3 albedo=i.hue.rgb*(.52+.44*grain+.52*straw)*lerp(1,.57,wet);
                if(cap) albedo*=1+.29*dew-.07*veins;
                if(i.part.x>12.5)
                    albedo*=.36+.68*Grain(i.local.xz*2.13)+.48*Grain(i.local.xz*.86);
                albedo=lerp(albedo,float3(.72,.78,.83)*(.93+.14*grain),snow);
                if(roof && _Wound.w>0)
                {
                    float wound=distance(i.local,_Wound.xyz)/_Wound.w+.26*crumbs;
                    albedo=lerp(float3(.014,.007,.005),albedo,smoothstep(.65,1.12,wound));
                }
                float open=collar?lerp(1,.24,i.part.y):cap?.82:1;
                float3 view=GetWorldSpaceNormalizeViewDir(i.p);
                float2 uv=GetNormalizedScreenSpaceUV(i.positionCS);
                AmbientOcclusionFactor ao=GetScreenSpaceAmbientOcclusion(uv,false);
                float smoothness=lerp(.14,collar?.48:.52,wet)*(1-.56*snow);
                if(cap) smoothness+=wet*(.19+.13*dew);
                HideSurface skin=PrepareHide(albedo,n,view,smoothness,.025,cap?.23:.04,0);
                float3 color=albedo*HideAmbient(n,up,GroundBounce(up))*open*ao.indirectAmbientOcclusion;
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.p,false),i.p,half4(1,1,1,1),true,false);
                color+=HideLight(sun,skin,n,view)*open*ao.directAmbientOcclusion;
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData=(InputData)0;
                    inputData.positionWS=i.p;
                    inputData.normalizedScreenSpaceUV=uv;
                    uint count=GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(count)
                        Light lamp=GetAdditionalLight(lightIndex,i.p,half4(1,1,1,1),true);
                        color+=HideLight(lamp,skin,n,view)*open*ao.directAmbientOcclusion;
                    LIGHT_LOOP_END
                #endif
                // Luminous pore tissue lights the wet inner wall and, more
                // weakly, the straw and snow immediately around each vent.
                float pores=Grain(i.local.xz*10+i.local.y*6);
                float shine=cap?lerp(.16,1.21,smoothstep(.05,.72,i.part.y)):collar?(.018+.16*smoothstep(.12,.76,i.part.y))*(.41+1.2*pores):
                    roof?.044*exp2(-6*max(0,vent-.32))*(.33+.88*grain):0;
                if(cap)
                {
                    float margin=1-smoothstep(0,.13,abs(i.part.y-.39));
                    shine*=max(.1,1+.34*dew-(.12+.27*i.part.y)*veins+.33*margin);
                    color+=albedo*GroundLight()*open*.23*(1-.69*i.part.y);
                    color+=HideMirror(reflect(-view,n),skin.roughness,GroundBounce(up))*
                        (.025+.46*Pow4(saturate(1-skin.nv)))*wet*open;
                }
                color+=float3(.07,1,.58)*(.92*shine*_HearthState.y*warmth);
                if(_MarineFog.w<=0) return half4(color,1);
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
            Heap Shadow(Straw v)
            {
                Heap o=Lay(v);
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
            #pragma vertex Lay
            #pragma fragment Depth
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Lay
            #pragma fragment Normals
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 Normals(Heap i) : SV_Target { Openings(i); return half4(PackNormalWSToTexture(SafeNormalize(i.n)),0); }
            ENDHLSL
        }
    }
}

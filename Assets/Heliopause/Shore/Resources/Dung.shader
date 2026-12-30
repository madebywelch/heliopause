Shader "Heliopause/Dung"
{
    // Dung of grazers, from DungForm.cs. Short fibre lies matted in it at two sizes.
    // Fresh it is dull and damp, the sun dries a pale crust from the top down, and
    // rain takes the fine part first and leaves the stalks.
    Properties
    {
        _BaseColor ("Colour in the drawing of the pack, not used here", Color) = (1,1,1,1)
        _Metallic ("The same", Float) = 0
        _Smoothness ("The same", Float) = 0
        _State ("Dry, washed out, rain falling now, 1 where it lies on the ground", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off
        HLSLINCLUDE
        #pragma target 4.5
        #define FOG_EXP2 1
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor, _State;
            float _Metallic, _Smoothness;
        CBUFFER_END
        struct Corner { float3 p : POSITION; float3 n : NORMAL; half4 part : COLOR; };
        struct Matted { float4 positionCS : SV_POSITION; float3 p : TEXCOORD0; float3 n : TEXCOORD1; float3 local : TEXCOORD2; float3 rest : TEXCOORD3; float2 part : TEXCOORD4; };

        Matted Lay(Corner v)
        {
            Matted o;
            o.p=TransformObjectToWorld(v.p);
            o.n=TransformObjectToWorldNormal(v.n);
            o.positionCS=TransformWorldToHClip(o.p);
            o.local=v.p;
            o.rest=v.n;
            o.part=v.part.rg;
            return o;
        }

        float2 Hash(float2 p) { p=frac(p*float2(.1031,.1030)); p+=dot(p,p.yx+33.33); return frac((p.xx+p.yy)*p.yx); }
        float Grain(float3 p)
        {
            float2 q=p.xz+p.y*float2(.7,-.6), i=floor(q), f=frac(q);
            f=f*f*(3-2*f);
            return lerp(lerp(Hash(i).x,Hash(i+float2(1,0)).x,f.x),lerp(Hash(i+float2(0,1)).x,Hash(i+1).x,f.x),f.y);
        }
        // The rim runs out in crumbs, and rain eats holes from there inwards.
        void Crumble(Matted i)
        {
            if(_State.w<=0) return;
            float low=1-smoothstep(-.004,.007,i.local.y);
            clip(.5*Grain(i.local*420)+.5*Grain(i.local*130+7)-.62*low-_State.y*(.45+.3*low));
        }

        // Bits of stalk strewn over the plane, each at its own angle. Slope, then how
        // much stalk, then its shade.
        float4 Strew(float2 p,float pitch)
        {
            float2 cell=floor(p/pitch);
            float4 best=float4(0,0,0,.5);
            [unroll] for(int y=-1;y<=1;y++)
            [unroll] for(int x=-1;x<=1;x++)
            {
                float2 c=cell+float2(x,y), a=Hash(c+3.7), b=Hash(c+61.3);
                float2 d=p/pitch-c-.15-.7*a, way;
                sincos(6.2832*b.x,way.y,way.x);
                float along=dot(d,way), across=dot(d,float2(-way.y,way.x))+.25*along*along*(b.y-.5);
                float wide=lerp(.07,.16,a.y)*(1-smoothstep(.35,.85,abs(along)/lerp(.55,1,b.y)));
                float rise=1-abs(across)/max(1e-3,wide);
                if(rise>best.z) best=float4(-sign(across)*float2(-way.y,way.x),rise,b.y);
            }
            return best;
        }
        ENDHLSL

        Pass
        {
            Name "Dung"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Lay
            #pragma fragment Shade
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "../../Shaders/MarineSky.hlsl"
            #include "../../Shaders/AerialPerspective.hlsl"
            #include "../HideLight.hlsl"

            half4 Shade(Matted i, bool front : SV_IsFrontFace) : SV_Target
            {
                Crumble(i);
                float d=distance(_WorldSpaceCameraPos,i.p);
                float stalk=step(i.part.y,.99), open=i.part.x;
                float3 rest=normalize(i.rest), side=abs(rest);
                // The plane that faces the skin best. Its seams are lost in the litter.
                float3 u=side.x>max(side.y,side.z) ? float3(0,0,1) : float3(1,0,0);
                float3 v=side.y>=max(side.x,side.z) ? float3(0,0,1) : float3(0,1,0);
                float2 plane=float2(dot(i.local,u),dot(i.local,v));
                float pixel=max(1e-6,length(fwidth(i.local)));
                float seen=(1-stalk)*saturate(1.6-pixel/.0009);
                float4 coarse=Strew(plane,.0085), fine=Strew(plane+.37,.0036);
                float clot=Grain(i.local*190), patch=Grain(i.local*46+3);
                float3 grade=(coarse.x*u+coarse.y*v)*.75*step(.01,coarse.z)+(fine.x*u+fine.y*v)*.45*step(.01,fine.z)*saturate(1.6-pixel/.0004);
                float3 n=i.n*(front?1:-1);
                n=SafeNormalize(n+seen*TransformObjectToWorldDir(grade,false));

                // Creases stay damp longest.
                float dry=smoothstep(.12,.88,_State.x*1.25+.45*(open-.75)+.30*(patch-.5)-.1);
                float wet=saturate(max(_State.z*1.5,_State.y*2)), damp=max(1-dry,wet);
                float3 pulp=lerp(float3(.040,.030,.0135),float3(.128,.094,.055),dry);
                float3 straw=lerp(float3(.135,.105,.040),float3(.27,.205,.115),dry);
                float litter=lerp(.30,max(.75*smoothstep(0,.35,coarse.z),.55*smoothstep(0,.5,fine.z)),seen);
                float tone=lerp(.55,1.15,lerp(fine.w,coarse.w,step(.01,coarse.z)));
                float3 albedo=lerp(pulp*(.62+.45*clot+.35*patch),straw*lerp(.8,tone,seen),litter*(.62+.38*_State.y));
                albedo=lerp(albedo,straw*lerp(.55,1.2,i.part.y),stalk);
                albedo*=lerp(1,.48,wet)*lerp(.30,1,open);
                float ground=_State.w*(1-smoothstep(0,.012,i.local.y));
                albedo=lerp(albedo,TurfPigment()*lerp(.42,.26,wet),.55*ground);

                float3 up=TransformObjectToWorldDir(float3(0,1,0)), view=GetWorldSpaceNormalizeViewDir(i.p);
                AmbientOcclusionFactor ao=GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS),false);
                HideSurface surface=PrepareHide(albedo,n,view,lerp(.10,.34,damp*(.5+.5*clot)),.028,0,0);
                float3 color=albedo*HideAmbient(n,up,GroundBounce(up))*lerp(.35,1,open)*ao.indirectAmbientOcclusion;
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.p),i.p,half4(1,1,1,1));
                color+=HideLight(sun,surface,n,view)*lerp(.5,1,open);
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                InputData inputData=(InputData)0;
                inputData.positionWS=i.p;
                inputData.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.positionCS);
                uint lightCount=GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(lightCount)
                    Light lamp=GetAdditionalLight(lightIndex,i.p,half4(1,1,1,1));
                    color+=HideLight(lamp,surface,n,view)*lerp(.5,1,open);
                LIGHT_LOOP_END
                #endif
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
            #pragma vertex Cast
            #pragma fragment Hidden
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 Cast(Corner v) : SV_POSITION
            {
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(v.p),TransformObjectToWorldNormal(v.n),_LightDirection)));
            }
            half4 Hidden() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Lay
            #pragma fragment Depth
            half4 Depth(Matted i) : SV_Target { Crumble(i); return i.positionCS.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex Lay
            #pragma fragment Normals
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 Normals(Matted i, bool front : SV_IsFrontFace) : SV_Target
            {
                Crumble(i);
                return half4(PackNormalWSToTexture(SafeNormalize(front?i.n:-i.n)),0);
            }
            ENDHLSL
        }
    }
}

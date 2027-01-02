Shader "Heliopause/Wet Basalt"
{
    Properties
    {
        _BaseMap ("Rock", 2D) = "gray" {}
        _Micro ("Rock normals (linear)", 2D) = "gray" {}
        _Height ("Fractures (linear)", 2D) = "gray" {}
    }

    SubShader
    {
        // Alone in its queue, which is how GroundKeep.cs finds it.
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+2" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            // FXC takes minutes for each variant, its time grows with the square of
            // the size. DXC takes three seconds. Not on Metal, where Unity cannot tell it
            // to place the vertices of every pass alike, see SAME_PLACE.
            #pragma use_dxc
            #pragma never_use_dxc metal
            #pragma multi_compile_fragment _ GROUND_KEPT
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            // One form for every light. Each of these has a number beside its keyword that
            // says the same: hard shadows, no shade in corners, the empty shadow map of a
            // night. As keywords they made eight forms of the longest shader in the game.
            // Never a single cascade, see PictureOptions.Shade.
            #define _MAIN_LIGHT_SHADOWS_CASCADE 1
            #define _ADDITIONAL_LIGHT_SHADOWS 1
            #define _SHADOWS_SOFT 1
            #define _SCREEN_SPACE_OCCLUSION 1
            #define _CLUSTER_LIGHT_LOOP 1
            #include "BasaltFrag.hlsl"
            ENDHLSL
        }

        // The shadow falls from the ground as it is seen, on its way as well. The stock
        // pass drew it where it will come to rest, and the two surfaces shaded each other
        // in stairs for as long as a hull was being pulled out.
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma target 4.5
            #pragma use_dxc
            #pragma never_use_dxc metal
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Shaders/CloudShadow.hlsl"
            #include "SeaState.hlsl"
            #include "Regional.hlsl"
            #include "ShipVolume.hlsl"
            #include "ContactSurface.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;

            float4 Vert(float4 position : POSITION, float3 normal : NORMAL, float4 weather : COLOR, float4 ore : TEXCOORD0, float4 ground : TEXCOORD2, float4 broken : TEXCOORD3) : SV_POSITION
            {
                float lag = Dug(ground) ? 0 : GroundLag(broken.w);
                position.y += broken.z*lag + RockLift(ore);
                normal -= float3(broken.x,0,broken.y)*(lag*normal.y);
                float3 p = ContactSurface(position.xyz,weather,ground);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 way = normalize(_LightPosition-p);
                #else
                float3 way = _LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p,TransformObjectToWorldNormal(normal),way)));
            }

            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/DepthOnly"

        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma use_dxc
            #pragma never_use_dxc metal
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            #include "../Shaders/CloudShadow.hlsl"
            #include "SeaState.hlsl"
            #include "Regional.hlsl"
            #include "ShipVolume.hlsl"
            #include "ContactSurface.hlsl"

            struct Vertex
            {
                SAME_PLACE float4 positionCS : SV_POSITION;
                float3 pos : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float2 island : TEXCOORD2; // streamed ground, dry below the sea
                float2 depth : TEXCOORD3; // below the untouched surface, dug
            };

            Vertex Vert(float4 position : POSITION, float3 normal : NORMAL, float4 weather : COLOR, float4 ore : TEXCOORD0, float4 ground : TEXCOORD2, float4 broken : TEXCOORD3)
            {
                Vertex o;
                float lag = Dug(ground) ? 0 : GroundLag(broken.w);
                position.y += broken.z*lag + RockLift(ore);
                o.pos = ContactSurface(position.xyz,weather,ground);
                o.depth = float2(CutDepth(ground),Dug(ground));
                o.positionCS = TransformWorldToHClip(o.pos);
                o.normal = normal-float3(broken.x,0,broken.y)*(lag*normal.y);
                o.island = float2(weather.b,Broken(ground,weather).y);
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                ClipHull(i.pos);
                float2 xz = TransformWorldToObjectDir(i.pos,false).xz, dx = ddx(xz), dy = ddy(xz);
                [branch] if (i.island.x>.5)
                {
                    ClipContact(xz,TransformWorldToObject(i.pos).y+i.depth.x,distance(_WorldSpaceCameraPos,i.pos),i.island.y);
                    // DuneSkin.shader draws this ground on its finer grid.
                    if (_DuneSkin.w>0 && i.island.y<1.5 && i.depth.y<.5 && all(abs(xz-_DuneSkin.xy)<_DuneSkin.z) && ReadDunes(xz,dx,dy).share>0) discard;
                }
                return half4(PackNormalWSToTexture(TransformObjectToWorldNormal(normalize(i.normal))),0);
            }
            ENDHLSL
        }

        // The look of the ground without any light, for GroundKeep.cs. It stays last:
        // Pipelines.graphicsstate knows the passes above by their number.
        Pass
        {
            Name "GroundPaint"
            Tags { "LightMode"="GroundPaint" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma use_dxc
            #pragma never_use_dxc metal
            #define GROUND_PAINT 1
            #include "BasaltFrag.hlsl"
            ENDHLSL
        }
    }
}

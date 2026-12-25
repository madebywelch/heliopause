Shader "Heliopause/FloraViewRain"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Shore/ShipVolume.hlsl"

            float4 _RainBox, _RainPhase, _RainAxis, _RainView;
            struct Drop
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                float2 uv : TEXCOORD1;
                float4 path : TEXCOORD2;
            };

            float Unit(uint seed)
            {
                uint h = (seed^(seed>>16))*0x7feb352du;
                h = (h^(h>>15))*0x846ca68bu;
                return (h^(h>>16))*(1.0/4294967296.0);
            }

            Drop Vert(uint id : SV_VertexID)
            {
                uint seed = (id/6)*5+27641;
                float3 random = float3(Unit(seed),Unit(seed+1),Unit(seed+2));
                // Large drops fall faster. Breaking up the speeds also keeps
                // macro views from aliasing into a single upwards-moving sheet.
                float size = Unit(seed+3);
                float3 rate = float3(1,(26+floor(13*size))/32,1);
                float3 box = frac(random+_RainPhase.xyz*rate)-.5;
                float3 head = _RainBox.xyz+box*_RainBox.w;
                float3 eye = _WorldSpaceCameraPos-head;
                float d = length(eye);
                float reach = d/_RainView.x;
                float edge = max(abs(box.x),max(abs(box.y),abs(box.z)));
                float opacity = smoothstep(.72,1.03,reach)*(1-smoothstep(.38,.5,edge));
                float3 fall = SafeNormalize(_RainAxis.xyz*rate);
                float3 across = SafeNormalize(cross(fall,eye));
                float diameter = _RainView.y*lerp(.62,1.38,size);
                // Resolve fine streaks to a pixel and conserve their coverage.
                // Metal inverts the render-target projection. A signed scale
                // would widen each drop to the full window on that path.
                float pixel = 2*d/max(1,abs(UNITY_MATRIX_P._m11)*_ScreenParams.y);
                float width = max(diameter,1.8*pixel);
                float exposure = _RainAxis.w*lerp(.58,1,Unit(seed+4));
                uint corner=id%6;
                float2 uv=float2(corner==1 || corner==2 || corner==4 ? 1:0,
                                 corner==2 || corner==4 || corner==5 ? 1:0);
                Drop o;
                o.world=head-fall*(uv.x*exposure)+across*((uv.y-.5)*width);
                o.position=TransformWorldToHClip(o.world);
                o.uv=uv;
                o.path=float4(fall,opacity*_RainPhase.w*sqrt(diameter/width));
                return o;
            }

            half4 Frag(Drop i) : SV_Target
            {
                clip(i.world.y-_RainView.z);
                // Only the real ship has a roof. Trace upwind to reject drops
                // below the hull as well as streaks crossing the pressure wall.
                if(_RainView.w>.5 && i.world.y<3.5)
                {
                    float3 p=i.world;
                    [unroll] for(int j=0;j<5;j++)
                    {
                        float gap=HullDistance(p);
                        clip(gap-.02);
                        p-=i.path.xyz*gap;
                    }
                }
                float width = 1-abs(i.uv.y*2-1);
                float streak = smoothstep(0,.07,i.uv.x)*(1-i.uv.x);
                return half4(.67,.78,.9,.43*i.path.w*width*width*streak);
            }
            ENDHLSL
        }
    }
}

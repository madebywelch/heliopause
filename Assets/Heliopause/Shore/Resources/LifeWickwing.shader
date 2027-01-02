Shader "Heliopause/Life Wickwing"
{
    // Beats, folds and lights every Wickwing in view. FaunaWickwing.cs builds the
    // body and fills the buffer.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off
        HLSLINCLUDE
        #define FOG_EXP2 1 // Weather.cs never switches the fog off
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        struct Wickwing
        {
            float4 place; // position, scale
            float4 turn;
            float4 act;   // beat, stroke, fold, tongue
            float4 hold;  // lift, grip, pollen, seed
        };
        StructuredBuffer<Wickwing> _Wickwings;
        int _First;

        struct Skin
        {
            float3 p : POSITION;
            float3 n : NORMAL;
            float4 colour : COLOR;     // alpha is gloss
            float4 part : TEXCOORD0;   // kind, pollen or bearing, way along, side
            float3 move : TEXCOORD1;   // to the other pose, or place among the ribs and reach
        };

        struct Surface
        {
            float4 positionCS : SV_POSITION;
            float3 p : TEXCOORD0;
            float3 n : TEXCOORD1;
            half4 colour : TEXCOORD2;
            float4 sail : TEXCOORD3;  // is one, place between two ribs, metres from the root, way along
            nointerpolation float share : TEXCOORD4;
        };

        float3 Spin(float4 q,float3 v) { return v+2*cross(q.xyz,cross(q.xyz,v)+q.w*v); }

        // Every rib turns about the root. The rear ones and the tips come late,
        // which feathers the sail and lets it push air backwards and down.
        void Sail(Skin v,Wickwing w,out float3 p,out float3 n,out float r)
        {
            float beat=w.act.x,stroke=w.act.y,fold=w.act.z;
            float t=v.part.z,k=v.part.w,rib=v.move.x,f=v.move.y,hang=4*f*(1-f);
            float late=.42*(1.08-v.part.y)+.55*t;
            float lift=lerp(w.hold.x+.10*sin(1.3*_Time.y+40*w.hold.w),.34+.86*sin(beat-late),stroke);
            lift=lerp(lift,1.02,smoothstep(.2,1,fold));
            float q=lerp(v.part.y,-1.48+.08*v.part.y,fold);
            r=v.move.z*t*(1-.17*hang*t);
            float2 c=float2(cos(q),sin(q)),l=float2(cos(lift),sin(lift));
            float3 along=float3(k*c.x*l.x,c.x*l.y,c.y),across=float3(-k*c.y*l.x,-c.y*l.y,c.x);
            n=float3(-k*l.y,l.x,0);
            // Air fills the skin between the ribs. Shut, it falls into pleats.
            float belly=lerp(.0011,.0016*cos(beat-late),stroke)*(1-fold)+.0006*fold;
            float pleat=.0009*fold*cos(PI*rib);
            p=float3(k*.0014,.0016,.0010)+along*r+n*((.10*r*sin(1.1*rib)*(1-fold)+pleat*t)-belly*hang*sin(PI*t*.8));
            n=normalize(n-across*((f-.5)*(.7+.9*fold)));
        }

        Surface Pose(Skin v,uint id : SV_InstanceID)
        {
            Wickwing w=_Wickwings[_First+id];
            float beat=w.act.x,stroke=w.act.y,fold=w.act.z;
            Surface o;
            float3 p=v.p,n=v.n;
            o.sail=0;
            o.colour=v.colour;
            if(v.part.x>.5 && v.part.x<1.5)
            {
                float r;
                Sail(v,w,p,n,r);
                o.sail=float4(1,v.move.y,r,v.part.z);
            }
            else
            {
                float to=v.part.x<.5?0:v.part.x<2.5?w.hold.y:v.part.x<3.5?w.act.w:fold;
                p+=v.move*to;
                // The belly swings against the stroke and pumps while it drinks.
                float rear=saturate((-.003-p.z)*100);
                if(v.part.x<.5)
                    p+=float3(0,.0016*rear*rear*sin(beat-1.2)*stroke,0)+n*(.00014*w.act.w*rear*sin(9*_Time.y+w.hold.w*40-5*rear));
                // Without its load it is the colour of its coat.
                o.colour.rgb=lerp(o.colour.rgb,half3(.19,.095,.034),v.part.y*(1-w.hold.z));
            }
            p.y-=.0008*sin(beat)*stroke;
            o.colour.rgb*=lerp(.88,1.10,frac(w.hold.w*7.3));
            o.p=w.place.xyz;
            float4 centre=TransformWorldToHClip(o.p);
            // Below a pixel and a half it stays that wide and thins out instead.
            float size=.03*w.place.w,least=1.5*centre.w*2/(abs(UNITY_MATRIX_P[1][1])*_ScreenParams.y);
            o.share=size>=least?1.01:Sq(size/least);
            o.p+=Spin(w.turn,p)*(w.place.w*max(1,least/size));
            o.n=Spin(w.turn,n);
            o.positionCS=TransformWorldToHClip(o.p);
            return o;
        }

        void Thin(Surface i)
        {
            clip(i.share-frac(52.9829189*frac(dot(floor(i.positionCS.xy),float2(.06711056,.00583715)))));
        }

        float3 Facing(Surface i)
        {
            float3 n=SafeNormalize(i.n);
            return i.sail.x>.5 && dot(n,_WorldSpaceCameraPos-i.p)<0?-n:n;
        }

        half4 Depth(Surface i) : SV_Target { Thin(i); return i.positionCS.z; }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Pose
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "../../Shaders/MarineSky.hlsl"
            #include "../../Shaders/AerialPerspective.hlsl"
            #include "../HideLight.hlsl"

            half4 Frag(Surface i) : SV_Target
            {
                Thin(i);
                float3 v=GetWorldSpaceNormalizeViewDir(i.p),n=Facing(i),up=float3(0,1,0);
                float3 albedo=i.colour.rgb;
                float web=0;
                if(i.sail.x>.5)
                {
                    float f=i.sail.y,r=i.sail.z;
                    float gap=min(f,1-f)*.46*r,wide=lerp(.00026,.00010,i.sail.w),pixel=max(1e-6,fwidth(gap));
                    float rib=saturate((wide-gap)/pixel+.5)*saturate(2*wide/pixel);
                    albedo*=1+.10*4*f*(1-f);
                    // The skin dips between ribs, so carry the gold farther out there.
                    float edge=i.sail.w-(.70+.10*4*f*(1-f));
                    float feather=max(.025,.5*fwidth(edge));
                    float border=smoothstep(-feather,feather,edge);
                    albedo=lerp(albedo,float3(.090,.045,.025),border);
                    albedo=lerp(albedo,float3(.050,.028,.018),rib);
                    web=(1-rib)*(1-.8*border);
                }
                float3 wrap=lerp(float3(.22,.18,.12),0,saturate(i.colour.a*2-1));
                HideSurface surface=PrepareHide(albedo,n,v,i.colour.a,.035,wrap,0);
                float3 bounce=GroundBounce(up);
                float3 colour=albedo*lerp(HideAmbient(n,up,bounce),HideAmbient(-n,up,bounce),.4*web);
                colour+=HideMirror(reflect(-v,n),surface.roughness,bounce)*(.035+.2*Pow4(1-surface.nv)*i.colour.a*i.colour.a);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.p));
                colour+=HideLight(sun,surface,n,v);
                // Light from behind glows through the skin of a sail.
                colour+=sun.color*(sun.shadowAttenuation*web*saturate(-dot(n,sun.direction))*(.55+.5*Pow4(saturate(-dot(v,sun.direction)))))*albedo*float3(1,.80,.52);
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData=(InputData)0;
                    inputData.positionWS=i.p;
                    inputData.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.positionCS);
                    uint lightCount=GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light lamp=GetAdditionalLight(lightIndex,i.p,half4(1,1,1,1));
                        colour+=HideLight(lamp,surface,n,v);
                    LIGHT_LOOP_END
                #endif
                if(_MarineFog.w<=0) return half4(colour,1);
                float d=distance(_WorldSpaceCameraPos,i.p),extinction=d*_MarineFog.w*.71;
                float3 lit=BlendDistanceFogColorFromEyeDepth(colour,d*.71,unity_FogColor.rgb);
                return half4(ExteriorAir(lit,i.p,d,1-exp(-min(36,extinction*extinction))),1);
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
            half4 Normals(Surface i) : SV_Target { Thin(i); return half4(PackNormalWSToTexture(Facing(i)),0); }
            ENDHLSL
        }
    }
}

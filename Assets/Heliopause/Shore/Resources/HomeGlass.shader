Shader "Heliopause/Home glazing"
{
    // Two flat panes. Light passes, the sky lies on them at a low angle and
    // rain runs down the outer one. From far off a lit room fills the pane.
    Properties { _HomeFrost ("Frost", 2D) = "black" {} }
    SubShader
    {
        Tags { "Queue"="Transparent-12" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Back ZWrite Off Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/MarineSky.hlsl"
            #include "../Immersion.hlsl"
            UNITY_INSTANCING_BUFFER_START(Pane)
            UNITY_DEFINE_INSTANCED_PROP(float4,_HomeRoom)
            UNITY_INSTANCING_BUFFER_END(Pane)
            TEXTURE2D(_HomeFrost); SAMPLER(sampler_HomeFrost);
            float _RainAmount, _Flight;

            struct Attributes { float3 position : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0, normal : TEXCOORD1, local : TEXCOORD2, side : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes v)
            {
                Varyings o=(Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v,o);
                o.world=TransformObjectToWorld(v.position);
                o.clip=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(v.normal);
                o.local=v.position;
                o.side=v.normal;
                return o;
            }

            float2 Hash(float2 p)
            {
                float3 q=frac(p.xyx*float3(.1031,.1030,.0973));
                q+=dot(q,q.yzx+33.33);
                return frac((q.xx+q.yz)*q.zy);
            }

            // Beads that cling, and a few that let go and draw a track.
            float3 Drops(float2 p,float amount)
            {
                float2 g=p*float2(26,22), id=floor(g), h=Hash(id), d=frac(g)-.5-(h-.5)*.5;
                float r=(.10+.24*h.x)*step(h.y,.25+.6*amount);
                float bead=smoothstep(r,r*.55,length(d));
                float2 n=bead*d/max(r,.01);
                float lane=floor(p.x*17), pick=Hash(float2(lane,7)).x;
                float wander=.012*sin(p.y*9+pick*40);
                float x=frac(p.x*17+wander*17)-.5;
                float head=frac(pick*5-_Time.y*(.05+.10*pick));
                float run=frac(p.y*.45+head);
                float track=step(pick,.45*amount)*smoothstep(.16,.05,abs(x))*smoothstep(0,.05,run)*smoothstep(.5,.1,run);
                n.x+=track*x*3;
                return float3(n,saturate(bead+.55*track));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float4 room=UNITY_ACCESS_INSTANCED_PROP(Pane,_HomeRoom);
                float3 ray=normalize(i.world-_WorldSpaceCameraPos);
                float3 normal=normalize(i.normal);
                bool outside=i.side.z<0;
                float wet=outside ? smoothstep(.01,.2,_RainAmount) : 0;
                float3 drop=wet>0 ? Drops(i.local.xy,saturate(_RainAmount))*wet : 0;
                // Beads tilt the face. The pane has no other relief.
                float3 across=normalize(cross(float3(0,1,0),normal)+1e-4);
                float3 bent=normalize(normal+(across*drop.x+float3(0,1,0)*drop.y)*.55);
                float facing=saturate(-dot(ray,bent));
                float fresnel=.03+.90*pow(1-facing,5);
                float3 r=SeaAxis(reflect(ray,bent));
                half3 sky=MarineSky(r,.06)*smoothstep(-.3,.12,r.y)*(1-_Flight);
                half3 light=sky*fresnel*(outside ? 1 : .25);
                // A thin film of dust gathers along the lower edge.
                float dust=(outside ? .055 : .02)+(outside ? .10 : .03)*smoothstep(1.35,.95,i.local.y);
                Light sun=GetMainLight();
                light+=dust*sun.color*saturate(dot(normal,sun.direction))*.35+dust*max(0,EvaluateAmbientProbe(normal))*.6;
                light+=drop.z*sky*.16;
                float alpha=saturate(fresnel+dust+drop.z*.10);
                // room.z is the light left on inside, for windows seen from outside.
                room.z*=outside ? 1 : 0;
                light+=room.z*half3(1.1,.54,.20);
                alpha=saturate(alpha+room.z*1.7);
                if(room.w<0)
                {
                    float2 uv=(i.local.xy-float2(0,1.375))/float2(2.286,1.556)+.5;
                    half ice=SAMPLE_TEXTURE2D(_HomeFrost,sampler_HomeFrost,uv).a;
                    light=lerp(light,half3(.54,.72,.89),ice);
                    alpha=lerp(alpha,1,ice);
                }
                return half4(light,alpha);
            }
            ENDHLSL
        }
    }
}

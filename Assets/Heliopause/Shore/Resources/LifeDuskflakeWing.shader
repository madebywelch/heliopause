Shader "Heliopause/LifeDuskflakeWing"
{
    // Duskflakes away from the chimney, near enough to have a body: two fans of
    // 16 mm on a hinge and 11 mm of moth with its tongue. No mesh, 18 corners each.
    SubShader
    {
        Tags { "Queue"="Transparent+12" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/MarineSky.hlsl"

            float4x4 _Town;
            float4 _Beat;       // Seconds of 64, how much shows at this range
            float4 _Spot[300];  // Where, and how much of it shows
            float4 _Way[300];   // Where it heads, 0 in flight to 1 at rest, plus 2 for each number

            struct Wing
            {
                float4 pos:SV_POSITION;
                float3 p:TEXCOORD0;
                float3 n:TEXCOORD1;
                float3 uv:TEXCOORD2; // z is 1 on the body
                nointerpolation float2 show:TEXCOORD3; // alpha, detail
            };

            Wing Vert(uint vertex:SV_VertexID,uint id:SV_InstanceID)
            {
                uint part=vertex/6,corner=vertex%6;
                uint c=corner==3?2:corner==4?1:corner==5?3:corner;
                float2 q=float2(c&1,c>>1);
                float4 spot=_Spot[id],way=_Way[id];
                float number=floor(way.w*.5),still=saturate(way.w-2*number);
                float phase=6.283185*frac(number*.618034);
                float3 centre=mul(_Town,float4(spot.xyz,1)).xyz;
                float3 up=mul((float3x3)_Town,float3(0,1,0));
                float3 ahead=normalize(mul((float3x3)_Town,way.xyz));
                // Straight up and down it still needs a side.
                float3 side=cross(up,ahead);
                side=dot(side,side)<.0004?mul((float3x3)_Town,float3(1,0,0)):normalize(side);
                up=cross(ahead,side);
                float depth=max(.01,-TransformWorldToView(centre).z);
                float pixel=depth*2/(abs(UNITY_MATRIX_P[1][1])*_ScreenParams.y);
                float size=max(1,1.4*pixel/.016);
                // Whole beats in 64 s. In flight 9 a second, at rest the fans stand half open.
                float beat=lerp(.25+.95*sin(6.283185*9*_Beat.x+phase),
                    .85+.16*sin(6.283185*.375*_Beat.x+phase),still);
                Wing o;
                float3 at;
                if(part<2)
                {
                    float3 wide=(part==0?side:-side)*cos(beat)+up*sin(beat);
                    at=wide*(.0005+.0170*q.x)+ahead*(-.0115+.0190*q.y);
                    o.n=cross(ahead,wide);
                    o.uv=float3(q,0);
                }
                else
                {
                    float3 eye=normalize(GetCameraPositionWS()-centre);
                    float3 wide=cross(ahead,eye);
                    wide=dot(wide,wide)<.0004?side:normalize(wide);
                    at=ahead*(-.0070+.0190*q.y)+wide*(.0028*(2*q.x-1));
                    o.n=eye;
                    o.uv=float3(q,1);
                }
                o.p=centre+at*size;
                o.pos=TransformWorldToHClip(o.p);
                o.show.y=smoothstep(1,3,.016/pixel);
                o.show.x=spot.w*_Beat.y*lerp(.30,1,o.show.y);
                return o;
            }

            half4 Frag(Wing i):SV_Target
            {
                float3 view=GetWorldSpaceNormalizeViewDir(i.p);
                float3 n=normalize(i.n);
                float2 q=i.uv.xy;
                float alpha;
                float3 dye;
                float sheen;
                if(i.uv.z<.5)
                {
                    // A fan from the shoulder, ribbed, with a scalloped hem.
                    float2 d=float2(q.x,(q.y-.62)*1.118);
                    float r=length(d),a=atan2(d.y,max(d.x,1e-4));
                    float hem=min(.93-.05*a*a,(a>0?.40:.66)/max(.02,abs(sin(a))))+.022*cos(20*a);
                    float soft=max(.02,fwidth(r));
                    alpha=1-smoothstep(hem-soft,hem,r);
                    float rib=1-smoothstep(0,.35,abs(sin(10*a)));
                    float near01=i.show.y*saturate(1-8*fwidth(q.x));
                    dye=float3(.38,.41,.45)*(1-near01*(.46*(1-rib)*(1-.5*r)+.25*smoothstep(hem-.10,hem-.04,r)*(1-smoothstep(hem-.03,hem,r))));
                    n=normalize(n+.35*near01*cos(10*a)*cross(n,view));
                    alpha*=lerp(1,.90+.10*rib,near01);
                    sheen=.55;
                }
                else
                {
                    // Tail, pale fur, head, and the tongue from .68 on.
                    float x=abs(2*q.x-1);
                    float tail=.80*sqrt(saturate(1-pow((q.y-.24)/.24,2)));
                    float fur=.98*sqrt(saturate(1-pow((q.y-.48)/.13,2)));
                    float head=.62*sqrt(saturate(1-pow((q.y-.62)/.07,2)));
                    float tongue=q.y>.6 && q.y<.98?.10:0;
                    float wide=max(max(tail,fur),max(head,tongue));
                    float soft=max(.05,fwidth(x));
                    alpha=wide>0?1-smoothstep(wide-soft*.5,wide+soft*.5,x):0;
                    dye=fur>x?float3(.66,.62,.57):head>x?float3(.20,.17,.15):float3(.055,.045,.04);
                    n=normalize(n+.8*(2*q.x-1)*normalize(cross(n,float3(0,1,.01))));
                    sheen=.06;
                }
                clip(alpha-.01);
                n=dot(n,view)<0?-n:n;
                // Thin scales: light from behind comes through in part.
                Light sun=GetMainLight();
                float3 light=GroundLight()+sun.color*(.18+.45*saturate(dot(n,sun.direction)));
                float3 flash=0;
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData=(InputData)0;
                    inputData.positionWS=i.p;
                    inputData.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.pos);
                    uint count=GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(count)
                        Light lamp=GetAdditionalLight(lightIndex,i.p,half4(1,1,1,1));
                        float3 beam=lamp.color*lamp.distanceAttenuation;
                        light+=beam*(.10+.32*saturate(dot(n,lamp.direction)));
                        flash+=beam*pow(saturate(dot(n,SafeNormalize(view+lamp.direction))),24);
                    LIGHT_LOOP_END
                #endif
                float3 color=dye*light*lerp(1,float3(1,1.12,1.32),i.uv.z<.5)+sheen*flash*.35;
                return half4(color,alpha*i.show.x);
            }
            ENDHLSL
        }
    }
}

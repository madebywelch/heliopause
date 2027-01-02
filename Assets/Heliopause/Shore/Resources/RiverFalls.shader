Shader "Heliopause/RiverFalls"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/CloudShadow.hlsl"

            float Hash(float2 p)
            {
                float3 q=frac(p.xyx*float3(.1031,.11369,.13787));
                q+=dot(q,q.yzx+19.19);
                return frac((q.x+q.y)*q.z);
            }
            float Grain(float2 p)
            {
                float2 i=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(Hash(i),Hash(i+float2(1,0)),f.x),
                    lerp(Hash(i+float2(0,1)),Hash(i+1),f.x),f.y);
            }
            struct V
            {
                float4 clip : SV_POSITION;
                float3 p : TEXCOORD0;
                float4 data : TEXCOORD1; // kind, depth or phase, cross section, distance
                float3 eye : TEXCOORD2;
            };
            V Vert(float3 p:POSITION,float4 data:TEXCOORD0)
            {
                V o;
                float t=_Time.y;
                if(data.x>2.5) // Spray follows a ballistic arc, mist expands and drifts.
                {
                    bool mist=data.x>3.5;
                    float a=frac(data.y+t*(mist?.42:1.12));
                    p+=float3(1.6*sin(data.y*73),mist?1.7:4.1*(1-a),-1.8)*a;
                    data.y=sin(PI*a);
                    float3 world=TransformObjectToWorld(p);
                    world+=mul((float3x3)UNITY_MATRIX_I_V,float3(data.zw,0))*(mist?.52+a:.017);
                    o.clip=TransformWorldToHClip(world);
                }
                else
                {
                    if(data.x<1.5)
                        p.y+=.018*sin(6*p.z+7*t+sin(p.x*4))*saturate(p.z);
                    o.clip=TransformObjectToHClip(p);
                }
                o.eye=TransformWorldToObject(_WorldSpaceCameraPos)-p;
                o.p=p;
                o.data=data;
                return o;
            }
            half4 Frag(V i):SV_Target
            {
                float3 p=i.p, v=normalize(i.eye);
                float t=_Time.y, kind=i.data.x;
                float3 sun=TransformWorldToObjectDir(_MainLightPosition.xyz);
                float3 world=TransformObjectToWorld(p);
                float shade=GetMainLight(TransformWorldToShadowCoord(world),world,half4(1,1,1,1)).shadowAttenuation;
                float3 beam=_MainLightColor.rgb*shade*CloudBeam(world);
                float3 ambient=GroundLight();
                float3 white=float3(.45,.58,.64)*ambient+.52*beam;
                if(kind>2.5)
                {
                    float r=saturate(1-dot(i.data.zw,i.data.zw));
                    return half4(white,r*r*i.data.y*(kind>3.5?.095:.95));
                }
                // Signed travel time crosses zero at the brink. Both meshes
                // use the same ripples, slope and entrained air at that seam.
                float flight=i.data.w;
                float2 q=p.xz+float2(0,t*1.48);
                float a=Grain(q*4), b=Grain((q+float2(.32*t,0))*11);
                float slope=2*(7.0/3.0)/1.1*max(0,flight);
                float3 n=normalize(float3(a-.5,2.8,b-.5)+float3(0,0,-2.8*slope));
                float3 ray=reflect(-v,n);
                float f=.04+.87*pow(1-saturate(dot(n,v)),4);
                float3 sky=lerp(float3(.046,.09,.061),float3(.4,.64,.83),smoothstep(.13,.48,ray.y+.18*a));
                float depth=max(0,i.data.y);
                float3 body=lerp(float3(.079,.25,.185),float3(.013,.074,.084),saturate(depth*.44));
                float3 c=lerp(body,sky,f)*ambient+pow(saturate(dot(ray,sun)),260)*beam;
                float froth=.16+.38*(1-saturate(depth*2));
                float foam=smoothstep(.86,1.34,froth*.88+.53*a+.46*b);
                c=lerp(c,white,foam);
                float alpha=saturate(.09+depth*.25+f+foam);
                if(flight>-.35)
                {
                    float2 flow=float2(p.x*4,flight*7-t*6);
                    float strands=Grain(flow+float2(.55*Grain(flow*.48),0));
                    float veil=.54*strands+.31*Grain(flow*3)+.15*Grain(flow*8);
                    float bubbles=smoothstep(.24,.86,veil+.21*flight);
                    float aeration=smoothstep(-.31,.23,flight+.32*(veil-.5)*smoothstep(-.35,-.12,flight));
                    // The disturbed shallows scatter the view of the ledge
                    // before the water separates into white strands.
                    alpha=lerp(alpha,.76,smoothstep(-.35,0,flight));
                    float3 sheet=lerp(float3(.075,.19,.21)*ambient,white*.62,.15+.81*bubbles);
                    c=lerp(c,sheet,aeration);
                    alpha=lerp(alpha,.76+.22*bubbles,aeration);
                    alpha*=1-smoothstep(.88,1,abs(i.data.z))*smoothstep(-.35,0,flight);
                    // Broken white water fans across each shallow shelf.
                    if(kind>1.5)
                    {
                        float wash=smoothstep(.18,.76,.5*(a+b)-flight);
                        c=lerp(c,white*.74,wash);
                        alpha*=1-smoothstep(.88,1,abs(i.data.z))*(1-smoothstep(-.35,0,flight));
                    }
                }
                return half4(c,alpha);
            }
            ENDHLSL
        }
    }
}

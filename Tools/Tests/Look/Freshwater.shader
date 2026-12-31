Shader "Hidden/Heliopause/Freshwater"
{
    Properties { _Write ("Depth write", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite [_Write]
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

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
                    if(data.x<.5)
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
                float3 white=float3(.45,.58,.64)+.52*_MainLightColor.rgb;
                if(kind>2.5)
                {
                    float r=saturate(1-dot(i.data.zw,i.data.zw));
                    return half4(white,r*r*i.data.y*(kind>3.5?.095:.95));
                }
                if(kind>1.5) // Fractured sill and the blocks broken from it.
                {
                    float3 n=normalize(cross(ddy(p),ddx(p)));
                    if(dot(n,v)<0) n=-n;
                    float2 q=p.xz+p.y*float2(.39,1.37);
                    float grit=.48*Grain(q*3)+.32*Grain(q*17)+.2*Grain(q*93);
                    float seam=Grain(float2(q.x,p.y*9+grit));
                    float wet=saturate(i.data.y+grit*.4);
                    float3 rock=lerp(float3(.18,.141,.11),float3(.036,.044,.047),wet);
                    rock*=.22+grit*(.83+seam);
                    float moss=smoothstep(.43,.72,grit)*saturate(n.y*2-.45)*(1-wet);
                    rock=lerp(rock,float3(.14,.19,.049),moss);
                    float shine=pow(saturate(dot(reflect(-v,n),sun)),38)*wet*grit;
                    return half4(rock*(.32+saturate(dot(sun,n))*_MainLightColor.rgb)+shine*.5,1);
                }
                if(kind>.5)
                {
                    // Distance along the free jet grows quadratically in flight time.
                    float2 q=float2(p.x*8,i.data.w*7-t*6);
                    float veil=Grain(q)+.44*Grain(q*3)+.3*Grain(q*8);
                    float spray=saturate(veil-.42+.36*i.data.w);
                    float edge=smoothstep(.73,1,abs(i.data.z));
                    return half4(white*(.43+.59*spray),saturate(veil+.3-edge*.87));
                }
                float fast=saturate(p.z+1)+saturate(-23-p.z);
                float2 q=p.xz+float2(0,t*lerp(.08,1.48,fast));
                float a=Grain(q*4), b=Grain((q+float2(.32*t,0))*11);
                float3 n=normalize(float3(a-.5,lerp(8,2.8,fast),b-.5));
                float3 ray=reflect(-v,n);
                float f=.04+.87*pow(1-saturate(dot(n,v)),4);
                float3 sky=lerp(float3(.046,.09,.061),float3(.4,.64,.83),smoothstep(.13,.48,ray.y+.18*a));
                float depth=max(0,i.data.y);
                float3 body=lerp(float3(.079,.25,.185),float3(.013,.074,.084),saturate(depth*.44));
                float3 c=lerp(body,sky,f)+pow(saturate(dot(ray,sun)),260)*_MainLightColor.rgb;
                float impact=length((p.xz+float2(0,5.2))*float2(.56,1));
                float froth=1-smoothstep(1.2,3.8,impact);
                froth+=fast*(.16+.54*smoothstep(6,10,p.z)*(1-smoothstep(12,17,p.z))+.38*(1-saturate(depth*2)));
                float foam=smoothstep(.86,1.34,froth*.88+.53*a+.46*b);
                return half4(lerp(c,white,foam),saturate(.09+depth*.25+f+foam));
            }
            ENDHLSL
        }
    }
}

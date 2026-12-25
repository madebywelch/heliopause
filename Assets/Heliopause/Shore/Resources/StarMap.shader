Shader "Heliopause/System Chart"
{
    SubShader
    {
        ZWrite Off ZTest Always Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "../../Shaders/MarineSky.hlsl"
            #include "../../Shaders/TerrainNoise.hlsl"
            #include "../../Shaders/Geology.hlsl"

            float4 _Bodies[4], _OrbitA[4], _OrbitB[4];
            float4 _PlotStar, _Selection;
            float3 _PlotRight, _PlotUp, _PlotNear;
            float2 _PlotSize;
            float _Crossing;

            struct Output { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
            Output Vert(float4 p:POSITION,float2 uv:TEXCOORD0)
            {
                Output o;
                o.pos=TransformObjectToHClip(p.xyz);
                o.uv=uv;
                return o;
            }

            // Projected circular paths become ellipses. The inverse Jacobian
            // keeps each line one instrument pixel wide through a rotation.
            float Path(float2 pixel,float4 orbit,float4 tangent)
            {
                float2 a=orbit.zw,b=tangent.xy;
                float det=a.x*b.y-a.y*b.x;
                float2 p=pixel-orbit.xy;
                if(abs(det)<.1) return 0;
                float2 unit=float2(dot(p,float2(b.y,-b.x)),dot(p,float2(-a.y,a.x)))/det;
                float2 gradient=unit.x*float2(b.y,-b.x)+unit.y*float2(-a.y,a.x);
                float width=abs(dot(unit,unit)-1)*abs(det)/max(.01,2*length(gradient));
                return (1-smoothstep(.12,1.3,width))*(.7+.3*saturate(.5+.01*dot(unit,tangent.zw)));
            }

            // The briefing image uses the exact world surface, mineral data,
            // stellar direction and eclipse shadow used by the flight sky.
            float3 Globe(float2 v,float id,float radius)
            {
                float z=sqrt(saturate(1-dot(v,v)));
                float3 n=normalize(_PlotRight*v.x-_PlotUp*v.y+_PlotNear*z);
                float3 q=Domain((n-float3(0,1,0))*1700000,id);
                float mass=Continent(q);
                float h=Ground(q,mass,id,1700000/radius);
                float relief=Field(RotateBand(q)*.000064);
                float3 land=RegionalPalette(q,TerrainPalette(mass,h,relief,id),h,id);
                float3 sea=_SeaMineral[(int)id].rgb*lerp(float3(.012,.095,.21),float3(.011,.14,.088),Biome(id));
                float3 albedo=lerp(sea*(.72+.8*relief),land,smoothstep(-2,2,h));
                float sun=dot(n,SolarDirection(id));
                float3 color=albedo*(.21+1.6*saturate(sun)*Insolation(n,id));
                float3 rim=lerp(float3(.16,.55,.99),float3(.91,.36,.11),Aerosol(id));
                return color+rim*pow(1-z,2.4)*(.29+.72*saturate(.5+sun));
            }

            float4 Frag(Output input):SV_Target
            {
                float2 p=float2(input.uv.x,1-input.uv.y)*_PlotSize;
                float2 uv=(p-.5*_PlotSize)/_PlotSize.y;
                float3 color=lerp(float3(.0003,.0008,.002),float3(.002,.005,.009),saturate(1-dot(uv,uv)*1.5));
                float2 lines=abs(frac((p-.5*_PlotSize)/52+.5)-.5)*52;
                color+=float3(.001,.003,.005)*(1-smoothstep(.1,1,min(lines.x,lines.y)));
                float3 cyan=float3(.19,.78,.81), gold=float3(1,.56,.2);
                int home=(int)_Selection.z;
                int target=(int)_Selection.w;
                float2 source=_Bodies[home].xy;
                float2 lane=_Bodies[target].xy-source;
                float t=saturate(dot(p-source,lane)/max(.001,dot(lane,lane)));
                float along=length(lane)*t;
                float route=1-smoothstep(.22,1.45,length(p-source-lane*t));
                color+=gold*route*lerp(.14,.72,smoothstep(.28,.46,frac(along*.065)));
                if(_Crossing>=0)
                {
                    float d=length(p-source-lane*_Crossing);
                    color+=cyan*(exp(-.18*d)+1-smoothstep(2.5,3.7,d));
                }

                float2 offset=(p-_PlotStar.xy)/_PlotStar.w;
                float distanceToStar=length(offset);
                float glow=exp2(-4.3*max(0,distanceToStar-1));
                color+=float3(.68,.25,.046)*glow*.41;
                color+=float3(.14,.055,.012)*exp2(-distanceToStar*1.36);
                float depth=-1e5;
                if(distanceToStar<=1)
                {
                    float3 normal=float3(offset,sqrt(saturate(1-dot(offset,offset))));
                    float detail=Field(normal*16);
                    color=float3(1,.65,.32)+float3(0,.35,.57)*(.56*detail+.5*normal.z);
                    depth=_PlotStar.z;
                }

                int front=-1;
                [unroll] for(int i=0;i<4;i++)
                {
                    float4 body=_Bodies[i];
                    float2 separation=p-body.xy;
                    float radius=length(separation);
                    float edge=radius-body.w;
                    float3 tint=i==home?cyan:i==target?gold:float3(.55,.71,.85);
                    color+=tint*Path(p,_OrbitA[i],_OrbitB[i])*.32;
                    color+=tint*.043*exp(-.25*abs(edge));
                    if(i==_Selection.x || i==_Selection.y)
                    {
                        float focus=1-smoothstep(.36,1.5,abs(edge-7));
                        color+=tint*focus*(i==_Selection.x?1:.42);
                    }
                    if(edge<=.75 && body.z>depth)
                    {
                        front=i;
                        depth=body.z;
                    }
                }
                [branch] if(front>=0)
                {
                    float4 disc=_Bodies[front];
                    float2 v=(p-disc.xy)/disc.w;
                    float edge=(length(v)-1)*disc.w;
                    color=lerp(color,Globe(v,front,disc.w),1-smoothstep(-.75,.75,edge));
                }
                // IMGUI presents the chart with its own display transform.
                return float4(SRGBToLinear(saturate(color)),1);
            }
            ENDHLSL
        }
    }
}

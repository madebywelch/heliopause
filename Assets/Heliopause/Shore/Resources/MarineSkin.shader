Shader "Heliopause/MarineSkin"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            UNITY_INSTANCING_BUFFER_START(Pod)
                UNITY_DEFINE_INSTANCED_PROP(float4,_Swim)
            UNITY_INSTANCING_BUFFER_END(Pod)
            float4 _SeaEye, _SeaLight, _SeaUp;
            float4x4 _ShoalVP;
            float _Immersed;

            struct Vertex
            {
                float3 p : POSITION;
                float3 n : NORMAL;
                float4 colour : COLOR;
                float3 tissue : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Pixel
            {
                float4 clip : SV_POSITION;
                float3 p : TEXCOORD0;
                float3 n : TEXCOORD1;
                float3 rest : TEXCOORD2;
                float3 tissue : TEXCOORD3;
                float4 swim : TEXCOORD4;
                float3 colour : COLOR;
            };

            // A travelling bend deforms the whole spine. Apply the inverse
            // transpose of its local shear to keep reflected light attached.
            Pixel Vert(Vertex v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Pixel o;
                float4 s=UNITY_ACCESS_INSTANCED_PROP(Pod,_Swim);
                float3 p=v.p,n=v.n;
                if(s.z<.5)
                {
                    float w=saturate((.2-p.z)/.85);
                    float phase=s.x+6.9*p.z;
                    float a=sin(phase)*.187*w*w;
                    p.x+=a;
                    n.z-=n.x*(1.29*cos(phase)*w*w-.44*w*sin(phase));
                    float flick=saturate((abs(v.p.x)-.111)*11);
                    p.y+=.036*flick*cos(phase*1.4);
                }
                else if(s.z<1.5)
                {
                    float spread=saturate(abs(p.x)/1.78);
                    float phase=s.x-1.9*spread+1.48*p.z;
                    float stroke=.44*spread*spread;
                    p.y+=stroke*sin(phase);
                    n.x-=n.y*sign(p.x)*(.495*spread*sin(phase)-1.067*stroke*cos(phase));
                    n.z-=n.y*1.48*stroke*cos(phase);
                    float tail=saturate((-p.z-.59)*.62);
                    p.x+=.21*tail*tail*cos(s.x+p.z*2.3);
                }
                else
                {
                    float w=saturate((.41-p.z)/4.47);
                    float phase=s.x+1.03*p.z;
                    p.y+=.83*w*w*sin(phase);
                    n.z-=n.y*(.855*w*w*cos(phase)-.371*w*sin(phase));
                    p.y+=smoothstep(.85,2.1,abs(p.x))*.19*cos(s.x*.78);
                }
                o.p=TransformObjectToWorld(p);
                o.n=TransformObjectToWorldNormal(n);
                o.clip=_Immersed>.5?TransformWorldToHClip(o.p):mul(_ShoalVP,float4(o.p,1));
                o.tissue=v.tissue;
                o.rest=v.p;
                o.colour=v.colour;
                o.swim=s;
                return o;
            }

            float Hash(float2 p)
            {
                float3 a=frac(p.xyx*.1031);
                a+=dot(a,a.yzx+33.33);
                return frac((a.x+a.y)*a.z);
            }

            float Noise(float2 p)
            {
                float2 a=floor(p),b=frac(p);
                b=b*b*(3-2*b);
                return lerp(lerp(Hash(a),Hash(a+float2(1,0)),b.x),
                    lerp(Hash(a+float2(0,1)),Hash(a+1),b.x),b.y);
            }

            float Ribs(float phase,float width)
            {
                float pixel=min(.5,.42*abs(fwidth(phase)));
                return (1-smoothstep(width,width+.018+pixel,abs(frac(phase)-.5)))*(1-2*pixel);
            }

            half4 Frag(Pixel i) : SV_Target
            {
                float3 n=normalize(i.n);
                float3 view=_SeaEye.xyz-i.p;
                float distanceToEye=max(.01,length(view));
                view/=distanceToEye;
                float nv=saturate(dot(n,view));
                float3 p=i.rest;
                float3 skin=i.colour;
                float kind=i.tissue.x;
                float variation=i.swim.w;
                float2 fine=p.zy+abs(p.x)*float2(.27,.38);
                float2 plane=p.zx+.4*p.y;
                float seed=variation*54;
                float cloud=Noise(plane*5.2+seed)+.63*Noise(fine*20+seed);
                float shine=0;
                if(kind<1.5)
                {
                    if(i.swim.z<.5)
                    {
                        float scales=Ribs(p.z*47+floor(p.y*48)*.5,.069)*Ribs(p.y*24,.38);
                        float flankBand=abs(p.y-.012-.021*sin(6*p.z));
                        skin*=.91+.16*cloud-.21*scales;
                        skin=lerp(skin,float3(.023,.051,.107),.82*(1-smoothstep(.017,.029,flankBand)));
                        skin+=float3(.29,.57,.57)*(1-smoothstep(.002,.007,flankBand));
                        skin*=1-.56*Ribs((p.z-.35*p.y)*27,.118)*smoothstep(.17,.23,p.z)*(1-smoothstep(.26,.30,p.z));
                        shine=.18+.39*pow(1-nv,2);
                        skin+=shine*(.43+.39*sin(float3(.3,2.6,5)+nv*7+cloud));
                    }
                    else if(i.swim.z<1.5)
                    {
                        float edge=abs(p.x);
                        float2 spot=plane*9+.68*cloud+seed;
                        float r=length(frac(spot)-.5);
                        float ring=smoothstep(.145,.185,r)*(1-smoothstep(.21,.26,r));
                        float mantle=smoothstep(-.03,.09,n.y);
                        float fleck=step(.34,Hash(floor(spot)))*mantle;
                        skin*=.69+.34*cloud;
                        skin+=float3(.13,.38,.35)*ring*fleck;
                        skin+=float3(.42,.64,.58)*(1-smoothstep(.016,.041,abs(edge-1.44+.18*sin(4*p.z))));
                        float gills=Ribs(p.z*8-.8*edge,.094)*(1-smoothstep(.24,.34,abs(p.z-.22)));
                        skin*=1-.69*gills*(1-smoothstep(.19,.32,edge))*(1-mantle);
                    }
                    else
                    {
                        float mottling=Noise(p.zx*2.5+seed)+.42*Noise(fine*13)+.13*Noise(fine*53);
                        float blaze=abs(p.y+.19-.28*sin(p.z*.98))+.07*cloud;
                        skin*=.61+.53*mottling;
                        skin+=float3(.24,.32,.34)*(1-smoothstep(.07,.16,blaze))*smoothstep(.05,.65,p.z);
                        float chin=smoothstep(1.03,2.41,p.z)*(1-smoothstep(-.52,-.24,p.y));
                        skin*=1-.32*chin*Ribs(p.x*11+.44*sin(fine.x*2.3),.077);
                        float jaw=abs(p.y+.23+.098*cos(p.z*2));
                        skin*=1-.86*(1-smoothstep(.014,.047,jaw))*smoothstep(2.15,2.81,p.z);
                    }
                    if(kind>.5)
                    {
                        float ray=Ribs(i.tissue.z*16+i.tissue.y*2,.071);
                        skin*=.91+.22*ray;
                        skin+=float3(.047,.112,.097)*i.tissue.y*i.tissue.y;
                    }
                }
                float light=saturate(dot(n,_SeaLight.xyz));
                float day=saturate(_SeaLight.w*max(0,dot(_SeaUp.xyz,_SeaLight.xyz)));
                float glint=pow(saturate(dot(n,normalize(view+_SeaLight.xyz))),kind>1.5?93:38);
                float caustic=1+.53*pow(saturate(sin(i.p.z*5+_Time.y*1.7+cloud)+sin(i.p.x*4-_Time.y)),3);
                float3 attenuation=exp(-float3(.135,.054,.029)*max(.1,i.swim.y));
                float3 colour=skin*(.045+day*(.44+.92*light*caustic))*attenuation;
                colour+=float3(.54,.81,.87)*glint*(.16+day*.81)*attenuation;
                colour+=skin*float3(.05,.16,.18)*pow(1-nv,3);
                if(_Immersed>.5)
                {
                    float fog=1-exp(-.047*distanceToEye);
                    colour=lerp(colour,float3(.007,.052,.074)*(.29+.71*day),fog);
                }
                return half4(colour,_Immersed>.5?1:distanceToEye);
            }
            ENDHLSL
        }
    }
}

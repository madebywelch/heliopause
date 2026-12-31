Shader "Heliopause/MarineSkin"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        HLSLINCLUDE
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
        ENDHLSL

        // The above-water capture draws pass zero into its own colour and range layer.
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling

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

            // Rows of overlapping scales. Returns the dome height, the shadowed
            // free edge and a random tone for the scale.
            float3 Scales(float2 p)
            {
                float2 best=0;
                float shade=.5;
                for(int k=1;k>=0;k--)
                {
                    float2 q=p+.5*k, cell=floor(q), d=(frac(q)-float2(.32,.5))*float2(1,1.15);
                    float r=length(d);
                    if(r<.62 && (k==1 || r<.5)) { best=float2(sqrt(1-r*r*2.4)*.7+.3*frac(q.x),smoothstep(.36,.52,r)); shade=Hash(cell+7*k); }
                }
                return float3(best,shade);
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
                float relief=0, sheen=1;
                float resolved=saturate(1.3-260*max(length(ddx(p)),length(ddy(p)))/(1+7*(i.swim.z>.5)));
                if(kind<1.5)
                {
                    if(i.swim.z<.5)
                    {
                        // Silver flanks: each scale is a small tilted mirror.
                        float body=(1-smoothstep(.20,.27,p.z))*(1-step(.5,kind));
                        float3 scale=Scales(float2(p.z*64,p.y*58+2.2*p.z))*resolved*body;
                        float lateral=1-smoothstep(.0012,.004,abs(p.y-.016-.018*sin(5*p.z)));
                        float gill=(p.z-.232+1.7*p.y*p.y*8)/.007;
                        gill=exp(-gill*gill)*(1-smoothstep(.09,.13,abs(p.y)))*(1-step(.5,kind));
                        skin*=.80+.24*cloud+.45*(scale.z-.5)*(scale.x>0)-.34*scale.y;
                        skin*=(1-.35*lateral*body)*(1-.66*gill);
                        skin*=1-.30*smoothstep(.45,.8,Noise(float2(p.z*31+seed,p.y*7)))*smoothstep(.0,.06,p.y);
                        relief=.0011*scale.x-.0022*gill;
                        sheen=1.3+1.4*(scale.z-.5);
                        skin+=.10*pow(1-nv,2)*(1+.5*sin(float3(.3,1.6,3)+nv*5+cloud));
                    }
                    else if(i.swim.z<1.5)
                    {
                        float edge=abs(p.x);
                        float2 spot=plane*9+.68*cloud+seed;
                        float r=length(frac(spot)-.5);
                        r+=.10*(Noise(plane*40+seed)-.5);
                        float ring=(1-smoothstep(.13,.24,r))*(.55+.45*smoothstep(.02,.15,r));
                        float mantle=smoothstep(-.03,.09,n.y);
                        float fleck=step(.42,Hash(floor(spot)))*mantle;
                        skin*=.62+.40*cloud;
                        skin+=float3(.17,.19,.18)*ring*fleck*(.6+.6*Hash(floor(spot)+3));
                        skin*=1-.35*smoothstep(1.32,1.66,edge);
                        relief=.0016*Noise(plane*43+seed)*resolved;
                        float gills=Ribs(p.z*8-.8*edge,.094)*(1-smoothstep(.24,.34,abs(p.z-.22)));
                        skin*=1-.69*gills*(1-smoothstep(.19,.32,edge))*(1-mantle);
                        sheen=.55+.5*cloud;
                    }
                    else
                    {
                        float mottling=Noise(p.zx*2.5+seed)+.42*Noise(fine*13)+.13*Noise(fine*53);
                        float blaze=abs(p.y+.19-.28*sin(p.z*.98))+.07*cloud;
                        skin*=.61+.53*mottling;
                        skin+=float3(.13,.15,.15)*(1-smoothstep(.04,.24,blaze+.10*Noise(fine*7)))*smoothstep(.05,.65,p.z);
                        // Old rakes and scars, and barnacles about the jaw.
                        float rake=Noise(float2(p.z*1.7+p.y*2.3,p.y*3+seed));
                        float scar=Ribs((p.y+.6*p.z)*9+3*rake,.022)*smoothstep(.62,.80,rake);
                        skin+=.10*scar;
                        float2 crust=p.zy*21+seed;
                        float shell=(1-smoothstep(.10,.34,length(frac(crust)-.5)))*step(.80,Hash(floor(crust)))
                            *smoothstep(1.9,2.7,p.z)*smoothstep(.3,.7,Noise(fine*3+seed));
                        skin=lerp(skin,float3(.36,.35,.31),shell);
                        relief=(.007*Noise(fine*6)+.0030*Noise(fine*31)-.006*scar+.013*shell)*resolved;
                        sheen=(.42+.75*mottling)*(1-shell);
                        float chin=smoothstep(1.03,2.41,p.z)*(1-smoothstep(-.52,-.24,p.y));
                        float pleats=chin*Ribs(p.x*11+.44*sin(fine.x*2.3),.077);
                        skin*=1-.42*pleats;
                        relief-=.014*pleats;
                        float jaw=abs(p.y+.23+.098*cos(p.z*2));
                        skin*=1-.86*(1-smoothstep(.014,.047,jaw))*smoothstep(2.15,2.81,p.z);
                    }
                    if(kind>.5 && i.swim.z<.5)
                    {
                        float ray=Ribs(i.tissue.z*16+i.tissue.y*2,.071);
                        skin*=.80+.30*ray;
                        skin+=float3(.040,.050,.044)*i.tissue.y*i.tissue.y;
                        relief+=.0012*ray*resolved;
                    }
                }
                else if(kind<3.5) sheen=2.4;
                float3 dx=ddx(i.p), dy=ddy(i.p), tx=cross(dy,n), ty=cross(n,dx);
                float denom=dot(tx,dx);
                n=normalize(n-(tx*ddx(relief)+ty*ddy(relief))*sign(denom)/max(abs(denom),1.e-9));
                float light=saturate(dot(n,_SeaLight.xyz));
                float day=saturate(_SeaLight.w*max(0,dot(_SeaUp.xyz,_SeaLight.xyz)));
                float glint=sheen*pow(saturate(dot(n,normalize(view+_SeaLight.xyz))),kind>1.5 && kind<3.5?190:46);
                // Daylight arrives from the surface. The belly sees dark water.
                float dome=lerp(.30,1,.5+.5*dot(n,_SeaUp.xyz));
                float caustic=_Immersed>1.5?1:1+.53*pow(saturate(sin(i.p.z*5+_Time.y*1.7+cloud)+sin(i.p.x*4-_Time.y)),3);
                float3 attenuation=exp(-float3(.135,.054,.029)*max(.1,i.swim.y));
                float3 colour=skin*(.045*dome+day*(.44*dome+.92*light*caustic))*attenuation;
                colour+=float3(.54,.81,.87)*glint*(.10+day*.62)*attenuation;
                colour+=skin*float3(.05,.16,.18)*pow(1-nv,3);
                if(_Immersed>.5 && _Immersed<1.5)
                {
                    float fog=1-exp(-.047*distanceToEye);
                    colour=lerp(colour,float3(.007,.052,.074)*(.29+.71*day),fog);
                }
                return half4(colour,_Immersed>.5?1:distanceToEye);
            }
            ENDHLSL
        }

        // Submersion compares the animated silhouette with the water surface.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Depth
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            half4 Depth(Pixel i) : SV_Target { return i.clip.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Normals
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 Normals(Pixel i) : SV_Target { return half4(PackNormalWSToTexture(SafeNormalize(i.n)),0); }
            ENDHLSL
        }
    }
}

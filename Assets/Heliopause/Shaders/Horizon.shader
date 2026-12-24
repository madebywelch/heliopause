Shader "Heliopause/Horizon"
{
    Properties
    {
        _Surface ("Coast", 2D) = "black" {}
        _Space ("Orbit", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            sampler2D _Surface, _Space;
            float4 _OceanTilt, _FlightPosition, _FlightRotation, _WindDrift;
            float _Flight, _Mist, _Bearing, _SheetFlash;
            static const float Radius = 1700000; // Same radius as Orbit, in metres.
            struct Varyings { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            Varyings Vert(float3 v : POSITION)
            {
                Varyings o;
                o.pos = TransformObjectToHClip(v);
                o.dir = v;
                return o;
            }

            float3 LocalSky(float3 v)
            {
                float3 q = _FlightRotation.xyz;
                return v + 2 * cross(q, cross(q, v) + _FlightRotation.w * v);
            }

            // Rationalized near root keeps the sea stable even at centimetre clearance.
            float HitDistance(float y, float altitude, float shell)
            {
                float c = max(0,altitude-shell) * (2*Radius+altitude+shell);
                float b = -(Radius+altitude)*y;
                return c / max(.001, b+sqrt(max(0,b*b-c)));
            }

            float HashCell(float2 p)
            {
                float3 v = frac(p.xyx * float3(.1031,.1030,.0973));
                v += dot(v,v.yzx+33.33);
                return frac((v.x+v.y)*v.z);
            }
            float Field(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f*f*(3-2*f);
                return lerp(lerp(HashCell(i),HashCell(i+float2(1,0)),f.x),
                            lerp(HashCell(i+float2(0,1)),HashCell(i+1),f.x),f.y);
            }
            float Fractal(float2 p)
            {
                const float2x2 octave = float2x2(1.68,-1.27,1.27,1.68);
                float n = .55*Field(p);
                p = mul(octave,p);
                n += .26*Field(p);
                p = mul(octave,p);
                return n + .13*Field(p) + .06*Field(mul(octave,p));
            }
            float2 MirrorUV(float2 p)
            {
                return abs(frac(.5*p)*2-1);
            }

            // Continue the basalt shelf under the physical meshes and out to the horizon.
            float3 Coast(float2 p, float distanceToSea, float altitude)
            {
                float2 waterUV = MirrorUV((p-.12*_WindDrift.xz)*float2(.003,.009)+.3);
                float lod = clamp(log2(max(1,distanceToSea*.007)),0,6);
                float3 ocean = tex2Dlod(_Surface,float4(.03+.93*waterUV.x,.04+.31*waterUV.y,0,lod)).rgb;
                float3 ground = ocean * .88 + float3(.005,.015,.023);
                if (_FlightPosition.w < .5)
                {
                    float rugged = Fractal(p*.013+35.7);
                    float wide = Fractal(p*.0018+18.2);
                    float far = smoothstep(80,730,length(p));
                    float edge = 18-p.x+(rugged-.5)*min(135,abs(p.y)*.47)
                                  + far*(wide-.5)*1100;
                    float coast = lerp(edge, (wide-.53)*710+98*(rugged-.5),smoothstep(1100,4900,length(p)));
                    float ridge = abs(rugged-.46)*2;
                    float3 rock = float3(.058,.07,.086)*(.27+ridge*1.43+wide*.53);
                    rock += ocean*(.19+smoothstep(.24,.46,ridge));
                    ground = lerp(ground,rock,smoothstep(-2,2,coast));
                    ground += float3(.19,.23,.25)*exp2(-abs(coast)*.18)*(.21+ridge);
                }
                // Dense surface haze hides the boundary of the real, walkable shelf.
                float local = 1-smoothstep(160,560,length(p));
                float mist = lerp(.007,.018,local)*exp2(-max(0,altitude-450)*.004);
                return lerp(ground,float3(.084,.13,.198),1-exp2(-distanceToSea*mist));
            }

            // Sample a separate shell for the upper cloud deck so it slides over land
            // during low passes. Macro structure and fine wind shear move independently.
            float3 Overcast(float2 p, float altitude, float horizon, float3 under)
            {
                float2 q = p-_WindDrift.xz*1.4;
                float front = Fractal(q*.000085+31.2);
                float turbulence = Fractal(q*.00067+front*2);
                float2 uv = MirrorUV(float2(.32,.30)+q.yx*float2(.000019,.000055)+.054*turbulence);
                float3 detail = tex2Dlod(_Space,float4(.025+.95*uv.x,.035+.375*uv.y,0,0)).rgb;
                float2 synoptic = MirrorUV(float2(.33,.32)+q.yx*float2(.00000175,.0000048)+.002*turbulence);
                float3 broad = tex2Dlod(_Space,float4(.02+.96*synoptic.x,.03+.435*synoptic.y,0,0)).rgb;
                float inner = smoothstep(2600,39000,altitude);
                float3 cloud = lerp(detail,broad,inner);
                cloud *= lerp(1.6,1.18,inner)*(.61+.74*turbulence);
                cloud += float3(.17,.21,.26) * smoothstep(.27,.78,front+.24*turbulence) * (1-.89*inner);
                float cover = smoothstep(.32,.61,front*.66+turbulence*.34+.05);
                float3 result = lerp(under,cloud,lerp(cover,1,inner));
                float3 haze = lerp(float3(.36,.53,.72),float3(.20,.39,.68),_Flight);
                return lerp(result,haze,exp2(horizon*lerp(5,22,_Flight)));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 ray = normalize(LocalSky(input.dir));
                float2 tilt = radians(_OceanTilt.xy);
                ray.xy = mul(float2x2(cos(tilt.y),-sin(tilt.y),sin(tilt.y),cos(tilt.y)),ray.xy);
                ray.yz = mul(float2x2(cos(tilt.x),-sin(tilt.x),sin(tilt.x),cos(tilt.x)),ray.yz);
                float3 eye = _FlightPosition.xyz + LocalSky(_WorldSpaceCameraPos);
                float altitude = max(.03,eye.y+lerp(1.65,.13,_FlightPosition.w));
                float angle = atan2(-ray.z, ray.x+1e-8) / TWO_PI;
                float elevation = asin(clamp(ray.y,-1,1)) / PI;
                float horizon = ray.y + sqrt(altitude*(altitude+2*Radius))/(Radius+altitude);
                float clear = smoothstep(900,1800,altitude);
                float3 color = 0;

                if (clear<1)
                {
                    float bank = max(_FlightPosition.w,smoothstep(22,440,altitude));
                    float2 uv = float2(frac(angle+.551),clamp(.398+elevation*1.66,.34,.998));
                    uv.y = lerp(uv.y,min(.997,.538+max(0,uv.y-.395)*.77),bank);
                    float wrap = smoothstep(.425,.50,abs(uv.x-.5));
                    color = lerp(tex2Dlod(_Surface,float4(uv,0,0)).rgb,
                                 tex2Dlod(_Surface,float4(.001,uv.y,0,0)).rgb,wrap);
                    color *= 1.18 + _SheetFlash * 3;
                    color += _SheetFlash * float3(.11,.16,.23);
                }

                if (horizon < 0)
                {
                    float3 sea = float3(.021,.051,.091);
                    if (altitude < 39000)
                    {
                        float d = HitDistance(ray.y,altitude,0);
                        sea = Coast(eye.xz+ray.xz*d,d,altitude);
                    }
                    color = lerp(color,sea,smoothstep(0,.026,-horizon));
                    if (clear>0)
                    {
                        float d = HitDistance(ray.y,altitude,1200);
                        color = lerp(color,Overcast(eye.xz+ray.xz*d,altitude,horizon,sea),clear);
                    }
                }
                else if (clear>0)
                {
                    // The photograph contributes only deep sky, never a second horizon.
                    float2 uv = float2(frac(angle+.60+_Bearing),min(.998,.525+horizon*.55));
                    float3 stars = tex2Dlod(_Space,float4(uv,0,0)).rgb*1.45;
                    float3 upper = lerp(float3(.024,.092,.226),stars,_Flight);
                    float3 haze = lerp(float3(.36,.53,.72),float3(.20,.39,.68),_Flight);
                    float3 stratosphere = lerp(upper,haze,exp2(-horizon*lerp(4,55,_Flight)));
                    color = lerp(color,stratosphere,clear);
                }
                color += float3(.31,.59,1.04)*exp2(-abs(horizon)*205)*_Flight;
                if (_Mist>0)
                {
                    float2 vapor = (eye.xz-_WindDrift.xz+ray.xz*48)*.008;
                    float density = .64+.61*Fractal(vapor+eye.y*.005+ray.y*.36);
                    color = lerp(color,float3(.23,.31,.41)*density,_Mist);
                }
                return half4(color,1);
            }
            ENDHLSL
        }
    }
}

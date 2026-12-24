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
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            sampler2D _Surface, _Space;
            float4 _FlightPosition, _FlightRotation, _WindDrift, _WaveScale;
            float4 _SphereOrigin, _SphereEast, _SphereNorth, _CloudLayer;
            float _Flight, _SheetFlash;
            static const float Radius = 1700000;

            struct Varyings { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            Varyings Vert(float3 v : POSITION)
            {
                Varyings o;
                o.pos = TransformObjectToHClip(v);
                o.dir = v;
                return o;
            }

            float3 Tangent(float3 v)
            {
                float3 q = _FlightRotation.xyz;
                return v + 2 * cross(q, cross(q, v) + _FlightRotation.w * v);
            }

            float3 PlanetVector(float3 v)
            {
                // No CPU frame in scene previews. Use the landing site's local axes.
                if (_SphereOrigin.w == 0) return v;
                float3 up = cross(_SphereNorth.xyz,_SphereEast.xyz);
                return v.x * _SphereEast.xyz + v.y * up + v.z * _SphereNorth.xyz;
            }

            // Signed height above a shell, positive on the outside. The rationalized
            // root avoids losing near-surface precision to subtraction of large radii.
            float Intersection(float rayY, float h, float shell)
            {
                float b = (Radius + h)*rayY;
                float c = (h-shell)*(2*Radius+h+shell);
                float d = b*b-c;
                if (d<0 || (c>=0 && b>=0)) return -1;
                float root = sqrt(max(0,d));
                if (c<0) return b>0 ? -c/max(.001,b+root) : root-b;
                return c/max(.001,root-b);
            }

            // This integer hash and voxel interpolation match OceanWorld.Sample.
            float4 HashCell(uint4 h)
            {
                h = (h ^ (h >> 16)) * 0x7feb352du;
                h = (h ^ (h >> 15)) * 0x846ca68bu;
                return (h ^ (h >> 16)) * (1.0/4294967296.0);
            }

            float Field(float3 p)
            {
                int3 cell = (int3)floor(p);
                uint3 index = (uint3)cell * uint3(1597334677u,3812015801u,2798796415u);
                uint4 h = index.x+index.y+index.z + uint4(0u,3812015801u,2798796415u,2315844920u);
                float3 w = frac(p);
                w = w*w*(3-2*w);
                float4 a = lerp(HashCell(h),HashCell(h+1597334677u),w.x);
                float2 b = lerp(a.xz,a.yw,w.y);
                return lerp(b.x,b.y,w.z);
            }

            // Rotate adjacent noise bands off each other's axes. Projecting
            // directly along the lattice reveals square cells in the cloud tops.
            float3 RotateBand(float3 p)
            {
                return mul(float3x3(.36,.48,-.80, -.80,.60,0, .48,.64,.60),p);
            }

            float Island(float3 p, float mass, float ridge)
            {
                float chain = Field(p*.00115+float3(19,37,61));
                float basin = Field(p*.0042);
                float height = 190*(.50*chain+.30*basin+.20*mass-.582);
                height = max(height,31-.30*length(p-float3(392,0,205)));
                height += 21*(ridge-.49) + 4*(Field(p*.048)-.5);
                float coast = min(length(p)-255, length(p-float3(0,0,1000))-240);
                return lerp(-18,height,smoothstep(0,67,coast));
            }

            float3 SurfaceColor(float3 p, float3 normal, float3 view, float distanceToSea, float height)
            {
                float mass = Field(p*.000014+float3(81,102,47));
                float ridge = Field(p*.0151);
                float ground = Island(p,mass,ridge);
                float3 basinPoint = RotateBand(p);
                float detail = Field(basinPoint*.00027);
                float macro = 142*(mass-.54) + 23*(Field(basinPoint*.000051)-.5);
                float regional = macro*.44 + 67*(detail-.55) + 15*(Field(RotateBand(basinPoint)*.001)-.5);
                ground = lerp(ground,regional,smoothstep(3400,18500,distanceToSea));
                ground = lerp(ground,macro,smoothstep(18500,80000,distanceToSea));
                float surf = 1-smoothstep(0,7,abs(ground));
                float nearSea = 1-smoothstep(1700,10500,distanceToSea);
                float shallow = smoothstep(-26,1,ground)*(.19+.81*nearSea);
                float3 water = lerp(float3(.006,.020,.041),float3(.018,.077,.097),shallow);
                water *= .84+.46*detail;
                // Resolve the shallower bands of the open sea from above. Broad
                // wind rows persist after individual wave trains become subpixel.
                if (distanceToSea < 6200)
                {
                    float3 wavePoint = p-_WindDrift.xyz*.093;
                    float streak = Field(RotateBand(wavePoint)*.039+detail);
                    float ripple = Field(RotateBand(basinPoint)*.097+streak);
                    float phase = dot(wavePoint,float3(.48,.017,.137)) + 3.1*streak + 2.6*ridge;
                    float crest = .5+.5*sin(phase);
                    float whitecap = smoothstep(.745,.955,.34*streak+.42*ripple+.24*crest);
                    float glimmer = smoothstep(.23,.92,ripple*.34+ridge*.27+crest*.23+streak*.16);
                    float3 froth = float3(.112,.16,.198)*whitecap + float3(.025,.052,.076)*glimmer;
                    water += froth*(1-smoothstep(1200,4200,distanceToSea))*(.32+streak);
                }
                float3 glint = reflect(-view,normal);
                water += float3(.27,.33,.40)*pow(saturate(dot(glint,float3(.774,.53,.346))),34)*(.41+ridge);
                float outcrop = .36 + .58*detail + .52*abs(ridge-.5)*nearSea;
                float3 rock = lerp(float3(.047,.060,.077),float3(.145,.142,.130),mass) * outcrop;
                float3 color = lerp(water,rock,smoothstep(-1.5,1.5,ground));
                color += float3(.096,.162,.19)*surf*ridge*nearSea;
                float marineHaze = 1-exp2(-distanceToSea*lerp(.009,.020,_CloudLayer.z));
                marineHaze *= 1-.88*smoothstep(105,505,height);
                marineHaze *= 1-smoothstep(900,3000,height);
                return lerp(color,float3(.084,.13,.198),marineHaze);
            }

            float3 Storm(float3 ray)
            {
                float angle = atan2(-ray.z,ray.x+1e-8)/TWO_PI;
                float elevation = asin(clamp(ray.y,-1,1))/PI;
                float2 uv = float2(frac(angle+.551), clamp(.398+elevation*1.66,.385,.997));
                float offshore = max(_FlightPosition.w, smoothstep(22,480,_FlightPosition.y));
                float2 upper = uv;
                upper.y = min(.996,.538+max(0,uv.y-.395)*.77);
                // Cloud banks travel over the water. Blend at the panorama seam and
                // toward the zenith instead of stretching the sea over the poles.
                upper.x = frac(upper.x-_WindDrift.x*.000003);
                float seam = smoothstep(.424,.5,abs(upper.x-.5));
                float3 sky = tex2Dlod(_Surface,float4(upper,0,0)).rgb;
                sky = lerp(sky,tex2Dlod(_Surface,float4(.001,upper.y,0,0)).rgb,seam);
                if (offshore<1)
                {
                    float3 local = tex2Dlod(_Surface,float4(uv,0,0)).rgb;
                    float edge = smoothstep(.425,.5,abs(uv.x-.5));
                    local = lerp(local,tex2Dlod(_Surface,float4(.001,uv.y,0,0)).rgb,edge);
                    sky = lerp(local,sky,offshore);
                }
                sky = lerp(sky,float3(.009,.018,.027),smoothstep(.88,1,ray.y));
                return sky*(1.18+_SheetFlash*3) + _SheetFlash*float3(.11,.16,.23);
            }

            float3 DeepSpace(float3 direction)
            {
                // Fixed celestial directions turn with the local tangent frame.
                float3 lattice = direction*389;
                float3 delta = frac(lattice)-.5;
                float light = smoothstep(.994,.99999,Field(floor(lattice)));
                float3 sky = float3(.0003,.0006,.0013) + light*exp2(-24*dot(delta,delta))*.61;
                float3 axis = normalize(float3(.93,.245,-.3));
                float3 right = normalize(cross(float3(0,1,0),axis));
                float3 up = cross(axis,right);
                if (dot(direction,axis)>.90)
                {
                    float2 uv = float2(dot(direction,right),dot(direction,up)) * float2(.345,.69);
                    uv += float2(.68,.544);
                    float disc = smoothstep(.913,.925,dot(direction,axis));
                    float3 giant = tex2Dlod(_Space,float4(uv.x,clamp(uv.y,.528,.998),0,0)).rgb;
                    sky = lerp(sky,giant*1.55*smoothstep(.528,.58,uv.y),disc);
                }
                return sky;
            }

            float3 Atmosphere(float3 direction, float horizon)
            {
                float3 upper = float3(.023,.087,.23);
                if (_Flight>0) upper = lerp(upper,DeepSpace(direction),_Flight);
                float3 haze = lerp(float3(.42,.56,.75),float3(.16,.36,.65),_Flight);
                float sun = pow(saturate(dot(direction,float3(.774,.53,.346))),40);
                return lerp(upper,haze,exp2(-horizon*lerp(4,58,_Flight))) +
                    float3(1,.77,.45)*sun*(1-_Flight)*.46;
            }

            // Integrate two independent shells. A local cloud bank, global weather
            // fronts and a single geographically anchored cyclone have different scales.
            float3 Cloud(float3 color, float3 p, float dist, float height, float cirrus)
            {
                float3 flow = float3(_WindDrift.x,0,_WindDrift.z);
                p -= flow * (1+1.79*cirrus);
                float3 q = lerp(p,p*float3(.32,.76,1.32),cirrus);
                float3 r = RotateBand(q);
                float3 t = RotateBand(r);
                float broad = Field(r*.000011+float3(16.5,4.2,14.8));
                float fold = Field(t*.000092 + broad*2.7);
                float billow = Field(q*.00051 + float3(fold,broad,1-fold)*2.6);
                float plume = Field(r*.00193+ float3(1-billow,fold,billow)*1.82);
                float grain = Field(t*.0062+ float3(plume,billow,fold)*1.67);
                grain = lerp(grain,plume,smoothstep(10500,49000,dist));
                float density = broad*.19+fold*.19+billow*.28+plume*.22+grain*.12;
                float local = 1-smoothstep(500,4800,dist);
                density += local*(_CloudLayer.z-.44)*.34 + .08*(1-cirrus);
                float alpha = smoothstep(.39+.19*cirrus,.64+.14*cirrus,density);
                float3 cloud = lerp(float3(.08,.13,.19),float3(.77,.82,.90),
                    smoothstep(.39,.81,density+.23*(grain-.52))) * (.69+.36*plume);
                if (cirrus<.5)
                {
                    // Sample bounded patches of cloud relief within the atmospheric
                    // layer, each at its own angle. Their edges dissolve into the
                    // underlying 3D density field without mirroring the photograph.
                    if (height<60000 && height>850)
                    {
                        float2 region = float2(p.x+p.y*.56,p.z+p.y*.27)*.000042+float2(.245,.13);
                        float2 f = frac(region)-.5;
                        float phi = Field(float3(floor(region),.93))*TWO_PI;
                        float u,v;
                        sincos(phi,u,v);
                        float2 cloudPoint = mul(float2x2(v,-u,u,v),f);
                        float2 detailUV = float2(.556,.233)+cloudPoint*float2(.60,.315);
                        float3 detail = tex2Dlod(_Space,float4(detailUV,0,0)).rgb;
                        float mixDetail = (1-smoothstep(.19,.50,length(f))) *
                            (1-smoothstep(14500,60000,height))*smoothstep(850,3000,height);
                        cloud = lerp(cloud,cloud*(.46+detail*2.15)+detail*.35,mixDetail);
                        alpha = saturate(alpha+mixDetail*(detail.y-.12));
                    }
                    // The large cyclone belongs to one basin on the globe. Undo
                    // the perspective of the source shot on its tangent plane.
                    float perspective = max(139000,p.z-38000);
                    float2 uv = float2(.52 + p.x/(1.67*perspective),
                        .501 - 108000 / perspective);
                    float width = min(min(uv.x,1-uv.x),min(uv.y-.012,.473-uv.y));
                    float basin = smoothstep(.002,.078,width)*(1-smoothstep(500000,900000,length(p)));
                    basin *= smoothstep(14000,66000,height);
                    if (basin>0)
                    {
                        float3 cyclone = tex2Dlod(_Space,float4(saturate(uv),0,0)).rgb;
                        cloud = lerp(cloud,cyclone*(1.34+.24*grain),basin);
                        alpha = lerp(alpha,1,basin);
                    }
                    float shade = smoothstep(700,3600,height);
                    cloud *= lerp(float3(.30,.36,.44),float3(1,1,1),shade);
                    cloud += _SheetFlash*float3(.21,.29,.38);
                }
                return lerp(color,cloud,alpha*lerp(.94,.32,cirrus));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 ray = normalize(Tangent(input.dir));
                float3 direction = PlanetVector(ray);
                float3 eye = Tangent(_WorldSpaceCameraPos);
                float signedHeight = _FlightPosition.y + eye.y + .13 - _WaveScale.w;
                float height = max(.03,signedHeight);
                float horizon = ray.y + sqrt(height*(height+2*Radius))/(Radius+height);
                float3 origin = _SphereOrigin.xyz + PlanetVector(float3(eye.x,height,eye.z));
                float d = Intersection(ray.y,height,0);
                float3 color;
                if (d>0)
                {
                    float3 p = origin+direction*d;
                    float3 normal = (p+float3(0,Radius,0))/Radius;
                    color = SurfaceColor(p,normal,-direction,d,height);
                }
                else color = Atmosphere(direction,max(0,horizon));

                float clear = smoothstep(360,2120,height);
                if (clear<1)
                {
                    float marine = lerp(1,.76,_FlightPosition.w);
                    float weight = (1-clear)*smoothstep(-.028,.001,horizon);
                    color = lerp(color,Storm(ray),weight*marine);
                }

                float base = max(_CloudLayer.x,650);
                float troposphere = lerp(base,max(_CloudLayer.y,1850),.67);
                float nearBank = Intersection(ray.y,height,troposphere);
                float upper = Intersection(ray.y,height,8600);
                bool highVisible = upper>0 && (d<0 || upper<d) && height>650;
                float3 background = color;
                float highCover = smoothstep(650,1850,height)*(1-smoothstep(21000,65000,height));
                if (highVisible && height<troposphere)
                    color = lerp(color,Cloud(color,origin+direction*upper,upper,height,1),highCover);
                if (nearBank>0 && (d<0 || nearBank<d))
                {
                    float3 cover = Cloud(color,origin+direction*nearBank,nearBank,height,0);
                    float amount = lerp(.13+.38*_FlightPosition.w,1,smoothstep(370,1650,height));
                    color = lerp(color,cover,amount);
                }
                if (highVisible && height>=troposphere && highCover>0)
                    color = lerp(color,Cloud(color,origin+direction*upper,upper,height,1),highCover);
                if (horizon>0)
                    color = lerp(background,color,lerp(1,smoothstep(.001,.044,horizon),clear));

                if (_CloudLayer.w>0)
                {
                    float3 vapor = origin - PlanetVector(_WindDrift.xyz);
                    float body = Field((vapor+direction*52)*.008);
                    float grain = Field((vapor+direction*27)*.028);
                    float opacity = saturate(_CloudLayer.w*(.70+.44*body));
                    color = lerp(color,float3(.23,.31,.41)*(.57+.56*body+.31*grain+_SheetFlash),opacity);
                }
                if (horizon<0)
                {
                    float3 haze = lerp(float3(.42,.56,.75),float3(.16,.36,.65),_Flight);
                    color = lerp(color,haze,exp2(horizon*lerp(6,23,_Flight))*clear);
                }
                color += float3(.19,.49,.96)*exp2(-abs(horizon)*180)*_Flight;
                float immersion = smoothstep(.02,.68,-signedHeight);
                float3 brine = float3(.003,.039,.071)*(.28+.72*saturate(ray.y+.42));
                return half4(lerp(color,brine,immersion),1);
            }
            ENDHLSL
        }
    }
}

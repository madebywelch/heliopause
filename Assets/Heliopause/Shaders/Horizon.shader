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
            #include "MarineSky.hlsl"
            sampler2D _Surface, _Space;
            TEXTURE3D(_WeatherVolume); SAMPLER(sampler_WeatherVolume);
            float4 _PlanetTarget, _PlanetDeparture;
            static const float3 Sun = float3(.774,.53,.346);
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

            float3 Domain(float3 p, float world)
            {
                return world>.5 ? p*.74+float3(326112,-66402,15144) : p;
            }

            float Continent(float3 q)
            {
                float3 r = RotateBand(q);
                float bend = Field(RotateBand(r)*.000029)-.5;
                return .62*Field(r*.000014+float3(81+bend,102,47+bend*.61)) +
                       .24*Field(q*.000046+float3(11,27,38)) + .14*Field(r*.00018);
            }

            // The landing sampler uses the same volcanic basins down to the
            // four-metre triangle grid. Suppress only features below pixel size.
            float Ground(float3 p, float3 q, float land, float ridge, float distanceToSea)
            {
                float3 r = RotateBand(q);
                float chain = Field(r*.00115+float3(19,37,61));
                float basin = Field(RotateBand(r)*.0042);
                float field = .33*chain+.20*basin+.47*land;
                float roughness = 21*(ridge-.49)+4*(Field(q*.048)-.5);
                float home = length(p), sea = length(p-float3(0,0,1000));
                float elevation = max(190*(field-.582),31-.3*length(p-float3(392,0,205)))+roughness;
                elevation = lerp(-18,elevation,smoothstep(0,67,min(home-255,sea-240)));
                if (_WorldVariant>.5)
                {
                    float edge = smoothstep(25,44,home);
                    float cliff = length(float2(.79*p.x+.34*p.z,1.37*p.z)) +
                        (72*(basin-.5)+47*(ridge-.5)+roughness*.65)*edge;
                    float lip = 23.904+roughness*.69*edge;
                    float mesa = lerp(lip,-18,smoothstep(81,119,cliff));
                    float fracture = 9*(Field(RotateBand(p)*.111)-.5)+roughness*.43;
                    float northRidge = length(float2(.83*(p.x+58)+.57*(p.z-31),1.46*(p.z-31)));
                    float southRidge = length(float2(1.57*(p.x-44),.83*(p.z+24)-.71*(p.x-44)));
                    float spire = max(min(45,58-1.82*northRidge),min(40,52-2.20*southRidge));
                    spire = max(spire,37-1.29*length(p-float3(57,0,-16)));
                    mesa = max(mesa,lerp(lip,spire+fracture,edge));
                    elevation = lerp(mesa,292*(field-.505)+1.35*roughness,smoothstep(146,280,home));
                    elevation = lerp(-18,elevation,smoothstep(240,307,sea));
                }
                float regional = .47*land + .33*chain + .10;
                float cutoff = lerp(.559,.505,_WorldVariant);
                float regionalGround = 245*(regional-cutoff);
                // Preserve headlands at orbital scale without resolving the
                // contact grid. Islands inherit the same ridges as the coast.
                float bays = Field(RotateBand(r)*.00047)-.5;
                float macro = 172*(land-cutoff+.066*bays+.024*(chain-.5));
                float y = lerp(elevation,regionalGround,smoothstep(3800,17000,distanceToSea));
                return lerp(y,macro,smoothstep(17000,70000,distanceToSea));
            }

            float3 TerrainPalette(float land, float height, float detail, float world)
            {
                float3 rock = lerp(float3(.085,.104,.116),float3(.26,.248,.198),land);
                float chalk = smoothstep(.15,.80,.5*detail+.56*land+.09*sin(height*.29));
                return lerp(rock,lerp(float3(.34,.094,.025),float3(.71,.51,.29),chalk),world);
            }

            float3 SurfaceColor(float3 p, float3 normal, float3 view, float distanceToSea, float height)
            {
                float3 q = Domain(p,_WorldVariant);
                float mass = Continent(q);
                float ridge = Field(q*.0151);
                float ground = Ground(p,q,mass,ridge,distanceToSea);
                float3 basinPoint = RotateBand(q);
                float strata = Field(basinPoint*.00027);
                float detail = lerp(strata,Field(RotateBand(basinPoint)*.000037+strata*.22),
                    smoothstep(6000,60000,distanceToSea));
                float surf = 1-smoothstep(0,7,abs(ground));
                float nearSea = 1-smoothstep(1700,10500,distanceToSea);
                float shallow = smoothstep(-26,1,ground)*(.19+.81*nearSea);
                float3 water = lerp(float3(.006,.020,.041),float3(.018,.077,.097),shallow);
                water = lerp(water,lerp(float3(.004,.055,.050),float3(.024,.199,.147),shallow),_WorldVariant);
                water *= .81+.48*detail;
                // Resolve the shallower bands of the open sea from above. Broad
                // wind rows persist after individual wave trains become subpixel.
                if (distanceToSea < 6200)
                {
                    float3 wavePoint = p-_WindDrift.xyz*.093;
                    float streak = Field(RotateBand(wavePoint)*.053+detail);
                    float ripple = Field(RotateBand(basinPoint)*.203+streak);
                    float3 drift = RotateBand(wavePoint);
                    float4 chop = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
                        drift/124+.021*float3(ripple,streak,ridge),smoothstep(500,2600,distanceToSea)*2.5);
                    float crest = .5+.5*sin(dot(wavePoint,float3(.72,.013,.197))+4.8*streak+2.2*ridge);
                    float crossSea = .5+.5*sin(dot(drift,float3(.24,.115,.94))+5.7*ripple+3.3*chop.g);
                    float breaker = .28*streak+.30*ripple+.19*crest+.13*crossSea+.10*chop.a;
                    float whitecap = smoothstep(.697,.91,breaker)*(.22+.78*chop.r);
                    float glimmer = smoothstep(.22,.88,.34*ripple+.26*ridge+.19*streak+.21*chop.a);
                    float3 froth = float3(.102,.141,.18)*whitecap+float3(.024,.049,.066)*glimmer;
                    water += froth*(1-smoothstep(1300,4200,distanceToSea))*(.32+streak);
                }
                float3 glint = reflect(-view,normal);
                water += float3(.27,.33,.40)*pow(saturate(dot(glint,Sun)),34)*(.41+lerp(detail,ridge,nearSea));
                float outcrop = .36 + .58*detail + .52*abs(ridge-.5)*nearSea;
                float3 rock = TerrainPalette(mass,ground,detail,_WorldVariant)*outcrop;
                float rift = Field(RotateBand(basinPoint)*.00051+detail*.41);
                rock *= .88+.23*rift+.13*abs(rift*2-1);
                float relief = lerp(Field(RotateBand(q)*.00097),strata,smoothstep(6000,54000,distanceToSea))-.5;
                rock *= .94 + relief * (.32+.56*nearSea);
                rock = lerp(rock,float3(.64,.75,.82),smoothstep(.72,.93,abs(normal.x)+relief*.11)*(1-_WorldVariant));
                float3 color = lerp(water,rock,smoothstep(-1.5,1.5,ground));
                color += float3(.096,.162,.19)*surf*ridge*nearSea;
                float marineHaze = 1-exp2(-distanceToSea*lerp(.006,.014,_CloudLayer.z));
                marineHaze *= 1-.89*smoothstep(32,278,height);
                marineHaze *= 1-smoothstep(900,3000,height);
                float day = smoothstep(-.22,.38,dot(normal,Sun));
                color *= lerp(1, .14+.86*day, smoothstep(3500,36000,height));
                return lerp(color,lerp(float3(.084,.13,.198),float3(.201,.157,.106),_WorldVariant),marineHaze);
            }

            float3 Storm(float3 ray)
            {
                float angle = atan2(-ray.z,ray.x+1e-8)/TWO_PI;
                float elevation = asin(clamp(ray.y,-1,1))/PI;
                float2 uv = float2(frac(angle+.551), clamp(.398+elevation*1.66,.385,.997));
                float offshore = max(_WorldVariant,max(_FlightPosition.w, smoothstep(22,480,_FlightPosition.y)));
                float2 upper = uv;
                upper.y = min(.996,.538+max(0,uv.y-.395)*.77);
                // Cloud banks travel over the water. Blend at the panorama seam and
                // toward the zenith instead of stretching the sea over the poles.
                upper.x = frac(upper.x-_WindDrift.x*.000003);
                float seam = smoothstep(.424,.5,abs(upper.x-.5));
                float3 sky = tex2Dlod(_Surface,float4(upper,0,0)).rgb;
                sky = lerp(sky,tex2Dlod(_Surface,float4(upper.x-.354,upper.y,0,0)).rgb,StormMask(upper));
                sky = lerp(sky,tex2Dlod(_Surface,float4(.001,upper.y,0,0)).rgb,seam);
                if (offshore<1)
                {
                    float3 local = tex2Dlod(_Surface,float4(uv,0,0)).rgb;
                    local = lerp(local,tex2Dlod(_Surface,float4(uv.x-.354,uv.y,0,0)).rgb,StormMask(uv));
                    float edge = smoothstep(.425,.5,abs(uv.x-.5));
                    local = lerp(local,tex2Dlod(_Surface,float4(.001,uv.y,0,0)).rgb,edge);
                    sky = lerp(local,sky,offshore);
                }
                sky = lerp(sky,float3(.009,.018,.027),smoothstep(.88,1,ray.y));
                return StormTint(sky)*(1.18+_SheetFlash*1.9) + _SheetFlash*float3(.09,.13,.18);
            }

            float3 Stars(float3 direction)
            {
                float3 lattice = direction*389;
                float3 delta = frac(lattice)-.5;
                float light = smoothstep(.994,.99999,Field(floor(lattice)));
                float dust = .0011*exp2(-32*abs(dot(direction,float3(.478,.748,-.462))));
                return float3(.0003,.0006,.0013) + light*exp2(-24*dot(delta,delta))*.61 + dust;
            }

            float3 Limb(float world)
            {
                return lerp(float3(.15,.42,.82),float3(.94,.48,.17),world);
            }

            // Intersect the actual sphere at the same tangent bearing as the
            // navigation reticle. Its angular radius is sin(radius)/unit distance.
            float3 Planet(float3 sky, float3 ray, float4 disc, float world)
            {
                float cosine = dot(ray,disc.xyz);
                if (disc.w<=0 || cosine<=0) return sky;
                float radial = length(cross(ray,disc.xyz))/disc.w;
                float edge = min(.35,1.16/max(1,disc.w*_ScreenParams.y));
                if (radial > 1.125+edge) return sky;
                float z = sqrt(saturate(1-radial*radial));
                float3 localNormal = normalize((cosine*ray-disc.xyz)/disc.w-ray*z);
                // Both worlds use Orbit.PlanetFrame. The same coastline stays
                // under the ship as its tangent frame changes at insertion.
                float3 n = PlanetVector(localNormal);
                float3 p = (n-float3(0,1,0))*Radius;
                float3 q = Domain(p,world);
                float mass = Continent(q);
                float3 r = RotateBand(q);
                float bays = Field(RotateBand(r)*.00047)-.5;
                float chain = Field(r*.00115+float3(19,37,61));
                float ground = 172*(mass-lerp(.559,.505,world)+.066*bays+.024*(chain-.5));
                float relief = Field(RotateBand(q)*.000064);
                float3 ocean = lerp(float3(.007,.032,.076),float3(.007,.095,.075),world);
                float3 terrain = TerrainPalette(mass,ground,relief,world)*(.52+.42*relief);
                float3 globe = lerp(ocean,terrain,smoothstep(-2,2,ground));
                float3 layer = q*.000005+_Time.y*float3(.00009,.000021,.00012);
                float4 bands = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,layer,0);
                float storm = Field(RotateBand(q)*.000016+bands.r);
                float cloud = smoothstep(.404+.06*world,.73,storm*.33+bands.g*.30+bands.a*.37);
                globe = lerp(globe,lerp(float3(.72,.81,.94),float3(.92,.79,.61),world),cloud*.93);
                float light = dot(n,normalize(float3(-.82,.53,-.42)-.34*PlanetVector(disc.xyz)));
                float sunlit = smoothstep(-.12,.18,light);
                float3 lit = globe*(.038+1.26*sunlit*max(light,0));
                float glow = .11+.89*smoothstep(-.34,.18,light);
                lit += Limb(world)*(.052+.54*pow(saturate(1-z),3))*glow;
                float mask = 1-smoothstep(1-edge,1+edge,radial);
                return lerp(sky,lit,mask)+Limb(world)*.32*glow*exp2(-abs(radial-1)*81);
            }

            float3 Atmosphere(float3 ray, float3 direction, float horizon)
            {
                float3 upper = lerp(float3(.023,.087,.23),float3(.156,.142,.104),_WorldVariant);
                if (_Flight>0)
                    upper = lerp(upper,Planet(Stars(direction),ray,_PlanetTarget,1-_WorldVariant),_Flight);
                float3 haze = lerp(float3(.34,.49,.71),float3(.51,.34,.22),_WorldVariant);
                haze = lerp(haze,Limb(_WorldVariant)*.78,_Flight);
                float sun = pow(saturate(dot(direction,Sun)),40);
                return lerp(upper,haze,exp2(-horizon*lerp(4,58,_Flight))) +
                    float3(1,.77,.45)*sun*(1-_Flight)*.41;
            }

            // Clip the view ray against both boundaries of a finite spherical
            // cloud volume. This also handles looking out from inside a cloud.
            float2 LayerPath(float rayY, float height, float bottom, float top, float ground)
            {
                float b = rayY*(Radius+height);
                float outer = b*b-(height-top)*(2*Radius+height+top);
                if (outer<0) return 0;
                float finish = sqrt(outer)-b;
                float start = 0;
                if (height>top) start = Intersection(rayY,height,top);
                float inner = Intersection(rayY,height,bottom);
                if (height<bottom) start = inner;
                else if (inner>0) finish = min(finish,inner);
                if (ground>0) finish = min(finish,ground);
                if (start<0 || finish<=start) return 0;
                return float2(start,min(finish-start,24000));
            }

            float4 NoiseVolume(float3 p,float mip)
            {
                return SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,p,mip);
            }

            float3 CloudVolume(float3 sky, float3 origin, float3 direction, float rayY, float height, float ground)
            {
                float bottom = max(240,_CloudLayer.x);
                float top = max(bottom+450,_CloudLayer.y);
                float2 path = LayerPath(rayY,height,bottom,top,ground);
                if (path.y<=.01) return sky;

                float3 wind = PlanetVector(_WindDrift.xyz);
                float3 evolution = _Time.y*float3(1.45,.64,-.88);
                float3 reference = Domain(origin,_WorldVariant)-wind;
                float3 centre = reference+direction*(path.x+path.y*.5);
                // Weather fronts span tens to hundreds of kilometres. Use a
                // non-periodic spherical field to group the small convective cells.
                float3 sector = RotateBand(centre);
                float large = Field(sector*.000009+float3(2,0,0));
                float band = Field(RotateBand(sector)*.000032+large*1.62);
                float localCell = Field(centre*.000108+band*.81);
                float regional = smoothstep(.34,.70,.56*large+.29*band+.15*localCell-.047*_WorldVariant);
                float densityBias = lerp(.51*_CloudLayer.z+.21*regional,regional,smoothstep(800,14100,path.x));
                float illumination = smoothstep(-.24,.36,dot(normalize(origin+float3(0,Radius,0)),Sun));
                float phase = saturate(.5+.5*dot(direction,Sun));
                float orbital = smoothstep(9000,42000,path.x);
                float steps = path.x>42000 ? 5 : path.x>11000 ? 8 : height<260 ? 10 : 16;
                float stepSize = path.y/steps;
                float sigma = min(stepSize,565);
                float trans = 1;
                float3 scatter = 0;
                float mip = clamp(log2(max(.1,path.x/_ScreenParams.y*.0028)),0,2.5);
                float3 lightColor = lerp(float3(.96,.98,1),float3(1,.77,.52),_WorldVariant);
                float3 ambient = lerp(float3(.039,.068,.107),float3(.101,.067,.044),_WorldVariant);
                float shade = smoothstep(bottom*.64,top+560,height);
                [loop]
                for(int i=0;i<(int)steps;i++)
                {
                    float distanceAlong = path.x+(i+.5)*stepSize;
                    float radial = distanceAlong*(distanceAlong+2*(Radius+height)*rayY);
                    float y = height + radial/(sqrt(max(0,(Radius+height)*(Radius+height)+radial))+Radius+height);
                    float vertical = saturate((y-bottom)/(top-bottom));
                    float envelope = smoothstep(0,.19,vertical)*(1-smoothstep(.58,1,vertical));
                    float3 p = reference+direction*distanceAlong-evolution*vertical;
                    float3 co = RotateBand(p)/41300;
                    float3 wide = RotateBand(p)/527000 + .013*float3(localCell,band,large);
                    float4 shape = orbital < 1 ? NoiseVolume(co,0) : 0;
                    if (orbital>0) shape = lerp(shape,NoiseVolume(wide,0),orbital);
                    float3 warp = .034*shape.arg+evolution*.00025;
                    float3 fine = RotateBand(co)*5.39+warp;
                    float3 broad = RotateBand(wide)*4.41+warp;
                    float4 lobes = orbital < 1 ? NoiseVolume(fine,mip) : 0;
                    if (orbital>0) lobes = lerp(lobes,NoiseVolume(broad,mip),orbital);
                    float body = .32*shape.r + .21*shape.g + .10*shape.a + .24*lobes.g + .13*lobes.r;
                    float density = body-.528 + .31*(densityBias-.54) + .24*(envelope-.70);
                    if (density<=-.056) continue;
                    float4 carving = orbital < 1 ? NoiseVolume(RotateBand(fine)*5.81-evolution*.001,mip) : 0;
                    if (orbital>0) carving = lerp(carving,NoiseVolume(RotateBand(broad)*6.32-evolution*.001,mip),orbital);
                    density += (carving.g-.53)*.15 + (.24-carving.b)*.071 + (carving.r-.50)*.082*orbital;
                    density = saturate(density*4.21)*envelope;
                    if (density<.004) continue;

                    // Sample towards the sun for local occlusion. Integrate
                    // source radiance front to back using Beer attenuation.
                    float3 lightRay = RotateBand(RotateBand(Sun))*.058;
                    float4 lit = orbital<1 ? NoiseVolume(fine+lightRay,mip) : 0;
                    if (orbital>0) lit = lerp(lit,NoiseVolume(broad+lightRay,mip),orbital);
                    float occlusion = (.64*lit.g+.36*lit.r)*2.6 + .85*density + orbital*(carving.a-.5)*.57;
                    float exposure = exp2(-occlusion*(1.53-vertical));
                    float silver = pow(phase,13)*(.33+.37*vertical);
                    float3 source = ambient*(.59+.90*vertical) +
                        lightColor*(exposure*(.46+.72*vertical+silver)+.07*vertical);
                    source *= (.44+.56*illumination)*(.36+.64*shade);
                    source += min(1,_SheetFlash)*float3(.11,.16,.22)*(.55+lobes.a);
                    float fade = exp2(-sigma*density*.0021);
                    scatter += trans*(1-fade)*source;
                    trans *= fade;
                    if (trans < .047) break;
                }
                float3 clouds = sky*trans + scatter;
                clouds = lerp(sky,clouds,lerp(1,.23+.77*regional,orbital));
                // A distant cyclone contributes fine structure in a single
                // geographical basin, outside the close volumetric layer.
                if (orbital>0 && _WorldVariant<.5)
                {
                    float perspective = max(72000,153000+centre.z);
                    float2 uv = float2(.607+centre.x/(2.24*perspective),.475-59000/perspective);
                    float width = min(min(uv.x,1-uv.x),min(uv.y-.012,.473-uv.y));
                    float basin = smoothstep(.002,.078,width)*(1-smoothstep(500000,900000,length(centre)));
                    basin *= smoothstep(14000,66000,height);
                    if (basin>0)
                    {
                        float3 detail = tex2Dlod(_Space,float4(saturate(uv),0,0)).rgb;
                        clouds = lerp(clouds,detail*(.46+.87*illumination),.55*basin);
                    }
                }
                float cover = lerp(.56,1,smoothstep(260,1600,height));
                return lerp(sky,clouds,cover);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 ray = normalize(Tangent(input.dir));
                float3 direction = PlanetVector(ray);
                if (_PlanetDeparture.w>0)
                {
                    float3 sky = Planet(Stars(direction),ray,_PlanetDeparture,_WorldVariant);
                    return half4(Planet(sky,ray,_PlanetTarget,1-_WorldVariant),1);
                }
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
                else color = Atmosphere(ray,direction,max(0,horizon));

                float clear = smoothstep(360,2120,height);
                if (clear<1)
                {
                    float marine = lerp(1,.76,_FlightPosition.w);
                    float weight = (1-clear)*smoothstep(-.028,.001,horizon);
                    color = lerp(color,Storm(ray),weight*marine);
                }

                // Scatter at the distant limb first. Nearby clouds should pass
                // continuously across it, including while the camera is inside one.
                float3 haze = lerp(float3(.34,.49,.71),float3(.51,.34,.22),_WorldVariant);
                haze = lerp(haze,Limb(_WorldVariant)*.78,_Flight);
                color = lerp(color,haze,clear*exp2(-abs(horizon)*lerp(7,30,_Flight)));
                float3 background = color;
                color = CloudVolume(color,origin,direction,ray.y,height,d);
                float above = smoothstep(_CloudLayer.y+120,_CloudLayer.y+3300,height);
                color = lerp(color,background,above*(1-smoothstep(.002,.061,-horizon)));
                color += Limb(_WorldVariant)*.84*exp2(-abs(horizon)*189)*_Flight;
                float immersion = smoothstep(.02,.68,-signedHeight);
                float3 brine = float3(.003,.039,.071)*(.28+.72*saturate(ray.y+.42));
                return half4(lerp(color,brine,immersion),1);
            }
            ENDHLSL
        }
    }
}

Shader "Heliopause/Horizon"
{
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
            float4 _PlanetTarget, _PlanetDeparture;
            #include "AerialPerspective.hlsl"
            float4 _FlightPosition;
            float _Flight;
            static const float Radius = 1700000;

            struct Varyings { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            Varyings Vert(float3 v : POSITION)
            {
                Varyings o;
                o.pos = TransformObjectToHClip(v);
                o.dir = v;
                return o;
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

            #include "TerrainNoise.hlsl"
            #include "Geology.hlsl"
            #include "CloudBanks.hlsl"
            #include "../Shore/SeaOptics.hlsl"

            // Work in the same tangent metres as the displaced patch. Derive
            // position from the local ray to retain precision on the far side
            // of the planet, where geocentric floats can be 25 cm apart.
            float3 TangentSea(float3 view, float distanceToSea, float pixel, float depth,
                              float3 minerals, float3 illumination, float shade, float3 position)
            {
                float3 up = cross(_SphereNorth.xyz,_SphereEast.xyz);
                float3 v = float3(dot(view,_SphereEast.xyz),dot(view,up),dot(view,_SphereNorth.xyz));
                float2 p = AirTangent(_WorldSpaceCameraPos).xz-v.xz*distanceToSea;
                float3 exposure;
                Tide(p,exposure);
                float3 wave = SeaPackets(p,pixel,depth,exposure.x,distanceToSea,position);
                SeaSkin skin = WaterFacet(p,wave,pixel,0);
                float broad = smoothstep(360,2900,distanceToSea);
                float3 ambient = lerp(GroundLight(),illumination,broad);
                float3 sky = WaterSky(skin,reflect(-v,skin.n),ambient);
                float3 sun = float3(dot(_SunObserver.xyz,_SphereEast.xyz),dot(_SunObserver.xyz,up),
                                    dot(_SunObserver.xyz,_SphereNorth.xyz));
                float3 light = SolarTint(sun.y,Aerosol(_WorldVariant))*_LocalSun.y*_LocalSun.z
                             *(1-.68*lerp(_LocalSun.w,shade,broad))*lerp(.73,1.66,smoothstep(-.03,.36,sun.y));
                float surf = (1-smoothstep(.02,1.45,depth+wave.x))*(.33+.25*skin.cells);
                return WaterRadiance(skin,v,sun,light,ambient,minerals,sky,depth+wave.x,surf);
            }

            TEXTURE2D(_ShelfRelief); SAMPLER(sampler_ShelfRelief);
            float _ShelfWidth;

            float3 SurfaceColor(float3 p, float3 normal, float3 view, float distanceToSea, float height, float world)
            {
                float3 q = Domain(p,world);
                float mass = Continent(q);
                // Account for foreshortening along the limb. Keep the cap
                // small enough to retain elongated bays at an oblique angle.
                float incidence = saturate(dot(normal,view));
                float footprint = distanceToSea / max(1,_ScreenParams.y) * rsqrt(max(.14,incidence));
                float3 east = ddx(p), north = ddy(p);
                float span = sqrt(max(dot(east,east),dot(north,north)));
                footprint = clamp(span,.74*footprint,2.5*footprint);
                // The regional mesh displaces vertices along the local normal.
                // A sea-level projection instead moves a 100 m ridge sideways
                // by 173 m at a 30 degree approach. Trace back up the sightline
                // to its broad relief, then resolve fine erosion at the new site.
                // Filter the first sample to keep scree from folding the image.
                float reliefWeight = smoothstep(.08,.35,incidence)
                    * smoothstep(280,1150,distanceToSea)*(1-smoothstep(23000,64000,distanceToSea));
                [branch] if (reliefWeight>0)
                {
                    float broadHeight = Ground(q,mass,world,max(48,footprint))+.13;
                    float offset = max(0,broadHeight)*reliefWeight/max(.23,incidence);
                    float3 shift = (view-normal*incidence)*offset;
                    p += shift;
                    q = Domain(p,world);
                }
                float ridge = Field(q*.0151);
                float ground = Ground(q,mass,world,footprint)+.13;
                if (world < .5 && dot(p,p) < .25*_ShelfWidth*_ShelfWidth)
                {
                    float2 uv = p.xz/_ShelfWidth+.5;
                    uint width, rows;
                    _ShelfRelief.GetDimensions(width,rows);
                    float mip = log2(max(1,footprint*width/_ShelfWidth));
                    float shelf = SAMPLE_TEXTURE2D_LOD(_ShelfRelief,sampler_ShelfRelief,uv,mip).r;
                    // The surveyed floor ends under the sea. Blend its depth
                    // there, so no circular cut in the shallow-water colour survives.
                    float edge = smoothstep(.29,.5,length(p)/_ShelfWidth)*(1-smoothstep(-6,-.3,shelf));
                    ground = lerp(shelf,ground,max(edge,smoothstep(.15,.5,footprint/_ShelfWidth)));
                }
                float3 basinPoint = RotateBand(q);
                float strata = Field(basinPoint*.00027);
                float detail = lerp(strata,Field(RotateBand(basinPoint)*.000037+strata*.22),
                    smoothstep(6000,60000,distanceToSea));
                float surf = 1-smoothstep(0,7,abs(ground));
                float nearSea = 1-smoothstep(1700,10500,distanceToSea);
                float shallow = smoothstep(-26,1,ground)*(.19+.81*nearSea);
                float3 water = lerp(float3(.006,.020,.041),float3(.018,.077,.097),shallow);
                water = lerp(water,lerp(float3(.004,.055,.050),float3(.024,.199,.147),shallow),world);
                float3 minerals = world == _WorldVariant ? _SeaMinerals.rgb : _FarSeaMinerals.rgb;
                float shelfTone = Field(RotateBand(basinPoint)*.00061+.33*strata);
                shelfTone = lerp(shelfTone,.5,smoothstep(350,1400,footprint));
                water *= (.75+.31*detail+.31*shelfTone)*minerals;
                // Once individual crests are unresolved only broad variations
                // in surface roughness and sediment colour remain visible.
                float plume = Field(basinPoint*.0026+.69*shelfTone);
                plume = lerp(plume,.5,smoothstep(65,345,footprint));
                float silt = saturate(.44+plume-.47*shelfTone);
                water += shallow*nearSea*silt*lerp(float3(.004,.022,.027),float3(.016,.047,.024),world);
                float3 axis = SolarDirection(world);
                float elevation = dot(normal,axis);
                float illumination = Insolation(normal,world);
                float3 tint = SolarTint(elevation,Aerosol(world));
                float alignment = saturate(dot(reflect(-view,normal),axis));
                float width = .021+.037*shelfTone+.017*plume;
                float glint = width/(width+1-alignment);
                water += tint*glint*glint*(.009/width)*smoothstep(.008,.13,elevation)
                      * saturate(illumination);
                float skyReflection = pow(1-incidence,4)*nearSea;
                water = lerp(water,_MarineFog.rgb,.49*skyReflection);
                // Retain the same material, surface normal and irradiance as
                // the outer mesh. Only unresolved slopes use relief shading.
                float distant = smoothstep(5150,17200,distanceToSea);
                float outcrop = .52+.35*detail+.29*abs(ridge-.5)*lerp(1,nearSea,distant);
                float3 rock = RegionalPalette(q,TerrainPalette(mass,ground,detail,world),ground);
                rock = ShelfTint(p,world)*Bedrock(q,rock,ground,footprint)*outcrop;
                float rift = Field(RotateBand(basinPoint)*.00051+detail*.41);
                float relief = lerp(Field(RotateBand(q)*.00097),strata,smoothstep(6000,54000,distanceToSea))-.5;
                float2 rise = float2(ddx(ground),ddy(ground));
                float3 dX = ddx(p)+normal*rise.x;
                float3 dY = ddy(p)+normal*rise.y;
                float3 raised = SafeNormalize(cross(dX,dY));
                raised = dot(raised,normal)<0 ? -raised : raised;
                float slope = saturate(dot(normal,raised));
                float facing = dot(raised,axis);
                float hills = clamp((facing-elevation)*(1.5+smoothstep(26,225,footprint)*5),-.37,.38);
                rock *= lerp(1,(.88+.23*rift+.13*abs(rift*2-1))*(.94+relief*(.32+.56*nearSea)+hills),distant);
                // An unresolved stand still colours the low, sheltered soil.
                // Integrate the same crown density used at the mesh boundary.
                float habitat = smoothstep(.40,.60,ground)*(1-smoothstep(44,49,ground))
                    *smoothstep(.92,.95,slope)*(1-smoothstep(11,120,footprint));
                float wet = .45*WeatherDomain(world).w+.31*shelfTone+.24*plume-.28*abs(normal.x);
                float grove = smoothstep(.29,.63,wet)*(1-smoothstep(.59,.83,rift));
                float3 leaves = lerp(float3(.053,.122,.084),float3(.43,.094,.032),world);
                rock = lerp(rock,leaves,.26*habitat*grove);
                rock = lerp(rock,float3(.64,.75,.82),smoothstep(.72,.93,abs(normal.x)+relief*.11)*(1-world));
                float shoreWidth = lerp(.28,1.6,smoothstep(.9,12,footprint));
                // A pixel straddling a steep coastal ridge sees both land and
                // water. Integrate that coverage before the ridge disappears.
                shoreWidth = max(shoreWidth,min(28,.72*length(rise))*smoothstep(8,54,footprint));
                float land = smoothstep(-shoreWidth,shoreWidth,ground);
                float3 color = lerp(water,rock,land);
                color += float3(.014,.026,.034)*surf*(.32+.44*plume)*nearSea;
                float extinction = distanceToSea * _MarineFog.w;
                float marineHaze = 1-exp(-min(36,extinction*extinction));
                // Trace the light towards the base of the cloud layer. Shadows
                // move across islands rather than staying under the observer.
                float shade = 0;
                if (footprint<2600 && elevation>.016)
                {
                    float localBase = lerp(_CloudLayer.x,_CloudLayer.y,.26);
                    float layer = lerp(localBase,2030,smoothstep(2400,12000,distanceToSea));
                    float above = max(0,layer-max(0,ground));
                    float3 projected = p+(axis-elevation*normal)*(above/max(.14,elevation));
                    float4 weather = WeatherDomain(world);
                    float3 column = projected+weather.xyz;
                    float4 front = Front(column,weather.w,Circulation(normal,column,world),footprint);
                    shade = CloudShade(column,front,footprint,world);
                }
                float direct = smoothstep(-.02,.13,elevation)*saturate(.32+1.20*elevation);
                float3 bounce = SkyIllumination(elevation)*(.36+.21*saturate(elevation));
                float3 incident = bounce+tint*direct*illumination*(.70-.55*shade);
                incident += float3(.013,.018,.032);
                float3 lighting = lerp(GroundLight(),incident,smoothstep(260,1350,distanceToSea));
                float3 local = TerrainLight(facing);
                color *= lerp(lighting,local,land*(1-distant));
                // Weather keeps the spectrum available to 6.5 km. The
                // independent slant cutoff also covers grazing surface views.
                float weight = (1-smoothstep(2700,6400,height))*(1-smoothstep(4900,15700,distanceToSea));
                float3 ray = view*distanceToSea;
                float pixel = max(length(ddx(ray)),length(ddy(ray)));
                weight *= (1-smoothstep(5,16,pixel))*(1-land);
                [branch] if (weight>0 && _Swell[0].w>0 && world==_WorldVariant)
                    color = lerp(color,TangentSea(view,distanceToSea,pixel,-ground,minerals,incident,shade,p),weight);
                return lerp(color,_MarineFog.rgb,marineHaze);
            }


            // The photosphere is resolved at its physical angular size.
            // Chord distance keeps the limb stable near the centre of the disc.
            float3 Starlight(float3 ray, float air, float dust)
            {
                float radius = _SunObserver.w;
                if (radius<=0 || dot(ray,_SunObserver.xyz)<=0) return 0;
                float3 radial = cross(ray,_SunObserver.xyz);
                float r = length(radial)/radius;
                if (r>42) return 0;
                float edge = clamp(.67/(radius*max(1,_ScreenParams.y)),.00026,.66);
                float mask = 1-smoothstep(1-edge,1+edge,r);
                float mu = sqrt(saturate(1-r*r));
                float3 chromosphere = float3(1,.38,.105);
                float3 photosphere = lerp(float3(1,.70,.39),float3(1,.96,.88),mu);
                float resolved = smoothstep(.014,.132,radius);
                if (resolved>0 && r<1.33)
                {
                    float3 surface = (dot(ray,_SunObserver.xyz)*ray-_SunObserver.xyz)/radius-ray*mu;
                    float3 flow = RotateBand(surface)*.73+float3(.003,.002,-.004)*_Time.y;
                    float4 convection = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,flow,0);
                    float4 fine = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
                        RotateBand(flow)*4.63+.032*convection.arg,0);
                    float gas = saturate(.56*convection.g+.28*fine.g+.16*fine.r);
                    float3 cells = lerp(float3(.49,.13,.035),float3(1.18,1.05,.77),smoothstep(.23,.74,gas));
                    photosphere *= lerp(float3(1,1,1),cells,resolved);
                    chromosphere *= lerp(1,.56+gas,resolved);
                }
                float limb = exp2(-abs(r-1)*14);
                float3 corona = chromosphere*(.47*limb+.35*exp2(-1.71*r));
                corona += float3(1,.86,.66)*(.57/(1+1.68*r*r)+.016*exp2(-.17*r));
                // The wider halo is scattered light. Rain and cloud water
                // extinguish the direct beam before the volumetric pass.
                float extinction = 1-air*.88*_LocalSun.w;
                float3 beam = lerp(float3(1,1,1),SolarTint(_LocalSun.x,dust),air);
                corona *= 1-.84*resolved*mask;
                float3 core = mask*photosphere*lerp(1.34+1.97*mu,.84+.32*mu,resolved);
                return (core+corona*(1+air*1.38))*beam*extinction;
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
                return lerp(float3(.15,.42,.82),float3(.94,.48,.17),Aerosol(world));
            }

            // A grazing column through an exponential atmosphere. At the
            // tangent the two sides meet at unit optical weight. Above it
            // molecules persist beyond the much thinner warm aerosol layer.
            float3 OrbitalAir(float3 behind, float3 ray, float3 normal, float cosine,
                              float altitude, float world)
            {
                float dust = Aerosol(world);
                float3 axis = SolarDirection(world);
                float sunY = dot(normal,axis);
                float power = saturate(Insolation(normal,world));
                float sunward = saturate(dot(ray,axis));
                float forward = .045/(.045+1-sunward);
                float air = exp2(-altitude/lerp(5500,4350,dust));
                float slant = rsqrt(1+175*cosine*cosine);
                float low = exp2(-altitude/1720)*slant;
                float high = saturate(altitude/40000);
                float day = smoothstep(-.14,.12,sunY+.09*high);
                float dusk = exp2(-abs(sunY+.038+.09*high)*21);
                float3 blue = lerp(float3(.056,.238,.72),float3(.57,.223,.092),dust);
                float3 pearl = lerp(float3(.59,.86,.99),float3(.98,.69,.43),dust);
                float3 scatter = lerp(blue,pearl,low)*day*(.65+.27*slant);
                scatter += float3(1,.315,.084)*dusk*(.34+.51*low);
                scatter += SolarTint(sunY,dust)*day*(forward*forward)*(.17+.85*low);
                scatter *= .09+.91*power;
                return lerp(behind,scatter+float3(.001,.002,.005),air*slant);
            }

            // Intersect the actual sphere at the same tangent bearing as the
            // navigation reticle. Its angular radius is sin(radius)/unit distance.
            float4 Planet(float3 ray, float4 disc, float world)
            {
                float cosine = dot(ray,disc.xyz);
                if (disc.w<=0 || cosine<=0) return 0;
                float radial = length(cross(ray,disc.xyz))/disc.w;
                float edge = min(.35,1.16/max(1,disc.w*_ScreenParams.y));
                if (radial > 1.125+edge) return 0;
                float z = sqrt(saturate(1-radial*radial));
                float3 localNormal = normalize((cosine*ray-disc.xyz)/disc.w-ray*z);
                // Both worlds use Orbit.PlanetFrame. The same coastline stays
                // under the ship as its tangent frame changes at insertion.
                float3 n = PlanetVector(localNormal);
                float3 p = (n-float3(0,1,0))*Radius;
                float3 q = Domain(p,world);
                float mass = Continent(q);
                float footprint = Radius/max(1,disc.w*_ScreenParams.y);
                float ground = Ground(q,mass,world,footprint);
                float relief = Field(RotateBand(q)*.000064);
                float3 sea = world == _WorldVariant ? _SeaMinerals.rgb : _FarSeaMinerals.rgb;
                float3 ocean = sea*lerp(float3(.007,.032,.076),float3(.007,.095,.075),world);
                ocean *= .83+.39*relief+.41*smoothstep(-31,2,ground);
                float3 terrain = RegionalPalette(q,TerrainPalette(mass,ground,relief,world),ground)*(.52+.42*relief);
                float3 globe = lerp(ocean,terrain*ShelfTint(p,world),smoothstep(-2,2,ground));
                float light = dot(n,SolarDirection(world));
                float direct = smoothstep(-.03,.083,light)*max(light,0)*Insolation(n,world);
                float3 lit = globe*(.017+1.35*direct*SolarTint(light,Aerosol(world)));
                float3 direction = PlanetVector(ray);
                lit = OrbitClouds(lit,n,p,direction,world,footprint);
                float mask = 1-smoothstep(1-edge,1+edge,radial);
                float altitude = max(0,radial-1)*Radius;
                float3 atmosphere = OrbitalAir(lit*mask,direction,n,z,altitude,world);
                return float4(atmosphere,max(mask,exp2(-altitude/4700)));
            }

            float3 Atmosphere(float3 direction, float horizon, float world, float solarY, float vacuum)
            {
                float dust = Aerosol(world);
                float3 upper = lerp(float3(.023,.087,.23),float3(.156,.142,.104),dust);
                upper *= SkyIllumination(solarY);
                if (vacuum>0) upper = lerp(upper,Stars(direction),vacuum);
                float3 haze = lerp(float3(.34,.49,.71),float3(.51,.34,.22),dust);
                haze = lerp(haze,Limb(world)*.78,vacuum)*SkyIllumination(solarY);
                float cosine = saturate(dot(direction,_SunObserver.xyz));
                float aureole = pow(cosine,40)*smoothstep(-.178,.05,solarY);
                return lerp(upper,haze,exp2(-horizon*lerp(4,58,vacuum))*(1-vacuum)) +
                    SolarTint(solarY,dust)*aureole*(1-vacuum)*.48;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 ray = normalize(AirTangent(input.dir));
                float3 direction = PlanetVector(ray);
                float3 eye = AirTangent(_WorldSpaceCameraPos);
                float seaDepth = dot(_WaterPlane,float4(_WorldSpaceCameraPos,1));
                float height = max(.03,dot(_WaterPlane.xyz,_WaterPlane.xyz)>.5 ?
                    seaDepth : _FlightPosition.y+eye.y+.13);
                float3 origin = _SphereOrigin.xyz + PlanetVector(float3(eye.x,height,eye.z));
                float rayY = ray.y;
                float world = _WorldVariant;
                float4 other = _PlanetTarget;
                // At low altitude the navigation target is asleep. The other
                // planet still occults the star, including during eclipses.
                if (other.w<=0 && _PlanetDeparture.w<=0)
                {
                    float3 separation = world>.5 ? _TransitB.xyz : _TransitA.xyz;
                    float3 delta = separation-origin/Radius-float3(0,1,0);
                    float3 tangent = float3(dot(delta,_SphereEast.xyz),
                        dot(delta,cross(_SphereNorth.xyz,_SphereEast.xyz)),dot(delta,_SphereNorth.xyz));
                    if (dot(tangent,tangent)>1) other = float4(tangent,1)/length(tangent);
                }
                float detail = 1;
                float4 primary = 0;

                // Use the same spherical ray and weather on both sides of
                // orbital capture. Only distant worlds use the small-disc LOD.
                if (_PlanetDeparture.w>0)
                {
                    bool arriving = _PlanetTarget.w > _PlanetDeparture.w;
                    primary = arriving ? _PlanetTarget : _PlanetDeparture;
                    other = arriving ? _PlanetDeparture : _PlanetTarget;
                    world = arriving ? 1-world : world;
                    detail = smoothstep(.18,.47,primary.w);
                    float radius = Radius/primary.w;
                    origin = -radius*PlanetVector(primary.xyz)-float3(0,Radius,0);
                    height = max(.03,radius-Radius);
                    rayY = -dot(primary.xyz,ray);
                }

                // Composite both distant bodies back to front. Keeping one
                // dynamic loop avoids triplicating all terrain and weather
                // evaluations in the Metal compiler.
                float4 companion = 0;
                float4 discs = 0;
                int count = detail < 1 ? 2 : 1;
                [loop]
                for (int i=0; i<count; ++i)
                {
                    float4 body = Planet(ray,i==0 ? other : primary,i==0 ? 1-world : world);
                    if (i==0) companion = body;
                    discs = body + discs*(1-body.a);
                }
                float3 distant = 0;
                if (detail<1)
                {
                    distant = discs.rgb + (Stars(direction)+Starlight(direction,0,0))*(1-discs.a);
                    if (detail<=0) return half4(distant,1);
                }

                // Scale limb scattering with projected radius. Using raw
                // elevation here floods a receding disc with horizon haze.
                float cosLimb = sqrt(height*(height+2*Radius))/(Radius+height);
                float range = 1+height/Radius;
                float horizon = (rayY+cosLimb)*max(1,cosLimb*range*range);
                float d = Intersection(rayY,height,0);
                float3 eyeNormal = normalize(origin+float3(0,Radius,0));
                float3 axis = SolarDirection(world);
                float solarY = dot(eyeNormal,axis);
                float orbital = smoothstep(10500,39000,height);
                float vacuum = max(_Flight,orbital);
                float3 surfaceNormal = eyeNormal;
                float3 color;
                if (d>0)
                {
                    float3 p = origin+direction*d;
                    surfaceNormal = (p+float3(0,Radius,0))/Radius;
                    color = SurfaceColor(p,surfaceNormal,-direction,d,height,world);
                }
                else color = Atmosphere(direction,max(0,horizon),world,solarY,vacuum);

                float clear = smoothstep(360,2120,height);
                float marineWeight = (1-clear)*smoothstep(-.028,0,horizon);
                float3 marine = _MarineFog.rgb;
                if (marineWeight>0 && horizon>0)
                    marine = lerp(marine,MarineSky(ray,0),smoothstep(0,.13,horizon));

                // Scatter at the distant limb first. Nearby clouds should pass
                // continuously across it, including while the camera is inside one.
                float3 haze = lerp(float3(.34,.49,.71),float3(.51,.34,.22),Aerosol(world));
                // Evaluate the solar altitude at the far tangent point. This
                // gives the limb a twilight arc even if the ship is in darkness.
                float3 tangentNormal = normalize(eyeNormal-min(0,rayY)*direction*.9999);
                float terminator = dot(tangentNormal,axis);
                float twilight = exp2(-abs(terminator+.025)*19);
                float3 rim = Limb(world)*SkyIllumination(terminator);
                rim += float3(1,.23,.039)*twilight*(.33+.55*_Flight);
                haze = lerp(haze*SkyIllumination(terminator),rim*.78,_Flight);
                // At the tangent point the two weights sum to one. A second
                // independent lerp would expose the hard edge of the planet
                // through the mist halfway up to the cloud base.
                float rimWeight = clear*exp2(-abs(horizon)*(lerp(10,30,vacuum)+310*orbital));
                color = color*(1-marineWeight-rimWeight)+marine*marineWeight+haze*rimWeight;
                if (d<=0)
                {
                    float openSky = smoothstep(.02,.39,rayY)*(1-.70*_LocalSun.w);
                    float dark = smoothstep(.061,.31,-solarY);
                    float obscured = smoothstep(.09,.24,solarY)*(1-_LocalSun.z);
                    color *= 1-(1-vacuum)*.77*obscured;
                    color += Stars(direction)*openSky*dark*(1-vacuum)*.62;
                    float3 sky = color;
                    color += Starlight(direction,1-vacuum,Aerosol(world));
                    float visibility = lerp(openSky*(.31+.41*max(dark,obscured)),1,vacuum);
                    float3 foreground = companion.rgb + color*(1-companion.a);
                    float occultation = (1-vacuum)*companion.a;
                    color = lerp(lerp(color,sky,occultation),foreground,visibility);
                }
                float3 background = color;
                color = CloudVolume(color,origin,direction,rayY,height,d,world,input.pos.xy);
                float above = smoothstep(_CloudLayer.y+120,_CloudLayer.y+3300,height);
                float layerEdge = lerp(.061,.010,orbital);
                color = lerp(color,background,above*(1-smoothstep(0,layerEdge,-horizon)));
                if (orbital>0 && rayY<0)
                {
                    float altitude = d>0 ? 0 : max(0,(Radius+height)*length(cross(eyeNormal,direction))-Radius);
                    float incidence = d>0 ? saturate(-dot(surfaceNormal,direction)) : 0;
                    float3 local = d>0 ? surfaceNormal : tangentNormal;
                    float3 scattered = OrbitalAir(color,direction,local,incidence,altitude,world);
                    color = lerp(color,scattered,orbital);
                }
                float depth = d>0 ? d : 1600;
                float extinction = depth*_MarineFog.w;
                float fog = (1-exp(-min(36,extinction*extinction)))*smoothstep(0,.13,-horizon);
                color = AirColumn(color,origin,direction,rayY,height,depth,fog);
                float immersion = smoothstep(.02,.68,-seaDepth);
                float3 brine = float3(.003,.039,.071)*(.28+.72*saturate(ray.y+.42));
                return half4(lerp(distant,lerp(color,brine,immersion),detail),1);
            }
            ENDHLSL
        }
    }
}

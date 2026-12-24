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
            float4 _FlightPosition, _FlightRotation, _WaterPlane;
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

            float3 Tangent(float3 v)
            {
                float3 q = _FlightRotation.xyz;
                return v + 2 * cross(q, cross(q, v) + _FlightRotation.w * v);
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
                water *= (.75+.31*detail+.31*shelfTone)*minerals;
                // Currents are anchored to ocean basins. Shallow plumes remain
                // visible after the individual capillary waves disappear.
                float plume = Field(basinPoint*.0026+.69*shelfTone);
                float silt = saturate(.44+plume-.47*shelfTone);
                water += shallow*nearSea*silt*lerp(float3(.004,.022,.027),float3(.016,.047,.024),world);
                // Resolve the shallower bands of the open sea from above. Broad
                // wind rows persist after individual wave trains become subpixel.
                if (distanceToSea < 4200)
                {
                    float3 wavePoint = p-PlanetVector(_WindDrift.xyz)*.093;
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
                    float shore = (1-smoothstep(.13,2.9,-ground))*smoothstep(.12,1.4,-ground);
                    froth = froth*(.41+streak)+shore*(.12+.69*breaker)*float3(.27,.35,.37);
                    water += froth*(1-smoothstep(1100,4200,distanceToSea));
                }
                float3 glint = reflect(-view,normal);
                water += float3(.25,.31,.39)*pow(saturate(dot(glint,Sun)),34)*(.41+lerp(detail,ridge,nearSea));
                float skyReflection = pow(1-incidence,4)*nearSea;
                water = lerp(water,_MarineFog.rgb,.49*skyReflection);
                float outcrop = .52 + .35*detail + .29*abs(ridge-.5)*nearSea;
                float3 rock = RegionalPalette(q,TerrainPalette(mass,ground,detail,world),ground);
                rock = ShelfTint(p,world)*Bedrock(q,rock,ground,footprint)*outcrop;
                float rift = Field(RotateBand(basinPoint)*.00051+detail*.41);
                rock *= .88+.23*rift+.13*abs(rift*2-1);
                float relief = lerp(Field(RotateBand(q)*.00097),strata,smoothstep(6000,54000,distanceToSea))-.5;
                // Reconstruct slopes from adjacent samples of the same elevation
                // field. Large-scale folds retain relief after distant LOD filtering.
                float grade = ddx(ground)*dot(east,Sun)/max(.01,dot(east,east))
                            + ddy(ground)*dot(north,Sun)/max(.01,dot(north,north));
                float hills = clamp(grade*(1.5+smoothstep(26,225,footprint)*5),-.37,.38);
                rock *= .94 + relief * (.32+.56*nearSea) - hills;
                rock = lerp(rock,float3(.64,.75,.82),smoothstep(.72,.93,abs(normal.x)+relief*.11)*(1-world));
                float shoreWidth = lerp(.28,1.6,smoothstep(.9,12,footprint));
                float3 color = lerp(water,rock,smoothstep(-shoreWidth,shoreWidth,ground));
                color += float3(.028,.052,.071)*surf*ridge*nearSea;
                float extinction = distanceToSea * _MarineFog.w;
                float marineHaze = 1-exp(-min(36,extinction*extinction));
                float day = smoothstep(-.22,.38,dot(normal,Sun));
                color *= lerp(1, .19+.81*day, smoothstep(3500,36000,height));
                return lerp(color,_MarineFog.rgb,marineHaze);
            }

            #include "CloudBanks.hlsl"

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
                float footprint = Radius/max(1,disc.w*_ScreenParams.y);
                float ground = Ground(q,mass,world,footprint);
                float relief = Field(RotateBand(q)*.000064);
                float3 sea = world == _WorldVariant ? _SeaMinerals.rgb : _FarSeaMinerals.rgb;
                float3 ocean = sea*lerp(float3(.007,.032,.076),float3(.007,.095,.075),world);
                ocean *= .83+.39*relief+.41*smoothstep(-31,2,ground);
                float3 terrain = RegionalPalette(q,TerrainPalette(mass,ground,relief,world),ground)*(.52+.42*relief);
                float3 globe = lerp(ocean,terrain*ShelfTint(p,world),smoothstep(-2,2,ground));
                globe = OrbitClouds(globe,n,p,world,footprint);
                float light = dot(n,Sun);
                float sunlit = smoothstep(-.12,.18,light);
                float3 lit = globe*(.038+1.26*sunlit*max(light,0));
                float glow = .11+.89*smoothstep(-.34,.18,light);
                lit += Limb(world)*(.052+.54*pow(saturate(1-z),3))*glow;
                float mask = 1-smoothstep(1-edge,1+edge,radial);
                return lerp(sky,lit,mask)+Limb(world)*.32*glow*exp2(-abs(radial-1)*81);
            }

            float3 Atmosphere(float3 ray, float3 direction, float horizon, float4 other, float world)
            {
                float3 upper = lerp(float3(.023,.087,.23),float3(.156,.142,.104),Aerosol(world));
                if (_Flight>0)
                    upper = lerp(upper,Planet(Stars(direction),ray,other,1-world),_Flight);
                float3 haze = lerp(float3(.34,.49,.71),float3(.51,.34,.22),Aerosol(world));
                haze = lerp(haze,Limb(world)*.78,_Flight);
                float sun = pow(saturate(dot(direction,Sun)),40);
                return lerp(upper,haze,exp2(-horizon*lerp(4,58,_Flight))) +
                    float3(1,.77,.45)*sun*(1-_Flight)*.41;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 ray = normalize(Tangent(input.dir));
                float3 direction = PlanetVector(ray);
                float3 eye = Tangent(_WorldSpaceCameraPos);
                float seaDepth = dot(_WaterPlane,float4(_WorldSpaceCameraPos,1));
                float height = max(.03,dot(_WaterPlane.xyz,_WaterPlane.xyz)>.5 ?
                    seaDepth : _FlightPosition.y+eye.y+.13);
                float3 origin = _SphereOrigin.xyz + PlanetVector(float3(eye.x,height,eye.z));
                float rayY = ray.y;
                float world = _WorldVariant;
                float4 other = _PlanetTarget;
                float detail = 1;
                float3 distant = 0;

                // Use the same spherical ray and weather on both sides of
                // orbital capture. Only distant worlds use the small-disc LOD.
                if (_PlanetDeparture.w>0)
                {
                    bool arriving = _PlanetTarget.w > _PlanetDeparture.w;
                    float4 primary = arriving ? _PlanetTarget : _PlanetDeparture;
                    other = arriving ? _PlanetDeparture : _PlanetTarget;
                    world = arriving ? 1-world : world;
                    detail = smoothstep(.18,.47,primary.w);
                    if (detail<1)
                    {
                        distant = Planet(Stars(direction),ray,other,1-world);
                        distant = Planet(distant,ray,primary,world);
                        if (detail<=0) return half4(distant,1);
                    }
                    float radius = Radius/primary.w;
                    origin = -radius*PlanetVector(primary.xyz)-float3(0,Radius,0);
                    height = max(.03,radius-Radius);
                    rayY = -dot(primary.xyz,ray);
                }

                // Scale limb scattering with projected radius. Using raw
                // elevation here floods a receding disc with horizon haze.
                float cosLimb = sqrt(height*(height+2*Radius))/(Radius+height);
                float range = 1+height/Radius;
                float horizon = (rayY+cosLimb)*max(1,cosLimb*range*range);
                float d = Intersection(rayY,height,0);
                float3 color;
                if (d>0)
                {
                    float3 p = origin+direction*d;
                    float3 normal = (p+float3(0,Radius,0))/Radius;
                    color = SurfaceColor(p,normal,-direction,d,height,world);
                }
                else color = Atmosphere(ray,direction,max(0,horizon),other,world);

                float clear = smoothstep(360,2120,height);
                if (clear<1)
                {
                    float weight = (1-clear)*smoothstep(-.028,.001,horizon);
                    float3 marine = lerp(_MarineFog.rgb,MarineSky(ray,0),smoothstep(0,.13,horizon));
                    color = lerp(color,marine,weight);
                }

                // Scatter at the distant limb first. Nearby clouds should pass
                // continuously across it, including while the camera is inside one.
                float3 haze = lerp(float3(.34,.49,.71),float3(.51,.34,.22),Aerosol(world));
                haze = lerp(haze,Limb(world)*.78,_Flight);
                color = lerp(color,haze,clear*exp2(-abs(horizon)*lerp(10,30,_Flight)));
                float3 background = color;
                color = CloudVolume(color,origin,direction,rayY,height,d,world,input.pos.xy);
                float above = smoothstep(_CloudLayer.y+120,_CloudLayer.y+3300,height);
                color = lerp(color,background,above*(1-smoothstep(.002,.061,-horizon)));
                color += Limb(world)*.84*exp2(-abs(horizon)*189)*_Flight;
                float immersion = smoothstep(.02,.68,-seaDepth);
                float3 brine = float3(.003,.039,.071)*(.28+.72*saturate(ray.y+.42));
                return half4(lerp(distant,lerp(color,brine,immersion),detail),1);
            }
            ENDHLSL
        }
    }
}

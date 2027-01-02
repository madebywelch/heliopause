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
            static float Radius=1; // Of the body being shaded
            float4 _FlightPosition;
            #include "../../Shaders/Airless.hlsl"
            #include "../../Shaders/CloudBanks.hlsl"
            // Snow needs its own sampler if Metal strips the weather volume.
            #define sampler_WeatherVolume sampler_LinearRepeat
            #include "../../Shaders/SnowField.hlsl"
            #undef sampler_WeatherVolume
            #include "../Highland.hlsl"

            #define STAR 5
            float4 _Bodies[STAR], _RingLimit[STAR+1], _RingX[STAR+1], _RingY[STAR+1], _RingW[STAR+1];
            float _RingTail[STAR+1]; // Angle of the path behind each world, in radians
            float4 _PlotStar, _Selection, _Lens, _Vessel;
            float3 _PlotRight, _PlotUp, _PlotNear;
            float2 _PlotSize, _Bearing, _Approach;
            float _HiddenShip, _ShowShip, _Globe, _SeeThrough, _GroundMap, _Portrait;
            static const float3 Mint=float3(.13,1,.78), Gold=float3(1,.51,.15);

            struct Output { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
            Output Vert(float4 p:POSITION,float2 uv:TEXCOORD0)
            {
                Output o;
                o.pos=TransformObjectToHClip(p.xyz);
                o.uv=uv;
                return o;
            }

            float3 Inertial(float3 v) { return _PlotRight*v.x-_PlotUp*v.y-_PlotNear*v.z; }
            float2 Project(float3 p) { return _Lens.xy+_Lens.z*p.xy/p.z; }
            float Segment(float2 p,float2 a,float2 b,out float t)
            {
                float2 path=b-a;
                t=saturate(dot(p-a,path)/max(.001,dot(path,path)));
                return length(p-a-t*path);
            }

            // Intersect the visual ray with a circular orbit in its own plane.
            // The implicit conic gradient measures width in display pixels.
            // Phase 0 is where the world stands, and it moves toward larger ones.
            float Path(float3 q,float3 ray,int i)
            {
                // The projected conic degenerates into a line edge-on. Its
                // bounding sphere still clips that line to the two endpoints.
                float4 limit=_RingLimit[i];
                if(limit.w<=0) return 0;
                float3 off=cross(ray,limit.xyz);
                if(dot(off,off)>(limit.w+1)*(limit.w+1)) return 0;
                float4 a=_RingX[i], b=_RingY[i], c=_RingW[i];
                float x=dot(q,a.xyz),y=dot(q,b.xyz),w=dot(q,c.xyz);
                float2 grad=x*a.xy+y*b.xy-w*c.xy;
                float width=.5*_Lens.z*abs(x*x+y*y-w*w)/max(1e-8,length(grad));
                float depth=c.w+(a.w*x+b.w*y)*sign(w)/max(1e-6,abs(w));
                float nearSide=saturate((c.w-depth)*.006+.5);
                float behind=frac(-atan2(y*sign(w),x*sign(w))*.15915494)*6.2831853;
                float tail=saturate(1-behind/_RingTail[i]);
                return (1-smoothstep(.12,1.12,width))*(.13+.24*nearSide)+
                    (1-smoothstep(.35+.9*tail,1.45+1.1*tail,width))*tail*(.35+1.05*tail);
            }

            float3 Space(float3 dir)
            {
                // World-space points remain fixed while dragging the camera.
                float3 samplePoint=dir*328;
                uint3 cell=(uint3)(int3)floor(samplePoint)*uint3(1597334677u,3812015801u,2798796415u);
                float4 seed=HashCell(cell.x+cell.y+cell.z+uint4(3u,59u,67u,113u));
                float3 r=frac(samplePoint)-(.69*seed.yzx+.155);
                float d=dot(r,r);
                float3 hue=lerp(float3(.49,.72,1),float3(1,.84,.67),seed.x);
                float magnitude=.83*pow(seed.w,25)*exp2(-d*52*clamp(_Lens.z/835,1,5));
                float dust=Field(dir*5)+.32*Field(dir*14);
                float veil=exp2(-6*abs(dot(dir,float3(.14,.89,-.43))+.14*(dust-.58)));
                return float3(.014,.030,.054)+hue*magnitude+float3(.036,.068,.108)*dust*dust*(.4+veil);
            }

            // Fifteen degree graticule with analytic pixel width.
            float3 Graticule(float3 color,float3 n,float facing,float footprint,float daylight)
            {
                float2 angular=float2(asin(clamp(n.x,-1,1)),atan2(n.z,n.y+1e-8));
                float2 fraction=abs(frac(angular*(12/PI)+.5)-.5);
                float2 pitch=float2(1,length(n.yz))*(PI/12)*Radius*facing/footprint;
                float2 d=fraction*pitch;
                float ink=(1-smoothstep(.13,1,min(d.x,d.y)))*smoothstep(5,22,pitch.y);
                return lerp(color,float3(.48,.80,.86),lerp(.055,.17,daylight)*ink);
            }

            float3 Surface(float3 n,float3 view,float facing,float id,float footprint)
            {
                float closeUp=id==_Approach.x?_Approach.y:0;
                Radius=_WorldShape[(int)id].x;
                float3 sun=SolarDirection(id);
                float day=dot(n,sun);
                float daylight=smoothstep(-.10,.10,day);
                [branch] if(_WorldShape[(int)id].y<.5)
                {
                    float3 bare=AirlessGlobe(n,-view,id,footprint,sun,Insolation(n,id));
                    bare=pow(saturate(1.6*bare+lerp(.008,.030,closeUp)),.67);
                    bare*=lerp(.22,1,daylight);
                    return lerp(bare,Graticule(bare,n,facing,footprint,daylight),closeUp);
                }
                float3 p=(n-float3(0,1,0))*Radius;
                float3 q=Domain(p,id);
                float mass=Continent(q);
                float3 district;
                Upland upland;
                float h=Land(n,q,mass,id,footprint,district,upland);
                float relief=Field(RotateBand(q)*.000064);
                float3 land;
                [branch] if (Highland(id)) land=HighlandDisc(n,q,upland,footprint);
                else land=RegionalPalette(q,TerrainPalette(mass,h,relief,id),h,id,district);
                float3 sea=_SeaMineral[(int)id].rgb*lerp(float3(.004,.058,.158),float3(.006,.097,.074),Biome(id));
                sea*=.72+.55*relief+.46*smoothstep(-31,2,h);
                sea=lerp(sea,IceTint*(.8+.4*relief),.92*SeaIce(id,ClimateLatitude(n,id),LandWarmth(q,Climate(q,id),footprint)));
                land=SnowOver(land,ReadSnow(n,id),SnowWarmer(q,h,float3(0,1,0),0,0,footprint,float3(0,1,0)),1,relief);
                float beach=lerp(3,26,smoothstep(5800,41000,footprint));
                float coast=smoothstep(-beach,beach,h);
                float3 albedo=lerp(sea,land,coast);

                // Under the contour sheet use the land colours even at night.
                if(_GroundMap>.5) return pow(saturate(albedo*1.13),.55);
                float power=Insolation(n,id);
                float dust=Aerosol(id);
                float3 incident=SolarTint(day,dust)*power;
                float glint=pow(saturate(dot(reflect(view,n),sun)),48)*(1-coast)*.57;
                float3 lit=albedo*.016+(albedo*1.08+glint)*max(0,day)*incident;
                // Close up the chart is read for the ground, not the sky over it.
                float4 cloud=FarClouds(n,p,view,id,footprint,footprint);
                float cover=.67*lerp(1,smoothstep(250,2600,footprint),closeUp);
                lit=lerp(lit,lit*cloud.a+cloud.rgb,cover);

                float3 air=lerp(float3(.11,.43,1),float3(.95,.27,.07),dust);
                float slant=pow(saturate(1-facing),2.8);
                float3 rim=lerp(air,float3(.89,.94,1),slant*.62);
                // At night draw the coast and cloud density in dim chart ink.
                // Cloud radiance includes scattered light even below the horizon.
                float3 night=float3(.002,.006,.013)+coast*float3(.006,.009,.010)+albedo*.025;
                night=lerp(night,float3(.048,.058,.075),cover*(1-cloud.a));
                float3 color=lerp(night,pow(saturate(lit),.67),daylight);
                color+=rim*slant*(.045+power*daylight*.67);
                return lerp(color,Graticule(color,n,facing,footprint,daylight),closeUp);
            }

            float3 Photosphere(float3 n,float facing)
            {
                float fine=Field(n*48)*.47+Field(RotateBand(n)*127)*.27+Field(n*12)*.26;
                return float3(1,.38,.082)+float3(.1,.5,.5)*(.73*facing+.74*fine);
            }

            float3 Beacon(float3 color,float2 p)
            {
                float t;
                float d=Segment(p,_Vessel.xy,_Vessel.zw,t);
                float r=length(p-_Vessel.xy);
                float wire=(1-smoothstep(.12,1.15,d))*smoothstep(8,10,r);
                float lock=1-smoothstep(.54,1.42,abs(r-8));
                float center=(1-_HiddenShip)*(1-smoothstep(2.3,3.25,r));
                if(dot(_Bearing,_Bearing)>.5)
                {
                    float2 local=p-_Vessel.xy;
                    float w=abs(dot(local,float2(-_Bearing.y,_Bearing.x)));
                    float x=dot(local,_Bearing);
                    lock=(1-smoothstep(8,9,w))*(1-smoothstep(1,2,abs(x+w*1.24-6)));
                    center=0;
                }
                color*=1-.78*max((1-smoothstep(10,13,r)),(1-smoothstep(.9,2.15,d)));
                return color+Mint*(wire*.87+lock+exp2(-r*.38)*.5)+center*float3(.91,1,.97);
            }

            float4 Frag(Output input):SV_Target
            {
                // A small sunlit hemisphere for the path, independent of chart zoom.
                [branch] if(_Portrait>0)
                {
                    int world=(int)_Portrait-1;
                    float2 xy=input.uv*2-1;
                    float edge=length(xy);
                    if(edge>=1) return 0;
                    float facing=sqrt(saturate(1-dot(xy,xy)));
                    float3 front=normalize(SolarDirection(world));
                    float3 east=normalize(cross(abs(front.x)<.95?float3(1,0,0):float3(0,1,0),front));
                    float3 normal=front*facing+east*xy.x+cross(front,east)*xy.y;
                    float3 ink=Surface(normal,-front,facing,world,_WorldShape[world].x/48);
                    return float4(SRGBToLinear(saturate(ink)),1-smoothstep(.97,1,edge));
                }
                float2 p=float2(input.uv.x,1-input.uv.y)*_PlotSize;
                float3 q=float3((p-_Lens.xy)/_Lens.z,1);
                float3 ray=normalize(q);
                float3 view=Inertial(ray);
                float3 color=Space(view);
                float chart=1-_Approach.y;
                int home=(int)_Selection.z, target=(int)_Selection.w;
                if(_Globe<0 && home!=target)
                {
                    float2 a=Project(_Bodies[home].xyz),b=Project(_Bodies[target].xyz);
                    float t;
                    float d=Segment(p,a,b,t);
                    float along=length(a-b)*t;
                    color+=chart*Gold*(1-smoothstep(.15,1.36,d))*lerp(.1,.68,smoothstep(.28,.46,frac(along*.065)));
                }

                float depth=1e6, mask=0;
                int nearest=-1;
                float3 hit=0;
                float facing=0,footprint=0;
                [unroll] for(int i=0;i<=STAR;i++)
                {
                    if(_Globe>=0 && i!=_Globe) continue;
                    float4 body=_PlotStar;
                    if(i<STAR) body=_Bodies[i];
                    float3 tint=i==home?Mint:i==target?Gold:float3(.39,.67,.92);
                    if(_Globe<0 && i<STAR) color+=chart*tint*Path(q,ray,i);

                    float distanceToCenter=dot(ray,body.xyz);
                    float3 delta=distanceToCenter*ray-body.xyz;
                    float impact=length(delta);
                    float texel=body.z/_Lens.z;
                    float edge=(impact-body.w)/texel;
                    if(i==STAR)
                    {
                        color+=chart*float3(1,.41,.13)*(.70*exp2(-.118*max(0,edge))+.29*exp2(-.033*max(0,edge)));
                    }
                    else
                    {
                        float3 air=lerp(float3(.04,.40,1),float3(.88,.29,.07),Aerosol(i));
                        if(_WorldShape[i].y<.5) air=.12; // No air, only a faint edge
                        color+=air*(chart*.22*exp2(-.52*abs(edge))+(i==_Approach.x?_Approach.y:0)*.32*exp2(-.16*abs(edge)));
                        if(_Globe<0 && (i==_Selection.x || i==_Selection.y))
                        {
                            float focus=1-smoothstep(.32,1.35,abs(edge-7));
                            color+=chart*tint*focus*(i==_Selection.x?.96:.52);
                        }
                    }
                    float halfChord=sqrt(max(0,body.w*body.w-dot(delta,delta)));
                    if(edge<.86 && distanceToCenter-halfChord<depth)
                    {
                        depth=distanceToCenter-halfChord;
                        nearest=i;
                        hit=delta-ray*halfChord;
                        facing=halfChord/body.w;
                        mask=(i==_Approach.x?1:chart)*(1-smoothstep(-.86,.86,edge));
                        footprint=(i<STAR?_WorldShape[i].x:Radius)*texel/body.w;
                    }
                }
                [branch] if(nearest>=0)
                {
                    float3 n=Inertial(normalize(hit));
                    float3 surface;
                    [branch] if(nearest==STAR) surface=Photosphere(n,facing);
                    else surface=Surface(n,view,facing,nearest,footprint);
                    color=lerp(color,surface,mask);
                }
                if(_ShowShip>.5) color=Beacon(color,p);
                // IMGUI applies its own transfer on the final blit.
                float solid=max(mask,smoothstep(.12,.5,max(color.r,max(color.g,color.b))));
                return float4(SRGBToLinear(saturate(color)),lerp(1-_SeeThrough,1,solid));
            }
            ENDHLSL
        }
    }
}

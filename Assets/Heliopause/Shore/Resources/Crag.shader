Shader "Heliopause/Crag"
{
    // The great rocks of CragField.cs. In the colours of the shape red is the open
    // sky that a corner sees past the other blocks, green a worn edge, blue and
    // alpha the way from the middle of its block. Near ones take
    // the photographed stone on three sides, farther ones only their weathering.
    Properties
    {
        _BaseMap ("Rock", 2D) = "gray" {}
        _Micro ("Rock normals (linear)", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        HLSLINCLUDE
        #pragma target 4.5
        #pragma multi_compile_instancing
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "../ShoreReflection.hlsl"
        #include "../SeaState.hlsl"
        #include "../../Shaders/CloudShadow.hlsl"
        #include "../Regional.hlsl"
        #include "../SandPass.hlsl"
        #include "../ShipVolume.hlsl"
        #include "../ContactSurface.hlsl"

        UNITY_INSTANCING_BUFFER_START(Crags)
            UNITY_DEFINE_INSTANCED_PROP(float4,_CragLook) // Share of the pixels, tone, wetness, form
            UNITY_DEFINE_INSTANCED_PROP(float4,_CragFoot) // Slope of the ground east and north, height of the root, size
        UNITY_INSTANCING_BUFFER_END(Crags)
        float4 _CragRain; // Where the rain comes from, in the frame of the ground

        struct Corner
        {
            float3 p : POSITION;
            float3 n : NORMAL;
            half4 tint : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        // Two shapes of one rock share its pixels while they change places.
        void Handover(float2 pixel, float share)
        {
            if (abs(share)>=1) return;
            float threshold = frac(52.982*frac(dot(floor(pixel),float2(.06711,.00584))));
            clip(abs(share)-(share<0 ? 1-threshold : threshold)-.0001);
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP

            #include "../../Shaders/FloraLace.hlsl"

            struct Vertex
            {
                float4 clip : SV_POSITION;
                float3 p : TEXCOORD0;
                float3 local : TEXCOORD1;  // Metres east, up and north of the ship
                float3 stone : TEXCOORD2;  // Metres from its root, so the pattern stays when the ship moves
                float3 normal : TEXCOORD3; // In the frame of the ground
                float3 state : TEXCOORD4;  // Open sky, worn edge, metres above the soil
                nointerpolation float4 look : TEXCOORD5;
                float2 off : TEXCOORD6;    // East and north from the middle of its block, 1 at the rim
            };

            Vertex Vert(Corner v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Vertex o;
                o.look = UNITY_ACCESS_INSTANCED_PROP(Crags,_CragLook);
                float4 foot = UNITY_ACCESS_INSTANCED_PROP(Crags,_CragFoot);
                o.p = TransformObjectToWorld(v.p);
                o.clip = TransformWorldToHClip(o.p);
                float3 origin = _DuneFrame._m03_m13_m23;
                o.local = DuneDirection(o.p-origin);
                float3 root = DuneDirection(TransformObjectToWorld(float3(0,0,0))-origin);
                o.stone = o.local-root+float3(37.3,11.9,23.1)*o.look.y;
                o.normal = DuneDirection(TransformObjectToWorldNormal(v.n));
                float2 away = o.local.xz-root.xz;
                float3 off = float3(v.tint.b*2-1,0,v.tint.a*2-1);
                o.off = DuneDirection(TransformObjectToWorldDir(off,false)).xz/max(.01,foot.w);
                o.state = float3(v.tint.rg,o.local.y-foot.z-dot(foot.xy,away));
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                Handover(i.clip.xy,i.look.x);
                ClipHull(i.p);
                float dist = distance(_WorldSpaceCameraPos,i.p), near = 1-smoothstep(38,60,dist);
                float3 n = normalize(i.normal), q = i.stone;
                float4 broad = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,q*.041);
                float4 mid = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,q.zxy*.13+.06*broad.rga);
                float4 fine = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,q.yzx*.47+.05*mid.gab);
                float grain = .86;
                float3 dx = ddx(q)*.55, dy = ddy(q)*.55;
                float3 face = n;
                [branch] if (near>0)
                {
                    // The flat face decides, or a narrow worn edge is smeared by its neighbours.
                    float3 u = q*.55, w = normalize(cross(dx,dy));
                    w *= w;
                    w *= w;
                    w /= w.x+w.y+w.z;
                    float3 stone = SAMPLE_TEXTURE2D_GRAD(_BaseMap,sampler_BaseMap,u.zy,dx.zy,dy.zy).rgb*w.x
                                 + SAMPLE_TEXTURE2D_GRAD(_BaseMap,sampler_BaseMap,u.xz,dx.xz,dy.xz).rgb*w.y
                                 + SAMPLE_TEXTURE2D_GRAD(_BaseMap,sampler_BaseMap,u.xy,dx.xy,dy.xy).rgb*w.z;
                    // Its contrast round the linear tone of this photograph, as in DuneRocks.
                    grain = lerp(.86,clamp(dot(stone,float3(.3,.59,.11))/.052,.45,1.7),near);
                    float2 nx = SAMPLE_TEXTURE2D_GRAD(_Micro,sampler_Micro,u.zy,dx.zy,dy.zy).rg*2-1;
                    float2 ny = SAMPLE_TEXTURE2D_GRAD(_Micro,sampler_Micro,u.xz,dx.xz,dy.xz).rg*2-1;
                    float2 nz = SAMPLE_TEXTURE2D_GRAD(_Micro,sampler_Micro,u.xy,dx.xy,dy.xy).rg*2-1;
                    n = normalize(n+near*.7*(float3(0,nx.yx)*w.x+float3(ny.x,0,ny.y)*w.y+float3(nz,0)*w.z));
                }
                // Cooling joints run across the columns. Vary their dip and break
                // them off where the rock is sound. Noise stays in root metres.
                [branch] if (dist<32)
                {
                    float detail = 1-smoothstep(8,30,dist);
                    float pixel = max(length(dx),length(dy))/.55;
                    float4 grit = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
                        q*2.7+.08*fine.gbr,log2(max(1,pixel*130)));
                    float level = q.y+dot(q.xz,float2(.22,-.17))*(2*i.look.y-1)
                                + .38*(mid.a-.5)+.050*(fine.r-.5)+.009*(grit.a-.5);
                    float seam = abs(frac(level*.91+.5)-.5)/.91;
                    float width = .007+.013*fine.g;
                    float broken = smoothstep(.31,.59,mid.r+.21*(fine.a-.5));
                    float cut = broken*(1-smoothstep(.002,width+pixel,seam))*width/(width+pixel);
                    float lip = broken*(1-smoothstep(width,3*width,seam));
                    float pit = smoothstep(.68,.88,grit.g)*(1-smoothstep(.006,.019,pixel));
                    grain *= 1+detail*(.32*(grit.r-.5)+.14*lip-.83*cut-.48*pit);

                    // Surface gradient bump mapping (Mikkelsen). The same recesses
                    // cast a dark line in shade and turn their lips into the light.
                    float height = -.011*cut-.005*lip-.004*pit+.0015*(grit.r-.5);
                    float3 r1 = cross(dy,face), r2 = cross(face,dx);
                    float det = dot(dx,r1);
                    float3 slope = .55*(ddx(height)*r1+ddy(height)*r2);
                    n = normalize(n-detail*sign(det)*slope/max(abs(det),1e-10));
                }
                n = normalize(n+(mid.rga-.5)*.34+(fine.rga-.5)*.22);

                float open = i.state.x, edge = i.state.y, above = i.state.z;
                float rainward = dot(face.xz,_CragRain.xz), up = face.y;
                // Fresh basalt is dark. Air and rain turn its skin brown and pale.
                float weather = saturate(.34+1.1*(broad.r-.5)+.9*(mid.g-.5)+.35*(fine.g-.5)+.25*up+.30*edge);
                float3 rock = lerp(float3(.058,.062,.068),float3(.172,.166,.152),weather)*lerp(.82,1.18,i.look.y)*grain;
                // Iron runs out of the joints.
                rock = lerp(rock,rock*float3(1.42,.95,.62),.5*smoothstep(.54,.74,broad.g+.4*(mid.b-.5))*(1-.6*edge));
                // Lichen in round pale patches where the light is, moss on ledges, in
                // damp joints and up the side that the rain comes from.
                float lichen = smoothstep(.60,.72,.55*mid.r+.45*fine.r+.5*(broad.b-.5)+.05*edge)*smoothstep(.45,.8,open)*(1-.8*i.look.z);
                rock = lerp(rock,float3(.27,.28,.23)*lerp(.8,1.1,fine.a)*grain,.5*lichen);
                float wetness = saturate(i.look.z+.45*rainward);
                float damp = .95*smoothstep(.25,.85,up)+.55*wetness+.45*exp(-max(0,above)*.75)+.25*(1-open)+1.6*(broad.a-.5)+.9*(mid.r-.5)+.5*(fine.r-.5);
                // Over a stream it hangs down from the lip and ends above the water.
                damp += step(17.5,i.look.w)*(.45*smoothstep(.35,.8,above+.5*(mid.b-.5))-.7*(1-smoothstep(.1,.5,above)));
                float moss = smoothstep(.78,1.05,damp)*smoothstep(-.35,.10,up);
                // The streams below keep turning their stones.
                float ledge = step(17.5,i.look.w), rolled = step(13.5,i.look.w)-ledge;
                moss *= 1-rolled*lerp(.5,1,1-smoothstep(.4,.9,above));
                float3 green = lerp(float3(.040,.066,.013),float3(.115,.150,.030),saturate(.45+1.2*(mid.g-.5)+.8*(fine.g-.5)+.3*up))*lerp(1,grain,.35);
                float lace = smoothstep(.85,1,moss)*smoothstep(.35,.85,up)*smoothstep(.24,.62,wetness)
                           * smoothstep(1.02,1.35,damp)*(1-smoothstep(6,14,dist));
                MossLace(q.xz,max(length(dx),length(dy))/.55,lace,face,n,green);
                rock = lerp(rock,green,.92*moss);
                // Rain drains down the face and leaves it dark.
                float streak = smoothstep(.50,.66,SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,float3(q.x*.23,q.y*.018,q.z*.23)).g)*(1-smoothstep(.2,.6,up));
                rock *= 1-.45*streak*saturate(.35+wetness)*(1-moss);
                float wet = saturate(.8*_RainAmount+(rolled+ledge)*i.look.z*(1-smoothstep(.10,.35,above)));
                rock *= 1-.42*wet;
                // Soil has crept up round the foot.
                float soil = 1-smoothstep(.05,.85,above+1.3*(mid.b-.5)+.5*(broad.g-.5));
                rock = lerp(rock,lerp(float3(.060,.047,.030),float3(.055,.075,.022),smoothstep(.4,.6,broad.r)),.85*soil*(1-rolled-ledge));

                float3 sun = DuneDirection(_MainLightPosition.xyz), view = DuneDirection(GetWorldSpaceNormalizeViewDir(i.p));
                float2 screenUV = GetNormalizedScreenSpaceUV(i.clip);
                float shadow = GetMainLight(TransformWorldToShadowCoord(i.p),i.p,half4(1,1,1,1)).shadowAttenuation*CloudBeam(i.p);
                float ao = open*lerp(.55,1,smoothstep(-.1,1.1,above))*GetScreenSpaceAmbientOcclusion(screenUV,false).indirectAmbientOcclusion;
                // The ground throws its own light up under a ledge.
                float3 sky = GroundLight()*float3(.40,.45,.52)*(.66+.34*n.y)
                    + _MainLightColor.rgb*CloudBeam(i.p)*float3(.045,.055,.022)*saturate(sun.y)*saturate(.6-.6*n.y);
                float facing = saturate(dot(n,sun))*smoothstep(-.05,.15,dot(face,sun))*lerp(1,open,.5);
                float3 color = rock*(sky*ao+_MainLightColor.rgb*shadow*facing);
                float gloss = pow(saturate(dot(n,normalize(sun+view))),lerp(14,70,wet))*lerp(.018,.22,wet)*(1-moss);
                color += _MainLightColor.rgb*shadow*facing*gloss;
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData = (InputData)0;
                    inputData.positionWS = i.p;
                    inputData.normalizedScreenSpaceUV = screenUV;
                    uint lampCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lampCount)
                        Light lamp = GetAdditionalLight(lightIndex,i.p,half4(1,1,1,1),true);
                        color += rock*lamp.color*(lamp.distanceAttenuation*lamp.shadowAttenuation*saturate(dot(n,DuneDirection(lamp.direction))));
                    LIGHT_LOOP_END
                #endif
                // Wind sweeps the rim it meets and heaps the snow behind the middle, so
                // each block wears a round cushion that thins out to bare stone.
                float2 heap = i.off+.38*_CragRain.xz;
                float rim = length(heap)+.75*(mid.r-.5)+.45*(fine.g-.5);
                float share = (1-smoothstep(.25,1.1,rim))*smoothstep(.72,.94,up);
                float3 lay = normalize(face+float3(heap.x,0,heap.y)*1.1*smoothstep(.1,1,length(heap))+(mid.rga-.5)*.4);
                color = SnowOnDune(color,i.local.xz,i.local.y,face,lay,share,dist*PixelSpread(),shadow);
                float haze = dist*_MarineFog.w;
                haze = 1-exp(-min(36,haze*haze));
                color = lerp(color,HazeRadiance(PlanetVector(-view)),haze);
                return half4(ExteriorAir(color,i.p,dist,haze,1),1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;

            struct Cast { float4 clip : SV_POSITION; nointerpolation float share : TEXCOORD0; };

            Cast Vert(Corner v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Cast o;
                float3 p = TransformObjectToWorld(v.p), light = _LightDirection;
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    light = normalize(_LightPosition-p);
                #endif
                o.clip = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p,TransformObjectToWorldNormal(v.n),light)));
                o.share = UNITY_ACCESS_INSTANCED_PROP(Crags,_CragLook).x;
                return o;
            }

            half4 Frag(Cast i) : SV_Target { Handover(i.clip.xy,i.share); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

            struct Vertex
            {
                float4 clip : SV_POSITION;
                float3 normal : TEXCOORD0;
                float3 p : TEXCOORD1;
                nointerpolation float share : TEXCOORD2;
            };

            Vertex Vert(Corner v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Vertex o;
                o.p = TransformObjectToWorld(v.p);
                o.clip = TransformWorldToHClip(o.p);
                o.normal = TransformObjectToWorldNormal(v.n);
                o.share = UNITY_ACCESS_INSTANCED_PROP(Crags,_CragLook).x;
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                Handover(i.clip.xy,i.share);
                ClipHull(i.p);
                return half4(PackNormalWSToTexture(normalize(i.normal)),0);
            }
            ENDHLSL
        }
    }
}

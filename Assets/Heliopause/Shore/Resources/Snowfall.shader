Shader "Heliopause/Snowfall"
{
    // Flakes in three nested boxes that repeat around the eye. Each one is a
    // number. Its place, flutter and light follow here, and Snowfall.cs only
    // says how far the air has moved.
    SubShader
    {
        Tags { "Queue"="Transparent+12" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_vertex _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_vertex _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_vertex _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/CloudShadow.hlsl"
            #include "../../Shaders/HomeCover.hlsl"

            float4x4 _FlakeFrame, _SnowToLee; // From east, up and north to the scene
            float4 _FlakeNear, _FlakeMiddle, _FlakeFar; // Offset of the box, flakes in it
            float4 _FlakeEye, _FlakeRush;     // Eye and air past it in the scene, spans of the boxes
            float4 _FlakeAim;                 // Middle of each box from the eye, in spans, on the ground axes
            float4 _FlakeLook;                // Share still frozen, fade at speed, one more than the gusts, last span
            TEXTURE2D(_SnowLee);
            float4 _FlakeCourse;              // Way of the flakes in the scene, how many holes the hull has
            float4 _FlakeHoles[8];            // Torn plates and broken panes, with their radius

            struct Flake
            {
                float4 clip : SV_POSITION;
                float2 shape : TEXCOORD0; // Across the flake, in radii
                nointerpolation float4 light : TEXCOORD1;
                nointerpolation float4 look : TEXCOORD2; // Seeds, half length in radii, softness of the rim
                nointerpolation float clump : TEXCOORD3; // How much of its make-up shows
            };

            uint3 Scramble(uint3 v)
            {
                v = v*1664525u+1013904223u;
                v.x += v.y*v.z; v.y += v.z*v.x; v.z += v.x*v.y;
                v ^= v>>16;
                v.x += v.y*v.z; v.y += v.z*v.x; v.z += v.x*v.y;
                return v;
            }

            // Zero where the ship has already caught whatever drives in from upwind.
            float Open(float3 p)
            {
                if (_SnowToLee._44<.5) return 1;
                float3 q = mul(_SnowToLee,float4(p,1)).xyz;
                if (any(abs(q.xy-.5)>=.5)) return 1;
                // A single ray can skim past a sloping pane. Stop at the first
                // surface among the four rays surrounding the flake.
                float4 depths = GATHER_RED_TEXTURE2D(_SnowLee,sampler_PointClamp,q.xy);
                if (q.z<min(min(depths.x,depths.y),min(depths.z,depths.w))) return 1;
                // The picture shows the hull whole. Behind a hole some still drive in.
                [loop] for (int i=0; i<(int)_FlakeCourse.w; ++i)
                {
                    float3 d = p-_FlakeHoles[i].xyz;
                    float deep = dot(d,_FlakeCourse.xyz);
                    d -= deep*_FlakeCourse.xyz;
                    if (deep>0 && deep<4 && dot(d,d)<_FlakeHoles[i].w*_FlakeHoles[i].w) return 1;
                }
                return 0;
            }

            bool Caught(float3 p) { return TubeShelter(p,_FlightRotation) || Open(p)<.5 || HomeSnow(p,_FlakeCourse.xyz)<.5; }

            Flake Vert(uint corner : SV_VertexID, uint id : SV_InstanceID)
            {
                Flake o = (Flake)0;
                o.clip = float4(2,2,2,1); // Off the picture unless it is seen
                uint n = id;
                float4 box = _FlakeNear;
                float span = _FlakeEye.w, layer = 0;
                [flatten] if (n>=(uint)box.w) { n -= (uint)box.w; box = _FlakeMiddle; span = _FlakeRush.w; layer = 1; }
                [flatten] if (layer==1 && n>=(uint)box.w) { n -= (uint)box.w; box = _FlakeFar; span = _FlakeLook.w; layer = 2; }
                // Behind the last flakes follow gusts, each a thin veil of powder.
                bool gust = layer==2 && n>=(uint)box.w;
                // Mirrors and probes have eyes of their own and see no flakes.
                if (_FlakeLook.z<.5 || n>=(uint)(box.w+_FlakeLook.z-1) || distance(_WorldSpaceCameraPos,_FlakeEye.xyz)>2) return o;
                uint3 seed = Scramble(uint3(n,(uint)layer*7919u+17u,n*31u+5u)), more = Scramble(seed+uint3(1,2,3));
                float3 h = (seed>>8)*(1/16777216.0), k = (more>>8)*(1/16777216.0);

                // Large flakes rock and slide like leaves, small ones hardly do.
                float time = _Time.y, big = k.x*k.x, rate = lerp(2.6,1.1,big);
                float2 rock = float2(sin(time*rate+k.y*40),cos(time*rate*.83+k.z*40));
                float3 cell = frac(h+box.xyz)-.5, at = (cell+_FlakeAim.xyz)*span;
                float rim = 1-2*max(abs(cell.x),max(abs(cell.y),abs(cell.z)));
                at.xz += rock*lerp(.03,.16,big)*_FlakeLook.x;
                at.y += .04*rock.x*rock.y;
                float3 p = mul((float3x3)_FlakeFrame,at)+_FlakeEye.xyz;
                float dist = length(at);

                // Every box thins out where the next one takes over.
                float inner = layer==0 ? smoothstep(.16,.5,dist) : layer==1 ? smoothstep(1.4,3.4,dist) : smoothstep(5,11,dist);
                if (gust) inner = .05*smoothstep(7,16,dist)*(.4+.6*k.y);
                float seen = inner*smoothstep(0,.16,rim)*_FlakeLook.y;
                [branch] if (seen<.01 || dot(_WaterPlane,float4(p,1))<0 || Caught(p)) return o;
                // A veil is wider than a wall is thick.
                [branch] if (gust && Caught(p-1.4*normalize(p-_FlakeEye.xyz))) return o;

                float4 clip = TransformWorldToHClip(p);
                if (clip.w<.12 || any(abs(clip.xy)>clip.w*1.15)) return o;
                float radius = (layer==0 ? lerp(.0021,.0070,big) : layer==1 ? lerp(.0040,.0105,big) : lerp(.0095,.0220,big))
                    *lerp(.55,1,_FlakeLook.x);
                float pixel = clip.w/(abs(UNITY_MATRIX_P[1][1])*.5*_ScreenParams.y), shown, soft = 1;
                [flatten] if (gust) shown = lerp(.5,1.3,k.z);
                else
                {
                    // The eye rests on what is farther away, so every flake is spread
                    // by the width of the pupil. That blurs the ones before the face.
                    // Below a pixel it keeps its size and loses opacity instead.
                    shown = max(sqrt(radius*radius+.0036*.0036),1.05*pixel);
                    soft = saturate(max(.55,max(.0044/shown,1.7*pixel/shown)));
                    seen *= 1.9*radius*radius/(shown*shown);
                }

                // The shutter stays open for about a 140th of a second.
                float3 viewP = TransformWorldToView(p), rush = mul((float3x3)UNITY_MATRIX_V,_FlakeRush.xyz);
                float2 trail = (rush.xy-viewP.xy*(rush.z/viewP.z))*.0036;
                float run = min(length(trail),.5)+(gust ? shown*1.6 : 0), stretch = run/shown;
                float roll = k.y*6.283+time*(k.z-.5)*2.2, face = .35+.65*abs(cos(time*rate*.7+k.x*50));
                float2 axis = lerp(float2(cos(roll),sin(roll)),trail/max(1e-5,run),saturate(stretch*1.5));
                axis /= max(1e-4,length(axis));
                float2 side = float2(-axis.y,axis.x);
                uint c = corner==3 ? 2 : corner==4 ? 1 : corner==5 ? 3 : corner;
                float2 uv = float2(c&1,c>>1)*2-1;
                float flat = lerp(face,1,saturate(stretch));
                viewP.xy += axis*(uv.x*(shown+run))+side*(uv.y*shown*flat);
                o.clip = mul(UNITY_MATRIX_P,float4(viewP,1));
                o.shape = uv*float2(1+stretch,1);
                o.look = float4(k.yz*6.283,stretch,soft);
                o.clump = gust ? 0 : smoothstep(3,7,shown/pixel)*(1-.6*soft)*(1-saturate(stretch));
                if (!gust) seen *= 1.9/(1.9+stretch);

                // Ice passes most light onward, so flakes glow against a low sun.
                // Now and then a face turns into the beam and flashes.
                float3 ray = at.xyz/max(1e-3,dist), l = _MainLightPosition.xyz;
                ray = mul((float3x3)_FlakeFrame,ray);
                float ahead = saturate(dot(ray,l));
                float beam = MainLightRealtimeShadow(TransformWorldToShadowCoord(p))*CloudBeam(p);
                float flash = pow(abs(cos(time*rate*1.7+k.z*70)),24)*step(.6,k.y);
                float3 light = _MainLightColor.rgb*beam*(.34+.55*pow(ahead,4)+1.7*pow(ahead,24)+.9*flash)
                    +GroundLight()*float3(.46,.50,.56)*(.75+.5*k.y)+_SheetFlash*float3(.3,.4,.55);
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                [branch] if (dist<26)
                {
                    InputData inputData = (InputData)0;
                    inputData.positionWS = p;
                    inputData.normalizedScreenSpaceUV = saturate(GetNormalizedScreenSpaceUV(float4((clip.xy/clip.w*float2(.5,_ProjectionParams.x*.5)+.5)*_ScreenParams.xy,0,1)));
                    float3 lamps = 0;
                    uint count = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(count)
                        Light lamp = GetAdditionalLight(lightIndex,p,half4(1,1,1,1));
                        float through = saturate(dot(ray,lamp.direction));
                        lamps += lamp.color*(lamp.distanceAttenuation*lamp.shadowAttenuation)*(.34+.8*pow(through,6)+.5*flash);
                    LIGHT_LOOP_END
                    // Close to a lamp they would all burn out to the same white.
                    light += lamps/(1+.55*dot(lamps,.333));
                }
                #endif
                float haze = dist*_MarineFog.w;
                haze = 1-exp(-min(36,haze*haze));
                o.light = float4(lerp(light,_MarineFog.rgb,haze),seen*(1-.6*haze));
                return o;
            }

            half4 Frag(Flake i) : SV_Target
            {
                // Its smear in the wind is a spindle, faint toward both ends.
                float smear = saturate(i.look.z);
                float2 q = float2(i.shape.x/(1+i.look.z),i.shape.y);
                float body = 1-smoothstep(1-lerp(i.look.w,1,smear),1,length(q));
                [branch] if (i.clump>.01)
                {
                    // Up close it is a loose clump of crystals, with light in the gaps.
                    float mass = 0;
                    [unroll] for (int k=0; k<6; ++k)
                    {
                        float a = i.look.x+k*2.4, far = k==0 ? .12 : .44+.14*sin(i.look.y*(k+2));
                        float2 d = q-far*float2(cos(a),sin(a));
                        mass += saturate(1-dot(d,d)*(5.5+2.6*sin(i.look.x*(k+3))))*(.55+.25*sin(i.look.y*(k+1)));
                    }
                    body = lerp(body,smoothstep(0,.75,mass)*(1-smoothstep(.8,1,length(q))),i.clump);
                }
                float alpha = body*i.light.a*.88;
                clip(alpha-.002);
                return half4(i.light.rgb*alpha,alpha);
            }
            ENDHLSL
        }
    }
}

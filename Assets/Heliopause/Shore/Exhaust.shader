Shader "Heliopause/Exhaust"
{
    Properties
    {
        [HideInInspector] _JetDrive ("Jet drive", Float) = 0
        [HideInInspector] _Control ("Attitude nozzle", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-30" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            ZWrite Off
            // Draw the exit face, even when the chase camera enters a cone.
            // Opaque scene depth clips the ray before any light is integrated.
            Cull Front
            ZTest Always
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            float4 _Exhaust; // propulsive load, density, field load, chamber power
            TEXTURE3D(_WeatherVolume); SAMPLER(sampler_WeatherVolume);
            float4 _Gust;
            float _JetDrive, _Control;
            struct Vertex
            {
                float4 screen : SV_POSITION;
                float3 eye : TEXCOORD0;
                float3 jet : TEXCOORD1;
                float eyeDepth : TEXCOORD2;
            };
            Vertex Vert(float3 pos : POSITION)
            {
                Vertex o;
                o.eye = TransformWorldToObject(_WorldSpaceCameraPos) * float3(2.6,2.6,10);
                o.screen = TransformObjectToHClip(pos);
                o.eyeDepth = o.screen.w;
                o.jet = pos * float3(2.6,2.6,10);
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float3 span = i.jet-i.eye;
                float distanceToBack = length(span);
                float3 ray = span / max(.0001,distanceToBack);
                float2 uv = GetNormalizedScreenSpaceUV(i.screen);
                float depth = LinearEyeDepth(SampleSceneDepth(uv),_ZBufferParams);
                // Interpolate clip w explicitly so the eye-to-jet scale is independent
                // of the fragment SV_Position.w convention on each graphics API.
                float units = distanceToBack / i.eyeDepth;
                float entry = units*_ProjectionParams.y;
                float exit = min(distanceToBack,units*depth);
                float trim = step(.001,_JetDrive);
                float power = lerp(_Exhaust.w,_JetDrive,trim);
                float density = _Exhaust.y;
                // A charged throat radiates locally at idle. Only a driven
                // nozzle or energized transfer field extends that luminous core.
                float reach = max(_Exhaust.x,_Exhaust.z);
                float jetLength = lerp(.17+.83*power+7.4*reach,.58+7.82*power,trim)
                                * (1-.20*density) * (1-.29*trim+.21*_Control);
                // Intersect the finite cylinder inside the proxy. A round
                // boundary keeps the silhouette independent of box orientation.
                float axial = 4.7-i.eye.z;
                if (abs(ray.z)>.00001)
                {
                    float2 ends = (axial-float2(-.30,jetLength))/ray.z;
                    entry = max(entry,min(ends.x,ends.y));
                    exit = min(exit,max(ends.x,ends.y));
                }
                else clip(min(axial+.30,jetLength-axial));

                float radial = max(.0000001,dot(ray.xy,ray.xy));
                float nearest = -dot(i.eye.xy,ray.xy)/radial;
                float2 offset = i.eye.xy + nearest*ray.xy;
                float chord = 1.22*1.22-dot(offset,offset);
                clip(chord);
                float halfPath = sqrt(max(0,chord)/radial);
                entry = max(entry,nearest-halfPath);
                exit = min(exit,nearest+halfPath);
                clip(exit-entry-.0001);

                float3 center = TransformObjectToWorld(float3(0,0,0));
                float phase = frac(dot(center,float3(.357,.721,.131)));
                float time = _Time.y;
                float across = length(TransformObjectToWorldDir(float3(1,0,0),false));
                float2 wind = TransformWorldToObjectDir(_Gust.xyz,false).xy*across*density;
                float2 drift = .014*wind+float2(0,.055*density);
                float3 scroll = float3(phase,.61*phase,phase-time*(.19+.12*power));
                float compression = density*(1-.5*trim);
                float3 ion = lerp(float3(.025,.19,.86),float3(.018,.69,1.36),_Exhaust.z);
                float3 hot = lerp(float3(.86,1.37,1.93),float3(.36,.81,1.66),trim);
                float3 edgeTint = lerp(float3(.06,.21,.66),float3(.97,.20,.105),compression);

                // Midpoint integration in nozzle space. Filter the advected
                // turbulence across each step, including long end-on paths.
                const int count = 16;
                float stepSize = (exit-entry)/count;
                float3 frequency = float3(.15,.15,.048);
                float mip = max(0,log2(48*stepSize*length(ray*frequency)));
                float cellRate = 4.52/(.75+.25*power);
                float flutter = .11*sin(time*14+phase*TWO_PI);
                float3 light = 0;
                float haze = 0;
                float2 gradient = 0;
                [loop]
                for (int j=0; j<count; ++j)
                {
                    float3 p = i.eye + (entry+(j+.5)*stepSize)*ray;
                    float d = 4.7-p.z;
                    float t = saturate((d+.30)/(jetLength+.30));
                    float3 flow = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
                        float3(p.xy,d)*frequency+scroll,mip).rag-.5;
                    float2 axis = p.xy-drift*t*t-(.011+.34*t*t)*flow.xy*density;
                    // Compression narrows and brightens the core. In thinner
                    // air the plume expands freely and the shock train fades.
                    float wave = cos(d*(cellRate+.125*d)-1.93+flutter+.32*phase+.62*t*flow.y);
                    float cell = compression*(.5+.5*wave)*(1-.82*t);
                    float throat = smoothstep(-.30,.08,d);
                    float radius = .23+.087*throat + t*(.20-.16*density) - .078*cell;
                    radius *= 1+density*(.09+.40*t)*flow.x;
                    float r2 = dot(axis,axis)/(radius*radius);
                    float core = exp2(-4.05*r2);
                    float sheath = exp2(-1.45*r2);
                    float veil = exp2(-.45*r2);
                    // Paired conical shock fronts converge on the hot axis.
                    // Their radius decreases with local pressure.
                    float cone = exp2(-5.2*abs(r2-.45*(1-wave)));
                    float fade = (1-smoothstep(.19,1,t))*(1-smoothstep(.92,1.22*1.22,dot(p.xy,p.xy)));
                    float weight = fade*power*stepSize;
                    float heat = 1.32*exp2(-6*t) + 1.64*cell;
                    float mixing = 1+(.54*flow.x+.68*flow.y+.61*flow.z)*t*density;
                    float3 mantle = .50*sheath*ion + .105*veil*edgeTint
                        + .38*cone*compression*lerp(ion,edgeTint,t);
                    light += weight*(core*(ion+hot*heat)*2.0+mixing*mantle);
                    float vapor = veil*weight*density;
                    haze += vapor;
                    gradient += vapor*flow.xy;
                }

                float alpha = saturate(.27*haze)*(1-.77*trim);
                float2 bend = gradient*.015/(1+haze);
                float3 refracted = SampleSceneColor(saturate(uv+bend));
                light /= 1+.275*max(light.r,max(light.g,light.b));
                return half4(light*(1-.30*trim+.56*_Control) + refracted*alpha,alpha);
            }
            ENDHLSL
        }
    }
}

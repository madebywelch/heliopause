Shader "Heliopause/Pipereed"
{
    // The reed of Vesper's stream mouths, see FloraPipereed.cs. Stems are strips that
    // turn to the eye and are shaded round. They stand in moving water and bend in the
    // same air as every other plant (Bend in Flora.shader).
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off

        HLSLINCLUDE
        #define FOG_EXP2 1
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "../../Shaders/MarineSky.hlsl"
        #include "../ReedSway.hlsl"
        UNITY_INSTANCING_BUFFER_START(ReedDraw)
            UNITY_DEFINE_INSTANCED_PROP(float4, _ReedLife) // weight, dryness, height of cut above root
        UNITY_INSTANCING_BUFFER_END(ReedDraw)

        #define STEM 0
        #define LEAF 1
        #define HEAD 2
        #define STUB 3
        #define RUNNER 4

        struct Reed
        {
            float3 rest : POSITION; // on the middle line
            float3 axis : NORMAL;   // along the part
            half4 tint : COLOR;     // and the number by which it changes resolution
            float4 blade : TEXCOORD0; // across, along, half width, part
            float4 stem : TEXCOORD1;  // foot, height at which it is held, phase
            float4 side : TEXCOORD2;  // where a leaf spreads, metres from where it is held
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Shape
        {
            float3 p, normal, across;
            float dry, margin;
        };

        // To the eye in the picture, to the lamp in its shadow map.
        Shape Stand(Reed v, float3 toward, bool lamp)
        {
            Shape o;
            float4 life = UNITY_ACCESS_INSTANCED_PROP(ReedDraw,_ReedLife);
            float3 up = _FloraUp.xyz, east = _FloraEast.xyz, north = _FloraNorth.xyz;
            float3 root = TransformObjectToWorld(float3(0,0,0));
            float3 foot = TransformObjectToWorld(float3(v.stem.x,0,v.stem.y));
            float scale = length(TransformObjectToWorldDir(float3(0,1,0),false));
            float3 p = TransformObjectToWorld(v.rest);
            int part = (int)round(v.blade.w);
            float far = distance(root,_WorldSpaceCameraPos);

            // Stems die one after the other. Broken ones are dead already, runners live on.
            o.dry = part==STUB ? 1 : part==RUNNER ? 0 : smoothstep(.6*v.stem.w,.6*v.stem.w+.4,life.y);
            float held = max(0,v.stem.z)*scale, lever = v.side.w*scale;

            float2 at = float2(dot(foot,east),dot(foot,north));
            float3 wind = ReedAir(at,v.stem.w);
            // A hollow stem is stiff at the foot. A wet or dead one gives less.
            float3 bend = wind*(.17*held*held*(1-.45*o.dry));
            // Leaves stream away from the wind, a hanging head swings with its stalk.
            bend += wind*(part==LEAF ? 1.1*lever*lever/(.3+lever) : .55*lever);

            // The clump follows the bed under it, and the passing water leans on it.
            // Farther off neither is a pixel wide.
            [branch] if (far<70)
            {
                float2 centre = float2(dot(root,east),dot(root,north));
                float standing;
                float bed = SeaBed(at,standing).x;
                p += up*clamp(bed-SeaBed(centre).x,-.5,.5)*(1-smoothstep(50,70,far));
                bend += ReedWater(at,standing-_SurfDomain.x-bed,held,v.stem.w)*(1-smoothstep(50,70,far));
            }
            float reach = max(.2,held+lever);
            bend -= up*(.5*dot(bend,bend)/reach);
            // Dry leaves hang down along the stem, wet ones a little.
            if (part==LEAF) bend -= up*(lever*(.42*o.dry*v.blade.y+.10*_FloraDrift.w));
            p += bend;

            // The parts change resolution one by one. At each moment the widths of the
            // two meshes add up to one whole part, see Thin in Flora.shader.
            float w = abs(life.x), id = v.tint.a;
            float width = part==STEM || part==STUB ? saturate(3*w) : saturate(5*w-4*(life.x<0 ? 1-id : id));
            if (part==LEAF) width *= 1-.45*o.dry;
            float half_ = v.blade.z*scale*width;

            float3 t = SafeNormalize(TransformObjectToWorldDir(v.axis)+bend*(1.2/reach));
            if (dot(v.side.xyz,v.side.xyz)<.01)
            {
                float3 view = lamp ? toward : SafeNormalize(_WorldSpaceCameraPos-p);
                o.across = SafeNormalize(cross(t,view)+1e-5*up);
                o.normal = cross(o.across,t);
                // Never thinner than half a pixel, or a stem breaks up into dots.
                if (!lamp && part==STEM)
                    half_ = max(half_,.45*width*dot(p-_WorldSpaceCameraPos,-UNITY_MATRIX_V[2].xyz)*2/(_ScreenParams.y*abs(UNITY_MATRIX_P[1][1])));
                p += o.across*(v.blade.x*half_);
            }
            else
            {
                o.across = TransformObjectToWorldDir(v.side.xyz);
                p += o.across*(v.blade.x*half_);
                o.normal = part==STUB ? o.across : SafeNormalize(cross(t,o.across));
            }
            o.margin = life.z>0 && part<STUB ? life.z-dot(p-root,up) : 1;
            o.p = p;
            return o;
        }

        // Grains in strings, each a little shorter or longer than its neighbour. Returns
        // how far inside a grain the pixel lies and where across it.
        float2 Grain(float2 uv, float2 wide)
        {
            float s = uv.x*.5+.5, x = uv.y*27;
            float cell = floor(x), h = frac(sin(cell*12.99)*4375.85);
            float u = frac(x)-.5;
            float rows = s*5.2+h*3, row = floor(rows), v = frac(rows)-.5;
            float middle = .15*(frac(row*.5)<.25 ? -1 : 1);
            // More than one string in a pixel draws together into a soft plume.
            float blur = saturate(1.2*max(wide.y*27,wide.x*2.6));
            // Drops, slim where they hang and full below.
            float grain = 1-Sq((u-middle)/(.29-.16*v))-Sq(v/.47);
            float thread = 1-abs(u-middle*.5)/.07;
            // Every few strings one hangs long, so the hem stays ragged from afar too.
            float clump = frac(sin(floor(x/3)*78.23)*4375.85);
            float end = .30+.40*h+.30*clump-s;
            float inside = min(max(grain,thread)+1.1*blur,end*6);
            return float2(inside,(u-middle)*3.2*(1-blur));
        }
        void Margin(float4 uv)
        {
            if (uv.z>1.5 && uv.z<2.5) clip(Grain(uv.xy,fwidth(uv.xy)).x);
        }

        float3 Round(float3 n, float3 across, float4 uv)
        {
            // Stems and runners are tubes, a stub near by has its own faces.
            float x = clamp(uv.x,-.97,.97);
            bool tube = uv.z<.5 || uv.z>3.5;
            return tube ? SafeNormalize(n*sqrt(1-x*x)+across*x) : SafeNormalize(n);
        }
        ENDHLSL

        Pass
        {
            Name "Reed"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "../../Shaders/AerialPerspective.hlsl"
            #include "../../Shaders/CloudShadow.hlsl"
            #include "../../Shaders/SurfaceBRDF.hlsl"

            struct Point
            {
                float4 positionCS : SV_POSITION;
                float3 p : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 across : TEXCOORD2;
                float4 uv : TEXCOORD3; // across, along, part, how dry
                float margin : TEXCOORD4;
                half4 tint : COLOR;
            };

            Point Vert(Reed v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Shape s = Stand(v,0,false);
                Point o;
                o.margin = s.margin;
                o.p = s.p;
                o.normal = s.normal;
                o.across = s.across;
                o.uv = float4(v.blade.xy,v.blade.w,s.dry);
                o.tint = half4(v.tint.rgb,v.stem.w);
                o.positionCS = TransformWorldToHClip(o.p);
                return o;
            }

            half4 Frag(Point i) : SV_Target
            {
                clip(i.margin);
                Margin(i.uv);
                int part = (int)round(i.uv.z);
                float3 v = GetWorldSpaceNormalizeViewDir(i.p), up = _FloraUp.xyz;
                float3 n = Round(i.normal,i.across,i.uv);
                float u = i.uv.x, y = i.uv.y, dry = i.uv.w;
                float2 wide = fwidth(i.uv.xy);
                float3 albedo = i.tint.rgb;
                float gloss = .42, leaf = 0, shade = 1;
                if (part==LEAF)
                {
                    // Folded along the midrib, with parallel veins and a paler rib.
                    n = SafeNormalize(n-i.across*(.38*sign(u)*smoothstep(0,.15+wide.x,abs(u))));
                    if (dot(n,v)<0) n = -n;
                    float fine = 1-saturate(wide.x*4);
                    float vein = abs(frac(u*3.5)-.5)*2;
                    albedo *= 1+.22*(vein-.5)*fine;
                    albedo = lerp(albedo,float3(.24,.27,.07),.7*(1-smoothstep(.03,.11+wide.x,abs(u)))*fine);
                    // Tips turn first, long before Hard.
                    float turned = saturate(max(dry*1.15,smoothstep(.80,1.05,y+.10*i.tint.a)));
                    albedo = lerp(albedo,float3(.47,.36,.17)*(.9+.2*vein*fine),turned);
                    leaf = lerp(.95,.55,dry);
                    gloss = .50;
                }
                else if (part==HEAD)
                {
                    float2 g = Grain(i.uv.xy,wide);
                    if (dot(n,v)<0) n = -n;
                    n = SafeNormalize(n+i.across*.25+cross(i.across,n)*(.8*g.y));
                    albedo *= lerp(float3(.62,.48,.42),float3(1.12,1.12,1.15),saturate(g.x*1.3));
                    albedo = lerp(albedo,float3(.55,.45,.28),.75*dry);
                    leaf = .8;
                    gloss = .38;
                }
                else
                {
                    // Joints every 21 to 26 cm: a swollen copper ring with a pale bloom
                    // above it, where the sheath of a leaf once sat.
                    float gap = part==STUB ? .24 : .21+.05*i.tint.a, z = y/gap+.35+i.tint.a;
                    float from = (frac(z)-.5)*gap, pixel = wide.y;
                    float ring = part>3 ? 0 : (1-smoothstep(.006,.011+pixel,abs(from)))*saturate(.022/max(.022,pixel));
                    float glow = part>3 ? 0 : (1-smoothstep(0,.055+pixel,abs(from)))*saturate(.06/max(.06,pixel));
                    float fibre = frac(sin(floor(u*9+i.tint.a*31)*12.99)*4375.85)-.5;
                    float fine = 1-saturate(wide.x*5);
                    albedo *= 1+.18*fibre*fine;
                    float3 straw = float3(.50,.385,.20)*(1+.30*fibre*fine);
                    albedo = lerp(albedo,straw,part==STUB ? 1 : dry);
                    albedo = lerp(albedo,float3(.36,.19,.045),.45*glow*(1-.6*dry));
                    albedo = lerp(albedo,float3(.30,.095,.025),ring*(part==STUB ? .45 : .9-.3*dry));
                    n = SafeNormalize(n+cross(i.across,i.normal)*(ring*sign(from)*-.35));
                    gloss = lerp(.60,.30,dry);
                    // Into the hollow of a broken stem.
                    if (part==STUB && dot(n,v)<0) { n = -n; shade = .45; }
                }
                float d = distance(_WorldSpaceCameraPos,i.p);

                float3 color = albedo*GroundLight()*(shade*(.17+.44*(.5+.5*dot(n,up))));
                DielectricSurface surface = Dielectric(n,v,gloss,.04);
                float sky = saturate(dot(reflect(-v,n),up));
                color += GroundLight()*float3(.80,.95,1)*(surface.f0*shade*sky*sky);
                float2 screen = GetNormalizedScreenSpaceUV(i.positionCS);
                AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(screen,false);
                color *= ao.indirectAmbientOcclusion;
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.p,false),i.p,half4(1,1,1,1),true,false);
                sun.shadowAttenuation *= CloudBeam(i.p);
                color += shade*SurfaceLight(sun,surface,n,v,albedo,leaf)*ao.directAmbientOcclusion;
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData = (InputData)0;
                    inputData.positionWS = i.p;
                    inputData.normalizedScreenSpaceUV = screen;
                    uint lightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light lamp = GetAdditionalLight(lightIndex,i.p,half4(1,1,1,1),true);
                        color += SurfaceLight(lamp,surface,n,v,albedo,leaf)*ao.directAmbientOcclusion;
                    LIGHT_LOOP_END
                #endif
                float3 lit = BlendDistanceFogColorFromEyeDepth(color,d*.71,unity_FogColor.rgb);
                float extinction = d*_MarineFog.w*.71;
                return half4(ExteriorAir(lit,i.p,d,1-exp(-min(36,extinction*extinction))),1);
            }
            ENDHLSL
        }

        HLSLINCLUDE
        struct Depth { float4 positionCS : SV_POSITION; float3 p : TEXCOORD0; float3 normal : TEXCOORD1; float3 across : TEXCOORD2; float4 uv : TEXCOORD3; float margin : TEXCOORD4; };
        Depth DepthVert(Reed v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            Depth o;
            Shape s = Stand(v,0,false);
            o.margin = s.margin;
            o.p = s.p;
            o.normal = s.normal;
            o.across = s.across;
            o.uv = float4(v.blade.xy,v.blade.w,0);
            o.positionCS = TransformWorldToHClip(s.p);
            return o;
        }
        half4 DepthFrag(Depth i) : SV_Target 
        {
            clip(i.margin);
            Margin(i.uv);
            return i.positionCS.z;
        }
        ENDHLSL

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ShadowVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;
            Depth ShadowVert(Reed v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Depth o;
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 toLight = normalize(_LightPosition-TransformObjectToWorld(v.rest));
                #else
                    float3 toLight = _LightDirection;
                #endif
                Shape s = Stand(v,toLight,true);
                o.margin = s.margin;
                o.p = s.p;
                o.normal = s.normal;
                o.across = s.across;
                o.uv = float4(v.blade.xy,v.blade.w,0);
                float3 n = dot(o.normal,toLight)<0 ? -o.normal : o.normal;
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(s.p,n,toLight)));
                return o;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthVert
            #pragma fragment Normals
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 Normals(Depth i) : SV_Target
            {
                clip(i.margin);
                Margin(i.uv);
                float3 n = Round(i.normal,i.across,i.uv);
                bool flat = i.uv.z>.5 && i.uv.z<3.5;
                return half4(PackNormalWSToTexture(flat && dot(n,GetWorldSpaceNormalizeViewDir(i.p))<0 ? -n : n),0);
            }
            ENDHLSL
        }
    }
}

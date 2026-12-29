Shader "Heliopause/Backsilver"
{
    // Surfgrass of Vesper's marsh shallows, see Backsilver.cs. The water that
    // SeaState draws bends every ribbon here. Nothing in this file shines: the
    // underside is pale and smooth, and a crest folds it up into the light.
    // Blades go with the water until they are drawn out, base first and tip last
    // (Luhar and Nepf, Wave-induced dynamics of flexible blades, 2016).
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off

        HLSLINCLUDE
        #define FOG_EXP2 1
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "../../Shaders/MarineSky.hlsl"
        #include "../SeaState.hlsl"
        float4 _FloraUp, _FloraEast, _FloraNorth;

        static const float Gravity = 1.8; // of Vesper, as Orbit.GravityAt(0)
        static const float Lag = .45;     // seconds from the foot of a ribbon to its tip
        static const float Drag = 6;      // of a long ribbon, against a metre per second

        struct Ribbon
        {
            float3 rest : POSITION; // in still water, for the bounds alone
            half4 tint : COLOR;
            float4 leaf : TEXCOORD0;  // across, along, length, half width here
            float4 shoot : TEXCOORD1; // foot, bearing from seaward
            float4 habit : TEXCOORD2; // lean, arch, twist, phase
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        // Speed of the water along east and north, and its height over the still
        // level, some time ago. In water this shallow the whole column runs with
        // the wave: forward below a crest and back below a trough.
        float3 Current(float2 p, float depth, float2 coast, float2 inshore, float ago)
        {
            // A front that stands here now stood this much farther out.
            float pace = sqrt(Gravity*(.07*max(0,coast.x)+.15));
            Surge s = ShoreWave(p,depth,coast-float2(pace*ago,0));
            float crest = s.height-s.climb*(1-smoothstep(0,.2+4*s.reach,depth));
            float2 run = inshore*crest;
            float height = s.height, fetch = coast.y;
            float exposure = sin(clamp(depth,0,_SurfDomain.w)*_SurfDomain.y);
            [loop] for (int i=0; i<10; ++i)
            {
                float4 w = _Swell[i];
                float k = max(.001,length(w.xy));
                float rise = w.w*sqrt(saturate(fetch))*exposure*sin(dot(w.xy,p)+w.z+sqrt(Gravity*k)*ago);
                run += w.xy/k*rise;
                height += rise;
                fetch *= 1.414214;
            }
            return float3(run*sqrt(Gravity/max(.12,depth)),height);
        }

        float3 Tangent(Ribbon v, float a, float3 up, float3 radial, float2 water)
        {
            float s, c;
            sincos(v.habit.x+v.habit.y*a+.24*a*sin(6.283*v.habit.w+5.5*a),s,c);
            // It winds from side to side even in still water.
            float wind = .75*a*sin(6.283*v.habit.w+2+6.5*a);
            radial = radial*cos(wind)+cross(up,radial)*sin(wind);
            float3 pull = _FloraEast.xyz*water.x+_FloraNorth.xyz*water.y;
            // A short blade is the stiffer one and stands up where a long one streams.
            float drag = Drag*saturate(1.6*v.leaf.z*v.leaf.z);
            // Drawn out, it still snakes: each bend sheds the water to one side.
            float turn = 6.283*v.habit.w+7.5*a, sway = drag*a;
            float3 bends = up*(.65*length(water)*sin(turn))+cross(up,pull)*(.75*sin(turn+1.9));
            return SafeNormalize(up*c+radial*s+pull*(drag*a*(2-a))+bends*sway);
        }

        // The ribbon from its foot to this vertex. Its frame is carried along
        // without a twist, so what the water folds over shows its other side.
        float3 Sway(Ribbon v, out float3 normal, out float3 across)
        {
            float3 up = _FloraUp.xyz;
            float3 origin = TransformObjectToWorld(float3(0,0,0));
            float3 foot = TransformObjectToWorld(float3(v.shoot.x,0,v.shoot.z));
            float scale = length(TransformObjectToWorldDir(float3(0,1,0),false));
            float2 at = float2(dot(foot,_FloraEast.xyz),dot(foot,_FloraNorth.xyz));
            float2 centre = float2(dot(origin,_FloraEast.xyz),dot(origin,_FloraNorth.xyz));
            float standing;
            float bed = SeaBed(at,standing).x;
            float depth = standing-_SurfDomain.x-bed;
            float2 coast = Coast(at), away = Seaward(at);
            float2 inshore = -away*rsqrt(max(1e-6,dot(away,away)));
            foot += up*(bed-SeaBed(centre).x+v.shoot.y*scale);

            float late = .10*v.habit.w;
            float3 now = Current(at,depth,coast,inshore,late);
            float3 then = Current(at,depth,coast,inshore,late+Lag);
            float3 before = Current(at,depth,coast,inshore,late+2*Lag);

            float s, c;
            sincos(v.shoot.w,s,c);
            float3 radial = TransformObjectToWorldDir(float3(s,0,c));
            float3 t = Tangent(v,0,up,radial,0), b = normalize(cross(up,radial)), p = 0;
            const int Steps = 8;
            [unroll] for (int j=0; j<=Steps; ++j)
            {
                // The last turn is the direction at the vertex itself.
                float a = v.leaf.y*(j<Steps ? (j+.5)/Steps : 1);
                float3 next = Tangent(v,a,up,radial,lerp(now.xy,then.xy,a));
                b = SafeNormalize(b-(t+next)*(dot(b,next)/max(.05,1+dot(t,next))));
                t = next;
                if (j<Steps) p += t*(v.leaf.y*v.leaf.z*scale/Steps);
            }

            // While the water turns about, it also wrings the ribbon.
            float2 turn = lerp(now.xy-then.xy,then.xy-before.xy,v.leaf.y);
            float roll = v.habit.z*v.leaf.y*(1+1.3*smoothstep(.1,.7,length(turn)));
            sincos(roll,s,c);
            b = b*c+cross(t,b)*s;
            normal = cross(t,b);
            across = b;

            // It floats up below the surface and lies down on the sand when the
            // water leaves it.
            float high = dot(p,up), lid = max(.03,depth+now.z-.02);
            float x = max(0,high)/lid;
            float level = max(high,0)*rsqrt(sqrt(1+x*x*x*x));
            p += up*(level-high)*step(0,high);
            float3 tip = foot+p;
            float under = SeaBed(float2(dot(tip,_FloraEast.xyz),dot(tip,_FloraNorth.xyz))).x-bed;
            float over = dot(p,up)+v.shoot.y*scale-under;
            float mat = v.leaf.y*(.012+.03*v.habit.w);
            p += up*max(0,mat-over)*smoothstep(0,.2,v.leaf.y);
            return foot+p+b*(v.leaf.x*v.leaf.w*scale);
        }
        ENDHLSL

        Pass
        {
            Name "Ribbon"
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
                float2 uv : TEXCOORD3;
                half3 tint : COLOR;
            };

            Point Vert(Ribbon v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Point o;
                o.p = Sway(v,o.normal,o.across);
                o.uv = v.leaf.xy;
                o.tint = v.tint.rgb;
                o.positionCS = TransformWorldToHClip(o.p);
                return o;
            }

            half4 Frag(Point i, FRONT_FACE_TYPE front : FRONT_FACE_SEMANTIC) : SV_Target
            {
                bool top = IS_FRONT_VFACE(front,true,false);
                float3 v = GetWorldSpaceNormalizeViewDir(i.p), up = _FloraUp.xyz;
                float3 n = SafeNormalize(i.normal);
                float u = abs(i.uv.x), wide = fwidth(i.uv.x);
                // A shallow channel runs along the midrib.
                n = SafeNormalize(n-i.across*(.30*i.uv.x))*(top ? 1 : -1);
                // Parallel veins, until a pixel holds more than one.
                float vein = abs(frac(i.uv.x*4.5)-.5)*2, fine = 1-saturate(wide*5);
                float ribs = lerp(.5,smoothstep(.15,.85,vein),fine);
                float rib = (1-smoothstep(.03,.10+wide,u))*fine;
                float3 albedo = top ? float3(.020,.062,.026)*(.78+.44*ribs)+float3(.03,.05,.015)*rib
                                    : float3(.26,.35,.395)*(.90+.20*ribs)*(1-.25*rib);
                // Pigment varies from leaf to leaf, the felt of air has none.
                albedo *= top ? i.tint : i.tint.ggg;
                float rim = smoothstep(.80-wide,.90,u)*(1-saturate(wide*1.6-.4));
                albedo = lerp(albedo,float3(.36,.23,.045),.85*rim);
                albedo = lerp(float3(.30,.27,.15),albedo,smoothstep(.02,.24,i.uv.y));
                float d = distance(_WorldSpaceCameraPos,i.p);

                float3 color = albedo*GroundLight()*(.17+.44*(.5+.5*dot(n,up)));
                // The silver is a felt of air below a smooth skin. It mirrors
                // the bright water above wherever it is turned up.
                DielectricSurface surface = Dielectric(n,v,top ? .52 : .66,top ? .03 : .16);
                float sky = saturate(dot(reflect(-v,n),up));
                color += GroundLight()*float3(.80,.95,1)*(surface.f0*(top ? .6 : 1.3)*sky*sky);
                float2 screen = GetNormalizedScreenSpaceUV(i.positionCS);
                AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(screen,false);
                color *= ao.indirectAmbientOcclusion;
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.p,false),i.p,half4(1,1,1,1),true,false);
                sun.shadowAttenuation *= CloudBeam(i.p);
                color += SurfaceLight(sun,surface,n,v,albedo,top ? .7 : .25)*ao.directAmbientOcclusion;
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData = (InputData)0;
                    inputData.positionWS = i.p;
                    inputData.normalizedScreenSpaceUV = screen;
                    uint lightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light lamp = GetAdditionalLight(lightIndex,i.p,half4(1,1,1,1),true);
                        color += SurfaceLight(lamp,surface,n,v,albedo,.4)*ao.directAmbientOcclusion;
                    LIGHT_LOOP_END
                #endif
                float3 lit = BlendDistanceFogColorFromEyeDepth(color,d*.71,unity_FogColor.rgb);
                float extinction = d*_MarineFog.w*.71;
                return half4(ExteriorAir(lit,i.p,d,1-exp(-min(36,extinction*extinction))),1);
            }
            ENDHLSL
        }

        HLSLINCLUDE
        struct Depth { float4 positionCS : SV_POSITION; float3 normal : TEXCOORD0; };
        Depth DepthVert(Ribbon v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            Depth o;
            float3 across;
            o.positionCS = TransformWorldToHClip(Sway(v,o.normal,across));
            return o;
        }
        half4 DepthFrag(Depth i) : SV_Target { return i.positionCS.z; }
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
            Depth ShadowVert(Ribbon v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Depth o;
                float3 across, p = Sway(v,o.normal,across);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 toLight = normalize(_LightPosition-p);
                #else
                    float3 toLight = _LightDirection;
                #endif
                float3 n = dot(o.normal,toLight)<0 ? -o.normal : o.normal;
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p,n,toLight)));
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
            half4 Normals(Depth i, FRONT_FACE_TYPE front : FRONT_FACE_SEMANTIC) : SV_Target
            {
                return half4(PackNormalWSToTexture(SafeNormalize(i.normal)*IS_FRONT_VFACE(front,1,-1)),0);
            }
            ENDHLSL
        }
    }
}

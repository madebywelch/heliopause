Shader "Heliopause/Dune rocks"
{
    // Boulders, ledges, stones and the sand banked against them. DuneRocks.cs
    // supplies the shapes once and the pieces of each contact tile. A piece stands
    // on the published height of its tile, and its shading is that of the cliffs.
    Properties
    {
        _BaseMap ("Rock", 2D) = "gray" {}
        _Micro ("Rock normals (linear)", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "../ShoreReflection.hlsl"
        #include "../SeaState.hlsl"
        #include "../../Shaders/CloudShadow.hlsl"
        #include "../Regional.hlsl"
        #include "../SandPass.hlsl"
        #include "../ShipVolume.hlsl"
        #include "../ContactSurface.hlsl"

        struct Corner { float3 p; float shade; float3 n; float spare; };
        struct Piece
        {
            float3 p; float yaw;      // Root in the tile, turn about the vertical
            float3 size; float shape; // Half extents and which shape
            float shift, sand, reach, lean; // Bed offset, 1 on a drift, metres at which it is gone, tilt
        };
        StructuredBuffer<Corner> _Corners;
        StructuredBuffer<Piece> _Pieces;
        float4 _PieceRange; // First piece, corners in a shape, first corner of the kind
        float4 _PieceTile;  // Corner of the tile from the ship

        struct Placed
        {
            float3 local, normal;
            float shade, above;
            Piece piece;
        };

        Placed Place(uint vertex, uint instance)
        {
            Placed o;
            o.piece = _Pieces[(uint)_PieceRange.x+instance];
            Corner c = _Corners[(uint)_PieceRange.z+(uint)o.piece.shape*(uint)_PieceRange.y+vertex];
            float s,t;
            // Tilt about its own length first, then turn.
            sincos(o.piece.lean,s,t);
            // Negative offsets on loose shore pieces distinguish shell and wood.
            // Narrow each valve towards the hinge, in both colour and shadow.
            if (o.piece.shift == -1 && Highland(_WorldVariant))
                c.p.z *= .77+.36*c.p.x;
            float3 p = c.p*o.piece.size, n = normalize(c.n/o.piece.size);
            p.yz = float2(t*p.y-s*p.z,s*p.y+t*p.z);
            n.yz = float2(t*n.y-s*n.z,s*n.y+t*n.z);
            sincos(o.piece.yaw,s,t);
            p.xz = float2(t*p.x-s*p.z,s*p.x+t*p.z);
            n.xz = float2(t*n.x-s*n.z,s*n.x+t*n.z);
            float3 root = o.piece.p+float3(_PieceTile.x,0,_PieceTile.y);
            // Small stones shrink into the ground before they are finer than a pixel.
            float3 eye = DuneDirection(_WorldSpaceCameraPos-_DuneFrame._m03_m13_m23);
            p *= 1-smoothstep(.75,1,distance(eye,root)/o.piece.reach);
            o.local = root+p;
            float ground = SeaBed(o.local.xz).x;
            // A drift lies along the ground it covers.
            if (o.piece.sand>0) o.local.y = ground+p.y;
            o.above = o.local.y-ground;
            o.normal = n;
            o.shade = c.shade;
            return o;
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

            struct Vertex
            {
                float4 clip : SV_POSITION;
                float3 p : TEXCOORD0;
                float3 local : TEXCOORD1;
                float3 normal : TEXCOORD2;
                float2 detail : TEXCOORD5;
                float2 state : TEXCOORD3; // Shade of its own hollows, metres above the ground
                nointerpolation float4 piece : TEXCOORD4; // Bed offset, sand, height, tone
            };

            Vertex Vert(uint vertex : SV_VertexID, uint instance : SV_InstanceID)
            {
                Placed at = Place(vertex,instance);
                Vertex o;
                o.local = at.local;
                o.detail = _Corners[(uint)_PieceRange.z+(uint)at.piece.shape*(uint)_PieceRange.y+vertex].p.xz;
                o.p = mul(_DuneFrame,float4(at.local,1)).xyz;
                o.clip = TransformWorldToHClip(o.p);
                o.normal = at.normal;
                o.state = float2(at.shade,at.above);
                o.piece = float4(at.piece.shift,at.piece.sand,at.piece.size.y,frac(at.piece.yaw*7.31));
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                float dist = distance(_WorldSpaceCameraPos,i.p);
                ClipHull(i.p);
                // They end with the ground they stand on, and the sea hides both alike.
                ClipContact(i.local.xz,i.local.y,dist,0);
                SandScene scene = (SandScene)0;
                scene.normal = normalize(i.normal);
                scene.block = scene.form = 1;
                // Wind lays sand over the foot of a rock where a face can hold it. On a
                // steep one only a finger's width stays.
                float foot = min(1,2*i.piece.z)*lerp(.04,.26,smoothstep(.25,.65,scene.normal.y));
                scene.lap = i.piece.y>0 ? 1 : 1-smoothstep(0,foot,i.state.y);
                scene.shift = i.piece.x;
                scene.view = DuneDirection(GetWorldSpaceNormalizeViewDir(i.p));
                scene.sun = DuneDirection(_MainLightPosition.xyz);
                scene.dist = dist;
                scene.height = i.local.y;
                scene.tread.sky = scene.tread.sun = 1;
                float2 at = i.local.xz, dx = ddx(at), dy = ddy(at), screenUV = GetNormalizedScreenSpaceUV(i.clip);
                scene.shadow = GetMainLight(TransformWorldToShadowCoord(i.p),i.p,half4(1,1,1,1)).shadowAttenuation*CloudBeam(i.p);
                scene.ao = i.state.x*GetScreenSpaceAmbientOcclusion(screenUV,false).indirectAmbientOcclusion;
                [branch] if (Highland(_WorldVariant))
                {
                    // Project the shore rock onto the flanks as well as the crown.
                    // The 100 m origin wrap spans exactly 125 texture repeats.
                    float3 q = i.local;
                    q.xz += _WaveOffset.xy;
                    q *= 1.25;
                    float3 w = scene.normal*scene.normal;
                    w *= w;
                    w /= w.x+w.y+w.z;
                    float3 grain = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,q.zy).rgb*w.x
                                 + SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,q.xz).rgb*w.y
                                 + SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,q.xy).rgb*w.z;
                    // Centre the contrast on the same linear rock tone as Sand.hlsl.
                    float3 mineral = clamp(grain/.052,.35,1.8);
                    float3 basalt = float3(.15,.16,.18)*(.48+.79*i.piece.x)*.60*mineral;
                    if (i.piece.x == -1)
                    {
                        float fan = 36*i.detail.y/(1.65+i.detail.x);
                        float flutes = .78+.22*cos(fan);
                        float band = smoothstep(.64,.94,length(i.detail));
                        basalt = lerp(float3(.88,.70,.47),float3(.54,.19,.094),band*i.piece.w)
                            * flutes*(.83+.17*mineral);
                    }
                    else if (i.piece.x == -2)
                    {
                        float grainLine = sin(18*i.detail.y+1.5*i.detail.x+mineral.r);
                        basalt = float3(.31,.17,.078)*(.8+.2*grainLine)*mineral;
                    }
                    float2 nx = SAMPLE_TEXTURE2D(_Micro,sampler_Micro,q.zy).rg*2-1;
                    float2 ny = SAMPLE_TEXTURE2D(_Micro,sampler_Micro,q.xz).rg*2-1;
                    float2 nz = SAMPLE_TEXTURE2D(_Micro,sampler_Micro,q.xy).rg*2-1;
                    float3 bump = float3(0,nx.yx)*w.x + float3(ny.x,0,ny.y)*w.y + float3(nz,0)*w.z;
                    scene.normal = normalize(scene.normal+.80*bump);
                    float3 sky = GroundLight()*float3(.37,.44,.55)*scene.ao*(.62+.38*scene.normal.y);
                    float3 direct = _MainLightColor.rgb*scene.shadow*saturate(dot(scene.normal,scene.sun));
                    float3 color = basalt*(sky+direct);
                    #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                        InputData inputData = (InputData)0;
                        inputData.positionWS = i.p;
                        inputData.normalizedScreenSpaceUV = screenUV;
                        uint lampCount = GetAdditionalLightsCount();
                        LIGHT_LOOP_BEGIN(lampCount)
                            Light lamp = GetAdditionalLight(lightIndex,i.p,half4(1,1,1,1),true);
                            color += basalt*lamp.color*(lamp.distanceAttenuation*lamp.shadowAttenuation
                                *saturate(dot(scene.normal,DuneDirection(lamp.direction))));
                        LIGHT_LOOP_END
                    #endif
                    color = SnowOnDune(color,at,scene.height,scene.normal,dist*PixelSpread(),scene.shadow);
                    return half4(ExteriorAir(color,i.p,dist,0,1),1);
                }
                DuneSample dune = ReadDunes(at,dx,dy);
                // At its rim a drift is the ground it lies on.
                if (i.piece.y>0) scene.form = smoothstep(0,.08,i.state.y);
                return half4(DuneSurface(dune,at,dx,dy,scene,i.p,scene.normal,screenUV),1);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;

            float4 Vert(uint vertex : SV_VertexID, uint instance : SV_InstanceID) : SV_POSITION
            {
                Placed at = Place(vertex,instance);
                float3 p = mul(_DuneFrame,float4(at.local,1)).xyz, n = mul((float3x3)_DuneFrame,at.normal);
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p,n,_LightDirection)));
            }

            half4 Frag() : SV_Target { return 0; }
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
                float3 local : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 p : TEXCOORD2;
            };

            Vertex Vert(uint vertex : SV_VertexID, uint instance : SV_InstanceID)
            {
                Placed at = Place(vertex,instance);
                Vertex o;
                o.local = at.local;
                o.p = mul(_DuneFrame,float4(at.local,1)).xyz;
                o.clip = TransformWorldToHClip(o.p);
                o.normal = at.normal;
                return o;
            }

            half4 Frag(Vertex i) : SV_Target
            {
                ClipHull(i.p);
                ClipContact(i.local.xz,i.local.y,distance(_WorldSpaceCameraPos,i.p),0);
                return half4(PackNormalWSToTexture(mul((float3x3)_DuneFrame,normalize(i.normal))),0);
            }
            ENDHLSL
        }
    }
}

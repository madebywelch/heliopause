#ifndef HELIOPAUSE_SAND_PASS
#define HELIOPAUSE_SAND_PASS
// What the contact mesh, the finer grid underfoot and the loose rocks share once
// they know which point of the desert a pixel shows. Include after Regional.hlsl.

float4x4 _DuneFrame; // From metres east, up from the datum and north of the ship to the scene

float3 DuneDirection(float3 v) { return mul(transpose((float3x3)_DuneFrame),v); }

// The triangle underfoot, moved to the relief map where that knows the brink
// better. A boot never sinks or floats by more than a hand. Cut holds metres from
// the four-metre bed to the finer ground of a hole, and how far that was moved.
float SkinHeight(float2 xz, float2 cut)
{
    float ground = SeaBed(xz).x+cut.x;
    float2 uv = (xz-_DuneMaps[0].xy)*_DuneMaps[0].z;
    float2 inset = _DuneSkin.z-abs(xz-_DuneSkin.xy);
    float share = saturate(min(inset.x,inset.y)/8)*step(max(abs(uv.x),abs(uv.y)),.49);
    float gap = SAMPLE_TEXTURE2D_ARRAY_LOD(_DuneHeights,sampler_DuneHeights,uv+.5,_DuneMaps[0].w,0).r-ground+cut.y;
    // A crater is newer than the map.
    share *= (1-smoothstep(.6,1.2,abs(gap)))*(1-smoothstep(0,.25,abs(cut.y)));
    return ground+share*clamp(gap,-.12,.15);
}

// Normal is the smooth one of the mesh, in the frame of the ground.
float3 DuneSurface(DuneSample dune, float2 at, float2 dx, float2 dy, SandScene scene, float3 p, float3 normal, float2 screenUV, float openSky = 1)
{
    float3 color = SnowOnDune(ShadeSand(dune,at,dx,dy,scene),at,scene.height,lerp(normalize(float3(-dune.slope.x,1,-dune.slope.y)),scene.normal,scene.form),scene.dist*PixelSpread(),scene.shadow);
    // Frost belongs to the plant. Ground snow must not erase the distant bed.
    [branch] if (_PaneBedCount>0 && scene.block==0)
        color = PanewortPaint(color,at,dx,dy,TerrainLight(dot(normal,scene.sun),scene.shadow));
    color *= openSky;
    #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
        InputData inputData = (InputData)0;
        inputData.positionWS = p;
        inputData.normalizedScreenSpaceUV = screenUV;
        uint lampCount = GetAdditionalLightsCount();
        LIGHT_LOOP_BEGIN(lampCount)
            Light lamp = GetAdditionalLight(lightIndex,p,half4(1,1,1,1),true);
            color += float3(.58,.33,.14)*lamp.color*(lamp.distanceAttenuation*lamp.shadowAttenuation
                *saturate(dot(scene.relief,AirTangent(lamp.direction)))*smoothstep(0,.05,dot(normal,AirTangent(lamp.direction))));
        LIGHT_LOOP_END
    #endif
    float haze = scene.dist*_MarineFog.w;
    haze = 1-exp(-min(36,haze*haze));
    return ExteriorAir(lerp(color,HazeRadiance(PlanetVector(-scene.view)),haze),p,scene.dist,haze,1);
}
#endif

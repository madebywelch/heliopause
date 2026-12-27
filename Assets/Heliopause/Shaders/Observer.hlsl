#ifndef HELIOPAUSE_OBSERVER
#define HELIOPAUSE_OBSERVER
#include "AerialPerspective.hlsl"
float4 _WorldDiscs[4], _DiscOrder, _PlanetDeparture;
float4 _FlightPosition;
float _Flight;
static const float Radius = 1700000;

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

// One sightline in the frame of the world that fills it. The sky and its
// half-resolution cloud march must agree on every one of these.
struct Observer
{
    float3 ray, direction, origin; // tangent frame, planet frame, eye
    float rayY, height, seaDepth;
    float world, detail;           // body under the eye, share of its near model
    float ground;                  // distance to datum, negative for open sky
};

Observer Observe(float3 view)
{
    Observer o;
    o.ray = normalize(AirTangent(view));
    o.direction = PlanetVector(o.ray);
    float3 eye = AirTangent(_WorldSpaceCameraPos);
    o.seaDepth = dot(_WaterPlane,float4(_WorldSpaceCameraPos,1));
    o.height = max(.03,dot(_WaterPlane.xyz,_WaterPlane.xyz)>.5 ?
        o.seaDepth : _FlightPosition.y+eye.y+.13);
    o.origin = _SphereOrigin.xyz + PlanetVector(float3(eye.x,o.height,eye.z));
    o.rayY = o.ray.y;
    o.world = _WorldVariant;
    o.detail = 1;
    if (_PlanetDeparture.w>0)
    {
        o.world = _DiscOrder.w;
        o.detail = smoothstep(.18,.47,_PlanetDeparture.w);
        float radius = Radius/_PlanetDeparture.w;
        o.origin = -radius*PlanetVector(_PlanetDeparture.xyz)-float3(0,Radius,0);
        o.height = max(.03,radius-Radius);
        o.rayY = -dot(_PlanetDeparture.xyz,o.ray);
    }
    o.ground = Intersection(o.rayY,o.height,0);
    return o;
}
#endif

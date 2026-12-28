#ifndef HELIOPAUSE_AIRLESS_SKY
#define HELIOPAUSE_AIRLESS_SKY
// The ground of an airless body beyond the reach of the terrain mesh, seen
// against open space. Nothing scatters between the eye and the last ridge.

float SightHeight(Observer o, float t)
{
    float r = Radius+o.height, radial = t*(t+2*r*o.rayY);
    return o.height+radial/(sqrt(max(0,r*r+radial))+r);
}

static const float MeshReach = 4300;
bool NearMesh() { return _TerrainFocus.z-_GroundRise<3000 && _FlightPosition.w>0; }

float3 GroundTrack(Observer o, float t)
{
    float3 q = o.origin+o.direction*t+float3(0,Radius,0);
    return Arrival(q*(Radius/length(q))-float3(0,Radius,0),o.height,o.world);
}

// Distance to the relief, or negative where the ray clears every summit.
// One correction from the mean level is enough on a steep view. A grazing
// ray has to be walked between the summits and the datum to find a skyline.
float AirlessGround(Observer o, float sight)
{
    const float Summit = 700;
    float enter = o.height>Summit ? Intersection(o.rayY,o.height,Summit) : 0;
    if (enter<0) return -1;
    // The terrain mesh hides everything nearer than this from low down. A
    // ray already above the summits there meets open sky.
    if (NearMesh()) enter = max(enter,MeshReach);
    if (o.rayY>0 && SightHeight(o,enter)>Summit) return -1;
    float leave = o.ground;
    if (leave<=0)
    {
        // Out through the far side of the shell of summits.
        float b = (Radius+o.height)*o.rayY;
        leave = -b+sqrt(max(0,b*b-(o.height-Summit)*(2*Radius+o.height+Summit)));
    }
    float drop = -dot(o.direction,normalize(o.origin+o.direction*enter+float3(0,Radius,0)));
    // From high up the relief moves the ground by a few pixels at most.
    if (o.ground>0 && o.height>5000 && drop>.12) return Intersection(o.rayY,o.height,360);
    [branch] if (o.ground>0 && drop>.30)
    {
        float t = Intersection(o.rayY,o.height,min(360,o.height-1));
        float h = AirlessHeight(GroundTrack(o,t),max(60,1.4*t*sight));
        return Intersection(o.rayY,o.height,min(h,o.height-1));
    }
    // Half as many leave ledges and overhangs on a distant skyline.
    const int Steps = 24;
    float t = enter, before = 1, last = enter;
    [loop] for (int i=1; i<=Steps; ++i)
    {
        t = lerp(enter,leave,(float)i/Steps);
        float gap = SightHeight(o,t)-AirlessHeight(GroundTrack(o,t),max(620,2*t*sight));
        if (gap<=0)
        {
            t = lerp(last,t,before/max(1e-3,before-gap));
            gap = SightHeight(o,t)-AirlessHeight(GroundTrack(o,t),max(40,1.4*t*sight));
            return max(1,t+gap/max(.08,drop));
        }
        before = gap;
        last = t;
    }
    return o.ground>0 ? o.ground : -1;
}

float3 AirlessView(Observer o, float3 sky)
{
    float sight = 1/max(1,.5*_ScaledScreenParams.y*abs(UNITY_MATRIX_P._m11));
    [branch] if (NearMesh() && o.ground>0 && o.ground<MeshReach)
    {
        if (_SkyCapture<.5) return 0;
        // Reflections see no mesh. A smooth ground is enough for them.
        float3 q = GroundTrack(o,o.ground), up = (q+float3(0,Radius,0))/Radius;
        return AirlessGlobe(up,-o.direction,o.world,900,SolarDirection(o.world),Insolation(up,o.world));
    }
    float t = AirlessGround(o,sight);
    if (t<=0) return sky;
    float3 p = GroundTrack(o,t), n = (p+float3(0,Radius,0))/Radius;
    float pixel = t*sight*rsqrt(max(.09,saturate(-dot(n,o.direction))));
    return AirlessGlobe(n,-o.direction,o.world,pixel,SolarDirection(o.world),Insolation(n,o.world));
}
#endif

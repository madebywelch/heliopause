#ifndef HELIOPAUSE_HULL_CROWD
#define HELIOPAUSE_HULL_CROWD

// Many parked or flying hulls from one mesh. HullCrowd.cs writes the place of every
// hull and of every body on it. Each vertex belongs to one body and one finish.
#define HULL_BODIES 24
StructuredBuffer<float4> _HullShips;  // place and snow, turn, powered switches
StructuredBuffer<float4> _HullBodies; // turn, shift and size on the hull
StructuredBuffer<uint> _HullDraws;    // which hulls
int _HullFirst;

float3 HullTurn(float4 q,float3 v) { return v+2*cross(q.xyz,cross(q.xyz,v)+q.w*v); }

struct HullStand
{
    float4 turn;
    float3 shift;
    float size; // zero for a leg that has sheared off
    uint snow, powered;
};

// The tag of a vertex holds its batch, finish and body.
HullStand HullPose(float4 tag,uint id)
{
    uint ship=_HullDraws[_HullFirst+id], body=2*(ship*HULL_BODIES+(uint)(tag.z*255+.5));
    float4 place=_HullShips[3*ship], turn=_HullShips[3*ship+1], q=_HullBodies[body], t=_HullBodies[body+1];
    HullStand o;
    o.turn=float4(turn.w*q.xyz+q.w*turn.xyz+cross(turn.xyz,q.xyz),turn.w*q.w-dot(turn.xyz,q.xyz));
    o.shift=place.xyz+HullTurn(turn,t.xyz);
    o.size=t.w;
    o.snow=asuint(place.w);
    o.powered=(uint)_HullShips[3*ship+2].x;
    return o;
}

float3 HullWorld(HullStand at,float3 p) { return at.shift+HullTurn(at.turn,p*at.size); }
#endif

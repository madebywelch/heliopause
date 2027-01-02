#ifndef HELIOPAUSE_CROWD
#define HELIOPAUSE_CROWD

// Many bodies from one mesh. Throng.cs writes a turn and a shift for every
// bone, and each vertex belongs to exactly one. The including shader keeps its
// own shading, so a figure in a crowd is lit like the single suit it replaces.
//   _CROWD        close by, solid
//   _CROWD_LOOSE  close by, while one level of detail gives way to the next
//   _CROWD_FAR    small on screen. Fine relief becomes its own average.
#if defined(_CROWD) || defined(_CROWD_LOOSE) || defined(_CROWD_FAR)
#define CROWD 1

StructuredBuffer<float4> _CrowdBodies; // place, turn, (state, last pose, next pose, blend), tab colour
StructuredBuffer<float4> _CrowdBones;  // turn, shift and how much larger than at rest
StructuredBuffer<float2> _CrowdDraws;  // body, share of pixels shown, negative while leaving
float4 _CrowdPaint[160]; // colour, kind
float4 _CrowdGloss[160]; // smoothness, metallic, glow, 1 crew colour, 2 panels of it, -1 hood, -2 face under it
int _CrowdFirst;

float3 Turn(float4 q,float3 v) { return v+2*cross(q.xyz,cross(q.xyz,v)+q.w*v); }
float4 Join(float4 a,float4 b) { return float4(a.w*b.xyz+b.w*a.xyz+cross(a.xyz,b.xyz),a.w*b.w-dot(a.xyz,b.xyz)); }

struct Stand
{
    float4 turn;
    float3 shift;
    float size; // a seat stretches the links of a suit, a glove that is put away has none
    uint worn; // the value a single suit keeps on its renderer
    uint paint;
    half4 tab; // colour, share of pixels shown
};

Stand Pose(float4 tag,uint id)
{
    uint2 part=(uint2)(tag.xy*255+.5);
    float2 draw=_CrowdDraws[_CrowdFirst+id];
    uint body=4*(uint)draw.x;
    float4 place=_CrowdBodies[body], turn=_CrowdBodies[body+1], state=_CrowdBodies[body+2];
    uint a=(uint)state.y+2*part.x, b=(uint)state.z+2*part.x;
    float4 q=_CrowdBones[b];
    float4 t=_CrowdBones[b+1];
    if(state.w<1)
    {
        float4 was=_CrowdBones[a];
        q=normalize(lerp(was,dot(was,q)<0?-q:q,state.w));
        t=lerp(_CrowdBones[a+1],t,state.w);
    }
    Stand o;
    o.turn=Join(turn,q);
    o.shift=place.xyz+Turn(turn,t.xyz);
    o.size=1+t.w;
    // Only the chest swells and carries the collar under the neck ring.
    uint worn=asuint(state.x);
    o.worn=part.x==0?worn:worn&~(255u|(1u<<25));
    o.paint=part.y;
    o.tab=half4(_CrowdBodies[body+3].rgb,draw.y);
    return o;
}

// Two levels share the pixels of a figure between them while they change
// over. Where both cover a pixel exactly one of them is drawn.
void Fray(float2 pixel,float share)
{
    float grain=frac(52.9829189*frac(dot(floor(pixel),float2(.06711056,.00583715))));
    clip(share>=0?share-grain-1e-4:grain+share+1);
}
#endif
#endif

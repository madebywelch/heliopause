#ifndef HELIOPAUSE_HOME_COVER
#define HELIOPAUSE_HOME_COVER

// The nearest home from above, one texel for each cell of its lattice. Red is
// the height of its highest roof or deck, green the height of its lowest one.
// HomeField writes both and the way from the deck frame into the lattice.
TEXTURE2D(_HomeCover);
float4x4 _HomeFrame;
float _HomeNear;

float2 HomeColumn(float3 p,out float height)
{
    float3 q=mul(_HomeFrame,float4(p,1)).xyz;
    height=q.y;
    int2 cell=(int2)floor(q.xz/3+16.5);
    if(any(cell<0) || any(cell>31)) return float2(-1000,1000);
    return LOAD_TEXTURE2D_LOD(_HomeCover,cell,0).rg;
}

// Positive where rain can fall. A roof keeps its whole column dry.
float HomeRain(float3 p)
{
    if(_HomeNear<=0) return 1;
    float y;
    float2 column=HomeColumn(p,y);
    return y-column.x;
}

// Positive where a plant can show. It may grow under a raised deck, but not
// through it. An open deck also hides what would stand up through it, while a
// crown may still lean over a roof.
float HomeGrowth(float3 p)
{
    if(_HomeNear<=0) return 1;
    float y;
    float2 column=HomeColumn(p,y);
    return max(y-column.x-(column.x-column.y>1 ? .04 : 1.4),column.y-.27-y);
}
#endif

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

// Positive where rain can fall. A drop is followed back up its slanted path,
// cell by cell. Where that leads through a house, the house has caught it, so
// the side away from the wind stays dry and nothing falls out of a wall.
float3 _RainDown;
float HomeRain(float3 p)
{
    if(_HomeNear<=0) return 1;
    float3 q=mul(_HomeFrame,float4(p,1)).xyz, back=-mul((float3x3)_HomeFrame,_RainDown);
    float2 at=q.xz/3+16.5, way=back.xz/3;
    way=abs(way)<1e-4 ? 1e-4 : way;
    int2 cell=(int2)floor(at);
    float t=0;
    [loop] for(int i=0;i<6;i++)
    {
        float2 leave=(cell+(way>0 ? 1 : 0)-at)/way;
        float next=min(leave.x,leave.y);
        if(all(cell>=0) && all(cell<=31))
        {
            float2 column=LOAD_TEXTURE2D_LOD(_HomeCover,cell,0).rg;
            if(q.y+back.y*t<column.x && q.y+back.y*next>column.y) return -1;
        }
        if(leave.x<leave.y) cell.x+=way.x>0 ? 1 : -1;
        else cell.y+=way.y>0 ? 1 : -1;
        t=next;
    }
    return 1;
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

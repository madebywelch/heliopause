#ifndef HELIOPAUSE_HOME_COVER
#define HELIOPAUSE_HOME_COVER

// The nearest home from above, one texel for each cell of its lattice. Red is
// the height of its highest roof or deck, green the height of its lowest one.
// HomeField writes both and the way from the deck frame into the lattice. Blue
// and alpha are whole numbers that say which faces of each cell keep snow out.
TEXTURE2D(_HomeCover);
float4x4 _HomeFrame;
float _HomeNear;

// The shaft screens out the crosswind. Project onto the narrow end of
// LavaTube.Shaft in east and north, the same ellipse that admits daylight.
float4 _TubeOpening;
float _HallFall;
bool TubeShelter(float3 p,float4 rotation)
{
    if (_HallFall<.5) return false;
    float3 q=rotation.xyz;
    float3 local=p+2*cross(q,cross(q,p)+rotation.w*p);
    float2 d=(local.xz-_TubeOpening.xz)*float2(1,.86);
    return dot(d,d)>_TubeOpening.w*_TubeOpening.w;
}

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

// One where a flake can be. It is followed back up the wind through the lattice.
// A floor, a roof or a wall in between has caught it, unless it came through
// an open door. Snow drives in much flatter than rain, so walls count here.
float HomeSnow(float3 p,float3 wind)
{
    if(_HomeNear<=0) return 1;
    float3 at=mul(_HomeFrame,float4(p,1)).xyz/3+float3(16.5,2,16.5), way=-mul((float3x3)_HomeFrame,wind)/3;
    way=abs(way)<1e-4 ? 1e-4 : way;
    int3 cell=(int3)floor(at), to=way>0 ? 1 : -1, face=way>0 ? 1 : 0;
    // Nothing of a home is that far away.
    if(any(cell.xz<-8) || any(cell.xz>39) || cell.y>7) return 1;
    [loop] for(int i=0;i<16;i++)
    {
        float3 leave=(cell+face-at)/way;
        float t=min(leave.x,min(leave.y,leave.z));
        // The face that comes next, across x, up or across z.
        int3 across=leave.x<=t ? int3(1,0,0) : leave.y<=t ? int3(0,1,0) : int3(0,0,1), owner=cell+across*face;
        if(all(owner>=0) && all(owner<=int3(31,7,31)))
        {
            float2 bits=LOAD_TEXTURE2D_LOD(_HomeCover,owner.xz,0).ba;
            uint slot=across.x+2*across.z;
            if(((uint)bits.x>>(owner.y*3+slot))&1)
            {
                // The way through is 1.04 m wide in the middle of the panel and 2.06 m high.
                float3 hit=frac(at+way*t);
                float aside=abs((across.x>0 ? hit.z : hit.x)-.5);
                bool door=slot>0 && (((uint)bits.y>>(owner.y*2+slot-1))&1);
                if(!door || aside>.173 || hit.y>.687) return 0;
            }
        }
        cell+=across*to;
        if(cell.y>7) return 1;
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

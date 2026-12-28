#ifndef HELIOPAUSE_HULL_WATER
#define HELIOPAUSE_HULL_WATER
#include "ShipVolume.hlsl"

// Where water can be around a ship. HullVolume measures every hull from its own
// triangles, DeckWater runs the water that has come aboard, and everything here
// only looks up those two. Slot 0 is the ship the world is drawn around.
#define HULLS 4
float _HullCount;
float4x4 _HullFrames[HULLS]; // world to ship
float4 _HullBoxes[HULLS];    // first cell in ship metres, layer in the maps
float4 _HullLimits[HULLS];   // last cell of this hull, whether its deck water runs
float4 _HullWaters[HULLS];   // height above the sea around it, from a place in the ship
float4 _HullMap;             // cells of one layer, number of layers
TEXTURE3D(_HullClearance); SAMPLER(sampler_HullClearance);
TEXTURE2D_ARRAY(_HullDecks); SAMPLER(sampler_HullDecks);
// Level of the water on each deck in ship metres, how high the metal is still
// wet, foam, and the level that stands against the walls beside it.
TEXTURE2D_ARRAY(_DeckLevels); SAMPLER(sampler_DeckLevels);

float3 HullCell(int hull,float3 ship) { return (ship-_HullBoxes[hull].xyz)*10; }

// Metres to the skin, negative in metal and in rooms.
float HullClearance(int hull,float3 ship)
{
    float3 g=HullCell(hull,ship), q=clamp(g,0,_HullLimits[hull].xyz);
    float apart=length(g-q)*.1;
    [branch] if(apart>2) return apart;
    q.y+=_HullBoxes[hull].w*_HullMap.y;
    float3 uv=(q+.5)/float3(_HullMap.x,_HullMap.y*_HullMap.w,_HullMap.z);
    return 1.2*SAMPLE_TEXTURE3D_LOD(_HullClearance,sampler_HullClearance,uv,0).r+apart;
}

float WaterHullDistance(float3 world)
{
    float best=8;
    [loop] for(int i=0;i<(int)_HullCount;i++)
        best=min(best,HullClearance(i,mul(_HullFrames[i],float4(world,1)).xyz));
    return best;
}

float2 DeckUV(int hull,float3 ship) { return (HullCell(hull,ship).xz+.5)/_HullMap.xz; }

// Height of the lowest open deck, metres inside its rim, the roof over it, and what
// water does there: 1 on a deck and more behind a rim, .3 and more on a side that rises
// from a deck, 0 on an outer side.
float4 HullDeck(int hull,float3 ship)
{
    float2 g=HullCell(hull,ship).xz;
    if(any(g!=clamp(g,0,_HullLimits[hull].xz))) return float4(-99,-1,-99,0);
    float4 deck=SAMPLE_TEXTURE2D_ARRAY_LOD(_HullDecks,sampler_HullDecks,DeckUV(hull,ship),_HullBoxes[hull].w,0);
    // Halfway between a visor and the open deck beside it there is no roof at half height.
    deck.z=LOAD_TEXTURE2D_ARRAY_LOD(_HullDecks,int2(g+.5),(int)_HullBoxes[hull].w,0).z;
    return deck;
}

// How far a place belongs to a deck. On an outer side the open sea draws its own edge.
float DeckShare(float kind) { return smoothstep(.1,.3,kind); }

// How far a side has risen from its deck.
float DeckRise(float kind) { return kind>.2 && kind<.95 ? max(0,kind-.3)/.3 : 0; }

float DeckRise(int hull,float3 ship)
{
    float2 g=HullCell(hull,ship).xz, t=frac(g);
    int2 first=int2(floor(g)), last=int2(_HullLimits[hull].xz);
    float rise=0;
    [unroll] for(int k=0;k<4;++k)
    {
        int2 step=int2(k&1,k>>1);
        float2 share=lerp(1-t,t,step);
        rise+=share.x*share.y*DeckRise(LOAD_TEXTURE2D_ARRAY_LOD(_HullDecks,clamp(first+step,0,last),(int)_HullBoxes[hull].w,0).w);
    }
    return rise;
}

float4 DeckLevel(int hull,float3 ship)
{
    return SAMPLE_TEXTURE2D_ARRAY_LOD(_DeckLevels,sampler_DeckLevels,DeckUV(hull,ship),hull,0);
}

// Where the sea stands well above a deck it is drawn itself. Below that the water
// that came over the rim takes its place. Around that depth both stand equally high and
// look alike, and both are drawn, for two half clear surfaces would show what lies behind.
static const float Drowned=.6;

// How much of the open sea to draw here. It ends at the skin, and above a deck it
// gives way to the water that really came over the rim. Water that stands over a
// roof has no such model, so there it thins out with its depth instead.
float SeaCover(float3 world,out float clearance)
{
    clearance=8;
    float cover=1;
    [loop] for(int i=0;i<(int)_HullCount;i++)
    {
        float3 ship=mul(_HullFrames[i],float4(world,1)).xyz;
        float skin=HullClearance(i,ship);
        clearance=min(clearance,skin);
        [branch] if(skin<2)
        {
            float4 deck=HullDeck(i,ship);
            float above=ship.y-deck.x;
            if(deck.y>0 && above>-.03)
            {
                float roof=ship.y-deck.z;
                bool upper=deck.z>deck.x+.3 && roof>-.03;
                float share=DeckShare(deck.w);
                // On a sill or a flank it thins out over the last finger's breadth.
                if(!upper && _HullLimits[i].w>.5)
                    cover=min(cover,max((1-share)*smoothstep(-.02,.05,above),step(Drowned,above+DeckRise(i,ship))));
                else cover=min(cover,smoothstep(.005,.12,upper ? roof : above));
            }
        }
    }
    // The skin is measured to a centimetre. Let the metal itself draw that edge.
    return cover*smoothstep(0,.016,clearance);
}

// The water that stands before a point of the ship itself, and the mark it left
// there, in ship metres, and how many of the cells around know one. A wall asks what
// lies at its foot, a deck what lies on it. Cells beside a wall differ by metres, so
// weigh each by itself.
float3 WaterBefore(int hull,float3 ship)
{
    float2 g=HullCell(hull,ship).xz, t=frac(g);
    int2 first=int2(floor(g)), last=int2(_HullLimits[hull].xz);
    float3 sum=0;
    [unroll] for(int k=0;k<4;++k)
    {
        int2 step=int2(k&1,k>>1), cell=clamp(first+step,0,last);
        float deck=LOAD_TEXTURE2D_ARRAY_LOD(_HullDecks,cell,(int)_HullBoxes[hull].w,0).x;
        float4 level=LOAD_TEXTURE2D_ARRAY_LOD(_DeckLevels,cell,hull,0);
        float stands=ship.y>deck-.05 ? level.x : level.w;
        float2 share=lerp(1-t,t,step);
        // A wall with a dry foot keeps only its mark.
        if(stands>-50) sum+=float3(stands,level.y,1)*(share.x*share.y+1e-4);
    }
    return sum.z>0 ? float3(sum.xy/sum.z,sum.z) : float3(-99,-99,0);
}

// Depth of a pane or a step, given how deep the open sea would have it. Water is
// there only if it got there.
float DepthAboard(float3 world,float depth,float rise)
{
    [branch] if(_HullCount>.5 && _HullLimits[0].w>.5 && depth>-.5)
    {
        float3 ship=mul(_HullFrames[0],float4(world,1)).xyz;
        float4 deck=HullDeck(0,ship);
        if(deck.y>-.1 && deck.w>.2)
            // The water climbs a finger's breadth up the pane. Without that the eye
            // finds a gap between the two and looks in under the surface.
            depth=min(depth,(WaterBefore(0,ship).x-ship.y)*rise+.03);
    }
    return depth;
}
#endif

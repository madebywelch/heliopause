#ifndef HELIOPAUSE_DECK_SHEET
#define HELIOPAUSE_DECK_SHEET
// The water on a deck, drawn by the sea's own shader. The grid lies in the plan of
// one ship and takes its height from DeckWater. Include after HullWater.hlsl.
float _DeckShip;
float4x4 _DeckPose; // ship to world

float DeckHeight(int2 cell) { return LOAD_TEXTURE2D_ARRAY_LOD(_DeckLevels,cell,(int)_DeckShip,0).x; }

// Where the surface stands over this column, and its slope in the sea's own axes.
float3 DeckSurface(float2 column,out float2 slope)
{
    int hull=(int)_DeckShip;
    int2 cell=int2(round(HullCell(hull,float3(column.x,0,column.y)).xz));
    float3 ship=float3(column.x,DeckHeight(cell),column.y);
    float3 normal=float3(DeckHeight(cell-int2(1,0))-DeckHeight(cell+int2(1,0)),.2,
                         DeckHeight(cell-int2(0,1))-DeckHeight(cell+int2(0,1)));
    normal=TransformWorldToObjectDir(mul((float3x3)_DeckPose,normal));
    slope=clamp(-normal.xz/max(.3,normal.y),-1.5,1.5);
    return mul(_DeckPose,float4(ship,1)).xyz;
}

// Whether the sheet is there, its foam, how much of the deck it hides, and how nearly it
// has become the sea, at one pixel. The open sea may stand above it.
float4 DeckSheet(float3 world,float above)
{
    int hull=(int)_DeckShip;
    float3 ship=mul(_HullFrames[hull],float4(world,1)).xyz;
    float4 deck=HullDeck(hull,ship);
    float depth=ship.y-deck.x;
    float4 level=DeckLevel(hull,ship);
    float foam=level.z;
    // Past a flooded rim it lies on the sea it came from and gives way to it. Where the
    // sea is lower it ends at the rim.
    float flooded=smoothstep(-.02,.05,level.w-deck.x);
    float edge=smoothstep(lerp(-.01,-.32,flooded),lerp(.03,-.04,flooded),deck.y);
    float drowned=depth+above+DeckRise(hull,ship);
    float cover=step(drowned,Drowned+.12)*smoothstep(.002,.02,depth)*edge*DeckShare(deck.w)*step(.012,HullClearance(hull,ship));
    // Between a dry roof and the deck below the grid only connects two levels. No
    // water stands as steep as that.
    float3 plane=cross(ddy(ship),ddx(ship));
    cover*=smoothstep(.3,.5,abs(plane.y)/max(1e-9,length(plane)));
    // Clear water hides little. What hides a deck is the sky in it, and foam.
    float body=1-exp(-9*max(0,depth));
    // Bubbles need a finger of water to float in.
    foam*=smoothstep(.005,.05,depth);
    return float4(cover,foam,lerp(.16+.84*body,1,.75*foam),smoothstep(.25,Drowned,drowned));
}
#endif

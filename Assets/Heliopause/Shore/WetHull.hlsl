#ifndef HELIOPAUSE_WET_HULL
#define HELIOPAUSE_WET_HULL
#include "HullWater.hlsl"

// Metal that the sea stood against or ran over. It is dark and shines until it has
// dried. Uses the grunge map of HullSurface.hlsl, whose fourth channel holds runs.
float WetHull(float3 world,inout SurfaceData s)
{
    float coverage=0;
    // Taken here, because a pixel leaves the loop at its own ship.
    float3 dx=ddx(world), dy=ddy(world);
    [loop] for(int i=0;i<(int)_HullCount;i++)
    {
        [branch] if(_HullLimits[i].w<.5) continue;
        float3 ship=mul(_HullFrames[i],float4(world,1)).xyz;
        float up=dot(_HullWaters[i],float4(ship,1));
        [branch] if(abs(up)>12) continue;
        float4 deck=HullDeck(i,ship);
        float4 level=DeckLevel(i,ship);
        // The gutter along a pane belongs to the deck, though its cells climb the glass.
        bool aboard=deck.y>0 && (deck.w>.95 ? ship.y>deck.x-.12 : deck.w>.28 && abs(ship.y-deck.x)<.2);
        // Most of a hull is dry, and one look at the maps can tell.
        [branch] if(deck.y<-.5 || (aboard ? max(level.x,level.y)<deck.x-.02 : up>1.6)) continue;
        [branch] if(HullClearance(i,ship)<-.07) continue;
        float3 water=WaterBefore(i,ship);
        if(aboard && water.x<-50) water=float3(level.xy,1);
        float3 sx=mul((float3x3)_HullFrames[i],dx), sy=mul((float3x3)_HullFrames[i],dy);
        const float2x3 side={.9,0,.9, 0,.13,0};
        float run=SAMPLE_TEXTURE2D_GRAD(_HullGrunge,sampler_HullGrunge,mul(side,ship),mul(side,sx),mul(side,sy)).a;
        // The mark of a wall fades in runs, the mark of a deck in puddles.
        // Far in under the hull no level is known, only that the sea is there. Let the
        // mark run out towards those cells instead of ending in corners.
        float above=water.x<-50 ? up : ship.y-max(water.x,water.y)+.5*saturate(1-water.z);
        above=aboard ? above : min(above,up+.35)-.22*run;
        float wet=1-smoothstep(-.004,aboard ? .03 : .05,above);
        [branch] if(wet<=0) continue;
        coverage=max(coverage,wet);
        s.albedo*=lerp(1,.55+.3*s.metallic,wet);
        s.smoothness=lerp(s.smoothness,.94,.85*wet);
        s.clearCoatMask*=1-wet;
        // What runs off the deck comes down the side in white strands.
        float over=saturate(6*(level.x-deck.x))*step(level.w,deck.x)*step(ship.y,deck.x-.02);
        [branch] if(over>0 && deck.y<.1)
        {
            float2 fall=float2(0,.13*2.2*_Time.y);
            float strand=SAMPLE_TEXTURE2D_GRAD(_HullGrunge,sampler_HullGrunge,mul(side,ship)*float2(1.7,1)+fall,mul(side,sx)*float2(1.7,1),mul(side,sy)).a;
            float white=over*smoothstep(.25,.7,strand)*exp(-.6*(deck.x-ship.y));
            s.albedo=lerp(s.albedo,.5,.4*white);
            s.metallic*=1-white;
        }
    }
    return coverage;
}
#endif

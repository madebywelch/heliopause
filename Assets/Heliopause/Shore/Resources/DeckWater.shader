Shader "Heliopause/Deck water"
{
    // The water that came aboard, seen in the plan of each ship. A cell holds its
    // depth, its speed over the deck and its foam. The sea stands along the rim and
    // pushes water over it wherever it is higher, and gravity takes it off again.
    Properties { [HideInInspector] _MainTex ("Unused", 2D) = "black" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        HLSLINCLUDE
        #pragma target 4.5
        #pragma vertex Vert
        #pragma fragment Frag
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../HullWater.hlsl"
        #include "../SeaState.hlsl"
        TEXTURE2D_ARRAY(_DeckState); SAMPLER(sampler_DeckState);
        TEXTURE2D_ARRAY(_DeckRaw);
        TEXTURE2D(_SeaWake); SAMPLER(sampler_SeaWake);
        float4x4 _DeckToSea; // ship metres to the frame of the sea grid
        float4 _DeckStep;    // ship, layer, seconds, weight along the ship's own mast
        float4 _DeckSlip;    // the sea past the hull, in ship axes
        float4 _SeaGrid;

        float4 Vert(float4 position : POSITION) : SV_POSITION { return TransformObjectToHClip(position.xyz); }

        int2 Cells() { return int2(_HullMap.xz); }
        float4 Plan(int2 p) // deck height, metres inside the rim, roof, what water does there
        {
            if(any(p<0) || any(p>=Cells())) return float4(-99,-1,-99,0);
            return LOAD_TEXTURE2D_ARRAY_LOD(_HullDecks,p,(int)_DeckStep.y,0);
        }
        // Beyond the rim, and down the outer sides, there is only the sea.
        bool Aboard(float4 plan) { return plan.y>0 && plan.w>.2; }
        float4 State(int2 p) { return LOAD_TEXTURE2D_ARRAY_LOD(_DeckState,clamp(p,0,Cells()-1),(int)_DeckStep.x,0); }

        // Height of the open sea in ship metres, above one column of the ship.
        float SeaAt(int2 p,float guess)
        {
            float3 ship=float3(p.x*.1,guess,p.y*.1);
            ship.xz+=_HullBoxes[(int)_DeckStep.x].xz;
            float rise=max(.3,_DeckToSea._m11);
            [unroll] for(int i=0;i<2;++i)
            {
                float3 q=mul(_DeckToSea,float4(ship,1)).xyz;
                float2 uv=q.xz*_SeaGrid.x+.5;
                float swell=SeaSurface(q.xz).x+SAMPLE_TEXTURE2D_LOD(_SeaWake,sampler_SeaWake,uv,0).x;
                ship.y+=(swell-q.y)/rise;
            }
            return ship.y;
        }
        ENDHLSL

        Pass
        {
            Name "Flow"
            HLSLPROGRAM
            // Height of a column's deck as gravity sees it on a leaning ship.
            float Lean(int2 p)
            {
                float2 at=p*.1+_HullBoxes[(int)_DeckStep.x].xz;
                return dot(at,_DeckToSea._m10_m12)/max(.3,_DeckToSea._m11);
            }

            // Water leaving through one face, and the push it takes along. Both sides
            // see the higher deck as a sill, so still water stays still on any shape.
            float3 Face(float h,float2 u,float b,float hn,float2 un,float bn,float2 n)
            {
                float g=_DeckStep.w, sill=max(b,bn);
                float l=max(0,h+b-sill), r=max(0,hn+bn-sill);
                float a=dot(u,n), c=dot(un,n);
                float w=max(l>0 ? abs(a)+sqrt(g*l) : 0,r>0 ? abs(c)+sqrt(g*r) : 0);
                float mass=.5*(l*a+r*c)-.5*w*(r-l);
                float2 push=.5*(l*a*u+r*c*un)-.5*w*(r*un-l*u)+n*(.25*g*(r*r-l*l));
                return float3(mass,push);
            }

            float4 Frag(float4 pixel : SV_POSITION) : SV_Target
            {
                int2 p=int2(pixel.xy);
                float4 plan=Plan(p);
                if(!Aboard(plan)) return 0;
                float dt=_DeckStep.z;
                float4 s=State(p);
                float lean=Lean(p), b=plan.x+lean, h=s.x;
                float2 u=s.yz, sea=_DeckSlip.xz;
                float3 lost=0;
                float shear=0, over=0, foot=0;
                const int2 way[4]={int2(1,0),int2(-1,0),int2(0,1),int2(0,-1)};
                [loop] for(int i=0;i<4;++i)
                {
                    int2 q=p+way[i];
                    float4 next=Plan(q);
                    float hn, bn;
                    float2 un;
                    [branch] if(Aboard(next))
                    {
                        float4 t=State(q);
                        hn=t.x; un=t.yz; bn=next.x+Lean(q);
                        if(bn<b) foot=max(foot,hn+bn-b);
                    }
                    else
                    {
                        // Beyond the rim lies the sea, higher or lower than the deck.
                        bn=b;
                        hn=clamp(SeaAt(q,plan.x)+Lean(q)-b,0,1.5);
                        un=sea;
                        over=max(over,hn-h);
                    }
                    shear=max(shear,length(un-u)*step(.004,hn));
                    lost+=Face(h,u,b,hn,un,bn,way[i]);
                }
                float2 run=h*u-10*dt*lost.yz;
                h=max(0,h-10*dt*lost.x);
                // Two feet down there is no deck to run over any more, only the sea.
                // SeaCover and DeckSheet hand the picture over at the same depth. The way
                // there is gradual, or the front would stand like a wall.
                float deep=SeaAt(p,plan.x+h)-plan.x, down=deep+DeckRise(plan.w);
                float pressed=smoothstep(.3,.6,down);
                h=lerp(h,max(0,deep),max(smoothstep(.5,.6,down),1-exp(-40*dt*pressed*pressed)));
                // Only a rim holds water up. What the sea leaves on a roof as the ship
                // bobs up would else stand there as a dome. On a pane it stands no higher
                // than at the foot, or the run up a windscreen would hide the view.
                bool side=plan.w<.95;
                float held=side ? max(0,max(foot,deep)) : max(0,deep)+plan.w-1+.04;
                h=min(h,held)+(side ? 0 : max(0,h-held)*exp(-8*dt));
                u=h>.003 ? run/h : 0;
                float speed=length(u);
                u*=min(1,5/max(.01,speed));
                // Paint, rivets and rails hold a thin sheet back.
                u/=1+dt*(.25+.02*speed/max(.008,h));
                h=clamp(h-.0008*dt,0,5);
                // A flank or a recess runs dry, however its cells lie.
                if(side) h*=exp(-dt*(h<.15 ? 6 : .8));
                float2 from=(pixel.xy-10*dt*u)/_HullMap.xz;
                float foam=SAMPLE_TEXTURE2D_ARRAY_LOD(_DeckState,sampler_DeckState,from,(int)_DeckStep.x,0).w;
                float beaten=saturate(.55*shear+.25*max(0,speed-.6)+3*over);
                foam+=dt*(2.2*beaten*max(0,.72-foam)-(.45+.02/max(.02,h))*foam);
                return float4(h,u,saturate(foam)*step(.001,h));
            }
            ENDHLSL
        }

        Pass
        {
            Name "Raw level"
            HLSLPROGRAM
            float4 Frag(float4 pixel : SV_POSITION) : SV_Target
            {
                int2 p=int2(pixel.xy);
                float4 plan=Plan(p);
                float4 s=State(p);
                if(!Aboard(plan)) return float4(plan.y<-.585 ? -99 : SeaAt(p,plan.x),plan.x,0,1);
                return float4(s.x>(plan.w>.95 ? .004 : .15) ? plan.x+s.x : -99,plan.x,s.w,0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Level"
            HLSLPROGRAM
            float4 Raw(int2 p) { return LOAD_TEXTURE2D_ARRAY_LOD(_DeckRaw,clamp(p,0,Cells()-1),(int)_DeckStep.x,0); }

            // Carry each surface on into the cells around it that have none. The sheet then
            // ends where it meets the metal, not at the side of a cell, and a bore has a
            // slope that can be seen.
            float4 Frag(float4 pixel : SV_POSITION) : SV_Target
            {
                int2 p=int2(pixel.xy);
                float4 here=Raw(p);
                bool open=here.w>.5;
                // Open cells whose sea is below the deck are only air to the deck's water.
                bool air=open && here.x<here.y;
                float2 near=0, wall=0, high=0;
                float brink=0, some=0, foam=here.z, lowest=here.y, lies=-99;
                float inside=Plan(p).y;
                // Well inside, a level only has to be smooth.
                int reach=inside>.45 && here.x>-50 ? 2 : 3;
                [loop] for(int z=-reach;z<=reach;++z)
                [loop] for(int x=-reach;x<=reach;++x)
                {
                    float4 there=Raw(p+int2(x,z));
                    lowest=min(lowest,there.y);
                    if(there.x<-50) continue;
                    if(there.w<.5) lies=max(lies,there.x);
                    float d=x*x+z*z, w=1/(1+d*d);
                    bool fall=there.w>.5 && there.x<there.y;
                    if(there.y<here.y-.3 || there.w>.5) wall+=float2(there.x,1)*w;
                    if(fall) { brink+=1; continue; }
                    some=1;
                    if(d<(air ? 14 : 6) && there.y<max(here.x,here.y)+.25) near+=float2(there.x,1)*w;
                    if(there.x>here.y) high+=float2(there.x,1);
                    if(d<2) foam=max(foam,.8*there.z);
                }
                float side=wall.y>0 ? wall.x/wall.y : -99;
                // A dry flank takes the level at its foot. Its own height would pull the
                // sheet up along it in spikes. Where there is no water at all, stay below the
                // lowest metal around, for the grid is coarser than a pane or the step up to
                // a roof, and a sheet that follows those breaks through in shards.
                float level=near.y>0 ? near.x/near.y : min(lowest-(some>0 ? .04 : .4),side>-50 ? side : 99);
                // Over a flooded rim the sea pours in a slope, not down a step. Where the
                // water runs off instead it thins out towards the edge.
                float share=1;
                [branch] if(inside>0)
                {
                    share=brink/(brink+high.y+.01);
                    if(high.y>0) level=lerp(max(level,high.x/high.y),level,max(share,smoothstep(.05,.5,inside)));
                }
                if(some>0 && (inside>0 || air)) level=lerp(level,here.y+.25*max(0,level-here.y),share*(1-smoothstep(.05,.4,inside)));
                // Wet metal dries from the top down, walls sooner than decks. A wall keeps the mark of what
                // stood against it, a deck of what lay on it, as far up as that reached.
                float last=SAMPLE_TEXTURE2D_ARRAY_LOD(_DeckLevels,sampler_DeckLevels,pixel.xy/_HullMap.xz,(int)_DeckStep.x,0).y;
                float mark=max(side,near.y>0 ? level : lies>-50 ? min(here.y-.04,lies) : here.y-.4);
                float wet=max(mark,mark+(last-mark)*exp(-_DeckStep.z*(last>here.y+.25 ? .35 : .07)));
                return float4(level,clamp(wet,-20,20),foam,side);
            }
            ENDHLSL
        }
    }
}

Shader "Heliopause/Boot tread"
{
    // Draws boot strikes into a height map. Red is metres above the undisturbed
    // ground, green is how firmly the soil was packed.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            // A new sole replaces what it covers. Its rim piles up on top.
            Blend One OneMinusSrcAlpha
            ColorMask RG
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Strike { float4 frame, shape; };
            StructuredBuffer<Strike> _Treads;
            float4 _TreadWindow; // Clip units per metre, metres per texel, first strike

            struct Vertex
            {
                float4 clip : SV_POSITION;
                float2 sole : TEXCOORD0;
                nointerpolation float3 shape : TEXCOORD1;
            };

            Vertex Vert(uint corner : SV_VertexID, uint id : SV_InstanceID)
            {
                Strike s = _Treads[id+(uint)_TreadWindow.z];
                float2 q = float2(corner==1 || corner==2 || corner==4, corner==2 || corner>=4);
                // Sand slumps and piles up well outside the sole.
                q = lerp(float2(-.17,-.18),float2(.17,.33),q)*(1+.45*max(0,s.shape.w));
                float2 toe = s.frame.zw;
                float2 p = s.frame.xy+q.x*float2(toe.y,-toe.x)+q.y*toe;
                Vertex v;
                v.clip = float4(p*_TreadWindow.x,.5,1);
                #if UNITY_UV_STARTS_AT_TOP
                v.clip.y = -v.clip.y;
                #endif
                // Positive x always points to the outside of this boot.
                v.sole = float2(q.x*s.shape.y,q.y);
                v.shape = s.shape.xzw;
                return v;
            }

            float Hash(float2 p)
            {
                float3 h = frac(p.xyx*float3(.1031,.11369,.13787));
                h += dot(h,h.yzx+19.19);
                return frac((h.x+h.y)*h.z);
            }

            float Grain(float2 p)
            {
                float2 i = floor(p), f = p-i;
                f *= f*(3-2*f);
                return lerp(lerp(Hash(i),Hash(i+float2(1,0)),f.x),
                    lerp(Hash(i+float2(0,1)),Hash(i+1),f.x),f.y);
            }

            float4 Frag(Vertex v) : SV_Target
            {
                float2 p = v.sole;
                float2 q = p+v.shape.y*float2(37,59);
                float texel = _TreadWindow.y;
                float crumb = Grain(q*170)-.5, clod = Grain(q*52)-.5;

                // The outline of the last: heel, waist, ball and toe.
                float width = lerp(.068,.062,smoothstep(-.03,.05,p.y));
                width = lerp(width,.077,smoothstep(.05,.13,p.y));
                width = lerp(width,.064,smoothstep(.15,.215,p.y));
                float lean = .013*smoothstep(.02,.15,p.y);
                float past = max(max(0,p.y-.172),-.026-p.y);
                float edge = length(float2(p.x-lean,past))-width+.007*clod+.004*crumb;

                // Match the eleven pairs of angled rubber lugs in suit.py.
                float row = clamp(floor((p.y+.092)/.030),0,10);
                float2 last = row<1 ? float2(.069,-.003) : row<4 ? float2(.072,0) :
                    row<6 ? float2(.068,.004) : row<8 ? float2(.078,.010) :
                    row<9 ? float2(.078,.012) : float2(.067,.014);
                float2 b = float2(abs(p.x-last.y)-.452*last.x,p.y+.077-row*.030);
                b = float2(.98384*b.x+.17903*b.y,.98384*b.y-.17903*b.x);
                float2 d = abs(b)-float2(.425*last.x,.0105)+.0025;
                float lug = length(max(d,0))+min(max(d.x,d.y),0)-.0025+.0022*crumb;

                // Weight lands on the heel, rolls over the arch and leaves
                // from the ball and toe.
                float load = .72+.28*exp(-900*(p.y+.035)*(p.y+.035))
                    +.30*exp(-240*(p.y-.15)*(p.y-.15));
                float wall = max(.004,.8*texel);
                float inside = 1-smoothstep(-wall,wall*.75,edge);
                // Below zero it was a foot in a sock, which has no lugs.
                float tread = v.shape.y<0 ? .55 : 1-smoothstep(-max(.0016,.5*texel),max(.0024,.6*texel),lug);
                float floorY = -v.shape.x*(load*(.66+.34*tread)+.10*clod+.07*crumb);

                // Displaced soil stands around the edge, highest where the toe
                // pushes off, and breaks into crumbs as it falls away.
                float push = .55+.9*smoothstep(.05,.25,p.y)+.35*smoothstep(-.03,-.10,p.y);
                float out01 = max(0,edge)/.030;
                float bank = exp(-5.2*(out01-.30)*(out01-.30))*step(0,edge)*(1-smoothstep(1.1,1.9,out01));
                float rim = v.shape.x*.32*push*bank*saturate(.75+1.1*clod+.9*crumb);
                // Loose crumbs thrown a little farther.
                float spill = saturate(Hash(floor(q*120))-.965)*28*(1-smoothstep(.02,.075,edge))*step(0,edge);
                rim += v.shape.x*.16*spill;

                [branch] if (v.shape.z>0)
                {
                    // Dry grains cannot hold a wall. They run back into the hole
                    // at the angle of repose and blur the tread as it lifts.
                    float slump = Grain(q*17)-.5, run = edge+.010*slump;
                    float bowl = 1-smoothstep(-.060,.052,run);
                    float heel = .82+.30*exp(-420*(p.y+.03)*(p.y+.03))+.34*exp(-190*(p.y-.15)*(p.y-.15));
                    float sunk = -v.shape.x*bowl*(heel+.10*slump);
                    float lip = exp(-300*(run-.076)*(run-.076))*(.75+.7*slump)*push;
                    floorY = lerp(floorY,sunk,v.shape.z);
                    rim = lerp(rim,sunk+v.shape.x*.34*max(0,lip)*(1-bowl),v.shape.z);
                    inside = lerp(inside,bowl,v.shape.z);
                }

                float packed = inside*saturate(.45+.55*tread)*saturate(v.shape.x*60);
                // Stones carry the sole. It presses the grit between them.
                float stones = max(0,-v.shape.z);
                float seat = lerp(1,smoothstep(.30,.66,.65*Grain(q*31)+.35*Grain(q*13)),stones);
                floorY *= seat*(1+.35*stones);
                rim *= 1-.5*stones;
                // Dry sand stays as pale as it was.
                packed *= seat*(1-.6*stones-.75*max(0,v.shape.z));
                float loose = .18*saturate(bank)*saturate(v.shape.x*60);
                // The border of the card never reaches a visible contribution.
                float grown = 1+.45*max(0,v.shape.z);
                float2 card = min(p+float2(.17,.18)*grown,float2(.17,.33)*grown-p);
                float fade = smoothstep(0,.012,min(card.x,card.y));
                return float4(floorY*inside+rim*(1-inside)*fade,packed+loose*(1-inside)*fade,0,inside);
            }
            ENDHLSL
        }
    }
}

Shader "Heliopause/Heavy dent"
{
    // Draws what the feet and the ramp of a ship press into the ground, from
    // HeavyMarks.cs. The first pass writes the height map of BootTread, the
    // second the coarse map of TyreTread.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off

        HLSLINCLUDE
        #pragma target 4.5
        #pragma vertex Vert
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        struct Dent { float4 place, shape, front, back, bed, past, state; };
        StructuredBuffer<Dent> _Dents;
        float4 _DentWindow; // Clip units per metre, metres per texel, dent

        static const float Margin = .34;

        struct Vertex
        {
            float4 clip : SV_POSITION;
            float2 p : TEXCOORD0; // Metres right of and ahead of the middle
        };

        Vertex Vert(uint corner : SV_VertexID)
        {
            Dent d = _Dents[(uint)_DentWindow.z];
            float2 q = float2(corner==1 || corner==2 || corner==4, corner==2 || corner>=4);
            float2 low = -d.shape.xy+min(0,d.past.xy)-Margin, high = d.shape.xy+max(0,d.past.xy)+Margin;
            Vertex v;
            v.p = lerp(low,high,q);
            float2 at = d.place.xy+v.p.x*float2(d.place.w,-d.place.z)+v.p.y*d.place.zw;
            v.clip = float4(at*_DentWindow.x,.5,1);
            #if UNITY_UV_STARTS_AT_TOP
            v.clip.y = -v.clip.y;
            #endif
            return v;
        }

        // Metres outside the outline. Corners may be cut.
        float Outline(float2 p, float4 shape)
        {
            float2 q = abs(p)-shape.xy;
            float d = length(max(q,0))+min(max(q.x,q.y),0);
            return shape.z>0 ? max(d,(q.x+q.y+shape.z)*.70711) : d;
        }

        // Slide the outline back along its way to where this point was nearest.
        float2 Trail(float2 p, Dent d, out float back)
        {
            float2 past = p-clamp(p,-d.shape.xy,d.shape.xy);
            back = saturate(dot(past,d.past.xy)/max(1e-6,dot(d.past.xy,d.past.xy)));
            return p-d.past.xy*back;
        }

        // Depth of the underside here, four samples across and two along.
        float Pressed(float2 p, Dent d)
        {
            float t = saturate(.5+.5*p.x/d.shape.x)*3;
            int i = min(2,(int)t);
            float f = smoothstep(0,1,t-i);
            return lerp(lerp(d.back[i],d.back[i+1],f),lerp(d.front[i],d.front[i+1],f),saturate(.5+.5*p.y/d.shape.y));
        }
        ENDHLSL

        Pass
        {
            // The new dent replaces what lay under it. Its bank buries the edge
            // of an old one beside it, so marks add up as they do in earth.
            Blend One OneMinusSrcAlpha
            ColorMask RG
            HLSLPROGRAM
            #pragma fragment Frag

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

            // Separate round crumbs, one in some of the cells. Metres high.
            float Clods(float2 p, float cell, float share)
            {
                float2 q = p/cell, id = floor(q);
                float high = 0;
                [unroll] for (int j=-1; j<=1; ++j)
                [unroll] for (int i=-1; i<=1; ++i)
                {
                    float2 c = id+float2(i,j);
                    float k = Hash(c+3.1);
                    if (k>share) continue;
                    float r = lerp(.20,.46,Hash(c+17.7));
                    float2 away = (q-c-.25-.5*float2(Hash(c+7.3),Hash(c+29.9)))/r;
                    high = max(high,r*.50*saturate(1.15-1.15*dot(away,away)));
                }
                return high*cell;
            }

            float4 Frag(Vertex v) : SV_Target
            {
                Dent d = _Dents[(uint)_DentWindow.z];
                float texel = _DentWindow.y, crisp = d.bed.x, stones = d.bed.y, loose = 1-crisp;
                float life = d.past.w, shock = d.past.z, lifted = d.state.y;
                float back;
                float2 p = Trail(v.p,d,back), q = v.p+37*d.shape.w;
                float lump = Grain(q*9)-.5, clod = Grain(q*31+9)-.5, crumb = Grain(q*110)-.5;

                // The underside is flat and rigid, the ground is not.
                float press = Pressed(clamp(p,-d.shape.xy,d.shape.xy),d)*(1-.18*back);
                float deep = max(0,press)*life;
                float edge = Outline(p,d.shape);

                [branch] if (d.bed.w>.5)
                {
                    // A ledge only loses its skin along the line that touched,
                    // and the chips stay lying in front of it. Less than no
                    // packing is stone ground to pale dust.
                    float2 along = d.state.x>.5 ? p.yx : p;
                    float streak = smoothstep(.62,.80,Grain(float2(along.y*150,along.x*9)+q.yx*.7))*smoothstep(.35,.6,Grain(q*13));
                    float touch = smoothstep(.004*Grain(q*7),.010,press)*(1-smoothstep(-.004,.004,edge));
                    touch *= d.state.x>.5 ? smoothstep(-.055,-.01,p.y-d.shape.y) : smoothstep(-.09,-.01,edge);
                    float scuff = touch*life*(.35*Grain(q*70)+streak);
                    float chips = Clods(q,.015,.16*life*smoothstep(-.02,0,edge)*(1-smoothstep(.01,.08,edge))*smoothstep(-.03,.01,press+.03*step(0,edge)));
                    return float4(chips-.0042*scuff,-touch*life*(.5+.5*saturate(1.6*scuff)),0,touch*life);
                }

                // Under load the ground lies tight against the metal. When it
                // lifts, dry grains run back in and clay keeps the wall.
                float slump = lifted*loose*(.012+1.1*deep);
                float ragged = (.004+.010*loose)*lump+.004*clod+.002*crumb;
                float inner = max(.005+.10*deep+slump,1.1*texel), outer = max(.004+.35*slump,.7*texel);
                float inside = 1-smoothstep(-inner,outer,edge+ragged*(.3+.7*lifted));
                inside *= smoothstep(-.0005,.004,press);

                float worn = 1+.05*lump*(.4+loose)+.06*clod+.05*crumb*(1-.5*crisp);
                // Landing hard drives the rim of the sole in ahead of its middle.
                worn += shock*(.22*exp(-900*(edge+.03)*(edge+.03))-.06);
                float bed = deep*worn;
                // Stones hold the plate up between the hollows it fills.
                float cobble = Grain(q*31+4)*.65+Grain(q*13)*.35;
                float seat = smoothstep(.28,.62,cobble);
                bed *= lerp(1,1.3*seat,stones);

                // What went down there comes up here. More of it ahead of a lip
                // and on the side the part slid to.
                float2 away = normalize(p-clamp(p,-d.shape.xy+.02,d.shape.xy-.02)+1e-5);
                float push = 1+.7*shock+1.2*saturate(-dot(away,d.past.xy)*14);
                push *= d.state.x>.5 ? .85+.45*saturate(away.y) : 1;
                float reach = .030+(.75+.7*loose)*deep;
                float o = max(0,edge)/reach;
                float bank = exp(-2.6*(o-.34)*(o-.34))*(1-smoothstep(1.2,2.1,o));
                // Firm earth breaks into plates as it is heaved up.
                float crack = 1-smoothstep(.02,.10,abs(Grain(q*float2(13,11)+5)-.5));
                float heave = max(0,.80+.95*lump+1.0*clod+.55*crumb-.75*crack*crisp*(1-stones));
                float rim = deep*.40*push*bank*heave*(1-.4*stones);
                float ring = step(0,edge)*(1-smoothstep(.4,1,edge/(.05+3.2*deep)));
                float share = saturate(40*deep)*ring*(1-.4*loose);
                float spill = Clods(q,.017,.42*share)+Clods(q+5.3,.038,.30*share*(.4+.6*crisp+stones))*.9;
                spill *= smoothstep(0,.012,deep);

                // Nothing stands higher than the terrain shader looks.
                rim = min(.022,rim/(1+14*rim));
                float dark = d.bed.z*life*smoothstep(0,.006,deep);
                float packed = dark*lerp(.14*bank,saturate(.78+.5*clod+.3*crumb)*lerp(1,seat,.8*stones),inside);
                float cover = max(inside,saturate(1.2*bank)*saturate(60*deep))*saturate(6*life);
                float2 rest = Margin-max(0,abs(p)-d.shape.xy);
                cover *= smoothstep(0,.02,min(rest.x,rest.y));
                float height = lerp(rim,-bed,inside);
                return float4(height*cover+min(.026-rim*cover,spill)*(1-inside),packed*cover,0,cover);
            }
            ENDHLSL
        }

        Pass
        {
            // Ten times the height, dark packing, coverage. FloraTread lays the plants.
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma fragment Frag

            float4 Frag(Vertex v) : SV_Target
            {
                Dent d = _Dents[(uint)_DentWindow.z];
                float back, texel = _DentWindow.y;
                float2 p = Trail(v.p,d,back);
                float edge = Outline(p,d.shape), life = d.past.w;
                float deep = max(0,Pressed(clamp(p,-d.shape.xy,d.shape.xy),d))*life;
                float inside = smoothstep(.6*texel,-.6*texel,edge)*smoothstep(0,.004,deep);
                float bank = saturate(1-abs(edge-.04)/texel)*(1-inside);
                float height = -.9*deep*inside+.22*deep*bank;
                float cover = max(inside,.7*bank*smoothstep(0,.004,deep))*saturate(6*life);
                return float4(float2(10*height,.8*d.bed.z*life*inside)*cover,0,cover);
            }
            ENDHLSL
        }
    }
}

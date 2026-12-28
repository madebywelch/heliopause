Shader "Heliopause/Tyre tread"
{
    // Draws ribbons of rolled ground from WheelRuts.cs. The first pass writes
    // the same height map as BootTread, the second a coarse map for distance.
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

        struct Joint { float4 place, press, slip; float3 wear; };
        StructuredBuffer<Joint> _Ruts;
        float4 _RutWindow; // Clip units per metre, metres per texel, first joint, erosion clock
        float4 _RutOrigin; // Block from the centre of the map, share left of the oldest blocks

        struct Vertex
        {
            float4 clip : SV_POSITION;
            float2 path : TEXCOORD0;  // Metres right of the wheel's centre, metres rolled
            float4 press : TEXCOORD1; // Depth, crispness, stones, half width
            float4 slip : TEXCOORD2;  // Scrub to the right, smear, dark packing, presence
            float life : TEXCOORD3;   // Share not yet eroded
        };

        Vertex Vert(uint corner : SV_VertexID, uint id : SV_InstanceID)
        {
            uint index = id+(uint)_RutWindow.z;
            Joint b = _Ruts[index];
            uint link = (uint)(b.wear.y+.5);
            Vertex v = (Vertex)0;
            v.clip = float4(2,2,2,1);
            if (link==0) return v;
            Joint a = _Ruts[index-link];
            bool right = corner==1 || corner==2 || corner==4, head = corner==2 || corner>=4;
            Joint j = a;
            if (head) j = b;
            // Room for the bank of displaced soil beside the tread.
            float width = j.press.w+max(.13,3*_RutWindow.y);
            v.path = float2(right ? width : -width,b.place.w-(head ? 0 : length(b.place.xy-a.place.xy)*b.wear.z));
            float2 p = _RutOrigin.xy+j.place.xy+v.path.x*float2(cos(j.place.z),-sin(j.place.z));
            v.clip = float4(p*_RutWindow.x,.5,1);
            #if UNITY_UV_STARTS_AT_TOP
            v.clip.y = -v.clip.y;
            #endif
            v.press = j.press;
            v.slip = j.slip;
            v.life = saturate(1-_RutWindow.w+j.wear.x)*_RutOrigin.z;
            return v;
        }
        ENDHLSL

        Pass
        {
            // A new pass of the tyre replaces what it covers, and its bank
            // buries the old one, so backing up a track does not double it.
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

            // One slanted block, repeated once per pitch. Across and along in
            // metres, its inner and outer edge, the centre line at each and
            // half its length at each.
            float Block(float2 p, float2 edges, float2 middle, float2 extent)
            {
                const float pitch = .05969026;
                float t = saturate((p.x-edges.x)/(edges.y-edges.x));
                float d = p.y-lerp(middle.x,middle.y,t);
                d -= pitch*round(d/pitch);
                return max(max(edges.x-p.x,p.x-edges.y),abs(d)-lerp(extent.x,extent.y,t));
            }

            // The six blocks that lug() cuts per side and pitch in trike.py.
            // Negative under rubber.
            float Tread(float2 p, float h)
            {
                // A robot's belt leaves one bar across for each shoe. RobotModel.Bars is its half width.
                if(abs(h-.0925)<.0015)
                {
                    const float shoe = .05969026;
                    return max(abs(p.x)-h,abs(p.y-shoe*round(p.y/shoe))-.012);
                }
                p.y += p.x<0 ? .029845 : 0;
                p.x = abs(p.x);
                float a = .34*h, b = .42*h, d = .73*h, e = .78*h;
                float s = Block(p,float2(.0025,a),float2(-.0025,.0075),.0125);
                s = min(s,Block(p,float2(.004,a-.004),float2(.0235,.0325),.0065));
                s = min(s,Block(p,float2(b,d),float2(-.0125,-.0045),.0075));
                s = min(s,Block(p,float2(b,d),float2(.004,.012),.007));
                s = min(s,Block(p,float2(e,h+.0005),float2(-.0155,-.014),float2(.0125,.011)));
                return min(s,Block(p,float2(e+.003,h-.0015),float2(.013,.015),.007));
            }

            float4 Frag(Vertex v) : SV_Target
            {
                float x = v.path.x, texel = _RutWindow.y;
                float2 q = v.path+3.7;
                float crisp = v.press.y, stones = v.press.z, smear = v.slip.y, loose = 1-crisp;
                float life = smoothstep(0,1,v.life*1.6);
                float depth = v.press.x*life;
                float tyre = v.press.w*(1+.10*smear);
                float lump = Grain(q*19)-.5, clod = Grain(q*47+9)-.5, crumb = Grain(q*150)-.5;

                // Clay keeps the cut of the sidewall. Dry grains run back in
                // until the slope is as steep as they can stand.
                float edge = abs(x)-tyre+(.006+.010*loose)*lump+.006*clod+.003*crumb;
                float run = max(lerp(.007,.012+1.5*depth,loose),.9*texel);
                float inside = 1-smoothstep(-run,.30*run,edge);

                // The round shoulder of the tyre carries less than its crown.
                float across = min(1,abs(x)/tyre);
                float block = 1-smoothstep(-max(.0012,.45*texel),max(.0022,.55*texel),Tread(v.path,v.press.w)+.0014*crumb);
                float relief = min(.24*depth+.0025,.0095)*crisp*(1-.85*smear)*smoothstep(.002,.008,depth);
                float bed = depth*(1-.12*across*across*across+.16*lump*(.4+loose)+.09*clod+.05*crumb)-relief*(1-block);
                // A locked or spinning tyre drags furrows through its own tread.
                bed += depth*smear*.42*(Grain(float2(x*85,q.y*2.6))-.5);
                // Stones hold the tyre up, so it only presses in between them.
                float cobble = Grain(q*31+4)*.65+Grain(q*13)*.35;
                float seat = smoothstep(.30,.66,cobble);
                bed *= lerp(1,1.35*seat,stones);

                // Displaced soil piles up beside the tread, more on the side
                // the tyre was sliding towards, and crumbles as it falls away.
                float push = max(.15,1+1.1*v.slip.x*sign(x))*(1+.35*smear);
                float outer = max(0,edge)/lerp(.026,.044,loose);
                float bank = exp(-3.6*(outer-.42)*(outer-.42))*(1-smoothstep(1.3,2.2,outer));
                float rim = depth*.42*push*bank*max(0,.80+1.0*lump+1.3*clod*crisp+.8*crumb)*(1-.45*stones);
                float spill = saturate(Hash(floor(q*105))-.955)*22*(1-smoothstep(.015,.07,edge))*step(0,edge);
                rim += depth*.18*spill*(1-stones);

                // No bank stands higher than the shader looks for one.
                rim = min(.0195,rim/(1+22*rim));
                float height = lerp(rim,-min(.056,bed),inside);
                float dark = v.slip.z*life;
                float packed = dark*lerp(.16*bank,saturate(.60+.40*block+.5*smear)*lerp(1,seat,stones),inside);
                // Turned out soil lies on top of any older track beside it.
                float cover = max(inside,saturate(1.15*bank))*v.slip.w*saturate(6*life);
                float card = v.press.w+max(.13,3*texel)-abs(x);
                cover *= smoothstep(0,.012,card);
                return float4(height,packed,0,1)*cover;
            }
            ENDHLSL
        }

        Pass
        {
            // Ten times the height, dark packing, plants laid flat, coverage.
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma fragment Frag

            float4 Frag(Vertex v) : SV_Target
            {
                float texel = _RutWindow.y, tyre = v.press.w;
                float life = smoothstep(0,1,v.life*1.6), depth = v.press.x*life;
                float edge = abs(v.path.x)-tyre;
                // Conserve the volume of a rut that is only two texels wide.
                float inside = smoothstep(.6*texel,-.6*texel,edge);
                float bank = saturate(1-abs(edge-.03)/texel)*(1-inside);
                float height = -.85*depth*inside+.18*depth*bank*max(.2,1+v.slip.x*sign(v.path.x));
                float cover = max(inside,.7*bank)*v.slip.w*saturate(6*life);
                // Blades rooted a hand away are dragged down with the rest.
                float flat = smoothstep(.11,-.01,edge)*v.slip.w*saturate(6*life);
                return float4(float2(10*height,v.slip.z*life*inside)*cover,flat,cover);
            }
            ENDHLSL
        }
    }
}

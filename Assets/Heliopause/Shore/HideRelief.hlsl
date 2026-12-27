#ifndef HELIOPAUSE_HIDE_RELIEF
#define HELIOPAUSE_HIDE_RELIEF

// Bakes the tileable skin textures once at load. Red and green are the slope
// in metres per metre over -2 to 2, blue the height from 0 to 1 and alpha a
// random value for each hair or scale.
static const float HideTile = .36;
float _Layer;

float3 HideHash(float2 cell, float2 period, float salt)
{
    cell -= period*floor(cell/period);
    float3 h = frac(float3(cell.xyx+salt)*float3(.1031,.1030,.0973));
    h += dot(h,h.yzx+33.33);
    return frac((h.xxy+h.yzz)*h.zyx);
}

// Overlapping guard hairs. Each rises from its root and lies over the next.
void Strands(float2 uv, float2 count, float salt, inout float height, inout float id)
{
    float2 p = uv*count, cell = floor(p);
    [loop] for (int x=-2; x<=0; ++x)
    [loop] for (int y=-2; y<=2; ++y)
    {
        float2 c = cell+float2(x,y);
        float3 h = HideHash(c,count,salt);
        float s = (p.x-c.x-h.x)/lerp(1.1,1.9,h.z);
        if (s<=0 || s>=1) continue;
        float across = p.y-c.y-h.y-(h.z-.5)*2.6*s*s;
        float width = .95*(1-.75*s*s)*smoothstep(0,.12,s);
        float profile = across/max(.01,width), crown = 1-profile*profile;
        float top = crown*(.34+.66*s)*(.62+.38*h.y);
        if (crown>0 && top>height) { height = top; id = h.x; }
    }
}

float2 HideCells(float2 uv, float2 count, float salt, float jitter, out float2 offset, out float id)
{
    float2 p = uv*count, cell = floor(p);
    float first = 9, second = 9;
    offset = 0; id = 0;
    [loop] for (int x=-2; x<=2; ++x)
    [loop] for (int y=-2; y<=2; ++y)
    {
        float2 c = cell+float2(x,y);
        float3 h = HideHash(c,count,salt);
        // Staggered rows pack like tiles, with no visible lattice.
        float2 site = c+.5+jitter*(h.xy-.5);
        site.x += .5*(c.y-2*floor(c.y*.5))-.25;
        float2 d = p-site;
        float r = dot(d,d);
        if (r<first) { second = first; first = r; offset = d; id = h.z; }
        else if (r<second) second = r;
    }
    return sqrt(float2(first,second));
}

float HideHeight(float2 uv, float layer, out float id)
{
    float height = 0;
    float2 offset;
    id = .5;
    if (layer<.5)
    {
        Strands(uv,float2(15,220),3,height,id);
        Strands(uv,float2(12,165),17,height,id);
        Strands(uv,float2(19,300),41,height,id);
        return height;
    }
    float2 warp = .0045*float2(sin(6.2831853*(3*uv.y+2*uv.x)),sin(6.2831853*(4*uv.x-uv.y)));
    if (layer<1.5)
    {
        // Domed scales tilted so that each overlaps the one behind it.
        float2 f = HideCells(uv+warp,float2(30,36),5,.62,offset,id);
        float grout = saturate((f.y-f.x)/.34);
        float fine;
        float2 pebble = HideCells(uv,float2(170,180),11,.8,offset,fine);
        float dome = pow(grout,.5);
        return dome*(.76+.10*saturate(1-pebble.x))+.14*grout*saturate(.5+offset.x);
    }
    float a, b, c;
    float2 broad = HideCells(uv+2*warp,float2(20,24),23,.95,offset,a);
    float2 mid = HideCells(uv-warp,float2(52,60),29,.95,offset,b);
    float2 small = HideCells(uv,float2(136,150),31,.9,offset,c);
    id = b;
    return .46*sqrt(saturate((broad.y-broad.x)/.30))+.34*sqrt(saturate((mid.y-mid.x)/.36))
        +.20*sqrt(saturate((small.y-small.x)/.45));
}

struct ReliefPixel { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; };

ReliefPixel ReliefVert(uint id : SV_VertexID)
{
    ReliefPixel o;
    o.uv = float2((id<<1)&2,id&2);
    o.clip = float4(o.uv*2-1,UNITY_NEAR_CLIP_VALUE,1);
    return o;
}

float4 ReliefFrag(ReliefPixel i) : SV_Target
{
    const float texel = 1./1024;
    float depth = _Layer<.5 ? .00042 : _Layer<1.5 ? .0011 : .00075;
    float id, unused;
    float h = HideHeight(i.uv,_Layer,id);
    float2 slope = float2(HideHeight(i.uv+float2(texel,0),_Layer,unused)-HideHeight(i.uv-float2(texel,0),_Layer,unused),
        HideHeight(i.uv+float2(0,texel),_Layer,unused)-HideHeight(i.uv-float2(0,texel),_Layer,unused));
    return float4(.5+.25*clamp(slope*depth/(2*texel*HideTile),-2,2),h,id);
}
#endif

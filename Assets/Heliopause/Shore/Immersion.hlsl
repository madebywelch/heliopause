#ifndef HELIOPAUSE_IMMERSION
#define HELIOPAUSE_IMMERSION
#include "../Shaders/MarineSky.hlsl"
#include "WaterContact.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

float4 _DiveOptics; // Entrained air, surface transmission, exterior observer
float4 _SeaMinerals;

// The shell stays at the origin. Rotate the bubble plumes into the tangent
// frame so they rise towards the waves even when the hull rolls or tumbles.
float3 SeaAxis(float3 p)
{
    float3 q=_FlightRotation.xyz;
    return p+2*cross(q,cross(q,p)+_FlightRotation.w*p);
}

float GasCell(float2 p,float time)
{
    float3 h=frac(floor(p).xyx*float3(.1031,.1030,.0973));
    h+=dot(h,h.yzx+33.33);
    h=frac((h.xxy+h.yzz)*h.zyx);
    float2 d=frac(p)-(.2+.6*h.xy);
    d.x+=.054*sin(time*3+h.x*26);
    d.y*=.89;
    float size=.021+.091*h.z*h.z;
    float aa=max(.001,.37*max(length(ddx(p)),length(ddy(p))));
    float edge=length(d)-size;
    float arc=1-smoothstep(.10*size,.36*size+aa,abs(edge));
    float glint=1-smoothstep(.24*size,.52*size+aa,length(d+size*float2(.31,-.51)));
    return (arc*(.29-.21*d.y/size)+glint)*saturate(size/aa)*smoothstep(.33,.84,h.z);
}

// Two drifting layers sampled on concentric shells. Blend upright
// projections to keep bubbles round across the edges of curved panes.
float BubbleField(float3 eye,float3 ray,float radius,float scale,float time,float speed)
{
    float3 p=(eye+radius*ray)*scale;
    p.y-=speed*time;
    p.xz+=float2(.52,-.36)*time;
    float2 weight=smoothstep(.24,.86,abs(ray.zx));
    float front=GasCell(p.xy,time);
    float side=GasCell(p.zy+.64,time+3);
    return dot(float2(front,side),weight)/max(.42,weight.x+weight.y);
}

float3 ImmersionLight(float3 scene,float3 origin,float3 direction,float reach,float depth,float wake)
{
    float3 ray=SeaAxis(direction);
    float3 p=SeaAxis(origin);
    float time=_AirMass.z;
    float3 cloud=p+ray*min(reach*.56,4.8);
    cloud.xz+=_WaveOffset.xy;
    cloud.y-=time*.65;
    float3 sheet=SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,cloud/float3(10,15,10),0).rgb;
    float air=saturate(_DiveOptics.x*(.3+1.2*sheet.g)+wake*exp(-depth*.85));
    float3 pigment=_SeaMinerals.w>0?_SeaMinerals.rgb:float3(1,1,1);
    float sun=saturate(_LocalSun.z*_LocalSun.y)*(1-.72*_LocalSun.w);
    float day=smoothstep(-.14,.25,_LocalSun.x);
    float sky=.085+day*(.26+.81*sun)+.64*_SheetFlash;
    float up=saturate(.49+.51*ray.y);
    float glimmer=pow(saturate(dot(ray,_SunObserver.xyz)),17)*sun*day;
    float canopy=smoothstep(.54,.81,ray.y+(.5-sheet.r)*.1);
    float3 diffuse=float3(.009,.098,.145)*pigment*(.31+1.39*up*up);
    float3 beams=float3(.13,.32,.36)*(.45*canopy+glimmer)*(.76+.77*sheet.b);
    float3 haze=(diffuse+beams)*sky*exp(-.049*depth);
    float gasLight=sky*exp(-.033*depth);
    haze+=float3(.061,.108,.113)*gasLight*air;
    // The path starts at the wet glass, excluding the dry space from eye
    // to window. In exterior view the path starts at the submerged camera.
    float3 extinction=float3(.154,.063,.039)+.041*air;
    float3 through=exp(-min(reach,180)*extinction);
    float3 color=lerp(haze,scene,through);
    float3 eye=SeaAxis(_WorldSpaceCameraPos);
    // Near the hull much of the air is entrained in the moving water.
    // Farther out it rises freely, leaving the diving ship behind.
    float drift=smoothstep(3,22,length(eye.xz));
    eye.y+=_SeaGrid.w*lerp(.16,.64,drift);
    float foam=BubbleField(eye,ray,2.3,6.2,time,5.7);
    foam+=.55*BubbleField(eye,ray,4.7,8.8,time,10.1);
    float cluster=smoothstep(.13,.64,sheet.r+.24*sheet.g);
    return color+float3(.57,.87,.95)*foam*gasLight*(.018+.42*air*(1-.51*drift))*cluster*saturate(reach*2);
}
#endif

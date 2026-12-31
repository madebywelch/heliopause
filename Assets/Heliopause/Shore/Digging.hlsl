#ifndef HELIOPAUSE_DIGGING
#define HELIOPAUSE_DIGGING

// The stroke that a pilot has in hand, from GroundStream and GroundTool, in the
// scene. The mesh of dug ground changes some ten times a second. In between its
// face runs from where it was to where it is, so that it sinks and rises evenly.
float4 _DigHead;    // Where the stroke has got to, and its half width
float4 _DigStep;    // Way back to where it was, shrinking to nought
float4 _DigKind;    // One for a fill, form
float4 _DigMark;    // Where the brush lies, and its half width
float4 _DigMarkUp;  // Away from the planet, negative hit distance for brush, 1 passage, 2 level
float4 _DigMarkWay; // Ahead along a passage, or out of the plane. w is the projection distance on rock or negative stroke length
float4 _DigMarkTint;

float3 DigStep(float3 world)
{
    [branch] if (_DigStep.w<=0) return 0;
    float3 q = world-_DigHead.xyz, up = _DigMarkUp.xyz;
    float reach = _DigHead.w, high = dot(q,up);
    float3 flat = q-up*high;
    float aside = length(flat), share;
    if (_DigKind.x>.5 && _DigKind.y<1.5)
    {
        float fall = .7*(_DigKind.y>.5 ? max(0,aside-reach) : sqrt(aside*aside+reach*reach)-reach);
        share = (1-smoothstep(.10,.24,abs(high+fall)))*(1-smoothstep(reach,2.4*reach+.6,aside));
        return up*(dot(_DigStep.xyz,up)*share);
    }
    if (_DigKind.y>1.5 && _DigKind.x<.5)
    {
        share = (1-smoothstep(.05,.16,abs(high)))*(1-smoothstep(reach-.1,reach+.05,aside));
        return up*(dot(_DigStep.xyz,up)*share);
    }
    // A round front, or the round end of a passage.
    bool passage = _DigKind.y>.5 && _DigKind.x<.5;
    float3 way = passage ? flat : q;
    float ahead = dot(way,-_DigStep.xyz)/max(1e-4,length(way)*length(_DigStep.xyz));
    if (_DigKind.x>.5) ahead = abs(ahead);
    share = (1-smoothstep(.05,.18,abs(length(way)-reach)))*smoothstep(0,.35,ahead);
    if (passage) share *= smoothstep(-.02,.10,high)*(1-smoothstep(2.4*reach,2.6*reach,high));
    return _DigStep.xyz*share;
}

// The light of the tool on the ground: the edge of what will go or come, and a
// breath of it within.
float3 DigLight(float3 lit, float3 world, float dist)
{
    [branch] if (_DigMarkTint.a<=0 || dist>14) return lit;
    float3 q = world-_DigMark.xyz, up = _DigMarkUp.xyz;
    float reach = _DigMark.w, high = dot(q,up), edge, inside = 1;
    float3 tint = _DigMarkTint.rgb;
    float guide = 0;
    if (_DigMarkUp.w>1.5)
    {
        edge = length(q-up*high)-reach;
        // Warm where ground will go, cool where it will come.
        float over = dot(q,_DigMarkWay.xyz);
        tint = lerp(tint,over>0 ? float3(1,.62,.25) : float3(.30,.72,1),smoothstep(.02,.10,abs(over)));
        inside = .35+1.3*smoothstep(.02,.10,abs(over));
    }
    else if (_DigMarkUp.w>.5)
    {
        float3 flat = q-up*high;
        float along = dot(flat,_DigMarkWay.xyz), aside = length(flat-_DigMarkWay.xyz*along);
        edge = max(high>1.5*reach ? length(float2(aside,high-1.5*reach))-reach : aside-reach,.02-high);
        if (along<_DigMarkWay.w) return lit;
    }
    else if (_DigMarkWay.w>0)
    {
        // Project the visible face onto the plane through the contact. Adjacent
        // blocks meet at the same point on the rim even at different depths.
        float depth = _DigMarkWay.w, along = dot(q,_DigMarkWay.xyz);
        edge = length(q-along*_DigMarkWay.xyz)*depth/max(.001,depth+along)-reach;
    }
    else if (_DigMarkWay.w<0)
    {
        // The footprint is the intersection with the actual swept ball.
        float3 axis = _DigMarkWay.xyz;
        float lead = -_DigMarkWay.w, along = dot(q,axis);
        edge = length(q-axis*clamp(along,0,lead))-reach;

        // The cut itself is end-on. Draw its side view from the left rim
        // at a fixed angular scale, with local level and metre marks.
        float eye = -_DigMarkUp.w;
        float2 p = mul((float3x3)UNITY_MATRIX_V,q).xy/max(.01,eye+along);
        p.x += clamp(reach/max(.01,eye),.14,.32);
        p *= 20;
        if (max(abs(p.x),abs(p.y))<2.3)
        {
            float rise = clamp(dot(axis,up),-1,1);
            float2 slope = float2(sqrt(saturate(1-rise*rise)),rise);
            float depth = reach+lead;
            float run = dot(p,slope);
            float stroke = length(p-slope*clamp(run,0,depth));
            float ends = min(length(p),length(p-slope*depth));
            float tick = clamp(round(run),1,2);
            float across = dot(p,float2(-slope.y,slope.x));
            float mark = tick<=depth ? max(abs(run-tick),abs(across)-.09) : 1;
            float level = max(abs(p.y),abs(p.x-.9)-1.2);
            guide = .36*(1-smoothstep(.018,.043,level))
                  + 1-smoothstep(.025,.055,min(min(stroke,ends-.05),mark));
        }
    }
    else edge = length(q)-reach;
    float thin = .009+.0011*dist;
    float rim = 1-smoothstep(thin,2.2*thin,abs(edge));
    float glow = edge<0 ? .10*inside*(.35+.65*exp(edge*7/max(.3,reach))) : .10*exp(-edge*26);
    float bright = dot(lit,float3(.25,.6,.15));
    return lit+tint*((bright*1.7+.035)*(rim+glow+guide)*_DigMarkTint.a);
}
#endif

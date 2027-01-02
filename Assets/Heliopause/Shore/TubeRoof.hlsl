float4 _TubeOpening;
float _TubeThickness;
float4 _TubeMouth; // Relative to the opening

// Ray from the hall through both ends of the broken roof. Match LavaTube.Shaft.
float ThroughRoof(float3 q, float3 ray)
{
    float2 slope = ray.xz/max(.04,ray.y);
    float2 lower = q.xz-q.y*slope;
    float2 upper = lower+_TubeThickness*slope;
    // Shaft flares below the surface. At vault height its extra radius
    // is 1.1 * smoothstep(1.5,-1.2,0). The outer rim stays narrow.
    float edge = max(length(lower*float2(1,.86))-.642,length(upper*float2(1,.86)));
    return smoothstep(.04,.18,ray.y)*(1-smoothstep(_TubeOpening.w-.35,_TubeOpening.w+.15,edge));
}

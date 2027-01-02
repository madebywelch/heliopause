// Shared by the walk-around survey and the orthographic view on the helm.
half4 SurveyGlass(float3 p,float3 normal,float3 view,float stations,float shell,float damage,float fault)
{
    float grazing=1-abs(dot(normal,view));
    float rim=grazing*grazing*grazing;
    // Take sections of the current skin, including its crushed regions.
    // Use the screen derivatives to keep distant contours readable.
    float station=p.z*max(stations,.5);
    float dx=max(.001,fwidth(station));
    float rib=1-smoothstep(.008,.008+dx,abs(frac(station+.5)-.5));
    rib*=1-smoothstep(.12,.5,dx);
    float keel=1-smoothstep(.012,.012+fwidth(p.x),abs(p.x));
    float cut=max(keel,rib)*shell;
    float surface=abs(dot(normal,float3(.36,.8,.48)));
    half3 tone=lerp(half3(.024,.13,.18),half3(.12,.46,.54),surface);
    tone=lerp(tone,half3(.44,1.10,1.24),saturate(rim+cut));
    half opacity=lerp(.067,.062,shell)+rim*.37+cut*.49;
    half3 heat=lerp(half3(1.45,.49,.035),half3(1.96,.061,.012),smoothstep(.02,.48,fault));
    return half4(lerp(tone,heat,smoothstep(0,.74,damage)),max(opacity,.92*damage));
}

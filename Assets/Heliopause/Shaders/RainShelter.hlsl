#ifndef HELIOPAUSE_RAIN_SHELTER
#define HELIOPAUSE_RAIN_SHELTER

// Rows give the place across the rain and the distance along it, all from
// zero to one over the ship. The last element is zero without a picture.
float4x4 _RainToShelter;
TEXTURE2D(_RainShelter);

// One where the ship has already caught the rain that would fall here.
float Sheltered(float3 p)
{
    if (_RainToShelter._44 < .5) return 0;
    float3 q = mul(_RainToShelter,float4(p,1)).xyz;
    if (any(abs(q.xy-.5) >= .5)) return 0;
    float2 size;
    _RainShelter.GetDimensions(size.x,size.y);
    return q.z > LOAD_TEXTURE2D(_RainShelter,int2(q.xy*size)).r + .0005;
}
#endif

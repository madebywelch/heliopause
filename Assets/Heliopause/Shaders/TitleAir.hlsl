#ifndef HELIOPAUSE_TITLE_AIR
#define HELIOPAUSE_TITLE_AIR
// The air of the world behind the title. The picture and the table of its light
// loss, which TitleMaps draws, read the same numbers. Lengths are planet radii.
static const float Km=1/1700.0, Lid=78*Km;
static const float HR=5.5*Km, HM=2.4*Km;
static const float3 Rayleigh=float3(.058,.135,.331)/HR, Haze=float3(.060,.066,.074)/HM;
// The difference of two falling layers leaves one high shelf.
static const float OA=12*Km, OB=10*Km;
static const float3 Ozone=float3(.040,.047,.0025)/(OA-OB);
// The table runs over the root of the height and the sine of the star's elevation.
static const float2 LossSpan=float2(-.42,.36);
static const float Disc=.00967;
#endif

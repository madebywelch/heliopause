Shader "Heliopause/Flora"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off

        HLSLINCLUDE
        #define FOG_EXP2 1 // Weather.cs never switches the fog off, so no variant without it
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "MarineSky.hlsl"
        #include "../Shore/ShipVolume.hlsl"
        #include "HomeCover.hlsl"
        #include "../Shore/Digging.hlsl"
        float4 _TrunkWind, _BoughWind, _FloraDrift;
        float4 _FloraWind, _FloraUp, _FloraEast, _FloraNorth;
        float4 _JetMouth8[8], _JetDirection8[8];
        float _RainAmount;
        float4 _FloraLeeMap; // ring position of the ship, rings per metre
        TEXTURE2D(_FloraLee);

        UNITY_INSTANCING_BUFFER_START(PlantDraw)
            UNITY_DEFINE_INSTANCED_PROP(float4, _PlantCoverage)
            UNITY_DEFINE_INSTANCED_PROP(float4, _PlantLife) // age, mutation, remaining biomass, growth
        UNITY_INSTANCING_BUFFER_END(PlantDraw)
        float4 _PlantGrazers[72]; // Eight detailed poses, centre/forward/up and six feet.

        struct Bud
        {
            float3 pos : POSITION;
            float3 normal : NORMAL;
            half4 color : COLOR;
            float4 blade : TEXCOORD0; // midrib distance, length, tip flex, species range
            float4 joint : TEXCOORD1; // parent weight, fork weight, branch phase, species
            float4 tissue : TEXCOORD2; // displacement from midrib, tip lever in metres
            float4 crown : TEXCOORD3; // shelter, outward normal xz, leaflet pairs + blade identity
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        // A smooth limit keeps the shoot responsive to gusts even in a gale.
        float3 Deflection(float3 wind)
        {
            return wind * rsqrt(1+dot(wind,wind));
        }

        float3 BentNormal(float3 n, float3 tilt)
        {
            float3 up = _FloraUp.xyz;
            n = TransformObjectToWorldNormal(n);
            return SafeNormalize(n+tilt*dot(n,up)-up*dot(n,tilt));
        }

        // CloudVolume stores independent pressure samples in R and A. Ease
        // between voxel centres to avoid a sudden change in bending speed.
        float2 Pressure(float2 uv)
        {
            const float cells = 48;
            float2 grid = uv*cells;
            float2 eased = floor(grid)+smoothstep(0,1,frac(grid));
            return SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,
                float3(eased+.5,.5)/cells,0).ra - .5;
        }

        float4 _FloraContact, _FloraWalker, _FloraRamp, _FloraHinge;
        float4 _FloraSpoil, _SpoilSpan, _SpoilHalf[8];
        float4x4 _ToSpoil[8];
        float4 _FloraTrike;
        float4x4 _FloraToTrike;
        float4 _FloraPrints[8], _FloraSupports[8], _FloraRampAxis;
        float4 _FloraFlights[4];
        float4 _PilePatch, _PileSpan, _PileFeet[32];
        float4 _OilSeep;

        float OilDamage(float3 root, float hue)
        {
            float2 at = float2(dot(root,_FloraEast.xyz),dot(root,_FloraNorth.xyz));
            // The same two stable bands that vary leaf colour break up the
            // fringe by up to 32 cm without another noise sample.
            return saturate((5.95-length(at-_OilSeep.xy)+1.8*hue)*.4);
        }
        float4 _FloraSoleL, _FloraSoleR, _FloraKneeL, _FloraKneeR;
        float4 _FloraSweepL, _FloraSweepR, _FloraToeL, _FloraToeR;
        float4 _FloraAxes[8], _FloraTrail, _FloraSpan;
        float4 _FloraCrew, _CrewWalkers[18], _CrewShips[3], _CrewAccess[6], _CrewSupports[24], _CrewBikes[3], _CrewScale;
        float4x4 _CrewHullFrames[3], _CrewBikeFrames[3];
        TEXTURE2D(_CrewShell);

        // The ship stays at the render origin. This section follows the
        // pressure hull, low side strakes, nozzles and aft shoulders in metres.
        void HullSection(float3 p,out float3 center,out float3 extent)
        {
            float x = abs(p.x), z = p.z;
            float stern = saturate((-4.17-z)*6);
            float chine = saturate(min((z+2.63)*7,(4.39-z)*3));
            float nose = max(z-4,0);
            float beam = max(2.29-.15*nose-.49*max(z-5.76,0),
                max(stern*(3.85-.50*saturate(z+5.62)),chine*(3.44-.162*max(0,z+1))));
            float keel = -.54+.225*saturate((x-2.1)*7)-.135*saturate(min(z-2.3,3.8-z)*3)
                +.203*nose+.42*max(0,-z-6.59);
            float roof = 3.15+.16*stern-min(1.97,.9*nose);
            roof = lerp(roof,1,saturate((x-2.25)*6)*chine);
            center = float3(0,(roof+keel)*.5,-.575);
            extent = float3(beam,(roof-keel)*.5,7.775);
        }

        float3 DeckFrame(float3 p,float2 axis)
        {
            return float3(dot(p.xy,axis),dot(p.xy,float2(-axis.y,axis.x)),p.z);
        }

        void RampSection(out float3 center,out float3 extent)
        {
            float run = _FloraRampAxis.z;
            center = float3(run*.5-.02,(_FloraHinge.w-.12)*.5,0);
            extent = float3(run*.5+.06,center.y+.12,_FloraRampAxis.w);
        }

        float BoxClearance(float3 p,float3 extent)
        {
            float3 d=abs(p)-extent;
            return max(d.x,max(d.y,d.z));
        }

        bool NearTrike(float3 p)
        {
            float3 d=p-_FloraTrike.xyz;
            return _FloraTrike.w>0 && dot(d,d)<6;
        }

        // Flare at the two rear guards. Only the saddle can have a rider.
        float3 TrikeSection(float3 v,float rider,out float3 extent)
        {
            float width=lerp(.422,.526,1-smoothstep(-.53,-.32,v.z));
            float height=lerp(rider,1.14,smoothstep(.32,.56,abs(v.z)));
            extent=float3(width,.5*height+.034,1.14);
            v.y-=.5*height;
            return v;
        }

        float3 TrikeFrame(float3 p,out float3 extent)
        {
            return TrikeSection(mul(_FloraToTrike,float4(p,1)).xyz,_FloraTrike.w,extent);
        }

        // Each observer owns one projection per hull type. Each stair follows its ship.
        float CrewClearance(float3 p)
        {
            float d=8;
            [loop] for(int i=0;i<(int)_FloraCrew.y;i++)
            {
                float3 delta=p-_CrewShips[i].xyz;
                if(dot(delta,delta)>27*27) continue;
                float3 q=mul(_CrewHullFrames[i],float4(p,1)).xyz;
                if(abs(q.x)<7.6 && abs(q.z)<17.8)
                {
                    float2 section;
                    if(_CrewShips[i].w==_KestrelWeather)
                        section=SAMPLE_TEXTURE2D_LOD(_PressureShell,sampler_PressureShell,q.xz*_PressureScale.xy+.5,0).rg;
                    else
                        section=SAMPLE_TEXTURE2D_LOD(_CrewShell,sampler_PressureShell,q.xz*_CrewScale.xy+.5,0).rg;
                    d=min(d,max(section.x-q.y,q.y-section.y)-.018);
                    if(_CrewShips[i].w<2.5) d=min(d,BoxClearance(q-float3(3.505,.43,-4.1),float3(.865,1.67,.97)));
                }
                float4 stair=_CrewAccess[2*i];
                if(q.y<.2 && abs(q.z)>6.8 && abs(q.x)<(_CrewShips[i].w<2.5?5.2:6.6))
                {
                    [unroll] for(int n=0;n<8;n+=2)
                    {
                        float4 leg=_CrewSupports[8*i+n];
                        if(leg.w>0) d=min(d,BoxClearance(p-leg.xyz,_CrewSupports[8*i+n+1].xyz));
                    }
                }
                if(stair.w>0 && abs(q.z-stair.z)<1.1)
                {
                    float3 t=DeckFrame(q-stair.xyz,_CrewAccess[2*i+1].xy);
                    d=min(d,BoxClearance(t-float3(0,.65,0),float3(stair.w,1.01,.99)));
                }
            }
            [loop] for(int j=0;j<(int)_FloraCrew.z;j++)
            {
                float3 delta=p-_CrewBikes[j].xyz;
                if(dot(delta,delta)>6) continue;
                float3 extent;
                float3 t=TrikeSection(mul(_CrewBikeFrames[j],float4(p,1)).xyz,_CrewBikes[j].w,extent);
                d=min(d,BoxClearance(t,extent));
            }
            return d;
        }

        // Weather may enter the recessed landing, but leaves must stay out
        // of the hatch, entry handholds and the crew's walking clearance.
        float LandingClearance(float3 p)
        {
            if(HAULER) return HullDistance(p);
            float portal=BoxClearance(p-float3(3.505,.43,-4.1),float3(.865,1.67,.97));
            return min(HullDistance(p),portal);
        }

        bool NearVessel(float3 p)
        {
            // One comparison at the end. Where this chooses between bools, Unity
            // writes Metal code that casts one to a float and no plant is drawn.
            float3 reach=HAULER ? float3(8.6,5.6,18.5) : float3(8.6,4.6,14.5);
            float3 over=abs(p)-reach;
            float beyond=_KestrelWeather>.5 ? max(over.x,max(over.y,over.z)) : dot(p,p)-110;
            return beyond<0;
        }

        bool NearSupports(float3 p)
        {
            float2 feet=HAULER ? float2(6.6,7) : float2(5.2,6.8);
            float beyond=_KestrelWeather>.5 ? max(p.y-.2,max(abs(p.x)-feet.x,feet.y-abs(p.z))) : max(p.y-.1,abs(p.x)-2.3);
            return beyond<0;
        }

        // Even a triangle whose vertices lie outside can cross the floor.
        // Test the interpolated, fully displaced position in every pass.
        void ClearVessel(float3 p,int spoil)
        {
            [branch] if(spoil>=0)
                clip(BoxClearance(mul(_ToSpoil[spoil],float4(p,1)).xyz,_SpoilHalf[spoil].xyz));
            [branch] if(_HomeNear>0) clip(HomeGrowth(p));
            [branch] if(_FloraCrew.y+_FloraCrew.z>0) clip(CrewClearance(p));
            [branch] if(NearTrike(p))
            {
                float3 extent;
                float3 local=TrikeFrame(p,extent);
                clip(BoxClearance(local,extent));
            }
            [branch] if(_FloraContact.x>0 && NearVessel(p))
            {
                if(_KestrelWeather>.5)
                {
                    clip(LandingClearance(p)-.018);
                    if(abs(p.z-_FloraHinge.z)<1)
                    {
                        [unroll] for(int i=0;i<4;i+=2)
                        {
                            float4 base=_FloraFlights[i], pose=_FloraFlights[i+1];
                            clip(BoxClearance(DeckFrame(p-base.xyz,pose.xy),float3(pose.zw,base.w)));
                        }
                    }
                }
                else
                {
                    float3 center,extent;
                    HullSection(p,center,extent);
                    clip(BoxClearance(p-center,extent));
                    if(_FloraRamp.w>0 && abs(p.z-_FloraHinge.z)<.66)
                    {
                        RampSection(center,extent);
                        clip(BoxClearance(DeckFrame(p-_FloraHinge.xyz,_FloraRampAxis.xy)-center,extent));
                    }
                }
                if(NearSupports(p))
                {
                    [unroll] for(int j=0;j<8;j+=2)
                        if(_FloraSupports[j].w>0)
                            clip(BoxClearance(p-_FloraSupports[j].xyz,_FloraSupports[j+1].xyz));
                }
            }
        }

        // Choose the supporting face from the root so one blade cannot split
        // between two faces as its tip crosses the middle of a tread.
        float3 ClearBox(float3 p, float3 root, float3 halfSize)
        {
            float3 room = halfSize-abs(p);
            float reach = smoothstep(-.16,.025,min(room.x,min(room.y,room.z)));
            float3 outside = abs(root)-halfSize;
            float3 face = outside.y>=max(outside.x,outside.z) ? float3(0,1,0) :
                outside.x>=outside.z ? float3(1,0,0) : float3(0,0,1);
            float3 normal = face*(2*step(0,root)-1);
            return normal*(max(0,dot(halfSize,face)+.045-dot(p,normal))*reach);
        }

        // Choose a single load per plant, before rasterisation. Only roots
        // near a live push need the narrow test. Frames are in metres.
        int NearestSpoil(float3 root)
        {
            int nearest=-1;
            [branch] if(_FloraSpoil.w>0 && all(abs(root-_FloraSpoil.xyz)<_SpoilSpan.xyz))
            {
                float best=2;
                [loop] for(int k=0;k<(int)_FloraSpoil.w;k++)
                {
                    float3 local=mul(_ToSpoil[k],float4(root,1)).xyz;
                    float d=BoxClearance(local,_SpoilHalf[k].xyz);
                    if(d<best) { nearest=k; best=d; }
                }
            }
            return nearest;
        }

        float3 UnderSpoil(float3 p,float3 root,int k)
        {
            float3 halfSize=_SpoilHalf[k].xyz;
            float3 base=mul(_ToSpoil[k],float4(root,1)).xyz;
            float3 local=mul(_ToSpoil[k],float4(p,1)).xyz;
            // Fold stems rooted under the load in the direction of travel.
            // Only part the tips of plants brushing against it from outside.
            float fold=1-smoothstep(-.012,.060,BoxClearance(base,halfSize+float3(0,.10,0)));
            float3 offset=float3(0,-.93,.86)*max(0,local.y-base.y)*fold;
            offset+=ClearBox(local,base,halfSize)*(1-fold);
            return p+mul(offset,(float3x3)_ToSpoil[k]);
        }

        // The suit sole runs from 104 mm behind the ankle to 249 mm
        // ahead of it. Rounded ends keep the contact narrow between boots.
        float SolePressure(float3 samplePoint,float3 up,float3 toe)
        {
            float h = dot(samplePoint,up);
            float3 across = samplePoint-up*h-toe*clamp(dot(samplePoint,toe),-.024,.169);
            return (1-smoothstep(.055,.118,length(across)))*(1-smoothstep(.04,.15,abs(h)));
        }

        float3 BrushLeg(float3 p,float3 foot,float3 up,float4 sole,float4 knee,float3 sweep,
                        float3 toe,float soft,inout float crush)
        {
            float3 delta = p-sole.xyz;
            float h = dot(delta,up);
            float3 leg = knee.xyz-sole.xyz;
            float height = max(.18,dot(leg,up));
            float t = saturate((h-.14)/(height-.14));
            float3 radial = delta-leg*t;
            radial -= up*dot(radial,up);
            radial -= toe*clamp(dot(radial,toe),-.024,.169)*(1-smoothstep(.075,.17,h));
            // Nearest point on the short, time-filtered sweep. A passing
            // shin parts blades sideways, only a weighted boot presses down.
            sweep *= 1-.58*t;
            float behind = saturate(-dot(radial,sweep)/max(.0001,dot(sweep,sweep)));
            radial += behind*sweep;
            float d = length(radial);
            float reach = lerp(sole.w,knee.w,t)+.038;
            float contact = smoothstep(-.025,.055,h)*(1-smoothstep(height+.06,height+.23,h));
            float push = max(0,reach-d)*contact*(1-.76*behind);
            float3 away = radial+.23*sweep+toe*.006;
            crush = max(crush,soft*SolePressure(foot-sole.xyz,up,toe));
            return away*rsqrt(.00012+dot(away,away))*push;
        }

        float3 PartFoliage(float3 p, float3 root, float3 up, float soft)
        {
            float crush = 0;
            [branch] if(_FloraCrew.y+_FloraCrew.z>0)
            {
                float load=clamp(.046-CrewClearance(p),0,.53);
                crush=smoothstep(.012,.18,load)*soft;
                p-=up*load*(1-crush);
            }
            [branch] if(NearTrike(p))
            {
                float3 extent;
                float3 local=TrikeFrame(p,extent);
                float3 base=local+mul((float3x3)_FloraToTrike,root-p);
                float3 offset=ClearBox(local,base,extent);
                float3 push=mul(offset,(float3x3)_FloraToTrike);
                crush=smoothstep(.012,.18,-dot(push,up))*soft;
                p+=push*(1-crush);
            }
            [branch] if(NearVessel(p))
            {
                float3 push;
                if(_KestrelWeather>.5)
                {
                    float d=LandingClearance(p);
                    // Fold soft stems beneath the keel without dragging a
                    // branch across the whole deck during a glancing strike.
                    push=float3(0,clamp(.046-d,0,.53)*(root.y<0?-1:1),0);
                    if(abs(p.z-_FloraHinge.z)<1.16)
                    {
                        [unroll] for(int i=0;i<4;i+=2)
                        {
                            float4 base=_FloraFlights[i], pose=_FloraFlights[i+1];
                            float3 offset=ClearBox(DeckFrame(p+push-base.xyz,pose.xy),
                                DeckFrame(root-base.xyz,pose.xy),float3(pose.zw,base.w));
                            push+=float3(pose.xy*offset.x+float2(-pose.y,pose.x)*offset.y,offset.z);
                        }
                    }
                }
                else
                {
                    float3 center,extent;
                    HullSection(p,center,extent);
                    push=ClearBox(p-center,root-center,extent);
                    if(_FloraRamp.w>0 && abs(p.z-_FloraHinge.z)<.85)
                    {
                        RampSection(center,extent);
                        float2 axis=_FloraRampAxis.xy;
                        float3 offset=ClearBox(DeckFrame(p+push-_FloraHinge.xyz,axis)-center,
                            DeckFrame(root-_FloraHinge.xyz,axis)-center,extent);
                        push+=float3(axis*offset.x+float2(-axis.y,axis.x)*offset.y,offset.z);
                    }
                }
                if(NearSupports(p))
                {
                    [unroll] for(int j=0;j<8;j+=2)
                    {
                        float4 leg = _FloraSupports[j];
                        if(leg.w>0)
                            push += ClearBox(p+push-leg.xyz,root-leg.xyz,_FloraSupports[j+1].xyz);
                    }
                }
                // Flatten the stem toward its root only under a bearing
                // surface. A glancing strike still sweeps leaves sideways.
                crush = max(crush,smoothstep(.012,.18,-dot(push,up))*soft);
                p += push*(1-crush);
            }
            float3 delta = p-_FloraWalker.xyz;
            float3 foot = lerp(root,p,.15);
            [branch] if(_FloraWalker.w>0 && dot(delta,delta)<5)
            {
                float h = dot(delta,up);
                float3 radial = delta-up*h;
                float d = length(radial);
                // Keep the suit volume above the knees. A stationary stance
                // leaves an undisturbed strip of grass between the boots.
                float contact = smoothstep(.31,.45,h/_FloraWalker.w)*
                                (1-smoothstep(_FloraWalker.w-.04,_FloraWalker.w+.08,h));
                float3 push = radial*(max(0,_FloraContact.z-d)*contact/max(.02,d));
                [branch] if(_FloraContact.w>0 && h<.97 && d<.98)
                {
                    push += BrushLeg(p,foot,up,_FloraSoleL,_FloraKneeL,_FloraSweepL.xyz,_FloraToeL.xyz,soft,crush);
                    push += BrushLeg(p,foot,up,_FloraSoleR,_FloraKneeR,_FloraSweepR.xyz,_FloraToeR.xyz,soft,crush);
                }
                p += push*(1-crush);
            }
            [loop] for(int c=0;c<(int)_FloraCrew.x;c++)
            {
                int k=6*c;
                float4 suit=_CrewWalkers[k];
                float3 rel=p-suit.xyz;
                if(dot(rel,rel)>5) continue;
                float h=dot(rel,up);
                float3 radial=rel-up*h;
                float r=length(radial);
                float contact=smoothstep(.31,.45,h/suit.w)*(1-smoothstep(suit.w-.04,suit.w+.08,h));
                float3 push=radial*(max(0,.285-r)*contact/max(.02,r));
                if(h<.97 && r<.98)
                {
                    float3 toe=_CrewWalkers[k+5].xyz;
                    push+=BrushLeg(p,foot,up,_CrewWalkers[k+1],_CrewWalkers[k+2],0,toe,soft,crush);
                    push+=BrushLeg(p,foot,up,_CrewWalkers[k+3],_CrewWalkers[k+4],0,toe,soft,crush);
                }
                p+=push*(1-crush);
            }
            // Each strike retains its own orientation as the player turns.
            // Skip the entire trail outside the recent footfall bounds.
            [branch] if(soft>0 && _FloraContact.y>0 && all(abs(root-_FloraTrail.xyz)<_FloraSpan.xyz))
            {
                [loop] for(int i=0;i<(int)_FloraContact.y;i++)
                {
                    float4 mark = _FloraPrints[i];
                    float stamp = SolePressure(foot-mark.xyz,up,_FloraAxes[i].xyz);
                    crush = max(crush,stamp*mark.w*soft);
                }
            }
            // Include blades rooted beside the stack that lean across it.
            [branch] if(soft>0 && _PilePatch.w>0 && all(abs(root-_PilePatch.xyz)<_PileSpan.xyz))
            {
                [loop] for(int j=0;j<(int)_PilePatch.w;j++)
                {
                    float3 offset=root-_PileFeet[j].xyz;
                    crush=max(crush,1-smoothstep(.18,.36,dot(offset,offset)));
                }
            }
            float3 stem = p-root;
            float lift = max(0,dot(stem,up)-.055);
            // Release along the bent stem. Preserve a short mat above the soil.
            float3 lay = stem-dot(stem,up)*up;
            return p+(lay*rsqrt(.012+dot(lay,lay))*.54-up)*lift*crush;
        }

        // In the animal frame each pair of feet runs the same stance cycle
        // as the skin. Only the toes carrying weight press a blade down.
        float3 Browse(float3 p,float3 root,int index)
        {
            int k=9*(index-1);
            float4 body=_PlantGrazers[k], heading=_PlantGrazers[k+1], bed=_PlantGrazers[k+2];
            float rest=abs(bed.w-saturate(bed.w));
            bed.w=saturate(bed.w);
            float3 up=bed.xyz, forward=heading.xyz, side=cross(up,forward);
            float3 delta=(p-body.xyz)/body.w;
            float h=dot(delta,up);
            float lift=max(0,dot((p-root)/body.w,up));
            float x=dot(delta,side), z=dot(delta,forward);
            float2 shift=0;
            float drop=0;
            [branch] if(h<.95 && abs(x)<.72 && abs(z)<1.37)
            {
                // The far leg is always more than a hoof-width away.
                int start=k+3+(x>0?1:0);
                int rows=bed.w>.5?2:3;
                [loop] for(int row=0;row<rows;row++)
                {
                    float4 hoof=_PlantGrazers[start+row*2];
                    float2 offset=float2(x,z)-hoof.xy;
                    float d=length(offset);
                    float contact=smoothstep(.01,.15,h-hoof.w+.11*hoof.z)*(1-smoothstep(.40,.69,h-hoof.w));
                    shift+=offset*rsqrt(.0009+dot(offset,offset))*max(0,.155-d)*contact;
                    drop=max(drop,.16*lift*hoof.z*(1-smoothstep(.042,.139,d))*contact);
                }
            }

            // Guide tall fronds around the advancing shoulder. Low grass
            // between the legs stays upright. The narrow centre seam alone
            // passes beneath the belly where there is no side to favour.
            float tip=smoothstep(0,.21,lift);
            float neck=smoothstep(.44,.91,z);
            float width=lerp(lerp(.48,.34,bed.w),.34,neck);
            float settle=rest*(1-smoothstep(.46,.91,abs(z)));
            float belly=lerp(lerp(.43,.36,bed.w),.012,settle);
            float flank=smoothstep(-1.31,-.90,z)*(1-smoothstep(1.27,1.74,z));
            float clearance=flank*smoothstep(belly-.15,belly+.09,h)*tip;
            float push=clamp(x*5.4,-1,1)*max(0,width+.11-abs(x))*clearance;
            shift.x+=push;
            float seam=1-smoothstep(width-.09,width+.08,abs(x+push));
            drop=max(drop,min(lift,max(0,h-belly))*clearance*seam);

            // Only the plant at the lowered muzzle meets the feeding plane.
            float2 target=lerp(float2(1.30,.117),float2(1.04,.351),bed.w);
            float2 fan=_PlantGrazers[k+7].xy;
            if(bed.w>.5 && fan.x>0) target=fan;
            float mouth=length(float2(x,z-target.x));
            float bite=heading.w*(1-smoothstep(.085,.27,mouth));
            float height=target.y;
            drop=max(drop,min(lift,max(0,h-height))*bite);
            float detail=1-smoothstep(42,54,distance(_WorldSpaceCameraPos,body.xyz));
            return p+body.w*detail*((side*shift.x+forward*shift.y)*tip*(1-bite)-up*drop);
        }

        // What a vehicle, a boot or a hull left of this plant. FloraHarm packs it
        // above the mutation, so plants that nothing touched carry no extra data.
        struct Harm
        {
            float lie, heading, hinge, dead;
        };

        Harm Injury(inout float mutation)
        {
            uint code = (uint)mutation;
            Harm h;
            mutation = code&3;
            h.lie = (code>>2&63)/63.;
            h.heading = (code>>8&63)*(TWO_PI/64);
            h.hinge = (code>>14&7)*.06;
            uint decay = code>>17;
            h.dead = decay>0 ? max(.001,(decay-1)/62.) : 0;
            return h;
        }

        // Lay the plant along the way that whatever passed was going. Grass and
        // herbs go down from the soil. A stem that snapped on a belly keeps its
        // stub, and the crown hangs over from the break.
        float3 Fold(Bud v,Harm h,float3 p,float3 root,inout float3 tilt)
        {
            float3 up = TransformObjectToWorldDir(float3(0,1,0));
            // A limb and all its leaves share the phase of their joint.
            float blade = v.joint.z>0 ? v.joint.z : frac(abs(v.crown.w));
            // Leaves of one tuft fan out a little on either side.
            float a = h.heading+(blade-.5)*lerp(.9,.7,saturate(5*h.hinge));
            float3 way = normalize(cross(cross(up,_FloraEast.xyz*sin(a)+_FloraNorth.xyz*cos(a)),up));
            float3 stem = p-root;
            // Roots sit below the soil, as deep as Burial in FloraField has them.
            float bed = length(TransformObjectToWorldDir(float3(0,1,0),false))*(v.joint.w<1.5 ? .068 : v.joint.w>3.5 ? .020 : .032);
            float height = dot(stem,up)-bed, over = height-h.hinge;
            // A few blades of a living tuft slip out from under the tread.
            h.lie *= h.dead>0 ? 1 : .5+.5*smoothstep(0,.24,blade);
            if (over<=0)
            {
                float lean = .22*h.lie*step(.01,h.hinge);
                return p+way*(lean*max(0,height));
            }
            float turn = h.lie*lerp(1.46,2.02,saturate(4*h.hinge))*smoothstep(0,(v.joint.w>3.5 ? .014 : .05)+.05*h.hinge,over);
            float s,c;
            sincos(turn,s,c);
            float3 flat = stem-up*height;
            float along = dot(flat,way);
            float reach = along*c+over*s, rise = over*c-along*s;
            float lean = .22*step(.01,h.hinge)*h.lie*h.hinge;
            // Nothing sinks through the soil. A pressed mat still has layers.
            float mat = .010+.020*blade+.05*saturate(length(flat));
            float low = lerp(-1,mat,smoothstep(.2,.75,h.lie));
            float level = h.hinge*lerp(1,.94,h.lie)+rise;
            // Weight closes the tuft. A snapped crown stays a loose heap.
            level = lerp(level,mat+lerp(.14,.30,saturate(8*h.hinge))*max(0,level-mat),h.lie*h.lie);
            level = max(level,low);
            tilt = lerp(tilt,way*min(6,tan(min(turn,1.4))),saturate(3*h.lie));
            return root+flat+way*(reach-along+lean)+up*(bed+level);
        }

        bool IsKnot(Bud v) { return _WorldVariant==0 && v.joint.w==3.25; }

        // Knotbloom. Its life holds season, harm, opening and leaves, see
        // Knotbloom.Life, and the length along a blade names the part as well.
        void Knot(inout Bud v, float4 life)
        {
            if (!any(life)) life = float4(.5,0,1,1);
            float cut = life.x<0 ? 2*frac(-life.x) : 0;
            if (life.x<0) life.x = floor(-life.x)/1024;
            bool mown = v.joint.z<0;
            v.joint.z = abs(v.joint.z);
            int part = (int)(v.blade.y*.5);
            float rank = frac(v.crown.w), t = frac(v.blade.y);
            float3 shut = v.tissue.xyz, last = float3(v.joint.x,v.tissue.w,v.joint.y);
            // The heads of one plant come one after another, and in each the
            // lowest petals open and fade first.
            float age = saturate(1.6*life.x-.6*v.joint.z);
            float opened = smoothstep(0,.14,age-.02-.12*rank);
            float spent = smoothstep(0,.09,age-.42-.48*rank);
            float seed = smoothstep(.88,1,age);
            float closed = (1-opened*life.z)*(1-spent);
            half3 brown = lerp(half3(.52,.34,.22),half3(.47,.38,.29),seed);
            half3 bud = half3(.55,.40,.29);
            // Part 0 is solid: petals of the ivory spiral, and its basal leaves,
            // which neither shut nor fade with the flowers.
            bool basal = part==0 && v.joint.z>1;
            if (part<=1 && !basal)
            {
                v.pos += closed*shut+spent*last;
                float3 outward = SafeNormalize(float3(v.crown.y,.001,v.crown.z));
                v.normal = SafeNormalize(v.normal*(1-max(closed,spent))+outward*(spent-closed));
                v.color.rgb = lerp(v.color.rgb,bud,.65*(1-opened));
                v.color.rgb = lerp(v.color.rgb,brown*(.72+.28*t),spent);
            }
            else if (part==2)
            {
                float asleep = 1-life.z;
                v.pos += asleep*shut;
                v.normal = SafeNormalize(lerp(v.normal,last,asleep));
            }
            else if (!basal)
            {
                // Turn strips and discs to the eye. Without the inverse matrix,
                // which these instances do not carry.
                float3 view = normalize(mul(_WorldSpaceCameraPos-TransformObjectToWorld(v.pos),(float3x3)GetObjectToWorldMatrix()));
                float wide = v.tissue.w;
                if (part==5)
                {
                    float3 right = normalize(cross(view,float3(.01,1,.02)));
                    float2 corner = float2(v.blade.x,shut.x);
                    if (shut.y==1)
                    {
                        wide *= 1+.25*seed;
                        v.color.rgb = lerp(v.color.rgb,half3(.36,.25,.17),max(spent,seed));
                    }
                    else if (shut.y==0)
                    {
                        // The whole head, as wide and as brown as its petals.
                        corner *= float2(1-.45*closed,1-.15*closed)*(1-.22*spent);
                        v.color.rgb = lerp(v.color.rgb,bud,.65*(1-opened));
                        v.color.rgb = lerp(v.color.rgb,brown*.86,spent);
                    }
                    else wide *= life.w;
                    v.pos += (right*corner.x+cross(right,view)*corner.y)*wide;
                    v.normal = normalize(view+right*corner.x+cross(right,view)*corner.y);
                }
                else
                {
                    float3 axis = v.normal, right = SafeNormalize(cross(view,axis));
                    if (mown && shut.y>0) v.pos = lerp(v.pos,shut,cut);
                    v.pos += right*(v.blade.x*wide);
                    v.normal = SafeNormalize(cross(axis,right)*.6+right*v.blade.x);
                    v.color.rgb = lerp(v.color.rgb,brown,part==3 ? .7*seed : 0);
                }
            }
            if (part==2 || part==4 || basal)
            {
                // Frosted leaves brown first, then sink back to the crown.
                v.color.rgb = lerp(half3(.40,.31,.18),v.color.rgb,smoothstep(.45,1,life.w));
                v.pos = lerp(float3(0,.032,0),v.pos,smoothstep(0,.6,life.w));
            }
            if (mown)
            {
                if (part==3 && shut.y>0)
                    v.color.rgb = lerp(v.color.rgb,half3(.82,.67,.39),cut*t*t);
                else
                {
                    float3 tip = float3(v.blade.z,v.color.a,v.blade.w);
                    v.pos = lerp(v.pos,tip,cut);
                    v.blade.zw = float2(.012,100);
                    v.color.a = 1;
                }
            }
            v.tissue = 0;
            v.joint.xy = 0;
        }

        bool IsKeepnut(Bud v) { return _WorldVariant==0 && v.joint.w==.75; }

        // Keepnut. Its life holds swelling, harm, leaves and crop, see Keepnut.Life.
        // Returns how far a nut has swollen, for the picture of its husk.
        float Shrub(inout Bud v, float4 life, Harm harm)
        {
            if (!any(life)) life = float4(1,0,1,1);
            half3 dry = half3(.40,.29,.18);
            if (v.color.a<.5)
            {
                v.color.rgb = lerp(v.color.rgb,dry,.6*harm.dead);
                return 0;
            }
            float rank = frac(v.crown.w);
            [branch] if (v.blade.y>=14)
            {
                float hang = step(rank,life.w)*step(harm.dead,.5);
                float size = v.tissue.w*hang*smoothstep(0,.6,life.x);
                float3 view = normalize(mul(_WorldSpaceCameraPos-TransformObjectToWorld(v.pos),(float3x3)GetObjectToWorldMatrix()));
                float3 right = normalize(cross(view,float3(.01,1,.02))), up = cross(right,view);
                float2 corner = float2(v.blade.x,2*step(14.5,v.blade.y)-1);
                v.tissue = float4((right*corner.x+up*corner.y)*size,0);
                v.pos += v.tissue.xyz;
                v.normal = normalize(view+right*corner.x+up*corner.y);
                return life.x;
            }
            // Leaves open, turn and fall one by one, in the order of their names.
            float opened = saturate(1.5*life.z-.5*rank);
            float spent = saturate(1.6*(life.z-1)-.6*rank);
            float turning = smoothstep(0,.42,spent);
            float width = smoothstep(0,.8,opened)*(1-smoothstep(.62,.95,spent))*(1-.6*harm.dead);
            v.pos -= v.tissue.xyz*(1-width);
            v.tissue.xyz *= width;
            v.color.rgb = lerp(v.color.rgb*half3(1.32,1.25,1.05),v.color.rgb,opened);
            half3 autumn = lerp(half3(.76,.60,.17),half3(.62,.33,.12),smoothstep(.35,.9,spent+.4*frac(rank*7.3)-.2));
            v.color.rgb = lerp(v.color.rgb,autumn,turning);
            v.color.rgb = lerp(v.color.rgb,dry,smoothstep(0,.3,harm.dead));
            v.tissue.w = 0;
            return turning;
        }

        void Raise(inout float3 p, float2 ray, float2 turn)
        {
            float across = dot(p.xz,ray), y = p.y;
            p.xz += ray*(across*(turn.y-1)-y*turn.x);
            p.y = across*turn.x+y*turn.y;
        }

        // Unfold a shared mesh before wind or contact. The same geometry feeds
        // colour, shadows, depth and normals. Gallery specimens omit life data.
        half2 Unfurl(inout Bud v, out Harm harm)
        {
            float4 life = UNITY_ACCESS_INSTANCED_PROP(PlantDraw,_PlantLife);
            float cap = frac(life.y)*2;
            harm = Injury(life.y);
            [branch] if (IsKnot(v))
            {
                Knot(v,life);
                return 0;
            }
            [branch] if (IsKeepnut(v)) return half2(Shrub(v,life,harm),0);
            // Young Knifefan blades stand in a tight spear. The outer rank
            // opens first. FloraGeometry.Raise gives the scanner this pose.
            if (_WorldVariant==0 && v.joint.w==.25)
            {
                float turn = length(v.joint.xy);
                float open = any(life) ? smoothstep(0,1,(life.x-.12+.03*min(1,turn))/.06) : 1;
                if (turn>0 && open<1)
                {
                    float2 ray = v.joint.xy/turn, swing;
                    sincos(turn*(1-open),swing.x,swing.y);
                    float3 pivot = float3(ray.x*.07,.206,ray.y*.07);
                    v.pos -= pivot;
                    Raise(v.pos,ray,swing);
                    v.pos += pivot;
                    Raise(v.normal,ray,swing);
                    Raise(v.tissue.xyz,ray,swing);
                }
                v.joint = 0;
            }
            if (v.crown.w==-2 || v.crown.w==-3)
            {
                // A single rooted dome carries eight cohorts. Only the oldest
                // turns wine red. The other seven freeze green overnight.
                // Gallery plants have growth in w. The field adds one to
                // its fruit code and carries its own local sun and air.
                if (life.w<1) life = float4(9,life.y,1,1);
                life.w -= 1;
                float3 slope = SafeNormalize(v.pos*float3(1,2.60,1));
                float face = saturate(dot(TransformObjectToWorldNormal(slope),_MainLightPosition.xyz));
                float warmth = life.x*face;
                float opened = smoothstep(0,.9,life.x)*smoothstep(-.3,1.8,life.z+warmth);
                float ice = 1-smoothstep(-2,0,life.z+warmth);
                if (v.crown.w==-3)
                {
                    float ripe = abs(floor(life.w)-v.joint.z)<.25 ? frac(life.w)*(4.0/3.0) : 0;
                    float age = frac((floor(life.w)-v.joint.z+7)*.125);
                    v.pos -= v.tissue.xyz*(life.w>=8 ? 1 : .33*(1-age));
                    v.color.rgb = lerp(v.color.rgb*(1.15-.29*age),half3(.584,.070,.143),ripe);
                }
                else
                {
                    // Raised guard leaves close around the fruit. The rest
                    // share a radial map measured in little rosette widths.
                    v.pos += (1-opened)*v.tissue.xyz;
                    if (v.joint.x>0)
                        v.blade.xy = (v.blade.xy-float2(0,1))*v.joint.x*length(TransformObjectToWorldDir(float3(0,1,0),false))+64;
                }
                // In settled snow the guard leaves and fruit disappear
                // below the smooth cap. Keep the supporting body fixed.
                if (v.crown.w==-3 || (v.joint.x==0 && v.blade.x>1))
                    v.pos *= 1-.138*cap*smoothstep(.12,.55,slope.y);
                if (life.y==1) v.color.rgb *= half3(1.16,1.21,1.14);
                return half2(opened,ice);
            }
            if (_WorldVariant==2 && v.joint.w==2)
            {
                // Raintripe has two real surfaces. Turn their normals with
                // the curled rim in every pass, including shadows and depth.
                float curl = 1-life.z;
                float3 closed = float3(v.joint.x,v.tissue.w,v.joint.y);
                v.pos += curl*v.tissue.xyz;
                v.normal = SafeNormalize(lerp(v.normal,closed,curl));
                return half2(0,curl);
            }
            if (v.crown.w<=-4)
            {
                // Wickwood. An integer pair per stripped stem leaves the
                // low unit interval for the live pose. Timber shares the
                // chemistry, never the plume fracture or hinge.
                uint marks=(uint)(life.z*.5);
                float frozen=marks>>8;
                float open=any(life)?saturate(life.z-2*marks):1;
                if (v.crown.w==-5) return half2(0,frozen*.2);
                float close=1-open;
                float3 folded=float3(v.joint.x,0,v.joint.y);
                if ((marks&(uint)v.tissue.w)!=0)
                {
                    v.pos=0;
                    v.blade.z=0;
                }
                else
                {
                    v.pos+=close*v.tissue.xyz;
                    v.normal=SafeNormalize(lerp(v.normal,folded*sign(dot(v.normal,folded)),.72*close));
                    v.blade.z*=lerp(.14,1,open)*(1-.85*frozen);
                }
                v.joint.xy=0;
                float rim=smoothstep(.15,.87,abs(v.blade.x));
                float age=smoothstep(.84,.99,life.x);
                v.color.rgb=lerp(v.color.rgb,half3(.61,.37,.12),age*.53);
                if (life.y==1) v.color.rgb=lerp(v.color.rgb,half3(.67,.67,.36),.5);
                v.color.rgb*=1-close*half3(.32,.33,.24);
                v.color.rgb=lerp(v.color.rgb,half3(.68,.80,.82),frozen*(.19+.45*rim));
                return half2(close*.5+age*.5,frozen);
            }
            bool fan = _WorldVariant==2 && v.joint.w==3.25;
            bool moss = fan || (_WorldVariant==2 && v.joint.w==3);
            // The frost pose shares the unused branch weights and blade sag.
            float3 fold = float3(v.joint.x,v.tissue.w,v.joint.y);
            if (moss) { v.joint.xy = 0; v.tissue.w = 0; }
            float groove = fan ? floor(v.crown.x) : 0;
            v.crown.x -= groove;
            if (!any(life)) return 0;
            if (life.z<0)
            {
                // Hollowheath. Shut leaves are the mesh. One shoot is a little ahead of the next.
                float open = saturate(1.35*life.x-.35*v.joint.z);
                v.pos += open*v.tissue.xyz;
                half light = dot(v.color.rgb,1.0/3);
                v.color.rgb = lerp(v.color.rgb,half3(1.03,1.40,.57)*light,.8*open*v.tissue.w);
                return 0;
            }
            // The willow loses whole fronds in stable bud order at every LOD.
            // Collapse shed blades (including their rain beads) in every pass.
            bool willow = _WorldVariant==0 && v.joint.w==0;
            // Red Arch bunches close back to the node as grazers strip
            // them. The cane itself keeps its height. Stubble is .28.
            if (v.joint.w==2.125)
            {
                float fruit = smoothstep(.28,.95,life.z);
                v.pos = lerp(v.joint.xyz,v.pos,fruit);
                v.tissue.xyz *= fruit;
                v.joint = float4(0,0,0,2);
            }
            if (willow && life.z<1)
            {
                v.crown.x *= life.z;
                if (v.crown.w>0)
                {
                    float width = saturate(5*life.z-4*frac(v.crown.w));
                    if (width==0)
                    {
                        v.pos = 0;
                        v.tissue = 0;
                        v.blade = float4(0,0,0,v.blade.w);
                        return 0;
                    }
                    v.pos -= v.tissue.xyz*(1-width);
                    v.tissue.xyz *= width;
                }
            }
            float young = 1-smoothstep(.018,.16,life.x);
            float old = smoothstep(.80,.986,life.x+.073*(v.joint.z-.5));
            if (willow)
            {
                float renewal = smoothstep(.98,1,life.x);
                young += renewal;
                old *= 1-renewal;
            }
            // Duskmantle has no grazers. Its biomass channel carries the thaw instead.
            bool bank = moss && life.z>=2;
            float ice = moss ? 1-life.z+(bank ? 2 : 0) : 0;
            float grazed = moss || willow ? 0 : 1-life.z;
            float broad = life.y==2 ? 1 : 0;
            float dwarf = life.y==3 ? 1 : 0;
            float pale = life.y==1 ? 1 : 0;
            float dry = (1-life.w)*(1-young);

            // The woody axis never moves relative to its collision mesh.
            // A short, open crown and broad blades are independent traits.
            float rooted = smoothstep(0,.085,v.pos.y);
            float mobile = v.joint.w<.5 ? saturate(v.joint.x+v.joint.y) : smoothstep(0,.20,v.pos.y);
            float reach = mobile*rsqrt(1+4*dot(v.pos.xz,v.pos.xz));
            v.pos.xz *= 1+reach*(.26*dwarf+.11*old-.29*young);
            float spread = .48*broad+.17*dwarf-.37*young-old*(.11+.25*v.joint.z)-.24*grazed-.12*dry;
            // The jade fan base follows the woody stalk through sag and damage.
            float3 lamina = v.color.a>0 && !(fan && v.blade.y==0) ? v.tissue.xyz : 0;
            float edge = length(lamina);
            // Broad far-LOD quads already represent several leaves. Bound
            // expansion independently of their proxy width and pin the root.
            v.pos += lamina*(rooted*spread*rsqrt(1+7*edge*edge));
            float sag = v.tissue.w*(.17*old+.085*grazed+.045*dry-.109*young);
            sag += edge*(.26*old-.42*young-.12*dwarf);
            sag += min(.68,max(0,v.pos.y))*mobile*(.135*dwarf+.052*old);
            v.pos.y -= rooted*clamp(sag,-.12,min(.18,max(0,v.pos.y)*.52));
            if (moss)
            {
                if (fan)
                {
                    v.pos += ice*fold;
                    // Only the pleated sheet shortens. Its base is the stalk tip.
                    v.pos = lerp(v.pos,float3(0,.235,.04),cap*step(.5,v.blade.y));
                    v.tissue.xz += ice*fold.xz;
                    // Closed pleats shut out sky and loose snow between their ribs.
                    v.crown.x = lerp(v.crown.x,.92,groove*ice);
                }
                else
                {
                    v.pos.y = .032+(v.pos.y-.032)*(1-.32*ice);
                    v.pos += ice*v.blade.y*fold;
                    v.pos.xz -= v.tissue.xz*(.52*ice*rooted);
                    if (bank)
                    {
                        // Long wet-bank shoots stand through 20 cm of powder.
                        // Only fertile stems and their capsules carry flex.
                        float stretch = v.blade.z>0 ? 1.5 : 3.6;
                        v.pos.y += stretch*max(0,v.pos.y-.032);
                        v.pos.xz += v.tissue.xz;
                        v.tissue.xz *= 2;
                        v.joint.w = 3.5;
                    }
                }
                v.blade.z *= 1-ice;
            }
            v.blade.z *= 1+.18*broad-.13*dwarf-.12*old-.20*grazed;

            // Age travels from the margins inward. Dry and cold worlds
            // retain their own pigments as the leaf loses chlorophyll.
            half leaf = v.color.a;
            half t = v.blade.y<0 ? 1 : saturate(v.blade.y);
            half rim = v.blade.y<0 ? 0 : saturate(abs(v.blade.x));
            half3 base = v.color.rgb;
            half3 autumn = _WorldVariant<.5 ? half3(.62,.41,.17) :
                _WorldVariant<1.5 ? half3(.44,.15,.14) :
                _WorldVariant<2.5 ? half3(.61,.29,.23) : half3(.36,.31,.44);
            half3 bud = _WorldVariant<.5 ? half3(.47,.58,.25) :
                _WorldVariant<1.5 ? half3(.64,.49,.21) :
                _WorldVariant<2.5 ? half3(.24,.59,.48) : half3(.42,.53,.58);
            half3 pigment = base*(1+half3(-.16,.12,-.05)*broad);
            pigment = lerp(pigment,bud,young*(.22+.38*t));
            pigment = lerp(pigment,half3(.40,.51,.47),dwarf*(.09+.27*rim));
            half fading = saturate(old*(.10+.49*t+.19*rim+.31*v.joint.z)+.23*dry+.34*grazed*t);
            half paleMix = pale*(.42+.34*t+.11*rim);
            if (willow)
            {
                // The last fronds to fall stay green. The same bud rank drives
                // shedding at every detail level, including the distant fans.
                half spent = smoothstep(.12,.55,frac(v.crown.w));
                fading *= .15+.85*spent;
                pigment = lerp(pigment,bud,paleMix*(.25+.50*spent));
            }
            else pigment = lerp(pigment,half3(.70,.68,.54),paleMix);
            pigment = lerp(pigment,autumn*(.44+.49*t+.15*v.joint.z),fading*(1-.32*pale));
            pigment = lerp(pigment,half3(.55,.64,.68),ice*smoothstep(.55,.93,t));
            // On Vesper only planted sedge uses the fractional injury bits.
            if (_WorldVariant<.5) pigment = lerp(pigment,half3(.78,.72,.29),cap*(.42+.52*t));
            if (bank) pigment = lerp(half3(.27,.048,.027),half3(.76,.17,.095),.65*t+.35*v.joint.z);
            if (fan) pigment = lerp(base,lerp(half3(.70,.79,.86),half3(.25,.31,.37),groove),ice);
            half3 wood = lerp(base,half3(.45,.42,.37),old*.52);
            [branch] if (harm.dead>0)
            {
                // Bruised tissue goes dark and wet within a minute. Then it
                // dries from the margins and curls, and rots to the colour of soil.
                half bruise = smoothstep(0,.02,harm.dead), rot = smoothstep(.62,1,harm.dead);
                half dried = smoothstep(.05,.34,harm.dead+.10*(rim+v.joint.z-1));
                half grey = dot(pigment,half3(.3,.6,.1));
                half3 straw = lerp(autumn,half3(.62,.54,.38),.76)*(.60+.55*grey+.22*v.joint.z);
                pigment = lerp(pigment*(1-bruise*half3(.40,.50,.58)),straw,dried);
                pigment = lerp(pigment,half3(.20,.155,.11),.8*rot);
                wood = lerp(wood,half3(.46,.40,.32),.6*dried);
                v.pos -= lamina*(rooted*(.10*bruise+.38*dried));
                fading = max(fading,.8*dried);
            }
            // A blade that lies down shows its paler, flat side.
            else
            {
                pigment = lerp(pigment,pigment*half3(1.34,1.30,1.08),harm.lie);
                v.pos += lamina*(rooted*.35*harm.lie);
            }
            v.color.rgb = lerp(wood,pigment,leaf);
            return half2(fading,ice);
        }

        // Resolutions trade whole blades. Each narrows onto its midrib in turn,
        // so neither the exchange nor the far edge leaves a dither pattern. Wood
        // keeps its girth until the other resolution stands complete around it.
        bool Thin(inout Bud v)
        {
            float id = frac(v.crown.w);
            // A head of Knotbloom covers four pixels where its meshes change places.
            if (id==0 || v.blade.y<0 || IsKnot(v)) return false;
            float weight = UNITY_ACCESS_INSTANCED_PROP(PlantDraw,_PlantCoverage).x;
            if (weight==0)
                weight = 1-smoothstep(.75,1,distance(TransformObjectToWorld(float3(0,0,0)),_WorldSpaceCameraPos)/v.blade.w);
            float width = saturate(v.crown.w<0 ? 4*abs(weight) : 5*abs(weight)-4*(weight<0 ? 1-id : id));
            v.pos -= v.tissue.xyz*(1-width);
            v.tissue.xyz *= width;
            return true;
        }

        float3 Bend(inout Bud v, Harm harm, out float fade, out float hue, out float oil, out float3 tilt, out int spoil, out float ribbon)
        {
            ribbon = 0;
            oil = 0;
            float3 root = TransformObjectToWorld(float3(0,0,0));
            float3 p = TransformObjectToWorld(v.pos);
            float2 ground = float2(dot(root,_FloraEast.xyz) + _FloraEast.w,
                                   dot(root,_FloraNorth.xyz) + _FloraNorth.w);
            float2 phase = ground * (TWO_PI / 2048);
            hue = sin(dot(phase,float2(31,89))) * .11 + sin(dot(phase,float2(333,473))) * .07;
            // A rock lichen or hard cushion cannot yield beneath a boot.
            if (v.crown.x<0 || _WorldVariant==2 && v.joint.w==2 || v.crown.w==-2 || v.crown.w==-3)
            {
                spoil = NearestSpoil(root);
                tilt = 0;
                fade = UNITY_ACCESS_INSTANCED_PROP(PlantDraw,_PlantCoverage).x;
                if (fade==0) fade = 1-smoothstep(.75,1,distance(root,_WorldSpaceCameraPos)/v.blade.w);
                return p;
            }
            // Both bands move with the same surface air parcel. Their 43 m and
            // 21 m cells close exactly across the 2048 m floating-origin wrap.
            float2 parcel = (ground-_FloraDrift.xy)/2048;
            float bank = Pressure(parcel).x;
            float2 detail = Pressure(2*parcel+float2(.33,.61));
            float wet = _FloraDrift.w;
            float eddy = lerp(detail.x,detail.y,.32*v.joint.z)*(1-.41*wet);
            float3 up = _FloraUp.xyz;
            float3 jet = 0;
            if (dot(p,p)<576)
            {
                // Downwash becomes radial outflow where each plume meets land.
                [unroll] for (int i=0;i<8;i++)
                {
                    float3 offset = p - _JetMouth8[i].xyz;
                    float3 axis = _JetDirection8[i].xyz;
                    float along = dot(offset,axis);
                    float3 radial = offset - axis*along;
                    float width = .50 + max(0,along)*.42;
                    float push = _JetMouth8[i].w * smoothstep(0,.62,along) * (1-smoothstep(4,12,along));
                    push *= saturate(1-dot(radial,radial)/(width*width));
                    jet += push * (axis + 2*radial/width);
                }
                jet -= up*dot(up,jet);
            }

            // Parent and fork weights are inherited at each leaf attachment.
            // Keep the trunk response common to every vertex at a given height.
            float tree = 1-step(.5,v.joint.w);
            float grass = step(2.5,v.joint.w);
            // Gusts can only scale pressure along the filtered wind direction.
            // The canopy absorbs the short band before it reaches the trunk.
            // Behind standing crowns the wind loses its push, see FloraLee.cs. The
            // crowns themselves reach into the open air. Downwash comes from above.
            float open = 1;
            if (_FloraLeeMap.z>0)
                open -= lerp(.85,.35,tree)*SAMPLE_TEXTURE2D_LOD(_FloraLee,sampler_LinearRepeat,_FloraLeeMap.xy+
                    _FloraLeeMap.z*float2(dot(root,_FloraEast.xyz),dot(root,_FloraNorth.xyz)),0).r;
            float3 trunk = Deflection(_TrunkWind.xyz*(open*.038*(1+.43*bank))+.42*jet);
            float3 bough = Deflection(_BoughWind.xyz*(open*.051*(1+.54*bank+.22*detail.x))+.79*jet);
            float3 twig = Deflection(_FloraWind.xyz*(open*.064*(1+.62*bank+.51*eddy))+jet);
            // Ribbon Sedge. Thin has already narrowed the edges for the LOD
            // exchange. Turn that remaining span and its normal together.
            [branch] if (_WorldVariant==0 && v.joint.w==3 && v.crown.w>=1 && harm.dead==0)
            {
                float standing = smoothstep(.025,.14,v.pos.y)*(1-harm.lie);
                float id = frac(v.crown.w);
                float gust = smoothstep(.12,.71,length(twig));
                ribbon = standing*gust*smoothstep(.08,.83,v.blade.y);
                float s,c;
                sincos(ribbon*(id<.5 ? -1.95 : 1.95),s,c);
                float2x2 turn = float2x2(c,-s,s,c);
                float3 edge = v.tissue.xyz;
                edge.xz = mul(turn,edge.xz);
                v.normal.xz = mul(turn,v.normal.xz);
                float width = 1+standing*(.42+.91*id);
                p += TransformObjectToWorldDir(width*edge-v.tissue.xyz,false);
            }
            float3 trunkFlow = lerp(lerp(bough,twig,grass),trunk,tree);
            float lift = max(0,v.pos.y);
            float stiffness = lerp(.043,.0051,tree);
            float3 body = trunkFlow*(stiffness*lift*lift);
            body += bough*(v.joint.x*lerp(.061,.143,tree));
            body += twig*(.081*v.joint.y);
            // Gravity rotates the entire instance. As the bark meets the
            // ground, retain flutter at the tips without lifting the log.
            float3 stemAxis=TransformObjectToWorldDir(float3(0,1,0),false);
            float scale=length(stemAxis);
            float fallen=tree*(1-smoothstep(.18,.99,dot(stemAxis,up)/max(.001,scale)));
            body*=1-fallen;
            float3 leaf = twig*v.blade.z;
            float3 bend = body+leaf;
            bend -= up*(.27*dot(bend,bend)/max(.18,lift)+v.blade.z*.12*wet);
            // What lies on the ground is out of the wind.
            bend *= 1-.92*harm.lie;
            tilt = (body*(2/max(.35,lift))+leaf*lerp(1.7,3.1,grass))*(1-.92*harm.lie);
            float4 contact = UNITY_ACCESS_INSTANCED_PROP(PlantDraw,_PlantCoverage);
            fade = contact.x;
            // Standalone specimens have no streaming data.
            if (fade==0) fade = 1-smoothstep(.75,1,distance(root,_WorldSpaceCameraPos)/v.blade.w);
            p += bend*scale;
            [branch] if (harm.lie>0) p = Fold(v,harm,p,root,tilt);
            // The residual lean belongs to the rooted plant, independent of
            // the animal's current heading or which pose occupies its slot.
            float3 brush=_FloraEast.xyz*contact.z+_FloraNorth.xyz*contact.w;
            float flex=lift*scale*smoothstep(0,.09,lift);
            p+=flex*(brush-up*(.45*dot(brush,brush)));
            tilt+=brush;
            // Standing timber follows its physical collider. Only the mobile
            // crown, undergrowth and grass may fold around a passing body.
            float mobile = lerp(smoothstep(0,.065,lift+v.blade.z),
                saturate(3*v.joint.x+v.joint.y+12*v.blade.z),tree);
            spoil=tree>0 ? -1 : NearestSpoil(root);
            if((_FloraContact.x>0 || contact.y>0) && mobile>0)
            {
                float soft = saturate(v.joint.w-.74);
                float3 pressed = _FloraContact.x>0 ? PartFoliage(p,root,up,soft) : p;
                [branch] if(contact.y>0) pressed = Browse(pressed,root,(int)contact.y);
                [branch] if(spoil>=0) pressed=UnderSpoil(pressed,root,spoil);
                float3 change = (pressed-p)*mobile;
                p += change;
                tilt += (change-up*dot(change,up))/max(.15,lift*scale);
            }
            // The dry apron stays barren even after the well runs dry.
            if (_OilSeep.w>0 && tree==0)
            {
                oil = OilDamage(root,hue);
                p = lerp(p,root,smoothstep(0,1,oil));
            }
            return p;
        }

        float Vein(float2 uv)
        {
            float u = abs(uv.x);
            return (uv.y-.17*u-.046*u*u)*13 + .071*sin(uv.y*62);
        }

        void Coverage(float2 pixel, float weight)
        {
            // Both meshes see the same threshold in each pass. Intermediate
            // detail owns the upper part of the interval, its neighbours the lower.
            if (abs(weight)>=1) return;
            float threshold = frac(52.982 * frac(dot(floor(pixel),float2(.06711,.00584))));
            clip(abs(weight) - (weight<0 ? 1-threshold : threshold) - .0001);
        }

        // A near fern, counted from 32 on. Its leaflets crowd towards the tip, and each
        // has a length and an angle of its own. Returns the same as Leaflet.
        float3 FernLeaflet(float2 uv, float blade)
        {
            float pairs = floor(blade)-32, u = abs(uv.x);
            float s = (uv.y*(.72+.28*uv.y)-.17*u*(1-.35*u))*pairs+(uv.x<0 ? .5 : 0);
            float h = frac(sin(floor(s)*12.99+(uv.x<0 ? 37 : 0)+frac(blade)*78.23)*4375.85);
            float across = frac(s)-.5-(frac(h*61.7)-.5)*.62*u;
            u = min(1,u/(.66+.34*h));
            return float3(2*abs(across),1.22*pow(u+.05,.30)*pow(1-u,.55),h);
        }

        // Leaflets alternate along the midrib and sweep towards its tip. Returns
        // the distance from the leaflet's own rib, its half width and a hash.
        float3 Leaflet(float2 uv, float blade)
        {
            if (blade>=32) return FernLeaflet(uv,blade);
            float pairs = floor(blade), u = abs(uv.x);
            float s = uv.y*pairs-.12*pairs*u+(uv.x<0 ? .5 : 0);
            float h = frac(sin(floor(s)*12.99+(uv.x<0 ? 37 : 0)+frac(blade)*78.23)*4375.85);
            u = min(1,u/(.80+.20*h));
            return float3(2*abs(frac(s)-.5),1.36*pow(u+.05,.35)*pow(1-u,.60),h);
        }

        // Paired pinnules taper from a shared midrib. Offset the two
        // ranks so light passes between each pair and its neighbour.
        float2 Plume(float2 uv, bool coarse)
        {
            float u=abs(uv.x);
            float v=uv.y*(coarse ? 10 : 8)-u*(.91+.53*u)+(uv.x>0?.41:0);
            float cell=floor(v);
            float reach=frac(.61803*cell+(uv.x>0?.11:.53));
            float q=saturate((cell+.72)/(coarse ? 10 : 8));
            float t=u/(.12+(.72+.19*reach)*4*q*(1-q));
            float edge=.83-.35*t-.25*t*t;
            float width=abs(2*frac(v)-1);
            return float2(edge-width,min(1,t));
        }

        // Two pointed petals of Knotbloom that part towards their tips. Returns the
        // place across the nearer one and the distance to its edge.
        float2 KnotPetal(float2 uv)
        {
            float t = frac(uv.y)*(uv.x<0 ? 1 : 1.12), u = abs(uv.x);
            float wide = .46*(.34+.66*sin(PI*min(.80,.10+.8*t)))*sqrt(saturate(1-t*t*t));
            u -= .20+.28*t;
            return float2(u/max(.02,wide),wide-abs(u));
        }

        // Half the width of a Keepnut leaf along its length, within the kite of its mesh.
        float KeepLeaf(float t) { return pow(saturate(sin(PI*saturate(t))),.85); }

        // One oval leaf from a to b, positive inside.
        float KeepBlade(float2 p, float2 a, float2 b, float wide)
        {
            float2 d = b-a; p -= a;
            float l = dot(d,d);
            return 1-Sq(2*dot(p,d)/l-1)-Sq((p.x*d.y-p.y*d.x)/wide)/l;
        }

        // A far wedge stands for a sprig. Its triangle spans x from 4 to 6 at the
        // outer end and meets at 5 in the root. Only leaf tips come near the sides,
        // with notches between them, so the triangle itself never is the outline.
        // Few large leaves, because a wedge is often no more than 15 pixels wide.
        float KeepBough(float2 uv, float2 w, float blade)
        {
            // Half the wedges are mirrored. p has one scale in both directions.
            float2 p = float2((uv.x-5)*(frac(blade*7.3)<.5 ? -.5 : .5),frac(uv.y));
            float leaf = KeepBlade(p,float2(0,.02),float2(.02,.58),.045);
            leaf = max(leaf,KeepBlade(p,float2(0,.48),float2(.06,.99),.10));
            leaf = max(leaf,KeepBlade(p,float2(0,.50),float2(-.40,.90),.085));
            leaf = max(leaf,KeepBlade(p,float2(.03,.56),float2(.43,.97),.08));
            leaf = max(leaf,KeepBlade(p,float2(.02,.24),float2(-.235,.56),.075));
            leaf = max(leaf,KeepBlade(p,float2(0,.27),float2(.29,.67),.075));
            // Too small for single leaves, it is an oval that stays off the sides too.
            float cluster = 1-Sq(p.x/.28)-Sq((p.y-.66)/.34);
            return lerp(cluster,leaf,saturate(1.9-3.8*(w.y+.8*w.x)));
        }

        // The square spans -1..1 across and .01 to .99 along the blade.
        float2 KeepnutDisk(float2 uv)
        {
            return float2(uv.x,(uv.y-14.5)/.49);
        }

        void Margin(float2 pixel, float3 uv, float leaf, float blade)
        {
            Coverage(pixel,uv.z);
            if (blade==-2 || blade==-3)
            {
                if (blade==-2 && uv.x>1 && uv.y<=1)
                    clip(2.48*uv.y*(1-uv.y)+.13-abs(uv.x-3));
                return;
            }
            if (blade==-1) return; // A closed lichen rim has its own contour.
            if (blade<=-4)
            {
                if (blade==-4 || blade==-7)
                {
                    // The second feather resolves as narrow swept blades.
                    // Fade the gaps before their pitch drops below a pixel.
                    float2 w=fwidth(uv.xy);
                    float u=abs(uv.x);
                    float gap=saturate(1.53-8*w.y-1.7*w.x);
                    float2 pin=Plume(uv.xy,blade==-7);
                    clip(max(.042-u,lerp(.61-u,pin.x,gap)));
                }
                return;
            }
            float pairs = floor(blade);
            float2 w = fwidth(uv.xy);
            // Notches follow the spaces between lateral veins in all passes.
            float phase = Vein(uv.xy), grain = fwidth(phase);
            [branch] if (pairs>1.5)
            {
                // Close the gaps as they approach one pixel, at equal cover.
                float gap = saturate(1.9-1.8*(pairs<32 ? pairs : pairs-32)*(w.y+.12*w.x));
                float3 l = Leaflet(uv.xy,blade);
                clip(max(lerp(.84-abs(uv.x),l.y-l.x,gap),.04-abs(uv.x)));
                return;
            }
            if (pairs>.5)
            {
                // Only Knotbloom counts past two: petals, half moons and hearts.
                // Keepnut follows them with its leaf and its nut.
                float t = frac(uv.y);
                if (uv.y>=14)
                {
                    float2 disk = KeepnutDisk(uv.xy);
                    clip(1-dot(disk,disk));
                }
                else if (uv.y>=12) clip(uv.x>3 ? KeepBough(uv.xy,w,blade) : KeepLeaf(t)-abs(uv.x));
                else if (uv.y>=10) clip(1-uv.x*uv.x-4*(t-.5)*(t-.5));
                else if (uv.y>=4 && uv.y<6) clip(1-Sq(uv.x*.5+.5)-Sq(2*t-1));
                else if (uv.y>=2 && uv.y<4) clip(KnotPetal(uv.xy).y);
                return;
            }
            float serration = 1-smoothstep(.22,.49,abs(frac(phase)-.5));
            float lobes = .5 + .5*sin(uv.y*29 + uv.x*2);
            float depth = (.051+.26*lobes*lobes) * (1-saturate(grain*1.6));
            clip(1 - abs(uv.x)*leaf - depth*serration);
        }
        ENDHLSL

        Pass
        {
            Name "Leaf"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"

            #include "CloudShadow.hlsl"
            #include "SurfaceBRDF.hlsl"
            #include "Snow.hlsl"

            struct Plant
            {
                float4 positionCS : SV_POSITION;
                float3 p : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 uv : TEXCOORD2;
                float3 local : TEXCOORD3;
                float seed : TEXCOORD4;
                half3 condition : TEXCOORD5; // age fading, surface frost, ribbon turn
                float4 crown : TEXCOORD6; // outward normal, shelter
                nointerpolation float blade : TEXCOORD7;
                half4 tint : COLOR;
                nointerpolation int spoil : TEXCOORD9;
                half lying : TEXCOORD8; // snow on the ground at its foot
                nointerpolation half willow : TEXCOORD10;
            };

            // Only the colour pass expands the four coincident tip vertices.
            // The first part of each cycle is spent collecting a hanging bead.
            void TipDrop(inout Plant o)
            {
                float load = _FloraDrift.z;
                float distanceToEye = distance(_WorldSpaceCameraPos,o.p);
                float phase = frac(_AirMass.z*.24 + o.seed + dot(o.local,float3(7.13,3.61,4.25)));
                float age = max(0,phase-.947)/.24;
                float radius = .0047*smoothstep(.08,.86,phase)*(1-smoothstep(.16,.22,age));
                radius *= smoothstep(.06,.66,load)*(1-smoothstep(4,10,distanceToEye));
                o.p += _FloraWind.xyz*(.19*age*age) - _FloraUp.xyz*(.74*radius+4.9*age*age);
                o.uv.y += 3;
                float2 corner = o.uv.xy*float2(1,1.18+age*1.28);
                o.p += (UNITY_MATRIX_V[0].xyz*corner.x + UNITY_MATRIX_V[1].xyz*corner.y)*radius;
                o.tint.a = -1;
            }

            Plant Vert(Bud v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Plant o = (Plant)0;
                Harm harm;
                o.condition.xy = Unfurl(v,harm);
                bool thin = Thin(v);
                float hue, oil, ribbon;
                float3 tilt;
                o.p = Bend(v,harm,o.uv.z,hue,oil,tilt,o.spoil,ribbon);
                o.condition.z = ribbon;
                if (thin) o.uv.z = 1;
                o.normal = BentNormal(v.normal,tilt);
                o.uv.xy = v.blade.xy;
                // Keep the parallel veins but skip yellow leaf transmission
                // and random hue shifts on wax and red bank shoots.
                bool wax = _WorldVariant==2 && (v.joint.w==3.25 || v.joint.w==3.5);
                o.blade = wax ? 1 : v.crown.w;
                float3 outward = float3(v.crown.y,sqrt(saturate(1-dot(v.crown.yz,v.crown.yz))),v.crown.z);
                if (v.crown.w==-2 || v.crown.w==-3)
                    outward = SafeNormalize(v.pos*float3(1,2.60,1));
                o.crown = float4(BentNormal(outward,tilt),v.crown.x);
                o.willow = _WorldVariant==0 && v.joint.w<.5;
                o.local = v.pos;
                o.seed = hue*23.87+v.joint.z*3.73;
                o.tint = half4(SRGBToLinear(v.color.rgb),v.color.a);
                if (_OilSeep.w>0)
                {
                    // Yellowing leaves give way to dull, dry stubble.
                    half3 straw = lerp(half3(.30,.245,.056),half3(.115,.084,.043),oil);
                    o.tint.rgb = lerp(o.tint.rgb,straw,saturate(1.65*oil));
                }
                // Each root's yaw is a fixed random pair. Neighbours differ in
                // vigour and in how much they lean towards yellow.
                float3 face = TransformObjectToWorldDir(float3(1,0,0));
                if (!wax) o.tint.rgb *= (1+hue*half3(1.4,.5,-.4))*(1+.17*dot(face,_FloraNorth.xyz))
                    *(1+dot(face,_FloraEast.xyz)*half3(.24,.05,-.16));
                if (v.blade.y < 0) TipDrop(o);
                o.positionCS = TransformWorldToHClip(o.p);
                // Vesper's Tidewillows and Rainferns shed snow even in a cold spell.
                bool shedsSnow = _WorldVariant==0 && v.joint.w<1.5;
                [branch] if (!shedsSnow && SnowAbout(AirTangent(o.p).xz))
                    o.lying = SnowDepth(ReadSnow(ArcPoint(AirTangent(o.p).xz)/_SphereOrigin.w+float3(0,1,0),_WorldVariant),
                        -.6-.02*max(0,dot(_SnowPlane,float4(o.p,1))));
                return o;
            }

            // Perturb in screen derivatives so the relief follows each twisted
            // blade and stem without storing a second basis on every vertex.
            float3 Relief(float3 p, float3 n, float height)
            {
                float3 dx = ddx(p), dy = ddy(p);
                float3 a = cross(dy,n), b = cross(n,dx);
                float area = dot(dx,a);
                float3 slope = (ddx(height)*a + ddy(height)*b) * sign(area) / max(abs(area),1e-10);
                return SafeNormalize(n - slope*rsqrt(1 + 3*dot(slope,slope)));
            }

            // Recover the live blade metric from its deformed triangle.
            // Gravity projected into this basis changes direction as a frond
            // twists. The seed and catchment stay bound to the material UV.
            float2 Runoff(Plant i,float wet,float2 u,float2 v,float3 dx,float3 dy)
            {
                float det = u.x*v.y-u.y*v.x;
                float inv = sign(det)/max(1e-12,abs(det));
                float3 across = (dx*v.y-dy*u.y)*inv;
                float3 along = (dy*u.x-dx*v.x)*inv;
                float3 face = cross(across,along);
                float3 gravity = -_FloraUp.xyz;
                float2 flow = float2(dot(gravity,cross(along,face)),dot(gravity,cross(face,across)))
                            /max(1e-12,dot(face,face));
                float slope = saturate(length(across*flow.x+along*flow.y));
                float2 cells = float2(5,12);
                float2 grid = i.uv.xy*cells+i.seed;
                float3 random = frac(float3(floor(grid),i.seed)*float3(.1031,.1030,.0973));
                random += dot(random,random.yzx+33.33);
                random = frac((random.xxy+random.yzz)*random.zyx);
                float age = frac(_AirMass.z*(.19+.25*random.z)+random.y);
                float release = smoothstep(.13,.67,wet*slope+.15*_RainAmount);
                float slide = smoothstep(.47,.96,age)*release;
                float2 path = flow*cells;
                path /= max(.001,max(abs(path.x),abs(path.y)));
                float2 offset = frac(grid)-.5-.22*(random.xy-.5)-path*(slide*slide-.45*release)*.64;
                float3 delta = across*(offset.x/cells.x)+along*(offset.y/cells.y);
                float pixel = max(length(dx),length(dy));
                float size = (.0013+.0035*random.x)*sqrt(wet*smoothstep(.01,.52,age));
                size *= 1-smoothstep(.93,1,age);
                float3 downhill = SafeNormalize(across*flow.x+along*flow.y);
                float3 tail = delta-downhill*clamp(dot(delta,downhill),-.014*slide,0);
                float radius = length(delta);
                float aa = max(.00008,.49*pixel);
                float edge = 1-smoothstep(size-aa,size+aa,radius);
                float trail = (1-smoothstep(.0005,.0012+aa,length(tail)))*slide;
                float fade = smoothstep(.0006,.002,size)*(1-smoothstep(.0015,.005,pixel));
                float dome = sqrt(saturate(size*size-radius*radius));
                return float2(.84*dome+.00023*trail,edge+.35*trail)*fade;
            }

            // Two offset lattices tile the oblate crown with some 1500
            // rosettes per metre of radius. Each one has two nested whorls.
            // Fade towards their mean reflectance below the pixel footprint.
            float Rosette(float2 q,float3 local,float opened,inout float3 tint)
            {
                float4 fleck = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,local*3.9);
                q += .12*sin(.85*q.yx+.17*q.xy);
                float2 grid = float2(1,1.73205);
                float2 a = (frac(q/grid+.5)-.5)*grid;
                float2 b = (frac(q/grid)-.5)*grid;
                float2 petal = dot(a,a)<dot(b,b) ? a : b;
                float2 id = q-petal;
                float shift = frac(dot(frac(id*float2(.1031,.0973)),id.yx+33.33));
                float az = atan2(petal.y,petal.x+.00001)+shift*6.283;
                float r = length(petal);
                float span = lerp(.28,.54,opened)*(.93+.11*shift);
                float band = r/span;
                float edge = abs(frac(az*1.114+.1*band)-.5)*2;
                float inner = abs(frac((az+.37)*.7958-.16*band)-.5)*2;
                float ribs = lerp(inner,edge,smoothstep(.33,.46,band));
                float width = sqrt(saturate(1-ribs*ribs));
                float leaf = width*(1-smoothstep(.69,.98,band+.28*ribs*ribs));
                float core = 1-smoothstep(0,.21,band);
                float detail = 1-smoothstep(.065,.43,length(fwidth(q)));
                float ridge = 1-smoothstep(.01,.19,ribs);
                float skin = (.23+.92*leaf+.22*core+.28*ridge*leaf)*(.88+.24*shift);
                tint *= lerp(.62,skin,detail);
                tint += detail*leaf*ridge*float3(.018,.008,.006);
                return detail*(.003*leaf+.002*core+.0012*width*leaf+.0001*fleck.b);
            }

            half4 Frag(Plant i, FRONT_FACE_TYPE front : FRONT_FACE_SEMANTIC) : SV_Target
            {
                ClearVessel(i.p,i.spoil);
                if (i.tint.a < 0)
                {
                    Coverage(i.positionCS.xy,i.uv.z);
                    float r = dot(i.uv.xy,i.uv.xy);
                    clip(1-r);
                    float2 highlight = i.uv.xy-float2(-.24,.36);
                    float gleam = exp2(-17*dot(highlight,highlight));
                    return half4(GroundLight()*float3(.60,.75,.86)*(.12+.34*r*r+gleam),1);
                }
                Margin(i.positionCS.xy,i.uv,i.tint.a,i.blade);
                float3 n = SafeNormalize(i.normal) * IS_FRONT_VFACE(front,1,-1);
                float3 v = GetWorldSpaceNormalizeViewDir(i.p);
                float3 albedo = i.tint.rgb;
                float leaf = i.tint.a;
                float d = distance(_WorldSpaceCameraPos,i.p);
                // Negative shelter marks litter lying still. That on a cave floor
                // is always wet, the lighter value under the trees only in rain.
                float wet = i.crown.w<-.2 ? 1 : saturate(_FloraDrift.z)*(1-i.condition.y);
                float bead = 0;
                float relief;
                // Once a pixel spans several veins, retain the blade's pigment
                // instead of resolving a different glint at each camera step.
                float footprint = 2*d/max(1,_ScreenParams.y*abs(UNITY_MATRIX_P[1][1]));
                float coarse = smoothstep(.009,.066,footprint);
                // Litter keeps the leaflet pattern but receives no light through
                // a crown. The roof can block the sun completely.
                float pairs = floor(i.blade), id = i.blade>0 && i.crown.w>=0 ? frac(i.blade) : 0;
                float2 skin = i.uv.xy;
                float fold = 0;
                if (pairs>1.5)
                {
                    // Each leaflet repeats the blade at its own scale and turns
                    // a little out of the common plane.
                    float3 l = Leaflet(i.uv.xy,i.blade);
                    skin = float2(l.x,abs(i.uv.x)*.7);
                    fold = .0035*(1-l.x)+.011*(l.z-.5)*l.x;
                    albedo *= .80+.40*l.z;
                }
                if (id>0) albedo *= (.78+.44*id)*lerp(float3(1,1,1),float3(1.16,1.02,.78),frac(id*7.3));
                [branch] if (pairs==1)
                {
                    // A few millimetres of grass show parallel veins and little else.
                    float u = abs(i.uv.x), vein = 3.5*u, spacing = fwidth(vein);
                    float ribs = (1-smoothstep(.02,.09+spacing,abs(frac(vein)-.5)))*(1-saturate(spacing*2));
                    // Only the underside catches the pale streak. Keep the
                    // parallel veins visible across it as the gust passes.
                    albedo = lerp(albedo,float3(.69,.67,.32),
                        IS_FRONT_VFACE(front,0,1)*i.condition.z*(1-i.condition.x*.65));
                    albedo *= (.92+.22*u+.20*ribs)*(1-i.condition.x*.34*id);
                    relief = .0002*ribs;
                    [branch] if (skin.y>=2)
                    {
                        // Knotbloom has no veins to see. Its petals are cupped, its
                        // leaves lie smooth and its heart is a knot of small seeds.
                        albedo = i.tint.rgb;
                        relief = 0;
                        if (skin.y<4)
                        {
                            float2 petal = KnotPetal(skin);
                            relief = .0007*petal.x*petal.x;
                            albedo *= (.86+.14*petal.x*petal.x)*(skin.x<0 ? .93 : 1.05);
                        }
                        else if (skin.y>=14)
                        {
                            // Two green husks that part over a ribbed brown nut.
                            float2 disk = KeepnutDisk(skin);
                            float y = disk.y, u = abs(disk.x);
                            float room = sqrt(saturate(1-Sq(y)));
                            float gap = (room+.06)*smoothstep(.62,1,i.condition.x);
                            float shell = smoothstep(-.06,.06,gap-u)*step(.01,gap);
                            float rib = .5+.5*cos(17*skin.x/max(.2,room));
                            float lip = smoothstep(.20,.02,abs(u-gap-.05))*step(.01,gap);
                            albedo *= .80+.22*y+.45*lip;
                            albedo = lerp(albedo,SRGBToLinear(half3(.62,.37,.19))*(.45+.75*rib),shell);
                            // Shade the curved shell out to its rim on the flat quad.
                            albedo *= .52+.48*sqrt(saturate(1-dot(disk,disk)));
                            i.tint.rgb = lerp(i.tint.rgb,half3(.14,.05,.013),.55*smoothstep(.62,1,i.condition.x));
                            relief = .0022*lip+.0007*rib*shell;
                            id = 0;
                        }
                        else if (skin.y>=12)
                        {
                            float t = skin.y-12, u = abs(skin.x), side = 7*(t-.30*u);
                            float spacing = fwidth(side);
                            float ribs = (1-smoothstep(.02,.10+spacing,abs(frac(side)-.5)))*(1-saturate(spacing*2));
                            float spine = (1-smoothstep(.02,.07+fwidth(u),u))*(1-saturate(fwidth(u)*4));
                            albedo *= (.80+.36*id)*(1+.55*spine+.16*ribs);
                            relief = .0006*spine+.0003*ribs;
                        }
                        else if (skin.y>=10)
                        {
                            float grain = sin(skin.x*15)*sin(frac(skin.y)*30);
                            relief = .0005*grain;
                            albedo *= .8+.25*grain;
                        }
                    }
                }
                else if (i.blade==-2)
                {
                    if (skin.y>4) relief = Rosette(skin-64,i.local,i.condition.x,albedo);
                    else
                    {
                        float4 grain = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local*2.8);
                        if (skin.x<0)
                        {
                            // The dark wool below the individual rosettes.
                            albedo *= .44+.68*grain.r;
                            relief = .00046*grain.g;
                        }
                        else
                        {
                            float side = abs(skin.x-3);
                            float rib = 1-smoothstep(.01,.125,side);
                            float vein = skin.y*6-1.4*side+.13*sin(skin.y*15+side)+.04*grain.r;
                            float ribs = (1-smoothstep(.035,.12+fwidth(vein),abs(frac(vein)-.5)))*(1-saturate(fwidth(vein)*2));
                            float edge = smoothstep(.78,.99,side+.08*grain.g);
                            float flecks = smoothstep(.67,.91,grain.g);
                            albedo *= .91+.33*grain.b+.20*rib+.09*ribs+.24*edge;
                            albedo += (.002+.017*flecks+.010*edge)*float3(1,.74,.50);
                            relief = .00021*rib+.00009*ribs+.00007*grain.g;
                            n = SafeNormalize(lerp(n,i.crown.xyz,.25));
                        }
                    }
                    float frost = i.condition.y*smoothstep(.54,.87,SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local*17.5).r);
                    albedo = lerp(albedo,float3(.42,.43,.51),frost*.58);
                }
                else if (i.blade==-3)
                {
                    // The spent calyx darkens a small pit on each berry.
                    float pit = smoothstep(.955,1,skin.y);
                    albedo *= (.55+.55*skin.y)*(1-.83*pit);
                    relief = -.0014*pit;
                    bead = .29*(1-i.condition.y);
                }
                else if (i.blade==-1)
                {
                    // The exposed cortex stays wet after the sky clears.
                    wet = 1-i.condition.y;
                    float4 fleck = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local*5.7);
                    float4 pores = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local*21.3+fleck.gbr*.054);
                    float pit = 1-smoothstep(.04,.22,pores.b);
                    float rim = smoothstep(.82,.99,max(abs(skin.x),skin.y));
                    albedo *= .63+.48*fleck.a+.32*pores.r-.28*pit;
                    albedo += float3(.058,.041,.026)*(rim*.48+smoothstep(.66,.81,fleck.g+.17*pores.b));
                    albedo *= lerp(1.26,.75,wet);
                    relief = (.00077*fleck.a+.00038*(pores.r-pit))*(1-.40*wet);
                }
                else if (i.blade==-5)
                {
                    // Fibre follows the felted jacket. The windward edges
                    // of last year's scales retain pale threads and ice.
                    float4 mat=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local*float3(1.4,.51,1.4));
                    float4 fleece=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,
                        i.local*float3(4.4,.93,4.4)+.08*mat.ara);
                    float4 felt=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,
                        i.local*float3(9,2,9)+.07*fleece.bag);
                    float thread=smoothstep(.21,.53,fleece.r*.55+felt.a*.59);
                    float lip=smoothstep(.36,.67,mat.g*.49+fleece.b*.74);
                    float moss=(1-smoothstep(.07,.34,skin.y))*smoothstep(.31,.61,mat.a*.58+fleece.r*.72);
                    albedo*=.55+.52*thread+.8*lip;
                    albedo+=float3(.047,.031,.016)*felt.r;
                    albedo=lerp(albedo,float3(.086,.107,.035)*(.42+thread+felt.b),.7*moss);
                    relief=.0012*(thread+.59*felt.b)+.0038*lip;
                }
                else if (leaf > .5)
                {
                    float4 cells = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local*2.47);
                    float4 spots = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local*11.37+cells.ara*.072);
                    float u = abs(skin.x);
                    float vein = Vein(skin)+cells.a*.087;
                    if (i.blade==-4 || i.blade==-7)
                    {
                        float2 pin=Plume(skin,i.blade==-7);
                        vein=pin.x;
                        float silk=smoothstep(.48,.89,pin.y);
                        float edge=1-smoothstep(0,.16+fwidth(pin.x),pin.x);
                        albedo*=1+silk*float3(.37,.24,.13)+edge*.29;
                        albedo+=.010*silk;
                        // Rime gathers on exposed edges first, leaving
                        // pockets of olive pigment under the glaze.
                        float rime=i.condition.y*smoothstep(.27,.86,
                            .46*spots.r+.33*cells.g+.4*edge+.25*silk);
                        albedo=lerp(albedo,float3(.39,.61,.73),.64*rime);
                        fold=.0008*pin.x+.0007*rime;
                    }
                    float spacing = fwidth(vein);
                    float ribs = (1-smoothstep(.013,.053+spacing,abs(frac(vein)-.5)))*(1-saturate(spacing*2));
                    float aa = fwidth(u);
                    float spine = (1-smoothstep(.01,.037+aa,u))*(1-saturate(aa*6));
                    float rim = smoothstep(.74,.99+aa,u);
                    float network = 1-smoothstep(.014,.054+fwidth(spots.b),spots.b);
                    float freckles = smoothstep(.56,.85,cells.g+.17*spots.r)*smoothstep(.5,.88,spots.a);
                    float dryPatch = i.condition.x*smoothstep(.50,.86,cells.r+.29*spots.b+.17*rim);
                    float marrow = .75*spine+.38*ribs+.19*network;
                    albedo *= .63 + .20*u + .4*cells.a + .25*spots.r;
                    albedo += (.45*marrow+.16*rim)*(albedo+.016)*float3(.92,.99,.55);
                    albedo = lerp(albedo,float3(.115,.062,.02),.6*freckles);
                    albedo *= 1-dryPatch*float3(.28,.48,.53);
                    relief = .00048*(marrow+cells.a*.73+spots.a*.21) + .0007*spine + fold;
                    float2 du = ddx(i.uv.xy), dv = ddy(i.uv.xy);
                    float3 dx = ddx(i.p), dy = ddy(i.p);
                    [branch] if (d<8 && wet>.02)
                    {
                        float2 drop = Runoff(i,wet,du,dv,dx,dy)*(1-smoothstep(3,8,d));
                        relief += drop.x;
                        bead = saturate(drop.y);
                    }
                }
                else if (i.blade==-.25)
                {
                    // One volume in tree space keeps plates continuous where roots
                    // cross the trunk and keeps cracks the same size as roots taper.
                    float4 slow = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local*.41);
                    float3 q = i.local+float3(.11,.16,.11)*(slow.gbg-.5);
                    float4 plate = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,q*float3(1.7,.72,1.7));
                    float4 flake = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,q*float3(4.3,2.3,4.3)+.05*plate.gbg);
                    float4 rough = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local*13.7);
                    float furrow = 1-smoothstep(.03,.38+fwidth(plate.b),plate.b);
                    float split = 1-smoothstep(.01,.17+fwidth(flake.b),flake.b);
                    float lichen = smoothstep(.56,.76,slow.g*.62+rough.r*.24+plate.g*.16)*(1-furrow);
                    albedo *= (1.02+.34*flake.g+.22*rough.a)*(1-.70*furrow)*(1-.30*split);
                    albedo += float3(.075,.085,.037)*lichen;
                    relief = .017*(1-furrow)+.004*(flake.g-split)+.0012*rough.r;
                }
                else
                {
                    float3 q = i.local*float3(3,.47,3);
                    float4 bark = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,q*.63);
                    float4 scales = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,q*1.28+bark.ara*.038);
                    float4 rough = SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,i.local*13.7);
                    float split = 1-smoothstep(.008,.105+fwidth(scales.b),scales.b);
                    float ridges = smoothstep(.19,.62,bark.g+.22*scales.a);
                    float lichen = smoothstep(.53,.75,bark.a*.61+rough.r*.24+scales.g*.18);
                    albedo *= (.49 + .68*ridges + .34*rough.a)*(.97-.57*split);
                    albedo += float3(.105,.119,.052)*lichen;
                    relief = .006*(ridges-.60*split+.54*scales.g+.21*rough.r);
                }
                n = Relief(i.p,n,relief*(1-coarse));
                albedo = lerp(albedo,i.tint.rgb,coarse*.86);
                albedo *= 1-.16*wet-.21*bead;
                float3 up = _FloraUp.xyz;
                float shelter = abs(i.crown.w);
                [branch] if (i.lying>.004)
                {
                    // It weighs on whatever faces up, less inside a crown and in wind.
                    float load = i.lying*(1-.7*shelter)*(1-.35*_SnowUp.w)
                        *lerp(1,SnowSky(i.p,false),_Snow.z);
                    float lump = SAMPLE_TEXTURE3D_LOD(_WeatherVolume,sampler_WeatherVolume,i.local*3.1,log2(max(1,footprint*200))).g;
                    // On a dense closed crown, snow bridges the gaps between
                    // buds. It lies on the shoulder rather than each leaf.
                    bool cap = i.blade==-2 || i.blade==-3;
                    float3 slope = cap ? SafeNormalize(i.crown.xyz) : n;
                    float held = smoothstep(.30,.62,load*1.35*smoothstep(.12,.70,dot(slope,up))+(lump-.5)*.9)*saturate(load*10);
                    if (cap) n = SafeNormalize(lerp(n,slope,held*.96));
                    albedo = lerp(albedo,SnowTint,held);
                }
                // A crown scatters light as one body. Blades keep part of their
                // own slope up close, and yield to that body with distance.
                float3 body = id>0 ? SafeNormalize(lerp(n,SafeNormalize(i.crown.xyz),lerp(.38,.80,coarse))) : n;
                float3 color = albedo * GroundLight() * (.17+.44*(.5+.5*dot(body,up))) * (1-.76*shelter)
                             * lerp(float3(.80,.90,.97),float3(.86,1,.62),shelter);
                // Seen from below, a leaf is lit by the sky behind it.
                if (id>0 || i.blade==-4 || i.blade==-7)
                    color += LeafGlow(albedo)*GroundLight()*(.62*saturate(.2-dot(n,up))*(1-shelter));
                float smoothness = lerp(.21,.40,leaf)+wet*lerp(.19,.17,leaf);
                smoothness = lerp(lerp(smoothness,.91,bead),i.blade==-4 || i.blade==-7 ? .71 : .24,i.condition.y);
                float glint = saturate(dot(reflect(-v,n),up));
                color += GroundLight()*float3(.17,.25,.34)*bead*glint*glint;
                DielectricSurface surface = Dielectric(n,v,smoothness,lerp(.039,.021,wet));
                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(screenUV,false);
                color *= ao.indirectAmbientOcclusion;
                float4 shadow = TransformWorldToShadowCoord(i.p,false);
                Light sun = GetMainLight(shadow,i.p,half4(1,1,1,1),true,false);
                sun.shadowAttenuation *= CloudBeam(i.p);
                // Past the shadow map the crown still shades its own far side.
                float away = dot(i.crown.xyz,sun.direction), unmapped = GetMainLightShadowFade(i.p);
                float depth = shelter*saturate(.85-.75*away)*lerp(.5,3.6,unmapped);
                // Sky shelter misses the long way through a willow to its far side.
                depth += 3*i.willow*unmapped*saturate(.5-away);
                sun.shadowAttenuation *= exp2(-depth);
                // Leaves overhead pass on part of what they intercept.
                if (id>0) sun.shadowAttenuation = max(sun.shadowAttenuation,.28*(1-shelter));
                float gloss = (1-.8*shelter)*(1-.92*coarse);
                color += (id>0 ? LeafLight(sun,surface,n,body,v,albedo,gloss) : SurfaceLight(sun,surface,n,v,albedo,leaf))
                       * ao.directAmbientOcclusion;
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData = (InputData)0;
                    inputData.positionWS = i.p;
                    inputData.normalizedScreenSpaceUV = screenUV;
                    // The hand lamp meters against solid ground behind the leaves.
                    // Limit incident light here, before the veins, gloss and shadows
                    // are applied. In full sun the beam adds only a little fill.
                    float daylight = smoothstep(.15,1.5,sun.color.g * saturate(_LocalSun.x * 3));
                    float ceiling = lerp(2.5,.16,daylight);
                    uint lightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light lamp = GetAdditionalLight(lightIndex,i.p,half4(1,1,1,1),true);
                        float peak = Max3(lamp.color.r,lamp.color.g,lamp.color.b) * lamp.distanceAttenuation;
                        lamp.distanceAttenuation *= ceiling / max(ceiling,peak);
                        color += (id>0 ? LeafLight(lamp,surface,n,body,v,albedo,gloss) : SurfaceLight(lamp,surface,n,v,albedo,leaf))
                               * ao.directAmbientOcclusion;
                    LIGHT_LOOP_END
                #endif
                // Keep the contact ground's fog on the nearest row. In clear air
                // let successive willow silhouettes pick up at most 6% haze.
                // _FrontRain.z is the density used by the URP fog blend.
                float grove = .25*i.willow*smoothstep(14,70,d);
                float fogDepth = max(d*.71,grove/max(.000001,_FrontRain.z));
                float3 lit = BlendDistanceFogColorFromEyeDepth(color,fogDepth,unity_FogColor.rgb);
                float extinction = max(d*_MarineFog.w*.71,grove);
                return half4(DigLight(ExteriorAir(lit,i.p,d,1-exp(-min(36,extinction*extinction))),i.p,d),1);
            }
            ENDHLSL
        }

        HLSLINCLUDE
        struct Depth
        {
            float4 positionCS : SV_POSITION;
            float4 uv : TEXCOORD0;
            float3 normal : TEXCOORD1;
            float3 p : TEXCOORD2;
            nointerpolation float blade : TEXCOORD3;
            nointerpolation int spoil : TEXCOORD4;
        };

        half4 DepthFrag(Depth i) : SV_Target
        {
            ClearVessel(i.p,i.spoil);
            Margin(i.positionCS.xy,i.uv.xyz,i.uv.w,i.blade);
            return i.positionCS.z;
        }

        Depth DepthVert(Bud v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            Harm harm;
            Unfurl(v,harm);
            bool thin = Thin(v);
            Depth o;
            float hue, oil, ribbon;
            float3 tilt;
            o.uv = float4(v.blade.xy,0,v.color.a);
            o.p = Bend(v,harm,o.uv.z,hue,oil,tilt,o.spoil,ribbon);
            if (thin) o.uv.z = 1;
            o.blade = v.crown.w;
            o.positionCS = TransformWorldToHClip(o.p);
            o.normal = BentNormal(v.normal,tilt);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ShadowVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection, _LightPosition;

            Depth ShadowVert(Bud v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Harm harm;
                Unfurl(v,harm);
                bool thin = Thin(v);
                Depth o;
                float hue, oil, ribbon;
                float3 tilt;
                o.uv = float4(v.blade.xy,0,v.color.a);
                float3 p = Bend(v,harm,o.uv.z,hue,oil,tilt,o.spoil,ribbon);
                if (thin) o.uv.z = 1;
                o.blade = v.crown.w;
                o.p = p;
                float3 n = BentNormal(v.normal,tilt);
                o.normal = n;
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDir = normalize(_LightPosition-p);
                #else
                    float3 lightDir = _LightDirection;
                #endif
                if (dot(n,lightDir)<0) n = -n;
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p,n,lightDir)));
                return o;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            ENDHLSL
        }

        // The desktop renderer requests a depth and normals prepass for SSAO.
        // Use the same deformed vertices and leaf margins as the colour pass.
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthVert
            #pragma fragment NormalFrag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

            half4 NormalFrag(Depth i, FRONT_FACE_TYPE front : FRONT_FACE_SEMANTIC) : SV_Target
            {
                ClearVessel(i.p,i.spoil);
                Margin(i.positionCS.xy,i.uv.xyz,i.uv.w,i.blade);
                float3 n = SafeNormalize(i.normal) * IS_FRONT_VFACE(front,1,-1);
                return half4(PackNormalWSToTexture(n),0);
            }
            ENDHLSL
        }
    }
}

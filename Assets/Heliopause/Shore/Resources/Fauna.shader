Shader "Heliopause/Fauna"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        UNITY_INSTANCING_BUFFER_START(Herd)
            UNITY_DEFINE_INSTANCED_PROP(float4,_FaunaMotion)
            UNITY_DEFINE_INSTANCED_PROP(float4,_FaunaVariation)
            UNITY_DEFINE_INSTANCED_PROP(float4,_FaunaAttention)
            UNITY_DEFINE_INSTANCED_PROP(float4,_FaunaPosture)
            UNITY_DEFINE_INSTANCED_PROP(float4,_FaunaImpact)
            UNITY_DEFINE_INSTANCED_PROP(float4,_FaunaGrowth)
            UNITY_DEFINE_INSTANCED_PROP(float4,_FaunaFoot0)
            UNITY_DEFINE_INSTANCED_PROP(float4,_FaunaFoot1)
            UNITY_DEFINE_INSTANCED_PROP(float4,_FaunaFoot2)
            UNITY_DEFINE_INSTANCED_PROP(float4,_FaunaFoot3)
            UNITY_DEFINE_INSTANCED_PROP(float4,_FaunaFoot4)
            UNITY_DEFINE_INSTANCED_PROP(float4,_FaunaFoot5)
        UNITY_INSTANCING_BUFFER_END(Herd)

        struct Skin
        {
            float3 p : POSITION;
            float3 n : NORMAL;
            half4 tint : COLOR;
            float4 joint : TEXCOORD0; // pivot and anatomy group
            float4 bend : TEXCOORD1;  // knee and foot index, or neck range
            float4 end : TEXCOORD2;   // ankle and joint influence
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Surface
        {
            float4 positionCS : SV_POSITION;
            float3 p : TEXCOORD0;
            float3 n : TEXCOORD1;
            float3 local : TEXCOORD2;
            float4 seed : TEXCOORD3;
            float3 up : TEXCOORD4;
            float2 age : TEXCOORD5;
            half4 tint : COLOR;
        };

        float2 RotatePair(float2 v,float angle)
        {
            float s,c;
            sincos(angle,s,c);
            return float2(v.x*c-v.y*s,v.y*c+v.x*s);
        }

        float4 Goal(int index)
        {
            float4 target=UNITY_ACCESS_INSTANCED_PROP(Herd,_FaunaFoot0);
            if(index==1) target=UNITY_ACCESS_INSTANCED_PROP(Herd,_FaunaFoot1);
            else if(index==2) target=UNITY_ACCESS_INSTANCED_PROP(Herd,_FaunaFoot2);
            else if(index==3) target=UNITY_ACCESS_INSTANCED_PROP(Herd,_FaunaFoot3);
            else if(index==4) target=UNITY_ACCESS_INSTANCED_PROP(Herd,_FaunaFoot4);
            else if(index==5) target=UNITY_ACCESS_INSTANCED_PROP(Herd,_FaunaFoot5);
            return target;
        }

        // Shortest-arc rotation keeps the radius of a limb on a lateral step.
        float3 AlignBone(float3 v,float3 axis,float angle)
        {
            float3 turn=cross(axis,v);
            return v+turn+cross(axis,turn)*rcp(max(.01,1+angle));
        }

        void Stride(Skin v,float rest,float3 sway,inout float3 p,inout float3 n)
        {
            float4 sole=Goal((int)v.bend.w);
            float3 hip=v.joint.xyz,knee=v.bend.xyz,ankle=v.end.xyz;
            float3 h=hip+sway, foot=sole.xyz+float3(0,ankle.y,0);
            float3 dir=foot-h, femur=knee-hip, shin=ankle-knee;
            float reach=max(length(dir),.01);
            dir/=reach;
            float along=.5*(reach+(dot(femur,femur)-dot(shin,shin))/reach);
            float spread=sqrt(max(.0002,dot(femur,femur)-along*along));
            float3 original=SafeNormalize(ankle-hip);
            float3 pole=femur-original*dot(femur,original);
            pole.x+=sign(hip.x)*.138*rest;
            float3 k=h+dir*along+SafeNormalize(pole-dir*dot(pole,dir))*spread;
            k.y=max(k.y,sole.y+.102*rest);
            // Spread the fold over more skin as the calf meets the haunch.
            float bend=.105+.13*rest;
            float lower=1-smoothstep(knee.y-bend,knee.y+bend,v.p.y);
            float heel=1-smoothstep(ankle.y+.01,ankle.y+.085,v.p.y);
            float3 u=SafeNormalize(femur), a=SafeNormalize(k-h);
            float3 w=SafeNormalize(shin), b=SafeNormalize(foot-k);
            float3 thighP=h+AlignBone(v.p-hip,cross(u,a),dot(u,a));
            float3 calfP=foot+AlignBone(v.p-ankle,cross(w,b),dot(w,b));
            float3 thighN=AlignBone(n,cross(u,a),dot(u,a));
            float3 calfN=AlignBone(n,cross(w,b),dot(w,b));
            float3 pad=v.p-ankle, padN=n;
            pad.xz=RotatePair(pad.xz,-sole.w);
            padN.xz=RotatePair(padN.xz,-sole.w);
            float3 posed=lerp(lerp(thighP,calfP,lower),foot+pad,heel);
            p=lerp(p,posed,v.end.w);
            n=lerp(n,lerp(lerp(thighN,calfN,lower),padN,heel),v.end.w);
        }

        Surface Pose(Skin v)
        {
            UNITY_SETUP_INSTANCE_ID(v);
            float4 motion=UNITY_ACCESS_INSTANCED_PROP(Herd,_FaunaMotion);
            float4 individual=UNITY_ACCESS_INSTANCED_PROP(Herd,_FaunaVariation);
            float4 focus=UNITY_ACCESS_INSTANCED_PROP(Herd,_FaunaAttention);
            float4 posture=UNITY_ACCESS_INSTANCED_PROP(Herd,_FaunaPosture);
            float4 fall=UNITY_ACCESS_INSTANCED_PROP(Herd,_FaunaImpact);
            float4 growth=UNITY_ACCESS_INSTANCED_PROP(Herd,_FaunaGrowth);
            bool hunter=focus.w>3.5;
            float young=growth.x, old=growth.y;
            float stalk=growth.z*(1-fall.y), pounce=growth.w*(1-fall.y);
            float3 coatPosition=v.p;
            // Growth changes head-to-body ratio and crown development without
            // shifting leg anchors or separating the skin across joints.
            if(young>0)
            {
                if(v.joint.w>.5 && v.joint.w<1.5)
                {
                    float3 skull=hunter?float3(0,.97,1.125):lerp(float3(0,1.37,1.088),float3(0,.865,.958),individual.z);
                    if(focus.w==2 && v.joint.w<1.1)
                    {
                        float bud=young*smoothstep(1.54,1.61,v.p.y);
                        v.p=lerp(v.p,float3(sign(v.p.x)*.076,1.544,1.086),.81*bud);
                    }
                    float head=young*smoothstep(.28,.92,v.end.w);
                    v.p+=(v.p-skull)*float3(.23,.19,.11)*head;
                    v.p.z-=head*.06*smoothstep(skull.z,skull.z+.31,v.p.z);
                }
                if(v.joint.w<.5 && individual.z>.5 && !hunter)
                    v.p.y-=young*.76*max(0,v.p.y-.98);
                if(v.joint.w==2) v.p.z+=young*.16*v.end.w*(v.joint.z-v.p.z);
            }
            float rest=lerp(smoothstep(.067,1,posture.x),.31,fall.y);
            float active=1-fall.y;
            float steer=clamp(posture.y*.44,-1,1);
            float phase=motion.x, run=motion.y, alarm=motion.w;
            float watch=(hunter?alarm:max(alarm,focus.x))*active;
            float feed=motion.z*(1-watch)*(1-rest)*active;
            float arid=individual.z;
            float clock=individual.w;
            float travel=smoothstep(.015,.37,posture.w)*active;
            // Weight settles over the supporting feet, rising during flight.
            float support=phase-PI*(.5+(1-arid)/3);
            float breath=individual.w*(1.8+individual.y*.55)+individual.x*29;
            float scan=clock*(.75+.43*focus.z)+individual.y*17;
            float sampling=.5+.5*sin(1.93*scan);
            float3 sway=float3(.021*sin(phase)*travel*(1-.48*run),
                .008*sin(breath)*active-(.022+.008*run)*cos(2*support)*travel,0);
            // The shoulders descend first. The hindquarters follow once
            // the feet have reached their folded stance under the trunk.
            float station=v.joint.w>2.5?v.joint.z:v.p.z;
            sway.y-=rest*lerp(.608,.535,arid)+.071*sin(PI*rest)*station*active;
            sway.x+=travel*(steer*.075+posture.z*.047)*(.67+.39*station);
            if(hunter)
            {
                float shoulders=smoothstep(-.52,.57,station);
                float gather=sin(phase+.36)*run*travel;
                sway.y+=lerp(.042,-.052,shoulders)*gather;
                sway.y-=stalk*lerp(.138,.247,shoulders);
                sway.y+=.285*pounce-.041*feed+.035*rest;
                sway.z+=.156*pounce*shoulders+.033*gather*(2*shoulders-1);
            }
            float3 p=v.p+sway, n=v.n;
            if(v.joint.w>2.5)
            {
                Stride(v,rest,sway,p,n);
                if(hunter)
                {
                    // The scapula rolls under the hide. Blend its upper edge
                    // into the rib cage while keeping the elbow independent.
                    float3 shoulder=SafeNormalize(float3(v.p.x,v.p.y-.89,.85*(v.p.z-v.joint.z)));
                    n=lerp(n,shoulder,.94*smoothstep(.615,.891,v.p.y));
                }
            }
            else if(v.joint.w>.5)
            {
                float3 delta=v.p-v.joint.xyz;
                float pitch,yaw;
                if(v.joint.w<1.5)
                {
                    // The listener turns toward the disturbance. At ease each
                    // ear can also swivel independently of the line of sight.
                    if(v.joint.w>1.12)
                    {
                        float side=sign(v.p.x);
                        float3 root=hunter?float3(side*.123,1.08,1.062):float3(side*.118,1.482,1.02);
                        float3 ear=v.p-root;
                        float twitch=Pow4(saturate(sin(scan*1.7+side*1.64)));
                        float lift=side*(.22*watch+.19*twitch*sin(17*scan)-.09*feed);
                        float turn=side*(.50*watch+.13*sin(scan+side))-.27*focus.y*watch;
                        if(hunter)
                        {
                            lift-=side*(.36*stalk+.39*pounce+.32*run);
                            turn-=side*(.38*stalk+.35*pounce);
                        }
                        lift=lerp(lift,side*.42,fall.y);
                        turn*=active;
                        ear.xy=RotatePair(ear.xy,lift);
                        ear.xz=RotatePair(ear.xz,turn);
                        n.xy=RotatePair(n.xy,lift);
                        n.xz=RotatePair(n.xz,turn);
                        delta=root+ear-v.joint.xyz;
                    }
                    else if(hunter)
                    {
                        if(v.joint.w>1.05)
                        {
                            float chew=feed*(.28-.18*cos(clock*8.5));
                            float gape=.06*run+.31*pounce+chew;
                            float2 hinge=float2(.875,1.109);
                            delta.yz=hinge+RotatePair(v.p.yz-hinge,gape)-v.joint.yz;
                            n.yz=RotatePair(n.yz,gape);
                        }
                    }
                    else
                    {
                        // Short bites in groups, then a pause to raise the
                        // muzzle. Only the flexible lower jaw follows the bite.
                        float bite=clock*(9.7+2.9*focus.z)+individual.x*31;
                        float hinge=lerp(1.28,1.011,arid);
                        float seam=lerp(1.166-.20*(v.p.z-1.42),.773+.011*cos(19*v.p.z),arid);
                        float jaw=feed*smoothstep(hinge,hinge+.097,v.p.z)
                                  *(1-smoothstep(seam-.034,seam+.013,v.p.y));
                        float opening=(.5-.5*cos(bite))*smoothstep(.08,.47,sampling);
                        delta.y-=jaw*opening*lerp(.027,.036,arid);
                        delta.x+=jaw*sin(bite)*.009;
                    }
                    pitch=(v.bend.w-.087*(1-sampling))*feed-(.23-.102*travel)*watch
                          +.018*sin(breath+.3)+.018*travel*cos(2*support-.4)+rest*.296;
                    yaw=(.105+.118*feed+.095*watch)*sin(scan)+.045*sin(3.1*scan)
                        -(.57*watch*(1-.52*travel)+.46*feed)*focus.y-.27*steer;
                    pitch+=old*.088*(1-feed)-young*.04;
                    if(hunter)
                    {
                        // Keep the line of sight on the quarry as the body
                        // coils. Feeding uses forceful short pulls of the jaw.
                        pitch=(.054+.035*sin(scan))*(1-stalk)-.055*run+.123*stalk
                              +.028*sin(breath)+.044*rest+.10*pounce;
                        pitch=lerp(pitch,.724+.054*sin(clock*4.25),feed);
                        yaw=.11*sin(scan)*(1-stalk)*(1-run)-.23*steer-.29*focus.y+.055*sin(clock*5)*feed;
                    }
                }
                else
                {
                    pitch=.09*sin(breath+v.end.w*2)+watch*.2+rest*.34;
                    yaw=.31*sin(breath-2*v.end.w)+.15*travel*sin(phase);
                    if(hunter)
                    {
                        pitch=.075*sin(scan-1.3*v.end.w)+.143*rest+.192*run+.041*stalk+.06*pounce;
                        yaw=.25*sin(breath-2*v.end.w)+.43*steer-.84*rest;
                    }
                }
                bool head=v.joint.w<1.5;
                pitch=lerp(pitch,head?.32:.16,fall.w);
                yaw=lerp(yaw,fall.x*(head?-.235:.58),fall.w);
                pitch*=v.end.w;
                yaw*=v.end.w;
                delta.yz=RotatePair(delta.yz,pitch);
                delta.xz=RotatePair(delta.xz,yaw);
                n.yz=RotatePair(n.yz,pitch);
                n.xz=RotatePair(n.xz,yaw);
                p=v.joint.xyz+delta+sway;
            }
            else
            {
                float chest=1-smoothstep(.15,.65,abs(p.z));
                p.x*=1+.022*chest*sin(breath)*active;
                // Only the unsupported sail lifts. The back remains bonded
                // to the shoulders while the animal flares its crest.
                float sail=hunter?0:arid*active*smoothstep(.96,1.29,v.p.y);
                p.y+=sail*(.093*watch-.057*feed+.012*sin(breath+4*v.p.z));
                p.x+=sail*(.015*sin(3*scan+5*v.p.z)+.041*watch*focus.y);
            }
            // The soft underside flattens against the ground as it bears weight.
            float contact=max(0,.04-p.y);
            if(v.joint.w<.5) p.y+=6.25*contact*contact*rest;
            if(fall.z>0)
            {
                // Pivot from the belly onto the flank. Compress only the soft
                // tissue and folded appendages that meet the support plane.
                float flank=hunter?.268:lerp(.319,.211,arid);
                float pivot=hunter?.725:lerp(.78,.59,arid);
                p.xy=RotatePair(p.xy,-fall.x*fall.z);
                p.xy+=sin(fall.z)*float2(-fall.x*pivot,flank);
                n.xy=RotatePair(n.xy,-fall.x*fall.z);
                float width=clamp(.22*fall.z,.0001,.055);
                float depth=1-p.y/width;
                if(depth>0) p.y=width/(1+depth+depth*depth);
            }
            Surface o;
            o.p=TransformObjectToWorld(p);
            o.positionCS=TransformWorldToHClip(o.p);
            o.n=TransformObjectToWorldNormal(n);
            o.local=coatPosition;
            o.age=growth.xy;
            o.seed=float4(individual.xyz,focus.w);
            o.up=TransformObjectToWorldDir(float3(0,1,0));
            o.tint=half4(SRGBToLinear(v.tint.rgb),v.tint.a);
            return o;
        }

        half4 Depth(Surface i) : SV_Target { return i.positionCS.z; }
        ENDHLSL

        Pass
        {
            Name "Hide"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Pose
            #pragma fragment Pigment
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "../../Shaders/MarineSky.hlsl"
            #include "../../Shaders/CloudShadow.hlsl"
            #include "../../Shaders/SurfaceBRDF.hlsl"
            float _RainAmount;

            half4 Pigment(Surface i) : SV_Target
            {
                float3 n=SafeNormalize(i.n);
                float3 v=GetWorldSpaceNormalizeViewDir(i.p);
                float d=distance(_WorldSpaceCameraPos,i.p);
                float desert=i.seed.z, hide=i.tint.a;
                float3 q=float3(abs(i.local.x),i.local.yz);
                float3 shift=float3(.09,.32,.13)*i.seed.x;
                // Pigment follows the undeformed skin so markings stay fixed
                // when the head turns or the legs stretch into the next step.
                float4 coat=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,q*float3(.6,.42,.73)+shift);
                float4 scale=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,q*float3(4,5,3)+shift);
                float4 grain=SAMPLE_TEXTURE3D(_WeatherVolume,sampler_WeatherVolume,q*float3(38,35,14));
                float markings=q.z*(5.2+2*i.seed.y)+q.y*1.8+.41*coat.r+.083*scale.g;
                // The archipelago grazer has fine, longitudinal tide marks.
                // Broad, pale saddle markings follow the frostback ridges.
                if(i.seed.w>3.5) markings=q.z*(3.12+i.seed.y)+q.y*.76+.46*coat.g+.08*scale.r;
                else if(i.seed.w>1.5) markings=desert>.5 ? q.z*2.7+.23*coat.g
                    : q.y*(6.2+i.seed.y)+sin(q.z*4.7)*.49+.16*coat.r;
                float band=abs(frac(markings)-.5);
                float mask=1-smoothstep(.021,.112+fwidth(markings),band);
                float mantle=smoothstep(.25,.82,q.y+.06*coat.g)*(1-smoothstep(.98,1.32,q.z));
                float fleck=smoothstep(.61,.82,scale.r*.7+coat.a*.44);
                float shell=1-smoothstep(.017,.123+fwidth(scale.b),scale.b);
                float wet=saturate(_RainAmount);
                float3 albedo=i.tint.rgb*lerp(1,float3(1.18,.99,.8)*(.72+.53*i.seed.x),hide);
                float mantleShade=1-.45*mask*mantle-.21*shell*desert;
                if(i.seed.w>3.5)
                {
                    float shoulder=1-smoothstep(.71,1.27,abs(q.z));
                    float bars=1-smoothstep(.044,.186+fwidth(markings),band);
                    mantleShade=1-.62*bars*shoulder*smoothstep(.42,.95,q.y);
                    // Carry the same underlying pigment across shoulder and thigh.
                    float outer=smoothstep(.136,.224,q.x)*smoothstep(.648,.786,q.y)*shoulder;
                    float3 undercoat=lerp(float3(.142,.087,.068),float3(.035,.055,.091),smoothstep(.83,1.099,q.y));
                    albedo=lerp(albedo,undercoat,outer);
                    float stripe=abs(q.y-(.981+.058*sin(6*q.z)+.026*coat.g));
                    float blaze=(1-smoothstep(.022,.057,stripe))*smoothstep(-.66,.27,q.z)*(1-smoothstep(.72,.89,q.z));
                    albedo=lerp(albedo,float3(.40,.119,.046),.72*blaze);
                    albedo*=lerp(float3(.79,.99,1.28),float3(1.33,.96,.72),i.seed.y);
                    fleck*=.26;
                }
                float3 mottled=albedo*(.66+.44*coat.r+.29*grain.g+.14*scale.a)*mantleShade;
                mottled+=float3(.245,.195,.12)*fleck*(.17+.55*mantle)*(1-.4*smoothstep(6,22,d));
                if(i.age.x>0)
                {
                    // Pale nursery spots fade as the adult bars come in.
                    float2 cells=q.zy*float2(6.3,8.1)+.32*coat.gr+i.seed.xy;
                    cells.x+=frac(.5*floor(cells.y))*.85;
                    float spot=length(frac(cells)-.5);
                    float footprint=min(.13,fwidth(spot));
                    float maskSpots=(1-smoothstep(.084-footprint,.22+footprint,spot))*mantle;
                    maskSpots*=1-smoothstep(10,37,d);
                    float3 fawn=mottled*float3(1.24,1.06,.81)+float3(.051,.029,.009);
                    mottled=lerp(mottled,lerp(fawn,float3(.76,.58,.33),.83*maskSpots),i.age.x);
                }
                if(i.age.y>0)
                {
                    float face=smoothstep(.83,1.36,q.z+.13*scale.r);
                    float back=smoothstep(.89,1.34,q.y+.22*coat.g);
                    float silver=saturate(.12+.63*face+.4*back);
                    float3 ash=dot(mottled,float3(.24,.66,.1))*float3(1.11,1.13,1.17)+.16+.055*grain.g;
                    mottled=lerp(mottled,ash,silver*i.age.y);
                }
                albedo=lerp(albedo,mottled,hide)*(1-.17*wet*hide);
                float relief=(grain.a*.00054+scale.g*.0011-shell*desert*.0016)*hide;
                if(i.seed.w>3.5) relief*=.43;
                float3 dx=ddx(i.p), dy=ddy(i.p), tx=cross(dy,n), ty=cross(n,dx);
                float denom=dot(tx,dx);
                n=SafeNormalize(n-(tx*ddx(relief)+ty*ddy(relief))*sign(denom)/max(abs(denom),1.e-8));
                float sky=.67+.33*dot(n,i.up);
                float3 color=albedo*GroundLight()*(.235+.39*sky)*float3(.76,.88,1);
                color+=GroundLight()*float3(.15,.22,.3)*(1-hide)*Pow4(1-saturate(dot(n,v)));
                DielectricSurface surface=Dielectric(n,v,lerp(.89,.265+.18*wet,hide),.034);
                float2 screenUV=GetNormalizedScreenSpaceUV(i.positionCS);
                AmbientOcclusionFactor ao=GetScreenSpaceAmbientOcclusion(screenUV,false);
                color*=ao.indirectAmbientOcclusion;
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.p,false),i.p,half4(1,1,1,1),true,false);
                sun.shadowAttenuation*=CloudBeam(i.p);
                color+=SurfaceLight(sun,surface,n,v,albedo,0)*ao.directAmbientOcclusion;
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    InputData inputData=(InputData)0;
                    inputData.positionWS=i.p;
                    inputData.normalizedScreenSpaceUV=screenUV;
                    uint lightCount=GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light lamp=GetAdditionalLight(lightIndex,i.p,half4(1,1,1,1),true);
                        color+=SurfaceLight(lamp,surface,n,v,albedo,0)*ao.directAmbientOcclusion;
                    LIGHT_LOOP_END
                #endif
                if(_MarineFog.w<=0) return half4(color,1);
                float3 lit=BlendDistanceFogColorFromEyeDepth(color,d*.71,unity_FogColor.rgb);
                float extinction=d*_MarineFog.w*.71;
                return half4(ExteriorAir(lit,i.p,d,1-exp(-min(36,extinction*extinction))),1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Shadow
            #pragma fragment Depth
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            float3 _LightDirection, _LightPosition;
            Surface Shadow(Skin v)
            {
                Surface o=Pose(v);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDir=SafeNormalize(_LightPosition-o.p);
                #else
                    float3 lightDir=_LightDirection;
                #endif
                o.positionCS=ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.p,o.n,lightDir)));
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
            #pragma vertex Pose
            #pragma fragment Depth
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Pose
            #pragma fragment Normals
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            half4 Normals(Surface i) : SV_Target { return half4(PackNormalWSToTexture(SafeNormalize(i.n)),0); }
            ENDHLSL
        }
    }
}

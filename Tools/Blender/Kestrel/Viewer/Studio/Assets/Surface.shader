Shader "Kestrel/Surface"
{
 Properties
 {
   _Tone("A",Vector)=(1,1,1,1)
   _Tint("B",Vector)=(1,1,1,1)
   _Surface("Finish",Vector)=(0,0,0,0)
   _Grain("Scale",Vector)=(0,0,0,0)
   _Glass("Glass",Float)=0
   _Floor("Apron",Float)=0
   _Station("Hangar",Float)=0
   _Mirror("Reflection",2D)="gray" {}
   _Src("Source",Float)=1
   _Dst("Destination",Float)=0
   _ZWrite("Depth",Float)=1
   _Cull("Cull",Float)=0
   _BaseMap("Base",2D)="white" {}
   _BumpMap("Bump",2D)="bump" {}
   _BaseColor("Color",Color)=(1,1,1,1)
 }
 SubShader
 {
    Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
    Pass
    {
       Name "Finish"
       Tags {"LightMode"="UniversalForwardOnly"}
       Cull Off
       Blend [_Src] [_Dst]
       ZWrite [_ZWrite]
       HLSLPROGRAM
       #pragma target 4.5
       #pragma vertex Vert
       #pragma fragment Frag
       #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
       #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
       #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
       #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
       #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
       CBUFFER_START(UnityPerMaterial)
       float4 _Tone,_Tint,_Surface,_Grain;
       float _Glass,_Floor,_Station;
       CBUFFER_END
       TEXTURE2D(_Mirror); SAMPLER(sampler_Mirror);
       struct V{float4 pos:SV_POSITION;float3 p:TEXCOORD0;float3 n:TEXCOORD1;};
       V Vert(float3 p:POSITION,float3 n:NORMAL)
       {
           V o;o.p=TransformObjectToWorld(p);o.pos=TransformWorldToHClip(o.p);o.n=TransformObjectToWorldNormal(n);return o;
       }
       float noise(float3 p)
       {
           float3 f=frac(p);f=f*f*(3-2*f);
           float3 i=floor(p);
           float a=dot(i,float3(1,57,163));
           float4 b=a+float4(0,1,57,58);
           float4 g=lerp(frac(sin(b)*41313.139),frac(sin(b+163)*41313.139),f.z);
           return lerp(lerp(g.x,g.y,f.x),lerp(g.z,g.w,f.x),f.y);
       }
       float panel(float3 d,float3 axis,float w,float h,float rough)
       {
           float3 z=normalize(axis),x=normalize(cross(z,float3(0,1,0))),y=cross(x,z);
           float2 uv=abs(float2(dot(d,x),dot(d,y)))/max(.001,dot(z,d));
           float2 uv2=uv-float2(w,h);
           return (1-smoothstep(-rough*.27,.005+rough*.95,max(uv2.x,uv2.y)))/(1+rough*3.2);
       }
       float3 studio(float3 d,float r)
       {
           float3 col=lerp(float3(.027,.039,.048),float3(.14,.206,.267),smoothstep(-.08-r*.2,.06+r*.25,d.y));
           col+=float3(.71,.86,1)*(.25*pow(saturate(1-abs(d.y-.115)),6));
           col+=float3(3.1,2.9,2.7)*panel(d,float3(-.72,.89,-.55),1.75,.22,r);
           col+=float3(1.4,1.8,2.1)*panel(d,float3(.34,.38,.85),2.3,.13,r);
           col+=float3(2.2,1.9,1.5)*panel(d,float3(.82,.45,-.16),.17,.62,r);
           return col;
       }
       float wash(float3 p,float3 n,float3 lamp)
       {
           float3 d=lamp-p;
           return (.18+max(0,dot(n,normalize(d))))/(.55+dot(d,d));
       }
       float shadowBlob(float2 p,float2 centre,float2 axes){float2 d=(p-centre)*axes;return exp2(-dot(d,d));}
       half4 Frag(V i):SV_Target
       {
          float3 p=i.p,eye=GetCameraPositionWS(),v=normalize(eye-p);
          if(_Station>.5)
          {
              if(p.y>9.07 && abs(eye.y)>8.98 && max(abs(p.x),abs(p.z))<31) discard;
              if(length(eye.xz)>21 && dot(p.xz,normalize(eye.xz))>13) discard;
          }
          float3 n=normalize(i.n);
          n=dot(v,n)<0?-n:n;
          float nv=saturate(dot(n,v));
          float3 refl=reflect(-v,n);
          float fres=pow(1-nv,5);
          if(_Glass>.5)
          {
              float outside=smoothstep(.92,1.15,max(max(abs(eye.x)/11.5,abs(eye.z)/3.7),abs(eye.y-3.45)/1.68));
              float edge=lerp(.12,.445,outside)+.51*fres;
              float3 skin=studio(refl,.10)*float3(.8,.94,1);
              float3 color=lerp(float3(.015,.054,.086)*_Tone.xyz,skin,.32+.32*fres);
              return half4(color,edge);
          }
          Light key=GetMainLight(TransformWorldToShadowCoord(p));
          float sh=key.shadowAttenuation;
          float oc=1;
          #ifdef _SCREEN_SPACE_OCCLUSION
          oc=GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.pos),false).indirectAmbientOcclusion;
          #endif
          if(_Floor>.5)
          {
             float2 coord=p.xz;
             float2 h=float2(coord.x,abs(coord.y));
             float shade=1-.67*shadowBlob(coord,float2(.8,.5),float2(.093,.246));
             float mark=shadowBlob(h,float2(-8.78,2.37),float2(1.24,1.5))+shadowBlob(h,float2(9.52,3.77),float2(1.24,1.5));
             shade*=1-.85*mark;
             float grain=noise(float3(coord*.95,0))*.6+noise(float3(coord*8,1))*.28+noise(float3(coord*50,0))*.12;
             float3 floor=float3(.113,.144,.166)*(.80+.48*grain)*(.74+.26*sh);
             float2 uv=GetNormalizedScreenSpaceUV(i.pos);
             float2 bump=float2(noise(float3(coord*4,0)),noise(float3(coord*8,4)))-.5;
             float depth=smoothstep(.15,.47,nv);
             float3 mirror=SAMPLE_TEXTURE2D_LOD(_Mirror,sampler_Mirror,uv+bump*float2(.0045,.011),1.3+grain*2.5).rgb;
             floor=lerp(floor,mirror,(.235*(1-depth)+.029)*saturate(.13+1.5*grain));
             floor+=studio(refl+float3(0,(grain-.5)*.21,0),.39)*(.025+.12*fres);
             float3 far=float3(.271,.345,.422)+float3(.40,.33,.25)*pow(saturate(dot(refl,normalize(float3(-.84,.14,-.62)))),5);
             return half4(lerp(floor*shade*oc,far,smoothstep(12,122,length(coord))),1);
          }
          float metal=_Surface.x,r=_Surface.y,coat=_Surface.z;
          float3 base=_Tone.rgb;
          if(any(_Grain.xyz>0))
          {
             float3 pos=p*_Grain.xyz;
             float fade=saturate(1-.65*length(fwidth(pos)));
             float q=lerp(.5,noise(pos)*.80+noise(pos*3.25)*.20,fade);
             base=lerp(_Tone.rgb,_Tint.rgb,saturate((q-.21)*1.68));
             r+=r*(q-.5)*.64;
          }
          float3 warm=float3(1,.873,.735),cool=float3(.76,.92,1);
          float3 lamp=float3(1,.65,.39)*(
              wash(p,n,float3(-8.26,4.59,0))+
              wash(p,n,float3(-4.9,4.31,-1.1))+
              wash(p,n,float3(-2.4,4.13,1.3))+
              wash(p,n,float3(2.9,4.01,0))+
              wash(p,n,float3(6.1,4.1,0))+
              wash(p,n,float3(8.75,4.1,0)));
          lamp*=smoothstep(1.98,2.6,p.y)*(1-smoothstep(2.45,3.36,abs(p.z)));
          float3 sky=lerp(float3(.151,.153,.155),float3(.55,.65,.76),saturate(.48+.49*n.y));
          float facing=saturate(dot(key.direction,n));
          float3 light=warm*facing*.71*sh;
          float3 hemi=sky+light+cool*.24*saturate(dot(n,normalize(float3(.45,.3,.83))))+lamp*.78;
          float3 reflectance=lerp(float3(.042,.042,.042),base,metal);
          float3 environment=studio(refl,r);
          float3 spec=lerp(reflectance,float3(1,1,1),fres)*environment;
          float indoor=(1-smoothstep(3,4,abs(p.z)))*(1-smoothstep(4,4.65,p.y))*smoothstep(2,2.25,p.y);
          spec*=lerp(1,.38,indoor);
          float lobe=pow(saturate(dot(refl,key.direction)),lerp(490,12,sqrt(saturate(r))));
          spec+=warm*reflectance*lobe*1.6*sh;
          spec+=studio(refl,.1)*coat*(.038+.15*fres);
          float3 c=base*(1-metal*.89)*hemi+spec;
          c*=lerp(.23,1,oc);
          c+=base*_Surface.w;
          if(_Station>.5)
          {
              if(_Surface.w>0) c=_Tone.rgb*_Surface.w*lerp(.95,.58,smoothstep(-.4,26,p.y));
              if(_Surface.w>0 && abs(p.x)<31 && abs(p.z)<31)c=_Tone.rgb*1.26;
          }
          return half4(c,1);
       }
       ENDHLSL
    }
    UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    UsePass "Universal Render Pipeline/Lit/DepthOnly"
    UsePass "Universal Render Pipeline/Lit/DepthNormals"
 }
}

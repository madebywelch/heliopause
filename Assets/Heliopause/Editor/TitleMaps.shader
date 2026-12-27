// Draws the prepared pictures of the title for TitleMaps.cs. Following the cloud
// back through its own wind is what bends it into fronts and spirals.
Shader "Hidden/Heliopause/Title maps"
{
    SubShader
    {
        ZTest Always ZWrite Off Cull Off
        HLSLINCLUDE
        #pragma target 4.5
        #pragma vertex Vert
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../Shaders/TerrainNoise.hlsl"
        #include "../Shaders/TitleAir.hlsl"
        float4 _Strip; // first row and height, of the whole picture
        float4 _Eddies[5], _Bends[5]; // place, reach, strength. turn, wind up, stretch, dryness
        struct Varyings { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
        Varyings Vert(uint id : SV_VertexID)
        {
            Varyings o;
            o.uv=float2(id==1 || id==2 || id==4 ? 1 : 0,_Strip.x+_Strip.y*(id==2 || id==4 || id==5 ? 1 : 0));
            o.pos=float4(o.uv*2-1,0,1);
            #if UNITY_UV_STARTS_AT_TOP
            o.pos.y=-o.pos.y;
            #endif
            return o;
        }
        float Sum(float3 p,int octaves,float gain)
        {
            float sum=0, weight=0, scale=1;
            for(int i=0;i<octaves;i++)
            {
                sum+=scale*Field(p);
                weight+=scale;
                scale*=gain;
                p=RotateBand(p)*2.03+float3(7.1,3.7,5.3);
            }
            return sum/weight;
        }
        ENDHLSL
        Pass // cloud: cover, height
        {
            HLSLPROGRAM
            #pragma fragment Frag
            // The strip is 48 degrees round and 24 across, and closes on itself.
            static const float Round=48;
            float3 Belt(float2 p) { float a=p.x*6.2831853/Round; return float3(cos(a)*Round/6.2831853,p.y,sin(a)*Round/6.2831853); }
            float Flow(float2 p) { return .95*Sum(Belt(p)*.40,3,.5)+.15*Sum(Belt(p)*1.9+9,3,.5); }
            float2 Apart(float2 p,float2 centre)
            {
                float2 d=p-centre;
                d.x-=Round*round(d.x/Round);
                return d;
            }
            float2 Wind(float2 p)
            {
                const float e=.01;
                float2 v=float2(Flow(p+float2(0,e))-Flow(p-float2(0,e)),Flow(p-float2(e,0))-Flow(p+float2(e,0)))/(2*e);
                for(int i=0;i<5;i++)
                {
                    float2 d=Apart(p,_Eddies[i].xy);
                    float r=length(d)+1e-4;
                    v+=float2(-d.y,d.x)/r*_Eddies[i].w*(r/_Eddies[i].z)*exp(.5-.5*r*r/(_Eddies[i].z*_Eddies[i].z))*1.4;
                }
                return v;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                float2 here=float2(i.uv.x*Round,i.uv.y*24+3.5), p=here;
                [loop] for(int s=0;s<90;s++)
                {
                    float2 middle=p-Wind(p)*.0065;
                    p-=Wind(middle)*.013;
                }
                float3 q=Belt(p);
                float broad=Sum(q*1.05+3,5,.55), torn=Sum(q*4.2+21,5,.60);
                float cover=0, height=0;
                for(int k=0;k<5;k++)
                {
                    float2 d=Apart(here,_Eddies[k].xy);
                    float2 bent=d+.62*(float2(Sum(Belt(here)*.75+31,3,.5),Sum(Belt(here)*.75+57,3,.5))-.5);
                    bent.y*=_Bends[k].z;
                    float r=length(bent), size=_Eddies[k].z;
                    float turn=atan2(bent.y,bent.x)*sign(_Eddies[k].w)-_Bends[k].x;
                    // One arm of a slow spiral. Far out it straightens into a front.
                    float wind=_Bends[k].y*log(clamp(r/size,.05,1.25))+.50*log(max(1,r/(1.25*size)));
                    float arm=frac((turn+wind)/6.2831853+.5)-.5;
                    float along=smoothstep(.12*size,.5*size,r)*(1-smoothstep(5.0*size,8.5*size,r));
                    float broadArm=lerp(.13,.030,smoothstep(.4*size,3.4*size,r));
                    // Sharp on the leading side, ragged and falling away behind.
                    float side=arm/broadArm;
                    float band=side>0 ? exp(-side*side*3.2) : exp(-side*side*.55);
                    float eye=exp(-r*r/(.20*size*size))*.75;
                    float mass=max(band*along,eye);
                    cover=max(cover,mass*(.30+1.35*torn)*(.35+1.25*broad)*_Bends[k].w);
                    height=max(height,mass*(.35+.65*torn));
                }
                return saturate(float4(cover,height,0,1));
            }
            ENDHLSL
        }
        Pass // tiling close detail: cells, fibres, mottle
        {
            HLSLPROGRAM
            #pragma fragment Frag
            float2 Wrap(float2 p,float n) { return p-n*floor(p/n); }
            float Value(float2 p,float n,float seed)
            {
                float2 i=floor(p), f=p-i;
                f=f*f*f*(f*(f*6-15)+10);
                #define C(o) HashCell(((uint)Wrap(i.x+o.x,n))*1597334677u+((uint)Wrap(i.y+o.y,n))*3812015801u+(uint)seed*2798796415u).x
                float4 h=float4(C(float2(0,0)),C(float2(1,0)),C(float2(0,1)),C(float2(1,1)));
                return lerp(lerp(h.x,h.y,f.x),lerp(h.z,h.w,f.x),f.y);
            }
            float Tile(float2 uv,float2 n,int octaves,float gain,float seed)
            {
                float sum=0, weight=0, scale=1;
                for(int k=0;k<octaves;k++)
                {
                    // Only square lattices wrap, so stretch the domain first.
                    sum+=scale*Value(uv*n.x,n.x,seed+k);
                    weight+=scale; scale*=gain; n*=2;
                }
                return sum/weight;
            }
            // Nearest and second nearest point.
            float2 Cells(float2 p,float n,float seed)
            {
                float2 base=floor(p), best=9;
                for(int y=-1;y<=1;y++) for(int x=-1;x<=1;x++)
                {
                    float2 c=base+float2(x,y);
                    float4 h=HashCell(((uint)Wrap(c.x,n))*1597334677u+((uint)Wrap(c.y,n))*3812015801u+(uint)seed*2798796415u+uint4(11,71,131,197));
                    float2 d=c+.1+.8*h.xy-p;
                    float l=length(d)*(1.25-.5*h.z);
                    if(l<best.x) best=float2(l,best.x); else best.y=min(best.y,l);
                }
                return best;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                float2 uv=i.uv;
                float2 bend=float2(Tile(uv,8,4,.5,3),Tile(uv,8,4,.5,17))-.5;
                float2 w=uv+.05*bend;
                float puffs=0;
                float2 a=Cells(w*26,26,5), b=Cells((w+.02*bend)*58,58,9), c=Cells(w*120,120,13);
                puffs=saturate(1.05-a.x*1.5)*.62+saturate(1.0-b.x*1.45)*.34+saturate(1-c.x*1.4)*.14;
                puffs*=.55+.9*Tile(uv,6,3,.55,29);
                // Strands drawn out along the wind.
                float2 lean=float2(uv.x+.09*bend.x,uv.y+.09*bend.y);
                float strands=0, weight=0;
                for(int k=0;k<4;k++)
                {
                    float n=6*pow(2,k);
                    float2 q=float2(lean.x*n,lean.y*n*4);
                    float2 lo=floor(q), f=q-lo; f=f*f*(3-2*f);
                    #define D(o) HashCell(((uint)Wrap(lo.x+o.x,n))*1597334677u+((uint)Wrap(lo.y+o.y,n*4))*3812015801u+(uint)(41+k)*2798796415u).x
                    float4 h=float4(D(float2(0,0)),D(float2(1,0)),D(float2(0,1)),D(float2(1,1)));
                    float g=pow(.6,k);
                    strands+=g*lerp(lerp(h.x,h.y,f.x),lerp(h.z,h.w,f.x),f.y);
                    weight+=g;
                }
                strands/=weight;
                return saturate(float4(puffs,strands,0,Tile(uv,16,6,.6,47)));
            }
            ENDHLSL
        }
        Pass // the dust and far stars, on a flat window of the sky ahead
        {
            HLSLPROGRAM
            #pragma fragment Frag
            float4 Frag(Varyings i) : SV_Target
            {
                float3 ray=normalize(float3((i.uv*2-1)*float2(.72,.40),1));
                // The band of the galaxy climbs the right side, above the edge.
                float3 pole=normalize(cross(normalize(float3(.30,.06,1)),normalize(float3(.50,.42,1))));
                float3 core=normalize(float3(.40,.22,1));
                float lat=dot(ray,pole), toward=dot(ray,core);
                float bulge=exp(-22*(1-toward));
                float3 p=ray*6.1+4;
                float3 bend=float3(Sum(p*1.3+11,4,.5),Sum(p*1.3+27,4,.5),Sum(p*1.3+43,4,.5))-.5;
                float rough=Sum(p+1.5*bend,7,.56)-.5;
                float wisps=Sum(RotateBand(p)*2.7+2.4*bend+9,7,.58)-.5;
                float edge=lat+.16*rough;
                float band=exp(-edge*edge*lerp(70,26,bulge));
                float lane=lat+.22*wisps-.02;
                float dust=(2.1*exp(-lane*lane*520)+3.4*saturate(1.7*wisps+.1))*band;
                float stars=band*(.30+1.0*bulge)*saturate(.55+2.2*rough);
                float3 far=lerp(float3(.72,.80,1),float3(1,.88,.72),saturate(.35+bulge))*stars*exp(-dust*float3(.75,1.05,1.5));
                // Dust lit from beyond glows a little, as dark warm brown.
                float glow=band*saturate(.12+1.6*rough+.7*wisps)*(.35+.65*bulge);
                float3 light=.55*far+float3(.40,.225,.12)*glow*.75;
                return float4(sqrt(saturate(light)),1);
            }
            ENDHLSL
        }
        Pass // what is left of the star's light by height and elevation
        {
            HLSLPROGRAM
            #pragma fragment Frag
            // Schueler's fit to the Chapman function. Grazing light crosses both
            // sides of the globe.
            float Column(float height,float mu,float scale)
            {
                float r=1+height, x=r/scale, c=sqrt(1.5708*x);
                float up=exp(-height/scale)*c/((c-1)*abs(mu)+1);
                if(mu>=0) return up*scale;
                float low=r*sqrt(1-mu*mu);
                return (2*exp(-max(-.6*scale,low-1)/scale)*sqrt(1.5708*low/scale)-up)*scale;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                float height=i.uv.x*i.uv.x*Lid, mu=lerp(LossSpan.x,LossSpan.y,i.uv.y), open=1;
                if(mu<0)
                {
                    float low=(1+height)*sqrt(1-mu*mu)-1, soft=max(.6*Km,Disc*-mu);
                    open=smoothstep(-soft,soft,low);
                }
                float3 depth=Rayleigh*Column(height,mu,HR)+Haze*Column(height,mu,HM)+
                    Ozone*max(0,Column(height,mu,OA)-Column(height,mu,OB));
                return float4(exp(-depth)*open,1);
            }
            ENDHLSL
        }
    }
}

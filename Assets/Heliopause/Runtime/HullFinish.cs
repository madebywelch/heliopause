using System;
using System.Threading.Tasks;
using UnityEngine;

namespace Heliopause
{
    // One table for the ship, hold, freight and trike. Paint is a dielectric
    // under a coat, metal is metal, and the shader wears one into the other.
    static class HullFinish
    {
        internal enum Kind { Paint, Glaze, Metal, Oxide, Rubber, Grit, Composite, Cloth, Hide, Veneer }

        // Where a surface lives decides how it ages.
        internal enum Place { Skin, Gear, Drive, Entry, Cabin, Hold, Case, Home, Machine, Bulkhead }

        internal const int Lozenges=4, Ribs=5;
        const int Peel=0, Brushed=1, Leather=2, Weave=3;
        // Pressed once and shared by every ship, like a packaged texture.
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static Texture2DArray relief;
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static Texture2D grunge;

        internal static Material Create(string name,Kind kind,Place place,Color low,Color high,
            float metal,float roughness,float coat)
        {
            var shader=Resources.Load<Shader>("HullSurface");
            if(!shader) throw new InvalidOperationException("Missing Resources/HullSurface.shader");
            Stamp();
            var m=new Material(shader){name=name,doubleSidedGI=true};
            bool conductor=kind is Kind.Metal or Kind.Oxide, machine=place==Place.Machine;
            bool rail=machine && name.EndsWith("Chromed brass",StringComparison.Ordinal);
            bool winding=machine && name.EndsWith("Annealed copper",StringComparison.Ordinal);
            // The export mixed metal into its paints. Keep the darker value
            // that gave them and drop the grey tint from their highlights.
            float pigment=conductor ? 1 : (1-.9f*metal)*(place==Place.Skin ? .9f : 1);
            if(conductor)
            {
                float level=.2126f*high.r+.7152f*high.g+.0722f*high.b;
                float target=kind==Kind.Oxide ? Mathf.Clamp(level,.045f,.09f) : Mathf.Max(level,.33f);
                pigment=target/Mathf.Max(level,.001f);
                // Blasted castings and varnished windings, dulled by heat.
                // Only fresh metal is as bright as the export made it.
                if(machine && kind==Kind.Metal)
                {
                    pigment*=.72f;
                    low=Color.Lerp(low,Color.white*level,.28f);
                    high=Color.Lerp(high,Color.white*level,.28f);
                }
            }
            // Only woven and grained goods show both dyes.
            if(kind is not (Kind.Cloth or Kind.Hide)) low=high=(low+high)*.5f;
            low*=pigment;
            high*=pigment;
            low.a=high.a=1;
            m.SetColor("_BaseColor",low.gamma);
            m.SetColor("_Tint",high.gamma);
            m.SetFloat("_Metallic",conductor ? 1 : 0);

            float lacquer=kind switch
            {
                // A second lobe doubles every lamp. Indoors, where forty of
                // them overlap, a tighter single lobe reads the same.
                Kind.Paint=>place is Place.Cabin or Place.Entry or Place.Home or Place.Machine or Place.Hold or Place.Bulkhead ? 0 : Mathf.Max(coat,.16f)*1.3f,
                Kind.Glaze=>.9f, Kind.Composite=>.5f, _=>0
            };
            // Drive finishes are the nacelles and lift fans. The engine room
            // belongs to the cabin.
            bool indoors=place is Place.Cabin or Place.Entry or Place.Hold;
            float body=kind switch
            {
                Kind.Paint=>Mathf.Clamp(roughness+(place is Place.Cabin or Place.Hold or Place.Bulkhead ? .14f : .12f),
                    place is Place.Skin or Place.Gear or Place.Drive ? .28f : .46f,.68f),
                Kind.Glaze=>Mathf.Clamp(roughness,.12f,.35f),
                // Handled and heated metal indoors loses its polish. A mirror
                // finish under strip lamps turns a whole room into highlights.
                Kind.Metal=>indoors ? Mathf.Clamp(roughness+.34f,.56f,.76f) : Mathf.Clamp(roughness,.16f,.5f),
                Kind.Oxide=>Mathf.Clamp(roughness+.06f,.3f,.55f),
                Kind.Rubber=>Mathf.Clamp(roughness+.16f,.62f,.85f),
                Kind.Grit=>Mathf.Clamp(roughness+.18f,.7f,.9f),
                Kind.Hide=>Mathf.Clamp(roughness,.42f,.65f),
                Kind.Cloth=>Mathf.Max(roughness,.82f),
                Kind.Veneer=>Mathf.Clamp(roughness-.08f,.26f,.5f),
                _=>roughness+.08f
            };
            // Working machinery is wiped with an oily rag, never waxed. Hands
            // keep the rail smooth and varnish the windings. The rest is dull.
            if(machine) body=kind switch
            {
                Kind.Metal=>rail ? .53f : winding ? .56f : Mathf.Clamp(roughness+.40f,.62f,.74f),
                Kind.Oxide=>.62f, Kind.Paint=>Mathf.Clamp(roughness+.34f,.60f,.72f), Kind.Rubber=>.78f, _=>body
            };
            m.SetFloat("_Smoothness",1-body);
            m.SetFloat("_ClearCoatMask",Mathf.Clamp01(lacquer));
            m.SetFloat("_ClearCoatSmoothness",kind==Kind.Glaze ? .95f : Mathf.Lerp(.80f,.92f,coat));

            var (slice,pitch,slope)=kind switch
            {
                Kind.Paint=>(Peel,2.2f,.02f), Kind.Glaze=>(Peel,1.6f,.022f),
                Kind.Metal=>(Brushed,2.2f,.13f), Kind.Oxide=>(Peel,6.5f,.10f),
                Kind.Rubber=>(Leather,4.3f,.20f), Kind.Grit=>(Peel,9f,.55f),
                Kind.Composite=>(Weave,1.6f,.10f), Kind.Hide=>(Leather,2.2f,.34f),
                Kind.Cloth=>(Weave,2.2f,.50f), _=>(Brushed,2.2f,.11f)
            };
            // Blasting leaves a grain under a millimetre. It shows at arm's
            // length and turns into plain roughness from any further away.
            if(rail) (pitch,slope)=(2.2f,.035f);
            else if(winding) (slice,pitch,slope)=(Peel,2.2f,.02f);
            else if(machine && kind==Kind.Metal) (slice,pitch,slope)=(Peel,30f,.07f);
            m.SetFloat("_Grain",slice);
            m.SetFloat("_Pitch",pitch);
            m.SetFloat("_Relief",slope);

            var (wear,soil)=place switch
            {
                Place.Skin=>(.50f,.42f), Place.Gear=>(.85f,.95f), Place.Drive=>(.55f,.55f), Place.Entry=>(.55f,.45f),
                Place.Cabin or Place.Bulkhead=>(.22f,.10f), Place.Machine=>(.60f,.85f), Place.Hold=>(.85f,.70f), Place.Case=>(1f,.50f),
                Place.Home=>(kind==Kind.Metal ? .34f : .30f,kind==Kind.Metal ? .48f : .74f), _=>(.75f,.60f)
            };
            if(kind is Kind.Rubber or Kind.Cloth or Kind.Hide or Kind.Veneer or Kind.Glaze || winding) wear=0;
            m.SetFloat("_Wear",wear);
            m.SetFloat("_Soil",soil);
            m.SetFloat("_Plating",place is Place.Skin or Place.Drive && kind==Kind.Paint ? 1 : 0);
            m.SetFloat("_Field",place is Place.Skin or Place.Drive ? 1 : 0);
            m.SetFloat("_Deck",place switch { Place.Hold or Place.Home=>1, Place.Entry=>.6f, Place.Cabin=>.18f, _=>0 });
            // Only the engine room's side of its bulkhead is dirty.
            m.SetFloat("_Oil",rail ? .4f : machine ? 1 : place==Place.Bulkhead ? -.45f : 0);
            m.SetFloat("_Shelter",place switch { Place.Cabin or Place.Machine or Place.Bulkhead=>.6f, Place.Entry=>.45f, Place.Hold=>.82f, Place.Case=>-.82f, _=>0 });
            return m;
        }

        internal static Color Rgb(uint hex) =>
            ((Color)new Color32((byte)(hex>>16),(byte)(hex>>8),(byte)hex,255)).linear;

        // Every opaque finish in KST1. A new export must choose a class here
        // instead of falling back to plastic.
        internal static Kind Classify(string name)
        {
            string finish=name[(name.LastIndexOfAny(new[]{'/','|'})+1)..].Trim();
            return finish switch
            {
                "opaline titanium" or "ablation shield" or "deep ocean enamel" or "ceramic hatches" or "burnished petrol"
                    or "Warm enamel" or "Deep marine lacquer" or "Bone porcelain" or "Enamel" or "Pearlescent ceramic"
                    or "Pearl ceramic" or "Smoked pearl" or "Deep petrol" or "Ceramic cladding" or "Smoked" or "Ebony"
                    =>Kind.Paint,
                "ceramic blackout" or "Porcelain" or "Vitreous china" or "Glaze"=>Kind.Glaze,
                "seam stainless" or "bright reveal" or "Satin titanium" or "Forged steel" or "Polished piston"
                    or "Hydraulic union" or "Nickel edge guard" or "Titanium lining" or "Brushed rail" or "Bronze bearing"
                    or "Nickel superalloy" or "Polished fasteners" or "Heat bluing" or "Bronze" or "Pewter" or "Aluminium"
                    or "Chromed brass" or "Brushed warm alloy" or "Annealed copper"=>Kind.Metal,
                "gunmetal" or "Anodized graphite" or "Anodized frame" or "Black anodic oxide" or "Thermal oxide"=>Kind.Oxide,
                "rubber" or "hairline" or "air gap" or "Socket lining" or "Bearing seals" or "Weather seal" or "Nitrile"
                    or "linoleum" or "Carbon throat"=>Kind.Rubber,
                "Carborundum tread" or "Mineral non-slip"=>Kind.Grit,
                "Carbon composite" or "Woven graphite"=>Kind.Composite,
                "Headlining" or "Wool" or "Cashmere" or "Linen" or "Atlantic" or "Graphite" or "Jacquard linen"=>Kind.Cloth,
                "Charcoal hide" or "Cognac" or "Moss" or "Fern"=>Kind.Hide,
                "Walnut" or "Floor" or "Ash" or "Smoked teak"=>Kind.Veneer,
                _=>throw new InvalidOperationException($"Classify the ship finish \"{name}\" in HullFinish")
            };
        }

        internal static Place Site(string name) =>
            name.StartsWith("K / ",StringComparison.Ordinal) ? Place.Skin :
            name.StartsWith("Entry",StringComparison.Ordinal) ? Place.Entry :
            name.Contains("/  Gear  /") ? Place.Gear : name.Contains("/  Drive  /") ? Place.Drive : Place.Cabin;

        // Machines share the export's cabin finishes. They age by what they are
        // part of, not by the name of the paint.
        internal static Place? Engineering(string part,string finish)
        {
            if(part.Contains("induction compressor") || part.Contains("Engineering drive bank") ||
                part.Contains("shield and bus") || part.Contains("Aft pressure casing") || part.Contains("Engineering passage")) return Place.Machine;
            // Tall white panels either side of the door.
            return part.Contains("acoustic door pocket") && finish.EndsWith("Warm enamel",StringComparison.Ordinal) ||
                part=="Kestrel joinery" && finish.EndsWith("Bone porcelain",StringComparison.Ordinal) ? Place.Bulkhead : null;
        }

        // Rendering layers pick the shadow maps a part of the hull is drawn in.
        // The hull shader takes light from every layer. Anything else keeps the
        // default layer and casts for every lamp.
        internal const uint Default=1, Lamplit=1<<5, Sunlit=1<<6, Merged=1<<7;

        // Six lamps and four sun cascades each used to draw every casting. The
        // skin cannot shade a cabin lamp, a fitting behind the last window
        // never meets the sun, and flush joints shade nothing.
        internal static uint Casts(string finish,Bounds part)
        {
            if(finish is "K / hairline" or "K / air gap") return 0;
            var place=Site(finish);
            float size=Mathf.Max(part.size.x,Mathf.Max(part.size.y,part.size.z));
            uint casts=0;
            if(place is Place.Entry or Place.Cabin && size>.12f) casts|=Lamplit;
            if(size>(place!=Place.Cabin ? .15f : part.max.z<-1.4f ? 1.5f : .3f)) casts|=Sunlit;
            return casts;
        }

        // Periodic gradient noise. The lattice wraps, so every tile is seamless.
        static float Noise(float x,float y,int px,int py,int seed)
        {
            int ix=Mathf.FloorToInt(x), iy=Mathf.FloorToInt(y);
            float fx=x-ix, fy=y-iy;
            float Corner(int cx,int cy)
            {
                uint h=(uint)(((ix+cx)%px+px)%px)*374761393u+(uint)(((iy+cy)%py+py)%py)*668265263u+(uint)seed*2246822519u;
                h=(h^(h>>13))*1274126177u;
                h^=h>>16;
                float gx=(h&0xffff)/32767.5f-1, gy=(h>>16)/32767.5f-1;
                return gx*(fx-cx)+gy*(fy-cy);
            }
            float u=fx*fx*fx*(fx*(fx*6-15)+10), v=fy*fy*fy*(fy*(fy*6-15)+10);
            return Mathf.Lerp(Mathf.Lerp(Corner(0,0),Corner(1,0),u),Mathf.Lerp(Corner(0,1),Corner(1,1),u),v);
        }

        static float Cloud(float u,float v,int period,int octaves,float gain,int seed)
        {
            float sum=0, amplitude=1;
            for(int i=0;i<octaves;i++,period*=2,amplitude*=gain) sum+=amplitude*Noise(u*period,v*period,period,period,seed+i);
            return sum;
        }

        // Distance to the nearest cell wall, for pores and creases.
        static float Cell(float x,float y,int period,int seed)
        {
            int ix=Mathf.FloorToInt(x), iy=Mathf.FloorToInt(y);
            float first=9, second=9;
            for(int j=-1;j<=1;j++)
            for(int i=-1;i<=1;i++)
            {
                uint h=(uint)((ix+i+period)%period)*2654435761u+(uint)((iy+j+period)%period)*1597334677u+(uint)seed;
                h=(h^(h>>15))*2246822519u;
                h^=h>>13;
                float dx=ix+i+(h&0xffff)/65536f-x, dy=iy+j+(h>>16)/65536f-y;
                float d=Mathf.Sqrt(dx*dx+dy*dy);
                if(d<first) { second=first; first=d; }
                else if(d<second) second=d;
            }
            return second-first;
        }

        // Rescale to a mean of one half and a fixed spread, so the shader's
        // thresholds do not depend on how a pattern was made.
        static void Level(float[] field,float spread)
        {
            double sum=0, squares=0;
            foreach(float f in field) { sum+=f; squares+=(double)f*f; }
            double mean=sum/field.Length, deviation=Math.Sqrt(Math.Max(1e-12,squares/field.Length-mean*mean));
            for(int i=0;i<field.Length;i++) field[i]=Mathf.Clamp01((float)(.5+(field[i]-mean)*spread/deviation));
        }

        // Hairlines a texel wide. A few long strokes and many short nicks.
        static float[] Strokes(int size,int count,float run,float spread,int seed)
        {
            var field=new float[size*size];
            var random=new System.Random(seed);
            for(int n=0;n<count;n++)
            {
                float x=(float)random.NextDouble()*size, y=(float)random.NextDouble()*size;
                float angle=((float)random.NextDouble()-.5f)*spread, bend=((float)random.NextDouble()-.5f)*.006f;
                float q=(float)random.NextDouble();
                float length=run*(.12f+q*q*q), strength=.25f+.75f*(float)random.NextDouble();
                for(float t=0;t<length;t+=.5f,angle+=bend*.5f)
                {
                    x+=.5f*Mathf.Cos(angle);
                    y+=.5f*Mathf.Sin(angle);
                    float fade=strength*Mathf.Min(1,4*Mathf.Min(t,length-t)/length+.1f);
                    int i=((Mathf.FloorToInt(y)%size+size)%size)*size+(Mathf.FloorToInt(x)%size+size)%size;
                    field[i]=Mathf.Max(field[i],fade);
                }
            }
            return field;
        }

        static byte Byte(float f) => (byte)Mathf.Clamp(Mathf.RoundToInt(f*255),0,255);

        static void Stamp()
        {
            // Nothing to print on without a graphics device, as in crew tests
            // and on any later host without a screen.
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            if(!relief || !grunge)
            {
                Press();
                Soil();
            }
            Shader.SetGlobalTexture("_HullRelief",relief);
            Shader.SetGlobalTexture("_HullGrunge",grunge);
        }

        static void Press()
        {
            const int size=512;
            relief=new Texture2DArray(size,size,6,TextureFormat.RGBA32,true,true)
                {name="Hull relief",filterMode=FilterMode.Trilinear,anisoLevel=4,wrapMode=TextureWrapMode.Repeat};
            for(int slice=0;slice<6;slice++)
            {
                int kind=slice;
                var height=new float[size*size];
                Parallel.For(0,size,y=>
                {
                    for(int x=0;x<size;x++)
                    {
                        float u=(x+.5f)/size, v=(y+.5f)/size;
                        height[y*size+x]=kind switch
                        {
                            Peel=>Cloud(u,v,40,2,.7f,11)+.8f*Noise(u*9,v*9,9,9,17),
                            Brushed=>Noise(u*5,v*200,5,200,23)+.8f*Noise(u*11,v*128,11,128,29)+.7f*Noise(u*3,v*54,3,54,31),
                            Leather=>1.4f*Mathf.SmoothStep(0,1,Cell(u*88+.35f*Noise(u*20,v*20,20,20,3),v*88,88,37)*3)
                                +.5f*Cloud(u,v,26,2,.6f,41),
                            Lozenges=>Lozenge(u,v), Ribs=>Rib(u,v),
                            _=>Thread(u,v)
                        };
                    }
                });
                // Keep the full height range of the two tread profiles.
                if(slice is not (Lozenges or Ribs)) Level(height,.2f);
                var hairlines=slice switch
                {
                    Peel=>Strokes(size,210,230,6.283f,53), Brushed=>Strokes(size,520,300,.10f,59),
                    Leather=>Strokes(size,50,60,6.283f,61), Lozenges or Ribs=>Strokes(size,160,120,6.283f,79), _=>new float[size*size]
                };
                float gain=slice switch { Peel=>7, Brushed=>2.4f, Leather=>3, _=>2.6f };
                var pixels=new Color32[size*size];
                Parallel.For(0,size,y=>
                {
                    int north=(y+1)%size*size, south=(y+size-1)%size*size;
                    for(int x=0;x<size;x++)
                    {
                        int east=(x+1)%size, west=(x+size-1)%size, i=y*size+x;
                        pixels[i]=new Color32(
                            Byte(.5f+gain*(height[y*size+east]-height[y*size+west])*.5f),
                            Byte(.5f+gain*(height[north+x]-height[south+x])*.5f),
                            Byte(height[i]),Byte(hairlines[i]));
                    }
                });
                relief.SetPixels32(pixels,slice);
            }
            relief.Apply(true,true);
        }

        // Rolled floor plate: raised lozenges a finger long, each across its neighbours.
        static float Lozenge(float u,float v)
        {
            const int count=8;
            float x=(u+v)*count, y=(u-v)*count;
            int i=Mathf.FloorToInt(x), j=Mathf.FloorToInt(y);
            float a=x-i-.5f, b=y-j-.5f;
            if(((i+j)&1)!=0) (a,b)=(b,a);
            return Mathf.SmoothStep(0,1,(1-Mathf.Abs(a)/.40f-Mathf.Abs(b)/.15f)*3.2f);
        }

        // Swift's floor projects Z along u and X along v. Leave a ceramic
        // margin at the aisle joints (x = -.34 and .46 in swift/ship.py).
        static float Rib(float u,float v)
        {
            float across=Mathf.Abs(Mathf.Repeat(v*.8f+.34f,.8f)-.4f);
            float along=Mathf.Abs(Mathf.Repeat(u*.8f,.10f)-.05f);
            return Mathf.SmoothStep(0,1,Mathf.Min(.345f-across,.022f-along)/.005f);
        }

        // Plain weave with slubs. Each thread dives under its neighbour.
        static float Thread(float u,float v)
        {
            const int count=112;
            float x=u*count+.16f*Noise(u*18,v*18,18,18,67), y=v*count+.16f*Noise(u*18,v*18,18,18,71);
            float warp=Mathf.Abs(Mathf.Sin(x*Mathf.PI))*(1+.35f*Noise(u*count,v*8,count,8,73));
            float weft=Mathf.Abs(Mathf.Sin(y*Mathf.PI))*(1+.35f*Noise(u*8,v*count,8,count,79));
            float over=.5f+.5f*Mathf.Cos(x*Mathf.PI)*Mathf.Cos(y*Mathf.PI);
            return Mathf.Max(warp*(.45f+.55f*over),weft*(1-.55f*over))+.25f*Noise(u*200,v*200,200,200,83);
        }

        static void Soil()
        {
            const int size=1024;
            var fields=new[]{new float[size*size],new float[size*size],new float[size*size],new float[size*size]};
            Parallel.For(0,size,y=>
            {
                for(int x=0;x<size;x++)
                {
                    float u=(x+.5f)/size, v=(y+.5f)/size;
                    int i=y*size+x;
                    float drift=.09f*Noise(u*4,v*4,4,4,101), turn=.09f*Noise(u*4,v*4,4,4,103);
                    // Overlapping passes of a cloth, broken by the clouds.
                    fields[0][i]=Noise((u+drift)*7,(v+turn)*46,7,46,107)+.7f*Noise((u+turn)*38,(v+drift)*6,38,6,109)
                        +.9f*Cloud(u,v,6,3,.6f,113);
                    fields[1][i]=Cloud(u+drift*.6f,v+turn*.6f,4,7,.58f,127);
                    fields[2][i]=Cloud(u,v,34,4,.72f,137)+.45f*Mathf.Max(0,.34f-Cell(u*60,v*60,60,139));
                    float run=.75f+Noise(u*18,v*3,18,3,149);
                    fields[3][i]=run*(Noise(u*46,v*4,46,4,151)+.8f*Noise(u*110,v*7,110,7,157)+.5f*Noise(u*230,v*9,230,9,163));
                }
            });
            for(int k=0;k<4;k++) Level(fields[k],.2f);
            var pixels=new Color32[size*size];
            for(int i=0;i<pixels.Length;i++)
                pixels[i]=new Color32(Byte(fields[0][i]),Byte(fields[1][i]),Byte(fields[2][i]),
                    Byte(Mathf.SmoothStep(0,1,(fields[3][i]-.5f)*2)));
            grunge=new Texture2D(size,size,TextureFormat.RGBA32,true,true)
                {name="Hull grunge",filterMode=FilterMode.Trilinear,anisoLevel=4,wrapMode=TextureWrapMode.Repeat};
            grunge.SetPixels32(pixels);
            grunge.Apply(true,true);
        }
    }
}

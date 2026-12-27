using System;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Heliopause
{
    // What every sky samples to draw its clouds. Two tileable noise volumes are
    // made once. A page holds the weather Squall reports around the eye and the
    // way of the sunlight through it. The next page is filled piece by piece and
    // turned over when complete, so all of its parts agree.
    sealed class CloudAtlas : IDisposable
    {
        const int MapSize=512, LightSize=128, LightHeight=32;
        const int Levels=4, Frames=Levels+2+LightHeight;
        const int Storms=4, Cells=9;
        const double CellSize=64000;
        static readonly int Map=Shader.PropertyToID("_CloudMap"), Light=Shader.PropertyToID("_CloudSun");
        static readonly int Centre=Shader.PropertyToID("_CloudCentre"), East=Shader.PropertyToID("_CloudEast");
        static readonly int North=Shader.PropertyToID("_CloudNorth"), Span=Shader.PropertyToID("_CloudSpan");
        static readonly int Lee=Shader.PropertyToID("_CloudLee"), Shift=Shader.PropertyToID("_CloudShift");
        static readonly int MapOut=Shader.PropertyToID("_MapOut"), LightOut=Shader.PropertyToID("_LightOut");
        static readonly int Size=Shader.PropertyToID("_MapSize"), Row=Shader.PropertyToID("_CloudRow"), RowOut=Shader.PropertyToID("_RowOut");
        static readonly int Great=Shader.PropertyToID("_CloudStorm");

        // The weather advects through its own coordinates. Remember where they
        // stood, so a page keeps moving with the air until the next one is done.
        sealed class Page
        {
            public RenderTexture map, light;
            public Vector4 centre, east, north, span, lee, domain;
            public readonly Vector4[] storms=new Vector4[Storms];
        }

        readonly ComputeShader fill;
        readonly int front, row, clear, sun;
        readonly RenderTexture shape, detail, draft, rows;
        readonly Vector4[] cells=new Vector4[Cells]; // one candidate storm each, on the page to come
        Page shown=new(), next=new();
        int step;
        bool ready;

        public static CloudAtlas Create()
        {
            var noise=Resources.Load<ComputeShader>("CloudNoise");
            var maps=Resources.Load<ComputeShader>("CloudMaps");
            return noise && maps && SystemInfo.supportsComputeShaders ? new CloudAtlas(noise,maps) : null;
        }

        CloudAtlas(ComputeShader noise,ComputeShader maps)
        {
            fill=maps;
            front=maps.FindKernel("MapFront");
            row=maps.FindKernel("MapRow");
            clear=maps.FindKernel("MapClear");
            sun=maps.FindKernel("MapLight");
            shape=Noise(noise,"Shape",128);
            detail=Noise(noise,"Detail",64);
            draft=Maps("Cloud fronts",GraphicsFormat.R16G16B16A16_SFloat,false);
            rows=Maps("Cloud rows",GraphicsFormat.R16_SFloat,false);
            foreach(var page in new[]{shown,next})
            {
                page.map=Maps("Cloud map",GraphicsFormat.R16G16B16A16_SFloat,true);
                page.light=Volume("Cloud light",LightSize,LightHeight,GraphicsFormat.R16G16_SFloat,false);
            }
            Shader.SetGlobalTexture("_CloudShape",shape);
            Shader.SetGlobalTexture("_CloudDetail",detail);
        }

        static RenderTexture Volume(string name,int size,int depth,GraphicsFormat format,bool mips)
        {
            var volume=new RenderTexture(size,size,0,format)
            {
                name=name, hideFlags=HideFlags.HideAndDontSave, volumeDepth=depth, enableRandomWrite=true,
                dimension=UnityEngine.Rendering.TextureDimension.Tex3D, useMipMap=mips, autoGenerateMips=false,
                wrapMode=mips ? TextureWrapMode.Repeat : TextureWrapMode.Clamp, filterMode=FilterMode.Trilinear
            };
            volume.Create();
            return volume;
        }

        static RenderTexture Noise(ComputeShader source,string kernel,int size)
        {
            var volume=Volume("Cloud "+kernel.ToLowerInvariant(),size,size,GraphicsFormat.R8G8B8A8_UNorm,true);
            int k=source.FindKernel(kernel);
            source.SetFloat("_VolumeSize",size);
            source.SetTexture(k,"_Volume",volume);
            source.Dispatch(k,size/4,size/4,size/4);
            volume.GenerateMips();
            return volume;
        }

        static RenderTexture Maps(string name,GraphicsFormat format,bool mips)
        {
            var maps=new RenderTexture(MapSize,MapSize,0,format)
            {
                name=name, hideFlags=HideFlags.HideAndDontSave, volumeDepth=Levels, enableRandomWrite=true,
                dimension=UnityEngine.Rendering.TextureDimension.Tex2DArray, filterMode=FilterMode.Trilinear,
                useMipMap=mips, autoGenerateMips=false
            };
            maps.Create();
            return maps;
        }

        // Put the middle of a page under the eye, on whichever world fills it.
        void Begin(Page page,Expedition game,Squall air,bool jumped)
        {
            const float radius=(float)OceanWorld.Radius;
            int world=OceanWorld.World;
            Vector4 disc=Shader.GetGlobalVector("_PlanetDeparture");
            var origin=OceanWorld.Point(game.Latitude,game.SurfaceAngle);
            Vector3 up=origin/radius+Vector3.up;
            float height=game.InOrbit ? game.Altitude : Mathf.Max(0,game.Local.Position.y);
            Vector3 east=Shader.GetGlobalVector("_SphereEast"), north=Shader.GetGlobalVector("_SphereNorth");
            if(disc.w>0)
            {
                world=(int)Shader.GetGlobalVector("_DiscOrder").w;
                up=-(disc.x*east+disc.y*up+disc.z*north).normalized;
                origin=(up-Vector3.up)*radius;
                height=radius/disc.w-radius;
                east=Vector3.Cross(up,Mathf.Abs(up.x)<.9f ? Vector3.right : Vector3.up).normalized;
                north=Vector3.Cross(east,up);
            }
            // The wind aloft blows with the weather. Over its two calm points
            // any direction will do.
            var wind=Squall.Flow(world);
            wind-=up*Vector3.Dot(up,wind);
            wind=wind.sqrMagnitude>1 ? wind.normalized : east;
            for(int i=0;jumped && i<Cells;i++) cells[i]=Scout(air,world,up,i);
            Choose(page.storms,world);
            page.domain=air.Domain(world);
            page.centre=new Vector4(origin.x,origin.y,origin.z,world);
            page.east=east;
            page.north=north;
            page.span=new Vector4(16000,96000,560000,radius*.999f);
            page.lee=new Vector4(wind.x,wind.y,wind.z,Mathf.Min(radius,130000+2.2f*height));
        }

        // Where the weather around one of the cells about the eye is heaviest, and
        // how heavy. Cells lie fixed on the planet, so all crews see one storm in
        // one place. Within one it glides along with the front that makes it.
        static Vector4 Scout(Squall air,int world,Vector3 up,int cell)
        {
            const double r=OceanWorld.Radius, tall=CellSize/r;
            double south=(Math.Floor(Math.Asin(Math.Clamp(up.x,-1,1))/tall)+cell/3-1)*tall;
            if(Math.Abs(south+.5*tall)>1.45) return default;
            double wide=2*Math.PI/Math.Round(2*Math.PI*Math.Cos(south+.5*tall)/tall);
            double west=(Math.Floor(Math.Atan2(up.z,up.y)/wide)+cell%3-1)*wide;
            const int grid=5;
            double latitude=0, angle=0;
            float sum=0, total=0;
            for(int j=0;j<grid;j++)
            for(int i=0;i<grid;i++)
            {
                double x=(i+.5)/grid, y=(j+.5)/grid;
                float edge=(1-Mathf.Abs((float)(2*x-1)))*(1-Mathf.Abs((float)(2*y-1)));
                var there=air.FrontOn(world,south+y*tall,west+x*wide);
                float weight=edge*Fade(.60f,.84f,there.Storm)*(there.Hazard.reach>0 ? 0 : 1);
                latitude+=weight*y;
                angle+=weight*x;
                sum+=weight;
                total+=edge;
            }
            if(sum<=0) return default;
            latitude=south+latitude/sum*tall;
            angle=west+angle/sum*wide;
            float strength=Fade(.10f,.36f,sum/total)*Fade(.52f,.72f,air.FrontOn(world,latitude,angle).Storm);
            Vector4 at=OceanWorld.Point(latitude,angle);
            at.w=strength;
            return at;
        }

        static float Fade(float from,float to,float v) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(from,to,v));

        // The strongest storms that leave one another room. A test front brings a
        // storm of its own, or keeps those around it away.
        void Choose(Vector4[] storms,int world)
        {
            Vector4 site=Shader.GetGlobalVector("_TestSite"), front=Shader.GetGlobalVector("_TestFront");
            bool test=site.w==world+1;
            Array.Clear(storms,0,Storms);
            int count=0;
            if(test && front.x>.6f) storms[count++]=new Vector4(site.x,site.y,site.z,Fade(.60f,.72f,front.x));
            var open=(Vector4[])cells.Clone();
            if(test) for(int i=0;i<Cells;i++) open[i].w*=Fade(30000,80000,((Vector3)(open[i]-site)).magnitude);
            while(count<Storms)
            {
                int best=0;
                for(int i=1;i<Cells;i++) if(open[i].w>open[best].w) best=i;
                if(open[best].w<=.01f) break;
                var storm=storms[count++]=open[best];
                open[best].w=0;
                for(int i=0;i<Cells;i++) open[i].w*=Fade(40000,75000,((Vector3)(open[i]-storm)).magnitude);
            }
        }

        // Publish a page, moved along with the air since it was drawn.
        static void Bind(Page page,Squall air)
        {
            var centre=page.centre;
            if(page.map && centre.w>=0) centre+=page.domain-air.Domain((int)centre.w);
            centre.w=page.centre.w;
            Shader.SetGlobalVector(Centre,centre);
            Shader.SetGlobalVector(East,page.east);
            Shader.SetGlobalVector(North,page.north);
            Shader.SetGlobalVector(Span,page.span);
            Shader.SetGlobalVector(Lee,page.lee);
            Shader.SetGlobalVectorArray(Great,page.storms);
            Shader.SetGlobalTexture(Map,page.map);
            Shader.SetGlobalTexture(Light,page.light);
        }

        void Fill(int k)
        {
            if(k<Levels)
            {
                fill.SetVector(Size,new Vector4(MapSize,LightSize,LightHeight,k));
                fill.SetTexture(front,MapOut,draft);
                fill.Dispatch(front,MapSize/8,MapSize/8,1);
            }
            else if(k==Levels)
            {
                fill.SetVector(Size,new Vector4(MapSize,LightSize,LightHeight,0));
                fill.SetTexture(row,Map,draft);
                fill.SetTexture(row,RowOut,rows);
                fill.Dispatch(row,MapSize/8,MapSize/8,Levels);
            }
            else if(k==Levels+1)
            {
                fill.SetVector(Size,new Vector4(MapSize,LightSize,LightHeight,0));
                fill.SetTexture(clear,Map,draft);
                fill.SetTexture(clear,Row,rows);
                fill.SetTexture(clear,MapOut,next.map);
                fill.Dispatch(clear,MapSize/8,MapSize/8,Levels);
                next.map.GenerateMips();
            }
            else
            {
                fill.SetVector(Size,new Vector4(MapSize,LightSize,LightHeight,k-Levels-2));
                fill.SetTexture(sun,Map,next.map);
                fill.SetTexture(sun,LightOut,next.light);
                fill.Dispatch(sun,LightSize/8,LightSize/8,1);
            }
        }

        public void Update(Expedition game,Squall air)
        {
            var here=OceanWorld.Point(game.Latitude,game.SurfaceAngle);
            // A new world or a jump across this one leaves nothing to keep.
            Vector4 disc=Shader.GetGlobalVector("_PlanetDeparture");
            int world=disc.w>0 ? (int)Shader.GetGlobalVector("_DiscOrder").w : OceanWorld.World;
            bool jumped=!ready || shown.centre.w!=world || !shown.light.IsCreated() ||
                disc.w<=0 && ((Vector3)shown.centre-here).sqrMagnitude>shown.lee.w*shown.lee.w*.09f;
            if(jumped) step=0;
            // A page lasts for seconds. Work on the next one every other frame.
            if(jumped || Time.frameCount%2==0) do
            {
                if(step==0) Begin(next,game,air,jumped);
                else if(step<=Cells) cells[step-1]=Scout(air,(int)next.centre.w,(Vector3)next.centre/(float)OceanWorld.Radius+Vector3.up,step-1);
                Bind(next,air);
                Fill(step);
                if(++step<Frames) continue;
                step=0;
                ready=true;
                (shown,next)=(next,shown);
                break;
            }
            while(jumped);
            Bind(shown,air);
            Vector3 middle=Shader.GetGlobalVector(Centre), apart=here-middle;
            Shader.SetGlobalVector(Shift,new Vector4(Vector3.Dot(apart,shown.east),Vector3.Dot(apart,shown.north),0,0));
        }

        public void Dispose()
        {
            Shader.SetGlobalVector(Span,Vector4.zero);
            Shader.SetGlobalVector(Lee,Vector4.zero);
            Shader.SetGlobalVectorArray(Great,new Vector4[Storms]);
            foreach(var texture in new[]{shape,detail,draft,rows,shown.map,shown.light,next.map,next.light})
            {
                texture.Release();
                UnityEngine.Object.Destroy(texture);
            }
        }
    }
}

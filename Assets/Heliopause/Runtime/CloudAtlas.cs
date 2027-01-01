using System;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Heliopause
{
    // What every sky samples to draw its clouds. Two tileable noise volumes are
    // made once. A page holds the weather Squall reports around the eye and the
    // way of the sunlight through it. The next page is filled piece by piece and
    // turned over when complete, so all of its parts agree. Its light then takes
    // the whole life of the page to replace the light of the one before.
    sealed class CloudAtlas : IDisposable
    {
        const int MapSize=512, LightSize=128, LightHeight=32;
        const int Levels=4, Frames=Levels+2+LightHeight;
        // Frames until no page drawn before a change of weather is left in the sky.
        // One is being filled, the next is clean, and the light fades over from the last.
        internal const int Turnover=3*2*Frames;
        const int Storms=4, Across=7, Cells=Across*Across;
        const double CellSize=64000;
        // As far as the cells about the eye hold every storm and all its neighbours.
        const float Sight=125000;
        // The maps move by whole texels of the three finer levels and the light by
        // its widest cells. A place is then drawn alike on every page that holds it.
        const float Stride=2250, Lattice=2*Stride, Reach=103500;
        static readonly int Map=Shader.PropertyToID("_CloudMap"), Light=Shader.PropertyToID("_CloudSun");
        static readonly int Centre=Shader.PropertyToID("_CloudCentre"), East=Shader.PropertyToID("_CloudEast");
        static readonly int North=Shader.PropertyToID("_CloudNorth"), Span=Shader.PropertyToID("_CloudSpan");
        static readonly int Lee=Shader.PropertyToID("_CloudLee"), Shift=Shader.PropertyToID("_CloudShift");
        static readonly int MapOut=Shader.PropertyToID("_MapOut"), LightOut=Shader.PropertyToID("_LightOut");
        static readonly int Size=Shader.PropertyToID("_MapSize"), Row=Shader.PropertyToID("_CloudRow"), RowOut=Shader.PropertyToID("_RowOut");
        static readonly int LightPast=Shader.PropertyToID("_CloudSunPast"), Offset=Shader.PropertyToID("_CloudFade"), Before=Shader.PropertyToID("_CloudBefore");
        static readonly int Trade=Shader.PropertyToID("_CloudTrade");
        static readonly int Great=Shader.PropertyToID("_CloudStorm");

        // The weather advects through its own coordinates. Remember where they
        // stood, so a page keeps moving with the air until the next one is done.
        sealed class Page
        {
            public RenderTexture map, light;
            public Vector4 centre, east, north, span, trade, domain;
            public Vector2 offset; // from the middle of the light to that of the maps
            public float wide;     // half width of the light
        }

        readonly ComputeShader fill;
        readonly int front, row, clear, sun;
        readonly RenderTexture shape, detail, draft, rows;
        readonly (Vector4 at,float seed)[] found=new (Vector4,float)[Cells]; // one candidate storm each, for the page to come
        (Vector4 from,Vector4 at,float seed)[] cells=new (Vector4,Vector4,float)[Cells], before=new (Vector4,Vector4,float)[Cells]; // those with room, now and a page ago
        readonly Vector4[] storms=new Vector4[Storms];
        readonly float[] rank=new float[Cells];
        readonly int[] order=new int[Cells];
        Vector3 ahead, lee; // zenith the search is centred on, unit wind aloft over the eye
        Page past=new(), shown=new(), next=new();
        int step;
        bool ready, alone; // alone: the page shown is the first of its place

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
            foreach(var page in new[]{past,shown,next})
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
            Vector4 disc=Shader.GetGlobalVector("_PlanetDeparture");
            int world=disc.w>0 ? FlightScenery.Nearest : OceanWorld.World;
            float radius=(float)OceanWorld.RadiusOf(world);
            var origin=OceanWorld.Point(game.Latitude,game.SurfaceAngle);
            Vector3 up=origin/(float)OceanWorld.Radius+Vector3.up;
            float height=game.InOrbit ? game.Altitude : Mathf.Max(0,game.Local.Position.y);
            Vector3 east=Shader.GetGlobalVector("_SphereEast"), north=Shader.GetGlobalVector("_SphereNorth");
            if(disc.w>0)
            {
                origin=Facing(disc,origin,world);
                up=origin/radius+Vector3.up;
                height=radius/disc.w-radius;
                east=Vector3.Cross(up,Mathf.Abs(up.x)<.9f ? Vector3.right : Vector3.up).normalized;
                north=Vector3.Cross(east,up);
            }
            ahead=up;
            float wide=Reach, want=Mathf.Min(radius,130000+2.2f*height)*.75f;
            page.offset=Vector2.zero;
            if(!jumped)
            {
                // Follow the eye across the page before, which went with the air.
                Vector3 middle=(Vector3)Centred(shown,air)/radius+Vector3.up, way=origin/radius+Vector3.up;
                middle.Normalize();
                east=Vector3.ProjectOnPlane(shown.east,middle).normalized;
                north=Vector3.Cross(east,middle);
                var move=Steps(Vector2.ClampMagnitude(new Vector2(Vector3.Dot(way,east),Vector3.Dot(way,north)),.9f)*radius,Stride);
                var tilt=(east*move.x+north*move.y)/radius;
                up=middle*Mathf.Sqrt(1-tilt.sqrMagnitude)+tilt;
                origin=(up-Vector3.up)*radius;
                // The storms found from now on are drawn one to two pages later.
                ahead=(up+1.5f*(up-middle)).normalized;
                east=Vector3.ProjectOnPlane(east,up).normalized;
                north=Vector3.Cross(east,up);
                page.offset=shown.offset+move;
                wide=shown.wide;
                if(wide>2.5f*want && wide>Reach) wide*=.5f;
            }
            while(wide<want) wide*=2;
            page.offset-=Steps(page.offset,wide*(Lattice/Reach));
            page.trade=Squall.Flow(world).normalized;
            for(int i=0;jumped && i<Cells;i++) found[i]=Scout(air,world,ahead,i);
            Settle(jumped);
            page.domain=air.Domain(world);
            page.centre=new Vector4(origin.x,origin.y,origin.z,world);
            page.east=east;
            page.north=north;
            page.span=new Vector4(18000,96000,576000,radius*.999f);
            page.wide=wide;
        }

        // The place on a planet ahead that turns towards a ship under warp.
        static Vector3 Facing(Vector4 disc,Vector3 origin,int world)
        {
            Vector3 east=Shader.GetGlobalVector("_SphereEast"), north=Shader.GetGlobalVector("_SphereNorth");
            return (-(disc.x*east+disc.y*(origin/(float)OceanWorld.Radius+Vector3.up)+disc.z*north).normalized-Vector3.up)*(float)OceanWorld.RadiusOf(world);
        }

        // Whole strides towards a point. Close to the edge between two of them the
        // middle stays where it is instead of going to and fro.
        static Vector2 Steps(Vector2 way,float stride) =>
            new Vector2(Step(way.x/stride),Step(way.y/stride))*stride;

        static float Step(float strides) => Mathf.Abs(strides)>.6f ? Mathf.Round(strides) : 0;

        // The middle of a page, moved along with the air since it was drawn.
        static Vector4 Centred(Page page,Squall air)
        {
            var centre=page.centre+page.domain-air.Domain((int)page.centre.w);
            centre.w=page.centre.w;
            return centre;
        }

        // Where the weather around one of the cells about the eye is heaviest, and
        // how heavy, with the seed of its cell. Cells lie fixed on the planet, so all
        // crews see one storm in one place. Within one it glides along with the front
        // that makes it.
        static (Vector4,float) Scout(Squall air,int world,Vector3 up,int cell)
        {
            double tall=CellSize/OceanWorld.RadiusOf(world);
            double row=Math.Floor(Math.Asin(Math.Clamp(up.x,-1,1))/tall)+cell/Across-Across/2, south=row*tall;
            if(Math.Abs(south+.5*tall)>1.45) return default;
            double round=Math.Round(2*Math.PI*Math.Cos(south+.5*tall)/tall), wide=2*Math.PI/round;
            double column=Math.Floor(Math.Atan2(up.z,up.y)/wide)+cell%Across-Across/2, west=column*wide;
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
            Vector4 at=OceanWorld.PointOn(world,latitude,angle);
            at.w=strength;
            return (at,OceanWorld.SiteSeed(world,(int)row,(int)((column+round)%round))*(.5f/4294967296f));
        }

        static float Fade(float from,float to,float v) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(from,to,v));

        // Storms leave one another room. Which of two gives way is settled on the
        // planet, so it does not change with the place they are seen from.
        void Settle(bool jumped)
        {
            (cells,before)=(before,cells);
            for(int i=0;i<Cells;i++)
            {
                var (at,seed)=found[i];
                float claim=at.w+seed;
                for(int j=0;at.w>0 && j<Cells;j++)
                {
                    var (other,rival)=found[j];
                    if(j==i || other.w<=0) continue;
                    float room=Fade(40000,(float)CellSize,((Vector3)(other-at)).magnitude);
                    at.w*=1-other.w*(1-room)*Fade(-.02f,.02f,other.w+rival-claim);
                }
                var from=new Vector4(at.x,at.y,at.z,jumped ? at.w : 0);
                foreach(var past in before)
                {
                    if(jumped || past.seed!=seed || past.at.w<=0) continue;
                    from=past.at;
                    if(at.w<=0) at=new Vector4(from.x,from.y,from.z,0);
                }
                cells[i]=(from,at,seed);
            }
        }

        // The storms about a place. One that lies far off, or is one too many, has
        // faded out before it goes, and one that comes begins with nothing. A test
        // front brings a storm of its own, or keeps those around it away.
        void Choose(int world,Vector3 here)
        {
            Vector4 site=Shader.GetGlobalVector("_TestSite"), front=Shader.GetGlobalVector("_TestFront");
            bool test=site.w==world+1;
            // They change over the life of a page. It has turned, and all is done, at step 0.
            float share=step==0 ? 1 : (step-1+.5f*(Time.frameCount&1))/(Frames-1);
            Vector4 Now(int cell)
            {
                var storm=Vector4.Lerp(cells[cell].from,cells[cell].at,share);
                if(test) storm.w*=Fade(30000,80000,((Vector3)(storm-site)).magnitude);
                return storm;
            }
            int count=0;
            if(test && front.x>.6f) storms[count++]=new Vector4(site.x,site.y,site.z,Fade(.60f,.72f,front.x));
            for(int i=0;i<Cells;i++)
            {
                order[i]=i;
                var storm=Now(i);
                rank[i]=storm.w*Mathf.Max(0,1-((Vector3)storm-here).magnitude/Sight);
            }
            Array.Sort(rank,order);
            float last=rank[Cells-1-Storms+count];
            for(int i=Cells-1;count<Storms;i--)
            {
                var storm=Now(order[i]);
                storm.w*=Mathf.Clamp01((rank[i]-last)/.15f);
                storms[count++]=storm;
            }
        }

        void Bind(Page page,Squall air,Vector3 here)
        {
            Vector4 centre=Centred(page,air);
            Vector3 apart=here-(Vector3)centre, side=Shader.GetGlobalVector("_SphereEast");
            Shader.SetGlobalVector(Shift,new Vector4(Vector3.Dot(apart,page.east),Vector3.Dot(apart,page.north),
                Vector3.Dot(side,page.east),Vector3.Dot(side,page.north)));
            Shader.SetGlobalVector(Centre,centre);
            Shader.SetGlobalVector(East,page.east);
            Shader.SetGlobalVector(North,page.north);
            Shader.SetGlobalVector(Span,page.span);
            Shader.SetGlobalVector(Lee,new Vector4(lee.x,lee.y,lee.z,page.wide));
            Shader.SetGlobalVector(Trade,page.trade);
            Choose((int)page.centre.w,here);
            Shader.SetGlobalVectorArray(Great,storms);
            Shader.SetGlobalTexture(Map,page.map);
            Shader.SetGlobalTexture(Light,page.light);
            // The planes of two pages lie so close that one shift takes a point
            // from this one to the one before.
            var before=alone ? page : past;
            apart=(Vector3)centre-(Vector3)Centred(before,air);
            Shader.SetGlobalVector(Offset,new Vector4(page.offset.x,page.offset.y,
                before.offset.x+Vector3.Dot(apart,before.east),before.offset.y+Vector3.Dot(apart,before.north)));
            Shader.SetGlobalVector(Before,new Vector4(before.wide,(step+.5f*(Time.frameCount&1))/Frames,0,0));
            Shader.SetGlobalTexture(LightPast,before.light);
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
            int world=disc.w>0 ? FlightScenery.Nearest : OceanWorld.World;
            bool jumped=!ready || shown.centre.w!=world || !shown.light.IsCreated() ||
                disc.w<=0 && ((Vector3)shown.centre-here).sqrMagnitude>shown.wide*shown.wide*.09f;
            if(disc.w>0) here=Facing(disc,here,world);
            // The wind aloft blows with the weather. Over its two calm points any
            // direction will do.
            lee=Vector3.ProjectOnPlane(Squall.Flow(world),here/(float)OceanWorld.RadiusOf(world)+Vector3.up);
            lee=lee.sqrMagnitude>1 ? lee.normalized : Shader.GetGlobalVector("_SphereEast");
            if(jumped) step=0;
            // A page lasts for seconds. Work on the next one every other frame.
            if(jumped || Time.frameCount%2==0) do
            {
                if(step==0) Begin(next,game,air,jumped);
                for(int i=Cells*step/Frames;!jumped && i<Cells*(step+1)/Frames;i++) found[i]=Scout(air,(int)next.centre.w,ahead,i);
                Bind(next,air,here);
                Fill(step);
                if(++step<Frames) continue;
                step=0;
                ready=true;
                alone=jumped;
                (past,shown,next)=(shown,next,past);
                break;
            }
            while(jumped);
            Bind(shown,air,here);
        }

        public void Dispose()
        {
            Shader.SetGlobalVector(Span,Vector4.zero);
            Shader.SetGlobalVector(Lee,Vector4.zero);
            Shader.SetGlobalVectorArray(Great,new Vector4[Storms]);
            foreach(var texture in new[]{shape,detail,draft,rows,past.map,past.light,shown.map,shown.light,next.map,next.light})
            {
                texture.Release();
                UnityEngine.Object.Destroy(texture);
            }
        }
    }
}

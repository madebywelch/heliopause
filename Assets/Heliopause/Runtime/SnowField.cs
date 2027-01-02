using System;
using System.Threading;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // What lies on the ground, everywhere on a world and not only where somebody is.
    // Snow falls out of the clouds that pass over a place where the air is cold enough,
    // and thaws there by warmth, sun and rain. Both follow from the seed, the place and
    // the clock, so every player finds the same snow and nothing is sent.
    //
    // The answers are kept in maps that stand still on the globe: six rings round the
    // observer, each twice as wide and coarse as the one inside it, and one map of each
    // whole world. Shaders read them through SnowField.hlsl and everything else through
    // Lie. Other threads work them out, up to a moment that is still to come, so the
    // picture goes from one moment to the next without a step.
    internal sealed class SnowField : IDisposable
    {
        internal const float Deep=1.6f;      // where the wind takes what more would fall
        internal const float Gain=.005f;     // depth a second in the heaviest fall
        internal const float Powder=.2f;     // metres of loose snow at depth 1
        const float Melt=.0002f;             // depth a second for each degree above freezing
        const float Settling=10800;          // seconds in which new snow packs to old
        const float Drying=2700;
        // Each cell keeps the snow for four kinds of ground, by how many degrees they are
        // warmer than level open land at the sea.
        const float Coldest=-4, Between=2;

        internal const int Side=64, Rings=6, Finest=15;
        const int Wide=256, Tall=128, Air=4;
        const double Minute=60;

        internal struct State
        {
            internal Vector4 Depth;
            internal float Wet, Ground;
            internal Vector2 Drift;
        }

        // One map: a window of cells with a place of their own on the globe.
        sealed class Sheet
        {
            internal readonly int Across, Down, Level;
            internal readonly double Step;  // seconds from one moment to the next
            internal State[] Now, Next, After, Ahead;
            internal bool Known;
            internal int World=-1, U, V;    // first cell
            internal long Slot;
            internal double Lead;
            internal int Version;
            internal float Most, Water;
            // What the threads are at.
            internal int NewWorld, NewU, NewV, Row, Done;
            internal long NewSlot;
            internal Sky Sky;
            // Ready says that After is known, the moment behind the next. Moved that the
            // window or the clock did, Again that the sky to come is another one, Anew
            // that nothing known is of use.
            internal bool Busy, Ready, Moved, Again, Anew;
            // The picture of the pair that will be shown next, and the most in each row.
            internal readonly Color32[][] Paint;
            internal readonly Vector2[] Peaks;

            internal Sheet(int across,int down,int level,double step)
            {
                (Across,Down,Level,Step)=(across,down,level,step);
                int n=across*down;
                Now=new State[n]; Next=new State[n]; After=new State[n]; Ahead=new State[n];
                Paint=new Color32[Globe ? 3 : 4][];
                for(int i=0;i<Paint.Length;i++) Paint[i]=new Color32[n];
                Peaks=new Vector2[down];
            }
            internal bool Globe => Across==Wide;
            internal double Turn => Globe ? 1.0/Wide : 1.0/(1<<(Finest-Level));
            internal int Index(int u,int v) => (v&(Down-1))*Across+(u&(Across-1));
            internal float Share(double seconds) => Mathf.Clamp01((float)(seconds/Step-Slot));
        }

        // Everything a thread has to know of the sky, taken on the main thread.
        internal struct Sky
        {
            internal int World;
            internal double Lead;   // of the sky over the clock of the weather
            internal WorldClimate.Path Path;
            internal float Old, Peak;
            internal static Sky At(int world,double lead,double seconds) => new()
            {
                World=world, Lead=lead, Path=WorldClimate.Way(world,lead+seconds), Peak=WorldClimate.Peak(world),
                // A dry world has little to lay up.
                Old=Mathf.Lerp(.35f,1.05f,Squall.Humidity(world))
            };
        }

        readonly Sheet[] rings=new Sheet[Rings], globes=new Sheet[Air];
        readonly Thread[] hands;
        readonly SemaphoreSlim bell=new(0);
        volatile Sheet job;
        volatile bool stop;
        volatile Exception fault;
        Texture2DArray near, far;
        Texture2D plate, chart;
        readonly Vector4[] ring=new Vector4[Rings], globe=new Vector4[WorldCount];
        int version;
        double seconds;
        readonly float[] shown=new float[Air], arrival=new float[Rings];
        static readonly int RingMaps=Shader.PropertyToID("_SnowRings"), GlobeMap=Shader.PropertyToID("_SnowGlobe"),
            RingId=Shader.PropertyToID("_SnowRing"), ArrivalId=Shader.PropertyToID("_SnowArrival"),
            NearId=Shader.PropertyToID("_SnowNear"), FarId=Shader.PropertyToID("_SnowFar");

        internal SnowField()
        {
            Array.Fill(arrival,1f);
            for(int i=0;i<Rings;i++) rings[i]=new Sheet(Side,Side,i,2*Minute);
            for(int i=0;i<Air;i++) globes[i]=new Sheet(Wide,Tall,0,8*Minute);
            if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                const TextureFormat bytes=TextureFormat.RGBA32;
                near=new Texture2DArray(Side,Side,4*Rings,bytes,false,true){name="Snow near",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear};
                far=new Texture2DArray(Wide,Tall,3*Air,bytes,false,true){name="Snow far",wrapModeU=TextureWrapMode.Repeat,wrapModeV=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
                near.Apply(false,true);
                far.Apply(false,true);
                plate=new Texture2D(Side,Side,bytes,false,true);
                chart=new Texture2D(Wide,Tall,bytes,false,true);
                Shader.SetGlobalTexture(RingMaps,near);
                Shader.SetGlobalTexture(GlobeMap,far);
            }
            Hide();
            hands=new Thread[Mathf.Clamp(SystemInfo.processorCount/3,1,3)];
            for(int i=0;i<hands.Length;i++)
            {
                hands[i]=new Thread(Work){IsBackground=true,Name="Snow",Priority=System.Threading.ThreadPriority.BelowNormal};
                hands[i].Start();
            }
        }

        // Once a frame. Seconds is the clock of the weather.
        internal void Tick(double latitude,double longitude,double clock,float dt)
        {
            seconds=clock;
            if(fault!=null) { if(!stop) Debug.LogException(fault); stop=true; return; }
            if(job is { } done && Volatile.Read(ref done.Done)==done.Down)
            {
                job=null;
                Publish(done);
            }
            double lead=Math.Round(BinarySystem.Time-clock);
            version=WeatherDebug.Version;
            for(int i=0;i<Rings;i++) Turn(rings[i]);
            for(int i=0;i<Air;i++) Turn(globes[i]);
            if(job==null) Choose(latitude,longitude,lead);
            Show(dt,latitude,longitude);
        }

        // The moment that was still to come has come.
        void Turn(Sheet s)
        {
            if(!s.Known || s.Busy || !(seconds/s.Step>=s.Slot+1) || !s.Ready) return;
            (s.Now,s.Next,s.After)=(s.Next,s.After,s.Now);
            s.Slot++;
            s.Ready=false;
            Upload(s);
        }

        void Choose(double latitude,double longitude,double lead)
        {
            // Near before far, and what is missing before what is only due.
            Sheet pick=null;
            int most=0;
            for(int i=0;i<Rings+Air;i++)
            {
                var s=i<Rings ? rings[i] : globes[i-Rings];
                int world=i<Rings ? World : i-Rings;
                if(!HasAir(world)) continue;
                var (u,v)=First(s,latitude,longitude);
                long slot=(long)Math.Floor(seconds/s.Step);
                bool fresh=!s.Known || s.World!=world || Math.Abs(s.Lead-lead)>600 || slot<s.Slot || slot>s.Slot+8;
                int off=s.Globe ? 0 : Mathf.Max(Around(u-s.U,1<<(Finest-s.Level)),Mathf.Abs(v-s.V));
                int need=fresh ? 100-i+(s.Globe && world==World ? 3 : 0) : s.Version!=version ? 80-i : off>=4 ? 60-i : slot>s.Slot ? 40-i : !s.Ready && seconds/s.Step-s.Slot>.3 ? 20-i : 0;
                if(need<=most) continue;
                (pick,most)=(s,need);
                (s.NewWorld,s.NewU,s.NewV,s.NewSlot)=(world,u,v,fresh ? slot : Math.Max(slot,s.Slot));
                s.Anew=fresh;
            }
            if(pick==null) return;
            pick.Sky=Sky.At(pick.NewWorld,lead,seconds);
            pick.Again=pick.Version!=version;
            pick.Moved=pick.Anew || pick.Again || pick.NewU!=pick.U || pick.NewV!=pick.V || pick.NewSlot!=pick.Slot;
            pick.Version=version;
            pick.Busy=true;
            Volatile.Write(ref pick.Done,0);
            Volatile.Write(ref pick.Row,0);
            job=pick;
            bell.Release(hands.Length);
        }

        static int Around(int d,int all) { d&=all-1; return Math.Min(d,all-d); }

        (int u,int v) First(Sheet s,double latitude,double longitude) => s.Globe ? (-Wide/2,-Tall/2) :
            ((int)Math.Floor(longitude/(2*Math.PI)/s.Turn)-Side/2,(int)Math.Floor(latitude/(2*Math.PI)/s.Turn)-Side/2);

        void Work()
        {
            while(true)
            {
                bell.Wait();
                if(stop) return;
                var s=job;
                if(s==null) continue;
                try { FillRows(s); }
                catch(Exception e) { fault=e; }
            }
        }

        void FillRows(Sheet s)
        {
            int row;
            while(!stop && (row=Interlocked.Increment(ref s.Row)-1)<s.Down)
            {
                Fill(s,row);
                Interlocked.Increment(ref s.Done);
            }
        }

        // One row of cells. Each is told now, at the next moment and at the one after it.
        // Where the last window already had them only the last moment is new.
        static void Fill(Sheet s,int row)
        {
            int v=s.NewV+row;
            long ahead=s.NewSlot-s.Slot;
            var peak=Vector2.zero;
            for(int i=0;i<s.Across;i++)
            {
                int u=s.NewU+i, k=s.Index(u,v);
                bool had=s.Known && !s.Anew && v>=s.V && v<s.V+s.Down && (s.Globe || ((u-s.U)&((1<<(Finest-s.Level))-1))<s.Across);
                var cell=new Cell(s.Sky,(u+.5)*s.Turn*2*Math.PI,(v+.5)*s.Turn*2*Math.PI);
                if(!s.Moved)
                {
                    s.Ahead[k]=cell.Pass(s.Next[k],(s.Slot+1.5)*s.Step,s.Step);
                    Draw(s,row,i,k,s.Next[k],s.Ahead[k],ref peak);
                    continue;
                }
                // What has fallen stays, whatever is still to come.
                long from=!had ? ahead : s.Again || ahead==0 ? 0 : 1;
                var now=!had ? cell.Since(s.NewSlot*s.Step,s.Step) : from==0 ? s.Now[k] : s.Next[k];
                // A broad reference height for crests within a cell. Sample intact
                // land only once on arrival, never the mutable ground ledger.
                if(!had && !s.Globe)
                {
                    double metres=s.Turn*2*Math.PI*RadiusOf(s.NewWorld);
                    now.Ground=Mathf.Clamp(IntactHeight(s.NewWorld,(v+.5)*metres,(u+.5)*metres,200),0,255);
                }
                for(;from<ahead;from++) now=cell.Pass(now,(s.Slot+from+.5)*s.Step,s.Step);
                var next=had && ahead==0 && !s.Again ? s.Next[k] : cell.Pass(now,(s.NewSlot+.5)*s.Step,s.Step);
                s.After[k]=now;
                s.Ahead[k]=next;
                Draw(s,row,i,k,now,next,ref peak);
            }
            s.Peaks[row]=peak;
        }

        // The globe begins at its far side, the rings wrap as they are kept.
        static void Draw(Sheet s,int row,int i,int k,in State now,in State next,ref Vector2 peak)
        {
            static byte Tone(float x) => (byte)(255*Mathf.Clamp01(x)+.5f);
            static Color32 Tint(Vector4 d) => new(Tone(d.x/Deep),Tone(d.y/Deep),Tone(d.z/Deep),Tone(d.w/Deep));
            int at=s.Globe ? row*Wide+i : k;
            s.Paint[0][at]=Tint(now.Depth);
            s.Paint[1][at]=Tint(next.Depth);
            if(s.Globe) s.Paint[2][at]=new(Tone(now.Wet),Tone(next.Wet),0,255);
            else
            {
                static byte Wind(float x) => (byte)(128.5f+127*x);
                static Color32 Weather(in State a) => new(Tone(a.Wet),Wind(a.Drift.x),
                    Wind(a.Drift.y),(byte)(a.Ground+.5f));
                s.Paint[2][at]=Weather(now);
                s.Paint[3][at]=Weather(next);
            }
            peak=Vector2.Max(peak,new(Mathf.Max(now.Depth.x,next.Depth.x),Mathf.Max(now.Wet,next.Wet)));
        }

        void Publish(Sheet s)
        {
            s.Busy=false;
            if(!s.Moved)
            {
                (s.After,s.Ahead)=(s.Ahead,s.After);
                s.Ready=true;
                return;
            }
            // A distant arrival can replace the globe under the whole camera
            // in one frame. Keep the coarser snow visible through that change.
            // Ordinary four-cell shifts already blend through the ring edges.
            if(!s.Globe && s.Known && (s.World!=s.NewWorld ||
                Around(s.NewU-s.U,1<<(Finest-s.Level))>=Side/2 || Math.Abs(s.NewV-s.V)>=Side/2))
                arrival[s.Level]=0;
            (s.Now,s.Next,s.After,s.Ahead)=(s.After,s.Ahead,s.Now,s.Next);
            (s.World,s.U,s.V,s.Slot,s.Lead,s.Known,s.Ready)=(s.NewWorld,s.NewU,s.NewV,s.NewSlot,s.Sky.Lead,true,false);
            Upload(s);
        }

        void Upload(Sheet s)
        {
            s.Most=s.Water=0;
            foreach(var p in s.Peaks) (s.Most,s.Water)=(Mathf.Max(s.Most,p.x),Mathf.Max(s.Water,p.y));
            if(!near) return;
            var sheet=s.Globe ? chart : plate;
            var into=s.Globe ? far : near;
            int layer=s.Globe ? s.World : s.Level, count=s.Globe ? Air : Rings;
            for(int part=0;part<s.Paint.Length;part++)
            {
                sheet.SetPixelData(s.Paint[part],0);
                sheet.Apply(false,false);
                Graphics.CopyTexture(sheet,0,0,into,layer+part*count,0);
            }
        }

        void Show(float dt,double latitude,double longitude)
        {
            float most=0, water=0;
            for(int i=0;i<Rings;i++)
            {
                var s=rings[i];
                bool there=s.Known && s.World==World;
                double turn=s.Turn, x=(s.U+Side/2)*turn, y=(s.V+Side/2)*turn;
                // A sheet advances four cells at a time. Keep its blend continuous as
                // we cross that line and leave room for a row still being drawn.
                const int margin=6;
                double dx=longitude/(2*Math.PI)-x, dy=latitude/(2*Math.PI)-y;
                x+=Math.Clamp(dx-Math.Round(dx),-margin*turn,margin*turn);
                y+=Math.Clamp(dy,-margin*turn,margin*turn);
                x-=Math.Round(x);
                ring[i]=there ? new Vector4((float)x,(float)y,(float)((Side/2-1.5-margin)*turn),s.Share(seconds)) : Vector4.zero;
                if(there) arrival[i]=Mathf.Min(1,arrival[i]+Mathf.Min(dt,.05f)/1.6f);
                if(there && i<2 && arrival[i]>=1) (most,water)=(Mathf.Max(most,s.Most),Mathf.Max(water,s.Water));
                // Until the near maps are drawn nobody may rule out that something lies.
                else if(i<2) most=water=1;
            }
            for(int i=0;i<Air;i++)
            {
                shown[i]=globes[i].World==i ? Mathf.Min(1,shown[i]+dt) : 0;
                globe[i]=new Vector4(shown[i],globes[i].Share(seconds),0,0);
            }
            Shader.SetGlobalVectorArray(RingId,ring);
            Shader.SetGlobalFloatArray(ArrivalId,arrival);
            Shader.SetGlobalVectorArray(FarId,globe);
            Shader.SetGlobalVector(NearId,new Vector4(HasAir(World) ? World : -1,most,water,0));
        }

        internal bool Ready => rings[0].Known && rings[0].World==World;

#if UNITY_EDITOR
        // A still after a clock jump needs the new maps. Ready also accepts the
        // previous epoch while the workers catch up. Tick publishes completed
        // sheets and chooses the next job without advancing the weather clock.
        internal bool Settle(double latitude,double longitude,int waited)
        {
            Tick(latitude,longitude,seconds,.05f);
            if(fault!=null) throw new InvalidOperationException("Snow worker failed",fault);
            // A held view can spend its frame on the same queue as the low
            // priority workers. Tick still publishes only after every row returns.
            if(job is { } pending)
            {
                if(waited<0) return false;
                if(waited%120==0)
                    Debug.Log($"LOOK snow world={pending.NewWorld} globe={pending.Globe} level={pending.Level} slot={pending.NewSlot} rows={Volatile.Read(ref pending.Done)}/{pending.Down}");
                FillRows(pending);
                return false;
            }
            if(waited>0 && waited%120==0)
                Debug.Log($"LOOK snow idle world={World} ready={Ready} globe={shown[World]} arrival={string.Join(",",arrival)}");
            if(!Ready || shown[World]<1) return false;
            foreach(float weight in arrival) if(weight<1) return false;
            return true;
        }
#endif

        // Old snow on a parked ship is sampled once. Wait for the four fine
        // cells at the ship, even if the observer has already walked away.
        internal float? Parked(double latitude,double longitude,double at)
        {
            var s=rings[0];
            if(!Ready || seconds/s.Step<s.Slot || seconds/s.Step>s.Slot+1 ||
                Math.Abs(s.Lead-Math.Round(BinarySystem.Time-seconds))>600) return null;
            var (u,v)=First(s,latitude,longitude);
            if(Around(u-s.U,1<<Finest)>=Side/2-1 || Math.Abs(v-s.V)>=Side/2-1) return null;
            float height=Height(latitude*Radius,longitude*Radius);
            return Sample(latitude,longitude,height,Vector3.up,0,0,at).depth;
        }

        // As the shaders blend the maps, for spots that have their own warmth.
        internal (float depth,float wet) Lie(double latitude,double longitude,float height,Vector3 normal,float rock,float shade) =>
            Sample(latitude,longitude,height,normal,rock,shade,null);

        (float depth,float wet) Sample(double latitude,double longitude,float height,Vector3 normal,float rock,float shade,double? fineAt)
        {
            if(!HasAir(World)) return default;
            float warmer=Warmer(latitude,longitude,height,normal,rock,shade);
            Vector2 drift=default;
            float ground=0;
            double x=longitude/(2*Math.PI), y=latitude/(2*Math.PI);
            x-=Math.Round(x);
            float left=1, depth=0, wet=0;
            void Add(Sheet s,float share)
            {
                double u=x/s.Turn-.5, v=y/s.Turn-.5;
                int a=(int)Math.Floor(u), b=(int)Math.Floor(v);
                float p=(float)(u-a), q=(float)(v-b), way=s.Share(fineAt ?? seconds);
                for(int k=0;k<4;k++)
                {
                    int row=b+(k>>1);
                    if(s.Globe) row=Mathf.Clamp(row,-Tall/2,Tall/2-1);
                    int i=s.Index(a+(k&1),row);
                    float w=share*((k&1)==0 ? 1-p : p)*((k>>1)==0 ? 1-q : q);
                    depth+=w*At(Vector4.Lerp(s.Now[i].Depth,s.Next[i].Depth,way),warmer);
                    if(!s.Globe)
                    {
                        drift+=w*Vector2.Lerp(s.Now[i].Drift,s.Next[i].Drift,way);
                        ground+=w*s.Now[i].Ground;
                    }
                    wet+=w*Mathf.Lerp(s.Now[i].Wet,s.Next[i].Wet,way);
                }
            }
            if(fineAt.HasValue)
            {
                Add(rings[0],1);
                left=0;
            }
            for(int i=0;i<Rings && left>.004f;i++)
            {
                var r=ring[i];
                double dx=Math.Abs(x-r.x), m=Math.Max(Math.Min(dx,1-dx),Math.Abs(y-r.y));
                if(m>=r.z) continue;
                float share=left*arrival[i]*(1-SnowReading.Rise(.72f,1,(float)(m/r.z)));
                Add(rings[i],share);
                left-=share;
            }
            if(left>.004f && globes[World].World==World) Add(globes[World],left*shown[World]);
            // Match SnowDrift in SnowField.hlsl. The normal points down the
            // slope, so a positive projection puts this face in the lee.
            float strength=drift.magnitude;
            float lee=Mathf.Clamp(6*(normal.x*drift.x+normal.z*drift.y),-strength,strength);
            float crest=SnowReading.Rise(4,28,height-ground/Mathf.Max(.004f,1-left));
            float bias=lee-.85f*crest*(strength-Mathf.Abs(lee));
            return (Mathf.Min(Deep,depth*(1+.85f*bias)),wet);
        }

        static float At(Vector4 depth,float warmer)
        {
            float x=Mathf.Clamp((warmer-Coldest)/Between,0,3);
            int i=Mathf.Min(2,(int)x);
            return Mathf.Lerp(depth[i],depth[i+1],x-i);
        }

        // Match SnowWarmer in SnowField.hlsl.
        internal static float Warmer(double latitude,double longitude,float height,Vector3 normal,float rock,float shade)
        {
            var domain=Domain(World);
            var q=Point(latitude,longitude)*domain.w+(Vector3)domain;
            var sun=SolarSystem.Surface(World,latitude,longitude,0,BinarySystem.Time).Direction;
            float slope=Mathf.Clamp(Vector3.Dot(normal,sun)-sun.y,-.45f,.45f)*SnowReading.Rise(-.05f,.25f,sun.y);
            var r=RotateBand(q);
            return 1.7f*(Noise(q*.0027f)-.5f)+1.5f*(Noise(r*.0091f)-.5f)+1.3f*(Noise(q*.031f)-.5f)+1.1f*(Noise(r*.12f)-.5f)+7*slope+1.3f*rock-1.2f*shade-.02f*Mathf.Max(0,height);
        }

        // One place and all that has come down on it.
        internal readonly struct Cell
        {
            readonly int world;
            readonly Vector3 point;
            readonly double lead;
            readonly WorldClimate.Day day;
            readonly Vector4 old;
            readonly bool warm, meltOnly;

            internal Cell(in Sky sky,double longitude,double latitude,bool meltOnly=false)
            {
                this.meltOnly=meltOnly;
                world=sky.World;
                lead=sky.Lead;
                latitude=Math.Clamp(latitude,-Math.PI/2,Math.PI/2);
                point=PointOn(world,latitude,longitude);
                day=WorldClimate.DayAt(sky.Path,world,latitude,longitude,0);
                // Where even the hottest hour hardly thaws, snow stays from fall to fall.
                float hottest=day.Mean+day.Height*sky.Peak;
                old=default;
                for(int j=0;j<4;j++) old[j]=sky.Old*(1-SnowReading.Rise(-3,2,hottest+Coldest+j*Between));
                warm=day.Mean-day.Height*sky.Peak+Coldest>6;
            }

            // The last six hours: the first five in steps of six minutes.
            internal State Since(double until,double step)
            {
                var s=new State{Depth=old};
                // On marks of the clock, so that whoever asks later reads the same sky.
                double coarse=Math.Max(step,360), t=Math.Floor((until-(warm ? 2 : 6)*3600)/coarse)*coarse;
                for(;t<until-3600;t+=coarse) s=Pass(s,t+.5*coarse,coarse);
                for(double part;(part=Math.Min(step,until-t))>1;t+=part) s=Pass(s,t+.5*part,part);
                return s;
            }

            // What the sky does with it in so many seconds round a moment.
            internal State Pass(State s,double at,double span)
            {
                var (rain,storm,cover,wind)=Squall.Falls(world,point,(float)at);
                double when=at+lead-day.Epoch;
                float open=day.At(when), sun=Mathf.Max(0,day.Sun(when)), dt=(float)span;
                float flurry=.17f*SnowReading.Rise(.03f,.18f,.2f*cover+.8f*SnowReading.Rise(-.1f,1.05f,storm));
                // Half an hour of cold wind matters more than the latest gust.
                // Sample on the same clock as snowfall, including on a return.
                float speed=wind.magnitude;
                float carry=SnowReading.Rise(5,12,speed)*(1-SnowReading.Rise(0,3,open));
                var drift=new Vector2(wind.x,wind.z)*(carry/Mathf.Max(1,speed));
                s.Drift=Vector2.Lerp(s.Drift,drift,dt/(1800+dt));
                float melted=0;
                for(int j=0;j<4;j++)
                {
                    float celsius=open+Coldest+j*Between, frozen=1-SnowReading.Rise(.3f,2.8f,celsius);
                    float fall=frozen*Mathf.Clamp01(rain+flurry*(1-rain));
                    // Sun through a clear sky is worth some degrees, warm rain hurries it.
                    float thaw=Melt*Mathf.Max(0,celsius+3*sun*(1-.8f*cover))*(1+2*rain*(1-frozen));
                    float before=s.Depth[j];
                    float after=Mathf.Min(Deep,(before+dt*(Gain*fall+old[j]/Settling))/(1+dt/Settling));
                    float left=Mathf.Max(0,after-thaw*dt);
                    s.Depth[j]=left;
                    if(j is 1 or 2) melted+=.5f*(after-left);
                }
                float liquid=meltOnly?0:rain*SnowReading.Rise(.3f,2.8f,open);
                s.Wet=Mathf.Clamp01((s.Wet+.0025f*liquid*dt+1.3f*melted)/(1+dt/Drying));
                return s;
            }
        }

        internal static void Hide()
        {
            Shader.SetGlobalVectorArray(RingId,new Vector4[Rings]);
            Shader.SetGlobalVectorArray(FarId,new Vector4[WorldCount]);
            Shader.SetGlobalVector(NearId,new Vector4(-1,0,0,0));
        }

        public void Dispose()
        {
            stop=true;
            bell.Release(hands.Length);
            // A row can still be reading the native relief buffers until its worker exits.
            foreach(var hand in hands) hand.Join();
            bell.Dispose();
            Hide();
            foreach(var made in new UnityEngine.Object[]{near,far,plate,chart}) if(made) UnityEngine.Object.Destroy(made);
        }
    }
}

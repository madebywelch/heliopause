using System;
using UnityEngine;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // The hem of grazers on one bell wall. Seed and clock say where each one
    // belongs, so a guest finds the same hem. Only the minute after a step is
    // remembered, and every machine hears the same steps.
    internal readonly struct Hemlings
    {
        // Wet kilograms, from the web of the lake in the design of Rime: 22 t of
        // felt grow in a year on 8000 square metres, 9400 grazers of 250 g take
        // a third of that.
        internal const float Growth=22000f/8000, Share=1f/3, Appetite=22000f*Share/9400;
        internal const float Band=.42f, Reach=RimePit.Radius+4;
        const int Slices=90;

        internal readonly LifeLake.Mouth Mouth;
        internal readonly int Count;
        internal readonly float Area;         // felt they can graze, square metres
        readonly float from,to;

        internal Hemlings(LifeLake.Mouth mouth,in Tidefelt tide)
        {
            Mouth=mouth;
            var pit=new RimePit(mouth);
            float first=float.NaN,last=0;
            for(int i=0;i<Slices;i++)
            {
                float a=2*PI*(i+.5f)/Slices;
                var p=Out(mouth,a,RimePit.Radius);
                // They need water to climb into at every hour, the whole band
                // of them, or the cold breath would freeze them on the dry shelf.
                if(pit.Bottom(mouth.East+p.x,mouth.North+p.y)>tide.Low-.7f) continue;
                if(float.IsNaN(first)) first=a-PI/Slices;
                last=a+PI/Slices;
            }
            (from,to)=float.IsNaN(first)?(0,0):(first,last);
            Area=(to-from)*RimePit.Radius*(tide.High-tide.Low);
            Count=FloorToInt(Area*Growth*Share/Appetite);
        }

        internal static Vector2 Out(in LifeLake.Mouth m,float angle,float radius) =>
            radius*(Cos(angle)*m.Along+Sin(angle)*new Vector2(-m.Along.y,m.Along.x));

        internal float Roll(int i,uint salt) => OceanWorld.Hash(unchecked(Mouth.Seed^((uint)i*2654435761u+salt*0x9e3779b9u)));

        // The warm wet breath lets them graze above the water. When it dies they
        // climb down, and sit out the freezing one below the surface.
        internal static float Above(in LifeLake.Breath tide,bool set) =>
            tide.Out(set)?SmoothStep(0,1,tide.Draught/.28f):0;

        // Metres along the wall and height above the sea, and the way it faces.
        // Each one rasps round a loop of its own, three centimetres a minute.
        internal Vector2 Seat(int i,double now,float water,float above,out Vector2 facing)
        {
            float sense=Roll(i,2)<.5f?-1:1;
            float turn=2*PI*(float)((now/(900+200*Roll(i,1))+Roll(i,3))%1);
            // Neighbours never share a row.
            float row=(float)((i*.61803399+Roll(0,4))%1);
            // Additional grazers sit between the wild columns.
            float column=i<Count?i+.5f:i-Count+1f;
            var at=new Vector2((from+(to-from)*column/Count)*RimePit.Radius,
                water+Lerp(-.12f-Band*(1-row),.07f+Band*row,above));
            facing=new Vector2(-Sin(turn)*sense,Cos(turn)*.6f).normalized;
            return at+new Vector2(.09f*Cos(turn)*sense,.05f*Sin(turn));
        }

        // Seconds from a step until this one dares to rasp again. The far side first.
        internal float Wait(int i,float metres) => 60+40*(1-Clamp01(metres/(2*RimePit.Radius)))+6*Roll(i,5);
    }

    internal sealed partial class LifeFrost
    {
        sealed class Hem
        {
            internal Hemlings herd;
            internal readonly Longhand hand=new();
            internal Longhand other;
            internal uint band,bore;
            internal Vector2[] at;            // where each one sits now
            internal float[] shut,stride,wall;
            internal Vector3[] normal;        // east, up, north
            internal double[] wake;
            internal double then=double.NaN;
            internal int felt,next;
        }

        const float Pace=.0012f;              // metres a second, the most a sucker foot gives
        Hem hem;
        HemlingSound rasp;
        readonly RaycastHit[] wallHits=new RaycastHit[8];

        void Hemline(LifeLake lake,in LifeLake.Mouth m,in LifeLake.Breath tide,Vector3 root,Vector3 eye)
        {
            double now=BinarySystem.Time;
            uint band=AtMouth(m.Seed,FaunaKinds.Hemling);
            if(hem==null || hem.herd.Mouth.Seed!=m.Seed)
            {
                var herd=new Hemlings(m,new Tidefelt(lake,m));
                int n=herd.Count;
                hem=new Hem { herd=herd,at=new Vector2[n],shut=new float[n],stride=new float[n],wall=new float[n],normal=new Vector3[n],wake=new double[n] };
            }
            var h=hem;
            uint bore=AtMouth(m.Seed,FaunaKinds.Longhand);
            bool newBand=band!=h.band,newBore=bore!=h.bore;
            if(newBore) h.other=bore==0?null:new Longhand();
            h.band=band;
            h.bore=bore;
            int wild=h.herd.Count,count=band==0?wild:2*wild;
            if(newBand)
            {
                Array.Resize(ref h.at,count);
                Array.Resize(ref h.shut,count);
                Array.Resize(ref h.stride,count);
                Array.Resize(ref h.wall,count);
                Array.Resize(ref h.normal,count);
                Array.Resize(ref h.wake,count);
                h.next=0;
            }
            float water=lake.PoolLevel(m,now),above=Hemlings.Above(tide,m.Set),dt=(float)(now-h.then);
            // Just arrived, or the clock has jumped: take the places of the timetable.
            bool fresh=!(dt>=0 && dt<30);
            if(fresh) { dt=0; Array.Clear(h.wake,0,count); Array.Clear(h.shut,0,count); }
            h.then=now;
            while(Tremor.Next(ref h.felt,out var beat))
            {
                if(beat.Time>now || now-beat.Time>110) continue;
                var step=new Vector2((float)(beat.East-m.East),(float)ImpactField.Wrap(LifeLake.Home,beat.North-m.North));
                if(step.magnitude>Hemlings.Reach) continue;
                Footfall(h.hand,m,step,beat,root,now,BoreAngle);
                if(h.other!=null) Footfall(h.other,m,step,beat,root,now,PI-BoreAngle);
                for(int i=0;i<count;i++)
                    h.wake[i]=Math.Max(h.wake[i],beat.Time+h.herd.Wait(i,(Hemlings.Out(m,h.at[i].x/RimePit.Radius,RimePit.Radius)-step).magnitude));
            }
            Hunt(h,lake,m,tide,root,water,above,now,dt,fresh,h.hand,BoreAngle,0,0);
            if(h.other!=null)
                Hunt(h,lake,m,tide,root,water,above,now,dt,fresh || newBore,h.other,PI-BoreAngle,wild-1,bore);
            var heard=Vector3.zero;
            float loud=0;
            // Four walls a frame keep up with animals this slow.
            int probes=fresh || newBand?count:Min(4,count),probe=newBand?0:h.next;
            if(count>0) h.next=(h.next+probes)%count;
            for(int i=0;i<count;i++)
            {
                var goal=h.herd.Seat(i,now,water,above,out var facing);
                bool closed=now<h.wake[i];
                h.shut[i]=MoveTowards(h.shut[i],closed?1:0,dt*(closed?4:.3f));
                var from=h.at[i];
                bool arriving=fresh || (newBand && i>=wild);
                if(arriving) h.at[i]=goal;
                else if(h.shut[i]<=0) h.at[i]=Vector2.MoveTowards(from,goal,Pace*dt);
                float moved=arriving?0:(h.at[i]-from).magnitude;
                h.stride[i]=(h.stride[i]+moved*2*PI/.008f)%(2*PI);

                float angle=h.at[i].x/RimePit.Radius,y=h.at[i].y;
                var outward=Hemlings.Out(m,angle,1);
                var way=new Vector3(outward.x,0,outward.y);
                var axis=root+turn*new Vector3(0,y-m.Height,0);
                if((i-probe+count)%count<probes) h.wall[i]=Wall(axis,way,out h.normal[i]);
                if(i==0 && now<h.hand.gone) continue;
                if(i==wild-1 && h.other!=null && now<h.other.gone) continue;
                if(h.wall[i]<=0) continue; // Somebody has dug its wall away.
                var up=turn*h.normal[i];
                var along=turn*new Vector3(-way.z,0,way.x);
                // Angles run from the crack to its side, against east and north alike.
                var ahead=facing.x*along+facing.y*(turn*Vector3.up);
                // On the skin of felt, not on the rock under it.
                var place=axis+turn*way*h.wall[i]+up*.016f;
                if(i>=wild) Target(band,place,.16f);
                float awake=1-h.shut[i];
                models.Draw(new FaunaContact {
                    Species=FaunaKinds.Hemling,Herd=m.Seed,Id=1+(uint)i,Scale=.8f+.3f*h.herd.Roll(i,6),Maturity=1,Vitality=1,
                    Position=place,Normal=up,Up=up,Forward=ahead,Travel=Vector2.up,Phase=h.stride[i],
                    Speed=dt>0?moved/dt:0,Graze=awake,Rest=h.shut[i]
                },true);
                workers++;
                // Water swallows most of the rasping.
                float amplitude=awake*(y>water?1:.25f);
                float voice=amplitude*amplitude/(1+(place-eye).sqrMagnitude);
                loud+=voice;
                heard+=voice*place;
            }
            (rasp??=new HemlingSound()).Tick(game,loud>0?heard/loud:root,loud,Time.deltaTime);
        }

        // Out to the living wall. Zero where it is gone.
        float Wall(Vector3 axis,Vector3 way,out Vector3 normal)
        {
            const float start=RimePit.Radius-1, range=2;
            normal=-way;
            var ray=turn*way;
            int n=Physics.RaycastNonAlloc(axis+ray*start,ray,wallHits,range,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            float best=float.PositiveInfinity;
            for(int i=0;i<n;i++)
                if(wallHits[i].distance<best && wallHits[i].collider is MeshCollider c && c.sharedMesh && c.sharedMesh.name=="Dug ground")
                {
                    best=wallHits[i].distance;
                    normal=Quaternion.Inverse(turn)*wallHits[i].normal;
                }
            return best<1.5f?start+best:0;
        }
    }

    // Many small tongues on wet stone, like pencils. One source stands where most
    // of the awake ones near the listener are, so it returns from the far side.
    internal sealed class HemlingSound
    {
        const float Range=14;
        AudioSource voice;
        AudioClip clip;
        AudioLowPassFilter filter;
        float volume;

        static AudioClip Rasping()
        {
            const int rate=22050,length=rate*5;
            var buffer=new float[length];
            var random=new System.Random(83);
            for(int stroke=0;stroke<32;stroke++)
            {
                int start=random.Next(length),span=random.Next(rate/8,rate/3);
                float gain=.05f+.13f*(float)random.NextDouble(),tone=.35f+.4f*(float)random.NextDouble();
                float speed=65+70*(float)random.NextDouble();
                float smooth=0,slow=0,wet=0;
                for(int i=0;i<span;i++)
                {
                    float t=i/(float)span;
                    smooth+=((float)random.NextDouble()*2-1-smooth)*tone;
                    slow+=(smooth-slow)*.12f;
                    wet+=(smooth-slow-wet)*.5f;
                    // Each tongue slows as the teeth drag across the felt.
                    float teeth=.55f+.45f*Sin(2*PI*i*speed/rate*(1.2f-.2f*t));
                    // Strokes run over the end into the start, so the loop has no seam.
                    buffer[(start+i)%length]+=wet*gain*teeth*Sin(PI*t);
                }
            }
            var clip=AudioClip.Create("Hemling rasping",length,1,rate,false);
            clip.SetData(buffer,0);
            return clip;
        }

        internal void Tick(Expedition game,Vector3 at,float loud,float dt)
        {
            float gain=HearthSound.Gain(game,at,Range,out float cutoff);
            // Independent strokes add in power. Keep the first few audible across the bell.
            float goal=gain*Sqrt(Clamp01(loud*.5f));
            // A step silences the wall at once. It comes back slowly.
            volume=MoveTowards(volume,goal,dt*(goal<volume?4:.2f));
            if(loud<=0 || volume<=.0005f) { Quiet(); return; }
            if(!voice)
            {
                var go=new GameObject("Hemlings");
                go.transform.SetParent(game.weather.transform,false);
                voice=go.AddComponent<AudioSource>();
                (voice.playOnAwake,voice.spatialBlend,voice.dopplerLevel,voice.loop)=(false,1,0,true);
                (voice.rolloffMode,voice.minDistance,voice.maxDistance)=(AudioRolloffMode.Linear,2,Range);
                voice.clip=clip=Rasping();
                filter=go.AddComponent<AudioLowPassFilter>();
            }
            if(cutoff>0) filter.cutoffFrequency=cutoff;
            voice.transform.position=voice.isPlaying?Vector3.Lerp(voice.transform.position,at,1-Exp(-3*dt)):at;
            voice.volume=volume;
            if(!voice.isPlaying) voice.Play();
        }

        internal void Quiet()
        {
            volume=0;
            if(voice && voice.isPlaying) voice.Stop();
        }

        internal void Dispose()
        {
            if(voice) Object.Destroy(voice.gameObject);
            if(clip) Object.Destroy(clip);
        }
    }
}

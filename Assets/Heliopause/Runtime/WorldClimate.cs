using System;
using Unity.Mathematics;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // How warm it is, anywhere and at any time. Everything that asks reads it
    // here: the paint of the ground, plants and animals, snow, suit, visor, ship
    // and homes. It starts from the light that reaches a world, so moving a
    // world in the ephemeris moves its climate too.
    //   Zone     what grows and lies there, the mean of years
    //   Celsius  open ground and the air on it at one moment
    //   Day      the whole day of a place, known in advance
    // Nothing is remembered. Every answer follows from the place and the time.
    [AutoStaticsCleanup]
    public static partial class WorldClimate
    {
        // Albedo is the light a world throws back. Blanket is what its air keeps,
        // on Rime with the heat of the tides that Lumen raises in it. Swing is
        // how far a night without end would lie below the mean, in degrees, and lag
        // the hours that ground takes to follow the sun. Sand answers twice: its skin
        // within an hour, and what lies under it over more than a day.
        [NoAutoStaticsCleanup]
        static readonly (float albedo,float blanket,float swing,float lag,float deep,float slow)[] Table=
        {
            (.30f,30.517f,5,6,0,0),   // Vesper: open sea under white cloud
            (.55f,31.4f,31.8f,1,68,27), // Ochre: bright dust over deep dry sand
            (.20f,91.5f,3.5f,10,0,0), // Lumen: dark sea and moss under a deep wet sky
            (.62f,70.3f,14,7,0,0),    // Rime: white ground
            (.12f,0,0,0,0,0)          // Cinder: bare rock, which answers at once. See Bare
        };
        const float Zero=273.15f;
        // An index of 0 and of 1 in degrees. The bands of ground and life are cut on it.
        public const float Coldest=-35, Warmest=45;
        // Beyond these a suit loses the fight within minutes.
        public const float DeadlyHeat=75, DeadlyCold=-70;

        // Light at a distance over the light at Vesper, without its yearly change.
        public static float MeanLight(int world)
        {
            double r=SolarSystem.Distance/SolarSystem.MeanDistance(world);
            return (float)(r*r);
        }

        // Black globe in this light, in kelvin.
        static float Balance(int world) => 278.6f*Mathf.Pow(MeanLight(world)*(1-Table[world].albedo),.25f);

        // Mean over the year at the equator and the sea, in Celsius.
        public static float Mean(int world) => Balance(world)+Table[world].blanket-Zero;
        public static float Base(int world) => (Mean(world)-Coldest)/(Warmest-Coldest);

        // Warmth and rain over hundreds of kilometres, and how far they replace the
        // local mix. Match Climate in Geology.hlsl.
        internal static Vector3 Region(Vector3 p,Vector3 q,Vector3 r)
        {
            float t=Mathf.InverseLerp(140000,320000,p.magnitude),share=t*t*(3-2*t);
            if(share<=0) return default;
            return share*new Vector3(Noise(r*.0000021f+new Vector3(31,7,53))+.5f*Noise(q*.0000071f+new Vector3(13,3,29))-.75f,
                Noise(q*.0000023f+new Vector3(5,71,19))+.5f*Noise(r*.0000075f+new Vector3(43,61,2))-.75f,1);
        }

        // Warm and cold air of the land in index, about 0. Match LandWarmth in
        // Geology.hlsl. Countries some 95 km wide, 29 degrees from the coldest to the
        // warmest, bent so that no border runs straight, and within them four degrees
        // between one valley and the next. The warmth changes by .16 degrees in a kilometre
        // on the whole and nowhere by more than one, so every border is a belt.
        // The shift lays the countries of Vesper so that the first landing places and
        // the homes that stand there keep the warmth they were settled with.
        internal static float Field(Vector3 q,Vector3 r,Vector3 climate) =>
            .36f*(Noise(r*.0000105f+new Vector3(16,57,28)+Vector3.one*(.5f*(Noise(q*.000021f)-.5f)))-.5f)*(1-.5f*climate.z)+
            .055f*(Noise(q*.00015f)-.5f)+.80f*climate.x;

        // The cold poles lie where the sun never climbs high, which is over the axis
        // of the way round it. Vesper keeps those she was settled with: her days and
        // nights are mild, and homes stand there.
        static double3 Axis(int world) => world==0 ? new(1,0,0) : BinarySystem.Pole;
        internal static Vector4 Poles(int world)
        {
            var a=Axis(world);
            return new(Base(world),(float)a.x,(float)a.y,(float)a.z);
        }

        // Sine of the latitude that counts for warmth. Point is that of PointOn.
        internal static float Slant(int world,Vector3 point)
        {
            float radius=(float)RadiusOf(world);
            if(world==0) return point.x/radius;
            var a=Axis(world);
            return (point.x*(float)a.x+(point.y+radius)*(float)a.y+point.z*(float)a.z)/radius;
        }

        // The climate of a place, the same for everybody and for years. Elevation
        // is the ground above the sea: a hundred metres cost two degrees.
        public static ThermalZone Zone(int world,double latitude,double longitude,float elevation)
        {
            var p=PointOn(world,latitude,longitude);
            var domain=Domain(world);
            var q=p*domain.w+(Vector3)domain;
            var r=RotateBand(q);
            return new ThermalZone(world,Slant(world,p),Field(q,r,Region(p,q,r)),elevation);
        }

        // Share of the sea that is frozen over. Match SeaIce in MarineSky.hlsl.
        public static float SeaIce(int world,double latitude,double longitude)
        {
            if(!HasSea(world)) return 0;
            var p=PointOn(world,latitude,longitude);
            var domain=Domain(world);
            var q=p*domain.w+(Vector3)domain;
            var r=RotateBand(q);
            float land=Mathf.Clamp01(1+4*Base(world))*Field(q,r,Region(p,q,r));
            float t=Mathf.InverseLerp(.12f,.30f,Base(world)+land-ThermalZone.Polar*Slant(world,p)*Slant(world,p));
            return 1-t*t*(3-2*t);
        }

        // The sun over a whole world at one second: the way to it, the axis it
        // turns about and how fast. No world spins, so a year is one turn.
        internal struct Path
        {
            internal double Epoch, Rate; // radians a second
            internal double3 Sun, Axis;
            internal float Season;       // degrees, from the real distance
        }
        static readonly Path[] courses=new Path[WorldCount];

        static ref readonly Path Over(int world,double epoch)
        {
            ref var c=ref courses[world];
            if(c.Epoch==epoch && c.Rate>0) return ref c;
            int host=Host(world)<0?world:Host(world);
            var way=SolarSystem.Centre(epoch)-BinarySystem.Centre(world,epoch);
            var r=BinarySystem.Centre(host,epoch)-SolarSystem.Centre(epoch);
            var turn=math.cross(r,BinarySystem.Velocity(host,epoch)-Ephemeris.Speed(Ephemeris.Star,epoch));
            double far=math.length(way);
            c.Epoch=epoch;
            c.Rate=math.length(turn)/math.lengthsq(r);
            c.Sun=way/far;
            c.Axis=math.normalize(turn);
            c.Season=Balance(world)*((float)Math.Sqrt(SolarSystem.MeanDistance(world)/far)-1);
            return ref c;
        }

        // Where a visitor is best received: under the sun, but on a world whose noon
        // is deadly some hours before it, with the cool of the night still in the ground.
        internal static double3 Reception(int world,double epoch)
        {
            ref readonly var c=ref Over(world,epoch);
            if(!HasAir(world) || Range(world).day<DeadlyHeat) return c.Sun;
            math.sincos(.96,out double s,out double t);
            return c.Sun*t+math.cross(c.Axis,c.Sun)*s;
        }

        // Degrees that the hour adds at an angle past noon, where the sun stands
        // overhead at noon. Lower suns give it in proportion. Over a day the sum is
        // nothing, so Zone is the true mean, and that of a cellar.
        const int Turn=128;
        static readonly float[][] held=new float[WorldCount][];
        static float Held(int world,double angle)
        {
            var w=held[world]??=Follow(world);
            double x=(angle/(2*Math.PI)+2)*Turn;
            int i=(int)x;
            return Mathf.Lerp(w[i%Turn],w[(i+1)%Turn],(float)(x-i));
        }
        static float[] Follow(int world)
        {
            const int Fine=16;
            var w=new float[Turn];
            void Add(float swing,float lag)
            {
                if(swing<=0) return;
                double slow=lag*3600*2*Math.PI/SolarSystem.DayOf(world),step=2*Math.PI/(Turn*Fine),h=1/Math.PI;
                for(int n=0;n<12*Turn*Fine;n++)
                {
                    if(n%Fine==0 && n>=11*Turn*Fine) w[n/Fine%Turn]+=swing*(float)(Math.PI*h-1);
                    h+=(Math.Max(0,Math.Cos((n+.5)*step))-h)*(1-Math.Exp(-step/slow));
                }
            }
            Add(Table[world].swing,Table[world].lag);
            Add(Table[world].deep,Table[world].slow);
            return w;
        }

        // The day of one place, before and behind. It costs a noise lookup and some
        // sums, so life may ask for a place a few times a second, and then read At
        // as often as it likes.
        public readonly struct Day
        {
            public readonly int World;
            public readonly float Now, High, Low;
            // Seconds until the middle of the sun crosses the horizon. Hills and
            // eclipses are left out, and a few minutes of a long day.
            public readonly double Sunrise, Sunset, Length;
            public bool Sunlit => Sunset<Sunrise;
            readonly float mean, height;
            internal float Mean => mean;
            internal float Height => height;
            internal readonly double Epoch; // of the moment that seconds are counted from
            readonly double angle, rate;
            readonly double3 up;
            readonly float zone;

            internal Day(int world,double3 up,float zone,float height,double angle,in Path path,bool extremes) : this()
            {
                (World,this.up,this.zone,this.height,this.angle)=(world,up,zone,height,angle);
                (mean,rate,Epoch)=(HasAir(world) ? zone+path.Season : 0,path.Rate,path.Epoch);
                static double Ahead(double a) => a-2*Math.PI*Math.Floor(a/(2*Math.PI));
                Length=2*Math.PI/rate;
                if(!extremes) return;
                Sunset=Ahead(Math.PI/2-angle)/rate;
                Sunrise=Ahead(-Math.PI/2-angle)/rate;
                Now=At(0);
                (High,Low)=(Now,Now);
                for(int i=0;i<64;i++)
                {
                    float t=At(i*Length/64);
                    (High,Low)=(Mathf.Max(High,t),Mathf.Min(Low,t));
                }
            }

            // Degrees in so many seconds from now, also behind.
            public float At(double seconds)
            {
                double a=angle+seconds*rate;
                if(!HasAir(World)) return Bare(World,MeanLight(World)*height*Mathf.Max(0,(float)Math.Cos(a)));
                return mean+height*Held(World,a-2*Math.PI*Math.Floor(a/(2*Math.PI)));
            }

            // Sine of the height of the sun, as the day goes.
            public float Sun(double seconds=0) => height*(float)Math.Cos(angle+seconds*rate);

            // Seconds until it first gets hotter than this, or colder. Zero if it
            // is so now, infinite if it never does.
            public double Until(float celsius,bool hotter)
            {
                var day=this;
                bool Past(double t)
                {
                    // Ochre can gain ten degrees on a fixed-rate forecast by morning.
                    // Its whole day fits within one ephemeris span, so the two cached
                    // stretches cover the search even across a boundary.
                    float air=day.World==OchreStorms.World
                        ? DayAt(Over(day.World,day.Epoch+t),day.World,day.up,day.zone,false).At(0)
                        : day.At(t);
                    return hotter ? air>=celsius : air<=celsius;
                }
                if(Past(0)) return 0;
                const int parts=96;
                for(int i=1;i<=parts;i++)
                {
                    if(!Past(i*Length/parts)) continue;
                    double a=(i-1)*Length/parts,b=i*Length/parts;
                    for(int k=0;k<8;k++) { double c=.5*(a+b); if(Past(c)) b=c; else a=c; }
                    return b;
                }
                return double.PositiveInfinity;
            }

            // Deadly outside a ship or a home, and how long until that begins or ends.
            public bool Deadly => Now>=DeadlyHeat || Now<=DeadlyCold;
            public double UntilDeadly => Math.Min(Until(DeadlyHeat,true),Until(DeadlyCold,false));
            public double UntilSafe => Now>=DeadlyHeat ? Until(DeadlyHeat-.1f,false) : Now<=DeadlyCold ? Until(DeadlyCold+.1f,true) : 0;
        }

        // Ground is metres above the sea.
        public static Day DayAt(int world,double latitude,double longitude,float ground,double epoch) =>
            DayAt(Over(world,epoch),world,latitude,longitude,ground,true);

        // For other threads, which bring the way of the sun along: Over keeps the last one.
        internal static Path Way(int world,double epoch) => Over(world,epoch);
        // Most that the hour adds where the sun climbs to the zenith.
        internal static float Peak(int world)
        {
            float most=0;
            for(int i=0;i<Turn;i++) most=Mathf.Max(most,Held(world,i*2*Math.PI/Turn));
            return most;
        }
        internal static Day DayAt(in Path c,int world,double latitude,double longitude,float ground,bool extremes=false)
        {
            float zone=HasAir(world) ? Zone(world,latitude,longitude,Mathf.Max(0,ground)).Celsius : 0;
            return DayAt(c,world,Orbit.Radial(latitude,longitude),zone,extremes);
        }

        static Day DayAt(in Path c,int world,double3 up,float zone,bool extremes)
        {
            var noon=up-c.Axis*math.dot(up,c.Axis);
            double height=math.length(noon);
            noon=height>1e-9 ? noon/height : math.normalize(math.cross(c.Axis,new double3(0,0,1)));
            double angle=Math.Atan2(math.dot(math.cross(noon,c.Sun),c.Axis),math.dot(noon,c.Sun));
            return new Day(world,up,zone,(float)height,angle,c,extremes);
        }

        // Ground without air in so much light. It has no neighbour to share with.
        static float Bare(int world,float light) =>
            Mathf.Pow(Mathf.Pow(394,4)*light*(1-Table[world].albedo)+Mathf.Pow(95,4),.25f)-Zero;

        // Open ground and the air on it at a place, a height and a second. Ground
        // and altitude are metres above the sea. Climbing costs a degree in 150 m,
        // up to eleven kilometres.
        public static float Celsius(int world,double latitude,double longitude,float ground,float altitude,double epoch)
        {
            ground=Mathf.Max(0,ground);
            float now=Moment(world,latitude,longitude,ground,epoch);
            return HasAir(world) ? now-.0065f*Mathf.Clamp(altitude-ground,0,11000) : now;
        }

        // Now of DayAt, without the rest of the day.
        static float Moment(int world,double latitude,double longitude,float ground,double epoch)
        {
            ref readonly var c=ref Over(world,epoch);
            var up=Orbit.Radial(latitude,longitude);
            if(!HasAir(world)) return Bare(world,MeanLight(world)*Mathf.Max(0,(float)math.dot(up,c.Sun)));
            var noon=up-c.Axis*math.dot(up,c.Axis);
            double height=math.length(noon),angle=Math.Atan2(math.dot(math.cross(noon,c.Sun),c.Axis),math.dot(noon,c.Sun));
            return Zone(world,latitude,longitude,ground).Celsius+c.Season+(float)height*Held(world,angle);
        }

        // Even a narrow shaft can admit the whole beam. The rest of the sky
        // governs how much the surrounding rock tempers the day or night.
        // Water up to the hips draws heat from both.
        public static float Felt(float open,float mean,float shade,float roof,bool daylight=true,float water=0)
        {
            float beam=daylight ? .45f*Mathf.Max(0,open-mean) : 0;
            float ambient=Mathf.Lerp(open-beam,mean,.94f*Mathf.Max(roof,water));
            return ambient+beam*(1-shade)*(1-.94f*water);
        }

        // The hottest hour and the end of the night at the equator, for the map.
        public static (float day,float night) Range(int world)
        {
            if(!HasAir(world)) return (Bare(world,MeanLight(world)),Bare(world,0));
            float mean=Mean(world),most=0,least=0;
            for(int i=0;i<Turn;i++)
            {
                float hour=Held(world,i*2*Math.PI/Turn);
                (most,least)=(Mathf.Max(most,hour),Mathf.Min(least,hour));
            }
            return (mean+most,mean+least);
        }

        // What a room costs to keep between 5 and 35 degrees, over the power of its air.
        public static float Keep(float celsius) => Mathf.Clamp((5-celsius)/40,0,2)+Mathf.Clamp((celsius-35)/30,0,2);
    }
}

using UnityEngine;

namespace Heliopause
{
    public sealed class StormAudio
    {
        public AudioSource Wind {get;}
        public AudioSource Rain {get;}
        public AudioSource Gust {get;}
        public AudioSource Thunder {get; private set;}
        public int ThunderCount {get; private set;}
        public float ThunderDelay => rolls[0].delay > 0 && rolls[1].delay > 0
            ? Mathf.Min(rolls[0].delay,rolls[1].delay) : Mathf.Max(rolls[0].delay,rolls[1].delay);
        public float Exposure {get; private set;}
        internal float Cave, Hole, HolePan;
        // What the listener's helmet and the air leave of the open sky.
        public float Cutoff {get; set;}=22000;
        // The home around the listener. A ship has its own rules below.
        public Hearing.Passage Home {get; set;}=Hearing.Passage.Open;

        // How much new snow dulls the open air, from none to a deep cover.
        public float Hush {get; set;}

        // Constant noise tires the ear. Steady wind and rain, here, in Soundscape and
        // in ShipAcoustics, are held back by this much.
        internal const float Bed=.62f;

        // Away from exposed peaks only a storm carries steady wind.
        internal static float Blow(float speed) => Mathf.Pow(Rise(17,28,speed),1.2f);
        // Air torn past an open door in flight, or past someone falling.
        static float Rush(float speed) => Mathf.Pow(Rise(12,50,speed),.8f);
        static float Rise(float from,float to,float v) => Mathf.Clamp01((v-from)/(to-from));

        // The wind that lasts, without its gusts. Every steady wind follows it.
        public float Settled {get; private set;}
        // Sand or snow that streams past takes the place of the wind.
        public float Drift {get; set;}
        // Behind the glass the rain is on the helmet, and Soundscape has it.
        public float Helmet {get; set;}
        // What a piece of music leaves of the weather. Thunder is not asked.
        public float Others {get; set;}=1;
        // What a terrain call leaves of all of it, thunder too.
        public float Yield {get; set;}=1;
        // What a rock or a hull upwind leaves of the wind, and the earth overhead.
        public float Lee {get; set;}=1;
        public float Sky {get; set;}=1;
        // How fast the listener is carried through the air.
        public float Motion {get; set;}

        // On foot the rain replaces the wind. Thunder leads the rain, and a
        // struggling suit takes precedence even over thunder.
        internal float OnFoot {get; private set;}
        float dangerLevel;
        float downpour, rumble, visor;
        float summit, daylight;
        internal float ThunderGain => 1-rumble;
        internal float HeelGain => Mathf.Lerp(1,.15f,OnFoot)*ThunderGain;
        float WeatherGain => 1-.8f*dangerLevel;
        internal float RainGain => WeatherGain*(1-.4f*rumble);

        bool cloth, swift;
        float roof, nextDrop, hull, covered;
        readonly AudioSource patter;
        readonly Takes drops=new("Ship/Drop",3);
        readonly System.Random scatter=new(391);

        static bool UnderCloth(HomeField home,Vector3 ear)
        {
            if(home?.Here is not HomeSite site || home.Gas==null ||
                !HomeShape.CellAt(home.Into(site,ear),out var cell)) return false;
            var above=HomeShape.Key(HomeShape.X(cell),HomeShape.Z(cell),HomeShape.Storey(cell)+1,HomeShape.Floor);
            return site.Parts.TryGetValue(above,out var panel) && panel.Kind==HomeKind.FieldRoof;
        }

        internal void Walk(Expedition game,float danger,float dt)
        {
            var air=game.weather.LocalAir;
            cloth=game.Outside && !game.Exterior && UnderCloth(game.Home,game.eyes.transform.position);
            swift=Hearing.InsideSwift(game);
            bool exposed=game.Seat==Expedition.Station.Walking && !game.Exterior && game.Outside &&
                !game.InOrbit && !Home.Indoors && air.Density>0 && game.Settings.weather>0;
            // Follow the same twilight as Weather.LightSky. Only the steady summit
            // wash loses 10 dB at night. Storms and moving air keep their own level.
            float peak=0;
            if(exposed && game.weather.Surroundings is Soundscape landscape)
            {
                ref readonly var ground=ref landscape.Here;
                peak=ground.Bare*ground.Land*(1-ground.Submerged)*(1-ground.Cover)*Sky*(1-Cave);
                if(peak>0)
                    daylight=Mathf.SmoothStep(0,1,Rise(-.18f,.13f,SolarSystem.Observe(game).Direction.y));
            }
            summit=Mathf.MoveTowards(summit,peak,dt/.8f);
            float storm=exposed ? Rise(.2f,.45f,air.Storm)*Sky : 0;
            OnFoot=Mathf.MoveTowards(OnFoot,storm,dt/.8f);
            dangerLevel=Mathf.MoveTowards(dangerLevel,OnFoot*danger,dt/(OnFoot*danger>dangerLevel ? .2f : 2));
            downpour=Mathf.MoveTowards(downpour,storm*Rise(.1f,.35f,air.Rain),dt/.8f);
            // A roll lasts ten seconds and is loud for three or four. Its quiet tail
            // gives the ground back to the boots.
            float roar=OnFoot>0 ? OnFoot*Rise(.01f,.04f,Mathf.Max(Loudness(rolls[0]),Loudness(rolls[1]))) : 0;
            rumble=Mathf.MoveTowards(rumble,roar,dt/(roar>rumble ? .2f : 1.5f));
        }

        // What a roll sends to the ear right now, not whether its file still runs.
        float Loudness(Roll roll) => !roll.source.isPlaying ? 0 :
            roll.source.volume*Mathf.Max(Strength(roll.source.clip,roll.age),.5f*Strength(roll.tail,roll.age));

        float Strength(AudioClip clip,float seconds)
        {
            if(!clip || seconds>=clip.length || clip.loadState!=AudioDataLoadState.Loaded) return 0;
            int start=Mathf.Clamp((int)(seconds*clip.frequency),0,Mathf.Max(0,clip.samples-heard.Length/clip.channels));
            if(!clip.GetData(heard,start)) return 0;
            float sum=0;
            foreach(float sample in heard) sum+=sample*sample;
            return Mathf.Sqrt(sum/heard.Length);
        }

        // Consecutive discharges can arrive out of order. Even at the far
        // edge of the cloud bank only two can be in transit at once.
        sealed class Roll
        {
            public AudioSource source;
            public AudioLowPassFilter filter;
            public Vector3 direction;
            public float delay, strength, range, metres, fade, age;
            // The softer roll behind a near crack.
            public AudioClip tail;
        }

        readonly Roll[] rolls = new Roll[2];
        readonly float[] heard = new float[4096];
        readonly Takes near, middle, far;
        readonly System.Random random = new System.Random(731);
        readonly AudioLowPassFilter gustFilter, windFilter, rainFilter;
        int lightning;
        bool running;
        internal static float Immersion(Squall air) => Mathf.InverseLerp(.09f,.85f,air.CloudDepth);
        float level, mean, cooldown, gustGain, cloud;

        public StormAudio(AudioSource wind, AudioSource rain, AudioSource fans=null)
        {
            AudioClip Load(string name) => Resources.Load<AudioClip>("Storm/"+name);
            AudioSource Voice(string name, AudioClip clip, bool loop=false)
            {
                var child = new GameObject(name);
                child.transform.SetParent(wind.transform,false);
                var voice = child.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.volume = 0;
                voice.loop = loop;
                voice.clip = clip;
                return voice;
            }

            // The scene's sources share one object, and so would their filters.
            // Hand their part to voices of their own.
            wind.Stop();
            rain.Stop();
            wind.volume = rain.volume = 0;
            Wind = Voice("Wind",Load("Air"),true);
            windFilter = Wind.gameObject.AddComponent<AudioLowPassFilter>();
            Rain = Voice("Rain",Load("Rain"),true);
            rainFilter = Rain.gameObject.AddComponent<AudioLowPassFilter>();
            // Slow the short drop takes and take the glass ring off for the taut cloth.
            patter=Voice("Rain on shelter",null);
            patter.pitch=.72f;
            patter.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency=2200;
            // The scene still holds a cabin fan. A parked ship is quiet.
            if(fans)
            {
                fans.Stop();
                fans.volume=0;
            }
            Gust = Voice("Wind gust",Load("Gust"));
            gustFilter = Gust.gameObject.AddComponent<AudioLowPassFilter>();
            // Share the shuffle so equal-length names cannot pair each crack with the same tail.
            Takes Bank(string name) => new Takes("Storm/"+name,3,Load(name),random);
            near = Bank("ThunderNear");
            middle = Bank("ThunderRoll");
            far = Bank("ThunderFar");
            for (int i=0;i<rolls.Length;i++)
            {
                var voice = Voice("Thunder",null);
                rolls[i] = new Roll {source=voice, filter=voice.gameObject.AddComponent<AudioLowPassFilter>()};
            }
            Thunder = rolls[0].source;
        }

        // A strike is panned by hand. This is where it fell, in deck space.
        internal bool Site(AudioSource voice,Expedition game,out Vector3 at)
        {
            at = default;
            foreach(var roll in rolls)
                if(roll.source==voice)
                {
                    at = game.eyes.transform.position+Quaternion.Inverse(game.Rotation)*roll.direction*roll.metres;
                    return true;
                }
            return false;
        }

        public static float Aperture(Expedition game)
        {
            if(game.Outside || game.Exterior) return game.Passage.Gain*(1-game.weather.StormSound.Cave);
            float distance = (game.eyes.transform.position-game.seal.transform.position).sqrMagnitude;
            float opening = game.HatchAperture*(.20f+.80f/(1+.32f*distance));
            if(opening>0) opening*=VesselAudio.ThroughDoors(game,game.ObservedHull.Air.Entry);
            if(game.ObservedRamp is SternGate ramp && ramp.Aperture>0)
            {
                float stern=(game.eyes.transform.position-ramp.Sill-Vector3.up*1.3f).sqrMagnitude;
                float aft=ramp.Aperture*(.16f+.84f/(1+.085f*stern));
                opening=Mathf.Max(opening,aft*VesselAudio.ThroughDoors(game,ShipAir.Room.Cargo));
            }
            // A hold without an outer door hears the weather as well as anybody under a roof.
            if(game.ObservedHull.Air.Airy)
            {
                float way=game.AirRoom==ShipAir.Room.Cargo ? 1 : game.Bay?.CargoDoor?.Aperture??0;
                if(game.AirRoom is ShipAir.Room.Cabin or ShipAir.Room.WetRoom) way*=game.Bay?.Door.Aperture??0;
                opening=Mathf.Max(opening,.7f*way*VesselAudio.ThroughDoors(game,ShipAir.Room.Cargo));
            }
            return game.Atmosphere.Leaking(game.AirRoom) ? Mathf.Lerp(.34f,1,opening) : opening;
        }

        // A silent bed gives its voice back and resumes where it left off.
        static void Level(AudioSource voice,float volume)
        {
            voice.volume = volume;
            if(volume>0) { if(!voice.isPlaying && voice.clip) voice.Play(); }
            else if(voice.isPlaying) voice.Pause();
        }

        public void Stop()
        {
            if(!running) return;
            running = false;
            level = cooldown = cloud = summit = 0;
            Wind.volume = Rain.volume = Gust.volume = 0;
            roof = nextDrop = hull = covered = 0;
            patter.Stop();
            Wind.Stop();
            Rain.Stop();
            Gust.Stop();
            foreach(var roll in rolls)
            {
                roll.delay = 0;
                roll.source.volume = 0;
                roll.source.Stop();
            }
        }

        public void Tick(Squall air,Vector3 relativeWind,Vector3 listenerRight,float exposure,float ambience,float dt)
        {
            if(dt<=0 || AudioListener.pause) return;
            Exposure = Mathf.MoveTowards(Exposure,exposure,dt*5);
            if(air.Density<=0)
            {
                Stop();
                lightning = air.Lightning;
                return;
            }
            float speed = relativeWind.magnitude;
            float breeze = Mathf.Pow(Mathf.Clamp01(speed/24),.72f);
            float pan = -Vector3.Dot(relativeWind.normalized,listenerRight);
            if(!running)
            {
                running = true;
                mean = Settled = air.Wind.magnitude;
            }
            Settled = Mathf.Lerp(Settled,air.Wind.magnitude,1-Mathf.Exp(-dt/12));
            float weather = Blow(Settled*Lee)*Sky;
            float steady = weather*(1-Drift)*(1-downpour);
            float rush = Rush(Motion);
            float blow = Mathf.Max(steady,rush);
            level = Mathf.MoveTowards(level,1,dt*3);
            float gain = ambience*level*Mathf.Sqrt(air.Density)*Yield;
            // Thunder is brief and keeps its level.
            float bed = gain*Bed*(1-.4f*Hush)*Others;
            float wet = Mathf.Sqrt(air.Rain);
            // The same storm heard through the shaft loses its high end.
            float hum=Hole*Blow(air.SurfaceWind.magnitude);
            // Swift transmits a little storm vibration even when sealed. The open
            // path replaces it. Air rushing past in flight still needs an opening.
            hull=Mathf.MoveTowards(hull,swift ? .04f : 0,dt*.45f);
            float windPath=Mathf.Max(Exposure,hull);
            float heardWind=Mathf.Max(windPath*steady,Exposure*rush);
            // Reuse the wind voice. Rain and blowing grains still take its place.
            // Keep the steady wash below the softest rock heel even at full exposure.
            float peak=Exposure*summit*Rise(3,12,Settled*Lee)*(1-Drift)*(1-downpour)*Mathf.Lerp(.0316f,.1f,daylight);
            float peakShare=peak>0 ? Rise(0,peak,peak-heardWind) : 0;
            heardWind=Mathf.Max(heardWind,peak);
            Level(Wind,bed*(.55f*heardWind+.24f*hum)*WeatherGain);
            Wind.panStereo = Mathf.Lerp(pan*.52f,HolePan,Hole);
            Wind.pitch = Mathf.Lerp(.84f+.27f*blow,.64f,Hole);
            // Even with the visor closed, the roof drums above the listener.
            // Give the outside wash the foreground as the door opens.
            roof=Mathf.MoveTowards(roof,cloth?1:0,dt*5);
            patter.volume=bed*RainGain*roof*wet*(1-.75f*Exposure);
            if(patter.volume<=0) nextDrop=0;
            else if((nextDrop-=dt)<=0)
            {
                nextDrop=(.55f+.9f*(float)scatter.NextDouble())/(1+7*wet);
                var drop=drops.Next();
                // The short takes are 14 dB too quiet to lead the wash through the cloth.
                if(drop) patter.PlayOneShot(drop,5*(.65f+.35f*(float)scatter.NextDouble()));
            }
            // For a bare head in the open, at an open door or under the roof of a home.
            // The visor can close in one frame. Give helmet rain time to fade in.
            visor = Helmet==0 ? 0 : Mathf.MoveTowards(visor,Helmet,dt/.8f);
            // Helmet taps fade under cloth before the visor actually lifts.
            // Crossfade to the rain through the door as the head comes under cover.
            covered=Mathf.MoveTowards(covered,cloth?1:0,dt/.8f);
            float taps=Mathf.Lerp(Helmet,visor,OnFoot)*(1-covered);
            Level(Rain,bed*RainGain*wet*(1-taps)*.56f*Exposure);
            Rain.panStereo = pan*breeze*.29f;
            Rain.pitch = .86f+.14f*Exposure+.045f*breeze;

            // Measure gusts against prevailing air, not a pilot accelerating.
            float flow = air.Wind.magnitude;
            mean = Mathf.Lerp(mean,flow,1-Mathf.Exp(-dt/4));
            cooldown -= dt;
            if(flow-mean>1.35f && weather>.1f && downpour<1 && cooldown<=0 && Gust.clip && !Gust.isPlaying)
            {
                cooldown = 30;
                gustGain = Mathf.Clamp01((flow-mean)*.55f);
                Gust.Play();
            }
            Gust.panStereo = pan*.65f;
            Gust.volume = bed*WeatherGain*(1-downpour)*gustGain*Mathf.Sqrt(weather)*.34f*windPath;
            float cutoff = Mathf.Min(Home.Cutoff,Hearing.Aperture(Cutoff,Exposure));
            if(swift) cutoff=Mathf.Lerp(360,cutoff,Mathf.Clamp01(Exposure*4));
            // Dull the distant weather, leaving nearby impacts and warnings clear.
            cloud=Mathf.Lerp(cloud,Immersion(air),1-Mathf.Exp(-7*dt));
            windFilter.cutoffFrequency = rainFilter.cutoffFrequency = gustFilter.cutoffFrequency =
                Mathf.Lerp(cutoff,Mathf.Min(650,cutoff*.6f),cloud);
            if(peakShare>0)
            {
                float open=windFilter.cutoffFrequency;
                float top=Mathf.Lerp(480,5500,daylight);
                windFilter.cutoffFrequency=Mathf.Lerp(open,Mathf.Min(open,top),peakShare);
            }
            if(Hole>0) windFilter.cutoffFrequency=Mathf.Min(windFilter.cutoffFrequency,520);
            Thunderstorm(air,listenerRight,gain*WeatherGain,dt);
        }

        void Thunderstorm(Squall air,Vector3 right,float gain,float dt)
        {
            if(air.Lightning!=lightning)
            {
                lightning = air.Lightning;
                var roll = rolls[lightning%2];
                float metres = air.Discharge.magnitude;
                roll.metres = metres;
                roll.delay = metres/Hearing.SpeedOfSound;
                roll.range = Mathf.InverseLerp(600,2850,metres);
                roll.direction = air.Discharge.normalized;
                roll.strength = Mathf.Sqrt(air.DischargeStrength)*Mathf.Lerp(.65f,.32f,roll.range);
            }
            foreach(var roll in rolls)
            {
                roll.age += dt*roll.source.pitch;
                if(roll.delay>0)
                {
                    roll.delay = Mathf.Max(0,roll.delay-dt);
                    if(roll.delay==0)
                    {
                        var bank = roll.metres<1320 ? near : roll.metres<1830 ? middle : far;
                        if(bank==middle) roll.strength *= .7f;
                        var take = bank.Next();
                        if(!take) continue;
                        roll.fade = roll.age = 0;
                        Thunder = roll.source;
                        Thunder.clip = take;
                        Thunder.pitch = .95f+.1f*(float)random.NextDouble();
                        Thunder.Play();
                        // The nearest channel cracks first. Its softer roll shares the same pan and shelter.
                        roll.tail = bank==near ? middle.Next() : null;
                        if(roll.tail) Thunder.PlayOneShot(roll.tail,.5f);
                        ThunderCount++;
                    }
                }
                if(!roll.source.clip) continue;
                // A new strike takes over from the previous tail.
                if(roll.source!=Thunder) roll.fade = Mathf.MoveTowards(roll.fade,OnFoot,dt/.25f);
                roll.source.volume = gain*(1-Cave)*(1-roll.fade)*roll.strength*(Home.Indoors ? Home.Rumble : Mathf.Lerp(swift?.09f:.58f,1,Exposure));
                roll.source.panStereo = .58f*Vector3.Dot(roll.direction,right);
                roll.filter.cutoffFrequency = Mathf.Min(Home.Cutoff,Mathf.Min(Cutoff,Mathf.Lerp(swift?450:1400,13500,Exposure*Exposure))*(1-.47f*roll.range));
            }
        }
    }
}

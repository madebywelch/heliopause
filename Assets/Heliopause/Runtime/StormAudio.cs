using UnityEngine;

namespace Heliopause
{
    public sealed class StormAudio
    {
        public AudioSource Wind {get;}
        public AudioSource Rain {get;}
        public AudioSource Roof {get;}
        public AudioSource Hull {get;}
        public AudioSource Gust {get;}
        public AudioSource Thunder {get; private set;}
        public int ThunderCount {get; private set;}
        public float ThunderDelay => rolls[0].delay > 0 && rolls[1].delay > 0
            ? Mathf.Min(rolls[0].delay,rolls[1].delay) : Mathf.Max(rolls[0].delay,rolls[1].delay);
        public float Exposure {get; private set;}
        // What the listener's helmet and the air leave of the open sky.
        public float Cutoff {get; set;}=22000;
        // The home around the listener. A ship has its own rules below.
        public Hearing.Passage Home {get; set;}=Hearing.Passage.Open;

        // How much new snow dulls the open air, from none to a deep cover.
        public float Hush {get; set;}

        // Constant noise tires the ear. Every steady wind and rain bed, here,
        // in Soundscape and in ShipAcoustics, is held back by this much.
        internal const float Bed=.62f;

        // Wind is heard when it is news. A day's breeze is silent, a strong wind
        // fades in and only a storm is full. High bare ground hears a little sooner.
        internal static float Blow(float speed,float bare) =>
            Mathf.Max(Mathf.Pow(Rise(10,24,speed),1.4f),.25f*bare*Rise(3,12,speed));
        // What still leans on a shut hull or the walls of a home.
        static float Gale(float speed) => Mathf.SmoothStep(0,1,Rise(17,26,speed));
        // Air torn past an open door in flight, or past someone falling.
        static float Rush(float speed) => Mathf.Pow(Rise(6,50,speed),.8f);
        static float Rise(float from,float to,float v) => Mathf.Clamp01((v-from)/(to-from));

        // The wind that lasts, without its gusts. Every steady wind follows it.
        public float Settled {get; private set;}
        // How far the ground stands above the land around, from 0 to 1.
        public float Bare {get; set;}
        // What a rock or a hull upwind leaves of the wind, and the earth overhead.
        public float Lee {get; set;}=1;
        public float Sky {get; set;}=1;
        // How fast the listener is carried through the air.
        public float Motion {get; set;}

        // Consecutive discharges can arrive out of order. Even at the far
        // edge of the cloud bank only two can be in transit at once.
        sealed class Roll
        {
            public AudioSource source;
            public AudioLowPassFilter filter;
            public Vector3 direction;
            public float delay, strength, range, metres;
            public AudioClip take;
        }

        readonly Roll[] rolls = new Roll[2];
        readonly AudioClip near, middle, far;
        readonly AudioLowPassFilter gustFilter, windFilter, rainFilter;
        int lightning;
        bool running;
        float level, mean, cooldown, gustGain;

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

            // The scene's sources share one object, where a filter would dull
            // the cabin fan as well. Hand their part to voices of their own.
            wind.Stop();
            rain.Stop();
            wind.volume = rain.volume = 0;
            Wind = Voice("Wind",Load("Air") ?? Load("Wind") ?? wind.clip,true);
            windFilter = Wind.gameObject.AddComponent<AudioLowPassFilter>();
            Rain = Voice("Rain",Load("Rain") ?? rain.clip,true);
            rainFilter = Rain.gameObject.AddComponent<AudioLowPassFilter>();
            // The scene still holds a cabin fan. ShipAcoustics has the grilles instead.
            if(fans)
            {
                fans.Stop();
                fans.volume=0;
            }
            Roof = Voice("Rain on hull",Load("Roof"),true);
            Hull = Voice("Wind through hull",Wind.clip,true);
            Hull.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency = 620;
            Gust = Voice("Wind gust",Load("Gust"));
            gustFilter = Gust.gameObject.AddComponent<AudioLowPassFilter>();
            near = Load("ThunderNear");
            middle = Load("ThunderRoll");
            far = Load("ThunderFar");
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
            if(game.Outside || game.Exterior) return game.Passage.Gain;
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
            level = cooldown = 0;
            Wind.volume = Rain.volume = Roof.volume = Hull.volume = Gust.volume = 0;
            Wind.Stop();
            Rain.Stop();
            Roof.Stop();
            Hull.Stop();
            Gust.Stop();
            foreach(var roll in rolls)
            {
                roll.delay = 0;
                roll.source.volume = 0;
                roll.source.Stop();
            }
        }

        // A hull always lets some weather in. A home does only what its walls do.
        float Through(float shut,float open) => Home.Indoors ? open*Home.Gain : Mathf.Lerp(shut,open,Exposure);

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
            float gale = Gale(Settled*Lee)*Sky;
            float weather = Mathf.Lerp(gale,Blow(Settled*Lee,Bare)*Sky,Exposure);
            float blow = Mathf.Max(weather,Rush(Motion));
            level = Mathf.MoveTowards(level,1,dt*3);
            float gain = ambience*level*Mathf.Sqrt(air.Density);
            // Thunder is brief and keeps its level.
            float bed = gain*Bed*(1-.4f*Hush);
            float wet = Mathf.Sqrt(air.Rain);
            float inside = 1-Exposure;
            Level(Wind,bed*Exposure*.74f*blow);
            Wind.panStereo = pan*.52f;
            Wind.pitch = .84f+.27f*blow;
            // Only the distance field. Soundscape adds what the drops nearby fall on.
            Level(Rain,bed*wet*Through(Roof.clip ? .02f : .31f,.56f));
            Rain.panStereo = pan*breeze*.29f;
            Rain.pitch = .86f+.14f*Exposure+.045f*breeze;

            Level(Roof,bed*EngineFeedback.Rain(air.Rain,Exposure));
            Roof.panStereo = pan*breeze*.23f;
            Roof.pitch = .97f+.04f*breeze;
            // Leave room for distinct rain strikes on the roof in a squall.
            // A storm leans on the walls of a home, and less is felt further in.
            Level(Hull,bed*inside*Mathf.Lerp(.22f,.14f,wet)*gale*(Home.Indoors ? Mathf.Sqrt(Home.Gain) : 1));
            Hull.pitch = .82f+.16f*gale;
            Hull.panStereo = pan*.34f;

            // Measure gusts against prevailing air, not a pilot accelerating.
            float flow = air.Wind.magnitude;
            mean = Mathf.Lerp(mean,flow,1-Mathf.Exp(-dt/4));
            cooldown -= dt;
            if(flow-mean>1.35f && weather>0 && cooldown<=0 && Gust.clip && !Gust.isPlaying)
            {
                cooldown = Mathf.Max(9,Gust.clip.length);
                gustGain = Mathf.Clamp01((flow-mean)*.55f);
                Gust.Play();
            }
            Gust.panStereo = pan*.65f;
            Gust.volume = bed*gustGain*Mathf.Sqrt(weather)*Through(.10f,.34f);
            float cutoff = Mathf.Min(Home.Cutoff,Hearing.Aperture(Cutoff,Exposure));
            windFilter.cutoffFrequency = rainFilter.cutoffFrequency = gustFilter.cutoffFrequency = cutoff;
            Thunderstorm(air,listenerRight,gain,dt);
        }

        void Thunderstorm(Squall air,Vector3 right,float gain,float dt)
        {
            if(air.Lightning!=lightning)
            {
                lightning = air.Lightning;
                var roll = rolls[lightning%2];
                float metres = air.Discharge.magnitude;
                roll.metres = metres;
                roll.delay = metres/343;
                roll.range = Mathf.InverseLerp(600,2850,metres);
                roll.direction = air.Discharge.normalized;
                roll.strength = Mathf.Sqrt(air.DischargeStrength)*Mathf.Lerp(.65f,.32f,roll.range);
                roll.take = metres<1320 ? near : metres<1830 ? middle : far;
            }
            foreach(var roll in rolls)
            {
                if(roll.delay>0)
                {
                    roll.delay = Mathf.Max(0,roll.delay-dt);
                    if(roll.delay==0 && roll.take)
                    {
                        Thunder = roll.source;
                        Thunder.clip = roll.take;
                        Thunder.Play();
                        ThunderCount++;
                    }
                }
                if(!roll.source.clip) continue;
                roll.source.volume = gain*roll.strength*(Home.Indoors ? Home.Rumble : Mathf.Lerp(.58f,1,Exposure));
                roll.source.panStereo = .58f*Vector3.Dot(roll.direction,right);
                roll.filter.cutoffFrequency = Mathf.Min(Home.Cutoff,Mathf.Min(Cutoff,Mathf.Lerp(1400,13500,Exposure*Exposure))*(1-.47f*roll.range));
            }
        }
    }
}

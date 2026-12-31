using UnityEngine;

namespace Heliopause
{
    // The one place that decides what may lead. A piece begins with something that
    // happens, never after a wait: first the rest of the game falls silent, then
    // there is a breath of nothing, then its first real note. It is played once and
    // ends by itself. What it missed is missed.
    public sealed class MusicDirector
    {
        public enum Mood { None, Orbit, Landfall, Entry, Dawn, Freed, Front, Danger, Solitude, Night }

        // What happens, where in the recording its first note lies, how it comes in,
        // and how rarely. Every gain here brings the piece to -25 LUFS at the ear.
        readonly struct Piece
        {
            internal readonly string Clip;
            // Seconds: the first note, the fade up to it, from the event to the piece,
            // how much of that the others take to leave, and before it may come again.
            internal readonly float From, In, Wait, Hush, Again, Level;
            internal Piece(string clip,float from,float fade,float wait,float hush,float again,float level=.90f) =>
                (Clip,From,In,Wait,Hush,Again,Level)=(clip,from,fade,wait,hush,again,level);
        }

        static Piece Of(Mood mood) => mood switch
        {
            // Up through the edge of the air. The note waits for him, see Ready. Robert chose
            // this piece. It was called Solitude once and is not the one for the summit.
            Mood.Orbit    => new("Music/Ascent",1,.12f,2.4f,2.2f,600,1),
            // The first boot on a world nobody has walked on yet.
            Mood.Landfall => new("Music/Landfall",.5f,.3f,1,.8f,0),
            // Out of orbit and down into the air.
            Mood.Entry    => new("Flight/Entry",1.5f,.5f,.6f,.6f,600),
            // The first point of the sun over the rim, after the shadow.
            Mood.Dawn     => new("Music/Dawn",1.8f,.8f,.3f,.3f,3600,.76f),
            // A buried ship is out of the ground.
            Mood.Freed    => new("Music/Freed",0,.1f,.7f,.3f,1200),
            // A storm on its way here. Ten seconds without an animal come first.
            Mood.Front    => new("Music/Front",11,2,10,8,3600,.66f),
            // New peril. Its cause is heard alone for six seconds.
            Mood.Danger   => new("Music/Danger",.5f,1.5f,6,1.5f,0,.70f),
            // Standing still, high above the land and far from the ship.
            Mood.Solitude => new("Music/Solitude",23.9f,.05f,1.5f,1.5f,3600),
            // A long look up at the stars.
            _             => new("Music/Night",8,1.5f,1.5f,1.5f,7200)
        };

        internal static string Recording(Mood mood) => Of(mood).Clip;

        // Silence after a piece, before one that nobody has earned by going somewhere.
        const float Rest=480;
        // From here on the storm speaks for itself, with thunder.
        const float Height=.72f;
        // What a piece leaves of everything that is neither an answer nor a warning.
        const float Under=.126f;
        readonly Expedition game;
        readonly AudioSource voice;
        readonly AudioClip[] cues=new AudioClip[(int)Mood.Night+1];
        readonly double[] next=new double[(int)Mood.Night+1];
        double clock, free;
        Mood asked;
        float waited, envelope, duck=1, away=2;
        bool leaving, held;

        public Mood Playing { get; private set; }
        internal Mood Asked => asked;
        // The share that is left to all other sounds, from 0 to 1.
        internal float Others { get; private set; }=1;
        // From the edge of the air until the first note of orbit stands at its full level.
        internal bool Handoff => asked==Mood.Orbit || Playing==Mood.Orbit && !leaving && envelope<1;

        public MusicDirector(Expedition game,AudioSource voice)
        {
            this.game=game;
            this.voice=voice;
            for(int i=1;i<cues.Length;i++) cues[i]=Resources.Load<AudioClip>(Of((Mood)i).Clip);
            aloft=game.InOrbit;
            world=OceanWorld.World;
        }

        // An event asks for its piece. Often the answer is no.
        internal void Ask(Mood mood)
        {
            var clip=cues[(int)mood];
            if(!clip || Playing==mood || asked==mood || asked==Mood.Danger || clock<next[(int)mood]) return;
            bool first=mood is Mood.Orbit or Mood.Danger;
            if(asked!=Mood.None && !first) return;
            // What follows from the last piece ends it: down after up, free after danger.
            bool follows=mood==Mood.Entry && Playing is Mood.Orbit or Mood.Dawn || mood==Mood.Freed && Playing==Mood.Danger;
            if(Playing!=Mood.None && !first && !follows) return;
            // Only the quiet pieces, that answer a look, keep their distance.
            if(clock<free && mood is Mood.Dawn or Mood.Front or Mood.Solitude or Mood.Night) return;
            asked=mood;
            waited=0;
            if(clip.loadState==AudioDataLoadState.Unloaded) clip.LoadAudioData();
        }

        // What must still be true when the breath is over.
        bool Stands(Mood mood) => !game.Lost && !game.AtTitle && mood switch
        {
            Mood.Orbit => game.InOrbit && !game.Route.Active,
            Mood.Entry => !game.InOrbit,
            Mood.Dawn => game.InOrbit && !game.Route.Active,
            Mood.Danger => peril,
            Mood.Front => game.Outside && !game.InOrbit && here.Storm<Height,
            Mood.Solitude or Mood.Night or Mood.Landfall => game.Outside && !game.InOrbit,
            _ => true
        };

        // The first note of orbit falls into silence, with the planet before him.
        // A pilot who keeps burning or looks elsewhere has it after twelve seconds.
        bool Ready(Mood mood)
        {
            if(waited<Of(mood).Wait) return false;
            return mood!=Mood.Orbit || waited>=11.7f || still>=1.8f && Planet();
        }

        bool Planet()
        {
            var gaze=game.Rotation*game.eyes.transform.forward;
            float radius=(float)OceanWorld.Radius, below=Mathf.Acos(Mathf.Clamp(-gaze.y,-1,1))*Mathf.Rad2Deg;
            return below<Mathf.Asin(radius/(radius+Mathf.Max(0,game.Altitude)))*Mathf.Rad2Deg+.42f*game.eyes.fieldOfView;
        }

        // Sounds a piece must not cover: the flight computer and a close strike.
        float Room()
        {
            if(game.Warning?.Seconds>0) return .15f;
            var thunder=game.weather.StormSound.Thunder;
            return thunder.isPlaying && thunder.volume>.18f ? .45f : 1;
        }

        // Call every unpaused frame. The gain carries the player's music setting.
        public void Tick(float gain,float dt)
        {
            if(dt<=0 || AudioListener.pause) return;
            clock+=dt;
            Watch(dt);
            // A muted score keeps its place and holds nobody else down.
            if(gain<=0)
            {
                if(voice.isPlaying) { voice.volume=0; voice.Pause(); held=true; }
                asked=Mood.None;
                Hush(Drawn ? 0 : 1,.8f,dt);
                return;
            }
            if(held) { held=false; voice.UnPause(); }

            if(asked!=Mood.None)
            {
                waited+=dt;
                if(!Stands(asked)) asked=Mood.None;
            }
            var coming=Of(asked);
            if(Drawn) Hush(0,.8f,dt);
            else if(asked!=Mood.None && waited>=coming.Wait-coming.Hush) Hush(asked==Mood.Danger ? Under : 0,.75f*coming.Hush,dt);
            else if(Playing!=Mood.None && !leaving) Hush(Under,Others<Under ? 30 : 1.5f,dt);
            else Hush(Resting ? 0 : 1,Resting ? .15f : 6,dt);

            if(Playing!=Mood.None)
            {
                Leave();
                var piece=Of(Playing);
                envelope=Mathf.MoveTowards(envelope,leaving?0:1,dt/(leaving?away:piece.In));
                duck=Mathf.MoveTowards(duck,Room(),dt/1.4f);
                voice.volume=piece.Level*gain*duck*Mathf.Sin(envelope*Mathf.PI*.5f);
                if(voice.isPlaying && (!leaving || envelope>0)) return;
                Stop();
                free=clock+Rest;
            }
            if(asked!=Mood.None && Ready(asked)) Start();
        }

        // A piece goes early when its reason has turned into its opposite.
        void Leave()
        {
            if(leaving) return;
            void Go(float seconds) => (leaving,away)=(true,seconds);
            if(game.Lost || Drawn) Go(.8f);
            else if(asked!=Mood.None) Go(1.5f);
            else if(Playing is Mood.Orbit or Mood.Dawn && !game.InOrbit || Playing==Mood.Entry && game.InOrbit) Go(2);
            else if(Playing==Mood.Danger && !peril) Go(4);
            else if(Playing is Mood.Solitude or Mood.Night && here.Storm>.62f || Playing==Mood.Front && here.Storm>=Height) Go(4);
            // Outside a ship in orbit there is only his own breath.
            else if(game.InOrbit && game.Outside) Go(2);
        }

        void Start()
        {
            var piece=Of(asked);
            Playing=asked;
            asked=Mood.None;
            next[(int)Playing]=clock+piece.Again;
            envelope=0;
            duck=1;
            leaving=false;
            voice.clip=cues[(int)Playing];
            voice.loop=false;
            voice.volume=0;
            voice.time=piece.From;
            voice.Play();
        }

        void Hush(float share,float seconds,float dt) => Others=Mathf.MoveTowards(Others,share,dt/seconds);

        // Before the field closes round the bow all sound is drawn away, and the new
        // world appears in silence.
        internal bool Drawn { get; private set; }
        // After the hit and the slide nothing moves for two seconds.
        bool Resting => clock<rested;
        double rested, arrived;
        internal void Rested() => rested=clock+2;

        // The facts the moments are made of.
        float scan, stood, still, shade, front=-1, foot, calm, gaze, safe=1000;
        double summitEast, summitNorth;
        bool aloft, peril;
        int world;
        Squall here;

        void Watch(float dt)
        {
            if(game.AtTitle) { aloft=game.InOrbit; stood=0; return; }
            var route=game.Route;
            if(route.Active) arrived=clock+3;
            Drawn=clock<arrived || route.Assisting && !route.Waiting && Vector3.Angle(game.Rotation*Vector3.forward,route.Target)<32;
            still=game.engineTone<.003f ? still+dt : 0;
            // The ship has to have stood on the ground. Skipping along the edge of
            // the air is no ascent.
            if(!game.InOrbit && !game.Hovering) stood+=dt;
            if(world!=OceanWorld.World) { world=OceanWorld.World; aloft=game.InOrbit; shade=0; front=-1; }
            if(aloft!=game.InOrbit)
            {
                aloft=game.InOrbit;
                if(aloft) { if(stood>3) Ask(Mood.Orbit); stood=0; }
                else if(OceanWorld.HasAir(world) && !route.Active) Ask(Mood.Entry);
            }
            if((scan-=dt)>0) return;
            float step=.2f-scan;
            scan=.2f;
            here=game.weather.LocalAir;
            if(game.Lost) return;
            Sun(step);
            Peril(step);
            Afoot(step);
        }

        void Sun(float step)
        {
            // Time that runs thirty times as fast is no sunrise.
            if(!game.InOrbit || game.Route.Active || game.Warp!=1) { shade=0; return; }
            if(game.Sun.Visibility<=0) { shade+=step; return; }
            if(shade>120) Ask(Mood.Dawn);
            shade=0;
        }

        // A broken hull is not danger, and neither is a place without air: there the
        // silence is the piece. Each peril has one beginning and one end.
        void Peril(float step)
        {
            bool airless=game.Outside && here.Density<=0;
            bool choking=!game.OnSuit && !game.Outside && game.Atmosphere.Oxygen(game.AirRoom)<OutsideAir.Least;
            peril=!airless && (game.OnSuit && game.Walk.AirLeft<90 || choking || !game.InOrbit && here.Hazard.Tornado>.45f);
            if(peril && safe>300) Ask(Mood.Danger);
            safe=peril ? 0 : safe+step;
        }

        void Afoot(float step)
        {
            bool walking=game.Outside && !game.Exterior && !game.InOrbit && here.Density>0;
            float storm=here.Storm, daylight=game.Sun.Direction.y;
            if(walking && daylight>0 && front>=0 && front<.34f && storm>=.34f) Ask(Mood.Front);
            front=storm;
            if(!walking) { foot=calm=gaze=0; return; }
            foot+=step;
            var eye=game.eyes.transform;
            calm=game.Feet.Gait<.02f ? calm+step : 0;
            float far=eye.position.magnitude;
            if(calm>=4 && far>300 && storm<.34f && game.weather.Surroundings.Here.Bare>.8f)
            {
                double east=game.Latitude*OceanWorld.Radius+eye.position.x, north=game.SurfaceAngle*OceanWorld.Radius+eye.position.z;
                if(System.Math.Abs(east-summitEast)+System.Math.Abs(north-summitNorth)>800)
                {
                    (summitEast,summitNorth)=(east,north);
                    Ask(Mood.Solitude);
                }
            }
            // Lamps blind him near the ship and in a home.
            if(far<25 || game.Passage.Indoors) foot=0;
            gaze=(game.Rotation*eye.forward).y>.574f ? gaze+step : 0;
            if(daylight<-.05f && foot>60 && gaze>=2.5f && storm<.34f) Ask(Mood.Night);
        }

        public void Stop()
        {
            Playing=Mood.None;
            envelope=0;
            leaving=held=false;
            if(!voice) return;
            voice.Stop();
            voice.volume=0;
            voice.clip=null;
        }
    }
}

using UnityEngine;

namespace Heliopause
{
    // Chooses when there is music at all. Long stretches have none. A cue
    // needs a reason, comes in under what is already sounding and gives way
    // to anything the pilot has to hear. It drives a source the caller owns.
    public sealed class MusicDirector
    {
        public enum Mood { None, Solitude, Night, Orbit, Storm, Landfall, Danger }

        // The facts a cue can be chosen from.
        public struct Scene
        {
            public bool Orbit, Outside, Arrived, Peril, Adrift;
            public float Storm, Rise, Daylight, Alone;
        }

        // Highest reason first. Landfall and danger are events, the rest are
        // places the pilot has been in for a while.
        public static Mood Choose(in Scene s)
        {
            if(s.Peril) return Mood.Danger;
            if(s.Arrived) return Mood.Landfall;
            // Nothing but the wearer's own breath out there.
            if(s.Adrift) return Mood.None;
            if(s.Orbit) return Mood.Orbit;
            // A front that is still building. Its height has thunder instead.
            if(s.Storm is >.34f and <.72f && s.Rise>.0008f) return Mood.Storm;
            if(s.Storm>.5f) return Mood.None;
            if(s.Daylight<-.05f) return Mood.Night;
            return s.Outside && s.Alone>150 ? Mood.Solitude : Mood.None;
        }

        const float Fade=6, Yield=1.4f;
        readonly Expedition game;
        readonly AudioSource voice;
        readonly AudioClip[] cues=new AudioClip[(int)Mood.Danger+1];
        readonly System.Random random=new(3301);
        Scene scene;
        float scan, silence=40, envelope, duck=1, storm=-1, airborne, grounded;
        int visited;
        bool leaving, held;

        public Mood Playing { get; private set; }
        public Mood Wanted { get; private set; }
        public float Silence => silence;

        public MusicDirector(Expedition game,AudioSource voice,AudioClip[] score)
        {
            this.game=game;
            this.voice=voice;
            for(int i=1;i<cues.Length;i++) cues[i]=Resources.Load<AudioClip>("Music/"+(Mood)i);
            // Until a mood has a piece of its own, borrow the two that suit
            // it. A calm piece over danger would be worse than none.
            AudioClip Score(int i) => score!=null && i<score.Length ? score[i] : null;
            if(!cues[(int)Mood.Solitude]) cues[(int)Mood.Solitude]=Score(0);
            if(!cues[(int)Mood.Night]) cues[(int)Mood.Night]=Score(0);
            if(!cues[(int)Mood.Orbit]) cues[(int)Mood.Orbit]=Score(1);
            if(!cues[(int)Mood.Landfall]) cues[(int)Mood.Landfall]=Score(1);
        }

        void Read(float dt)
        {
            var air=game.weather.LocalAir;
            bool down=!game.InOrbit && !game.Hovering;
            // A world counts as reached after a real flight to it. The site
            // where a session starts is already known. Leave a few seconds for
            // the gear and the drives to settle, then let the moment pass.
            int bit=1<<OceanWorld.World;
            if(visited==0) visited=bit;
            if(!down) { airborne+=dt; grounded=0; }
            else if((grounded+=dt)>60) { visited|=bit; airborne=0; }
            scene.Arrived=down && airborne>20 && grounded>4 && (visited&bit)==0;
            scene.Orbit=game.InOrbit && !game.Route.Active;
            scene.Outside=game.Outside;
            scene.Adrift=game.InOrbit && game.Outside;
            scene.Daylight=game.InOrbit?1:game.Sun.Direction.y;
            scene.Rise=storm<0 ? 0 : Mathf.Lerp(scene.Rise,(air.Storm-storm)/dt,.12f);
            storm=air.Storm;
            scene.Storm=game.InOrbit?0:air.Storm;
            scene.Peril=game.OnSuit && game.SuitSeconds<90 && !scene.Adrift || game.damage.Integrity<30 ||
                Mathf.Max(air.Hazard.Tornado,air.Hazard.Hurricane)>.45f && !game.InOrbit;
            // Alone means far from the ship, on foot, with nothing hunting.
            var here=game.eyes.transform.position;
            scene.Alone=game.Outside && !game.InOrbit && here.sqrMagnitude>35*35 ? scene.Alone+dt : 0;
        }

        // Sounds the score must not cover: the flight computer, a close
        // strike and an animal that has just seen the pilot.
        float Room()
        {
            if(game.Warning?.Seconds>0) return .15f;
            var thunder=game.weather.StormSound.Thunder;
            return thunder.isPlaying && thunder.volume>.18f ? .45f : 1;
        }

        // Call every unpaused frame. The caller's gain carries the music
        // setting and any duck of its own. Hold keeps a new cue from starting,
        // for instance under the entry phrase or in the warp field.
        public void Tick(float gain,bool hold,float dt)
        {
            if(dt<=0 || AudioListener.pause) return;
            if((scan-=dt)<=0)
            {
                Read(.5f-scan);
                scan=.5f;
                Wanted=game.Lost || game.AtTitle ? Mood.None : Choose(scene);
            }
            // Keep the listener's place while the music is muted.
            if(gain<=0)
            {
                if(voice.isPlaying) { voice.volume=0; voice.Pause(); held=true; }
                return;
            }
            if(held) { held=false; voice.UnPause(); }

            if(Playing!=Mood.None)
            {
                // Danger interrupts anything. Otherwise a cue only leaves
                // early when its own reason has turned into its opposite.
                bool urgent=Wanted==Mood.Danger && Playing!=Mood.Danger;
                // Outside there is only the pilot's own breath.
                leaving|=urgent || game.Lost || scene.Adrift || Playing==Mood.Danger && !scene.Peril ||
                    Playing==Mood.Orbit!=game.InOrbit && Playing!=Mood.Danger ||
                    Playing is Mood.Solitude or Mood.Night && scene.Storm>.62f;
                float left=voice.clip.length-voice.time;
                envelope=Mathf.MoveTowards(envelope,leaving || left<Fade?0:1,dt/(urgent?2.5f:Fade));
                duck=Mathf.MoveTowards(duck,Room(),dt/Yield);
                voice.volume=.48f*gain*duck*Mathf.Sin(envelope*Mathf.PI*.5f);
                if(voice.isPlaying && (!leaving || envelope>0)) return;
                Stop();
                silence=urgent && cues[(int)Mood.Danger]?0:180+240*(float)random.NextDouble();
                return;
            }
            silence-=dt;
            // An event may cut a silence short, but not another cue's tail.
            bool moment=Wanted is Mood.Landfall or Mood.Danger;
            if(hold || Wanted==Mood.None || silence>(moment?170:0)) return;
            // A storm or danger with no piece of its own stays with the
            // weather. Do not fill it with something gentle.
            var cue=cues[(int)Wanted];
            if(Wanted==Mood.Landfall) { visited|=1<<OceanWorld.World; airborne=0; }
            if(!cue) return;
            if(cue.loadState==AudioDataLoadState.Unloaded) cue.LoadAudioData();
            Playing=Wanted;
            envelope=0;
            duck=1;
            leaving=false;
            voice.clip=cue;
            voice.loop=false;
            voice.volume=0;
            voice.Play();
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

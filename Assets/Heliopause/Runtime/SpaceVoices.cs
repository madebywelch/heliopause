using UnityEngine;

namespace Heliopause
{
    // Outside there is no air to carry anything. What is left comes through the
    // suit: the hook on its rail, a glove on metal, the reel against the belt and
    // the small jets. All of it dull, short and quiet beside the wearer's breath.
    internal sealed class SpaceVoices : System.IDisposable
    {
        readonly Expedition game;
        readonly GameObject place;
        readonly AudioSource[] knocks=new AudioSource[2];
        readonly AudioSource drum, jet, rush;
        readonly AudioClip reelClip;
        readonly Takes latch=new("Flight/CellLatch",3), release=new("Flight/CellRelease",3),
            glove=new("Footsteps/Suit",5), bump=new("Flight/TrikeKnock",4), cloth=new("Suit/Fabric",4);
        int next, held;
        float reel, hiss, wind, lastStroke;

        internal SpaceVoices(Expedition game)
        {
            this.game=game;
            place=new GameObject("Suit contact audio");
            place.transform.SetParent(game.transform,false);
            AudioSource Voice(AudioClip loop=null)
            {
                var source=place.AddComponent<AudioSource>();
                source.playOnAwake=false;
                source.volume=0;
                source.bypassListenerEffects=true;
                source.bypassReverbZones=true;
                source.priority=48;
                if(loop!=null)
                {
                    source.clip=loop;
                    source.loop=true;
                }
                return game.sounds ? game.sounds.Own(source) : source;
            }
            for(int i=0;i<knocks.Length;i++) knocks[i]=Voice();
            drum=Voice(reelClip=Reel());
            jet=Voice(Resources.Load<AudioClip>("Suit/Regulator"));
            // Cabin air on its way out is the one loud thing, and it does not last.
            rush=Voice(Resources.Load<AudioClip>("Storm/Gust"));
            // The filter needs a voice to filter, so it comes last.
            var muffle=place.AddComponent<AudioLowPassFilter>();
            muffle.cutoffFrequency=1150;
            muffle.lowpassResonanceQ=.8f;
        }

        // A small drum with a pawl, heard through the belt it hangs from. Cord
        // running off as a soft rumble, and the pawl dropping in, never evenly.
        static AudioClip Reel()
        {
            const int rate=24000, length=3*rate, teeth=26;
            var wave=new float[length];
            var random=new System.Random(8113);
            float Any(float low,float high) => Mathf.Lerp(low,high,(float)random.NextDouble());
            float slow=0, slower=0;
            // The first second only settles the filters.
            for(int i=-rate;i<length;i++)
            {
                slow+=(Any(-1,1)-slow)*.055f;
                slower+=(slow-slower)*.055f;
                if(i<0) continue;
                float seam=Mathf.Min(1,Mathf.Min(i,length-1-i)/600f);
                wave[i]=(slow-slower)*(.75f+.25f*Mathf.Sin(2*Mathf.PI*9*i/length))*seam;
            }
            for(int t=0;t<teeth;t++)
            {
                int start=(int)((t+Any(-.13f,.13f)+.5f)*length/teeth);
                float gain=Any(.10f,.22f), tone=Any(330,410), ring=Any(720,840);
                for(int i=0;i<1100;i++)
                {
                    float s=(float)i/rate, swell=Mathf.Min(1,i/40f);
                    wave[(start+i)%length]+=gain*swell*(Mathf.Sin(2*Mathf.PI*tone*s)*Mathf.Exp(-130*s)+.35f*Mathf.Sin(2*Mathf.PI*ring*s)*Mathf.Exp(-240*s));
                }
            }
            var clip=AudioClip.Create("LineReel",length,1,rate,false);
            clip.SetData(wave,0);
            return clip;
        }

        void Play(AudioClip clip,float gain,float pitch)
        {
            if(!clip || game.Halted || AudioListener.pause || game.Lost || game.AtTitle) return;
            var voice=knocks[next];
            next=(next+1)%knocks.Length;
            voice.clip=clip;
            voice.volume=gain*game.Settings.steps;
            voice.pitch=pitch;
            voice.Play();
        }

        internal void Clip(Vector3 at) => Play(latch.Next(),.34f,1.18f);
        internal void Unclip() => Play(release.Next(),.28f,1.12f);
        // Cord and hook part. It goes through the belt like a blow.
        internal void Snap()
        {
            Play(bump.Next(),.62f,.62f);
            Play(release.Next(),.45f,.7f);
        }
        internal void Touch(float strength) => Play(strength>.45f?bump.Next():glove.Next(),Mathf.Lerp(.10f,.42f,strength),Mathf.Lerp(1.05f,.82f,strength));

        internal void Tick(float dt)
        {
            var walk=game.Walk;
            if(walk==null) return;
            float cues=game.Settings.steps;
            // A glove closes on the rope, and the cloth of the sleeve takes the load.
            // Many of them make one way home, so each stays under the breath.
            if(walk.Rope.Holds!=held)
            {
                held=walk.Rope.Holds;
                Play((held&1)==0?glove.Next():cloth.Next(),.10f,1.16f+.05f*(held%3));
            }
            // On the hull that happens twice in every full cycle.
            if(walk.Gripping && walk.State==Spacewalk.Phase.Adrift)
            {
                float stroke=Mathf.Repeat(walk.Cadence*2,1);
                if(stroke<lastStroke) Play((next&1)==0?glove.Next():cloth.Next(),.13f,.92f);
                lastStroke=stroke;
            }
            // The drum only turns while the slack comes in, between two pulls.
            // It also hums while cord runs off fast.
            float running=walk.State==Spacewalk.Phase.Adrift && walk.Line.On!=Lifeline.Rail.None && !walk.Hauling && walk.Line.Way<Spacewalk.Reach-.5f ?
                Mathf.InverseLerp(2,14,walk.Velocity.magnitude) : 0;
            Run(drum,ref reel,walk.Hauling?Mathf.Lerp(.11f,.02f,walk.Rope.Load):.16f*running,.80f+.12f*Mathf.Clamp(walk.Velocity.magnitude,0,3)+.5f*running,cues,dt);
            Run(jet,ref hiss,walk.Floating?.11f*walk.Hiss:0,1.35f,cues,dt);
            Run(rush,ref wind,.62f*game.Outrush,1.25f,game.Settings.cabin,dt);
        }

        static void Run(AudioSource source,ref float level,float goal,float pitch,float gain,float dt)
        {
            if(goal==0 && level==0) return;
            level=Mathf.MoveTowards(level,goal,dt*Mathf.Max(.25f,goal)*(goal>level?6:3));
            source.volume=level*gain;
            source.pitch=pitch;
            if(level>.0005f) { if(!source.isPlaying && source.clip) source.Play(); }
            else { level=0; source.Stop(); }
        }

        public void Dispose()
        {
            if(place) Object.Destroy(place);
            if(reelClip) Object.Destroy(reelClip);
        }
    }
}

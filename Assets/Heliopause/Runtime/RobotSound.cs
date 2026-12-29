using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Every sound of a robot has something that moves behind it: shoes that
    // meet the ground, joints that turn, a plate that lands, an arc. It is
    // silent when it stands still, and never carries farther than a call.
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    internal sealed partial class RobotSound
    {
        const float Near=14, Far=26;
        static AudioClip belt,joint,arc,hum;
        readonly Expedition game;
        readonly AudioSource tracks,motor,arm,torch;
        readonly AudioSource[] cues=new AudioSource[2];
        readonly AudioLowPassFilter[] walls;
        readonly Takes sets=new("Ship/CargoSet",3), latches=new("Ship/CargoLatch",3), shuts=new("Ship/GearLatch",3);
        float path,pace,turning,burn;
        int cue;

        internal RobotSound(Expedition game,Transform body,Transform head)
        {
            this.game=game;
            Prepare();
            AudioSource Voice(Transform at,AudioClip loop,float near)
            {
                var source=game.sounds.Own(at.gameObject.AddComponent<AudioSource>());
                source.playOnAwake=false;
                source.spatialBlend=1;
                source.dopplerLevel=0;
                source.minDistance=near;
                source.maxDistance=Far;
                source.volume=0;
                source.clip=loop;
                source.loop=loop;
                return source;
            }
            Transform Spot(Transform on,string name)
            {
                var t=new GameObject(name).transform;
                t.SetParent(on,false);
                return t;
            }
            Transform low=Spot(body,"Robot running gear audio"), high=Spot(head,"Robot arm audio");
            low.localPosition=new(0,.15f,0);
            tracks=Voice(low,belt,1);
            motor=Voice(low,hum,.8f);
            arm=Voice(high,joint,.8f);
            torch=Voice(high,arc,1);
            for(int i=0;i<2;i++) cues[i]=Voice(high,null,1.3f);
            walls=new[]{low.gameObject.AddComponent<AudioLowPassFilter>(),high.gameObject.AddComponent<AudioLowPassFilter>()};
            foreach(var wall in walls) wall.enabled=false;
        }

        // Made once. Nothing here has a steady tone that lasts longer than the move behind it.
        internal static void Prepare()
        {
            if(belt && joint && hum && arc) return;
            // Twenty shoes a second at 1.17 m/s: a soft slap of rubber, a dry tick of the pin.
            var dice=new System.Random(7);
            var hard=new float[21];
            for(int i=0;i<hard.Length;i++) hard[i]=.45f+.55f*(float)dice.NextDouble();
            float body=0, dull=0, last=0;
            belt=CrashPlume.Synthesize("Robot belts",2,(white,t)=>
            {
                float at=t*20, k=at-Floor(at), force=hard[(int)at%20];
                float slap=Exp(-k*7)*Min(1,k*30);
                body+=.11f*(white-body);
                dull+=.05f*(body-dull);
                float tick=Exp(-k*46)*Sin(2*PI*(1650+240*(((int)at*7)%5))*t)*.10f;
                last=body-dull;
                return force*(1.15f*last*slap+tick+.24f*Sin(2*PI*(66+5*force)*k/20)*Exp(-k*5))+.10f*last;
            });
            // A geared servo: a whine that is mostly teeth and little tone.
            float grain=0, rough=0;
            joint=CrashPlume.Synthesize("Robot joint",2,(white,t)=>
            {
                grain+=.35f*(white-grain);
                rough+=.12f*(grain-rough);
                float teeth=.5f+.5f*Sin(2*PI*62*t);
                return .10f*Sin(2*PI*310*t+.7f*Sin(2*PI*62*t))+.045f*Sin(2*PI*620*t+.4f)+.028f*Sin(2*PI*1240*t)+.24f*(grain-rough)*teeth*teeth;
            });
            float slow=0;
            hum=CrashPlume.Synthesize("Robot drive",2,(white,t)=>
            {
                slow+=.02f*(white-slow);
                return .20f*Sin(2*PI*84*t)+.09f*Sin(2*PI*168*t+.5f*Sin(2*PI*7*t))+.05f*Sin(2*PI*251.5f*t)+.5f*slow;
            });
            // Frying: a bed of fine crackle with droplets that snap.
            float hiss=0, floor=0, snap=0, ring=0;
            var drops=new System.Random(23);
            arc=CrashPlume.Synthesize("Robot torch",3,(white,t)=>
            {
                hiss+=.55f*(white-hiss);
                floor+=.10f*(hiss-floor);
                if(drops.NextDouble()<.0045) snap=.35f+.65f*(float)drops.NextDouble();
                snap*=.978f;
                ring+=.30f*(white*snap-ring);
                float buzz=.55f+.45f*Abs(Sin(2*PI*50*t));
                return .26f*(hiss-floor)*buzz+.95f*ring+.05f*Sin(2*PI*100*t)*buzz;
            });
        }

        static void Loop(AudioSource source,float gain,float pitch)
        {
            source.pitch=pitch;
            source.volume=gain;
            if(gain>.0015f)
            {
                if(!source.isPlaying)
                {
                    source.timeSamples=Random.Range(0,source.clip.samples);
                    source.Play();
                }
            }
            else if(source.isPlaying) source.Stop();
        }

        void Cue(AudioClip clip,float gain,float pitch)
        {
            if(!clip || path<=.01f) return;
            var source=cues[cue=(cue+1)%2];
            source.pitch=pitch*Random.Range(.96f,1.04f);
            source.volume=gain*path*game.Settings.steps;
            source.clip=clip;
            source.Play();
        }

        // The magnet takes hold, a plate comes down on ground or steel, the blade is set.
        internal void Clack() => Cue(latches.Next(),.42f,1.12f);
        internal void Land() => Cue(sets.Next(),.62f,.86f);
        internal void Thud() => Cue(shuts.Next(),.24f,1.25f);

        // Metres a second of the faster belt, degrees a second of the arm, and whether the arc burns.
        internal void Tick(float speed,float swing,bool laden,bool welding,float dt)
        {
            if(game.Halted || AudioListener.pause || !(dt>0)) return;
            var at=tracks.transform.position;
            float away=(at-game.eyes.transform.position).magnitude;
            if(game.Lost || away>Far)
            {
                Stop();
                return;
            }
            float air=Sqrt(Clamp01(Squall.DensityAt(game.Altitude)));
            path=air*(1-SmoothStep(0,1,InverseLerp(Near,Far,away)));
            if(!game.Outside && !game.Exterior) path*=Lerp(.14f,1,StormAudio.Aperture(game));
            var home=game.Home.Reach(at);
            path*=home.Gain;
            foreach(var wall in walls)
            {
                wall.enabled=home.Gain<.999f;
                wall.cutoffFrequency=home.Cutoff;
            }
            pace=Lerp(pace,Abs(speed)<.01f?0:Abs(speed),1-Exp(-12*dt));
            turning=Lerp(turning,swing<1.5f?0:Clamp01(swing/110),1-Exp(-14*dt));
            burn=MoveTowards(burn,welding?1:0,dt*(welding?18:9));
            float gain=path*game.Settings.engine, rush=Clamp01(pace/1.6f);
            Loop(tracks,gain*.34f*Sqrt(rush)*(laden?1.15f:1),Lerp(.42f,1.36f,rush));
            Loop(motor,gain*.08f*Sqrt(rush),Lerp(.62f,1.25f,rush)*(laden?.9f:1));
            Loop(arm,gain*.15f*Sqrt(turning),.62f+.75f*turning);
            Loop(torch,gain*.30f*burn,1);
        }

        internal void Stop()
        {
            path=pace=turning=burn=0;
            foreach(var source in new[]{tracks,motor,arm,torch})
            {
                source.volume=0;
                if(source.isPlaying) source.Stop();
            }
        }
    }
}

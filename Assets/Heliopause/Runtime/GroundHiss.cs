using Unity.Mathematics;
using UnityEngine;
using Object=UnityEngine.Object;
using Random=UnityEngine.Random;

namespace Heliopause
{
    // Dry sand that runs down a bank, heard from where it runs. One voice for all
    // banks, since a sweep of the hose sets off the next before the last is still.
    sealed class GroundHiss
    {
        const float Range=30, Loud=.16f;
        readonly Expedition game;
        readonly AudioSource voice;
        readonly AudioLowPassFilter muffle;
        float level;

        internal GroundHiss(Expedition game)
        {
            this.game=game;
            var go=new GameObject("Running sand");
            go.transform.SetParent(game.weather.transform,false);
            voice=go.AddComponent<AudioSource>();
            (voice.playOnAwake,voice.loop,voice.spatialBlend,voice.dopplerLevel,voice.volume)=(false,true,1,0,0);
            // The distance is in the level below, so the voice only gives the direction.
            // A bank is wide, and close by it comes from more than one point.
            voice.rolloffMode=AudioRolloffMode.Linear;
            (voice.minDistance,voice.maxDistance,voice.spread)=(1000,1001,70);
            muffle=go.AddComponent<AudioLowPassFilter>();
            // Brighter than the earth in the hose: many small grains, some of them
            // heard one by one, in a stream that is never quite even.
            float soft=0, low=0, drift=0, tick=0;
            voice.clip=CrashPlume.Synthesize("Running sand",5,(white,_) =>
            {
                soft+=.6f*(white-soft);
                low+=.12f*(soft-low);
                drift=drift*.9993f+white*.0007f;
                tick=Mathf.Abs(white)>.997f?1:tick*.95f;
                return .9f*((soft-low)*Mathf.Max(0,.55f+16*drift)+.35f*tick*white);
            });
        }

        internal void Tick(GroundTool tool,float dt)
        {
            float power=0;
            var place=Vector3.zero;
            var ear=game.eyes.transform.position;
            if(GroundLedger.Current is {} ground)
                foreach(var (id,_) in ground.sliding)
                {
                    var op=ground.ops[id];
                    float age=(Time.time-ground.born[id])/GroundLedger.Slide;
                    // The same banks as in GroundStream.Run, which draws the grains.
                    if(!op.fine || op.side<=0 || age<=0 || age>=1) continue;
                    var at=tool.Seen(new double3(op.x+.5f*op.run.x,op.y,op.z+.5f*op.run.z));
                    float metres=Mathf.Max(0,(at-ear).magnitude-op.side);
                    if(metres>=Range) continue;
                    // The bank settles on a smoothstep, and this is its speed. Its
                    // power goes into the sound. A wide bank moves more sand.
                    float flow=4*age*(1-age)*Mathf.Lerp(.35f,1,op.side/GroundField.Far);
                    float path=4/(4+metres)*(1-metres/Range);
                    float share=flow*path*path;
                    power+=share;
                    place+=share*at;
                }
            // The last grains are still rolling when the bank has come to rest.
            float wanted=Mathf.Min(1,Mathf.Sqrt(power));
            level=Mathf.MoveTowards(level,wanted,dt*(wanted>level?6:2.5f));
            var sky=game.weather.Surroundings;
            if(level<=0 || sky==null || game.weather.StormSound==null) { if(voice.isPlaying) voice.Stop(); return; }
            if(power>0) voice.transform.position=place/power;
            float open=game.weather.StormSound.Exposure;
            voice.volume=Loud*level*game.Settings.nature*(game.sounds?game.sounds.Others:1)*game.Passage.Gain*
                Mathf.Lerp(.05f,1,open)*Hearing.Level(game.weather.LocalAir.Density)*(1-sky.Here.Submerged);
            // Slower sand is duller.
            voice.pitch=Mathf.Lerp(.78f,1.04f,level);
            muffle.cutoffFrequency=Mathf.Min(game.Passage.Cutoff,Hearing.Aperture(sky.Cutoff((voice.transform.position-ear).magnitude),open));
            if(voice.isPlaying) return;
            voice.time=Random.value*4;
            voice.Play();
        }

        internal void Dispose()
        {
            if(!voice) return;
            Object.Destroy(voice.clip);
            Object.Destroy(voice.gameObject);
        }
    }
}

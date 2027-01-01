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
        const float Range=30;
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
            voice.priority=55;
            (voice.playOnAwake,voice.loop,voice.spatialBlend,voice.dopplerLevel,voice.volume)=(false,true,1,0,0);
            // The distance is in the level below, so the voice only gives the direction.
            // A bank is wide, and close by it comes from more than one point.
            voice.rolloffMode=AudioRolloffMode.Linear;
            (voice.minDistance,voice.maxDistance,voice.spread)=(1000,1001,70);
            muffle=go.AddComponent<AudioLowPassFilter>();
            // A recorded slide. Filtered noise has the spectrum of an air leak. The file
            // is at -30 LUFS, so on the bank it is just over the hose, and from five
            // metres just under it.
            voice.clip=Resources.Load<AudioClip>("Outdoors/RunningSand");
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
                    if(!op.sand || op.side<=0 || age<=0 || age>=1) continue;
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
            voice.volume=level*game.Settings.nature*(game.sounds?game.sounds.Others:1)*game.Passage.Gain*
                Mathf.Lerp(.05f,1,open)*Hearing.Level(game.weather.LocalAir.Density)*(1-sky.Here.Submerged);
            // Slower sand is duller.
            voice.pitch=Mathf.Lerp(.78f,1.04f,level);
            muffle.cutoffFrequency=Mathf.Min(game.Passage.Cutoff,Hearing.Aperture(sky.Cutoff((voice.transform.position-ear).magnitude),open));
            if(voice.isPlaying) return;
            voice.time=Random.value*.9f*voice.clip.length;
            voice.Play();
        }

        internal void Dispose()
        {
            if(!voice) return;
            Object.Destroy(voice.gameObject);
        }
    }
}

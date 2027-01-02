using UnityEngine;
using Object=UnityEngine.Object;
using Random=UnityEngine.Random;

namespace Heliopause
{
    // Basalt that drops into the hole dug beneath it. One blow for each rock, in
    // the frame that shows it down. Rocks that land together share one blow.
    sealed class StoneLanding
    {
        const float Range=45, Together=.05f, Beside=6;
        readonly Expedition game;
        readonly Takes takes=new("Outdoors/StoneLand",3);
        readonly Blow[] blows=new Blow[3];

        sealed class Blow
        {
            internal AudioSource voice;
            internal AudioLowPassFilter air;
            internal float since, power;
        }

        internal StoneLanding(Expedition game)
        {
            this.game=game;
            for(int i=0;i<blows.Length;i++)
            {
                var go=new GameObject("Landing rock");
                go.transform.SetParent(game.weather.transform,false);
                var voice=go.AddComponent<AudioSource>();
                voice.priority=45;
                (voice.playOnAwake,voice.spatialBlend,voice.dopplerLevel)=(false,1,0);
                // The distance is in the level, as in GroundHiss.
                voice.rolloffMode=AudioRolloffMode.Linear;
                (voice.minDistance,voice.maxDistance,voice.spread)=(1000,1001,30);
                blows[i]=new Blow { voice=voice,air=go.AddComponent<AudioLowPassFilter>() };
            }
            IslandStream.BasaltLanded+=Land;
        }

        void Land(Vector3 at,float radius,float speed)
        {
            var sky=game.weather.Surroundings;
            if(game.AtTitle || sky==null || game.weather.StormSound==null || takes.Count==0) return;
            float centre=(at-game.eyes.transform.position).magnitude, metres=Mathf.Max(0,centre-radius);
            if(metres>=Range) return;
            // Over the hose in the hand, even for a rock of two metres.
            // Dug out a metre deep, a rock comes down at 4.4 m/s. One that only
            // settles by a hand's breadth is a soft knock.
            float size=Mathf.InverseLerp(.2f,1.6f,radius), open=game.weather.StormSound.Exposure;
            float level=Mathf.Clamp01(speed/5)*Mathf.Lerp(.5f,1,size)*6/(6+metres)*(1-metres/Range)*
                game.Settings.nature*(game.sounds?game.sounds.Others:1)*game.Passage.Gain*Mathf.Lerp(.05f,1,open)*
                Hearing.Level(game.weather.LocalAir.Density)*(1-sky.Here.Submerged);
            if(level<=.002f) return;
            float power=level*level;
            Blow free=null;
            foreach(var blow in blows)
            {
                if(!blow.voice.isPlaying) { free??=blow; continue; }
                if(Time.time-blow.since>=Together || (blow.voice.transform.position-at).sqrMagnitude>Beside*Beside) continue;
                blow.voice.transform.position=Vector3.Lerp(blow.voice.transform.position,at,power/(blow.power+power));
                blow.power+=power;
                blow.voice.volume=Mathf.Sqrt(blow.power);
                return;
            }
            // Three blows at once already hide a fourth.
            if(free==null) return;
            (free.since,free.power)=(Time.time,power);
            free.voice.transform.position=at;
            free.voice.volume=level;
            free.voice.pitch=Mathf.Lerp(1.2f,.78f,size)*Random.Range(.96f,1.04f);
            free.air.cutoffFrequency=Mathf.Min(game.Passage.Cutoff,Hearing.Aperture(sky.Cutoff(metres),open));
            free.voice.clip=takes.Next();
            free.voice.Play();
        }

        internal void Dispose()
        {
            IslandStream.BasaltLanded-=Land;
            foreach(var blow in blows) if(blow.voice) Object.Destroy(blow.voice.gameObject);
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // PlayOneShot leaves no trace on its source, so those cues are noted here.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    static class OneShots
    {
        internal struct Shot
        {
            internal AudioSource source;
            internal AudioClip clip;
            internal float gain, until;
        }

        internal static readonly Shot[] Recent=new Shot[8];
        static int next;

        internal static void Strike(this AudioSource source,AudioClip clip,float gain=1)
        {
            source.PlayOneShot(clip,gain);
            Recent[next]=new Shot { source=source,clip=clip,gain=gain,until=Time.unscaledTime+clip.length };
            next=(next+1)%Recent.Length;
        }
    }

    // Lists every recording that can be heard now, so a playtester can name
    // the one that sounds wrong. A short cue stays long enough to be read.
    public sealed partial class Instruments
    {
        const float Linger=4, Audible=.004f;
        const int SoundRows=20;

        // One row for every cue. A walk plays a new take twice a second, and
        // the takes would otherwise push the steady loops off the list.
        sealed class Heard
        {
            internal string cue, name;
            internal float level, last, first;
            internal bool loop, placed;
        }

        readonly Dictionary<AudioClip,(string cue,string name)> soundNames=new();
        readonly List<Heard> heard=new();
        // Every audible source with a place in the world, for the debug layer.
        // Four trees can share one recording and still be four places.
        readonly List<(Vector3 at,string label)> sounding=new();
        AudioSource[] voices=Array.Empty<AudioSource>();
        float nextVoices, nextListen;
        bool report;

        public bool Hears(string name) => heard.Exists(h=>h.name==name && h.level>0);
        public int Listed(string cue) => heard.FindAll(h=>h.cue==cue).Count;

        void Listen()
        {
            float now=Time.unscaledTime;
            if(!ShowFps || game.AtTitle || now<nextListen) return;
            nextListen=now+.1f;
            if(now>=nextVoices)
            {
                nextVoices=now+1;
                voices=FindObjectsByType<AudioSource>();
            }
            foreach(var h in heard) h.level=0;
            sounding.Clear();
            if(!AudioListener.pause)
            {
                foreach(var voice in voices)
                    if(voice && voice.clip && voice.isPlaying) Hear(voice.clip,voice,1,now);
                foreach(var shot in OneShots.Recent)
                    if(shot.source && shot.clip && now<shot.until) Hear(shot.clip,shot.source,shot.gain,now);
            }
            for(int i=heard.Count-1;i>=0;i--) if(now-heard[i].last>Linger) heard.RemoveAt(i);
            // New cues join at the top. Steady loops settle underneath.
            heard.Sort((a,b)=>a.loop!=b.loop ? a.loop.CompareTo(b.loop) : b.first.CompareTo(a.first));
            if(!Overlay) return;
            Survey();
            if(report) Report();
            report=false;
        }

        void Hear(AudioClip clip,AudioSource voice,float gain,float now)
        {
            // The sound list otherwise repeats the ship's warning on the visor.
            if(voice==game.Warning?.Voice) return;
            float level=voice.mute ? 0 : gain*voice.volume*Falloff(voice);
            if(level<Audible) return;
            if(!soundNames.TryGetValue(clip,out var known))
            {
                string name=SoundName(clip.name);
                // Storm and Night are pieces of music as well as weather.
                if(game.sounds.Scoring(voice)) name="Music, "+name.ToLowerInvariant();
                soundNames[clip]=known=(name.TrimEnd(digits).TrimEnd(),name);
            }
            Heard row=null;
            foreach(var h in heard) if(h.cue==known.cue) { row=h; break; }
            if(row==null) heard.Add(row=new Heard { cue=known.cue,first=now });
            bool placed=Place(voice,out var at);
            if(level>row.level)
            {
                row.level=level;
                row.name=known.name;
                row.placed=placed;
            }
            row.loop=voice.loop;
            row.last=now;
            if(!Overlay || !placed) return;
            var way=game.eyes.transform.InverseTransformPoint(at);
            sounding.Add((at,$"{known.name}   {way.magnitude:0} m{(way.z<=0 ? "   behind" : "")}"));
        }

        // False for a sound inside the helmet or all around the listener.
        bool Place(AudioSource voice,out Vector3 at)
        {
            if(game.sounds.Site(voice,out at) || game.weather.StormSound?.Site(voice,game,out at)==true) return true;
            at=voice.transform.position;
            return voice.spatialBlend>.05f;
        }

        float Falloff(AudioSource voice)
        {
            float metres=Vector3.Distance(voice.transform.position,game.eyes.transform.position);
            float near=Mathf.Max(.01f,voice.minDistance);
            float far=voice.rolloffMode==AudioRolloffMode.Logarithmic ? near/Mathf.Max(near,metres) :
                1-Mathf.InverseLerp(near,Mathf.Max(near+.01f,voice.maxDistance),metres);
            // The fan under its grille, see ShipAcoustics.Emitter.
            if(voice.rolloffMode==AudioRolloffMode.Custom) far*=far;
            return Mathf.Lerp(1,far,voice.spatialBlend);
        }

        static readonly char[] digits="0123456789".ToCharArray();

        // "ScuffHard2" reads "Scuff hard 2". Footstep and suit clips are named
        // after their surface alone, which would not mean much in a list.
        public static string SoundName(string clip)
        {
            string stem=clip.TrimEnd(digits), take=clip[stem.Length..];
            string label=take.Length>0 && stem is "Cabin" or "Ramp" or "Grass" or "Gravel" or "Soil" or "Mud" or "Oil" or "Bitumen" or "Rock" or "Snow" or "Shallow"
                ? "Footstep "+(stem=="Cabin" ? "deck" : stem.ToLowerInvariant()) : stem switch
            {
                "Suit"=>"Suit rustle", "Air"=>"Wind", "Fabric"=>"Suit cloth", "Sand"=>"Blowing sand",
                "Snow"=>"Blowing snow", "Reed" or "Sedge"=>stem+" in wind", "Submerged"=>"Underwater",
                _=>System.Text.RegularExpressions.Regex.Replace(stem,"(?<=[a-z])[A-Z]",m=>" "+m.Value.ToLowerInvariant())
            };
            return take.Length>0 ? label+" "+take : label;
        }

        // Where the list covers the screen, so no caption hides behind it.
        Rect SoundList(float w) => game.weather.DebugPanel.Open || news.Open || heard.Count==0 ? default :
            new Rect(w-208,68,190,Mathf.Min(heard.Count,SoundRows)*19+8);

        void DrawSounds(float w)
        {
            var list=SoundList(w);
            if(list.width==0) return;
            Fill(list.x,list.y,list.width,list.height,panel);
            // A full list gives up its oldest short cues before any loop.
            int over=Mathf.Max(0,heard.Count-SoundRows), loops=heard.Count;
            while(loops>0 && heard[loops-1].loop) loops--;
            float y=list.y+4;
            for(int i=0;i<heard.Count && y<list.yMax-8;i++)
            {
                if(i>=loops-over && i<loops) continue;
                var h=heard[i];
                // The same square marks its place in the world.
                if(Overlay && h.placed && h.level>0) Fill(list.x+6,y+3,5,5,water);
                Text(list.x+16,y-7,h.name,12,h.level>0 ? frost : muted,124);
                if(h.level>0) Fill(list.x+142,y+4,Mathf.Clamp(40*Mathf.Sqrt(h.level),1,40),3,water);
                y+=19;
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // One voice across all towns. Supply the live ring in world space, caller
    // first. Keep it current as the terrain moves under the ship.
    internal sealed class CellarerAudio
    {
        internal enum Signal { Foot, Ship, Heat }

        readonly Takes taps=new("Fauna/Cellarer",6);
        readonly AudioSource voice;
        readonly AudioLowPassFilter muffle;
        IReadOnlyList<Vector3> mouths;
        Signal signal;
        int beat, count, phrase;
        float wait;
        internal int HeatMouth { get; private set; }=-1;

        internal CellarerAudio(Transform parent)
        {
            var child=new GameObject("Cellarers");
            child.transform.SetParent(parent,false);
            voice=child.AddComponent<AudioSource>();
            muffle=child.AddComponent<AudioLowPassFilter>();
            (voice.playOnAwake,voice.spatialBlend,voice.dopplerLevel,voice.minDistance,voice.maxDistance)=(false,1,0,10,110);
        }

        internal bool Call(Signal alarm,IReadOnlyList<Vector3> ring)
        {
            if(mouths!=null || voice.isPlaying || ring==null || ring.Count==0 || taps.Count==0) return false;
            signal=alarm;
            mouths=ring;
            phrase=alarm==Signal.Foot?3:alarm==Signal.Ship?15:5;
            count=alarm==Signal.Heat || ring.Count==1?phrase:2*phrase;
            beat=0;
            wait=0;
            return true;
        }

        internal bool Calling => mouths!=null;

        internal void Cancel()
        {
            mouths=null;
            if(voice) voice.Stop();
        }

        internal void Tick(Expedition game,float dt)
        {
            HeatMouth=-1;
            if(mouths==null || game.Halted || AudioListener.pause) return;
            var weather=game.weather;
            if(weather.Surroundings==null || weather.StormSound==null || AudioListener.volume<=0)
            {
                mouths=null;
                return;
            }
            Play(dt,game.eyes.transform.position,game.Settings.nature,weather.LocalAir.Density,weather.StormSound.Exposure,weather.Surroundings);
        }

        internal bool Play(float dt,Vector3 ear,float nature,float density,float exposure,Soundscape sky)
        {
            if(mouths==null) return false;
            if(mouths.Count==0 || nature<=0) { mouths=null; return false; }
            wait-=dt;
            if(wait>0 || voice.isPlaying) return false;

            // Another mouth across the garden answers the alarm. For heat
            // five mouths trade single beats, crossing the ring each time.
            bool heat=signal==Signal.Heat, reply=beat>=phrase;
            int index=heat?(mouths.Count==2?beat%2:(beat*2%5)*mouths.Count/5):reply?mouths.Count/2:0;
            var at=mouths[index];
            float d=Vector3.Distance(ear,at);
            float path=Mathf.SmoothStep(1,0,Mathf.InverseLerp(44,110,d))*Mathf.Lerp(.08f,1,exposure)*Hearing.Level(density);
            voice.transform.position=at;
            // Same aperture as ColonyField, with packed sand above the disc.
            muffle.cutoffFrequency=Hearing.Aperture(Mathf.Min(1650,sky?.Cutoff(d)??Hearing.Cutoff(d,density,1)),exposure);
            voice.volume=nature*path*(reply?.5f:signal==Signal.Ship?.65f:.9f);
            voice.clip=taps.Next();
            voice.Play();
            if(heat) HeatMouth=index;
            beat++;
            float interval=heat?1.32f:beat==phrase?.65f:signal==Signal.Ship?.10f:.17f;
            wait=interval+Mathf.Max(-.02f,wait);
            if(beat==count) mouths=null;
            return true;
        }
    }

    internal sealed partial class ColonyField
    {
        AudioSource gritVoice;
        AudioLowPassFilter gritFilter;
        Takes grit;
        double gritTime=double.NaN,gritStart;

        // A seek into a delivery skips the whole burst. Crew time can slew by 12%.
        double GritInterval(double now,float dt)
        {
            double elapsed=now-gritTime;
            gritTime=now;
            if(elapsed==0) return 0;
            if(elapsed>0 && elapsed<.14 && elapsed<=dt*1.12+.00001) return elapsed;
            gritStart=now;
            return 0;
        }

        void TickGrit(LifeTown town,Matrix4x4 heart,Vector3 eye,double now,double elapsed)
        {
            var at=heart.MultiplyPoint3x4(Vector3.up*.416f);
            float d=Vector3.Distance(eye,at);
            if(d>=8) return;
            if(gritVoice) gritVoice.transform.position=at;
            if(elapsed<=0 || game.Halted || AudioListener.pause || AudioListener.volume<=0) return;

            // Each grain contacts the lip after its .30 s rise, even out of view.
            double Age(double time) => ((time+town.Seed%30)%30+30)%30;
            double age=Age(now);
            if(age<.30 || age>=.72 || now-gritStart<age) return;
            double contact=age>=.58?.58:age>=.44?.44:.30;
            if(Age(now-elapsed)>=contact || town.Crumbs().Ore<Matter.Quartz) return;

            var weather=game.weather;
            if(weather.Surroundings==null || weather.StormSound==null) return;
            float exposure=weather.StormSound.Exposure;
            float gain=game.Settings.nature*Hearing.Level(weather.LocalAir.Density)*Mathf.Lerp(.08f,1,exposure)
                *Mathf.SmoothStep(1,0,Mathf.InverseLerp(4,8,d));
            if(gain<=0) return;
            if(!gritVoice)
            {
                var child=new GameObject("Cellarer grit");
                child.transform.SetParent(weather.transform,false);
                gritVoice=child.AddComponent<AudioSource>();
                gritFilter=child.AddComponent<AudioLowPassFilter>();
                (gritVoice.playOnAwake,gritVoice.spatialBlend,gritVoice.dopplerLevel,gritVoice.minDistance)=(false,1,0,1);
                grit=new Takes("Fauna/CellarerGrit",3);
            }
            gritVoice.transform.position=at;
            gritFilter.cutoffFrequency=Hearing.Aperture(weather.Surroundings.Cutoff(d),exposure);
            if(grit.Next() is {} clip) gritVoice.Strike(clip,gain);
        }

        AudioSource trayVoice;
        AudioClip traySet,trayLift;

        internal void TapTray(LifeTown town,int i,KeeperTray.Action action)
        {
            if(action is not (KeeperTray.Action.Set or KeeperTray.Action.Recover) ||
                OceanWorld.World!=OceanWorld.Ochre || !game.Outside || game.Halted || AudioListener.pause) return;

            var m=town.Mouths[i];
            var offset=TrayOffset(town,i,false);
            double e=m.East+offset.x,n=m.North+offset.y;
            if(!Dry(e,n,out float y,out var up)) return;
            if(!trayVoice)
            {
                var child=new GameObject("Cellarer tray");
                child.transform.SetParent(game.weather.transform,false);
                trayVoice=child.AddComponent<AudioSource>();
                (trayVoice.playOnAwake,trayVoice.spatialBlend,trayVoice.dopplerLevel,trayVoice.minDistance)=(false,1,0,2);
                traySet=Resources.Load<AudioClip>("Fauna/TraySet");
                trayLift=Resources.Load<AudioClip>("Fauna/TrayLift");
            }
            var clip=action==KeeperTray.Action.Set?traySet:trayLift;
            trayVoice.transform.position=Surface(e,n,y,up,game).GetPosition();
            if(clip) trayVoice.Strike(clip,VesselAudio.Answer*game.Settings.steps*Hearing.Level(game.weather.LocalAir.Density));
        }
    }
}

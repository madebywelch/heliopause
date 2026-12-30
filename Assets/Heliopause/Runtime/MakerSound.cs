using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // One quiet voice while a machine works and one clear note when something is
    // finished. A printer hums and sizzles close by, a furnace breathes. Drawn
    // from filtered noise, and silent when the machine rests.
    [NoAutoStaticsCleanup] // The clips are made once and shared by every machine.
    internal sealed class MakerSound
    {
        const int Rate=22050;
        static AudioClip servo, breath, chime, gong;
        readonly Expedition game;
        readonly AudioSource work, note;
        readonly bool hot;
        AudioSource feet, oil;
        Takes setDown;
        bool standing, flowing;
        float age;

        internal MakerSound(Expedition game,Transform root,bool hot)
        {
            this.game=game;
            this.hot=hot;
            work=Voice(root,hot?"Furnace":"Printer",.6f,hot?7:5);
            work.loop=true;
            note=Voice(root,hot?"Furnace done":"Printer done",1.5f,16);
        }

        AudioSource Voice(Transform root,string name,float near,float far)
        {
            var source=new GameObject(name).AddComponent<AudioSource>();
            source.transform.SetParent(root,false);
            source.transform.localPosition=new(0,hot?.8f:.3f,.3f);
            source.playOnAwake=false;
            source.spatialBlend=1;
            source.dopplerLevel=0;
            source.rolloffMode=AudioRolloffMode.Linear;
            source.minDistance=near;
            source.maxDistance=far;
            source.volume=0;
            return source;
        }

        internal void FitCanister(Vector3 stand,Vector3 mouth)
        {
            var root=work.transform.parent;
            feet=Voice(root,"Canister feet",1,3);
            feet.transform.localPosition=stand;
            setDown=new Takes("Ship/CargoSet",3);
            oil=Voice(root,"Printer oil",1,3);
            oil.transform.localPosition=mouth;
            oil.clip=Resources.Load<AudioClip>("Outdoors/CanFill");
            oil.pitch=.69f; // The wet part of the recording lasts just over six seconds.
        }

        float Cabin => game ? game.Settings.cabin*(game.sounds ? game.sounds.Others : 1) : 1;

        internal void Pour(in MakerState state,bool busy,float dt)
        {
            if(!oil) return;
            bool present=state.Can!=0;
            // A first view of an occupied stand is not a landing.
            if(present && !standing && dt<10 && state.Running && setDown.Next() is {} hit)
            {
                feet.volume=.75f*Cabin;
                feet.clip=hit;
                feet.Play();
            }
            standing=present;
            bool run=present && busy;
            if(run && !flowing && oil.clip)
            {
                age=0;
                oil.Play();
            }
            flowing=run;
            if(run)
            {
                oil.volume=Cabin*SmoothStep(.64f,.38f,age/1.4f);
                age+=Min(dt,1);
            }
            else if(oil.isPlaying)
            {
                oil.volume=MoveTowards(oil.volume,0,dt*6);
                if(oil.volume==0) oil.Stop();
            }
        }

        internal void Update(float effort,float dt,float voice)
        {
            float gain=(hot ? .11f : .055f)*effort*Cabin*(flowing?.5f:1);
            work.volume=MoveTowards(work.volume,gain,dt*.12f);
            work.pitch=hot ? 1 : Clamp(voice,.9f,1.1f);
            if(work.volume>0)
            {
                if(!work.clip) work.clip=hot ? breath=breath ? breath : Breath() : servo=servo ? servo : Servo();
                if(!work.isPlaying) work.Play();
            }
            else if(work.isPlaying) work.Pause();
        }

        internal void Finish()
        {
            var clip=hot ? gong=gong ? gong : Struck("Furnace done",new[]{196f,523,921},.55f,.9f) : chime=chime ? chime : Struck("Printer done",new[]{784f,1571,2890},.30f,.6f);
            note.volume=(hot ? .10f : .13f)*(game ? game.Settings.cabin : 1);
            if(note.volume>0) note.PlayOneShot(clip);
        }

        internal void Dispose() { if(work) work.Stop(); }

        // Four seconds whose end runs into their beginning.
        static AudioClip Loop(string name,System.Func<int,float,float,float> next,float seconds,float loud)
        {
            int length=(int)(Rate*seconds), seam=Rate/3;
            var wave=new float[length+seam];
            var random=new System.Random(name.Length*97);
            for(int i=0;i<wave.Length;i++) wave[i]=next(i,i/(float)Rate,(float)random.NextDouble()*2-1);
            for(int i=0;i<seam;i++) { float t=i/(float)seam; wave[i]=wave[i]*Sqrt(t)+wave[length+i]*Sqrt(1-t); }
            return Clip(name,wave[..length],loud);
        }

        static AudioClip Clip(string name,float[] wave,float loud)
        {
            float peak=1e-5f;
            foreach(float s in wave) peak=Max(peak,Abs(s));
            for(int i=0;i<wave.Length;i++) wave[i]*=loud/peak;
            var clip=AudioClip.Create(name,wave.Length,1,Rate,false);
            clip.SetData(wave,0);
            return clip;
        }

        internal static AudioClip Motor => servo=servo ? servo : Servo();
        static AudioClip Servo()
        {
            float low=0, soft=0, mid=0, high=0, was=0, grain=0;
            return Loop("Printer at work",(i,t,noise) =>
            {
                // A drive: a soft band of noise round 300 Hz that leans with each stroke.
                low+=.10f*(noise-low);
                soft+=.10f*(low-soft);
                mid+=.030f*(soft-mid);
                float stroke=.6f+.4f*Sin(2*PI*t*.75f)*Sin(2*PI*t*.5f);
                // The melt: the upper part of the noise, in small irregular grains.
                high+=.55f*(noise-was-high);
                was=noise;
                grain+=.004f*(Abs(noise)*Abs(noise)*3-grain);
                return (soft-mid)*1.5f*stroke+high*.022f*Clamp01(grain*1.6f-.7f);
            },4,.8f);
        }

        static AudioClip Breath()
        {
            float a=0, b=0, c=0, slow=0;
            return Loop("Furnace breathing",(i,t,noise) =>
            {
                a+=.035f*(noise-a);
                b+=.030f*(a-b);
                c+=.004f*(b-c);
                slow+=.0006f*(noise-slow);
                float swell=.62f+.38f*Sin(2*PI*t/6);
                return (b-c)*swell*(1+6*slow);
            },12,.8f);
        }

        // Metal that is touched once. Upper partials die first.
        static AudioClip Struck(string name,float[] partials,float hold,float seconds)
        {
            var wave=new float[(int)(Rate*seconds)];
            for(int i=0;i<wave.Length;i++)
            {
                float t=i/(float)Rate, sum=0;
                for(int k=0;k<partials.Length;k++) sum+=Sin(2*PI*partials[k]*t)*Exp(-t*(3+4*k)/hold)/(1+1.6f*k);
                wave[i]=sum*Clamp01(t*320)*Clamp01((seconds-t)*12);
            }
            return Clip(name,wave,.8f);
        }
    }
}

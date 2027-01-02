using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    [NoAutoStaticsCleanup] // The clips are made once and shared by every machine.
    internal sealed class MakerSound
    {
        const int Rate=22050;
        static AudioClip servo, chime;
        readonly Expedition game;
        readonly AudioSource work, note;
        readonly bool hot;
        readonly AudioSource pot, drive;
        readonly AudioClip melt, stream, bar, relay, stop;
        readonly Takes ticks;
        readonly System.Random variation;
        readonly AudioLowPassFilter coilWall, potWall, drawerWall, driveWall;
        bool pouring, startPour, landed, poured, rang;
        bool moving, settled;
        float travel=-1, speed;
        float load, heating, simmer, cooling, heat;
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
            note=Voice(root,hot?"Furnace drawer":"Printer done",1.5f,hot?10:16);
            if(!hot) return;
            pot=Voice(root,"Furnace melt",1,6);
            drive=Voice(root,"Furnace runners",1,6);
            drive.clip=Resources.Load<AudioClip>("Outdoors/DrillMotor");
            drive.pitch=.87f;
            // One strike keeps the stop and both settling taps together at any frame rate.
            stop=Resources.Load<AudioClip>("Ship/FurnaceStop");
            driveWall=drive.gameObject.AddComponent<AudioLowPassFilter>();
            drive.outputAudioMixerGroup=work.outputAudioMixerGroup=pot.outputAudioMixerGroup=note.outputAudioMixerGroup=VesselAudio.Workshop;
            work.transform.localPosition=new(.15f,.62f,.02f);
            pot.transform.localPosition=new(.15f,.78f,.02f);
            coilWall=work.gameObject.AddComponent<AudioLowPassFilter>();
            potWall=pot.gameObject.AddComponent<AudioLowPassFilter>();
            drawerWall=note.gameObject.AddComponent<AudioLowPassFilter>();
            work.clip=Resources.Load<AudioClip>("Ship/FurnaceCoil");
            relay=Resources.Load<AudioClip>("Ship/Relay2");
            melt=Resources.Load<AudioClip>("Ship/FurnaceMelt");
            stream=Resources.Load<AudioClip>("Ship/FurnacePour");
            bar=Resources.Load<AudioClip>("Ship/FurnaceBar");
            variation=new System.Random();
            ticks=new Takes("Ship/HullTick",2,shuffle:variation);
        }

        AudioSource Voice(Transform root,string name,float near,float far)
        {
            var source=new GameObject(name).AddComponent<AudioSource>();
            source.transform.SetParent(root,false);
            source.transform.localPosition=new(0,.3f,.3f);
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

        // Follow the visible stream, including the last run after power cuts.
        internal void Stream(bool open,float dt,float fire,float slide)
        {
            heat=fire;
            drive.transform.localPosition=new(0,.22f,.16f+.20f*SmoothStep(0,1,slide));
            note.transform.localPosition=open ? new(.15f,.33f,.15f) : drive.transform.localPosition;

            // A restored view only establishes position. Power can freeze either stroke.
            moving=travel>=0 && dt<10 && slide!=travel;
            settled=moving && slide==1;
            travel=slide;
            startPour=open && !pouring && dt<10;
            pouring=open;
        }

        internal void Update(in MakerState state,float effort,float dt,float voice)
        {
            if(hot) Smelt(state,dt);
            else
            {
                float gain=.055f*effort*Cabin*(flowing?.5f:1);
                work.volume=MoveTowards(work.volume,gain,dt*.12f);
                work.pitch=Clamp(voice,.9f,1.1f);
                if(work.volume>0 && !work.clip) work.clip=Motor;
            }
            if(work.volume>0 && work.clip)
            {
                if(!work.isPlaying) work.Play();
            }
            else if(work.isPlaying) work.Pause();
        }

        // The player can take the output before the pour animation ends.
        // A loaded drawer, a blocked recipe or a withdrawal earns no strike.
        int bars=-1;
        internal void Bars(int count)
        {
            landed=bars>=0 && count>bars;
            bars=count;
        }

        void Smelt(in MakerState state,float dt)
        {
            bool ring=landed && dt<10;
            landed=false;
            float power=state.Running && !state.Starved ? state.Heat : 0;
            if(!moving && speed==0 && power==0 && load==0 && !ring && !startPour && cooling<=0 && !note.isPlaying && !pot.isPlaying) return;

            var home=game ? game.Home : null;
            var path=Hearing.Passage.Open;
            if(home?.Gas!=null)
            {
                var room=home.Here.RoomAt(home.Into(home.Here,work.transform.position));
                if(room==null) path=home.Passage;
                else if(room!=home.Gas.Room) path=new Hearing.Passage(true,21,0);
            }
            float gain=Cabin*path.Gain;
            coilWall.cutoffFrequency=potWall.cutoffFrequency=drawerWall.cutoffFrequency=driveWall.cutoffFrequency=path.Cutoff;
            note.volume=gain;

            // Follow the eased stroke in both directions. A short release also
            // covers loss of power. Only the outer stop takes the weight of bars.
            float target=moving ? 4*travel*(1-travel) : 0;
            speed=MoveTowards(speed,target,dt*16);
            drive.volume=gain*.16f*speed;
            if(speed>0 && drive.clip)
            {
                if(!drive.isPlaying) drive.Play();
            }
            else if(drive.isPlaying) drive.Stop();
            if(settled && stop) note.Strike(stop,.16f);

            // The coil ramps up under the weather. Let the contactor mark
            // the first powered frame, never a loaded view or a bar strike.
            if(power>0 && load==0 && dt<10 && !moving && !ring && !startPour && relay)
                note.Strike(relay,VesselAudio.Answer);

            // Heat is delivered kW / 20. Spin down in a third of a second.
            load=MoveTowards(load,power,dt*(power<load?3:1.6f));
            if(load==0) heating=0;
            else heating+=Min(dt,10);
            work.pitch=.79f+.21f*load;
            work.volume=gain*load*SmoothStep(.44f,.16f,heating/9);

            // Short, irregular bubbles leave space for the stream and drawer.
            pot.volume=gain*load*(pouring?.15f:1);
            if(power==0 || heat<.35f) simmer=0;
            else if((simmer-=dt)<=0)
            {
                if(!moving && !pouring && !ring && melt)
                {
                    pot.pitch=.85f+.23f*(float)variation.NextDouble();
                    pot.Strike(melt,heating<5?.48f:.24f);
                }
                simmer=4+4*(float)variation.NextDouble();
            }
            if(startPour && stream)
            {
                note.Strike(stream,poured?.24f:.36f);
                poured=true;
            }
            if(ring && bar)
            {
                // First bar leads the later ones, no louder than the mining beam.
                float receipt=rang?.24f:.30f;
                note.Strike(bar,startPour || settled ? receipt*.5f : receipt);
                rang=true;
                cooling=.8f+.55f*(float)variation.NextDouble();
            }
            else if(cooling>0 && (cooling-=dt)<=0 && !moving && !pouring && ticks.Next() is {} tick)
                note.Strike(tick,.23f);
        }

        internal void Finish()
        {
            if(!chime) chime=Struck("Printer done",new[]{784f,1571,2890},.30f,.6f);
            note.volume=.13f*(game ? game.Settings.cabin : 1);
            if(note.volume>0) note.Strike(chime);
        }

        internal void Dispose()
        {
            if(work) work.Stop();
            if(pot) pot.Stop();
            if(drive) drive.Stop();
            if(note) note.Stop();
        }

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

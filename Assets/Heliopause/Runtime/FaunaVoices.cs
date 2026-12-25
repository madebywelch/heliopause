using UnityEngine;

namespace Heliopause
{
    // A call follows its animal, including when the observer moves. Limit
    // the mix to one voice and the closest set of feet, independent of herd size.
    internal sealed class FaunaVoices
    {
        internal enum Call { Quiet, Rest, Graze, Care, Alarm, Pain }

        sealed class Bank
        {
            readonly AudioClip[] clips=new AudioClip[(int)Call.Pain+1];
            public Bank(string name)
            {
                for(int i=1;i<clips.Length;i++)
                    clips[i]=Resources.Load<AudioClip>("Fauna/"+name+(Call)i);
            }
            public AudioClip this[Call call] => clips[(int)call];
        }

        readonly struct Candidate
        {
            public readonly uint id;
            public readonly int species;
            public readonly Vector3 position;
            public readonly Call call;
            public readonly float range, distance, depth;
            public Candidate(uint id,int species,Vector3 position,Call call,float range,float distance,float depth)
            {
                this.id=id;
                this.species=species;
                this.position=position;
                this.call=call;
                this.range=range;
                this.distance=distance;
                this.depth=depth;
            }
        }

        readonly Bank[] banks=new Bank[7];
        readonly (uint id,int species,Call call,float until)[] recent=new (uint,int,Call,float)[16];
        readonly AudioSource voice, feet;
        readonly AudioLowPassFilter filter, tread;
        readonly Expedition game;
        readonly AudioClip hoof;
        int next, world=-1, phase;
        float scan, quietUntil, stepAt;
        uint walker;
        Candidate speaker, candidate;
        bool tracked;

        internal FaunaVoices(Expedition owner)
        {
            game=owner;
            AudioSource Source(string name)
            {
                var child=new GameObject(name);
                child.transform.SetParent(owner.weather.transform,false);
                var audio=child.AddComponent<AudioSource>();
                audio.playOnAwake=false;
                audio.spatialBlend=1;
                audio.dopplerLevel=0;
                audio.rolloffMode=AudioRolloffMode.Logarithmic;
                return audio;
            }
            voice=Source("Wildlife");
            feet=Source("Herd footfalls");
            filter=voice.gameObject.AddComponent<AudioLowPassFilter>();
            tread=feet.gameObject.AddComponent<AudioLowPassFilter>();
            hoof=Resources.Load<AudioClip>("Fauna/Hoof");
        }

        static string Species(int index) => index switch
        {
            0=>"Reedhart",1=>"Sailback",2=>"Tidecrown",3=>"Frostback",
            4=>"Glassfin",5=>"Veilray",6=>"Ridgewhale",_=>null
        };

        internal static Call Behaviour(in FaunaContact animal,bool nearby)
        {
            if(animal.Dead) return animal.DeathTime<.35f?Call.Pain:Call.Quiet;
            if(animal.Running || animal.Alarm>.48f) return Call.Alarm;
            if(animal.Feeding) return Call.Graze;
            if(animal.Regrouping || nearby && animal.Speed<.52f && animal.Rest<.4f) return Call.Care;
            if(animal.Rest>.45f || animal.Watching || animal.Speed<.12f) return Call.Rest;
            return Call.Quiet;
        }

        void Offer(uint id,int species,Vector3 position,Call call,float range,float depth=0)
        {
            if((uint)species>=banks.Length) return;
            if(speaker.id==id && speaker.species==species && voice.isPlaying)
            {
                voice.transform.position=position;
                tracked=true;
            }
            if(call==Call.Quiet || call<candidate.call) return;
            float distance=(position-game.eyes.transform.position).sqrMagnitude;
            if(distance>range*range || call==candidate.call && distance>=candidate.distance) return;
            if(Time.time<quietUntil && (call<Call.Alarm || call<=speaker.call)) return;
            foreach(var previous in recent)
                if(previous.id==id && previous.species==species && Time.time<previous.until &&
                    (call<=previous.call || call<Call.Alarm)) return;
            var bank=banks[species]??=new Bank(Species(species));
            if(bank[call]) candidate=new Candidate(id,species,position,call,range,distance,depth);
        }

        internal static Call Behaviour(in MarineContact animal)
        {
            if(animal.Hurt>.4f) return Call.Pain;
            if(animal.Alarm>.4f) return Call.Alarm;
            if(animal.Caring) return Call.Care;
            if(animal.Feeding) return Call.Graze;
            return animal.Rest>.65f ? Call.Rest : Call.Quiet;
        }

        void Sea(MarineField pod)
        {
            for(int i=0;i<pod.Count;i++)
            {
                var animal=pod[i];
                float range=animal.Species switch {
                    MarineSpecies.Ridgewhale=>180, MarineSpecies.Veilray=>60, _=>24
                };
                Offer(animal.Id,4+(int)animal.Species,animal.Position,Behaviour(animal),range,animal.Depth);
            }
        }

        void Land(FaunaField herd,float gain)
        {
            float nearest=27*27;
            FaunaContact walkerPose=default;
            for(int i=0;i<herd.Count;i++)
            {
                var animal=herd[i];
                bool nearby=false;
                float distance=(animal.Position-game.eyes.transform.position).sqrMagnitude;
                if(distance<nearest && animal.Speed>.55f && !animal.Dead)
                {
                    nearest=distance;
                    walkerPose=animal;
                }
                if(distance<42*42 && animal.Speed<.52f && !animal.Feeding)
                {
                    for(int j=0;j<herd.Count;j++)
                    {
                        var other=herd[j];
                        if(i==j || animal.Herd!=other.Herd || (animal.Position-other.Position).sqrMagnitude>9) continue;
                        nearby=true;
                        break;
                    }
                }
                var call=Behaviour(animal,nearby);
                var head=animal.Position+(animal.Normal*(1-.55f*animal.Graze)+animal.Forward*.55f)*animal.Scale;
                Offer(animal.Id,animal.Species,head,call,call>=Call.Alarm?110:42);
            }
            for(int i=0;i<herd.CarcassCount;i++)
            {
                ref readonly var body=ref herd.Carcass(i);
                Offer(body.Id,body.Species,body.Position,Behaviour(body,false),90);
            }
            if(nearest==27*27 || !hoof) { walker=0; return; }
            int step=Mathf.FloorToInt(walkerPose.Phase*(4/(2*Mathf.PI)));
            if(walkerPose.Id==walker && step!=phase && Time.time>=stepAt)
            {
                feet.transform.position=walkerPose.Position;
                feet.minDistance=2.5f;
                feet.maxDistance=28;
                feet.volume=gain*Mathf.Lerp(.14f,.39f,Mathf.Clamp01(walkerPose.Speed/7));
                feet.pitch=Mathf.Clamp((.94f+.06f*(step%2))/walkerPose.Scale,.78f,1.25f);
                feet.clip=hoof;
                feet.Play();
                stepAt=Time.time+.15f;
            }
            walker=walkerPose.Id;
            phase=step;
        }

        public void Stop()
        {
            // Weather owns both emitters and can unload before the player.
            if(voice) voice.Stop();
            if(feet) feet.Stop();
            world=-1;
            walker=0;
            quietUntil=stepAt=scan=0;
            System.Array.Clear(recent,0,recent.Length);
        }

        public void Tick(float dt)
        {
            if(game.InOrbit || game.Route.Active || game.AtTitle || game.Lost || game.Altitude>360 ||
                game.Settings.ambience<=0 || game.Settings.volume<=0)
            {
                if(world>=0) Stop();
                return;
            }
            if(world!=OceanWorld.World)
            {
                Stop();
                world=OceanWorld.World;
            }
            if((scan-=dt)>0) return;
            scan=.06f;
            float exposure=game.weather.StormSound.Exposure;
            float gain=game.Settings.ambience*Mathf.Lerp(.12f,1,exposure);
            candidate=default;
            tracked=false;
            if(game.Fauna!=null) Land(game.Fauna,gain);
            if(game.Marine!=null) Sea(game.Marine);
            if(!tracked && voice.isPlaying) voice.Stop();
            if(candidate.call!=Call.Quiet)
            {
                speaker=candidate;
                float variation=(speaker.id%97)/96f;
                voice.transform.position=speaker.position;
                voice.minDistance=speaker.range*.16f;
                voice.maxDistance=speaker.range;
                voice.pitch=.9f+.18f*variation;
                voice.clip=banks[speaker.species][speaker.call];
                voice.Play();
                float duration=voice.clip.length/voice.pitch;
                quietUntil=Time.time+duration+(speaker.call>=Call.Alarm?2:3.5f);
                recent[next]=(speaker.id,speaker.species,speaker.call,quietUntil+5+variation*8);
                next=(next+1)%recent.Length;
            }
            bool marine=speaker.species>=4;
            float coupling=game.Afloat?.46f:.13f;
            float path=marine ? Mathf.Lerp(coupling,.36f,exposure)/(1+.045f*speaker.depth) : Mathf.Lerp(.12f,1,exposure);
            voice.volume=game.Settings.ambience*path*(speaker.call>=Call.Alarm?.86f:.58f);
            filter.cutoffFrequency=marine ? Mathf.Lerp(680,2400,exposure) : Mathf.Lerp(1100,19000,exposure);
            tread.cutoffFrequency=Mathf.Lerp(900,15500,exposure);
        }
    }
}

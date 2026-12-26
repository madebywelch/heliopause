using UnityEngine;

namespace Heliopause
{
    // A call follows its animal, including when the observer moves. Limit
    // the mix to one voice and the closest set of feet, independent of herd size.
    public sealed class FaunaVoices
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
        const float LandReach=48, QuietReach=32, FootReach=22;
        float scan, quietUntil, stepAt, strideGain;
        float exposure;
        Vector3 listener;
        uint walker, treadId;
        Candidate speaker, candidate;
        bool tracked, treadTracked, selecting;

        internal FaunaVoices(Expedition owner)
        {
            game=owner;
            AudioSource Source(string name)
            {
                var child=new GameObject(name);
                child.transform.SetParent(owner.weather.transform,false);
                var audio=child.AddComponent<AudioSource>();
                audio.playOnAwake=false;
                audio.volume=0;
                audio.spatialBlend=1;
                audio.dopplerLevel=0;
                audio.rolloffMode=AudioRolloffMode.Logarithmic;
                return audio;
            }
            voice=Source("Wildlife");
            feet=Source("Herd footfalls");
            filter=voice.gameObject.AddComponent<AudioLowPassFilter>();
            tread=feet.gameObject.AddComponent<AudioLowPassFilter>();
            feet.minDistance=2.5f;
            feet.maxDistance=FootReach;
            hoof=Resources.Load<AudioClip>("Fauna/Hoof");
        }

        static string Species(int index) => index switch
        {
            0=>"Reedhart",1=>"Sailback",2=>"Tidecrown",3=>"Frostback",
            4=>"Glassfin",5=>"Veilray",6=>"Ridgewhale",_=>null
        };

        internal static Call Behaviour(in FaunaContact animal,bool nearby)
        {
            if(animal.Predator) return Call.Quiet;
            if(animal.Dead) return animal.DeathTime<.35f?Call.Pain:Call.Quiet;
            if(animal.Running || animal.Alarm>.48f) return Call.Alarm;
            if(animal.Feeding) return Call.Graze;
            if(animal.Regrouping || nearby && animal.Speed<.52f && animal.Rest<.4f) return Call.Care;
            if(animal.Rest>.45f || animal.Watching || animal.Speed<.12f) return Call.Rest;
            return Call.Quiet;
        }

        // Poses include terrain height and ship attitude in deck space. A low
        // chase camera cannot bring an animal closer than the ship itself.
        float DistanceSquared(Vector3 point)
        {
            float distance=(point-listener).sqrMagnitude;
            return game.Exterior ? Mathf.Max(distance,point.sqrMagnitude) : distance;
        }

        // Unity logarithmic rolloff holds its last value beyond maxDistance.
        // Taper to silence over the outer half of the audible radius instead.
        // Only a floating hull transmits long-range calls through the water.
        public static float Transmission(float distanceSquared,float range,float exposure,
            bool marine=false,bool afloat=false,float depth=0)
        {
            bool wet=marine && afloat;
            if(!wet)
                range=Mathf.Min(range,marine?32:LandReach)*Mathf.Lerp(.33f,1,exposure);
            float limit=range*range;
            if(distanceSquared>=limit) return 0;
            float gain=marine ? Mathf.Lerp(wet?.46f:.055f,.36f,exposure)/(1+.045f*depth)
                              : Mathf.Lerp(.08f,1,exposure);
            return gain*Mathf.SmoothStep(1,0,Mathf.InverseLerp(.25f*limit,limit,distanceSquared));
        }

        float Path(float distanceSquared,float range,bool marine=false,float depth=0) =>
            Transmission(distanceSquared,range,exposure,marine,game.Afloat,depth);

        void Offer(uint id,int species,Vector3 position,Call call,float range,float depth=0)
        {
            if((uint)species>=banks.Length) return;
            if(speaker.id==id && speaker.species==species && voice.isPlaying)
            {
                speaker=new Candidate(id,species,position,speaker.call,speaker.range,DistanceSquared(position),depth);
                tracked=true;
            }
            if(!selecting || call==Call.Quiet || call<candidate.call) return;
            if(Time.time<quietUntil && (call<Call.Alarm || call<=speaker.call)) return;
            float distance=DistanceSquared(position);
            if(call==candidate.call && distance>=candidate.distance) return;
            if(Path(distance,range,species>=4,depth)<=0) return;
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

        void Land(FaunaField herd)
        {
            float nearest=FootReach*FootReach;
            FaunaContact walkerPose=default;
            for(int i=0;i<herd.Count;i++)
            {
                var animal=herd[i];
                // The first marine voice bank shares the riftstalker’s species
                // number. No borrowed marine calls or ungulate hoof samples.
                if(animal.Predator) continue;
                if(animal.Id==treadId && feet.isPlaying)
                {
                    feet.transform.position=animal.Position;
                    treadTracked=true;
                }
                if(!selecting && animal.Id!=speaker.id) continue;
                bool nearby=false;
                float distance=DistanceSquared(animal.Position);
                if(selecting && distance<nearest && animal.Speed>.55f && !animal.Dead &&
                    Path(distance,FootReach)>0)
                {
                    nearest=distance;
                    walkerPose=animal;
                }
                if(selecting && distance<QuietReach*QuietReach && animal.Speed<.52f && !animal.Feeding)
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
                Offer(animal.Id,animal.Species,head,call,call>=Call.Alarm?LandReach:QuietReach);
            }
            for(int i=0;i<herd.CarcassCount;i++)
            {
                ref readonly var body=ref herd.Carcass(i);
                if(body.Predator) continue;
                Offer(body.Id,body.Species,body.Position,Behaviour(body,false),LandReach);
            }
            if(!selecting) return;
            if(nearest==FootReach*FootReach || !hoof) { walker=0; return; }
            int step=Mathf.FloorToInt(walkerPose.Phase*(4/(2*Mathf.PI)));
            if(walkerPose.Id==walker && step!=phase && Time.time>=stepAt)
            {
                feet.transform.position=walkerPose.Position;
                treadId=walkerPose.Id;
                treadTracked=true;
                strideGain=Mathf.Lerp(.14f,.39f,Mathf.Clamp01(walkerPose.Speed/7));
                feet.volume=game.Settings.ambience*strideGain*Path(nearest,FootReach);
                feet.pitch=Mathf.Clamp((.94f+.06f*(step%2))/walkerPose.Scale,.78f,1.25f);
                feet.clip=hoof;
                feet.Play();
                stepAt=Time.time+.15f;
            }
            walker=walkerPose.Id;
            phase=step;
        }

        static void Silence(AudioSource source)
        {
            source.volume=0;
            source.Stop();
        }

        public void Stop()
        {
            // Weather owns both emitters and can unload before the player.
            if(voice) Silence(voice);
            if(feet) Silence(feet);
            world=-1;
            walker=treadId=0;
            speaker=default;
            quietUntil=stepAt=scan=0;
            System.Array.Clear(recent,0,recent.Length);
        }

        public void Tick(float dt)
        {
            if(game.InOrbit || game.Route.Active || game.AtTitle || game.Lost ||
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
            // Choose new calls at the herd's cadence but follow audible ones
            // each frame, including a fast climb or a listener change.
            selecting=(scan-=dt)<=0;
            if(!selecting && !voice.isPlaying && !feet.isPlaying) return;
            if(selecting) scan=.06f;
            listener=game.eyes.transform.position;
            exposure=game.weather.StormSound.Exposure;
            candidate=default;
            tracked=treadTracked=false;
            if(game.Fauna!=null) Land(game.Fauna);
            if(game.Marine!=null && (selecting || speaker.species>=4)) Sea(game.Marine);

            if(feet.isPlaying)
            {
                float path=treadTracked ? Path(DistanceSquared(feet.transform.position),FootReach) : 0;
                if(path<=0) Silence(feet);
                else
                {
                    feet.volume=game.Settings.ambience*strideGain*path;
                    tread.cutoffFrequency=Mathf.Lerp(900,15500,exposure);
                }
            }

            bool start=candidate.call!=Call.Quiet;
            if(start) speaker=candidate;
            else if(!voice.isPlaying) return;
            bool marine=speaker.species>=4;
            float transmission=start || tracked ? Path(speaker.distance,speaker.range,marine,speaker.depth) : 0;
            if(transmission<=0)
            {
                Silence(voice);
                return;
            }
            voice.transform.position=speaker.position;
            voice.volume=game.Settings.ambience*transmission*(speaker.call>=Call.Alarm?.86f:.58f);
            filter.cutoffFrequency=marine ? Mathf.Lerp(680,2400,exposure) : Mathf.Lerp(1100,19000,exposure);
            if(start)
            {
                float variation=(speaker.id%97)/96f;
                voice.minDistance=Mathf.Min(6,speaker.range*.16f);
                voice.maxDistance=speaker.range;
                voice.pitch=.9f+.18f*variation;
                voice.clip=banks[speaker.species][speaker.call];
                voice.Play();
                float duration=voice.clip.length/voice.pitch;
                quietUntil=Time.time+duration+(speaker.call>=Call.Alarm?2:3.5f);
                recent[next]=(speaker.id,speaker.species,speaker.call,quietUntil+5+variation*8);
                next=(next+1)%recent.Length;
            }
        }
    }
}

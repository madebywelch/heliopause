using UnityEngine;

namespace Heliopause
{
    // An animal is heard for a reason: it has seen the player, it is hurt, it calls its
    // young, or it feeds within a few metres of someone who came that close. Standing
    // about is silent. One voice and the closest running feet, whatever the herd size.
    public sealed class FaunaVoices
    {
        internal enum Call { Quiet, Graze, Care, Alarm, Pain }

        sealed class Bank
        {
            readonly Takes[] calls=new Takes[(int)Call.Pain+1];
            public Bank(string name)
            {
                for(int i=1;i<calls.Length;i++) calls[i]=new Takes(name+(Call)i,true);
            }
            public Takes this[Call call] => calls[(int)call];
        }

        // Several recordings of one sound, never the same one twice running.
        // A call's first take has no number, a footfall's does.
        sealed class Takes
        {
            readonly AudioClip[] clips=new AudioClip[4];
            readonly int count;
            int last=-1;
            public bool Any => count>0;
            public Takes(string name,bool call)
            {
                for(int i=1;i<=clips.Length;i++)
                {
                    var clip=Resources.Load<AudioClip>("Fauna/"+name+(call && i==1?"":i));
                    if(clip) clips[count++]=clip;
                }
            }
            public AudioClip Draw(System.Random random)
            {
                if(count<2) return clips[0];
                last=(last+1+random.Next(count-1))%count;
                return clips[last];
            }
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

        // Species of the land come first, those of the sea from here on.
        const int Marine=16;
        readonly Bank[] banks=new Bank[Marine+3];
        readonly (uint id,int species,Call call,float until)[] recent=new (uint,int,Call,float)[16];
        readonly AudioSource voice, feet, blow, bark;
        readonly AudioClip barking;
        internal const float CallGap=8, BarkWindow=.75f;
        float hartAt, barkAt;
        readonly AudioLowPassFilter filter, tread, crack;
        readonly Expedition game;
        readonly AudioClip hoof;
        readonly System.Random random=new(5077);
        readonly Takes soft=new("TreadSoft",false), firm=new("TreadHard",false), wet=new("TreadWet",false),
            crust=new("TreadSnow",false), pad=new("Pad",false);
        int next, world=-1, phase;
        internal const float LandReach=48;
        const float QuietReach=32, CloseReach=8, FootReach=22, ClashReach=320;
        float pitch=1, blowAt;
        float scan, quietUntil, careAt, grazeAt, stepAt, strideGain, heard;
        float exposure;
        bool water;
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
            blow=Source("Clash");
            bark=Source("Ferndiver");
            bark.rolloffMode=AudioRolloffMode.Linear;
            bark.minDistance=5;
            bark.maxDistance=95;
            barking=Resources.Load<AudioClip>("Fauna/FerndiverBark");
            crack=blow.gameObject.AddComponent<AudioLowPassFilter>();
            blow.minDistance=12;
            blow.maxDistance=ClashReach;
            filter=voice.gameObject.AddComponent<AudioLowPassFilter>();
            tread=feet.gameObject.AddComponent<AudioLowPassFilter>();
            feet.minDistance=2.5f;
            feet.maxDistance=FootReach;
            hoof=Resources.Load<AudioClip>("Fauna/Hoof");
        }

        static string Species(int index) => index switch
        {
            0=>"Reedhart",1=>"Sailback",2=>"Tidecrown",3=>"Frostback",
            FaunaKinds.Ledgehorn=>"Ledgehorn",FaunaKinds.Stonepip=>"Stonepip",FaunaKinds.Ferndiver=>"Ferndiver",FaunaKinds.Galekite=>"Galekite",FaunaKinds.Lowmane=>"Lowmane",
            Marine=>"Glassfin",Marine+1=>"Veilray",Marine+2=>"Ridgewhale",_=>null
        };

        internal static Call Behaviour(in FaunaContact animal,bool nearby)
        {
            if(animal.Predator) return Call.Quiet;
            if(animal.Dead) return animal.DeathTime<.35f?Call.Pain:Call.Quiet;
            if(animal.Running || animal.Alarm>.48f) return Call.Alarm;
            if(animal.Feeding || animal.Act==FaunaAct.Graze && animal.Graze>.8f) return Call.Graze;
            // Low sounds between two that know each other, and one for the others.
            if(animal.Act is FaunaAct.Call or FaunaAct.Nuzzle or FaunaAct.Nurse) return Call.Care;
            if(animal.Act is FaunaAct.Stand or FaunaAct.Freeze or FaunaAct.Drink or FaunaAct.Clash or FaunaAct.Shove) return Call.Quiet;
            if(animal.Regrouping || nearby && animal.Speed<.52f && animal.Rest<.4f) return Call.Care;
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
        // Almost nothing a fish says crosses the surface into the air. Marine
        // calls need water at the listener or a floating hull to carry them.
        public static float Transmission(float distanceSquared,float range,float exposure,
            bool marine=false,bool immersed=false,float depth=0)
        {
            if(marine && !immersed) return 0;
            if(!marine) range=Mathf.Min(range,LandReach)*Mathf.Lerp(.33f,1,exposure);
            float limit=range*range;
            if(distanceSquared>=limit) return 0;
            float gain=marine ? .46f/(1+.045f*depth) : Mathf.Lerp(.08f,1,exposure);
            return gain*Mathf.SmoothStep(1,0,Mathf.InverseLerp(.25f*limit,limit,distanceSquared));
        }

        // A home takes its share whole, without the body a hull lets through.
        float Path(float distanceSquared,float range,bool marine=false,float depth=0) =>
            Transmission(distanceSquared,range,game.Passage.Indoors ? 1 : exposure,marine,water,depth)*
                (marine ? 1 : Hearing.Level(game.weather.LocalAir.Density)*Hearing.CallGain(game,exposure))*game.Passage.Gain;

        // A closed cabin leaves only the body of a nearby call.
        float Tone(Vector3 source,bool marine) => Mathf.Min(game.Passage.Cutoff,marine ? game.Exterior || game.Outside?5200:900 :
            Hearing.HullCutoff(game,Hearing.Aperture(game.weather.Surroundings.Cutoff((source-listener).magnitude),exposure),exposure));

        void Offer(uint id,int species,Vector3 position,Call call,float range,float depth=0)
        {
            if((uint)species>=banks.Length) return;
            if(speaker.id==id && speaker.species==species && voice.isPlaying)
            {
                speaker=new Candidate(id,species,position,speaker.call,speaker.range,DistanceSquared(position),depth);
                tracked=true;
            }
            if(!selecting || call==Call.Quiet || call<candidate.call) return;
            if(species==FaunaKinds.Reedhart && Time.time<hartAt) return;
            if(call==Call.Graze && Time.time<grazeAt || call==Call.Care && Time.time<careAt) return;
            if(Time.time<quietUntil && (call<Call.Alarm || call<=speaker.call)) return;
            float distance=DistanceSquared(position);
            if(call==candidate.call && distance>=candidate.distance) return;
            if(Path(distance,range,species>=Marine,depth)<=0) return;
            foreach(var previous in recent)
                if(previous.id==id && previous.species==species && Time.time<previous.until &&
                    (call<=previous.call || call<Call.Alarm)) return;
            var bank=banks[species]??=new Bank(Species(species));
            if(bank[call].Any) candidate=new Candidate(id,species,position,call,range,distance,depth);
        }

        internal static Call Behaviour(in MarineContact animal)
        {
            if(animal.Hurt>.4f) return Call.Pain;
            if(animal.Alarm>.4f) return Call.Alarm;
            if(animal.Caring) return Call.Care;
            if(animal.Feeding) return Call.Graze;
            return Call.Quiet;
        }

        void Sea(MarineField pod)
        {
            for(int i=0;i<pod.Count;i++)
            {
                var animal=pod[i];
                float range=animal.Species switch {
                    MarineSpecies.Ridgewhale=>180, MarineSpecies.Veilray=>60, _=>24
                };
                Offer(animal.Id,Marine+(int)animal.Species,animal.Position,Behaviour(animal),range,animal.Depth);
            }
        }

        void Land(FaunaField herd)
        {
            float nearest=FootReach*FootReach;
            FaunaContact walkerPose=default;
            for(int i=herd.PastureAnimal.Id!=0?-1:0;i<herd.Count;i++)
            {
                var animal=i<0?herd.PastureAnimal:herd[i];
                if(animal.Id==treadId && feet.isPlaying)
                {
                    feet.transform.position=animal.Position;
                    treadTracked=true;
                }
                if(!selecting && animal.Id!=speaker.id) continue;
                float distance=DistanceSquared(animal.Position);
                if(selecting && distance<nearest && animal.Speed>(animal.Predator ? 1.2f : 3) && !animal.Dead &&
                    Path(distance,FootReach)>0)
                {
                    nearest=distance;
                    walkerPose=animal;
                }
                // The friend sees the same look back through CrewWildlife.
                if(animal.Species==FaunaKinds.Ferndiver)
                {
                    if(selecting && animal.Act==FaunaAct.Call && animal.ActAge<BarkWindow &&
                        distance<95*95 && Time.time>=barkAt && barking)
                    {
                        bark.transform.position=animal.Position;
                        bark.pitch=.93f+.14f*Herd.Vigilance(animal.Id^0x77u);
                        bark.volume=game.Settings.nature*.34f*Mathf.Lerp(.05f,1,exposure)*Hearing.Level(game.weather.LocalAir.Density);
                        bark.clip=barking;
                        bark.Play();
                        barkAt=Time.time+CallGap;
                    }
                    continue;
                }
                // A hunter has no calls. It gives itself away by its weight alone.
                if(animal.Predator) continue;
                bool nearby=false;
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
                if(call==Call.Alarm && herd.Listens(in animal)) call=Call.Quiet;
                var head=animal.OnFan
                    ? animal.Position+(animal.Normal*animal.Lip+animal.Forward*Forage.Reach(animal.Species))*animal.Scale
                    : animal.Position+(animal.Normal*(1-.55f*animal.Graze)+animal.Forward*.55f)*animal.Scale;
                Offer(animal.Id,animal.Species,head,call,call>=Call.Alarm || animal.Act==FaunaAct.Call?LandReach:call==Call.Graze?CloseReach:QuietReach);
                // A young voice is high and an old one low.
                if(candidate.id==animal.Id) pitch=Mathf.Lerp(1.3f,1,animal.Maturity)*(animal.Age==FaunaAge.Elder?.93f:1)*(animal.Male?.94f:1);
                if(animal.Act==FaunaAct.Clash && animal.ActAge<.4f && animal.Partner>animal.Id) Blow(in animal,distance);
            }
            foreach(ref readonly var p in herd.Foragers)
            {
                if(p.Id==0 || p.Alarm==0 && speaker.id!=p.Id) continue;
                // Borrow a short herd alarm at a small animal's pitch.
                Offer(p.Id,FaunaKinds.Reedhart,herd.BankPosition(in p),p.Alarm>0?Call.Alarm:Call.Quiet,ThimbleNest.CallRange);
                if(candidate.id==p.Id) pitch=2.4f;
            }
            for(int i=0;i<herd.CarcassCount;i++)
            {
                ref readonly var body=ref herd.Carcass(i);
                if(body.Predator) continue;
                Offer(body.Id,body.Species,body.Position,Behaviour(body,false),LandReach);
            }
            if(!selecting) return;
            if(nearest==FootReach*FootReach) { walker=0; return; }
            int step=Mathf.FloorToInt(walkerPose.Phase*(4/(2*Mathf.PI)));
            if(walkerPose.Id==walker && step!=phase && Time.time>=stepAt)
            {
                feet.transform.position=walkerPose.Position;
                treadId=walkerPose.Id;
                treadTracked=true;
                // A frostback is half as heavy again as the other grazers.
                float mass=walkerPose.Scale*(walkerPose.Species is FaunaKinds.Frostback or FaunaKinds.Lowmane?1.3f:1);
                strideGain=walkerPose.Predator ? Mathf.Lerp(.05f,.30f,Mathf.Clamp01(walkerPose.Speed/9))
                    : Mathf.Lerp(.14f,.39f,Mathf.Clamp01(walkerPose.Speed/7))*Mathf.Clamp(mass,.7f,1.3f);
                feet.volume=game.Settings.nature*game.sounds.Others*strideGain*Path(nearest,FootReach);
                tread.cutoffFrequency=Tone(walkerPose.Position,false);
                feet.pitch=Mathf.Clamp((.97f+.06f*(step%2)+.06f*((float)random.NextDouble()-.5f))/Mathf.Sqrt(mass),.76f,1.25f);
                feet.clip=Tread(walkerPose);
                feet.Play();
                stepAt=Time.time+.15f;
            }
            walker=walkerPose.Id;
            phase=step;
        }

        // Horn on horn. Far off it is seen first and heard after.
        void Blow(in FaunaContact animal,float square)
        {
            if(Time.time<blowAt+1) return;
            float metres=Mathf.Sqrt(square);
            if(metres>ClashReach || !firm.Any) return;
            blowAt=Time.time+metres/Hearing.SpeedOfSound;
            blow.transform.position=animal.Position+animal.Forward*animal.Scale;
            blow.clip=firm.Draw(random);
            blow.pitch=.52f+.12f*(float)random.NextDouble();
            blow.volume=game.Settings.nature*.5f*Mathf.Pow(1-metres/ClashReach,1.5f)*Mathf.Lerp(.1f,1,exposure)*Hearing.Level(game.weather.LocalAir.Density);
            crack.cutoffFrequency=Tone(blow.transform.position,false);
            blow.PlayDelayed(blowAt-Time.time);
        }

        // The ground under this animal, not under the listener.
        AudioClip Tread(in FaunaContact animal)
        {
            if(animal.Predator && pad.Any) return pad.Draw(random);
            var up=game.Rotation*animal.Normal;
            float height=game.Local.Position.y+(game.Rotation*animal.Position).y;
            var ground=Habitat.Sample(animal.East,animal.North,height,up);
            float snow=game.weather.Snow?.On(animal.East,animal.North,height,up,ground.Rock).depth ?? 0;
            var bank=Mathf.Max(Hearing.Snow(ground),snow)>.5f ? crust : ground.Clearance<.06f || ground.Moisture>.74f && ground.Soil>.3f ? wet :
                ground.Rock>.5f ? firm : soft;
            return bank.Any && (bank!=firm || random.NextDouble()<.75) ? bank.Draw(random) : hoof;
        }

        static void Silence(AudioSource source)
        {
            source.volume=0;
            source.Stop();
        }

        public void Stop()
        {
            // Weather owns the emitters and can unload before the player.
            if(voice) Silence(voice);
            if(feet) Silence(feet);
            if(blow) Silence(blow);
            if(bark) Silence(bark);
            blowAt=hartAt=barkAt=0;
            world=-1;
            walker=treadId=0;
            speaker=default;
            quietUntil=stepAt=scan=0;
            System.Array.Clear(recent,0,recent.Length);
        }

        public void Tick(float dt)
        {
            if(game.InOrbit || game.Route.Active || game.AtTitle || game.Lost || game.weather.Surroundings==null ||
                game.Settings.nature<=0 || game.Settings.volume<=0)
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
            // Inside a floating hull, or a camera below the surface.
            water=game.Exterior || game.Outside ? game.weather.Surroundings.Here.Submerged>0 : game.Afloat;
            candidate=default;
            tracked=treadTracked=false;
            if(game.Fauna!=null) Land(game.Fauna);
            if(game.Marine!=null && (selecting || speaker.species>=Marine)) Sea(game.Marine);

            if(feet.isPlaying)
            {
                float path=treadTracked ? Path(DistanceSquared(feet.transform.position),FootReach) : 0;
                if(path<=0) Silence(feet);
                else
                {
                    feet.volume=game.Settings.nature*game.sounds.Others*strideGain*path;
                    tread.cutoffFrequency=Tone(feet.transform.position,false);
                }
            }

            bool start=candidate.call!=Call.Quiet;
            if(start) speaker=candidate;
            else if(!voice.isPlaying) return;
            bool marine=speaker.species>=Marine;
            float transmission=start || tracked ? Path(speaker.distance,speaker.range,marine,speaker.depth) : 0;
            // Losing the path cuts the call off over a breath, not a sample.
            heard=start ? transmission : Mathf.MoveTowards(heard,transmission,dt*4);
            if(heard<=0)
            {
                Silence(voice);
                return;
            }
            voice.transform.position=speaker.position;
            // A piece of music silences the herd, but not an animal in fear.
            bool cry=speaker.call>=Call.Alarm;
            voice.volume=game.Settings.nature*heard*(cry?.86f:.58f*game.sounds.Others);
            filter.cutoffFrequency=Tone(speaker.position,marine);
            if(start)
            {
                float variation=(speaker.id%97)/96f;
                voice.minDistance=Mathf.Min(6,speaker.range*.16f);
                voice.maxDistance=speaker.range;
                voice.pitch=(.9f+.18f*variation)*(marine?1:pitch);
                voice.clip=banks[speaker.species][speaker.call].Draw(random);
                voice.Play();
                float duration=voice.clip.length/voice.pitch;
                if(speaker.species==FaunaKinds.Reedhart) hartAt=Time.time+CallGap;
                if(speaker.call==Call.Care) careAt=Time.time+25;
                if(speaker.call==Call.Graze) grazeAt=Time.time+20;
                quietUntil=Time.time+duration+(speaker.call>=Call.Alarm?2:3.5f);
                recent[next]=(speaker.id,speaker.species,speaker.call,quietUntil+5+variation*8);
                next=(next+1)%recent.Length;
            }
        }
    }
}

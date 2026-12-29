using UnityEngine;

namespace Heliopause
{
    // The wearer's own breath, valve and cloth, a hand's width from the ears. At rest
    // it is heard when the visor closes and then no more, except in space, where it is
    // all there is. Effort and thin air bring it back.
    // One call a frame with the state that also fogs the visor and lifts the
    // chest, so nothing here keeps a second clock:
    //     game.sounds.Suit.Breathe(volume,exhaleFlow,effort,visor,alarm);
    // volume is the fraction of this breath in the lungs, 0 to 1.
    // exhaleFlow is litres a second leaving the mouth, 0 while inhaling.
    // effort is 0 at rest and 1 at a full sprint.
    // visor is 1 behind closed glass and 0 with the helmet open or off.
    // alarm is 1 when the air has just changed and brings the breath closer.
    internal sealed class SuitVoice
    {
        // Peak flow of a resting and a sprinting breath, in litres a second.
        const float RestFlow=.33f, HardFlow=3.3f;
        const int Rest=0, Work=1, Hard=2, Strain=3;
        static readonly string[] Efforts={"Rest","Work","Hard","Strain"};
        readonly Expedition game;
        readonly VesselAudio owner;
        readonly Takes[] inhales=new Takes[4], exhales=new Takes[4];
        readonly Takes pantIn=new("Suit/PantIn",8), pantOut=new("Suit/PantOut",8);
        readonly Takes raggedIn=new("Suit/RaggedIn",38), raggedOut=new("Suit/RaggedOut",38);
        readonly Takes shudder=new("Suit/Shudder",10), teeth=new("Suit/Teeth",9);
        readonly Takes cough=new("Suit/Cough",8), gasp=new("Suit/LastGasp",3);
        readonly Takes cloth=new("Suit/Fabric",4);
        // Up: a catch lets go and the shell slides back. Down: it lands on the seal.
        readonly Takes catches=new("Ship/Release",3), slides=new("Flight/CellSlide",3), seals=new("Ship/LockerClose",3);
        // A breath in can start while the last one out is still in the hose.
        readonly AudioSource[] mouth=new AudioSource[2];
        readonly float[] trims=new float[2], levels=new float[2];
        readonly AudioSource valve, fabric, webbing, hinge, seal;
        float volume=-1, flow, effort, visor, alarm, hiss, sway, facing, fright, said, told;
        int active, frame=-2, breaths;
        bool inhaling, crouched, held, panting, bareVoice, chatter=true;
        float nextShiver, nextCough, bareGain;

        internal float Breath => Mathf.Max(Level(0),Level(1));
        internal float Regulator => valve.isPlaying ? valve.volume : 0;
        internal float Cloth => fabric.isPlaying ? fabric.volume : 0;
        internal AudioClip Current => mouth[active].clip;
        internal bool Inhaling => inhaling;
        float Level(int i) => mouth[i].isPlaying ? mouth[i].volume : 0;

        internal SuitVoice(Expedition game,VesselAudio owner)
        {
            this.game=game;
            this.owner=owner;
            for(int i=0;i<Efforts.Length;i++)
            {
                inhales[i]=new Takes("Suit/Inhale"+Efforts[i],3);
                exhales[i]=new Takes("Suit/Exhale"+Efforts[i],3);
            }
            var head=new GameObject("Suit audio").transform;
            head.SetParent(owner.transform,false);
            AudioSource Voice()
            {
                var source=owner.Own(head.gameObject.AddComponent<AudioSource>());
                source.playOnAwake=false;
                source.volume=0;
                // Inside the helmet no compartment can add a tail.
                source.bypassListenerEffects=true;
                source.bypassReverbZones=true;
                // Ahead of the rig and the hull in the mixer, so the suit never
                // waits for room under VesselAudio.Voices.
                source.priority=40;
                return source;
            }
            mouth[0]=Voice();
            mouth[1]=Voice();
            fabric=Voice();
            webbing=Voice();
            webbing.panStereo=.18f;
            hinge=Voice();
            seal=Voice();
            valve=Voice();
            valve.loop=true;
            valve.clip=Resources.Load<AudioClip>("Suit/Regulator");
        }

        // Beside the ears, so quiet is enough. It can happen many times an hour.
        internal void Latch(bool shut)
        {
            float cues=game.Settings.steps;
            if(cues<=0) return;
            void Play(AudioSource source,AudioClip clip,float gain,float pitch,float delay)
            {
                source.Stop();
                source.clip=clip;
                source.volume=gain*cues;
                source.pitch=pitch;
                if(clip && gain>0) source.PlayDelayed(delay);
            }
            // In a storm keep just the catch opening or the seal closing.
            float slide=1-(game.weather.StormSound?.OnFoot ?? 0);
            Play(hinge,(shut?slides:catches).Next(),shut?.30f*slide:.34f,shut?1.15f:1.1f,0);
            // The slide ends on the seal, or follows the catch.
            Play(seal,(shut?seals:slides).Next(),shut?.30f:.24f*slide,shut?1.28f:.92f,shut?.16f:.05f);
        }

        internal void Breathe(float volume,float exhaleFlow,float effort,float visor,float alarm=0)
        {
            if(!float.IsFinite(volume) || !float.IsFinite(exhaleFlow) || !float.IsFinite(effort) || !float.IsFinite(visor) || !float.IsFinite(alarm)) return;
            volume=Mathf.Clamp01(volume);
            // A crash goes on in the chest for half a minute.
            fright=Mathf.MoveTowards(fright,0,Time.deltaTime/30);
            this.effort=Mathf.Max(Mathf.Clamp01(effort),fright);
            if(visor>.9f && this.visor<=.9f) breaths=0;
            this.visor=Mathf.Clamp01(visor);
            // A hole in the hull goes to the chest. A door he opened himself does not.
            this.alarm=game.Outside ? 0 : Mathf.Clamp01(alarm);
            frame=Time.frameCount;
            if(!(Time.deltaTime>0)) return;
            float before=this.volume;
            this.volume=volume;
            // A room joins in once the glass is out of the way.
            foreach(var voice in mouth) voice.bypassListenerEffects=voice.bypassReverbZones=this.visor>.5f;
            if(before<0) return;
            float drawn=Mathf.Max(0,volume-before)/Time.deltaTime*Mathf.Lerp(.5f,2.1f,this.effort);
            bool filling=volume>before;
            // Follow the real turn of the breath. The still pause between an
            // exhalation and the next breath in starts nothing.
            if(filling!=inhaling && (filling || exhaleFlow>0))
            {
                inhaling=filling;
                Turn();
            }
            flow=filling?drawn:Mathf.Max(0,exhaleFlow);
        }

        internal void Fright() => fright=1;

        internal float Danger => Mathf.Max(Mathf.Max(Starved,fright),Mathf.Max(alarm,Mathf.Clamp01(game.Distress)));
        // Below about a tenth of the bottle the valve starts to starve.
        internal float Starved => game.OnSuit ? 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(4,13,game.Air)) : 0;

        // Behind the glass every breath is close. In the open nobody hears their
        // own until a hard run or a crash, and then only a few, at arm's length.
        float Near => Mathf.Lerp(Mathf.Max(.5f*fright,.16f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.66f,.95f,effort)),.7f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.2f,.6f,game.Distress))),1,visor);

        void Turn()
        {
            if(Near<=0) return;
            float short_=Starved;
            int set=short_>.35f?Strain:effort>.62f?Hard:effort>.24f?Work:Rest;
            var clip=(inhaling?inhales:exhales)[set].Next();
            if(!clip) return;
            if(effort>.58f || short_>.35f || alarm>.2f) breaths=0;
            else if(inhaling) breaths++;
            if(said==0 && told==0) return;
            // Fit the take to the time this breath will last at this rate.
            float share=inhaling?.4f:Mathf.Lerp(.5f,.6f,effort), breath=60/Mathf.Lerp(13,38,effort)*share;
            Speak(clip,Mathf.Clamp(clip.length/breath,.9f,1.12f),false);
            trims[active]=(inhaling?.8f:1)*Mathf.Lerp(.62f,1,Mathf.Max(effort,short_));
        }

        void Speak(AudioClip clip,float pitch,bool bare)
        {
            if(!clip) return;
            bareVoice=bare;
            active^=1;
            var voice=mouth[active];
            voice.bypassListenerEffects=voice.bypassReverbZones=bare || visor>.5f;
            voice.clip=clip;
            voice.pitch=pitch;
            voice.volume=levels[active]=0;
            voice.Play();
        }

        // Follow the same chest turns as the visible mist. A cough or a
        // shudder takes the place of an exhale so the pilot never doubles up.
        void Exposure(bool bare,float dt)
        {
            bool vacuum=game.Outfit==Outfit.None && game.Breathless && !(game.Outside && game.Waters.Head>0);
            bool thin=bare && game.Pant>0;
            bool cold=bare && !game.Breathless && game.Warmth<-.02f && game.Mist>0;
            if(!cold) { nextShiver=0; chatter=true; }
            if(!thin) nextCough=0;
            if(bare && vacuum && !held)
            {
                inhaling=true;
                Speak(gasp.Next(),1,true);
                bareGain=.68f;
            }
            held=vacuum;
            if(!bare || !(vacuum || thin || cold)) bareGain=0;
            if(thin || cold)
            {
                bool drawing=game.Visor.Lungs.Flow<=0;
                nextShiver-=dt;
                nextCough-=dt;
                if(thin && !panting || drawing!=inhaling)
                {
                    inhaling=drawing;
                    bool ragged=game.Grey>=.34f || game.Breath<.85f;
                    Takes take=null;
                    if(!drawing && thin && OceanWorld.World==OceanWorld.Ochre && nextCough<=0)
                    {
                        take=cough;
                        nextCough=8;
                        bareGain=.56f;
                    }
                    else if(!drawing && cold && nextShiver<=0)
                    {
                        take=thin && !chatter?shudder:teeth;
                        chatter=!chatter;
                        nextShiver=Mathf.Lerp(10,7,-game.Warmth);
                        bareGain=take==shudder?.48f:.36f;
                    }
                    else if(thin)
                    {
                        take=drawing?(ragged?raggedIn:pantIn):(ragged?raggedOut:pantOut);
                        bareGain=(drawing?.43f:.32f)*Mathf.Lerp(1,1.45f,game.Grey);
                    }
                    if(take!=null) Speak(take.Next(),1,true);
                }
            }
            panting=thin;
        }

        internal void Tick(float dt)
        {
            if(!(dt>0)) return;
            bool present=!game.Exterior && !game.Lost;
            bool bare=game.Outfit==Outfit.None;
            bool worn=!bare && present && Time.frameCount-frame<=1;
            if(bare) volume=-1;
            Exposure(bare && present,dt);
            var settings=game.Settings;
            // Four quiet breaths, each softer than the last. Space keeps half of them, and a
            // walk is no effort yet.
            bool adrift=game.InOrbit && game.Outside;
            said=effort>.58f || Starved>0 || alarm>.2f ? 1 : Mathf.Max(adrift ? .5f : 0,Mathf.Clamp01((5-breaths)/4f));
            told=Mathf.MoveTowards(told,said*Mathf.Lerp(owner.Others,1,Mathf.Max(Starved,Mathf.Max(fright,adrift ? 1 : 0))),dt/1.2f);
            float near=worn?Near*settings.breath*told:0;
            if(game.weather.StormSound is StormAudio storm)
                near*=Mathf.Lerp(1,Mathf.Clamp01(Danger*4),storm.OnFoot);
            float peak=Mathf.Lerp(RestFlow,HardFlow,effort*effort);
            float moving=Mathf.Clamp01(flow/peak);
            for(int i=0;i<2;i++)
            {
                float goal=i==active?near*trims[i]*Mathf.Lerp(.40f,.64f,Mathf.Max(alarm,Starved))*(.12f+.88f*Mathf.Sqrt(moving)):0;
                if(i==active && bareVoice) goal=bareGain*settings.breath;
                levels[i]=Mathf.Lerp(levels[i],goal,1-Mathf.Exp(-(i==active?16:9)*dt));
                mouth[i].volume=levels[i];
                if(levels[i]<.0006f && i!=active && mouth[i].isPlaying) mouth[i].Stop();
            }
            if(!worn && mouth[active].isPlaying && levels[active]<.0006f) mouth[active].Stop();

            // The demand valve is heard when a low bottle makes it labour, not before.
            float starved=Starved;
            float open=worn && inhaling?Mathf.Sqrt(moving):0;
            hiss=Mathf.Lerp(hiss,worn?Near*settings.breath*starved*(.028f+.15f*open):0,1-Mathf.Exp(-13*dt));
            if(hiss>.0008f)
            {
                valve.volume=hiss;
                valve.pitch=Mathf.Lerp(1,.86f,starved)+.05f*open;
                if(!valve.isPlaying && valve.clip) valve.Play();
            }
            else if(valve.isPlaying) valve.Stop();
            Fabric(dt);
        }

        // Cloth is heard when the wearer turns quickly and when the knees fold.
        void Fabric(float dt)
        {
            var feet=game.Feet;
            bool walking=game.Seat==Expedition.Station.Walking && !game.Exterior;
            float yaw=game.transform.eulerAngles.y;
            float turn=Mathf.Abs(Mathf.DeltaAngle(facing,yaw))/dt;
            facing=yaw;
            sway=Mathf.Lerp(sway,walking?Mathf.Clamp01((turn-120)/300):0,1-Mathf.Exp(-8*dt));
            float push=0;
            if(walking && feet.Crouched!=crouched) push=Mathf.Max(push,.9f);
            if(sway>.5f) push=Mathf.Max(push,.6f*sway);
            crouched=feet.Crouched;
            if(push<=0 || fabric.isPlaying) return;
            fabric.clip=cloth.Next();
            fabric.volume=.15f*push*game.Settings.steps;
            fabric.pitch=.95f+.1f*Mathf.Repeat(Time.time*3.7f,1);
            if(fabric.clip) fabric.Play();
        }

        // Match the four dry takes to -34 LUFS before the rung mix.
        // Keep the hand below the first boot and let go another 4 dB down.
        internal void Webbing(bool pull)
        {
            if(game.Halted || AudioListener.pause || game.Lost || game.Settings.steps<=0 || game.Settings.volume<=0) return;
            var clip=cloth.Next();
            if(!clip) return;
            float trim=clip.name switch { "Fabric1"=>.67f, "Fabric2"=>.41f, "Fabric3"=>.58f, _=>.39f };
            webbing.volume=trim*(pull?.23f:.145f)*game.Settings.steps;
            webbing.clip=clip;
            webbing.Play();
        }

        // A glove drawn once across the glass, right in front of the face.
        internal void Wipe()
        {
            if(game.Exterior || game.Settings.steps<=0) return;
            fabric.clip=cloth.Next();
            fabric.volume=.11f*game.Settings.steps;
            fabric.pitch=1.12f;
            if(fabric.clip) fabric.Play();
        }

        internal void Stop()
        {
            foreach(var voice in mouth) if(voice) voice.Stop();
            if(valve) valve.Stop();
            if(fabric) fabric.Stop();
            if(webbing) webbing.Stop();
            if(hinge) hinge.Stop();
            if(seal) seal.Stop();
            hiss=levels[0]=levels[1]=0;
            volume=-1;
            held=panting=bareVoice=false;
            bareGain=nextShiver=nextCough=0;
        }
    }
}

using UnityEngine;
using Room=Heliopause.ShipAir.Room;

namespace Heliopause
{
    // Reversing a hatch or valve replaces the previous motion. Each switch
    // click is its own transient and can ring out over the next one.
    [DisallowMultipleComponent, RequireComponent(typeof(Expedition))]
    public sealed class VesselAudio : MonoBehaviour
    {
        public AudioClip chair, bunk, panelOn, panelOff, relayOn, ignition, lift;
        public AudioClip hatchOpen, hatchClose, shower, warpStart, warpEnd, warpLoop;

        // What the hand did is answered at one loudness. The recordings themselves are
        // levelled: a fingertip at -34 LUFS, a hand at -30, a moving mass at -27.
        internal const float Answer=.7f;
        // The rig and the hull start nothing new at this many playing voices.
        // The suit counts here but is never refused. The mixer holds 32.
        internal const int Voices=24;
        internal readonly CrewVoices Nearby=new();
        readonly System.Collections.Generic.List<AudioSource> owned=new();
        internal int Playing {get;private set;}
        internal ShipAcoustics Rooms {get;private set;}
        internal DriveVoices Drive {get;private set;}
        internal SuitVoice Suit {get;private set;}
        Takes opens, closes, chairs, bunks, pressed, released, relays, lifts;
        Takes leafOpen, leafClose, lockerOpen, lockerClose, stow, clamp, locks, latches, thuds;
        readonly System.Collections.Generic.Dictionary<GroundBed.Kind,Takes> beds=new();
        AudioSource weight, crush, sedge, patLift, hinge, chuck, socket;
        AudioClip tripodOpen, tripodFold, tripodRod, tripodPlug, tripodRelease;
        Takes patLifts;
        AudioClip packHit;
        TripodVoices tripod;
        AudioClip sedgeLift, sedgeSet, sedgePress;
        AudioClip questDone, rampDown, rampUp, stairsOut, stairsIn, flushing;
        AudioSource stairs, handling, pack, bowl;
        float lastStair=1, flushed;
        int stairMotion;

        Expedition game;
        AudioSource fabric, relay, cruise, door, starter, takeoff, crossing, transit, water, music;
        AudioLowPassFilter ventWalls;
        AudioSource compressor, valve, vent, carriage, collision, thermal;
        AudioSource crank;
        AudioClip turnover;
        readonly System.Collections.Generic.Dictionary<Vehicle,TrikeAudio> vehicles=new();
        AudioSource brakeCall, gearCall, seatThud;
        AudioClip brakeLock, gearClick;
        AudioClip gearTurn, crash, scrape, shutdown, thermalVent;
        EngineSmoke smoke;
        LandingGear gear;
        FaunaVoices fauna;
        // All nearby Pocketbill flocks share one listener.
        internal float BillAlarmAt, BillHopAt;
        CellVoices cells;
        float lastExtension, hitAfter, lastHit, hitGain;
        int gearMotion,sternMotion;
        AudioSource stern;
        SternGate heardRamp;
        float lastStroke;
        Vector3 hitPoint;
        AudioClip compressorLoop, valveSeat;
        bool showering, warping, needsAir;
        float flow, field, crossed, compression, fizz, driveGain;
        MusicDirector director;

        // Moving parts of the hull are heard through the walls of a home. They
        // share a place of their own, or its filter would dull the suit as well.
        AudioLowPassFilter walls, driveFilter, washroom, machinery, entry, hold;

        AudioSource Voice(bool loop=false,GameObject on=null)
        {
            var source=(on ? on : gameObject).AddComponent<AudioSource>();
            source.playOnAwake=false;
            source.volume=0;
            source.loop=loop;
            return Own(source);
        }

        internal AudioSource Own(AudioSource source)
        {
            owned.Add(source);
            return source;
        }

        // Nearby mixes separately so crew cannot block starts on this ship.
        void Census()
        {
            Playing=0;
            for(int i=owned.Count-1;i>=0;i--)
                if(!owned[i]) owned.RemoveAt(i);
                else if(owned[i].isPlaying) Playing++;
        }

        void Awake()
        {
            game=GetComponent<Expedition>();
            GameObject Group(string name)
            {
                var child=new GameObject(name);
                child.transform.SetParent(transform,false);
                return child;
            }
            var hull=Group("Hull cues");
            var drive=Group("Drive cues");
            var wet=Group("Washroom cues");
            var bay=Group("Machinery cues");
            var hatch=Group("Entry cues");
            var ramp=Group("Ramp cues");
            fabric=Voice();
            relay=Voice();
            hum=Voice();
            stirring=Resources.Load<AudioClip>("Ship/WakeHum");
            quilt=Resources.Load<AudioClip>("Ship/WakeQuilt");
            rim=Resources.Load<AudioClip>("Ship/WakeHand");
            palm=new Takes("Suit/HoldPalm",3);
            steel=new Takes("Suit/HoldSteel",4);
            glass=new Takes("Suit/HoldGlass",3);
            pouch=new Takes("Suit/HoldCloth",3);
            cruise=Voice();
            brakeCall=Voice();
            gearCall=Voice();
            seatThud=Voice();
            brakeCall.priority=gearCall.priority=40;
            seatThud.priority=80;
            brakeCall.bypassListenerEffects=gearCall.bypassListenerEffects=true;
            brakeLock=Resources.Load<AudioClip>("Ship/RampLock1");
            gearClick=Resources.Load<AudioClip>("Flight/CellLatch1");
            for(int i=0;i<reserve.Length;i++)
            {
                reserve[i]=Voice();
                reserve[i].priority=40;
                reserve[i].bypassListenerEffects=true;
            }
            door=Voice(on:hatch);
            starter=Voice(on:drive);
            crank=Voice(on:drive);
            turnover=Resources.Load<AudioClip>("Flight/DriveCrank");
            takeoff=Voice(on:drive);
            crossing=Voice();
            transit=Voice(true);
            water=Voice(true,wet);
            music=Voice();
            // The score and the clicks under a fingertip have no room around them.
            music.bypassListenerEffects=relay.bypassListenerEffects=true;
            carriage=Voice(on:hull);
            collision=Voice(on:hull);
            gearTurn=Resources.Load<AudioClip>("Flight/GearUp");
            crash=Resources.Load<AudioClip>("Flight/Crash");
            scrape=Resources.Load<AudioClip>("Flight/Scrape");
            compressor=Voice(true,bay);
            valve=Voice();
            thermal=Voice(true,bay);
            ignition=Resources.Load<AudioClip>("Flight/SpoolUp") ?? ignition;
            shutdown=Resources.Load<AudioClip>("Flight/SpoolDown");
            thermalVent=Resources.Load<AudioClip>("Flight/ThermalVent");
            compressorLoop=Resources.Load<AudioClip>("Flight/Compressor");
            valveSeat=Resources.Load<AudioClip>("Flight/Sealed");
            stairs=Voice(on:hatch);
            stern=Voice(on:ramp);
            bowl=Voice(on:wet);
            washroom=wet.AddComponent<AudioLowPassFilter>();
            machinery=bay.AddComponent<AudioLowPassFilter>();
            entry=hatch.AddComponent<AudioLowPassFilter>();
            hold=ramp.AddComponent<AudioLowPassFilter>();
            // With a filter present, Unity tries to play a newly added source
            // before Voice can turn off playOnAwake. Install the filter last.
            walls=hull.AddComponent<AudioLowPassFilter>();
            walls.enabled=false;
            driveFilter=drive.AddComponent<AudioLowPassFilter>();
            driveFilter.enabled=false;
            handling=Voice();
            handling.volume=1;
            pack=Voice();
            pack.volume=1;
            pack.outputAudioMixerGroup=Workshop;
            // One stone against the pack lining. OrePack2 with a 900 Hz low pass and 2.39 gain.
            packHit=Resources.Load<AudioClip>("Suit/OreLanding");
            claw=Voice(on:Group("Claw grip"));
            claw.volume=1;
            claw.priority=pack.priority=handling.priority=40;
            glove=claw.gameObject.AddComponent<AudioLowPassFilter>();
            foreach(ToolMode mode in System.Enum.GetValues(typeof(ToolMode)))
                clawModes[(int)mode]=Resources.Load<AudioClip>("Suit/Claw"+mode);
            AudioSource TripodVoice(string name)
            {
                var source=Voice(false,Group(name));
                source.spatialBlend=1;
                source.dopplerLevel=0;
                source.minDistance=2;
                return source;
            }
            hinge=TripodVoice("Tripod hinge");
            chuck=TripodVoice("Tripod chuck");
            socket=TripodVoice("Tripod socket");
            tripodPlug=Resources.Load<AudioClip>("Outdoors/TripodPlug");
            tripodRelease=Resources.Load<AudioClip>("Outdoors/TripodRelease");
            tripodOpen=Resources.Load<AudioClip>("Outdoors/TripodOpen");
            tripodFold=Resources.Load<AudioClip>("Outdoors/TripodFold");
            tripodRod=Resources.Load<AudioClip>("Outdoors/TripodRod");
            tripod=new TripodVoices(game,this);
            patLift=Voice();
            patLifts=new Takes("Outdoors/PatLift",3);
            sedge=Voice();
            sedgeLift=Resources.Load<AudioClip>("Sedge/SedgeLift");
            sedgeSet=Resources.Load<AudioClip>("Sedge/SedgeSet");
            sedgePress=Resources.Load<AudioClip>("Sedge/SedgePress");
            opens=new Takes("Ship/HatchOpen",3,hatchOpen);
            closes=new Takes("Ship/HatchClose",3,hatchClose);
            chairs=new Takes("Ship/Chair",3,chair);
            bunks=new Takes("Ship/Bunk",3,bunk);
            pressed=new Takes("Ship/Panel",3,panelOn);
            released=new Takes("Ship/Release",3,panelOff);
            relays=new Takes("Ship/Relay",3,relayOn);
            lifts=new Takes("Ship/Lift",2,lift);
            leafOpen=new Takes("Ship/LeafOpen",3);
            leafClose=new Takes("Ship/LeafClose",3);
            lockerOpen=new Takes("Ship/LockerOpen",3);
            lockerClose=new Takes("Ship/LockerClose",3);
            stow=new Takes("Ship/CargoSet",3);
            clamp=new Takes("Ship/CargoLatch",3);
            pointLock=Resources.Load<AudioClip>("Ship/RigLock");
            pointRing=Resources.Load<AudioClip>("Ship/FurnaceBar");
            questDone=Resources.Load<AudioClip>("Ship/QuestDone");
            locks=new Takes("Ship/RampLock",3);
            latches=new Takes("Ship/GearLatch",3);
            thuds=new Takes("Ship/RampThud",3);
            rampDown=Resources.Load<AudioClip>("Ship/RampDown");
            rampUp=Resources.Load<AudioClip>("Ship/RampUp");
            stairsOut=Resources.Load<AudioClip>("Ship/StairsOut");
            stairsIn=Resources.Load<AudioClip>("Ship/StairsIn");
            flushing=Resources.Load<AudioClip>("Ship/Flush");
            Suit=new SuitVoice(game,this);
            if(game.engines) Own(game.engines).priority=55;
            door.priority=stairs.priority=stern.priority=starter.priority=crank.priority=takeoff.priority=55;

            // HullDamage places this mono source at the strongest active opening.
            // Switching openings must not produce a Doppler pitch sweep.
            vent=game.damage ? game.damage.vent : null;
            if(vent)
            {
                vent.volume=0;
                vent.spatialBlend=1;
                vent.dopplerLevel=0;
                vent.rolloffMode=AudioRolloffMode.Logarithmic;
                vent.minDistance=1.2f;
                vent.maxDistance=600;
                ventWalls=vent.gameObject.AddComponent<AudioLowPassFilter>();
                ventWalls.enabled=false;
            }
        }

        // The hit and both ground loops can peak together. Share one full-scale
        // gain before the cabin and listener controls, leaving a lone hit intact.
        float impactMix=1;
        internal float MixImpact(float ground)
        {
            float hit=collision && collision.isPlaying ? hitGain : 0;
            impactMix=1/Mathf.Max(1,hit+ground);
            return impactMix;
        }

        internal bool Listening => isActiveAndEnabled && !game.Halted && !AudioListener.pause && !game.Lost;

        void Cue(AudioSource voice,AudioClip clip,float pitch=1)
        {
            if(!Listening || !clip) return;
            voice.clip=clip;
            voice.pitch=pitch;
            voice.Play();
        }

        public void Chair(bool sitting) => Cue(fabric,chairs.Next(),sitting?1:1.08f);
        public void Bunk(bool resting) => Cue(fabric,bunks.Next(),resting?1:.93f);
        public void Panel(bool engaged,bool physical=false)
        {
            var clip=(!engaged ? released : physical && relayOn ? relays : pressed).Next();
            if(Listening && clip) relay.Strike(clip);
        }
        // A low double knock: no. It never sounds like switching something off.
        public void Refused()
        {
            // One no for one press, also when a line of text and the glass both say it.
            if(!Listening || !panelOff || Time.time<spoken) return;
            spoken=Time.time+.5f;
            refusal ??= Voice();
            refusal.bypassListenerEffects=true;
            again=Time.time+.09f;
            Cue(refusal,panelOff,.80f);
        }
        AudioSource refusal;
        float again, spoken;
        // Private meter notice, audible even in vacuum. Cases sharing a lead can
        // cross together. Play one pattern, letting critical replace low.
        readonly AudioSource[] reserve=new AudioSource[3];
        double reserveUntil;
        bool reserveCritical;

        internal void ReserveWarning(bool critical)
        {
            if(!Listening || game.AtTitle || game.Settings.warnings<=0) return;
            double now=AudioSettings.dspTime;
            if(now<reserveUntil && (!critical || reserveCritical)) return;
            reserveCritical=critical;
            reserveUntil=now+(critical?1.5:.4);
            for(int i=0;i<(critical?3:2);i++)
            {
                var voice=reserve[i];
                voice.Stop();
                voice.clip=critical?lockerClose.Next():pressed.Next();
                if(!voice.clip) continue;
                voice.volume=game.Settings.warnings;
                if(i==0) voice.Play();
                else voice.PlayScheduled(now+i*(critical?.48:.17));
            }
        }

        bool SwiftHelm => game.Hull==ShipType.Swift && game.Seat==Expedition.Station.Helm;

        // The double lock asks for braking. Leave the same instruction to
        // the spoken terrain call when it already has the pilot's attention.
        internal void BrakeWarning()
        {
            if(!SwiftHelm || game.Warning?.Calling==true || game.Settings.warnings<=0) return;
            brakeCall.volume=.62f*game.Settings.warnings;
            Cue(brakeCall,brakeLock,1.25f);
        }

        // A higher snap for legs still up. Cruise can end on this same frame.
        internal void GearWarning()
        {
            if(!SwiftHelm) { Cue(cruise,panelOff,.70f); return; }
            if(game.Settings.warnings<=0) return;
            gearCall.volume=.75f*game.Settings.warnings;
            Cue(gearCall,gearClick);
        }

        // The seat carries the low thud directly. The surface still sounds
        // at the shoe. Keep a soft landing above the storm through the hull.
        internal bool SeatContact(AudioClip clip,float force)
        {
            if(!SwiftHelm || game.Exterior) return false;
            seatThud.volume=game.Settings.cabin*Mathf.Lerp(.26f,.4f,force);
            Cue(seatThud,clip,.85f);
            return true;
        }

        // One dry click says that cruise has been accepted, a lower one that it ended.
        public void Cruise(bool set) => Cue(cruise,panelOff,set?1.08f:.88f);
        // The public clip is always the take in use.
        public void Hatch(bool opening)
        {
            if(opening) hatchOpen=opens.Next();
            else hatchClose=closes.Next();
            Cue(door,opening?hatchOpen:hatchClose);
        }
        public void Lift() => Cue(takeoff,lift=lifts.Next());

        internal AudioClip Leaf(bool opening) => (opening?leafOpen:leafClose).Next();

        AudioSource claw;
        AudioLowPassFilter glove;
        readonly AudioClip[] clawModes=new AudioClip[System.Enum.GetNames(typeof(ToolMode)).Length];

        internal void ToolLatch(ToolMode mode) => GripSound(clawModes[(int)mode]);
        internal void LampClick(bool on) => GripSound((on?relays:released).Next());

        // A switch in the hand is audible outside the cabin too.
        void GripSound(AudioClip clip,float gain=1)
        {
            if(!Listening || !clip) return;
            claw.Strike(clip,gain*Answer*game.Settings.steps*Hearing.Glove(game,glove));
        }

        Takes palm, steel, glass, pouch;
        float grasped;
        int grasps;

        // The same hand every time, and over it what the tool is made of.
        // Changing back and forth sinks by 3 dB and comes back after a pause.
        internal void Grasp(Inventory.Tool tool)
        {
            float gain=Handled();
            GripSound(palm.Next(),gain);
            GripSound((tool==Inventory.Tool.Lamp?glass:steel).Next(),.8f*gain);
        }

        // A tool slides back to the belt and leaves the hand empty.
        internal void Pouch() => GripSound(pouch.Next(),.5f*Handled());

        float Handled()
        {
            grasps=Time.unscaledTime-grasped<1.2f ? Mathf.Min(6,grasps+1) : 0;
            grasped=Time.unscaledTime;
            return Mathf.Pow(10,-.025f*grasps);
        }

        // Getting out of the bunk: the quilt, a palm on the rim, both soles.
        // Clothes brushing the quilt lead the first sit-up, about 7 dB above the palm.
        internal void Quilt() => Handle(quilt,.8f);
        internal void Rim() => Handle(rim,.45f);
        internal void Sole(bool second) => Handle((soles??=new Takes("Footsteps/Cabin",4)).Next(),second?.3f:.5f);
        AudioClip quilt, rim;
        Takes soles;

        // What the sleeper hears of Swift first. News for a few seconds, then
        // silence again, so the recording runs once and is never looped.
        internal void Stir()
        {
            hum.volume=0;
            if(game.Power.Live) Cue(hum,stirring);
        }
        AudioSource hum;
        AudioClip stirring;

        // Drawers, lockers and cargo are wood and steel, not a relay.
        internal void Locker(bool opening) => Handle((opening?lockerOpen:lockerClose).Next());
        internal void Partition(bool opening) => Handle(Leaf(opening));
        // Cloth that runs over its roll. Quiet, because it is pulled often.
        internal void Blind() => Handle((cloths??=new Takes("Suit/Fabric",4)).Next(),.45f*Answer);
        Takes cloths;
        // A glove or a knee in loose earth.
        internal void Scrape(float gain) => Handle((scrapes??=new Takes("Footsteps/ScuffLoose",3)).Next(),gain);
        Takes scrapes;
        float packContact=-1;
        internal float GripLevel => Mathf.Lerp(.5f,1,Mathf.InverseLerp(.1f,.3f,Time.unscaledTime-packContact));

        internal void OreLanded()
        {
            if(!Listening || !packHit) return;
            packContact=Time.unscaledTime;
            pack.Strike(packHit,.43f*game.Settings.steps*Others);
        }
        // Suppressed receipts still belong to the run. Only a break in earning
        // brings back the first tick's full level.
        internal struct ExperienceRun
        {
            float next, last, gain;

            internal float Tick(float now,bool level)
            {
                if(now-last>=9) gain=0;
                last=now;
                if(!level && now<next) return 0;
                next=now+3;
                if(level) return 0;
                gain=gain==0 ? .22f : gain*.66f;
                return gain;
            }
        }

        ExperienceRun awards;
        AudioClip pointLock,pointRing;
        int pointFrame=-1;
        float pendingTick;

        internal void ExperienceEarned(bool gainedLevel)
        {
            if(!Listening || game.AtTitle) return;
            float tick=awards.Tick(Time.unscaledTime,gainedLevel);
            if(!gainedLevel)
            {
                // Let a quest earned by this same piece of ore take priority.
                if(tick>0) pendingTick=tick;
                return;
            }
            pendingTick=0;
            if(pointFrame==Time.frameCount) return;
            pointFrame=Time.frameCount;
            // One latch with a short steel tail. Personal feedback stays dry
            // even in vacuum, independent of the pressure outside the suit.
            float gain=game.Settings.steps*Feedback;
            if(pointLock) handling.Strike(pointLock,.27f*gain);
            if(pointRing) handling.Strike(pointRing,.11f*gain);
        }

        internal void QuestTap()
        {
            pendingTick=0;
            if(pointFrame!=Time.frameCount) Handle(questDone,.32f*Answer);
        }
        internal void Cargo(bool secured) => Handle((secured?clamp:stow).Next());

        internal void TripodHinge(Pose site,bool opening) =>
            TripodHand(hinge,opening?tripodOpen:tripodFold,site,Vector3.up*GroundKit.Hinge);

        internal void SeatRod(Pose site,float headHeight) =>
            TripodHand(chuck,tripodRod,site,Vector3.up*(headHeight-GroundKit.ChuckEnd));

        internal void TripodPlug(Pose site,bool connected) =>
            TripodHand(socket,connected?tripodPlug:tripodRelease,site,GroundKit.Socket.At);

        GroundPump lastKit;
        Vector3 lastLead;

        // The field pump shares the shelter cable's ship socket. Listen for
        // the connection itself, even without power. A first snapshot is quiet.
        void PumpCable()
        {
            ref var kit=ref game.Drill.Portable;
            if(kit.Set && lastKit.Set && kit.Plugged!=lastKit.Plugged &&
                kit.Site.Same(lastKit.Site) && kit.Site.Locate(game,out var pose))
            {
                // Crew clears the lead when it reports a disconnect.
                var tip=pose.position+pose.rotation*(kit.Plugged?game.Drill.Lead:lastLead);
                game.Home?.CableSound(kit.Plugged?CableAsk.Connect:CableAsk.Take,tip);
            }
            lastKit=kit;
            lastLead=game.Drill.Lead;
        }

        void TripodHand(AudioSource source,AudioClip clip,Pose site,Vector3 offset)
        {
            if(!Listening || game.AtTitle) return;
            float gain=Answer*game.Settings.steps*Hearing.Level(game.weather.LocalAir.Density);
            if(gain<=0) return;
            source.transform.position=site.position+site.rotation*offset;
            source.volume=gain;
            Cue(source,clip);
        }

        void OnEnable() => GroundBore.Cut+=tripod.Cut;

        internal void PatLift(DungPat pat)
        {
            if(!Listening || !game.Outside || OceanWorld.World!=0) return;
            double north=LifeLand.Nearest(pat.north,game.SurfaceAngle*OceanWorld.Radius);
            if(!OceanWorld.TryFloor(pat.east,north,out float y)) return;
            var site=new Perch { World=0, East=pat.east, North=north, Level=y, Pose=Quaternion.identity };
            if(site.Locate(game,out var pose)) GroundTouch(patLift,pose.position,patLifts.Next());
        }

        internal void Sedge(Vector3 point,int carrier) =>
            GroundTouch(sedge,point,carrier>=0?sedgeLift:carrier==-1?sedgeSet:sedgePress);

        void GroundTouch(AudioSource voice,Vector3 point,AudioClip clip)
        {
            if(!Listening) return;
            float distance=Vector3.Distance(point,game.eyes.transform.position);
            float gain=Answer*game.Settings.steps*Hearing.Level(Squall.DensityAt(game.Altitude))*
                Mathf.InverseLerp(12,2,distance);
            if(gain<=0) return;
            voice.volume=gain;
            SetBearing(voice,point);
            Cue(voice,clip);
        }

        void Handle(AudioClip clip,float gain=Answer)
        {
            if(!Listening || !clip) return;
            float cabin=game.Exterior || game.Outside ? Mathf.Sqrt(Mathf.Clamp01(Squall.DensityAt(game.Altitude))) :
                Mathf.Sqrt(Mathf.Clamp01(game.damage.Pressure/101.3f));
            // The glove is on it, so some of the knock comes up the arm.
            handling.Strike(clip,gain*game.Settings.steps*Mathf.Lerp(.16f,1,cabin));
        }

        // Several legs and the keel can strike within one physics step. Let
        // a more severe hit take over, without stacking the same transient.
        public void Collision(Vector3 point,float speed,bool gear)
        {
            if(!Listening || !float.IsFinite(speed) || speed<=2) return;
            // Gear contacts reach here only when a mount tears free. Give the
            // break a full crash even just above the shear threshold.
            float severity=gear ? 1 : Mathf.InverseLerp(2,24,speed);
            if(Time.time<hitAfter && severity<=lastHit+.24f) return;
            // A hit is a hit. Only what slides along the ground scrapes.
            bool sliding=!gear && speed<=5 && game.PilotSpeed>3;
            game.Hands.Bump(speed,sliding);
            var clip=sliding ? scrape : crash;
            if(!clip) return;
            hitAfter=Time.time+Mathf.Clamp(clip.length*.45f,.36f,1.4f);
            hitPoint=point;
            lastHit=severity;
            hitGain=Mathf.Lerp(sliding?.29f:.16f,1,Mathf.Sqrt(severity));
            Cue(collision,clip,(gear?1.12f:1.01f)-.18f*severity);
            if(severity>.4f) Suit.Fright();
        }

        // The soil shears along the skin and she jumps a little. It scrapes and is no hit:
        // nothing in the game is as loud as a crash.
        internal void Heave(Vector3 point,float hard)
        {
            if(!Listening || !scrape || Time.time<hitAfter) return;
            hitAfter=Time.time+.36f;
            hitPoint=point;
            lastHit=0;
            hitGain=.5f*hard;
            Cue(collision,scrape,1.01f-.18f*hard);
        }

        void Undercarriage(float gain)
        {
            if(!gear)
            {
                gear=game.damage.skin.GetComponent<LandingGear>();
                if(!gear) return;
                lastExtension=gear.Extension;
            }
            float now=gear.Extension;
            int direction=now>lastExtension?1:now<lastExtension?-1:0;
            lastExtension=now;
            if(direction!=0 && direction!=gearMotion && game.damage.LegsIntact>0)
                Cue(carriage,gearTurn,direction>0?.92f:1);
            // The locks drop home at the end of a stroke, a separate event
            // from the motor and never quite the same twice.
            if(gearMotion!=0 && direction==0 && (now==0 || now==1) && game.damage.LegsIntact>0)
                carriage.Strike(latches.Next(),.45f); // Keep the lock 3 to 5 dB above the motor at the helm.
            if(direction!=0 || now==0 || now==1) gearMotion=direction;
            if(!carriage.clip) return;
            // With the ship on them the rams groan along at half their pace.
            if(direction!=0 && game.Jacking)
            {
                float heavy=game.Local.Jacked ? .52f : .85f;
                carriage.pitch=Mathf.MoveTowards(carriage.pitch,heavy,Time.deltaTime);
                if(!carriage.isPlaying && Listening) { carriage.Play(); carriage.time=.25f*carriage.clip.length; }
            }
            var centre=Vector3.zero;
            for(int i=0;i<LandingGear.Feet.Length;i++)
                if(game.damage.LegIntact(i)) centre+=LandingGear.Feet[i];
            centre/=Mathf.Max(1,game.damage.LegsIntact);
            carriage.volume=Answer*gain;
            Pan(carriage,centre);
        }

        // The shoes meet the ground at this closing speed.
        internal void Touchdown(float speed)
        {
            if(Listening && float.IsFinite(speed)) Rooms?.Touchdown(Mathf.Max(0,speed),thuds);
        }

        // What a boot or a shoe stirs up on this ground.
        internal static string Surface(GroundBed.Kind kind) => kind switch
        {
            GroundBed.Kind.Snow=>"Snow", GroundBed.Kind.Grass=>"Grass", GroundBed.Kind.Mud=>"Mud",
            GroundBed.Kind.Rock or GroundBed.Kind.Scree=>"Rock", GroundBed.Kind.Gravel=>"Gravel", _=>"Soil"
        };

        // A ramp has come to rest on its toe. The same low weight is under every
        // one, and the ground adds its own voice, a boot's slowed to a ton.
        internal void Thud(Vector3 point,in GroundBed bed,float strength)
        {
            if(!Listening) return;
            bool outside=game.Exterior || game.Outside;
            float air=outside ? Mathf.Sqrt(Mathf.Clamp01(Squall.DensityAt(game.Altitude))) : .7f*ThroughDoors(game,Room.Cargo);
            float gain=game.Settings.cabin*air;
            weight??=Voice();
            crush??=Voice();
            if(!beds.TryGetValue(bed.Surface,out var takes)) beds[bed.Surface]=takes=new Takes("Footsteps/"+Surface(bed.Surface),4);
            // Stone rings back. Mud and snow swallow most of it.
            float firm=Mathf.InverseLerp(.012f,0,bed.Bear);
            Cue(weight,thuds.Next(),Mathf.Lerp(.88f,1.08f,firm));
            weight.volume=(.26f+.16f*strength)*gain;
            Pan(weight,point);
            Cue(crush,takes.Next(),Mathf.Lerp(.46f,.60f,firm));
            crush.volume=(.20f+.16f*strength)*gain;
            Pan(crush,point);
        }

        void Stern(float gain)
        {
            // Follow the actuator, including reversals and stops. Boarding a
            // different ship should never replay its opening or closing cue.
            var ramp=game.ObservedRamp;
            if(heardRamp!=ramp)
            {
                stern.Stop();
                heardRamp=ramp;
                lastStroke=ramp?.Progress??0;
                sternMotion=0;
            }
            if(ramp==null) return;
            int direction=ramp.Progress.CompareTo(lastStroke);
            lastStroke=ramp.Progress;
            if(direction!=0 && direction!=sternMotion)
            {
                Cue(stern,direction>0?rampDown:rampUp);
                // A reversed ramp picks up partway through the other stroke.
                if(stern.clip) stern.time=(stern.clip.length-.1f)*(direction>0?ramp.Progress:1-ramp.Progress);
                sternMotion=direction;
            }
            if(sternMotion!=0 && (ramp.Safe || ramp.Open))
            {
                Cue(stern,locks.Next(),ramp.Safe?.92f:1.08f);
                sternMotion=0;
            }
            if(!stern.clip) return;
            stern.volume=Answer*gain*RoomGain(Room.Cargo,hold);
            Pan(stern,ramp.Sill);
        }

        // The folding stair beside the hatch, heard from either side of it.
        void Stair(float gain)
        {
            float now=game.steps.Deployment;
            int direction=now>lastStair?1:now<lastStair?-1:0;
            lastStair=now;
            // A ladder runs out in a third of the time, and its latches fall in at the end.
            bool rungs=game.steps.Laddered;
            if(direction!=0 && direction!=stairMotion) Cue(stairs,direction>0?stairsOut:stairsIn,rungs?1.7f:1);
            else if(rungs && direction==0 && stairMotion!=0 && now is 0 or 1) Cue(stairs,locks.Next(),now==1?1.22f:1.06f);
            stairMotion=direction;
            if(!stairs.isPlaying) return;
            bool outside=game.Exterior || game.Outside;
            stairs.volume=Answer*gain*(outside?1:.5f)*RoomGain(game.ObservedHull.Air.Entry,entry);
            Pan(stairs,game.seal.transform.position+Vector3.down*.9f);
        }

        void Plumbing(float gain)
        {
            // The vacuum valve opens once for a flush and slams shut on its own.
            float now=game.systems.FlushProgress;
            if(now>0 && flushed==0) Cue(bowl,flushing);
            flushed=now;
            if(!bowl.isPlaying) return;
            bowl.volume=.33f*gain*RoomGain(Room.WetRoom,washroom);
            Pan(bowl,game.Model && game.Model.Rig?.Plan.Washroom is { } room ? room.seat : game.Hull.Plan!=null ? game.Hull.Deck.LoungeFore+Vector3.up*.55f : new(-3,.45f,-4.8f));
        }

        // These voices are panned by hand, so their transform is no use to
        // anyone who asks where a sound comes from.
        readonly System.Collections.Generic.Dictionary<AudioSource,Vector3> sites=new();
        internal bool Site(AudioSource voice,out Vector3 at) => sites.TryGetValue(voice,out at);
        internal bool Scoring(AudioSource voice) => voice==music;

        float Range(Vector3 point) => 1/Mathf.Max(1,Vector3.Distance(point,game.eyes.transform.position)*.11f);

        void SetBearing(AudioSource voice,Vector3 point)
        {
            sites[voice]=point;
            var eye=game.eyes.transform;
            var delta=point-eye.position;
            voice.panStereo=.66f*Vector3.Dot(eye.right,delta.normalized);
        }

        void Pan(AudioSource voice,Vector3 point)
        {
            SetBearing(voice,point);
            voice.volume*=Range(point);
        }

        // Each door separates two sets of rooms. Only doors between the
        // source and listener affect this sound, even during a reversal.
        public static float Bulkheads(ShipAir.Layout layout,Room source,Room listener,float forward,float aft,float wet)
        {
            const float shut=.089125f; // 21 dB, like a closed door in a home.
            static bool Stern(Room room) => room is Room.Engineering or Room.Cargo;
            float gain=1;
            // Cross the washroom door first, then trace from its adjoining room.
            if((source==Room.WetRoom)!=(listener==Room.WetRoom))
            {
                foreach(var door in layout.Doors)
                {
                    if(door.Control!=ShipAir.Control.WetRoom || door.B is not Room adjoining) continue;
                    gain*=Mathf.Lerp(shut,1,wet);
                    if(source==Room.WetRoom) source=adjoining;
                    else listener=adjoining;
                    break;
                }
            }
            if(Stern(source)!=Stern(listener)) gain*=Mathf.Lerp(shut,1,forward);
            if((source==Room.Cargo)!=(listener==Room.Cargo)) gain*=Mathf.Lerp(shut,1,aft);
            return gain;
        }

        internal static float ThroughDoors(Expedition game,Room source) =>
            Bulkheads(game.ObservedHull.Air,source,game.AirRoom,game.Bay?.Door.Aperture??0,
                game.Bay?.CargoDoor?.Aperture??0,game.joinery?.WetAperture??0);

        // The leaves already ease in and out. Keep the filter running through
        // the whole stroke so opening a door never switches an effect mid-take.
        float RoomGain(Room source,AudioLowPassFilter filter)
        {
            if(game.Exterior || game.Outside)
            {
                filter.cutoffFrequency=game.Passage.Cutoff;
                return 1;
            }
            float gain=ThroughDoors(game,source);
            filter.cutoffFrequency=ShipAcoustics.Cutoff(gain);
            return gain;
        }

        static Vector3 Machinery(Transform stations) =>
            stations ? stations.TransformPoint(EngineSmoke.Bay) : Engineering.Pivot;

        internal float ToMachinery => Vector3.Distance(game.eyes.transform.position,Machinery(game.Bay?.Stations));

        // MixEngine runs for both the pilot and visiting crew. Share the
        // same acoustic path with the ignition and lift voices.
        internal float DriveTransmission(out float cutoff)
        {
            bool outside=game.Exterior || game.Outside;
            float metres=Vector3.Distance(game.eyes.transform.position,Machinery(game.Bay?.Stations));
            float path=outside?1:ThroughDoors(game,Room.Engineering);
            driveGain=EngineFeedback.Drive(metres,Squall.DensityAt(game.Altitude),
                game.damage.Pressure/101.3f,path,outside,out cutoff,game.Exterior);
            var home=game.Passage;
            driveGain*=home.Gain;
            cutoff=Mathf.Min(cutoff,home.Cutoff);
            // The loop has its own filter. Keep the start and lift transients
            // on a separate bus so the landing gear and alarms stay clear.
            bool swift=Hearing.InsideSwift(game);
            float open=swift ? DriveOpening : 1;
            driveFilter.enabled=swift || home.Gain<.999f;
            driveFilter.cutoffFrequency=Mathf.Min(home.Cutoff,swift ? Mathf.Lerp(490,12000,open) : home.Cutoff);
            float transmission=driveGain;
            if(swift) driveGain*=Mathf.Lerp(.32f,1,open);
            return transmission;
        }

        internal float DriveOpening => game.InOrbit ? 0 :
            StormAudio.Aperture(game)*Hearing.Level(Squall.DensityAt(game.Altitude));

        public void Ignition(bool on)
        {
            // The starter contactor closes at the press, before meaningful
            // turbine speed is available to drive the running loop.
            DriveTransmission(out _);
            StarterGain(game.Settings.engine);
            if(on)
            {
                Cue(crank,turnover);
                Cue(starter,ignition);
            }
            else
            {
                crank.Stop();
                starter.Stop();
                takeoff.Stop();
                if(game.Power.Live) Cue(starter,shutdown);
            }
        }

        void StarterGain(float engine)
        {
            engine*=Yield;
            starter.volume=.64f*engine*driveGain;
            float path=game.Exterior || game.Outside?driveGain:Mathf.Sqrt(driveGain);
            crank.volume=.76f*engine*path;
        }

        public void Shower(bool running) => showering=running && shower && Listening;

        public void Warp(bool departing)
        {
            warping=departing && warpLoop && Listening;
            crossed=0;
            if(!Listening) return;
            crossing.clip=departing?warpStart:warpEnd;
            crossing.pitch=1;
            if(!crossing.clip) return;
            // All other sound is drawn away first and there is a moment of nothing. On
            // a turn to the course that has happened by now.
            crossing.PlayDelayed(departing ? .25f+.8f*Others : 0);
        }

        // What the score leaves of everything that is neither an answer nor a warning.
        internal float Others => director?.Others ?? 1;
        // An answer to the pilot's hand keeps half its level under music. Only the first
        // note of orbit has true silence before it.
        internal float Feedback => director is {Handoff:true} ? Others : Mathf.Max(.5f,Others);
        // The ship may burn on under a piece, twelve decibels down.
        internal float Tone => director==null ? 1 : director.Drawn ? Others : Mathf.Max(.25f,Others);
        // What a terrain call leaves of the drives, the weather, the hull and the ground
        // under it. Six decibels, so the voice is understood without being louder. Down
        // before its first word is over, back so slowly that nobody hears it return.
        // His own hand, the suit and a crash are not asked.
        internal float Yield {get; private set;}=1;
        void GiveWay(float dt)
        {
            bool calling=game.Warning?.Calling==true;
            Yield=Mathf.MoveTowards(Yield,calling ? .5f : 1,dt/(calling ? .25f : 3));
        }
        internal void Freed() => director?.Ask(MusicDirector.Mood.Freed);
        internal void Rested()
        {
            director?.Rested();
            Rooms?.Rested();
        }

        // The first boot on a world. True once for each of them.
        internal bool Landfall()
        {
            int bit=1<<OceanWorld.World;
            if((game.Walked&bit)!=0) return false;
            game.Walked|=bit;
            if(OceanWorld.HasAir(OceanWorld.World)) director?.Ask(MusicDirector.Mood.Landfall);
            return true;
        }

        // Cabin pressure can equalize long before the air is breathable.
        // A stopped fan, lost power or another breach interrupts the cycle
        // without confirming a seal. Reopening the hatch cancels the valve.
        public void CabinCycle(bool pumping,bool breathable)
        {
            if(!Listening) return;
            bool restored=needsAir && breathable && pumping;
            needsAir=!breathable;
            if((!pumping || needsAir) && valve.clip)
            {
                valve.Stop();
                valve.clip=null;
            }
            // Ease the loop out under the valve's 50 ms mechanical take-up.
            bool charging=pumping && needsAir;
            if(compressorLoop && (charging || compression>0))
            {
                Loop(compressor,compressorLoop,charging,ref compression,20,CompressorGain());
                Pan(compressor,Machinery(game.Bay?.Stations)+new Vector3(-1.2f,-.5f,1.9f));
            }
            if(restored && !game.Outside && !game.Exterior)
            {
                valve.volume=Answer*game.Settings.cabin;
                Cue(valve,valveSeat ? valveSeat : relayOn);
            }
        }

        float CompressorGain()
        {
            if(game.Exterior || game.Outside) return 0;
            // The set stands in engineering. Its floor mounts reach every room.
            return EngineFeedback.Compressor(game.damage.Pressure/101.3f)*game.Settings.cabin*
                Mathf.Lerp(.6f,1,RoomGain(Room.Engineering,machinery));
        }

        static void Loop(AudioSource source,AudioClip clip,bool active,ref float amount,float rate,float gain)
        {
            if(!active && amount==0) return;
            if(active && !source.clip)
            {
                source.clip=clip;
                source.Play();
            }
            amount=Mathf.MoveTowards(amount,active?1:0,rate*Time.deltaTime);
            source.volume=gain*amount;
            if(amount==0)
            {
                source.Stop();
                source.clip=null;
            }
        }

        // Building these voices reads more than a hundred recordings. Do it
        // one group a frame behind the title, not in the first frame aboard.
        internal const int Groups=4;
        internal int Built => (Rooms!=null?1:0)+(Drive!=null?1:0)+(cells!=null?1:0)+(fauna!=null?1:0);
        internal bool Prepared => fauna!=null;
        void Prepare()
        {
            if(Built==Groups) return;
            double start=Time.realtimeSinceStartupAsDouble;
            string group;
            if(Rooms==null) { group="rooms"; Rooms=new ShipAcoustics(game,this); }
            else if(Drive==null) { group="drive"; Drive=new DriveVoices(game,this); }
            else if(cells==null) { group="cells"; cells=new CellVoices(game,this); }
            else { group="fauna"; fauna=new FaunaVoices(game); }
            double ms=(Time.realtimeSinceStartupAsDouble-start)*1000;
            Debug.Log(System.FormattableString.Invariant($"Audio prepare {group} at {start:F3} s took {ms:F2} ms"));
        }

        void LateUpdate()
        {
            if(pendingTick>0)
            {
                if(Listening && !game.AtTitle && pressed.Next() is {} tap)
                    handling.Strike(tap,pendingTick*game.Settings.steps*Feedback);
                pendingTick=0;
            }
            if(game.AtTitle) Prepare();
            if(game.AtTitle || game.Halted || AudioListener.pause)
            {
                lastKit=default;
                Rooms?.StopRig();
                tripod.Stop();
            }
            if(game.Halted || AudioListener.pause) return;
            Nearby.Mix(game);
            Census();
            if(game.Lost)
            {
                enabled=false;
                return;
            }
            GiveWay(Time.deltaTime);
            game.weather.StormSound?.Walk(game,Suit.Danger,Time.deltaTime);
            var settings=game.Settings;
            bool outside=game.Exterior || game.Outside;
            var home=game.Passage;
            walls.enabled=home.Gain<.999f;
            walls.cutoffFrequency=home.Cutoff;
            float air=outside?Mathf.Sqrt(Mathf.Clamp01(Squall.DensityAt(game.Altitude)))*home.Gain:0;
            float cabin=outside?0:Mathf.Sqrt(Mathf.Clamp01(game.damage.Pressure/101.3f));
            float drive=settings.engine*driveGain*Yield;
            // The warp field envelops the ship, independent of the turbine.
            float warp=settings.engine*(outside?air:Mathf.Lerp(.38f,1,cabin));
            float structure=settings.cabin*(outside?air:Mathf.Lerp(.35f,1,cabin));
            Undercarriage(structure*Yield);
            Stern(structure*Yield);
            Stair(structure*Yield);
            Plumbing(outside?0:settings.cabin*cabin);
            var core=game.Power.Reactor;
            var stations=game.Bay?.Stations;
            var bay=Machinery(stations);
            if(core!=null && game.Interior!=null)
            {
                float metres=ToMachinery;
                float load=DriveVibration.Strength(game.PilotSpeed,core.Heat,game.EngineSpool);
                float shake=load*DriveVibration.Attenuation(metres,!outside);
                game.Interior.Vibrate(shake,Time.time);
            }
            float heat=core!=null ? EngineFeedback.Smoke(core.Cooling,core.Heat) : 0;
            if(heat>0 && stations) smoke??=new EngineSmoke(game.Interior.Root,stations);
            smoke?.Tick(heat);
            if(thermalVent && (heat>0 || fizz>0))
            {
                float metres=Vector3.Distance(game.eyes.transform.position,bay);
                // A warning, so it says nothing while the core only runs warm.
                float gain=EngineFeedback.Fizzle(Mathf.InverseLerp(.5f,1,heat),metres,!outside,game.damage.Pressure/101.3f);
                Loop(thermal,thermalVent,gain>0,ref fizz,5,settings.engine*Yield*gain*RoomGain(Room.Engineering,machinery));
                Pan(thermal,bay);
            }
            if(!game.AtTitle)
            {
                while(fauna==null) Prepare();
                Drive.Tick(Time.deltaTime);
                var lungs=game.Visor.Lungs;
                if(Hearing.Suited(game) && !game.Breathless) Suit.Breathe(lungs.Volume,lungs.Flow,lungs.Effort,game.Visor.Worn,lungs.Shock);
                Suit.Tick(Time.deltaTime);
                Rooms.Tick(Time.deltaTime);
                tripod.Tick(Time.deltaTime);
                PumpCable();
                cells??=new CellVoices(game,this);
                fauna.Tick(Time.deltaTime);
            }
            if(collision.clip)
            {
                collision.volume=hitGain*structure*impactMix;
                Pan(collision,hitPoint);
            }
            if(vent)
            {
                float gain=game.damage.LeakGain*settings.cabin*Yield;
                float path=gain>0 && !outside ? ThroughDoors(game,game.ObservedHull.Air.At(vent.transform.position)) : 1;
                ventWalls.cutoffFrequency=path<1 ? ShipAcoustics.Cutoff(path) : home.Cutoff;
                ventWalls.enabled=outside ? walls.enabled : path<1;
                vent.volume=gain*(outside?air:path);
            }
            if(valve.clip) valve.volume=outside?0:Answer*settings.cabin;
            fabric.volume=Answer*settings.steps*cabin;
            relay.volume=Answer*settings.cabin*cabin;
            if(hum.isPlaying)
                hum.volume=.35f*settings.cabin*cabin*Yield*Others*
                    Mathf.SmoothStep(0,1,hum.time/1.4f)*Mathf.SmoothStep(1,0,Mathf.InverseLerp(4,8.8f,hum.time));
            // His click, as loud as on the day he asked for it.
            cruise.volume=settings.cabin*cabin;
            if(AudioSettings.dspTime<reserveUntil)
                foreach(var voice in reserve) voice.volume=settings.warnings;
            if(refusal)
            {
                refusal.volume=relay.volume;
                if(again>0 && Time.time>=again) { again=0; Cue(refusal,panelOff,.80f); }
            }
            var seal=game.seal.transform.position;
            SetBearing(door,seal);
            door.volume=(door.clip==hatchClose?.63f:Answer)*settings.cabin*(outside?air*Range(seal):cabin)*RoomGain(game.ObservedHull.Air.Entry,entry);
            StarterGain(settings.engine);
            sites[starter]=sites[crank]=sites[takeoff]=bay;
            if(game.engines) sites[game.engines]=bay;
            sites[water]=game.systems.ShowerHead;
            foreach(var bike in game.Vehicles)
            {
                if(!vehicles.TryGetValue(bike,out var voice)) vehicles[bike]=voice=new TrikeAudio(game,bike.Frame);
                if(bike.Available) voice.Tick(bike.Powered,bike.Spin,bike.Throttle,bike.Connected || bike.Servicing,bike.Riding,Time.deltaTime,bike.Loaded,bike.Depth,bike.Flooded,bike.InAir);
                else voice.Stop();
            }
            takeoff.volume=.55f*drive;
            crossing.volume=.76f*warp;
            // Four seconds of it are an event. A crossing lasts up to half a minute.
            crossed+=Time.deltaTime;
            bool under=warping && !(crossing.isPlaying && crossing.time==0);
            Loop(transit,warpLoop,under,ref field,1.3f,.25f*warp*Mathf.Lerp(1,.25f,Mathf.InverseLerp(4,8,crossed)));

            if(!game.Power.Live && (showering || starter.isPlaying || takeoff.isPlaying))
            {
                showering=false;
                Ignition(false);
            }
            if(showering || flow>0)
            {
                var eye=game.eyes.transform;
                var offset=game.systems.ShowerHead-eye.position;
                float distance=1/(1+.29f*offset.sqrMagnitude);
                water.panStereo=.68f*Vector3.Dot(eye.right,offset.normalized);
                float gain=.62f*settings.cabin*cabin*distance*Others*RoomGain(Room.WetRoom,washroom);
                Loop(water,shower,showering,ref flow,5,gain);
            }
            PlayScore(settings.music);
        }

        // Only local digging, ore, construction and smelting go through this bus.
        // Keep the source balances (including pack ducking) and the listener slider.
        internal static UnityEngine.Audio.AudioMixerGroup Workshop =>
            Resources.Load<UnityEngine.Audio.AudioMixer>("SwiftWorkshop").FindMatchingGroups("Master")[0];

        float workshopDb;
        internal float WorkshopLift => workshopDb/14f;
        // Boots keep half of the lift after the first steel, or rain would bury them.
        float clearing;
        internal float StepLift => Mathf.Max(WorkshopLift,.5f*clearing);
        void PlayScore(float gain)
        {
            director??=new MusicDirector(game,music);
            director.Tick(game.Settings.volume<=0?0:gain,Time.deltaTime);

            // The short Swift route needs about 14 dB. Give that space back
            // promptly for peril or a score, then recover over two seconds.
            bool early=game.Hull==ShipType.Swift && !game.InOrbit && !game.QuestDone(Quest.Steel);
            bool clear=Suit.Danger<=0 && director.Asked==MusicDirector.Mood.None &&
                director.Playing==MusicDirector.Mood.None && Others>=1;
            clearing=Mathf.MoveTowards(clearing,clear?1:0,Time.unscaledDeltaTime*(clear?.5f:20));
            float target=early && clear?14:0;
            if(workshopDb==target) return;
            workshopDb=Mathf.MoveTowards(workshopDb,target,Time.unscaledDeltaTime*(clear?7:280));
            pack.outputAudioMixerGroup.audioMixer.SetFloat("WorkshopGain",workshopDb);
        }

        void OnDisable()
        {
            pendingTick=0;
            awards=default;
            lastKit=default;
            if(pack) pack.outputAudioMixerGroup.audioMixer.ClearFloat("WorkshopGain");
            workshopDb=clearing=0;
            Nearby.Stop();
            GroundBore.Cut-=tripod.Cut;
            if(hinge) hinge.Stop();
            if(chuck) chuck.Stop();
            if(socket) socket.Stop();
            if(!music) return;
            foreach(var voice in reserve) voice.Stop();
            reserveUntil=0;
            tripod.Stop();
            if(vent) vent.volume=0;
            foreach(var voice in vehicles.Values) voice.Stop();
            Rooms?.Stop();
            Drive?.Stop();
            Suit?.Stop();
            director?.Stop();
            fauna?.Stop();
            cells?.Stop();
            cells=null;
            smoke?.Dispose();
            smoke=null;
            foreach(var source in new[]{fabric,relay,hum,cruise,brakeCall,gearCall,seatThud,door,starter,crank,takeoff,crossing,transit,water,music,compressor,valve,carriage,collision,thermal,stairs,stern,handling,pack,bowl})
            {
                source.Stop();
                source.clip=null;
            }
            showering=warping=needsAir=false;
            Yield=1;
            flow=field=compression=fizz=flushed=0;
        }
    }
}

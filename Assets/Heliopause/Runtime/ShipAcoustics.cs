using System;
using UnityEngine;
using Room=Heliopause.ShipAir.Room;

namespace Heliopause
{
    // A parked ship is silent. A room is told by its tail, from its volume and lining. A
    // fan is heard under its grille and nowhere else. The rest is news: water he turned on, the crane while it moves, rain on
    // the glass, and the frame when it cools after a landing or really strains.
    internal sealed class ShipAcoustics
    {
        internal enum Space { Deck, Cabin, WetRoom, Engineering, Hold }
        internal const int Spaces=5;
        const float Atmosphere=101.3f;

        // Free volume in cubic metres, mean absorption of the lining, how fast
        // the top of the tail dies, and the first reflection in seconds.
        internal readonly struct Lining
        {
            internal readonly float Volume, Absorption, Bright, Gap;
            internal Lining(float volume,float absorption,float bright,float gap)
            {
                Volume=volume;
                Absorption=absorption;
                Bright=bright;
                Gap=gap;
            }
        }

        // The flight deck shares the salon's air but is ringed by glass.
        // Surveyor has one small cabin, so both of its entries are the same.
        static Lining Surface(Space space,bool kestrel) => space switch
        {
            Space.Deck => kestrel ? new(52,.26f,.72f,.007f) : new(42,.36f,.48f,.005f),
            Space.Cabin => kestrel ? new(108,.38f,.45f,.009f) : new(42,.36f,.48f,.005f),
            Space.WetRoom => new(kestrel?14:3,.085f,.86f,.004f),
            Space.Engineering => new(kestrel?29:5,.15f,.62f,.006f),
            _ => new(64,.06f,.80f,.011f)
        };

        // Where the machines of a hull with a plan stand, and how its cab, cell, toilet,
        // lock and hold ring, in the order of Space.
        internal sealed class Plant
        {
            internal readonly Vector3 Grille,Extract,Tap,Basin,Plate,Bow;
            readonly Lining[] rooms;
            internal Lining Room(int space) => rooms[space];
            // The hoist over the hold, if it has one.
            internal readonly Vector3? Crane;

            Plant(Vector3 grille,Vector3 extract,Vector3 tap,Vector3 basin,Vector3 plate,Vector3 bow,Vector3? crane,Lining[] rooms) =>
                (Grille,Extract,Tap,Basin,Plate,Bow,Crane,this.rooms)=(grille,extract,tap,basin,plate,bow,crane,rooms);

            // Planks and corrugated sheet ring longer than the freighter's padded panels.
            internal static readonly Plant Hauler=new(new(0,2.76f,6.2f),new(-1,3.3f,10.5f),new(-1.1f,2.35f,11.7f),new(-1.165f,2.135f,11.01f),
                new(0,2.85f,-2),new(0,2.9f,16.3f),new(.95f,2.4f,3.9f),
                new Lining[]{ new(12,.30f,.66f,.005f),new(27,.34f,.46f,.006f),new(2.4f,.10f,.84f,.003f),new(33,.14f,.64f,.007f),new(158,.085f,.72f,.017f) });
            // The drill room is steel all round, but its roof and floor have gaps.
            internal static readonly Plant Driller=new(new(-.9f,2.05f,5.1f),new(1.3f,3.5f,7.2f),new(-1.6f,2.3f,8.3f),new(.96f,2.015f,6.955f),
                new(0,2.3f,2.2f),new(0,2.6f,10.9f),null,
                new Lining[]{ new(18,.30f,.66f,.005f),new(22,.34f,.46f,.006f),new(2.1f,.10f,.84f,.003f),new(9.6f,.18f,.60f,.005f),new(30,.30f,.72f,.007f) });
            // Heron's cab and bunk share one air supply. The airlock and store have their own seals.
            internal static readonly Plant Builder=new(new(1.1f,4.65f,9.74f),new(0,4.6f,8.9f),default,default,
                new(0,6.05f,-11.6f),new(0,3.69f,12.6f),new(0,5.4f,-2.1f),
                new Lining[]{ new(30,.30f,.66f,.005f),new(5.5f,.38f,.44f,.004f),new(2.6f,.14f,.78f,.003f),new(4,.18f,.60f,.005f),new(5.5f,.38f,.44f,.004f) });
            // Three small rooms, wood and cloth. Nothing hums in the sleeping cabin.
            internal static readonly Plant Van=new(new(-.05f,2.2f,.9f),new(1,2.2f,-1.9f),new(1.35f,1.1f,-1.47f),new(1.35f,1.1f,-1.47f),
                new(0,2.3f,-2.4f),new(0,1.5f,4.1f),null,
                new Lining[]{ new(18,.30f,.66f,.004f),new(18,.34f,.46f,.004f),new(3.6f,.10f,.84f,.003f),new(16.8f,.26f,.56f,.004f),new(14.5f,.38f,.44f,.004f) });
        }

        static float Area(float volume) => 6.4f*Mathf.Pow(volume,2f/3);

        // Sabine's estimate. A box with the ship's proportions has about 6.4
        // times the area of one face of a cube of the same volume.
        internal static float Decay(Space space,bool kestrel) => Decay(Surface(space,kestrel));
        static float Decay(in Lining lining)
        {
            return .161f*lining.Volume/(lining.Absorption*Area(lining.Volume));
        }

        // Diffuse level relative to a source at one metre, in decibels, less
        // a fixed trim because the same send serves near and distant voices.
        internal static float Wash(Space space,bool kestrel) => Wash(Surface(space,kestrel));
        static float Wash(in Lining lining)
        {
            return 10*Mathf.Log10(16*Mathf.PI/(lining.Absorption*Area(lining.Volume)))-18.5f;
        }

        internal static float Cutoff(float air) => 150*Mathf.Pow(120,air);

        // Air carries the whole spectrum between two rooms. The frame under
        // the listener's boots passes only bass, whatever the pressure.
        internal static float Path(float doors,float source,float listener,bool contact,out float cutoff)
        {
            cutoff=150;
            if(!float.IsFinite(doors) || !float.IsFinite(source) || !float.IsFinite(listener)) return 0;
            float air=Mathf.Clamp01(doors)*Mathf.Sqrt(Mathf.Clamp01(Mathf.Min(source,listener)));
            cutoff=Cutoff(air);
            return air+(contact?.09f:0)*(1-air);
        }

        internal static Space SpaceAt(Vector3 point,ShipType ship) => ship.Air.At(point) switch
        {
            Room.WetRoom => Space.WetRoom,
            Room.Engineering => Space.Engineering,
            Room.Cargo => Space.Hold,
            _ => ship!=ShipType.Surveyor && point.z>(ship.Plan!=null ? ship.Deck.Helm.z-1.1f : 7.4f) ? Space.Deck : Space.Cabin
        };

        // Shares sum to one. An open doorway lends its neighbour up to half,
        // so crossing the sill leaves every share where it already was.
        internal static void Shares(Vector3 ear,ShipType ship,float wet,float engineering,float cargo,Span<float> share)
        {
            share.Clear();
            var room=ship.Air.At(ear);
            float own=1;
            Span<float> rooms=stackalloc float[4];
            foreach(var door in ship.Air.Doors)
            {
                if(door.B is not Room other || room!=door.A && room!=other) continue;
                float aperture=door.Control switch
                {
                    ShipAir.Control.WetRoom=>wet, ShipAir.Control.Engineering=>engineering, ShipAir.Control.Cargo=>cargo, _=>0
                };
                if(!(aperture>0)) continue;
                var sill=new Vector3(door.Sill.x,ear.y,door.Sill.z);
                float lent=.5f*Mathf.Clamp01(aperture)*Mathf.Exp(-(ear-sill).magnitude/1.1f)*own;
                rooms[(int)(room==other?door.A:other)]+=lent;
                own-=lent;
            }
            rooms[(int)room]+=own;
            float bow=ship!=ShipType.Surveyor?Mathf.SmoothStep(0,1,ship.Plan!=null?Mathf.InverseLerp(ship.Deck.Helm.z-1.85f,ship.Deck.Helm.z-.35f,ear.z):Mathf.InverseLerp(5.8f,8.4f,ear.z)):0;
            share[(int)Space.Deck]=rooms[(int)Room.Cabin]*bow;
            share[(int)Space.Cabin]=rooms[(int)Room.Cabin]*(1-bow);
            share[(int)Space.WetRoom]=rooms[(int)Room.WetRoom];
            share[(int)Space.Engineering]=rooms[(int)Room.Engineering];
            share[(int)Space.Hold]=rooms[(int)Room.Cargo];
        }

        // A loop placed at the thing that makes it.
        internal sealed class Emitter
        {
            internal readonly AudioSource Source;
            readonly AudioLowPassFilter filter;
            readonly float reach;
            float level, pitch=1;
            internal float Wanted, Tone=22000, Speed=1, Yield=1;

            internal Emitter(VesselAudio owner,Transform frame,string name,string clip,Vector3 at,float near,float reach)
            {
                var child=new GameObject(name+" audio");
                child.transform.SetParent(frame,false);
                child.transform.localPosition=at;
                Source=owner.Own(child.AddComponent<AudioSource>());
                Source.playOnAwake=false;
                Source.loop=true;
                Source.volume=0;
                Source.spatialBlend=1;
                Source.dopplerLevel=0;
                Source.spread=36;
                Source.rolloffMode=AudioRolloffMode.Logarithmic;
                Source.minDistance=near;
                Source.maxDistance=60;
                if(reach>0)
                {
                    // A parabola down to nothing at its reach.
                    Source.rolloffMode=AudioRolloffMode.Custom;
                    Source.maxDistance=reach;
                    float full=near/reach;
                    Source.SetCustomCurve(AudioSourceCurveType.CustomRolloff,new AnimationCurve(
                        new Keyframe(0,1,0,0),new Keyframe(full,1,0,-2/(1-full)),new Keyframe(1,0,0,0)));
                }
                this.reach=reach;
                Source.priority=150;
                Source.clip=Resources.Load<AudioClip>(clip);
                filter=child.AddComponent<AudioLowPassFilter>();
            }

            internal bool Silent => level==0;
            internal void Place(Vector3 at) => Source.transform.localPosition=at;

            internal void Tick(Vector3 ear,float dt,bool start=true,float release=7)
            {
                // Out of reach it gives its voice back.
                bool near=reach<=0 || (Source.transform.position-ear).sqrMagnitude<reach*reach;
                float goal=Source.clip && near ? Wanted : 0;
                level=Mathf.Lerp(level,goal,1-Mathf.Exp(-(goal>level?5:release)*dt));
                pitch=Mathf.Lerp(pitch,Speed,1-Mathf.Exp(-3*dt));
                if(goal==0 && level<.0008f)
                {
                    level=0;
                    if(!Source.isPlaying) return;
                    Source.volume=0;
                    Source.Stop();
                    return;
                }
                Source.volume=level*Yield;
                Source.pitch=pitch;
                filter.cutoffFrequency=Mathf.Clamp(Tone,60,22000);
                if(Source.isPlaying || !start) return;
                Source.Play();
            }

            internal void Stop()
            {
                level=0;
                Source.volume=0;
                Source.Stop();
            }
        }

        static readonly Vector3 Chuck=new(0,1.6f,2.35f);
        // Midpoint of the ram bases in turnstone/facts.py.
        static readonly Vector3 Rams=new(0,3.83f,.70f);
        static readonly Vector3 Hinge=new(0,2.6f,1.5f);
        Emitter feed, stone, oil, draw, rams;
        AudioClip strain, upright;
        AudioClip couple, latch;
        RigSound rig;

        readonly Expedition game;
        readonly VesselAudio owner;
        readonly Transform ship;
        readonly bool kestrel;
        readonly Plant plant;
        readonly Emitter[] machines;
        readonly Emitter grille, extract, tap, basin, crane, glass, plate, rush;
        readonly float[] shares=new float[Spaces];
        readonly AudioReverbFilter reverb;
        readonly AudioSource[] frame=new AudioSource[3];
        readonly AudioLowPassFilter[] frameTone=new AudioLowPassFilter[3];
        readonly float[] struck=new float[3];
        readonly Takes ticks=new("Ship/HullTick",6), creaks=new("Ship/HullCreak",5), settles=new("Ship/GearSettle",3);
        readonly System.Random random=new(40961);
        readonly Takes drops=new("Ship/Drop",3);
        ShipType weatherHull;
        float crossing, shower, nextDrop;
        float enclosed, tick, gap, creak=-1, spared;
        int next, left;
        bool aloft, blowing;

        internal ShipAcoustics(Expedition game,VesselAudio owner)
        {
            this.game=game;
            this.owner=owner;
            kestrel=game.Model;
            ship=game.weather.transform;
            aloft=game.InOrbit || game.Hovering;
            // What runs all the time has a reach in metres and is silent beyond it.
            Emitter Loop(string name,string clip,Vector3 at,float near,float reach=0) => new(owner,ship,name,"Ship/"+clip,at,near,reach);
            var list=new System.Collections.Generic.List<Emitter>();
            Emitter Add(Emitter emitter)
            {
                list.Add(emitter);
                return emitter;
            }
            // The same machines stand elsewhere in a hull with a plan.
            plant=game.Hull.Machines;
            Vector3 At(Vector3 cutter,Func<Plant,Vector3> planned) => plant!=null ? planned(plant) : cutter;
            // One of the louvred ceiling units in interior.py. All of them would hum along
            // the whole salon, and the pilot sits under the first for hours. So the one over
            // the galley of the Kestrel is heard, the one in the lock of a hull
            // with a plan and the one in Surveyor that carries the fan switch.
            grille=Add(Loop("Supply grille","VentSupply",kestrel?At(new(0,2.36f,3.762f),p=>p.Grille):new(-1.51f,1.48f,.18f),.5f,2.3f));
            extract=Add(Loop("Washroom extract","VentReturn",kestrel?At(new(-2.834f,.06f,-3.552f),p=>p.Extract):new(-1.5f,1.9f,-3.2f),.4f,1.8f));
            tap=Add(Loop("Galley tap","TapWater",kestrel?At(new(-2.97f,.93f,4.11f),p=>p.Tap):new(-1.2f,.8f,-1.17f),.6f));
            if(kestrel)
            {
                if(plant!=null) basin=Add(Loop("Basin tap","TapWater",plant.Basin,.6f));
                if(plant?.Crane is Vector3 hoist) crane=Add(Loop("Hold crane","CoolantPump",hoist,.7f));
            }
            // The listener can board another hull after these sources are built.
            plate=Add(Loop("Rain on hold","RainPlate",default,2));
            glass=Add(Loop("Rain on windscreen","RainGlass",default,1.6f));
            rush=Add(Loop("Cloud over hull","VentSupply",default,3));
            rush.Source.loop=false;
            machines=list.ToArray();
            if(game.Hull==ShipType.Turnstone) PrepareRig();
            for(int i=0;i<frame.Length;i++)
            {
                var child=new GameObject("Hull frame audio");
                child.transform.SetParent(ship,false);
                var voice=frame[i]=owner.Own(child.AddComponent<AudioSource>());
                voice.playOnAwake=false;
                voice.spatialBlend=1;
                voice.dopplerLevel=0;
                voice.spread=60;
                voice.minDistance=2.6f;
                voice.maxDistance=600;
                voice.priority=170;
                frameTone[i]=child.AddComponent<AudioLowPassFilter>();
            }
            // On the listener, so boots, switches and voices share the room.
            reverb=game.eyes.gameObject.AddComponent<AudioReverbFilter>();
            reverb.reverbPreset=AudioReverbPreset.User;
            reverb.dryLevel=0;
            reverb.room=-10000;
            reverb.enabled=false;
        }

        // Boots on the deck, a seat or a bunk all rest on the frame.
        bool Contact => game.Seat!=Expedition.Station.Walking || game.Feet.Grounded;

        // One route for every source aboard, whether a machine or a strike.
        internal float Route(Vector3 point,out float cutoff)
        {
            if(game.Exterior || game.Outside)
            {
                // The shell passes a little of the interior to thin outside air.
                float thin=Mathf.Sqrt(Mathf.Clamp01(Squall.DensityAt(game.Altitude)));
                cutoff=Mathf.Lerp(150,420,thin);
                float open=Mathf.Max(game.HatchAperture,game.ObservedRamp?.Aperture??0);
                cutoff=Mathf.Min(game.Passage.Cutoff,Mathf.Lerp(cutoff,9000,open));
                return thin*Mathf.Lerp(.05f,.4f,open)*game.Passage.Gain;
            }
            var room=game.ObservedHull.Air.At(point);
            return Path(VesselAudio.ThroughDoors(game,room),game.Atmosphere.Pressure(room)/Atmosphere,
                game.damage.Pressure/Atmosphere,Contact,out cutoff);
        }

        void Set(Emitter emitter,float gain,float speed=1)
        {
            if(emitter==null) return;
            emitter.Speed=speed;
            emitter.Wanted=gain>0 ? gain*Route(emitter.Source.transform.position,out emitter.Tone) : 0;
        }

        void Skin(Emitter emitter,float gain,float tone,float speed)
        {
            if(emitter==null) return;
            emitter.Speed=speed;
            emitter.Wanted=gain>0 ? gain*Exposed(emitter.Source.transform.localPosition,out emitter.Tone) : 0;
            emitter.Tone=Mathf.Min(emitter.Tone,tone);
            emitter.Yield=owner.Yield;
        }

        // Both rain loops use logarithmic distance rolloff.
        internal float RainAt(Vector3 ear)
        {
            float Heard(AudioSource source) => source.volume*source.minDistance/
                Mathf.Max(source.minDistance,Vector3.Distance(ear,source.transform.position));
            return Mathf.Max(Heard(glass.Source),.7f*Heard(plate.Source));
        }

        void Cloud(Squall sky,float dt)
        {
            float mix=game.InOrbit || game.Below ? 0 : game.Settings.weather*owner.Others;
            float deep=StormAudio.Immersion(sky);
            float speed=Mathf.InverseLerp(12,145,(game.Local.Velocity-sky.Wind).magnitude);
            float through=deep*speed;
            if(weatherHull!=game.ObservedHull)
            {
                weatherHull=game.ObservedHull;
                glass.Place(weatherHull.Machines?.Bow ?? (weatherHull==ShipType.Surveyor ?
                    new Vector3(0,1.7f,3.5f) : new Vector3(0,1.85f,11.2f)));
                plate.Place(weatherHull.Machines?.Plate ?? new Vector3(0,2.62f,-13.4f));
            }
            bool aft=weatherHull!=ShipType.Surveyor && (game.Exterior || shares[(int)Space.Hold]>.5f);
            var skin=aft ? plate : glass;
            var at=skin.Source.transform.localPosition;
            rush.Place(at);
            // One pass of soft air over metal. Settle before the recording ends.
            crossing=through>0 ? crossing+dt : 0;
            float swell=through*(1-Mathf.InverseLerp(6,14,crossing));
            float shell=weatherHull==ShipType.Swift ? enclosed : 0;
            float skinGain=Mathf.Lerp(1,.07f,shell);
            Skin(rush,.48f*mix*swell*Mathf.Sqrt(sky.Density)*skinGain,Mathf.Lerp(1250-550*deep,360,shell),.72f+.26f*speed);

            float water=sky.Rain;
            float ice=sky.Conditions.Rain*sky.Frozen*through;
            shower=water>0 && mix>0 ? shower+dt : 0;
            float dense=Mathf.InverseLerp(.025f,.27f,water*(1+speed))*Mathf.InverseLerp(.12f,.65f,shower);
            float rain=StormAudio.Bed*.62f*mix*Mathf.Sqrt(water)*dense*(1+.45f*speed);
            float rate=1+.22f*speed*dense;
            // Near Swift's windscreen the glass alone could match outdoor rain.
            // Fade the impacts with the listener crossing the hull. The open
            // hatch still admits the outside wash through StormAudio.
            rain*=skinGain;
            Skin(glass,aft?0:rain,Mathf.Lerp(9000,500,shell),rate);
            Skin(plate,aft?rain:0,Mathf.Lerp(6500,500,shell),rate);

            // Sparse hits give way to the continuous patter. Frozen grains stay distinct.
            float sparse=water*(1-dense);
            float flux=(sparse+ice)*(1+speed);
            if(!(flux>0 && mix>0)) { nextDrop=0; return; }
            nextDrop-=dt;
            if(nextDrop>0) return;
            nextDrop=(.65f+.7f*(float)random.NextDouble())/Mathf.Lerp(.55f,7,Mathf.Clamp01(5*flux));
            if(frame[next].isPlaying || owner.Playing>=VesselAudio.Voices) return;
            var clip=drops.Next();
            if(!clip) return;
            at.x+=(float)random.NextDouble()*1.6f-.8f;
            float gain=mix*Exposed(at,out float cutoff)*Mathf.Lerp(.4f,1,Mathf.Clamp01(6*flux));
            float pitch=(ice>sparse?1.65f:aft?.74f:1)+.18f*(float)random.NextDouble();
            PlayStrike(clip,at,gain*skinGain,pitch,Mathf.Min(cutoff,Mathf.Lerp(aft?4500:12000,500,shell)));
        }

        internal void Tick(float dt)
        {
            if(!(dt>0)) return;
            var systems=game.systems;
            var ear=game.eyes.transform.position;
            bool aboard=!game.Exterior && !game.Outside, live=game.Power.Live;
            float ambience=game.Settings.cabin, air=Mathf.Sqrt(Mathf.Clamp01(game.damage.Pressure/Atmosphere));
            Span<float> goal=stackalloc float[Spaces];
            goal.Clear();
            if(aboard) Shares(ear,game.ObservedHull,game.joinery?.WetAperture??0,game.Bay?.Door.Aperture??0,
                game.Bay?.CargoDoor?.Aperture??0,goal);
            enclosed=Mathf.Lerp(enclosed,aboard?1:0,1-Mathf.Exp(-6*dt));
            for(int i=0;i<Spaces;i++)
            {
                shares[i]=Mathf.Lerp(shares[i],goal[i],1-Mathf.Exp(-6*dt));
                if(shares[i]<.0005f && goal[i]==0) shares[i]=0;
            }
            Reverberate(air);
            bool Running(Emitter fan) => game.Atmosphere.Pumping(game.ObservedHull.Air.At(fan.Source.transform.position));
            bool swift=Hearing.InsideSwift(game);
            float fans=ambience*owner.Others*(swift?.25f:1);
            Set(grille,Running(grille)?.10f*fans:0);
            Set(extract,Running(extract)?.06f*fans:0);
            if(swift)
            {
                grille.Tone=Mathf.Min(grille.Tone,420);
                extract.Tone=Mathf.Min(extract.Tone,420);
            }
            Set(tap,systems.IsOn("Tap")?.34f*ambience*owner.Others:0);
            Set(basin,systems.IsOn("Basin tap")?.30f*ambience*owner.Others:0,1.06f);
            if(crane!=null && game.Cargo.Controller is ICraneView hoist)
            {
                if(hoist.Moving) crane.Place(hoist is DrayCrane dray ? dray.Trolley : hoist.Deck.TransformPoint(hoist.Lens));
                Set(crane,live && hoist.Moving?.20f*ambience:0,1.22f);
            }
            var sky=game.weather.Airflow;
            Cloud(sky,dt);
            foreach(var machine in machines) machine.Tick(ear,dt);
            Drill(ear,dt);
            Structure(sky,dt);
            for(int i=0;i<frame.Length;i++) frame[i].volume=struck[i]*owner.Yield;
        }

        // The frame and the open drill floor meet the outside air directly.
        float Exposed(Vector3 at,out float cutoff)
        {
            if(!game.Exterior && !game.Outside) return Route(ship.TransformPoint(at),out cutoff);
            cutoff=Mathf.Min(9000,game.Passage.Cutoff);
            return Mathf.Sqrt(Mathf.Clamp01(Squall.DensityAt(game.Altitude)))*game.Passage.Gain;
        }

        void PrepareRig()
        {
            Emitter At(string name) => new(owner,ship,name,"Ship/"+name,Chuck,2,32);
            rams=new(owner,ship,"Mast rams","Ship/MastRaise",Rams,4,42);
            rams.Source.loop=false;
            strain=Resources.Load<AudioClip>("Ship/MastStrain");
            upright=Resources.Load<AudioClip>("Ship/MastLock");
            feed=At("RigFeed");
            stone=At("RigStone");
            oil=At("RigOil");
            draw=At("RigDraw");
            couple=Resources.Load<AudioClip>("Ship/RigCouple");
            latch=Resources.Load<AudioClip>("Ship/RigLock");
        }

        internal void StopRig()
        {
            if(!rig.Watching) return;
            rig=default;
            if(rams.Source) rams.Stop();
            if(feed.Source) feed.Stop();
            if(stone.Source) stone.Stop();
            if(oil.Source) oil.Stop();
            if(draw.Source) draw.Stop();
            foreach(var voice in frame)
                if(voice && (voice.clip==couple || voice.clip==latch || voice.clip==strain || voice.clip==upright)) voice.Stop();
        }

        void Mast(Vector3 ear,float dt)
        {
            if(rig.Ram==0 && !rig.Upright && !rig.SeatedMast && rams.Silent) return;
            float path=Exposed(Rams,out float cutoff);
            // A boot on the outer skin still conducts in vacuum. Soil beside it does not.
            var feet=game.transform;
            if(!game.Exterior && Contact && path<.34f && (!game.Outside ||
                Physics.Raycast(feet.position+feet.up*.2f,-feet.up,out var hit,.4f,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && hit.transform.IsChildOf(ship)))
            {
                path=.34f;
                cutoff=420;
            }
            float gain=path*owner.Others*game.Settings.cabin;
            if(rig.SeatedMast && couple && owner.Playing<VesselAudio.Voices)
                PlayStrike(couple,Hinge,gain*.40f,.76f,cutoff);
            else if(owner.Playing<VesselAudio.Voices && (rig.Strain || rig.Upright))
            {
                var clip=rig.Upright ? upright : strain;
                if(clip) PlayStrike(clip,Hinge,gain*(rig.Upright ? 1 : .72f),1,cutoff);
            }
            // A reversal can outlast the remainder of the recorded stroke.
            if(rig.StartRam && !rams.Silent) rams.Stop();
            if(rams.Silent && owner.Playing>=VesselAudio.Voices) return;
            rams.Wanted=gain*rig.Ram;
            rams.Tone=cutoff;
            // One recorded stroke. A delayed last snapshot must not restart the pump.
            rams.Tick(ear,dt,start:rams.Silent,release:40);
        }

        void Drill(Vector3 ear,float dt)
        {
            var well=game.ObservedHull==ShipType.Turnstone ? game.Well : default;
            int peer=game.Crew?.Visiting==true ? game.Crew.Me.Aboard : -1;
            if(!well.Attached || !rig.Same(well,peer)) StopRig();
            if(!well.Attached) return;
            if(feed==null) PrepareRig(); // First visit aboard another pilot's Turnstone.
            var deck=game.Crew?.Visiting==true ? game.Crew.Deck : game.Model;
            rig.Tick(well,peer,dt,deck.Works is TurnstoneModel { InStone:true },deck.Rig.Works["tower"]);
            Mast(ear,dt);
            float gain=owner.Others;
            if(rig.Strike) Strike(rig.Lock?latch:couple,Chuck,.34f*gain,rig.Pitch);
            gain*=game.Settings.cabin;
            float tone=22000;
            if(rig.Feed+rig.Stone+rig.Oil+rig.Draw>0)
                gain*=Exposed(Chuck,out tone);
            int free=VesselAudio.Voices-owner.Playing-(rig.Strike?1:0);
            void Run(Emitter source,float level)
            {
                if(source.Silent && (level<=0 || gain<=0 || free--<=0)) return;
                source.Wanted=gain*level;
                source.Tone=tone;
                source.Speed=rig.Pitch;
                source.Tick(ear,dt);
            }
            // Outside, the exposed cutting stroke and its gravel chatter lead
            // (+12 dB at the same distance). Keep the sight glass at cabin level.
            float cutting=game.Exterior || game.Outside ? 4 : 1;
            Run(feed,rig.Feed*cutting);
            Run(stone,rig.Stone*cutting);
            Run(oil,rig.Oil);
            Run(draw,rig.Draw);
        }

        void Reverberate(float air)
        {
            float power=0,weight=0,decay=0,bright=0,gap=0;
            for(int i=0;i<Spaces;i++)
            {
                float w=shares[i];
                if(w<=0) continue;
                var lining=plant!=null ? plant.Room(i) : Surface((Space)i,kestrel);
                weight+=w;
                power+=w*Mathf.Pow(10,.1f*Wash(lining));
                decay+=w*Mathf.Log(Decay(lining));
                bright+=w*lining.Bright;
                gap+=w*lining.Gap;
            }
            power*=air*air*enclosed;
            // Close basalt gives a short early return. The wider hall delays
            // it and loses energy through the missing roof.
            var place=game.weather.Surroundings;
            if(place!=null && place.Cave>0)
            {
                float w=place.Cave, hall=place.Hall;
                weight+=w;
                power+=w*w*Mathf.Lerp(.063f,.032f,hall)*Mathf.Clamp01(game.weather.LocalAir.Density);
                decay+=w*Mathf.Log(Mathf.Lerp(.48f,1.15f,hall));
                bright+=w*.68f;
                gap+=w*Mathf.Lerp(.011f,.027f,hall);
            }
            bool ringing=power>1e-5f && weight>0;
            if(reverb.enabled!=ringing) reverb.enabled=ringing;
            if(!ringing) return;
            float level=1000*Mathf.Log10(power);
            reverb.room=0;
            reverb.reverbLevel=Mathf.Clamp(level,-10000,2000);
            reverb.reflectionsLevel=Mathf.Clamp(level-250,-10000,1000);
            reverb.decayTime=Mathf.Clamp(Mathf.Exp(decay/weight),.1f,20);
            reverb.decayHFRatio=Mathf.Clamp(bright/weight,.1f,2);
            reverb.roomHF=Mathf.Lerp(-2600,-250,bright/weight);
            reverb.reflectionsDelay=gap/weight;
            reverb.reverbDelay=1.6f*gap/weight;
            reverb.diffusion=100;
            reverb.density=100;
        }

        // The ship has come to rest after a crash. Two seconds of nothing, then the frame
        // gives once more, and two ticks far apart.
        internal void Rested()
        {
            creak=2;
            (left,tick,gap)=(2,5,2);
        }

        // Speed sets the level, the ground the tone. Full descent of Swift is 1.8 m/s,
        // her struts are rated for 3 and the legs shear at 6, where the crash takes over.
        internal static float Force(float speed) => Mathf.Sqrt(Mathf.InverseLerp(.2f,4.5f,speed));
        internal static float Knock(float force,float firm) => Mathf.Lerp(.06f,.5f,force)*Mathf.Lerp(.6f,1,firm);
        internal static float Stir(float force) => Mathf.Lerp(.1f,.8f,force);
        internal static float Ring(float force,float firm) => Mathf.Lerp(.82f,1.08f,firm)-.06f*force;
        internal static float Bright(float force,float firm) => 500*Mathf.Pow(18,firm)*Mathf.Lerp(.6f,1,force);

        readonly System.Collections.Generic.Dictionary<string,Takes> grounds=new();
        float touched=-100, landed;

        // The shoes meet the ground. The settling of the struts follows once they carry her.
        internal void Touchdown(float speed,Takes thuds)
        {
            // She rocks from shoe to shoe. Only a harder blow is heard again at once.
            if(Time.time-touched<.8f && speed<=landed+.5f) return;
            int foot=0;
            for(int i=1;i<LandingGear.Feet.Length;i++)
                if(!game.damage.LegIntact(foot) || game.damage.LegIntact(i) &&
                    (game.Rotation*LandingGear.Feet[i]).y<(game.Rotation*LandingGear.Feet[foot]).y) foot=i;
            var at=LandingGear.Feet[foot];
            float firm=Footprints.Firmness(game,at,out string surface), force=Force(speed), tone=Bright(force,firm);
            (touched,landed)=(Time.time,speed);
            if(!grounds.TryGetValue(surface,out var takes)) grounds[surface]=takes=new Takes("Footsteps/"+surface,4);
            var thud=thuds.Next();
            if(!owner.SeatContact(thud,force)) Strike(thud,at,Knock(force,firm),Ring(force,firm),tone,true);
            // A boot's voice slowed to the weight of a ship.
            Strike(takes.Next(),at,Stir(force),Mathf.Lerp(.46f,.60f,firm),3*tone,true);
        }

        void Structure(Squall sky,float dt)
        {
            bool flying=game.InOrbit || game.Hovering;
            if(aloft && !flying && !game.Afloat && creak<=0 && game.damage.LegsIntact>0)
            {
                // The struts hiss as much as they had to take. Without a touchdown of our own, as a guest, in full.
                float taken=Time.time-touched<20 ? Mathf.Lerp(.35f,1,Force(landed)) : 1;
                Strike(settles.Next(),LandingGear.Feet[random.Next(LandingGear.Feet.Length)],VesselAudio.Answer*taken,1,shoe:true);
                (left,tick,gap)=(6+random.Next(3),1.5f,1.4f);
            }
            aloft=flying;
            // Six to eight ticks that grow rarer over a minute, then none.
            if(flying) left=0;
            if(left>0 && (tick-=dt)<=0)
            {
                left--;
                tick=gap*=1.6f;
                var at=new Vector3(random.Next(2)==0?-2.6f:2.6f,.3f+2*(float)random.NextDouble(),Mathf.Lerp(-10,9.5f,(float)random.NextDouble()));
                Strike(ticks.Next(),at,.7f+.3f*(float)random.NextDouble(),.93f+.16f*(float)random.NextDouble());
            }
            // A panel groans when the load on it is real: the ground that will not let go,
            // closer together as it gives, or the first gust of a squall. Never on a timer.
            spared+=dt;
            float before=creak, load=game.Local.Straining;
            if(creak>0) creak-=dt;
            bool groan=before>0 && creak<=0 || load>.05f && spared>Mathf.Lerp(5.5f,2.5f,game.Local.Given);
            float wind=game.InOrbit || !(sky.Density>0) ? 0 : sky.Wind.magnitude;
            if(wind>17 && !blowing) groan|=spared>40;
            blowing=wind>(blowing ? 13 : 17);
            if(!groan) return;
            spared=0;
            // Somewhere along her, up to a step behind the pilot. The cab of the Dray lies far
            // ahead of the middle of her hull.
            float helm=game.Hull.Deck?.Helm.z ?? 8.8f;
            var panel=new Vector3(random.Next(2)==0?-2.2f:2.2f,2.1f,helm-Mathf.Lerp(.8f,16.8f,(float)random.NextDouble()));
            Strike(creaks.Next(),panel,before>0 ? 1 : Mathf.Lerp(.42f,.62f,load),.88f+.2f*(float)random.NextDouble());
        }

        // Frame noise reaches the boots of anyone aboard. Outside, only the
        // air beside the skin can carry it.
        void Strike(AudioClip clip,Vector3 at,float gain,float pitch,float tone=22000,bool shoe=false)
        {
            if(!clip || owner.Playing>=VesselAudio.Voices) return;
            float path=Exposed(at,out float cutoff);
            // Struck metal is the frame, so conduction keeps more of it.
            // The legs are bolted to it, so no door stands between a shoe and the helm.
            if(!game.Exterior && !game.Outside && Contact)
            {
                path=Mathf.Max(path,shoe?1:.34f);
                if(shoe) cutoff=Mathf.Max(cutoff,3000);
            }
            gain*=path*game.Settings.cabin;
            PlayStrike(clip,at,gain,pitch,Mathf.Min(tone,Mathf.Max(game.Passage.Indoors?60:420,cutoff)));
        }

        void PlayStrike(AudioClip clip,Vector3 at,float gain,float pitch,float cutoff)
        {
            if(gain<.002f) return;
            var voice=frame[next];
            struck[next]=gain;
            frameTone[next].cutoffFrequency=cutoff;
            next=(next+1)%frame.Length;
            voice.transform.localPosition=at;
            voice.clip=clip;
            voice.volume=gain*owner.Yield;
            voice.pitch=pitch;
            voice.Play();
        }

        internal void Stop()
        {
            StopRig();
            foreach(var machine in machines) if(machine.Source) machine.Stop();
            foreach(var voice in frame) if(voice) voice.Stop();
            Array.Clear(shares,0,Spaces);
            crossing=shower=nextDrop=enclosed=0;
            if(reverb) reverb.enabled=false;
        }
    }
}

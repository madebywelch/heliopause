using System;
using UnityEngine;
using Room=Heliopause.ShipAir.Room;

namespace Heliopause
{
    // Where the listener stands decides everything here. Each compartment has
    // a tail from its volume and lining and is almost silent itself. A machine
    // is heard beside it and nowhere else.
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

        // How loud the unplaced plant is in each. Nobody notices it before he listens.
        static float Presence(Space space) => space switch
        {
            Space.Deck => .008f, Space.Cabin => .008f, Space.WetRoom => .008f, Space.Engineering => .02f, _ => .015f
        };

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
            internal readonly Vector3[] Grilles;
            internal readonly Vector3 Extract,Displays,Ballast,Tap,Basin,Core,Hold,Plate,Bow,Pane;
            readonly Lining[] rooms;
            internal Lining Room(int space) => rooms[space];
            // The hoist over the hold, if it has one.
            internal readonly Vector3? Crane;

            Plant(Vector3[] grilles,Vector3 extract,Vector3 displays,Vector3 ballast,Vector3 tap,Vector3 basin,Vector3 core,
                Vector3 hold,Vector3 plate,Vector3 bow,Vector3 pane,Vector3? crane,Lining[] rooms)
            {
                (Grilles,Extract,Displays,Ballast,Tap,Basin,Core)=(grilles,extract,displays,ballast,tap,basin,core);
                (Hold,Plate,Bow,Pane,Crane,this.rooms)=(hold,plate,bow,pane,crane,rooms);
            }

            // Planks and corrugated sheet ring longer than the freighter's padded panels.
            // Her reactor sits on the frame over the stern, outside every room.
            internal static readonly Plant Hauler=new(new Vector3[]{new(0,3.5f,11.2f),new(0,3.45f,9),new(0,2.76f,6.2f)},
                new(-1,3.3f,10.5f),new(0,1.95f,15.1f),new(.3f,3.5f,11.2f),new(-1.1f,2.35f,11.7f),DrayWashroom.Drain,new(0,4.1f,-9.5f),
                new(0,2.45f,-2),new(0,2.85f,-2),new(0,2.9f,16.3f),new(1.5f,2.7f,11.4f),new(.95f,2.4f,3.9f),
                new Lining[]{ new(12,.30f,.66f,.005f),new(27,.34f,.46f,.006f),new(2.4f,.10f,.84f,.003f),new(33,.14f,.64f,.007f),new(158,.085f,.72f,.017f) });
            // The drill room is steel all round, but its roof and floor have gaps.
            internal static readonly Plant Driller=new(new Vector3[]{new(0,3.7f,6.3f),new(-.9f,2.05f,5.1f),new(1.3f,2.05f,5.4f)},
                new(1.3f,3.5f,7.2f),new(0,2,10.2f),new(0,3.6f,8.7f),new(-1.6f,2.3f,8.3f),new(1,2.1f,6.9f),new(0,.8f,-6.4f),
                new(0,2.1f,2.2f),new(0,2.3f,2.2f),new(0,2.6f,10.9f),new(1.95f,2.7f,7),null,
                new Lining[]{ new(18,.30f,.66f,.005f),new(22,.34f,.46f,.006f),new(2.1f,.10f,.84f,.003f),new(9.6f,.18f,.60f,.005f),new(30,.30f,.72f,.007f) });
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

        // Air carries the whole spectrum between two rooms. The frame under
        // the listener's boots passes only bass, whatever the pressure.
        internal static float Path(float doors,float source,float listener,bool contact,out float cutoff)
        {
            cutoff=150;
            if(!float.IsFinite(doors) || !float.IsFinite(source) || !float.IsFinite(listener)) return 0;
            float air=Mathf.Clamp01(doors)*Mathf.Sqrt(Mathf.Clamp01(Mathf.Min(source,listener)));
            cutoff=150*Mathf.Pow(120,air);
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

        // A loop placed at the thing that makes it. Rank decides which few
        // hold a real voice, so a displaced machine fades instead of cutting.
        internal sealed class Emitter
        {
            internal readonly AudioSource Source;
            readonly AudioLowPassFilter filter;
            readonly float near, reach;
            readonly string name;
            float level, pitch=1, phase;
            internal float Wanted, Tone=22000, Heard, Speed=1;
            internal string Name => name;
            internal float Gain => Source.isPlaying ? Source.volume : 0;

            internal Emitter(VesselAudio owner,Transform frame,string name,string clip,Vector3 at,float near,float reach)
            {
                this.name=name;
                this.near=near;
                this.reach=reach;
                phase=Mathf.Repeat(.37f*at.z+at.x,1);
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
                    // The same parabola as Fall, down to nothing at its reach.
                    Source.rolloffMode=AudioRolloffMode.Custom;
                    Source.maxDistance=reach;
                    float full=near/reach;
                    Source.SetCustomCurve(AudioSourceCurveType.CustomRolloff,new AnimationCurve(
                        new Keyframe(0,1,0,0),new Keyframe(full,1,0,-2/(1-full)),new Keyframe(1,0,0,0)));
                }
                Source.priority=150;
                Source.clip=Resources.Load<AudioClip>(clip);
                filter=child.AddComponent<AudioLowPassFilter>();
            }

            internal void Place(Vector3 at) => Source.transform.localPosition=at;

            internal void Listen(Vector3 ear)
            {
                float metres=(Source.transform.position-ear).magnitude;
                Heard=Source.clip ? Wanted*Fall(metres) : 0;
            }

            float Fall(float metres)
            {
                if(reach<=0) return near/Mathf.Max(near,metres);
                float left=Mathf.Clamp01((reach-metres)/(reach-near));
                return left*left;
            }

            internal void Tick(bool voiced,float dt)
            {
                float goal=voiced && Heard>.0006f ? Wanted : 0;
                level=Mathf.Lerp(level,goal,1-Mathf.Exp(-(goal>level?5:7)*dt));
                pitch=Mathf.Lerp(pitch,Speed,1-Mathf.Exp(-3*dt));
                if(goal==0 && level<.0008f)
                {
                    level=0;
                    if(!Source.isPlaying) return;
                    Source.volume=0;
                    Source.Stop();
                    return;
                }
                Source.volume=level;
                Source.pitch=pitch;
                filter.cutoffFrequency=Mathf.Clamp(Tone,60,22000);
                if(Source.isPlaying) return;
                // Two grilles sharing one recording must not play in step.
                phase=Mathf.Repeat(phase+.618f,1);
                Source.timeSamples=(int)(phase*(Source.clip.samples-1));
                Source.Play();
            }

            internal void Stop()
            {
                level=0;
                Source.volume=0;
                Source.Stop();
            }
        }

        // The skin warms in the slipstream and near a running drive, then
        // creeps back. Rivets tick only while it is contracting. Panels groan
        // when the load on them changes, never on a timer.
        internal struct Stress
        {
            float carried;
            internal float Skin {get;private set;}
            internal float Ticks {get;private set;}
            internal float Creaks {get;private set;}

            internal void Step(float dt,float heating,float drive,float density,float gale,float thrust,float swell)
            {
                if(!(dt>0)) return;
                float goal=Mathf.Max(heating,.34f*drive);
                float shed=Mathf.Lerp(80,38,Mathf.Clamp01(density));
                float cooling=Mathf.Max(0,Skin-goal);
                Skin=Mathf.Lerp(Skin,goal,1-Mathf.Exp(-dt/(goal>Skin?7:shed)));
                Ticks=2.6f*Mathf.Max(0,cooling-.012f);
                float surge=Mathf.Abs(thrust-carried);
                carried=Mathf.Lerp(carried,thrust,1-Mathf.Exp(-dt/.6f));
                float flex=Mathf.Clamp(density*gale*gale/576,0,1.6f);
                Creaks=.17f*Mathf.Max(0,flex-.10f)+.9f*Mathf.Max(0,surge-.08f)+.07f*Mathf.Clamp01(swell);
            }
        }

        const int Grilles=4, Slots=9;
        readonly Expedition game;
        readonly VesselAudio owner;
        readonly Transform ship;
        readonly EntryHeat skin;
        readonly bool kestrel;
        readonly Plant plant;
        readonly Emitter[] machines;
        readonly Emitter extract, fridge, displays, ballast, holdBallast, reactor, pump, tap, basin, crane;
        readonly Emitter bow, pane, plate;
        readonly AudioSource[] beds=new AudioSource[Spaces];
        readonly float[] shares=new float[Spaces], bedLevels=new float[Spaces];
        readonly AudioReverbFilter reverb;
        readonly AudioSource[] frame=new AudioSource[3];
        readonly AudioLowPassFilter[] frameTone=new AudioLowPassFilter[3];
        readonly Takes ticks=new("Ship/HullTick",6), creaks=new("Ship/HullCreak",5), settles=new("Ship/GearSettle",3);
        readonly System.Random random=new(40961);
        static readonly string[] BedNames={"RoomDeck","RoomCabin","RoomWet","RoomEngineering","RoomHold"};
        Stress stress;
        float enclosed, settling, cold;
        int next;
        bool aloft;

        internal float Share(Space space) => shares[(int)space];
        internal float Bed(Space space) => beds[(int)space].isPlaying ? beds[(int)space].volume : 0;
        internal ReadOnlySpan<Emitter> Machines => machines;
        internal AudioReverbFilter Reverb => reverb;
        internal Stress Strain => stress;
        internal int Strikes {get;private set;}

        internal ShipAcoustics(Expedition game,VesselAudio owner)
        {
            this.game=game;
            this.owner=owner;
            kestrel=game.Model;
            ship=game.weather.transform;
            skin=ship.GetComponent<EntryHeat>();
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
            // The louvred ceiling units in interior.py. Surveyor blows through
            // the galley grille that also carries its fan switch. The pilot sits
            // for hours, so the unit over the seat of a ship makes no sound.
            if(plant!=null)
                foreach(var grille in plant.Grilles)
                    Add(Loop("Supply grille","VentSupply",grille,.5f,2.5f));
            else if(kestrel)
                foreach(float z in new[]{5.97f,3.762f,1.536f})
                    Add(Loop("Supply grille","VentSupply",new(0,2.36f,z),.5f,2.5f));
            else Add(Loop("Supply grille","VentSupply",new(-1.51f,1.48f,.18f),.5f,2.5f));
            extract=Add(Loop("Washroom extract","VentReturn",kestrel?At(new(-2.834f,.06f,-3.552f),p=>p.Extract):new(-1.5f,1.9f,-3.2f),.4f,1.8f));
            displays=Add(Loop("Displays","Electronics",kestrel?At(new(.55f,.86f,9.85f),p=>p.Displays):new(0,.95f,3.1f),.2f,.9f));
            ballast=Add(Loop("Cabin lighting","Ballast",kestrel?At(new(0,2.2f,-.62f),p=>p.Ballast):new(0,2.0f,-1.2f),.25f,1.2f));
            tap=Add(Loop("Galley tap","TapWater",kestrel?At(new(-2.97f,.93f,4.11f),p=>p.Tap):new(-1.2f,.8f,-1.17f),.6f));
            if(kestrel)
            {
                if(plant==null) fridge=Add(Loop("Cold store","Fridge",new(-2.35f,.22f,-.36f),.5f,2.5f));
                basin=Add(Loop("Basin tap","TapWater",At(new(-3.24f,.93f,-3.55f),p=>p.Basin),.6f));
                reactor=Add(Loop("Reactor","ReactorCore",At(EngineSmoke.Bay,p=>p.Core),1,3.5f));
                pump=Add(Loop("Coolant pump","CoolantPump",At(EngineSmoke.Bay,p=>p.Core),.8f,3));
                holdBallast=Add(Loop("Hold lighting","Ballast",At(new(0,2.5f,-13.4f),p=>p.Hold),.25f,1.2f));
                plate=Add(Loop("Rain on hold","RainPlate",At(new(0,2.62f,-13.4f),p=>p.Plate),2));
                if(plant?.Crane is Vector3 hoist) crane=Add(Loop("Hold crane","CoolantPump",hoist,.7f));
            }
            bow=Add(Loop("Rain on windscreen","RainGlass",kestrel?At(new(0,1.85f,11.2f),p=>p.Bow):new(0,1.7f,3.5f),1.6f));
            pane=Add(Loop("Rain on side glass","RainGlass",kestrel?At(new(3.2f,1.5f,3.2f),p=>p.Pane):new(1.75f,1.45f,-.8f),1.2f));
            machines=list.ToArray();

            for(int i=0;i<Spaces;i++)
            {
                var bed=beds[i]=owner.Own(owner.gameObject.AddComponent<AudioSource>());
                bed.playOnAwake=false;
                bed.loop=true;
                bed.volume=0;
                bed.priority=140;
                bed.clip=Resources.Load<AudioClip>("Ship/"+BedNames[i]);
            }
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

        internal float Atmospheres(Vector3 point) =>
            game.Atmosphere.Pressure(game.ObservedHull.Air.At(point))/Atmosphere;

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

        // A drop strikes outside and is heard through the skin of one room.
        void Wet(Emitter emitter,float gain,float tone)
        {
            if(emitter==null) return;
            bool aboard=!game.Exterior && !game.Outside;
            emitter.Wanted=gain>0 && aboard ? gain*Route(emitter.Source.transform.position,out emitter.Tone) : 0;
            emitter.Tone=Mathf.Min(emitter.Tone,tone);
        }

        internal void Tick(float dt)
        {
            if(!(dt>0)) return;
            var systems=game.systems;
            var ear=game.eyes.transform.position;
            bool aboard=!game.Exterior && !game.Outside, hold=game.ObservedHull.Volumes.Hold>0, live=game.Power.Live;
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
                // Equal power across the doorway. The bed is the sum of plant
                // too small to place, and dies with the bus or the pressure.
                Bed(i,live ? ambience*Presence((Space)i)*air*Mathf.Sqrt(shares[i]) : 0,dt);
            }
            Reverberate(air);
            var core=game.Power.Reactor;
            bool fans=systems.IsOn("Ventilation"), lit=systems.IsOn("Cabin");
            for(int i=0;i<machines.Length && machines[i].Name=="Supply grille";i++)
                Set(machines[i],fans?.10f*ambience:0,.985f+.012f*i);
            Set(extract,fans?.10f*ambience:0);
            Set(displays,systems.IsOn("Instruments")?.08f*ambience:0);
            Set(ballast,lit?.055f*ambience:0);
            Set(holdBallast,hold && (plant!=null?systems.IsOn("Hold"):lit)?.075f*ambience:0,.97f);
            Set(tap,systems.IsOn("Tap")?.34f*ambience:0);
            Set(basin,systems.IsOn("Basin tap")?.30f*ambience:0,1.06f);
            // The cold store runs on its own thermostat, about two thirds duty.
            cold=Mathf.Repeat(cold+dt,214);
            Set(fridge,live && cold<138?.13f*ambience:0);
            if(crane!=null && game.Cargo.Crane is DrayCrane hoist)
            {
                if(hoist.Moving) crane.Place(hoist.Trolley);
                Set(crane,live && hoist.Moving?.20f*ambience:0,1.22f);
            }
            var stations=game.Bay?.Stations;
            if(core!=null && (stations || plant!=null))
            {
                if(stations)
                {
                    var heart=ship.InverseTransformPoint(stations.TransformPoint(EngineSmoke.Bay));
                    reactor.Place(heart);
                    pump.Place(heart+Vector3.down*.95f);
                }
                float load=Mathf.Clamp01(core.OutputKW/Reactor.RatedKW);
                Set(reactor,core.Enabled?(.20f+.13f*load+.16f*core.Heat)*ambience:0,.94f+.10f*load+.07f*core.Heat);
                // The pump outlasts a trip. It is what brings the core back.
                Set(pump,core.Enabled || core.Cooling?(.09f+.06f*load+.20f*core.Heat)*ambience:0,.92f+.09f*load+.22f*core.Heat);
            }
            var sky=game.weather.Airflow;
            float rain=game.InOrbit?0:StormAudio.Bed*Mathf.Sqrt(Mathf.Clamp01(sky.Rain))*game.Settings.weather;
            Wet(bow,.92f*rain,9000);
            Wet(pane,.60f*rain,8000);
            Wet(plate,hold?.80f*rain:0,6500);

            for(int i=0;i<machines.Length;i++) machines[i].Listen(ear);
            int voices=Mathf.Min(Slots,owner.Spare(machines));
            for(int i=0;i<machines.Length;i++)
            {
                int rank=0;
                for(int j=0;j<machines.Length;j++)
                    if(machines[j].Heard>machines[i].Heard || machines[j].Heard==machines[i].Heard && j<i) rank++;
                machines[i].Tick(rank<voices,dt);
            }
            Structure(sky,dt);
        }

        void Bed(int i,float gain,float dt)
        {
            var bed=beds[i];
            if(!bed.clip) return;
            float level=bedLevels[i]=Mathf.Lerp(bedLevels[i],gain,1-Mathf.Exp(-6*dt));
            if(gain==0 && level<.0008f)
            {
                bedLevels[i]=0;
                if(bed.isPlaying) bed.Stop();
                return;
            }
            bed.volume=level;
            if(!bed.isPlaying) bed.Play();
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

        void Structure(Squall sky,float dt)
        {
            bool flying=game.InOrbit || game.Hovering;
            if(aloft && !flying && !game.Afloat && game.damage.LegsIntact>0)
            {
                settling=1;
                Strike(settles.Next(),LandingGear.Feet[random.Next(LandingGear.Feet.Length)],.62f,1);
            }
            aloft=flying;
            settling=Mathf.MoveTowards(settling,0,dt/9);
            float density=game.InOrbit?0:sky.Density;
            stress.Step(dt,skin?skin.Glow:0,game.EngineSpool*(.25f+.75f*game.Output),density,
                game.InOrbit?0:(sky.Wind-game.Local.Velocity).magnitude,game.Output*Mathf.Clamp01(game.Translation.magnitude),
                game.Afloat?1:0);
            // Weight coming onto the legs works the frame for a few seconds.
            // So does the ground that will not let go of a buried hull.
            float creaking=stress.Creaks+.7f*settling*settling+1.6f*game.Local.Straining;
            if(Chance(stress.Ticks+.5f*settling,dt))
            {
                // Metal nearest the drives gave up its heat last.
                var at=new Vector3(random.Next(2)==0?-2.6f:2.6f,.3f+2*(float)random.NextDouble(),Mathf.Lerp(-10,9.5f,(float)random.NextDouble()));
                Strike(ticks.Next(),at,.16f+.24f*(float)random.NextDouble()*Mathf.Clamp01(.4f+stress.Skin),.93f+.16f*(float)random.NextDouble());
            }
            if(Chance(creaking,dt))
            {
                var at=new Vector3(random.Next(2)==0?-2.2f:2.2f,2.1f,Mathf.Lerp(-8,8,(float)random.NextDouble()));
                Strike(creaks.Next(),at,Mathf.Clamp(.12f+.5f*creaking,.12f,.44f),.88f+.2f*(float)random.NextDouble());
            }
        }

        bool Chance(float perSecond,float dt) => perSecond>0 && random.NextDouble()<1-Math.Exp(-perSecond*dt);

        // Frame noise reaches the boots of anyone aboard. Outside, only the
        // air beside the skin can carry it.
        void Strike(AudioClip clip,Vector3 at,float gain,float pitch)
        {
            if(!clip || owner.Playing>=VesselAudio.Voices) return;
            float path=Route(ship.TransformPoint(at),out float cutoff);
            if(game.Exterior || game.Outside)
            {
                path=Mathf.Sqrt(Mathf.Clamp01(Squall.DensityAt(game.Altitude)))*game.Passage.Gain;
                cutoff=Mathf.Min(9000,game.Passage.Cutoff);
            }
            // Struck metal is the frame, so conduction keeps more of it.
            else path=Mathf.Max(path,Contact?.34f:0);
            gain*=path*game.Settings.cabin;
            if(gain<.002f) return;
            var voice=frame[next];
            frameTone[next].cutoffFrequency=Mathf.Max(game.Passage.Indoors?60:420,cutoff);
            next=(next+1)%frame.Length;
            voice.transform.localPosition=at;
            voice.clip=clip;
            voice.volume=gain;
            voice.pitch=pitch;
            voice.Play();
            Strikes++;
        }

        internal void Stop()
        {
            foreach(var machine in machines) if(machine.Source) machine.Stop();
            foreach(var bed in beds) if(bed) bed.Stop();
            foreach(var voice in frame) if(voice) voice.Stop();
            Array.Clear(bedLevels,0,Spaces);
            Array.Clear(shares,0,Spaces);
            enclosed=0;
            if(reverb) reverb.enabled=false;
        }
    }
}

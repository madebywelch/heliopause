#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Space=Heliopause.ShipAcoustics.Space;

namespace Heliopause
{
    // Copied beside the runtime by Look/render.sh. Walks through real places
    // aboard, prints every layer's gain and the level of the rendered mix,
    // then requires the relations a listener would notice if they broke.
    // HELIOPAUSE_LOOK_VIEWS=hull-audio runs it.
    public static class HullAudioChecks
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;

        // What one situation sounded like, kept for comparisons.
        sealed class Scene
        {
            internal float Level, Bright;
            internal readonly float[] Beds=new float[ShipAcoustics.Spaces];
            internal readonly Dictionary<string,float> Machines=new(), Tones=new(), Heard=new();
            internal float Idle, Intake, Combustion, Lift, Structure;
            internal float Of(string machine) => Machines.TryGetValue(machine,out float gain)?gain:0;
        }

        static Expedition game;
        static VesselAudio sounds;
        static string folder;
        static readonly List<float> heard=new();
        static bool recording;
        static int most;
        static Action each;

        static void Require(bool condition,string label)
        {
            if(!condition) throw new InvalidOperationException("Hull audio check failed: "+label);
            Debug.Log("LOOK hull-audio PASS "+label);
        }

        static void Press(params Key[] keys)
        {
            InputSystem.QueueStateEvent(Keyboard.current,new KeyboardState(keys));
            InputSystem.Update();
        }

        static IEnumerator Tap(Key key)
        {
            Press(key);
            yield return Frames(1);
            Press();
            yield return Frames(1);
        }

        // The renderer replaces the audio device, so every frame must drain it.
        static IEnumerator Frames(int count)
        {
            for(int i=0;i<count;i++)
            {
                each?.Invoke();
                yield return null;
                Drain();
            }
        }

        static void Drain()
        {
            int n=AudioRenderer.GetSampleCountForCaptureFrame();
            using var buffer=new NativeArray<float>(2*n,Allocator.Temp);
            if(n==0 || !AudioRenderer.Render(buffer)) throw new InvalidOperationException("Missing audio frame");
            most=Mathf.Max(most,sounds.Playing);
            if(!recording) return;
            foreach(float sample in buffer) heard.Add(sample);
        }

        static IEnumerator Listen(string name,Scene scene,int settle=55,int length=60)
        {
            yield return Frames(settle);
            heard.Clear();
            recording=true;
            yield return Frames(length);
            recording=false;
            Describe(name,scene);
        }

        static void Describe(string name,Scene scene)
        {
            double power=0,edge=0;
            float peak=0;
            for(int i=2;i<heard.Count;i++)
            {
                power+=heard[i]*heard[i];
                double step=heard[i]-heard[i-2];
                edge+=step*step;
                peak=Mathf.Max(peak,Mathf.Abs(heard[i]));
            }
            scene.Level=10*Mathf.Log10((float)(power/heard.Count)+1e-12f);
            // Mean frequency from the energy of the slope.
            scene.Bright=power>0?(float)(AudioSettings.outputSampleRate/Math.PI*Math.Asin(Math.Min(1,Math.Sqrt(edge/power)/2))):0;
            var rooms=sounds.Rooms;
            var line=new StringBuilder(FormattableString.Invariant(
                $"LOOK hull-audio {name}: mix {scene.Level:F1} dBFS peak {20*Mathf.Log10(peak+1e-6f):F1} centre {scene.Bright:F0} Hz voices {sounds.Playing}"));
            line.Append(" | rooms");
            for(int i=0;i<ShipAcoustics.Spaces;i++)
            {
                scene.Beds[i]=rooms.Bed((Space)i);
                if(scene.Beds[i]>0) line.Append(FormattableString.Invariant($" {(Space)i} {scene.Beds[i]:F3}"));
            }
            line.Append(rooms.Reverb.enabled
                ? FormattableString.Invariant($" tail {rooms.Reverb.decayTime:F2}s at {rooms.Reverb.reverbLevel/100:F0} dB") : " no tail");
            line.Append(" | machines");
            foreach(var machine in rooms.Machines)
            {
                if(!(machine.Gain>0)) continue;
                scene.Machines[machine.Name]=Mathf.Max(scene.Of(machine.Name),machine.Gain);
                scene.Tones[machine.Name]=machine.Tone;
                scene.Heard[machine.Name]=machine.Heard;
                line.Append(FormattableString.Invariant($" {machine.Name} {machine.Gain:F3}@{machine.Tone:F0}"));
            }
            var drive=sounds.Drive;
            (scene.Idle,scene.Intake,scene.Combustion,scene.Lift,scene.Structure)=
                (drive.Idle,drive.Intake,drive.Combustion,drive.Lift,drive.Structure);
            line.Append(FormattableString.Invariant(
                $" | drive turbine {(game.engines.isPlaying?game.engines.volume:0):F3} idle {drive.Idle:F3} intake {drive.Intake:F3} main {drive.Combustion:F3} lift {drive.Lift:F3} frame {drive.Structure:F3}"));
            var storm=game.weather.StormSound;
            line.Append(FormattableString.Invariant(
                $" | weather wind {storm.Wind.volume:F3} hull {storm.Hull.volume:F3} rain {storm.Rain.volume:F3} roof {storm.Roof.volume:F3} fans {game.weather.fans.volume:F3}"));
            line.Append(FormattableString.Invariant(
                $" | suit breath {sounds.Suit.Breath:F3} valve {sounds.Suit.Regulator:F3} cloth {sounds.Suit.Cloth:F3}"));
            line.Append(FormattableString.Invariant(
                $" | strain skin {rooms.Strain.Skin:F2} ticks {rooms.Strain.Ticks:F2}/s creaks {rooms.Strain.Creaks:F2}/s strikes {rooms.Strikes}"));
            Debug.Log(line.ToString());
            Save(name);
        }

        static void Save(string name)
        {
            if(string.IsNullOrEmpty(folder)) return;
            int rate=AudioSettings.outputSampleRate, bytes=heard.Count*2;
            using var file=new BinaryWriter(File.Create(Path.Combine(folder,"hull-"+name+".wav")));
            file.Write(Encoding.ASCII.GetBytes("RIFF"));
            file.Write(36+bytes);
            file.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            file.Write(16);
            file.Write((short)1);
            file.Write((short)2);
            file.Write(rate);
            file.Write(rate*4);
            file.Write((short)4);
            file.Write((short)16);
            file.Write(Encoding.ASCII.GetBytes("data"));
            file.Write(bytes);
            foreach(float sample in heard) file.Write((short)Mathf.Clamp(sample*32767,-32767,32767));
        }

        static void Stand(Vector3 feet,float yaw=0)
        {
            var body=game.GetComponent<CharacterController>();
            body.enabled=false;
            game.transform.position=feet;
            body.enabled=true;
            typeof(Expedition).GetField("yaw",Hidden).SetValue(game,yaw);
            typeof(Expedition).GetField("pitch",Hidden).SetValue(game,4f);
            game.Feet.Reset();
            Physics.SyncTransforms();
        }

        static void Sit(Expedition.Station station) =>
            typeof(Expedition).GetMethod("SetStation",Hidden).Invoke(game,new object[]{station});

        static Vector3 Ground(Vector3 p)
        {
            float best=float.PositiveInfinity;
            var point=p;
            foreach(var hit in Physics.RaycastAll(p+Vector3.up*30,Vector3.down,80,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                if(hit.collider is MeshCollider && hit.distance<best) { best=hit.distance; point=hit.point; }
            return point;
        }

        // Relations that hold for any recording, tested without a scene.
        static void Rules()
        {
            float Tail(Space space)=>ShipAcoustics.Decay(space,true);
            Require(Tail(Space.Hold)>2*Tail(Space.WetRoom) && Tail(Space.WetRoom)>1.4f*Tail(Space.Cabin) && Tail(Space.Cabin) is >.25f and <.6f,
                $"hold rings {Tail(Space.Hold):F2}s, wet room {Tail(Space.WetRoom):F2}s, cabin {Tail(Space.Cabin):F2}s");
            Require(ShipAcoustics.Wash(Space.Hold,true)>ShipAcoustics.Wash(Space.Cabin,true)+8,"steel returns more of a sound than upholstery");
            float open=ShipAcoustics.Path(1,1,1,true,out float clear), shut=ShipAcoustics.Path(.38f,1,1,true,out float muffled);
            float empty=ShipAcoustics.Path(1,1,0,true,out float bass), floating=ShipAcoustics.Path(1,1,0,false,out _);
            Require(open==1 && shut<.5f && empty is >0 and <.12f && floating==0 && clear>15000 && muffled<1500 && bass<200,
                "a door muffles, an empty room leaves only bass, and only through the boots");
            Span<float> share=stackalloc float[ShipAcoustics.Spaces];
            float before=0;
            for(int side=-1;side<=1;side+=2)
            {
                ShipAcoustics.Shares(new(0,1.6f,EngineeringDoor.PlaneFor(true)+side*.0005f),true,true,0,1,0,share);
                float sum=0;
                foreach(float s in share) sum+=s;
                Require(Mathf.Abs(sum-1)<.0001f && (side<0 || Mathf.Abs(share[(int)Space.Engineering]-before)<.01f),
                    $"crossing an open sill keeps the engineering share at {share[(int)Space.Engineering]:F2}");
                before=share[(int)Space.Engineering];
            }
            ShipAcoustics.Shares(new(0,1.6f,-5.4f),true,true,0,0,0,share);
            Require(share[(int)Space.Engineering]==0,"a closed door lends nothing");
            var idle=EngineFeedback.Layers(1,0,0,1,1,1,false);
            var load=EngineFeedback.Layers(1,1,0,1,1,1,false);
            var outside=EngineFeedback.Layers(1,1,0,1,1,1,true);
            var vacuum=EngineFeedback.Layers(1,1,0,0,0,1,false);
            var space=EngineFeedback.Layers(1,1,1,0,0,1,true);
            Require(idle.Idle>load.Idle && idle.Combustion==0 && load.Structure>3*idle.Structure,"the rotor whines at idle and the frame works under load");
            Require(outside.Combustion>3.5f*load.Combustion && outside.Structure==0,"the exhaust belongs outside and the frame inside");
            Require(vacuum.Structure>0 && vacuum.Idle==0 && vacuum.Intake==0 && vacuum.Combustion==0,"a vented cabin hears only the frame");
            Require(space.Idle==0 && space.Intake==0 && space.Combustion==0 && space.Lift==0 && space.Structure==0,"nothing crosses open space");
            Require(EngineFeedback.Layers(float.NaN,1,1,1,1,1,true).Combustion==0,"invalid drive state is silent");
            var hull=new ShipAcoustics.Stress();
            for(int i=0;i<200;i++) hull.Step(.1f,0,0,1,2,0,0);
            Require(hull.Ticks==0 && hull.Creaks==0,"a cold hull in a light breeze stays still");
            for(int i=0;i<200;i++) hull.Step(.1f,.9f,0,.2f,0,0,0);
            float hot=hull.Ticks;
            hull.Step(.1f,0,0,1,0,0,0);
            float early=hull.Ticks;
            for(int i=0;i<900;i++) hull.Step(.1f,0,0,1,0,0,0);
            Require(hot==0 && early>1.5f && hull.Ticks<.5f*early,$"cooling skin ticks {early:F1} times a second, then settles");
            hull.Step(.1f,0,0,1,20,0,0);
            Require(hull.Creaks>.05f,"a gale works the panels");
            var bag=new Takes("Ship/HullTick",6);
            AudioClip last=null;
            var seen=new HashSet<AudioClip>();
            for(int i=0;i<60;i++)
            {
                var clip=bag.Next();
                if(!clip || clip==last) throw new InvalidOperationException("Hull audio check failed: repeated take");
                seen.Add(last=clip);
            }
            Require(seen.Count==6,"every take is used and none repeats back to back");
        }

        public static IEnumerator Visit(Expedition expedition,string output)
        {
            game=expedition;
            sounds=game.sounds;
            folder=output;
            most=0;
            each=null;
            Rules();
            sounds.score=Array.Empty<AudioClip>();
            game.Settings=new FlightSettings { music=0 };
            float volume=AudioListener.volume;
            if(AudioSettings.GetConfiguration().speakerMode!=AudioSpeakerMode.Stereo || !AudioRenderer.Start())
                throw new InvalidOperationException("Stereo audio renderer unavailable");
            AudioListener.volume=game.Settings.volume;
            try
            {
                yield return Rooms();
                yield return Mechanisms();
                yield return Weather();
                if(game.CargoRamp!=null) yield return Trike();
                yield return Drives();
                yield return Suit();
                Settings();
                Require(most<=VesselAudio.Voices,$"at most {most} voices at once");
            }
            finally
            {
                Press();
                AudioListener.volume=volume;
                AudioRenderer.Stop();
            }
        }

        static readonly Vector3 Salon=new(0,.05f,3), Helm=new(0,.05f,8.7f), Washroom=new(-2.2f,.05f,-4.1f),
            Aisle=new(0,.06f,-7.4f), Bay=new(.7f,.05f,-13.2f);

        static IEnumerator Rooms()
        {
            Scene salon=new(), helm=new(), wet=new(), aisle=new(), hold=new();
            // Weather is another system. Mute it, not its gains, while the ship
            // is measured, or a breeze on the hull would set every floor.
            var storm=game.weather.StormSound;
            void Mute(bool quietly)
            {
                foreach(var voice in new[]{storm.Wind,storm.Rain,storm.Roof,storm.Hull,storm.Gust,storm.Thunder}) voice.mute=quietly;
            }
            Mute(true);
            Stand(Salon);
            // A batch run opens in a storm. Let its last gusts leave the hull.
            yield return Frames(30);
            int quiet=sounds.Rooms.Strikes;
            yield return Listen("salon",salon);
            Require(sounds.Rooms.Strikes==quiet,"nothing knocks on a hull at rest in fair weather");
            Stand(Helm);
            yield return Listen("flight-deck",helm);
            Stand(Washroom,90);
            yield return Listen("wet-room",wet);
            Stand(Aisle);
            yield return Listen("engineering",aisle);
            bool freighter=game.CargoRamp!=null;
            if(freighter)
            {
                Stand(Bay);
                yield return Listen("hold",hold);
            }
            void Own(Scene scene,Space space)
            {
                for(int i=0;i<ShipAcoustics.Spaces;i++)
                    if(i!=(int)space && scene.Beds[i]>.2f*scene.Beds[(int)space])
                        throw new InvalidOperationException($"Hull audio check failed: {(Space)i} heard in {space}");
                Require(scene.Beds[(int)space]>.05f,$"{space} has its own bed");
            }
            Own(salon,Space.Cabin);
            Own(helm,Space.Deck);
            Own(wet,Space.WetRoom);
            Own(aisle,Space.Engineering);
            if(freighter) Own(hold,Space.Hold);
            Require(salon.Of("Supply grille")>.1f && salon.Of("Cold store")>.05f && aisle.Of("Cold store")<.5f*salon.Of("Cold store"),
                "ventilation and the cold store belong to the cabin");
            Require(helm.Of("Displays")>.05f && aisle.Of("Displays")<.5f*helm.Of("Displays"),"instrument fans stay with the instruments");
            Require(aisle.Of("Coolant pump")>1.9f*salon.Of("Coolant pump") || freighter && hold.Of("Coolant pump")>1.9f*salon.Of("Coolant pump"),
                "the coolant pump is loud beside the core and shut away from the salon");
            Require((freighter?hold:aisle).Level>salon.Level+2,"the machinery space is louder than the salon");

            // Open the door and the same place changes.
            Stand(new(0,.05f,-4.9f),180);
            yield return Listen("lobby-shut",new Scene());
            float shut=sounds.Rooms.Share(Space.Engineering);
            game.Bay.Door.Toggle();
            var ajar=new Scene();
            yield return Listen("lobby-open",ajar);
            Require(shut==0 && sounds.Rooms.Share(Space.Engineering)>.1f,"an open door lends the lobby some of engineering");
            game.Bay.Door.Toggle();

            // Switches and the bus reach the sound at once.
            Stand(Salon);
            yield return Frames(20);
            game.systems.Toggle("Ventilation");
            var still=new Scene();
            yield return Listen("fans-off",still);
            Require(still.Of("Supply grille")==0 && still.Of("Cold store")>0,"stopping the fans leaves the cold store running");
            game.systems.Toggle("Ventilation");
            var energy=typeof(PowerSupply).GetField("energy",Hidden);
            object charge=energy.GetValue(game.Power);
            bool core=game.Power.Reactor?.Enabled==true;
            if(core) game.Power.Reactor.TogglePower();
            energy.SetValue(game.Power,0d);
            game.systems.Apply();
            var dead=new Scene();
            yield return Listen("dead-bus",dead,80);
            Require(dead.Machines.Count==0 && Array.TrueForAll(dead.Beds,b=>b==0),"a dead bus takes every machine and room tone with it");
            Require(dead.Level<salon.Level-20,$"the dead ship is {salon.Level-dead.Level:F0} dB quieter");
            energy.SetValue(game.Power,charge);
            if(core) game.Power.Reactor.TogglePower();
            game.systems.Apply();

            // Take the air away and only the deck still speaks.
            var place=freighter?Bay:Aisle;
            Stand(place);
            game.systems.Toggle("Ventilation"); // Or the pumps refill it.
            each=()=>game.Atmosphere.Reset(0,0);
            yield return Frames(2);
            // This measures the room, not the startled breath.
            game.Visor.Lungs=default;
            var vented=new Scene();
            yield return Listen("depressurised",vented,80);
            each=null;
            game.systems.Toggle("Ventilation");
            game.Atmosphere.Reset(101.3f,100);
            var full=freighter?hold:aisle;
            Require(Array.TrueForAll(vented.Beds,b=>b==0) && !sounds.Rooms.Reverb.enabled,"no air, no room");
            Require(vented.Of("Coolant pump") is > 0 && vented.Of("Coolant pump")<.15f*full.Of("Coolant pump") && vented.Tones["Coolant pump"]<200,
                $"the pump still reaches the boots at {vented.Of("Coolant pump"):F3} below 200 Hz");
            Require(vented.Level<full.Level-8,$"venting drops the mix by {full.Level-vented.Level:F0} dB");
            yield return Frames(60);
            Mute(false);

            // The hatch never plays the same take twice running.
            var used=new HashSet<AudioClip>();
            AudioClip last=null;
            for(int i=0;i<4;i++)
            {
                sounds.Hatch(true);
                Require(sounds.hatchOpen && sounds.hatchOpen!=last && Array.Exists(sounds.GetComponents<AudioSource>(),v=>v.clip==sounds.hatchOpen && v.isPlaying),
                    $"hatch take {sounds.hatchOpen.name} plays");
                used.Add(last=sounds.hatchOpen);
                yield return Frames(12);
            }
            Require(used.Count==3,"the hatch has three takes");
        }

        // Moving parts are heard because they move, through the voices that
        // the ship owns, each from its own recordings.
        static IEnumerator Mechanisms()
        {
            var owned=(List<AudioSource>)typeof(VesselAudio).GetField("owned",Hidden).GetValue(sounds);
            bool Playing(string clip)=>owned.Exists(v=>v && v.isPlaying && v.volume>0 && v.clip && v.clip.name.StartsWith(clip));
            var handling=(AudioSource)typeof(VesselAudio).GetField("handling",Hidden).GetValue(sounds);
            Stand(Washroom,90);
            yield return Frames(20);
            game.systems.Toggle("Flush");
            yield return Frames(6);
            Require(Playing("Flush"),"the vacuum head flushes");
            game.joinery.SetWet(true);
            yield return Frames(3);
            Require(handling.isPlaying,"the wet room partition runs on its own rollers");
            yield return Frames(60);
            game.joinery.SetWet(false);
            yield return Frames(60);
            Require(!handling.isPlaying,"and stops");
            sounds.Locker(true);
            sounds.Cargo(true);
            yield return Frames(2);
            Require(handling.isPlaying,"lockers and cargo clamps have hands on them");
            Stand(new(0,.05f,-4),90);
            yield return Frames(10);
            var stowed=game.steps.Deployment;
            game.steps.Toggle();
            // The recording lasts under a quarter of a second.
            yield return Frames(4);
            Require(stowed==1 && Playing("StairsIn"),"the boarding stair folds with a motor");
            yield return Frames(60);
            game.steps.Toggle();
            yield return Frames(8);
            Require(Playing("StairsOut"),"and unfolds with another");
            yield return Frames(60);
            if(game.CargoRamp!=null)
            {
                Stand(Bay,180);
                yield return Frames(10);
                Require(game.ToggleCargoRamp(),"the ramp accepts its button");
                yield return Frames(30);
                Require(Playing("RampDown"),"the ramp lowers");
                game.ToggleCargoRamp();
                yield return Frames(6);
                Require(Playing("RampUp"),"reversing it changes the stroke");
                for(int i=0;i<200 && !game.CargoRamp.Safe;i++) yield return Frames(1);
                yield return Frames(2);
                Require(game.CargoRamp.Safe && Playing("RampLock"),"and the locks drive home");
            }
            Stand(Salon,180);
            yield return Frames(10);
            float cloth=0;
            Press(Key.W);
            for(int i=0;i<50;i++)
            {
                yield return Frames(1);
                cloth=Mathf.Max(cloth,sounds.Suit.Cloth);
            }
            Press();
            Require(cloth>.02f,$"the suit rubs at {cloth:F3} on the move");
            yield return Frames(40);
        }

        static IEnumerator Weather()
        {
            Scene screen=new(), salon=new(), steel=new(), out_=new(), dry=new();
            Stand(Helm);
            // Creaks and the phase of each loop move a short sample by 2 dB.
            yield return Listen("clear-deck",dry,55,360);
            Require(dry.Of("Rain on windscreen")==0,"no rain, no rain on the glass");
            Require(game.weather.DebugPanel.Set(game,WeatherPreset.Squall),"squall over the ship");
            for(int i=0;i<900 && game.weather.Airflow.Rain<.35f;i++) yield return Frames(1);
            float rain=game.weather.Airflow.Rain;
            Require(rain>.2f,$"rain at {rain:P0}");
            Stand(Helm);
            yield return Listen("rain-deck",screen,55,360);
            Stand(new(-1.6f,.05f,.4f));
            yield return Listen("rain-salon",salon);
            Require(screen.Of("Rain on windscreen")>.15f*StormAudio.Bed && screen.Level>dry.Level+1.5f,"rain drums on the windscreen overhead");
            Require(screen.Level>salon.Level+1,"and is softer under the lined salon roof");
            if(game.CargoRamp!=null)
            {
                Stand(Bay);
                yield return Listen("rain-hold",steel);
                Require(steel.Of("Rain on hold")>.15f*StormAudio.Bed && steel.Heard["Rain on hold"]>9*steel.Heard.GetValueOrDefault("Rain on windscreen"),"the hold hears its own steel roof");
            }
            Stand(Ground(new(15,0,-4))+Vector3.up*.05f);
            yield return Listen("rain-outside",out_);
            Require(out_.Of("Rain on windscreen")==0 && out_.Of("Rain on hold")==0 && !sounds.Rooms.Reverb.enabled,"no roof overhead outside");
            Require(game.weather.DebugPanel.Set(game,WeatherPreset.Clear),"clear again");
            for(int i=0;i<900 && game.weather.Airflow.Rain>.02f;i++) yield return Frames(1);
        }

        static IEnumerator Drives()
        {
            Scene cold=new(), deck=new(), aisle=new(), lawn=new(), astern=new();
            Sit(Expedition.Station.Walking);
            Stand(Helm);
            yield return Listen("drive-off",cold,40);
            Require(cold.Idle==0 && cold.Structure==0,"a cold drive is silent");
            Sit(Expedition.Station.Helm);
            game.HelmAction("Engine");
            yield return Frames(100);
            yield return Listen("idle-helm",deck,20);
            Sit(Expedition.Station.Walking);
            Stand(Aisle);
            yield return Listen("idle-engineering",aisle);
            Stand(Ground(new(8,0,-7))+Vector3.up*.05f,-90);
            yield return Listen("idle-outside",lawn);
            Stand(Ground(new(3,0,-21))+Vector3.up*.05f);
            yield return Listen("idle-astern",astern);
            Require(aisle.Idle>1.9f*deck.Idle && deck.Structure>0 && lawn.Structure==0 && lawn.Intake>0,
                "an idling rotor is beside you in engineering, behind a door at the helm and in the open air outside");

            Scene hover=new(), climb=new(), chase=new(), orbit=new(), eva=new();
            Stand(Helm);
            Sit(Expedition.Station.Helm);
            yield return Frames(4);
            game.SetThrottle(.36f);
            yield return Tap(Key.H);
            yield return Frames(20);
            Press(Key.Space);
            yield return Frames(60);
            Press();
            yield return Listen("hover-helm",hover);
            Require(game.Hovering && hover.Lift>0 && hover.Structure>deck.Structure*1.4f,"lift jets load the frame");
            int strikes=sounds.Rooms.Strikes;
            // Come down again, and let the legs take the weight.
            Press(Key.C);
            for(int i=0;i<900 && game.Hovering;i++) yield return Frames(1);
            Press();
            Require(!game.Hovering && !game.Lost,"landed");
            var down=new Scene();
            yield return Listen("touchdown",down,12,150);
            Require(sounds.Rooms.Strikes>strikes+1 && sounds.Rooms.Strain.Skin>.01f,
                $"the gear settles and the hull ticks, {sounds.Rooms.Strikes-strikes} strikes");
            game.SetThrottle(.36f);
            yield return Tap(Key.H);
            yield return Frames(20);
            Press(Key.Space);
            yield return Frames(75);
            Press();
            game.SetThrottle(.9f);
            yield return Frames(20);
            yield return Listen("thrust-helm",climb,70);
            yield return Tap(Key.V);
            Require(game.Exterior,"exterior view");
            yield return Listen("thrust-chase",chase);
            yield return Tap(Key.V);
            Require(climb.Structure>hover.Structure && climb.Combustion<.3f*chase.Combustion && chase.Structure==0 && chase.Combustion>.2f,
                "full thrust is felt aboard and heard behind the ship");
            Require(climb.Level<-6 && chase.Level<-6,"full thrust leaves headroom");
            game.Local.ManualEntry(130000,game.SurfaceAngle,900);
            yield return Frames(30);
            game.SetThrottle(.9f);
            yield return Listen("thrust-space",orbit,80);
            yield return Tap(Key.V);
            yield return Listen("space-chase",eva);
            yield return Tap(Key.V);
            Require(orbit.Structure>.1f && orbit.Intake==0 && orbit.Combustion==0,"in a vacuum the exhaust is only a tremor in the frame");
            Require(eva.Structure==0 && eva.Combustion==0 && eva.Idle==0 && eva.Level<-60,$"and nothing at all from outside, {eva.Level:F0} dBFS");
            game.HelmAction("Engine");
            yield return Frames(110);
            Sit(Expedition.Station.Walking);
            Stand(Salon);
            yield return Frames(30);
        }

        static IEnumerator Suit()
        {
            var suit=sounds.Suit;
            float effort=0,visor=1;
            var work=typeof(Respiration).GetProperty("Effort",Hidden);
            var worn=typeof(Visor).GetProperty("Worn",Hidden);
            // The wearer's own lungs drive the sound. Hold how hard they work
            // and whether the glass is closed, and leave the rhythm to them.
            void Lungs()
            {
                object lungs=game.Visor.Lungs;
                work.SetValue(lungs,effort);
                game.Visor.Lungs=(Respiration)lungs;
                worn.SetValue(game.Visor,visor);
            }
            each=Lungs;
            float peak=0,valve=0;
            var clips=new HashSet<string>();
            int matched=0,total=0;
            void Track()
            {
                Lungs();
                peak=Mathf.Max(peak,suit.Breath);
                valve=Mathf.Max(valve,suit.Regulator);
                if(!suit.Current || !(suit.Breath>.01f)) return;
                clips.Add(suit.Current.name);
                total++;
                if(suit.Current.name.StartsWith("Inhale")==suit.Inhaling) matched++;
            }
            IEnumerator Breathing(string name,float work,float glass,int frames)
            {
                effort=work;
                visor=glass;
                each=Lungs;
                yield return Frames(20);
                peak=valve=0;
                clips.Clear();
                each=Track;
                yield return Listen(name,new Scene(),frames,140);
                Debug.Log(FormattableString.Invariant($"LOOK hull-audio {name}: breath peak {peak:F3} valve peak {valve:F3} takes {string.Join(" ",clips)}"));
            }
            yield return Breathing("breath-rest",0,1,150);
            float rest=peak;
            Require(rest>.05f && clips.Contains("InhaleRest1")|clips.Contains("InhaleRest2")|clips.Contains("InhaleRest3") && valve==0,
                "resting breath behind the glass, no demand valve on cabin air");
            yield return Breathing("breath-sprint",1,1,60);
            float hard=peak;
            Require(hard>1.4f*rest && clips.Contains("ExhaleHard1")|clips.Contains("ExhaleHard2")|clips.Contains("ExhaleHard3"),
                $"a sprint breathes harder, {hard:F3} against {rest:F3}");
            yield return Breathing("breath-open",0,0,60);
            Require(peak<.02f,"calm breath is not heard without the helmet");
            each=null;

            // On the bottle, then nearly out of it.
            var supply=typeof(Expedition).GetField("suitSeconds",Hidden);
            object bottle=supply.GetValue(game);
            game.Atmosphere.Reset(20,10);
            game.systems.Toggle("Ventilation");
            game.LifeSupport(.01f);
            Require(game.OnSuit,"cabin air is spent");
            yield return Breathing("breath-bottle",.3f,1,60);
            Require(valve>.03f,$"the demand valve opens at {valve:F3}");
            supply.SetValue(game,20d);
            yield return Breathing("breath-low-air",.3f,1,60);
            Require(clips.Contains("InhaleStrain1")|clips.Contains("InhaleStrain2")|clips.Contains("InhaleStrain3"),"a starved valve strains the breath");
            Require(matched>.93f*total,$"takes follow the lungs in {matched} of {total} frames");
            supply.SetValue(game,bottle);
            game.systems.Toggle("Ventilation");
            game.Atmosphere.Reset(101.3f,100);
            each=null;
            yield return Frames(20);

            // Every layer must run without touching the heap.
            Lungs();
            for(int i=0;i<3;i++) { sounds.Rooms.Tick(.016f); sounds.Drive.Tick(.016f); suit.Tick(.016f); }
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<200;i++)
            {
                suit.Breathe(i%40/40f,.4f,.5f,1);
                sounds.Rooms.Tick(.016f);
                sounds.Drive.Tick(.016f);
                suit.Tick(.016f);
            }
            long used=GC.GetAllocatedBytesForCurrentThread()-before;
            Require(used==0,$"{used} bytes allocated in 200 frames");
        }

        static IEnumerator Trike()
        {
            var model=game.Trike.Model;
            var root=model.Root;
            var (home,facing)=(root.position,root.rotation);
            Stand(new(1,.05f,-13.4f),-90);
            var audio=new TrikeAudio(game,model);
            float speed=0,throttle=0;
            bool on=true;
            each=()=>audio.Tick(on,speed,throttle,false,false,Time.deltaTime);
            yield return Listen("trike-idle",new Scene());
            float idle=audio.Whine,parked=audio.Tread;
            speed=2.2f;
            throttle=1;
            yield return Listen("trike-deck",new Scene());
            Require(parked==0 && audio.Tread>0 && audio.Whine>2*idle && audio.Surface=="Deck",
                $"on the deck plate the inverter bites from {idle:F3} to {audio.Whine:F3} and the tyres roll at {audio.Tread:F3}");
            var surfaces=new HashSet<string>();
            speed=8;
            for(int i=0;i<14 && surfaces.Count<2;i++)
            {
                var spot=Ground(new(12+4*i,0,-6-3*(i%4)));
                root.SetPositionAndRotation(spot,Quaternion.identity);
                Stand(spot+new Vector3(2,.05f,0),-90);
                yield return Frames(14);
                if(surfaces.Add(audio.Surface)) yield return Listen("trike-"+audio.Surface.ToLowerInvariant(),new Scene(),20,60);
            }
            Require(!surfaces.Contains("Deck") && surfaces.Count>0,"terrain under the wheels: "+string.Join(", ",surfaces));
            int knocks=audio.Knocks;
            var level=root.position;
            for(int i=0;i<30;i++)
            {
                root.position=level+Vector3.up*(i%10==5?.09f:0);
                yield return Frames(1);
            }
            Require(audio.Knocks>knocks,$"{audio.Knocks-knocks} suspension knocks over a rough patch");
            speed=throttle=0;
            on=false;
            yield return Frames(50);
            Require(audio.Tread==0 && audio.Whine==0,"parked and off is silent");
            each=null;
            audio.Stop();
            root.SetPositionAndRotation(home,facing);
            Stand(Salon);
            yield return Frames(30);
        }

        static void Settings()
        {
            var chosen=game.Settings;
            game.Settings=new FlightSettings { ambience=0, cues=0, engine=0, music=0 };
            for(int i=0;i<120;i++) sounds.Rooms.Tick(.03f);
            for(int i=0;i<120;i++) sounds.Drive.Tick(.03f);
            bool silent=Mathf.Max(sounds.Drive.Idle,sounds.Drive.Structure)==0;
            foreach(var machine in sounds.Rooms.Machines) silent&=machine.Gain==0;
            for(int i=0;i<ShipAcoustics.Spaces;i++) silent&=sounds.Rooms.Bed((Space)i)==0;
            Require(silent,"the sliders reach every layer");
            game.Settings=chosen;
            sounds.Rooms.Tick(.5f);
            sounds.enabled=false;
            Require(!Array.Exists(sounds.GetComponentsInChildren<AudioSource>(),v=>v.isPlaying && v.outputAudioMixerGroup==null && v.clip && v.clip.name.StartsWith("Room")) &&
                !sounds.Rooms.Reverb.enabled,"losing the ship stops the rooms");
            sounds.enabled=true;
        }
    }
}
#endif

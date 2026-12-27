using UnityEngine;

namespace Heliopause
{
    // Five layers around the shared turbine loop. The rotor, the intake, the
    // main and lift exhausts are separate places on the ship, so walking
    // around an idling hull changes what is heard. The frame has no place.
    internal sealed class DriveVoices
    {
        sealed class Layer
        {
            readonly AudioSource source;
            readonly AudioLowPassFilter filter;
            readonly float wide;
            float level, heard, pitch=1, tone=400;
            internal float Gain => source.isPlaying ? source.volume : 0;

            internal Layer(VesselAudio owner,Transform frame,string name,string clip,float near,float wide)
            {
                this.wide=wide;
                var child=new GameObject(name+" audio");
                child.transform.SetParent(frame,false);
                source=owner.Own(child.AddComponent<AudioSource>());
                source.playOnAwake=false;
                source.loop=true;
                source.volume=0;
                source.spatialBlend=near>0?1:0;
                source.dopplerLevel=0;
                source.spread=70;
                source.minDistance=Mathf.Max(.1f,near);
                source.maxDistance=600;
                source.priority=90;
                source.clip=Resources.Load<AudioClip>("Ship/"+clip);
                filter=child.AddComponent<AudioLowPassFilter>();
                filter.cutoffFrequency=tone;
            }

            // The nearest point of a row of nozzles or cowls.
            internal void Tick(Vector3 at,Vector3 ear,float gain,float speed,float cutoff,float dt,bool aboard,float since)
            {
                if(!source.clip) return;
                // Nobody can rest beside a machine that never lets up.
                gain=aboard ? EngineFeedback.Settle(ref heard,gain,dt,since) : gain;
                at.x=Mathf.Clamp(ear.x,-wide,wide);
                source.transform.localPosition=at;
                float fade=1-Mathf.Exp(-9*dt);
                level=Mathf.Lerp(level,gain,fade);
                pitch=Mathf.Lerp(pitch,speed,fade);
                tone=Mathf.Lerp(tone,Mathf.Clamp(cutoff,60,22000),fade);
                if(gain<=0 && level<.0008f)
                {
                    level=0;
                    if(source.isPlaying) source.Stop();
                    return;
                }
                source.volume=level;
                source.pitch=pitch;
                filter.cutoffFrequency=tone;
                if(!source.isPlaying) source.Play();
            }

            internal void Stop()
            {
                level=0;
                if(source) source.Stop();
            }
        }

        readonly Expedition game;
        readonly VesselAudio owner;
        readonly Transform ship;
        readonly Layer idle,intake,combustion,lift,frame;
        readonly AudioSource valve;
        readonly AudioLowPassFilter valveTone;
        readonly Takes valves=new("Ship/Thruster",4);
        readonly bool kestrel;
        readonly Vector3 exit; // of the outer starboard bell
        Vector3 held;
        float rest;

        internal float Idle => idle.Gain;
        internal float Intake => intake.Gain;
        internal float Combustion => combustion.Gain;
        internal float Lift => lift.Gain;
        internal float Structure => frame.Gain;

        internal DriveVoices(Expedition game,VesselAudio owner)
        {
            this.game=game;
            this.owner=owner;
            kestrel=game.Model;
            ship=game.weather.transform;
            float beam=kestrel?1.48f:.4f;
            exit=kestrel?KestrelDrives.Outlet(3,Sounder.Active):new(DriveLayout.Outer,1.45f,DriveLayout.Exit);
            idle=new(owner,ship,"Drive rotor","DriveIdle",1.6f,beam);
            intake=new(owner,ship,"Drive intake","DriveIntake",4,kestrel?4.6f:2.4f);
            combustion=new(owner,ship,"Main exhaust","DriveCombustion",7,exit.x);
            lift=new(owner,ship,"Lift exhaust","DriveCombustion",5,2.2f);
            frame=new(owner,ship,"Drive frame","DriveFrame",0,0);
            var child=new GameObject("Thruster valve audio");
            child.transform.SetParent(ship,false);
            valve=owner.Own(child.AddComponent<AudioSource>());
            valve.playOnAwake=false;
            valve.spatialBlend=1;
            valve.dopplerLevel=0;
            valve.spread=70;
            valve.minDistance=5;
            valve.maxDistance=600;
            valveTone=child.AddComponent<AudioLowPassFilter>();
        }

        internal void Tick(float dt)
        {
            if(!(dt>0)) return;
            var ear=ship.InverseTransformPoint(game.eyes.transform.position);
            bool outside=game.Exterior || game.Outside;
            float density=game.InOrbit?0:Squall.DensityAt(game.Altitude), pressure=game.damage.Pressure/101.3f;
            float spool=DriveResponse.Pressure(game.EngineSpool), output=game.Output;
            var wash=game.weather.exhaust;
            var mix=EngineFeedback.Layers(spool,wash.MainDrive,wash.LiftDrive,density,pressure,
                VesselAudio.ThroughDoors(game,ShipAir.Room.Engineering),outside);
            // A transfer unloads the drive, matching the shared turbine.
            // A home stops the whine of the rotor. The jets still shake its panels.
            var home=game.Passage;
            float power=game.Settings.engine*(game.Route.Active?.14f:1), master=power*home.Gain, jets=power*home.Rumble;
            float open=Mathf.Min(home.Cutoff,18000*Mathf.Sqrt(Mathf.Clamp01(density))), shell=Mathf.Lerp(220,620,Mathf.Clamp01(pressure));
            float room=outside?open:150*Mathf.Pow(90,mix.Idle);
            idle.Tick(new(0,1.03f,kestrel?-7.7f:-7),ear,.24f*master*mix.Idle,.72f+.34f*spool+.16f*output,room,dt,!outside,game.Aboard);
            intake.Tick(new(0,1.5f,kestrel?-6.1f:-5),ear,.62f*master*mix.Intake,.78f+.42f*output,outside?open:shell,dt,!outside,game.Aboard);
            // The jet radiates aft. Ahead of the wing the hull shades it.
            float astern=outside?Mathf.Lerp(.42f,1,Mathf.InverseLerp(10,-16,ear.z)):1;
            combustion.Tick(new(0,exit.y,exit.z),ear,jets*mix.Combustion*astern,.84f+.26f*output,outside?open:shell,dt,!outside,game.Aboard);
            lift.Tick(new(0,-1,-1),ear,.82f*jets*mix.Lift,.70f+.18f*output,outside?open:shell,dt,!outside,game.Aboard);
            frame.Tick(default,default,.62f*master*mix.Structure,.80f+.32f*output,Mathf.Lerp(260,900,output),dt,!outside,game.Aboard);
            Valves(master,density,pressure,outside,dt);
        }

        // Cold gas valves are sudden. Each fresh command knocks once at the
        // jets that fired, and the frame carries the knock even in a vacuum.
        void Valves(float master,float density,float pressure,bool outside,float dt)
        {
            rest-=dt;
            if(!game.DriveReady || !(game.InOrbit || game.Hovering || game.Waterborne))
            {
                held=default;
                return;
            }
            var ask=new Vector3(game.Torque.x+game.Translation.x,game.Torque.y,game.RollTorque);
            var change=ask-held;
            held=Vector3.Lerp(held,ask,1-Mathf.Exp(-dt/.12f));
            if(rest>0 || change.sqrMagnitude<.09f || owner.Playing>=VesselAudio.Voices) return;
            float gain=.34f*master*Mathf.Clamp01(change.magnitude)*
                (outside?Mathf.Sqrt(Mathf.Clamp01(density)):Mathf.Lerp(.5f,.8f,Mathf.Clamp01(pressure)));
            if(gain<.004f) return;
            rest=.17f;
            float side=change.x+change.z>0?-1:1;
            valve.transform.localPosition=Mathf.Abs(change.z)>Mathf.Abs(change.x)?new(1.5f*side,2.5f,9.7f):
                Mathf.Abs(change.y)>Mathf.Abs(change.x)?new(4.2f*side,1.2f,-9.4f):new(3.3f*side,0,8.7f);
            valveTone.cutoffFrequency=outside?Mathf.Min(16000,game.Passage.Cutoff):Mathf.Lerp(480,1500,Mathf.Clamp01(pressure));
            valve.clip=valves.Next();
            valve.pitch=.94f+.12f*Mathf.Repeat(Time.time*7.3f,1);
            valve.volume=gain;
            valve.Play();
        }

        internal void Stop()
        {
            foreach(var layer in new[]{idle,intake,combustion,lift,frame}) layer.Stop();
            if(valve) valve.Stop();
        }
    }
}

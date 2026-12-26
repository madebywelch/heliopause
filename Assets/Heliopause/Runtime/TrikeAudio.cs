using UnityEngine;

namespace Heliopause
{
    // Follow both a local drivetrain and a replicated one. Motor speed
    // controls pitch, while electrical load has a separate, faster attack.
    internal sealed class TrikeAudio
    {
        readonly Expedition game;
        readonly AudioSource motor,load,switching,connector;
        readonly AudioClip start,stop,attach,release;
        readonly bool local;
        bool observed, powered, connected;
        float rotation,torque,spin;

        internal TrikeAudio(Expedition game,TrikeModel model)
        {
            this.game=game;
            local=game.Trike?.Model==model;
            var axle=new GameObject("Rear axle audio").transform;
            axle.SetParent(model.Root,false);
            axle.localPosition=new Vector3(0,.29f,-TrikeModel.HalfBase);
            motor=Voice(axle,"TrikeMotor");
            load=Voice(axle,"TrikeLoad");
            switching=Voice(axle);
            connector=Voice(model.AirPort);
            // The rider hears the second half of the dry-break fitting
            // through their suit, even at the far end of the hose.
            if(local) connector.spatialBlend=.22f;
            start=Resources.Load<AudioClip>("Flight/TrikeStart");
            stop=Resources.Load<AudioClip>("Flight/TrikeStop");
            attach=Resources.Load<AudioClip>("Flight/OxygenLock");
            release=Resources.Load<AudioClip>("Flight/OxygenRelease");
        }

        static AudioSource Voice(Transform at,string loop=null)
        {
            var source=at.gameObject.AddComponent<AudioSource>();
            source.playOnAwake=false;
            source.spatialBlend=1;
            source.dopplerLevel=0;
            source.minDistance=2;
            source.maxDistance=40;
            source.volume=0;
            source.loop=loop!=null;
            if(loop!=null) source.clip=Resources.Load<AudioClip>("Flight/"+loop);
            return source;
        }

        static void Cue(AudioSource source,AudioClip clip)
        {
            if(!clip || source.volume==0) return;
            source.clip=clip;
            source.Play();
        }

        static void Loop(AudioSource source,float gain,float pitch)
        {
            if(!source.clip) return;
            source.pitch=pitch;
            source.volume=gain;
            if(gain>0)
            {
                if(!source.isPlaying) source.Play();
            }
            else if(source.isPlaying) source.Stop();
        }

        internal void Tick(bool on,float speed,float throttle,bool attached,bool riding,float dt,bool loaded=false)
        {
            if(game.Paused || AudioListener.pause || !(dt>0) || !float.IsFinite(dt)) return;
            if(game.Lost || !motor || !motor.isActiveAndEnabled || !float.IsFinite(speed) || !float.IsFinite(throttle))
            {
                Stop();
                return;
            }
            if(!powered && !on && !connected && !attached && spin==0 &&
                !switching.isPlaying && !connector.isPlaying)
            {
                observed=true;
                return;
            }

            var settings=game.Settings;
            var axle=motor.transform.position;
            float distance=(axle-game.eyes.transform.position).magnitude;
            float air=Mathf.Sqrt(Mathf.Clamp01(Squall.DensityAt(game.Altitude)));
            float path=riding ? Mathf.Lerp(.34f,1,air) : air;
            if(!riding && !game.Outside && !game.Exterior)
                path*=KestrelWalk.Outside(axle,true) ? Mathf.Lerp(.14f,1,StormAudio.Aperture(game))
                    : VesselAudio.ThroughDoors(game,ShipAir.Room.Cargo);
            path*=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(25,40,distance));
            float drive=path*settings.engine;
            switching.volume=.54f*drive;
            connector.volume=.61f*settings.cues*(local?1:path);

            // A proxy appearing at range must not replay old switches.
            if(observed)
            {
                if(powered!=on) Cue(switching,on?start:stop);
                if(connected!=attached) Cue(connector,attached?attach:release);
            }
            observed=true;
            powered=on;
            connected=attached;

            float rpm=EngineFeedback.TrikeRev(speed,throttle);
            rotation=Mathf.Lerp(rotation,on?rpm:0,1-Mathf.Exp(-7*dt));
            float demand=Mathf.Clamp01(Mathf.Abs(throttle))*(loaded?1:.8f);
            torque=Mathf.Lerp(torque,on?demand:0,1-Mathf.Exp(-13*dt));
            spin=Mathf.MoveTowards(spin,on?1:0,dt*(on?2.8f:1.9f));
            Loop(motor,drive*spin*(.19f+.23f*rotation),.72f+.88f*rotation);
            Loop(load,drive*spin*(.26f*torque+.11f*rotation),.67f+1.1f*rotation);
        }

        internal void Stop()
        {
            if(!observed) return;
            observed=powered=connected=false;
            rotation=torque=spin=0;
            if(motor) motor.Stop();
            if(load) load.Stop();
            if(switching) switching.Stop();
            if(connector) connector.Stop();
        }
    }
}

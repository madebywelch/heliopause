using UnityEngine;

namespace Heliopause
{
    // Beside the living tone of the ship there are only the jets, for whoever stands
    // outside, and in space the knock of the thrusters, the answer to the pilot's hand.
    internal sealed class DriveVoices
    {
        readonly Expedition game;
        readonly VesselAudio owner;
        readonly Transform ship;
        readonly AudioSource roar;
        readonly AudioLowPassFilter roarTone;
        readonly AudioSource valve;
        readonly AudioLowPassFilter valveTone;
        readonly Takes valves=new("Ship/Thruster",4);
        readonly Vector3 exit; // of the outer starboard bell
        Vector3 held;
        float rest;

        internal DriveVoices(Expedition game,VesselAudio owner)
        {
            this.game=game;
            this.owner=owner;
            ship=game.weather.transform;
            exit=game.Model?Fleet.Active.Outermost.Point:new(DriveLayout.Outer,1.45f,DriveLayout.Exit);
            AudioSource Voice(string name,float near,out AudioLowPassFilter tone)
            {
                var child=new GameObject(name);
                child.transform.SetParent(ship,false);
                var source=owner.Own(child.AddComponent<AudioSource>());
                source.playOnAwake=false;
                source.volume=0;
                source.spatialBlend=1;
                source.dopplerLevel=0;
                source.spread=70;
                source.minDistance=near;
                source.maxDistance=600;
                tone=child.AddComponent<AudioLowPassFilter>();
                return source;
            }
            roar=Voice("Jet audio",7,out roarTone);
            roar.loop=true;
            roar.clip=Resources.Load<AudioClip>("Ship/DriveCombustion");
            valve=Voice("Thruster valve audio",5,out valveTone);
        }

        internal void Tick(float dt)
        {
            if(!(dt>0)) return;
            var ear=ship.InverseTransformPoint(game.eyes.transform.position);
            bool outside=game.Exterior || game.Outside;
            float density=game.InOrbit?0:Mathf.Clamp01(Squall.DensityAt(game.Altitude)), pressure=game.damage.Pressure/101.3f;
            var wash=game.weather.exhaust;
            var home=game.Passage;
            float power=game.Route.Active ? 0 : game.Settings.engine*owner.Others*owner.Yield;
            // The main jet leaves astern, the lift jets under the belly. The louder one
            // is the roar. A home keeps out the whine, but the jets shake its panels.
            float main=Mathf.Clamp01(wash.MainDrive), lift=.82f*Mathf.Clamp01(wash.LiftDrive);
            var at=lift>main ? new Vector3(Mathf.Clamp(ear.x,-2.2f,2.2f),-1,-1) : new Vector3(Mathf.Clamp(ear.x,-exit.x,exit.x),exit.y,exit.z);
            roar.transform.localPosition=Vector3.Lerp(roar.transform.localPosition,at,1-Mathf.Exp(-3*dt));
            // Ahead of the wing the hull shades it.
            float astern=lift>main ? 1 : Mathf.Lerp(.42f,1,Mathf.InverseLerp(10,-16,ear.z));
            float gain=outside ? power*home.Rumble*Mathf.Sqrt(density*Mathf.Max(main,lift))*astern*DriveResponse.Pressure(game.EngineSpool) : 0;
            float fade=1-Mathf.Exp(-9*dt);
            roar.volume=gain<=0 && roar.volume<.0008f ? 0 : Mathf.Lerp(roar.volume,gain,fade);
            roar.pitch=.80f+.26f*game.Output;
            roarTone.cutoffFrequency=Mathf.Max(60,Mathf.Min(home.Cutoff,18000*Mathf.Sqrt(density)));
            if(roar.volume>0 && !roar.isPlaying) roar.Play();
            else if(roar.volume==0 && roar.isPlaying) roar.Stop();
            Valves(game.Settings.engine*home.Gain*Mathf.Max(.5f,owner.Others),density,pressure,outside,dt);
        }

        // Cold gas valves are sudden. Each fresh command knocks once at the
        // jets that fired, and the frame carries the knock even in a vacuum.
        void Valves(float master,float density,float pressure,bool outside,float dt)
        {
            rest-=dt;
            if(!game.DriveReady || !game.InOrbit || game.Route.Active)
            {
                held=default;
                return;
            }
            var ask=new Vector3(game.Torque.x+game.Translation.x,game.Torque.y,game.RollTorque);
            var change=ask-held;
            held=Vector3.Lerp(held,ask,1-Mathf.Exp(-dt/.12f));
            if(rest>0 || change.sqrMagnitude<.09f || owner.Playing>=VesselAudio.Voices) return;
            float gain=.28f*master*Mathf.Clamp01(change.magnitude)*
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
            if(roar) { roar.volume=0; roar.Stop(); }
            if(valve) valve.Stop();
        }
    }
}

using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Water in the works of a trike or a Drover. Splashes and a ford up to the hubs do
    // nothing. Each housing has a lowest seam and a head of water its gasket
    // keeps out for good. Beyond that it fills as any hole does.
    internal struct TrikeFlood
    {
        internal enum Stage : byte { Dry, Leaking, Tripped, Dead }

        internal readonly struct Seal
        {
            // Metres above the road, metres of water held off, and the time to
            // fill with half a metre more than that at 1.8 m/s2.
            internal readonly float Seam, Head, Seconds;
            internal Seal(float seam,float head,float seconds) => (Seam,Head,Seconds)=(seam,head,seconds);
            internal float Limit => Seam+Head;

            internal float Fill(float depth,float gravity) =>
                depth<=Limit ? 0 : Sqrt((depth-Limit)/.5f*gravity/1.8f)/Seconds;
        }

        // Seconds to run dry again, to ruin tripped electronics under water,
        // and to dry and reset them by hand. Kilowatts lost through brine.
        internal const float Drain=20, Ruin=45, Repair=6;
        internal const double ShortKW=90;

        internal Stage State { get; private set; }
        internal float Motor { get; private set; }
        internal float Bay { get; private set; }
        float under;

        internal readonly bool Runs => State<Stage.Tripped;
        internal readonly bool Shorted => Bay>=1;
        internal readonly bool Drained => Motor<=0 && Bay<=0;

        internal void Step(float depth,float gravity,float dt,VehicleSpec spec=null)
        {
            if(!(dt>0) || !float.IsFinite(depth)) return;
            static float Level(float water,in Seal seal,float depth,float gravity,float dt) =>
                depth>seal.Limit ? Min(1,water+dt*seal.Fill(depth,gravity)) :
                depth<seal.Seam ? Max(0,water-dt/Drain) : water;
            var (motors,bays)=((spec??VehicleSpec.Trike).Water.Motors,(spec??VehicleSpec.Trike).Water.Bays);
            Motor=Level(Motor,motors,depth,gravity,dt);
            Bay=Level(Bay,bays,depth,gravity,dt);
            if(State==Stage.Dead) return;
            if(Motor>=1) State=Stage.Tripped;
            if(State==Stage.Tripped)
            {
                under=depth>motors.Seam ? under+dt : under;
                if(under>=Ruin) State=Stage.Dead;
                else if(Drained) State=Stage.Dry;
            }
            else State=Motor>0 || Bay>0 ? Stage.Leaking : Stage.Dry;
            if(State<Stage.Tripped) under=0;
        }

        internal bool Mend()
        {
            if(State!=Stage.Dead || !Drained) return false;
            this=default;
            return true;
        }

        // From a save, where the water has long since run out.
        internal static TrikeFlood Restored(bool dead) => new() { State=dead?Stage.Dead:Stage.Dry };

        // Brightness of the lamp and dash on wet contacts. Everyone derives
        // the same stutter from the shared clock.
        internal static float Flicker(Stage state,double seconds)
        {
            if(state==Stage.Dry) return 1;
            if(state==Stage.Dead) return 0;
            float t=(float)(seconds%4096), n=PerlinNoise(t*7.3f,.4f)*.6f+PerlinNoise(t*23,7.1f)*.4f;
            return state==Stage.Tripped ? .5f*SmoothStep(0,1,InverseLerp(.46f,.60f,n)) :
                Lerp(.25f,1,SmoothStep(0,1,InverseLerp(.33f,.43f,n)));
        }
    }

    public abstract partial class Vehicle
    {
        TrikeFlood flood;
        float mending;
        TrikeFlood.Stage told;
        Waters.Wash wash;
        internal TrikeFlood.Stage Flooded => flood.State;
        internal float Leak => flood.Motor;
        internal bool Dead => flood.State==TrikeFlood.Stage.Dead;
        // Deep enough to keep the housings from draining, or to fill them.
        bool Wet => Depth>Spec.Water.Motors.Seam;
        bool Filling => Depth>Spec.Water.Motors.Limit;
        // Metres of water over the road under the chassis.
        internal float Depth { get; private set; }
        // The share of its weight that the water leaves on the wheels.
        float Buoyed => Wading.TrikeLoad(Depth,Mass,Spec);
        internal bool Mending => mending>0;
        // Lamps run from the low voltage side and outlast the motors.
        internal bool Lit => Headlamp && charge>0 && (Powered || Riding && flood.State==TrikeFlood.Stage.Tripped);
        // Without motors the rider walks it along with both boots.
        bool Pushed => charge<=0 || !flood.Runs;

        internal void RestoreFlood(bool dead)
        {
            flood=TrikeFlood.Restored(dead);
            mending=0;
            told=flood.State;
        }

        // The owner meters the water. Everyone else gets two bits.
        internal void Soak(float dt)
        {
            Depth=Inside ? 0 : game.Waters.Depth(Root.position);
            flood.Step(Depth,Orbit.GravityAt(Left?.Level??game.Altitude),dt,Spec);
            if(flood.Shorted && charge>0) Ledger.Drain(Peer,dt*TrikeFlood.ShortKW/3600,Serial);
            if(!flood.Runs) Powered=false;
            if(mending>0)
            {
                bool near=(game.transform.position-Root.position).sqrMagnitude<2.6f*2.6f;
                if(Riding || !near || !flood.Drained) mending=0;
                else if((mending-=dt)<=0)
                {
                    mending=0;
                    flood.Mend();
                    told=flood.State;
                    game.CrewNotice(Spec.Callsign+" electronics dry and reset");
                }
            }
            Tell();
            Frame.Falter(TrikeFlood.Flicker(flood.State,game.weather.Airflow.SeaTime));
            game.Waters.Roll(Frame,ref wash,Depth,speed,Throttle,flood.State,dt);
        }

        void Tell()
        {
            var now=flood.State;
            bool near=Riding || (game.transform.position-Root.position).sqrMagnitude<20*20;
            if(now==told || !near) return;
            // Getting out again needs no notice while the housings still drain.
            string text=now switch
            {
                TrikeFlood.Stage.Leaking => "WATER IN MOTORS     TURN BACK",
                TrikeFlood.Stage.Tripped => "MOTORS FLOODED     W / S   Push it out",
                TrikeFlood.Stage.Dead => Spec.Callsign.ToUpperInvariant()+" DROWNED     PULL IT OUT TO REPAIR",
                _ => told==TrikeFlood.Stage.Tripped ? "Motors drained     I   Power on" : null
            };
            told=now;
            if(text!=null) game.CrewNotice(text);
        }

        internal string FloodPrompt => !Dead ? "" :
            !flood.Drained ? Wet ? "Drowned     Push or winch it out" : $"Draining {100*(1-Max(flood.Motor,flood.Bay)):0}%" :
            Mending ? $"Drying electronics {100*(1-mending/TrikeFlood.Repair):0}%" : "R   Dry and reset electronics";

        internal string Rescue()
        {
            if(!Dead) return null;
            if(Mending) return "Still drying";
            if(!flood.Drained) return Wet ? "Get it out of the water first" : "Still draining";
            mending=TrikeFlood.Repair;
            return "Stay close to dry the electronics";
        }
    }
}

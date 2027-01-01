using UnityEngine;

namespace Heliopause
{
    // W means go, the limiter says how fast and Shift is boost. The machine
    // that owns the ship owns this state. Crew aboard read its limiter from
    // CrewFrame and see the rest as speed, engine load and battery draw.
    public sealed partial class Expedition
    {
        public const float BoostReserve=10;
        const float SlowestLimit=10, LimitSpan=2000, WheelSteps=30;
        // Eight kWh for each second of full push. Holding a speed costs far less.
        const float BoostKW=28800, BoostThrust=1.8f;
        internal const float BoostSpeed=2;

        // Position on a logarithmic scale, so one wheel step is the same
        // proportion of speed at a landing pad and between planets. It starts
        // open: W already builds speed gently, and a pilot who never finds the
        // wheel must still be able to leave a planet.
        public float Limiter { get; private set; }=1;
        public bool Cruising { get; private set; }
        internal const float SlowestCruise=20; // speed worth suggesting cruise on leaving the helm
        const float HoverSpeed=4;
        float cruiseSpeed;
        Vector3 cruiseDirection=Vector3.forward, initialPush;
        bool urged, cruiseBoost;
        public bool Steady => Cruising && !urged && cruiseSpeed>=HoverSpeed;
        float HeldSpeed => Steady ? cruiseSpeed : ProximityFlight.Unlimited;
        internal string CruiseWay
        {
            get
            {
                var d=cruiseDirection;
                return Mathf.Abs(d.y)>Mathf.Max(Mathf.Abs(d.x),Mathf.Abs(d.z)) ? d.y>0?"UP ":"DOWN " :
                    Mathf.Abs(d.x)>Mathf.Abs(d.z) ? d.x>0?"RIGHT ":"LEFT " : d.z<0?"BACK ":"";
            }
        }
        internal string CruiseText => CruiseWay+(Boosting ? $"BOOST {PowerPercent:0}%" : Steady ? SpeedText(SpeedCap) : LimitText);
        public bool Boosting { get; private set; }
        float idleBoost;
        internal float BoostGain => Boosting ? BoostThrust : 1;
        // A crash cuts thrust until the pilot asks for it again. Otherwise the
        // flight computer would drag the wreck back up to a hover.
        public bool ThrustCut { get; private set; }
        public bool Powered => DriveReady && !ThrustCut;
        // Zero means no thrust at all, including lift. Orbital speed is above
        // most limits, so in space boost has to push whatever the wheel says.
        public float SpeedCap => !Powered ? 0 : Mathf.Min(HeldSpeed,
            !Boosting ? LimitAt(Limiter) : InOrbit ? ProximityFlight.Unlimited : LimitAt(Limiter)*BoostSpeed);
        // In vacuum nothing drags on the hull, so W above the limit is a coast.
        public bool AtLimit { get; private set; }
        // In the air, say so for a few seconds once W has met the limit.
        public bool LimitReached => AtLimit && !Steady || limitHeld is >1.5f and <10;
        float surge, limitHeld;

        public static float LimitAt(float setting)
        {
            if(setting>=1) return ProximityFlight.Unlimited;
            float speed=SlowestLimit*Mathf.Pow(LimitSpan,Mathf.Max(0,setting));
            float unit=Mathf.Pow(10,Mathf.Floor(Mathf.Log10(speed)+.001f)-1);
            return Mathf.Round(speed/unit)*unit;
        }

        public static float LimiterAt(float speed) =>
            speed>SlowestLimit ? Mathf.Clamp01(Mathf.Log(speed/SlowestLimit)/Mathf.Log(LimitSpan)) : 0;

        public string LimitText => Limiter>=1 || Boosting && InOrbit ? "MAX" : SpeedText(LimitAt(Limiter)*(Boosting?BoostSpeed:1));

        internal static string SpeedText(float metres) => metres>=1000 ?
            $"{metres*.001f:0.0#} KM/S" : $"{metres:0} M/S";

        public void SetLimiter(float value)
        {
            if(Seat==Station.Helm && float.IsFinite(value)) Limiter=Mathf.Clamp01(value);
        }

        // A notched wheel reports 1 or 120 a step by platform and a trackpad
        // reports fractions. Bound a flick so it cannot cross the whole scale.
        void ScrollLimiter(Hands k)
        {
            float wheel=pointer.AirFocused?0:Settings.wheelInverted?-k.Wheel:k.Wheel;
            wheel+=(k.Down(Act.LimitUp)?2:0)-(k.Down(Act.LimitDown)?2:0);
            if(wheel==0) return;
            SetLimiter(Limiter+Mathf.Clamp(wheel,-3,3)/WheelSteps);
        }

        void SetCruise(Vector3 direction,float speed,bool boost)
        {
            cruiseDirection=direction==Vector3.zero ? Vector3.forward : direction.normalized;
            cruiseSpeed=speed;
            cruiseBoost=boost;
            initialPush=Vector3.zero;
            urged=false;
        }

        Vector3 CruiseInput(Vector3 push,bool boost)
        {
            // Releasing the controls used to engage cruise must not overwrite
            // the captured velocity. Allow a little stick movement on release.
            if(Vector3.Dot(initialPush,push.normalized)<.95f) initialPush=Vector3.zero;
            bool change=push!=Vector3.zero && initialPush==Vector3.zero;
            if(change) cruiseDirection=push.normalized;
            bool accelerate=change || boost && !cruiseBoost && PowerPercent>BoostReserve;
            if(urged || accelerate) cruiseSpeed=PilotSpeed;
            urged=accelerate;
            return change ? push : cruiseDirection;
        }

        internal bool LegsOutWarning { get; private set; }
        int gearShip=-1;
        float gearClear;
        bool gearCalled;
        AudioSource gearAlarm;
        static AudioClip gearTone;

        void GearCall(float dt)
        {
            if(Halted || AudioListener.pause || !(dt>0)) return;
            int aboard=Crew?.Visiting==true ? Crew.Me.Aboard : -1;
            if(gearShip!=aboard)
            {
                gearShip=aboard;
                gearCalled=false;
                gearClear=0;
                if(gearAlarm) gearAlarm.Stop();
            }
            var (risk,low)=aboard<0 ? (damage.GearRisk,damage.GearLow) :
                Crew.Get<CrewSystems>()?.Gear(aboard)??(false,true);
            gearClear=low ? gearClear+dt : 0;
            if(gearClear>=3) gearCalled=false;
            LegsOutWarning=risk && !Lost && Power.Live && Warning.Seconds<=0 && !Warning.Calling;
            if(!LegsOutWarning)
            {
                if(gearAlarm && gearAlarm.isPlaying) gearAlarm.Stop();
                return;
            }
            if(gearCalled) return;
            gearCalled=true;
            if(Settings.warnings<=0) return;
            if(!gearAlarm)
            {
                gearAlarm=gameObject.AddComponent<AudioSource>();
                gearAlarm.playOnAwake=false;
                gearAlarm.priority=1;
                gearAlarm.clip=GearTone();
            }
            gearAlarm.volume=Settings.warnings;
            gearAlarm.Play();
        }

        // Two short falling chirps, clear of the engine rumble.
        static AudioClip GearTone()
        {
            if(gearTone) return gearTone;
            const int rate=48000;
            var samples=new float[rate/2];
            for(int i=0;i<samples.Length;i++)
            {
                float t=(i%(rate/4))/(float)rate;
                float envelope=Mathf.Clamp01(t/.008f)*Mathf.Clamp01((.18f-t)/.035f);
                samples[i]=.32f*envelope*Mathf.Sin(2*Mathf.PI*t*(1050-950*t));
            }
            gearTone=AudioClip.Create("Legs out",samples.Length,1,rate,false);
            gearTone.SetData(samples,0);
            return gearTone;
        }

        // Keep momentary refusals on Flight long enough to read after release.
        string flightRefusal;
        float refusalUntil;
        internal string FlightRefusal => Time.time<refusalUntil ? flightRefusal : null;

        internal const string BrokenLeg="LANDING LEG BROKEN";
        internal void LegBroken() => RejectFlight(BrokenLeg,sound:false);

        void RejectFlight(string reason,bool sound=true)
        {
            flightRefusal=reason;
            refusalUntil=Time.time+3;
            if(sound) Refused();
        }

        internal bool TooHeavyToLift => Mass.LiftAt(Altitude)<Orbit.GravityAt(Altitude);

        void Boost(bool wanted,bool pressed)
        {
            if(wanted && PowerPercent<=BoostReserve)
            {
                if(pressed) RejectFlight($"BOOST NEEDS {BoostReserve:0}% BATTERY",sound:false);
                wanted=false;
            }
            wanted&=Powered;
            Boosting=wanted;
        }

        // The dial shows the limit at MAX, so Shift alone looks like full thrust.
        void ExplainBoost(bool idle,float dt)
        {
            float before=idleBoost;
            idleBoost=idle ? idleBoost+dt : 0;
            if(Settings.hints && before<.5f && idleBoost>=.5f) Suggest("HOLD W TO GO. SHIFT ONLY BOOSTS",()=>idleBoost>=.5f);
        }

        // Power follows demand. Idle carries the lift field, a steady W only
        // what the present speed needs, and a hard acceleration most of the drive.
        float Demand(Vector3 input,float dt)
        {
            bool flying=Powered && (InOrbit || Hovering || Waterborne);
            var jets=Local.WaterJets;
            float wading=Mathf.Max(Mathf.Abs(jets.x),Mathf.Abs(jets.z));
            float effort=!flying ? 0 : Waterborne ? .25f*wading : input==Vector3.zero ? Holding ? Mathf.Clamp01(PilotSpeed/150) : 0 :
                ProximityFlight.Effort(Rotation,input,SpeedCap,Altitude,Boosting,Steady?PilotVelocity:InOrbit?Path.LocalVelocity:Local.Velocity,Steady);
            surge=Mathf.MoveTowards(surge,Boosting?effort:0,dt*3);
            if(!flying) return 0;
            // Water carries the ship, so an idle hull costs no more than a parked one.
            if(Waterborne) return wading*(Boosting ? .8f : .5f);
            if(Planted(input)) return .2f;
            if(Boosting) return Mathf.Lerp(.4f,1,effort);
            if(Holding) return Mathf.Lerp(.2f,.7f,effort);
            if(input.z<0) return .6f;
            float load=input.x!=0 || input.y!=0 ? .36f : .2f;
            if(input.z>0 && !AtLimit)
            {
                float pace=LimiterAt(PilotSpeed);
                load=Mathf.Max(load,.2f+.8f*Mathf.Max(pace*pace,.7f*effort));
            }
            return load;
        }

        // Loaded shoes lock the drives out. Only lift is worth any power.
        bool Planted(Vector3 input) => !InOrbit && Local.Sprung && input.y<=0;

        // Speed along the nose.
        float CourseSpeed => Vector3.Dot(InOrbit?Path.LocalVelocity:Local.Velocity,Rotation*Vector3.forward);
    }
}

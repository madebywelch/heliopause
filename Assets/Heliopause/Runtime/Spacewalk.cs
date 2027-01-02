using System;
using UnityEngine;
using static UnityEngine.Mathf;
using Rail=Heliopause.Lifeline.Rail;

namespace Heliopause
{
    // Outside in orbit and in air too thin to fall through. The deck field ends
    // where the deck does, so a pilot who pushes off keeps that speed until
    // the line, the gas or a hand on the hull changes it. All of it in deck metres,
    // like the walk that led here. Lower down Overboard takes over.
    internal sealed class Spacewalk : IDisposable
    {
        internal enum Phase { Aboard, Clipped, Adrift, Boarding }

        // Going without the line is ready but not offered. This is the one
        // switch. With it X lets go of the hook, and a hook in reach clips again.
        internal static readonly bool LineOptional=false;

        internal const float Reach=Lifeline.Reach, Radius=.31f;
        // How far the belly stays from the hull with both hands on it.
        const float Arm=.43f;
        const float Waist=1, Shoulder=.55f, Sole=-.66f, Brake=8, Stretch=.7f;
        // Metres a second the suit can still change on its own.
        internal const float Breath=10;
        // Pull is a pace that two arms can keep up with their gloves shut.
        const float Jet=.62f, Arrest=1.1f, Pull=1.3f, Push=1.7f;
        // Start home with enough left for the longest way round the hull, for the
        // door to close and for the room to fill.
        // A thin suit holds little, and would be fetched before it is out. It has to do with a
        // quarter of its tank.
        internal static float Recall(Outfit worn) => Mathf.Min(120,.25f*(float)Outfits.Of(worn).Tank);
        internal static float Caution(Outfit worn) => 1.5f*Recall(worn);
        // Where the air is thinner than this a line holds, on Vesper from 12 km up. From
        // there down a suit falls at 41 m/s and slower, meets the sea at a survivable
        // 23 m/s and is there in seven minutes. From higher up its own air would end first.
        internal const float Carries=.3f;
        // A pilot in a suit, and what cord and hook take before they part.
        internal const float Mass=130, Strength=22000;
        // The reel brakes harder the faster the cord leaves it, and its motor pulls
        // with 13 kN.
        const float Easy=3, Drum=.13f, Motor=100;

        readonly Expedition game;
        readonly CharacterController motor;
        readonly Transform body, eyes;
        readonly HullShape hull=new();
        internal readonly Lifeline Line;
        readonly HullHands gloves=new();
        internal readonly LineHands Rope=new();
        readonly SpaceVoices voices;

        internal Phase State { get; private set; }
        internal bool Floating => State is Phase.Adrift or Phase.Boarding;
        internal Vector3 Position => at;
        internal Vector3 Velocity => speed;
        // All the speed the jets have given or taken so far, in m/s.
        internal float Thrust { get; private set; }
        // How hard the line holds, in metres a second squared.
        internal float Tension { get; private set; }
        internal bool Hauling { get; private set; }
        internal bool Gripping { get; private set; }
        internal bool Returning { get; private set; }
        internal bool Within { get; private set; }
        internal bool Level => frame==Quaternion.identity;

        Vector3 at, speed, drift, slip, skin, mark, held=Vector3.up, climb;
        // The pilot's own up, and where they look from it.
        Quaternion frame=Quaternion.identity, wear=Quaternion.identity;
        float yaw, pitch, righting, spin, neck, cadence, girth=Radius, stalled, pulled, touching, leaning, best, since, jets, idle;
        Vector3 wish;
        float roll;
        int tries;
        // The ship as it was a frame ago, for whoever hangs beside it in the air.
        Vector3 pace, left, lag;
        Quaternion was;
        bool moored, stepped;
        float strain, aboard;
        BrokenLine stub;
        // Pull on the line in newtons.
        internal float Load => strain*Mass;
        // Just brought in, with a hand still on the rail while the door shuts.
        internal bool Steady => !Floating && aboard>0;
        bool haul, brake, hold, levelling, kicked, stern, plated;
        // The way in: through the middle of the doorway, then onto the deck.
        Vector3 from, entry, gate, through, deck;
        Quaternion stance;
        float clock, first, second, facing;

        readonly Light lamps;
        static readonly int GroundLight=Shader.PropertyToID("_GroundLight");

        internal Spacewalk(Expedition game,CharacterController motor)
        {
            this.game=game;
            this.motor=motor;
            body=game.transform;
            lamps=NeckLight(body);
            eyes=game.eyes.transform;
            Line=new Lifeline(null);
            voices=new SpaceVoices(game);
        }

        // Sunlight reflected from the suit onto the hands and line.
        void ReflectSunlight()
        {
            var sun=game.weather.daylight;
            // Gone by the time the doorway has the pilot.
            float outside=State==Phase.Adrift ? 1 : State==Phase.Boarding ? 1-Clamp01(2*clock/(first+second)) : 0;
            Shader.SetGlobalColor(Lifeline.SuitBounce,sun.color.linear*(.34f*sun.intensity*outside));
        }

        // Match the fading lenses on the suit, but only cast light while floating.
        void LightPlating()
        {
            float day=Vector4.Dot(Shader.GetGlobalVector(GroundLight),new Vector4(1,1,1,0))/3;
            lamps.intensity=.04f*(1-SmoothStep(0,1,InverseLerp(.10f,.55f,day)));
            lamps.enabled=Floating && lamps.intensity>0;
        }

        // The hull is solid in this shape, so it only counts for someone clear of
        // the doorway. On the treads the line has a straight way back.
        HullShape Skin => State==Phase.Adrift || State==Phase.Boarding && clock<first*.7f ? hull : null;

        internal Quaternion View => frame*Quaternion.Euler(pitch,yaw,0);
        internal float Clasp => Rope.Weight;
        internal float Cadence => cadence;

        Vector3 Doorway(Rail rail) => Line.Ship.Way(rail).Doorway;
        Vector3 Landing(Rail rail) => Line.Ship.Way(rail).Landing;
        Vector3 Outward(Rail rail) => Line.Ship.Way(rail).Out;
        // How far a point is out through the side door, from the closed seal.
        float Beyond(Vector3 feet) => feet.x*Line.Ship.Entry.Out-Line.Ship.Entry.Seal;
        // Where the ramp hinges, or would.
        float Sill => Line.Ship.Aft.Sill.z;

        // Seconds of suit air at the rate it is really going.
        internal float AirLeft => game.AirTime(game.SuitSeconds);

        // Whether the crew wants this door open. One on its way shut takes no hook.
        bool Kept(Rail rail) => rail==Rail.Hatch ? game.HatchRequested :
            game.Crew?.Visiting==true ? game.Crew.VisitingRampRequested : game.RampRequested;

        bool Open(Rail rail) => rail==Rail.Stern ? game.ObservedRamp is { Aperture:>.55f } : game.HatchAperture>.6f && game.steps.Clear;

        // How far the skin is from a point, for anyone who has to stay outside it.
        internal float Clearance(Vector3 point) => hull.Nearest(point,out _);

        internal bool Holds(Rail rail) => State!=Phase.Aboard && Line.On==rail;

        // A door cannot shut on a line with somebody at the far end. Inside, the
        // hook comes off by itself as soon as the door starts to move.
        internal bool Bars(Rail rail) => Holds(rail) && (Floating || game.Outside);

        // Boots hold on whatever still carries the deck field, so the walk down
        // the steps or out along the ramp stays a walk until they leave it.
        internal void Tick(float dt)
        {
            if(!(dt>0) || !float.IsFinite(dt)) return;
            voices.Tick(dt);
            ReflectSunlight();
            aboard=Max(0,aboard-dt);
            LightPlating();
            if(stub?.Tick(game.eyes,dt)==false) { stub.Dispose(); stub=null; }
            // Warp takes whoever is outside on the line along, and nobody else.
            bool stranded=game.Route.Active && game.Outside && Line.On==Rail.None && game.Seat==Expedition.Station.Walking;
            if(!game.Tethers || game.Seat!=Expedition.Station.Walking || stranded)
            {
                if(State==Phase.Aboard && !stranded) return;
                // A trike mounted on the open ramp still has the deck under it, and so
                // have boots on the treads of a ship that has come down.
                bool lost=Floating || (game.InOrbit || stranded) && game.Outside && game.Seat==Expedition.Station.Walking;
                Release();
                if(lost) game.Rescue();
                return;
            }
            if(game.Boarding && Floating) { moored=false; Pose(); return; }
            if(State!=Phase.Adrift) moored=false;
            Line.Ship=game.ObservedHull;
            hull.Fit(game.ObservedHull,game.ObservedRamp?.Progress??0,WellMotion.Tower(game.Well.Clock));
            switch(State)
            {
                case Phase.Aboard: Offer(); break;
                case Phase.Clipped: Tend(dt); break;
                case Phase.Adrift: Drift(dt); break;
                default: Board(dt); break;
            }
        }

        // The hook goes on by itself, before the first step outside.
        void Offer()
        {
            if(!game.Model || game.ChangingSeat || game.Exterior || game.Fall.Active) return;
            var feet=body.position;
            Rail rail=Rail.None;
            // Whoever the draught has hold of is hooked on before it drags them there.
            float early=Swept ? 1.6f : 0;
            if(Open(Rail.Hatch) && Beyond(feet)>-.72f-early && Abs(feet.z-Line.Ship.Entry.Z)<1.2f+early) rail=Rail.Hatch;
            else if(Open(Rail.Stern) && Abs(feet.x)<2.3f && feet.z<Sill+1.15f+early) rail=Rail.Stern;
            if(!Kept(rail) && !game.Outside) return;
            if(rail==Rail.None) return;
            Attach(rail,feet+Vector3.up*Waist);
        }

        bool Swept => game.Feet.Draught.sqrMagnitude>1;

        void Attach(Rail rail,Vector3 waist)
        {
            Line.Clip(rail,waist);
            State=Floating ? State : Phase.Clipped;
            since=0;
            voices.Clip(Line.Hook(rail));
        }

        void Tend(float dt)
        {
            since+=dt;
            at=body.position+Vector3.up*Waist;
            speed=Vector3.zero;
            wear=body.rotation;
            Line.Wrap(Skin,at);
            Line.Pay(dt,false);
            var feet=body.position;
            bool sill=Line.On==Rail.Stern ? game.ObservedRamp?.Blocked(feet)==true : game.InHatch(feet);
            // On the treads or in the doorway the air runs out just the same.
            // Flight can only take over the descent once the pilot is outside.
            // Reeling them in on the inner sill prevents that handoff every time.
            if(AirLeft<Recall(game.Outfit) && (game.Outside || sill) ||
                game.Outside && (game.UntilAir<Expedition.Fetched || game.Route.Active))
            {
                Fetch();
                return;
            }
            bool inside=Line.On==Rail.Stern ? feet.z>Sill+1.35f : Beyond(feet)<-.97f;
            if(!game.Outside && (inside && since>.8f && !Swept || !Kept(Line.On)))
            {
                voices.Unclip();
                Release();
            }
        }

        // The reel takes someone standing off their feet and brings them in.
        void Fetch()
        {
            var rail=Line.On;
            Begin(Vector3.zero);
            Returning=true;
            if(Vector3.Dot(at-Doorway(rail),Outward(rail))<1) Enter(rail);
        }

        // The jets blow the same oxygen that the suit breathes.
        void Blow(float push)
        {
            Thrust+=push;
            game.SpendAir(push*Breath);
        }

        // After the walk has moved this frame. Space pushes off with the legs,
        // and boots with nothing under them have already left.
        internal void Depart(bool push)
        {
            if(!game.Tethers || !game.Outside || Floating || game.Exterior) return;
            var feet=game.Feet;
            if(push && game.Model && (feet.Grounded || feet.Falling<.25f))
            {
                Launch(eyes.rotation*Vector3.forward,Push);
                return;
            }
            if(feet.Torn) { Begin(feet.Momentum+Vector3.up*.25f); return; }
            if(feet.Grounded || feet.Climbing || feet.Falling<.1f) return;
            if(Physics.SphereCast(body.position+Vector3.up*.45f,.25f,Vector3.down,out _,.75f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return;
            if(!game.Model) { game.Rescue(); return; }
            // Step off the last tread at rest against the ship. Footing has
            // already counted a fraction of a second of deck gravity while
            // checking for another tread. Neither that fall nor the walking
            // stride is a push. A jump or a blowout takes its own path above.
            Begin(game.InOrbit ? Vector3.zero : feet.Momentum);
            stepped=game.InOrbit;
        }

        void Launch(Vector3 way,float strength)
        {
            // Legs push from the tread, never through it.
            way.y=Max(way.y,.12f);
            Begin(Vector3.ProjectOnPlane(game.Feet.Momentum,way.normalized)*.4f+way.normalized*strength);
            voices.Touch(.8f);
        }

        internal void Begin(Vector3 velocity)
        {
            if(State==Phase.Aboard && !LineOptional)
                Attach(body.position.z<Sill+5.6f && game.ObservedRamp!=null ? Rail.Stern : Rail.Hatch,body.position+Vector3.up*Waist);
            at=body.position+Vector3.up*Waist;
            speed=velocity;
            stepped=false;
            drift=Vector3.zero;
            frame=Quaternion.identity;
            wear=body.rotation;
            yaw=game.Heading;
            pitch=game.Gaze;
            spin=neck=righting=0;
            Rope.Rest();
            State=Phase.Adrift;
            girth=Radius;
            moored=false;
            strain=0;
            left=lag=Vector3.zero;
            if(game.weather.Contact) game.weather.Contact.Cook();
            Returning=Within=false;
            motor.enabled=false;
            game.Feet.Leave();
            // A crouch or half a stride must not move the eyes when it ends.
            var seen=eyes.position;
            slip=Vector3.zero;
            Pose();
            slip=seen-eyes.position;
            Pose();
        }

        // Straight back to standing, for a rescue or a change of seat.
        internal void Release()
        {
            Line.Unclip();
            Left=false;
            if(game.weather.Contact) game.weather.Contact.Rest();
            State=Phase.Aboard;
            Hauling=Gripping=Returning=Within=false;
            Tension=strain=0;
            moored=false;
            Rope.Rest();
            game.Feet.Bare();
            wish=speed=Vector3.zero;
            haul=brake=hold=levelling=false;
        }

        internal void Shove(Vector3 velocity) => (speed,stepped)=(velocity,false);

        // Somebody on the way in through the door counts as still outside it.
        internal PilotRecord.Line Capture() => !Floating ? default :
            new() { Present=true, Left=Left, Rail=(int)Line.On, At=at, Speed=speed, Yaw=yaw, Pitch=pitch,
                Frame=frame.normalized, Wear=wear.normalized };

        // Out there on the line as they were, after the doors stand open again.
        internal void Resume(in PilotRecord.Line saved)
        {
            // A save during boarding also has a tether. Once inside, Wake has
            // already restored the pilot on deck. Drifting there would eject
            // them through the solid hull, and landing again would shut the door.
            if(!saved.Left && saved.Rail!=0 && !game.Outside) return;
            Line.Ship=game.ObservedHull;
            hull.Fit(game.ObservedHull,game.ObservedRamp?.Progress??0,WellMotion.Tower(game.Well.Clock));
            Begin(saved.Speed);
            if(saved.Rail==0) Line.Unclip(); else Line.Trail((Rail)saved.Rail,hull,saved.At);
            Left=saved.Left;
            (at,frame,wear,yaw,pitch,neck)=(saved.At,saved.Frame,saved.Wear,saved.Yaw,saved.Pitch,1);
            slip=Vector3.zero;
            Pose();
        }

        // The hook comes off on purpose and the ship goes on. From here the hull is
        // only something that moves away.
        const float Gone=2500;
        internal bool Left { get; private set; }
        internal void StayBehind()
        {
            if(!Floating) Begin(game.Feet.Momentum);
            Returning=false;
            Line.Unclip();
            voices.Unclip();
            Left=true;
        }

        // What the drive has added to the ship and not to them.
        internal void Leave(Vector3 push) => left-=Quaternion.Inverse(game.Rotation)*push;

        internal void Look(Vector2 delta)
        {
            yaw=DeltaAngle(0,yaw+delta.x);
            // Levelling can end closer to straight up than a hand may look.
            float top=Max(88,Abs(pitch));
            pitch=Clamp(pitch-delta.y,-top,top);
        }

        internal void Steer(Hands k,bool grip)
        {
            float Axis(bool plus,bool minus) => (plus?1:0)-(minus?1:0);
            if(!k.Held(Act.Rise)) kicked=false;
            // Left behind, E is the way home and rolls nobody.
            Steer(new Vector3(k.Side,Axis(k.Held(Act.Rise) && !kicked,k.Held(Act.Sink)),k.Go),
                k.Held(Act.Reel),k.Held(Act.Still),grip && k.Held(Act.Click),Left && !k.OnPad ? Max(0,k.Roll) : k.Roll);
            if(k.Down(Act.Level)) levelling=!Level;
            if(roll!=0) levelling=false;
            if(k.Down(Act.Rise) && State==Phase.Adrift) kicked=Kick();
            if(LineOptional && k.Down(Act.Brake) && State==Phase.Adrift && Line.On!=Rail.None)
            {
                Line.Unclip();
                voices.Unclip();
            }
        }

        internal void Steer(Vector3 gas,bool hauling=false,bool braking=false,bool holding=false,float rolling=0) =>
            (wish,haul,brake,hold,roll)=(gas,hauling,braking,holding,rolling);

        // Menus, the map and an absent keyboard let go of everything.
        internal void Rest() => Steer(Vector3.zero);

        // Legs against the hull give real speed, away from it and the way one looks.
        internal bool Kick()
        {
            if(hull.Nearest(at,out var normal)>1.15f) return false;
            var way=(View*Vector3.forward+normal*.6f).normalized;
            float lift=Vector3.Dot(way,normal);
            if(lift<.35f) way=(way+normal*(.35f-lift)*1.5f).normalized;
            speed=speed*.3f+way*Push;
            stepped=false;
            Gripping=hold=false;
            voices.Touch(1);
            return true;
        }

        void Drift(float dt)
        {
            Attitude(dt);
            Follow(dt);
            if(!game.InOrbit && Grounding()) return;
            if((AirLeft<Recall(game.Outfit) || game.UntilAir<Expedition.Fetched || game.Route.Active) && Line.On!=Rail.None) Returning=true;
            // Out of reach, or at the end of the air, with nobody to come back.
            if(Left && (at.sqrMagnitude>Gone*Gone || AirLeft<30)) { game.Rescue(); return; }
            // Nothing the pilot holds down may keep the reel from its work.
            if(Returning) Rest();
            if(Line.On==Rail.None && LineOptional)
                foreach(var rail in new[]{Rail.Hatch,Rail.Stern})
                    if(Open(rail) && (Line.Hook(rail)-at).sqrMagnitude<1.3f*1.3f) Attach(rail,at);
            Hauling=(haul || Returning) && Line.On!=Rail.None;
            if(wish!=Vector3.zero || Hauling || hold || brake) stepped=false;
            int steps=Clamp(CeilToInt(dt*60),1,6);
            float h=dt/steps;
            var before=speed;
            for(int i=0;i<steps;i++) Move(h);
            if(Load>Strength && Line.On!=Rail.None) { Part(); return; }
            // What the limbs feel, eased so that they lag behind the trunk.
            drift=Vector3.Lerp(drift,Vector3.ClampMagnitude((speed-before)/dt,3),1-Exp(-5*dt));
            Handle(Hauling && Manned,dt);
            Line.Pay(dt,Hauling,Rope.Load);
            gloves.Tick(hull,game.weather.Contact,at,wear,climb,cadence,Gripping,dt);
            if(Beaten(dt)) return;
            Pose();
            Arrive();
        }

        // In orbit the ship and the suit fall together. In the air she turns, climbs and
        // brakes, and none of that reaches a suit except through the line.
        void Follow(float dt)
        {
            var now=game.Rotation;
            var course=game.Local.Velocity;
            if(!game.InOrbit && moored)
            {
                var turn=Quaternion.Inverse(now)*was;
                (at,speed,slip)=(turn*at,turn*speed,turn*slip);
                // No drive does more than this. It is a ship that was put somewhere else.
                if((course-pace).magnitude<1000*dt) left-=Quaternion.Inverse(now)*(course-pace);
                if(Quaternion.Angle(turn,Quaternion.identity)>.001f) (frame,wear)=((turn*frame).normalized,(turn*wear).normalized);
            }
            (was,pace,moored)=(now,course,!game.InOrbit);
            (lag,left)=(left/dt,Vector3.zero);
        }

        internal bool WindPull => !game.InOrbit && Wind.sqrMagnitude>.25f;
        internal bool ShipBraking => !game.InOrbit && game.Minding &&
            Vector3.Dot(game.Rotation*lag,(game.Local.Velocity-game.weather.Airflow.Wind).normalized)>.5f;
        internal bool DrivePull => game.InOrbit && game.Cruising && lag.sqrMagnitude>.01f;

        Vector3 Wind => Overboard.Wind(game.Rotation*speed+game.Local.Velocity-game.weather.Airflow.Wind,game.Altitude);

        // Weight, and the stream that goes past the ship, in deck axes.
        Vector3 Stream()
        {
            var way=game.Rotation*speed+game.Local.Velocity;
            var pull=Wind;
            pull.y+=(way.x*way.x+way.z*way.z)/((float)OceanWorld.Radius+game.Altitude)-Orbit.GravityAt(game.Altitude);
            return Quaternion.Inverse(game.Rotation)*pull;
        }

        // A friend at the helm can take the ship down with somebody on the line. The reel
        // brings them in before the ground does, and boots that touch it stand on it.
        bool Grounding()
        {
            if(game.Local.Clearance>4*Reach) return false;
            var off=game.Rotation*(at-wear*Vector3.up*Waist);
            double east=game.Latitude*OceanWorld.Radius+off.x, north=game.SurfaceAngle*OceanWorld.Radius+off.z;
            float gap=game.Local.Position.y+off.y-(OceanWorld.TryGround(east,north,out float floor) ? floor : OceanWorld.Waterline(east,north));
            if(gap<Reach) Returning=Line.On!=Rail.None;
            if(gap>.1f) return false;
            var moving=speed;
            Release();
            game.Fall.Begin(moving,true);
            return true;
        }

        // More than the cord can take. The ship keeps her end of it.
        void Part()
        {
            float load=Load;
            stub?.Dispose();
            stub=new BrokenLine(Line.Ship,Line.On,at);
            voices.Snap();
            game.LineBroke(load);
            if(game.InOrbit)
            {
                Line.Unclip();
                strain=0;
                Left=true;
                return;
            }
            var moving=speed;
            Release();
            game.Fall.Begin(moving,true);
        }

        // The gloves on the line, wherever its last corner is.
        void Handle(bool holding,float dt) =>
            Rope.Tick(Line.Last,Line.Beyond,at,wear,Max(0,Vector3.Dot(speed,(Line.Last-at).normalized)),holding,dt);

        void Move(float h)
        {
            var turnBack=Quaternion.Inverse(game.Rotation);
            var pull=game.InOrbit ? turnBack*game.Path.Drift(game.Rotation*at,game.Rotation*speed) : Stream();
            pull+=lag;
            Gripping=false;
            Within=hull.Nearest(at,out var normal)<1.05f;
            if(hold && Within && !Hauling)
            {
                Grip(h,normal);
                // Two hands on the hull hold against half as much again as a body weighs.
                pull-=Vector3.ClampMagnitude(pull,15);
            }
            else
            {
                if(wish!=Vector3.zero)
                {
                    pull+=View*Vector3.ClampMagnitude(wish,1)*Jet;
                    Blow(Jet*Min(1,wish.magnitude)*h);
                }
                if(brake)
                {
                    var stop=Vector3.ClampMagnitude(-speed,Arrest*h);
                    speed+=stop;
                    Blow(stop.magnitude);
                }
            }
            jets=MoveTowards(jets,!Gripping && (wish!=Vector3.zero || brake && speed.sqrMagnitude>.01f)?1:0,h/.09f);
            Line.Wrap(hull,at);
            float held=0;
            if(Line.On!=Rail.None)
            {
                if(Hauling)
                {
                    Haul(h);
                    held=Lift(ref pull);
                }
                if(stepped && game.InOrbit && game.Cruising && lag.sqrMagnitude>1e-6f)
                {
                    var before=speed;
                    PayOut(h);
                    Catch(h);
                    held=(speed-before).magnitude/h;
                }
                else held+=Catch(h);
            }
            strain=Lerp(strain,held,1-Exp(-h/.12f));
            speed+=pull*h;
            Cushion(h);
            at+=speed*h;
            Touch(h);
        }

        // The short line resists turning at the fairlead as well as paying
        // out. A viscous torque gives less transverse force twice over as
        // the arm grows (slower turn and less leverage). Never resist slack
        // coming back in. A push releases this brake for the rest of the EVA.
        void PayOut(float h)
        {
            var arm=at-Line.Last;
            var axis=arm.normalized;
            float radial=Vector3.Dot(speed,axis);
            var swing=speed-axis*radial;
            speed-=swing*(1-Exp(-16*h/Max(1,arm.sqrMagnitude/4)));
            speed-=axis*(Max(0,radial)*(1-Exp(-12*h)));
        }

        // The motor carries the weight on the line and the hands steer against the rest, so
        // the way home is the same in a stream as in orbit. Gives what the line holds.
        float Lift(ref Vector3 pull)
        {
            float along=Max(0,-Vector3.Dot(pull,(Line.Last-at).normalized));
            pull-=Vector3.ClampMagnitude(pull,Motor);
            return along;
        }

        // Arms and knees go out before the hull arrives and take most of the
        // speed. Only somebody really fast still knocks against it.
        void Cushion(float h)
        {
            const float ahead=.5f, give=6, soft=.4f;
            // Working free of an edge needs the contact.
            if(leaning>0 || Gripping) return;
            for(int part=0;part<3;part++)
            {
                var ball=Ball(part);
                // A thinner ball never starts inside what a suit already rests against.
                if(!hull.Meets(ball,ball+speed*ahead,Radius*.6f,out float along,out var normal)) continue;
                float into=-Vector3.Dot(speed,normal), room=Max(0,into*ahead*along-Radius*.4f);
                speed+=normal*Clamp(into-soft-Sqrt(2*give*room),0,3*give*h);
            }
        }

        // Shoulders, waist and boots.
        internal static readonly float[] SuitHeights={ Shoulder,0,Sole };
        Vector3 Ball(int part) => at+wear*Vector3.up*SuitHeights[part];

        // Hand over hand along the skin. Lets go with whatever speed it had.
        void Grip(float h,Vector3 normal)
        {
            Gripping=true;
            float gap=hull.Nearest(at,out _);
            // The measured sections stand clear of the plating wherever it curves.
            // Hands reach for the plating, so the body goes by that.
            RaycastHit plate=default;
            plated=game.weather.Contact && game.weather.Contact.Plate(at,at-normal*1.8f,out plate) &&
                Vector3.Dot(plate.normal,normal)>.4f;
            if(plated) (gap,normal)=(plate.distance*Vector3.Dot(plate.normal,normal),plate.normal);
            held=gloves.Weight==0 ? normal : Vector3.Slerp(held,normal,1-Exp(-6*h)).normalized;
            // Facing the hull, forward is up it, as on a ladder.
            var look=View*Vector3.forward;
            var ahead=Vector3.ProjectOnPlane(look+View*Vector3.up*Max(0,-1.4f*Vector3.Dot(look,normal)),normal).normalized;
            climb=(ahead*wish.z+Vector3.ProjectOnPlane(View*Vector3.right,normal).normalized*wish.x).normalized;
            float reach=climb==Vector3.zero?0:Min(1,wish.magnitude);
            cadence=Repeat(cadence+h*reach*1.1f,1);
            var target=climb*(reach*.72f*(1+.35f*Sin(4*PI*cadence)))+normal*Clamp((Arm-gap)*2.2f,-.5f,.5f);
            speed=Vector3.MoveTowards(speed,target,3.4f*h);
        }

        // How far off the middle of the doorway, and the place just outside it
        // from which a suit goes straight in.
        float Aside(out Vector3 clear,out float ahead)
        {
            var door=Doorway(Line.On);
            var outward=Outward(Line.On);
            ahead=Vector3.Dot(at-door,outward);
            clear=door+outward*1.35f;
            return (at-door-outward*ahead).magnitude;
        }

        float Threshold => Line.On==Rail.Stern ? .7f : .26f;

        void Haul(float h)
        {
            var aim=Line.Last;
            float left=Line.Way, look=1.3f;
            // Line up with the doorway as soon as it is in the open. The cord may
            // lie on the frame, but following it there would hit the frame.
            if(Line.Way<9 && Aside(out var clear,out float ahead)>Threshold && ahead>-.6f &&
                (Line.Corners==0 || !hull.Crosses(at,clear,Radius*.6f,out _,out _)))
            {
                aim=clear;
                // What hangs beyond the doorway is not in the way of someone who stops there.
                look=Min(look,(aim-at).magnitude);
            }
            // Round a corner the hands lead over the edge, not into it.
            else if(Line.Corners>0 && (aim-at).sqrMagnitude<1)
                aim+=Line.Lean*.75f+(Line.Before-aim).normalized*.6f;
            var way=(aim-at).normalized;
            // The cord slips past an edge that boots or a helmet would hit. The
            // cord is on the side where there is room, so move over to it in time.
            // The hauler's nacelles and arms overhang the way, so there it counts all along it.
            for(int part=0;part<3 && (Line.Corners==0 || Line.Ship.Plan!=null);part++)
            {
                if(!hull.Crosses(Ball(part),Ball(part)+way*look,Radius*.6f,out var edge,out var over)) continue;
                var cord=Line.Last-at;
                var room=at+cord*Clamp01(Vector3.Dot(edge-at,cord)/Max(.01f,cord.sqrMagnitude))-edge;
                // Close to a bend the cord already lies on that edge, and beside it is where
                // the suit is stuck. There the way is over the edge.
                bool bend=Line.Corners>0 && cord.sqrMagnitude<2.5f*2.5f;
                way=(way+(!bend && room.sqrMagnitude>.0004f?room.normalized:over)*1.4f).normalized;
                break;
            }
            // Caught on a step in the hull. Lean out until clear of it, then pull on,
            // a little longer with every try.
            if(touching>0 && stalled>.5f && leaning<=0) leaning=.6f+.5f*++tries;
            if((leaning-=h)>0)
                way=(way*.35f+skin*.6f+new Vector3(at.x,at.y-1,0).normalized*.75f+
                    Line.Lean*((Line.Last-at).sqrMagnitude<9?1:.25f)).normalized;
            cadence=Repeat(cadence+h*.79f,1);
            float along=Vector3.Dot(speed,way);
            // Speed comes from the arm that has the rope, and between two pulls the
            // suit glides. The reel does the work whenever the hands do not: it stops
            // whoever still leaves, and nobody waits for a glove that finds no hold.
            idle=Rope.Load>0 ? 0 : idle+h;
            float load=Returning || !Manned || Within || along<0 || idle>1.1f ? 1 : Max(.3f,Rope.Load);
            float pace=Returning?1.9f:Pull*Lerp(.9f,1.14f,load);
            pace=Min(pace,Sqrt(2*.8f*Max(0,left-.9f))+.35f);
            var across=speed-way*along;
            // Coming in faster than the hands is braked by letting the line run
            // through the gloves. Swinging wide would only speed up closer in.
            speed=way*MoveTowards(along,pace,(along<pace?1.7f*load:along>1.25f*Pull?1.1f:.5f)*h)+across*Exp(-.9f*h);
        }

        // The reel runs free, then its clutch closes over the last few metres and
        // brings any speed to rest there. Sideways speed stays and swings. Gives how hard
        // it holds, in metres a second squared.
        float Catch(float h)
        {
            Tension=0;
            var way=(Line.Last-at).normalized;
            float leaving=-Vector3.Dot(speed,way), begun=leaving;
            // Under sustained drive, load the drum as soon as line pays out.
            // Resist only outward travel, easing to a stop before the end.
            if(DrivePull && leaving>0)
            {
                float rate=6/Max(.1f,Clamp01((Reach-Line.Way)/Brake));
                float drag=leaving*(1-Exp(-rate*h));
                speed+=way*drag;
                leaving-=drag;
            }
            // Cord that runs off fast is braked by the drum, or a gust would end in a blow.
            if(leaving>Easy)
            {
                float brake=Min(leaving-Easy,Drum*(leaving-Easy)*(leaving-Easy)*h);
                speed+=way*brake;
                leaving-=brake;
            }
            float left=Reach+Stretch*.8f-Line.Way;
            if(leaving>0 && Line.Way>Reach-Brake)
            {
                float ease=SmoothStep(0,1,(Line.Way-Reach+Brake)/2);
                Tension=ease*leaving*leaving/(2*Max(left,.06f));
                speed+=way*Min(leaving,Tension*h);
            }
            float over=Line.Way-Reach;
            if(over<=0) return Taken();
            // What is left is stretch, and it gives most of that back.
            float give=.55f*over;
            Tension+=give;
            speed+=way*(give*h);
            if(over<=Stretch) return Taken();
            at+=way*(over-Stretch);
            speed+=way*Max(0,-Vector3.Dot(speed,way));
            return Taken();
            float Taken() => Max(0,begun+Vector3.Dot(speed,way))/h;
        }

        void Touch(float h)
        {
            float hit=0;
            girth=MoveTowards(girth,Gripping && plated?.04f:Radius,.5f*h);
            touching=Max(0,touching-h);
            for(int part=0;part<3;part++)
            {
                var ball=Ball(part);
                var start=ball;
                if(!hull.Clear(ref ball,Gripping && part==2?Min(girth,.1f):girth,out var normal)) continue;
                at+=ball-start;
                touching=.2f;
                skin=normal;
                float into=-Vector3.Dot(speed,normal);
                if(into<=0) continue;
                hit=Max(hit,into);
                // A suit is soft. It gives back little and drags a little.
                speed+=normal*(into*1.1f);
                speed=Vector3.Lerp(speed,normal*Vector3.Dot(speed,normal),.06f);
            }
            if(hit>.22f) voices.Touch(InverseLerp(.1f,2.2f,hit));
        }

        // Nobody can hang on a corner for ever. Hands that make no way home for
        // a while mean the geometry has won, and the pilot must not pay for it.
        bool Beaten(float dt)
        {
            pulled=Hauling ? pulled+dt : 0;
            // Judge by where the body is. The way round the hull can change by
            // metres at an edge without anyone having moved.
            if(!Hauling || (at-mark).sqrMagnitude>.25f) { mark=at; stalled=0; }
            else stalled+=dt;
            if(!Hauling || Line.Way<best-2) { best=Hauling?Line.Way:float.PositiveInfinity; tries=0; }
            if(stalled<12 && pulled<70) return false;
            bool windy=Load>.9f*Motor*Mass;
            Release();
            game.Rescue(windy ? "Reel overpowered." : null);
            return true;
        }

        void Attitude(float dt)
        {
            spin=MoveTowards(spin,roll,dt*3);
            if(spin!=0) frame=(Quaternion.AngleAxis(spin*42*dt,View*Vector3.forward)*frame).normalized;
            neck=MoveTowards(neck,1,dt/1.4f);
            slip*=Exp(-5*dt);
            if(levelling) Upright(dt,60);
            if(Gripping)
            {
                // Belly to the hull, head the way the climb goes. The eyes are free
                // and turning them does not turn the body.
                var up=Vector3.ProjectOnPlane(wish.z>0 && climb!=Vector3.zero?climb:wear*Vector3.up,held);
                if(up.sqrMagnitude<.02f) up=Vector3.ProjectOnPlane(View*Vector3.up+wear*Vector3.forward*.3f,held);
                var facing=Quaternion.LookRotation(-held,up);
                wear=Quaternion.RotateTowards(wear,facing,Min(Quaternion.Angle(wear,facing)*2.4f,110)*dt);
                return;
            }
            // The trunk comes round after the head, smoothly and never far behind.
            var goal=View*Quaternion.Euler(-pitch*.18f,0,0);
            // To pull, the chest has to face the rope. The eyes stay free of it. Close
            // to the hull a turned trunk would catch boots or helmet on its steps.
            if(Hauling && Manned && !Within && touching<=0)
            {
                var square=Quaternion.FromToRotation(goal*Vector3.forward,(Line.Last-at).normalized)*goal;
                goal=Quaternion.RotateTowards(square,goal,Max(0,Quaternion.Angle(square,View)-55));
            }
            float off=Quaternion.Angle(wear,goal);
            wear=Quaternion.Slerp(wear,goal,1-Exp(-(off>45?5:2.1f)*dt));
        }

        // Back to the ship's own up, without ever moving what is being looked at.
        void Upright(float dt,float rate)
        {
            var look=View;
            var way=look*Vector3.forward;
            var up=Vector3.ProjectOnPlane(Vector3.up,way);
            // Straight up or down every heading is level, so the picture stays.
            bool pole=up.sqrMagnitude<2e-4f;
            float left=pole ? 0 : Vector3.SignedAngle(look*Vector3.up,up,way);
            righting=MoveTowards(righting,1,dt/.6f);
            if(Abs(left)>.15f)
            {
                float step=Min(Abs(left),Clamp(Abs(left)*3.2f,12,rate)*righting*dt);
                frame=(Quaternion.AngleAxis(step*Sign(left),way)*frame).normalized;
                return;
            }
            if(pole) up=look*Vector3.up*-Sign(way.y);
            else up=way;
            yaw=Atan2(up.x,up.z)*Rad2Deg;
            pitch=-Asin(Clamp(way.y,-1,1))*Rad2Deg;
            frame=Quaternion.identity;
            levelling=false;
            righting=0;
        }

        // Close to the doorway and not leaving it: legs in first, then stand.
        void Arrive()
        {
            var rail=Line.On;
            if(rail==Rail.None) rail=(Doorway(Rail.Hatch)-at).sqrMagnitude<(Doorway(Rail.Stern)-at).sqrMagnitude?Rail.Hatch:Rail.Stern;
            var door=Doorway(rail);
            var gap=door-at;
            float ahead=-Vector3.Dot(gap,Outward(rail));
            float aside=(gap+Outward(rail)*ahead).magnitude;
            bool near=ahead is >-.4f and <2 && aside<(rail==Rail.Stern?.85f:.34f);
            bool wanted=Hauling || Vector3.Dot(speed,Outward(rail))<-.12f;
            // Anyone crossing the doorway faster than this meets the frame first.
            bool straight=Vector3.ProjectOnPlane(speed,Outward(rail)).sqrMagnitude<1.7f*1.7f;
            if(!near || !wanted || !straight || Gripping || !Open(rail)) return;
            Enter(rail);
        }

        // In with the speed there is. Hands on the frame and the deck take it off
        // over the whole way, so a fast arrival is short and hard and never cut.
        void Enter(Rail rail)
        {
            State=Phase.Boarding;
            stern=rail==Rail.Stern;
            var inward=-Outward(rail);
            from=at;
            entry=speed;
            deck=Landing(rail)+Vector3.up*Waist;
            float fast=Max(0,Vector3.Dot(speed,inward));
            through=inward*Clamp(fast*.5f,1.1f,2.6f);
            gate=Doorway(rail);
            float left=Vector3.Dot(gate-at,inward);
            // Already in the doorway there is only the second half to do.
            if(left<.25f) { gate=at; through=speed; first=0; }
            else first=Clamp(2*(gate-at).magnitude/(fast+through.magnitude),.3f,2.4f);
            second=Clamp(1.15f*(deck-gate).magnitude/Max(.5f,Vector3.Dot(through,inward)),1.1f,2.5f);
            stance=wear;
            facing=Bearing(View);
            clock=0;
            Hauling=Gripping=false;
            if(fast>2.2f) voices.Touch(InverseLerp(1,4,fast));
        }

        // Where a view points along the deck, also for one straight up or down.
        static float Bearing(Quaternion view)
        {
            var way=view*Vector3.forward;
            if(Abs(way.y)>.98f) way=view*Vector3.up*-Sign(way.y);
            return Atan2(way.x,way.z)*Rad2Deg;
        }

        static Vector3 Curve(Vector3 a,Vector3 va,Vector3 b,Vector3 vb,float span,float t)
        {
            float u=t*t,v=u*t;
            return (2*v-3*u+1)*a+(v-2*u+t)*span*va+(3*u-2*v)*b+(v-u)*span*vb;
        }

        void Board(float dt)
        {
            var was=at;
            clock+=dt;
            at=clock<first ? Curve(from,entry,gate,through,first,clock/first) :
                Curve(gate,through,deck,Vector3.zero,second,Min(1,(clock-first)/second));
            speed=(at-was)/dt;
            drift=Vector3.Lerp(drift,Vector3.zero,1-Exp(-4*dt));
            float whole=Clamp01(clock/(first+second));
            // The deck has an up and the picture turns to it. Where to look stays
            // the pilot's business, all the way in.
            if(!Level) Upright(dt,75);
            else pitch=MoveTowards(pitch,Clamp(pitch,-84,84),25*dt);
            // The boots lead through the doorway whichever way the pilot faces,
            // then the trunk comes upright as the deck takes the weight.
            float bearing=Bearing(View);
            facing=LerpAngle(MoveTowardsAngle(facing,bearing,160*dt),bearing,SmoothStep(0,1,InverseLerp(.6f,1,whole)));
            float lean=46*SmoothStep(0,1,InverseLerp(0,.38f,whole))*(1-SmoothStep(0,1,InverseLerp(.5f,.93f,whole)));
            var goal=Quaternion.AngleAxis(lean,Vector3.Cross(Vector3.up,Outward(stern?Rail.Stern:Rail.Hatch)))*Quaternion.Euler(0,facing,0);
            wear=Quaternion.Slerp(stance,goal,SmoothStep(0,1,InverseLerp(0,.36f,whole)));
            // The hands keep the line until it leads back past the shoulder.
            Handle(whole<.3f && Manned,dt);
            gloves.Tick(hull,null,at,wear,Vector3.zero,cadence,false,dt);
            neck=Min(neck,1-SmoothStep(0,1,InverseLerp(.55f,.98f,whole)));
            slip*=Exp(-5*dt);
            Line.Wrap(Skin,at);
            Line.Pay(dt,true,Rope.Load);
            Pose();
            if(clock<first+second || !Level) return;
            State=Phase.Clipped;
            since=0;
            // The stern takes longer to shut.
            aboard=stern?8:3;
            Returning=false;
            // The next departure can drift before the suit reads fresh input.
            Rest();
            Rope.Rest();
            game.Feet.Bare();
            game.Alight(deck-Vector3.up*Waist,yaw,pitch);
            voices.Touch(.5f);
        }

        // The line runs ahead of the chest, where two gloves can close on it.
        bool Reachable => Vector3.Dot(wear*Vector3.forward,(Line.Last-at).normalized)>(State==Phase.Boarding?.35f:-.1f);

        // Otherwise the reel does it alone.
        bool Manned => Reachable && !game.Tools.Burdened;

        internal void Pose()
        {
            body.SetPositionAndRotation(at-wear*Vector3.up*Waist,wear);
            // The neck turns the head about its base, so the eyes move a little too.
            eyes.SetPositionAndRotation(at+slip+wear*new Vector3(0,.52f,.035f)+
                Quaternion.Slerp(wear,View,SmoothStep(0,1,neck))*new Vector3(0,.10f,.075f),
                // A third of a degree is felt as a pull and not seen as a camera.
                View*Quaternion.Euler(0,.035f*Rope.Twist,.16f*Rope.Heel));
            var limbs=Quaternion.Inverse(wear)*drift;
            game.Feet.Float(limbs,Gripping || Hauling?cadence:0,State==Phase.Boarding?Clamp01(clock/(first+second)):0,Rope.Twist,Rope.Heel);
            game.Feet.Lay(gloves,Rope,wear);
        }

        // Where the line meets the suit.
        internal Vector3 Spool => game.Feet.Buckle(at,wear);

        // After the hands have been posed for this frame.
        internal void Draw(float dt)
        {
            if(State==Phase.Aboard || Line.On==Rail.None) return;
            var spool=Spool;
            var end=Line.Fairlead(spool,wear,dt);
            float hold=SmoothStep(0,1,Rope.Weight);
            end=Vector3.Lerp(end,Rope.Front,hold);
            Line.Swing(Skin,end,Floating?Vector3.zero:Vector3.down*9.81f,dt,hold,Rope);
            Line.Draw(end,spool,wear,Vector3.up,game.eyes);
        }

        // One glove goes to the rail as the hook closes.
        internal float Fasten => State==Phase.Clipped && since<1.1f ? Sin(PI*Clamp01(since/1.1f)) : 0;

        double caseHissUntil;
        internal float Hiss => BinarySystem.Time<caseHissUntil?Max(jets,.55f):jets;

        // Only solid contact carries a valve pulse through the suit.
        internal void CaseJet(Transform shell)
        {
            if(!Floating) return;
            var bounds=new Bounds(Vector3.zero,FreightCase.Size);
            for(int part=0;part<3;part++)
                if(bounds.SqrDistance(shell.InverseTransformPoint(Ball(part)))<=girth*girth)
                {
                    caseHissUntil=BinarySystem.Time+.12;
                    return;
                }
        }
        internal float Effort => Hauling ? .5f : Gripping && wish!=Vector3.zero ? .35f : Tension>1 ? .4f : 0;

        static Light NeckLight(Transform body)
        {
            // What the lamps in the neck ring give to hands, rope and plating at arm's length.
            var lamps=new GameObject("Neck ring light").AddComponent<Light>();
            lamps.transform.SetParent(body,false);
            lamps.transform.SetLocalPositionAndRotation(new Vector3(0,Waist+.40f,.25f),Quaternion.Euler(8,0,0));
            lamps.type=LightType.Spot;
            lamps.spotAngle=150;
            lamps.innerSpotAngle=60;
            lamps.range=1.6f;
            lamps.shadows=LightShadows.None;
            lamps.color=new Color(1,.95f,.86f);
            lamps.enabled=false;
            return lamps;
        }

        public void Dispose()
        {
            if(lamps) UnityEngine.Object.Destroy(lamps.gameObject);
            Line.Dispose();
            stub?.Dispose();
            voices.Dispose();
            Shader.SetGlobalColor(Lifeline.SuitBounce,Color.clear);
        }
    }

    // What is left of a line that has parted. The ship's end whips back to her.
    internal sealed class BrokenLine : IDisposable
    {
        const float Span=2.4f;
        readonly Lifeline cord=new(null);
        readonly Vector3 hook, way;
        readonly float length;
        float age;

        internal BrokenLine(ShipType ship,Rail rail,Vector3 end)
        {
            cord.Ship=ship;
            cord.Clip(rail,end);
            hook=cord.Hook(rail);
            way=(end-hook).normalized;
            length=(end-hook).magnitude;
        }

        // False once it hangs still beside the hull.
        internal bool Tick(Camera eye,float dt)
        {
            if((age+=dt)>Span) return false;
            float left=Lerp(length,3,SmoothStep(0,1,age/Span));
            var across=Vector3.Cross(way,Abs(way.y)<.9f ? Vector3.up : Vector3.right).normalized;
            var end=hook+way*left+(across*Sin(age*11)+Vector3.Cross(way,across)*Sin(age*7))*(2.2f*age*(1-age/Span));
            cord.Wrap(null,end);
            cord.Follow(cord.Way*1.12f);
            cord.Swing(null,end,Vector3.zero,dt);
            cord.Draw(end,end,Quaternion.identity,Vector3.up,eye);
            return true;
        }

        public void Dispose() => cord.Dispose();
    }
}

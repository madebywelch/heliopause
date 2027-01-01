using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Somebody who left the ship in the air. They fall, stand or swim on the planet
    // in its own metres while the ship goes its way, and are only drawn from the
    // deck. On the ground and in the sea the ordinary walk moves them. It is told
    // here where the planet has gone since the last frame.
    internal sealed class Overboard
    {
        internal enum Phase { Aboard, Falling, Afoot }
        // The hardest landing that legs take, in water and on the ground.
        internal const float Hard=16, Dive=25;
        // The furthest a pilot on foot is from a ship that can still see to them.
        internal const float Lost=1500;
        const float Lag=.75f/130, Drenched=.3f;

        // What moving air does to a suit, in metres a second squared.
        internal static Vector3 Wind(Vector3 through,float height) =>
            through*(-.5f*1.225f*Squall.DensityAt(height)*Lag*through.magnitude);

        readonly Expedition game;
        readonly CharacterController motor;
        readonly Transform body, eyes;
        readonly HullShape hull=new();
        readonly SeaState sea=new();
        Falling at;
        int world;
        float yaw, pitch;
        Vector3 before;
        bool stepped;

        internal Phase State { get; private set; }
        internal bool Active => State!=Phase.Aboard;
        // With no floor to stand on.
        internal bool Loose => State==Phase.Falling;
        internal bool Afoot => State==Phase.Afoot;
        internal Vector3 Speed => at.Speed;
        internal float Height => at.Height;

        // The ship as the picture shows it. A guest's ship moves on before they walk.
        internal (double latitude,double angle,float height,Quaternion turn) Anchor => Afoot ? drawn : game.Stance;
        (double latitude,double angle,float height,Quaternion turn) drawn;

        internal Overboard(Expedition game,CharacterController motor)
        {
            this.game=game;
            this.motor=motor;
            body=game.transform;
            eyes=game.eyes.transform;
        }

        // Outside includes being overboard. Check the hull itself and the surfaces
        // beyond the doors that carry a walker along with the ship.
        bool BackOnDeck()
        {
            if(!game.Feet.Grounded) return false;
            var feet=body.position;
            if(!game.OutsideHull || game.steps.OnPorch(feet) || game.steps.OnSill(feet) ||
                game.ObservedRamp?.IsRider(feet)==true) return true;
            // Probe with the walking capsule's foot. A ray through its centre can
            // miss a steep tread. Ground beside or under the steps does not count.
            if((feet-game.steps.RampTip).sqrMagnitude>30*30) return false;
            var up=body.up;
            return Physics.SphereCast(feet+up*(motor.radius+.1f),motor.radius,-up,out var hit,.15f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && game.steps.IsTread(hit) &&
                !game.steps.visiting.ContainsKey(hit.collider);
        }

        // After a step. Boots with nothing under them have left the ship, and the sea
        // does not climb with it either.
        internal void Depart()
        {
            if(Afoot && BackOnDeck()) { End(); return; }
            if(Active || !game.Hovering || game.Tethers || !game.Outside || game.Seat!=Expedition.Station.Walking) return;
            var feet=game.Feet;
            if(feet.Grounded || feet.Climbing) return;
            if(feet.Water>.05f)
            {
                Part(Vector3.zero);
                State=Phase.Afoot;
                Place();
                return;
            }
            if(feet.Falling<.1f || Physics.SphereCast(body.position+Vector3.up*.45f,.25f,Vector3.down,
                out _,.75f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return;
            Begin(feet.Momentum);
        }

        // Late in a frame the ship has already moved, and a second step would put
        // whoever falls ahead of her.
        internal void Begin(Vector3 momentum,bool late=false)
        {
            Part(momentum);
            State=Phase.Falling;
            stepped=late;
            before=Vector3.zero;
            game.Feet.Leave();
            Place();
        }

        void Part(Vector3 momentum)
        {
            at=Falling.From(game,body.position,momentum);
            world=OceanWorld.World;
            Turn(game.Rotation*eyes.forward);
            motor.enabled=false;
        }

        internal void End() => State=Phase.Aboard;

        internal PilotRecord.Fall Capture() => !Active ? default :
            new() { Present=true, Afoot=Afoot, East=at.East, North=at.North, Height=at.Height, Speed=at.Speed, Yaw=yaw, Pitch=pitch };

        internal void Resume(in PilotRecord.Fall saved)
        {
            Part(Vector3.zero);
            at=new Falling { East=saved.East, North=saved.North, Height=saved.Height, Speed=saved.Speed };
            (yaw,pitch,before)=(saved.Yaw,saved.Pitch,at.Speed);
            if(!saved.Afoot) game.Feet.Leave();
            State=saved.Afoot ? Phase.Afoot : Phase.Falling;
            Place();
        }

        void Turn(Vector3 way)
        {
            yaw=Atan2(way.x,way.z)*Rad2Deg;
            pitch=-Asin(Clamp(way.y,-1,1))*Rad2Deg;
        }

        internal void Look(Vector2 delta)
        {
            yaw=DeltaAngle(0,yaw+delta.x);
            pitch=Clamp(pitch-delta.y,-88,88);
        }

        // What the walk did in the last picture, before the ship moves on.
        internal void Read()
        {
            if(!Afoot) return;
            var off=drawn.turn*body.position;
            at.East=drawn.latitude*OceanWorld.Radius+off.x;
            at.North=drawn.angle*OceanWorld.Radius+off.z;
            at.Height=drawn.height+off.y;
            var way=drawn.turn*body.forward;
            yaw=Atan2(way.x,way.z)*Rad2Deg;
        }

        // The lowest tread or the toe of the ramp, close enough to climb. In the sea
        // beside a floating ship they are the way back as well.
        internal bool AtDoor(out Vector3 deck)
        {
            deck=default;
            if(!Afoot && !(game.Afloat && game.Outside && game.Feet.Water>.05f)) return false;
            var ray=new Ray(eyes.position,eyes.forward);
            bool Near(Vector3 step,bool stern=false)
            {
                // A swimmer can see the leading edge from below, where a
                // downward tread test alone would miss it.
                var edge=new Bounds(step,stern?new Vector3(1.6f,.32f,.35f):new Vector3(.35f,.32f,1.4f));
                bool hit=Physics.Raycast(ray,out var surface,game.BoardingReach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                if(hit && (stern ? game.ObservedRamp.IsTread(surface) : game.steps.IsTread(surface))) return true;
                return edge.IntersectRay(ray,out float d) && d<=(hit?surface.distance:game.BoardingReach);
            }
            if(game.ObservedRamp is { Open:true } ramp && Near(ramp.Tip,true)) { deck=game.ObservedHull.Aft.Landing; return true; }
            // Swimmers climb the side ladder on its rungs. The stern ramp still takes E.
            if(!Afoot && game.steps.Laddered && game.HatchRequested) return false;
            if(game.HatchAperture<.9f || !game.steps.Clear || !Near(game.steps.RampTip)) return false;
            deck=game.ObservedHull.Side.Landing;
            return true;
        }

        internal void Tick(float dt)
        {
            if(!Active || !(dt>0) || !float.IsFinite(dt)) return;
            // A fall goes on when its pilot sees it again.
            if((game.Boarding || stepped) && Loose) { stepped=false; Place(); return; }
            if(game.InOrbit || world!=OceanWorld.World || game.Seat!=Expedition.Station.Walking) { game.Rescue(); return; }
            // It has come down beside them, and the ship's own frame stands still again.
            if(Afoot && !game.Hovering) { Place(); End(); return; }
            if(Loose) Fall(dt);
            if(!Active) return;
            float gone=at.Deck(game).magnitude;
            // Nobody is left where the ship can no longer see to them.
            if(gone>(Loose?12000:Lost) || Afoot && game.OverGround>OceanWorld.LocalRange-20 || Afoot && game.Feet.Swimming && game.OnSuit && game.Walk.AirLeft<30) { game.Rescue(); return; }
            Place();
        }

        bool Ground(out float floor)
        {
            if(OceanWorld.TryGround(at.East,at.North,out floor)) return true;
            if(!game.Waters.Ice.Bears(at.East,at.North)) return false;
            floor=-OpenOcean.Draft;
            return true;
        }

        float Surface()
        {
            sea.Sample(at.East,at.North,game.weather.Airflow,game.weather.Airflow.SeaTime);
            return sea.Surface(Vector3.zero)-OpenOcean.Draft;
        }

        void Fall(float dt)
        {
            var start=at;
            before=at.Speed;
            at.Step(game.weather.Airflow.Wind,Lag,dt);
            Shoulder();
            float into=-at.Speed.y;
            bool onDeck=game.Home.CatchDeck(start,ref at,out float floor);
            if(onDeck || Ground(out floor))
            {
                if(at.Height>floor) return;
                if(into>Hard) { game.Rescue($"You hit the ground at {into:0} m/s."); return; }
                // Start the next capsule sweep clear of the deck or it misses the floor.
                Stand(onDeck ? floor+GravityMotor.Skin : floor);
                return;
            }
            if(at.Height>Surface()-Drenched) return;
            if(into>Dive) { game.Rescue($"You hit the water at {into:0} m/s."); return; }
            var deck=Quaternion.Inverse(game.Rotation);
            game.Feet.Plunge(deck*new Vector3(at.Speed.x,0,at.Speed.z),-into);
            State=Phase.Afoot;
            if(game.splash) game.switches.Strike(game.splash,Lerp(.12f,.5f,into/Dive)*game.Settings.nature);
        }

        void Stand(float floor)
        {
            at.Height=floor;
            at.Speed=Vector3.zero;
            State=Phase.Afoot;
            game.Feet.Reset();
        }

        // The ship is solid for whoever is swept along it.
        void Shoulder()
        {
            var feet=at.Deck(game);
            if(feet.sqrMagnitude>30*30) return;
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            hull.Fit(game.ObservedHull,game.ObservedRamp?.Progress??0,WellMotion.Tower(game.Well.Clock));
            for(int part=0;part<3;part++)
            {
                var ball=feet+up*(.34f+.6f*part);
                var start=ball;
                if(!hull.Clear(ref ball,.31f,out var normal)) continue;
                var off=game.Rotation*(ball-start);
                feet+=ball-start;
                at.East+=off.x;
                at.North+=off.z;
                at.Height+=off.y;
                var face=game.Rotation*normal;
                at.Speed+=face*Max(0,-Vector3.Dot(at.Speed-game.Local.Velocity,face));
            }
        }

        void Place()
        {
            drawn=game.Stance;
            var level=Quaternion.Inverse(game.Rotation);
            var feet=at.Deck(game);
            var heading=level*Quaternion.Euler(0,yaw,0);
            if(Afoot)
            {
                // The walk keeps its heading against the deck. Hold it against the ground.
                var way=Quaternion.Inverse(GravityMotor.Level(level*Vector3.up))*(heading*Vector3.forward);
                game.Face(Atan2(way.x,way.z)*Rad2Deg);
                motor.enabled=false;
                body.SetPositionAndRotation(feet,heading);
                Physics.SyncTransforms();
                return;
            }
            body.SetPositionAndRotation(feet,heading);
            eyes.SetPositionAndRotation(feet+heading*new Vector3(0,1.62f,.11f),level*Quaternion.Euler(pitch,yaw,0));
            var pull=Vector3.ClampMagnitude((at.Speed-before)/Max(Time.deltaTime,.001f),3);
            game.Feet.Float(Quaternion.Inverse(Quaternion.Euler(0,yaw,0))*pull,0,0,0,0);
        }
    }

    public sealed partial class Expedition
    {
        internal Overboard Fall { get; private set; }
        internal (double latitude,double angle,float height,Quaternion turn) Stance => (Latitude,SurfaceAngle,Local.Position.y,Rotation);
        // The pose of the ship that the feet were last placed against.
        internal (double latitude,double angle,float height,Quaternion turn) Underfoot => Fall?.Anchor ?? Stance;
    }
}

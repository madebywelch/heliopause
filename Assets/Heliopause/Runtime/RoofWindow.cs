using UnityEngine;
using Room=Heliopause.ShipAir.Room;

namespace Heliopause
{
    // The window in the roof of the van's cabin. A motor on the ship's pack moves it from
    // its plate. With the pack empty the hand moves it, slower, so it stays the second way
    // out when the side door lies in the ground. E takes hold of the rim and movement
    // climbs over it.
    sealed class RoofWindow
    {
        internal const string Leaf="Roof window";
        const float Duration=1.6f, ByHand=3.2f, MotorKW=.09f;
        readonly Expedition game;
        readonly ShipRig rig;
        readonly ShipPlan.Opening opening;
        readonly TouchPlate plate;
        internal TouchPlate Panel => plate;
        readonly AudioSource motor;
        float progress;
        // A stroke under way, and whether an arm moves it instead of the motor.
        bool moving, manual;
        bool Live => game.Power.Live;
        internal float LoadKW => moving && !manual ? MotorKW : 0;
        internal float Progress => progress;
        internal bool Open {get;private set;}
        internal float Aperture => Mathf.SmoothStep(0,1,progress);

        internal static RoofWindow Of(Expedition game,ShipRig rig) =>
            System.Array.Exists(rig.Plan.openings,o=>o.name==Leaf) ? new(game,rig) : null;

        RoofWindow(Expedition game,ShipRig rig)
        {
            this.game=game;
            this.rig=rig;
            opening=rig.Plan.Door(Leaf);
            plate=opening.panels is { Length:>0 } ? rig.Control(Leaf) : null;
            var at=new GameObject("Roof window drive").transform;
            at.SetParent(rig.Root,false);
            at.localPosition=opening.center;
            motor=EngineeringDoor.Motor(at);
        }

        // The middle of the opening, the feet of somebody under it and of somebody on the roof beside it.
        internal Vector3 Middle => opening.center;
        internal Vector3 Below => new(-.30f,.015f,opening.center.z+.12f);
        internal Vector3 Above => new(.42f,VanWalls.Top(.42f,opening.center.z)+.03f,opening.center.z);

        // The pane sweeps a quarter circle under the port edge. Leave
        // space for the head of a pilot crouching on the bunk too.
        internal bool Occupied(Vector3 feet,float height,float radius)
        {
            if(feet.y>=Middle.y || Mathf.Abs(feet.z-Middle.z)>opening.size.z*.5f+radius) return false;
            float across=feet.x-Middle.x+opening.size.x*.5f;
            float below=Mathf.Max(0,Middle.y-feet.y-height+radius);
            float reach=opening.size.x+radius;
            return across>=-radius && across*across+below*below<reach*reach;
        }

        internal bool Over(Vector3 feet) => Aperture==1 && feet.y>Middle.y-opening.size.x-.35f && feet.y<Middle.y+.35f &&
            Mathf.Abs(feet.x-Middle.x)<opening.size.x*.5f && Mathf.Abs(feet.z-Middle.z)<opening.size.z*.5f;

        // Once the boots are below the rim, the rounded toe must not
        // auto-step onto the opposite edge. Stop only the motion into it.
        internal Vector3 ThroughFrame(Vector3 feet,Vector3 step,float radius)
        {
            if(!Over(feet) || feet.y>Middle.y+.02f) return step;
            var half=opening.size*.5f-Vector3.one*radius;
            var p=feet-Middle;
            // The toes can back away while they still have the near edge.
            // Once inside, keep the skin margin on the opposite jamb.
            if(Mathf.Abs(p.z)<=half.z && Mathf.Abs(p.x)<=half.x+radius*.5f)
                step.x=Mathf.Clamp(step.x,Mathf.Min(0,-half.x-p.x),Mathf.Max(0,half.x-p.x));
            if(Mathf.Abs(p.x)<=half.x && Mathf.Abs(p.z)<=half.z+radius*.5f)
                step.z=Mathf.Clamp(step.z,Mathf.Min(0,-half.z-p.z),Mathf.Max(0,half.z-p.z));
            return step;
        }

        internal bool Owns(Collider hit) => plate?.Owns(hit)==true;
        internal bool ClosedPane(Collider hit) => !Open && hit.transform.parent==rig.Body(opening.body);
        internal bool Aim(Ray ray) => Physics.Raycast(ray,out var hit,Expedition.HandReach+Expedition.ReleaseSlack,Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore) && (Owns(hit.collider) || ClosedPane(hit.collider));
        // After landing on the bunk the eyes may be in the opening itself.
        internal bool Through(Ray ray,out float d) => new Bounds(opening.center,new(.80f,.30f,1.15f)).IntersectRay(ray,out d);

        internal void Set(bool open,bool loud=true)
        {
            if(Open==open) return;
            Open=open;
            moving=true;
            manual=!Live;
            if(loud && !manual) EngineeringDoor.Play(game,motor,open,.88f);
        }

        internal void Settle(bool open) => Follow(open,open ? 1 : 0,true);

        internal void Follow(bool open,float stroke,bool boarding)
        {
            Set(open,!boarding);
            // Back on the own ship the motor finishes what it had begun.
            moving=stroke!=(open ? 1 : 0);
            manual=false;
            if(boarding || progress!=stroke)
            {
                progress=stroke;
                Pose();
            }
            Light();
        }

        internal void Tick(float dt)
        {
            if(moving && !manual && !Live)
            {
                // The motor stops where it is. Not open, so the next hand on it
                // opens it, also for somebody who stands in the way of closing.
                moving=Open=false;
                motor.Stop();
            }
            if(moving)
            {
                if(!Open && progress>0 && game.RoofBlocked) Set(true);
                float end=Open ? 1 : 0;
                progress=Mathf.MoveTowards(progress,end,dt/(manual ? ByHand : Duration));
                moving=progress!=end;
                Pose();
            }
            Light();
        }

        void Pose() => rig.Open(Leaf,Aperture);

        void Light()
        {
            plate?.PowerDoor(Live);
            plate?.Show(progress);
        }
    }

    public sealed partial class Footing
    {
        // While the hands hold the rim, the deck sets the capsule's up. Keep
        // the walker's gaze and collision controller all the way through.
        int windowStep=-1, windowExit;
        internal bool AtWindow => windowStep>=0;
        internal bool FromRoof {get;private set;}

        internal void TakeWindow(bool above)
        {
            Land();
            FromRoof=above;
            windowStep=above ? 3 : body.position.y>.55f ? 1 : 0;
            momentum=Vector3.zero;
            VerticalSpeed=airTime=0;
        }

        internal void DropWindow()
        {
            windowStep=-1;
            rig?.Bare();
            motor.stepOffset=stepOffset;
        }

        bool ClimbWindow(float intent,bool jump,bool control,float dt)
        {
            var window=game.Skylight;
            if(jump || !window.Open || game.Crew.Visiting || game.Seat!=Expedition.Station.Walking)
            {
                DropWindow();
                return false;
            }
            if(!motor.enabled) motor.enabled=true;
            motor.stepOffset=0;
            Grounded=false;
            int way=intent>0 ? 1 : -1;
            int next=way>0 ? windowStep+1 : windowStep;
            var foot=window.Below;
            var middle=window.Middle;
            // Fold the knees to pass sideways over the bunk and only
            // step onto the roof after the boots have cleared the lip.
            Vector3 target=next switch
            {
                0=>foot,
                1=>new(foot.x,.91f,middle.z),
                2=>new(middle.x,.91f,middle.z),
                3=>new(middle.x,window.Above.y+.05f,middle.z),
                _=>window.Above
            };
            if(Mathf.Abs(intent)>.05f)
            {
                bool tuck=next is 1 or 2;
                float growth=StandingHeight-motor.height;
                if(!tuck && growth>0 && Headroom(growth)<growth) tuck=true;
                Resize(Mathf.MoveTowards(stance,tuck ? 1 : 0,dt/.45f));
                motor.Move(Vector3.ClampMagnitude(target-body.position,1.35f*dt*Mathf.Abs(intent)));
                if((target-body.position).sqrMagnitude<.025f*.025f)
                {
                    windowStep+=way;
                    if(next is 0 or 4)
                    {
                        DropWindow();
                        windowExit=way;
                    }
                }
            }
            unsteady=Mathf.Max(0,unsteady-dt/1.4f);
            Sway();
            knees.Tick(0,dt);
            if(rig!=null)
            {
                rig.Pose(phase,direction,stride,0,0,stance,0,false,0,breath:game.Visor.Lungs.Swell);
                // Palms on the frame while the shoulders pass through it.
                var ahead=Mathf.Abs(body.forward.x)>.6f ? Vector3.right*Mathf.Sign(body.forward.x) : Vector3.forward*Mathf.Sign(body.forward.z);
                var rim=middle+ahead*(ahead.x!=0 ? .40f : .60f)+Vector3.up*.06f;
                var shoulder=body.position+body.up*(1.4f-.405f*stance);
                float grip=AtWindow ? Mathf.SmoothStep(0,1,Mathf.InverseLerp(.85f,.56f,(shoulder-rim).magnitude)) : 0;
                for(int i=0;i<2;i++) rig.Press(i==0,rim+Vector3.Cross(Vector3.up,ahead)*(i==0 ? -.21f : .21f),Vector3.up,ahead,grip);
            }
            if(control) Eyes(game.Settings.Motion);
            return true;
        }
    }

    public sealed partial class Expedition
    {
        // Null on a ship without one.
        internal RoofWindow Skylight {get;private set;}

        // In the air the stream presses on it, and there is no line up there.
        bool RoofHeld => Aloft && !WaterSite;
        // Earth that lies on it, in metres.
        float RoofCover => Local.Embedded ? Mathf.Max(0,Local.SoilOver(Rotation,Skylight.Middle+.25f*Vector3.up)) : 0;

        bool AimRoof(Ray ray)
        {
            if(Skylight==null) return false;
            if(Feet.AtWindow)
            {
                focus=Use.Roof;
                Prompt=Feet.FromRoof ? "S   Climb down" : "W   Climb up";
                return true;
            }
            var feet=transform.position;
            bool above=Outside && (feet-Skylight.Middle).sqrMagnitude<1.7f*1.7f && feet.y>Skylight.Middle.y-.5f;
            if(Outside && !above) return false;
            float reach=ReachFor(Use.Roof);
            bool contact=Physics.Raycast(ray,out var hit,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            bool plate=contact && Skylight.Owns(hit.collider);
            bool pane=contact && Skylight.ClosedPane(hit.collider);
            if(Crew.Visiting && !plate && !pane) return false;
            bool through=Skylight.Open && Skylight.Through(ray,out float d) && d<=reach && (!contact || hit.distance>=d);
            // Keep the centre free for passage. A head already in the opening can
            // take hold even when looking down at the bunk.
            bool rim=false;
            if(through && (above ? ray.direction.y<-.4f : ray.direction.y>.4f))
            {
                var aim=ray.GetPoint((Skylight.Middle.y-ray.origin.y)/ray.direction.y)-Skylight.Middle;
                rim=Mathf.Abs(aim.x)>.24f || Mathf.Abs(aim.z)>.42f;
            }
            if(plate || pane || rim)
            {
                focus=Use.Roof;
                string hand=Power.Live ? "" : " by hand";
                Prompt=Skylight.Open ? "E   Close roof window"+hand : RoofHeld ? "Land before you open the roof window" :
                    RoofCover>.12f ? $"{RoofCover:0.0} m of {Cover} lies on the roof window" : "E   Open roof window"+hand;
                if(plate) doorAimed=ShipAir.Control.Ramp;
                return true;
            }
            if(!Feet.Grounded || Skylight.Aperture<1 || !above && AirRoom!=Room.Cargo || !through) return false;
            focus=Use.Roof;
            Prompt=above ? "E   Climb in" : feet.y>.55f ? "E   Take hold of roof rim" : "E   Climb out through the roof";
            climbs=true;
            return true;
        }
        bool climbs;

        internal bool RoofBlocked => Feet.AtWindow || Skylight.Occupied(transform.position,motor.height,motor.radius) ||
            Crew?.RoofBlocked(motor.radius)==true;

        internal bool MoveRoof(bool open)
        {
            if(open ? RoofHeld || RoofCover>.12f : RoofBlocked) return false;
            Skylight.Set(open);
            return true;
        }

        void UseRoof()
        {
            if(Feet.AtWindow) { Feet.DropWindow(); return; }
            if(!climbs)
            {
                if(Crew.Visiting) Crew.RequestRamp();
                else if(!MoveRoof(!Skylight.Open)) Deny(Skylight.Open ? "Step clear of the roof window" : Prompt);
                return;
            }
            bool into=Outside;
            var up=into ? Vector3.up : Quaternion.Inverse(Rotation)*Vector3.up;
            var end=into ? Skylight.Below : Skylight.Above;
            // He is as tall as the room is high. The capsule stands clear of the frame.
            if(Physics.CheckCapsule(end+up*(motor.radius+.06f),end+up*(Feet.StandingHeight-motor.radius),motor.radius*.9f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            {
                Deny(into ? "Clear the floor below the window" : "No room on the roof");
                return;
            }
            Feet.TakeWindow(into);
        }
    }
}

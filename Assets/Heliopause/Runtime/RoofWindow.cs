using UnityEngine;
using Room=Heliopause.ShipAir.Room;

namespace Heliopause
{
    // The window in the roof of the van's cabin. It opens by its plate, from batteries of
    // its own, and is the second way out when the side door lies in the ground or the
    // reactor is dead. Nobody reaches the rim alone, so E also lifts one through it.
    sealed class RoofWindow
    {
        internal const string Leaf="Roof window";
        const float Duration=1.6f;
        readonly Expedition game;
        readonly ShipRig rig;
        readonly ShipPlan.Opening opening;
        readonly TouchPlate plate;
        readonly AudioSource motor;
        float progress;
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

        internal bool Owns(Collider hit) => plate?.Owns(hit)==true;
        // The hole itself, from below or above.
        internal bool Through(Ray ray,out float d) => new Bounds(opening.center,new(.80f,.30f,1.15f)).IntersectRay(ray,out d) && d>0;

        internal void Set(bool open,bool loud=true)
        {
            if(Open==open) return;
            Open=open;
            if(loud) EngineeringDoor.Play(game,motor,open,.88f);
        }

        internal void Settle(bool open)
        {
            Open=open;
            progress=open ? 1 : 0;
            Pose();
        }

        internal void Tick(float dt)
        {
            float next=Mathf.MoveTowards(progress,Open ? 1 : 0,dt/Duration);
            if(next==progress) return;
            progress=next;
            Pose();
        }

        void Pose()
        {
            rig.Open(Leaf,Aperture);
            plate?.Show(progress);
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
            if(Skylight==null || Crew.Visiting) return false;
            var feet=transform.position;
            bool above=Outside && (feet-Skylight.Middle).sqrMagnitude<1.7f*1.7f && feet.y>Skylight.Middle.y-.5f;
            if(Outside && !above) return false;
            bool contact=Physics.Raycast(ray,out var hit,2.6f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(contact && Skylight.Owns(hit.collider) || above && !Skylight.Open && ray.direction.y<-.4f)
            {
                focus=Use.Roof;
                Prompt=RoofHeld ? "Land before you open the roof window" : RoofCover>.12f ? $"{RoofCover:0.0} m of {Cover} lies on the roof window" :
                    Skylight.Open ? "E   Close roof window" : "E   Open roof window";
                return true;
            }
            if(!(Skylight.Aperture>.8f) || !above && AirRoom!=Room.Cargo || !Skylight.Through(ray,out float d) || d>2.6f || contact && hit.distance<d-.35f) return false;
            focus=Use.Roof;
            Prompt=above ? "E   Climb in" : "E   Climb out through the roof";
            climbs=true;
            return true;
        }
        bool climbs;

        void UseRoof()
        {
            if(!climbs)
            {
                if(RoofHeld || !Skylight.Open && RoofCover>.12f) { Deny(Prompt); return; }
                Skylight.Set(!Skylight.Open);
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
            float heading=into ? 0 : 90;
            var level=into ? Quaternion.identity : GravityMotor.Level(up);
            passage=new WayThrough { eye=eyes.transform.position, look=eyes.transform.rotation, feet=transform.position, turn=transform.rotation,
                gap=Skylight.Middle+Vector3.up*.35f, end=end, yaw=heading, pitch=into ? 5 : 8, span=1.7f, roof=true, facing=level*Quaternion.Euler(0,heading,0) };
            Feet.Reset();
            motor.enabled=false;
            if(suit) suit.gameObject.SetActive(false);
        }
    }
}

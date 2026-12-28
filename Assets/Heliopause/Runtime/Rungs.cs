using UnityEngine;

namespace Heliopause
{
    // The rungs on the side of a hull that has a deck on top. One key goes up them
    // and down again, hand over hand.
    public sealed partial class Expedition
    {
        ShipPlan.Ladder rungs;

        // Standing on the deck that a ladder leads to.
        internal bool OnTop(ShipPlan.Ladder ladder) => Outside && !Aloft && transform.position.y>ladder.top.y-.9f &&
            Mathf.Abs(transform.position.x)<Mathf.Abs(ladder.foot.x);

        bool AimRungs(Ray ray)
        {
            if(!Outside || Aloft || ObservedHull.Plan is not string plan || ShipPlan.Load(plan).ladders is not { } ladders) return false;
            var feet=transform.position;
            foreach(var ladder in ladders)
            {
                float side=Mathf.Sign(ladder.foot.x);
                if(OnTop(ladder))
                {
                    if((feet-ladder.top).sqrMagnitude>1.2f*1.2f || ray.direction.y>-.3f || ray.direction.x*side<-.2f) continue;
                    Prompt="E   Climb down";
                }
                else
                {
                    var reach=new Bounds(new(ladder.foot.x-.3f*side,.5f*(ladder.foot.y+ladder.top.y),ladder.foot.z),new(.6f,ladder.top.y-ladder.foot.y+.6f,.6f));
                    if(feet.x*side<Mathf.Abs(ladder.foot.x)-.3f || !reach.IntersectRay(ray,out float far) || far>2.2f) continue;
                    Prompt="E   Climb to the deck";
                }
                rungs=ladder;
                focus=Use.Rungs;
                return true;
            }
            return false;
        }

        void Climb()
        {
            float side=Mathf.Sign(rungs.foot.x);
            bool down=OnTop(rungs);
            var up=Quaternion.Inverse(Rotation)*Vector3.up;
            var end=rungs.top+.02f*Vector3.up;
            if(down)
            {
                // Beside the lowest rung, wherever the ground is there.
                var from=new Vector3(rungs.foot.x+.4f*side,rungs.top.y-1.5f,rungs.foot.z);
                if(!Physics.Raycast(from,-up,out var ground,6,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                {
                    Notify("Nothing to stand on down there");
                    return;
                }
                end=ground.point+.02f*up;
            }
            float heading=-90*side;
            passage=new WayThrough { eye=eyes.transform.position, look=eyes.transform.rotation, feet=transform.position, turn=transform.rotation,
                gap=new(rungs.foot.x-.1f*side,rungs.top.y+.75f,rungs.foot.z), end=end, yaw=heading, pitch=down ? 0 : 10, span=2.3f, rungs=true,
                facing=GravityMotor.Level(up)*Quaternion.Euler(0,heading,0) };
            Feet.Reset();
            motor.enabled=false;
            if(suit) suit.gameObject.SetActive(false);
        }
    }
}

using UnityEngine;

namespace Heliopause
{
    public sealed partial class BoardingSteps
    {
        internal bool Gangway => hoist?.Plan.Gangway==true;

        void GangwayReady(ShipRig rig)
        {
            var stair=rig.Plan.stair;
            deck=GangwayDeck(rig);
            (stairFoot,stairTop)=(stair.foot,stair.top);
            (pitch,extension)=(-rig.Works["gangway"],0);
            Slide(0);
            RampTip=PoseGangway(hoist,Deployment,pitch,extension,deck);
        }

        // The second length runs in the guides of the first. One continuous walking
        // face avoids a ledge at their overlap and is only solid once the posts are up.
        internal static BoxCollider GangwayDeck(ShipRig rig)
        {
            var stair=rig.Plan.stair;
            var slope=rig.Solid(stair.body,stair.body);
            slope.name="Steps";
            return slope;
        }

        // Keep the same three numbers on the wire as the other flights of stairs.
        // Pitch is negative downhill. Reach is the share of the telescoping section.
        static float ReachMetres(ShipPlan.Flight stair,float reach) =>
            Mathf.Clamp01(reach/Stroke)*(stair.longest-stair.length);

        static float Travel(ShipRig rig,float pitch,float reach)
        {
            var stair=rig.Plan.stair;
            var plan=(HeronPlan)rig.Works.Plan;
            return (-pitch-stair.stowed)/plan.HingeRate+ReachMetres(stair,reach)/plan.ExtensionRate;
        }

        internal static Vector3 PoseGangway(ShipRig rig,float deployment,float pitch,float reach,BoxCollider slope)
        {
            var stair=rig.Plan.stair;
            var plan=(HeronPlan)rig.Works.Plan;
            float angle=Mathf.Clamp(-pitch,10.1f,stair.steepest);
            float more=angle>=stair.steepest-.01f ? ReachMetres(stair,reach) : 0;
            float sweep=(angle-stair.stowed)/plan.HingeRate;
            float elapsed=Mathf.Clamp01(deployment)*(sweep+more/plan.ExtensionRate);
            float swing=Mathf.Min(angle,stair.stowed+elapsed*plan.HingeRate);
            float travel=Mathf.Clamp((elapsed-sweep)*plan.ExtensionRate,0,more);
            // On the way up, retract before turning. On the way down, turn first.
            if(travel<=0) rig.Works.Send("gangway end",0,0);
            rig.Works.Send("gangway",swing,swing);
            if(travel>0) rig.Works.Send("gangway end",travel,travel);
            swing=rig.Works["gangway"];
            travel=rig.Works["gangway end"];
            if(slope)
            {
                slope.enabled=deployment==1;
                slope.size=new(stair.length+travel-.01f,slope.size.y,slope.size.z);
                slope.center=new(travel*.5f,0,0);
            }
            return stair.top+Tilt(-swing)*new Vector3(stair.length+travel,-stair.drop,0)-Vector3.up*stair.wheel;
        }

        // Check both wheels and the rails between them and the sill. A rock midway
        // down can touch before the wheels, so a height under the tip alone is unsafe.
        bool GangwayTouches(float angle,float more)
        {
            var stair=hoist.Plan.stair;
            var turn=Tilt(-angle);
            float half=(stair.length+more)*.5f;
            var axle=stairTop+turn*new Vector3(2*half,-stair.drop,0);
            var span=stairTop+turn*new Vector3(half,-stair.drop*.5f,0);
            var pose=hoist.Root.rotation*turn;
            return KestrelHits(hoist.Root.TransformPoint(axle),new(stair.wheel,stair.wheel,.32f),hoist.Root.rotation) ||
                KestrelHits(hoist.Root.TransformPoint(span),new(half-.02f,.5f*stair.drop+.045f,.37f),pose);
        }

        void FitGangway()
        {
            Physics.SyncTransforms();
            var stair=hoist.Plan.stair;
            float Drop(float angle,float length) => length*Mathf.Sin(angle*Mathf.Deg2Rad)+stair.drop*Mathf.Cos(angle*Mathf.Deg2Rad)+stair.wheel;
            const float limit=10.1f; // The lock releases at ten degrees.
            float low=Drop(limit,stair.length), high=Drop(stair.steepest,stair.longest);
            var target=(angle:limit,more:0f);
            pathBlocked=GangwayTouches(limit,0);
            Fallback=false;
            if(!pathBlocked)
            {
                bool supported=GangwayTouches(stair.steepest,stair.longest-stair.length);
                if(!supported) target=(stair.steepest,stair.longest-stair.length);
                else for(int i=0;i<12;i++)
                {
                    float step=.5f*(low+high);
                    var pose=HeronModel.Reach(stair,step).Value;
                    if(GangwayTouches(pose.angle,pose.more)) high=step;
                    else { low=step; target=pose; }
                }
                var foot=stairTop+Tilt(-target.angle)*new Vector3(stair.length+target.more,-stair.drop,0)-Vector3.up*stair.wheel;
                Fallback=!supported || HoistDrop(foot)>.25f;
            }
            pitch=-target.angle;
            extension=Stroke*target.more/(stair.longest-stair.length);
        }
    }
}

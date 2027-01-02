using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        bool OffersClimb() => Offered().Length>0 && game.ClimbOffered;

        IEnumerator StepsPart()
        {
            yield return Wait("ready on land",()=>!game.Boarding && game.Local.Settled,120);
            yield return Sync("landed");
            yield return FormParty();
            if(IsHost)
            {
                Take(Expedition.Station.Helm);
                game.steps.Deploy();
            }
            yield return Wait("captain at the helm",()=>Find(host).Frame.Seated);
            if(!IsHost) Act(CrewAction.Board,host);
            yield return Wait("visiting the captain's Swift",()=>Find(guest).Aboard==host &&
                game.ObservedHull==ShipType.Swift && (IsHost || crew.Visiting && !game.Outside));
            if(IsHost)
            {
                yield return Wait("steps fitted to the ground",()=>game.steps.Ready && game.Local.Settled);
                void Toggle() => typeof(Expedition).GetMethod("ToggleHatch",Inside).Invoke(game,new object[]{false});
                if(!game.HatchRequested) Toggle();
                // In everyday clothes the first press can warn the captain about exposure.
                if(!game.HatchRequested && game.Forewarned) Toggle();
            }
            yield return Wait("open door and deployed treads",()=>game.HatchRequested && !game.seal.enabled &&
                game.steps.Deployment==1 && game.steps.Reach<=.9f);
            // Cut only after deployment. With the door open the captain's steps
            // stay where they were, even when the ground falls away below them.
            int before=GroundLedger.Count;
            yield return Sync("deployed");
            if(IsHost)
            {
                var offset=game.Rotation*(game.steps.RampTip+.85f*game.ObservedHull.Side.Out);
                double x=game.Latitude*OceanWorld.Radius+offset.x, z=game.SurfaceAngle*OceanWorld.Radius+offset.z;
                var cut=new GroundChange(GroundKind.Dig,x,OceanWorld.IntactHeight(x,z)-.25f,z,default,1.4f);
                Verify(GroundJudge.Now(0,cut).Volume>0,"dug beneath Swift's steps");
            }
            yield return Wait("shared hollow",()=>GroundLedger.Count>before && GroundDigest.Ready);
            var pit=GroundLedger.Log(0)[before];
            float floor=GroundLedger.Top(pit.X,pit.Z,OceanWorld.IntactHeight(pit.X,pit.Z));
            var feet=Quaternion.Inverse(game.Rotation)*new Vector3((float)(pit.X-game.Latitude*OceanWorld.Radius),
                floor-game.Local.Position.y+.05f,(float)(pit.Z-game.SurfaceAngle*OceanWorld.Radius));

            foreach(bool close in new[]{false,true})
            {
                if(!IsHost)
                {
                    Place(feet);
                    yield return Wait("visitor stands below the captain's steps",()=>game.Outside && game.Feet.Grounded &&
                        game.steps.BelowSteps(game.transform.position,game.Feet.LocalUp));
                    yield return AimControl(game.steps.HoistFlight.center);
                    yield return Wait("reachable tread offers climb",()=>OffersClimb());
                }
                yield return Wait("captain sees visitor clear of the door",()=>Find(guest).Frame.Outside && !game.HatchBlocked);
                yield return Sync("below");
                if(!IsHost)
                {
                    Verify(OffersClimb(),"climb still in reach");
                    Hand("Interact");
                    Verify(game.ChangingSeat && game.Outside && !game.seal.enabled,"climb starts outside the open door");
                }
                yield return Sync("climbing");
                if(close)
                {
                    if(IsHost) Verify(game.SealDoors(),"captain closes before entry");
                    yield return Wait("seal closes before entry",()=>game.seal.enabled && !game.HatchRequested);
                    yield return null;
                    if(!IsHost) Verify(!game.ChangingSeat && game.Outside,"the visitor lets go as the seal closes");
                    yield return Wait("door shut and locked",()=>game.DoorsLocked && !game.SideHatchOpen && Find(guest).Frame.Outside);
                    if(!IsHost)
                        Verify(game.Outside && !OffersClimb(),"no climb through the closed door");
                }
                else
                {
                    var landing=game.ObservedHull.Side.Landing;
                    yield return Wait("visitor reaches Swift's landing",()=>!Find(guest).Frame.Outside &&
                        Vector3.Distance(Find(guest).Frame.Feet,landing)<.2f && (IsHost || !game.ChangingSeat));
                    Verify(game.HatchRequested && !game.seal.enabled,"the climb leaves the door open");
                }
                Verify(Find(guest).Aboard==host && Find(host).Frame.Seated,"captain keeps the helm");
                yield return Sync("outcome");
            }
        }
    }
}

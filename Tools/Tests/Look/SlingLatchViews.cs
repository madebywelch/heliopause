using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("sling-latch")]
        static IEnumerator SlingLatch(Vector3 spot,Vector3 light)
        {
            game.GetComponent<Instruments>().enabled=false;
            Helmet(false);
            Lit(17,215);
            Stand(new Vector3(1.1f,.05f,0),90,0);
            yield return Frames(180);
            Call(game,"RequestHatch",true);
            yield return Until("an open hatch",()=>game.HatchAperture>.99f,900);
            var walk=game.Walk;
            if(!walk.Floating) walk.Begin(Vector3.zero);
            var bay=game.Cargo.Slings.Bay;
            var cases=new[]{Shipment.EmptyBox(),Shipment.EmptyBox()};
            for(int i=0;i<cases.Length;i++)
            {
                var box=cases[i];
                (box.Slot,box.Stage,box.Bed,box.Haul)=(i,FreightStage.Slung,12+i,1);
            }
            if(!game.Manifest.Restore(cases,2000)) throw new InvalidOperationException("Cannot load Swift");
            var target=bay.Place(12);
            var at=target+new Vector3(0,-1.19f,-.20f);
            walk.Line.Trail(Lifeline.Rail.Hatch,(HullShape)Get(walk,"hull"),at);
            for(int i=0;i<90;i++)
            {
                Set(walk,"at",at);
                walk.Shove(Vector3.zero);
                var gaze=Quaternion.LookRotation(target-game.eyes.transform.position).eulerAngles;
                Set(walk,"yaw",Mathf.DeltaAngle(0,gaze.y));
                Set(walk,"pitch",Mathf.DeltaAngle(0,gaze.x));
                Press();
                yield return Frames(1);
            }
            Note("latch");
            if(game.SlingLatch()!=game.Manifest[0]) throw new InvalidOperationException("Cannot reach the inner case from "+game.eyes.transform.position);
            Press(Key.L);
            yield return Frames(1);
            Press();
            yield return Frames(25);
            if(game.Manifest.CarriedBy(game.FreightPeer)!=game.Manifest[0] || game.Manifest.SlungAt(13)!=game.Manifest[1] ||
                game.SlingLatch()!=null || !game.Tools.Carrying) throw new InvalidOperationException("Expected one case in hand and one still slung");
            Log($"Case {game.Manifest[0].Bed} in hand, {game.Manifest[1].Bed} still slung");
            // Drift back until the rim of the bay and the horizon are in sight.
            walk.Shove(new Vector3(-1.25f,.15f,-1.1f));
            yield return Turn(()=>new Vector3(.4f,-1.65f,.95f),105);
            yield return Still("sling-latch");
        }
    }
}

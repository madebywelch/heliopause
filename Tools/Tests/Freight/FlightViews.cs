using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class FreightChecks
    {
        // A parked preview cannot show the fairing over the folded stair.
        static IEnumerator FlightViews()
        {
            for(int i=0;i<50 && !game.steps.Stowed;i++) yield return null;
            Require(game.Hovering && game.steps.Stowed && !game.DoorOpen,
                "boarding stair enclosed in flight");
            yield return Tap(Key.V);
            Require(game.Exterior,"V opens flight view");
            Capture("flight");
            var lens=game.eyes;
            Vector3 position=lens.transform.position;
            Quaternion rotation=lens.transform.rotation;
            float angle=lens.fieldOfView;
            try
            {
                if(game.CargoRamp!=null)
                {
                    for(int side=-1;side<=1;side+=2)
                    {
                        var p=lens.WorldToViewportPoint(game.CargoRamp.Sill+Vector3.right*(side*game.CargoRamp.Foot.y));
                        Require(p.z>0 && p.x>.02f && p.x<.98f && p.y>.02f && p.y<.98f,
                            "chase view frames the freight keel "+side);
                    }
                }
                void FramePanel(string name,Vector3 eye,Vector3 target,float fov)
                {
                    lens.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                    lens.fieldOfView=fov;
                    Capture(name);
                }
                var panel=game.Hull.Side.Sill;
                FramePanel("fairing",panel+game.Hull.Side.Out*6.1f,panel,48);
                FramePanel("fairing-quarter",new(11*game.Hull.Entry.Out,2.1f,1.8f),panel,42);
                FramePanel("broadside",new(27,3,-1),new(0,.9f,-1),44);
            }
            finally
            {
                lens.transform.SetPositionAndRotation(position,rotation);
                lens.fieldOfView=angle;
            }
            yield return Tap(Key.V);
            Input(default,Key.O);
            yield return null;
            Require(game.damage.Surveying && game.Exterior,"damage inspection switches to exterior");
            Capture("inspection");
            Input();
            yield return null;
            Require(!game.damage.Surveying && !game.Exterior,"return to pilot view after checking the hull");
        }
    }
}

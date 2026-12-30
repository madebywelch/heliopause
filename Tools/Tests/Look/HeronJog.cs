using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        // HELIOPAUSE_SHIP=Heron HELIOPAUSE_LOOK_VIEWS=heron-jog
        static IEnumerator HeronJog()
        {
            if(game.Model.Works is not HeronModel heron) throw new System.InvalidOperationException("Select Heron for the hoist check");
            var rig=heron.Rig;
            var deck=game.Hull.Deck;
            bool Good(bool ok,string check)
            {
                if(ok) return true;
                failed=true;
                Debug.LogError($"LOOK Heron jog {check}, seat {game.Seat} prompt '{game.Prompt}' target '{game.Target}', payout {rig["lines"]:F3}, yaw {rig["slew"]:F2}, jaws {rig["jaws"]:F2}");
                return false;
            }

            IEnumerator Approach(bool crane)
            {
                Vector3 to=crane ? new(-.12f,2.47f,8.35f) : deck.HelmExit;
                for(int i=0;i<180;i++)
                {
                    var d=Vector3.ProjectOnPlane(to-game.transform.position,Vector3.up);
                    if(d.magnitude<.11f) break;
                    Face(Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg,8);
                    Press(Key.W);
                    yield return Frames(1);
                }
                Press();
                yield return Frames(9);
                for(int i=0;i<4;i++)
                {
                    Look(crane ? game.Cargo.Controller.Control : deck.Helm+Vector3.up*.95f);
                    yield return Frames(1);
                }
                yield return Tap(Key.E);
                yield return Frames(25);
                if(crane && game.Craning && !game.CraneDriving)
                {
                    yield return Tap(Key.V);
                    yield return Frames(18);
                }
            }

            IEnumerator Drive(float seconds,params Key[] keys)
            {
                for(int i=0;seconds>0 && i<600;i++)
                {
                    Press(keys);
                    yield return Frames(1);
                    seconds-=Time.deltaTime;
                }
                Press();
                yield return Frames(2);
            }

            OceanWorld.World=2;
            game.Local.Park(LandingSite.Find(1));
            game.StopTurn(LandingSite.Current.Pose);
            yield return Frames(90);
            if(!Good(game.FreightLanded && heron.Parked && game.Power.Live && !game.EngineOn,"initial state")) yield break;
            yield return Approach(true);
            if(!Good(game.CraneDriving && game.CraneSeen && game.Hands.Context==Ctx.Crane,"taking crane control")) yield break;
            yield return Drive(.25f,Key.LeftArrow);
            if(!Good(heron.Parked,"stowed slew interlock")) yield break;
            yield return Drive(.6f,Key.LeftCtrl);
            if(!Good(rig["jaws"]>0 && rig["jaws"]<1 && rig["lines"]==0,"paying out before release")) yield break;
            yield return Drive(4.4f,Key.LeftCtrl);
            if(!Good(rig["jaws"]==1 && rig["lines"]>1 && rig["pins"]==0,"lowering empty frame")) yield break;

            // The frame must stop short of a raised patch below the operator's view.
            var stop=new GameObject("Heron jog clearance check");
            try
            {
                float paid=rig["lines"];
                stop.transform.position=heron.transform.TransformPoint(heron.Plan.load.roof-Vector3.up*(paid+.20f));
                stop.AddComponent<BoxCollider>().size=new(.45f,.08f,.45f);
                Physics.SyncTransforms();
                yield return Drive(.5f,Key.LeftCtrl);
                float moved=rig["lines"]-paid;
                if(!Good(moved>0 && moved<=.061f,"clearance "+moved)) yield break;
            }
            finally { UnityEngine.Object.DestroyImmediate(stop); }

            yield return Drive(.7f,Key.A,Key.W,Key.RightArrow);
            float x=rig["trolley across"],z=rig["trolley along"],yaw=rig["slew"],down=rig["lines"];
            if(!Good(x<-.08f && z>.08f && yaw< -4,"bow-relative movement")) yield break;
            yield return Drive(.22f,Key.D,Key.S,Key.LeftArrow);
            if(!Good(rig["trolley across"]>x && rig["trolley along"]<z && rig["slew"]>yaw,"reverse controls")) yield break;
            // Drive the same channels through the real pad context, including both triggers.
            var pad=InputSystem.AddDevice<Gamepad>();
            void Push(GamepadState state)
            {
                InputSystem.QueueStateEvent(pad,state);
                InputSystem.Update();
            }
            try
            {
                x=rig["trolley across"];
                yaw=rig["slew"];
                for(int i=0;i<7;i++)
                {
                    Push(new GamepadState { leftStick=Vector2.left }.WithButton(GamepadButton.DpadRight));
                    yield return Frames(1);
                }
                if(!Good(rig["trolley across"]<x && rig["slew"]<yaw,"pad trolley and slew")) yield break;
                for(int i=0;i<5;i++) { Push(new GamepadState { leftTrigger=1 }); yield return Frames(1); }
                float lowered=rig["lines"];
                for(int i=0;i<5;i++) { Push(new GamepadState { rightTrigger=1 }); yield return Frames(1); }
                Push(default);
                yield return Frames(2);
                if(!Good(lowered>down && rig["lines"]<lowered,"pad payout and retrieval")) yield break;
                down=rig["lines"];
                // Return input to the keyboard before disconnecting the test pad.
                yield return Tap(Key.LeftShift);
            }
            finally { InputSystem.RemoveDevice(pad); }
            yield return Settle("heron-jog");
            yield return Tap(Key.V);
            yield return Drive(.3f,Key.Space);
            if(!Good(!game.CraneDriving && game.Craning && rig["lines"]==down,"walk mode moved frame")) yield break;
            yield return Tap(Key.V);
            yield return Frames(14);
            yield return Tap(Key.E);
            yield return Frames(18);
            if(!Good(!game.CraneInHand && !game.CraneSeen,"returning control")) yield break;
            yield return Approach(false);
            if(!Good(game.Seat==Expedition.Station.Helm,"taking helm")) yield break;
            yield return Tap(Key.I);
            if(!Good(!game.EngineOn && game.Message.Contains("lifting frame"),"ignition interlock")) yield break;
            yield return Tap(Key.L);
            yield return Frames(12);
            if(!Good(game.GearDown && !game.Jacking && rig["lines"]==down,"gear interlock")) yield break;
            yield return Tap(Key.F);
            yield return Frames(25);
            yield return Approach(true);
            yield return Drive(8f,Key.Space);
            if(!Good(heron.Parked && rig["pins"]==0,"stow")) yield break;
            yield return Tap(Key.E);
            yield return Frames(18);
            yield return Approach(false);
            yield return Tap(Key.I);
            yield return Frames(90);
            yield return Drive(5,Key.Space);
            if(!Good(game.EngineOn && game.Local.Clearance>5,"liftoff")) yield break;
            Debug.Log($"LOOK Heron jog OK, {down:F2} m payout, trolley {x:F2} / {z:F2} m, {yaw:F1} degrees, ignition and gear blocked, stowed flight {game.Local.Clearance:F1} m");
        }
    }
}

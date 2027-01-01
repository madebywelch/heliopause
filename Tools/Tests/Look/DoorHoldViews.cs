using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("door-leaves")]
        static IEnumerator DoorLeaves(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            SitMinute(Expedition.Station.Walking);
            var rig=game.Model.Rig;
            var helm=game.Bay.Door;
            var cabin=game.Bay.CargoDoor;
            var middle=rig.Plan.Door("Door helm").center;
            Stand(new Vector3(middle.x,.05f,middle.z-1),0,0);
            game.Feet.Reset();
            yield return Frames(60);
            helm.Follow(false,0,true);
            Physics.SyncTransforms();
            Look(middle);
            yield return Frames(20);
            Save("helm-door");
            Debug.Log("LEAF before E "+game.Prompt);
            yield return Tap(Key.E);
            yield return Frames(65);
            Debug.Log("LEAF after E "+helm.Aperture);
            Save("helm-open");
            void Grid(BoxCollider leaf,string name,bool open)
            {
                Physics.SyncTransforms();
                var eye=game.eyes.transform;
                var pos=eye.position;
                var turn=eye.rotation;
                var size=leaf.size;
                bool side=size.x<size.z;
                foreach(int face in new[]{-1,1})
                {
                    int count=0;
                    for(int x=-1;x<=1;x++)
                    for(int y=-1;y<=1;y++)
                    {
                        // Sample immediately off the skin, even where a leaf slides against a wall.
                        var local=side?new Vector3(face*(size.x*.5f+.009f),y*size.y*.42f,x*size.z*.42f):
                            new Vector3(x*size.x*.42f,y*size.y*.42f,face*(size.z*.5f+.009f));
                        eye.SetPositionAndRotation(leaf.transform.TransformPoint(leaf.center+local),
                            Quaternion.LookRotation(-face*(side?leaf.transform.right:leaf.transform.forward)));
                        Call(game,"Aim");
                        if(game.Prompt.Contains((open?"Close ":"Open ")+name)) count++;
                        else Debug.Log($"LEAF miss {name} {x}/{y} {game.Prompt} {Get(game,"focus")}");
                    }
                    Debug.Log($"LEAF {name} {leaf.name} open={open} face={face} {count}/9");
                }
                eye.SetPositionAndRotation(pos,turn);
                Call(game,"Aim");
            }
            foreach(bool open in new[]{false,true})
            {
                float stroke=open?1:0;
                helm.Follow(open,stroke,true);
                cabin.Follow(open,stroke,true);
                game.steps.Slide(stroke);
                typeof(Expedition).GetField("open",Instance).SetValue(game,open);
                Grid(rig.Leaf("Door helm"),"door to the helm",open);
                Grid(rig.Leaf("Door cabin"),"door to the cabin",open);
                Grid(open?(BoxCollider)Get(game.steps,"plugLeaf"):rig.Leaf("Door"),"side door",open);
            }
            foreach(var site in new[]{HomeViews.Cabin(game),HomeViews.LeafShelter()})
            {
                Stand(HomeViews.Spot(site,new Vector3(0,.05f,0)),180,0);
                game.Feet.Reset();
                yield return Frames(90);
                var door=game.Home.Of(site).Doors[0];
                Debug.Log("LEAF "+site.Parts[door.Key].Kind);
                foreach(var leaf in door.Leaves) Grid(leaf,"door",false);
                HomeViews.OpenLeaf(site,door.Key);
                yield return Frames(120);
                Debug.Log("LEAF home aperture "+door.Aperture);
                foreach(var leaf in door.Leaves) Grid(leaf,"door",true);
            }
        }

        [LookView("door-hold")]
        static IEnumerator DoorHold(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            var hatch=game.steps.HatchBounds;
            Stand(new Vector3(hatch.min.x-1.15f,.05f,hatch.center.z),90,0);
            game.Feet.Reset();
            yield return Frames(50);
            var pad=InputSystem.AddDevice<Gamepad>();
            foreach(bool shelter in new[]{false,true})
            {
                var aim=hatch.center+Vector3.up*.32f;
                Func<float> aperture=()=>game.HatchAperture;
                if(shelter)
                {
                    var site=HomeViews.Cabin(game);
                    yield return Frames(90);
                    Stand(HomeViews.Spot(site,new Vector3(3,.05f,0)),180,0);
                    game.Feet.Reset();
                    yield return Frames(60);
                    aim=HomeViews.Spot(site,new Vector3(3,1.2f,-1.5f));
                    aperture=()=>game.Home.Of(site).Doors[0].Aperture;
                }
                Look(aim);
                yield return Frames(10);
                foreach(bool controller in new[]{false,true})
                {
                    yield return Frames(3);
                    void Use(bool down)
                    {
                        if(!controller) { if(down) Press(Key.E); else Press(); return; }
                        InputSystem.QueueStateEvent(pad,down?new GamepadState().WithButton(GamepadButton.West):new GamepadState());
                        InputSystem.Update();
                    }
                    foreach(int n in new[]{2,9,30,60})
                    {
                        string trial=$"{(shelter?"home":"Swift")} {(controller?"Square":"E")} {n}/30 s";
                        if(!game.DoorChoices || aperture()!=0) throw new Exception(trial+" start "+game.Prompt);
                        Use(true);
                        yield return Frames(n);
                        bool wheel=game.Hands.ActionWheel;
                        Use(false);
                        yield return Frames(3);
                        for(int i=0;i<100 && aperture()<1;i++) yield return Frames(1);
                        if(aperture()!=1 || game.DoorAutomatic || controller!=game.Hands.OnPad || n>=30 && !wheel)
                            throw new Exception(trial+" failed "+game.Prompt+" "+aperture()+" wheel "+wheel);
                        Debug.Log("LOOK PASS "+trial+" wheel "+wheel);
                        Use(true); yield return Frames(2); Use(false); yield return Frames(3);
                        for(int i=0;i<100 && aperture()>0;i++) yield return Frames(1);
                        yield return Frames(5);
                    }
                }
                Press(Key.E,Key.DownArrow);
                yield return Frames(24);
                if(!game.Hands.ActionWheel || game.Hands.ActionChoice!=1) throw new Exception("Auto-close missing");
                Press();
                yield return Frames(5);
                if(!game.DoorAutomatic || aperture()!=0) throw new Exception("Auto-close failed");
                Debug.Log("LOOK PASS auto-close alone shelter="+shelter);
            }
            InputSystem.RemoveDevice(pad);
        }
    }
}

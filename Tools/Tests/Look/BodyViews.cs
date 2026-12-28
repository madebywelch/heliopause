using System;
using System.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // The man under the suit in the real game: his face in the sun and in cabin
    // light, all of him from every side, at work in every seat, and what he sees
    // of himself. "body" takes all, or name some: body-face, body-whole, body-walk,
    // body-eyes, body-helm, body-trike, body-rover, body-mirror, body-crew, body-suit.
    public static partial class LookViews
    {
        static void Strip(Transform figure,Outfit outfit)
        {
            if(figure) PilotBody.Wear(figure,outfit);
        }

        static IEnumerator Bodies(float sunward)
        {
            bool Pick(string name) => Only=="body" || Array.IndexOf(Only.Split(','),name)>=0;
            var body=game.transform;
            var start=new Vector3(15,0,-4);
            Strip(game.suit,Outfit.None);
            Strip(game.pilot,Outfit.None);
            Place(start,sunward+38);
            yield return Frames(60);
            Vector3 Of(float right,float up,float ahead) => body.position+body.right*right+Vector3.up*up+body.forward*ahead;

            if(Pick("body-face"))
            {
                var eyes=Of(0,1.62f,.09f);
                yield return Photograph("body-face-sun",eyes+body.forward*.86f+body.right*.34f,eyes-Vector3.up*.05f,34,true);
                yield return Photograph("body-face-front",eyes+body.forward*.92f,eyes-Vector3.up*.05f,34,true);
                yield return Photograph("body-face-shade",eyes+body.forward*.62f-body.right*.70f,eyes-Vector3.up*.05f,34,true);
                yield return Photograph("body-face-side",eyes-body.forward*.05f+body.right*.92f,eyes-Vector3.up*.05f-body.forward*.05f,34,true);
                yield return Photograph("body-face-near",eyes+body.forward*.40f+body.right*.08f,eyes,34,true);
                yield return Photograph("body-face-back",eyes-body.forward*1.05f-body.right*.3f,eyes-body.forward*.05f,34,true);
            }
            if(Pick("body-whole"))
            {
                var middle=Of(0,.90f,0);
                yield return Photograph("body-front",middle+body.forward*3.3f+body.right*.5f+Vector3.up*.2f,middle,38,true);
                yield return Photograph("body-side",middle+body.right*3.3f+Vector3.up*.2f,middle,38,true);
                yield return Photograph("body-back",middle-body.forward*3.3f-body.right*.6f+Vector3.up*.2f,middle,38,true);
                yield return Photograph("body-hand",Of(.95f,1.02f,.55f),Of(.26f,.82f,.05f),30,true);
                yield return Photograph("body-feet",Of(.7f,.55f,1.1f),Of(0,.14f,.05f),36,true);
                yield return Photograph("body-chest",Of(.45f,1.45f,1.05f),Of(0,1.28f,0),36,true);
                // Beside the ship, to judge his size.
                Place(new Vector3(7.2f,0,5.5f),sunward+20);
                yield return Frames(20);
                yield return Photograph("body-ship",Of(1.6f,1.6f,7.5f),Of(-1.2f,1.7f,0),50,true);
                Place(start,sunward+38);
            }
            if(Pick("body-walk"))
            {
                foreach(var (name,keys_,count) in new[]{("walk",new[]{Key.W},47),("run",new[]{Key.W,Key.LeftShift},44),("crouch",new[]{Key.LeftCtrl},20)})
                {
                    Place(start,sunward+60);
                    Helmet(false);
                    yield return Frames(12);
                    Press(keys_);
                    for(int i=0;i<count;i++) yield return Frames(1);
                    for(int k=0;k<3;k++)
                    {
                        var middle=Of(0,.88f,0);
                        yield return Photograph("body-"+name+k,middle+body.right*2.9f+body.forward*1.4f+Vector3.up*.15f,middle,38,true);
                        Helmet(false);
                        for(int i=0;i<5;i++) yield return Frames(1);
                    }
                    Press();
                    yield return Frames(20);
                }
            }
            if(Pick("body-feet"))
            {
                // Boards, a sill, a step and a wedge under one foot, the other, or both.
                var stage=new GameObject("Footholds").transform;
                Place(start,sunward+38);
                Helmet(true);
                yield return Frames(20);
                var (feet,turn)=(body.position-Vector3.up*.03f,body.rotation);
                Transform Block(Vector3 at,Vector3 size,Quaternion lean)
                {
                    var block=GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
                    block.SetParent(stage,false);
                    block.SetPositionAndRotation(feet+turn*at,turn*lean);
                    block.localScale=size;
                    return block;
                }
                foreach(var (name,at,size,lean) in new[]{
                    ("board",new Vector3(.156f,.06f,.05f),new Vector3(.22f,.12f,.5f),0f), ("high",new(.156f,.11f,.05f),new(.22f,.22f,.5f),0f),
                    ("toe",new(.156f,.03f,.30f),new(.22f,.09f,.28f),0f), ("heel",new(-.156f,.03f,-.12f),new(.22f,.08f,.16f),0f),
                    ("wedge",new(.156f,.05f,.05f),new(.24f,.04f,.5f),-18f), ("sill",new(0,.04f,.10f),new(1,.10f,.07f),0f) })
                foreach(var outfit in new[]{Outfit.None,Outfit.Field})
                {
                    Strip(game.suit,outfit);
                    var block=Block(at,size,Quaternion.Euler(lean,0,0));
                    Physics.SyncTransforms();
                    Physics.IgnoreCollision(game.GetComponent<CharacterController>(),block.GetComponent<Collider>());
                    yield return Frames(20);
                    yield return Still("body-feet-"+name+(outfit==Outfit.None?"":"-suit"),feet+turn*new Vector3(1.1f,.50f,.75f),feet+turn*new Vector3(0,.26f,.05f),Vector3.up,44);
                    UnityEngine.Object.Destroy(block.gameObject);
                }
                Strip(game.suit,Outfit.None);
                UnityEngine.Object.Destroy(stage.gameObject);
            }
            if(Pick("body-eyes"))
            {
                Place(start,sunward+38);
                Helmet(false);
                foreach(float down in new[]{30f,58f,80f})
                {
                    Face(sunward+38,down);
                    yield return Frames(20);
                    Save("body-eyes-"+down);
                }
                Face(sunward+38,45);
                Press(Key.W);
                for(int i=0;i<40;i++) { yield return Frames(1); if(i is 30 or 36) Save("body-eyes-walk"+i); }
                Press();
                yield return Frames(20);
                // Whatever is on the belt, one after the other.
                foreach(var key in new[]{Key.Digit1,Key.Digit2,Key.Digit3,Key.Digit4})
                {
                    Face(sunward+38,8);
                    yield return Tap(key);
                    yield return Frames(45);
                    Save("body-eyes-"+key);
                    yield return Photograph("body-tool-"+key,Of(.9f,1.5f,1.5f),Of(0,1.2f,.1f),40,true);
                    Helmet(false);
                    yield return Tap(key);
                    yield return Frames(30);
                }
            }
            // Stand at a machine and look at it, or it will not let anybody on.
            void Beside(Vehicle machine)
            {
                game.GetComponent<CharacterController>().enabled=false;
                body.position=machine.Root.position-machine.Root.right*1.2f;
                game.eyes.transform.SetPositionAndRotation(body.position+Vector3.up*1.6f,Quaternion.LookRotation(machine.Root.position+Vector3.up*.6f-body.position-Vector3.up*1.6f));
                Physics.SyncTransforms();
                game.Mount(machine);
                if(!machine.Riding) throw new InvalidOperationException("Could not mount");
            }
            if(Pick("body-trike"))
            {
                Beside(game.Trike);
                yield return Frames(3);
                var rider=game.Trike.Root.GetComponentInChildren<PilotBody>(true);
                Strip(rider.transform,Outfit.None);
                Vector3 On(float x,float y,float z) => game.Trike.Root.TransformPoint(x,y,z);
                yield return Frames(30);
                Save("body-trike-eyes");
                Face(game.Trike.Root.eulerAngles.y,50);
                yield return Frames(20);
                Save("body-trike-down");
                var dome=rider.transform.parent.Find("PilotHelmet").GetComponent<MeshRenderer>();
                SuitRig.SetHelmetView(dome,true);
                yield return Photograph("body-trike-front",On(1.7f,1.5f,2.6f),On(0,.95f,0),42);
                yield return Photograph("body-trike-side",On(2.7f,1.2f,.1f),On(0,.85f,0),42);
                yield return Photograph("body-trike-hands",On(.75f,1.45f,1.15f),On(0,1.0f,.35f),40);
                SuitRig.SetHelmetView(dome,false);
                game.Trike.ReleaseRider();
                yield return Frames(20);
            }
            if(Pick("body-rover") && VehicleChecks.Outside(game,game.Drover))
            {
                Beside(game.Drover);
                yield return Frames(3);
                var rider=game.Drover.Root.GetComponentInChildren<PilotBody>(true);
                Strip(rider.transform,Outfit.None);
                Vector3 On(float x,float y,float z) => game.Drover.Root.TransformPoint(x,y,z);
                yield return Frames(30);
                var dome=rider.transform.parent.Find("PilotHelmet").GetComponent<MeshRenderer>();
                SuitRig.SetHelmetView(dome,true);
                yield return Photograph("body-rover-front",On(-1.6f,1.6f,2.2f),On(0,.9f,0),44);
                yield return Photograph("body-rover-side",On(-2.3f,1.3f,-.1f),On(0,.85f,0),44);
                SuitRig.SetHelmetView(dome,false);
                game.Drover.ReleaseRider();
                yield return Frames(20);
            }
            if(Pick("body-suit"))
            {
                // On again, then one arm of it off, as when he changes.
                Place(start,sunward+38);
                Helmet(true);
                foreach(var (name,left,right) in new[]{("on",false,false),("arm",true,false),("arms",true,true)})
                {
                    Strip(game.suit,Outfit.Field);
                    PilotBody.Bare(game.suit,true,left);
                    PilotBody.Bare(game.suit,false,right);
                    foreach(var part in game.suit.GetComponentsInChildren<MeshRenderer>(true))
                        if(part.name is "LeftGlove" or "LeftForearm" && left || part.name is "RightGlove" or "RightForearm" && right) part.enabled=false;
                    yield return Frames(20);
                    yield return Photograph("body-suit-"+name,Of(.5f,1.35f,2.2f),Of(0,1.05f,0),40,true);
                }
                foreach(var part in game.suit.GetComponentsInChildren<MeshRenderer>(true)) if(part.name is "LeftGlove" or "LeftForearm" or "RightGlove" or "RightForearm") part.enabled=true;
                PilotBody.Bare(game.suit,true,false);
                PilotBody.Bare(game.suit,false,false);
                Strip(game.suit,Outfit.None);
            }
            if(Pick("body-crew"))
            {
                Place(start,sunward+200);
                yield return Frames(10);
                var spot=Ground(start+Quaternion.Euler(0,sunward+200,0)*new Vector3(.4f,0,1.9f));
                var one=new CrewSuit(game,1);
                var two=new CrewSuit(game,2);
                for(int i=0;i<40;i++)
                {
                    var turn=Quaternion.Euler(0,sunward+20,0);
                    one.Show(spot+turn*Vector3.forward*(i*.01f),turn,-4,turn*Vector3.forward*.9f,false,false,1f/30);
                    two.Show(spot+turn*new Vector3(1.1f,0,.2f),turn,6,Vector3.zero,false,false,1f/30);
                    if(i==0) { Strip(GameObject.Find("Crew 1").transform,Outfit.None); Strip(GameObject.Find("Crew 2").transform,Outfit.Field); }
                    yield return Frames(1);
                }
                Helmet(false);
                Look(spot+Vector3.up*1.2f+Quaternion.Euler(0,sunward+20,0)*new Vector3(.5f,0,0));
                yield return Frames(2);
                Save("body-crew");
                two.Show(spot+Quaternion.Euler(0,sunward+20,0)*new Vector3(1.1f,0,.2f),Quaternion.Euler(0,sunward+20,0),6,Vector3.zero,false,false,1f/30,shut:0);
                yield return Photograph("body-visor-up",spot+Quaternion.Euler(0,sunward+20,0)*new Vector3(1.2f,1.62f,1.15f),spot+Quaternion.Euler(0,sunward+20,0)*new Vector3(1.1f,1.56f,.2f),36);
                one.Dispose();
                two.Dispose();
                // The same two as the crowd draws them, a few steps on.
                using var crowd=Throng.Create(game);
                for(int i=0;i<240;i++)
                {
                    var turn=Quaternion.Euler(0,sunward+20,0);
                    for(int k=0;k<5;k++) crowd.Walk(500+k,k,Ground(spot-turn*new Vector3(-.4f-1.2f*k,0,4+5*k)),turn,k%2==0?turn*Vector3.forward*1.2f:Vector3.zero,0,false,true,true,true,1,k==1?Outfit.Field:Outfit.None);
                    crowd.Draw(game.eyes,1f/30);
                    yield return Frames(1);
                    if(i==239) Save("body-crowd");
                }
            }
            if(Pick("body-helm") || Pick("body-cabin") || Pick("body-mirror"))
            {
                if(Pick("body-cabin"))
                {
                    Board(new(0,.05f,2.0f),180,0);
                    yield return Frames(40);
                    var eyes=Of(0,1.62f,.09f);
                    yield return Photograph("body-face-cabin",eyes+body.forward*.80f+body.right*.35f,eyes-Vector3.up*.05f,36,true);
                    yield return Photograph("body-cabin",eyes+body.forward*2.0f+body.right*.5f-Vector3.up*.2f,eyes-Vector3.up*.65f,52,true);
                    Helmet(false);
                }
                if(Pick("body-mirror") && UnityEngine.Object.FindAnyObjectByType<WetMirror>())
                {
                    Washroom(true);
                    yield return Frames(60);
                    foreach(var (place,feet) in new[]{("basin",new Vector3(-2.35f,.05f,-3.55f)),("door",new Vector3(-1.35f,.05f,-3.4f)),("near",new Vector3(-2.72f,.05f,-3.4f))})
                    {
                        StandFacing(feet,Vanity);
                        yield return Frames(40);
                        Save("body-mirror-"+place);
                    }
                    Washroom(false);
                }
                if(Pick("body-helm"))
                {
                    typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
                    Strip(game.pilot,Outfit.None);
                    yield return Frames(40);
                    Save("body-helm-eyes");
                    Face(0,48);
                    yield return Frames(20);
                    Save("body-helm-down");
                    var dome=game.pilot.Find("PilotHelmet").GetComponent<MeshRenderer>();
                    SuitRig.SetHelmetView(dome,true);
                    Vector3 On(float x,float y,float z) => game.pilot.TransformPoint(x,y,z);
                    yield return Photograph("body-helm-side",On(1.05f,1.35f,.75f),On(0,.95f,.05f),58);
                    yield return Photograph("body-helm-front",On(-.45f,1.35f,1.05f),On(0,1.0f,0),58);
                    yield return Photograph("body-helm-hand",On(.05f,1.35f,.45f),On(.33f,.85f,.25f),50);
                    SuitRig.SetHelmetView(dome,false);
                    if(float.IsFinite(KestrelLounge.Aft.x))
                    {
                        // From the aisle, whichever side of the seat that is. His own eyes first,
                        // because nothing brings them back into the chair.
                        var exit=(Fleet.Active.Deck??ShipType.Kestrel.Deck).LoungeExits[0];
                        SuitRig.SetHelmetView(dome,false);
                        typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Window});
                        yield return Frames(40);
                        Face(KestrelLounge.Yaw(KestrelLounge.Aft),52);
                        foreach(var outfit in new[]{Outfit.None,Outfit.Field})
                        {
                            Strip(game.pilot,outfit);
                            yield return Frames(20);
                            Save("body-lounge-eyes"+(outfit==Outfit.None?"":"-suit"));
                        }
                        SuitRig.SetHelmetView(dome,true);
                        foreach(var outfit in new[]{Outfit.None,Outfit.Field})
                        {
                            Strip(game.pilot,outfit);
                            string name="body-lounge"+(outfit==Outfit.None?"":"-suit");
                            var toward=On(0,.82f,.25f);
                            yield return Photograph(name,exit+Vector3.up*1.35f+(exit-toward).normalized*.1f,toward,64);
                            yield return Photograph(name+"-side",Vector3.Lerp(exit+Vector3.up*.95f,toward,.12f),toward,48);
                        }
                        Strip(game.pilot,Outfit.None);
                    }
                }
            }
        }
    }
}

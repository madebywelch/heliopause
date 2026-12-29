using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    // Two players at the hatch of one ship. Each presses its plate once while the
    // other watches the glove. CREW_SEE keeps what the captain saw at the touch.
    public sealed partial class TwoPilots
    {
        static bool Touching=>Environment.GetEnvironmentVariable("CREW_TOUCH")=="1";

        static void TouchChecks()
        {
            var sent=new CrewTouch.Record { Ship=3,Hand=new CrewTouch.Reach { At=new(1.5f,1.25f,-3.5f),Outward=Vector3.left,Left=true } };
            var bytes=CrewTouch.Record.Encode(sent);
            Verify(CrewTouch.Record.Decode(bytes,out var got) && got.Ship==3 && got.Hand.Left && got.Hand.At==sent.Hand.At && got.Hand.Outward==sent.Hand.Outward,
                $"a touch survives the wire in {bytes.Length} bytes");
            Verify(!CrewTouch.Record.Decode(bytes[..^1],out _) && !CrewTouch.Record.Decode(new byte[bytes.Length+1],out _),"reject a cut and a padded touch");
            sent.Hand.Outward=Vector3.zero;
            Verify(!CrewTouch.Record.Decode(CrewTouch.Record.Encode(sent),out _),"reject a touch without a direction");
            sent.Hand.At=new Vector3(float.NaN,0,0);
            Verify(CrewTouch.Record.Encode(sent)==null,"a touch nowhere is not sent");
        }

        IEnumerator PairOfHands()
        {
            AudioListener.pause=true;
            TouchChecks();
            bool pictures=IsHost && Environment.GetEnvironmentVariable("CREW_SEE") is { Length:>0 };
            // Hosting skips the normal shader preparation. Finish it before leaving the title.
            if(pictures) yield return Wait("cabin shaders ready",()=>{ Pipelines.Hurry(); return Pipelines.Ready; },120);
            crew.Shelf=Role+".";
            crew.OpenMenu();
            crew.Name=IsHost ? Captain : Visitor;
            crew.Address="127.0.0.1";
            if(IsHost) crew.Host(); else crew.Join();
            yield return Wait("connected",()=>crew.Active && !game.AtTitle && crew.Me!=null,60);
            if(crew.MenuOpen) crew.CloseMenu();
            // Boarding ends under black. Let the guest join once the captain can see.
            if(pictures) yield return Wait("the captain sees the cabin",()=>!game.Boarding && !TitleView.Covers,90);
            if(IsHost) System.IO.File.WriteAllText(System.IO.Path.Combine(Run,"listening"),"");
            yield return Wait("both pilots connected",()=>crew.Pilots?.Length==2 && Find(0)!=null && Find(1)!=null,60);
            (host,guest)=(0,1);
            yield return Wait("both landed",()=>Find(host).Frame.Landed && Find(guest).Frame.Landed);
            if(IsHost) Act(CrewAction.Invite,guest);
            else
            {
                yield return Wait("invited",()=>crew.Can(CrewAction.Accept,host));
                Act(CrewAction.Accept,host);
            }
            yield return Wait("one party",()=>Find(host).Leader==Find(guest).Leader);
            if(!IsHost) Act(CrewAction.Board,host);
            yield return Wait("guest aboard",()=>Find(guest).Aboard==host);
            if(IsHost) yield return Wait("the captain is on his feet",()=>{ if(game.Seat!=Expedition.Station.Walking && !game.ChangingSeat) Hand("Interact"); return game.Seat==Expedition.Station.Walking && !game.ChangingSeat; });
            yield return Wait("steps ready",()=>Find(host).Frame.Ramp>.96f,40);
            yield return Press(guest,"guest");
            yield return Press(host,"captain");
            yield return Drawer();
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }

        IEnumerator Press(int who,string name)
        {
            var plate=BoardingSteps.HatchPanels[0];
            bool mine=crew.LocalPeer==who;
            Place(mine ? new Vector3(1.55f,.045f,-3.25f) : new Vector3(1.65f,.045f,-4.55f));
            yield return AimControl(plate.position);
            yield return Sync(name+"-placed");
            yield return new WaitForSeconds(1.5f);
            yield return AimControl(plate.position);
            bool was=Find(host).Frame.HatchOpen;
            yield return Sync(name+"-ready");
            if(mine)
            {
                yield return new WaitForSeconds(.5f);
                Offered();
                TouchPlate.Press(new Ray(game.eyes.transform.position,game.eyes.transform.forward),hand:game.Tools.Touch);
                Hand("Interact");
                Verify(game.Tools.Touch.Active,"his own hand sets out");
            }
            else
            {
                yield return Watch(who,name,()=>Find(host).Frame.HatchOpen!=was);
            }
            yield return Wait("hatch moved for the "+name,()=>Find(host).Frame.HatchOpen!=was && (was ? Find(host).Frame.Door<.02f : Find(host).Frame.Door>.96f),40);
            yield return Sync(name+"-done");
        }

        // The guest opens a galley drawer, which has no glass, while the captain watches.
        IEnumerator Drawer()
        {
            var drawer=game.Interior.Root.Find("Pan41");
            var bounds=game.Interior.Envelope("Pan41");
            var center=bounds.center;
            center.x=bounds.max.x;
            bool mine=crew.LocalPeer==guest;
            Place(mine ? new Vector3(center.x+1.3f,.055f,center.z) : new Vector3(center.x+.85f,.055f,center.z+1.5f));
            yield return AimControl(center);
            yield return Sync("drawer-placed");
            yield return new WaitForSeconds(1.5f);
            yield return AimControl(center);
            if(mine) yield return Wait("the guest can reach the galley drawer",()=>game.Target=="Open galley drawer");
            yield return Sync("drawer-ready");
            if(mine)
            {
                yield return new WaitForSeconds(.5f);
                crew.CabinControl(true);
                Verify(game.Tools.Touch.Active && drawer.localPosition.x==0,"his own hand sets out to the drawer");
            }
            else yield return Watch(guest,"drawer",()=>drawer.localPosition.x>0);
            yield return Wait("the drawer opens on both decks",()=>drawer.localPosition.x>.33f);
            yield return Sync("drawer-done");
        }

        // What the other player sees of a hand, and when the thing it touches answers.
        IEnumerator Watch(int who,string name,Func<bool> answered)
        {
            var touches=crew.Get<CrewTouch>();
            float nearest=9, deepest=9, most=0, before=-1;
            bool pictured=false;
            double end=now+15;
            while(now<end)
            {
                yield return new WaitForEndOfFrame();
                if(before<0 && answered()) before=most;
                if(!touches.Seen(who,host,Vector3.zero,Quaternion.identity,out var hand))
                {
                    if(most>0) break;
                    continue;
                }
                most=Mathf.Max(most,hand.Raised);
                var glove=Working(who,hand.Left);
                if(!glove) { Debug.Log($"CREW TOUCH {hand.Raised:F2} without a glove"); continue; }
                var (gap,deep)=Gap(glove,hand);
                Debug.Log(FormattableString.Invariant($"CREW TOUCH {hand.Raised:F2} {(hand.Left?"left":"right")} to the plate {gap*1000:F0} mm, before its glass {deep*1000:F0} mm"));
                if(hand.Raised>.99f) Debug.Log($"CREW TOUCH at {hand.At:F2} from {Find(who).Frame.Feet:F2}");
                (nearest,deepest)=(Mathf.Min(nearest,gap),Mathf.Min(deepest,deep));
                if(pictured || hand.Raised<.99f || SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null || Environment.GetEnvironmentVariable("CREW_SEE") is not { Length:>0 } folder) continue;
                pictured=true;
                var image=ScreenCapture.CaptureScreenshotAsTexture();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder,"touch-"+name+".png"),image.EncodeToPNG());
                Destroy(image);
            }
            Verify(most>.9f,$"the watcher sees the hand go out, {name}, {most:F2}");
            // Skin within the lit field, which is 64 mm wide, and at the glass without going through.
            Verify(nearest<TouchPlate.Field*.5f && Mathf.Abs(deepest)<.004f,$"it lies on the plate, {nearest*1000:F0} mm away, {deepest*1000:F0} mm before the glass");
            yield return Wait("it answers the "+name,answered);
            Verify(before<0 || before>.8f,$"and it does not answer before the touch, {before:F2}");
        }

        static SkinnedMeshRenderer Working(int peer,bool left)
        {
            var body=GameObject.Find("Crew "+peer);
            if(!body) return null;
            foreach(var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>())
                if(skin.name=="Working hand" && skin.transform.parent.name.StartsWith(left?"Left":"Right")) return skin;
            return null;
        }

        // From the point on the glass to the nearest skin, and how far the foremost skin is before the glass.
        static (float,float) Gap(SkinnedMeshRenderer skin,in CrewTouch.Reach hand)
        {
            var mesh=new Mesh();
            skin.BakeMesh(mesh,true);
            float near=9, deep=9;
            foreach(var p in mesh.vertices)
            {
                var to=skin.transform.TransformPoint(p)-hand.At;
                near=Mathf.Min(near,to.magnitude);
                deep=Mathf.Min(deep,Vector3.Dot(to,hand.Outward));
            }
            Destroy(mesh);
            return (near,deep);
        }
    }
}

using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class LookViews
    {
        // The hauler from outside, through its rooms, at work and in the air.
        // Views are named dray-*, and "dray" alone takes them all.
        static IEnumerator Hauler()
        {
            bool all=Only=="dray";
            bool Asked(string label) => all || Wanted(label);
            IEnumerator Look(string label,Vector3 eye,Vector3 target,float fov) => Asked(label) ? Photograph(label,eye,target,fov,true) : null;
            void Call(string method) => typeof(Expedition).GetMethod(method,Instance).Invoke(game,null);
            Place(new Vector3(-10.5f,0,3),200);
            yield return Frames(90);
            float ground=-1.25f;
            yield return Look("dray-quarter",new(-17,ground+3.2f,25),new(-.5f,1.9f,1.5f),44);
            yield return Look("dray-beam",new(-27,ground+2.4f,2),new(0,2.1f,0),52);
            yield return Look("dray-stern",new(13,ground+3.4f,-26),new(0,2.2f,-4),46);
            yield return Look("dray-leg",new(-9.4f,ground+1.5f,11.6f),new(-4.6f,.4f,8.2f),46);
            yield return Look("dray-stair",new(-7.4f,ground+1.75f,4.1f),new(-2.6f,.65f,6.8f),58);
            if(Asked("dray-door") || Asked("dray-lock") || Asked("dray-lock-out"))
            {
                Call("ToggleHatch");
                yield return Frames(75);
                yield return Look("dray-door",new(-6.4f,ground+1.75f,6.9f),new(-2.4f,.95f,6.5f),62);
                yield return Look("dray-lock-out",new(1.3f,1.62f,6.6f),new(-3,.95f,6.5f),70);
                Call("ToggleHatch");
                yield return Frames(75);
            }
            yield return Look("dray-lock",new(1.45f,1.62f,5.0f),new(-1.2f,1.1f,7.6f),76);
            if(Asked("dray-steps"))
            {
                Bay("Door");
                yield return Frames(40);
                yield return Look("dray-steps",new(.1f,1.62f,5.6f),new(.06f,1.75f,9.6f),66);
                Bay("Door");
            }
            yield return Look("dray-cell",new(.1f,3.02f,9.95f),new(.05f,2.5f,14),76);
            yield return Look("dray-cab",new(.0f,3.0f,13.0f),new(0,2.35f,16),78);
            yield return Look("dray-seat",new(0,2.64f,14.22f),new(0,2.20f,16),84);
            yield return Look("dray-hold",new(-.9f,1.62f,4.1f),new(.2f,.95f,-6),74);
            if(Asked("dray-ramp") || Asked("dray-ramp-in") || Asked("dray-ramp-half"))
            {
                game.ToggleCargoRamp();
                yield return Frames(105);
                yield return Look("dray-ramp-half",new(-7.5f,ground+2.0f,-15.5f),new(0,.9f,-9.5f),60);
                yield return Frames(130);
                yield return Look("dray-ramp",new(6.6f,ground+2.1f,-18.2f),new(0,.5f,-10),62);
                yield return Look("dray-ramp-in",new(.4f,1.62f,-3.5f),new(0,.2f,-12),72);
                game.ToggleCargoRamp();
                yield return Frames(240);
            }
            if(Asked("dray-dent"))
            {
                var hull=game.damage;
                // Hold side, nacelle and a wreck of a blow on the cab's shoulder.
                hull.Contact(new Vector3(-2.6f,1.7f,1.5f),Vector3.right,9,0);
                hull.Contact(new Vector3(-6.3f,3.6f,-8),Vector3.right,17,0);
                hull.Contact(new Vector3(-2.6f,1.4f,-3.5f),Vector3.right,30,0);
                yield return Frames(60);
                yield return Look("dray-dent",new(-9.6f,ground+2.0f,-1.5f),new(-2.6f,1.7f,-1.6f),62);
                hull.Service();
                yield return Frames(30);
            }
            if(Asked("dray-aloft") || Asked("dray-aloft-below"))
            {
                Seat();
                yield return Frames(20);
                yield return Tap(Key.I);
                yield return Frames(260);
                yield return Hands(5,Key.Space);
                yield return Tap(Key.L);
                yield return Hands(3,Key.Space);
                yield return Hands(2.2f,Key.W);
                yield return Moving("dray-aloft",new(-21,4,27),new(0,1.8f,0),50);
                yield return Moving("dray-aloft-below",new(16,-5,-24),new(0,2,-2),52);
            }
        }

        static void Bay(string door)
        {
            var bay=typeof(Expedition).GetProperty("Bay").GetValue(game);
            var leaf=bay.GetType().GetProperty(door).GetValue(bay);
            leaf.GetType().GetMethod("Toggle").Invoke(leaf,null);
        }

        static void Seat() => typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{ Expedition.Station.Helm });

        static IEnumerator Hands(float seconds,params Key[] down)
        {
            for(float t=0;t<seconds;t+=Time.captureDeltaTime) { Press(down); yield return Frames(1); }
            Press();
        }

        // The ship keeps flying. Only the camera leaves the seat.
        static IEnumerator Moving(string label,Vector3 eye,Vector3 target,float fov)
        {
            if(Only!="dray" && !Wanted(label)) yield break;
            var home=game.eyes.transform;
            for(int i=0;i<16;i++)
            {
                Press(Key.W);
                yield return null;
                home.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                game.eyes.fieldOfView=fov;
                view.Repaint();
            }
            yield return new WaitForEndOfFrame();
            Save(label);
            Debug.Log("LOOK "+label);
        }
    }
}

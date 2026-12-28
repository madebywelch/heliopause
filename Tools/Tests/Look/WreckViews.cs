using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Heliopause
{
    // The same ship after one hit at each speed, on each part of the hull, from
    // outside, from the cabin and from the helm. HELIOPAUSE_LOOK_VIEWS holds
    // "wreck" and any of its parts and speeds, such as wreck,belly,50,frame.
    public static partial class LookViews
    {
        readonly struct Blow
        {
            internal readonly string Name;
            internal readonly Vector3 Point,Inward,Slide,Near,Far;
            internal Blow(string name,Vector3 point,Vector3 inward,Vector3 slide,Vector3 near,Vector3 far)
            { Name=name; Point=point; Inward=inward.normalized; Slide=slide; Near=near; Far=far; }
        }

        static bool Asked(string word) => Array.IndexOf(Only.Split(','),word)>=0;

        static void Fly(Vector3 course) => typeof(ProximityFlight).GetProperty("Velocity").SetValue(game.Local,game.Rotation*course);

        static void Blast(in Blow hit,float speed)
        {
            Fly(hit.Slide*speed);
            game.damage.Contact(hit.Point,hit.Inward,speed,0);
            Fly(Vector3.zero);
        }

        static string Readout()
        {
            var hull=game.damage;
            string text=$"Hull {hull.Integrity:0.#}% {(hull.FrameFailed?"DRIVE LOCKED":"flyable")}";
            foreach(var site in hull.SurveySites()) text+=$" | {site.Label} at {site.Point:F1}";
            return text;
        }

        // The view, and the same view while O is held.
        static IEnumerator Pair(string label,Vector3 eye,Vector3 target,float fov,bool readout=true)
        {
            game.enabled=false;
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            game.eyes.fieldOfView=fov;
            yield return Frames(26);
            while(ShaderUtil.anythingCompiling) yield return Frames(1);
            yield return Frames(3);
            Save(label);
            if(readout)
            {
                var hud=game.GetComponent<Instruments>();
                hud.enabled=true;
                game.damage.SetSurvey(game,true);
                yield return Frames(6);
                Save(label+"-readout");
                game.damage.SetSurvey(game,false);
                hud.enabled=false;
            }
            game.enabled=true;
        }

        static IEnumerator Wrecks()
        {
            yield return Frames(60);
            var light=-RenderSettings.sun.transform.forward;
            float lit=light.x>0 ? 1 : -1;
            var blows=new[]
            {
                new Blow("nose",new(lit*.35f,-.12f,13.35f),new(0,.12f,-1),new(0,-.15f,1),new(lit*3.4f,-.75f,16.6f),new(lit*9,3.2f,24)),
                new Blow("belly",new(lit*1.2f,-1.31f,1.6f),new(-lit*.12f,1,0),new(0,-.7f,.7f),new(lit*5.6f,-1.75f,5.0f),new(lit*13,-1.2f,11)),
                new Blow("flank",new(lit*4.34f,1.05f,-1.2f),new(-lit,0,0),new(lit*.6f,0,.8f),new(lit*8.6f,1.7f,1.8f),new(lit*17,3.4f,7)),
                new Blow("engine",new(lit*5.93f,1.05f,-9.6f),new(-lit,0,.12f),new(lit*.6f,0,.8f),new(lit*10.2f,2.4f,-6.4f),new(lit*17,4,-1.5f)),
                new Blow("roof",new(lit*.9f,3.45f,3),new(0,-1,0),new(0,.5f,.85f),new(lit*5.4f,5.6f,8.2f),new(lit*12,6.5f,15))
            };
            var speeds=new List<float>();
            foreach(string word in Only.Split(',')) if(float.TryParse(word,out float v)) speeds.Add(v);
            if(speeds.Count==0) speeds.AddRange(new[]{8f,15,30,50});
            bool every=!Array.Exists(blows,b=>Asked(b.Name)) && !Asked("none"), wide=Asked("far") || every, near=Asked("near") || !Asked("far");
            foreach(var hit in blows)
            {
                if(!Asked(hit.Name) && (!every || hit.Name=="roof")) continue;
                foreach(float speed in speeds)
                {
                    game.damage.Service();
                    yield return Frames(2);
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    Blast(hit,speed);
                    double struck=clock.Elapsed.TotalMilliseconds, worst=0;
                    int wait=0;
                    for(;wait<400 && !(bool)typeof(DentableHull).GetProperty("Settled",Instance).GetValue(game.damage.skin);wait++)
                    {
                        clock.Restart();
                        yield return Frames(1);
                        worst=Math.Max(worst,clock.Elapsed.TotalMilliseconds);
                    }
                    yield return Frames(4);
                    string name=$"wreck-{hit.Name}-{speed:00}";
                    Debug.Log(FormattableString.Invariant($"LOOK {name} contact {struck:F1} ms, shown after {wait} frames, longest {worst:F1} ms | {Readout()}"));
                    if(speed>=50 && Asked("braced"))
                    {
                        game.damage.Patch();
                        yield return Frames(120);
                        name+="-braced";
                        Debug.Log($"LOOK {name} | {Readout()}");
                    }
                    if(near) yield return Pair(name+"-near",hit.Near,hit.Point,46,Asked("readout"));
                    if(wide) yield return Pair(name+"-far",hit.Far,new(0,.6f,hit.Point.z*.6f),42,Asked("readout"));
                    if(Asked("rear"))
                    {
                        yield return Pair(name+"-rear",new(lit*7.4f,2.7f,-18.2f),new(lit*3.9f,1.2f,-12),44,false);
                        yield return Pair(name+"-intake",new(lit*6.6f,3.7f,-4.2f),new(lit*4.2f,1.6f,-9),44,false);
                    }
                    if(Asked("crown")) yield return Pair(name+"-crown",new(lit*9.5f,5.2f,hit.Point.z*.8f+5),new(0,1.7f,hit.Point.z*.8f),50,Asked("readout"));
                    if(Asked("helm")) yield return Pair(name+"-helm",KestrelEye(),KestrelEye()+new Vector3(-.1f,-.14f,1),66,Asked("readout"));
                    if(Asked("inside")) yield return Pair(name+"-inside",new(-lit*.9f,1.62f,Mathf.Clamp(hit.Point.z+(hit.Point.z<-6?2.6f:3),-8,13)),
                        new(lit*1.1f,2.05f,Mathf.Clamp(hit.Point.z,-9,9.5f)),66,Asked("readout"));
                }
            }
            game.damage.Service();
            if(Asked("tumble")) yield return Tumble(lit);
            if(Asked("cost"))
            {
                // The same view with a whole ship and with a wreck, in turns.
                var flank=blows[2];
                for(int round=0;round<4;round++)
                {
                    if(round%2==1) Blast(flank,50);
                    yield return Pair("wreck-cost",flank.Near,flank.Point,46,false);
                    game.enabled=false;
                    yield return Frames(200);
                    var timing=new FrameTiming[1];
                    var spent=new List<double>();
                    for(int i=0;i<120;i++)
                    {
                        FrameTimingManager.CaptureFrameTimings();
                        yield return Frames(1);
                        if(FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) spent.Add(timing[0].gpuFrameTime);
                    }
                    game.enabled=true;
                    spent.Sort();
                    Debug.Log(FormattableString.Invariant($"LOOK wreck-cost {(round%2==0?"whole":"wreck")} gpu median {(spent.Count>0?spent[spent.Count/2]:0):F2} ms, least {(spent.Count>0?spent[0]:0):F2} ms"));
                    game.damage.Service();
                    yield return Frames(20);
                }
            }
            // Other ways to lose a hull: acid, a hard set-down on water and many
            // small bumps that add up to a broken frame.
            foreach(string way in new[]{ "worn","eaten","slap","bumps" })
            {
                if(!Asked(way)) continue;
                game.damage.Service();
                yield return Frames(3);
                if(way=="worn") game.damage.Corrode(45);
                else if(way=="eaten") game.damage.Corrode(120);
                else if(way=="slap") for(int i=0;i<3;i++) game.damage.Touchdown(26,Vector3.up,false,true);
                else for(int i=0;i<60 && !game.damage.FrameFailed;i++)
                {
                    float turn=i*2.4f;
                    game.damage.Contact(new Vector3(lit*(1.5f+Mathf.Sin(turn)),-1.25f,-2+3*Mathf.Cos(turn)),Vector3.up,8.5f,0);
                }
                for(int i=0;i<400 && !(bool)typeof(DentableHull).GetProperty("Settled",Instance).GetValue(game.damage.skin);i++) yield return Frames(1);
                Debug.Log($"LOOK wreck-{way} | {Readout()}");
                yield return Pair($"wreck-{way}-far",new(lit*13,3.2f,8),new(0,.8f,-.5f),44);
                yield return Pair($"wreck-{way}-near",way=="slap" || way=="bumps" ? new(lit*6.2f,-1.3f,4.5f) : new(lit*7.4f,2.4f,1.6f),
                    way=="slap" || way=="bumps" ? new(lit*.8f,-.9f,-1) : new(lit*4,1.7f,-1.4f),48);
            }
            game.damage.Service();
        }

        static IEnumerator Settle()
        {
            for(int i=0;i<400 && !(bool)typeof(DentableHull).GetProperty("Settled",Instance).GetValue(game.damage.skin);i++) yield return Frames(1);
            yield return Frames(4);
        }

        // A ship that rolled over its drives at speed: many hard contacts round
        // both pods. Then the same wreck as another crew sees it, and a ship
        // that broke again through its field brace.
        static IEnumerator Tumble(float lit)
        {
            bool sounder=game.Hull==ShipType.Sounder;
            float side=sounder?7:5.9f,low=sounder?-.35f:-.1f,high=sounder?3.9f:2.3f;
            var hull=game.damage;
            for(int i=0;i<24;i++)
            {
                float x=i%2==0?1:-1,z=-6.6f-(i*2.3f)%5.6f,speed=9+(i*47)%230;
                Fly(new Vector3(x*.3f,-.2f,1)*Mathf.Min(speed,120));
                if(i%3==0) hull.Contact(new Vector3(x*side,1.1f,z),Vector3.left*x,speed,0);
                else if(i%3==1) hull.Contact(new Vector3(x*4.3f,low,z),new Vector3(0,1,.1f).normalized,speed,0);
                else hull.Contact(new Vector3(x*3.8f,high,z),new Vector3(-.2f*x,-1,0).normalized,speed,0);
            }
            Fly(Vector3.zero);
            yield return Settle();
            Debug.Log($"LOOK wreck-tumble | {Readout()}");
            IEnumerator Round(string name,Vector3 at)
            {
                yield return Pair(name+"-rear",at+new Vector3(lit*8.6f,2.9f,-19.5f),at+new Vector3(lit*3.2f,1.2f,-11.5f),46,false);
                yield return Pair(name+"-intake",at+new Vector3(lit*7.4f,4.4f,-3.2f),at+new Vector3(lit*4.2f,1.5f,-9),46,false);
                yield return Pair(name+"-side",at+new Vector3(lit*14,3.2f,-4.5f),at+new Vector3(lit*2,1,-8.2f),44,false);
            }
            yield return Round("wreck-tumble",Vector3.zero);

            var state=typeof(HullDamage).GetMethod("CaptureDamage",Instance).Invoke(hull,new object[]{ 1 });
            hull.Service();
            yield return Settle();
            using(var ship=new CrewShip(game))
            {
                var at=new Vector3(-lit*32,.4f,3);
                var frame=new CrewFrame { Lights=true,DeckLight=true };
                var aft=typeof(CrewShip).GetMethod("Aft",Instance);
                game.eyes.transform.position=at+new Vector3(lit*14,3,0);
                int wait=0;
                bool Still() => typeof(CrewShip).GetField("remoteHull",Instance).GetValue(ship) is DentableHull remote &&
                    (bool)typeof(DentableHull).GetProperty("Settled",Instance).GetValue(remote);
                for(;wait<600 && (wait<30 || !Still());wait++)
                {
                    ship.Show(at,Quaternion.identity,true,0,0,.05f,lights:true);
                    aft.Invoke(ship,new object[]{ -1,frame,game.Manifest,.05f,state });
                    yield return Frames(1);
                }
                Debug.Log($"LOOK wreck-tumble-peer shown after {wait} frames");
                yield return Round("wreck-tumble-peer",at);
            }

            var flank=new Vector3(lit*4.34f,1.05f,-1.2f);
            for(int i=0;i<2;i++)
            {
                hull.Contact(flank,Vector3.left*lit,50,0);
                if(i==0) hull.Patch();
            }
            yield return Settle();
            Debug.Log($"LOOK wreck-rebroken | {Readout()}");
            yield return Pair("wreck-rebroken-near",new(lit*8.6f,1.7f,1.8f),flank,46,false);
        }

        static Vector3 KestrelEye() => (Vector3)typeof(Expedition).Assembly.GetType("Heliopause.KestrelHelm").GetField("Eye",Static).GetValue(null)+new Vector3(.91f,0,8.83f);
    }
}

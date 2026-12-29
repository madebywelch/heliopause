using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // A door opened in fast flight, with the keys a pilot has: the warning, the second
    // press, the line, the reel. One name for each height, and numbers from every step.
    public static partial class LookViews
    {
        static float Pull => (float)Get(Walk,"Load")/1000;

        static void Aloft(float height,Vector3 course,Quaternion pose)
        {
            Call(Walk,"Release");
            Call(Gone,"End");
            Cruise(height,1);
            double r=OceanWorld.Radius;
            if(height<Squall.AtmosphereTop) game.Local.ManualEntry(923/r,84555/r,height,course);
            else { Station(0,new Vector3(0,1,.04f).normalized,height); if(course!=Vector3.zero) Set("Path",Thrown(height,course)); }
            game.StopTurn(pose);
            Set(game,"Holding",false);
            Set(game,"Cruising",course.magnitude>20);
            typeof(Expedition).GetField("cruiseSpeed",Instance).SetValue(game,course.magnitude);
            typeof(Expedition).GetField("minding",Instance).SetValue(game,false);
            Ajar(false,false);
            game.weather.Simulate(game,1e-4f);
        }

        static Orbit Thrown(float height,Vector3 course)
        {
            double r=OceanWorld.Radius;
            game.Local.ManualEntry(923/r,84555/r,height,course);
            return game.Local.Exit();
        }

        static float clock, worst;
        static void Tell(string label)
        {
            string fall=Fallen;
            var at=game.transform.position;
            Log($"blow {label} {clock:F1}s {Phase}/{fall} at ({at.x:F1} {at.y:F1} {at.z:F1}) {at.magnitude:F0} m speed {Pace.magnitude:F1} way {Way:F1} load {Pull:F1} kN | ship {game.Altitude:F0} m, {game.PilotSpeed:F0} m/s climb {game.VerticalSpeed:F0} orbit {game.InOrbit} cruise {game.Cruising} minding {Get(game,"Minding")} ram {Get(game,"Ram"):F2} hatch {game.HatchAperture:F2} ramp {game.CargoRamp?.Progress ?? 0:F2} draught {((Vector3)Get(game.Feet,"Draught")).magnitude:F1} | '{game.Prompt}' '{game.Message}'");
        }

        // Plays on with these keys, tells every half second and stops as soon as it is done.
        static IEnumerator Go(string label,float seconds,Func<bool> done,params Key[] held)
        {
            for(int i=0;i<seconds*30 && !done();i++)
            {
                Press(held);
                yield return Frames(1);
                clock+=1/30f;
                worst=Mathf.Max(worst,Pull);
                if(i%15==0) Tell(label);
            }
        }

        static IEnumerator Knock(Key key)
        {
            Press(key); yield return Frames(1); clock+=1/30f; Press(); yield return Frames(1); clock+=1/30f;
        }

        // Eyes on the ship, whichever way they are carried from her.
        static IEnumerator Behold(string label,float seconds)
        {
            for(int i=0;i<seconds*30;i++)
            {
                bool fall=Fallen=="Falling";
                if(Phase=="Adrift" || fall)
                {
                    var view=game.eyes.transform.rotation;
                    var to=Quaternion.Inverse(view)*(new Vector3(0,1,0)-game.eyes.transform.position).normalized;
                    float right=Mathf.Atan2(to.x,to.z)*Mathf.Rad2Deg,up=Mathf.Asin(Mathf.Clamp(to.y,-1,1))*Mathf.Rad2Deg;
                    Call(fall?Gone:Walk,"Look",Vector2.ClampMagnitude(new Vector2(right,up)*.12f,4));
                }
                Press();
                yield return Frames(1);
                clock+=1/30f;
                worst=Mathf.Max(worst,Pull);
                if(i%15==0) Tell(label);
            }
        }

        static IEnumerator Blown(string label,float height,Vector3 course,Quaternion pose,bool stern=false)
        {
            deadline+=900;
            clock=worst=0;
            game.GetComponent<Instruments>().enabled=true;
            Helmet(false);
            Aloft(height,course,pose);
            bool dray=game.Hull.Plan!=null;
            if(stern) Stand(new Vector3(dray?1.2f:1.05f,.05f,dray?-6.4f:-15.6f),180,8);
            else Stand(dray?new Vector3(-1.75f,.05f,6.5f):new Vector3(1.35f,.05f,-4.1f),dray?270:90,4);
            yield return Frames(40);
            Tell(label+" before");
            yield return Still(label+"-0-prompt");
            if(stern) game.ToggleCargoRamp(); else yield return Knock(Key.E);
            yield return Frames(4);
            Tell(label+" first press");
            yield return Still(label+"-1-warning");
            yield return Go(label+" wait",1,()=>false);
            Expect(!game.DoorOpen && !game.Venting || game.Airspeed<Expedition.Brisk,label+" the first press opens nothing");
            if(stern) game.ToggleCargoRamp(); else yield return Knock(Key.E);
            yield return Go(label+" opening",14,()=>Phase=="Adrift" || Fallen=="Falling");
            Tell(label+" out");
            if(Phase!="Adrift" && Fallen!="Falling")
            {
                yield return Still(label+"-2-door");
                yield return Go(label+" walking out",8,()=>Phase=="Adrift" || Fallen=="Falling",Key.W);
            }
            yield return Still(label+"-2-out");
            if(label=="blowout-break")
            {
                yield return Go(label+" breaking",3,()=>Fallen=="Falling");
                Tell(label+" broken");
                yield return Behold(label+" broken",.4f);
                yield return Still(label+"-2-broken");
                yield return Film(label+"-2-broken-beside",new Vector3(-24,6,-14),new Vector3(-2,0,-8),60);
            }
            yield return Behold(label+" watch",1);
            yield return Still(label+"-3-after-1s");
            yield return Behold(label+" watch",2);
            yield return Still(label+"-4-after-3s");
            yield return Behold(label+" watch",4);
            yield return Still(label+"-5-after-7s");
            Log($"blow {label} hardest pull {worst:F1} kN");
            if(Phase!="Adrift") yield break;
            var side=game.transform.position;
            yield return Beside(label+"-6-beside",side*.5f+new Vector3(-6,5,side.z<0?-34:34),side*.5f,52);
            yield return Still(label+"-6-own");
        }

        static IEnumerator Reel(string label)
        {
            game.SetHabit(ShipAir.Control.Hatch,true);
            game.SetHabit(ShipAir.Control.Ramp,true);
            yield return Go(label+" reel",4,()=>Phase!="Adrift",Key.F);
            yield return Still(label+"-7-reel");
            yield return Go(label+" reel",40,()=>Phase=="Clipped" || Phase=="Aboard",Key.F);
            Tell(label+" in");
            yield return Still(label+"-8-in");
            Expect(!game.Outside && game.Recovery<=0,label+" the reel brings the pilot in");
            yield return Go(label+" after",12,()=>!game.DoorOpen);
            Expect(!game.DoorOpen,label+" the door is shut behind the pilot");
            yield return Still(label+"-9-shut");
        }

        static IEnumerator Blowouts()
        {
            deadline+=1200;
            Log($"blow top {Squall.AtmosphereTop:F0} m");
            for(int h=0;h<76000;h+=1000) if(Squall.DensityAt(h)<Spacewalk.Carries) { Log($"blow the line begins at {h} m"); break; }
            var his=new Quaternion(-.37020570039749146f,.012986404821276665f,.006465225480496883f,.9288365244865417f);
            var up=new Vector3(22.565f,803,846.66f);
            if(Wanted("blowout-his"))
            {
                yield return Blown("blowout-his",55359,up,his);
                yield return Reel("blowout-his");
            }
            if(Wanted("blowout-40"))
            {
                yield return Blown("blowout-40",40000,new Vector3(0,0,1167),Quaternion.identity);
                // Saved and loaded on the line.
                var saved=Call(Walk,"Capture");
                var before=Suit;
                Call(Walk,"Release");
                Call(Walk,"Resume",saved);
                yield return Go("blowout-40 loaded",2,()=>false);
                Expect(Phase=="Adrift" && (Suit-before).magnitude<4,"loaded on the line where it was saved");
                yield return Reel("blowout-40");
            }
            if(Wanted("blowout-75"))
            {
                yield return Blown("blowout-75",75000,new Vector3(0,200,1150),Quaternion.identity);
                yield return Reel("blowout-75");
            }
            if(Wanted("blowout-cross"))
            {
                yield return Blown("blowout-cross",Squall.AtmosphereTop-2500,new Vector3(0,420,700),his);
                yield return Go("blowout-cross up",25,()=>game.InOrbit);
                Expect(game.InOrbit && Phase=="Adrift","on the line across the border");
                yield return Go("blowout-cross up",3,()=>false);
                yield return Still("blowout-cross-over");
                yield return Reel("blowout-cross");
            }
            if(Wanted("blowout-low"))
            {
                yield return Blown("blowout-low",500,new Vector3(0,0,100),Quaternion.identity);
                yield return Still("blowout-low-hold");
                yield return Knock(Key.E);
                yield return Go("blowout-low tapped",.2f,()=>false);
                Expect(Fallen=="Falling","a tap of E does nothing");
                yield return Go("blowout-low hold",.9f,()=>Fallen!="Falling",Key.E);
                yield return Still("blowout-low-holding");
                yield return Go("blowout-low hold",2,()=>Fallen!="Falling",Key.E);
                yield return Go("blowout-low back",1.2f,()=>false);
                yield return Still("blowout-low-back");
                Expect(!game.Outside,"picked up");
            }
            if(Wanted("blowout-break"))
            {
                yield return Blown("blowout-break",22000,new Vector3(0,0,1167),Quaternion.identity);
                Expect(Phase=="Aboard" && Fallen=="Falling","the line breaks at 1,167 m/s in thick air");
            }
            if(Wanted("blowout-orbit"))
            {
                yield return Blown("blowout-orbit",145000,new Vector3(0,0,Mathf.Sqrt(Orbit.GravityAt(145000)*((float)OceanWorld.Radius+145000))),Quaternion.identity);
                yield return Reel("blowout-orbit");
            }
            if(Wanted("blowout-33"))
            {
                yield return Blown("blowout-33",33000,new Vector3(0,0,900),Quaternion.identity);
                yield return Reel("blowout-33");
            }
            if(Wanted("blowout-crouch"))
            {
                // A crouch with a hand on the rail holds against it.
                Aloft(40000,new Vector3(0,0,1167),Quaternion.identity);
                bool dray=game.Hull.Plan!=null;
                Stand(dray?new Vector3(-1.75f,.05f,6.5f):new Vector3(1.35f,.05f,-4.1f),dray?270:90,4);
                yield return Frames(40);
                yield return Knock(Key.E);
                yield return Go("blowout-crouch wait",.5f,()=>false);
                yield return Knock(Key.E);
                Tell("blowout-crouch down");
                yield return Go("blowout-crouch hold",9,()=>Phase=="Adrift",Key.LeftCtrl);
                Expect(Phase!="Adrift" && game.HatchAperture>.99f,"a crouch holds in the open hatch");
                yield return Still("blowout-crouch");
                yield return Go("blowout-crouch let go",6,()=>Phase=="Adrift");
            }
            if(Wanted("blowout-lift"))
            {
                // Nothing under her, and she stands still.
                yield return Blown("blowout-lift",16000,Vector3.zero,Quaternion.identity);
                yield return Reel("blowout-lift");
            }
            if(Wanted("blowout-stern"))
            {
                yield return Blown("blowout-stern",40000,new Vector3(0,0,1167),Quaternion.identity,true);
                yield return Reel("blowout-stern");
            }
        }
    }
}

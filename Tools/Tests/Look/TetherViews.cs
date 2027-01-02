using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // Outside in orbit, played with the keys a pilot has. Pictures come from the
    // pilot's eyes and from a camera beside the ship, numbers from every frame.
    public static partial class LookViews
    {
        static object Walk => Get(game,"Walk");
        static object Cord => Get(Walk,"Line");
        static string Phase => Get(Walk,"State").ToString();
        static Vector3 Suit => (Vector3)Get(Walk,"Position");
        static Vector3 Pace => (Vector3)Get(Walk,"Velocity");
        static float Way => (float)Get(Cord,"Way");

        // Where the shot is taken from does not matter to the walk. Only the
        // gloves are drawn for the wearer, so hand them back to the suit.
        static IEnumerator Beside(string label,Vector3 eye,Vector3 target,float fov)
        {
            var tools=Get(game,"Tools");
            ((ToolGrip)Get(tools,"hand")).Pose(0,0,1);
            var left=Get(Get(tools,"cells"),"left");
            if(left!=null) ((ToolGrip)Get(left,"Grip")).Pose(0,0,1);
            Helmet(true);
            Vector3 was=game.eyes.transform.position;
            var look=game.eyes.transform.rotation;
            float lens=game.eyes.fieldOfView;
            game.enabled=false;
            Time.timeScale=0;
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            game.eyes.fieldOfView=fov;
            var hud=game.GetComponent<Instruments>();
            hud.enabled=false;
            // The cord is drawn as wide as this lens needs, and where this frame has the hands.
            Call(Walk,"Draw",Time.deltaTime);
            yield return Frames(40);
            while(ShaderUtil.anythingCompiling) yield return Frames(1);
            yield return Frames(3);
            Save(label);
            game.eyes.transform.SetPositionAndRotation(was,look);
            game.eyes.fieldOfView=lens;
            Helmet(false);
            hud.enabled=true;
            Time.timeScale=1;
            game.enabled=true;
            yield return Frames(2);
        }

        // One frame of play. The editor draws flat stand-ins while it compiles.
        static IEnumerator Still(string label)
        {
            Press();
            if(ShaderUtil.anythingCompiling)
            {
                Time.timeScale=0;
                while(ShaderUtil.anythingCompiling) yield return Frames(1);
                yield return Frames(3);
                Time.timeScale=1;
            }
            Save(label);
        }

        static void Stand(Vector3 feet,float yaw,float pitch)
        {
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.position=feet;
            motor.enabled=true;
            Physics.SyncTransforms();
            Face(yaw,pitch);
        }

        // Turn towards a point at the speed of a calm hand.
        static IEnumerator Turn(Func<Vector3> target,int frames,params Key[] keys)
        {
            for(int i=0;i<frames;i++)
            {
                var view=(Quaternion)Get(Walk,"View");
                var to=Quaternion.Inverse(view)*(target()-game.eyes.transform.position).normalized;
                float right=Mathf.Atan2(to.x,to.z)*Mathf.Rad2Deg,up=Mathf.Asin(Mathf.Clamp(to.y,-1,1))*Mathf.Rad2Deg;
                Call(Walk,"Look",Vector2.ClampMagnitude(new Vector2(right,up)*.12f,3));
                Press(keys);
                yield return Frames(1);
            }
        }

        static void Note(string label)
        {
            var s=Suit; var v=Pace;
            Log($"tether {label} {Phase} at {s.x:F2} {s.y:F2} {s.z:F2} speed {v.magnitude:F2} way {Way:F2} out {(float)Get(Cord,"Out"):F2} corners {(int)Get(Cord,"Corners")} tension {(float)Get(Walk,"Tension"):F2} gas {(float)Get(Walk,"Thrust"):F1} air {game.SuitSeconds:F0} kPa {game.Atmosphere.Pressure(ShipAir.Room.Cabin):F1} hold {game.Atmosphere.Pressure(ShipAir.Room.Cargo):F1} ramp {game.CargoRamp?.Progress ?? 0:F2} steps {game.steps.Deployment:F2} hatch {game.HatchAperture:F2}");
        }

        static void InSpace(float height,float sunward)
        {
            var sun=Sunlight(0);
            var up=Vector3.Slerp(sun,Vector3.Cross(sun,Vector3.right).normalized,sunward);
            Station(0,up,height);
            var path=new Orbit(Math.Atan2(up.z,up.y),Math.Asin(up.x),0);
            Set("Path",path);
        }

        // The sun this high over the horizon below, from this side of the ship.
        static void Lit(float height,float side)
        {
            var sun=Sunlight(0);
            var a=Vector3.Cross(sun,Vector3.right).normalized;
            var b=Vector3.Cross(sun,a).normalized;
            float h=height*Mathf.Deg2Rad, s=side*Mathf.Deg2Rad;
            var up=(sun*Mathf.Sin(h)+(a*Mathf.Cos(s)+b*Mathf.Sin(s))*Mathf.Cos(h)).normalized;
            Station(0,up,145000);
            Set("Path",new Orbit(Math.Atan2(up.z,up.y),Math.Asin(up.x),0));
        }

        static IEnumerator Until(string what,Func<bool> done,int limit,params Key[] keys)
        {
            for(int i=0;i<limit;i++)
            {
                if(done()) yield break;
                Press(keys);
                yield return Frames(1);
            }
            Expect(false,"tether never reached "+what);
            Note("stuck");
        }

        static IEnumerator Outing()
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            InSpace(145000,.35f);
            Helmet(false);
            Stand(new Vector3(1.35f,.05f,-4.1f),90,4);
            yield return Frames(40);
            yield return Still("01-hatch-prompt");
            Press(Key.E); yield return Frames(1); Press();
            yield return Frames(75);
            yield return Still("02-letting-the-air-out");
            Note("venting");
            yield return Until("an open hatch",()=>game.HatchAperture>.99f,500);
            Note("open");
            yield return Still("03-hatch-open");
            yield return Until("the hook",()=>Phase=="Clipped",60,Key.W);
            for(int i=0;i<12;i++) { Press(Key.W); yield return Frames(1); }
            Face(62,14);
            Press(); yield return Frames(4);
            yield return Still("04-hand-on-the-hook");
            Face(90,18);
            for(int i=0;i<16;i++) { Press(Key.W); yield return Frames(1); }
            Press(); yield return Frames(40);
            yield return Still("05-standing-in-the-hatch");
            Note("doorway");
            yield return Beside("05-hook-on-the-rail",new Vector3(4.05f,1.5f,-4.05f),new Vector3(3.2f,.95f,-3.28f),34);
            yield return Beside("05-reel-on-the-belt",game.transform.position+new Vector3(1.25f,1.35f,.45f),game.transform.position+new Vector3(.1f,1,0),34);
            yield return Beside("05-outside-in-the-hatch",new Vector3(11.5f,2.2f,-.2f),new Vector3(3.8f,.4f,-4.1f),44);
            for(int i=0;i<38;i++) { Press(Key.W); yield return Frames(1); }
            Press(); yield return Frames(20);
            Note("steps");
            yield return Still("06-on-the-steps");
            Face(96,-6);
            yield return Frames(2);
            Press(Key.Space); yield return Frames(1); Press();
            Expect(Phase=="Adrift","space pushes off the steps");
            for(int i=0;i<4;i++) { yield return Frames(9); yield return Still("07-push-off-"+i); }
            Note("pushed");
            yield return Beside("08-outside-pushing-off",Suit+new Vector3(4.5f,1.6f,6.5f),Vector3.Lerp(Suit,new Vector3(4,0,-4),.35f),50);
            yield return Turn(()=>new Vector3(2,0,-3),75);
            yield return Still("09-looking-back");
            float fastest=0,held=0;
            for(int i=0;i<900 && !(Way>25 && Pace.magnitude<.1f);i++)
            {
                fastest=Mathf.Max(fastest,Pace.magnitude);
                held=Mathf.Max(held,(float)Get(Walk,"Tension"));
                if(i%60==0) Note("drift");
                if(i==200) yield return Still("10-drifting-out");
                Press(); yield return Frames(1);
            }
            Note("end of line");
            Log($"tether fastest {fastest:F2} m/s, hardest pull {held:F2} m/s2, furthest {Way:F2} m");
            Expect(Way<31 && held<4,"the end of the line is gentle");
            yield return Frames(30);
            yield return Still("11-end-of-the-line");
            yield return Beside("12-outside-end-of-the-line",Suit+(Suit-new Vector3(2,0,-3)).normalized*5+new Vector3(1.5f,2.2f,2.4f),Vector3.Lerp(Suit,new Vector3(2,0,-3),.2f),52);
            yield return Beside("13-ship-line-and-pilot",new Vector3(16,9,26),new Vector3(14,-3,-5),56);
            // Straight down at the planet from the end of the line.
            yield return Turn(()=>Suit+new Vector3(3,-20,2),60);
            yield return Still("14-below");
            yield return Turn(()=>new Vector3(4,1,-4.1f),70,Key.F);
            for(int i=0;i<3;i++) { yield return Turn(()=>new Vector3(4,1,-4.1f),22,Key.F); yield return Still("15-hauling-in-"+i); Note("hauling"); }
            yield return Beside("16-outside-hauling",Suit+new Vector3(-1.2f,.9f,3.1f),Suit+new Vector3(0,.15f,0),42);
            int n=0;
            for(int i=0;i<1200 && Phase=="Adrift";i++)
            {
                if(i%90==0) Note("hauling");
                yield return Turn(()=>new Vector3(3.6f,1.2f,-4.1f),1,Key.F);
                if(Way<4.5f && n==0) { n=1; yield return Still("17-doorway-ahead"); yield return Beside("17-outside-doorway-ahead",new Vector3(9.5f,1.8f,-.4f),new Vector3(4.6f,.7f,-4.1f),50); }
            }
            Expect(Phase=="Boarding","hauling ends in the doorway");
            Note("boarding");
            for(int i=0;i<8 && Phase=="Boarding";i++)
            {
                Press();
                yield return Frames(11);
                yield return Still("18-entering-"+i);
                if(i==2) yield return Beside("19-outside-entering",new Vector3(8.6f,2.1f,-1.7f),new Vector3(3.9f,.7f,-4.2f),46);
            }
            yield return Until("the deck",()=>Phase!="Boarding",200);
            Note("standing");
            for(int i=0;i<3;i++) { yield return Frames(20); yield return Still("20-inside-"+i); Note("inside"); }
            yield return Until("a shut hatch",()=>!game.SideHatchOpen,300);
            yield return Until("air",()=>!game.OnSuit,900);
            Note("home");
            Expect(!game.Outside && game.Feet.Grounded && Phase=="Aboard","home on foot with the hatch shut");
        }

        // Home along the line from wherever the pilot is, then the deck.
        static IEnumerator Reel(string label,Func<Vector3> door)
        {
            for(int i=0;i<1500 && Phase=="Adrift";i++)
            {
                if(i%90==0) Note("hauling");
                yield return Turn(door,1,Key.F);
                if(i==40) yield return Still(label+"-hauling");
            }
            Expect(Phase=="Boarding",label+" hauling ends in the doorway");
            for(int i=0;i<4 && Phase=="Boarding";i++) { yield return Frames(20); yield return Still(label+"-entering-"+i); }
            yield return Until("the deck",()=>Phase!="Boarding",200);
            yield return Frames(30);
            yield return Still(label+"-inside");
            Note("inside");
            Expect(!game.Outside && game.Feet.Grounded,label+" back on the deck");
        }

        // A hand on the hull, up its flank and over the top, then home with the
        // line bent over the edge. Ends on the dark side of the planet.
        static IEnumerator OpenDoor()
        {
            Call(Walk,"Release");
            Stand(new Vector3(1.35f,.05f,-4.1f),90,4);
            for(int i=0;i<900 && !game.HatchReady();i++) yield return Frames(1);
            Press(Key.E); yield return Frames(1); Press();
            yield return Until("an open hatch",()=>game.HatchAperture>.99f,600);
            Stand(new Vector3(3.4f,.05f,-4.1f),90,0);
            yield return Until("the hook",()=>Phase=="Clipped",30);
        }

        static bool HatchReady(this Expedition ship) => !ship.SideHatchOpen && !ship.OnSuit;

        static IEnumerator Climbed()
        {
            game.GetComponent<Instruments>().enabled=true;
            InSpace(145000,.35f);
            Helmet(false);
            yield return OpenDoor();
            yield return Gripped("climb");
            Press(Key.Space); yield return Frames(1); Press(); yield return Frames(6);
            Note("kicked");
            // Over the roof to the other side by gas, so the line has to bend.
            for(int i=0;i<420;i++)
            {
                var to=(i<90?new Vector3(6.5f,6,1.5f):new Vector3(-6.5f,5.2f,1))-Suit;
                Call(Walk,"Shove",Vector3.ClampMagnitude(to,1.6f));
                yield return Turn(()=>new Vector3(0,3,0),1);
                if(i>90 && to.magnitude<.5f) break;
            }
            Note("far side");
            yield return Still("climb-3-line-over-the-roof");
            yield return Beside("climb-4-outside-line-over-the-roof",new Vector3(-3,8.5f,13),new Vector3(-.5f,3,-1),52);
            var clock=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<200;i++) { Call(Walk,"Tick",1/6000f); Call(Walk,"Draw",1/6000f); }
            Log($"tether costs {clock.Elapsed.TotalMilliseconds/200:F3} ms a frame in the editor, bent over {(int)Get(Cord,"Corners")} corners");
            yield return Reel("climb",()=>(Vector3)Get(Cord,"Last"));
            // The night side, with only the ship's own light.
            var sun=Sunlight(0);
            Station(0,-sun,145000);
            Set("Path",new Orbit(Math.Atan2(-sun.z,-sun.y),Math.Asin(-sun.x),0));
            yield return OpenDoor();
            Call(Walk,"Begin",new Vector3(2.4f,.5f,.8f));
            yield return Turn(()=>new Vector3(3,.6f,-3),120);
            yield return Still("night-1-the-open-door");
            yield return Beside("night-2-outside",Suit+new Vector3(3,1.4f,5),Vector3.Lerp(Suit,new Vector3(3,0,-4),.4f),52);
        }

        // Out along the flank and up it by hand.
        static IEnumerator Gripped(string label,Action held=null)
        {
            // Out past the jamb and forward along the flank, then stop beside it.
            Call(Walk,"Begin",new Vector3(1.9f,.35f,.2f));
            for(int i=0;i<220;i++)
            {
                var to=(i<45 ? new Vector3(5.9f,1.7f,-3.6f) : i<110 ? new Vector3(5.6f,1.7f,.4f) : new Vector3(4.95f,1.6f,.6f))-Suit;
                Call(Walk,"Shove",Vector3.ClampMagnitude(to*2,1.2f));
                yield return Turn(()=>new Vector3(3,1.3f,.6f),1);
            }
            var hand=Mouse.current;
            for(int i=0;i<130;i++)
            {
                InputSystem.QueueStateEvent(hand,new UnityEngine.InputSystem.LowLevel.MouseState().WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left));
                yield return Turn(()=>game.eyes.transform.position+new Vector3(-1,.15f,.1f),1,Key.W);
                if(i>=60) Call(Walk,"Look",new Vector2(0,-2.2f));
                if(i is 25 or 70 or 80 or 90) yield return Still(label+"-1-hands-"+i);
                if(i==100) { Note("gripping"); held?.Invoke(); yield return Still(label+"-1-hand-on-the-hull"); yield return Beside(label+"-2-outside",Suit+new Vector3(1.5f,.9f,2.2f),Suit,46); }
            }
            Note("climbed");
            Expect((bool)Get(Walk,"Gripping"),"a hand holds the hull");
            InputSystem.QueueStateEvent(hand,new UnityEngine.InputSystem.LowLevel.MouseState());
            yield return Frames(2);
        }

        // What a glove does to the rope, measured on what is drawn: how far the rope
        // is from the middle of the closed palm, how far the glove has slid along
        // it since it took the load, and how far each elbow is bent.
        sealed class Pulls
        {
            readonly float[] taken={float.NaN,float.NaN};
            internal float Gap, Slip, Straight, Bent=180, Close;
            internal int Holds;
            // How far each glove went about the wearer in the last frames, and the worst
            // frame that stands out from the ones beside it.
            readonly Vector3[] seen=new Vector3[2];
            readonly Vector2[] steps=new Vector2[2];
            internal float Jump;

            internal string Read(object rig,object rope,object line)
            {
                string text="";
                var path=(Vector3[])Get(line,"path");
                var root=(Transform)Get(line,"root");
                var fists=(Array)Get(rope,"fists");
                for(int i=0;i<2;i++)
                {
                    bool left=i==1;
                    var limb=Get(rig,left?"Left":"Right");
                    var hand=Get(limb,"hand");
                    if(hand==null) continue;
                    var palm=((GameObject)Get(hand,"root")).transform;
                    var glove=typeof(Expedition).Assembly.GetType("Heliopause.Glove");
                    var closed=Enum.Parse(glove.GetNestedType("Shape",BindingFlags.NonPublic),"Rope");
                    var grip=(UnityEngine.Pose)glove.GetMethod("Grip",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new[]{closed});
                    var middle=root.InverseTransformPoint(palm.TransformPoint(new Vector3((left?-1:1)*grip.position.x,grip.position.y,grip.position.z)));
                    var here=game.transform.InverseTransformPoint(palm.position);
                    float step=seen[i]==Vector3.zero?0:(here-seen[i]).magnitude;
                    if(steps[i].x>0 && step>0) Jump=Mathf.Max(Jump,steps[i].y-2*Mathf.Max(steps[i].x,step));
                    steps[i]=new Vector2(steps[i].y,step);
                    seen[i]=here;
                    float gap=9;
                    for(int k=1;k<path.Length;k++)
                    {
                        var d=path[k]-path[k-1];
                        var near=path[k-1]+d*Mathf.Clamp01(Vector3.Dot(middle-path[k-1],d)/Mathf.Max(1e-9f,d.sqrMagnitude));
                        gap=Mathf.Min(gap,(near-middle).magnitude);
                    }
                    Transform arm=(Transform)Get(limb,"arm"),elbow=(Transform)Get(limb,"elbow"),wrist=(Transform)Get(limb,"Wrist");
                    float bend=Vector3.Angle(arm.position-elbow.position,wrist.position-elbow.position);
                    string act=Get(fists.GetValue(i),"Act").ToString();
                    float at=(float)Get(line,"Beyond")+Vector3.Distance((Vector3)Get(line,"Last"),middle);
                    Straight=Mathf.Max(Straight,bend);
                    Bent=Mathf.Min(Bent,bend);
                    if(act=="Pull")
                    {
                        if(float.IsNaN(taken[i])) { taken[i]=at; Holds++; }
                        Gap=Mathf.Max(Gap,gap);
                        Slip=Mathf.Max(Slip,Mathf.Abs(at-taken[i]));
                    }
                    else taken[i]=float.NaN;
                    text+=FormattableString.Invariant($" | {(left?"left":"right")} {act} rope {gap*1000:F1} mm from the palm, slid {(act=="Pull"?Mathf.Abs(at-taken[i])*1000:0):F1} mm, elbow {bend:F0}");
                }
                return text;
            }

            internal void Say(string label) => Log($"hands {label}: {Holds} holds, rope at most {Gap*1000:F1} mm from the middle of a closed palm, most slip {Slip*1000:F1} mm, elbows {Bent:F0} to {Straight:F0} degrees, no glove goes more than {Jump*1000:F1} mm beyond twice its neighbouring frames");
        }

        static IEnumerator Out(Vector3 waist)
        {
            yield return OpenDoor();
            Call(Walk,"Begin",Vector3.zero);
            Set(Walk,"at",waist);
            Set(Walk,"speed",Vector3.zero);
            yield return Turn(()=>new Vector3(3.6f,1.0f,-4.1f),70);
            Set(Walk,"at",waist);
            Set(Walk,"speed",Vector3.zero);
        }

        // A picture every tenth of a second from the pilot's own eyes, from the
        // first reach on, in the sun, on the night side and close to the ship.
        // Then the same from beside the pilot.
        static IEnumerator Handed()
        {
            game.GetComponent<Instruments>().enabled=true;
            Helmet(false);
            var after=new GameObject("Afterwards").AddComponent<Afterwards>();
            foreach(var (label,from,sunny,count) in new[]{("sun",new Vector3(16,2.2f,-1.5f),true,36),("shade",new Vector3(9.5f,1.6f,-3.4f),false,30),("near",new Vector3(7.6f,1.3f,-3.9f),true,34),("left",new Vector3(21,-1.5f,3.5f),true,24),("right",new Vector3(21,-1.5f,3.5f),true,24),("night",new Vector3(13,-2.5f,-9),true,24)})
            {
                if(!Wanted("tether-hands") && !Wanted("tether-hands-"+label)) continue;
                InSpace(145000,.35f);
                if(!sunny)
                {
                    // Behind the hull, with only the planet to light the gloves.
                    var sun=Sunlight(0);
                    var up=Vector3.Slerp(sun,-Vector3.Cross(sun,Vector3.right).normalized,.62f);
                    Station(0,up,145000);
                    Set("Path",new Orbit(Math.Atan2(up.z,up.y),Math.Asin(up.x),0));
                }
                // Across the line from either side, over a planet in full light, and none at all.
                if(label=="left") Lit(20,215);
                if(label=="right") Lit(20,35);
                if(label=="night") Lit(-35,60);
                yield return Out(from);
                Log($"hands {label} sun comes from {-game.weather.daylight.transform.forward:F2} in the ship's frame, at {game.weather.daylight.intensity:F2}");
                var numbers=new Pulls();
                for(int i=0;i<count*3 && Phase!="Clipped";i++)
                {
                    string text="";
                    after.Then=()=>text=numbers.Read(Get(game.Feet,"rig"),Get(Walk,"Rope"),Cord);
                    yield return Turn(()=>new Vector3(3.6f,label=="near"?1.0f:-.2f,-4.1f),1,Key.F);
                    if(ShaderUtil.anythingCompiling)
                    {
                        Time.timeScale=0;
                        while(ShaderUtil.anythingCompiling) yield return Frames(1);
                        yield return Frames(3);
                        Time.timeScale=1;
                    }
                    if(i%3!=0) continue;
                    Log($"hands {label} {i/30f:F1} s {Phase} {Pace.magnitude:F2} m/s{text}");
                    Save($"hands-{label}-{i/3:00}");
                }
                numbers.Say(label);
                Expect(numbers.Holds>1 && numbers.Gap<.012f && numbers.Slip<.012f && numbers.Straight<165 && numbers.Bent>38 && numbers.Jump<.03f,"gloves hold the rope "+label);
                Press();
                yield return Until("the deck",()=>Phase is "Clipped" or "Aboard",1500,Key.F);
                Call(Walk,"Release");
            }
            if(!Wanted("tether-hands") && !Wanted("tether-hands-beside")) yield break;
            InSpace(145000,.35f);
            yield return Out(new Vector3(16,2.2f,-1.5f));
            for(int i=0;i<16;i++)
            {
                yield return Turn(()=>new Vector3(3.6f,1.0f,-4.1f),i==0?20:4,Key.F);
                yield return Beside($"hands-beside-{i:00}",Suit+new Vector3(-1.1f,.55f,1.75f),Suit+new Vector3(-.2f,.18f,0),44);
            }
            Call(Walk,"Release");
        }

        // The same climb over plates that a hard landing has driven in.
        static IEnumerator Dented()
        {
            game.GetComponent<Instruments>().enabled=true;
            InSpace(145000,.35f);
            Helmet(false);
            var skin=game.damage.skin;
            Vector3 Plate(Vector3 from,Vector3 way)
            {
                var with=new object[]{from,way,null};
                Expect((bool)skin.GetType().GetMethod("Surface",Instance).Invoke(skin,with),"there are plates");
                return (Vector3)with[2];
            }
            // On the shoulder of the hull, where the climb has its hands.
            var inward=new Vector3(-.7f,-.7f,0).normalized;
            game.damage.Contact(Plate(new Vector3(4.5f,4.6f,.9f),inward),inward,9,0);
            for(int i=0;i<600 && !(bool)Get(skin,"Settled");i++) yield return Frames(1);
            yield return OpenDoor();
            // Palms lie on metal that has moved, not where the metal was.
            yield return Gripped("dent",()=>{
                float deepest=0;
                foreach(var palm in (Array)Get(Get(Walk,"gloves"),"palms"))
                {
                    var at=(Vector3)Get(palm,"At");
                    var up=(Vector3)Get(palm,"Out");
                    // Bent metal also moves sideways, so look for the nearest of it.
                    var side=Vector3.Cross(up,Vector3.forward).normalized;
                    var along=Vector3.Cross(side,up);
                    float near=float.PositiveInfinity,pushed=0;
                    for(int x=-10;x<=10;x++) for(int z=-10;z<=10;z++)
                    {
                        var rest=Plate(at+up*.6f+side*(x*.03f)+along*(z*.03f),-up);
                        var bent=(Vector3)Call(skin,"WetSurface",rest);
                        if((bent-at).magnitude>=near) continue;
                        near=(bent-at).magnitude;
                        pushed=(bent-rest).magnitude;
                    }
                    deepest=Mathf.Max(deepest,pushed);
                    Log($"dent palm at {at:F3} is {near*100:F1} cm from plate that was pushed in {pushed*100:F1} cm");
                    Expect(near<.09f,"a palm rests on the dented plate");
                }
                Expect(deepest>.02f,"a hand is on the dent");
            });
            yield return Reel("dent",()=>(Vector3)Get(Cord,"Last"));
        }

        // A crew mate outside, as the next player sees them.
        static IEnumerator Mated()
        {
            game.GetComponent<Instruments>().enabled=true;
            InSpace(145000,.35f);
            Helmet(false);
            var stage=MateStage.Open(game);
            yield return OpenDoor();
            stage.Take(true);
            yield return Frames(20);
            stage.Name("steps");
            for(int i=0;i<34;i++) { Press(Key.W); yield return Frames(1); }
            Press(); yield return Frames(16);
            stage.Name("standing");
            yield return Frames(6);
            Call(Walk,"Begin",new Vector3(1.5f,.35f,.5f));
            yield return Turn(()=>new Vector3(9,2,9),150);
            stage.Name("adrift");
            yield return Turn(()=>new Vector3(2,0,-3),220);
            stage.Name("far");
            yield return Turn(()=>(Vector3)Get(Cord,"Last"),150,Key.F);
            stage.Name("hauling");
            Press(); yield return Frames(10);
            for(int i=0;i<330;i++)
            {
                var to=(i<220 ? new Vector3(5.7f,1.7f,.4f) : new Vector3(4.95f,1.6f,.6f))-Suit;
                Call(Walk,"Shove",Vector3.ClampMagnitude(to*2,2.5f));
                yield return Turn(()=>new Vector3(3,1.3f,.6f),1);
            }
            var hand=Mouse.current;
            for(int i=0;i<110;i++)
            {
                InputSystem.QueueStateEvent(hand,new UnityEngine.InputSystem.LowLevel.MouseState().WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left));
                yield return Turn(()=>game.eyes.transform.position+new Vector3(-1,.15f,.1f),1,Key.W);
                if(i==80) stage.Name("climbing");
            }
            InputSystem.QueueStateEvent(hand,new UnityEngine.InputSystem.LowLevel.MouseState());
            for(int i=0;i<1500 && Phase=="Adrift";i++) yield return Turn(()=>(Vector3)Get(Cord,"Last"),1,Key.F);
            stage.Name("entering");
            yield return Until("the deck",()=>Phase!="Boarding",200);
            yield return Frames(30);
            stage.Name("home");
            yield return Frames(5);
            stage.Take(false);
            Log($"mate reel {stage.Length} frames");

            // The same outing again, watched from the open hatch.
            yield return OpenDoor();
            stage.Play("adrift");
            for(int i=0;i<3000 && !stage.Crowded;i++) yield return Frames(1);
            Expect(stage.Crowded,"the crowd can draw people");
            void LookAtMate()
            {
                var to=(stage.Where+Vector3.up-game.eyes.transform.position).normalized;
                Face(Mathf.Atan2(to.x,to.z)*Mathf.Rad2Deg,-Mathf.Asin(to.y)*Mathf.Rad2Deg);
            }
            IEnumerator Watch(string mark,int before)
            {
                stage.Play(mark,0,before);
                stage.Playing=true;
                while(stage.Now<stage.Mark(mark))
                {
                    LookAtMate();
                    Press(); yield return Frames(1);
                }
                stage.Playing=false;
                Log($"mate {mark} {stage.State}");
            }
            foreach(var (mark,back,side) in new[]{("adrift",120,new Vector3(1.6f,.7f,2.6f)),("far",150,new Vector3(2.2f,.8f,2.2f)),
                ("hauling",100,new Vector3(-1.1f,.7f,2.4f)),("climbing",70,new Vector3(1.7f,.7f,1.6f)),("standing",20,new Vector3(3.2f,.5f,2.4f))})
            {
                yield return Watch(mark,back);
                // The jamb hides the flank from there.
                if(mark!="climbing") yield return Still($"mate-{mark}-from-the-doorway");
                var chest=stage.Where+stage.Turned*Vector3.up;
                yield return Beside($"mate-{mark}-close",chest+side,chest,48);
                Log($"mate {mark} beside {stage.State}");
                if(mark=="far") foreach(float away in new[]{12f,30f,120f,300f})
                {
                    var eye=chest+new Vector3(.5f,.15f,.85f).normalized*away;
                    yield return Beside($"mate-from-{away:000}-m",eye,chest,away>100?6:Mathf.Min(48,200/away));
                    game.enabled=false;
                    game.eyes.transform.position=eye;
                    yield return Frames(4);
                    Log($"mate from {away:F0} m {stage.State}");
                    game.enabled=true;
                    yield return Frames(2);
                }
            }
            // Two pulls of somebody else, a picture every fifth of a second.
            var theirs=new Pulls();
            var after=new GameObject("Afterwards").AddComponent<Afterwards>();
            stage.Play("hauling",0,75);
            stage.Playing=true;
            for(int i=0;i<30;i++)
            {
                for(int k=0;k<2;k++)
                {
                    after.Then=()=>{ if(stage.Hands is var (rig,rope,line) && rig!=null) Log($"mate hands{theirs.Read(rig,rope,line)}"); };
                    Press(); yield return Frames(1);
                }
                if(i%3!=2) continue;
                stage.Playing=false;
                var chest=stage.Where+stage.Turned*Vector3.up;
                yield return Beside($"mate-hands-{i/3:00}",chest+stage.Turned*new Vector3(1.75f,.45f,1.2f),chest+stage.Turned*new Vector3(0,.1f,.25f),44);
                stage.Playing=true;
            }
            stage.Playing=false;
            theirs.Say("mate");
            Expect(theirs.Holds>1 && theirs.Gap<.012f && theirs.Slip<.012f,"a crew mate holds the rope");
            // The whole of it, frame by frame, through the handover on the deck.
            stage.Play("steps");
            stage.Playing=true;
            while(stage.Now<stage.Length-1) { Press(); yield return Frames(1); }
            Log($"mate home {stage.State}");
            // And from another ship, forty metres away.
            stage.Play("adrift",40,60);
            while(stage.Now<stage.Mark("adrift")) yield return Frames(1);
            stage.Playing=false;
            IEnumerator FromHatch(string label)
            {
                LookAtMate();
                Press(); yield return Frames(3);
                yield return Still(label);
            }
            yield return FromHatch("mate-neighbour-from-the-doorway");
            Log($"mate across the gap {stage.State}");
            Expect(stage.Distance is >15 and <35 && stage.Visible,"mate at the neighbouring ship");
            var there=stage.Where+stage.Turned*Vector3.up;
            yield return Beside("mate-on-another-ship",there+new Vector3(-5,1.4f,-6.5f),there+new Vector3(2.2f,-.3f,1.2f),54);
            // Back at the player's eye. Cross the person cutoff and come back.
            foreach(float metres in new[]{343f,390f,343f})
            {
                stage.Play("adrift",metres);
                Press(); yield return Frames(3);
                Log($"mate ship {metres:F0} m {stage.State}");
                Expect(metres<350 ? stage.Distance is >315 and <340 && stage.Visible :
                    stage.Distance>350 && !stage.Visible,"mate leaves and returns in a suit");
            }
            yield return FromHatch("mate-returned-from-the-doorway");
            Expect(stage.Trouble.Length==0,"mate "+stage.Trouble);
            if(stage.Trouble.Length==0) Log($"mate wore a whole suit in every in-range frame on the line");
            UnityEngine.Object.Destroy(stage.gameObject);
        }

        // Two people on two lines from one rail, the map in between, and a captain
        // who tries every key while somebody is outside.
        static IEnumerator Crewed()
        {
            game.GetComponent<Instruments>().enabled=true;
            InSpace(145000,.35f);
            Helmet(false);
            var stage=MateStage.Open(game);
            yield return OpenDoor();
            stage.Take(true);
            Call(Walk,"Begin",new Vector3(1.5f,.35f,.5f));
            yield return Turn(()=>new Vector3(9,2,9),170);
            stage.Name("adrift");
            yield return Turn(()=>new Vector3(2,0,-3),90);
            stage.Take(false);
            yield return Reel("crew",()=>(Vector3)Get(Cord,"Last"));

            yield return OpenDoor();
            stage.Play("adrift",0,90);
            stage.Playing=true;
            Call(Walk,"Begin",new Vector3(1.4f,.5f,-.9f));
            yield return Turn(()=>stage.Where+Vector3.up,150);
            yield return Still("crew-1-the-other-line");
            yield return Beside("crew-2-two-lines",new Vector3(17,5,6),Vector3.Lerp(Suit,stage.Where,.5f)+new Vector3(-1.5f,.2f,0),50);
            yield return Beside("crew-3-two-hooks",new Vector3(4.25f,1.5f,-3.95f),new Vector3(3.2f,.95f,-3.28f),34);

            // The map outside. Keys held over it must not reach the suit.
            var gas=(float)Get(Walk,"Thrust");
            Press(Key.M); yield return Frames(1); Press(); yield return Frames(20);
            Expect(game.Map.Open,"M opens the map outside");
            for(int i=0;i<40;i++) { Press(Key.W,Key.F,Key.LeftShift); yield return Frames(1); }
            Expect(Phase=="Adrift" && !(bool)Get(Walk,"Hauling") && (float)Get(Walk,"Thrust")==gas,"keys held over the map move nobody");
            Press(); yield return Frames(2);
            yield return Still("crew-4-map-outside");
            Press(Key.K); yield return Frames(1); Press(); yield return Frames(4);
            foreach(char c in "Wreck of four")
            {
                InputSystem.QueueTextEvent(keys,c);
                InputSystem.Update();
                yield return Frames(1);
            }
            Expect((bool)Get(game.Map,"Naming") && Phase=="Adrift" && (float)Get(Walk,"Thrust")==gas,"a name with W, F and spaces in it moves nobody");
            yield return Still("crew-5-naming-a-place");
            Press(Key.Enter); yield return Frames(1); Press(); yield return Frames(2);
            Press(Key.M); yield return Frames(1); Press(); yield return Frames(10);
            Expect(!game.Map.Open && Phase=="Adrift","back outside after the map");
            yield return Reel("crew-6",()=>(Vector3)Get(Cord,"Last"));

            // At the helm with the mate still out there.
            Call(Walk,"Release");
            Set("EngineOn",true);
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            for(int i=0;i<200 && !game.DriveReady;i++) yield return Frames(1);
            stage.Play("adrift");
            yield return Frames(4);
            stage.Enlist(true);
            yield return Frames(4);
            Expect(game.CrewOutside,"the ship knows that somebody is outside");
            var pace=game.Path.LocalVelocity;
            foreach(var held in new[]{Key.W,Key.S,Key.A,Key.D,Key.Q,Key.E,Key.Space,Key.C,Key.X,Key.Z,Key.H,Key.J,Key.T,Key.R,Key.I,Key.UpArrow,Key.LeftArrow})
            {
                Set(game,"notice","");
                Press(held); yield return Frames(12);
                Expect(game.CrewFlightCue==Expedition.DrivesLocked && game.Message!=Expedition.DrivesLocked && game.EngineOn && !game.Cruising && !game.Holding && !game.Boosting && game.Warp==1 &&
                    !game.Route.Active && !game.Route.Assisting && game.FlightInput==Vector3.zero,$"{held} at the helm moves nothing and says why, {game.Message}");
                Press(); yield return Frames(2);
            }
            Expect((game.Path.LocalVelocity-pace).magnitude<30,"the ship only coasts");
            Press(Key.W); yield return Frames(2);
            yield return Still("crew-7-helm-locked");
            Press(Key.V); yield return Frames(1); Press(); yield return Frames(20);
            yield return Still("crew-8-seen-from-the-helm-camera");
            Press(Key.V); yield return Frames(1); Press(); yield return Frames(4);
            stage.Enlist(false);
            yield return Frames(4);
            Expect(!game.CrewOutside,"nobody left outside");
            Press(Key.Z); yield return Frames(1); Press(); yield return Frames(2);
            Expect(game.Cruising && game.FlightInput.z>0,"the drives answer again");
            UnityEngine.Object.Destroy(stage.gameObject);
        }

        // A second press does not wait for the air.
        static IEnumerator Rushed()
        {
            game.GetComponent<Instruments>().enabled=true;
            InSpace(145000,.35f);
            Helmet(false);
            Stand(new Vector3(1.35f,.05f,-4.1f),90,4);
            yield return Frames(40);
            Press(Key.E); yield return Frames(1); Press(); yield return Frames(4);
            Press(Key.E); yield return Frames(1); Press();
            yield return Until("an opening hatch",()=>game.HatchAperture>.05f,300);
            for(int i=0;i<6;i++) { yield return Frames(7); yield return Still("rush-"+i); Note("rush"); }
            for(int i=0;i<700 && !(Way>20 && Pace.magnitude<.15f);i++) { if(i%60==0) Note("thrown"); Press(); yield return Frames(1); }
            Note("caught");
            Expect(Phase=="Adrift" && Way<31,"the line catches whoever is blown out");
            yield return Beside("rush-caught",Suit+new Vector3(3,1.5f,4),Vector3.Lerp(Suit,new Vector3(3,0,-4),.2f),55);
            yield return Reel("rush",()=>new Vector3(3.6f,1.2f,-4.1f));
        }

        // Standing outside with no key pressed while the air runs down. Watching
        // the planet all the way in, the picture may not turn by itself.
        static IEnumerator Aired()
        {
            game.GetComponent<Instruments>().enabled=true;
            InSpace(145000,.35f);
            Helmet(false);
            yield return OpenDoor();
            Face(96,12);
            for(int i=0;i<38;i++) { Press(Key.W); yield return Frames(1); }
            Press();
            Set(game,"suitSeconds",170d);
            yield return Frames(20);
            Note("warned");
            yield return Still("air-1-warning-on-the-steps");
            Set(game,"suitSeconds",121d);
            yield return Until("the reel",()=>Phase!="Clipped",120);
            var look=(Quaternion)Get(Walk,"View");
            float turned=0;
            for(int i=0;i<900 && Phase!="Clipped" && Phase!="Aboard";i++)
            {
                if(i%30==12) yield return Still($"air-2-reeled-in-{i:000}");
                if(i==45) yield return Beside("air-3-outside",new Vector3(9.4f,1.9f,-.9f),new Vector3(3.9f,.4f,-4.2f),48);
                Press(); yield return Frames(1);
                if(Phase is "Adrift" or "Boarding") turned=Mathf.Max(turned,Quaternion.Angle(look,(Quaternion)Get(Walk,"View")));
            }
            Log($"tether the view turned {turned:F1} degrees by itself on the way in");
            Expect(turned<1,"where to look stays with the pilot");
            yield return Frames(8);
            yield return Still("air-4-inside");
            yield return Until("a shut hatch",()=>!game.SideHatchOpen,300);
            yield return Until("air",()=>!game.OnSuit,900);
            Note("breathing");
            Expect(!game.Lost && game.SuitSeconds>60,"home with air to spare and no key pressed");
        }

        static IEnumerator Button()
        {
            Stand(new Vector3(1.05f,.05f,-7.65f),90,0);
            for(int i=0;i<8;i++)
            {
                yield return Frames(4);
                var to=game.Model.Rig.Plan.Door("Ramp").panels[0].position-game.eyes.transform.position;
                Face(Mathf.Atan2(to.x,to.z)*Mathf.Rad2Deg,-Mathf.Asin(to.normalized.y)*Mathf.Rad2Deg);
            }
        }

        // The stern with the hold still full and nobody braced, then left alone
        // out there until the air runs low.
        static IEnumerator Blown()
        {
            game.GetComponent<Instruments>().enabled=true;
            InSpace(145000,.35f);
            Helmet(false);
            yield return Button();
            Press(Key.E); yield return Frames(1); Press(); yield return Frames(3);
            Press(Key.E); yield return Frames(1); Press();
            Face(180,8);
            for(int i=0;i<300 && Phase!="Adrift";i++) { if(i%12==0) { yield return Still($"blown-1-{i:000}"); Note("rush"); } yield return Frames(1); }
            Note("thrown");
            Expect(Phase=="Adrift" && Pace.magnitude>2,"a full hold throws an unbraced pilot out");
            yield return Frames(20);
            yield return Turn(()=>new Vector3(0,.5f,-7),40);
            yield return Still("blown-2-looking-back");
            yield return Beside("blown-3-outside",new Vector3(9,3.5f,-21),Vector3.Lerp(Suit,new Vector3(0,0,-9),.5f),56);
            for(int i=0;i<240;i++) yield return Frames(1);
            Set(game,"suitSeconds",121d);
            yield return Until("the reel",()=>(bool)Get(Walk,"Returning"),90);
            yield return Still("blown-4-the-reel-pulls");
            yield return Until("the deck",()=>Phase is "Clipped" or "Aboard",1500);
            Note("landed");
            yield return Until("a shut stern",()=>game.CargoRamp.Safe,400);
            yield return Still("blown-5-shut-behind");
            yield return Until("air",()=>!game.OnSuit,900);
            Note("breathing");
            Expect(!game.Lost && game.SuitSeconds>30,"home through the stern with no key pressed");
        }

        static IEnumerator Sterned()
        {
            game.GetComponent<Instruments>().enabled=true;
            InSpace(145000,.35f);
            Helmet(false);
            yield return Button();
            yield return Still("stern-01-prompt");
            Press(Key.E); yield return Frames(1); Press();
            Expect(game.Venting && !game.RampRequested,"the stern lets its air out first");
            yield return Frames(30);
            yield return Still("stern-01-venting");
            Press(Key.E); yield return Frames(1); Press(Key.LeftCtrl);
            yield return Until("a moving ramp",()=>game.RampRequested,10,Key.LeftCtrl);
            Face(180,6);
            // Braced against the rush, hand on the rail.
            for(int i=0;i<300 && !game.CargoRamp.Open;i++)
            {
                Press(Key.LeftCtrl); yield return Frames(1);
                if(i is 40 or 66 or 74) { Note("bracing"); yield return Still("stern-02-rush-"+i); }
            }
            Press(); yield return Frames(10);
            Note("braced");
            Expect(Phase!="Adrift" && game.CargoRamp.Open,"a braced pilot keeps the deck");
            yield return Still("stern-03-open");
            yield return Until("the hook",()=>Phase=="Clipped",90,Key.W);
            for(int i=0;i<40;i++) { Press(Key.W); yield return Frames(1); }
            Note("ramp");
            yield return Still("stern-04-on-the-ramp");
            yield return Beside("stern-05-outside-on-the-ramp",new Vector3(7.5f,2.6f,-17),new Vector3(.4f,.7f,-9.5f),50);
            yield return Beside("stern-05-hook",new Vector3(.9f,1.6f,-9.2f),new Vector3(1.8f,1.15f,-8.4f),40);
            yield return Until("the end of the ramp",()=>Phase=="Adrift",400,Key.W);
            Note("off the end");
            for(int i=0;i<60;i++) { Press(Key.W); yield return Frames(1); }
            yield return Turn(()=>new Vector3(0,1,-8),70);
            yield return Still("stern-06-looking-back");
            for(int i=0;i<900 && !(Way>25 && Pace.magnitude<.15f);i++) { if(i%90==0) Note("drift"); Press(); yield return Frames(1); }
            Note("end of line");
            yield return Still("stern-07-end-of-the-line");
            yield return Beside("stern-08-outside",Suit+new Vector3(3.5f,2,-4.5f),Vector3.Lerp(Suit,new Vector3(0,0,-5),.25f),56);
            yield return Reel("stern-09",()=>new Vector3(0,1.3f,-7.5f));
        }

        static IEnumerator OverTheNose(bool horizon)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            game.Settings.hud=game.Settings.markers=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            SitMinute(Expedition.Station.Walking);
            if(game.EngineOn) game.HelmAction("Engine");
            Lit(42,35);
            var door=game.steps.HatchBounds;
            Stand(new Vector3(door.min.x-1.15f,.05f,door.center.z),90,0);
            game.Feet.Reset();
            game.Wear(Outfit.Cabin);
            Set(game,"suitSeconds",(double)Outfits.Of(Outfit.Cabin).Tank);
            game.BeginQuests(new JourneyRecord { Learned=new[]{(int)Inventory.Tool.Lamp},
                PinnedQuest=(int)Quest.Lamp, PersonalQuests=1<<(int)Quest.Iron });
            yield return Frames(60);
            QuestPlan Plan() => game.QuestText((int)Quest.Nose);
            Expect(game.QuestDone(Quest.Iron) && game.QuestDone(Quest.Lamp) && game.QuestPin==Quest.Lamp,"old ticks and pin");
            foreach(int height in new[]{720,1080})
            {
                Resize(height*16/9,height);
                game.OpenQuests();
                for(int i=Array.IndexOf(QuestBits.Order,Quest.Lamp);i<Array.IndexOf(QuestBits.Order,Quest.Nose);i++)
                    hud.QuestInput(Instruments.MenuStep.Down);
                yield return Frames(18);
                if(!horizon) Save("nose-first-"+height);
                hud.QuestInput(Instruments.MenuStep.More);
                for(int i=0;i<Plan().Steps.Length;i++) hud.QuestInput(Instruments.MenuStep.Down);
                yield return Frames(10);
                if(!horizon) Save("nose-last-"+height);
                if(height==1080) hud.QuestInput(Instruments.MenuStep.Use);
                game.CloseQuests();
            }
            Expect(game.QuestPin==Quest.Nose && Plan().Door && Plan().Checked(4),"suited in daylight");
            game.OpenToSpace();
            yield return Until("open side door",()=>game.HatchAperture>.99f,900);
            Expect(Plan().Checked(5) && !Plan().Checked(6),"step out");
            Face(90,0);
            yield return Until("release",()=>Phase=="Adrift",400,Key.W);
            Press();
            Note("nose-out");
            Expect(Plan().Stage==QuestStage.Nose,"on the line");
            yield return Turn(()=>game.NoseMark,90);
            if(!horizon) yield return Still("nose-drift");
            yield return Until("push",()=>Pace.z>1.25f,350,Key.W);
            yield return Until("past bow",()=>Suit.z>7.6f,900);
            yield return Until("braked",()=>Pace.magnitude<.05f,400,Key.LeftShift);
            Press();
            Note("nose-braked");
            Expect(Plan().Stage==QuestStage.Swift,"past the bow, facing away");
            game.QuestsHidden=true;
            yield return Turn(()=>Vector3.up,125);
            var record=new JourneyRecord();
            game.CaptureQuests(record);
            Expect(record.SawSwift && !game.QuestDone(Quest.Nose),"look without guidance");
            game.BeginQuests(JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(record)));
            game.QuestsHidden=false;
            Expect(Plan().Checked(8) && Plan().Door && !Plan().Checked(9),"continue on the line");
            yield return Frames(25);
            yield return Still(horizon?"swift-over-vesper":"A1");
            var eye=game.eyes;
            var disc=FlightScenery.Disc(0);
            float down=90-Vector3.Angle(game.Rotation*eye.transform.forward,(Vector3)disc);
            Log($"tether sky {RenderSettings.skybox?.shader.name} {eye.clearFlags} height {game.Altitude:F0} disc {disc.w:F4} down {down:F1} fov {eye.fieldOfView:F1}");
            Note("nose-view");
            yield return Until("back on deck",()=>!game.Walk.Floating,1600,Key.F);
            Press();
            Note("nose-back");
            Expect(Plan().Checked(9) && !game.LineAirLow,"back with reserve");
            yield return Until("clear of door",()=>!game.HatchBlocked,300);
            if(game.HatchRequested) Call(game,"ToggleHatch",false);
            yield return Until("sealed",()=>!game.SideHatchOpen,400);
            yield return Until("refilling",()=>game.QuestDone(Quest.Nose),1200);
            Note("nose-refill");
            game.CaptureQuests(record);
            game.BeginQuests(record);
            Expect(game.QuestDone(Quest.Nose) && game.QuestDone(Quest.Iron),"Continue with both ticks");
            game.BeginQuests(new JourneyRecord { HasQuestHistory=true, SplitQuests=true, WorkshopQuests=record.WorkshopQuests });
            Expect(CrewWelcome.StartingQuest(Quest.Nose)==Quest.Iron && !game.QuestDone(Quest.Nose) &&
                !Plan().Checked(8),"guest starts with no borrowed view");

            if(horizon) yield break;

            // A second composition for the choice of light and side only.
            Lit(14,-60);
            game.OpenToSpace();
            yield return Until("second opening",()=>game.HatchAperture>.99f,900);
            Face(90,0);
            yield return Until("second release",()=>Phase=="Adrift",400,Key.W);
            Set(Walk,"at",new Vector3(-6,7,9));
            Set(Walk,"speed",Vector3.zero);
            yield return Turn(()=>Vector3.up,130);
            yield return Still("B1");
        }

        static IEnumerator Tethered()
        {
            deadline+=1800;
            if(Wanted("tether-nose") || Wanted("tether-horizon")) yield return OverTheNose(Wanted("tether-horizon"));
            if(Wanted("tether")) yield return Outing();
            if(Wanted("tether-hands") || Wanted("tether-hands-sun") || Wanted("tether-hands-shade") || Wanted("tether-hands-near") || Wanted("tether-hands-beside")) yield return Handed();
            if(Wanted("tether-satellite")) yield return Satellite();
            else if(Wanted("tether-satellite-distance")) yield return Satellite(true);
            if(Wanted("tether-climb")) yield return Climbed();
            if(Wanted("tether-dent")) yield return Dented();
            if(Wanted("tether-mate")) yield return Mated();
            if(Wanted("tether-crew")) yield return Crewed();
            if(Wanted("tether-rush")) yield return Rushed();
            if(Wanted("tether-air")) yield return Aired();
            if(Wanted("tether-stern")) yield return Sterned();
            if(Wanted("tether-blown")) yield return Blown();
        }
    }
}

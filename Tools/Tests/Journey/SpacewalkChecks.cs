#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEngine;
using Rail=Heliopause.Lifeline.Rail;
using Phase=Heliopause.Spacewalk.Phase;

namespace Heliopause
{
    // Outside in orbit on both ships, stepped by hand. The promise under test is
    // that a line always brings its pilot home, from anywhere around the hull.
    public static partial class JourneyPlayChecks
    {
        const float Tick=1f/60;
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        static void Set(Expedition game,string name,object value) => typeof(Expedition).GetProperty(name,Hidden).SetValue(game,value);
        static void Field(Expedition game,string name,object value) => typeof(Expedition).GetField(name,Hidden).SetValue(game,value);

        static void Unfold(Expedition game,float steps) => typeof(BoardingSteps).GetProperty("Deployment").SetValue(game.steps,steps);

        static void Put(Expedition game,Vector3 feet)
        {
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.SetPositionAndRotation(feet,Quaternion.identity);
            motor.enabled=true;
            Physics.SyncTransforms();
        }

        // The hardest knock on the way home, as a change of speed in one tick,
        // and the fastest the picture turned with no hand on the mouse.
        static float knock, swing;
        static string knocked;

        // Pull until the boots are down, or say how it went wrong.
        static float Home(Expedition game,Rail rail,string where)
        {
            var walk=game.Walk;
            var pace=walk.Velocity;
            var view=walk.View;
            float time=0,close=float.PositiveInfinity;
            string last="";
            Set(game,"Recovery",0f);
            while(walk.Floating)
            {
                if(walk.State==Phase.Adrift) walk.Steer(Vector3.zero,hauling:true);
                if((int)(time/4)!=(int)((time-Tick)/4)) last+=$"\n    {time:F0} s {walk.Position:F1} way {walk.Line.Way:F1}, {walk.Line.Corners} corners, bend {walk.Line.Last:F1}, {walk.Velocity:F1}";
                walk.Tick(Tick);
                if(walk.Floating)
                {
                    float hit=(walk.Velocity-pace).magnitude;
                    if(hit>knock) (knock,knocked)=(hit,$"{walk.State} at {walk.Position:F2}, {pace:F2} to {walk.Velocity:F2}, {walk.Line.Corners} corners, from {where}");
                    pace=walk.Velocity;
                    swing=Mathf.Max(swing,Quaternion.Angle(view,walk.View)/Tick);
                    view=walk.View;
                }
                if(walk.State==Phase.Adrift) close=Mathf.Min(close,walk.Clearance(walk.Position));
                if((time+=Tick)>75) throw new InvalidOperationException($"{rail} never got home from {where}, now {walk.Position:F2} with {walk.Line.Corners} corners");
            }
            if(game.Recovery>0 || game.Outside || walk.State!=Phase.Clipped || close<Spacewalk.Radius-.08f)
                throw new InvalidOperationException($"{rail} from {where} ended {walk.State} at {walk.Position:F2}, rescued {game.Recovery>0}, {close:F2} m from the hull, {last}");
            if(time>45) Debug.Log("PASSL "+rail+" "+where+last);
            return time;
        }

        static void CheckSpacewalk(Expedition game)
        {
            var walk=game.Walk;
            var path=game.Path;
            var home=game.transform.position;
            // As a climb ends: the struts let go of the ground.
            game.Local.Exit();
            Set(game,"InOrbit",true);
            Set(game,"Path",new Orbit(.4,.2,0));
            Require(game.Path.OrbitSafe && game.SpacePrompt(game.Hull.Air.Entry).Contains("air"),"a stable orbit offers the hatch and says what happens to the air");
            // He stopped a warp half way between two worlds, and the hatch told him to reach an orbit first.
            var nowhere=new Orbit(.4,.2,0);
            nowhere.Thrust(new Vector3(0,14000,0));
            Set(game,"Path",nowhere);
            Require(!game.Path.OrbitSafe && !game.Path.IsBound && game.SpacePrompt(game.Hull.Air.Entry).StartsWith("E   Open the hatch"),"on a path that never comes back the hatch opens as well");
            foreach(float speed in new[]{300f,3000,30000})
            {
                var falling=new Orbit(.4,.2,0);
                falling.Thrust(new Vector3(0,-speed,0));
                Set(game,"Path",falling);
                bool close=game.UntilAir<1.5f*Expedition.Fetched;
                Require(!(game.UntilAir<=0) && close==game.SpacePrompt(game.Hull.Air.Entry).Contains("wind"),$"falling at {speed:F0} m/s the air is {game.UntilAir:F0} s away and the hatch opens, {(close?"with":"without")} a warning");
            }
            Set(game,"Path",new Orbit(.4,.2,0));
            CheckDrift(new Orbit(.4,0,0));

            // The hatch, by its own rules: valve, steps, then the door.
            Put(game,AtHatch-game.Hull.Side.Out*.65f);
            game.OpenToSpace();
            Require(game.Venting && !game.HatchRequested,"the first press lets the air out before the hatch moves");
            Field(game,"open",true);
            Field(game,"slide",1f);
            Field(game,"venting",0);
            Unfold(game,1);
            typeof(Expedition).GetMethod("MoveHatch",Hidden).Invoke(game,null);
            walk.Tick(Tick);
            Require(walk.State==Phase.Aboard,"no line in the middle of the cabin");
            Put(game,AtHatch+game.Hull.Side.Out*.6f);
            walk.Tick(Tick);
            Require(walk.State==Phase.Clipped && walk.Holds(Rail.Hatch) && !game.Outside && game.HatchBlocked,
                "the line is on its rail before the first step outside, and the hatch cannot shut on it");
            Around(game,Rail.Hatch,game.Hull.Side.Out,game.Hull.Side.Sill+game.Hull.Side.Out*.4f);

            if(game.CargoRamp!=null)
            {
                walk.Release();
                game.CargoRamp.Pose(1,0);
                Put(game,game.Hull.Aft.Sill+Vector3.forward*.8f);
                Set(game,"RampRequested",true);
                walk.Tick(Tick);
                Require(walk.Holds(Rail.Stern) && !game.RampBlocked,"the stern has its own rail, and whoever stands inside may still shut it");
                Put(game,game.Hull.Aft.Sill+Vector3.back*1.4f);
                walk.Tick(Tick);
                Require(walk.Holds(Rail.Stern) && game.Outside && game.RampBlocked,"it stays open for whoever is out on the ramp");
                Around(game,Rail.Stern,Vector3.back,game.CargoRamp.Tip);
                CheckSternAir(game);
                CheckRush(game);
            }
            if(game.Hull==ShipType.Kestrel) CheckRoofReturn(game);
            CheckComfort(game);

            // Drives and time are safe the moment anyone is over the sill.
            Put(game,game.Hull.Side.Sill);
            typeof(Expedition).GetProperty("EngineOn").SetValue(game,true);
            foreach(var name in new[]{"Cruising","Holding","Leveling"}) Set(game,name,true);
            Set(game,"Warp",30);
            typeof(Expedition).GetMethod("Guard",Hidden).Invoke(game,new object[]{null});
            Require(game.CrewOutside && !game.Cruising && !game.Holding && !game.Leveling && game.Warp==1,
                "cruise, hold and fast time end while somebody is outside, also with nobody at the helm");
            game.SetFastOrbit(true);
            Require(game.Warp==1,"fast time cannot start again");
            typeof(Expedition).GetProperty("EngineOn").SetValue(game,false);

            // Low air brings a pilot home without a key, also from the steps.
            walk.Release();
            Put(game,game.Hull.Side.Sill+game.Hull.Side.Out*.15f);
            walk.Tick(Tick);
            walk.Begin(game.Hull.Side.Out*2+new Vector3(0,.3f,.4f));
            for(int i=0;i<60*12;i++) walk.Tick(Tick);
            double full=game.SuitSeconds;
            Field(game,"suitSeconds",80d);
            float clock=0;
            while(walk.Floating && clock<60) { walk.Steer(Vector3.zero); walk.Tick(Tick); clock+=Tick; }
            Require(!walk.Floating && !game.Outside && clock<30,$"with 80 s of air the reel has them on the deck in {clock:F0} s by itself");
            foreach(var tread in new[]{game.Hull.Side.Sill+Vector3.down*1.4f,game.Hull.Side.Sill+Vector3.down*.5f,AtHatch+game.Hull.Side.Out*.7f})
            {
                walk.Release();
                Field(game,"suitSeconds",full);
                Field(game,"open",true);
                Put(game,tread);
                walk.Tick(Tick);
                Require(walk.State==Phase.Clipped,$"on the line at {tread.x:F1} m");
                Field(game,"suitSeconds",Spacewalk.Recall(Outfit.Field)-1d);
                float taken=Fetched(game);
                Require(!game.Outside && game.Recovery==0 && game.HatchRequested && taken<12,
                    $"standing at {tread.x:F1} m with the air running out, they are on the deck and the hatch is still open after {taken:F1} s");
            }
            Field(game,"open",true);
            Field(game,"slide",1f);
            Field(game,"suitSeconds",full);

            CheckAttitudes(game);
            CheckLateLine(game);
            CheckThinAir(game,full);
            if(game.CargoRamp!=null) CheckRemount(game);

            // A ship that falls into air cannot leave anyone behind it.
            walk.Release();
            Field(game,"open",true);
            Field(game,"slide",1f);
            Unfold(game,1);
            Put(game,game.Hull.Side.Sill+game.Hull.Side.Out*.15f);
            walk.Tick(Tick);
            walk.Begin(game.Hull.Side.Out*2);
            for(int i=0;i<120;i++) walk.Tick(Tick);
            Set(game,"InOrbit",false);
            walk.Tick(Tick);
            Require(!walk.Floating && !game.Outside && game.Recovery>0 && game.Feet.VerticalSpeed==0,"leaving orbit returns a drifting pilot to the cabin");

            Set(game,"Recovery",0f);
            Set(game,"Path",path);
            Field(game,"open",false);
            Field(game,"slide",0f);
            Field(game,"spaceSteps",false);
            typeof(Expedition).GetMethod("MoveHatch",Hidden).Invoke(game,null);
            Put(game,home);
            game.RefreshAir();
        }

        // Boots on the roof, head down or lying along a flank. Whoever is adrift is
        // outside, or the drives unlock, the door shuts and the suit draws cabin air.
        static void CheckAttitudes(Expedition game)
        {
            var walk=game.Walk;
            walk.Release();
            Field(game,"open",true);
            Field(game,"slide",1f);
            Unfold(game,1);
            Put(game,game.Hull.Side.Sill+game.Hull.Side.Out*.4f);
            walk.Tick(Tick);
            walk.Begin(Vector3.zero);
            var at=typeof(Spacewalk).GetField("at",Hidden);
            var wear=typeof(Spacewalk).GetField("wear",Hidden);
            var random=new System.Random(23);
            float Any(float low,float high) => Mathf.Lerp(low,high,(float)random.NextDouble());
            int tried=0,wrong=0;
            string first="";
            for(int i=0;i<400000 && tried<6000;i++)
            {
                var place=new Vector3(Any(-7,7),Any(-3,5),Any(game.CargoRamp!=null?-20:-14,15));
                // Every second one stands upright, as most people drift.
                var turn=i%2==0?Quaternion.Euler(0,Any(-180,180),0):
                    Quaternion.Normalize(new Quaternion(Any(-1,1),Any(-1,1),Any(-1,1),Any(-1,1)));
                float near=float.PositiveInfinity;
                foreach(float part in new[]{.55f,0,-.66f}) near=Mathf.Min(near,walk.Clearance(place+turn*Vector3.up*part));
                // Only where a suit fits, and only close to the skin.
                if(near<Spacewalk.Radius || near>Spacewalk.Radius+.15f) continue;
                tried++;
                at.SetValue(walk,place);
                wear.SetValue(walk,turn);
                walk.Pose();
                game.RefreshAir();
                if(game.CrewOutside && game.OnSuit) continue;
                if(wrong++==0) first=$"waist {place:F2}, boots {game.transform.position:F2}, on suit air {game.OnSuit}";
            }
            Require(tried>3000 && wrong==0,$"adrift counts as outside in {tried} poses against the hull, wrong in {wrong}, {first}");
            walk.Release();
            game.RefreshAir();
        }

        // Somebody who joins late, or flies back into range, sees a line that has been
        // round the hull for minutes. It may not start out straight through the ship.
        static void CheckLateLine(Expedition game)
        {
            var hull=new HullShape();
            hull.Fit(game.Hull,0);
            var random=new System.Random(31);
            float Any(float low,float high) => Mathf.Lerp(low,high,(float)random.NextDouble());
            var nodes=typeof(Lifeline).GetField("now",Hidden);
            int tried=0,bent=0,wrong=0;
            string first="";
            while(tried<60)
            {
                var waist=new Vector3(Any(-10,10),Any(-6,8),Any(-14,12));
                if(hull.Nearest(waist,out _)<1 || Vector3.Distance(waist,game.Hull.Side.Hook)>22) continue;
                tried++;
                var line=new Lifeline(null);
                line.Trail(Rail.Hatch,hull,waist);
                int through=0;
                for(int i=0;i<90;i++)
                {
                    line.Wrap(hull,waist);
                    line.Follow(line.Way+1);
                    var end=line.Fairlead(waist,Quaternion.identity,Tick);
                    // The very first frame can come without any time having passed.
                    line.Swing(hull,end,Vector3.zero,i==0?0:Tick);
                    if(i is not (0 or 89)) continue;
                    // Knots, because a stretch between two of them may cut a corner. The
                    // hook sits in the recess, where these sections are solid.
                    foreach(var knot in (Vector3[])nodes.GetValue(line))
                        if((knot-game.Hull.Side.Hook).sqrMagnitude>2.2f && hull.Nearest(knot,out _)<-.05f) through++;
                }
                if(line.Corners>0) bent++;
                if(through>0 && wrong++==0) first=$"{through} knots inside with the wearer at {waist:F1} and {line.Corners} corners";
                UnityEngine.Object.Destroy(((Transform)typeof(Lifeline).GetField("root",Hidden).GetValue(line)).gameObject);
            }
            Require(bent>30 && wrong<2,$"a line first seen late lies round the hull at {tried} places, {bent} of them bent, through the ship in {wrong}, {first}");
        }

        // The suit starts to drain while the valve is still open.
        static void CheckThinAir(Expedition game,double full)
        {
            var door=typeof(Expedition).GetMethod("TickSpaceDoor",Hidden);
            game.Walk.Release();
            Field(game,"open",false);
            Field(game,"slide",0f);
            typeof(Expedition).GetMethod("MoveHatch",Hidden).Invoke(game,null);
            game.Atmosphere.Reset((float)ShipAir.Standard,100);
            Put(game,AtHatch-game.Hull.Side.Out*.65f);
            game.RefreshAir();
            Field(game,"suitSeconds",Expedition.LeastAir+1d);
            Require(game.OpenToSpace() && game.Venting,"enough suit air to start letting the cabin air out");
            float clock=0;
            for(;clock<15 && game.Venting;clock+=Tick)
            {
                Unfold(game,1);
                door.Invoke(game,new object[]{Tick});
                game.LifeSupport(Tick);
            }
            Require(game.HatchRequested,$"a door that was allowed to open does open, after {clock:F1} s with {game.SuitSeconds:F0} s of suit air");
            Field(game,"suitSeconds",full);
            game.Atmosphere.Reset((float)ShipAir.Standard,100);
        }

        // Off the trike on the open ramp and on again. The deck still holds both.
        static void CheckRemount(Expedition game)
        {
            var walk=game.Walk;
            walk.Release();
            Set(game,"Recovery",0f);
            game.CargoRamp.Pose(1,0);
            Set(game,"RampRequested",true);
            typeof(Expedition).GetMethod("EnsureVehicles",Hidden).Invoke(game,null);
            var root=game.Trike.Root;
            var (parked,heading)=(root.position,root.rotation);
            root.SetPositionAndRotation(new Vector3(0,root.position.y,-10.6f),Quaternion.Euler(0,180,0));
            Put(game,new Vector3(1.45f,.05f,-10.6f));
            walk.Tick(Tick);
            Require(walk.Holds(Rail.Stern) && game.Outside,"on the line beside a trike on the ramp");
            game.eyes.transform.rotation=Quaternion.LookRotation(root.position+Vector3.up*.55f-game.eyes.transform.position);
            game.Mount(game.Trike);
            Require(game.Seat==Expedition.Station.Riding && game.Trike.Riding,"back in the saddle");
            walk.Tick(Tick);
            Require(game.Seat==Expedition.Station.Riding && game.Trike.Riding && game.Recovery==0 && walk.State==Phase.Aboard,
                $"mounting on the open ramp takes the hook off and nothing else, seat {game.Seat}, riding {game.Trike.Riding}");
            game.Trike.ReleaseRider();
            Set(game,"Seat",Expedition.Station.Walking);
            if(game.suit) game.suit.gameObject.SetActive(true);
            root.SetPositionAndRotation(parked,heading);
            Set(game,"RampRequested",false);
            game.CargoRamp.Pose(0,0);
        }

        // Nobody touches a key. The reel brings them in and the door goes shut.
        static float Fetched(Expedition game)
        {
            var door=typeof(Expedition).GetMethod("TickSpaceDoor",Hidden);
            float clock=0;
            while(clock<60 && (game.Outside || game.Walk.Floating))
            {
                game.Walk.Steer(Vector3.zero);
                game.Walk.Tick(Tick);
                door.Invoke(game,new object[]{Tick});
                clock+=Tick;
            }
            return clock;
        }

        static void CheckSternAir(Expedition game)
        {
            var walk=game.Walk;
            double full=game.SuitSeconds;
            foreach(bool adrift in new[]{true,false})
            {
                walk.Release();
                Field(game,"open",false);
                Set(game,"RampRequested",true);
                Put(game,new Vector3(0,.05f,-11));
                walk.Tick(Tick);
                if(adrift) walk.Begin(new Vector3(.4f,.3f,-2.5f));
                for(int i=0;i<60*10 && adrift;i++) walk.Tick(Tick);
                Field(game,"suitSeconds",Spacewalk.Recall(Outfit.Field)-1d);
                float taken=Fetched(game);
                Require(!game.Outside && game.Recovery==0 && game.RampRequested && taken<30,
                    $"{(adrift?"adrift":"standing on the ramp")} behind the stern with the air running out, they are in and the ramp is still down after {taken:F1} s");
                Field(game,"suitSeconds",full);
            }
            walk.Release();
        }

        // The stern as it is really worked: the valve first, or straight away with
        // the hold still full, standing where the button is.
        static void CheckRush(Expedition game)
        {
            var walk=game.Walk;
            var ramp=game.CargoRamp;
            var door=typeof(Expedition).GetMethod("TickSpaceDoor",Hidden);
            var air=typeof(Expedition).GetMethod("SimulateAir",Hidden);
            foreach(var (hurry,brace) in new[]{(false,false),(true,false),(true,true)})
            {
                walk.Release();
                Set(game,"RampRequested",false);
                ramp.Pose(0,0);
                game.Atmosphere.Reset((float)ShipAir.Standard,100);
                Put(game,new Vector3(1.05f,.05f,-7.65f));
                game.Feet.Reset();
                Require(game.ToggleCargoRamp() && game.Venting && !game.RampRequested,"the stern lets its air out first");
                if(hurry) game.ToggleCargoRamp();
                float clock=0,left=0,hardest=0;
                while(clock<20 && !walk.Floating && !(ramp.Open && clock>12))
                {
                    door.Invoke(game,new object[]{Tick});
                    if(ramp.Safe) left=game.Atmosphere.Pressure(ShipAir.Room.Cargo);
                    ramp.Tick(game,Tick,game.RampRequested);
                    Physics.SyncTransforms();
                    game.Bay.Tick(Tick);
                    air.Invoke(game,new object[]{Tick});
                    game.Feet.Walk(Vector3.zero,false,false,brace,Tick,true);
                    walk.Depart(false);
                    walk.Tick(Tick);
                    hardest=Mathf.Max(hardest,game.Feet.Draught.magnitude);
                    clock+=Tick;
                }
                string told=$"{left:F0} kPa when it moved, {hardest:F0} m/s2, {walk.State} at {(walk.Floating?walk.Position:game.transform.position):F2}, {walk.Velocity.magnitude:F1} m/s after {clock:F1} s";
                if(!hurry) Require(!walk.Floating && !game.Outside && left<Expedition.Vacuum+1 && ramp.Open,"after the valve nothing is dragged out, "+told);
                else if(brace) Require(!walk.Floating && !game.Outside && ramp.Open && left>90,"braced against a full hold they stay aboard, "+told);
                else Require(walk.Floating && walk.Velocity.magnitude>2 && left>90,"a full hold throws them out of the stern, "+told);
            }
            walk.Release();
            Set(game,"RampRequested",false);
            ramp.Pose(0,0);
            game.Atmosphere.Reset((float)ShipAir.Standard,100);
        }

        // What makes people sick is a picture that moves by itself.
        static void CheckComfort(Expedition game)
        {
            var walk=game.Walk;
            void Out(Vector3 speed)
            {
                walk.Release();
                Set(game,"Recovery",0f);
                Field(game,"open",true);
                Field(game,"slide",1f);
                Unfold(game,1);
                Put(game,game.Hull.Side.Sill+game.Hull.Side.Out*.4f);
                Field(game,"yaw",0f);
                Field(game,"pitch",0f);
                walk.Tick(Tick);
                walk.Begin(new Vector3(speed.x*game.Hull.Entry.Out,speed.y,speed.z));
            }
            // Home from every side, watching the planet all the way.
            foreach(var way in new[]{new Vector3(1.6f,.3f,0),new Vector3(1.6f,.1f,-.6f),new Vector3(1.6f,-.2f,.6f),new Vector3(1.2f,.9f,.9f),new Vector3(.9f,-.9f,-1)})
            {
                Out(way);
                for(int i=0;i<360;i++) walk.Tick(Tick);
                walk.Look(new Vector2(90,-20));
                knock=swing=0;
                var seen=walk.View;
                Home(game,Rail.Hatch,$"a push of {way:F1}");
                Require(swing<.5f && Quaternion.Angle(seen,Quaternion.Euler(game.Gaze,game.Heading,0))<1 && knock<.35f,
                    $"home from a push of {way:F1} the view never moves by itself, {swing:F1} degrees a second, and nothing knocks harder than {knock:F2} m/s, {knocked}");
            }
            // Level again from any roll, also while looking along the ship's own up.
            foreach(float gaze in new[]{-88f,-80f,0f,88f})
            {
                Out(new Vector3(2,.3f,0));
                walk.Look(new Vector2(0,-gaze));
                for(int i=0;i<200;i++) { walk.Steer(Vector3.zero,rolling:1); walk.Tick(Tick); }
                for(int i=0;i<40;i++) { walk.Steer(Vector3.zero); walk.Tick(Tick); }
                Require(!walk.Level,"rolled");
                typeof(Spacewalk).GetField("levelling",Hidden).SetValue(walk,true);
                var view=walk.View;
                float fastest=0,first=0;
                int n=0;
                for(;n<600 && !walk.Level;n++)
                {
                    walk.Tick(Tick);
                    float turned=Quaternion.Angle(view,walk.View)/Tick;
                    if(n==0) first=turned;
                    fastest=Mathf.Max(fastest,turned);
                    view=walk.View;
                }
                Require(walk.Level && fastest<75 && first<10,$"levels looking {gaze:F0} degrees down in {n*Tick:F1} s, {fastest:F0} degrees a second at most and {first:F0} at first");
            }
            // Fast at the open door without a hand on the line.
            Out(new Vector3(2.5f,.2f,0));
            for(int i=0;i<150;i++) walk.Tick(Tick);
            walk.Shove((game.Hull.Side.Doorway-walk.Position).normalized*5);
            for(int i=0;i<300 && walk.State==Phase.Adrift;i++) walk.Tick(Tick);
            knock=0;
            float came=walk.Velocity.magnitude;
            float whole=Home(game,Rail.Hatch,"a fast arrival");
            Require(came>4 && knock<.35f && whole<4,$"in at {came:F1} m/s and standing {whole:F1} s later, never slowed by more than {knock:F2} m/s in one tick");
            walk.Release();
        }

        // Leave the Kestrel heading aft and up, then cross the roof on suit jets.
        // Start clear of the hatch fairing at x=4.35 so the rising suit misses the lip.
        static void CheckRoofReturn(Expedition game)
        {
            var walk=game.Walk;
            double air=game.SuitSeconds;
            walk.Release();
            var start=game.Hull.Side.Sill;
            start.x=4.9f;
            Put(game,start);
            Field(game,"yaw",0f);
            Field(game,"pitch",0f);
            walk.Tick(Tick);
            walk.Begin(new Vector3(.55f,.75f,-.35f).normalized*1.7f);
            Fly(Vector3.zero,198);
            Fly(Vector3.zero,100,true);
            Fly(Vector3.left,20);
            Fly(Vector3.left+Vector3.forward,304);
            Fly(Vector3.zero,165,true);
            Fly(Vector3.back,90);
            // The sill sets the launch point. Check that the pilot crossed the roof
            // to port with the line still wrapped, wherever the sill now lies.
            var above=walk.Position;
            Require(walk.State==Phase.Adrift && !walk.Returning && walk.Line.Corners>0 &&
                above.x is >-4 and <-.5f && above.y>5 && above.z is >0 and <4,
                $"adrift above Kestrel at {walk.Position:F2} with {walk.Line.Corners} bends");
            float time=Home(game,Rail.Hatch,"over Kestrel's roof");
            Require(time<30,$"back from Kestrel's roof in {time:F1} s");
            walk.Release();
            Field(game,"suitSeconds",air);

            void Fly(Vector3 gas,int ticks,bool brake=false)
            {
                walk.Steer(gas,braking:brake);
                for(int i=0;i<ticks;i++) walk.Tick(Tick);
            }
        }

        // Thrown out hard, swung round, and let go at every side of the ship.
        static void Around(Expedition game,Rail rail,Vector3 outward,Vector3 step)
        {
            var walk=game.Walk;
            Put(game,step);
            walk.Tick(Tick);
            // A rising push clips the overhang above Dray’s hatch before the line pays out.
            walk.Begin(outward*3.2f);
            float furthest=0,hardest=0,momentum=0;
            for(int i=0;i<60*60;i++)
            {
                walk.Tick(Tick);
                furthest=Mathf.Max(furthest,walk.Line.Way);
                hardest=Mathf.Max(hardest,walk.Tension);
                if(i==120) momentum=walk.Velocity.magnitude;
            }
            Require(momentum>3.1f && furthest>Spacewalk.Reach-1 && furthest<Spacewalk.Reach+.75f && hardest<1.6f,
                $"{rail}: {momentum:F1} m/s is kept until the line stops it at {furthest:F1} m with {hardest:F2} m/s2");
            Home(game,rail,"the end of the line");

            var random=new System.Random(11);
            float slowest=0;
            string far="";
            int tried=0,wrapped=0;
            knock=0;
            // Sweep around the active hatch, or just inside the hold for a stern exit.
            var exit=game.Hull.Way(rail);
            var centre=new Vector3(0,.8f,exit.Landing.z-outward.z*2);
            while(tried<240)
            {
                // Spread evenly round the hull and drop the ones inside it.
                double z=2*random.NextDouble()-1,turn=2*Math.PI*random.NextDouble(),ring=Math.Sqrt(1-z*z);
                var way=new Vector3((float)(ring*Math.Cos(turn)),(float)z,(float)(ring*Math.Sin(turn)));
                var place=centre+
                    Vector3.Scale(way,new Vector3(9,7,13))*(.55f+.6f*(float)random.NextDouble());
                if(walk.Clearance(place)<.7f || Vector3.Distance(place,exit.Hook)>27) continue;
                tried++;
                // Go there from the doorway along the line it would really have,
                // so the corners are the ones a drifting pilot collects.
                walk.Release();
                Put(game,step);
                walk.Tick(Tick);
                walk.Begin(Vector3.zero);
                // Round the outside, not back past the open door, which would take them in.
                var first=(step+Vector3.up+outward*4-centre).normalized;
                var last=(place-centre).normalized;
                for(int leg=0;leg<=8;leg++)
                {
                    var bearing=Vector3.Slerp(first,last,leg/8f);
                    var stop=leg==8?place:centre+Vector3.Scale(bearing,new Vector3(11,7.5f,rail==Rail.Stern?14:16));
                    for(int i=0;i<240 && Vector3.Distance(walk.Position,stop)>.6f;i++)
                    {
                        // Reapplying 5 m/s every tick against a taut line can snap it.
                        // Keep the impulse below breaking load even if the reel stops us cold.
                        float limit=walk.Line.Way>=Spacewalk.Reach ? .9f*Spacewalk.Strength*Tick/Spacewalk.Mass : 5;
                        walk.Shove(Vector3.ClampMagnitude((stop-walk.Position)*4,limit));
                        walk.Tick(Tick);
                        if(walk.Left) throw new InvalidOperationException($"{rail} snapped going to {place:F1} on leg {leg} at {walk.Position:F1}, way {walk.Line.Way:F2}");
                    }
                }
                if(!walk.Floating) throw new InvalidOperationException($"{rail} taken in on the way to {place:F1}");
                walk.Shove(new Vector3((float)random.NextDouble()-.5f,(float)random.NextDouble()-.5f,(float)random.NextDouble()-.5f)*2);
                for(int i=0;i<45;i++) walk.Tick(Tick);
                wrapped+=walk.Line.Corners>0?1:0;
                string where=place.ToString("F1")+" via "+walk.Position.ToString("F1");
                float took=Home(game,rail,where);
                if(took>slowest) (slowest,far)=(took,where);
            }
            Require(wrapped>8,$"{rail}: {tried} places round the hull, {wrapped} with the line over an edge, all home within {slowest:F0} s, the longest from {far}, hardest knock {knock:F2} m/s, {knocked}");
        }

        // Two free orbits side by side against the shortcut in the ship's frame.
        static void CheckDrift(Orbit ship)
        {
            var lead=ship.Preview();
            var offset=new Vector3(6,10,-8);
            var motion=new Vector3(.4f,-.3f,.6f);
            var body=ship.Preview();
            body.Separate(offset);
            body.Thrust(motion+Turning(ship,offset));
            Vector3 at=offset,speed=motion;
            for(int i=0;i<1200;i++)
            {
                speed+=lead.Drift(at,speed)*.1f;
                at+=speed*.1f;
                lead.Advance(.1);
                body.Advance(.1);
            }
            var apart=body.RelativePosition-lead.RelativePosition;
            var seen=lead.Local(new Vector3((float)apart.x,(float)apart.y,(float)apart.z));
            Require((seen-at).magnitude<.5f && (at-offset-motion*120).magnitude>4,
                $"after two minutes a drifting body is {(at-offset-motion*120).magnitude:F1} m off a straight line and {(seen-at).magnitude:F2} m off its own orbit");
        }

        // What a point fixed to the turning deck already moves at.
        static Vector3 Turning(Orbit ship,Vector3 offset)
        {
            var v=ship.LocalVelocity;
            var along=new Vector3(v.x,0,v.z)/(float)(OceanWorld.Radius+ship.Altitude);
            return along*offset.y-Vector3.up*Vector3.Dot(along,offset);
        }

        static void CheckSavedOutside(Expedition game)
        {
            Set(game,"InOrbit",true);
            var path=game.Path;
            Set(game,"Path",new Orbit(.4,.2,0));
            Field(game,"open",true);
            Field(game,"slide",1f);
            Unfold(game,1);
            Put(game,game.Hull.Side.Sill+game.Hull.Side.Out*.15f);
            game.Walk.Tick(Tick);
            game.Walk.Begin(game.Hull.Side.Out*2);
            for(int i=0;i<300;i++) game.Walk.Tick(Tick);
            double full=game.SuitSeconds;
            game.Atmosphere.Reset(0,0);
            Field(game,"suitSeconds",130d);
            game.RefreshAir();
            Require(game.Walk.Floating && game.OnSuit,"adrift on the line with the hatch open");
            Journey.Save(game);
            Require(Journey.Available && Journey.Seed==Seed && Journey.Summary!="","a journey saved outside is a valid journey from the last landing");
            var saved=new JourneyStore(DirectoryPath).Latest;
            Require(saved.Suit==130 && saved.Air.Present && saved.Air.CabinPressure==0 && !game.Message.Contains("not saved"),
                "it keeps the empty cabin and the suit air as they were");
            game.Walk.Release();
            Set(game,"InOrbit",false);
            Set(game,"Path",path);
            Field(game,"open",false);
            Field(game,"slide",0f);
            typeof(Expedition).GetMethod("MoveHatch",Hidden).Invoke(game,null);
            // What Continue does with it: down on the ground in a ship without air.
            Put(game,Kestrel.Spawn);
            game.RestoreJourney(saved);
            float wait=0;
            for(;wait<120 && game.OnSuit;wait+=Tick) game.LifeSupport(Tick);
            Require(!game.OnSuit && !game.Lost && !game.Walk.Floating && game.SuitSeconds>90,
                $"whoever continues it breathes cabin air after {wait:F0} s with {game.SuitSeconds:F0} s left in the suit");
            Field(game,"suitSeconds",full);
            game.Atmosphere.Reset((float)ShipAir.Standard,100);
            Put(game,Kestrel.Spawn);
            game.RefreshAir();
            Journey.Save(game);
        }
    }
}
#endif

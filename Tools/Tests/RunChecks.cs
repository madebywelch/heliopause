using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

namespace Heliopause
{
    [InitializeOnLoad, Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public static partial class RunChecks
    {
        const string Running = FlightSettings.FlightChecksSession;
        static Keyboard keyboard;

        static RunChecks()
        {
            Application.logMessageReceived += (message, stack, type) =>
            {
                if (type is not (LogType.Error or LogType.Exception or LogType.Assert) ||
                    !SessionState.GetBool(Running, false)) return;

                Check(false, message + "\n" + stack);
            };
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Running, false)) return;
                var game = Object.FindAnyObjectByType<Expedition>();
                game.StartCoroutine(Test(game));
            };
        }

        static bool FleetChecks => Environment.GetEnvironmentVariable("HELIOPAUSE_TEST_FLEET")=="1";

        static void CheckShipAir()
        {
            const ShipAir.Room cabin=ShipAir.Room.Cabin, bay=ShipAir.Room.Engineering,
                cargo=ShipAir.Room.Cargo, wet=ShipAir.Room.WetRoom;
            var air=new ShipAir();
            var bad=air.Capture();
            bad.WetPressure=float.NaN;
            Check(!air.Restore(bad) && !air.Restore(default) && air.Pressure(wet)>101,
                "missing or malformed compartment data leaves the ship intact");
            bad=air.Capture();
            bad.CargoPressure=0;
            Check(!air.Restore(bad),"vacuum cannot carry a breathable reserve");
            if(FleetChecks)
            {
                var layout=ShipType.Dray.Air;
                Check(layout.At(new(-1,1,10))==wet && layout.At(new(0,1,6.5f))==bay &&
                    layout.At(new(0,1,-2))==cargo,"Dray pressure zones follow the physical bulkheads");

                var plan=ShipType.Kestrel.Air;
                const float leaf=-1.314f, partition=-5.573f;
                Check(plan.At(new(leaf+.01f,1,-3.4f))==cabin && plan.At(new(leaf-.01f,1,-3.4f))==wet &&
                    plan.At(new(0,1,partition+.01f))==cabin && plan.At(new(0,1,partition-.01f))==bay &&
                    plan.Doors.Length==3,"pressure boundaries follow the cabin door leaves");
                var zones=new ShipAir();
                zones.Step(3,0,false,plan,hatch:1);
                Check(zones.Pressure(cabin)==0 && zones.Pressure(wet)>101 && zones.Pressure(bay)>101,
                    "a vented cabin leaves both closed compartments habitable");
                zones.Step(2,0,false,plan,wet:1);
                Check(zones.Pressure(cabin)>1 && zones.Pressure(wet)<20 && zones.Pressure(bay)>101,
                    "opening the washroom shares its air without venting isolated machinery");

                air.Step(3,0,true,layout,ramp:1);
                Check(air.Exposed(cargo) && !air.Pumping(cargo) && air.Pressure(cargo)==0 && air.Oxygen(cargo)==0 &&
                    air.Pumping(bay) && air.Pressure(bay)>101 && air.Oxygen(cabin)==100 && !air.Exposed(cabin),
                    "an open ramp vents only the isolated hold in vacuum");
                var saved=air.Capture();
                air.Step(.3f,0,false,layout,cargo:.1f);
                float partial=air.Pressure(cargo);
                Check(air.Restore(saved) && air.Pressure(cargo)==0 && air.Exposed(cargo),"restore independent zones");
                air.Step(.3f,0,false,layout,cargo:1);
                Check(partial>0 && air.Pressure(cargo)>partial,"partly open bulkhead limits the rate of exchange");
                air.Step(4,0,false,layout,cargo:1);
                double share=layout.Volume(bay)/(double)(layout.Volume(cargo)+layout.Volume(bay));
                Check(Math.Abs(air.Pressure(bay)-share*101.3)<.001 && Math.Abs(air.Pressure(cargo)-share*101.3)<.001 &&
                    Math.Abs(air.Oxygen(bay)-share*100)<.001 && Math.Abs(air.Oxygen(cargo)-share*100)<.001,
                    "sealed compartments conserve pressure-volume and breathable gas when equalizing");
                air.Step(1,0,true,layout,ramp:1,cargo:1,engineering:1);
                Check(air.Exposed(bay) && air.Exposed(cabin) && !air.Pumping(cabin) && air.Pumping(wet) &&
                    !air.Exposed(wet) && air.Oxygen(wet)==100,"wet room stays sealed across a fully vented corridor");
                air.Step(2,0,false,layout,hatch:1,engineering:1);
                var mix=(air.Pressure(cabin)*layout.Volume(cabin)+air.Pressure(wet)*layout.Volume(wet))/(layout.Volume(cabin)+layout.Volume(wet));
                air.Step(4,0,false,layout,wet:1);
                Check(air.Pressure(cabin)>1 && air.Oxygen(cabin)>1 && Math.Abs(air.Pressure(wet)-mix)<.001 &&
                    Math.Abs(air.Pressure(cabin)-air.Pressure(wet))<.001,"wet room shares its air when opened");
                air.Step(30,0,true,layout);
                Check(air.Oxygen(cargo)==100 && air.Oxygen(cabin)==100 && air.Pressure(wet)>101,
                    "sealed rooms recover independently under power");
                air.Reset(98,92);
                air.Step(3,98,false,plan,ramp:1,cargo:1);
                Check(air.Pressure(bay)==98 && air.Oxygen(wet)==92 && !air.Exposed(bay),
                    "legacy saves seed all rooms and hulls without a cargo ramp ignore its state");
            }

            // The Swift in orbit with a torn gasket, whose lock ran empty and fell silent.
            var van=ShipType.Swift.Air;
            Check(van.At(new(0,1,2))==cabin && van.At(new(0,1,0))==bay && van.At(new(0,1,-2))==cargo,
                "Swift helm and cabin doors separate the porch");
            air.Step(3,0,false,van,hatch:1);
            Check(air.Pressure(bay)==0 && air.Pressure(cabin)>101 && air.Pressure(cargo)>101,
                "Swift vents the porch and keeps both closed rooms pressurized");
            var torn=new List<HullDamage.Opening>{ HullDamage.Hole(new(1.9f,1,.6f),Vector3.left,HullDamage.Pane.None,true) };
            foreach(float outside in new[]{0f,72.9f})
            {
                air.Reset(101.3f,100);
                air.Step(60,outside,true,van,holes:torn);
                float kept=air.Pressure(bay);
                air.Step(60,outside,true,van,holes:torn);
                Check(air.Leaking(bay) && !air.Pumping(bay) && Math.Abs(air.Pressure(bay)-kept)<.2f && kept-outside is >4 and <9 &&
                    air.Oxygen(bay)<10 && HullDamage.Gain(torn[0],kept-outside)>.15f && air.Pressure(cabin)>101,
                    $"a pumped hole blows steadily at {kept-outside:0.0} kPa over {outside} and never fills the lock");
            }
            var state=air.Capture();
            Check(state.Valid && air.Restore(state),"a leaking room that is fed still saves");
            air.Step(60,0,false,van,holes:torn);
            Check(air.Pressure(bay)==0,"without the pump the hole falls silent");
            air.Reset(101.3f,100);
            air.Step(10,95,true,van,holes:torn,fresh:95,landed:true);
            Check(Math.Abs(air.Pressure(bay)-95)<.05f,"a hole stays silent on the ground in good air");

            air.Reset(101.3f,100);
            air.Step(1,0,true,van,hatch:1,holes:torn);
            Check(air.Why(bay,true,false,false)==ShipAir.Cause.Switch && air.Why(bay,true,true,false)==ShipAir.Cause.Door &&
                air.Why(cabin,true,true,true)==ShipAir.Cause.None,"the switch is named first, then the open door");
            air.Step(1,0,true,van,holes:torn);
            Check(air.Why(bay,false,false,false)==ShipAir.Cause.Leak && air.Why(cabin,false,false,false)==ShipAir.Cause.Power &&
                air.Why(cabin,true,true,false)==ShipAir.Cause.Pump,"then the leak, the power and the pump");
        }

        static void CheckNotices()
        {
            Check(Instruments.ValidNotice(new string('x',40)) && !Instruments.ValidNotice(new string('x',41)) &&
                !Instruments.ValidNotice("First\nSecond") &&
                !Instruments.ValidNotice("You have a hand lamp. More in the quest list.") &&
                !Instruments.ValidNotice("Your first steel is ready. A point waits in Attributes."),
                "notice rejects a second line, character 41 and the old composed quest replies");

            void Notice(string text,string expected=null)
            {
                string line=Instruments.BriefNotice(text);
                Check(Instruments.ValidNotice(line) && (expected==null || line==expected),
                    $"notice ({line.Length}): {line}");
            }

            Notice("Still 54031 m up.   Hold △ again to leave the helm","54031 m up. Hold △ again to leave");
            Notice("110 blocks missing. 12 frames wait. Land within 60 m of SITE. Helm map > Ship",
                "110 blocks missing · Map > Ship");
            Notice("999,999 blocks + 999 steel + 999 aluminium missing","999,999 blocks missing");
            Notice(Instruments.Completion("Your first steel is ready.",false));
            Notice(Instruments.Completion("You have Iron.",false));
            Notice(Instruments.Completion("You have a hand lamp.",true),
                "Lamp ready. More in the quest list.");
            Notice("You flew Copper home in an ore box.");
            Notice("Air ahead. The reel is bringing you in.");
            Notice("Hold Space to lift off   F Leave helm");
            Notice("Almost no power. Park within 30 m");
            Notice("Out of air in water. Ship picked you up.");
            Notice(new string('X',Landmark.NameLimit)+" is already here");

            foreach(var ore in Ore.Table)
            {
                var item=Stuff.Item(ore.Matter);
                Notice(Expedition.PickupNotice(item,333,"Pack",false));
                Notice(Expedition.PickupNotice(item,333,"ore box",false));
                Notice(Expedition.PickupNotice(item,333,"ore box",true));
            }
            foreach(var row in Print.Table)
            {
                Notice(row.Name+" taken");
                Notice((row.Makes==Inventory.Tool.Grip?"Multi-tool upgrade":row.Name)+" ready at printer");
            }
            foreach(HomeRefusal no in Enum.GetValues(typeof(HomeRefusal)))
            {
                if(no is HomeRefusal.SolarRamp or HomeRefusal.ShipBerth or HomeRefusal.ShipSupply or
                    HomeRefusal.ShipOrdered or HomeRefusal.BuilderUnavailable) continue;
                Notice(HomeLedger.Explain(no));
            }
        }

        // Walk from a vented compartment into a fresh one while the pumps run.
        // The visor may lift once. It used to lift, drop and lift again.
        // Stress the complete visor line, before any shortening for custom names.
        // A three-space gap follows a key. A single middle dot introduces the
        // only extra phrase allowed (warning or first-use lesson).
        static void CheckAimLines()
        {
            const string shot="Tap E   Open the side door     3,310 m/s outside     The inner door shuts to keep the rest     Door sealed   ·   Hold for options";
            Check(!Instruments.ValidAim(shot) && !Instruments.ValidAim("E   Open · No air · High winds") &&
                !Instruments.ValidAim(new string('x',41)) && Instruments.ValidAim(new string('x',40)),
                "aim rejects shot 0196, two warnings and the 41st character");

            void Aim(string target,string prompt,string expected=null,string door=null,bool wheel=false,bool vacuum=false)
            {
                string line=Instruments.AimText(prompt,door,vacuum,wheel);
                if(!Instruments.ValidAim(line) || line!=(expected??prompt))
                    Check(false,$"aim at {target} ({line.Length}): {line}");
            }
            Aim("Swift side door (0196)","E   Open the side door     3,310 m/s outside     The inner door shuts to keep the rest","E   Open · No air outside",door:"Open",wheel:true,vacuum:true);
            Aim("Side door, venting","E   Open the side door     The air goes out. Falling into the wind     The inner door shuts to keep the rest","E   Open · No air outside",door:"Open",wheel:true,vacuum:true);
            Aim("Side door, locked","E   Open side door and unlock","E   Unlock and open · Hold for options",door:"Open",wheel:true);
            Aim("Side door, second press","E   Open it anyway     3,310 m/s outside     The inner door shuts to keep the rest","E   Open anyway · Fast flight",door:"Open",wheel:true);
            Aim("Side door, venting","Venting   101 kPa     E   Open now and hold on","E   Open now · Air escapes",door:"Open",wheel:true,vacuum:true);
            Aim("Side door, landed","E   Close side door","E   Close · Hold for options",door:"Close",wheel:true);
            Aim("Side door, learned","E   Open side door","E   Open",door:"Open");
            Aim("Side door, manual","E   Open the side door by hand     Everything loose goes out     The inner door shuts to keep the rest","E   Open by hand · Loose items fly out");
            Aim("Side door, wind","E   Open the side door     The wind will bend it","E   Open · Wind can bend door",door:"Open",wheel:true);
            Aim("Side door, drop","E   Open side door     Check drop","E   Open · Check drop",door:"Open",wheel:true);
            Aim("Side door, afloat","E   Open the side door     Open water outside","E   Open · Water outside",door:"Open",wheel:true);
            Aim("Buried door","E   Open side door     99.9 m of earth behind it","E   Open · Buried door",wheel:true);
            Aim("Steps","E   Lower steps by hand");
            Aim("Stern ramp","E   Open the stern     Everything loose goes out     The inner door shuts to keep the rest     R   Have the Drover brought back","E   Lower ramp · Loose items fly out",door:"Lower ramp",wheel:true);
            Aim("Stern lock","E   Lower stern ramp and unlock","E   Unlock and lower ramp",door:"Lower ramp",wheel:true);
            Aim("Cargo door","E   Open cargo bulkhead     Only 03:29 of suit air     The inner door shuts to keep the rest","E   Open · Low suit air",door:"Open",wheel:true);
            Aim("Engineering door","E   Open engineering door     The air goes out","E   Open · Air escapes",door:"Open",wheel:true);
            Aim("Washroom door","E   Close washroom door","E   Close · Hold for options",door:"Close",wheel:true);
            Aim("Roof window","E   Close roof window by hand","E   Close by hand · Hold for options",door:"Close by hand",wheel:true);
            Aim("Roof rim","E   Climb out through the roof");
            Aim("Boarding","E   Climb aboard    Boarding drops the plug","E   Climb aboard · Drops cable");
            Aim("Hold entrance","E   Climb aboard through the hold");
            Aim("Ladder","Space   Climb      E   Take the helm","Space   Climb");
            Aim("Helm seat","E   Take the helm","E   Take helm");
            Aim("Seat","E   Sit at the drill window");
            Aim("Bunk","E   Climb up to the bunk");
            Aim("Blind","E   Pull the blind down");
            Aim("Shower","E   Temperature    Warm    100 °F","E   Temperature");
            Aim("Toilet","E   Not enough fresh water");
            Aim("Circuit","E   Cabin lights    OFF","E   Cabin lights");
            Aim("Drive isolator","Drive locked during transfer");
            Aim("Reactor","E   Shut down reactor");
            Aim("Overdrive","E   Engage overdrive");
            Aim("Helm navigation","Cinder is in the way. Jump there first");
            Aim("Drill console","E   Pull the string and release the feet");
            Aim("Suit closet","E   Hang up the deep cold suit");
            Aim("Hull tear","Hull tear    /    Carry a hull plate or seal with foam","Fit a hull plate or seal with foam");
            Aim("Foam holder","E   Take foam gun");
            Aim("Foam socket","Foam for 100 cans     E   Take Sealing foam at the printer","E   Take Sealing foam at the printer");
            Aim("Foam refill","E   Press a refill into the ship's foam","E   Refill ship foam");
            Aim("Fuel cell bay","E   Swap for fuel cell 100%     Empty fuel cell bay","E   Swap for fuel cell 100%");
            Aim("Fuel cell socket","Stop and dismount to change fuel cells");
            Aim("Ship printer","Printing Sealing foam    10:00 left\nE   Open the printer","E   Open");
            Aim("Large printer","Sealing foam needs power. Connect the power post to the ship\nE   Open the large printer     Storage   999 kg","E   Open · No power");
            Aim("Printer tray","E   Take the sealing foam     Storage   999 kg","E   Take the sealing foam");
            Aim("Furnace","Needs power    Connect the power post to the ship\nE   Open the furnace","E   Open · No power");
            Aim("Furnace feed","E   Tip in 100 kg from the box",wheel:true);
            Aim("Locker","E   Open locker","E   Open locker · Hold for options",wheel:true);
            Aim("Home door","E   Close door","E   Close · Hold for options",door:"Close",wheel:true);
            Aim("Greenhouse","E   Close greenhouse door");
            Aim("Home chair","E   Sit down");
            Aim("Home panel","No power. Use the power post lever until the ship is charging your home","Set power post to draw from ship");
            Aim("Air unit","Air unit    Door open. Good air outside","Air unit · Door open. Good air outside");
            Aim("Wall heater and cooler","E   Warmer     100 °F","E   Warmer · Hold for options",wheel:true);
            Aim("Thermometer","Reading this side     E   Read through the glass","E   Read through the glass");
            Aim("Lamp","E   Switch off");
            Aim("Solar array","E   Unfold solar array     F   Pack onto Dray ramp","E   Unfold solar array");
            Aim("Solar panel","Solar panel    0 kW    Partly shaded","Solar panel · Partly shaded");
            Aim("Wind turbine","Wind turbine    0 kW    Stopped for storm, 108 m/s","Stopped for storm, 108 m/s");
            Aim("Soil press","Soil press    Waits for spare sun or wind    99,999 blocks here","Soil press · Waits for spare sun or wind");
            Aim("Power post","E   Let the ship charge your home     Your home is charging the ship","E   Let the ship charge your home");
            Aim("Power cable","Bring the power cable from your shelter or power post","Bring the shelter or post power cable");
            Aim("Ship socket occupied","Oil pump connected. Stow the power cable at the shelter socket.","Pump connected. Stow at shelter socket");
            Aim("Ship socket occupied","Oil pump connected. Stow the power cable at the power post.","Pump connected. Stow at power post");
            Aim("Ship socket occupied","Oil pump connected. Use another ship socket","Pump connected. Use another ship socket");
            Aim("Ship socket","E   Connect the power cable");
            Aim("Locked door losing air","E   Open side door and unlock     Everything loose goes out","E   Unlock and open · Items fly out");
            Aim("Robot","E   Set it on its tracks");
            Aim("Robot dock","E   Add second robot and dock    Free    Robot    Gets up","E   Add second robot and dock");
            Aim("Ship frame","E   Take Dray cable to the aft socket");
            Aim("Shipyard tray","Dray    E   Tray    F   Give tray + stock    Missing (kg)    Shift+F   Cancel","E   Tray");
            Aim("Sand bed","E   Start wick    Sand 100 °F 100%    Covered tray 100 °F 100%    Room open","E   Start wick");
            Aim("Compost bin","E   Compost bin     Add 10 more Cellarbread or dry cuttings","E   Open compost bin");
            Aim("Oil tank","E   Pour 16599 g    Oil tank    12345 / 41500 g","E   Pour 16599 g · Hold for options",wheel:true);
            Aim("Oil tank inlet","Oil tank    41500 / 41500 g    Move closer to the inlet","Move closer to the inlet");
            Aim("Oil seep","Hold Left click   Fill canister");
            Aim("Oil pump","E   Plug power cable into host ship");
            Aim("Oil hose","E   Lay hose on wet oil or lower into hole","E   Lay hose on seep or in hole");
            Aim("Pillow tank","Pillow tank   100.0 L   Tank full   Put a canister on your belt to fill it","Equip an oil canister");
            Aim("Pillow tank, empty","Pillow tank   No power   Empty","Pillow tank empty");
            Aim("Pillow tank, full canister","Pillow tank   Tank full   Canister full","Canister full");
            Aim("Pillow tank, first fill","Pillow tank   Tank full   E   Fill canister","E   Fill canister");
            Aim("Pillow tank, second press","Pillow tank   Pumping   Canister full","Canister full");
            Aim("Tripod","E   Unplug power cable     100.00 m   100.0 mL oil   Rock     No power","E   Unplug power cable");
            Aim("Ore","Hold click   Dig   0.57s per piece","Hold click   Dig");
            Aim("Tree","Hold click   Fell this tree   1.5s","Hold click   Fell tree");
            Aim("Ore box","E   Pick up the ore box   100 kg     L   Undo the strap","E   Pick up the ore box",wheel:true);
            Aim("Satellite","E   Pick up the satellite   20 kg","E   Pick up the satellite",wheel:true);
            Aim("Slings","E   Hang it in the slings     10 of 10","E   Hang it in the slings");
            Aim("Crane","Hold F   Grab the empty ore box     W A S D   Move     Space   Up     Ctrl   Down     V   Walk     E   Put back","Hold F   Grab the empty ore box");
            Aim("Crane control","Free your hands for the crane control");
            Aim("Vehicle bed","E   Strap down the satellite   20 kg","E   Strap down the satellite");
            Aim("Drover and trike","F   Strap case to Drover and drive     R   Connect charger and O2","F   Strap case to Drover and drive");
            Aim("Service hose","R   Disconnect     Fuel cells 100%     O2 100%     Drover","R   Disconnect");
            Aim("Flooded motors","R   Dry and reset electronics");
            Aim("Sedge","E   Cut rich hay, leave a third     Rooted","E   Cut rich hay, leave a third",wheel:true);
            Aim("Pipereed","E   Cut dry stalks for compost",wheel:true);
            Aim("Plant","Hold E   Lift Ribbon Sedge with soil   0.6s","Hold E   Lift Ribbon Sedge with soil");
            Aim("Keepnuts","E   Gather 100 Keepnuts     Half stays for Pocketbills","E   Gather 100 Keepnuts");
            Aim("Dung","E   Pick up fresh pellets   /   100 g","E   Pick up fresh pellets");
            Aim("Shells","E   Sift Leafturner shells");
            Aim("Cellarer tray","E   Load sealed Cellarers onto Drover and take tray","E   Load Cellarers and take tray");
            Aim("Cellarers","Hold E   Put both Cellarers and their starter into cold sleep","Hold E   Put Cellarers in cold sleep");
            Aim("Panewort","E   Gather 15 shed Panewort skins");
            Aim("Sealed case","E   Set down sealed Thimblebacks case and connect power     Cold sleep","E   Set down case and connect power");
            Aim("Foldray","Hold E   Foldray family into cold sleep     Cold sleep","Hold E   Foldray family into cold sleep");
            Aim("Thimblebacks","Hold E   Claim both Thimblebacks");
            Aim("Reedhart","Hold E   Claim Reedhart here");
            Check(true,"one short line per aim target");
        }

        static void CheckVisorAir()
        {
            const ShipAir.Room cabin=ShipAir.Room.Cabin, bay=ShipAir.Room.Engineering;
            foreach(var (name,dray,vented,fresh) in new[]{("engineering",false,cabin,bay),("airlock",true,bay,cabin),
                ("washroom",false,cabin,ShipAir.Room.WetRoom),("cargo",true,ShipAir.Room.Cargo,bay)})
            {
                var plan=(dray?ShipType.Dray:ShipType.Kestrel).Air;
                int most=0;
                for(int wait=0;wait<=120;wait++)
                {
                    var air=new ShipAir();
                    air.Step(1.6f,60,false,plan,hatch:vented==plan.Entry?1:0,ramp:vented==plan.Entry?0:1);
                    bool suited=true;
                    int changes=0;
                    float door=0;
                    for(int i=0;i<900;i++)
                    {
                        // Open after the wait, step over the sill half a second
                        // later, shut it, and come back the same way.
                        float t=i/60f-wait*.1f;
                        door=Mathf.MoveTowards(door,t is >0 and <2.4f or >4 ? 1 : 0,1/(60*.78f));
                        float gap=Mathf.SmoothStep(0,1,door);
                        var (a,b,c)=name switch { "cargo"=>(0f,gap,0f), "washroom"=>(0f,0f,gap), _=>(gap,0f,0f) };
                        air.Step(1/60f,60,true,plan,engineering:a,cargo:b,wet:c);
                        var room=t is >.5f and <4.6f ? fresh : vented;
                        bool next=Expedition.NeedsSuit(air.Exposed(room),air.Settled(room,plan,a,b,c),air.Pressure(room),!suited);
                        if(next!=suited) changes++;
                        suited=next;
                    }
                    if(suited) throw new InvalidOperationException("The visor never lifted in a sealed cabin");
                    most=Math.Max(most,changes);
                }
                Check(most==1,$"{(dray?"Dray":"Kestrel")} visor lifts once however soon the {name} door opens after a venting");
            }
        }

        // Openings are measured from the hull. Sample rays through each one and
        // require the window over the landscape to contain them.
        static void CheckSightlines()
        {
            var full=Sightlines.Full(64,2.03f);
            Quaternion Yaw(float y,float x=0) => Quaternion.Euler(x,y,0);
            Sightlines.Window Look(Vector3 eye,Quaternion turn,Sightlines.Openings doors) => Sightlines.Look(eye,turn,full,doors);
            var shut=new Sightlines.Openings(ShipType.Kestrel.Air,false,false);
            var open=new Sightlines.Openings(ShipType.Kestrel.Air,true,true);
            Check(Look(new(0,1.67f,-7.4f),Yaw(180),shut).Empty,
                "closed compartments hide the landscape");
            Check(!Look(new(1.2f,1.67f,-4.1f),Yaw(90),shut).Empty &&
                !Look(new(0,1.67f,8.5f),Yaw(0),shut).Empty,"the hatch pane and the windscreen show it");
            var glazing=new System.Collections.Generic.List<Vector3>();
            var hull=new GameObject("Glazing check").transform;
            foreach(var part in KestrelModel.Load(hull,ShipType.Kestrel).Parts)
                if(part.Material=="K / silica laminate") glazing.AddRange(part.Mesh.vertices);
            Object.DestroyImmediate(hull.gameObject);
            int seen=0;
            var random=new System.Random(41);
            float Between(float a,float b) => a+(b-a)*(float)random.NextDouble();
            for(int i=0;i<4000;i++)
            {
                var room=i%3;
                var eye=room switch
                {
                    0=>new Vector3(Between(-.6f,.6f),Between(1,1.8f),Between(-9.2f,-5.7f)),
                    1=>new Vector3(Between(-.8f,2.3f),Between(1,1.8f),Between(-5.4f,-1)),
                    _=>new Vector3(Between(-2.5f,2.5f),Between(1,1.8f),Between(0,9))
                };
                // Aim at glass or an open door, then check the straight line.
                Vector3 through;
                if(i%2==1) through=new(KestrelWalk.Seal,Between(.1f,1.9f),KestrelWalk.Entrance+Between(-.6f,.6f));
                else through=glazing[random.Next(glazing.Count)];
                var ray=through-eye;
                bool Passes(float plane,float width,float height)
                {
                    float t=(plane-eye.z)/ray.z;
                    if(t is <=0 or >=1) return true;
                    var p=eye+ray*t;
                    return Mathf.Abs(p.x)<width && p.y>.05f && p.y<height;
                }
                if(!Passes(-5.573f,.80f,2)) continue;
                var turn=Quaternion.LookRotation(ray)*Quaternion.Euler(Between(-25,25),Between(-40,40),0);
                var local=Quaternion.Inverse(turn)*ray;
                var at=new Vector2(local.x/local.z,local.y/local.z);
                if(Mathf.Abs(at.x)>full.High.x || Mathf.Abs(at.y)>full.High.y) continue;
                var window=Look(eye,turn,open);
                if(window.Empty || at.x<window.Low.x-.001f || at.x>window.High.x+.001f || at.y<window.Low.y-.001f || at.y>window.High.y+.001f)
                    throw new InvalidOperationException($"Hid the view from {eye:F2} through {through:F2}");
                var plants=Sightlines.Narrow(turn,window,full);
                if(!plants.Visible(ray*20,(ray*20).sqrMagnitude,.01f,0))
                    throw new InvalidOperationException($"Dropped a plant seen from {eye:F2} through {through:F2}");
                seen++;
            }
            Check(seen>1200,$"{seen} lines of sight through doors and glass stay inside the drawn window");
            // A crown that is out of sight may still shade what is in sight.
            var shade=Sightlines.Narrow(Quaternion.identity,Look(new(0,1.67f,-7.4f),Yaw(180),shut),full);
            var beside=new Vector3(6,0,10);
            Check(shade.Visible(beside,beside.sqrMagnitude,.01f,400) && !shade.Visible(beside,beside.sqrMagnitude,.01f,0),
                "plants keep their shadows when no opening shows them");
            Check(Sightlines.Daylit(ShipAir.Room.Cabin,shut) && !Sightlines.Daylit(ShipAir.Room.Engineering,shut) &&
                Sightlines.Daylit(ShipAir.Room.Engineering,open),"only a sealed windowless room drops the land's shadows");
        }

        // Missing reflection weight is filled in by the open sky, which once put
        // grass on the engineering door by day and made it glow in the dark.
        static void CheckRoomImages()
        {
            float least=1;
            Vector3 at=default;
            void Sample(Vector3 p)
            {
                float share=RoomImages.Indoors(p);
                if(share>=least) return;
                least=share;
                at=p;
            }
            // Every leaf through its whole travel, with its frame and sill.
            for(float x=-1.55f;x<=1.56f;x+=.05f)
            for(float y=0;y<=2.13f;y+=.071f)
            for(float z=-.32f;z<=.33f;z+=.04f)
            {
                Sample(new(x,y,-5.573f+z));
                Sample(new(-1.1f+z,y,-3.3f+x));
            }
            // The engine room floor, casings and aft wall.
            for(float x=-2.13f;x<=2.14f;x+=.213f)
            for(float z=-9.77f;z<-5.4f;z+=.09f) { Sample(new(x,0,z)); Sample(new(x,2.1f,z)); }
            Check(least>.99f,$"doors and engine room on Kestrel reflect only the ship, least {least:F2} at {at:F2}");
        }

        // What the hands feel over time, without a controller.
        static void CheckRumble()
        {
            const float dt=1/60f;
            var hands=new Rumble();
            hands.Blow(float.NaN);
            hands.Blow(float.PositiveInfinity);
            hands.Blow(-3);
            hands.Blow(.6f);
            Check(hands.Tick(dt)==Vector2.zero,"a soft landing and invalid speeds stay silent");
            hands.Ignite();
            Check(hands.Tick(dt).x is >0 and <.1f,"a light tap at ignition");
            hands.Clear();
            hands.Blow(9);
            Check(hands.Tick(dt)==Vector2.zero,"a pause cancels the beat and preserves the rest");
            hands.Tick(2);
            hands.Blow(3);
            hands.Blow(9);
            hands.Ignite();
            float hard=hands.Tick(dt).x;
            Check(hard is >.15f and <=.25f,"only the hardest contact reaches the motors");
            int beats=0;
            for(int i=0;i<600*60;i++)
            {
                if(i%12==0) hands.Blow(3);
                if(hands.Tick(dt)!=Vector2.zero && i>=30) beats++;
            }
            Check(beats==0,"a chain of knocks never starts another beat");
            for(int i=0;i<60*60;i++)
            {
                hands.Blow(4,true);
                if(hands.Tick(dt)!=Vector2.zero) beats++;
            }
            Check(beats==0,"sliding over rock stays silent");

            foreach(int hz in new[]{30,60,144})
            {
                hands=new Rumble();
                var window=new bool[10*hz];
                int running=0,longest=0,rest=hz,shortest=hz,count=0,total=0,most=0;
                for(int i=0;i<600*hz;i++)
                {
                    // A crash competes with a landing and ignition every frame.
                    hands.Crash();
                    hands.Blow(12);
                    hands.Ignite();
                    var motors=hands.Tick(1f/hz);
                    bool on=motors!=Vector2.zero;
                    if(on)
                    {
                        if(running==0)
                        {
                            if(motors.x is <=.25f or >.6f) throw new Exception("Wrong crash strength");
                            shortest=Math.Min(shortest,rest);
                            count++;
                        }
                        longest=Math.Max(longest,++running);
                        rest=0;
                    }
                    else { running=0; rest++; }
                    int slot=i%window.Length;
                    if(window[slot]) total--;
                    window[slot]=on;
                    if(on) total++;
                    most=Math.Max(most,total);
                }
                Check(count>100 && longest<=hz && shortest>=hz && most<=hz,
                    $"{hz} Hz, ten minutes: {count} crashes, longest {longest} frames, shortest rest {shortest}, most in ten seconds {most}");
            }
            uint sum=~0u;
            foreach(char c in "123456789") sum=DualSenseReport.Add(sum,(byte)c);
            var cable=DualSenseReport.Of(48,0,new Vector2(1,.5f));
            var air=DualSenseReport.Of(547,3,new Vector2(1,.5f));
            Check(~sum==0xCBF43926 && cable.Length==48 && cable.Id==2 && cable.B1==3 && cable.B2==0 && cable.B3==128 && cable.B4==255 && cable.Check==0 &&
                air.Length==(FlightSettings.Windows?547:78) && air.Id==0x31 && air.B1==0x30 && air.B2==0x10 && air.B3==3 && air.B4==0 && air.B5==128 && air.B6==255 && air.Check==0xCE0E9CCF,
                "a DualSense is told on a cable and on the air, and its light is left alone");
            // CRC fixtures from zlib over 0xA2 followed by the first 74 report bytes.
            foreach(int size in new[]{48,78})
            {
                bool wireless=size==78;
                int rgb=wireless?47:45;
                foreach(var color in new[]{PadLight.Blue,PadLight.Red})
                {
                    var report=DualSenseReport.Of(size,3,default,color);
                    var bytes=System.Runtime.InteropServices.MemoryMarshal.AsBytes(new[]{report}.AsSpan()).Slice(InputDeviceCommand.BaseCommandSize);
                    bool red=color==PadLight.Red;
                    Check(report.Length==size && bytes[wireless?3:1]==0 && bytes[wireless?4:2]==4 &&
                        bytes[rgb]==(red?255:0) && bytes[rgb+1]==(red?0:16) && bytes[rgb+2]==(red?0:40) &&
                        report.Check==(wireless?(red?0xD7E66D2Eu:0x2FCE7DB0u):0u),
                        $"DualSense {size} bytes, {color} leaves both motors alone");
                }
            }
            var setup=DualSenseReport.Of(78,3,default,PadLight.Setup);
            var raw=System.Runtime.InteropServices.MemoryMarshal.AsBytes(new[]{setup}.AsSpan()).Slice(InputDeviceCommand.BaseCommandSize);
            Check(raw[41]==2 && raw[44]==2 && setup.Check==0xB274FBB8,"Bluetooth releases the startup light before setting a colour");
        }

        // The engine room must read as worked metal and dull paint.
        static void CheckMachinery()
        {
            var rig=new GameObject("Finish check").transform;
            try
            {
                // Default casts for every light. HullFinish holds the others.
                const uint any=1, lamplit=any|1<<5, sunlit=any|1<<6;
                int machines=0, lamp=0, sun=0;
                foreach(var part in KestrelModel.Load(rig,ShipType.Kestrel).Parts)
                {
                    var surface=part.Renderer.sharedMaterial;
                    if(surface.shader.name!="Heliopause/Hull surface") continue;
                    uint casts=part.Renderer.shadowCastingMode==ShadowCastingMode.Off ? 0 : part.Renderer.renderingLayerMask;
                    if((casts&lamplit)!=0) lamp++;
                    if((casts&sunlit)!=0) sun++;
                    if(!part.Name.Contains("induction compressor") && !part.Name.Contains("drive bank") && !part.Name.Contains("shield and bus")) continue;
                    machines++;
                    // Hands polish the rail, and varnish seals the windings.
                    bool smooth=part.Material.EndsWith("Chromed brass") || part.Material.EndsWith("Annealed copper");
                    if(surface.GetFloat("_Smoothness")>(smooth?.55f:.43f) || surface.GetFloat("_ClearCoatMask")>0 || surface.GetFloat("_Oil")==0)
                        throw new InvalidOperationException($"{part.Name} shines in {part.Material}");
                }
                Check(machines>12,$"{machines} engine room castings are satin or duller on Kestrel");
                Check(lamp<700 && sun<1100 && lamp>300 && sun>500,$"{lamp} parts shade cabin lamps and {sun} shade the sun");
            }
            finally { Object.DestroyImmediate(rig.gameObject); }
        }

        static void CheckMirror()
        {
            var mount=new GameObject("Vanity mount").transform;
            var lens=new GameObject("Mirror test").AddComponent<Camera>();
            lens.enabled=false;
            Mesh whole=new(), cut=null;
            try
            {
                mount.SetPositionAndRotation(new(1,2,3),Quaternion.Euler(13,22,-8));
                var disc=new Bounds(new(-3.465f,1.538f,-3.552f),new(.016f,.678f,.678f));
                var face=new Vector3(disc.max.x,disc.center.y,disc.center.z);
                Vector3 World(Vector3 offset) => mount.TransformPoint(face+offset);
                Check(!WetMirror.Frame(lens,mount,disc,World(Vector3.left)),"mirror ignores the wall side");
                var viewer=World(new(1,.1f,.15f));
                Check(WetMirror.Frame(lens,mount,disc,viewer) &&
                    Vector3.Distance(lens.transform.position,World(new(-1,.1f,.15f)))<.0001f,
                    "virtual eye reflects only the plane normal");
                Vector2 Image(Vector3 offset) => lens.WorldToViewportPoint(World(offset));
                Check(Vector2.Distance(Image(Vector3.zero),new(.5f,.5f))<.0001f &&
                    Vector2.Distance(Image(new(0,.339f,-.339f)),Vector2.one)<.0001f &&
                    Vector2.Distance(Image(new(1,.1f,.15f)),new(.5f-.15f/.678f,.5f+.1f/.678f))<.0001f,
                    "off-axis reflection fills the aperture and tracks the helmet on a banked ship");

                // Reaches and Trim use the active deck. These points and triangles
                // describe only the cutter's washroom and lobby.
                if(!FleetChecks || Fleet.Active!=ShipType.Kestrel) return;
                bool Seen(float x,float y,float z) => WetMirror.Reaches(disc,new(x-.05f,y-.05f,z-.05f),new(x+.05f,y+.05f,z+.05f));
                Check(Seen(-2.2f,.1f,-5.2f) && Seen(0,1,-3.4f) && Seen(3.55f,1.2f,-2) && !Seen(0,1,3) && !Seen(0,1,-7.5f) &&
                    !Seen(0,3.4f,-3.4f) && !Seen(-5,1,-3.5f),"the mirror draws the washroom and the lobby, not the rest of the ship");
                // One corner of a sheet that runs the length of the deck, with
                // three lamps on it that each have a slot.
                whole.vertices=new Vector3[]{new(-2,1,-3),new(-2,1,-4),new(-1.8f,1,-4),new(0,1,3),new(0,1,9),new(1,1,9)};
                whole.normals=Array.ConvertAll(whole.vertices,_ => Vector3.up);
                whole.subMeshCount=3;
                whole.SetTriangles(new[]{3,4,5},0);
                whole.SetTriangles(new[]{0,1,2},1);
                whole.SetTriangles(new[]{3,4,5},2);
                cut=WetMirror.Trim(whole,disc);
                Check(cut.vertexCount==3 && cut.subMeshCount==3 && cut.GetIndexCount(0)==0 && cut.GetIndexCount(1)==3 &&
                    cut.GetIndexCount(2)==0 && cut.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Normal) &&
                    Mathf.Abs(cut.bounds.max.z+3)<.001f && Mathf.Abs(cut.bounds.min.z+4)<.001f,
                    "a cut for the mirror keeps the visible triangles, their slots, their format and their bounds");
            }
            finally
            {
                Object.DestroyImmediate(whole);
                if(cut) Object.DestroyImmediate(cut);
                Object.DestroyImmediate(lens.gameObject);
                Object.DestroyImmediate(mount.gameObject);
            }
        }

        // Run the deterministic checks without entering Play mode.
        public static void Smoke()
        {
            SessionState.SetBool(Running, true);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            FlightChecks.Validate();
            Debug.Log("PASS vessel");
            CheckShipAir();
            CheckMirror();
            CheckRenderScale();
            if(FleetChecks)
            {
                CheckVisorAir();
                CheckSightlines();
                CheckRoomImages();
                CheckMachinery();
            }
            CheckAimLines();
            CheckNotices();
            CheckRumble();
            {
                Check(!default(WaterState).Valid &&
                    !new WaterState { Fresh=double.NaN }.Valid &&
                    !new WaterState { Fresh=100, Grey=30 }.Valid &&
                    !new WaterState { Fresh=38, Grey=121, Black=1 }.Valid &&
                    !new WaterState { Fresh=119, Black=41 }.Valid,
                    "missing, corrupt, non-conserving and overflowing tanks are rejected");
                var tanks=WaterState.Full;
                tanks.Draw(double.NaN,true,true,true);
                tanks.Draw(double.PositiveInfinity,true,true,true);
                tanks.Draw(-1,true,true,true);
                tanks.Draw(600,false,false,false);
                Check(tanks.Valid && tanks.Fresh==160,"closed outlets and invalid timesteps do not draw");
                tanks.Draw(60,true,false,false);
                Check(tanks.Grey==3 && tanks.Fresh==157,"galley drains into grey");
                tanks.Draw(60,false,true,false);
                Check(tanks.Grey==5 && tanks.Fresh==155,"basin drains into grey");
                tanks.Draw(60,false,false,true);
                Check(tanks.Grey==9 && tanks.Fresh==151,"shower consumes four litres per minute");
                var simultaneous=WaterState.Full;
                for(int n=0;n<3600;n++) simultaneous.Draw(1d/60,true,true,true);
                Check(simultaneous.Valid && Math.Abs(simultaneous.Fresh-tanks.Fresh)<1e-8 &&
                    Math.Abs(simultaneous.Grey-tanks.Grey)<1e-8,
                    "three simultaneous outlets conserve water across frame sizes");
                tanks.Draw(1e6,true,true,true);
                tanks.Draw(1e6,true,true,true);
                Check(tanks.Valid && !tanks.CanDraw && tanks.Fresh==40 && tanks.Grey==120 &&
                    tanks.TryFlush() && tanks.Fresh==38.75 && tanks.Black==1.25,
                    "full grey stops sinks and shower but permits toilet use");
                tanks=WaterState.Full;
                for(int n=0;n<115200;n++) tanks.Draw(1d/144,true,true,true);
                Check(tanks.Grey==120 && tanks.Fresh==40,"high frame rates retain every last flush");
                tanks=WaterState.Full;
                for(int n=0;n<32;n++) Check(tanks.TryFlush(),"flush reserved");
                Check(!tanks.TryFlush() && tanks.Fresh==120 && tanks.Black==40 && tanks.CanDraw,
                    "a full black tank only disables flushing");
                tanks.Draw(1e6,true,false,false);
                Check(tanks.Valid && tanks.Fresh==0 && !tanks.CanDraw && !tanks.TryFlush(),
                    "empty supply stops every outlet without overdraft");
            }
            float ear=0, fresh=EngineFeedback.Settle(ref ear,.5f,1/60f), steady=0;
            for(int i=0;i<60*40;i++) steady=EngineFeedback.Settle(ref ear,.5f,1/60f);
            float surge=EngineFeedback.Settle(ref ear,.9f,1/60f), eased=EngineFeedback.Settle(ref ear,.3f,1/60f);
            Check(fresh>.49f && steady is >.19f and <.22f && surge>.8f && eased<steady &&
                EngineFeedback.Settle(ref ear,float.NaN,1)==0,$"a steady drone settles from {fresh:F2} to {steady:F2} and a change is heard again");
            float newcomer=0, loudest=0, end=0;
            for(int i=0;i<60*6;i++) loudest=Mathf.Max(loudest,end=EngineFeedback.Settle(ref newcomer,.5f,1/60f,i/60f));
            float begun=0;
            Check(EngineFeedback.Settle(ref begun,.5f,1/60f,0)==0 && loudest<.21f && end>.19f && EngineFeedback.Settle(ref newcomer,.9f,1/60f,7)>.8f,
                $"whoever appears aboard meets the hum at {end:F2}, never above {loudest:F2}, and still hears a change");
            Check(EngineFeedback.TrikeRev(0,0)==0 && EngineFeedback.TrikeRev(0,1)>0 &&
                EngineFeedback.TrikeRev(4,1)>EngineFeedback.TrikeRev(4,0) &&
                EngineFeedback.TrikeRev(4,1)==EngineFeedback.TrikeRev(-4,-1) &&
                EngineFeedback.TrikeRev(11,1)==1 && EngineFeedback.TrikeRev(float.NaN,1)==0,
                "trike motor responds to wheel speed and throttle in both directions");
            Check(Mathf.Approximately(EngineFeedback.Compressor(0),.045f) &&
                Mathf.Approximately(EngineFeedback.Compressor(.25f),.099f) &&
                Mathf.Approximately(EngineFeedback.Compressor(1),.153f) &&
                EngineFeedback.Compressor(float.NaN)==0,"cabin compressor gain across the pressure cycle");
            CheckSizes();
            CheckWorlds();
            CheckDunes();
            CheckTrajectories();
            CheckMoon();
            // Only verify.py supplies the landing survey. Other builds compile
            // RunChecks too, but Smoke must fail if the survey is missing.
            var survey = typeof(LandingSite).Assembly.GetType("Heliopause.LandingBake", throwOnError: true);
            var checkRivers = (Action)Delegate.CreateDelegate(typeof(Action), survey, "CheckRivers");
            checkRivers();
            SessionState.SetBool(Running, false);
            Debug.Log("PASS completed");
        }

        public static void Start()
        {
            SessionState.SetBool(Running, true);
            EditorSceneManager.OpenScene("Assets/Scenes/Heliopause.unity");
            ShaderUtil.allowAsyncCompilation=false;
            FlightChecks.Validate();
            Debug.Log("PASS vessel");
            // Headless flight checks have no device for the cabin cubemap.
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)
                QualitySettings.realtimeReflectionProbes=false;
            EditorApplication.EnterPlaymode();
        }

        static void Check(bool ok, string info)
        {
            Debug.Log((ok ? "PASS " : "FAIL ") + info);
            if (ok) return;
            SessionState.SetBool(Running, false);
            EditorApplication.Exit(1);
        }

        static void Press(params Key[] keys)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
            InputSystem.Update();
        }

        static IEnumerator Tap(Key key)
        {
            Press(key);
            yield return null;
            Press();
            yield return null;
            // A control answers when the hand touches it, not when the key goes down.
            // The hand counts no more than .05 s a frame and stands still in a pause.
            var hand=UnityEngine.Object.FindAnyObjectByType<Expedition>()?.Tools?.Touch;
            // TouchHand ticks in LateUpdate. Count the frame we yield, not the next one.
            for(float reach=0;key==Key.E && hand?.Active==true && Time.timeScale>0 && reach<.2f;)
            {
                reach+=Mathf.Min(Time.deltaTime,.05f);
                yield return null;
            }
        }

        static void Station(Expedition e, Expedition.Station seat) =>
            typeof(Expedition).GetMethod("SetStation", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).Invoke(e, new object[] { seat });

        static void CheckBiomes(int world)
        {
            var names=new System.Collections.Generic.HashSet<string>();
            // The landing grid can be mostly sea. Judge diversity across the planet.
            int[] biomeCounts=new int[4];
            int land=0,edges=0,frozen=0;
            for(int i=0;i<2048;i++)
            {
                double east=OceanWorld.Radius*Math.Asin((i+.5)/1024-1);
                double north=OceanWorld.Radius*Math.IEEERemainder(i*2.399963229728653,Math.PI*2);
                float y=OceanWorld.Height(east,north);
                if(y<=.5f) continue;
                var h=Habitat.Sample(east,north,y,Vector3.up);
                var next=Habitat.Sample(east+1,north,y,Vector3.up);
                if(h.Zone.Frost*h.Zone.Heat!=0 || h.Zone.Heat*next.Zone.Frost!=0 ||
                    h.Zone.Frost*next.Zone.Heat!=0 || Mathf.Abs(h.Zone.Temperature-next.Zone.Temperature)>.02f)
                    throw new InvalidOperationException($"Abrupt thermal edge on {world} at {east}, {north}");
                if(h.Zone.Frost is >0 and <1 || h.Zone.Heat is >0 and <1) edges++;
                if(h.Zone.Frost==1) frozen++;
                var mix=h.Region;
                if(mix.Heath>.5f) biomeCounts[0]++;
                if(mix.Meadow>.5f) biomeCounts[1]++;
                if(mix.Woodland>.5f) biomeCounts[2]++;
                if(mix.Marsh>.5f) biomeCounts[3]++;
                names.Add(h.BiomeName);
                land++;
            }
            Check(Array.FindAll(biomeCounts,count=>count>0).Length>=3,
                $"world {world} dominant biomes at {land} dry samples: {biomeCounts[0]} heath, {biomeCounts[1]} meadow, {biomeCounts[2]} woodland, {biomeCounts[3]} marsh");
            // Rime stays frozen across all three types of bare ground.
            if(world==3)
            {
                Check(frozen==land && names.SetEquals(new[]{"Frozen rock","Frost plain","Ice flats"}),
                    $"Rime {frozen} of {land} land sites fully frozen, regions {string.Join(", ",names)}");
                return;
            }
            Check(names.Count>=4 && edges>0,
                $"{OceanWorld.Name(world)} {land} land sites, {edges} transition sites, regions {string.Join(", ",names)}");
        }

        // The sand sea is a function of the seed. Sand rests at the angle
        // of repose, joins without a step and leaves level ground to land on.
        static void CheckDunes()
        {
            int origin=OceanWorld.World;
            try
            {
                OceanWorld.World=1;
                int sand=0,slip=0,level=0,stone=0,over=0;
                float step=0, summit=0;
                bool steady=true;
                for(int i=0;i<60000;i++)
                {
                    uint h=OceanWorld.SiteSeed(1,i,5);
                    double x=((h&65535)-32768.0)*30, z=((h>>16)-32768.0)*30;
                    float y=OceanWorld.Height(x,z);
                    var site=Habitat.Sample(x,z,y,Vector3.up);
                    if(OceanWorld.Province(x,z)!=OceanWorld.Landform.Dunes)
                    {
                        if(site.Sand>0) throw new InvalidOperationException($"Dune sand outside its landform at {x}, {z}");
                        continue;
                    }
                    if(y<3) continue;
                    summit=Mathf.Max(summit,y);
                    if(site.Sand<.99f) { stone++; continue; }
                    sand++;
                    steady&=OceanWorld.Height(x,z)==y;
                    step=Mathf.Max(step,Mathf.Abs(OceanWorld.Height(x+.05,z+.05)-y));
                    float dx=(OceanWorld.Height(x+2,z)-OceanWorld.Height(x-2,z))/4, dz=(OceanWorld.Height(x,z+2)-OceanWorld.Height(x,z-2))/4;
                    float slope=Mathf.Atan(Mathf.Sqrt(dx*dx+dz*dz))*Mathf.Rad2Deg;
                    if(slope>36) over++;
                    if(slope>29) slip++;
                    if(slope<2.3f) level++;
                }
                Check(steady && sand>2000 && stone>100 && step<.12f,
                    $"Ochre dunes repeat at {sand} sand and {stone} rock samples, largest step {step*100:F1} cm over 7 cm");
                Check(summit>150 && summit<OceanWorld.Summit,
                    $"Sandstone rises to {summit:F0} m, under the {OceanWorld.Summit} m that flight warnings expect");
                // Over 39,000 samples 0.4% pass it, 0.5% in an unlucky tenth of them.
                Check(over<.006f*sand && slip>.04f*sand && level>.2f*sand,
                    $"{over} of {sand} dune samples pass the angle of repose, {100f*slip/sand:F0}% slip face and {100f*level/sand:F0}% level");
            }
            finally { OceanWorld.World=origin; }
        }

        // Each world has a size of its own. Its hills are measured in metres, so
        // they must be as steep on the far side as at the first landing.
        static void CheckSizes()
        {
            // New journeys include Vesper’s extra 8 m/s² at the shore.
            var expected=new[]{(2000,9.80f),(1500,1.45f),(2600,1.92f),(1100,.80f),(400,.35f)};
            int origin=OceanWorld.World;
            try
            {
                float Slope(double east,double north)
                {
                    double rise=0;
                    for(int i=0;i<4000;i++)
                    {
                        double x=east+Math.Cos(i*2.39996323)*(400*Math.Sqrt(i)), z=north+Math.Sin(i*2.39996323)*(400*Math.Sqrt(i));
                        rise+=Math.Abs(OceanWorld.Height(x+40,z)-OceanWorld.Height(x,z));
                    }
                    return (float)(rise/4000);
                }
                for(int world=0;world<OceanWorld.WorldCount;world++)
                {
                    OceanWorld.World=world;
                    double r=OceanWorld.RadiusOf(world);
                    var (kilometres,gravity)=expected[world];
                    Check(OceanWorld.Radius==r && r==1000*kilometres && Mathf.Abs(Orbit.GravityAt(0)-gravity)<.002f,
                        $"{OceanWorld.Name(world)} measures {2*kilometres} km across with {Orbit.GravityAt(0):F2} m/s² at the shore, horizon {Math.Sqrt(4*r)*.001:F1} km from eye height");
                    double gap=0;
                    int joined=0;
                    for(int i=-200;i<200;i++)
                    {
                        double east=i*.0075*r;
                        gap=Math.Max(gap,Math.Abs(OceanWorld.Height(east,Math.PI*r)-OceanWorld.Height(east,-Math.PI*r)));
                        // Either side of the meridian a step of one metre is only a step.
                        double a=OceanWorld.Height(east,Math.PI*r-.5), b=OceanWorld.Height(east,-Math.PI*r+.5);
                        if(Math.Abs(a-b)<2.5) joined++;
                    }
                    Check(gap<.05 && joined==400,$"{OceanWorld.Name(world)} joins across the longitude seam to {1000*gap:F1} mm over 400 places");
                    float near=0,far=0;
                    foreach(double lat in new[]{0,.5,-.5})
                    {
                        near+=Slope(lat*r*.02,0)/3;
                        far+=Slope(lat*r,Math.PI*r*.97)/3;
                    }
                    Check(far/near is >.45f and <2.2f,$"{OceanWorld.Name(world)} rises {near:F2} m in 40 m at the first landing and {far:F2} m on the far side");
                    // Records name their own world, whichever one receives them.
                    for(int there=0;there<OceanWorld.WorldCount;there++)
                    {
                        double edge=Math.PI*OceanWorld.RadiusOf(there);
                        var front=new CrewWeather { World=there, Preset=WeatherPreset.Rain, North=edge, East=.4*edge, Direction=Vector2.up };
                        var outside=front;
                        outside.North=edge+200000;
                        var frame=new CrewFrame { World=there, Longitude=Math.PI, Latitude=.8, Rotation=Quaternion.identity };
                        var beside=frame;
                        // On the ground a metre north is one of longitude, near a pole too.
                        beside.Longitude=-Math.PI+30/OceanWorld.RadiusOf(there);
                        if(front.Valid(0,0)!=OceanWorld.HasAir(there) || outside.Valid(0,0) || Mathf.Abs(CrewCoordinates.Distance(frame,beside)-30)>.01f)
                            throw new InvalidOperationException($"From {world} a place on {there} is judged by the wrong size");
                    }
                }
                Check(true,"weather and crew positions use the size of the world they name");
            }
            finally { OceanWorld.World=origin; }
        }

        static double SplashdownNorth()
        {
            // Stay far from the scar tile. Pick by intact height so TryLand is tested independently.
            for(int i=0;i<64;i++)
            {
                double north=434000+20011*i;
                if(OceanWorld.IntactHeight(0,north)<-10) return north;
            }
            throw new InvalidOperationException($"No water deeper than 10 m along the {OceanWorld.Name(OceanWorld.World)} splashdown transect");
        }

        static void CheckWorlds()
        {
            int origin=OceanWorld.World;
            try
            {
                int worlds=OceanWorld.PlanetCount;
                var heights=new float[worlds,256];
                var cover=new Vector4[worlds,256];
                var winds=new Vector3[worlds];
                var currents=new Vector3[worlds];
                int different=0;
                for(int visit=0;visit<2*worlds;visit++)
                {
                    int world=visit%worlds;
                    OceanWorld.World=world;
                    bool replay=visit>=worlds;
                    if(!replay) CheckBiomes(world);
                    double lane=1000/OceanWorld.Radius;
                    var flow=OceanCurrent.Sample(world,0,lane,42);
                    var laterFlow=OceanCurrent.Sample(world,0,lane,42+SolarSystem.Period*.13);
                    Check(flow.y==0 && flow.magnitude is >.1f and <1.5f && (laterFlow-flow).magnitude>.05f &&
                        (!replay || flow==currents[world]) && (OceanCurrent.Sample(world,.18,-Math.PI,42)-
                        OceanCurrent.Sample(world,.18,Math.PI,42)).magnitude<.001f,
                        $"world {world} current {flow} m/s evolves to {laterFlow} m/s and wraps the longitude seam");
                    currents[world]=flow;
                    int land=0,sea=0,grass=0,rock=0;
                    bool consistent=true;
                    // Sample in reverse on the second visit to detect generation
                    // that depends on the order in which tiles were requested.
                    for(int n=0;n<256;n++)
                    {
                        int i=replay?255-n:n;
                        double x=256*(i%16-8),z=256*(i/16-8);
                        if(x==0 && z==0) continue;
                        float h=OceanWorld.Height(x,z);
                        if(replay) consistent&=h==heights[world,i];
                        else if(world==1 && Mathf.Abs(h-heights[0,i])>1) different++;
                        heights[world,i]=h;
                        bool dry=OceanWorld.TryLand(x,z,out float deck,out var normal);
                        consistent&=float.IsFinite(h) && dry==(h>=-OpenOcean.Draft);
                        if(dry)
                        {
                            land++;
                            consistent&=Mathf.Abs(deck+LandingGear.Feet[0].y-h)<.001f && Mathf.Abs(normal.sqrMagnitude-1)<.001f;
                            var bed=OceanWorld.Substrate(world,x,z,h,normal);
                            var site=Habitat.Sample(x,z,h,normal);
                            var mix=site.Region;
                            var weights=new Vector4(mix.Heath,mix.Meadow,mix.Woodland,mix.Marsh);
                            consistent&=Mathf.Abs(Vector4.Dot(weights,Vector4.one)-1)<.00001f;
                            for(int zone=0;zone<4;zone++)
                                consistent&=weights[zone] is >=0 and <=1;
                            for(int channel=0;channel<4;channel++)
                                if(!(bed[channel] is >=0 and <=1 && site.Cover[channel] is >=0 and <=1))
                                    throw new InvalidOperationException($"World {world} at ({x},{z}) has invalid substrate {bed} or cover {site.Cover}");
                            if(replay && !site.Cover.Equals(cover[world,i]))
                                throw new InvalidOperationException($"World {world} at ({x},{z}) changed cover from {cover[world,i]:F6} to {site.Cover:F6} on return");
                            cover[world,i]=site.Cover;
                            if(site.Suitable(0) && (!site.Suitable(3) || site.Rock>=.65f || site.Elevation>=49))
                                throw new InvalidOperationException($"Tree on bare or high ground at {world} ({x},{z})");
                            if(site.ColonySize>0 && (site.Cracks<=.51f || site.Rock<=.52f || site.Wind>=.65f))
                                throw new InvalidOperationException($"Fungus outside a sheltered crack at {world} ({x},{z})");
                            if(site.Suitable(3)) grass++;
                            if(site.Rock>.6f && !site.Suitable(0)) rock++;
                        }
                        else sea++;
                    }
                    Check(consistent && land>0 && sea>0,
                        $"world {world} {(replay?"return":"first visit")} has matching terrain and contact at {land} land and {sea} sea samples");
                    // Lumen is frozen and bare at its origin, so look across the climates too.
                    for(int n=0;n<256;n++)
                    {
                        double x=20011*(n%16-8),z=20011*(n/16-8);
                        if(OceanWorld.TryLand(x,z,out _,out var up) &&
                            Habitat.Sample(x,z,OceanWorld.Height(x,z),up).Suitable(3)) grass++;
                    }
                    // Only a world with life of its own carries turf (OceanWorld.HasLife).
                    Check(grass>0==OceanWorld.HasLife(world) && rock>0,
                        $"world {world} has {grass} grass sites and {rock} exposed rock sites, {land} dry samples at the origin");
                    double splash=SplashdownNorth();
                    float bottom=OceanWorld.Height(0,splash);
                    Check(bottom<-10 && !OceanWorld.TryLand(0,splash,out _,out _),
                        $"world {world} splashdown at (0, {splash}) over {-bottom:F1} m of water");
                    var deep=Habitat.Sample(0,splash,bottom,Vector3.up);
                    // Stay below even the marsh reeds' shallow-water allowance.
                    float floor=OceanWorld.Waterline(0,0)-OpenOcean.Draft-1;
                    var flooded=Habitat.Sample(0,0,floor,Vector3.up);
                    var cliff=Habitat.Sample(0,0,12,Vector3.right);
                    for(int species=0;species<5;species++)
                    {
                        if(flooded.Suitable(species))
                            throw new InvalidOperationException($"World {world} species {species} accepts open water at clearance {flooded.Clearance} m");
                        if(deep.Suitable(species))
                            throw new InvalidOperationException($"World {world} species {species} accepts deep water at clearance {deep.Clearance} m");
                        if(cliff.Suitable(species))
                            throw new InvalidOperationException($"World {world} species {species} accepts vertical rock with up {cliff.Up}");
                    }
                    var air=new Squall();
                    const double lat=.18,lon=-.26;
                    var now=air.Forecast(lat,lon);
                    var later=air.Forecast(lat,lon,150);
                    float forecastCover=air.CoverageAt(OceanWorld.Point(lat,lon),150);
                    var distant=air.Forecast(-lat,-lon);
                    air.Tick(150,0,OceanWorld.Point(lat,lon));
                    Check(Mathf.Abs(air.Coverage-forecastCover)<.001f && Mathf.Abs(air.Rain-later.Rain)<.001f,
                        $"world {world} forecast matches advancing cloud and rain coverage after 150 s");
                    if(replay)
                    {
                        Check(air.Wind==winds[world],$"world {world} weather replays at the same position and time");
                        continue;
                    }
                    var regions=new System.Collections.Generic.HashSet<OceanWorld.Landform>();
                    float highest=float.NegativeInfinity,lowest=float.PositiveInfinity;
                    int clear=0,wet=0;
                    var column=new Squall();
                    for(int i=0;i<100;i++)
                    {
                        // Equal-area latitude spacing with a golden-angle longitude offset.
                        double east=OceanWorld.Radius*Math.Asin((2*i+1)*.01-1);
                        double north=OceanWorld.Radius*Math.IEEERemainder(i*2.39996322973,2*Math.PI);
                        regions.Add(OceanWorld.Province(east,north));
                        float elevation=OceanWorld.Height(east,north);
                        highest=Mathf.Max(highest,elevation);
                        lowest=Mathf.Min(lowest,elevation);
                        var point=OceanWorld.Point(east/OceanWorld.Radius,north/OceanWorld.Radius);
                        column.Tick(1,0,point);
                        if(Mathf.Abs(column.Coverage-column.CoverageAt(point))>.001f ||
                            !(column.Coverage>=0 && column.Coverage<=1))
                            throw new InvalidOperationException($"World {world} cloud mismatch at {point}");
                        if(column.Coverage<=.6f)
                        {
                            clear++;
                            if(column.Rain!=0) throw new InvalidOperationException($"Rain in clear air at {point}");
                        }
                        if(column.Rain>0) wet++;
                        column.Tick(0,column.CloudBase+541,point);
                        if(column.Rain!=0) throw new InvalidOperationException($"Rain above cloud column at {point}");
                    }
                    Check(regions.Count>=5 && highest>20 && highest<OceanWorld.Summit && lowest< -10,
                        $"world {world} spans {regions.Count} geologic regions and {lowest:F0} to {highest:F0} m in 100 global samples, under the {OceanWorld.Summit:F0} m that flight warnings expect");
                    Check(clear>0 && wet>0,$"world {world} rain follows cloud cover with {clear} clear and {wet} wet samples");
                    winds[world]=air.Wind;
                    Check((now.Wind-later.Wind).magnitude>.1f && (now.Wind-distant.Wind).magnitude>.1f &&
                        (later.Wind-air.Wind).magnitude<.01f && Mathf.Abs(later.Rain-air.Rain)<.001f &&
                        later.CloudBase>0 && later.CloudTop>later.CloudBase,
                        $"world {world} weather varies with place and time and matches its 150 s forecast");
                    air.Tick(1,Squall.AtmosphereTop+1,OceanWorld.Point(lat,lon));
                    Check(Squall.DensityAt(0)>Squall.DensityAt(5000) && Squall.DensityAt(5000)>0 &&
                        air.Density==0 && air.Wind==Vector3.zero && air.Rain==0,
                        $"world {world} air thins and stops above {Squall.AtmosphereTop:F0} m");
                    var clearAir=WorldAtmosphere.Sample(world,0,0);
                    var storm=WorldAtmosphere.Sample(world,0,1);
                    var high=WorldAtmosphere.Sample(world,5000,1);
                    var space=WorldAtmosphere.Sample(world,Squall.TopFor(world),1);
                    Check(clearAir.PressureKPa>storm.PressureKPa && storm.PressureKPa>high.PressureKPa &&
                        high.PressureKPa>0 && high.OxygenKPa>0 && high.OxygenKPa<storm.OxygenKPa &&
                        Mathf.Abs(high.OxygenKPa-high.OxygenPercent*.01f*high.PressureKPa)<.001f &&
                        Mathf.Abs(high.Gravity-Orbit.GravityAt(5000))<.0001f,
                        $"world {world} clear pressure {clearAir.PressureKPa:F2} kPa, oxygen {clearAir.OxygenPercent:F2}%, gravity {clearAir.Gravity:F2} m/s²");
                    Check(space.Vacuum && space.PressureKPa==0 && space.OxygenKPa==0 && space.DensityKgM3==0 &&
                        space.GroundGravity==storm.Gravity && space.GroundPressureKPa==storm.PressureKPa &&
                        space.GroundOxygenKPa==storm.OxygenKPa && space.OxygenPercent==clearAir.OxygenPercent,
                        $"world {world} orbital survey retains surface readings in vacuum");
                }
                Check((currents[0]-currents[1]).magnitude>.1f,"ocean circulation differs between worlds");
                Check(OceanWorld.Seed(0)!=OceanWorld.Seed(1) && different>100 && (winds[0]-winds[1]).magnitude>.5f,
                    $"worlds have distinct climates and terrain ({different} of 255 elevations differ by over a metre)");
                OceanWorld.World=0;
                var weather=new Squall();
                weather.Tick(1,0,Vector3.zero);
                float startRain=weather.Rain;
                weather.Tick(164,0,Vector3.zero);
                float gap=weather.Rain;
                // A returning shower can pass before the end of the forecast window.
                float returnRain=0;
                for(int second=166;second<=750;second++)
                {
                    weather.Tick(1,0,Vector3.zero);
                    returnRain=Mathf.Max(returnRain,weather.Rain);
                }
                Check(startRain>.05f && gap<.005f && returnRain>.05f,
                    $"passing Vesper storm changes rain from {startRain:P0} to {gap:P0} at 165 s, then peaks at {returnRain:P0} by 750 s");
                var fair=new Squall();
                fair.Tick(62440,0,Vector3.zero);
                float wettest=fair.Rain;
                for(int i=0;i<36;i++)
                {
                    fair.Tick(5,0,Vector3.zero);
                    wettest=Mathf.Max(wettest,fair.Rain);
                }
                Check(wettest<.01f,$"Fair departure stays dry through the first three minutes, peak rain {wettest:P1}");
                uint seed=OceanWorld.Seed(0);
                float moisture=FloraField.Moisture(3600,920);
                Vector4 soil=OceanWorld.Substrate(0,3600,920,12,Vector3.up);
                try
                {
                    OceanWorld.SetPreviewSeed(0,seed^0x7a56b14du);
                    var newFront=new Squall().Forecast(.18,-.26,150);
                    int changed=0;
                    for(int x=0;x<16;x++)
                        if(x!=8 && Mathf.Abs(heights[0,128+x]-OceanWorld.Height(256*(x-8),0))>1) changed++;
                    Check(changed>=10 && (newFront.Wind-winds[0]).magnitude>.1f,
                        "changing only Vesper's seed regenerates terrain and weather");
                    Check(Mathf.Abs(FloraField.Moisture(3600,920)-moisture)>.0001f,
                        "ecological moisture follows the terrain seed");
                    Check(OceanWorld.Substrate(0,3600,920,12,Vector3.up)!=soil,
                        "changing the seed changes substrate even at fixed slope and elevation");
                }
                finally { OceanWorld.SetPreviewSeed(0,seed); }
                Check(OceanWorld.Height(256,0)==heights[0,137],"restoring the seed recovers the original terrain");
                Check(FloraField.Moisture(3600,920)==moisture &&
                    OceanWorld.Substrate(0,3600,920,12,Vector3.up).Equals(soil),
                    "restoring the seed restores the vegetation climate and substrate");
            }
            finally { OceanWorld.World=origin; }
        }

        // The picture on the helm screen against the flown trajectory.
        static void CheckOrbitShape(int world,double boost)
        {
            var path=new Orbit(.7,.35,world);
            path.Burn(boost,.2);
            path.Advance(200);
            OrbitShape Shape(out SolarLight ground)
            {
                ground=SolarSystem.Surface(world,path.Latitude,path.Angle,0,path.Epoch);
                return new OrbitShape(OceanWorld.Radius+path.Altitude,path.LocalVelocity,ground.Direction,BinarySystem.Mu(world));
            }
            var shape=Shape(out var light);
            var (low,high)=path.Apsides();
            double miss=Math.Max(Math.Abs(shape.RadiusAt(shape.Ship)-OceanWorld.Radius-path.Altitude),
                Math.Max(Math.Abs(shape.RadiusAt(shape.Low)-OceanWorld.Radius-low),
                    Math.Abs(shape.RadiusAt(shape.Low+Math.PI)-OceanWorld.Radius-high)));
            double edge=shape.UntilTerminator, round=shape.Period, lowest=double.PositiveInfinity, at=0;
            Check(miss<50 && shape.Daylight==light.Direction.y>0 && edge>0 && edge<round,
                $"world {world} orbit picture passes through the ship, its lowest and highest point within {miss:F1} m");
            bool day=shape.Daylight;
            // The other worlds' tides shift an orbit by kilometres each round, and
            // Lumen that of Rime by a hundred in an hour. Look again a quarter hour
            // ahead of each moment, as the live screen does.
            path.Advance(Math.Max(0,edge-900));
            double remaining=Shape(out _).UntilTerminator;
            path.Advance(remaining);
            Shape(out light);
            Check(Mathf.Abs(light.Direction.y)<.04f,$"world {world} {(day?"dark":"light")} below after {edge:F0} s, star height {light.Direction.y:F3}");
            // Close to Vesper even the length of a round changes on the way.
            for(int i=0;i<40 && (shape=Shape(out _)).Until(shape.Low) is >900 and var ahead;i++)
                path.Advance(Math.Max(ahead*.5,Math.Min(ahead,60)));
            low=path.Apsides().low;
            double expected=shape.Until(shape.Low);
            for(int i=0;i<1800;i++)
            {
                path.Advance(1);
                if(path.Altitude<lowest) { lowest=path.Altitude; at=i+1; }
            }
            // Rime and Cinder have a heavier neighbour close by. In that quarter hour
            // its tide changes the speed by several metres a second.
            bool paired=world>=3;
            Check(Math.Abs(at-expected)<(paired?150:30) && Math.Abs(lowest-low)<(paired?3000:1000),
                $"world {world} lowest point reached {at-expected:F0} s from the time shown, {lowest-low:F0} m from the height shown");
        }

        static void CheckDestinations()
        {
            int origin=OceanWorld.World;
            double clock=BinarySystem.Time;
            try
            {
                for(int world=0;world<OceanWorld.WorldCount;world++)
                {
                    OceanWorld.World=world;
                    CheckOrbitShape(world,60);
                    var route=new Transfer();
                    var low=new Orbit(.4,.1,world);
                    route.Observe(low,Vector2.zero);
                    Check(!route.DestinationSet && route.TargetWorld==world && route.Destination==route.Origin && !route.Clear &&
                        !route.Aligned && !route.OrbitalHop && !route.Begin(low,Quaternion.identity),
                        $"{route.Origin} is the selected world until the pilot picks another");
                    int away=(world+1)%OceanWorld.WorldCount;
                    route.Select(away);
                    route.ClearDestination();
                    route.Observe(low,Vector2.zero);
                    Check(!route.DestinationSet && route.TargetWorld==world && !route.Clear && route.TargetRadius==0,
                        "a dropped destination leaves nothing to warp to");
                    // Coasting into another world's pull changes the world below, not
                    // the pilot's choice. Reaching the chosen world completes it.
                    int third=(world+2)%OceanWorld.WorldCount;
                    route.Select(third);
                    OceanWorld.World=away;
                    route.Observe(new Orbit(0,0,away),Vector2.zero);
                    Check(route.Origin==OceanWorld.Name(away) && route.DestinationSet && route.TargetWorld==third,
                        $"crossing into {route.Origin}'s pull keeps the course to {route.Destination}");
                    OceanWorld.World=third;
                    route.Observe(new Orbit(0,0,third),Vector2.zero);
                    Check(route.Origin==OceanWorld.Name(third) && !route.DestinationSet && route.TargetWorld==third,
                        $"reaching {route.Origin} by hand completes the course");
                }
                var fall=new OrbitShape(OceanWorld.Radius+90000,Vector3.down*300,Vector3.up,BinarySystem.Mu(0));
                var escape=new OrbitShape(OceanWorld.Radius+90000,Vector3.forward*4000,Vector3.right,BinarySystem.Mu(0));
                var held=new OrbitShape(OceanWorld.Radius+90000,Vector3.zero,Vector3.right,BinarySystem.Mu(0));
                Check(double.IsInfinity(fall.Period) && double.IsInfinity(escape.Period) && double.IsInfinity(escape.UntilTerminator) &&
                    double.IsFinite(escape.Ship) && double.IsFinite(fall.Ship) && double.IsFinite(held.Ship) && double.IsFinite(held.Low),
                    "a vertical fall, an escape and a held position still give a picture");
            }
            finally
            {
                OceanWorld.World=origin;
                BinarySystem.Reset(clock);
            }
        }

        // The moon is data appended to four planets that must not notice it.
        static void CheckMoon()
        {
            const int moon=OceanWorld.PlanetCount;
            int origin=OceanWorld.World;
            double clock=BinarySystem.Time;
            try
            {
                for(int world=0;world<moon;world++)
                {
                    OceanWorld.World=world;
                    Check(OceanWorld.Radius==OceanWorld.RadiusOf(world) && ProximityFlight.OrbitHeight==145000 && OceanWorld.LocalRange==640 &&
                        ProximityFlight.TraverseSpeed is >16000 and <=20000 && OceanWorld.HasAir(world) && OceanWorld.Parent(world)<0,
                        $"{OceanWorld.Name(world)} keeps its capture orbit and flight envelope");
                    Check(OceanWorld.RadiusOf(moon)<.75*OceanWorld.Radius &&
                        OceanWorld.Mu(moon)/Math.Pow(OceanWorld.RadiusOf(moon),2)<.5*OceanWorld.Mu(world)/Math.Pow(OceanWorld.Radius,2),
                        $"the moon is clearly smaller and lighter than {OceanWorld.Name(world)}");
                }
                BinarySystem.Reset();
                double low=double.PositiveInfinity,high=0;
                for(double t=0;t<SolarSystem.Period*20;t+=3600)
                {
                    double r=Unity.Mathematics.math.length(BinarySystem.Separation(0,moon,t));
                    low=Math.Min(low,r);
                    high=Math.Max(high,r);
                }
                Check(low>9.6e6 && high<12.2e6,$"the moon falls round Vesper between {low*.001:F0} and {high*.001:F0} km");
                // A new journey opens under a crescent, and the shadow follows.
                var opening=BinarySystem.Separation(0,moon,0)-new Unity.Mathematics.double3(0,OceanWorld.RadiusOf(0),0);
                double rise=Math.Asin(opening.y/Unity.Mathematics.math.length(opening))*180/Math.PI,begins=0,ends=0;
                for(double t=0;t<7200;t+=5)
                {
                    if(SolarSystem.Surface(0,0,0,10,t).Visibility>0) continue;
                    if(begins==0) begins=t;
                    ends=t;
                }
                Check(rise is >10 and <22 && begins is >3000 and <5400 && ends-begins is >300 and <900,
                    $"the moon stands {rise:F0}° over the first landing and covers the star after {begins/60:F0} min for {(ends-begins)/60:F0} min");

                // Follow the shadow of the moon to the ground, then wait for the
                // moon to enter the shadow of its planet.
                double solar=-1,lunar=-1;
                float dark=1,edge=0;
                for(double t=0;t<3e6 && (solar<0 || lunar<0);t+=120)
                {
                    if(lunar<0 && SolarSystem.AtWorld(moon,t).Visibility<.01f) lunar=t;
                    var d=BinarySystem.Separation(0,moon,t);
                    var sun=Unity.Mathematics.math.normalize(SolarSystem.Centre(t)-BinarySystem.Centre(0,t));
                    double along=Unity.Mathematics.math.dot(d,sun),miss=Unity.Mathematics.math.lengthsq(d)-along*along,r=OceanWorld.RadiusOf(0);
                    if(solar>=0 || along<0 || miss>r*r*.5) continue;
                    var spot=Unity.Mathematics.math.normalize(d-sun*(along-Math.Sqrt(r*r-miss)));
                    double lat=Math.Asin(spot.x),lon=Math.Atan2(spot.z,spot.y);
                    var there=SolarSystem.Surface(0,lat,lon,10,t);
                    if(there.Direction.y<.3f) continue;
                    solar=t;
                    dark=there.Visibility;
                    edge=Mathf.Max(SolarSystem.Surface(0,lat-.45,lon,10,t).Visibility,SolarSystem.Surface(0,lat+.45,lon,10,t).Visibility);
                }
                Check(solar>0 && dark<.01f && edge>.9f && lunar>0,
                    $"the moon first eclipses the star after {solar/86400:F1} days and first enters the shadow of its planet after {lunar/86400:F1}");

                OceanWorld.World=moon;
                var heights=new float[400];
                float bottom=float.PositiveInfinity,top=0,steepest=0;
                int level=0;
                for(int pass=0;pass<2;pass++)
                {
                    for(int n=0;n<heights.Length;n++)
                    {
                        int i=pass==0?n:heights.Length-1-n;
                        double x=OceanWorld.Radius*Math.Asin((i+.5)/200-1),z=OceanWorld.Radius*Math.IEEERemainder(i*2.399963229728653,2*Math.PI);
                        float h=OceanWorld.Height(x,z);
                        bool dry=OceanWorld.TryLand(x,z,out _,out var normal);
                        if(!dry || !(h is >=4 and <=700) || pass==1 && h!=heights[i])
                            throw new InvalidOperationException($"Moon ground {h} at {x}, {z}, landing {dry}, first {heights[i]}");
                        heights[i]=h;
                        bottom=Mathf.Min(bottom,h);
                        top=Mathf.Max(top,h);
                        steepest=Mathf.Max(steepest,Mathf.Acos(Mathf.Clamp01(normal.y))*Mathf.Rad2Deg);
                        if(normal.y>.998f) level++;
                    }
                    OceanWorld.World=0;
                    OceanWorld.Height(1234,5678);
                    OceanWorld.World=moon;
                }
                Check(top-bottom>250 && steepest<58 && level>100,
                    $"moon ground repeats from {bottom:F0} to {top:F0} m, steepest of 400 sites {steepest:F0}°, {level/2} nearly level");
                var air=new Squall();
                air.Tick(60,0,Vector3.zero);
                var ground=Habitat.Sample(40,80,OceanWorld.Height(40,80),Vector3.up);
                bool barren=true;
                for(int species=0;species<5;species++) barren&=!ground.Suitable(species);
                var reading=WorldAtmosphere.Sample(moon,0,0);
                Check(air.Density==0 && air.Wind==Vector3.zero && air.SurfaceWind==Vector3.zero && air.Rain==0 && air.Storm==0 &&
                    air.Flash==0 && float.IsPositiveInfinity(air.Visibility) && reading.Vacuum && barren &&
                    !OceanWorld.HasSea(moon) && !OceanWorld.HasLife(moon) && Mathf.Abs(reading.GroundGravity-.35f)<.001f,
                    $"moon has no air, weather, sea or life and {reading.GroundGravity:F2} m/s² at the surface");

                // Two pilots on the moon meet at its size, not at a planet's.
                var host=new CrewFrame { World=moon,Altitude=400,Rotation=Quaternion.identity };
                var guest=host;
                guest.Longitude=50/OceanWorld.Radius;
                guest.Latitude=-30/OceanWorld.Radius;
                OceanWorld.World=0;
                bool met=CrewCoordinates.Relative(host,guest,out var gap,out _);
                OceanWorld.World=moon;
                Check(met && (gap-new Vector3(-30.03f,0,50.05f)).magnitude<.02f,$"crew on the moon see each other at {gap:F2} m from any world");

                MoonChecks.Crew(Check);
                MoonChecks.Capture(Check);

                // Vesper's tide breathes in the capture orbit but does not end
                // it, and a ship that leaves falls to the planet without a jump.
                var path=new Orbit(0,0,moon);
                double before=path.Altitude,speed=path.Speed;
                path.Advance(2*Math.PI*(OceanWorld.Radius+before)/speed);
                Check(path.World==moon && path.OrbitSafe && Math.Abs(path.Altitude-before)<25000 && speed is >330 and <380,
                    $"moon orbit at {before*.001:F0} km and {speed:F0} m/s closes to {Math.Abs(path.Altitude-before)*.001:F1} km");
                path.Burn(260);
                var point=path.BarycentricPosition;
                for(int i=0;i<4000 && path.World==moon;i++)
                {
                    point=path.BarycentricPosition+path.BarycentricVelocity*10;
                    path.Advance(10);
                }
                Check(path.World==0 && Unity.Mathematics.math.distance(point,path.BarycentricPosition)<200,
                    $"escape at {path.Altitude*.001:F0} km over Vesper hands over without a jump");
                var flight=new ProximityFlight();
                flight.ManualEntry(0,0,2000,Vector3.zero);
                var ship=new Orbit(flight);
                for(int i=0;i<60*30;i++) ProximityFlight.Fly(ship,Quaternion.identity,Vector3.forward,ProximityFlight.Unlimited,false,1f/60);
                Check(ship.Speed is >500 and <1300 && ship.Altitude is >1500 and <3500,
                    $"full thrust over the moon holds {ship.Speed:F0} m/s at {ship.Altitude:F0} m");
                for(int i=0;i<60*20 && ship.Speed>1;i++) ProximityFlight.Fly(ship,Quaternion.identity,Vector3.zero,ProximityFlight.Unlimited,true,1f/60);
                Check(ship.Speed<=1 && ship.Altitude>1000,$"H stops over the moon at {ship.Altitude:F0} m");
            }
            finally
            {
                OceanWorld.World=origin;
                BinarySystem.Reset(clock);
            }
        }

        static void CheckWarpDrop(Orbit from,int destination,float fraction)
        {
            var route=new Transfer();
            void Engage(Orbit path)
            {
                if(!route.Select(destination)) throw new InvalidOperationException("Warp destination unavailable");
                route.Observe(path,Vector2.zero);
                var facing=Quaternion.LookRotation(route.Target);
                route.Observe(path,new(facing.eulerAngles.y,facing.eulerAngles.x));
                if(!route.Begin(path,facing))
                    throw new InvalidOperationException($"Rejected alignment from primary {path.World} to {destination}");
            }
            try
            {
                var path=new Orbit(from.Angle,from.Latitude,from.World);
                Engage(path);
                float dt=route.SecondsLeft*fraction;
                path=route.Advance(path,dt);
                BinarySystem.Advance(dt);
                var point=route.BarycentricPosition;
                var direction=path.PlanetFrame(route.Course);
                double epoch=path.Epoch;
                path=route.Drop(path);
                double error=Unity.Mathematics.math.distance(point,path.BarycentricPosition);
                var forward=path.PlanetFrame(route.Orientation*Vector3.forward);
                int primary=fraction<.5f?from.World:destination;
                Check(!route.Active && route.InTransitSpace && route.TargetWorld==destination &&
                    path.World==primary && OceanWorld.World==primary && path.Epoch==epoch && error<.01 &&
                    Math.Abs(path.Speed-from.Speed)<.01 && Vector3.Dot(forward,direction)>.999f &&
                    Vector3.Dot(path.LocalVelocity.normalized,route.Course)>.999f,
                    $"warp drop at {fraction:P0} preserves course and epoch, position error {error:F4} m, speed {path.Speed:F1} m/s, primary {path.World}");
                for(int body=0;body<OceanWorld.WorldCount;body++)
                    if(!route.CanSelect(body) || !route.Select(body) || route.TargetWorld!=body)
                        throw new InvalidOperationException($"In transit, primary {primary} cannot select {body}");
                Check(!route.CanSelect(-1) && !route.CanSelect(OceanWorld.WorldCount),
                    "free flight allows every catalog world and rejects invalid targets");
                Engage(path);
                Check(Unity.Mathematics.math.distance(point,route.BarycentricPosition)<.01,
                    "re-engaging warp starts from the release point");
                path=route.Advance(path,route.SecondsLeft);
                Check(!route.Active && !route.InTransitSpace && path.World==destination && path.OrbitSafe &&
                    !route.CanSelect(destination) && route.CanSelect(from.World) &&
                    !route.DestinationSet && route.TargetWorld==destination,
                    $"warp resumes from primary {primary} and reaches stable orbit at {destination}");
            }
            finally
            {
                OceanWorld.World=from.World;
                BinarySystem.Reset(from.Epoch);
            }
        }

        static void CheckTransfers()
        {
            int origin=OceanWorld.World;
            double clock=BinarySystem.Time;
            try
            {
                for(int world=0;world<OceanWorld.WorldCount;world++)
                for(int destination=0;destination<OceanWorld.WorldCount;destination++)
                for(int season=0;season<4;season++)
                {
                    if(destination==world) continue;
                    OceanWorld.World=world;
                    double epoch=SolarSystem.Period*season/4;
                    // The moon or its planet can stand in the way for an hour or
                    // two. Leave when the lane opens, as the pilot is told to.
                    Orbit path;
                    for(;;epoch+=900)
                    {
                        BinarySystem.Reset(epoch);
                        var radial=Unity.Mathematics.math.normalize(BinarySystem.Separation(world,destination,epoch));
                        path=new Orbit(Math.Atan2(radial.z,radial.y),Math.Asin(radial.x),world);
                        var probe=new Transfer();
                        probe.Select(destination);
                        probe.Observe(path,Vector2.zero);
                        if(probe.Clear || epoch>SolarSystem.Period*season/4+14400) break;
                    }
                    if(world==0 && destination==1 && season==0)
                    {
                        CheckWarpDrop(path,destination,.25f);
                        CheckWarpDrop(path,destination,.75f);
                    }
                    var route=new Transfer();
                    if(!route.Select(destination) || route.Select(world) || route.Select(-1) ||
                        route.TargetWorld!=destination || route.Destination!=OceanWorld.Name(destination))
                        throw new InvalidOperationException($"Invalid target selection from {world} to {destination}");
                    route.Observe(path,Vector2.zero);
                    var toward=route.Target;
                    var angles=new Vector2(Mathf.Atan2(toward.x,toward.z)*Mathf.Rad2Deg,
                        -Mathf.Asin(Mathf.Clamp(toward.y,-1,1))*Mathf.Rad2Deg);
                    route.Observe(path,angles);
                    if(!route.Begin(path,Quaternion.Euler(angles.y,angles.x,0)))
                        throw new InvalidOperationException($"Clear departure rejected, {world} to {destination}, season {season}");
                    if(route.Select((destination+1)%OceanWorld.WorldCount) || route.TargetWorld!=destination)
                        throw new InvalidOperationException($"A selected transfer from {world} to {destination} changed target in flight");
                    double margin=double.PositiveInfinity;
                    for(int i=0;i<700 && route.Active;i++)
                    {
                        path=route.Advance(path,.1f);
                        BinarySystem.Advance(.1f);
                        for(int body=0;body<OceanWorld.WorldCount;body++)
                        {
                            var offset=route.BarycentricPosition-BinarySystem.Centre(body,path.Epoch);
                            margin=Math.Min(margin,Unity.Mathematics.math.length(offset)-OceanWorld.RadiusOf(body)-Squall.TopFor(body));
                        }
                    }
                    var sun=SolarSystem.Surface(path.World,path.Latitude,path.Angle,0,path.Epoch);
                    // A satellite may lie wholly in its planet's shadow.
                    bool lit=OceanWorld.Parent(destination)>=0 || sun.Visibility>.95f;
                    Check(!route.Active && path.World==destination && path.OrbitSafe && margin>=-2 &&
                        lit && sun.Direction.y>.4f,
                        $"world {world} to {destination} season {season} transfer clears atmosphere by {margin:F0} m, arrival sun {sun.Direction.y:F2} with {sun.Visibility:P0} visibility");
                }
            }
            finally
            {
                OceanWorld.World=origin;
                BinarySystem.Reset(clock);
            }
        }

        static void CheckTrajectories()
        {
            double time=BinarySystem.Time;
            // Only moons stay close to their parents. On different rings the
            // separation sweeps from the difference of the radii to their sum.
            // EphemerisTable allows 5% radial variation on each ring.
            for(int i=0;i<OceanWorld.WorldCount;i++) for(int j=0;j<i;j++)
            {
                double near=double.PositiveInfinity,far=0,mean=0;
                for(int n=0;n<400;n++)
                {
                    double r=Unity.Mathematics.math.length(BinarySystem.Separation(i,j,n*7865003.0));
                    near=Math.Min(near,r);
                    far=Math.Max(far,r);
                    mean+=r/400;
                }
                double named=BinarySystem.Distance(i,j);
                double a=BinarySystem.Distance(Ephemeris.Star,i),b=BinarySystem.Distance(Ephemeris.Star,j);
                bool parentPair=OceanWorld.Host(i)==j || OceanWorld.Host(j)==i;
                bool range=parentPair ? far/near<1.45 :
                    Math.Abs(near-Math.Abs(a-b))<.05*(a+b) && Math.Abs(far-(a+b))<.05*(a+b);
                Check(BinarySystem.Distance(j,i)==named && Math.Abs(mean/named-1)<.02 && range &&
                    near>BinarySystem.Reach(i)+OceanWorld.RadiusOf(j) && near>BinarySystem.Reach(j)+OceanWorld.RadiusOf(i),
                    $"{OceanWorld.Name(i)} and {OceanWorld.Name(j)} stay between {near*1e-6:F1} and {far*1e-6:F1} thousand km for a century (mean {mean*1e-6:F1}, expected {named*1e-6:F1})");
            }
            var local=new ProximityFlight();
            local.ManualEntry(145005,.27,0);
            var radial=new Orbit(local);
            Check(!radial.OrbitSafe && radial.Speed<7 && radial.Apsides().low<0,
                "crossing orbital altitude without tangential speed stays on a falling trajectory");
            local.ManualEntry(145005,.27,(float)Math.Sqrt(BinarySystem.Mu(0)/(OceanWorld.RadiusOf(0)+145005)));
            var path=new Orbit(local);
            Check(path.OrbitSafe && (path.LocalVelocity-local.Velocity).magnitude<.001f &&
                Math.Abs(path.Angle-local.Longitude)<1e-6,"local to orbital handoff preserves position and velocity");
            foreach(int hz in new[]{30,60,144})
            {
                var flight=new Orbit(local);
                var (place,pace)=EphemerisTable.Fall(flight,60);
                for(int i=0;i<60*hz;i++) ProximityFlight.Fly(flight,Quaternion.identity,Vector3.zero,0,false,1f/hz);
                double drift=Unity.Mathematics.math.distance(place,flight.BarycentricPosition);
                double energy=.5*(Unity.Mathematics.math.lengthsq(flight.BarycentricVelocity)-Unity.Mathematics.math.lengthsq(pace));
                Check(drift<.01 && Math.Abs(energy)<.1 && Math.Abs(flight.Epoch-path.Epoch-60)<.001 && flight.Altitude<path.Altitude,
                    $"60 s unpowered coast at {hz} Hz stays {drift:F4} m and {energy:F4} m²/s² from the independent path");
            }
            var inclined=new Orbit(.27,.6);
            local.ManualEntry(inclined);
            var independent=new Orbit(local);
            double period=2*Math.PI*(OceanWorld.Radius+inclined.Altitude)/inclined.Speed;
            inclined.Advance(period);
            independent.Advance(period);
            double separation=Unity.Mathematics.math.distance(independent.BarycentricPosition,inclined.BarycentricPosition);
            Check(separation<5 && (independent.LocalVelocity-inclined.LocalVelocity).magnitude<.002f,
                $"inclined orbital handoff stays within {separation:F2} m after a revolution");
            int origin=OceanWorld.World;
            try
            {
                float FirstImpulse(float spool)
                {
                    local.ManualEntry(0,0,50,Vector3.zero);
                    var flight=new Orbit(local);
                    ProximityFlight.Fly(flight,Quaternion.identity,Vector3.forward,ProximityFlight.Unlimited,false,1f/60,spool:spool);
                    return flight.LocalVelocity.z;
                }
                float cold=FirstImpulse(0),early=FirstImpulse(.25f),half=FirstImpulse(.5f),hot=FirstImpulse(1);
                Check(Mathf.Abs(cold)<.001f && early>.01f && early<half && half<hot &&
                    Mathf.Abs(half*2-hot)<.001f,"forward thrust builds continuously through ignition");
                var down=Quaternion.Euler(90,0,0);
                for(int world=0;world<OceanWorld.PlanetCount;world++)
                {
                    OceanWorld.World=world;
                    // Integrate the vertical force law separately from Fly at a fixed
                    // rate. Fast dives can reach the surface before the 30 s cutoff.
                    double FallSpeed(float speed,Quaternion attitude)
                    {
                        const float dt=1f/240;
                        double height=3000;
                        for(int i=0;i<30*240 && height>0;i++)
                        {
                            float air=Squall.DensityAt((float)height);
                            float acceleration=Orbit.GravityAt(height)-
                                ProximityFlight.Drag(Vector3.up*speed,air,attitude,1).y;
                            height-=(speed+.5f*dt*acceleration)*dt;
                            speed+=acceleration*dt;
                        }
                        return speed;
                    }
                    double expectedNose=FallSpeed(800,down),expectedBeam=FallSpeed(800,Quaternion.identity),
                        expectedSlow=FallSpeed(150,down);
                    foreach(int hz in new[]{30,144})
                    {
                        var dive=new Orbit(0,0,world);
                        float step=1f/hz;
                        double Coast(float speed,Quaternion attitude)
                        {
                            local.ManualEntry(0,0,3000,Vector3.down*speed);
                            var falling=new Orbit(local);
                            for(int i=0;i<30*hz && falling.Altitude>0;i++)
                                ProximityFlight.Fly(falling,attitude,Vector3.zero,0,false,step);
                            return -falling.LocalVelocity.y;
                        }
                        double nose=Coast(800,down),broadside=Coast(800,Quaternion.identity),slow=Coast(150,down);
                        Check(nose>2*broadside && slow<150 && Math.Abs(nose/expectedNose-1)<.02 &&
                            Math.Abs(broadside/expectedBeam-1)<.02 && Math.Abs(slow/expectedSlow-1)<.02,
                            $"world {world} cutoff at {hz} Hz, nose {nose:F1} m/s, broadside {broadside:F1} m/s, slow dive {slow:F1} m/s"+
                            $", expected {expectedNose:F1}, {expectedBeam:F1}, {expectedSlow:F1} m/s");
                        local.ManualEntry(0,0,50,Vector3.zero);
                        var pass=new Orbit(local);
                        int ticks=0;
                        while(pass.Speed<90 && ticks<9*hz)
                        {
                            ProximityFlight.Fly(pass,Quaternion.identity,Vector3.forward,ProximityFlight.Unlimited,false,step);
                            ticks++;
                        }
                        Check(ticks*step is >6 and <7,$"world {world} level flight reaches 90 m/s in {ticks*step:F2}s at {hz} Hz");
                        while(ticks++<30*hz) ProximityFlight.Fly(pass,Quaternion.identity,Vector3.forward,ProximityFlight.Unlimited,false,step);
                        Check(pass.Speed is >750 and <950,$"world {world} retains atmospheric maximum {pass.Speed:F1} m/s");
                        while(dive.Altitude>3000 && dive.Epoch-time<60)
                            ProximityFlight.Fly(dive,down,Vector3.forward,ProximityFlight.Unlimited,false,step);
                        local.ManualEntry(dive);
                        var braking=new Orbit(local);
                        for(int i=0;i<9*hz && braking.Speed>1;i++)
                            ProximityFlight.Fly(braking,down,Vector3.zero,ProximityFlight.Unlimited,true,step);
                        Check(braking.Speed<=1 && braking.Altitude>150 && braking.Altitude<dive.Altitude,
                            $"world {world} H from 3 km arrests the dive with {braking.Altitude:F0} m left at {hz} Hz");
                        while(dive.Altitude>80 && dive.Epoch-time<60)
                            ProximityFlight.Fly(dive,down,Vector3.forward,ProximityFlight.Unlimited,false,step);
                        Check(dive.Altitude<=80 && dive.Epoch-time>=45 && dive.LocalVelocity.y< -700,
                            $"world {world} unbraked dive from orbit in {dive.Epoch-time:F1} s, {dive.LocalVelocity.y:F0} m/s at {hz} Hz");
                    }
                }
                foreach(int world in new[]{0,1})
                {
                    OceanWorld.World=world;
                    var route=new Orbit(0,0,world);
                    var coast=new Orbit(0,0,world);
                    const float dt=1f/30;
                    for(int i=0;i<600;i++)
                    {
                        ProximityFlight.Fly(route,Quaternion.identity,Vector3.zero,ProximityFlight.Unlimited,false,dt);
                        ProximityFlight.Fly(coast,Quaternion.identity,Vector3.zero,0,false,dt);
                    }
                    Check((route.LocalVelocity-coast.LocalVelocity).magnitude<.001f && Math.Abs(route.Altitude-coast.Altitude)<.01,
                        $"world {world} hands off and ignition cutoff coast identically");
                    foreach(int hz in new[]{30,60,144})
                    {
                        var fast=new Orbit(0,0,world);
                        fast.Burn(2000-fast.Speed);
                        var ballistic=new Orbit(0,0,world);
                        ballistic.Burn(2000-ballistic.Speed);
                        float step=1f/hz;
                        for(int i=0;i<5*hz;i++)
                        {
                            ProximityFlight.Fly(fast,Quaternion.identity,Vector3.zero,0,false,step);
                            ballistic.Advance(step);
                        }
                        Check(Math.Abs(fast.Speed-ballistic.Speed)<.001,
                            $"world {world} engine-off coast matches gravity at {hz} Hz, {fast.Speed:F3} m/s");
                        double restart=fast.Speed;
                        for(int i=0;i<3*hz;i++)
                            ProximityFlight.Fly(fast,Quaternion.identity,Vector3.forward*.125f,1200,false,step);
                        Check(fast.Speed>restart-1,$"world {world} a lower speed limit keeps {fast.Speed:F2} m/s at {hz} Hz");
                        for(int i=0;i<hz;i++)
                            ProximityFlight.Fly(fast,Quaternion.identity,Vector3.back,1200,false,step);
                        Check(fast.Speed<restart-100,$"world {world} reverse still brakes at {hz} Hz");
                    }
                    foreach(var push in new[]{Vector3.forward,new Vector3(0,1,1)})
                    {
                        var slow=new Orbit(0,0,world);
                        double before=slow.Speed;
                        for(int i=0;i<90;i++) ProximityFlight.Fly(slow,Quaternion.identity,push,300,false,1f/30);
                        Check(slow.Speed>before-2,$"world {world} a 300 m/s limit never brakes an orbit, {push} keeps {slow.Speed:F0} of {before:F0} m/s");
                    }
                    var turn=new Orbit(0,0,world);
                    var climb=new Orbit(0,0,world);
                    var strafe=new Orbit(0,0,world);
                    double initialSpeed=turn.Speed;
                    for(int i=0;i<30;i++)
                    {
                        ProximityFlight.Fly(turn,Quaternion.Euler(0,90,0),Vector3.forward,ProximityFlight.Unlimited,false,dt);
                        ProximityFlight.Fly(climb,Quaternion.identity,Vector3.up,ProximityFlight.Unlimited,false,dt);
                        ProximityFlight.Fly(strafe,Quaternion.identity,new(1,1,0),ProximityFlight.Unlimited,false,dt);
                    }
                    float bend=Mathf.Atan2(turn.LocalVelocity.x,turn.LocalVelocity.z)*Mathf.Rad2Deg;
                    Check(Math.Abs(turn.LocalVelocity.z-initialSpeed)<initialSpeed*.1 && bend is >1 and <5 &&
                        climb.LocalVelocity.z>initialSpeed*.99 && climb.LocalVelocity.y is >1 and <40,
                        $"world {world} full thrust preserves orbital momentum after turning {turn.LocalVelocity} and lifting {climb.LocalVelocity}");
                    Check(strafe.LocalVelocity.x>5 && strafe.LocalVelocity.y>1 && strafe.LocalVelocity.z>initialSpeed*.9,
                        $"world {world} simultaneous strafe and lift retain both thrust axes at an open limit {strafe.LocalVelocity}");
                    route=new Orbit(0,0,world);
                    double altitude=route.Altitude,peak=0;
                    int ticks=0;
                    while(route.Angle>=0 && ticks<400*30)
                    {
                        ProximityFlight.Fly(route,Quaternion.identity,Vector3.forward,ProximityFlight.Unlimited,false,dt);
                        peak=Math.Max(peak,Math.Abs(route.Altitude-altitude));
                        ticks++;
                    }
                    Check(route.Angle< -3.13 && peak<1000 && route.Speed>ProximityFlight.TraverseSpeed*.95,
                        $"world {world} half circuit in {ticks*dt:F1}s at {route.Speed:F0} m/s, altitude drift {peak:F1} m");
                    for(int i=0;i<1800 && route.Speed>1;i++)
                    {
                        ProximityFlight.Fly(route,Quaternion.identity,Vector3.zero,ProximityFlight.Unlimited,true,dt);
                        peak=Math.Max(peak,Math.Abs(route.Altitude-altitude));
                    }
                    Check(route.Speed<=1 && peak<1000,$"world {world} H brakes traversal to {route.Speed:F2} m/s with {peak:F1} m drift");
                    for(int i=0;i<15;i++) ProximityFlight.Fly(route,Quaternion.Euler(30,0,0),Vector3.forward,ProximityFlight.Unlimited,false,dt);
                    Check(route.LocalVelocity.y< -1,$"world {world} pitch down leaves level traversal");
                }
            }
            finally { OceanWorld.World=origin; }
            Check(BinarySystem.Time==time,"forecast trajectories do not advance the simulation clock");
            CheckTransfers();
            CheckDestinations();
        }

        static void CheckBallisticWaterEntry(Expedition e)
        {
            var flight=e.Local;
            int scars=ImpactField.Count;
            bool running=e.EngineOn;
            if(running) e.HelmAction("Engine");
            // Survey the active Vesper terrain. The old shelf at north 45725
            // is deep water on land 2. Check both ends of the hull as well.
            int channelNorth=0,shelfNorth=0;
            var survey=new System.Random(17);
            for(int i=0;i<40000 && (channelNorth==0 || shelfNorth==0);i++)
            {
                int north=i==0 ? 1000 : i==1 ? 45725 : survey.Next(1,2000000);
                float Depth(int offset) => -OceanWorld.ChartHeight(0,north+offset);
                float depth=Depth(0);
                if(channelNorth==0 && depth>35 && Depth(-18)>35 && Depth(18)>35) channelNorth=north;
                if(shelfNorth==0 && depth is >7 and <9 && Depth(-18) is >6 and <11 &&
                    Depth(18) is >6 and <11) shelfNorth=north;
            }
            Check(channelNorth!=0 && shelfNorth!=0,
                $"Vesper water entry stations, channel north {channelNorth}, shelf north {shelfNorth}, " +
                $"bed {OceanWorld.ChartHeight(0,shelfNorth):F2} m");
            float Replay(int north,float speed,int hz)
            {
                float dt=1f/hz;
                e.StopTurn(Quaternion.identity);
                flight.ManualEntry(0,north/OceanWorld.Radius,speed<2?1:32,Vector3.down*speed);
                e.weather.Simulate(e,dt);
                float depth=0,submerged=0,fastestRise=0,spray=0,keelGap=float.PositiveInfinity;
                float settled=-1, entry=-1, surface=0;
                for(int frame=0;frame<hz*14;frame++)
                {
                    flight.Tick(e,Vector3.zero,dt,e.Rotation);
                    var at=flight.Position;
                    if(entry<0 && flight.WaterImpact>0)
                    {
                        entry=flight.ContactSpeed;
                        surface=flight.WaveHeight;
                    }
                    float immersion=flight.WaveHeight-at.y;
                    depth=Mathf.Max(depth,immersion);
                    spray=Mathf.Max(spray,flight.WaterImpact);
                    fastestRise=Mathf.Max(fastestRise,flight.Velocity.y);
                    if(immersion>5 && !e.Afloat) submerged+=dt;
                    if(e.Afloat && settled<0) settled=frame*dt;
                    if(north==shelfNorth)
                    {
                        if(!OceanWorld.TryFloor(at.x,at.z,out float bed))
                            bed=OceanWorld.ChartHeight(at.x,at.z);
                        keelGap=Mathf.Min(keelGap,at.y-bed);
                    }
                }
                string label=$"{speed:F0} m/s at {hz} Hz, depth {depth:F2} m, " +
                    $"under {submerged:F2} s, peak rise {fastestRise:F2} m/s, afloat {settled:F2} s";
                Check(e.Afloat && settled>0 && Mathf.Abs(flight.Position.y-flight.WaveHeight)<.45f &&
                    fastestRise<4 && flight.WaterImpact==0 && e.damage.Integrity>=87 &&
                    e.damage.CanSeal && !e.damage.GlassOpen && e.damage.LegsIntact==4 &&
                    !e.damage.Debris && ImpactField.Count==scars,"sealed water recovery "+label);
                if(speed<2)
                    Check(depth<1 && e.damage.Integrity==100,"gentle set-down "+label);
                else if(north==shelfNorth)
                    Check(depth is >2 and <10 && keelGap>.6f,
                        $"shelf at north {north} arrests dive with deck {keelGap:F2} m over bed, "+label);
                else if(speed==1000)
                {
                    // The engine is off, so air drag alone slows the dive on
                    // its way down. Predict what is left of it at the water.
                    var fall=Vector3.down*speed;
                    var wind=e.weather.Airflow.Wind;
                    float dragScale=e.Mass.DragScale;
                    const float step=1f/10000;
                    for(float height=32;height>surface;height+=fall.y*step)
                        fall+=ProximityFlight.Drag(wind-fall,Squall.DensityAt(height),e.Rotation,dragScale,wind)*step;
                    Check(spray==1 && Mathf.Abs(entry+fall.y)<5 && submerged>4 && depth is >18 and <35 &&
                        settled>6,$"full immersion under momentum {label}, at the water {entry:F1} m/s, " +
                        $"drag predicts {-fall.y:F1}, spray {spray:F2}");
                }
                e.damage.Service();
                return depth;
            }
            Replay(channelNorth,1,30);
            float fast=Replay(channelNorth,100,30);
            float dive=Replay(channelNorth,1000,60);
            float slowFrame=Replay(channelNorth,1000,10);
            Check(fast>5 && dive>fast+6 && Mathf.Abs(slowFrame-dive)<.5f,
                $"entry depth follows speed across tick rates, {fast:F2}, {dive:F2}, {slowFrame:F2} m");
            Replay(shelfNorth,1000,30);
            if(running) e.HelmAction("Engine");
        }

        // Low flights over coasts on every world. In clear air only the drive and
        // the wind may change the speed, whatever stops the ship must stand where it
        // is drawn, and the ground that is drawn must be the ground that is felt.
        static void CheckEmptyAir(Expedition e)
        {
            var contacts=new HullContacts();
            for(int i=0;i<12;i++) for(int blow=1;blow<3;blow++) contacts.Add(e,"Thing "+i,Vector3.zero,blow+i);
            contacts.Add(e,"A slow rub",Vector3.zero,.2f);
            var kept=contacts.Latest();
            Check(contacts.Count==12 && kept.Length==10 && kept[0].What=="Thing 11" && kept[9].What=="Thing 2" && kept[0].Speed==13,
                "the last ten contacts are kept by name, each with its hardest blow");

            var flight=(Action<Hands,float>)typeof(Expedition).GetMethod("Flight",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
                .CreateDelegate(typeof(Action<Hands,float>),e);
            var plants=e.weather.GetComponent<FloraField>();
            int home=OceanWorld.World;
            double latitude=e.Local.Latitude,longitude=e.Local.Longitude,altitude=e.Local.Position.y;
            var pose=e.Rotation;
            bool running=e.EngineOn;
            Press();
            const float dt=1f/30, speed=60;
            var random=new System.Random(17);
            int flights=0,coasts=0,ground=0,solid=0;
            float widest=0;
            // The highest ground within reach of the hull, or the sea.
            float Under(double x,double z)
            {
                float top=Mathf.Max(0,e.Local.WaveHeight);
                for(int i=-3;i<=3;i++) for(int j=-3;j<=3;j++) top=Mathf.Max(top,OceanWorld.Height(x+6*i,z+6*j));
                return top;
            }
            for(int world=0;world<OceanWorld.WorldCount;world++)
            for(int place=0;place<2;place++)
            {
                OceanWorld.World=world;
                double east=0,north=0;
                // Shallow water with land close by, where the bed rises under the ship.
                for(int i=0;i<40000;i++)
                {
                    (east,north)=((random.NextDouble()-.5)*2e6,(random.NextDouble()-.5)*2e6);
                    if(OceanWorld.Height(east,north) is >-12 and <-2 && OceanWorld.Height(east+300,north) is >2 and <40) break;
                }
                for(int leg=0;leg<6;leg++)
                {
                    float height=new[]{5f,9,14,17,28,45}[(leg+place)%6];
                    var course=Quaternion.Euler(0,60*leg,0);
                    e.damage.Service();
                    if(!e.EngineOn) e.HelmAction("Engine");
                    for(int i=0;i<300 && !e.DriveReady;i++) flight(e.Hands,dt);
                    typeof(Expedition).GetProperty("ThrustCut").GetSetMethod(true).Invoke(e,new object[]{false});
                    e.StopTurn(course);
                    e.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,height,course*Vector3.forward*speed);
                    e.SetLimiter(Expedition.LimiterAt(speed));
                    e.weather.Simulate(e,dt);
                    plants.Refresh(true);
                    Press(Key.W);
                    flights++;
                    for(int step=0;step<240;step++)
                    {
                        var before=e.Local.Velocity;
                        float level=e.Local.Position.y;
                        bool wooded=Array.Exists(Physics.OverlapSphere(Vector3.zero,24,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),thing=>thing.GetComponent<FloraTrunk>());
                        flight(e.Hands,dt);
                        double x=e.Latitude*OceanWorld.Radius,z=e.SurfaceAngle*OceanWorld.Radius;
                        float change=(e.Local.Velocity-before).magnitude,air=level-2.2f-Under(x,z);
                        // The shore moves the sea level under a low hull, never one in the air.
                        if(air<1.5f) { coasts++; break; }
                        if(change>4 || Mathf.Abs(e.Local.Position.y-level)>4)
                        {
                            // Trees, rocks and freight stations rise above the ground.
                            var met=e.Local.Contacts.Count>0 ? e.Local.Contacts.Latest()[0].What : "";
                            bool drawn=wooded && met=="Flora trunk";
                            foreach(var thing in Physics.OverlapSphere(Vector3.zero,22,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                                // The GPU draws trees and the rocks of the desert without a renderer.
                                drawn|=thing is MeshCollider && thing.name==met && met!="Ocean island" && Shader.GetGlobalFloat("_GroundCoverage")>22 &&
                                    (world==1 || thing.GetComponent<FloraTrunk>() || thing.GetComponentInChildren<Renderer>() is { enabled:true });
                            if(!drawn) throw new InvalidOperationException(FormattableString.Invariant(
                                $"The ship hit something in empty air on {OceanWorld.Name(world)} at {x:F0}, {z:F0}, {air:F1} m above the ground, {before:F1} became {e.Local.Velocity:F1}, named '{met}'"));
                            solid++;
                            break;
                        }
                        e.weather.Simulate(e,dt);
                        plants.Refresh(true);
                        if(step%20!=0) continue;
                        Physics.SyncTransforms();
                        var up=Quaternion.Inverse(e.Rotation)*Vector3.up;
                        foreach(var hit in Physics.RaycastAll(up*200,-up,600,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                        {
                            if(hit.collider.name!="Ocean island") continue;
                            float seen=e.Local.Position.y+200-hit.distance;
                            var mesh=((MeshCollider)hit.collider).sharedMesh;
                            if(!OceanWorld.TryFloor(x,z,out float felt) || !hit.collider.GetComponent<MeshRenderer>().enabled ||
                                hit.collider.GetComponent<MeshFilter>().sharedMesh!=mesh)
                                throw new InvalidOperationException($"Ground without a picture on {OceanWorld.Name(world)} at {x:F0}, {z:F0}");
                            widest=Mathf.Max(widest,Mathf.Abs(seen-felt));
                            ground++;
                        }
                    }
                    // Sixty flights share one editor frame. Submit each leg's
                    // weather and terrain work before starting the next on Metal.
                    if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Metal) GL.Flush();
                }
            }
            Press();
            Check(flights==12*OceanWorld.WorldCount && coasts>4 && ground>20 && widest<.05f,
                $"nothing stops the ship in clear air on {flights} low flights over every world. {coasts} came down to a coast, {solid} met a tree or a rock, and drawn and felt ground agree to {widest*1000:F0} mm at {ground} points");
            OceanWorld.World=home;
            e.SetLimiter(1);
            e.damage.Service();
            e.StopTurn(pose);
            e.Local.ManualEntry(latitude,longitude,altitude,Vector3.zero);
            e.weather.Simulate(e,dt);
            if(e.EngineOn!=running) e.HelmAction("Engine");
        }

        // The one idea behind the helm: W goes, the limiter says how fast,
        // letting go coasts, Shift boosts and X brakes.
        static IEnumerator CheckGo(Expedition e)
        {
            var wheel=InputSystem.AddDevice<Mouse>();
            void Roll(float notches)
            {
                InputSystem.QueueStateEvent(wheel,new MouseState {scroll=new Vector2(0,notches)});
                InputSystem.Update();
            }
            Check(e.Limiter==1 && e.LimitText=="MAX","a pilot who never touches the wheel has no speed limit");
            e.SetLimiter(.5f);
            float start=e.Limiter;
            Roll(3);
            yield return null;
            float raised=e.Limiter;
            Roll(0);
            yield return null;
            Check(raised>start && e.Limiter==raised,"a wheel step raises the limit once");
            Roll(-120);
            yield return null;
            Roll(0);
            Check(e.Limiter<raised && e.Limiter>start,"a platform that reports 120 a notch moves the limit one step");
            InputSystem.RemoveDevice(wheel);

            // Fly at one fixed step so distances do not depend on the editor.
            var flight=(Action<Hands,float>)typeof(Expedition).GetMethod("Flight",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
                .CreateDelegate(typeof(Action<Hands,float>),e);
            void Fly(float seconds,params Key[] keys)
            {
                Press(keys);
                for(int i=0;i<seconds*60;i++) flight(e.Hands,1f/60);
            }
            var origin=e.Local;
            double latitude=origin.Latitude,longitude=origin.Longitude,altitude=origin.Position.y;
            double pad=altitude-origin.Clearance;
            var pose=e.Rotation;
            float Ahead(Vector3? velocity=null) => Vector3.Dot(velocity??e.Local.Velocity,e.Rotation*Vector3.forward);
            void Reset(float speed)
            {
                e.StopTurn(Quaternion.identity);
                e.Local.ManualEntry(latitude,longitude,3000,Vector3.forward*speed);
            }
            e.SetLimiter(Expedition.LimiterAt(100));
            Reset(0);
            Fly(1,Key.W);
            float early=Ahead();
            Fly(14,Key.W);
            float steady=Ahead(), cruiseLoad=e.Output;
            Check(early is >4 and <16 && Mathf.Abs(steady-100)<4 && Mathf.Abs(e.VerticalSpeed)<3,
                $"W gathers {early:F1} m/s in a second and holds the 100 m/s limit at {steady:F1}");
            Check(e.LimitReached,"the helm says that the limit is what holds the ship back");
            Fly(10,Key.W);
            Check(!e.LimitReached,"a pilot who keeps the limit is told once");
            float released=Ahead();
            // Idle lift counters gravity. Predict the coast with drag alone,
            // including the wind and the low-speed blend below 40 m/s. Falling
            // air in a downburst takes the ship along, so predict height too.
            var coastVelocity=e.Local.Velocity;
            float coastHeight=e.Altitude;
            var wind=e.weather.Airflow.Wind;
            float density=Squall.DensityAt(e.Local.Position.y), dragScale=e.Mass.DragScale;
            var attitude=e.Rotation;
            float Coast(float seconds)
            {
                for(int i=0;i<seconds*120;i++)
                {
                    coastVelocity+=ProximityFlight.Drag(wind-coastVelocity,density,attitude,dragScale,wind)/120;
                    coastHeight+=coastVelocity.y/120;
                }
                return Vector3.Dot(coastVelocity,attitude*Vector3.forward);
            }
            float expected=Coast(.5f);
            Fly(.5f);
            Check(e.Powered && !e.Holding && Ahead()<released && Mathf.Abs(Ahead()-expected)<.5f,
                $"releasing W coasts from {released:F1} to {Ahead():F1} m/s in half a second, drag predicts {expected:F1}");
            expected=Coast(20);
            Fly(20);
            float idle=e.Output;
            Check(e.Powered && !e.Holding && Mathf.Abs(Ahead()-expected)<1 && Mathf.Abs(e.Altitude-coastHeight)<10 && idle<cruiseLoad,
                $"hands off, air drag slows the ship to {Ahead():F1} m/s, predicted {expected:F1}, at {e.Altitude:F0} m, predicted {coastHeight:F0} in {wind.y:F1} m/s of vertical wind, load {idle:F2} below {cruiseLoad:F2}");

            Reset(100);
            Fly(1,Key.D,Key.W);
            Fly(8,Key.W);
            var side=Vector3.Dot(e.Local.Velocity,e.Rotation*Vector3.right);
            Check(Mathf.Abs(side)<4,$"coupled flight stops the sideways drift, {side:F1} m/s");

            e.SetLimiter(1);
            Reset(0);
            Fly(3,Key.Space);
            float climb=e.VerticalSpeed;
            Fly(3,Key.W);
            Check(climb>10 && e.VerticalSpeed<.15f*climb && Ahead()>25,
                $"W after a climb levels off from {climb:F1} to {e.VerticalSpeed:F1} m/s while gathering {Ahead():F1} m/s, even at MAX");
            e.SetLimiter(Expedition.LimiterAt(100));

            Reset(0);
            // Fixed steps skip HUD repaints. Sample the free hint row at each
            // checkpoint, with earlier action results out of the way.
            e.ClearMessages();
            Fly(.3f,Key.LeftShift);
            bool hasty=e.ReadRow(e.Prompt.Length==0)?.Contains("HOLD W")==true;
            Fly(.4f,Key.LeftShift);
            Check(!hasty && e.ReadRow(e.Prompt.Length==0)=="HOLD W TO GO. SHIFT ONLY BOOSTS" && !e.Boosting && Ahead()<4,
                "Shift alone does not move the ship and says what does");

            Reset(100);
            float battery=e.PowerPercent;
            Fly(12,Key.W);
            float plain=battery-e.PowerPercent;
            battery=e.PowerPercent;
            Fly(1,Key.W,Key.LeftShift);
            float roar=e.Output;
            Fly(11,Key.W,Key.LeftShift);
            float spent=battery-e.PowerPercent;
            battery=e.PowerPercent;
            Fly(6,Key.W,Key.LeftShift);
            float held=battery-e.PowerPercent;
            Check(e.Boosting && Ahead() is >180 and <205 && roar>.9f && spent>plain+.5f && held<.3f*spent,
                $"Shift doubles the limit to {Ahead():F0} m/s at engine load {roar:F2}. The push costs {spent:F1}% of the battery against {plain:F2}%, holding it {held:F2}%");
            Fly(12,Key.W);
            Check(!e.Boosting && Mathf.Abs(Ahead()-100)<5,$"releasing Shift settles back to {Ahead():F1} m/s");

            Reset(100);
            Fly(1,Key.X,Key.W);
            Check(e.Holding && Ahead()<40,$"X brakes even with W held, {Ahead():F1} m/s after a second");
            Fly(4);
            Check(e.Holding && e.PilotSpeed<1,"X leaves the ship holding its position");
            Fly(.2f,Key.W);
            Check(!e.Holding,"W releases the hold");
            Fly(1);

            e.HelmAction("Cruise");
            Fly(6);
            Check(e.Cruising && !e.Steady && Ahead()>40,$"cruise from a hover works up to the limit, {Ahead():F1} m/s");
            e.HelmAction("Cruise");
            e.SetLimiter(1);
            Reset(60);
            e.HelmAction("Cruise");
            Fly(20);
            float kept=Ahead();
            Fly(3,Key.W);
            float faster=Ahead();
            Fly(20);
            Check(e.Steady && Mathf.Abs(kept-60)<3 && faster>kept+15 && Mathf.Abs(Ahead()-faster)<4,
                $"cruise holds {kept:F1} m/s with the limit at MAX, and W on top sets {faster:F1}, held at {Ahead():F1}");
            e.SetLimiter(Expedition.LimiterAt(100));
            Fly(.1f,Key.S);
            Fly(.1f);
            Check(e.Cruising && e.FlightInput.z<0,"S sets reverse and release keeps it");
            Fly(.1f,Key.X);
            Check(!e.Cruising,"X ends cruise");
            Fly(.1f,Key.W);

            // Measure manual descent without the emergency stop interrupting the dive.
            bool safeAutopilot=e.Settings.safeAutopilot;
            try
            {
                e.Settings.safeAutopilot=false;
                foreach(var boost in new[]{false,true})
                {
                    e.StopTurn(Quaternion.identity);
                    // C no longer flares. Stop the dive above the pad before testing the climb.
                    e.Local.ManualEntry(latitude,longitude,pad+100,Vector3.zero);
                    if(boost) Press(Key.C,Key.LeftShift); else Press(Key.C);
                    for(int i=0;i<600 && e.Local.Clearance>30;i++) flight(e.Hands,1f/60);
                    Check(e.Local.Clearance is >0 and <=30 && e.VerticalSpeed < -12 && e.damage.Integrity==100,
                        $"C {(boost?"with boost ":"")}descends without flaring at {-e.VerticalSpeed:F1} m/s, clearance {e.Local.Clearance:F1} m, integrity {e.damage.Integrity}");
                }
            }
            finally { e.Settings.safeAutopilot=safeAutopilot; }
            // The legs fold with frames, which the fixed steps below do not
            // give them. Stow them before the air can tear them off.
            Press();
            e.StopTurn(Quaternion.identity);
            e.Local.ManualEntry(latitude,longitude,400,Vector3.zero);
            if(e.GearDown) e.HelmAction("Gear");
            yield return new WaitForSeconds(1.9f);
            Check(!e.GearDown && e.damage.LegsIntact==4,"gear stowed for the climb");

            // Leaving a world must never depend on finding the wheel. Orbit and
            // back again, so put the frame of reference right by hand.
            var energy=typeof(PowerSupply).GetField("energy",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var charge=energy.GetValue(e.Power);
            void Put(string name,object value) => typeof(Expedition).GetProperty(name).GetSetMethod(true).Invoke(e,new[]{value});
            float Leave(float limit,float nose,out float cost,params Key[] keys)
            {
                Put("InOrbit",false);
                energy.SetValue(e.Power,charge);
                e.StopTurn(Quaternion.Euler(-nose,0,0));
                e.Local.ManualEntry(latitude,longitude,400,Vector3.zero);
                e.SetLimiter(limit);
                float before=e.PowerPercent, seconds=0;
                for(;seconds<120 && !e.InOrbit && !e.Lost;seconds+=.5f) Fly(.5f,keys);
                cost=before-e.PowerPercent;
                return e.InOrbit ? seconds : float.PositiveInfinity;
            }
            // Same Vesper face as the Swift cruise checks, here on Kestrel.
            bool safe=e.Settings.safeAutopilot;
            e.Settings.safeAutopilot=true;
            var approach=Quaternion.Euler(0,75,0);
            var heading=approach*Vector3.forward;
            e.StopTurn(approach);
            e.SetLimiter(1);
            e.Local.ManualEntry((28692.56-2433*heading.x)/OceanWorld.Radius,
                (72197.38-2433*heading.z)/OceanWorld.Radius,933,heading*811);
            e.HelmAction("Cruise");
            Station(e,Expedition.Station.Walking);
            Check(e.Cruising,"cruise carries on after leaving the helm");
            Fly(10);
            Check(!e.Cruising && e.Holding && e.PilotSpeed<.4f && e.Local.ImpactCount==0 &&
                e.Local.Clearance>0 && e.damage.Integrity==100,"safe autopilot stops unattended cruise before the mountain");
            Station(e,Expedition.Station.Helm);
            e.Settings.safeAutopilot=safe;
            Put("Holding",false);

            float rise=Leave(1,0,out float cheap,Key.Space);
            Check(rise<100,$"Space reaches space in {rise:F0} s for {cheap:F1}% of the battery");
            float limited=Leave(Expedition.LimiterAt(100),0,out _,Key.Space);
            Check(Mathf.Abs(limited-rise)<2,$"a 100 m/s limit does not hold a climb down, {limited:F0} s");
            float steep=Leave(1,35,out _,Key.W);
            Check(steep<100,$"W with the nose 35 degrees up reaches space in {steep:F0} s");
            Put("InOrbit",false);
            energy.SetValue(e.Power,charge);
            var climbing=Quaternion.Euler(-21,0,0);
            e.StopTurn(climbing);
            e.Local.ManualEntry(latitude,longitude,600,climbing*Vector3.forward*600);
            e.SetLimiter(1);
            e.HelmAction("Cruise");
            Station(e,Expedition.Station.Walking);
            float away=0, slowest=600, quickest=600, drop=float.MaxValue, height=e.Altitude;
            for(;away<420 && !e.Lost && !e.InOrbit;away+=1)
            {
                Fly(1);
                slowest=Mathf.Min(slowest,e.PilotSpeed); quickest=Mathf.Max(quickest,e.PilotSpeed);
                drop=Mathf.Min(drop,e.Altitude-height); height=e.Altitude;
            }
            bool arrived=e.InOrbit;
            float nose=Mathf.DeltaAngle(0,e.Attitude.y);
            Fly(60);
            Check(arrived && drop>0 && slowest>570 && quickest<640 && Mathf.Abs(nose+21)<2 && e.InOrbit && e.Altitude>height,
                $"a pilot who walks away during a climb is carried into space in {away:F0} s at {slowest:F0} to {quickest:F0} m/s, nose {-nose:F1} degrees up, still rising a minute later from {height:F0} to {e.Altitude:F0} m");
            bool carried=e.Cruising;
            Station(e,Expedition.Station.Helm);
            e.HelmAction("Cruise");
            Check(carried && !e.Cruising,"cruise lasts until the pilot is back at the helm and presses Z");
            float rush=Leave(1,0,out float dear,Key.Space,Key.LeftShift);
            Check(rush<.8f*rise && dear>cheap && dear<25,$"boost cuts the climb to {rush:F0} s for {dear:F1}% of the battery");

            void Circle()
            {
                energy.SetValue(e.Power,charge);
                e.StopTurn(Quaternion.identity);
                Put("Path",new Orbit(longitude,latitude));
                Put("InOrbit",true);
                e.SetLimiter(Expedition.LimiterAt(300));
            }
            Circle();
            float orbital=Ahead(e.Path.LocalVelocity);
            battery=e.PowerPercent;
            Fly(5,Key.W);
            Check(e.AtLimit && Mathf.Abs(Ahead(e.Path.LocalVelocity)-orbital)<2,"W above the limit coasts and says so");
            Fly(4,Key.W,Key.LeftShift);
            Check(e.Boosting && Ahead(e.Path.LocalVelocity)>orbital+300,
                $"boost pushes past the limit in orbit, {orbital:F0} to {Ahead(e.Path.LocalVelocity):F0} m/s");
            foreach(var key in new[]{Key.A,Key.D,Key.Space})
            {
                Circle();
                Fly(4,key);
                var drift=Quaternion.Inverse(e.Rotation)*e.Path.LocalVelocity;
                float slide=key==Key.Space ? drift.y : key==Key.D ? drift.x : -drift.x;
                Check(slide>50 && Mathf.Abs(drift.z-orbital)<5,
                    $"{key} in orbit adds {slide:F0} m/s its own way and leaves {drift.z:F0} of {orbital:F0} m/s ahead");
            }
            energy.SetValue(e.Power,charge);
            Press();
            void Place(Orbit orbit) { Put("Path",orbit); Put("InOrbit",true); }
            yield return CheckWorlds(e,Place);
            energy.SetValue(e.Power,charge);
            var settings=e.Settings;
            var levels=(settings.volume,settings.music);
            try
            {
                settings.volume=.86f;
                settings.music=.65f;
                yield return CheckTransfer(e,Place);
            }
            finally { (settings.volume,settings.music)=levels; }
            energy.SetValue(e.Power,charge);
            Put("InOrbit",false);
            e.StopTurn(pose);
            e.Local.ManualEntry(latitude,longitude,altitude,Vector3.zero);
            e.SetLimiter(1);
            yield return CheckNoWorlds(e);
            if(!e.GearDown) e.HelmAction("Gear");
            yield return new WaitForSeconds(1.9f);

            var load=typeof(ProximityFlight).GetProperty("StrutLoad",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            float seconds=0;
            // Start the final press of C just above the pad for a soft touchdown.
            e.Local.ManualEntry(latitude,longitude,pad+.5f,Vector3.zero);
            // The first compression can rebound and unload the shoes. Hold C
            // until they carry the ship steadily, while the helm is still live.
            int steadySteps=0;
            for(;seconds<60 && steadySteps<3;seconds+=.05f)
            {
                Fly(.05f,Key.C);
                steadySteps=(float)load.GetValue(e.Local)>.85f && e.PilotSpeed<.1f ? steadySteps+1 : 0;
            }
            Check(steadySteps==3 && e.Hovering && e.DriveReady,
                $"feet carry {load.GetValue(e.Local):P0} at {e.PilotSpeed:F2} m/s after {seconds:F2} s with the helm active");
            e.HelmAction("Cruise");
            Press(Key.W,Key.LeftShift);
            float drive=0;
            bool locked=!e.Cruising;
            for(int i=0;i<36;i++)
            {
                flight(e.Hands,1f/60);
                drive=Mathf.Max(drive,Mathf.Abs(e.Translation.z));
                locked&=!e.Cruising && !e.Boosting;
            }
            Check(locked && drive==0 && e.PilotSpeed<.5f && e.Output<.3f,
                $"loaded shoes lock out W, boost and cruise, peak drive {drive:F2}, {e.PilotSpeed:F2} m/s at engine load {e.Output:F2}");
            Press();
            e.StopTurn(pose);
            e.Local.ManualEntry(latitude,longitude,altitude,Vector3.zero);
            Check(e.GearDown && e.Hovering && e.damage.LegsIntact==4,$"the ship is back over its pad, gear {e.GearDown}, hovering {e.Hovering}, {e.damage.LegsIntact} legs");
        }

        static IEnumerator AimPointer(Expedition e,Mouse mouse,Vector2 point)
        {
            var bounds=e.eyes.pixelRect;
            // On a busy machine the frame times jump, and each jump costs another try.
            for(int frame=0;frame<120;frame++)
            {
                var remaining=point-e.pointer.Cursor;
                float pixels=remaining.magnitude;
                if(pixels<=1) break;
                InputSystem.QueueStateEvent(mouse,new MouseState{delta=remaining/HelmPointer.Gain(e.pointer.Look,e.eyes.fieldOfView,bounds.height)});
                InputSystem.Update();
                yield return null;
            }
            Check(Vector2.Distance(e.pointer.Cursor,point)<=2,$"pointer reaches {point} at {e.pointer.Cursor}");
        }

        // Where the ephemeris puts a world, apart from everything the pointer
        // reads, so a wrong mark cannot vouch for itself.
        static Vector3 Toward(Expedition e,int world,out float clear)
        {
            var path=e.Path;
            var centre=path.PlanetFrame(Vector3.up)*(float)(OceanWorld.Radius+path.Altitude);
            var apart=BinarySystem.Separation(path.World,world,path.Epoch);
            var line=new Vector3((float)apart.x,(float)apart.y,(float)apart.z)-centre;
            float radius=Mathf.Asin((float)OceanWorld.Radius/line.magnitude)*Mathf.Rad2Deg;
            float limb=Mathf.Asin((float)OceanWorld.Radius/centre.magnitude)*Mathf.Rad2Deg;
            // In radii of the disc. Above one it is whole, below minus one it is gone.
            clear=(Vector3.Angle(line,-centre)-limb)/radius;
            return path.Local(line).normalized;
        }

        static Vector2 OnGlass(Expedition e,Vector3 local) =>
            e.eyes.WorldToScreenPoint(e.eyes.transform.position+Quaternion.Inverse(e.Rotation)*local*100);

        static IEnumerator PressMouse(Mouse mouse,MouseButton button=MouseButton.Left)
        {
            InputSystem.QueueStateEvent(mouse,new MouseState().WithButton(button));
            InputSystem.Update();
            yield return null;
            InputSystem.QueueStateEvent(mouse,new MouseState());
            InputSystem.Update();
            yield return null;
        }

        static IEnumerator CheckWorlds(Expedition e,Action<Orbit> place)
        {
            var home=e.Path;
            var mouse=InputSystem.AddDevice<Mouse>();
            var glass=typeof(HelmPointer).GetField("glass",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            // The whole card has to stand in one pane.
            bool InPane(Rect card)
            {
                var pane=glass.GetValue(e.pointer);
                return e.eyes.pixelRect.Contains(card.min) && e.eyes.pixelRect.Contains(card.max) &&
                    (bool)pane.GetType().GetMethod("Fits").Invoke(pane,new object[]{card.center,card.size*.5f});
            }
            // Earlier freight checks may have left a course.
            e.Map.DropCourse(e);
            int shown=0,hidden=0,open=-1;
            Orbit lane=null;
            for(int side=0;side<4;side++)
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                if(world==e.Path.World) continue;
                place(new Orbit(side*Math.PI/2,.2,home.World));
                var way=Toward(e,world,out float clear);
                if(Mathf.Abs(clear)<1.2f) continue;
                string at=$"{OceanWorld.Name(world)} from {side*90} degrees";
                // Level and over the shoulder, so marks and cards meet every edge of the pane.
                e.StopTurn(Quaternion.LookRotation(way)*Quaternion.Euler(4+side,side*4-7,0));
                Press();
                yield return null;
                yield return null;
                Check(e.pointer.PointedTag.width==0 && e.pointer.DestinationTag.width==0,$"no card stands in the glass unasked, {at}, course {e.Route.DestinationSet}, pointer {e.pointer.Free}");
                Press(Key.LeftAlt);
                yield return null;
                yield return AimPointer(e,mouse,OnGlass(e,Toward(e,world,out _)));
                if(clear<0)
                {
                    Check(e.pointer.Pointed!=world,"a world behind the planet gives nothing away, "+at);
                    hidden++;
                    continue;
                }
                Check(e.pointer.Pointed==world && e.Target==OceanWorld.Name(world) && InPane(e.pointer.PointedTag),
                    $"a visible world answers with its card in one pane, {at}, {e.pointer.PointedTag}");
                shown++;
                if(e.Route.DestinationSet) Check(false,"pointing alone chooses nothing");
                yield return PressMouse(mouse);
                Check(!e.Map.Open && e.Route.DestinationSet && e.Route.TargetWorld==world && e.pointer.Selected && e.pointer.Pointed<0 &&
                    InPane(e.pointer.DestinationTag) && !e.Route.Assisting && !e.Route.Active,"a click makes it the destination without the map, "+at);
                if(e.pointer.WarpButton.width>0)
                {
                    Check(InPane(e.pointer.WarpButton),"the warp action stays in the pane, "+at);
                    if(open<0 && e.Route.Clear && !e.Route.WaitRequired) { open=world; lane=new Orbit(side*Math.PI/2,.2,home.World); }
                }
                else Check(e.pointer.Hint(e).Length>0,"a refusal is said on the card, "+e.pointer.Hint(e));
                e.Map.DropCourse(e);
            }
            Check(shown>3 && hidden>0,$"{shown} worlds in sight and {hidden} behind the planet were tried");
            Check(open>=0,"one of them has an open lane");

            // A swaying turn carries a world through the pane ahead. Its card
            // goes along and does not flutter between two sides.
            place(lane);
            Press();
            yield return null;
            yield return null;
            e.Map.SetCourse(e,open);
            int hops=0;
            Vector2 lean=default;
            float reach=40*Mathf.Min(e.eyes.pixelRect.width/1280f,e.eyes.pixelRect.height/800f);
            for(int i=0;i<=80;i++)
            {
                e.StopTurn(Quaternion.LookRotation(Toward(e,open,out _))*Quaternion.Euler(1,10-.25f*i+i%2*.4f,0));
                yield return null;
                var now=e.pointer.DestinationTag.center-e.pointer.Marker;
                Check(e.pointer.DiscRadius>0 && InPane(e.pointer.DestinationTag),$"the card stays with its world in a turn, step {i}");
                if(i>0 && (now-lean).magnitude>reach) hops++;
                lean=now;
            }
            Check(hops<3,$"the card of {OceanWorld.Name(open)} changed sides {hops} times");
            e.Map.DropCourse(e);

            // The dot alone, then the whole way to warp without the map.
            place(lane);
            Press();
            yield return null;
            Quaternion Dead() => Quaternion.LookRotation(Toward(e,open,out _))*
                Quaternion.Inverse(Quaternion.LookRotation(e.eyes.transform.forward));
            e.StopTurn(Dead());
            yield return null;
            yield return null;
            Check(!e.pointer.Free && e.pointer.Pointed==open && e.pointer.PointedTag.width==0 && e.Target==OceanWorld.Name(open),
                "the dot on a world marks it without a card");
            yield return PressMouse(mouse);
            Check(e.Route.TargetWorld==open && e.pointer.Selected && e.pointer.Free,"a click on the dot selects it");
            yield return PressMouse(mouse,MouseButton.Right);
            Check(!e.pointer.Selected && !e.pointer.Free && e.Route.DestinationSet,"right click closes the action and keeps the course");
            e.Map.DropCourse(e);
            e.StopTurn(Quaternion.LookRotation(Toward(e,open,out _))*Quaternion.Euler(0,12,0));
            Press(Key.LeftAlt);
            yield return null;
            yield return AimPointer(e,mouse,OnGlass(e,Toward(e,open,out _)));
            yield return PressMouse(mouse);
            yield return AimPointer(e,mouse,e.pointer.WarpButton.center);
            Check(e.pointer.OverWarp,"the action waits under its button");
            yield return PressMouse(mouse);
            Check(!e.Map.Open && e.Route.TargetWorld==open && (e.Route.Assisting || e.Route.Active),
                $"two clicks start the warp to {OceanWorld.Name(open)}, {e.Message}");
            Press();
            yield return Tap(Key.J);
            Check(!e.Route.Assisting && !e.Route.Active,"J cancels it");
            e.Map.DropCourse(e);
            InputSystem.RemoveDevice(mouse);
            place(home);
            yield return null;
        }

        static IEnumerator CheckTransfer(Expedition e,Action<Orbit> place)
        {
            IEnumerator Until(string what,Func<bool> done,float seconds)
            {
                float start=Time.time, limit=Time.maximumDeltaTime;
                Time.maximumDeltaTime=.1f;
                Time.timeScale=8;
                while(!done() && !e.Lost && Time.time-start<seconds) yield return null;
                Time.timeScale=1;
                Time.maximumDeltaTime=limit;
                Check(done() && !e.Lost,$"{what} in {Time.time-start:F1}s, height {e.Altitude:F0}, {e.Message}");
                yield return null;
            }

            var audio=e.sounds;
            var voices=audio.GetComponentsInChildren<AudioSource>();
            bool Routed(AudioClip clip,bool loop=false) =>
                clip && Array.Exists(voices,v=>v.clip==clip && v.loop==loop && v.volume>0);
            var screen=e.avionics.transform.Find("MFD 0");
            string Nav(float x,float y,bool click=false)
            {
                var eye=e.eyes.transform.position;
                return e.avionics.PointAt(eye,(screen.TransformPoint(x,y,0)-eye).normalized,click,false);
            }

            // Start on the near side, independent of the longitude of the launch pad.
            var radial=Unity.Mathematics.math.normalize(BinarySystem.Separation(0,1,BinarySystem.Time));
            place(new Orbit(Math.Atan2(radial.z,radial.y),Math.Asin(radial.x),0));
            yield return null;
            // The helm screen is about the world below. It offers no other
            // world, and only shows and drops one picked on the map.
            string Offers()
            {
                string found="";
                for(float y=-.140f;y<.141f;y+=.010f)
                for(float x=-.230f;x<.231f;x+=.010f)
                {
                    string hint=Nav(x,y);
                    for(int world=0;world<OceanWorld.WorldCount;world++)
                        if(hint?.Contains(OceanWorld.Name(world))==true && !found.Contains(hint)) found+=hint+";";
                }
                return found;
            }
            Check(!e.Route.DestinationSet && e.Route.TargetWorld==OceanWorld.World && Offers()=="",
                "orbit after dropping a course offers no other world");
            e.Map.SetCourse(e,1);
            Check(e.Route.DestinationSet && e.Route.TargetWorld==1 && Offers()=="Drop the course to OCHRE;",
                $"in orbit the navigation screen shows the world picked on the map and nothing else to select, {Offers()}");
            Check(Nav(.199f,-.130f,true)=="Drop the course to OCHRE" && !e.Route.DestinationSet &&
                e.Route.TargetWorld==OceanWorld.World,"DROP on the navigation screen returns to the world below");
            yield return null;
            Check(Offers()=="" && !e.Route.Clear && !e.Route.Aligned && e.pointer.DestinationTag.width==0,
                "without a destination neither the screen nor the windscreen names another world");
            yield return Tap(Key.J);
            Check(!e.Route.Active && !e.Route.Assisting && e.Message.Contains("CLICK A WORLD") && e.Message.Length<=35,
                "J asks for a destination, "+e.Message);
            foreach(int destination in new[]{2,3,1})
            {
                e.Map.SetCourse(e,destination);
                Check(e.Route.DestinationSet && e.Route.TargetWorld==destination && !e.Route.Active && !e.Route.Assisting &&
                    Offers()==$"Drop the course to {OceanWorld.Name(destination)};",
                    $"the map sets course for {OceanWorld.Name(destination)} without starting a transfer");
                Check(!e.Message.Contains("CLICK A WORLD"),"a chosen world takes the request away");
            }
            yield return null;
            Check(e.Route.Clear && OceanWorld.World==0,"Ochre is in sight for the transfer controls");
            var chartPose=Quaternion.LookRotation(e.Route.Target)*Quaternion.Euler(0,55,0);
            e.StopTurn(chartPose);
            yield return Tap(Key.M);
            Check(e.Map.Open && !e.Route.Aligned && e.Route.Clear &&
                e.Map.SelectedWorld==e.Route.TargetWorld,"system map starts with a clear off-axis target");
            var chartMouse=InputSystem.AddDevice<Mouse>();
            IEnumerator ClickChart(Vector2 point)
            {
                var state=new MouseState {position=point};
                InputSystem.QueueStateEvent(chartMouse,state.WithButton(MouseButton.Left));
                InputSystem.Update();
                yield return null;
                InputSystem.QueueStateEvent(chartMouse,state.WithButton(MouseButton.Left,false));
                InputSystem.Update();
                yield return null;
            }
            // Opening the chart remembers the destination but leaves its card closed.
            var tag=e.Map.WorldLabel(e.Route.TargetWorld);
            yield return ClickChart(tag.width>0?tag.center:e.Map.WorldPixel(e.Route.TargetWorld));
            yield return ClickChart(e.Map.JumpButton.center);
            Check(e.Map.Open && e.Route.Assisting && !e.Route.Active,
                "system map keeps alignment engaged while it owns the pointer");
            yield return Tap(Key.Escape);
            Check(e.Map.Open && e.Route.Assisting,"dismissing the world card keeps warp guidance");
            yield return Tap(Key.Escape);
            Check(!e.Map.Open && e.Route.Assisting,"closing chart keeps warp guidance");
            yield return Tap(Key.J);
            Check(!e.Route.Assisting && !e.Route.Active,"J cancels chart guidance");
            InputSystem.RemoveDevice(chartMouse);

            var exhaust=e.weather.exhaust;
            float idleGlow=exhaust.ChamberDrive;
            // Offset in the sightline's frame. World yaw leaves a target
            // directly above the ship aligned with the nose.
            e.StopTurn(Quaternion.LookRotation(e.Route.Target)*Quaternion.Euler(0,25,0));
            yield return Tap(Key.J);
            Check(e.Route.Assisting && !e.Route.Aligned && !e.Route.Active,"J acquires a target off the nose");
            yield return Until("J aligns and begins warp",()=>e.Route.Active,12);
            yield return Until("outbound crossing reaches deep space",()=>e.Route.Progress>.10f,16);
            var tunnel=e.weather.GetComponent<WarpField>();
            Check(tunnel && tunnel.Intensity>.25f && Mathf.Abs(tunnel.Axis.magnitude-1)<.01f,
                "powered warp produces a directional field");
            var dropPoint=e.Route.BarycentricPosition;
            double dropEpoch=e.Path.Epoch, dropSpeed=e.Path.Speed;
            var lane=e.Path.PlanetFrame(e.Route.Course);
            yield return Tap(Key.J);
            // Allow only ordinary coasting during the key press and release.
            double coast=(e.Path.Epoch-dropEpoch)*(Unity.Mathematics.math.length(e.Path.BarycentricVelocity)+10);
            double dropDrift=Unity.Mathematics.math.distance(dropPoint,e.Path.BarycentricPosition);
            Check(!e.Route.Active && !e.Route.Assisting && e.Route.InTransitSpace && e.InOrbit && e.Warp==1 &&
                e.EngineOn && Math.Abs(e.Path.Speed-dropSpeed)<1 && dropDrift<=coast+.1 &&
                Vector3.Dot(lane,e.Path.PlanetFrame(e.Rotation*Vector3.forward))>.999f,
                $"J drops into free flight on course at {e.Path.Speed:F1} m/s, drift {dropDrift:F2} m for {coast:F2} m of coasting");
            Check(tunnel.Intensity==0 && tunnel.Axis==Vector3.zero &&
                e.Route.CanSelect(0) && e.Route.CanSelect(1) && e.Route.DestinationSet && e.Route.TargetWorld==1,
                "dropping warp clears the field, retaining Ochre and allowing either endpoint");
            yield return new WaitForSeconds(.85f);
            Check(Routed(audio.warpEnd) && !Routed(audio.warpLoop,true),
                "manual disengagement plays the exit cue and fades the warp loop");

            e.StopTurn(Quaternion.LookRotation(e.Route.Target)*Quaternion.Euler(0,18,0));
            yield return null;
            yield return Tap(Key.J);
            Check(e.Route.Assisting && !e.Route.Active,"J starts a new alignment from interplanetary space");
            yield return Until("J re-engages outbound warp",()=>e.Route.Active,12);
            yield return new WaitForSeconds(1);
            Check(e.Route.Active && e.Route.Progress>0 && tunnel.Intensity>.25f &&
                Vector3.Dot(lane,e.Path.PlanetFrame(e.Route.Course))>.99f,
                "re-engaged warp makes forward progress toward Ochre");
            float dialled=e.Limiter;
            yield return Tap(Key.I);
            yield return Tap(Key.C);
            yield return Tap(Key.T);
            Check(e.Route.Active && e.EngineOn && e.Limiter==dialled && !e.Cruising && e.Warp==1,"warp locks cutoff, time acceleration and descent");
            // The loop waits for the scheduled entry cue to start on the audio clock.
            for(float until=Time.realtimeSinceStartup+2; !Routed(audio.warpLoop,true) && Time.realtimeSinceStartup<until;)
                yield return null;
            Check(Routed(audio.warpStart) && Routed(audio.warpLoop,true),"warp entry and sustained drive have independent voices");
            yield return new WaitForSeconds(.55f);
            Check(exhaust.ChamberDrive>idleGlow+.08f && Shader.GetGlobalVector("_Exhaust").w>idleGlow+.08f &&
                !e.avionics.WorldSurvey && Nav(-.018f,.123f)==null && Nav(.064f,.123f)==null && !e.Fauna.Detector.Operating,
                "warp brightens the engine chambers and locks both survey tabs");
            yield return Tap(Key.F);
            yield return Until("warp to Ochre",()=>!e.Route.Active,70);
            Check(OceanWorld.World==1 && e.InOrbit && e.Path.World==1 && e.Path.OrbitSafe &&
                Mathf.Abs(e.Altitude-ProximityFlight.OrbitHeight)<10 && e.Seat==Expedition.Station.Walking,
                "warp reaches stable orbit around Ochre with the pilot away from the controls");
            Check(!e.Route.DestinationSet && e.Route.TargetWorld==1 && e.Route.Origin=="OCHRE",
                "arrival makes Ochre the world on the screen and chooses no way back");
            Station(e,Expedition.Station.Helm);
            yield return Tap(Key.I);
            yield return new WaitForSeconds(2.25f);
            Check(Routed(audio.warpEnd) && !Routed(audio.warpLoop,true),"warp arrival cuts the sustained loop and triggers arrival cue");
            double Energy() => .5*e.Path.Speed*e.Path.Speed-BinarySystem.Mu(1)/(OceanWorld.RadiusOf(1)+e.Path.Altitude);
            double energy=Energy();
            double phase=e.SurfaceAngle;
            double epoch=e.Path.Epoch;
            var startPosition=e.Path.RelativePosition;
            var startTide=BinarySystem.Tide(1,startPosition,epoch);
            yield return Tap(Key.T);
            Check(e.Warp==30,"safe coasting orbit accepts time acceleration");
            yield return new WaitForSeconds(.85f);
            yield return Tap(Key.T);
            Check(e.Warp==1 && !e.EngineOn && e.Path.Epoch-epoch is >.5 and <6 && Math.Abs(e.SurfaceAngle-phase)>.01,
                $"a fast coast carries the ship round {e.SurfaceAngle-phase:F4} rad in {e.Path.Epoch-epoch:F3} world seconds, warp {e.Warp}, engine on {e.EngineOn}");
            // Over this short arc, integrate the other bodies' pull relative to Ochre along the ship's displacement.
            var endTide=BinarySystem.Tide(1,e.Path.RelativePosition,e.Path.Epoch);
            double tidalWork=Unity.Mathematics.math.dot((startTide+endTide)*.5,e.Path.RelativePosition-startPosition);
            double deltaEnergy=Energy()-energy;
            Check(Math.Abs(deltaEnergy-tidalWork)<.1,
                $"fast coast energy change {deltaEnergy:F3} J/kg matches tidal work {tidalWork:F3} J/kg");
            yield return Tap(Key.I);
            yield return new WaitForSeconds(DriveResponse.StartSeconds+.2f);

            // Isolate these two entries from the score history of earlier fixtures.
            var director=typeof(VesselAudio).GetField("director",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            (director.GetValue(audio) as MusicDirector)?.Stop();
            director.SetValue(audio,null);
            var entry=Resources.Load<AudioClip>("Flight/Entry");
            Check(entry,"entry cue loaded from Resources/Flight/Entry");
            Check(e.Settings.volume>0 && e.Settings.music>0,
                $"entry cue levels: master {e.Settings.volume:F2}, music {e.Settings.music:F2}");
            yield return null;

            IEnumerator Entry(bool first)
            {
                var heat=e.weather.GetComponent<EntryHeat>();
                place(new Orbit(-400/OceanWorld.Radius));
                e.StopTurn(Quaternion.Euler(90,0,0));
                e.SetLimiter(1);
                Press(Key.W);
                float glow=0,flux=0;
                bool scored=false;
                bool Descended()
                {
                    // A one-shot can finish before braking ends on a busy Studio.
                    if(!e.InOrbit) scored|=Routed(entry);
                    glow=Mathf.Max(glow,heat.Glow);
                    flux=Mathf.Max(flux,heat.Flux);
                    return !e.InOrbit && e.Local.Clearance<12000;
                }
                yield return Until("powered descent into "+e.Route.Origin,Descended,100);
                Press();
                Check(flux>.1f && glow>.1f && heat.Wear>0,
                    $"entry peak flux {flux:P0}, glow {glow:P0}, lasting heat shield wear {heat.Wear:P0}");
                yield return Tap(Key.H);
                yield return Until("arrest descent",()=>e.PilotSpeed<1,25);
                Check(e.Holding && e.Local.Clearance>150 && heat.Flux==0 && heat.Glow<glow && heat.Wear>0,
                    $"shield cools with {e.Local.Clearance:F1} m to spare and {heat.Wear:P0} wear");
                Check(scored==first,
                    first?"entry has its own cue":"the return respects the entry cue cooldown");
                yield return Tap(Key.H);
            }
            Check(EntryHeat.Heating(4000,0)==0 && EntryHeat.Heating(500,1)==0 &&
                EntryHeat.Heating(4000,.02f)>.5f,"entry heating requires speed and air");
            yield return Entry(true);

            // Start opposite Vesper so the route must clear Ochre's limb.
            radial=-Unity.Mathematics.math.normalize(BinarySystem.Separation(1,0,BinarySystem.Time));
            place(new Orbit(Math.Atan2(radial.z,radial.y),Math.Asin(radial.x),1));
            e.StopTurn(Quaternion.identity);
            e.Map.SetCourse(e,0);
            yield return null;
            Check(!e.Route.Clear && e.Route.CanWait && e.Route.WaitSeconds>0,
                $"far side departure blocked for {e.Route.WaitSeconds:F0} s");
            var mouse=InputSystem.AddDevice<Mouse>();
            Press(Key.LeftAlt);
            yield return null;
            Check(e.pointer.Free && e.pointer.DiscRadius==0 && e.pointer.DestinationTag.width>0 &&
                e.eyes.pixelRect.Contains(e.pointer.DestinationTag.center),"blocked world has an onscreen route cue");
            yield return AimPointer(e,mouse,e.pointer.DestinationTag.center);
            yield return PressMouse(mouse);
            Check(e.pointer.Selected && !e.Route.Assisting && !e.Route.Active && e.pointer.WarpButton.width>0,
                "selecting the blocked course offers a wait without starting it");
            yield return AimPointer(e,mouse,e.pointer.WarpButton.center);
            yield return PressMouse(mouse);
            Press();
            yield return null;
            InputSystem.RemoveDevice(mouse);
            Check(!e.pointer.Free && e.Route.Assisting && e.Route.Waiting && e.Warp==30 && !e.Route.Active,
                "confirmed occluded route waits at accelerated orbital time");
            yield return Tap(Key.J);
            Check(!e.Route.Assisting && !e.Route.Active && e.Warp==1,"cancelling assisted departure restores real time");
            yield return Tap(Key.J);
            Check(e.Route.Waiting && e.Warp==30,"J resumes the orbital wait");
            yield return Until("automatic return departure after clearing horizon",()=>e.Route.Active,350);
            yield return Until("warp back to Vesper",()=>!e.Route.Active,70);
            Check(OceanWorld.World==0 && e.InOrbit && e.Path.OrbitSafe,"returned to Vesper");
            yield return Entry(false);
        }

        static IEnumerator CheckNoWorlds(Expedition e)
        {
            var pose=e.Rotation;
            var mouse=InputSystem.AddDevice<Mouse>();
            Press(Key.LeftAlt);
            yield return null;
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                if(world==OceanWorld.World) continue;
                var sky=new Orbit(e.SurfaceAngle,e.Latitude,OceanWorld.World);
                var apart=BinarySystem.Separation(OceanWorld.World,world,BinarySystem.Time);
                var way=sky.Local(new Vector3((float)apart.x,(float)apart.y,(float)apart.z)).normalized;
                e.StopTurn(Quaternion.LookRotation(way));
                yield return null;
                yield return AimPointer(e,mouse,OnGlass(e,way));
                Check(!e.InOrbit && e.pointer.Seen==0 && e.pointer.Pointed<0 && e.pointer.PointedTag.width==0 &&
                    e.pointer.DestinationTag.width==0,$"in the air {OceanWorld.Name(world)} is only sky");
            }
            Press();
            InputSystem.RemoveDevice(mouse);
            e.StopTurn(pose);
            yield return null;
        }

        static IEnumerator CheckLifePanel(Expedition e)
        {
            var screen=e.avionics.transform.Find("MFD 2");
            var habitatEye=e.eyes.transform.position;
            string HabitatAt(float x,float y) =>
                e.avionics.PointAt(habitatEye,(screen.TransformPoint(x,y,0)-habitatEye).normalized,true,false);
            var priorHabitat=e.systems.IsOn("Cabin");
            HabitatAt(-.023f,.123f);
            Check(e.avionics.LifeSupport,"habitat opens compartment air and tank gauges");
            yield return new WaitForSeconds(.25f);
            var habitatVertices=screen.GetComponent<MeshFilter>().sharedMesh.vertices;
            Check(habitatVertices.Length>100 && Array.TrueForAll(habitatVertices,
                p=>Mathf.Abs(p.x)<.26f && Mathf.Abs(p.y)<.16f && Mathf.Abs(p.z)<.001f),
                "air and tank gauges stay inside the habitat screen");
            HabitatAt(-.115f,.010f);
            HabitatAt(.124f,-.084f);
            Check(e.systems.IsOn("Cabin")==priorHabitat && e.avionics.LifeSupport,
                "readouts and unavailable service do not switch hidden circuits");
            HabitatAt(-.023f,.123f);
            Check(!e.avionics.LifeSupport,"habitat returns to circuit controls");
        }

        static IEnumerator CheckParkedGear(Expedition e)
        {
            var parkedGear=e.damage.skin.GetComponent<LandingGear>();
            foreach(bool down in new[]{false,true})
            {
                yield return Tap(Key.L);
                float deadline=Time.time+8;
                while(parkedGear.Moving && Time.time<deadline) yield return null;
                Check(e.GearDown==down && parkedGear.Extension==(down?1:0),
                    $"parked {e.Hull.Name} {(down?"extends":"folds")} its legs, gear down={e.GearDown}, extension={parkedGear.Extension:F3}");
            }
        }

        static void AtLandingSite(Expedition e,float clearance)
        {
            var site=LandingSite.Current;
            e.Local.ManualEntry(site.Latitude,site.Longitude,site.Deck+clearance,Vector3.zero);
        }

        static uint SessionSeed => uint.TryParse(Environment.GetEnvironmentVariable("HELIOPAUSE_SITE_SEED"),
            out uint supplied)?supplied:1;

        static void CheckGeneratedStart(Expedition e)
        {
            var site=LandingSite.Current;
            uint seed=SessionSeed;
            bool Same(LandingSite a)=>a.East==site.East && a.North==site.North && a.Deck==site.Deck;
            Check(site.Valid && Math.Abs(e.Local.Latitude-site.Latitude)*OceanWorld.Radius<.01 &&
                Math.Abs(e.Local.Longitude-site.Longitude)*OceanWorld.Radius<.01 &&
                Mathf.Abs(e.Local.Position.y-site.Deck)<.1f && Quaternion.Angle(e.Rotation,site.Pose)<1 &&
                OceanWorld.TryFloor(site.East,site.North,out float floor) && Mathf.Abs(floor-OceanWorld.Height(site.East,site.North))<.001f &&
                floor>0 && !e.Afloat && !e.Hovering && e.GearDown,
                $"session {seed} starts on streamed terrain at {site.East:F0}, {site.North:F0}, deck {site.Deck:F2} m");
            var other=LandingSite.Find(seed^3u);
            var replay=LandingSite.Find(seed);
            Check(!Same(other) && Same(replay),"different sessions survey different sites and the same seed repeats its clearing");
        }

        // The owner tests by this list, so no build leaves without its own short entry.
        static void CheckChangeList()
        {
            var builds=WhatsNew.Read(WhatsNew.Source);
            Check(builds.Count>0 && builds[0].build==Instruments.BuildNumber && builds[0].lines.Count is >0 and <=24 &&
                builds[0].lines.TrueForAll(line=>line.Length<=70),
                $"the change list starts with build {Instruments.BuildNumber} and stays short");
        }

        static void CheckShotHistory()
        {
            CheckShotCosts();
            var history=new Snapshots.History();
            Check(history.Before(10).Length==0 && history.Advance(10,80,false,true) &&
                history.Latest.Frames==0 && history.Latest.Seconds==0,"first picture sample anchors the clock");
            for(int i=1;i<=30;i++) history.Advance(10+i/60.0,1000f/60,true,false);
            var steady=history.Latest;
            Check(history.Before(10.5).Length==2 && steady.Frames==30 && steady.Seconds==.5f && steady.Milliseconds<17 &&
                !steady.Unfocused && !steady.Paused,"steady 60 fps excludes startup");
            history.Advance(10.6,100,false,false);
            history.Advance(10.8,200,true,false);
            history.Advance(11.125,325,true,false);
            var burst=history.Latest;
            Check(burst.Frames==3 && burst.Seconds==.625f && burst.Milliseconds==325 &&
                burst.Unfocused && !burst.Paused,"slow frames include overshoot and earlier focus loss");
            history.Advance(11.375,250,true,true);
            history.Advance(11.625,250,true,false);
            Check(history.Latest.Paused && !history.Latest.Unfocused,"resuming retains the pause marker");
            for(int i=1;i<=20;i++) history.Advance(11.625+i*.025,25,true,false);
            var slow=history.Latest;
            history.Advance(12.15,25,true,false);
            for(int i=1;i<=28;i++) history.Advance(12.15+i*.475/28,475f/28,true,false);
            Check(slow.Frames==20 && history.Latest.Frames==29 && slow.Seconds==history.Latest.Seconds &&
                slow.Milliseconds==history.Latest.Milliseconds && !slow.Paused && !slow.Unfocused,
                "frame counts distinguish 40 from 58 fps with the same 25 ms peak");
            for(int i=1;i<=61;i++) history.Advance(12.625+i*.5,500,true,false);
            var way=history.Before(43.25);
            Check(way.Length==60 && way[0].Ago==.125f && way[59].Ago==29.625f &&
                !way[59].Paused && !way[59].Unfocused && history.Before(43.5)[0].Ago==.375f,
                "pictures keep the newest thirty seconds without changing the track");
        }

        // A new ship or world has to be named in the file as well, or reports leave it out.
        static void CheckShotReport()
        {
            var schema=ShotReport.Schema();
            var fields=(Newtonsoft.Json.Linq.JObject)schema["properties"];
            bool Known(string field,string name) => ShotReport.Fits(name,(Newtonsoft.Json.Linq.JObject)fields[field],schema);
            bool all=true;
            foreach(var ship in ShipType.All) all&=Known("Ship",ship.Name);
            foreach(var seat in Enum.GetNames(typeof(Expedition.Station))) all&=Known("Seat",seat);
            for(int i=0;i<OceanWorld.WorldCount;i++) all&=Known("World",OceanWorld.Name(i));
            Check(all && !Known("Ship","Nobody"),"ShotReport.json names every ship, seat and world");
        }

        static void CheckShotCosts()
        {
            var costs=new Snapshots.Costs();
            var batch=new FrameTiming[2];
            costs.Add(batch,2,0);
            Check(costs.Before(1).Length==0,"missing native timings leave no invented frames");
            for(ulong i=2;i<=302;i+=2)
            {
                batch[0]=new FrameTiming { frameStartTimestamp=i, cpuFrameTime=i, cpuMainThreadFrameTime=9,
                    cpuRenderThreadFrameTime=7, gpuFrameTime=6, cpuMainThreadPresentWaitTime=3 };
                batch[1]=new FrameTiming { frameStartTimestamp=i-1, cpuFrameTime=i-1 };
                if(i%4==0) (batch[0],batch[1])=(batch[1],batch[0]);
                int newest=costs.Add(batch,2,i);
                if(batch[newest].frameStartTimestamp!=i) Check(false,"render scale needs the latest native frame");
                costs.Add(batch,2,i+.25);
            }
            var frames=costs.Before(303);
            Check(frames.Length==300 && frames[0].FrameMs==302 && frames[1].FrameMs==301 &&
                frames[299].FrameMs==3 && frames[0].ObservedAgo==1 && costs.Before(304)[0].ObservedAgo==2,
                "shots keep 300 distinct completed frames newest first across overlap and wrap");
            Check(frames[0].MainMs==9 && frames[0].RenderMs==7 && frames[0].GpuMs==6 &&
                frames[0].PresentWaitMs==3,"shots separate main, render, GPU and present wait");

            var governor=new RenderScale.Governor { Floor=.88f };
            costs=new Snapshots.Costs();
            int polls=0, changes=0;
            void Poll(ulong stamp,double ms=33,double gpu=24,float dt=1f/60,bool active=true,int count=2)
            {
                batch[0]=new FrameTiming { frameStartTimestamp=stamp, cpuFrameTime=ms, gpuFrameTime=gpu,
                    cpuMainThreadFrameTime=5, cpuRenderThreadFrameTime=2 };
                batch[1]=stamp==0 ? batch[0] : new FrameTiming { frameStartTimestamp=stamp-1, cpuFrameTime=16 };
                polls++;
                if(count==2 && polls%2==0) (batch[0],batch[1])=(batch[1],batch[0]);
                if(governor.Poll(dt,1000f/60,active,batch,count,costs,polls)) changes++;
            }

            for(int i=0;i<48;i++) Poll(2,dt:1f/30);
            Check(changes==0 && costs.Before(48).Length==2,"one late frame repeated 48 times votes once");
            for(ulong i=3;i<=13;i++) { Poll(i); Poll(i-1); Poll(0,count:0); }
            for(ulong i=14;i<=49;i++) Poll(i,16,dt:1f/30);
            Check(changes==0 && costs.Before(polls).Length==49,
                "12 late frames hold native across stale batches, reversed overlap and empty polls");
            for(ulong i=50;i<=96;i++) Poll(i,i<63 ? 33 : 16);
            Check(changes==0,"measured GPU misses wait for a complete window");
            Poll(97,16);
            Check(changes==1 && governor.Scale==.88f,"13 of 48 delayed misses use their own frame intervals");
            for(ulong i=98;i<=145;i++) Poll(i);
            Check(changes==1 && governor.Scale==.88f,"fresh pressure respects the chosen floor");
            for(ulong i=146;i<530;i++) Poll(i,16,8);
            Check(changes==2 && governor.Scale==1,"fresh quiet windows recover native size");

            governor.Reset(.7f);
            for(ulong i=530;i<542;i++) Poll(i,gpu:0);
            Poll(542,gpu:23,active:false);
            Poll(542,gpu:0);
            for(ulong i=543;i<555;i++) Poll(i,gpu:0);
            Check(governor.Scale==1 && costs.Before(polls)[12].GpuMs==23,
                "focus loss clears votes and the inactive result stays in shot history only");
            Poll(0,dt:.3f,count:0);
            for(ulong i=555;i<567;i++) Poll(i,gpu:0);
            Poll(567,300,0);
            for(int i=0;i<12;i++) Poll(0,0,0,1f/30);
            Check(governor.Scale==1,"both live and delayed hitches clear the partial window");
            Poll(0,0,0,1f/30);
            Check(governor.Scale==.88f,"unstamped polls without GPU or frame time still infer 13 misses");
        }

        static void CheckShotNumbers()
        {
            Check(Snapshots.Fits(3840,2160) && Snapshots.Fits(5120,2880) && Snapshots.Fits(7680,2160) && Snapshots.Fits(4096,4096),
                "a report takes pictures up to its limit");
            Check(!Snapshots.Fits(7680,4320) && !Snapshots.Fits(8193,100) && !Snapshots.Fits(100,8193) && !Snapshots.Fits(4097,4096) && !Snapshots.Fits(0,100),
                "a report refuses pictures above its limit");
            string folder=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"HeliopauseShots."+Guid.NewGuid());
            int empty=Snapshots.Next(folder);
            System.IO.Directory.CreateDirectory(folder);
            try
            {
                foreach(var name in new[]{"0002.png","0011.json","notes.txt","-40.png"})
                    System.IO.File.WriteAllText(System.IO.Path.Combine(folder,name),"");
                Check(empty==1 && Snapshots.Next(folder)==12,"pictures count on from the highest number and ignore other files");
            }
            finally { System.IO.Directory.Delete(folder,true); }
        }

        static IEnumerator CheckTitle(Expedition e)
        {
            var start=e.eyes.transform.position;
            var battery=e.PowerPercent;
            var position=e.Local.Position;
            e.OpenTitle();
            Check(!e.weather.DebugPanel.Available(e) && !e.CanTestShip,"test flights are unavailable at the title");
            var air=e.weather.Airflow;
            Check(air.Rain<.01f && air.Coverage<.5f && e.Sun.Flux>0,
                $"A calm hour opens in sunlight with {air.Coverage:P0} cloud and {air.Rain:P0} rain");
            e.StageWeather(true);
            Check(air.Rain>.3f && air.Coverage>.5f,
                $"A storm shows {air.Coverage:P0} cloud and {air.Rain:P0} rain");
            Check(e.AtTitle && e.Paused && AudioListener.pause && Time.timeScale==0 &&
                (!TitleView.Current || !e.eyes.enabled) && Vector3.Distance(start,e.eyes.transform.position)<.15f,
                "the title pauses flight and power, and never draws the landing site");
            yield return Tap(Key.Escape);
            Check(e.AtTitle && e.TitleSettings,"Escape opens settings while the title stays active");
            yield return Tap(Key.Enter);
            Check(e.AtTitle && e.TitleSettings,"Enter in settings cannot launch a session");
            yield return Tap(Key.Escape);
            Check(e.AtTitle && !e.TitleSettings && e.PowerPercent==battery && e.Local.Position==position,
                "dismissing title settings leaves ship position and reserve untouched");
            // Stage the overwrite prompt without creating or reading a player's save.
            typeof(Instruments).GetField("confirmNew",System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).SetValue(e.GetComponent<Instruments>(),true);
            Press(Key.LeftShift,Key.Escape);
            yield return null;
            Press();
            yield return null;
            Check(e.AtTitle && e.TitleSettings && e.Paused,"Shift Escape opens settings over the save replacement prompt");
            yield return Tap(Key.Escape);
            Check(e.AtTitle && !e.TitleSettings && e.Paused && air.Rain>.3f &&
                e.PowerPercent==battery && e.Local.Position==position,
                "one Escape returns to the title without a stale replacement prompt");
            // The rest of the flight checks use the full belt and this forecast.
            e.RequestNew();
            Check(e.Boarding && e.AtTitle && e.Paused,"free flight begins the landing survey while flight is paused");
            // After a change to a large shader the first frame waits minutes for its compiler.
            double entryDeadline=Time.realtimeSinceStartupAsDouble+900;
            while(e.Boarding && Time.realtimeSinceStartupAsDouble<entryDeadline) yield return null;
            Check(!e.Boarding && !e.AtTitle && !e.Paused && !AudioListener.pause && Time.timeScale==1 &&
                air.Rain>.3f && e.eyes.enabled && e.Seat==Expedition.Station.Walking &&
                e.suit.gameObject.activeSelf && Vector3.Distance(start,e.eyes.transform.position)<.15f,
                "free flight starts a playable session at the cabin camera"+(e.Boarding?", waits for "+e.Waiting:""));
        }

        // Replay a GPU whose cost follows the pixels, at 60 frames a second.
        static void CheckRenderScale()
        {
            (float scale,int changes) Hold(float native,float seconds,ref RenderScale.Governor governor)
            {
                const float budget=1f/60;
                int changes=0;
                for(float t=0;t<seconds;)
                {
                    float gpu=native*governor.Scale*governor.Scale/1000, frame=Mathf.Ceil(gpu/budget)*budget;
                    if(governor.Tick(frame,frame>1.2f*budget)) changes++;
                    t+=frame;
                }
                return (governor.Scale,changes);
            }
            var light=new RenderScale.Governor();
            Check(Hold(15,120,ref light)==(1,0),"a scene inside its budget is never rescaled");
            var heavy=new RenderScale.Governor();
            var (settled,tries)=Hold(20,300,ref heavy);
            Check(settled*settled*20<16.6f && tries is >1 and <24,
                $"a 20 ms scene is held at {settled:P0} and tries native resolution less often, {tries} changes in five minutes");
            var after=Hold(14,90,ref heavy);
            Check(after.scale==1,"native resolution returns once the load is gone");
            var recovery=new RenderScale.Governor();
            for(int i=0;i<3*48;i++) recovery.Tick(1f/30,true);
            Check(recovery.Scale==.7f,"sustained overload reaches the smallest picture");
            for(int i=0;i<24*48;i++) recovery.Tick(1f/60,i%24==0);
            Check(recovery.Scale==1,"two isolated misses per window still allow recovery to full size");
            var spike=new RenderScale.Governor();
            int moves=0;
            for(int i=0;i<3600;i++) if(spike.Tick(1f/60,i%20==0)) moves++;
            Check(moves==0,"scattered late frames do not change the resolution");

            const float ms=1000f/60;
            var sync=new RenderScale.Governor{Floor=.7f};
            var timing=new FrameTiming{cpuMainThreadFrameTime=5,cpuRenderThreadFrameTime=2};
            for(int i=0;i<48;i++)
            {
                sync.Tick(1f/30,ms,new FrameTiming{cpuMainThreadFrameTime=12});
                sync.Tick(1f/30,ms,new FrameTiming{cpuRenderThreadFrameTime=12});
            }
            Check(sync.Scale==1,"busy CPU threads prevent a drop without GPU timing");
            for(int i=0;i<12;i++) sync.Tick(1f/30,ms,timing);
            sync.Tick(.383f,ms,timing);
            sync.Tick(1f/30,ms,timing);
            Check(sync.Scale==1,"a loading hitch clears the partial window");
            for(int i=0;i<46;i++) sync.Tick(1f/24,ms,timing);
            Check(sync.Scale==.7f,"missed display beats without GPU timing reach the floor within two seconds");
            for(int i=0;i<600;i++) sync.Tick(1f/60,ms,timing);
            Check(sync.Scale==.7f,"ten quiet seconds without GPU timing do not trigger a probe");
            for(int i=0;i<1800;i++) sync.Tick(1f/60,ms,timing);
            Check(sync.Scale==1,"sustained recovery without GPU timing returns to native resolution");
        }

        // Fog, ribs and hands read one breath. Step it outside the game clock.
        static void CheckBreath(Expedition e)
        {
            const System.Reflection.BindingFlags hidden=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var type=typeof(Expedition).Assembly.GetType("Heliopause.Respiration");
            var step=type.GetMethod("Step",hidden);
            float Read(object lungs,string name)=>(float)type.GetProperty(name,hidden).GetValue(lungs);
            (int breaths,float fog) Breathe(object lungs,float seconds,float work,float chill)
            {
                const float dt=1/60f;
                int breaths=0;
                float fog=0,last=Read(lungs,"Volume");
                bool rising=false;
                for(float t=0;t<seconds;t+=dt)
                {
                    step.Invoke(lungs,new object[]{dt,work,chill,1f});
                    float volume=Read(lungs,"Volume");
                    if(rising && volume<last) breaths++;
                    rising=volume>last;
                    last=volume;
                    fog=Mathf.Max(fog,Read(lungs,"Bloom"));
                }
                return (breaths,fog);
            }
            var rest=Activator.CreateInstance(type);
            var calm=Breathe(rest,60,0,.42f);
            Check(calm.breaths==13 && calm.fog<.01f,
                $"resting breath leaves the glass clear, {calm.breaths} breaths a minute, peak {calm.fog:F2}");
            var dash=Activator.CreateInstance(type);
            Check(Breathe(dash,5,1,1).fog<.05f,"a five second dash leaves the glass clear");
            // Visor holds a loaded walk or a storm to this much work.
            float easy=(float)type.GetField("Easy",hidden|System.Reflection.BindingFlags.Static).GetRawConstantValue();
            Check(Breathe(Activator.CreateInstance(type),180,easy,1).fog<.01f,"no walk fogs the glass, whatever the load or the weather");
            var sprint=Activator.CreateInstance(type);
            var hard=Breathe(sprint,30,1,1);
            Check(hard.breaths>13 && hard.fog>.85f && Read(sprint,"Film")>.5f && Read(sprint,"Effort")>.85f,
                $"a cold sprint fogs it heavily, {hard.breaths} breaths in 30 s, peak {hard.fog:F2}");
            Breathe(sprint,25,0,0);
            Check(Read(sprint,"Bloom")<.01f && Read(sprint,"Effort") is >.3f and <.6f,
                "fresh fog clears while exertion is still fading");
            var startle=type.GetMethod("Startle",hidden);
            var breach=Activator.CreateInstance(type);
            startle.Invoke(breach,new object[]{float.NaN});
            Check(Read(breach,"Bloom")==0,"an unreadable pressure does not fog the glass");
            startle.Invoke(breach,new object[]{1f});
            Check(Read(breach,"Bloom")>.7f && Read(breach,"Film")>.5f,"losing cabin pressure fogs the glass at once");
            Breathe(breach,90,0,.6f);
            Check(Read(breach,"Bloom")<.02f && Read(breach,"Film")<.05f && Read(breach,"Shock")<.01f,
                "the fan clears the glass once the pressure settles");
            var feel=type.GetMethod("Feel",hidden);
            // Seconds in still air, then a change to what the wearer breathes.
            object Wear(float from,float to,float outside,bool holed,float seconds=3)
            {
                object lungs=Activator.CreateInstance(type);
                for(int i=0;i<60;i++) feel.Invoke(lungs,new object[]{1/60f,from,outside,false,false});
                for(float t=0;t<seconds;t+=1/60f)
                {
                    feel.Invoke(lungs,new object[]{1/60f,Mathf.MoveTowards(from,to,t*90),outside,true,holed});
                    step.Invoke(lungs,new object[]{1/60f,0f,.6f,1f});
                }
                return lungs;
            }
            Check(Read(Wear(101.3f,94,94,false),"Shock")==0 && Read(Wear(101.3f,94,94,false),"Bloom")<.01f,
                "a hatch opened to sea level air leaves the glass clear");
            Check(Read(Wear(101.3f,101.3f,0,false),"Shock")==0,"spent air in a sealed cabin is not a decompression");
            Check(Read(Wear(101.3f,68,68,false),"Shock") is >.1f and <.4f,"thin air outside fogs it in part");
            Check(Read(Wear(101.3f,0,0,false),"Shock")>.8f,"a hatch opened to vacuum fogs it completely");
            var hole=Wear(101.3f,0,0,true,60);
            Check(Read(hole,"Shock")==1,"breath stays close for as long as the cabin is open to vacuum");
            feel.Invoke(hole,new object[]{1/60f,0f,0f,true,false});
            Breathe(hole,60,0,.6f);
            Check(Read(hole,"Shock")<.05f,"patching the hole lets the breath settle");
            var loaded=Activator.CreateInstance(type);
            feel.Invoke(loaded,new object[]{1/60f,0f,0f,true,true});
            Check(Read(loaded,"Shock")==0,"a journey saved on suit air opens with clear glass");
            foreach(float dt in new[]{0f,float.NaN,1f,100f}) step.Invoke(sprint,new object[]{dt,float.PositiveInfinity,1f,1f});
            Check(Read(sprint,"Volume") is >=0 and <=1 && Read(sprint,"Bloom") is >=0 and <=1 && Read(sprint,"Film") is >=0 and <=1,
                "stalled frames keep the breath in range");
            var visor=typeof(Expedition).GetProperty("Visor",hidden).GetValue(e);
            Check(!e.OnSuit && (float)visor.GetType().GetProperty("Worn",hidden).GetValue(visor)==0,
                "breathable cabin air leaves the helmet glass clear");
        }

        // The mirrored dome keeps the exported mount and its ring, and nobody
        // pays for a reflection that is not on screen.
        static void CheckHelmet(Expedition e)
        {
            const System.Reflection.BindingFlags hidden=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var dome=e.suit.Find("SuitHelmet").GetComponent<MeshRenderer>();
            var ring=dome.transform.Find("NeckRing").GetComponent<MeshRenderer>();
            long triangles=0;
            foreach(var part in new[]{dome,ring})
            {
                var mesh=part.GetComponent<MeshFilter>().sharedMesh;
                for(int i=0;i<mesh.subMeshCount;i++) triangles+=mesh.GetIndexCount(i)/3;
            }
            // The open visor exposes the neck seal added in BubbleHelmet.Machine.
            const int neckSeal=48*14*2;
            Check(triangles is >8000 and <(25000+neckSeal),$"dome and neck ring stay in budget at {triangles} triangles");
            Check(dome.sharedMaterials.Length==1 && dome.sharedMaterial.shader.name=="Heliopause/Bubble" &&
                Array.Exists(ring.sharedMaterials,m=>m.name=="Orange") && Array.TrueForAll(ring.sharedMaterials,m=>m),
                "the dome is one sheet of glass and the crew colour is on the ring");
            Check(ring.enabled && dome.shadowCastingMode==ShadowCastingMode.ShadowsOnly && ring.shadowCastingMode==ShadowCastingMode.ShadowsOnly,
                "the wearer sees neither the dome nor its ring, and both still cast a shadow");
            var mirror=e.GetComponent("HelmetMirror");
            Check(!mirror || (int)mirror.GetType().GetProperty("Drawn",hidden).GetValue(mirror)==0,
                "no reflection is drawn until a helmet is on screen");

            // The dome shows the ground behind the viewer, so its plants must not
            // come and go with the direction the player looks in.
            var flora=e.weather.GetComponent<FloraField>();
            var refresh=typeof(FloraField).GetMethod("Refresh",hidden,null,new[]{typeof(bool),typeof(Camera)},null);
            var lens=new GameObject("Dome check").AddComponent<Camera>();
            lens.enabled=false;
            lens.fieldOfView=90;
            lens.aspect=1;
            lens.transform.position=e.eyes.transform.position;
            var facing=e.eyes.transform.rotation;
            int Shown(float turn)
            {
                e.eyes.transform.rotation=Quaternion.AngleAxis(turn,Vector3.up)*facing;
                refresh.Invoke(flora,new object[]{true,e.eyes});
                return (int)typeof(FloraField).GetMethod("Reflect",hidden).Invoke(flora,new object[]{lens});
            }
            int ahead=Shown(0), left=Shown(-48), behind=Shown(180);
            e.eyes.transform.rotation=facing;
            UnityEngine.Object.Destroy(lens.gameObject);
            Check(ahead>0 && ahead==left && ahead==behind,$"a dome shows the same plants wherever the player looks, {ahead}, {left} and {behind}");
        }

        static void CheckBow(Expedition e)
        {
            var body=e.transform;
            var start=body.position;
            // This whole walk runs in one frame. Hands.Tick samples movement only once per frame.
            var readWalk=(Action<bool>)typeof(Hands).GetMethod("ReadWalk",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
                .CreateDelegate(typeof(Action<bool>),e.Hands);
            foreach(int side in new[]{-1,1})
            {
                bool clear=true;
                foreach(var p in new Vector2[]{new(0,7.57f),new(side*1.51f,7.66f),new(side*1.51f,8.24f),
                    new(side*2.45f,8.32f),new(side*2.45f,9.7f),new(side*1.55f,10.85f),new(side*1.28f,11.33f),
                    new(0,11.33f),new(0,12.30f),new(0,11.33f),new(-side*1.28f,11.33f),new(-side*1.55f,10.85f),
                    new(-side*2.45f,9.7f),new(-side*2.45f,8.32f),new(-side*1.51f,8.24f),new(-side*1.51f,7.66f),
                    new(0,7.57f),new(start.x,start.z)})
                {
                    Vector2 Delta()=>p-new Vector2(body.position.x,body.position.z);
                    float pace=0;
                    for(int i=0;i<240 && (Delta().magnitude>.026f || pace>.05f);i++)
                    {
                        // Legs take a tenth of a second to stop. Let go before the mark.
                        if(Delta().magnitude>.014f+pace*.057f) Press(Key.W); else Press();
                        if(Delta().magnitude>.026f) body.rotation=e.Feet.Facing(Mathf.Atan2(Delta().x,Delta().y)*Mathf.Rad2Deg);
                        var was=body.position;
                        readWalk(true);
                        e.Feet.Walk(e.Hands,1f/60,true);
                        pace=Vector3.ProjectOnPlane(body.position-was,Vector3.up).magnitude*60;
                        clear &= e.Feet.Grounded && !e.Outside && !e.Feet.Crouched;
                    }
                    if(Delta().magnitude>.026f){clear=false;break;}
                }
                Check(clear,$"walk around the console via {side}, reach the bow and return from the opposite aisle at {body.position}");
            }
            Press();
            body.rotation=e.Feet.Facing(0);
        }

        static void CheckReactor(Expedition e)
        {
            Check(e.Power.Reactor is { Enabled:true, Overdrive:false } && !e.Bay.Isolated,
                "Kestrel starts on rated reactor power with the drive connected");
            Physics.SyncTransforms();
            bool Target(float x,float z,bool expected)
            {
                Vector3 eye=new(0,1.6f,z),pad=new(x,1.341f,-9.211f);
                return Physics.Raycast(eye,pad-eye,out var hit,3,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                    && e.Bay.CanUseReactor(hit,out bool boost) && boost==expected && !e.Bay.CanUse(hit);
            }
            Check(Target(.166f,-8.1f,false) && Target(-.166f,-8.1f,true) && !Target(.166f,-7,false),
                "both reactor pads are in reach from the bay and separate from the drive isolator");

            var core=new Reactor();
            var pack=new PowerSupply(core);
            core.ToggleBoost();
            pack.Tick(90,2,true,.045f,0);
            Check(core.Overdrive && core.Heat==0 && core.OutputKW<Reactor.RatedKW,
                "armed overdrive stays cold at idle beyond the full boost budget");
            pack.Tick(20,(Reactor.RatedKW+Reactor.BoostKW)*.5f,false,0,0);
            Check(Mathf.Abs(core.Heat-.25f)<.0001f,"half load uses half the thermal budget per second");
            pack.Tick(16,2,true,0,0);
            Check(core.Overdrive && core.Heat==0,"an armed idle reactor cools between burns");
            core.ToggleBoost();
            pack.Tick(60,2,false,0,0);
            Check(pack.Percent==100 && core.OutputKW==2 && pack.NetKW==0,
                "full pack limits reactor output to the live cabin load");
            core.TogglePower();
            pack.Tick(3600,(float)PowerSupply.CapacityKWh,false,0,0);
            Check(!pack.Live && pack.Draw==0 && !core.ToggleBoost(),"offline core cannot boost a dead bus");
            core.TogglePower();
            pack.Tick(180,0,false,0,0);
            Check(pack.Live && pack.NetKW==-Reactor.RatedKW && pack.Percent>0,"reactor restarts with an empty pack");
            pack.Tick(1,0,true,1,0);
            float drain=pack.NetKW;
            core.ToggleBoost();
            pack.Tick(1,0,true,1,0);
            Check(pack.NetKW>0 && pack.NetKW<drain && core.OutputKW==Reactor.BoostKW,
                "overdrive reduces full-thrust discharge without making flight free");
            float before=pack.Percent;
            double spent=((Reactor.BoostDuration-1)*pack.NetKW+drain)/3600d;
            pack.Tick(Reactor.BoostDuration,0,true,1,0);
            Check(core.Cooling && !core.Overdrive && !core.ToggleBoost() &&
                Math.Abs(pack.Percent-before+spent*100/PowerSupply.CapacityKWh)<.0001,
                "a long frame splits overdrive and rated generation at thermal cutoff");
            core.TogglePower();
            core.TogglePower();
            Check(!core.ToggleBoost(),"power cycling cannot clear the thermal interlock");
            pack.Tick(Reactor.CooldownDuration,0,false,0,0);
            Check(core.Heat==0 && core.ToggleBoost(),"cooldown restores overdrive availability");
        }

        static void CheckRainShelter(RainContact rain,Vector3 fall)
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) return;
            var picture=(RenderTexture)Shader.GetGlobalTexture("_RainShelter");
            var frame=Shader.GetGlobalMatrix("_RainToShelter");
            var read=UnityEngine.Rendering.AsyncGPUReadback.Request(picture);
            read.WaitForCompletion();
            Check(!read.hasError,"rain shelter depth is readable");
            var depths=read.GetData<float>();
            int dry=0,wet=0,wrong=0;
            for(float y=-1.5f;y<5;y+=.65f)
            for(float x=-9;x<=9;x+=.37f)
            for(float z=-12;z<=12;z+=.41f)
            {
                var p=new Vector3(x,y,z);
                var q=frame.MultiplyPoint3x4(p);
                bool sheltered=q.x is >0 and <1 && q.y is >0 and <1 &&
                    q.z>depths[(int)(q.y*picture.height)*picture.width+(int)(q.x*picture.width)]+.0005f;
                if(sheltered) dry++; else wet++;
                if(sheltered!=rain.Trace(p-fall*30,p,out _)) wrong++;
            }
            Check(dry>400 && wet>400 && wrong<.04f*(dry+wet),
                $"streaks end where the skin catches them, {wrong} of {dry+wet} places differ and {dry} are dry");
        }

        static void CheckHatchRain(Expedition e)
        {
            var rain=e.weather.Contact;
            bool wasWet=rain.gameObject.activeSelf;
            rain.gameObject.SetActive(true);
            void Pose(float opening)
            {
                e.steps.Slide(opening);
                rain.SetFlow(Vector3.down,new(-18,-15,0));
                Physics.SyncTransforms();
            }
            bool Hits(float z,out RaycastHit hit) =>
                rain.Trace(new(2.92f,1.55f,z),new(2.49f,1.55f,z),out hit);
            try
            {
                Pose(0);
                Check(Hits(-4.10f,out var pane) && pane.collider is MeshCollider &&
                    Mathf.Abs(pane.point.x-2.6905f)<.001f,$"rain contacts closed lock at {pane.point.x:F5}");
                Pose(.5f);
                Check(!Hits(-3.69f,out _) && Hits(-4.79f,out var leaf) && leaf.collider==pane.collider &&
                    Mathf.Abs(leaf.point.x-pane.point.x)<.001f,
                    "half-open hatch admits rain forward of its moving pressure pane only");
                Pose(1);
                Check(!Hits(-4.10f,out _),"sliding the whole hatch aft uncovers the threshold");
                int entered=rain.IngressCount,deck=rain.DeckHits;
                for(int i=0;i<60;i++) rain.SimulateDrops(1f/60);
                Check(rain.IngressCount>entered && rain.DeckHits>deck,
                    $"open hatch admits {rain.IngressCount-entered} drops with {rain.DeckHits-deck} deck hits");
                Pose(0);
                // Let the last drops already through the seal finish falling.
                for(int i=0;i<78;i++) rain.SimulateDrops(1f/60);
                var settled=(rain.IngressCount,rain.DeckHits,rain.SillDrips);
                for(int i=0;i<45;i++) rain.SimulateDrops(1f/60);
                Check(settled==(rain.IngressCount,rain.DeckHits,rain.SillDrips),
                    "rain ingress, sill drips and deck impacts cease after resealing");
            }
            finally
            {
                Pose(0);
                rain.gameObject.SetActive(wasWet);
            }
        }

        // Film finds the panel gaps, and rolled over the hull drips back onto
        // itself. The sealed rooms behind it must stay dry.
        static void CheckDrips(Expedition e)
        {
            var rain=e.weather.Contact;
            bool wasWet=rain.gameObject.activeSelf;
            rain.gameObject.SetActive(true);
            var catchment=GameObject.Find("Rain catchment").transform;
            var spray=catchment.Find("Spray and runoff").GetComponent<ParticleSystem>();
            var rooms=Array.FindAll(catchment.GetComponentsInChildren<BoxCollider>(),b=>b.name.EndsWith("liner"));
            var drops=new ParticleSystem.Particle[spray.main.maxParticles];
            try
            {
                foreach(var (label,down,fall) in new[]{("parked",Vector3.down,new Vector3(-25,-15,3)),
                    ("rolled",new Vector3(.3f,.95f,0),new Vector3(6,15,-3))})
                {
                    rain.SetFlow(down,fall,1,12);
                    Physics.SyncTransforms();
                    int drips=rain.DripCount,inside=0,hits=rain.Impacts,streams=rain.RunoffCount;
                    long spent=0;
                    for(int step=0;step<240;step++)
                    {
                        long before=GC.GetAllocatedBytesForCurrentThread();
                        rain.SimulateDrops(1f/60);
                        if(step>0) spent+=GC.GetAllocatedBytesForCurrentThread()-before;
                        int n=spray.GetParticles(drops);
                        for(int i=0;i<n;i++)
                            if(Array.Exists(rooms,b=>b.bounds.Contains(drops[i].position))) inside++;
                    }
                    Check(spent==0,$"falling rain on the {label} hull leaves no garbage ({spent} bytes)");
                    Check(rain.Impacts>hits && rain.RunoffCount>streams,$"rain strikes the {label} hull and drains over the skin");
                    CheckRainShelter(rain,Shader.GetGlobalVector("_RainDown"));
                    Check(rooms.Length>=5 && rain.DripCount-drips>20 && inside==0,
                        $"{rain.DripCount-drips} drips of a {label} hull stay out of its {rooms.Length} rooms, {inside} seen inside");
                }
            }
            finally
            {
                rain.gameObject.SetActive(wasWet);
            }
        }

        // A sloped landing attitude rotates the whole grid relative to the hull.
        // Check the first streamed frame, then recook an impact under the same feet.
        static void CheckTiltedContact(Expedition e)
        {
            int origin=OceanWorld.World;
            try
            {
                OceanWorld.World=1;
                e.StopTurn(Quaternion.Euler(-8,3,-21));
                var local=Quaternion.Inverse(e.Rotation);
                void Approach(int x,int z)
                {
                    Check(OceanWorld.TryLand(x,z,out var deck,out _),"dry Ochre approach");
                    e.Local.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,deck,Vector3.zero);
                    void Contact(string phase)
                    {
                        e.weather.Simulate(e,1f/60);
                        Physics.SyncTransforms();
                        // The last metre to the terminal must use the same
                        // triangles as the hull and the grounded boots.
                        float peak=0;
                        for(int i=0;i<=48;i++)
                        {
                            double east=x+.5*i;
                            if(!OceanWorld.TryFloor(east,z,out var h) || !OceanWorld.TryLand(east,z,out var d,out _))
                                throw new InvalidOperationException($"Missing {phase} contact at {east}, {z}");
                            var point=local*new Vector3(i*.5f,h-deck,0);
                            var up=local*Vector3.up;
                            var hit=Array.Find(Physics.RaycastAll(point+up*8,-up,16),r=>r.collider.name=="Ocean island");
                            if(hit.collider is not MeshCollider ground || ground.sharedMesh!=ground.GetComponent<MeshFilter>().sharedMesh ||
                                !ground.GetComponent<MeshRenderer>().enabled)
                                throw new InvalidOperationException($"Invisible {phase} contact at {east}, {z}");
                            peak=Mathf.Max(peak,Mathf.Max(Vector3.Distance(point,hit.point),Mathf.Abs(h-d-LandingGear.Feet[0].y)));
                        }
                        Check(peak<.002f,$"tilted Ochre {phase} terrain, collider and 24 m approach agree within {peak*1000:F2} mm");
                    }
                    Contact("arrival");
                    Check(ImpactField.Strike(x+12,z,new Vector3(4,-38,0),Vector3.up,.2f),"Ochre approach cut");
                    Contact("crater");
                }
                Approach(2268,-63860);
                Approach(757404,661280);
                // The second approach evicted the first cut. Return to it after
                // switching terrain seeds and check the furrow sent to the shader.
                const int east=2280,north=-63860;
                float cut=ImpactField.Sample(east,north);
                uint seed=OceanWorld.Seed(1);
                try
                {
                    OceanWorld.SetPreviewSeed(1,seed^0x384ac351u);
                    Check(ImpactField.Sample(east,north)==0,"the crater stays on its own terrain seed");
                }
                finally { OceanWorld.SetPreviewSeed(1,seed); }
                Check(cut<-.1f && ImpactField.Sample(east,north)==cut && ImpactField.Intensity(east,north)>.7f,
                    $"the excavation returns with the original terrain, {cut:F2} m");
                ImpactField.Upload(east,north,Vector3.zero);
                Check(Shader.GetGlobalInteger("_ImpactCount")>0,"the returning crater reaches the ground shader");
                var trench=Shader.GetGlobalVectorArray("_Furrow")[0];
                float radius=Shader.GetGlobalVectorArray("_Impact")[0].w;
                Check(trench.x>.9f && trench.z>1.5f && ImpactField.Sample(east-1,north)<0 &&
                    ImpactField.Sample(east,north+radius)>0,"eastbound strike cuts behind the hull and raises a bank beside it");
            }
            finally { ImpactField.Reset(); OceanWorld.World=origin; }
        }

        // Holds C over a boulder, and the nose down into one. The ship used to stop at
        // the first touch and hang there with the key held, and a part that only turned
        // went into the rock, because a collider that is off is never inside anything.
        static IEnumerator CheckBoulders(Expedition e)
        {
            const System.Reflection.BindingFlags hidden=System.Reflection.BindingFlags.Instance|
                System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public;
            var stations=(Vector3[])typeof(ProximityFlight).Assembly.GetType("Heliopause.LandingSupport").GetProperty("Stations",hidden).GetValue(null);
            void Put(string name,object value) => typeof(Expedition).GetProperty(name).GetSetMethod(true).Invoke(e,new[]{value});
            float before=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/60;
            e.damage.Service();
            Station(e,Expedition.Station.Helm);
            if(!e.EngineOn) e.HelmAction("Engine");
            yield return new WaitForSeconds(DriveResponse.StartSeconds+.2f);
            var stone=GameObject.CreatePrimitive(PrimitiveType.Cube);
            stone.name="Fractured basalt";
            Object.DestroyImmediate(stone.GetComponent<BoxCollider>());
            stone.AddComponent<MeshCollider>().sharedMesh=stone.GetComponent<MeshFilter>().sharedMesh;
            var rock=stone.transform;
            // The stone stands on the pad, below this point of the hull.
            void Over(Vector3 at,Vector3 size,float height)
            {
                Press();
                rock.SetParent(null,true);
                e.damage.Service();
                Put("ThrustCut",false);
                Put("Holding",false);
                Put("GearDown",true);
                e.StopTurn(Quaternion.identity);
                AtLandingSite(e,height);
                for(int i=0;i<10;i++) e.weather.Simulate(e,.0001f);
                Physics.SyncTransforms();
                var ground=Array.Find(Physics.RaycastAll(at+Vector3.up*9,Vector3.down,60),h=>h.collider.name=="Ocean island");
                rock.SetPositionAndRotation(ground.point+Vector3.up*(.5f*size.y-.3f),Quaternion.identity);
                rock.localScale=size;
                // It belongs to the ground and turns with it.
                rock.SetParent(ground.collider.transform,true);
                Physics.SyncTransforms();
            }
            // How far the underside is in the stone, in metres.
            float Inside()
            {
                float worst=0;
                foreach(var p in stations)
                {
                    var q=rock.InverseTransformPoint(p);
                    var size=rock.lossyScale;
                    worst=Mathf.Max(worst,Mathf.Min((.5f-Mathf.Abs(q.x))*size.x,Mathf.Min((.5f-Mathf.Abs(q.y))*size.y,(.5f-Mathf.Abs(q.z))*size.z)));
                }
                return worst;
            }
            try
            {
                foreach(var (part,at,size) in new[]{("belly",new Vector3(0,0,1),new Vector3(2.4f,2.4f,2.4f)),("wing",new Vector3(4.6f,0,-9.5f),new Vector3(2,3.2f,2)),
                    ("bow",new Vector3(0,0,10.5f),new Vector3(2,3,2)),("foot",LandingGear.Feet[1],new Vector3(3,1.6f,3))})
                {
                    Over(at,size,5);
                    Press(Key.C);
                    float seconds=0;
                    for(;seconds<25 && e.Local.Active;seconds+=1f/60) yield return null;
                    Press();
                    bool down=!e.Local.Active;
                    for(int i=0;i<300;i++) yield return null;
                    float depth=Inside(),tilt=Vector3.Angle(e.Rotation*Vector3.up,Vector3.up),swing=0;
                    var (place,pose)=(e.Local.Position,e.Rotation);
                    for(int i=0;i<60;i++)
                    {
                        yield return null;
                        swing=Mathf.Max(swing,(e.Local.Position-place).magnitude+Quaternion.Angle(pose,e.Rotation)*.1f);
                    }
                    Check(down && !e.Lost && depth<.12f && swing<.02f,
                        $"held C sets the ship down with a boulder under the {part} after {seconds:F1} s, tilted {tilt:F0} degrees, {depth:F2} m into the rock, and it lies still within {swing*1000:F0} mm");
                    Press(Key.Space);
                    for(int i=0;i<360;i++) yield return null;
                    Check(e.Local.Position.y>place.y+3,$"and it lifts off again, {e.Local.Position.y-place.y:F0} m in 6 s");
                }
                Over(new Vector3(0,0,12.6f),new Vector3(3,3.6f,3),3.2f);
                float start=Inside(),deepest=0;
                Press(Key.DownArrow);
                for(int i=0;i<180;i++)
                {
                    yield return null;
                    deepest=Mathf.Max(deepest,Inside());
                }
                Press();
                Check(start<.01f && deepest<.3f,$"a nose that is pushed down stops at the boulder below it, {deepest:F2} m inside at most, {e.Attitude.y:F0} degrees down");
            }
            finally
            {
                Press();
                Time.captureDeltaTime=before;
                Object.Destroy(stone);
                e.damage.Service();
                e.StopTurn(Quaternion.identity);
                AtLandingSite(e,4);
            }
        }

        // The mirror draws copies of the fixed parts, and one part can carry the
        // lamps of several circuits. Each has to go out in the glass as well.
        static void CheckVanity(Expedition e)
        {
            const System.Reflection.BindingFlags hidden=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            var mirror=Object.FindAnyObjectByType<WetMirror>();
            if(!mirror && SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var match=typeof(WetMirror).GetMethod("Match",hidden);
            var cuts=(IList)typeof(WetMirror).GetField("room",hidden).GetValue(mirror);
            var block=new MaterialPropertyBlock();
            int Slots(out int lit,out int wrong)
            {
                int all=lit=wrong=0;
                foreach(var cut in cuts)
                {
                    match.Invoke(mirror,new[]{cut});
                    var source=(MeshRenderer)cut.GetType().GetField("source").GetValue(cut);
                    var copy=(MeshRenderer)cut.GetType().GetField("copy").GetValue(cut);
                    for(int i=0;i<copy.sharedMaterials.Length;i++,all++)
                    {
                        source.GetPropertyBlock(block,i);
                        var (glow,tint,bare)=(block.GetColor("_EmissionColor"),block.GetColor("_BaseColor"),block.isEmpty);
                        copy.GetPropertyBlock(block,i);
                        if(glow!=block.GetColor("_EmissionColor") || tint!=block.GetColor("_BaseColor") || bare!=block.isEmpty ||
                            source.sharedMaterials[i]!=copy.sharedMaterials[i]) wrong++;
                        if(glow.maxColorComponent>.01f) lit++;
                    }
                }
                return all;
            }
            int slots=Slots(out int before,out int bad);
            Check(cuts.Count>50 && slots>cuts.Count && before>3 && bad==0,$"the washroom mirror repeats all {slots} finishes of {cuts.Count} parts");
            e.systems.Toggle("Washroom");
            Slots(out int washroomOff,out bad);
            e.systems.Toggle("Washroom");
            Check(washroomOff<before && bad==0,$"switching Washroom lamps shows in the mirror, {before} to {washroomOff} lit");

            // The room switch cycles full, off, night, full. Toggling Cabin
            // directly leaves the same fittings glowing at night brightness.
            const string room="Room lamps";
            e.systems.Toggle(room);
            Slots(out int cabinOff,out bad);
            Check(cabinOff<before && bad==0,$"switching Cabin lamps shows in the mirror, {before} to {cabinOff} lit");
            e.systems.Toggle(room);
            Slots(out int night,out bad);
            e.systems.Toggle(room);
            Check(night==before && bad==0,$"the mirror shows the Cabin lamps at night, {night} lit");
            var pane=((MeshRenderer)cuts[0].GetType().GetField("source").GetValue(cuts[0]));
            block.Clear();
            block.SetFloat("_FaultCount",2);
            pane.SetPropertyBlock(block,0);
            Slots(out _,out int marked);
            pane.SetPropertyBlock(null,0);
            Slots(out _,out bad);
            Check(marked==0 && bad==0,"a repaired part loses its damage in the mirror");
            // The eyes drop the land and the sea when they face no window.
            const int country=1<<Sightlines.Landscape | 1<<Sightlines.Sea;
            int seen=e.eyes.cullingMask;
            try
            {
                e.eyes.cullingMask&=~country;
                typeof(WetMirror).GetMethod("Overlook",hidden).Invoke(mirror,null);
                int through=((Camera)typeof(WetMirror).GetField("country",hidden).GetValue(mirror)).cullingMask;
                Check((through&country)==country && (through&1<<8)==0,"the mirror shows the land and the sea through the hatch while the eyes face a wall");
            }
            finally { e.eyes.cullingMask=seen; }
        }

        static IEnumerator CheckLift(Expedition e)
        {
            yield return Tap(Key.I);
            float level=e.Altitude;
            Press(Key.Space);
            yield return new WaitForSeconds(.45f);
            Check(e.Starting && e.Hovering && e.Local.Lifting && e.DriveReady && e.Output>0,
                "Space opens the lift valves during the first crank");
            yield return new WaitForSeconds(4);
            Press();
            Check(e.Hovering && e.Altitude>level+1 && e.EngineSpool>.9f && !e.DoorOpen,
                $"powered lift clears the ground by {e.Altitude-level:F2} m");
            yield return Tap(Key.L);
            yield return new WaitForSeconds(1.9f);
            Check(!e.GearDown && e.steps.Deployment<.01f && e.damage.LegsIntact==4,"retracted ladder and four intact unloaded gear");
            yield return Tap(Key.L);
            yield return new WaitForSeconds(1.9f);
            Check(e.GearDown && e.damage.Integrity==100 && !e.Lost,"airborne gear cycles without damage");
        }

        static IEnumerator CheckKestrel(Expedition e)
        {
            CheckVanity(e);
            CheckReactor(e);
            var reactor=e.Power.Reactor;
            reactor.ToggleBoost();
            e.Power.Tick(Reactor.BoostDuration,Reactor.BoostKW,false,0,0);
            yield return new WaitForSeconds(.4f);
            var plumes=Array.FindAll(e.Interior.Root.GetComponentsInChildren<ParticleSystem>(),p=>p.name=="Reactor smoke");
            var vent=Resources.Load<AudioClip>("Flight/ThermalVent");
            Check(reactor.Cooling && plumes.Length==3 && Array.TrueForAll(plumes,p=>p.isEmitting && p.particleCount>0),
                "thermal trip vents in the bay and at both outlets, particles " +
                string.Join(", ",Array.ConvertAll(plumes,p=>$"{p.particleCount} (emitting {p.isEmitting})")));
            bool Audible()=>Array.Exists(e.sounds.GetComponentsInChildren<AudioSource>(),v=>v.clip==vent && v.loop && v.volume>0);
            Check(vent && !Audible(),"reactor vent is silent forward of the bay");
            var start=e.transform.position;
            var motor=e.GetComponent<CharacterController>();
            void MoveTo(Vector3 feet)
            {
                motor.enabled=false;
                e.transform.position=feet;
                motor.enabled=true;
                e.Feet.Reset();
            }
            MoveTo(new(0,.035f,-8.1f));
            yield return new WaitForSeconds(.35f);
            Check(Audible(),"the fizzle is audible at the reactor");
            Check(Array.Exists(plumes,p=>Vector3.Distance(p.transform.position,new(0,1.47f,-9.04f))<.01f),
                "reactor smoke stays on the ship");
            MoveTo(start);
            yield return new WaitForSeconds(.35f);
            Check(!Audible(),"leaving the bay fades the fizzle");
            e.Power.Tick(Reactor.CooldownDuration,1,false,0,0);
            yield return null;
            Check(!reactor.Cooling && Array.TrueForAll(plumes,p=>!p.isEmitting),"cooling clears the smoke emitters");
            CheckBow(e);
            // The same finish is worn in several rooms, so a name alone may find
            // a door sill. Measure every part of the place in question.
            (float dullest,float brightest) Polish(string path,string finish)
            {
                float dullest=float.PositiveInfinity, brightest=float.NegativeInfinity;
                foreach(var part in e.Model.Parts)
                {
                    if(part.Material!=finish || !part.Path.Contains(path)) continue;
                    float smooth=part.Renderer.sharedMaterial.GetFloat("_Smoothness");
                    dullest=Mathf.Min(dullest,smooth);
                    brightest=Mathf.Max(brightest,smooth);
                }
                if(dullest>brightest) throw new InvalidOperationException($"No part of {path} wears {finish}");
                return (dullest,brightest);
            }
            float fasteners=Polish("Engine cowls","Kestrel  /  Drive  /  Polished fasteners").dullest;
            float nacelles=Polish("Engine cowls","Kestrel  /  Drive  /  Satin titanium").dullest;
            Check(fasteners>.7f && nacelles>.6f,$"the nacelles outside keep their polish, fasteners {fasteners:F2} and titanium {nacelles:F2}");
            float castings=Polish("Machinery","Kestrel  /  Satin titanium").brightest;
            Check(castings<.43f,$"engine room castings are dull, {castings:F2}");
            // Hands keep the compressor rails smoother than the castings.
            var handrail=Polish("Machinery","Kestrel  /  Chromed brass");
            Check(handrail.dullest>castings && handrail.brightest<.55f,$"engine room rails are satin from use, {handrail.brightest:F2}");
            Check(e.Model && e.Model.Parts.Count>100 && !e.Outside && !e.DoorOpen &&
                e.seal.enabled && !e.Bay.Door.Open && e.damage.CanSeal,"Kestrel starts inside a sealed, intact cabin");
            var helmet=e.suit.Find("SuitHelmet").GetComponent<MeshRenderer>();
            Check(helmet.gameObject.activeInHierarchy && helmet.enabled && helmet.shadowCastingMode==ShadowCastingMode.ShadowsOnly,
                "walking in first person keeps the helmet in the shadow pass");
            CheckBreath(e);
            CheckHelmet(e);
            var identify=typeof(HandheldScanner).GetMethod("Identify",System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic);
            HandheldScanner Scan(Vector3 origin,Vector3 towards,bool surface)
            {
                var scanner=new HandheldScanner();
                identify.Invoke(scanner,new object[]{e,new Ray(origin,towards-origin),surface});
                return scanner;
            }
            Vector3 fern=new(2.11f,1.43f,5.88f);
            var from=new Vector3(.15f,1.52f,5.88f);
            Check(Scan(from,new Vector3(2.065f,.95f,5.83f),true).Name==null,
                "ceramic pot gives no specimen reading");
            var low=new Vector3(2.11f,.38f,5.19f);
            Check(Physics.Raycast(low,(fern-low).normalized,out var obstruction,1) &&
                obstruction.collider.name=="Planter" && Scan(low,fern,false).Name==null,
                "planter blocks identification from below the rim");
            foreach(bool surface in new[]{true,false})
            {
                var reading=Scan(from,fern,surface);
                Check(reading.Operating && reading.Name=="Atrium fern" && reading.Distance is >1.6f and <1.7f,
                    $"handheld identifies living fern at {reading.Distance:F2} m with surface loaded {surface}");
            }
            Check(e.steps.Kestrel && e.steps.CanOpen && e.steps.HatchBounds.Contains(e.seal.bounds.center),
                "Kestrel boarding hardware is live at the pressure door");
            var oldTread=new Vector3(4.16f,-.19f,KestrelWalk.Entrance);
            var below=new Vector3(4.16f,-2.25f,KestrelWalk.Entrance);
            Check(e.steps.ResumePorch(oldTread).y>0 && e.steps.ResumePorch(below)==below,
                "a save on the former top treads resumes on the porch without moving a pilot underneath");
            var shield=e.Interior.Root.Find("Reactor mounts");
            float cold=DriveVibration.Strength(0,0,1), fast=DriveVibration.Strength(1200,0,1);
            float hot=DriveVibration.Strength(1200,1,1);
            e.Interior.Vibrate(hot,.5f);
            Check(shield.childCount>0 && shield.localPosition.magnitude is >.0001f and <.0007f &&
                cold<fast && fast<hot && DriveVibration.Attenuation(6,true)==0 &&
                DriveVibration.Attenuation(1,false)==0 && DriveVibration.Strength(1200,1,0)==0,
                "reactor mounts respond to drive heat and speed only in the bay");
            e.Interior.Vibrate(0,.5f);
            Check(shield.localPosition==Vector3.zero,"idle reactor returns to its exact rest pose");
            CheckHatchRain(e);
            CheckDrips(e);
            e.weather.GetComponent<FloraField>().Refresh(true);
            var flights=Shader.GetGlobalVectorArray("_FloraFlights");
            Check(e.steps.Laddered && e.steps.Stowed && flights is {Length:4} &&
                Shader.GetGlobalFloat("_KestrelWeather")>.5f &&
                Vector3.Distance((Vector3)Shader.GetGlobalVector("_FloraHinge"),e.steps.Ladder.Hinge)<.001f,
                "vegetation clearance follows the Kestrel ladder at the closed hatch");
            Check(!e.Paused && !e.Lost && AudioListener.volume==0,"Kestrel automated flight is silent");
            var originalHull=e.Hull;
            var front=e.weather.DebugPanel;
            yield return Tap(Key.F4);
            Check(front.Open && !e.InOrbit && e.CanTestShip && !e.TestFlight,"F4 opens the solo ship picker");
            string[] choices={"Swift","Kestrel","Dray","Turnstone","Heron"};
            Check(WeatherDebug.ShipCount==choices.Length,"F4 lists only the playable ships");
            float bottom=0;
            for(int i=0;i<choices.Length;i++)
            {
                var ship=WeatherDebug.Choice(i);
                var row=Instruments.CreativeRow(i);
                Check(ship?.Name==choices[i] && ship.Model!=null && ShipType.Find(ship.Id)==ship &&
                    row.width>0 && row.height>0 && row.xMin>=0 && row.xMax<=1280 && row.yMin>=bottom && row.yMax<=800,
                    $"F4 offers {choices[i]} on its own row");
                bottom=row.yMax;
            }
            yield return Tap(Key.F4);
            Check(!front.Open && !e.Paused && !e.TestFlight && e.Hull==originalHull,
                "F4 closes the picker without changing ships");
            yield return Tap(Key.F4);
            Check(front.Open && !e.Paused && !front.Set(e,WeatherPreset.Tornado) &&
                !front.Set(e,(WeatherPreset)999) && front.Selected==WeatherPreset.Live,
                "Vesper weather controls reject unsupported storms without changing conditions");
            Check(front.Set(e,WeatherPreset.Downburst),"Vesper downburst selected");
            yield return null;
            var downburstSample=e.weather.Airflow.Conditions;
            Check(downburstSample.Downburst>.6f && downburstSample.Rain>.45f,
                $"downburst reaches the active flight weather with {downburstSample.Rain:P0} rain");
            yield return Tap(Key.Escape);
            Check(!front.Open && !e.Paused && front.Selected==WeatherPreset.Downburst,
                "Escape returns control without canceling the storm");
            var rain=e.weather.Contact;
            int hits=rain.Impacts;
            rain.gameObject.SetActive(false);
            for(int i=0;i<60 && rain.Impacts==hits;i++) yield return null;
            Check(rain.Impacts>hits && e.weather.shower.isPlaying,"returning to rain restores the catchment before emission");
            Check(front.Set(e,WeatherPreset.Live) && front.Selected==WeatherPreset.Live,
                "weather override cleared");
            yield return null;
            foreach(var root in new[]{e.avionics.transform,e.damage.skin.transform})
                foreach(Transform child in root)
                    if(child.TryGetComponent<MeshRenderer>(out var renderer) &&
                        renderer.enabled && child.GetComponent<MeshFilter>() &&
                        AssetDatabase.GetAssetPath(child.GetComponent<MeshFilter>().sharedMesh).EndsWith(".fbx"))
                        Check(false,"legacy surface still drawn "+child.name);

            yield return Tap(Key.Tab);
            Check(e.Pack.Open && e.Paused,"storage pauses solo flight on foot");
            yield return Tap(Key.Tab);
            Station(e,Expedition.Station.Window);
            yield return null;
            Check(Vector3.Distance(e.transform.position,new Vector3(2.674f,-.077f,2.7775f))<.01f && !e.Outside && !GameObject.Find("Observer"),
                "guest uses the lounge and the port chair is gone");
            yield return Tap(Key.F);
            yield return new WaitForSeconds(.5f);
            Check(e.Seat==Expedition.Station.Walking && !e.Outside &&
                Vector3.Distance(e.transform.position,new Vector3(1.91f,.045f,4.60f))<.12f,
                $"guest stands at the open end of the lounge (seat {e.Seat}, outside {e.Outside}, feet {e.transform.position:F3})");
            Station(e,Expedition.Station.Helm);
            yield return null;
            var eye=e.eyes.transform.position;
            Check(Vector3.Distance(eye,KestrelHelm.Seat+KestrelHelm.Eye)<.01f,"starboard seat at the Kestrel console");
            yield return CheckLifePanel(e);
            var visor=e.pilot.Find("PilotHelmet").GetComponent<MeshRenderer>();
            Check(visor.gameObject.activeInHierarchy && visor.enabled && visor.shadowCastingMode==ShadowCastingMode.ShadowsOnly,
                "first-person pilot casts a complete shadow without a visible visor");
            Press(Key.O);
            yield return null;
            yield return null;
            Check(e.damage.Surveying && !e.Exterior && Vector3.Distance(eye,e.eyes.transform.position)<.01f &&
                visor.shadowCastingMode==ShadowCastingMode.ShadowsOnly,"holding O keeps the damage survey in first person");
            Press();
            yield return null;
            yield return null;
            Check(!e.damage.Surveying && !e.Exterior && Vector3.Distance(eye,e.eyes.transform.position)<.01f,
                "releasing O closes the survey at the same helm eye");
            yield return Tap(Key.V);
            Check(e.Exterior && visor.shadowCastingMode==ShadowCastingMode.On,"exterior camera restores the pilot helmet");
            Press(Key.O);
            yield return null;
            yield return null;
            Check(e.damage.Surveying && e.Exterior && visor.shadowCastingMode==ShadowCastingMode.On,
                "holding O keeps the damage survey outside in exterior view");
            Press();
            yield return null;
            yield return null;
            Check(!e.damage.Surveying && e.Exterior,"releasing O closes the survey and stays outside");
            yield return Tap(Key.V);
            Check(!e.Exterior && Vector3.Distance(eye,e.eyes.transform.position)<.01f,"V returns to the helm eye");
            yield return Tap(Key.M);
            Check(e.Map.Open && e.Map.SelectedWorld==OceanWorld.World && !e.Paused,"M opens a live system map");
            var localTag=e.Map.WorldLabel(OceanWorld.World);
            var offset=localTag.center-e.Map.WorldPixel(OceanWorld.World);
            bool anchored=localTag.width>0;
            for(int frame=0;frame<60 && anchored;frame++)
            {
                yield return null;
                var current=e.Map.WorldLabel(OceanWorld.World);
                anchored=current.width>0 && (current.center-e.Map.WorldPixel(OceanWorld.World)-offset).magnitude<localTag.height*.5f;
            }
            Check(anchored,"local world label stayed anchored through 60 live frames");
            var chartMouse=InputSystem.AddDevice<Mouse>();
            int previousTarget=e.Route.TargetWorld;
            IEnumerator ClickHome()
            {
                var planet=new MouseState{position=e.Map.WorldPixel(OceanWorld.World)};
                InputSystem.QueueStateEvent(chartMouse,planet.WithButton(MouseButton.Left));
                InputSystem.Update();
                yield return null;
                InputSystem.QueueStateEvent(chartMouse,planet.WithButton(MouseButton.Left,false));
                InputSystem.Update();
                yield return null;
            }
            yield return ClickHome();
            Check(e.Map.SelectedWorld==OceanWorld.World && e.Map.FocusedWorld<0 && e.Route.TargetWorld==previousTarget,
                "single click selects without changing course");
            yield return ClickHome();
            // StarPlot.Tick advances both transitions in unscaled time. Batch capture
            // can simulate a second while the camera is still moving and ignores scroll.
            IEnumerator SettleChart()
            {
                for(float elapsed=0;elapsed<1;elapsed+=Time.unscaledDeltaTime) yield return null;
            }
            yield return SettleChart();
            var pairZoom=e.Map.Zoom;
            Check(pairZoom>1 && e.Map.FocusedWorld<0 && e.Route.TargetWorld==previousTarget,
                "double click shows home and its moon without changing course");
            yield return ClickHome();
            yield return ClickHome();
            yield return SettleChart();
            Check(e.Map.FocusedWorld==OceanWorld.World && e.Route.TargetWorld==previousTarget,
                "double click inspects home world without changing course");
            yield return ClickHome();
            Check(e.Map.SpotVisible && e.Route.TargetWorld==previousTarget,
                "a click on the globe previews a spot without changing course");
            var zoom=e.Map.Zoom;
            InputSystem.QueueStateEvent(chartMouse,new MouseState
                {position=e.Map.WorldPixel(OceanWorld.World),scroll=new Vector2(0,120)});
            InputSystem.Update();
            yield return null;
            // Manual input keeps the wheel delta live until the next update.
            InputSystem.Update();
            yield return SettleChart();
            Check(e.Map.Zoom>zoom && e.Map.FocusedWorld==OceanWorld.World,"scroll zooms the inspected globe");
            yield return Tap(Key.Escape);
            Check(e.Map.Open && !e.Map.SpotVisible && e.Map.FocusedWorld==OceanWorld.World && !e.Paused && e.Map.Zoom>zoom,
                "Escape dismisses the spot card and keeps the zoomed globe");
            yield return Tap(Key.Escape);
            yield return SettleChart();
            Check(e.Map.Open && e.Map.FocusedWorld==OceanWorld.World && !e.Paused && Mathf.Approximately(e.Map.Zoom,zoom),
                $"Escape returns to the whole globe (world {e.Map.FocusedWorld}, zoom {e.Map.Zoom} from {zoom})");
            yield return Tap(Key.Escape);
            yield return SettleChart();
            Check(e.Map.Open && e.Map.FocusedWorld<0 && !e.Paused && Mathf.Approximately(e.Map.Zoom,pairZoom),
                "Escape returns to home and its moon");
            yield return Tap(Key.Escape);
            yield return SettleChart();
            Check(e.Map.Open && e.Map.FocusedWorld<0 && !e.Paused && Mathf.Approximately(e.Map.Zoom,1),
                "Escape backs out of planet inspection and restores the system lens");
            InputSystem.RemoveDevice(chartMouse);
            e.Map.SetCourse(e,1);
            Check(e.Route.DestinationSet && e.Route.TargetWorld==1 && !e.Route.Active,"waypoint selects Ochre without launching");
            yield return Tap(Key.Escape);
            Check(!e.Map.Open && !e.Paused && e.Seat==Expedition.Station.Helm,"Escape returns directly to the controls");
            yield return Tap(Key.M);
            Check(e.Map.Open,"system map open before window recovery");
            Press(Key.LeftShift,Key.Escape);
            yield return null;
            Press();
            yield return null;
            Check(e.Paused && !e.Map.Open && !e.Pack.Open && Time.timeScale==0 &&
                e.Route.DestinationSet && e.Route.TargetWorld==1,"Shift Escape opens pause over map without discarding course");
            yield return Tap(Key.Escape);
            Check(!e.Paused && Time.timeScale==1,"resume after window recovery");
            yield return CheckParkedGear(e);
            yield return CheckLift(e);
            yield return CheckGo(e);
            CheckBallisticWaterEntry(e);
            CheckEmptyAir(e);

            // Replay the same powered skid at a fixed step, regardless of editor frame rate.
            var site=LandingSite.Find(14u);
            var flight=(Action<Hands,float>)typeof(Expedition).GetMethod("Flight",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
                .CreateDelegate(typeof(Action<Hands,float>),e);
            const float dt=1f/60;
            e.StopTurn(site.Pose);
            e.SetLimiter(1);
            e.Local.ManualEntry(site.Latitude,site.Longitude,site.Deck+.85f,site.Pose*new Vector3(0,-17,21));
            for(int i=0;i<36;i++) e.weather.Simulate(e,dt);
            // As in CheckEmptyAir, a previous landing may have cut thrust.
            typeof(Expedition).GetProperty("ThrustCut").GetSetMethod(true).Invoke(e,new object[]{false});
            Check(e.Powered && !e.InOrbit && !e.Cruising,"powered local flight before the oblique strike");
            // ManualEntry moves the hull but leaves the previous flight's brake active.
            // Run the safety scan without advancing the hull through the impact.
            var protect=(Action<float>)typeof(Expedition).GetMethod("ProtectFlight",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
                .CreateDelegate(typeof(Action<float>),e);
            bool safeAutopilot=e.Settings.safeAutopilot;
            try
            {
                e.Settings.safeAutopilot=false;
                protect(dt);
                e.Settings.safeAutopilot=true;
                protect(.1f); // Cover the full 80 ms scan interval.
                e.HelmAction("Cruise");
                Check(!e.Cruising,"safe autopilot refuses cruise during an imminent oblique strike");

                e.Settings.safeAutopilot=false;
                protect(dt);
                e.HelmAction("Cruise");
                Check(e.Cruising,"cruise drives the ship into the ground");
                float skid=0;
                int impactFrame=-1;
                for(int i=0;i<150 && e.Hovering;i++)
                {
                    var last=e.Local.Position;
                    flight(null,dt);
                    e.weather.Simulate(e,dt);
                    if(impactFrame<0 && e.Local.ImpactCount>0) impactFrame=i;
                    else if(impactFrame>=0) skid+=Vector3.ProjectOnPlane(e.Local.Position-last,Vector3.up).magnitude;
                    if(impactFrame>=0 && i-impactFrame>=120) break;
                }
                Check(impactFrame>=0 && e.EngineOn && !e.Cruising && (e.ThrustCut || !e.Hovering) && !e.Lost && !e.damage.Debris &&
                    e.damage.LegsIntact<4 && skid is >.25f and <18 && e.PilotSpeed<8,
                    $"powered oblique strike cuts thrust and skids {skid:F2} m over two seconds, speed {e.PilotSpeed:F1} m/s");
            }
            finally { e.Settings.safeAutopilot=safeAutopilot; }
            // A quiet frame on the drive shoulder is not the final rest
            // pose when both aft legs have gone. Keep the helm occupied.
            e.damage.Service();
            var clearing=LandingSite.Find(1227997213u);
            if(e.EngineOn) e.HelmAction("Engine");
            e.StopTurn(clearing.Pose*Quaternion.Euler(-8,0,-21));
            e.Local.ManualEntry(clearing.Latitude,clearing.Longitude,clearing.Deck+2.4f,Vector3.down*.4f);
            for(int i=2;i<4;i++) e.damage.Contact(LandingGear.Feet[i],Vector3.up,8,i+2);
            for(int i=0;i<24;i++) e.weather.Simulate(e,dt);
            bool seated=true;
            int parked=0;
            Vector3 settledUp=default;
            float drift=0;
            for(int i=0;i<600 && parked<240;i++)
            {
                flight(null,dt);
                e.weather.Simulate(e,dt);
                seated&=e.Seat==Expedition.Station.Helm && !e.Exterior &&
                    Vector3.Distance(e.transform.position,KestrelHelm.Seat)<.01f;
                parked=e.Hovering?0:parked+1;
                // Bed stops at a stable pose even when the fitted plane keeps changing.
                // Measure rocking over the last second against the hull at three seconds.
                if(parked==180)
                {
                    settledUp=e.Rotation*Vector3.up;
                    drift=0;
                }
                if(parked>180) drift=Mathf.Max(drift,Vector3.Angle(e.Rotation*Vector3.up,settledUp));
            }
            Check(parked==240 && e.Local.Bedded && !e.Local.HullRest && e.damage.LegsIntact==2 && drift<.25f &&
                e.Local.Position.y<clearing.Deck+.5f && seated,
                $"two-strut landing, helm {e.Seat}, parked {parked}, bedded {e.Local.Bedded}, peak final tilt drift {drift:F2} degrees, deck offset {e.Local.Position.y-clearing.Deck:F2} m");
            CheckShearedGear(e);
        }

        static void CheckShearedGear(Expedition e)
        {
            var damage=e.damage;
            var drift=(Action<float>)typeof(HullDamage).GetMethod("DriftGear",
                System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
                .CreateDelegate(typeof(Action<float>),damage);
            damage.Service();
            double r=OceanWorld.Radius;
            e.StopTurn(Quaternion.identity);
            e.Local.ManualEntry(.3,Math.PI-5/r,1800,Vector3.forward*500);
            damage.AirLoad(1,new Vector3(40,0,500),.7f);
            var gear=damage.skin.GetComponent<LandingGear>();
            var piece=GameObject.Find("Sheared "+gear.Parts(1)[0].name);
            Check(piece && !damage.LegIntact(1) && !piece.GetComponentInChildren<Collider>() &&
                !piece.GetComponentInChildren<Rigidbody>(),"released strut has no ship-frame body or walking collider");
            var origin=piece.transform.position;
            drift(1f/60);
            drift(.1f);
            var leg=piece.transform;
            var position=leg.position;
            var orientation=leg.rotation;
            float travel=position.z-origin.z;
            Check(travel is >25 and <50,$"released strut inherits flight speed and slows in air, {travel:F2} m in 100 ms");
            e.Local.ManualEntry(.3+33/r,-Math.PI+8/r,1802,Vector3.zero);
            e.StopTurn(Quaternion.Euler(12,103,26));
            drift(0);
            var error=Vector3.Distance(e.Rotation*leg.position+new Vector3(33,2,13),position);
            Check(error<.001f && Quaternion.Angle(e.Rotation*leg.rotation,orientation)<.1f,
                $"released strut keeps planet pose across turning and meridian crossing, {error*1000:F2} mm error");
            int world=OceanWorld.World;
            try
            {
                OceanWorld.World=BinarySystem.Next(world);
                drift(0);
                Check(!piece.activeSelf,"released strut does not follow the ship to another world");
            }
            finally { OceanWorld.World=world; }
        }


        static void CheckTerrainWarning(Expedition e)
        {
            var warning=e.Warning;
            var caution=Resources.Load<AudioClip>("Warnings/Terrain");
            var urgent=Resources.Load<AudioClip>("Warnings/PullUp");
            Check(caution && urgent && caution!=urgent && caution.samples>0 && urgent.samples>0,
                "terrain caution and pull-up warning have distinct recordings");
            warning.Voice.Stop();
            e.StopTurn(Quaternion.identity);
            void Forecast(float height,float speed,float dt)
            {
                height+=LandingSite.Current.Deck;
                e.Local.ManualEntry(LandingSite.Current.Latitude,LandingSite.Current.Longitude,height,Vector3.up*speed);
                e.weather.Simulate(e,1f/60);
                e.weather.GetComponent<FloraField>().Refresh(true);
                warning.Tick(dt);
                Check(Mathf.Approximately(e.Local.Position.y,height) && Mathf.Approximately(e.VerticalSpeed,speed),
                    "predicting ground contact leaves the live trajectory untouched");
            }
            // Sample the physical header geometry, even when it is on a different tab.
            int Annunciator()
            {
                typeof(Avionics).GetMethod("Draw",System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(e.avionics,null);
                var panel=e.avionics.transform.Find("MFD 0").GetComponent<MeshFilter>().sharedMesh;
                var vertices=panel.vertices;
                var colors=panel.colors;
                for(int i=0;i<vertices.Length;i++)
                    if(vertices[i].x>.105f && vertices[i].y>.138f && colors[i].r>.8f)
                        return colors[i].g<.25f?2:1;
                return 0;
            }
            Check(!e.EngineOn,"forecasting terrain on an unpowered approach");
            Forecast(800,20,9);
            Check(warning.Text=="" && warning.Seconds==0,"climbing away from terrain clears the alert");
            Forecast(100,-20,.2f);
            Check(warning.Text=="TERRAIN" && !warning.Urgent && warning.Seconds is >3 and <6 &&
                warning.Voice.clip==caution && warning.Voice.volume>0,
                $"ballistic approach gives {warning.Text}, impact in {warning.Seconds:F2}s");
            Check(Annunciator()==1,"amber terrain caution reaches the navigation glass");
            Forecast(15,-20,.2f);
            Check(warning.Text=="PULL UP" && warning.Urgent && warning.Seconds is >0 and <1.6f &&
                warning.Voice.clip==urgent && warning.Voice.volume>0,
                $"imminent collision escalates to {warning.Text} after a caution, impact in {warning.Seconds:F2}s");
            Check(Annunciator()==2,"warning and nav header escalate in the same forecast");
            int announced=warning.Calls;
            Forecast(15,-20,4);
            Forecast(100,-20,.2f);
            Forecast(15,-20,.2f);
            Check(warning.Urgent && warning.Calls==announced,
                "one pull-up call for a sustained threat even when urgency flickers");
            Forecast(800,20,.2f);
            Check(!warning.Urgent && warning.Text=="" && !warning.Voice.isPlaying,
                "recovery clears the warning and stops its audio");
            Check(Annunciator()==0 && !warning.Water && warning.Contact==Vector2.zero,
                "climbout clears the nav alert and impact marker");
        }

        static void CheckSweptContact(Expedition e)
        {
            var block=GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.GetComponent<Renderer>().enabled=false;
            block.GetComponent<BoxCollider>().enabled=false;
            block.AddComponent<MeshCollider>().sharedMesh=block.GetComponent<MeshFilter>().sharedMesh;
            block.transform.localScale=Vector3.one*.15f;
            var sweep=new HullSweep();
            var still=Vector3.zero;
            try
            {
                // SwiftPlan's aft hull spans z -3.55 to -2.4 at half width 1.75.
                bool swift=e.Hull==ShipType.Swift;
                float slide=swift?.45f:1.35f;
                foreach(float side in new[]{-1f,1f})
                {
                    block.transform.position=swift ? new Vector3(side*2.32f,1,-2.65f) : new Vector3(side*6.5f,1,-10);
                    Physics.SyncTransforms();
                    var move=new Vector3(side*1.4f,0,slide);
                    sweep.Resolve(e,Quaternion.identity,ref still,ref move,2);
                    Check(side*move.x is >.3f and <.7f && Mathf.Abs(move.z-slide)<.03f,
                        $"aft shoulder arrests lateral motion and slides along the rock {move}");
                }
                e.StopTurn(Quaternion.Euler(0,-15,0));
                var zero=Vector3.zero;
                sweep.Resolve(e,Quaternion.identity,ref still,ref zero,3);
                float turn=Quaternion.Angle(e.Rotation,Quaternion.identity);
                Check(turn is >1 and <14,$"turning in place stops at the rock after {turn:F1} degrees");
                e.StopTurn(Quaternion.identity);
                AtLandingSite(e,800);
                // Approach Swift's windscreen head on, clear of the side engine frames.
                block.transform.position=swift ? new Vector3(.25f,.7f,5.45f) : new Vector3(4.7f,1.2f,6.3f);
                Physics.SyncTransforms();
                var travel=(swift ? Vector3.forward : Vector3.right)*2;
                var velocity=travel*10;
                sweep.Resolve(e,Quaternion.identity,ref velocity,ref travel,.1f);
                float distance=swift ? travel.z : travel.x;
                bool punctured=swift ? e.damage.StrongestLeak.Pane==HullDamage.Pane.Windscreen :
                    e.damage.GlassPunctured(HullDamage.Pane.Starboard);
                Check(e.Local.ImpactCount==1 && distance is >.6f and <1.3f && punctured && e.damage.LeakCount==1,
                    $"a swept rock punctures the window after {distance:F2} m, {e.damage.LeakCount} leaks");
                e.damage.Service();
            }
            finally
            {
                block.SetActive(false);
                Object.Destroy(block);
                e.StopTurn(Quaternion.identity);
            }
        }

        static void CheckBurial(Expedition e)
        {
            var site=LandingSite.Current;
            var flight=e.Local;
            var depth=typeof(ProximityFlight).GetProperty("BurialDepth",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            float Dive(float speed,int hz)
            {
                ImpactField.Reset();
                e.damage.Service();
                e.StopTurn(Quaternion.Euler(72,0,0));
                AtLandingSite(e,24);
                for(int i=0;i<30;i++) e.weather.Simulate(e,.0001f);
                Physics.SyncTransforms();
                flight.ManualEntry(site.Latitude,site.Longitude,site.Deck+24,Quaternion.Euler(74,0,0)*Vector3.forward*speed);
                for(int i=0;i<hz*20 && flight.Active;i++) flight.Tick(e,Vector3.zero,1f/hz,e.Rotation);
                float metres=(float)depth.GetValue(flight);
                Check(!flight.Active && !e.Lost && !e.damage.Debris && ImpactField.Count>0 && metres>0,
                    $"dive at {speed} m/s and {hz} Hz settles {metres:F2} m deep with the pilot alive");
                return metres;
            }
            try
            {
                float slow=Dive(20,60), fast=Dive(150,60), extreme=Dive(3800,60);
                Check(fast>slow*1.8f && extreme>fast && extreme<120,
                    $"faster dives bury the hull deeper, {slow:F2}, {fast:F2}, {extreme:F2} m");
                foreach(int hz in new[]{20,144})
                {
                    float actual=Dive(150,hz);
                    Check(Mathf.Abs(actual-fast)<.08f*fast,$"burial at {hz} Hz agrees with 60 Hz within 8 percent");
                }
            }
            finally
            {
                e.damage.Service();
                ImpactField.Reset();
                e.StopTurn(Quaternion.identity);
                AtLandingSite(e,100);
            }
        }

        static IEnumerator CheckBreakup(Expedition e)
        {
            var damage=e.damage;
            foreach(int side in new[]{-1,1})
            {
                var pane=side<0?HullDamage.Pane.Port:HullDamage.Pane.Starboard;
                var other=side<0?HullDamage.Pane.Starboard:HullDamage.Pane.Port;
                var inward=Vector3.left*side;
                if(e.Hull==ShipType.Swift)
                {
                    // Swift carries the helm windows in the plating, not separate PressurePanes.
                    Check(damage.skin.Plating.Glazed(new Vector3(side*1.75f,1.45f,2.05f),inward,out var glass),
                        $"strike reaches {pane} helm glass");
                    damage.Contact(glass,inward,4.9f,0);
                    Check(!damage.skin.ContactGlass && damage.CanSeal,$"{pane} withstands a light strike");
                    damage.Contact(glass,inward,5,0);
                    Check(damage.skin.ContactGlass && damage.CanSeal,$"{pane} cracks and holds pressure");
                    damage.Contact(glass,inward,13,0);
                    Check(!damage.CanSeal && damage.LeakCount==1 && damage.StrongestLeak.Pane==HullDamage.Pane.Observation &&
                        Vector3.Distance(damage.LeakPoint,glass)<.1f,$"{pane} opens at the strike");
                    damage.Service();
                    Check(damage.CanSeal && damage.SurveySites().Count==0,$"service restores {pane}");
                    continue;
                }
                Check(damage.ProjectPane(new Vector3(side*4.3f,1.2f,6.3f),inward,out var point),$"strike reaches {pane} glass");
                damage.Contact(point,inward,4.9f,0);
                Check(!damage.GlassCracked(pane) && damage.CanSeal,$"{pane} withstands a light strike");
                damage.Contact(point,inward,5,0);
                Check(damage.GlassCracked(pane) && !damage.GlassCracked(other) && damage.CanSeal,
                    $"only {pane} cracks and still holds pressure");
                damage.Contact(point,inward,13,0);
                Check(damage.GlassPunctured(pane) && !damage.CanSeal && damage.LeakCount==1 &&
                    Vector3.Distance(damage.LeakPoint,point)<.1f,$"{pane} opens at the strike");
                damage.Service();
                Check(!damage.GlassCracked(pane) && !damage.GlassOpen && damage.CanSeal,$"service restores {pane}");
            }
            e.HelmAction("Engine");
            Check(e.EngineOn,"drive available before impact");
            damage.Touchdown(58,Vector3.up,false,false);
            yield return null;
            if(e.EngineOn) e.HelmAction("Engine");
            e.HelmAction("Engine");
            Check(e.EngineOn && damage.Integrity>0 && damage.Integrity<100 && !e.Lost,"drive restarts after a hard landing");
            damage.Service();
            Check(e.EngineOn && damage.Integrity==100,"service restores the hull");
            e.damage.SolarExposure(SolarSystem.Surface(0,0,0,0,0),60);
            Check(e.damage.Integrity==100,"ordinary daylight cannot burn through thermal protection");
            var star=SolarSystem.Centre(0);
            var close=SolarSystem.At(star+new Unity.Mathematics.double3(.25*SolarSystem.Distance,0,0),0);
            e.damage.SolarExposure(close,1);
            Check(e.damage.Integrity<99 && !e.Lost && e.damage.CanSeal,
                $"high stellar flux {close.Flux:F0} W/m² heats the intact hull, {e.damage.Integrity:F1} integrity");
            e.damage.Service();
            var shell=Array.Find(e.Model.GetComponentsInChildren<MeshRenderer>(),r=>r.enabled && !r.forceRenderingOff);
            Check(shell,"the intact ship is visible before breakup");
            damage.SolarExposure(SolarSystem.At(star,0),1);
            Check(e.Lost && damage.Debris && damage.Debris.Count is >0 and <=24 && damage.Integrity==0,
                $"entering the photosphere destroys the vessel, {damage.Debris?.Count} fragments");
            yield return new WaitForFixedUpdate();
            Check(shell.forceRenderingOff,"breakup hides the original hull");
            yield return null;
            yield return Tap(Key.Escape);
            Check(e.Lost && e.Paused,"Escape reaches Quit during breakup");
        }

        static void CheckCrew()
        {
            static bool Allowed(string address)=>CrewTransport.IsPrivate(System.Net.IPAddress.Parse(address));
            Check(Allowed("127.0.0.1") && Allowed("10.23.45.67") && Allowed("192.168.1.1") &&
                Allowed("172.16.0.1") && Allowed("172.31.0.1") && Allowed("100.64.0.1") && Allowed("100.127.0.1") &&
                !Allowed("172.32.0.1") && !Allowed("100.63.0.1") && !Allowed("100.128.0.1") &&
                !Allowed("0.0.0.0") && !Allowed("::1") && !Allowed("203.0.113.1"),
                "crew address filter accepts local and shared IPv4 ranges and rejects wildcard, public and IPv6 addresses");

            var front=new CrewWeather { Start=5000, Preset=WeatherPreset.Tornado,
                East=912345.25, North=Math.PI*OceanWorld.RadiusOf(OchreStorms.World)+2, Direction=Vector2.up };
            Check(!front.Valid(0,5400),"Vesper rejects an Ochre tornado");
            front.World=OchreStorms.World;
            var forged=front;
            forged.Direction=Vector2.zero;
            Check(!forged.Valid(0,5400),"network storm requires a unit heading");
            forged=front;
            forged.Start=5401;
            Check(!forged.Valid(0,5400) && !front.Valid(5100,5400),"network storm cannot start in the future");
            forged=front;
            forged.North=double.NaN;
            Check(!forged.Valid(0,5400) && !front.Valid(0,double.NaN),
                "invalid weather coordinates and time rejected");
            var received=JsonUtility.FromJson<CrewWeather>(JsonUtility.ToJson(front));
            Check(received.Valid(0,5400) && received.Preset==front.Preset && received.Start==front.Start &&
                Math.Abs(received.North-front.North)<.001 && received.East==front.East,
                "storm origin and phase survive the crew wire format across the longitude seam");
            var sky=new Squall();
            var column=OceanWorld.Point(.23,-.47);
            sky.Seek(100,0,column);
            sky.Follow(100.09,0,column);
            Check(Mathf.Abs(sky.Seconds-100.09f)<.001f && sky.Drift!=Vector3.zero,"weather takes the session's time as given");
            sky.Follow(5400,0,column);
            var referenceSky=new Squall();
            referenceSky.Seek(5400,0,column);
            Check(sky.Seconds==5400 && sky.Wind==referenceSky.Wind && sky.Rain==referenceSky.Rain &&
                sky.Drift==Vector3.zero,"recover the host weather after suspension without integrating old gusts");

            // Cross the longitude seam with the local pilot facing east.
            var local=new CrewFrame { Longitude=Math.PI-20/OceanWorld.Radius, Rotation=Quaternion.Euler(0,90,0) };
            var remote=new CrewFrame { Longitude=-local.Longitude, Rotation=Quaternion.identity, Altitude=2 };
            Check(CrewCoordinates.Relative(local,remote,out var point,out var facing) &&
                Vector3.Distance(point,new Vector3(-40,2,0))<.01f && (facing*Vector3.forward-Vector3.left).magnitude<.001f,
                $"nearby vessel across the longitude seam appears 40 m to port and 2 m up at {point}");
            remote.Latitude=double.NaN;
            Check(!CrewCoordinates.Relative(local,remote,out _,out _) && float.IsPositiveInfinity(CrewCoordinates.Distance(local,remote)),
                "invalid crew coordinates cannot place or board a vessel");

            var pilots=new CrewPilot[LandingSite.FirstBerths];
            try
            {
                for(int i=0;i<pilots.Length;i++)
                {
                    var site=CrewCoordinates.Landing(1,i);
                    int id=i*7;
                    pilots[i]=new CrewPilot { Peer=id,Leader=id,Aboard=id,Dock=i,Frame=new CrewFrame {
                        World=site.World,Latitude=site.Latitude,Longitude=site.Longitude,Altitude=site.Deck,
                        Rotation=site.Pose,Landed=true } };
                    Check(site.Valid && OceanWorld.TryLand(site.East+7.2,site.North-4.1,out _,out var ramp) && ramp.y>.96f &&
                        Array.TrueForAll(LandingGear.Feet,f=>OceanWorld.TryLand(site.East+f.x,site.North+f.z,out _,out _)),
                        $"crew berth {i} has dry landing pads and a walkable ladder exit");
                }
                for(int i=0;i<pilots.Length;i++)
                {
                    var frame=pilots[i].Frame;
                    Check(LandingSite.Clear(frame.Latitude*OceanWorld.Radius,frame.Longitude*OceanWorld.Radius,0),
                        $"crew berth {i} remains reserved after the last pilot joins");
                    for(int j=0;j<i;j++)
                    {
                        float distance=CrewCoordinates.Distance(frame,pilots[j].Frame);
                        Check(distance>=40 && distance<=CrewParty.BoardingRange,$"crew berths {i} and {j} are {distance:F1} m apart");
                    }
                }
            }
            finally { LandingSite.Find(SessionSeed); }

            var host=pilots[0];
            var guest=pilots[1];
            var member=pilots[2];
            bool Act(int sender,CrewAction action,int target)=>CrewParty.Apply(pilots,sender,action,target);
            Check(!Act(-1,CrewAction.Invite,7) && !Act(0,CrewAction.Invite,1) && !Act(0,(CrewAction)999,7) &&
                !Act(7,CrewAction.Board,0) && Act(0,CrewAction.Invite,7) && !Act(7,CrewAction.Accept,14) &&
                !Act(7,CrewAction.Board,0) && guest.Aboard==7 && guest.InvitedBy==0 &&
                Act(7,CrewAction.Decline,0) && !Act(7,CrewAction.Accept,0),
                "crew rejects unknown peers, spoofed or stale accepts and boarding before acceptance");
            Check(Act(0,CrewAction.Invite,7) && Act(7,CrewAction.Accept,0) && !Act(7,CrewAction.Invite,14) &&
                Act(0,CrewAction.Invite,14) && Act(14,CrewAction.Accept,0) && Act(0,CrewAction.Invite,21),
                "only the party leader can invite more pilots");
            var parked=guest.Frame;
            guest.Frame.World=1;
            Check(!Act(7,CrewAction.Board,0),"boarding cannot cross worlds");
            guest.Frame=host.Frame;
            guest.Frame.Altitude+=251;
            Check(!Act(7,CrewAction.Board,0),"boarding rejects a ship beyond 250 m");
            guest.Frame=parked;
            guest.Frame.Landed=false;
            Check(!Act(7,CrewAction.Board,0) && !Act(0,CrewAction.Board,7),"both vessels must land before boarding");
            guest.Frame.Landed=true;
            Check(Act(7,CrewAction.Board,0) && guest.Aboard==0 && !Act(0,CrewAction.Board,14) &&
                !Act(14,CrewAction.Board,7) && !Act(14,CrewAction.Hatch,0) && Act(7,CrewAction.Hatch,0),
                "boarding prevents nested visits and grants only the guest hatch access");
            host.Frame.DoorsLocked=true;
            Check(Act(7,CrewAction.Hatch,0),"on the ground a locked ship lets the guest inside out");
            guest.Frame.Outside=true;
            Check(!Act(7,CrewAction.Hatch,0),"a locked ship keeps the guest outside out");
            guest.Frame.Outside=false;
            host.Frame.Landed=false;
            Check(!Act(7,CrewAction.Hatch,0),"in flight the lock holds from the inside too");
            host.Frame.DoorsLocked=false;
            host.Frame.Landed=false;
            Check(Act(7,CrewAction.Hatch,0) && !Act(7,CrewAction.Return,14) && Act(7,CrewAction.Return,7) &&
                guest.Aboard==7 && guest.Leader==0,"in flight the guest can open the hatch and return home");
            host.Frame.Landed=true;
            Check(Act(7,CrewAction.Board,14) && !Act(7,CrewAction.Remove,14) && Act(0,CrewAction.Remove,14) &&
                guest.Aboard==7 && member.Leader==14 && Act(7,CrewAction.Board,0) && Act(7,CrewAction.Leave,7) &&
                guest.Leader==7 && guest.Aboard==7,"removal and voluntary departure return affected passengers");
            Check(Act(0,CrewAction.Invite,7) && Act(7,CrewAction.Accept,0) && Act(7,CrewAction.Board,0),
                "a former passenger can rejoin and board again");
            CrewParty.Depart(pilots,0);
            Check(Array.TrueForAll(pilots,p=>p.Leader==p.Peer && p.Aboard==p.Peer && p.InvitedBy==-1),
                "captain disconnect returns guests, disbands the party and clears pending invitations");
        }

        static void CheckWeatherVolumes()
        {
            var air=Shader.GetGlobalTexture("_WeatherVolume") as Texture3D;
            var clouds=Shader.GetGlobalTexture("_CloudTexture") as Texture3D;
            bool Ready(Texture3D t)=>t && t.width==48 && t.height==48 && t.depth==48 && t.mipmapCount>1 &&
                t.graphicsFormat==GraphicsFormat.R8G8B8A8_UNorm && t.wrapMode==TextureWrapMode.Repeat &&
                t.filterMode==FilterMode.Trilinear;
            Check(Ready(air) && Ready(clouds) && air!=clouds,
                $"weather and cloud textures independently bound on startup, air {air}, clouds {clouds}");
        }

        static IEnumerator CheckFrameRate(Expedition e)
        {
            var dial=e.GetComponent<Instruments>();
            Check(PlayerSettings.fullScreenMode==FullScreenMode.FullScreenWindow &&
                PlayerSettings.resizableWindow && PlayerSettings.defaultIsNativeResolution && !PlayerSettings.allowFullscreenSwitch,
                "native full screen with a resizable window and one owner of the shortcut");
            Check(dial && dial.ShowFps && !dial.Overlay,"FPS is visible on startup without the debug layer");
            Check(int.TryParse(PlayerSettings.macOS.buildNumber,out int build) && build>0 &&
                build<=99999 && Instruments.BuildNumber==build.ToString("D4"),
                $"visible build {Instruments.BuildNumber} matches macOS build {build}");
            int reports=0;
            void Heed(string message,string trace,LogType type) { if(message.StartsWith("LAYER ",StringComparison.Ordinal)) reports++; }
            Application.logMessageReceived+=Heed;
            for(int opening=1;opening<=2;opening++)
            {
                yield return Tap(Key.P);
                yield return new WaitForSecondsRealtime(.3f);
                Check(dial.ShowFps && dial.Overlay && reports==opening,$"P opens the debug layer and logs the place, FPS {dial.ShowFps}, layer {dial.Overlay}, reports {reports}, expected {opening}");
                yield return Tap(Key.P);
                Check(!dial.Overlay && !dial.ShowFps,"P closes the debug layer");
                if(opening==2) break;
                yield return Tap(Key.P);
                Check(dial.ShowFps && !dial.Overlay,"P brings back the sound names without the layer");
            }
            Application.logMessageReceived-=Heed;
            var prior=dial.SampleTime;
            var limit=Time.realtimeSinceStartupAsDouble+3;
            while(dial.SampleTime==prior && Time.realtimeSinceStartupAsDouble<limit) yield return null;
            int frame=Time.frameCount;
            double start=dial.SampleTime;
            float scale=Time.timeScale;
            Time.timeScale=.3f;
            limit=Time.realtimeSinceStartupAsDouble+3;
            while(dial.SampleTime==start && Time.realtimeSinceStartupAsDouble<limit) yield return null;
            Time.timeScale=scale;
            double rate=(Time.frameCount-frame)/(dial.SampleTime-start);
            Check(!dial.ShowFps && start>prior && rate>0 && Math.Abs(rate-dial.FramesPerSecond)<rate*.05,
                $"hidden counter tracks wall time at 0.3 speed, actual {rate:F1}, shown {dial.FramesPerSecond:F1} FPS");
            yield return Tap(Key.P);
            Check(dial.ShowFps && !dial.Overlay,"P restores frame rate display");
        }

        static IEnumerator CheckLighting(Expedition e)
        {
            var pipeline=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Check(pipeline && e.eyes.GetUniversalAdditionalCameraData().renderPostProcessing,
                "player camera renders through the active URP post-processing path");
            int pc=Array.IndexOf(QualitySettings.names,"PC");
            var desktop=pc<0 ? null : QualitySettings.GetRenderPipelineAssetAt(pc) as UniversalRenderPipelineAsset;
            Check(desktop && desktop.useSRPBatcher && desktop.gpuResidentDrawerMode==GPUResidentDrawerMode.InstancedDrawing,
                "PC quality enables SRP batching and GPU resident instanced drawing");
            bool compatible=desktop.IsGPUResidentDrawerSupportedBySRP(out string reason,out _);
            Check(compatible,"PC renderer supports GPU resident drawing "+reason);
            var probes=ProbeReferenceVolume.instance;
            if(!probes.isInitialized || !probes.DataHasBeenLoaded())
            {
                static bool Lit(Color c) => float.IsFinite(c.r+c.g+c.b) && c.maxColorComponent>0;
                var local=Quaternion.Inverse(e.Rotation);
                var light=new Color[3];
                RenderSettings.ambientProbe.Evaluate(new[]{local*Vector3.up,local*Vector3.right,local*Vector3.down},light);
                Check(RenderSettings.ambientMode==AmbientMode.Custom && Array.TrueForAll(light,Lit) &&
                    light[0].grayscale>light[2].grayscale,"daylight lights sky, horizon and ground without baked probes");
            }
            if(!QualitySettings.realtimeReflectionProbes)
            {
                Check(Shader.GetGlobalVector("_CabinProbe").w==0,"disabled reflections leave no live cabin probe");
                yield break;
            }
            // Swift starts in the porch. Only the helm image feeds _CabinRadiance.
            var rooms=e.weather.GetComponentsInChildren<ReflectionProbe>();
            static bool Ready(ReflectionProbe room) => room && room.isActiveAndEnabled &&
                room.mode==ReflectionProbeMode.Realtime && room.refreshMode==ReflectionProbeRefreshMode.ViaScripting &&
                room.timeSlicingMode==ReflectionProbeTimeSlicingMode.IndividualFaces && room.hdr && room.boxProjection;
            var eye=e.eyes.transform.position;
            Check(Array.Exists(rooms,room=>Ready(room) && room.bounds.Contains(eye)),
                $"box-projected room reflection covers the player at {eye} and updates in slices");
            var probe=Array.Find(rooms,room=>room.name=="Cabin radiance");
            Check(Ready(probe),"cabin reflection uses box projection and updates in slices");
            for(int i=0;i<90 && Shader.GetGlobalVector("_CabinProbe").w==0;i++) yield return null;
            var cube=Shader.GetGlobalTexture("_CabinRadiance");
            Check(probe && cube && cube==probe.texture && cube.dimension==TextureDimension.Cube && cube.width==probe.resolution &&
                Shader.GetGlobalVector("_CabinProbe").w==1,"completed cabin cubemap reaches the ship shaders");
        }

        static void CheckBootClips()
        {
            var bank=new System.Collections.Generic.HashSet<AudioClip>();
            foreach(string surface in new[]{"Cabin","Ramp","Gravel","Grass","Soil","Mud","Rock","Snow","Shallow"})
            for(int variation=1;variation<=4;variation++)
            {
                string name=surface+variation;
                var clip=Resources.Load<AudioClip>("Footsteps/"+name);
                if(!clip || !bank.Add(clip) || clip.channels!=1 || clip.samples==0 || clip.loadState==AudioDataLoadState.Failed)
                    throw new InvalidOperationException($"Missing or unusable boot recording {name}");
            }
            Check(bank.Count==36,"four distinct boot samples loaded for each walking surface");
            Check(Instruments.SoundName("Cabin2")=="Footstep deck 2" && Instruments.SoundName("ScuffHard1")=="Scuff hard 1" &&
                Instruments.SoundName("Snow")=="Blowing snow" && Instruments.SoundName("Snow3")=="Footstep snow 3","sounds have readable names");
        }

        // A line that passes the viewer must keep the part that is in view.
        static void CheckCut()
        {
            var cut=typeof(Instruments).GetMethod("Cut",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
            var lens=Matrix4x4.Perspective(66,1.6f,.1f,1000)*Matrix4x4.Scale(new Vector3(1,1,-1));
            bool Cut(Vector3 a,Vector3 b,out Vector2 p,out Vector2 q)
            {
                Vector4 Clip(Vector3 v)=>lens*new Vector4(v.x,v.y,v.z,1);
                var parts=new object[]{Clip(a),Clip(b),1280f,800f,null,null};
                bool seen=(bool)cut.Invoke(null,parts);
                p=(Vector2)parts[4];
                q=(Vector2)parts[5];
                return seen;
            }
            bool Inside(Vector2 v)=>v.x is >=-.5f and <=1280.5f && v.y is >=-.5f and <=800.5f;
            Check(Cut(new(0,-1.65f,-2),new(0,-1.65f,6),out var near,out var far) && Inside(near) && Inside(far) &&
                near.y>799 && far.y is >500 and <600,"a route that starts behind the viewer is drawn from the edge of the screen");
            Check(!Cut(new(0,0,-1),new(0,0,-5),out _,out _) && !Cut(new(40,0,5),new(40,0,9),out _,out _) &&
                !Cut(new(float.NaN,0,5),new(0,0,5),out _,out _),"lines out of view cost nothing");
        }

        static IEnumerator CheckWeatherMix(Expedition e)
        {
            var mix=e.weather.StormSound;
            var loops=new[]{mix.Wind,mix.Rain};
            static AudioClip Load(string name) => Resources.Load<AudioClip>("Storm/"+name);
            var wind=Load("Air");
            var rain=Load("Rain");
            var gust=Load("Gust");
            var thunder=Array.ConvertAll(new[]{"ThunderNear","ThunderNear2","ThunderNear3",
                "ThunderRoll","ThunderRoll2","ThunderRoll3","ThunderFar","ThunderFar2","ThunderFar3"},Load);
            static bool Loaded(AudioClip clip) => clip && clip.samples>0 && clip.loadState!=AudioDataLoadState.Failed;
            var sources=e.weather.GetComponentsInChildren<AudioSource>();
            AudioSource ShipLoop(string name)
            {
                var clip=Resources.Load<AudioClip>("Ship/"+name);
                var voice=Array.Find(sources,v=>v.clip==clip && v.loop && v.spatialBlend==1);
                Check(Loaded(clip) && voice && voice.isActiveAndEnabled,$"{name} has a spatial loop on the ship");
                return voice;
            }
            var glass=ShipLoop("RainGlass");
            var supply=ShipLoop("VentSupply");
            var extract=ShipLoop("VentReturn");
            Check(supply.clip!=extract.clip && supply.clip!=wind && extract.clip!=wind && e.weather.fans.volume==0,
                "local ventilation replaces the cabin fan and stays separate from exterior wind");
            var natural=new System.Collections.Generic.HashSet<AudioClip>();
            foreach(var species in new[]{"Reedhart","Sailback","Tidecrown","Frostback","Glassfin","Veilray","Ridgewhale"})
            {
                foreach(var state in new[]{"Graze","Care","Alarm","Pain"})
                {
                    var clip=Resources.Load<AudioClip>("Fauna/"+species+state);
                    Check(Loaded(clip) && natural.Add(clip),$"{species} {state} has a distinct spatial call");
                }
            }
            Check(Loaded(Resources.Load<AudioClip>("Fauna/Hoof")),"moving herds have a footfall recording");
            // Use slant distance in deck space, independent of the local terrain elevation.
            float CallAt(float metres,float exposure) =>
                FaunaVoices.Transmission(metres*metres,48,exposure);
            Check(CallAt(59,0)==0 && CallAt(59,1)==0 && CallAt(48,1)==0 &&
                CallAt(47,1)>0 && CallAt(47,1)<CallAt(36,1),
                "land calls fade out before a 59 m flyover, including in exterior view");
            Check(CallAt(3,0)>0 && CallAt(3,0)<CallAt(3,.6f) && CallAt(3,.6f)<CallAt(3,1) &&
                CallAt(18,0)==0 && CallAt(18,1)>0,
                "the sealed cabin muffles nearby animals and excludes distant calls");
            Check(FaunaVoices.Transmission(59*59,180,1,true,false,2)==0 &&
                FaunaVoices.Transmission(59*59,180,0,true,true,2)>0,
                "a distant whale carries through the floating hull but not during a flyover");
            foreach(var action in new[]{"GearUp","Crash","Scrape","DriveCrank","TrikeLoad","DroverLoad",
                "TrikeStart","TrikeStop","OxygenLock","OxygenRelease"})
            {
                var clip=Resources.Load<AudioClip>("Flight/"+action);
                Check(Loaded(clip) && clip!=e.sounds.hatchOpen && clip!=e.sounds.hatchClose && natural.Add(clip),
                    $"{action} has a distinct mechanical sound");
            }
            Check(Loaded(wind) && Loaded(rain) && Loaded(gust) && Array.TrueForAll(thunder,Loaded) &&
                new System.Collections.Generic.HashSet<AudioClip>(thunder).Count==thunder.Length,
                "wind, rain, gust and nine distinct thunder recordings load");
            Check(mix.Wind==e.weather.outside && mix.Rain==e.weather.rain &&
                mix.Wind.clip==wind && mix.Rain.clip==rain && glass.clip!=rain &&
                Array.TrueForAll(loops,s=>s.isActiveAndEnabled && s.loop) && !mix.Thunder.loop && !mix.Gust.loop && mix.Gust.clip==gust,
                "weather routes continuous layers separately from gusts and thunder");
            var filter=mix.Wind.GetComponent<AudioLowPassFilter>();
            Check(mix.Exposure==0 && glass.volume>0 && mix.Rain.volume==0,
                $"sealed cabin hears rain on glass {glass.volume:F3} without direct rain");
            // Swift carries up to 4% of steady wind through the hull, even when sealed.
            // Full weather gain gives .62 * .55 * .04 = .01364, filtered at 360 Hz.
            bool swift=e.Hull==ShipType.Swift;
            Check(mix.Wind.volume<=(swift ? .014f : 0) && filter && filter.enabled &&
                filter.cutoffFrequency<(swift ? 361 : 5000),
                $"sealed cabin wind stays muffled (volume {mix.Wind.volume:F4}, cutoff {(filter ? filter.cutoffFrequency : 0):F0} Hz)");
            float weather=e.Settings.weather;
            try
            {
                e.Settings.weather=0;
                // The windscreen loop fades to rest, unlike direct wind and rain.
                yield return new WaitForSeconds(1.1f);
                Check(Array.TrueForAll(loops,s=>s.volume==0) && mix.Thunder.volume==0 && mix.Gust.volume==0 && glass.volume<.001f,
                    "muting weather silences the storm and the rain on glass");
            }
            finally { e.Settings.weather=weather; }
            yield return new WaitForSeconds(.2f);
            Check(glass.volume>0,"restoring weather brings back rain on glass");
            // Advance a single storm separately so a delayed roll is checked
            // against its own discharge, independent of the scene clock.
            var rig=new GameObject("Lightning test");
            var probe=new StormAudio(rig.AddComponent<AudioSource>(),rig.AddComponent<AudioSource>());
            try
            {
                const float dt=1f/60;
                var air=new Squall();
                void Tick(float altitude=0)
                {
                    air.Tick(dt,altitude,Vector3.zero);
                    probe.Tick(air,air.Wind,Vector3.right,1,1,dt);
                }
                for(int i=0;i<30;i++) Tick();
                // Hold the prevailing wind in the lee and vary only the listener's motion.
                probe.Lee=0;
                probe.Motion=4;
                probe.Tick(air,Vector3.right*4,Vector3.right,1,1,dt);
                float breeze=probe.Wind.volume, pan=probe.Wind.panStereo;
                probe.Motion=20;
                probe.Tick(air,Vector3.left*20,Vector3.right,1,1,dt);
                Check(breeze==0 && probe.Wind.volume>0 && pan<0 && probe.Wind.panStereo>0,
                    "a sheltered listener hears rushing air only at speed and its pan follows the flow");
                probe.Lee=1;
                probe.Motion=0;
                for(int i=0;i<60*90 && probe.ThunderDelay<=0;i++) Tick();
                float delay=probe.ThunderDelay;
                int strike=air.Lightning;
                Check(strike>0 && delay>dt && Mathf.Abs(delay-air.Discharge.magnitude/343)<2*dt && probe.ThunderCount==0,
                    $"lightning {strike} precedes thunder by {delay:F2}s");
                int frames=0;
                while(probe.ThunderCount==0 && frames*dt<delay+.1f)
                {
                    Tick();
                    frames++;
                }
                Check(probe.ThunderCount==1 && Array.IndexOf(thunder,probe.Thunder.clip)>=0 &&
                    probe.Thunder.volume>0 && Mathf.Abs(frames*dt-delay)<.05f,
                    $"one audible roll reaches the listener after {frames*dt:F2}s");
                for(int i=0;i<30;i++) Tick();
                Check(probe.ThunderCount==1,"the double flash does not retrigger thunder");
                Tick(145000);
                Check(probe.Wind.volume==0 && probe.Rain.volume==0 && probe.Gust.volume==0 && probe.Thunder.volume==0,
                    "entering vacuum cuts wind, rainfall and thunder");
            }
            finally
            {
                probe.Stop();
                Object.Destroy(rig);
            }
        }

        static IEnumerator Test(Expedition e)
        {
            if(e.Hull!=ShipType.Kestrel && e.Hull!=ShipType.Swift)
            {
                Check(false,$"RunChecks requires Swift or Kestrel, got {e.Hull?.Name}");
                yield break;
            }
            // A graphics-disabled editor has no OS keyboard. Expedition needs
            // an input device from the first tick to stream the landing site.
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)
                Time.captureDeltaTime=1f/60;
            // Unity switches off a keyboard that joins a game in the background,
            // unless focus is ignored before it joins.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            keyboard = InputSystem.AddDevice<Keyboard>();
            yield return new WaitForSeconds(.25f);
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            // A sleeping player stays on the Unity logo until its window is clicked.
            Check(Application.runInBackground,"the game keeps loading behind another window");
            InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            CheckShotNumbers();
            CheckShotHistory();
            CheckShotReport();
            CheckChangeList();
            var faults=Hands.Faults();
            Check(faults.Count==0,"every action has a key and a button on the controller"+string.Join(". ",faults));
            CheckGeneratedStart(e);
            CheckGroundChanges();
            CheckOres(e);
            CheckCrew();
            // That took seconds in a single frame. Let the clocks of the particles
            // pass over it before any rain is falling.
            for(int i=0;i<3;i++) yield return null;
            yield return CheckTitle(e);
            CheckWeatherVolumes();
            CheckBootClips();
            CheckCut();
            var prefs=FlightSettings.Parse("{\"look\":5,\"inverted\":true,\"volume\":-12,\"music\":3}");
            Check(prefs.look==.65f && prefs.inverted && prefs.volume==0 && prefs.music==1 &&
                FlightSettings.Parse("{\"music\":-1}").music==0,"settings restore clamps look, master and music levels independently");
            var defaults=new FlightSettings();
            Check(defaults.look>.23f && defaults.steer,"trackpad sensitivity and mouse steering defaults");
            Check(FlightSettings.Parse("{\"ctrlDescends\":true,\"look\":0.3}").look==.3f,
                "settings saved with the old throttle layout still load");
            yield return CheckLighting(e);
            yield return CheckWeatherMix(e);
            yield return CheckFrameRate(e);
            if(e.Hull==ShipType.Swift)
            {
                Station(e,Expedition.Station.Helm);
                yield return CheckLift(e);
                yield return CheckGo(e);
                CheckBallisticWaterEntry(e);
                CheckEmptyAir(e);
            }
            else yield return CheckKestrel(e);
            CheckTiltedContact(e);
            yield return CheckBoulders(e);
            Station(e,Expedition.Station.Helm);
            // Let the last boulder retire and draw the sky before the moon
            // landing leaves its terrain and impact effects around the camera.
            yield return null;
            if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null)
            {
                CheckCloudLayers(e);
                CheckCloudsPastEdges(e);
            }
            CheckStormExposure(e);
            CheckOrbitalRocks(e);
            CheckMoonFlight(e);
            if(e.EngineOn) e.HelmAction("Engine");
            CheckTerrainWarning(e);
            CheckSweptContact(e);
            e.Local.ManualEntry(144998,1.7,0);
            for(int i=0;i<30;i++) e.Local.Tick(e,Vector3.zero,.001f,e.Rotation);
            Check(e.Local.Position.y<144997.9f,"high-altitude sub-centimetre steps accumulate");
            CheckBurial(e);
            yield return CheckBreakup(e);
            InputSystem.RemoveDevice(keyboard);
            SessionState.SetBool(Running,false);
            Debug.Log("PASS completed");
            EditorApplication.Exit(0);
        }

        // The volume under Tools/Tests/Ground has its own runs with pictures.
        // Here the shared rules must hold beside everything else in the game.
        static void CheckGroundChanges()
        {
            var site=LandingSite.Current;
            double x=site.East+90, z=site.North+40;
            float turf=OceanWorld.Height(x,z);
            GroundLedger.Reset();
            Check(GroundLedger.Count==0 && GroundLedger.Top(x,z,turf)==turf && !GroundLedger.Open(x,z),
                "untouched ground answers from its seed alone");
            Check(!GroundLedger.Submit(new GroundChange(GroundKind.Fill,x,turf,z,default,2)) && GroundLedger.Count==0,
                "a heap of nothing is refused");
            var bite=new GroundChange(GroundKind.Dig,x,turf-1,z,default,1.5f);
            Check(GroundLedger.Submit(bite) && GroundLedger.Count==1 && OceanWorld.Height(x,z)<turf-2.1f,
                $"a stroke opens the ground to {OceanWorld.Height(x,z)-turf:F2} m");
            var heap=new GroundChange(GroundKind.Fill,x,turf+1.2f,z,default,1.8f,added:Matter.Spoil);
            Check(GroundLedger.Submit(heap) && OceanWorld.Height(x,z)>turf+.6f,"spoil fills the hole and stands above it");
            Check(GroundLedger.Submit(bite) && OceanWorld.Height(x,z)<turf-2.1f,"changes apply in their order");
            GroundLedger.Reset();
            Check(OceanWorld.Height(x,z)==turf,"a new session starts on whole ground");
            CheckGroundRules(x,z);
        }

        // What must hold for the shared ground whatever else changes. The
        // slower trials with pictures are in Tools/Tests/Ground.
        static void CheckGroundRules(double x,double z)
        {
            float turf=OceanWorld.Height(x,z);
            int planet=OceanWorld.World;
            static GroundChange Dig(double x,double y,double z,float radius,Unity.Mathematics.float3 run=default) => new(GroundKind.Dig,x,y,z,run,radius);

            // This all happens within one frame, so every bank is still at the
            // start of its slide. A late guest gets the list when it has ended.
            // Both must come to the same bounds and the same opened squares.
            for(int i=0;i<30;i++)
            {
                GroundLedger.Submit(Dig(x+i%6*.7-2,turf-.3f-i*.1f,z+i%5*.8-2,.8f,new Unity.Mathematics.float3(.6f,-.4f,0)));
                if(i%10==9) GroundLedger.Submit(new GroundChange(GroundKind.Fill,x+3,turf+1,z,default,1.4f,added:Matter.Spoil));
            }
            var script=new List<GroundChange>(GroundLedger.Log(planet));
            var open=new HashSet<(int x,int z)>(GroundLedger.Current.open);
            var shapes=new List<GroundOp>(GroundLedger.Current.ops);
            GroundLedger.Reset();
            foreach(var change in script) GroundLedger.Apply(planet,change,true);
            bool same=GroundLedger.Current.open.SetEquals(open);
            for(int i=0;i<shapes.Count;i++)
            {
                var (a,b)=(shapes[i],GroundLedger.Current.ops[i]);
                same&=a.low.Equals(b.low) && a.high.Equals(b.high) && a.side==b.side && a.loose==b.loose && a.top==b.top;
            }
            Check(same,$"{script.Count} strokes in one frame and after the banks have settled decide the same");
            // The cuts start up to 2 m west of centre and run east. Follow
            // the west bank from the outermost cut, beyond the uneven floor.
            float last=OceanWorld.Height(x-2,z);
            Check(last<turf-.45f,$"the settled bank starts {turf-last:F3} m below the turf");
            float maxDrop=float.NegativeInfinity, dropAt=0;
            for(int step=1;step<=35;step++)
            {
                float r=2+step*.2f;
                float y=OceanWorld.Height(x-r,z), drop=last-y;
                if(!float.IsFinite(drop)) { maxDrop=drop; dropAt=r; break; }
                if(drop>maxDrop) { maxDrop=drop; dropAt=r; }
                last=y;
            }
            float turfDelta=OceanWorld.Height(x-12,z)-OceanWorld.IntactHeight(x-12,z);
            Check(Mathf.Abs(turfDelta)<.05f,$"the turf at 12 m differs from intact ground by {turfDelta:F3} m");
            Check(float.IsFinite(maxDrop) && maxDrop<.45f,$"the settled bank drops at most {maxDrop:F3} m per 0.2 m at {dropAt:F1} m");
            GroundLedger.Reset();

            // A bore in rock leaves the turf alone, however long it is.
            GroundLedger.Submit(Dig(x,turf-40,z,1.4f,new Unity.Mathematics.float3(6,0,0)));
            Check(GroundLedger.Current.ops[0].side==0 && GroundLedger.Current.open.Count==0 && GroundLedger.Current.chunks.Count<=12,
                $"a gallery 40 m down wakes {GroundLedger.Current.chunks.Count} chunks and no turf");
            // Another world's strokes must not take the plants of this one.
            int other=(planet+1)%OceanWorld.WorldCount;
            GroundLedger.Apply(other,Dig(x,OceanWorld.IntactHeight(other,x,z,0)-.5,z,1),true);
            bool bare=true;
            foreach(var node in GroundLedger.For(other).nodes.Values) bare&=node.cover.Equals(Unity.Mathematics.float4.zero);
            GroundLedger.Arrive(GroundLedger.For(other));
            Check(bare && GroundLedger.For(other).nodes.Count==0 && GroundLedger.For(other).open.Count>0,"a stroke on another world paints nothing until somebody arrives there");
            GroundLedger.Reset();

            var first=GroundJudge.Now(planet,Dig(x,turf-.6,z,.8f));
            Check(first.Volume>.8f && GroundJudge.Now(planet,Dig(x,turf-.6,z,.8f)).Volume==0 && GroundLedger.Count<=5,
                $"a bite frees {first.Volume:F2} m3 once and nothing the second time");
            GroundLedger.Reset();
            for(int i=0;i<20;i++) GroundJudge.Now(planet,GroundJudge.Heap(x,OceanWorld.Height(x,z),z,1,0,0,0));
            float crest=OceanWorld.Height(x,z)-turf;
            Check(crest>1 && crest<2.2f,$"20 m3 poured on one spot stand {crest:F2} m high");
            GroundLedger.Reset();

            var peak=Dig(x,4770.25,z,1);
            Check(peak.Valid && Mathf.Abs(peak.Y-4770.25f)<.006f && !Dig(x,25000,z,1).Valid && !Dig(x,0,z,1,new Unity.Mathematics.float3(400,0,0)).Valid,
                "the record holds a mountain top and refuses what does not fit");
            CheckWorkedPlace(planet,x,z,turf,Dig);
            var eye=new Unity.Mathematics.double3(x,turf+1.6,z);
            bool Reach(double east,double height,float radius,Unity.Mathematics.float3 run=default) => GroundTool.Allowed(Dig(east,height,z,radius,run),eye,0);
            Check(Reach(x+2,turf,.8f) && !Reach(x+40,turf,.8f) && !Reach(x+1,turf-200,.8f) && !Reach(x+2,turf,2) &&
                !Reach(x+2,turf,.8f,new Unity.Mathematics.float3(9,0,0)),"a guest digs within reach of his own tool only");
            var pour=GroundJudge.Heap(x+2,turf,z,.6f,0,0,0);
            Check(GroundTool.Allowed(pour,eye,1) && !GroundTool.Allowed(pour,eye,.2f),"a guest pours what he has dug");
        }

        // Hulls and cutters in one place. One order holds both, and the ground
        // that follows from it is the same when it is read again.
        static void CheckWorkedPlace(int planet,double x,double z,float turf,Func<double,double,double,float,Unity.Mathematics.float3,GroundChange> dig)
        {
            GroundStroke Hull(GroundStroke.Op op,double east,double north,float depth,float radius) =>
                new(op,planet,east,north,depth,radius,Vector2.up,4,1,.8f,5,0);
            // A hull that comes down on the floor of a pit goes through that floor.
            for(int i=0;i<4;i++) GroundLedger.Submit(dig(x-3+2*i,turf-1.5,z,2.2f,new Unity.Mathematics.float3(0,-1.5f,0)));
            float floor=OceanWorld.Height(x,z), rim=OceanWorld.Height(x+9,z);
            Check(ImpactField.Lay(planet,Hull(GroundStroke.Op.Pit,x,z,2,4))==ImpactField.Laid.Done && OceanWorld.Height(x,z)<floor-1.7f,
                $"a hull takes the floor of a pit from {turf-floor:F1} m to {turf-OceanWorld.Height(x,z):F1} m");
            // A tunnel that nobody can see from above lies open once a crater reaches it.
            double y=turf-7, far=z+40;
            GroundLedger.Submit(dig(x-4,y,far,1.5f,new Unity.Mathematics.float3(8,0,0)));
            bool hidden=!GroundLedger.Open(x,far) && GroundLedger.Cover(x,(float)y,far)>3;
            ImpactField.Lay(planet,Hull(GroundStroke.Op.Pit,x,far+2,6.4f,6));
            Check(hidden && GroundLedger.Open(x,far) && OceanWorld.Height(x,far)<y-1.2,"a crater breaks into the tunnel below it and one looks down to its floor");
            // The hull leaves, and with it the soil that stood in its place.
            double side=x+40;
            ImpactField.Lay(planet,Hull(GroundStroke.Op.Press,side,z,5,3));
            for(int i=-1;i<=1;i+=2) for(int k=0;k<4;k++)
                GroundLedger.Submit(dig(side+4.4*i,turf-1-k*1.5,z-6,1.6f,new Unity.Mathematics.float3(0,0,10)));
            float core=OceanWorld.Height(side,z-2);
            ImpactField.TryPress(planet,side,z,2,out var press);
            ImpactField.Lay(planet,press.Vacate(planet));
            Check(OceanWorld.Height(side,z-2)<core-3.5f,$"no core stays behind where a hull was dug out, {core-OceanWorld.Height(side,z-2):F1} m lower");

            // Without the two seconds in which fresh banks slide, since all of
            // this happens within one frame.
            float[] Heights()
            {
                var heights=new float[3*60*60];
                for(int i=0;i<heights.Length;i++)
                {
                    int part=i/3600, n=i%3600;
                    double e=(part==2?side:x)-15+n%60*.5, k=(part==1?far:z)-15+n/60*.5;
                    if(!GroundLedger.TryField(e,k,out var field)) { heights[i]=OceanWorld.Height(e,k); continue; }
                    field.rest=true;
                    heights[i]=field.Ask(GroundField.Query.Top,e,k);
                }
                return heights;
            }
            var before=Heights();
            var open=new HashSet<(int x,int z)>(GroundLedger.Current.open);
            var shapes=new List<GroundOp>(GroundLedger.Current.ops);
            int records=GroundLog.Order.Count;
            string saved=GroundLog.Capture();
            GroundLog.Restore(saved);
            bool same=GroundLedger.Current.open.SetEquals(open) && shapes.Count==GroundLedger.Current.ops.Count && GroundLog.Capture()==saved;
            for(int i=0;i<shapes.Count && same;i++)
            {
                var (a,b)=(shapes[i],GroundLedger.Current.ops[i]);
                same=a.low.Equals(b.low) && a.high.Equals(b.high) && a.side==b.side && a.loose==b.loose && a.top==b.top;
            }
            var after=Heights();
            int moved=0;
            for(int i=0;i<after.Length;i++) if(after[i]!=before[i]) moved++;
            Check(same && moved==0,$"{records} records of hulls and cutters give the same ground again, {moved} of {after.Length} heights differ");
            GroundLog.Reset();
            Check(ImpactField.Count==0 && GroundLedger.Count==0 && GroundLog.Order.Count==0,"one new start clears both");
        }

        // Ore is a function of seed and place. Nothing is stored, so every
        // machine has to find the same bodies from wherever it asks.
        static void CheckOres(Expedition game)
        {
            double R=OceanWorld.RadiusOf(3);
            var near=new System.Collections.Generic.List<Lode>();
            var far=new System.Collections.Generic.List<Lode>();
            bool same=true;
            int shared=0;
            foreach(var (x,z) in new[]{(4000.0,Math.PI*R-20),(4000.0,20-Math.PI*R),(1.49*R,9000.0),(-1.2*R,2e6),(35000.0,-51000.0)})
            for(int k=0;k<40;k++)
            {
                double px=x+k*700, pz=z;
                Strata.Near(3,px,pz,300,near);
                Strata.Near(3,px+190,pz+250,900,far);
                foreach(var a in near)
                {
                    int hits=0;
                    foreach(var b in far)
                        if(a.seed==b.seed && a.x==b.x && Math.Abs(a.z-b.z)<.001 && a.y==b.y && a.ore==b.ore && a.rich==b.rich) hits++;
                    same&=hits==1;
                    shared++;
                }
            }
            Check(same && shared>100,$"{shared} ore bodies are the same from two places, across the date line and near a pole");

            var random=new System.Random(12);
            for(int world=0;world<OceanWorld.PlanetCount;world++)
            {
                R=OceanWorld.RadiusOf(world);
                var seen=new System.Collections.Generic.HashSet<Matter>();
                int shown=0, land=0, tips=0, rooted=0, spots=0, named=0;
                for(int t=0;t<9000 && land<420;t++)
                {
                    double x=(random.NextDouble()-.5)*2.4*R, z=(random.NextDouble()-.5)*2*Math.PI*R;
                    if(OceanWorld.IntactHeight(world,x,z,1000)<4) continue;
                    land++;
                    Strata.Near(world,x,z,2000,near);
                    foreach(var lode in near)
                    {
                        seen.Add(lode.ore);
                        double dx=lode.x-x, dz=lode.z-z;
                        for(int k=0;k<6;k++)
                        {
                            // Whatever the scanner names is there. Whatever it leaves
                            // out does not lie bare.
                            double px=lode.x+(random.NextDouble()-.5)*lode.Girth, pz=lode.z+(random.NextDouble()-.5)*lode.Girth;
                            float y=OceanWorld.IntactHeight(world,px,pz,0);
                            if(y<.5f || Strata.Sanded(world,px,pz)) continue;
                            bool bare=lode.Holds(new((float)(px-lode.x),y-.1f-lode.y,(float)(pz-lode.z)),.1f);
                            if(!bare) continue;
                            spots++;
                            if(lode.show>0 && Strata.Identify(world,px,pz,y,out float grade)>=Matter.Quartz && grade>=0) named++;
                        }
                        if(lode.show<1 || dx*dx+dz*dz>2000*2000) continue;
                        shown++;
                        if(lode.form==Form.Blanket || lode.reach>200) continue;
                        // Look for the tip along the middle of the body, then dig below it.
                        lode.Axes(out _,out var dip);
                        bool tip=false, deep=false;
                        var way=lode.form==Form.Sheet?dip*lode.down:lode.form==Form.Pod?-lode.Crown():new(0,-lode.down,0);
                        for(float v=-1;v<=1;v+=.02f)
                        {
                            var p=way*v;
                            if(lode.form==Form.Sheet) p-=lode.normal*lode.Across(p,out _);
                            float above=lode.y+p.y-OceanWorld.IntactHeight(world,lode.x+p.x,lode.z+p.z,0);
                            if(!lode.Holds(p,-above)) continue;
                            tip|=above>-2;
                            deep|=above<-3;
                        }
                        tips++;
                        if(tip && (deep || lode.form!=Form.Sheet)) rooted++;
                    }
                }
                // Camps of the rarest ores lie far apart. Look until each has turned up.
                bool Missing()
                {
                    for(var ore=Matter.Quartz;ore<=Matter.Diamond;ore++)
                        if(ore is not (Matter.Titanium or Matter.Platinum) && Ore.Recipe(world,ore)>0 && !seen.Contains(ore)) return true;
                    return false;
                }
                for(int t=0;t<60000 && Missing();t++)
                {
                    double x=(random.NextDouble()-.5)*2.4*R, z=(random.NextDouble()-.5)*2*Math.PI*R;
                    if(OceanWorld.IntactHeight(world,x,z,1000)<4) continue;
                    Strata.Near(world,x,z,600,near);
                    foreach(var lode in near) seen.Add(lode.ore);
                }
                bool complete=true;
                string wrong="";
                for(var ore=Matter.Quartz;ore<=Matter.Diamond;ore++)
                {
                    if(ore is Matter.Titanium or Matter.Platinum) continue;
                    bool can=Ore.Recipe(world,ore)>0;
                    if(can!=seen.Contains(ore)) { complete=false; wrong+=" "+ore; }
                }
                string name=OceanWorld.Name(world);
                Check(complete,$"{name} has the ores of its recipe and no other{wrong}");
                float rate=shown/(land*Mathf.PI*4);
                Check(rate is >1 and <3.2f,$"{name} shows {rate:F2} outcrops in a square kilometre");
                Check(rooted>=tips*.93f,$"{rooted} of {tips} showings on {name} reach the surface and go on below it");
                Check(spots>200 && named>=spots*.995f,$"the scanner names ore at {named} of {spots} spots where it lies bare on {name}");
            }

            // The answer for a miner and the stain on the turf name one body.
            Strata.Near(0,0,0,1,near);
            int agreed=0, asked=0;
            for(int t=0;t<4000 && asked<60;t++)
            {
                double x=(random.NextDouble()-.5)*R, z=(random.NextDouble()-.5)*4*R;
                float y=OceanWorld.IntactHeight(0,x,z,0);
                if(y<5) continue;
                Strata.Near(0,x,z,250,near);
                foreach(var lode in near)
                {
                    if(lode.form!=Form.Sheet || lode.show<1 || lode.reach>200) continue;
                    lode.Axes(out _,out var dip);
                    var p=dip*(-.3f*lode.down);
                    p-=lode.normal*lode.Across(p,out float thickness);
                    float surface=OceanWorld.IntactHeight(0,lode.x+p.x,lode.z+p.z,0), depth=surface-lode.y-p.y;
                    if(thickness<.1f || depth<1) continue;
                    var one=new Unity.Collections.NativeArray<Lode>(1,Unity.Collections.Allocator.Temp);
                    one[0]=lode;
                    asked++;
                    if(Lode.At(lode.x+p.x,lode.y+p.y,lode.z+p.z,surface,surface-.8f,false,0,one,out float grade)==lode.ore && grade>=0 &&
                        Lode.At(lode.x+p.x,surface-.4f,lode.z+p.z,surface,surface-.8f,false,0,one,out _)==Matter.Soil &&
                        Lode.At(lode.x+p.x,lode.y+p.y,lode.z+p.z,surface,surface-.8f,true,0,one,out _)==Matter.Spoil) agreed++;
                    one.Dispose();
                }
            }
            Check(asked>=40 && agreed==asked,$"{agreed} of {asked} strokes into a vein bring up its own ore, soil lies on top and spoil is spent");
            var none=new Unity.Collections.NativeArray<Lode>(0,Unity.Collections.Allocator.Temp);
            Check(Lode.At(0,1,0,1.5f,.4f,false,0,none,out float black,.9f)==Matter.Titanium && black>.2f &&
                Lode.At(0,1,0,1.5f,.4f,false,0,none,out _)==Matter.Soil,"black sand pays where the surf has sorted it and nowhere else");
            none.Dispose();
            foreach(var (sound,said) in ReefChecks.Room(game)) Check(sound,said);
            foreach(var (sound,said) in ReefChecks.Holes()) Check(sound,said);
            foreach(var r in ReefChecks.Stand(game,10))
                Check(r.blocks>10 && r.worst<=.05f && r.strays==0 && r.adrift==0,
                    $"{r.blocks} blocks at {r.outcrops} outcrops of {r.ore} stand on the ground and on their ore, highest foot {r.worst:F2} m, {r.strays} strays, {r.adrift} of {r.stones} loose stones in the air");
        }

        // Belt, anchorage and touchdown at a fifth of the weakest planet's pull.
        static void CheckMoonFlight(Expedition e)
        {
            const int moon=OceanWorld.PlanetCount;
            var clock=BinarySystem.Time;
            int world=OceanWorld.World;
            var saved=e.Path;
            var attitude=e.Rotation;
            try
            {
                MoonChecks.Belt(e,Check);
                BinarySystem.Reset();
                OceanWorld.World=moon;
                e.StopTurn(Quaternion.identity);

                // Fall two metres, then come down far too hard.
                double x=0,z=0;
                bool found=false;
                for(int i=0;i<60000 && !found;i++)
                {
                    x=Math.Round(Math.Cos(i*2.39996)*(40+i*.5)/4)*4;
                    z=Math.Round(Math.Sin(i*2.39996)*(40+i*.5)/4)*4;
                    found=true;
                    for(int dx=-12;dx<=12 && found;dx+=4)
                    for(int dz=-16;dz<=16 && found;dz+=4)
                        found=OceanWorld.TryLand(x+dx,z+dz,out _,out var up) && up.y>.9993f;
                }
                Check(found,"moon has level ground near its meridian");
                OceanWorld.TryLand(x,z,out float deck,out _);
                int scars=ImpactField.Count;
                float dt=1f/60,took=0;
                e.Local.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,deck+2,Vector3.zero);
                for(;took<12 && e.Local.Active;took+=dt)
                {
                    e.weather.Simulate(e,dt);
                    e.Local.Tick(e,Vector3.zero,dt,e.Rotation);
                }
                Check(!e.Local.Active && !e.Afloat && e.damage.LegsIntact==4 && took is >2.4f and <6,
                    $"a two metre drop on the moon takes {took:F2} s and the gear holds");
                Check(ImpactField.Count==scars,"a gentle landing leaves the regolith intact");
                e.Local.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,deck+3,new Vector3(30,-28,0));
                for(int i=0;i<60 && ImpactField.Count==scars;i++)
                {
                    e.weather.Simulate(e,dt);
                    e.Local.Tick(e,Vector3.zero,dt,e.Rotation);
                }
                Check(ImpactField.Count>scars,"a hard landing digs into the regolith");
            }
            finally
            {
                e.damage.Service();
                BinarySystem.Reset(clock);
                typeof(Expedition).GetProperty("Path").SetValue(e,saved);
                typeof(Expedition).GetProperty("InOrbit").SetValue(e,false);
                OceanWorld.World=world;
                e.StopTurn(attitude);
                ImpactField.Reset();
                e.Debris.Draw(e);
            }
        }

        // Offscreen readback catches blown-out cloud layers and the magenta
        // error shader even when motion, physics and input all pass.
        static void CheckCloudLayers(Expedition e)
        {
            const int width=256,height=144;
            var c=e.eyes;
            var prior=(c.targetTexture,c.transform.position,c.transform.rotation,RenderTexture.active,OceanWorld.World);
            var target=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var frame=new Texture2D(width,height,TextureFormat.RGBA32,false);
            try
            {
                c.targetTexture=target;
                c.transform.SetPositionAndRotation(new(0,8,0),Quaternion.identity);
                foreach(int world in new[]{0,1})
                {
                    OceanWorld.World=world;
                    e.Local.ManualEntry(0,Math.PI,80,Vector3.zero);
                    e.weather.Simulate(e,1f/60);
                    var night=SolarSystem.Observe(e);
                    float dark=e.weather.daylight.intensity;
                    e.Local.ManualEntry(0,0,80,Vector3.zero);
                    e.weather.Simulate(e,1f/60);
                    var day=SolarSystem.Observe(e);
                    Check(night.Flux==0 && day.Flux>0 && e.weather.daylight.intensity>dark &&
                        Vector3.Dot(e.Rotation*e.weather.daylight.transform.forward,-day.Direction)>.999f,
                        $"{e.Route.Origin} day and night track the physical sun, light {dark:F2} to {e.weather.daylight.intensity:F2}");
                    foreach(int altitude in new[]{390,639,641,870,1150,1500,1850,2200,2600,4550})
                    {
                        e.Local.ManualEntry(altitude,.017,0);
                        e.weather.Simulate(e,1f/60);
                        c.Render();
                        RenderTexture.active=target;
                        frame.ReadPixels(new Rect(0,0,width,height),0,0);
                        frame.Apply();
                        int white=0,magenta=0;
                        long light=0;
                        foreach(var pixel in frame.GetRawTextureData<Color32>())
                        {
                            if(pixel.r>244 && pixel.g>244 && pixel.b>244) white++;
                            if(pixel.r>240 && pixel.g<12 && pixel.b>240) magenta++;
                            light+=pixel.g;
                        }
                        int mean=(int)(light/(width*height));
                        Check(magenta==0 && white<width*height/10 && mean>4 && mean<225,
                            $"{e.Route.Origin} cloud layer {altitude} m, mean green {mean}, clipped {white}, shader errors {magenta}");
                    }
                }
            }
            finally
            {
                OceanWorld.World=prior.World;
                c.targetTexture=prior.targetTexture;
                c.transform.SetPositionAndRotation(prior.position,prior.rotation);
                RenderTexture.active=prior.active;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(frame);
            }
        }

        // Fly past clouds while a pillar crosses the view, at every size that
        // RenderScale draws. What it uncovers has to be the sky as it is marched
        // at full size without any memory. Once a smaller image cut the shape of
        // the ship out of the clouds, a little to the side of the ship.
        static void CheckCloudsPastEdges(Expedition e)
        {
            const int width=640,block=20,frames=24;
            const double east=2679.93, north=40040.55; // Metres, as the clouds are laid out
            var c=e.eyes;
            var pipeline=UniversalRenderPipeline.asset;
            var march=typeof(Weather).GetField("clouds",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(e.weather);
            var drawn=march.GetType().GetField("rendered",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
            var air=e.weather.Airflow;
            var prior=(c.targetTexture,c.transform.position,c.transform.rotation,RenderTexture.active,OceanWorld.World,e.Rotation,
                e.Latitude,e.SurfaceAngle,e.Local.Position.y,e.Local.Velocity,air.Seconds,BinarySystem.Time,pipeline.renderScale);
            var target=RenderTexture.GetTemporary(width,360,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var image=new Texture2D(width,360,TextureFormat.RGBA32,false);
            var pillar=GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
            pillar.localScale=new Vector3(.35f,9,.1f);
            var forward=Quaternion.Euler(-16,0,0);
            void Fly(int i,float height,float speed,float climb)
            {
                float t=(i-frames)/60f;
                e.Local.ManualEntry(east/OceanWorld.Radius,(north+speed*t)/OceanWorld.Radius,height+climb*t,Vector3.zero);
                e.weather.Simulate(e,1f/60);
                pillar.SetPositionAndRotation(c.transform.position+forward*new Vector3(3*t+.4f,0,3),forward);
                c.Render();
            }
            // Steps between neighbours, without the edges of the pillar.
            float Detail(Color32[] picture)
            {
                float sum=0;
                for(int i=2;i<picture.Length;i++) if(i%width>1 && Mathf.Abs(picture[i].r-picture[i-2].r) is var step and <30) sum+=step;
                return sum;
            }
            Color32[] Read()
            {
                RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,width,360),0,0);
                return image.GetPixels32();
            }
            // The end of a flight as it is drawn, and again at full size without a past.
            (Color32[] live,Color32[] still) Both(float scale,float height,float speed,float climb)
            {
                RenderScale.Apply(pipeline,scale);
                air.Seek(66657,height,OceanWorld.Point(east/OceanWorld.Radius,north/OceanWorld.Radius));
                for(int i=0;i<=frames;i++) Fly(i,height,speed,climb);
                var live=Read();
                RenderScale.Apply(pipeline,1);
                drawn.SetValue(march,-10);
                for(int i=0;i<frames;i++) c.Render();
                return (live,Read());
            }
            try
            {
                OceanWorld.World=0;
                BinarySystem.Reset(64.58);
                e.StopTurn(Quaternion.identity);
                c.targetTexture=target;
                c.transform.SetPositionAndRotation(new(0,8,0),forward);
                // A jump across the world draws the weather map anew in one go.
                // Else it is renewed over many frames.
                air.Seek(66657,620,OceanWorld.Point(east/OceanWorld.Radius,north/OceanWorld.Radius));
                e.Local.ManualEntry(0,2,620,Vector3.zero);
                e.weather.Simulate(e,1f/60);
                foreach(float speed in new[]{0f,600,2000})
                foreach(float scale in new[]{1f,.88f,.7f})
                {
                    var (live,still)=Both(scale,620,speed,speed/3);
                    int off=0, clouds=0, count=0;
                    for(int y=0;y<image.height;y+=block)
                    for(int x=0;x<width;x+=block,count++)
                    {
                        int sum=0, low=255, high=0;
                        for(int v=y;v<y+block;v++)
                        for(int u=x;u<x+block;u++)
                        {
                            var (a,b)=(live[v*width+u],still[v*width+u]);
                            sum+=a.r-b.r+a.g-b.g+a.b-b.b;
                            low=Mathf.Min(low,b.r);
                            high=Mathf.Max(high,b.r);
                        }
                        if(Mathf.Abs(sum)>12*3*block*block) off++;
                        if(high-low>24) clouds++;
                    }
                    Check(clouds>count/5 && off<=count/50,
                        $"clouds past a moving pillar at {speed:F0} m/s and {100*scale:F0}% size stray in {off} of {count} blocks, {clouds} hold detail");
                    if(speed>0 || scale==1) continue;
                    // The first frame after a change of size is as sharp as the ones
                    // that follow. It used to forget the sky and blur it at a stroke.
                    RenderScale.Apply(pipeline,scale);
                    c.Render();
                    float sharp=Detail(Read())/Detail(live);
                    Check(sharp>.93f,$"the sky keeps {100*sharp:F0}% of its detail in the frame that first draws at {100*scale:F0}% size");
                }
                // On the way down from orbit nothing of the planet may hang in the
                // black above it. How coarse a far cloud is drawn goes by the window,
                // or fields of heaps would melt together when the size steps.
                forward=Quaternion.Euler(12,0,0);
                c.transform.rotation=forward;
                float grain=0;
                foreach(float scale in new[]{1f,.7f})
                {
                    RenderScale.Apply(pipeline,scale);
                    c.Render();
                    float seen=((Material)march.GetType().GetField("material",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(march)).GetVector("_CloudPattern").w;
                    if(scale==1) grain=seen;
                    var (live,still)=Both(scale,50000,1400,-3000);
                    int ghosts=0, dark=0, count=0;
                    // Only the top of the picture, above the trees round the ship.
                    for(int y=13*block;y<image.height;y+=block)
                    for(int x=0;x<width;x+=block,count++)
                    {
                        int was=0, now=0;
                        for(int v=y;v<y+block;v++)
                        for(int u=x;u<x+block;u++)
                        {
                            var (a,b)=(live[v*width+u],still[v*width+u]);
                            now+=a.r+a.g+a.b;
                            was+=b.r+b.g+b.b;
                        }
                        if(was<30*3*block*block) { dark++; if(now-was>2*3*block*block) ghosts++; }
                    }
                    Check(dark>count/2 && ghosts<=dark/50,$"in a fall from orbit at {100*scale:F0}% size {ghosts} of {dark} dark blocks of space hold a ghost");
                    Check(grain>0 && Mathf.Approximately(seen,grain),$"clouds at {100*scale:F0}% size are drawn for a pixel {1000*seen:F2} mrad wide");
                }
            }
            finally
            {
                RenderScale.Apply(pipeline,prior.renderScale);
                OceanWorld.World=prior.World;
                BinarySystem.Reset(prior.Time);
                e.StopTurn(prior.Rotation);
                e.Local.ManualEntry(prior.Latitude,prior.SurfaceAngle,prior.y,prior.Velocity);
                air.Seek(prior.Seconds,prior.y,OceanWorld.Point(prior.Latitude,prior.SurfaceAngle));
                c.targetTexture=prior.targetTexture;
                c.transform.SetPositionAndRotation(prior.position,prior.rotation);
                RenderTexture.active=prior.active;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pillar.gameObject);
                Object.Destroy(image);
            }
        }


        static void CheckStormExposure(Expedition e)
        {
            var air=e.weather.Airflow;
            var field=e.weather.GetComponent<FloraField>();
            var exposure=e.Exposure;
            int world=OceanWorld.World;
            float clock=air.Seconds;
            static Vector3 Point(double x,double z) =>
                OceanWorld.Point(x/OceanWorld.Radius,z/OceanWorld.Radius);
            try
            {
                OceanWorld.World=OchreStorms.World;
                var storm=OchreStorms.Hurricane(0,0);
                var eye=OchreStorms.At(storm.East,storm.North,0);
                var wall=OchreStorms.At(storm.East+storm.EyeRadius,storm.North,0);
                Check(eye.Eye>.95f && eye.Wind.magnitude<1 && wall.Wind.magnitude>45 &&
                    wall.Acid>.5f && wall.Hurricane>.6f && eye.PressureDrop>wall.PressureDrop,
                    $"Ochre storm eye stays calm, eyewall wind {wall.Wind.magnitude:F1} m/s, acid {wall.Acid:P0}");
                var funnel=OchreStorms.Tornado(0,0);
                double x=funnel.East+funnel.Radius,z=funnel.North;
                var core=OchreStorms.At(funnel.East,z,0);
                var edge=OchreStorms.At(x,z,0);
                Check(core.Wind.y>20 && edge.Wind.magnitude>95 && edge.Tornado>.65f &&
                    Math.Abs(OchreStorms.Tornado(0,30).North-z)>1,
                    $"moving tornado lifts at {core.Wind.y:F1} m/s and rotates at {edge.Wind.magnitude:F1} m/s");
                var deck=OceanWorld.Height(x,z)-LandingGear.Feet[0].y;
                e.StopTurn(Quaternion.identity);
                Station(e,Expedition.Station.Helm);
                e.Local.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,deck,Vector3.zero);
                air.Seek(0,deck,Point(x,z));
                for(int i=0;i<35;i++)
                {
                    e.weather.Simulate(e,1f/60);
                    field.Refresh(false);
                }
                field.Refresh(true);
                Physics.SyncTransforms();
                float before=e.damage.Integrity;
                for(int i=0;i<20;i++)
                {
                    e.weather.Simulate(e,.1f);
                    exposure.Tick(e,.1f);
                }
                Check(exposure.HullAcid>.1f && exposure.Sheltered && exposure.SuitDose==0 &&
                    exposure.SuitDrain==0 && e.damage.Integrity<before && e.damage.CanSeal,
                    $"storm abrades {before-e.damage.Integrity:F2}% hull while the pilot stays sheltered");
                Station(e,Expedition.Station.Walking);
                e.GetComponent<CharacterController>().enabled=false;
                var wind=Vector3.ProjectOnPlane(air.Wind,Vector3.up);
                // The tiles have moved with the ship since the last physics step.
                Physics.SyncTransforms();
                var site=-wind.normalized*18;
                var ground=Array.Find(Physics.RaycastAll(site+Vector3.up*12,Vector3.down,24),
                    hit=>hit.collider.name=="Ocean island");
                Check(ground.collider,"exposed walker has physical terrain upwind of the hull");
                e.transform.position=ground.point+Vector3.up*.035f;
                e.weather.Simulate(e,1f/60);
                for(int i=0;i<5;i++) e.weather.Simulate(e,.1f);
                var sound=e.weather.StormSound;
                float patter=e.weather.Surroundings.Level(Soundscape.Layer.Helmet);
                Check(sound.Exposure==1 && (sound.Helmet==1 ? patter : sound.Rain.volume)>0,
                    $"listener outside is fully exposed to rainfall, open {sound.Rain.volume:F3}, on the helmet {patter:F3}, visor {sound.Helmet:F2}");
                for(int i=0;i<50;i++) exposure.Tick(e,.1f);
                float reserve=e.SuitSeconds;
                e.LifeSupport(.5f);
                float used=reserve-e.SuitSeconds;
                Check(e.Outside && !exposure.Sheltered && exposure.Acid>0 && exposure.SuitDose>0 &&
                    exposure.WindLoad.sqrMagnitude>0 && exposure.SuitDrain>0 && used>.5f &&
                    Mathf.Abs(used-.5f*(1+exposure.SuitDrain))<.01f,
                    $"unprotected suit takes {exposure.Acid:P0} acid and spends {used:F2} s of oxygen in half a second");
                // Hold this same exposed storm sample while the controller
                // settles on the actual ground. Neither the feet nor the
                // collision capsule should travel without input.
                e.Feet.Reset();
                Physics.SyncTransforms();
                for(int i=0;i<30;i++) e.Feet.Walk(e.Hands,1f/60,false);
                var planted=e.transform.position;
                int contacts=e.Feet.Contacts;
                float worst=0;
                for(int i=0;i<120;i++)
                {
                    e.Feet.Walk(e.Hands,1f/60,false);
                    worst=Mathf.Max(worst,Vector3.ProjectOnPlane(e.transform.position-planted,e.transform.up).magnitude);
                }
                Check(e.Outside && e.Feet.Grounded && exposure.WindLoad.sqrMagnitude>0 &&
                    e.Feet.Contacts==contacts && worst<.01f,
                    $"exposed boots hold for two seconds in tornado wind, lateral travel {worst:F4} m");
                float dose=exposure.SuitDose;
                Station(e,Expedition.Station.Helm);
                e.weather.Simulate(e,1f/60);
                exposure.Tick(e,.1f);
                Check(exposure.Sheltered && exposure.SuitDrain==0 && exposure.SuitDose<dose && exposure.WindLoad==Vector3.zero,
                    "returning to the cabin stops extra oxygen consumption and clears the filter");
            }
            finally
            {
                OceanWorld.World=world;
                Station(e,Expedition.Station.Helm);
                e.damage.Service();
                AtLandingSite(e,0);
                air.Seek(clock,e.Altitude,Point(LandingSite.Current.East,LandingSite.Current.North));
                e.weather.Simulate(e,1f/60);
                exposure.Tick(e,.1f);
            }
            Check(exposure.HullAcid==0 && exposure.SuitDose==0 && exposure.Hurricane==0 && exposure.Tornado==0,
                "no Ochre hazards carry over to Vesper");
        }


        static void CheckOrbitalRocks(Expedition e)
        {
            var clock=BinarySystem.Time;
            int world=OceanWorld.World;
            var saved=e.Path;
            var field=e.Debris;
            try
            {
                field.Draw(e);
                Check(!e.InOrbit && field.VisibleCount==0,"orbital rocks stay out of the surface scene");
                BinarySystem.Reset();
                OceanWorld.World=1;
                const int altitude=112000;
                float circular=(float)Math.Sqrt(BinarySystem.Mu(1)/(OceanWorld.Radius+altitude));
                var local=new ProximityFlight();
                local.ManualEntry(Math.PI/6,Math.PI/4,altitude,Vector3.forward*circular);
                var path=local.Exit();
                typeof(Expedition).GetProperty("Path").SetValue(e,path);
                typeof(Expedition).GetProperty("InOrbit").SetValue(e,true);
                e.StopTurn(Quaternion.identity);
                field.Draw(e);
                var target=field.Nearest;
                Check(field.VisibleCount>100 && target.magnitude>field.NearestRadius && field.NearestRadius>0,
                    $"Ochre belt resolves {field.VisibleCount} rocks, nearest centre {target.magnitude:F1} m away");
                var chase=target.normalized*20+field.NearestVelocity;
                Check(path.Thrust(chase-path.LocalVelocity),"intercept selected rock at 20 m/s relative speed");
                int before=field.Impacts;
                float hull=e.damage.Integrity,impulse=0;
                for(int step=0;step<1300 && field.Impacts==before;step++)
                {
                    field.Before(e);
                    path.Advance(.1);
                    var incoming=path.LocalVelocity;
                    field.After(e);
                    impulse=(path.LocalVelocity-incoming).magnitude;
                }
                Check(field.Impacts==before+1 && impulse>1 && e.damage.Integrity<hull && !e.Lost,
                    $"physical orbital rock hit at {path.Epoch:F1} s changes velocity by {impulse:F1} m/s, {e.damage.Integrity:F1}% hull");
            }
            finally
            {
                e.damage.Service();
                BinarySystem.Reset(clock);
                OceanWorld.World=world;
                typeof(Expedition).GetProperty("Path").SetValue(e,saved);
                typeof(Expedition).GetProperty("InOrbit").SetValue(e,false);
                field.Draw(e);
                Check(field.VisibleCount==0,"returning to the surface clears the orbital rock field");
            }
        }
    }
}

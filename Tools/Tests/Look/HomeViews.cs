#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.HID;
using UnityEngine.InputSystem.Layouts;
using Debug=UnityEngine.Debug;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Homes on real ground, built through the ledger and photographed. Copied
    // beside the runtime by Look/render.sh. HELIOPAUSE_LOOK_VIEWS=home-play
    // plays the first evening with real keys and checks every step of it.
    public static partial class HomeViews
    {
        static Expedition game;
        static string only;
        public static Action<int,int> resizeBoard;
        public static Action<Texture2D> grabBoard;
        static Func<string,Vector3,Vector3,float,IEnumerator> shot;
        static Func<string,IEnumerator> hold;
        static Func<int,IEnumerator> frames;
        static Action<Key[]> press;
        static Action<float,float> face;
        static Action<Vector3,float> place;
        static Action<double> clock;
        static Func<double> dusk;
        static readonly List<HomeSite> built=new();
        // Where the pilot of a new session stands before a trial moves him.
        static Vector3 cabin;

        // Instances last one frame. A still stops the game, not the homes.
        sealed class Painter : MonoBehaviour
        {
            void LateUpdate() { if(!game.enabled) { game.Home.Draw(); game.Board.Draw(); game.Cells.Draw(0); } }
        }

        static bool Wanted(string label) => only=="home" && label.StartsWith("home") || label.StartsWith("home-robots-") && only.Contains("home-robots") || label.StartsWith("home-mishap-") && only.Contains("home-mishaps") || label.StartsWith("home-uses-") && only.Contains("home-uses") || only=="power" && label.StartsWith("power") || Array.IndexOf(only.Split(','),label)>=0;
        static HomeLedger Ledger => game.Home.Ledger;

        static void Require(bool ok,string what)
        {
            if(!ok) throw new InvalidOperationException("Home check failed: "+what);
            Debug.Log("LOOK home PASS "+what);
        }

        static IEnumerator WayBack()
        {
            var site=Cabin(game);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            game.Settings.hud=game.Settings.markers=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            place(World(site,new Vector3(14,0,-32)),0);
            yield return Settle(150);
            yield return Aim(World(site,new Vector3(7,2,1)));
            Require(game.Outside && game.SurfaceGuide?.Kind==PlaceKind.Home && game.Map.Followed(OceanWorld.World)<0,"home without a pin");
            var pad=typeof(Hands).GetProperty("OnPad");
            foreach(bool wide in new[]{false,true})
            {
                resizeBoard(wide?2560:1920,1080);
                pad.SetValue(game.Hands,wide);
                yield return frames(20);
                keepsake(wide?"way-home-pad":"way-home");
            }
        }

        static IEnumerator GraphiteHelm()
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            game.Settings.hud=game.Settings.markers=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            game.Equip(true);
            game.BeginQuests(null);
            game.QuestPin=Quest.Graphite;
            yield return Settle();
            Stand(new Vector3(-.2f,.04f,.24f));
            face(-6,12);
            yield return frames(32);
            // The porch door starts shut between the camera and the chair.
            yield return Tap(Key.E);
            yield return frames(80);
            Require(game.Hull==ShipType.Swift && !game.PointingAtHelm && game.QuestText((int)Quest.Graphite).Helm,"Swift helm step");
            keepsake("swift-chair");
            Stand(game.Hull.Deck.HelmExit);
            yield return Aim(game.Hull.Deck.Helm+new Vector3(0,.91f,-.385f));
            yield return frames(6);
            Require(game.PointingAtHelm,"hand takes over");
            yield return Tap(Key.E);
            yield return frames(80);
            Require(game.Seat==Expedition.Station.Helm,"seated");
            // Stage a previously identified starter pin and use the normal Follow path.
            int world=OceanWorld.World;
            var ore=LandingSite.Showings(LandingSite.Current).First(p=>p.name=="Graphite");
            game.Map.ClearSurfacePins();
            int index=game.Map.AddPlace(world,ore.latitude,ore.longitude,ore.name,PlaceKind.Ore);
            game.Map.Follow(game,world,index);
            typeof(Hands).GetProperty("OnPad").SetValue(game.Hands,true);
            yield return frames(24);
            Require(hud.SurfacePin(out _) && game.Map.FollowedName(world)==ore.name,"followed graphite");
            keepsake("swift-graphite");
        }

        // The visor carries the whole advice when blocks are short, not only the count.
        static IEnumerator ShortBlocks()
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            game.Settings.hud=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            game.Equip(true);
            game.BeginQuests(null);
            game.QuestPin=Quest.Furnace;
            var slots=game.Pack.Store.Slots;
            for(int i=0;i<slots.Length;i++) if(slots[i].Item==Tool.Kit) slots[i]=default;
            // Out of the ship's reach, still the home the quest means.
            Ledger.Provision(0,50000);
            HomeSite site=null;
            Room(ref site,Find(2,2,2.2f,from:75,to:110),0,1,0,1,new Dictionary<ushort,HomeKind> { [K(0,0,0,2)]=HomeKind.Door, [K(0,1,0,1)]=HomeKind.Window });
            site.Stock=0;
            Stand(World(site,new Vector3(4.2f,.05f,1.6f)));
            yield return Settle(120);
            yield return Aim(World(site,new Vector3(1.5f,1.5f,5.9f)));
            QuestPlan Plan() => game.QuestText((int)Quest.Furnace,site);
            yield return frames(20);
            Require(Plan().Missing.StartsWith("Short ") && Plan().Current.Contains("Park Swift beside"),"ship stock out of reach: "+Plan().Current);
            keepsake("short-distant");
            Ledger.Provision(0,0);
            yield return frames(20);
            Require(Plan().Current.Contains("Land near SITE") && Plan().Missing.Contains("Review purchase"),"no blocks anywhere: "+Plan().Current);
            keepsake("short-buy");
            typeof(Hands).GetProperty("OnPad").SetValue(game.Hands,true);
            resizeBoard(2560,1080);
            yield return frames(20);
            keepsake("short-buy-pad");
            typeof(Hands).GetProperty("OnPad").SetValue(game.Hands,false);
            resizeBoard(1920,1080);
        }

        static IEnumerator PlacementViews()
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            game.Settings.hud=game.Settings.markers=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            game.Equip(true);
            game.BeginQuests(null);
            IEnumerator Pair(string view)
            {
                var pad=typeof(Hands).GetProperty("OnPad");
                foreach(bool controller in new[]{false,true})
                {
                    pad.SetValue(game.Hands,controller);
                    yield return frames(18);
                    keepsake(view+(controller?"-pad":"-mouse"));
                }
                pad.SetValue(game.Hands,false);
            }
            game.QuestPin=Quest.Room;
            place(Yard1,90);
            yield return Settle(70);
            Require(hud.CrateGround(out var ground,out var anchor),"clear ground beside Swift");
            yield return Aim(ground+Vector3.up*.75f);
            if(only=="home-placement") yield return Pair("crate");
            else
            {
                yield return Tap(Key.Digit1+BuilderSlot());
                yield return Down(Key.Q);
                yield return frames(40);
                keepsake("builder-shell");
                press(Array.Empty<Key>());
                yield return frames(4);
                yield return HandsFree();
            }
            var edit=new HomeEdit { Action=HomeAction.Bundle, Key=HomeShape.Origin, Kind=HomeKind.FieldFloor, Anchor=anchor, Amount=2 };
            Require(Ledger.Commit(edit,Free,out var site)==HomeRefusal.None,"shelter on the marked ground");
            game.QuestPin=Quest.Furnace;
            yield return frames(20);
            while(game.Home.Of(site).Rising.Count>0) yield return frames(5);
            Stand(World(site,new Vector3(.65f,.05f,-.88f)));
            yield return frames(30);
            yield return Aim(World(site,new Vector3(-.85f,.5f,.25f)));
            var pack=game.Pack;
            int slot=Array.FindIndex(pack.Store.Slots,s=>s.Item==Tool.Kit);
            Require(slot>=0 && slot<Inventory.BeltSize,"shelter slot on belt");
            game.Build.Settle(HomeAction.Bundle);
            if(only=="home-crafting")
            {
                yield return Tap(Key.Tab);
                if(pack.Racks!=null) pack.SwitchStock(game);
                yield return frames(40);
                keepsake("craft-furnace");
                yield return Tap(Key.Tab);
            }
            Require(game.Build.Craft(HomeKind.Furnace)==HomeRefusal.None && pack.At(slot).Fitting==HomeKind.Furnace,
                "furnace takes the shelter slot");
            if(only=="home-crafting")
            {
                resizeBoard(2560,1080);
                typeof(Hands).GetProperty("OnPad").SetValue(game.Hands,true);
                yield return frames(24);
                keepsake("furnace-belt");
                typeof(Hands).GetProperty("OnPad").SetValue(game.Hands,false);
            }
            yield return Tap(Key.Digit1+slot);
            if(only=="home-crafting")
            {
                yield return Aim(World(site,new Vector3(-.85f,.02f,.25f)));
                yield return frames(36);
                keepsake("furnace-preview");
            }
            else yield return Pair("furnace-floor");
        }

        static void StartQuestViews()
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            game.Settings.hud=game.Settings.markers=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            game.Equip(true);
            game.BeginQuests(null);
        }

        static IEnumerator FirstIronViews()
        {
            StartQuestViews();
            var hud=game.GetComponent<Instruments>();
            IEnumerator Pair(string view)
            {
                var pad=typeof(Hands).GetProperty("OnPad");
                foreach(bool controller in new[]{false,true})
                {
                    pad.SetValue(game.Hands,controller);
                    yield return frames(14);
                    keepsake(view+(controller?"-pad":"-mouse"));
                }
                pad.SetValue(game.Hands,false);
            }
            game.Bunk.Sleep(KestrelWalk.BerthApproach);
            typeof(Expedition).GetProperty("Seat").SetValue(game,Expedition.Station.Berth);
            yield return Settle(45);
            yield return Pair("first-bunk");
            yield return Tap(Key.E);
            yield return frames(70);
            Stand(new Vector3(-.2f,.04f,.24f));
            face(126,10);
            yield return frames(18);
            yield return Pair("first-door");
            yield return Aim(Hatch1);
            yield return Tap(Key.E);
            yield return frames(85);
            place(Yard1,135);
            yield return frames(45);
            if(hud.StarterRock(out var point)) yield return Aim(point+Vector3.up*.65f);
            else face(135,15);
            yield return Pair("first-rock");
        }

        static IEnumerator RoofSwitch()
        {
            var window=game.Skylight;
            var button=game.Model.Rig.Plan.Door(RoofWindow.Leaf).panels.Single().position;
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            Stand(new Vector3(-.15f,.025f,-2.45f));
            yield return Settle(15);
            IEnumerator PressSwitch(string label,bool airborne,bool before,bool after,string prompt)
            {
                yield return Aim(button);
                var eye=game.eyes.transform;
                var hit=Physics.Raycast(eye.position,eye.forward,out var contact,Expedition.HandReach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                Debug.Log($"LOOK switch {label} button={button:F4} feet={game.transform.position:F3} eye={eye.position:F3} altitude={game.Local.Position.y:F2} aloft={game.Aloft} open={window.Open} aperture={window.Aperture:F3} hit={contact.collider?.name} prompt={game.Prompt}");
                Require(game.Aloft==airborne && window.Open==before && window.Aperture==(before?1:0) && hit && window.Owns(contact.collider),label+" switch reachable");
                keepsake("home-roof-"+label);
                var shown=game.Prompt;
                yield return Tap(Key.E);
                Debug.Log($"LOOK switch {label} after E open={window.Open} message={game.Message}");
                Require(window.Open==after && shown==prompt,label+" "+prompt);
                for(int i=0;i<180 && window.Aperture!=(after?1:0);i++) yield return frames(1);
                Require(window.Aperture==(after?1:0),label+" full travel");
            }
            const string open="E   Open roof window", close="E   Close roof window";
            yield return PressSwitch("ground",false,false,true,open);
            game.Local.ManualEntry(game.Latitude,game.SurfaceAngle,489.56,Vector3.zero);
            yield return PressSwitch("flight",true,true,false,close);
            yield return PressSwitch("locked",true,false,false,"Land before you open the roof window");
            // Park skips the descent. Allow the preceding refusal notice its usual lifetime.
            for(int i=0;i<240 && game.Message.Length>0;i++) yield return frames(1);
            game.Local.Park(LandingSite.Find(1));
            Stand(new Vector3(-.15f,.025f,-2.96f));
            yield return Settle(20);
            Require(!game.Message.Contains("Land before you open"),"landing clears the previous notice");
            yield return PressSwitch("landed",false,false,true,open);
            yield return PressSwitch("sealed",false,true,false,close);
        }

        public static IEnumerator Run(Expedition owner,string views,Func<string,Vector3,Vector3,float,IEnumerator> photograph,Func<string,IEnumerator> still,
            Func<int,IEnumerator> wait,Action<Key[]> keys,Action<float,float> look,Action<Vector3,float> stand,Action<double> skip,Func<double> low)
        {
            // The controller normally selects the helmet view. A detached still
            // freezes it, so keep the pilot complete until the lens returns.
            IEnumerator Detached(string label,Vector3 eye,Vector3 target,float fov)
            {
                var camera=game.eyes;
                var home=(camera.transform.localPosition,camera.transform.localRotation,camera.fieldOfView);
                game.Feet.ShowHelmet(true);
                try { yield return photograph(label,eye,target,fov); }
                finally
                {
                    (camera.transform.localPosition,camera.transform.localRotation,camera.fieldOfView)=home;
                    game.Feet.ShowHelmet(game.Exterior);
                }
            }
            (game,only,shot,hold,frames,press,face,place,clock,dusk)=(owner,views,Detached,still,wait,keys,look,stand,skip,low);
            cabin=game.transform.position;
            if(only is "home-placement" or "home-crafting") { yield return PlacementViews(); yield break; }
            if(only=="home-short") { yield return ShortBlocks(); yield break; }
            game.gameObject.AddComponent<Painter>();
            if(only is "home-quest" or "home-minute-15" or "home-helm-proof" || only is "home-hour-robert" or "home-hour-oil") { yield return QuarterHour(); yield break; }
            if(only=="home-graphite-helm") { yield return GraphiteHelm(); yield break; }
            if(only=="home-quest-keys") { yield return QuestKeys(); yield break; }
            if(only=="home-first-iron") { yield return FirstIronViews(); yield break; }
            game.Equip(false); // The steel and glass of a free flight. No view comes through its start.
            if(only=="home-way-back") { yield return WayBack(); yield break; }
            if(only=="home-greenhouse") { yield return Glasshouse(); yield break; }
            if(only.StartsWith("home-electric")) { yield return ElectricFurnace(); yield break; }
            if(only=="home-cases") { yield return PackedFittings(); yield break; }
            if(only is "home-oil" or "home-oil-marks") { yield return OilTank(); yield break; }
            if(only=="home-roof-switch") { yield return RoofSwitch(); yield break; }
            if(only.StartsWith("home-habitat")) { yield return Habitats(); yield break; }
            if(only=="home-array-trip") { yield return ArrayTrip(); yield break; }
            if(only.StartsWith("home-array")) { yield return LargeArray(); yield break; }
            if(only=="home-bank") { yield return Bank(); yield break; }
            if(only=="home-route-flight") { yield return RouteFlight(); yield break; }
            if(only=="home-robot-frame") { yield return FitFrame(); yield break; }
            if(only=="home-robot-pass") { yield return RobotPassing(); yield break; }
            if(only=="home-grade-pairs") { yield return GradePairs(); yield break; }
            if(only is "home-strip-grade" or "home-edge-grade") { yield return BladeStrip(only=="home-edge-grade"); yield break; }
            if(only is not ("home-robots" or "home-survey" or "home-strip" or "home-edge" or "home-grade" or "home-blade" or "home-blade-grass")) Ledger.Provision(0,50000);
            if(only is "home-deck" or "home-deck-plug") yield return RaisedDeck();
            if(only=="home-edge") yield return EdgePad();
            if(only=="home-strip") yield return Strip();
            if(only=="home-survey") yield return SurveyPad();
            if(only=="home-grade") yield return RoughPad();
            if(only is "home-blade" or "home-blade-grass") yield return BladePad();
            if(only.Contains("home-thermometer"))
            {
                if(Wanted("home-thermometer")) yield return Thermometer(true);
                if(Wanted("home-thermometer-off")) yield return Thermometer(false);
                yield break;
            }
            if(only=="home-builder") { yield return BuilderFilm(); yield break; }
            if(Wanted("home-play")) yield return Play();
            if(Wanted("home-robots")) yield return Robots();
            if(Wanted("home-mishaps")) yield return Mishaps();
            if(Wanted("home-uses") || only is "home-pad-contact" or "home-pad-steps" or "home-pad-cable" or "home-pad-landing") yield return Uses();
            if(only.Contains("home-owner")) yield return Owner();
            if(Wanted("home-frame")) yield return Steel();
            if(Wanted("home-mend")) yield return Mended();
            if(Wanted("home-count")) yield return Count();
            if(Wanted("home-grating")) yield return Gratings();
            if(Wanted("home-close")) yield return Closing();
            if(Wanted("home-steel") || only.Contains("home-steel-")) yield return SteelPictures();
            if(Wanted("home-slopes")) yield return Slopes();
            if(Wanted("home-ghost") || Wanted("home-refused")) yield return Ghosts();
            if(only is "home-grip" or "home-thread") { yield return GripPack(); yield break; }
            if(Wanted("home-pack")) yield return Pack();
            if(only.StartsWith("home-board-power") || Wanted("home-grow") || Wanted("home-dusk") || Wanted("home-inside") || Wanted("home-board") || Wanted("home-inside-rain") || Wanted("home-rain-out") || Wanted("home-lee") ||
                Wanted("home-night") || Wanted("home-day") || Wanted("home-tower") || Wanted("home-far")) yield return Evening();
            if(only.StartsWith("home-dray") || only=="home-leak" || Wanted("home-shelter-socket") || Wanted("home-shelter") || Wanted("home-shelter-storm")) yield return Shelter();
            if(Wanted("home-cost")) yield return Cost();
            if(Wanted("home-keep")) yield return Keeping();
            if(Wanted("home-lamps")) yield return Lamps();
            if(Wanted("home-calm")) yield return Calm();
            if(only.StartsWith("home-compost")) yield return Compost();
            if(Wanted("home-order") || only is "home-furnace" or "home-workshop-mark" or "home-quests" or "home-attributes" or "home-oil-plan" or "home-copper-plan") yield return PrinterOrder();
            if(Wanted("home-lived") || only=="home-chair") yield return Lived();
            if(Wanted("home-printer") || only is "home-printer-door" or "home-printer-dead") yield return LargePrinter();
            if(Wanted("home-visor")) yield return VisorStrip();
            if(Wanted("home-breathe")) yield return Breathing();
            if(only.StartsWith("power")) yield return Power();
            if(only=="home-audio") yield return Listening();
        }

        static IEnumerator RaisedDeck()
        {
            Clear();
            HomeSite site=null;
            bool plug=only=="home-deck-plug";
            var anchor=Find(5,6,.68f,heading:17,from:21,to:41);
            anchor.Level+=2.05f;
            for(int x=0;x<5;x++) for(int z=0;z<6;z++)
                if(plug || x!=4 || z!=0) Must(ref site,anchor,HomeKind.Deck,K(x,z));
            yield return Settle(90);
            Require(game.Home.Of(site).Standing.Count==(plug?30:29),"raised panels built");
            var station=typeof(Expedition).GetMethod("SetStation",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
            station.Invoke(game,new object[]{Expedition.Station.Helm});
            game.IsolateDrive();
            site.Plan(new Vector3(6,0,7.5f),out double east,out double north);
            var local=game.Local;
            float altitude=site.Anchor.Level-LandingGear.Feet[0].y;
            void Above(float y,float speed)
            {
                local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,altitude+y,Vector3.down*speed);
                game.StopTurn(Quaternion.Euler(0,anchor.Heading,0));
                game.weather.Simulate(game,.0001f);
                game.Home.Tick(.0001f);
                Physics.SyncTransforms();
            }
            Above(.75f,1);
            yield return frames(360);
            Debug.Log($"LOOK raised active={local.Active} seated={local.Seated} weight={local.StrutLoad:F4} velocity={local.Velocity:F4} pose={game.Home.Into(site,Vector3.zero):F4} clearance={local.Clearance:F4} gear={game.damage.LegsIntact}");
            var gear=game.weather.GetComponentInChildren<LandingGear>(true);
            float gap=0;
            for(int i=0;i<4;i++)
            {
                Require(gear.Sole(i,out var sole),"shoe extended "+i);
                var foot=game.Home.Into(site,sole);
                Debug.Log($"LOOK raised shoe {i} at {foot:F5}");
                gap=Mathf.Max(gap,Mathf.Abs(foot.y));
            }
            bool landed=!local.Active && local.Seated && local.StrutLoad>.9f && game.damage.LegsIntact==4 && gap<.015f && HomeField.Lying(game);
            yield return View(only,site,new Vector3(-6,.7f,1),new Vector3(6,1,7),49,false);
            station.Invoke(game,new object[]{Expedition.Station.Walking});
            game.enabled=true;
            yield return frames(24);
            if(plug)
            {
                Require(landed,"Swift settled on the raised deck");
                yield return DeckPlug(site);
                yield break;
            }
            Stand(game.ObservedHull.Side.Landing);
            game.Feet.Reset();
            face(90,12);
            game.OpenToSpace();
            yield return frames(96);
            var start=game.Home.Into(site,game.transform.position);
            float low=start.y;
            // Walk through the hatch and across the x=10.5 seam with actual keys.
            press(new[]{Key.W});
            for(int i=0;i<72;i++)
            {
                yield return null;
                var foot=game.Home.Into(site,game.transform.position);
                low=Mathf.Min(low,foot.y);
            }
            press(Array.Empty<Key>());
            yield return frames(12);
            var end=game.Home.Into(site,game.transform.position);
            bool crossed=game.Outside && game.Feet.Grounded && low>-.08f && Mathf.Abs(end.y)<.08f && end.x>10.5f;
            Debug.Log($"LOOK raised walked {start:F3} to {end:F3} low={low:F3} grounded={game.Feet.Grounded} pass={crossed}");
            face(-90,12);
            game.OpenToSpace();
            yield return frames(90);
            press(new[]{Key.W});
            yield return frames(74);
            press(Array.Empty<Key>());
            yield return frames(16);
            bool aboard=!game.Outside && game.Feet.Grounded;
            Debug.Log($"LOOK raised reboard={aboard} feet={game.Home.Into(site,game.transform.position):F3} state={game.Fall.State}");
            game.enabled=false;
            const float dt=1f/30;
            var parked=game.Home.Into(site,Vector3.zero);
            for(int i=0;i<60*30;i++)
            {
                local.Tick(game,Vector3.zero,dt,game.Rotation);
                game.Home.Tick(dt);
            }
            float drift=Vector3.Distance(parked,game.Home.Into(site,Vector3.zero));
            landed&=!local.Active && local.Seated;
            Debug.Log($"LOOK raised parked={landed} drift after 60s={drift:F5} active={local.Active}");
            // Leaving a moving ship switches to planet coordinates. Exercise a
            // join, a corner, a missing tile, the outside edge and the ground below.
            Above(.2f,0);
            bool held=true;
            foreach(var (point,deck,move) in new[]{
                (new Vector3(1.5f,1.4f,4.5f),true,true), (new Vector3(1.5f,1.4f,6),true,false),
                (new Vector3(2,1.4f,6),true,false), (new Vector3(12,1.4f,0),false,false),
                (new Vector3(-2.4f,1.4f,6),false,false), (new Vector3(1.5f,-.6f,6),false,true)})
            {
                game.Fall.End();
                Stand(World(site,point));
                game.Fall.Begin(Vector3.zero);
                for(int i=0;i<150 && game.Fall.Loose;i++) game.Fall.Tick(dt);
                var feet=game.Home.Into(site,game.transform.position);
                bool stood=game.Fall.Afoot && (deck?Mathf.Abs(feet.y)<.01f:feet.y<-.45f);
                Debug.Log($"LOOK raised dropped at {point:F3} feet={feet:F4} state={game.Fall.State} pass={stood}");
                held&=stood;
                if(!stood || !move) continue;
                float error=0,peak=0;
                for(int i=0;i<84;i++)
                {
                    game.Feet.Walk(game.transform.InverseTransformDirection(Vector3.forward),false,i==20,false,dt,true);
                    game.Fall.Read();
                    game.Fall.Tick(dt);
                    var now=game.Home.Into(site,game.transform.position);
                    peak=Mathf.Max(peak,now.y-feet.y);
                    error=Mathf.Max(error,deck ? -now.y : now.y);
                }
                var walk=game.Home.Into(site,game.transform.position);
                bool safe=walk.z>feet.z+5 && error<.08f && game.Feet.Grounded && (!deck || peak>.2f);
                Debug.Log($"LOOK raised moving walk to {walk:F3} peak={peak:F3} ground={game.Feet.Grounded} error={error:F3} pass={safe}");
                held&=safe;
            }
            game.Fall.End();
            Require(held && landed && crossed && aboard && drift<.01f,"Swift parks and pilot lands on the deck");
        }

        // Clear ground near the ship for a plan of w by d cells. Who builds by hand asks for
        // clear cells before and behind it too: a tree in the line of sight takes the aim.
        static HomeAnchor Find(int w,int d,float steep,float least=0,float heading=0,float from=20,float to=58,bool rough=false,int clear=0)
        {
            HomeAnchor best=default;
            float score=float.PositiveInfinity;
            for(int i=0;i<420;i++)
            {
                float r=Mathf.Lerp(from,to,i%30/29f), a=i*2.399963f;
                var p=new Vector3(Mathf.Sin(a)*r,0,Mathf.Cos(a)*r);
                var world=game.Rotation*p;
                var draft=new HomeSite { Anchor=new HomeAnchor { World=OceanWorld.World, East=game.Latitude*OceanWorld.Radius+world.x,
                    North=game.SurfaceAngle*OceanWorld.Radius+world.z, Heading=heading } };
                float low=float.PositiveInfinity, high=float.NegativeInfinity;
                bool ok=true;
                for(int x=0;x<w && ok;x++) for(int z=0;z<d && ok;z++)
                {
                    ok=HomeLedger.Relief(draft,HomeShape.Key(16+x,16+z,2,0),game.Home,out float l,out float h) && l>.4f;
                    low=Mathf.Min(low,l);
                    high=Mathf.Max(high,h);
                }
                float rise=high-low;
                if(!ok || rise>steep || rise<least || rise+.3f>=score) continue;
                draft.Anchor.Level=high+.18f;
                for(int x=0;x<w && ok && !rough;x++) for(int z=-clear;z<d+clear && ok;z++) ok=game.Home.Blocked(draft,HomeShape.Key(16+x,16+z,2,0),HomeKind.Deck)==HomeRefusal.None;
                if(!ok) continue;
                best=draft.Anchor;
                score=rise+.3f;
                if(least>0) break;
            }
            if(best.Level==0) throw new InvalidOperationException($"No clear ground for {w} by {d}");
            Debug.Log(FormattableString.Invariant($"LOOK home ground for {w}x{d}: {best.East:F1},{best.North:F1} level {best.Level:F2} relief {score-.3f:F2}"));
            return best;
        }

        static ushort K(int x,int z,int storey=0,int slot=0) => HomeShape.Key(16+x,16+z,2+storey,slot);

        static HomeRefusal Put(ref HomeSite site,HomeAnchor anchor,HomeKind kind,ushort key,bool flipped=false)
        {
            var edit=new HomeEdit { Action=HomeAction.Place, Site=site?.Id??0, Revision=site?.Revision??0, Kind=kind, Key=key, Anchor=anchor, State=flipped?HomePart.Flipped:(byte)0 };
            var no=Ledger.Commit(edit,Free,out var at);
            if(no==HomeRefusal.None) site=at;
            return no;
        }

        // Pictures are taken from everywhere. Only the reach is not asked for.
        sealed class Open : IHomeWorld
        {
            public bool Ground(int world,double east,double north,out float height) => game.Home.Ground(world,east,north,out height);
            public HomeRefusal Blocked(HomeSite site,ushort key,HomeKind kind) => HomeShape.Slot(key)==0?game.Home.Blocked(site,key,kind):HomeRefusal.None;
            public bool Reaches(int peer,HomeSite site,Vector3 local) => true;
            public bool ShipNear(int peer,int world,double east,double north) => true;
            public bool MayBuild(int peer,int owner) => true;
            public HomeRefusal Standing(HomeSite site,in HomeFitting spot) => game.Home.Standing(site,spot);
            // Keep scripted pad placement independent of nearby scenery.
            public HomeRefusal Paves(HomeSite site,in HomeFitting spot,PadWork pad) => HomeRefusal.None;
            public bool Celled(int slot) => game.Home.Celled(slot);
            public HomeRefusal AtPort(int peer,int ship,HomeSite site) => game.Home.AtPort(peer,ship,site);
            public bool Trodden(HomeSite site,in HomeFitting spot) => false;
            public bool Present(int peer,HomeSite site) => true;
        }
        static readonly Open Free=new();

        static void Must(ref HomeSite site,HomeAnchor anchor,HomeKind kind,ushort key,bool flipped=false)
        {
            var no=Put(ref site,anchor,kind,key,flipped);
            if(no!=HomeRefusal.None) throw new InvalidOperationException($"{kind} at {HomeShape.X(key)-16},{HomeShape.Z(key)-16},{HomeShape.Storey(key)-2} slot {HomeShape.Slot(key)}: {HomeLedger.Explain(no)}");
        }

        static void Fit(HomeSite site,HomeKind kind,Vector3 at,float yaw,HomeMount mount)
        {
            var spot=new HomeFitting { Kind=kind, Mount=mount };
            spot.Set(at,yaw);
            var no=Ledger.Commit(new HomeEdit { Action=HomeAction.Place, Site=site.Id, Revision=site.Revision, Kind=kind, Spot=spot },Free,out _);
            if(no!=HomeRefusal.None) throw new InvalidOperationException($"{kind} at {at}: {HomeLedger.Explain(no)}");
        }

        // Cells x0..x1 by z0..z1 with the given outer walls. Doors and windows by key.
        static void Room(ref HomeSite site,HomeAnchor anchor,int x0,int x1,int z0,int z1,Dictionary<ushort,HomeKind> other=null,bool roof=true,int storey=0)
        {
            for(int x=x0;x<=x1;x++) for(int z=z0;z<=z1;z++)
                if(site==null || !site.Parts.ContainsKey(K(x,z,storey))) Must(ref site,anchor,HomeKind.Deck,K(x,z,storey));
            void Side(ref HomeSite home,ushort key,bool flipped)
            {
                if(home.Parts.ContainsKey(key)) return;
                Must(ref home,anchor,other!=null && other.TryGetValue(key,out var kind)?kind:HomeKind.Wall,key,flipped);
            }
            for(int x=x0;x<=x1;x++) { Side(ref site,K(x,z0,storey,2),false); Side(ref site,K(x,z1+1,storey,2),true); }
            for(int z=z0;z<=z1;z++) { Side(ref site,K(x0,z,storey,1),false); Side(ref site,K(x1+1,z,storey,1),true); }
            if(!roof) return;
            var left=new List<ushort>();
            for(int x=x0;x<=x1;x++) for(int z=z0;z<=z1;z++) if(!site.Parts.ContainsKey(K(x,z,storey+1))) left.Add(K(x,z,storey+1));
            for(int tries=0;left.Count>0 && tries<40;tries++)
                for(int i=left.Count-1;i>=0;i--) if(Put(ref site,anchor,HomeKind.Roof,left[i])==HomeRefusal.None) left.RemoveAt(i);
            if(left.Count>0) throw new InvalidOperationException("The roof does not hold");
        }

        // Two rooms near the ship, for whoever needs a home in a picture.
        internal static void AskAtFurnace(HomeSite site)
        {
            Fit(site,HomeKind.Furnace,new Vector3(4.7f,0,3.95f),180,HomeMount.Floor);
            Fit(site,HomeKind.Lamp,new Vector3(4.5f,2.75f,1.5f),0,HomeMount.Ceiling);
            Fit(site,HomeKind.Battery,new Vector3(6.6f,0,-1.1f),0,HomeMount.Floor);
            Fill(site,9);
        }

        internal static HomeSite Cabin(Expedition owner)
        {
            game=owner;
            game.gameObject.AddComponent<Painter>();
            Ledger.Provision(0,50000);
            HomeSite site=null;
            Room(ref site,Find(4,2,2.2f,from:30),0,3,0,1,new Dictionary<ushort,HomeKind>{ [K(1,0,0,2)]=HomeKind.Door, [K(0,0,0,2)]=HomeKind.Window, [K(3,0,0,2)]=HomeKind.Window });
            return site;
        }

        // HELIOPAUSE_LOOK_VIEWS=home-route-flight, HELIOPAUSE_SHIP=Swift.
        // Only the initial seat is staged. Use the actual controls and the HUD
        // vector to come back once the home is outside its draw distance.
        static IEnumerator RouteFlight()
        {
            Require(game.Hull==ShipType.Swift,"Swift");
            var site=Cabin(game);
            site.Name="Low Harbour";
            int world=site.Anchor.World;
            double radius=OceanWorld.Radius;
            double lat=site.Anchor.East/radius,lon=site.Anchor.North/radius;
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            var map=game.Map;
            map.ClearSurfacePins();
            // The first flag is only a centimetre from the home.
            double Offset(int i)=>(i+.01)/radius;
            for(int i=0;i<StarMap.SurfacePinLimit;i++)
                if(map.AddPlace(world,lat,lon+Offset(i),"Flag "+i,PlaceKind.Flag)!=i) throw new Exception("flag "+i);
            Require(!map.SetSurfacePin(world,lat,lon+.001) && map.SetSurfacePin(world,lat,lon+Offset(0)),"manual list full");
            typeof(Expedition).GetMethod("SetStation",Deep).Invoke(game,new object[]{Expedition.Station.Helm});
            Time.captureDeltaTime=.075f;
            yield return Settle(40);
            if(!game.EngineOn) yield return Tap(Key.I);
            yield return frames(100);
            Require(game.DriveReady,"engine on "+game.Message);
            float Range()=>Expedition.Course(game,game.Latitude,game.SurfaceAngle,lat,lon).magnitude;
            IEnumerator Hold()
            {
                press(new[]{Key.X});
                for(int i=0;i<130 && game.Local.Velocity.magnitude>.25;i++) yield return frames(1);
                press(Array.Empty<Key>());
                yield return frames(6);
            }
            press(new[]{Key.Space});
            for(int i=0;i<420 && game.Altitude<350;i++) yield return frames(1);
            yield return Hold();
            Require(game.Hovering && game.Altitude>300,"airborne "+game.Altitude);
            game.SetLimiter(Expedition.LimiterAt(230));
            press(new[]{Key.W});
            for(int i=0;i<500 && Range()<3000;i++) yield return frames(1);
            yield return Hold();
            Require(Range()>HomeField.Far,"beyond home visibility "+Range());
            keepsake("flight-away");
            IEnumerator Hit(Vector2 point)
            {
                var state=new MouseState {position=point};
                InputSystem.QueueStateEvent(Mouse.current,state.WithButton(MouseButton.Left));
                InputSystem.Update();
                yield return frames(1);
                InputSystem.QueueStateEvent(Mouse.current,new MouseState {position=point});
                InputSystem.Update();
                yield return frames(4);
            }
            bool Temporary()=>map.TrySurfacePin(world,out double a,out double b) && a==lat && b==lon &&
                map.FollowedName(world)==site.Name && map.SurfacePinCount(world)==StarMap.SurfacePinLimit && map.GuidanceIndex(world)<0;
            IEnumerator Select(bool checkStop=false)
            {
                yield return Tap(Key.M);
                Require(map.Open,"chart opens");
                // The saved selection is first, followed by the home.
                yield return Hit(map.RowPixels(Temporary()?0:1).center);
                Require(Temporary(),"temporary route to exact anchor "+map.FollowedName(world));
                keepsake(Range()>HomeField.Far?"flight-selection":"flight-reselect");
                if(checkStop)
                {
                    yield return Hit(map.EditPinButton.center);
                    Require(map.FollowedName(world)=="Flag 0","Stop returns to previous marker");
                    yield return Hit(map.RowPixels(1).center);
                    Require(Temporary() && map.ClearSurfacePin(world) && map.FollowedName(world)=="Flag 0","clear leaves saved marker");
                    yield return frames(2);
                    yield return Hit(map.RowPixels(1).center);
                    Require(Temporary(),"reselect");
                }
                yield return Tap(Key.M);
                yield return frames(4);
            }
            yield return Tap(Key.M);
            yield return Hit(map.RowPixels(0).center);
            yield return Hit(map.EditPinButton.center);
            Require(map.Naming,"edit saved flag");
            yield return Hit(map.KindPixels(PlaceKind.Camp).center);
            yield return Tap(Key.Enter);
            Require(map.Place(world,0).Kind==PlaceKind.Camp,"edit retained");
            yield return Hit(map.EditPinButton.center);
            yield return Hit(map.DiscardButton.center);
            Require(map.SurfacePinCount(world)==23 && !map.TrySurfacePin(world,out _,out _),"deleted saved flag");
            yield return Tap(Key.Z);
            Require(map.SurfacePinCount(world)==24 && map.FollowedName(world)=="Flag 0","undo restored selection");
            yield return Tap(Key.M);
            yield return Select(true);
            var record=Journey.Portrait(game);
            var port=LandingSite.Current;
            record.Port=new Mooring { World=port.World,East=port.East,North=port.North,Deck=port.Deck,Pose=port.Pose };
            string root=System.IO.Path.Combine(folder,"route-flight");
            Require(new JourneyStore(root).Write(record),"write synthetic flight");
            var restored=new JourneyStore(root).Latest;
            Require(restored?.Homes?.Sites?.Length==1,"reload home ledger");
            map.RestorePins(restored.SurfacePins);
            Require(restored.SurfacePins.Count==StarMap.SurfacePinLimit && map.FollowedName(world)=="Flag 0" &&
                map.Place(world,0).Kind==PlaceKind.Camp && !Temporary(),"reload kept saved selection, no temporary record");
            for(int i=0;i<StarMap.SurfacePinLimit;i++)
                if(map.PinName(world,i)!="Flag "+i || Math.Abs(map.Place(world,i).Longitude-lon-Offset(i))>1e-12)
                    throw new Exception("lost flag "+i);
            Require(!map.SetSurfacePin(world,lat,lon+.001),"24 intact, no free slot");
            yield return Select();
            yield return frames(10);
            keepsake("flight-guide");
            Vector3 Bearing()
            {
                if(!hud.SurfacePin(out var pin)) throw new InvalidOperationException("No Swift HUD pin "+game.Message);
                // Strip altitude in the gravity frame, even when the cockpit
                // is pitched. The remaining components drive strafe and thrust.
                return Vector3.ProjectOnPlane(pin,Quaternion.Inverse(game.Rotation)*Vector3.up);
            }
            float start=Range();
            var keys=new List<Key>(2);
            bool braking=false;
            for(int i=0;i<1150;i++)
            {
                var pin=Bearing();
                float gap=new Vector2(pin.x,pin.z).magnitude;
                if(i%100==0) Debug.Log($"LOOK route return {i} actual={Range():F1} hud={pin} alt={game.Altitude:F1} velocity={game.Local.Velocity}");
                if(gap<3) break;
                if(gap<32 && !braking) { braking=true; yield return Hold(); continue; }
                game.SetLimiter(Expedition.LimiterAt(Mathf.Clamp(gap*.36f,10,170)));
                keys.Clear();
                if(Mathf.Abs(pin.x)>Mathf.Max(1,.16f*gap)) keys.Add(pin.x>0?Key.D:Key.A);
                if(Mathf.Abs(pin.z)>Mathf.Max(1,.16f*gap)) keys.Add(pin.z>0?Key.W:Key.S);
                press(keys.ToArray());
                yield return frames(1);
            }
            yield return Hold();
            Require(Range()<12,$"Swift returned from {start:F2} m to {Range():F2} m horizontally");
            yield return Select();
            press(new[]{Key.C});
            for(int i=0;i<480 && game.Altitude>55;i++) yield return frames(1);
            yield return Hold();
            keepsake("flight-return");
            Require(Bearing().magnitude<15 && Range()<15 && game.Hovering && game.Altitude<85,$"home below Swift {Range():F2} m at altitude {game.Altitude:F2}");
        }

        static void Clear()
        {
            foreach(var site in Ledger.Sites.ToArray()) Ledger.Drop(site);
        }

        static Vector3 World(HomeSite site,Vector3 local)
        {
            game.Home.Locate(site,out var at,out var turn);
            return at+turn*local;
        }

        // On a floor, where the ordinary helper would find the roof.
        static void Stand(Vector3 feet)
        {
            var motor=game.GetComponent<CharacterController>();
            motor.enabled=false;
            game.transform.position=feet;
            motor.enabled=true;
            Physics.SyncTransforms();
            face(0,0);
        }

        static IEnumerator Settle(int n=50)
        {
            // Panels take half a second to unfold.
            game.enabled=true;
            yield return frames(n);
        }

        static IEnumerator View(string label,HomeSite site,Vector3 eye,Vector3 target,float fov,bool ground=true)
        {
            if(!Wanted(label)) yield break;
            var from=World(site,eye);
            if(ground)
            {
                site.Plan(eye,out double e,out double n);
                if(game.Home.Ground(OceanWorld.World,e,n,out float y))
                {
                    var low=World(site,new Vector3(eye.x,y-site.Anchor.Level+1.55f,eye.z));
                    from=eye.y==0?low:from;
                }
            }
            yield return shot(label,from,World(site,target),fov);
        }

        static IEnumerator Thermometer(bool powered)
        {
            Clear();
            HomeSite site=null;
            var anchor=Find(2,1,1.5f,heading:25);
            var door=K(0,0,0,2);
            Room(ref site,anchor,0,0,0,0,new Dictionary<ushort,HomeKind> { [door]=HomeKind.Door });
            var at=new Vector3(1.45f,1.65f,-.7f);
            Fit(site,HomeKind.Thermometer,at,270,HomeMount.Wall);
            Fit(site,HomeKind.Thermometer,at+Vector3.right*.1f,90,HomeMount.Wall);
            var plates=site.Fittings.Values.OrderBy(f=>f.X).ToArray();
            HomeAir.Gas Read(HomeSite home,int side) => home.Facing(home.Fittings[plates[side].Id]);
            Require(Read(site,0)!=null && Read(site,1)==null,"outer face has no room");
            Room(ref site,anchor,1,1,0,0);
            Fit(site,HomeKind.AirUnit,new Vector3(-1,0,1),0,HomeMount.Floor);
            Fit(site,HomeKind.Lamp,new Vector3(1.45f,2.35f,-.7f),270,HomeMount.Wall);
            Fit(site,HomeKind.Battery,new Vector3(.6f,0,1),180,HomeMount.Floor);
            Fill(site,powered?9:0);
            Stand(World(site,new Vector3(0,.05f,0)));
            yield return Settle(90);
            Require(site.Power.PanelsPowered==powered,"thermometer follows the lighting circuit");
            game.enabled=false;
            site.Air.Of(K(0,0)).Celsius=20;
            site.Air.Of(K(1,0)).Celsius=8;
            HomeLedger.Settle(site);
            Require(Read(site,0).Celsius==20 && Read(site,1).Celsius==8,"opposite rooms after rebuild");
            var restored=new HomeLedger();
            HomeRecord.Restore(HomeRecord.Capture(Ledger,0),restored,0,Free);
            var back=restored.Sites.Single();
            Require(Read(back,0).Celsius==20 && Read(back,1).Celsius==8,"both thermometers after Continue");
            var open=new[]{new HomeAir.Door { A=site.Side(door,0), B=site.Side(door,1), Aperture=1 }};
            float start=Time.time;
            do
            {
                site.Air.Step(Time.deltaTime,94,open,1);
                site.Air.Condition(Time.deltaTime,-15,1);
                yield return frames(1);
            } while(Time.time-start<2.5f);
            Require(Read(site,0).Exposed && Read(site,0).Celsius<19 && !Read(site,1).Exposed,"cold air through the outside door");
            yield return View(powered?"home-thermometer":"home-thermometer-off",site,new Vector3(.75f,1.7f,-.96f),at,42,false);
            game.enabled=true;
            Clear();
        }

        static IEnumerator PackedFittings()
        {
            Clear();
            BinarySystem.Reset(0);
            Ledger.Provision(0,50000);
            place(new Vector3(18,0,4),0);
            HomeSite site=null;
            Room(ref site,Find(3,3,2.2f),0,2,0,1,new Dictionary<ushort,HomeKind> { [K(0,0,0,2)]=HomeKind.Door, [K(0,1,0,1)]=HomeKind.Window });
            Fit(site,HomeKind.Lamp,new Vector3(1.5f,2.75f,1.5f),0,HomeMount.Ceiling);
            Fit(site,HomeKind.Lamp,new Vector3(4.5f,2.75f,1.5f),0,HomeMount.Ceiling);
            Fit(site,HomeKind.Battery,new Vector3(6.6f,0,-1.1f),0,HomeMount.Floor);
            Fill(site,9);
            yield return Settle(120);
            Stand(World(site,new Vector3(2.75f,.05f,.25f)));
            var pack=game.Pack.Store;
            pack.Slots[0]=ItemStack.Case(HomeKind.Furnace);
            pack.Slots[1]=ItemStack.Case(HomeKind.Locker);
            pack.Revision++;
            game.GetComponent<Instruments>().enabled=true;
            game.Settings.hud=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(game.GetComponent<Instruments>(),false);
            yield return Settle(30);
            // Right at the door from outside, the preview must not hide the door.
            Stand(World(site,new Vector3(0,.05f,-2.15f)));
            yield return Aim(World(site,new Vector3(.2f,1.3f,-1.5f)));
            yield return Tap(Key.Digit1);
            yield return Settle(35);
            Require(game.Build.Aimed && game.Build.Why!=HomeRefusal.None,"no furnace in front of the door "+game.Build.Note);
            keepsake("home-case-0-door");
            yield return Tap(Key.Digit1);
            Stand(World(site,new Vector3(2.75f,.05f,.25f)));
            yield return Settle(30);
            yield return Aim(World(site,new Vector3(3.5f,0,3.5f)));
            yield return Tap(Key.Digit1);
            yield return Settle(35);
            Require(game.Build.Ready && game.Build.Kind==HomeKind.Furnace,"furnace fits "+game.Build.Note);
            keepsake("home-case-1-ready");
            yield return Click();
            yield return Settle(60);
            var oven=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Furnace);
            Require(pack.Slots[0].Empty && oven.Packed,"one case became a furnace");
            var snapshot=new JourneyRecord { Version=JourneyRecord.Schema, Homes=HomeRecord.Capture(Ledger,0) };
            game.Pack.Capture(snapshot);
            snapshot.Version=snapshot.SchemaForOrders();
            var copy=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(snapshot));
            var restored=new HomeLedger();
            HomeRecord.Restore(copy.Homes,restored,0,Free);
            Require(copy.Version==JourneyRecord.Cases && Inventory.ValidPack(copy) && copy.Pack[1].Fitting==HomeKind.Locker &&
                restored.Find(site.Id).Fittings[oven.Id].Packed,"reload with a packed locker and a standing furnace");
            yield return Tap(Key.Digit2);
            yield return Aim(World(site,oven.Position+Vector3.left*.75f));
            yield return Settle(35);
            Require(game.Build.Aimed && game.Build.Why==HomeRefusal.Room,"locker overlaps furnace "+game.Build.Note);
            keepsake("home-case-2-blocked");
            yield return Click();
            Require(pack.Slots[1].Fitting==HomeKind.Locker && !site.Has(HomeKind.Locker),"refusal keeps locker");
            yield return Aim(World(site,new Vector3(2,0,3.5f)));
            yield return Settle(30);
            Require(game.Build.Ready,"locker fits "+game.Build.Note);
            yield return Click();
            yield return Aim(World(site,new Vector3(2.75f,.94f,3.5f)));
            yield return Settle(210);
            Require(site.Has(HomeKind.Locker) && pack.Slots[1].Empty,"locker stands");
            keepsake("home-case-3-placed");
            Clear();
        }

        static IEnumerator OilTank()
        {
            Clear();
            BinarySystem.Reset(0);
            Ledger.Provision(0,50000);
            place(new Vector3(18,0,4),0);
            HomeSite site=null;
            Room(ref site,Find(3,3,2.2f),0,2,0,1,new Dictionary<ushort,HomeKind> { [K(0,0,0,2)]=HomeKind.Door, [K(0,1,0,1)]=HomeKind.Window });
            Fit(site,HomeKind.Lamp,new Vector3(1.5f,2.75f,1.5f),0,HomeMount.Ceiling);
            Fit(site,HomeKind.Lamp,new Vector3(4.5f,2.75f,1.5f),0,HomeMount.Ceiling);
            Fit(site,HomeKind.OilTank,new Vector3(3,0,3.9f),180,HomeMount.Floor);
            Fit(site,HomeKind.Battery,new Vector3(6.6f,0,-1.1f),0,HomeMount.Floor);
            Fill(site,9);
            yield return Settle(120);
            var tank=site.Fittings.Values.Single(f=>f.Kind==HomeKind.OilTank);
            var guest=new ItemStore(ItemStore.Pack);
            var full=ItemStack.Of(Tool.Canister);
            full.Charge=ItemStack.OilCapacity;
            if(only=="home-oil-marks")
            {
                var hud=game.GetComponent<Instruments>();
                hud.enabled=true;
                game.Settings.hud=game.Settings.markers=true;
                typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
                game.Pack.Store.Clear();
                game.Pack.Store.Slots[0]=ItemStack.Of(Tool.Canister);
                game.Pack.Store.Revision++;
                game.BeginQuests(new JourneyRecord { HasQuestHistory=true, PinnedQuest=(int)Quest.Oil,
                    PersonalQuests=QuestBits.Personal, WorkshopQuests=QuestBits.Workshop & ~QuestBits.Oil });
                var bed=game.Drill.Finder.First;
                var vent=game.Drill.Seep(OceanWorld.World,bed.East,bed.North);
                double east=bed.East+vent.x,north=bed.North+vent.y;
                var wet=Quaternion.Inverse(game.Rotation)*Instruments.SurfaceOffset(game,east,north,OceanWorld.Height(east,north));
                place(wet+new Vector3(3,0,-5),0);
                yield return Settle(30);
                yield return Tap(Key.Digit1);
                yield return Aim(wet+Vector3.up*.85f);
                yield return frames(40);
                keepsake("oil-seep");
                game.Pack.Store.Slots[0]=full;
                game.Pack.Store.Revision++;
                Stand(World(site,new Vector3(1.15f,.05f,.65f)));
                yield return Settle(30);
                yield return Aim(World(site,tank.Inlet+Vector3.left*.65f));
                yield return frames(35);
                keepsake("oil-inlet");
                yield break;
            }
            var edit=new HomeEdit { Action=HomeAction.Oil, Site=site.Id, Fitting=tank.Id, Amount=(int)full.Charge };
            // A guest's first gram counts before the lamp, even after drawing it back.
            Require((Ledger.Workshop & QuestBits.Oil)==0,"building the tank alone earns nothing");
            guest.Slots[0]=full;
            guest.Slots[0].Charge=1;
            edit.Peer=2;
            edit.Amount=1;
            Require(Ledger.Commit(edit,Free,out _,guest)==HomeRefusal.None &&
                (Ledger.Workshop & QuestBits.Oil)!=0 && !game.QuestDone(Quest.Lamp),"guest partial pour before lamp");
            edit.Amount=-ItemStack.OilCapacity;
            Require(Ledger.Commit(edit,Free,out _,guest)==HomeRefusal.None && guest.Slots[0].Charge==1 &&
                (Ledger.Workshop & QuestBits.Oil)!=0,"emptying tank keeps credit");
            foreach(var kind in new[]{CrewHomes.Kind.Workshop,CrewHomes.Kind.WorkshopHistory})
            {
                using var message=new BinaryReader(new MemoryStream(CrewHomes.WorkshopMessage(kind,Ledger.Workshop)));
                Require(message.ReadByte()==(byte)kind && message.ReadInt32()==Ledger.Workshop,"crew oil history");
            }
            edit.Amount=(int)full.Charge;
            for(int i=0;i<2;i++)
            {
                guest.Slots[i]=full;
                edit.State=(byte)i;
                using var input=new System.IO.BinaryReader(new System.IO.MemoryStream(CrewHomes.Encode(edit)));
                Require(input.ReadByte()==(byte)CrewHomes.Kind.Request && CrewHomes.Decode(input,out edit),"guest oil request");
                edit.Peer=2;
                Require(Ledger.Commit(edit,Free,out _,guest)==HomeRefusal.None && guest.Slots[i].Charge==0,"guest pours a full canister");
            }
            Stand(World(site,new Vector3(2.8f,.05f,2.58f)));
            game.Pack.Store.Slots[0]=full;
            game.Pack.Store.Revision++;
            yield return Settle(20);
            yield return Tap(Key.Digit1);
            yield return Settle(40);
            yield return Aim(World(site,tank.Inlet-Vector3.up*.08f));
            Require(game.Prompt.Contains("Pour"),"canister at inlet "+game.Prompt+" held "+game.Pack.Held);
            yield return Tap(Key.E);
            for(int i=0;i<120 && game.Tools.OilTime>.53f;i++) yield return frames(1);
            Require(game.Tools.OilTime>=.25f,"canister tipped");
            keepsake("home-oil");
            var snapshot=new JourneyRecord { Homes=HomeRecord.Capture(Ledger,0) };
            game.Pack.Capture(snapshot);
            var copy=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(snapshot));
            var restored=new HomeLedger();
            HomeRecord.Restore(copy.Homes,restored,0,Free);
            Require(Inventory.ValidPack(copy) && restored.Find(site.Id)!=null,"saved pack and home both load");
            Require((restored.Workshop & QuestBits.Oil)!=0,"oil quest survives reload");
            int stored=restored.Find(site.Id).Fittings[tank.Id].OilGrams;
            Require(stored==HomeFitting.OilLimit && copy.Pack[0].Charge+stored==3*full.Charge,"reload during pour, tank "+stored+" g, pack "+copy.Pack[0].Charge+" g");
            guest.Slots[1]=full;
            Require(restored.Commit(edit,Free,out _,guest)==HomeRefusal.Changed && guest.Slots[1].Charge==full.Charge,"full tank leaves guest oil alone");
            edit.State=0;
            edit.Amount=-ItemStack.OilCapacity;
            Require(restored.Commit(edit,Free,out _,guest)==HomeRefusal.None && guest.Slots[0].Charge==full.Charge &&
                restored.Find(site.Id).Fittings[tank.Id].OilGrams==stored-full.Charge,"guest draws one canister");
        }

        static IEnumerator Compost()
        {
            Clear();
            BinarySystem.Reset(0);
            HomeSite site=null;
            var anchor=Find(1,1,1.2f,heading:25,clear:1);
            Must(ref site,anchor,HomeKind.Deck,K(0,0));
            var bed=new Vector3(.35f,0,.75f);
            Fit(site,HomeKind.Compost,bed,180,HomeMount.Floor);
            ushort id=site.Lockers.Keys.Single();
            var bin=site.Lockers[id];
            Stand(World(site,new Vector3(-1,.05f,-1)));
            yield return Settle(90);
            IEnumerator See(string name) => View("home-compost-"+name,site,bed+new Vector3(-.64f,1.29f,-1.29f),bed+Vector3.up*.43f,43,false);
            yield return See("empty");
            Require(!bin.Add(Tool.Steel),"only pasture goods fit");
            bin.Put(Tool.Dung,25,0);
            bin.Put(Tool.Cuttings,25,1);
            bin.Put(Tool.Compost,2200,2);
            int before=bin.Revision;
            for(int i=0;i<10;i++) HomeCompost.Step(site,true,true);
            Require(before==bin.Revision && bin.Holds(Tool.Dung)==25 && bin.Holds(Tool.Cuttings)==25,"full output stops before taking a gram");
            for(int i=2;i<bin.Slots.Length;i++) bin.Draw(i,100);
            for(int i=0;i<3;i++) HomeCompost.Step(site,true,true);
            byte stage=site.Fittings[id].State;
            Require(HomeCompost.Stage(stage)==3 && Mathf.Abs(bin.Kg-.25f)<.0001f,"125 g each in the steaming bin");
            yield return See("steam");
            var saved=HomeRecord.Capture(Ledger,0).Sites.Single();
            Require(HomeRecord.Read(saved,0,out var back) && back.Fittings[id].State==stage && back.Lockers[id].Bin,"reload the damp mix");
            for(int i=0;i<100;i++) HomeCompost.Step(back,false,true);
            Require(back.Fittings[id].State==stage && back.Lockers[id].Kg==bin.Kg,"no catch-up while away");
            for(int i=0;i<4;i++)
            {
                HomeCompost.Step(back,true,true);
                HomeCompost.Step(site,true,true);
            }
            Require(bin.Used==1 && bin.Holds(Tool.Compost)==25 && Mathf.Abs(bin.Kg-.15f)<.0001f &&
                back.Lockers[id].Kg==bin.Kg && back.Fittings[id].State==0,"150 g cured, 100 g lost, same after reload");
            yield return See("done");
            bin.Put(Tool.Dung,2,0);
            bin.Put(Tool.Cellarbread,4,1);
            HomeCompost.Step(site,true,true);
            Require(site.Fittings[id].State==0 && bin.Holds(Tool.Cellarbread)==4,"wait for five portions");
            bin.Add(Tool.Cellarbread);
            bin.Add(Tool.Cuttings);
            for(int i=0;i<7;i++) HomeCompost.Step(site,true,true);
            Require(bin.Used==1 && bin.Holds(Tool.Compost)==27,"one bread and one cuttings batch");
            Clear();
        }

        static DualSenseGamepadHID DualSense() => (DualSenseGamepadHID)InputSystem.AddDevice(new InputDeviceDescription
        {
            interfaceName="HID", product="DualSense Wireless Controller", manufacturer="Sony Interactive Entertainment",
            capabilities=new HID.HIDDeviceDescriptor { vendorId=0x54C, productId=0xCE6, usage=5, usagePage=HID.UsagePage.GenericDesktop, inputReportSize=64, outputReportSize=48 }.ToJson()
        });

        // The card and the window with each set of signs, at the smallest size we promise to read.
        static IEnumerator QuestKeys()
        {
            // The stocked printer workshop already earns Iron through Power.
            StartQuestViews();
            place(Yard1,135);
            resizeBoard(1280,800);
            yield return Settle(30);
            // Unplugging the active pad pauses the game. Keep both until the last picture.
            var pads=new List<Gamepad>();
            foreach(string kind in new[]{ "keyboard","dualsense","xbox" })
            {
                game.QuestPin=Quest.Iron;
                game.OpenQuests();
                yield return frames(4);
                Gamepad pad=kind=="keyboard"?null:kind=="xbox"?InputSystem.AddDevice<Gamepad>():DualSense();
                if(pad!=null) pads.Add(pad);
                void Capture(Quest quest,bool window)
                {
                    string label=$"keys-{(window?"window":"visor")}-{kind}-{(int)quest+1}";
                    Require(game.QuestPin==quest && !game.QuestDone(quest) && !game.QuestsHidden &&
                        !game.Paused && game.QuestsOpen==window && game.Hands.OnPad==(pad!=null) &&
                        (pad==null || game.Hands.Sony==(kind=="dualsense")),
                        $"{label} expected {quest}, pin={game.QuestPin} done={game.QuestDone(quest)} hidden={game.QuestsHidden} paused={game.Paused} window={game.QuestsOpen} pad={game.Hands.OnPad} sony={game.Hands.Sony}");
                    keepsake(label);
                }
                for(float down=1;pad!=null && down>=0;down--)
                {
                    using(StateEvent.From(pad,out var ev))
                    {
                        pad.buttonSouth.WriteValueIntoEvent(down,ev);
                        InputSystem.QueueEvent(ev);
                    }
                    InputSystem.Update();
                    yield return frames(2);
                }
                yield return frames(12);
                foreach(var quest in QuestBits.Order)
                {
                    game.CloseQuests();
                    game.QuestPin=quest;
                    yield return frames(20);
                    Capture(quest,false);
                    game.OpenQuests();
                    yield return frames(12);
                    Capture(quest,true);
                }
                game.CloseQuests();
                game.Pack.Unlock(game,printer:null);
                yield return frames(16);
                Require(game.Pack.Open,"inventory open on "+kind);
                keepsake("keys-pack-"+kind);
                game.Pack.Close(game);
                if(game.Book!=null)
                {
                    game.OpenBook();
                    yield return frames(16);
                    keepsake("keys-almanac-"+kind);
                    game.Book.Close();
                }
            }
            // Pulling one out would open the pause menu.
            foreach(var pad in pads) InputSystem.RemoveDevice(pad);
            resizeBoard(1920,1080);
        }

        static IEnumerator PrinterOrder()
        {
            Clear();
            BinarySystem.Reset(0);
            Ledger.Provision(0,50000);
            place(new Vector3(18,0,4),0);
            HomeSite site=null;
            Room(ref site,Find(3,3,2.2f),0,2,0,1,new Dictionary<ushort,HomeKind> { [K(0,0,0,2)]=HomeKind.Door, [K(0,1,0,1)]=HomeKind.Window });
            Fit(site,HomeKind.Lamp,new Vector3(1.5f,2.75f,1.5f),0,HomeMount.Ceiling);
            Fit(site,HomeKind.Lamp,new Vector3(4.5f,2.75f,1.5f),0,HomeMount.Ceiling);
            Fit(site,HomeKind.Printer,new Vector3(3,0,3.9f),180,HomeMount.Floor);
            Fit(site,HomeKind.Furnace,new Vector3(4.7f,0,3.95f),180,HomeMount.Floor);
            Fit(site,HomeKind.Battery,new Vector3(6.6f,0,-1.1f),0,HomeMount.Floor);
            Fill(site,9);
            yield return Settle(120);
            if(only is "home-workshop-mark" or "home-quests" or "home-attributes" or "home-oil-plan" or "home-copper-plan")
            {
                var hud=game.GetComponent<Instruments>();
                hud.enabled=true;
                game.Settings.hud=true;
                typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
                var fire=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Furnace);
                Stand(World(site,fire.Position+new Vector3(.16f,.05f,-1.63f)));
                game.Pack.LoadBelt(true);
                game.Pack.Store.Add(Stuff.Lump(Matter.Iron,.75f),8);
                game.Pack.Store.Add(Stuff.Lump(Matter.Graphite,.7f),9);
                if(only=="home-workshop-mark")
                {
                    game.Settings.markers=true;
                    Stand(World(site,fire.Position+new Vector3(-1,.05f,-3.45f)));
                    game.BeginQuests(null);
                    game.QuestPin=Quest.Steel;
                    yield return Settle(45);
                    yield return Aim(World(site,fire.Position+new Vector3(-.68f,.82f,-.35f)));
                    yield return frames(24);
                    keepsake("furnace-mouse");
                    site.Lockers[fire.Id].Add(Tool.Steel,Furnace.Half);
                    game.QuestPin=Quest.Canister;
                    var device=typeof(Hands).GetProperty("OnPad");
                    device.SetValue(game.Hands,true);
                    yield return frames(22);
                    keepsake("bars-out-pad");
                    device.SetValue(game.Hands,false);
                    Clear();
                    yield break;
                }
                if(only=="home-copper-plan")
                {
                    Ledger.Workshop=0;
                    game.Stores.Clear();
                    game.Pack.Store.Clear();
                    game.BeginQuests(new JourneyRecord { Learned=new[]{ (int)Tool.Lamp }, PinnedQuest=(int)Quest.Lamp,
                        PersonalQuests=(1<<(int)Quest.Iron)|(1<<(int)Quest.Graphite), WorkshopQuests=QuestBits.Workshop & 63 });
                    Require(game.QuestDone(Quest.Lamp) && game.QuestPin==Quest.Lamp && !game.QuestDone(Quest.Copper),"old lamp offers copper without pinning");
                    QuestPlan Plan() => game.QuestText((int)Quest.Copper,site);
                    Require(!Plan().Checked(0),"box needs materials");
                    game.Pack.Store.Put(Tool.Steel,4,10);
                    game.Pack.Store.Put(Tool.Carbon,1,11);
                    Require(Plan().Checked(0) && Plan().Machine==HomeKind.Printer,"existing steel and carbon count");
                    yield return Aim(World(site,fire.Position+new Vector3(0,.92f,-.35f)));
                    game.OpenQuests();
                    hud.QuestInput(Instruments.MenuStep.Down);
                    var input=typeof(Hands).GetProperty("OnPad");
                    foreach(bool wide in new[]{false,true})
                    {
                        resizeBoard(wide?2560:1920,1080);
                        input.SetValue(game.Hands,wide);
                        yield return frames(20);
                        keepsake(wide?"copper-plan-pad":"copper-plan");
                    }
                    game.CloseQuests();
                    input.SetValue(game.Hands,false);
                    game.QuestPin=Quest.Copper;
                    Require(game.Manifest.Box(game.FreightPeer),"take printed box");
                    var load=game.Manifest.CarriedBy(game.FreightPeer);
                    game.Pack.Store.Clear();
                    Require(Plan().Checked(1) && !Plan().Checked(3),"box already paid for");
                    load.Stage=FreightStage.Slung;
                    load.Carrier=-1;
                    Require(Plan().Checked(2) && Plan().Gather==Matter.Copper,"slung box calls for copper scan");
                    load.Take(Stuff.Lump(Matter.Copper,.75f));
                    Require(Plan().Checked(3) && !game.QuestDone(Quest.Copper),"one lump ready to fly");
                    var bin=new ItemStore(ItemStore.Locker);
                    for(int i=0;i<Furnace.Half;i++) bin.Slots[i]=Stuff.Lump(Matter.Iron,.7f);
                    Require(Expedition.Unload(Ledger,bin,load,out var left)==0 && left.Count==1 && !game.QuestDone(Quest.Copper),"full tray keeps copper");
                    bin.Slots[0]=default;
                    Require(Expedition.Unload(Ledger,bin,load,out left)==1 && left.Count==0 && game.QuestDone(Quest.Copper),"partial load completes on transfer");
                    var save=new JourneyRecord();
                    game.CaptureQuests(save);
                    Ledger.Workshop=0;
                    game.BeginQuests(save);
                    Require(game.QuestDone(Quest.Copper) && !game.QuestDone(Quest.Oil),"copper receipt survives Continue independently of oil");
                    Clear();
                    yield break;
                }
                bool attributes=only=="home-attributes",oil=only=="home-oil-plan";
                if(oil)
                {
                    // Free recipes would hide the missing blocks on the furniture card.
                    Ledger.Creative=false;
                    // Both old routes grant both ticks, without sharing a personal receipt.
                    // Clear() drops buildings but leaves the ledger's past receipts.
                    Ledger.Workshop=0;
                    game.BeginQuests(new JourneyRecord { HasQuestHistory=true, PinnedQuest=6, PersonalQuests=QuestBits.Seat });
                    Require(game.QuestDone(Quest.Canister),"legacy canister retained");
                    Require(game.QuestDone(Quest.Seat),"legacy canister also grants furniture");
                    Require((Ledger.Workshop&QuestBits.Seat)==0,"legacy personal credit stays personal");
                    Require(game.QuestPin==Quest.Lamp,"completed legacy pin advances");
                    game.Pack.Store.Slots[2]=ItemStack.Of(Tool.Lamp);
                    game.Pack.Store.Put(Tool.Steel,5,10);
                    game.Stores.Clear();
                    Ledger.Provision(0,0);
                    site.Stock=0;
                    game.BeginQuests(new JourneyRecord { HasQuestHistory=true, PinnedQuest=(int)Quest.Lamp,
                        PersonalQuests=QuestBits.Personal & 255, WorkshopQuests=QuestBits.Workshop & 255 });
                    Require(game.QuestDone(Quest.Canister) && game.QuestDone(Quest.Seat) && !game.QuestDone(Quest.Oil) && game.QuestPin==Quest.Lamp,"old save leaves oil optional");
                    Ledger.Workshop=0;
                    game.Pack.Store.Slots[2]=ItemStack.Of(Tool.Canister);
                    game.BeginQuests(new JourneyRecord { HasQuestHistory=true, SplitQuests=true, PinnedQuest=(int)Quest.Steel,
                        WorkshopQuests=QuestBits.Workshop & 63 });
                    Require(game.QuestPin==Quest.Lamp && game.QuestDone(Quest.Canister),"steel leads to lamp, printed canister counts");
                    game.Pack.Store.Slots[2].Charge=1;
                    game.Pack.Store.Revision++;
                    Require(game.QuestDone(Quest.Canister) && !game.QuestDone(Quest.Seat) && !game.QuestDone(Quest.Oil),"first oil is personal");
                    game.Pack.Store.Slots[2]=ItemStack.Of(Tool.Lamp);
                    game.BeginQuests(new JourneyRecord { SplitQuests=true, PinnedQuest=(int)Quest.Lamp });
                }
                else
                {
                    game.BeginQuests(null);
                    game.QuestPin=attributes?Quest.Iron:only=="home-quests"?Quest.Furnace:Quest.Steel;
                }
                if(only!="home-quests") site.Lockers[fire.Id].Add(Stuff.Lump(Matter.Iron,.75f));
                yield return Settle(40);
                yield return Aim(World(site,fire.Position+new Vector3(0,.92f,-.35f)));
                yield return frames(40);
                if(!attributes && !oil) keepsake("quests-visor");
                yield return Tap(Key.F5);
                yield return frames(40);
                if(attributes)
                {
                    keepsake("first-iron");
                    hud.QuestInput(Instruments.MenuStep.LastPage);
                    yield return frames(12);
                    keepsake("attributes");
                }
                else if(oil)
                {
                    yield return Tap(Key.DownArrow); // Copper by air
                    yield return Tap(Key.DownArrow);
                    yield return frames(12);
                    keepsake("oil-canister");
                    yield return Tap(Key.DownArrow);
                    yield return frames(12);
                    keepsake("oil-at-home");
                }
                else keepsake("quests");
                resizeBoard(2560,1080);
                yield return frames(12);
                if(!oil && only!="home-quests") yield return Tap(Key.DownArrow);
                if(attributes) yield return Tap(Key.DownArrow);
                var pad=DualSense();
                using(StateEvent.From(pad,out var ev))
                {
                    pad.buttonSouth.WriteValueIntoEvent(1f,ev);
                    InputSystem.QueueEvent(ev);
                }
                InputSystem.Update();
                yield return frames(1);
                using(StateEvent.From(pad,out var ev))
                {
                    pad.buttonSouth.WriteValueIntoEvent(0f,ev);
                    InputSystem.QueueEvent(ev);
                }
                InputSystem.Update();
                yield return frames(12);
                if(attributes)
                {
                    keepsake("attributes-pad");
                    hud.QuestInput(Instruments.MenuStep.Back);
                    yield return frames(12);
                    keepsake("first-iron-pad");
                    game.CloseQuests();
                    InputSystem.RemoveDevice(pad);
                    resizeBoard(1920,1080);
                    Clear();
                    yield break;
                }
                if(oil)
                {
                    keepsake("oil-at-home-pad");
                    hud.QuestInput(Instruments.MenuStep.Less);
                    hud.QuestInput(Instruments.MenuStep.Down);
                    yield return frames(12);
                    keepsake("table-and-chair-pad");
                    var dining=game.QuestText((int)Quest.Seat);
                    var table=game.Build.Recipe(HomeKind.Table);
                    Require(table.Why==HomeRefusal.Stock && table.Steel>=table.Cost.Steel &&
                        !dining.Checked(0) && dining.Current.Contains("Craft a table"),"enough steel, only blocks short: "+dining.Current);
                    game.CloseQuests();
                    InputSystem.RemoveDevice(pad);
                    resizeBoard(1920,1080);
                    Clear();
                    yield break;
                }
                keepsake("quests-preview-pad");
                game.CloseQuests();
                game.Pack.Unlock(game,site,fire.Id);
                yield return frames(16);
                keepsake("quests-furnace-pad");
                CheckFinish(Quest.Furnace);
                game.Pack.Close(game);
                InputSystem.RemoveDevice(pad);
                resizeBoard(1920,1080);
                Clear();
                yield break;
            }
            if(only=="home-furnace")
            {
                game.GetComponent<Instruments>().enabled=true;
                var door=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Furnace);
                var oven=Furnaces.Of(site,door.Id);
                Stand(World(site,door.Position+new Vector3(.12f,.05f,-1.35f)));
                yield return Settle(25);
                site.Lockers[door.Id].Put(Stuff.Item(Matter.Quartz),12,0);
                for(int i=0;i<800 && !oven.State.Running;i++) yield return frames(1);
                yield return Settle(35);
                var target=World(site,door.Position+new Vector3(0,.86f,-.35f));
                yield return Aim(target);
                Require(game.AtFurnace(out _,out _) && game.Prompt.Contains("E   Open the furnace"),"furnace door "+game.Prompt);
                keepsake("home-furnace");
                yield return Tap(Key.E);
                Require(game.Pack.Oven==oven,"E opens the furnace");
                game.Pack.Close(game);
                Fill(site,0);
                yield return Settle(35);
                var pad=DualSense();
                void Square(float value)
                {
                    using(StateEvent.From(pad,out var ev))
                    {
                        pad.buttonWest.WriteValueIntoEvent(value,ev);
                        InputSystem.QueueEvent(ev);
                    }
                    InputSystem.Update();
                }
                Square(0);
                yield return Aim(target);
                Square(1);
                yield return frames(1);
                Square(0);
                yield return frames(3);
                Require(game.Hands.OnPad && game.Pack.Oven==oven,"Square opens the furnace");
                game.Pack.Close(game);
                yield return Aim(target);
                yield return frames(8);
                Require(Hands.Print(game.Prompt).Contains("SQUARE") && game.Prompt.Contains("needs power"),"furnace prompt "+game.Prompt);
                keepsake("home-furnace-power");
                InputSystem.RemoveDevice(pad);
                Clear();
                yield break;
            }
            // Machine visibility follows the pilot's eyes even with a separate view camera.
            Stand(World(site,new Vector3(2.25f,.05f,1.95f)));
            yield return Settle(20);
            ushort id=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Printer).Id;
            byte recipe=(byte)Heliopause.Print.Row(Tool.FieldSuit);
            Require(Ledger.Commit(new HomeEdit { Action=HomeAction.Print, Fitting=id,
                Site=site.Id, Revision=site.Revision, State=recipe },Free,out _,new ItemStore(ItemStore.Pack))==HomeRefusal.None,"order a field suit");
            site.Lockers[id].Put(Tool.Steel,2,-1);
            site.Lockers[id].Put(Tool.Wire,2,-1);
            site.Lockers[id].Put(Tool.Carbon,8,-1);
            site.Lockers[site.Fittings.Values.Single(f=>f.Kind==HomeKind.Furnace).Id].Put(Stuff.Item(Matter.Quartz),6,0);
            for(int i=0;i<2400 && site.Printers[id].State.Done<.55f;i++) yield return frames(1);
            Require(site.Printers[id].State.Done>=.55f,"the suit starts after the glass arrives");
            yield return View("home-order",site,new Vector3(2.25f,1.45f,1.95f),new Vector3(3.38f,.74f,3.85f),55,false);
            Clear();
        }

        static Vector3 Sun => Quaternion.Inverse(game.Rotation)*game.Sun.Direction;

        // One home from the first deck to four rooms, in the last light, at
        // night and in the rain.
        static IEnumerator Evening()
        {
            Clear();
            place(new Vector3(18,0,4),0);
            clock(dusk());
            yield return frames(20);
            var low=game.Sun.Direction;
            // Windows look at the low sun, the door to the ship.
            float heading=Mathf.Repeat(Mathf.Round(Mathf.Atan2(low.x,low.z)*Mathf.Rad2Deg/5)*5+90,360);
            var anchor=Find(4,3,2.2f,0,heading);
            HomeSite site=null;
            var openings=new Dictionary<ushort,HomeKind>
            {
                [K(1,0,0,2)]=HomeKind.Door, [K(0,0,0,2)]=HomeKind.Window, [K(2,0,0,1)]=HomeKind.Wall, [K(0,1,0,1)]=HomeKind.Window, [K(0,2,0,2)]=HomeKind.Window, [K(1,2,0,2)]=HomeKind.Wall,
                [K(3,0,0,2)]=HomeKind.Window, [K(4,1,0,1)]=HomeKind.Window
            };
            Must(ref site,anchor,HomeKind.Deck,K(0,0));
            Must(ref site,anchor,HomeKind.Deck,K(1,0));
            Must(ref site,anchor,HomeKind.Wall,K(0,0,0,1));
            Must(ref site,anchor,HomeKind.Window,K(0,0,0,2));
            yield return Settle();
            yield return View("home-grow-1",site,new Vector3(-6.5f,0,-7),new Vector3(2,.9f,.5f),52);
            Room(ref site,anchor,0,1,0,1,openings);
            Fit(site,HomeKind.Lamp,new Vector3(1.5f,2.75f,1.5f),0,HomeMount.Ceiling);
            Fit(site,HomeKind.Lamp,new Vector3(4.45f,2.35f,.9f),270,HomeMount.Wall);
            Fit(site,HomeKind.AirUnit,new Vector3(3.5f,0,4.2f),180,HomeMount.Floor);
            Fit(site,HomeKind.Locker,new Vector3(-1.2f,0,3.5f),90,HomeMount.Floor);
            Fit(site,HomeKind.Panel,new Vector3(4.45f,1.7f,-.3f),270,HomeMount.Wall);
            Fit(site,HomeKind.Battery,new Vector3(1.6f,0,4.2f),180,HomeMount.Floor);
            Fill(site,9);
            Ledger.Commit(new HomeEdit { Action=HomeAction.Name, Site=site.Id, Name="First Light" },Free,out _);
            yield return Settle(90);
            yield return View("home-grow-2",site,new Vector3(-6.5f,0,-7),new Vector3(2,1.2f,.5f),52);
            // The inner wall becomes a door and the next room goes on behind it.
            Must(ref site,anchor,HomeKind.Door,K(2,1,0,1),true);
            Room(ref site,anchor,2,3,0,1,openings);
            Fit(site,HomeKind.Lamp,new Vector3(7.5f,2.75f,1.5f),0,HomeMount.Ceiling);
            Fit(site,HomeKind.AirUnit,new Vector3(9.4f,0,4.2f),180,HomeMount.Floor);
            Must(ref site,anchor,HomeKind.Deck,K(1,-1));
            yield return Settle(90);
            for(int i=0;i<600;i++) site.Air.Step(.25,94,Array.Empty<HomeAir.Door>(),1);
            yield return Settle(10);
            foreach(var r in site.Air.Rooms) Debug.Log(FormattableString.Invariant($"LOOK home room {r.Room.Id} cells {r.Cells} air {r.Oxygen:F1} pressure {r.Pressure:F1} units {r.Units}"));
            yield return View("home-grow-3",site,new Vector3(-6.5f,0,-8),new Vector3(3.5f,1.2f,.5f),56);
            yield return View("home-dusk",site,new Vector3(-7.5f,0,-6.5f),new Vector3(3,1.4f,1),46);
            yield return View("home-dusk-wide",site,new Vector3(-14,0,-15),new Vector3(4,2,1),46);
            yield return View("home-inside",site,new Vector3(.2f,1.62f,-.8f),new Vector3(3.2f,1.1f,3.9f),64,false);
            if(only.StartsWith("home-board-power"))
            {
                Fit(site,HomeKind.Furnace,new Vector3(3.9f,0,1),270,HomeMount.Floor);
                var oven=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Furnace);
                site.Lockers[oven.Id].Put(Stuff.Item(Matter.Quartz),8,0);
                var instruments=game.GetComponent<Instruments>();
                instruments.enabled=true;
                typeof(Instruments).GetProperty("ShowFps").SetValue(instruments,false);
                typeof(Expedition).GetProperty("TestFlight",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).SetValue(game,false);
                resizeBoard(1920,1080);
                var plate=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Panel);
                Vector3 Glass(float x,float y) => World(site,plate.Position+plate.Rotation*new Vector3(-x,y,31.5f)*.001f);
                Stand(World(site,new Vector3(3.39f,.05f,-.43f)));
                yield return Settle(120);
                yield return Aim(Glass(-65,47));
                Require(game.AimedPanel?.Site==site && Furnaces.Of(site,oven.Id).State.Running,"reading the working furnace at First Light");
                if(Wanted("home-board-power")) yield return hold("home-board-power");
                if(Wanted("home-board-power-close") || Wanted("home-board-power-wide"))
                {
                    Stand(World(site,new Vector3(3.83f,.05f,-.31f)));
                    yield return Settle(25);
                    yield return Aim(Glass(124,47));
                    yield return frames(18);
                    var pad=(Gamepad)InputSystem.AddDevice(new InputDeviceDescription
                    {
                        interfaceName="HID", product="DualSense Wireless Controller", manufacturer="Sony Interactive Entertainment",
                        capabilities=new HID.HIDDeviceDescriptor { vendorId=0x54C, productId=0xCE6, usage=5, usagePage=HID.UsagePage.GenericDesktop, inputReportSize=64, outputReportSize=48 }.ToJson()
                    });
                    void Square(float value)
                    {
                        using(StateEvent.From(pad,out var ev))
                        {
                            pad.buttonWest.WriteValueIntoEvent(value,ev);
                            InputSystem.QueueEvent(ev);
                        }
                        InputSystem.Update();
                    }
                    Square(0);
                    if(Wanted("home-board-power-close"))
                    {
                        const int fps=24;
                        using var film=File.Create(Path.Combine(folder,"board-film.txt"));
                        using var audio=new BinaryWriter(File.Create(Path.Combine(folder,"board-audio.txt")));
                        var picture=new Texture2D(1920,1080,TextureFormat.RGB24,false);
                        float prior=Time.captureDeltaTime, volume=AudioListener.volume;
                        Time.captureDeltaTime=1f/fps;
                        AudioListener.volume=game.Settings.volume;
                        Debug.Log($"LOOK board audio {AudioSettings.outputSampleRate}");
                        bool recording=AudioRenderer.Start();
                        try
                        {
                            for(int n=0;n<120;n++)
                            {
                                Look(Glass(Mathf.SmoothStep(124,-130,(n-46)/26f),47));
                                if(n==20) press(new[]{Key.E});
                                if(n==21) press(Array.Empty<Key>());
                                if(n==82) Square(1);
                                if(n==84) Square(0);
                                yield return frames(1);
                                if(n==42) Require(game.Board.Page==4,"E selects Furnace");
                                if(recording)
                                {
                                    int count=AudioRenderer.GetSampleCountForCaptureFrame();
                                    using var buffer=new NativeArray<float>(2*count,Allocator.Temp);
                                    if(count>0 && AudioRenderer.Render(buffer))
                                        foreach(float sample in buffer) audio.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                                }
                                yield return new WaitForEndOfFrame();
                                grabBoard(picture);
                                var jpg=picture.EncodeToJPG(90);
                                film.Write(jpg,0,jpg.Length);
                            }
                        }
                        finally
                        {
                            if(recording) AudioRenderer.Stop();
                            Time.captureDeltaTime=prior;
                            AudioListener.volume=volume;
                            UnityEngine.Object.Destroy(picture);
                        }
                        Require(game.Hands.OnPad && game.Board.Page==0,"Square selects Power");
                        yield return Aim(Glass(-65,47));
                        yield return hold("home-board-power-close");
                    }
                    if(Wanted("home-board-power-wide"))
                    {
                        resizeBoard(2560,1080);
                        yield return Aim(Glass(124,47));
                        Square(1);
                        yield return frames(2);
                        Square(0);
                        yield return frames(14);
                        Require(game.Hands.OnPad && game.Board.Page==4,"Square selects Furnace");
                        yield return hold("home-board-power-wide");
                    }
                    InputSystem.RemoveDevice(pad);
                }
                yield break;
            }
            yield return View("home-board",site,new Vector3(3.7f,1.72f,-.12f),new Vector3(4.45f,1.7f,-.3f),46,false);
            if(Wanted("home-day"))
            {
                BinarySystem.Reset(0);
                yield return frames(30);
                yield return View("home-day",site,new Vector3(-7.5f,0,-6.5f),new Vector3(3,1.4f,1),46);
                yield return View("home-day-steps",site,new Vector3(6.4f,0,-6.6f),new Vector3(3,.3f,-2.8f),46);
            }
            if(Wanted("home-tower"))
            {
                Must(ref site,anchor,HomeKind.Deck,K(2,0,1));
                Must(ref site,anchor,HomeKind.Deck,K(3,0,1));
                Must(ref site,anchor,HomeKind.Deck,K(2,1,1));
                Must(ref site,anchor,HomeKind.Deck,K(3,1,1));
                Room(ref site,anchor,2,3,0,1,new Dictionary<ushort,HomeKind>{ [K(2,0,1,2)]=HomeKind.Window, [K(3,0,1,2)]=HomeKind.Window, [K(2,1,1,1)]=HomeKind.Door },true,1);
                Fit(site,HomeKind.Lamp,new Vector3(7.5f,5.75f,1.5f),0,HomeMount.Ceiling);
                yield return Settle(60);
                yield return View("home-tower",site,new Vector3(-9,0,-11),new Vector3(5,2.6f,1),52);
            }
            if(Wanted("home-night"))
            {
                BinarySystem.Reset(Dark());
                yield return Settle(60);
                yield return View("home-night",site,new Vector3(-7.5f,0,-6.5f),new Vector3(3,1.4f,1),46);
                yield return View("home-night-inside",site,new Vector3(.2f,1.62f,-.8f),new Vector3(3.2f,1.1f,3.9f),64,false);
                yield return View("home-far",site,new Vector3(-96,0,-112),new Vector3(4,2,1),14);
            }
            if(Wanted("home-inside-rain") || Wanted("home-rain-out"))
            {
                BinarySystem.Reset(0);
                game.weather.DebugPanel.Set(game,WeatherPreset.Rain);
                Stand(World(site,new Vector3(3.8f,.05f,.2f)));
                yield return Settle(260);
                yield return hold("home-rain-suit");
                yield return View("home-inside-rain",site,new Vector3(1.9f,1.62f,1.4f),new Vector3(-.4f,1.35f,-1.5f),62,false);
                yield return View("home-rain-out",site,new Vector3(-6.5f,0,-6),new Vector3(2,1.3f,.5f),50);
                Debug.Log($"LOOK home rain indoors sheltered={game.Exposure.Sheltered} exposure={game.weather.StormSound.Exposure:F3} indoors={game.Home.Indoors} suit={game.OnSuit}");
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            }
            if(Wanted("home-lee")) yield return Lee(site);
            Clear();
            yield return frames(5);
        }

        // Shot 31: along the wall that the wind blows away from, where drops came out of the panels.
        static IEnumerator Lee(HomeSite site)
        {
            BinarySystem.Reset(0);
            game.weather.DebugPanel.Set(game,WeatherPreset.Squall);
            Stand(World(site,new Vector3(3.8f,.05f,.2f)));
            yield return Settle(260);
            Vector3 low=Vector3.positiveInfinity, high=Vector3.negativeInfinity;
            foreach(var part in site.Parts.Values)
                if(HomeShape.Slot(part.Key)==HomeShape.Floor) (low,high)=(Vector3.Min(low,HomeShape.Centre(part.Key)),Vector3.Max(high,HomeShape.Centre(part.Key)));
            var origin=World(site,Vector3.zero);
            Vector3 fall=Shader.GetGlobalVector("_RainDown");
            var wind=new Vector3(Vector3.Dot(fall,World(site,Vector3.right)-origin),0,Vector3.Dot(fall,World(site,Vector3.forward)-origin));
            Require(wind.magnitude>.2f,$"the squall slants the rain, {wind.magnitude:F2}");
            int axis=Mathf.Abs(wind.x)>Mathf.Abs(wind.z)?0:2, along=2-axis;
            foreach(bool lee in new[]{true,false})
            {
                float side=Mathf.Sign(wind[axis])*(lee?1:-1), wall=(side>0?high[axis]:low[axis])+side*1.5f;
                Vector3 eye=default, target=default;
                (eye[axis],eye[along])=(wall+side*1.1f,low[along]-3.4f);
                (target[axis],target.y,target[along])=(wall+side*.5f,1.9f,high[along]);
                yield return View(lee?"home-lee":"home-lee-windward",site,eye,target,64);
            }
            // And behind a solar panel, looking up into the wind at its back.
            float way=Mathf.Sign(wind[axis]);
            var foot=Vector3.zero;
            (foot[axis],foot[along])=((way>0?high[axis]:low[axis])+way*9,(low[along]+high[along])*.5f);
            site.Plan(foot,out double e,out double n);
            Require(game.Home.Ground(OceanWorld.World,e,n,out float ground),"ground for a panel");
            foot.y=ground-site.Anchor.Level;
            Fit(site,HomeKind.Solar,foot,0,HomeMount.Ground);
            yield return Settle(60);
            var back=foot;
            back[axis]+=way*3.2f;
            back.y+=1.0f;
            yield return View("home-lee-panel",site,back,foot+Vector3.up*1.3f,70,false);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
        }

        static double Dark()
        {
            for(double t=0;t<SolarSystem.Period;t+=SolarSystem.Period/2000)
                if(SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,game.Local.Position.y,t).Direction.y is <-.12f and >-.3f) return t;
            throw new InvalidOperationException("No night over this site.");
        }

        static IEnumerator Glasshouse()
        {
            Clear();
            BinarySystem.Reset(0);
            Ledger.Provision(0,3000);
            game.Pack.Reset();
            SupplyFrames(100);
            game.Stores.Put(Tool.Glass,60,-1);
            var anchor=Find(4,5,.65f,from:23,to:40);
            anchor.East+=1.5;
            anchor.North+=9;
            Require(game.Home.Ground(anchor.World,anchor.East,anchor.North,out anchor.Level),"pad ground");
            var pad=new HomeFitting { Kind=HomeKind.Pad, Mount=HomeMount.Ground };
            var no=Ledger.Commit(new HomeEdit { Action=HomeAction.Place, Kind=pad.Kind, Anchor=anchor, Spot=pad },Free,out var site);
            Require(no==HomeRefusal.None,$"clear platform {no}");
            ushort paving=site.Pads.Keys.Single();
            for(int i=0;i<16;i++) Ledger.Lay(site,paving,i);
            var bay=new Vector3(4,0,-7);
            site.Plan(bay,out var e,out var n);
            Require(game.Home.Ground(anchor.World,e,n,out float y),"charger ground");
            bay.y=y-anchor.Level;
            Fit(site,HomeKind.Charger,bay,0,HomeMount.Ground);
            place(World(site,new Vector3(-1.5f,.3f,-5.8f)),0);
            yield return Settle(40);
            yield return Tap(Key.Digit8);
            yield return Take(HomeKind.Greenhouse);
            yield return Aim(World(site,new Vector3(-1.5f,.1f,-.35f)));
            Require(game.Build.Ready,$"clear paving {game.Build.Why} {game.Build.Note}");
            yield return Click();
            var house=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Greenhouse);
            var again=house;
            again.Id=0;
            Require(Ledger.TestFit(site,again,0,Free)==HomeRefusal.Room,"frame reserves both cells");
            yield return Tap(Key.Digit8);
            place(World(site,new Vector3(-5,0,-6)),0);
            yield return Hurry(90,()=>site.Fittings[house.Id].State==Greenhouse.Closed);
            Require(Greenhouse.Pickup(site,house.Id,out var pose),$"finished greenhouse {Tell(site)}");
            Require(Ledger.Commit(new HomeEdit { Action=HomeAction.Remove, Fitting=paving, Found=HomeKind.Pad,
                Site=site.Id, Revision=site.Revision },Free,out _)==HomeRefusal.Load,"paving stays");
            Require(Ledger.Commit(new HomeEdit { Action=HomeAction.SetState, Fitting=house.Id, State=Greenhouse.Open,
                Site=site.Id, Revision=site.Revision },Free,out _)==HomeRefusal.None,"open door");
            yield return Hurry(20);
            var saved=HomeRecord.Capture(Ledger,0);
            Clear();
            HomeRecord.Restore(saved,Ledger,0,game.Home);
            site=Ledger.Sites.Single();
            yield return Settle(40);
            Require(Greenhouse.Pickup(site,house.Id,out var restored) && pose==restored &&
                site.Fittings.Values.Count(f=>f.Kind==HomeKind.Greenhouse)==1 &&
                game.Home.Of(site).Doors.Single().Aperture==1,"Continue keeps one greenhouse and its open door");
            yield return shot("home-greenhouse",World(site,new Vector3(4.2f,2,-8.7f)),World(site,new Vector3(-1.5f,1.45f,0)),36);
        }

        static IEnumerator DrayYard(HomeSite site)
        {
            // Two raised, leaning decks. The first is missing one outer plate.
            ushort next=100;
            HomeFitting Yard(int centre)
            {
                for(int x=-6;x<=6;x+=6)
                for(int z=-15;z<=15;z+=6)
                {
                    var f=new HomeFitting { Kind=HomeKind.Pad, Mount=HomeMount.Ground, Id=next++ };
                    f.Set(new Vector3(centre+x,0,z),0);
                    site.Fittings.Add(f.Id,f);
                    site.Pads.Add(f.Id,new PadWork { Laid=ushort.MaxValue, Sided=true, Lift=(short)(850+z*20), LeanZ=200 });
                }
                Fit(site,HomeKind.DrayOutline,new Vector3(centre,.85f,0),180,HomeMount.Ground);
                return site.Fittings.Values.Single(f=>f.Kind==HomeKind.DrayOutline && f.Position.x==centre);
            }
            HomeRefusal Order(ushort id,HomeShipOrder.Request request) =>
                Ledger.Commit(new HomeEdit { Action=HomeAction.ShipOrder, Site=site.Id, Revision=site.Revision,
                    Fitting=id, State=(byte)request },Free,out _);
            var first=Yard(15);
            var second=Yard(42);
            site.Pads[100].Laid=0xfffe;
            Require(Order(first.Id,HomeShipOrder.Request.Start)==HomeRefusal.ShipBerth,"one missing plate blocks the first berth");
            Require(Order(second.Id,HomeShipOrder.Request.Start)==HomeRefusal.None,"second berth is independent");
            Ledger.Lay(site,100,0);
            Require(Order(first.Id,HomeShipOrder.Request.Start)==HomeRefusal.None,"completed berth takes its own order");
            site.Lockers[first.Id].Slots[0]=ItemStack.Of(Stuff.Item(Matter.Iron));
            Require(Order(first.Id,HomeShipOrder.Request.Give)==HomeRefusal.None && site.Lockers[first.Id].Empty,"tray takes raw iron");
            var saved=HomeRecord.Capture(Ledger,0);
            Clear();
            HomeRecord.Restore(saved,Ledger,0,game.Home);
            site=Ledger.Sites.Single();
            var orders=HomeShipOrder.Capture(site);
            Require(orders.Single(o=>o.Fitting==first.Id).Grams[0]==3000 && orders.Single(o=>o.Fitting==second.Id).Grams[0]==0,"Continue keeps iron separate");
            var pose=site.DrayPose(site.Fittings[first.Id]);
            Require(site.DrayBerth(site.Fittings[first.Id]) && pose==site.DrayPose(first),"Continue keeps the berth");
            CheckFeet(pose);
            yield return frames(60);
            if(only is "home-dray-keel" or "home-dray-wire" or "home-dray-fit")
            {
                var order=site.Ships[first.Id];
                var tray=site.Lockers[first.Id];
                void Give(Tool item,int count)
                {
                    while(count>0)
                    {
                        int n=Math.Min(count,Items.Of(item).Limit);
                        tray.Slots[0]=ItemStack.Of(item,n);
                        if(item==Tool.Canister) tray.Slots[0].Charge=ItemStack.OilCapacity;
                        if(!order.Give(tray,order.MissingKg) || !tray.Empty) throw new InvalidOperationException($"Rejected {item}");
                        count-=n;
                    }
                }
                Give(Stuff.Item(Matter.Iron),333);
                Give(Stuff.Item(Matter.Graphite),84);
                Give(Tool.Wire,60);
                Give(Tool.Glass,20);
                Give(Tool.Carbon,30);
                Give(Tool.Aluminium,40);
                Give(Tool.Circuits,12);
                Give(Tool.Canister,20);
                Require(order.Supplied && order.Prompt(site,first).Contains("Place a builder"),"supplied order needs a builder");
                Require(site.Ships[second.Id].Prompt(site,second).Contains("Missing") && !site.Ships[second.Id].Supplied,
                    "the incomplete order still lists missing goods");
                var paid=HomeShipOrder.Capture(site).Single(o=>o.Fitting==first.Id);
                if(only is "home-dray-wire" or "home-dray-fit")
                {
                    for(int i=0;i<DraySlip.States;i++) Ledger.FinishHullStage(site,first.Id);
                    yield return frames(12);
                    Vector3 Point(Vector3 p) => World(site,pose.MultiplyPoint3x4(p));
                    void Aim(Vector3 socket,bool aft)
                    {
                        var boots=new Vector3(-4,0,socket.z);
                        Stand(Point(boots));
                        var eye=Point(boots+Vector3.up*1.6f);
                        Require(game.Home.AimWire(new Ray(eye,Point(socket)-eye),Expedition.HandReach,out var yard,out var id,out bool rear) &&
                            yard.Site==site && id==first.Id && rear==aft,"socket within reach from the platform");
                    }
                    HomeRefusal Wire(HomeShipOrder.Request request) => Ledger.Commit(new HomeEdit {
                        Action=HomeAction.ShipOrder,Site=site.Id,Revision=site.Revision,Fitting=first.Id,State=(byte)request },game.Home,out _);
                    Aim(HomeShipOrder.Aft.Seat,true);
                    Require(Wire(HomeShipOrder.Request.Connect)==HomeRefusal.Changed,"cannot finish without taking the plug");
                    Aim(HomeWiring.Loose,false);
                    Require(Wire(HomeShipOrder.Request.Take)==HomeRefusal.None && Wire(HomeShipOrder.Request.Connect)==HomeRefusal.Reach,
                        "must walk the cable aft");
                    Resume();
                    yield return frames(12);
                    Require(order.Stage==HomeShipOrder.Step.Wiring && order.Carrier<0,"unfinished cable returns to the bracket");
                    Aim(HomeShipOrder.Feed.Seat,false);
                    Require(Wire(HomeShipOrder.Request.Take)==HomeRefusal.None,"take cable again");
                    Aim(HomeShipOrder.Aft.Seat,true);
                    Require(Wire(HomeShipOrder.Request.Connect)==HomeRefusal.None && Wire(HomeShipOrder.Request.Connect)==HomeRefusal.Changed,
                        "one connection only");
                    Resume();
                    Require(order.Stage==HomeShipOrder.Step.Engines && HomeShipOrder.Capture(site).Single(o=>o.Fitting==first.Id).Grams.SequenceEqual(paid.Grams),
                        "Continue keeps the cable and the original payment");
                    bool fit=only=="home-dray-fit";
                    if(fit)
                    {
                        yield return frames(15);
                        Require(Wire(HomeShipOrder.Request.Helm)==HomeRefusal.Changed,"helm waits for engines");
                        Require(Wire(HomeShipOrder.Request.StarboardEngine)==HomeRefusal.Changed,"port engine first");
                        var deck=game.Home.Of(site).Slips[first.Id];
                        Physics.SyncTransforms();
                        foreach(var floor in new Vector3[]{new(-3.3f,.6f,6.5f),new(-1,1.25f,6.5f),new(0,1.98f,8.5f),new(0,2.65f,13)})
                            Require(Physics.Raycast(Point(floor+Vector3.up*.35f),-deck.transform.up,out var hit,.7f) &&
                                hit.transform.IsChildOf(deck.transform),"walkable Dray at "+floor);
                        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(folder,"fitting"));
                        var reel=new Reel("fitting/dray",1/24f);
                        Time.captureDeltaTime=1/24f;
                        foreach(var station in HomeShipOrder.Stations)
                        {
                            bool helm=station.request==HomeShipOrder.Request.Helm;
                            var at=station.mount.center;
                            var feet=helm?new Vector3(0,2.65f,12.86f):new Vector3(at.x,0,at.z+.96f);
                            Physics.SyncTransforms();
                            Require(Physics.Raycast(Point(feet+Vector3.up*.5f),Point(feet)-Point(feet+Vector3.up),out var floorHit,1),
                                "floor under "+station.name);
                            Debug.Log($"LOOK floor {floorHit.collider.name} at {floorHit.distance}, feet {feet}");
                            Stand(floorHit.point+Vector3.up*.08f);
                            var eye=Point(feet+Vector3.up*1.6f);
                            var ray=new Ray(eye,Point(at)-eye);
                            Require(game.Home.AimMount(ray,Expedition.HandReach,out var yard,out var key,out int index) &&
                                yard.Site==site && key==first.Id && HomeShipOrder.Stations[index].request==station.request,
                                "within reach of "+station.name);
                            yield return HomeViews.Aim(Point(at));
                            Require(game.Prompt.Contains(station.name),"aim at "+station.name+" saw "+game.Prompt);
                            game.enabled=false;
                            for(int n=0;n<12;n++) yield return reel.Next();
                            game.enabled=true;
                            int revision=site.Revision;
                            yield return Tap(Key.E);
                            Debug.Log($"LOOK fitted {station.name} stage {order.Stage}, revision {revision} to {site.Revision}, prompt {game.Prompt}, message {game.Message}, feet {pose.inverse.MultiplyPoint3x4(game.Home.Into(site,game.transform.position))}");
                            game.enabled=false;
                            for(int n=0;n<33;n++) yield return reel.Next();
                            game.enabled=true;
                            Require(order.Stage==station.stage+1 && site.Revision==revision+1,$"one installation of {station.name}, got {order.Stage}, revision {revision} to {site.Revision}, prompt {game.Prompt}, message {game.Message}");
                            Require(Ledger.Commit(new HomeEdit { Action=HomeAction.ShipOrder,Site=site.Id,Revision=revision,
                                Fitting=first.Id,State=(byte)station.request,Peer=1 },Free,out _)!=HomeRefusal.None &&
                                Wire(station.request)==HomeRefusal.Changed,"racing and repeated requests refused");
                            Resume();
                            yield return frames(12);
                            Require(order.Stage==station.stage+1 && site.DrayPose(first)==pose &&
                                HomeShipOrder.Capture(site).Single(o=>o.Fitting==first.Id).Grams.SequenceEqual(paid.Grams),
                                "Continue keeps "+station.name+", pose and payment");
                        }
                        reel.End();
                    }
                    var wired=CrewHomes.Encode(site,default,null,null,true);
                    Clear();
                    using var joining=new CrewSession(game);
                    using var visitor=new CrewHomes(joining,game);
                    using var data=new System.IO.BinaryReader(new System.IO.MemoryStream(wired));
                    Require(visitor.Receive(0,data)==Verdict.Applied,"guest accepts the wired Dray");
                    site=Ledger.Sites.Single();
                    yield return frames(30);
                    Require(site.Ships[first.Id].Stage==(fit?HomeShipOrder.Step.Complete:HomeShipOrder.Step.Engines) && game.Home.Of(site).Wiring.ContainsKey(first.Id),
                        "guest sees wiring on the skin");
                    if(fit)
                    {
                        Require(game.Home.Of(site).Slips[first.Id].Standing.Any(p=>p.Path.EndsWith("8-8")),"guest sees helm");
                        yield return shot(only,Point(new Vector3(-.38f,4.18f,12.63f)),Point(new Vector3(.1f,3.49f,14.58f)),70);
                        yield break;
                    }
                    yield return shot(only,Point(new Vector3(-4.45f,1.61f,3.55f)),Point(new Vector3(-2.7f,1.45f,.1f)),58);
                    yield break;
                }
                var bay=new HomeFitting { Id=200, Kind=HomeKind.Charger, Mount=HomeMount.Ground };
                bay.Set(new Vector3(12.7f,1.15f,15),180);
                site.Fittings.Add(bay.Id,bay);
                site.Crews.Add(bay.Id,new RobotCrew(bay.Id));
                var other=paid;
                other.Fitting=second.Id;
                site.Ships.Remove(second.Id);
                Require(HomeShipOrder.Restore(site,other),"second berth has its own paid order");
                var far=bay;
                far.Id=201;
                far.Set(new Vector3(39.7f,1.15f,15),180);
                site.Fittings.Add(far.Id,far);
                site.Crews.Add(far.Id,new RobotCrew(far.Id));
                game.Home.Of(site).Stale=true;
                RobotUnit Worker() => HomeShipOrder.Builder(site,first.Id);
                void Resume()
                {
                    var record=HomeRecord.Capture(Ledger,0);
                    Clear();
                    HomeRecord.Restore(record,Ledger,0,game.Home);
                    site=Ledger.Sites.Single();
                    order=site.Ships[first.Id];
                }
                yield return Hurry(40,()=>Worker() is RobotUnit u && u.Leg<u.Legs.Count && u.Legs[u.Leg].Kind==RobotLeg.Sort.Weld && u.Time>1);
                Require(Worker() is RobotUnit active && active.Leg<active.Legs.Count && active.Legs[active.Leg].Kind==RobotLeg.Sort.Weld &&
                    site.Crews[bay.Id].Units.Count(u=>u.Out)==1,"one crawler welding at the supplied berth");
                Require(Ledger.Commit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id, Revision=site.Revision,
                    Fitting=bay.Id, Found=bay.Kind },Free,out _)==HomeRefusal.Busy,"active builder keeps its charger");
                int leg=Worker().Leg;
                float elapsed=Worker().Time;
                site.Pads[100].Laid=0xfffe;
                site.Revision++;
                int reserved=site.Stock;
                yield return Hurry(300,()=>site.SlipState(second.Id)==1);
                Require(site.SlipState(second.Id)==1 && HomeShipOrder.Builder(site,second.Id)!=null,"other builder reaches ribs independently");
                yield return Hurry(90);
                Require(Worker().Leg==leg && Worker().Time==elapsed && order.Prompt(site,first).Contains(HomeLedger.Explain(HomeRefusal.ShipBerth)),
                    "a gap pauses the weld and tells the player why");
                Ledger.Lay(site,100,0);
                Resume();
                Require(Worker()?.Leg==leg,"Continue keeps the weld");
                for(int stage=1;stage<=DraySlip.States;stage++)
                {
                    yield return Hurry(300,()=>site.SlipState(first.Id)==stage);
                    game.Home.Tick(1/30f); // Rebuild the slip after the last weld.
                    Require(site.SlipState(first.Id)==stage && game.Home.Of(site).Slips[first.Id].State==stage,
                        $"first hull reaches {stage}, builder {Worker()?.Leg}, held {Worker()?.Held}, charge {Worker()?.Charge}");
                    if(stage!=2) continue;
                    yield return Hurry(25,()=>Worker()?.Leg==3);
                    int loadLeg=Worker().Leg;
                    int otherStage=site.SlipState(second.Id);
                    Resume();
                    Require(Worker()?.Leg==loadLeg && site.SlipState(second.Id)==otherStage && otherStage>stage,
                        "Continue keeps separate stages and the active load");
                }
                Require(Worker()==null && site.SlipState(second.Id)==5 && order.Prompt(site,first).Contains("wiring") &&
                    site.Stock==reserved && HomeShipOrder.Capture(site).All(o=>o.Grams.SequenceEqual(paid.Grams)),
                    "both skins wait for wiring with the original payments");
                Resume();
                yield return frames(10);
                Require(game.Home.Of(site).Slips[first.Id].State==5,"Continue draws the skin");
                var packet=CrewHomes.Encode(site,default,null,null,true);
                int stock=site.Stock;
                Require(Order(first.Id,HomeShipOrder.Request.Cancel)==HomeRefusal.None && site.Stock==stock+paid.Grams.Last()/1000,"earth returned");
                int returned=0;
                while(true)
                {
                    var slots=site.Lockers[first.Id].Slots;
                    foreach(var stack in slots) if(!stack.Empty && !stack.Equals(paid.Cargo[paid.Cargo.Length-1-returned++])) throw new InvalidOperationException("Wrong stack returned");
                    Array.Clear(slots,0,slots.Length);
                    if(!site.Ships.ContainsKey(first.Id)) break;
                    Require(Order(first.Id,HomeShipOrder.Request.Collect)==HomeRefusal.None,"collect next tray");
                }
                yield return frames(3);
                Require(returned==paid.Cargo.Length && Order(first.Id,HomeShipOrder.Request.Cancel)==HomeRefusal.Changed &&
                    !game.Home.Of(site).Slips.ContainsKey(first.Id),"cancellation clears skin and returns cargo once");
                Clear();
                using var session=new CrewSession(game);
                using var guest=new CrewHomes(session,game);
                using var reader=new System.IO.BinaryReader(new System.IO.MemoryStream(packet));
                Require(guest.Receive(0,reader)==Verdict.Applied,"joining guest accepts the yard");
                site=Ledger.Sites.Single();
                yield return frames(30);
                Require(game.Home.Of(site).Slips.Count==2 && game.Home.Of(site).Slips.Values.All(s=>s.State==5 && s.Standing.Any()),
                    "joining guest sees both skinned hulls");
                yield return View("home-dray-keel",site,new Vector3(-3,6,-24),new Vector3(19,3,0),54,false);
                yield break;
            }
            yield return View("home-dray-yard",site,new Vector3(-5,7,-23),new Vector3(15,3,0),65,false);

            static void CheckFeet(Matrix4x4 pose)
            {
                foreach(var leg in ShipType.Dray.Legs)
                {
                    var foot=pose.MultiplyPoint3x4(leg.Sole+Vector3.up*1.25f);
                    Require(Mathf.Abs(foot.y-.85f-foot.z*.02f)<.001f,"Dray sole on the tilted deck");
                }
            }
        }

        static IEnumerator Shelter()
        {
            Clear();
            BinarySystem.Reset(0);
            var anchor=Find(1,1,1.2f,0,25);
            var no=Ledger.Commit(new HomeEdit { Action=HomeAction.Bundle, Key=HomeShape.Origin, Kind=HomeKind.FieldFloor, Anchor=anchor, Amount=2|3<<2 },Free,out var site);
            Require(no==HomeRefusal.None,"a kit stands on open ground");
            place(World(site,new Vector3(0,0,-5.5f)),25);
            yield return frames(10);
            // Repeat beside the player to check the first frame of local placement.
            Ledger.Drop(site);
            no=Ledger.Commit(new HomeEdit { Action=HomeAction.Bundle, Key=HomeShape.Origin, Kind=HomeKind.FieldFloor, Anchor=anchor, Amount=2|3<<2 },Free,out site);
            Require(no==HomeRefusal.None,"and again beside the player");
            yield return frames(1);
            var shelter=game.Home.Of(site);
            Require(shelter.Rising.Count==0 && shelter.Doors.Count==1 && shelter.Doors[0].Leaves.All(leaf=>leaf.enabled),
                "the door is solid on the first frame");
            Require(shelter.Sockets.Count==1 && shelter.Sockets[0].mount.gameObject.activeInHierarchy,
                "the cell socket stands with its wall");
            if(only is "home-dray-yard" or "home-dray-keel" or "home-dray-wire" or "home-dray-fit")
            {
                yield return DrayYard(site);
                Clear();
                yield break;
            }
            if(only.StartsWith("home-dray"))
            {
                var centre=new Vector3(11,0,0);
                site.Plan(centre,out double east,out double north);
                Require(game.Home.Ground(anchor.World,east,north,out float y),"ground for the outline");
                centre.y=y-anchor.Level;
                int stock=Ledger.Stock(0)+site.Stock;
                Fit(site,HomeKind.DrayOutline,centre,180,HomeMount.Ground);
                Require(stock==Ledger.Stock(0)+site.Stock,"the drawing is free");
                var saved=HomeRecord.Capture(Ledger,0);
                Clear();
                HomeRecord.Restore(saved,Ledger,0,game.Home);
                site=Ledger.Sites.Single();
                var outline=site.Fittings.Values.Single(f=>f.Kind==HomeKind.DrayOutline);
                Require((outline.Position-centre).magnitude<.03f && outline.Yaw==12,"Continue keeps the outline");
                var packet=CrewHomes.Encode(site,default,null,null,true);
                Clear();
                using var session=new CrewSession(game);
                using var guest=new CrewHomes(session,game);
                using var reader=new System.IO.BinaryReader(new System.IO.MemoryStream(packet));
                Require(guest.Receive(0,reader)==Verdict.Applied,"guest accepts the shelter");
                site=Ledger.Sites.Single();
                Require(site.Fittings[outline.Id].Equals(outline),"guest has the same outline");
                yield return frames(60);
                var plans=game.Home.Of(site).Outlines;
                Require(plans.Count==1,"guest draws the Dray");
                var eye=new Vector3(-5.5f,0,-6);
                var target=centre+Vector3.up*3;
                if(only=="home-dray-cost")
                {
                    game.enabled=false;
                    var from=World(site,eye+Vector3.up*1.65f);
                    game.eyes.transform.SetPositionAndRotation(from,Quaternion.LookRotation(World(site,target)-from));
                    game.eyes.fieldOfView=72;
                    var pose=plans[0];
                    var timing=new FrameTiming[1];
                    var gpu=new[]{new List<double>(),new List<double>()};
                    for(int i=0;i<480;i++)
                    {
                        int side=i/60%2;
                        if(i%60==0) { plans.Clear(); if(side==1) plans.Add(pose); }
                        FrameTimingManager.CaptureFrameTimings();
                        yield return frames(1);
                        if(i%60>12 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0)
                            gpu[side].Add(timing[0].gpuFrameTime);
                    }
                    foreach(var times in gpu)
                    {
                        times.Sort();
                        Debug.Log($"LOOK Dray visible={times==gpu[1]} samples={times.Count} median GPU ms={times.ElementAtOrDefault(times.Count/2):F3} {Screen.width}x{Screen.height}");
                    }
                    game.enabled=true;
                }
                yield return View("home-dray-near",site,eye,target,72);
                yield return View("home-dray-helm",site,centre+new Vector3(0,3.89f,-14.22f),centre+new Vector3(0,3,-18),82,false);
                yield return View("home-dray-hill",site,new Vector3(-23,15,-31),target,43,false);
                Clear();
                yield break;
            }
            if(only=="home-leak")
            {
                var back=K(0,1,0,HomeShape.South);
                var right=K(1,0,0,HomeShape.West);
                Require(game.Home.Tear(site.Id,back) && game.Home.Tear(site.Id,right),"two torn shelter walls");
                var at=World(site,new Vector3(1.455f,1.375f,0));
                game.Home.Seal(at,(World(site,Vector3.zero)-World(site,Vector3.right)).normalized,1,game.Home.Of(site).Shell);
                Require(site.Parts[right].Condition==PanelCondition.Patched,"foam seals only the right wall");
                site.Air.Set(site.Rooms[0].Id,HomeAir.Standard,100);
                yield return frames(3);
                yield return View("home-leak",site,new Vector3(-.94f,1.63f,-.94f),new Vector3(.74f,1.35f,.74f),42,false);
            }
            yield return View("home-shelter-socket",site,new Vector3(1.86f,1.58f,-3.55f),new Vector3(.42f,1.28f,-1.5f),61,false);
            yield return View("home-shelter",site,new Vector3(-3.6f,0,-5.2f),new Vector3(0,1.3f,0),52);
            yield return View("home-shelter-inside",site,new Vector3(-1,1.62f,1.1f),new Vector3(.7f,1.2f,-1.3f),70,false);
            if(Wanted("home-shelter-storm"))
            {
                BinarySystem.Reset(dusk());
                game.weather.DebugPanel.Set(game,WeatherPreset.Squall);
                yield return Settle(300);
                yield return View("home-shelter-storm",site,new Vector3(-4.6f,0,-5.6f),new Vector3(.2f,1.3f,0),54);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            }
            Clear();
            yield return frames(5);
        }

        // Real hillsides of ten to thirty degrees, somewhere else on this world.
        static IEnumerator Slopes()
        {
            Clear();
            BinarySystem.Reset(0);
            uint seed=1;
            int refused=0;
            bool again=false;
            var grades=new[]{10,20,30};
            for(int g=0;g<grades.Length;g+=again?0:1)
            {
                int degrees=grades[g];
                again=false;
                HomeAnchor anchor=default;
                // One level of four decks reaches down three metres at most.
                int w=degrees<30?2:1;
                float across=3*w*Mathf.Tan(degrees*Mathf.Deg2Rad);
                for(int tries=0;tries<40 && anchor.Level==0;tries++)
                {
                    // Vesper is gentle. Look on the other worlds before giving up.
                    OceanWorld.World=tries<14?0:1+tries%3;
                    var site=LandingSite.Find(++seed);
                    game.enabled=false;
                    game.Local.Park(site);
                    game.StopTurn(site.Pose);
                    for(int turn=0;turn<4 && anchor.Level==0;turn++)
                        try { anchor=Find(w,w,across*1.25f,across*.8f,turn*45,22,64,true); }
                        catch(InvalidOperationException) {}
                }
                game.enabled=true;
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                if(anchor.Level==0) { Debug.Log($"LOOK home no slope of {degrees} degrees found"); continue; }
                yield return frames(90);
                // The terrain in the collider is the one that counts.
                HomeSite home=null;
                float top=float.NegativeInfinity;
                var draft=new HomeSite { Anchor=anchor };
                var plan=w==2?new[]{K(0,0),K(1,0),K(0,1),K(1,1)}:new[]{K(0,0)};
                foreach(var key in plan) if(HomeLedger.Relief(draft,key,game.Home,out _,out float high)) top=Mathf.Max(top,high);
                anchor.Level=top+.16f;
                draft.Anchor=anchor;
                var no=HomeRefusal.None;
                foreach(var key in plan)
                    if(no==HomeRefusal.None) no=game.Home.Blocked(draft,key,HomeKind.Deck);
                if(no!=HomeRefusal.None)
                {
                    Debug.Log($"LOOK home slope {degrees} refused in words: {HomeLedger.Explain(no)}");
                    if(++refused<14) { again=true; continue; }
                    refused=0;
                    continue;
                }
                refused=0;
                if(w==2) yield return Slope(anchor,degrees);
                foreach(var key in plan) Must(ref home,anchor,HomeKind.Deck,key);
                // The door goes to the side with the shortest way down.
                var doors=new[]{new Vector3(0,0,-1.5f),new Vector3(0,0,w*3-1.5f),new Vector3(-1.5f,0,0),new Vector3(w*3-1.5f,0,0)};
                int best=-1, fewest=99;
                for(int i=0;i<4;i++)
                {
                    var way=i switch { 0=>Vector3.back, 1=>Vector3.forward, 2=>Vector3.left, _=>Vector3.right };
                    if(game.Home.Flight(home,doors[i],way,out int treads,out _,out _) && treads>1 && treads<fewest) (best,fewest)=(i,treads);
                }
                Require(best>=0,$"a slope of {degrees} degrees has a way down");
                var entry=best switch { 0=>K(0,0,0,2), 1=>K(0,w,0,2), 2=>K(0,0,0,1), _=>K(w,0,0,1) };
                var outward=best switch { 0=>Vector3.back, 1=>Vector3.forward, 2=>Vector3.left, _=>Vector3.right };
                var at=doors[best];
                Room(ref home,anchor,0,w-1,0,w-1,new Dictionary<ushort,HomeKind>{ [entry]=HomeKind.Door, [K(1,0,0,2)]=HomeKind.Window, [K(1,2,0,2)]=HomeKind.Window, [K(2,1,0,1)]=HomeKind.Window });
                yield return Settle(60);
                var view=game.Home.Of(home);
                float leg=0, float_=0, rise=0;
                foreach(var p in view.Pieces)
                {
                    if(p.Part==HomeParts.Part.Leg) leg=Mathf.Max(leg,p.Pose.lossyScale.y);
                    if(p.Part!=HomeParts.Part.Pad) continue;
                    var foot=p.Pose.MultiplyPoint3x4(Vector3.zero);
                    home.Plan(foot,out double e,out double n);
                    game.Home.Ground(OceanWorld.World,e,n,out float y);
                    float_=Mathf.Max(float_,Mathf.Abs(foot.y+home.Anchor.Level-y));
                }
                foreach(var p in home.Parts.Values)
                    if(HomeShape.Slot(p.Key)==0 && HomeShape.Storey(p.Key)==2)
                    {
                        HomeLedger.Relief(home,p.Key,game.Home,out _,out float high);
                        Require(high<home.Anchor.Level-.02f,"no ground comes up through a deck");
                    }
                Fit(home,HomeKind.Lamp,new Vector3(0,2.75f,0),0,HomeMount.Ceiling);
                foreach(var step in view.Steps) rise=Mathf.Max(rise,step.Value);
                Require(float_<.05f,FormattableString.Invariant($"every pad stands on the ground within {float_*100:F1} cm, longest leg {leg:F2} m"));
                Require(rise<=HomeField.Riser+.001f,FormattableString.Invariant($"no step is higher than {rise*100:F1} cm, {fewest} of them"));
                // Up on foot, without a jump.
                var foot0=at+outward*(fewest*HomeField.Going+1.1f);
                home.Plan(foot0,out double fe,out double fn);
                game.Home.Ground(OceanWorld.World,fe,fn,out float fy);
                Stand(World(home,new Vector3(foot0.x,fy-home.Anchor.Level+.1f,foot0.z)));
                Ledger.Commit(new HomeEdit { Action=HomeAction.SetState, Site=home.Id, Key=entry, State=HomePart.Open },Free,out _);
                yield return Settle(30);
                int jumps=game.Feet.Jumps;
                press(new[]{Key.W});
                for(int i=0;i<330 && Vector3.Dot(game.Home.Into(home,game.transform.position)-at,outward)>-.8f;i++)
                {
                    Look(World(home,at-outward*3+Vector3.up*1.5f));
                    yield return frames(1);
                }
                press(Array.Empty<Key>());
                var inside=game.Home.Into(home,game.transform.position);
                Require(Vector3.Dot(inside-at,outward)<-.5f && Mathf.Abs(inside.y)<.1f && game.Feet.Jumps==jumps,$"the player walks up a slope of {degrees} degrees and in, to {inside:F2}");
                only+=",home-slope-"+degrees+",home-slope-low-"+degrees;
                var side=new Vector3(-outward.z,0,outward.x);
                yield return View("home-slope-"+degrees,home,at+outward*7+side*5.5f,new Vector3(1.5f,.6f,1.5f),54);
                yield return View("home-slope-low-"+degrees,home,at+outward*4.2f-side*3.6f,at+outward*.8f-Vector3.up*.5f,56);
                Clear();
                yield return frames(5);
            }
        }

        // Turn the head until the sight line meets a point.
        static void Look(Vector3 at)
        {
            var way=game.transform.InverseTransformDirection(at-game.eyes.transform.position);
            float yaw=game.transform.eulerAngles.y+Mathf.Atan2(way.x,way.z)*Mathf.Rad2Deg;
            face(yaw,-Mathf.Atan2(way.y,new Vector2(way.x,way.z).magnitude)*Mathf.Rad2Deg);
        }

        static IEnumerator Aim(Vector3 at)
        {
            for(int i=0;i<4;i++) { Look(at); yield return frames(1); }
        }

        static IEnumerator Walk(HomeSite site,Vector3 toward,float until)
        {
            press(new[]{Key.W});
            for(int i=0;i<200 && (World(site,toward)-game.eyes.transform.position).magnitude>until;i++) { Look(World(site,toward)); yield return frames(1); }
            press(Array.Empty<Key>());
            yield return frames(8);
        }

        static IEnumerator ChooseOther(string picture=null)
        {
            press(new[]{Key.E});
            yield return Pause(game.Settings.useHold+.15f);
            press(new[]{Key.E,game.ActionCount==3?Key.RightArrow:Key.DownArrow});
            yield return frames(3);
            Require(game.Hands.ActionWheel && game.Hands.ActionChoice==1,"second action on the wheel");
            if(picture!=null) keepsake(picture);
            press(Array.Empty<Key>());
            yield return frames(3);
        }

        static IEnumerator Tap(Key key)
        {
            // Input is stepped by hand, so a key counts as new until the next step.
            press(new[]{key});
            yield return frames(1);
            press(Array.Empty<Key>());
            yield return frames(2);
        }

        static IEnumerator Click(int down=1)
        {
            InputSystem.QueueStateEvent(Mouse.current,new MouseState().WithButton(MouseButton.Left));
            InputSystem.Update();
            yield return frames(down);
            InputSystem.QueueStateEvent(Mouse.current,new MouseState());
            InputSystem.Update();
            yield return frames(1);
        }

        static IEnumerator Scroll(float y)
        {
            InputSystem.QueueStateEvent(Mouse.current,new MouseState { scroll=new Vector2(0,y) });
            InputSystem.Update();
            yield return frames(1);
            InputSystem.QueueStateEvent(Mouse.current,new MouseState());
            InputSystem.Update();
            yield return frames(3);
        }

        // The parts in the order in which these views name them.
        static readonly HomeKind[] Shelf={ HomeKind.Deck, HomeKind.Wall, HomeKind.Window, HomeKind.Door, HomeKind.Roof,
            HomeKind.Steps };

        // These views start after crafting or printing. Draw a paid case from a free belt slot.
        static IEnumerator HoldCase(HomeKind kind)
        {
            var store=game.Pack.Store;
            int slot=Array.FindIndex(store.Slots,0,Inventory.BeltSize,s=>s.Empty);
            Require(slot>=0,"free belt slot for "+kind);
            store.Slots[slot]=ItemStack.Case(kind);
            store.Revision++;
            yield return Tap(Key.Digit1+slot);
            Require(game.Pack.HeldFitting==kind,"holding "+kind);
        }

        static IEnumerator Choose(int slot,params Key[] with)
        {
            yield return Take(Shelf[slot],with);
            yield return frames(1);
        }

        static IEnumerator Ghosts()
        {
            Clear();
            BinarySystem.Reset(0);
            var anchor=Find(3,2,1.4f,0,30);
            HomeSite site=null;
            Must(ref site,anchor,HomeKind.Deck,K(0,0));
            Must(ref site,anchor,HomeKind.Deck,K(1,0));
            Must(ref site,anchor,HomeKind.Wall,K(0,0,0,1));
            Must(ref site,anchor,HomeKind.Wall,K(0,1,0,2),true);
            place(World(site,new Vector3(2.2f,0,-5.4f)),0);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            yield return Settle(60);
            yield return Tap(Key.Digit8);
            yield return Choose(2);
            if(Wanted("home-ghost"))
            {
                yield return Aim(World(site,new Vector3(3,1,1.5f)));
                yield return frames(8);
                yield return hold("home-ghost");
                yield return Tap(Key.Digit8);
                yield return Tap(Key.Digit5);
                yield return Aim(World(site,new Vector3(6.3f,-.4f,-3.6f)));
                yield return frames(30);
                yield return hold("home-ghost-kit");
                yield return Tap(Key.Digit5);
                yield return Tap(Key.Digit8);
            }
            if(Wanted("home-refused"))
            {
                yield return Choose(4);
                yield return Aim(World(site,new Vector3(6,.2f,0)));
                yield return frames(8);
                yield return hold("home-refused-roof");
                yield return Choose(0);
                // Under the wing of the ship.
                place(new Vector3(13,0,2),0);
                yield return Settle(20);
                yield return Aim(new Vector3(8.5f,-1.9f,4));
                yield return frames(20);
                Debug.Log($"LOOK home refused {game.Build.Aimed} {game.Build.Why}");
                yield return hold("home-refused");
            }
            game.Pack.Stow();
            hud.enabled=false;
            Clear();
            yield return frames(5);
        }

        static void CheckPartialStack(Tool item)
        {
            var from=new ItemStore(1);
            var to=new ItemStore(1);
            int limit=Items.Of(item).Limit;
            from.Slots[0]=new ItemStack { Item=item, Count=5, Charge=3.75 };
            to.Slots[0]=new ItemStack { Item=item, Count=(byte)(limit-1), Charge=9.5 };
            Require(Items.Move(from,0,0,to,0,0) &&
                from.Slots[0].Count==4 && from.Slots[0].Charge==3 &&
                to.Slots[0].Count==limit && to.Slots[0].Charge==10.25 &&
                from.Slots[0].Valid && to.Slots[0].Valid,$"{item} transfers only the share that fits");
            Require(!Items.Move(from,0,1,to,0,1) && !Items.Move(to,0,0,from,0,1,1) &&
                from.Revision==1 && to.Revision==1 && from.Slots[0].Charge==3 && to.Slots[0].Charge==10.25,
                $"{item} rejects a full stack or stale transfer without changing either side");
        }

        static IEnumerator GripPack()
        {
            Clear();
            var anchor=Find(1,1,1.4f,0,30);
            HomeSite site=null;
            Must(ref site,anchor,HomeKind.Deck,K(0,0));
            var feet=World(site,new Vector3(0,.05f,-.6f));
            Clear();
            game.GetComponent<Instruments>().enabled=true;
            Stand(feet);
            yield return Settle(40);
            var pack=game.Pack;
            var store=pack.Store;
            pack.Fit(Outfit.Cold);
            pack.Reset();
            if(only=="home-thread")
            {
                store.Slots[8]=ItemStack.Of(Tool.Cuttings,2);
                store.Slots[9]=ItemStack.Of(Tool.Steel,5);
                store.Revision++;
                yield return Tap(Key.Tab);
                Require(pack.Open && pack.BeginDrag(8),"select dry cuttings");
                pack.CancelDrag();
                bool Work(bool coat=false) => pack.Sew(pack.Selected,store.Revision,coat);
                Require(Work() && pack[pack.Selected]==Tool.Thread,"spin sedge thread");
                int spool=pack.Selected;
                int revision=store.Revision;
                Require(!Work() && !Work(true) && store.Revision==revision,"no payment without carbon or shells");
                store.Slots[11]=ItemStack.Of(Tool.Carbon,5);
                store.Slots[12]=ItemStack.Of(Tool.LeafturnerShell,2);
                store.Revision++;
                Require(!pack.Sew(spool,revision) && Work() && pack.At(spool).Charge==1,"one strap frays half a spool");
                yield return frames(10);
                yield return hold("home-thread");
                Require(Work(true) && !Work(true) && store.Holds(Tool.LeafturnerShell)==1 &&
                    pack.At(spool).Charge==2,"one pinch doubles remaining life only once");
                using(var bytes=new System.IO.MemoryStream())
                {
                    CrewGear.State.Write(new System.IO.BinaryWriter(bytes),pack.At(spool));
                    bytes.Position=0;
                    var copy=CrewGear.State.Stack(new System.IO.BinaryReader(bytes));
                    Require(copy.Valid && copy.Item==Tool.CoatedThread && copy.Charge==2,"crew keeps coating and wear");
                }
                Require(Work() && Work() && pack.At(spool).Empty && store.Holds(Tool.Strap)==3 &&
                    store.Holds(Tool.Steel)==2 && store.Holds(Tool.Carbon)==2,"last two straps exhaust coated thread");
                Require(pack.BeginDrag(8),"select last cutting");
                pack.CancelDrag();
                Require(Work() && store.Take(Tool.Strap) && store.Take(Tool.Strap) && store.Take(Tool.Strap),"prepare full pack");
                while(store.Add(Tool.Lamp)) {}
                int full=store.Revision;
                Require(!Work() && store.Revision==full,"no wear or payment without output space");
                yield break;
            }
            bool level=game.Cutter.Levels;
            store.Slots[1]=ItemStack.Of(Tool.Monocular);
            store.Slots[2]=ItemStack.Of(Tool.Detector);
            store.Slots[3]=ItemStack.Of(Tool.Builder);
            store.Slots[6]=ItemStack.Of(Tool.Mover);
            store.Slots[7]=ItemStack.Of(Tool.Grip);
            store.Slots[7].Mode=GripMode.Scan;
            store.Slots[7].Level=!level;
            store.Revision++;
            pack.Use(game,7);
            Require(pack.Holding(7) && game.Cutter.Levels!=level,"hold a scanner with a different leveling setting");
            yield return Tap(Key.Tab);
            Require(pack.Open && pack.Beside==null && pack.BeginDrag(6),"inspect the loose hose away from storage");
            pack.CancelDrag();
            yield return frames(10);
            yield return hold("home-grip");

            var stale=pack.GripOffer().Value;
            Require(store.Take(Tool.Detector) && !pack.MakeGrip(stale) && pack.GripOffer()==null,
                "missing detector leaves the other tools alone");
            store.Add(Tool.Detector);
            store.Add(Tool.Builder);
            while(store.Add(Tool.Lamp)) {}
            var before=(ItemStack[])store.Slots.Clone();
            float kg=store.Kg;
            var shown=pack.GripOffer().Value;
            Require(!pack.MakeGrip(stale) && pack.BeginDrag(6) && !pack.MakeGrip(shown) && before.SequenceEqual(store.Slots),
                "stale offer and interrupted exchange change nothing");
            pack.CancelDrag();
            game.Cutter.Receipt(default,13.5f,GroundKind.Dig);
            Require(pack.MakeGrip(shown) && !pack.MakeGrip(shown) && pack[6]==Tool.Grip &&
                store.Used==Inventory.SlotCount-2 && Mathf.Approximately(kg,store.Kg) && game.Cutter.Hopper==13.5f,
                "full pack makes one multi-tool with the same mass and soil");
            foreach(int i in new[]{1,2}) before[i]=default;
            Require(pack.GripIndex==7 && pack.Holding(7) && pack.ScannerEquipped &&
                store.Slots[6].Mode==GripMode.Dig && store.Slots[6].Level==level,
                "the held scanner stays in hand and the new tool inherits the loose hose setting");
            before[6]=store.Slots[6];
            Require(before.SequenceEqual(store.Slots),"spare builder and every unmarked place stay intact");
        }

        static IEnumerator Pack()
        {
            CheckPartialStack(Stuff.Item(Matter.Quartz));
            CheckPartialStack(Tool.Kit);
            Clear();
            var anchor=Find(1,1,1.4f,0,30);
            HomeSite site=null;
            Must(ref site,anchor,HomeKind.Deck,K(0,0));
            Fit(site,HomeKind.Locker,new Vector3(0,0,1),180,HomeMount.Floor);
            Ledger.Provision(0,940);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            Stand(World(site,new Vector3(0,.05f,-.6f)));
            yield return Settle(40);
            game.Pack.Store.Add(Tool.Kit);
            yield return Tap(Key.Tab);
            yield return frames(10);
            yield return hold("home-pack-alone");
            if(game.Hull==ShipType.Swift)
            {
                var pack=game.Pack;
                Require(game.Outside && site.Owner==game.FreightPeer && pack.Beside!=game.Stores &&
                    pack.Racks?.Site==site && pack.Yard is { Site:null },"the yard has a line to Swift's building stock only");
                var before=site.Stock;
                var ship=Ledger.Stock(game.FreightPeer);
                int strip=Inventory.StripStart;
                int crate=pack.Crates(strip)*Items.KitKg;
                Require(crate>0 && pack.BeginDrag(strip) && pack.Drop(Inventory.SlotCount) &&
                    site.Stock==before+crate && Ledger.Stock(game.FreightPeer)==ship-crate,"unload from Swift to the yard");
                Require(pack.BeginDrag(Inventory.SlotCount) && pack.Drop(strip) &&
                    site.Stock==before && Ledger.Stock(game.FreightPeer)==ship,"reload Swift from the yard");
            }
            yield return Tap(Key.Tab);
            var store=site.Lockers.First().Value;
            store.Add(Tool.Kit);
            store.Slots[5]=ItemStack.Of(Tool.Cartridge);
            store.Slots[5].Charge=210;
            store.Revision++;
            yield return Aim(World(site,new Vector3(0,1.1f,.8f)));
            Require(game.Prompt.Contains("locker"),"a locker says what it is, "+game.Prompt);
            yield return Tap(Key.E);
            yield return frames(10);
            Require(game.Pack.Open && game.Pack.Beside==store,"E opens the locker beside the pack");
            yield return hold("home-pack-locker");
            yield return Tap(Key.Tab);
            var hatch=game.Hull.Side;
            var nearby=hatch.Sill+hatch.Out*4.1f;
            place(new Vector3(nearby.x,0,nearby.z),0);
            yield return Settle(20);
            yield return Tap(Key.Tab);
            yield return frames(10);
            yield return hold("home-pack");
            if(game.Hull==ShipType.Swift)
            {
                var pack=game.Pack;
                Require(game.Outside && pack.Open && pack.Beside?.Slots.Length==0 && pack.Yard?.Site==site &&
                    pack.Racks is { Site:null, Kg:940 },"only crates at Swift's hatch, with the same yard in reach");
                int ship=Ledger.Stock(game.FreightPeer), kit=Array.FindIndex(pack.Store.Slots,s=>s.Item==Tool.Kit);
                Require(kit>=0 && pack.SendAcross(Inventory.SlotCount,1) && Ledger.Stock(game.FreightPeer)==ship-Items.KitKg &&
                    pack.SendAcross(kit,1) && Ledger.Stock(game.FreightPeer)==ship,"load and return a crate beside Swift's hatch");
            }
            else Require(game.Pack.Beside==game.Stores,"the ship's stores are open beside the hatch");
            yield return Tap(Key.Tab);
            Ledger.Provision(0,50000);
            hud.enabled=false;
            Clear();
            yield return frames(5);
        }

        static IEnumerator BuilderFilm()
        {
            Clear();
            BinarySystem.Reset(0);
            Ledger.Provision(0);
            var anchor=Find(2,2,1.3f,clear:2);
            HomeSite site=null;
            Must(ref site,anchor,HomeKind.Deck,K(0,0));
            Must(ref site,anchor,HomeKind.Deck,K(0,1));
            game.Pack.LoadBelt(true);
            game.Settings=new FlightSettings { music=0, hud=true };
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Stand(World(site,new Vector3(0,.05f,0)));
            yield return Settle(40);
            Vector3 wall=World(site,new Vector3(0,1,4.5f));
            yield return Aim(wall);
            yield return frames(24);
            yield return ArrayFilm("builder",168,i=>
            {
                var mouse=new MouseState();
                if(i>=32 && i<36) mouse.delta=Vector2.right*30;
                if(i==98) mouse.delta=Vector2.up*90;
                if(i==66 || i>=142 && i<163) mouse=mouse.WithButton(MouseButton.Left);
                InputSystem.QueueStateEvent(Mouse.current,mouse);
                press(i switch
                {
                    6=>new[]{Key.Digit2},
                    >=24 and <48=>new[]{Key.Q,Key.E},
                    >=48 and <69=>new[]{Key.E},
                    >=92 and <112=>new[]{Key.Backquote},
                    _=>Array.Empty<Key>()
                });
                if(i>=114) Look(Vector3.Lerp(wall,World(site,new Vector3(3,-.6f,1)),Mathf.SmoothStep(0,1,(i-114)/26f)));
                if(i==63 || i==80 || i==154) Debug.Log($"LOOK Builder {i} held={game.Pack.Held} kind={game.Build.Kind} ready={game.Build.Ready} why={game.Build.Why} parts={site.Parts.Count} dig={game.Cutter.Doing}");
            });
            Require(site.Parts.Values.Any(p=>p.Kind==HomeKind.Wall) && game.Cutter.Ready,"wall stands and claw digs");
        }

        // The first evening, with the keys and the mouse that a player has.
        static IEnumerator Play()
        {
            Clear();
            BinarySystem.Reset(0);
            // Keep the free flight supplies, but charge for the room.
            bool creative=Ledger.Creative;
            Ledger.Creative=false;
            Ledger.Provision(0);
            var anchor=Find(2,2,1.3f,clear:2);
            game.Pack.Reset();
            var draft=new HomeSite { Anchor=anchor };
            place(World(draft,new Vector3(1.5f,0,-4.6f)),0);
            yield return Settle(30);
            Require(game.Outside && !game.OnSuit && !game.Home.Indoors,"the player stands outside in Vesper's good air");
            yield return Tap(Key.Digit8);
            Require(game.Pack.Held==Tool.Builder && game.Tools.Current==Tool.Builder && game.Build.Active,"8 takes the builder");
            // With E held every click sets a finished part. home-frame plays the other way.
            yield return Choose(0,Key.E);
            yield return Aim(World(draft,new Vector3(0,-.25f,0)));
            yield return frames(12);
            Require(game.Build.Aimed && game.Build.Why==HomeRefusal.None,$"open ground takes a first deck, {game.Build.Why} {game.Build.Note}");
            yield return Scroll(1);
            yield return Scroll(-1);
            int Blocks()=>Ledger.Stock(0)+HomeLedger.Carried(game.Pack.Store);
            int Supplies()=>Blocks()+HomeLedger.Bars(game.Pack.Store,game.Stores).Building.Kg;
            int stock=Supplies(), blocks=Blocks(), steel=FrameBars;
            var deck=HomeCost.Of(HomeKind.Deck);
            yield return Click();
            Require(Ledger.Sites.Count==1 && Ledger.Sites[0].Parts.Count==1 &&
                Ledger.Sites[0].Parts.TryGetValue(HomeShape.Origin,out var first) && first.Kind==HomeKind.Deck && !first.Framed &&
                blocks-Blocks()==deck.Blocks && steel-FrameBars==deck.Steel,
                $"one finished deck costs {deck.Words}, spent {blocks-Blocks()} blocks and {steel-FrameBars} steel");
            var site=Ledger.Sites[0];
            yield return frames(24);
            IEnumerator Set(int part,Vector3 at,ushort key)
            {
                if(Shelf[part]!=game.Build.Kind) yield return Choose(part,Key.E);
                yield return Aim(World(site,at));
                yield return frames(3);
                Require(game.Build.Ready,$"{Shelf[part]} fits at {at}, {game.Build.Why} {game.Build.Note}");
                yield return Click();
                Require(site.Parts.TryGetValue(key,out var there) && there.Kind==Shelf[part],$"a click sets the {Shelf[part]}");
                yield return frames(20);
            }
            yield return Set(0,new Vector3(3,0,0),K(1,0));
            yield return Set(0,new Vector3(0,0,3),K(0,1));
            yield return Set(0,new Vector3(3,0,3),K(1,1));
            // From the middle of the floor every wall is the one that is looked at.
            yield return Settle(30);
            Stand(World(site,new Vector3(1.5f,.05f,1.5f)));
            yield return Settle(10);
            yield return Set(1,new Vector3(0,1,4.5f),K(0,2,0,2));
            yield return Set(2,new Vector3(3,1,4.5f),K(1,2,0,2));
            yield return Set(1,new Vector3(-1.5f,1,3),K(0,1,0,1));
            yield return Set(1,new Vector3(4.5f,1,3),K(2,1,0,1));
            yield return Set(1,new Vector3(-1.5f,1,0),K(0,0,0,1));
            yield return Set(2,new Vector3(4.5f,1,0),K(2,0,0,1));
            yield return Set(3,new Vector3(3,1,-1.5f),K(1,0,0,2));
            yield return Set(1,new Vector3(0,1,-1.5f),K(0,0,0,2));
            Require(site.Rooms.Count==0 && site.Waiting(out _)==0,"walls alone close nothing, and none of it is a frame");
            // Roofs go on from outside, over the walls.
            place(World(site,new Vector3(1.5f,0,-6.8f)),0);
            yield return Settle(20);
            foreach(int x in new[]{1,0}) yield return Set(4,new Vector3(x*3,3,0),K(x,0,1));
            // The near roofs hide the far ones. Walk round, as anyone would.
            place(World(site,new Vector3(1.5f,0,9.8f)),180);
            yield return Settle(20);
            foreach(int x in new[]{1,0}) yield return Set(4,new Vector3(x*3,3,3),K(x,1,1));
            press(Array.Empty<Key>());
            Require(site.Rooms.Count==1 && site.Rooms[0].Cells.Count==4,"four roofs close the room");
            Require(Supplies()+site.Stock==stock-site.StandingKg,"every kilogram is accounted for");
            // Where its power comes from is the matter of power-play.
            Fit(site,HomeKind.Battery,new Vector3(1.5f,0,4.2f),180,HomeMount.Floor);
            yield return Tap(Key.Digit8);
            place(World(site,new Vector3(3,0,-3f)),0);
            yield return Settle(20);
            Ledger.Creative=creative; // Only free flight gives the air warning.
            const string warning="An open door lets warmth and air out";
            yield return Aim(World(site,new Vector3(3,1.2f,-1.5f)));
            Require(game.Message==warning,"the outside door warns about air, "+game.Message);
            yield return Aim(World(site,new Vector3(0,1.2f,-1.5f)));
            // With the HUD hidden, advance the same visible time as the message row.
            for(int i=0;i<260 && game.Message==warning;i++) { game.ReadRow(false); yield return frames(1); }
            Require(game.Message!=warning,"the air warning clears before looking again");
            var door=site.Parts[K(1,0,0,2)];
            yield return Aim(World(site,new Vector3(3,1.2f,-1.5f)));
            Require(game.Prompt=="E   Open door" && game.DoorChoices,"the door says so, "+game.Prompt);
            yield return Tap(Key.E);
            var view=game.Home.Of(site);
            for(int i=0;i<260 && view.Doors.Count==1 && view.Doors[0].Aperture<1;i++) yield return frames(1);
            Require(game.Message!=warning,"aiming again and opening do not repeat the air warning");
            Ledger.Creative=false;
            Require(view.Doors.Count==1 && view.Doors[0].Aperture==1,"E slides it open");
            yield return frames(100);
            Require(view.Doors[0].Aperture==1 && site.Parts[door.Key].Is(HomePart.Open),"the clear doorway stays open");
            yield return ChooseOther();
            Require(site.Parts[door.Key].Is(HomePart.AutoClose),"the wheel selects Auto-close on");
            // Up the steps and in, on foot.
            face(game.transform.eulerAngles.y+0,2);
            Look(World(site,new Vector3(3,1.4f,3)));
            press(new[]{Key.W});
            for(int i=0;i<200 && game.Home.Into(site,game.transform.position).z<1;i++) { Look(World(site,new Vector3(3,1.4f,4))); yield return frames(1); }
            press(Array.Empty<Key>());
            var inside=game.Home.Into(site,game.transform.position);
            Require(inside.z>.5f && inside.y is >-.1f and <.15f,$"the player walks up the steps and through the door to {inside:F2}, {game.Feet.Jumps} jumps");
            // Outside the 1.5 m sensor radius, still within 2 m to use E through the opening.
            Stand(World(site,new Vector3(3,.05f,.15f)));
            yield return Settle(10);
            Require(game.Home.Indoors && !game.OnSuit,"the room is closed in and holds the air of Vesper");
            yield return frames(260);
            Require(view.Doors[0].Aperture==1,"without power the door stays open behind him");
            yield return Aim(World(site,new Vector3(3,1.2f,-1.5f)));
            Require(game.Prompt=="E   Close door    Auto-close needs power","and says why, "+game.Prompt);
            yield return Tap(Key.E);
            for(int i=0;i<260 && view.Doors[0].Aperture>0;i++) yield return frames(1);
            Require(view.Doors[0].Aperture==0,"E shuts it by hand");
            // The air unit.
            yield return HoldCase(HomeKind.AirUnit);
            yield return Aim(World(site,new Vector3(0,.05f,3.2f)));
            yield return frames(3);
            Require(game.Build.Ready,$"an air unit fits by the wall, {game.Build.Why} {game.Build.Note}");
            yield return Click();
            yield return HoldCase(HomeKind.Lamp);
            yield return Aim(World(site,new Vector3(-1.45f,2.1f,1)));
            yield return frames(3);
            Require(game.Build.Ready,$"a lamp fits on the wall, {game.Build.Why} {game.Build.Note}");
            yield return Click();
            Require(site.Fittings.Count==3,"both are set");
            var unit=At(site,HomeKind.AirUnit);
            yield return Walk(site,unit+Vector3.up*1.5f,1.8f);
            yield return Aim(World(site,unit+Vector3.up*.8f));
            Require(game.Prompt=="Air unit    No power","without power the air unit says so, "+game.Prompt);
            Require(!site.Air.Rooms[0].Pumping && site.Power.Dark,"and nothing runs");
            // What a home is for on the other planets: the same room without air.
            site.Air.Set(site.Rooms[0].Id,94,0);
            yield return frames(3);
            Require(game.OnSuit,"air that nobody can breathe puts the visor on");
            Fill(site,6);
            float suit=game.SuitSeconds, wait=0;
            while(game.OnSuit && wait<120) { yield return frames(1); wait+=1/30f; }
            Require(!game.OnSuit && wait is >60 and <90,$"four cells are breathable after {wait:F0} s");
            Require(game.CabinOxygen>=75,"the visor reads the room");
            float low=game.SuitSeconds;
            yield return frames(360);
            Require(game.SuitSeconds>low+20 && game.SuitSeconds>suit-90,"the suit fills from the room");
            yield return hold("home-play");
            // Up to the glass: nothing solid lets a player through.
            Look(World(site,new Vector3(-6,1.4f,1)));
            press(new[]{Key.W});
            yield return frames(60);
            press(Array.Empty<Key>());
            inside=game.Home.Into(site,game.transform.position);
            Require(inside.x is >-1.4f and <-.9f,$"a wall stops the player at {inside.x:F2}");
            // Lift the lamp, set it on the other wall, and name the home.
            yield return Tap(Key.Digit8);
            var lamp=site.Fittings.Values.First(f=>f.Kind==HomeKind.Lamp);
            yield return Aim(World(site,lamp.Position));
            yield return Tap(Key.F);
            Require(game.Build.Moving && game.Build.Kind==HomeKind.Lamp,"F lifts the lamp");
            yield return Aim(World(site,new Vector3(0,2.1f,4.45f)));
            yield return frames(3);
            Require(game.Build.Ready,$"it fits on the other wall, {game.Build.Why} {game.Build.Note}");
            int before=Ledger.Stock(0);
            yield return Click();
            var moved=site.Fittings[lamp.Id];
            Require(moved.Position.z>4 && site.Fittings.Count==3 && Ledger.Stock(0)==before,"and moves there for nothing");
            yield return Aim(World(site,new Vector3(4.5f,1.2f,3)));
            yield return Tap(Key.C);
            Require(game.Build.Kind==HomeKind.Wall,"C copies the wall");
            yield return HoldCase(HomeKind.Panel);
            yield return Aim(World(site,new Vector3(4.45f,1.7f,3)));
            yield return frames(3);
            Require(game.Build.Ready,$"the home panel fits, {game.Build.Why} {game.Build.Note}");
            yield return Click();
            yield return Walk(site,new Vector3(3,1.6f,3),1.2f);
            yield return Aim(World(site,new Vector3(4.45f,1.7f,3)));
            Require(game.AimedPanel?.Site==site,"the wall panel is in reach");
            var namePanel=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Panel);
            yield return Aim(World(site,namePanel.Position+namePanel.Rotation*new Vector3(.124f,-.087f,.0315f)));
            yield return Tap(Key.E);
            yield return frames(15);
            foreach(char c in "Low Harbour?") InputSystem.QueueTextEvent(Keyboard.current,c);
            InputSystem.Update();
            yield return frames(2);
            // Letters that are commands anywhere else: picture, news, survey, layer.
            var album=game.GetComponent<Snapshots>();
            var news=game.GetComponent<WhatsNew>();
            bool layer=game.GetComponent<Instruments>().ShowFps;
            foreach(var letter in new[]{Key.U,Key.Y,Key.P})
            {
                yield return Tap(letter);
                yield return frames(2);
            }
            press(new[]{Key.O});
            yield return frames(3);
            bool surveying=game.damage.Surveying;
            press(Array.Empty<Key>());
            yield return frames(2);
            Require(!album.Busy && !news.Open && !surveying && game.GetComponent<Instruments>().ShowFps==layer,
                $"a name works nothing else, picture {album.Busy}, news {news.Open}, survey {surveying}");
            yield return Tap(Key.M);
            Require(game.Board.Typing && !game.Map.Open && game.Board.Text=="Low Harbour","every key belongs to the name while it is typed, "+game.Board.Text);
            yield return Tap(Key.Enter);
            Require(site.Name=="Low Harbour" && !game.Board.Typing,"Enter keeps it");
            // Taking down.
            yield return Tap(Key.Digit8);
            yield return Aim(World(site,new Vector3(3,1.5f,4.45f)));
            press(new[]{Key.X});
            yield return frames(26);
            press(Array.Empty<Key>());
            yield return frames(2);
            Require(site.Parts.ContainsKey(K(1,2,0,2)) || site.Rooms.Count==0,"a wall that carries nothing comes down");
            Require(Supplies()+site.Stock==stock-site.StandingKg,"with a full refund");
            game.Pack.Stow();
            // The kit.
            Clear();
            yield return frames(3);
            var spot=Find(1,1,1.2f,clear:2);
            draft=new HomeSite { Anchor=spot };
            place(World(draft,new Vector3(0,0,-5)),0);
            yield return Settle(20);
            yield return Tap(Key.Digit5);
            yield return Aim(World(draft,new Vector3(0,-.25f,0)));
            yield return frames(12);
            Require(game.Build.Ready,$"the kit finds its place, {game.Build.Why}");
            yield return Click();
            float began=Time.time;
            Require(Ledger.Sites.Count==1 && Ledger.Sites[0].Parts.Count==6 && game.Pack.Store.Holds(Tool.Kit)==0,"one click spends the kit on six panels");
            site=Ledger.Sites[0];
            Require(game.Home.Of(site).Rising.Count==0 && site.Rooms.Count==1,"a closed room stands on the click");
            Require(site.Air.Rooms[0].Oxygen>=HomeAir.Breathable,"with Vesper's own air in it");
            site.Air.Set(site.Rooms[0].Id,94,0);
            for(int i=0;i<700 && !(site.Air.Rooms[0].Oxygen>=HomeAir.Breathable);i++) yield return frames(1);
            Require(site.Air.Rooms[0].Oxygen>=HomeAir.Breathable && Time.time-began<32,$"its own air unit has made it breathable after {Time.time-began:F0} s");
            Require(HomeShape.Doorway(site.Parts[K(0,0,0,2)].Kind) || site.Parts.Values.Any(p=>HomeShape.Doorway(p.Kind)),"with its door");
            game.Pack.Store.Add(Tool.Builder);
            game.Pack.Store.Add(Tool.Kit);
            yield return Tap(Key.Digit5);
            if(!game.Build.Active) yield return Tap(Key.Digit5);
            yield return Aim(World(site,new Vector3(-.9f,1.2f,-1.5f)));
            press(new[]{Key.X});
            yield return frames(26);
            press(Array.Empty<Key>());
            yield return frames(3);
            Require(Ledger.Sites.Count==0,"X held folds it back into the pack");
            game.Pack.Reset();
            Ledger.Creative=creative;
            Ledger.Provision(0,50000);
        }

        // 200 panels and 40 fittings around the camera, with and without.
        static IEnumerator Cost()
        {
            Clear();
            BinarySystem.Reset(0);
            var anchor=Find(2,2,1.4f,0,30);
            var site=new HomeSite { Id=1, Anchor=anchor, Revision=1 };
            for(int x=0;x<8;x++) for(int z=0;z<6;z++)
            {
                site.Parts[K(x,z)]=new HomePart(K(x,z),HomeKind.Deck);
                site.Parts[K(x,z,1)]=new HomePart(K(x,z,1),HomeKind.Roof);
                if(x%2==0) site.Parts[K(x,z,0,1)]=new HomePart(K(x,z,0,1),z%2==0?HomeKind.Door:HomeKind.Wall);
                if(z%2==0) site.Parts[K(x,z,0,2)]=new HomePart(K(x,z,0,2),x%2==0?HomeKind.Window:HomeKind.Wall);
            }
            for(int x=0;x<8;x++) site.Parts[K(x,6,0,2)]=new HomePart(K(x,6,0,2),HomeKind.Window,1);
            for(int z=0;z<6;z++) site.Parts[K(8,z,0,1)]=new HomePart(K(8,z,0,1),HomeKind.Wall,1);
            for(ushort i=1;i<=40;i++)
            {
                var f=new HomeFitting { Id=i, Kind=i%4==0?HomeKind.Locker:i%4==1?HomeKind.AirUnit:HomeKind.Lamp, Mount=i%4<2?HomeMount.Floor:HomeMount.Ceiling, State=1 };
                f.Set(new Vector3(i%8*3,i%4<2?0:2.75f,i/8*3+.6f),0);
                site.Fittings[i]=f;
            }
            Debug.Log($"LOOK home-cost {site.Parts.Count} panels {site.Fittings.Count} fittings");
            foreach(bool with in new[]{false,true,false,true})
            {
                Clear();
                if(with) Ledger.Adopt(site,game.Home);
                yield return Settle(40);
                game.enabled=false;
                var eye=World(site,new Vector3(-5,1.6f,-6));
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(World(site,new Vector3(9,1,7))-eye));
                yield return frames(30);
                var watch=System.Diagnostics.Stopwatch.StartNew();
                for(int i=0;i<200;i++) game.Home.Draw();
                Debug.Log(FormattableString.Invariant($"LOOK home-cost draw {watch.Elapsed.TotalMilliseconds/200:F3} ms on the main thread, homes {with}"));
                yield return hold(with?"home-cost":"home-cost-none");
                game.enabled=true;
            }
            Clear();
        }
    }
}
#endif

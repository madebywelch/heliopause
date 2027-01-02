using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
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
    // The same sites, input and assertions in Look/render.sh and perf.py view.
    public static partial class HomeViews
    {
        static Expedition game;
        static string only;
        public static Action<int,int> resizeBoard;
        static Func<string,Vector3,Vector3,float,IEnumerator> shot;
        static Func<int,IEnumerator> frames;
        static Action<Key[]> press;
        static Action<float,float> face;
        static Action<Vector3,float> place;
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
            if(only=="home-thermometer-round")
            {
                foreach(string time in new[]{"day","night"})
                {
                    yield return ScreenLight(time);
                    yield return shot("thermometer-"+time,World(site,new Vector3(.75f,1.7f,-.96f)),World(site,at),42);
                }
                Clear();
                yield break;
            }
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

        static DualSenseGamepadHID DualSense() => (DualSenseGamepadHID)InputSystem.AddDevice(new InputDeviceDescription
        {
            interfaceName="HID", product="DualSense Wireless Controller", manufacturer="Sony Interactive Entertainment",
            capabilities=new HID.HIDDeviceDescriptor { vendorId=0x54C, productId=0xCE6, usage=5, usagePage=HID.UsagePage.GenericDesktop, inputReportSize=64, outputReportSize=48 }.ToJson()
        });

        static void StartQuestViews()
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            game.Settings.hud=game.Settings.markers=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            game.Equip(true);
            game.BeginQuests(null);
        }

        static IEnumerator PackAttributes()
        {
            StartQuestViews();
            Stand(new Vector3(-.2f,.04f,.24f));
            face(126,10);
            yield return Settle(45);
            var pack=game.Pack;
            var test=new PilotProgress();
            Require(!test.Award((Experience)255,0) && !test.Earn(1<<30) &&
                !test.Award(Experience.Ore,(int)Matter.Soil) && test.XP==0,"unknown rewards and soil pay nothing");
            foreach(int total in new[]{6,9,10})
                Require(test.Award(Experience.Ore,(int)Matter.Iron) && test.XP==total,"repeat mining falls off");
            test.Earn(PilotProgress.Iron);
            test=JsonUtility.FromJson<PilotProgress>(JsonUtility.ToJson(test));
            Require(!test.Award(Experience.Ore,(int)Matter.Iron) && !test.Earn(PilotProgress.Iron) &&
                test.XP==50 && test.Free==1,"no duplicate XP after reload");
            var guest=JsonUtility.FromJson<PilotProgress>("{\"Paid\":33,\"Running\":1}");
            Require(guest.Valid,"legacy guest record accepted");
            guest.Upgrade(guest.Paid);
            Require(guest.Valid && guest.Value(PilotAttribute.Running)>=6.6f && guest.Free==1,"legacy guest keeps speed and unspent point");
            var old=JsonUtility.FromJson<JourneyRecord>("{\"PersonalQuests\":1,\"Attributes\":{\"Paid\":1,\"Strength\":1}}");
            game.BeginQuests(old);
            Require(game.Attributes.Valid && game.AttributeValue(PilotAttribute.Strength)==90 && game.FreePoints==0,
                "legacy journey keeps strength");
            game.BeginQuests(null);
            resizeBoard(1920,1080);
            yield return frames(12);
            var lump=Stuff.Lump(Matter.Iron,.75f);
            Require(pack.Store.Add(lump,8),"first iron goes to pack");
            game.Collected(lump.Item,null,false);
            yield return frames(6);
            Require(game.Attributes.XP==46 && game.LevelUp && game.FreePoints==1,"ore and quest earn level one");
            keepsake("first-iron-level");
            var hud=game.GetComponent<Instruments>();
            Require(Instruments.AttributeLine(PilotAttribute.Reach).yMax-Instruments.AttributeLine(PilotAttribute.Strength).yMin<=574/3f,
                "five attribute lines fit one third of the former height");
            IEnumerator Pages(string where)
            {
                yield return Tap(Key.Tab);
                yield return frames(10);
                Require(pack.Open && pack.Beside!=null && pack.Racks!=null,where+" storage");
                foreach(var (width,height) in new[]{(1280,720),(1600,1000),(3456,2168)})
                {
                    resizeBoard(width,height);
                    yield return frames(15);
                    var frame=pack.PageRect(Screen.width/pack.PageScale,Instruments.WindowHeight/pack.PageScale);
                    var pane=pack.RightPane;
                    var belt=pack.ScreenSlot(0);
                    foreach(string page in new[]{"attributes","craft","storage"})
                    {
                        if(page=="storage") pack.ReturnToStock(game);
                        else pack.SelectPackPage(page=="craft");
                        yield return frames(10);
                        Require(pack.Open && (pack.Beside!=null)==(page=="storage") && pack.CraftTab==(page=="craft") &&
                            frame.Equals(pack.PageRect(Screen.width/pack.PageScale,Instruments.WindowHeight/pack.PageScale)) &&
                            pane.Equals(pack.RightPane) && belt.Equals(pack.ScreenSlot(0)),where+" "+width+" "+page+" frame and belt");
                        keepsake($"pack-{where}-{width}-{page}");
                    }
                }
                yield return Tap(Key.Tab);
            }
            Require(!game.Outside,"inside Swift");
            yield return Pages("aboard");
            var hatch=game.Hull.Side;
            var nearby=hatch.Sill+hatch.Out*4.1f;
            place(new Vector3(nearby.x,0,nearby.z),135);
            yield return Settle(60);
            Require(game.Outside,"beside Swift");
            yield return Pages("outside");
            place(new Vector3(18,0,4),135);
            yield return Settle(60);
            game.Collected(lump.Item,null,false);
            yield return frames(4);
            keepsake("mining-xp");
            game.BeginQuests(new JourneyRecord { PersonalQuests=PilotProgress.Iron, WorkshopQuests=PilotProgress.Steel,
                SplitQuests=true, Attributes=new PilotProgress { Paid=PilotProgress.Iron|PilotProgress.Steel } });
            resizeBoard(1280,720);
            yield return frames(12);
            yield return Tap(Key.Tab);
            yield return frames(10);
            Require(game.Outside && pack.Open && pack.Beside==null && !pack.CraftTab && game.FreePoints==2,"Tab outside");
#if UNITY_EDITOR
            yield return Choose(Instruments.PointButton(PilotAttribute.Running).center,attribute:PilotAttribute.Running);
            Require(game.FreePoints==1 && game.Rank(PilotAttribute.Running)==1,"mouse spends once");
#endif
            resizeBoard(2560,1080);
            yield return frames(10);
            var pad=DualSense();
            IEnumerator Button(UnityEngine.InputSystem.Controls.ButtonControl button)
            {
                for(float down=1;down>=0;down--)
                {
                    using(StateEvent.From(pad,out var ev))
                    {
                        button.WriteValueIntoEvent(down,ev);
                        InputSystem.QueueEvent(ev);
                    }
                    InputSystem.Update();
                    yield return frames(2);
                }
                yield return frames(6);
            }
            // Triangle has nothing to transfer in a lone pack. A DualSense
            // D-pad direction cannot be written as an individual button.
            yield return Button(pad.buttonNorth);
            float scale=pack.PageScale;
            var at=Instruments.PointButton(PilotAttribute.Strength).center;
            game.Hands.Put(new Vector2(Screen.width*.5f+(at.x-Inventory.Width*.5f)*scale,
                Screen.height-Instruments.WindowHeight*.5f-(at.y-Inventory.Height*.5f)*scale));
            yield return frames(8);
            Require(hud.ExplainedAttribute==PilotAttribute.Strength,"controller explains Strength");
            int before=game.FreePoints;
            keepsake("pack-pad-wide");
            yield return Button(pad.buttonSouth);
            Require(game.Hands.OnPad && game.FreePoints==before-1 && game.Rank(PilotAttribute.Strength)==1,"Cross spends one point");
            resizeBoard(1920,1080);
            yield return frames(12);
            keepsake("pack-spent-1080");
            pack.Close(game);
            InputSystem.RemoveDevice(pad);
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
            if(only is "home-workshop-mark" or "home-quests" or "home-oil-plan" or "home-copper-plan")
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
                    Stand(World(site,new Vector3(2,.05f,-6)));
                    game.BeginQuests(null);
                    game.QuestPin=Quest.Steel;
                    yield return Settle(45);
                    yield return Aim(World(site,new Vector3(1,1.1f,-1.5f)));
                    yield return frames(24);
                    keepsake("workshop-door");
                    Stand(World(site,fire.Position+new Vector3(-1,.05f,-3.45f)));
                    yield return Settle(45);
                    yield return Aim(World(site,fire.Position+new Vector3(-.68f,.82f,-.35f)));
                    yield return frames(24);
                    keepsake("furnace-mouse");
                    site.Lockers[fire.Id].Add(Tool.Steel,Furnace.Half);
                    // The lamp needs steel from the tray only when Swift has none to spend.
                    game.Stores.Clear();
                    game.QuestPin=Quest.Lamp;
                    var device=typeof(Hands).GetProperty("OnPad");
                    device.SetValue(game.Hands,true);
                    yield return frames(22);
                    var collection=game.QuestText((int)game.QuestPin);
                    Require(collection.Output && collection.OvenId==fire.Id,"controller mark targets the furnace tray");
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
                bool oil=only=="home-oil-plan";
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
                    game.QuestPin=only=="home-quests"?Quest.Furnace:Quest.Steel;
                }
                if(only!="home-quests") site.Lockers[fire.Id].Add(Stuff.Lump(Matter.Iron,.75f));
                yield return Settle(40);
                yield return Aim(World(site,fire.Position+new Vector3(0,.92f,-.35f)));
                yield return frames(40);
                if(!oil) keepsake("quests-visor");
                yield return Tap(Key.F5);
                yield return frames(40);
                if(oil)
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

        static void Fill(HomeSite site,double each)
        {
            foreach(var b in site.Power.Batteries.ToArray()) site.Power.Set(b.Id,true,each);
        }

        static void CheckFinish(Quest q)
        {
            var plan=game.QuestText((int)q);
            Require(game.QuestDone(q),"finished "+q);
            for(int i=0;i<plan.Steps.Length;i++) Require(plan.Checked(i),$"{q} tick {i+1}");
        }

        internal static Action<string> keepsake;

        internal static IEnumerator Player(Expedition owner,string name,Func<int,IEnumerator> wait,
            Action<Key[]> keys,Action<float,float> look,Action<Vector3,float> stand,
            Action<int,int> resize,Action<string> save,Func<string,Vector3,Vector3,float,IEnumerator> photograph)
        {
            (game,only,frames,press,face,place,resizeBoard,keepsake,shot)=(owner,name,wait,keys,look,stand,resize,save,photograph);
            game.Feet.ShowHelmet(false);
            game.gameObject.AddComponent<Painter>();
            game.Equip(false);
            if(only=="home-cases") { yield return PackedFittings(); yield break; }
            Ledger.Provision(0,50000);
            if(only=="home-quests") yield return PrinterOrder();
            else if(only=="home-thermometer-off") yield return Thermometer(false);
            else throw new ArgumentException(name);
        }
    }
}

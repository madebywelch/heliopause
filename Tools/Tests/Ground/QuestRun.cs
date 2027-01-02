#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        internal bool CanPourInto(in HomeFitting tank) => homeFitting==tank.Id && AtTank(homeView,tank) &&
            Pack.Held==Inventory.Tool.Canister && Pack.CanisterSlot>=0 && Pack.Store.Slots[Pack.CanisterSlot].Charge>=1 &&
            tank.OilGrams<HomeFitting.OilLimit && Tools.OilTime<=0;
    }

    sealed partial class GroundTool
    {
        internal void QueueTestCut(Vector3 at,Matter ore,bool block,uint request)
        {
            aim=at;
            var change=new GroundChange(GroundKind.Dig,GroundForm.Round,CutPoint,default,
                ChipRadius,block?GroundChange.BlockMark:0,0,only:ore);
            owed.Add((0,change,CutPoint,request));
        }

        internal void TurnFromCut(Vector3 at) => aim=at;
    }

    public static partial class HomeViews
    {
        static Vector2? motion;
        static void Complete(Quest q)
        {
            CheckFinish(q);
            Note($"completed {q}");
        }

        static bool PowerAtHome => Environment.GetEnvironmentVariable("HELIOPAUSE_QUEST_LEG")=="power-at-home";
        static bool FirstSteel => Environment.GetEnvironmentVariable("HELIOPAUSE_QUEST_LEG")=="first-steel";
        static bool FirstFive => PowerAtHome || FirstSteel || Environment.GetEnvironmentVariable("HELIOPAUSE_QUEST_LEG")=="first-five";

        // power-first-pin follows the visor with Dig still in hand.
        static IEnumerator CheckQuestPin()
        {
            typeof(Instruments).GetProperty("ShowFps").SetValue(game.GetComponent<Instruments>(),false);
            Require(game.QuestPin==Quest.Iron && !game.QuestDone(Quest.Iron),"fresh iron pin");
            yield return Dig(Matter.Iron,1);
            Require(game.QuestDone(Quest.Iron) && game.QuestPin==Quest.Room &&
                game.QuestResultUntil>Time.unscaledTime,"first lump shows the tick above the building goal");
            Snap("02-iron-collected");
            float until=game.QuestResultUntil;
            while(Time.unscaledTime<until) yield return frames(1);
            yield return frames(3);
            Snap("03-room");
            Require(game.QuestPin==Quest.Room,$"room replaces iron, now {game.QuestPin}");
            Require(!game.QuestsHidden,"pin remains visible");
            Require(game.Pack.Mode==GripMode.Dig,$"still digging, mode {game.Pack.Mode}");

            var saved=new JourneyRecord { PersonalQuests=1<<(int)Quest.Iron };
            game.BeginQuests(saved);
            Require(game.QuestPin==Quest.Room,"old completed pin advances on load");
            int workshop=game.Home.Ledger.Workshop;
            saved.WorkshopQuests=1<<(int)Quest.Room;
            game.BeginQuests(saved);
            Require(game.QuestPin==Quest.Furnace,"skip completed room");
            saved.PinnedQuest=(int)Quest.Power;
            game.BeginQuests(saved);
            Require(game.QuestPin==Quest.Power,"keep manual pin");
            saved.PinnedQuest=(int)Quest.Iron;
            saved.QuestsHidden=true;
            game.BeginQuests(saved);
            Require(game.QuestsHidden && game.QuestPin==Quest.Iron,"hidden pin stays hidden");
            saved.QuestsHidden=false;
            saved.PinnedQuest=(int)Quest.Oil;
            game.BeginQuests(saved);
            Require(game.QuestPin==Quest.Oil,"keep manual oil pin");

            // Resume at the first lump. Supply later receipts without touching
            // the pin or opening the list, and wait for each painted tick.
            game.Home.Ledger.Workshop=workshop;
            saved.WorkshopQuests=0;
            saved.PinnedQuest=(int)Quest.Iron;
            game.BeginQuests(saved);
            yield return frames(3);
            var hud=game.GetComponent<Instruments>();
            var shown=typeof(Instruments).GetField("visorQuest",Deep);
            for(var q=Quest.Room;q<=Quest.Lamp;q++)
            {
                if(QuestBits.Optional(q)) continue;
                Require(!game.QuestsOpen && !game.QuestsHidden && game.QuestPin==q &&
                    (Quest)shown.GetValue(hud)==q && !game.QuestDone(q),"visor follows "+q);
                Note($"visor without F5: {q}");
                if(q==Quest.Graphite) game.Pack.Store.Add(Stuff.Lump(Matter.Graphite,.5f),Inventory.BeltSize);
                else if(q==Quest.Lamp) game.Pack.Store.Add(Tool.Lamp,Inventory.BeltSize);
                else game.HearWorkshop(1<<(int)q,false);
                yield return frames(3);
                Require(game.QuestDone(q) && game.QuestResultUntil>Time.unscaledTime,"tick for "+q);
                if(q==Quest.Lamp) Snap("04-lamp");
                while(Time.unscaledTime<game.QuestResultUntil) yield return frames(1);
                yield return frames(3);
            }
            Require(game.QuestPin==Quest.Lamp && !game.QuestDone(Quest.Oil),"stop at lamp");
            CheckFullPack();
            CheckOreSource();
        }

        static void CheckFullPack()
        {
            var iron=Stuff.Lump(Matter.Iron,.5f);
            var graphite=Stuff.Lump(Matter.Graphite,.5f);
            var box=Shipment.EmptyBox();
            for(var ore=Matter.Quartz;ore<=Matter.Zinc;ore++) Require(box.Take(Stuff.Lump(ore,.5f))==1,"start mixed stack");
            Require(!box.FitsLump(Stuff.Item(Matter.Nickel)) && box.FitsLump(iron.Item),"only existing stacks fit");
            box=Shipment.EmptyBox();
            for(int i=0;i<Shipment.Most;i++) Require(box.FitsLump(iron.Item) && box.Take(iron)==1,"fill box");
            Require(!box.FitsLump(iron.Item),"65 lumps fill box");

            var pack=game.Pack.Store;
            pack.Clear();
            game.BeginQuests(null);
            pack.Open=1;
            using var flight=new OreFlight(game);
            flight.CatchBlock(iron,game.Cutter.CutPoint);
            flight.Tick(.1f);
            Require(pack.Put(graphite.Item,Stuff.Lumps-1,0)==Stuff.Lumps-1,"last slot taken during flight");
            flight.CatchBlock(iron,game.Cutter.CutPoint);
            flight.CatchBlock(graphite,game.Cutter.CutPoint);
            flight.Tick(.6f);
            Require(game.Answer==OreFlight.NoRoomWarning && !game.QuestDone(Quest.Iron),"failed landing warns without credit");
            flight.Tick(.5f);
            Require(flight.Busy && !game.QuestDone(Quest.Iron),"blocked iron leaves graphite waiting");
            flight.Tick(1);
            Require(!flight.Busy && pack.Holds(graphite.Item)==Stuff.Lumps && game.QuestDone(Quest.Graphite),"last graphite fits");
            pack.Clear();
            Require(pack.Put(graphite.Item,Stuff.Lumps-1,0)==Stuff.Lumps-1,"one graphite space at autosave");
            flight.CatchBlock(iron,game.Cutter.CutPoint);
            flight.CatchBlock(graphite,game.Cutter.CutPoint);
            flight.Settle();
            Require(game.Answer.Contains("Ore lost") && pack.Holds(graphite.Item)==Stuff.Lumps &&
                !game.QuestDone(Quest.Iron),"autosave reports loss after the last successful pickup");
            pack.Clear();
            flight.CatchBlock(iron,game.Cutter.CutPoint);
            flight.Settle();
            flight.Settle();
            Require(pack.Holds(iron.Item)==1 && game.QuestDone(Quest.Iron),"free slot restores collection once");
        }

        static void CheckOreSource()
        {
            var manifest=game.Manifest;
            var original=manifest.Snapshot();
            var cutter=game.Cutter;
            var oldAim=cutter.Contact;
            var flight=game.Goods.Flight;
            var pack=game.Pack.Store;
            var a=Vector3.left*6;
            var b=Vector3.right*6;
            Shipment BoxAt(int slot,Vector3 point)
            {
                var box=Shipment.EmptyBox();
                box.Stage=FreightStage.Ground;
                box.Slot=slot;
                box.Spot=Perch.Capture(game,point,Quaternion.identity);
                return box;
            }

            void Pair(bool settle,bool near,bool late)
            {
                flight.Forget();
                pack.Clear();
                Require(manifest.Restore(new[] { near?BoxAt(0,a):null,BoxAt(1,b) },manifest.Credits),"two box sites");
                var ore=late?Matter.Copper:Matter.Iron;
                cutter.QueueTestCut(a,ore,late,47);
                if(late) cutter.TurnFromCut(b);
                cutter.Receipt(new GroundJudge.Yield { best=ore, grade=.5f,
                    ore=late?2*IslandStream.OreBlock.Lump:2*game.Goods.Face },cutter.Hopper,GroundKind.Dig,47);
                Require(flight.Queued==2,"two lumps from one cut");
                flight.Tick(.1f);
                cutter.TurnFromCut(b);
                if(settle) flight.Settle();
                else { flight.Tick(.6f); flight.Tick(1); }
                Require(!flight.Busy,"both lumps landed");
                flight.Settle();
                Require(manifest[1].Filled==0 && (!near || manifest[0].Filled==2) &&
                    pack.Holds(Stuff.Item(ore))==(near?0:2),$"cut at A, aim at B, settle={settle}, near={near}, late={late}");
            }

            Pair(false,true,false);
            Pair(true,true,false);
            Pair(false,false,false);
            Pair(true,false,false);
            Pair(true,true,true);
            cutter.TurnFromCut(oldAim);
            Require(manifest.Restore(original,manifest.Credits),"restore cargo after cuts");
        }

        // home-quest, Swift, 987735. Run once per checkpoint. Continue only from
        // a verified leg: TryLeg also preserves failed attempts for inspection.
        static IEnumerator QuestRun()
        {
            var old=face;
            var yaw=typeof(Expedition).GetField("yaw",Deep);
            var pitch=typeof(Expedition).GetField("pitch",Deep);
            face=(a,b)=>{
                var delta=new Vector2(Mathf.DeltaAngle((float)yaw.GetValue(game),a),(float)pitch.GetValue(game)-b);
                motion=delta/game.Settings.look;
            };
            yield return StartAtTitle();
            yield return PlayFor(3);
            State("awake");
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_FIRST_GRAPHITE")=="1")
            {
                var saved=new JourneyRecord();
                game.Map.CapturePins(saved);
                Require(saved.SurfacePins.Count==3,"three surveyed ores");
                var legacy=saved.SurfacePins.ConvertAll(pin=>{
                    pin.Followed=pin.Name=="Graphite";
                    pin.Name="Unknown ore";
                    return pin;
                });
                game.Map.RestorePins(legacy);
                Require(game.Map.FollowedName(0)=="Graphite","restored old graphite guidance");
                game.Map.RestorePins(saved.SurfacePins);
                Note($"restored {legacy.Count} legacy marks and fresh survey");
                if(game.Seat==Expedition.Station.Berth) { yield return Tap(Key.E); yield return PlayFor(2); }
                yield return ReadPlan(Quest.Graphite);
                yield return TryLeg("outbound",Outbound());
                face=old;
                yield break;
            }
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_QUEST_LEG")=="way-back")
            {
                yield return WayBackFlight();
                face=old;
                yield break;
            }
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_QUEST_LEG")=="oil-reload")
            {
                Require(game.QuestDone(Quest.Oil) && game.QuestPin==Quest.Oil,"completed oil and manual pin survive Continue");
                face=old;
                yield break;
            }
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_QUEST_LEG")=="oil-home")
            {
                for(var q=Quest.Iron;q<=Quest.Lamp;q++) Require(game.QuestDone(q),"old save retains "+q);
                Require(!game.QuestDone(Quest.Oil) && game.QuestPin==Quest.Lamp,"optional quest starts unpinned");
                yield return ReadPlan(Quest.Oil);
                yield return BuyAndBuild();
                Require(game.QuestDone(Quest.Oil),"oil stored at home");
                yield return Tap(Key.F5);
                yield return frames(12);
                Snap("oil-done");
                yield return Tap(Key.F5);
                face=old;
                yield break;
            }
            if(game.QuestDone(Quest.Canister) || game.Pack.Store.Holds(Tool.Canister)>0)
            {
                if(game.QuestDone(Quest.Lamp)) yield return TryLeg("next trip",NextTrip());
                else yield return TryLeg("lamp",LampTrip());
                face=old;
                yield break;
            }
            if(game.QuestDone(Quest.Furnace))
            {
                if(game.QuestDone(Quest.Steel))
                    yield return TryLeg("canister",FirstCan());
                else if(game.QuestDone(Quest.Graphite))
                    yield return TryLeg("workshop",Workshop());
                else if(game.Outside && game.QuestPin==Quest.Graphite)
                    yield return TryLeg("graphite",BringGraphite());
                else yield return TryLeg("outbound",Outbound());
                face=old;
                yield break;
            }
            yield return ReadPlan(Quest.Iron);
            yield return LeaveShip1();
            Require(game.Outside,"through the hatch");
            for(int i=0;i<4;i++)
            {
                face(i*45,10);
                yield return PlayFor(2);
            }
            if(FirstFive)
            {
                yield return Rust();
                if(PowerAtHome)
                {
                    // A player can connect the furnace before flying for graphite.
                    Require(Home1.Cable.Plugged,"shelter feeds the furnace");
                    CheckFinish(Quest.Power);
                    face=old;
                    yield break;
                }
                yield return Outbound();
                yield return BringGraphite();
                for(var q=Quest.Iron;q<=Quest.Power;q++) CheckFinish(q);
            }
            else yield return TryLeg("rust",Rust());
            face=old;
        }

        static IEnumerator ReadPlan(Quest quest)
        {
            if(FirstFive && !(PowerAtHome && quest==Quest.Power))
            {
                yield return PlayFor(4,()=>game.QuestPin==quest);
                Require(game.QuestPin==quest && !game.QuestDone(quest),"automatic pin "+quest);
                yield break;
            }
            yield return Tap(Key.F5);
            Require(game.QuestsOpen,"quests open");
            int moves=Array.IndexOf(QuestBits.Order,quest)-Array.IndexOf(QuestBits.Order,game.QuestPin);
            if(moves<0) moves+=QuestBits.Order.Length;
            for(int i=0;i<moves;i++) yield return Tap(Key.DownArrow);
            yield return PlayFor(6);
            Snap("plan-"+quest);
            if(quest==Quest.Oil)
            {
                Require(game.QuestPin==Quest.Lamp,"preview leaves the lamp pinned");
                resizeBoard(2560,1440);
                yield return frames(12);
                Snap("oil-wide");
                resizeBoard(1280,800);
                yield return frames(12);
            }
            if(moves>0)
            {
                yield return Tap(Key.Enter);
                yield return Tap(Key.Enter);
            }
            if(game.QuestsOpen) yield return Tap(Key.F5);
            Require(game.QuestPin==quest && !game.QuestsOpen,"following "+quest);
            Note($"quest {quest} {Hands.Spell(game.QuestText((int)quest).Current,true)}");
        }

        static IEnumerator BringGraphite()
        {
            Require(game.Outside,"restored outside by the site");
            Require(!game.QuestDone(Quest.Graphite),"landing alone gives no graphite");
            yield return Sweep(Matter.Graphite,"Graphite");
            Require(game.QuestDone(Quest.Graphite),"collected graphite");
            yield return ReadPlan(game.QuestDone(Quest.Power)?Quest.Steel:Quest.Power);
            yield return Helm1();
            if(!game.EngineOn) yield return Tap(Key.I);
            yield return PlayFor(10,()=>game.EngineSpool>=1);
            yield return FlyMarked("Home");
            yield return Tap(Key.F);
            yield return PlayFor(3);
            yield return LeaveShip1();
            Require(game.Outside,"home again");
            yield return Workshop();
        }

        static IEnumerator Sweep(Matter ore,string name,float heading=0,int target=3,bool keepSearching=false)
        {
            int index=0;
            foreach(int angle in ore==Matter.Graphite?new[]{55,125,90,160,15,205,315,260}:
                new[]{0,25,-25,50,-50,85,-85,120,-120,150,-150,180})
            {
                yield return Down(Key.Backquote);
                Pointer(false,90*Vector2.right);
                yield return frames(1);
                Pointer(false);
                press(Array.Empty<Key>());
                yield return frames(4);
                Require(game.Pack.ScannerEquipped,"Scan");
                face(heading+angle,40);
                yield return frames(10);
                InputSystem.QueueStateEvent(Mouse.current,new MouseState().WithButton(MouseButton.Right));
                InputSystem.Update();
                yield return PlayFor(3);
                var scan=game.Pack.Scanner;
                Note($"sample {scan.Name} {scan.Distance:F1} m {scan.Detail}");
                bool found=scan.Name==name;
                Snap(ore+"-sample-"+index++);
                Pointer(false);
                yield return PlayFor(.5f);
                if(!found) continue;
                yield return JourneyDig();
                yield return Push();
                yield return PlayFor(9,()=>Lumps(ore)>=target);
                Pointer(false);
                yield return frames(10);
                Note($"dug {Lumps(ore)} {ore}");
                if(Lumps(ore)>0 && (!keepSearching || Lumps(ore)>=target)) break;
            }
            Require(Lumps(ore)>0,"collected "+name);
            yield return HandsFree();
        }

        static IEnumerator AtRock(Matter ore,string name)
        {
            yield return Tap(Key.F);
            yield return PlayFor(3);
            yield return LeaveShip1();
            Require(game.Outside,"at the steps");
            var hud=game.GetComponent<Instruments>();
            Vector3 Mark()
            {
                if(!hud.SurfacePin(out var mark)) throw new InvalidOperationException("lost mark");
                return mark;
            }
            float heading=0;
            var delta=Mark()-game.transform.position;
            if(delta.magnitude>5)
            {
                heading=Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg;
                yield return Go("toward "+name,Mark,5,true,40);
            }
            yield return Sweep(ore,name,heading);
            State("collected "+ore);
        }

        static IEnumerator ClickMapOrBook(Vector2 point)
        {
            var state=new MouseState{position=point};
            InputSystem.QueueStateEvent(Mouse.current,state);
            InputSystem.Update();
            yield return frames(5);
            InputSystem.QueueStateEvent(Mouse.current,state.WithButton(MouseButton.Left));
            InputSystem.Update();
            yield return frames(1);
            InputSystem.QueueStateEvent(Mouse.current,state);
            InputSystem.Update();
            yield return frames(4);
        }

        static IEnumerator OilGuide()
        {
            yield return Tap(Key.F1);
            Require(game.Reading,"Almanac open");
            foreach(char c in "oil")
            {
                InputSystem.QueueTextEvent(Keyboard.current,c);
                InputSystem.Update();
                yield return PlayFor(.4f);
            }
            yield return PlayFor(7);
            Snap("oil-index");
            Require(game.Book.Page==null,"oil search");
            yield return Tap(Key.Enter);
            for(int i=0;i<6;i++)
            {
                Require(game.Book.Page!=null,"selected article");
                Note($"oil search opened {game.Book.Page.name}");
                Snap("oil-guide-"+i);
                yield return PlayFor(8);
                if(i<5) yield return PlayFor(1.25f,null,Key.DownArrow);
            }
            yield return Tap(Key.F1);
        }

        static IEnumerator AfterOil()
        {
            yield return Tap(Key.Digit3);
            yield return Tap(Key.F1);
            Require(game.Reading,"Almanac opened");
            yield return PlayFor(5);
            Snap("book-open");
            if(game.Book.Page!=null) yield return ClickMapOrBook(new Vector2(460,760));
            if(game.Book.Page==null)
            {
                foreach(char c in "oil")
                {
                    InputSystem.QueueTextEvent(Keyboard.current,c);
                    yield return PlayFor(.3f);
                }
                yield return PlayFor(5);
                Snap("oil-results");
                yield return Tap(Key.Enter);
            }
            for(int i=0;i<4;i++)
            {
                yield return PlayFor(9);
                Note($"read {game.Book.Page?.name}");
                Snap("read-"+i);
                if(i<3) yield return PlayFor(.75f,null,Key.DownArrow);
            }
            if(game.Reading) yield return Tap(Key.F1);
            yield return Tap(Key.F5);
            yield return PlayFor(3);
            yield return PlayFor(.12f,null,Key.LeftShift,Key.Tab);
            for(int i=0;i<5;i++)
            {
                yield return PlayFor(6);
                Snap("attribute-"+i);
                yield return Tap(Key.DownArrow);
            }
            if(game.QuestsOpen) yield return Tap(Key.F5);
        }

        static IEnumerator ReadEntry(string query,int row,int sections)
        {
            yield return Tap(Key.F1);
            Require(game.Reading,"Almanac open");
            foreach(char c in query)
            {
                InputSystem.QueueTextEvent(Keyboard.current,c);
                InputSystem.Update();
                yield return PlayFor(.4f);
            }
            yield return PlayFor(8);
            Snap(query+"-results");
            Require(game.Book.Page==null,"search "+query);
            for(int i=0;i<row;i++) yield return Tap(Key.DownArrow);
            yield return Tap(Key.Enter);
            for(int i=0;i<sections;i++)
            {
                Require(game.Book.Page!=null,"reading "+query);
                Note($"reading {game.Book.Page.name} section {i}");
                yield return PlayFor(12);
                Snap(query+"-page-"+i);
                if(i+1<sections) yield return PlayFor(.65f,null,Key.DownArrow);
            }
            yield return Tap(Key.F1);
        }

        static IEnumerator BuyAndBuild()
        {
            if(game.Seat!=Expedition.Station.Helm) yield return Helm1();
            yield return Tap(Key.M);
            yield return PlayFor(4);
            var map=game.Map;
            Require(map.Open,"helm map");
            yield return ClickMapOrBook(map.FreightButton.center);
            yield return PlayFor(12);
            Snap("ship");
            Require(map.FreightOpen,"Ship");
            foreach(string stage in new[]{"review","bought"})
            {
                yield return ClickMapOrBook(map.StockButton.center);
                yield return PlayFor(8);
                Snap(stage);
                State(stage);
            }
            yield return Tap(Key.M);
            Require(Ledger.Stock(0)>=15,"blocks bought");
            yield return Tap(Key.F);
            yield return PlayFor(3);
            yield return LeaveShip1();
            Require(game.Outside,"at steps");
            yield return Enter();
            Require(game.Home.Indoors,"inside shelter");
            yield return FitTank();
        }

        static IEnumerator FitTank()
        {
            yield return CraftAndHold(HomeKind.OilTank);
            var inward=(game.Home.Into(Home1,Door(-1))-game.Home.Into(Home1,Door(0))).normalized;
            foreach(float angle in new[]{90,-90,135,-135,60,-60,180,30,-30})
            {
                yield return Aim(World(Home1,Quaternion.Euler(0,angle,0)*inward*1.25f+Vector3.up*.02f));
                yield return PlayFor(2);
                Note($"tank {game.Build.Card} {game.Build.Note}");
                if(!game.Build.Ready) continue;
                Snap("tank-preview");
                yield return Click();
                yield return PlayFor(3);
                if(Home1.Has(HomeKind.OilTank)) break;
            }
            State("after placement");
            Require(Home1.Has(HomeKind.OilTank),"placed tank");
            yield return HandsFree();
            yield return Tap(Key.Digit3);
            foreach(var tank in Home1.Fittings.Values)
            {
                if(tank.Kind!=HomeKind.OilTank) continue;
                yield return Aim(World(Home1,tank.Inlet-Vector3.up*.08f));
                yield return PlayFor(4);
                Note($"tank prompt {game.Prompt}");
                Snap("inlet");
                if(game.PointingAtTank && game.CanPourInto(tank)) yield return Tap(Key.E);
                yield return PlayFor(6);
                break;
            }
            Note($"remaining {game.Pack.Store.Slots[game.Pack.CanisterSlot].Charge} g, {game.Prompt}");
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_QUEST_LEG")=="oil-home") yield break;
            yield return Tap(Key.Tab);
            yield return PlayFor(7);
            Snap("check-can");
            yield return Tap(Key.Tab);
            yield return ReadEntry("tripod drill",0,7);
        }

        static IEnumerator StockTrip()
        {
            if(game.Home.Indoors)
            {
                if(game.Pack.Held==Tool.Canister) yield return Tap(Key.Digit3);
                yield return Aim(World(Home1,Hearth.Position+Vector3.up*.7f));
                yield return PlayFor(2);
                yield return Tap(Key.E);
                yield return PlayFor(9);
                Snap("bars");
                Require(game.Pack.Oven!=null,"look at spare bars");
                yield return Shift(Stuff.IsMaterial,false);
                yield return PlayFor(6);
                Snap("taken");
                yield return Tap(Key.Tab);
                State("materials");
                yield return Leave();
            }
            if(Lumps(Matter.Copper)<4)
            {
                yield return Hike("Copper");
                yield return Sweep(Matter.Copper,"Copper",target:6,keepSearching:true);
                yield return Tap(Key.Tab);
                yield return PlayFor(8);
                Snap("haul");
                yield return Tap(Key.Tab);
            }
            yield return Hike("Home");
            yield return Enter();
            Require(game.Home.Indoors,"back from copper");
            yield return MeltForLamp(Matter.Copper,Substance.Wire);
        }

        static IEnumerator MoreSteel()
        {
            if(!Home1.Cable.Plugged)
            {
                yield return Leave();
                yield return Cable();
                State("restored power");
                yield return Enter();
            }
            yield return ReadEntry("furnace",0,5);
            yield return Empty();
            yield return Leave();
            yield return Go("steps by iron",()=>Yard1,1,false,15,true);
            for(int i=0;i<8;i++)
            {
                face(i*45,24);
                yield return PlayFor(2);
                Snap("iron-ground-"+i);
            }
            yield return TryLeg("iron near hatch",Sweep(Matter.Iron,"Iron",135));
            yield return Enter();
            yield return Empty();
            yield return Leave();
            yield return LampFlight("Graphite");
            yield return AtRock(Matter.Graphite,"Graphite");
        }

        static IEnumerator LastTrip()
        {
            // Walk a few more paces along the last approach past the ferns.
            for(int i=0;i<4 && Lumps(Matter.Graphite)==0;i++)
            {
                face(110+i*75,25);
                yield return PlayFor(1,null,Key.W);
                yield return TryLeg("scan-"+i,Sweep(Matter.Graphite,"Graphite",i*40));
            }
            yield return HandsFree();
            yield return Tap(Key.Tab);
            yield return PlayFor(8);
            Snap("last-load");
            yield return Tap(Key.Tab);
            yield return LampFlight("Home");
            yield return Tap(Key.F);
            yield return PlayFor(3);
            yield return LeaveShip1();
            Require(game.Outside,"back with graphite");
            if(!Home1.Cable.Plugged) yield return Cable();
            yield return Enter();
            if(Lumps(Matter.Iron)==0)
            {
                yield return Leave();
                yield return Go("iron beside steps",()=>Yard1,1,false,15,true);
                yield return Sweep(Matter.Iron,"Iron",135);
                yield return Enter();
            }
            yield return Aim(World(Home1,Hearth.Position+Vector3.up*.7f));
            yield return PlayFor(2);
            yield return Tap(Key.E);
            yield return PlayFor(4);
            Require(game.Pack.Oven!=null,"furnace");
            yield return Shift(t=>t==Stuff.Item(Matter.Iron) || t==Stuff.Item(Matter.Graphite));
            yield return PlayFor(4);
            Snap("steel-load");
            yield return Wait("steel",()=>Bars(Substance.Steel)>0,60);
            yield return Shift(Stuff.IsMaterial,false);
            yield return PlayFor(4);
            yield return Tap(Key.Tab);
            State("press supplies");
            yield return Leave();
            yield return VisitPrinter(Tool.Fitting);
            yield return LeaveShip1();
            yield return CraftAndHold(HomeKind.Press);
            for(int i=0;i<16;i++)
            {
                face(i*22.5f,22);
                yield return PlayFor(3);
                Note($"press {game.Build.Card} {game.Build.Note}");
                if(!game.Build.Ready) continue;
                Snap("press-preview");
                yield return Click();
                yield return PlayFor(4);
                if(Home1.Has(HomeKind.Press)) break;
            }
            State("press site");
            yield return HandsFree();
            yield return ReadEntry("soil press",0,7);
            yield return ReadEntry("solar panel",0,7);
            yield return ReadEntry("wind turbine",0,6);
        }

        static IEnumerator Hike(string destination)
        {
            yield return SelectPlace(destination);
            Require(game.Map.FollowedName(0)==destination,"walking to "+destination);
            var hud=game.GetComponent<Instruments>();
            int snags=0;
            for(int i=0;i<180;i++)
            {
                if(!hud.SurfacePin(out var mark)) break;
                Vector3 delta=mark-game.transform.position;
                delta.y=0;
                float distance=delta.magnitude;
                if(i%10==0) Note($"walk {destination} {distance:F0} m, {game.Load.Kg:F0} kg");
                if(distance<(destination=="Home"?12:5)) break;
                face(Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg,8);
                var start=game.transform.position;
                yield return PlayFor(distance>20?3:.65f,null,Key.W,Key.LeftShift);
                if(Flat(start,game.transform.position)>.6f) continue;
                Note($"blocked {distance:F0} m from {destination} {game.Prompt}");
                yield return PlayFor(1.8f,null,Key.Space,(snags++/3)%2==0?Key.D:Key.A);
                if(snags>=10) break;
            }
            yield return PlayFor(3);
            Snap("approach-"+destination);
            Note($"end walk to {destination}, {snags} sidesteps");
            if(hud.SurfacePin(out var end)) Require(Flat(end,game.transform.position)<15,"reached "+destination);
        }

        static IEnumerator NextTrip()
        {
            // After the eighth quest, select a leg by the checkpoint it starts from.
            // The last leg uses HELIOPAUSE_QUEST_SECONDS=414 after the 53:06 save.
            var leg=Environment.GetEnvironmentVariable("HELIOPAUSE_QUEST_LEG");
            if(leg=="last")
            {
                yield return TryLeg("last trip",LastTrip());
                yield return ReadEntry("ores",0,10);
                yield return ReadEntry("power post",0,6);
                yield break;
            }
            if(leg=="restart")
            {
                yield return MoreSteel();
                yield break;
            }
            if(leg is "hike" or "wire")
            {
                yield return StockTrip();
                yield break;
            }
            int can=game.Pack.CanisterSlot;
            if(can>=0 && game.Pack.Store.Slots[can].OilLevel>=1)
            {
                if(leg=="guide")
                    yield return OilGuide();
                else if(leg=="blocks")
                    yield return ReadEntry("blocks",0,6);
                else if(leg=="press")
                {
                    yield return ReadEntry("blocks",1,5);
                    yield return ReadEntry("first home",0,6);
                    yield return BuyAndBuild();
                }
                else yield return AfterOil();
                yield break;
            }
            if(game.Outside)
            {
                yield return LookForOil();
                yield break;
            }
            yield return Tap(Key.F5);
            yield return PlayFor(7);
            Snap("finished");
            yield return Tap(Key.F5);
            yield return Tap(Key.F1);
            if(game.Reading && game.Book.Page==null)
            {
                foreach(char c in "oil canister")
                {
                    InputSystem.QueueTextEvent(Keyboard.current,c);
                    yield return PlayFor(.25f);
                }
                yield return PlayFor(3);
                Snap("oil-search");
                yield return Tap(Key.Enter);
            }
            yield return PlayFor(12);
            Snap("oil-page");
            Note($"book {game.Book?.Page?.name}");
            if(game.Reading) yield return Tap(Key.F1);
            if(game.Pack.Held==Tool.Lamp) yield return Tap(Key.Digit5);
            yield return Helm1();
            if(!game.avionics.OreMode) yield return Tap(Key.N);
            yield return Tap(Key.Tab);
            yield return PlayFor(9);
            Snap("oil-pulse");
            yield return Tap(Key.F);
            yield return PlayFor(3);
            yield return LeaveShip1();
            Require(game.Outside,"on foot for oil");
            if(game.Pack.Held!=Tool.Lamp) yield return Tap(Key.Digit5);
            for(int i=0;i<8;i++)
            {
                face(45*i,12);
                yield return PlayFor(2);
                Snap("horizon-"+i);
            }
        }

        static IEnumerator LookForOil()
        {
            int slot=game.Pack.CanisterSlot;
            Require(slot>=0,"canister on belt");
            if(game.transform.position.x<0)
            {
                // The pool was on our right under the hull, ground-6.
                if(game.Pack.Held!=Tool.Lamp) yield return Tap(Key.Digit5);
                face(90,35);
                yield return PlayFor(3);
                Snap("pool");
                yield return PlayFor(1,null,Key.W);
                face(90,60);
                yield return PlayFor(2);
                Snap("wet");
                yield return Tap(Key.Digit1+slot);
                yield return FillCan(slot,true);
                if(game.Pack.Store.Slots[slot].Charge==0) yield break;
                yield return Tap(Key.Tab);
                yield return PlayFor(6);
                Snap("full");
                yield return Tap(Key.Tab);
                yield return Tap(Key.Digit5);
                yield return Go("back round bow",()=>new Vector3(-8,0,10),1,false,20);
                yield return Go("toward hatch",()=>new Vector3(7,0,10),1,false,20);
                yield return In();
                yield return Tap(Key.Digit1+slot);
                yield return PlayFor(3);
                yield return Tap(Key.Tab);
                yield return PlayFor(8);
                Snap("oil-aboard");
                yield break;
            }
            if(game.Pack.Held!=Tool.Canister) yield return Tap(Key.Digit1+slot);
            yield return PlayFor(4);
            yield return Tap(Key.Tab);
            yield return PlayFor(7);
            Snap("canister-card");
            yield return Tap(Key.Tab);
            yield return Tap(Key.Digit5);
            // The panel at the end of survey read 112 degrees left, range 8 m.
            // Round Swift's nose with the lamp and look across that patch.
            yield return Go("past bow",()=>new Vector3(7,0,10),1,false,15);
            yield return Go("across bow",()=>new Vector3(-8,0,10),1,false,20);
            yield return Go("near oil",()=>new Vector3(-8,0,0),1,false,15);
            for(int i=0;i<8;i++)
            {
                face(180+i*45,34);
                yield return PlayFor(2);
                Snap("ground-"+i);
            }
            yield return Tap(Key.Digit1+slot);
            yield return FillCan(slot,false);
        }

        static IEnumerator FillCan(int slot,bool pool)
        {
            for(int i=0;i<6;i++)
            {
                if(pool) face(90+(i%3-1)*25,i<3?58:72);
                else face(180+(i%3-1)*40,i<3?27:48);
                yield return PlayFor(1);
                Pointer(true);
                yield return PlayFor(3);
                Pointer(false);
                yield return PlayFor(.5f);
                Note($"canister {game.Pack.Store.Slots[slot].Charge} g, {game.Prompt}");
                Snap("pour-"+i);
                if(game.Pack.Store.Slots[slot].Charge>0)
                {
                    Pointer(true);
                    yield return PlayFor(25,()=>game.Pack.Store.Slots[slot].OilLevel>=1);
                    Pointer(false);
                    Note($"filled {game.Pack.Store.Slots[slot].Charge} g");
                    break;
                }
            }
        }

        static IEnumerator LampTrip()
        {
            if(game.Pack.Store.Holds(Tool.Glass)>0 && game.Pack.Store.Holds(Tool.Wire)>0)
            {
                yield return PrintLamp();
                yield break;
            }
            if(game.Outside && Lumps(Matter.Copper)>0 && game.Home.Of(Home1)!=null && Flat(Door(0),game.transform.position)<60)
            {
                yield return FinishLamp();
                yield break;
            }
            if(Lumps(Matter.Quartz)>0)
            {
                yield return ReadPlan(Quest.Lamp);
                if(Lumps(Matter.Copper)==0)
                {
                    yield return LampFlight("Copper");
                    yield return AtRock(Matter.Copper,"Copper");
                    yield break;
                }
                yield return LampFlight("Home");
                yield return Tap(Key.F);
                yield return PlayFor(3);
                yield return LeaveShip1();
                Require(game.Outside,"returned with both ores");
                yield break;
            }
            if(game.Seat==Expedition.Station.Helm)
            {
                if(game.Map.FollowedName(0)!="Quartz") yield return LampFlight("Quartz");
                yield return AtRock(Matter.Quartz,"Quartz");
                yield break;
            }
            yield return ReadPlan(Quest.Lamp);
            yield return LeaveShip1();
            Require(game.Outside,"at the steps");
            var toward=Door(0)-Yard1;
            toward.y=0;
            var side=Vector3.Cross(Vector3.up,toward.normalized);
            var via=Door(0)-toward.normalized*13+side*7;
            yield return Go("past pit",()=>via,.7f,true,14,true);
            yield return Go("door from right",()=>Door(1)+side*3,.8f,false,12,true);
            yield return Empty();
            Require(game.Pack.Store.Holds(Stuff.Item(Substance.Steel))>0,"spare steel");
            yield return Leave();
            yield return Go("around the iron",()=>via,.7f,true,12,true);
            yield return LampFlight("Quartz");
        }

        static IEnumerator LampFlight(string destination)
        {
            if(game.Seat!=Expedition.Station.Helm) yield return Helm1();
            if(!game.EngineOn) yield return Tap(Key.I);
            yield return PlayFor(10,()=>game.EngineSpool>=1);
            if(destination!="Home")
            {
                if(!game.avionics.OreMode) yield return Tap(Key.N);
                yield return Tap(Key.Tab);
                yield return PlayFor(8);
                Snap("pulse-"+destination);
            }
            yield return FlyMarked(destination);
        }

        static IEnumerator MeltForLamp(Matter ore,Substance bar)
        {
            yield return Aim(World(Home1,Hearth.Position+Vector3.up*.7f));
            yield return frames(6);
            yield return Tap(Key.E);
            yield return frames(6);
            Require(game.Pack.Oven!=null,"furnace open");
            yield return Shift(t=>t==Stuff.Item(ore));
            yield return PlayFor(3);
            Snap("melt-"+bar);
            Note($"loaded {ore}, {Holds(Fire)}");
            yield return Wait(bar.ToString(),()=>Bars(bar)>0,120);
            Require(Bars(bar)>0,"made "+bar);
            yield return Shift(t=>t==Stuff.Item(bar),false);
            yield return PlayFor(1);
            Require(game.Pack.Store.Holds(Stuff.Item(bar))>0,"took "+bar);
            State("first "+bar);
            yield return Tap(Key.Tab);
        }

        static IEnumerator FinishLamp()
        {
            yield return HandsFree();
            yield return Aim(Door(0,1));
            yield return PlayFor(2);
            Snap("back-home");
            var toward=Door(0)-Yard1;
            toward.y=0;
            var side=Vector3.Cross(Vector3.up,toward.normalized);
            var via=Door(0)-toward.normalized*13+side*7;
            bool close=Flat(Door(0),Yard1)<12;
            if(!close) yield return Go("round pit",()=>via,.7f,true,15,true);
            if(!Home1.Cable.Plugged)
            {
                yield return Cable();
                if(!close) yield return Go("past pit",()=>via,.8f,true,18,true);
            }
            if(!close) yield return Go("door from right",()=>Door(1)+side*3,.8f,false,12,true);
            yield return Enter();
            yield return MeltForLamp(Matter.Quartz,Substance.Glass);
            yield return MeltForLamp(Matter.Copper,Substance.Wire);
            yield return ReadPlan(Quest.Lamp);
            yield return Leave();
            if(!close) yield return Go("back to ship",()=>via,.7f,true,12,true);
            yield return PrintLamp();
        }

        static IEnumerator PrintLamp()
        {
            if(game.Outside)
            {
                yield return Go("in front of steps",()=>Yard1,.3f,false,10,true);
                yield return Aim(Hatch1);
                yield return PlayFor(1);
                Note($"from ground {game.Prompt}");
                Snap("stairs");
                bool Climb()=>game.ClimbOffered || !game.Outside;
                if(!Climb()) yield return PlayFor(.65f,Climb,Key.W);
                if(game.Outside && Climb()) yield return Tap(Key.E);
                if(game.Outside)
                {
                    yield return Aim(Hatch1);
                    yield return PlayFor(1.4f,Climb,Key.Space,Key.W);
                    if(game.Outside && Climb()) yield return Tap(Key.E);
                }
                yield return PlayFor(2);
                Note($"by hatch {game.Prompt} aboard {!game.Outside}");
            }
            yield return VisitPrinter(Tool.Lamp);
            int at=Array.FindIndex(game.Pack.Store.Slots,s=>s.Item==Tool.Lamp);
            Require(at>=0 && at<Inventory.BeltSize,"lamp on belt");
            Require(game.QuestDone(Quest.Lamp),"hand lamp complete");
            yield return Tap(Key.Digit1+at);
            yield return PlayFor(3);
            Require(game.Pack.Held==Tool.Lamp,"lamp equipped");
            Note($"lamp in hand on key {at+1}");
            Snap("lamp-in-hand");
        }

        static IEnumerator FirstCan()
        {
            yield return ReadPlan(Quest.Canister);
            yield return Aim(World(Home1,Hearth.Position+Vector3.up*.7f));
            yield return Wait("two more steel",()=>Bars(Substance.Steel)>=2,70);
            yield return Empty();
            yield return Leave();
            var toward=Door(0)-Yard1;
            toward.y=0;
            var side=Vector3.Cross(Vector3.up,toward.normalized);
            var via=Door(0)-toward.normalized*13+side*7;
            yield return Go("around the iron",()=>via,.7f,true,12,true);
            yield return VisitPrinter();
            Require(game.Pack.Store.Holds(Tool.Canister)>0 && game.QuestDone(Quest.Canister),"printed canister completes its quest");
            yield return ReadPlan(Quest.Lamp);
        }

        static IEnumerator Workshop()
        {
            if(!game.Outside) yield return LeaveShip1();
            yield return HandsFree();
            yield return Aim(Door(0,1));
            yield return PlayFor(2);
            Snap("homeward");
            // Circle to the right of the iron pit in front of the door.
            var toward=Door(0)-game.transform.position;
            toward.y=0;
            var side=Vector3.Cross(Vector3.up,toward.normalized);
            var via=Door(0)-toward.normalized*13+side*7;
            if(!FirstFive || !Home1.Cable.Lies) yield return Go("past the pit",()=>via,.7f,true,15,true);
            Require(game.Outside,"still on foot");
            if(game.QuestDone(Quest.Power))
            {
                Require(HomeField.Cold(Home1),"taking off disconnects the shelter");
                yield return Cable();
            }
            else
            {
                yield return ReadPlan(Quest.Power);
                if(Home1.CableOutlet(out _)) yield return Cable();
                else yield return FitPost();
            }
            Require(!HomeField.Cold(Home1),"furnace has power after returning home");
            CheckFinish(Quest.Power);
            Require(!game.QuestDone(Quest.Steel),"power alone produces no steel");
            if(FirstFive && !FirstSteel) yield break;
            yield return Go("back around pit",()=>via,.8f,true,18,true);
            yield return Go("door from right",()=>Door(1)+side*3,.8f,false,12,true);
            Require(game.Outside,"by the door");
            yield return ReadPlan(Quest.Steel);
            yield return Stoke();
            yield return Wait("steel",()=>Bars(Substance.Steel)>0,120);
            CheckFinish(Quest.Steel);
            yield return Empty();
            State("first steel");
        }

        static IEnumerator Outbound()
        {
            if(game.Seat!=Expedition.Station.Helm) yield return Helm1();
            if(!game.EngineOn) yield return Tap(Key.I);
            yield return PlayFor(10,()=>game.EngineSpool>=1);
            if(!game.avionics.OreMode) yield return Tap(Key.N);
            yield return Tap(Key.Tab);
            yield return PlayFor(5);
            Snap("graphite-pulse");
            yield return FlyMarked("Graphite");
            yield return Tap(Key.F);
            yield return PlayFor(3);
            yield return LeaveShip1();
            Require(game.Outside,"beside the mark");
            var hud=game.GetComponent<Instruments>();
            Vector3 Rock()
            {
                if(!hud.SurfacePin(out var mark)) throw new InvalidOperationException("lost mark");
                return mark;
            }
            // The visor hides the caption within five metres.
            if(Flat(Rock(),game.transform.position)>5)
                yield return Go("marked outcrop",Rock,5,true,40);
            yield return PlayFor(2);
            Snap("outcrop");
        }

        static IEnumerator SelectPlace(string destination)
        {
            yield return Tap(Key.M);
            yield return PlayFor(4);
            Require(game.Map.Open,"surface map");
            Snap("select");
            var open=game.Map.GetType().GetField("placesOpen",Deep);
            if(!(bool)open.GetValue(game.Map)) yield return ClickMapOrBook(game.Map.PlacesButton.center);
            Require((bool)open.GetValue(game.Map),"Places visible");
            yield return PlayFor(3);
            Snap("places");
            // Places sorts by distance each time. Read just the names painted
            // in the visible rows and click the first matching label.
            var map=game.Map;
            var type=map.GetType();
            var rows=(IList)type.GetField("rows",Deep).GetValue(map);
            int top=(int)type.GetField("scroll",Deep).GetValue(map);
            int count=(int)type.GetProperty("VisibleRows",Deep).GetValue(map);
            int row=-1;
            for(int i=0;i<count;i++)
            {
                var entry=rows[top+i];
                var place=(Landmark)entry.GetType().GetField("Place",Deep).GetValue(entry);
                Note($"Places {i+1} {place.Name}");
                if(place.Name==destination && row<0) row=i;
            }
            Require(row>=0,"visible row for "+destination);
            yield return ClickMapOrBook(game.Map.RowPixels(row).center);
            yield return PlayFor(2);
            Snap("choice");
            Note($"selected {game.Map.FollowedName(0)}");
            if(game.Map.FollowedName(0)!=destination)
            {
                yield return ClickMapOrBook(game.Map.RowPixels(row).center);
                yield return PlayFor(1);
                if(game.Map.FollowedName(0)!=destination) yield return ClickMapOrBook(new Vector2(1086,560));
                Snap("follow");
            }
            yield return PlayFor(2);
            yield return Tap(Key.M);
            yield return PlayFor(1);
        }

        static IEnumerator WayBackFlight()
        {
            game.QuestPin=Quest.Room;
            yield return LeaveShip1();
            Require(game.Outside,"outside Swift");
            yield return UnfoldCrate();
            Require(game.SurfaceGuide?.Kind==PlaceKind.Home,"home on placement");
            game.QuestPin=Quest.Graphite;
            yield return HandsFree();
            yield return Outbound();
            yield return Dig(Matter.Graphite,1);
            Require(Lumps(Matter.Graphite)>0 && game.SurfaceGuide?.Kind==PlaceKind.Home,"graphite restores home on foot");
            yield return HandsFree();
            yield return PlayFor(3);
            yield return Helm1();
            if(!game.EngineOn) yield return Tap(Key.I);
            yield return PlayFor(10,()=>game.EngineSpool>=1);
            yield return FlyMarked("Home",true);
        }

        static IEnumerator FlyMarked(string destination,bool automatic=false)
        {
            automatic|=FirstFive && destination=="Home";
            if(!automatic && (destination=="Home" || game.QuestDone(Quest.Lamp))) yield return SelectPlace(destination);
            else if(destination=="Home")
            {
                Require(!game.Map.Open && game.Map.Followed(0)<0 && game.SurfaceGuide?.Kind==PlaceKind.Home,"automatic return");
                Snap("home-at-helm");
            }
            var hud=game.GetComponent<Instruments>();
            Vector3 Mark()
            {
                if(!hud.SurfacePin(out var mark)) throw new InvalidOperationException("no guidance mark");
                return Vector3.ProjectOnPlane(mark,Quaternion.Inverse(game.Rotation)*Vector3.up);
            }
            Note($"guidance {game.SurfaceGuide?.Name}, power {game.Power.Live}, map {game.Map.Open}");
            Note($"following {game.SurfaceGuide?.Name} {Mark().magnitude:F0} m");
            Require(game.SurfaceGuide?.Name==destination,"chose destination");
            yield return PlayFor(40,()=>game.Hovering && game.Local.Clearance>420,Key.Space);
            Require(game.Hovering && game.Local.Clearance>10,"lifted");
            yield return PlayFor(12,()=>game.PilotVelocity.magnitude<2,Key.X);
            for(int i=0;i<60 && Mark().magnitude>18;i++)
            {
                var pin=Mark();
                float d=pin.magnitude;
                Note($"mark {game.SurfaceGuide?.Name} {d:F0} m, clearance {game.Local.Clearance:F0} m");
                var keys=new System.Collections.Generic.List<Key>();
                if(Mathf.Abs(pin.x)>.3f*d) keys.Add(pin.x>0?Key.D:Key.A);
                if(Mathf.Abs(pin.z)>.3f*d) keys.Add(pin.z>0?Key.W:Key.S);
                if(game.Local.Clearance<170 && d>150)
                {
                    yield return PlayFor(20,()=>game.Local.Clearance>320,Key.Space);
                    yield return PlayFor(12,()=>game.PilotVelocity.magnitude<2,Key.X);
                    continue;
                }
                yield return PlayFor(Mathf.Min(5,Mathf.Sqrt((d-12)/25)),()=>Mark().magnitude<18 || game.Local.Clearance<65 || game.PilotVelocity.magnitude>110,keys.ToArray());
                yield return PlayFor(15,()=>game.PilotVelocity.magnitude<2,Key.X);
            }
            Require(Mark().magnitude<30,"near the mark");
            // With gear down, Swift sinks at landing speed even hundreds of metres up.
            // Descend first, then brake and lower the legs for the final approach.
            if(FirstFive && game.Local.Clearance>75)
            {
                if(game.GearDown) yield return Tap(Key.L);
                for(int i=0;i<240 && game.Local.Clearance>75;i++)
                {
                    float speed=game.Local.Clearance>180?32:12;
                    yield return PlayFor(.25f,null,game.VerticalSpeed < -speed?Key.X:Key.C);
                }
                yield return PlayFor(15,()=>game.PilotVelocity.magnitude<2,Key.X);
            }
            yield return TouchDown();
            Require(!game.Hovering && !game.Lost,"landed at the mark");
        }

        // Read each plan before the next frame, then leave the fresh belt for JourneyDig.
        static void CheckFirstDigTool()
        {
            var pack=game.Pack.Store.Slots;
            var hold=game.Stores.Slots;
            int belt=game.BeltTool(Tool.Grip);
            int bag=Inventory.BeltSize;
            Require(belt>=0 && game.Pack.Store.Holds(Tool.Mover)==0,"fresh multi-tool on belt");
            var grip=pack[belt];
            var previous=hold[0];
            var pocket=pack[bag];
            QuestPlan Iron() => game.QuestText((int)Quest.Iron);
            try
            {
                hold[0]=grip;
                pack[belt]=default;
                var fetch=Iron();
                Require(fetch.Door && fetch.Current.Contains("Swift") && fetch.Current.Contains("multi-tool") &&
                    !fetch.Current.Contains("Soil hose"),"stored grip leads back to Swift");
                pack[bag]=ItemStack.Of(Tool.Mover);
                Require(Iron().Current.Contains("Soil hose"),"loose hose works while grip is stored");
                hold[0]=previous;
                pack[bag]=grip;
                var move=Iron();
                Require(move.Current.Contains("multi-tool") && move.Current.Contains("belt"),"packed grip goes to belt");
            }
            finally
            {
                pack[bag]=pocket;
                pack[belt]=grip;
                hold[0]=previous;
            }
        }

        static IEnumerator Rust()
        {
            CheckFirstDigTool();
            var hud=game.GetComponent<Instruments>();
            Vector3 rock=default;
            yield return PlayFor(3,()=>hud.StarterRock(out rock));
            Require(hud.StarterRock(out rock),"visible iron mark outside Swift");
            Note($"iron mark {rock:F2} from {game.eyes.transform.position:F2}");
            yield return JourneyDig();
            yield return Aim(rock);
            if(Vector3.Distance(game.eyes.transform.position,rock)>GroundTool.Range-1)
            {
                yield return Go("marked iron",()=>rock,3,false,90,true);
                yield return Aim(rock);
            }
            // Small loose stones can fall between even closely spaced rays.
            // Follow the visor's centre and crown rays again after walking.
            if(Strata.Regional(LandingSite.Current.World))
            {
                var eye=game.eyes.transform.position;
                var islands=game.weather.Islands;
                Require(islands.VisibleIron(eye,eye,15,out rock),"exposed iron near the mark");
                Note($"iron face {rock:F2} from {eye:F2}");
                if(Vector3.Distance(eye,rock)>GroundTool.Range-1)
                {
                    yield return Go("iron face",()=>rock,2,false,15,true);
                    eye=game.eyes.transform.position;
                    if(islands.VisibleIron(eye,eye,15,out var closer)) rock=closer;
                }
                yield return Aim(rock);
            }
            float distance=Vector3.Distance(game.eyes.transform.position,rock);
            Require(distance<=GroundTool.Range,$"iron in digger range ({distance:F1} m)");
            yield return Push();
            yield return PlayFor(12,()=>Lumps(Matter.Iron)>=6);
            Pointer(false);
            Note($"dug {Lumps(Matter.Iron)} Iron");
            Require(game.QuestDone(Quest.Iron),"iron collected");
            yield return HandsFree();
            yield return ReadPlan(Quest.Room);
            face(75,5);
            yield return frames(8);
            yield return PlayFor(2,null,Key.W);
            yield return FirstShelter();
            yield return Leave();
            yield return ReadPlan(Quest.Graphite);
            if(FirstFive) yield break; // The caller handles power at home or flies to graphite.
            yield return Helm1();
            if(!game.EngineOn) yield return Tap(Key.I);
            yield return PlayFor(10,()=>game.EngineSpool>=1);
            if(!game.avionics.OreMode) yield return Tap(Key.N);
            yield return Tap(Key.Tab);
            yield return PlayFor(8);
            Snap("pulse");
            State("pulse");
            yield return FlyMarked("Graphite");
        }
    }
}
#endif

using System;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    internal enum QuestStage { None, Supplies, Craft, Belt, Stow, Select, Place, Connect, Melt, PickBox, LowerBox, HangBox, BrakeNow, Ridge, LookBack, Wear, Nose, Swift }
    internal enum OilTarget { None, Seep, Inlet, Pump }

    // The display can match the active control without parsing translated instructions.
    internal readonly struct QuestStep
    {
        internal readonly string Text;
        internal readonly HomeKind Machine;
        internal readonly Matter Gather;
        internal readonly QuestStage Stage;
        internal readonly int Slot;
        internal readonly Tool Ingredient;
        internal readonly bool Helm,Door,LeaveHelm;
        internal readonly OilTarget Oil;
        internal readonly ushort OvenId,PrinterId;
        internal readonly bool Output;
        internal QuestStep(string text,HomeKind machine=HomeKind.None,Tool ingredient=Tool.None,QuestStage stage=QuestStage.None,int slot=-1,bool helm=false,
            Matter gather=Matter.Air,ushort ovenId=0,bool output=false,OilTarget oil=OilTarget.None,bool door=false,bool leaveHelm=false,ushort printerId=0) =>
            (Text,Machine,Ingredient,Helm,Gather,OvenId,PrinterId,Output,Oil,Stage,Slot,Door,LeaveHelm)=(text,machine,ingredient,helm,gather,ovenId,printerId,output,oil,stage,slot,door,leaveHelm);
        public static implicit operator QuestStep(string text) => new(text);
    }

    internal readonly struct QuestCost
    {
        internal readonly string Label;
        internal readonly Tool Item;
        internal readonly int Have;
        internal QuestCost(Tool item,string label,int have) => (Item,Label,Have)=(item,label,have);
    }

    internal readonly struct QuestPlan
    {
        internal readonly string Name,Why,Missing,Current,Result,Next;
        internal readonly QuestCost[][] Cost;
        internal readonly string[] Steps;
        internal readonly Matter Gather;
        internal readonly Tool Ingredient;
        internal readonly bool Helm,Door,LeaveHelm;
        internal readonly OilTarget Oil;
        internal readonly ushort OvenId,PrinterId;
        internal readonly bool Output;
        internal readonly HomeKind Machine;
        internal readonly QuestStage Stage;
        internal readonly int Slot;

        readonly int ticks;
        internal bool Checked(int index) => (ticks & 1<<index)!=0;

        // The last row is the receipt itself. Earlier rows describe how to
        // get there, and may already be satisfied by another route.
        internal QuestPlan(bool done,string name,string why,QuestCost[][] cost,string missing,string result,string next,
            params (bool ready,QuestStep step)[] rows)
        {
            (Name,Why,Cost,Missing,Result,Next)=(name,why,cost,missing,result,next);
            Steps=new string[rows.Length];
            ticks=0;
            int first=-1;
            for(int i=0;i<rows.Length;i++)
            {
                // In a seat a step may have no button in front.
                Steps[i]=KeyMap.Told+rows[i].step.Text?.TrimStart();
                if(done || i<rows.Length-1 && rows[i].ready) ticks|=1<<i;
                else if(first<0) first=i;
            }
            if(first<0) first=rows.Length-1;
            Current=Steps[first];
            Machine=rows[first].step.Machine;
            Gather=rows[first].step.Gather;
            Ingredient=rows[first].step.Ingredient;
            Helm=rows[first].step.Helm;
            Stage=rows[first].step.Stage;
            Slot=rows[first].step.Slot;
            LeaveHelm=rows[first].step.LeaveHelm;
            Door=rows[first].step.Door;
            Oil=rows[first].step.Oil;
            OvenId=rows[first].step.OvenId;
            PrinterId=rows[first].step.PrinterId;
            Output=rows[first].step.Output;
        }
    }

    public sealed partial class Expedition
    {
        int OilSlot => Array.FindIndex(Pack.Store.Slots,s=>s.Item==Tool.Canister && s.Charge>0);

        internal bool CarryingOil => OilSlot>=0;

        string LeaveKey => Hands.OnPad?(Flying?"Hold ":"")+Heliopause.Hands.Sign(Settings.Physical(Ctx.Flight,Btn.Triangle)):
            KeyMap.Cap(KeyMap.Place.Helm,"F");

        string BlockSource(HomeSite site,int missing) => Home.Ledger.Stock(FreightPeer)>=missing?
            Build.ShipHint(site,new HomeCost(1),"Bring Swift closer to use its blocks"):null;

        static string StillNeeded(HomeCost bill) =>
            bill.Kg==0?"":"You still need "+bill.Words.Replace(" + "," and ")+".";

        internal string SwiftUnloadHint => Settled && Hull==ShipType.Swift && TooHeavyToLift
            ? "Unload cargo before lift-off." : null;

        internal string QuestShortfall(HomeCost lack,HomeSite site,string inputs="")
        {
            if(lack.Kg==0) return inputs;
            string text=inputs.Length>0?inputs:StillNeeded(lack);
            if(lack.Blocks==0) return lack.Steel==0?text:text+(Stores.Holds(Tool.Steel)>0?
                " Move steel from Swift to your pack.":" Melt Iron and Graphite in the furnace.");
            if(BlockSource(site,lack.Blocks) is string hint) return text+" "+hint+".";
            return text+(Crew?.Active==true && !Crew.IsHost?" Ask the host to buy blocks at SITE.":
                inputs.Length>0?" Land near SITE. At the helm, open the map. Ship > Review purchase.":
                " Land near SITE. Open the map at the helm. Choose Ship, then Review purchase.");
        }

        // Pilot's zero-based quest order. Reading a preview never changes progress or a machine.
        internal QuestPlan QuestText(int quest,HomeSite site=null) => BuildQuest(quest,QuestSources(quest,site));

        // Estimate a full tank in orbit at this pilot's breathing rank, up to automatic recall.
        string TimeOutside(Outfit suit)
        {
            float rate=PilotEffects.AirRate(PilotRanks().breathing,Elements.SpaceDrain(suit));
            int seconds=(int)Math.Round(Outfits.Of(suit).Tank/rate-Spacewalk.Recall(suit));
            return $"{seconds/60}:{seconds%60:00}";
        }

        static readonly int SteelRecipe=Smelt.Row(Matter.Iron);

        internal (HomeSite site,bool away,ushort id,ItemStore tray,Furnace oven) QuestSources(int quest,HomeSite site)
        {
            if(quest==(int)Quest.Ridge) return (Map.QuestHome(OceanWorld.World),false,0,null,null);
            site??=Pack.LockerSite??Home.Carried??Home.NearestOwn(120);
            // Out at the seam, price the post and count ore at the workshop we left.
            bool away=site==null && (quest==(int)Quest.Furnace || quest==(int)Quest.Canister || quest==(int)Quest.Seat || quest==(int)Quest.Power || quest==(int)Quest.Steel || quest==(int)Quest.Lamp || quest==(int)Quest.Copper || quest==(int)Quest.Oil || (Quest)quest is Quest.Vacuum or Quest.Linger or Quest.SuitWorkshop);
            if(away) site=quest==(int)QuestPin && !QuestsHidden?
                Map.QuestHome(OceanWorld.World)??Workshop(OceanWorld.World):Workshop(OceanWorld.World);
            ItemStore tray=null;
            Furnace oven=null;
            ushort id=0;
            if(site!=null && site.Find(HomeKind.Furnace,out var fit))
            {
                id=AtFurnace(out var view,out var aimed) && view.Site==site?aimed.Id:fit.Id;
                // An open tray owns its strip. A passing glance at another door
                // should not pull the visor away from a melt or its finished bars.
                if(Pack.Oven!=null && Pack.LockerSite==site) id=Pack.Locker;
                else if((Quest)quest is Quest.Power or Quest.Steel or Quest.Seat or Quest.Canister)
                {
                    // Steel first, then the melt, then the iron that waits. Otherwise a second
                    // furnace sends the pilot out to dig what lies in the other one.
                    int best=0;
                    ushort front=id;
                    foreach(var f in site.Fittings.Values)
                    {
                        if(f.Kind!=HomeKind.Furnace) continue;
                        site.Lockers.TryGetValue(f.Id,out var bin);
                        int rank=quest!=(int)Quest.Power && bin?.Holds(Tool.Steel)>0?3:
                            site.Furnaces.TryGetValue(f.Id,out var fire) && fire.State.Recipe==SteelRecipe?2:
                            bin?.Holds(Smelt.Table[SteelRecipe-1].Input)>0?1:0;
                        // Of two alike the one in front of the pilot stays.
                        if(rank>best || rank==best && rank>0 && f.Id==front) (best,id)=(rank,f.Id);
                    }
                }
                site.Lockers.TryGetValue(id,out tray);
                site.Furnaces.TryGetValue(id,out oven);
            }
            return (site,away,id,tray,oven);
        }

        // Aim and scanner queries read live sources even between pickups.
        Matter QuestOre(Quest quest)
        {
            ResolveQuest((int)quest,QuestSources((int)quest,null),true,out var ore);
            return ore;
        }

        internal QuestPlan BuildQuest(int quest,(HomeSite site,bool away,ushort id,ItemStore tray,Furnace oven) sources) =>
            (Quest)quest is Quest.Horizon or Quest.Breath ? LumenPlan((Quest)quest) :
            quest==(int)Quest.Nose?NosePlan():
            quest==(int)Quest.Ridge?RidgePlan():ResolveQuest(quest,sources,false,out _);

        bool sawSwift;
        // SwiftPlan: the bow is 4.47 m ahead of the deck origin. Lead out
        // past the starboard engines and up away from Vesper for the view.
        internal static readonly Vector3 SwiftBow=new(0,.7f,4.47f);
        // At parking height the horizon is 21 degrees down, about 4 m
        // of rise looking back from 6 m starboard and 9 m forward.
        internal Vector3 NoseMark
        {
            get
            {
                var up=Quaternion.Inverse(Rotation)*Vector3.up;
                return new Vector3(Mathf.Max(4,6+up.x*6),1+up.y*4,Mathf.Max(7,9+up.z*6));
            }
        }
        bool OffSwift => InOrbit && Path.World==0 && Walk.State==Spacewalk.Phase.Adrift && Walk.Holds(Lifeline.Rail.Hatch);
        bool PastBow => OffSwift && Walk.Position.z>=SwiftBow.z;
        internal bool LookingAtSwift => PastBow &&
            Vector3.Dot(eyes.transform.forward,(Vector3.up-eyes.transform.position).normalized)>.90f;

        QuestPlan NosePlan()
        {
            bool done=QuestDone(Quest.Nose);
            bool away=OffSwift;
            bool orbit=Crew?.Visiting!=true && (away || InOrbit && Path.World==0 && Path.OrbitSafe);
            bool helm=Seat==Station.Helm;
            bool back=sawSwift && !Outside && !Walk.Floating && Crew?.Visiting!=true;
            QuestStep flight=Crew?.Visiting==true?new QuestStep("Return to your own Swift."):Outside && !away?new("Board Swift.",door:true):
                !helm?new("Sit at Swift’s helm.",helm:true):new("Settle into orbit around Vesper.");
            QuestStep suit=WearSpareSuit();
            QuestStep air=SideHatchOpen?new("Close the door to refill.",door:true):new("Let your suit fill with air.");
            return new(done,QuestBits.Name(Quest.Nose),"See Vesper over Swift’s nose on the tether.",
                Array.Empty<QuestCost[]>(),"","You saw Vesper over Swift’s nose.","",
                (sawSwift || orbit,flight),
                (sawSwift || away || orbit && Sun.Direction.y>0,"Coast into daylight."),
                (sawSwift || away || !helm,new QuestStep("Leave the helm.",leaveHelm:true)),
                (sawSwift || away || Outfits.Suited(Outfit),suit),
                (sawSwift || away || Outfits.Suited(Outfit) && !LineAirLow,air),
                (sawSwift || away || SideHatchOpen,new QuestStep("Open the side door.",door:true)),
                (sawSwift || away,new QuestStep("Step out on the tether.",door:true)),
                (sawSwift || PastBow,new QuestStep("Drift up past Swift’s nose.",stage:QuestStage.Nose)),
                (sawSwift,new QuestStep("Look back at Swift.",stage:QuestStage.Swift)),
                (back,new QuestStep("Haul in to the door.",door:true)),
                (back && !DoorOpen,new QuestStep("Close the side door.",door:true)),
                (done,"Watch your air refill."));
        }

        const int RidgeRise=100;
        HomeSite RidgeHome => Map.QuestHome(OceanWorld.World);
        bool HighGround(HomeSite home) => OceanWorld.Height(Latitude*OceanWorld.Radius,SurfaceAngle*OceanWorld.Radius)
            >=home.Anchor.Level+RidgeRise;

        // No pin, flight history or shared receipt needed. The ground, not the
        // altitude of a hovering ship, must be above this pilot's Home.
        internal bool AtRidge() => Hull==ShipType.Swift && Settled && !Afloat && !Local.Embedded &&
            !Lost && Crew?.Visiting!=true && RidgeHome is { Standing:true } home &&
            Local.Position.y>=home.Anchor.Level+RidgeRise && HighGround(home);

        internal bool LookingBack()
        {
            if(ChangingSeat || Halted || Reading || Map.Open || QuestsOpen || Pack.Open ||
                !Outside && Seat is not (Station.Helm or Station.Window) ||
                Outside && transform.position.sqrMagnitude>100*100) return false;
            var anchor=RidgeHome.Anchor;
            var point=Instruments.PlacePoint(this,anchor.East/OceanWorld.Radius,anchor.North/OceanWorld.Radius,Seat==Station.Helm?0:2);
            var eye=eyes.transform;
            return Vector3.Dot(eye.forward,(point-eye.position).normalized)>.985f;
        }

        // The place in the pack window where a suit lies, in the pack or the hold beside it.
        internal int? SpareSuit()
        {
            int at=Array.FindIndex(Pack.Store.Slots,s=>Outfits.Is(s.Item));
            if(at>=0) return at;
            at=Crew?.Visiting==true?-1:Array.FindIndex(Stores.Slots,s=>Outfits.Is(s.Item));
            return at>=0?Inventory.SlotCount+at:null;
        }

        // One possible landing, never a waypoint or a condition of the quest.
        // Spread the terrain survey around Home over successive frames.
        HomeSite surveyedHome;
        int ridgeProbe;
        Vector3? ridgeOffset;
        internal Vector3? RidgeMark()
        {
            if(RidgeHome is not { Standing:true } home || Seat!=Station.Helm) return null;
            if(Hovering && HighGround(home))
                return Quaternion.Inverse(Rotation)*Vector3.down*Local.Clearance;
            if(home!=surveyedHome)
            {
                surveyedHome=home;
                ridgeProbe=0;
                ridgeOffset=null;
            }
            var a=home.Anchor;
            for(int i=0;i<3 && !ridgeOffset.HasValue && ridgeProbe<1024;i++,ridgeProbe++)
            {
                float angle=ridgeProbe*2.399963f;
                float distance=200+ridgeProbe*6;
                float x=Mathf.Cos(angle)*distance,z=Mathf.Sin(angle)*distance;
                float y=OceanWorld.Height(a.East+x,a.North+z);
                if(y>=a.Level+RidgeRise+5 && OceanWorld.TryLand(a.East+x,a.North+z,out _,out var normal) && normal.y>.98f)
                    ridgeOffset=new Vector3(x,y,z);
            }
            if(ridgeOffset is not Vector3 at) return null;
            return Quaternion.Inverse(Rotation)*Instruments.SurfaceOffset(this,a.East+at.x,a.North+at.z,at.y);
        }

        QuestStep WearSpareSuit()
        {
            if(SpareSuit() is int lies)
            {
                bool hold=lies>=Inventory.SlotCount;
                var spare=hold?Stores.Slots[lies-Inventory.SlotCount].Item:Pack.Store.Slots[lies].Item;
                return new($"{(Hands.OnPad?Heliopause.Hands.Sign(Settings.Physical(Ctx.Feet,Btn.Up)).ToString():KeyMap.Cap(KeyMap.Place.Foot,"Tab"))}   Put on the {Outfits.Of(Outfits.Worn(spare)).Name} from {(hold?"Swift’s hold":"your pack")}.",
                    stage:QuestStage.Wear,slot:lies);
            }
            return "Put on a suit before going outside.";
        }

        QuestPlan RidgePlan()
        {
            bool done=QuestDone(Quest.Ridge);
            bool landed=done || AtRidge();
            bool helm=Seat==Station.Helm;
            bool high=landed || !InOrbit && Hovering && RidgeHome is { Standing:true } home && HighGround(home);
            bool safe=HullAir.Good || Outfits.Suited(Outfit);
            bool aboard=!Outside && Crew?.Visiting!=true;
            const string board="Board Swift through the side door.";
            QuestStep start=RidgeHome==null?"Build a shelter for your Home mark.":
                Crew?.Visiting==true?"Return to your own Swift.":new QuestStep(board,door:true);
            QuestStep climb=new($"Climb to a ridge at least {RidgeRise} m above Home.",stage:QuestStage.Ridge);
            if(helm && !high)
            {
                if(InOrbit) climb="Return to the surface.";
                else if(SwiftUnloadHint is string unload) climb=unload;
                else if(!EngineOn) climb="Start Swift’s engine.";
            }
            QuestStep air=WearSpareSuit();
            QuestStep exit=new("Step outside for the view.",door:true);
            if(!done && landed && !Outside && !SideHatchOpen) exit=new("Open the side door.",door:true);
            if(landed && !safe && Outside) air=new("Get back inside Swift.",door:true);
            return new(done,QuestBits.Name(Quest.Ridge),"Look down on Home from a ridge of your choice.",
                Array.Empty<QuestCost[]>(),"","You found a lookout above Home.","",
                (landed || aboard && RidgeHome!=null,start),
                (landed || !SideHatchOpen,new QuestStep("Close Swift’s side door.",door:true)),
                (landed || helm,new QuestStep("Sit at Swift’s helm.",helm:true)),
                (high,climb),
                (landed,new QuestStep("Land on flat ground on the ridge.",stage:QuestStage.Ridge)),
                (landed && !helm,new QuestStep("Leave the helm.",leaveHelm:true)),
                (landed && safe,!done && landed && !safe?air:"Wear a suit if the air is thin."),
                (landed && Outside,exit),
                (false,new QuestStep("Look back at Home.",stage:QuestStage.LookBack)));
        }

        QuestPlan ResolveQuest(int quest,(HomeSite site,bool away,ushort id,ItemStore tray,Furnace oven) sources,
            bool oreOnly,out Matter oreTarget)
        {
            var (site,away,id,tray,oven)=sources;
            bool Has(HomeKind part) => site?.Has(part)==true;
            bool room=site?.Standing==true;
            const int nearOre=60;
            int Count(Tool item) => Pack.Store.Holds(item);
            // All cases share one tool ID. Prefer the selected copy, then the belt.
            int CaseSlot(HomeKind kind)
            {
                if(Pack.HeldFitting==kind) return Pack.FittingSlot;
                var slots=Pack.Store.Slots;
                for(int i=0;i<slots.Length;i++)
                    if(!slots[i].Empty && slots[i].Fitting==kind) return i;
                return -1;
            }
            bool powered=room && !HomeField.Cold(site);
            int steelRow=SteelRecipe-1;
            var steel=Smelt.Table[steelRow];
            var carbon=Array.Find(steel.With,p=>p.Ore==Matter.Graphite);
            var ironOre=steel.Input;
            var graphiteOre=Stuff.Item(carbon.Ore);
            int InTray(Tool item) => tray?.Holds(item)??0;
            bool melting=oven?.State.Recipe==steelRow+1;
            bool iron=InTray(steel.Input)>=steel.Batch;
            bool graphite=InTray(graphiteOre)>0 || oven!=null && tray!=null && oven.Lacks(tray,steelRow)<0;
            var idQuest=(Quest)quest;
            bool done=QuestDone(idQuest);
            bool home=room && !away;
            // Tab scans at the helm. The pack and placement controls are on foot.
            bool onSite=home && Outside && Seat!=Station.Helm;
            var lamp=Print.Table[Print.Row(Tool.Lamp)-1].Price;
            var can=Print.Table[Print.Row(Tool.Canister)-1].Price;
            var bars=HomeLedger.Bars(Pack.Store,Goods.Guest?null:Stores);
            bool Printing(Tool item) => Goods.State.Recipe==Print.Row(item);

            Matter HeatOre()
            {
                if(!onSite || tray==null || !powered || oven?.State.Starved==true || melting) return Matter.Air;
                if(!iron) return Count(ironOre)==0?Matter.Iron:Matter.Air;
                return !graphite && Count(graphiteOre)==0?Matter.Graphite:Matter.Air;
            }
            Matter SteelOre() => InTray(Tool.Steel)>0?Matter.Air:HeatOre();

            bool InFurnace(Matter rock) => InTray(Stuff.Item(rock))>0 || oven?.State.Recipe==Smelt.Row(rock);
            bool Missing(Matter rock) => Count(Stuff.Item(rock))==0 && !InFurnace(rock);
            var need=idQuest==Quest.Lamp && !Printing(Tool.Lamp)?lamp.Beyond(bars):default;
            bool glass=need.Glass>0 && need.Glass>InTray(Tool.Glass);
            bool wire=need.Wire>0 && need.Wire>InTray(Tool.Wire);
            var copperItem=Stuff.Item(Matter.Copper);
            int CopperNeeded() => Furnace.CopperForWire(oven,(float)Pack.Store.Spent(copperItem));
            Matter LampOre()
            {
                // Finish the mining trip before sending the pilot back for either melt.
                if(need.Steel==0)
                {
                    bool quartz=glass && Missing(Matter.Quartz);
                    bool copper=wire && !InFurnace(Matter.Copper) && Count(copperItem)<CopperNeeded();
                    if(quartz && (!copper || AtOre(Matter.Quartz) || !AtOre(Matter.Copper))) return Matter.Quartz;
                    if(copper) return Matter.Copper;
                }
                if(need.Steel>0 && (need.Glass==0 || InTray(Tool.Glass)==0) && (need.Wire==0 || InTray(Tool.Wire)==0))
                    return SteelOre();
                return Matter.Air;
            }

            var canLack=idQuest==Quest.Canister && !done && !Printing(Tool.Canister)?can.Beyond(bars):default;
            bool Loaded(Shipment job)
            {
                if(job?.Lumps==null) return false;
                foreach(var lump in job.Lumps)
                    if(lump.Item==copperItem && !lump.Empty) return true;
                return false;
            }
            bool visiting=idQuest==Quest.Copper && Crew?.Visiting==true;
            bool packedCopper=idQuest==Quest.Copper && Count(copperItem)>0;
            Shipment box=null;
            if(idQuest==Quest.Copper)
            {
                int best=0;
                for(int i=0;i<Manifest.Capacity;i++)
                {
                    if(Manifest[i] is not { Kind:FreightKind.Ore } job) continue;
                    if(job.Stage==FreightStage.Ground && job.Spot.Sunk) continue;
                    int score=(Loaded(job)?20:job.RoomForNewOre?10:0)+(job.Stage switch
                    {
                        FreightStage.Carried when job.Carrier==FreightPeer=>5,
                        FreightStage.Slung=>4, FreightStage.Ground=>3, _=>1
                    });
                    if(score>best) (best,box)=(score,job);
                }
            }
            bool printed=box!=null;
            var boxPrice=idQuest==Quest.Copper?Print.Table[Print.Row(Tool.Box)-1].Price:default;
            var boxLack=idQuest!=Quest.Copper || done || printed || Printing(Tool.Box)?default:boxPrice.Beyond(bars);
            bool loaded=Loaded(box),hung=box?.Stage==FreightStage.Slung;
            bool held=box?.Stage==FreightStage.Carried && box.Carrier==FreightPeer;
            bool blocked=printed && !loaded && !box.RoomForNewOre;
            Vector2? copperMark=null;
            bool atCut=printed && !loaded && !blocked && !packedCopper && NearOreMark(Matter.Copper,out copperMark);
            bool moveCloser=false;
            Matter BoxOre()
            {
                if(visiting || blocked || (packedCopper && printed) || box?.TippingPending==true) return Matter.Air;
                if(boxLack.Steel>0) return SteelOre();
                if(boxLack.Kg>0 && InTray(Tool.Carbon)==0 && Missing(Matter.Graphite)) return Matter.Graphite;
                if(loaded || !printed) return Matter.Air;
                if(!atCut) return hung?Matter.Copper:Matter.Air;
                if(held) return Matter.Copper;
                if(box.Stage!=FreightStage.Ground || !box.Spot.Locate(this,out var pose)) return Matter.Air;
                var face=Cutter.Mining;
                // Before the first cut, compare the box and the mark on the same walking grid.
                // Once aimed, the actual face can be beside or below the survey mark.
                const float reachSquared=OreFlight.Reach*OreFlight.Reach;
                if(face.Aimed && face.Ore==Matter.Copper)
                    moveCloser=(pose.position-face.Point).sqrMagnitude>=reachSquared;
                else if(copperMark is Vector2 toward)
                {
                    var offset=Rotation*(pose.position-transform.position);
                    moveCloser=(new Vector2(offset.x,offset.z)-toward).sqrMagnitude>=reachSquared;
                }
                return moveCloser?Matter.Air:Matter.Copper;
            }

            var quote=idQuest==Quest.Oil?Build.Recipe(HomeKind.OilTank):default;
            var tank=quote.Cost;
            bool fitted=idQuest==Quest.Oil && Has(HomeKind.OilTank);
            int tankSlot=idQuest==Quest.Oil?CaseSlot(HomeKind.OilTank):-1;
            bool paid=fitted || tankSlot>=0;
            bool fetchSteel=idQuest==Quest.Oil && !Pack.Open && !paid && quote.Why==HomeRefusal.Steel && Stores.Holds(Tool.Steel)>0;
            bool printCan=idQuest==Quest.Oil && Count(Tool.Canister)==0 && Stores.Holds(Tool.Canister)==0 && !Printing(Tool.Canister);
            int steelBars=bars.Steel;
            bool full=idQuest==Quest.Oil && CarryingOil;
            bool canSteel=printCan && steelBars<can.Steel;
            bool tankSteel=!fetchSteel && !paid && steelBars<tank.Steel;

            var supply=idQuest is Quest.Linger or Quest.SuitWorkshop?SuitStores(site):default;
            var wanted=done?Matter.Air:idQuest switch
            {
                Quest.Linger=>supply.Shortage(),
                Quest.SuitWorkshop when !supply.Printer=>supply.Shortage(printerOnly:true),
                Quest.Lamp=>LampOre(),
                Quest.Canister when canLack.Kg>0=>SteelOre(),
                Quest.Oil when canSteel || Count(Tool.Canister)>0 && full && tankSteel=>SteelOre(),
                Quest.Copper=>BoxOre(),
                _=>Matter.Air
            };
            oreTarget=wanted;
            if(oreOnly) return default;

            bool pad=Hands.OnPad;
            string Sign(Ctx context,Btn button) => Heliopause.Hands.Sign(Settings.Physical(context,button)).ToString();
            // Shared actions resume with the tool under the quest window. In a seat they describe a later walk.
            Ctx play=pad && Seat==Station.Walking?Hands.Under(this):Ctx.Foot;
            string Foot(string key,Btn button) => pad?Sign(play,button):KeyMap.Cap(KeyMap.Place.Foot,key);
            string use=Foot("E",Btn.Square),tools=Foot("Backquote",Btn.Down);
            string click=Heliopause.Hands.LeftClick.ToString();
            string place=pad?Sign(Ctx.Build,Btn.R2):click;
            string dig=pad?Sign(Ctx.Earth,Btn.R2):click;
            string more=Sign(Ctx.Flight,Btn.Down),mode=KeyMap.Cap(KeyMap.Place.Helm,"N");
            string pulse=pad?more:KeyMap.Cap(KeyMap.Place.Helm,"Tab");
            string Equip(Tool tool,bool withOil=false)
            {
                int slot=withOil?OilSlot:BeltTool(tool);
                if(slot>=Inventory.BeltSize) slot=-1;
                string key=pad?BeltButton(slot):slot<0?Foot("Tab",Btn.Up):KeyMap.Cap($"Digit{slot+1}");
                string name=tool switch
                {
                    Tool.Grip=>"multi-tool", Tool.Canister=>withOil?"canister with oil":"oil canister", _=>Items.Of(tool).Name
                };
                // A number selects from the belt, so sending the player to the inventory would mislead.
                if(slot<0) return $"{key}   Move the {name} from your pack to your belt.";
                return tool==Tool.Grip?$"{key}   Take out your multi-tool.":$"{key}   Select the {name}.";
            }
            string Set(HomeKind part) => part switch
            {
                HomeKind.PowerPost=>$"{place}   Place the power post on Swift’s left, opposite the steps.",
                _=>$"{place}   Place the {HomeShape.Name(part).ToLowerInvariant()} on the floor."
            };
            string scan=$"Hold {tools}. Choose Scan.";
            string aimButton=pad?Sign(Ctx.Foot,Btn.L2):Heliopause.Hands.RightClick.ToString();
            string Aim(Matter ore) => Settings.zoomToggle?$"Press {aimButton}. Point at rocks until you find {Ore.Of(ore).Name}.":$"Hold {aimButton} on rocks until you find {Ore.Of(ore).Name}.";
            string cut=$"Hold {tools}. Choose Dig.";
            string Dig(Matter ore) => $"Hold {dig} on the {Ore.Of(ore).Name}.";
            string LeaveLevel() => $"{(pad?Sign(Ctx.Earth,Btn.R3):KeyMap.Cap(KeyMap.Place.Foot,"R"))}   Switch from Level to Dig.";
            string SelectDig()
            {
                if(Pack.Function==Tool.Mover && Cutter.Levels) return LeaveLevel();
                var tool=Pack.Store.Owns(Tool.Grip)?Tool.Grip:Tool.Mover;
                return Pack.Held==tool && Pack.Function!=Tool.Mover?cut:Equip(tool);
            }
            QuestStep FetchDigTool(Tool tool)
            {
                string name=tool==Tool.Grip?"multi-tool":Items.Of(tool).Name;
                if(Crew?.Visiting==true) return "Return to your own Swift.";
                if(!Inventory.OnFoot(this)) return LeaveShip();
                if(!AtShipStock) return new($"Return to Swift’s side door for the {name}.",door:true);
                if(Pack.Beside!=Stores)
                    return new($"{Foot("Tab",Btn.Up)}   Take the {name} from Swift’s hold.",door:Outside);
                int index=Array.FindIndex(Stores.Slots,s=>s.Item==tool);
                return new($"Move the {name} from Swift’s hold to your pack.",
                    stage:QuestStage.Belt,slot:Inventory.SlotCount+index);
            }
            QuestStep FirstDig(Tool tool)
            {
                if(tool==Tool.None) return "Find your multi-tool.";
                if(Pack.Held==tool || !Pack.Open && BeltTool(tool)>=0) return SelectDig();
                int slot=Array.FindIndex(Pack.Store.Slots,s=>s.Item==tool);
                return new(Equip(tool),stage:slot<Inventory.BeltSize?QuestStage.Select:QuestStage.Belt,slot:slot);
            }
            string Scan(Matter ore) => !Pack.ScannerEquipped?scan:Pack.ScannedOre==Ore.Of(ore).Name?cut:
                Pack.Scanner.Aiming?$"Look for {Ore.Of(ore).Name} on bare rock.":Aim(ore);
            string Mine(Matter ore)
            {
                bool digging=Pack.Function==Tool.Mover;
                if(digging && Cutter.Mining is { Aimed:true } face && face.Ore==ore) return Dig(ore);
                // Navigation pins use short names. The hand scanner and pack use the full name.
                string name=Crafting.Plain(ore);
                if(!Standing(out int world,out double lat,out double lon)) return digging?$"Aim at the {Ore.Of(ore).Name}.":Scan(ore);
                Vector2 toward;
                double east,north;
                if(Map.Guidance(world) is { Kind:PlaceKind.Ore } pin && pin.Name==name)
                {
                    toward=Course(this,lat,lon,pin.Latitude,pin.Longitude);
                    east=pin.Latitude*OceanWorld.Radius;
                    north=pin.Longitude*OceanWorld.Radius;
                }
                else
                {
                    if(PulseDistance(ore,lat,lon,out toward)>=nearOre && !NearbyPin(ore,world,lat,lon,out toward))
                        return digging?$"Aim at the {Ore.Of(ore).Name}.":Scan(ore);
                    east=lat*OceanWorld.Radius+toward.x;
                    north=lon*OceanWorld.Radius+toward.y;
                }
                if(!digging && quest!=(int)Quest.Lamp && (ore!=Matter.Graphite || toward.magnitude>GroundTool.Range))
                    return Scan(ore);
                if(!digging || !Cutter.CanDigAt(east,north))
                {
                    var right=Rotation*eyes.transform.right;
                    float side=toward.x*right.x+toward.y*right.z;
                    string direction=side>.5f?" to your right":side<-.5f?" to your left":"";
                    if(toward.magnitude>GroundTool.Range) return $"Walk to the {name} mark{direction}.";
                    if(!digging || Cutter.Levels) return SelectDig();
                    return Cutter.BeyondReach(east,north)?$"Step closer to the {name} mark{direction}.":
                        $"Aim down at the {name} mark{direction}.";
                }
                var depth=ore==Matter.Graphite?Cutter.GraphiteDepth(east,north):0;
                return depth>0?$"Hold {dig} at the mark. Graphite is {depth:0.0} m down.":
                    $"Hold {dig} at the mark to dig up {Ore.Of(ore).Name}.";
            }
            // QuestBoarding marks the side door for a Lamp helm step until we're aboard.
            string helm=idQuest==Quest.Lamp && Outside
                ? SideHatchOpen?"Climb aboard at Swift’s side door.":
                    PointingAtDoor?$"{use}   Open Swift’s side door.":$"{Foot("W",Btn.LS)}   Walk to Swift’s side door."
                : "Sit down at Swift’s helm.";
            string sweepStep=pad?$"{more}   Choose More, then Scan pulse.":$"{pulse}   Scan for ore.";
            string Land(Matter ore) => $"Land next to the {Crafting.Plain(ore)}.";
            QuestStep SideDoor(Matter ore=Matter.Air) => new(SideHatchOpen?$"{Foot("W",Btn.LS)}   Walk out through the side door.":
                PointingAtDoor?$"{use}   Open Swift’s side door.":$"{Foot("W",Btn.LS)}   Walk to Swift’s side door.",gather:ore,door:true);
            float PulseDistance(Matter ore,double latitude,double longitude,out Vector2 course)
            {
                course=default;
                float nearest=float.PositiveInfinity;
                var sweep=avionics.Minerals;
                if(!avionics.OreMode || !sweep.Active || sweep.Origin.World!=OceanWorld.World) return nearest;
                // Returns arrive in order from the pulse origin, not from where we are now.
                for(int i=0;i<sweep.Count;i++)
                {
                    var hit=sweep[i];
                    if(hit.Name!=Ore.Of(ore).Name) continue;
                    var offset=Course(this,latitude,longitude,hit.Site.Latitude,hit.Site.Longitude);
                    float range=offset.magnitude;
                    if(range>=nearest) continue;
                    nearest=range;
                    course=offset;
                }
                return nearest;
            }
            bool AtOre(Matter ore) => NearOreMark(ore,out _);
            bool NearOreMark(Matter ore,out Vector2? markOffset)
            {
                markOffset=null;
                if(!Outside || InOrbit) return false;
                if(Cutter.Mining is { Aimed:true } face && face.Ore==ore) return true;
                bool scanned=Pack.ScannedOre==Ore.Of(ore).Name && Pack.ScanDistance<nearOre;
                if(!Standing(out int world,out double latitude,out double longitude)) return scanned;
                // The lamp's survey pin may be spent. Follow the new pulse instead.
                Vector2 toward;
                if(quest==(int)Quest.Copper && ore==Matter.Copper && Map.Guidance(world) is { Kind:PlaceKind.Ore } mark &&
                    mark.Name==Crafting.Plain(ore))
                    toward=Course(this,latitude,longitude,mark.Latitude,mark.Longitude);
                else if(PulseDistance(ore,latitude,longitude,out toward)>=nearOre && !NearbyPin(ore,world,latitude,longitude,out toward))
                    return scanned;
                if(toward.magnitude>=nearOre) return scanned;
                markOffset=toward;
                return true;
            }
            bool NearbyPin(Matter ore,int world,double latitude,double longitude,out Vector2 toward)
            {
                toward=default;
                for(int i=0;i<Map.SurfacePinCount(world);i++)
                {
                    var pin=Map.Place(world,i);
                    if(pin.Kind!=PlaceKind.Ore || pin.Name!=Crafting.Plain(ore)) continue;
                    toward=Course(this,latitude,longitude,pin.Latitude,pin.Longitude);
                    if(toward.magnitude<nearOre) return true;
                }
                return false;
            }
            string FlightKey(string key,Btn button) => pad?Sign(Ctx.Flight,button):KeyMap.Cap(KeyMap.Place.Helm,key);
            QuestStep LeaveHelm(Matter ore=Matter.Air) => new($"{FlightKey("F",Btn.Triangle)}   Leave the helm.",gather:ore,leaveHelm:true);
            QuestStep LeaveShip()
            {
                if(Seat is Station.Berth or Station.Window)
                {
                    string stand=pad?Sign(Ctx.Seat,Btn.Square):use;
                    return Seat==Station.Berth?$"{stand}   Leave the bunk.":$"{stand}   Stand up.";
                }
                if(Seat!=Station.Helm)
                {
                    if(Flying && !Outside) return new QuestStep(helm,helm:true);
                    if(quest==(int)Quest.Iron && CabinExitClosed)
                        return new QuestStep(PointingAtCabinDoor?$"{use}   Open the cabin door.":
                            "Face the cabin door.",door:true);
                    return SideDoor();
                }
                if(Settled) return LeaveHelm();
                if(quest==(int)Quest.Power && room && !away)
                {
                    if(Build.StopJets(site) is string stop) return stop+".";
                    if(!EngineOn && (Local.Sprung || Local.Clearance<=1 && !WaterSite)) return "Wait for Swift to settle.";
                }
                if(InOrbit || WaterSite) return "Land Swift on solid ground.";
                if(!EngineOn) return $"{FlightKey("I",Btn.Left)}   Start the engines.";
                return LandingStep();
            }
            // Circle releases an existing hold. Thrust can cancel it after a brake tap.
            string ReleaseThrust()
            {
                var input=Hands;
                string forward=FlightKey("W",Btn.LS);
                if(input.Climb>0)
                {
                    string rise=FlightKey("Space",Btn.R2);
                    return input.Go>0?$"Release {forward} and {rise}":$"Release {rise}";
                }
                if(input.Climb<0) return $"Release {FlightKey("C",Btn.L2)}";
                if(input.Go>0) return pad?$"Centre {forward}":$"Release {forward}";
                return input.Go!=0 || input.Side!=0?"Release thrust":null;
            }
            string Braking() => ReleaseThrust() is string action?$"{action} while Swift brakes.":"Wait for Swift to slow down.";
            string BrakeStep(bool landing,out float drop)
            {
                drop=0;
                if(SafeBraking) return Braking();
                float limit=Local.Clearance<40 && WaterSite?HullDamage.WaterLimit:HullDamage.GearLimit;
                bool falling=Local.Active && VerticalSpeed< -limit;
                // Over the mark allow a controlled descent until the panel calls BRAKE NOW.
                if(landing && falling)
                {
                    var mass=Mass;
                    drop=Avionics.VerticalBrakeDistance(PilotVelocity,Altitude,Rotation,
                        mass.AccelerationScale*BoostGain,mass.Lift,mass.DragScale,EngineSpool);
                    falling=Local.Clearance<=drop-VerticalSpeed*3;
                }
                if(Warning is { Seconds: >0 } || falling)
                {
                    if(Holding) return Braking();
                    string brake=$"Tap {FlightKey("X",Btn.Circle)} to brake.";
                    return ReleaseThrust() is string action?$"{action}. {brake}":brake;
                }
                return null;
            }
            string LevelStep()
            {
                // Steering cancels leveling, and a second press toggles it off.
                if(Leveling) return "Wait for Swift to level out.";
                if(TippedOver && !Local.Sprung && !Local.Tumbling && !Waterborne)
                    return pad?$"{more}   Choose More, then Level the ship.":$"{FlightKey("R",Btn.List)}   Level Swift.";
                return null;
            }
            string LandingStep()
            {
                if(BrakeStep(true,out float drop) is string brake) return brake;
                if(LevelStep() is string level) return level;
                // With gear already down, stay on the final landing steps at any height.
                // Leave a second to react and stop above the 40 m gear warning.
                if(!GearDown && Fleet.Active==ShipType.Swift && Hovering && !InOrbit && !WaterSite &&
                    !Local.Sprung && !Local.Lifting && !Local.Tumbling)
                {
                    var v=PilotVelocity;
                    float down=MathF.Max(0,-v.y);
                    float stop=40+down+drop;
                    bool stopped=PilotSpeed<=HullDamage.GearLimit;
                    bool descending=!Holding && down>HullDamage.GearLimit &&
                        v.x*v.x+v.z*v.z<=HullDamage.GearLimit*HullDamage.GearLimit;
                    if(Local.Clearance>stop && (descending || stopped && Local.Clearance>65))
                    {
                        if(down>=8 && Hands.Climb>=0) return "Coast down over flat ground.";
                        if(down>=15)
                            return $"Release {FlightKey("C",Btn.L2)} to coast down.";
                        return $"Hold {FlightKey("C",Btn.L2)} to descend.";
                    }
                }
                if(!SoftSink && !Local.Sprung && (PilotSpeed>HullDamage.GearLimit || LandingHoldAvailable && !Holding))
                    return Holding?Braking():$"Tap {FlightKey("X",Btn.Circle)} to brake before landing.";
                if(!GearDown && !GearBlocked)
                    return $"{FlightKey("L",Btn.Up)}   Lower the landing gear.";
                if(LandingHoldAvailable)
                    return $"Hold {FlightKey("C",Btn.L2)} to land on flat ground.";
                return $"Tap {FlightKey("C",Btn.L2)} to descend over flat ground.";
            }
            QuestStep SurfaceFlight(string target,Vector2 course,bool returning=false,Matter gather=Matter.Air)
            {
                string text=SurfaceInstruction(target,course,returning,out var stage);
                return new QuestStep(text,gather:gather,stage:stage);
            }
            string SurfaceInstruction(string target,Vector2 course,bool returning,out QuestStage stage)
            {
                stage=QuestStage.None;
                if(SwiftUnloadHint is string unload) return unload;
                if(!EngineOn) return $"{FlightKey("I",Btn.Left)}   Start the engines.";
                if(Settled || Local.Lifting) return $"Hold {FlightKey("Space",Btn.R2)} to lift off.";
                float distance=course.magnitude;
                // Leave room for the power cable between Swift and the post.
                float stop=returning?HomeCable.Length/2:25;
                // Aim halfway in, but accept a stop anywhere in the Swift approach.
                // ReturnHome checks the actual socket distance after touchdown.
                bool nearHome=Fleet.Active==ShipType.Swift
                    ?distance<=HomeCable.Length || landingHome==site
                    :distance<HomeCable.Length-5;
                if(returning?nearHome:distance<nearOre) return LandingStep();
                if(BrakeStep(false,out _) is string brake) return brake;

                var velocity=PilotVelocity;
                float speed=MathF.Sqrt(velocity.x*velocity.x+velocity.z*velocity.z);
                // Finish the stop before asking for thrust again if we fall short.
                if(PilotSpeed>1 && Holding) return Braking();
                // Keep three seconds to arrest a descent. On a level pass, brake
                // at the mark's approach distance before climbing above the trees.
                bool climb=Local.Clearance<40+3*MathF.Max(0,-velocity.y);
                if(speed>1 && (!climb || velocity.y>=0))
                {
                    float scale=Mass.AccelerationScale;
                    float closing=(velocity.x*course.x+velocity.z*course.y)/distance;
                    // Keep the same countdown range after releasing thrust. Low passes,
                    // cruise and missed approaches still call for a direct stop.
                    bool countdown=!climb && !Cruising && closing>=.9f*speed;
                    float approach=ProximityFlight.LevelApproachDistance(speed,Altitude,scale,countdown || Hands.Go>0);
                    if(distance<=approach+stop)
                    {
                        string key=FlightKey("X",Btn.Circle);
                        // The full-thrust allowance is for releasing W. Once coasting,
                        // recalculate from live speed and leave half a second for the tap
                        // (including the quest's 0.2 s refresh), capped for fast arrivals.
                        float tap=ProximityFlight.LevelBrakeDistance(speed,Altitude,scale)+stop+MathF.Min(30,.5f*speed);
                        tap=MathF.Max(tap,returning?HomeCable.Length:nearOre);
                        if(!countdown || distance<=tap)
                        {
                            stage=QuestStage.BrakeNow;
                            return $"Tap {key} to brake near {target}.";
                        }
                        if(ReleaseThrust() is string letGo) return $"{letGo}. Get ready to brake with {key}.";
                        float seconds=MathF.Ceiling(10*(distance-tap)/closing)/10;
                        return $"Coast. Brake with {key} in {seconds:0.0} s.";
                    }
                }
                if(climb) return $"Hold {FlightKey("Space",Btn.R2)} to climb.";
                if(LevelStep() is string level) return level;
                string destination=returning?target:target+" mark";
                float bearing=Mathf.Atan2(course.x,course.y)*Mathf.Rad2Deg;
                float turn=Mathf.DeltaAngle(Attitude.x,bearing);
                if(Mathf.Abs(turn)>8)
                {
                    bool right=turn>0;
                    if(!pad && Settings.steer) return $"Move the mouse {(right?"right":"left")} to turn.";
                    string steer=pad?Sign(Ctx.Flight,Btn.RS):KeyMap.Cap(right?"RightArrow":"LeftArrow");
                    return $"{steer}   Turn {(right?"right":"left")} toward {destination}.";
                }
                // Let go well before the brake. At full thrust one second of reaction is
                // 200 m, after a coast it is 60. Home needs the closer stop for its cable.
                // Different limits with W held and released keep the line from flickering.
                bool push=Hands.Go>0;
                float miss=Mathf.Abs(velocity.x*course.y-velocity.z*course.x);
                if(speed>(push?35:20) && distance<=(returning?16:12)*speed &&
                    velocity.x*course.x+velocity.z*course.y>0 && miss<(push?20:40)*speed)
                    return ReleaseThrust() is string release?$"{release} to coast toward {destination}.":$"Coast toward {destination}.";
                return $"{FlightKey("W",Btn.LS)}   Fly toward {destination}.";
            }
            QuestStep FlightStep(Matter ore)
            {
                QuestStep Flight(string text,bool markHelm=false) => new(text,helm:markHelm,gather:ore);
                float distance=PulseDistance(ore,Latitude,SurfaceAngle,out var course);
                bool walk=false;
                bool guided=(Quest)quest is Quest.Graphite or Quest.Lamp or Quest.Copper or Quest.Canister or Quest.Oil or Quest.Linger or Quest.SuitWorkshop;
                if(guided && Map.Guidance(OceanWorld.World) is { Kind:PlaceKind.Ore } pin && pin.Name==Crafting.Plain(ore))
                {
                    course=Course(this,Latitude,SurfaceAngle,pin.Latitude,pin.Longitude);
                    distance=course.magnitude;
                    // Clear ground can be 130 m from the lamp's ore. Measure from Swift
                    // so a detour on foot keeps the same mark and walking directions.
                    walk=idQuest==Quest.Lamp && ore is (Matter.Quartz or Matter.Copper) && Settled && distance<=160;
                }
                if(Crew?.Visiting==true)
                {
                    // The captain's pulse isn't shared. Use the passenger's own marks on landing.
                    string target=Crafting.Plain(ore);
                    if(!ObserverShip.Landed || (!Outside && Crew.VisitingHatchLocked))
                        return Flight($"Wait for the captain to land near {target}.");
                    if(Outside) return Flight(Scan(ore));
                    if(distance<nearOre || NearbyPin(ore,OceanWorld.World,Latitude,SurfaceAngle,out _))
                        return SideDoor(ore);
                    string crew=pad?$"{Sign(Hands.Context,Btn.Down)}   More > Crew":KeyMap.Cap(KeyMap.Place.Everywhere,"F2");
                    return Flight($"Ask the captain to find {target}. To fly yourself, choose {crew} > Return to my ship.");
                }
                // Continue can restore the deposit without the live scan that found it.
                bool savedGraphite=quest==(int)Quest.Graphite && Settled && !Outside && float.IsPositiveInfinity(distance) &&
                    NearbyPin(ore,OceanWorld.World,Latitude,SurfaceAngle,out _);
                // Landed beside it, the next action is to get out, not to sit down again.
                if(walk && Outside) return Flight(Mine(ore));
                if(Settled && !Outside && (walk || distance<nearOre || savedGraphite))
                    return Seat==Station.Helm?LeaveHelm(ore):SideDoor(ore);
                if(Seat!=Station.Helm) return Flight(helm,markHelm:true);
                if(Local.Embedded) return Flight(SwiftUnloadHint ?? (!EngineOn?$"{FlightKey("I",Btn.Left)}   Start the engines.":$"Hold {FlightKey("Space",Btn.R2)} to pull free."));
                if(!avionics.OreMode) return Flight(pad?$"{more}   Choose More, then Scanner mode.":$"{mode}   Switch the scanner to Ore.");
                if(!float.IsPositiveInfinity(distance))
                    return guided && !InOrbit?SurfaceFlight("the "+Crafting.Plain(ore).ToLowerInvariant(),course,gather:ore):Flight(Land(ore));
                string name=Crafting.Plain(ore);
                return Flight(Map.FollowedName(OceanWorld.World)==name?$"Fly to {name}.":sweepStep);
            }
            string unfold=$"{(pad?Sign(Ctx.Kit,Btn.R2):click)}   Place the Building crate on clear ground.";
            int stock=Home.BuildStock(site);
            // The starting crate goes into the shelter before the Builder can spend it.
            if(!room && (Crew?.Active!=true || Crew.IsHost) && Count(Tool.Kit)>0) stock-=Items.KitKg;
            int furnaceSlot=CaseSlot(HomeKind.Furnace),postSlot=CaseSlot(HomeKind.PowerPost);
            bool postUp=Has(HomeKind.PowerPost);
            bool socket=site?.CableOutlet(out _)==true;
            bool shelter=socket && !postUp;
            bool needFurnace=!Has(HomeKind.Furnace) && furnaceSlot<0,needPost=!socket && postSlot<0;
            var post=HomeCost.Of(HomeKind.PowerPost);
            var furnace=HomeCost.Of(HomeKind.Furnace);
            QuestStep FitStep(HomeKind kind,int slot)
            {
                string name=HomeShape.Name(kind).ToLowerInvariant();
                string packKey=Foot("Tab",Btn.Up);
                if(slot<0)
                {
                    string article=kind==HomeKind.OilTank?"an":"a";
                    string instruction=Build.Recipe(kind).Why==HomeRefusal.Pack?"Make room in your pack.":$"Craft {article} {name} in your pack.";
                    return new($"{packKey}   {instruction}",kind,stage:QuestStage.Craft);
                }
                if(slot>=Inventory.BeltSize)
                {
                    string move=Pack.FreeBelt(Inventory.Tool.Fitting)<0?"Free a belt slot.":$"Move the {name} to your belt.";
                    return new($"{packKey}   {move}",kind,stage:QuestStage.Belt,slot:slot);
                }
                if(Pack.HeldFitting!=kind)
                {
                    string key=pad?BeltButton(slot):KeyMap.Cap($"Digit{slot+1}");
                    return new($"{key}   Equip {name} from belt slot {slot+1}.",kind,stage:QuestStage.Select,slot:slot);
                }
                return new(Set(kind),kind,stage:QuestStage.Place,slot:slot);
            }
            // Show all four actions in Details, but bind only the current one.
            (bool,QuestStep) FitRow(QuestStep current,QuestStage stage,string instruction,bool fitted=false) =>
                (fitted || current.Stage>stage,current.Stage==stage?current:instruction);

            // Bars in the furnace still need collecting before the pack or printer can spend them.
            HomeCost StillToMake(HomeCost lack)
            {
                if(lack.Kg==0 || tray==null && oven==null) return lack;
                int Output(Substance bar) => InTray(Stuff.Item(bar))+(oven?.Pending(bar)??0);
                return lack.Beyond(new HomeCost(0,steel:Output(Substance.Steel),glass:Output(Substance.Glass),
                    wire:Output(Substance.Wire),carbon:Output(Substance.Carbon)));
            }
            string Inputs(int blocks)
            {
                if(melting || InTray(Tool.Steel)>0) return "";
                int missing=Math.Max(0,steel.Batch-InTray(steel.Input)-Count(steel.Input));
                bool needGraphite=!graphite && Count(graphiteOre)==0;
                if(missing==0 && !needGraphite) return "";
                string ore=missing==0?"1 Graphite":$"{missing} Iron"+(needGraphite?" and 1 Graphite":"");
                if(blocks==0) return $"You still need {ore}.";
                return missing>0 && needGraphite?$"You still need {blocks} blocks, {ore}.":$"You still need {blocks} blocks and {ore}.";
            }
            int CraftStock(HomeKind kind) => room && !away?Build.Recipe(kind).Blocks:stock;
            string WorkshopShort()
            {
                var bill=(needFurnace?furnace:default)+(needPost && !powered?post:default);
                if(bill.Blocks==0) return Inputs(0);
                var lack=bill.Beyond(new HomeCost(CraftStock(HomeKind.Furnace))+Home.Bars(site));
                return QuestShortfall(lack,site,Inputs(lack.Blocks));
            }
            QuestStep Oven(string text,Tool ingredient=Tool.None) => new(text,HomeKind.Furnace,ingredient,ovenId:id);
            QuestStep Melt(string text) => new(text,HomeKind.Furnace,stage:QuestStage.Melt,ovenId:id);
            QuestStep Collect(string text) => new(text,HomeKind.Furnace,ovenId:id,output:true);
            QuestStep DigIron() => new(Pack.Function!=Tool.Mover || Cutter.Levels?SelectDig():
                Cutter.Mining is { Aimed:true, Ore:Matter.Iron }?Dig(Matter.Iron):"Dig one lump of Iron.",gather:Matter.Iron);
            string iron1="Put 1 Iron in the furnace for Steel.",graphite1="Put 1 Graphite in the furnace for Steel.",wait="Wait for the steel.";
            string takeCable=!shelter?$"{use}   Take the power cable at the power post.":
                ShelterCableInReach==site?$"{use}   Take the power cable.":
                "Step close and aim at the shelter socket beside the door.";
            string plugIn=site!=null && CableReadyToConnect==site?$"{use}   Connect the power cable.":
                "Step close and aim at the socket on Swift’s left, opposite the steps.";
            QuestStep Cable(string text) => new(text,HomeKind.PowerPost,stage:QuestStage.Connect);
            string takeSteel="Take the steel from the furnace.";
            // Away from Swift crafting opens the crate in the pack, and then there is none to select.
            QuestStep Crate()
            {
                if(Count(Tool.Kit)>0) return Equip(Tool.Kit);
                if(Home.Ledger.Stock(FreightPeer)>=Items.KitKg) return "Take a Building crate from Swift’s stores.";
                return Crew?.Active==true && !Crew.IsHost?"Ask the host to buy blocks at SITE.":"Land near SITE to buy blocks.";
            }
            QuestStep Building() => Pack.Function==Tool.Kit?unfold:Crate();
            QuestStep Charge() => !done && site?.Cable.Plugged==true && site.Cable.Lever==HomeLever.FromShip?
                new QuestStep("Check Swift’s power."):
                site?.Cable.Plugged==true && site.Cable.Lever==HomeLever.Off?
                    Cable($"Press {use} twice at the power post lever to charge your home."):
                    Cable($"{use}   {HomeBoard.ChargeHome} at the power post lever.");
            QuestStep? RecoverPort()
            {
                if(!home || !socket || site.Cable.Plugged || site.Cable.Carrier>=0 && Home.Carried!=site) return null;
                if(Hovering)
                {
                    if(Seat!=Station.Helm || InOrbit || Hull!=ShipType.Swift || Crew?.Visiting==true) return null;
                    if(Leveling && !SafeBraking) return "Let Swift level out.";
                    if(!Home.PortFacesSky) return null;
                }
                else if(!Home.HighPort(site)) return null;

                if(Home.Carried==site) return Cable(shelter?
                    "Ship socket too high. Stow the cable by the shelter door.":
                    "Ship socket too high. Stow the cable at the power post.");
                if(Outside) return new QuestStep("Ship socket too high. Return to the helm to level Swift.",door:true);
                if(Seat!=Station.Helm) return new QuestStep(helm,helm:true);
                if(SwiftUnloadHint is string unload) return unload;
                if(!EngineOn) return $"{FlightKey("I",Btn.Left)}   Start the engines.";
                if(!Hovering || Local.Lifting || Local.Tumbling || Local.Embedded)
                    return $"Hold {FlightKey("Space",Btn.R2)} to lift clear of the ground.";
                return pad?$"{more}   Choose More, then Level the ship.":$"{FlightKey("R",Btn.List)}   Level Swift.";
            }
            QuestStep ReturnHome(bool forHeat=false)
            {
                if(!room) return "Place the Building crate.";
                if(idQuest!=Quest.Furnace && tray!=null && !powered && RecoverPort() is QuestStep recover) return recover;
                // HOLD can keep flight active at zero clearance. Finish the landing
                // before judging the cable, even outside the usual approach radius.
                bool cable=idQuest==Quest.Power || !powered && (idQuest==Quest.Lamp || forHeat && tray!=null);
                if(home && cable && Seat==Station.Helm && !InOrbit && !WaterSite)
                {
                    if(Settled && !site.Cable.Plugged && site.CableOutlet(out var postOutlet) &&
                        Home.CableReach(site,FreightPeer,postOutlet,out _)==HomeRefusal.ShortCable && !Home.CableTarget(site,out _))
                    {
                        if(SwiftUnloadHint is string unload) return unload;
                        string move=EngineOn?$"Hold {FlightKey("Space",Btn.R2)} to lift off.":$"{FlightKey("I",Btn.Left)}   Start the engines.";
                        return $"The {HomeCable.Length} m cable can’t reach Swift. Park closer to the {(shelter?"shelter":"power post")}. {move}";
                    }
                    if(!Local.Lifting && (Local.Sprung || Local.Clearance<=1)) return LeaveShip();
                }
                if(!away && (Settled || Seat!=Station.Helm)) return LeaveShip();
                string name=Map.HomeLabel(site);
                if(Seat!=Station.Helm || InOrbit) return $"Fly back to {name}.";
                var course=FreightRoute.Offset(this,site.Anchor.East,site.Anchor.North);
                if(cable && site.CableOutlet(out var outlet))
                {
                    site.Plan(HomeField.Outlet(outlet),out double east,out double north);
                    course=FreightRoute.Offset(this,east,north);
                }
                return SurfaceFlight(name,course,returning:true);
            }
            QuestStep Connect()
            {
                if(RecoverPort() is QuestStep recover) return recover;
                if(idQuest==Quest.Room && home && !onSite && site.Cable.Carrier<0 && !site.Cable.Plugged) return ReturnHome();
                bool port=Home.CableTarget(site,out _);
                if(!port && !site.Cable.Plugged && (site.Cable.Carrier<0 || Home.Carried==site) && Home.PumpInReach(site))
                {
                    // CarryPrompt takes priority over the pump's unplug action.
                    if(Home.Carried is HomeSite carried)
                        return new(PumpCableStow(carried),HomeKind.PowerPost,stage:QuestStage.Stow);
                    return new("Unplug the power cable at the oil pump.",oil:OilTarget.Pump);
                }
                if(site.Cable.Carrier==FreightPeer && !port)
                {
                    string reel=shelter?"shelter socket beside the door":"power post";
                    return new($"Swift is too far. Aim at the {reel}. Tap {use} to stow the power cable.",
                        HomeKind.PowerPost,stage:QuestStage.Stow);
                }
                if(Home.Carried==site) return Cable(plugIn);
                if(site.Cable.Carrier>=0) return Cable($"Wait for {Crew?.Pilot(site.Cable.Carrier)?.Name??"your crewmate"} to connect the power cable.");
                if(!site.Cable.Plugged && !site.Cable.Lies && !port) return Cable(shelter?"Park Swift closer to the shelter.":"Park Swift closer to the power post.");
                if(site.Cable.Lies) return Cable(LooseCableInReach==site?$"{use}   Take the power cable.":
                    "Step close and aim at the loose end of the power cable.");
                if(!site.Cable.Plugged) return Cable(takeCable);
                return Charge();
            }
            QuestStep Heat()
            {
                if(room && !onSite) return ReturnHome(forHeat:true);
                if(!room) return Building();
                if(tray==null) return FitStep(HomeKind.Furnace,furnaceSlot);
                if(!powered)
                {
                    if(!socket) return FitStep(HomeKind.PowerPost,postSlot);
                    return Connect();
                }
                if(oven?.State.Starved==true) return Oven("The furnace needs more power.");
                var gather=HeatOre();
                if(gather==Matter.Iron) return DigIron();
                if(gather==Matter.Graphite) return FlightStep(gather);
                if(!melting && !iron) return Oven(iron1,steel.Input);
                if(!melting && !graphite) return Oven(graphite1,graphiteOre);
                return Melt(wait);
            }
            string PrintIt(Tool item) => item==Tool.Canister?"Print an oil canister aboard Swift.":$"Print the {Items.Of(item).Name} aboard Swift.";
            QuestStep Printer(Tool item) => new(Printing(item)?Goods.State.Finished?$"Take the {Items.Of(item).Name} from the printer.":"Wait for the printer.":
                PrintIt(item),HomeKind.Printer);

            QuestCost[][] CraftCost(HomeCost price,int available) => price.Blocks==0?Array.Empty<QuestCost[]>():
                new[] { new[] { new QuestCost(Tool.None,$"{price.Blocks} blocks",available) } };
            QuestCost[] MeltCost() => new QuestCost[] {
                new(ironOre,$"{steel.Batch} Iron",Count(ironOre)+InTray(ironOre)),
                new(graphiteOre,"1 Graphite",Count(graphiteOre)+InTray(graphiteOre)) };

            string back=room?$"Fly back to {Map.HomeLabel(site)}.":"Place the Building crate.";
            (bool,QuestStep) Arrival() => (onSite,onSite || done?back:ReturnHome());
            // Resolve stock before directing the pilot out of Swift or into the pack.
            (bool,QuestStep) Prepare(HomeKind kind,HomeCost price,int available,out string detail)
            {
                var lack=price.Kg==0?default:price.Beyond(new HomeCost(available)+Home.Bars(site));
                detail=StillNeeded(lack);
                if(room && lack.Blocks>0)
                {
                    QuestStep Supply(string text,bool pilot=true) =>
                        new(text,kind,stage:QuestStage.Supplies,helm:pilot && !Outside && Seat!=Station.Helm);
                    if(BlockSource(site,lack.Blocks) is string hint)
                        return (false,Supply(hint+"."));
                    if(Crew?.Active==true && !Crew.IsHost)
                        return (false,Supply("Ask the host to buy blocks at SITE.",false));
                    detail+=" At the helm, open the map and choose Ship, then Review purchase.";
                    return (false,Supply("Land near SITE to buy blocks."));
                }
                return Arrival();
            }
            bool Printed(Tool item) => Printing(item) && Goods.State.Finished;
            QuestStep LoadIron(bool ready) => done || ready || Count(ironOre)>0?
                Oven(iron1,ironOre):DigIron();
            QuestStep PrintStep(Tool item) => done || Printed(item)?PrintIt(item):Printer(item);
            QuestStep Materials(bool ready) => done || ready?"Collect the steel.":
                InTray(Tool.Steel)>0?Collect(takeSteel):Heat();
            // Only replace the live row. Its key, slot and world target must change together.
            // Copper by air has its own steps for carrying, hanging and tipping a box.
            QuestPlan Plan(bool complete,string name,string why,QuestCost[][] cost,string missing,string result,string next,
                params (bool ready,QuestStep step)[] rows)
            {
                if(!complete && HandsFull && (idQuest!=Quest.Copper || Home.Carried!=null))
                {
                    int first=0;
                    while(first<rows.Length-1 && rows[first].ready) first++;
                    rows[first]=(false,FreeHands(rows[first].step));
                }
                return new(complete,name,why,cost,missing,result,next,rows);
            }
            QuestStep FreeHands(QuestStep step)
            {
                if(step.Door || step.Stage==QuestStage.Stow ||
                    step.Stage==QuestStage.Melt && oven?.State.Running==true ||
                    step.Machine==HomeKind.Printer && Goods.State.Running &&
                    Printing(idQuest==Quest.Lamp?Tool.Lamp:idQuest==Quest.Copper?Tool.Box:Tool.Canister)) return step;
                if(Home.Carried is HomeSite tied)
                {
                    if(step.Stage==QuestStage.Connect && tied==site) return step;
                    string reel=tied.CableOutlet(out var from) && from.Kind==HomeKind.FieldDoor?"shelter socket":"power post";
                    return new($"{use}   Stow the power cable at the {reel}.",HomeKind.PowerPost,stage:QuestStage.Stow);
                }
                if(step.Stage==QuestStage.Connect && site!=null && (site.Cable.Carrier>=0 || site.Cable.Plugged)) return step;
                string item=Cells.Held!=null?"fuel cell":Freight.CarriedBy(FreightPeer).Kind switch
                {
                    FreightKind.Ore=>"ore box", FreightKind.Satellite=>"satellite", _=>"case"
                };
                string surface=Outside?"flat, dry ground":"a clear patch of floor";
                return new($"{use}   Set the {item} down on {surface}.",stage:QuestStage.Stow);
            }
            string questName=QuestBits.Name(idQuest);
            QuestStep? SecureLoad()
            {
                if(home || Crew?.Visiting==true) return null;
                for(int i=0;i<Manifest.Capacity;i++)
                {
                    if(Manifest[i] is not { Stage:FreightStage.Carried or FreightStage.Ground } job ||
                        !SupplyBox(job,site) || job.Filled==0) continue;
                    if(job.Stage==FreightStage.Carried)
                        return new QuestStep("Hang the ore box in Swift’s slings.",stage:QuestStage.HangBox,slot:job.Slot);
                    if(!BoxAtHome(job,site)) return Outside?
                        new QuestStep("Pick up the ore box.",stage:QuestStage.PickBox,slot:job.Slot):LeaveShip();
                }
                return null;
            }
            QuestStep GatherSupply()
            {
                if(wanted==Matter.Iron && Outside && (AtOre(wanted) || home))
                {
                    if(!Pack.Store.Owns(Tool.Mover) && Stores.Owns(Tool.Grip))
                        return new("Take the multi-tool from Swift’s hold.",door:true);
                    return DigIron();
                }
                return AtOre(wanted)?new QuestStep(Mine(wanted),gather:wanted):SecureLoad()??FlightStep(wanted);
            }
            QuestStep Stored(ushort source,string item)
            {
                var kind=site.Fittings[source].Kind;
                return new($"Take {item} from the {HomeShape.Name(kind).ToLowerInvariant()}.",kind,ovenId:source,output:true);
            }
            switch(idQuest)
            {
                case Quest.Linger:
                {
                    bool gathered=wanted==Matter.Air;
                    string why=$"Outside in orbit on full air, about {TimeOutside(Outfit.Field)} in a field suit or {TimeOutside(Outfit.Cabin)} in a cabin suit.";
                    QuestStep haul=!room?Building():away || !Outside && !Settled?SecureLoad()??ReturnHome():
                        Outside && Home.Into(site,transform.position).sqrMagnitude>120*120?
                        $"Walk back to {Map.HomeLabel(site)}.":"Bring the supplies home.";
                    return new(done,questName,why,Array.Empty<QuestCost[]>(),
                        gathered?"":$"Find {Crafting.Plain(wanted)} for the field suit",
                        "Supplies home. A workshop for suits is in Quests.","",
                        (gathered,gathered?"Gather ore for the printer and field suit.":GatherSupply()),
                        (false,gathered && !done?haul:"Bring the supplies home."));
                }
                case Quest.SuitWorkshop:
                {
                    const HomeKind large=HomeKind.Printer;
                    bool installed=Has(large);
                    int slot=CaseSlot(large);
                    bool taken=installed || slot>=0 || supply.HoldCase || supply.CaseSource!=0;
                    bool printing=Goods.Own.Recipe==LargePrinterRow;
                    int blocks=Home.Ledger.Stock(FreightPeer)+HomeLedger.Carried(Pack.Store);
                    var price=Print.Table[LargePrinterRow-1].Price;
                    var due=price.Beyond(HomeLedger.Bars(Pack.Store,Stores)+new HomeCost(blocks));
                    bool supplied=supply.Printer || due.Kg==0;
                    QuestStep Load(Matter ore)
                    {
                        var item=Stuff.Item(ore);
                        string name=Crafting.Plain(ore);
                        if(InTray(item)>0) return Melt("Wait for the furnace.");
                        if(Count(item)>0) return Oven($"Put 1 {name} in the furnace.",item);
                        if(Stores.Holds(item)>0) return new($"Take {name} from Swift’s hold.",door:Outside);
                        foreach(var pair in site.Lockers)
                            if(pair.Value.Holds(item)>0) return Stored(pair.Key,name);
                        for(int i=0;i<Manifest.Capacity;i++)
                        {
                            if(Manifest[i] is not Shipment job || !SupplyBox(job,site) ||
                                !Array.Exists(job.Lumps,l=>l.Item==item)) continue;
                            if(job.Stage==FreightStage.Slung) return job.Leaving?"Wait for the box to come down.":
                                new QuestStep("Let down the ore box.",stage:QuestStage.LowerBox,slot:job.Slot);
                            return job.Stage==FreightStage.Carried?Oven("Tip the ore box into the furnace."):
                                new QuestStep("Pick up the ore box.",stage:QuestStage.PickBox,slot:job.Slot);
                        }
                        return Melt("Wait for the furnace.");
                    }
                    QuestStep PreparePrinter()
                    {
                        if(wanted!=Matter.Air) return GatherSupply();
                        if(due.Blocks>0)
                        {
                            if(Crew is { Active:true, IsHost:false }) return $"Ask the host for {due.Blocks} more blocks.";
                            return FreightDepot.Attending(this)?new("Buy blocks in Map > Ship > Review purchase.",helm:true):
                                new($"Short {due.Blocks} blocks. Land within {CourierManifest.Reach} m of SITE.",helm:true);
                        }
                        if(!room) return Building();
                        if(away) return SecureLoad()??ReturnHome(forHeat:true);
                        var bar=due.Steel>0?Tool.Steel:due.Glass>0?Tool.Glass:Tool.Wire;
                        foreach(var pair in site.Lockers)
                            if(pair.Value.Holds(bar)>0) return onSite?Stored(pair.Key,Items.Of(bar).Name):ReturnHome();
                        if(tray==null || !powered || oven?.State.Starved==true) return Heat();
                        if(oven?.Full==true) return onSite?Collect("Make room in Bars out."):ReturnHome();
                        if(oven?.State.Recipe>0 && Stuff.Item(Furnace.Row(oven.State).Makes)==bar)
                            return onSite?Melt($"Wait for {Items.Of(bar).Name}."):ReturnHome();
                        var rock=bar==Tool.Glass?Matter.Quartz:bar==Tool.Wire?Matter.Copper:
                            supply.Iron>0?Matter.Iron:Matter.Meteorite;
                        if(bar==Tool.Steel && InTray(Stuff.Item(rock))>0 && oven!=null && oven.Lacks(tray,Smelt.Row(rock)-1)>=0)
                            rock=Matter.Graphite;
                        // Swift's hold is open aboard. Collect the input before leaving.
                        if(!onSite && (!Missing(rock) || Stores.Holds(Stuff.Item(rock))==0)) return ReturnHome();
                        return Load(rock);
                    }
                    QuestStep PrintLarge()
                    {
                        if(Goods.Guest) return "Return to your own Swift to print.";
                        if(printing && Goods.Own.Starved) return new("Give Swift’s printer power.",large);
                        if(printing && Goods.Own.Finished && Build.CaseSlot<0) return "Free a pack slot for the large printer.";
                        string text=printing?Goods.Own.Finished?"Take the large printer.":"Wait for the large printer.":
                            Goods.Own.Recipe!=0?"Finish the other print aboard Swift.":"Print the large printer aboard Swift.";
                        return new(text,large);
                    }
                    QuestStep PlaceLarge()
                    {
                        if(slot<0 && supply.HoldCase) return new("Take the large printer from Swift’s hold.",door:Outside);
                        if(!room) return Building();
                        if(!onSite) return ReturnHome();
                        if(slot<0 && supply.CaseSource!=0) return Stored(supply.CaseSource,"the large printer");
                        return FitStep(large,slot);
                    }
                    QuestStep PowerLarge()
                    {
                        if(!onSite) return ReturnHome(forHeat:true);
                        if(!socket && !powered) return FitStep(HomeKind.PowerPost,postSlot);
                        if(!powered) return Connect();
                        site.Find(large,out var machine);
                        return new("Check power at the large printer.",large,ovenId:machine.Id);
                    }
                    return new(done,questName,"Power a large printer to make a field suit.",Array.Empty<QuestCost[]>(),
                        wanted==Matter.Air?"":$"Find {Crafting.Plain(wanted)} for the large printer",
                        "The large printer has power.","",
                        (supplied,done || supplied?"Gather materials for the large printer.":PreparePrinter()),
                        (taken || printing && Goods.Own.Finished,done || taken || !supplied || printing && Goods.Own.Finished?
                            "Print the large printer aboard Swift.":PrintLarge()),
                        (taken,!done && !taken && printing && Goods.Own.Finished?PrintLarge():"Take the large printer."),
                        (installed,done || installed || !taken?"Place the large printer at home.":PlaceLarge()),
                        (false,done || !installed?"Power the large printer.":PowerLarge()));
                }
                case Quest.Orbit:
                {
                    bool above=AboveVesper, stable=CoastingPath;
                    bool seated=Seat==Station.Helm && Crew?.Visiting!=true;
                    bool aboard=Crew?.Visiting!=true && !Outside;
                    return new(done,questName,"Coast around Vesper without thrust.",Array.Empty<QuestCost[]>(),"",
                        "You’re coasting around Vesper.","",
                        (aboard,new QuestStep(Crew?.Visiting==true?"Return to your ship.":"Board your ship.",helm:true)),
                        (!DoorOpen || above,new QuestStep(SideHatchOpen?"Close the side door.":"Close the ramp.",door:SideHatchOpen)),
                        (seated,new QuestStep("Sit at the helm.",helm:true)),
                        (EngineOn || stable,"Start the engines."),
                        (above,OceanWorld.World!=0?"Fly back to Vesper.":"Climb above the air."),
                        (stable,Debris.Anchored?"Lift off the rock.":above && Path.NeedsOrbitBrake?"Brake and hold.":
                            above && EngineOn && SpeedCap<=Path.AirClearSpeed?"Raise the speed limit.":"Follow Flight along the horizon."),
                        (false,!EngineOn && stable?"Wait for the engines to stop.":"Switch off the engines."));
                }
                case Quest.Iron:
                    // A grip includes Dig. A loose hose in the pack works without a trip back.
                    Tool carried=Count(Tool.Grip)>0?Tool.Grip:Count(Tool.Mover)>0?Tool.Mover:Tool.None;
                    Tool fetch=carried!=Tool.None?Tool.None:Stores.Holds(Tool.Grip)>0?Tool.Grip:
                        Stores.Holds(Tool.Mover)>0?Tool.Mover:Tool.None;
                    QuestStep firstDig=fetch==Tool.None?FirstDig(carried):"Select Dig.";
                    bool unpack=!Outside && Inventory.OnFoot(this) && firstDig.Stage is QuestStage.Belt or QuestStage.Select;
                    QuestStep start=fetch!=Tool.None?FetchDigTool(fetch):unpack?firstDig:LeaveShip();
                    return Plan(done,questName,"Dig up your first ore.",new[] { new[] { new QuestCost(ironOre,"1 Iron",Count(ironOre)) } },"",
                        "You have Iron.","",
                        (Outside && fetch==Tool.None,start),
                        (Pack.Function==Tool.Mover && !Cutter.Levels,unpack?"Select Dig.":firstDig),
                        (Cutter.Mining is { Aimed:true, Ore:Matter.Iron },"Aim at the red bands under the Iron mark."),
                        (false,Dig(Matter.Iron)));
                case Quest.Room:
                    bool built=site?.Rooms.Count>0;
                    return Plan(done,questName,"Power your shelter for air and light.",
                        new[] { new[] { new QuestCost(Tool.Kit,"1 Building crate",Count(Tool.Kit)) } },Count(Tool.Kit)==0 && !built?"You still need 1 Building crate.":"",
                        "Your building is ready.","",
                        (built || Pack.Function==Tool.Kit,done || built?Equip(Tool.Kit):Crate()),(built,unfold),
                        (false,!done && built && socket?Connect():new QuestStep("Connect the shelter to Swift.")));
                case Quest.Furnace:
                    var ovenStep=done?default:FitStep(HomeKind.Furnace,furnaceSlot);
                    var ovenPrice=needFurnace && !done?furnace:default;
                    int ovenStock=ovenPrice.Blocks>0?CraftStock(HomeKind.Furnace):0;
                    var ovenPrep=Prepare(HomeKind.Furnace,ovenPrice,ovenStock,out var ovenDetail);
                    return Plan(done,questName,"Set up a furnace for making steel.",CraftCost(ovenPrice,ovenStock),
                        ovenDetail,"Your furnace is in place.","",
                        ovenPrep,
                        FitRow(ovenStep,QuestStage.Craft,"Craft a furnace in your pack."),
                        FitRow(ovenStep,QuestStage.Belt,"Move the furnace to your belt."),
                        FitRow(ovenStep,QuestStage.Select,"Select the furnace."),
                        FitRow(ovenStep,QuestStage.Place,Set(HomeKind.Furnace)));
                case Quest.Graphite:
                    bool atRock=AtOre(Matter.Graphite);
                    return Plan(done,questName,"You need it to make steel.",new[] { new[] { new QuestCost(graphiteOre,"1 Graphite",Count(graphiteOre)) } },"",
                        "You have Graphite.","",
                        (atRock,done || atRock?"Fly Swift to find Graphite.":FlightStep(Matter.Graphite)),
                        (false,!done && atRock?Mine(Matter.Graphite):"Dig up Graphite."));
                case Quest.Power:
                    bool plugged=site?.Cable.Plugged==true;
                    if(powered && (!plugged || site.Cable.Lever!=HomeLever.FromShip))
                        return Plan(done,questName,"Use home power.",Array.Empty<QuestCost[]>(),"",
                            "Your furnace has power.","",(false,tray==null?Heat():"Use home power."));
                    bool atFurnace=!done && onSite && tray!=null;
                    if(shelter) return Plan(done,questName,"Connect the shelter to Swift.",Array.Empty<QuestCost[]>(),"",
                        "Your furnace has power.","",
                        Arrival(),
                        (tray!=null,tray==null && home?FitStep(HomeKind.Furnace,furnaceSlot):"Place the furnace."),
                        (false,atFurnace?Heat():plugged?Charge():Cable("Connect the power cable to Swift.")));
                    var postStep=done || postUp?Cable(plugIn):FitStep(HomeKind.PowerPost,postSlot);
                    var postPrice=needPost && !done?post:default;
                    int postStock=postPrice.Blocks>0?CraftStock(HomeKind.PowerPost):0;
                    var postPrep=Prepare(HomeKind.PowerPost,postPrice,postStock,out var postDetail);
                    return Plan(done,questName,"Connect the power post to Swift.",CraftCost(postPrice,postStock),
                        postDetail,"Your furnace has power.","",
                        postPrep,
                        (tray!=null,tray==null && home?FitStep(HomeKind.Furnace,furnaceSlot):"Place the furnace."),
                        FitRow(postStep,QuestStage.Craft,"Craft a power post in your pack."),
                        FitRow(postStep,QuestStage.Belt,"Move the power post to your belt."),
                        FitRow(postStep,QuestStage.Select,"Select the power post."),
                        FitRow(postStep,QuestStage.Place,Set(HomeKind.PowerPost)),
                        (plugged,atFurnace && postUp && !plugged?Heat():Cable(plugIn)),
                        (false,Charge()));
                case Quest.Steel:
                    return Plan(done,questName,"Melt Iron and Graphite together.",new[] { MeltCost() },WorkshopShort(),
                        "Your first steel is ready.","",
                        (onSite && powered && tray!=null,done || onSite && powered && tray!=null?"Power the furnace.":Heat()),
                        (melting || iron,LoadIron(melting || iron)),
                        (melting || graphite,done || Count(graphiteOre)>0 || graphite || melting?Oven(graphite1,graphiteOre):FlightStep(Matter.Graphite)),
                        (false,Melt(wait)));
                case Quest.Canister:
                    return Plan(done,questName,"Print an oil canister aboard Swift.",
                        new[] { new[] { new QuestCost(Tool.Steel,$"{can.Steel} steel for a 20 L oil canister",bars.Steel) } },StillNeeded(StillToMake(canLack)),
                        "Your oil canister is ready.","",
                        (canLack.Kg==0,Materials(canLack.Kg==0)),
                        (false,PrintStep(Tool.Canister)));
                case Quest.Seat:
                    bool Paid(HomeKind kind) => done || Has(kind) || CaseSlot(kind)>=0;
                    var table=Build.Recipe(HomeKind.Table);
                    var chair=Build.Recipe(HomeKind.Chair);
                    var available=new HomeCost(table.Blocks,table.Steel);
                    var furniture=(Paid(HomeKind.Table)?default:table.Cost)+(Paid(HomeKind.Chair)?default:chair.Cost);
                    string seat=QuestShortfall(StillToMake(furniture.Beyond(available)),site);
                    var costs=new System.Collections.Generic.List<QuestCost[]>();
                    void Furniture(HomeRecipe recipe,string part)
                    {
                        if(Paid(recipe.Kind) || recipe.Cost.Kg==0) return;
                        costs.Add(new QuestCost[] {
                            new(Tool.None,$"{recipe.Cost.Blocks} blocks · {part}",recipe.Blocks),
                            new(Tool.Steel,$"{recipe.Cost.Steel} steel in pack",recipe.Steel) });
                    }
                    Furniture(table,"table");
                    Furniture(chair,"chair");
                    // A paid kit can go down even while the other still needs steel.
                    bool chairFirst=!Has(HomeKind.Table) && (Has(HomeKind.Chair) || Pack.HeldFitting==HomeKind.Chair ||
                        Paid(HomeKind.Chair) && !Paid(HomeKind.Table));
                    var first=chairFirst?chair:table;
                    var second=chairFirst?table:chair;
                    QuestStep Furnish(HomeRecipe recipe)
                    {
                        var kind=recipe.Kind;
                        if(done || Has(kind)) return new(Set(kind),kind);
                        int slot=CaseSlot(kind);
                        if(slot<0 && recipe.Why==HomeRefusal.Steel && (!Pack.Open || Pack.Oven!=null))
                            return Stores.Holds(Tool.Steel)>0?"Move steel from Swift to your pack.":Materials(false);
                        if(slot>=0 && away && room) return back;
                        return FitStep(kind,slot);
                    }
                    bool firstPlaced=Has(first.Kind);
                    var firstStep=Furnish(first);
                    var secondStep=Furnish(second);
                    // Keep the active step's target while both jobs share one instruction.
                    bool shared=!done && !firstPlaced && firstStep.Text==secondStep.Text;
                    return Plan(done,questName,"Place both in the same building.",costs.ToArray(),seat,
                        "Your table and chair are ready.","",
                        shared?new[] { (false,firstStep) }:new[] { (firstPlaced,firstStep),(false,secondStep) });
                case Quest.Vacuum:
                {
                    int recipe=Print.Row(Tool.FieldSuit);
                    int slot=Array.FindIndex(Pack.Store.Slots,s=>s.Item==Tool.FieldSuit);
                    bool worn=outfit==Outfit.Field;
                    bool packed=worn || slot>=0;
                    int holdSlot=Array.FindIndex(Stores.Slots,s=>s.Item==Tool.FieldSuit);
                    bool stored=!packed && holdSlot>=0;
                    if(stored) slot=Inventory.SlotCount+holdSlot;
                    bool have=packed || stored;

                    // Prefer a finished suit over a running print or an idle second printer.
                    ushort printer=0;
                    MakerState state=default;
                    int best=0;
                    if(site!=null)
                        foreach(var fit in site.Fittings.Values)
                        {
                            if(fit.Kind!=HomeKind.Printer) continue;
                            var job=Benches.State(site,fit.Id);
                            int score=job.Recipe==recipe?(job.Finished?5:job.Running?4:3):job.Recipe==0?2:1;
                            if(score<best || score==best && fit.Id!=Pack.Locker) continue;
                            best=score;
                            printer=fit.Id;
                            state=job;
                        }
                    bool making=state.Recipe==recipe;
                    bool ready=making && state.Finished;
                    ItemStore bin=null;
                    if(printer!=0) site.Lockers.TryGetValue(printer,out bin);
                    var ship=printer!=0?Home.Aboard(site):Stores;
                    QuestCost[] suitCosts=Array.ConvertAll(Print.Table[recipe-1].Cost,part=>
                    {
                        var item=Stuff.Item(part.what);
                        int stock=(bin?.Holds(item)??0)+(state.Waiting && making?0:Count(item)+(ship?.Holds(item)??0));
                        return new QuestCost(item,$"{part.count} {Items.Of(item).Name.ToLowerInvariant()}",stock);
                    });
                    int free=0;
                    for(int i=0;i<Pack.Store.Slots.Length;i++)
                        if(Pack.Store.Slots[i].Empty && Pack.Store.Takes(i,Tool.FieldSuit)) free++;
                    const string printSuit="Print a field suit at the large printer.";
                    string print=done || have || ready?printSuit:
                        printer==0?"Find a large printer at home.":
                        state.Starved || site.Power.Dark?"Power the large printer.":
                        making && state.Waiting?"Supply the bars on the furnace order.":
                        making && state.Running?"Wait for the field suit.":
                        !making && state.Recipe!=0?"Finish the other print first.":printSuit;
                    string take=done || have?"Take the field suit.":
                        !ready?"Take the suit with two free pack slots.":free<2?"Free two pack slots for the suit.":$"{use}   Take the field suit at the large printer.";
                    string wear=done || worn?"Put on the field suit.":
                        Seat==Station.Helm?$"{LeaveKey}   Leave the helm.":
                        stored && Outside?"Board Swift to put on the field suit.":
                        stored?$"{Foot("Tab",Btn.Up)}   Put on the field suit from Swift’s hold.":
                        Pack.Open?"Choose Put on for the field suit.":$"{Foot("Tab",Btn.Up)}   Put on the field suit from your pack.";
                    bool board=!done && worn && Outside;
                    string refill=board?"Board Swift in the field suit.":
                        !done && worn && OnSuit?"Restore cabin air on Swift.":
                        "Fill the field suit to 100% aboard Swift.";
                    string times=$"Field {TimeOutside(Outfit.Field)} / Cabin {TimeOutside(Outfit.Cabin)}";
                    return new(done,questName,"Stay outside longer in orbit.",
                        new[] { suitCosts[..2],suitCosts[2..] },"",$"Full tank. {times}.",
                        done?"Estimated time before tether recall in orbit.":$"Before tether recall in orbit, about {times}.",
                        (have || ready,new QuestStep(print,HomeKind.Printer,printerId:printer)),
                        (have,new QuestStep(take,HomeKind.Printer,printerId:printer)),
                        (worn,new QuestStep(wear,stage:QuestStage.Wear,slot:slot,door:stored && Outside)),
                        (false,new QuestStep(refill,door:board)));
                }
                case Quest.Lamp:
                    QuestStep LightStep()
                    {
                        if(need.Kg==0) return Printer(Tool.Lamp);
                        if(wanted is Matter.Quartz or Matter.Copper)
                            return AtOre(wanted)?new QuestStep(Mine(wanted),gather:wanted):FlightStep(wanted);
                        // The furnace is out of reach until the pilot is back.
                        if(room && !onSite)
                        {
                            if(!away || Seat==Station.Helm) return ReturnHome();
                            // A plugged cable means Swift never left home.
                            if(site.Cable.Plugged) return $"Walk back to {Map.HomeLabel(site)}.";
                            return new QuestStep(helm,helm:true);
                        }
                        string ready="";
                        void Ready(int lack,Tool bar)
                        {
                            if(lack>0 && InTray(bar)>0) ready+=(ready.Length>0?" and ":"")+Items.Of(bar).Name.ToLowerInvariant();
                        }
                        Ready(need.Steel,Tool.Steel);
                        Ready(need.Glass,Tool.Glass);
                        Ready(need.Wire,Tool.Wire);
                        if(ready.Length>0) return Collect($"Take the {ready} from the furnace.");
                        if(need.Steel>0 || !powered) return Heat();
                        var ore=glass?Matter.Quartz:Matter.Copper;
                        if(InFurnace(ore))
                        {
                            // With both ores loaded either may melt first. Name the one the furnace shows.
                            var bar=glass && !(wire && oven?.State.Recipe==Smelt.Row(Matter.Copper))?Tool.Glass:Tool.Wire;
                            return Melt($"Wait for the {Items.Of(bar).Name.ToLowerInvariant()}.");
                        }
                        int lumps=glass?1:CopperNeeded();
                        return Oven($"Put {lumps} {Ore.Of(ore).Name} in the furnace for {Items.Of(glass?Tool.Glass:Tool.Wire).Name}.",Stuff.Item(ore));
                    }
                    return Plan(done,questName,"Print the Hand lamp aboard Swift.",new[] { new[] { new QuestCost(Tool.Steel,$"{lamp.Steel} steel",bars.Steel),
                            new QuestCost(Tool.Glass,$"{lamp.Glass} glass",bars.Glass),new QuestCost(Tool.Wire,$"{lamp.Wire} wire",bars.Wire) } },StillNeeded(StillToMake(need)),
                        "You have a hand lamp.","",
                        (need.Kg==0,done || need.Kg==0?"Gather steel, glass and wire.":LightStep()),
                        (Printed(Tool.Lamp),PrintStep(Tool.Lamp)),
                        (false,new QuestStep("Take the Hand lamp.",HomeKind.Printer)));
                case Quest.Copper:
                {
                    var price=boxPrice;
                    var lack=boxLack;
                    QuestStep Supplies()
                    {
                        if(lack.Steel>0) return Materials(false);
                        if(InTray(Tool.Carbon)>0) return Collect("Take the carbon from the furnace.");
                        if(wanted==Matter.Graphite)
                            return AtOre(Matter.Graphite)?new QuestStep(Mine(Matter.Graphite),gather:Matter.Graphite):FlightStep(Matter.Graphite);
                        if(!home || !powered) return Heat();
                        if(InTray(ironOre)>0) return Oven("Take the Iron out to melt Graphite alone.");
                        if(InTray(graphiteOre)>0 || oven?.State.Recipe==Smelt.Row(Matter.Graphite)) return Oven("Wait for the carbon.");
                        return Oven("Put Graphite alone in the furnace.",graphiteOre);
                    }

                    bool atHome=home && Settled;
                    bool arrived=loaded && atHome;
                    QuestStep PickUp() => new($"{use}   Pick up the ore box.",stage:QuestStage.PickBox,slot:box.Slot);
                    QuestStep Hang()
                    {
                        if(!held) return PickUp();
                        if(!Outside) return SideDoor();
                        if(focus==Use.Freight && slinging==Slinging.Hang)
                            return new($"{use}   Hang the box in Swift’s slings.",stage:QuestStage.HangBox,slot:box.Slot);
                        if(Cargo.Slings is not { } slings || !slings.Nearby(eyes.transform.position))
                            return new("Carry the box to Swift’s slings opposite the door.",stage:QuestStage.HangBox,slot:box.Slot);
                        // Only HangBox shows the sling pin. Hide it through the open door.
                        if(!slings.OnLoadingSide(eyes.transform.position))
                            return "Walk around Swift to the slings opposite the door.";
                        return new("Aim low at Swift’s slings.",stage:QuestStage.HangBox,slot:box.Slot);
                    }
                    QuestStep Lower()
                    {
                        if(!Outside) return LeaveShip();
                        return box.Leaving?"Wait for the box to come down.":
                            new QuestStep("Let down the ore box.",stage:QuestStage.LowerBox,slot:box.Slot);
                    }
                    QuestStep Load()
                    {
                        if(blocked)
                        {
                            if(atHome) return Deliver();
                            if(!held && !hung) return new($"No room for Copper. {use}   Pick up the box to take home.",stage:QuestStage.PickBox,slot:box.Slot);
                            return Return();
                        }
                        if(packedCopper)
                        {
                            if(hung) return Lower();
                            if(held || Manifest.CarriedBy(FreightPeer)!=null) return $"{use}   Set down what you’re carrying.";
                            if(box.Stage==FreightStage.Ground && !Outside) return LeaveShip();
                            if(Build.Active) return "Stow the Builder to load the ore box.";
                            if(box.Stage is not (FreightStage.Ground or FreightStage.Secured)) return PickUp();
                            if(!box.ReachesOre(Pack.Store,copperItem))
                                return "Move Copper ahead of the other ore in your pack.";
                            return new($"Hold {use} on the box. Choose “Put your ore in”.",stage:QuestStage.PickBox,slot:box.Slot);
                        }
                        if(!atCut) return FlightStep(Matter.Copper);
                        if(hung) return Lower();
                        if(held) return new($"{use}   Set the box on dry ground within {OreFlight.Reach} m of Copper.",gather:Matter.Copper);
                        if(moveCloser)
                            return new($"Ore box too far from Copper. {use}   Pick it up.",stage:QuestStage.PickBox,slot:box.Slot);
                        return wanted==Matter.Copper?new QuestStep(Mine(wanted),gather:wanted):PickUp();
                    }
                    QuestStep Return()
                    {
                        if(!hung) return Hang();
                        if(Seat!=Station.Helm) return new(helm,helm:true);
                        return ReturnHome();
                    }
                    QuestStep Deliver()
                    {
                        if(hung) return Lower();
                        if(tray==null) return Heat();
                        for(int i=0;i<Furnace.Half;i++)
                        {
                            var slot=tray.Slots[i];
                            if(!slot.Empty)
                            {
                                if(slot.Count>=Stuff.Lumps) continue;
                                if(loaded?slot.Item!=copperItem:!Array.Exists(box.Lumps,s=>s.Item==slot.Item)) continue;
                            }
                            if(!held) return PickUp();
                            return Oven(blocked?$"{use}   Tip the other ore into the furnace to make room for Copper.":
                                $"{use}   Tip the ore box into the furnace.");
                        }
                        return Oven(held?$"Tray full. {use}   Set the box down.":"Tray full. Clear an input slot in the furnace.");
                    }
                    bool ready=loaded || hung || atCut || blocked || (packedCopper && printed);
                    QuestStep Guide(QuestStep step) => visiting?"Return to your own ship to use your ore box.":
                        box?.TippingPending==true?"Wait for the furnace to take the ore.":step;
                    return Plan(done,questName,"Fly Copper home in an ore box.",
                        new[] { new QuestCost[] { new(Tool.Steel,$"{price.Steel} steel",bars.Steel),new(Tool.Carbon,$"{price.Carbon} carbon",bars.Carbon) } },
                        StillNeeded(StillToMake(lack)),"You flew Copper home in an ore box.","",
                        (lack.Kg==0,lack.Kg==0?"Gather steel and carbon.":Guide(Supplies())),
                        (printed,done || printed?PrintIt(Tool.Box):Guide(Printer(Tool.Box))),
                        (ready,done || !printed || ready?"Hang the box under Swift.":Guide(Hang())),
                        (loaded,done || !ready || loaded?"Dig Copper into the box.":Guide(Load())),
                        (arrived,done || !loaded || arrived?"Fly the box home.":Guide(Return())),
                        (false,done || !arrived?"Tip the box into the furnace.":Guide(Deliver())));
                }
                case Quest.Oil:
                    var tankStep=fitted || done?default:FitStep(HomeKind.OilTank,tankSlot);
                    var bill=(paid?default:tank)+(printCan?can:default);
                    // The printer can use ship stores. The tank needs its steel in the pack.
                    int usable=Math.Min(steelBars,quote.Steel+(printCan?can.Steel:0));
                    var supplies=new HomeCost(quote.Blocks,usable);
                    string fill=$"Hold {(pad?Sign(Ctx.Foot,Btn.R2):click)} on the middle of a black seep.";
                    string pour=$"{(pad?Sign(Ctx.Foot,Btn.Square):use)}   Pour the oil in at the red inlet.";
                    bool inHand=Pack.Held==Tool.Canister && Pack.CanisterSlot>=0 && Pack.Store.Slots[Pack.CanisterSlot].Charge>0;
                    QuestStep Seep()
                    {
                        if(done || full || Count(Tool.Canister)==0) return fill;
                        if(Strata.Regional(OceanWorld.World))
                        {
                            var vent=Drill.Seep(OceanWorld.World,Latitude*OceanWorld.Radius+weather.GroundObserver.x,
                                SurfaceAngle*OceanWorld.Radius+weather.GroundObserver.y);
                            if(vent.z<=0 && Map.FollowedName(OceanWorld.World)!="Oil")
                            {
                                if(Seat!=Station.Helm) return new QuestStep(helm,helm:true);
                                if(avionics.OreMode) return sweepStep;
                                return pad?$"{more}   Choose More, then Scanner mode.":$"{mode}   Switch the scanner to Ore.";
                            }
                            if(vent.z<=0 || vent.x*vent.x+vent.y*vent.y>=64)
                                return new QuestStep("Go to the black seep.",oil:OilTarget.Seep);
                        }
                        return new QuestStep(Pack.Held==Tool.Canister?fill:Equip(Tool.Canister),oil:OilTarget.Seep);
                    }
                    var tankCost=new[] { new QuestCost(Tool.None,$"{tank.Blocks} blocks",quote.Blocks),new QuestCost(Tool.Steel,$"{tank.Steel} steel in pack",quote.Steel) };
                    var canCost=new[] { new QuestCost(Tool.Steel,$"{can.Steel} steel · oil canister",steelBars) };
                    var oilCosts=paid || tank.Kg==0?(printCan?new[] { canCost }:Array.Empty<QuestCost[]>()):
                        printCan?new[] { tankCost,canCost }:new[] { tankCost };
                    return Plan(done,questName,"Store oil in a tank.",oilCosts,done?"":QuestShortfall(StillToMake(bill.Beyond(supplies)),site),
                        "The oil is in your tank.","",
                        (Count(Tool.Canister)>0,done || Count(Tool.Canister)>0?"Carry an oil canister.":
                            canSteel?Materials(false):
                            printCan || Printing(Tool.Canister)?Printer(Tool.Canister):"Take the oil canister from Swift’s stores."),
                        (full,Seep()),
                        fetchSteel?(false,new QuestStep("Move steel from Swift to your pack.")):
                        tankSteel?(false,Materials(false)):FitRow(tankStep,QuestStage.Craft,"Craft an oil tank in your pack.",fitted),
                        FitRow(tankStep,QuestStage.Belt,"Move the oil tank to your belt.",fitted),
                        FitRow(tankStep,QuestStage.Select,"Select the oil tank.",fitted),
                        !fitted && away && room?(false,new QuestStep(back)):FitRow(tankStep,QuestStage.Place,Set(HomeKind.OilTank),fitted),
                        (false,done || !fitted?pour:away && room?back:new QuestStep(inHand?pour:Equip(Tool.Canister,withOil:true),oil:OilTarget.Inlet)));
                default: throw new ArgumentOutOfRangeException(nameof(quest));
            }
        }
    }
}

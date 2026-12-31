using System;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // The display can match the active control without parsing translated instructions.
    internal readonly struct QuestStep
    {
        internal readonly string Text;
        internal readonly HomeKind Machine;
        internal readonly Tool Ingredient;
        internal QuestStep(string text,HomeKind machine=HomeKind.None,Tool ingredient=Tool.None) =>
            (Text,Machine,Ingredient)=(text,machine,ingredient);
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
        internal readonly Tool Ingredient;
        internal readonly HomeKind Machine;

        internal QuestPlan(string name,string why,QuestCost[][] cost,string missing,QuestStep current,string result,string next,params string[] steps)
        {
            (Name,Why,Missing,Result,Next,Steps)=(name,why,missing,result,next,steps);
            // A plan can mention the helm and the ground at once. The bindings are already resolved.
            Current=KeyMap.Told+current.Text;
            Cost=cost;
            Machine=current.Machine;
            Ingredient=current.Ingredient;
            for(int i=0;i<steps.Length;i++) steps[i]=KeyMap.Told+steps[i];
        }
    }

    public sealed partial class Expedition
    {
        // Pilot's zero-based quest order. Reading a preview never changes progress or a machine.
        internal QuestPlan QuestText(int quest,HomeSite site=null)
        {
            site??=Pack.LockerSite??Home.Carried??Home.NearestOwn(120);
            // Out at the seam, price the post and count ore at the workshop we left.
            bool away=site==null && (quest==(int)Quest.Power || quest==(int)Quest.Steel || quest==(int)Quest.Lamp || quest==(int)Quest.Oil);
            if(away) site=Workshop(OceanWorld.World);
            bool Has(HomeKind part) => site?.Has(part)==true;
            bool room=site?.Standing==true;
            bool pad=Hands.OnPad;
            string Sign(Ctx context,Btn button) => Heliopause.Hands.Sign(Settings.Physical(context,button)).ToString();
            string Foot(string key,Btn button) => pad?Sign(Ctx.Foot,button):KeyMap.Now(KeyMap.Place.Foot,key);
            string use=Foot("E",Btn.Square),tools=pad?Sign(Ctx.Foot,Btn.Down):Heliopause.Hands.ToolsKey;
            string parts=pad?Sign(Ctx.Build,Btn.L1):KeyMap.Now(KeyMap.Place.Foot,"Q");
            string place=pad?Sign(Ctx.Build,Btn.R2):"Click";
            string dig=pad?Sign(Ctx.Earth,Btn.R2):"left click";
            string mode=pad?Sign(Ctx.Flight,Btn.Down)+" More > Scanner mode":KeyMap.Now(KeyMap.Place.Helm,"N");
            string pulse=pad?Sign(Ctx.Flight,Btn.Down)+" More > Scan pulse":KeyMap.Now(KeyMap.Place.Helm,"Tab");
            string Equip(Tool tool)
            {
                int slot=BeltTool(tool);
                string key=slot<0?Foot("Tab",Btn.Up)+" Pack":pad?Sign(Ctx.Foot,Btn.R1):(slot+1).ToString();
                return $"{key}   Equip the {Items.Of(tool).Name}.";
            }
            string Choose(HomeKind part)
            {
                HomeWheel.Find(part,out int page,out _);
                return $"Hold {parts} for {HomeWheel.Pages[page].name} > {HomeWheel.Name(part)}.";
            }
            QuestStep BuildStep(HomeKind part)
            {
                if(Pack.Function!=Tool.Builder) return new(Equip(Tool.Builder),part);
                if(Build.Choosing || Build.Kind!=part) return new(Choose(part),part);
                return new(part switch
                {
                    HomeKind.Furnace=>$"{place}   Fit the furnace on a finished floor.",
                    HomeKind.PowerPost=>$"{place}   Fit the post within {HomeCable.Length:0} m of Swift’s socket.",
                    _=>$"{place}   Fit the {HomeWheel.Name(part).ToLowerInvariant()}."
                },part);
            }
            string scan=$"Hold {tools}, point right for Scan and release.";
            string aimButton=pad?Sign(Ctx.Foot,Btn.L2):"the right mouse button";
            string aim=Settings.zoomToggle?$"Press {aimButton} once":$"Hold {aimButton}";
            string cut=$"Hold {tools}, point up for Dig and release.";
            string Mine(Matter ore) => Pack.Function==Tool.Mover?$"Hold {dig} on {Ore.Of(ore).Name}.":
                !Pack.ScannerEquipped?scan:Pack.Scanner.Name==Ore.Of(ore).Name?cut:
                Pack.Scanner.Aiming?"Keep your aim steady on bare rock.":$"{aim} and aim steadily at bare rock.";
            string FlightStep() => Seat!=Station.Helm?"Take the helm of Swift.":
                !avionics.OreMode?$"{mode}   Switch to Ore.":
                avionics.Minerals.Count>0?$"Fly closer and pulse again with {pulse}.":$"{pulse}   Pulse in Ore.";
            string survey=$"At Swift’s helm select Ore with {mode}. Pulse with {pulse}.";
            string search="Fly closer to an unknown mark and pulse again. Try another if needed.";
            int Count(Tool item) => Pack.Store.Holds(item);
            string Need(HomeCost bill) => bill.Kg==0?"":"Short "+bill.Words+".";
            int stock=Home.BuildStock(site);
            // The starting crate goes into the shelter before the Builder can spend it.
            if(!room && (Crew?.Active!=true || Crew.IsHost) && Count(Tool.Kit)>0) stock-=Items.KitKg;
            string Short(HomeCost cost)
            {
                var lack=cost.Beyond(new HomeCost(stock)+Home.Bars(site));
                string text=Need(lack);
                if(lack.Blocks==0) return text;
                int far=Build.ShipStockDistant(site)?Home.Ledger.Stock(FreightPeer):0;
                if(far>0) text+=$" {far} aboard. Park within {HomeLedger.Hose} m.";
                if(lack.Blocks>far)
                {
                    string buyer=Crew?.Active==true?"Host buys":"Buy";
                    text+=$" Land on dry ground within {CourierManifest.Reach} m of SITE. {buyer} {CourierManifest.StockKg} blocks for {CourierManifest.StockPrice} cr. Helm > Map > Ship > Review purchase > Confirm purchase.";
                }
                return text;
            }

            var post=HomeCost.Of(HomeKind.PowerPost);
            var furnace=HomeCost.Of(HomeKind.Furnace);
            bool powered=room && !HomeField.Cold(site);
            bool reserve=!Has(HomeKind.PowerPost) && !powered;
            string reach=$"{HomeCable.Length:0} m";
            int steelRow=Smelt.Row(Matter.Iron)-1;
            var steel=Smelt.Table[steelRow];
            var carbon=Array.Find(steel.With,p=>p.Ore==Matter.Graphite);
            string ratio=$"1 graphite lump covers {1/carbon.Share:0.##} iron lumps.";
            string fuel=$"{steel.Batch} iron + {carbon.Share:0.##} graphite per melt. {steel.KWh:0.##} kWh.";
            ItemStore tray=null;
            Furnace oven=null;
            if(site!=null && site.Find(HomeKind.Furnace,out var fit))
            {
                ushort id=Pack.Oven!=null && Pack.LockerSite==site?Pack.Locker:fit.Id;
                if(AtFurnace(out var view,out var aimed) && view.Site==site) id=aimed.Id;
                site.Lockers.TryGetValue(id,out tray);
                site.Furnaces.TryGetValue(id,out oven);
            }
            int InTray(Tool item) => tray?.Holds(item)??0;
            bool melting=oven?.State.Recipe==steelRow+1;
            bool iron=InTray(steel.Input)>=steel.Batch;
            bool graphite=InTray(Stuff.Item(carbon.Ore))>0 || oven!=null && tray!=null && oven.Lacks(tray,steelRow)<0;
            string Inputs()
            {
                if(melting || InTray(Tool.Steel)>0) return "";
                int missing=Math.Max(0,steel.Batch-InTray(steel.Input)-Count(steel.Input));
                string need=missing>0?$"Short {missing} iron. ":"";
                if(!graphite && Count(Stuff.Item(carbon.Ore))==0) need+="Short 1 graphite. ";
                return need.TrimEnd();
            }
            string WorkshopShort()
            {
                var bill=(Has(HomeKind.Furnace)?default:furnace)+(reserve?post:default);
                return (Short(bill)+" "+Inputs()).Trim();
            }
            QuestStep Oven(string text,Tool ingredient=Tool.None) => new(text,HomeKind.Furnace,ingredient);
            QuestStep Heat()
            {
                if(away && room) return $"Follow {Map.HomeLabel(site)} back to the workshop.";
                if(!room) return "Unfold the building crate.";
                if(tray==null) return BuildStep(HomeKind.Furnace);
                if(!powered)
                {
                    if(reserve) return BuildStep(HomeKind.PowerPost);
                    if(site.Cable.Carrier==FreightPeer && !Home.Port(site,FreightPeer,out _)) return $"Stow the cable. Park Swift within {reach} of the post.";
                    if(Home.Carried==site) return new($"{use}   Plug in beside Swift’s steps.",HomeKind.PowerPost);
                    if(site.Cable.Carrier>=0) return "A crewmate has the plug.";
                    if(!site.Cable.Plugged && !Home.Port(site,FreightPeer,out _)) return $"Park Swift’s socket within {reach} of the post.";
                    if(!site.Cable.Plugged) return new(site.Cable.Lies?$"{use}   Pick up the loose plug.":$"{use}   Take the plug at the post.",HomeKind.PowerPost);
                    return new("Set the post to charge home from Swift.",HomeKind.PowerPost);
                }
                if(oven?.State.Starved==true) return Oven("Check the furnace power supply.");
                if(!melting && !iron) return Count(steel.Input)>0?Oven("Load iron into the upper rows.",steel.Input):"Dig Banded iron from bare rock.";
                if(!melting && !graphite) return Count(Stuff.Item(carbon.Ore))>0?Oven("Load graphite into the furnace.",Stuff.Item(carbon.Ore)):"Find graphite with Ore at the helm.";
                return Oven("Watch for steel in Bars out.");
            }
            string load="Load iron first, then graphite in the upper rows.";
            string supply=$"Use home power or park Swift within {reach} of a power post.";
            var lamp=Print.Table[Print.Row(Tool.Lamp)-1].Price;
            var can=Print.Table[Print.Row(Tool.Canister)-1].Price;
            var table=HomeCost.Of(HomeKind.Table);
            var chair=HomeCost.Of(HomeKind.Chair);
            var bars=HomeLedger.Bars(Pack.Store,Goods.Guest?null:Stores);
            bool Printing(Tool item) => Goods.State.Recipe==Print.Row(item);
            QuestStep Printer(Tool item) => new(Printing(item)?Goods.State.Finished?$"Take the {Items.Of(item).Name}.":"Keep Swift’s printer powered.":
                $"Print the {Items.Of(item).Name} aboard Swift.",HomeKind.Printer);

            var ironOre=steel.Input;
            var graphiteOre=Stuff.Item(carbon.Ore);
            QuestCost Blocks(HomeCost price,string part) => new(Tool.None,$"{price.Blocks} blocks · {part}",stock);
            QuestCost[] MeltCost() => new QuestCost[] {
                new(ironOre,$"{steel.Batch} iron",Count(ironOre)+InTray(ironOre)),
                new(graphiteOre,$"{carbon.Share:0.##} graphite",Count(graphiteOre)+InTray(graphiteOre)) };
            QuestCost[] Furniture(HomeCost price,string part) => new QuestCost[] {
                Blocks(price,part), new(Tool.Steel,$"{price.Steel} steel",Home.Bars(site).Steel) };

            switch(quest)
            {
                case 0:
                    return new("First iron","Gather metal for a workshop.",new[] { new[] { new QuestCost(ironOre,$"1 Banded iron lump ({Stuff.LumpKg} kg)",Count(ironOre)) } },Count(steel.Input)>0?"":"Short 1 iron.",
                        Seat==Station.Berth?$"{use}   Leave the bunk.":!Outside?SideHatchOpen?"Walk out through the side hatch.":$"{use}   Open Swift’s side hatch.":
                        Pack.Function is Tool.Mover or Tool.Detector?Mine(Matter.Iron):"Follow the rust uphill. "+scan,
                        "Banded iron in your pack.","Where will you work?",
                        Seat==Station.Berth?$"{use}   Leave the bunk. Open Swift’s side hatch and walk out.":
                        SideHatchOpen?"Walk out through the side hatch.":$"{use}   Open Swift’s side hatch and walk out.",
                        "Follow rust uphill to bare rock. "+scan,
                        $"{aim} and aim steadily. Look for Banded iron.",
                        cut,
                        $"Hold {dig} with the soil hose until you hear the knock.");
                case 1:
                    return new("A room of your own","Leave a lit doorway to come back to.",
                        new[] { new[] { new QuestCost(Tool.Kit,"1 building crate",Count(Tool.Kit)) } },Count(Tool.Kit)==0 && !room?"Short 1 building crate.":"",
                        Pack.Function==Tool.Kit?"Stand by Swift and unfold on clear ground.":Equip(Tool.Kit),
                        "Your shelter has a door and a lamp.","Fit a furnace inside.",
                        $"Stand on Swift’s side of the site. The door faces you. Keep all {PoorStock} starting blocks.",
                        Equip(Tool.Kit)+" Leave the Builder on your belt.",
                        $"{(pad?Sign(Ctx.Kit,Btn.R2):"Click")}   Unfold on clear ground. Leave the door clear.");
                case 2:
                    int left=stock-furnace.Blocks;
                    string balance=$"Building stock is counted in blocks. {stock} in reach.";
                    if(!Has(HomeKind.Furnace) && left>=0) balance+=$" {left} left after fitting.";
                    if(reserve) balance+=$" Keep {post.Blocks} for the post.";
                    if(reserve && !Has(HomeKind.Furnace) && left>=post.Blocks) balance+=$" {left-post.Blocks} left after both.";
                    return new("A furnace at home","Turn ore into bars.",
                        reserve?new[] { new[] { Blocks(furnace,"furnace") }, new[] { Blocks(post,"power post") } }:new[] { new[] { Blocks(furnace,"furnace") } },
                        Has(HomeKind.Furnace)?"":Short(furnace),
                        !room?"Unfold the building crate.":BuildStep(HomeKind.Furnace),
                        "Furnace fitted.","Load iron before flying for graphite.",
                        balance,Equip(Tool.Builder)+" "+Choose(HomeKind.Furnace),
                        $"Release and place on a finished floor clear of the door. {place} to fit.",
                        "Load iron above. Fly for graphite using Ore at Swift’s helm.",supply+" Set the post to charge home.",fuel);
                case 3:
                    return new("Find graphite",ratio,new[] { new[] { new QuestCost(graphiteOre,"1 Graphite schist lump",Count(graphiteOre)) } },Count(Stuff.Item(carbon.Ore))>0?"":"Short 1 graphite.",
                        Outside && !room?Mine(Matter.Graphite):FlightStep(),
                        "Graphite collected.","Follow Home back to the workshop.",
                        survey,search,"Land by Graphite schist. "+scan,cut+$" Hold {dig} on the rock.");
                case 4:
                    return new("Power the furnace",$"Make the furnace window glow. {steel.KWh:0.##} kWh per melt.",
                        new[] { new[] { Blocks(post,"power post or use home power") }, MeltCost() },WorkshopShort(),
                        Heat(),"Power is reaching the furnace.","Run a batch of steel.",
                        Has(HomeKind.Furnace)?supply:$"Fit a furnace on a finished floor ({furnace.Words}). "+supply,Equip(Tool.Builder)+" "+Choose(HomeKind.PowerPost),
                        $"Fit beside Swift, clear of the steps. {use}   Take the plug at the post.",
                        $"{use}   Connect beside the steps. Set the post to charge home from ship.","Dig iron and find graphite with Ore at the helm. "+load);
                case 5:
                    string setup=Has(HomeKind.Furnace)?supply:$"Fit a furnace ({furnace.Words}). "+supply;
                    if(reserve) setup+=$" A post costs {post.Words}.";
                    return new("First steel", $"Metal for furniture or a canister. {steel.KWh:0.##} kWh per melt.",new[] { MeltCost() },WorkshopShort(),
                        !away && InTray(Tool.Steel)>0?Oven("Take steel from Bars out."):Heat(),
                        "Steel in Bars out.",$"Take {can.Steel} steel for the next trip.",
                        setup,"Dig Banded iron. Find Graphite schist with Ore at the helm.",
                        load+" "+ratio,"Grade changes the yield. Take steel from the lower rows marked Bars out.");
                case 6:
                    var furniture=(Has(HomeKind.Table)?default:table)+(Has(HomeKind.Chair)?default:chair);
                    string seat=Short(furniture),oil=Printing(Tool.Canister)?"":Need(can.Beyond(bars));
                    return new("Seat or oil canister","Fit a table and chair or print a canister.",
                        new[] { Furniture(table,"table"), Furniture(chair,"chair"),
                            new[] { new QuestCost(Tool.Steel,$"{can.Steel} steel for a 20 L oil canister",bars.Steel) } },
                        ((seat.Length>0?"Furniture • "+seat:"")+(oil.Length>0?"  Canister • "+oil:"")).Trim(),
                        Printing(Tool.Canister)?Printer(Tool.Canister):Pack.Function==Tool.Builder?BuildStep(Has(HomeKind.Table)?HomeKind.Chair:HomeKind.Table):
                        InTray(Tool.Steel)>0?Oven("Take steel from Bars out."):oil.Length==0 && (!Outside || seat.Length>0)?Printer(Tool.Canister):seat.Length==0?Equip(Tool.Builder):Heat(),
                        "You can sit or carry oil.",$"Make another {lamp.Steel} steel for light.",
                        "Melt iron with graphite in a powered furnace. Take steel from Bars out.",Equip(Tool.Builder)+" "+Choose(HomeKind.Table),
                        "Place the table and chair together on the floor.",
                        "Or power Swift’s printer. Print the Oil canister and choose Take. You can fill it at a black seep.");
                case 7:
                    var need=Printing(Tool.Lamp)?default:lamp.Beyond(bars);
                    QuestStep LightStep()
                    {
                        if(need.Kg==0) return Printer(Tool.Lamp);
                        bool InFurnace(Matter rock) => InTray(Stuff.Item(rock))>0 || oven?.State.Recipe==Smelt.Row(rock);
                        bool Missing(Matter rock) => Count(Stuff.Item(rock))==0 && !InFurnace(rock);
                        QuestStep Gather(Matter rock)
                        {
                            string name=Ore.Of(rock).Name;
                            if(Seat==Station.Helm)
                            {
                                var sweep=avionics.Minerals;
                                if(avionics.OreMode && sweep.Active && sweep.Origin.World==OceanWorld.World)
                                    for(int i=0;i<sweep.Count;i++)
                                        if(sweep[i].Name==name) return $"Land by {name}. Scan and dig.";
                                return $"Find {name}. "+FlightStep();
                            }
                            return Pack.ScannerEquipped && Pack.Scanner.Name==name?Mine(rock):$"Find {name} with Ore.";
                        }

                        // Finish the mining trip before sending the pilot back for either melt.
                        bool glass=need.Glass>InTray(Tool.Glass);
                        bool wire=need.Wire>InTray(Tool.Wire);
                        if(need.Steel==0)
                        {
                            if(glass && Missing(Matter.Quartz)) return Gather(Matter.Quartz);
                            if(wire && Missing(Matter.Copper)) return Gather(Matter.Copper);
                        }
                        if(need.Steel>0 && InTray(Tool.Steel)>0 || need.Glass>0 && InTray(Tool.Glass)>0 || need.Wire>0 && InTray(Tool.Wire)>0)
                            return Oven("Take the bars from Bars out.");
                        if(need.Steel>0) return Heat();
                        var ore=glass?Matter.Quartz:Matter.Copper;
                        if(InFurnace(ore)) return powered?Oven("Watch Bars out."):Heat();
                        return Oven($"Load {Ore.Of(ore).Name} into the furnace.",Stuff.Item(ore));
                    }
                    string Melt(Matter ore)
                    {
                        var row=Smelt.Table[Smelt.Row(ore)-1];
                        return $"{Ore.Of(ore).Name} gives {Items.Of(Stuff.Item(row.Makes)).Name} ({row.KWh:0.##} kWh per melt).";
                    }
                    return new("A light to carry","See into your next cut.",new[] { new[] { new QuestCost(Tool.Steel,$"{lamp.Steel} steel",bars.Steel),
                            new QuestCost(Tool.Glass,$"{lamp.Glass} glass",bars.Glass),new QuestCost(Tool.Wire,$"{lamp.Wire} wire",bars.Wire) } },Need(need),
                        LightStep(),
                        "Hand lamp ready.","Next: Oil at home (optional).",
                        $"Set aside another {lamp.Steel} steel from iron and graphite.",survey,
                        "Land, scan and dig both rocks. Melt separately in the powered furnace.",
                        Melt(Matter.Quartz),Melt(Matter.Copper),
                        "Take the bars from Bars out. Print the Hand lamp aboard powered Swift and choose Take.");
                case 8:
                    var tank=HomeCost.Of(HomeKind.OilTank);
                    bool fitted=Has(HomeKind.OilTank);
                    bool printCan=Count(Tool.Canister)==0 && Stores.Holds(Tool.Canister)==0 && !Printing(Tool.Canister);
                    var bill=(fitted?default:tank)+(printCan?can:default);
                    var available=Home.Bars(site);
                    var shortfall=bill.Beyond(new HomeCost(stock)+available);
                    string missing=Need(shortfall);
                    bool buy=shortfall.Blocks>0;
                    if(buy && Build.ShipStockDistant(site) && Home.Ledger.Stock(FreightPeer)>=shortfall.Blocks)
                    {
                        missing+=$" Park Swift within {HomeLedger.Hose} m.";
                        buy=false;
                    }
                    if(buy) missing+=$" SITE sells {CourierManifest.StockKg} blocks for {CourierManifest.StockPrice} cr.";
                    string purchase=$"Land on dry ground within {CourierManifest.Reach} m of SITE. "+(Crew?.Active==true?"Host: ":"")+
                        "Helm > Map > Ship > Review purchase > Confirm purchase.";
                    string fill=$"Hold {dig} with the canister at the wet centre of a black seep.";
                    string pour=$"{use}   Pour at the red inlet.";
                    string why=printCan && !fitted?$"Print a canister aboard Swift for {can.Steel} more steel ({bill.Steel} in all).":
                        "Bring oil home and use your canister again.";
                    QuestStep OilStep()
                    {
                        if(Printing(Tool.Canister) || printCan) return Printer(Tool.Canister);
                        if(Count(Tool.Canister)==0) return "Take the canister from Swift’s stores.";
                        if(!Array.Exists(Pack.Store.Slots,s=>s.Item==Tool.Canister && s.Charge>0)) return fill;
                        if(buy) return $"Buy {CourierManifest.StockKg} blocks at SITE for {CourierManifest.StockPrice} cr.";
                        if(away && room) return $"Follow {Map.HomeLabel(site)} home.";
                        if(!fitted) return BuildStep(HomeKind.OilTank);
                        return Pack.Held==Tool.Canister?pour:Equip(Tool.Canister);
                    }
                    return new("Oil at home",why,new[] { new[] {
                            new QuestCost(Tool.None,$"{tank.Blocks} blocks",stock),
                            new QuestCost(Tool.Steel,$"{tank.Steel} steel",available.Steel) } },missing,
                        OilStep(),"Oil stored at home.",$"{Foot("F",Btn.Triangle)}   Draw oil back into your canister at the inlet.",
                        fill,purchase,Equip(Tool.Builder)+" "+Choose(HomeKind.OilTank),
                        $"{place}   Fit the tank on a clear patch of floor.",Equip(Tool.Canister)+" "+pour);
                default: throw new ArgumentOutOfRangeException(nameof(quest));
            }
        }
    }
}

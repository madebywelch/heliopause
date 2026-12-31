using System;
using UnityEngine.InputSystem;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    internal readonly struct QuestPlan
    {
        internal readonly string Name,Why,Cost,Missing,Current,Result,Next;
        internal readonly string[] Steps;

        internal QuestPlan(string name,string why,string cost,string missing,string current,string result,string next,params string[] steps)
        {
            (Name,Why,Cost,Missing,Result,Next,Steps)=(name,why,cost,missing,result,next,steps);
            // A plan can mention the helm and the ground at once. The bindings are already resolved.
            Current=KeyMap.Told+current;
            for(int i=0;i<steps.Length;i++) steps[i]=KeyMap.Told+steps[i];
        }
    }

    public sealed partial class Expedition
    {
        // Pilot's zero-based quest order. Reading a preview never changes progress or a machine.
        internal QuestPlan QuestText(int quest,HomeSite site=null)
        {
            site??=Pack.LockerSite??Home.Carried??Home.NearestOwn(120);
            bool Has(HomeKind part) => site?.Has(part)==true;
            bool room=site?.Standing==true;
            bool pad=Hands.OnPad;
            string Sign(Ctx context,Btn button) => Heliopause.Hands.Sign(Settings.Physical(context,button)).ToString();
            string Foot(Key key,Btn button) => pad?Sign(Ctx.Foot,button):KeyMap.Now(KeyMap.Place.Foot,key);
            string use=Foot(Key.E,Btn.Square),tools=Foot(Key.Backquote,Btn.Down);
            string parts=pad?Sign(Ctx.Build,Btn.L1):KeyMap.Now(KeyMap.Place.Foot,Key.Q);
            string place=pad?Sign(Ctx.Build,Btn.R2):"Click";
            string dig=pad?Sign(Ctx.Earth,Btn.R2):"left click";
            string mode=pad?Sign(Ctx.Flight,Btn.Down)+" More > Scanner mode":KeyMap.Now(KeyMap.Place.Helm,Key.N);
            string pulse=pad?Sign(Ctx.Flight,Btn.Down)+" More > Scan pulse":KeyMap.Now(KeyMap.Place.Helm,Key.Tab);
            string Equip(Tool tool)
            {
                int slot=BeltTool(tool);
                string key=slot<0?Foot(Key.Tab,Btn.Up)+" Pack":pad?Sign(Ctx.Foot,Btn.R1):(slot+1).ToString();
                return $"{key}   Equip the {Items.Of(tool).Name}.";
            }
            string Choose(HomeKind part)
            {
                HomeWheel.Find(part,out int page,out _);
                return $"Hold {parts} for {HomeWheel.Pages[page].name} > {HomeWheel.Name(part)}.";
            }
            string BuildStep(HomeKind part) => Pack.Function==Tool.Builder?Choose(part):Equip(Tool.Builder);
            string scan=$"Hold {tools}, point right for Scan and release.";
            string cut=$"Hold {tools}, point up for Dig and release.";
            string Mine(Matter ore) => Pack.Function==Tool.Mover?$"Hold {dig} on {Ore.Of(ore).Name}.":
                Pack.ScannerEquipped?Pack.Scanner.Name==Ore.Of(ore).Name?cut:"Hold Scan steady on bare rock.":scan;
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
                    string buyer=Crew?.Active==true && !Crew.IsHost?"Host buys":"Buy";
                    text+=$" {buyer} within {CourierManifest.Reach} m of SITE. Helm > Map > Ship. {CourierManifest.StockKg} blocks for {CourierManifest.StockPrice} cr.";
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
            string Heat()
            {
                if(!room) return "Unfold the building crate.";
                if(tray==null) return BuildStep(HomeKind.Furnace);
                if(!powered)
                {
                    if(reserve) return BuildStep(HomeKind.PowerPost);
                    if(Home.Carried==site) return $"{use}   Plug in beside Swift’s steps.";
                    if(!site.Cable.Plugged) return $"{use}   Take the plug at the post.";
                    return "Set the post to charge home from Swift.";
                }
                if(oven?.State.Starved==true) return "Check the furnace power supply.";
                if(!melting && !iron) return Count(steel.Input)>0?"Load iron into the upper rows.":"Dig Banded iron from bare rock.";
                if(!melting && !graphite) return Count(Stuff.Item(carbon.Ore))>0?"Load graphite into the furnace.":"Find graphite with Ore at the helm.";
                return "Watch for steel in Bars out.";
            }
            string load="Load iron first, then graphite in the upper rows.";
            string supply=$"Use home power or park Swift within {reach} of a power post.";
            var lamp=Print.Table[Print.Row(Tool.Lamp)-1].Price;
            var can=Print.Table[Print.Row(Tool.Canister)-1].Price;
            var table=HomeCost.Of(HomeKind.Table);
            var chair=HomeCost.Of(HomeKind.Chair);
            var bars=HomeLedger.Bars(Pack.Store,Goods.Guest?null:Stores);
            bool Printing(Tool item) => Goods.State.Recipe==Print.Row(item);
            string Printer(Tool item) => Printing(item)?Goods.State.Finished?$"Take the {Items.Of(item).Name}.":"Keep Swift’s printer powered.":
                $"Print the {Items.Of(item).Name} aboard Swift.";

            switch(quest)
            {
                case 0:
                    return new("First iron","Gather metal for a workshop.",$"1 lump of Banded iron ({Stuff.LumpKg} kg).",Count(steel.Input)>0?"":"Short 1 iron.",
                        Seat==Station.Berth?$"{use}   Leave the bunk.":!Outside?SideHatchOpen?"Walk out through the side hatch.":$"{use}   Open Swift’s side hatch.":
                        Pack.Function is Tool.Mover or Tool.Detector?Mine(Matter.Iron):"Follow the rust uphill. "+scan,
                        "Banded iron in your pack.","Where will you work?",
                        $"{use}   Leave the bunk. Open Swift’s side hatch and walk out.",
                        "Follow rust uphill to bare rock. "+scan,"Hold still for Banded iron. "+cut,
                        $"Hold {dig} with the soil hose until you hear the knock.");
                case 1:
                    return new("A room of your own","Leave a lit doorway to come back to.",
                        $"1 building crate. Keep all {PoorStock} starting blocks.",Count(Tool.Kit)==0 && !room?"Short 1 building crate.":"",
                        Pack.Function==Tool.Kit?"Stand by Swift and unfold on clear ground.":Equip(Tool.Kit),
                        "Your shelter has a door and a lamp.","Fit a furnace inside.",
                        "Stand on Swift’s side of the site. The door faces you.",
                        Equip(Tool.Kit)+" Leave the Builder on your belt.",
                        $"{(pad?Sign(Ctx.Kit,Btn.R2):"Click")}   Unfold on clear ground. Leave the door clear.");
                case 2:
                    int left=stock-furnace.Blocks;
                    string balance=Has(HomeKind.Furnace) || left<0?$"{stock} blocks in reach.":$"{stock} blocks in reach. {left} left after fitting.";
                    if(reserve && !Has(HomeKind.Furnace) && left>=post.Blocks) balance+=$" {left-post.Blocks} after the post.";
                    return new("A furnace at home","Turn ore into bars.",
                        $"Furnace {furnace.Words}. "+(reserve?$"Keep {post.Words} for a power post.":"Use the existing supply or post."),
                        WorkshopShort(),
                        !room?"Unfold the building crate.":BuildStep(HomeKind.Furnace),
                        "Furnace fitted.","Load iron before flying for graphite.",
                        balance,Equip(Tool.Builder)+" "+Choose(HomeKind.Furnace),
                        $"Release and place on a finished floor clear of the door. {place} to fit.",
                        "Load iron above. Fly for graphite using Ore at Swift’s helm.",supply+" Set the post to charge home.",fuel);
                case 3:
                    return new("Find graphite",ratio,"Bring back 1 lump of Graphite schist.",Count(Stuff.Item(carbon.Ore))>0?"":"Short 1 graphite.",
                        Outside && !room?Mine(Matter.Graphite):FlightStep(),
                        "Graphite collected.","Follow Home back to the workshop.",
                        survey,search,"Land by Graphite schist. "+scan,cut+$" Hold {dig} on the rock.");
                case 4:
                    return new("Power the furnace","Make the furnace window glow.",
                        $"Power post {post.Words} or use home power. {fuel}",WorkshopShort(),
                        Heat(),"Power is reaching the furnace.","Run a batch of steel.",
                        $"Fit a furnace on a finished floor ({furnace.Words}). "+supply,Equip(Tool.Builder)+" "+Choose(HomeKind.PowerPost),
                        $"Fit beside Swift, clear of the steps. {use}   Take the plug at the post.",
                        $"{use}   Connect beside the steps. Set the post to charge home from ship.","Dig iron and find graphite with Ore at the helm. "+load);
                case 5:
                    return new("First steel","Make metal for furniture or a canister.",fuel+" "+ratio,WorkshopShort(),
                        InTray(Tool.Steel)>0?"Take steel from Bars out.":Heat(),
                        "Steel in Bars out.",$"Take {can.Steel} steel for the next trip.",
                        $"Fit a furnace ({furnace.Words}). "+supply+$" A post costs {post.Words}.","Dig Banded iron. Find Graphite schist with Ore at the helm.",
                        load,"Grade changes the yield. Take steel from the lower rows marked Bars out.");
                case 6:
                    var furniture=(Has(HomeKind.Table)?default:table)+(Has(HomeKind.Chair)?default:chair);
                    string seat=Short(furniture),oil=Printing(Tool.Canister)?"":Need(can.Beyond(bars));
                    return new("A seat or a canister","Sit down at home or carry oil.",
                        $"Table {table.Words}. Chair {chair.Words}. Or a 20 L oil canister for {can.Words}.",
                        ((seat.Length>0?"Furniture • "+seat:"")+(oil.Length>0?"  Canister • "+oil:"")).Trim(),
                        Printing(Tool.Canister)?Printer(Tool.Canister):Pack.Function==Tool.Builder?Choose(Has(HomeKind.Table)?HomeKind.Chair:HomeKind.Table):
                        InTray(Tool.Steel)>0?"Take steel from Bars out.":oil.Length==0 && (!Outside || seat.Length>0)?Printer(Tool.Canister):seat.Length==0?Equip(Tool.Builder):Heat(),
                        "You can sit or carry oil.",$"Make another {lamp.Steel} steel for light.",
                        "Melt iron with graphite in a powered furnace. Take steel from Bars out.",Equip(Tool.Builder)+" "+Choose(HomeKind.Table),
                        "Place the table and chair together on the floor.",
                        "Or power Swift’s printer. Print the Oil canister and choose Take.");
                case 7:
                    var need=Printing(Tool.Lamp)?default:lamp.Beyond(bars);
                    string LightStep()
                    {
                        if(need.Kg==0) return Printer(Tool.Lamp);
                        if(need.Steel>0 && InTray(Tool.Steel)>0 || need.Glass>0 && InTray(Tool.Glass)>0 || need.Wire>0 && InTray(Tool.Wire)>0)
                            return "Take the bars from Bars out.";
                        if(need.Steel>0) return Heat();
                        var ore=need.Glass>0?Matter.Quartz:Matter.Copper;
                        var item=Stuff.Item(ore);
                        if(InTray(item)>0 || oven?.State.Recipe==Smelt.Row(ore)) return powered?"Watch Bars out.":Heat();
                        if(Count(item)>0) return $"Load {Ore.Of(ore).Name} into the furnace.";
                        return Seat==Station.Helm?FlightStep():$"Find {Ore.Of(ore).Name} with Ore.";
                    }
                    string Melt(Matter ore)
                    {
                        var row=Smelt.Table[Smelt.Row(ore)-1];
                        return $"{Ore.Of(ore).Name} gives {Items.Of(Stuff.Item(row.Makes)).Name} ({row.KWh:0.##} kWh per melt).";
                    }
                    return new("A light to carry","See into your next cut.",$"Hand lamp {lamp.Words}.",Need(need),
                        LightStep(),
                        "Hand lamp ready.","Equip it for light. Stow it to save charge. Choose your next trip.",
                        $"Set aside another {lamp.Steel} steel from iron and graphite.",survey,
                        "Land, scan and dig both rocks. Melt separately in the powered furnace.",
                        Melt(Matter.Quartz),Melt(Matter.Copper),
                        "Take the bars from Bars out. Print the Hand lamp aboard powered Swift and choose Take.");
                default: throw new ArgumentOutOfRangeException(nameof(quest));
            }
        }
    }
}

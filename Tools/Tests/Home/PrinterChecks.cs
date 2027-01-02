using System;
using System.IO;
using System.Linq;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // The large printer: paid once, made at home alone, and kept through a save.
    public static partial class HomeChecks
    {
        static void SteelMelt()
        {
            var tray=new ItemStore(ItemStore.Locker);
            tray.Slots[0]=ItemStack.Of(Stuff.Item(Matter.Iron));
            tray.Slots[0].Charge=.6;
            tray.Slots[1]=ItemStack.Of(Stuff.Item(Matter.Graphite));
            var oven=new Furnace();
            var steel=Stuff.Item(Substance.Steel);
            double half=Smelt.Table[Smelt.Row(Matter.Iron)-1].KWh/2;
            oven.Run(tray,0,false,false);
            Check(tray.Used==2 && oven.Pending(Substance.Steel)==0,"unpowered ore stays in the tray");
            oven.Run(tray,half,false,false);
            Check(tray.Empty && oven.Pending(Substance.Steel)==2 && oven.Pending(Substance.Carbon)==0,
                "quests count the steel in the melt without counting its graphite as carbon");
            var resumed=new Furnace();
            resumed.Restore(oven.Capture());
            Check(resumed.State.Done==.5f && resumed.Pending(Substance.Steel)==2,"the furnace record keeps the half melt and its grade");
            resumed.Run(tray,half,false,false);
            Check(tray.Holds(steel)==2 && resumed.Pending(Substance.Steel)==0,"the two bars count only in the tray once ready");

            var site=new HomeSite { Id=1 };
            site.Fittings[1]=new HomeFitting { Id=1, Kind=HomeKind.Furnace };
            site.Lockers[1]=tray;
            site.Furnaces[1]=resumed;
            tray.Add(Stuff.Lump(Matter.Iron,.6f));
            resumed.Run(tray,half,false,false);
            var power=site.Power;
            power.Batteries.Add(new HomePower.Store { Id=2, Charge=HomePower.Battery*HomePower.Keep });
            void Step(double sun)
            {
                power.Step(1,sun,0,new HomePower.Load { Lights=HomePower.PanelKW, Heat=Furnaces.Load(site) });
                Furnaces.Run(site,true,1);
            }
            Step(0);
            var paused=HomeField.GlassReading(site,1,out _,out bool melting,out bool warn);
            Check(power.PanelsPowered && resumed.State is { Starved:true, Heat:0, Done:.5f } &&
                !melting && warn && paused==("No coil power","Ready   2 Steel"),"reserve keeps the drawer count beside stopped heat");
            power.Set(2,true,0);
            Step(0);
            Check(!power.PanelsPowered && HomeField.GlassReading(site,1,out _,out _,out _)==("",""),
                "the glass goes black even with steel ready");
            power.Set(2,true,HomePower.Battery*HomePower.Keep);
            Step(0);
            Step(0);
            Check(tray.Take(steel) && tray.Take(steel) &&
                HomeField.GlassReading(site,1,out _,out _,out _)==("No coil power",""),"collecting steel clears the count");
            Step(21);
            var live=HomeField.GlassReading(site,1,out string ready,out melting,out warn);
            Check(melting && !warn && resumed.State.Done>.5f && live.title=="Making Steel" && ready=="",
                "the same batch resumes with an empty drawer");
        }

        static bool Sent(MakerState state,out MakerState read)
        {
            using var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes);
            state.Write(w);
            bytes.Position=0;
            using var r=new BinaryReader(bytes);
            return MakerState.Read(r,out read);
        }

        static void PrinterRecipes()
        {
            byte field=(byte)Print.Row(Tool.FieldSuit), cold=(byte)Print.Row(Tool.ColdSuit), lamp=(byte)Print.Row(Tool.Lamp);
            Check(Print.AtHome(field) && Print.AtHome(cold) && Print.Table.Count(row=>row.Home && !row.Ship)==2 && Print.Row(Tool.CabinSuit)==0,"two suits need the home, and nobody prints a cabin suit");
            foreach(var kind in new[]{HomeKind.Panel,HomeKind.Thermometer,HomeKind.Lamp})
            {
                int recipe=Print.SavedRow(256+(byte)kind);
                Check(recipe!=lamp && Print.AtHome(recipe) && Print.Aboard(recipe) && Print.Table[recipe-1].Thing.Valid &&
                    Print.Table[recipe-1].Thing.Fitting==kind,$"both printers make a placeable {kind}");
            }
            int press=Print.SavedRow(256+(byte)HomeKind.Press);
            Check(Print.AtHome(press) && Print.Aboard(press) && Print.Table[press-1].Thing is { Valid:true, Fitting:HomeKind.Press, Kg:120 },
                "both printers make the same folded soil press");
            foreach(byte row in new[]{field,cold})
                Check(Print.Table[row-1].Price.Kg==Items.Of(Print.Table[row-1].Makes).Kg && Print.Table[row-1].Price.Kg==Print.Table[row-1].Cost.Sum(c=>c.count),
                    $"{Print.Table[row-1].Makes} weighs what its bars weigh");
            Check(!Sent(new MakerState { Kind=MakerState.Printer, Recipe=field, Running=true },out _) && !Sent(new MakerState { Kind=MakerState.HomePrinter, Recipe=lamp },out _) &&
                Sent(new MakerState { Kind=MakerState.HomePrinter, Recipe=cold, Running=true, Done=.5f, Heat=1 },out var heard) && heard.Recipe==cold && heard.Running,
                "a ship never says that she prints a suit, and a home does");
            byte refill=(byte)Print.Row(Tool.FoamCharge);
            Check(Sent(new MakerState { Kind=MakerState.Printer, Recipe=refill, Running=true, Done=.5f, Can=(ushort)(ItemStack.OilCapacity+1) },out heard) && heard.Can==ItemStack.OilCapacity+1 &&
                Sent(new MakerState { Kind=MakerState.Printer, Recipe=refill, Running=true, Can=1 },out heard) && heard.Can==1,"a friend sees the canister on the printer, full or empty");
            Check(!Sent(new MakerState { Kind=MakerState.Printer, Recipe=refill, Can=(ushort)(ItemStack.OilCapacity+2) },out _) && !Sent(new MakerState { Kind=MakerState.Printer, Recipe=lamp, Can=1 },out _) &&
                !Sent(new MakerState { Kind=MakerState.Printer, Can=1 },out _),"no canister holds more than it can, and none stands there for a lamp");
        }

        static void Printers()
        {
            PrinterRecipes();
            SteelMelt();
            byte field=(byte)Print.Row(Tool.FieldSuit), cold=(byte)Print.Row(Tool.ColdSuit), lamp=(byte)Print.Row(Tool.Lamp);
            {
                var ground=new Hill();
                var yard=Built(ground,out var home);
                Check(Fit(yard,ground,home,HomeKind.Furnace,Vector3.zero)==HomeRefusal.None &&
                    Fit(yard,ground,home,HomeKind.Printer,new Vector3(3,0,0))==HomeRefusal.None,"Keepnut furnace and printer");
                var hopper=home.Lockers[1];
                var oven=Furnaces.Of(home,1);
                Check(hopper.Put(Tool.Keepnut,399,-1)==399 && hopper.Used==4 && !oven.Busy(hopper,false) &&
                    oven.Run(hopper,1,false,false)==1 && hopper.Holds(Tool.Keepnut)==399,"one nut short costs nothing");
                hopper.Put(Tool.Keepnut,51,-1);
                Check(hopper.Used==5 && Mathf.Approximately(hopper.Kg,4.5f),"a hundred whole nuts weigh one kilogram");
                oven.Run(hopper,oven.Due(hopper)/2,false,false);
                Check(hopper.Holds(Tool.Keepnut)==50 && hopper.Holds(Tool.Carbon)==0 &&
                    Sent(oven.State,out var guest) && guest.Running && guest.Done==.5f && Furnace.Row(guest).Charcoal,
                    "a guest sees the same half-charred batch, paid once");
                var restored=new HomeLedger();
                HomeRecord.Restore(JsonUtility.FromJson<HomeRecord>(JsonUtility.ToJson(HomeRecord.Capture(yard,0))),restored,0,ground);
                var reloaded=restored.Sites[0];
                var fire=Furnaces.Of(reloaded,1);
                var stock=reloaded.Lockers[1];
                Check(fire.State.Done==.5f && Furnace.Row(fire.State).Charcoal,"Continue keeps the charcoal in the fire");
                fire.Run(stock,1,false,false);
                Check(stock.Holds(Tool.Keepnut)==50 && stock.Holds(Tool.Carbon)==1 && Mathf.Approximately(stock.Kg,1.5f),
                    "four kilograms of nuts yield one kilogram of Carbon with no ore or oil");
                fire.Deliver(reloaded,stock,2);
                Check(reloaded.Lockers[2].Holds(Tool.Carbon)==1 && stock.Holds(Tool.Carbon)==0,"the printer receives ordinary Carbon");
            }

            var hill=new Hill();
            var ledger=Started(hill,out var site);
            ItemStore pack=new(ItemStore.Pack), ship=new(ItemStore.Ship);
            HomeRefusal Send(HomeEdit edit) { (edit.Site,edit.Revision)=(site.Id,site.Revision); return ledger.Commit(edit,hill,out _,pack,ship); }
            int Kg() => ledger.Stock(0)+site.Stock+site.StandingKg+(int)Math.Round(pack.Kg+ship.Kg+site.Lockers.Values.Sum(l=>l.Kg))+Benches.Paid(site,1).Kg;
            var spot=new HomeFitting { Kind=HomeKind.Printer, Mount=HomeMount.Floor };
            spot.Set(Vector3.zero,0);
            var place=new HomeEdit { Action=HomeAction.Place, Kind=HomeKind.Printer, Spot=spot };
            Check(Send(place)==HomeRefusal.Steel,"the printer itself needs steel");
            ship.Put(Tool.Steel,7,-1); ship.Put(Tool.Glass,4,-1); ship.Put(Tool.Wire,5,-1);
            int all=Kg();
            Check(Send(place)==HomeRefusal.None && ship.Holds(Tool.Steel)==2 && Kg()==all,"it is built for its weight in blocks and bars");
            HomeRefusal Ask(byte row) => Send(new HomeEdit { Action=HomeAction.Print, Fitting=1, State=row });
            Check(Ask(field)==HomeRefusal.None && Benches.State(site,1).Waiting && Kg()==all,"an incomplete order takes nothing from the ship");
            Check(Send(new HomeEdit { Action=HomeAction.Print, Fitting=1, FoundState=field })==HomeRefusal.None && Kg()==all,"cancel leaves the ship alone");
            var tray=site.Lockers[1];
            tray.Put(Tool.Carbon,4,-1);
            tray.Put(Tool.Alloy,1,-1);
            pack.Put(Tool.Carbon,26,-1);
            all=Kg();
            Check(Ask(lamp)==HomeRefusal.Changed && Ask(0)==HomeRefusal.Changed && Ask(200)==HomeRefusal.Changed && Kg()==all,"what a ship prints is not printed here");
            Check(ledger.Commit(new HomeEdit { Action=HomeAction.Print, Site=site.Id, Fitting=1, State=field },hill,out _)==HomeRefusal.Changed,"nobody prints without a pack to pay from");
            Check(Ask(field)==HomeRefusal.None && pack.Holds(Tool.Carbon)==22 && tray.Holds(Tool.Carbon)==0 && ship.Empty && Kg()==all,"a field suit takes 8 carbon, 2 steel, 2 glass and 2 wire from printer, pack and ship");
            Check(Ask(field)==HomeRefusal.Changed && pack.Holds(Tool.Carbon)==22,"a second press pays nothing");

            void Work(double seconds,double kW)
            {
                site.Power.Step(seconds,kW,0,new HomePower.Load { Heat=Furnaces.Load(site) });
                Furnaces.Run(site,true,seconds);
            }
            Work(5,0);
            Check(Benches.State(site,1) is { Starved:true, Done:0 },"without power it waits");
            ref readonly var made=ref Print.Table[field-1];
            for(int i=0;i<21;i++) Work(1,40);
            float half=Benches.State(site,1).Done;
            Check(Mathf.Abs(half-21/made.Seconds)<.01f && Benches.State(site,1) is { Running:true, Starved:false } && tray.Holds(Tool.Alloy)==1,$"with all it wants it keeps the time on the page, {half:0.00}");
            Work(4,made.KW/2);
            Check(Mathf.Abs(Benches.State(site,1).Done-half-2/made.Seconds)<.01f,"with half the power it takes twice as long");
            half=Benches.State(site,1).Done;

            HomeSite Again(out HomeLedger copy)
            {
                copy=new HomeLedger();
                HomeRecord.Restore(JsonUtility.FromJson<HomeRecord>(JsonUtility.ToJson(HomeRecord.Capture(ledger,0))),copy,0,hill);
                return copy.Sites[0];
            }
            Check(Again(out _) is var back && Benches.State(back,1) is { Running:true } kept && kept.Recipe==field && kept.Done==half && back.Lockers[1].Holds(Tool.Alloy)==1,"paid work goes on after Continue");
            // Save the paid job twice with a guest who has 10 kg and no kit.
            Again(out var host);
            int remaining=10;
            for(int reload=1;reload<=2;reload++)
            {
                host.Visitors["guest"]=HomeRecord.VisitorBalance(remaining,0);
                var savedHost=JsonUtility.ToJson(HomeRecord.Capture(host,0));
                host=new HomeLedger();
                HomeRecord.Restore(JsonUtility.FromJson<HomeRecord>(savedHost),host,0,hill);
                var (racks,credit)=HomeRecord.VisitorStock(host.Visitors["guest"]);
                remaining=CrewHomes.ReturnedStock(racks,credit,0);
                Check(racks==0 && remaining==10 && Benches.State(host.Sites[0],1).Done==half,
                    "guest keeps 10 kg with an empty pack and a paid print after reload "+reload);
            }
            var away=Again(out _);
            Benches.Of(away,1).State.Done=0;
            for(int i=0;i<3;i++)
            {
                away.Power.Step(60,40,0,new HomePower.Load { Heat=Furnaces.Load(away,60) });
                Furnaces.Run(away,false,60);
            }
            Check(away.Lockers[1].Holds(Tool.FieldSuit)==1 && away.Power.Used<made.KWh*1.01,"it finishes while nobody is there and draws no more than it needs");

            for(int i=0;i<60;i++) Work(1,40);
            Check(Benches.State(site,1).Finished && site.Lockers[1].Holds(Tool.FieldSuit)==1 && tray.Used==2 && Kg()==all,"one suit lies ready and no kilogram is lost");
            Check(Again(out _) is var ready && Benches.State(ready,1).Finished && ready.Lockers[1].Holds(Tool.FieldSuit)==1,"it still lies there after Continue");
            Check(Ask(field)==HomeRefusal.Changed && Send(new HomeEdit { Action=HomeAction.Remove, Fitting=1, Found=HomeKind.Printer })==HomeRefusal.LockerFull,"nothing is printed over it, and the printer stays until it is taken");
            int slot=Array.FindIndex(tray.Slots,s=>s.Item==Tool.FieldSuit);
            Check(slot>=0 && Items.Move(tray,slot,tray.Revision,pack,20,pack.Revision) && Benches.State(site,1).Recipe==0 && Again(out _) is var empty && Benches.State(empty,1).Recipe==0 && empty.Lockers[1].Holds(Tool.Alloy)==1 && Kg()==all,"taken once, the printer is free again");
            var closet=ItemStore.Closet();
            Check(Items.Move(pack,20,pack.Revision,closet,0,closet.Revision) && closet.Slots[0] is { Item:Tool.FieldSuit, Valid:true },"and it hangs in a closet");

            pack.Put(Tool.Alloy,7,-1); pack.Put(Tool.Aluminium,3,-1); pack.Put(Tool.Glass,2,-1); pack.Put(Tool.Wire,4,-1);
            all=Kg();
            Check(Ask(cold)==HomeRefusal.None && pack.Holds(Tool.Carbon)==8 && pack.Holds(Tool.Alloy)==0 && Kg()==all,"a deep cold suit takes 14 carbon and 8 hard alloy");
            Work(20,40);
            Check(Send(new HomeEdit { Action=HomeAction.Remove, Fitting=1, Found=HomeKind.Printer })==HomeRefusal.None && pack.Holds(Tool.Carbon)==22 && pack.Holds(Tool.Alloy)==8 &&
                site.Printers.Count==0 && Kg()==all,"taking the printer down in the middle gives every bar back");

            // A home from before large printers has no list of prints, and its lockers look the same.
            var record=JsonUtility.FromJson<HomeRecord>(JsonUtility.ToJson(HomeRecord.Capture(ledger,0)));
            record.Sites[0].Prints=null;
            Check(string.Join(" ",typeof(HomeRecord.LockerRecord).GetFields().Select(f=>f.Name))=="Id Slots Fire","a locker is saved as it always was");
            var old=new HomeLedger();
            HomeRecord.Restore(record,old,0,hill);
            Check(old.Sites.Count==1 && old.Sites[0].Printers.Count==0,"an older home opens as before");

            var ask=new HomeEdit { Action=HomeAction.Print, Site=1, Revision=3, Fitting=4, State=cold };
            bool Through(HomeEdit edit)
            {
                using var r=new BinaryReader(new MemoryStream(CrewHomes.Encode(edit)));
                r.ReadByte();
                return CrewHomes.Decode(r,out var got) && got.Equals(edit);
            }
            Check(Through(ask),"a guest can ask for a deep cold suit");
            ask.State=0;
            ask.FoundState=cold;
            Check(Through(ask),"a guest can cancel a waiting order");
            ask.State=lamp;
            Check(!Through(ask),"but not for a lamp at home");
        }
    }
}

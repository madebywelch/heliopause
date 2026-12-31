using System;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    internal enum OilTarget { None, Seep, Inlet }

    // The display can match the active control without parsing translated instructions.
    internal readonly struct QuestStep
    {
        internal readonly string Text;
        internal readonly HomeKind Machine;
        internal readonly Matter Gather;
        internal readonly Tool Ingredient;
        internal readonly bool Helm,Brace;
        internal readonly OilTarget Oil;
        internal readonly ushort OvenId;
        internal readonly bool Output;
        internal QuestStep(string text,HomeKind machine=HomeKind.None,Tool ingredient=Tool.None,bool helm=false,
            Matter gather=Matter.Air,ushort ovenId=0,bool output=false,OilTarget oil=OilTarget.None,bool brace=false) =>
            (Text,Machine,Ingredient,Helm,Gather,OvenId,Output,Oil,Brace)=(text,machine,ingredient,helm,gather,ovenId,output,oil,brace);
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
        internal readonly bool Helm,Brace;
        internal readonly OilTarget Oil;
        internal readonly ushort OvenId;
        internal readonly bool Output;
        internal readonly HomeKind Machine;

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
            Brace=rows[first].step.Brace;
            Oil=rows[first].step.Oil;
            OvenId=rows[first].step.OvenId;
            Output=rows[first].step.Output;
        }
    }

    public sealed partial class Expedition
    {
        internal bool AimingToBrace => !Exterior && Target==null && focus is (Use.Hatch or Use.Earth or Use.ClimbOut);

        internal string FrameStep()
        {
            if(!damage.CanPatch || Outside) return null;
            if(Seat==Station.Helm)
            {
                string leave=Hands.OnPad?Heliopause.Hands.Sign(Settings.Physical(Ctx.Flight,Btn.Triangle)).ToString():KeyMap.Cap(KeyMap.Place.Helm,"F");
                return $"{(Hands.OnPad && Flying?"Hold ":"")}{leave}   Leave the helm to brace the frame.";
            }
            if(Seat!=Station.Walking) return null;
            if(!AimingToBrace) return "Aim at the side door to brace the frame.";
            string brace=Hands.OnPad?Heliopause.Hands.Sign(Settings.Physical(Ctx.Foot,Btn.Triangle)).ToString():KeyMap.Cap(KeyMap.Place.Foot,"F");
            return $"{brace}   Brace frame.";
        }

        // Pilot's zero-based quest order. Reading a preview never changes progress or a machine.
        internal QuestPlan QuestText(int quest,HomeSite site=null)
        {
            site??=Pack.LockerSite??Home.Carried??Home.NearestOwn(120);
            // Out at the seam, price the post and count ore at the workshop we left.
            bool away=site==null && (quest==(int)Quest.Furnace || quest==(int)Quest.Canister || quest==(int)Quest.Seat || quest==(int)Quest.Power || quest==(int)Quest.Steel || quest==(int)Quest.Lamp || quest==(int)Quest.Oil);
            if(away) site=quest==(int)QuestPin && !QuestsHidden?
                Map.QuestHome(OceanWorld.World)??Workshop(OceanWorld.World):Workshop(OceanWorld.World);
            bool Has(HomeKind part) => site?.Has(part)==true;
            bool room=site?.Standing==true;
            bool pad=Hands.OnPad;
            string Sign(Ctx context,Btn button) => Heliopause.Hands.Sign(Settings.Physical(context,button)).ToString();
            string Foot(string key,Btn button) => pad?Sign(Ctx.Foot,button):KeyMap.Cap(KeyMap.Place.Foot,key);
            string use=Foot("E",Btn.Square),tools=Foot("Backquote",Btn.Down);
            string parts=pad?Sign(Ctx.Build,Btn.L1):KeyMap.Cap(KeyMap.Place.Foot,"Q");
            string click=Heliopause.Hands.LeftClick.ToString();
            string place=pad?Sign(Ctx.Build,Btn.R2):click;
            string dig=pad?Sign(Ctx.Earth,Btn.R2):click;
            string more=Sign(Ctx.Flight,Btn.Down),mode=KeyMap.Cap(KeyMap.Place.Helm,"N");
            string pulse=pad?more:KeyMap.Cap(KeyMap.Place.Helm,"Tab");
            string Equip(Tool tool)
            {
                int slot=BeltTool(tool);
                string key=pad?BeltButton(slot):slot<0?Foot("Tab",Btn.Up):KeyMap.Cap($"Digit{slot+1}");
                string name=tool switch
                {
                    Tool.Kit=>"building", Tool.Grip=>"multi-tool", Tool.Canister=>"oil canister", _=>Items.Of(tool).Name
                };
                // A number selects from the belt, so sending the player to the inventory would mislead.
                // The building keeps Robert's own words.
                return $"{key}   Select the {name}{(slot<0 || tool==Tool.Kit?" in your inventory":"")}.";
            }
            string Choose(HomeKind part)
            {
                HomeWheel.Find(part,out int page,out _);
                return $"Hold {parts}. Choose {HomeWheel.Pages[page].name}, then {HomeWheel.Name(part)}.";
            }
            QuestStep BuildStep(HomeKind part)
            {
                if(Pack.Function!=Tool.Builder) return new(Equip(Tool.Builder),part);
                if(Build.Choosing || Build.Kind!=part) return new(Choose(part),part);
                return new(Set(part),part);
            }
            string Set(HomeKind part) => part switch
            {
                HomeKind.PowerPost=>$"{place}   Place the power post on Swift’s left, opposite the steps.",
                _=>$"{place}   Place the {HomeWheel.Name(part).ToLowerInvariant()} on the floor."
            };
            string scan=$"Hold {tools}. Choose Scan.";
            string aimButton=pad?Sign(Ctx.Foot,Btn.L2):Heliopause.Hands.RightClick.ToString();
            string Aim(Matter ore) => Settings.zoomToggle?$"Press {aimButton}. Point at rocks until you find {Crafting.Plain(ore)}.":$"Hold {aimButton} on rocks until you find {Crafting.Plain(ore)}.";
            string cut=$"Hold {tools}. Choose Dig.";
            string Dig(Matter ore) => $"Hold {dig} on the {Crafting.Plain(ore)}.";
            string Mine(Matter ore) => Pack.Function==Tool.Mover?Dig(ore):
                !Pack.ScannerEquipped?scan:Pack.Scanner.Name==Ore.Of(ore).Name?cut:
                Pack.Scanner.Aiming?"Keep pointing at bare rock.":Aim(ore);
            string helm="Sit down at Swift’s helm.",sweepStep=pad?$"{more}   Choose More, then Scan pulse.":$"{pulse}   Scan for ore.";
            string Land(Matter ore) => $"Land next to the {Crafting.Plain(ore)}.";
            string outside=SideHatchOpen?"Walk out through the side door.":$"{use}   Open Swift’s side door.";
            const int nearOre=60;
            float PulseDistance(Matter ore,double latitude,double longitude)
            {
                float nearest=float.PositiveInfinity;
                var sweep=avionics.Minerals;
                if(!avionics.OreMode || !sweep.Active || sweep.Origin.World!=OceanWorld.World) return nearest;
                // Returns arrive in order from the pulse origin, not from where we are now.
                for(int i=0;i<sweep.Count;i++)
                {
                    var hit=sweep[i];
                    if(hit.Name!=Ore.Of(ore).Name) continue;
                    nearest=Math.Min(nearest,Course(this,latitude,longitude,hit.Site.Latitude,hit.Site.Longitude).magnitude);
                }
                return nearest;
            }
            bool AtOre(Matter ore)
            {
                if(!Outside || InOrbit) return false;
                if(Cutter.Mining is { Aimed:true } face && face.Ore==ore ||
                    Pack.Scanner.Name==Ore.Of(ore).Name && Pack.Scanner.Distance<nearOre) return true;
                if(!Standing(out int world,out double latitude,out double longitude)) return false;
                if(PulseDistance(ore,latitude,longitude)<nearOre) return true;
                for(int i=0;i<Map.SurfacePinCount(world);i++)
                {
                    var pin=Map.Place(world,i);
                    if(pin.Kind==PlaceKind.Ore && pin.Name==Crafting.Plain(ore) &&
                        Course(this,latitude,longitude,pin.Latitude,pin.Longitude).magnitude<nearOre) return true;
                }
                return false;
            }
            string FlightKey(string key,Btn button) => pad?Sign(Ctx.Flight,button):KeyMap.Cap(KeyMap.Place.Helm,key);
            string LeaveHelm() => $"{FlightKey("F",Btn.Triangle)}   Leave the helm.";
            QuestStep FirstIronExit()
            {
                if(Flying && FrameStep() is string repair) return new QuestStep(repair,brace:true);
                if(Seat is Station.Berth or Station.Window)
                {
                    string stand=pad?Sign(Ctx.Seat,Btn.Square):use;
                    return Seat==Station.Berth?$"{stand}   Leave the bunk.":$"{stand}   Stand up.";
                }
                if(Seat!=Station.Helm)
                {
                    if(Flying && !Outside) return new QuestStep(helm,helm:true);
                    return SideHatchOpen || PointingAtDoor?outside:"Walk to Swift’s side door.";
                }
                if(Settled) return LeaveHelm();
                if(InOrbit || WaterSite) return "Land Swift on solid ground.";
                if(!EngineOn) return $"{FlightKey("I",Btn.Left)}   Start the engines.";
                return LandingStep();
            }
            string LandingStep()
            {
                if(PilotSpeed>HullDamage.GearLimit)
                    return Holding?"Wait for Swift to slow down.":$"{FlightKey("X",Btn.Circle)}   Brake before landing.";
                if(!GearDown && !GearBlocked)
                {
                    var gear=Array.Find(Heliopause.Hands.Rows,r=>r.Act==Act.Gear);
                    if(pad && Settings.Physical(Ctx.Flight,gear)==Btn.List)
                        return $"{more}   Choose More, then Raise or lower gear.";
                    return $"{FlightKey("L",Btn.Up)}   Lower the landing gear.";
                }
                return $"Tap {FlightKey("C",Btn.L2)} to descend over flat ground.";
            }
            string OreFlight(Matter ore,float distance)
            {
                if(!EngineOn) return $"{FlightKey("I",Btn.Left)}   Start the engines.";
                if(Settled || Local.Lifting) return $"Hold {FlightKey("Space",Btn.R2)} to lift off.";
                if(distance<nearOre) return LandingStep();

                string target=Crafting.Plain(ore).ToLowerInvariant();
                var velocity=PilotVelocity;
                float speed=MathF.Sqrt(velocity.x*velocity.x+velocity.z*velocity.z);
                if(speed>1)
                {
                    // Finish the stop before asking for thrust again if we fall short.
                    if(Holding) return "Wait for Swift to slow down.";
                    float approach=ProximityFlight.LevelApproachDistance(speed,Altitude,Mass.AccelerationScale);
                    if(distance<=approach+25) return $"{FlightKey("X",Btn.Circle)}   Brake near the {target}.";
                }
                return $"{FlightKey("W",Btn.LS)}   Fly toward the {target} mark.";
            }
            QuestStep FlightStep(Matter ore)
            {
                QuestStep Flight(string text,bool markHelm=false) => new(text,helm:markHelm,gather:ore);
                float distance=PulseDistance(ore,Latitude,SurfaceAngle);
                bool guided=quest==(int)Quest.Graphite || quest==(int)Quest.Lamp;
                if(guided && Map.Guidance(OceanWorld.World) is { Kind:PlaceKind.Ore } pin && pin.Name==Crafting.Plain(ore))
                    distance=Course(this,Latitude,SurfaceAngle,pin.Latitude,pin.Longitude).magnitude;
                bool nearby=distance<nearOre;
                // Landed beside it, the next action is to get out, not to sit down again.
                if(nearby && Settled && !Outside)
                    return Flight(Seat==Station.Helm?LeaveHelm():outside);
                if(FrameStep() is string repair) return new QuestStep(repair,gather:ore,brace:true);
                if(Seat!=Station.Helm) return Flight(helm,markHelm:true);
                if(Local.Embedded) return Flight(!EngineOn?$"{FlightKey("I",Btn.Left)}   Start the engines.":$"Hold {FlightKey("Space",Btn.R2)} to pull free.");
                if(!avionics.OreMode) return Flight(pad?$"{more}   Choose More, then Scanner mode.":$"{mode}   Switch the scanner to Ore.");
                if(!float.IsPositiveInfinity(distance))
                    return Flight(guided && !InOrbit?OreFlight(ore,distance):Land(ore));
                string name=Crafting.Plain(ore);
                return Flight(Map.FollowedName(OceanWorld.World)==name?$"Fly to {name}.":sweepStep);
            }
            string unfold=$"{(pad?Sign(Ctx.Kit,Btn.R2):click)}   Place it on clear ground.";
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
                if(far>=lack.Blocks) return text+" Bring Swift closer to use its blocks.";
                return text+(Crew?.Active==true && !Crew.IsHost?" Ask the host to buy blocks at SITE.":
                    " Land near SITE. Open the map at the helm. Choose Ship, then Review purchase.");
            }

            var post=HomeCost.Of(HomeKind.PowerPost);
            var furnace=HomeCost.Of(HomeKind.Furnace);
            bool powered=room && !HomeField.Cold(site);
            bool reserve=!Has(HomeKind.PowerPost) && !powered;
            int steelRow=Smelt.Row(Matter.Iron)-1;
            var steel=Smelt.Table[steelRow];
            var carbon=Array.Find(steel.With,p=>p.Ore==Matter.Graphite);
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
                    foreach(var f in site.Fittings.Values)
                    {
                        if(f.Kind!=HomeKind.Furnace) continue;
                        if(quest!=(int)Quest.Power && site.Lockers.TryGetValue(f.Id,out var bin) && bin.Holds(Tool.Steel)>0)
                        {
                            id=f.Id;
                            break;
                        }
                        if(site.Furnaces.TryGetValue(f.Id,out var fire) && fire.State.Recipe==steelRow+1) id=f.Id;
                    }
                }
                site.Lockers.TryGetValue(id,out tray);
                site.Furnaces.TryGetValue(id,out oven);
            }
            var ironOre=steel.Input;
            var graphiteOre=Stuff.Item(carbon.Ore);
            int InTray(Tool item) => tray?.Holds(item)??0;
            bool melting=oven?.State.Recipe==steelRow+1;
            bool iron=InTray(steel.Input)>=steel.Batch;
            bool graphite=InTray(graphiteOre)>0 || oven!=null && tray!=null && oven.Lacks(tray,steelRow)<0;
            string Inputs()
            {
                if(melting || InTray(Tool.Steel)>0) return "";
                int missing=Math.Max(0,steel.Batch-InTray(steel.Input)-Count(steel.Input));
                string need=missing>0?$"Short {missing} iron. ":"";
                if(!graphite && Count(graphiteOre)==0) need+="Short 1 graphite. ";
                return need.TrimEnd();
            }
            string WorkshopShort()
            {
                var bill=(Has(HomeKind.Furnace)?default:furnace)+(reserve?post:default);
                return (Short(bill)+" "+Inputs()).Trim();
            }
            QuestStep Oven(string text,Tool ingredient=Tool.None) => new(text,HomeKind.Furnace,ingredient,ovenId:id);
            QuestStep Collect(string text) => new(text,HomeKind.Furnace,ovenId:id,output:true);
            string digIron="Dig one lump of iron.",iron1="Put iron in the furnace.",graphite1="Put graphite in the furnace.",wait="Wait for the steel.";
            string takeCable=$"{use}   Take the power cable at the post.",plugIn=$"{use}   Plug in the power cable on Swift’s left, opposite the steps.";
            string takeSteel="Take the steel from the furnace.";
            QuestStep Building() => Pack.Function==Tool.Kit?unfold:Equip(Tool.Kit);
            var idQuest=(Quest)quest;
            bool done=QuestDone(idQuest);
            QuestStep Charge() => !done && site?.Cable.Plugged==true && site.Cable.Lever==HomeLever.FromShip?
                new QuestStep("Check Swift’s power."):new QuestStep($"{use}   Set the post to “{HomeBoard.Lever(HomeLever.FromShip)}”.",HomeKind.PowerPost);
            QuestStep Heat()
            {
                if(away && room) return $"Fly back to {Map.HomeLabel(site)}.";
                if(!room) return Building();
                if(tray==null) return BuildStep(HomeKind.Furnace);
                if(!powered)
                {
                    if(reserve) return BuildStep(HomeKind.PowerPost);
                    bool port=Home.Port(site,FreightPeer,out _);
                    if(site.Cable.Carrier==FreightPeer && !port) return "Swift is too far. Stow the cable.";
                    if(Home.Carried==site) return new(plugIn,HomeKind.PowerPost);
                    if(site.Cable.Carrier>=0) return "A crewmate has the cable.";
                    if(!site.Cable.Plugged && !port) return "Park Swift closer to the power post.";
                    if(!site.Cable.Plugged) return new(site.Cable.Lies?$"{use}   Pick up the cable.":takeCable,HomeKind.PowerPost);
                    return Charge();
                }
                if(oven?.State.Starved==true) return Oven("The furnace needs more power.");
                if(!melting && !iron) return Count(steel.Input)>0?Oven(iron1,steel.Input):digIron;
                if(!melting && !graphite) return Count(graphiteOre)>0?Oven(graphite1,graphiteOre):FlightStep(Matter.Graphite);
                return Oven(wait);
            }
            var lamp=Print.Table[Print.Row(Tool.Lamp)-1].Price;
            var can=Print.Table[Print.Row(Tool.Canister)-1].Price;
            var table=HomeCost.Of(HomeKind.Table);
            var chair=HomeCost.Of(HomeKind.Chair);
            var bars=HomeLedger.Bars(Pack.Store,Goods.Guest?null:Stores);
            bool Printing(Tool item) => Goods.State.Recipe==Print.Row(item);
            string PrintIt(Tool item) => item==Tool.Canister?"Print an oil canister aboard Swift.":$"Print the {Items.Of(item).Name} aboard Swift.";
            QuestStep Printer(Tool item) => new(Printing(item)?Goods.State.Finished?$"Take the {Items.Of(item).Name} from the printer.":"Wait for the printer.":
                PrintIt(item),HomeKind.Printer);

            QuestCost Blocks(HomeCost price,string part="") => new(Tool.None,$"{price.Blocks} blocks{part}",stock);
            QuestCost[] MeltCost() => new QuestCost[] {
                new(ironOre,$"{steel.Batch} iron",Count(ironOre)+InTray(ironOre)),
                new(graphiteOre,"1 graphite",Count(graphiteOre)+InTray(graphiteOre)) };
            QuestCost[] Furniture(HomeCost price,string part) => new QuestCost[] {
                Blocks(price," · "+part), new(Tool.Steel,$"{price.Steel} steel",Home.Bars(site).Steel) };

            bool home=room && !away;
            string back=room?$"Fly back to {Map.HomeLabel(site)}.":"Place the building.";
            bool Printed(Tool item) => Printing(item) && Goods.State.Finished;
            QuestStep LoadIron(bool ready) => done || ready || Count(ironOre)>0?
                Oven(iron1,ironOre):digIron;
            QuestStep PrintStep(Tool item) => done || Printed(item)?PrintIt(item):Printer(item);
            QuestStep Materials(bool ready) => done || ready?"Collect the steel.":
                InTray(Tool.Steel)>0?Collect(takeSteel):Heat();
            switch(idQuest)
            {
                case Quest.Iron:
                    var hose=Pack.Store.Owns(Tool.Grip)?Tool.Grip:Tool.Mover;
                    string draw=Pack.Held==hose && Pack.Function!=Tool.Mover?cut:Equip(hose);
                    return new(done,"First iron","Dig up your first ore.",new[] { new[] { new QuestCost(ironOre,"1 iron",Count(ironOre)) } },"",
                        "You have iron.","",
                        (Outside,FirstIronExit()),
                        (Pack.Function==Tool.Mover,draw),
                        (Cutter.Mining is { Aimed:true, Ore:Matter.Iron },"Follow the red stones to the red rock."),
                        (false,$"Hold {dig} on the red rock."));
                case Quest.Room:
                    return new(done,"Your first building","Put up a home next to Swift.",
                        new[] { new[] { new QuestCost(Tool.Kit,"1 building",Count(Tool.Kit)) } },Count(Tool.Kit)==0 && !room?"Short 1 building.":"",
                        "Your building stands.","",
                        (Pack.Function==Tool.Kit,Equip(Tool.Kit)),(false,unfold));
                case Quest.Furnace:
                    bool placed=Has(HomeKind.Furnace);
                    return new(done,"A furnace at home","Set up a furnace for making steel.",new[] { new[] { Blocks(furnace) } },
                        placed?"":Short(furnace),"Iron loaded.","",
                        (placed || Pack.Function==Tool.Builder,new QuestStep(Equip(Tool.Builder),HomeKind.Furnace)),
                        (placed || Pack.Function==Tool.Builder && !Build.Choosing && Build.Kind==HomeKind.Furnace,new QuestStep(Choose(HomeKind.Furnace),HomeKind.Furnace)),
                        (placed,new QuestStep(Set(HomeKind.Furnace),HomeKind.Furnace)),
                        (false,!done && away && Count(ironOre)>0?back:LoadIron(false)));
                case Quest.Graphite:
                    bool atRock=AtOre(Matter.Graphite);
                    return new(done,"Find graphite","You need it to make steel.",new[] { new[] { new QuestCost(graphiteOre,"1 graphite",Count(graphiteOre)) } },"",
                        "You have graphite.","",
                        (atRock,done || atRock?"Fly Swift to find graphite.":FlightStep(Matter.Graphite)),
                        (false,!done && atRock?Mine(Matter.Graphite):Dig(Matter.Graphite)));
                case Quest.Power:
                    bool postUp=Has(HomeKind.PowerPost);
                    bool plugged=site?.Cable.Plugged==true;
                    if(powered && !plugged && done)
                        return new(done,"Power the furnace","Use home power.",Array.Empty<QuestCost[]>(),"",
                            "Your furnace has power.","",(false,"Use home power."));
                    return new(done,"Power the furnace","Connect the power post to Swift.",
                        new[] { new[] { Blocks(post," · power post") } },reserve?Short(post):"",
                        "Your furnace has power.","",
                        (home && tray!=null,home && tray==null?BuildStep(HomeKind.Furnace):back),
                        (postUp,done || postUp?Set(HomeKind.PowerPost):BuildStep(HomeKind.PowerPost)),
                        (plugged,home && postUp && !plugged?Heat():new QuestStep(plugIn,HomeKind.PowerPost)),
                        (false,Charge()));
                case Quest.Steel:
                    return new(done,"First steel","Melt iron and graphite together.",new[] { MeltCost() },WorkshopShort(),
                        "Your first steel is ready.","",
                        (home && powered && tray!=null,done || home && powered && tray!=null?"Power the furnace.":Heat()),
                        (melting || iron,LoadIron(melting || iron)),
                        (melting || graphite,Oven(graphite1,graphiteOre)),
                        (false,Oven(wait)));
                case Quest.Canister:
                    bool carried=Count(Tool.Canister)>0;
                    bool stored=Stores.Holds(Tool.Canister)>0;
                    bool made=carried || stored || Printed(Tool.Canister);
                    string oil=made || Printing(Tool.Canister)?"":Need(can.Beyond(bars));
                    QuestStep Seep()
                    {
                        var fill=new QuestStep(done || !carried || Pack.Held==Tool.Canister?
                            $"Hold {dig} on the black oil.":Equip(Tool.Canister),oil:OilTarget.Seep);
                        if(!done && carried && Strata.Regional(OceanWorld.World))
                        {
                            var vent=Drill.Seep(0,Latitude*OceanWorld.Radius+weather.GroundObserver.x,
                                SurfaceAngle*OceanWorld.Radius+weather.GroundObserver.y);
                            if(vent.z>0 && vent.x*vent.x+vent.y*vent.y<64)
                                return fill;
                            if(Map.FollowedName(0)=="Oil" || vent.z>0) return new QuestStep("Go to the black seep.",oil:OilTarget.Seep);
                            if(Seat!=Station.Helm) return new QuestStep(helm,helm:true);
                            return avionics.OreMode?sweepStep:$"{mode}   Switch the scanner to Ore.";
                        }
                        return fill;
                    }
                    return new(done,"Oil canister","Fill a canister at a black seep.",
                        new[] { new[] { new QuestCost(Tool.Steel,$"{can.Steel} steel for a 20 L oil canister",bars.Steel) } },oil,
                        "You have oil.","",
                        (oil.Length==0,Materials(oil.Length==0)),
                        (made,made?PrintIt(Tool.Canister):PrintStep(Tool.Canister)),
                        (carried,stored?"Take the oil canister from Swift’s stores.":new QuestStep("Take the oil canister.",HomeKind.Printer)),
                        (false,Seep()));
                case Quest.Seat:
                    var furniture=(Has(HomeKind.Table)?default:table)+(Has(HomeKind.Chair)?default:chair);
                    string seat=Short(furniture);
                    var price=new[] { Furniture(table,"table"), Furniture(chair,"chair") };
                    // Keep the missing piece last even when the chair went in first.
                    bool chairFirst=Has(HomeKind.Chair) && !Has(HomeKind.Table);
                    var first=chairFirst?HomeKind.Chair:HomeKind.Table;
                    var second=chairFirst?HomeKind.Table:HomeKind.Chair;
                    return new(done,"Table and chair","Place both in the same building.",price,seat,
                        "Your table and chair are ready.","",
                        (seat.Length==0,Materials(seat.Length==0)),
                        (Has(first),done || Has(first)?Set(first):BuildStep(first)),
                        (false,done || !Has(first)?Set(second):BuildStep(second)));
                case Quest.Lamp:
                    var need=Printing(Tool.Lamp)?default:lamp.Beyond(bars);
                    QuestStep LightStep()
                    {
                        if(need.Kg==0) return Printer(Tool.Lamp);
                        bool InFurnace(Matter rock) => InTray(Stuff.Item(rock))>0 || oven?.State.Recipe==Smelt.Row(rock);
                        bool Missing(Matter rock) => Count(Stuff.Item(rock))==0 && !InFurnace(rock);
                        QuestStep Gather(Matter rock) => new(Mine(rock),gather:rock);

                        // Finish the mining trip before sending the pilot back for either melt.
                        bool glass=need.Glass>InTray(Tool.Glass);
                        bool wire=need.Wire>InTray(Tool.Wire);
                        if(need.Steel==0)
                        {
                            bool quartz=glass && Missing(Matter.Quartz);
                            bool copper=wire && Missing(Matter.Copper);
                            if(quartz && AtOre(Matter.Quartz)) return Gather(Matter.Quartz);
                            if(copper && AtOre(Matter.Copper)) return Gather(Matter.Copper);
                            if(quartz || copper) return FlightStep(quartz?Matter.Quartz:Matter.Copper);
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
                        if(need.Steel>0) return Heat();
                        var ore=glass?Matter.Quartz:Matter.Copper;
                        if(InFurnace(ore))
                        {
                            // With both ores loaded either may melt first. Name the one the furnace shows.
                            var bar=glass && !(wire && oven?.State.Recipe==Smelt.Row(Matter.Copper))?Tool.Glass:Tool.Wire;
                            return powered?Oven($"Wait for the {Items.Of(bar).Name.ToLowerInvariant()}."):Heat();
                        }
                        return Oven($"Put {Crafting.Plain(ore)} in the furnace.",Stuff.Item(ore));
                    }
                    return new(done,"A light to carry","Make a lamp for the dark.",new[] { new[] { new QuestCost(Tool.Steel,$"{lamp.Steel} steel",bars.Steel),
                            new QuestCost(Tool.Glass,$"{lamp.Glass} glass",bars.Glass),new QuestCost(Tool.Wire,$"{lamp.Wire} wire",bars.Wire) } },Need(need),
                        "You have a hand lamp.","",
                        (need.Kg==0,done || need.Kg==0?"Gather steel, glass and wire.":LightStep()),
                        (Printed(Tool.Lamp),PrintStep(Tool.Lamp)),
                        (false,new QuestStep("Take the Hand lamp.",HomeKind.Printer)));
                case Quest.Oil:
                    var tank=HomeCost.Of(HomeKind.OilTank);
                    bool fitted=Has(HomeKind.OilTank);
                    string pour=$"{use}   Pour the oil in at the red inlet.";
                    bool full=Array.Exists(Pack.Store.Slots,s=>s.Item==Tool.Canister && s.Charge>0);
                    var tankCost=new[] { Blocks(tank),new QuestCost(Tool.Steel,$"{tank.Steel} steel",Home.Bars(site).Steel) };
                    return new(done,"Oil at home","Store oil in a tank.",new[] { tankCost },fitted?"":Short(tank),
                        "The oil is in your tank.","",
                        (full,new QuestStep("Bring a canister of oil home.",oil:Count(Tool.Canister)>0?OilTarget.Seep:OilTarget.None)),
                        (fitted,done || fitted?"Place an Oil tank with the Builder.":away && room?back:BuildStep(HomeKind.OilTank)),
                        (false,done || !fitted?pour:away && room?back:new QuestStep(Pack.Held==Tool.Canister?pour:Equip(Tool.Canister),oil:OilTarget.Inlet)));
                default: throw new ArgumentOutOfRangeException(nameof(quest));
            }
        }
    }
}

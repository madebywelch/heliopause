using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // Sun, wind and the sum of a home. The same functions that the game, the
    // preview and a home that nobody has seen for hours run on.
    public static partial class HomeChecks
    {
        static bool Close(double a,double b,double by) => Math.Abs(a-b)<=by;

        static void Power()
        {
            Suns();
            Winds();
            Bus();
            Ledgered();
            Law();
            Climate();
            Absence();
            ServerHour();
            WaitingOrders();
            FurnacePower();
            FurnaceDay();
            Nights();
            StoredMelt();
            Cable();
            Deliveries();
            TakenDownHot();
            PrintOrders();
            Guests();
            Line();
        }

        static SolarLight Star(float degrees,float visible=1)
        {
            // A light at the reference distance over a point on the equator.
            double a=degrees*Math.PI/180;
            return new SolarLight(new Unity.Mathematics.double3(Math.Cos(a),Math.Sin(a),0),SolarSystem.Distance,visible,0,0);
        }

        static void Suns()
        {
            float At(float degrees,float cover=0,float column=1,float speed=0,bool shaded=false,float visible=1) =>
                HomeSources.Sun(Star(degrees,visible),column,cover,speed,shaded?1:0,out _);
            Check(Mathf.Abs(Star(33).Direction.y-Mathf.Sin(33*Mathf.Deg2Rad))<1e-5f && At(33) is >.85f and <1.0f,$"a panel gives {At(33):F3} kW with the sun at 33 degrees in clear air");
            float half=HomeSources.Sun(Star(33),1,0,0,.5f,out var why);
            Check(why==HomeReason.PartialShade && Close(half,(At(33)+At(33,shaded:true))/2,.00001),"half a panel in shade keeps half its direct light and all its diffuse light");
            Check(At(-1)==0 && At(-40)==0 && At(40,0,1,0,false,0)==0,"nothing at night and nothing in a full eclipse");
            float last=0;
            foreach(int up in new[]{2,8,15,25,40,60,85}) { Quiet(At(up)>last,$"more light at {up} degrees"); last=At(up); }
            Check(At(33,.5f)<At(33,.1f) && At(33,1)<.35f*At(33) && At(33,1)>.05f,"it falls with the cloud and an overcast sky still gives a little");
            Check(At(33,0,.72f)>At(33) && At(33,0,1,0,true) is >.05f and <.12f && At(33,0,1,31)<At(33)*.65f,"thin air helps, shade leaves the sky and a panel that lies flat loses the slant");
            Check(Close(At(33,0,1,0,false,.5f),At(33)*.5f,.001),"half a sun is half the power");
        }

        static void Winds()
        {
            float At(float v) => HomeSources.Rotor(v,1.225f);
            Check(At(2.9f)==0 && At(3.1f)>0 && At(12)==1.5f && At(24)==1.5f && Close(At(8),.5*1.225*4.5*.32*512/1000,1e-4),"a turbine starts at 3 m/s and gives 1.5 kW from 12");
            bool stopped=false;
            var seen=new List<bool>();
            foreach(float v in new[]{24.9f,25.1f,24,20.1f,19.9f,24.9f}) { stopped=HomeSources.Braked(stopped,v); seen.Add(stopped); }
            Check(!seen[0] && seen[1] && seen[2] && seen[3] && !seen[4] && !seen[5],"the brake comes on above 25 m/s and goes off below 20");
            Check(HomeSources.Explain(HomeReason.Storm,31)=="Stopped for storm, 31 m/s","and says why");
        }

        static readonly HomePower.Load Quietly=new() { Air=.25, Lights=.05 };

        static HomePower Bank(int batteries,double charge,int doors=0)
        {
            var site=new HomeSite { Id=1 };
            for(ushort i=1;i<=batteries;i++) site.Fittings[i]=new HomeFitting { Id=i, Kind=HomeKind.Battery };
            for(int i=0;i<doors;i++) site.Parts[K(i,0,2,2)]=new HomePart(K(i,0,2,2),HomeKind.FieldDoor);
            site.Power.Follow(site);
            for(ushort i=1;i<=batteries;i++) site.Power.Set(i,true,charge);
            return site.Power;
        }

        static void Bus()
        {
            var hill=new Hill();
            // The home on the plan: four cells, a door, two windows, air, panel, two lamps, a locker.
            var ledger=Started(hill,out var site);
            foreach(var p in Box(2,2)) if(p.Key!=HomeShape.Origin) for(int t=0;t<3;t++) if(Do(ledger,hill,site,p.Value.Kind,p.Key)==HomeRefusal.None) break;
            foreach(var p in Box(2,2)) if(!site.Parts.ContainsKey(p.Key)) Do(ledger,hill,site,p.Value.Kind,p.Key);
            void Fit(HomeKind kind,float x,float y,float z,HomeMount mount)
            {
                var spot=new HomeFitting { Kind=kind, Mount=mount };
                spot.Set(new Vector3(x,y,z),mount==HomeMount.Wall?90:0);
                Quiet(ledger.Commit(new HomeEdit { Action=HomeAction.Place, Site=site.Id, Revision=site.Revision, Kind=kind, Spot=spot },hill,out _)==HomeRefusal.None,$"fit {kind}");
            }
            Fit(HomeKind.AirUnit,0,0,0,HomeMount.Floor);
            Fit(HomeKind.Panel,-1.45f,1.5f,0,HomeMount.Wall);
            Fit(HomeKind.Lamp,0,2.75f,0,HomeMount.Ceiling);
            Fit(HomeKind.Lamp,3,2.75f,0,HomeMount.Ceiling);
            Fit(HomeKind.Locker,3,0,3,HomeMount.Floor);
            Fit(HomeKind.Battery,1,0,3,HomeMount.Floor);
            var room=site.Air.Rooms[0];
            room.Celsius=20;
            site.Air.Condition(5,-20,0);
            double cooled=room.Celsius;
            Check(cooled is >16 and <18,"five seconds without power costs a few degrees");
            var recovery=HomePower.Idle(site);
            site.Power.Step(1,recovery.Air+recovery.Lights,0,recovery);
            site.Air.Condition(1,-20,site.Power.Share);
            Check(room.Celsius>cooled && room.Celsius<20 && Close(site.Power.Now.Air,recovery.Air,.001),"powered recovery takes time and draws on the air circuit");
            room.Units=0;
            site.Air.Condition(600,-20,1);
            Check(room.Celsius< -19,"a full share of zero demand cannot heat a sealed room");
            site.Machines();
            room.Celsius=20;
            var idle=HomePower.Idle(site);
            Check(recovery.Air>idle.Air,"warming up costs more than holding steady");
            double empty=idle.Air+idle.Lights, one=empty+HomePower.BreathKW;
            Check(Close(empty,.27,.001) && Close(one,.63,.001),$"the home on the plan draws {empty:F2} kW empty and {one:F2} with one person");
            Check(site.Power.Capacity==12 && site.Power.Stored==0,"a new battery is empty");
            site.Power.Set(6,true,12);
            idle.Air+=HomePower.BreathKW;
            double hours=0;
            while(site.Power.Share==1 && !site.Power.Dark && hours<40) { site.Power.Step(60,0,0,idle); hours+=1/60d; }
            Check(hours is >18.5 and <19.6,$"one battery carries it for {hours:F1} h");
            Check(site.Power.Dark,"the lamps go out first");
            site.Power.Step(60,0,0,idle);
            Check(site.Power.Share<.01f && site.Power.Sentence(HomeLever.Off,false)=="No power. Closed air holds","then the air stands still and the panel says so");
            for(int i=0;i<5;i++) site.Power.Step(60,.3,0,idle);
            Check(site.Power.Share is >.4f and <.9f && site.Power.Dark && site.Power.Now.Air<=.3001,"a weak source runs the air at its share and leaves the lamps dark");
            for(int i=0;i<5;i++) site.Power.Step(60,1.2,0,idle);
            Check(!site.Power.Dark && site.Power.Share==1 && site.Power.Stored>0,"with a surplus the lamps come back");

            // The kit alone, for one person.
            var alone=new HomeLedger();
            alone.Provision(0);
            alone.Commit(new HomeEdit { Action=HomeAction.Bundle, Key=HomeShape.Origin, Anchor=Anchor(), Amount=2, Kind=HomeKind.FieldFloor },hill,out var tent);
            tent.Air.Rooms[0].Celsius=20;
            var load=HomePower.Idle(tent);
            load.Air+=HomePower.BreathKW;
            tent.Power.Step(1,0,0,load);
            Check(tent.Power.Dark && tent.Power.Share==0 && tent.Power.Capacity==0 && tent.CableOutlet(out var outlet) &&
                outlet.Kind==HomeKind.FieldDoor,"a new shelter has a socket and no battery");
            tent.Power.Book(tent.Power.Want(1));
            tent.Power.Step(1,0,0,load,HomeLever.FromShip);
            Check(!tent.Power.Dark && tent.Power.Share==1,"the ship runs the lamp and air on the first paid step");
            tent.Power.Unplug();
            tent.Power.Step(1,0,0,load);
            Check(tent.Power.Dark && tent.Power.Share==0,"the shelter goes dark when unplugged");
            tent.Power.Cells.Add(new FuelCell());
            hours=0;
            do { tent.Power.Step(20,0,0,load); hours+=20/3600d; } while(tent.Power.Share>.99f && hours<20);
            Check(hours is >9 and <10.2,$"a fuel cell in its door carries it on for {hours:F1} h");
            Check(tent.Power.Cells[0].Charge==0 && tent.Power.Reserves.Count==0,"a cell never charges the door");

            BatteryBank();
        }

        static void BatteryBank()
        {
            var bank=Bank(2,3);
            bank.Step(3600,0,0,new HomePower.Load { Air=1 });
            Check(Close(bank.Of(1),2.5,1e-9) && Close(bank.Of(2),2.5,1e-9),"two batteries share a load");
            bank=Bank(1,0,1);
            bank.Set(K(0,0,2,2),false,.2);
            bank.Step(3600,2,0,Quietly);
            Check(Close(bank.Reserves[0].Charge,.2,1e-9) && Close(bank.Of(1),.96*(2-.3),1e-9),"a surplus charges the battery and leaves the old door charge alone");
            bank.Step(3600,300,0,Quietly);
            Check(bank.Of(1)==HomePower.Battery && bank.Now.Sun==300 && Close(bank.Produced,2+.3+(12-.96*1.7)/.96,1e-6),"full stores leave the rest in the panels");
            var cells=Bank(1,11.9);
            cells.Cells.Add(new FuelCell { Charge=0 });
            cells.Step(60,100,0,default);
            Check(cells.Cells[0].Charge is >1.4 and <2.41 && cells.Docking,"docked cells fill at the rate of the ship's dock once the battery is full");
            foreach(var (h,said) in new[]{(.02,"5 min"),(.74,"45 min"),(3.2,"3 h"),(47,"47 h"),(50,"2 days")}) Quiet(HomePower.About(h)==said,$"{h} h reads {HomePower.About(h)}");
            Check(true,"time is told the way a person would");
        }

        static void Ledgered()
        {
            var hill=new Hill();
            var ledger=Started(hill,out var site);
            HomeRefusal Fit(HomeKind kind,Vector3 at,HomeMount mount)
            {
                var spot=new HomeFitting { Kind=kind, Mount=mount };
                spot.Set(at,0);
                return ledger.Commit(new HomeEdit { Action=HomeAction.Place, Site=site.Id, Revision=site.Revision, Kind=kind, Spot=spot },hill,out _);
            }
            Check(Fit(HomeKind.Solar,new Vector3(0,-.4f,53.4f),HomeMount.Ground)==HomeRefusal.Far && Close(site.Lead(new Vector3(0,-.4f,53.4f),out var edge),51.9,.01) && Close(edge.z,1.5,.001),
                "a panel 52 m away is too far for its cable");
            Check(Fit(HomeKind.Solar,new Vector3(0,-.4f,41),HomeMount.Ground)==HomeRefusal.None && Fit(HomeKind.Turbine,new Vector3(1,-.4f,41),HomeMount.Ground)==HomeRefusal.Room &&
                Fit(HomeKind.Turbine,new Vector3(9,-.4f,20),HomeMount.Ground)==HomeRefusal.None && site.Power.Makers.Count==2,"within 40 m it stands, and nothing stands in it");
            Check(Fit(HomeKind.PowerPost,new Vector3(-9,-.4f,0),HomeMount.Ground)==HomeRefusal.None && Fit(HomeKind.PowerPost,new Vector3(-9,-.4f,9),HomeMount.Ground)==HomeRefusal.Single,"one post for one home");
            Do(ledger,hill,site,HomeKind.Wall,K(0,0,2,HomeShape.West));
            Do(ledger,hill,site,HomeKind.Roof,K(0,0,3));
            Check(Fit(HomeKind.Solar,Vector3.zero,HomeMount.Floor)==HomeRefusal.Sky && Fit(HomeKind.Battery,Vector3.zero,HomeMount.Floor)==HomeRefusal.None,"no sun panel under a roof, but a battery");
            Check(Fit(HomeKind.Solar,new Vector3(0,3,0),HomeMount.Floor)==HomeRefusal.None && Fit(HomeKind.Turbine,new Vector3(0,3,0),HomeMount.Floor)==HomeRefusal.Loose,"a panel stands on a roof, a turbine does not");
            Check(Do(ledger,hill,site,HomeKind.Deck,K(-3,0))==HomeRefusal.Room || Do(ledger,hill,site,HomeKind.Deck,K(-3,0))==HomeRefusal.Loose,"no deck goes over the post");
            Quiet(Do(ledger,hill,site,HomeKind.Deck,K(1,0))==HomeRefusal.None,"another deck");
            Check(Fit(HomeKind.Dock,new Vector3(3,0,0),HomeMount.Floor)==HomeRefusal.None && site.Has(HomeKind.Dock),"a dock");
            site.Find(HomeKind.Dock,out var dock);
            Check(HomeShape.Socket(dock.State)==0,"it takes the first two sockets");
            hill.Cells.Add(site.Slot(1));
            Check(Do(ledger,hill,site,HomeKind.None,0,0,HomeAction.Remove,0,dock.Id,HomeKind.Dock)==HomeRefusal.Cell,"and stays while a cell is in it");
            hill.Cells.Clear();
            var tents=new HomeLedger();
            tents.Provision(0);
            tents.Commit(new HomeEdit { Action=HomeAction.Bundle, Key=HomeShape.Origin, Anchor=Anchor(), Amount=2, Kind=HomeKind.FieldFloor },hill,out var tent);
            var door=tent.Parts[K(0,0,2,HomeShape.South)];
            Check(HomeShape.Socket(door.State)==15,"a shelter door has a socket of its own");
            hill.Cells.Add(tent.Slot(15));
            Check(Do(tents,hill,tent,HomeKind.None,K(0,0,3),0,HomeAction.Fold)==HomeRefusal.Cell && Do(tents,hill,tent,HomeKind.Door,door.Key)==HomeRefusal.Cell &&
                Do(tents,hill,tent,HomeKind.None,door.Key,HomePart.Open,HomeAction.SetState)==HomeRefusal.None && HomeShape.Socket(tent.Parts[door.Key].State)==15,
                "with a cell in it a shelter neither folds nor changes its door, and opening it loses no socket");
            var slide=new HomeField.Doorway();
            var open=tent.Parts[door.Key];
            Check(!open.Is(HomePart.AutoClose) && !slide.ShouldClose(open.Is(HomePart.AutoClose),false,600),
                "a shelter stays open for ten minutes with nobody near");
            var saved=Saved(HomeRecord.Capture(tents,0));
            Check(HomeRecord.Read(saved.Sites[0],0,out var back) && back.Parts[door.Key].State==open.State,
                "Continue leaves the shelter open");
            var setting=new HomeEdit { Action=HomeAction.SetState, Site=tent.Id, Key=door.Key, Peer=1,
                Amount=HomePart.AutoClose, State=HomePart.AutoClose };
            Check(tents.Commit(setting,hill,out _)==HomeRefusal.None && tent.Parts[door.Key].State==(open.State|HomePart.AutoClose),
                "a guest choosing Close behind me leaves the door open and its socket alone");
            var guest=new HomeSite();
            Check(HomeCode.Panels(guest,HomeCode.Panels(tent)) && guest.Parts[door.Key].State==tent.Parts[door.Key].State,
                "a joining guest sees the setting and the open door");
            Check(!slide.ShouldClose(true,false,1) && !slide.ShouldClose(true,true,600) && !slide.ShouldClose(true,false,1) &&
                slide.ShouldClose(true,false,1),"a pilot or builder in the doorway restarts the delay");
            var powered=tent.Power;
            var closer=tent.Parts[door.Key];
            powered.Set(door.Key,false,HomePower.Reserve);
            Check(Close(HomePower.Lighting(tent),HomePower.LampKW+HomePower.DoorKW,1e-9),"an automatic door draws power");
            powered.Step(1,0,0,new HomePower.Load { Lights=HomePower.Lighting(tent) });
            Check(powered.Closes(closer) && !powered.Closes(open),"with power only the door set to it closes by itself");
            powered.Set(door.Key,false,0);
            powered.Step(1,0,0,new HomePower.Load { Lights=HomePower.Lighting(tent) });
            Check(!powered.Closes(closer) && tent.Parts[door.Key].Is(HomePart.AutoClose),"without power it does not, and keeps its setting");
            slide.Step(true,false,false,powered.Live,.7f);
            Check(slide.Aperture>0 && slide.Aperture<1,"by hand the door takes longer to open");
            slide.Step(true,false,false,powered.Live,2);
            slide.Step(false,false,true,powered.Live,2);
            Check(slide.Aperture==1,"a person still holds the unpowered door open");
            slide.Step(false,false,false,powered.Live,2);
            Check(slide.Aperture==0,"by hand the clear door closes without power");
            tents.CloseBehind(tent,door.Key);
            Check(tent.Parts[door.Key].State==((open.State&~HomePart.Open)|HomePart.AutoClose),
                "the host closes the clear door and keeps its setting");
            hill.Cells.Clear();
            for(int i=0;i<7;i++) Quiet(Fit(HomeKind.Dock,new Vector3(3,0,0)+Vector3.forward*(20+i*2)+Vector3.down*.4f,HomeMount.Ground)==HomeRefusal.None,"eight docks");
            Check(Fit(HomeKind.Dock,new Vector3(12,-.4f,0),HomeMount.Ground)==HomeRefusal.Sockets,"sixteen sockets are the most for one home");
            var state=(byte)(HomePart.Flipped|HomePart.Open);
            for(int n=0;n<16;n++) Quiet(HomeShape.Socket(HomeShape.Socket(state,n))==n && (HomeShape.Socket(state,n)&7)==state,"a socket number leaves the other bits alone");
        }

        // Ten thousand steps with everything that can happen to a home.
        static void Law()
        {
            var random=new System.Random(4242);
            var site=new HomeSite { Id=1 };
            var ship=new PowerSupply();
            var spare=new List<FuelCell>();
            for(int i=0;i<4;i++) spare.Add(new FuelCell { Id=i+1, Charge=random.NextDouble()*4.8 });
            double start=ship.Charge, given=0, taken=0, moved=0, before=site.Power.Held, worst=0;
            ushort next=1;
            var lever=HomeLever.Off;
            int reloads=0;
            for(int i=0;i<10000;i++)
            {
                switch(random.Next(60))
                {
                    case 0: if(site.Power.Batteries.Count<5) { site.Fittings[next]=new HomeFitting { Id=next, Kind=HomeKind.Battery }; next++; site.Power.Follow(site); } break;
                    case 1: if(site.Power.Batteries.Count>1) { site.Fittings.Remove(site.Power.Batteries[random.Next(site.Power.Batteries.Count)].Id); site.Power.Follow(site); } break;
                    case 2: { ushort key=K(random.Next(3),0,2,2); if(!site.Parts.Remove(key)) site.Parts[key]=new HomePart(key,HomeKind.FieldDoor); site.Power.Follow(site); } break;
                    case 3: if(spare.Count>0) { var c=spare[0]; spare.RemoveAt(0); site.Power.Cells.Add(c); moved+=c.Charge; } break;
                    case 4: if(site.Power.Cells.Count>0) { var c=site.Power.Cells[0]; site.Power.Cells.RemoveAt(0); moved-=c.Charge; c.Charge=random.NextDouble()*4.8; spare.Add(c); } break;
                    case 5: lever=(HomeLever)random.Next(3); if(lever!=HomeLever.ToShip) site.Power.Unplug(); break;
                    case 6:
                        // Saved and loaded again. The line is not kept, as the ship had paid.
                        var bytes=HomeCode.Power(site);
                        var copy=new HomeSite { Id=1 };
                        foreach(var p in site.Parts) copy.Parts[p.Key]=p.Value;
                        foreach(var f in site.Fittings) copy.Fittings[f.Key]=f.Value;
                        copy.Power.Follow(copy);
                        HomeCode.Power(copy,bytes,5,6);
                        foreach(var b in site.Power.Batteries) Quiet(copy.Power.Of(b.Id)==b.Charge,"a save keeps every bit of a battery");
                        foreach(var b in site.Power.Reserves) Quiet(copy.Power.Reserves.Exists(o=>o.Id==b.Id && o.Charge==b.Charge),"and of a shelter door");
                        reloads++;
                        break;
                    case 7: site.Power.Step(double.NaN,1,1,Quietly); site.Power.Step(-5,1,1,Quietly); site.Power.Step(1,double.NaN,0,Quietly); site.Power.Book(double.NaN); break;
                }
                double dt=random.Next(5)==0?random.NextDouble()*1500:random.NextDouble()*.05;
                if(lever==HomeLever.FromShip) { double paid=ship.Give(site.Power.Want(dt)); given+=paid; site.Power.Book(paid); }
                double got=ship.Take(site.Power.Out);
                taken+=got;
                site.Power.Collect(got);
                var load=new HomePower.Load { Air=random.NextDouble()*3, Lights=random.NextDouble()*.2, Press=random.Next(3)*HomePower.PressKW };
                site.Power.Step(dt,random.Next(3)==0?0:random.NextDouble()*4,random.Next(3)==0?0:random.NextDouble()*3,load,lever,lever==HomeLever.ToShip?ship.Room:0);
                var w=site.Power;
                double error=w.Produced+w.Received-(w.Used+w.Given+w.Held-before-moved+w.Lost);
                worst=Math.Max(worst,Math.Abs(error));
                Quiet(worst<1e-6,$"energy law broken by {error} kWh at step {i}");
                Quiet(w.Stored>=-1e-9 && w.Stored<=w.Capacity+1e-9 && w.Line>=0 && w.Out>=0 && w.Share is >=0 and <=1,"no store runs below empty or over full");
                foreach(var c in w.Cells) Quiet(c.Charge is >=0 and <=FuelCell.Capacity,"nor does a cell");
                double aboard=start-given+taken-ship.Charge;
                Quiet(Math.Abs(aboard)<1e-6,"the ship pays for what it gives and keeps what it takes");
            }
            Check(given>1 && taken>1 && reloads>50,$"10,000 random steps keep the energy law within {worst:E1} kWh, with {given:F0} kWh out of a ship and {taken:F0} back");
        }

        // What a turbine makes on each world, from the weather itself, in the
        // belt of thirty degrees where ships land. The plan's figures left out
        // that the other worlds have thinner air, and that a brake that is on
        // stays on until the wind has dropped. With its assumptions they hold.
        static void Climate()
        {
            var random=new System.Random(7);
            var plan=new[]{.80,.37,.68,.43};
            for(int world=0;world<OceanWorld.PlanetCount;world++)
            {
                double sum=0, simple=0, speed=0, idle=0, clear=0, sky=0;
                int count=0;
                for(int run=0;run<1300;run++)
                {
                    double lat=random.NextDouble()-.5, lon=(2*random.NextDouble()-1)*Math.PI;
                    var at=new HomeSpot(world,lat*OceanWorld.RadiusOf(world),lon*OceanWorld.RadiusOf(world),20);
                    float from=(float)(random.NextDouble()*86400);
                    bool stopped=false;
                    for(int i=0;i<30;i++)
                    {
                        var s=new HomeSky(at,0,from+i*600);
                        if(world==OchreStorms.World && OchreStorms.Field(OceanWorld.Point(lat,lon)/(float)OceanWorld.Radius+Vector3.up,Vector3.forward,from+i*600).Hurricane>0) { stopped=false; continue; }
                        sum+=HomeSources.Wind(s,false,ref stopped,out _);
                        simple+=s.Speed>HomeSources.Brake?0:HomeSources.Rotor(s.Speed,1.225f);
                        if(stopped) idle++;
                        speed+=s.Speed;
                        count++;
                        if(s.Star.Direction.y<.3f) continue;
                        clear+=HomeSources.Sun(s.Star,s.Column,0,0,0,out _);
                        sky+=HomeSources.Sun(s.Star,s.Column,s.Cover,0,0,out _);
                    }
                }
                Debug.Log(FormattableString.Invariant($"WIND {OceanWorld.Name(world)} mean {sum/count:F3} kW, as planned {simple/count:F3} for {plan[world]:F2}, wind {speed/count:F1} m/s, stopped {100*idle/count:F0}%, cloud leaves {sky/Math.Max(1e-9,clear):F2} of the sun, density {1.225f*Squall.DensityFor(world,20):F3}"));
                Check(Math.Abs(simple/count-plan[world])<=.2*plan[world] && sum<=simple && sum>simple*.75,
                    FormattableString.Invariant($"a turbine on {OceanWorld.Name(world)} makes {sum/count:F2} kW on average, {simple/count:F2} without the thin air and the brake's patience"));
            }
            // The same answer whichever world the player is on.
            var spot=new HomeSpot(2,3000,-9000,12);
            int was=OceanWorld.World;
            OceanWorld.World=0;
            var here=new HomeSky(spot,500,7000);
            OceanWorld.World=1;
            var there=new HomeSky(spot,500,7000);
            OceanWorld.World=was;
            Check(here.Wind==there.Wind && here.Cover==there.Cover && here.Density==there.Density,"a home on another world has its own weather");
        }

        static void FurnacePower()
        {
            var hill=new Hill();
            var ledger=Built(hill,out var site);
            Check(Fit(ledger,hill,site,HomeKind.Furnace,Vector3.zero)==HomeRefusal.None,"an empty furnace for the power quest");
            var grid=site.Power;
            const int power=1<<(int)Quest.Power;
            bool Earned() => (ledger.Workshop&power)!=0;
            void Step(double sun)
            {
                grid.Step(1,sun,0,Quietly,site.Cable.Lever);
                Furnaces.Run(site,true,1);
            }
            site.Cable.Ship=0;
            site.Cable.Lever=HomeLever.FromShip;
            ledger.CheckPower(site);
            Check(!Earned(),"the plug alone earns nothing");
            Step(0);
            var flat=new PowerSupply();
            flat.Tick(3600*10,2000,false,0,0);
            grid.Book(flat.Give(grid.Want(1,.1)));
            Step(Quietly.Air);
            Check(!Earned() && HomeField.Cold(site),"a flat Swift and sunlight spent on air leave the coil cold");
            Step(0);
            grid.Book(new PowerSupply().Give(grid.Want(1,.1)));
            Step(0);
            Check(Earned() && !HomeField.Cold(site) && grid.Now.Heat==0,"Swift feeds an empty furnace before the first ore");
            site.Cable=HomeCable.Reeled;
            grid.Unplug();
            Step(Quietly.Air+Quietly.Lights);
            ledger.CheckWorkshop(site,restoring:true);
            Check(Earned() && HomeField.Cold(site),"a returning pilot keeps Power when only room loads are covered");

            var reading=new CrewHomes.PowerReading();
            reading.Read(site,0,0);
            var before=reading.Packet(grid);
            Step(Quietly.Air+Quietly.Lights+.0001);
            reading.Read(site,0,0);
            Check(!reading.Same(before,grid),"guests hear when even a small surplus reaches the coil");

            ledger.Workshop&=~power;
            grid.Batteries.Add(new HomePower.Store { Id=2, Charge=HomePower.Battery*HomePower.Keep });
            Step(Quietly.Air+Quietly.Lights);
            Check(!Earned() && HomeField.Cold(site),"the protected quarter cannot start a melt");
            grid.Set(2,true,4);
            Step(0);
            Check(Earned() && !HomeField.Cold(site) && grid.Now.Heat==0,"the bank above reserve powers an empty furnace");

            grid.Batteries.Clear();
            var tray=site.Lockers[1];
            tray.Add(Stuff.Lump(Matter.Graphite,.6f));
            tray.Add(Stuff.Lump(Matter.Iron,.9f));
            var load=Quietly;
            load.Heat=Furnaces.Load(site,1);
            grid.Step(1,load.Air+load.Lights+.5,0,load);
            Furnaces.Run(site,false,1);
            var state=Furnaces.Of(site,1).State;
            Check(!HomeField.Cold(site) && state.Done>0 && !state.Starved,"half a kilowatt really melts steel");
        }

        static void FurnaceDay()
        {
            ushort door=K(0,0,2,HomeShape.South);
            HomeSite Start()
            {
                var site=new HomeSite { Id=1, Anchor=Anchor(), Stock=73 };
                foreach(var p in Box(1,1).Values) site.Parts[p.Key]=p;
                site.Parts[door]=new HomePart(door,HomeKind.Door,HomePart.Open);
                for(ushort id=1;id<=2;id++)
                {
                    site.Fittings[id]=new HomeFitting { Id=id, Kind=HomeKind.Furnace };
                    site.Lockers[id]=new ItemStore(ItemStore.Locker);
                }
                site.Fittings[3]=new HomeFitting { Id=3, Kind=HomeKind.Battery };
                site.Fittings[4]=new HomeFitting { Id=4, Kind=HomeKind.Lamp, State=HomeFitting.On };
                HomeLedger.Settle(site);
                site.Power.Set(3,true,12);
                var tray=site.Lockers[1];
                for(int i=0;i<5;i++) tray.Add(Stuff.Lump(Matter.Iron,.6f));
                tray.Add(Stuff.Lump(Matter.Graphite,.6f));
                var oven=Furnaces.Of(site,1);
                oven.Run(tray,.04,false,false);
                Quiet(Close(oven.State.Done,.5,1e-6),"leave halfway through the first steel batch");
                site.Lockers[2].Add(Stuff.Lump(Matter.Copper,.6f));
                site.Clock(0,0);
                return site;
            }
            var watched=Start();
            var away=Start();
            void Watch(HomeSite site,double seconds)
            {
                site.Power.Step(seconds,0,0,HomePower.Idle(site));
                Furnaces.Run(site,true,seconds);
            }
            // Each 7.2 seconds buys half a steel batch. Only lights draw after that.
            for(int i=0;i<7;i++) Watch(watched,7.2);
            Watch(watched,SolarSystem.Period-7*7.2);
            away.Power.Settle(away,SolarSystem.Period,SolarSystem.Period);
            double lights=2*HomePower.PanelKW+HomePower.LampKW;
            Check(Close(away.Power.Stored,12-.28-.04,1e-6) &&
                Close(watched.Power.Stored+lights*SolarSystem.Period/3600,away.Power.Stored,1e-6),
                "one day costs the same heat, sleeping saves only the lamp and screens");
            foreach(var site in new[]{watched,away})
            {
                Watch(site,.1);
                var tray=site.Lockers[1];
                Check(site.Stock==73 && tray.Used==2 && tray.Holds(Stuff.Item(Matter.Iron))==1 &&
                    tray.Holds(Inventory.Tool.Steel)==8 && site.Lockers[2].Holds(Inventory.Tool.Wire)==1 &&
                    Furnaces.Of(site,1).State.Recipe==0 && Furnaces.Of(site,2).State.Recipe==0,
                    "both melts finish once, the fifth iron waits for graphite");
                Check(site.Parts[door].State==HomePart.Open && site.Fittings[4].State==HomeFitting.On &&
                    site.Power.PanelsPowered && Close(site.Power.Now.Lights,lights,1e-6),
                    "on return the door stays open and the lamp and screens light");
            }
        }

        static void Nights()
        {
            var ledger=new HomeLedger();
            var at=HomePower.Spot(new HomeSite { Anchor=Anchor() });
            double dusk=0;
            while(dusk<2*SolarSystem.Period && HomeNights.Dark(at,dusk)) dusk+=600;
            while(dusk<2*SolarSystem.Period && !HomeNights.Dark(at,dusk)) dusk+=600;
            double dawn=dusk;
            while(dawn<3*SolarSystem.Period && HomeNights.Dark(at,dawn)) dawn+=600;
            Check(dawn>dusk && dawn<3*SolarSystem.Period,"a local Vesper night");
            double start=dusk-3600, end=dawn+3600;
            HomeSite Site(bool air)
            {
                var site=new HomeSite { Id=1, Anchor=Anchor() };
                foreach(var p in Box(1,1).Values) site.Parts[p.Key]=p;
                site.Fittings[1]=new HomeFitting { Id=1, Kind=HomeKind.Printer };
                site.Fittings[2]=new HomeFitting { Id=2, Kind=HomeKind.Battery };
                if(air) site.Fittings[3]=new HomeFitting { Id=3, Kind=HomeKind.AirUnit };
                HomeLedger.Settle(site);
                site.Power.Set(2,true,12);
                site.Air.Rooms[0].Celsius=20;
                site.Clock(start,start);
                return site;
            }
            foreach(bool air in new[]{false,true})
            {
                var live=Site(air);
                var away=Site(air);
                float runoff=0;
                double previous=BinarySystem.Time;
                try
                {
                    for(double t=start+60;t<=end;t+=60)
                    {
                        BinarySystem.Reset(t);
                        var sky=new HomeSky(at,t,(float)t);
                        HomeField.Produce(ledger,live,sky,HomePower.Idle(live),60,0,60,ref runoff);
                        live.Clock(t,t);
                    }
                }
                finally { BinarySystem.Reset(previous); }
                away.Power.Settle(away,end,end);
                var a=live.Nights.Finished;
                var b=away.Nights.Finished;
                Debug.Log($"HOME night air={air} attended {a.LowKWh:F4} kWh {a.LowCelsius:F3} C off={a.HeatingOff}, settled {b.LowKWh:F4} kWh {b.LowCelsius:F3} C off={b.HeatingOff}");
                Check(a.Recorded && b.Recorded && !a.Partial && !b.Partial && a.HasHall && b.HasHall &&
                    !a.ShipFed && !b.ShipFed && b.HeatingOff && !away.Nights.Running.Recorded,"one finished night with no ship");
                if(!air) Check(Close(a.LowKWh,b.LowKWh,.03) && Close(a.LowCelsius,b.LowCelsius,1) && a.HeatingOff,
                    "same printer load within 0.03 kWh and 1 C");
                else Check(!a.HeatingOff && a.LowKWh<b.LowKWh,"the attended air unit draws power, the sleeping unit stays off");
            }
            var hill=new Hill();
            var book=Started(hill,out var home);
            home.Nights.Record(home,start,start+60,false,0);
            home.Nights.Record(home,start+60,dusk,true,0);
            home.Nights.Record(home,dusk+30,dusk+60,true,0);
            Check(home.Nights.Running.Partial,"a missing step marks a known sunset partial");
            home.Nights=default;
            home.Clock(dusk,dusk);
            home.Power.Book(.01);
            home.Power.Step(60,0,0,Quietly);
            home.Nights.Record(home,dusk,dusk+60,true,0);
            home.Clock(dusk+60,dusk+60);
            var saved=Saved(HomeRecord.Capture(book,0));
            HomeRecord.Restore(saved,book,0,hill);
            var back=book.Sites[0];
            Check(back.Nights.Running.Partial && back.Nights.Running.ShipFed && !back.Nights.Running.HasHall,
                "starting at night keeps a partial record and real ship feed across Continue");
            back.Nights.Record(back,dawn,dawn+60,false,0);
            Check(!back.Nights.Running.Recorded && back.Nights.Finished.Partial,"a missing night cannot become a complete one");
            saved.Sites[0].Nights=default;
            HomeRecord.Restore(saved,book,0,hill);
            Check(!book.Sites[0].Nights.Observed,"old homes start without readings");
        }

        static void ServerHour()
        {
            using var crew=new CrewSession(null);
            var suit=Inventory.Tool.FieldSuit;
            HomeSite Hour(bool watched)
            {
                var hill=new Hill();
                var ledger=Built(hill,out var site);
                Quiet(Fit(ledger,hill,site,HomeKind.Furnace,Vector3.zero)==HomeRefusal.None &&
                    Fit(ledger,hill,site,HomeKind.Printer,new Vector3(3,0,0))==HomeRefusal.None &&
                    Fit(ledger,hill,site,HomeKind.Battery,new Vector3(3,0,3))==HomeRefusal.None,"server workshop");
                site.Fittings[4]=new HomeFitting { Id=4, Kind=HomeKind.OilTank, OilGrams=750 };
                site.Fittings[5]=new HomeFitting { Id=5, Kind=HomeKind.AirUnit };
                site.Fittings[6]=new HomeFitting { Id=6, Kind=HomeKind.Solar, Mount=HomeMount.Ground };
                site.Fittings[7]=new HomeFitting { Id=7, Kind=HomeKind.Charger, Mount=HomeMount.Ground, State=HomeFitting.OneBay };
                site.Crews[7]=new RobotCrew(7,true);
                var builder=site.Crews[7].Units[0];
                builder.Charge=.75f;
                HomeLedger.Settle(site);
                site.Power.Set(3,true,6);
                Furnaces.Of(site,1).Busy(site.Lockers[1],true); // The pilot fills a previously empty hopper.
                site.Lockers[1].Add(Stuff.Item(Matter.Quartz));
                var tray=site.Lockers[2];
                tray.Put(Inventory.Tool.Steel,2,-1);
                tray.Put(Inventory.Tool.Wire,2,-1);
                tray.Put(Inventory.Tool.Carbon,8,-1);
                tray.Add(Inventory.Tool.Glass);
                Quiet(ledger.Commit(new HomeEdit { Action=HomeAction.Print, Site=site.Id, Revision=site.Revision,
                    Fitting=2, State=(byte)Print.Row(suit) },hill,out _,new ItemStore(ItemStore.Pack))==HomeRefusal.None,"order awaits glass");
                site.Clock(0,120);
                var server=new CrewHomes.ServerWorld(crew,ledger);
                var last=new CrewHomes.Told();
                if(watched)
                    for(int i=1;i<=14400;i++)
                    {
                        server.Builders(ledger,site,.1f);
                        server.Builders(ledger,site,.1f);
                        server.Builders(ledger,site,.05f);
                        server.Advance(site,last,i*.25,120+i*.25,1,0);
                        if(i==240) Quiet(Close(builder.Charge,.875,1e-4),"one minute of charging billed once");
                    }
                else
                {
                    server.Advance(site,last,3600,3720,64,0);
                    Quiet(site.Epoch==16 && Close(builder.Charge,.75+16.0/480,1e-4),"approach charges only the replayed seconds");
                    const int limit=CrewHomes.ServerWorld.ReplayLimit;
                    for(int left=14400-64;left>0;left-=limit)
                        server.Advance(site,last,3600,3720,limit,0);
                }
                return site;
            }
            var near=Hour(true);
            var far=Hour(false);
            Check(far.Epoch==near.Epoch && far.Epoch==3600 && far.Weather==near.Weather &&
                far.Lockers[1].Empty && near.Lockers[1].Empty && far.Lockers[2].Used==1 && near.Lockers[2].Used==1 &&
                far.Lockers[2].Holds(suit)==1 && near.Lockers[2].Holds(suit)==1 &&
                far.Fittings[4].OilGrams==750 && near.Fittings[4].OilGrams==750 && far.Stock==near.Stock &&
                far.Crews[7].Units[0].Charge==1 && near.Crews[7].Units[0].Charge==1 &&
                far.Power.Used==near.Power.Used && far.Power.Stored==near.Power.Stored && far.Air.Rooms[0].Celsius==near.Air.Rooms[0].Celsius &&
                far.Air.Rooms[0].Oxygen==near.Air.Rooms[0].Oxygen,
                "one server hour watched or away ends with one suit, a full robot and identical stores, air and heat");
        }

        // Three hundred homes, each with one paid order, nobody near any of them.
        static void WaitingOrders()
        {
            const float Tick=1f/30;
            (int steps,int searches,int started) Minute(List<HomeSite> sites,Hill hill,bool doze)
            {
                int steps=0;
                hill.Searches=0;
                for(int tick=1;tick<=1800;tick++)
                    foreach(var site in sites)
                    {
                        HomeLedger.Seek(site,hill,Tick);
                        if(tick%15!=0) continue;
                        // Two quarter seconds are due. This is the old rule or the new one.
                        if(!doze || CrewHomes.ServerWorld.Awake(site,false))
                            for(int i=0;i<2;i++,steps++)
                            {
                                site.Power.Step(.25,0,0,default);
                                site.Power.ServerChargers(site,.25f);
                            }
                    }
                int started=0;
                foreach(var site in sites) if(site.WorkingOn(K(0,0,1,1))!=null && !site.Queued.HasValue) started++;
                return (steps,hill.Searches,started);
            }
            List<HomeSite> Homes(float charge)
            {
                var sites=new List<HomeSite>();
                for(ushort n=1;n<=300;n++)
                {
                    var site=new HomeSite { Id=n };
                    var frame=new HomePart(K(0,0,1,1),HomeKind.Wall,HomePart.Frame);
                    site.Parts[frame.Key]=frame;
                    site.Fittings[1]=new HomeFitting { Id=1, Kind=HomeKind.Charger, Mount=HomeMount.Ground, State=HomeFitting.OneBay };
                    site.Fittings[2]=new HomeFitting { Id=2, Kind=HomeKind.PowerPost, Mount=HomeMount.Ground };
                    site.Crews[1]=new RobotCrew(1,true);
                    site.Crews[1].Units[0].Charge=charge;
                    site.Orders.Add(frame);
                    sites.Add(site);
                }
                return sites;
            }

            var hill=new Hill { Lane=false };
            var old=Minute(Homes(1),hill,false);
            var homes=Homes(1);
            var now=Minute(homes,hill,true);
            Check(old.steps==72000 && now.steps==0 && now.searches<=1200 && now.searches*20<old.searches,
                $"300 homes with a blocked way: {old.steps} power steps and {old.searches} searches a minute before, {now.steps} and {now.searches} now");
            Check(homes.TrueForAll(s=>s.Dozing && s.Orders.Count==1 && s.Barred[s.Orders[0].Key]==HomeRefusal.Lane),"each keeps its paid order and the reason");
            hill.Lane=true;
            CrewHomes.ServerWorld.Awake(homes[0],true);
            HomeLedger.Seek(homes[0],hill,Tick);
            Check(!homes[0].Queued.HasValue && homes[0].Crews[1].Units[0].Out && CrewHomes.ServerWorld.Awake(homes[0],false),
                "a pilot who comes near starts it at once, and the home stays awake while the robot is out");
            Check(Minute(homes,hill,true).started==300,"a way that clears with nobody near starts every other one within a minute");

            homes=Homes(0);
            old=Minute(Homes(0),hill,false);
            now=Minute(homes,hill,true);
            Check(old.steps==72000 && now.steps==0 && now.started==0,$"300 flat robots without power: {old.steps} power steps a minute before, {now.steps} now");
            // A battery arrives with a pilot, who leaves again at once.
            foreach(var site in homes)
            {
                site.Fittings[3]=new HomeFitting { Id=3, Kind=HomeKind.Battery };
                site.Power.Follow(site);
                site.Power.Set(3,true,6);
            }
            int minutes=0;
            while(minutes<10 && Minute(homes,hill,true).started<300) minutes++;
            Check(minutes is >=6 and <10,$"with a charged battery every robot fills up and starts its order after {minutes} minutes");
        }

        static void Absence()
        {
            double worst=0, spent=0;
            long bytes=0;
            for(int run=0;run<12;run++)
            {
                HomeSite Site()
                {
                    var site=new HomeSite { Id=1, Anchor=new HomeAnchor { World=run%4, East=run*41000-200000, North=run*90000-500000, Level=14 } };
                    foreach(var p in Box(2,2).Values) site.Parts[p.Key]=p;
                    site.Fittings[1]=new HomeFitting { Id=1, Kind=HomeKind.Solar, Mount=HomeMount.Ground };
                    site.Fittings[2]=new HomeFitting { Id=2, Kind=HomeKind.Turbine, Mount=HomeMount.Ground };
                    for(ushort i=3;i<6;i++) site.Fittings[i]=new HomeFitting { Id=i, Kind=HomeKind.Battery };
                    var unit=new HomeFitting { Id=6, Kind=HomeKind.AirUnit };
                    site.Fittings[6]=unit;
                    HomeLedger.Settle(site);
                    for(ushort i=3;i<6;i++) site.Power.Set(i,true,4);
                    site.Clock(3000*run,40000+7000*run);
                    return site;
                }
                var quick=Site();
                var slow=Site();
                double end=quick.Epoch+36000, sky=quick.Weather+36000;
                quick.Power.Settle(quick,quick.Epoch+1,quick.Weather+1);
                slow.Power.Settle(slow,slow.Epoch+1,slow.Weather+1);
                long from=GC.GetAllocatedBytesForCurrentThread();
                var watch=System.Diagnostics.Stopwatch.StartNew();
                quick.Power.Settle(quick,end,sky);
                spent=Math.Max(spent,watch.Elapsed.TotalMilliseconds);
                bytes=Math.Max(bytes,GC.GetAllocatedBytesForCurrentThread()-from);
                for(int i=1;i<=600;i++) slow.Power.Settle(slow,end-36000+i*60,sky-36000+i*60);
                double off=Math.Abs(quick.Power.Stored-slow.Power.Stored)/slow.Power.Capacity;
                worst=Math.Max(worst,off);
                Quiet(off<.05,$"run {run}: {quick.Power.Stored:F2} kWh in 64 steps, {slow.Power.Stored:F2} in 600");
                Quiet(quick.Epoch==end && quick.Weather==sky,"both clocks arrive");
            }
            Check(worst<.05 && bytes==0,$"ten hours in 64 steps end within {100*worst:F1} percent of steps of a minute, in {spent:F2} ms and with {bytes} bytes");
            var bare=new HomeSite { Id=1, Anchor=Anchor() };
            foreach(var p in Box(1,1).Values) bare.Parts[p.Key]=p;
            bare.Fittings[1]=new HomeFitting { Id=1, Kind=HomeKind.AirUnit };
            HomeLedger.Settle(bare);
            bare.Air.Set(bare.Rooms[0].Id,101,92);
            bare.Clock(0,0);
            Check(bare.Power.Settle(bare,1e6,1e6)<.01f && bare.Air.Rooms[0].Oxygen==92,"an empty home keeps the air of its closed rooms");
            bare.Clock(500,500);
            bare.Power.Settle(bare,100,100);
            Check(bare.Epoch==100,"a clock that went back is simply set");
        }

        static void Cable()
        {
            var hill=new Hill();
            var ledger=Started(hill,out var site);
            var spot=new HomeFitting { Kind=HomeKind.PowerPost, Mount=HomeMount.Ground };
            spot.Set(new Vector3(6,-.4f,0),0);
            ledger.Commit(new HomeEdit { Action=HomeAction.Place, Site=site.Id, Revision=site.Revision, Kind=HomeKind.PowerPost, Spot=spot },hill,out _);
            HomeRefusal Ask(CableAsk ask,int peer=0,int ship=0,HomeLever lever=HomeLever.Off,HomeLever seen=HomeLever.Off) => ledger.Commit(new HomeEdit
                { Action=HomeAction.Cable, Peer=peer, Site=site.Id, Revision=0, Amount=(int)ask|ship<<2, State=(byte)lever, FoundState=(byte)seen },hill,out _);
            Check(Ask(CableAsk.Connect)==HomeRefusal.Changed && Ask(CableAsk.Take)==HomeRefusal.None && site.Cable.Carrier==0 && Ask(CableAsk.Take,1)==HomeRefusal.Changed,"one pair of hands takes the plug");
            hill.Port=false;
            Check(Ask(CableAsk.Connect,0,0,HomeLever.FromShip)==HomeRefusal.Reach && Ask(CableAsk.Connect,1)==HomeRefusal.Changed,"it only goes into a port within reach");
            hill.Port=true;
            var feet=new Vector3(9,-.4f,3);
            site.Cable.Spot=feet;
            Check(Ask(CableAsk.Connect,0,0,HomeLever.FromShip)==HomeRefusal.None && site.Cable.Ship==0 && site.Cable.Carrier==-1 && site.Cable.Lever==HomeLever.FromShip,"and feeds the home at once");
            Check(Ask(CableAsk.Lever,1,0,HomeLever.Off,HomeLever.ToShip)==HomeRefusal.Changed && Ask(CableAsk.Lever,1,0,HomeLever.ToShip,HomeLever.FromShip)==HomeRefusal.None,"a lever that somebody moved first is not moved again");
            Check(Do(ledger,hill,site,HomeKind.None,0,0,HomeAction.Remove,0,1,HomeKind.PowerPost)==HomeRefusal.Plugged,"the post stays while its cable is out");
            ledger.Release(site,CableEnd.Left);
            Check(site.Cable.Lies && !site.Cable.Plugged && site.Cable.Carrier==-1 && site.Cable.Count==1 && site.Cable.Spot==feet,
                "a ship leaving before Watch drops the plug where it was carried");
            Check(Ask(CableAsk.Stow)==HomeRefusal.None && site.Cable.Free && Ask(CableAsk.Stow)==HomeRefusal.Changed,"the loose cable reels in once");
            Check(Ask(CableAsk.Take,1)==HomeRefusal.None && Ask(CableAsk.Connect,1,0,HomeLever.FromShip)==HomeRefusal.None,
                "a guest plugs into the host ship");
            var resumed=new HomeLedger();
            HomeRecord.Restore(Saved(HomeRecord.Capture(ledger,0)),resumed,0,hill);
            Check(resumed.Find(site.Id).Cable.Ship==0,"the ship stays connected regardless of who carried the cable");
            Check(Ask(CableAsk.Take,1)==HomeRefusal.None && Ask(CableAsk.Connect,1,1,HomeLever.FromShip)==HomeRefusal.None,
                "the guest moves the plug to their own ship");
            site.Cable.GuestPilot="guest";
            site.Cable.Spot=feet;
            HomeRecord.Restore(Saved(HomeRecord.Capture(ledger,0)),resumed,0,hill);
            var home=resumed.Find(site.Id);
            Check(home.Cable.Lies && !home.Cable.Plugged && home.Cable.GuestPilot=="guest" && home.Cable.Spot==feet,
                "the absent ship cannot power the home or claim the host socket");
            resumed.ReturnShip(home,2,feet);
            Check(home.Cable.Ship==2 && !home.Cable.Lies && home.Cable.Lever==HomeLever.FromShip,
                "the returning guest feeds the home with the same lever setting");
            resumed.WaitForShip(home);
            Check(home.Cable.Lies && home.Cable.GuestPilot=="guest","leaving before the host saves keeps the same connection");
            ChargeShip();
        }

        static void ChargeShip()
        {
            // Down to a quarter and no further.
            var bank=Bank(2,12);
            var ship=new PowerSupply();
            ship.Tick(3600*10,2000,false,0,0);
            Check(!ship.Live,"a flat ship");
            bank.Step(1,0,0,default,HomeLever.ToShip,ship.Room);
            bank.Collect(ship.Take(bank.Out));
            Check(ship.Live && ship.Charge is >.024 and <.026,"comes alive from the home at 90 kW");
            for(int i=0;i<7200;i++) { bank.Step(1,0,0,Quietly,HomeLever.ToShip,ship.Room); bank.Collect(ship.Take(bank.Out)); }
            Check(bank.Of(1) is >2 and <3.0001 && ship.Charge is >17 and <18.1,"the home keeps a quarter for itself");
            Check(ship.Give(99)==0 || ship.ServiceBudget==0,"a pack below one percent gives nothing");
            var full=new PowerSupply();
            full.Give(1);
            full.Tick(60,5,false,0,0);
            Check(full.Draw is >64.9f and <65.1f,"what the cable draws shows on the ship's own bus");
        }

        static void StoredMelt()
        {
            var hill=new Hill();
            var ledger=Built(hill,out var site);
            Check(Fit(ledger,hill,site,HomeKind.Furnace,Vector3.zero)==HomeRefusal.None,"a furnace for two melts");
            var steel=Stuff.Item(Substance.Steel);
            var tray=site.Lockers[1];
            tray.Add(Stuff.Lump(Matter.Graphite,.6f));
            tray.Add(Stuff.Lump(Matter.Iron,.9f));
            Furnaces.Of(site,1).Run(tray,1,false,false);
            Check(tray.Holds(steel)==2,"the first melt leaves part of a bar");
            tray.Clear();
            Check(ledger.Commit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id, Revision=site.Revision,
                Fitting=1, Found=HomeKind.Furnace },hill,out _)==HomeRefusal.None,"put the furnace away");
            var saved=Saved(HomeRecord.Capture(ledger,0));
            HomeRecord.Restore(saved,ledger,0,hill);
            site=ledger.Sites[0];
            Check(Fit(ledger,hill,site,HomeKind.Furnace,Vector3.zero)==HomeRefusal.None,"place it after Continue");
            tray=site.Lockers[1];
            tray.Add(Stuff.Lump(Matter.Iron,.9f));
            Furnaces.Of(site,1).Run(tray,1,false,false);
            Check(tray.Holds(steel)==3 && ledger.StoredPots.Count==0,"the second melt uses the remaining graphite and finishes the extra bar once");
        }

        static void PrintOrders()
        {
            var hill=new Hill();
            var ledger=Built(hill,out var site);
            Check(Fit(ledger,hill,site,HomeKind.Furnace,Vector3.zero)==HomeRefusal.None &&
                Fit(ledger,hill,site,HomeKind.Printer,new Vector3(3,0,0))==HomeRefusal.None &&
                Fit(ledger,hill,site,HomeKind.Battery,new Vector3(3,0,3))==HomeRefusal.None,"powered print line");
            site.Power.Set(3,true,6);
            site.Clock(0,0);
            var suit=Inventory.Tool.FieldSuit;
            var pack=new ItemStore(ItemStore.Pack);
            byte row=(byte)Print.Row(suit);
            bool Order(byte seen,byte next) => ledger.Commit(new HomeEdit { Action=HomeAction.Print, Site=site.Id,
                Revision=site.Revision, Fitting=2, FoundState=seen, State=next },hill,out _,pack)==HomeRefusal.None;
            var store=site.Lockers[2];
            store.Put(Inventory.Tool.Steel,2,-1);
            Check(!Order(0,255) && Order(0,row) && !Order(0,row),"one valid order per printer");
            site.Power.Settle(site,600,600);
            Check(site.Printers[2].State.Done==0 && store.Holds(suit)==0 && store.Holds(Inventory.Tool.Steel)==2,
                "an impossible order waits without taking a bar");
            Check(Order(row,0) && !Order(row,0) && store.Holds(Inventory.Tool.Steel)==2,"cancel is free and cannot repeat");
            var cancelled=HomeRecord.Capture(ledger,0).Sites[0];
            Check(cancelled.Prints==null && HomeRecord.Read(cancelled,0,out var idle) && idle.Printers.Count==0 &&
                idle.Lockers[2].Holds(Inventory.Tool.Steel)==2,"a home without order data keeps its bars and starts idle");
            store.Put(Inventory.Tool.Wire,2,-1);
            store.Put(Inventory.Tool.Carbon,8,-1);
            store.Add(Inventory.Tool.Glass);
            Check(Order(0,row),"order again without glass");
            void Continue()
            {
                var record=JsonUtility.FromJson<HomeRecord>(JsonUtility.ToJson(HomeRecord.Capture(ledger,0)));
                ledger=new HomeLedger();
                HomeRecord.Restore(record,ledger,0,hill);
                site=ledger.Sites[0];
                store=site.Lockers[2];
            }
            Continue();
            Check(site.Printers[2].State.Recipe==row && site.Printers[2].State.Waiting &&
                store.Free(Print.Table[row-1].Makes)>=0 && Benches.Shortfall(store,site.Printers[2].State) is { Kg:1, Glass:1 },
                "Continue remembers the order and the exact shortage");
            site.Lockers[1].Add(Stuff.Item(Matter.Quartz));
            site.Power.Settle(site,660,660);
            site.Power.Settle(site,664,664);
            float made=site.Printers[2].State.Done;
            Check(!Order(row,0) && made>0 && made<1,"the last bar starts the printer unattended");
            Continue();
            Check(Close(site.Printers[2].State.Done,made,.00001),"Continue keeps the layers");
            site.Power.Settle(site,784,784);
            Check(store.Holds(suit)==1 && store.Holds(Inventory.Tool.Steel)==0 && store.Holds(Inventory.Tool.Wire)==0 &&
                site.Printers[2].State.Finished && store.Used==1,"ore to one finished suit, paid once");
        }

        // The last lumps are in the pot and the tray looks empty. Nothing may go with the furnace.
        static void TakenDownHot()
        {
            var hill=new Hill();
            var ledger=Built(hill,out var site);
            Check(Fit(ledger,hill,site,HomeKind.Furnace,Vector3.zero)==HomeRefusal.None,"a furnace to take down");
            var iron=Stuff.Item(Matter.Iron);
            var graphite=Stuff.Item(Matter.Graphite);
            var tray=site.Lockers[1];
            var oven=Furnaces.Of(site,1);
            HomeRefusal Down() => ledger.Commit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id, Revision=site.Revision,
                Fitting=1, Found=HomeKind.Furnace },hill,out _);
            tray.Add(Stuff.Lump(Matter.Iron,.9f));
            tray.Add(Stuff.Lump(Matter.Graphite,.6f));
            oven.Run(tray,.04,false,false);
            Check(tray.Empty && oven.State.Done is >.4f and <.6f,"half a melt with an empty tray");
            oven.Run(tray,0,true,false);
            Check(Down()==HomeRefusal.LockerFull && site.Has(HomeKind.Furnace) && oven.State.Recipe==0 && !oven.State.Running &&
                tray.Holds(iron)==1 && tray.Holds(graphite)==1 && Close(tray.Spent(iron),.9,.0001),
                "without power the same lumps come back out of the pot, with their grade");
            Check(Down()==HomeRefusal.LockerFull && tray.Holds(iron)==1 && tray.Holds(graphite)==1,"asking twice gives nothing twice");
            tray.Take(iron);
            tray.Take(graphite);
            Check(Down()==HomeRefusal.None && !site.Has(HomeKind.Furnace) && site.Furnaces.Count==0,"an empty furnace comes down");
        }

        static void Deliveries()
        {
            var hill=new Hill();
            var ledger=Built(hill,out var site);
            Check(Fit(ledger,hill,site,HomeKind.Furnace,Vector3.zero)==HomeRefusal.None &&
                Fit(ledger,hill,site,HomeKind.Printer,new Vector3(3,0,0))==HomeRefusal.None,"a furnace and a printer stand on one grid");
            var steel=Stuff.Item(Substance.Steel);
            var glass=Stuff.Item(Substance.Glass);
            var tray=site.Lockers[1];
            var printer=site.Lockers[2];
            void Step(double seconds,double sun)
            {
                site.Power.Step(seconds,sun,0,HomePower.Idle(site));
                Furnaces.Run(site,true,seconds);
            }
            tray.Put(steel,6,Furnace.Half);
            printer.Put(glass,printer.Fits(glass),0);
            Step(8,1);
            Check(tray.Holds(steel)==6 && printer.Holds(steel)==0,"a full printer leaves the bars in the furnace");
            printer.Clear();
            double kg=tray.Kg;
            Step(1,1);
            Check(printer.Empty,"no backlog bursts into an empty printer");
            Step(1,1);
            Check(printer.Holds(steel)==1 && tray.Kg+printer.Kg==kg,"one bar in two seconds, without changing the weight");
            site.Power.Book(HomePower.PanelKW/3600);
            Step(1,0);
            site.Power.Unplug();
            Step(30,0);
            Check(printer.Holds(steel)==1 && tray.Holds(steel)==5,"a cut supply stops the next bar in the tray");
            Check(Fit(ledger,hill,site,HomeKind.Printer,new Vector3(0,0,3))==HomeRefusal.None,"a second printer fits");
            Step(3,1);
            Check(site.Lockers[3].Holds(steel)==1,"the lighter printer takes the next bar");
            var record=JsonUtility.FromJson<HomeRecord>(JsonUtility.ToJson(HomeRecord.Capture(ledger,0)));
            var copy=new HomeLedger();
            HomeRecord.Restore(record,copy,0,hill);
            site=copy.Sites[0];
            tray=site.Lockers[1];
            printer=site.Lockers[2];
            var second=site.Lockers[3];
            Check(tray.Holds(steel)==4 && tray.Kg+printer.Kg+second.Kg==kg,"Continue mid-delivery keeps every kilogram");
            Step(10,1);
            Check(tray.Empty && printer.Holds(steel)==3 && second.Holds(steel)==3 && printer.Kg+second.Kg==kg,"two printers share the bars once");
            Check(Fit(copy,hill,site,HomeKind.Battery,new Vector3(3,0,3))==HomeRefusal.None,"a battery feeds the unattended home");
            site.Power.Set(4,true,6);
            tray.Add(Stuff.Item(Matter.Quartz));
            site.Clock(0,0);
            site.Power.Settle(site,60,60);
            Check(tray.Empty && printer.Holds(glass)+second.Holds(glass)>0,"ore goes in and the finished glass reaches a printer unattended");
        }

        static void Guests()
        {
            var site=new HomeSite { Id=3 };
            site.Fittings[1]=new HomeFitting { Id=1, Kind=HomeKind.Battery };
            site.Power.Follow(site);
            site.Power.Set(1,true,6);
            site.Power.Step(1,.5,.7,new HomePower.Load { Air=.25, Press=1.5 });
            var record=CrewHomes.State(site,12.5,3.25);
            Check(record.Length==74,$"the state of a home is {record.Length} bytes");
            Check(BitConverter.ToSingle(record,60)==.95f && BitConverter.ToSingle(record,64)==1.75f,
                "guests get the actual press draw and the full demand");
            HomeSite Pair()
            {
                var home=new HomeSite { Id=4 };
                foreach(ushort id in new ushort[]{1,2}) home.Fittings[id]=new HomeFitting { Id=id, Kind=HomeKind.Battery };
                home.Power.Follow(home);
                return home;
            }
            HomeSite host=Pair(), guest=Pair();
            host.Power.Set(1,true,HomePower.Battery);
            guest.Power.Level(guest,host.Power.Charges(),0);
            Check(guest.Power.Of(1)==HomePower.Battery && guest.Power.Of(2)==0,"a guest reads a full and an empty battery apart");
            var reading=new CrewHomes.PowerReading();
            string Meter(double kWh) => $"{100*kWh/HomePower.Battery:0}% {kWh:0.0}";
            foreach(double boundary in new[]{5.46,5.45,.00001})
            {
                host.Power.Set(1,true,boundary-.00001);
                host.Power.Set(2,true,boundary+.00001);
                reading.Read(host,0,0);
                var previous=reading.Packet(host.Power);
                Check(reading.Same(previous,host.Power),"unchanged battery readings need no packet");
                var charges=host.Power.Charges();
                guest.Power.Level(guest,charges,0);
                foreach(ushort id in new ushort[]{1,2})
                    Check(Meter(host.Power.Of(id))==Meter(guest.Power.Of(id)) && (host.Power.Of(id)>0)==(guest.Power.Of(id)>0),
                        $"guest charge agrees on both sides of {boundary} kWh");
                Check(!HomePower.SameCharge(BitConverter.ToUInt16(charges,2),BitConverter.ToUInt16(charges,HomePower.ChargeBytes+2)),
                    $"send a meter change across {boundary} kWh");
                // Keep the total charge fixed so only the individual readings can trigger a send.
                host.Power.Set(1,true,boundary+.00001);
                host.Power.Set(2,true,boundary-.00001);
                reading.Read(host,0,0);
                Check(!reading.Same(previous,host.Power),$"a guest needs a new packet across {boundary} kWh");
            }
            var moved=CrewHomes.Moved(301,9,1.5,.5,100);
            using var r=new BinaryReader(new MemoryStream(moved));
            Check(r.ReadByte()==(byte)CrewHomes.Kind.Moved && r.ReadUInt16()==301 && r.ReadByte()==9 && r.ReadDouble()==1.5 && r.ReadDouble()==.5 && r.ReadDouble()==100,"a ship reports totals, never steps");
            var edit=new HomeEdit { Action=HomeAction.Cable, Site=3, Amount=(int)CableAsk.Connect|5<<2, State=(byte)HomeLever.FromShip };
            using var wire=new BinaryReader(new MemoryStream(CrewHomes.Encode(edit)));
            wire.ReadByte();
            Check(CrewHomes.Decode(wire,out var got) && got.Equals(edit),"an ask about the cable crosses the wire");
        }

        static void Line()
        {
            // A guest's ship on a line that loses, repeats and holds back every
            // third word, and is cut in the middle.
            var random=new System.Random(99);
            HomeLink there=new(), here=new();
            var up=new List<(double given,double taken,double room)>();
            var down=new List<(double sent,double want)>();
            var pack=new PowerSupply();
            pack.Tick(3600,1200,false,0,0);
            var home=Bank(3,2);
            double paid=0, booked=0, came=0, start=pack.Charge, held=home.Held;
            for(int i=0;i<20000;i++)
            {
                const double dt=.05;
                bool cut=i is >9000 and <11000, feeding=i<8000 || i>14000;
                var lever=feeding?HomeLever.FromShip:HomeLever.ToShip;
                if(feeding) { double gave=pack.Give(Math.Clamp(there.Want,0,90)*dt/3600); there.Given+=gave; paid+=gave; }
                double got=pack.Take(there.Due);
                there.Taken+=got;
                came+=got;
                home.Step(dt,0,0,new HomePower.Load { Air=1.5 },lever,here.Free);
                if(i%10==0) up.Add((there.Given,there.Taken,pack.Room));
                if(i%20==0)
                {
                    here.Sent+=home.Out;
                    home.Collect(home.Out);
                    down.Add((here.Sent,feeding?home.Want(1)*3600:0));
                }
                if(cut) { up.Clear(); down.Clear(); continue; }
                while(up.Count>0 && random.Next(3)>0)
                {
                    int k=random.Next(up.Count);
                    double moved=here.Book(up[k].given,up[k].taken,up[k].room,.5);
                    booked+=moved;
                    home.Book(moved);
                    if(random.Next(4)>0) up.RemoveAt(k);
                }
                while(down.Count>0 && random.Next(3)>0)
                {
                    int k=random.Next(down.Count);
                    there.Hear(down[k].sent,down[k].want);
                    if(random.Next(4)>0) down.RemoveAt(k);
                }
                Quiet(booked<=paid+1e-9 && came<=here.Sent+1e-9,"energy appears on a bad line");
            }
            double world=pack.Charge+home.Held+home.Used+home.Lost+(paid-booked)+(here.Sent-came)-start-held;
            Check(booked>1 && came>.05 && booked<=paid && came<=here.Sent && Math.Abs(world)<1e-6,$"over a bad line {paid:F2} kWh leave a guest's ship and {booked:F2} arrive, {here.Sent:F2} go back and {came:F2} arrive, and none appears");
        }
    }
}

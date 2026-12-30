using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The panel by the door: the name of the home, its air, and what comes in,
    // lies in store and goes out. E cycles through sources, ship and forecast.
    internal sealed class HomeBoard : IDisposable
    {
        static readonly Color Pale=CabinLight.Porcelain, Soft=CabinLight.Rain, Good=CabinLight.Sounding, Warn=CabinLight.Cabin, Bad=CabinLight.Flare, Rule=CabinLight.Rule;
        readonly Expedition game;
        readonly Material ink;
        readonly Font type;
        Panel face;
        string shown;
        HomeSite site;
        internal int Page { get; private set; }
        internal const int Pages=4;
        HomeForecast forecast;
        int revision;
        float started;
        internal void Next() { Page=(Page+1)%Pages; shown=null; forecast=null; }
        // What the panel says, for the checks.
        internal string Line { get; private set; }="";

        internal HomeBoard(Expedition game)
        {
            this.game=game;
            type=game.avionics.Typeface;
            ink=new Material(game.avionics.Graphics);
            Font.textureRebuilt+=Rebuilt;
        }

        sealed class Thermometer
        {
            internal Panel Face;
            internal HomeAir.Gas Room;
            internal double Sample;
            internal float Since;
            internal int Readings;
            internal string Trend, Reading;
            internal bool Celsius;
        }

        readonly List<Thermometer> meters=new();

        void Rebuilt(Font font)
        {
            if(font!=type) return;
            shown=null;
            // The atlas moved. Every mesh using the old glyph positions is stale.
            foreach(var dial in heaters) dial.Stale=true;
        }

        Panel NewFace(string name)
        {
            var mount=new GameObject(name).transform;
            mount.SetParent(game.weather.transform.parent,false);
            return new Panel(mount,type,ink);
        }

        // Where the glass of each lies, a hair in front of the models in HomeSteel and home.py.
        static Vector3 Glass(HomeKind kind) => kind switch
        {
            HomeKind.Heater or HomeKind.Cooler=>new(0,-.242f,.2245f), HomeKind.Thermometer=>new(0,0,.0345f), _=>new(0,0,.0315f)
        };

        static readonly Color Warmth=new(1,.80f,.52f), Cold=new(.60f,.84f,1);

        // Seven bars a digit. Reads from the next room, through the glass.
        static void Digits(Panel panel,float x,float y,string text,float tall,float width,Color tint)
        {
            const string known="0123456789-°CFOPEN";
            ReadOnlySpan<byte> bars=new byte[]{ 0x3f,0x06,0x5b,0x4f,0x66,0x6d,0x7d,0x07,0x7f,0x6f,0x40,0x63,0x39,0x71,0x3f,0x73,0x79,0x37 };
            text=text.Replace(" ","");
            float step=tall*.72f, scale=Min(1,width/(step*text.Length));
            tall*=scale; step*=scale;
            float half=tall*.25f, thick=tall*.09f, gap=thick*.6f;
            x-=step*(text.Length-1)/2;
            foreach(char c in text)
            {
                int i=known.IndexOf(c), lit=i<0?0:bars[i];
                void Level(int bit,float up) { if((lit>>bit&1)!=0) panel.Bar(x-half+gap,y+up,2*(half-gap),thick,tint); }
                void Post(int bit,float side,float low) { if((lit>>bit&1)!=0) panel.Line(new(x+side*half,y+low+gap),new(x+side*half,y+low+tall/2-gap),thick,tint); }
                Level(0,tall/2); Level(6,0); Level(3,-tall/2);
                Post(1,1,0); Post(5,-1,0); Post(2,1,-tall/2); Post(4,-1,-tall/2);
                x+=step;
            }
        }

        static void Place(Panel panel,HomeField.View view,in HomeFitting plate)
        {
            if(!panel.Mount.gameObject.activeSelf) panel.Mount.gameObject.SetActive(true);
            var turn=view.Root.rotation*plate.Rotation;
            panel.Mount.SetPositionAndRotation(view.Root.TransformPoint(plate.Position)+turn*Glass(plate.Kind),turn*Quaternion.Euler(0,180,0));
        }

        string Heat(double c) => game.Settings.Heat((float)c*1.8f+32);

        void Read(int index,HomeField.View view,in HomeFitting plate)
        {
            if(index==meters.Count) meters.Add(new Thermometer { Face=NewFace("Room thermometer") });
            var meter=meters[index];
            var display=meter.Face;
            Place(display,view,plate);
            var room=view.Site.Facing(plate);
            bool fresh=room!=null && room.Readings!=meter.Readings && Time.time-meter.Since>=1;
            if(room==meter.Room && !fresh && meter.Reading!=null && meter.Celsius==game.Settings.celsius) return;
            meter.Celsius=game.Settings.celsius;
            // A new plan replaces the gas. Never compare temperatures across rooms.
            if(room!=meter.Room || fresh)
            {
                double change=(room?.Celsius??0)-meter.Sample;
                // Crew snapshots resolve hundredths of a degree. Ignore a single rounding step.
                meter.Trend=room!=meter.Room?null:change<-.015?"FALLING":change>.015?"RISING":"STEADY";
                meter.Room=room;
                meter.Sample=room?.Celsius??0;
                meter.Readings=room?.Readings??0;
                meter.Since=Time.time;
            }
            string reading=room==null?"OPEN":Heat(room.Celsius);
            string key=reading+meter.Trend+(room?.Cooling==true?"C":"");
            if(key==meter.Reading) return;
            meter.Reading=key;
            var tint=room==null?Warn:room.Cooling?Cold:Warmth;
            Digits(display,-12,0,reading,68,196,tint);
            // An arrow while it rises or falls, nothing while it holds.
            int way=meter.Trend=="RISING"?1:meter.Trend=="FALLING"?-1:0;
            if(way!=0) foreach(int side in new[]{-1,1}) display.Line(new(108+side*11,-7*way),new(108,7*way),5,tint);
            display.Present();
        }

        public void Dispose()
        {
            Font.textureRebuilt-=Rebuilt;
            StopTyping();
            foreach(var meter in meters)
            {
                meter.Face.Dispose();
                if(meter.Face.Mount) UnityEngine.Object.Destroy(meter.Face.Mount.gameObject);
            }
            foreach(var dial in heaters)
            {
                dial.Face.Dispose();
                if(dial.Face.Mount) UnityEngine.Object.Destroy(dial.Face.Mount.gameObject);
            }
            face?.Dispose();
            if(face!=null && face.Mount) UnityEngine.Object.Destroy(face.Mount.gameObject);
            UnityEngine.Object.Destroy(ink);
        }

        sealed class Dial
        {
            internal Panel Face;
            internal HomeAir.Gas Room;
            internal double Last;
            internal float Next;
            internal bool Stale, Outside;
            internal string Trend;
        }
        readonly List<Dial> heaters=new();

        string Deadline(HomeSite home,HomeAir.Gas room,double outside)
        {
            double seconds=home.Air.SecondsToLimit(room,outside,home.Power.Share,home.Power.HeaterShare);
            string limit=Heat(room.Limit);
            if(seconds==0) return "At or below "+limit;
            return double.IsInfinity(seconds)?$"Above {limit} for {HomeAir.Horizon/60} min":$"{limit} in {Math.Ceiling(seconds)} s";
        }

        // Remember a fault only while this pilot is here. A return, including
        // to a home kept running by a cable or another pilot, warns afresh.
        Dictionary<(HomeSite,ushort),string> faults=new(), current=new();
        float nextWarning;
        void HeatWarnings()
        {
            if(Time.unscaledTime<nextWarning || game.AtTitle || game.Paused) return;
            nextWarning=Time.unscaledTime+.25f;
            current.Clear();
            bool sent=false;
            foreach(var v in game.Home.Near)
            {
                if(!v.Awake) break;
                // A parked ship can keep the view awake after its pilot has walked away.
                if(game.Outside && (v.Root.position-game.transform.position).sqrMagnitude>HomeField.Solid*HomeField.Solid) continue;
                var home=v.Site;
                double? outside=null;
                foreach(var f in home.Fittings.Values)
                {
                    if(f.Kind!=HomeKind.Heater || f.State==0) continue;
                    var room=home.Facing(f);
                    if(room!=null && room.Heater!=f.Id) continue;
                    outside??=HomePower.Outside(home,BinarySystem.Time);
                    string fault=room==null?"Room open":room.HeatFault(outside.Value,home.Power.HeaterShare);
                    if(fault==null) continue;
                    var key=(home,f.Id);
                    current[key]=fault;
                    if(sent || faults.TryGetValue(key,out var last) && last==fault) continue;
                    string name=home.Name.Length>0?home.Name:"Wall heater";
                    string time=room==null?"Close the room":Deadline(home,room,outside.Value);
                    game.CrewNotice($"{name}    {fault}    {time}");
                    sent=true;
                }
            }
            (faults,current)=(current,faults);
        }

        void Heaters()
        {
            int used=0;
            foreach(var v in game.Home.Near)
            {
                if(!v.Awake || v.Distance>70) break;
                foreach(var f in v.Site.Fittings.Values)
                {
                    if(f.Kind is not (HomeKind.Heater or HomeKind.Cooler)) continue;
                    var at=v.Root.TransformPoint(f.Position);
                    if((at-game.eyes.transform.position).sqrMagnitude>14*14) continue;
                    if(used==heaters.Count) heaters.Add(new Dial { Face=NewFace("Room climate") });
                    var dial=heaters[used++];
                    var panel=dial.Face;
                    var room=v.Site.Facing(f);
                    bool cooling=f.Kind==HomeKind.Cooler;
                    bool outside=cooling && Vector3.Dot(game.eyes.transform.position-at,v.Root.rotation*f.Rotation*Vector3.forward)<0;
                    Place(panel,v,outside?f.Outlet:f);
                    dial.Stale|=dial.Outside!=outside;
                    dial.Outside=outside;
                    if(dial.Room!=room || Time.unscaledTime>=dial.Next || dial.Trend==null)
                    {
                        double delta=room!=null && dial.Room==room?room.Celsius-dial.Last:0;
                        dial.Trend=delta>.01?"Rising":delta<-.01?"Falling":"Steady";
                        dial.Room=room;
                        dial.Last=room?.Celsius??0;
                        dial.Next=Time.unscaledTime+.5f;
                    }
                    else if(!dial.Stale) continue;
                    type.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 °.-/",64);
                    ink.mainTexture=type.material.mainTexture;
                    dial.Stale=false;
                    var power=v.Site.Power;
                    bool active=room!=null && room.Heater==f.Id && room.Target>0;
                    double ambient=active?HomePower.Outside(v.Site,BinarySystem.Time):0;
                    string fault=active?room.HeatFault(ambient,power.HeaterShare):null;
                    string state=room==null?"Close the room":room.Heater!=f.Id?"Second unit idle":
                        room.Target==0?"Off":fault??dial.Trend;
                    bool warn=fault!=null || room==null && f.State!=0;
                    var accent=cooling?Cold:Warmth;
                    Digits(panel,-255,0,room==null?"OPEN":Heat(room.Celsius),56,176,accent);
                    panel.Line(new(-150,-36),new(-150,36),2,Rule);
                    panel.Text(-134,10,outside?"Heat outlet":room==null || room.Target==0?cooling?"Cooler":"Heater":"Set "+Heat(room.Target),30,Pale,false,200);
                    panel.Text(-134,-32,state,24,warn?Bad:Soft,false,200);
                    if(active)
                    {
                        var spot=HomePower.Spot(v.Site);
                        var day=WorldClimate.DayAt(spot.World,spot.Latitude,spot.Longitude,spot.Height,BinarySystem.Time);
                        double kw=room.Demand(day.Now,0)*power.HeaterShare;
                        panel.Text(86,10,KW(kw)+" kW",30,accent,false,250);
                        if(cooling) panel.Text(86,-32,$"Heat out {KW(room.Exhaust(kw))} kW",24,Soft,false,250);
                        else if(warn) panel.Text(86,-32,Deadline(v.Site,room,ambient),24,Bad,false,250);
                        else panel.Text(86,-32,$"Night est. {room.Night(day):0.0} kWh",24,Soft,false,250);
                    }
                    panel.Present();
                }
            }
            for(int i=used;i<heaters.Count;i++)
                if(heaters[i].Face.Mount.gameObject.activeSelf) heaters[i].Face.Mount.gameObject.SetActive(false);
        }

        // One panel stands in every home, so one face serves the nearest.
        internal void Draw()
        {
            HeatWarnings();
            Heaters();
            HomeField.View near=null;
            HomeFitting plate=default;
            int count=0;
            foreach(var v in game.Home.Near)
            {
                if(!v.Awake || v.Distance>70) break;
                foreach(var f in v.Site.Fittings.Values)
                {
                    if(f.Kind is not (HomeKind.Panel or HomeKind.Thermometer)) continue;
                    if((v.Root.TransformPoint(f.Position)-game.eyes.transform.position).sqrMagnitude>=14*14) continue;
                    if(f.Kind==HomeKind.Thermometer) Read(count++,v,f);
                    else if(near==null) { near=v; plate=f; }
                }
            }
            for(int i=count;i<meters.Count;i++)
            {
                var meter=meters[i];
                if(!meter.Face.Mount.gameObject.activeSelf) break;
                meter.Face.Mount.gameObject.SetActive(false);
                meter.Room=null;
                meter.Trend=meter.Reading=null;
            }
            if(near==null) { forecast=null; if(face!=null && face.Mount.gameObject.activeSelf) face.Mount.gameObject.SetActive(false); return; }
            face??=NewFace("Home panel text");
            Place(face,near,plate);
            if(Page==3)
            {
                if(forecast==null || site!=near.Site || revision!=near.Site.Revision || Time.time-started>60)
                {
                    forecast=new HomeForecast(near.Site,BinarySystem.Time,game.weather.Airflow.Seconds);
                    revision=near.Site.Revision;
                    started=Time.time;
                    shown=null;
                }
                if(!forecast.Ready)
                {
                    forecast.Advance();
                    if(forecast.Ready) shown=null;
                }
            }
            site=near.Site;
            var room=site.Facing(plate);
            string state=State(room,site.Power.Share,near.Open.Good,out string figures,out var tint);
            // An open room most often waits for somebody to close its frames.
            if(room==null && site.Waiting(out _) is >0 and int frames) figures=$"{frames} frame{(frames==1?" waits":"s wait")}      {site.Owed.Words} to close";
            string name=typing==site && tagId==null?text+(Repeat(Time.unscaledTime,1)<.55f?"_":" "):site.Name.Length>0?site.Name:"Unnamed home";
            var power=site.Power;
            bool cabled=site.Cable.Plugged;
            Line=power.Sentence(site.Cable.Lever,cabled);
            string air=room==null?"AIR":"AIR   "+Heat(room.Celsius);
            string key=FormattableString.Invariant($"{air}{Page}{name}{state}{figures}{Line}{power.Percent}{power.Stored:0.0}{Sum(power.Now)}{(int)site.Cable.Lever}{cabled}");
            if(Page>0) key+=$"{near.Sky.Speed:0}{Time.time:0}";
            if(key==shown) return;
            shown=key;
            type.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 °.-'_%/,",64);
            ink.mainTexture=type.material.mainTexture;
            face.Text(-160,88,name,21,Pale,false,262);
            for(int i=0;i<Pages;i++) face.Circle(new Vector2(158-(Pages-1-i)*14,95),1.6f,3.2f,i==Page?Pale:Rule);
            face.Bar(-160,79,320,1.2f,Rule);
            if(Page==0) Main(state,figures,tint,air);
            else if(Page==1) Sources(near);
            else if(Page==2) Ship();
            else WithoutShip();
            face.Present();
        }

        static string Sum(in HomePower.Flow f) => FormattableString.Invariant($"{f.Sun:0.00}{f.Wind:0.00}{f.Ship:0.0}{f.Air:0.00}{f.Lights:0.00}{f.Charging:0.00}{f.Draining:0.00}");
        internal static string KW(double kw) => Math.Abs(kw)<9.95?$"{kw:0.00}":$"{kw:0.0}";

        // In on the left, the store in the middle, out on the right, and one
        // sentence for anybody who does not read numbers.
        void Main(string state,string figures,Color tint,string air)
        {
            var power=site.Power;
            var now=power.Now;
            face.Text(-160,58,state,14,tint,false,150);
            face.Text(4,59.5f,figures,10.5f,Soft,false,156);
            face.Bar(-160,49,320,1.2f,Rule);
            float level=power.Full;
            bool falling=power.Trend<-HomePower.Still;
            var glow=power.Capacity<=0?Soft:level<.10f && !(power.Trend>HomePower.Still)?Bad:falling?Warn:Good;
            const float top=36, low=-58, half=46;
            ReactorPanel.Gauge(face,-half,(top+low)/2,half*2,top-low,Soft);
            face.Bar(-9,top+4,18,5,Soft);
            float height=(top-low-6)*level;
            if(height>.5f) face.Bar(-half+3,low+3+height/2,half*2-6,height,new Color(glow.r*.34f,glow.g*.34f,glow.b*.34f));
            face.Text(0,-9,power.Capacity>0?power.Percent+"%":"NONE",27,Pale,true,84);
            if(power.Capacity>0) face.Text(0,-29,$"{power.Stored:0.0} of {power.Capacity:0.0} kWh",9.5f,Pale,true,84);
            void Flow(float y,string name,double kw,bool into,bool left)
            {
                float text=left?-160:88;
                bool live=Math.Abs(kw)>=.005;
                face.Text(text,y+8,name,9.5f,Soft,false,72);
                face.Text(text,y-9,live?KW(Math.Abs(kw))+" kW":"0",14.5f,live?Pale:Soft,false,72);
                if(!live) return;
                // The line is as thick as the flow. A tenth of a kilowatt still shows.
                float wide=Clamp(1.1f+2.1f*Log(1+(float)Math.Abs(kw)*3),1.1f,9);
                float a=left?-88:half+3, b=left?-half-3:84;
                var colour=into?Good:Warn;
                face.Bar(a+(into==left?0:5),y,b-a-5,wide,colour);
                float tip=into==left?b:a, back=into==left?-7:7;
                face.Line(new Vector2(tip+back,y+4+wide*.4f),new Vector2(tip,y),1.8f,colour);
                face.Line(new Vector2(tip+back,y-4-wide*.4f),new Vector2(tip,y),1.8f,colour);
            }
            Flow(27,"SUN",now.Sun,true,true);
            Flow(-10,"WIND",now.Wind,true,true);
            Flow(-47,"SHIP",now.Ship,now.Ship>=0,true);
            Flow(27,air,now.Air,false,false);
            Flow(-10,"LIGHTS",now.Lights,false,false);
            Flow(-47,"CHARGING",now.Charging,false,false);
            face.Bar(-160,-72,320,1.2f,Rule);
            face.Text(-160,-94,Line,16,glow==Soft?Pale:glow,false,320);
        }

        // Every source with the reason for what it gives.
        void Sources(HomeField.View near)
        {
            float y=60;
            int solar=0, rotor=0, more=0;
            foreach(ushort id in site.Power.Makers)
            {
                if(!site.Fittings.TryGetValue(id,out var f)) continue;
                bool sun=f.Kind!=HomeKind.Turbine, hidden=(f.State&HomeFitting.Shade)!=0, stopped=(f.State&HomeFitting.Stopped)!=0;
                int number=sun?++solar:++rotor;
                if(y<-52) { more++; continue; }
                HomeReason why;
                float kw=sun?HomeSources.Solar(near.Sky,f,out why):HomeSources.Wind(near.Sky,hidden,ref stopped,out why,site.Power.Room(id));
                Row($"{(f.Kind==HomeKind.SolarArray?"Array":sun?"Solar":"Turbine")} {number}",kw,HomeSources.Explain(why,near.Sky.Speed*(hidden && !sun?HomeSources.Lee:1)));
            }
            if(solar+rotor==0) { face.Text(-160,y,"No sun panel and no turbine yet",13,Soft,false,320); y-=21; }
            if(site.Power.Presses>0 && y>=-52)
            {
                double work=site.Power.Now.Press;
                Row("Press",work,site.Stock>=HomeLedger.Heap?"Yard is full":work>.005?$"makes {work*HomePower.Pressing:0} kg/h":site.Power.Makers.Count==0?"Needs sun or wind":"Waits for the battery");
            }
            if(site.Has(HomeKind.Printer) && y>=-52)
                Row(site.Has(HomeKind.Furnace)?"Machines":"Printer",site.Power.Now.Heat,site.Power.Now.Heat>.005?"Working":Furnaces.Load(site)>0?"Needs power":"Idle");
            else if(site.Has(HomeKind.Furnace) && y>=-52)
            {
                double heat=site.Power.Now.Heat;
                Row("Furnace",heat,heat>=.9*Furnace.KW?"Melts at full heat":heat>=Furnace.Least?$"Melts. Could take {Furnace.KW:0}":heat>.005?"Almost no power":"Cold");
            }
            if(more>0) face.Text(-160,-62,$"and {more} more",11,Soft);
            face.Bar(-160,-72,320,1.2f,Rule);
            y=-94;
            var cable=site.Cable;
            Row("Ship",Math.Abs(site.Power.Now.Ship),!site.Has(HomeKind.PowerPost)?"No power post":!cable.Plugged?"Cable off":Lever(cable.Lever));

            void Row(string name,double kw,string reason)
            {
                face.Text(-160,y,name,13,Pale,false,92);
                face.Text(-62,y,KW(kw)+" kW",13,kw>.004?Good:Soft,false,70);
                face.Text(16,y,reason,12,Soft,false,144);
                y-=21;
            }
        }

        internal static string Lever(HomeLever lever) => lever switch { HomeLever.FromShip=>"Charges home", HomeLever.ToShip=>"Home charges it", _=>"Charging is off" };

        void WithoutShip()
        {
            var f=forecast;
            face.Text(-160,49,"WITHOUT SHIP",16,Pale,false,130);
            face.Text(-20,50,f.Occupied?"One person, workshop idle":"No sealed air, workshop idle",11,Soft,false,180);
            face.Bar(-160,36,320,1.2f,Rule);
            if(!f.Ready)
            {
                face.Text(-160,-10,"Estimating one local day and night",14,Soft,false,320);
                return;
            }
            face.Text(-160,2,$"{f.Stored:0.0} kWh stored, est. low {f.Low:0.0} kWh over {f.Duration/3600:0.#} h",14,Pale,false,320);
            string result=f.Cause==null?$"Lasts the day and {f.Night/3600:0.#} h of night":
                (f.ShortAt<60?"Short now":$"Short in {f.ShortAt/3600:0.##} h")+". "+f.Cause;
            face.Text(-160,-36,result,16,f.Cause==null?Good:Warn,false,320);
        }

        void Ship()
        {
            var cable=site.Cable;
            bool own=cable.Plugged && cable.Ship==game.FreightPeer && game.Crew?.Visiting!=true;
            face.Text(-160,54,cable.Plugged?"Connected":"No ship connected",16,cable.Plugged?Good:Soft,false,190);
            if(cable.Plugged) face.Text(100,55,Lever(cable.Lever).ToUpperInvariant(),11,Pale,true,112);
            void Row(float y,string name,string value,Color tint)
            {
                face.Text(-160,y,name,11,Soft,false,110);
                face.Text(20,y-1,value,14,tint,false,140);
            }
            double kw=site.Power.Now.Ship;
            Row(24,kw<-.05?"TO SHIP":"FROM SHIP",KW(Math.Abs(kw))+" kW",Math.Abs(kw)>.05?Good:Soft);
            Row(-2,"SHIP PACK",own?$"{game.Power.Percent:0}%":"-",own?Pale:Soft);
            Row(-28,"REACTOR",own?game.Power.Reactor?.Enabled==true?"On":"Off":"-",own?Pale:Soft);
            face.Text(-160,-56,"ISOTOPE FUEL",11,Soft,false,110);
            ReactorPanel.Gauge(face,-50,-52,62,10,Soft);
            face.Text(22,-56,"NOT IN USE",11,Soft,false,130);
            face.Bar(-160,-72,320,1.2f,Rule);
            int kg=own?game.RepairKg:0;
            face.Text(-160,-93,own && kg>0?$"Hull {game.damage.Integrity:0}%. F mends the ship, {kg} of {site.Stock:N0} kg":
                own?"Ship is sound. Stock here mends it":cable.Plugged?"The lever is on the power post":"Bring the cable from the power post",12.5f,own && kg>0?kg<=site.Stock?Good:Warn:Soft,false,320);
        }

        static string State(HomeAir.Gas gas,float share,bool fresh,out string figures,out Color tint)
        {
            figures="";
            tint=Warn;
            if(gas==null) return "Room is open";
            float oxygen=(float)gas.Oxygen, pressure=(float)gas.Pressure;
            figures=$"Air {FloorToInt(oxygen)}%      {pressure:0} kPa      {gas.Cells} {(gas.Cells==1?"cell":"cells")}";
            if(gas.Exposed && !fresh) return "Door open. Losing air";
            if(OutsideAir.Breathable(oxygen,pressure,bare:false))
            {
                tint=Good;
                return gas.Exposed?"Door open. Good air outside":gas.Pumping && oxygen<98?"Breathable. Still filling":"Breathable";
            }
            bool canStayOpen=OutsideAir.Breathable(oxygen,pressure,bare:true);
            if(gas.Pumping && gas.Units>0 && share>0)
            {
                string status=canStayOpen?"Breathable":"Filling";
                return $"{status}. Visors open in {Math.Ceiling(gas.SecondsToOpen(share)):0} s";
            }
            if(canStayOpen) return $"Breathable. Visors open at {OutsideAir.Ample}%";
            if(gas.Exposed) return "Door open. Taking in air";
            return gas.Units>0?"Closed. Needs power":"Closed. Needs an air unit";
        }

        // Typing. Every key belongs to the text until Enter or Esc.
        HomeSite typing;
        string text="";
        internal bool Typing => typing!=null;
        internal string Text => text;

        internal void StartTyping(HomeSite home)
        {
            StopTyping();
            typing=home;
            text=home.Name;
            // A controller cannot type, so there is a name to keep.
            if(text.Length==0 && game.Hands.OnPad) text=game.Home.Ledger.Sites.Count>1?$"Home {game.Home.Ledger.Sites.Count}":"Home";
            Hands.Listen(Typed);
        }

        string tagId,firstTag;
        ushort tagFitting;
        internal string TagLine => tagId==null?null:
            $"Cellarer {(firstTag==null?"A":"B")}    {text}_      Enter   {(firstTag==null?"Next":"Save")}     Esc   Cancel";

        internal void StartTags(HomeSite home,FounderCargo pair)
        {
            StartTyping(home);
            tagId=pair.bed.id;
            tagFitting=pair.fitting;
            text=pair.first??"";
        }

        void StopTyping()
        {
            Hands.Ignore(Typed);
            typing=null;
            tagId=firstTag=null;
            shown=null;
        }

        void Typed(char c)
        {
            if(game.Reading || typing==null) return;
            if(tagId!=null)
            {
                if(text.Length<FounderCargo.Letters && ChatText.Allowed(c)) text+=c;
            }
            else if(HomeLedger.Typed(c) && text.Length<HomeSite.NameLimit) text+=c;
        }

        // True while the keyboard is taken.
        internal bool Handle(Hands k)
        {
            if(typing==null) return false;
            if(k==null || game.Lost || game.Home.Ledger.Find(typing.Id)!=typing) { StopTyping(); return false; }
            if(k.Down(Act.Erase) && text.Length>0) text=text[..^1];
            if(k.Down(Act.Menu)) StopTyping();
            else if(k.Down(Act.Enter))
            {
                if(tagId!=null)
                {
                    if(firstTag==null && game.FounderCases.TryGetValue(tagId,out var pair))
                    {
                        firstTag=FounderCargo.Tag(text);
                        text=pair.second??"";
                        return true;
                    }
                    game.TagFounders(tagId,typing.Id,tagFitting,firstTag,text);
                    StopTyping();
                    return true;
                }
                var home=typing;
                StopTyping();
                var no=game.Home.Submit(new HomeEdit { Action=HomeAction.Name, Site=home.Id, Revision=home.Revision, Name=text });
                if(no!=HomeRefusal.None) game.CrewNotice(HomeLedger.Explain(no));
                else game.SwitchSound(true);
            }
            return true;
        }
    }

    public sealed partial class Expedition
    {
        internal HomeField Home { get; private set; }
        internal Hearing.Passage Passage => Home?.Passage ?? Hearing.Passage.Open;
        internal HomeBuild Build { get; private set; }
        internal HomeBoard Board { get; private set; }
        HomeField.View homeView;
        bool atWire;
        HomeShipOrder.Request? wireRequest;
        ushort homeKey, homeFitting;
        bool warnedAboutAir;
        (ushort charger,int robot) robot; // The one that the eye rests on, and whether it lies on its side.
        bool tipped;
        const float HomeReach=2.45f;

        void StartHome()
        {
            Home=new HomeField(this);
            Build=new HomeBuild(this);
            Board=new HomeBoard(this);
            if(!Home.Ledger.Provisioned(FreightPeer)) Home.Ledger.Provision(FreightPeer);
        }

        readonly HomeRaySurvey shutterSurvey=new();

        // The sight line ends on a door, a locker, a lamp or the panel.
        bool AimHome(Ray ray)
        {
            homeView=null;
            atWire=false;
            wireRequest=null;
            homeKey=homeFitting=0;
            portShip=-1;
            atPlug=false;
            if(Home==null || !Outside) return false;
            bool solid=Physics.Raycast(ray,out var hit,HomeReach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            float reach=solid?hit.distance:HomeReach;
            HomeField.View view=null;
            ushort key=0, fitting=0;
            if(solid && Home.Struck(hit,out var found,out key,out fitting)) view=found;
            tipped=false;
            if(solid && Home.Robotic(hit.collider,out var crew,out robot) && crew!=null)
            {
                Prompt=Home.About(crew,robot.charger,robot.robot,out tipped) ?? "";
                if(tipped) { homeView=crew; focus=Use.Home; }
                return true;
            }
            if(Home.AimMount(ray,reach,out homeView,out homeFitting,out int mount))
            {
                var station=HomeShipOrder.Stations[mount];
                var order=homeView.Site.Ships[homeFitting];
                atWire=true;
                focus=Use.Home;
                if(order.Stage!=station.stage) Prompt=order.Next;
                else if(Full || Home.Ledger.CarryingCable(FreightPeer)) Prompt="Hands full";
                else
                {
                    wireRequest=station.request;
                    Prompt="E   Fit "+station.name;
                }
                return true;
            }
            if(Home.AimWire(ray,reach,out var yard,out var id,out bool aft))
            {
                var ship=yard.Site.Ships[id];
                homeView=yard;
                homeFitting=id;
                focus=Use.Home;
                if(ship.Stage>=HomeShipOrder.Step.Engines) Prompt=ship.Next;
                else if(ship.Carrier==FreightPeer)
                {
                    wireRequest=aft?HomeShipOrder.Request.Connect:HomeShipOrder.Request.Stow;
                    Prompt=aft?"E   Connect Dray wiring":"E   Stow Dray wiring";
                }
                else if(ship.Carrier>=0) Prompt="A crewmate has the Dray cable";
                else if(aft) Prompt="Bring the Dray cable from the port hatch";
                else if(Full || Home.Ledger.CarryingCable(FreightPeer)) Prompt="Hands full";
                else { wireRequest=HomeShipOrder.Request.Take; Prompt="E   Take Dray cable to the aft socket"; }
                atWire=true;
                return true;
            }
            if(Build.Small(ray,reach,ref view,ref fitting)) key=0;
            if(Home.AimPlug(ray,reach,out var lying))
            {
                atPlug=true;
                homeView=lying;
                focus=Use.Home;
                Prompt=Full?"Hands full":"E   Take the ship cable";
                return true;
            }
            if(Home.AimPort(ray,out portShip)) { view=null; key=fitting=0; return AimShipPort(); }
            // The glazed shell shares one fitting id. Only the door takes a press.
            if(fitting!=0 && view!=null && view.Site.Fittings.TryGetValue(fitting,out var load) &&
                load.Kind==HomeKind.Greenhouse && load.State!=Greenhouse.Frame)
            {
                var local=view.Site.DrayPose(load).inverse.MultiplyPoint3x4(view.Root.InverseTransformPoint(hit.point));
                if(local.z> -2.75f || Mathf.Abs(local.x)>1.25f || local.y<.25f || local.y>2.6f)
                {
                    fitting=0;
                    view=null;
                }
            }
            // An open doorway has nothing to touch. Meet its opening instead.
            if(fitting==0 && !(view!=null && view.Site.Parts.TryGetValue(key,out var struck) && HomeShape.Doorway(struck.Kind)))
                foreach(var v in Home.Near)
                {
                    if(!v.Awake || !v.Root || v.Distance>70) break;
                    foreach(var d in v.Doors)
                    {
                        if(d.Aperture<=0) continue;
                        var back=d.Pose.inverse*Matrix4x4.TRS(v.Root.position,v.Root.rotation,Vector3.one).inverse;
                        var local=new Ray(back.MultiplyPoint3x4(ray.origin),back.MultiplyVector(ray.direction));
                        if(new Bounds(new Vector3(0,1.05f,0),new Vector3(1,2.1f,.12f)).IntersectRay(local,out float gap) && gap>0 && gap<reach) { view=v; key=d.Key; fitting=d.Fitting; }
                    }
                }
            if(view==null) return false;
            string prompt=null;
            if(fitting!=0 && view.Site.Fittings.TryGetValue(fitting,out var thing))
                prompt=thing.Kind switch
                {
                    HomeKind.Greenhouse when thing.State==Greenhouse.Frame=>view.Site.Crews.Count==0?"Place a builder at this home":"Greenhouse frame    Keep clear for the builder",
                    HomeKind.Greenhouse=>thing.State==Greenhouse.Open?"E   Close greenhouse door":"E   Open greenhouse door",
                    HomeKind.Charger when thing.Solo && view.Site.Crews.TryGetValue(fitting,out var builders) && builders.Pad==0=>
                        $"E   Add second robot and dock    {HomeCost.Of(thing).Words}    {Home.About(view,thing)}",
                    HomeKind.SolarArray=>thing.Folded?"E   Unfold solar array     F   Pack onto Dray ramp":"E   Fold solar array    "+Status(view,thing),
                    HomeKind.Heater or HomeKind.Cooler when view.Site.Facing(thing) is HomeAir.Gas g && g.Heater!=thing.Id=>"Second unit idle. Use the first thermostat",
                    HomeKind.Cooler when view.Site.Facing(thing)?.Blocked==true=>"Outlet blocked. Clear the grille or move to an outside wall.",
                    HomeKind.Heater or HomeKind.Cooler=>"E   Warmer     F   Cooler     "+(thing.State==0?"Off":Settings.Heat(thing.State*1.8f+32)),
                    HomeKind.Thermometer when view.Site.OnWindow(thing)=>thing.State==HomeFitting.On?
                        "Reading through the glass     E   Read this side":"Reading this side     E   Read through the glass",
                    HomeKind.Lamp=>(thing.State&HomeFitting.On)!=0?"E   Switch off":"E   Switch on",
                    HomeKind.FoldrayShutter=>thing.ShutterOpen?
                        "No family    0 pearls    "+shutterSurvey.Read(this,view.Site,thing)+"    E   Close shutter":"E   Inspect Foldray shutter",
                    HomeKind.SandBed when view.Site.Beds.TryGetValue(fitting,out var bed)=>
                        FounderPrompt(view.Site,fitting)+bed.Prompt(thing,Settings)+(Status(view,thing) is string needs?"    "+needs:""),
                    HomeKind.OilTank=>OilPrompt(view,thing),
                    HomeKind.Compost=>"E   Compost bin     "+HomeCompost.Status(view.Site,thing),
                    HomeKind.DrayOutline=>view.Site.Ships.TryGetValue(fitting,out var order)?order.Prompt(view.Site,thing):
                        !view.Site.Lockers[fitting].Empty?"E   Collect returns":
                        view.Site.DrayBerth(thing)?$"E   Order a Dray    F   Plan a Turnstone for {CourierManifest.TurnstoneBars} hard alloy bars (construction unavailable)":HomeLedger.Explain(HomeRefusal.ShipBerth),
                    HomeKind.Locker=>"E   Open locker",
                    // With something in his hands nobody opens it, and then it must not say so.
                    HomeKind.Furnace=>((Full || Home.Carried!=null?"Hands full     ":"E   Open the furnace     ")+HomeField.Fire(view.Site,fitting)).TrimEnd(),
                    HomeKind.Printer=>Full || Home.Carried!=null?"Hands full":Goods.PromptAt(view.Site,fitting)+$"    F   Storage   {view.Site.Lockers[fitting].Kg:0} kg"+(view.Site.Power.Dark?"    No power":""),
                    HomeKind.Panel=>(Board.Page switch { 0=>"E   Sources", 1=>"E   Ship", 2=>"E   Without ship", _=>"E   Overview" })+"     F   "+(Mendable(view.Site)?$"Mend the ship    {RepairKg} kg":view.Site.Name.Length>0?"Rename "+view.Site.Name:"Name this home"),
                    HomeKind.PowerPost=>PostPrompt(view,thing,hit),
                    _=>null
                };
            else if(view.Site.Parts.TryGetValue(key,out var part) && HomeShape.Doorway(part.Kind) && !part.Framed)
            {
                prompt=part.Is(HomePart.Open)?"E   Close door":"E   Open door";
                if(!Build.Active) prompt+=part.Is(HomePart.AutoClose)?"     F   Close behind me":"     F   Stay open";
                if(!warnedAboutAir && view.Doors.Exists(d=>d.Key==key && (d.Inner==HomeAir.Outdoors || d.Outer==HomeAir.Outdoors)))
                {
                    warnedAboutAir=true;
                    Notify("An open door lets warmth and air out",5);
                }
            }
            // What has no switch still says how it is doing.
            if(prompt==null && fitting!=0 && view.Site.Fittings.TryGetValue(fitting,out var dumb) && (Status(view,dumb) ?? Home.About(view,dumb)) is string state)
            {
                Prompt=HomeShape.Name(dumb.Kind)+"    "+state;
                if(dumb.Solo && view.Site.Crews.TryGetValue(fitting,out var paving) && paving.Pad!=0)
                    Prompt+="    After paving, press E here to add a second robot";
                return true;
            }
            if(prompt==null) return false;
            homeView=view;
            homeKey=key;
            homeFitting=fitting;
            focus=Use.Home;
            if(TipBox(out var box)) prompt+=$"     F   Tip in {box.Filled*Stuff.LumpKg:0} kg from the box";
            Prompt=prompt;
            return true;
        }

        string Status(HomeField.View view,in HomeFitting f)
        {
            var power=view.Site.Power;
            bool hidden=(f.State&HomeFitting.Shade)!=0, stopped=(f.State&HomeFitting.Stopped)!=0;
            HomeReason why;
            float kw;
            switch(f.Kind)
            {
                case HomeKind.SandBed: return "\n"+KeeperSupply.Prompt(f)+(FoundersAt(view.Site.Id,f.Id)==null?"    "+KeeperNursery.Preview(view.Site,f,view.Sky,Settings.celsius):"");
                case HomeKind.AirUnit:
                    var gas=view.Site.Air.At(view.Site.RoomAt(f.Position+Vector3.up*.3f));
                    return power.Share<.01f?"No power":gas==null?"The room is open":gas.Exposed?view.Open.Good?"Door open. Good air outside":"Door open":power.Share<.995f?$"Slow. Power for {100*power.Share:0}%":gas.Oxygen<98.5?"Filling the room":"Running";
                case HomeKind.PearlMarker: return "Unlit    No pearl";
                case HomeKind.Battery: return $"{100*power.Of(f.Id)/HomePower.Battery:0}%    {power.Of(f.Id):0.0} kWh";
                case HomeKind.SolarArray:
                case HomeKind.Solar: kw=HomeSources.Solar(view.Sky,f,out why); break;
                case HomeKind.Turbine: kw=HomeSources.Wind(view.Sky,hidden,ref stopped,out why,power.Room(f.Id)); break;
                case HomeKind.Press:
                    return $"{(power.Now.Press>.005?$"{HomePower.Pressing*power.Now.Press:0} kg an hour":view.Site.Stock>=HomeLedger.Heap?"Yard is full":"Waits for spare sun or wind")}    {view.Site.Stock:N0} kg of stock here";
                default: return null;
            }
            return $"{HomeBoard.KW(kw)} kW    {HomeSources.Explain(why,view.Sky.Speed*(hidden && f.Kind==HomeKind.Turbine?HomeSources.Lee:1))}".TrimEnd();
        }

        // The post has a lever above and the reel below.
        bool atLever, atPlug;
        bool Full => Cells.Held!=null || Freight?.CarriedBy(FreightPeer)!=null;
        int portShip=-1;
        string PostPrompt(HomeField.View view,in HomeFitting post,in RaycastHit hit)
        {
            var cable=view.Site.Cable;
            if(cable.Carrier==FreightPeer) return "E   Stow the ship cable";
            if(cable.Carrier>=0) return "A crewmate has the ship cable";
            if(cable.Lies) return "E   Wind in the ship cable";
            if(!cable.Plugged) return Full?"Hands full":"E   Take the ship cable";
            atLever=view.Root.InverseTransformPoint(hit.point).y-post.Position.y>.8f;
            // First what a press does, then what happens now.
            return !atLever?"E   Stow the ship cable":cable.Lever switch
            {
                HomeLever.FromShip=>"E   Switch off     The ship is charging your home",
                HomeLever.ToShip=>"E   Let the ship charge your home     Your home is charging the ship",
                _=>"E   Let your home charge the ship     Charging is off"
            };
        }
        static HomeLever Next(HomeLever lever) => lever switch { HomeLever.FromShip=>HomeLever.Off, HomeLever.Off=>HomeLever.ToShip, _=>HomeLever.FromShip };

        bool AimShipPort()
        {
            var carried=Home.Carried;
            var fed=Home.Fed(portShip);
            if(fed==null && carried==null && portShip==FreightPeer && Cutter.Tripod is { Remote:false } tripod)
            {
                Prompt=tripod.Connected?"Tripod connected. Unplug at the tripod":"Plug in at the top of the tripod";
                return true;
            }
            var site=fed??carried;
            if(site==null) { Prompt="Ground port. Bring the cable of a power post"; return true; }
            var why=Home.AtPort(FreightPeer,portShip,site);
            if(why!=HomeRefusal.None) { Prompt=HomeLedger.Explain(why); return true; }
            Prompt=fed!=null?"E   Unplug the ship cable":"E   Connect the ship cable";
            homeView=Home.Of(site);
            focus=Use.Home;
            return true;
        }

        // What ship services charge for the same work, in stock instead of credits.
        internal int RepairKg => Lost || damage.Debris?0:CeilToInt(Manifest.RepairCost(this)*(CourierManifest.StockKg/(float)CourierManifest.StockPrice));
        bool Mendable(HomeSite site) => Board.Page==2 && site.Cable.Plugged && site.Cable.Ship==FreightPeer && Crew?.Visiting!=true && RepairKg>0;

        // Paid for. The ship's own systems do the rest.
        internal void Mended()
        {
            damage.Service();
            Notify("Ship mended from the stock of the home",3);
            SwitchSound(true);
            Home.Touch();
        }

        bool AtTank(HomeField.View view,in HomeFitting tank) =>
            Vector3.Distance(eyes.transform.position,view.Root.TransformPoint(tank.Inlet))<=HeldTools.TankReach;

        string OilPrompt(HomeField.View view,in HomeFitting tank)
        {
            string label=$"Oil tank    {tank.OilGrams} / {HomeFitting.OilLimit} g";
            if(Pack.Held!=Inventory.Tool.Canister || Pack.CanisterSlot<0) return label+"    Hold an oil canister";
            if(!AtTank(view,tank)) return label+"    Move closer to the inlet";
            int grams=(int)Pack.Store.Slots[Pack.CanisterSlot].Charge;
            int give=Mathf.Min(grams,HomeFitting.OilLimit-tank.OilGrams);
            int take=Mathf.Min(ItemStack.OilCapacity-grams,tank.OilGrams);
            if(give>0) label+=$"    E   Pour {give} g";
            if(take>0) label+=$"    F   Draw {take} g";
            return label;
        }

        void TransferOil(in HomeFitting tank,bool draw)
        {
            int slot=Pack.CanisterSlot;
            if(slot<0 || Pack.Held!=Inventory.Tool.Canister || Tools.Current!=Inventory.Tool.Canister || Tools.OilTime>0 || !AtTank(homeView,tank)) return;
            int grams=(int)Pack.Store.Slots[slot].Charge;
            int amount=draw?grams-ItemStack.OilCapacity:grams;
            if(amount==0 || (draw?tank.OilGrams==0:tank.OilGrams==HomeFitting.OilLimit)) return;
            var edit=new HomeEdit { Action=HomeAction.Oil, Site=homeView.Site.Id, Fitting=tank.Id, State=(byte)slot, Amount=amount };
            var no=Home.Submit(edit);
            if(no!=HomeRefusal.None) Notify(HomeLedger.Explain(no),1.8f);
            else if(Crew?.Active!=true || Crew.IsHost) ShowOil(edit,grams);
        }

        internal void ShowOil(in HomeEdit edit,double before)
        {
            if(edit.Amount<0)
            {
                if(Pack.Holding(edit.State) && Pack.Store.Slots[edit.State].Charge>before)
                    Cutter.DrawOil();
                return;
            }
            if(Pack.CanisterSlot==edit.State && Home.Of(Home.Ledger.Find(edit.Site)) is HomeField.View view &&
                view.Site.Fittings.TryGetValue(edit.Fitting,out var tank) && tank.Kind==HomeKind.OilTank)
                Tools.TipOil(view.Root,tank.Inlet);
        }

        void SubmitShipOrder(HomeSite site,HomeShipOrder.Request request)
        {
            var no=Home.Submit(new HomeEdit { Action=HomeAction.ShipOrder, Site=site.Id, Revision=site.Revision,
                Fitting=homeFitting, State=(byte)request });
            if(no!=HomeRefusal.None) Notify(HomeLedger.Explain(no),1.8f);
        }

        internal void NameHome()
        {
            if(atWire) return;
            if(homeView!=null && homeView.Site.Fittings.TryGetValue(homeFitting,out var fitting))
            {
                if(fitting.Kind==HomeKind.DrayOutline && !homeView.Site.Ships.ContainsKey(homeFitting))
                {
                    if(!Hands.Held(Act.Run) && homeView.Site.Lockers[homeFitting].Empty)
                        SubmitShipOrder(homeView.Site,HomeShipOrder.Request.StartTurnstone);
                    return;
                }
                if(fitting.Kind==HomeKind.SandBed)
                {
                    var site=homeView.Site;
                    if(Hands.RunButtonHeld && FoundersAt(site.Id,fitting.Id) is string id)
                    {
                        if(CanTag) Board.StartTags(site,FounderCases[id]);
                        else CrewNotice("Host names the Cellarers");
                        return;
                    }
                    int grams=KeeperSupply.Skins(fitting);
                    var no=Home.Submit(new HomeEdit { Action=HomeAction.SetState, Site=site.Id, Revision=site.Revision,
                        Fitting=fitting.Id, Kind=HomeKind.SandBed, Amount=grams==0?KeeperSupply.Ration:-grams });
                    if(no!=HomeRefusal.None) Notify(HomeLedger.Explain(no),1.8f);
                    return;
                }
                if(fitting.Folded)
                {
                    var site=homeView.Site;
                    var no=Home.Submit(new HomeEdit { Action=HomeAction.PackArray, Site=site.Id, Revision=site.Revision,
                        Fitting=fitting.Id, Found=fitting.Kind });
                    if(no!=HomeRefusal.None) Notify(HomeLedger.Explain(no),1.8f);
                    return;
                }
                if(fitting.Kind is HomeKind.Heater or HomeKind.Cooler) { HandleHome(cooler:true); return; }
                if(fitting.Kind==HomeKind.OilTank) { TransferOil(fitting,true); return; }
            }
            if(homeView!=null && homeView.Site.Ships.TryGetValue(homeFitting,out var order))
            {
                SubmitShipOrder(homeView.Site,order.Returning?HomeShipOrder.Request.Collect:
                    Hands.Held(Act.Run)?HomeShipOrder.Request.Cancel:HomeShipOrder.Request.Give);
                return;
            }
            if(homeView!=null && homeFitting==0 && homeView.Site.Parts.TryGetValue(homeKey,out var door) && HomeShape.Doorway(door.Kind))
            {
                HandleHome(HomePart.AutoClose);
                return;
            }
            if(homeView!=null && !Full && Home.Carried==null && homeView.Site.Fittings.TryGetValue(homeFitting,out var machine) && machine.Kind==HomeKind.Printer)
            {
                OpenLocker(homeView.Site,homeFitting);
                return;
            }
            if(homeView!=null && homeFitting!=0 && homeView.Site.Fittings.TryGetValue(homeFitting,out var panel) && panel.Kind==HomeKind.Panel && Mendable(homeView.Site))
            {
                var home=homeView.Site;
                var no=Home.Submit(new HomeEdit { Action=HomeAction.Repair, Site=home.Id, Revision=home.Revision, Amount=RepairKg });
                if(no!=HomeRefusal.None) Notify(HomeLedger.Explain(no),1.8f);
                else if(Crew?.Active!=true || Crew.IsHost) Mended();
                return;
            }
            if(homeView!=null && homeFitting!=0 && homeView.Site.Fittings.TryGetValue(homeFitting,out var thing) && thing.Kind==HomeKind.Panel) Board.StartTyping(homeView.Site);
        }

        void HandlePost(HomeSite site)
        {
            var cable=site.Cable;
            HomeRefusal no;
            if(atPlug || portShip>=0 && cable.Plugged)
            {
                if(Full) { Notify("Hands full",1.8f); return; }
                no=Home.Ask(site,CableAsk.Take);
            }
            else if(portShip>=0) no=Home.Ask(site,CableAsk.Connect,portShip,Home.Wish(portShip));
            else if(cable.Carrier==FreightPeer || cable.Lies || cable.Plugged && !atLever) no=Home.Ask(site,CableAsk.Stow);
            else if(cable.Plugged) no=Home.Ask(site,CableAsk.Lever,0,Next(cable.Lever));
            else if(Full) return;
            else no=Home.Ask(site,CableAsk.Take);
            if(no!=HomeRefusal.None) Notify(HomeLedger.Explain(no),1.8f);
        }

        void HandleHome(byte doorFlag=HomePart.Open,bool cooler=false)
        {
            if(homeView==null) return;
            if(atWire)
            {
                if(wireRequest is HomeShipOrder.Request request) SubmitShipOrder(homeView.Site,request);
                return;
            }
            if(tipped) { Home.Right(homeView,robot.charger,robot.robot); return; }
            if(atPlug || portShip>=0) { HandlePost(homeView.Site); return; }
            var site=homeView.Site;
            var edit=new HomeEdit { Action=HomeAction.SetState, Site=site.Id, Revision=site.Revision, Key=homeKey, Fitting=homeFitting };
            if(homeFitting!=0)
            {
                if(!site.Fittings.TryGetValue(homeFitting,out var thing)) return;
                if(thing.Kind==HomeKind.SandBed && TendSand(site,thing)) return;
                if(thing.Kind==HomeKind.SandBed && Hands.RunButtonHeld && MoveFounders(site,thing)) return;
                if(thing.Kind==HomeKind.OilTank) { TransferOil(thing,false); return; }
                if(thing.Kind==HomeKind.DrayOutline)
                {
                    if(!site.Ships.ContainsKey(homeFitting) && site.Lockers[homeFitting].Empty)
                        SubmitShipOrder(site,HomeShipOrder.Request.Start);
                    else OpenLocker(site,homeFitting);
                    return;
                }
                if(thing.Kind==HomeKind.Panel) { Board.Next(); SwitchSound(true); return; }
                if(thing.Kind==HomeKind.PowerPost) { HandlePost(site); return; }
                if(thing.Kind==HomeKind.Printer) { if(!Full && Home.Carried==null) Goods.Use(site,homeFitting); return; }
                if(HomeShape.Opens(thing.Kind))
                {
                    OpenLocker(site,homeFitting);
                    if(Pack.LockerSite!=null) Home.Lockers(true,homeView.Root.TransformPoint(thing.Position+Vector3.up));
                    return;
                }
                if(thing.Kind is HomeKind.Heater or HomeKind.Cooler)
                {
                    if(site.Facing(thing) is HomeAir.Gas g && g.Heater!=thing.Id) return;
                    edit.State=(byte)Math.Clamp(thing.State+(cooler?-1:1),0,HomeAir.MaxTarget);
                    if(edit.State==thing.State) return;
                }
                else if(thing.Kind==HomeKind.FoldrayShutter) edit.State=thing.ShutterOpen?(byte)0:HomeFitting.On;
                else if(thing.Kind==HomeKind.Greenhouse)
                {
                    if(thing.State==Greenhouse.Frame) return;
                    edit.State=thing.State==Greenhouse.Open?Greenhouse.Closed:Greenhouse.Open;
                }
                else if(thing.Solo) (edit.Action,edit.Kind)=(HomeAction.Expand,HomeKind.Charger);
                else edit.State=(byte)(~thing.State&HomeFitting.On);
            }
            else if(site.Parts.TryGetValue(homeKey,out var part))
            {
                // One word before the first step out into a place his clothes are no good for.
                if(doorFlag==HomePart.Open && !part.Is(HomePart.Open) && Home.Indoors && homeView.Doors.Exists(d=>d.Key==homeKey && (d.Inner==HomeAir.Outdoors || d.Outer==HomeAir.Outdoors)) && Heed()) return;
                edit.Amount=doorFlag;
                edit.State=(byte)(part.State^doorFlag);
            }
            else return;
            var no=Home.Submit(edit);
            if(no!=HomeRefusal.None) Notify(HomeLedger.Explain(no),1.8f);
        }

        internal void OpenLocker(HomeSite site,ushort locker)
        {
            Pack.Unlock(this,site,locker);
            if(Pack.LockerSite!=null && Crew?.Active==true && !Crew.IsHost) Pack.Remote=Crew.Get<CrewHomes>().Swap;
        }

        internal void LockerShut(HomeSite site,ushort locker)
        {
            if(Home.Of(site) is HomeField.View v && v.Root && site.Fittings.TryGetValue(locker,out var thing) && HomeShape.Opens(thing.Kind)) Home.Lockers(false,v.Root.TransformPoint(thing.Position+Vector3.up));
            Home.Touch();
        }
    }

    public sealed partial class Instruments
    {
        // How far a held key has come, under the dot.
        void HoldBar(float x,float h,float share)
        {
            if(share<=0) return;
            Fill(x-41,h*.5f+22,82,6,new Color(0,0,0,.5f));
            Fill(x-40,h*.5f+23,80*Clamp01(share),4,Brass);
        }

        // The part in hand, what it weighs and what is left, or why it will not go there.
        void DrawBuild(float w,float h)
        {
            var build=game.Build;
            if(build?.Active!=true) return;
            float x=w*.5f;
            bool no=build.Aimed && build.Why!=HomeRefusal.None;
            Fill(x-2,h*.5f-2,4,4,no?Brass:Ivory);
            HoldBar(x,h,build.Undoing);
            const float wide=740;
            float left=x-wide/2, y=h-150;
            if(game.Prompt.Length>0) y-=39;
            Plate(new Rect(left,y-20,wide,75),panel);
            // A room says on one line what it takes and what there is.
            bool sized=build.Ready && build.Kind==HomeWheel.Room, scarce=build.Scarce;
            Text(left+16,y-17,build.Card,17,sized && scarce?Brass:Ivory,sized?wide-32:wide-190);
            if(!sized) Text(left+wide-166,y-15,build.Cost>0 && !scarce && !build.Shutting?$"{build.Stock-build.Cost:N0} kg left":$"{build.Stock:N0} kg stock",15,scarce?Brass:SteelText,150,true);
            Text(left+16,y+7,build.Note,14,no || sized && scarce?Brass:Ivory,wide-32);
            Text(left+16,y+28,build.Keys,13,SteelText,wide-32);
        }
    }
}

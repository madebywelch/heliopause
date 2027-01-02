using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // The panel by the door: the name of the home, its air, and what comes in,
    // lies in store and goes out. The controls live on the glass.
    internal sealed class HomeBoard : IDisposable
    {
        static readonly Color Pale=CabinLight.Porcelain, Soft=CabinLight.Rain, Good=CabinLight.Sounding, Warn=CabinLight.Cabin, Bad=CabinLight.Flare, Rule=CabinLight.Rule;
        readonly Expedition game;
        readonly Material ink;
        readonly Font type;
        Panel face;
        Light leftSpill, rightSpill;
        float brightness;
        string shown;
        const float GlassDepth=.003f;
        float sheenX, daylight, edgeLight, supplyLight;
        bool reflections;
        HomeSite site;
        internal int Page { get; private set; }
        internal const int Pages=5;
        static readonly string[] Titles={"Power","Sources","Ship","Forecast","Furnace"};
        internal bool Naming => typing!=null && tagId==null;
        HomeForecast forecast;
        int revision;
        float started;
        internal void Next() => Select((Page+1)%Pages);
        void Select(int page) { Page=page; shown=null; forecast=null; }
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
            internal int Readings, Brightness;
            internal string Trend, Reading;
            internal bool Celsius;
        }

        readonly List<Thermometer> meters=new();

        sealed class ChargeMeter
        {
            internal Panel Face;
            internal int Percent=-1, Tenths;
        }
        readonly List<ChargeMeter> batteries=new();

        void Rebuilt(Font font)
        {
            if(font!=type) return;
            shown=null;
            // The atlas moved. Every mesh using the old glyph positions is stale.
            foreach(var dial in heaters) dial.Stale=true;
            foreach(var meter in batteries) meter.Percent=-1;
        }

        Panel NewFace(string name)
        {
            var mount=new GameObject(name).transform;
            mount.SetParent(game.weather.transform.parent,false);
            return new Panel(mount,type,ink,translateHints:true);
        }

        // Where the glass of each lies, a hair in front of the models in HomeSteel and home.py.
        static Vector3 Glass(HomeKind kind) => kind switch
        {
            HomeKind.Battery=>new(0,.735f,.233f),
            // The backing ends at 30 mm and the bezel at 44. Keep the rear
            // ink at 31.5 and bring the touch surface 3 mm towards the hand.
            HomeKind.Panel=>new(0,0,.0345f),
            HomeKind.Heater or HomeKind.Cooler=>new(0,-.242f,.2245f), HomeKind.Thermometer=>new(0,0,.0345f), _=>new(0,0,.0315f)
        };

        static readonly Color Warmth=new(1,.80f,.52f), Cold=new(.60f,.84f,1);

        // Seven bars a digit. Reads from the next room, through the glass.
        static void Digits(Panel panel,float x,float y,string text,float tall,float width,Color tint,float reflection=0)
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
                if(reflection>0)
                {
                    Reflect(1,0,5,1);
                    Reflect(-1,3,4,2);
                }
                // The glass in HomeSteel ends at +/-66 mm. Catch only the bars
                // nearest each lip, with a softer wash trailing in across the glass.
                void Reflect(int side,int level,int left,int right)
                {
                    void Spill(float centre,float span,float strength)
                    {
                        float a=reflection*strength;
                        panel.Bar(centre-span/2-6,side*59,span+12,9,CabinLight.Alpha(tint,.13f*a));
                        panel.Bar(centre-span/2-3,side*63,span+6,3,CabinLight.Alpha(tint,.48f*a));
                    }
                    if((lit>>level&1)!=0) Spill(x,2*(half-gap),1);
                    if((lit>>left&1)!=0) Spill(x-half,thick,.55f);
                    if((lit>>right&1)!=0) Spill(x+half,thick,.55f);
                }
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
            // The lighting circuit can also run directly without a bank.
            var power=view.Site.Power;
            int brightness=power.Capacity>0?Min(15,power.Percent):15;
            if(brightness==meter.Brightness && room==meter.Room && !fresh && meter.Reading!=null && meter.Celsius==game.Settings.celsius) return;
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
            if(key==meter.Reading && brightness==meter.Brightness) return;
            meter.Brightness=brightness;
            meter.Reading=key;
            var tint=room==null?Warn:room.Cooling?Cold:Warmth;
            float supply=brightness/15f;
            tint=Color.Lerp(Soft,tint,supply);
            Digits(display,-12,0,reading,68,196,tint,Lerp(.4f,1,supply));
            // An arrow while it rises or falls, nothing while it holds.
            int way=meter.Trend=="RISING"?1:meter.Trend=="FALLING"?-1:0;
            if(way!=0) foreach(int side in new[]{-1,1}) display.Line(new(108+side*11,-7*way),new(108,7*way),5,tint);
            display.Present();
        }

        // Share the recessed window with the five lights along its lower edge.
        void ReadCharge(int index,HomeField.View view,in HomeFitting battery,double charge)
        {
            if(index==batteries.Count) batteries.Add(new ChargeMeter { Face=NewFace("Battery charge") });
            var meter=batteries[index];
            Place(meter.Face,view,battery);
            // Match custom formats at decimal midpoints (1.14 kWh is 9.5%).
            decimal kWh=(decimal)charge;
            int percent=(int)Math.Round(100*kWh/(decimal)HomePower.Battery,MidpointRounding.AwayFromZero);
            int tenths=(int)Math.Round(10*kWh,MidpointRounding.AwayFromZero);
            if(meter.Percent==percent && meter.Tenths==tenths) return;
            string reading=$"{percent}%   {tenths/10m:0.0} kWh";
            type.RequestCharactersInTexture(reading,64);
            ink.mainTexture=type.material.mainTexture;
            meter.Percent=percent;
            meter.Tenths=tenths;
            meter.Face.Text(0,-9,reading,44,Pale,true,308);
            meter.Face.Present();
        }

        public void Dispose()
        {
            Font.textureRebuilt-=Rebuilt;
            StopTyping();
            foreach(var meter in batteries)
            {
                meter.Face.Dispose();
                if(meter.Face.Mount) UnityEngine.Object.Destroy(meter.Face.Mount.gameObject);
            }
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
                    if(f.Kind!=HomeKind.Heater || f.Target==0) continue;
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
                    string alert=$"{name} · {fault} · {time}";
                    game.CrewNotice(Instruments.ValidNotice(alert)?alert:$"{fault} · {time}");
                    sent=true;
                }
            }
            (faults,current)=(current,faults);
        }

        internal static bool AtOutlet(HomeField.View view,in HomeFitting f,Vector3 eye) =>
            f.Kind==HomeKind.Cooler && Vector3.Dot(eye-view.Root.TransformPoint(f.Position),view.Root.rotation*f.Rotation*Vector3.forward)<0;

        void Heaters()
        {
            int used=0;
            foreach(var v in game.Home.Near)
            {
                if(!v.Awake || v.Distance>70) break;
                if(!v.Site.Power.PanelsPowered) continue;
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
                    bool outside=AtOutlet(v,f,game.eyes.transform.position);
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
                    bool warn=fault!=null || room==null && f.Target!=0;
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

        // The whole lighting circuit is shed together. Before the first power
        // step (or crew update), Dark alone cannot tell us it has a supply.
        internal static bool Powered(HomeSite home) => home.Power.PanelsPowered;

        internal static string PanelPrompt(HomeSite home)
        {
            if(Powered(home)) return "";
            if(!home.CableOutlet(out var outlet)) return "No power. Place a power post";
            if(outlet.Kind==HomeKind.FieldDoor && !home.Cable.Plugged)
                return "No power. Connect the shelter’s power cable to Swift";
            if(!home.Cable.Plugged) return "No power. Connect the power post to the ship";
            if(home.Cable.Lever!=HomeLever.FromShip) return "No power. Use the power post lever until the ship is charging your home";
            return "No power. Check the ship’s power";
        }

        // Two short throws cover the wide glass. Mount.forward points into the wall.
        Light Spill(float x)
        {
            var lamp=new GameObject("Home panel spill").AddComponent<Light>();
            lamp.transform.SetParent(face.Mount,false);
            lamp.transform.localPosition=new Vector3(x,0,-.065f);
            lamp.type=LightType.Point;
            lamp.range=.19f;
            lamp.color=Good.gamma;
            lamp.shadows=LightShadows.None;
            return lamp;
        }

        // One panel stands in every home, so one face serves the nearest.
        internal void Draw()
        {
            HeatWarnings();
            Heaters();
            var aimed=game.AimedPanel;
            HomeField.View near=null;
            HomeFitting plate=default;
            int count=0, charges=0;
            foreach(var v in game.Home.Near)
            {
                if(!v.Awake || v.Distance>70) break;
                bool? live=null;
                foreach(var store in v.Site.Power.Batteries)
                {
                    if(!v.Site.Fittings.TryGetValue(store.Id,out var battery) || battery.Kind!=HomeKind.Battery) continue;
                    if((v.Root.TransformPoint(battery.Position)-game.eyes.transform.position).sqrMagnitude>=14*14) continue;
                    if(store.Charge>0 || (live??=v.Site.Power.Live)) ReadCharge(charges++,v,battery,store.Charge);
                }
                if(!Powered(v.Site)) continue;
                foreach(var f in v.Site.Fittings.Values)
                {
                    if(f.Kind is not (HomeKind.Panel or HomeKind.Thermometer)) continue;
                    if((v.Root.TransformPoint(f.Position)-game.eyes.transform.position).sqrMagnitude>=14*14) continue;
                    if(f.Kind==HomeKind.Thermometer) Read(count++,v,f);
                    else if(near==null || v==aimed) { near=v; plate=f; }
                }
            }
            for(int i=charges;i<batteries.Count;i++)
                if(batteries[i].Face.Mount.gameObject.activeSelf) batteries[i].Face.Mount.gameObject.SetActive(false);
            for(int i=count;i<meters.Count;i++)
            {
                var meter=meters[i];
                if(!meter.Face.Mount.gameObject.activeSelf) break;
                meter.Face.Mount.gameObject.SetActive(false);
                meter.Room=null;
                meter.Trend=meter.Reading=null;
            }
            if(near==null)
            {
                forecast=null;
                brightness=0;
                site=null;
                Line="";
                if(face!=null && face.Mount.gameObject.activeSelf) face.Mount.gameObject.SetActive(false);
                return;
            }
            if(face==null)
            {
                face=NewFace("Home panel text");
                leftSpill=Spill(-.09f);
                rightSpill=Spill(.09f);
            }
            Place(face,near,plate);
            // Follow live power even when the page mesh is cached. The mount
            // cuts both lights immediately when the circuit opens.
            float share=Clamp01(near.Site.Power.Share);
            if(site!=null && site!=near.Site) brightness=share;
            brightness=MoveTowards(brightness,share,Time.unscaledDeltaTime*5);
            leftSpill.intensity=rightSpill.intensity=.045f*brightness;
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
            if(site!=near.Site) shown=null;
            site=near.Site;
            var room=site.Facing(plate);
            string state=State(room,site.Power.Share,near.Open.Good,out string figures,out var tint);
            // An open room most often waits for somebody to close its frames.
            if(room==null && site.Waiting(out _) is >0 and int frames) figures=$"{frames} frame{(frames==1?" waits":"s wait")}      {site.Owed.Words} to close";
            string name=typing==site && tagId==null?text+(Repeat(Time.unscaledTime,1)<.55f?"_":" "):site.Name.Length>0?site.Name:"Unnamed home";
            bool editing=typing==site && tagId==null;
            int hot=near==aimed && !editing?Target(out _):-1;
            var power=site.Power;
            Line=power.Sentence(site.Cable.Lever,site.Cable.Plugged);
            bool gauge=power.Batteries.Count>0 || power.Cells.Count>0;
            string charge=gauge?$"{power.Percent}%":power.Reserves.Count>0?$"Shelter  {power.Stored:0.00} kWh":"No battery";
            string air=room==null?figures:Heat(room.Celsius)+"    "+figures;
            reflections=game.Settings.reflections;
            daylight=InverseLerp(-.1f,.3f,game.Sun.Direction.y);
            supplyLight=Clamp01(power.Share/.15f);
            edgeLight=Lerp(.55f,1,daylight)*Lerp(.4f,1,supplyLight);
            if(reflections)
            {
                var eye=face.Mount.InverseTransformPoint(game.eyes.transform.position);
                sheenX=Round(Clamp(eye.x/Max(.1f,-eye.z)*120,-104,104));
            }
            // Recheck live machines even when their combined draw has not changed.
            string key=$"{Page}/{hot}/{name}/{state}/{air}/{charge}/{Line}/{Time.frameCount/8}/{game.Hands.OnPad}/{reflections}/{sheenX}/{edgeLight:F2}";
            if(key==shown) return;
            shown=key;
            type.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 °.-'_%/,:+()"+name,64);
            ink.mainTexture=type.material.mainTexture;
            Instruments.KitPane(face,new Rect(-165,-106,330,212));
            face.Recess(0,GlassDepth);
            Reflection(-101,101);
            face.Text(-158,85,name,19,Pale,false,157);
            var chargeTint=power.Full<.1f?Warn:Good;
            if(gauge)
            {
                face.Bar(15,85,54,1,chargeTint);
                face.Bar(15,97,54,1,chargeTint);
                face.Bar(15,91,1,12,chargeTint);
                face.Bar(68,91,1,12,chargeTint);
                face.Bar(69,91,2,6,chargeTint);
                float fill=Clamp01(power.Full);
                if(fill>0) face.Bar(17,91,50*fill,8,chargeTint);
                face.Text(76,86,charge,15,chargeTint,false,40);
            }
            else face.Text(5,86,charge,15,chargeTint,false,110);
            face.Text(126,87,$"{Page+1}/{Pages}",13,Soft,false,32);
            face.Text(-158,67,state,13,tint,false,154);
            face.Text(1,67,air,12,Soft,false,157);
            if(editing)
            {
                Instruments.KitCard(face,new Rect(-158,-42,316,80));
                face.Text(0,9,"Name this home",17,Pale,true);
                face.Text(0,-22,"Enter   Save     Esc   Cancel",16,Warn,true,300);
            }
            else
            {
                bool mend=game.Mendable(site);
                for(int i=0;i<buttons.Length;i++)
                {
                    if(i==Mend && !mend) continue;
                    string label=i switch
                    {
                        NextButton=>"Next",
                        Name=>"Name",
                        Mend=>$"Mend the ship   {game.RepairKg} blocks",
                        _=>Titles[i]
                    };
                    var button=buttons[i];
                    Instruments.KitButton(face,button,label,i==hot,i==Page);
                    if(i==Page || i==hot)
                    {
                        var color=i==Page?Good:Warn;
                        float y=button.y+1;
                        if(reflections) face.Bar(button.x,y,button.width,9,CabinLight.Alpha(color,.13f*edgeLight));
                        face.Bar(button.x,y,button.width,3,CabinLight.Alpha(color,edgeLight));
                    }
                }
                switch(Page)
                {
                    case 1: Sources(near); break;
                    case 2: Ship(); break;
                    case 3: WithoutShip(); break;
                    default: Power(); break;
                }
            }
            face.Present();
        }

        const int NextButton=Pages, Name=Pages+1, Mend=Pages+2;
        static readonly Rect[] buttons={
            new(-158,35,56,25),new(-98,35,66,25),new(-28,35,44,25),
            new(20,35,66,25),new(90,35,68,25),
            new(93,-101,65,27),new(-158,-101,68,27),new(-85,-101,173,27)
        };

        int Target(out Vector2 point)
        {
            var eye=game.eyes.transform;
            if(face.Hit(eye.position,eye.forward,out point))
                for(int i=0;i<buttons.Length;i++)
                    if(buttons[i].Contains(point) && (i!=Mend || game.Mendable(site))) return i;
            return -1;
        }

        internal void Press(HomeSite home)
        {
            if(face==null || site!=home || !Powered(home)) return;
            int button=Target(out var point);
            if(button<0) return;
            if((game.eyes.transform.position-face.Mount.position).sqrMagnitude<1.35f*1.35f)
                game.Tools.Touch.Begin(face.Mount,(Vector3)point*.001f,Vector3.back);
            game.Tools.Touch.Then(()=>
            {
                if(game.AimedPanel?.Site!=home || site!=home) return;
                if(button==Name) StartTyping(home,fromPanel:true);
                else if(button==Mend)
                {
                    if(game.Mendable(home)) game.MendHome(home);
                }
                else
                {
                    Select(button==NextButton?(Page+1)%Pages:button);
                    game.SwitchSound(true);
                }
            });
        }

        static string Watts(double kw) => KW(kw)+" kW";
        internal static string KW(double kw) => Math.Abs(kw)<9.95?$"{kw:0.00}":$"{kw:0.0}";

        // The opaque row plates interrupt the cover reflection. Continue the
        // same diagonal across each plate before drawing its fixed lettering.
        void Reflection(float bottom,float top)
        {
            if(!reflections) return;
            face.Line(new(sheenX-.32f*top,top),new(sheenX-.32f*bottom,bottom),30,
                CabinLight.Alpha(Soft,.012f+.028f*daylight));
        }

        void Row(int index,string label,string value,double amount=0,double scale=0)
        {
            float y=19-index*25;
            int rear=face.VertexCount;
            Instruments.KitRow(face,new Rect(-158,y-11,316,22));
            if(scale>0 && amount>0)
            {
                float width=312*Clamp01((float)(amount/scale));
                if(reflections) face.Bar(-156,y,width,20,CabinLight.Alpha(Good,.12f*edgeLight));
                face.Bar(-156,y-9,width,2,CabinLight.Alpha(Good,edgeLight));
            }
            face.Recess(rear,GlassDepth);
            Reflection(y-6,y+6);
            face.Text(-151,y-5,label,15,Soft,false,187);
            face.Text(99,y-6,value,18,Color.Lerp(Soft,Pale,supplyLight),true,108,true);
        }

        void Note(string words,Color tint) => face.Text(0,-63,words,14,tint,true,314);

        string Cable()
        {
            var cable=site.Cable;
            return !site.CableOutlet(out _)?"No power post":!cable.Plugged?"Disconnected":Lever(cable.Lever);
        }

        void Power()
        {
            var power=site.Power;
            var flow=power.Now;
            // Prefer an active batch and break ties by fitting id across snapshots.
            ushort id=0;
            int count=0;
            Furnace oven=null;
            foreach(var f in site.Fittings.Values)
            {
                if(f.Kind!=HomeKind.Furnace) continue;
                count++;
                site.Furnaces.TryGetValue(f.Id,out var candidate);
                bool active=candidate?.State.Running==true, running=oven?.State.Running==true;
                if(id!=0 && (active==running?f.Id>id:running)) continue;
                id=f.Id;
                oven=candidate;
            }
            var batch=oven?.State??default;
            double supplied=batch.Running?batch.Heat*Furnace.KW:0;
            string machine=count>1?$"Furnace {id}":"Furnace";
            string supply=count==0?"None fitted":Watts(supplied);
            string cause=batch.Running && (batch.Starved || batch.Heat<=0)?HomeField.PowerTip(site,game.Creative):null;
            double other=Math.Max(0,flow.Heat-supplied)+flow.Press;
            // Power compares each load to total demand. Furnace shows the
            // fraction of rated heat printed beside the running batch.
            double requested=power.Demand??0;
            if(Page==0)
            {
                Row(0,"Total demand",power.Demand is double demand?Watts(demand):"Unavailable",requested,requested);
                Row(1,machine+" supplied",supply,supplied,requested);
                Row(2,"Other loads supplied",Watts(other+flow.Air+flow.Lights),other+flow.Air+flow.Lights,requested);
                Note(cause??("Power cable   "+Cable()),cause==null?Soft:Warn);
                face.Text(0,-92,Line,13,Good,true,171);
                return;
            }
            Row(0,batch.Running?$"{machine}   {batch.Heat*100:0}% of {Furnace.KW:0} kW":machine+" supplied",supply,supplied,Furnace.KW);
            Row(1,"Other machines",Watts(other));
            Row(2,"Air, heat and lights",Watts(flow.Air+flow.Lights));
            string status=count==0?"No furnace fitted":HomeField.Fire(site,id,creative:game.Creative);
            if(batch.Running && batch.Recipe!=0)
            {
                var recipe=Furnace.Row(batch);
                string input=Items.Of(recipe.Input).Name;
                if(recipe.With.Length==1 && recipe.With[0].Or==Matter.Air)
                    input+=" + "+Items.Of(Stuff.Item(recipe.With[0].Ore)).Name;
                status=input+" to "+Items.Of(Stuff.Item(recipe.Makes)).Name;
                cause??=batch.Heat<.999f?$"Batch takes {1/batch.Heat:0.##} times as long":"Working at full power";
            }
            Note(string.IsNullOrEmpty(status)?"Waiting for a load":status,Pale);
            if(cause!=null) face.Text(0,-92,cause,13,Warn,true,171);
        }

        void Sources(HomeField.View near)
        {
            var flow=site.Power.Now;
            int solar=0, rotor=0, row=0;
            foreach(ushort id in site.Power.Makers)
            {
                if(!site.Fittings.TryGetValue(id,out var f)) continue;
                bool sun=f.Kind!=HomeKind.Turbine, hidden=(f.State&HomeFitting.Shade)!=0, stopped=(f.State&HomeFitting.Stopped)!=0;
                int number=sun?++solar:++rotor;
                if(row>=4) continue;
                HomeReason why;
                float kw=sun?HomeSources.Solar(near.Sky,f,out why):HomeSources.Wind(near.Sky,hidden,ref stopped,out why,site.Power.Room(id));
                string kind=f.Kind==HomeKind.SolarArray?"Array":sun?"Solar":"Turbine";
                string reason=HomeSources.Explain(why,near.Sky.Speed*(hidden && !sun?HomeSources.Lee:1));
                Row(row++,$"{kind} {number}    {reason}",Watts(kw),kw,flow.Sun+flow.Wind);
            }
            if(row==0) Row(row++,"Sun and wind","None fitted");
            if(row<4 && site.Power.Presses>0)
            {
                string reason=site.Stock>=HomeLedger.Heap?"Yard is full":flow.Press>.005?$"{flow.Press*HomePower.Pressing:0} kg/h":site.Power.Makers.Count==0?"Needs sun or wind":"Waits for battery";
                Row(row++,"Press    "+reason,Watts(flow.Press));
            }
            if(row<4) Row(row,"Cable    "+Cable(),Watts(Math.Abs(flow.Ship)));
            int more=solar+rotor-4;
            face.Text(0,-92,(more>0?$"+{more} more    ":"")+"Sun + wind   "+Watts(flow.Sun+flow.Wind),13,Good,true,171);
        }

        internal const string ChargeHome="Let the ship charge your home";
        static string Lever(HomeLever lever) => lever switch { HomeLever.FromShip=>"Ship to home", HomeLever.ToShip=>"Home to ship", _=>"Charging is off" };

        void WithoutShip()
        {
            var f=forecast;
            Row(0,"Without ship, workshop idle",f.Occupied?"One person":"No sealed air");
            if(!f.Ready) { Note("Estimating one local day and night",Soft); return; }
            Row(1,"Stored",$"{f.Stored:0.0} kWh",f.Stored,f.Stored);
            Row(2,$"Estimated low over {f.Duration/3600:0.#} h",$"{f.Low:0.0} kWh",f.Low,f.Stored);
            Note(f.Cause==null?$"Lasts the day and {f.Night/3600:0.#} h of night":
                (f.ShortAt<60?"Short now":$"Short in {f.ShortAt/3600:0.##} h")+". "+f.Cause,f.Cause==null?Good:Warn);
        }

        void Ship()
        {
            var cable=site.Cable;
            bool own=cable.Plugged && cable.Ship==game.FreightPeer && game.Crew?.Visiting!=true;
            double kw=site.Power.Now.Ship;
            Row(0,"Cable    "+Cable(),Watts(Math.Abs(kw)));
            Row(1,"Ship battery",own?$"{game.Power.Percent:0}%":"-",own?game.Power.Percent:0,100);
            Row(2,"Reactor",own?game.Power.Reactor?.Enabled==true?"On":"Off":"-");
            Note(own?$"Hull {game.damage.Integrity:0}%     {site.Stock:N0} blocks":
                site.CableOutlet(out var outlet) && outlet.Kind==HomeKind.FieldDoor?
                    cable.Plugged?"Connected to shelter":"Take the cable beside the shelter door":
                cable.Plugged?"The lever is on the power post":"Bring the cable from the power post",
                own && game.RepairKg>site.Stock?Warn:Soft);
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

        bool namingAtPanel;
        internal void StartTyping(HomeSite home,bool fromPanel=false)
        {
            StopTyping();
            namingAtPanel=fromPanel;
            typing=home;
            text=home.Name;
            // A controller cannot type, so there is a name to keep.
            if(text.Length==0 && game.Hands.OnPad) text=game.Home.Ledger.Sites.Count>1?$"Home {game.Home.Ledger.Sites.Count}":"Home";
            Hands.Listen(Typed);
        }

        string tagId,firstTag;
        ushort tagFitting;
        internal string TagLine => tagId==null?null:
            $"Cellarer {(firstTag==null?"A":"B")}    {text}_"+game.Hands.Say(firstTag==null?"      Enter   Next     Esc   Cancel":"      Enter   Save     Esc   Cancel");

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
            if(k==null || game.Lost || game.Home.Ledger.Find(typing.Id)!=typing || namingAtPanel && !Powered(typing)) { StopTyping(); return false; }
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
        internal HomeField.View AimedPanel => focus==Use.Home && !atPlug && !atWire && !tipped && portShip<0 &&
            homeView!=null && homeView.Site.Fittings.TryGetValue(homeFitting,out var f) && f.Kind==HomeKind.Panel && HomeBoard.Powered(homeView.Site)?homeView:null;
        float HomeReach => ReachFor(Use.Home);

        void StartHome()
        {
            Home=new HomeField(this);
            Build=new HomeBuild(this);
            Board=new HomeBoard(this);
            if(!Home.Ledger.Provisioned(FreightPeer)) Home.Ledger.Provision(FreightPeer);
        }

        // The door key also covers the wall beside it and the porch steps.
        // Once open, keep only the sliding leaves and a hand-width of frame.
        static bool DoorContact(HomeField.View view,HomePart part,RaycastHit hit)
        {
            if(!HomeShape.Doorway(part.Kind) || part.Framed) return false;
            if(!part.Is(HomePart.Open)) return true;
            var point=view.Root.InverseTransformPoint(hit.point)-HomeShape.Centre(part.Key);
            var local=Quaternion.Euler(0,-HomeShape.Yaw(part),0)*point;
            return Mathf.Abs(local.x)<=.68f && local.y is >=0 and <=2.25f && Mathf.Abs(local.z)<=.16f;
        }

        // The sight line ends on a door, a locker, a lamp or the panel.
        bool AimHome(Ray ray)
        {
            homeView=null;
            atWire=false;
            wireRequest=null;
            homeKey=homeFitting=0;
            portShip=-1;
            atPlug=atShelter=false;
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
                else if(aft) Prompt="Bring the Dray cable from the port side door";
                else if(Full || Home.Ledger.CarryingCable(FreightPeer)) Prompt="Hands full";
                else { wireRequest=HomeShipOrder.Request.Take; Prompt="E   Take Dray cable to the aft socket"; }
                atWire=true;
                return true;
            }
            if(Build.Small(ray,reach,ref view,ref fitting,HomeReach)) key=0;
            if(Home.AimPlug(ray,Mathf.Min(HomeReach,reach+.25f),out var lying))
            {
                atPlug=true;
                homeView=lying;
                focus=Use.Home;
                Prompt=Full?"Hands full":"E   Take the power cable";
                return true;
            }
            foreach(var v in Home.Near)
            {
                if(!v.Awake || !v.Root || v.Distance>70) break;
                if(!v.Site.CableOutlet(out var outlet) || outlet.Kind!=HomeKind.FieldDoor || v.Rising.ContainsKey(outlet.Id)) continue;
                var local=new Ray(v.Root.InverseTransformPoint(ray.origin),v.Root.InverseTransformDirection(ray.direction));
                if(!PowerPort.Hit(HomeField.DoorPort(outlet),local,reach,out _)) continue;
                homeView=v;
                atShelter=true;
                focus=Use.Home;
                Prompt=v.Site.Cable.Plugged?"E   Stow the power cable":PostPrompt(v,outlet,hit);
                if(v.Site.Power.Dark) Prompt+="    No power";
                return true;
            }
            if(Home.AimPort(ray,out portShip,HomeReach)) { view=null; key=fitting=0; return AimShipPort(); }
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
            if(view==null) return false;
            string prompt=null;
            if(fitting!=0 && view.Site.Fittings.TryGetValue(fitting,out var thing))
                prompt=thing.Kind switch
                {
                    HomeKind.Greenhouse when thing.State==Greenhouse.Frame=>view.Site.Crews.Count==0?"Place a robot at this home":"Greenhouse frame    Keep clear for the robot",
                    HomeKind.Greenhouse=>thing.State==Greenhouse.Open?"E   Close greenhouse door":"E   Open greenhouse door",
                    HomeKind.Charger when thing.Solo && view.Site.Crews.TryGetValue(fitting,out var builders) && builders.Pad==0=>
                        $"E   Add second robot and dock    {(Creative?"Free":HomeCost.Of(thing).Words)}    {Home.About(view,thing)}",
                    HomeKind.SolarArray=>thing.Folded?"E   Unfold solar array     F   Pack onto Dray ramp":"E   Fold solar array    "+Status(view,thing),
                    HomeKind.Heater or HomeKind.Cooler when !view.Site.Power.PanelsPowered=>"Needs power. "+HomeField.PowerTip(view.Site,Creative),
                    HomeKind.Heater or HomeKind.Cooler when view.Site.Facing(thing) is HomeAir.Gas g && g.Heater!=thing.Id=>"Use the first thermostat",
                    HomeKind.Cooler when view.Site.Facing(thing) is { Blocked:true } blocked=>
                        (blocked.Target==0?"Outlet blocked. ":"")+"Clear grille or use an outside wall",
                    // The room face already shows the setting. The exhaust and an open room do not.
                    HomeKind.Heater or HomeKind.Cooler when view.Site.Facing(thing)!=null && !HomeBoard.AtOutlet(view,thing,eyes.transform.position)=>
                        Thermostat(thing),
                    HomeKind.Heater or HomeKind.Cooler=>Thermostat(thing)+"     "+(thing.Target==0?"Off":Settings.Heat(thing.Target*1.8f+32)),
                    HomeKind.Thermometer when view.Site.Power.PanelsPowered && view.Site.OnWindow(thing)=>(thing.State&HomeFitting.On)!=0?
                        "Reading through the glass     E   Read this side":"Reading this side     E   Read through the glass",
                    HomeKind.Lamp=>(thing.State&HomeFitting.On)!=0?"E   Switch off":"E   Switch on",
                    HomeKind.SandBed when view.Site.Beds.TryGetValue(fitting,out var bed)=>
                        SandPrompt(view,thing,bed),
                    HomeKind.OilTank=>OilPrompt(view,thing),
                    HomeKind.Compost=>"E   Compost bin     "+HomeCompost.Status(view.Site,thing),
                    HomeKind.DrayOutline=>view.Site.Ships.TryGetValue(fitting,out var order)?order.Prompt(view.Site,thing,Creative):
                        !view.Site.Lockers[fitting].Empty?"E   Collect returns":
                        view.Site.DrayBerth(thing)?Creative?"E   Order a Dray    F   Plan a Turnstone (construction unavailable)":$"E   Order a Dray    F   Plan a Turnstone for {CourierManifest.TurnstoneBars} hard alloy bars (construction unavailable)":HomeLedger.Explain(HomeRefusal.ShipBerth),
                    HomeKind.Locker=>"E   Open locker",
                    HomeKind.Chair when Feet.Grounded && !Build.Active && Crew?.ChairBusy(view.Site,thing)!=true=>HandsFull?"Hands full":"E   Sit down",
                    // With something in his hands nobody opens it, and then it must not say so.
                    HomeKind.Furnace=>HandsFull?FurnaceHands(view.Site,fitting):FurnacePrompt(view.Site,fitting),
                    HomeKind.Printer=>Goods.PromptAt(view,fitting),
                    HomeKind.Panel=>HomeBoard.PanelPrompt(view.Site),
                    HomeKind.PowerPost=>PostPrompt(view,thing,hit),
                    _=>null
                };
            else if(view.Site.Parts.TryGetValue(key,out var part) && DoorContact(view,part,hit))
            {
                prompt=part.Is(HomePart.Open)?"E   Close door":"E   Open door";
                if(part.Is(HomePart.Open) && part.Is(HomePart.AutoClose) && !view.Site.Power.Live) prompt+="    Auto-close needs power";
                homeDoor=true;
                if(Creative && !warnedAboutAir && view.Doors.Exists(d=>d.Key==key && (d.Inner==HomeAir.Outdoors || d.Outer==HomeAir.Outdoors)))
                {
                    warnedAboutAir=true;
                    Notify("An open door lets warmth and air out",5);
                }
            }
            // What has no switch still says how it is doing.
            if(prompt==null && fitting!=0 && view.Site.Fittings.TryGetValue(fitting,out var dumb) && (Status(view,dumb) ?? Home.About(view,dumb)) is string state)
            {
                promptMachine=dumb.Kind;
                Prompt=HomeShape.Name(dumb.Kind)+"    "+state;
                if(dumb.Solo && view.Site.Crews.TryGetValue(fitting,out var paving) && paving.Pad!=0)
                    Prompt+="    After paving, press E here to add a second robot";
                return true;
            }
            if(prompt==null) return false;
            if(fitting!=0 && view.Site.Fittings.TryGetValue(fitting,out var machine)) promptMachine=machine.Kind;
            homeView=view;
            homeKey=key;
            homeFitting=fitting;
            focus=Use.Home;
            if(promptMachine==HomeKind.Printer && !HandsFull)
            {
                var printer=Benches.State(view.Site,fitting);
                OfferAction(Alternative.Storage,printer.Finished?"Take print":"Open printer",label:$"Storage   {view.Site.Lockers[fitting].Kg:0} kg");
            }
            if(!Build.Active && TipBox(out var box))
            {
                string tip=$"Tip in {box.Filled*Stuff.LumpKg:0} kg";
                if(HandsFull) prompt="E   "+tip+" from the box";
                else OfferAction(Alternative.Tip,"Open furnace",box,label:tip);
            }
            Prompt=prompt;
            return true;
        }

        HomeField.FireCache aimedFire;
        internal string FurnaceAction { get; private set; }

        string FurnacePrompt(HomeSite site,ushort id)
        {
            if(aimedFire.Changed(site,Furnaces.Of(site,id),site.Lockers[id],Creative))
            {
                const string open="E   Open the furnace";
                string reading=HomeField.Fire(site,id,brief:true,creative:Creative);
                FurnaceAction=reading+"\n"+open;
            }
            return FurnaceAction;
        }

        internal bool AtFurnace(out HomeField.View view,out HomeFitting fitting)
        {
            view=homeView;
            fitting=default;
            if(focus!=Use.Home || promptMachine!=HomeKind.Furnace || Pack.Open || view==null || !view.Root ||
                !view.Site.Fittings.TryGetValue(homeFitting,out fitting) || fitting.Kind!=HomeKind.Furnace) return false;
            return true;
        }

        string SandPrompt(HomeField.View view,HomeFitting fitting,FloraStarterTray bed)
        {
            string pair=FounderPrompt(view.Site,fitting.Id);
            // The visor has two rows. An awake family needs the first to itself.
            string split=pair.EndsWith("\n")?"    ":"\n";
            return pair+bed.Prompt(fitting,Settings)+split+KeeperSupply.Prompt(fitting)+
                (FoundersAt(view.Site.Id,fitting.Id)==null?"    "+KeeperNursery.Preview(view.Site,fitting,view.Sky,Settings.celsius):"");
        }

        string Status(HomeField.View view,in HomeFitting f)
        {
            var power=view.Site.Power;
            bool hidden=(f.State&HomeFitting.Shade)!=0, stopped=(f.State&HomeFitting.Stopped)!=0;
            HomeReason why;
            float kw;
            switch(f.Kind)
            {
                case HomeKind.Thermometer: return power.PanelsPowered?null:"No power";
                case HomeKind.AirUnit:
                    var gas=view.Site.Air.At(view.Site.RoomAt(f.Position+Vector3.up*.3f));
                    return power.Share<.01f?"No power":gas==null?"The room is open":gas.Exposed?view.Open.Good?"Door open. Good air outside":"Door open":power.Share<.995f?$"Slow. Power for {100*power.Share:0}%":gas.Oxygen<98.5?"Filling the room":"Running";
                case HomeKind.SolarArray:
                case HomeKind.Solar: kw=HomeSources.Solar(view.Sky,f,out why); break;
                case HomeKind.Turbine: kw=HomeSources.Wind(view.Sky,hidden,ref stopped,out why,power.Room(f.Id)); break;
                case HomeKind.Press:
                    return $"{(power.Now.Press>.005?$"{HomePower.Pressing*power.Now.Press:0} blocks an hour":view.Site.Stock>=HomeLedger.Heap?"Yard is full":"Waits for spare sun or wind")}    {view.Site.Stock:N0} blocks here";
                default: return null;
            }
            return $"{HomeBoard.KW(kw)} kW    {HomeSources.Explain(why,view.Sky.Speed*(hidden && f.Kind==HomeKind.Turbine?HomeSources.Lee:1))}".TrimEnd();
        }

        // The post has a lever above and the reel below.
        bool atLever, atPlug, atShelter;
        internal bool HandsFull => Full || Home?.Carried!=null;
        bool Full => Cells.Held!=null || Freight?.CarriedBy(FreightPeer)!=null;
        int portShip=-1;
        string PostPrompt(HomeField.View view,in HomeFitting post,in RaycastHit hit)
        {
            var cable=view.Site.Cable;
            if(cable.Carrier==FreightPeer) return "E   Stow the power cable";
            if(cable.Carrier>=0) return (Crew?.Pilot(cable.Carrier)?.Name??"A crewmate")+" has the power cable";
            if(cable.Lies) return "E   Wind in the power cable";
            if(!cable.Plugged) return Full?"Hands full":"E   Take the power cable";
            atLever=view.Root.InverseTransformPoint(hit.point).y-post.Position.y>.8f;
            // First what a press does, then what happens now.
            return !atLever?"E   Stow the power cable":cable.Lever switch
            {
                HomeLever.FromShip=>"E   Switch off     The ship is charging your home",
                HomeLever.ToShip=>$"E   {HomeBoard.ChargeHome}     Your home is charging the ship",
                _=>"E   Let your home charge the ship     Charging is off"
            };
        }
        static HomeLever Next(HomeLever lever) => lever switch { HomeLever.FromShip=>HomeLever.Off, HomeLever.Off=>HomeLever.ToShip, _=>HomeLever.FromShip };

        static string PumpCableStow(HomeSite site)
        {
            return site.CableOutlet(out var outlet) && outlet.Kind==HomeKind.FieldDoor
                ?"Oil pump connected. Stow the power cable at the shelter socket."
                :"Oil pump connected. Stow the power cable at the power post.";
        }

        bool AimShipPort()
        {
            var carried=Home.Carried;
            if(Home.PumpAt(portShip))
            {
                Prompt=carried==null?"Oil pump connected. Unplug at the pump":
                    Home.CableTarget(carried,out _)?"Oil pump connected. Use another ship socket":PumpCableStow(carried);
                return true;
            }
            var fed=Home.Fed(portShip);
            if(fed==null && carried==null && portShip==FreightPeer && Cutter.Tripod is { Remote:false } tripod)
            {
                Prompt=tripod.Connected?"Tripod connected. Unplug at the tripod":"Plug in at the top of the tripod";
                return true;
            }
            var site=fed??carried;
            if(site==null) { Prompt="Bring the power cable from your shelter or power post"; return true; }
            var why=Home.AtPort(FreightPeer,portShip,site);
            if(why!=HomeRefusal.None) { Prompt=HomeLedger.Explain(why); return true; }
            Prompt=fed!=null?"E   Unplug the power cable":"E   Connect the power cable";
            homeView=Home.Of(site);
            focus=Use.Home;
            return true;
        }

        // What ship services charge for the same work, in stock instead of credits.
        internal int RepairKg => Lost || damage.Debris?0:CeilToInt(Manifest.RepairCost(this)*(CourierManifest.StockKg/(float)CourierManifest.StockPrice));
        internal bool Mendable(HomeSite site) => Board.Page==2 && site.Cable.Plugged && site.Cable.Ship==FreightPeer && Crew?.Visiting!=true && RepairKg>0;

        // Paid for. The ship's own systems do the rest.
        internal void Mended()
        {
            damage.Service();
            Notify("Ship mended with blocks from home",3);
            SwitchSound(true);
            Home.Touch();
        }

        bool AtTank(HomeField.View view,in HomeFitting tank) =>
            Vector3.Distance(eyes.transform.position,view.Root.TransformPoint(tank.Inlet))<=HeldTools.TankReach;

        string Thermostat(in HomeFitting dial)
        {
            if(dial.Target==HomeAir.MaxTarget) return "E   Cooler";
            if(dial.Target>0) OfferAction(Alternative.Cooler,"Warmer",label:"Cooler");
            return "E   Warmer";
        }

        string OilPrompt(HomeField.View view,in HomeFitting tank)
        {
            string label=$"Oil tank    {tank.OilGrams} / {HomeFitting.OilLimit} g";
            if(Pack.Held!=Inventory.Tool.Canister || Pack.CanisterSlot<0) return label+"    Hold an oil canister";
            if(!AtTank(view,tank)) return label+"    Move closer to the inlet";
            int grams=(int)Pack.Store.Slots[Pack.CanisterSlot].Charge;
            int give=Mathf.Min(grams,HomeFitting.OilLimit-tank.OilGrams);
            int take=Mathf.Min(ItemStack.OilCapacity-grams,tank.OilGrams);
            if(Tools.OilTime>0) return label;
            if(give>0 && take>0) OfferAction(Alternative.Draw,$"Pour {give} g",label:$"Draw {take} g");
            if(give>0) return $"E   Pour {give} g    "+label;
            if(take>0) return $"E   Draw {take} g    "+label;
            return label+(grams==0?"    Tank empty":"    Tank full");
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

        void OtherHomeAction()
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
                    int grams=KeeperSupply.Skins(fitting);
                    var no=Home.Submit(new HomeEdit { Action=HomeAction.SetState, Site=site.Id, Revision=site.Revision,
                        Fitting=fitting.Id, Kind=HomeKind.SandBed, Amount=grams==0?KeeperSupply.Ration:-grams });
                    if(no!=HomeRefusal.None) BedRefused(no);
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
            }
            if(homeView!=null && homeView.Site.Ships.TryGetValue(homeFitting,out var order))
            {
                SubmitShipOrder(homeView.Site,order.Returning?HomeShipOrder.Request.Collect:
                    Hands.Held(Act.Run)?HomeShipOrder.Request.Cancel:HomeShipOrder.Request.Give);
                return;
            }
        }

        internal void MendHome(HomeSite home)
        {
            var no=Home.Submit(new HomeEdit { Action=HomeAction.Repair, Site=home.Id, Revision=home.Revision, Amount=RepairKg });
            if(no!=HomeRefusal.None) Notify(HomeLedger.Explain(no),1.8f);
            else if(Crew?.Active!=true || Crew.IsHost) Mended();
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
            else if(cable.Carrier==FreightPeer || cable.Lies || cable.Plugged && (atShelter || !atLever)) no=Home.Ask(site,CableAsk.Stow);
            else if(cable.Plugged) no=Home.Ask(site,CableAsk.Lever,0,Next(cable.Lever));
            else if(Full) return;
            else no=Home.Ask(site,CableAsk.Take);
            if(no!=HomeRefusal.None) Notify(HomeLedger.Explain(no),1.8f);
        }

        internal void BedRefused(HomeRefusal no) => Notify(no switch
        {
            HomeRefusal.Stock=>$"Store {KeeperSupply.Ration} g of Panewort skins at home",
            HomeRefusal.LockerFull=>"Make room for skins in a home locker",
            HomeRefusal.Changed=>"Check the sand bed again",
            _=>HomeLedger.Explain(no)
        },1.8f);

        void HandleHome(byte doorFlag=HomePart.Open,bool cooler=false)
        {
            if(homeView==null) return;
            if(atWire)
            {
                if(wireRequest is HomeShipOrder.Request request) SubmitShipOrder(homeView.Site,request);
                return;
            }
            if(tipped) { Home.Right(homeView,robot.charger,robot.robot); return; }
            if(atPlug || atShelter || portShip>=0) { HandlePost(homeView.Site); return; }
            var site=homeView.Site;
            var edit=new HomeEdit { Action=HomeAction.SetState, Site=site.Id, Revision=site.Revision, Key=homeKey, Fitting=homeFitting };
            if(homeFitting!=0)
            {
                if(!site.Fittings.TryGetValue(homeFitting,out var thing)) return;
                if(thing.Kind==HomeKind.Chair)
                {
                    if(!HandsFull) SitAtHome(homeView,thing);
                    return;
                }
                if(thing.Kind==HomeKind.Furnace && HandsFull) { if(!Build.Active) HandleBox(); return; }
                if(thing.Kind==HomeKind.OilTank)
                {
                    int slot=Pack.CanisterSlot;
                    TransferOil(thing,thing.OilGrams==HomeFitting.OilLimit || slot>=0 && Pack.Store.Slots[slot].Charge==0);
                    return;
                }
                if(thing.Kind==HomeKind.DrayOutline)
                {
                    if(!site.Ships.ContainsKey(homeFitting) && site.Lockers[homeFitting].Empty)
                        SubmitShipOrder(site,HomeShipOrder.Request.Start);
                    else OpenLocker(site,homeFitting);
                    return;
                }
                if(thing.Kind==HomeKind.Panel) { Board.Press(site); return; }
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
                    if(!site.Power.PanelsPowered) return;
                    if(site.Facing(thing) is HomeAir.Gas g && g.Heater!=thing.Id) return;
                    if(thing.Kind==HomeKind.Cooler && site.Facing(thing) is { Blocked:true }) return;
                    if(thing.Target==HomeAir.MaxTarget) cooler=true;
                    edit.State=(byte)Math.Clamp(thing.Target+(cooler?-1:1),0,HomeAir.MaxTarget);
                    if(edit.State==thing.Target) return;
                }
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
            ShareLocker();
        }

        // A guest moves things in a home through its host.
        internal void ShareLocker()
        {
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
        // Above the dot, clear of the action prompt below it.
        void HoldBar(float x,float h,float share)
        {
            if(share<=0) return;
            Fill(x-41,h*.5f-28,82,6,new Color(0,0,0,.5f));
            Fill(x-40,h*.5f-27,80*Clamp01(share),4,Brass);
        }

        readonly GUIContent buildTitle=new();

        float BuildPanelTop(float h) => h-182-(game.Prompt.Length>0 || game.Target!=null?46:0);

        // The part in hand, what it weighs and what is left, or why it will not go there.
        void DrawBuild(float w,float h)
        {
            var build=game.Build;
            if(build?.Active!=true) return;
            float x=w*.5f;
            bool no=build.Aimed && build.Why!=HomeRefusal.None;
            Fill(x-2,h*.5f-2,4,4,no?Brass:Ivory);
            if(game.Pack.Held==Inventory.Tool.Kit) HoldBar(x,h,build.RemovalProgress);
            bool sized=build.Ready && build.Kind==HomeWheel.Room, scarce=build.Scarce;
            // Leave room for stock without wrapping the frame prices and paint.
            float reserved=sized?32:190;
            face.fontSize=17;
            buildTitle.text=build.Card;
            float wide=Max(740,Ceil(face.CalcSize(buildTitle).x)+reserved);
            float left=x-wide/2, y=BuildPanelTop(h)+20;
            Plate(new Rect(left,y-20,wide,75),panel);
            Text(left+16,y-17,build.Card,17,sized && scarce?Brass:Ivory,wide-reserved);
            if(!sized && !build.Shutting && game.Pack.Held!=Inventory.Tool.Fitting) Text(left+wide-166,y-15,game.Creative?"Free":build.Cost>0 && !scarce?$"{build.Stock-build.Cost:N0} blocks left":$"{build.Stock:N0} blocks",15,scarce?Brass:SteelText,150,true);
            Text(left+16,y+7,build.Note,14,no || sized && scarce?Brass:Ivory,wide-32);
            Text(left+16,y+28,build.Keys,13,SteelText,wide-32);
        }
    }
}

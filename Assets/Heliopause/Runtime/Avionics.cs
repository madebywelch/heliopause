using UnityEngine;

namespace Heliopause
{
    public sealed class Avionics : MonoBehaviour
    {
        [SerializeField] Expedition game;
        [SerializeField] Font typeface;
        [SerializeField] Material graphics;
        readonly Panel[] screens=new Panel[3], keys=new Panel[3];
        Panel nook;
        Material ink;
        float next;
        int focus=-1;
        bool wide,dragging;
        Transform terrain;
        const int ThrottleFocus=28;
        const float Sweep=132;
        static readonly Vector2 Dial=new(-121,-6);
        static readonly Color Red=new(1,.13f,.10f);
        readonly Vector3[] returns=new Vector3[96];
        int echoes;
        const string Glyphs="ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789ak.-+°:%/ >";
        static readonly Color Cyan=new(.23f,.88f,.93f);
        static readonly Color White=new(.81f,.93f,.98f);
        static readonly Color Muted=new(.29f,.47f,.55f);
        static readonly Color Grid=new(.035f,.107f,.143f);
        static readonly Color Gold=new(1,.50f,.15f);
        static readonly string[] Labels={"ZOOM","HOV","ORB","SEA","TIME","INST","IGN","-1%","+1%","GEAR","MAP","EXT","CAB","TASK","READ","HEAT","FAN","DECK"};
        static readonly string[] Action={"Zoom","Hover","Orbit","Ocean","Warp","Instruments","Engine","Decrease","Increase","Gear","Chart","Porch","Cabin","Galley","Reading","Heater","Ventilation","Deck"};
        static readonly string[] Circuits={"Cabin","Galley","Reading","Chart","Heater","Ventilation","Deck","Washroom","Porch","Landing"};

        static readonly string[] CircuitTitles=System.Array.ConvertAll(Circuits,s=>s.ToUpperInvariant());

#if UNITY_EDITOR
        public void Initialize(Expedition owner,Material shader)
        {
            game=owner;
            graphics=shader;
            typeface=UnityEditor.AssetDatabase.LoadAssetAtPath<Font>("Assets/TextMesh Pro/Fonts/LiberationSans.ttf");
        }
#endif
        Panel Mount(string id,Vector3 p,Quaternion q)
        {
            var t=new GameObject(id).transform;
            t.SetParent(transform,false);
            t.SetPositionAndRotation(p,q);
            return new Panel(t,typeface,ink);
        }

        void Start()
        {
            ink=new Material(graphics);
            Vector3 pivot=new(0,0,1.747f);
            for(int i=0;i<3;i++)
            {
                var turn=Quaternion.Euler(0,(i-1)*23,0);
                var screen=Quaternion.Euler(21,0,0);
                var rail=Quaternion.Euler(48,0,0);
                screens[i]=Mount("MFD "+i,pivot+turn*(new Vector3(0,.94f,3.297f)-pivot+screen*Vector3.back*.168f),turn*screen);
                keys[i]=Mount("Controls "+i,pivot+turn*(new Vector3(0,.756f,3.046f)-pivot+rail*Vector3.back*.092f),turn*rail);
            }
            nook=Mount("Weather dial",new(1.501f,1.378f,.607f),Quaternion.Euler(0,90,0));
            Scan();
            Draw();
        }

        void OnDestroy()
        {
            foreach(var p in screens) p?.Dispose();
            foreach(var p in keys) p?.Dispose();
            nook?.Dispose();
            if(ink) Destroy(ink);
        }

        void Scan()
        {
            terrain=game.weather.landscape.Find("Basalt shelf/Lava benches");
            if(!terrain || !terrain.TryGetComponent<MeshCollider>(out var rock))
            {
                terrain=null;
                return;
            }
            for(int i=0;i<96;i++)
            {
                float a=i*3.75f;
                Vector3 direction=Quaternion.Euler(0,a,0)*Vector3.forward;
                for(float r=5;r<37;r+=.5f)
                {
                    if(!rock.Raycast(new Ray(direction*r+Vector3.up*15,Vector3.down),out var hit,15.95f)) continue;
                    returns[echoes++]=terrain.InverseTransformPoint(hit.point);
                    break;
                }
            }
        }

        public string PointAt(Vector3 origin,Vector3 direction,bool click,bool held)
        {
            int previous=focus;
            focus=-1;
            if(nook==null || game.PowerPercent<=0) { dragging=false; return null; }
            bool power=game.systems.IsOn("Instruments");
            if(!held || click || !power || !game.EngineOn) dragging=false;

            if(power && game.EngineOn && screens[1].Hit(origin,direction,out var cursor))
            {
                var delta=cursor-Dial;
                float angle=Mathf.Atan2(delta.x,delta.y)*Mathf.Rad2Deg;
                bool over=delta.sqrMagnitude>=58*58 && delta.sqrMagnitude<=112*112 && Mathf.Abs(angle)<=Sweep+9;
                if(over || dragging)
                {
                    focus=ThrottleFocus;
                    if(click) { dragging=true; game.SwitchSound(true); }
                    if(dragging && delta.sqrMagnitude>24*24)
                    {
                        // Keep the captured thumb on its own end stop when crossing
                        // the gap at six o'clock. Releasing re-arms either endpoint.
                        if(!click)
                        {
                            float current=Mathf.Lerp(-Sweep,Sweep,game.Throttle);
                            angle=current+Mathf.DeltaAngle(current,angle);
                        }
                        game.SetThrottle(Mathf.InverseLerp(-Sweep,Sweep,angle));
                    }
                    return "Throttle";
                }
            }
            if(dragging) return "Throttle";
            for(int i=0;i<keys.Length;i++)
            {
                if(!keys[i].Hit(origin,direction,out var k) || Mathf.Abs(k.y)>21 || Mathf.Abs(k.x)>=192) continue;
                int index=i*6+(int)((k.x+192)/64);
                if(Enabled(index,power)) focus=index;
                break;
            }
            if(focus<0 && power && screens[2].Hit(origin,direction,out var p))
            {
                int col=p.x>=0 ? 1 : 0;
                float x=p.x-(col==1 ? 12 : -224);
                int row=Mathf.FloorToInt((26-p.y)/32);
                if(x>=0 && x<212 && row>=0 && row<5) focus=18+col*5+row;
            }
            if(previous!=focus) next=0;
            if(focus<0) return null;
            string command=focus<18 ? Action[focus] : Circuits[focus-18];
            if(click)
            {
                if(command=="Zoom") wide=!wide;
                else if(focus<5 || focus>=6 && focus<=9) game.HelmAction(command);
                else game.systems.Toggle(command);
                bool enabled=focus switch
                {
                    0=>wide,4=>game.Warp>1,6=>game.EngineOn,7=>false,9=>game.GearDown,
                    1 or 2 or 3 or 8=>true,_=>game.systems.IsOn(command)
                };
                game.SwitchSound(enabled);
                next=0;
            }
            return focus switch
            {
                0 => wide ? "Zoom in" : "Zoom out",
                1 => game.Local.Active ? "Brake to hover" : "Lift off",
                2 => game.InOrbit ? "Deorbit to shore" : "Guide to orbit",
                3 => "Approach ocean",
                4 => "Time warp",
                6 => game.EngineOn ? "Cut engine" : "Start engine",
                7 => "Throttle -1%",
                8 => "Throttle +1%",
                9 => game.GearDown ? "Retract gear" : "Deploy gear",
                10 => "Chart light",
                11 => "Porch light",
                _ => command
            };
        }

        bool Enabled(int index,bool power) => index switch
        {
            0 => power && !game.InOrbit && !game.Afloat,
            1 => game.EngineOn && !game.InOrbit,
            2 => game.EngineOn && game.Local.Guidance<=0,
            3 => game.EngineOn && game.InOrbit,
            4 => game.InOrbit,
            7 => game.EngineOn && game.Throttle>0,
            8 => game.EngineOn && game.Throttle<1,
            _ => true
        };

        void LateUpdate()
        {
            if(game.Paused || game.Lost || game.Exterior || game.PowerPercent<=0 || game.Seat!=Expedition.Station.Helm)
            {
                dragging=false;
                focus=-1;
            }
            if(game.Paused) return;
            if(Time.time>=next)
            {
                next=Time.time+.10f;
                Draw();
            }
            else if(dragging)
            {
                Flight(screens[1]);
                screens[1].Present();
            }
        }

        void Draw()
        {
            typeface.RequestCharactersInTexture(Glyphs,64);
            ink.mainTexture=typeface.material.mainTexture;
            bool power=game.systems.IsOn("Instruments");
            if(power && game.PowerPercent>0)
            {
                Navigation(screens[0]);
                Flight(screens[1]);
                Environment(screens[2]);
                var wind=game.weather.Airflow.Wind;
                nook.Circle(Vector2.zero,66,1.7f,Muted);
                float bearing=game.InOrbit?Mathf.PI*.5f-(float)game.Path.Angle:Mathf.Atan2(-wind.x,-wind.z);
                var tip=new Vector2(Mathf.Sin(bearing),Mathf.Cos(bearing));
                nook.Line(tip*46,tip*69,6,Gold);
                nook.Text(0,10,game.InOrbit?"ALT KM":"M/S",12,Muted,true);
                nook.Text(0,-22,game.InOrbit?$"{game.Altitude/1000:0}":$"{wind.magnitude:0.0}",25,Cyan,true);
            }
            nook.Present();
            for(int i=0;i<3;i++)
            {
                screens[i].Present();
                var panel=keys[i];
                for(int j=0;j<6 && game.PowerPercent>0;j++)
                {
                    int n=i*6+j;
                    float x=(j-2.5f)*64;
                    bool lit=n switch
                    {
                        0=>wide,1=>game.Local.Active,2=>game.Local.Guidance>0,3=>game.WaterSite,4=>game.Warp>1,
                        6=>game.EngineOn,7 or 8=>false,9=>game.GearDown,_=>game.systems.IsOn(Action[n])
                    };
                    bool active=Enabled(n,power);
                    panel.Text(x,-5,Labels[n],13,active ? focus==n?Gold:White : Muted,true);
                    if(lit && active) panel.Bar(x-8,12,16,2.5f,Cyan);
                }
                panel.Present();
            }
        }

        static void Header(Panel p,string name,string state,bool warn=false)
        {
            p.Bar(-235,124,4,19,Cyan);
            p.Text(-221,117,name,18,White);
            p.Text(152,118,state,14,warn?Gold:Cyan,true);
            p.Bar(-237,100,474,1.5f,Grid);
        }

        static void Readout(Panel p,float y,string key,string value,Color color)
        {
            p.Text(14,y+14,key,14,Muted);
            p.Text(14,y-14,value,24,color);
        }

        void Navigation(Panel p)
        {
            var c=new Vector2(-119,-12);
            bool sea=game.WaterSite;
            bool scanning=game.damage.DishIntact && terrain && terrain.gameObject.activeInHierarchy && !sea;
            if(game.InOrbit)
            {
                Header(p,"NAVIGATION","ORBITAL");
                var (low,high)=game.Path.Apsides();
                p.Circle(c,94,2,Grid);
                p.Circle(c,58,3,Muted);
                float phase=(float)game.Path.Angle;
                var craft=c+94*new Vector2(Mathf.Cos(phase),Mathf.Sin(phase));
                p.Line(c,craft,2,Muted);
                p.Circle(craft,6,6,Gold);
                p.Text(c.x,c.y-6,$"{Mathf.Repeat(phase*Mathf.Rad2Deg,360):000}°",20,White,true);
                Readout(p,55,"PERIAPSIS",$"{low*.001:0.0} KM",White);
                Readout(p,-8,"APOAPSIS",$"{high*.001:0.0} KM",White);
                Readout(p,-71,"TIME WARP",$"{game.Warp}X",Cyan);
                p.Text(0,-134,$"YAW  {game.Attitude.x:0}°      /      PITCH  {game.Attitude.y:0}°",16,White,true);
                return;
            }
            bool failed=!game.damage.DishIntact || !terrain;
            Header(p,"NAVIGATION",failed?"SCAN FAILED":game.Afloat?"SWELL":scanning?"LOCAL RADAR":"INERTIAL",failed);
            p.Circle(c,95,1.7f,Grid);
            for(int i=0;i<36;i++)
            {
                var d=Direction(i*10);
                p.Line(c+d*95,c+d*(i%3==0?85:91),1.8f,Muted);
            }
            if(game.Afloat)
            {
                var tilt=game.weather.sea.Tilt;
                var horizon=Direction(90+tilt.y)*86;
                var mid=c-Vector2.up*Mathf.Clamp(tilt.x*4,-50,50);
                p.Line(mid-horizon,mid+horizon,3,Cyan);
                p.Bar(c.x-35,c.y,25,3,White);
                p.Bar(c.x+10,c.y,25,3,White);
                Readout(p,55,"PITCH",$"{tilt.x:0.0}°",White);
                Readout(p,-8,"ROLL",$"{tilt.y:0.0}°",White);
                Readout(p,-71,"HEAVE",$"{-game.weather.sea.transform.position.y-OpenOcean.Draft:0.00} M",Cyan);
            }
            else
            {
                float range=wide?50:25;
                Vector2 Plot(Vector3 v)=>new Vector2(v.x,v.z)*92/range;
                for(int i=1;i<=2;i++) p.Circle(c,i*31,1.5f,Grid);
                p.Line(c+Vector2.up*84,c-Vector2.up*84,1.5f,Grid);
                p.Line(c+Vector2.left*84,c-Vector2.left*84,1.5f,Grid);
                if(scanning)
                {
                    for(int i=0;i<echoes;i++)
                    {
                        var q=Plot(game.Rotation*terrain.TransformPoint(returns[i]));
                        if(q.sqrMagnitude<92*92) p.Bar(c.x+q.x-2,c.y+q.y,4,5,Muted);
                    }
                }
                bool probe=scanning && game.probe && !game.HasData;
                var offset=probe?game.Rotation*game.probe.position:-game.Local.Position;
                var flat=new Vector2(offset.x,offset.z);
                var marker=c+Vector2.ClampMagnitude(Plot(offset),92);
                p.Circle(marker,7,3,Gold);
                var forward=game.Rotation*Vector3.forward;
                var nose=new Vector2(forward.x,forward.z).normalized;
                var wing=Vector2.Perpendicular(nose)*6;
                p.Line(c+wing-nose*5,c+nose*8,3,Cyan);
                p.Line(c-wing-nose*5,c+nose*8,3,Cyan);
                float bearing=Mathf.Repeat(Mathf.Atan2(offset.x,offset.z)*Mathf.Rad2Deg,360);
                Readout(p,55,probe?"RECORDER":"LANDING SITE",$"{flat.magnitude:0.0} M",Gold);
                Readout(p,-8,"BEARING",flat.magnitude<.1f?"CENTERED":$"{bearing:000}°",White);
                Readout(p,-71,scanning?"RADAR RANGE":"MAP RANGE",$"{range:0} M",Cyan);
            }
            var wind=game.weather.Airflow.Wind;
            var from=Mathf.Repeat(Mathf.Atan2(-wind.x,-wind.z)*Mathf.Rad2Deg,360);
            var axis=game.Rotation*Vector3.forward;
            float heading=Mathf.Repeat(Mathf.Atan2(axis.x,axis.z)*Mathf.Rad2Deg,360);
            p.Text(0,-134,$"HDG  {heading:000}°   /   WIND  {wind.magnitude:0.0} M/S  FROM  {from:000}°",16,White,true);
        }

        static Vector2 Direction(float degrees)
        {
            float a=degrees*Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(a),Mathf.Cos(a));
        }

        void Flight(Panel p)
        {
            bool flying=game.Local.Active;
            bool orbit=game.InOrbit;
            bool approach=flying && game.Local.Clearance<40 && game.VerticalSpeed<0;
            float contact=game.Local.ContactSpeed;
            var rate=game.VerticalSpeed;
            var state=orbit?"ORBIT":game.Local.Guidance!=0?game.Local.Phase:flying?rate>1?"CLIMB":rate< -1?"DESCENT":"HOVER":game.Afloat?"AFLOAT":"LANDED";
            Header(p,"PROPULSION",state);
            string gear=game.GearDown ? $"GEAR {game.damage.LegsIntact}/4" : "GEAR UP";
            p.Text(-16,118,gear,14,game.damage.LegsIntact<4 || !game.GearDown && approach?Gold:White,true);
            float throttle=game.Throttle;
            bool engine=game.EngineOn;
            Color tint=focus==ThrottleFocus?Gold:Cyan;
            p.Circle(Dial,87,8,Grid,2*Sweep,-Sweep);
            if(engine)
            {
                if(!orbit)
                {
                    p.Circle(Dial,96,2.5f,Cyan,2*Sweep*.35f,-Sweep*.6f);
                    if(!flying) p.Circle(Dial,96,2.5f,Gold,2*Sweep*.45f,Sweep*.1f);
                }
                for(int i=0;i<=20;i++)
                {
                    Vector2 d=Direction((i-10)*Sweep*.1f);
                    p.Line(Dial+d*77,Dial+d*(i%5==0?65:72),2,Muted);
                }
                p.Circle(Dial,87,8,tint,2*Sweep*throttle,-Sweep);
                var thumb=Dial+Direction((2*throttle-1)*Sweep)*87;
                p.Circle(thumb,6,7,White);
                p.Circle(thumb,3,6,tint);
                p.Text(Dial.x,Dial.y+18,"THROTTLE",14,Muted,true);
                p.Text(Dial.x,Dial.y-26,$"{throttle*100:0}%",40,White,true);
                p.Text(Dial.x,Dial.y-66,dragging?"SETTING":"DRAG",13,tint,true);
            }
            else
            {
                p.Text(Dial.x,Dial.y+10,"ENGINE",16,Muted,true);
                p.Text(Dial.x,Dial.y-29,"OFF",37,Gold,true);
            }
            Readout(p,55,orbit?"ORBITAL SPEED":"SPEED",$"{game.PilotSpeed:0.0} M/S",White);
            if(flying && game.Local.Clearance<1000)
                Readout(p,-8,"CLEARANCE",$"{game.Local.Clearance:0.0} M",White);
            else Readout(p,-8,"ALTITUDE",game.Altitude>=1000?$"{game.Altitude*.001f:0.00} KM":$"{game.Altitude:0.0} M",White);
            if(orbit) Readout(p,-71,"ROLL",$"{game.Bank:0.0}°",White);
            else Readout(p,-71,"VERTICAL RATE",$"{rate:+0.0;-0.0;0.0} M/S",approach && contact>3 ? contact>8?Red:Gold:Cyan);
            string cue;
            Color color=White;
            if(!engine) { cue="IGN   /   START ENGINE"; color=Gold; }
            else if(game.DoorOpen) { cue="CLOSE HATCH"; color=Gold; }
            else if(!game.damage.CanSeal) { cue="REPAIR PRESSURE SEAL"; color=Gold; }
            else if(orbit && throttle<.2f) cue="20% FOR REENTRY   /   T   WARP";
            else if(orbit) cue="R   SHORE      /      O   OCEAN      /      T   WARP";
            else if(throttle<.20f) { cue="RAISE THROTTLE TO 20% FOR LIFT"; color=Gold; }
            else if(!flying && throttle>.55f) { cue="ABOVE 55%   /   LAUNCH RISK"; color=Gold; }
            else if(!flying) cue="H   LIFT      /      R   ASCENT";
            else if(approach && contact>3)
            {
                cue=Mathf.Abs(game.Bank)>20?"LEVEL WINGS":rate< -3?"SPACE   BRAKE   /   LAND AT 3 M/S OR LESS":"BRAKE LATERAL DRIFT";
                color=contact>8?Red:Gold;
            }
            else if(approach && !game.GearDown && !game.WaterSite) { cue="L   DEPLOY LANDING GEAR"; color=Gold; }
            else if(approach && game.damage.LegsIntact<3 && !game.WaterSite) { cue="GEAR DAMAGED"; color=Gold; }
            else if(approach) { cue="TOUCHDOWN RATE SAFE"; color=Cyan; }
            else if(game.Local.Guidance!=0) cue="H   CANCEL GUIDANCE AND HOVER";
            else cue="SPACE / C   ALTITUDE     O   LAND";
            string message=game.Message;
            if(!string.IsNullOrEmpty(message) && message.Length<=20)
            {
                cue=message.ToUpperInvariant();
                color=Gold;
            }
            p.Bar(-235,-107,470,1.5f,Grid);
            p.Text(0,-135,cue,16,color,true);
        }

        void Environment(Panel p)
        {
            var damage=game.damage;
            string state=damage.CanSeal?game.DoorOpen?"HATCH OPEN":"SEALED":
                damage.Fault.StartsWith("Wind")?"SCREEN LEAK":damage.Fault.StartsWith("Obs")?"WINDOW LEAK":damage.Fault.StartsWith("Hatch")?"HATCH LEAK":"HULL LEAK";
            Header(p,"HABITAT",state,!damage.CanSeal || game.DoorOpen);
            float charge=game.PowerPercent;
            float draw=game.PowerDraw;
            Color fuel=charge<10 ? Red : charge<25 ? Gold : Cyan;
            double hours=game.Power.HoursLeft;
            if(double.IsFinite(hours))
            {
                var left=System.TimeSpan.FromHours(hours);
                string estimate=hours>=48 ? $"{left.Days} D" : hours>=1
                    ? $"{(int)hours}H {left.Minutes:00}M" : $"{left.Minutes}M {left.Seconds:00}S";
                p.Text(-15,118,"TIME LEFT  "+estimate,14,hours<5.0/60 ? Red : White,true);
            }
            p.Text(-224,69,"POWER",15,Muted);
            p.Text(-155,68,$"{charge:0.0}%",20,fuel);
            p.Bar(-73,75,125,9,Grid);
            p.Bar(-73,75,125*charge*.01f,9,fuel);
            p.Text(70,69,"LOAD",15,Muted);
            p.Text(128,68,draw>=1000?$"{draw*.001f:0.00} MW":draw<10?$"{draw:0.000} kW":$"{draw:0.0} kW",18,White);
            p.Text(-224,37,$"{game.systems.Fahrenheit:0} °F",20,White);
            p.Text(-132,37,$"{damage.Pressure:0} kPa",20,damage.Pressure<80?Gold:White);
            p.Text(-6,37,$"O2  {game.Air:0}%",18,game.Air<25?Gold:White);
            p.Text(113,37,$"HULL  {damage.Integrity:0}%",17,damage.CanSeal?White:Gold);
            for(int i=0;i<Circuits.Length;i++)
            {
                float x=i<5?-224:12, y=10-(i%5)*32;
                bool power=game.systems.IsOn(Circuits[i]);
                p.Bar(x,y+16,212,1.5f,Grid);
                p.Bar(x,y,4,14,power?Cyan:Grid);
                p.Text(x+15,y-5,CircuitTitles[i],14,focus==18+i?Gold:White);
                p.Text(x+190,y-5,power?"ON":"OFF",14,power?Cyan:Muted,true);
            }
        }
    }
}

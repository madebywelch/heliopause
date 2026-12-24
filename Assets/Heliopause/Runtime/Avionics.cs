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
        bool wide;
        readonly Vector3[] returns=new Vector3[96];
        int echoes;
        const string Glyphs="ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.-+°:%/ >";
        static readonly Color Cyan=new(.23f,.88f,.93f);
        static readonly Color White=new(.81f,.93f,.98f);
        static readonly Color Muted=new(.29f,.47f,.55f);
        static readonly Color Grid=new(.035f,.107f,.143f);
        static readonly Color Gold=new(1,.50f,.15f);
        static readonly string[] Labels={"ZOOM","HOV","ORB","SEA","TIME","INST","IGN","-10","+10","LAND","MAP","EXT","CAB","TASK","READ","HEAT","FAN","DECK"};
        static readonly string[] Action={"Zoom","Hover","Orbit","Ocean","Warp","Instruments","Engine","Decrease","Increase","Landing","Chart","Porch","Cabin","Galley","Reading","Heater","Ventilation","Deck"};
        static readonly string[] Circuits={"Cabin","Galley","Reading","Chart","Heater","Ventilation","Deck","Washroom","Porch","Landing"};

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
            var terrain=game.weather.landscape.Find("Basalt shelf/Lava benches").GetComponent<MeshCollider>();
            for(int i=0;i<96;i++)
            {
                float a=i*3.75f;
                Vector3 direction=Quaternion.Euler(0,a,0)*Vector3.forward;
                for(float r=5;r<37;r+=.5f)
                {
                    if(!terrain.Raycast(new Ray(direction*r+Vector3.up*15,Vector3.down),out var hit,15.95f)) continue;
                    returns[echoes++]=terrain.transform.InverseTransformPoint(hit.point);
                    break;
                }
            }
        }

        public string PointAt(Vector3 origin,Vector3 direction,bool activate)
        {
            focus=-1;
            if(nook==null) return null;
            for(int i=0;i<3;i++)
            {
                if(!keys[i].Hit(origin,direction,out var k) || Mathf.Abs(k.y)>24 || Mathf.Abs(k.x)>192) continue;
                focus=i*6+Mathf.Clamp((int)((k.x+192)/64),0,5);
                break;
            }
            if (focus<0 && game.systems.IsOn("Instruments") && screens[2].Hit(origin,direction,out var p) && Mathf.Abs(p.x)<234 && p.y<58 && p.y> -136)
                focus=18+Mathf.Clamp((int)((58-p.y)/39),0,4)+(p.x>0?5:0);
            if (focus<0) return null;
            string command=focus<18?Action[focus]:Circuits[focus-18];
            if(activate)
            {
                if(command=="Zoom") wide=!wide;
                else if(focus<5 || focus>=6 && focus<=8) game.HelmAction(command);
                else game.systems.Toggle(command);
                Draw();
            }
            return command;
        }

        void LateUpdate()
        {
            if(Time.time<next || game.Paused) return;
            next=Time.time+.10f;
            Draw();
        }

        void Draw()
        {
            typeface.RequestCharactersInTexture(Glyphs,64);
            ink.mainTexture=typeface.material.mainTexture;
            bool power=game.systems.IsOn("Instruments");
            if(power)
            {
                Navigation(screens[0]);
                Flight(screens[1]);
                Environment(screens[2]);
                var wind=game.weather.Airflow.Wind;
                nook.Circle(Vector2.zero,66,1.7f,Muted);
                float bearing=game.InOrbit?(float)game.Path.Angle:Mathf.Atan2(-wind.x,-wind.z);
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
                for(int j=0;j<6;j++)
                {
                    int n=i*6+j;
                    float x=(j-2.5f)*64;
                    bool lit=n switch
                    {
                        0=>wide,1=>game.Hovering,2=>game.InOrbit,3=>game.Afloat,4=>game.Warp>1,
                        6=>game.EngineOn,7 or 8=>false,_=>game.systems.IsOn(Action[n])
                    };
                    panel.Text(x,-5,Labels[n],12,focus==n?Gold:White,true);
                    if(lit) panel.Bar(x-8,12,16,2.5f,Cyan);
                }
                panel.Present();
            }
        }

        static void Header(Panel p,string name,string state)
        {
            p.Bar(-237,124,4,19,Cyan);
            p.Text(-221,118,name,15,White);
            p.Text(161,119,state,13,Cyan,true);
            p.Bar(-237,100,474,1.5f,Grid);
        }

        void Navigation(Panel p)
        {
            Header(p,"01   /   NAVIGATION",game.InOrbit?"INERTIAL":game.Afloat?"SWELL":"LOCAL");
            Vector2 c=new(-108,-22);
            for(int r=1;r<=3;r++) p.Circle(c,36*r,1.16f,Grid);
            for(int i=0;i<36;i++)
            {
                var d=new Vector2(Mathf.Sin(i*.174533f),Mathf.Cos(i*.174533f));
                p.Line(c+d*108,c+d*(i%3==0?98:104),1.7f,Muted);
            }
            p.Line(c+Vector2.up*92,c-Vector2.up*92,1,Grid);
            p.Line(c+Vector2.left*92,c-Vector2.left*92,1,Grid);
            p.Circle(c,6,3,White);
            if(game.InOrbit)
            {
                var (low,high)=game.Path.Apsides();
                p.Circle(c,68,2,Cyan);
                float phase=(float)game.Path.Angle;
                p.Circle(c+68*new Vector2(Mathf.Cos(phase),Mathf.Sin(phase)),5,5,Gold);
                Readout(p,38,55,"PERIAPSIS",$"{low*.001:0.0} KM");
                Readout(p,38,-19,"APOAPSIS",$"{high*.001:0.0} KM");
                Readout(p,38,-93,"CLOCK",$"{game.Warp}X");
            }
            else if(game.Afloat)
            {
                Vector2 t=game.weather.sea.Tilt;
                var horizon=Quaternion.Euler(0,0,-t.y)*Vector3.right*91;
                c.y-=t.x*4;
                p.Line(c-(Vector2)horizon,c+(Vector2)horizon,3,Cyan);
                Readout(p,38,55,"PITCH",$"{t.x:0.0} DEG");
                Readout(p,38,-19,"ROLL",$"{t.y:0.0} DEG");
                Readout(p,38,-93,"HEAVE",$"{-game.weather.sea.transform.position.y-OpenOcean.Draft:0.00} M");
            }
            else
            {
                float range=wide?50:25;
                Vector2 Plot(Vector3 v)=>new Vector2(v.x,v.z)*106/range;
                for(int i=0;i<echoes;i++)
                {
                    var q=Plot(game.weather.landscape.TransformPoint(returns[i]));
                    if(q.magnitude<106) p.Bar(c.x+q.x-2,c.y+q.y,4,5,Muted);
                }
                var marker=game.probe.position;
                Vector2 blip=c+Vector2.ClampMagnitude(Plot(marker),104);
                p.Circle(blip,6,3,Gold);
                if(game.Outside) p.Circle(c+Plot(game.transform.position),3,3,Cyan);
                float bearing=Mathf.Repeat(Mathf.Atan2(marker.x,marker.z)*Mathf.Rad2Deg,360);
                Readout(p,38,55,"AZIMUTH",$"{bearing:000} DEG");
                Readout(p,38,-19,game.HasData?"STATION":"RECORDER",$"{new Vector2(marker.x,marker.z).magnitude:0.0} M");
                Readout(p,38,-93,"SCALE",$"{range} M");
            }
        }

        static void Readout(Panel p,float x,float y,string key,string value)
        {
            p.Text(x,y+14,key,12,Muted);
            p.Text(x,y-16,value,25,White);
        }

        void Flight(Panel p)
        {
            var state=game.InTransit?game.Departing?"ASCENT":"DESCENT":game.Hovering?"HOVER":game.Afloat?"AFLOAT":game.InOrbit?"ORBIT":"LANDED";
            if (game.Message.Length>0 && game.Message.Length<=18) state=game.Message;
            Header(p,"02   /   PROPULSION",state);
            var c=new Vector2(-125,-19);
            p.Circle(c,91,5,Grid,266,-133);
            if(game.Throttle>0) p.Circle(c,91,5,Cyan,266*game.Throttle,-133);
            for(int i=0;i<=20;i++)
            {
                float a=(i-10)*13.3f*Mathf.Deg2Rad;
                Vector2 d=new(Mathf.Sin(a),Mathf.Cos(a));
                p.Line(c+d*100,c+d*(i%2==0?108:104),2,i>10&&!game.InOrbit?Gold:Muted);
            }
            p.Text(-125,6,"THROTTLE",13,Muted,true);
            p.Text(-125,-45,game.EngineOn?$"{game.Throttle*100:0}%":"OFF",49,White,true);
            p.Text(-125,-104,game.EngineOn?"RUNNING":"STANDBY",14,game.EngineOn?Cyan:Muted,true);
            Readout(p,12,55,game.InOrbit?"ORBITAL SPEED":"VELOCITY",$"{game.PilotSpeed:0.0} M/S");
            Readout(p,12,-16,game.InOrbit?"ALTITUDE":"CLEARANCE",game.InOrbit?$"{game.Altitude*.001:0.0} KM":$"{game.Altitude:0.0} M");
            if(game.InOrbit)
            {
                Readout(p,12,-93,"YAW / PITCH",$"{game.Attitude.x:0}° / {game.Attitude.y:0}°");
                return;
            }
            p.Text(12,-82,"WIND",12,Muted);
            p.Text(12,-111,$"{game.weather.Airflow.Wind.magnitude:0.0} M/S",23,White);
            float value=game.weather.Airflow.Wind.magnitude/16;
            for(int j=0;j<18;j++) p.Bar(12+j*11,-129,8,5,j<value*18?Cyan:Grid);
        }

        void Environment(Panel p)
        {
            Header(p,"03   /   HABITAT",!game.damage.CanSeal?"LEAK":game.DoorOpen?"OPEN":"SEALED");
            p.Text(-224,69,$"{game.systems.Fahrenheit:0.0} °F",23,White);
            p.Text(-64,69,$"O2  {game.Air:0}%",19,White);
            p.Text(82,69,$"HULL  {game.damage.Integrity:0}%",19,game.damage.CanSeal?White:Gold);
            for(int i=0;i<Circuits.Length;i++)
            {
                float x=i<5?-224:12, y=38-(i%5)*39;
                bool power=game.systems.IsOn(Circuits[i]);
                p.Bar(x,y-18,204,1.4f,Grid);
                p.Bar(x,y,4,14,power?Cyan:Grid);
                p.Text(x+16,y-5,Circuits[i].ToUpperInvariant(),14,focus==18+i?Gold:White);
                p.Text(x+178,y-5,power?"ON":"OFF",13,power?Cyan:Muted,true);
            }
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // Compiled only in the standalone review project. The active flight has
    // its own process, input devices, material globals and simulation clock.
    public sealed partial class FloraView : MonoBehaviour
    {
        public Material leaves, drops;

        FloraViewStage stage;
        FloraViewRain showers;
        int world, species, variant=2, population;
        int plant;
        float yaw, pitch=12, zoom=1, rise, pan;
        float speed=7, bearing=90, rain;
        bool hidden, paused, sounder;
        float stairs=1,ramp;
        bool hunter;
        int age=2;
        FloraMutation mutation;
        static readonly string[] Growth={"Sprout","Young","Mature","Senescent"};
        static readonly string[] Ages={"Juvenile","Adolescent","Adult","Elder"};
        static readonly string[] Forms={"Typical","Pale","Broad","Dwarf"};
        string StageName => Animal?Ages[age]:Growth[age];
        string MotionName(int index) => !hunter?Motions[index]:(FaunaPose)index switch
        {
            FaunaPose.Graze=>"Feed", FaunaPose.Walk=>"Stalk", FaunaPose.Flee=>"Chase", _=>Motions[index]
        };
        float copiedUntil;
        string nameplate, habitat, traits, dimensions, forage;
        readonly string[] speciesNames=new string[5];
        readonly string[] varieties=new string[3];
        const float Side=328;
        internal const int ShipSlot=5, FaunaSlot=6, SurfSlot=7, ThawfoldSlot=8, HeathSlot=10;
        static readonly string[] Conditions={"Frost","Cooling","Thaw"};
        bool Vessel => species==ShipSlot;
        bool Animal => species==FaunaSlot;
        bool Surfgrass => species==SurfSlot;
        bool Folding => species==ThawfoldSlot;
        bool Heath => species==HeathSlot;
        static readonly int[][] Extras={new[]{SurfSlot,HeathSlot},new int[0],new[]{ThawfoldSlot},new int[0]};
        static readonly string[] Motions=Array.ConvertAll((FaunaPose[])Enum.GetValues(typeof(FaunaPose)),
            pose=>pose switch {
                FaunaPose.Walk=>"Walk forward", FaunaPose.Reverse=>"Walk back",
                FaunaPose.StepLeft=>"Step left", FaunaPose.StepRight=>"Step right",
                FaunaPose.TurnLeft=>"Turn left", FaunaPose.TurnRight=>"Turn right",
                FaunaPose.LieDown=>"Lie down", _=>pose.ToString()
            });
        int motion => (int)stage.Motion;
        float Scale => Mathf.Min(Screen.height/872f,Screen.width/1120f);
        float Sidebar => hidden?0:Side*Scale;
        static readonly Color Background=new(.007f,.014f,.021f);
        static readonly Color Active=new(.039f,.096f,.112f);
        static readonly Color Edge=new(.059f,.106f,.127f);
        static readonly Color White=new(.92f,.96f,.97f);
        static readonly Color Cyan=new(.53f,.88f,.88f);
        static readonly Color Dim=new(.65f,.74f,.79f);
        static readonly Color Gold=new(1,.75f,.43f);
        GUIStyle text;

        void Start()
        {
            AudioListener.volume=0;
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=60;
            stage=new FloraViewStage(leaves);
            showers=new FloraViewRain(stage.Camera,drops);
            string[] args=Environment.GetCommandLineArgs();
            if(Array.IndexOf(args,"--hoarbroom")>=0) StartBroom();
            else Select(world,species,variant,population);
            int check=Array.IndexOf(args,"--viewer-check");
            if(check>=0 && check+1<args.Length) StartCoroutine(Verify(args[check+1]));
        }

        void OnDestroy()
        {
            if(hiss) Destroy(hiss);
            showers?.Dispose();
            stage?.Dispose();
        }

        void ResetView()
        {
            yaw=rise=pan=0;
            pitch=12;
            zoom=1;
        }

        void VesselView(float heading,float elevation=12,float lateral=0,float magnification=1)
        {
            yaw=heading;
            pitch=elevation;
            pan=lateral;
            zoom=magnification;
            rise=0;
        }

        void EntryView()
        {
            VesselView(36,6,sounder?-3.1f:-4.1f,3);
            rise=.29f;
        }

        static readonly string[] Worlds={"Vesper","Ochre","Lumen","Rime"};
        static readonly string[] Caps={"Rain Cup","Amber Bell","Azure Flute","Icecap"};
        static readonly string[] Grazers={"Reedhart","Sailback","Tidecrown","Frostback"};
        static readonly string[] Territory={"Vesper lowlands","Ochre stone flats","Lumen tidal plains","Rime highlands"};
        static readonly string[] Anatomy={
            "Six-legged grazer   /   Swept ear fans","Four-legged runner   /   Dorsal sail",
            "Six-legged grazer   /   Branching tines","Four-legged runner   /   Twin ridges"
        };

        void Select(int w,int s,int v,int p)
        {
            if(s>=SurfSlot && Array.IndexOf(Extras[w],s)<0) s=0; // These grow on one world alone.
            if(s!=species || w!=world) ResetView();
            world=w;
            species=s;
            variant=v;
            population=s<4?p:0;
            if(!Vessel && !Animal) plant=s;
            for(int i=0;i<4;i++) speciesNames[i]=FloraLineage.For(w,i,0).SpeciesName;
            speciesNames[4]=Caps[w];
            if(Vessel)
            {
                nameplate=sounder?"Sounder":"Kestrel";
                habitat=sounder?"Freighter":"Survey vessel";
                traits=sounder?"Walk-through hold   /   Three pallets":"Survey cabin   /   Single rack";
            }
            else if(Animal)
            {
                nameplate=hunter?"Riftstalker":Grazers[w];
                forage=speciesNames[Forage.Favorite(w)];
                habitat=Territory[w];
                traits=hunter?"Solitary carnivore   /   Hunts "+Grazers[w]:Anatomy[w];
            }
            else if(Surfgrass)
            {
                nameplate="Backsilver";
                habitat="Marsh shallows in the lee of rocks";
                traits="Ribbons that a passing wave folds over";
                for(int i=0;i<3;i++) varieties[i]=$"No. {i+1}";
            }
            else if(Heath)
            {
                nameplate="Hollowheath";
                habitat="Mild open heath";
                traits=$"{FloraViewStage.HeathAges[age]} years   /   Creeps outward and dies in the middle";
                for(int i=0;i<3;i++) varieties[i]=$"No. {i+1}";
            }
            else if(Folding)
            {
                nameplate="Thawfold";
                habitat="Lumen   /   Moist ground";
                traits=$"{v*3} °C   /   50% soil moisture   /   25% light";
                Conditions.CopyTo(varieties,0);
            }
            else if(s==4)
            {
                nameplate=speciesNames[4];
                habitat="Damp rock fissures";
                traits="Wider, sheltered seams can support more caps.";
                varieties[0]="Single";
                varieties[1]="Pair";
                varieties[2]="Triple";
            }
            else
            {
                var family=FloraLineage.For(w,s,v,p);
                nameplate=family.Name;
                habitat=family.Habitat;
                traits=family.Traits;
                for(int i=0;i<3;i++) varieties[i]=FloraLineage.For(w,s,i).Name.Split(' ')[0];
            }
            if(!Vessel && !Folding) traits=StageName+"   /   "+(Animal || Surfgrass || Heath?"":Forms[(int)mutation]+"   /   ")+traits;
            stage.Show(world,species,variant,population,sounder,hunter,age,mutation);
            dimensions=stage.Height<1?$"{stage.Height*100:0.#} cm":$"{stage.Height:0.00} m";
            dimensions+=$"     /     {stage.Triangles:N0} triangles";
            copiedUntil=0;
        }

        void Update()
        {
            var k=Keyboard.current;
            if(species==BroomSlot) BroomInput(k);
            else if(k!=null)
            {
                if(k.escapeKey.wasPressedThisFrame) hidden=false;
                if(k.hKey.wasPressedThisFrame) hidden=!hidden;
                if(k.spaceKey.wasPressedThisFrame) paused=!paused;
                if(k.rKey.wasPressedThisFrame) ResetView();
                if(k.tabKey.wasPressedThisFrame)
                    Select(world,Vessel?FaunaSlot:Animal?plant:ShipSlot,variant,population);
                if(Animal)
                {
                    if(k.wKey.wasPressedThisFrame) Select((world+1)%OceanWorld.PlanetCount,species,variant,0);
                    if(k.rightArrowKey.wasPressedThisFrame) SetMotion((motion+1)%Motions.Length);
                    if(k.leftArrowKey.wasPressedThisFrame) SetMotion((motion+Motions.Length-1)%Motions.Length);
                }
                else if(!Vessel)
                {
                    int step=(k.downArrowKey.wasPressedThisFrame?1:0)-(k.upArrowKey.wasPressedThisFrame?1:0);
                    int next=(k.rightArrowKey.wasPressedThisFrame?1:0)-(k.leftArrowKey.wasPressedThisFrame?1:0);
                    if(step!=0 || next!=0) {
                        // The plants of one world alone follow the caps.
                        var extra=Extras[world];
                        int own=Array.IndexOf(extra,species), rows=5+extra.Length, row=((own<0?species:5+own)+step+rows)%rows;
                        Select(world,row>=5?extra[row-5]:row,(variant+next+3)%3,population);
                    }
                    if(k.wKey.wasPressedThisFrame) Select((world+1)%OceanWorld.PlanetCount,species,variant,population);
                }
            }
            if(Scale<=0) return;
            float dt=Mathf.Min(.05f,Time.unscaledDeltaTime);
            var wind=Quaternion.Euler(0,bearing,0)*Vector3.forward*speed;
            if(Vessel) stage.PoseShip(stairs,ramp);
            stage.Frame(yaw,pitch,zoom,rise,pan,new Rect(0,0,1-Sidebar/Screen.width,1));
            stage.Tick(dt,wind,rain,!paused);
            showers.Ground=stage.Ground;
            showers.Ship=Vessel;
            showers.Tick(dt,stage.Center,stage.Span,wind,rain,!paused);
        }

        void Inspect(Rect bounds)
        {
            int id=GUIUtility.GetControlID(FocusType.Passive,bounds);
            var e=Event.current;
            if(e.type==EventType.MouseDown && bounds.Contains(e.mousePosition) && e.button<=1)
            {
                GUIUtility.hotControl=id;
                if(e.clickCount==2) ResetView();
                e.Use();
            }
            if(e.type==EventType.ScrollWheel && bounds.Contains(e.mousePosition))
            {
                zoom=Mathf.Clamp(zoom*Mathf.Exp(-Mathf.Clamp(e.delta.y,-6,6)*.066f),.7f,Vessel?12:6);
                e.Use();
            }
            if(GUIUtility.hotControl!=id) return;
            if(e.type==EventType.MouseDrag)
            {
                if(e.button==1 || e.shift)
                {
                    if(Vessel)
                    {
                        float metres=stage.Span/bounds.height;
                        pan=Mathf.Clamp(pan-e.delta.x*metres,-14,14);
                        rise=Mathf.Clamp(rise+e.delta.y*metres/stage.Height,-.55f,.55f);
                    }
                    else rise=Mathf.Clamp(rise+e.delta.y/(bounds.height*zoom),-.55f,.55f);
                }
                else
                {
                    yaw=Mathf.Repeat(yaw+e.delta.x*.38f,360);
                    pitch=Mathf.Clamp(pitch+e.delta.y*.30f,1,83);
                }
                e.Use();
            }
            if(e.type==EventType.MouseUp)
            {
                GUIUtility.hotControl=0;
                e.Use();
            }
        }

        static void Fill(float x,float y,float w,float h,Color color)
        {
            GUI.color=color;
            GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);
            GUI.color=Color.white;
        }

        void Label(float x,float y,float w,string value,int size,Color color,TextAnchor anchor=TextAnchor.MiddleLeft,float height=24)
        {
            text.fontSize=size;
            text.normal.textColor=text.hover.textColor=color;
            text.alignment=anchor;
            GUI.Label(new Rect(x,y,w,height),value,text);
        }

        bool Button(float x,float y,float w,string value,bool selected=false,bool row=false)
        {
            var r=new Rect(x,y,w,row?34:36);
            bool hover=r.Contains(Event.current.mousePosition);
            if(hover || selected || !row) Fill(x,y,w,r.height,hover?Edge:selected?Active:new Color(.019f,.038f,.052f));
            if(selected)
            {
                if(row) Fill(x,y+6,2,22,Gold);
                else Fill(x,r.yMax-2,w,2,Gold);
            }
            Label(x+(row?13:0),y,w-(row?20:0),value,15,selected?White:hover?Cyan:Dim,
                  row?TextAnchor.MiddleLeft:TextAnchor.MiddleCenter,r.height);
            return GUI.Button(r,GUIContent.none,GUIStyle.none);
        }

        void Meter(float y,string title,string value,ref float current,float max)
        {
            const float x=24,w=Side-48;
            var r=new Rect(x,y+21,w,26);
            var e=Event.current;
            int id=GUIUtility.GetControlID(FocusType.Passive,r);
            if(e.type==EventType.MouseDown && r.Contains(e.mousePosition)) GUIUtility.hotControl=id;
            if(GUIUtility.hotControl==id && e.type is EventType.MouseDrag or EventType.MouseDown or EventType.MouseUp)
            {
                current=max*Mathf.Clamp01((e.mousePosition.x-x)/w);
                paused=false;
                copiedUntil=0;
                if(e.type==EventType.MouseUp) GUIUtility.hotControl=0;
                e.Use();
            }
            Label(x,y,w,title,15,White);
            Label(x,y,w,value,15,Cyan,TextAnchor.MiddleRight);
            float extent=w*current/max;
            Fill(x,y+32,w,3,Edge);
            Fill(x,y+32,extent,3,Cyan);
            Fill(x+extent-3,y+26,6,15,White);
        }

        void SetMotion(int index)
        {
            stage.Play((FaunaPose)index);
            paused=false;
            copiedUntil=0;
        }

        void CopyView()
        {
            string item=Vessel?$"{nameplate} / stairs {stairs:P0}"+(sounder?$" / ramp {ramp:P0}":""):$"{Worlds[world]} / {nameplate} / "+
                (Folding?traits:StageName+" / "+(Animal?MotionName(motion):Forms[(int)mutation]+" / "+
                    (Surfgrass?"in the surf":Heath?varieties[variant]:species==4?varieties[variant]:$"Population {(population==0?"A":"B")}")));
            GUIUtility.systemCopyBuffer=FormattableString.Invariant(
                $"Heliopause {Instruments.BuildNumber} / {item} / wind {speed:0.0} m/s toward {bearing:0} deg / rain {rain:P0} / orbit {yaw:0}, elevation {pitch:0}, zoom {zoom:0.00}, rise {rise:0.00}, pan {pan:0.00} m");
            copiedUntil=Time.unscaledTime+1.6f;
        }

        void Panel(float height)
        {
            const float x=24,w=Side-48;
            Fill(0,0,Side,height,Background);
            Fill(0,0,1,height,Edge);
            Label(x,18,w,"H E L I O P A U S E",15,White);
            Label(x,18,w,"Build "+Instruments.BuildNumber,13,Dim,TextAnchor.MiddleRight);
            if(Button(x,56,90,"Flora",!Vessel && !Animal) && (Vessel || Animal)) Select(world,plant,variant,0);
            if(Button(x+95,56,90,"Ship",Vessel) && !Vessel) Select(world,ShipSlot,variant,0);
            if(Button(x+190,56,90,"Fauna",Animal) && !Animal) Select(world,FaunaSlot,variant,0);
            if(!Vessel)
            {
                for (int i=0;i<OceanWorld.PlanetCount;i++)
                    if(Button(x+i*71,111,67,Worlds[i],world==i) && world!=i) Select(i,species,variant,population);
            }
            if(Animal)
            {
                bool grazer=Button(x,156,138,Grazers[world],!hunter);
                bool predator=Button(x+142,156,138,"Riftstalker",hunter);
                if(grazer && hunter || predator && !hunter)
                {
                    hunter=predator;
                    Select(world,species,variant,0);
                }
                for(int i=0;i<Motions.Length;i++)
                    if(Button(x+i%2*142,208+i/2*39,138,MotionName(i),motion==i)) SetMotion(i);
                if(!hunter && Button(x,446,w,"Forage   /   "+forage)) Select(world,Forage.Favorite(world),0,0);
            }
            else if(!Vessel)
            {
                for(int i=0;i<5;i++)
                    if(Button(x,153+i*31,w,speciesNames[i],i==species,true) && species!=i) Select(world,i,variant,0);
                if(world==0 && Button(x,308,138,"Backsilver",Surfgrass,true) && !Surfgrass) Select(world,SurfSlot,variant,0);
                if(world==0 && Button(x+142,308,138,"Hollowheath",Heath,true) && !Heath) Select(world,HeathSlot,variant,0);
                if(world==2 && Button(x,308,w,"Thawfold",Folding,true) && !Folding) Select(world,ThawfoldSlot,2,0);
                Label(x,344,w,Folding?"AIR TEMPERATURE":species==4?"COLONY":Surfgrass || Heath?"PLANT":"VARIETY",12,Cyan);
                for(int i=0;i<3;i++)
                    if(Button(x+i*95,373,90,varieties[i],i==variant) && variant!=i) Select(world,species,i,population);
                if(species<4)
                {
                    if(Button(x,418,138,"Population A",population==0) && population!=0) Select(world,species,variant,0);
                    if(Button(x+142,418,138,"Population B",population==1) && population!=1) Select(world,species,variant,1);
                }
            }
            else
            {
                bool cutter=Button(x,111,138,"Kestrel",!sounder);
                bool freighter=Button(x+142,111,138,"Sounder",sounder);
                if(cutter && sounder || freighter && !sounder)
                {
                    sounder=freighter;
                    Select(world,ShipSlot,variant,0);
                }
                Label(x,160,w,"CAMERA",12,Cyan);
                if(Button(x,190,90,"Bow")) VesselView(306);
                if(Button(x+95,190,90,"Entry")) EntryView();
                if(Button(x+190,190,90,"Stern")) VesselView(126,10,0,sounder?1.38f:1);
                Meter(256,"Side stairs",$"{stairs:P0}",ref stairs,1);
                if(sounder) Meter(312,"Stern ramp",$"{ramp:P0}",ref ramp,1);
            }
            if(!Vessel && !Folding)
            {
                if(Button(x,494,Animal?w:138,"Age   /   "+StageName,true))
                {
                    age=(age+1)%4;
                    Select(world,species,variant,population);
                }
                if(!Animal && !Surfgrass && !Heath && Button(x+142,494,138,"Form   /   "+Forms[(int)mutation],true))
                {
                    mutation=(FloraMutation)(((int)mutation+1)%4);
                    Select(world,species,variant,population);
                }
            }
            float top=Vessel?398:550;
            Fill(x,top,w,1,Edge);
            Label(x,top+14,w,"WEATHER",12,Cyan);
            Meter(top+48,"Wind speed",$"{speed:0.0} m/s",ref speed,25);
            Meter(top+101,"Wind toward",$"{Mathf.RoundToInt(bearing)%360:000}°",ref bearing,360);
            Meter(top+154,"Rain",$"{rain*100:0}%",ref rain,1);
            if(Button(x,top+212,138,paused?"Resume":"Pause",paused)) paused=!paused;
            if(Button(x+142,top+212,138,"Reset view")) ResetView();
            if(Button(x,height-60,w,Time.unscaledTime<copiedUntil?"Copied":"Copy view details")) CopyView();
        }

        void OnGUI()
        {
            if(stage==null || Scale<=0) return;
            text??=new GUIStyle(GUI.skin.label){padding=new RectOffset(),clipping=TextClipping.Clip,wordWrap=false};
            float w=(Screen.width-Sidebar)/Scale,h=Screen.height/Scale;
            GUI.matrix=Matrix4x4.Scale(new Vector3(Scale,Scale,1));
            Inspect(new Rect(0,0,w,h));
            if(species==BroomSlot || hidden) return;
            GUI.BeginGroup(new Rect(w,0,Side,h));
            Panel(h);
            GUI.EndGroup();
            bool overview=zoom<=1.02f && Mathf.Abs(rise)<.025f;
            if(Vessel && !overview) Fill(18,20,151,79,new Color(.005f,.012f,.018f,.82f));
            Label(32,26,w-64,habitat.ToUpperInvariant(),13,Cyan);
            Label(31,53,w-62,nameplate,29,White,TextAnchor.MiddleLeft,40);
            if(overview)
            {
                Label(32,96,w-64,traits,15,White);
                Label(32,120,w-64,dimensions,13,Dim);
            }
            Fill(0,h-46,w,46,new Color(.005f,.012f,.018f,.88f));
            Label(22,h-35,w-44,"Drag   Orbit        Scroll   Zoom        Shift + drag   Pan        Space   Pause        H   Hide controls",14,White);
            Label(22,h-35,w-44,$"{zoom:0.0}×",14,Cyan,TextAnchor.MiddleRight);
        }
    }
}

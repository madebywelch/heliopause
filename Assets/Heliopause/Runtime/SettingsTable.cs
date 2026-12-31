using System;
using UnityEngine;
using static Heliopause.FlightSettings;

namespace Heliopause
{
    // One line of the settings menu: what it is called, what it does in plain
    // words, what it costs, and how to read and change it. The menu and the
    // checks both walk this list, so a setting cannot exist in only one.
    public sealed class Option
    {
        public string Page, Id, Title, Line, Cost;
        // The names of the levels, or nothing for a slider.
        public string[] Levels;
        public float Min, Max, Step;
        public Func<FlightSettings,float> Get;
        public Action<FlightSettings,float> Set;
        public Func<FlightSettings,float,string> Show;
        // Why it does nothing right now.
        public Func<FlightSettings,string> Idle;
        // Levels that would change nothing on this screen are passed over.
        public Func<int,bool> Moot;
        // Something this machine has to say in place of the plain line.
        public Func<FlightSettings,string> Note;
        // The picture could turn black, so the old one comes back by itself.
        public bool Risky;
        // Belongs to Low, Medium, High and Ultra.
        public bool Graded;
        // Lasts until the game is closed, or is remembered by the Mac itself.
        public bool Unsaved;

        public string Text(FlightSettings s) => Show!=null ? Show(s,Get(s)) : Levels!=null ? Levels[(int)Get(s)] : $"{Get(s):0} %";

        // A change by hand leaves the preset.
        public void Change(FlightSettings s,float value)
        {
            Set(s,Levels!=null ? Mathf.Clamp(Mathf.Round(value),0,Levels.Length-1) : Mathf.Clamp(value,Min,Max));
            if(Graded) s.preset=Custom;
            s.Revision++;
        }

        public void Turn(FlightSettings s,int way)
        {
            if(Levels==null) { Change(s,Mathf.Round(Get(s)/Step+way)*Step); return; }
            int count=Levels.Length, now=(int)Get(s), next=now<0 ? way>0?0:count-1 : (now+way+count)%count;
            for(int i=0;i<count && Moot?.Invoke(next)==true;i++) next=(next+way+count)%count;
            Change(s,next);
        }
    }

    public static class SettingsTable
    {
        public const string Display="Display", Graphics="Graphics", Camera="Camera", Controls="Controls", Keys="Keys", Pad="Controller",
            Sound="Sound", Hud="On screen", Comfort="Comfort", Crew="Multiplayer";
        public static readonly string[] Pages={Display,Graphics,Camera,Controls,Keys,Pad,Sound,Hud,Comfort,Crew};

        const string Free="No cost", Small="Small cost", Some="Medium cost", Much="Big cost";
        static readonly string[] Off={"Off","On"}, Grades={"Low","Medium","High"},
            Named={"Low","Medium","High","Ultra",Automatic}, Windows={"1280 x 800","1920 x 1080","2560 x 1440","As large as fits"};

        static Option Choice(string page,string id,string title,string line,string cost,string[] levels,
            Func<FlightSettings,int> get,Action<FlightSettings,int> set) => new()
            { Page=page,Id=id,Title=title,Line=line,Cost=cost,Levels=levels,Get=s=>get(s),Set=(s,v)=>set(s,(int)v) };

        static Option Switch(string page,string id,string title,string line,string cost,
            Func<FlightSettings,bool> get,Action<FlightSettings,bool> set) => new()
            { Page=page,Id=id,Title=title,Line=line,Cost=cost,Levels=Off,Get=s=>get(s)?1:0,Set=(s,v)=>set(s,v>.5f) };

        static Option Slider(string page,string id,string title,string line,string cost,float min,float max,float step,
            Func<FlightSettings,float> get,Action<FlightSettings,float> set,Func<FlightSettings,float,string> show=null) => new()
            { Page=page,Id=id,Title=title,Line=line,Cost=cost,Min=min,Max=max,Step=step,Get=get,Set=set,Show=show };

        static Option Volume(string id,string title,string line,Func<FlightSettings,float> get,Action<FlightSettings,float> set) =>
            Slider(Sound,id,title,line,Free,0,1,.05f,get,set,(s,v)=>$"{v*100:0} %");

        static Option With(this Option option,Action<Option> more) { more(option); return option; }

        static string[] Percent(float[] sizes) => Array.ConvertAll(sizes,s=>s==0?"Automatic":$"{Mathf.Floor(s*100):0} %");

        static int WindowSize()
        {
            for(int i=3;i>=0;i--) if(Here(i)) return i;
            return -1;
        }

        static bool Here(int level) => Sized(level)==new Vector2Int(Screen.width,Screen.height);

        // What a small screen makes of it.
        internal static Vector2Int Sized(int level) => Vector2Int.Min(Fits(level),Fits(3));

        internal static Vector2Int Fits(int level)
        {
            if(level==0) return new(1280,800);
            if(level==1) return new(1920,1080);
            if(level==2) return new(2560,1440);
            // The title bar needs room of its own, twice as many pixels on a sharp screen.
            return PictureOptions.Room(Screen.mainWindowDisplayInfo).size;
        }

        static void Resize(int level)
        {
            var size=Sized(level);
            if(Application.isBatchMode || Application.isEditor) return;
            PictureOptions.Window(size);
        }

        static SettingsTable()
        {
            if(RadarRow.Btn!=Btn.List) All=Array.FindAll(All,o=>o.Id!="padRadar");
        }

        public static readonly Option[] All={
            Choice(Display,"preset","Quality","Sets every picture option in one go. High "+(FlightSettings.Windows?"needs a strong graphics card.":"is made for an M5 Max."),Some,Named,
                s=>s.preset==Custom?-1:Array.IndexOf(Named,s.preset),(s,v)=>s.Choose(Named[v])).With(o=>
                {
                    o.Risky=true;
                    o.Show=(s,v)=>s.preset;
                    o.Note=s=>s.preset!=Automatic ? null : s.Unmeasured ?
                        $"Measures this {FlightSettings.Machine} for a few seconds the next time you pause outside the main menu." : s.measured;
                }),
            Choice(Display,"frames","Frames per second",$"More pictures each second look smoother, but the {FlightSettings.Machine} gets hotter and louder.",Much,
                new[]{"30","60","90","120","No limit"},s=>Array.IndexOf(Rates,s.frames),(s,v)=>
                {
                    s.frames=Rates[v];
                    // The old answer was for another number of frames.
                    if(s.preset==Automatic) { s.level=s.measured=""; s.Choose(Automatic); }
                }),
            Switch(Display,"vsync","Match the screen","Shows each picture just as the screen refreshes. Evens out motion, may add a little delay.",Free,
                s=>s.vsync,(s,v)=>s.vsync=v).With(o=>
                {
                    o.Risky=true;
                    o.Note=s=>s.vsync && PictureOptions.Beats(s.frames,Screen.currentResolution.refreshRateRatio.value)==0 ?
                        $"This screen refreshes {Screen.currentResolution.refreshRateRatio.value:0} times a second, which does not fit. The limit alone is used." : null;
                }),
            Choice(Display,"window","Window","Play in a window or fill the screen. Shift + Esc always brings the window back.",Some,
                new[]{"Window","Full screen"},s=>s.fullscreen?1:0,(s,v)=>s.fullscreen=v==1).With(o=>o.Risky=true),
            Choice(Display,"windowSize","Window size","A bigger window has more to draw. You can also drag its corner.",Much,Windows,
                s=>WindowSize(),(s,v)=>Resize(v)).With(o=>
                {
                    o.Risky=o.Unsaved=true;
                    o.Show=(s,v)=>$"{Screen.width} x {Screen.height}";
                    o.Moot=Here;
                    o.Idle=s=>s.fullscreen?"Only in a window":null;
                }),
            Slider(Display,"brightness","Brightness","Lifts or lowers the dark parts of the picture.",Free,-30,30,5,
                s=>s.brightness,(s,v)=>s.brightness=v,(s,v)=>v==0?"0":$"{v:+0;-0}"),

            Choice(Graphics,"size","Picture size","Automatic draws fewer pixels only when the graphics chip is late. A fixed size stays.",Much,
                Percent(Sizes),s=>Array.IndexOf(Sizes,s.size),(s,v)=>s.size=Sizes[v]).With(o=>o.Risky=o.Graded=true),
            Choice(Graphics,"floor","Smallest automatic size","How far Automatic may go. Higher stays sharper, lower keeps motion smooth.",Some,
                Percent(Floors),s=>Array.IndexOf(Floors,s.floor),(s,v)=>s.floor=Floors[v]).With(o=>
                { o.Graded=true; o.Idle=s=>s.size!=0?"Only with the picture size on Automatic":null; }),
            Choice(Graphics,"enlarge","Enlarging","How a smaller picture fills the window. Crisp keeps edges, Soft is calmer in motion.",Small,
                new[]{"Crisp","Soft"},s=>s.enlarge,(s,v)=>s.enlarge=v).With(o=>o.Idle=s=>s.size>=1?"Only below 100 % picture size":null),
            Slider(Graphics,"sharpness","Sharpness","Sharpens a smaller picture. Too much makes grass sparkle.",Free,0,100,10,
                s=>s.sharpness,(s,v)=>s.sharpness=v).With(o=>
                    o.Idle=s=>s.size>=1?"Only below 100 % picture size":s.enlarge==1?"Only with Enlarging on Crisp":null),
            Choice(Graphics,"edges","Edge smoothing","Takes the steps out of edges. Calm also stops grass from sparkling while you walk.",Small,
                new[]{"Off","Clean","Calm on foot"},s=>s.edges,(s,v)=>s.edges=v).With(o=>o.Graded=true),
            Choice(Graphics,"shadows","Shadows","How sharp shadows are and how far away you still see them.",Some,
                new[]{"Low","Medium","High","Very high"},s=>s.shadows,(s,v)=>s.shadows=v).With(o=>o.Graded=true),
            Choice(Graphics,"corners","Shade in corners","Soft shade where things meet, so nothing seems to float. Off looks flat.",Small,
                new[]{"Off","Low","High"},s=>s.corners,(s,v)=>s.corners=v).With(o=>o.Graded=true),
            Switch(Graphics,"reflections","Reflections","Live reflections on floors and wet metal. Off keeps the still ones.",Some,
                s=>s.reflections,(s,v)=>s.reflections=v).With(o=>o.Graded=true),
            Choice(Graphics,"clouds","Clouds","How finely clouds are drawn. Low leaves out small ones far away. Costs most in flight.",Much,Grades,
                s=>s.clouds,(s,v)=>s.clouds=v).With(o=>o.Graded=true),
            Switch(Graphics,"haze","Sunlit haze","Sunbeams and glowing air. Off is clearer, and storms get darker.",Small,
                s=>s.haze,(s,v)=>s.haze=v).With(o=>o.Graded=true),
            Switch(Graphics,"keepGround","Remember the ground","Works out only a part of the ground anew in each picture. Off draws all of it every time.",Much,
                s=>s.keepGround,(s,v)=>s.keepGround=v).With(o=>o.Idle=s=>s.corners==0?"Needs Shade in corners":null),
            Choice(Graphics,"plants","Plants","How far away plants keep their full shape. Low thins the grass a little sooner.",Some,Grades,
                s=>s.plants,(s,v)=>s.plants=v).With(o=>o.Graded=true),
            Slider(Graphics,"motionBlur","Motion blur","Smears the picture during quick turns. Zero is best against headaches.",Free,0,100,5,s=>s.blur,(s,v)=>s.blur=v),
            Slider(Graphics,"bloom","Glow","Light that spills around lamps and the sun.",Free,0,200,10,s=>s.glow,(s,v)=>s.glow=v),
            Switch(Graphics,"vignette","Darker rim","Darkens the rim of the picture like a camera lens.",Free,s=>s.vignette,(s,v)=>s.vignette=v),
            Slider(Graphics,"grain","Film grain","Fine noise like old film.",Free,0,100,10,s=>s.grain,(s,v)=>s.grain=v),

            Slider(Camera,"viewFoot","View on foot","How much you see to the sides. Wider shows more, but things look smaller.",Free,50,85,1,
                s=>s.viewFoot,(s,v)=>s.viewFoot=v,(s,v)=>$"{Across(v):0}°"),
            Choice(Camera,"viewSeat","View at the helm","The same from the pilot's seat. Narrower makes the screens easier to read.",Free,
                Array.ConvertAll(SeatViews,v=>v==0?"Automatic":$"{v:0}°"),s=>Array.IndexOf(SeatViews,s.viewSeat),(s,v)=>s.viewSeat=SeatViews[v]).With(o=>
                    o.Show=(s,v)=>s.viewSeat==0?"Automatic":$"{Across(s.viewSeat):0}°"),
            Slider(Camera,"bob","Head movement","How much the view gives with steps, landings and loads. Zero keeps it still.",Free,0,100,10,s=>s.bob,(s,v)=>s.bob=v),
            Slider(Camera,"ride","Vehicle movement","How much the view leans and bounces while you drive.",Free,0,100,10,s=>s.ride,(s,v)=>s.ride=v),
            Choice(Camera,"behind","View in a vehicle","V or a push on the right stick switches it while you drive.",Free,new[]{"From the seat","From behind"},s=>s.behind?1:0,(s,v)=>s.behind=v==1),
            Choice(Camera,"visor","Visor effects","Breath fog and raindrops on your helmet glass.",Small,new[]{"Off","Light","Full"},s=>s.visor,(s,v)=>s.visor=v),

            Slider(Controls,"look","Look speed","How far the view turns when you move the mouse.",Free,.05f,.65f,.026f,
                s=>s.look,(s,v)=>s.look=v,(s,v)=>$"{v/.26f:0.0}×"),
            Slider(Controls,"steering","Steering strength","How strongly the ship answers.",Free,.35f,1.8f,.1f,
                s=>s.steering,(s,v)=>s.steering=v,(s,v)=>$"{v:0.0}×"),
            Switch(Controls,"steer","Steer with the mouse","Off lets the mouse look around at the helm. The arrow keys then steer.",Free,s=>s.steer,(s,v)=>s.steer=v),
            Switch(Controls,"inverted","Flip flight up and down","Mouse forward pushes the nose down instead of up.",Free,s=>s.inverted,(s,v)=>s.inverted=v),
            Switch(Controls,"lookInverted","Flip looking up and down","The same for looking around on foot and in a vehicle.",Free,s=>s.lookInverted,(s,v)=>s.lookInverted=v),
            Switch(Controls,"wheel","Flip the mouse wheel","Swaps which way the wheel moves the speed limit.",Free,s=>s.wheelInverted,(s,v)=>s.wheelInverted=v),
            Choice(Controls,"runToggle","Run","Hold the key, or press it once and run until you stop.",Free,new[]{"Hold","Press once"},s=>s.runToggle?1:0,(s,v)=>s.runToggle=v==1),
            Choice(Controls,"crouchToggle","Crouch","Hold the key, or press it once to go down and once to get up.",Free,new[]{"Hold","Press once"},s=>s.crouchToggle?1:0,(s,v)=>s.crouchToggle=v==1),
            Choice(Controls,"zoomToggle","Closer look","Hold or click the right mouse button. At the helm, hold to look around and scroll to zoom.",Free,new[]{"Hold","Click once"},s=>s.zoomToggle?1:0,(s,v)=>s.zoomToggle=v==1),

            Slider(Pad,"padLook","Look speed","How far the view turns when you push the right stick.",Free,.3f,2,.1f,
                s=>s.padLook,(s,v)=>s.padLook=v,(s,v)=>$"{v:0.0}×"),
            Slider(Pad,"padSteer","Steering speed","How strongly the right stick turns the ship.",Free,.3f,2,.1f,
                s=>s.padSteer,(s,v)=>s.padSteer=v,(s,v)=>$"{v:0.0}×"),
            Switch(Pad,"padInvertLook","Flip looking up and down","Push the stick up to look down.",Free,s=>s.padInvertLook,(s,v)=>s.padInvertLook=v),
            Switch(Pad,"padInvertSteer","Flip flight up and down","Push the stick up to drop the nose.",Free,s=>s.padInvertSteer,(s,v)=>s.padInvertSteer=v),

            Choice(Pad,"padRadar","Terrain radar in flight","Choose a button or leave radar in More.",Free,
                new[]{"More","Up","Cross","L3"},s=>Array.IndexOf(RadarButtons,s.radarButton),(s,v)=>s.radarButton=RadarButtons[v]).With(o=>
                {
                    o.Show=(s,v)=>s.radarButton==Btn.List ? $"{Hands.Sign(Btn.Down)}  More" : Hands.Sign(s.radarButton).ToString();
                    o.Note=s=>s.radarButton switch
                    {
                        Btn.Up=>"Landing gear moves to More.",
                        Btn.Cross=>"Cruise moves to More.",
                        Btn.L3=>"Boost moves to More.",
                        _=>null
                    };
                }),

            Volume("volume","Everything","All sound together.",s=>s.volume,(s,v)=>s.volume=v),
            Volume("music","Music","The score in flight, in space and in the menu.",s=>s.music,(s,v)=>s.music=v),
            Volume("engine","Engines","The ship's drives, vehicles and the warp.",s=>s.engine,(s,v)=>s.engine=v),
            Volume("weather","Weather","Wind, rain and thunder.",s=>s.weather,(s,v)=>s.weather=v),
            Volume("nature","Nature","Animals, plants, water and sliding sand.",s=>s.nature,(s,v)=>s.nature=v),
            Volume("cabin","Ship and rooms","Doors, switches, water, the fan under its grille and air leaks.",s=>s.cabin,(s,v)=>s.cabin=v),
            Volume("breath","Breathing","Your own breath and the air valve inside the helmet.",s=>s.breath,(s,v)=>s.breath=v),
            Volume("steps","Steps and handling","Footsteps, cloth, tools and cargo.",s=>s.steps,(s,v)=>s.steps=v),
            Volume("warnings","Warnings","Warning volume. Switch terrain alerts on or off on the navigation panel.",s=>s.warnings,(s,v)=>s.warnings=v),
            Switch(Sound,"mono","One ear","Plays the same sound in both ears. Starts with the next launch.",Free,s=>s.mono,(s,v)=>s.mono=v),

            Choice(Hud,"dot","Aim dot","The small dot in the middle.",Free,new[]{"Off","Only on things","Always"},s=>s.dot,(s,v)=>s.dot=v),
            Switch(Hud,"markers","Markers","Signs that point to cargo, places and your next world.",Free,s=>s.markers,(s,v)=>s.markers=v),
            Switch(Hud,"hud","Everything on screen","Off clears the view for pictures until the next start. Danger still shows.",Free,s=>s.hud,(s,v)=>s.hud=v).With(o=>o.Unsaved=true),
            Choice(Hud,"numbers","Build and frame rate","Small numbers at the upper right.",Free,new[]{"Off","Numbers","And sound names"},s=>s.numbers,(s,v)=>s.numbers=v),
            Switch(Hud,"hints","Hints","Short tips such as how to go. Warnings always show.",Free,s=>s.hints,(s,v)=>s.hints=v),
            Choice(Hud,"units","Temperature","Choose the units for cabin temperature.",Free,new[]{"Fahrenheit","Celsius"},s=>s.celsius?1:0,(s,v)=>s.celsius=v==1),

            Switch(Comfort,"calm","Calm view","No head movement, motion blur or hard flashes, and half a vehicle's bounce.",Free,
                s=>s.bob==0 && s.blur==0 && s.flashes==0 && s.ride<=50,(s,v)=>s.Calm(v)),
            Choice(Comfort,"flashes","Lightning","Soft keeps the storm but takes the hard flash out of it.",Free,new[]{"Soft","Full"},s=>s.flashes,(s,v)=>s.flashes=v),
            Choice(Comfort,"text","Text size","Larger words on screen and in these settings.",Free,new[]{"Normal","Large","Largest"},s=>s.text,(s,v)=>s.text=v),
            Choice(Comfort,"sight","Color vision","Shifts colors that are easy to mix up.",Free,new[]{"Off","Red and green","Blue and yellow"},s=>s.sight,(s,v)=>s.sight=v),
            Switch(Comfort,"rumble","Controller vibration","Brief taps at ignition, touchdown, impacts and tool contact.",Free,s=>s.rumble,(s,v)=>s.rumble=v),

            Switch(Crew,"network","Connection numbers","Delay and data for each crew member, at the upper right.",Free,s=>s.network,(s,v)=>s.network=v)
        };

        // Degrees across the present window, the number other games show.
        static float Across(float upright) =>
            UnityEngine.Camera.VerticalToHorizontalFieldOfView(upright,Screen.width/(float)Mathf.Max(1,Screen.height));

        public static Option Find(string id) => Array.Find(All,o=>o.Id==id);
    }
}

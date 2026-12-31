using System;
using System.Globalization;
using UnityEngine;

namespace Heliopause
{
    // What the settings menu offers beyond the first eight values. The defaults
    // are the picture and the behaviour the game had before there was a menu.
    // Choices are stored as the number of their level, sliders as shown.
    public sealed partial class FlightSettings
    {
        public int version=4;
        // The name is stored beside its values, so that a later build can
        // improve a preset for everybody who chose it.
        public string preset="High", level="", measured="";
        public int frames=60;
        public bool vsync, fullscreen=true;
        public float brightness;
        public float size, floor=.7f;
        public int enlarge, edges=1, shadows=2, corners=2, clouds=2, plants=2;
        // No release ever drew the blur. Its shader was left out of the build, so
        // nothing stays nothing until somebody asks for it.
        public float sharpness=40, blur, glow=100, grain;
        public bool reflections=true, haze=true, vignette=true;
        // Light the look of the ground that the last pictures worked out. Off is the old way.
        public bool keepGround=true;
        public float viewFoot=64, viewSeat, bob=100, ride=100;
        public int visor=2;
        // Vehicles from outside, and how far away as a share of what suits each.
        public bool behind;
        public float trail=1;
        public bool lookInverted, wheelInverted, runToggle, crouchToggle, zoomToggle;
        // Who takes the control of a crane keeps his own eyes, and does not look through her lens.
        public bool craneEyes;
        public string keys="";
        public float weather=.85f, nature=.85f, cabin=.85f, breath=.85f, steps=.85f, warnings=.85f;
        public bool mono;
        public int dot=2, numbers=2;
        public bool speedStrip, markers=true, hints=true, celsius, terrainAlerts=true, safeAutopilot=true, network;
        public int flashes=1, text, sight;
        public bool rumble=true;
        // For taking pictures. Nobody should start a flight without a display.
        [NonSerialized] public bool hud=true;
        [NonSerialized] internal int Revision;

        // What calm view took away, so that switching it off gives it back.
        [NonSerialized] (float bob,float blur,int flashes,float ride)? lively;

        internal void Calm(bool on)
        {
            if(on) lively??=(bob,blur,flashes,ride);
            (bob,blur,flashes,ride)=on ? (0,0,0,50) : lively??(100,0,1,100);
            if(!on) lively=null;
        }

        internal const string Custom="Custom", Automatic="Automatic";

        internal sealed class Preset
        {
            internal string Name;
            internal int Shadows, Corners, Clouds, Plants, Edges=1;
            internal bool Reflections=true, Haze=true;
            internal float Floor=.7f, Size;
        }

        // From the least work to the most. High is what the game always drew.
        internal static readonly Preset[] Presets={
            new(){Name="Low",Shadows=0,Corners=1,Clouds=0,Plants=0,Reflections=false},
            new(){Name="Medium",Shadows=1,Corners=2,Clouds=1,Plants=1,Floor=.775f},
            new(){Name="High",Shadows=2,Corners=2,Clouds=2,Plants=2},
            new(){Name="Ultra",Shadows=3,Corners=2,Clouds=2,Plants=2,Size=1.25f}
        };

        // High, for whoever has not chosen or could not be measured.
        internal const int Standard=2;

        internal static Preset Named(string name) => Array.Find(Presets,p=>p.Name==name);

        internal void Take(Preset p)
        {
            shadows=p.Shadows; corners=p.Corners; clouds=p.Clouds; plants=p.Plants; edges=p.Edges;
            reflections=p.Reflections; haze=p.Haze; floor=p.Floor; size=p.Size;
        }

        // Automatic draws High until this Mac has been measured, and Medium on a PC.
        static string Unsure => Windows?"Medium":"High";
        internal void Choose(string name)
        {
            preset=name;
            if(Named(name==Automatic ? level.Length>0?level:Unsure : name) is {} chosen) Take(chosen);
        }

        internal bool Unmeasured => preset==Automatic && level.Length==0;
        internal float Text => text==0?1:text==1?1.15f:1.3f;
        internal float Flash => flashes==0?.25f:1;
        internal string Heat(float fahrenheit) => celsius?$"{(fahrenheit-32)/1.8f:0} °C":$"{fahrenheit:0} °F";

        // Two volumes used to cover everything that is neither engine nor
        // music. Asking for one returns the loudest it stood for and setting it
        // moves them all.
        public float ambience
        {
            get => Mathf.Max(Mathf.Max(weather,nature),Mathf.Max(breath,cabin));
            set => weather=nature=breath=cabin=value;
        }

        public float cues
        {
            get => Mathf.Max(steps,warnings);
            set => steps=warnings=cabin=value;
        }

        [Serializable]
        sealed class Older { public float ambience=.85f, cues=.85f; }

        // Ship and rooms holds sounds of both, so it takes the quieter one.
        void Carry(Older old)
        {
            weather=nature=breath=Bounded(old.ambience,.85f);
            steps=warnings=Bounded(old.cues,.85f);
            cabin=Mathf.Min(weather,steps);
            version=2;
        }

        // A number out of range, a level that no longer exists or a word nobody
        // knows gives the default for that one setting and leaves the others.
        void Mend()
        {
            static int Level(int value,int count,int fallback) => (uint)value<(uint)count?value:fallback;
            // Older builds wrote false even when the player never chose a window.
            if(version<3) fullscreen=true;
            // Old Mac preferences cannot distinguish a manual opt-out from the software limiter default.
            if(version<4 && Application.platform==RuntimePlatform.OSXPlayer) vsync=true;
            version=4;
            frames=Array.IndexOf(Rates,frames)>=0?frames:60;
            brightness=Bounded(brightness,0,-30,30);
            size=Nearest(Sizes,size,0);
            floor=Nearest(Floors,floor,.7f);
            enlarge=Level(enlarge,2,0);
            edges=Level(edges,3,1);
            shadows=Level(shadows,4,2);
            corners=Level(corners,3,2);
            clouds=Level(clouds,3,2);
            plants=Level(plants,3,2);
            sharpness=Bounded(sharpness,40,0,100);
            blur=Bounded(blur,0,0,100);
            glow=Bounded(glow,100,0,200);
            grain=Bounded(grain,0,0,100);
            viewFoot=Bounded(viewFoot,64,50,85);
            viewSeat=Nearest(SeatViews,viewSeat,0);
            bob=Bounded(bob,100,0,100);
            ride=Bounded(ride,100,0,100);
            visor=Level(visor,3,2);
            trail=Bounded(trail,1,.45f,2);
            weather=Bounded(weather,.85f);
            nature=Bounded(nature,.85f);
            cabin=Bounded(cabin,.85f);
            breath=Bounded(breath,.85f);
            steps=Bounded(steps,.85f);
            warnings=Bounded(warnings,.85f);
            dot=Level(dot,3,2);
            numbers=Level(numbers,3,2);
            flashes=Level(flashes,2,1);
            text=Level(text,3,0);
            sight=Level(sight,3,0);
            keys=KeyMap.Mend(keys);
            measured??="";
            if(level==null || Named(level)==null) level=measured="";
            if(preset!=Custom && preset!=Automatic && Named(preset)==null) preset=Matching();
            Choose(preset);
        }

        // A file with values and no known preset name still says what it wants.
        string Matching()
        {
            foreach(var p in Presets)
                if(p.Shadows==shadows && p.Corners==corners && p.Clouds==clouds && p.Plants==plants && p.Edges==edges &&
                    p.Reflections==reflections && p.Haze==haze && p.Floor==floor && p.Size==size) return p.Name;
            return Custom;
        }

        internal static readonly int[] Rates={30,60,90,120,0};
        internal static readonly float[] Sizes={0,.5f,.6f,.7f,.775f,.88f,1,1.25f,1.5f}, Floors={.7f,.775f,.88f},
            SeatViews={0,45,52,60,70,80};

        internal static float Nearest(float[] levels,float value,float fallback)
        {
            foreach(float each in levels) if(Mathf.Abs(each-value)<.004f) return each;
            return fallback;
        }

        // An older build looks for its two volumes by these names.
        internal string Write() => JsonUtility.ToJson(this).TrimEnd('}')+
            string.Format(CultureInfo.InvariantCulture,",\"ambience\":{0},\"cues\":{1}}}",ambience,cues);
    }
}

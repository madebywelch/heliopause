using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // U takes a picture and shows its number,
    // so they can say "shot 12". A record beside it says where to stand to see it again.
    [DisallowMultipleComponent]
    public sealed partial class Snapshots : MonoBehaviour
    {
        [Serializable]
        struct Record
        {
            public string Build, Time, Ship, Seat, World;
            public bool Title, Orbit, Landed, Exterior;
            public double Latitude, Longitude, Epoch;
            public float Altitude, Cloud, Rain, Snow, Lying, Celsius, Weather, View, FramesPerSecond;
            // Which files this player was made from, in case two builds share a number.
            public string Player, Screen, Graphics, Message;
            public string System;
            public int Width, Height, MemoryMb, GraphicsMemoryMb;
            public Chosen Settings;
            public uint Seed;
            public int TimeWarp, Pilots;
            public bool Engine, Gear, Holding, Cruising, Boosting, Afloat, Paused, Map;
            public float RenderScale, Speed, Climb, Clearance, SpeedCap, Battery, Hull, SunHeight;
            public Vector3 Trike;
            public Moment[] Before;
            public int SelectedFps, TargetFrameRate, VSyncCount;
            public double RefreshHz;
            public FrameCost[] FrameCosts;
            public HullContacts.Touch[] Contacts;
            public float PeakGearAirspeed;
            public string[] LegLoss;
            public Vector3 Position, Velocity, Eye;
            public Quaternion Attitude, Look;
            // On the way between worlds everything above but the height tells of the
            // orbit it began in. This is the planet as the window shows it: where it
            // stands for the ship, and the sine of half its width.
            public bool Warping;
            public Vector4 Planet;
        }

        // The picture options, by the names they have in a report.
        [Serializable]
        internal struct Chosen
        {
            public string Preset, Level;
            public int Frames, Enlarge, Edges, Shadows, Corners, Clouds, Plants, Visor;
            public float Brightness, Size, Floor, Sharpness, Blur, Glow, Grain, ViewFoot, ViewSeat;
            public bool MatchScreen, FullScreen, Reflections, Haze, Vignette;
        }

        // Half a minute of the way here, because a fault often starts before it shows.
        [Serializable]
        internal struct Moment
        {
            public float Ago, Milliseconds, Seconds, RenderScale;
            public int Frames;
            public bool Unfocused, Paused, Walking;
            public Vector3 Feet;
            public Vector2 RawLeft,RawRight,ShapedLeft,ShapedRight;
            public int MoveKeys,Devices,OnPad,Causes;
            public Vector3 Position, Velocity;
            public Quaternion Attitude;
        }

        // Native results arrive late, sometimes several at once. ObservedAgo is
        // seconds since receipt, not an exact match to a position in Before.
        [Serializable]
        internal struct FrameCost
        {
            public double ObservedAgo, FrameMs, MainMs, RenderMs, GpuMs, PresentWaitMs;
        }

        internal sealed class Costs
        {
            readonly FrameCost[] frames=new FrameCost[300];
            ulong last;
            int next, count;

            // Keep the governor on the newest result in either batch order.
            internal int Add(FrameTiming[] latest,int available,double now)
            {
                int end=available-1;
                int newest=latest[0].frameStartTimestamp>=latest[end].frameStartTimestamp ? 0 : end;
                for(int n=0;n<available;n++)
                {
                    ref readonly var t=ref latest[newest==0 ? end-n : n];
                    if(t.frameStartTimestamp<=last) continue;
                    last=t.frameStartTimestamp;
                    frames[next]=new FrameCost
                    {
                        ObservedAgo=now, FrameMs=t.cpuFrameTime, MainMs=t.cpuMainThreadFrameTime,
                        RenderMs=t.cpuRenderThreadFrameTime, GpuMs=t.gpuFrameTime,
                        PresentWaitMs=t.cpuMainThreadPresentWaitTime
                    };
                    next=(next+1)%frames.Length;
                    if(count<frames.Length) count++;
                }
                return newest;
            }

            internal FrameCost[] Before(double now)
            {
                var result=new FrameCost[count];
                for(int i=0;i<count;i++)
                {
                    result[i]=frames[(next+frames.Length-1-i)%frames.Length];
                    result[i].ObservedAgo=now-result[i].ObservedAgo;
                }
                return result;
            }
        }

        const float Shown=6, Patience=5, Beat=.5f;
        readonly History history=new();
        Expedition game;
        GUIStyle style;
        string file, label;
        int number;
        float asked=-1, until;
        internal bool Busy => asked>=0;

        static string Folder => Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT") is { Length:>0 } root
            ? root : Application.persistentDataPath,"Shots");

        string ShotPath => Path.Combine(Folder,number.ToString("0000",CultureInfo.InvariantCulture));

        // Numbers never repeat, also after pictures were thrown away in between.
        public static int Next(string folder)
        {
            int last=0;
            if(Directory.Exists(folder))
                foreach(var path in Directory.EnumerateFiles(folder))
                    if(int.TryParse(Path.GetFileNameWithoutExtension(path),NumberStyles.None,CultureInfo.InvariantCulture,out int n))
                        last=Mathf.Max(last,n);
            return last+1;
        }

        void Awake() => game=GetComponent<Expedition>();

        Vector3 Velocity => game.InOrbit ? game.Path.LocalVelocity : game.Local.Velocity;

        static float Scale => (GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset)?.renderScale ?? 1;

        internal sealed class History
        {
            readonly Moment[] track=new Moment[60];
            int beats;
            double start;
            Moment interval;

            internal ref Moment Latest => ref track[(beats-1)%track.Length];

            // Keep brief taps and the largest throw of each stick between samples.
            internal void Observe(Hands hands,Footing feet)
            {
                interval.MoveKeys|=hands.MoveKeys;
                interval.Devices=hands.Devices;
                interval.OnPad=hands.OnPad?1:0;
                if(hands.RawLeft.sqrMagnitude>=interval.RawLeft.sqrMagnitude)
                    (interval.RawLeft,interval.ShapedLeft)=(hands.RawLeft,hands.ShapedLeft);
                if(hands.RawRight.sqrMagnitude>=interval.RawRight.sqrMagnitude)
                    (interval.RawRight,interval.ShapedRight)=(hands.RawRight,hands.ShapedRight);
                if(feet==null) return;
                interval.Causes|=(int)feet.Causes;
                feet.Causes=0;
            }

            // The first position anchors the clock. Only later samples have a rate.
            // A single paused or unfocused frame marks the whole interval.
            internal bool Advance(double now,float milliseconds,bool focused,bool paused,bool takingShot=false)
            {
                interval.Milliseconds=Mathf.Max(interval.Milliseconds,milliseconds);
                interval.Unfocused|=!focused;
                interval.Paused|=paused;
                if(beats>0)
                {
                    interval.Frames++;
                    if(!takingShot && now-start<Beat) return false;
                    interval.Seconds=(float)(now-start);
                }
                start=now;
                interval.Ago=(float)now;
                track[beats++%track.Length]=interval;
                interval=default;
                return true;
            }

            internal Moment[] Before(double now)
            {
                var way=new Moment[Mathf.Min(beats,track.Length)];
                for(int i=0;i<way.Length;i++)
                {
                    way[i]=track[(beats-1-i)%track.Length];
                    way[i].Ago=(float)now-way[i].Ago;
                }
                return way;
            }
        }

        Task<byte[]> picture, draining;
        byte[] pixels;

        // An outstanding readback owns its texture until the GPU completes. If
        // it times out, let Unity take new pictures while this one drains.
        void Abandon()
        {
            HideText(false);
            if(picture!=null) draining=picture;
            picture=null;
            asked=-1;
        }

        void OnDisable() { Framing=false; Abandon(); Dismiss(); }
        void OnApplicationQuit() { Abandon(); Dismiss(); }

        async Task<byte[]> Capture()
        {
            await Awaitable.EndOfFrameAsync(destroyCancellationToken);
            int width=Screen.width,height=Screen.height,stride=checked(width*3);
            var target=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32);
            try
            {
                ScreenCapture.CaptureScreenshotIntoRenderTexture(target);
                var read=await AsyncGPUReadback.RequestAsync(target,0,TextureFormat.RGB24);
                if(read.hasError) throw new IOException("Screen readback failed");
                if(!this || draining!=null) return null;
                int size=checked(height*stride);
                var data=read.GetData<byte>();
                if(data.Length!=size) throw new IOException("Unexpected pixel layout");
                if(pixels?.Length!=size) pixels=new byte[size];
                // Metal returns top-down rows. The PNG encoder takes bottom-up.
                for(int y=0;y<height;y++)
                    Unity.Collections.NativeArray<byte>.Copy(data,y*stride,pixels,(height-1-y)*stride,stride);
            }
            finally { RenderTexture.ReleaseTemporary(target); }
            await Awaitable.BackgroundThreadAsync();
            return ImageConversion.EncodeArrayToPNG(pixels,UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8_UNorm,(uint)width,(uint)height);
        }

        // Only the active shot may publish. A worker finishing after a timeout
        // or shutdown has no path to write to and cannot replace a newer file.
        void Finish()
        {
            var ready=picture;
            picture=null;
            try
            {
                var bytes=ready.GetAwaiter().GetResult();
                if(bytes==null || bytes.Length==0) throw new IOException("Empty screenshot");
                string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
                try
                {
                    File.WriteAllBytes(temp,bytes);
                    File.Move(temp,file);
                }
                finally { if(File.Exists(temp)) File.Delete(temp); }
                Saved(bytes);
            }
            catch(Exception error)
            {
                Debug.LogWarning($"Cannot save shot {number}. {error.Message}");
                Show($"SHOT {number} WAS NOT SAVED");
            }
        }

        void Update()
        {
            PollDelivery();
            // A tap just before U can fall entirely between two half-second samples.
            bool takingShot=!game.Reading && game.Hands.Down(Act.Picture) && !PrivateScreen;
            history.Observe(game.Hands,game.Feet);
            if(history.Advance(Time.realtimeSinceStartupAsDouble,Time.unscaledDeltaTime*1000,Application.isFocused,game.Paused,takingShot))
            {
                ref var sample=ref history.Latest;
                sample.Position=game.Local.Position;
                sample.Velocity=Velocity;
                sample.Attitude=game.Rotation;
                sample.RenderScale=Scale;
                sample.Walking=game.Seat==Expedition.Station.Walking;
                if(sample.Walking) sample.Feet=game.transform.position;
                if(game.Crew?.Active==true) foreach(var pilot in game.Crew.Pilots) GameLog.Hide(pilot.Name);
            }
            HideText(false);
            if(draining is { IsCompleted:true })
            {
                if(draining.IsFaulted) Debug.LogWarning(draining.Exception.GetBaseException().Message);
                draining=null;
            }
            if(Busy && Sensitive) held=null;
            if(waitingForFile) ReadNative();
            if(Framing && !Busy && !waitingForFile)
            {
                AdvanceFrame();
                return;
            }
            if(asked>=0)
            {
                if(picture!=null)
                {
                    if(picture.IsCompleted) Finish();
                    else if(Time.unscaledTime-asked>Patience)
                    {
                        Abandon();
                        Show($"SHOT {number} WAS NOT SAVED");
                    }
                    return;
                }
                if(File.Exists(file)) Saved(null);
                else if(Time.unscaledTime-asked>Patience) Show($"SHOT {number} WAS NOT SAVED");
                return;
            }
            if(Time.unscaledTime<until && game.Hands.ReviewShot && GetComponent<Instruments>() is { NoticeAvailable:true } ui)
            {
                ui.ReviewNotice();
                return;
            }
            if(takingShot) Take();
        }

        bool crewShot;
        internal static bool HidingText { get; private set; }

        // Names can appear in prompts and in cached cockpit meshes as well as chat.
        // Mask the rendered frame only, independent of how long PNG encoding takes.
        internal static void HideText(bool hide)
        {
            if(HidingText==hide) return;
            HidingText=hide;
            Shader.SetGlobalFloat("_HideInstrumentText",hide?1:0);
        }

        void Hold(Record shot)
        {
            crewShot=WithCrew;
            if(crewShot)
            {
                HideText(true);
                // Free text can mention a pilot who already left the session.
                shot.Message=null;
                shot.Contacts=null;
                lines=null;
            }
            else lines=GameLog.Latest();
            held=shot;
        }

        void Take()
        {
            try
            {
                Dismiss();
                Directory.CreateDirectory(Folder);
                number=Next(Folder);
                string name=ShotPath;
                var shot=Describe();
                if(!Sensitive) Hold(shot);
                string record=JsonUtility.ToJson(shot,true);
                using(var writer=new StreamWriter(File.Open(name+".json",FileMode.CreateNew,FileAccess.Write)))
                    writer.Write(record);
                // The flight as it was last saved, to stand in the same world again.
                string save=Path.Combine(Path.GetDirectoryName(Folder),"Journey.sav");
                if(!game.TestFlight && File.Exists(save)) File.Copy(save,name+".sav");
                file=name+".png";
                if(draining==null && Application.platform==RuntimePlatform.OSXPlayer &&
                    SystemInfo.graphicsDeviceType==GraphicsDeviceType.Metal && SystemInfo.supportsAsyncGPUReadback)
                    picture=Capture();
                else ScreenCapture.CaptureScreenshot(file);
                asked=Time.unscaledTime;
                until=0;
            }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning($"Cannot take a picture. {error.Message}");
                Show("NO PICTURE. THE FOLDER CANNOT BE WRITTEN");
            }
        }

        Record Describe()
        {
            double now=Time.realtimeSinceStartupAsDouble;
            var eye=game.eyes.transform;
            var air=game.weather.Airflow;
            var snow=game.weather.Snow;
            Vector4 planet=Shader.GetGlobalVector("_PlanetDeparture");
            return new Record
            {
                Build=Instruments.BuildNumber, Time=DateTime.Now.ToString("s",CultureInfo.InvariantCulture),
                Ship=game.Hull.Name, Seat=game.Seat.ToString(), World=OceanWorld.Name(OceanWorld.World),
                Title=game.AtTitle, Orbit=game.InOrbit, Landed=game.FreightLanded, Exterior=game.Exterior,
                Latitude=game.Latitude, Longitude=game.SurfaceAngle, Epoch=BinarySystem.Time,
                Altitude=planet.w>0 ? (float)OceanWorld.RadiusOf(FlightScenery.Nearest)*(1/planet.w-1) : game.Altitude, Warping=game.Route.Active, Planet=planet, Cloud=air.Coverage, Rain=air.Rain, Snow=snow?.Air.Fall ?? 0, Lying=snow?.Lying ?? 0, Celsius=snow?.Air.Celsius ?? 0, Weather=air.Seconds,
                View=game.eyes.fieldOfView, FramesPerSecond=(float)GetComponent<Instruments>().FramesPerSecond,
                Position=game.Local.Position, Velocity=Velocity, Attitude=game.Rotation, Eye=eye.position, Look=eye.rotation,
                Player=Application.dataPath, Screen=$"{UnityEngine.Screen.width} x {UnityEngine.Screen.height}", Graphics=SystemInfo.graphicsDeviceName,
                System=SystemInfo.operatingSystem, Width=UnityEngine.Screen.width, Height=UnityEngine.Screen.height,
                MemoryMb=SystemInfo.systemMemorySize, GraphicsMemoryMb=SystemInfo.graphicsMemorySize, Settings=Choices(game.Settings),
                Message=game.Message, Seed=game.TestFlight?LandingSite.First:Journey.Seed, TimeWarp=game.Warp, Pilots=game.Crew?.Active==true ? game.Crew.Pilots.Length : 1,
                Engine=game.EngineOn, Gear=game.GearDown, Holding=game.Holding, Cruising=game.Cruising, Boosting=game.Boosting,
                Afloat=game.Afloat, Paused=game.Paused, Map=game.Map.Open,
                RenderScale=Scale, SelectedFps=game.Settings.frames, TargetFrameRate=Application.targetFrameRate,
                VSyncCount=QualitySettings.vSyncCount, RefreshHz=Screen.currentResolution.refreshRateRatio.value,
                FrameCosts=RenderScale.RecentCosts(now),
                Speed=game.PilotSpeed, Climb=game.VerticalSpeed, Clearance=game.Local.Clearance, SpeedCap=game.SpeedCap,
                Battery=game.PowerPercent, Hull=game.damage.Integrity,
                PeakGearAirspeed=game.Crew?.Visiting==true ? -1 : game.damage.PeakGearAirspeed,
                LegLoss=game.damage.LegLoss(),
                SunHeight=RenderSettings.sun ? -RenderSettings.sun.transform.forward.y : 0,
                Trike=game.Trike?.Root ? game.Trike.Root.position : Vector3.zero, Before=history.Before(now), Contacts=game.Local.Contacts.Latest()
            };
        }

        static Chosen Choices(FlightSettings s) => new()
        {
            Preset=s.preset, Level=s.level, Frames=s.frames, Enlarge=s.enlarge, Edges=s.edges, Shadows=s.shadows, Corners=s.corners,
            Clouds=s.clouds, Plants=s.plants, Visor=s.visor, Brightness=s.brightness, Size=s.size, Floor=s.floor, Sharpness=s.sharpness,
            Blur=s.blur, Glow=s.glow, Grain=s.grain, ViewFoot=s.viewFoot, ViewSeat=s.viewSeat, MatchScreen=s.vsync, FullScreen=s.fullscreen,
            Reflections=s.reflections, Haze=s.haze, Vignette=s.vignette
        };

        void Show(string text)
        {
            asked=-1;
            label=text;
            until=Time.unscaledTime+Shown;
            Debug.Log(text);
        }

        void OnGUI()
        {
            if(Busy && Sensitive) held=null;
            if(Event.current.type!=EventType.Repaint || Time.unscaledTime>=until || Reviewing || game.Walk!=null && game.Danger!=null) return;
            bool review=GetComponent<Instruments>().NoticeAvailable;
            if(CanReview && (game.Paused && !game.Pack.Open || game.TitleSettings)) return;
            bool pad=game.Hands.OnPad;
            string action=pad ? game.Hands.Sony ? Hands.Sign(Btn.Create)+"  Report a problem" : "Pause menu: Report"
                : "Middle click   Report";
            string notice=review && label.Length+3+action.Length<=40 ? label+" · "+action : label;
            style??=new GUIStyle(GUI.skin.label){ alignment=TextAnchor.MiddleCenter, fontStyle=FontStyle.Bold };
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            GUI.depth=-10;
            style.fontSize=Mathf.RoundToInt(22*scale);
            float width=PadSigns.Measure(notice,game.Hands.Sony,style)+36*scale;
            var box=new Rect((Screen.width-width)/2,44*scale,width,38*scale);
            style.normal.textColor=style.hover.textColor=CabinLight.Porcelain;
            GUI.color=CabinLight.Overlay;
            GUI.DrawTexture(box,Texture2D.whiteTexture);
            GUI.color=Color.white;
            PadSigns.Write(box,notice,game.Hands.Sony,CabinLight.Porcelain,style);
        }
    }
}

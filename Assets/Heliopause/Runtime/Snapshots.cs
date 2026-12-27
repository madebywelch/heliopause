using System;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // U takes a picture of exactly what the player sees and shows its number,
    // so they can say "shot 12". A record beside it says where to stand to see it again.
    [DisallowMultipleComponent]
    public sealed class Snapshots : MonoBehaviour
    {
        [Serializable]
        struct Record
        {
            public string Build, Time, Ship, Seat, World;
            public bool Title, Orbit, Landed, Exterior;
            public double Latitude, Longitude, Epoch;
            public float Altitude, Cloud, Rain, Weather, View, FramesPerSecond;
            public Vector3 Position, Velocity, Eye;
            public Quaternion Attitude, Look;
        }

        const float Shown=6, Patience=5;
        Expedition game;
        GUIStyle style;
        string file, label;
        int number;
        float asked=-1, until;

        static string Folder => Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT") is { Length:>0 } root
            ? root : Application.persistentDataPath,"Shots");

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

        void Update()
        {
            if(asked>=0)
            {
                if(File.Exists(file)) Show($"SHOT {number}");
                else if(Time.unscaledTime-asked>Patience) Show($"SHOT {number} WAS NOT SAVED");
                return;
            }
            if(Keyboard.current?.uKey.wasPressedThisFrame==true && !game.Map.Naming && game.Crew?.MenuOpen!=true) Take();
        }

        void Take()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                number=Next(Folder);
                string name=Path.Combine(Folder,number.ToString("0000",CultureInfo.InvariantCulture));
                File.WriteAllText(name+".json",JsonUtility.ToJson(Describe(),true));
                file=name+".png";
                // Unity takes the finished frame and writes it beside the game.
                ScreenCapture.CaptureScreenshot(file);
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
            var eye=game.eyes.transform;
            var air=game.weather.Airflow;
            return new Record
            {
                Build=Instruments.BuildNumber, Time=DateTime.Now.ToString("s",CultureInfo.InvariantCulture),
                Ship=game.Hull.Name, Seat=game.Seat.ToString(), World=OceanWorld.Name(OceanWorld.World),
                Title=game.AtTitle, Orbit=game.InOrbit, Landed=game.FreightLanded, Exterior=game.Exterior,
                Latitude=game.Latitude, Longitude=game.SurfaceAngle, Epoch=BinarySystem.Time,
                Altitude=game.Altitude, Cloud=air.Coverage, Rain=air.Rain, Weather=air.Seconds,
                View=game.eyes.fieldOfView, FramesPerSecond=(float)GetComponent<Instruments>().FramesPerSecond,
                Position=game.Local.Position, Velocity=game.InOrbit ? game.Path.LocalVelocity : game.Local.Velocity, Attitude=game.Rotation, Eye=eye.position, Look=eye.rotation
            };
        }

        void Show(string text)
        {
            asked=-1;
            label=text;
            until=Time.unscaledTime+Shown;
            Debug.Log(text);
        }

        void OnGUI()
        {
            if(Event.current.type!=EventType.Repaint || Time.unscaledTime>=until) return;
            style??=new GUIStyle(GUI.skin.label){ alignment=TextAnchor.MiddleCenter, fontStyle=FontStyle.Bold };
            float scale=Mathf.Min(Screen.width/1280f,Screen.height/800f);
            GUI.depth=-10;
            style.fontSize=Mathf.RoundToInt(22*scale);
            float width=style.CalcSize(new GUIContent(label)).x+36*scale;
            var box=new Rect((Screen.width-width)/2,44*scale,width,38*scale);
            GUI.color=new Color(.021f,.045f,.065f,.9f);
            GUI.DrawTexture(box,Texture2D.whiteTexture);
            GUI.color=Color.white;
            GUI.Label(box,label,style);
        }
    }
}

using System.Collections;
using System.IO;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("creative")]
        static IEnumerator Creative(Vector3 spot,Vector3 light)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            game.Settings.hud=true;
            Helmet(false);
            var day=SunClock.At(OceanWorld.World,game.Latitude,game.SurfaceAngle,0,BinarySystem.Time);
            BinarySystem.Reset(day.Rise+day.Light*.35);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            Place(new Vector3(15,0,-4),30);
            Face(30,12);
            game.Pack.Reset();
            game.Pack.LoadBelt(true);
            game.Pack.Stow();
            yield return Frames(75);
            InputSystem.QueueStateEvent(Mouse.current,new MouseState { position=new Vector2(12,12) });
            InputSystem.Update();
            var menu=game.weather.DebugPanel;
            yield return Tap(Key.F4);
            if(!menu.Open) throw new System.InvalidOperationException("Creative did not open");
            foreach(WeatherDebug.Kind tab in System.Enum.GetValues(typeof(WeatherDebug.Kind)))
            {
                menu.Select(tab);
                if(tab==WeatherDebug.Kind.Items) menu.Index=3;
                if(tab==WeatherDebug.Kind.Parts) menu.Index=1;
                yield return Frames(15);
                Save("creative-"+tab);
            }
            menu.Select(WeatherDebug.Kind.Animals);
            float prior=Time.captureDeltaTime,volume=AudioListener.volume;
            Time.captureDeltaTime=1f/30;
            AudioListener.volume=game.Settings.volume;
            bool recording=AudioRenderer.Start();
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using var film=File.Create(Path.Combine(Folder,"creative-film.txt"));
            using var audio=new BinaryWriter(File.Create(Path.Combine(Folder,"creative-audio.txt")));
            File.WriteAllText(Path.Combine(Folder,"creative-rate.txt"),AudioSettings.outputSampleRate.ToString());
            try
            {
                for(int frame=0;frame<180;frame++)
                {
                    if(frame==18) menu.Search("Reed");
                    if(frame==42) menu.Choose(game);
                    if(frame>=50 && frame<95) Face(Mathf.Lerp(30,48,(frame-50)/45f),12);
                    if(frame==96 || frame==97)
                    {
                        Debug.Log($"LOOK Creative aim {menu.Aiming} site {menu.HasSite} reason {menu.Reason} result {menu.Message}");
                        InputSystem.QueueStateEvent(Mouse.current,new MouseState { buttons=(ushort)(frame==96?1:0) });
                        InputSystem.Update();
                    }
                    if(frame==112) Press(Key.Escape);
                    if(frame==113) Press();
                    if(frame==120) Press(Key.F4);
                    if(frame==121) Press();
                    yield return Frames(1);
                    Grab(image);
                    var jpg=image.EncodeToJPG(90);
                    film.Write(jpg,0,jpg.Length);
                    int count=AudioRenderer.GetSampleCountForCaptureFrame();
                    using var buffer=new NativeArray<float>(2*count,Allocator.Temp);
                    if(count>0 && AudioRenderer.Render(buffer))
                        foreach(float sample in buffer) audio.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                }
            }
            finally
            {
                if(recording) AudioRenderer.Stop();
                Time.captureDeltaTime=prior;
                AudioListener.volume=volume;
                Object.Destroy(image);
                menu.Close(game);
            }
        }
    }
}

using System;
using System.IO;
using Unity.Collections;
using UnityEngine.InputSystem;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("exposure-table")]
        static IEnumerator ExposureTable(Vector3 spot,Vector3 light)
        {
            for(int w=0;w<5;w++)
            {
                var day=WorldClimate.DayAt(w,0,0,0,0);
                var gas=WorldAtmosphere.Sample(w,0,0);
                Debug.Log($"LOOK exposure {OceanWorld.Name(w)} {day.High:F2} {day.Low:F2} {gas.PressureKPa:F2} {gas.OxygenKPa:F3}");
            }
            yield break;
        }

        static void ExposureChecks()
        {
            static void Check(bool ok,string stage)
            {
                if(!ok) throw new InvalidOperationException("Exposure failed at "+stage);
            }
            BodyAir air=default;
            air.Step(1,false,false,94,17);
            Check(air.Lack==0 && air.Grey==0 && air.Pant==0 && !air.Held,"good air");
            air.Step(600,false,false,62,11.3f);
            Check(air.Pant is >0 and <.66f && air.Lack==0 && air.Grey==0 && !air.Held,"short breath on a high pass");
            air.Step(1,true,false,74,12.4f);
            Check(air.Pant>.62f && air.Grey==0,"first gasp");
            air.Step(10,true,false,74,12.4f);
            Check(air.Grey>0 && air.Lack<.1f,"grey edges");
            air.Step(1200,true,false,74,12.4f);
            Check(air.Lack<1,"thin air plateau");
            air.Step(1,false,false,94,17);
            Check(air.Pant==0 && air.Grey>0 && air.Lack>0,"first clean breath");
            air.Step(5,false,false,94,17);
            Check(air.Grey==0 && air.Lack==0,"recovered");
            air.Step(2,true,false,0,0);
            Check(air.Held && air.Pant==0 && air.Grey>0,"vacuum tunnel");
            air.Step(10,true,false,0,0);
            Check(air.Lack==1,"vacuum blackout");
            air=default;
            air.Step(160,true,false,68,6.555f);
            Check(air.Lack<1 && air.Grey==1,"Ochre");
            air.Step(1,true,false,68,6.555f);
            Check(air.Lack==1,"Ochre blackout");
            air=default;
            air.Step(12,true,true,0,0);
            Check(air.Held && air.Lack<.21f,"underwater");
            var cold=new Elements();
            cold.Step(Outfit.None,-50,3);
            Check(cold.Warmth<-.02f && cold.Haze==0,"shiver");
            cold.Step(Outfit.None,-50,40);
            Check(cold.Haze>0 && cold.Vigour<1,"cold sight");
            cold.Step(Outfit.None,-50,55);
            Check(cold.Warmth==-1,"cold blackout");
            cold.Revive();
            cold.Step(Outfit.None,21,20);
            Check(cold.Warmth<0 && cold.Haze==0,"warming");
            cold.Step(Outfit.Cold,-50,40);
            Check(cold.Warmth==0,"protected");
            Debug.Log("LOOK exposure stages pass");
        }

        [LookView("exposure-film")]
        static IEnumerator ExposureFilm(Vector3 spot,Vector3 light) => FilmExposure(false);

        [LookView("breath-film")]
        static IEnumerator BreathFilm(Vector3 spot,Vector3 light) => FilmExposure(true);

        static IEnumerator FilmExposure(bool breath)
        {
            ExposureChecks();
            game.Settings=new FlightSettings { music=0, hud=false };
            game.GetComponent<Instruments>().enabled=true;
            game.enabled=true;
            SitMinute(Expedition.Station.Walking);
            const int fps=24;
            Time.captureDeltaTime=1f/fps;
            foreach(int w in breath ? new[]{3} : new[]{3,1,4})
            {
                Press();
                game.Wear(Outfit.Field);
                game.weather.DebugPanel.Set(game,WeatherPreset.Live);
                OceanWorld.World=w;
                LandingSite site;
                if(w!=4) site=LandingSite.Find(1);
                else if(!MoonViews.Clearing(0,out site)) throw new InvalidOperationException("No moon clearing");
                var day=WorldClimate.DayAt(w,site.Latitude,site.Longitude,0,0);
                BinarySystem.Reset(day.Sunrise+day.Length*(w==1?.25:.14));
                game.Local.Park(site);
                game.StopTurn(site.Pose);
                if(w!=4) game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                game.Atmosphere.Reset(101.3f,100);
                yield return Frames(85);
                float yaw=breath ? 0 : -33;
                Place(new Vector3(13,0,-12),yaw);
                Face(yaw,6);
                yield return Frames(35);
                if(!game.Outside) throw new InvalidOperationException("Still aboard");
                typeof(Elements).GetProperty("Warmth",Instance).SetValue(game.Elements,0f);
                game.Wear(Outfit.None);
                game.Pack.Reset();
                string name=OceanWorld.Name(w);
                var image=new Texture2D(960,540,TextureFormat.RGB24,false);
                using var movie=File.Create(Path.Combine(Folder,name+".mjpeg"));
                using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,name+".pcm")));
                float master=AudioListener.volume;
                if(!AudioRenderer.Start()) throw new InvalidOperationException("No audio");
                using var friend=breath ? new CrewSuit(game,3) : null;
                using var gear=breath ? new CrewGear(game.Crew,game) : null;
                var channels=typeof(CrewSession).GetField("channels",Instance);
                var saved=channels.GetValue(game.Crew);
                Vector3 feet=default;
                int turnFrame=-1;
                if(breath)
                {
                    var active=(IDictionary)typeof(CrewGear).GetField("active",Instance).GetValue(gear);
                    active[3]=game.Pack.CaptureGear(game);
                    channels.SetValue(game.Crew,new CrewReplica[]{gear});
                }
                AudioListener.volume=game.Settings.volume;
                try
                {
                    for(int f=0;f<15*fps;f++)
                    {
                        if(f==fps*(breath?4:5)) Press(Key.W);
                        if(!breath && f==fps*7) Press();
                        if(breath)
                        {
                            if(f==fps*6) Press(Key.W,Key.LeftShift);
                            if(turnFrame<0 && f>=fps*7 && game.Feet.Pace>4 && game.Visor.Lungs.Flow>.3f)
                            {
                                turnFrame=f;
                                Debug.Log($"LOOK steam turn frame={f} speed={game.Feet.Pace:F1} flow={game.Visor.Lungs.Flow:F2}");
                                Press();
                            }
                            if(turnFrame<0 && f>=fps*10) throw new InvalidOperationException("No sprint with visible breath on Rime");
                            float t=turnFrame<0 ? 0 : (float)(f-turnFrame)/fps;
                            float turn=Mathf.SmoothStep(0,180,t*1.8f)+Mathf.SmoothStep(0,65,t-2);
                            Face(yaw+turn,6);
                            if(t==1)
                                feet=Ground(game.transform.position+game.Feet.Facing(yaw+245)*Vector3.forward*3);
                            if(t>=1)
                                friend.Show(feet,game.Feet.Facing(yaw+365),0,Vector3.zero,false,false,1f/fps,outside:true,shut:0);
                        }
                        yield return Frames(1);
                        if(breath && f%(fps/2)==0)
                        {
                            var cloud=typeof(Expedition).GetField("breathCloud",Instance).GetValue(game);
                            int count=cloud==null ? 0 : (int)typeof(BreathCloud).GetField("count",Instance).GetValue(cloud);
                            Debug.Log($"LOOK steam {(float)f/fps:F1}s visible={count} speed={game.Feet.Pace:F1} mist={game.Mist:F2} wind={game.weather.LocalAir.SurfaceWind}");
                        }
                        int n=AudioRenderer.GetSampleCountForCaptureFrame();
                        using(var buffer=new NativeArray<float>(2*n,Allocator.Temp))
                        {
                            if(n==0 || !AudioRenderer.Render(buffer)) throw new InvalidOperationException("Missing audio");
                            foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                        }
                        var rt=GameViewTarget();
                        var prior=RenderTexture.active;
                        var copy=RenderTexture.GetTemporary(image.width,image.height,0,RenderTextureFormat.ARGB32);
                        if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(rt,copy,new Vector2(1,-1),Vector2.up);
                        else Graphics.Blit(rt,copy);
                        RenderTexture.active=copy;
                        image.ReadPixels(new Rect(0,0,image.width,image.height),0,0);
                        RenderTexture.active=prior;
                        RenderTexture.ReleaseTemporary(copy);
                        var jpg=image.EncodeToJPG(90);
                        movie.Write(jpg,0,jpg.Length);
                        if(f%fps==0) Debug.Log($"LOOK {name} {f/fps}s {AudioSettings.outputSampleRate}Hz outside={game.Outside} {game.Elements.Felt:F1}C warmth={game.Warmth:F3} air={game.Breath:F3} grey={game.Grey:F2} voice={game.sounds.Suit.Breath:F3} flow={game.Visor.Lungs.Flow:F2} held={game.Pack.Held}");
                    }
                }
                finally
                {
                    if(breath) channels.SetValue(game.Crew,saved);
                    AudioRenderer.Stop();
                    AudioListener.volume=master;
                    UnityEngine.Object.Destroy(image);
                }
            }
        }
    }
}

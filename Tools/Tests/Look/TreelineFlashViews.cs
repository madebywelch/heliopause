using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Shot 0209. Point HELIOPAUSE_SAVE_ROOT at a scratch copy containing
        // 0209.sav renamed Journey.sav. Run treeline-209 alone with
        // HELIOPAUSE_LOOK_SIZE=3456x2168 HELIOPAUSE_SITE_SEED=987735.
        [LookView("treeline-209")]
        static IEnumerator Treeline209(Vector3 spot,Vector3 light)
        {
            game.enabled=false;
            if(Journey.Seed!=987735 || ReliefMap.Revision!=2 || !Journey.Resume(game))
                throw new InvalidOperationException("Need the Vesper save from shot 0209");
            Helmet(false);
            var eye=new Vector3(7.323302f,.65839046f,10.451059f);
            var look=new Quaternion(-.003872665f,.75219059f,-.02594877f,-.65842319f);
            game.eyes.transform.SetPositionAndRotation(eye,look);
            game.eyes.fieldOfView=64;
            var pipeline=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            var plants=game.weather.GetComponent<FloraField>();
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            int total=0;
            foreach(string preset in new[]{"High","Low"})
            {
                var settings=FlightSettings.Parse(game.Settings.Write());
                settings.Choose(preset);
                settings.size=.7f;
                settings.Revision++;
                game.Settings=settings;
                PictureOptions.Forced=true;
                yield return Frames(4);
                PictureOptions.Forced=false;
                RenderScale.Apply(pipeline,.7f);
                BinarySystem.Reset(101.9615685408935);
                game.weather.Airflow.Seek(82939.96f,game.Altitude,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
                for(int j=0;j<150;j++)
                {
                    game.weather.Simulate(game,1f/60);
                    plants.Refresh(false);
                    yield return Frames(1);
                }
                while(ShaderUtil.anythingCompiling) yield return Frames(1);
                game.eyes.GetComponent<CameraResponse>().Snap();
                Debug.Log($"LOOK treeline {preset} scale {pipeline.renderScale} plants {settings.plants} reflections {settings.reflections} eye {game.eyes.transform.position} sun {SolarSystem.Observe(game).Direction}");
                yield return Frames(6);
                yield return TreelinePixels(preset,300,count=>total+=count);
            }
            // Keep the evidence from both presets even when the first fails.
            if(total>0) throw new InvalidOperationException($"Treeline brighter than sky in {total} frames. See High.csv and Low.csv.");
        }

        static IEnumerator TreelinePixels(string label,int frames,Action<int> report)
        {
            const int width=3456,height=2168,top=520,bottom=980;
            var copy=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32);
            var strip=new Texture2D(width,bottom-top,TextureFormat.RGBA32,false);
            int flashes=0;
            using var log=new StreamWriter(Path.Combine(Folder,label+".csv"));
            log.WriteLine("frame,sky,peak,x,y,count");
            for(int frame=0;frame<frames;frame++)
            {
                game.weather.Simulate(game,1f/36);
                yield return Frames(1);
                var rt=GameViewTarget();
                if(rt.width!=width || rt.height!=height) throw new InvalidOperationException("Wrong shot size");
                var prior=RenderTexture.active;
                if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(rt,copy,new Vector2(1,-1),Vector2.up);
                else Graphics.Blit(rt,copy);
                RenderTexture.active=copy;
                strip.ReadPixels(new Rect(0,height-bottom,width,bottom-top),0,0,false);
                RenderTexture.active=prior;
                var pixels=strip.GetRawTextureData<Color32>();
                int Luma(int x,int y)
                {
                    var c=pixels[(bottom-1-y)*width+x];
                    return (54*c.r+183*c.g+19*c.b+128)>>8;
                }
                // Sunlit cloud just above the ridge. Exclude Swift's hull,
                // but include the view through its opposite window.
                int sky=0;
                for(int row=520;row<720;row+=40)
                for(int col=800;col<2600;col+=40)
                {
                    int patch=0;
                    for(int y=row;y<row+40;y++)
                    for(int x=col;x<col+40;x++) patch+=Luma(x,y);
                    sky=Math.Max(sky,patch/1600);
                }
                int peak=-1,px=0,py=0,count=0;
                for(int y=820;y<bottom;y++)
                for(int x=430;x<width;x++)
                {
                    if(x<760 && (x<450 || x>545 || y>885 || y<835)) continue;
                    int value=Luma(x,y);
                    if(value>sky) count++;
                    if(value>peak) (peak,px,py)=(value,x,y);
                }
                log.WriteLine($"{frame},{sky},{peak},{px},{py},{count}");
                if(count>0) flashes++;
                if(count>0 && flashes==1 || frame==frames-1 && flashes==0) Save(label);
            }
            Debug.Log($"LOOK treeline {label} {(flashes>0?"FAIL":"PASS")} {flashes}/{frames} frames above sky");
            RenderTexture.ReleaseTemporary(copy);
            UnityEngine.Object.Destroy(strip);
            report(flashes);
        }
    }
}

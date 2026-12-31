using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Supply the shot's save beside this file, or set HELIOPAUSE_SAVE_ROOT
        // to a scratch profile containing it as Journey.sav.
        static void PrepareBay183()
        {
            ReliefMap.NewFlight=3;
            Environment.SetEnvironmentVariable("HELIOPAUSE_SITE_SEED","987735");
            Environment.SetEnvironmentVariable("HELIOPAUSE_LOOK_SIZE","3456x2168");
            string source=Path.Combine(Environment.GetEnvironmentVariable("HELIOPAUSE_SOURCE"),"Tools/Tests/Look/0183.sav");
            if(File.Exists(source))
            {
                string profile=Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(profile);
                File.Copy(source,Path.Combine(profile,"Journey.sav"));
                Environment.SetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT",profile);
            }
        }

        [LookView("bay-183")]
        static IEnumerator Bay183(Vector3 spot,Vector3 light)
        {
            game.enabled=false;
            // A queued timing run can replay the recorded pose and uniform
            // values without including a player's save in the branch.
            bool replay=Costed && !Journey.Available;
            if(replay)
            {
                game.Local.ManualEntry(.017684912007159347,.03284383524765512,28.744074,Vector3.zero);
                game.StopTurn(new Quaternion(-.002800677f,.47895688f,.07309812f,.8747851f));
                Call(game,"SetStation",Expedition.Station.Walking);
            }
            else if(Journey.Seed!=987735 || !Journey.Resume(game) || !game.Local.Embedded)
                throw new InvalidOperationException("Need the wreck save from shot 0183");
            var low=FlightSettings.Parse(game.Settings.Write());
            low.Choose("Low");
            low.Revision++;
            game.Settings=low;
            PictureOptions.Forced=true;
            yield return Frames(4);
            PictureOptions.Forced=false;
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=-1;
            var pipeline=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            pipeline.renderScale=.7f;
            Helmet(false);
            game.eyes.fieldOfView=64;
            var plants=game.weather.GetComponent<FloraField>();
            var eye=new Vector3(.181771f,4.188445f,.007723f);
            var look=new Quaternion(-.0294428f,.8349519f,-.0270746f,-.5488676f);
            var forward=Vector3.ProjectOnPlane(game.Rotation*(look*Vector3.forward),Vector3.up).normalized;
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            IEnumerator Frame(string name,Vector3 at,Quaternion turn,bool pair)
            {
                game.eyes.transform.SetPositionAndRotation(at,turn);
                BinarySystem.Reset(435.67653022147715);
                game.weather.DebugPanel.Set(game,WeatherPreset.Live);
                game.weather.Airflow.Seek(83273.68f,game.Altitude,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
                for(int i=0;i<140;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    plants.Refresh(false);
                    yield return Frames(1);
                }
                plants.Refresh(true);
                float before=Shader.GetGlobalVector("_WaterPlane").w,after=Shader.GetGlobalFloat("_SeaDistance");
                if(replay && pair)
                {
                    before=name=="shore" ? 124.2788f : 100.13f;
                    var plane=Shader.GetGlobalVector("_WaterPlane");
                    plane.w=before;
                    Shader.SetGlobalVector("_WaterPlane",plane);
                }
                Debug.Log($"LOOK bay {name} Low {pipeline.renderScale} shadow {pipeline.shadowDistance} at {game.Local.Position} eye {game.Rotation*at} contact {before} sea {after}");
                void Old()=>Shader.SetGlobalFloat("_SeaDistance",before);
                void Fixed()=>Shader.SetGlobalFloat("_SeaDistance",after);
                if(Costed && pair)
                {
                    yield return Cost(name,Fixed,Old);
                    Fixed();
                    yield break;
                }
                if(pair)
                {
                    Old();
                    yield return Frames(6);
                    Save(name+"-before");
                }
                Fixed();
                yield return Frames(6);
                Save(name+"-after");
            }
            yield return Frame("wreck",eye,look,true);
            var level=Quaternion.Inverse(game.Rotation);
            float d=0;
            float Bed(float r)=>OceanWorld.Height(east+r*forward.x,north+r*forward.z);
            while(d<350 && Bed(d)>0) d++;
            d=Mathf.Max(0,d-4);
            yield return Frame("shore",Place(east+d*forward.x,north+d*forward.z,Mathf.Max(0,Bed(d))+1.8f),
                level*Quaternion.LookRotation(forward+Vector3.down*.06f),true);
            yield return Frame("above",Place(east,north,200),level*Quaternion.LookRotation(forward+Vector3.down*.78f),true);

            // Find two other inlets with land on both sides and across the water.
            int bays=0;
            for(int ring=4;ring<=40 && bays<2;ring++)
            for(int j=0;j<144 && bays<2;j++)
            {
                float a=j*Mathf.PI/72;
                double x=east+ring*1000*Math.Sin(a),z=north+ring*1000*Math.Cos(a);
                float H(int dx,int dz)=>OceanWorld.Height(x+dx,z+dz);
                if(H(0,0)>-1 || H(0,-120)>0 || H(0,380)<2 || H(320,0)<2 || H(-320,0)<2) continue;
                game.Local.ManualEntry(x/OceanWorld.Radius,(z-160)/OceanWorld.Radius,Mathf.Max(55,H(0,-160)+15),Vector3.zero);
                yield return Frame("bay-"+(++bays),level*new Vector3(0,3,14),level*Quaternion.Euler(15,0,0),false);
                ring+=3;
                break;
            }
            Debug.Log($"LOOK other bays {bays}");
        }
    }
}

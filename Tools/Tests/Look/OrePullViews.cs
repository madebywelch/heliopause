using System;
using System.Collections;
using UnityEngine;
using System.Collections.Generic;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("claw-iron-cost")]
        static IEnumerator ClawIronCost(Vector3 spot,Vector3 light)
        {
            var low=FlightSettings.Parse(game.Settings.Write());
            low.Choose("Low");
            low.size=1;
            low.Revision++;
            game.Settings=low;
            PictureOptions.Forced=true;
            yield return Frames(3);
            PictureOptions.Forced=false;
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=-1;
            if(FloraField.Distance!=.75f) throw new InvalidOperationException("Low was not taken");
            yield return Home();
            game.Pack.Reset();
            Helmet(false);
            Place(spot,0);
            yield return Frames(60);
            yield return TakeMultiTool();
            SetMode(HeldTools.ClawMode.Dig);
            Face(0,37);
            yield return Frames(60);
            var eye=game.eyes.transform;
            if(!Physics.Raycast(eye.position,eye.forward,out var hit,GroundTool.Range,Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore)) throw new InvalidOperationException("No surface in reach");

            // Replay a fixed contact to measure just the visual effect, without
            // remeshing or writing film frames. Alternate equal runs in the same view.
            var effect=new HeldTools.OrePull(game,game.Tools.InHand);
            var ore=new OreContact { Aimed=true,Point=hit.point,Normal=hit.normal,PiecePoint=hit.point,
                PieceOre=Matter.Iron,PieceRadius=.28f };
            var timing=new FrameTiming[1];
            var wall=new[]{new List<double>(),new List<double>()};
            var gpu=new[]{new List<double>(),new List<double>()};
            float pace=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/60;
            for(int pass=0;pass<4;pass++)
            {
                int on=pass%2;
                if(on==0) effect.Stop();
                for(int frame=0;frame<180;frame++)
                {
                    double before=Time.realtimeSinceStartupAsDouble;
                    if(on==1)
                    {
                        int phase=frame%30;
                        ore.Active=phase<24;
                        ore.Progress=ore.Active?phase/24f:0;
                        if(phase==24) ore.Serial++;
                        effect.Tick(ore,phase==24,1f/60);
                    }
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(frame<30) continue;
                    wall[on].Add(1000*(Time.realtimeSinceStartupAsDouble-before));
                    if(FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0)
                        gpu[on].Add(timing[0].gpuFrameTime);
                }
            }
            effect.Stop();
            effect.Dispose();
            Time.captureDeltaTime=pace;
            for(int on=0;on<2;on++)
            {
                var times=wall[on];
                var chip=gpu[on];
                times.Sort();
                chip.Sort();
                Debug.Log($"LOOK iron Low {game.eyes.pixelWidth}x{game.eyes.pixelHeight} beam {on} frames {times.Count} median {times[times.Count/2]:F2} ms p95 {times[times.Count*95/100]:F2} ms GPU median {(chip.Count>0?chip[chip.Count/2]:-1):F2} ms");
            }
        }
    }
}

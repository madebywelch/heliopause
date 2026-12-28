using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // What the animals take of a frame with a herd in view, on the main thread and
    // on the graphics chip, beside landings on every world. It uses nothing that
    // an older build lacks, so two builds can take turns on one machine.
    public static partial class LookViews
    {
        // Time this thread really worked, whatever else keeps the machine busy.
        [System.Runtime.InteropServices.DllImport("libSystem.dylib")] static extern ulong clock_gettime_nsec_np(int clock);
        static double Worked => clock_gettime_nsec_np(16)*1e-6;

        static IEnumerator LifeCost()
        {
            deadline+=1800;
            var timing=new FrameTiming[1];
            var all=new List<double>();
            for(int world=0;world<OceanWorld.PlanetCount;world++)
                for(uint seed=1;seed<4;seed++)
                {
                    OceanWorld.World=world;
                    game.Local.Park(LandingSite.Find(seed));
                    game.StopTurn(LandingSite.Current.Pose);
                    game.enabled=true;
                    yield return Frames(150);
                    game.enabled=false;
                    var fauna=game.Fauna;
                    var cpu=new List<double>();
                    var chip=new[]{new List<double>(),new List<double>()};
                    int drawn=0,most=0;
                    string slow="";
                    for(int i=0;i<720;i++)
                    {
                        var middle=Vector3.zero;
                        for(int k=0;k<fauna.Count;k++) middle+=fauna[k].Position/fauna.Count;
                        var way=Vector3.ProjectOnPlane(middle,Vector3.up).normalized;
                        var eye=way*Mathf.Max(18,middle.magnitude-34)+Vector3.up*(middle.y+4);
                        game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(middle+Vector3.up-eye));
                        game.eyes.fieldOfView=60;
                        // Sixty frames with the herd drawn, sixty without.
                        bool draw=i/60%2==0;
                        BinarySystem.Advance(1/60d);
                        game.weather.Simulate(game,1f/60);
                        int swept=GC.CollectionCount(0);
                        double from=Worked;
                        fauna.Tick(1f/60,draw);
                        double spent=Worked-from;
                        if(spent>3) slow+=FormattableString.Invariant($" {i}:{spent:F0}{(GC.CollectionCount(0)>swept?"gc":"")}");
                        if(draw) { cpu.Add(spent); drawn+=fauna.Rendered; most=Mathf.Max(most,fauna.Count); }
                        FrameTimingManager.CaptureFrameTimings();
                        yield return Frames(1);
                        if(i%60>12 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) chip[draw?0:1].Add(timing[0].gpuFrameTime);
                    }
                    double At(List<double> list,double share) { list.Sort(); return list.Count==0?0:list[(int)(share*(list.Count-1))]; }
                    all.AddRange(cpu);
                    Debug.Log(FormattableString.Invariant($"LOOK life-cost {OceanWorld.Name(world)} {seed}: {most} acting, {drawn/360f:F0} drawn, main thread {At(cpu,.5):F2} ms, 95% under {At(cpu,.95):F2}, worst {At(cpu,1):F2}, graphics {At(chip[0],.5):F2} against {At(chip[1],.5):F2} ms without them, slow frames{slow}"));
                    if(seed==1) Save($"life-cost-{world}");
                    game.enabled=true;
                }
            all.Sort();
            Debug.Log(FormattableString.Invariant($"LOOK life-cost in all: main thread {all[all.Count/2]:F2} ms, 95% under {all[(int)(.95*all.Count)]:F2}, worst {all[^1]:F2}"));
        }
    }
}

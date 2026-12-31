using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditorInternal;
using UnityEngine;

namespace Heliopause
{
    public static class PerfBuilder
    {
        // Development, because a release player does not name its markers. It
        // also slows scripts down, so HELIOPAUSE_PERF_RELEASE=1 is for comparisons.
        public static void Build()
        {
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=new[]{"Assets/Scenes/Heliopause.unity"}, locationPathName=Environment.GetEnvironmentVariable("HELIOPAUSE_PERF_APP"),
                target=BuildTarget.StandaloneOSX, options=
                    Environment.GetEnvironmentVariable("HELIOPAUSE_PERF_RELEASE")=="1" ? BuildOptions.None : BuildOptions.Development |
                    (Environment.GetEnvironmentVariable("HELIOPAUSE_PERF_DEEP")=="1" ? BuildOptions.EnableDeepProfilingSupport : BuildOptions.None)
            });
            Debug.Log("PERF build "+report.summary.result);
            EditorApplication.Exit(report.summary.result==BuildResult.Succeeded ? 0 : 1);
        }

        // Names the calls inside the longest frames of a traced run. The editor
        // parses a capture in the background, so wait for each file in turn.
        public static void Explain()
        {
            var folder=Environment.GetEnvironmentVariable("HELIOPAUSE_PERF");
            EditorPrefs.SetInt("Profiler.FrameCount",2000);
            var captures=new Queue<string>(Directory.GetFiles(folder,"*.raw"));
            var output=new StringBuilder();
            int waited=0;
            bool open=false;
            EditorApplication.update+=()=>
            {
                if(!open)
                {
                    if(captures.Count==0)
                    {
                        File.WriteAllText(Path.Combine(folder,"spikes.txt"),output.ToString());
                        EditorApplication.Exit(0);
                        return;
                    }
                    open=ProfilerDriver.LoadProfile(captures.Peek(),false);
                    waited=0;
                    if(!open) captures.Dequeue();
                    return;
                }
                var frames=new List<(float ms,int frame)>();
                for(int f=ProfilerDriver.firstFrameIndex;f<=ProfilerDriver.lastFrameIndex;f++)
                {
                    using var main=ProfilerDriver.GetRawFrameDataView(f,0);
                    if(main.valid) frames.Add((main.frameTimeMs,f));
                }
                if(frames.Count<ProfilerDriver.lastFrameIndex-ProfilerDriver.firstFrameIndex-8 && waited++<600) return;
                Debug.Log($"PERF {captures.Peek()} {frames.Count} frames after {waited} ticks");
                frames.Sort((a,b)=>b.ms.CompareTo(a.ms));
                output.AppendLine(Path.GetFileName(captures.Dequeue()));
                // The main thread often waits for what the frame before it queued.
                for(int i=0;i<Math.Min(24,frames.Count);i++)
                    for(int back=1;back>=0;back--)
                        if(frames[i].frame>back) Describe(output,frames[i].frame-back,back==0 ? frames[i].ms : 0);
                open=false;
            };
        }

        static readonly float floor=float.TryParse(Environment.GetEnvironmentVariable("HELIOPAUSE_PERF_FLOOR"),NumberStyles.Float,CultureInfo.InvariantCulture,out float set)?set:3;

        static void Describe(StringBuilder output,int frame,float ms)
        {
            output.AppendLine(FormattableString.Invariant($"== frame {frame} {(ms>0 ? ms : 0):F1} ms"));
            for(int thread=0;thread<160;thread++)
            {
                using var view=ProfilerDriver.GetRawFrameDataView(frame,thread);
                if(!view.valid) break;
                if(thread>0 && !view.threadName.Contains("Render Thread") && !view.threadName.Contains("Gfx")) continue;
                // Samples are stored in depth-first order with their child counts.
                var open=new Stack<int>();
                var lines=new List<string>();
                for(int s=0;s<view.sampleCount;s++)
                {
                    while(open.Count>0 && open.Peek()==0) open.Pop();
                    int depth=open.Count;
                    if(open.Count>0) open.Push(open.Pop()-1);
                    open.Push(view.GetSampleChildrenCount(s));
                    float time=view.GetSampleTimeMs(s);
                    if(time>Mathf.Max(Environment.GetEnvironmentVariable("HELIOPAUSE_PERF_DEEP")=="1"?1:floor,floor<3?0:ms*.05f)) lines.Add(new string(' ',depth)+FormattableString.Invariant($"{time:F1} {view.GetSampleName(s)}"));
                }
                if(lines.Count==0) continue;
                output.AppendLine("  ["+view.threadName+"]");
                foreach(var line in lines) output.AppendLine("  "+line);
            }
        }
    }
}

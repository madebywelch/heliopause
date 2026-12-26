using System;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Heliopause
{
    public static class PlaytestBuilder
    {
        public static void Build()
        {
            var path=Environment.GetEnvironmentVariable("PLAYTEST_APP");
            if(string.IsNullOrEmpty(path)) throw new InvalidOperationException("Use Tools/Tests/verify.py player");
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=new[]{"Assets/Scenes/Heliopause.unity"}, locationPathName=path,
                target=BuildTarget.StandaloneOSX, options=BuildOptions.None
            });
            if(report.summary.result!=BuildResult.Succeeded) throw new InvalidOperationException("Playtest build failed");
            Debug.Log("PASS built player");
            Debug.Log("PASS completed");
        }
    }
}

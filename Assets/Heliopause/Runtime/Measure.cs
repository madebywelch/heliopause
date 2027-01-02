using System;
using UnityEngine;

namespace Heliopause
{
    // Draws the view behind the menu with each preset, as fast as the machine
    // can, and keeps the best one that leaves room. Capped, a graphics chip
    // slows its clock down and its times would prove nothing.
    internal sealed class Measure
    {
        const int Settle=24, Frames=48;
        // Clouds overhead cost up to 1.7 times a clear sky. Someone who measures
        // under a blue one still wants to fly through a storm.
        internal const float ClearSpare=1.7f, StormSpare=1.1f;

        readonly Expedition game;
        readonly float[] cost=new float[FlightSettings.Presets.Length];
        readonly float[] times=new float[Frames];
        FlightSettings trial, chosen;
        int preset, frame;
        const float Rest=1.5f;
        float waited;
        (int width,int height,RefreshRate rate) display;
        internal bool Running => trial!=null;
        internal float Progress => Running ? (cost.Length-1-preset+frame/(float)(Settle+Frames))/cost.Length : 1;

        internal Measure(Expedition game) => this.game=game;

        // The menu stands in front of a finished world and nothing else moves.
        bool Ready => game.Paused && !game.AtTitle && !game.Pack.Open && !game.Lost && Application.isFocused || PictureOptions.Forced;

        internal void Tick()
        {
            var settings=game.Settings;
            if((Running ? settings!=trial : !settings.Unmeasured) || !Ready)
            {
                Cancel();
                return;
            }

            // Keep every preset on the same display settings. Restore normal
            // pacing while dragging and wait a full rest after the last change.
            var current=(Screen.width,Screen.height,Screen.currentResolution.refreshRateRatio);
            if(!Running && waited==0) display=current;
            if(!display.Equals(current))
            {
                Cancel();
                return;
            }
            if(Running) Step();
            else if((waited+=Time.unscaledDeltaTime)>Rest) Start(settings);
        }

        void Start(FlightSettings settings)
        {
            chosen=settings;
            waited=0;
            trial=FlightSettings.Parse(settings.Write());
            PictureOptions.Racing=true;
            Array.Fill(cost,float.NaN);
            preset=cost.Length-1;
            Try();
        }

        void Try()
        {
            frame=0;
            trial.Take(FlightSettings.Presets[preset]);
            // Full size, or the answer would depend on what is late right now.
            if(trial.size==0) trial.size=1;
            trial.Revision++;
            game.Settings=trial;
        }

        void Step()
        {
            if(frame>=Settle) times[frame-Settle]=Time.unscaledDeltaTime*1000;
            if(++frame<Settle+Frames) return;
            cost[preset]=Typical(times);
            float budget=Budget(chosen.frames), spare=Mathf.Lerp(ClearSpare,StormSpare,game.weather.LocalAir.Coverage);
            if(preset>0 && cost[preset]*spare>budget) { preset--; Try(); return; }
            // When Low hardly helps, the picture is not what holds this Mac
            // back. Taking it away would cost beauty and win nothing.
            if(preset==0 && Busy(cost)) preset=FlightSettings.Standard;
            chosen.level=FlightSettings.Presets[preset].Name;
            chosen.measured=Explain(preset,cost,chosen.frames);
            chosen.Choose(FlightSettings.Automatic);
            Debug.Log(FormattableString.Invariant($"Automatic picture chose {chosen.level}. Low to Ultra took {cost[0]:F1}, {cost[1]:F1}, {cost[2]:F1}, {cost[3]:F1} ms, room {spare:F2}, limit {budget:F1} ms on {SystemInfo.graphicsDeviceName} at {Screen.width} x {Screen.height}"));
            Stop(true);
            chosen.Save();
        }

        internal void Cancel()
        {
            waited=0;
            if(Running) Stop(game.Settings==trial);
        }

        void Stop(bool restore)
        {
            trial=null;
            PictureOptions.Racing=false;
            if(!restore) return;
            chosen.Revision++;
            game.Settings=chosen;
        }

        internal static bool Busy(float[] cost) => cost[0]>.85f*cost[FlightSettings.Standard];

        internal static float Budget(int frames) => 1000f/(frames>0?frames:60);

        // Building a shader stops the picture for a moment. Leave out the
        // slowest tenth, so that one stall does not cost a whole level.
        internal static float Typical(float[] times)
        {
            var sorted=(float[])times.Clone();
            Array.Sort(sorted);
            int count=Mathf.Max(1,sorted.Length*9/10);
            float sum=0;
            for(int i=0;i<count;i++) sum+=sorted[i];
            return sum/count;
        }

        internal static string Explain(int preset,float[] cost,int frames)
        {
            string name=FlightSettings.Presets[preset].Name;
            float budget=Budget(frames);
            int rate=frames>0?frames:60;
            if(preset==FlightSettings.Standard && !float.IsNaN(cost[0]))
                return $"Low took {cost[0]:0.0} ms and High {cost[preset]:0.0}, so something else keeps this {FlightSettings.Machine} busy. High stays. Try again later.";
            string took=$"{name} took {cost[preset]:0.0} ms here. {rate} pictures a second allow {budget:0.0}.";
            return preset==cost.Length-1 ? took+" There is room for the best." :
                preset==0 && cost[0]>budget ? took+" The picture size will help out." :
                float.IsNaN(cost[preset+1]) ? took : took+$" {FlightSettings.Presets[preset+1].Name} took {cost[preset+1]:0.0}, too close for a storm.";
        }
    }
}

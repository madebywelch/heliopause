using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The Turnstone's hole from outside while she drills, by day and by night, with film
    // and sound. HELIOPAUSE_SHIP=Turnstone HELIOPAUSE_LOOK_VIEWS=well-outside, well-cost for the time of a frame
    public static partial class LookViews
    {
        static void WellReaches(float clock)
        {
            for(int i=0;i<900 && game.Well.Clock<clock && game.Well.Phase==Pump.Sinking;i++) game.Drill.Power(game,.25f);
            if(game.Well.Phase!=Pump.Sinking) throw new InvalidOperationException($"The well stopped in {game.Well.Phase} at {game.Well.Depth} m");
        }

        static IEnumerator WellPictures(string name)
        {
            yield return Photograph("well-"+name+"-near",new(8,.33f,.9f),new(.6f,.28f,2.6f),44);
            yield return Photograph("well-"+name+"-heap",new(5.4f,.35f,.3f),new(1.3f,-.95f,2.4f),44);
            yield return Photograph("well-"+name+"-ship",new(14.6f,.53f,14.2f),new(.6f,2.6f,.4f),48);
        }

        static IEnumerator WellFilm(string name)
        {
            var rig=game.gameObject.AddComponent<WellTripod>();
            yield return Frames(20);
            int k=0;
            yield return Minute(name,10,_=>Save($"well-{name}-{k++:D4}"));
            UnityEngine.Object.Destroy(rig);
        }

        [DefaultExecutionOrder(30000)]
        sealed class WellTripod : MonoBehaviour
        {
            void LateUpdate()
            {
                var eye=GetComponent<Expedition>().eyes;
                var from=new Vector3(8,.33f,.9f);
                eye.transform.SetPositionAndRotation(from,Quaternion.LookRotation(new Vector3(.6f,.28f,2.6f)-from));
                eye.fieldOfView=44;
            }
        }

        static IEnumerator WellStarts()
        {
            game.Settings=new FlightSettings { music=0, hud=false };
            game.GetComponent<Instruments>().enabled=false;
            Helmet(false);
            SitMinute(Expedition.Station.Helm);
            yield return Frames(40);
            if(!game.WellAction(WellOrder.Start)) throw new InvalidOperationException("No well was started");
            Debug.Log($"LOOK well bed {game.Well.Bed.Depth} m");
            SitMinute(Expedition.Station.Walking);
            Place(new(8,0,.9f),280);
            WellReaches(WellState.Raise+1);
            yield return Frames(30);
        }

        [LookView("well-cost")]
        static IEnumerator WellBill(Vector3 spot,Vector3 light)
        {
            yield return WellStarts();
            WellReaches(WellState.Raise+1.6f*WellState.Feed);
            yield return Frames(150);
            yield return WellCost();
        }

        [LookView("well-outside")]
        static IEnumerator WellOutside(Vector3 spot,Vector3 light)
        {
            yield return WellStarts();
            yield return WellFilm("day");
            yield return WellPictures("day");
            Debug.Log(FormattableString.Invariant($"LOOK well day ends at {game.Well.Depth:F1} m"));
            for(double t=0;t<SolarSystem.Period;t+=SolarSystem.Period/2000)
                if(SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,game.Local.Position.y,BinarySystem.Time+t).Direction.y is <-.12f and >-.3f)
                {
                    BinarySystem.Reset(BinarySystem.Time+t);
                    break;
                }
            yield return Frames(60);
            yield return WellFilm("night");
            yield return WellPictures("night");
            Debug.Log(FormattableString.Invariant($"LOOK well night ends at {game.Well.Depth:F1} m, {game.Well.Phase}"));
        }

        // The same frame with and without what lies round the hole, in turns, so other work on
        // the machine falls on both alike.
        static IEnumerator WellCost()
        {
            object Get(object of,string field) => of.GetType().GetField(field,Instance).GetValue(of);
            var spoil=Get(Get(game.Model.Works,"wellMotion"),"spoil");
            void Set(string field,object value) => spoil.GetType().GetField(field,Instance).SetValue(spoil,value);
            var gpu=new[]{ new List<double>(),new List<double>() };
            var cpu=new[]{ new List<double>(),new List<double>() };
            var timing=new FrameTiming[1];
            game.enabled=false;
            game.eyes.transform.SetPositionAndRotation(new(8,.33f,.9f),Quaternion.LookRotation(new Vector3(-7.4f,-.05f,1.7f)));
            game.eyes.fieldOfView=44;
            for(int round=0;round<20;round++)
            {
                int on=round%2;
                Set("surveyed",on==1);
                Set("retry",on==1 ? 0f : 1e9f);
                if(Get(spoil,"cloud") is ParticleSystem cloud) cloud.gameObject.SetActive(on==1);
                yield return Frames(8);
                for(int i=0;i<30;i++)
                {
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(FrameTimingManager.GetLatestTimings(1,timing)==0 || timing[0].gpuFrameTime<=0) continue;
                    gpu[on].Add(timing[0].gpuFrameTime);
                    cpu[on].Add(timing[0].cpuMainThreadFrameTime);
                }
            }
            Set("surveyed",true);
            Set("retry",0f);
            game.enabled=true;
            double Middle(List<double> list) { list.Sort(); return list.Count>0 ? list[list.Count/2] : 0; }
            Debug.Log(FormattableString.Invariant($"LOOK well cost gpu {Middle(gpu[0]):F2} ms without and {Middle(gpu[1]):F2} with, main thread {Middle(cpu[0]):F2} and {Middle(cpu[1]):F2}, {gpu[0].Count} and {gpu[1].Count} frames"));
        }
    }
}

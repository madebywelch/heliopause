using System;
using System.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Heliopause
{
    // Copied only into the isolated steps.py timing player.
    sealed partial class PerfRoute
    {
        internal static bool Framed, Refill;
        internal static int Fills;
        static Vector3 offset;
        static Quaternion gaze;

        // Same local sun at every latitude. Transform it back to the planet
        // frame too, so the sky and the shade on the ranges still agree.
        internal static SolarLight StepsLight(double lat,double lon)
        {
            var d=math.normalize(new double3(.6,.7,-.4));
            double x=d.x*Math.Cos(lat)+d.y*Math.Sin(lat);
            double p=d.y*Math.Cos(lat)-d.x*Math.Sin(lat);
            return new SolarLight(new double3(x,p*Math.Cos(lon)-d.z*Math.Sin(lon),
                p*Math.Sin(lon)+d.z*Math.Cos(lon)),SolarSystem.Distance,1,lat,lon);
        }

        internal static void FrameSteps(Expedition flight)
        {
            if(!Framed) return;
            var inverse=Quaternion.Inverse(flight.Rotation);
            flight.eyes.transform.SetPositionAndRotation(inverse*offset,inverse*gaze);
            flight.eyes.fieldOfView=55;
        }

        IEnumerator Steps()
        {
            var at=LandingSite.Current;
            int revision=LandingSite.Varied ? 4 : 2;
            if(!at.Valid || at.World!=0 || game.Hull!=ShipType.Swift || ReliefMap.Revision!=revision)
                throw new InvalidOperationException("Expected Swift on Vesper terrain "+revision);
            game.Settings.size=1;
            game.Settings.Revision++;
            Framed=true;
            var asset=(UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            foreach(int bearing in new[]{0,90,180,270})
            {
                Leg("warm "+bearing);
                var ray=Quaternion.Euler(0,bearing,0)*Vector3.forward*22;
                double e=at.East+ray.x,n=at.North+ray.z;
                float ground=OceanWorld.Height(e,n);
                if(ground<=0) throw new InvalidOperationException("Underwater viewpoint at "+bearing);
                offset=new Vector3((float)(e-game.Latitude*OceanWorld.Radius),
                    ground+1.7f-game.Local.Position.y,(float)(n-game.SurfaceAngle*OceanWorld.Radius));
                gaze=Quaternion.Euler(-8,bearing,0);
                var feet=Quaternion.Inverse(game.Rotation)*(offset-Vector3.up*1.7f);
                Stand(Ground(feet)+Vector3.up*.05f,bearing);
                yield return For(4);
                if(!game.Outside || !Application.isFocused ||
                    Vector3.Distance(game.Sun.Direction,StepsLight(0,0).Direction)>.001f ||
                    !game.weather.TerrainReady || game.Settings.preset!="Low" || asset.renderScale!=1 ||
                    QualitySettings.vSyncCount!=0 || Application.targetFrameRate>0)
                    throw new InvalidOperationException("Unmatched Low conditions");
                Debug.Log($"PERF steps revision {revision} Swift {at.East},{at.North} bearing {bearing} sun {game.Sun.Direction} scale {asset.renderScale}");
                Leg("view "+bearing);
                for(int i=0;i<300;i++) yield return null;
            }
            // A still view cannot price streaming. Repeat one finest strip
            // without moving the camera. Keep it out of the frame budget.
            Leg("strip warm");
            Refill=true;
            yield return For(1);
            Fills=0;
            Leg("strip");
            for(int i=0;i<300;i++) yield return null;
            Refill=false;
            if(Fills!=300) throw new InvalidOperationException("Unexpected relief dispatch count "+Fills);
            Leg("sampling");
            double sum=0;
            var watch=System.Diagnostics.Stopwatch.StartNew();
            for(int z=-64;z<64;z++)
            for(int x=-64;x<64;x++)
                sum+=ReliefMap.Sample(at.East+x*4,at.North+z*4,4).height;
            watch.Stop();
            Debug.Log($"PERF steps CPU 16384 relief samples {watch.Elapsed.TotalMilliseconds:F3} ms checksum {sum:F2}");
            yield return For(.5f);
        }
    }
}

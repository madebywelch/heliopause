using System;
using System.Collections;
using System.IO;
using FilePath=System.IO.Path;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        Vector3? checkStride;

        static bool StartCheckRequested()
        {
            if(Application.isEditor || Environment.GetEnvironmentVariable("HELIOPAUSE_START_CHECK")!="1" ||
                !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HELIOPAUSE_SHIP"))) return false;
            string root=Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT");
            if(string.IsNullOrWhiteSpace(root) || !FilePath.IsPathRooted(root) || !Directory.Exists(root)) return false;
            string Folder(string path) => FilePath.GetFullPath(path).TrimEnd(FilePath.DirectorySeparatorChar,FilePath.AltDirectorySeparatorChar);
            if(string.Equals(Folder(root),Folder(Application.persistentDataPath),StringComparison.OrdinalIgnoreCase)) return false;
            // Unity opens the farm's player log before the scene starts.
            foreach(string entry in Directory.EnumerateFileSystemEntries(root))
            {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                if(Journey.OwnsLease(entry)) continue;
#endif
                if(FilePath.GetFileName(entry)!="log.txt" || !File.Exists(entry)) return false;
            }
            return !Journey.HasFlight && Journey.SaveError==null;
        }

        IEnumerator CheckSwiftJourney()
        {
            // Wine captures the menu before signalling beside the empty save folder.
            string ready=Application.platform==RuntimePlatform.WindowsPlayer
                ? Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT")
                    .TrimEnd(FilePath.DirectorySeparatorChar,FilePath.AltDirectorySeparatorChar)+".ready"
                : null;
            while(AtTitle && !Boarding && (!Pictured || view.MenuAlpha<1 || ready!=null && !File.Exists(ready)))
                yield return null;
            if(!AtTitle || Boarding || Hull!=ShipType.Swift || view.Ship!=Hull || !StartCheckRequested()) yield break;
            RequestJourney();
            if(way?.Flight!=Departure.Settle) yield break;
            while(Boarding) yield return null;
            if(AtTitle || !Poor || Creative || Hull!=ShipType.Swift || siteSeed!=LandingSite.First ||
                Journey.SavedShip!=Hull || Outside) yield break;

            // Arrive pauses a background player even when the Studio keeps rendering.
            if(Paused) SetPaused(false);
            if(Seat is Station.Helm or Station.Window) SetStation(Station.Walking);
            while(ChangingSeat) yield return null;
            if(Seat!=Station.Walking) yield break;

            try
            {
                checkStride=Vector3.zero;
                // From the helm, cross the inner door before turning in the porch.
                if(transform.position.z>1)
                {
                    if(!Bay.Door.Open) Bay.Door.Toggle();
                    while(Bay.Door.Progress<1) yield return null;
                    yield return WalkToPorch(Vector3.zero);
                }
                if(transform.position.z < -1.13f)
                {
                    if(!Bay.CargoDoor.Open) Bay.CargoDoor.Toggle();
                    while(Bay.CargoDoor.Progress<1) yield return null;
                    yield return WalkToPorch(Vector3.zero);
                }
                yield return WalkToPorch(Hull.Side.Landing);
                checkStride=Vector3.zero;
                yaw=90;
                while(!steps.CanOpen) yield return null;
                if(!open) ToggleHatch();
                if(!open && Forewarned) ToggleHatch();
                while(slide<1) yield return null;
                checkStride=Vector3.forward;
                float beyond=steps.RampTip.x+.5f;
                while(transform.position.x<beyond)
                {
                    yaw=90;
                    yield return null;
                }
                checkStride=Vector3.zero;
                while(!Feet.Grounded) yield return null;
                if(Outside && Seat==Station.Walking && Poor && !AtTitle && !Boarding && !Lost)
                {
                    Debug.Log("Swift journey outside");
                    if(Application.platform==RuntimePlatform.OSXPlayer &&
                        Environment.GetEnvironmentVariable("HELIOPAUSE_DAYLIGHT")=="1")
                        yield return CheckDaylight(Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT"));
                }
            }
            finally { checkStride=null; }
        }

        IEnumerator CheckDaylight(string root)
        {
            double start=Time.realtimeSinceStartupAsDouble;
            double epoch=BinarySystem.Time;
            float air=weather.Airflow.Seconds;
            var origin=OceanWorld.Point(Latitude,SurfaceAngle);
            var camera=eyes.transform;
            camera.GetPositionAndRotation(out var position,out var rotation);
            float fov=eyes.fieldOfView;
            var level=Quaternion.Inverse(Rotation);
            try
            {
                // The first landing is sunlit at departure. Hold both clocks while
                // the cloud maps refill and the renderer gathers each new view.
                SetPaused(true);
                BinarySystem.Reset();
                weather.Airflow.Seek(40800,Altitude,origin);
                eyes.fieldOfView=60;
                foreach(int bearing in new[]{90,-90})
                {
                    camera.SetPositionAndRotation(position+level*Vector3.up*20,
                        level*Quaternion.Euler(-25,bearing,0));
                    int settle=bearing==90 ? CloudAtlas.Turnover+16 : 16;
                    for(int i=0;i<settle;i++)
                    {
                        yield return null;
                        weather.Simulate(this,1e-6f);
                        Snapshots.HideText(true);
                    }
                    yield return new WaitForEndOfFrame();
                    string name=bearing==90 ? "sky-east.png" : "sky-west.png";
                    SaveDaylight(FilePath.Combine(root,name));
                    Debug.Log($"Daylight {name} after {Time.realtimeSinceStartupAsDouble-start:F2}s, sun {SolarSystem.Observe(this).Direction.y:F3}, weather {weather.Airflow.Seconds:F3}");
                }
            }
            finally
            {
                Snapshots.HideText(false);
                camera.SetPositionAndRotation(position,rotation);
                eyes.fieldOfView=fov;
                BinarySystem.Reset(epoch);
                weather.Airflow.Seek(air,Altitude,origin);
                SetPaused(false);
            }
        }

        static void SaveDaylight(string path)
        {
            const int width=480,height=270;
            var previous=RenderTexture.active;
            var frame=ScreenCapture.CaptureScreenshotAsTexture();
            var small=RenderTexture.GetTemporary(width,height,0,RenderTextureFormat.ARGB32);
            var image=new Texture2D(width,height,TextureFormat.RGB24,false);
            try
            {
                Graphics.Blit(frame,small);
                RenderTexture.active=small;
                image.ReadPixels(new Rect(0,0,width,height),0,0,false);
                File.WriteAllBytes(path,image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(small);
                Destroy(image);
                Destroy(frame);
            }
        }

        IEnumerator WalkToPorch(Vector3 target)
        {
            while(true)
            {
                var delta=target-transform.position;
                delta.y=0;
                if(delta.sqrMagnitude<.04f) yield break;
                yaw=Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg;
                // At 3 fps a full deck stride can skip the entire 40 cm target.
                checkStride=Application.platform==RuntimePlatform.WindowsPlayer
                    ? Vector3.forward*Mathf.Clamp01(delta.magnitude*1.5f)
                    : Vector3.forward;
                yield return null;
            }
        }
    }
}

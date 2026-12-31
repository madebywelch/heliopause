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
                if(FilePath.GetFileName(entry)!="log.txt" || !File.Exists(entry)) return false;
            return !Journey.HasFlight;
        }

        IEnumerator CheckSwiftJourney()
        {
            while(AtTitle && !Boarding && (!Pictured || view.MenuAlpha<1)) yield return null;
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
                    Debug.Log("Swift journey outside");
            }
            finally { checkStride=null; }
        }

        IEnumerator WalkToPorch(Vector3 target)
        {
            while(true)
            {
                var delta=target-transform.position;
                delta.y=0;
                if(delta.sqrMagnitude<.04f) yield break;
                yaw=Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg;
                checkStride=Vector3.forward;
                yield return null;
            }
        }
    }
}

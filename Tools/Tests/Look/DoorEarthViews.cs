using System;
using System.Collections;
using System.IO;
using Unity.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("earth-door")]
        static IEnumerator EarthDoor(Vector3 spot,Vector3 light) => EarthDoorViews(false);

        [LookView("earth-door-whole")]
        static IEnumerator EarthDoorWhole(Vector3 spot,Vector3 light) => EarthDoorViews(true);

        static IEnumerator EarthDoorViews(bool full)
        {
            if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Swift required");
            yield return Home();
            Helmet(false);
            SitMinute(Expedition.Station.Helm);
            if(!CrashChecks.Find("soil",0,out double east,out double north)) throw new InvalidOperationException("No soil");
            OceanWorld.TryLand(east,north,out float ground,out _);
            var poses=new (string name,Quaternion pose)[] {
                ("upright",Quaternion.identity),("nose",Quaternion.Euler(90,0,0)),("tail",Quaternion.Euler(-90,0,0)),
                ("left",Quaternion.Euler(0,0,90)),("right",Quaternion.Euler(0,0,-90)),("roof",Quaternion.Euler(0,0,180)) };
            float prior=Time.captureDeltaTime,volume=AudioListener.volume;
            Time.captureDeltaTime=1f/30;
            foreach(var (name,pose) in poses)
            {
                string label="earth-"+name+(full ? "-whole" : "-half");
                Call(game,"RequestHatch",false);
                game.StopTurn(pose);
                void Place(float height)
                {
                    game.Local.Park(LandingSite.Recover(new Mooring { World=0,East=east,North=north,Deck=height,Pose=pose,Buried=true }));
                    game.Local.Restore(pose);
                }

                float top=ground-(pose*Vector3.up).y, bottom=top-5.5f;
                if(full) Place(bottom);
                else
                {
                    // Bisect by submerged hull volume, which varies with attitude and terrain.
                    for(int i=0;i<12;i++)
                    {
                        float height=(bottom+top)*.5f;
                        Place(height);
                        float buried=game.Local.Buried;
                        if(Mathf.Abs(buried-.5f)<.005f) break;
                        if(buried>.5f) bottom=height;
                        else top=height;
                    }
                }
                game.enabled=true;
                yield return Frames(75);
                game.enabled=false;
                Helmet(false);
                var up=Quaternion.Inverse(pose)*Vector3.up;
                var eye=new Vector3(-.58f,1.12f,-.34f)+up*.39f;
                var target=new Vector3(1.62f,1.08f,0)-up*.23f;
                if(Mathf.Abs(up.x)>.9f)
                {
                    eye=new Vector3(-.57f,1.65f,-.69f);
                    target=new Vector3(1.75f,1.1f,0);
                    if(full && up.x>0) { eye=new(.86f,1.72f,-.65f); target=new(-1.23f,1,0); }
                }
                bool record=name=="roof" && full;
                using var film=record ? File.Create(Path.Combine(Folder,"roof.mjpeg.txt")) : null;
                using var sound=record ? new BinaryWriter(File.Create(Path.Combine(Folder,"roof.pcm.txt"))) : null;
                if(record)
                {
                    if(!AudioRenderer.Start()) throw new InvalidOperationException("No audio");
                    AudioListener.volume=game.Settings.volume;
                    Debug.Log($"LOOK roof audio {AudioSettings.outputSampleRate} Hz");
                }
                try
                {
                    bool saved=false;
                    for(int frame=-30;frame<(record ? 105 : 67);frame++)
                    {
                        if(frame==15) Call(game,"RequestHatch",true);
                        Call(game,"Simulate",null,1f/30,false);
                        game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,up));
                        game.eyes.fieldOfView=67;
                        yield return Frames(1);
                        if(!saved && (full ? frame==(name=="right" ? 28 : 65) : frame>=15 && game.HatchAperture>=.75f))
                        {
                            var heap=GameObject.Find("Loose earth");
                            Debug.Log($"LOOK {label} buried {game.Local.Buried:P0} up {Quaternion.Inverse(game.Rotation)*Vector3.up:F2} hatch {game.HatchAperture} heap {heap?.transform.position}");
                            Save(label);
                            saved=true;
                            if(!full) break;
                        }
                        if(!record) continue;
                        int n=AudioRenderer.GetSampleCountForCaptureFrame();
                        using var buffer=new NativeArray<float>(2*n,Allocator.Temp);
                        if(n==0 || !AudioRenderer.Render(buffer)) throw new InvalidOperationException("Missing audio");
                        if(frame<0) continue;
                        foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                        film.Write(Jpeg());
                    }
                    if(!saved) throw new InvalidOperationException($"Hatch failed to open for {label}");
                }
                finally
                {
                    if(record) AudioRenderer.Stop();
                    AudioListener.volume=volume;
                    game.enabled=true;
                }
            }
            Time.captureDeltaTime=prior;
        }
    }
}

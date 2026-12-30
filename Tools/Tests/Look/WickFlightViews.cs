using System;
using System.Collections;
using System.IO;
using Unity.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        static IEnumerator WickFilm(FloraField field,Knotbloom.Flower centre,bool probe)
        {
            static void Check(bool ok,string what)
            {
                if(!ok) throw new InvalidOperationException("Wickwing "+what);
            }
            var patch=new Knotbloom.Patch();
            var guest=new Knotbloom.Patch();
            var indices=new int[WickFlight.Slots];
            Check(WickFlight.Pairs(patch,indices)==0,"bare soil");
            Check(!WickFlight.Calm(.25f,.249f,12,9) && !WickFlight.Calm(.25f,.249f,3,1) &&
                !WickFlight.Calm(-.01f,-.011f,12,1) && !WickFlight.Calm(.25f,.251f,12,1) &&
                WickFlight.Calm(.25f,.249f,12,1),"wind, cold, night, dawn and dusk");

            int x=(int)Math.Floor(centre.east/8),z=(int)Math.Floor(centre.north/8);
            field.Flowers(x,z,BinarySystem.Time,patch);
            int count=WickFlight.Pairs(patch,indices);
            Check(count>0,"no neighbours");
            int pair=0;
            float best=float.MaxValue;
            for(int i=0;i<count;i++)
            {
                var f=patch.Flowers[indices[i]];
                var g=patch.Flowers[indices[i]+1];
                float score=WickFlight.Root(f,centre.east,centre.north,centre.height).magnitude+
                    WickFlight.Root(g,f.east,f.north,f.height).magnitude;
                if(score<best) (best,pair)=(score,i);
            }
            int index=indices[pair];
            double start=WickFlight.Start(patch,pair,count);
            if(start<BinarySystem.Time) start+=Knotbloom.Patch.Seconds;
            BinarySystem.Advance(start-BinarySystem.Time);
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            float height=game.Local.Position.y;
            var a=patch.Flowers[index];
            var b=patch.Flowers[index+1];
            var root=WickFlight.Root(a,east,north,height);
            var home=root+a.rotation*new Vector3(.032f,Knotbloom.Soil*a.scale+.044f,0);
            var first=WickFlight.Head(a,root);
            var second=WickFlight.Head(b,WickFlight.Root(b,east,north,height));
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            var air=game.weather.Airflow;
            double lat=(x+.5)*FloraField.GrassSide/OceanWorld.Radius,lon=(z+.5)*FloraField.GrassSide/OceanWorld.Radius;
            float Wind(int dt) => air.Forecast(lat,lon,dt).Wind.magnitude;
            int wait=0;
            while(wait<86400 && (Wind(wait)>6 || Wind(wait+6)>6 || Wind(wait+12)>6)) wait+=15;
            Check(wait<86400,"no calm interval");
            air.Seek(air.Seconds+wait,height,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
            var wind=air.Forecast(lat,lon).Wind;
            var inv=Quaternion.Inverse(game.Rotation);
            var up=inv*Vector3.up;
            var ahead=Vector3.Cross(inv*(second-first),up).normalized;
            if(Vector3.Dot(ahead,inv*game.Sun.Direction)>0) ahead=-ahead;
            WickwingModels.Pose Replay(Knotbloom.Patch bed,double t,bool calm,out int sugar)
            {
                field.Flowers(x,z,start+t,bed);
                return WickFlight.Trip(bed,index,start+t,start,home,first,second,wind,calm,out sugar);
            }
            double end=WickFlight.ReserveRound(start+Knotbloom.Patch.Seconds);
            Check(end>=start+WickFlight.Last && Replay(patch,end-start,true,out int reserve).fold==1 &&
                reserve==100,"night reserve");
            var idle=Replay(patch,6,false,out _);
            Check(idle.fold==1 && idle.at==home,"shelter");
            uint dust=0;
            while(patch.Visit(index,start+5,ref dust)) {}
            Check(WickFlight.Trip(patch,index,start+6,start,home,first,second,wind,true,out _).fold==1,"empty");
            var flying=Replay(patch,6,true,out _);
            var front=flying.turn*Vector3.forward*.3f;
            Check(flying.stroke>0 && flying.pollen==1 && WickFlight.Dodge(flying,flying.at+front)!=Vector3.zero &&
                WickFlight.Dodge(flying,flying.at-front)==Vector3.zero,"sight");
            var host=Replay(patch,9,true,out _);
            Check(host.Equals(Replay(guest,9,true,out _)) && patch.Flowers[index+1].seed &&
                guest.Flowers[index+1].seed && patch.NectarMg==50*(patch.Flowers.Count-2),"late guest and pollen");
            Check(Replay(patch,12,true,out int stored).fold==1 && stored==100,"return");
            Debug.Log($"LOOK Wickwing checks passed, patch {x},{z}, pair {pair}/{count}, wind {wind}, audio {AudioSettings.outputSampleRate} Hz");

            if(probe)
            {
                BinarySystem.Advance(6);
                game.eyes.transform.position=inv*first+up;
                game.weather.Simulate(game,6);
                game.Fauna.Tick(0);
                Debug.Log($"LOOK meadow live flights {game.Fauna.WickEyes.Count}, wait {wait}, position {first}");
                Check(game.Fauna.WickEyes.Count>0,"no live flights");
                yield break;
            }
            using var film=File.Create(Path.Combine(Folder,"wick-flight.txt"));
            using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"wick-audio.txt")));
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            float prior=Time.captureDeltaTime,volume=AudioListener.volume;
            Time.captureDeltaTime=1f/30;
            bool recording=AudioRenderer.Start();
            AudioListener.volume=game.Settings.volume;
            try
            {
                for(int frame=-75;frame<300;frame++)
                {
                    double time=1+Math.Max(0,frame)/30d;
                    var p=Replay(patch,time,true,out _);
                    p.at=inv*p.at;
                    p.turn=inv*p.turn;
                    game.eyes.nearClipPlane=.012f;
                    game.eyes.fieldOfView=35;
                    var target=p.at-up*.009f;
                    var eye=target-ahead*.19f+up*.065f;
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,up));
                    double step=start+time-BinarySystem.Time;
                    BinarySystem.Advance(step);
                    if(step>0) game.weather.Simulate(game,(float)step);
                    game.Fauna.Tick(0);
                    if(frame==150) Check(game.Fauna.WickEyes.Exists(w=>Vector3.Distance(w.at,p.at)<.01f),"live flight");
                    yield return Frames(1);
                    if(recording)
                    {
                        int n=AudioRenderer.GetSampleCountForCaptureFrame();
                        using var buffer=new NativeArray<float>(2*n,Allocator.Temp);
                        if(n>0 && AudioRenderer.Render(buffer) && frame>=0)
                            foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                    }
                    if(frame<0) continue;
                    if(frame==78) Save("wick-flight");
                    Grab(image);
                    var jpg=image.EncodeToJPG(92);
                    film.Write(jpg,0,jpg.Length);
                }
            }
            finally
            {
                if(recording) AudioRenderer.Stop();
                AudioListener.volume=volume;
                Time.captureDeltaTime=prior;
                UnityEngine.Object.Destroy(image);
            }
        }
    }
}

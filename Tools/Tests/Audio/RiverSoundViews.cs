using System;
using System.Collections;
using System.IO;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // First four moving rivers and first two whitewater drops in a seeded
        // scatter, with enough dry ground to approach on foot.
        [LookView("river-sound")]
        static IEnumerator RiverSound(Vector3 spot,Vector3 light)
        {
            deadline+=1200;
            CaveQuiet();
            game.SelectTerrain(4);
            var dice=new System.Random(497);
            var sites=new System.Collections.Generic.List<(int x,int z,int j,int bank)>();
            int rivers=0,falls=0;
            float peak=0;
            for(int batch=0;batch<150 && (rivers<4 || falls<2);batch++)
            {
                using var points=new NativeArray<double2>(32768,Allocator.TempJob);
                using var ground=new NativeArray<Relief.Terrain>(points.Length,Allocator.TempJob);
                var scatter=points;
                for(int i=0;i<points.Length;i++) scatter[i]=new double2(dice.Next(-100000,100000)*4,dice.Next(-100000,100000)*4);
                double offset=ReliefMap.Turn*OceanWorld.Radius;
                ReliefMap.Sample(points,ground,4);
                for(int i=0;i<points.Length;i++)
                {
                    var t=ground[i];
                    if(t.standing<1 || t.height>t.standing-.3f) continue;
                    int x=(int)points[i].x,z=(int)Math.Round(points[i].y-offset);
                    float Stage(int dx,int dz)
                    {
                        float h=OceanWorld.RiverTriangle(x+dx,z+dz).y;
                        return h>0?h:t.standing;
                    }
                    float grade=new Vector2(Stage(4,0)-Stage(-4,0),Stage(0,4)-Stage(0,-4)).magnitude/8;
                    peak=Mathf.Max(grade,peak);
                    bool fall=grade>.16f;
                    if(fall ? falls>=2 : rivers>=4 || grade<.01f || grade>.1f) continue;
                    for(int j=0;j<8;j++)
                    {
                        double a=j*Math.PI/4;
                        Vector2 At(int d)=>OceanWorld.RiverTriangle(x+d*Math.Cos(a),z+d*Math.Sin(a));
                        int bank=1;
                        while(bank<=32 && At(bank).x<At(bank).y-.13f) bank++;
                        if(bank>32) continue;
                        bool dry=true;
                        for(int d=bank+1;d<=bank+100;d+=2)
                            if(At(d).x<At(d).y-.13f || d<=bank+20 && Math.Abs(At(d).x-At(d-1).x)>.55f) { dry=false; break; }
                        if(!dry) continue;
                        Debug.Log($"LOOK sample {x} {z} {j} {bank} grade {grade} level {t.standing}");
                        sites.Add((x,z,j,bank));
                        if(fall) falls++; else rivers++;
                        break;
                    }
                }
                if(batch%10==0) Debug.Log($"LOOK batch {batch} peak {peak}");
            }
            bool movie=true;
            foreach(var (x,z,j,bank) in sites)
            {
                double a=j*Math.PI/4;
                double East(float d)=>x+(bank+d)*Math.Cos(a);
                double North(float d)=>z+(bank+d)*Math.Sin(a);
                float Bed(float d)=>OceanWorld.RiverTriangle(East(d),North(d)).x;
                var origin=OceanWorld.RiverTriangle(x,z);
                double lat=East(55)/OceanWorld.Radius,lon=North(55)/OceanWorld.Radius;
                game.Local.ManualEntry(lat,lon,Bed(55)-LandingGear.Feet[0].y,Vector3.zero);
                game.StopTurn(Quaternion.identity);
                double best=0;
                float score=-10;
                for(int i=0;i<1200;i++)
                {
                    double t=i*SolarSystem.Period/600;
                    var sun=SolarSystem.Surface(0,lat,lon,0,t).Direction;
                    float value=sun.y+.45f*(sun.x*(float)Math.Cos(a)+sun.z*(float)Math.Sin(a));
                    if(value>score) (score,best)=(value,t);
                }
                BinarySystem.Reset(best);
                game.weather.DebugPanel.Set(game,WeatherPreset.Live);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                yield return CaveWait(90);
                var islands=game.weather.Islands;
                foreach(int d in new[]{2,20,100})
                {
                    islands.ListenRiver(East(d),North(d),Bed(d)+1.62f,out var run,out var fall);
                    Debug.Log($"LOOK bank {x} {z} at {d}m rapids {run.gain:F5} plunge {fall.gain:F5} ranges {run.range:F1} {fall.range:F1}");
                }
                if(!movie) continue;
                movie=false;
                var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
                var image=new Texture2D(960,540,TextureFormat.RGB24,false);
                using var film=File.Create(Path.Combine(Folder,"walk.mjpg"));
                using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"walk.pcm")));
                using var trace=new StreamWriter(Path.Combine(Folder,"walk.txt"));
                trace.WriteLine(AudioSettings.outputSampleRate);
                float master=AudioListener.volume;
                if(!AudioRenderer.Start()) throw new InvalidOperationException("No audio renderer");
                AudioListener.volume=game.Settings.volume;
                try
                {
                    for(int f=-75;f<240;f++)
                    {
                        float d=Mathf.Lerp(18,1.2f,f/224f);
                        float bob=.035f*Mathf.Cos(f*Mathf.PI/6);
                        var eye=Place(East(d),North(d),Bed(d)+1.62f+bob);
                        var target=Place(East(-10),North(-10),origin.y);
                        game.transform.position=eye-up*1.62f;
                        game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,up));
                        game.eyes.fieldOfView=68;
                        CaveTick();
                        if(f>=0 && f<224 && f%12==0 && Physics.Raycast(eye,-up,out var hit,3,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                            game.Feet.boots.Play(hit,f%24==0,.43f);
                        yield return Frames(1);
                        int count=AudioRenderer.GetSampleCountForCaptureFrame();
                        using(var buffer=new NativeArray<float>(2*count,Allocator.Temp))
                        {
                            if(count==0 || !AudioRenderer.Render(buffer)) throw new InvalidOperationException("Missing audio");
                            if(f>=0) foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                        }
                        if(f<0) continue;
                        var place=game.weather.Surroundings;
                        trace.WriteLine($"{f} {d:F1} {place.Level(Soundscape.Layer.Rapids):F4} {place.Level(Soundscape.Layer.Plunge):F4}");
                        Grab(image);
                        var jpg=image.EncodeToJPG(85);
                        film.Write(jpg,0,jpg.Length);
                    }
                }
                finally
                {
                    AudioRenderer.Stop();
                    AudioListener.volume=master;
                    UnityEngine.Object.Destroy(image);
                }
            }
            game.enabled=true;
        }
    }
}

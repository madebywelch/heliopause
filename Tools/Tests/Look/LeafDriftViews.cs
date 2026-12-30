using System;
using System.Collections;
using System.IO;
using Unity.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("leaf-shells")]
        static IEnumerator LeafShells(Vector3 spot,Vector3 light) => LeafDrift(spot,light);

        // The same opening as cave-willow. Follow one exposed ridge from
        // the last few steps to the alarm. MJPEG at 30 fps plus stereo PCM16.
        [LookView("leaf-drift")]
        static IEnumerator LeafDrift(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            CaveQuiet();
            game.Settings.music=0;
            LandingSite.Find(1);
            var tube=LavaTubes.Of(0,-32284,32732).tube;
            yield return CaveArrive(tube,false);
            game.Pack.Stow();
            foreach(var part in game.GetComponentsInChildren<Renderer>()) part.enabled=false;
            var flora=game.weather.GetComponent<FloraField>();
            Unity.Mathematics.double3 bed;
            float radius;
            int frames=0;
            while(!flora.WillowDrift(tube.x+tube.hole.x,tube.z+tube.hole.z,out bed,out radius))
            {
                if(++frames>=120) throw new InvalidOperationException("Missing wet willow leaves after 120 frames");
                CaveTick();
                yield return Frames(1);
            }
            var centre=Place(bed.x,bed.z,(float)bed.y);
            var inv=Quaternion.Inverse(game.Rotation);
            var up=inv*Vector3.up;
            game.transform.position=centre+inv*Vector3.left*2;
            game.eyes.transform.SetPositionAndRotation(centre+up,Quaternion.LookRotation(-up,inv*Vector3.forward));
            yield return CaveWait(100);
            game.Fauna.Tick(1f/30);
            var group=game.Fauna.leafturners;
            if(group==null || group.Count<5 || group.Count>20) throw new InvalidOperationException($"Leafturner count {group?.Count}");
            // The top of the talus is high but often buried. Frame the
            // closest clear midrib to the middle of the drift instead.
            bool sift=Wanted("leaf-shells");
            float score=float.NegativeInfinity;
            int best=-1;
            var sun=inv*SolarSystem.Observe(game).Direction;
            for(int i=0;i<group.Count;i++)
            {
                if(sift && i%3!=0) continue;
                var candidate=group.sites[i];
                var p=centre+inv*candidate.at;
                var ray=inv*candidate.turn*new Vector3(.09f,.105f,.04f);
                if(Physics.Linecast(p+up*.005f,p+ray,~0,QueryTriggerInteraction.Ignore)) continue;
                if(!Physics.Raycast(p+up*1.1f,-up,out var hit,2,~0,QueryTriggerInteraction.Ignore)) continue;
                float gap=hit.distance-1.1f;
                float rank=Mathf.Min(gap,.07f)-candidate.at.magnitude*.08f;
                if(gap<0) rank-=2;
                if(!Physics.Raycast(p+up*.005f,sun,30,~0,QueryTriggerInteraction.Ignore)) rank+=.5f;
                if(i%3==0) rank+=.03f;
                if(rank>score) (score,best)=(rank,i);
            }
            if(best<0) throw new InvalidOperationException("No clear sightline into the drift");
            var site=group.sites[best];
            var turn=inv*site.turn;
            var here=centre+inv*site.at;
            if(group.Step(site.at,0,false) || !group.Step(site.at,1,false) ||
                !group.Beam(site.at+site.turn*Vector3.forward,site.turn*Vector3.back) ||
                group.Beam(site.at+Vector3.up*3,Vector3.down))
                throw new InvalidOperationException("Step or lamp range");
            double start=LifeClock.Now;
            start+=Leafturners.Period-(start+site.offset)%Leafturners.Period;
            BinarySystem.Reset(start-2);
            game.eyes.nearClipPlane=.008f;
            if(sift)
            {
                var mark=here+turn*new Vector3(.005f,.003f,-.004f);
                var from=mark+turn*new Vector3(.09f,.105f,.04f);
                game.eyes.transform.SetPositionAndRotation(from,Quaternion.LookRotation(mark-from,turn*Vector3.up));
                game.eyes.fieldOfView=18;
                for(int i=0;i<45;i++)
                {
                    CaveTick();
                    game.Fauna.Tick(1f/30);
                    yield return Frames(1);
                }
                Save("leaf-shells");
                if(!Physics.Raycast(here+up,-up,out var hit,2,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                    !(bool)Call(game,"AimShells",hit)) throw new InvalidOperationException($"No sift prompt on {hit.collider}");
                int count=game.Pack.Store.Holds(Inventory.Tool.LeafturnerShell);
                Call(game,"SiftShells");
                game.Tools.Touch.End();
                double now=LifeClock.Now;
                if(game.Pack.Store.Holds(Inventory.Tool.LeafturnerShell)!=count+1 ||
                    !LifeLedger.Load(LifeLedger.Save()) || LifeLedger.Sift(group.drift,now) ||
                    !LifeLedger.HasShells(group.drift,now+LifeClock.RoundSeconds+.01))
                    throw new InvalidOperationException("Shell pickup, reload or renewal");
                for(int i=0;i<3;i++) { game.Fauna.Tick(0); yield return Frames(1); }
                Save("leaf-sifted");
                game.enabled=true;
                yield break;
            }
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using var film=File.Create(Path.Combine(Folder,"drift-film.txt"));
            using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,"drift-audio.txt")));
            using var trace=new StreamWriter(Path.Combine(Folder,"drift.txt"));
            var voices=game.weather.GetComponentsInChildren<AudioSource>();
            trace.WriteLine($"bed {bed} radius {radius} count {group.Count} site {best} {site.at} rate {AudioSettings.outputSampleRate}");
            float volume=AudioListener.volume,owed=0;
            bool paused=AudioListener.pause;
            if(!AudioRenderer.Start()) throw new InvalidOperationException("Missing audio renderer");
            AudioListener.pause=false;
            AudioListener.volume=game.Settings.volume;
            var watch=new System.Diagnostics.Stopwatch();
            try
            {
                for(int i=-90;i<300;i++)
                {
                    float t=i/30f;
                    float zoom=Mathf.SmoothStep(0,1,(t-1)/4)*Mathf.SmoothStep(1,0,(t-7)/2);
                    var mark=here+turn*new Vector3(0,.003f,Mathf.Lerp(-.006f,.006f,zoom));
                    var from=mark+turn*new Vector3(.09f,.105f-.025f*zoom,.04f);
                    game.transform.position=here+inv*Vector3.left*Mathf.Lerp(1.9f,.58f,Mathf.Clamp01((t-7.7f)*1.6f));
                    game.eyes.transform.SetPositionAndRotation(from,Quaternion.LookRotation(mark-from,turn*Vector3.up));
                    game.eyes.fieldOfView=Mathf.Lerp(23,11,zoom);
                    CaveTick(i%30==0);
                    if(i>=0) watch.Start();
                    game.Fauna.Tick(1f/30);
                    watch.Stop();
                    foreach(var v in voices)
                        if(v && v.name=="Leafturner" && v.isPlaying && v.time==0)
                            trace.WriteLine($"{t:F2} {v.clip.name} gain {v.volume:F3}");
                    yield return Frames(1);
                    owed+=AudioSettings.outputSampleRate/30f;
                    int n=(int)owed/1024*1024;
                    owed-=n;
                    using(var buffer=new NativeArray<float>(2*n,Allocator.Temp))
                    {
                        if(n>0 && !AudioRenderer.Render(buffer)) throw new InvalidOperationException("Missing sound");
                        if(i>=0) foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                    }
                    if(i<0) continue;
                    if(i%30==0)
                    {
                        var room=game.eyes.GetComponent<AudioReverbFilter>();
                        trace.WriteLine($"{t:F1} cave {game.weather.Surroundings.Cave:F2} return {(room && room.enabled?room.decayTime:0):F2} lamp {game.Cutter.Lit}");
                    }
                    Grab(image);
                    var jpg=image.EncodeToJPG(92);
                    film.Write(jpg,0,jpg.Length);
                }
                trace.WriteLine($"Whole fauna tick {watch.Elapsed.TotalMilliseconds/300:F3} ms mean in editor");
            }
            finally
            {
                AudioRenderer.Stop();
                AudioListener.pause=paused;
                AudioListener.volume=volume;
                UnityEngine.Object.Destroy(image);
                game.enabled=true;
            }
        }
    }
}

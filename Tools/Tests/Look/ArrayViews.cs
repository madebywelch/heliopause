#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Unity.Collections;
using UnityEngine;
using Kind=Heliopause.HullFinish.Kind;
using Part=Heliopause.HomeParts.Part;
using Random=System.Random;

namespace Heliopause
{
    // The large solar array on Rime beside a home, a small panel and a person.
    // home-array draws it folded, on its way and at work, and writes poses.txt for
    // Tools/Tests/Home/array_check.py. home-array-cost times it against an empty place.
    public static partial class HomeViews
    {
        // Drawn by its own code each frame, as a home does it.
        sealed class ArrayStage : MonoBehaviour
        {
            internal readonly List<(Part,Matrix4x4)> Parts=new();
            internal Matrix4x4 Frame;
            internal bool Shown=true;
            void LateUpdate() { if(Shown) HomeArray.Draw(Frame,game.eyes.transform.position,Parts,default,new Vector4(0,0,0,1)); }
        }

        static float Rises(HomeSite site,float x,float z)
        {
            site.Plan(new Vector3(x,0,z),out double e,out double n);
            return game.Home.Ground(OceanWorld.World,e,n,out float y)?y-site.Anchor.Level:0;
        }

        static IEnumerator LargeArray()
        {
            Clear();
            OceanWorld.World=3;
            LandingSite ship=default;
            double epoch=0;
            var random=new Random(5);
            var watch=System.Diagnostics.Stopwatch.StartNew();
            bool found=false;
            while(!found && watch.Elapsed.TotalSeconds<40)
            {
                double e=(random.NextDouble()-.5)*.9*OceanWorld.Radius, n=(random.NextDouble()-.5)*2*Math.PI*OceanWorld.Radius;
                float h=OceanWorld.IntactHeight(e,n);
                float Off(double x,double z) => Mathf.Abs(OceanWorld.IntactHeight(e+x,n+z)-h);
                if(h is <8 or >400 || Off(20,0)+Off(0,20)+Off(-20,0)+Off(0,-20)>2.4f) continue;
                bool port=false;
                for(int q=0;q<90 && !port;q++)
                {
                    float far=40+q%10*6, b=q*2.4f;
                    double x=Math.Round((e+far*Math.Sin(b))/4)*4, z=Math.Round((n+far*Math.Cos(b))/4)*4;
                    port=LandingSite.Survey(3,(int)x,(int)z,OceanWorld.Height(x,z),out ship,out _) && ship.Valid;
                }
                for(int i=0;i<1600 && port && !found;i++)
                {
                    epoch=i*SolarSystem.Period/1600;
                    var light=SolarSystem.Surface(3,e/OceanWorld.RadiusOf(3),n/OceanWorld.RadiusOf(3),h,epoch);
                    found=light.Direction.y is >=.38f and <=.52f && light.Visibility>.98f && SnowReading.Temperature(3,e,n,h,0,epoch) is >-65 and <-12;
                }
            }
            Require(found,"open ground on Rime");
            game.enabled=false;
            BinarySystem.Reset(epoch);
            game.Local.Park(ship);
            game.StopTurn(ship.Pose);
            game.Wear(Outfit.Cold);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            game.enabled=true;
            place(new Vector3(18,0,4),0);
            yield return frames(150);

            var star=game.Sun.Direction;
            float yaw=Mathf.Round(Mathf.Atan2(star.x,star.z)*Mathf.Rad2Deg/15)*15;
            HomeSite site=null;
            var anchor=Find(2,1,1.6f,heading:Mathf.Repeat(yaw+180,360),from:24,to:60);
            Room(ref site,anchor,0,1,0,0,new Dictionary<ushort,HomeKind>{ [K(0,0,0,2)]=HomeKind.Window, [K(1,0,0,2)]=HomeKind.Door });
            foreach(float x in new[]{0f,3}) Fit(site,HomeKind.Lamp,new Vector3(x,2.75f,0),0,HomeMount.Ceiling);
            Fit(site,HomeKind.Battery,new Vector3(0,0,1.1f),180,HomeMount.Floor);
            Fill(site,9);
            yield return Settle(60);
            var sun=Quaternion.Euler(0,-site.Anchor.Heading,0)*star;
            var ahead=new Vector3(sun.x,0,sun.z).normalized;
            var right=Vector3.Cross(ahead,Vector3.up);
            Vector3 foot=default;
            float best=99;
            for(int i=0;i<160;i++)
            {
                float r=10+i%8*1.6f, a=(i/8-10)*6;
                var p=new Vector3(1.5f,0,0)+Quaternion.Euler(0,a,0)*ahead*r;
                site.Plan(p,out double e,out double n);
                if(OceanWorld.OverlapsRock(e,n,3)) continue;
                float low=99, high=-99;
                for(int k=0;k<17;k++) { float w=k==0?0:k%2==0?6.5f:2.6f, f=Rises(site,p.x+w*Mathf.Sin(k),p.z+w*Mathf.Cos(k)); low=Mathf.Min(low,f); high=Mathf.Max(high,f); }
                if(high-low+r*.02f<best) (best,foot)=(high-low+r*.02f,p);
            }
            Require(best<90,"ground for the array");
            // It stands as it was set down, a little off the sun. The head makes up for it.
            var level=Quaternion.LookRotation(ahead)*Quaternion.Euler(0,-24,0);
            foot.y=-99;
            for(int x=-1;x<=1;x++) for(int z=-1;z<=1;z++) { var c=foot+level*new Vector3(x*.9f,0,z*.58f); foot.y=Mathf.Max(foot.y,Rises(site,c.x,c.z)); }
            Vector4 ground=default;
            for(int i=0;i<4;i++) { var f=HomeArray.Foot(i); var c=foot+level*new Vector3(f.x,0,f.y); ground[i]=Rises(site,c.x,c.z)-foot.y; }
            Require(Stand(site,HomeKind.Solar,foot+ahead*3.2f-right*7.6f,0,out ushort one,2.5f),"one panel beside it");
            var panel=site.Fittings[one].Position;
            game.Home.Locate(site,out var origin,out var facing);
            float tilt=Mathf.Asin(Mathf.Clamp(sun.y,-1,1))*Mathf.Rad2Deg;
            var stage=game.gameObject.AddComponent<ArrayStage>();
            stage.Frame=Matrix4x4.TRS(origin+facing*foot,facing*level,Vector3.one);
            var person=panel-right*1.7f+ahead*.5f;
            void Pilot(Vector3 at,Vector3 to)
            {
                Stand(World(site,new Vector3(at.x,Rises(site,at.x,at.z)+.05f,at.z)));
                var way=World(site,to)-World(site,at);
                face(Mathf.Atan2(way.x,way.z)*Mathf.Rad2Deg,0);
            }
            var middle=Vector3.Lerp(foot,panel,.42f);
            var eye=middle+Quaternion.Euler(0,-20,0)*ahead*17.5f;
            Debug.Log(FormattableString.Invariant($"LOOK home-array relief {best:F2} feet {ground:F3} tilt {tilt:F0}"));

            if(only=="home-array-yard")
            {
                stage.Shown=false;
                Stand(Ground(site,eye)+Vector3.up*.05f);
                yield return Aim(World(site,foot+Vector3.up*3.8f));
                yield return Settle(35);
                // Stand places without a pack, so the ledger charges the full recipe in stock.
                bool creative=Ledger.Creative;
                Ledger.Creative=false;
                Ledger.Provision(0,50000);
                int Stock() => Ledger.Stock(0)+site.Stock;
                int before=Stock(), standing=site.StandingKg;
                Require(Stand(site,HomeKind.SolarArray,foot,level.eulerAngles.y,out ushort id,7),"array on one cable");
                var array=site.Fittings[id];
                Require(site.Power.Makers.Contains(id),$"array {id} on the power bus");
                int cost=HomeCost.Of(array).Kg;
                Require(before-Stock()==cost && site.StandingKg-standing==cost,
                    $"array costs {cost} kg, spent {before-Stock()} kg, added {site.StandingKg-standing} kg");
                yield return ArrayFilm();
                Pilot(person,person+ahead*3+right*4);
                yield return Settle(30);
                yield return shot(only,Ground(site,eye)+Vector3.up*1.55f,World(site,Vector3.Lerp(array.Position,panel,.35f)+Vector3.up*4),47);
                ArrayDays(array);
                Require(Ledger.Commit(new HomeEdit { Action=HomeAction.SetState, Site=site.Id, Revision=site.Revision, Fitting=id },Free,out _)==HomeRefusal.None,"fold");
                var bytes=new byte[HomeCode.FittingBytes];
                HomeCode.Write(bytes,site.Fittings[id]);
                Require(HomeCode.Read(bytes,out var folded) && folded.Folded && folded.Position==array.Position &&
                    HomeSources.Solar(game.Home.Of(site).Sky,folded,out _)==0,"folded save and crew record");
                Require(Ledger.Commit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id, Revision=site.Revision, Fitting=id, Found=array.Kind },Free,out _)==HomeRefusal.None &&
                    before==Stock() && standing==site.StandingKg,"array returned by weight");
                Ledger.Creative=creative;
                yield break;
            }
            Sweeps(ground);
            if(only=="home-array-cost")
            {
                HomeArray.Pose(1,24,tilt,ground,stage.Parts);
                yield return Settle(60);
                yield return ArrayCost(site,stage,foot,ahead);
                yield break;
            }
            foreach(var (name,open) in new[]{("folded",0f),("legs",.44f),("half",.81f),("open",1f)})
            {
                HomeArray.Pose(open,24,tilt,ground,stage.Parts);
                bool shut=open==0;
                if(shut) Pilot(foot+Quaternion.Euler(0,-38,0)*ahead*2.9f,foot);
                else Pilot(person,open<1?foot:person+ahead*3+right*4);
                yield return Settle(shut?90:30);
                var from=shut?foot+Quaternion.Euler(0,-14,0)*ahead*6.6f:eye;
                yield return shot("home-array-"+name,World(site,new Vector3(from.x,Rises(site,from.x,from.z)+1.55f,from.z)),World(site,shut?foot+Vector3.up*1.35f:middle+Vector3.up*4),shut?44:47);
            }
            var back=foot-Quaternion.Euler(0,34,0)*ahead*5.6f;
            yield return shot("home-array-back",World(site,new Vector3(back.x,Rises(site,back.x,back.z)+1.55f,back.z)),World(site,foot+Vector3.up*3.1f),66);
        }

        // Same three middle sites and two-minute dawn crossings as hp-b9547.
        static void ArrayDays(HomeFitting array)
        {
            foreach(var (world,i) in new[]{(0,3),(2,31),(3,6)})
            {
                double r=OceanWorld.RadiusOf(world);
                double e=Math.Asin(i*.61803398875%1*1.9-.95)*r,n=i*.41421356237%1*6.283185307*r;
                var at=new HomeSpot(world,e,n,Mathf.Max(0,OceanWorld.IntactHeight(world,e,n,0)));
                double one=0,twenty=0;
                int dawns=0;
                bool day=false;
                for(int t=0;t<3*SolarSystem.DayOf(world);t+=120)
                {
                    var sky=new HomeSky(at,t,t);
                    bool up=sky.Star.Direction.y>0;
                    if(t>0 && !day && up && ++dawns==2) break;
                    day=up;
                    if(dawns==0) continue;
                    one+=HomeSources.Sun(sky,0,out _)/30d;
                    twenty+=HomeSources.Solar(sky,array,out _)/30d;
                }
                Require(dawns==2 && one>0 && Math.Abs(twenty/one-20)<.4,$"array world {world} site {i} panel {one:F3} array {twenty:F3} kWh");
            }
        }

        static IEnumerator ArrayFilm(string name="array",int count=168,Action<int> stepFrame=null,int quality=90)
        {
            float step=Time.captureDeltaTime, volume=AudioListener.volume;
            Time.captureDeltaTime=1f/24;
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using var movie=File.Create(Path.Combine(folder,name+".mjpeg"));
            using var sound=new BinaryWriter(File.Create(Path.Combine(folder,name+".pcm")));
            bool recording=AudioRenderer.Start();
            AudioListener.volume=game.Settings.volume;
            float peak=0;
            try
            {
                for(int i=0;i<count;i++)
                {
                    stepFrame?.Invoke(i);
                    yield return frames(1);
                    if(recording)
                    {
                        int n=AudioRenderer.GetSampleCountForCaptureFrame();
                        using var buffer=new NativeArray<float>(2*n,Allocator.Temp);
                        if(n>0 && AudioRenderer.Render(buffer)) foreach(float sample in buffer)
                        {
                            peak=Mathf.Max(peak,Mathf.Abs(sample));
                            sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                        }
                    }
                    var prior=RenderTexture.active;
                    var copy=RenderTexture.GetTemporary(image.width,image.height,0,RenderTextureFormat.ARGB32);
                    if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(screen(),copy,new Vector2(1,-1),Vector2.up);
                    else Graphics.Blit(screen(),copy);
                    RenderTexture.active=copy;
                    image.ReadPixels(new Rect(0,0,image.width,image.height),0,0);
                    RenderTexture.active=prior;
                    RenderTexture.ReleaseTemporary(copy);
                    movie.Write(image.EncodeToJPG(quality));
                }
                Debug.Log($"LOOK array {name} {AudioSettings.outputSampleRate} Hz peak {peak}");
            }
            finally
            {
                if(recording) AudioRenderer.Stop();
                Time.captureDeltaTime=step;
                AudioListener.volume=volume;
                UnityEngine.Object.Destroy(image);
            }
        }

        // The whole way in 160 steps, then on uneven ground towards every side of the sky.
        static void Sweeps(Vector4 ground)
        {
            var list=new List<(Part part,Matrix4x4 pose)>();
            var text=new System.Text.StringBuilder();
            int step=0;
            void Write(float open,float yaw,float elevation,Vector4 feet)
            {
                HomeArray.Pose(open,yaw,elevation,feet,list);
                foreach(var (part,m) in list)
                {
                    text.Append(step).Append(',').Append(part-Part.ArrayBase);
                    for(int r=0;r<3;r++) for(int c=0;c<4;c++) text.Append(',').Append(m[r,c].ToString("F6",System.Globalization.CultureInfo.InvariantCulture));
                    text.Append('\n');
                }
                step++;
            }
            for(int i=0;i<=160;i++) Write(i/160f,0,40,ground);
            foreach(float yaw in new[]{33f,55,90,145}) foreach(float elevation in new[]{10f,30,60,90}) Write(1,yaw,elevation,new Vector4(-.3f,0,-.15f,-.3f));
            System.IO.File.WriteAllText(System.IO.Path.Combine(folder,"poses.txt"),text.ToString());
        }

        static IEnumerator ArrayCost(HomeSite site,ArrayStage stage,Vector3 foot,Vector3 ahead)
        {
            game.enabled=false;
            var timing=new FrameTiming[1];
            foreach(float far in new[]{16f,45,110})
            {
                var from=World(site,foot+ahead*far+Vector3.up*(1.6f+far*.05f));
                game.eyes.transform.SetPositionAndRotation(from,Quaternion.LookRotation(World(site,foot+Vector3.up*3.5f)-from));
                game.eyes.fieldOfView=60;
                float distance=(World(site,foot+Vector3.up*HomeArray.Hub)-from).magnitude-HomeArray.Sweep*.5f;
                int level=distance<13?0:distance<46?1:2;
                long lit=stage.Parts.Sum(p => (long)HomeParts.Of(p.Item1,level).GetIndexCount(0)/3), dark=stage.Parts.Sum(p => (long)HomeParts.Shade(p.Item1).GetIndexCount(0)/3);
                yield return frames(30);
                // Turns of 16 frames in one run, so another job on the machine meets both alike.
                var pairs=new List<double>();
                var chip=new[]{new List<double>(),new List<double>()};
                for(int i=0;i<1920;i++)
                {
                    int side=i/16%2;
                    stage.Shown=side==1;
                    FrameTimingManager.CaptureFrameTimings();
                    yield return frames(1);
                    if(i%16>5 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) chip[side].Add(timing[0].gpuFrameTime);
                    if(i%32!=31) continue;
                    if(chip[0].Count>3 && chip[1].Count>3) pairs.Add(chip[1].OrderBy(t => t).ElementAt(chip[1].Count/2)-chip[0].OrderBy(t => t).ElementAt(chip[0].Count/2));
                    chip[0].Clear();
                    chip[1].Clear();
                }
                pairs.Sort();
                var watch=System.Diagnostics.Stopwatch.StartNew();
                for(int i=0;i<200;i++) HomeArray.Draw(stage.Frame,from,stage.Parts,default,new Vector4(0,0,0,1));
                double cpu=watch.Elapsed.TotalMilliseconds/200;
                Debug.Log(FormattableString.Invariant($"LOOK home-array-cost at {far} m level {level}: {lit} triangles lit, {(distance<130?dark:0)} in shadow, GPU {(pairs.Count>0?pairs[pairs.Count/2]:-1):F3} ms median of {pairs.Count} pairs (middle half {(pairs.Count>0?pairs[pairs.Count/4]:-1):F3} to {(pairs.Count>0?pairs[pairs.Count*3/4]:-1):F3}), main thread {cpu:F3} ms, {Screen.width}x{Screen.height}"));
                yield return frames(3);
            }
            game.enabled=true;
        }
    }
}
#endif

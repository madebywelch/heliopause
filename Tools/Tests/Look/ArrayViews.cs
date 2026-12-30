#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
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

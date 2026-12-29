using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // The shadows of the clouds on a planet that is left behind. Shot 0016 of
    // the owner, build 0042: they moved in steps, about one a second.
    // shade flies the whole list, shade-20-fast-day one flight of it, and
    // shade-tops looks down on the ice of storms.
    public static partial class LookViews
    {
        const double ClimbLatitude=-.004839620024427717, ClimbAngle=.04198252781270236, ClimbEpoch=135.97944130003452;
        const float ClimbWeather=57767.98046875f;
        const double StormLatitude=-.5068;
        static double StormAngle => -.4920+34400/OceanWorld.Radius;
        const int ShadeFrames=300, Lead=240; // a new hour takes three pages to arrive

        struct Ascent
        {
            public string name;
            public float height, along, climb, sun; // metres, metres a second, sine of the height of the sun
            public float rate;                      // seconds of weather and sun in each of the flight
            public bool storm;                      // away from the great storm of StormLatitude instead
        }

        static readonly Ascent[] Ascents=Climbs().ToArray();

        static IEnumerable<Ascent> Climbs()
        {
            foreach(float km in new[]{0f,5,20,60})
            foreach(bool fast in new[]{false,true})
            foreach(bool low in new[]{false,true})
                yield return new Ascent { name=FormattableString.Invariant($"{km}-{(fast?"fast":"slow")}-{(low?"low":"day")}"),
                    height=Mathf.Max(30,km*1000), along=fast ? 648 : 60, climb=fast ? 492 : 20, sun=low ? .12f : .75f, rate=1 };
            // Shot 0016 itself, a cruise faster than sound, and the clock run ahead.
            yield return new Ascent { name="owner", height=22546, along=652, climb=492, rate=1 };
            // Where the volume of the light doubles in width.
            yield return new Ascent { name="wider", height=2300, along=648, climb=492, sun=.4f, rate=1 };
            yield return new Ascent { name="widest", height=65000, along=648, climb=492, sun=.4f, rate=1 };
            yield return new Ascent { name="cruise", height=9000, along=3000, sun=.4f, rate=1 };
            // Great storms stood about the eye or not by the page, 38 km off this one.
            yield return new Ascent { name="storm", height=16000, along=1800, sun=.4f, rate=1, storm=true };
            yield return new Ascent { name="rush", height=5000, along=60, sun=.4f, rate=30 };
            yield return new Ascent { name="rush-fast", height=20000, along=648, climb=492, sun=.12f, rate=30 };
        }

        // The hour at which the sun stands so high over the climb.
        static double SunAt(float height,double latitude,double angle)
        {
            if(height<=0) return ClimbEpoch;
            double best=ClimbEpoch;
            float error=9;
            for(int i=0;i<20000;i++)
            {
                double epoch=SolarSystem.Period*i/20000;
                var star=SolarSystem.Surface(OceanWorld.World,latitude,angle,0,epoch);
                float off=Mathf.Abs(star.Direction.y-height);
                if(star.Visibility>.99f && off<error) { error=off; best=epoch; }
            }
            return best;
        }

        // The ice of storms from high above the first landing.
        static IEnumerator Tops()
        {
            const double latitude=-.0004406, angle=-.0341966, epoch=644.047;
            foreach(int height in new[]{26330,48000,94900})
            {
                Station(OceanWorld.World,OceanWorld.Point(latitude,angle)/(float)OceanWorld.Radius+Vector3.up,height);
                for(int i=0;i<Lead;i++) { Clock(0,height,epoch,25275.05f); yield return Frames(1); }
                while(ShaderUtil.anythingCompiling) yield return Frames(1);
                game.eyes.transform.SetPositionAndRotation(Vector3.down*36,new Quaternion(.4560637f,.1387591f,-.0722334f,.8760903f));
                for(int i=0;i<70;i++) { Clock(0,height,epoch,25275.05f); yield return Frames(1); }
                Save($"shade-tops-{height}");
            }
        }

        static IEnumerator Shades()
        {
            deadline+=1800;
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            game.enabled=false;
            Time.captureDeltaTime=1f/60;
            game.eyes.fieldOfView=64;
            var clouds=typeof(Weather).GetField("clouds",Instance).GetValue(game.weather);
            var atlas=clouds.GetType().GetField("atlas",Instance).GetValue(clouds);
            var step=atlas.GetType().GetField("step",Instance);
            var probe=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Heliopause/Editor/ShadeProbe.compute");
            if(Wanted("shade-tops")) yield return Tops();
            const int Rings=32, Rays=16, Count=Rings*Rays, Shown=24;
            using var places=new ComputeBuffer(Count,16);
            using var found=new ComputeBuffer(Count,16);
            using var beams=new ComputeBuffer(64,8);
            // The test sky of the other views clears off first.
            for(int i=0;i<600;i++) { Clock(0,20,ClimbEpoch,ClimbWeather); yield return Frames(1); }
            foreach(var way in Ascents)
            {
                if(Only!="shade" && !Wanted("shade-"+way.name)) continue;
                double latitude=way.storm ? StormLatitude : ClimbLatitude, angle=way.storm ? StormAngle : ClimbAngle;
                double epoch=SunAt(way.sun,latitude,angle);
                float course=way.storm ? 0 : .107f;
                var spots=new Vector4[Count];
                var middle=Along(latitude,angle,course,way.along*2.5f);
                for(int i=0;i<Count;i++)
                {
                    // From a third of a kilometre to the horizon of the higher flights.
                    float reach=300*Mathf.Pow(700,(i/Rays)/(Rings-1f));
                    var at=Along(middle.latitude,middle.angle,2*Mathf.PI*(i%Rays+.5f*(i/Rays%2))/Rays,reach);
                    spots[i]=OceanWorld.Point(at.latitude,at.angle);
                    spots[i].w=Mathf.Sqrt(reach*reach+way.height*way.height);
                }
                places.SetData(spots);
                void Pose(float t)
                {
                    var at=Along(latitude,angle,course,way.along*t);
                    float height=Mathf.Max(20,way.height+way.climb*t);
                    game.Local.ManualEntry(at.latitude,at.angle,height,Vector3.zero);
                    game.StopTurn(Quaternion.identity);
                    Clock(t*way.rate,height,epoch,ClimbWeather);
                    // Clear of the hull, looking back at the ground.
                    float down=Mathf.Lerp(12,38,way.height/60000);
                    game.eyes.transform.SetPositionAndRotation(Vector3.down*12,Quaternion.Euler(down,course*Mathf.Rad2Deg+180,0));
                }
                for(int i=-Lead;i<0;i++) { Pose(i/60f); yield return Frames(1); }
                while(ShaderUtil.anythingCompiling) yield return Frames(1);
                var values=new Vector4[ShadeFrames][];
                var turns=new int[ShadeFrames];
                var pairs=new Vector2[64];
                float apart=0, popped=0;
                var storms=Array.Empty<Vector4>();
                for(int i=0;i<ShadeFrames;i++)
                {
                    Pose(i/60f);
                    turns[i]=(int)step.GetValue(atlas);
                    probe.SetBuffer(0,"_ProbePlaces",places);
                    probe.SetBuffer(0,"_ProbeFound",found);
                    probe.SetBuffer(0,"_ProbeBeam",beams);
                    probe.Dispatch(0,Count/64,1,1);
                    values[i]=new Vector4[Count];
                    found.GetData(values[i]);
                    beams.GetData(pairs);
                    var before=storms;
                    storms=Shader.GetGlobalVectorArray("_CloudStorm");
                    if(i>0) popped=Mathf.Max(popped,Mathf.Max(Popped(before,storms),Popped(storms,before)));
                    foreach(var pair in pairs) apart=Mathf.Max(apart,Mathf.Abs(pair.x-pair.y));
                    yield return Frames(1);
                    // Two frames on both sides of a page.
                    if(i>100 && i<180 && turns[i] is <=1 or >=37) Save($"shade-{way.name}-{i}");
                }
                Weigh(way,values,turns,Shown);
                Debug.Log(FormattableString.Invariant($"LOOK shade-{way.name} near and far ground differ by {apart:F4}"));
                Debug.Log(FormattableString.Invariant($"LOOK shade-{way.name} great storms change by {popped:F4} in one frame"));
                Expect(popped<.05f,$"shade-{way.name} a great storm comes or goes in a step");
                Expect(apart<.06f,$"shade-{way.name} the ground about the ship has other shadows than the planet");
            }
        }

        // The most that a storm of one list has lost or gained in the other.
        static float Popped(Vector4[] from,Vector4[] to)
        {
            float most=0;
            foreach(var storm in from)
                if(storm.w>0) most=Mathf.Max(most,Mathf.Abs(storm.w-to.Where(s=>((Vector3)(s-storm)).magnitude<20000).Select(s=>s.w).DefaultIfEmpty(0).Max()));
            return most;
        }

        // No place may change in a step that the eye can see, and none may waver
        // while the weather over it stays the same.
        static void Weigh(Ascent way,Vector4[][] values,int[] turns,int shown)
        {
            int count=values[0].Length;
            var table=new StringBuilder("frame,page,light most,light mean,moisture most,moisture mean,clear most,clear mean,ice most,ice mean");
            for(int k=0;k<shown;k++) table.Append(",place ").Append(k*count/shown);
            table.AppendLine();
            Vector4 worst=default, paths=default;
            float whole=0;
            for(int f=0;f<values.Length;f++)
            {
                Vector4 most=default, mean=default;
                for(int i=0;f>0 && i<count;i++)
                for(int k=0;k<4;k++)
                {
                    float change=Mathf.Abs(values[f][i][k]-values[f-1][i][k]);
                    if(!float.IsFinite(change)) Debug.LogError($"LOOK shade-{way.name} is not a number");
                    most[k]=Mathf.Max(most[k],change);
                    mean[k]+=change/count;
                }
                worst=Vector4.Max(worst,most);
                whole=Mathf.Max(whole,mean.x);
                paths+=mean*(60f/(values.Length-1));
                table.Append(FormattableString.Invariant($"{f},{turns[f]}"));
                for(int k=0;k<4;k++) table.Append(FormattableString.Invariant($",{most[k]:F5},{mean[k]:F6}"));
                for(int k=0;k<shown;k++) table.Append(FormattableString.Invariant($",{values[f][k*count/shown].x:F4}"));
                table.AppendLine();
            }
            File.WriteAllText(Path.Combine(Folder,$"shade-{way.name}.txt"),table.ToString());
            Debug.Log(FormattableString.Invariant($"LOOK shade-{way.name} in one frame light {worst.x:F4} and {whole:F5} on the whole, moisture {worst.y:F4} clear {worst.z:F4} ice {worst.w:F4}, in a second light {paths.x:F4} moisture {paths.y:F4} clear {paths.z:F4} ice {paths.w:F4}, mean light {values[^1].Average(v=>v.x):F4}"));
            // Weather that runs thirty times as fast may cross a place in fewer frames.
            // The hardware reads the volume in 256 steps a cell, up to .05 at a deep edge.
            float ease=way.rate>1 ? 4 : 1;
            Expect(worst.x<.06f*ease && whole<.001f*ease,$"shade-{way.name} a shadow moves in a step");
            // Past the speed of any climb the finest map cannot keep up with the eye.
            if(way.rate<=1 && way.along<1000) Expect(worst.y<.02f && worst.w<.015f,$"shade-{way.name} the clouds move in a step");
        }
    }
}

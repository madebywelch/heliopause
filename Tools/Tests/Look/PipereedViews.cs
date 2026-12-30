using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Heliopause
{
    // Pipereed (FloraPipereed.cs) in the creek of the view backsilver. It grows nowhere in
    // the game yet: today's Vesper has no stream mouth (hp-76p6z), so this view plants a
    // belt of 60 m along a sheltered shore. PIPEREED_ONLY picks some of the pictures.
    public static partial class LookViews
    {
        [LookView("pipereed")]
        static IEnumerator PipereedStills(Vector3 spot,Vector3 light) => PipereedBelt(0);

        [LookView("pipereed-cut")]
        static IEnumerator PipereedCut(Vector3 spot,Vector3 light) => PipereedBelt(3);

        // Back away through both changes of mesh, then stand in a wind.
        [LookView("pipereed-walk")]
        static IEnumerator PipereedWalk(Vector3 spot,Vector3 light) => PipereedBelt(1);

        // Frame time with and without the belt. Only true with HELIOPAUSE_SHARED=0.
        [LookView("pipereed-cost")]
        static IEnumerator PipereedCost(Vector3 spot,Vector3 light) => PipereedBelt(2);

        static IEnumerator PipereedBelt(int part)
        {
            deadline+=600;
            Helmet(false);
            game.enabled=false;
            Time.captureDeltaTime=1f/30;
            OceanWorld.World=0;
            double globe=OceanWorld.Radius;
            const double x=-25620.423,z=-13885.022;
            // The creek runs out to sea this way, and the belt with it. Away is from the
            // grassy bank on its right into the open water.
            var along=new Vector2(-.45f,.89f).normalized;
            var away=new Vector2(-along.y,along.x);
            BinarySystem.Reset(Hour(new Strand{East=x,North=z,Out=away},.45f,.75f,.25f));
            double sx=x-70*along.x-60*away.x,sz=z-70*along.y-60*away.y;
            game.Local.ManualEntry(sx/globe,sz/globe,Mathf.Max(0,OceanWorld.Height(sx,sz))+3,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);

            var bed=new PipereedBed(x,z);
            float dry=0;
            bool drawn=true;
            IEnumerator Run(int frames)
            {
                for(int i=0;i<frames || ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/30);
                    if(drawn)
                        bed.Draw(game.Rotation*game.eyes.transform.position,game.Rotation*game.eyes.transform.forward,Quaternion.Inverse(game.Rotation),
                            game.Latitude*globe,game.SurfaceAngle*globe,game.Local.Position.y,dry);
                    yield return Frames(1);
                }
            }
            yield return Run(200);
            HideShip(true);

            float Bed(double e,double n) => OceanWorld.TryFloor(e,n,out float y) ? y : OceanWorld.Height(e,n);
            float Water(double e,double n) => OceanWorld.Waterline(e,n)-OpenOcean.Draft;
            var random=new System.Random(41);
            float Unit() => (float)random.NextDouble();
            float least=9,most=0;
            // The belt keeps to the depth it can live in and thins out in drifts.
            for(float s=-30;s<30;s+=.62f)
                {
                float shore=-22;
                while(shore<22 && Water(x+s*along.x+shore*away.x,z+s*along.y+shore*away.y)-Bed(x+s*along.x+shore*away.x,z+s*along.y+shore*away.y)<.03f) shore+=.25f;
                for(float o=shore;o<shore+6;o+=.62f)
                {
                    float a=s+.5f*(Unit()-.5f),b=o+.5f*(Unit()-.5f),turn=360*Unit(),size=.78f+.40f*Unit(),keep=Unit();
                    int form=random.Next(Pipereed.Forms);
                    double e=x+a*along.x+b*away.x,n=z+a*along.y+b*away.y;
                    float floor=Bed(e,n),depth=Water(e,n)-floor;
                    if(depth is <.04f or >.62f || OceanWorld.OverlapsRock(e,n,.25f)) continue;
                    float drift=Mathf.PerlinNoise(a*.16f+40,b*.21f+40);
                    float edge=Mathf.InverseLerp(.62f,.42f,depth);
                    if(keep>Mathf.SmoothStep(0,1,Mathf.InverseLerp(.22f,.46f,drift))*Mathf.Lerp(.15f,.92f,edge)) continue;
                    least=Mathf.Min(least,depth); most=Mathf.Max(most,depth);
                    bed.clumps.Add(new PipereedBed.Clump(new Vector3((float)(e-x),floor,(float)(n-z)),turn,size*Mathf.Lerp(.72f,1,edge)*Mathf.Lerp(.8f,1.05f,drift),form));
                }
            }
            if(bed.clumps.Count==0) throw new InvalidOperationException("No shallow water for the reed");
            Log($"pipereed {bed.clumps.Count} clumps in 60 m, water {least:F2} to {most:F2} m");
            for(int f=0;f<Pipereed.Forms;f++)
            {
                string line=$"pipereed form {f} triangles";
                for(int d=0;d<Pipereed.Details;d++)
                {
                    var mesh=Pipereed.Build(f,d);
                    line+=$" {mesh.GetIndexCount(0)/3}";
                    UnityEngine.Object.Destroy(mesh);
                }
                Debug.Log("LOOK "+line);
            }

            // The thickest stand near the middle, and its edge towards open water.
            Vector3 heart=default;
            int crowd=-1;
            foreach(var c in bed.clumps)
            {
                if(c.At.magnitude>22) continue;
                int near=0;
                foreach(var other in bed.clumps) if((other.At-c.At).sqrMagnitude<9) near++;
                if(near>crowd) (crowd,heart)=(near,c.At);
            }
            var outward=new Vector3(away.x,0,away.y);
            var beside=new Vector3(along.x,0,along.y);
            float Extent(Vector3 way)
            {
                float reach=0;
                foreach(var c in bed.clumps)
                {
                    var d=c.At-heart; d.y=0;
                    float f=Vector3.Dot(d,way);
                    if((d-way*f).magnitude<1.2f && f<12) reach=Mathf.Max(reach,f);
                }
                return reach;
            }
            float sea=Extent(outward),land=Extent(-outward);
            Log($"pipereed heart {heart} with {crowd} neighbours, {sea:F1} m to the water, {land:F1} m to the land");
            // Metres out to sea, along the shore, and up from the water or the ground above it.
            Vector3 By(float o,float s,float up)
            {
                var p=heart+outward*o+beside*s;
                double e=x+p.x,n=z+p.z;
                return Place(e,n,Mathf.Max(Bed(e,n),Water(e,n))+up);
            }
            Vector3 Sunk(float o,float s,float up)
            {
                var p=heart+outward*o+beside*s;
                return Place(x+p.x,z+p.z,Bed(x+p.x,z+p.z)+up);
            }
            string only=Environment.GetEnvironmentVariable("PIPEREED_ONLY")??"";
            IEnumerator Take(string label,Vector3 eye,Vector3 mark,float fov,int frames=45)
            {
                if(only.Length>0 && Array.IndexOf(only.Split(','),label)<0) yield break;
                game.eyes.nearClipPlane=.03f;
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(mark-eye,Plumb));
                game.eyes.fieldOfView=fov;
                yield return Run(frames);
                Save("pipereed-"+label);
                Log($"pipereed {label}: {bed.Triangles} triangles");
            }
            if(part==3)
            {
                dry=1;
                var eye=By(sea+1.45f,-.7f,1.15f);
                var mark=By(sea-.7f,0,.28f);
                yield return Take("standing",eye,mark,58);
                bool runner=false;
                foreach(var c in bed.clumps)
                {
                    var delta=c.At-heart;
                    float side=Vector3.Dot(delta,beside),outwardDistance=Vector3.Dot(delta,outward);
                    if(outwardDistance<sea-1.65f || Mathf.Abs(side)>1.1f) bed.stand.Add(c);
                    else
                    {
                        bool shoot=!runner && Mathf.Abs(side)<.7f && outwardDistance>sea-1;
                        runner|=shoot;
                        bed.stand.Add(new PipereedBed.Clump(c.At,c.Turn,c.Scale*(shoot?.6f:1),c.Form,
                            shoot?0:Water(x+c.At.x,z+c.At.z)-c.At.y+.05f));
                    }
                }
                yield return Take("cut",eye,mark,58);
                bed.Dispose();
                Time.captureDeltaTime=0;
                yield break;
            }
            if(part==2)
            {
                Time.captureDeltaTime=0;
                foreach(var (label,eye,mark) in new[]{("bank",By(-land-4,-5,1.65f),By(0,4,.8f)),("inside",By(0,-1,1.65f),By(0,12,1)),("air",By(-34,-34,24),By(0,4,0))})
                {
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(mark-eye,Plumb));
                    game.eyes.fieldOfView=62;
                    drawn=true;
                    yield return Run(60);
                    var timing=new FrameTiming[1];
                    var chip=new[]{new List<double>(),new List<double>()};
                    var work=new List<double>();
                    // Sixty frames with the belt, sixty without, four times over.
                    for(int i=0;i<480;i++)
                    {
                        int side=i/60%2;
                        game.weather.Simulate(game,1f/60);
                        if(side==0)
                        {
                            double from=Worked;
                            bed.Draw(game.Rotation*eye,game.Rotation*game.eyes.transform.forward,Quaternion.Inverse(game.Rotation),
                                game.Latitude*globe,game.SurfaceAngle*globe,game.Local.Position.y,0);
                            work.Add(Worked-from);
                        }
                        FrameTimingManager.CaptureFrameTimings();
                        yield return Frames(1);
                        if(i%60>15 && FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) chip[side].Add(timing[0].gpuFrameTime);
                    }
                    double Part(List<double> list,double share) { list.Sort(); return list.Count==0 ? 0 : list[(int)(share*(list.Count-1))]; }
                    Log($"pipereed-cost {label}: {bed.Triangles} triangles, graphics {Part(chip[0],.5):F2} ms with, {Part(chip[1],.5):F2} without (quarters {Part(chip[0],.25):F2} {Part(chip[0],.75):F2}, {Part(chip[1],.25):F2} {Part(chip[1],.75):F2}), main thread {Part(work,.5):F3} ms");
                }
                bed.Dispose();
                yield break;
            }

            if(part==0)
                {
                yield return Take("bank",By(-land-3.2f,-4.5f,1.65f),By(.5f,3,.75f),58);
                yield return Take("water",By(sea+1.5f,-1.6f,.42f),By(-.4f,.8f,1.02f),60);
                yield return Take("close",By(sea+.9f,-.3f,.75f),By(-.3f,.4f,.80f),50);
                yield return Take("head",By(sea+1.3f,.4f,1.5f),By(-.2f,.2f,1.45f),32);
                yield return Take("under",Sunk(sea+1.1f,-1.2f,.17f),Sunk(-.3f,.5f,.16f),66);
                yield return Take("twenty",By(sea+20,0,1.6f),By(0,0,.8f),40);
                yield return Take("flight",By(-34,-34,20),By(0,6,0),60);
                yield return Take("high",By(-90,-60,60),By(0,0,0),50);
                dry=.5f;
                yield return Take("turning",By(-land-3.2f,-4.5f,1.65f),By(.5f,3,.75f),58);
                dry=1;
                yield return Take("hard",By(-land-3.2f,-4.5f,1.65f),By(.5f,3,.75f),58);
                yield return Take("hard-close",By(sea+.9f,-.3f,.75f),By(-.3f,.4f,.80f),50);
                yield return Take("hard-flight",By(-34,-34,20),By(0,6,0),60);
                bed.Dispose();
                Time.captureDeltaTime=0;
                yield break;
            }
            // Through both changes of mesh. The picture narrows, so a clump keeps its size.
            for(float d=8;d<=44;d*=1.12f)
                yield return Take(FormattableString.Invariant($"walk-{d:00.0}"),By(sea+d,0,1.6f+.03f*d),By(0,0,.8f),2*Mathf.Atan(1.7f/d)*Mathf.Rad2Deg,d==8 ? 30 : 5);
            // A second and a half apart, in a wind, to see it move.
            game.weather.DebugPanel.Set(game,WeatherPreset.Gusts);
            yield return Run(240);
            for(int i=0;i<3;i++) yield return Take($"gale-{i}",By(sea+4,-3,1.6f),By(0,1,.9f),55,45);
            bed.Dispose();
            Time.captureDeltaTime=0;
        }
    }
}

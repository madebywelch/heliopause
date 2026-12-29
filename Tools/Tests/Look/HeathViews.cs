using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // The heath of hp-aam3c with Hollowheath as the game grows it: low flight, standing and at
        // the feet, each without and with it, and a film of the flight.
        [LookView("hollowheath")]
        static IEnumerator HollowheathWild(Vector3 spot,Vector3 light) => WildHeath(0);

        // The rules of the place and Continue.
        [LookView("hollowheath-rules")]
        static IEnumerator HollowheathRules(Vector3 spot,Vector3 light) => WildHeath(1);

        // HELIOPAUSE_SHARED=0, on a machine of its own.
        [LookView("hollowheath-cost")]
        static IEnumerator HollowheathCost(Vector3 spot,Vector3 light) => WildHeath(2);

        // A lane of wheels and a line of steps through an old plant, the scanner on it, and Continue.
        [LookView("hollowheath-trodden")]
        static IEnumerator HollowheathTrodden(Vector3 spot,Vector3 light) => WildHeath(3);

        // The same plants at dawn, in the morning, at noon and on a wet dark day, and the test of the leaves.
        [LookView("hollowheath-leaves")]
        static IEnumerator HollowheathLeaves(Vector3 spot,Vector3 light) => WildHeath(4);

        static IEnumerator WildHeath(int part)
        {
            Helmet(false);
            game.enabled=false;
            Time.captureDeltaTime=1f/30;
            OceanWorld.World=0;
            double globe=OceanWorld.Radius;
            const double bx=626008.6,bz=1948329.6;
            var away=new Vector2(.8f,.6f);
            var along=new Vector2(.6f,-.8f);
            BinarySystem.Reset(Hour(new Strand{East=bx,North=bz,Out=away},.45f,.75f,-.2f));
            game.Local.ManualEntry(bx/globe,bz/globe,OceanWorld.Height(bx,bz)+3,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            IEnumerator Run(int frames)
            {
                for(int i=0;i<frames || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/30);
                    yield return Frames(1);
                }
            }
            yield return Run(420);
            HideShip(true);
            var field=game.weather.GetComponent<FloraField>();
            if(part==1)
            {
                HollowheathChecks.Sites();
                HollowheathChecks.Everywhere();
                HollowheathChecks.Cleared(field);
            }
            var plumb=Quaternion.Inverse(game.Rotation)*Vector3.up;
            Vector3 At(double x,double z,float up) => Place(x,z,OceanWorld.Height(x,z)+up);
            // A full group round a plant in its middle years stands for the close views.
            static int Full(FloraField.HeathGroup g) => g.plants.Length+(g.plants[0].Age is >40 and <76 ? 4 : 0);
            FloraField.HeathGroup best=null;
            int groups=0,plants=0;
            foreach(var g in field.heath)
            {
                if(g==null || g.plants.Length==0) continue;
                groups++;
                plants+=g.plants.Length;
                if(Math.Abs(g.east-bx)+Math.Abs(g.north-bz)<130 && (best==null || Full(g)>Full(best))) best=g;
            }
            if(best==null) throw new InvalidOperationException("No Hollowheath near the recorded heath");
            var ages=string.Join(" ",Array.ConvertAll(best.plants,p=>p.Age.ToString()));
            Log($"HOLLOWHEATH {plants} plants in {groups} groups within the ring, the shown one has ages {ages}");
            double x=best.east,z=best.north;
            var kept=new Dictionary<FloraField.HeathGroup,FloraField.Heather[]>();
            void Hide(bool hide)
            {
                foreach(var g in field.heath)
                {
                    if(g==null) continue;
                    if(hide && g.plants.Length>0) { kept[g]=g.plants; g.plants=Array.Empty<FloraField.Heather>(); }
                    else if(!hide && kept.TryGetValue(g,out var old)) g.plants=old;
                }
                if(!hide) kept.Clear();
            }
            IEnumerator Aim(Vector3 eye,Vector3 mark,float fov,int frames)
            {
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(mark-eye,plumb));
                game.eyes.fieldOfView=fov;
                yield return Run(frames);
            }
            IEnumerator Pair(string name)
            {
                Save("hollowheath-"+name+"-after");
                Hide(true);
                yield return Run(20);
                Save("hollowheath-"+name+"-before");
                Hide(false);
                yield return Run(5);
            }
            if(part==0)
            {
                yield return Aim(At(x-34*away.x,z-34*away.y,22),At(x+22*away.x,z+22*away.y,0),62,90);
                yield return Pair("flight");
                yield return Aim(At(x-7*away.x+along.x,z-7*away.y+along.y,1.75f),At(x,z,.2f),62,90);
                yield return Pair("standing");
                yield return Aim(At(x-1.6*away.x,z-1.6*away.y,1.5f),At(x+.4*away.x,z+.4*away.y,.1f),62,90);
                yield return Pair("feet");
                // Thirty metres a second, twelve metres up. Nothing may pop.
                for(int i=0;i<120;i++)
                {
                    double f=-110+i;
                    game.eyes.transform.SetPositionAndRotation(At(x+f*away.x,z+f*away.y,12),
                        Quaternion.LookRotation(At(x+(f+60)*away.x,z+(f+60)*away.y,0)-At(x+f*away.x,z+f*away.y,12),plumb));
                    yield return Run(1);
                    if(i>=50 && i<90 && i%4==0) Save($"hollowheath-pass-{i:D3}");
                }
                Time.captureDeltaTime=0;
                yield break;
            }
            if(part==4)
            {
                double Lead() => game.weather.Airflow.SeaTime-BinarySystem.Time;
                HollowheathChecks.Leaves(best,BinarySystem.Time,Lead());
                // Weather that has already stood for hours, so the leaves have followed it.
                void Sky(WeatherPreset kind) => game.weather.DebugPanel.Follow(new CrewWeather { World=0,Preset=kind,
                    Start=(float)(game.weather.Airflow.SeaTime-20000),East=bx,North=bz,Direction=Vector2.up });
                Vector3 far=At(x-7*away.x+along.x,z-7*away.y+along.y,1.75f),at=At(x,z,.2f);
                Vector3 close=At(x-1.6*away.x,z-1.6*away.y,1.5f),foot=At(x+.4*away.x,z+.4*away.y,.1f);
                foreach(var (name,share,kind) in new[]{("dawn",.012,WeatherPreset.Clear),("morning",.07,WeatherPreset.Clear),
                    ("noon",.25,WeatherPreset.Clear),("wet",.08,WeatherPreset.Rain)})
                {
                    var day=WorldClimate.DayAt(0,x/globe,z/globe,best.level,BinarySystem.Time);
                    BinarySystem.Advance(day.Sunrise+share*day.Length);
                    Sky(kind);
                    yield return Aim(far,at,62,240);
                    day=WorldClimate.DayAt(0,x/globe,z/globe,best.level,BinarySystem.Time);
                    var air=Squall.Falls(0,OceanWorld.PointOn(0,x/globe,z/globe),game.weather.Airflow.Seconds);
                    Log($"HOLLOWHEATH {name}: open {best.Leaves(BinarySystem.Time,Lead()):F2}, {day.Now:F1} C of {day.Low:F1} to {day.High:F1}, sun {day.Sun():F2}, rain {air.rain:F2}, cover {air.cover:F2}, damp {Hollowheath.Damp(day.Now,day.Low,air.rain,air.cover):F2}");
                    Save("hollowheath-leaves-"+name);
                    yield return Aim(close,foot,62,60);
                    Save("hollowheath-leaves-"+name+"-feet");
                }
                var clock=System.Diagnostics.Stopwatch.StartNew();
                for(int i=0;i<200;i++) FloraField.HeathLeaves(x,z,best.level,BinarySystem.Time+i*120,Lead());
                Log($"HOLLOWHEATH one look at the air takes {clock.Elapsed.TotalMilliseconds/200:F4} ms");
                Time.captureDeltaTime=0;
                yield break;
            }
            if(part==3)
            {
                Vector3 eye=At(x-3.4*away.x,z-3.4*away.y,1.75f),mark=At(x,z,.1f);
                yield return Aim(eye,mark,58,90);
                Save("hollowheath-trodden-before");
                HollowheathChecks.Named(field,best,Place);
                HollowheathChecks.Tread(game,field,best,along);
                yield return Run(60);
                Save("hollowheath-trodden-after");
                string fresh=HollowheathChecks.Hurts(best);
                Log($"HOLLOWHEATH trodden {fresh}");
                yield return Aim(At(x-34*away.x,z-34*away.y,22),At(x+22*away.x,z+22*away.y,0),62,60);
                Save("hollowheath-trodden-flight");
                HollowheathChecks.Swap(best);
                int bx0=best.x,bz0=best.z;
                HollowheathChecks.Reload(game);
                yield return Aim(eye,mark,58,240);
                Save("hollowheath-trodden-continue");
                var again=Array.Find(field.heath,g=>g!=null && g.x==bx0 && g.z==bz0);
                Log($"HOLLOWHEATH after Continue {HollowheathChecks.Hurts(again)}");
                HollowheathChecks.Named(field,again,Place);
                BinarySystem.Advance(4000);
                yield return Run(120);
                Log($"HOLLOWHEATH after 4000 s {HollowheathChecks.Hurts(again)}");
                BinarySystem.Advance(8000);
                yield return Run(120);
                Log($"HOLLOWHEATH after 12000 s {HollowheathChecks.Hurts(again)}");
                Time.captureDeltaTime=0;
                yield break;
            }
            if(part==1)
            {
                Time.captureDeltaTime=0;
                HollowheathChecks.Continue(game,x,z);
                yield break;
            }
            yield return Aim(At(x-60*away.x,z-60*away.y,25),At(x+20*away.x,z+20*away.y,0),62,90);
            Time.captureDeltaTime=0;
            var timing=new FrameTiming[1];
            var chip=new[]{new List<double>(),new List<double>()};
            var work=new[]{new List<double>(),new List<double>()};
            using(var plantsCost=ProfilerRecorder.StartNew(ProfilerCategory.Scripts,"Heliopause.Plants",4))
                for(int i=0;i<960;i++)
                {
                    int side=i/60%2;
                    if(i%60==0) Hide(side==0);
                    FrameTimingManager.CaptureFrameTimings();
                    yield return Frames(1);
                    if(i%60<=15) continue;
                    work[side].Add(plantsCost.LastValue*1e-6);
                    if(FrameTimingManager.GetLatestTimings(1,timing)>0 && timing[0].gpuFrameTime>0) chip[side].Add(timing[0].gpuFrameTime);
                }
            Hide(false);
            double Middle(List<double> list) { list.Sort(); return list.Count==0 ? 0 : list[list.Count/2]; }
            Log($"HOLLOWHEATH low flight graphics {Middle(chip[0]):F2} ms without, {Middle(chip[1]):F2} with, plants on the main thread {Middle(work[0]):F3} without, {Middle(work[1]):F3} with");
        }

        // Six ages of Hollowheath in a row on the mild heath of hp-aam3c, in the real turf and light.
        [LookView("heath-ages")]
        static IEnumerator HeathAges(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            Time.captureDeltaTime=1f/30;
            OceanWorld.World=0;
            double globe=OceanWorld.Radius;
            const double bx=626008.6,bz=1948329.6;
            var away=new Vector2(.8f,.6f);
            var along=new Vector2(.6f,-.8f);
            BinarySystem.Reset(Hour(new Strand{East=bx,North=bz,Out=away},.45f,.75f,-.2f));
            double sx=bx-75*away.x,sz=bz-75*away.y;
            game.Local.ManualEntry(sx/globe,sz/globe,OceanWorld.Height(sx,sz)+3,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            IEnumerator Run(int frames)
            {
                for(int i=0;i<frames || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/30);
                    yield return Frames(1);
                }
            }
            yield return Run(200);
            HideShip(true);
            var field=game.weather.GetComponent<FloraField>();
            field.Refresh(true);

            float[] ages={6,16,32,55,80,110}, sides=new float[6];
            for(int i=1;i<6;i++) sides[i]=sides[i-1]+Hollowheath.Reach*(ages[i-1]+ages[i])+.55f;
            float middle=.5f*sides[5];
            double Clear(float f,float s,int i)
            {
                double x=bx+f*away.x+(s+sides[i]-middle)*along.x,z=bz+f*away.y+(s+sides[i]-middle)*along.y;
                return OceanWorld.OverlapsRock(x,z,Hollowheath.Reach*ages[i]+.3f) ? 1 : 0;
            }
            // The first strip without a boulder under any of the six.
            float row=float.NaN,shift=0;
            for(float f=-45;f<35 && float.IsNaN(row);f+=2)
            for(float s=-24;s<=24;s+=3)
            {
                double hit=0;
                for(int i=0;i<6;i++) hit+=Clear(f,s,i);
                if(hit>0) continue;
                row=f;
                shift=s;
                break;
            }
            if(float.IsNaN(row)) throw new InvalidOperationException("No strip free of boulders");
            var plumb=Quaternion.Inverse(game.Rotation)*Vector3.up;
            // Forward and side in metres from the middle of the row.
            Vector3 At(float f,float s,float up)
            {
                double x=bx+(row+f)*away.x+(shift+s)*along.x,z=bz+(row+f)*away.y+(shift+s)*along.y;
                return Place(x,z,OceanWorld.Height(x,z)+up);
            }
            var bodies=new MeshFilter[6];
            var meshes=new Mesh[6,3];
            for(int i=0;i<6;i++)
            {
                double x=bx+row*away.x+(shift+sides[i]-middle)*along.x,z=bz+row*away.y+(shift+sides[i]-middle)*along.y;
                float level=OceanWorld.Height(x,z);
                // The fast side of the plant looks downhill.
                var fall=new Vector2(OceanWorld.Height(x-2,z)-OceanWorld.Height(x+2,z),OceanWorld.Height(x,z-2)-OceanWorld.Height(x,z+2)).normalized;
                if(fall==Vector2.zero) fall=Vector2.right;
                var fore=new Vector2(-fall.y,fall.x);
                float Ground(float a,float b) => OceanWorld.Height(x+a*fall.x+b*fore.x,z+a*fall.y+b*fore.y)-level;
                int seed=Hollowheath.Seeds[i],alive=0,dead=0;
                float widest=0;
                foreach(var s in Hollowheath.Grow(seed,ages[i]))
                {
                    if(s.Alive) alive++; else dead++;
                    widest=Mathf.Max(widest,s.Root.magnitude);
                }
                if(alive==0 || widest>Hollowheath.Reach*ages[i]+.05f)
                    throw new InvalidOperationException($"Hollowheath of {ages[i]} years is {widest:F2} m wide with {alive} shoots");
                for(int d=0;d<3;d++) meshes[i,d]=Hollowheath.Build(seed,ages[i],d,Ground);
                Log($"HOLLOWHEATH {ages[i]} years, {widest:F2} m from the seed, {alive} living and {dead} dead shoots, triangles {meshes[i,0].GetIndexCount(0)/3} {meshes[i,1].GetIndexCount(0)/3} {meshes[i,2].GetIndexCount(0)/3}");
                var body=new GameObject("Hollowheath",typeof(MeshFilter),typeof(MeshRenderer));
                var ahead=Place(x+fore.x,z+fore.y,level)-Place(x,z,level);
                body.transform.SetPositionAndRotation(Place(x,z,level),Quaternion.LookRotation(ahead,plumb));
                body.GetComponent<MeshRenderer>().sharedMaterial=field.leaves;
                bodies[i]=body.GetComponent<MeshFilter>();
            }
            void Detail(int d) { for(int i=0;i<6;i++) bodies[i].sharedMesh=meshes[i,d]; }
            IEnumerator Shoot(string name,Vector3 eye,Vector3 mark,float fov,int detail)
            {
                Detail(detail);
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(mark-eye,plumb));
                game.eyes.fieldOfView=fov;
                yield return Run(20);
                Save("heath-ages-"+name);
            }
            float Side(int i) => sides[i]-middle;
            yield return Shoot("young",At(-2.6f,Side(1)-.2f,1.6f),At(0,Side(1)+.35f,.1f),58,0);
            yield return Shoot("grown",At(-4.2f,Side(3)+.4f,1.75f),At(0,Side(3)+.5f,.1f),62,0);
            yield return Shoot("old",At(-4.1f,Side(5)-.9f,1.75f),At(-.3f,Side(5)-.1f,.1f),64,0);
            yield return Shoot("rim",At(-2.9f,Side(5)-.6f,1.3f),At(-1.2f,Side(5),.15f),52,0);
            yield return Shoot("row",At(-15,-3,8),At(0,.5f,0),62,0);
            yield return Shoot("row-1",At(-15,-3,8),At(0,.5f,0),62,1);
            foreach(int d in new[]{0,2})
            {
                yield return Shoot("60m-"+d,At(-48,0,36),At(0,0,0),60,d);
                yield return Shoot("above-"+d,At(-1,0,60),At(0,0,0),15,d);
            }
            Time.captureDeltaTime=0;
        }
    }
}

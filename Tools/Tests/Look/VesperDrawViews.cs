using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // hp-nqy32. Flood the first landing's component on the reference land,
        // sharing edges (including the date line), never just a corner.
        const int MapWidth=4096,MapHeight=MapWidth/2;
        static byte[] ContinentOne()
        {
            int w=MapWidth;
            double step=2*Math.PI*OceanWorld.Radius/w;
            var map=new byte[w*MapHeight];
            const int batch=32*MapWidth;
            using var points=new NativeArray<double2>(batch,Allocator.Persistent);
            using var samples=new NativeArray<Relief.Terrain>(batch,Allocator.Persistent);
            var p=points;
            for(int offset=0;offset<map.Length;offset+=batch)
            {
                for(int k=0;k<batch;k++)
                    p[k]=new double2(((offset+k)/w+.5-MapHeight/2)*step,(k%w+.5-w/2)*step);
                ReliefMap.Sample(points,samples,4);
                for(int k=0;k<batch;k++) if(samples[k].height>0) map[offset+k]=1;
            }
            var queue=new Queue<int>();
            void Add(int i)
            {
                if(map[i]!=1) return;
                map[i]=2;
                queue.Enqueue(i);
            }
            Add((MapHeight/2+(int)Math.Floor(-49972/step))*w+w/2+(int)Math.Floor(37708/step));
            if(queue.Count==0) throw new InvalidOperationException("Continent anchor submerged");
            while(queue.Count>0)
            {
                int i=queue.Dequeue();
                if(i>=w) Add(i-w);
                if(i+w<map.Length) Add(i+w);
                Add(i%w==0?i+w-1:i-1);
                Add(i%w==w-1?i-w+1:i+1);
            }
            return map;
        }

        static readonly string[] DrawBiomes={"Heath","Meadow","Woodland","Marsh","Tundra","Sun flats"};
        static (int e,int n)[] DrawSites(int seed,byte[] map)
        {
            var dice=new System.Random(seed);
            var count=new int[6];
            var sites=new (int,int)[12];
            int left=12;
            double r=OceanWorld.Radius,step=2*Math.PI*r/MapWidth;
            // Uniform area, rounded to the game's contact lattice. First two
            // dry points in each stratum win regardless of slope or scenery.
            for(int trial=0;trial<1000000 && left>0;trial++)
            {
                int e=4*(int)Math.Round(r*Math.Asin(2*dice.NextDouble()-1)/4);
                int n=4*(int)Math.Round(r*Math.PI*(2*dice.NextDouble()-1)/4);
                int row=MapHeight/2+(int)Math.Floor(e/step),col=MapWidth/2+(int)Math.Floor(n/step);
                if(row<0 || row>=MapHeight || col<0 || col>=MapWidth || map[row*MapWidth+col]!=2) continue;
                if(!OceanWorld.TryLand(e,n,out float deck,out var normal)) continue;
                float y=deck+LandingGear.Feet[0].y;
                if(y<=0) continue;
                int b=Array.IndexOf(DrawBiomes,Habitat.Sample(e,n,y,normal).BiomeName);
                if(count[b]==2) continue;
                sites[2*b+count[b]++]=(e,n);
                left--;
            }
            if(left!=0) throw new InvalidOperationException("Incomplete biome draw");
            return sites;
        }

        sealed class Disk
        {
            internal readonly int radius;
            internal int people,houses,trees,near;
            internal float low=float.MaxValue,high=float.MinValue,slope;
            internal int water=int.MaxValue;
            internal Disk(int radius) => this.radius=radius;
            internal bool Contains(double x,double z) => x*x+z*z<=radius*radius;
        }

        // Radial viewshed. A sample is visible if its elevation angle beats
        // all nearer samples. Include the curvature drop and still sea surface.
        const int Bearings=120;
        static Vector3 Viewshed(int e,int n,float eye,Disk[] disks)
        {
            var ranges=new List<int>();
            for(int d=4;d<=16000;d+=d<1000?4:d<4000?24:100) ranges.Add(d);
            int size=ranges.Count*Bearings;
            using var points=new NativeArray<double2>(size,Allocator.TempJob);
            using var ground=new NativeArray<Relief.Terrain>(size,Allocator.TempJob);
            var p=points;
            double2 Step(int a) => new(Math.Sin(a*2*Math.PI/Bearings),Math.Cos(a*2*Math.PI/Bearings));
            for(int a=0;a<Bearings;a++)
            for(int j=0;j<ranges.Count;j++)
                p[a*ranges.Count+j]=new double2(e,n)+Step(a)*ranges[j];
            ReliefMap.Sample(points,ground,4);
            int far=0,bearing=0;
            for(int a=0;a<Bearings;a++)
            {
                double angle=double.NegativeInfinity;
                int skyline=0;
                for(int j=0;j<ranges.Count;j++)
                {
                    int d=ranges[j];
                    float y=ground[a*ranges.Count+j].height;
                    double rise=(Math.Max(0,y)-eye)/d-d/(2*OceanWorld.Radius);
                    if(rise>angle)
                    {
                        angle=rise;
                        skyline=d;
                        if(y>0 && d>far) { far=d; bearing=a; }
                        if(y<=0) foreach(var disk in disks)
                            if(d<=disk.radius) disk.water=Math.Min(disk.water,d);
                    }
                    foreach(var disk in disks)
                        if(d==disk.radius && skyline<200) disk.near++;
                }
            }
            var dir=Step(bearing);
            return new Vector3((float)dir.x,0,(float)dir.y);
        }

        static void MeasureDisks(int e,int n,Disk[] disks)
        {
            const int side=503;
            var h=new float[side*side];
            OceanWorld.Survey(0,h,side,e-1004,n-1004);
            for(int x=-250;x<=250;x++)
            for(int z=-250;z<=250;z++)
            {
                int k=(z+251)*side+x+251;
                float y=h[k];
                foreach(var disk in disks)
                {
                    if(!disk.Contains(x*4,z*4)) continue;
                    disk.low=Math.Min(y,disk.low);
                    disk.high=Math.Max(y,disk.high);
                    if(y<=0) continue;
                    // Both contact triangles with their right angle at k.
                    for(int s=-1;s<=1;s+=2)
                    {
                        float dx=h[k+s]-y,dz=h[k+s*side]-y;
                        if(y+dx<=0 || y+dz<=0) continue;
                        float grade=Mathf.Atan(Mathf.Sqrt(dx*dx+dz*dz)/4)*Mathf.Rad2Deg;
                        if(grade<=50) disk.slope=Math.Max(disk.slope,grade);
                    }
                }
            }
            IslandStream.Census(e,n,(x,z,rise)=>{
                foreach(var d in disks) if(d.Contains(x-e,z-n))
                {
                    if(rise>1.76f) d.people++;
                    if(rise>5) d.houses++;
                }
            },(x,z)=>{
                foreach(var d in disks) if(d.Contains(x-e,z-n)) d.trees++;
            });
        }

        [LookView("vesper-draw")]
        static IEnumerator VesperDraw(Vector3 spot,Vector3 light)
        {
            var low=FlightSettings.Parse(game.Settings.Write());
            low.Choose("Low");
            low.size=1;
            low.Revision++;
            game.Settings=low;
            PictureOptions.Forced=true;
            yield return Frames(3);
            PictureOptions.Forced=false;
            if(FloraField.Distance!=.75f) throw new InvalidOperationException("Low was not taken");
            Helmet(false);
            game.enabled=false;
            var plants=game.weather.GetComponent<FloraField>();
            bool preview=Environment.GetEnvironmentVariable("VESPER_PREVIEW")=="1";
            game.SelectTerrain(2);
            var map=ContinentOne();
            foreach(string number in (Environment.GetEnvironmentVariable("VESPER_DRAWS")??"1").Split(','))
            {
                int draw=int.Parse(number);
                game.SelectTerrain(2);
                CragRule.Trial=null;
                var sites=DrawSites(draw,map);
                var bearings=new Vector3[sites.Length];
                foreach(int land in new[]{2,preview?4:3})
                {
                    game.SelectTerrain(land);
                    if(land==4) CragRule.Trial=(0,0,1e7f);
                    string id=$"draw-{draw}-land-{land}";
                    string csv=Path.Combine(Folder,id+".csv");
                    File.WriteAllText(csv,"frame,biome,east_m,north_m,radius_m,rocks_gt_1.76m,rocks_gt_5m,trees,visible_sea_m,min_m,max_m,range_m,walk_deg,skyline_lt_200_pct,bearing_deg\n");
                    for(int i=0;i<sites.Length;i++)
                    {
                        var (e,n)=sites[i];
                        float y=OceanWorld.IntactHeight(e,n);
                        var disks=new[]{new Disk(300),new Disk(1000)};
                        Vector3 dir=Viewshed(e,n,y+1.76f,disks);
                        if(land==2) bearings[i]=dir;
                        else if(preview) dir=bearings[i];
                        MeasureDisks(e,n,disks);
                        string frame=$"{id}-{i+1:D2}";
                        foreach(var d in disks)
                        {
                            string sea=d.water==int.MaxValue?"none":d.water.ToString();
                            string row=FormattableString.Invariant($"{frame},{DrawBiomes[i/2]},{e},{n},{d.radius},{d.people},{d.houses},{d.trees},{sea},{d.low:F2},{d.high:F2},{d.high-d.low:F2},{d.slope:F2},{100f*d.near/Bearings:F1},{Mathf.Atan2(dir.x,dir.z)*Mathf.Rad2Deg:F0}");
                            File.AppendAllText(csv,row+"\n");
                            Debug.Log("LOOK "+row);
                        }
                        double lat=e/OceanWorld.Radius,lon=n/OceanWorld.Radius;
                        var day=WorldClimate.DayAt(0,lat,lon,y,0);
                        BinarySystem.Reset(day.Sunrise+day.Length/12);
                        game.Local.ManualEntry(lat,lon,y+8,Vector3.zero);
                        Set(game,"Sun",SolarSystem.Observe(game));
                        game.weather.Airflow.Seek(SkyClock,y,OceanWorld.Point(lat,lon));
                        game.weather.DebugPanel.Set(game,WeatherPreset.Live);
                        if(!game.weather.DebugPanel.Set(game,WeatherPreset.Clear)) throw new InvalidOperationException("No clear sky");
                        HideShip(true);
                        var level=Quaternion.Inverse(game.Rotation);
                        var eye=Place(e,n,y+1.76f);
                        game.eyes.transform.SetPositionAndRotation(eye,level*Quaternion.LookRotation(dir));
                        game.eyes.fieldOfView=58;
                        for(int j=0;j<100;j++)
                        {
                            game.weather.Simulate(game,1f/60);
                            plants.Refresh(false);
                            yield return Frames(1);
                        }
                        plants.Refresh(true);
                        yield return Still(frame,eye,eye+level*dir,level*Vector3.up,58);
                    }
                }
            }
            if(preview)
            {
                try { yield return VesperSurvey(); }
                finally { CragRule.Trial=null; }
            }
            HideShip(false);
            game.enabled=true;
        }

        // First three entries of the shuffled survey. Fly north from the first,
        // keeping the same track and compass heading on both revisions.
        static IEnumerator VesperSurvey()
        {
            const string flag="HELIOPAUSE_VARIED_LANDINGS";
            string previous=Environment.GetEnvironmentVariable(flag);
            double east=0,north=0;
            try
            {
                Environment.SetEnvironmentVariable(flag,"1");
                HideShip(false);
                game.enabled=true;
                for(uint seed=1;seed<=3;seed++)
                {
                    Call(game,"MoveSite",seed);
                    var at=LandingSite.Current;
                    if(seed==1) (east,north)=(at.East,at.North);
                    Debug.Log($"LOOK survey start {seed} land {ReliefMap.Revision} at {at.East},{at.North}");
                    game.weather.DebugPanel.Set(game,WeatherPreset.Live);
                    game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                    yield return Frames(150);
                    Helmet(false);
                    double e=at.East+8,n=at.North+5;
                    if(!OceanWorld.TryLand(e,n,out float deck,out _)) throw new InvalidOperationException("Missing ground");
                    var eye=Place(e,n,deck+LandingGear.Feet[0].y+1.76f);
                    var level=Quaternion.Inverse(game.Rotation);
                    yield return Still($"start-{seed}",eye,eye+level*new Vector3(-.14f,-.08f,1),level*Vector3.up,63);
                }
            }
            finally { Environment.SetEnvironmentVariable(flag,previous); }
            game.enabled=false;
            HideShip(true);
            Call(game,"SetStation",Expedition.Station.Helm);
            game.StopTurn(Quaternion.identity);
            var day=WorldClimate.DayAt(0,east/OceanWorld.Radius,north/OceanWorld.Radius,0,0);
            foreach(int land in new[]{4,2})
            {
                game.SelectTerrain(land);
                if(land==2) CragRule.Trial=null;
                BinarySystem.Reset(day.Sunrise+day.Length/12);
                for(int km=0;km<=25;km+=5)
                {
                    bool orbit=km==25;
                    double n=north+(orbit?0:km*1000);
                    float y=orbit?150000:Math.Max(0,OceanWorld.IntactHeight(east,n))+100;
                    var pose=Quaternion.Euler(orbit?36:14,0,0);
                    game.eyes.transform.SetPositionAndRotation(Vector3.forward*12,pose);
                    game.eyes.fieldOfView=54;
                    for(int frame=-150;frame<=0;frame++)
                    {
                        double z=n+(orbit?0:frame);
                        game.Local.ManualEntry(east/OceanWorld.Radius,z/OceanWorld.Radius,y,Vector3.forward*60);
                        if(frame==-150)
                        {
                            Set(game,"Sun",SolarSystem.Observe(game));
                            game.weather.Airflow.Seek(SkyClock,y,OceanWorld.Point(east/OceanWorld.Radius,z/OceanWorld.Radius));
                            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
                            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                        }
                        game.weather.Simulate(game,1f/60);
                        yield return Frames(1);
                    }
                    Save(orbit?$"orbit-{land}":$"pass-{land}-{km:00}");
                }
            }
        }
    }
}

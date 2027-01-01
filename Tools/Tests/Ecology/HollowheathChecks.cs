#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    internal static class HollowheathChecks
    {
        static void Check(bool good,string what)
        {
            if(!good) throw new InvalidOperationException("Hollowheath: "+what);
        }

        internal static void Sites()
        {
            static bool Lives(string biome="Heath",float soil=.7f,float rock=.3f,float bedrock=.1f,float celsius=12,
                float clearance=6,float up=1,int world=0) =>
                FloraField.HollowheathSite(world,biome,soil,rock,bedrock,celsius,clearance,up);
            foreach(var biome in new[]{"Tundra","Sun flats","Meadow","Woodland","Marsh"}) Check(!Lives(biome),"grew on "+biome);
            Check(!Lives(celsius:4.9f),"grew on a cold heath");
            Check(!Lives(rock:.6f),"grew on scoured rock");
            Check(!Lives(bedrock:.8f),"grew on an outcrop");
            Check(!Lives(soil:.35f),"grew without soil");
            Check(!Lives(clearance:.1f),"grew in the wash");
            Check(!Lives(up:.8f),"grew on a cliff");
            Check(!Lives(world:2),"grew on Lumen");
            Check(Lives(),"left the mild heath");
            Check(!FloraField.HollowheathSeedbed(0),"rooted in a closed sward");
        }

        // Dry, damp and dark, then whole days on the recorded heath.
        internal static void Leaves(FloraField.HeathGroup g,double now,double lead)
        {
            Check(Hollowheath.Opening(.4f,.9f,20)==0,"opens in dry air");
            Check(Hollowheath.Opening(.95f,.5f,15)==1,"stays shut in damp light");
            Check(Hollowheath.Opening(1,0,15)==0,"opens in the dark");
            Check(Hollowheath.Opening(1,.5f,-5)==0,"opens in frost");
            Check(Hollowheath.Damp(25,10,.5f,1)>.9f && Hollowheath.Damp(25,10,0,0)<.45f,"does not feel the rain");
            Check(Hollowheath.Light(.4f,1)<.3f*Hollowheath.Light(.4f,0)+.001f,"does not feel the cloud");

            // One who stayed and one who arrives later, as a guest does.
            var stayed=FloraField.SurveyHeath(g.x,g.z);
            float last=stayed.Leaves(now,lead),fastest=0,least=1,most=0;
            double length=WorldClimate.DayAt(0,g.east/OceanWorld.Radius,g.north/OceanWorld.Radius,g.level,now).Length;
            for(double t=10;t<length;t+=10)
            {
                float open=stayed.Leaves(now+t,lead);
                fastest=Mathf.Max(fastest,Mathf.Abs(open-last)/10);
                (least,most,last)=(Mathf.Min(least,open),Mathf.Max(most,open),open);
                if((int)t%5000==0)
                    Check(Mathf.Abs(FloraField.SurveyHeath(g.x,g.z).Leaves(now+t,lead)-open)<1e-4f,"looks different to a guest");
            }
            Debug.Log($"LOOK Hollowheath leaves over a day from {least:F2} to {most:F2}, fastest {60*fastest:F3} a minute");
            Check(fastest<.004f,"moves fast enough to be seen");
            Check(least<.05f && most>.6f,"does not open and shut within a day");
        }

        // Real squares all over Vesper, by the rules of the design written a second time.
        internal static void Everywhere()
        {
            var random=new System.Random(41);
            var ages=new List<int>();
            int land=0,mild=0,groups=0;
            for(int k=0;k<9000;k++)
            {
                int i=(int)((random.NextDouble()-.5)*2.6*OceanWorld.Radius/32),j=(int)((random.NextDouble()-.5)*5*OceanWorld.Radius/32);
                float y=OceanWorld.IntactHeight((i+.5)*32,(j+.5)*32);
                if(y<0) continue;
                land++;
                var here=Habitat.Sample((i+.5)*32,(j+.5)*32,y,Vector3.up);
                if(here.BiomeName=="Heath" && here.Zone.Celsius>5) mild++;
                var group=FloraField.SurveyHeath(i,j);
                if(group.plants.Length==0) continue;
                groups++;
                foreach(var plant in group.plants)
                {
                    double e=group.east+plant.At.x,n=group.north+plant.At.y;
                    var h=Habitat.Sample(e,n,OceanWorld.IntactHeight(e,n),Vector3.up);
                    Check(h.BiomeName=="Heath" && h.Zone.Frost<.5f && h.Zone.Heat<.5f && h.Zone.Celsius>5,$"stands on {h.BiomeName} of {h.Zone.Celsius:F1} C");
                    Check(plant.Reach<=Hollowheath.Reach*plant.Age+.36f,"is wider than its age allows");
                    ages.Add(plant.Age);
                }
            }
            Check(groups>20,"grows nowhere");
            ages.Sort();
            Debug.Log($"LOOK Hollowheath in {groups} of {land} squares on land, {mild} of them mild heath, {ages.Count/(float)groups:F1} plants a group, ages p10 {ages[ages.Count/10]} p50 {ages[ages.Count/2]} p90 {ages[ages.Count*9/10]}, over 50 years {ages.Count(a=>a>50)}");
        }

        static string Portrait(FloraField.HeathGroup g) => g.plants.Length==0 ? "" :
            $"{g.x},{g.z} {g.east:R} {g.north:R} "+string.Join(" ",g.plants.Select(p=>$"{p.Seed}/{p.Age}/{p.At.x:R}/{p.At.y:R}/{p.Fall.x:R}/{p.free.Count(f=>f)}"));

        static string[] Around(double x,double z)
        {
            var all=new List<string>();
            int i=(int)Math.Floor(x/32),j=(int)Math.Floor(z/32);
            for(int b=-4;b<=4;b++)
            for(int a=-4;a<=4;a++)
            {
                if(!FloraField.HeathStreamed(i+a,j+b)) continue;
                var text=Portrait(FloraField.SurveyHeath(i+a,j+b));
                if(text.Length>0) all.Add(text);
            }
            return all.ToArray();
        }

        internal static void Continue(Expedition game,double x,double z)
        {
            var before=Around(x,z);
            Check(before.Length>0,"is missing from the recorded heath");
            var copy=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(Journey.Portrait(game)));
            Check(copy.Now.Present,"no saved flight over the heath");
            game.RestoreJourney(copy,copy.Now);
            Check(before.SequenceEqual(Around(x,z)),"changed on Continue");
            Debug.Log($"LOOK Hollowheath retained {before.Length} groups on Continue");
        }

        // Straight down on living shoots, and beside the plant.
        internal static void Named(FloraField field,FloraField.HeathGroup g,Func<double,double,float,Vector3> place)
        {
            var p=g.plants[0];
            int tried=0,named=0;
            foreach(var s in Hollowheath.Grow(p.Seed,p.Age))
            {
                if(!s.Alive || !p.Free(s.Root) || p.Hurt(s.Root).Lost>.85f) continue;
                var root=p.At+p.Turn(s.Root.x,s.Root.y);
                var at=g.pose*new Vector3(root.x,p.Level(s.Root.x,s.Root.y),root.y);
                var foot=place(g.east+at.x,g.north+at.z,g.ground+at.y);
                var eye=place(g.east+at.x,g.north+at.z,g.ground+at.y+1.7f);
                tried++;
                if(field.Identify(new Ray(eye,(foot-eye).normalized),1.75f,out var name,out _,out _,out var ecology,out _) &&
                    name=="Hollowheath" && ecology.WaterNeed>0) named++;
            }
            Debug.Log($"LOOK Hollowheath named on {named} of {tried} shoots");
            Check(tried>0 && named>.8f*tried,"the scanner does not name it");
        }

        // Wheels over one half, single steps over the other.
        internal static void Tread(Expedition game,FloraField field,FloraField.HeathGroup g,Vector2 way)
        {
            int now=FloraTread.Tick(game.EcologyTime);
            var side=new Vector2(way.y,-way.x);
            double x=g.east-.35*side.x,z=g.north-.35*side.y;
            field.tread.Strip(0,OceanWorld.Seed(0),x-6*way.x,z-6*way.y,x+6*way.x,z+6*way.y,.16f,FloraTread.Load(1),0,FloraTread.Way(way.x,way.y),now);
            for(int k=-8;k<=8;k++)
            {
                double u=g.east+.8*side.x+.35*k*way.x,v=g.north+.8*side.y+.35*k*way.y;
                var sole=Quaternion.Inverse(game.Rotation)*new Vector3((float)(u-game.Latitude*OceanWorld.Radius),0,(float)(v-game.SurfaceAngle*OceanWorld.Radius));
                field.Tread(sole,Quaternion.Inverse(game.Rotation)*new Vector3(way.x,0,way.y));
            }
        }

        internal static string Hurts(FloraField.HeathGroup g)
        {
            var all=g.plants.Where(p=>p.hurt!=null).SelectMany(p=>p.hurt).Where(h=>h.Any).ToArray();
            return $"{all.Length} spots, {all.Count(h=>h.Dead>0)} broken, {all.Count(h=>h.Dead<=0)} bent by {all.Where(h=>h.Dead<=0).Select(h=>h.Lie).DefaultIfEmpty().Max():F2} at most, {all.Count(h=>h.Lost>.85f)} gone";
        }

        // What the main thread pays when the near body of a plant is grown again.
        internal static void Swap(FloraField.HeathGroup g)
        {
            var body=new Hollowheath.Body();
            var p=g.plants[0];
            body.Add(p.Seed,p.Age,Hollowheath.Grow(p.Seed,p.Age),0,p.Level,p.At,p.Fall,p.Hurt);
            var clock=System.Diagnostics.Stopwatch.StartNew();
            var mesh=body.Finish();
            uint faces=mesh.GetIndexCount(0)/3;
            mesh.UploadMeshData(true);
            Debug.Log($"LOOK Hollowheath of {p.Age} years, {faces} triangles, swapped in {clock.Elapsed.TotalMilliseconds:F2} ms");
            UnityEngine.Object.DestroyImmediate(mesh);
        }

        internal static void Reload(Expedition game)
        {
            var copy=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(Journey.Portrait(game)));
            Check(copy.Trodden?.Length>0,"the marks are not in the save");
            game.RestoreJourney(copy,copy.Now);
        }

        // Boulders and pads cut shoots out of a plant that stood there first.
        internal static void Cleared(FloraField field)
        {
            int clear=0,cut=0;
            FloraField.HeathGroup chosen=null;
            foreach(var g in field.heath)
            {
                if(g==null || g.plants.Length==0) continue;
                foreach(var p in g.plants)
                    foreach(var s in Hollowheath.Grow(p.Seed,p.Age))
                    {
                        if(!p.Free(s.Root)) { cut++; continue; }
                        clear++;
                        var at=g.pose*new Vector3(p.At.x+s.Root.x*p.Fall.x-s.Root.y*p.Fall.y,0,p.At.y+s.Root.x*p.Fall.y+s.Root.y*p.Fall.x);
                        Check(!OceanWorld.OverlapsRock(g.east+at.x,g.north+at.z,0),"a shoot stands in a boulder");
                        Check(!OceanWorld.OverlapsLooseStone(g.east+at.x,g.north+at.z,0),"a shoot stands in loose basalt");
                    }
                chosen??=g;
            }
            Check(chosen!=null,"no group near the camera");
            var ledger=Homes.Ledger;
            try
            {
                var site=new HomeSite { Id=1,Anchor=new HomeAnchor { World=0,East=chosen.east,North=chosen.north,Level=chosen.ground } };
                site.Fittings[1]=new HomeFitting { Id=1,Kind=HomeKind.Charger };
                site.Pads[1]=new PadWork { Laid=(1<<PadWork.Plates)-1 };
                Homes.Ledger=new HomeLedger();
                ((List<HomeSite>)Homes.Ledger.Sites).Add(site);
                var again=FloraField.SurveyHeath(chosen.x,chosen.z);
                Check(again.plants.Length==chosen.plants.Length,"a pad moved the group");
                for(int k=0;k<again.plants.Length;k++)
                {
                    var p=again.plants[k];
                    foreach(var s in Hollowheath.Grow(p.Seed,p.Age))
                    {
                        if(!p.Free(s.Root)) continue;
                        var at=again.pose*new Vector3(p.At.x+s.Root.x*p.Fall.x-s.Root.y*p.Fall.y,0,p.At.y+s.Root.x*p.Fall.y+s.Root.y*p.Fall.x);
                        Check(site.Paved(site.Local(again.east+at.x,again.north+at.z))>.3f,"a shoot stands on a pad");
                    }
                }
                Check(again.plants[0].free.Count(f=>f)<chosen.plants[0].free.Count(f=>f),"the pad cut nothing");
            }
            finally { Homes.Ledger=ledger; }
            Debug.Log($"LOOK Hollowheath {clear} shoots stand, {cut} cut by boulders or claims");
        }
    }
}
#endif

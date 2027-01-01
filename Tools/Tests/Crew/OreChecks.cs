using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static IEnumerable<(double x,double z,float land,Matter ore)> Reefs()
        {
            double R=OceanWorld.Radius;
            var near=new List<Lode>();
            var random=new System.Random(7);
            double x=0,z=0;
            float land=0;
            for(int t=0;t<200000;t++)
            {
                double a=(random.NextDouble()-.5)*.8*R,b=(random.NextDouble()-.5)*2*R;
                Strata.Near(0,a,b,300,near);
                foreach(var lode in near)
                {
                    if(lode.show<=0 || lode.rise<=0 || lode.form!=Form.Sheet || lode.half<.8f) continue;
                    // Down the dip until the sheet comes out of the land.
                    lode.Axes(out _,out var dip);
                    var p=default(Unity.Mathematics.float3);
                    for(int i=0;i<9;i++)
                    {
                        p=dip*(p.x*dip.x+p.y*dip.y+p.z*dip.z);
                        p-=lode.normal*lode.Across(p,out _);
                        p+=dip*((lode.y+p.y-OceanWorld.IntactHeight(0,lode.x+p.x,lode.z+p.z,0))/-dip.y);
                    }
                    (x,z)=(Math.Round(lode.x+p.x),Math.Round(lode.z+p.z));
                    if(OceanWorld.TryLand(x,z,out land,out _) && land>8 && Strata.Identify(0,x,z,OceanWorld.IntactHeight(0,x,z,0),out _)==lode.ore) yield return (x,z,land,lode.ore);
                }
            }
        }

        // Both hover over the same reef while the host cuts a hole into it. Every
        // block, and all that the scanner reads in the hole, has to be the same.
        IEnumerator SharedOre()
        {
            double R=OceanWorld.Radius;
            using var reefs=Reefs().GetEnumerator();
            bool found=reefs.MoveNext();
            var (x,z,land,_)=reefs.Current;
            Verify(found,$"a reef at {x:F0}, {z:F0}");
            yield return Sync("ore-found");
            bool holding=true;
            IEnumerator Hold()
            {
                while(holding)
                {
                    game.Local.ManualEntry((x+(IsHost?-34:34))/R,z/R,land+26,Vector3.zero);
                    game.StopTurn(Quaternion.identity);
                    yield return null;
                }
            }
            StartCoroutine(Hold());
            yield return new WaitForSecondsRealtime(5);
            foreach(string when in new[]{"whole","dug"})
            {
                if(when=="dug")
                {
                    int before=ImpactField.Count;
                    yield return Sync("ore-dig");
                    if(IsHost) ImpactField.Lay(0,new GroundStroke(GroundStroke.Op.Pit,0,x,z,6,8,Vector2.up,5,1,1,5));
                    yield return Wait("a hole in the reef on both ships",()=>ImpactField.Count>before && ImpactField.Sample(x,z)<-2);
                    yield return new WaitForSecondsRealtime(4);
                }
                string text=Rocks(x,z,out int ores);
                for(int i=-8;i<=8;i++)
                for(int j=-8;j<=8;j++)
                {
                    float y=OceanWorld.IntactHeight(0,x+i,z+j,0);
                    var ore=Strata.Identify(0,x+i,z+j,y+ImpactField.Sample(x+i,z+j),out float grade);
                    text+=$"{i} {j} {ore} {grade:R}\n";
                }
                File.WriteAllText(Path.Combine(Run,Role+".ores-"+when+".part"),text);
                File.Move(Path.Combine(Run,Role+".ores-"+when+".part"),Path.Combine(Run,Role+".ores-"+when));
                string other=Path.Combine(Run,(IsHost?"guest":"host")+".ores-"+when);
                yield return Wait("both have listed the reef "+when,()=>File.Exists(other));
                string theirs=File.ReadAllText(other);
                if(theirs!=text)
                {
                    var mine=text.Split('\n'); var rest=theirs.Split('\n');
                    for(int i=0;i<Math.Min(mine.Length,rest.Length);i++) if(mine[i]!=rest[i]) Debug.Log($"CREW ORE {Role} {when} line {i}: {mine[i]} against {rest[i]}");
                }
                Verify(theirs==text && ores>200,$"the same rocks and ores on both ships, {when}, {ores} corners of ore");
                yield return Sync("ores-compared-"+when);
            }
            holding=false;
            yield return null;
            game.Local.Park(LandingSite.Current);
            game.StopTurn(LandingSite.Current.Pose);
            yield return Wait("both back at their berths",()=>Find(host).Frame.Landed && Find(guest).Frame.Landed);
            yield return new WaitForSecondsRealtime(2);
            yield return Sync("ores-done");
        }

        // The rocks of the nine tiles around a place, as numbers.
        string Rocks(double x,double z,out int ores)
        {
            var lines=new List<string>();
            var points=new List<Vector3>();
            var tags=new List<Vector4>();
            ores=0;
            double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
            foreach(var filter in FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if(filter.name is not ("Fractured basalt" or "Ocean island")) continue;
                var tile=filter.transform;
                while(tile.name!="Ocean island") tile=tile.parent;
                int i=(int)Math.Round((tile.localPosition.x+east)/IslandStream.Side),j=(int)Math.Round((tile.localPosition.z+north)/IslandStream.Side);
                if(Math.Abs(i-Math.Floor(x/IslandStream.Side))>1 || Math.Abs(j-Math.Floor(z/IslandStream.Side))>1) continue;
                filter.sharedMesh.GetVertices(points);
                ulong shape=14695981039346656037;
                foreach(var p in points) unchecked { shape=(shape^(uint)p.GetHashCode())*1099511628211; }
                if(filter.name=="Fractured basalt")
                {
                    filter.sharedMesh.GetUVs(0,tags);
                    foreach(var tag in tags) if(tag.y>3.5f) ores++;
                }
                lines.Add($"{i} {j} {filter.name} {points.Count} {shape:x16}");
            }
            lines.Sort(StringComparer.Ordinal);
            return string.Join("\n",lines)+"\n";
        }
    }
}

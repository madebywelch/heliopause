#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using Unity.Mathematics;
using UnityEngine;
using static Heliopause.OceanWorld;

public static partial class ShoreBuilder
{
    internal sealed partial class Geometry
    {
        internal struct Block
        {
            public Vector3 centre, size;
            // The highest corner of its underside and its lowest point, both above
            // the ground, and the bedding that a rooted block shares with its body.
            public float hang, low;
            public Vector2 bedding;
            // Triangles that look into the block, which would leave a hole in it.
            public int ore, inward;
        }

        internal float VertexHeight(int vertex) => vertices[vertex].y;
        internal float FaceHeight(int triangle) => vertices[indices[triangle*3]].y;

        // Blocks told apart by the corners that their faces share.
        internal void Weigh(Func<float,float,float> land,List<Block> blocks) => Weigh(vertices,indices,tags,land,blocks);
        internal static void Weigh(List<Vector3> vertices,List<int> indices,List<Vector4> tags,Func<float,float,float> land,List<Block> blocks)
        {
            var home=new Dictionary<Vector3,int>();
            var parent=new List<int>();
            int Root(int i) { while(parent[i]!=i) i=parent[i]=parent[parent[i]]; return i; }
            var of=new int[vertices.Count];
            for(int i=0;i<of.Length;i++)
            {
                if(!home.TryGetValue(vertices[i],out int k)) { home[vertices[i]]=k=parent.Count; parent.Add(k); }
                of[i]=k;
            }
            for(int t=0;t<indices.Count;t+=3)
            {
                parent[Root(of[indices[t+1]])]=Root(of[indices[t]]);
                parent[Root(of[indices[t+2]])]=Root(of[indices[t]]);
            }
            var box=new Dictionary<int,Bounds>(); var hang=new Dictionary<int,float>(); var low=new Dictionary<int,float>(); var tag=new Dictionary<int,Vector4>();
            for(int i=0;i<of.Length;i++)
            {
                int k=Root(of[i]);
                if(!box.TryGetValue(k,out var b)) { b=new Bounds(vertices[i],Vector3.zero); hang[k]=float.MinValue; low[k]=float.MaxValue; tag[k]=tags[i]; }
                low[k]=Mathf.Min(low[k],vertices[i].y-land(vertices[i].x,vertices[i].z));
                b.Encapsulate(vertices[i]);
                box[k]=b;
            }
            for(int t=0;t<indices.Count;t+=3)
            {
                Vector3 a=vertices[indices[t]], b=vertices[indices[t+1]], c=vertices[indices[t+2]];
                // The face of a sliver points anywhere.
                var face=Vector3.Cross(b-a,c-a);
                if(face.magnitude<2e-3f || face.normalized.y>-.75f) continue;
                int k=Root(of[indices[t]]);
                foreach(var p in new[]{a,b,c}) hang[k]=Mathf.Max(hang[k],p.y-land(p.x,p.z));
            }
            var middle=new Dictionary<int,(Vector3 sum,int n)>(); var inward=new Dictionary<int,int>();
            for(int i=0;i<of.Length;i++) { int k=Root(of[i]); middle.TryGetValue(k,out var m); middle[k]=(m.sum+vertices[i],m.n+1); }
            for(int t=0;t<indices.Count;t+=3)
            {
                Vector3 a=vertices[indices[t]], across=Vector3.Cross(vertices[indices[t+1]]-a,vertices[indices[t+2]]-a);
                int k=Root(of[indices[t]]);
                if(across.magnitude>.02f && Vector3.Dot(across.normalized,a-middle[k].sum/middle[k].n)<-.02f) inward[k]=inward.GetValueOrDefault(k)+1;
            }
            foreach(var (k,b) in box) blocks.Add(new Block { centre=b.center, size=b.size, hang=hang[k], low=low[k], bedding=new Vector2(tag[k].z,tag[k].w), ore=(int)tag[k].y, inward=inward.GetValueOrDefault(k) });
        }
    }
}

namespace Heliopause
{
    sealed partial class IslandStream
    {
        internal static Unity.Profiling.ProfilerMarker Tiles => Groundwork.Cost;
        internal int Standing { get { int n=0; foreach(var cell in cells) if(cell.ready && cell.rock && cell.rock.gameObject.activeInHierarchy) n++; return n; } }

        // Everything that stands around a wreck: pieces of ore, those that hang in
        // the air or reach into the hull, and one number for the shape of it all.
        internal string Look(out int hanging,out int inside,out ulong shape)
        {
            Settle();
            hanging=inside=0;
            shape=14695981039346656037;
            int pieces=0, clods=0, dug=0;
            var points=new List<Vector3>(); var tags=new List<Vector4>(); var faces=new List<int>();
            var blocks=new List<ShoreBuilder.Geometry.Block>();
            foreach(var cell in cells)
            {
                if(!cell.ready || !cell.land || cell.cuts==null) continue;
                dug++;
                double x0=cell.x*(double)Side, z0=cell.z*(double)Side;
                float Land(float x,float z)
                {
                    float u=Mathf.Clamp(x,0,Side-.001f), v=Mathf.Clamp(z,0,Side-.001f);
                    int i=(int)(u/Spacing), j=(int)(v/Spacing);
                    return Triangle(cell.heights,(j+1)*Padded+i+1,Padded,u/Spacing-i,v/Spacing-j)+ImpactPatch.Delta(cell.cuts,u,v);
                }
                if(cell.strewn && cell.strewn.enabled)
                {
                    cell.clods.GetUVs(0,tags);
                    foreach(var tag in tags) if(tag.y>3.5f) clods++;
                }
                if(!cell.rock || !cell.rock.gameObject.activeSelf || cell.desert) continue;
                foreach(var mesh in new[]{ cell.outcrops, cell.face && cell.face.gameObject.activeSelf?cell.veneer:null })
                {
                    if(!mesh) continue;
                    mesh.GetVertices(points);
                    foreach(var p in points)
                        unchecked { shape=(shape^(uint)p.GetHashCode())*1099511628211; }
                }
                cell.outcrops.GetVertices(points);
                cell.outcrops.GetUVs(0,tags);
                cell.outcrops.GetTriangles(faces,0);
                blocks.Clear();
                ShoreBuilder.Geometry.Weigh(points,faces,tags,Land,blocks);
                foreach(var block in blocks)
                {
                    // Country rock, or folded up under the ground.
                    if(block.ore==0 || block.size.sqrMagnitude<1e-6f) continue;
                    if(block.centre.x<1 || block.centre.z<1 || block.centre.x>Side-1 || block.centre.z>Side-1) continue;
                    pieces++;
                    if(block.low>.05f) hanging++;
                    if(Wreck.Active && Wreck.Inside(x0+block.centre.x,block.centre.y,z0+block.centre.z)) inside++;
                }
            }
            return $"{dug} tiles with holes, {pieces} pieces of ore stand, {hanging} hang, {inside} inside the hull, {clods/Rubble.Vertices} clods of ore, shape {shape:x16}";
        }

        internal static (bool,string) UndercutBasalt(double east,double north,bool large) =>
            new Groundwork(null).UndercutBasalt(east,north,large);

        // Pick a stone small enough that no landing footprint would wake
        // the tile. Dig through its seat and rebuild as for a distant guest.
        internal static (bool,string) Undercut(double east,double north)
        {
            var tile=new Groundwork(null);
            for(int k=0;k<49;k++)
            {
                int i=(int)Math.Floor(east/Side)+k%7-3, j=(int)Math.Floor(north/Side)+k/7-3;
                var feet=tile.Generate(World,i,j);
                for(int n=0;n<tile.blocks.Count;n++)
                {
                    var rock=tile.blocks[n];
                    var p=rock.centre;
                    if(rock.rooted || rock.ore!=Matter.Copper || rock.size>.2f || Touches(feet,p.x,p.z,1)) continue;
                    if(!LooseOre(tile.blocks,p.x,p.z,1)) return (false,"dig misses loose copper");
                    double x=i*(double)Side+p.x, z=j*(double)Side+p.z;
                    float seat=tile.Surface(p.x,p.z), face=tile.fractures.FaceHeight(rock.first);
                    try
                    {
                        GroundLedger.Apply(World,new GroundChange(GroundKind.Dig,x,seat,z,default,1),true);
                        float depth=seat-GroundLedger.Top(World,x,z,seat);
                        tile.Generate(World,i,j);
                        var after=tile.blocks[n];
                        float drop=face-tile.fractures.FaceHeight(after.first);
                        return (depth>.6f && after.ore==rock.ore && after.east==rock.east && after.north==rock.north &&
                            Mathf.Abs(drop-depth)<.01f && Mathf.Abs(p.y-after.centre.y-depth)<.01f,
                            $"loose copper falls {drop:F2} m into a {depth:F2} m cut and stays mineable");
                    }
                    finally { GroundLedger.Reset(); }
                }
            }
            return (false,"no isolated loose copper to undercut");
        }

        // The level place that this tile keeps clear, as metres east and north.
        internal bool Opening(int x,int z,out double east,out double north)
        {
            Sample(x,z,new List<ShoreBuilder.Geometry.Block>());
            var open=hand.Room;
            (east,north)=(x*(double)Side+open.x,z*(double)Side+open.y);
            return open.z>0;
        }

        // Let the threads finish, as they would within a few frames.
        internal void Settle()
        {
            foreach(var crew in crews) crew.Finish();
        }

        // The blocks of one tile as Reefs cuts them, without touching the ring.
        internal bool Sample(int x,int z,List<ShoreBuilder.Geometry.Block> blocks)
        {
            hand.Rehearse(new Cell { x=x, z=z, world=World, seed=Seed(World), reservationEpoch=LandingSite.ReservationEpoch, reserve=true });
            hand.fractures.Weigh(hand.Ground,blocks);
            blocks.RemoveAll(block=>block.ore==0);
            return blocks.Count>0;
        }

        sealed partial class Groundwork
        {
            internal Vector3 Room => clearing;

            // Replay a hose cut before the surface survey runs, as on a reopened tile.
            internal (bool,string) UndercutBasalt(double east,double north,bool large)
            {
                string size=large?"large":"small";
                for(int k=0;k<49;k++)
                {
                    int i=(int)Math.Floor(east/Side)+k%7-3, j=(int)Math.Floor(north/Side)+k/7-3;
                    Generate(World,i,j);
                    for(int n=0;land && n<vein.from;n++)
                    {
                        var p=seats[n];
                        float radius=footprint[p.foot].y;
                        if(large ? radius<1.5f : radius>=1) continue;
                        double x=i*(double)Side+p.x, z=j*(double)Side+p.z;
                        float seat=Surface(p.x,p.z), foot=fractures.VertexHeight(p.rock);
                        try
                        {
                            var cut=new GroundChange(GroundKind.Dig,GroundForm.Round,new double3(x,seat,z),
                                default,GroundTool.Most,0,0,only:Matter.Soil);
                            GroundLedger.Apply(World,cut,true);
                            float floor=GroundLedger.Top(World,x,z,seat);
                            if(seat-floor<.6f) continue; // A protected vein can hold the surface up.
                            Generate(World,i,j);
                            float after=fractures.VertexHeight(p.rock);
                            // Before a survey, lands 0 to 3 keep the original five
                            // supports. Only land 4 follows this cut immediately.
                            if(ReliefMap.Revision<4)
                                return (after==foot,$"{size} basalt keeps its unsurveyed seat on land {ReliefMap.Revision}");
                            return (after<=floor && Mathf.Abs((foot-after)-(seat-floor))<.01f,
                                $"{size} basalt falls {foot-after:F2} m into a {seat-floor:F2} m cut");
                        }
                        finally { GroundLedger.Reset(); }
                    }
                }
                return (false,"no "+size+" basalt to undercut");
            }

            // Everything that another thread would do, and nothing of it is shown.
            internal void Rehearse(Cell tile)
            {
                Open(tile);
                fresh=true;
                SurveyHeights();
                Cut();
            }
        }
    }

    // Do the blocks of ore stand on the ground, and is the ore below them?
    // Copied beside the runtime by Look/render.sh and flight-tests.sh.
    public static class ReefChecks
    {
        public struct Result { public string ore; public int outcrops, blocks, hanging, strays, stones, adrift; public float worst; }

        internal static IslandStream Stream(Expedition game)
        {
            const BindingFlags inner=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
            var weather=typeof(Expedition).GetField("weather",inner).GetValue(game);
            return (IslandStream)weather.GetType().GetField("islands",inner).GetValue(weather);
        }

        // Processor time of this thread. A crowded machine takes it off its core now
        // and then, which the clock on the wall counts as work.
        [System.Runtime.InteropServices.DllImport("libc")] static extern ulong clock_gettime_nsec_np(int clock);
        static double Worked() => clock_gettime_nsec_np(16)/1e6;

        // Main thread time of every update on a low straight flight over a place,
        // as the tiles come and go. Each update has a frame of its own, in which other
        // threads can work.
        public static System.Collections.IEnumerator Flight(Expedition game,int world,double x,double z,float speed,float length,Action<string> tell)
        {
            var stream=Stream(game);
            OceanWorld.World=world;
            var spent=new List<double>();
            var busy=new List<double>();
            var slow=new List<(double all,double worked,double tiles,float at)>();
            using var work=Unity.Profiling.ProfilerRecorder.StartNew(IslandStream.Tiles,4);
            var clock=new System.Diagnostics.Stopwatch();
            var velocity=new Vector3(speed*.8f,0,speed*.6f);
            int most=0;
            for(float s=-.6f*length;s<.4f*length;s+=speed/60)
            {
                double east=x+.8*s, north=z+.6*s;
                float altitude=Mathf.Max(0,OceanWorld.IntactHeight(world,east,north,30))+60;
                double worked=Worked();
                clock.Restart();
                stream.Update(east,north,altitude,Quaternion.identity,velocity);
                double took=clock.Elapsed.TotalMilliseconds;
                spent.Add(took);
                busy.Add(worked=Worked()-worked);
                yield return null;
                if(took>2 && spent.Count>150) slow.Add((took,worked,work.LastValue/1e6,s));
                most=Mathf.Max(most,stream.Standing);
            }
            // The first ring is loaded behind the menu or a cloud.
            spent.RemoveRange(0,Mathf.Min(150,spent.Count/3));
            busy.RemoveRange(0,Mathf.Min(150,busy.Count/3));
            int over=spent.FindAll(t=>t>2).Count, n=spent.Count;
            double sum=0;
            foreach(double t in spent) sum+=t;
            spent.Sort();
            busy.Sort();
            tell(FormattableString.Invariant($"{n} updates, {sum/n:F2} ms mean, {spent[n/2]:F2} middle, {spent[n*99/100]:F2} in the slowest hundredth, {spent[n-1]:F2} most, {over} over 2 ms. Of the processor {busy[n*99/100]:F2} and {busy[n-1]:F2} most, {busy.FindAll(t=>t>2).Count} over 2 ms. {most} tiles with rocks. Slowest: {string.Join(", ",slow.ConvertAll(q=>FormattableString.Invariant($"{q.all:F1} at {q.at:F0} m, {q.worked:F1} of it work, {q.tiles:F1} on tiles")))}"));
        }

        // Clearings in the tiles around a place, and what is left to do for the rocks.
        public static List<(double x,double z)> Openings(Expedition game,double x,double z)
        {
            var list=new List<(double,double)>();
            int i0=(int)Math.Floor(x/IslandStream.Side), j0=(int)Math.Floor(z/IslandStream.Side);
            for(int j=-3;j<=3;j++)
            for(int i=-3;i<=3;i++)
                if(Stream(game).Opening(i0+i,j0+j,out double east,out double north)) list.Add((east,north));
            return list;
        }
        public static void Settle(Expedition game) => Stream(game).Settle();

        static List<Vector3> Centres(Expedition game,int i,int j)
        {
            var blocks=new List<ShoreBuilder.Geometry.Block>();
            Stream(game).Sample(i,j,blocks);
            return blocks.ConvertAll(b=>b.centre);
        }

        // Hills of ore, their clearings, and a ship that came first.
        // Yields what was seen and whether it is right.
        public static IEnumerable<(bool,string)> Room(Expedition game)
        {
            const BindingFlags inner=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
            int side=IslandStream.Side, was=OceanWorld.World;
            var now=typeof(LandingSite).GetProperty("Current",inner);
            var before=now.GetValue(null);
            foreach(var (world,ore) in new[]{ (0,Matter.Copper),(1,Matter.RareEarth),(3,Matter.Iron) })
            {
                OceanWorld.World=world;
                string name=OceanWorld.Name(world)+" "+ore;
                if(!OreSurvey.Find(world,ore.ToString(),true,out var site)) { yield return (false,"no hill of "+name); continue; }
                now.SetValue(null,default(LandingSite));
                if(ore==Matter.Copper)
                {
                    yield return IslandStream.Undercut(site.x,site.z);
                    yield return IslandStream.UndercutBasalt(site.x,site.z,false);
                    yield return IslandStream.UndercutBasalt(site.x,site.z,true);
                }
                var open=Openings(game,site.x,site.z);
                int crowded=0, steep=0;
                foreach(var (x,z) in open)
                {
                    int i=(int)Math.Floor(x/side), j=(int)Math.Floor(z/side);
                    foreach(var block in Centres(game,i,j))
                        if((new Vector2(i*(float)side+block.x,j*(float)side+block.z)-new Vector2((float)x,(float)z)).magnitude<18) crowded++;
                    if(!OceanWorld.TryLand(x,z,out _,out var up) || up.y<.985f) steep++;
                }
                yield return (open.Count>=5 && crowded==0 && steep==0,$"{open.Count} of 49 tiles on a hill of {name} keep a clearing, {crowded} blocks stand in one and {steep} are steep");

                // Put a ship where the blocks stand closest.
                int a=0, b=0;
                var all=new List<Vector3>();
                int hollow=0, pieces=0;
                var whole=new List<ShoreBuilder.Geometry.Block>();
                for(int k=0;k<49;k++)
                {
                    whole.Clear();
                    Stream(game).Sample((int)Math.Floor(site.x/side)+k%7-3,(int)Math.Floor(site.z/side)+k/7-3,whole);
                    pieces+=whole.Count;
                    hollow+=whole.FindAll(block=>block.inward>0).Count;
                }
                for(int k=0;k<9;k++)
                {
                    int i=(int)Math.Floor(site.x/side)+k%3-1, j=(int)Math.Floor(site.z/side)+k/3-1;
                    var some=Centres(game,i,j);
                    if(some.Count>all.Count) (all,a,b)=(some,i,j);
                }
                yield return (pieces>100 && hollow==0,$"{hollow} of {pieces} blocks on a hill of {name} have a face turned inwards");
                if(all.Count<12) { yield return (false,"too few blocks on "+name); continue; }
                var spot=all[all.Count/2];
                double east=a*(double)side+spot.x, north=b*(double)side+spot.z;
                OceanWorld.TryLand(east,north,out float deck,out _);
                {
                    LandingSite.Recover(new Mooring{ World=world, East=east, North=north, Deck=deck, Pose=Quaternion.identity });
                    var left=Centres(game,a,b);
                    int inside=0, strange=0;
                    foreach(var p in left)
                    {
                        if(LandingSite.Clear(a*(double)side+p.x,b*(double)side+p.z,-.3f)) inside++;
                        if(!all.Contains(p)) strange++;
                    }
                    yield return (inside==0 && strange==0 && left.Count<all.Count,
                        $"a ship on {name} clears {all.Count-left.Count} of {all.Count} blocks, {inside} are left in its way and {strange} others moved");
                }
            }
            now.SetValue(null,before);
            OceanWorld.World=was;
        }

        // Dig through bodies of ore and into barren ground beside them. The hole, the
        // scanner and the bodies have to tell the same story at every metre.
        public static IEnumerable<(bool,string)> Holes()
        {
            double R=OceanWorld.Radius;
            int was=OceanWorld.World;
            var near=new List<Lode>();
            foreach(var (world,ore) in new[]{ (0,Matter.Quartz),(0,Matter.Copper),(1,Matter.Iron),(1,Matter.Uranium),(2,Matter.Nickel),(2,Matter.Zinc),(3,Matter.Chromite) })
            {
                OceanWorld.World=world;
                R=OceanWorld.Radius;
                ImpactField.Reset();
                var random=new System.Random(21);
                int holes=0, asked=0, bare=0, agreed=0, banks=0;
                for(int t=0;t<60000 && holes<12;t++)
                {
                    double x=(random.NextDouble()-.5)*2*R, z=(random.NextDouble()-.5)*2*Math.PI*R;
                    if(OceanWorld.IntactHeight(world,x,z,1000)<4) continue;
                    Strata.Near(world,x,z,600,near);
                    foreach(var lode in near.ToArray())
                    {
                        if(lode.ore!=ore || lode.show<=0 || holes>=12) continue;
                        var (ox,oz,y,thickness)=OreSurvey.Meet(world,lode,0);
                        if(thickness<.07f || y<6 || OceanWorld.SandAt(world,ox,oz).share>0) continue;
                        holes++;
                        ImpactField.Lay(world,new GroundStroke(GroundStroke.Op.Pit,world,ox,ImpactField.Wrap(oz),6,8,Vector2.up,5,1,1,5));
                        Strata.Near(world,ox,oz,20,near);
                        for(int k=0;k<120;k++)
                        {
                            double px=ox+(random.NextDouble()-.5)*24, pz=oz+(random.NextDouble()-.5)*24;
                            float shift=ImpactField.Sample(px,pz), floor=OceanWorld.IntactHeight(world,px,pz,0)+shift;
                            if(Strata.Sanded(world,px,pz)) continue;
                            var read=Strata.Identify(world,px,pz,floor,out _);
                            if(shift>.25f) { banks++; if(read==Matter.Air) agreed++; asked++; continue; }
                            var truth=Matter.Air;
                            float depth=Mathf.Max(.1f,.1f-shift);
                            foreach(var body in near)
                                if(body.Holds(new float3((float)(px-body.x),floor-.1f-body.y,(float)ImpactField.Wrap(pz-body.z)),depth) &&
                                    (truth==Matter.Air || Ore.Of(body.ore).Bare>=Ore.Of(truth).Bare)) truth=body.ore;
                            asked++;
                            if(truth!=Matter.Air) bare++;
                            if(read==truth || truth==Matter.Air && read is Matter.Rock or Matter.Titanium) agreed++;
                        }
                    }
                }
                ImpactField.Reset();
                yield return (holes>5 && bare>0 && bare<asked && agreed==asked,
                    $"{holes} holes through {ore} on {OceanWorld.Name(world)} show ore at {bare} of {asked} points, spoil at {banks}, and the scanner agrees at {agreed}");
            }
            OceanWorld.World=was;
        }

        public static List<Result> Stand(Expedition game,int sites)
        {
            double R=OceanWorld.Radius;
            var stream=Stream(game);
            int side=IslandStream.Side, was=OceanWorld.World;
            var results=new List<Result>();
            var near=new List<Lode>(); var here=new List<Lode>();
            var blocks=new List<ShoreBuilder.Geometry.Block>();
            foreach(var (world,ore,main) in new[]{ (0,Matter.Quartz,false),(0,Matter.Copper,false),(0,Matter.Copper,true),(0,Matter.Gold,false),(1,Matter.Iron,false),(1,Matter.Iron,true),
                (1,Matter.RareEarth,true),(2,Matter.Zinc,false),(2,Matter.Zinc,true),(2,Matter.Tin,false),(3,Matter.Iron,false),(3,Matter.Lithium,false),(3,Matter.Quartz,false),(3,Matter.Silver,false) })
            {
                OceanWorld.World=world;
                R=OceanWorld.Radius;
                var random=new System.Random(8);
                var sum=new Result { ore=OceanWorld.Name(world)+" "+ore+(main?" main":"") };
                for(int t=0;t<60000 && sum.outcrops<sites;t++)
                {
                    double x=(random.NextDouble()-.5)*2*R, z=(random.NextDouble()-.5)*2*Math.PI*R;
                    if(OceanWorld.IntactHeight(world,x,z,1000)<4) continue;
                    Strata.Near(world,x,z,600,near);
                    foreach(var lode in near)
                    {
                        if(lode.ore!=ore || lode.show<=0 || (lode.reach>200 || lode.half>45)!=main || sum.outcrops>=sites) continue;
                        var (ox,oz,_,thickness)=OreSurvey.Meet(world,lode,lode.form==Form.Sheet?(float)(random.NextDouble()*1.2-.6)*lode.reach:0);
                        if(thickness<.07f) continue;
                        int i=(int)Math.Floor(ox/side), j=(int)Math.Floor(oz/side);
                        blocks.Clear();
                        if(!stream.Sample(i,j,blocks)) continue;
                        sum.outcrops++;
                        Strata.Near(world,(i+.5)*side,(j+.5)*side,side*.75f,here);
                        foreach(var block in blocks)
                        {
                            float gap=1e9f;
                            double bx=i*(double)side+block.centre.x, bz=j*(double)side+block.centre.z;
                            float y=OceanWorld.IntactHeight(world,bx,bz,0)-1;
                            bool rooted=false;
                            foreach(var body in here)
                            {
                                // Rooted blocks keep the body's bedding even when an ore
                                // without a smelting use is tagged as ordinary rock.
                                if(ShoreBuilder.Geometry.Fold(((Vector3)body.Bands).normalized)!=block.bedding) continue;
                                var mineral=Smelt.Uses(body.ore)?body.ore:Matter.Rock;
                                if((int)mineral!=block.ore) continue;
                                rooted=true;
                                gap=Mathf.Min(gap,body.Gap(new float3((float)(bx-body.x),y-body.y,(float)(bz-body.z))));
                            }
                            // Loose stones lie anywhere down the slope, but they lie.
                            if(!rooted || block.ore==(int)Matter.Meteorite)
                            {
                                sum.stones++;
                                if(block.low>.03f) sum.adrift++;
                                continue;
                            }
                            sum.blocks++;
                            sum.worst=Mathf.Max(sum.worst,block.hang);
                            if(block.hang>.05f) sum.hanging++;
                            if(gap>3.2f) sum.strays++;
                        }
                    }
                }
                results.Add(sum);
            }
            OceanWorld.World=was;
            return results;
        }
    }
}
#endif

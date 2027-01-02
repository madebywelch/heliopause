using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using static Heliopause.OceanWorld;

// The checks compile into the editor assembly and look at bounds and lists.
[assembly: InternalsVisibleTo("Assembly-CSharp-Editor")]

namespace Heliopause
{
    // Every change to every world, in the one order its owner gave them. A
    // place that nobody has touched has no entry here and costs nothing.
    // Whatever is decided here follows from that order and from the shape that
    // each stroke comes to rest in. Two seconds of sliding earth are a picture,
    // so a guest who gets the list at once ends up on the same ground.
    [AutoStaticsCleanup]
    public static partial class GroundLedger
    {
        internal const int Chunk=8;
        // A cut this close under the surface hands the four metre square above
        // it to the volume. The margin keeps the border on untouched ground.
        const float Lid=2.2f;
        const float Sight=15;
        internal const float Slide=2;
        // A block thins its list each time this many strokes have come in.
        internal const int Batch=24;
        const int Busy=8;
        // The new ground can be seen and stood on. A hull that has moved the land
        // under a pit is told apart, since the tiles around it change as well.
        public static event Action<int,double,double,float> Published;
        internal static event Action<int,double,double,float> Moved;

        // One chunk column with everything that can be seen from inside it.
        // Jobs count themselves in, since a change can replace it meanwhile.
        internal sealed class Plot
        {
            internal GroundField field;
            internal int readers;
            internal int beat;      // Of the server, when somebody last asked for it
        }

        // Four metres of the world and the strokes that still shape them.
        internal sealed class Block
        {
            internal int[] kept=Array.Empty<int>();
            internal int[] born;                    // As GroundField.voids, by number in the list of the world
            internal readonly List<int> fresh=new();
            internal Thinner work;
            internal int Load => kept.Length+fresh.Count;
        }

        internal sealed class Thinner
        {
            internal GroundThinning job;
            internal JobHandle handle;
            internal int[] ids;
        }

        // Coverage only grows. Travel can walk a fixed prefix over several
        // frames while new cuts append keys for the following batch.
        internal sealed class Coverage
        {
            readonly HashSet<int3> keys=new();
            readonly List<int3> order=new();
            internal int Count => order.Count;
            internal int3 this[int index] => order[index];
            internal bool Contains(int3 key) => keys.Contains(key);
            public List<int3>.Enumerator GetEnumerator() => order.GetEnumerator();
            internal bool Add(int3 key)
            {
                if(!keys.Add(key)) return false;
                order.Add(key);
                return true;
            }
        }

        internal sealed class World
        {
            internal readonly History<GroundChange> log;
            internal readonly Squares collected,pickedTiles,index,open;
            internal readonly History<GroundOp> ops;
            internal readonly History<float> born;
            internal readonly Regions regions;
            internal readonly Past past;            // Null where the journal pages everything
            internal World(GroundJournal journal=null)
            {
                if(journal==null) past=new();
                log=new(journal,past,past==null?null:past.Change);
                ops=new(journal,past,past==null?null:past.Op,past==null?null:(id,op) => past.Put(id,op));
                born=new(journal,past,_ => float.NegativeInfinity);
                if(journal!=null) regions=new(journal);
                collected=new(regions,1);
                pickedTiles=new(regions,2);
                index=new(regions,3);
                open=new(regions,4);
            }
            // What hands are working on right now, at the end of the list and in
            // no log. Everybody else hears of it when it is done.
            internal readonly List<GroundChange> live=new();
            internal readonly Dictionary<int3,Block> blocks=new();
            internal readonly Dictionary<(int x,int z),List<(int y,Block block)>> columns=new();
            internal readonly HashSet<int3> crowded=new();
            internal readonly Dictionary<(int x,int z),List<int>> heaps=new();
            internal readonly Dictionary<(int x,int z),GroundNode> nodes=new();
            // What hulls have done to the land, a metre lattice for each chunk
            // column. Null where nothing struck.
            internal readonly Dictionary<(int x,int z),float[]> craters=new();
            internal readonly Dictionary<(int x,int z),Plot> plots=new();
            internal readonly Coverage chunks=new();
            internal readonly HashSet<(double,double)> mouths=new();
            internal readonly List<LavaTubes.Cave> tubes=new();
            internal (LavaTubes.Cave cave,int strokes) clear; // Strokes already checked for cave visibility
            internal LavaTubes.Cave next;           // The one whose lattice is being looked at, and how much of it
            internal int seen;
            internal HashSet<int3> dirty=new();
            // Fresh banks and the chunks they are still sliding through.
            internal readonly List<(int id,HashSet<int3> chunks)> sliding=new();
            // One bit for each quarter metre of an open chunk column: where the
            // surface has moved, then where nothing at all has changed. A stale
            // column waits for a survey after this many strokes.
            internal readonly Dictionary<(int x,int z),uint[]> survey=new();
            internal readonly Dictionary<(int x,int z),int> stale=new();
            // What has changed since the last time the ground was published.
            internal List<(double x,double z,float reach,bool crash,bool step)> news=new();
            internal int[] slot=Array.Empty<int>(), turn=Array.Empty<int>();
            internal int turns, warmed, shown;      // Strokes that can be seen and stood on
            internal int changes;                   // Strokes of tools and of hulls, to date a survey
        }

        [NoAutoStaticsCleanup] static readonly Dictionary<(int world,uint seed),World> worlds=new();
        [NoAutoStaticsCleanup] internal static readonly List<Plot> Retired=new();
        [NoAutoStaticsCleanup] static readonly List<int3> done=new();

        internal static World Current => For(OceanWorld.World);
        internal static World For(int world) => worlds.Count>0 && worlds.TryGetValue((world,Seed(world)),out var w)?w:null;
        static World Make(int planet)
        {
            if(!worlds.TryGetValue((planet,Seed(planet)),out var world)) worlds.Add((planet,Seed(planet)),world=new World(GroundLog.Order.File));
            return world;
        }
        public static int Count => Current?.log.Count??0;
        internal static IReadOnlyList<GroundChange> Log(int world) => For(world)?.log;

        internal static string ResidentHistory()
        {
            int log=0,ops=0,born=0,news=0,links=0,slots=0,blocks=0,plots=0;
            long past=0;
            foreach(var world in worlds.Values)
            {
                log+=world.log.Resident;
                ops+=world.ops.Resident;
                born+=world.born.Resident;
                news+=world.news.Count;
                links+=world.regions?.Resident??0;
                slots+=world.slot.Length+world.turn.Length;
                past+=world.past?.Bytes??0;
                blocks+=world.blocks.Count;
                plots+=world.plots.Count;
            }
            return $"log={log} ops={ops} born={born} news={news} links={links} slot/turn={slots} blocks={blocks} plots={plots} past bytes={past}";
        }

        static int Cell(double v,int size) => (int)Math.Floor(v/size);

        public static void Reset() => GroundLog.Reset();

        internal static void Clear()
        {
            GroundJudge.Reset();
            foreach(var world in worlds.Values)
            {
                foreach(var key in world.crowded) Drop(world.blocks[key]);
                foreach(var plot in world.plots.Values) Retired.Add(plot);
            }
            var keys=new List<(int world,uint seed)>(worlds.Keys);
            worlds.Clear();
            foreach(var key in keys) Published?.Invoke(key.world,0,0,float.PositiveInfinity);
        }

        // Freeze one retaining face into a new mound. Only a line wholly
        // outside a solid edge qualifies. Pouring under a deck can still lift it.
        internal static GroundChange Retain(int world,in GroundChange change)
        {
            if(!change.Fine || change.Kind!=GroundKind.Fill || change.Form==GroundForm.Lump ||
                change.Added!=Matter.Spoil || Homes.Ledger==null) return change;
            var run=change.Run;
            float half=HomeShape.Cell*.5f, best=float.PositiveInfinity;
            float wide=change.Radius+change.Crest+.4f;
            float bottom=change.Y+math.min(0,run.y)-change.Radius*math.tan(GroundField.Heap)-GroundField.Bury;
            float top=change.Y+math.max(0,run.y)+GroundField.Swell;
            var result=change;
            foreach(var site in Homes.Ledger.Sites)
            {
                if(site.Anchor.World!=world) continue;
                var a=site.Local(change.X,change.Z);
                if(math.max(math.abs(a.x),math.abs(a.y))>HomeShape.Cell*HomeShape.Decks+wide+math.length(run.xz)) continue;
                var b=site.Local(change.X+run.x,change.Z+run.z);
                foreach(var panel in site.Parts.Values)
                {
                    if(panel.Kind is not (HomeKind.Wall or HomeKind.Window or HomeKind.FieldWall) ||
                        panel.Framed || panel.Condition==PanelCondition.Torn) continue;
                    var centre=HomeShape.Centre(panel.Key);
                    float floor=site.Anchor.Level+centre.y;
                    if(top<floor || bottom>floor+HomeShape.Pitch) continue;
                    bool west=HomeShape.Slot(panel.Key)==HomeShape.West;
                    float start=west?a.x-centre.x:a.y-centre.z, end=west?b.x-centre.x:b.y-centre.z;
                    if(start*end<0 || math.min(math.abs(start),math.abs(end))>wide) continue;
                    int outside=start+end>=0?0:1;
                    if(!HomeShape.Beside(panel.Key,1-outside,out var inside) || !site.Parts.ContainsKey(inside) ||
                        HomeShape.Beside(panel.Key,outside,out var other) && site.Parts.ContainsKey(other)) continue;
                    float u=west?a.y-centre.z:a.x-centre.x, v=west?b.y-centre.z:b.x-centre.x;
                    float gap=math.max(0,math.abs(u+v)*.5f-half);
                    if(gap>wide+math.abs(u-v)*.5f) continue;
                    float distance=math.abs(start+end)*.5f;
                    float score=distance*distance+gap*gap;
                    if(score>=best) continue;
                    best=score;
                    result=change.Against(site.Anchor.Heading+(west?90:0)+outside*180,distance);
                }
            }
            return result;
        }

        // The owner of the ground adds a stroke that has passed GroundJudge.
        // For anybody else it is a wish. It goes to the owner and returns as
        // part of the list, so a refused stroke never flickers into view.
        public static bool Submit(in GroundChange change) => Submit(OceanWorld.World,change);
        internal static bool Submit(int world,in GroundChange change)
        {
            if(!change.On(world)) return false;
            if(GroundLog.Guest) return GroundLog.Network.Propose(world,change);
            return Commit(world,Retain(world,change));
        }

        internal static bool Commit(int world,in GroundChange change)
        {
            if(GroundLog.Full || GroundLog.Guest || !change.On(world)) return false;
            GroundLog.Take(new GroundRecord(world,change));
            return true;
        }

        // Replay and live play take this same path. It never decides anything.
        internal static void Apply(int planet,in GroundChange change,bool settled=false)
        {
            var world=Make(planet);
            if(change.Block)
            {
                world.collected.Add((change.East,change.North));
                world.pickedTiles.Add((Cell(change.X,IslandStream.Side),Cell(change.Z,IslandStream.Side)));
                if(planet==OceanWorld.World && GroundLog.Order.rebuilding?.world!=world) GroundJudge.Islands?.Picked(change.X,change.Z);
                return;
            }
            if(world.live.Count==0) { Enter(planet,world,change,settled); return; }
            // A stroke that this pilot can see already has only to be written down.
            for(int i=0;i<world.live.Count;i++)
            {
                if(!world.live[i].Same(change)) continue;
                // Sand has stood as long as the hand was on it. Now it runs.
                if(i==0 && !change.Slides && change.Wall==world.live[i].Wall) { Keep(world,change); return; }
                Lift(world,i,false);
                break;
            }
            var held=Lift(planet);
            Enter(planet,world,change,settled);
            Show(planet,held);
        }

        static void Enter(int planet,World world,in GroundChange change,bool settled,bool live=false)
        {
            int id=world.ops.Count;
            world.changes++;
            var op=Shape(planet,world,change,id,live);
            op.live=live;
            if(live) world.live.Add(change); else world.log.Add(change);
            world.ops.Add(op);
            world.born.Add(world.regions!=null || settled || op.side<=0?float.NegativeInfinity:Time.time);
            if(world.regions!=null) world.regions.Index(id,op);
            else foreach(var key in Blocks(op)) Enter(world,id,key);
            op.Reach(out var low,out var high);
            float reach=math.max(math.cmax(math.abs(low.xz)),math.cmax(math.abs(high.xz)));
            int x0=Cell(op.x-reach-Sight,Chunk), x1=Cell(op.x+reach+Sight,Chunk);
            int z0=Cell(op.z-reach-Sight,Chunk), z1=Cell(op.z+reach+Sight,Chunk);
            for(int i=x0;i<=x1;i++)
            for(int j=z0;j<=z1;j++)
            {
                world.index.Add((i,j));
                Refresh(world,i,j);
            }
            if(world.regions==null && op.kind==GroundKind.Fill && !live) Remember(world,id,op);
            var woken=new HashSet<int3>();
            Uncover(planet,world,op,woken);
            if(!float.IsNegativeInfinity(world.born[id])) world.sliding.Add((id,woken));
            if(!live && world.regions==null) world.news.Add((op.x,op.z,reach,false,false));
        }

        // A hull has moved the land that pits, tunnels and heaps were cut from.
        // Every stroke near it is measured again against the new land, in the
        // old order: how far its bank slides, which strokes shape a block and
        // which squares lie open. That keeps what is known a matter of the order
        // alone. Without a new stroke only the hull in the hole is another one. A
        // step on its way out moves the land and waits with the rest for the last.
        internal static void Struck(int planet,double x,double z,float reach,bool fresh,bool step=false)
        {
            if(For(planet) is not World world || float.IsInfinity(reach)) return;
            var held=Lift(planet);
            Strike(planet,world,x,z,reach,fresh,step);
            Show(planet,held);
        }

        static void Strike(int planet,World world,double x,double z,float reach,bool fresh,bool step)
        {
            bool Beside(double cx,double cz,float half) => Math.Abs(cx-x)<reach+half &&
                Math.Abs(Math.IEEERemainder(cz-z,2*Math.PI*RadiusOf(planet)))<reach+half;
            if(fresh)
            {
                world.changes++;
                // Only turned ground shows whether it is rock.
                if(ImpactField.Strokes(planet)==1) world.nodes.Clear();
                List<(int x,int z)> stale=null;
                foreach(var key in world.craters.Keys)
                    if(Beside((key.x+.5)*Chunk,(key.z+.5)*Chunk,Chunk)) (stale??=new()).Add(key);
                if(stale!=null) foreach(var key in stale) world.craters.Remove(key);
                var near=new List<int>();
                if(!step) foreach(int id in Around(planet,world,x,z,reach+Longest))
                {
                    var op=world.ops[id];
                    op.Reach(out var low,out var high);
                    var half=(high.xz-low.xz)*.5f;
                    if(Beside(op.x+low.x+half.x,op.z+low.z+half.y,math.cmax(half)+GroundField.Block+1)) near.Add(id);
                }
                if(near.Count>0) Relay(planet,world,near);
            }
            foreach(var key in new List<(int x,int z)>(world.plots.Keys))
                if(Beside((key.x+.5)*Chunk,(key.z+.5)*Chunk,Chunk+Sight)) Refresh(world,key.x,key.z);
            foreach(var cave in world.tubes)
                if(fresh && !step && Beside(cave.tube.x,cave.tube.z,LavaSeek.Reach)) Vent(planet,world,cave);
            bool any=false;
            foreach(var key in world.chunks)
            {
                if(!Beside((key.x+.5)*Chunk,(key.z+.5)*Chunk,Chunk)) continue;
                world.dirty.Add(key);
                any=true;
            }
            if(any) world.news.Add((x,z,reach,true,step));
        }

        static void Relay(int planet,World world,List<int> near)
        {
            var renew=new HashSet<int3>();
            foreach(int id in near)
            {
                var old=world.ops[id];
                var op=Shape(planet,world,world.log[id],id);
                // Bounds only ever grow. A heap that it once met may be part of
                // a larger one by now.
                if(old.side>0)
                {
                    op.loose=op.side>0?math.min(op.loose,old.loose):old.loose;
                    op.top=op.side>0?math.max(op.top,old.top):old.top;
                    op.side=math.max(op.side,old.side);
                }
                world.ops[id]=op;
                if(world.regions!=null)
                {
                    if(op.side>old.side) world.regions.Index(id,op);
                }
                else foreach(var key in Blocks(op)) renew.Add(key);
            }
            foreach(var key in renew)
            {
                var block=Open(world,key);
                Drop(block);
                block.kept=Array.Empty<int>();
                block.born=null;
                block.fresh.Clear();
                world.crowded.Remove(key);
            }
            int3 least=int.MaxValue, most=int.MinValue;
            foreach(var key in renew) (least,most)=(math.min(least,key),math.max(most,key));
            const int size=GroundField.Block;
            var wide=most-least+3;
            if(renew.Count>0) foreach(int id in Around(planet,world,(least.x+most.x+1)*.5*size,(least.z+most.z+1)*.5*size,
                math.max(wide.x,wide.z)*.5*size+Longest))
            {
                var op=world.ops[id];
                op.Reach(out var low,out var high);
                if(op.x+high.x<(least.x-1.0)*size || op.x+low.x>(most.x+2.0)*size || op.z+high.z<(least.z-1.0)*size ||
                    op.z+low.z>(most.z+2.0)*size) continue;
                foreach(var key in Blocks(op)) if(renew.Contains(key)) Enter(world,id,key);
            }
            var woken=new HashSet<int3>();
            foreach(int id in near)
            {
                Uncover(planet,world,world.ops[id],woken);
                world.ops[id].Reach(out var low,out var high);
                var op=world.ops[id];
                for(int i=Cell(op.x+low.x,Chunk);i<=Cell(op.x+high.x,Chunk);i++)
                for(int k=Cell(op.z+low.z,Chunk);k<=Cell(op.z+high.z,Chunk);k++)
                {
                    if(!world.survey.TryGetValue((i,k),out var bits)) continue;
                    Array.Clear(bits,32,32);
                    world.stale[(i,k)]=world.changes;
                }
            }
        }

        // Every four metre block that has to know a stroke, the lowest first.
        static IEnumerable<int3> Blocks(GroundOp op)
        {
            for(int bank=0;bank<(op.side>0?2:1);bank++)
            {
                var (low,high)=(op.low,op.high);
                if(bank==1) op.Bank(out low,out high);
                const int size=GroundField.Block;
                const float near=GroundField.Near;
                for(int i=Cell(op.x+low.x-near,size);i<=Cell(op.x+high.x+near,size);i++)
                for(int k=Cell(op.z+low.z-near,size);k<=Cell(op.z+high.z+near,size);k++)
                for(int j=Cell(op.y+low.y-near,size);j<=Cell(op.y+high.y+near,size);j++) yield return new int3(i,j,k);
            }
        }

        static Block Open(World world,int3 key)
        {
            if(world.blocks.TryGetValue(key,out var block)) return block;
            world.blocks.Add(key,block=new Block());
            if(!world.columns.TryGetValue((key.x,key.z),out var column)) world.columns.Add((key.x,key.z),column=new());
            column.Add((key.y,block));
            return block;
        }

        static void Enter(World world,int id,int3 key)
        {
            var block=Open(world,key);
            if(block.fresh.Count>0 && block.fresh[^1]==id) return;
            block.fresh.Add(id);
            if(block.fresh.Count>=Batch) world.crowded.Add(key);
        }

        // Later digging has to know where it can meet poured earth. A heap that
        // has grown takes the place of the smaller one inside it.
        static void Remember(World world,int id,in GroundOp op)
        {
            for(int i=Cell(op.x+op.low.x,Chunk);i<=Cell(op.x+op.high.x,Chunk);i++)
            for(int j=Cell(op.z+op.low.z,Chunk);j<=Cell(op.z+op.high.z,Chunk);j++)
            {
                if(!world.heaps.TryGetValue((i,j),out var ids)) world.heaps.Add((i,j),ids=new List<int>());
                Remember(world,id,op,ids);
            }
        }

        static void Remember(World world,int id,in GroundOp op,List<int> ids)
        {
            for(int n=ids.Count-1;n>=0;n--)
            {
                var old=world.ops[ids[n]];
                var shift=new float3((float)(old.x-op.x),old.y-op.y,(float)(old.z-op.z));
                if(math.all(shift+old.low>=op.low) && math.all(shift+old.high<=op.high)) ids.RemoveAt(n);
            }
            ids.Add(id);
        }

        // The middle of the heap that a pour lands on, or the place itself.
        internal static (double x,double z) Axis(int planet,in GroundChange pour)
        {
            var world=For(planet);
            if(world==null || math.lengthsq(pour.Run)>0 ||
                !Heaps(world,Cell(pour.X,Chunk),Cell(pour.Z,Chunk),out var ids)) return (pour.X,pour.Z);
            for(int n=ids.Count-1;n>=0;n--)
            {
                var heap=world.ops[ids[n]];
                double dx=heap.x-pour.X, dz=heap.z-pour.Z;
                if(math.lengthsq(heap.run)==0 && dx*dx+dz*dz<.36*heap.radius*heap.radius &&
                    math.abs(heap.y-pour.Y)<heap.radius) return (heap.x,heap.z);
            }
            return (pour.X,pour.Z);
        }

        internal static GroundOp Shape(int planet,in GroundChange change) => Shape(planet,Make(planet),change,int.MaxValue);

        static GroundOp Shape(int planet,World world,in GroundChange change,int id,bool live=false,bool snapshot=false)
        {
            var op=Form(change);
            if(op.kind==GroundKind.Fill && change.Added!=Matter.Spoil)
            {
                var tint=CrashPlume.CutTint(planet,change.X,change.Z,change.Added);
                op.tint=(half4)new float4(tint.r,tint.g,tint.b,1);
            }
            if(!snapshot && (op.fine ? op.sand && !live : op.kind==GroundKind.Dig)) Loosen(planet,world,ref op,op.radius+.35f,id);
            return op;
        }

        // All of a shape that the stroke says by itself.
        internal static GroundOp Form(in GroundChange change)
        {
            var op=new GroundOp { x=change.X, y=change.Y, z=change.Z, run=change.Run, radius=change.Radius,
                kind=change.Kind, filter=change.Filter, sand=change.Slides, level=change.Level, settle=1, fine=change.Fine, form=change.Form, crest=change.Crest, wall=change.Plane };
            if(op.fine)
            {
                Bounds(ref op);
                return op;
            }
            if(op.kind==GroundKind.Fill)
            {
                // The clods and the blunt tip stay inside this margin.
                float depth=op.radius*math.tan(GroundField.Heap)+GroundField.Bury, wide=op.radius+GroundField.Bury/math.tan(GroundField.Heap)+.4f;
                op.low=math.min(0,op.run)-new float3(wide,depth+.1f,wide);
                op.high=math.max(0,op.run)+new float3(wide,.2f,wide);
                return op;
            }
            float pad=op.radius+.35f;
            op.low=math.min(0,op.run)-pad;
            op.high=math.max(0,op.run)+pad;
            return op;
        }

        // A bore in rock moves nothing but itself. One that reaches the loose
        // layer, or earth that was poured before, lets the bank above it slump.
        // Only the seed and the strokes before this one go in here.
        static void Loosen(int planet,World world,ref GroundOp op,float pad,int id)
        {
            float deep=op.y+math.min(0,op.run.y), shallow=op.y+math.max(0,op.run.y);
            float side=pad;
            // Sand comes down from far up the flank of a dune, so its bank takes
            // more steps to find its upper end.
            for(int pass=0;pass<(op.sand?12:3);pass++)
            {
                float top=float.MinValue, rock=float.MaxValue;
                int left=Cell(op.x+math.min(0,op.run.x)-side,Spacing), right=Cell(op.x+math.max(0,op.run.x)+side,Spacing)+1;
                int back=Cell(op.z+math.min(0,op.run.z)-side,Spacing), front=Cell(op.z+math.max(0,op.run.z)+side,Spacing)+1;
                for(int i=left;i<=right;i++)
                for(int j=back;j<=front;j++)
                {
                    var node=Node(planet,world,i,j);
                    top=math.max(top,node.height);
                    rock=math.min(rock,node.height-node.soil);
                }
                var (sunk,raised)=Moves(planet,world,left*Spacing,back*Spacing,(right-left)*Spacing+1,(front-back)*Spacing+1);
                top+=raised;
                rock+=sunk;
                float roof=op.Trench?op.Roof:op.radius;
                if(shallow+roof<rock) break;
                Slump(ref op,math.max(deep,rock-roof),top+.6f,op.sand?GroundField.Heap:GroundField.Bank);
                if(op.side<=side) break;
                side=op.side;
            }
            const float widest=8;
            for(int i=Cell(op.x+math.min(0,op.run.x)-widest,Chunk);i<=Cell(op.x+math.max(0,op.run.x)+widest,Chunk);i++)
            for(int j=Cell(op.z+math.min(0,op.run.z)-widest,Chunk);j<=Cell(op.z+math.max(0,op.run.z)+widest,Chunk);j++)
            {
                if(!Heaps(world,i,j,out var ids)) continue;
                foreach(int n in ids)
                {
                    if(n>=id) continue;
                    var heap=world.ops[n];
                    float crest=heap.y+heap.high.y, foot=heap.y+heap.low.y;
                    if(crest<deep-op.radius || foot>shallow+2*widest) continue;
                    float reach=math.min(widest,op.radius/math.sin(GroundField.Heap)+math.max(0,crest-deep)/math.tan(GroundField.Heap)+.3f);
                    float2 centre=new((float)(heap.x-op.x),(float)(heap.z-op.z));
                    if(math.any(centre+heap.low.xz>math.max(0,op.run.xz)+reach) || math.any(centre+heap.high.xz<math.min(0,op.run.xz)-reach)) continue;
                    Slump(ref op,math.max(deep,foot-op.radius),crest,GroundField.Heap);
                }
            }
        }

        // Everything that the terrain tool can touch with a stroke.
        static void Bounds(ref GroundOp op)
        {
            float wide=op.radius+.16f, low=wide, high=wide;
            if(op.kind==GroundKind.Dig)
            {
                if(op.form==GroundForm.Passage) (low,high)=(.12f,GroundField.Tall*op.radius+.16f);
                if(op.form==GroundForm.Ramp)
                {
                    float slant=math.abs(GroundField.Slope(op.crest))*wide;
                    (low,high)=(.12f+slant,GroundField.Tall*op.radius+.16f+slant);
                }
                if(op.form==GroundForm.Plane)
                {
                    wide=op.radius+GroundField.Over*GroundField.Lean+.1f;
                    float slant=op.crest>0?math.abs(GroundField.Slope(op.crest))*wide:0;
                    (low,high)=(.1f+slant,GroundField.Over+.1f+slant);
                }
            }
            else if(op.form!=GroundForm.Lump)
            {
                // A round crest lies outside the cone through its top.
                wide=.3f+(op.form==GroundForm.Pad?op.radius+op.crest:math.sqrt(op.radius*(op.radius+2*op.crest)));
                low=op.radius*math.tan(GroundField.Heap)+GroundField.Bury+.1f;
                high=.2f;
            }
            op.low=math.min(0,op.run)-new float3(wide,low,wide);
            op.high=math.max(0,op.run)+new float3(wide,high,wide);
        }

        static void Slump(ref GroundOp op,float from,float top,float angle)
        {
            float side=math.min(op.fine?GroundField.Far:30,op.radius/math.sin(angle)+math.max(0,top-from)/math.tan(angle)+.3f);
            float loose=from-op.radius-op.y;
            op.loose=op.side>0?math.min(op.loose,loose):loose;
            op.top=op.side>0?math.max(op.top,top-op.y):top-op.y;
            op.side=math.max(op.side,side);
        }

        static void Wake(World world,HashSet<int3> woken,double x0,float y0,double z0,double x1,float y1,double z1)
        {
            if(world.regions!=null) return;
            const float rim=.5f;
            for(int i=Cell(x0-rim,Chunk);i<=Cell(x1+rim,Chunk);i++)
            for(int k=Cell(z0-rim,Chunk);k<=Cell(z1+rim,Chunk);k++)
            for(int j=Cell(y0-rim,Chunk);j<=Cell(y1+rim,Chunk);j++)
            {
                var key=new int3(i,j,k);
                world.chunks.Add(key);
                world.dirty.Add(key);
                woken?.Add(key);
            }
        }

        // Hand the squares above a stroke to the volume and wake every chunk
        // whose surface it can have changed.
        static void Uncover(int planet,World world,in GroundOp op,HashSet<int3> woken)
        {
            Wake(world,woken,op.x+op.low.x,op.y+op.low.y,op.z+op.low.z,op.x+op.high.x,op.y+op.high.y,op.z+op.high.z);
            op.Reach(out var low,out var high);
            int left=Cell(op.x+low.x-1,Spacing), back=Cell(op.z+low.z-1,Spacing);
            int side=math.max(Cell(op.x+high.x+1,Spacing)-left,Cell(op.z+high.z+1,Spacing)-back)+2;
            // The turf above, without any of the lists: only this stroke counts.
            using var nodes=new NativeArray<GroundNode>(side*side,Allocator.TempJob);
            using var near=new NativeArray<float>((side-1)*(side-1),Allocator.TempJob);
            using var none=new NativeArray<int>(0,Allocator.TempJob);
            using var ops=new NativeArray<GroundOp>(0,Allocator.TempJob);
            using var empty=new NativeArray<Lode>(0,Allocator.TempJob);
            using var blocks=new NativeArray<int3>(0,Allocator.TempJob);
            var turf=nodes;
            float bottom=float.MaxValue;
            for(int n=0;n<nodes.Length;n++)
            {
                turf[n]=Node(planet,world,left+n%side,back+n/side);
                bottom=math.min(bottom,turf[n].height);
            }
            // Far below the turf it opens nothing. A later crater asks again.
            int row=(side-1)*Spacing+1;
            var (sunk,_)=Moves(planet,world,left*Spacing,back*Spacing,row,row);
            if(op.side<=0 && op.y+op.high.y+Lid<bottom+sunk) return;
            var field=new GroundField { x=left, z=back, side=side, nodes=nodes, ids=none, voids=none, ops=ops, lodes=empty, blocks=blocks };
            using var scars=Scars(planet,world,left*Spacing,back*Spacing,row,Allocator.TempJob,ref field);
            new GroundField.Lids { field=field, op=op, near=near }.Run();
            for(int n=0;n<near.Length;n++)
            {
                if(near[n]>Lid) continue;
                int i=left+n%(side-1), j=back+n/(side-1);
                double x=i*(double)Spacing, z=j*(double)Spacing;
                float lowest=float.MaxValue, highest=float.MinValue;
                // A crater has its own shape between the corners.
                int step=scars.Length>0?1:Spacing;
                for(int a=0;a<=Spacing;a+=step)
                for(int b=0;b<=Spacing;b+=step)
                {
                    float now=field.At(x+a,z+b).height;
                    lowest=math.min(lowest,now);
                    highest=math.max(highest,now);
                }
                world.open.Add((i,j));
                if(op.side>0) lowest=math.min(lowest,op.y+op.loose);
                if(op.kind==GroundKind.Fill) highest=math.max(highest,op.y+op.high.y);
                Wake(world,woken,x,lowest,z,x+Spacing,highest,z+Spacing);
                Doubt(world,Cell(x,Chunk),Cell(z,Chunk),op.x+low.x,op.x+high.x,op.z+low.z,op.z+high.z);
            }
        }

        // Within the bounds of a new stroke nothing is known until the next
        // survey. Around it the last one still holds.
        static void Doubt(World world,int i,int j,double x0,double x1,double z0,double z1)
        {
            if(world.regions!=null) return;
            if(!world.survey.TryGetValue((i,j),out var bits))
            {
                world.survey.Add((i,j),bits=new uint[64]);
                for(int n=32;n<64;n++) bits[n]=~0u;
            }
            else if(world.stale.TryGetValue((i,j),out int known) && known==world.changes) return;
            world.stale[(i,j)]=world.changes;
            for(int b=0;b<32;b++)
            {
                double z=j*(double)Chunk+(b+.5)*.25;
                if(z<z0-.4 || z>z1+.4) continue;
                for(int a=0;a<32;a++)
                {
                    double x=i*(double)Chunk+(a+.5)*.25;
                    if(x>=x0-.4 && x<=x1+.4) bits[32+b]&=~(1u<<a);
                }
            }
        }

        static float[] Crater(int planet,World world,int i,int j)
        {
            if(world.craters.TryGetValue((i,j),out var moved)) return moved;
            double x=i*(double)Chunk, z=j*(double)Chunk;
            if(ImpactField.Intersects(planet,x-1,z-1,x+Chunk,z+Chunk))
            {
                moved=new float[Chunk*Chunk];
                for(int n=0;n<moved.Length;n++) moved[n]=ImpactField.Sample(planet,x+n%Chunk,z+n/Chunk);
            }
            if(world.craters.Count>20000) world.craters.Clear();
            world.craters.Add((i,j),moved);
            return moved;
        }

        // How far hulls have lowered and raised the land in a rectangle, in whole metres.
        static (float sunk,float raised) Moves(int planet,World world,int x,int z,int wide,int deep)
        {
            float sunk=0, raised=0;
            if(ImpactField.Strokes(planet)==0) return default;
            for(int j=Cell(z,Chunk);j<=Cell(z+deep-1,Chunk);j++)
            for(int i=Cell(x,Chunk);i<=Cell(x+wide-1,Chunk);i++)
                if(Crater(planet,world,i,j) is float[] moved)
                    foreach(float h in moved) (sunk,raised)=(math.min(sunk,h),math.max(raised,h));
            return (sunk,raised);
        }

        // The craters on the metre lattice of a square of ground.
        static NativeArray<float> Scars(int planet,World world,int x,int z,int row,Allocator allocator,ref GroundField field)
        {
            var (sunk,raised)=Moves(planet,world,x,z,row,row);
            bool struck=sunk<0 || raised>0;
            var scars=field.scars=new NativeArray<float>(struck?row*row:0,allocator);
            if(!struck) return scars;
            field.scarX=x;
            field.scarZ=z;
            field.scarSide=row;
            for(int j=Cell(z,Chunk);j<=Cell(z+row-1,Chunk);j++)
            for(int i=Cell(x,Chunk);i<=Cell(x+row-1,Chunk);i++)
            {
                if(Crater(planet,world,i,j) is not float[] moved) continue;
                for(int b=math.max(0,j*Chunk-z);b<math.min(row,(j+1)*Chunk-z);b++)
                for(int a=math.max(0,i*Chunk-x);a<math.min(row,(i+1)*Chunk-x);a++)
                    scars[b*row+a]=moved[(z+b-j*Chunk)*Chunk+x+a-i*Chunk];
            }
            return scars;
        }

        static GroundNode Node(int planet,World world,int i,int j)
        {
            if(world.nodes.TryGetValue((i,j),out var node)) return node;
            double x=i*(double)Spacing, z=j*(double)Spacing;
            float H(int a,int b) => IntactHeight(planet,x+a*Spacing,z+b*Spacing,0);
            float y=H(0,0);
            // The central difference that lights the terrain vertices.
            var normal=new Vector3(H(-1,0)-H(1,0),2*Spacing,H(0,-1)-H(0,1)).normalized;
            // Habitat only knows the world that is simulated here. Arrive()
            // drops the bare nodes before anybody can see them.
            node=new GroundNode { height=y, normal=normal, soil=Strata.Soil(planet,x,z,y,normal),
                rock=ImpactField.Strokes(planet)>0?GroundMatter.Bedrock(planet,x,z,y,normal):0,
                cover=planet==OceanWorld.World?Habitat.Sample(x,z,y,normal).Cover:default };
            if(world.nodes.Count>60000) world.nodes.Clear();
            world.nodes.Add((i,j),node);
            return node;
        }

        // A lattice corner costs some thirty microseconds the first time. Look at
        // those around a pilot with a free hand before he cuts, a few in each
        // frame, or the first bite in a new place would hold up its own frame.
        internal static void Warm(double x,double z)
        {
            var world=Make(OceanWorld.World);
            int i=Cell(x,Spacing), j=Cell(z,Spacing);
            const int reach=7;
            // Pay the first Mono calls into the block and column dictionaries
            // on the walk in. A scratch world keeps the preview and log untouched.
            if(world.warmed==3 && world.blocks.Count==0)
            {
                var scratch=new World();
                Open(scratch,default);
                scratch.index.Add(default);
                Refresh(scratch,0,0);
            }
            for(int n=0;n<3;n++)
            {
                int side=2*reach+1, at=world.warmed++%(side*side);
                Node(OceanWorld.World,world,i+at%side-reach,j+at/side-reach);
            }
        }

        // Another world becomes the one that is drawn here.
        internal static void Arrive(World world)
        {
            world.nodes.Clear();
            foreach(var plot in world.plots.Values) Retired.Add(plot);
            world.plots.Clear();
            foreach(var key in world.chunks) world.dirty.Add(key);
        }

        static RimePit Pit(int planet,int i,int j) =>
            planet==LifeLake.Home && LifeLake.Nearest((i+.5)*Chunk,(j+.5)*Chunk,11,out var mouth)!=null && !mouth.Tower
                ?new RimePit(mouth):default;

        [NoAutoStaticsCleanup] static readonly List<Lode> seams=new();
        static void Seams(int planet,ref GroundField field)
        {
            seams.Clear();
            foreach(var op in field.ops)
            {
                if(op.filter==Matter.Air) continue;
                int radius=(field.side-1)*Spacing/2;
                Strata.Near(planet,field.x*(double)Spacing+radius,field.z*(double)Spacing+radius,1.42f*radius+1,seams);
                break;
            }
            field.lodes=new NativeArray<Lode>(seams.ToArray(),Allocator.Persistent);
        }

        internal static Plot At(int planet,World world,int i,int j)
        {
            if(world.plots.TryGetValue((i,j),out var plot)) { plot.beat=beat; return plot; }
            const int around=16/Spacing, side=Chunk/Spacing+2*around+1;
            plot=new Plot { beat=beat, field=new GroundField { x=i*Chunk/Spacing-around, z=j*Chunk/Spacing-around, side=side,
                nodes=new NativeArray<GroundNode>(side*side,Allocator.Persistent,NativeArrayOptions.UninitializedMemory) } };
            for(int b=0;b<side;b++)
            for(int a=0;a<side;a++) plot.field.nodes[b*side+a]=Node(planet,world,plot.field.x+a,plot.field.z+b);
            plot.field.pit=Pit(planet,i,j);
            plot.field.tube=LavaTubes.Around(planet,(i+.5)*Chunk,(j+.5)*Chunk,Chunk/2+Sight+2);
            if(world.regions==null) Gather(world,ref plot.field);
            else
            {
                ReadBlocks(world,plot.field.x*Spacing/GroundField.Block,plot.field.z*Spacing/GroundField.Block,
                    (side-1)*Spacing/GroundField.Block);
                Gather(world,ref plot.field);
                world.blocks.Clear();
                world.columns.Clear();
                world.crowded.Clear();
                if(world.plots.Count>=8)
                {
                    foreach(var cached in world.plots.Values) Retired.Add(cached);
                    world.plots.Clear();
                }
            }
            Seams(planet,ref plot.field);
            Scars(planet,world,plot.field.x*Spacing,plot.field.z*Spacing,(side-1)*Spacing+1,Allocator.Persistent,ref plot.field);
            world.plots.Add((i,j),plot);
            return plot;
        }

        // Copy the lists of all blocks around a chunk column into arrays that
        // compiled jobs can read.
        [NoAutoStaticsCleanup] static readonly List<int> used=new();
        [NoAutoStaticsCleanup] static readonly Dictionary<int,int> places=new();
        static void Gather(World world,ref GroundField field)
        {
            const int size=GroundField.Block, cells=GroundField.Cells;
            int wide=(field.side-1)*Spacing/size;
            int bottom=int.MaxValue, top=int.MinValue, total=0, open=0;
            // Two numbers for every stroke ever made are only worth it while
            // all strokes are recent.
            Dictionary<int,int> local=null;
            if(world.regions!=null || world.past.Count>0) (local=places).Clear();
            var ids=used;
            ids.Clear();
            for(int k=0;k<wide;k++)
            for(int i=0;i<wide;i++)
            {
                if(!world.columns.TryGetValue((field.x*Spacing/size+i,field.z*Spacing/size+k),out var column)) continue;
                foreach(var (y,block) in column)
                {
                    bottom=math.min(bottom,y);
                    top=math.max(top,y);
                    total+=block.Load;
                    if(block.born!=null) open++;
                }
            }
            int high=top<bottom?0:top-bottom+1;
            field.origin=new int3(field.x*Spacing/size,high==0?0:bottom,field.z*Spacing/size);
            field.size=new int3(wide,high,wide);
            field.blocks=new NativeArray<int3>(wide*wide*high,Allocator.Persistent);
            for(int i=0;i<field.blocks.Length;i++) field.blocks[i]=new int3(0,0,-1);
            field.ids=new NativeArray<int>(total,Allocator.Persistent,NativeArrayOptions.UninitializedMemory);
            field.voids=new NativeArray<int>(open*cells,Allocator.Persistent,NativeArrayOptions.UninitializedMemory);
            if(local==null && world.slot.Length<world.ops.Count)
            {
                Array.Resize(ref world.slot,world.ops.Capacity);
                Array.Resize(ref world.turn,world.ops.Capacity);
            }
            world.turns++;
            int id=0, hole=0;
            for(int k=0;k<wide && high>0;k++)
            for(int i=0;i<wide;i++)
            {
                if(!world.columns.TryGetValue((field.origin.x+i,field.origin.z+k),out var column)) continue;
                foreach(var (y,block) in column)
                {
                    int start=id, birth=-1;
                    foreach(int n in block.kept) field.ids[id++]=Slot(n);
                    foreach(int n in block.fresh) field.ids[id++]=Slot(n);
                    if(block.born!=null)
                    {
                        birth=hole;
                        // Neighbouring cells opened together as a rule.
                        int last=0, place=0;
                        for(int c=0;c<cells;c++)
                        {
                            int born=block.born[c];
                            if(born!=0 && born!=last) (last,place)=(born,1+First(block,born-1));
                            field.voids[hole++]=born==0?0:place;
                        }
                    }
                    field.blocks[((y-bottom)*wide+k)*wide+i]=new int3(start,block.Load,birth);
                }
            }
            field.ops=new NativeArray<GroundOp>(ids.Count,Allocator.Persistent,NativeArrayOptions.UninitializedMemory);
            for(int n=0;n<ids.Count;n++)
            {
                var op=world.ops[ids[n]];
                // Give a fresh bank two seconds to slide to its angle of rest.
                op.settle=math.smoothstep(0,1,(Time.time-world.born[ids[n]])/Slide);
                field.ops[n]=op;
            }

            int Slot(int key)
            {
                if(local!=null)
                {
                    if(local.TryGetValue(key,out int position)) return position;
                    local.Add(key,ids.Count);
                    ids.Add(key);
                    return ids.Count-1;
                }
                if(world.turn[key]!=world.turns)
                {
                    world.turn[key]=world.turns;
                    world.slot[key]=ids.Count;
                    ids.Add(key);
                }
                return world.slot[key];
            }
        }

        // The place in a block's list of the first stroke with this number or
        // a later one.
        static int First(Block block,int id)
        {
            int n=0;
            while(n<block.kept.Length && block.kept[n]<id) n++;
            if(n<block.kept.Length) return n;
            int f=0;
            while(f<block.fresh.Count && block.fresh[f]<id) f++;
            return n+f;
        }

        internal static void Refresh(World world,int i,int j)
        {
            if(world.plots.Remove((i,j),out var old)) Retired.Add(old);
        }

        // Rebuild what is still sliding, and once more when it has come to rest.
        internal static IEnumerable<int> Settle(World world)
        {
            for(int i=world.sliding.Count-1;i>=0;i--)
            {
                var (id,chunks)=world.sliding[i];
                bool settled=Time.time-world.born[id]>Slide;
                foreach(var key in chunks)
                {
                    world.dirty.Add(key);
                    Refresh(world,key.x,key.z);
                    yield return 0;
                }
                if(settled) world.sliding.RemoveAt(i);
            }
        }

        // Thin the lists of crowded blocks on worker threads. A result counts
        // once every stroke in it has come to rest, since only then does it
        // give the same ground as the longer list.
        internal static void Tend()
        {
            foreach(var pair in worlds)
            {
                var world=pair.Value;
                if(world.crowded.Count==0) continue;
                int running=0;
                done.Clear();
                foreach(var key in world.crowded)
                {
                    var block=world.blocks[key];
                    // A busy square can start its next ordered batch in the
                    // same frame that the previous result becomes available.
                    if(block.work!=null)
                    {
                        if(!block.work.handle.IsCompleted) { running++; continue; }
                        Finish(world,key,block);
                    }
                    // A stroke that is still in somebody's hand cannot be thinned.
                    if(block.fresh.Count<Batch) { done.Add(key); continue; }
                    if(block.fresh[Batch-1]>=world.log.Count) continue;
                    if(running>=Busy || Time.time-world.born[block.fresh[Batch-1]]<=Slide) continue;
                    Begin(pair.Key.world,world,key,block);
                    running++;
                }
                foreach(var key in done) world.crowded.Remove(key);
            }
        }

        // A dedicated server draws no ground, so DugGround never tends it there.
        // Judging needs the same care: thin lists, banks that have come to rest
        // and no memory for ground that was replaced or that everybody has left.
        const float Beat=30;
        static int beat;
        static float beaten;
        internal static void Serve()
        {
            Tend();
            bool next=Time.time-beaten>=Beat;
            if(next) { beat++; beaten=Time.time; }
            foreach(var pair in worlds)
            {
                var world=pair.Value;
                // A judge asks for the shape at rest anyway. All others get it
                // once the bank is there, not anew in each update on the way.
                for(int i=world.sliding.Count-1;i>=0;i--)
                {
                    var (id,chunks)=world.sliding[i];
                    if(Time.time-world.born[id]<=Slide) continue;
                    foreach(var key in chunks) Refresh(world,key.x,key.z);
                    world.sliding.RemoveAt(i);
                }
                world.dirty.Clear();
                if(world.news.Count>0)
                {
                    world.shown=world.log.Count;
                    foreach(var item in world.news)
                        Publish(pair.Key.world,item.x,item.z,item.reach,item.crash,item.step);
                    world.news.Clear();
                }
                if(!next) continue;
                foreach(var key in new List<(int x,int z)>(world.plots.Keys))
                    if(beat-world.plots[key].beat>1) Refresh(world,key.x,key.z);
            }
            Release();
        }

        // Pressure signal for the sustained digging check.
        internal static bool Behind
        {
            get
            {
                foreach(var world in worlds.Values)
                    foreach(var key in world.crowded)
                        if(world.blocks[key].fresh.Count>=2*Batch) return true;
                return false;
            }
        }

        static void Begin(int planet,World world,int3 key,Block block)
        {
            var ids=new int[block.kept.Length+Batch];
            block.kept.CopyTo(ids,0);
            block.fresh.CopyTo(0,ids,block.kept.Length,Batch);
            const int side=4;
            var job=new GroundThinning {
                field=new GroundField { x=key.x-1, z=key.z-1, side=side, rest=true,
                    ops=new NativeArray<GroundOp>(ids.Length,Allocator.Persistent),
                    nodes=new NativeArray<GroundNode>(side*side,Allocator.Persistent),
                    ids=new NativeArray<int>(0,Allocator.Persistent), blocks=new NativeArray<int3>(0,Allocator.Persistent),
                    voids=new NativeArray<int>(0,Allocator.Persistent) },
                x=key.x*(double)GroundField.Block, y=key.y*GroundField.Block, z=key.z*(double)GroundField.Block,
                born=new NativeArray<int>(GroundField.Cells,Allocator.Persistent),
                keep=new NativeArray<bool>(ids.Length,Allocator.Persistent),
                open=new NativeArray<bool>(GroundField.Cells,Allocator.Persistent),
                dropped=new NativeArray<bool>(1,Allocator.Persistent) };
            job.field.pit=Pit(planet,Cell(job.x,Chunk),Cell(job.z,Chunk));
            job.field.tube=LavaTubes.Around(planet,(key.x+.5)*GroundField.Block,(key.z+.5)*GroundField.Block,GroundField.Block);
            Scars(planet,world,(key.x-1)*GroundField.Block,(key.z-1)*GroundField.Block,(side-1)*GroundField.Block+1,Allocator.Persistent,ref job.field);
            for(int i=0;i<ids.Length;i++) job.field.ops[i]=world.ops[ids[i]];
            Seams(planet,ref job.field);
            for(int j=0;j<side;j++)
            for(int i=0;i<side;i++) job.field.nodes[j*side+i]=Node(planet,world,key.x-1+i,key.z-1+j);
            if(block.born!=null)
                for(int c=0;c<GroundField.Cells;c++) job.born[c]=block.born[c]==0?0:1+First(block,block.born[c]-1);
            block.work=new Thinner { job=job, ids=ids, handle=job.Schedule() };
        }

        static void Finish(World world,int3 key,Block block)
        {
            var work=block.work;
            work.handle.Complete();
            int next=work.ids[^1]+2;
            var kept=new List<int>(work.ids.Length);
            for(int i=0;i<work.ids.Length;i++) if(work.job.keep[i]) kept.Add(work.ids[i]);
            block.kept=kept.ToArray();
            block.fresh.RemoveRange(0,Batch);
            for(int c=0;c<GroundField.Cells;c++)
                if(work.job.open[c]) (block.born??=new int[GroundField.Cells])[c]=next;
            const int size=GroundField.Block, sight=16;
            if(work.job.dropped[0])
                for(int i=0;i<8;i++)
                {
                    var at=new int3(Cell(key.x*size+(i&1)*size-.5+(i&1),Chunk),Cell(key.y*size+(i>>1&1)*size-.5+(i>>1&1),Chunk),Cell(key.z*size+(i>>2)*size-.5+(i>>2),Chunk));
                    if(world.chunks.Contains(at)) world.dirty.Add(at);
                }
            Drop(block);
            for(int i=Cell(key.x*(double)size-sight,Chunk)-1;i<=Cell((key.x+1.0)*size+sight,Chunk);i++)
            for(int j=Cell(key.z*(double)size-sight,Chunk)-1;j<=Cell((key.z+1.0)*size+sight,Chunk);j++) Refresh(world,i,j);
        }

        static void Drop(Block block)
        {
            if(block.work==null) return;
            block.work.handle.Complete();
            var job=block.work.job;
            job.field.Dispose();
            job.born.Dispose();
            job.keep.Dispose();
            job.open.Dispose();
            job.dropped.Dispose();
            block.work=null;
        }

        // Plots are only a cache. Nobody reads them once the terrain is gone.
        internal static void Unload()
        {
            foreach(var world in worlds.Values)
            {
                foreach(var plot in world.plots.Values) Retired.Add(plot);
                world.plots.Clear();
            }
            Release();
        }

        internal static void Release()
        {
            for(int i=Retired.Count-1;i>=0;i--) ReleaseAt(i);
        }

        internal static void ReleaseAt(int i)
        {
            if(i>=Retired.Count || Retired[i].readers>0) return;
            Retired[i].field.Dispose();
            Retired[i]=Retired[^1];
            Retired.RemoveAt(Retired.Count-1);
        }

        // The tiles under a rut stand, a little after its stroke. No tool dug there.
        internal static void Stand(int planet,double x,double z,float reach) => Published?.Invoke(planet,x,z,reach);

        // The new ground stands. Plants, stones and ships can go by it now.
        internal static void Publish(int planet,double x,double z,float reach,bool crash,bool step)
        {
            ImpactField.Slumping=step;
            try
            {
                if(crash) Moved?.Invoke(planet,x,z,reach);
                Published?.Invoke(planet,x,z,reach);
            }
            finally { ImpactField.Slumping=false; }
        }

        // Whether the ground near a parked ship has moved since it last asked,
        // or a bank there is still on its way down.
        internal static bool Stirred(ref int seen,double east,double north,float range)
        {
            var world=Current;
            if(world==null || seen>world.shown) seen=0;
            if(world==null) return false;
            bool near=false, slides=false;
            for(int i=seen;i<world.shown;i++)
            {
                var op=world.ops[i];
                float reach=range+math.length(op.run)+math.max(op.side,op.high.x);
                near|=Math.Abs(op.x-east)<reach && Math.Abs(Math.IEEERemainder(op.z-north,2*Math.PI*Radius))<reach;
                slides|=Time.time-world.born[i]<=Slide+.2f;
                if(!slides) seen=i+1;
            }
            return near;
        }

        // The strokes of tools that took ground away around a place.
        internal static IEnumerable<GroundOp> Bores(double east,double north,float range) =>
            Bores(OceanWorld.World,east,north,range);

        // No stroke touches ground further than this from its own place.
        internal const float Longest=GroundChange.MaxRun+48;

        // Strokes by their own place, in order. The raw stroke is at hand for
        // all of them, while the shape of an old one has to be worked out.
        internal static IEnumerable<int> Around(int planet,World world,double east,double north,double range)
        {
            double turn=2*Math.PI*RadiusOf(planet);
            for(int id=0;id<world.ops.Count;id++)
            {
                double x, z;
                if(id<world.log.Count) { var change=world.log[id]; (x,z)=(change.X,change.Z); }
                else { var op=world.ops[id]; (x,z)=(op.x,op.z); }
                if(Math.Abs(x-east)<range && Math.Abs(Math.IEEERemainder(z-north,turn))<range) yield return id;
            }
        }

        internal static IEnumerable<GroundOp> Bores(int planet,double east,double north,float range)
        {
            if(For(planet) is not World world) yield break;
            foreach(int id in Around(planet,world,east,north,range))
                if(world.ops[id] is { kind:GroundKind.Dig } op) yield return op;
        }

        internal static bool Open(int world,double east,double north) =>
            For(world) is World w && w.open.Contains((Cell(east,Spacing),Cell(north,Spacing)));
        public static bool Open(double east,double north) => worlds.Count>0 &&
            Open(OceanWorld.World,east,Math.IEEERemainder(north,2*Math.PI*Radius));

        // One bit of the last survey.
        static bool Surveyed(World world,double east,double north,int plane)
        {
            int i=Cell(east,Chunk), j=Cell(north,Chunk);
            if(!world.survey.TryGetValue((i,j),out var bits)) return false;
            int a=math.min(31,(int)((east-i*(double)Chunk)*4)), b=math.min(31,(int)((north-j*(double)Chunk)*4));
            return (bits[plane+b]>>a&1)!=0;
        }

        // Whether the tiles have to wait with a crater for the volume beside
        // them. Both change in one frame then, and no gap opens between.
        internal static bool Waits(int planet,double east,double north,float reach)
        {
            if(planet!=OceanWorld.World || Current is not World world) return false;
            foreach(var item in world.news) if(item.crash && item.x==east && item.z==north && item.reach==reach) return true;
            return false;
        }

        // Whether a square within reach of a place has been opened.
        internal static bool Opened(int planet,double east,double north,float reach)
        {
            if(For(planet) is not World world || world.open.Count==0) return false;
            north=Math.IEEERemainder(north,2*Math.PI*RadiusOf(planet));
            for(int i=Cell(east-reach,Spacing);i<=Cell(east+reach,Spacing);i++)
            for(int j=Cell(north-reach,Spacing);j<=Cell(north+reach,Spacing);j++) if(world.open.Contains((i,j))) return true;
            return false;
        }

        // The land with its craters, as if nobody had dug there.
        internal static float Land(int planet,double east,double north)
        {
            north=Math.IEEERemainder(north,2*Math.PI*RadiusOf(planet));
            return At(planet,Make(planet),Cell(east,Chunk),Cell(north,Chunk)).field.At(east,north).height;
        }

        // How far tools have lowered the land along a stroke, once every bank
        // there has come to rest, on average and where it is least.
        internal static float Sunk(int planet,in GroundStroke stroke,out float least)
        {
            float sum=0;
            least=float.MaxValue;
            const int parts=4;
            for(int i=0;i<=parts;i++)
            {
                double x=stroke.east-stroke.axis.x*stroke.length*i/parts, z=stroke.north-stroke.axis.y*stroke.length*i/parts;
                z=Math.IEEERemainder(z,2*Math.PI*RadiusOf(planet));
                var field=At(planet,Make(planet),Cell(x,Chunk),Cell(z,Chunk)).field;
                field.rest=true;
                float down=field.At(x,z).height-field.Ask(GroundField.Query.Top,x,z);
                sum+=down;
                least=math.min(least,down);
            }
            return sum/(parts+1);
        }

        // The highest solid surface where the ground has been opened, and the
        // given height everywhere else.
        internal static float Top(int planet,double east,double north,float intact)
        {
            if(worlds.Count==0) return intact;
            north=Math.IEEERemainder(north,2*Math.PI*RadiusOf(planet));
            if(!Open(planet,east,north)) return intact;
            var world=For(planet);
            var field=At(planet,world,Cell(east,Chunk),Cell(north,Chunk)).field;
            // Most of an opened square is still as it was. That needs no job.
            return !field.pit.active && Surveyed(world,east,north,32)?field.At(east,north).height:field.Ask(GroundField.Query.Top,east,north);
        }
        public static float Top(double east,double north,float intact) => Top(OceanWorld.World,east,north,intact);

        internal static bool TryField(double east,double north,out GroundField field) =>
            TryField(OceanWorld.World,east,north,out field);

        internal static bool TryField(int planet,double east,double north,out GroundField field)
        {
            var world=For(planet);
            bool known=world!=null && world.index.Contains((Cell(east,Chunk),Cell(north,Chunk)));
            field=known?At(planet,world,Cell(east,Chunk),Cell(north,Chunk)).field:default;
            return known;
        }

        // Roots and stones care whether the surface itself moved. This is the
        // last survey, which is always done before Published tells anybody.
        public static bool Disturbed(double east,double north) =>
            Disturbed(OceanWorld.World,east,north);

        internal static bool Disturbed(int planet,double east,double north)
        {
            if(worlds.Count==0) return false;
            north=Math.IEEERemainder(north,2*Math.PI*RadiusOf(planet));
            return Open(planet,east,north) && Surveyed(For(planet),east,north,0);
        }

        // How far a point lies outside the ground, negative within. Null where
        // nobody has dug, since the land itself answers there.
        internal static float? Gap(double east,double height,double north) =>
            Gap(OceanWorld.World,east,height,north);

        internal static float? Gap(int planet,double east,double height,double north)
        {
            if(worlds.Count==0) return null;
            north=Math.IEEERemainder(north,2*Math.PI*RadiusOf(planet));
            return TryField(planet,east,north,out var field)?field.Ask(GroundField.Query.Gap,east,north,(float)height):null;
        }

        // Whether some floor is still at this height, under however many roofs.
        internal static bool Carries(double east,float level,double north) => Gap(east,level,north) is >-.05f and <.05f;

        // The floor under a point. That is the surface, unless somebody has dug and
        // there is air between the point and a roof above it.
        internal static float Floor(double east,float height,double north,float surface)
        {
            const float deepest=100;
            if(height>=surface) return surface;
            if(PrepareTube(OceanWorld.World,east,north,0)) surface=Top(east,north,surface);
            if(height>=surface || !(Gap(east,height,north) is float air && air>0)) return surface;
            for(float y=height;y>height-deepest;y-=math.clamp(air,.05f,.5f))
                if(Gap(east,y,north) is not float gap || (air=gap)<=0) return y-math.min(0,air);
            return surface;
        }

        // Metres of ground overhead. Zero in the open.
        public static float Cover(double east,float height,double north)
        {
            if(worlds.Count==0 || !TryField(east,north,out var field)) return 0;
            // A tunnel below an uncut surface needs no job to find its roof.
            float top=Open(east,north)?field.Ask(GroundField.Query.Top,east,north):field.At(east,north).height;
            return top>height+.5f?top-height:0;
        }

        public static float Sky(double east,float height,double north) =>
            worlds.Count==0 || !TryField(east,north,out var field)?1:field.Ask(GroundField.Query.Sky,east,north,height);
    }
}

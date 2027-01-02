#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // What went wrong once, or could. Each case digs somewhere else beside the
    // landing site. HELIOPAUSE_LOOK_VIEWS=dig-trial-crowd-deep runs those two,
    // dig-trial runs all of them.
    static class GroundTrials
    {
        const BindingFlags Any=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static Expedition game;
        static Func<string,Vector3,Vector3,float,IEnumerator> shot;
        static Action<Vector3,float> place;
        static double East => game.Latitude*OceanWorld.Radius;
        static double North => game.SurfaceAngle*OceanWorld.Radius;
        static Vector3 Feet => game.Rotation*game.transform.position;
        static float Turf(double x,double z) => OceanWorld.IntactHeight(x,z);
        static float Top(double x,double z) => GroundLedger.Top(x,z,Turf(x,z));
        static float Surface(double x,double z) => OceanWorld.TryFloor(x,z,out float y)?y:OceanWorld.Height(x,z);
        static Vector3 World(double x,double y,double z) => Quaternion.Inverse(game.Rotation)*
            new Vector3((float)(x-East),(float)(y-game.Local.Position.y),(float)(z-North));
        static void Say(FormattableString text) => Debug.Log("LOOK ground "+FormattableString.Invariant(text));

        static void Require(bool condition,string label)
        {
            if(!condition) throw new InvalidOperationException("Ground trial failed: "+label);
            Debug.Log("LOOK ground PASS "+label);
        }

        static IEnumerator Frames(int n) { for(int i=0;i<n;i++) yield return null; }

        static IEnumerator Settle()
        {
            for(int i=0;i<3000;i++)
            {
                yield return null;
                if(i>4 && DugGround.Idle) yield break;
            }
            throw new InvalidOperationException("The ground never came to rest");
        }

        static void Press(params Key[] keys)
        {
            InputSystem.QueueStateEvent(Keyboard.current,new KeyboardState(keys));
            InputSystem.Update();
        }

        static void Trigger(bool held,MouseButton button=MouseButton.Left)
        {
            var state=new MouseState { position=new Vector2(Screen.width*.5f,Screen.height*.5f) };
            InputSystem.QueueStateEvent(Mouse.current,held?state.WithButton(button):state);
            InputSystem.Update();
        }

        // The soil hose out of its own slot into the hand.
        static IEnumerator Hose()
        {
            if(Mouse.current==null) InputSystem.AddDevice<Mouse>().MakeCurrent();
            game.Pack.Stow();
            int slot=Array.FindIndex(game.Pack.Store.Slots,t=>t.Item==Inventory.Tool.Mover);
            Require(slot>=0,"the soil hose is in the pack");
            Press(Key.Digit1+slot);
            yield return null;
            Press();
            yield return Frames(30);
            Require(game.Cutter.Ready,"the soil hose is in hand");
        }

        static void Face(float yaw,float pitch)
        {
            typeof(Expedition).GetField("yaw",Any).SetValue(game,yaw);
            typeof(Expedition).GetField("pitch",Any).SetValue(game,pitch);
        }

        static GroundChange Dig(double x,double y,double z,float r,float3 run=default,bool level=false) =>
            new(GroundKind.Dig,x,y,z,run,r,0,level);

        // Whole frames and the share of everything that a stroke wakes.
        static ProfilerRecorder main, terrain, plants, judge;
        static int frames;
        static readonly double[] sum=new double[4], worst=new double[4];
        static void Start()
        {
            DugGround.Peak=DugGround.Spent=0;
            DugGround.Frames=frames=0;
            Array.Clear(sum,0,4);
            Array.Clear(worst,0,4);
        }

        static void Count()
        {
            frames++;
            var values=new[]{main.LastValue,terrain.LastValue,plants.LastValue,judge.LastValue};
            for(int i=0;i<4;i++)
            {
                sum[i]+=values[i]*1e-6;
                worst[i]=Math.Max(worst[i],values[i]*1e-6);
            }
        }

        static void Tell(string label) => Say($"{label}: {frames} frames, main thread {sum[0]/frames:F1} mean {worst[0]:F1} worst ms | dug mesh {DugGround.Spent/Math.Max(1,DugGround.Frames):F2} mean {DugGround.Peak:F2} worst | terrain with it {sum[1]/frames:F2} mean {worst[1]:F2} worst | plants {sum[2]/frames:F2} mean {worst[2]:F2} worst | judge {sum[3]/frames:F2} mean {worst[3]:F2} worst | visible after {1000*DugGround.Latency:F0} ms");

        static (double x,double z) Spot(float radius,float low,float high,float bearing)
        {
            for(float r=radius;r<radius+120;r+=6)
            for(int k=0;k<24;k++)
            {
                double a=bearing+k*Math.PI/12, x=Math.Round(East+r*Math.Sin(a)), z=Math.Round(North+r*Math.Cos(a));
                float y=Surface(x,z);
                if(y>=low && y<=high) return (x,z);
            }
            throw new InvalidOperationException("No dry ground near the ship");
        }

        internal static IEnumerator Run(Expedition expedition,string wanted,Func<string,Vector3,Vector3,float,IEnumerator> photograph,
            Action<Vector3,float> stand)
        {
            game=expedition;
            shot=photograph;
            place=stand;
            if(wanted=="dig-trial-journal") { Journal(); yield break; }
            main=ProfilerRecorder.StartNew(ProfilerCategory.Internal,"Main Thread");
            terrain=ProfilerRecorder.StartNew(ProfilerCategory.Scripts,"Heliopause.Terrain");
            judge=ProfilerRecorder.StartNew(ProfilerCategory.Scripts,"Heliopause.GroundJudge");
            plants=ProfilerRecorder.StartNew(ProfilerCategory.Scripts,"Heliopause.Plants");
            var cases=new (string name,Func<IEnumerator> run)[]{ ("idle",Idle), ("record",Record), ("replay",Replay), ("snapshot",Snapshot), ("crowd",Crowd), ("deep",Deep),
                ("keys",Keys), ("pour",Pour), ("guest",Guest), ("ship",Ship) };
            foreach(var (name,run) in cases)
            {
                if(wanted!="dig-trial" && Array.IndexOf(wanted.Split('-'),name)<0) continue;
                Say($"=== {name}");
                yield return run();
                Press();
                GroundLedger.Reset();
                yield return Frames(60);
            }
            main.Dispose();
            terrain.Dispose();
            judge.Dispose();
            plants.Dispose();
        }

        // One synchronous run so the scene cannot publish or thin the server's
        // ground between the checkpoint, the crash and the next measured cut.
        static void Journal()
        {
            var (east,z)=Spot(90,2,2000,1);
            double x=Math.Round(east/32)*32;
            float y=Turf(x,z);
            string path=Path.Combine(Application.temporaryCachePath,Path.GetRandomFileName());
            GroundJournal Open()
            {
                GroundLog.Reset();
                var file=GroundLog.Order.File=new GroundJournal(path,OceanWorld.Seed(0),ReliefMap.Revision);
                file.Restore();
                return file;
            }
            void Resident(GroundJournal file,int digs)
            {
                var w=GroundLedger.For(0);
                Say($"journal restored={file.Restored} order={file.Resident} {GroundLedger.ResidentHistory()}");
                Require(file.Resident==GroundLog.Order.Count%1024 && w.log.Count==digs && w.log.Resident<=256 && w.ops.Resident<=256 &&
                    w.born.Resident<=256 && w.regions.Resident<=256 && w.news.Count+w.blocks.Count+w.columns.Count+
                    w.slot.Length+w.turn.Length+w.plots.Count==0,"only working pages remain");
            }
            float[] Shape()
            {
                var values=new List<float>();
                for(int i=-8;i<=8;i++)
                for(int j=-12;j<=4;j++)
                    values.Add(GroundLedger.Gap(0,x+i*.25,y+j*.25,z) ?? throw new InvalidOperationException("Missing pit"));
                return values.ToArray();
            }
            try
            {
                var file=Open();
                var pit=Dig(x-1,y-.6,z,1.4f,new float3(2,0,0));
                GroundLog.Take(new GroundRecord(0,pit),true);
                for(int i=0;i<1022;i++)
                {
                    var far=Dig(x+100+i%32*3,y-40,z+i/32*3,.25f);
                    GroundLog.Take(new GroundRecord(0,far),true);
                    if(i%64==63) file.Commit();
                }
                GroundLog.Take(new GroundRecord(0,0,new GroundStroke(GroundStroke.Op.Press,0,x,z,1,2,Vector2.right,2)),true);
                file.Commit();
                Require(file.Cold==1024 && File.Exists(path+".state"),"pit and hull checkpointed");
                file.Crew.Admit(Convert.ToBase64String(new byte[32]),1);
                // Pad the order with idempotent surface pickups. The 1,023
                // real cuts above evict all four ledger pages independently.
                const int limit=GroundLog.ServerLimit;
                Require(GroundLog.Limit>=113460480,"room for a week at 187.6 records/s");
                var pickup=new GroundChange(GroundKind.Dig,GroundForm.Round,new double3(x+80,y,z),
                    default,.25f,GroundChange.BlockMark,0,only:Matter.Quartz);
                Require(pickup.Block && pickup.On(0),"valid pickup");
                var flush=new System.Diagnostics.Stopwatch();
                int commits=0;
                for(int i=1024;i<limit-1;i++)
                {
                    GroundLog.Take(new GroundRecord(0,new GroundChange(pickup,(uint)i)),true);
                    if((i+1)%1024!=0) continue;
                    flush.Start();
                    file.Commit();
                    flush.Stop();
                    commits++;
                }
                var crash=new GroundStroke(GroundStroke.Op.Pit,0,x+.5,z,1.5f,2,Vector2.right,1);
                GroundLog.Take(new GroundRecord(0,0,crash),true);
                file.Commit();
                Say($"journal {commits} page commits including checkpoints {flush.Elapsed.TotalMilliseconds:F1} ms");
                Resident(file,1023);
                var before=Shape();
                var next=Dig(x-.5,y-2.5,z,1.8f,new float3(1,0,0));
                var paid=GroundJudge.Now(0,next);
                Require(paid.Volume>0 && GroundLog.Order.Count==limit+1,"next dig pays across the border at 1296001");
                // Interrupt before committing. Replay the crash and judge again.
                file=Open();
                Resident(file,1023);
                Require(file.Restored==1048576 && GroundLog.Order.Count==limit,"checkpoint and replacement tail");
                Require(before.AsSpan().SequenceEqual(Shape()),"same settled shape on both sides of the border");
                var again=GroundJudge.Now(0,next);
                Require(paid.Equals(again),$"same next yield {paid.Volume} m3");
                float held=GroundTool.Bank(ref file.Crew.For(1).Hopper,again);
                var slip=CrewTerrain.Write(again,held,next.Kind,false,0,1,1,file.Crew.Next(1));
                flush.Restart();
                file.Crew.Decide(1,slip);
                flush.Stop();
                var after=Shape();
                GroundLog.Reset();
                long size=new FileInfo(path).Length;
                Say($"journal bytes={size} state={new FileInfo(path+".state").Length} decision flush={flush.Elapsed.TotalMilliseconds:F3} ms");
                // Leave the following frame short, as on an interrupted write.
                using(var torn=new BinaryWriter(File.Open(path,FileMode.Append)))
                {
                    torn.Write(25);
                    torn.Write(~25);
                    torn.Write(0);
                }
                file=Open();
                Resident(file,1024);
                Require(new FileInfo(path).Length==size && GroundLog.Order.Count==limit+1 &&
                    GroundLog.Order[limit].Change.Equals(next) && file.Crew.For(1).Issued==1 &&
                    file.Crew.For(1).Hopper==held && after.AsSpan().SequenceEqual(Shape()),
                    $"recovered 1296001 and decision 1, hopper {held} m3");
                // Read like a late guest, including batches that cross a page.
                long wire=0;
                using var packet=new MemoryStream();
                using var writer=new BinaryWriter(packet);
                for(int start=0;start<GroundLog.Order.Count;start+=96)
                {
                    packet.Position=0;
                    int stop=Math.Min(start+96,GroundLog.Order.Count);
                    for(int i=start;i<stop;i++) GroundLog.Order[i].Write(writer);
                    wire+=6+packet.Position;
                }
                Require(file.PageReads==limit/1024 && GroundLog.Order[0].Change.Equals(pit) &&
                    file.Crew.For(1).Issued==1,"one page read per sealed page and no duplicate payment");
                Say($"journal guest bytes={wire} page reads including rewind={file.PageReads} resident={file.Resident}");
            }
            finally
            {
                GroundLog.Reset();
                GroundLedger.Release();
                File.Delete(path);
                File.Delete(path+".state");
            }
        }

        // What the frame costs beside whole ground for as long as the other
        // cases take, to tell their spikes from those that come by themselves.
        static IEnumerator Idle()
        {
            var (x,z)=Spot(44,2,30,2);
            place(World(x-8.5,Surface(x-8.5,z),z),0);
            yield return Frames(200);
            for(int part=0;part<6;part++)
            {
                Start();
                for(int i=0;i<600;i++) { yield return null; Count(); }
                Tell($"idle, part {part}");
            }
        }

        // The record itself, on ground as high as any world will have.
        static IEnumerator Record()
        {
            foreach(double y in new[]{-900.0,327.67,500,1500,4770,19999})
            {
                var c=Dig(1234.56,y,-987.65,1,new float3(1.5f,-2,3));
                using var bytes=new MemoryStream();
                using(var w=new BinaryWriter(bytes,System.Text.Encoding.UTF8,true)) c.Write(w);
                bytes.Position=0;
                using var r=new BinaryReader(bytes);
                Require(bytes.Length==GroundChange.Bytes && GroundChange.Read(r,out var back) && back.Equals(c) && Math.Abs(back.Y-y)<.006,
                    FormattableString.Invariant($"a stroke at {y} m comes back at {c.Y:F2} m"));
            }
            Require(!Dig(0,25000,0,1).Valid && !Dig(0,double.NaN,0,1).Valid && !Dig(0,0,0,20).Valid && !Dig(0,0,0,1,new float3(400,0,0)).Valid,
                "a value that does not fit makes the record invalid instead of moving it");

            // Gold grains follow the valleys, not the height above the sea.
            var dice=new System.Random(7);
            int high=0, bearing=0, slopes=0;
            for(int i=0;i<200000 && high<3000;i++)
            {
                double e=(dice.NextDouble()-.5)*2*OceanWorld.Radius, n=(dice.NextDouble()-.5)*6*OceanWorld.Radius;
                float h=Turf(e,n);
                if(h<20) continue;
                high++;
                if(Strata.Placer(0,e,n,h)<=0) continue;
                bearing++;
                float around=0;
                for(int k=0;k<8;k++) around+=Turf(e+300*Math.Cos(k*Math.PI/4),n+300*Math.Sin(k*Math.PI/4))/8;
                if(around<h) slopes++;
            }
            Say($"{bearing} of {high} places above 20 m bear placer gold, {slopes} of them on ground that stands out");
            Require(bearing>0 && slopes<=bearing/10,"placer gold lies in high valleys too, and not on ridges");

            // The same pit at 5 m and at 4,480 m above datum, where a float
            // carries half a millimetre. Both have to close and lie on the field.
            var (x,z)=Spot(48,2,30,5);
            float turf=Turf(x,z);
            for(int i=0;i<3;i++) GroundLedger.Submit(Dig(x-1.5,turf-.6-i,z,1.1f,new float3(3,-.4f,0)));
            yield return Settle();
            var world=GroundLedger.Current;
            foreach(int lift in new[]{0,4480})
            {
                var edges=new Dictionary<(int3,int3),int>();
                float error=0;
                double off=0;
                int count=0, cracks=0;
                foreach(var key in world.chunks)
                {
                    var job=DugGround.Contour(world,key,0,0,out _);
                    var ops=new NativeArray<GroundOp>(job.field.ops,Allocator.TempJob);
                    var nodes=new NativeArray<GroundNode>(job.field.nodes,Allocator.TempJob);
                    for(int i=0;i<ops.Length;i++) { var op=ops[i]; op.y+=lift; ops[i]=op; }
                    for(int i=0;i<nodes.Length;i++) { var node=nodes[i]; node.height+=lift; nodes[i]=node; }
                    job.field.ops=ops;
                    job.field.nodes=nodes;
                    job.field.origin.y+=lift/GroundField.Block;
                    job.y+=lift;
                    job.Run();
                    var ids=new int3[job.vertices.Length];
                    for(int i=0;i<ids.Length;i++)
                    {
                        var v=job.vertices[i];
                        ids[i]=(int3)math.round((v.position+(float3)(key-(int3)math.floor(new double3(x,turf,z)/8))*new float3(8,0,8))*512+.31f);
                        if(!(v.ground.x>.3f)) continue;
                        float d=math.abs(job.field.Distance(job.x+v.position.x,v.position.y,job.z+v.position.z));
                        error=math.max(error,d);
                        off+=d;
                        count++;
                    }
                    for(int i=0;i<job.indices.Length;i+=3)
                    for(int k=0;k<3;k++)
                    {
                        var a=ids[job.indices[i+k]];
                        var b=ids[job.indices[i+(k+1)%3]];
                        if(a.Equals(b)) continue;
                        if(edges.TryGetValue((b,a),out int n)) { if(n==1) edges.Remove((b,a)); else edges[(b,a)]=n-1; }
                        else edges[(a,b)]=edges.TryGetValue((a,b),out n)?n+1:1;
                    }
                    ops.Dispose();
                    nodes.Dispose();
                    DugGround.Free(job);
                }
                // The rim meets the terrain mesh and has no partner in here.
                foreach(var (a,b) in edges.Keys)
                    if(math.min(a.y,b.y)/512f+Math.Floor(turf/8)*8<turf-.6f) cracks++;
                Say($"{count} vertices of the cut {lift} m up: {1000*off/count:F2} mm mean and {1000*error:F0} mm worst off the field, {cracks} open edges below the rim");
                Require(count>1000 && cracks==0 && off/count<.012,$"the cut closes and is sharp {lift} m up");
            }
        }

        // The host lives through it. A guest gets the list at once, or in
        // slices, or late. All of them have to stand on the same ground.
        static IEnumerator Replay()
        {
            var (x,z)=Spot(50,2,30,4);
            place(World(x-12,Surface(x-12,z),z),0);
            yield return Frames(200);
            var random=new System.Random(11);
            for(int i=0;i<230;i++)
            {
                double px=x+random.NextDouble()*14-7, pz=z+random.NextDouble()*14-7;
                float y=Top(px,pz), r=.6f+1.3f*(float)random.NextDouble();
                var run=new float3((float)random.NextDouble()*4-2,-(float)random.NextDouble()*1.6f,(float)random.NextDouble()*4-2);
                if(i%4==3) GroundJudge.Ask(0,GroundJudge.Heap(px,y,pz,1+5*(float)random.NextDouble(),0,0,0),_=>{});
                else GroundJudge.Ask(0,Dig(px,y-.3f*r,pz,r,run,i%3==0),_=>{});
                yield return Frames(4+random.Next(14));
            }
            yield return Settle();
            yield return Frames(90);
            var script=new List<GroundChange>(GroundLedger.Log(0));
            (float[] y,HashSet<(int,int)> open,List<GroundOp> ops,Dictionary<int3,string> lists) Read()
            {
                GroundLedger.Release();
                var y=new float[6400];
                for(int i=0;i<y.Length;i++) y[i]=Top(x-16+i%80*.4,z-16+i/80*.4);
                var w=GroundLedger.Current;
                var lists=new Dictionary<int3,string>();
                foreach(var pair in w.blocks) lists.Add(pair.Key,string.Join(",",pair.Value.kept)+"|"+string.Join(",",pair.Value.fresh)+"|"+
                    (pair.Value.born==null?"":string.Join(",",pair.Value.born)));
                return (y,new HashSet<(int,int)>(w.open),new List<GroundOp>(w.ops),lists);
            }
            var live=Read();
            int thinned=0;
            foreach(var block in GroundLedger.Current.blocks.Values) if(block.kept.Length>0) thinned++;
            Say($"{script.Count} records from 230 wishes, {live.lists.Count} blocks, {thinned} of them thinned");
            Require(thinned>4,"the list is long enough to thin the blocks");
            foreach(string mode in new[]{"in one frame","in slices","slowly","long after"})
            {
                GroundLedger.Reset();
                yield return Frames(60);
                foreach(var c in script)
                {
                    GroundLedger.Apply(0,c,mode=="long after");
                    if(mode=="in slices" && random.Next(6)==0) yield return null;
                    if(mode=="slowly") yield return Frames(20);
                }
                yield return Settle();
                yield return Frames(150);
                for(int i=0;i<2000 && Waiting();i++) yield return null;
                var guest=Read();
                int differ=0, bounds=0, lists=0;
                float far=0;
                for(int i=0;i<6400;i++)
                {
                    if(guest.y[i]!=live.y[i]) differ++;
                    far=math.max(far,math.abs(guest.y[i]-live.y[i]));
                }
                for(int i=0;i<script.Count;i++)
                {
                    var a=guest.ops[i];
                    var b=live.ops[i];
                    if(!a.low.Equals(b.low) || !a.high.Equals(b.high) || a.side!=b.side || a.loose!=b.loose || a.top!=b.top) bounds++;
                }
                foreach(var pair in live.lists) if(!guest.lists.TryGetValue(pair.Key,out var other) || other!=pair.Value) lists++;
                var miss=new HashSet<(int,int)>(live.open);
                miss.SymmetricExceptWith(guest.open);
                Say($"a guest who gets {script.Count} records {mode}: {differ} of 6400 heights differ, worst {far:F4} m, {bounds} bounds, {lists} of {live.lists.Count} lists, {miss.Count} of {live.open.Count} squares");
                Require(differ==0 && bounds==0 && lists==0 && miss.Count==0,$"a guest who gets the list {mode} stands on the same ground to the last bit");
            }
        }

        static IEnumerator Snapshot()
        {
            GroundLedger.Reset();
            var (x,z)=Spot(50,2,30,4);
            double edge=Math.Round(x/8)*8;
            float y=Turf(edge,z);
            // A discarded id before every local id, on the same world.
            double far=edge+(edge>0?-1024:1024);
            GroundLog.Take(new GroundRecord(0,Dig(far,Turf(far,z),z,1)),true);
            var random=new System.Random(41);
            for(int i=0;i<600;i++)
            {
                var cut=Dig(edge-5+5*random.NextDouble(),y-3*random.NextDouble(),z+4*random.NextDouble()-2,.8f);
                GroundLog.Take(new GroundRecord(0,cut),true);
                if(i%24==23) yield return null;
            }
            GroundLog.Take(new GroundRecord(0,0,new GroundStroke(GroundStroke.Op.Press,0,edge-3,z,1,2,Vector2.right,2)),true);
            GroundLog.Take(new GroundRecord(PackIce.Rime,0,new GroundStroke(GroundStroke.Op.Fracture,PackIce.Rime,0,0,.18f,2,Vector2.right,3)),true);
            while(!GroundDigest.Ready) yield return null;
            int end=GroundLog.Order.Count, refs=0, thinned=0;
            foreach(var b in GroundLedger.Current.blocks.Values)
            {
                refs+=b.Load;
                if(b.kept.Length!=0 || b.born!=null) thinned++;
            }
            Require(thinned>0,"busy pit has thinned blocks");
            var before=GroundDigest.Of(edge,z);
            float sunk=ImpactField.Buried(0,0);
            var image=GroundLedger.Compress(GroundLedger.Snapshot());
            var slots=new int[OceanWorld.WorldCount];
            slots[0]=1;
            // The new furrow starts outside the 128 m square and crosses it.
            var local=GroundLedger.Compress(GroundLedger.Snapshot(0,edge-128,z));
            var hit=new GroundRecord(0,1,new GroundStroke(GroundStroke.Op.Furrow,0,edge+4,z,2,3,Vector2.right,9));
            GroundLog.Take(hit,true);
            while(!GroundDigest.Ready) yield return null;
            var after=GroundDigest.Of(edge,z);
            var host=GroundLedger.Current;
            Require(after.shape!=before.shape,"furrow crossed the pit border");
            GroundLedger.Reset();
            yield return Frames(4);
            using var guest=new CrewTerrain(game.Crew,game);
            int Pages(byte[] data,bool nearby)
            {
                int wire=0;
                for(int at=0;at<data.Length;at+=4096)
                {
                    var packet=CrewTerrain.Slice(data,end,at,nearby?0:-1,end,slots);
                    wire+=packet.Length+11;
                    using var reader=new BinaryReader(new MemoryStream(packet));
                    if(guest.Receive(0,reader)!=Verdict.Applied) throw new InvalidOperationException($"snapshot refused at {at}");
                    if(at+4096<data.Length && GroundLog.Order.Count!=0) throw new InvalidOperationException("partial ground installed");
                }
                return wire;
            }
            int first=15+Pages(local,true);
            Say($"landing {first} framed bytes with watermark, {20*first} for twenty, {end} records on host, {refs} block references, {thinned} thinned blocks");
            Require(GroundLog.Order.Count==0 && GroundLedger.Current.log.Count==600 && before.shape==GroundDigest.Of(edge,z).shape &&
                ImpactField.Buried(0,0)==sunk,"landing preserves local heights and press depth without the distant dig or ice");
            using var tail=new MemoryStream();
            using var writer=new BinaryWriter(tail);
            writer.Write((byte)GroundChange.Version);
            writer.Write((byte)1);
            writer.Write(end);
            hit.Write(writer);
            tail.Position=0;
            using var input=new BinaryReader(tail);
            Require(guest.Receive(0,input)==Verdict.Applied,"live hull slot follows the snapshot");
            guest.Tick(0,false);
            while(!GroundDigest.Ready) yield return null;
            Require(after.shape==GroundDigest.Of(edge,z).shape,"live crash reshapes the landing before distant history arrives");
            int rest=Pages(image,false);
            Say($"shared snapshot {rest} framed bytes after landing");
            while(!GroundDigest.Ready) yield return null;
            var actual=GroundDigest.Of(edge,z);
            if(actual!=after)
            {
                var world=GroundLedger.Current;
                var open=new HashSet<(int,int)>(host.open);
                open.SymmetricExceptWith(world.open);
                int bounds=0, lists=0;
                for(int i=0;i<Math.Min(world.ops.Count,host.ops.Count);i++)
                {
                    var a=host.ops[i];
                    var b=world.ops[i];
                    if(!a.low.Equals(b.low) || !a.high.Equals(b.high) || a.side!=b.side || a.loose!=b.loose || a.top!=b.top) bounds++;
                }
                foreach(var pair in host.blocks)
                    if(!world.blocks.TryGetValue(pair.Key,out var b) || !pair.Value.kept.AsSpan().SequenceEqual(b.kept) ||
                        !pair.Value.fresh.ToArray().AsSpan().SequenceEqual(b.fresh.ToArray()) ||
                        !pair.Value.born.AsSpan().SequenceEqual(b.born)) lists++;
                Say($"host {after} guest {actual}, order {GroundLog.Order.Count}, open differences {open.Count}, bounds {bounds}, blocks {host.blocks.Count}/{world.blocks.Count}, lists {lists}");
            }
            Require(after==actual,"guest and host agree after the full order replaces the landing");

            // The same landing without a shared image. Replay starts at zero,
            // with a live furrow interleaved before the second history batch.
            var history=new List<GroundRecord>(GroundLog.Order);
            GroundLedger.Reset();
            yield return Frames(4);
            Pages(local,true);
            int replayBytes=0;
            for(int at=0;at<end;at+=96)
            {
                int count=Math.Min(96,end-at);
                using var batch=new MemoryStream();
                using var output=new BinaryWriter(batch);
                output.Write((byte)GroundChange.Version);
                output.Write((byte)count);
                output.Write(at);
                for(int i=0;i<count;i++) history[at+i].Write(output);
                replayBytes+=(int)batch.Length+11;
                batch.Position=0;
                using var records=new BinaryReader(batch);
                if(guest.Receive(0,records)!=Verdict.Applied) throw new InvalidOperationException($"history refused at {at}");
                guest.Tick(0,false);
                if(at==0)
                {
                    Require(before.shape==GroundDigest.Of(edge,z).shape,"early replay leaves the landing intact");
                    tail.Position=0;
                    Require(guest.Receive(0,input)==Verdict.Applied,"live furrow during replay");
                    while(!GroundDigest.Ready) yield return null;
                }
                if(GroundDigest.Of(edge,z).shape!=after.shape) throw new InvalidOperationException($"landing changed during replay at {at}");
            }
            Say($"fallback history {replayBytes} framed bytes after landing, excluding the live furrow");
            while(GroundLog.Order.Count<history.Count) { guest.Tick(0,false); yield return null; }
            while(!GroundDigest.Ready) yield return null;
            Require(after==GroundDigest.Of(edge,z),"replay replaces the landing with the same order, blocks and heights");
        }

        static bool Waiting()
        {
            foreach(var key in GroundLedger.Current.crowded) return key.x!=int.MinValue;
            return false;
        }

        static double2 near;
        static int Longest(out double mean)
        {
            int longest=0, n=0;
            long all=0;
            foreach(var block in GroundLedger.Current.blocks.Values)
            {
                longest=Math.Max(longest,block.Load);
                all+=block.Load;
                n++;
            }
            mean=(double)all/Math.Max(1,n);
            foreach(var pair in GroundLedger.Current.blocks)
            {
                var block=pair.Value;
                if(block.Load<longest*.8f) continue;
                int small=0, bank=0, open=0;
                foreach(int id in block.kept)
                {
                    var op=GroundLedger.Current.ops[id];
                    if(op.radius<.6f) small++;
                    if(op.side>0) bank++;
                }
                if(block.born!=null) foreach(int b in block.born) if(b>0) open++;
                var c=(float3)pair.Key*4+2;
                Say($"block {c.x-near.x:F0}, {c.y-Turf(near.x,near.y):F0}, {c.z-near.y:F0}: {block.kept.Length} kept, {small} small, {bank} with a bank, {block.fresh.Count} fresh, {open} of 512 open");
            }
            return longest;
        }

        // A week of digging by hand in one hole. The price of a bite must not
        // grow with the number of bites before it.
        static IEnumerator Crowd()
        {
            var (x,z)=Spot(44,2,30,2);
            place(World(x-8.5,Surface(x-8.5,z),z),0);
            yield return Frames(200);
            var random=new System.Random(5);
            Start();
            for(int i=0;i<150;i++) { yield return null; Count(); }
            Tell("0 strokes, idle");
            double freed=0;
            int crumbs=0, bites=0;
            near=new double2(x,z);
            GroundChange Bite()
            {
                double a=random.NextDouble()*2*Math.PI, r=5.5*Math.Sqrt(random.NextDouble());
                double px=x+r*Math.Cos(a), pz=z+r*Math.Sin(a);
                // Like a pilot who leaves the deepest hole alone.
                for(int i=0;i<4 && Top(px,pz)<Turf(px,pz)-6;i++)
                {
                    a=random.NextDouble()*2*Math.PI;
                    px=x+r*Math.Cos(a);
                    pz=z+r*Math.Sin(a);
                }
                return Dig(px,Top(px,pz)-.12f,pz,.62f);
            }
            double early=0, late=0;
            foreach(int goal in new[]{100,300,600,1000,1500,2000})
            {
                while(bites<goal)
                {
                    GroundJudge.Ask(0,Bite(),got=>freed+=got.Volume);
                    if(++bites%3==0) yield return null;
                    while(!GroundJudge.Idle || GroundLedger.Behind) yield return null;
                }
                yield return Settle();
                for(int i=0;i<3000 && Waiting();i++) yield return null;
                double wait=0, top=0, sight=0;
                int answers=0, records=GroundLedger.Count;
                Start();
                for(int i=0;i<300;i++)
                {
                    if(i%15==0)
                    {
                        double asked=Time.realtimeSinceStartupAsDouble;
                        bool first=true;
                        bites++;
                        GroundJudge.Ask(0,Bite(),got=>
                        {
                            freed+=got.Volume;
                            if(!first) return;
                            first=false;
                            double ms=1000*(Time.realtimeSinceStartupAsDouble-asked);
                            wait+=ms;
                            top=Math.Max(top,ms);
                            answers++;
                        });
                    }
                    yield return null;
                    Count();
                    sight=Math.Max(sight,DugGround.Latency);
                }
                Tell($"{goal} bites, digging two a second");
                crumbs+=GroundLedger.Count-records-answers;
                int longest=Longest(out double mean);
                Say($"{goal} bites: {GroundLedger.Count} records, {freed:F0} m3, an answer after {wait/answers:F1} ms mean {top:F1} worst, mesh after {1000*sight:F0} ms at most, {longest} strokes in the longest block, {mean:F0} on average");
                if(goal==300) early=sum[1]/frames+sum[2]/frames+sum[3]/frames;
                late=sum[1]/frames+sum[2]/frames+sum[3]/frames;
                yield return Settle();
            }
            Say($"main thread work of digging {early:F2} ms a frame after 300 bites, {late:F2} ms after 2000. {crumbs} extra records for loose pieces in 120 bites");
            Require(late<early*1.6+.5,"a bite costs the same after 2000 as after 300");
            yield return shot("dig-crowd",World(x-8,Surface(x-8,z)+2.4f,z-3),World(x,Turf(x,z)-1.5f,z),62);
            yield return shot("dig-crowd-floor",World(x-5.5,Turf(x,z)+.4f,z-1),World(x+1,Turf(x,z)-4.5f,z+1),62);
            int limit=Longest(out double usual);
            Require(limit<700 && usual<130,$"a list ends at what still shows, {limit} strokes of {GroundLedger.Count}");
            Require(Floating(x,z,out int pieces,out float volume)==0,$"nothing hangs in the air ({pieces} specks below the size that is looked for, {volume:F3} m3)");
        }

        // Every piece of rock or soil in the box that is not joined to the rest.
        static int Floating(double x,double z,out int specks,out float volume)
        {
            const float step=.14f;
            const int side=100, tall=80;
            float low=Turf(x,z)-9;
            var solid=new bool[side*side*tall];
            for(int k=0;k<side;k++)
            for(int i=0;i<side;i++)
            {
                double px=x+(i-side/2)*step, pz=z+(k-side/2)*step;
                if(!GroundLedger.TryField(px,pz,out var field)) continue;
                var c=field.At(px,pz);
                for(int j=0;j<tall;j++) solid[(j*side+k)*side+i]=field.Evaluate(px,low+j*step,pz,c).distance<0;
            }
            var group=new Queue<(int,int,int)>();
            int Flood(int i,int j,int k)
            {
                int n=0;
                group.Enqueue((i,j,k));
                solid[(j*side+k)*side+i]=false;
                while(group.Count>0)
                {
                    var (a,b,c)=group.Dequeue();
                    n++;
                    for(int e=-1;e<=1;e++) for(int f=-1;f<=1;f++) for(int g=-1;g<=1;g++)
                    {
                        int p=a+e, q=b+f, r=c+g;
                        if((uint)p>=side || (uint)q>=tall || (uint)r>=side || !solid[(q*side+r)*side+p]) continue;
                        solid[(q*side+r)*side+p]=false;
                        group.Enqueue((p,q,r));
                    }
                }
                return n;
            }
            for(int k=0;k<side;k++) for(int i=0;i<side;i++) if(solid[k*side+i]) Flood(i,0,k);
            int pieces=0;
            specks=0;
            volume=0;
            for(int j=0;j<tall;j++) for(int k=0;k<side;k++) for(int i=0;i<side;i++)
            {
                if(!solid[(j*side+k)*side+i]) continue;
                float v=Flood(i,j,k)*step*step*step;
                volume+=v;
                if(v>.02f) { pieces++; Say($"a piece of {v:F3} m3 hangs at {(i-side/2)*step:F1}, {low+j*step-Turf(x,z):F1}, {(k-side/2)*step:F1}"); }
                else specks++;
            }
            return pieces;
        }

        // Down to sixty metres, with side galleries.
        static IEnumerator Deep()
        {
            var (x,z)=Spot(60,2,30,3);
            place(World(x-9,Surface(x-9,z),z),0);
            yield return Frames(200);
            float turf=Turf(x,z);
            GroundJudge.Now(0,Dig(x+20,turf,z,.5f));
            yield return Settle();
            double flora=0;
            for(float d=0;d<62;d+=2.5f)
            {
                double answer=0, asked=Time.realtimeSinceStartupAsDouble;
                float got=0;
                Start();
                GroundJudge.Ask(0,Dig(x,turf-d,z,1.45f,new float3(0,-2.5f,0)),y=> { got+=y.Volume; answer=Time.realtimeSinceStartupAsDouble-asked; });
                do { yield return null; Count(); } while(!DugGround.Idle);
                if(d%10==0) Tell($"shaft at {d:F0} m, {got:F1} m3 after {1000*answer:F0} ms");
                if(d>=10) flora=Math.Max(flora,worst[2]);
                if(d is not (10 or 20 or 40 or 60)) continue;
                Start();
                for(int i=0;i<3;i++)
                {
                    GroundJudge.Ask(0,Dig(x+i*2.5,turf-d-1,z,1.45f,new float3(2.5f,0,0),true),_=>{});
                    do { yield return null; Count(); } while(!DugGround.Idle);
                }
                var op=GroundLedger.Current.ops[^1];
                Tell($"gallery at {d:F0} m, bounds {op.high.x-op.low.x:F0} x {op.high.y-op.low.y:F0} x {op.high.z-op.low.z:F0} m, bank {op.side:F1} m");
                Require(op.side==0,$"a gallery {d:F0} m down does not reach for the turf");
            }
            Say($"{GroundLedger.Count} strokes, {GroundLedger.Current.chunks.Count} chunks, {GroundLedger.Current.open.Count} open squares, plants {flora:F1} ms worst below 10 m");
            Require(GroundLedger.Current.chunks.Count<260 && Top(x,z)<turf-61,"the shaft is open to the bottom and wakes only its own chunks");
        }

        static void Where(string label)
        {
            var f=Feet;
            double x=East+f.x, z=North+f.z, y=game.Local.Position.y+f.y;
            Say($"{label}: feet {y-Turf(x,z):F2} m from turf, {y-Top(x,z):F2} m from the highest surface here, {GroundLedger.Count} strokes, hopper {game.Cutter.Hopper:F1}, says '{game.Message}'");
        }
        static float Depth()
        {
            var f=Feet;
            return Turf(East+f.x,North+f.z)-(game.Local.Position.y+f.y);
        }

        // Only the soil hose and the keys: a pit in front, a shaft under the feet, a ramp back
        // out, a gallery to stand in, and the spoil on a heap.
        static IEnumerator Keys()
        {
            var (x,z)=Spot(40,2,30,0);
            place(World(x,Surface(x,z),z),0);
            yield return Frames(200);
            yield return Hose();
            Face(0,62);
            yield return Frames(30);
            Start();
            Trigger(true);
            for(int i=0;i<600;i++)
            {
                Face(28*Mathf.Sin(i*.021f),56+12*Mathf.Sin(i*.0083f));
                yield return null;
                Count();
            }
            Trigger(false);
            Tell($"holding the button for 20 s, {GroundLedger.Count} strokes, hopper {game.Cutter.Hopper:F1} m3");
            yield return Settle();
            var eye=game.eyes.transform.position;
            var at=eye+game.eyes.transform.forward*2.2f;
            yield return shot("dig-keys-dug",eye+Vector3.up*.2f,at,64);
            yield return shot("dig-keys-side",at+new Vector3(3.2f,2.2f,-3.2f),at,55);
            Require(game.Cutter.Hopper>8,"a pilot who sweeps the cutter fills the hopper");
            // The very first bite also loads the code. The next place shows
            // what a new piece of ground costs.
            place(World(x+18,Surface(x+18,z),z),0);
            yield return Frames(90);
            Face(0,62);
            yield return Frames(10);
            Start();
            Trigger(true);
            for(int i=0;i<90;i++) { yield return null; Count(); }
            Trigger(false);
            Tell("the first three seconds of digging in another place");
            yield return Settle();

            place(World(x-16,Surface(x-16,z),z),0);
            yield return Frames(60);
            Trigger(true);
            for(int i=0;i<900 && Depth()<9;i++)
            {
                Face(i*4,80);
                yield return null;
                if(i%90==89) Where($"digging under my feet for {(i+1)/30} s");
            }
            Trigger(false);
            yield return Settle();
            Where("at the bottom");
            Require(Depth()>8,"a pilot follows his own shaft down");
            yield return shot("dig-keys-shaft",World(x-14,Turf(x-14,z)+2.4f,z-2),World(x-16,Turf(x-16,z)-2,z),62);

            // Out again: cut steps into the wall and climb them.
            int steps=0, idle=0, turn=0;
            IEnumerator Bite(float pitch)
            {
                Face(turn,pitch);
                Trigger(true);
                yield return Frames(18);
                Trigger(false);
            }
            IEnumerator Climb(int frames,params Key[] keys)
            {
                Press(keys);
                yield return Frames(frames);
                Press();
                yield return Frames(4);
            }
            for(;steps<70 && Depth()>.6f;steps++)
            {
                float from=Depth();
                yield return Bite(-38);
                yield return Bite(8);
                yield return Climb(40,Key.W,Key.Space);
                if(steps%8==7) Where($"after {steps+1} steps");
                if(Depth()<from-.2f) { idle=0; continue; }
                // Too high. Walk up to it, take the knee-high part and try again.
                yield return Climb(20,Key.W);
                yield return Bite(26);
                yield return Climb(40,Key.W,Key.Space);
                if(Depth()<from-.2f) { idle=0; continue; }
                if(++idle<2) continue;
                idle=0;
                turn+=70;
            }
            Press();
            Where("out");
            Require(Depth()<1,$"he cuts {steps} steps and climbs back to the turf");
            yield return shot("dig-keys-steps",World(x-14,Turf(x-14,z)+3.2f,z-6),World(x-16,Turf(x-16,z)-2,z+4),66);
            yield return Settle();
        }

        // Loose earth from the hand, from the hopper, on the flat, into a pit
        // and at the edge of one.
        static IEnumerator Pour()
        {
            var (x,z)=Spot(46,2,30,1);
            place(World(x,Surface(x,z),z),0);
            yield return Frames(120);
            yield return Hose();
            typeof(GroundTool).GetField("hopper",Any).SetValue(game.Cutter,20f);
            Face(0,86);
            Trigger(true,MouseButton.Right);
            for(int i=0;i<600;i++)
            {
                yield return null;
                if(i%60==59) Where($"pouring at my feet, frame {i+1}, {GroundLedger.Shown(OceanWorld.World)} shown");
            }
            Trigger(false);
            float ridden=-Depth();
            yield return Settle();
            yield return Frames(90);
            Where("after letting go");
            float gained=0;
            for(int k=-60;k<=60;k++)
            for(int i=-60;i<=60;i++) gained+=(Top(x+i*.15,z+k*.15)-Turf(x+i*.15,z+k*.15))*.0225f;
            float spent=20-game.Cutter.Hopper;
            Say($"at my feet {spent:F2} m3 left the canister, the ground gained {gained:F2} m3, feet {ridden:F2} m up while pouring and {-Depth():F2} m after");
            Require(spent>1 && gained>.7f*spent && gained<1.3f*spent,"what is poured at the pilot's feet arrives there");
            Require(math.abs(ridden+Depth())<.5f,"he stands on the earth he paid for, not on a promise");
            GroundLedger.Reset();
            yield return Frames(60);
            place(World(x,Surface(x,z),z),0);
            yield return Frames(60);
            Face(0,42);
            typeof(GroundTool).GetField("hopper",Any).SetValue(game.Cutter,20f);
            Trigger(true,MouseButton.Right);
            for(int i=0;i<900 && game.Cutter.Hopper>.05f;i++) { yield return null; Count(); }
            Trigger(false);
            yield return Settle();
            Where("after pouring in front of me");
            float top=0, spread=0;
            double heapX=0, heapZ=0;
            for(int k=-40;k<=40;k++)
            for(int i=-40;i<=40;i++)
            {
                double px=x+i*.2, pz=z+k*.2;
                float rise=Top(px,pz)-Turf(px,pz);
                spread+=math.max(0,rise)*.04f;
                if(rise>top) { top=rise; heapX=px; heapZ=pz; }
            }
            Say($"20 m3 from the hand: a heap {top:F2} m high that holds {spread:F1} m3 in {GroundLedger.Count} records");
            Require(top<2.4f && spread>14 && spread<24,"20 m3 from the hand make one low heap, not a tower");
            yield return shot("dig-poured",World(heapX+4,Turf(heapX,heapZ)+2.2f,heapZ-4),World(heapX,Turf(heapX,heapZ)+.5f,heapZ),55);

            float Hangs(double cx,double cz)
            {
                // Air under earth, anywhere in the heap.
                float worst=0;
                for(int k=-30;k<=30;k++)
                for(int i=-30;i<=30;i++)
                {
                    double px=cx+i*.15, pz=cz+k*.15;
                    if(!GroundLedger.TryField(px,pz,out var field)) continue;
                    float y=Top(px,pz), air=0;
                    var c=field.At(px,pz);
                    for(float d=.1f;d<3;d+=.1f) if(field.Evaluate(px,y-d,pz,c).distance>0) air+=.1f;
                    worst=math.max(worst,air);
                }
                return worst;
            }
            float gap=Hangs(heapX,heapZ);
            Require(gap<.25f,FormattableString.Invariant($"no air under the heap ({gap:F2} m)"));

            // Into a pit and over its edge.
            x-=16;
            float turf=Turf(x,z);
            for(int i=0;i<3;i++) GroundJudge.Now(0,Dig(x-2,turf-.8-i*1.1,z,1.6f,new float3(4,0,0),true));
            yield return Settle();
            foreach(var (label,px) in new[]{("the floor of a pit",x),("the edge of a pit",x+4.4)})
            {
                float before=0, after=0, asked=0, held=0;
                float Sum()
                {
                    float sum=0;
                    for(int k=-60;k<=60;k++) for(int i=-60;i<=60;i++) sum+=Top(x+i*.12,z+k*.12)*.0144f;
                    return sum;
                }
                before=Sum();
                for(int i=0;i<8;i++) { asked+=.6f; held+=GroundJudge.Now(0,GroundJudge.Heap(px,Top(px,z),z,.6f,0,0,0)).poured; }
                yield return Settle();
                after=Sum();
                Say($"{asked:F1} m3 at {label}: {held:F2} m3 left the hopper, the ground gained {after-before:F2} m3");
                Require(held>.7f*asked && math.abs(after-before-held)<.3f*asked,$"what is poured at {label} arrives there");
            }
            yield return shot("dig-poured-pit",World(x-6,turf+3,z-6),World(x,turf-1.5f,z),58);

            // Dug and poured again and again, the earth must not multiply.
            GroundLedger.Reset();
            yield return Frames(30);
            var sum0=GroundJudge.Now(0,Dig(x,turf-1,z,1.6f,new float3(3,0,0),true));
            float load=sum0.Volume*GroundJudge.Bulk;
            Say($"{sum0.Volume:F2} m3 of firm ground make a load of {load:F2} m3");
            for(int round=0;round<3;round++)
            {
                double hx=x+12+round*8;
                float poured=GroundJudge.Now(0,GroundJudge.Heap(hx,Turf(hx,z),z,load,0,0,0)).poured;
                var back=GroundJudge.Now(0,Dig(hx,Turf(hx,z)+.9f,z,3.2f));
                Say($"round {round}: poured {poured:F2} m3, dug back {back.spoil:F2} m3 of spoil");
                // Spoil has its bulk already and must not swell a second time.
                Require(back.spoil<poured*1.08f,"earth does not multiply");
                float hopper=0;
                load=GroundTool.Bank(ref hopper,back);
            }
        }

        // Dig the ground away from under the parked ship.
        static IEnumerator Ship()
        {
            float turf=Surface(East,North), deck=game.Local.Position.y;
            place(World(East+20,Surface(East+20,North+6),North+6),0);
            yield return Frames(120);
            double e=East, n=North;
            GroundJudge.Now(0,GroundJudge.Heap(e+3,turf,n,60,6,0,0));
            Require(GroundLedger.Count==0,"no earth lands on a parked ship");
            var eye=World(East+15,turf+3,North+13);
            var aim=World(East,turf+1,North);
            // A shallow scrape under one side first.
            GroundJudge.Now(0,Dig(e-8,turf+.7,n-14,1.7f,new float3(0,0,28),true));
            yield return Settle();
            yield return Frames(200);
            Say($"after a shallow scrape: ship moved {game.Local.Position.y-deck:F2} m, hovering {game.Hovering}, legs {game.damage.LegsIntact}");
            for(int lift=0;lift<2;lift++)
            for(int k=-4;k<=4;k++)
                GroundJudge.Now(0,Dig(e+k*2.6,turf-.4-lift*1.4,n-14,1.7f,new float3(0,0,28),true));
            float highest=0;
            for(int i=0;i<600;i++)
            {
                yield return null;
                highest=math.max(highest,-game.Local.Velocity.y);
                if(i>60 && DugGround.Idle && !game.Hovering) break;
            }
            yield return Frames(200);
            var pose=game.Rotation;
            float low=float.MaxValue;
            foreach(var foot in LandingGear.Feet)
            {
                var p=pose*foot;
                low=math.min(low,game.Local.Position.y+p.y-Top(East+p.x,North+p.z));
            }
            foreach(var station in LandingSupport.Stations)
            {
                var p=pose*station;
                low=math.min(low,game.Local.Position.y+p.y-Top(East+p.x,North+p.z));
            }
            Say($"ground under the ship is {Top(e,n)-turf:F2} m from turf. She fell at up to {highest:F1} m/s, moved {game.Local.Position.y-deck:F2} m, leans {Vector3.Angle(pose*Vector3.up,Vector3.up):F1} deg, hovering {game.Hovering}, legs {game.damage.LegsIntact}, lowest part {low:F2} m over the ground");
            yield return shot("dig-ship",eye,aim,62);
            yield return shot("dig-ship-low",World(e+13,turf+.6f,n+3),World(e,turf-.8f,n),66);
            Require(game.Local.Position.y<deck-1.2f && !game.Hovering && low<.6f && low>-1.2f,"a ship whose ground is dug away falls and comes to rest on what is left");
        }

        // Everything a changed client could ask of the host.
        static IEnumerator Guest()
        {
            yield return Frames(60);
            var crew=game.Crew;
            void Set(string name,object value) => typeof(CrewSession).GetProperty(name,Any).GetSetMethod(true).Invoke(crew,new[]{value});
            float turf=Surface(East,North);
            CrewPilot New(int id) => new() { Peer=id, Leader=id, Aboard=id, Dock=id, Name="P"+id, Frame=new CrewFrame { World=0,
                Latitude=game.Latitude, Longitude=game.SurfaceAngle, Altitude=game.Local.Position.y, Rotation=game.Rotation, Landed=true, Outside=true,
                Feet=World(East+14,Surface(East+14,North),North) } };
            var guest=New(1);
            Set("IsHost",true);
            Set("Me",New(0));
            Set("Pilots",new[]{New(0),guest});
            using var link=new CrewTransport();
            typeof(CrewSession).GetField("link",Any).SetValue(crew,link);
            var ground=new CrewTerrain(crew,game);
            using var gear=new CrewGear(crew,game);
            var channels=typeof(CrewSession).GetField("channels",Any);
            var previous=channels.GetValue(crew);
            channels.SetValue(crew,new CrewReplica[]{ground,gear});
            var active=(IDictionary)typeof(CrewGear).GetField("active",Any).GetValue(gear);
            void Select(GripMode mode,uint before)
            {
                var pack=new ItemStack[ItemStore.Pack];
                pack[0]=ItemStack.Of(Inventory.Tool.Grip);
                pack[0].Mode=mode;
                active[1]=new CrewGear.State { Pack=pack, Equipped=Inventory.Tool.Grip, Held=Inventory.Tool.Grip, BeforeSelection=before };
            }
            Select(GripMode.Dig,0);
            ground.Joined(1);
            var peers=(IDictionary)typeof(CrewTerrain).GetField("cursors",Any).GetValue(ground);
            uint asked=0;
            byte known=0;
            double gx=East+14, gz=North;
            float Held() => (float)peers[1].GetType().GetField("hopper",Any).GetValue(peers[1]);
            bool Ask(GroundChange c)
            {
                using var m=new MemoryStream();
                using var w=new BinaryWriter(m);
                w.Write(++asked);
                w.Write((byte)0);
                c.Write(w);
                w.Write(known);
                m.Position=0;
                using var r=new BinaryReader(m);
                bool kept=ground.Receive(1,r)!=Verdict.Malformed;
                while(!GroundJudge.Idle) GroundJudge.Tick();
                return kept;
            }
            bool Send(string what,GroundChange c,bool wanted)
            {
                for(int i=0;i<3;i++) ground.Tick(1,false);
                int before=GroundLedger.Count;
                bool kept=Ask(c);
                bool accepted=GroundLedger.Count>before;
                Say($"guest asks for {what}: connection kept {kept}, accepted {accepted}, his hopper {Held():F2} m3");
                Require(accepted==wanted,(wanted?"the host allows ":"the host refuses ")+what);
                return accepted;
            }
            float At(double x) => Surface(x,gz);
            Send("a pour from an empty hopper",GroundJudge.Heap(gx+2,At(gx+2),gz,.6f,0,0,0),false);
            Send("an ordinary bite at 2 m",Dig(gx+2,At(gx+2)-.1f,gz,.8f),true);
            float first=Held();
            Require(first>.5f,"the host keeps the guest's hopper");
            Send("a second bite joined to it",Dig(gx+3,At(gx+3)-.2f,gz+1,.8f,new float3(-1,0,-1)),true);
            Send("a bite 40 m away",Dig(gx+40,At(gx+40)-.1f,gz,.8f),false);
            Send("a 63 m trench in one stroke",Dig(gx+2,At(gx)-1,gz,.8f,new float3(63,0,0),true),false);
            Send("a stroke wider than the tool",Dig(gx+2,At(gx+2)-.5f,gz,2),false);
            Send("a bore 200 m straight under him",Dig(gx+1,At(gx)-200,gz,.8f),false);
            Send("a stroke that ends out of reach",Dig(gx+4,At(gx+4)-.3f,gz,.8f,new float3(0,-9,0)),false);
            Send("a heap of 6 m on the ship",new GroundChange(GroundKind.Fill,East+3,turf+4.4f,North,new float3(0,0,8),6,0,added:Matter.Spoil),false);
            float held=Held();
            var pour=GroundJudge.Heap(gx+2.6,Top(gx+2.6,gz-2.4),gz-2.4,.6f,0,0,0);
            active[1]=new CrewGear.State { Held=Inventory.Tool.Builder, Equipped=Inventory.Tool.Builder, BeforeSelection=asked };
            Send("a pour while building",pour,false);
            Select(GripMode.Dig,asked+1);
            Send("a delayed pour from the previous Dig selection",pour,false);
            Require(Held()==held,"neither refused pour spends soil");
            Send("an honest pour",pour,true);
            Require(Held()<held-.3f,"the pour is taken from his hopper");
            Send("a pour on his own feet",GroundJudge.Heap(gx,At(gx),gz,.6f,0,0,0),false);
            GroundChange Mound(float crest,float rise) => new(GroundKind.Fill,GroundForm.Pad,
                new double3(gx+2.6,Top(gx+2.6,gz+2.4)+rise,gz+2.4),default,.5f,crest,0);
            peers[1].GetType().GetField("hopper",Any).SetValue(peers[1],.3f);
            Send("a mound that costs more than he holds",Mound(1.4f,.5f),false);
            Send("a small one that was on its way to the top of it",Mound(.2f,.16f),false);
            known=(byte)peers[1].GetType().GetField("refusals",Any).GetValue(peers[1]);
            peers[1].GetType().GetField("credit",Any).SetValue(peers[1],0f);
            Require(Ask(Mound(.2f,.16f)),"a pour sent too soon keeps the connection");
            Send("a pour above the one sent too soon",Mound(.2f,.16f),false);
            known=(byte)peers[1].GetType().GetField("refusals",Any).GetValue(peers[1]);
            Send("the same after he let go",Mound(.2f,.16f),true);
            byte Refusals() => (byte)peers[1].GetType().GetField("refusals",Any).GetValue(peers[1]);
            byte told=Refusals();
            Send("a mound out of his reach",new GroundChange(GroundKind.Fill,GroundForm.Pad,
                new double3(gx+30,Top(gx+30,gz),gz),default,.5f,.2f,0),false);
            Require(Refusals()==told+1,"a pour that never reaches the ground is answered and counted");
            var order=new List<int>();
            GroundJudge.Ask(0,Dig(gx+2,At(gx+2)-.3f,gz-1,.5f),got=>{ if(!got.crumb) order.Add(1); });
            GroundJudge.Reject(_=>order.Add(2));
            while(!GroundJudge.Idle) GroundJudge.Tick();
            Require(order.Count==2 && order[0]==1,"a refusal waits behind the stroke that was asked before it");
            // Two askers want the same earth, a third digs elsewhere.
            object one=new(), two=new(), three=new();
            var twin=Dig(gx+2,At(gx+2)-1.2f,gz+5,.5f);
            float gained=0, second=0;
            int answers=0;
            GroundJudge.Ask(0,twin,got=>{ if(!got.crumb) { gained=got.Volume; answers++; } },who:one);
            GroundJudge.Ask(0,twin,got=>{ if(!got.crumb) { second=got.Volume; answers++; } },who:two);
            GroundJudge.Ask(0,Dig(gx+2,At(gx+2)-1.2f,gz+35,.5f),got=>{ if(!got.crumb) answers++; },who:three);
            Require(GroundJudge.Working==2,"strokes in different ground are measured side by side, those in one place are not");
            while(!GroundJudge.Idle) GroundJudge.Tick();
            Require(answers==3 && gained>0 && second==0,"each stroke is answered once and the same earth is paid once");
            guest.Frame.Feet=World(East+7,Surface(East+7,North),North);
            // One small heap under the hull hurts nobody. It must stop growing
            // before it lifts the ship.
            float Clearance()
            {
                float gap=float.MaxValue;
                foreach(var station in LandingSupport.Stations)
                {
                    var p=game.Rotation*station;
                    gap=math.min(gap,game.Local.Position.y+p.y-Top(East+p.x,North+p.z));
                }
                return gap;
            }
            int poured=0;
            for(int count=-1;count!=GroundLedger.Count && poured<60;poured++)
            {
                count=GroundLedger.Count;
                peers[1].GetType().GetField("hopper",Any).SetValue(peers[1],5f);
                for(int i=0;i<3;i++) ground.Tick(1,false);
                Ask(GroundJudge.Heap(East+3,Top(East+3,North),North,.6f,0,0,0));
            }
            Say($"{poured-1} pours under the hull, then no more. {Clearance():F2} m of air left between the earth and the ship");
            Require(poured is >1 and <60 && Clearance()>.03f,"a heap under the ship stops growing before it touches her");
            channels.SetValue(crew,previous);
            ground.Dispose();
            typeof(CrewSession).GetField("link",Any).SetValue(crew,null);
            Set("IsHost",false);
            Set("Me",null);
            Set("Pilots",Array.Empty<CrewPilot>());
        }
    }
}
#endif

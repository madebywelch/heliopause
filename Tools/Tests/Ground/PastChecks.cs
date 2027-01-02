using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Long histories without a scene or an engine: whatever GroundPast packs
    // has to come back bit for bit, for a crash and for a friend who returns.
    // Only for a process of its own, since it fills the ledger by hand.
    static class PastChecks
    {
        internal static void Run(Action<bool,string> check,Action<string> say,int strokes=720000)
        {
            var random=new Unity.Mathematics.Random(7);
            var worlds=new[] { 0,2 };
            GroundChange Stroke(int world,int i)
            {
                double x=random.NextDouble(-4000,4000), z=random.NextDouble(-4000,4000);
                float y=random.NextFloat(-30,90);
                var run=random.NextFloat3(-3,3);
                return (i%5) switch
                {
                    0 => new GroundChange(GroundKind.Fill,(GroundForm)random.NextInt(0,3),new double3(x,y,z),run,1.3f,.4f,(uint)i,world),
                    1 => new GroundChange(GroundKind.Fill,x,y,z,run,2,(uint)i,false,Matter.Spoil,world),
                    2 => new GroundChange(GroundKind.Dig,x,y,z,run,random.NextFloat(.3f,6),(uint)i,true,world:world),
                    _ => new GroundChange(GroundKind.Dig,(GroundForm)random.NextInt(0,4),new double3(x,y,z),run,1.1f,0,(uint)i,world),
                };
            }
            // The first look makes the ledger of a world.
            foreach(int w in worlds) GroundLedger.Shape(w,new GroundChange(GroundKind.Fill,GroundForm.Round,default,default,1,0,0,w));
            var order=new List<GroundRecord>();
            var ops=new Dictionary<int,List<GroundOp>> { [0]=new(),[2]=new() };
            long before=GC.GetTotalMemory(true);
            var packing=new List<double>();
            for(int i=0;i<strokes;i++)
            {
                int w=worlds[i%3==0?1:0];
                GroundRecord record;
                if(i%997==5) record=new GroundRecord(w,i%50,new GroundStroke(GroundStroke.Op.Furrow,w,i%4000,-i%4000,1,2,new Vector2(.6f,.8f),8,.4f,.3f,2,(uint)i));
                else if(i%997==6) record=new GroundRecord(w,new GroundChange(GroundKind.Dig,GroundForm.Round,new double3(i%900,4,9),default,.4f,GroundChange.BlockMark,(uint)i,w,Matter.Quartz));
                else record=new GroundRecord(w,Stroke(w,i));
                GroundLog.Order.Add(record);
                if(!record.Crash && !record.Change.Block)
                {
                    var world=GroundLedger.For(w);
                    var op=GroundLedger.Form(record.Change);
                    if(i%4!=0) (op.side,op.loose,op.top)=(random.NextFloat(1,30),random.NextFloat(-9,0),random.NextFloat(0,9));
                    if(i%101==1) op.tint=(half4)random.NextFloat4(.1f,1);
                    world.log.Add(record.Change);
                    world.ops.Add(op);
                    world.born.Add(i);
                    ops[w].Add(op);
                }
                order.Add(record);
                long start=System.Diagnostics.Stopwatch.GetTimestamp();
                GroundLedger.Pack();
                double took=(System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency;
                if(took>.05) packing.Add(took);
            }
            long both=GC.GetTotalMemory(true)-before;
            check(GroundLog.Order.Count==order.Count && GroundLog.Order.Tail.Count<GroundPast.Recent+GroundPast.Page,"only recent records stay whole");

            byte[] Bytes(in GroundRecord r)
            {
                using var bytes=new MemoryStream();
                using var w=new BinaryWriter(bytes);
                r.Write(w);
                return bytes.ToArray();
            }
            void Equal(int i)
            {
                var (a,b)=(GroundLog.Order[i],order[i]);
                if(a.World!=b.World || a.Slot!=b.Slot || !a.Change.Equals(b.Change) || !Bytes(a).AsSpan().SequenceEqual(Bytes(b)))
                    check(false,$"record {i} of {order.Count} comes back changed");
            }
            for(int i=0;i<order.Count;i++) Equal(i);
            check(true,"a returning guest reads the same order");
            for(int i=0;i<20000;i++) Equal(random.NextInt(order.Count));
            check(true,"and from any place in it");

            static bool Same(in GroundOp a,in GroundOp b) => a.x==b.x && a.y==b.y && a.z==b.z && a.radius==b.radius && a.settle==b.settle &&
                a.run.Equals(b.run) && a.low.Equals(b.low) && a.high.Equals(b.high) && a.side==b.side && a.loose==b.loose && a.top==b.top &&
                a.kind==b.kind && a.filter==b.filter && ((float4)a.tint).Equals((float4)b.tint) && a.level==b.level && a.fine==b.fine && a.live==b.live &&
                a.sand==b.sand && a.form==b.form && a.crest==b.crest && a.wall.Equals(b.wall);
            foreach(int w in worlds)
            {
                var world=GroundLedger.For(w);
                check(world.past.Count>0 && world.log.Count==ops[w].Count && world.ops.Count==ops[w].Count && world.born.Count==ops[w].Count,$"world {w} keeps every stroke");
                // As Relay does when a hull has moved the land.
                for(int n=0;n<5000;n++)
                {
                    int id=random.NextInt(ops[w].Count);
                    var op=ops[w][id];
                    op.side+=1;
                    op.top+=.25f;
                    ops[w][id]=world.ops[id]=op;
                }
                for(int id=0;id<ops[w].Count;id++) if(!Same(world.ops[id],ops[w][id])) check(false,$"shape {id} of world {w} comes back changed");
                check(float.IsNegativeInfinity(world.born[0]) && !float.IsNegativeInfinity(world.born[world.born.Count-1]),"old banks rest");
                // A hand at work stands behind the log and can take it back.
                int count=world.ops.Count;
                world.ops.Add(ops[w][0]);
                world.ops.RemoveAt(count);
                check(world.ops.Count==count && Same(world.ops[count-1],ops[w][count-1]),"a withdrawn stroke leaves the rest");
            }
            packing.Sort();
            long began=System.Diagnostics.Stopwatch.GetTimestamp();
            double sum=0;
            var all=GroundLedger.For(0).ops;
            for(int id=0;id<all.Count;id++) { all[id].Reach(out var low,out _); sum+=low.x; }
            double scan=(System.Diagnostics.Stopwatch.GetTimestamp()-began)*1000.0/System.Diagnostics.Stopwatch.Frequency;
            int shapes=all.Count;
            // A crash asks for what lies near it, and gets what a full look finds.
            began=System.Diagnostics.Stopwatch.GetTimestamp();
            var near=new List<int>(GroundLedger.Around(0,GroundLedger.For(0),100,200,300));
            double look=(System.Diagnostics.Stopwatch.GetTimestamp()-began)*1000.0/System.Diagnostics.Stopwatch.Frequency;
            var wanted=new List<int>();
            for(int id=0;id<ops[0].Count;id++) if(Math.Abs(ops[0][id].x-100)<300 && Math.Abs(ops[0][id].z-200)<300) wanted.Add(id);
            check(near.Count>0 && System.Linq.Enumerable.SequenceEqual(near,wanted),"a crash finds every stroke around it");
            string held=GroundLedger.ResidentHistory();
            order=null;
            ops=null;
            long packed=GC.GetTotalMemory(true)-before;
            say($"{strokes} records: {packed/1048576.0:F1} MiB packed, {(both-packed)/1048576.0:F1} MiB for the order and shapes alone as plain lists. {packing.Count} packings, median {packing[packing.Count/2]:F1} ms, worst {packing[^1]:F1} ms, all {shapes} shapes of a world read in {scan:F1} ms, those near a crash found in {look:F1} ms ({sum:F0}). {held}");
            GroundLog.Order.Clear();
            check(GroundLog.Order.Count==0 && GroundLog.Order.Past==0,"a new flight starts an empty order");
        }
    }
}

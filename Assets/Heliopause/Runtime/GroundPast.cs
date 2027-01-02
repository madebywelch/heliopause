using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Mathematics;

namespace Heliopause
{
    // A long shared flight outgrows plain lists. The newest records stay as
    // they are, and no solo or player-hosted flight ever holds more than that.
    // Older ones keep their raw stroke once, and what follows from it is
    // worked out again when somebody asks. Nothing is dropped, since a crash
    // can lay bare any stroke there ever was.
    static class GroundPast
    {
        internal const int Recent=32768, Page=4096;

        // Growing by doubling would hold up to twice the recent entries.
        internal static void Add<T>(List<T> recent,T value)
        {
            if(recent.Count==Recent && recent.Capacity<Recent+Page) recent.Capacity=Recent+Page;
            recent.Add(value);
        }
    }

    // Tool strokes of old pages are read from the ledger of their world, which
    // holds the same ones in the same order. One byte says which world.
    internal sealed partial class GroundOrder
    {
        const byte Whole=128, Other=255;
        readonly List<(byte[] kinds,int[] starts)> past=new();
        readonly Dictionary<int,GroundRecord> whole=new();
        readonly int[] strokes=new int[OceanWorld.WorldCount];
        // Where the last reader stopped. Most of them go on from there.
        readonly int[] counted=new int[OceanWorld.WorldCount];
        int page=-1, reached;

        internal int Past => past.Count*GroundPast.Page;

        // Packed pages refer to permanent ids, never the landing view's ids.
        internal GroundLedger.CatchUp rebuilding;
        IReadOnlyList<GroundChange> OrderedLog(int planet) =>
            rebuilding?.planet==planet ? rebuilding.world.log : GroundLedger.Log(planet);

        // After the ledger has taken the record, never between the two.
        internal void Pack()
        {
            if(File!=null) return;
            while(Tail.Count>=GroundPast.Recent+GroundPast.Page)
            {
                var kinds=new byte[GroundPast.Page];
                var starts=(int[])strokes.Clone();
                int first=Past;
                for(int i=0;i<kinds.Length;i++)
                {
                    var record=Tail[i];
                    if(record.Crash || record.Ice || record.Change.Block) kinds[i]=Other;
                    else
                    {
                        int id=strokes[record.World]++;
                        var log=OrderedLog(record.World);
                        kinds[i]=record.World;
                        if(log==null || id>=log.Count || !log[id].Equals(record.Change)) kinds[i]|=Whole;
                    }
                    if(kinds[i]>=Whole) whole.Add(first+i,record);
                }
                Tail.RemoveRange(0,kinds.Length);
                past.Add((kinds,starts));
            }
        }

        GroundRecord Recall(int i)
        {
            if(whole.TryGetValue(i,out var record)) return record;
            int wanted=i/GroundPast.Page, at=i%GroundPast.Page;
            var (kinds,starts)=past[wanted];
            if(page!=wanted || reached>at)
            {
                page=wanted;
                reached=0;
                starts.CopyTo(counted,0);
            }
            for(;reached<at;reached++)
                if(kinds[reached]!=Other) counted[kinds[reached]&~Whole]++;
            int world=kinds[at];
            return new GroundRecord(world,OrderedLog(world)[counted[world]]);
        }

        void Forget()
        {
            rebuilding=null;
            past.Clear();
            whole.Clear();
            Array.Clear(strokes,0,strokes.Length);
            page=-1;
        }
    }

    public static partial class GroundLedger
    {
        // The bank of an old stroke. It depends on all that came before, so it
        // is the one part of the shape that the stroke alone cannot give back.
        internal struct Bank { internal float side,loose,top; }

        internal sealed class Past
        {
            readonly List<(GroundChange[] log,Bank[] banks)> pages=new();
            readonly Dictionary<int,half4> tints=new();
            internal int Count => pages.Count*GroundPast.Page;
            internal long Bytes => pages.Count==0 ? 0 : (long)pages.Count*(
                MemoryMarshal.AsBytes(pages[0].log.AsSpan()).Length+MemoryMarshal.AsBytes(pages[0].banks.AsSpan()).Length);

            internal GroundChange Change(int id) => pages[id/GroundPast.Page].log[id%GroundPast.Page];
            internal GroundOp Op(int id)
            {
                var (log,banks)=pages[id/GroundPast.Page];
                var op=Form(log[id%GroundPast.Page]);
                var bank=banks[id%GroundPast.Page];
                (op.side,op.loose,op.top)=(bank.side,bank.loose,bank.top);
                if(tints.Count>0 && tints.TryGetValue(id,out var tint)) op.tint=tint;
                return op;
            }
            // A hull has moved the land, and with it the bank. The stroke stays.
            internal void Put(int id,in GroundOp op)
            {
                pages[id/GroundPast.Page].banks[id%GroundPast.Page]=new Bank { side=op.side,loose=op.loose,top=op.top };
                if(math.any((float4)op.tint!=0)) tints[id]=op.tint;
            }

            internal void Add(List<GroundChange> log,List<GroundOp> ops)
            {
                int first=Count;
                pages.Add((log.GetRange(0,GroundPast.Page).ToArray(),new Bank[GroundPast.Page]));
                for(int i=0;i<GroundPast.Page;i++) Put(first+i,ops[i]);
            }
        }

        // What hands are working on stands behind the log and stays recent. An
        // old bank came to rest long ago, so its time of birth is not kept.
        static void Pack(World world)
        {
            while(world.past!=null && world.log.Recent.Count>=GroundPast.Recent+GroundPast.Page)
            {
                world.past.Add(world.log.Recent,world.ops.Recent);
                world.log.Recent.RemoveRange(0,GroundPast.Page);
                world.ops.Recent.RemoveRange(0,GroundPast.Page);
                world.born.Recent.RemoveRange(0,GroundPast.Page);
                // Gather uses a small table from here on.
                world.slot=world.turn=Array.Empty<int>();
            }
        }

        internal static void Pack()
        {
            foreach(var world in worlds.Values) Pack(world);
            GroundLog.Order.Pack();
        }
    }
}

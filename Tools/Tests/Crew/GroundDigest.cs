using System;
using System.Collections.Generic;

namespace Heliopause
{
    // One number for the ground of this world: the order, everything that is
    // kept because of it and the surface itself, to the last bit. Two machines
    // that agree on it stand on the same ground. Copied beside the runtime by
    // the crew run and by Look/render.sh.
    static class GroundDigest
    {
        static ulong Mix(ulong hash,long value)
        {
            for(int i=0;i<8;i++) hash=(hash^(byte)(value>>8*i))*1099511628211UL;
            return hash;
        }

        internal static bool Ready => GroundJudge.Idle && DugGround.Idle && GroundLedger.Current?.crowded.Count is null or 0;

        // Order, what is kept, and the heights and depths around a place.
        internal static (ulong order,ulong kept,ulong shape) Of(double x,double z,int reach=20)
        {
            ulong order=14695981039346656037, kept=order, shape=order;
            foreach(char c in GroundLog.Capture()) order=Mix(order,c);
            if(GroundLedger.Current is GroundLedger.World world)
            {
                var open=new List<(int x,int z)>(world.open);
                open.Sort();
                foreach(var square in open) kept=Mix(Mix(kept,square.x),square.z);
                foreach(var op in world.ops)
                    foreach(float v in new[]{op.low.x,op.low.y,op.low.z,op.high.x,op.high.y,op.high.z,op.side,op.loose,op.top})
                        kept=Mix(kept,BitConverter.SingleToInt32Bits(v));
                var blocks=new List<(int x,int y,int z)>();
                foreach(var key in world.blocks.Keys) blocks.Add((key.x,key.y,key.z));
                blocks.Sort();
                foreach(var key in blocks)
                {
                    var block=world.blocks[new(key.x,key.y,key.z)];
                    kept=Mix(Mix(Mix(kept,key.x),key.y),key.z);
                    foreach(int id in block.kept) kept=Mix(kept,id);
                    foreach(int id in block.fresh) kept=Mix(kept,id);
                    if(block.born!=null) foreach(int born in block.born) kept=Mix(kept,born);
                }
            }
            for(int j=-2*reach;j<=2*reach;j++)
            for(int i=-2*reach;i<=2*reach;i++)
            {
                double e=x+i*.5, n=z+j*.5;
                float top=OceanWorld.Height(e,n);
                shape=Mix(shape,BitConverter.SingleToInt32Bits(top));
                if((i&3)!=0 || (j&3)!=0) continue;
                for(int k=1;k<=6;k++)
                    if(GroundLedger.Gap(e,top-k,n) is float gap) shape=Mix(shape,BitConverter.SingleToInt32Bits(gap));
            }
            return (order,kept,shape);
        }
    }
}

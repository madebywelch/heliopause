using System;
using Unity.Mathematics;

namespace Heliopause
{
    internal static partial class Stovecushion
    {
        // A refill can restore the height but never the old root ball.
        // The column index survives thinning. Only the accepted prefix of
        // the original strokes counts, before any tool previews at the end.
        internal static bool Uprooted(double east,double north)
        {
            const float reach=.15f;
            if(OceanWorld.World!=2 || GroundLedger.Current is not { } world || world.log.Count==0) return false;
            north=Math.IEEERemainder(north,2*Math.PI*OceanWorld.Radius);
            const int size=GroundField.Block;
            var key=((int)Math.Floor(east/size),(int)Math.Floor(north/size));
            if(!world.columns.ContainsKey(key) || !GroundLedger.TryField(east,north,out var field)) return false;
            var crown=field.At(east,north);
            var grain=new GroundField.Grain();
            foreach(int i in GroundLedger.Around(2,world,east,north,GroundLedger.Longest))
            {
                if(i>=world.log.Count) break;
                var op=world.ops[i];
                if(op.kind!=GroundKind.Dig) continue;
                var p=new float3((float)(east-op.x),crown.height-op.y,(float)(north-op.z));
                if(GroundField.Box(p,op)<=reach &&
                    GroundField.Cut(p,op,east,crown.height,north,crown,false,ref grain)<=reach) return true;
            }
            return false;
        }
    }
}

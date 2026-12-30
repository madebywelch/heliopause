using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using static Unity.Mathematics.math;

namespace Heliopause
{
    // Finds the strokes that still shape one four metre block. A bite whose
    // wall a later bite has taken away is only needed to say that there is air,
    // and one mark for each open metre says that as well. What stays is bounded
    // by the surface in the block, not by how long people have dug there.
    // The input is the result before it and the next few strokes in order, never
    // the clock, so every machine keeps the same strokes.
    [BurstCompile(FloatPrecision.Standard,FloatMode.Strict)]
    struct GroundThinning : IJob
    {
        const float Step=.2f;
        const int Side=28;              // Samples per axis. They reach GroundField.Near past each border
        const float First=-.7f;
        // Half a sample cell across, with some room for rough faces.
        const float Slack=.21f;
        const byte Whole=0, Open=1, Spoil=2, Mixed=3;

        [ReadOnly] public GroundField field;            // Its strokes are the candidates, all at rest
        [ReadOnly] public NativeArray<int> born;        // As GroundField.voids, for this block
        public double x, z;
        public float y;
        public NativeArray<bool> keep;
        public NativeArray<bool> open;                  // Cells far enough inside the air
        public NativeArray<bool> dropped;               // Whether a loose speck has gone with it

        public void Execute()
        {
            const int all=Side*Side*Side;
            int count=field.ops.Length, words=(count+63)/64;
            var state=new NativeArray<byte>(all,Allocator.Temp);
            var from=new NativeArray<int>(all,Allocator.Temp);
            var need=new NativeArray<ulong>(all*words,Allocator.Temp);
            var columns=new NativeArray<GroundField.Column>(Side*Side,Allocator.Temp);
            for(int k=0;k<Side;k++)
            for(int i=0;i<Side;i++) columns[k*Side+i]=field.At(X(i),Z(k));
            bool heaps=false;
            for(int c=0;c<count;c++) heaps|=field.ops[c].kind==GroundKind.Fill;
            for(int j=0;j<Side;j++)
            for(int k=0;k<Side;k++)
            for(int i=0;i<Side;i++)
            {
                int n=At(i,j,k);
                float turf=(Y(j)-columns[k*Side+i].height)*columns[k*Side+i].steep;
                if(field.pit.active) turf=max(turf,-field.pit.Cut(X(i),Y(j),Z(k),columns[k*Side+i].height));
                if(field.tube.active) turf=max(turf,-field.tube.Cut(X(i),Y(j),Z(k)));
                state[n]=turf>Slack?Open:turf<-Slack?Whole:Mixed;
                int cell=Cell(int3(i,j,k)), start=cell<0?0:born[cell];
                if(start==0) continue;
                state[n]=Open;
                from[n]=start-1;
            }
            for(int c=0;c<count;c++) Apply(c,words,state,from,need,columns,heaps);
            for(int j=0;j<Side;j++)
            for(int k=0;k<Side;k++)
            for(int i=0;i<Side;i++)
                if(state[At(i,j,k)]==Mixed) Refine(int3(i,j,k),words,state,from,need);
            Sweep(state);
            const int split=GroundField.Split;
            for(int j=0;j<split;j++)
            for(int k=0;k<split;k++)
            for(int i=0;i<split;i++)
            {
                const float width=GroundField.Block/(float)split;
                var corner=float3(i,j,k)*width-First;
                int3 low=(int3)ceil((corner-GroundField.Clear)/Step-.01f), high=(int3)floor((corner+width+GroundField.Clear)/Step+.01f);
                bool clear=true;
                for(int b=low.y;b<=high.y && clear;b++)
                for(int c=low.z;c<=high.z && clear;c++)
                for(int a=low.x;a<=high.x && clear;a++) clear=state[At(a,b,c)]==Open;
                open[(j*split+k)*split+i]=clear;
            }
            Select(words,state,need,columns);
        }

        // Every stroke that takes part in a wall stays. What only has to say
        // that there is air is said by as few of the others as possible, the
        // widest first.
        void Select(int words,NativeArray<byte> state,NativeArray<ulong> need,NativeArray<GroundField.Column> columns)
        {
            const float quarter=.25f*Step;
            int count=field.ops.Length;
            // One bit for each eighth of a sample that some stroke has to cover.
            var wanted=new NativeArray<byte>(state.Length,Allocator.Temp);
            for(int j=0;j<Side;j++)
            for(int k=0;k<Side;k++)
            for(int i=0;i<Side;i++)
            {
                int n=At(i,j,k), cell=Cell(int3(i,j,k));
                // Nobody asks this list about a point outside its block. Such a
                // point only counts where it shows how near the next wall is.
                if(cell<0?!Wall(state,int3(i,j,k)):open[cell]) continue;
                bool any=false, poured=false;
                for(int w=0;w<words;w++)
                    for(ulong left=need[n*words+w];left!=0;left&=left-1)
                    {
                        any=true;
                        poured|=field.ops[w*64+tzcnt(left)].kind==GroundKind.Fill;
                    }
                if(!any) continue;
                if(state[n]==Open && !poured) { wanted[n]=255; continue; }
                Keep(need,n,words);
            }
            var order=new NativeArray<int>(count,Allocator.Temp);
            for(int c=0;c<count;c++) order[c]=c;
            for(int a=1;a<count;a++)
            {
                int c=order[a], b=a;
                for(;b>0 && Before(c,order[b-1]);b--) order[b]=order[b-1];
                order[b]=c;
            }
            // First by strokes that reach well past the point, then by any.
            for(int o=0;o<2*count;o++)
            {
                int c=order[o%count];
                float inside=o<count?-.06f:0;
                var op=field.ops[c];
                if(op.kind==GroundKind.Fill) continue;
                Range(op,out var a,out var b);
                bool useful=false;
                for(int j=a.y;j<=b.y;j++)
                for(int k=a.z;k<=b.z;k++)
                for(int i=a.x;i<=b.x;i++)
                {
                    int n=At(i,j,k);
                    if(wanted[n]==0) continue;
                    var column=columns[k*Side+i];
                    for(int part=0;part<8;part++)
                    {
                        if((wanted[n]>>part&1)==0) continue;
                        double east=X(i)+((part&1)==0?-quarter:quarter), north=Z(k)+((part&4)==0?-quarter:quarter);
                        float height=Y(j)+((part&2)==0?-quarter:quarter);
                        var p=float3((float)(east-op.x),height-op.y,(float)(north-op.z));
                        if(GroundField.Box(p,op)>0) continue;
                        var grain=new GroundField.Grain();
                        if(GroundField.Cut(p,op,east,height,north,column,false,ref grain)>inside) continue;
                        wanted[n]&=(byte)~(1<<part);
                        useful=true;
                    }
                }
                if(useful) keep[c]=true;
            }
            for(int n=0;n<wanted.Length;n++) if(wanted[n]!=0) Keep(need,n,words);
        }

        void Keep(NativeArray<ulong> need,int n,int words)
        {
            for(int w=0;w<words;w++)
                for(ulong left=need[n*words+w];left!=0;left&=left-1) keep[w*64+tzcnt(left)]=true;
        }

        bool Before(int a,int b)
        {
            if(keep[a]!=keep[b]) return keep[a];
            float x=field.ops[a].radius, y=field.ops[b].radius;
            return x!=y?x>y:a<b;
        }

        // The samples that a stroke can reach.
        void Range(in GroundOp op,out int3 a,out int3 b)
        {
            op.Reach(out var low,out var high);
            var offset=float3((float)(op.x-x),op.y-y,(float)(op.z-z));
            a=max(0,(int3)ceil((offset+low-Slack-First)/Step));
            b=min(Side-1,(int3)floor((offset+high+Slack-First)/Step));
        }

        // The half metre cell that a sample lies in, or less than nought.
        static int Cell(int3 p)
        {
            var cell=(int3)floor((First+(float3)p*Step)*(GroundField.Split/GroundField.Block));
            return any(cell<0) || any(cell>=GroundField.Split)?-1:(cell.y*GroundField.Split+cell.z)*GroundField.Split+cell.x;
        }

        // Dust from between two bites that hangs in the air. Anything larger
        // than a fist has fallen as a stroke of its own.
        void Sweep(NativeArray<byte> state)
        {
            const int most=30;
            var seen=new NativeArray<bool>(state.Length,Allocator.Temp);
            var group=new NativeList<int3>(256,Allocator.Temp);
            for(int j=0;j<Side;j++)
            for(int k=0;k<Side;k++)
            for(int i=0;i<Side;i++)
            {
                if(state[At(i,j,k)]==Open || seen[At(i,j,k)]) continue;
                group.Clear();
                group.Add(int3(i,j,k));
                seen[At(i,j,k)]=true;
                bool loose=true;
                for(int n=0;n<group.Length;n++)
                {
                    var p=group[n];
                    loose&=all(p>0) && all(p<Side-1) && state[At(p.x,p.y,p.z)]==Mixed;
                    for(int b=-1;b<=1;b++)
                    for(int c=-1;c<=1;c++)
                    for(int a=-1;a<=1;a++)
                    {
                        var q=p+int3(a,b,c);
                        if(any(q<0) || any(q>=Side)) continue;
                        int at=At(q.x,q.y,q.z);
                        if(state[at]==Open || seen[at]) continue;
                        seen[at]=true;
                        group.Add(q);
                    }
                }
                if(!loose || group.Length>most) continue;
                foreach(var p in group) state[At(p.x,p.y,p.z)]=Open;
                dropped[0]=true;
            }
        }

        double X(int i) => x+First+i*Step;
        double Z(int k) => z+First+k*Step;
        float Y(int j) => y+First+j*Step;
        static int At(int i,int j,int k) => (j*Side+k)*Side+i;

        static bool Wall(NativeArray<byte> state,int3 p)
        {
            byte here=state[At(p.x,p.y,p.z)];
            for(int axis=0;axis<3;axis++)
            for(int turn=-1;turn<=1;turn+=2)
            {
                var q=p;
                q[axis]+=turn;
                if(any(q<0) || any(q>=Side)) continue;
                if(state[At(q.x,q.y,q.z)]!=here) return true;
            }
            return here==Mixed;
        }

        // Many bites can clear a place together that none of them clears alone.
        // Look at it on a lattice twice as fine. Solid specks that slip between
        // those points are dropped, which nobody misses at ten centimetres.
        void Refine(int3 at,int words,NativeArray<byte> state,NativeArray<int> from,NativeArray<ulong> need)
        {
            const float quarter=.25f*Step, slack=.12f;
            int n=At(at.x,at.y,at.z), cell=Cell(at), count=0;
            bool poured=false, clear=true;
            for(int w=0;w<words;w++)
                for(ulong left=need[n*words+w];left!=0;left&=left-1)
                {
                    count++;
                    poured|=field.ops[w*64+tzcnt(left)].kind==GroundKind.Fill;
                }
            if(count==0) return;
            Span<ulong> kept=stackalloc ulong[words];
            kept.Clear();
            var depth=new NativeArray<float>(count,Allocator.Temp);
            for(int part=0;part<8;part++)
            {
                double east=X(at.x)+((part&1)==0?-quarter:quarter), north=Z(at.z)+((part&4)==0?-quarter:quarter);
                float height=Y(at.y)+((part&2)==0?-quarter:quarter), best=float.MaxValue;
                var column=field.At(east,north);
                var grain=new GroundField.Grain();
                bool air=from[n]>0 || height>column.height ||
                    field.pit.active && field.pit.Cut(east,height,north,column.height)<0 ||
                    field.tube.active && field.tube.Cut(east,height,north)<0, spoil=false;
                int widest=-1, m=0;
                for(int w=0;w<words;w++)
                    for(ulong left=need[n*words+w];left!=0;left&=left-1)
                    {
                        int c=w*64+tzcnt(left);
                        var op=field.ops[c];
                        var p=float3((float)(east-op.x),height-op.y,(float)(north-op.z));
                        depth[m++]=slack;
                        if(GroundField.Box(p,op)>slack) continue;
                        float d=depth[m-1]=op.kind==GroundKind.Fill?GroundField.Pile(p,op,east,height,north):
                            GroundField.Cut(p,op,east,height,north,column,spoil,ref grain);
                        if(d<best) { best=d; widest=c; }
                        if(d>=0) continue;
                        spoil=op.kind==GroundKind.Fill && (air || spoil);
                        air=op.kind==GroundKind.Dig;
                    }
                clear&=air;
                if(widest>=0) kept[widest>>6]|=1ul<<(widest&63);
                // One stroke that makes all of this part air is enough for it.
                // Beyond the border the wall only has to be about in its place.
                if(best<=-slack || cell<0) continue;
                // In air, one that runs deeper than the others can reach is
                // enough too. In what stands, each that comes near has a share.
                m=0;
                for(int w=0;w<words;w++)
                    for(ulong left=need[n*words+w];left!=0;left&=left-1)
                        if(depth[m++]<(best<0?best+.06f:.09f)) kept[w]|=left&(ulong)-(long)left;
            }
            if(clear) state[n]=Open;
            // Poured earth depends on what was dug before it. Keep all of that.
            if(!poured) for(int w=0;w<words;w++) need[n*words+w]=kept[w];
        }

        void Apply(int c,int words,NativeArray<byte> state,NativeArray<int> from,NativeArray<ulong> need,
            NativeArray<GroundField.Column> columns,bool heaps)
        {
            var op=field.ops[c];
            Range(op,out var a,out var b);
            for(int j=a.y;j<=b.y;j++)
            for(int k=a.z;k<=b.z;k++)
            for(int i=a.x;i<=b.x;i++)
            {
                int n=At(i,j,k);
                byte was=state[n];
                if(c<from[n] || op.kind==GroundKind.Dig && was==Open || op.kind==GroundKind.Fill && was is Whole or Spoil) continue;
                double east=X(i), north=Z(k);
                float height=Y(j);
                var p=float3((float)(east-op.x),height-op.y,(float)(north-op.z));
                if(GroundField.Box(p,op)>Slack) continue;
                bool alone=false;
                byte now=was;
                if(op.kind==GroundKind.Fill)
                {
                    float d=GroundField.Pile(p,op,east,height,north);
                    if(d>=Slack) continue;
                    now=was==Open && d<=-Slack?Spoil:Mixed;
                }
                else
                {
                    var column=columns[k*Side+i];
                    var grain=new GroundField.Grain();
                    // What a stroke cuts depends on whether it finds firm or
                    // poured ground, so it has to pass for whatever lies here.
                    float firm=GroundField.Cut(p,op,east,height,north,column,false,ref grain);
                    float poured=heaps?GroundField.Cut(p,op,east,height,north,column,true,ref grain):firm;
                    float least=was==Whole?firm:was==Spoil?poured:min(firm,poured), most=was==Whole?firm:was==Spoil?poured:max(firm,poured);
                    if(least>=Slack) continue;
                    now=most<=-Slack?Open:Mixed;
                    // It makes air here on its own, whatever came before it.
                    alone=now==Open && firm<=-Slack;
                }
                if(alone) for(int w=0;w<words;w++) need[n*words+w]=0;
                need[n*words+(c>>6)]|=1ul<<(c&63);
                state[n]=now;
            }
        }
    }
}

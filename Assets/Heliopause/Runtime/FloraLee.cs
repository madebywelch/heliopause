using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Standing crowns take the push out of the wind for what grows behind them.
    // One value for each tree site, in the same ring as the tree patches, so
    // every plant reads its own shelter and no patch seam shows in the motion.
    public sealed partial class FloraField
    {
        // Wind recovers over some ten tree heights behind a belt, and an edge
        // facing the wind stays windy for several heights into the wood
        // (Chen, Franklin and Spies 1995, doi 10.2307/1942053).
        const float LeeFade=32;
        const int LeeSteps=10;
        static readonly int LeeMap=Shader.PropertyToID("_FloraLeeMap");

        byte[] bulk; // How much crown stands on each site
        NativeArray<byte> standing;
        NativeArray<float> lee, crownWindow;
        NativeArray<byte> leeTexels;
        Texture2D leeMap;
        JobHandle leeJob;
        bool leePending, bulkChanged;
        float leeTime;
        Vector2 leeWay=Vector2.right;

        [BurstCompile]
        struct Shelter : IJob
        {
            [ReadOnly] public NativeArray<byte> standing;
            public NativeArray<float> window,lee;
            [WriteOnly] public NativeArray<byte> texels;
            public int span;
            public int2 origin; // Ring slot of the lowest corner of the window
            public float2 way;  // Where the wind goes
            public float cell,ease;

            float Crown(float2 at)
            {
                int2 low=(int2)math.floor(at);
                if(math.any(low<0) || math.any(low>=span-1)) return 0;
                float2 f=at-low;
                int n=low.x+low.y*span;
                return math.lerp(math.lerp(window[n],window[n+1],f.x),math.lerp(window[n+span],window[n+span+1],f.x),f.y);
            }

            public void Execute()
            {
                // The ring wraps. Unroll it, or a crown on the far side would
                // shelter the opposite border.
                for(int j=0;j<span;j++)
                for(int i=0;i<span;i++)
                    window[i+j*span]=standing[(origin.x+i)%span+(origin.y+j)%span*span]*(1f/255);
                var side=new float2(-way.y,way.x);
                float fade=math.exp(-cell/LeeFade);
                for(int j=0;j<span;j++)
                for(int i=0;i<span;i++)
                {
                    float drag=0,weight=1;
                    for(int k=1;k<=LeeSteps;k++)
                    {
                        // The wake mixes sideways as it travels.
                        weight*=fade;
                        float2 at=new float2(i,j)-way*k, across=side*(.18f*k);
                        drag+=.5f*weight*(Crown(at+across)+Crown(at-across));
                    }
                    int slot=(origin.x+i)%span+(origin.y+j)%span*span;
                    float now=math.lerp(lee[slot],1-math.exp(-drag),ease);
                    lee[slot]=now;
                    texels[slot]=(byte)(255*now+.5f);
                }
            }
        }

        // Spread times foliage opacity estimates how much of the wind the
        // crown catches. Limit the range because each site has just one byte
        // and even the widest crown casts its wake from a single cell.
        static byte CrownBulk(FloraGeometry.TreeKind kind,float scale)
        {
            var willow=FloraGeometry.Trees[0];
            float sail=Mathf.Clamp(kind.Crown*kind.Shade/(willow.Crown*willow.Shade),.35f,2f);
            return (byte)(255*Mathf.Clamp01(scale*scale*sail));
        }

        // Growth changes the sail of a crown without changing the site map.
        void Sail(Patch patch,bool loaded)
        {
            int n=layers[0].rows, x=patch.x*n, z=patch.z*n, origin=Slot(z)*span+Slot(x);
            for(int row=0;row<n;row++) Array.Clear(bulk,origin+row*span,n);
            // The knee high wood of Lumen shelters nothing.
            if(loaded && world!=2)
                for(int i=0;i<patch.count;i++)
                {
                    ref readonly var tree=ref patch.plants[i];
                    if(!Fallen(patch,layers[0],tree.site))
                        bulk[origin+tree.site%n+tree.site/n*span]=CrownBulk(lines[tree.line].Tree,tree.CrownScale);
                }
            bulkChanged=true;
        }

        void InitialiseLee()
        {
            int sites=span*span;
            bulk=new byte[sites];
            standing=new(sites,Allocator.Persistent);
            leeTexels=new(sites,Allocator.Persistent);
            lee=new(sites,Allocator.Persistent);
            crownWindow=new(sites,Allocator.Persistent);
            leeMap=new Texture2D(span,span,TextureFormat.R8,false,true) {
                name="Lee of the crowns",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Repeat
            };
            Shader.SetGlobalTexture("_FloraLee",leeMap);
        }

        void FinishLee()
        {
            if(!leePending) return;
            leeJob.Complete();
            leePending=false;
            leeMap.SetPixelData(leeTexels,0);
            leeMap.Apply(false);
        }

        // The worker has until the next frame. Turning wind, a felled tree and a
        // patch that arrives all ease in, so no plant changes its sway in a step.
        void Lee(double targetX,double targetZ)
        {
            FinishLee();
            if(world==2)
            {
                Shader.SetGlobalVector(LeeMap,Vector4.zero);
                return;
            }
            float seconds=game.weather.LocalAir.Seconds, dt=seconds-leeTime;
            bool snap=firstView || dt<0 || dt>2;
            var layer=layers[0];
            double metres=layer.width*(double)layer.side;
            if(snap || dt>0)
            {
                leeTime=seconds;
                var flow=windResponse.Flow;
                if(flow.sqrMagnitude>.01f) leeWay=flow.normalized;
                if(bulkChanged) standing.CopyFrom(bulk);
                bulkChanged=false;
                int left=(int)Math.Floor(targetX/layer.side)-layer.width/2, bottom=(int)Math.Floor(targetZ/layer.side)-layer.width/2;
                leeJob=new Shelter {
                    standing=standing,window=crownWindow,lee=lee,texels=leeTexels,span=span,
                    origin=new int2(Slot(left*layer.rows),Slot(bottom*layer.rows)),way=leeWay,
                    cell=layer.side/(float)layer.rows,ease=snap?1:1-Mathf.Exp(-dt/1.2f)
                }.Schedule();
                leePending=true;
                if(snap) FinishLee();
            }
            // Ring position of the ship, for roots measured from it.
            Shader.SetGlobalVector(LeeMap,new Vector4((float)(east/metres-Math.Floor(east/metres)),
                (float)(north/metres-Math.Floor(north/metres)),(float)(1/metres),0));
        }

        void DisposeLee()
        {
            leeJob.Complete();
            leePending=false;
            if(standing.IsCreated) standing.Dispose();
            if(leeTexels.IsCreated) leeTexels.Dispose();
            if(lee.IsCreated) lee.Dispose();
            if(crownWindow.IsCreated) crownWindow.Dispose();
            if(leeMap) Destroy(leeMap);
        }
    }
}

#if UNITY_EDITOR
using System;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    public static class RimeFillChecks
    {
        public static void Run()
        {
            OceanWorld.World=LifeLake.Home;
            GroundLog.Reset();
            try
            {
                if(LifeLake.Nearest(185473.009,-385167.234,1,out var mouth)==null || mouth.Tower)
                    throw new InvalidOperationException("Missing open Rime shaft");
                double x=mouth.East,z=mouth.North;
                float y=new RimePit(mouth).low+RimePit.Landing+.35f;
                // The last twelve pours miss the probe so fresh strokes cannot hide a lost batch.
                for(int i=0;i<36;i++)
                    GroundLedger.Apply(LifeLake.Home,new GroundChange(GroundKind.Fill,x,y+(i<24?.6:2.5),z,
                        float3.zero,1.6f,0,false,Matter.Spoil),true);
                var world=GroundLedger.Current;
                if(world.crowded.Count==0 || !(GroundLedger.Gap(x,y,z)<0))
                    throw new InvalidOperationException("Expected a filled, crowded shaft");
                for(int i=0;i<600 && world.crowded.Count>0;i++)
                {
                    GroundLedger.Tend();
                    System.Threading.Thread.Sleep(5);
                }
                if(world.crowded.Count>0) throw new InvalidOperationException("Thinning timed out");
                if(!(GroundLedger.Gap(x,y,z)<0)) throw new InvalidOperationException("Thinning emptied the shaft");
                Debug.Log("PASS Rime shaft stays filled after thinning 36 pours");
                Debug.Log("PASS completed");
            }
            catch(Exception error)
            {
                Debug.Log("FAIL "+error.Message);
                throw;
            }
            finally
            {
                GroundLog.Reset();
                GroundLedger.Release();
            }
        }
    }
}
#endif

using System;
using Unity.Mathematics;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    sealed partial class GroundTool
    {
        internal void FreshShaft(Profile profile)
        {
            Forget();
            GroundLedger.Reset();
            Layers=profile;
            hopper=seen=hard=0;
        }

        internal double3 ShaftFeet => Planet(game.transform.position);

        // Exercise the held cut with a sight line that follows the exposed
        // bottom exactly. No time for falling, mesh latency or empty aim.
        internal void ShaftChecks(double3 site)
        {
            if(game.Pack.HeldFit!=ClawFit.Basic || Mathf.Abs(Brush-.8f)>.001f)
                throw new InvalidOperationException("Expected the basic 1.6 m cutter");
            float prior=float.MaxValue;
            foreach(Layer layer in Enum.GetValues(typeof(Layer)))
            {
                float share=layer==Layer.Soil?0:1;
                float basic=Rate(layer,share,false), better=Rate(layer,share,true);
                if(basic<=0 || basic>=prior || better<=basic || !Mathf.Approximately(better,basic*1.25f))
                    throw new InvalidOperationException("Bad held speed in "+layer);
                prior=basic;
            }
            if(LayerBelow(Profile.Deep,.01f,1,.45f)!=Layer.Broken ||
               LayerBelow(Profile.Deep,5,12,1)!=Layer.Soil ||
               LayerBelow(Profile.Basalt,30,1,1)!=Layer.Firm ||
               LayerBelow(Profile.Deep,30,1,1)!=Layer.Dense)
                throw new InvalidOperationException("Wrong layer");
            Debug.Log("LOOK shaft PASS layers and upgrade");
            var eye=game.eyes.transform;
            var pose=eye.rotation;
            try
            {
                eye.rotation=Quaternion.Inverse(game.Rotation)*Quaternion.Euler(90,0,0);
                foreach(Profile profile in Enum.GetValues(typeof(Profile)))
                foreach(bool rock in new[]{false,true})
                {
                    FreshShaft(profile);
                    var c=GroundLedger.FaceField(World,site.x,site.z).At(site.x,site.z);
                    double top=rock?c.head:c.height;
                    hard=rock?1:0;
                    aimed=true;
                    var face=new double3(site.x,top,site.z);
                    int frame=0;
                    // The round end must leave 0.8 m clear across at the mark.
                    float rim=math.sqrt(Brush*Brush-.4f*.4f);
                    foreach(int mark in new[]{5,10,30})
                    {
                        while(!dig.on || top-dig.now.y+rim<mark)
                        {
                            if(++frame>6000) throw new InvalidOperationException("Shaft stopped");
                            aim=Scene(face);
                            FaceLayer=GroundLedger.LayerAt(World,face.x,face.y-.1,face.z,profile);
                            hard=Mathf.MoveTowards(hard,FaceLayer==Layer.Soil?0:1,4f/30);
                            Take(1f/30);
                            while(!GroundJudge.Idle) GroundJudge.Tick();
                            face.y=dig.now.y-Brush;
                        }
                        Debug.Log($"LOOK shaft {profile} start {(rock?"rock":"soil")} cover {c.height-c.head:F2} m at {mark} m {frame/30f:F2} s");
                    }
                    Close(dig);
                    while(!GroundJudge.Idle) GroundJudge.Tick();
                }
            }
            finally
            {
                eye.rotation=pose;
                FreshShaft(Profile.Deep);
            }
        }
    }
}

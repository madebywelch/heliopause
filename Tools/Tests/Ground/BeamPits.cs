using System;
using Unity.Mathematics;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public static partial class Strata
    {
        // Like ChipSample, give each trial its own small sheet. A real dig
        // in the ledger leaves a pit. Hold the collision mesh at its old
        // floor to exercise stale hits even on a fast machine.
        internal static void BeamPits(GroundTool tool)
        {
            var random=new System.Random(198);
            var floor=new GameObject("Ocean island");
            var mesh=new Mesh {
                vertices=new[]{new Vector3(-1,0,-1),new Vector3(-1,0,1),new Vector3(1,0,1),new Vector3(1,0,-1)},
                triangles=new[]{0,1,2,0,2,3}
            };
            floor.AddComponent<MeshCollider>().sharedMesh=mesh;
            int world=World,index=0;
            try
            {
                foreach(var ore in new[]{Matter.Graphite,Matter.Iron,Matter.Quartz,Matter.Copper})
                {
                    int cuts=0;
                    for(int i=0;i<50;i++)
                    {
                        double x=tool.Place.x+200+6*(index%16)+random.NextDouble();
                        double z=tool.Place.y+200+6*(index/16)+random.NextDouble();
                        index++;
                        var key=(world,GroundKey(world),(int)Math.Floor(x/Cell),(int)Math.Floor(z/Pitch(world)));
                        var at=new double3(x,IntactHeight(x,z)-10-random.NextDouble()*3,z);
                        var body=new Lode { x=x,y=(float)at.y,z=z,half=.35f+(float)random.NextDouble(),reach=2,down=2,
                            normal=math.normalize(new float3(1,0,(float)random.NextDouble())),form=Form.Sheet,ore=ore,rich=1 };
                        Lode? prior;
                        lock(gate) { found.TryGetValue(key,out prior); found[key]=body; }
                        try
                        {
                            float radius=1+(float)random.NextDouble()*.45f;
                            var pit=GroundJudge.Now(world,new GroundChange(GroundKind.Dig,GroundForm.Round,
                                at+new double3(0,radius,0),default,radius,0,0));
                            if(pit.Volume<=0) throw new InvalidOperationException($"Empty pit {ore} {at}");
                            cuts+=tool.CheckBeamPit(floor.transform,at,ore,1f/random.Next(24,91));
                        }
                        finally { lock(gate) found[key]=prior; }
                    }
                    Debug.Log($"LOOK beam 50 {ore} pits, {cuts} cuts");
                }
            }
            finally { UnityEngine.Object.Destroy(floor); UnityEngine.Object.Destroy(mesh); }
        }
    }

    sealed partial class GroundTool
    {
        internal float BeamBeat => Beat;
        internal string BeamProbe => $"{centre} block {surfaceBlock} pending {owed.Count}";

        internal int CheckBeamPit(Transform floor,double3 at,Matter ore,float dt)
        {
            var eye=game.eyes.transform;
            var mouth=game.Tools.Nozzle;
            var eyePose=(eye.position,eye.rotation);
            var lip=mouth?mouth.position:default;
            try
            {
                Forget();
                mining.Aimed=false;
                anchor=at;
                var local=Quaternion.Inverse(game.Rotation);
                floor.SetPositionAndRotation(Scene(at),local);
                eye.SetPositionAndRotation(Scene(at+new double3(0,1.9,0)),local*Quaternion.Euler(90,0,0));
                if(mouth) mouth.position=eye.position+eye.forward*.5f;
                Physics.SyncTransforms();
                int cuts=0;
                var finished=new System.Collections.Generic.List<double3>();
                double3 piece=default;
                float worked=0;
                for(int f=0;f<Mathf.CeilToInt(6*Beat/dt);f++)
                {
                    mining.Aimed=false;
                    if(!FollowOre(eye)) break;
                    if(mining.Ore!=ore) throw new InvalidOperationException($"Expected {ore}, saw {mining.Ore} at {at}");
                    if(math.distance(piece,centre)>.14) { piece=centre; worked=0; }
                    worked+=dt;
                    if(worked>2*Beat) throw new InvalidOperationException($"Stuck on {ore} at {piece} for {worked:F3}s");
                    Mine(dt);
                    if(!advance) continue;
                    foreach(var cut in finished)
                        if(math.distance(cut,centre)<=.14) throw new InvalidOperationException($"Repeated {ore} at {centre}");
                    finished.Add(centre);
                    cuts++;
                    while(!GroundJudge.Idle) GroundJudge.Tick();
                    Send();
                }
                if(cuts==0) throw new InvalidOperationException($"No cut at {ore} {at}");
                return cuts;
            }
            finally
            {
                eye.SetPositionAndRotation(eyePose.position,eyePose.rotation);
                if(mouth) mouth.position=lip;
                Forget();
            }
        }
    }
}

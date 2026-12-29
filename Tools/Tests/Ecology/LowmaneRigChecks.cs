#if UNITY_EDITOR
using System;
using UnityEngine;

namespace Heliopause
{
    public static partial class RunChecks
    {
        // Read the same skin matrices that go to the GPU. This includes the six
        // hanging sections of wool, which do not belong to the shared gait.
        [EcologyCheck]
        internal static void LowmaneRig()
        {
            const int kind=FaunaKinds.Lowmane;
            const float dt=1f/60;
            var build=FaunaModels.Build(kind);
            using var rig=new FaunaRig(build);
            int previous=int.MaxValue;
            for(int i=0;i<=FaunaRig.LevelAt(1000);i++)
            {
                int count=rig.MeshAt(i).vertexCount;
                Check(count>0 && count<previous,$"Lowmane mesh at level {i} has {count} vertices");
                previous=count;
            }
            var bones=rig.Skeleton;
            int Find(string name) => Array.FindIndex(bones,b=>b.Name==name);
            var rows=new Vector4[3*bones.Length];
            var feet=new[]{Find("frontHoofL"),Find("frontHoofR"),Find("rearHoofL"),Find("rearHoofR")};
            int hem=Find("hem1R"), muzzle=Find("muzzle");
            var fringe=new Vector3(.32f,.135f,-.04f);
            Vector3 Posed(int bone,Vector3 at)
            {
                var p=new Vector4(at.x,at.y,at.z,1);
                int i=3*bone;
                return new Vector3(Vector4.Dot(rows[i],p),Vector4.Dot(rows[i+1],p),Vector4.Dot(rows[i+2],p));
            }
            FaunaContact Stand() => new() {Species=kind,Id=7,Scale=1,Normal=Vector3.up,Up=Vector3.up,
                Forward=Vector3.forward,Direction=Vector2.up,Travel=Vector2.up,Maturity=1,Vitality=1,LifespanYears=11};
            foreach(float speed in new[]{.9f,4.4f})
            {
                var p=Stand();
                p.Speed=speed;
                var mind=build.Pose(bones,build,p.Id);
                var loaded=new Vector3?[4];
                float slip=0,low=1,sweep=0,heel=1;
                int minimum=4;
                for(int frame=0;frame<240;frame++)
                {
                    p.AdvanceStride(dt);
                    p.Position+=p.Forward*(speed*dt);
                    mind.Advance(in p,frame*dt);
                    mind.Write(rows);
                    var tip=Posed(hem,fringe);
                    low=Mathf.Min(low,tip.y);
                    sweep=Mathf.Max(sweep,Mathf.Abs(tip.z-fringe.z));
                    int down=0;
                    for(int i=0;i<feet.Length;i++)
                    {
                        if(FaunaModels.Cycle(in p,i,out float duty)>=duty) { loaded[i]=null; continue; }
                        down++;
                        var centre=FaunaModels.Foot(kind,i);
                        heel=Mathf.Min(heel,Posed(feet[i],centre-Vector3.forward*.074f).y);
                        var toe=p.Position+Posed(feet[i],centre+Vector3.forward*.05f);
                        if(loaded[i] is Vector3 at) slip=Mathf.Max(slip,Vector3.Distance(toe,at));
                        loaded[i]=toe;
                    }
                    minimum=Mathf.Min(minimum,down);
                }
                Check(heel>-.004f && slip<.004f && (speed<=.9f?minimum>=2:minimum==0),
                    $"Lowmane at {speed:F1} m/s slips {slip*1000:F1} mm, heel minimum {heel*1000:F1} mm with at least {minimum} feet down");
                Check(low>0 && sweep>.025f,$"Lowmane fringe clears ground by {low:F3} m and trails {sweep:F3} m");
            }
            var a=Stand();
            Vector3 At(int joint,Vector3 point)
            {
                var mind=build.Pose(bones,build,a.Id);
                mind.Advance(in a,7);
                mind.Write(rows);
                return Posed(joint,point);
            }
            float grown=At(hem,fringe).y;
            a.Maturity=0;
            float young=At(hem,fringe).y;
            Check(young>grown && young<.34f,$"Lowmane calf already wears a shorter coat, hem {young:F2} against {grown:F2}");
            a.Rest=1;
            float tucked=At(hem,fringe).y;
            Check(tucked>0 && tucked<grown,$"Lowmane coat gathers above the ground when resting, hem {tucked:F2}");
            a=Stand();
            a.Act=FaunaAct.Graze;
            a.ActAge=2.2f;
            var lips=bones[muzzle].Pivot+build.Lip;
            float raised=At(muzzle,lips).y;
            a.Graze=1;
            float lip=At(muzzle,lips).y;
            Check(raised>.4f && lip is >0 and <.19f,$"Lowmane lips come from {raised:F2} to {lip:F2} m on reaching the patch");
            float soil=At(muzzle,lips).z;
            foreach(float want in new[]{.3f,.45f,.6f,.75f})
            {
                a.Lip=want;
                a.Feeding=true;
                var tip=At(muzzle,lips);
                Debug.Log($"LOOK Lowmane lips asked to {want:F2} m are at {tip.y:F2} m, {tip.z:F2} m ahead, {soil:F2} m at the soil");
                Check(Mathf.Abs(tip.y-want)<.08f && Mathf.Abs(tip.z-Forage.Reach(kind))<.3f,$"Lowmane lips meet the edge of a fan at {want:F2} m");
            }
        }
    }
}
#endif

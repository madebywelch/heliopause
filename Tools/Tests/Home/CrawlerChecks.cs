using System;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    internal sealed partial class HomeField
    {
        internal void CrawlerChecks(Action<bool,string> check)
        {
            OceanWorld.FloorProbe=(double east,double north,out float y)=>{ y=20; return true; };
            var site=new HomeSite { Anchor=new HomeAnchor { World=OceanWorld.World, East=100, Level=20 } };
            var charger=new HomeFitting { Id=1,Kind=HomeKind.Charger };
            site.Fittings[1]=charger;
            var home=new GameObject("Crawler passage").transform;
            home.SetParent(Root,false);
            home.position=new Vector3(100,0,0);
            var v=new View { Site=site,Root=home,Awake=true,Yard=new RobotYard(home) };
            order.Add(v);
            var door=new Doorway { Aperture=1, Pose=Matrix4x4.Translate(Vector3.forward*6) };
            for(int i=0;i<2;i++)
            {
                var leaf=door.Leaves[i]=new GameObject("Leaf").AddComponent<BoxCollider>();
                leaf.transform.SetParent(home,false);
                leaf.transform.localPosition=Vector3.forward*6;
                leaf.size=new(.57f,2.1f,.05f);
            }
            Slides(v,door);
            people.Clear();
            wheels.Clear();
            var robot=v.Yard.Robots(1,1,null)[0];
            robot.Show(new RobotState { Position=new(0,0,6) },.05f);
            Physics.SyncTransforms();
            check(Standing(v,door,.62f),"a folded crawler holds the door");
            var pilot=new GameObject("Walker").AddComponent<CapsuleCollider>();
            pilot.transform.SetParent(home,false);
            pilot.radius=.3f;
            pilot.height=1.8f;
            bool Touch(Collider a,Collider b) => Physics.ComputePenetration(a,a.transform.position,a.transform.rotation,
                b,b.transform.position,b.transform.rotation,out _,out _);
            bool InArm(float x,float z)
            {
                pilot.transform.localPosition=new(x,.9f,z);
                foreach(var box in robot.Root.GetComponentsInChildren<BoxCollider>())
                {
                    if(box==v.Yard.Solid[1][0]) continue;
                    check(Robotic(box,out var yard,out var unit) && yard==v && unit==(1,0),"arm belongs to the builder");
                    if(Touch(pilot,box)) return true;
                }
                return false;
            }
            check(!InArm(.85f,6),"pilot walks beside folded tracks");
            for(int tick=0;tick<60;tick++)
                robot.Show(new RobotState {Position=new(0,0,4.5f),Job=RobotJob.Lay,Target=new(0,.08f,6.14f),Share=.78f},1f/60);
            Physics.SyncTransforms();
            check(InArm(0,6),"working arm meets the pilot");
            check(Standing(v,door,.62f),"working arm holds the door");
            Object.DestroyImmediate(pilot.gameObject);
            bool Blocked(int i) => Solidly(v,new(0,0,5.8f),0,new(.2f,.31f,.3f),true,out _,driver:(1,i));
            check(Blocked(1) && !Blocked(0),"only the other driver brakes for the reaching arm");
            var remote=new View { Site=site,Root=home,Yard=new RobotYard(home) };

            void Return(int count,int first,int delay)
            {
                var crew=site.Crews[1]=new RobotCrew(1,count==1);
                var models=v.Yard.Robots(1,count,null);
                v.Yard.Seen.Clear();
                remote.Yard.Seen.Clear();
                for(int i=0;i<count;i++)
                {
                    var u=crew.Units[i];
                    u.Begin(RobotTask.Home);
                    u.From=new(i==0?-5:5,9);
                    u.FromYaw=i==0?90:-90;
                    u.Way=new[]{new Vector2(0,9),new Vector2(0,3.5f),RobotPlan.Bay(charger,i,RobotPlan.Front)};
                    crew.Stand(i,charger);
                }
                int passed=0;
                for(int tick=0;tick<800 && !crew.Idle;tick++)
                {
                    for(int i=0;i<count;i++)
                        if(i==first || tick>=delay*20) Work(v,crew,charger,i,.05f,false);
                    using var reader=new BinaryReader(new MemoryStream(crew.Write()));
                    check(RobotCrew.Read(reader,out var guest,true),"guest reads the return");
                    for(int i=0;i<count;i++)
                    {
                        var state=Pose(v,crew,charger,i,default,null,.05f);
                        RobotPlan.Compile(guest.Units[i],i,charger,default,null);
                        var received=Pose(remote,guest,charger,i,default,null,.05f);
                        check((received.Position-state.Position).magnitude<.03f && received.Job==RobotJob.Rest && state.Job==RobotJob.Rest,
                            "same folded return on receipt");
                        models[i].Show(state,.05f);
                        var body=v.Yard.Solid[1][i];
                        foreach(var leaf in door.Leaves) check(!Touch(body,leaf),"clears both leaves");
                        if(Mathf.Abs(state.Position.z-6)<.1f && Mathf.Abs(state.Position.x)<.01f) passed|=1<<i;
                    }
                    Physics.SyncTransforms();
                    if(count==2) check(!Touch(v.Yard.Solid[1][0],v.Yard.Solid[1][1]),$"tracks clear, first {first}, delay {delay}, tick {tick}, {crew.At[0]} {crew.At[1]}");
                }
                check(crew.Idle && passed==(1<<count)-1 && !Standing(v,door,.62f),$"door clears after docking, first {first}, delay {delay}, {crew.At[0]} {crew.At[count-1]}");
            }
            Return(1,0,0);
            for(int first=0;first<2;first++)
                for(int delay=1;delay<=6;delay++) Return(2,first,delay);
            remote.Yard.Dispose();
            order.Remove(v);
            v.Yard.Dispose();
            Object.DestroyImmediate(home.gameObject);
            Debug.Log("HOME crawler doorway, corner, pilot, guest and both return orders passed");
        }
    }
}
